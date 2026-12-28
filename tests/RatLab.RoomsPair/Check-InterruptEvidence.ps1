#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^rooms17_[a-f0-9]{32}$')][string]$Token,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$PluginVersion
)
$ErrorActionPreference = 'Stop'
$mode = (Get-Content -LiteralPath "$Destination/$Token-permit" -Raw).Trim()
if ($mode -cnotin 'interrupt-return','interrupt-drop','interrupt-bad','interrupt-baddrop') { throw 'Unexpected interrupted loading scenario.' }
$api = if ($mode -cin 'interrupt-drop','interrupt-baddrop') { 'DisconnectAndRestart' } else { 'ReturnToLobbyServerRpc' }
$screen = if ($mode -cin 'interrupt-drop','interrupt-baddrop') { 'menu' } else { 'lobby' }
$same = $screen -ceq 'lobby'
$native = if ($same) { 'GameScreen' } else { 'StartScreen' }
$offered = $mode -cnotin 'interrupt-bad','interrupt-baddrop'
$code = if ($offered) {1000001} else {0}
function Read-UniqueLine([string]$Pattern) {
    $matchesFound = @($lines -cmatch $Pattern)
    if ($matchesFound.Count -ne 1) { throw "$role needs one record for $Pattern" }
    $index = [array]::IndexOf($lines,$matchesFound[0])
    if ($index -le $script:lastIndex) { throw "$role out-of-order loading sequence" }
    $script:lastIndex = $index
    return $matchesFound[0]
}
foreach ($role in 'host','one') {
    $script:lastIndex = -1
    $invalid = !$offered -and $role -ceq 'host'
    $actor = if ($role -ceq 'host') { 'rat' } else { 'chef' }
    $log = Get-Content -LiteralPath "$Destination/$Token-$role.log" -Encoding utf8
    $errors = @($log -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin|\[Rooms17\].* FAIL ')
    if ($errors.Count) { throw "$role runtime errors $($errors | Select-Object -First 3)" }
    $lines = @($log -cmatch "\[Rooms17\] $role r=\d+ ")
    $null = Read-UniqueLine " r=0 boot token=$Token missing=False batch=True loopback=127\.0\.0\.1:27841$"
    $null = Read-UniqueLine " r=0 channel=ratlab\.rooms\.7\.$([regex]::Escape($PluginVersion))$"
    $null = Read-UniqueLine " r=0 advancedChannel=ratlab\.advanced\.v$(([version]$PluginVersion).Build)$"
    $record = Read-UniqueLine " r=0 version=$([regex]::Escape($PluginVersion)) modules=[a-f0-9]{32}(?:,[a-f0-9]{32}){4} rooms=[a-f0-9]{32}$"
    $modules = $record.Substring($record.IndexOf(' modules='))
    if ($role -ceq 'host') { $hostModules=$modules } elseif ($modules -cne $hostModules) { throw 'Different release assemblies.' }
    $null = Read-UniqueLine ' r=0 OK silent, local transport, isolated profile$'
    $null = Read-UniqueLine " r=1 MASK mode=$mode visible=True offered=$offered invalid=$invalid code=$code built=0 active=False lobby=True$"
    if ($role -ceq 'host') {
        $null = Read-UniqueLine " r=1 INTERRUPT api=$api ready=2 pending=True built=0$"
    } elseif (@($lines -cmatch ' INTERRUPT api=').Count) { throw 'Peer initiated the interruption.' }
    $null = Read-UniqueLine " r=1 OBSERVED screen=$native mask=False visible=False waiting=False sync=False active=False$"
    $null = Read-UniqueLine " r=1 CLEAN to=$screen mask=False waiting=False sync=False active=False sameConnection=$same$"
    if (!$same) {
        $null = Read-UniqueLine ' r=2 OK new network session after restart$'
        $session = Read-UniqueLine ' r=2 SESSION index=2 fresh=True guest=[1-9]\d*$'
        $guest = ($session -split ' guest=')[-1]
    } else {
        $guest = '[1-9]\d*'
    }
    $null = Read-UniqueLine " r=2 STOCK role=$actor control=True mask=False waiting=False active=False goals=4$"
    $world = Read-UniqueLine " r=2 identity=native\|$($guest):\d+\|0:\d+\|[A-Za-z]+(?:,[A-Za-z]+){4}\|-?\d+,-?\d+,-?\d+\|-143,130,290\|-535,23,-769$"
    $identity = ($world -split ' identity=')[-1]
    if ($role -ceq 'host') { $hostIdentity = $identity } elseif ($identity -cne $hostIdentity) { throw 'Second round world mismatch.' }
    $null = Read-UniqueLine ' r=2 OK both peers agree on map, stations, players, cards$'
    $null = Read-UniqueLine ' r=2 RETURN count=4 enabled=False shortcut=0$'
    $null = Read-UniqueLine ' r=3 OK clean exit$'
    $null = Read-UniqueLine " r=3 PASS checks=[1-9][0-9]* token=$Token$"
}
Write-Host "Verified $mode, native mask, interruption, teardown and playable next round on both peers."
