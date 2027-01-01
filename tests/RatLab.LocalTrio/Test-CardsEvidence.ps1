#Requires -Version 7.0
# Exercise both controlled hands across seat assignments and bowl locations, or replay copies of the real logs.
[CmdletBinding(DefaultParameterSetName='Synthetic')]
param(
    [Parameter(ParameterSetName='Replay', Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Replay', Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/SeatSamples.ps1" -Scenario Cards

function New-GambleRing([string]$Kind, [int]$Start) {
    $draw = $Kind -ceq 'draw'
    $run = $Kind -ceq 'run'
    if ($Kind -ceq 'tube') {
        $active = if ($cook) { 0 } else { 4 }
        "tubeProof r=$r id=297 runner=$($body[$partner]) raw=$(!$cook) visible=$(!$cook) active=$active total=7 distance=26"
    }
    'OK gamble ring rendered once at its original center until the shared deadline'
    if ($Role -ceq 'host') {
        'OK only the final in-range free rats enter the native bowl draw'
        $runner = if ($draw -or $run) { $body[$caster] } else { $body[$partner] }
        $metrics = if ($draw) { 'initial=2 final=2' } elseif ($run) { 'initial=1 final=0' } else { 'initial=0 final=0' }
        $movement = if ($run) { 'from=5840 to=6320 chefMove=310' } else { 'from=1687 to=1687 chefMove=0' }
        "pool r=$r case=$Kind $metrics runner=$runner $movement tube=$($Kind -ceq 'tube') cover=$($Kind -ceq 'cover')"
    }
    $center = '-9237,0,-3924'
    $point = if (!$draw) { $center } elseif ($victim -ceq $caster) { '-10887,110,-4274' } else { '-10887,110,-3574' }
    $result = if ($draw) { 'Taken' } else { 'Empty' }
    $lit = if ($Role -ceq 'host') { "$Start.000" } else { "$Start.042" }
    $messages = if ($Role -ceq 'host') { 0 } else { 2 }
    $warned = !$cook -and ($draw -or ($run -and $pilot))
    $firstWait = if (!$cook) { 0 } elseif ($draw) { 30000 } else { 5000 }
    $wait = if (!$cook) { 0 } elseif ($draw) { 29630 } else { 4800 }
    $picked = if ($draw) { $target } else { 0 }
    "ring r=$r case=$Kind epoch=$epoch chef=$($body[$chef]) center=$center until=$Start.500 lit=$lit off=$Start.535 " +
        "end=$Start.521 result=$result point=$point radius=6000 alert=$warned tones=$([int]$warned) " +
        "faded=$($run -and $pilot) samples=10 drift=0 smoke=$([int]$draw) wire=$messages " +
        "firstWait=$firstWait wait=$wait target=$picked"
}

function New-CardsLog([string]$Role, [int]$Case) {
    $clients = @{ host=0; one=8; two=5 }
    $lines = @(New-SeatHeader)
    foreach ($r in 1,2) {
        $chef = if ($r -eq 1) { 'host' } else { 'one' }
        $caster = if ($Case % 2) { 'two' } elseif ($r -eq 1) { 'one' } else { 'host' }
        $partner = $roles.Where({ $_ -notin $chef,$caster })[0]
        $epoch = 80 + $r
        $pilot = $Role -eq $caster
        $cook = $Role -eq $chef
        $job = if ($cook) { 'Chef' } elseif ($pilot) { 'Tarot' } else { 'None' }
        $body = @{ host=100*$r+3; one=100*$r+1; two=100*$r+2 }
        $local = $body[$Role]
        $lines += 'OK assigned a real Gambler, Tarot and ordinary partner'
        $lines += "cards r=$r epoch=$epoch local=$($clients[$Role]) job=$job actor=$local " +
            "chef=$($body[$chef])/$($clients[$chef]) tarot=$($body[$caster])/$($clients[$caster]) partner=$($body[$partner])/$($clients[$partner])"
        $lines += "voice stage=cards$r mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False"
        $lines += 'OK three peers agree on assignments and builds','OK new Cards preset keeps empty cage movement enabled'
        $lines += "tarot meal r=$r caster=0.13000 target=0.88000"
        if ($pilot) {
            $lines += "tarot eye r=$r selected=$($body[$partner]) expected=$($body[$partner])",'OK tarot original eye selected partner'
        }
        $lines += 'OK tarot pair in reach and empty caster'
        $card = if ($r -eq 1) { 7 } else { 8 }
        $mode = if ($r -eq 1) { "fool-death ticket=$(4+($Case-1)%4)" } else { "lovers ticket=$(57+($Case-1)%12)" }
        $beforeA,$beforeB = '0.125000','0.875000'
        $afterA,$afterB = $beforeA,$beforeB
        if ($r -eq 2) {
            $beforeA,$beforeB = '0.843750','0.968750'
            $afterA = $afterB = '0.906250'
        }
        foreach ($stage in 'setup','draw','retry','expired') {
            $drawn = $stage -ne 'setup'
            $calls = $wait = 0
            if ($pilot -and $drawn) {
                $calls = if ($stage -eq 'draw') {1} else {2}
                $wait = @{ draw=29; retry=28; expired=25 }[$stage]
                if ($stage -ne 'expired') { $lines += "cardsF r=$r actor=$local count=$calls control=True" }
            }
            if ($Role -eq 'host' -and $stage -eq 'draw') {
                $lines += "cards-effect r=$r epoch=$epoch casterBefore=$beforeA targetBefore=$beforeB casterAfter=$afterA targetAfter=$afterB draw=$mode"
            }
            $seen = $result = $reveal = $face = 0
            $until = '0.000000'
            if (!$cook -and $drawn) {
                $seen = 1
                $result = $card
                $reveal = if ($card -eq 7) {9} else {$card}
                $until = '68.123456'
                if ($stage -ne 'expired') { $face = $card }
            }
            $full = !$cook -and $stage -in 'draw','retry'
            $mate = $delta = $shown = 0
            if (!$cook -and $drawn -and $card -eq 8) {
                $mate = $body[$caster]
                $delta = -6
                if ($full) { $shown = if ($pilot) { -$delta } else { $delta } }
            }
            if ($full) {
                $title = if ($card -eq 7) { '愚者' } else { '恋人 · 平分饱食度' }
                $text = '空牌，没有效果'
                $who = $with = '-'
                $by = if ($pilot) { '由你抽的' } else { "由 $caster 抽的" }
                if ($card -eq 8) {
                    $who,$with = if ($pilot) { $partner,'你' } else { '你',$caster }
                    $text = if ($pilot) { '平分后你多了 6 点' } else { '平分后你少了 6 点' }
                }
                $lines += "tarot canvas r=$r target=$who mate=$with title=$title effect=$text by=$by vertices=32 culled=False legible=True"
            }
            $flashed = !$cook -and $r -eq 1 -and $drawn
            $lines += "cards-tarot stage=$stage r=$r epoch=$epoch food=404 held=1 owner=$($clients[$partner]) seen=$seen " +
                "card=$result reveal=$reveal until=$until face=$face alerts=0 wait=$wait.000 taunts=$calls " +
                "partner=$mate delta=$delta shown=$shown full=$full free=True flashed=$flashed"
            $lines += "OK tarot original custody and alarm $stage","OK tarot one real draw and mouse recipients $stage",
                "OK tarot original deadline and cooldown $stage","OK tarot actual mouse card window $stage"
        }

        # Include a spectator-host in round two as well as an occupied host. Network ID zero is legal.
        $victim = if (($Case + $r) % 4 -in 1,2) { $caster } else { $partner }
        $target = $body[$victim]
        $drop,$keep = if ($victim -eq $caster) { 601,602 } else { 602,601 }
        $secret = $Role -eq $victim
        $side = if ($secret) { 'Rat' } elseif ($cook) { 'Chef' } else { 'Observer' }
        $playing = $secret -or $cook
        $answer = 1 + ($Case - 1) % 3
        $pending = if ($secret) { $answer } else { 0 }
        $turn = [int]$playing
        $wire = [int]($playing -and $Role -ne 'host')
        $end = if ($playing) { '89.625' } else { '0' }
        $ids = if ($playing) { '0/712/703' } else { '-' }
        if ($pilot) {
            $pace = if ($r -eq 1) { 'walk' } else { 'sprint' }
            # Exercise both sides of the boundary without predicting which outcome a real sprint will produce.
            $travel = if ($r -eq 1) { 510 } else { 1000 + ($Case % 2) }
            $lines += 'OK empty handed stationary runner before the pace sample','OK native pace measured from one metre inside the edge'
            $lines += "pace r=$r actor=$local mode=$pace start=5000 finish=$(5000+$travel) travel=$travel ms=500 steps=25 escaped=$($travel -gt 1000)"
        }
        $lines += New-GambleRing run 70
        $lines += New-GambleRing $(if ($r -eq 1) { 'tube' } else { 'cover' }) 76
        $lines += 'OK both meals settled in the original grips',"bowls r=$r stage=ready first=601 second=602 held=2"
        if ($playing) {
            $lines += "kitchenNotice phase=Preparing side=$side actor=$local bowl=$pending wire=$wire left=4.935 valid=True"
            $lines += "kitchenReady actor=$local turn=1 direct=$($Role -eq 'host') valid=True"
            $lines += "kitchenNotice phase=Pending side=$side actor=$local bowl=0 wire=$(2*$wire) left=5.940 valid=True"
        }
        $lines += 'OK both endpoints and witness saw the same native drop'
        $lines += New-GambleRing draw 82
        $lines += 'OK only occupied seats report ready once',
            'OK only the drawn rat sees the secret before the guess'
        $lines += "bowls r=$r stage=blind side=$side actor=$local target=$target turn=$turn until=$end bowl=$pending " +
            "notices=$(2*$turn) wire=$(2*$wire) ready=$turn secret=$secret ids=$ids dropped=$drop kept=$keep"
        $choice = if ($r -eq 1) { @(2,3,1)[$answer-1] } else { $answer }
        $item = @(0,712,703)[$choice-1]
        if ($cook) { $lines += "OK blind chef uses only the selected rat's observed hand" }
        if ($secret -and $r -eq 1) {
            $lines += "table r=1 stage=release target=$target axis=right stillMs=200 ratMm=1 bowlMm=0 neutral=True"
        }
        $lines += 'OK same three original network bowls and no observer answer'
        if ($playing) {
            $lines += 'OK three native bowls share one level table without a marked answer'
            $lines += "table r=$r stage=seats target=$target ids=$ids owner=$($clients[$victim]) ghosts=0"
        }
        if ($secret) { $lines += 'OK real D moves the same hidden mouse' }
        $lines += 'OK native rat movement takes only its occupied bowl'
        if ($playing) {
            $key = if ($cook) { '-' } else { 'D' }
            $lines += "table r=$r stage=push target=$target ratMm=180 bowlMm=178 errorMm=3 emptyMm=0 key=$key"
        }
        if ($cook) {
            $lines += 'OK chef walked to the chosen bowl without a placement'
            $lines += "table r=$r stage=walk target=$target choice=$choice steps=45 travelMm=2500 errorMm=35 peakMm=93"
            $lines += 'OK native E reaches the chosen bowl before timeout'
            $lines += "table r=$r stage=lift target=$target choice=$choice item=$item contactMm=1495 key=E leftMs=3976"
        }
        $left = if ($wire -and $Case % 2) { '-0.020' } else { '0.120' }
        $lift = "kitchenNotice phase=Lifting side=$side actor=$local bowl=0 wire=$(3*$wire) left=$left valid=True"
        if ($playing -and $left -eq '0.120') { $lines += $lift }
        $lines += 'OK chef owns the lifted bowl without a catch'
        if ($playing) {
            $lines += "table r=$r stage=held target=$target choice=$choice item=$item by=$($body[$chef]) owner=$($clients[$chef]) covered=$($r -eq 1)"
        }
        if ($playing -and $left -ne '0.120') { $lines += $lift }
        if ($playing -and $r -eq 2) {
            $lines += "kitchenNotice phase=Chasing side=$side actor=$local bowl=0 wire=$(4*$wire) left=1.965 valid=True"
        }
        if ($cook -and $r -eq 2) {
            $lines += 'OK separate E reaches the exposed rat before timeout'
            $lines += "table r=$r stage=grab target=$target item=$item contactMm=1600 key=E leftMs=1650"
        }
        $held = if ($r -eq 1) { '-' } else { $target }
        $outcome = if (!$playing) { 'None' } elseif ($r -eq 1) { 'Miss' } else { 'Hit' }
        $notices = if ($r -eq 1) { 4 } else { 5 }
        $until = if ($playing) { '87.500' } else { '0' }
        if ($playing) {
            $lines += "kitchenNotice phase=$outcome side=$side actor=$local bowl=0 wire=$($notices*$wire) left=1.214 valid=True"
        }
        $lines += 'OK physical choice resolved once and original bodies returned'
        $lines += "bowls r=$r stage=result side=$side actor=$local target=$target turn=$turn until=$until bowl=0 " +
            "result=$outcome notices=$($notices*$turn) wire=$($notices*$wire) held=$held free=True"
        $lines += "OK original body back under its owner's control","bowls r=$r stage=return target=$target moved=True released=True clear=True"
        $frames = if ($Role -eq 'host') { 0 } else { 244 }
        $hostInput = 3 * [int]($r -eq 2 -and $Role -eq 'host')
        $readyIn = if ($Role -eq 'host') { [int]($chef -ne 'host') + [int]($victim -ne 'host') } else { 0 }
        $request = [int]($Role -eq 'host' -and !$pilot)
        $message = [int]($Role -ne 'host' -and !$cook)
        $lines += 'OK no late tarot events or views','OK cards messages and private renderers complete'
        $lines += "cardsEnd r=$r epoch=$epoch frames=$frames taunts=$calls shifts=$(3 * [int]$cook) requests=$hostInput " +
            "readyIn=$readyIn tarotIn=$request tarotOut=$message clear=True"
        $lateSight = $Role -eq 'host' -and $r -eq 2 -and $Case % 2 -eq 0
        $sight = "retired sight epoch=$epoch sender=$($clients[$chef]) chef=$($body[$chef])"
        if ($lateSight) { $lines += "$sight rat=$($body[$caster]) valid=True" }
        $lines += 'OK lobby retires match','OK private card views retired in lobby',
            'OK trailing packets match retired round',"cardsLobby r=$r epoch=0 clear=True"
        if ($lateSight) { $lines += "$sight rat=$($body[$partner]) valid=True" }
    }
    Complete-SeatSample $Role $lines 2
}

if ($synthetic) {
    foreach ($case in 1..12) {
        foreach ($role in $roles) {
            New-CardsLog $role $case | Set-Content -LiteralPath "$dir/$Token-$role.log" -Encoding utf8
        }
        Invoke-SeatCheck
        foreach ($r in 1,2) {
            Test-SeatRejection host "(cards-effect r=$r .+?targetAfter=)\S+" '${1}0.123456' 'Wrong hunger change'
            Test-SeatRejection host "(cards-effect r=$r .+?casterAfter=)\S+" '${1}0.123456' 'Wrong hunger change'
        }
        if ($case -eq 2) {
            # Leave more than two seconds but less than five after an empty ring.
            Test-SeatRejection $roles '(ring r=1 case=run .*?end=)70\.521' '${1}71.100' 'wrong warning time 1-tube'
            Test-SeatRejection $roles '(ring r=2 case=cover .*?end=)76\.521' '${1}77.100' 'wrong warning time 2-draw'
            # Same final average, different change. Agreement between peers alone is insufficient.
            Test-SeatRejection host 'casterBefore=0.843750 targetBefore=0.968750' 'casterBefore=0.873750 targetBefore=0.938750' 'Wrong Lovers share round 2'
            Test-SeatRejection host '(retired sight epoch=)82' '${1}81' 'retired sight'
            Test-SeatRejection host '(retired sight .*?sender=)8' '${1}5' 'retired sight'
            Test-SeatRejection host '(retired sight .*?rat=)\d+' '${1}201' 'retired sight'
            Test-SeatRejection host '(retired sight .*?valid=)True' '${1}False' 'retired sight'
            Test-SeatRejection host '(cardsLobby r=2 epoch=0 clear=True\r?\n[^\r\n]* retired sight .*?valid=)True' '${1}False' 'retired sight'
            Test-SeatRejection two '(cards-tarot stage=draw r=1 .*?partner=)0' '${1}102' 'Wrong mouse draw'
            Test-SeatRejection host '(cards-tarot stage=draw r=2 .*?shown=)6' '${1}-6' 'wrong personalized card'
            Test-SeatRejection two '(cards-tarot stage=draw r=2 .*?shown=)-6' '${1}6' 'wrong personalized card'
        }
    }
}

# The live two-mouse deal always produces a nonzero transfer. Check the same display
# assertion separately for a tie, a nonparticipant and the Fool's temporary Lovers face.
if ($synthetic) {
    & {
        $null = . $checker -Destination $dir -Token $Token
        $jobs = @{ Tarot=@{role='host'}; None=@{role='two'} }
        # The Fool's temporary Lovers face shows only its name.
        function Test-CaptionSample($Viewer, $Change, $Title, $Target, $Mate, $Effect, $Valid, $Card = 8) {
            $by = if ($Card -eq 7) { '-' } elseif ($Viewer -ceq 'host') { '由你抽的' } else { '由 host 抽的' }
            $panel = @{target=$Target; mate=$Mate; title=$Title; effect=$Effect; by=$by; vertices=32}
            try {
                Test-TarotCanvas @{role=$Viewer} $panel $Card $Change 8
            } catch {
                if ($Valid -or !$_.Exception.Message.Contains('wrong tarot canvas')) { throw }
                $script:count++
                return
            }
            if (!$Valid) { throw "Wrong caption accepted for $Viewer $Title $Target $Mate $Effect" }
        }
        $split = '恋人 · 平分饱食度'
        Test-CaptionSample host 0 $split two 你 '现在一样饱' $true
        Test-CaptionSample two 0 $split 你 host '现在一样饱' $true
        Test-CaptionSample host 0 $split two 你 '平分后你少了 0 点' $false
        Test-CaptionSample host 0 $split 你 host '现在一样饱' $false
        Test-CaptionSample observer 0 $split two host '现在一样饱' $true
        Test-CaptionSample observer 0 $split 你 host '现在一样饱' $false
        Test-CaptionSample observer 0 $split two host '平分后你多了 6 点' $false
        Test-CaptionSample two 0 '恋人' '-' '-' '' $true 7
        Test-CaptionSample two 0 $split '-' '-' '' $false 7
        Test-CaptionSample two 0 '恋人' '你' 'host' '现在一样饱' $false 7
    }
}
$first = Get-Content -LiteralPath "$dir/$Token-one.log" -Encoding utf8
$pilot = if ($first -cmatch ' cards r=1 .* job=Tarot ') { 'one' } else { 'two' }
$observer = if ($first -cmatch ' bowls r=1 stage=blind side=Observer ') { 'one' } else { 'two' }
$mouse = if ($observer -eq 'one') { 'two' } else { 'one' }
Test-SeatWire
Test-SeatRejection host 'draw=fool-death ticket=\d+' 'draw=fool-death ticket=3' 'hunger sample 1'
# Tickets 8 and 9 now draw Angel. They must never count as a successful Fool selection.
foreach ($ticket in 8,9,10) {
    Test-SeatRejection host 'draw=fool-death ticket=\d+' "draw=fool-death ticket=$ticket" 'hunger sample 1'
}
Test-SeatRejection host 'draw=lovers ticket=\d+' 'draw=lovers ticket=56' 'hunger sample 2'
Test-SeatRejection host 'draw=lovers ticket=\d+' 'draw=lovers ticket=69' 'hunger sample 2'
Test-SeatRejection one 'card=7 reveal=9' 'card=7 reveal=7' 'Wrong mouse draw'
Test-SeatRejection two 'card=7 reveal=9' 'card=9 reveal=9' 'Wrong mouse draw'
Test-SeatRejection one 'card=7 reveal=9' 'card=7 reveal=14' 'Wrong mouse draw'
Test-SeatRejection two 'card=7 reveal=9' 'card=7 reveal=15' 'Wrong mouse draw'
Test-SeatRejection $roles '(cards-tarot stage=draw r=1 .*?free=)True' '$1False' 'Invalid body or borrowed face'
Test-SeatRejection one '(cards-tarot stage=draw r=1 .*?flashed=)True' '$1False' 'Invalid body or borrowed face'
Test-SeatRejection host '(cards-tarot stage=draw r=1 .*?flashed=)False' '$1True' 'Invalid body or borrowed face'
Test-SeatRejection two '(cards-tarot stage=retry r=2 .*?flashed=)False' '$1True' 'Invalid body or borrowed face'
Test-SeatRejection one '(cards-tarot stage=draw r=1 .*?held=)1' '${1}0' 'Wrong tarot display or possession'
Test-SeatRejection host '(cards-tarot stage=draw r=1 .*?alerts=)0' '${1}1' 'Wrong tarot display or possession'
Test-SeatRejection one '(tarot canvas r=1 .*?title=)愚者' '$1死神' 'wrong tarot canvas'
Test-SeatRejection host '(kitchenNotice phase=Preparing .*?left=)\S+' '${1}6.000' 'Wrong notice window 1-Preparing'
Test-SeatRejection host '(kitchenNotice phase=Pending .*?left=)\S+' '${1}7.940' 'Wrong notice window 1-Pending'
Test-SeatRejection one '(kitchenNotice phase=Chasing side=Chef .*?left=)\S+' '${1}2.201' 'Wrong notice window 2-Chasing'
Test-SeatRejection host $channelPattern 'advanced.v47' 'Advanced wire layout'
Test-SeatRejection one $channelPattern 'advanced.v44' 'Advanced wire layout'
Test-SeatRejection two $channelPattern 'advanced.v45' 'Advanced wire layout'
Test-SeatRejection host $channelPattern 'advanced.v46' 'Advanced wire layout'
Test-SeatRejection $pilot '( cards r=1 .+?job=)Tarot' '${1}Unknown' 'round 1 identity'
Test-SeatRejection one 'plugins=\d+\.\d+\.\d+ ' 'plugins=0.0.0 ' 'four modules'
Test-SeatRejection one 'MVID=[a-f0-9]{32}' ('MVID=' + ('e'*32)) 'inconsistent module IDs'
Test-SeatRejection two ' profile stage=exit saveHook=True' ' profile stage=exit saveHook=False' 'final isolation'
Test-SeatRejection one ' voice stage=cards2 mode=Disabled' ' voice stage=cards2 mode=Open' 'silent round 2'
Test-SeatRejection one '( cards r=2 .+?job=)Chef' '$1None' 'wrong roster 2'
Test-SeatRejection two '( cards r=1 .+?chef=)\d+/' '${1}4999999/' 'wrong roster 1'
Test-SeatRejection host '( cards r=1 epoch=)\d+' '${1}4294967296' 'Invalid epoch'
Test-SeatRejection $pilot '(tarot eye r=1 selected=)\d+' '${1}4999999' 'tarot aim'
Test-SeatRejection host 'tarot meal r=1 caster=\S+ target=\S+' 'tarot meal r=1 caster=0.5 target=0.5' 'No hunger difference'
Test-SeatRejection $pilot '(cardsF r=1 actor=\d+ count=)1' '${1}2' 'native F 1-draw'
Test-SeatRejection $pilot '(cardsF r=1 .+?count=2 control=)True' '$1False' 'native F 1-retry'
Test-SeatRejection one 'cards-tarot stage=draw r=1' 'cards-tarot stage=retry r=1' 'draw 1-draw'
Test-SeatRejection host 'cards-effect r=1' 'cards-effect r=2' 'hunger sample 1'
Test-SeatRejection host '(cards-effect r=2 .*?casterAfter=)\S+' '${1}1.500000' 'Invalid hunger range'
Test-SeatRejection host '(cards-tarot stage=setup r=1 .*?seen=)0' '${1}1' 'Leaked tarot result'
Test-SeatRejection one '(cards-tarot stage=setup r=2 .*?card=)0' '${1}3' 'Leaked tarot result'
# Neither the host chef in round one nor the guest chef in round two may receive a card, even an anonymous one.
foreach ($r in 1,2) {
    $cook = if ($r -eq 1) { 'host' } else { 'one' }
    foreach ($field in 'seen','card','reveal','until','face','partner','delta','shown') {
        Test-SeatRejection $cook "(cards-tarot stage=draw r=$r .*? $field=)\S+" '${1}1' 'Leaked tarot result'
    }
    Test-SeatRejection $cook "(cards-tarot stage=retry r=$r .*?full=)False" '${1}True' 'Leaked tarot result'
    Test-SeatRejection $cook "(cards-tarot stage=expired r=$r .*?seen=)0" '${1}1' 'Leaked tarot result'
    Test-SeatRejection $cook "(cardsEnd r=$r .*?tarotOut=)0" '${1}1' "round $r counters"
    $leakedView = "tarot canvas r=$r target=塔罗师翻牌 title=恋人 effect=两只鼠平分饱食度 vertices=32 culled=False legible=True"
    Test-SeatRejection $cook "cards-tarot stage=draw r=$r " "$leakedView`n[Trio17] $cook t=1.000 cards-tarot stage=draw r=$r " 'unexpected chef tarot canvas'
    Test-SeatRejection $cook "(bowls r=$r stage=return .*?clear=True)" ('${1}' + "`n[Trio17] $cook t=1.000 $leakedView") "late tarot guard $r"
}
Test-SeatRejection two 'OK no late tarot events or views' 'OK skipped' 'late tarot guard'
Test-SeatRejection two '(cards-tarot stage=draw r=2 .*?card=)8' '${1}3' 'Wrong mouse draw'
Test-SeatRejection host '(cards-tarot stage=retry r=2 .*?shown=)-?\d+' '${1}0' 'wrong personalized card'
Test-SeatRejection two '(cards-tarot stage=expired r=2 .*?shown=)0' '${1}2' 'wrong personalized card'
Test-SeatRejection two '(cards-tarot stage=expired r=2 .*?partner=)\d+' '${1}4999999' 'Wrong mouse draw'
Test-SeatRejection two '(cards-tarot stage=retry r=2 .*?delta=)-?\d+' '${1}0' 'Wrong mouse draw'
Test-SeatRejection one '(cards-tarot stage=draw r=1 .*?full=)True' '${1}False' 'wrong personalized card'
Test-SeatRejection host '(tarot canvas r=2 target=).+? mate=' '${1}塔罗师翻牌 mate=' 'wrong tarot canvas'
Test-SeatRejection two '(tarot canvas r=2 .*?effect=).+? by=' '${1}饱食度 +6% by=' 'wrong tarot canvas'
Test-SeatRejection host '(tarot canvas r=2 .*?effect=).+? by=' '${1}饱食度 0% by=' 'wrong tarot canvas'
Test-SeatRejection one '(tarot canvas r=1 .*? by=).+? vertices=' '${1}由 host 抽的 vertices=' 'wrong tarot canvas'
# The two mice can trade roles in a real replay. In either order each sees "you" on their own row.
foreach ($viewer in 'host','two') {
    $recipient = Select-String -LiteralPath "$dir/$Token-$viewer.log" -CaseSensitive -Pattern ' cards r=2 .* job=None ' -Quiet
    $reverse = if ($recipient) { '多' } else { '少' }
    $prefix = '(tarot canvas r=2 .*?effect=).+? by='
    Test-SeatRejection $viewer '(tarot canvas r=2 .*?effect=平分后你)[多少]' ('${1}' + $reverse) 'wrong tarot canvas'
    Test-SeatRejection $viewer '(tarot canvas r=2 target=)(\S+) mate=(\S+) ' '${1}${3} mate=${2} ' 'wrong tarot canvas'
    Test-SeatRejection $viewer '(tarot canvas r=2 .*?effect=\S+ )(\d+) 点' '${1}−${2} 点' 'wrong tarot canvas'
    Test-SeatRejection $viewer '(tarot canvas r=2 .*?effect=\S+ )(\d+) 点' '${1}${2}%' 'wrong tarot canvas'
    Test-SeatRejection $viewer '(tarot canvas r=2 .*?effect=\S+ )\d+ 点' '${1}51 点' 'wrong tarot canvas'
    Test-SeatRejection $viewer $prefix '${1}现在一样饱 by=' 'wrong tarot canvas'
    Test-SeatRejection $viewer $prefix '${1}饱食度 · host −6% · two +6% by=' 'wrong tarot canvas'
    Test-SeatRejection $viewer 'title=恋人 · 平分饱食度' 'title=恋人' 'wrong tarot canvas'
}
Test-SeatRejection two 'title=恋人 · 平分饱食度' 'title=太阳' 'wrong tarot canvas'
Test-SeatRejection one '(tarot canvas r=1 .*?vertices=)\d+' '${1}0' 'wrong tarot canvas'
Test-SeatRejection two 'culled=False legible=True' 'culled=True legible=True' 'readable tarot'
Test-SeatRejection host 'culled=False legible=True' 'culled=False legible=False' 'readable tarot'
Test-SeatRejection host ' draw=lovers' ' draw=natural' 'hunger sample 2'
Test-SeatRejection one 'OK new Cards preset keeps empty cage movement enabled' 'OK missing' 'cage default'
Test-SeatRejection two '(cards-tarot stage=draw r=1 .*?seen=)1' '${1}0' 'Wrong mouse draw'
Test-SeatRejection one '(cards-tarot stage=retry r=1 .*?until=)\S+' '${1}0.000001' 'Wrong mouse draw'
Test-SeatRejection two '(cards-tarot stage=retry r=2 .*?food=)\d+' '${1}4999999' 'Wrong tarot item'
Test-SeatRejection $pilot '(cards-tarot stage=draw r=1 .*?wait=)\S+' '${1}0.000' 'Wrong tarot cooldown'
Test-SeatRejection $pilot '(cards-tarot stage=retry r=1 .*?taunts=)2' '${1}1' 'Wrong tarot cooldown'
Test-SeatRejection $pilot '(cards-tarot stage=expired r=1 .*?face=)0' '${1}1' 'Wrong tarot display'
Test-SeatRejection host '(cards-tarot stage=setup r=1 .*?owner=)\d+' '${1}0' 'Wrong tarot display'
Test-SeatRejection one 'OK tarot actual mouse card window draw' 'OK skipped' 'tarot actual mouse card window 1-draw'
Test-SeatRejection $pilot 'OK empty handed stationary runner' 'OK missing start' 'pace start 1'
Test-SeatRejection $pilot 'OK native pace measured' 'OK skipped input' 'pace input 1'
Test-SeatRejection $pilot '(pace r=1 actor=)\d+' '${1}4999999' 'pace sample 1'
Test-SeatRejection $pilot '(pace r=1 .*?mode=)walk' '$1sprint' 'pace sample 1'
Test-SeatRejection $pilot '(pace r=1 .*?start=)\d+' '${1}5870' 'Invalid walk measurement'
Test-SeatRejection $pilot '(pace r=1 .*?ms=)\d+' '${1}600' 'Invalid walk measurement'
Test-SeatRejection $pilot '(pace r=1 .*?steps=)\d+' '${1}0' 'Invalid walk measurement'
Test-SeatRejection $pilot '(pace r=1 .*?travel=)\d+' '${1}0' 'Invalid walk measurement'
Test-SeatRejection $pilot '(pace r=1 .*?finish=)\d+' '${1}9000' 'Invalid walk measurement'
if ($synthetic) {
    Test-SeatRejection host '(pace r=2 .*?finish=6000 .*?escaped=)False' '$1True' 'Invalid sprint measurement'
}
Test-SeatRejection host '(tubeProof r=1 .*?raw=)False' '$1True' 'native tube proof'
Test-SeatRejection one '(tubeProof r=1 .*?raw=)True' '$1False' 'native tube proof'
Test-SeatRejection two '(tubeProof r=1 .*?visible=)True' '$1False' 'native tube proof'
Test-SeatRejection $roles '(tubeProof r=1 .*?runner=)\d+' '${1}4999999' 'native tube proof'
Test-SeatRejection one '(tubeProof r=1 id=)\d+' '${1}4999999' 'inconsistent tube'
Test-SeatRejection host '(tubeProof r=1 .*?active=)0' '${1}1' 'inconsistent tube'
Test-SeatRejection one '(tubeProof r=1 .*?active=)\d+' '${1}0' 'inconsistent tube'
Test-SeatRejection two '(tubeProof r=1 .*?total=)\d+' '${1}0' 'inconsistent tube'
Test-SeatRejection $roles '(tubeProof r=1 .*?distance=)\d+' '${1}101' 'inconsistent tube'
Test-SeatRejection host '(pool r=1 case=run initial=1 final=)0' '${1}1' 'candidate pool'
Test-SeatRejection host '(pool r=1 case=run .*?to=)\d+' '${1}5999' 'Wrong candidates'
Test-SeatRejection host '(pool r=1 case=run .*?chefMove=)\d+' '${1}0' 'Wrong candidates'
Test-SeatRejection host '(pool r=1 case=tube .*?tube=)True' '$1False' 'candidate pool'
Test-SeatRejection host '(pool r=2 case=cover .*?cover=)True' '$1False' 'candidate pool'
Test-SeatRejection host 'case=draw initial=2 final=2' 'case=draw initial=2 final=1' 'candidate pool'
Test-SeatRejection $roles '(ring r=1 case=run .*?until=)\S+' '${1}0' 'wrong warning time'
Test-SeatRejection host '(ring r=1 case=run .*?lit=)\S+' '${1}0' 'wrong warning time'
Test-SeatRejection $observer '(ring r=1 case=draw .*?off=)\S+' '${1}0' 'wrong warning time'
Test-SeatRejection $roles '(ring r=2 case=draw .*?end=)\S+' '${1}0' 'wrong warning time'
Test-SeatRejection one '(ring r=1 case=run .*?center=)\S+' '${1}91000,0,91000' 'Different warning center'
Test-SeatRejection $roles '(ring r=1 case=run .*?drift=)\d+' '${1}90' 'wrong warning motion'
Test-SeatRejection two '(ring r=1 case=run .*?samples=)\d+' '${1}1' 'wrong warning motion'
Test-SeatRejection $mouse '(ring r=1 case=tube .*?wire=)2' '${1}1' 'warning ring'
Test-SeatRejection host '(ring r=1 case=draw .*?alert=)False' '${1}True' 'warning ring'
Test-SeatRejection one '(ring r=2 case=run .*?tones=)0' '${1}1' 'warning ring'
Test-SeatRejection $pilot '(ring r=1 case=run .*?faded=)True' '${1}False' 'warning ring'
Test-SeatRejection $pilot '(ring r=1 case=run .*?alert=)True' '${1}False' 'warning ring'
Test-SeatRejection $observer '(ring r=1 case=draw .*?tones=)1' '${1}0' 'warning ring'
Test-SeatRejection $mouse '(ring r=1 case=draw .*?tones=)1' '${1}2' 'warning ring'
Test-SeatRejection $roles '(ring r=1 case=tube .*?alert=)False' '${1}True' 'warning ring'
Test-SeatRejection $roles '(ring r=2 case=cover .*?tones=)0' '${1}1' 'warning ring'
Test-SeatRejection host '(ring r=1 case=run .*?firstWait=)5000' '${1}0' 'warning ring'
Test-SeatRejection host '(ring r=1 case=tube .*?firstWait=)5000' '${1}2000' 'warning ring'
Test-SeatRejection one '(ring r=2 case=cover .*?firstWait=)5000' '${1}30000' 'warning ring'
Test-SeatRejection one '(ring r=2 case=cover .*?wait=)\d+' '${1}0' 'wrong warning motion'
Test-SeatRejection host '(ring r=1 case=tube .*?wait=)\d+' '${1}5001' 'wrong warning motion'
Test-SeatRejection one '(ring r=2 case=draw .*?firstWait=)30000' '${1}5000' 'warning ring'
Test-SeatRejection host '(ring r=1 case=draw .*?wait=)\d+' '${1}0' 'wrong warning motion'
Test-SeatRejection $roles '(ring r=1 case=run .*?target=)0' '${1}4999999' 'Unexpected empty ring'
Test-SeatRejection $roles '(ring r=2 case=cover .*?smoke=)0' '${1}1' 'warning ring'
Test-SeatRejection $observer '(ring r=1 case=draw .*?point=)\S+' '${1}91000,0,91000' 'Different warning point'
Test-SeatRejection $roles '(ring r=1 case=draw .*?point=)\S+' '${1}91000,0,91000' 'Invalid ring selection'
Test-SeatRejection $roles '(ring r=1 case=draw .*?target=)\d+' '${1}4999999' 'Invalid ring selection'
Test-SeatRejection $observer 'OK gamble ring rendered once' 'OK skipped ring' 'fixed ring'
Test-SeatRejection host 'OK only the final in-range' 'OK skipped candidate draw' 'final draw'
# Selecting the other legitimate mouse must still agree with the original food drop.
$witness = Select-String -LiteralPath "$dir/$Token-$observer.log" -Pattern 'bowls r=1 stage=blind side=Observer actor=(\d+) '
Test-SeatRejection $roles '(ring r=1 case=draw .*?target=)\d+' ('${1}' + $witness.Matches[0].Groups[1].Value) 'Wrong target'
Test-SeatRejection host 'bowls r=1 stage=ready first=\d+ second=\d+' 'bowls r=1 stage=ready first=5 second=5' 'Wrong bowl items'
Test-SeatRejection one '(bowls r=1 stage=blind .*?target=)\d+' '${1}4999999' 'Wrong target'
Test-SeatRejection two '(bowls r=1 stage=blind .*?dropped=)\d+' '${1}4999999' 'Wrong dropped or retained item'
Test-SeatRejection host '(bowls r=1 stage=blind .*?bowl=)0' '${1}1' 'bad private bowl state'
Test-SeatRejection $mouse '(bowls r=1 stage=blind .*?secret=)True' '$1False' 'bad private bowl state'
Test-SeatRejection $observer '(bowls r=1 stage=blind .*?wire=)0' '${1}1' 'bad private bowl state'
Test-SeatRejection $observer '(bowls r=1 stage=blind .*?ready=)0' '${1}1' 'bad private bowl state'
Test-SeatRejection $observer '(bowls r=1 stage=blind .*?ids=)-' '${1}0/1/2' 'bad private bowl state'
Test-SeatRejection $observer '(bowls r=1 stage=blind .*?notices=)0' '${1}2' 'bad private bowl state'
Test-SeatRejection $observer '(bowls r=1 stage=result .*?bowl=)0' '${1}1' 'bowl result'
Test-SeatRejection $observer '(bowls r=1 stage=result .*?notices=)0' '${1}4' 'bowl result'
Test-SeatRejection $mouse '(bowls r=1 stage=blind .*?ready=)1' '${1}2' 'bad private bowl state'
Test-SeatRejection host '(bowls r=1 stage=blind .*?ready=)1' '${1}0' 'bad private bowl state'
Test-SeatRejection host '(bowls r=1 stage=blind .*?notices=)2' '${1}1' 'bad private bowl state'
Test-SeatRejection $mouse '(bowls r=1 stage=blind .*?wire=)2' '${1}1' 'bad private bowl state'
Test-SeatRejection $mouse '(bowls r=1 stage=blind .*?until=)\S+' '${1}0.000001' 'Different decision deadlines'
Test-SeatRejection $mouse '(bowls r=1 stage=result .*?until=)\S+' '${1}0.000001' 'Different result deadlines'
Test-SeatRejection host '(bowls r=1 stage=blind .*?ids=)\S+' '${1}1/2/1' 'Invalid native bowl IDs'
Test-SeatRejection host '(bowls r=1 stage=blind .*?actor=(\d+) .*?ids=)\d+/' '${1}${2}/' 'Invalid native bowl IDs'
Test-SeatRejection host '(bowls r=1 stage=blind .*?ids=)\d+(/\d+/\d+ dropped=(\d+))' '${1}${3}${2}' 'Invalid native bowl IDs'
Test-SeatRejection $mouse '(bowls r=1 stage=blind .*?ids=)(\d+)/(\d+)/' '${1}${3}/${2}/' 'Different native bowl IDs'
# Wire observations are independent of the cached HUD. Only the target's preparation notice carries the answer.
foreach ($seat in 'host','one') {
    $r = if ($seat -eq 'host') { 1 } else { 2 }
    Test-SeatRejection $seat '(kitchenNotice phase=Preparing side=Chef .*?bowl=)0' '${1}2' "private notice $r-Preparing"
    Test-SeatRejection $seat '(kitchenNotice phase=Lifting side=Chef .*?bowl=)0' '${1}3' "private notice $r-Lifting"
}
Test-SeatRejection $mouse '(kitchenNotice phase=Preparing .*?bowl=)[1-3]' '${1}0' 'private notice 1-Preparing'
Test-SeatRejection $mouse '(kitchenNotice phase=Pending .*?bowl=)0' '${1}1' 'private notice 1-Pending'
Test-SeatRejection $mouse '(kitchenNotice phase=Pending .*?wire=)2' '${1}1' 'private notice 1-Pending'
Test-SeatRejection host '(kitchenNotice phase=Pending .*?wire=)0' '${1}1' 'private notice 1-Pending'
Test-SeatRejection host '(kitchenReady .*?direct=)True' '${1}False' 'seat acknowledgement 1'
Test-SeatRejection $mouse '(kitchenReady actor=)\d+' '${1}4999999' 'seat acknowledgement 1'
Test-SeatRejection $mouse '(kitchenReady .*?turn=)1' '${1}2' 'seat acknowledgement 1'
Test-SeatRejection $mouse '(kitchenReady .*?valid=)True' '${1}False' 'seat acknowledgement 1'
Test-SeatRejection $mouse '(kitchenReady .*?valid=True)' ('${1}' + [Environment]::NewLine + "[Trio17] $mouse t=9.000 " + '${1}') 'private notice 1-Pending'
Test-SeatRejection $observer '(bowls r=1 stage=ready .*?held=2)' ('${1}' + [Environment]::NewLine +
    "[Trio17] $observer t=9.000 kitchenNotice phase=Preparing side=Rat actor=5 bowl=2 wire=1 left=4.950 valid=True") 'private boundary 1-blind'
Test-SeatRejection $mouse '(kitchenNotice phase=Lifting .*?left=)\S+' '${1}-1.001' 'Wrong notice window 1-Lifting'
Test-SeatRejection host '(kitchenNotice phase=Miss .*?valid=)True' '${1}False' 'private notice 1-Miss'
Test-SeatRejection one 'kitchenNotice phase=Chasing side=Chef' 'kitchenNotice phase=Hit side=Chef' 'private notice 2-Chasing'
Test-SeatRejection one '(kitchenNotice phase=Chasing side=Chef .*?left=)\S+' '${1}5.000' 'Wrong notice window 2-Chasing'
Test-SeatRejection one '(kitchenNotice phase=Hit .*?bowl=)0' '${1}1' 'private notice 2-Hit'
Test-SeatRejection one '(kitchenNotice phase=Hit .*?actor=)\d+' '${1}4999999' 'private notice 2-Hit'
Test-SeatRejection one '(kitchenNotice phase=Hit .*?wire=)5' '${1}4' 'private notice 2-Hit'
Test-SeatRejection host 'OK only occupied seats report ready once' 'OK skipped' 'table ready 1'
Test-SeatRejection host 'OK only the drawn rat sees the secret before the guess' 'OK skipped' 'blind panel 1'
Test-SeatRejection one "OK blind chef uses only the selected rat's observed hand" 'OK skipped' 'choice source 2'
Test-SeatRejection two "OK original body back under its owner's control" 'OK skipped' 'body ownership 1'
Test-SeatRejection $observer 'OK same three original network bowls and no observer answer' 'OK skipped' 'shared table 1'
Test-SeatRejection $observer 'OK native rat movement takes only its occupied bowl' 'table r=1 stage=push' 'witness movement 1'
Test-SeatRejection $observer 'OK chef owns the lifted bowl without a catch' 'OK skipped' 'witness ownership 1'
Test-SeatRejection host 'OK three native bowls share one level table without a marked answer' 'OK skipped' 'level table 1'
Test-SeatRejection $mouse '(table r=1 stage=seats .*?ids=)(\d+)/(\d+)/' '${1}${3}/${2}/' 'native bowls 1'
Test-SeatRejection host '(table r=1 stage=seats .*?owner=)\d+' '${1}0' 'native bowls 1'
Test-SeatRejection one '(table r=2 stage=seats .*?ghosts=)0' '${1}1' 'native bowls 2'
Test-SeatRejection $mouse 'stage=release target=' 'stage=skipped target=' 'entry direction released'
Test-SeatRejection $mouse 'neutral=True' 'neutral=False' 'entry direction released'
Test-SeatRejection $mouse 'stillMs=\d+' 'stillMs=99' 'Motion during held entry direction'
Test-SeatRejection $mouse '(stage=release .*?ratMm=)\d+' '${1}11' 'Motion during held entry direction'
Test-SeatRejection $mouse '(stage=release .*?bowlMm=)\d+' '${1}11' 'Motion during held entry direction'
Test-SeatRejection $mouse 'OK real D moves the same hidden mouse' 'OK skipped' 'rat input 1'
Test-SeatRejection $mouse '(table r=1 stage=push .*?key=)D' '${1}-' 'moving bowl 1'
Test-SeatRejection host '(table r=1 stage=push .*?key=)-' '${1}D' 'moving bowl 1'
foreach ($fault in 'ratMm=120','bowlMm=120','errorMm=41','emptyMm=11','bowlMm=1000000') {
    $field = $fault.Split('=')[0]
    Test-SeatRejection $mouse "(table r=1 stage=push .*?)$field=\d+" ('${1}' + $fault) 'wrong occupied or empty bowl movement'
}
Test-SeatRejection host '(table r=1 stage=walk .*?choice=)\d' '${1}0' 'chef approach 1'
foreach ($fault in 'steps=0','steps=121','travelMm=1000','errorMm=151','peakMm=171') {
    $field = $fault.Split('=')[0]
    Test-SeatRejection host "(table r=1 stage=walk .*?)$field=\d+" ('${1}' + $fault) 'Wrong chef approach 1'
}
Test-SeatRejection host 'OK native E reaches the chosen bowl before timeout' 'bowls r=1 stage=pick key=Digit1' 'lift control 1'
Test-SeatRejection host '(table r=1 stage=lift .*?key=)E' '${1}Digit2' 'native lift 1'
Test-SeatRejection one '(table r=2 stage=lift .*?item=)\d+' '${1}4999999' 'native lift 2'
Test-SeatRejection host '(table r=1 stage=lift .*?choice=)\d' '${1}0' 'native lift 1'
Test-SeatRejection host '(table r=1 stage=lift .*?contactMm=)\d+' '${1}2251' 'Invalid lift reach or time 1'
Test-SeatRejection host '(table r=1 stage=lift .*?leftMs=)\d+' '${1}0' 'Invalid lift reach or time 1'
Test-SeatRejection one '(table r=2 stage=lift .*?leftMs=)\d+' '${1}6001' 'Invalid lift reach or time 2'
Test-SeatRejection $mouse '(table r=1 stage=held .*?by=)\d+' '${1}4999999' 'lifted bowl 1'
Test-SeatRejection $mouse '(table r=1 stage=held .*?item=)\d+' '${1}4999999' 'lifted bowl 1'
Test-SeatRejection one '(table r=2 stage=held .*?owner=)\d+' '${1}0' 'lifted bowl 2'
Test-SeatRejection host '(table r=1 stage=held .*?covered=)True' '${1}False' 'lifted bowl 1'
Test-SeatRejection one '(table r=2 stage=held .*?covered=)False' '${1}True' 'lifted bowl 2'
Test-SeatRejection host 'OK physical choice resolved once and original bodies returned' 'table r=1 stage=grab' 'single resolution 1'
Test-SeatRejection one 'OK separate E reaches the exposed rat before timeout' 'OK skipped' 'grab control'
Test-SeatRejection one '(table r=2 stage=grab .*?target=)\d+' '${1}4999999' 'native grab'
Test-SeatRejection one '(table r=2 stage=grab .*?item=)\d+' '${1}4999999' 'native grab'
Test-SeatRejection one '(table r=2 stage=grab .*?key=)E' '${1}A' 'native grab'
Test-SeatRejection one '(table r=2 stage=grab .*?contactMm=)\d+' '${1}0' 'Invalid grab reach or time'
Test-SeatRejection one '(table r=2 stage=grab .*?leftMs=)\d+' '${1}2001' 'Invalid grab reach or time'
Test-SeatRejection one '(table r=2 stage=grab .*?leftMs=)\d+' '${1}0' 'Invalid grab reach or time'
Test-SeatRejection host 'result=Miss notices=4' 'result=Hit notices=4' 'bowl result 1'
Test-SeatRejection $mouse 'result=Miss notices=4' 'result=Miss notices=3' 'bowl result 1'
Test-SeatRejection $mouse '(bowls r=1 stage=result .+?bowl=)0' '${1}1' 'bowl result 1'
Test-SeatRejection one 'result=Hit notices=5 wire=5' 'result=Hit notices=5 wire=4' 'bowl result 2'
Test-SeatRejection one '(bowls r=2 stage=result .+?held=)\d+' '$1-' 'bowl result 2'
Test-SeatRejection two 'stage=return target=\d+ moved=True' 'stage=return target=0 moved=False' 'return to play'
Test-SeatRejection host '(cardsEnd r=2 .*?readyIn=)[12]' '${1}0' 'round 2 counters'
Test-SeatRejection host '(cardsEnd r=1 .*?readyIn=)1' '${1}2' 'round 1 counters'
Test-SeatRejection one '(cardsEnd r=2 .*?readyIn=)0' '${1}1' 'round 2 counters'
Test-SeatRejection one '(cardsEnd r=2 .*?shifts=)3' '${1}1' 'round 2 counters'
Test-SeatRejection host '(cardsEnd r=2 .*?requests=)3' '${1}1' 'round 2 counters'
Test-SeatRejection host '(cardsEnd r=1 .*?tarotIn=)1' '${1}0' 'round 1 counters'
Test-SeatRejection two '(cardsEnd r=2 .*?tarotOut=)1' '${1}0' 'round 2 counters'
Test-SeatRejection two '(cardsEnd r=1 .*?frames=)\d+' '${1}0' 'round 1 counters'
Test-SeatRejection host 'OK trailing packets match retired round' 'OK missing' 'retired packets'
Test-SeatRejection two 'cardsLobby r=2 epoch=0' 'cardsLobby r=2 epoch=2' 'round 2 lobby cleanup'
Test-SeatRejection one 'OK cards messages and private renderers complete' 'OK skipped' 'private renderers 1'
Test-SeatRejection two 'OK private card views retired in lobby' 'OK skipped' 'round 1 view cleanup'
Invoke-SeatCheck
Write-Output "Cards evidence regression passed. Rejected $count altered samples. Evidence in $dir"
