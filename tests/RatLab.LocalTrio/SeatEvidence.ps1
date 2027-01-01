#Requires -Version 7.0
# Ordered records shared by the loopback probes using TwoRounds.
param([Parameter(Mandatory)][ValidateSet('Cards','Props','Spirit','Angel','Care','LastDraw','Duel','Sign','Door')][string]$Scenario)
. "$PSScriptRoot/TrioPaths.ps1"
$dest = Resolve-TrioDestination $Destination
$version = Get-RatLabVersion
$tag = $Scenario.ToLowerInvariant()
$manifest = Get-Content -LiteralPath "$dest/trio.json" -Raw | ConvertFrom-Json -AsHashtable
if ($manifest.scenario -cne $Scenario -or $manifest.scope -cne 'RatLab.LocalTrio' -or
    $manifest.pluginVersion -cne $version -or $manifest.package -cne (Get-RatLabReleaseName $version) -or
    $manifest.sha256 -notmatch '^[0-9a-f]{64}$' -or $manifest.maps -isnot [bool] -or $manifest.maps -or
    $manifest.guestChef -isnot [bool] -or $manifest.guestChef -or
    (Get-Content -LiteralPath "$dest/$Token-permit" -Raw).Trim() -cne 'plain' -or
    @(Get-ChildItem -LiteralPath $dest -Filter "$Token*abort").Count) {
    throw "Invalid or aborted $Scenario run."
}

function Read-SeatRecord($Peer, [string]$Pattern, [string]$Stage) {
    $line = if ($Peer.queue.Count) { $Peer.queue.Dequeue() } else { '<end>' }
    if ($line -cnotmatch "^(?:$Pattern)$") { throw "$($Peer.role) expected $Stage, got $line" }
    return $Matches
}
function Read-SeatNumber([string]$Text) {
    $value = [double]::Parse($Text.Replace(',','.'), [Globalization.CultureInfo]::InvariantCulture)
    if (![double]::IsFinite($value)) { throw "Nonfinite measurement $Text" }
    return $value
}
$number = '[0-9]+(?:[.,][0-9]+)?'
$id = '(?:0|[1-9][0-9]{0,19})'
$wire = "channel=ratlab\.advanced\.$([regex]::Escape($version)) $([regex]::Escape($RatLabLayout))"
$voice = 'mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False'
$profile = 'saveHook=True isolated=True lookups=[1-9]\d*/[1-9]\d* blocked=\d+'
$roles = 'host','one','two'

function Read-SeatPeers([string]$Events, [string]$PacketEvents) {
    $select = '^(boot |OK role cage check |OK (?:Advanced|v\d+) wire |OK props bowl=|channel=|plugins=|profile stage=(baseline|exit)|voice |' +
        'OK assigned a real |OK three peers agree |OK lobby retires |OK no NGO bindings|PASS |' + $Events + ')'
    foreach ($role in $roles) {
        $all = Get-Content -LiteralPath "$dest/$Token-$role.log" -Encoding utf8
        $errors = @($all -match ('Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|' +
            'Failed to load plugin|\[Trio17\].* FAIL |unexpected (wire|prop effect)'))
        if ($errors.Count) { throw "$role failed $($errors[0])" }
        $lines = @(foreach ($line in $all -cmatch '\[Trio17\]') {
            if ($line -cnotmatch "\[Trio17\] $role t=$number (.+)$") { throw "$role invalid log prefix $line" }
            $Matches[1]
        })
        foreach ($check in 'exact plugin set and version','FillRoles defaults on and follows the scenario preset',
            'TaskKick defaults on and only the host opts out','task kick wire contract','no ritual scaling setting is bound','baseline native profile isolated','Steam disabled',
            'NGO loopback start','correct lobby role','no NGO bindings after disconnect','exit native profile isolated') {
            if (@($lines -ceq "OK $check").Count -ne 1) { throw "$role expected one $check" }
        }
        $peer = @{ role=$role; hostSide=($role -ceq 'host'); checks=@($lines -cmatch '^OK ').Count
            queue=[Collections.Generic.Queue[string]]::new([string[]]($lines -cmatch $select)) }
        if ($PacketEvents) {
            $peer.hand = @{ role=$role; queue=[Collections.Generic.Queue[string]]::new([string[]]($lines -cmatch $PacketEvents)) }
        }
        $null = Read-SeatRecord $peer "boot token=$Token batch=True loopback=127\.0\.0\.1:27841" 'loopback boot'
        $null = Read-SeatRecord $peer 'OK role cage check defaults on and follows the host fixture' 'cage timing preset'
        $null = Read-SeatRecord $peer 'OK Advanced wire contract' 'Advanced wire contract'
        if ($Scenario -ceq 'Props') { $null = Read-SeatRecord $peer 'OK props bowl=23' 'props protocol' }
        $null = Read-SeatRecord $peer $wire 'Advanced wire layout'
        $plugins = Read-SeatRecord $peer "plugins=$([regex]::Escape($version)) maps=False MVID=(?<ids>[a-f0-9]{32}(?:,[a-f0-9]{32}){3})" 'four modules'
        if ($peer.hostSide) { $modules = $plugins.ids }
        if ($plugins.ids -cne $modules -or ($modules.Split(',') | Select-Object -Unique).Count -ne 4) { throw "$role inconsistent module IDs" }
        $null = Read-SeatRecord $peer "profile stage=baseline $profile" 'initial isolation'
        $null = Read-SeatRecord $peer "voice stage=boot $voice" 'silent boot'
        $peer
    }
}

function Read-SeatRoster([int]$Round, [string]$Chef, [string]$Pilot, [string]$Partner = 'None') {
    $label = if ($Partner -ceq 'None') { 'ordinary partner' } else { $Partner }
    $seat = "local=(?<client>$id) job=(?<job>Chef|$Pilot|$Partner) actor=(?<actor>$id) " +
        "chef=(?<Chef>$id/$id) $($Pilot.ToLowerInvariant())=(?<$Pilot>$id/$id) partner=(?<$Partner>$id/$id)"
    $jobs = @{}
    $actors = [Collections.Generic.HashSet[uint64]]::new()
    $owners = [Collections.Generic.HashSet[uint64]]::new()
    foreach ($peer in $peers) {
        $null = Read-SeatRecord $peer "OK assigned a real $Chef, $Pilot and $label" "role assignment $Round"
        $who = Read-SeatRecord $peer "$tag r=$Round epoch=(?<epoch>[1-9]\d{0,9}) $seat" "round $Round identity"
        if ($peer.hostSide) {
            $epoch = $who.epoch
            if ([uint64]$epoch -gt [uint32]::MaxValue -or $epoch -ceq $previous) { throw "Invalid epoch in round $Round" }
            $pairs = $who.Chef,$who[$Pilot],$who[$Partner]
        }
        if ($epoch -cne $who.epoch -or ($pairs -join ',') -cne ($who.Chef,$who[$Pilot],$who[$Partner] -join ',') -or
            $who[$who.job] -cne "$($who.actor)/$($who.client)" -or $peer.hostSide -ne ($who.client -ceq '0') -or
            ($who.job -ceq 'Chef') -ne ($peer.role -ceq $roles[($Round - 1) % 2]) -or
            ($Round -gt 1 -and $peer.client -cne $who.client) -or $jobs.ContainsKey($who.job) -or
            !$actors.Add($who.actor) -or !$owners.Add($who.client)) { throw "$($peer.role) wrong roster $Round" }
        $peer.client = $who.client
        $peer.actor = $who.actor
        $peer.job = $who.job
        $jobs.Add($who.job, $peer)
        $null = Read-SeatRecord $peer "voice stage=$tag$Round $voice" "silent round $Round"
        $null = Read-SeatRecord $peer 'OK three peers agree on assignments and builds' "shared assignments $Round"
    }
    return @{ jobs=$jobs; actors=$actors; epoch=$epoch }
}

function Complete-SeatEvidence([int]$Rounds) {
    foreach ($peer in $peers) {
        $null = Read-SeatRecord $peer 'OK no NGO bindings after disconnect' 'disconnect'
        $null = Read-SeatRecord $peer "profile stage=exit $profile" 'final isolation'
        $null = Read-SeatRecord $peer "PASS checks=$($peer.checks) $tag=$Rounds voice=Disabled" 'completion'
        if ($peer.queue.Count -or $peer.hand.queue.Count) { throw "$($peer.role) extra $Scenario events" }
    }
    Write-Output "$Scenario evidence complete for $Token"
}
