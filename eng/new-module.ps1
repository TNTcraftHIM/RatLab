#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][ValidatePattern('^[A-Z][A-Za-z0-9]{1,39}$')][string]$Name)

$ErrorActionPreference = 'Stop'
if ($Name -cnotmatch '^[A-Z][A-Za-z0-9]{1,39}$' -or $Name -in 'API','Multiplayer','QoL','Advanced') {
    throw 'Choose a new PascalCase module name.'
}
$root = Split-Path $PSScriptRoot
$path = Join-Path $root "extensions/RatLab.$Name"
if (Test-Path -LiteralPath $path) { throw "Refusing to overwrite $path" }

$project = @'
<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <ProjectReference Include="../../src/RatLab.API/RatLab.API.csproj" Private="false" />
  </ItemGroup>
</Project>
'@
$plugin = @'
using BepInEx;
using RatLab.API;

namespace RatLab.__NAME__;

[BepInPlugin("ratlab.__ID__", "Rat Lab __NAME__", "0.0.0")]
[BepInDependency(Panel.Id)]
public sealed class Plugin : BaseUnityPlugin
{
    private void Awake() => Round.Started += OnStarted;

    private void OnDestroy() => Round.Started -= OnStarted;

    private void OnStarted(GameManager game)
    {
        Logger.LogInfo($"Round {Round.Id} started with {game.ChefControllers.Count} chef(s).");
    }
}
'@
$plugin = $plugin.Replace('__NAME__', $Name).Replace('__ID__', $Name.ToLowerInvariant())
New-Item -ItemType Directory -Path $path | Out-Null
Set-Content -LiteralPath "$path/RatLab.$Name.csproj" -Value $project -Encoding utf8NoBOM
Set-Content -LiteralPath "$path/Plugin.cs" -Value $plugin -Encoding utf8NoBOM
Write-Host "Created $path. To build: dotnet build extensions/RatLab.$Name -c Release"
