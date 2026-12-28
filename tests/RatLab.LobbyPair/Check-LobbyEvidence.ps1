#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^lobby16_[a-f0-9]{32}$')][string]$Token,
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$PluginVersion
)
$ErrorActionPreference = 'Stop'
$dir = (Resolve-Path -LiteralPath $Destination).Path
if (!$PluginVersion) {
    $PluginVersion = (Get-Content -LiteralPath "$dir/lobby-pair.json" -Raw | ConvertFrom-Json).pluginVersion
    if (!$PluginVersion) { throw 'Set -PluginVersion for standalone log checks.' }
}
$mode = (Get-Content -LiteralPath "$dir/$Token-permit" -Raw).Trim()
if ($mode -cnotin 'both','missing') { throw 'Unexpected lobby scenario.' }
$full = "ratlab.advanced=$PluginVersion|ratlab.api=$PluginVersion|ratlab.config=$PluginVersion|ratlab.qol=$PluginVersion"
$guest = if ($mode -ceq 'both') { $full } else { "ratlab.api=$PluginVersion|ratlab.config=$PluginVersion" }
$status = if ($mode -ceq 'both') { 'match' } else { 'missing' }
$digests = @{}
function Get-LobbyDigest([string]$Value) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Value))).Replace('-','') }
    finally { $sha.Dispose() }
}
function Get-LobbyRecord([string]$Pattern) {
    $matchesForPattern = @($lines -cmatch $Pattern)
    if ($matchesForPattern.Count -ne 1) { throw "$role expected one record matching $Pattern" }
    return $matchesForPattern[0]
}
foreach ($role in 'host','one') {
    $log = Get-Content -LiteralPath "$dir/$Token-$role.log" -Encoding utf8
    $errors = @($log -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin|\[Lobby16\].* FAIL ')
    if ($errors.Count) { throw "$role errors $($errors | Select-Object -First 3)" }
    $lines = @($log -cmatch "\[Lobby16\] $role ")
    $local = if ($role -ceq 'host') { $full } else { $guest }
    $screen = if ($role -ceq 'host') { 'LobbySettingsScreen readonly=False' } else { 'PauseScreen readonly=True' }
    $null = Get-LobbyRecord " boot token=$Token mode=$mode batch=True loopback=127\.0\.0\.1:27841$"
    $null = Get-LobbyRecord ' OK offline silent isolated$'
    $null = Get-LobbyRecord ' OK native names host and one$'
    $null = Get-LobbyRecord " reports local=$([regex]::Escape($local)) host=$([regex]::Escape($full)) one=$([regex]::Escape($guest))$"
    $null = Get-LobbyRecord ' OK visible lobby note$'
    $null = Get-LobbyRecord " f8 screen=$screen$"
    $null = Get-LobbyRecord " roster host=match one=$status names=host,one version=$([regex]::Escape($PluginVersion))$"
    $null = Get-LobbyRecord ' OK host module details$'
    $null = Get-LobbyRecord ' OK guest module details$'
    foreach ($stage in 'before','on','restored') {
        $line = Get-LobbyRecord " snapshot=$stage "
        if ($line -cnotmatch ' sha256=(?<hash>[A-F0-9]{64}) bytes=(?<length>[1-9][0-9]*)$') { throw "Malformed snapshot $stage" }
        $digests["$role-$stage"] = $Matches.hash
        $rules = [IO.File]::ReadAllText("$dir/$Token-$role-rules-$stage.txt")
        if ($Matches.length -ne [Text.Encoding]::UTF8.GetByteCount($rules).ToString() -or
            $digests["$role-$stage"] -cne (Get-LobbyDigest $rules)) { throw "Snapshot evidence lost $role-$stage" }
        $bit = if ($stage -ceq 'on') { '1' } else { '0' }
        if ($rules -cnotmatch "(?m)^B\t隐身鬼\t$bit\r?$" -or $rules -cnotmatch '(?m)^N\t稻草人时长\t13\t1\r?$') {
            throw "Unexpected host rules $role-$stage"
        }
    }
    $null = Get-LobbyRecord ' OK home enabled$'
    $null = Get-LobbyRecord ' OK rats magician off$'
    $null = Get-LobbyRecord ' OK map traps off$'
    $null = Get-LobbyRecord ' OK chef skills scarecrow 13$'
    $null = Get-LobbyRecord ' OK chef cloak off$'
    $null = Get-LobbyRecord ' OK chef cloak on$'
    $null = Get-LobbyRecord ' OK chef cloak restored$'
    $null = Get-LobbyRecord ' OK f8 closed and note restored$'
    $null = Get-LobbyRecord ' OK wall shows Use prompt$'
    $null = Get-LobbyRecord ' OK wall Use opened correct panel$'
    $null = Get-LobbyRecord ' OK lobby state released$'
    $null = Get-LobbyRecord ' OK profile still isolated$'
    $null = Get-LobbyRecord " PASS checks=[1-9]\d* token=$Token$"
    if ($role -ceq 'one') {
        $null = Get-LobbyRecord ' OK original pause controls hidden$'
        $null = Get-LobbyRecord ' OK ordinary pause restored$'
        $null = Get-LobbyRecord ' OK guest close restored pause layout$'
        $null = Get-LobbyRecord ' OK guest controls navigation only$'
        $null = Get-LobbyRecord ' OK guest config unchanged writes=0$'
        $before = [IO.File]::ReadAllText("$dir/$Token-one-config-before.txt")
        $after = [IO.File]::ReadAllText("$dir/$Token-one-config-after.txt")
        if ($before -cne $after -or ($mode -ceq 'both' -and
            ($before -cnotmatch 'ratlab\.advanced\.cfg:' -or $before -cnotmatch 'ratlab\.qol\.cfg:'))) { throw 'Guest config changed.' }
        $hash = Get-LobbyDigest $before
        $null = Get-LobbyRecord " guest writes=0 baseline=$hash final=$hash$"
        foreach ($edge in 'on','restored') {
            $line = Get-LobbyRecord " sync=$edge "
            if ($line -cnotmatch ' elapsedMs=(?<ms>\d+)$' -or [int]$Matches.ms -gt 500) { throw "Lobby $edge refresh outside 500 ms on $role" }
        }
    }
}
foreach ($stage in 'before','on','restored') {
    if ($digests["host-$stage"] -cne $digests["one-$stage"]) { throw "Snapshot mismatch $stage" }
}
if ($digests['host-before'] -ceq $digests['host-on'] -or $digests['host-before'] -cne $digests['host-restored']) {
    throw 'Unexpected transition or rollback.'
}
Write-Host "Validated both Lobby16 logs token=$Token mode=$mode"
