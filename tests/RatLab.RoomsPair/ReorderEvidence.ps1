. "$PSScriptRoot/OpenKitchenEvidence.ps1"
. "$PSScriptRoot/GravityAnomalyEvidence.ps1"

# Check-ComboEvidence has already verified both endpoint builds, isolation, exit status and check counts.
function Assert-ReorderAnchor([string]$Observed, [string]$Expected, [int]$Tolerance = 3) {
    if ($Observed -cnotmatch '^-?\d+,-?\d+,-?\d+$') { throw "Invalid anchor $Observed." }
    $actual = $Observed -split ','
    $expectedCm = $Expected -split ','
    foreach ($axis in 0..2) {
        if ([math]::Abs([int]$actual[$axis]-[int]$expectedCm[$axis]) -gt $Tolerance) {
            throw "Wrong anchor $Observed, expected $Expected."
        }
    }
}

# Independently decode the transmitted frame. Positions below are centimetres in the original restaurant
# or after the back rooms change places, including the additional cabinet offset.
function Assert-ReorderTasks([hashtable]$World, [int]$Room, [string]$Role, [int]$ActorIndex) {
    $slot = [int]$World.placement
    $altar = $slot -band 7
    $plan = ($slot -shr 3) - 1
    if ($plan -notin (0..383) -or $altar -notin (1..6) -or ($altar -eq 3 -and $World.storage -ceq 'True')) {
        throw "Invalid placement $slot or altar conflicts with the storage cage."
    }
    $epoch = [uint32]$World.epoch
    if (!$epoch -or ($Role -ceq 'host' -and $seen.ContainsKey($epoch))) { throw 'Missing or stale task frame.' }
    $seen[$epoch] = $true
    $ids = $World.ids -split ','
    $items = $World.items -split ','
    if ((($ids + $items) | Sort-Object -Unique).Count -ne 10) { throw 'Network identity reused for a task item.' }
    if (!$roles) { $null = Read-ComboLine $Role $round "COMBO_ACTOR $($ids[$ActorIndex])/None/None/$slot" }
    $back = $Room -in 7,9,10,13
    if ($World.storage -ceq 'True') {
        Assert-ReorderAnchor $World.cage $(if ($back) { '-1019,0,-337' } else { '-181,0,-1664' }) 5
    }
    $table = $plan -band 7
    $wall = ($plan -shr 3) -band 3
    $set = $plan -shr 5
    $wine = @(36,37,36,38,38,37,37,38,38,36,37,36)[$set]
    if ($Room -in 16,22 -and $wine -eq 37) { throw 'Turned kitchen island cannot support site 37.' }
    if ($Room -in 17,22 -and $altar -in 5,6) { throw 'East ramp blocks altar sites 5 and 6.' }
    if ($Room -in 8,9,10 -and $wine -eq 38) { throw 'Moved long table cannot support site 38.' }
    $wire = if ($wall -lt 2) { 18 } elseif ($wall -eq 2) { @(16,31,32)[$set % 3] } else { @(16,31)[$set % 2] }
    $sites = @{
        1='-1186,45,33'; 2='-150,0,-1050'; 3='-350,0,-1940'; 4='960,0,-765'; 5='1180,0,240'; 6='685,0,-365'
        7='120,140,-771'; 8='289,175,-118'; 9='-1084,84,-651'; 10='280,140,-663'; 12='0,115,723'
        16='95,231,-1435'; 18='-495,175,-1410'; 25='-1265,61,191'; 26='1043,61,-990'
        31='406,262,-995'; 32='-416,265,795'; 36='280,222,-795'; 37='-78,115,-222'; 38='1352,113,-667'
    }
    if ($back) {
        $sites[1] = '-15,45,-2033'
        $sites[3] = '-850,0,-60'
        $sites[9] = '-396,84,-1349'
        $sites[16] = '-1295,231,-565'
        $sites[18] = '-705,175,-590'
        $sites[25] = '65,61,-2191'
    }
    Assert-ReorderAnchor $World.pc $(if ($back) { '-522,110,-2085' } else { '-679,110,85' })
    Assert-ReorderAnchor $World.altar $sites[$altar]
    $bell = @(7,8,10,7,9,12,8,10)[$table]
    Assert-ReorderAnchor $World.bell $(if ($Room -eq 14 -and $bell -eq 9) { '-924,38,-1184' } else { $sites[$bell] })
    Assert-ReorderAnchor $World.box $sites[$wire]
    Assert-ReorderAnchor $World.tape $sites[@(25,25,26,26,25,26,25,26,25,26,26,25)[$set]]
    Assert-ReorderAnchor $World.wine $sites[$wine]
    $box = if ($table -in 1,3,4,6) { '0,119,723' } elseif ($back) { '-396,89,-1349' } else { '-1084,89,-651' }
    Assert-ReorderAnchor $World.ring $box
    $pickup = Read-ComboLine $Role $round "REORDER_PICKUP id=$($items[0]) at=\S+"
    Assert-ReorderAnchor ($pickup -split ' at=')[1] $World.ring 13
    $signs = $World.signs -split '/'
    if ($signs.Count -ne 2) { throw 'Missing reserved sign spawn.' }
    if ($Room -eq 10) {
        Assert-ReorderAnchor $signs[0] '839,0,120'
        Assert-ReorderAnchor $signs[1] '1270,0,-938'
    } elseif ($Room -in 8,9) {
        Assert-ReorderAnchor $signs[0] '1279,0,-738'
        Assert-ReorderAnchor $signs[1] '860,0,137'
    } else {
        Assert-ReorderAnchor $signs[0] '1278,0,-799'
        # On Gravity Hall and Closing Time the sign follows the round table to (1.20, 4.85).
        # Its original (0.191, 0.521) offset turns -30 degrees with the table.
        $second = if ($Room -in 12,13) { '408,0,630' } elseif ($Room -in 17,22) { '110,0,540' }
            elseif ($Room -eq 20) { '822,0,117' } else { '1023,0,156' }
        Assert-ReorderAnchor $signs[1] $second
    }
}

function Assert-FourTables([hashtable]$World, [string]$Side) {
    $annex = $false
    Assert-PantryRound $Side
    $null = Read-ComboLine $Side $round 'OK single Tab overlay on reorder, none after reset'
    if ($room) {
        $null = Read-ComboLine $Side $round 'OK Tab fills the four moved tables and follows the vents'
        $null = Read-ComboLine $Side $round 'OK east altar site 5 has floor and two metres of mouse clearance'
        $tables = '798,105,743','415,105,575','1040,105,90'
        $markers = '1201,0,446','787,0,793','408,0,630','1019,0,147'
    } else {
        $tables = '1074,105,494','1004,105,104','445,105,414'
        $markers = '824,0,776','1030,0,522','1023,0,156','424,0,470'
    }
    $actual = $World.roundTables -split '/'
    $points = $World.markers -split '/'
    if ($actual.Count -ne 3 -or $points.Count -ne 4) { throw 'Expected three round tables and four independent spawns.' }
    foreach ($i in 0..2) { Assert-ReorderAnchor $actual[$i] $tables[$i] }
    foreach ($i in 0..3) { Assert-ReorderAnchor $points[$i] $markers[$i] }
}

function Assert-Dispatch([hashtable]$World, [string]$Side) {
    $moved = $room -eq 14
    $threshold = if ($moved) { 3 } else { 0 }
    foreach ($wall in 'wall_ventilation_hole (2)','wall_ventilation_hole (3)','wall (39)') {
        $null = Read-ComboLine $Side $round "GATE wall=$([regex]::Escape($wall)) rays=18 threshold=$threshold"
    }
    $null = Read-ComboLine $Side $round 'OK dispatch shell, doors and map follow the selected layout'
    $null = Read-ComboLine $Side $round 'OK dispatch preserves the sink wall and switches the west pipe, trigger and grilles together'
    $null = Read-ComboLine $Side $round 'OK dispatch shelves, boxes and food safety notice are active and facing correctly'
    $null = Read-ComboLine $Side $round 'OK dispatch rules match the preset on this endpoint'
    foreach ($marker in 1..5) {
        $null = Read-ComboLine $Side $round "OK dispatch food marker $marker supported by its original shelf"
    }
    $crate = if ($round -eq 2) { 'gift_enterable' } else { 'kratje \(10\)' }
    $null = Read-ComboLine $Side $round "OK dispatch item marker supported by $crate"
    if ($moved) {
        $null = Read-ComboLine $Side $round 'OK dispatch shelf admits a mouse but blocks a chef'
        foreach ($destination in 'Kitchen','BackOffice','StorageRoom') {
            $null = Read-ComboLine $Side $round "OK dispatch $destination frame, facing signs and Tab opening"
        }
        $null = Read-ComboLine $Side $round 'OK dispatch Tab names the room and fills both racks'
        $expected = '-900,35,-1160','-900,35,-1340','-1109,107,-1594','-799,-3,-830','-1095,0,-833','-1180,172,-1000'
    } else {
        $annex = $false
        Assert-PantryRound $Side
        $expected = '-524,35,-918','-524,35,-1098','-534,107,-1534','-904,-3,-603','-420,0,-843','-536,0,-937'
    }
    $shelves = $World.racks -split '/'
    $boxes = $World.boxes -split '/'
    if ($shelves.Count -ne 2 -or $boxes.Count -ne 2) {
        throw 'Unexpected dispatch geometry.'
    }
    $observed = $shelves + @($World.supply) + $boxes + @($World.notice)
    foreach ($i in 0..5) { Assert-ReorderAnchor $observed[$i] $expected[$i] 1 }
    if ($tasks) {
        $slot = [int]$World.placement
        $plan = if ($round -eq 2) { 68 } else { 5 }
        if (($slot -shr 3) -ne $plan) { throw 'Unexpected dispatch test row.' }
        if ($Side -ceq 'host') {
            $choice = Read-ComboLine host $round "COMBO_ROW original=\d+ selected=$slot altar=$($slot -band 7)"
            $original = [int]($choice -split '[= ]')[2]
            if (($original -band 7) -ne ($slot -band 7) -or ($original -shr 3) -notin (1..384)) {
                throw 'The controlled dispatch row lost the original altar.'
            }
        }
        Assert-ReorderAnchor $World.phone $(if ($round -eq 2) { '-1066,88,-644' } else { '306,179,-110' }) 1
        $null = Read-ComboLine $Side $round 'OK dispatch only redirects bell site 9'
    }
    if ($roles) {
        $slot = [int]$World.placement
        if (!$tasks) {
            $epoch = [uint32]$World.epoch
            if (!$epoch -or ($Side -ceq 'host' -and $seen.ContainsKey($epoch)) -or $slot) { throw 'Invalid roles-only frame.' }
            $seen[$epoch] = $true
        }
        $actorIds = $World.ids -split ','
        $cook = "$($actorIds[0])/Chef/Listen/$slot"
        $rat = "$($actorIds[1])/Scout/Listen/$slot"
        $null = Read-ComboLine $Side $round "COMBO_ACTOR $(if ($Side -ceq $chef) { $cook } else { $rat })"
        if ($Side -ceq 'host') {
            $null = Read-ComboLine host $round "COMBO_ROSTER rat=$rat chef=$cook"
            $null = Read-ComboLine host $round 'OK both local role frames agree with authoritative assignments'
        }
    }
    if (@($rows -cmatch ' COMBO_ROSTER ').Count -ne [int]($roles -and $Side -ceq 'host') -or
        @($rows -cmatch ' COMBO_ACTOR ').Count -ne [int]($tasks -or $roles) -or
        @($rows -cmatch ' COMBO_ROW ').Count -ne [int]($tasks -and $Side -ceq 'host') -or
        @($rows -cmatch ' REORDER_REVEALED ').Count -ne [int]($round -eq 4) -or
        @($rows -cmatch ' DISPATCH_HINT ').Count -ne [int]($round -eq 4)) {
        throw "Unexpected dispatch evidence for $Side round $round."
    }
}

function Assert-EastLoop([hashtable]$World, [string]$Side, [string]$Actor) {
    $active = $room -eq 15
    if ($Side -ceq 'host') {
        $null = Read-ComboLine host $round 'OK manual east layout uses the correct menu index'
    }
    if ($active) {
        $null = Read-ComboLine $Side $round 'OK east Tab uses the stock sides and draws the counter and passage'
        $null = Read-ComboLine $Side $round 'EAST_SHAPE menu=8 north=True east=True west=True openings=4 signs=4 label=洗杯后廊'
        $expected = '25,142,-375','400,35,-1600','377,72,-1632','656,127,-1190','735,106,-1222','658,122,-1188','-562,140,738'
    } else {
        $null = Read-ComboLine $Side $round 'EAST_SHAPE menu=0 north=False east=False west=True openings=0 signs=0 label=-'
        $expected = '-989,142,-392','131,35,-1798','108,72,-1830','656,127,-1255','740,106,-1042','658,122,-1253','-562,145,452'
    }
    $anchors = 'spawn','shelf','food','basin','stool','water','book'
    foreach ($i in 0..6) { Assert-ReorderAnchor $World[$anchors[$i]] $expected[$i] 2 }
    $ids = $World.ids -split ','
    $sink,$tap = $World.tapIds -split ','
    # The faucet can share the basin's network identity. Both are separate from the kitchen fixtures.
    if ($sink -in $ids -or $tap -in $ids) {
        throw "Invalid glasswash fixtures on $Side round $round."
    }
    if (@($rows -cmatch ' (?:COMBO_ROSTER|COMBO_ROW|REORDER_WALK|REORDER_EXIT|REORDER_DOOR|REORDER_POINT|REORDER_NOTICE|REORDER_ANSWER) ').Count -or
        @($rows -cmatch ' COMBO_ACTOR ').Count -ne [int]$tasks -or @($rows -cmatch ' REORDER_PICKUP ').Count -ne [int]$tasks) {
        throw "Unexpected glasswash roles, task placement or score on $Side round $round."
    }
    $order = @('EAST_SHAPE','COMBO_WORLD'
        if ($active) {
            foreach ($stage in 'open','close') {
                if ($Actor -ceq 'mouse') { "EAST_USE $stage" }
                "EAST_TAP $stage"
            }
            'REORDER_REVEALED'
        } else { 'REORDER_NATURAL' }
        'COMBO_RETURN'
    )
    $events = @(foreach ($line in $rows) {
        if ($line -cmatch ' r=\d+ (EAST_\w+|COMBO_WORLD|REORDER_REVEALED|REORDER_NATURAL|COMBO_RETURN)(?: stage=(\w+))? ') {
            if ($Matches[2]) { "$($Matches[1]) $($Matches[2])" } else { $Matches[1] }
        }
    })
    if (($events -join ',') -cne ($order -join ',')) { throw "Wrong glasswash action order on $Side round $round." }
    if (!$active) { return }
    $fill = 0
    foreach ($stage in 'open','close') {
        if ($Actor -ceq 'mouse') { $null = Read-ComboLine $Side $round "EAST_USE stage=$stage actor=$($ids[1])" }
        $sample = Read-ComboLine $Side $round "EAST_TAP stage=$stage sink=$sink tap=$tap mouse=$($ids[1]) fill=\d+(?:[.,]\d+)? completed=False"
        $value = ($sample -split ' fill=')[1].Split(' ')[0].Replace(',','.')
        $next = [double]::Parse($value, [Globalization.CultureInfo]::InvariantCulture)
        if ($next -le 0 -or $next -lt $fill -or $next -ge 1) { throw "Invalid glasswash fill on $Side round $round." }
        $fill = $next
    }
}

function Assert-ManualMap([hashtable]$World, [string]$Side, [int]$Number) {
    $sequence = @('COMBO_CONFIG')
    if ($mode -ceq 'reorder-new' -and $round -eq 2) {
        $sequence += 'OK late report'
        $step = if ($Side -ceq 'host') { 'still missing before start' } else { 'sent once on leaving the lobby' }
        $null = Read-ComboLine $Side $round "OK late report $step"
    }
    if ($Side -ceq 'host') { $sequence += 'COMBO_OFFER' }
    if ($mode -ceq 'reorder-new' -and $round -eq 3) {
        $sequence += 'MAP_RETRY'
        $counts = if ($Side -ceq 'host') { 'offers=2 ready=0 opens=0' } else { 'offers=0 ready=1 opens=2' }
        $null = Read-ComboLine $Side $round 'OK one retry after the native mask'
        $null = Read-ComboLine $Side $round "MAP_RETRY code=30 seed=$($World.seed) $counts"
    }
    $sequence += 'REORDER_CONTROL','COMBO_WORLD','REORDER_NATURAL','COMBO_RETURN'
    $events = foreach ($row in $rows) {
        if ($row -cmatch ' r=\d+ (COMBO_CONFIG|OK late report|COMBO_OFFER|MAP_RETRY|REORDER_CONTROL|COMBO_WORLD|REORDER_NATURAL|COMBO_RETURN) ') {
            $Matches[1]
        }
    }
    if (($events -join ',') -cne ($sequence -join ',')) {
        throw "Missing, duplicate or out-of-order manual map evidence on $Side round $round."
    }
    # Room 19 left with its map, so the numbers have a gap.
    $slot = [array]::IndexOf(@(18,20,21,22,23), $Number)
    $tab = [int]$World.tab
    $pieces = [int]$World.pieces
    $titles = [int]$World.titles
    $null = Read-ComboLine $Side $round 'OK only the 15 multiplayer layouts are available'
    $null = Read-ComboLine $Side $round 'OK host selection matches the requested restaurant'
    foreach ($module in 'StormCycle','MirrorHall','FloodedBistro','ClosingTime') {
        $null = Read-ComboLine $Side $round "OK Native$module root follows the selected map"
    }
    $null = Read-ComboLine $Side $round 'OK manual Tab floor plan omits the map title'
    $null = Read-ComboLine $Side $round 'OK manual scenery and Tab clear on the original restaurant'
    if ($titles -ne 0) {
        throw "Stray map title on Tab floor plan for room $Number on $Side."
    }
    if (!$Number) {
        if ($World.manual -cne '-1' -or $World.room -cne '-' -or $pieces -ne 0 -or $tab -ne 0) {
            throw 'Manual map remained on the original restaurant.'
        }
        return
    }
    $null = Read-ComboLine $Side $round 'OK manual map uses only local scenery'
    $null = Read-ComboLine $Side $round 'OK manual index, Tab geometry and room clues match the selected map'
    $roomOk = if ($Number -eq 22) { $World.room -cin '南巷','South_Alley' } else { $World.room -ceq '-' }
    # Blood Moon (Room 18) keeps the stock Tab map with zero overlay layers (tab=0);
    # Rooms 20–23 draw non-zero Tab geometry (style-resilient across outlines/fills).
    $tabOk = if ($Number -eq 18) { $tab -eq 0 } else { $tab -gt 0 }
    $wrongCount = if ($Number -eq 20) { $pieces -lt 400 } elseif ($Number -eq 23) { $pieces -lt 150 }
        else { $pieces -ne @(62,0,2,3)[$slot] }
    $menuIndex = @{18=2; 20=3; 21=4; 22=1; 23=5}[$Number]
    if ([int]$World.manual -ne $menuIndex -or !$roomOk -or !$tabOk -or $wrongCount) {
        throw "Wrong manual selection, scenery or Tab for room $Number on $Side."
    }
    $feature = @('blood moon floating candles and lights',
        'mirrored room and folded street have no solid copies','two water sheets with nothing solid',
        'closing time uses the open kitchen and three solid furniture groups',
        'split floor crack and solid furniture twins')[$slot]
    $null = Read-ComboLine $Side $round "OK $feature"
    if ($Number -eq 20) {
        $null = Read-ComboLine $Side $round 'OK mirror matches current bell, altar and phone note'
        $null = Read-ComboLine $Side $round 'OK full-size mirrored furniture table_round'
        $null = Read-ComboLine $Side $round 'OK full-size mirrored furniture stoel_thick \(9\)'
        $null = Read-ComboLine $Side $round 'OK one non-solid reflection per player'
        $null = Read-ComboLine $Side $round 'OK full-size chef and mouse reflected across the ceiling'
    }
}

function Assert-ReorderRound {
    $script:gravityCandleId = $null
    $taskCase = $fourTables -or $mode -ceq 'reorder-tasks'
    $roles = $dispatch -and $round -in 3,4
    $tasks = (!$splitDiner -and ($newMap -or $eastLoop -or $openKitchen -or $gravityAnomaly) -and $round -eq 2) -or ($dispatch -and $round -in 2,4) -or ($taskCase -and $round -lt $rounds)
    $request = if ($shuffled) { @(7,7,17,7,0)[$round-1] }
        elseif ($round -eq $rounds) { 0 } elseif ($gravityAnomaly) { 17 } elseif ($openKitchen) { 16 } elseif ($eastLoop) { 15 } elseif ($dispatch) { 14 }
        elseif ($mode -ceq 'reorder-new') { @(18,20,21,22)[$round - 1] } elseif ($newMap) { [int]($mode -split '-')[1] }
        elseif ($fourTables) { [int]($mode -split '-')[1] } elseif ($tasks) { 6 + $round }
        elseif ($round -eq 1) { 7 } elseif ($round -eq 2) { 9 } else { 8 }
    $room = $request
    $previous = -1
    if ($shuffled -and $request -eq 7) {
        # Decode the real proposal independently. Only adjacent furniture draws exclude the previous code.
        $choice = [int](Read-ComboLine host $round 'COMBO_OFFER code=\d+').Split('=')[1]
        if ($round -eq 2) { $previous = [int](Read-ComboLine host 1 'COMBO_OFFER code=\d+').Split('=')[1] }
        $room = @{17=7; 18=8; 19=9; 20=10; 21=12; 22=13; 23=14; 24=15; 25=16; 31=22}[$choice]
        if (!$room -or $choice -eq $previous) { throw "Invalid furniture draw $choice after $previous." }
    } elseif ($request -eq 11) {
        # Round four used room 7. Even a different furniture arrangement would repeat the same map.
        $choice = [int](Read-ComboLine host $round 'COMBO_OFFER code=\d+').Split('=')[1]
        $room = @{26=17; 27=18; 29=20; 30=21; 32=23}[$choice]
        if (!$room -or $records.host -cmatch " r=$round FURNITURE_(FIXTURE|CONTROLLED) ") {
            throw 'Random overhaul must draw a different map after room 7.'
        }
    }
    $layout = if ($room -ge 18) { @{18=17; 20=22; 21=23; 22=16; 23=24}[$room] } elseif ($room -eq 17) { 15 } elseif ($room -eq 16) { 13 }
        elseif ($room -in 14,15) { $room - 3 } elseif ($room -in 12,13) { $room - 4 } elseif ($room) { $room - 6 } else { 0 }
    $code = if ($room -in 12..23) { $room + 9 } elseif ($room) { $room + 10 } else { 0 }
    if (!$shuffled -and $request -in 7,8,9,10,12,13,14,15,16,22) {
        # Existing movement and task fixtures still force one specific variant through the shared menu.
        $request = 7
        $null = Read-ComboLine host $round "FURNITURE_CONTROLLED code=$code"
        if ($round -gt 1 -and ($dispatch -or $eastLoop -or $openKitchen -or $mode -ceq 'reorder-22')) {
            $null = Read-ComboLine host $round "FURNITURE_FIXTURE previous=$code input=0"
        }
    }
    $chef = if ($round % 2) { 'host' } else { 'one' }
    $chefId = [int]($chef -ceq 'one')
    $mouseId = 1 - $chefId
    $theme = if ($room -and ($round -eq 2 -or (!$shuffled -and $room -eq 13))) { 2 } else { 1 }
    $draw = if ($gravityAnomaly -and $room) { 'ExtinguishCandles' }
        elseif ($eastLoop -and $room) { 'OverflowSinkToilet' }
        elseif ($shuffled -or $newMap -or $gravityAnomaly -or $openKitchen -or $eastLoop -or $taskCase -or ($dispatch -and $round -ne 4)) { 'natural' }
        elseif ($round -eq 1) { 'HackComputer' } elseif ($round -eq 2) { 'natural' } else { 'RingBell' }
    $goalNames = 'ClogToiletMale','ChewCables','OpenSafe','HackComputer','OverflowSinkKitchen','StealRing','SetOffTraps',
        'PushBottle','OverflowSinkToilet','ClogToiletFemale','StealReservedSign','EmptyBeerTaps','RingBell','PlayTape',
        'PrankCall','SleepingPill','ExtinguishCandles','TriggerAlarm','GasLeak'
    $null = Read-ComboLine host $round "COMBO_OFFER code=$code"
    $identity = $answers = $point = $door = $null
    foreach ($role in 'host','one') {
        $hostEndpoint = $role -ceq 'host'
        $localMode = [int]($hostEndpoint -and $room)
        $actor = if ($role -ceq $chef) { 'chef' } else { 'mouse' }
        $id = [int](!$hostEndpoint)
        $built = if (!$room) { 0 } elseif ($hostEndpoint) { 2 } else { 1 }
        $null = Read-ComboLine $role $round "COMBO_CONFIG case=$mode roles=$($hostEndpoint -and $roles) tasks=$($hostEndpoint -and $tasks) mode=$localMode request=$request"
        $null = Read-ComboLine $role $round "REORDER_CONTROL actor=$actor owner=$id bot=False built=$built"
        $action = if ($shuffled) { 'furniture inspection' } elseif ($newMap) { 'manual map inspection' } elseif ($gravityAnomaly) { 'gravity inspection' } elseif ($openKitchen) { 'open kitchen inspection' } elseif ($eastLoop) { 'east inspection' } elseif ($dispatch) { 'dispatch inspection' } elseif ($taskCase) { 'task placement' } else { 'movement' }
        $null = Read-ComboLine $role $round "OK $action leaves native goals and score intact"
        $null = Read-ComboLine $role $round 'COMBO_RETURN active=False room=0 epoch=0 placement=0 goals=4'
        if ($room) {
            $null = Read-ComboLine $role $round 'OK control blocked under loading mask after map release and restored on play'
        }
        $rows = @($records[$role] -cmatch " r=$round ")
        if ((!$tasks -and @($rows -cmatch ' REORDER_PICKUP ').Count) -or
            (!$tasks -and !$roles -and @($rows -cmatch ' COMBO_ACTOR ').Count)) { throw 'Task evidence without an active layout.' }
        if (@($rows -cmatch ' OK reorder state and extra geometry released in lobby$').Count -ne 2) {
            throw "$role r=$round expected pre-match and post-match cleanup."
        }
        $bell = if ($tasks) { '\S+' } elseif ($room -in 16,22) { '-252,114,-242' } else { '-143,130,290' }
        $extra = if ($tasks) { ' epoch=\d+ placement=\d+ storage=(True|False) altar=\S+ wine=\S+ ring=\S+ items=\d+,\d+ signs=\S+' } else { '' }
        if ($fourTables) { $extra += ' roundTables=\S+ markers=\S+ tab=\d+' }
        if ($eastLoop) { $extra += ' spawn=\S+ shelf=\S+ food=\S+ basin=\S+ stool=\S+ water=\S+ book=\S+ tapIds=\d+,\d+ tab=\d+' }
        if ($openKitchen) { $extra += ' switch=\S+ basin=\S+ water=\S+ gifts=\d+/\d+ tab=\d+' }
        if ($gravityAnomaly) { $extra += ' table6=\S+ high1=\S+ candle=\S+ gift=\S+ giftOn=(True|False) float1=\S+ float2=\S+ tab=\d+' }
        if ($newMap) { $extra += ' manual=-?\d+ titles=\d+ room=\S+ pieces=\d+ tab=\d+' }
        if ($newMap -and $room -eq 20) { $extra += ' mirror=[0-9A-F]{64}' }
        if ($dispatch) {
            $extra += ' racks=\S+ supply=\S+ boxes=\S+ notice=\S+ tab=\d+'
            if ($tasks) { $extra += ' phone=\S+' }
            elseif ($roles) { $extra += ' epoch=\d+ placement=0' }
        }
        $line = Read-ComboLine $role $round "COMBO_WORLD code=$code layout=$layout theme=$theme seed=-?\d+ goals=4 stars=4 points=0 draw=$draw cards=\d+(,\d+){4} owners=$chefId,$mouseId ids=\d+(,\d+){7} cage=\S+ pc=\S+ box=\S+ tape=\S+ bell=$bell sink=-535,23,-769 tables=\S+$extra"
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
        if ($room -eq 10) {
            Assert-ReorderAnchor $tables[0] '1041,63,71'
            Assert-ReorderAnchor $tables[1] '1260,113,-621'
        } elseif ($room -in 8,9) {
            Assert-ReorderAnchor $tables[0] '1481,63,-787'
            Assert-ReorderAnchor $tables[1] '1052,113,563'
        } else {
            Assert-ReorderAnchor $tables[0] '1326,63,-597'
            $table = if ($room -in 12,13) { '1165,113,489' } elseif ($room -in 17,22) { '1440,113,490' }
                elseif ($room -eq 20) { '803,113,725' } else { '781,113,740' }
            Assert-ReorderAnchor $tables[1] $table
        }
        # COMBO_WORLD above already compares both vertex totals. Each peer must also confirm
        # the shapes for this layout, and the stock replay must have no overlay.
        if (($fourTables -or $dispatch -or $eastLoop) -and (([int]$fields.tab -gt 0) -ne [bool]$room)) {
            throw "Unexpected Tab overlay on $role in round $round."
        }
        if ($fourTables) { Assert-FourTables $fields $role }
        if ($dispatch) { Assert-Dispatch $fields $role }
        if ($eastLoop) { Assert-EastLoop $fields $role $actor }
        if ($openKitchen) { Assert-OpenKitchen $fields $role $actor }
        if ($gravityAnomaly) { Assert-GravityAnomaly $fields $role $actor }
        if ($newMap) { Assert-ManualMap $fields $role $room }
        if ($shuffled) {
            if ($hostEndpoint) { $null = Read-ComboLine host $round 'OK lobby accepted the requested map' }
            if ($request -eq 7) {
                $null = Read-ComboLine $role $round 'OK furniture title and actual layout agree without consecutive repeats'
            }
            if ($code -in 23,24) {
                $null = Read-ComboLine $role $round 'OK shuffled corridor root and physical anchor match the draw'
            }
            $null = Read-ComboLine $role $round "SHUFFLED_FURNITURE request=$request code=$code layout=$layout previous=$previous tables=$($fields.tables) pc=$($fields.pc) box=$($fields.box)"
        }
        if (!$tasks) {
            $back = $room -in 7,9,10,13
            Assert-ReorderAnchor $fields.pc $(if ($back) { '-522,110,-2085' } else { '-679,110,85' })
            Assert-ReorderAnchor $fields.box $(if ($back) { '-705,175,-590' } else { '-495,175,-1410' })
            Assert-ReorderAnchor $fields.tape $(if ($back) { '65,61,-2191' } else { '-1265,61,191' })
        }
        if ($tasks) {
            Assert-ReorderTasks $fields $room $role ([int]($actor -ceq 'mouse'))
        } elseif (!$shuffled -and $room -in 7,9) {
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
            if (@($rows -cmatch ' REORDER_(WALK|EXIT|DOOR) ').Count) { throw 'Unexpected door walk.' }
        }
        if ($draw -ceq 'natural') {
            $null = Read-ComboLine $role $round 'REORDER_NATURAL points=0 stars=4'
            if (@($rows -cmatch ' REORDER_(POINT|NOTICE|ANSWER) ').Count) { throw 'Controlled point in a natural draw.' }
            continue
        }
        $drawId = if ($gravityAnomaly) { '16' } elseif ($eastLoop) { '8' } elseif ($draw -ceq 'HackComputer') { '3' } else { '12' }
        if ($cards[0..1] -cnotcontains $drawId) { throw "Missing revealed card $draw." }
        if ($gravityAnomaly) {
            $null = Read-ComboLine $role $round 'REORDER_REVEALED goal=ExtinguishCandles points=0 stars=4'
            continue
        }
        if ($eastLoop) {
            $null = Read-ComboLine $role $round 'REORDER_REVEALED goal=OverflowSinkToilet points=0 stars=4'
            continue
        }
        if ($dispatch) {
            # Stock PickGoals moves a tape or sleeping-pill card ahead of the controlled first pick.
            if ($cards[0] -cne '12' -and $cards[0] -cnotin '13','15') { throw 'Unexpected card before the controlled bell.' }
            $null = Read-ComboLine $role $round 'DISPATCH_HINT location=BackOffice card=.*配货间.* short=.*配货间.*'
            $null = Read-ComboLine $role $round 'OK dispatch bell card and short list name the packing room while keeping BackOffice'
            $null = Read-ComboLine $role $round 'REORDER_REVEALED goal=RingBell points=0 stars=4'
            if (@($rows -cmatch ' REORDER_(POINT|NOTICE|ANSWER|NATURAL) ').Count) { throw 'Dispatch inspection must not score.' }
            continue
        }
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
    if ($shuffled) { Write-Host "Round $round request=$request code=$code layout=$layout theme=$theme previous=$previous" }
}
