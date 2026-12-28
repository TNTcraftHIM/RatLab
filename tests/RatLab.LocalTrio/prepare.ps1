#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Package,
    [Parameter(Mandatory)][string]$Destination,
    [string]$GameDir = $env:RATLAB_GAME_DIR,
    [string]$LoaderArchive,
    [switch]$Maps
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or !$GameDir) { throw 'Use Windows and set RATLAB_GAME_DIR or pass -GameDir.' }
. "$PSScriptRoot/TrioPaths.ps1"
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

# Reuse the stock game, exact release ZIP, loader and plugin checks before changing the fixture.
$pair = "$PSScriptRoot/../RatLab.LocalPair"
& "$pair/prepare.ps1" -Package $Package -Destination $dest -GameDir $game -LoaderArchive $LoaderArchive
& "$pair/run.ps1" -Destination $dest -CheckOnly
$manifest = Get-Content -LiteralPath "$dest/pair.json" -Raw | ConvertFrom-Json -AsHashtable
$version = [version]$manifest.pluginVersion
if ($version.Revision -lt 0) { $version = [version]"$version.0" }

function Build-TrioFixture([string]$Project) {
    & dotnet build $Project -c Release --nologo -m:1 -p:UseSharedCompilation=false -p:NuGetAudit=false "-p:GameDir=$game" --artifacts-path "$dest/build" --source $PSScriptRoot
    if ($LASTEXITCODE) { throw "Could not build $Project" }
}
Build-TrioFixture "$PSScriptRoot/RatLab.LocalTrio.csproj"
$extras = @('RatLab.LocalTrio')
if ($Maps) {
    Build-TrioFixture "$PSScriptRoot/../../extensions/RatLab.MapLoader/Example/RatLab.MapNotes.csproj"
    $extras += 'RatLab.MapLoader','RatLab.MapNotes'
}
$hashes = $manifest.hashes
foreach ($name in $extras) {
    $file = "$dest/build/bin/$name/release/$name.dll"
    $actual = [Reflection.AssemblyName]::GetAssemblyName($file)
    if ($actual.Version -ne $version -or $actual.Name -cne $name) { throw "Wrong assembly: $actual" }
    $hashes["BepInEx/plugins/$name.dll"] = (Get-FileHash -LiteralPath $file).Hash
}
foreach ($name in 'UnityPlayer.dll','UnityCrashHandler64.exe','Rat Game_Data/Managed/SokLoc.dll') {
    $hashes[$name] = (Get-FileHash -LiteralPath "$game/$name").Hash
}

# Replace only the two just-created, hash-checked probes. Never edit the original game or a pre-existing directory.
$old = 'BepInEx/plugins/RatLab.LocalPair.dll'
foreach ($role in 'host','one') {
    $dir = Join-Path $dest $role
    if ((Get-FileHash -LiteralPath "$dir/$old").Hash -ne $hashes[$old]) { throw "Unexpected pair probe in $role" }
    Remove-Item -LiteralPath "$dir/$old"
    foreach ($name in $extras) {
        Copy-Item -LiteralPath "$dest/build/bin/$name/release/$name.dll" -Destination "$dir/BepInEx/plugins"
    }
}
$hashes.Remove($old)
Copy-Item -LiteralPath "$PSScriptRoot/host.ini.example" -Destination "$dest/host/BepInEx/config/ratlab.advanced.cfg"
Copy-Item -LiteralPath "$dest/one" -Destination "$dest/two" -Recurse
Set-Content -LiteralPath "$dest/two/.probe" -Value 'two' -Encoding ascii
Remove-Item -LiteralPath "$dest/pair.json"
$manifest.maps = [bool]$Maps
$manifest.scope = 'RatLab.LocalTrio'
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$dest/trio.json" -Encoding utf8
& "$PSScriptRoot/run.ps1" -Destination $dest -CheckOnly
