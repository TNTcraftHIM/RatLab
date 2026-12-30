#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/TrioPaths.ps1"
$dest = Resolve-TrioDestination $Destination
$version = Get-RatLabVersion
$manifest = Get-Content -LiteralPath "$dest/trio.json" -Raw | ConvertFrom-Json -AsHashtable
if ($manifest.scenario -cne 'Props' -or $manifest.scope -cne 'RatLab.LocalTrio' -or
    $manifest.pluginVersion -cne $version -or $manifest.package -cne (Get-RatLabReleaseName $version) -or
    $manifest.sha256 -notmatch '^[0-9a-f]{64}$' -or $manifest.maps -isnot [bool] -or $manifest.maps -or
    $manifest.guestChef -isnot [bool] -or $manifest.guestChef -or
    (Get-Content -LiteralPath "$dest/$Token-permit" -Raw).Trim() -cne 'plain' -or
    @(Get-ChildItem -LiteralPath $dest -Filter "$Token*abort").Count) {
    throw 'Invalid or aborted Props run.'
}

# Keep the order within each endpoint. A duplicate press, late item event or extra cast must not be ignored.
function Read-PropsRecord($Peer, [string]$Pattern, [string]$Stage) {
    $line = if ($Peer.queue.Count) { $Peer.queue.Dequeue() } else { '<end>' }
    if ($line -cnotmatch "^(?:$Pattern)$") { throw "$($Peer.role) expected $Stage, got $line" }
    return $Matches
}
function Read-PropsNumber([string]$Text) {
    $value = [double]::Parse($Text.Replace(',','.'), [Globalization.CultureInfo]::InvariantCulture)
    if (![double]::IsFinite($value)) { throw "Nonfinite measurement $Text" }
    return $value
}
$number = '[0-9]+(?:[.,][0-9]+)?'
$id = '(?:0|[1-9][0-9]{0,19})'
$wire = 'channel=ratlab\.advanced\.v47 payload=383 frame=379 report=32 cast=40 action=5 aimed=8 tuning=67 sight=29'
$voice = 'mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False'
$profile = 'saveHook=True isolated=True lookups=[1-9]\d*/[1-9]\d* blocked=\d+'
$seat = "local=(?<client>$id) job=(?<job>Chef|Puppeteer|Trickster) actor=(?<actor>$id) " +
    "chef=(?<Chef>$id/$id) puppeteer=(?<Puppeteer>$id/$id) partner=(?<Trickster>$id/$id)"
$roles = 'host','one','two'
$peers = foreach ($role in $roles) {
    $all = Get-Content -LiteralPath "$dest/$Token-$role.log" -Encoding utf8
    $errors = @($all -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin|\[Trio17\].* FAIL |unexpected prop(s packet| effect)')
    if ($errors.Count) { throw "$role failed $($errors[0])" }
    $lines = @(foreach ($line in $all -cmatch '\[Trio17\]') {
        if ($line -cnotmatch "\[Trio17\] $role t=$number (.+)$") { throw "$role invalid log prefix $line" }
        $Matches[1]
    })
    foreach ($check in 'exact plugin set and version','baseline native profile isolated','Steam disabled',
        'NGO loopback start','correct lobby role','no NGO bindings after disconnect','exit native profile isolated') {
        if (@($lines -ceq "OK $check").Count -ne 1) { throw "$role expected one $check" }
    }
    $events = $lines -cmatch ('^(boot |OK v\d+ wire sizes|OK props request=|channel=|plugins=|profile stage=(baseline|exit)|voice |' +
        'props|wearRequest |BOWL_|retired sight |OK assigned a real |OK three peers agree |OK lobby retires |' +
        'OK fresh props |OK original object and control |OK only the wearer |OK wearing charges |OK escape starts |' +
        'OK bowl phase |OK only the real bowl |OK one native occupied |OK one local bowl |OK visible, separate |' +
        'OK first F used |OK retry keeps |OK lift clears |OK only the original trickster |OK one original transfer |' +
        'OK trailing packets |OK original props |OK no NGO bindings|PASS )')
    $peer = @{ role=$role; hostSide=($role -ceq 'host'); checks=@($lines -cmatch '^OK ').Count
        queue=[Collections.Generic.Queue[string]]::new([string[]]$events) }
    $null = Read-PropsRecord $peer "boot token=$Token batch=True loopback=127\.0\.0\.1:27841" 'loopback boot'
    $null = Read-PropsRecord $peer 'OK v47 wire sizes' 'v47 wire sizes'
    $null = Read-PropsRecord $peer 'OK props request=52 bowl=23' 'props protocol'
    $null = Read-PropsRecord $peer $wire 'v47 wire layout'
    $plugins = Read-PropsRecord $peer "plugins=$([regex]::Escape($version)) maps=False MVID=(?<ids>[a-f0-9]{32}(?:,[a-f0-9]{32}){3})" 'four modules'
    if ($peer.hostSide) { $modules = $plugins.ids }
    if ($plugins.ids -cne $modules -or ($modules.Split(',') | Select-Object -Unique).Count -ne 4) { throw "$role inconsistent module IDs" }
    $null = Read-PropsRecord $peer "profile stage=baseline $profile" 'initial isolation'
    $null = Read-PropsRecord $peer "voice stage=boot $voice" 'silent boot'
    $peer
}

function Test-PropsItem {
    $pilot = $jobs.Puppeteer
    $chef = $jobs.Chef
    $item = $null
    $remaining = 20
    foreach ($stage in 'ready','worn','moving','taken','clear') {
        if ($stage -ceq 'worn') {
            $null = Read-PropsRecord $pilot "propsF r=$round actor=$($pilot.actor) count=1 control=True" "wear input $round"
            if (!$pilot.hostSide) {
                $null = Read-PropsRecord $peers[0] ("wearRequest r=$round bytes=52 sender=$($pilot.client) actor=$($pilot.actor) " +
                    "item=$item epoch=$epoch valid=True") "wear request $round"
            }
            $null = Read-PropsRecord $peers[0] 'OK wearing charges one five-point fee' "wear fee $round"
        } elseif ($stage -ceq 'taken') {
            $null = Read-PropsRecord $pilot 'OK escape starts at the handoff' "handoff boost $round"
        }
        $masked = $stage -cin 'worn','moving'
        $holder = if ($masked) { $pilot } elseif ($stage -ceq 'taken') { $chef }
        $by = if ($holder) { $holder.actor } else { '-' }
        $owner = if ($holder) { $holder.client } else { '0' }
        foreach ($peer in $peers) {
            $record = Read-PropsRecord $peer ("props-item r=$round stage=$stage item=(?<item>$id) by=$by owner=$owner rat=False " +
                "pair=(?<pair>$id/$id) masked=$masked third=$masked wait=(?<wait>$number) boost=(?<boost>$number)") "item $round-$stage"
            if ($null -eq $item) { $item = $record.item }
            $pair = if ($masked) { "$($pilot.actor)/$item" } else { '0/0' }
            if ($record.item -cne $item -or [uint64]$item -in $actors -or $record.pair -cne $pair) {
                throw "$($peer.role) wrong object or disguise $round-$stage"
            }
            $wait = Read-PropsNumber $record.wait
            $boost = Read-PropsNumber $record.boost
            $local = $peer.job -ceq 'Puppeteer'
            if (($wait -gt 0) -ne ($local -and $stage -cne 'ready') -or $wait -gt $remaining -or
                ($boost -gt 0) -ne ($local -and $stage -ceq 'taken')) {
                throw "$($peer.role) wrong cooldown or boost $round-$stage"
            }
            if ($local -and $stage -cne 'ready') { $remaining = $wait }
            $null = Read-PropsRecord $peer "OK original object and control $stage" "object and control $round-$stage"
            $null = Read-PropsRecord $peer "OK only the wearer spends cooldown or escapes $stage" "local effects $round-$stage"
        }
    }
    return $item
}

function Test-PropsBowls {
    $rat = $jobs.Trickster
    $bowl = $null
    foreach ($step in 'ARM','SIX','CLEAR','GRAB','END') {
        if ($step -cin 'SIX','CLEAR') {
            $count = if ($step -ceq 'SIX') { 1 } else { 2 }
            $null = Read-PropsRecord $rat "propsF r=$round actor=$($rat.actor) count=$count control=True" "bowl input $round-$step"
        }
        $suffix = switch ($step) {
            ARM { 'entered=True real=1 groups=0 casts=0' }
            SIX { 'entered=True real=1 groups=1 meshes=6 interactive=0 casts=1' }
            CLEAR { 'entered=False cause=Lift meshes=0 casts=1 elapsedMs=(?<elapsed>\d+)' }
            GRAB { 'held=True meshes=0 casts=1' }
            END { 'empty=True meshes=0 casts=1' }
        }
        foreach ($peer in $peers) {
            if ($step -cin 'SIX','CLEAR') {
                $null = Read-PropsRecord $peer 'OK one native occupied bowl, same real rat and original set of containers' "stock bowl $round-$step"
                $null = Read-PropsRecord $peer 'OK one local bowl effect without pickups, colliders, players or network identities' "local copies $round-$step"
                foreach ($i in 0..5) {
                    $null = Read-PropsRecord $peer "OK visible, separate source mesh and materials for bowl $i" "replica $i at $round-$step"
                }
            }
            $check = switch ($step) {
                ARM { 'only the real bowl covers the original body before F' }
                SIX { 'first F used the real bowl and started one cooldown' }
                CLEAR {
                    $null = Read-PropsRecord $peer 'OK retry keeps all six original replicas and the covered body' "retry $round"
                    'lift clears the effect before natural expiry without catching the rat'
                }
                GRAB { 'only the original trickster was caught' }
                END { 'bowl phase leaves three free players and no copies' }
            }
            $null = Read-PropsRecord $peer "OK $check" "bowl confirmation $round-$step"
            $record = Read-PropsRecord $peer ("BOWL_$step r=$round epoch=$epoch rat=$($rat.actor) " +
                "bowl=(?<bowl>$id) chef=$($jobs.Chef.actor) $suffix") "bowl $round-$step"
            if ($null -eq $bowl) { $bowl = $record.bowl }
            if ($record.bowl -cne $bowl -or [uint64]$bowl -in $actors -or $bowl -ceq $item) {
                throw "$($peer.role) inconsistent real bowl $round-$step"
            }
            if ($step -ceq 'CLEAR' -and [int]$record.elapsed -ge 3000) { throw "$($peer.role) late lift in round $round" }
        }
    }
    return $bowl
}

$previous = $null
foreach ($round in 1,2) {
    $jobs = @{}
    $actors = [Collections.Generic.HashSet[uint64]]::new()
    $owners = [Collections.Generic.HashSet[uint64]]::new()
    foreach ($peer in $peers) {
        $null = Read-PropsRecord $peer 'OK assigned a real Listen, Puppeteer and Trickster' "role assignment $round"
        $who = Read-PropsRecord $peer "props r=$round epoch=(?<epoch>[1-9]\d{0,9}) $seat" "round $round identity"
        if ($peer.hostSide) {
            $epoch = $who.epoch
            if ([uint64]$epoch -gt [uint32]::MaxValue -or $epoch -ceq $previous) { throw "Invalid epoch in round $round" }
            $pairs = $who.Chef,$who.Puppeteer,$who.Trickster
        }
        if ($epoch -cne $who.epoch -or ($pairs -join ',') -cne ($who.Chef,$who.Puppeteer,$who.Trickster -join ',') -or
            $who[$who.job] -cne "$($who.actor)/$($who.client)" -or $peer.hostSide -ne ($who.client -ceq '0') -or
            ($who.job -ceq 'Chef') -ne ($peer.role -ceq $roles[$round - 1]) -or
            ($round -eq 2 -and $peer.client -cne $who.client) -or $jobs.ContainsKey($who.job) -or
            !$actors.Add($who.actor) -or !$owners.Add($who.client)) { throw "$($peer.role) wrong roster $round" }
        $peer.client = $who.client
        $peer.actor = $who.actor
        $peer.job = $who.job
        $jobs.Add($who.job, $peer)
        $null = Read-PropsRecord $peer "voice stage=props$round $voice" "silent round $round"
        $null = Read-PropsRecord $peer 'OK three peers agree on assignments and builds' "shared assignments $round"
        $null = Read-PropsRecord $peer 'OK fresh props session with no stale shells' "clean round $round"
    }
    $item = Test-PropsItem
    foreach ($peer in $peers) {
        $null = Read-PropsRecord $peer 'OK bowl phase starts with empty hands and no previous doubles' "bowl setup $round"
    }
    $bowl = Test-PropsBowls
    $start = $null
    foreach ($peer in $peers) {
        $frames = if ($peer.hostSide) { '0' } else { '[1-9]\d*' }
        $taunts = @{ Chef=0; Puppeteer=1; Trickster=2 }[$peer.job]
        $requests = [int]($peer.hostSide -and !$jobs.Puppeteer.hostSide)
        $yaw = 2 * [int]($peer.hostSide -and !$jobs.Trickster.hostSide)
        $wireCount = [int](!$peer.hostSide)
        $null = Read-PropsRecord $peer 'OK one original transfer and a single bowl cast' "round $round transfer and cast"
        $end = Read-PropsRecord $peer ("propsEnd r=$round epoch=$epoch frames=$frames taunts=$taunts requests=$requests " +
            "yaw=$yaw casts=1 wire=$wireCount bowl=$bowl start=(?<start>$number) clear=True") "round $round counters"
        if ($null -eq $start) { $start = $end.start }
        if ($end.start -cne $start -or (Read-PropsNumber $start) -le 0) { throw "Different bowl cast start $round" }
        if ($peer.hostSide -and $round -eq 2) {
            while ($peer.queue.Count -and $peer.queue.Peek().StartsWith('retired sight ')) {
                $null = Read-PropsRecord $peer ("retired sight epoch=$epoch sender=$($jobs.Chef.client) " +
                    "chef=$($jobs.Chef.actor) rat=($($jobs.Puppeteer.actor)|$($jobs.Trickster.actor)) valid=True") 'retired sight'
            }
        }
        $null = Read-PropsRecord $peer 'OK lobby retires match' "round $round retirement"
        $null = Read-PropsRecord $peer 'OK original props and bowls cleared in lobby' "round $round prop cleanup"
        $null = Read-PropsRecord $peer 'OK trailing packets match retired round' "retired packets $round"
        $null = Read-PropsRecord $peer "propsLobby r=$round epoch=0 clear=True" "round $round lobby cleanup"
    }
    $previous = $epoch
}
foreach ($peer in $peers) {
    $null = Read-PropsRecord $peer 'OK no NGO bindings after disconnect' 'disconnect'
    $null = Read-PropsRecord $peer "profile stage=exit $profile" 'final isolation'
    $null = Read-PropsRecord $peer "PASS checks=$($peer.checks) props=2 voice=Disabled" 'completion'
    if ($peer.queue.Count) { throw "$($peer.role) extra Props events" }
}
Write-Output "Props evidence complete for $Token"
