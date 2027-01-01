#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Prepare')]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory,ParameterSetName='Prepare')][string]$Package,
    [Parameter(ParameterSetName='Prepare')][string]$LoaderArchive,
    [Parameter(Mandatory,ParameterSetName='Build')][switch]$BuildOnly,
    [string]$GameDir = $env:RATLAB_GAME_DIR,
    [ValidateSet('Local','Rush','Rooms','Cards','Props','Spirit','Angel','Care','LastDraw','Duel','LateJoin',IgnoreCase=$false)][string]$Scenario = 'Local',
    [switch]$Maps,
    [switch]$GuestChef
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or !$GameDir) { throw 'Use Windows and set RATLAB_GAME_DIR or pass -GameDir.' }
. "$PSScriptRoot/TrioPaths.ps1"
$repo = (Resolve-Path -LiteralPath "$PSScriptRoot/../..").Path
$dest = Resolve-TrioDestination $Destination
$game = (Resolve-Path -LiteralPath $GameDir).Path.TrimEnd('\')
if ((Test-Path -LiteralPath $dest) -or $dest.StartsWith("$game\", [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose a new directory outside the game installation.'
}
$rooms = $Scenario -cin 'Rooms','LateJoin'
$mapsEnabled = $rooms -or $Maps
$case = Get-TrioCase $Scenario $mapsEnabled $GuestChef
Assert-TrioHostRules $Scenario (Get-TrioSettings $case.hostTemplate)
$version = Get-RatLabVersion

if ($BuildOnly) {
    if ((Get-FileHash -LiteralPath "$game/Rat Game_Data/Managed/Assembly-CSharp.dll").Hash -ne
        '4D2DE415AB31946950F56421CBDE094F543128F13DD0E410EBB43CC107D5025A') {
        throw 'This fixture requires the stock game Build 27255890.'
    }
} else {
    foreach ($name in 'Rat Game_Data','D3D12','MonoBleedingEdge') {
        $inputDir = Get-Item -LiteralPath "$game/$name"
        if (($inputDir.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            @(Get-ChildItem -LiteralPath $inputDir.FullName -Recurse -Force -Attributes ReparsePoint).Count) {
            throw "Unexpected link in game input: $name"
        }
    }
    # The normal pair entry verifies the package, loader, stock game and two fresh clients.
    $pair = "$PSScriptRoot/../RatLab.LocalPair"
    & "$pair/prepare.ps1" -Package $Package -Destination $dest -GameDir $game -LoaderArchive $LoaderArchive
    & "$pair/run.ps1" -Destination $dest -CheckOnly
    $manifest = Get-Content -LiteralPath "$dest/pair.json" -Raw | ConvertFrom-Json -AsHashtable
    if ($manifest.pluginVersion -cne $version) { throw 'Pair and trio versions differ.' }
}

function Build-TrioFixture([string]$Project) {
    & dotnet build $Project -c Release --nologo -m:1 -p:UseSharedCompilation=false -p:NuGetAudit=false `
        "-p:GameDir=$game" "-p:TrioScenario=$Scenario" "-p:GuestChef=$([bool]$GuestChef)" `
        --artifacts-path "$dest/build" --source $PSScriptRoot
    if ($LASTEXITCODE) { throw "Could not build $Project" }
}
Build-TrioFixture "$PSScriptRoot/RatLab.LocalTrio.csproj"
if ($Scenario -ceq 'Rooms' -and $BuildOnly) {
    Build-TrioFixture "$repo/extensions/RatLab.Rooms/RatLab.Rooms.csproj"
} elseif (!$rooms -and $Maps) {
    Build-TrioFixture "$repo/extensions/RatLab.MapLoader/Example/RatLab.MapNotes.csproj"
}
# Only test code is taken from local builds when preparing a release fixture.
$extras = @('RatLab.LocalTrio')
if ($BuildOnly -and $Scenario -cne 'LateJoin') { $extras += $case.extensions }
elseif (!$rooms -and $Maps) { $extras += 'RatLab.MapNotes' }
$built = @{}
foreach ($name in $extras) {
    $file = "$dest/build/bin/$name/release/$name.dll"
    $actual = [Reflection.AssemblyName]::GetAssemblyName($file)
    if ($actual.Version -ne [version]"$version.0" -or $actual.Name -cne $name) { throw "Wrong assembly: $actual" }
    $built["BepInEx/plugins/$name.dll"] = (Get-FileHash -LiteralPath $file).Hash
}
Write-Host "Built $Scenario guestChef=$([bool]$GuestChef) maps=$mapsEnabled in $dest/build"
if ($BuildOnly) { return }

$hashes = $manifest.hashes
foreach ($path in $built.Keys) { $hashes[$path] = $built[$path] }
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
if ($mapsEnabled) {
    Copy-RatLabMapPlugins -Package $Package -Manifest $manifest -Endpoints "$dest/host","$dest/one" -LoaderOnly:(!$rooms)
}
Copy-Item -LiteralPath $case.hostTemplate -Destination "$dest/host/BepInEx/config/ratlab.advanced.cfg"
Copy-Item -LiteralPath $case.guestTemplate -Destination "$dest/one/BepInEx/config/ratlab.advanced.cfg"
Copy-Item -LiteralPath "$dest/one" -Destination "$dest/two" -Recurse
Set-Content -LiteralPath "$dest/two/.probe" -Value 'two' -Encoding ascii
if ($rooms) {
    foreach ($role in 'host','one','two') {
        Copy-Item -LiteralPath "$($case.root)/rooms.ini.example" -Destination "$dest/$role/BepInEx/config/ratlab.rooms.cfg"
    }
}
Remove-Item -LiteralPath "$dest/pair.json"
$manifest.scenario = $Scenario
$manifest.guestChef = [bool]$GuestChef
$manifest.maps = $mapsEnabled
$manifest.scope = $case.scope
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$dest/trio.json" -Encoding utf8
& "$PSScriptRoot/run.ps1" -Scenario $Scenario -Destination $dest -CheckOnly
