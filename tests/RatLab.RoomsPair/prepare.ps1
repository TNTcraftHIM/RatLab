#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Prepare')]
param(
    [Parameter(Mandatory)][string]$Package,
    [Parameter(Mandatory,ParameterSetName='Prepare')][string]$Destination,
    [Parameter(ParameterSetName='Prepare')][string]$GameDir = $env:RATLAB_GAME_DIR,
    [Parameter(ParameterSetName='Prepare')][string]$LoaderArchive,
    [Parameter(ParameterSetName='Prepare')][switch]$WithoutAdvanced,
    [Parameter(ParameterSetName='Prepare')][switch]$SkipMissing,
    [Parameter(Mandatory,ParameterSetName='Check')][switch]$CheckPackage
)
$ErrorActionPreference = 'Stop'

# The same complete archive supplies the four core plugins and both map extensions.
$pair = "$PSScriptRoot/../RatLab.LocalPair"
if ($CheckPackage) {
    $digest = & "$pair/prepare.ps1" -Package $Package -CheckPackage
    Write-Host "Verified $([IO.Path]::GetFileName($Package)) $digest"
    return
}
if (!$IsWindows -or !$GameDir) { throw 'Use Windows and set RATLAB_GAME_DIR or pass -GameDir.' }
. "$PSScriptRoot/../RatLab.LocalTrio/TrioPaths.ps1"
$dest = Resolve-TrioDestination $Destination
$game = (Resolve-Path -LiteralPath $GameDir).Path.TrimEnd('\')
if ((Test-Path -LiteralPath $dest) -or $dest.StartsWith("$game\", [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose a new directory outside the game installation.'
}
foreach ($name in 'Rat Game_Data','D3D12','MonoBleedingEdge') {
    $inputDir = Get-Item -LiteralPath "$game/$name"
    if (($inputDir.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        @(Get-ChildItem -LiteralPath $inputDir.FullName -Recurse -Force -Attributes ReparsePoint).Count) {
        throw "Unexpected link in game input: $name"
    }
}

# Reuse the exact release, loader and clean game checks for the two complete endpoints.
& "$pair/prepare.ps1" -Package $Package -Destination $dest -GameDir $game -LoaderArchive $LoaderArchive
& "$pair/run.ps1" -Destination $dest -CheckOnly
$manifest = Get-Content -LiteralPath "$dest/pair.json" -Raw | ConvertFrom-Json -AsHashtable
. "$pair/Release.ps1"
$version = [version]$manifest.pluginVersion
if ($version.Revision -lt 0) { $version = [version]"$version.0" }
$hashes = $manifest.hashes
$name = 'RatLab.RoomsPair'
& dotnet build "$PSScriptRoot/$name.csproj" -c Release --nologo -m:1 -p:UseSharedCompilation=false -p:NuGetAudit=false "-p:GameDir=$game" --artifacts-path "$dest/build" --source $PSScriptRoot
if ($LASTEXITCODE) { throw 'RoomsPair probe build failed.' }
$probe = "$dest/build/bin/$name/release/$name.dll"
$actual = [Reflection.AssemblyName]::GetAssemblyName($probe)
if ($actual.Version -ne $version -or $actual.Name -cne $name) { throw "Wrong assembly: $actual" }
$hashes["BepInEx/plugins/$name.dll"] = (Get-FileHash -LiteralPath $probe).Hash
Copy-RatLabMapPlugins -Package $Package -Manifest $manifest -Endpoints "$dest/host","$dest/one"
foreach ($part in 'UnityPlayer.dll','UnityCrashHandler64.exe','Rat Game_Data/Managed/SokLoc.dll') {
    $hashes[$part] = (Get-FileHash -LiteralPath "$game/$part").Hash
}

# Archive the original probe and settings outside the plugin paths of these fresh copies.
$inputs = (New-Item -ItemType Directory -Path "$dest/build/input").FullName
foreach ($fixture in 'First.room','Second.room','ScreenedHatch.room','SplitDining.room') {
    Copy-Item -LiteralPath "$PSScriptRoot/Maps/$fixture" -Destination $inputs
}
$old = 'BepInEx/plugins/RatLab.LocalPair.dll'
foreach ($role in 'host','one') {
    $dir = Join-Path $dest $role
    if ((Get-FileHash -LiteralPath "$dir/$old").Hash -ne $hashes[$old]) { throw "Unexpected pair probe in $role" }
    Move-Item -LiteralPath "$dir/$old" -Destination "$inputs/$role-LocalPair.dll"
    Move-Item -LiteralPath "$dir/BepInEx/config/ratlab.advanced.cfg" -Destination "$inputs/$role-advanced.cfg"
    if ($WithoutAdvanced) {
        $plugin = 'BepInEx/plugins/RatLab.Advanced.dll'
        if ((Get-FileHash -LiteralPath "$dir/$plugin").Hash -cne $hashes[$plugin]) { throw 'Unexpected Advanced binary.' }
        Move-Item -LiteralPath "$dir/$plugin" -Destination "$inputs/$role-Advanced.dll"
    } else {
        Set-Content -LiteralPath "$dir/BepInEx/config/ratlab.advanced.cfg" -Encoding ascii -Value @('[Match]','Enabled = false','Tasks = false')
    }
    Copy-Item -LiteralPath $probe -Destination "$dir/BepInEx/plugins"
}
$hashes.Remove($old)
Move-Item -LiteralPath "$dest/pair.json" -Destination "$inputs/pair.json"
if ($WithoutAdvanced) {
    $hashes.Remove('BepInEx/plugins/RatLab.Advanced.dll')
} elseif (!$SkipMissing) {
    Copy-Item -LiteralPath "$dest/one" -Destination "$dest/missing" -Recurse
    Move-Item -LiteralPath "$dest/missing/BepInEx/plugins/RatLab.Rooms.dll" -Destination $inputs
}
foreach ($role in 'host','one') {
    Set-Content -LiteralPath "$dest/$role/BepInEx/config/ratlab.rooms.cfg" -Encoding ascii -Value @(
        '[Match]','Mode = 0','Room = 0','Layout = 0','Drawing = 0','Screen = 0')
}
$manifest.scope = 'RatLab.RoomsPair'
$manifest.withoutAdvanced = $WithoutAdvanced.IsPresent
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$dest/rooms-pair.json" -Encoding utf8
$check = if ($WithoutAdvanced) { 'MapsOnly' } elseif ($SkipMissing) { 'Both' } else { 'All' }
& "$PSScriptRoot/run.ps1" -Destination $dest -Scenario $check -CheckOnly
