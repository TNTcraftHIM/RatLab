# Loaded after Check-PairEvidence has checked the shared manifest and the host/guest identities.
function Test-NativeRecords {
    $previous = 0
    foreach ($round in 1,2,3) {
        $rows = @($events -cmatch "^$role r=$round " -creplace "^$role r=$round ",'')
        $active = $round -lt 3
        $rat = if ($round -eq 2) { 'host' } else { 'one' }
        $chef = $role -cne $rat
        $null = Get-ExpandedRecord "^RULES roles=0 tasks=$([int]$active) puzzles=1 variants=7 shuffle=0 ritual=0 pool=7 lock=0$"
        foreach ($what in 'clean lobby and both Advanced reports','real actors and native restaurant',
            'original stock tasks and two networked papers','tasks never assign roles or chef styles',
            'original wiring site and complete pre-shuffle capture','native card, colors and physical wires',
            'same untouched computer question and wiring card',
            'task frame phase, actors and flags','original cable and note ownership released','cleared tasks and local session') {
            $null = Get-ExpandedRecord "^OK $what$"
        }
        $id = Get-ExpandedRecord "^identity=.+ chefHere=$chef$"
        if ($id -cnotmatch '^identity=(?<body>(?<epoch>\d+)\|(?<c>\d+)\|(?<r>\d+)\|(?<chef>\d+)\|(?<rat>\d+)\|7,1,2,3\|(?<devices>\d+(?:,\d+){4})) ') {
            throw 'Invalid original task deck or identities.'
        }
        $epoch = [long]$Matches.epoch
        $owner = $Matches.rat
        $devices = $Matches.devices.Split(',')
        if (($epoch -gt 0) -ne $active -or $epoch -eq $previous -or $Matches.c -eq $Matches.r -or
            ($Matches.chef -eq '0') -ne ($round -ne 2) -or ($owner -eq '0') -ne ($round -eq 2) -or
            @($devices | Select-Object -Unique).Count -ne 5) { throw 'Unexpected round owner or reused epoch.' }
        Compare-ExpandedRecord identity $Matches.body
        $previous = $epoch
        $phase = if ($active) { 2 } else { 0 }
        $flags = if ($active) { 7 } else { 0 }
        $wire = Get-ExpandedRecord '^TASKWIRE '
        if ($wire -cnotmatch "^TASKWIRE frames=(?<n>\d+) invalid=0 phase=$phase features=$flags epoch=(?<id>\d+)$" -or
            ($role -ceq 'one' -and $active -and ([long]$Matches.id -ne $epoch -or [int]$Matches.n -le 3)) -or
            (($role -ceq 'host' -or !$active) -and ($Matches.n -ne '0' -or $Matches.id -ne '0'))) { throw 'Invalid task frame.' }
        $null = Get-ExpandedRecord "^RETURN epoch=$epoch progress=0$"
        $null = Get-ExpandedRecord "^RESET wires=$(if ($active) { 16 } else { 0 }) order=0 safe=0 features=0$"
        $math = Get-ExpandedRecord '^NATIVE computer '
        Compare-ExpandedRecord computer $math
        if ($role -eq 'host') {
            $questions = ((Get-ExpandedRecord '^MATH questions=') -creplace '^MATH questions=','').Split('|')
            if ($questions.Count -ne @(3,4,3)[$round-1] -or "NATIVE computer $($questions[0])" -cne $math -or
                ($active -and (@($questions -cmatch 'x').Count -ne 1 -or @($questions -cmatch '/').Count -ne 1)) -or
                (!$active -and @($questions -cnotmatch '^\d+\+\d+ = \?$').Count)) { throw 'Wrong computer mode.' }
        }
        $order = if ($active) { 1 + $epoch % 23 } else { 0 }
        $grade = if ($active) { $epoch % 3 } else { -1 }
        if ($order -ne @(9,18,0)[$round-1] -or ($active -and $grade -ne $round)) { throw 'Wrong native test coverage.' }
        if ($role -ceq 'host' -and $active) {
            $null = Get-ExpandedRecord "^CHOICE epoch=$epoch grade=$grade order=$order$"
        } elseif ($rows -cmatch '^CHOICE ') { throw 'Unexpected local session choice.' }
        $paths = @('1230','3012','0123')[$round-1]
        $colors = @('3012','1230','0123')[$round-1]
        $cables = Get-ExpandedRecord '^NATIVE wires '
        if ($cables -cnotmatch "^NATIVE wires order=$order paths=$paths card=(?<i>[0-4]) sequence=(?<q>[0-3]{4}) parts=16 colors=$colors " -or
            $Matches.q -cne @('2103','2013','3201','0321','1032')[[int]$Matches.i]) { throw 'Wrong physical cable order or puzzle.' }
        $sequence = $Matches.q
        $null = Get-ExpandedRecord '^OK four cable colors, intact and broken materials, sixteen original meshes and colliders$'
        $paint = @('CableRed','CableBlue','CableGreen','CablePurple')
        $parts = ($cables -csplit ' geometry=')[-1].Split(';')
        if ($parts.Count -ne 16) { throw 'Missing cable geometry.' }
        for ($i=0;$i -lt 16;$i++) {
            $slot = $i -shr 2
            $expectedPaint = if ($i % 4 -lt 2) { $paint[[int]$colors.Substring($slot,1)] } else { 'copper' }
            if ($parts[$i] -cnotmatch "^[^/]+/$expectedPaint@\([^)]+\)$") { throw 'Incorrect intact, cut or copper material.' }
        }
        Compare-ExpandedRecord wires $cables
        $bottle = Get-ExpandedRecord '^NATIVE bottle '
        if ($bottle -cnotmatch "^NATIVE bottle grade=$grade stockMs=(?<base>\d+) durationMs=(?<ms>\d+) text=.+ bar=.+" -or
            [int]$Matches.base -ne @(10000,15000,10000)[$round-1] -or
            [Math]::Abs([int]$Matches.ms - [int]$Matches.base * (1 + .25 * [Math]::Max(0,[int]$grade))) -gt 1) {
            throw 'Incorrect bottle time or grade.'
        }
        $duration = [int]$Matches.ms
        Compare-ExpandedRecord bottle $bottle
        if ($active -and (!$bottle.Contains(@('常速','稍慢','很慢')[$grade]) -or !$bottle.Contains('松手可接力'))) {
            throw 'Incomplete bottle prompt.'
        }
        $slot = if ($active) { $epoch % 4 } else { -1 }
        $mask = if ($round -eq 2) { '3,12' } else { '15,15' }
        $stages = if ($active) { 'hidden','revealed','refill-0','refill-1','finished' } else { 'hidden' }
        $first = ''
        foreach ($name in $stages) {
            $shown = $name -notin 'hidden','finished'
            $paper = Get-ExpandedRecord "^NATIVE $name "
            if ($paper -cnotmatch "^NATIVE $name slot=$slot masks=$mask faces=(?<pair>[1-9?-]{4},[1-9?-]{4}) sum=(?<sum>\d+) card=(?<card>.+) compact=0 scout=0 chef=0 keys=(?<keys>[09])$") {
                throw 'Missing safe paper, incorrect slot or leaked clue.'
            }
            $pair = $Matches.pair
            $total = [int]$Matches.sum
            $card = $Matches.card
            if (($Matches.keys -eq '9') -ne $shown -or ($total -gt 0) -ne $shown -or
                $card.Contains('四个数相加得 ') -ne $shown -or ($shown -and !$card.Contains("四个数相加得 $total")) -or
                ($name -eq 'hidden' -and !$card.Contains('???')) -or ($name -eq 'finished' -and !$card.Contains('<s>'))) {
                throw 'Incorrect safe hint visibility.'
            }
            if (!$first) { $first = $pair }
            if ($pair -cne $first) { throw 'Paper changed after asynchronous refill.' }
            $faces = $pair.Split(',')
            $known = 0
            for ($i=0;$i -lt 4;$i++) {
                $digits = @($faces | ForEach-Object { $_[$i] } | Where-Object { $_ -ne '-' })
                if ($digits.Count -ne $(if ($round -eq 2) {1} else {2}) -or @($digits | Select-Object -Unique).Count -ne 1 -or
                    ($digits[0] -eq '?') -ne ($i -eq $slot)) { throw 'Inconsistent visible safe digits.' }
                if ($i -ne $slot) { $known += [int]::Parse($digits[0].ToString()) }
            }
            if ($shown -and ($total - $known) -notin 1..9) { throw 'Unsatisfiable safe sum.' }
            Compare-ExpandedRecord $name $paper
        }
        if (!$active) {
            $null = Get-ExpandedRecord '^OK vanilla round after two task rounds$'
            if ($rows -cmatch '^(AWARD|INPUT|PUSH|NATIVE-END) ') { throw 'Unexpected interaction in the stock control.' }
            continue
        }
        $push = Get-ExpandedRecord '^PUSH '
        if ($push -cnotmatch '^PUSH from=(?<start>\d+) partial=(?<kept>\d+) elapsedMs=(?<elapsed>\d+) scaledMs=(?<scale>\d+)$' -or
            [int]$Matches.start -ge [int]$Matches.kept -or [int]$Matches.kept -notin 300..900 -or
            [Math]::Abs([int]$Matches.scale - $duration * ([int]$Matches.kept - [int]$Matches.start) / 1000) -gt (2 + $duration / 1000) -or
            ($role -ceq 'host' -and [Math]::Abs([int]$Matches.elapsed - [int]$Matches.scale) -gt 221)) { throw 'Invalid bottle progress.' }
        $kept = [int]$Matches.kept
        Compare-ExpandedRecord held (Get-ExpandedRecord "^NATIVE held fill=$kept$")
        $finish = Get-ExpandedRecord '^PUSH-END '
        if ($finish -cnotmatch '^PUSH-END resumed=(?<resumed>\d+) stars=2 points=1$' -or [int]$Matches.resumed -lt $kept -or
            [int]$Matches.resumed -gt [Math]::Min(1000,$kept+350)) { throw 'B bottle resume incorrect.' }
        $resumed = [int]$Matches.resumed
        $tail = Get-ExpandedRecord '^PUSH-TIME '
        if ($tail -cnotmatch '^PUSH-TIME elapsedMs=(?<elapsed>\d+) remainingMs=(?<remaining>\d+)$' -or
            [Math]::Abs([int]$Matches.remaining - $duration * (1000 - $resumed) / 1000) -gt (2 + $duration / 1000) -or
            ($role -ceq 'host' -and [Math]::Abs([int]$Matches.elapsed - [int]$Matches.remaining) -gt 221)) { throw 'Wrong remaining push time.' }
        $broken = 0
        foreach ($i in 0..3) {
            $color = [int]$sequence.Substring($i,1)
            $slot = [int]$paths.Substring($color,1)
            $broken = $broken -bor (1 -shl $slot)
            $null = Get-ExpandedRecord "^NATIVE bite-$i color=$($sequence[$i]) cut=$($i+1) path=$slot broken=$broken$"
        }
        $inputs = if ($chef) { 0 } else { 10 }
        if (@($rows -cmatch '^INPUT ').Count -ne $inputs -or @($rows -cmatch '^AIM ').Count -ne $inputs) { throw 'Unexpected native inputs.' }
        if (!$chef) {
            Test-GoalInput PushableBottle @($devices[2],$devices[2])
            Test-GoalInput SafeButtonInteractable (@($devices[1]) * 4)
            Test-GoalInput CutCableInteractable (@($devices[0]) * 4)
            # All three use the same native binding. Only a timed push adds the Hold prefix.
            $pushAims = @($rows -cmatch '^AIM station=PushableBottle ')
            if ($pushAims.Count -ne 2 -or $pushAims[0] -cnotmatch '^AIM station=PushableBottle eye=\([^)]+\) key=Hold (?<binding>\S.*?) label=.+$') {
                throw 'Missing held bottle prompt.'
            }
            $binding = [regex]::Escape($Matches.binding)
            if ($pushAims[1] -cnotmatch "^AIM station=PushableBottle eye=\([^)]+\) key=Hold $binding label=.+$") {
                throw 'Missing held bottle prompt.'
            }
            foreach ($type in 'SafeButtonInteractable','CutCableInteractable') {
                if (@($rows -cmatch "^AIM station=$type eye=\([^)]+\) key=$binding label=.+$").Count -ne 4) {
                    throw "Missing instant prompt for $type"
                }
            }
        }
        $awards = @($rows -cmatch '^AWARD ')
        if ($awards.Count -ne 3) { throw 'Wrong award count.' }
        foreach ($i in 0..2) {
            if ($awards[$i] -cne "AWARD id=$(@(7,2,1)[$i]) left=$(2-$i) actor=$rat titleAndCredit=True") { throw 'Bad native award.' }
        }
        $null = Get-ExpandedRecord "^NATIVE-END result=RatsCompletedGoals rat=$rat goals=3 stars=0 inputs=$inputs$"
    }
    $round=4
    $rows=@($events -cmatch "^$role r=4 " -creplace "^$role r=4 ",'')
    $null=Get-ExpandedRecord '^OK clean exit$'
    $null=Get-ExpandedRecord "^PASS checks=[1-9]\d* token=$Token$"
}
