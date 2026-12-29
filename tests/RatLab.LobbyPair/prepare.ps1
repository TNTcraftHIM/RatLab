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
$pair = "$PSScriptRoot/../RatLab.LocalPair"
$base = Get-Item -LiteralPath $Package
if ($base.Name -cmatch '-WithMaps(?:-Update)?\.zip$') {
    $Maps = $true
    $Package = Join-Path $base.DirectoryName ($base.Name.Replace('-WithMaps',''))
}
if ($Maps) {
    $mapName = ([IO.Path]::GetFileName($Package) -creplace '(-Update)?\.zip$','-WithMaps$1.zip')
    $mapFile = Get-Item -LiteralPath (Join-Path $base.DirectoryName $mapName)
    $escaped = [regex]::Escape($mapName)
    $sums = @(Get-Content -LiteralPath "$($base.DirectoryName)/SHA256SUMS.txt" | Where-Object { $_ -cmatch "^[a-fA-F0-9]{64}  $escaped$" })
    if ($sums.Count -ne 1) { throw 'Expected one checksum for the matching WithMaps package.' }
}
& "$pair/prepare.ps1" -Package $Package -Destination $dest -GameDir $game -LoaderArchive $LoaderArchive
& "$pair/run.ps1" -Destination $dest -CheckOnly
$manifest = Get-Content -LiteralPath "$dest/pair.json" -Raw | ConvertFrom-Json -AsHashtable
$version = [version]$manifest.pluginVersion
if ($version.Revision -lt 0) { $version = [version]"$version.0" }
$name = 'RatLab.LobbyPair'
& dotnet build "$PSScriptRoot/$name.csproj" -c Release --nologo -m:1 -p:UseSharedCompilation=false -p:NuGetAudit=false "-p:GameDir=$game" --artifacts-path "$dest/build" --source $PSScriptRoot
if ($LASTEXITCODE) { throw 'Lobby probe build failed.' }
$file = "$dest/build/bin/$name/release/$name.dll"
$actual = [Reflection.AssemblyName]::GetAssemblyName($file)
if ($actual.Version -ne $version -or $actual.Name -cne $name) { throw "Wrong assembly: $actual" }
$hashes = $manifest.hashes
$hashes["BepInEx/plugins/$name.dll"] = (Get-FileHash -LiteralPath $file).Hash
foreach ($part in 'UnityPlayer.dll','UnityCrashHandler64.exe','Rat Game_Data/Managed/SokLoc.dll') {
    $hashes[$part] = (Get-FileHash -LiteralPath "$game/$part").Hash
}

# All changes below are confined to the newly prepared copies. Archive the LocalPair inputs outside the plugin paths.
$inputs = (New-Item -ItemType Directory -Path "$dest/build/input").FullName
$old = 'BepInEx/plugins/RatLab.LocalPair.dll'
foreach ($role in 'host','one') {
    $dir = Join-Path $dest $role
    if ((Get-FileHash -LiteralPath "$dir/$old").Hash -ne $hashes[$old]) { throw "Unexpected pair probe in $role" }
    Move-Item -LiteralPath "$dir/$old" -Destination "$inputs/$role-LocalPair.dll"
    Move-Item -LiteralPath "$dir/BepInEx/config/ratlab.advanced.cfg" -Destination "$inputs/$role-advanced.cfg"
    Copy-Item -LiteralPath $file -Destination "$dir/BepInEx/plugins"
}
$hashes.Remove($old)
Move-Item -LiteralPath "$dest/pair.json" -Destination "$inputs/pair.json"
Copy-Item -LiteralPath "$dest/one" -Destination "$dest/missing" -Recurse
foreach ($part in 'Advanced','QoL') {
    Move-Item -LiteralPath "$dest/missing/BepInEx/plugins/RatLab.$part.dll" -Destination $inputs
}
foreach ($role in 'host','one') {
    $isHost = $role -ceq 'host'
    $seconds = if ($isHost) { 13 } else { 6 }
    $presses = if ($isHost) { 10 } else { 6 }
    $seats = if ($isHost) { 12 } else { 9 }
    $cfg = "$dest/$role/BepInEx/config"
    Set-Content -LiteralPath "$cfg/ratlab.advanced.cfg" -Encoding ascii -Value @(
        '[Match]',"Enabled = $isHost","Tasks = $isHost","Traps = $(!$isHost)",
        "PoisonAlarm = $(!$isHost)","GoalPriority = $(!$isHost)","GoalOvens = $isHost","GoalToilets = $isHost",
        # Old presets must survive a save without registering any of these controls.
        'GoalDoors = true','GoalCandles = true','GoalPour = true','GoalSinks = true',
        'Puzzles = true','ShuffleCables = true','BottleWeight = true','SafeSum = true',
        '[Chef]',"Cloak = $(!$isHost)","Gunslinger = $(!$isHost)",
        '[Skills]',"Scarecrow = $seconds","FighterTugs = $presses",'[Rats]',"Magician = $(!$isHost)","Wisp = $(!$isHost)")
    Set-Content -LiteralPath "$cfg/ratlab.qol.cfg" -Encoding ascii -Value @('[Room]',"Players = $seats")
}
if ($Maps) {
    # Reuse the checked four-plugin endpoints. Only the six-plugin pair loads the two extensions.
    $stream = $mapFile.OpenRead()
    try {
        $manifest.mapsSha256 = (Get-FileHash -InputStream $stream).Hash
        if ($manifest.mapsSha256 -ne $sums[0].Substring(0,64)) { throw 'WithMaps ZIP checksum mismatch.' }
        $stream.Position = 0
        $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Read)
        try {
            $entries = @($zip.Entries | Where-Object { $_.FullName -like 'BepInEx/plugins/*' })
            $files = 'API','Config','Advanced','QoL','MapLoader','Rooms' | ForEach-Object { "BepInEx/plugins/RatLab.$_.dll" }
            if ($entries.Count -ne 6 -or @($files | Where-Object { $_ -cnotin $entries.FullName }).Count) { throw 'Expected exactly six plugins.' }
            foreach ($entry in $entries) {
                $data = $entry.Open()
                try { $sha = (Get-FileHash -InputStream $data).Hash }
                finally { $data.Dispose() }
                if ($hashes.ContainsKey($entry.FullName)) {
                    if ($hashes[$entry.FullName] -cne $sha) { throw "Different core plugin in $mapName $($entry.FullName)" }
                } else {
                    $output = Join-Path $inputs $entry.Name
                    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $output)
                    $identity = [Reflection.AssemblyName]::GetAssemblyName($output)
                    if ($identity.Version -ne $version -or "$($identity.Name).dll" -cne $entry.Name) { throw "Wrong extension $identity" }
                    $hashes[$entry.FullName] = $sha
                }
            }
        } finally { $zip.Dispose() }
    } finally { $stream.Dispose() }
    foreach ($role in 'host','one') {
        $dir = "$dest/maps-$role"
        Copy-Item -LiteralPath "$dest/$role" -Destination $dir -Recurse
        Copy-Item -LiteralPath "$inputs/RatLab.MapLoader.dll","$inputs/RatLab.Rooms.dll" -Destination "$dir/BepInEx/plugins"
        $values = if ($role -ceq 'host') { 'Mode = 0','Room = 0','Layout = 0','Drawing = 0','Screen = 0' }
            else { 'Mode = 2','Room = 2','Layout = 6','Drawing = 3','Screen = 3' }
        Set-Content -LiteralPath "$dir/BepInEx/config/ratlab.rooms.cfg" -Value (@('[Match]') + $values) -Encoding ascii
    }
    $manifest.mapsPackage = $mapName
}
$manifest.maps = [bool]$Maps
$manifest.scope = 'RatLab.LobbyPair'
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$dest/lobby-pair.json" -Encoding utf8
& "$PSScriptRoot/run.ps1" -Destination $dest -Scenario All -CheckOnly
