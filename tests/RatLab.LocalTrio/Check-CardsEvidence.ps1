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
if ($manifest.scenario -cne 'Cards' -or $manifest.scope -cne 'RatLab.LocalTrio' -or
    $manifest.pluginVersion -cne $version -or $manifest.package -cne (Get-RatLabReleaseName $version) -or
    $manifest.sha256 -notmatch '^[0-9a-f]{64}$' -or $manifest.maps -isnot [bool] -or $manifest.maps -or
    $manifest.guestChef -isnot [bool] -or $manifest.guestChef -or
    (Get-Content -LiteralPath "$dest/$Token-permit" -Raw).Trim() -cne 'plain' -or
    @(Get-ChildItem -LiteralPath $dest -Filter "$Token*abort").Count) {
    throw 'Invalid or aborted Cards run.'
}

# Read each peer in order. Never use one participant's secret or one round's results to fill another's missing event.
function Read-CardsRecord($Peer, [string]$Pattern, [string]$Stage) {
    $line = if ($Peer.queue.Count) { $Peer.queue.Dequeue() } else { '<end>' }
    if ($line -cnotmatch "^(?:$Pattern)$") { throw "$($Peer.role) expected $Stage, got $line" }
    return $Matches
}
function Read-CardsNumber([string]$Text) {
    $value = [double]::Parse($Text.Replace(',','.'), [Globalization.CultureInfo]::InvariantCulture)
    if (![double]::IsFinite($value)) { throw "Nonfinite measurement $Text" }
    return $value
}
$number = '[0-9]+(?:[.,][0-9]+)?'
$id = '(?:0|[1-9][0-9]{0,19})'
$wire = 'channel=ratlab\.advanced\.v47 payload=383 frame=379 report=32 cast=40 action=5 aimed=8 tuning=67 sight=29'
$voice = 'mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False'
$profile = 'saveHook=True isolated=True lookups=[1-9]\d*/[1-9]\d* blocked=\d+'
$seat = "local=(?<client>$id) job=(?<job>Chef|Tarot|None) actor=(?<actor>$id) " +
    "chef=(?<Chef>$id/$id) tarot=(?<Tarot>$id/$id) partner=(?<None>$id/$id)"
$roles = 'host','one','two'
$peers = foreach ($role in $roles) {
    $all = Get-Content -LiteralPath "$dest/$Token-$role.log" -Encoding utf8
    $errors = @($all -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin|\[Trio17\].* FAIL |unexpected cards packet')
    if ($errors.Count) { throw "$role failed $($errors[0])" }
    $lines = @(foreach ($line in $all -cmatch '\[Trio17\]') {
        if ($line -cnotmatch "\[Trio17\] $role t=$number (.+)$") { throw "$role invalid log prefix $line" }
        $Matches[1]
    })
    foreach ($check in 'exact plugin set and version','v47 wire sizes','baseline native profile isolated',
        'Steam disabled','NGO loopback start','correct lobby role','no NGO bindings after disconnect','exit native profile isolated') {
        if (@($lines -ceq "OK $check").Count -ne 1) { throw "$role expected one $check" }
    }
    $events = $lines -cmatch ('^(boot |channel=|plugins=|profile stage=(baseline|exit)|voice |cards|bowls |retired sight |' +
        'OK assigned a real |OK three peers agree |tarot (meal|eye|canvas) |OK tarot (original eye|pair in reach|original custody|one real|original deadline|actual mouse)|' +
        'OK both meals |OK both endpoints |OK only the drawn rat |OK blind chef |OK choice resolved |OK original body back |' +
        'OK new Cards preset |OK no late tarot |OK cards messages |OK lobby retires |OK trailing packets |OK private card views |OK no NGO bindings|PASS )')
    $peer = @{ role=$role; hostSide=($role -ceq 'host'); checks=@($lines -cmatch '^OK ').Count
        queue=[Collections.Generic.Queue[string]]::new([string[]]$events) }
    $null = Read-CardsRecord $peer "boot token=$Token batch=True loopback=127\.0\.0\.1:27841" 'loopback boot'
    $null = Read-CardsRecord $peer $wire 'v47 wire layout'
    $plugins = Read-CardsRecord $peer "plugins=$([regex]::Escape($version)) maps=False MVID=(?<ids>[a-f0-9]{32}(?:,[a-f0-9]{32}){3})" 'four modules'
    if ($peer.hostSide) { $modules = $plugins.ids }
    if ($plugins.ids -cne $modules -or ($modules.Split(',') | Select-Object -Unique).Count -ne 4) { throw "$role inconsistent module IDs" }
    $null = Read-CardsRecord $peer "profile stage=baseline $profile" 'initial isolation'
    $null = Read-CardsRecord $peer "voice stage=boot $voice" 'silent boot'
    $peer
}

function Test-CardsEffect($Effect, [int]$Card, [int]$Delta) {
    $caster = Read-CardsNumber $Effect.casterBefore
    $target = Read-CardsNumber $Effect.targetBefore
    $a = Read-CardsNumber $Effect.casterAfter
    $b = Read-CardsNumber $Effect.targetAfter
    if ($caster -gt 1 -or $target -gt 1 -or $a -gt 1 -or $b -gt 1) { throw 'Invalid hunger range' }
    $before = $target
    # Only the original card takes effect. The Fool's borrowed face is never applied.
    switch ($Card) {
        1 { $target = 1 }
        2 { $target = 0 }
        3 { $caster = [Math]::Min(1.0,$caster+.25); $target = [Math]::Min(1.0,$target+.25) }
        4 { $caster = [Math]::Max(0.0,$caster-.25); $target = [Math]::Max(0.0,$target-.25) }
        8 { $caster = $target = ($caster + $target) * .5 }
    }
    if ([Math]::Abs($a-$caster) -gt .00001 -or [Math]::Abs($b-$target) -gt .00001) {
        throw "Wrong hunger change for card $Card round $round"
    }
    # F6 logs lose up to .0001 percentage points around a half-integer. The probe checks the unrounded floats.
    if (($round -eq 2 -and ($Card -ne 8 -or $Delta -ge 0)) -or
        ($Card -eq 8 -and [Math]::Abs(100 * ($target - $before) - $Delta) -gt .5001)) {
        throw "Wrong Lovers share round $round"
    }
}

function Test-TarotCanvas($Peer, $Panel, [int]$Card, [int]$Change) {
    $titles = '','太阳','月亮','命运之轮 · 正位','命运之轮 · 逆位','高塔','审判','愚者','恋人'
    $effects = '','饱食度回满','饱食度清零','鼠队饱食度 +25%','鼠队饱食度 −25%','暴露位置，手里的东西掉落',
        '唤醒所有昏迷的鼠','空牌，没有效果'
    $other = if ($Peer.job -ceq 'Tarot') { $jobs.None.role } else { $jobs.Tarot.role }
    $target = if ($Peer.job -ceq 'Tarot') { "替${other}抽的牌" } else { "${other}替你抽的牌" }
    $amount = $Change.ToString('+0;−0;0',[Globalization.CultureInfo]::InvariantCulture)
    $effects += "与${other}平分 · 你的饱食度 $amount%"
    if ($Panel.target -cne $target -or $Panel.title -cne $titles[$Card] -or
        $Panel.effect -cne $effects[$Card] -or [int]$Panel.vertices -lt 4) {
        throw "$($Peer.role) wrong tarot canvas $round-$stage"
    }
}

function Test-CardsDraw {
    $item = "food=(?<food>$id) held=(?<held>[01]) owner=(?<owner>$id)"
    $receipt = "seen=(?<seen>[01]) card=(?<card>[0-8]) reveal=(?<reveal>[0-8]) until=(?<until>$number)"
    $view = "face=(?<face>[0-8]) alerts=(?<alerts>[01]) wait=(?<wait>$number) taunts=(?<taunts>[0-2]) " +
        "partner=(?<partner>$id) delta=(?<delta>-?\d+) shown=(?<shown>-?\d+) full=(?<full>True|False)"
    $draw = if ($round -eq 1) { 'natural' } else { 'lovers' }
    $food = $deal = $null
    $remaining = 30
    foreach ($peer in $peers) {
        $meal = Read-CardsRecord $peer "tarot meal r=$round caster=(?<caster>$number) target=(?<target>$number)" "meal $round"
        $target = Read-CardsNumber $meal.target
        if ($target -gt 1 -or $target - (Read-CardsNumber $meal.caster) -lt .01499) { throw "No hunger difference $round" }
        if ($peer.job -ceq 'Tarot') {
            $partner = $jobs.None.actor
            $null = Read-CardsRecord $peer "tarot eye r=$round selected=$partner expected=$partner" "tarot aim $round"
            $null = Read-CardsRecord $peer 'OK tarot original eye selected partner' "eye check $round"
        }
        $null = Read-CardsRecord $peer 'OK tarot pair in reach and empty caster' "pair setup $round"
    }
    foreach ($stage in 'setup','draw','retry','expired') {
        $calls = switch ($stage) { setup { 0 } draw { 1 } default { 2 } }
        if ($stage -cin 'draw','retry') {
            $null = Read-CardsRecord $jobs.Tarot "cardsF r=$round actor=$($jobs.Tarot.actor) count=$calls control=True" "native F $round-$stage"
        }
        if ($stage -ceq 'draw') {
            $effect = Read-CardsRecord $peers[0] ("cards-effect r=$round epoch=$epoch casterBefore=(?<casterBefore>$number) " +
                "targetBefore=(?<targetBefore>$number) casterAfter=(?<casterAfter>$number) targetAfter=(?<targetAfter>$number) draw=$draw") "hunger sample $round"
        }
        # This scenario has two ordinary rat-side viewers. The host can run the draw without receiving it.
        foreach ($peer in $jobs.Tarot,$jobs.None,$jobs.Chef) {
            $recipient = $peer.job -cne 'Chef'
            $active = $recipient -and $stage -cin 'draw','retry'
            if (!$recipient -and $peer.queue.Count -and $peer.queue.Peek().StartsWith('tarot canvas ')) {
                throw "$($peer.role) unexpected chef tarot canvas $round-$stage"
            }
            if ($active) {
                $panel = Read-CardsRecord $peer ("tarot canvas r=$round target=(?<target>.+?) title=(?<title>.+?) " +
                    "effect=(?<effect>.+?) vertices=(?<vertices>\d+) culled=False legible=True") "readable tarot $round-$stage"
            }
            $sample = Read-CardsRecord $peer "cards-tarot stage=$stage r=$round epoch=$epoch $item $receipt $view" "draw $round-$stage"
            if (!$food) { $food = $sample.food }
            if ($sample.food -cne $food -or [uint64]$food -in $actors) { throw "Wrong tarot item $round-$stage" }
            if ($recipient -and $stage -cne 'setup') {
                if (!$deal) { $deal = $sample }
                if ($sample.seen -cne '1' -or $sample.card -ceq '0' -or $sample.reveal -ceq '0' -or
                    ($sample.card -ceq '7') -ne ($sample.card -cne $sample.reveal) -or (Read-CardsNumber $sample.until) -le 0 -or
                    $sample.card -cne $deal.card -or $sample.reveal -cne $deal.reveal -or $sample.until -cne $deal.until -or
                    $sample.delta -cne $deal.delta -or $sample.partner -cne $deal.partner) {
                    throw "Wrong mouse draw $round-$stage"
                }
            } elseif ($sample.seen -cne '0' -or $sample.card -cne '0' -or $sample.reveal -cne '0' -or
                (Read-CardsNumber $sample.until) -ne 0 -or $sample.face -cne '0' -or $sample.full -cne 'False' -or
                $sample.partner -cne '0' -or $sample.delta -cne '0' -or $sample.shown -cne '0') {
                throw "Leaked tarot result $($peer.role) $round-$stage"
            }
            $lovers = $sample.card -ceq '8'
            $mate = if ($lovers) { $jobs.Tarot.actor } else { '0' }
            $delta = [int]$sample.delta
            $change = if (!$active) { 0 } elseif ($peer.job -ceq 'Tarot') { -$delta } else { $delta }
            if ($sample.partner -cne $mate -or $delta -lt -50 -or $delta -gt 50 -or (!$lovers -and $delta) -or
                [int]$sample.shown -ne $change -or $sample.full -cne [string]$active) {
                throw "$($peer.role) wrong personalized card $round-$stage"
            }
            if ($active) { Test-TarotCanvas $peer $panel $sample.card $change }
            $face = if ($active) { $deal.card } else { '0' }
            # The chef sees the original alarm only on Tower. Check it against the rats' true card.
            $tower = $stage -cne 'setup' -and $deal.card -ceq '5'
            $owner = if ($tower) { '0' } else { $jobs.None.client }
            if ($sample.face -cne $face -or [int]$sample.alerts -ne [int]($tower -and $peer.job -ceq 'Chef') -or
                [int]$sample.held -ne [int](!$tower) -or $sample.owner -cne $owner) { throw "Wrong tarot display or possession $round-$stage" }
            $wait = Read-CardsNumber $sample.wait
            $count = if ($peer.job -ceq 'Tarot') { $calls } else { 0 }
            if ([int]$sample.taunts -ne $count -or ($wait -gt 0) -ne ($count -gt 0) -or $wait -gt $remaining) {
                throw "Wrong tarot cooldown or F count $round-$stage"
            }
            if ($count) { $remaining = $wait }
            foreach ($check in 'original custody and alarm','one real draw and mouse recipients',
                'original deadline and cooldown','actual mouse card window') {
                $null = Read-CardsRecord $peer "OK tarot $check $stage" "tarot $check $round-$stage"
            }
        }
    }
    Test-CardsEffect $effect $deal.card $deal.delta
}

function Test-CardsBowls {
    $prefix = "bowls r=$round stage="
    $pair = $target = $deadline = $answer = $null
    foreach ($peer in $peers) {
        $null = Read-CardsRecord $peer 'OK both meals settled in the original grips' "original grips $round"
        $held = Read-CardsRecord $peer ($prefix + "ready first=(?<first>$id) second=(?<second>$id) held=2") "both items $round"
        if (!$pair) { $pair = $held }
        if ($held.first -cne $pair.first -or $held.second -cne $pair.second -or $held.first -ceq $held.second -or
            [uint64]$held.first -in $actors -or [uint64]$held.second -in $actors) { throw "Wrong bowl items $round" }
        $null = Read-CardsRecord $peer 'OK both endpoints and witness saw the same native drop' "shared drop $round"
        $null = Read-CardsRecord $peer 'OK only the drawn rat sees the secret before the guess' "blind panel $round"
        $blind = Read-CardsRecord $peer ($prefix + "blind side=(?<side>Chef|Rat|Observer) actor=$($peer.actor) " +
            "target=(?<target>$id) turn=(?<turn>[01]) until=(?<until>$number) bowl=(?<bowl>[0-3]) choice=0 " +
            "notices=(?<notices>[01]) wire=(?<wire>[01]) locked=(?<locked>True|False) secret=(?<secret>True|False) " +
            "dropped=(?<dropped>$id) kept=(?<kept>$id)") "blind notice $round"
        if (!$target) { $target = $blind.target }
        if ($target -cne $blind.target -or $target -cnotin $jobs.Tarot.actor,$jobs.None.actor) { throw "Wrong target $round" }
        $picked = $target -ceq $jobs.Tarot.actor
        $dropped = if ($picked) { $pair.first } else { $pair.second }
        $kept = if ($picked) { $pair.second } else { $pair.first }
        if ($blind.dropped -cne $dropped -or $blind.kept -cne $kept) { throw "Wrong dropped or retained item $round" }

        $peer.side = if ($peer.job -ceq 'Chef') { 'Chef' } elseif ($peer.actor -ceq $target) { 'Rat' } else { 'Observer' }
        $playing = $peer.side -cne 'Observer'
        $knows = $peer.side -ceq 'Rat'
        if ($blind.side -cne $peer.side -or $blind.locked -cne [string]$playing -or $blind.secret -cne [string]$knows -or
            ($blind.bowl -cne '0') -ne $knows -or [int]$blind.turn -ne [int]$playing -or
            [int]$blind.notices -ne [int]$playing -or [int]$blind.wire -ne [int]($playing -and !$peer.hostSide) -or
            ((Read-CardsNumber $blind.until) -gt 0) -ne $playing) { throw "$($peer.role) bad private bowl state $round" }
        if ($knows) { $answer = [int]$blind.bowl }
        if ($playing) {
            if (!$deadline) { $deadline = $blind.until }
            if ($blind.until -cne $deadline) { throw "Different decision deadlines $round" }
        }
    }

    # Only the target saw the answer. The host chef misses by one, then the guest chef guesses correctly.
    $choice = if ($round -eq 1) { $answer % 3 + 1 } else { $answer }
    $key = if ($round -eq 1) { "Digit$choice" } else { @('A','S','D')[$choice-1] }
    $null = Read-CardsRecord $jobs.Chef "OK blind chef uses only the selected rat's observed hand" "choice source $round"
    $null = Read-CardsRecord $jobs.Chef ($prefix + "pick target=$target turn=1 key=$key choice=$choice") "chef choice $round"
    $caught = if ($round -eq 1) { '-' } else { $target }
    $outcome = if ($round -eq 1) { 'Miss' } else { 'Hit' }
    $finish = $null
    foreach ($peer in $peers) {
        $side = $peer.side
        $result = $prefix + "result side=$side actor=$($peer.actor) target=$target "
        if ($side -ceq 'Observer') {
            $result += 'turn=0 until=0(?:[.,]0+)? bowl=0 choice=0 result=None notices=0 wire=0'
        } else {
            $received = if ($peer.hostSide) { 0 } else { 2 }
            $result += "turn=1 until=(?<until>$number) bowl=$answer choice=$choice result=$outcome notices=2 wire=$received"
        }
        $null = Read-CardsRecord $peer 'OK choice resolved once without moving a free body' "single resolution $round"
        $end = Read-CardsRecord $peer ($result + " held=$caught free=True") "bowl result $round"
        if ($side -cne 'Observer') {
            if (!$finish) { $finish = $end.until }
            if ((Read-CardsNumber $end.until) -le 0 -or $finish -cne $end.until) { throw "Different result deadlines $round" }
        }
        $null = Read-CardsRecord $peer "OK original body back under its owner's control" "body ownership $round"
        $null = Read-CardsRecord $peer ($prefix + "return target=$target moved=True released=True clear=True") "return to play $round"
    }
}

$previous = $null
foreach ($round in 1,2) {
    $jobs = @{}
    $actors = [Collections.Generic.HashSet[uint64]]::new()
    $owners = [Collections.Generic.HashSet[uint64]]::new()
    foreach ($peer in $peers) {
        $null = Read-CardsRecord $peer 'OK assigned a real Gambler, Tarot and ordinary partner' "role assignment $round"
        $who = Read-CardsRecord $peer "cards r=$round epoch=(?<epoch>[1-9]\d{0,9}) $seat" "round $round identity"
        if ($peer.hostSide) {
            $epoch = $who.epoch
            if ([uint64]$epoch -gt [uint32]::MaxValue -or $epoch -ceq $previous) { throw "Invalid epoch in round $round" }
            $pairs = $who.Chef,$who.Tarot,$who.None
        }
        if ($epoch -cne $who.epoch -or ($pairs -join ',') -cne ($who.Chef,$who.Tarot,$who.None -join ',') -or
            $who[$who.job] -cne "$($who.actor)/$($who.client)" -or $peer.hostSide -ne ($who.client -ceq '0') -or
            ($who.job -ceq 'Chef') -ne ($peer.role -ceq $roles[$round - 1]) -or
            ($round -eq 2 -and $peer.client -cne $who.client) -or $jobs.ContainsKey($who.job) -or
            !$actors.Add($who.actor) -or !$owners.Add($who.client)) { throw "$($peer.role) wrong roster $round" }
        $peer.client = $who.client
        $peer.actor = $who.actor
        $peer.job = $who.job
        $jobs.Add($who.job, $peer)
        $null = Read-CardsRecord $peer "voice stage=cards$round $voice" "silent round $round"
        $null = Read-CardsRecord $peer 'OK three peers agree on assignments and builds' "shared assignments $round"
        $null = Read-CardsRecord $peer 'OK new Cards preset keeps empty cage movement enabled' "cage default $round"
    }
    Test-CardsDraw
    Test-CardsBowls
    foreach ($peer in $peers) {
        $frames = if ($peer.hostSide) { '0' } else { '[1-9]\d*' }
        $cook = $peer.job -ceq 'Chef'
        $pilot = $peer.job -ceq 'Tarot'
        $requests = [int]($peer.hostSide -and $round -eq 2)
        $tarotIn = [int]($peer.hostSide -and !$pilot)
        $tarotOut = [int](!$peer.hostSide -and !$cook)
        $null = Read-CardsRecord $peer 'OK no late tarot events or views' "late tarot guard $round"
        $null = Read-CardsRecord $peer 'OK cards messages and private renderers complete' "private renderers $round"
        $null = Read-CardsRecord $peer ("cardsEnd r=$round epoch=$epoch frames=$frames taunts=$([int]$pilot * 2) " +
            "shifts=$([int]$cook) requests=$requests choices=$requests tarotIn=$tarotIn tarotOut=$tarotOut clear=True") "round $round counters"
        # A final sight sample can reach the host after it has returned and before the guest chef does.
        if ($peer.hostSide -and $round -eq 2) {
            while ($peer.queue.Count -and $peer.queue.Peek().StartsWith('retired sight ')) {
                $null = Read-CardsRecord $peer ("retired sight epoch=$epoch sender=$($jobs.Chef.client) " +
                    "chef=$($jobs.Chef.actor) rat=($($jobs.Tarot.actor)|$($jobs.None.actor)) valid=True") 'retired sight'
            }
        }
        $null = Read-CardsRecord $peer 'OK lobby retires match' "round $round retirement"
        $null = Read-CardsRecord $peer 'OK private card views retired in lobby' "round $round view cleanup"
        $null = Read-CardsRecord $peer 'OK trailing packets match retired round' "retired packets $round"
        $null = Read-CardsRecord $peer "cardsLobby r=$round epoch=0 clear=True" "round $round lobby cleanup"
    }
    $previous = $epoch
}
foreach ($peer in $peers) {
    $null = Read-CardsRecord $peer 'OK no NGO bindings after disconnect' 'disconnect'
    $null = Read-CardsRecord $peer "profile stage=exit $profile" 'final isolation'
    $null = Read-CardsRecord $peer "PASS checks=$($peer.checks) cards=2 voice=Disabled" 'completion'
    if ($peer.queue.Count) { throw "$($peer.role) extra Cards events" }
}
Write-Output "Cards evidence complete for $Token"
