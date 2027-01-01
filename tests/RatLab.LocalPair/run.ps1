#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination, [switch]$CheckOnly, [switch]$RunGoals, [switch]$Pictures)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'This test requires Windows.' }
$local = (Resolve-Path -LiteralPath $Destination).Path
$pair = Get-Content -LiteralPath "$local/pair.json" -Raw | ConvertFrom-Json -AsHashtable
. "$PSScriptRoot/Release.ps1"
$goals = $pair.scope -ceq 'Expanded39'
if ($Pictures) {
    . "$PSScriptRoot/../RatLab.LocalTrio/TrioPaths.ps1"
    $local = Resolve-TrioDestination $local
    if ($goals -and $env:RATLAB_GOALS_SCENARIO -cne 'Expanded') { throw 'Alert pictures require Expanded.' }
    if (($local -split '[\\/]') -contains 'steamapps' -or
        @(Get-ChildItem -LiteralPath $local -Recurse -Force -Attributes ReparsePoint).Count) {
        throw 'Pictures require an isolated pair outside Steam and without linked directories.'
    }
}
if ($goals) {
    . "$PSScriptRoot/../RatLab.LocalTrio/TrioPaths.ps1"
    . "$PSScriptRoot/../RatLab.GoalsPair/Fixture.ps1"
    Test-GoalsFixture $local $pair
} elseif ($RunGoals -or (Test-Path -LiteralPath "$local/expanded.json")) {
    throw 'Expected an expanded goals pair. Prepare a fresh fixture.'
}
$version = Get-RatLabVersion
if (!$version -or $pair.pluginVersion -cne $version -or $pair.package -cne (Get-RatLabReleaseName $version) -or
    $pair.sha256 -cnotmatch '^[A-F0-9]{64}$') {
    throw "Expected plugin version $version. Prepare a fresh pair from the matching package."
}
$token = 'pair17_' + [guid]::NewGuid().ToString('N')
$roles = 'host','one'
$plugins = 'API','Config','QoL','Advanced','LocalPair' | ForEach-Object { "BepInEx/plugins/RatLab.$_.dll" }
$expected = $plugins + @('Rat Game.exe','Rat Game_Data/Managed/Assembly-CSharp.dll','winhttp.dll','doorstop_config.ini')
$expected += @($pair.hashes.Keys -cmatch '^BepInEx/core/[A-Za-z0-9_.-]+\.dll$')
if ('BepInEx/core/BepInEx.Preloader.dll' -cnotin $expected) { throw 'Missing loader manifest.' }
foreach ($role in $roles) {
    $dir = Join-Path $local $role
    if ((Get-Content -LiteralPath "$dir/.probe" -Raw).Trim() -cne $role -or
        ($Pictures -and (Test-Path -LiteralPath "$dir/.trio-no-profile")) -or
        (Test-Path -LiteralPath "$dir/.ratlab-solo") -or
        ((Get-Item -LiteralPath $dir).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        !(Test-Path -LiteralPath "$dir/BepInEx/config/ratlab.advanced.cfg") -or
        @(Get-ChildItem -LiteralPath "$dir/BepInEx/plugins" -File -Filter '*.dll' -Recurse).Count -ne $plugins.Count) {
        throw "Unexpected test directory: $role"
    }
    foreach ($file in $expected) {
        if ((Get-FileHash -LiteralPath "$dir/$file").Hash -ne $pair.hashes[$file]) { throw "Changed file: $role/$file" }
    }
}
Write-Host "Verified pair files for $($pair.package) plugins=$version SHA256=$($pair.sha256)"
if ($CheckOnly -or ($goals -and !$RunGoals)) { return }
Write-Host "Pair token=$token"
if (Get-Process -Name 'Rat Game' -ErrorAction SilentlyContinue) { throw 'Another game is open. Its process was left untouched.' }
if ($Pictures) {
    $gallery = (New-Item -ItemType Directory -Path (Join-Path $local $token)).FullName
    Write-Host "HUD pictures: $gallery"
}
if ($goals) { Set-Content -LiteralPath "$local/$token-permit" -Encoding ascii -Value 'Expanded39' }
$timeout = if ($goals -and $env:RATLAB_GOALS_SCENARIO -ceq 'Kick') { 568 } elseif ($goals) { 328 } else { 276 }
$peers = @{}
try {
    foreach ($role in $roles) {
        $dir = Join-Path $local $role
        $options = @('-batchmode','--no-intro','-monitor','2','-ratlab-silent','-noaudio','-screen-fullscreen','0',
            '-screen-width','640','-screen-height','360','-local-probe',$token,'-logFile',('"{0}"' -f "$local/$token-$role.log"))
        if ($Pictures) { $options += '-pair-pictures' }
        $proc = Start-Process -FilePath "$dir/Rat Game.exe" -WorkingDirectory $dir -ArgumentList $options -WindowStyle Hidden -PassThru
        $peers[$role] = $proc
        $proc.PriorityClass = 'BelowNormal'
        Write-Host "$role PID $($proc.Id)"
    }
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while (!$peers.host.HasExited -or !$peers.one.HasExited) {
        if ($timer.Elapsed.TotalSeconds -ge $timeout) { throw 'Pair timed out.' }
        if (($peers.host.HasExited -and $peers.host.ExitCode) -or ($peers.one.HasExited -and $peers.one.ExitCode)) { break }
        Start-Sleep -Milliseconds 450
    }
} finally {
    if ($peers.Values | Where-Object { !$_.HasExited }) {
        Set-Content -LiteralPath "$local/$token-abort" -Value abort -ErrorAction Continue
    }
    foreach ($role in $peers.Keys) {
        # Only the process handles returned above. Never terminate a process by name.
        $proc = $peers[$role]
        if (!$proc.WaitForExit(8000) -and $proc.Path -eq (Join-Path $local "$role/Rat Game.exe")) {
            $proc.Kill()
            $null = $proc.WaitForExit(8000)
        }
        Write-Host "$role exit $($proc.ExitCode)"
    }
}
if ($peers.host.ExitCode -ne 0 -or $peers.one.ExitCode -ne 0) { throw "Pair failed. Inspect $token-*.log." }
$checker = if ($goals) { "$PSScriptRoot/../RatLab.GoalsPair" } else { $PSScriptRoot }
& "$checker/Check-PairEvidence.ps1" -HostLog "$local/$token-host.log" -GuestLog "$local/$token-one.log" -Token $token -PluginVersion $version
if ($Pictures) {
    $picturesExpected = if ($goals) { 'host-ovens','one-ovens','one-toilets' }
        else { 'host-intro','host-book','host-skill','one-choice','one-intro','one-skill' }
    foreach ($name in $picturesExpected) {
        if (!(Get-Item -LiteralPath "$gallery/$name.png").Length) { throw "Missing picture: $name" }
    }
}
