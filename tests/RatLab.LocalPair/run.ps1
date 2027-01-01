#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination, [switch]$CheckOnly, [switch]$RunGoals, [switch]$Pictures, [switch]$ScoutPerf)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'This test requires Windows.' }
$local = (Resolve-Path -LiteralPath $Destination).Path
$pair = Get-Content -LiteralPath "$local/pair.json" -Raw | ConvertFrom-Json -AsHashtable
. "$PSScriptRoot/Release.ps1"
$goals = $pair.scope -ceq 'Expanded39'
if ($ScoutPerf -and ($Pictures -or $goals -or $RunGoals)) { throw 'ScoutPerf requires a standard pair without pictures.' }
if ($Pictures -or $ScoutPerf) {
    . "$PSScriptRoot/../RatLab.LocalTrio/TrioPaths.ps1"
    $local = Resolve-TrioDestination $local
    if ($goals -and $env:RATLAB_GOALS_SCENARIO -cne 'Expanded') { throw 'Alert pictures require Expanded.' }
    if (($local -split '[\\/]') -contains 'steamapps' -or
        @(Get-ChildItem -LiteralPath $local -Recurse -Force -Attributes ReparsePoint).Count) {
        throw 'Use an isolated pair outside Steam and without linked directories.'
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
        (($Pictures -or $ScoutPerf) -and (Test-Path -LiteralPath "$dir/.trio-no-profile")) -or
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
if ($ScoutPerf) {
    # Both probes just matched the same digest. A same-version older pair would ignore
    # the new command-line flag and read the normal profile. Inspect metadata without loading the DLL.
    $pe = [Reflection.PortableExecutable.PEReader]::new([IO.File]::OpenRead("$local/host/BepInEx/plugins/RatLab.LocalPair.dll"))
    try {
        $metadata = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        $methods = foreach ($handle in $metadata.TypeDefinitions) {
            $type = $metadata.GetTypeDefinition($handle)
            if ($metadata.GetString($type.Namespace) -ceq 'RatLab.LocalPair' -and $metadata.GetString($type.Name) -ceq 'PairProbe') {
                foreach ($method in $type.GetMethods()) { $metadata.GetString($metadata.GetMethodDefinition($method).Name) }
            }
        }
        if ('MeasureScout' -cnotin $methods -or 'IsolateProfile' -cnotin $methods -or 'VerifyProfile' -cnotin $methods) {
            throw 'This probe lacks ScoutPerf or profile isolation. Prepare a fresh standard pair.'
        }
    } finally { $pe.Dispose() }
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
        if ($ScoutPerf) { $options += '-pair-scout-perf' }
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
if ($ScoutPerf) {
    $timing = 'fps=\d+\.\d+ avgMs=\d+\.\d+ p50Ms=\d+\.\d+ p95Ms=\d+\.\d+ maxMs=\d+\.\d+ submitMs=\d+\.\d+$'
    foreach ($role in $roles) {
        $lines = Get-Content -LiteralPath "$local/$token-$role.log"
        if ($lines -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin| FAIL ' -or
            @($lines -cmatch "boot token=$token batch=True ").Count -ne 1 -or
            @($lines -cmatch ' CHECKS count=[1-9][0-9]* errors=0 exit=completed$').Count -ne 1) {
            throw "Invalid ScoutPerf run. Inspect $token-$role.log."
        }
        foreach ($round in 1,2) {
            $actor = if (($role -eq 'host') -eq ($round -eq 2)) { 'Chef' } else { 'Scout' }
            $prefix = "\[Pair17\] role=$role round=$round t=\S+ SCOUT"
            if (@($lines -cmatch "$prefix offscreen=640x360 device=\S+ cap=144 vsync=0$").Count -ne 1) {
                throw "Invalid ScoutPerf run settings for $role round $round."
            }
            $samples = @($lines -cmatch "$prefix stage=")
            if ($samples.Count -ne 4) { throw "Expected four ScoutPerf samples for $role round $round." }
            foreach ($stage in 'off','edge','scan','after') {
                $scan = $actor -eq 'Scout' -and $stage -eq 'scan'
                $edge = $actor -eq 'Scout' -and $stage -eq 'edge'
                $sights = if ($stage -eq 'edge') { '[1-9]\d*' } else { '\d+' }
                $sample = @($samples -cmatch " stage=$stage actor=$actor scan=$scan edge=$edge sightPackets=$sights n=[1-9]\d* $timing")
                if ($sample.Count -ne 1) { throw "Missing or invalid $stage sample for $role round $round." }
                Write-Host $sample[0]
            }
        }
    }
    return
}
$checker = if ($goals) { "$PSScriptRoot/../RatLab.GoalsPair" } else { $PSScriptRoot }
& "$checker/Check-PairEvidence.ps1" -HostLog "$local/$token-host.log" -GuestLog "$local/$token-one.log" -Token $token -PluginVersion $version
if ($Pictures) {
    $picturesExpected = if ($goals) { 'host-ovens','one-ovens','one-toilets' }
        else { 'host-intro','host-book','host-skill','one-choice','one-intro','one-skill' }
    foreach ($name in $picturesExpected) {
        if (!(Get-Item -LiteralPath "$gallery/$name.png").Length) { throw "Missing picture: $name" }
    }
}
