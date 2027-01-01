#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Check')]
param(
    [Parameter(Mandatory)][string]$Destination,
    [ValidateSet('All','Both','Missing','Maps')][string]$Scenario = 'Both',
    [switch]$Pictures,
    [Parameter(ParameterSetName='Check')][switch]$CheckOnly,
    [Parameter(ParameterSetName='Launch',Mandatory)][switch]$Run
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Windows is required.' }
. "$PSScriptRoot/../RatLab.LocalTrio/TrioPaths.ps1"
$target = Resolve-TrioDestination $Destination
if (@(Get-ChildItem -LiteralPath $target -Recurse -Force -Attributes ReparsePoint).Count) { throw 'Linked fixture path.' }
$manifest = Get-Content -LiteralPath "$target/lobby-pair.json" -Raw | ConvertFrom-Json -AsHashtable
$version = Get-RatLabVersion
if (!$version -or $manifest.scope -cne 'RatLab.LobbyPair' -or $manifest.pluginVersion -cne $version -or
    $manifest.package -cne (Get-RatLabReleaseName $version) -or $manifest.sha256 -notmatch '^[a-f0-9]{64}$' -or
    $manifest.maps -isnot [bool] -or
    $manifest.hashes['Rat Game_Data/Managed/Assembly-CSharp.dll'] -ne '4D2DE415AB31946950F56421CBDE094F543128F13DD0E410EBB43CC107D5025A') {
    throw 'Unexpected lobby fixture or game version.'
}
$plugins = @('API','Config','Advanced','QoL','LobbyPair') | ForEach-Object { "BepInEx/plugins/RatLab.$_.dll" }
if ($Scenario -eq 'Maps' -and !$manifest.maps) { throw 'Prepare a new lobby directory with -Maps first.' }
$core = @($manifest.hashes.Keys -cmatch '^BepInEx/core/[\w.-]+\.dll$')
$fixed = @('Rat Game.exe','UnityPlayer.dll','UnityCrashHandler64.exe','winhttp.dll','doorstop_config.ini',
    'Rat Game_Data/Managed/Assembly-CSharp.dll','Rat Game_Data/Managed/SokLoc.dll')
foreach ($name in $plugins + $fixed + $core + @('BepInEx/core/BepInEx.Preloader.dll','BepInEx/core/0Harmony.dll','BepInEx/core/BepInEx.dll')) {
    if ($manifest.hashes[$name] -cnotmatch '^[A-F0-9]{64}$') { throw "Missing checksum for $name" }
}
function Test-LobbyEndpoint([string]$Role, [string]$Subdir) {
    $dir = Join-Path $target $Subdir
    $missing = $Subdir -ceq 'missing'
    $expected = @($plugins | Where-Object { !$missing -or $_ -cnotmatch 'RatLab\.(Advanced|QoL)\.dll$' })
    if ($Subdir -clike 'maps-*') {
        $expected += @($RatLabMapModules | ForEach-Object { "BepInEx/plugins/$_.dll" })
        if (Test-Path -LiteralPath "$dir/BepInEx/config/RatLab/Layouts/Practice.room") {
            throw "The missing-drawing lobby check requires a clean endpoint: $Subdir"
        }
        $settings = Get-TrioSettings "$dir/BepInEx/config/ratlab.rooms.cfg"
        $selected = if ($Role -ceq 'host') { '0/0/0' } else { '1/2/3' }
        $actual = 'Mode','Room','Screen' | ForEach-Object { $settings["Match/$_"] }
        if (($actual -join '/') -cne $selected) {
            throw "Unexpected map selection $Subdir"
        }
        if ($settings['Match/Layout'] -cne '6' -or $settings['Match/Drawing'] -cne '3') {
            throw "Missing or changed legacy map preset $Subdir"
        }
    }
    if ((Get-Content -LiteralPath "$dir/.probe" -Raw).Trim() -cne $Role -or
        (Test-Path -LiteralPath "$dir/.ratlab-solo") -or (Test-Path -LiteralPath "$dir/.trio-no-profile") -or
        @(Get-ChildItem -LiteralPath "$dir/BepInEx/plugins" -File -Filter '*.dll' -Recurse -Force).Count -ne $expected.Count -or
        @(Get-ChildItem -LiteralPath "$dir/BepInEx/core" -File -Filter '*.dll' -Recurse -Force).Count -ne $core.Count -or
        ((Test-Path -LiteralPath "$dir/BepInEx/patchers") -and
            @(Get-ChildItem -LiteralPath "$dir/BepInEx/patchers" -File -Filter '*.dll' -Recurse -Force).Count)) {
        throw "Invalid endpoint or profile markers: $Subdir"
    }
    foreach ($file in $fixed + $core + $expected) {
        if ((Get-FileHash -LiteralPath "$dir/$file").Hash -cne $manifest.hashes[$file]) { throw "Changed fixture $Subdir/$file" }
    }
    $advanced = "$dir/BepInEx/config/ratlab.advanced.cfg"
    $qol = "$dir/BepInEx/config/ratlab.qol.cfg"
    if ($missing) {
        if ((Test-Path -LiteralPath $advanced) -or (Test-Path -LiteralPath $qol)) { throw 'Unexpected guest settings.' }
        return
    }
    $settings = Get-TrioSettings $advanced
    foreach ($key in 'GoalDoors','GoalCandles','GoalPour','GoalSinks','Puzzles','ShuffleCables','BottleWeight','SafeSum') {
        if ($settings["Match/$key"] -ne 'true') { throw "Missing or changed legacy preset $Subdir/$key" }
    }
    $room = Get-TrioSettings $qol
    $isHost = $Role -ceq 'host'
    $seconds = if ($isHost) { 13 } else { 6 }
    $presses = if ($isHost) { 10 } else { 6 }
    $stun = if ($isHost) { 30 } else { 15 }
    $recall = if ($isHost) { 90 } else { 30 }
    $scanRest = if ($isHost) { 6 } else { 12 }
    $spiritRest = if ($isHost) { 0 } else { 10 }
    $seats = if ($isHost) { 12 } else { 9 }
    if ($settings['Match/Enabled'] -ne "$isHost" -or $settings['Match/Tasks'] -ne "$isHost" -or
        $settings['Match/RandomPhone'] -ne "$isHost" -or $settings['Match/CageCheck'] -ne "$isHost" -or
        $settings['Match/CageHunger'] -ne "$isHost" -or $settings['Match/MoveEmptyCage'] -ne "$isHost" -or
        $settings['Match/GoalOvens'] -ne "$isHost" -or $settings['Match/GoalToilets'] -ne "$isHost" -or
        $settings['Match/GoalHeist'] -ne "$isHost" -or $settings['Match/GoalPaper'] -ne "$isHost" -or $settings['Match/GoalRelight'] -ne "$isHost" -or
        $settings['Match/GoalFlour'] -ne "$isHost" -or $settings['Match/GoalNapkins'] -ne "$isHost" -or
        $settings['Match/Traps'] -ne "$(!$isHost)" -or $settings['Match/PoisonTraps'] -ne "$isHost" -or
        $settings['Match/PoisonSeconds'] -ne $(if ($isHost) { '45' } else { '30' }) -or
        $settings['Match/PoisonAlarm'] -ne "$(!$isHost)" -or $settings['Match/FastPoison'] -ne "$(!$isHost)" -or
        (($settings.ContainsKey('Match/FillRoles') -or !$isHost) -and $settings['Match/FillRoles'] -ne "$isHost") -or
        $settings['Chef/TaskKick'] -ne "$isHost" -or
        $settings['Tarot/Sun'] -ne $(if ($isHost) { '-1' } else { '100' }) -or
        $settings['cloak/Enabled'] -ne "$(!$isHost)" -or $settings['exile/Enabled'] -ne "$(!$isHost)" -or
        $settings['fighter/escape'] -ne "$presses" -or
        $settings['gambler/Enabled'] -ne "$isHost" -or
        $settings['gambler/range'] -ne $(if ($isHost) { '6' } else { '9' }) -or
        $settings['gambler/time'] -ne $(if ($isHost) { '6' } else { '7' }) -or
        $settings['gambler/cooldown'] -ne $(if ($isHost) { '30' } else { '75' }) -or
        $settings['gunslinger/Enabled'] -ne "$(!$isHost)" -or
        $settings['gunslinger/stun'] -ne "$stun" -or
        $settings['gunslinger/recall-cooldown'] -ne "$recall" -or
        $settings['magician/Enabled'] -ne "$(!$isHost)" -or
        $settings['medium/rest'] -ne "$spiritRest" -or
        $settings['scarecrow/duration'] -ne "$seconds" -or
        $settings['scout/rest'] -ne "$scanRest" -or
        $settings['tarot/Enabled'] -ne "$isHost" -or
        $settings['tarot/cooldown'] -ne $(if ($isHost) { '30' } else { '45' }) -or
        $settings['wisp/Enabled'] -ne "$(!$isHost)" -or
        $room['Room/Players'] -ne "$seats") {
        throw "Unexpected settings in $Subdir. Prepare a fresh label if a previous run stopped during a switch."
    }
}
function Invoke-LobbyCase([string]$Mode) {
    $folders = @{ host='host'; one=$(if ($Mode -ceq 'missing') { 'missing' } else { 'one' }) }
    if ($Mode -ceq 'maps') {
        $folders = @{ host='maps-host'; one='maps-one' }
    }
    foreach ($role in 'host','one') { Test-LobbyEndpoint $role $folders[$role] }
    Write-Host "Verified $($manifest.package) mode=$Mode version=$version SHA256=$($manifest.sha256)"
    if (!$Run) { return }
    if (Get-Process -Name 'Rat Game' -ErrorAction SilentlyContinue) { throw 'Another game is open and was left untouched.' }
    $token = 'lobby17_' + [guid]::NewGuid().ToString('N')
    Set-Content -LiteralPath "$target/$token-permit" -Encoding ascii -Value $Mode
    $peers = @{}
    Write-Host "Lobby pair token=$token"
    try {
        foreach ($role in 'host','one') {
            $dir = Join-Path $target $folders[$role]
            $options = @('-batchmode','--no-intro','-monitor','2','-ratlab-silent','-noaudio',
                '-screen-fullscreen','0','-screen-width','640','-screen-height','360','-lobby-probe',$token)
            if ($Mode -ceq 'missing') { $options += '-lobby-missing' }
            if ($Mode -ceq 'maps') { $options += '-lobby-maps' }
            if ($Pictures) { $options += '-lobby-pictures' }
            $options += @('-logFile',('"{0}"' -f "$target/$token-$role.log"))
            $proc = Start-Process -FilePath "$dir/Rat Game.exe" -WorkingDirectory $dir -ArgumentList $options -WindowStyle Hidden -PassThru
            $peers[$role] = $proc
            $proc.PriorityClass = 'BelowNormal'
            Write-Host "$role PID $($proc.Id)"
        }
        $timer = [Diagnostics.Stopwatch]::StartNew()
        while (!$peers.host.HasExited -or !$peers.one.HasExited) {
            if ($timer.Elapsed.TotalSeconds -ge 230) { throw "Timed out. Check $token-*.log" }
            if (($peers.host.HasExited -and $peers.host.ExitCode) -or ($peers.one.HasExited -and $peers.one.ExitCode) -or
                @(Get-ChildItem -LiteralPath $target -Filter "$token-*-abort" -File).Count) { break }
            Start-Sleep -Milliseconds 400
        }
    } finally {
        if (@($peers.Values | Where-Object { !$_.HasExited }).Count) {
            Set-Content -LiteralPath "$target/$token-abort" -Value abort -ErrorAction Continue
        }
        foreach ($role in $peers.Keys) {
            $proc = $peers[$role]
            $exe = [IO.Path]::GetFullPath((Join-Path $target "$($folders[$role])/Rat Game.exe"))
            if (!$proc.WaitForExit(8500) -and $proc.Path -eq $exe) {
                $proc.Kill()
                $null = $proc.WaitForExit(8500)
            }
            Write-Host "$role exit $($proc.ExitCode)"
        }
    }
    if ($peers.Count -ne 2 -or $peers.host.ExitCode -ne 0 -or $peers.one.ExitCode -ne 0) { throw "Lobby pair failed. Check $token-*.log" }
    foreach ($role in 'host','one') { Test-LobbyEndpoint $role $folders[$role] }
    & "$PSScriptRoot/Check-LobbyEvidence.ps1" -Destination $target -Token $token -PluginVersion $version
}
if ($Scenario -in 'All','Both') { Invoke-LobbyCase 'both' }
if ($Scenario -in 'All','Missing') { Invoke-LobbyCase 'missing' }
if ($manifest.maps -and $Scenario -in 'All','Maps') { Invoke-LobbyCase 'maps' }
if (!$Run) { Write-Host 'Only files checked. No games launched.' }
