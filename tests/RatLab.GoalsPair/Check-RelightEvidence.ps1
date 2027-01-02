# Loaded by Check-PairEvidence after the shared package, peer and channel checks.
function Test-RelightRecords {
    $previous = 0
    foreach ($round in 1,2) {
        $rows = @($events -cmatch "^$role r=$round " -creplace "^$role r=$round ",'')
        $rat = if ($round -eq 1) { 'one' } else { 'host' }
        $chef = $role -cne $rat
        $identity = Get-ExpandedRecord '^identity='
        if ($identity -cnotmatch "^identity=(?<body>(?<epoch>[1-9]\d*)\|(?<chefId>\d+)\|(?<ratId>\d+)\|(?<cook>\d+)\|(?<owner>\d+)\|7,12,1008,3\|(?<devices>\d+(?:,\d+){6})) chefHere=$chef$") {
            throw 'Invalid relight deck or identity.'
        }
        $epoch = $Matches.epoch
        $owner = $Matches.owner
        $ratId = $Matches.ratId
        $devices = $Matches.devices.Split(',')
        $all = @($Matches.chefId, $ratId) + $devices
        if ($epoch -eq $previous -or ($owner -eq '0') -ne ($round -eq 2) -or
            ($Matches.cook -eq '0') -ne ($round -eq 1) -or @($all | Select-Object -Unique).Count -ne 9) {
            throw 'Reused relight epoch, seat or network object.'
        }
        Compare-ExpandedRecord identity $Matches.body
        $previous = $epoch
        $a = $devices[2 + $round]
        $b = $devices[5 - $round]
        $c = $devices[5]
        $lighter = $devices[6]
        if (@($rows -cmatch '^POOL ').Count -ne 1) { throw 'Unexpected relight selection.' }
        $null = Get-ExpandedRecord '^POOL step=1 enabled=128 lock=30 retired=0$'
        if ($role -eq 'host') {
            $null = Get-ExpandedRecord '^RELIGHT-DRAW stock=7,12,5,3 count=[1-9]\d* seed=[1-9]\d* pool=128$'
            $null = Get-ExpandedRecord '^OK relight replaces the third stock goal only$'
        } elseif (@($rows -cmatch '^RELIGHT-DRAW ').Count) { throw 'Unexpected guest relight draw.' }
        foreach ($label in 'same lobby task options options-0','clean lobby and both Advanced reports',
            'real actors and native restaurant','two long-table flames, a third table candle and a real free lighter',
            'production relight draw and stock fallback','same world and chosen goals','hidden long table is not usable',
            'empty hands cannot relight','same lighter and owner','last light belongs to the lighter holder',
            'no extra credit or ritual changes','one relight award on the native scoreboard',
            'ordered relight progress in task frames','cleared tasks and local session','released relight targets and actor') {
            $null = Get-ExpandedRecord "^OK $([regex]::Escape($label))$"
        }

        $names = 'hidden','locked','out1','repeatOut','out2','out3','empty','on1','repeatOn','on2','on3'
        $ids = $a,$a,$a,$a,$b,$c,$c,$c,$c,$b,$a
        $lit = 1,1,0,0,0,0,0,1,1,1,1
        $packed = 0,0,16,16,32,48,48,64,64,80,96
        $rx = @($rows -cmatch '^RELIGHT-RX ')
        if ($rx.Count -ne 11) { throw 'Wrong number of relight requests.' }
        for ($i = 0; $i -lt $names.Count; $i++) {
            $held = [int]($i -ge 7)
            $alerts = [int]($chef -and $i -ge 5)
            $expected = "RELIGHT-RX n=$($i+1) kind=$($names[$i]) id=$($ids[$i]) owner=$owner lit=$($lit[$i]) packed=$($packed[$i]) held=$held original=0 altar=5 alerts=$alerts"
            if ($rx[$i] -cne $expected) { throw "Invalid relight receipt $($i+1)." }
            if ($role -eq 'host') { $null = Get-ExpandedRecord "^OK relight receiver $($names[$i])$" }
            if ($alerts) { $null = Get-ExpandedRecord "^OK third candle alert $($names[$i])$" }
        }
        $null = Get-ExpandedRecord "^LIGHTER id=$lighter rat=$ratId owner=$owner packed=48$"
        $steps = 'hidden','open','oneOut','twoOut','allOut','oneLit','twoLit'
        $pages = @($rows -cmatch '^RELIGHT-PAGE ')
        if ($pages.Count -ne 7) { throw 'Missing relight page.' }
        for ($i = 0; $i -lt $pages.Count; $i++) {
            $step = $steps[$i]
            $points = [int]($i -gt 0)
            $code = 16 * [Math]::Max(0, $i - 1)
            if ($pages[$i] -cnotmatch "^RELIGHT-PAGE step=$step packed=$code points=$points stars=$(3-$points) card=(?<card>.+) short=(?<todo>.+)$") {
                throw "Invalid relight page $step."
            }
            $card = $Matches.card
            $todo = $Matches.todo
            $n = ($i - 1) % 3
            $caption = if ($i -lt 4) { "熄灭餐桌上的蜡烛 $n/3" } else { "重新点燃蜡烛 $n/3" }
            $clue = if ($i -ge 4) { '~<i>打火机位置：厨房</i>' } else { '' }
            if ($pages[$i].Contains('---MISSING---') -or $todo.Contains('???') -or $todo.Contains('打火机') -or
                ($i -eq 0 -and ($card -cne '•  ???' -or $todo.Contains('蜡烛'))) -or
                ($i -gt 0 -and ($card -cne "• $caption$clue~<i>位置：餐厅" -or
                    !$todo.Contains("~• $caption <size=70%>(餐厅)</size>~")))) { throw "Wrong relight text $step." }
            Compare-ExpandedRecord "relight-page-$step" $pages[$i]
        }
        $deadline = 0
        foreach ($n in 1,2) {
            $code = if ($n -eq 1) { 0 } else { 96 }
            $row = Get-ExpandedRecord "^RELIGHT-LOCK n=$n "
            if ($row -cnotmatch "^RELIGHT-LOCK n=$n until=(?<stamp>[1-9]\d*) packed=$code points=$n stars=$(3-$n)$") {
                throw "Invalid relight lock $n."
            }
            $deadline = Get-GoalDeadline $Matches.stamp $deadline
            Compare-ExpandedRecord "relight-lock-$n" $row
            $null = Get-ExpandedRecord "^OK relight lock follows native credit $n$"
            $null = Get-ExpandedRecord "^OK locked relight and score unchanged $n$"
        }
        $awards = @($rows -cmatch '^AWARD ')
        if ($awards.Count -ne 3) { throw 'Wrong relight award count.' }
        $goals = 7,1008,12
        for ($i=0; $i -lt 3; $i++) {
            if ($awards[$i] -cne "AWARD id=$($goals[$i]) left=$(2-$i) actor=$rat titleAndCredit=True") {
                throw "Wrong relight award $i."
            }
        }
        $bell = Get-ExpandedRecord '^BELL rings=[1-9]\d* points=3 stars=0$'
        Compare-ExpandedRecord bell $bell
        $rings = [int]($bell.Split(' ')[1].Split('=')[1])
        if ($rings -lt 2 -or $rings -gt 100) { throw 'Invalid relight bell count.' }
        $inputs = if ($chef) { 0 } else { 10 + $rings }
        if (@($rows -cmatch '^INPUT ').Count -ne $inputs) { throw 'Unexpected relight input count.' }
        if ($chef) {
            if (@($rows -cmatch '^(RELIGHT-HINT |AIM station=)').Count) { throw 'Rat-only relight prompt on chef.' }
        } else {
            # The first hint follows lock receipt, positioning and the wait for the interaction row.
            if ((Get-ExpandedRecord '^RELIGHT-HINT ') -cnotmatch "^RELIGHT-HINT id=$a text=任务暂停 2[4-7] 秒$") {
                throw 'Wrong relight lock hint.'
            }
            $null = Get-ExpandedRecord '^OK physical lighter selection$'
            $null = Get-ExpandedRecord '^AIM station=PickUpInteractable eye=.+ key=.+ label=.+$'
            $null = Get-ExpandedRecord '^AIM station=PushableBottle eye=.+ key=Hold .+ label=.+$'
            if (@($rows -cmatch '^AIM station=CandleInteractable eye=.+ key=.+ label=.+$').Count -ne 6) {
                throw 'Missing real relight aim.'
            }
            foreach ($action in 'out1','out2','out3','on1','on2','on3') {
                $null = Get-ExpandedRecord "^OK real candle prompt and held item $action$"
            }
            Test-GoalInput PushableBottle @($devices[0])
            Test-GoalInput CandleInteractable @($a,$a,$b,$c,$c,$b,$a)
            Test-GoalInput PickUpInteractable @($lighter)
            Test-GoalInput BellInteractable (@($devices[1]) * ($rings + 1))
        }
        $order = @($rows -cmatch '^(RELIGHT-RX |LIGHTER |RELIGHT-LOCK |AWARD |RELIGHT-END |BELL |END |RETURN )' |
            ForEach-Object { $_.Split(' ')[0] })
        # The score notification and the last progress snapshot can arrive in either order.
        if (($order -join ',') -cnotmatch ('^RELIGHT-RX,AWARD,RELIGHT-RX,RELIGHT-LOCK,RELIGHT-RX,RELIGHT-RX,' +
            'RELIGHT-RX,RELIGHT-RX,RELIGHT-RX,LIGHTER,RELIGHT-RX,RELIGHT-RX,RELIGHT-RX,(AWARD,RELIGHT-RX|RELIGHT-RX,AWARD),' +
            'RELIGHT-LOCK,RELIGHT-END,AWARD,BELL,END,RETURN$')) { throw 'Invalid relight action order.' }
        $received = if ($role -eq 'host') { 11 } else { 0 }
        $end = Get-ExpandedRecord "^RELIGHT-END card=<s>• 重新点燃蜡烛 3/3</s> received=$received alerts=$([int]$chef) short=.+$"
        if ($end -cmatch ' short=.*(蜡烛|打火机|---MISSING---)') { throw 'Completed relight still on short list.' }
        $null = Get-ExpandedRecord "^END result=RatsCompletedGoals rat=$rat goals=3 stars=0 awards=3 inputs=$inputs$"
        $wire = Get-ExpandedRecord '^RELIGHT-WIRE '
        if (($role -eq 'host' -and $wire -cne 'RELIGHT-WIRE frames=0 locks=0 codes= packed=0 invalid=0') -or
            ($role -eq 'one' -and ($wire -cnotmatch '^RELIGHT-WIRE frames=(?<count>\d+) locks=2 codes=0,1,2,3,4,5,6 packed=96 invalid=0$' -or
                [int]$Matches.count -le 8))) { throw 'Invalid relight task frames.' }
        $null = Get-ExpandedRecord "^RETURN epoch=$epoch progress=0$"
    }
    $round = 3
    $rows = @($events -cmatch "^$role r=3 " -creplace "^$role r=3 ",'')
    $null = Get-ExpandedRecord '^OK clean exit$'
    $null = Get-ExpandedRecord "^PASS checks=[1-9]\d* token=$Token$"
}
