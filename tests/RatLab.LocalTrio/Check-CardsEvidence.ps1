#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/SeatEvidence.ps1" -Scenario Cards
$peers = Read-SeatPeers ('cards|bowls |table |pace |tubeProof |ring |pool |retired sight |' +
        'OK empty handed stationary runner |OK native pace measured |' +
        'OK gamble ring rendered |OK only the final in-range |' +
        'tarot (meal|eye|canvas) |OK tarot (original eye|pair in reach|original custody|one real|original deadline|actual mouse)|' +
        'OK both meals |OK both endpoints |OK only occupied seats |OK only the drawn rat |OK blind chef |' +
        'OK same three original |OK three native bowls |OK real D |OK native rat movement |' +
        'OK chef walked |OK native E |OK chef owns |OK separate E |OK physical choice resolved |OK original body back |' +
        'OK new Cards preset |OK no late tarot |OK cards messages |OK trailing packets |OK private card views ') '^(kitchenNotice|kitchenReady|bowls r=\d+ stage=(ready|blind|result) |table r=\d+ stage=(lift|grab) )'

function Test-CardsEffect($Effect, [int]$Card, [int]$Delta) {
    $caster = Read-SeatNumber $Effect.casterBefore
    $target = Read-SeatNumber $Effect.targetBefore
    $a = Read-SeatNumber $Effect.casterAfter
    $b = Read-SeatNumber $Effect.targetAfter
    if ($caster -gt 1 -or $target -gt 1 -or $a -gt 1 -or $b -gt 1) { throw 'Invalid hunger range' }
    $before = $target
    # The first draw only borrows Death's face. Only Lovers changes either hunger value.
    if ($Card -eq 8) { $caster = $target = ($caster + $target) * .5 }
    if ([Math]::Abs($a-$caster) -gt .00001 -or [Math]::Abs($b-$target) -gt .00001) {
        throw "Wrong hunger change for card $Card round $round"
    }
    # F6 logs lose up to .0001 percentage points around a half-integer. The probe checks the unrounded floats.
    if (($round -eq 2 -and ($Card -ne 8 -or $Delta -ge 0)) -or
        ($Card -eq 8 -and [Math]::Abs(100 * ($target - $before) - $Delta) -gt .5001)) {
        throw "Wrong Lovers share round $round"
    }
}

function Test-TarotCanvas($Peer, $Panel, [int]$Card, [int]$Change, [int]$Face = $Card) {
    $caster,$recipient = $jobs.Tarot.role,$jobs.None.role
    $target = $mate = '-'
    $by = if ($Peer.role -ceq $caster) { '由你抽的' } else { "由 $caster 抽的" }
    $title = '愚者'
    $effect = '空牌，没有效果'
    if ($Card -eq 7 -and $Face -eq 8) {
        $title,$effect,$by = '恋人','','-'
    } elseif ($Card -eq 8) {
        $title = '恋人 · 平分饱食度'
        $target = if ($Peer.role -ceq $recipient) { '你' } else { $recipient }
        $mate = if ($Peer.role -ceq $caster) { '你' } else { $caster }
        $effect = if ($Change -gt 0) { "平分后你多了 $Change 点" }
            elseif ($Change -lt 0) { "平分后你少了 $([Math]::Abs($Change)) 点" }
            else { '现在一样饱' }
    }
    if ($Panel.target -cne $target -or $Panel.mate -cne $mate -or $Panel.by -cne $by -or $Panel.title -cne $title -or
        $Panel.effect -cne $effect -or [int]$Panel.vertices -lt 4) {
        throw "$($Peer.role) wrong tarot canvas $round-$stage"
    }
}

function Test-CardsDraw {
    $item = "food=(?<food>$id) held=(?<held>[01]) owner=(?<owner>$id)"
    $cardId = '(?:[0-9]|1[0-5])'
    $receipt = "seen=(?<seen>[01]) card=(?<card>$cardId) reveal=(?<reveal>$cardId) until=(?<until>$number)"
    $view = "face=(?<face>$cardId) alerts=(?<alerts>[01]) wait=(?<wait>$number) taunts=(?<taunts>[0-2]) " +
        "partner=(?<partner>$id) delta=(?<delta>-?\d+) shown=(?<shown>-?\d+) full=(?<full>True|False) " +
        'free=(?<free>True|False) flashed=(?<flashed>True|False)'
    $draw = if ($round -eq 1) { 'fool-death ticket=[4-7]' } else { 'lovers ticket=(?:5[7-9]|6[0-8])' }
    $expectedCard,$expectedReveal = if ($round -eq 1) { '7','9' } else { '8','8' }
    $food = $deal = $null
    $remaining = 30
    foreach ($peer in $peers) {
        $meal = Read-SeatRecord $peer "tarot meal r=$round caster=(?<caster>$number) target=(?<target>$number)" "meal $round"
        $target = Read-SeatNumber $meal.target
        if ($target -gt 1 -or $target - (Read-SeatNumber $meal.caster) -lt .01499) { throw "No hunger difference $round" }
        if ($peer.job -ceq 'Tarot') {
            $partner = $jobs.None.actor
            $null = Read-SeatRecord $peer "tarot eye r=$round selected=$partner expected=$partner" "tarot aim $round"
            $null = Read-SeatRecord $peer 'OK tarot original eye selected partner' "eye check $round"
        }
        $null = Read-SeatRecord $peer 'OK tarot pair in reach and empty caster' "pair setup $round"
    }
    foreach ($stage in 'setup','draw','retry','expired') {
        $calls = switch ($stage) { setup { 0 } draw { 1 } default { 2 } }
        if ($stage -cin 'draw','retry') {
            $null = Read-SeatRecord $jobs.Tarot "cardsF r=$round actor=$($jobs.Tarot.actor) count=$calls control=True" "native F $round-$stage"
        }
        if ($stage -ceq 'draw') {
            $effect = Read-SeatRecord $peers[0] ("cards-effect r=$round epoch=$epoch casterBefore=(?<casterBefore>$number) " +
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
                $panel = Read-SeatRecord $peer ("tarot canvas r=$round target=(?<target>.+?) mate=(?<mate>.+?) title=(?<title>.+?) " +
                    "effect=(?<effect>.+?) by=(?<by>.+?) vertices=(?<vertices>\d+) culled=False legible=True") "readable tarot $round-$stage"
            }
            $sample = Read-SeatRecord $peer "cards-tarot stage=$stage r=$round epoch=$epoch $item $receipt $view" "draw $round-$stage"
            if (!$food) { $food = $sample.food }
            if ($sample.food -cne $food -or [uint64]$food -in $actors) { throw "Wrong tarot item $round-$stage" }
            if ($recipient -and $stage -cne 'setup') {
                if (!$deal) { $deal = $sample }
                if ($sample.seen -cne '1' -or $sample.card -cne $expectedCard -or
                    $sample.reveal -cne $expectedReveal -or (Read-SeatNumber $sample.until) -le 0 -or
                    $sample.card -cne $deal.card -or $sample.reveal -cne $deal.reveal -or $sample.until -cne $deal.until -or
                    $sample.delta -cne $deal.delta -or $sample.partner -cne $deal.partner) {
                    throw "Wrong mouse draw $round-$stage"
                }
            } elseif ($sample.seen -cne '0' -or $sample.card -cne '0' -or $sample.reveal -cne '0' -or
                (Read-SeatNumber $sample.until) -ne 0 -or $sample.face -cne '0' -or $sample.full -cne 'False' -or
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
            $flashed = $recipient -and $round -eq 1 -and $stage -cne 'setup'
            if ($sample.free -cne 'True' -or $sample.flashed -cne [string]$flashed) { throw "Invalid body or borrowed face $round-$stage" }
            if ($sample.face -cne $face -or $sample.alerts -cne '0' -or $sample.held -cne '1' -or
                $sample.owner -cne $jobs.None.client) { throw "Wrong tarot display or possession $round-$stage" }
            $wait = Read-SeatNumber $sample.wait
            $count = if ($peer.job -ceq 'Tarot') { $calls } else { 0 }
            if ([int]$sample.taunts -ne $count -or ($wait -gt 0) -ne ($count -gt 0) -or $wait -gt $remaining) {
                throw "Wrong tarot cooldown or F count $round-$stage"
            }
            if ($count) { $remaining = $wait }
            foreach ($check in 'original custody and alarm','one real draw and mouse recipients',
                'original deadline and cooldown','actual mouse card window') {
                $null = Read-SeatRecord $peer "OK tarot $check $stage" "tarot $check $round-$stage"
            }
        }
    }
    Test-CardsEffect $effect $deal.card $deal.delta
}

# A notice may arrive before or after the held-object sample. Bound the packet stream by the actual
# E inputs and round markers without assuming that both clients see the transfer on the same frame.
function Test-CardsHand($Peer, [int]$Answer) {
    $packets = $Peer.hand
    $playing = $Peer.side -cne 'Observer'
    $cook = $Peer.side -ceq 'Chef'
    $flow = @('ready')
    if ($playing) { $flow += 'Preparing','ack','Pending' }
    $flow += 'blind'
    if ($cook) { $flow += 'lift' }
    if ($playing) {
        $flow += 'Lifting'
        if ($round -eq 1) { $flow += 'Miss' }
        else {
            $flow += 'Chasing'
            if ($cook) { $flow += 'grab' }
            $flow += 'Hit'
        }
    }
    $flow += 'result'
    $wireCount = 0
    $duration = @{ Preparing=5; Pending=6; Lifting=.15; Chasing=2; Miss=1.25; Hit=1.25 }
    foreach ($step in $flow) {
        if ($step -cin 'ready','blind','result','lift','grab') {
            $marker = if ($step -cin 'lift','grab') { 'table' } else { 'bowls' }
            $null = Read-SeatRecord $packets "$marker r=$round stage=$step .+" "private boundary $round-$step"
        } elseif ($step -ceq 'ack') {
            $null = Read-SeatRecord $packets "kitchenReady actor=$($Peer.actor) turn=1 direct=$($Peer.hostSide) valid=True" "seat acknowledgement $round"
        } else {
            if (!$Peer.hostSide) { $wireCount++ }
            $slot = if (!$cook -and $step -ceq 'Preparing') { $Answer } else { 0 }
            $packet = Read-SeatRecord $packets ("kitchenNotice phase=$step side=$($Peer.side) actor=$($Peer.actor) " +
                "bowl=$slot wire=$wireCount left=(?<left>-?[0-9]+[.,][0-9]{3}) valid=True") "private notice $round-$step"
            # Lifting lasts .15 s. Its receipt can lag within the probe's 1 s wait. Both E inputs
            # have strict positive windows measured independently of this local server-time estimate.
            $left = Read-SeatNumber $packet.left
            $minimum = if ($step -ceq 'Lifting') { -1 } else { 0 }
            if ($left -lt $minimum -or $left -gt $duration[$step] + .2) { throw "Wrong notice window $round-$step" }
        }
    }
}

function Test-CardsTable($Peer, $Rat, [string]$Ids, [int]$Choice) {
    $cook = $Peer.side -ceq 'Chef'
    $chef = $jobs.Chef
    $prefix = "table r=$round stage="
    $target = "target=$($Rat.actor)"
    $item = $Ids.Split('/')[$Choice-1]
    $picked = "choice=$Choice item=$item"

    if ($round -eq 1 -and $Peer.side -ceq 'Rat') {
        $release = Read-SeatRecord $Peer ($prefix + "release $target axis=right stillMs=(?<duration>\d+) " +
            'ratMm=(?<rat>\d+) bowlMm=(?<bowl>\d+) neutral=True') 'entry direction released'
        if ([int]$release.duration -lt 100 -or [int]$release.rat -gt 10 -or [int]$release.bowl -gt 10) {
            throw 'Motion during held entry direction'
        }
    }
    $null = Read-SeatRecord $Peer 'OK same three original network bowls and no observer answer' "shared table $round"
    if ($Peer.side -ceq 'Observer') {
        $null = Read-SeatRecord $Peer 'OK native rat movement takes only its occupied bowl' "witness movement $round"
        $null = Read-SeatRecord $Peer 'OK chef owns the lifted bowl without a catch' "witness ownership $round"
        return
    }
    $null = Read-SeatRecord $Peer 'OK three native bowls share one level table without a marked answer' "level table $round"
    $null = Read-SeatRecord $Peer ($prefix + "seats $target ids=$Ids owner=$($Rat.client) ghosts=0") "native bowls $round"
    if (!$cook) { $null = Read-SeatRecord $Peer 'OK real D moves the same hidden mouse' "rat input $round" }
    $null = Read-SeatRecord $Peer 'OK native rat movement takes only its occupied bowl' "rat control $round"
    $key = if ($cook) { '-' } else { 'D' }
    $push = Read-SeatRecord $Peer ($prefix + "push $target ratMm=(?<rat>\d+) bowlMm=(?<bowl>\d+) " +
        "errorMm=(?<error>\d+) emptyMm=(?<empty>\d+) key=$key") "moving bowl $round"
    if ([int]$push.rat -le 120 -or [int]$push.bowl -le 120 -or [int]$push.error -gt 40 -or [int]$push.empty -gt 10 -or
        [Math]::Abs([int]$push.rat - [int]$push.bowl) -gt [int]$push.error + 1) {
        throw "$($Peer.role) wrong occupied or empty bowl movement $round"
    }
    if ($cook) {
        $null = Read-SeatRecord $Peer 'OK chef walked to the chosen bowl without a placement' "chef movement $round"
        $walk = Read-SeatRecord $Peer ($prefix + "walk $target choice=$Choice steps=(?<steps>\d+) " +
            'travelMm=(?<travel>\d+) errorMm=(?<error>\d+) peakMm=(?<peak>\d+)') "chef approach $round"
        if ([int]$walk.steps -le 0 -or [int]$walk.steps -gt 120 -or [int]$walk.travel -le 1000 -or [int]$walk.error -gt 150 -or [int]$walk.peak -gt 170) {
            throw "Wrong chef approach $round"
        }
        $null = Read-SeatRecord $Peer 'OK native E reaches the chosen bowl before timeout' "lift control $round"
        $lift = Read-SeatRecord $Peer ($prefix + "lift $target $picked contactMm=(?<distance>\d+) key=E leftMs=(?<left>\d+)") "native lift $round"
        if ([int]$lift.distance -le 0 -or [int]$lift.distance -gt 2250 -or [int]$lift.left -le 0 -or [int]$lift.left -gt 6000) { throw "Invalid lift reach or time $round" }
    }

    $null = Read-SeatRecord $Peer 'OK chef owns the lifted bowl without a catch' "lift ownership $round"
    $null = Read-SeatRecord $Peer ($prefix + "held $target $picked by=$($chef.actor) owner=$($chef.client) covered=$($round -eq 1)") "lifted bowl $round"
    if ($cook -and $round -eq 2) {
        $null = Read-SeatRecord $Peer 'OK separate E reaches the exposed rat before timeout' 'grab control'
        $grab = Read-SeatRecord $Peer ($prefix + "grab $target item=$item " +
            'contactMm=(?<distance>\d+) key=E leftMs=(?<left>\d+)') 'native grab'
        if ([int]$grab.distance -le 0 -or [int]$grab.distance -gt 2250 -or [int]$grab.left -le 0 -or [int]$grab.left -gt 2000) { throw 'Invalid grab reach or time' }
    }
}

# cards.ini.example sets the Gambler's own cooldown. Wait is logged in milliseconds.
$gambleCooldown = 30
$emptyCooldown = $gambleCooldown / 6

function Read-GambleRing([string]$Case, [double]$After) {
    $draw = $Case -ceq 'draw'
    $exit = $null
    foreach ($peer in $peers) {
        if ($Case -ceq 'tube') {
            # The chef hides the whole tube subtree. Both rat clients still have its native trigger.
            $visible = $peer.job -cne 'Chef'
            $tube = Read-SeatRecord $peer ("tubeProof r=$round id=(?<tube>$id) runner=$($jobs.None.actor) " +
                "raw=$visible visible=$visible active=(?<active>\d+) total=(?<total>\d+) distance=(?<mm>\d+)") 'native tube proof'
            if (!$exit) { $exit = $tube }
            if ($tube.tube -cne $exit.tube -or [uint64]$tube.tube -in $actors -or [int]$tube.mm -gt 100 -or
                [int]$tube.total -le 0 -or [int]$tube.active -gt [int]$tube.total -or ([int]$tube.active -gt 0) -ne $visible) {
                throw "$($peer.role) inconsistent tube identity, contact or colliders"
            }
        }
        $null = Read-SeatRecord $peer 'OK gamble ring rendered once at its original center until the shared deadline' "fixed ring $round-$Case"
    }
    $null = Read-SeatRecord $peers[0] 'OK only the final in-range free rats enter the native bowl draw' "final draw $round-$Case"
    $initial = if ($draw) { 2 } elseif ($Case -ceq 'run') { 1 } else { 0 }
    $final = if ($draw) { 2 } else { 0 }
    $pool = Read-SeatRecord $peers[0] ("pool r=$round case=$Case initial=$initial final=$final runner=(?<runner>$id) " +
        "from=(?<from>\d+) to=(?<to>\d+) chefMove=(?<move>\d+) tube=$($Case -ceq 'tube') cover=$($Case -ceq 'cover')") "candidate pool $round-$Case"
    $runner = if ($draw -or $Case -ceq 'run') { $jobs.Tarot.actor } else { $jobs.None.actor }
    if ($pool.runner -cne $runner -or
        [int]$pool.from -gt 6000 -or ([int]$pool.to -gt 6000) -ne ($Case -ceq 'run') -or
        ($Case -ceq 'run' -and [int]$pool.move -lt 100)) {
        throw "Wrong candidates or movement $round-$Case"
    }
    $xyz = '-?\d+,-?\d+,-?\d+'
    $result = if ($draw) { 'Taken' } else { 'Empty' }
    $shared = $null
    foreach ($peer in $peers) {
        $wireCount = if ($peer.hostSide) { 0 } else { 2 }
        $cook = $peer.job -ceq 'Chef'
        $escapes = $Case -ceq 'run' -and $peer.actor -ceq $runner
        $warned = !$cook -and ($draw -or $escapes)
        $firstWait = if (!$cook) { 0 } elseif ($draw) { 1000 * $gambleCooldown } else { 1000 * $emptyCooldown }
        $s = Read-SeatRecord $peer ("ring r=$round case=$Case epoch=$epoch chef=$($jobs.Chef.actor) center=(?<center>$xyz) " +
            "until=(?<until>$number) lit=(?<lit>$number) off=(?<off>$number) end=(?<end>$number) result=$result " +
            "point=(?<point>$xyz) radius=6000 alert=$warned tones=$([int]$warned) faded=$escapes " +
            "samples=(?<samples>\d+) drift=(?<drift>\d+) smoke=$([int]$draw) wire=$wireCount " +
            "firstWait=$firstWait wait=(?<wait>\d+) target=(?<target>$id)") "warning ring $round-$Case"
        # The host observes local dispatch in the casting frame. Guests can receive the same deadline later.
        $until = Read-SeatNumber $s.until
        $lit = Read-SeatNumber $s.lit
        $off = Read-SeatNumber $s.off
        if ($lit -le $After -or $lit -ge $until -or $until - $lit -gt .600001 -or
            ($peer.hostSide -and [math]::Abs($until - $lit - .5) -gt .000001) -or
            $off -le $lit -or $off -lt $until - .1 -or $off -gt $until + .25 -or (Read-SeatNumber $s.end) -lt $until) {
            throw "$($peer.role) wrong warning time $round-$Case"
        }
        if ([int]$s.samples -lt 2 -or [int]$s.drift -gt 10 -or [int]$s.wait -gt $firstWait -or
            ([int]$s.wait -gt 0) -ne $cook) {
            throw "$($peer.role) wrong warning motion or cooldown $round-$Case"
        }
        if (!$shared) { $shared = $s }
        foreach ($key in 'center','until','end','point','target') {
            if ($shared[$key] -cne $s[$key]) { throw "Different warning $key $round-$Case" }
        }
    }
    if (!$draw -and ($shared.target -cne '0' -or $shared.point -cne $shared.center)) {
        throw "Unexpected empty ring target or point $round-$Case"
    }
    if ($draw) {
        # Positions are millimetres. Allow for rounding both ends of a horizontal radius.
        $center,$point = $shared.center.Split(','),$shared.point.Split(',')
        $dx = [double]$point[0] - [double]$center[0]
        $dz = [double]$point[2] - [double]$center[2]
        if ($dx*$dx + $dz*$dz -gt 6002*6002 -or $shared.target -cnotin $jobs.Tarot.actor,$jobs.None.actor) {
            throw "Invalid ring selection $round"
        }
    }
    return $shared
}

function Test-CardsBowls {
    $prefix = "bowls r=$round stage="
    $run = Read-GambleRing run 0
    $escape = Read-GambleRing $(if ($round -eq 1) { 'tube' } else { 'cover' }) ((Read-SeatNumber $run.end) + $emptyCooldown)
    $pair = $target = $deadline = $answer = $ids = $null
    foreach ($peer in $peers) {
        $null = Read-SeatRecord $peer 'OK both meals settled in the original grips' "original grips $round"
        $held = Read-SeatRecord $peer ($prefix + "ready first=(?<first>$id) second=(?<second>$id) held=2") "both items $round"
        if (!$pair) { $pair = $held }
        if ($held.first -cne $pair.first -or $held.second -cne $pair.second -or $held.first -ceq $held.second -or
            [uint64]$held.first -in $actors -or [uint64]$held.second -in $actors) { throw "Wrong bowl items $round" }
        $null = Read-SeatRecord $peer 'OK both endpoints and witness saw the same native drop' "shared drop $round"
    }
    $selection = Read-GambleRing draw ((Read-SeatNumber $escape.end) + $emptyCooldown)
    foreach ($peer in $peers) {
        $null = Read-SeatRecord $peer 'OK only occupied seats report ready once' "table ready $round"
        $null = Read-SeatRecord $peer 'OK only the drawn rat sees the secret before the guess' "blind panel $round"
        $blind = Read-SeatRecord $peer ($prefix + "blind side=(?<side>Chef|Rat|Observer) actor=$($peer.actor) " +
            "target=(?<target>$id) turn=(?<turn>[01]) until=(?<until>$number) bowl=(?<bowl>[0-3]) " +
            "notices=(?<notices>\d+) wire=(?<wire>\d+) ready=(?<ready>\d+) secret=(?<secret>True|False) " +
            "ids=(?<ids>-|$id/$id/$id) dropped=(?<dropped>$id) kept=(?<kept>$id)") "blind notice $round"
        if ($null -eq $target) { $target = $blind.target }
        if ($target -cne $blind.target -or $target -cne $selection.target) { throw "Wrong target $round" }
        $picked = $target -ceq $jobs.Tarot.actor
        $dropped = if ($picked) { $pair.first } else { $pair.second }
        $kept = if ($picked) { $pair.second } else { $pair.first }
        if ($blind.dropped -cne $dropped -or $blind.kept -cne $kept) { throw "Wrong dropped or retained item $round" }

        $peer.side = if ($peer.job -ceq 'Chef') { 'Chef' } elseif ($peer.actor -ceq $target) { 'Rat' } else { 'Observer' }
        $playing = $peer.side -cne 'Observer'
        $knows = $peer.side -ceq 'Rat'
        if ($blind.side -cne $peer.side -or $blind.secret -cne [string]$knows -or
            ($blind.bowl -cne '0') -ne $knows -or [int]$blind.turn -ne [int]$playing -or
            [int]$blind.notices -ne 2 * [int]$playing -or [int]$blind.wire -ne 2 * [int]($playing -and !$peer.hostSide) -or
            [int]$blind.ready -ne [int]$playing -or ($blind.ids -cne '-') -ne $playing -or
            ((Read-SeatNumber $blind.until) -gt 0) -ne $playing) { throw "$($peer.role) bad private bowl state $round" }
        if ($knows) { $answer = [int]$blind.bowl; $rat = $peer }
        if ($playing) {
            if (!$deadline) {
                $deadline = $blind.until
                $ids = $blind.ids
                $native = [Collections.Generic.HashSet[uint64]]::new()
                foreach ($bowl in $ids.Split('/')) {
                    if (!$native.Add($bowl) -or [uint64]$bowl -in $actors -or $bowl -cin $pair.first,$pair.second) {
                        throw "Invalid native bowl IDs $round"
                    }
                }
            }
            if ($blind.until -cne $deadline) { throw "Different decision deadlines $round" }
            if ($blind.ids -cne $ids) { throw "Different native bowl IDs $round" }
        }
    }

    # Only the rat knows the answer. Check both perspectives of the same physical lift before reading the result.
    $choice = if ($round -eq 1) { $answer % 3 + 1 } else { $answer }
    $null = Read-SeatRecord $jobs.Chef "OK blind chef uses only the selected rat's observed hand" "choice source $round"
    foreach ($peer in $peers) { Test-CardsTable $peer $rat $ids $choice }
    $caught = if ($round -eq 1) { '-' } else { $target }
    $outcome = if ($round -eq 1) { 'Miss' } else { 'Hit' }
    $notices = if ($round -eq 1) { 4 } else { 5 }
    $finish = $null
    foreach ($peer in $peers) {
        $side = $peer.side
        $result = $prefix + "result side=$side actor=$($peer.actor) target=$target "
        if ($side -ceq 'Observer') {
            $result += 'turn=0 until=0(?:[.,]0+)? bowl=0 result=None notices=0 wire=0'
        } else {
            $received = if ($peer.hostSide) { 0 } else { $notices }
            $result += "turn=1 until=(?<until>$number) bowl=0 result=$outcome notices=$notices wire=$received"
        }
        $null = Read-SeatRecord $peer 'OK physical choice resolved once and original bodies returned' "single resolution $round"
        $end = Read-SeatRecord $peer ($result + " held=$caught free=True") "bowl result $round"
        if ($side -cne 'Observer') {
            if (!$finish) { $finish = $end.until }
            if ((Read-SeatNumber $end.until) -le 0 -or $finish -cne $end.until) { throw "Different result deadlines $round" }
        }
        Test-CardsHand $peer $answer
        $null = Read-SeatRecord $peer "OK original body back under its owner's control" "body ownership $round"
        $null = Read-SeatRecord $peer ($prefix + "return target=$target moved=True released=True clear=True") "return to play $round"
    }
}

# Session still listens while the host waits for both guests to return. Only round two had a guest chef.
function Read-CardsRetiredSight($Peer) {
    if (!$Peer.hostSide -or $round -ne 2) { return }
    while ($Peer.queue.Count -and $Peer.queue.Peek().StartsWith('retired sight ')) {
        $null = Read-SeatRecord $Peer ("retired sight epoch=$epoch sender=$($jobs.Chef.client) " +
            "chef=$($jobs.Chef.actor) rat=($($jobs.Tarot.actor)|$($jobs.None.actor)) valid=True") 'retired sight'
    }
}

$previous = $null
foreach ($round in 1,2) {
    $seats = Read-SeatRoster $round Gambler Tarot
    $epoch,$actors,$jobs = $seats.epoch,$seats.actors,$seats.jobs
    foreach ($peer in $peers) {
        $null = Read-SeatRecord $peer 'OK new Cards preset keeps empty cage movement enabled' "cage default $round"
    }
    Test-CardsDraw
    # Measure half a second of movement from one metre inside the radius, independently of the later skill cast.
    $mode = if ($round -eq 1) { 'walk' } else { 'sprint' }
    $null = Read-SeatRecord $jobs.Tarot 'OK empty handed stationary runner before the pace sample' "pace start $round"
    $null = Read-SeatRecord $jobs.Tarot 'OK native pace measured from one metre inside the edge' "pace input $round"
    $pace = Read-SeatRecord $jobs.Tarot ("pace r=$round actor=$($jobs.Tarot.actor) mode=$mode " +
        'start=(?<start>\d+) finish=(?<finish>\d+) travel=(?<travel>\d+) ms=(?<ms>\d+) steps=(?<steps>\d+) escaped=(?<escaped>True|False)') "pace sample $round"
    if ([math]::Abs([int]$pace.start - 5000) -gt 30 -or [math]::Abs([int]$pace.ms - 500) -gt 25 -or
        [int]$pace.steps -le 0 -or [int]$pace.travel -le 0 -or [int]$pace.finish -le [int]$pace.start -or
        [int]$pace.finish - [int]$pace.start -gt [int]$pace.travel + 2 -or
        $pace.escaped -cne [string]([int]$pace.finish -gt 6000)) {
        throw "Invalid $mode measurement $round"
    }
    Write-Output $pace[0]
    Test-CardsBowls
    foreach ($peer in $peers) {
        $frames = if ($peer.hostSide) { '0' } else { '[1-9]\d*' }
        $cook = $peer.job -ceq 'Chef'
        $pilot = $peer.job -ceq 'Tarot'
        $requests = 3 * [int]($peer.hostSide -and $round -eq 2)
        $readyIn = if ($peer.hostSide) { 1 + [int]($peer.side -ceq 'Observer') } else { 0 }
        $tarotIn = [int]($peer.hostSide -and !$pilot)
        $tarotOut = [int](!$peer.hostSide -and !$cook)
        $null = Read-SeatRecord $peer 'OK no late tarot events or views' "late tarot guard $round"
        $null = Read-SeatRecord $peer 'OK cards messages and private renderers complete' "private renderers $round"
        $null = Read-SeatRecord $peer ("cardsEnd r=$round epoch=$epoch frames=$frames taunts=$([int]$pilot * 2) " +
            "shifts=$(3 * [int]$cook) requests=$requests readyIn=$readyIn tarotIn=$tarotIn tarotOut=$tarotOut clear=True") "round $round counters"
        Read-CardsRetiredSight $peer
        $null = Read-SeatRecord $peer 'OK lobby retires match' "round $round retirement"
        $null = Read-SeatRecord $peer 'OK private card views retired in lobby' "round $round view cleanup"
        $null = Read-SeatRecord $peer 'OK trailing packets match retired round' "retired packets $round"
        $null = Read-SeatRecord $peer "cardsLobby r=$round epoch=0 clear=True" "round $round lobby cleanup"
        Read-CardsRetiredSight $peer
    }
    $previous = $epoch
}
Complete-SeatEvidence 2
