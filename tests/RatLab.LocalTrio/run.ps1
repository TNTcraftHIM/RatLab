#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Check')]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Check')][switch]$CheckOnly,
    [Parameter(ParameterSetName='Launch',Mandatory)][switch]$Run
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Use Windows.' }
. "$PSScriptRoot/TrioPaths.ps1"
$dest = Resolve-TrioDestination $Destination
$roles = 'host','one','two'
if (@(Get-ChildItem -LiteralPath $dest -Recurse -Force -Attributes ReparsePoint).Count) { throw 'Refusing linked files.' }
$meta = Get-Content -LiteralPath "$dest/trio.json" -Raw | ConvertFrom-Json -AsHashtable
$version = ([xml](Get-Content -LiteralPath "$PSScriptRoot/../../Directory.Build.props" -Raw)).Project.PropertyGroup.Version
if (!$version -or $meta.scope -cne 'RatLab.LocalTrio' -or $meta.pluginVersion -cne $version -or $meta.maps -isnot [bool] -or
    $meta.sha256 -notmatch '^[0-9a-f]{64}$') { throw "Expected prepared trio for version $version." }

$plugins = 'API','Config','QoL','Advanced','LocalTrio'
if ($meta.maps) { $plugins += 'MapLoader','MapNotes' }
$files = @($plugins | ForEach-Object { "BepInEx/plugins/RatLab.$_.dll" })
$files += 'Rat Game.exe','UnityPlayer.dll','UnityCrashHandler64.exe','Rat Game_Data/Managed/Assembly-CSharp.dll',
    'Rat Game_Data/Managed/SokLoc.dll','winhttp.dll','doorstop_config.ini'
$files += @($meta.hashes.Keys -cmatch '^BepInEx/core/[\w.-]+\.dll$')
if ('BepInEx/core/BepInEx.Preloader.dll' -cnotin $files -or 'BepInEx/core/0Harmony.dll' -cnotin $files) {
    throw 'Incomplete BepInEx manifest.'
}
foreach ($role in $roles) {
    $dir = Join-Path $dest $role
    if ((Get-Content -LiteralPath "$dir/.probe" -Raw).Trim() -cne $role -or
        (Test-Path -LiteralPath "$dir/.ratlab-solo") -or (Test-Path -LiteralPath "$dir/.trio-no-profile") -or
        @(Get-ChildItem -LiteralPath "$dir/BepInEx/plugins" -File -Force -Recurse -Filter '*.dll').Count -ne $plugins.Count -or
        ((Test-Path -LiteralPath "$dir/BepInEx/patchers") -and
            @(Get-ChildItem -LiteralPath "$dir/BepInEx/patchers" -File -Force -Recurse -Filter '*.dll').Count)) {
        throw "Unexpected installation or role: $role"
    }
    foreach ($file in $files) {
        if ((Get-FileHash -LiteralPath "$dir/$file").Hash -cne $meta.hashes[$file]) { throw "Changed $role/$file" }
    }
    $template = if ($role -ceq 'host') { 'host.ini.example' } else { '../RatLab.LocalPair/one.ini.example' }
    $expected = Get-TrioSettings "$PSScriptRoot/$template"
    $actual = Get-TrioSettings "$dir/BepInEx/config/ratlab.advanced.cfg"
    foreach ($name in $expected.Keys) {
        if ($actual[$name] -cne $expected[$name]) { throw "Unexpected $role setting: $name" }
    }
}
Write-Host "Verified trio for $($meta.package) SHA256=$($meta.sha256) plugins=$version maps=$($meta.maps)"
if (!$Run) { return }
if (Get-Process -Name 'Rat Game' -ErrorAction SilentlyContinue) { throw 'Another game is running. It was left untouched.' }

$token = 'trio16_' + [guid]::NewGuid().ToString('N')
$mode = if ($meta.maps) { 'maps' } else { 'plain' }
$peers = @{}
try {
    Set-Content -LiteralPath "$dest/$token-permit" -Value $mode -Encoding ascii
    Write-Host "Trio token=$token"
    foreach ($role in $roles) {
        $dir = Join-Path $dest $role
        $options = @('-batchmode','--no-intro','-monitor','2','-ratlab-silent','-noaudio','-screen-fullscreen','0',
            '-screen-width','640','-screen-height','360','-trio-probe',$token,'-logFile',('"{0}"' -f "$dest/$token-$role.log"))
        $process = Start-Process -FilePath "$dir/Rat Game.exe" -WorkingDirectory $dir -ArgumentList $options -WindowStyle Hidden -PassThru
        $peers[$role] = $process
        $process.PriorityClass = 'BelowNormal'
        Write-Host "$role PID=$($process.Id)"
    }
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while (@($peers.Values | Where-Object { !$_.HasExited }).Count) {
        if ($timer.Elapsed.TotalSeconds -ge 265) { throw "Timeout. See $token logs." }
        if (@($peers.Values | Where-Object { $_.HasExited -and $_.ExitCode -ne 0 }).Count -or
            @(Get-ChildItem -LiteralPath $dest -Filter "$token-*-abort" -File).Count) { break }
        Start-Sleep -Milliseconds 450
    }
} finally {
    if (@($peers.Values | Where-Object { !$_.HasExited }).Count) {
        Set-Content -LiteralPath "$dest/$token-abort" -Value abort -ErrorAction Continue
    }
    foreach ($role in $peers.Keys) {
        # Only terminate the exact process handles launched above, after an orderly quit attempt.
        $proc = $peers[$role]
        if (!$proc.WaitForExit(8500) -and $proc.Path -eq (Join-Path $dest "$role/Rat Game.exe")) {
            $proc.Kill()
            $null = $proc.WaitForExit(8500)
        }
        Write-Host "$role exit=$($proc.ExitCode)"
    }
}
if ($peers.Count -ne 3 -or @($peers.Values | Where-Object { $_.ExitCode -ne 0 }).Count) {
    throw "Trio ended early. Inspect $dest/$token-*.log."
}
& "$PSScriptRoot/Check-TrioEvidence.ps1" -Destination $dest -Token $token
