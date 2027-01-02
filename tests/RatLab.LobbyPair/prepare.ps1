#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Package,
    [Parameter(Mandatory)][string]$Destination,
    [string]$GameDir = $env:RATLAB_GAME_DIR,
    [string]$LoaderArchive,
    [switch]$Maps,
    [switch]$MapsOnly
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
if (!$MapsOnly) {
    Copy-Item -LiteralPath "$dest/one" -Destination "$dest/missing" -Recurse
    foreach ($part in 'Advanced','QoL') {
        Move-Item -LiteralPath "$dest/missing/BepInEx/plugins/RatLab.$part.dll" -Destination $inputs
    }
}
foreach ($role in 'host','one') {
    $isHost = $role -ceq 'host'
    $seconds = if ($isHost) { 13 } else { 6 }
    # Seed the host's older saved settings. They must survive loading until the host opts in.
    $presses = if ($isHost) { 10 } else { 6 }
    $stun = if ($isHost) { 30 } else { 15 }
    $recall = if ($isHost) { 90 } else { 30 }
    $scanRest = if ($isHost) { 6 } else { 12 }
    $spiritRest = if ($isHost) { 0 } else { 10 }
    $seats = if ($isHost) { 12 } else { 9 }
    $cfg = "$dest/$role/BepInEx/config"
    Set-Content -LiteralPath "$cfg/ratlab.advanced.cfg" -Encoding ascii -Value @(
        '[Match]',"Enabled = $isHost","Tasks = $isHost","RandomPhone = $isHost","CageCheck = $isHost",
        "Traps = $(!$isHost)","PoisonTraps = $isHost","PoisonSeconds = $(if ($isHost) { 45 } else { 30 })",
        "CageHunger = $isHost","MoveEmptyCage = $isHost",
        "PoisonAlarm = $(!$isHost)","FastPoison = $(!$isHost)",
        # Exercise the new default on the host and preserve the guest's explicit opt-out.
        $(if (!$isHost) { 'FillRoles = false' }),
        "GoalOvens = $isHost","GoalToilets = $isHost","GoalHeist = $isHost","GoalPaper = $isHost","GoalRelight = $isHost",
        "GoalFlour = $isHost","GoalNapkins = $isHost",
        # Old presets must survive a save without registering any of these controls.
        'GoalDoors = true','GoalCandles = true','GoalPour = true','GoalSinks = true',
        'Puzzles = true','ShuffleCables = true','BottleWeight = true','SafeSum = true',
        '[Chef]',"TaskKick = $isHost",
        '[Tarot]',"Sun = $(if ($isHost) { -1 } else { 100 })",
        '[cloak]',"Enabled = $(!$isHost)",
        '[exile]',"Enabled = $(!$isHost)",
        '[fighter]',"escape = $presses",
        '[gambler]',"Enabled = $isHost","range = $(if ($isHost) { 6 } else { 9 })",
        "time = $(if ($isHost) { 6 } else { 7 })","cooldown = $(if ($isHost) { 30 } else { 75 })",
        '[gunslinger]',"Enabled = $(!$isHost)","stun = $stun","recall-cooldown = $recall",
        '[magician]',"Enabled = $(!$isHost)",
        '[medium]',"rest = $spiritRest",
        '[scarecrow]',"duration = $seconds",
        '[scout]',"rest = $scanRest",
        '[shepherd]',$(if (!$isHost) { 'report-cd = 23' }),
        '[tarot]',"Enabled = $isHost","cooldown = $(if ($isHost) { 30 } else { 45 })",
        '[wisp]',"Enabled = $(!$isHost)")
    Set-Content -LiteralPath "$cfg/ratlab.qol.cfg" -Encoding ascii -Value @('[Room]',"Players = $seats")
}
if ($Maps -or $MapsOnly) {
    foreach ($role in 'host','one') {
        $dir = "$dest/maps-$role"
        if ($MapsOnly) {
            # Reuse the verified pair just created above. Only rename siblings in this new fixture.
            $fresh = Get-Item -LiteralPath "$dest/$role"
            if ($fresh.Parent.FullName -ne $dest -or ($fresh.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Test-Path -LiteralPath $dir) -or (Get-Content -LiteralPath "$($fresh.FullName)/.probe" -Raw).Trim() -cne $role) {
                throw "Unexpected fresh endpoint: $role"
            }
            Rename-Item -LiteralPath $fresh.FullName -NewName "maps-$role"
        } else {
            Copy-Item -LiteralPath "$dest/$role" -Destination $dir -Recurse
        }
        $values = if ($role -ceq 'host') { 'Mode = 0','Room = 0','Screen = 0' }
            else { 'Mode = 1','Room = 2','Screen = 3' }
        # Retired map keys must survive a save without registering any controls.
        $values += 'Layout = 6','Drawing = 3'
        Set-Content -LiteralPath "$dir/BepInEx/config/ratlab.rooms.cfg" -Value (@('[Match]') + $values) -Encoding ascii
    }
    . "$pair/Release.ps1"
    Copy-RatLabMapPlugins -Package $Package -Manifest $manifest -Endpoints "$dest/maps-host","$dest/maps-one"
}
$manifest.maps = $Maps -or $MapsOnly
$manifest.scope = 'RatLab.LobbyPair'
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$dest/lobby-pair.json" -Encoding utf8
$scenario = if ($MapsOnly) { 'Maps' } else { 'All' }
& "$PSScriptRoot/run.ps1" -Destination $dest -Scenario $scenario -CheckOnly
