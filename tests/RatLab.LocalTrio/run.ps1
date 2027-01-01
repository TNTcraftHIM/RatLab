#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Check')]
param(
    [Parameter(Mandatory)][string]$Destination,
    [ValidateSet('Local','Rush','Cards','Props','Spirit','Angel','Care','LastDraw','Duel','Sign','Door','LateJoin',IgnoreCase=$false)][string]$Scenario = 'Local',
    [ValidateSet('Roles','Tasks','Map','Stock',IgnoreCase=$false)][string]$JoinMode = 'Roles',
    [switch]$Marks,
    [switch]$Miss,
    [switch]$RescueTiming,
    [Parameter(ParameterSetName='Check')][switch]$CheckOnly,
    [Parameter(ParameterSetName='Launch',Mandatory)][switch]$Run
)
$ErrorActionPreference = 'Stop'
if ($PSBoundParameters.ContainsKey('JoinMode') -and $Scenario -cne 'LateJoin') { throw 'Only LateJoin supports -JoinMode.' }
if ($Marks -and $Scenario -cne 'Local') { throw 'Only Local supports -Marks.' }
if ($Miss -and !$Marks) { throw '-Miss requires -Marks.' }
if ($RescueTiming -and $Scenario -cne 'Care') { throw '-RescueTiming requires Care.' }
if (!$IsWindows) { throw 'Use Windows.' }
. "$PSScriptRoot/TrioPaths.ps1"
$dest = Resolve-TrioDestination $Destination
$roles = 'host','one','two'
if (@(Get-ChildItem -LiteralPath $dest -Recurse -Force -Attributes ReparsePoint).Count) { throw 'Refusing linked files.' }
$meta = Get-Content -LiteralPath "$dest/trio.json" -Raw | ConvertFrom-Json -AsHashtable
$version = Get-RatLabVersion
if (!$version -or $meta.scenario -cne $Scenario -or $meta.pluginVersion -cne $version -or
    $meta.package -cne (Get-RatLabReleaseName $version) -or
    $meta.maps -isnot [bool] -or $meta.guestChef -isnot [bool] -or $meta.sha256 -notmatch '^[0-9a-f]{64}$') {
    throw "Expected prepared $Scenario trio for version $version."
}
$case = Get-TrioCase $Scenario $meta.maps $meta.guestChef
if ($meta.scope -cne $case.scope -or !(Test-Path -LiteralPath $case.checker -PathType Leaf)) {
    throw 'Wrong trio scope or missing evidence checker.'
}
$plugins = @('RatLab.API','RatLab.Config','RatLab.QoL','RatLab.Advanced','RatLab.LocalTrio') + $case.extensions
$files = @($plugins | ForEach-Object { "BepInEx/plugins/$_.dll" })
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
    if ($Scenario -ceq 'LateJoin') {
        $rooms = Get-TrioSettings "$dir/BepInEx/config/ratlab.rooms.cfg"
        foreach ($key in 'Mode','Room','Screen') {
            if ($rooms["Match/$key"] -cne '0') { throw "Unexpected $role room setting $key" }
        }
    }
    $template = if ($role -ceq 'host') { $case.hostTemplate } else { $case.guestTemplate }
    $expected = Get-TrioSettings $template
    $actual = Get-TrioSettings "$dir/BepInEx/config/ratlab.advanced.cfg"
    if ($role -ceq 'host') { Assert-TrioHostRules $Scenario $actual }
    foreach ($name in $expected.Keys) {
        if ($actual[$name] -cne $expected[$name]) { throw "Unexpected $role setting: $name" }
    }
}
Write-Host "Verified $Scenario trio guestChef=$($meta.guestChef) for $($meta.package) SHA256=$($meta.sha256) plugins=$version maps=$($meta.maps)"
if (!$Run) { return }
if (Get-Process -Name 'Rat Game' -ErrorAction SilentlyContinue) { throw 'Another game is running. It was left untouched.' }

$token = 'trio17_' + [guid]::NewGuid().ToString('N')
$peers = @{}
try {
    $permit = if ($Scenario -ceq 'LateJoin') { "$($case.permit)-$JoinMode" } else { $case.permit }
    Set-Content -LiteralPath "$dest/$token-permit" -Value $permit -Encoding ascii
    Write-Host "Trio token=$token"
    foreach ($role in $roles) {
        $dir = Join-Path $dest $role
        $options = @('-batchmode','--no-intro','-monitor','2','-ratlab-silent','-noaudio','-screen-fullscreen','0',
            '-screen-width','640','-screen-height','360','-trio-probe',$token,"-trio-case-$($case.id)",
            '-logFile',('"{0}"' -f "$dest/$token-$role.log"))
        if ($Marks) { $options += '-trio-marks' }
        if ($Miss) { $options += '-trio-miss' }
        if ($RescueTiming) { $options += '-trio-rescue' }
        $process = Start-Process -FilePath "$dir/Rat Game.exe" -WorkingDirectory $dir -ArgumentList $options -WindowStyle Hidden -PassThru
        $peers[$role] = $process
        $process.PriorityClass = 'BelowNormal'
        Write-Host "$role PID=$($process.Id)"
    }
    $timer = [Diagnostics.Stopwatch]::StartNew()
    # The duel probe plays four rounds, with a 350-second in-game deadline.
    $timeout = if ($Scenario -ceq 'Duel') { 385 } else { 265 }
    while (@($peers.Values | Where-Object { !$_.HasExited }).Count) {
        if ($timer.Elapsed.TotalSeconds -ge $timeout) { throw "Timeout. See $token logs." }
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
$arguments = @{ Destination = $dest; Token = $token }
if ($Marks) { $arguments.Marks = $true; $arguments.Miss = $Miss }
if ($RescueTiming) { $arguments.RescueTiming = $true }
if ($Scenario -ceq 'LateJoin') { $arguments.JoinMode = $JoinMode }
& $case.checker @arguments
