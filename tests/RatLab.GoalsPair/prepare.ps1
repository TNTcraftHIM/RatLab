#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Prepare')]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory,ParameterSetName='Prepare')][string]$Package,
    [Parameter(Mandatory,ParameterSetName='Build')][switch]$BuildOnly,
    [string]$GameDir = $env:RATLAB_GAME_DIR,
    [string]$SourceRoot = "$PSScriptRoot/../.."
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or !$GameDir) { throw 'Use PowerShell 7 on Windows with -GameDir or RATLAB_GAME_DIR.' }
$source = (Resolve-Path -LiteralPath $SourceRoot).Path
$game = (Resolve-Path -LiteralPath $GameDir).Path.TrimEnd('\')
. "$source/tests/RatLab.LocalTrio/TrioPaths.ps1"
. "$source/tests/RatLab.GoalsPair/Fixture.ps1"
$dest = Resolve-TrioDestination $Destination
$root = Resolve-TrioDestination "$dest.goals"
if ((Test-Path -LiteralPath $dest) -or (Test-Path -LiteralPath $root) -or
    $dest.StartsWith("$game\", [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a new destination outside the game, in .artifacts or outside the repository.'
}
$props = ([xml](Get-Content -LiteralPath "$source/Directory.Build.props" -Raw)).Project.PropertyGroup
if ($props.Version -cne '0.0.24' -or
    (Get-FileHash -LiteralPath "$game/Rat Game_Data/Managed/Assembly-CSharp.dll").Hash -cne
        '4D2DE415AB31946950F56421CBDE094F543128F13DD0E410EBB43CC107D5025A') {
    throw 'This probe targets v24 and stock game Build 27255890.'
}
if (!$BuildOnly) {
    $archive = (Resolve-Path -LiteralPath $Package).Path
    if ([IO.Path]::GetFileName($archive) -cnotin 'RatLab-v24-Update.zip','RatLab-v24.zip') {
        throw 'Supply the v24 four-plugin full or update ZIP.'
    }
    if (@(Get-ChildItem -LiteralPath "$game/Rat Game_Data","$game/D3D12","$game/MonoBleedingEdge" -Recurse -Force -Attributes ReparsePoint).Count) {
        throw 'Unexpected linked game files.'
    }
}
$pair = "$source/tests/RatLab.LocalPair"
if ($BuildOnly) {
    & dotnet build "$pair/RatLab.LocalPair.csproj" -c Release --nologo -m:1 -p:UseSharedCompilation=false "-p:GameDir=$game" -p:GoalsPair=true --artifacts-path $root
    if ($LASTEXITCODE) { throw 'GoalsPair build failed.' }
    return
}

# Let LocalPair validate the signed-off archive, loader and stock assembly, then
# prepare both copies. Only a fully prepared goals pair receives the extra manifest.
$inputs = Get-GoalsInputs
& "$pair/prepare.ps1" -GameDir $game -Package $archive -Destination $dest -Goals
foreach ($role in 'host','one') {
    $settings = Get-GoalsSettings $role
    $settings.Keys | Sort-Object | Group-Object { $_.Split('/')[0] } | ForEach-Object {
        "[$($_.Name)]"
        foreach ($key in $_.Group) { "$($key.Split('/')[1]) = $($settings[$key])" }
    } | Set-Content -LiteralPath "$dest/$role/BepInEx/config/ratlab.advanced.cfg" -Encoding utf8
}
$hashes = @{}
foreach ($part in 'UnityPlayer.dll','UnityCrashHandler64.exe','Rat Game_Data/Managed/SokLoc.dll') {
    $hashes[$part] = (Get-FileHash -LiteralPath "$game/$part").Hash
}
@{
    scope = 'Expanded24'
    archive = $archive
    hashes = $hashes
    inputs = $inputs
    probe = (Get-FileHash -LiteralPath "$root/bin/RatLab.LocalPair/release/RatLab.LocalPair.dll").Hash
} | ConvertTo-Json | Set-Content -LiteralPath "$dest/expanded.json" -Encoding utf8
& "$PSScriptRoot/run.ps1" -Destination $dest -CheckOnly -SourceRoot $source
