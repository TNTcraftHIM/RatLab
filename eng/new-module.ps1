#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Name)

$ErrorActionPreference = 'Stop'
if ($Name -cnotmatch '^[A-Z][A-Za-z0-9]{1,39}\z' -or $Name -in 'API','Config','QoL','Advanced','Practice') {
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
namespace RatLab.__NAME__;

using global::BepInEx;
using global::BepInEx.Configuration;
using global::RatLab.API;

[BepInPlugin("ratlab.__ID__", "Rat Lab __NAME__", Panel.Version)]
[BepInDependency(Panel.Id, Panel.Version)]
public sealed class Plugin : BaseUnityPlugin
{
    private int _taunts;
    private bool _record;
    private ConfigEntry<bool> _enabled;
    private global::System.IDisposable _options;

    private void Awake()
    {
        _enabled = Config.Bind("Match", "Record", true, "Log taunt totals at the end of a match.");
        _options = Panel.RegisterOptions("ratlab.__ID__", "__NAME__", Draw);
        Round.Started += OnStarted;
        Round.Taunted += OnTaunted;
        Round.Ended += OnEnded;
    }

    private void OnDestroy()
    {
        _options?.Dispose();
        Round.Started -= OnStarted;
        Round.Taunted -= OnTaunted;
        Round.Ended -= OnEnded;
    }

    private void Draw(Panel panel)
    {
        bool record = panel.Toggle("Record taunts", _enabled.Value);
        if (record != _enabled.Value)
            _enabled.Value = record;
    }

    private void OnStarted(global::GameManager game)
    {
        _record = _enabled.Value;
        _taunts = 0;
        if (!_record)
            return;
        Logger.LogInfo($"Round {Round.Id} started with {game.ChefControllers.Count} chef(s).");
    }

    private void OnTaunted(global::RatController rat)
    {
        if (_record)
            _taunts++;
    }

    private void OnEnded()
    {
        if (_record)
            Logger.LogInfo($"Round {Round.Id} ended with {_taunts} taunt(s).");
    }
}
'@
$plugin = $plugin.Replace('__NAME__', $Name).Replace('__ID__', $Name.ToLowerInvariant())
New-Item -ItemType Directory -Path $path | Out-Null
# Keep the template's LF convention at the end of each generated file on Windows.
[IO.File]::WriteAllText("$path/RatLab.$Name.csproj", $project.Replace("`r`n", "`n") + "`n")
[IO.File]::WriteAllText("$path/Plugin.cs", $plugin.Replace("`r`n", "`n") + "`n")
Write-Host "Created $path. To build: dotnet build extensions/RatLab.$Name -c Release"
