# Check-ComboEvidence has already verified both endpoint builds, isolation, exit status and check counts.
function Assert-ReorderAnchor([string]$Observed, [string]$Expected) {
    if ($Observed -cnotmatch '^-?\d+,-?\d+,-?\d+$') { throw "Invalid anchor $Observed." }
    $actual = $Observed -split ','
    $expectedCm = $Expected -split ','
    foreach ($axis in 0..2) {
        if ([math]::Abs([int]$actual[$axis]-[int]$expectedCm[$axis]) -gt 3) {
            throw "Wrong anchor $Observed, expected $Expected."
        }
    }
}

function Assert-ReorderRound {
    $room = if ($round -eq $rounds) { 0 } elseif ($round -eq 1 -or $mode -ceq 'reorder') { 7 } elseif ($round -eq 2) { 9 } else { 8 }
    $layout = if ($room) { $room - 6 } else { 0 }
    $code = if ($room) { $room + 10 } else { 0 }
    $chef = if ($round % 2) { 'host' } else { 'one' }
    $chefId = [int]($chef -ceq 'one')
    $mouseId = 1 - $chefId
    $theme = if ($round -eq 2) { 2 } else { 1 }
    $draw = if ($round -eq 1) { 'HackComputer' } elseif ($round -eq 2) { 'natural' } else { 'RingBell' }
    $goalNames = 'ClogToiletMale','ChewCables','OpenSafe','HackComputer','OverflowSinkKitchen','StealRing','SetOffTraps',
        'PushBottle','OverflowSinkToilet','ClogToiletFemale','StealReservedSign','EmptyBeerTaps','RingBell','PlayTape',
        'PrankCall','SleepingPill','ExtinguishCandles','TriggerAlarm','GasLeak'
    $null = Read-ComboLine host $round "COMBO_OFFER code=$code"
    $identity = $answers = $point = $door = $null
    foreach ($role in 'host','one') {
        $hostEndpoint = $role -ceq 'host'
        $localMode = if ($hostEndpoint) { [int][bool]$room } else { 3 }
        $actor = if ($role -ceq $chef) { 'chef' } else { 'mouse' }
        $id = [int](!$hostEndpoint)
        $built = if (!$room) { 0 } elseif ($hostEndpoint) { 2 } else { 1 }
        $null = Read-ComboLine $role $round "COMBO_CONFIG case=$mode roles=False tasks=False mode=$localMode request=$room"
        $null = Read-ComboLine $role $round "REORDER_CONTROL actor=$actor owner=$id bot=False built=$built"
        $null = Read-ComboLine $role $round 'OK movement leaves native goals and score intact'
        $null = Read-ComboLine $role $round 'COMBO_RETURN active=False room=0 epoch=0 placement=0 goals=4'
        if ($room) {
            $null = Read-ComboLine $role $round 'OK control blocked under loading mask after map release and restored on play'
        }
        $rows = @($records[$role] -cmatch " r=$round ")
        if (@($rows -cmatch ' OK reorder state and extra geometry released in lobby$').Count -ne 2) {
            throw "$role r=$round expected pre-match and post-match cleanup."
        }
        $line = Read-ComboLine $role $round "COMBO_WORLD code=$code layout=$layout theme=$theme seed=-?\d+ goals=4 stars=4 points=0 draw=$draw cards=\d+(,\d+){4} owners=$chefId,$mouseId ids=\d+(,\d+){7} cage=\S+ pc=\S+ box=\S+ tape=\S+ bell=-143,130,290 sink=-535,23,-769 tables=\S+"
        if ($identity -and $identity -cne $line) { throw "Worlds differ in round $round." }
        $identity = $line
        $fields = @{}
        foreach ($tokenField in ($line -split ' ' | Select-Object -Skip 1)) {
            $key,$value = $tokenField -split '=',2
            $fields[$key] = $value
        }
        $seed = [int]$fields.seed
        $cards = $fields.cards -split ','
        if (($room -and ($seed -lt 0 -or $seed -ge 999984 -or ($seed % 2) -ne ($theme-1))) -or
            (!$room -and $seed -ne -1) -or ($cards | Sort-Object -Unique).Count -ne 5 -or
            @($cards | Where-Object { [int]$_ -notin (0..18) -or $_ -eq '6' }).Count -or
            @($cards | Where-Object { $_ -in '0','8','9' }).Count -gt 1 -or
            ($cards -contains '4' -and $cards -contains '8') -or
            ($cards -contains '13' -and $cards -contains '15') -or
            ($fields.ids -split ',' | Sort-Object -Unique).Count -ne 8) { throw "Unexpected seed, cards or actors in round $round." }
        $tables = $fields.tables -split '/'
        if ($tables.Count -ne 2) { throw 'Two table anchors required.' }
        if ($room -in 8,9) {
            Assert-ReorderAnchor $tables[0] '1481,63,-787'
            Assert-ReorderAnchor $tables[1] '1052,113,563'
        } else {
            Assert-ReorderAnchor $tables[0] '1326,63,-597'
            Assert-ReorderAnchor $tables[1] '781,113,740'
        }
        if ($room -in 7,9) {
            Assert-ReorderAnchor $fields.pc '-522,110,-2085'
            Assert-ReorderAnchor $fields.box '-705,175,-590'
            Assert-ReorderAnchor $fields.tape '65,61,-2191'
            $opening = Read-ComboLine $role $round 'REORDER_DOOR id=\d+ full=True angle=-?90(?:\.0+)?'
            if ($door -and $opening -cne $door) { throw 'West door state differs.' }
            $door = $opening
            if ($actor -ceq 'chef') {
                $null = Read-ComboLine $role $round "INPUT use=west-door owner=$id target=\d+ ticks=\d+"
            }
            foreach ($lane in 'West','South') {
                $start = if ($lane -ceq 'West') { '-505,0,-395' } else { '-100,0,-1165' }
                $null = Read-ComboLine $role $round "REORDER_SETUP actor=$actor lane=$lane method=TeleportTo at=$start"
                $walk = Read-ComboLine $role $round "REORDER_WALK actor=$actor lane=$lane input=axis steps=\d+ distance=\d+ peak=\d+ span=\d+ crossings=1"
                if ($walk -cnotmatch 'steps=(\d+) distance=(\d+) peak=(\d+) span=(\d+)' -or [int]$Matches[1] -le 15 -or
                    [int]$Matches[2] -lt 2400 -or [int]$Matches[3] -gt 160 -or [int]$Matches[4] -gt 120) {
                    throw "Inconsistent $lane trajectory for $actor."
                }
                foreach ($who in 'chef','mouse') {
                    $owned = $who -ceq $actor
                    $exitLine = Read-ComboLine $role $round "REORDER_EXIT actor=$who lane=$lane owner=$owned at=-?\d+,-?\d+,-?\d+"
                    $x,$y,$z = ($exitLine -split ' at=')[1] -split ','
                    $expectedX,$expectedZ = if ($lane -ceq 'West') { -770,-395 } else { -100,-1435 }
                    if ([math]::Abs([int]$x-$expectedX) -gt 16 -or [math]::Abs([int]$z-$expectedZ) -gt 16) {
                        throw "Incorrect endpoint $lane for $who observed by $role."
                    }
                }
            }
        } else {
            Assert-ReorderAnchor $fields.pc '-679,110,85'
            Assert-ReorderAnchor $fields.box '-495,175,-1410'
            Assert-ReorderAnchor $fields.tape '-1265,61,191'
            if (@($rows -cmatch ' REORDER_(WALK|EXIT|DOOR) ').Count) { throw 'Unexpected door walk.' }
        }
        if ($draw -ceq 'natural') {
            $null = Read-ComboLine $role $round 'REORDER_NATURAL points=0 stars=4'
            if (@($rows -cmatch ' REORDER_(POINT|NOTICE|ANSWER) ').Count) { throw 'Controlled point in a natural draw.' }
            continue
        }
        $drawId = if ($draw -ceq 'HackComputer') { '3' } else { '12' }
        if ($cards[0..1] -cnotcontains $drawId) { throw "Missing revealed card $draw." }
        $null = Read-ComboLine $role $round "REORDER_NOTICE goal=$draw original=True count=1"
        $nextCards = ($cards | Where-Object { $_ -ne $drawId } | Select-Object -First 2 | ForEach-Object { $goalNames[[int]$_] }) -join ','
        $result = Read-ComboLine $role $round "REORDER_POINT goal=$draw points=1 stars=3 active=$nextCards result=None"
        if ($point -and $point -cne $result) { throw "The peers disagree on the next two goals." }
        $point = $result
        if ($draw -ceq 'RingBell') {
            $null = Read-ComboLine $role $round "ANNEX room=$room rings=10 points=1 remaining=3 result=None"
            if ($actor -ceq 'mouse') {
                $null = Read-ComboLine $role $round 'REORDER_SETUP at=bell method=Unstuck\+TeleportTo input=StartInteract'
            }
        } else {
            if ($actor -ceq 'mouse') {
                $null = Read-ComboLine $role $round 'REORDER_SETUP at=keyboard method=TeleportTo input=StartInteract position=\S+'
            }
            $questions = @($rows -cmatch ' REORDER_ANSWER ')
            if (!$questions.Count) { throw 'No computer questions.' }
            $history = foreach ($i in 1..$questions.Count) {
                $entry = Read-ComboLine $role $round "REORDER_ANSWER index=$i count=$($questions.Count) question=\d+\+\d+ = \? answer=\d+"
                if ($entry -cnotmatch 'question=(\d+)\+(\d+) = \? answer=(\d+)$' -or
                    ([int]$Matches[1]+[int]$Matches[2]) -ne [int]$Matches[3]) { throw 'Wrong computer answer.' }
                $entry
            }
            if ($answers -and $answers -cne ($history -join '|')) { throw 'The peers saw different questions.' }
            $answers = $history -join '|'
        }
    }
}
