#Requires -Version 7.0
# The shared validator checks the fixture, module IDs, plugin version and both local profiles first.
function Test-CandleRecords {
    $previous = '0'
    foreach ($round in 1,2) {
        $rows = @($events -cmatch "^$role r=$round " -creplace "^$role r=$round ",'')
        $rat = if ($round -eq 1) { 'one' } else { 'host' }
        $chef = $role -ne $rat
        $identity = Get-ExpandedRecord '^identity='
        if ($identity -cnotmatch "^identity=(?<body>(?<epoch>[1-9]\d*)\|(?<chefId>\d+)\|(?<ratId>\d+)\|(?<chefOwner>\d+)\|(?<ratOwner>\d+)\|7,12,1004,3\|(?<devices>\d+,\d+,\d+)\|(?<small>\d+(?:,\d+)+)\|(?<long>\d+(?:,\d+)+)) chefHere=$chef$") {
            throw "Invalid candle identity $identity"
        }
        $epoch = $Matches.epoch
        $owner = $Matches.ratOwner
        $devices = $Matches.devices.Split(',')
        $small = $Matches.small.Split(',')
        $long = $Matches.long.Split(',')
        $all = @($devices) + @($small) + @($long)
        if ($epoch -eq $previous -or $Matches.chefId -eq $Matches.ratId -or
            ($owner -eq '0') -ne ($round -eq 2) -or ($Matches.chefOwner -eq '0') -ne ($round -eq 1) -or
            @($all | Select-Object -Unique).Count -ne $all.Count) { throw 'Reused candle actor, round or station.' }
        Compare-ExpandedRecord identity $Matches.body
        $previous = $epoch
        $null = Get-ExpandedRecord '^POOL step=1 enabled=8 lock=3$'
        if (@($rows -cmatch '^POOL ').Count -ne 1) { throw 'Unexpected candle options.' }
        if ($role -eq 'host') {
            $null = Get-ExpandedRecord '^CANDLE-DRAW stock=7,12,5,3 count=[1-9]\d* seed=[1-9]\d* pool=8$'
            $null = Get-ExpandedRecord '^OK candle replaces the third stock goal only$'
        } elseif (@($rows -cmatch '^CANDLE-DRAW ').Count) { throw 'Candle draw on guest.' }
        foreach ($item in 'clean lobby and both Advanced reports','real actors and native restaurant',
            'real lit table stock, ordinary counter and five separate ritual lights',
            'one actual candle main card, three stars and original fallback','same world and chosen goals',
            'unrevealed candle has no usable prompt','only the opposite table is selectable',
            'ordinary counter and ritual unchanged, no reserve use or final lock',
            'one candle credit on the native scoreboard and exact input count',
            'cleared tasks and local session','host and guest release candle targets and actor') {
            $null = Get-ExpandedRecord "^OK $([regex]::Escape($item))$"
        }
        $order = if ($round -eq 1) { 'small,long' } else { 'long,small' }
        $seats = Get-ExpandedRecord '^CANDLE-SEATS '
        if ($seats -cnotmatch "^CANDLE-SEATS order=$order ids=(?<a>\d+),(?<again>\d+),(?<b>\d+)$") { throw 'Wrong candle order.' }
        $a = $Matches.a
        $again = $Matches.again
        $b = $Matches.b
        if ($a -eq $again -or ($round -eq 1 -and ($a -notin $small -or $again -notin $small -or $b -notin $long)) -or
            ($round -eq 2 -and ($a -notin $long -or $again -notin $long -or $b -notin $small))) { throw 'Wrong candle group or duplicate ID.' }
        Compare-ExpandedRecord seats $seats
        $steps = 'hidden','locked1','first','same','group','locked2','finish'
        $ids = $a,$a,$a,$a,$again,$b,$b
        $lit = 1,1,0,0,1,1,0
        $outs = 0,0,1,1,1,1,2
        $rx = @($rows -cmatch '^CANDLE-RX ')
        if ($rx.Count -ne 7) { throw 'Expected seven candle deliveries.' }
        for ($i = 0; $i -lt $rx.Count; $i++) {
            $expected = "CANDLE-RX n=$($i+1) kind=$($steps[$i]) id=$($ids[$i]) owner=$owner lit=$($lit[$i]) out=$($outs[$i]) original=0 altar=5"
            if ($rx[$i] -cne $expected) { throw "Invalid candle delivery $($i+1)." }
            if ($role -eq 'host') { $null = Get-ExpandedRecord "^OK receiver and result $($steps[$i])$" }
        }
        $hint = if ($round -eq 1) { '去长桌吹灭一支蜡烛 1/2' } else { '去双人桌吹灭一支蜡烛 1/2' }
        $pages = @($rows -cmatch '^CANDLE-PAGE ')
        if ($pages.Count -ne 4) { throw 'Missing candle task page.' }
        $step = 'hidden','open','half','resumed'
        $points = 0,1,1,2
        $mask = 0,0,$round,$round
        for ($i = 0; $i -lt 4; $i++) {
            $name = $step[$i]
            if ($pages[$i] -cnotmatch "^CANDLE-PAGE step=$name mask=$($mask[$i]) points=$($points[$i]) stars=$(3-$points[$i]) card=(?<card>.+) short=(?<todo>.+)$") {
                throw "Wrong candle page $name."
            }
            $card = $Matches.card
            $todo = $Matches.todo
            if ($todo.Contains('???') -or $pages[$i].Contains('---MISSING---') -or
                ($i -eq 0 -and (!$card.Contains('???') -or $card.Contains('蜡烛') -or $todo.Contains('蜡烛'))) -or
                ($i -gt 0 -and (!$card.Contains('~<i>') -or !$todo.Contains('<size=70%>'))) -or
                ($i -eq 1 -and (!$card.Contains('双人桌和长桌各吹灭一支蜡烛，顺序不限 0/2') -or !$todo.Contains('双人桌和长桌各吹一支 0/2'))) -or
                ($i -ge 2 -and (!$card.Contains($hint) -or !$todo.Contains($hint)))) { throw "Wrong candle text $name." }
            Compare-ExpandedRecord "candle-page-$name" $pages[$i]
        }
        $locks = @($rows -cmatch '^CANDLE-LOCK ')
        $deadline = 0
        if ($locks.Count -ne 2 -or @($rows -ceq 'OK start and late request preserve both fire and credit').Count -ne 2 -or
            @($rows -ceq 'OK candle lock did not expire early').Count -ne 2) { throw 'Missing candle lock.' }
        foreach ($n in 1,2) {
            $state = if ($n -eq 1) { 0 } else { $round }
            if ($locks[$n-1] -cnotmatch "^CANDLE-LOCK n=$n until=(?<until>[1-9]\d*) mask=$state points=$n stars=$(3-$n)$") {
                throw "Invalid candle lock $n."
            }
            $next = [BitConverter]::Int64BitsToDouble([long]$Matches.until)
            if (![double]::IsFinite($next) -or $next -le $deadline) { throw 'Stale candle lock.' }
            $deadline = $next
            Compare-ExpandedRecord "candle-lock-$n" $locks[$n-1]
        }
        $awards = @($rows -cmatch '^AWARD ')
        $goals = 7,12,1004
        if ($awards.Count -ne 3) { throw 'Wrong candle award count.' }
        for ($i = 0; $i -lt 3; $i++) {
            if ($awards[$i] -cne "AWARD id=$($goals[$i]) left=$(2-$i) actor=$rat titleAndCredit=True") {
                throw "Wrong candle award $i."
            }
        }
        $bell = Get-ExpandedRecord '^BELL rings=[1-9]\d* points=2 stars=1$'
        Compare-ExpandedRecord bell $bell
        $rings = [int]($bell.Split(' ')[1].Split('=')[1])
        if ($rings -lt 2 -or $rings -gt 100) { throw 'Invalid candle bell count.' }
        $inputs = if ($chef) { 0 } else { 5 + $rings }
        if (@($rows -cmatch '^INPUT ').Count -ne $inputs) { throw 'Unexpected candle input count.' }
        if ($chef) {
            if (@($rows -cmatch '^(CANDLE-HINT |AIM station=)').Count) { throw 'Chef has rat-only candle prompt.' }
            $null = Get-ExpandedRecord '^OK two chef alerts point to actual candles$'
        } else {
            $null = Get-ExpandedRecord "^CANDLE-HINT n=1 id=$a text=任务暂停 [123] 秒$"
            $null = Get-ExpandedRecord "^CANDLE-HINT n=2 id=$b text=任务暂停 [123] 秒$"
            if (@($rows -cmatch '^AIM station=CandleInteractable eye=.+ key=.+ label=.+$').Count -ne 2) { throw 'Missing live candle aim.' }
            Test-GoalInput PushableBottle @($devices[0])
            Test-GoalInput BellInteractable (@($devices[1]) * $rings)
            Test-GoalInput CandleInteractable @($a,$a,$b,$b)
        }
        $received = if ($role -eq 'host') { 7 } else { 0 }
        $alerts = if ($chef) { 2 } else { 0 }
        $null = Get-ExpandedRecord "^CANDLE-END card=<s>• 两桌各吹灭了一支蜡烛 2/2</s> alerts=$alerts received=$received remaining=0$"
        $null = Get-ExpandedRecord "^END result=RatsCompletedGoals rat=$rat goals=3 stars=0 awards=3 inputs=$inputs$"
        $wire = Get-ExpandedRecord '^CANDLE-WIRE '
        if ($wire -cnotmatch '^CANDLE-WIRE frames=(?<frames>\d+) locks=(?<locks>\d+) packed=0 invalid=0$' -or
            ($role -eq 'host' -and ($Matches.frames -ne '0' -or $Matches.locks -ne '0')) -or
            ($role -eq 'one' -and ([int]$Matches.frames -le 8 -or $Matches.locks -ne '2'))) { throw 'Invalid candle wire.' }
        $null = Get-ExpandedRecord "^RETURN epoch=$epoch progress=0$"
        $null = Get-ExpandedRecord '^CANDLE-RESET pair=0 actor=0 targets=0$'
    }
    $round = 3
    $rows = @($events -cmatch "^$role r=3 " -creplace "^$role r=3 ",'')
    $null = Get-ExpandedRecord '^OK clean exit$'
    $null = Get-ExpandedRecord "^PASS checks=[1-9]\d* token=$Token$"
}
