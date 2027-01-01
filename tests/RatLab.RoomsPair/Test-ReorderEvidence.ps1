#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
. "$PSScriptRoot/../RatLab.LocalPair/Wire.ps1"
$version = Get-RatLabVersion
$advancedChannel = "ratlab.advanced.$version"
$dir = (New-Item -ItemType Directory -Path (Join-Path $Destination ('synthetic-reorder-'+[guid]::NewGuid().ToString('N')))).FullName
Set-Content -LiteralPath "$dir/SYNTHETIC.txt" -Value 'Synthetic restaurant log tests. No gameplay or live evidence.'
$checker = "$PSScriptRoot/Check-RoomsEvidence.ps1"
$ids = ((1..4 | ForEach-Object { [guid]::NewGuid().ToString('N') }) -join ',')
$rooms = [guid]::NewGuid().ToString('N')

# Keep the number of objects constant while changing only the phone note's mesh or position.
function Get-MirrorSample([string]$Mesh, [string]$Point) {
    $row = "main|RatLab · postit (1)|$Mesh|$Point"
    $stream = [IO.MemoryStream]::new([Text.Encoding]::UTF8.GetBytes($row))
    try { (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
    finally { $stream.Dispose() }
}
$mirrorSample = Get-MirrorSample 'Plane.033' '220,182,-663'

function New-SplitTrace([string]$prefix, [int]$r, [int]$id, [bool]$mouse) {
    if ($r -eq 3) {
        "$prefix OK split geometry and collision overrides cleared on stock replay"
        return
    }
    # Opposite starting sides and measurable peer skew on both clocks.
    $initial,$first,$second = if ($r -eq 1) { 2,68.1850,99.7962 } else { 5,145.2913,169.2171 }
    foreach ($phase in 'initial','warning','first','second') {
        $half,$due,$delay = switch ($phase) {
            initial { $initial,$first,-4 }
            warning { $initial,$first,-1.5 }
            first   { ($initial+1),$first,.02 }
            second  { ($initial+2),$second,.02 }
        }
        $east = $half % 2 -eq 0
        $active = if ($east) { 200 } else { 123 }
        $ngo = $due + $delay + .01*$id
        $time = ('ngo={0:F4} due={1:F4} wall={2:F4}' -f $ngo,$due,($ngo+10+.002*$id)).Replace(',','.')
        "$prefix SPLIT_STATE phase=$phase half=$half east=$east west=$(!$east) warned=$($phase -eq 'warning') $time twins=$active/323"
        if ($half -eq $initial) { continue }
        if ($east) { "$prefix SPLIT_TOP half=$half owner=$mouse at=1245,115,-630 top=1150 settled=True" }
        else { "$prefix SPLIT_CROSS half=$half owner=$mouse from=675,0,-930 to=430,0,-930 samples=60 step=66" }
    }
    $interval = ($second-$first).ToString('F4', [Globalization.CultureInfo]::InvariantCulture)
    "$prefix SPLIT_PAIR interval=$interval serverMs=10.00 wallMs=12.00"
    "$prefix OK two observed real swaps match the server schedule and peer"
}

function New-ReorderLog([string]$role) {
    $id = [int]($role -ceq 'one')
    $p = "[Rooms17] $role r=0"
    "$p boot token=$token missing=False batch=True loopback=127.0.0.1:27841"
    "$p OK silent, local transport, isolated profile"
    "$p channel=ratlab.rooms.7.$version"
    "$p advancedChannel=$advancedChannel"
    "$p OK fresh room allows moving an empty cage"
    "$p $RatLabLayout"
    "$p OK cage check default 16"
    "$p OK task kick wire contract"
    "$p OK choice wire replaces legacy afterlife command"
    "$p OK eleven mouse jobs and eight chef styles enabled by default, tarot 14 and gambler 8"
    "$p OK current action numbers"
    "$p version=$version modules=$ids rooms=$rooms"
    for ($r=1; $r -le $matrix.Count; $r++) {
        $p = "[Rooms17] $role r=$r"
        $room = $matrix[$r-1]
        $taskCase = $fourTables -or $mode -ceq 'reorder-tasks'
        $tasks = (!$splitDiner -and ($eastLoop -or $newMap) -and $r -eq 2) -or ($taskCase -and $room) -or ($dispatch -and $r -in 2,4)
        $roles = $dispatch -and $r -in 3,4
        $request = if ($tasks -and $r -eq 5) { 11 } elseif ($room -in 7,8,9,10,12,13,14,15,16,22) { 7 } else { $room }
        $code = if ($room) { 10+$room } else { 0 }
        $layout = if ($room) { $room-6 } else { 0 }
        if ($room -eq 12) { $code = 21; $layout = 8 }
        if ($room -eq 13) { $code = 22; $layout = 9 }
        if ($room -eq 14) { $code = 23; $layout = 11 }
        if ($room -eq 15) { $code = 24; $layout = 12 }
        if ($room -eq 16) { $code = 25; $layout = 13 }
        if ($room -eq 17) { $code = 26; $layout = 15 }
        if ($room -in 18,20,21,22,23) { $code = $room + 9; $layout = @{18=17; 20=22; 21=23; 22=16; 23=24}[$room] }
        $theme = if ($room -and ($r -eq 2 -or (!$shuffled -and $room -eq 13))) { 2 } else { 1 }
        $seed = if ($room) { 101+$theme } else { -1 }
        $draw = if ($eastLoop -and $room) { 'OverflowSinkToilet' }
            elseif ($shuffled -or $newMap -or $eastLoop -or $taskCase -or ($dispatch -and $r -ne 4)) { 'natural' }
            elseif ($r -eq 1) { 'HackComputer' } elseif ($r -eq 2) { 'natural' } else { 'RingBell' }
        $owner = 1-($r%2)
        $actor = if ($owner -eq $id) { 'chef' } else { 'mouse' }
        $built = if ($room) { 2-$id } else { 0 }
        $preset = [int](!$id -and $room)
        "$p OK reorder state and extra geometry released in lobby"
        if (!$id -and ($shuffled -or $request -eq 7)) { "$p OK lobby accepted the requested map" }
        if ($eastLoop -and !$id) { "$p OK manual east layout uses the correct menu index" }
        "$p COMBO_CONFIG case=$mode roles=$(!$id -and $roles) tasks=$(!$id -and $tasks) mode=$preset request=$request"
        if ($mode -ceq 'reorder-new' -and $r -eq 2) {
            if ($id) { "$p OK late report sent once on leaving the lobby" }
            else { "$p OK late report still missing before start" }
        }
        if (!$id -and !$shuffled -and $request -eq 7) {
            if ($r -gt 1 -and $matrix[$r-2] -eq $room) { "$p FURNITURE_FIXTURE previous=$code input=0" }
            "$p FURNITURE_CONTROLLED code=$code"
        }
        if (!$id) { "$p COMBO_OFFER code=$code" }
        if ($room) { "$p OK control blocked under loading mask after map release and restored on play" }
        if ($mode -ceq 'reorder-new' -and $r -eq 3) {
            $counts = if ($id) { 'offers=0 ready=1 opens=2' } else { 'offers=2 ready=0 opens=0' }
            "$p OK one retry after the native mask"
            "$p MAP_RETRY code=$code seed=$seed $counts"
        }
        $back = if ($room -in 7,9,10,13) { 'pc=-522,110,-2085 box=-705,175,-590 tape=65,61,-2191' }
            else { 'pc=-679,110,85 box=-495,175,-1410 tape=-1265,61,191' }
        $front = if ($room -in 8,9) { '1481,63,-787/1052,113,562' } else { '1326,63,-597/781,113,740' }
        $bell = if ($room -in 16,22) { '-252,114,-242' } else { '-143,130,290' }
        if ($room -in 17,22) { $front = '1326,63,-597/1440,113,490' }
        if ($room -eq 20) { $front = '1326,63,-597/803,113,725' }
        if ($shuffled) {
            if ($room -in 12,13) { $front = '1326,63,-597/1165,113,489' }
            if ($room -eq 10) { $front = '1041,63,71/1260,113,-621' }
            if ($request -eq 7) { "$p OK furniture title and actual layout agree without consecutive repeats" }
            if ($room -in 14,15) { "$p OK shuffled corridor root and physical anchor match the draw" }
            $previous = if ($r -eq 2) { $lastCode } else { -1 }
            "$p SHUFFLED_FURNITURE request=$request code=$code layout=$layout previous=$previous tables=$front $($back.Split(' tape=')[0])"
            $lastCode = $code
        }
        "$p REORDER_CONTROL actor=$actor owner=$id bot=False built=$built"
        $extra = ''
        $cage = '0,0,0'
        $slot = 0
        if ($tasks) {
            # Five valid frames exercise both ring sites, all wine sites and both TV locations.
            $pc = if ($room -in 7,9,10,13) { '-522,110,-2085' } else { '-679,110,85' }
            $box = if ($room -in 7,9,10,13) { '-396,89,-1349' } else { '-1084,89,-651' }
            $slot,$wire,$tv,$bell,$altar,$wine,$ring = switch ($r) {
                1 { 779,'-705,175,-590','1043,61,-990','120,140,-771','-850,0,-60','1352,113,-667',$box }
                2 { 273,'-495,175,-1410','-1265,61,191','289,175,-118','-1186,45,33','-78,115,-222','0,119,723' }
                3 { 682,'-416,265,795','1043,61,-990','-396,84,-1349','-150,0,-1050','280,222,-795','0,119,723' }
                4 { 157,'-1295,231,-565','65,61,-2191','280,140,-663','1180,0,240','280,222,-795',$box }
                5 { 1460,'-416,265,795','1043,61,-990','0,115,723','960,0,-765','-78,115,-222',$box }
            }
            if ($room -in 16,22) {
                # Ordinary kitchen sites except for bottle 37, which loses support when the island turns.
                $slot,$wire,$tv,$bell,$altar,$wine,$ring = 9,'-495,175,-1410','-1265,61,191','120,140,-771',
                    '-1186,45,33','280,222,-795',$box
            }
            if ($room -eq 12) { $slot,$wire,$altar = 781,'-495,175,-1410','1180,0,240' }
            if ($dispatch) {
                $pc = '-679,110,85'
                $slot,$wire,$tv,$bell,$altar,$wine,$ring = if ($r -eq 2) {
                    546,'-495,175,-1410','1043,61,-990','120,140,-771','-150,0,-1050','280,222,-795','0,119,723'
                } else {
                    45,'-495,175,-1410','-1265,61,191','-924,38,-1184','1180,0,240','280,222,-795','0,119,723'
                }
                if (!$id) { "$p COMBO_ROW original=$($slot+16) selected=$slot altar=$($slot -band 7)" }
            }
            $back = "pc=$pc box=$wire tape=$tv"
            if ($room -eq 10) { $front = '1041,63,71/1260,113,-621' }
            $spawns = if ($room -eq 10) { '839,0,120/1270,0,-938' } elseif ($room -eq 7) { '1278,0,-799/1023,0,156' }
                elseif ($fourTables) { '1278,0,-799/408,0,630' } else { '1279,0,-738/860,0,137' }
            if ($dispatch -or $eastLoop -or $room -in 16,18,21,23) { $spawns = '1278,0,-799/1023,0,156' }
            if ($room -eq 22) { $spawns = '1278,0,-799/110,0,540' }
            if ($room -eq 20) { $spawns = '1278,0,-799/822,0,117' }
            if ($room -eq 17) {
                $front = '1326,63,-597/1440,113,490'
                $spawns = '1278,0,-799/110,0,540'
            }
            if ($r -eq 4) { $cage = if ($dispatch) { '-181,0,-1664' } else { '-1019,0,-337' } }
            $extra = " epoch=$r placement=$slot storage=$($r -eq 4) altar=$altar wine=$wine ring=$ring items=45,46 signs=$spawns"
            "$p REORDER_PICKUP id=45 at=$ring"
            if (!$roles) { "$p COMBO_ACTOR $(if ($actor -ceq 'chef') { 200 } else { 201 })/None/None/$slot" }
        }
        if ($dispatch) {
            "$p OK dispatch shell, doors and map follow the selected layout"
            foreach ($wall in 'wall_ventilation_hole (2)','wall_ventilation_hole (3)','wall (39)') {
                "$p GATE wall=$wall rays=18 threshold=$(if ($room) { 3 } else { 0 })"
            }
            "$p OK dispatch preserves the sink wall and switches the west pipe, trigger and grilles together"
            "$p OK dispatch shelves, boxes and food safety notice are active and facing correctly"
            foreach ($marker in 1..5) { "$p OK dispatch food marker $marker supported by its original shelf" }
            "$p OK dispatch item marker supported by $(if ($r -eq 2) { 'gift_enterable' } else { 'kratje (10)' })"
            if ($room) {
                "$p OK dispatch shelf admits a mouse but blocks a chef"
                foreach ($destination in 'BackOffice','Kitchen','StorageRoom') {
                    "$p OK dispatch $destination frame, facing signs and Tab opening"
                }
                "$p OK dispatch Tab names the room and fills both racks"
                $extra += ' racks=-900,35,-1160/-900,35,-1340 supply=-1109,107,-1594 boxes=-799,-3,-830/-1095,0,-833 notice=-1180,172,-1000 tab=12'
            } else {
                "$p OK kitchen wall 38 and crawlspace edge match this round"
                "$p OK kitchen wall 39 and crawlspace edge match this round"
                "$p OK original kitchen rack above the pantry route"
                "$p PANTRY_SHAPE original=2 panels=0 clear=0 walls=10 chefBlocks=0"
                $extra += ' racks=-524,35,-918/-524,35,-1098 supply=-534,107,-1534 boxes=-904,-3,-603/-420,0,-843 notice=-536,0,-937 tab=0'
            }
            "$p OK dispatch rules match the preset on this endpoint"
            if ($tasks) {
                "$p OK dispatch only redirects bell site 9"
                $extra += if ($r -eq 2) { ' phone=-1066,88,-644' } else { ' phone=306,179,-110' }
            } elseif ($roles) {
                $extra += " epoch=$r placement=0"
            }
            if ($r -eq 4) {
                "$p DISPATCH_HINT location=BackOffice card=• 敲铃|配货间 short=• 敲铃 (配货间)"
                "$p OK dispatch bell card and short list name the packing room while keeping BackOffice"
            }
        }
        if ($fourTables) {
            "$p OK kitchen wall 38 and crawlspace edge match this round"
            "$p OK kitchen wall 39 and crawlspace edge match this round"
            "$p OK original kitchen rack above the pantry route"
            "$p PANTRY_SHAPE original=2 panels=0 clear=0 walls=10 chefBlocks=0"
            "$p OK single Tab overlay on reorder, none after reset"
            if ($room) {
                "$p OK Tab fills the four moved tables and follows the vents"
                "$p OK east altar site 5 has floor and two metres of mouse clearance"
                $front = '1326,63,-597/1165,113,489'
                $tab = if ($room -eq 12) { 64 } else { 80 }
                $extra += " roundTables=798,105,743/415,105,575/1040,105,90 markers=1201,0,446/787,0,793/408,0,630/1019,0,147 tab=$tab"
            } else {
                $extra += ' roundTables=1074,105,494/1004,105,104/445,105,414 markers=824,0,776/1030,0,522/1023,0,156/424,0,470 tab=0'
            }
        }
        $cards = if ($dispatch -and $r -eq 4) { '13,12,8,7,1' } else { '3,12,8,7,1' }
        if ($eastLoop) {
            # The faucet may either share the sink's network object or own a separate one.
            $tap = if ($r -eq 2) { 82 } else { 83 }
            if ($room) {
                "$p OK east Tab uses the stock sides and draws the counter and passage"
                "$p EAST_SHAPE menu=8 north=True east=True west=True openings=4 signs=4 label=洗杯后廊"
                $cards = if ($r -eq 2) { '13,8,3,7,1' } else { '8,12,3,7,1' }
                $extra += " spawn=25,142,-375 shelf=400,35,-1600 food=377,72,-1632 basin=656,127,-1190 stool=735,106,-1222 water=658,122,-1188 book=-562,140,738 tapIds=82,$tap tab=48"
            } else {
                "$p EAST_SHAPE menu=0 north=False east=False west=True openings=0 signs=0 label=-"
                $extra += " spawn=-989,142,-392 shelf=131,35,-1798 food=108,72,-1830 basin=656,127,-1255 stool=740,106,-1042 water=658,122,-1253 book=-562,145,452 tapIds=82,$tap tab=0"
            }
        }
        if ($newMap) {
            "$p OK only the 15 multiplayer layouts are available"
            "$p OK host selection matches the requested restaurant"
            foreach ($module in 'StormCycle','MirrorHall','FloodedBistro','ClosingTime','UnfinishedDiner') {
                "$p OK Native$module root follows the selected map"
            }
            "$p OK manual Tab floor plan omits the map title"
            if ($room) {
                "$p OK manual map uses only local scenery"
                "$p OK manual index, Tab geometry and room clues match the selected map"
                $roomClue,$pieces,$tabVerts,$detail = switch ($room) {
                    18 { '-',62,0,'blood moon floating candles and lights' }
                    20 { '-',400,64,'mirrored room and folded street have no solid copies' }
                    21 { '-',2,348,'two water sheets with nothing solid' }
                    22 { '南巷',3,124,'closing time uses the open kitchen and three solid furniture groups' }
                    23 { '-',323,84,'split floor crack and solid furniture twins' }
                }
                $manualIndex = [array]::IndexOf(@(17,7,18,20,21,23), $request)
                "$p OK $detail"
                if ($room -eq 20) {
                    "$p OK mirror matches current bell, altar and phone note"
                    "$p OK full-size mirrored furniture table_round"
                    "$p OK full-size mirrored furniture stoel_thick (9)"
                }
                $extra += " manual=$manualIndex titles=0 room=$roomClue pieces=$pieces tab=$tabVerts"
                if ($room -eq 20) { $extra += " mirror=$mirrorSample" }
            } else {
                $extra += ' manual=-1 titles=0 room=- pieces=0 tab=0'
            }
            "$p OK manual scenery and Tab clear on the original restaurant"
        }
        "$p COMBO_WORLD code=$code layout=$layout theme=$theme seed=$seed goals=4 stars=4 points=0 draw=$draw cards=$cards owners=$owner,$(1-$owner) ids=200,201,44,37,12,68,47,89 cage=$cage $back bell=$bell sink=-535,23,-769 tables=$front$extra"
        if ($newMap -and $room -eq 20) {
            "$p OK one non-solid reflection per player"
            "$p OK full-size chef and mouse reflected across the ceiling"
        }
        if ($splitDiner) { New-SplitTrace $p $r $id ($actor -ceq 'mouse') }
        if ($roles) {
            "$p COMBO_ACTOR $(if ($actor -ceq 'chef') { '200/Chef/Listen' } else { '201/Scout/Listen' })/$slot"
            if (!$id) {
                "$p OK both local role frames agree with authoritative assignments"
                "$p COMBO_ROSTER rat=201/Scout/Listen/$slot chef=200/Chef/Listen/$slot"
            }
        }
        if (!$shuffled -and !$tasks -and $room -in 7,9) {
            "$p REORDER_DOOR id=44 full=True angle=-90"
            if ($actor -ceq 'chef') { "$p INPUT use=west-door owner=$id target=44 ticks=3" }
            foreach ($lane in 'West','South') {
                $start = if ($lane -ceq 'West') { '-505,0,-395' } else { '-100,0,-1165' }
                $end = if ($lane -ceq 'West') { '-770,120,-395' } else { '-100,120,-1435' }
                "$p REORDER_SETUP actor=$actor lane=$lane method=TeleportTo at=$start"
                "$p REORDER_WALK actor=$actor lane=$lane input=axis steps=81 distance=2650 peak=71 span=39 crossings=1"
                foreach ($who in 'chef','mouse') {
                    "$p REORDER_EXIT actor=$who lane=$lane owner=$($who -ceq $actor) at=$end"
                }
            }
        }
        if ($eastLoop -and $room) {
            if ($actor -ceq 'mouse') { "$p EAST_USE stage=open actor=201" }
            $level = if ($id) { '0.04200' } else { '0.03901' }
            "$p EAST_TAP stage=open sink=82 tap=$tap mouse=201 fill=$level completed=False"
            if ($actor -ceq 'mouse') { "$p EAST_USE stage=close actor=201" }
            $level = if ($id) { '0.04200' } else { '0.06732' }
            "$p EAST_TAP stage=close sink=82 tap=$tap mouse=201 fill=$level completed=False"
        }
        $action = if ($shuffled) { 'furniture inspection' } elseif ($newMap) { 'manual map inspection' } elseif ($eastLoop) { 'east inspection' } elseif ($dispatch) { 'dispatch inspection' } elseif ($taskCase) { 'task placement' } else { 'movement' }
        "$p OK $action leaves native goals and score intact"
        if ($draw -ceq 'natural') { "$p REORDER_NATURAL points=0 stars=4" }
        elseif ($eastLoop) { "$p REORDER_REVEALED goal=OverflowSinkToilet points=0 stars=4" }
        elseif ($dispatch) { "$p REORDER_REVEALED goal=RingBell points=0 stars=4" }
        else {
            if ($draw -ceq 'HackComputer') {
                $next = 'RingBell,OverflowSinkToilet'
                if ($id) { "$p REORDER_SETUP at=keyboard method=TeleportTo input=StartInteract position=-463,120,-2033" }
                "$p REORDER_ANSWER index=1 count=2 question=24+20 = ? answer=44"
                "$p REORDER_ANSWER index=2 count=2 question=3+88 = ? answer=91"
            } else {
                $next = 'HackComputer,OverflowSinkToilet'
                if ($actor -ceq 'mouse') { "$p REORDER_SETUP at=bell method=Unstuck+TeleportTo input=StartInteract" }
                "$p ANNEX room=$room rings=10 points=1 remaining=3 result=None"
            }
            "$p REORDER_NOTICE goal=$draw original=True count=1"
            "$p REORDER_POINT goal=$draw points=1 stars=3 active=$next result=None"
        }
        "$p OK reorder state and extra geometry released in lobby"
        "$p COMBO_RETURN active=False room=0 epoch=0 placement=0 goals=4"
    }
    "[Rooms17] $role r=$r OK clean exit"
}

$rejected = 0
foreach ($scenario in 'shuffled-furniture','shuffled-kitchens','reorder','reorder-all',7,8,9,10,16,22,17,18,20,21,23,'reorder-12','reorder-13','reorder-14','reorder-15',
        'reorder-18','reorder-20','reorder-21','reorder-22','reorder-23','reorder-new') {
    $mode = if ($scenario -is [int]) { 'reorder-tasks' } elseif ($scenario -eq 'shuffled-kitchens') { 'shuffled-furniture' } else { $scenario }
    $shuffled = $mode -ceq 'shuffled-furniture'
    $splitDiner = $mode -ceq 'reorder-23'
    $fourTables = $mode -cin 'reorder-12','reorder-13'
    $dispatch = $mode -ceq 'reorder-14'
    $eastLoop = $mode -ceq 'reorder-15'
    $newMap = $mode -cin 'reorder-18','reorder-20','reorder-21','reorder-22','reorder-23','reorder-new'
    $matrix = if ($mode -ceq 'reorder-12') { 12,0 } elseif ($mode -ceq 'reorder-13') { 13,0 }
        elseif ($dispatch) { 14,14,14,14,0 }
        elseif ($eastLoop) { 15,15,0 }
        elseif ($mode -ceq 'reorder-new') { 18,20,21,22,0 }
        elseif ($newMap) { $choice = [int]($mode -split '-')[1]; $choice,$choice,0 }
        elseif ($scenario -eq 'shuffled-kitchens') { 16,22,17,16,0 }
        elseif ($shuffled) { 13,15,17,15,0 } # The same variant may recur after another map.
        elseif ($mode -ceq 'reorder-tasks') { 7,8,9,10,$scenario,0 } elseif ($mode -ceq 'reorder') { 7,9,0 } else { 7,9,8,0 }
    $token = 'rooms17_'+[guid]::NewGuid().ToString('N')
    Set-Content -LiteralPath "$dir/$token-permit" -Value $mode
    if ($shuffled -or $splitDiner) { @{ token=$token; host=0; one=0 } | ConvertTo-Json | Set-Content -LiteralPath "$dir/$token-exit.json" }
    foreach ($role in 'host','one') {
        $rows = @(New-ReorderLog $role)
        $checks = @($rows -cmatch ' OK ').Count
        $rows += "[Rooms17] $role r=$($matrix.Count+1) PASS checks=$checks token=$token"
        Set-Content -LiteralPath "$dir/$token-$role.log" -Value $rows
    }
    # The fourth round was room 7. The random pool excludes that entire map, including both kitchen variants.
    if ($scenario -in 7,8,9,10,16,22) {
        try { & $checker -Destination $dir -Token $token -PluginVersion $version }
        catch {
            if ($_.Exception.Message -cne 'Random overhaul must draw a different map after room 7.') { throw }
            $rejected++
            continue
        }
        throw "Accepted repeated furniture layout $scenario."
    }
    & $checker -Destination $dir -Token $token -PluginVersion $version
    $original = Get-Content -LiteralPath "$dir/$token-one.log" -Raw
    if ($shuffled -or $newMap -or $fourTables -or $dispatch -or $eastLoop -or $mode -ceq 'reorder-tasks') {
        $hostLog = Get-Content -LiteralPath "$dir/$token-host.log" -Raw
        if ($fourTables -or $dispatch -or $eastLoop) {
            # Changing tessellation on both peers is valid. A one-sided change is not.
            $alternate = $original -creplace ' tab=[1-9]\d*', ' tab=96'
            Set-Content -LiteralPath "$dir/$token-one.log" -Value $alternate
            try {
                & $checker -Destination $dir -Token $token -PluginVersion $version
                throw "Accepted mismatched Tab meshes for $mode."
            } catch {
                if ($_.Exception.Message -cne 'Worlds differ in round 1.') { throw }
                $rejected++
            }
            Set-Content -LiteralPath "$dir/$token-host.log" -Value ($hostLog -creplace ' tab=[1-9]\d*', ' tab=96')
            & $checker -Destination $dir -Token $token -PluginVersion $version
            Set-Content -LiteralPath "$dir/$token-host.log" -Value $hostLog
            Set-Content -LiteralPath "$dir/$token-one.log" -Value $original
        }
        # Alter both worlds together. Equality between peers must not rescue an impossible placement.
        $mutations = @(
            @('placement=779 storage=False','placement=779 storage=True'),
            @('cage=-1019,0,-337','cage=-181,0,-1664'),
            @('epoch=5 ','epoch=4 '),
            @('request=11','request=10'),
            @('1041,63,71','1481,63,-787'),
            @('839,0,120','1278,0,-799'),
            @('altar=-850,0,-60','altar=-350,0,-1940'),
            @('bell=-396,84,-1349','bell=-1084,84,-651'),
            @('box=-1295,231,-565','box=95,231,-1435'),
            @('tape=65,61,-2191','tape=-1265,61,191'),
            @('wine=-78,115,-222','wine=1352,113,-667'),
            @('ring=-396,89,-1349','ring=-1084,89,-651'),
            @('items=45,46','items=45,44'),
            @('at=0,119,723','at=-396,89,-1349'),
            @('/None/None/157','/None/None/158')
        )
        if ($scenario -eq 'shuffled-kitchens') {
            $mutations = @(
                @('r=2 COMBO_OFFER code=31','r=2 COMBO_OFFER code=25'),
                @('code=31 layout=16','code=31 layout=13'),
                @('code=25 layout=13','code=25 layout=16'),
                @('bell=-252,114,-242','bell=-143,130,290'),
                @('r=3 COMBO_OFFER code=26','r=3 COMBO_OFFER code=25')
            )
        } elseif ($shuffled) {
            $mutations = @(
                @('r=2 COMBO_OFFER code=24','r=2 COMBO_OFFER code=22'),
                @('previous=22','previous=-1'),
                @('r=4 SHUFFLED_FURNITURE request=7','r=4 SHUFFLED_FURNITURE request=14'),
                @('code=22 layout=9','code=22 layout=8'),
                @('1165,113,489','781,113,740'),
                @('r=4 COMBO_OFFER code=24','r=4 COMBO_OFFER code=26'),
                @('shuffled corridor root and physical anchor','skipped corridor root and physical anchor'),
                @('r=1 SHUFFLED_FURNITURE','r=1 FURNITURE_CONTROLLED')
            )
        }
        if ($fourTables) {
            $tab = if ($matrix[0] -eq 12) { 64 } else { 80 }
            $pc = if ($matrix[0] -eq 12) { '-679,110,85' } else { '-522,110,-2085' }
            $mutations = @(
                @('request=7','request=11'),
                @("layout=$($matrix[0]-4)",'layout=5'),
                @('1165,113,489','781,113,740'),
                @('415,105,575','1004,105,104'),
                @('445,105,414','1040,105,90'),
                @('1201,0,446','824,0,776'),
                @('408,0,630','1023,0,156'),
                @('1019,0,147','424,0,470'),
                @('original=2 panels=0 clear=0 walls=10','original=0 panels=10 clear=4 walls=6'),
                @("tab=$tab",'tab=0'),
                @('tab=0',"tab=$tab"),
                @('Tab fills the four moved tables','Tab skipped tables'),
                @('east altar site 5','east altar site 4'),
                @('wine=1352,113,-667','wine=280,222,-795'),
                @("pc=$pc",'pc=0,110,0')
            )
        }
        if ($dispatch) {
            $mutations = @(
                @('request=7','request=11'),
                @('COMBO_OFFER code=23','COMBO_OFFER code=22'),
                @('code=23 layout=11','code=23 layout=10'),
                @('r=2 COMBO_CONFIG case=reorder-14 roles=False tasks=True','r=2 COMBO_CONFIG case=reorder-14 roles=True tasks=True'),
                @('roles=True tasks=False','roles=False tasks=False'),
                @('roles=True tasks=True','roles=False tasks=True'),
                @('epoch=3 placement=0','epoch=2 placement=0'),
                @('201/Scout/Listen/0','201/None/None/0'),
                @('200/Chef/Listen/45','200/Chef/Listen/0'),
                @('r=4 COMBO_ROW original=61','r=4 COMBO_ROW original=60'),
                @('draw=RingBell','draw=natural'),
                @('cards=13,12,8,7,1','cards=3,12,8,7,1'),
                @('DISPATCH_HINT location=BackOffice','DISPATCH_HINT location=Kitchen'),
                @('敲铃|配货间','敲铃|办公室'),
                @('敲铃 (配货间)','敲铃 (办公室)'),
                @('bell=-924,38,-1184','bell=-1084,84,-651'),
                @('bell=-143,130,290','bell=-924,38,-1184'),
                @('phone=-1066,88,-644','phone=-924,38,-1184'),
                @('ring=0,119,723','ring=-924,38,-1184'),
                @('keeping BackOffice','keeping Kitchen'),
                @('GATE wall=wall (39) rays=18 threshold=3','GATE wall=wall (39) rays=18 threshold=0'),
                @('GATE wall=wall_ventilation_hole (3) rays=18 threshold=0','GATE wall=wall_ventilation_hole (3) rays=18 threshold=3'),
                @('dispatch BackOffice frame','dispatch Kitchen frame'),
                @('dispatch food marker 4','dispatch food marker 9'),
                @('gift_enterable','kratje (10)'),
                @('blocks a chef','admits a chef'),
                @('racks=-900,35,-1160','racks=-524,35,-918'),
                @('racks=-524,35,-918','racks=-900,35,-1160'),
                @('supply=-1109,107,-1594','supply=-534,107,-1534'),
                @('notice=-536,0,-937','notice=-1180,172,-1000'),
                @('boxes=-799,-3,-830','boxes=-904,-3,-603'),
                @('tab=12','tab=0'),
                @('tab=0','tab=12'),
                @('dispatch Tab names the room','dispatch Tab is blank'),
                @('original=2 panels=0','original=0 panels=10')
            )
        }
        if ($eastLoop) {
            $mutations = @(
                @('request=7','request=11'),
                @('COMBO_OFFER code=24','COMBO_OFFER code=23'),
                @('code=24 layout=12','code=24 layout=11'),
                @('manual east layout uses the correct menu index','manual east menu was not checked'),
                @('menu=8','menu=16'),
                @('menu=0 north=False','menu=8 north=False'),
                @('north=True','north=False'),
                @('east=True','east=False'),
                @('west=True','west=False'),
                @('openings=4','openings=3'),
                @('signs=4 label=洗杯后廊','signs=3 label=洗杯后廊'),
                @('label=洗杯后廊','label=三门配货间'),
                @('openings=0 signs=0','openings=0 signs=4'),
                @('r=2 COMBO_CONFIG case=reorder-15 roles=False tasks=True','r=2 COMBO_CONFIG case=reorder-15 roles=False tasks=False'),
                @('roles=False tasks=False','roles=True tasks=False'),
                @('theme=2 seed=103','theme=1 seed=102'),
                @('owners=1,0','owners=0,1'),
                @('placement=273','placement=266'),
                @('altar=-1186,45,33','altar=-15,45,-2033'),
                @('pc=-679,110,85','pc=-522,110,-2085'),
                @('spawn=25,142,-375','spawn=-989,142,-392'),
                @('spawn=-989,142,-392','spawn=25,142,-375'),
                @('shelf=400,35,-1600','shelf=131,35,-1798'),
                @('food=377,72,-1632','food=108,72,-1830'),
                @('basin=656,127,-1190','basin=656,127,-1255'),
                @('stool=740,106,-1042','stool=735,106,-1222'),
                @('water=658,122,-1188','water=658,122,-1253'),
                @('book=-562,140,738','book=-562,145,452'),
                @('tab=48','tab=0'),
                @('tab=0','tab=48'),
                @('east Tab uses the stock sides','east Tab missed the side walls'),
                @('tapIds=82,83 tab=0','tapIds=82,89 tab=0'),
                @('tapIds=82,82','tapIds=82,83'),
                @('draw=OverflowSinkToilet','draw=natural'),
                @('cards=8,12,3,7,1','cards=3,12,8,7,1'),
                @('EAST_USE stage=open actor=201','EAST_USE stage=open actor=200'),
                @('EAST_USE stage=close','EAST_USE stage=open'),
                @('EAST_TAP stage=open','EAST_TAP stage=close'),
                @('sink=82 tap=83','sink=83 tap=82'),
                @('mouse=201 fill=','mouse=200 fill='),
                @('fill=0.03901','fill=0'),
                @('fill=0.06732','fill=0.01'),
                @('fill=0.06732','fill=1.0'),
                @('completed=False','completed=True'),
                @('REORDER_REVEALED goal=OverflowSinkToilet points=0','REORDER_REVEALED goal=OverflowSinkToilet points=1'),
                @('r=3 REORDER_NATURAL','r=3 EAST_TAP stage=open')
            )
        }
        if ($newMap) {
            if ($mode -cin 'reorder-20','reorder-new') {
                $mirrorRound = if ($mode -ceq 'reorder-new') { 2 } else { 1 }
                foreach ($other in (Get-MirrorSample 'Plane.033' '221,197,-107'), (Get-MirrorSample 'Quad' '220,182,-663')) {
                    Set-Content -LiteralPath "$dir/$token-one.log" -Value $original.Replace($mirrorSample,$other)
                    try {
                        & $checker -Destination $dir -Token $token -PluginVersion $version
                        throw "Accepted different mirror geometry with identical counts in $mode."
                    } catch {
                        if ($_.Exception.Message -cne "Worlds differ in round $mirrorRound.") { throw }
                        $rejected++
                    }
                }
                Set-Content -LiteralPath "$dir/$token-one.log" -Value $original
            }
            if ($mode -ceq 'reorder-20') {
                # Alternate outline/fill vertex counts must also pass on Mirror Hall.
                Set-Content -LiteralPath "$dir/$token-host.log" -Value $hostLog.Replace('tab=64','tab=256')
                Set-Content -LiteralPath "$dir/$token-one.log" -Value $original.Replace('tab=64','tab=256')
                & $checker -Destination $dir -Token $token -PluginVersion $version
                Set-Content -LiteralPath "$dir/$token-host.log" -Value $hostLog
                Set-Content -LiteralPath "$dir/$token-one.log" -Value $original
            }
            if ($mode -ceq 'reorder-21') {
                # Alternate shoreline/fill vertex count must also pass on Sinking Bistro.
                Set-Content -LiteralPath "$dir/$token-host.log" -Value $hostLog.Replace('tab=348','tab=120')
                Set-Content -LiteralPath "$dir/$token-one.log" -Value $original.Replace('tab=348','tab=120')
                & $checker -Destination $dir -Token $token -PluginVersion $version
                Set-Content -LiteralPath "$dir/$token-host.log" -Value $hostLog
                Set-Content -LiteralPath "$dir/$token-one.log" -Value $original
            }
            if ($mode -ceq 'reorder-22') {
                # English South Alley room clue and alternate vertex counts must both pass on Closing Time.
                Set-Content -LiteralPath "$dir/$token-host.log" -Value $hostLog.Replace('room=南巷','room=South_Alley').Replace('tab=124','tab=396')
                Set-Content -LiteralPath "$dir/$token-one.log" -Value $original.Replace('room=南巷','room=South_Alley').Replace('tab=124','tab=396')
                & $checker -Destination $dir -Token $token -PluginVersion $version
                Set-Content -LiteralPath "$dir/$token-host.log" -Value $hostLog
                Set-Content -LiteralPath "$dir/$token-one.log" -Value $original
            }
            $first = $matrix[0]
            $firstCode = $first + 9
            $firstLayout = @{18=17; 20=22; 21=23; 22=16; 23=24}[$first]
            $firstTab = @{18=0; 20=64; 21=348; 22=124; 23=84}[$first]
            $firstRoom = if ($first -eq 22) { '南巷' } else { '-' }
            $firstManual = @{18=2; 20=3; 21=4; 22=1; 23=5}[$first]
            $firstRequest = if ($first -eq 22) { 7 } else { $first }
            $mutations = @(
                @("request=$firstRequest",'request=11'),
                @("COMBO_OFFER code=$firstCode",'COMBO_OFFER code=25'),
                @("r=1 COMBO_OFFER code=$firstCode","r=1 COMBO_OFFER code=$firstCode`n[Rooms17] host r=1 COMBO_OFFER code=19"),
                @("code=$firstCode layout=$firstLayout","code=$firstCode layout=14"),
                @("code=$firstCode layout=",'code=25 layout='),
                @("manual=$firstManual titles=0","manual=0 titles=0"),
                @("manual=$firstManual titles=0","manual=$firstManual titles=1"),
                @("manual=$firstManual titles=0 room=$firstRoom","manual=$firstManual titles=0 room=错"),
                @(' pieces=',' pieces=9'),
                @('manual=-1 titles=0 room=- pieces=0 tab=0','manual=1 titles=0 room=南巷 pieces=3 tab=124'),
                @('manual=-1 titles=0 room=- pieces=0 tab=0','manual=-1 titles=1 room=- pieces=0 tab=0'),
                @('OK manual Tab floor plan omits the map title','OK manual Tab floor plan leaked a title'),
                @('OK manual index, Tab geometry and room clues match the selected map','OK manual index skipped Tab geometry'),
                @('code=0 layout=0','code=31 layout=16'),
                @('only the 15 multiplayer layouts','only the 10 multiplayer layouts'),
                @('root follows the selected map','root missing'),
                @('manual map uses only local scenery','unexpected network object'),
                @('theme=2 seed=103','theme=1 seed=102'),
                @('COMBO_RETURN active=False','COMBO_RETURN active=True'),
                @("tasks=$(!$splitDiner)","tasks=$splitDiner"),
                @('draw=natural','draw=RingBell')
            )
            if ($first -eq 18) {
                $mutations += ,@('pieces=62 tab=0','pieces=62 tab=12')
            } else {
                $mutations += ,@("tab=$firstTab",'tab=0')
            }
            if ($mode -ceq 'reorder-18') {
                $mutations += @(
                    @("manual=$firstManual titles=0 room=-","manual=$firstManual titles=0 room=血月烛海"),
                    @("manual=$firstManual titles=0 room=-","manual=$firstManual titles=0 room=Blood_Moon"),
                    @("manual=$firstManual titles=0 room=-","manual=$firstManual titles=0 room=南巷")
                )
            }
            if ($mode -cin 'reorder-20','reorder-new') {
                $mutations += @(
                    @('pieces=400 tab=64','pieces=399 tab=64'),
                    @(" mirror=$mirrorSample",''),
                    @('mirror matches current bell, altar and phone note','mirror has stale task positions'),
                    @('mirrored room and folded street have no solid copies','mirrored ceiling has no solid copies'),
                    @('full-size mirrored furniture table_round','half-size mirrored furniture table_round'),
                    @('full-size mirrored furniture stoel_thick (9)','full-size mirrored furniture stoel_thick (8)'),
                    @('one non-solid reflection per player','solid reflections'),
                    @('full-size chef and mouse reflected across the ceiling','half-size chef and mouse reflected across the ceiling')
                )
            }
            if ($mode -ceq 'reorder-20') {
                $mutations += @(
                    @("manual=$firstManual titles=0 room=-","manual=$firstManual titles=0 room=盗梦镜厅"),
                    @("manual=$firstManual titles=0 room=-","manual=$firstManual titles=0 room=Mirror_Hall"),
                    @('803,113,725','781,113,740'),
                    @('822,0,117','1023,0,156')
                )
            }
            if ($mode -cin 'reorder-21','reorder-new') {
                $mutations += @(
                    @('two water sheets with nothing solid','two water sheets over one hidden rat deck'),
                    @('pieces=2 tab=348','pieces=3 tab=348')
                )
            }
            if ($mode -ceq 'reorder-21') {
                $mutations += @(
                    @("manual=$firstManual titles=0 room=-","manual=$firstManual titles=0 room=沉船餐厅"),
                    @("manual=$firstManual titles=0 room=-","manual=$firstManual titles=0 room=Sinking_Bistro")
                )
            }
            if ($mode -ceq 'reorder-22') {
                $mutations += @(
                    @('request=7','request=22'),
                    @('FURNITURE_CONTROLLED code=31','FURNITURE_CONTROLLED code=25'),
                    @('FURNITURE_FIXTURE previous=31','FURNITURE_FIXTURE previous=25'),
                    @('1440,113,490','1440,113,500'),
                    @('110,0,540','1256,0,740'),
                    @("manual=$firstManual titles=0 room=南巷","manual=$firstManual titles=0 room=打烊搬家"),
                    @("manual=$firstManual titles=0 room=南巷","manual=$firstManual titles=0 room=Closing_Time"),
                    @("manual=$firstManual titles=0 room=南巷","manual=$firstManual titles=0 room=开放厨房"),
                    @("manual=$firstManual titles=0 room=南巷","manual=$firstManual titles=0 room=Open_Kitchen"),
                    @("manual=$firstManual titles=0 room=南巷","manual=$firstManual titles=0 room=-")
                )
            }
            if ($splitDiner) {
                $mutations += @(
                    @('split floor crack and solid furniture twins','missing crack'),
                    @('phase=first half=3 east=False west=True','phase=first half=3 east=True west=False'),
                    @('warned=True','warned=False'),
                    @('twins=200/323','twins=0/323'),
                    @('due=68.1850','due=66.1850'),
                    @('interval=31.6112','interval=32.5000'),
                    @('serverMs=10.00','serverMs=0.00'),
                    @('wallMs=12.00','wallMs=270.00'),
                    @('SPLIT_TOP half=4','SPLIT_TOP half=3'),
                    @('top=1150 settled=True','top=1150 settled=False'),
                    @('at=1245,115,-630','at=1245,0,-630'),
                    @('to=430,0,-930','to=630,0,-930'),
                    @('samples=60 step=66','samples=7 step=66'),
                    @('samples=60 step=66','samples=60 step=610'),
                    @('split geometry and collision overrides cleared','collision overrides remain')
                )
            }
            if ($mode -ceq 'reorder-new') {
                $mutations += @(
                    @('still missing before start','already accepted before start'),
                    @('sent once on leaving the lobby','not sent on leaving the lobby'),
                    @('MAP_RETRY code=30 seed=102','MAP_RETRY code=30 seed=104'),
                    @('offers=2 ready=0 opens=0','offers=1 ready=0 opens=0'),
                    @('offers=2 ready=0 opens=0','offers=3 ready=0 opens=0'),
                    @('offers=0 ready=1 opens=2','offers=0 ready=2 opens=2'),
                    @('offers=0 ready=1 opens=2','offers=0 ready=1 opens=1'),
                    @('one retry after the native mask','retry on another connection'),
                    @('r=4 COMBO_OFFER code=31','r=4 COMBO_OFFER code=30'),
                    @('r=4 COMBO_WORLD code=31 layout=16','r=4 COMBO_WORLD code=31 layout=17')
                )
            }
        }
        if ($scenario -eq 17) {
            $mutations += @(
                @('r=5 COMBO_OFFER code=26','r=5 COMBO_OFFER code=27'),
                @('r=5 COMBO_OFFER code=26','r=5 COMBO_OFFER code=28'),
                @('r=5 COMBO_OFFER code=26','r=5 COMBO_OFFER code=29'),
                @('r=5 COMBO_OFFER code=26','r=5 COMBO_OFFER code=30'),
                @('r=5 COMBO_OFFER code=26','r=5 COMBO_OFFER code=31'),
                @('code=26 layout=15','code=26 layout=14'),
                @('code=26 layout=15','code=25 layout=13'),
                @('request=11','request=17'),
                @('1440,113,490','781,113,740'),
                @('110,0,540','1023,0,156')
            )
        }
        $mutations += ,@($advancedChannel,'ratlab.advanced.v53')
        foreach ($mutation in $mutations) {
            $brokenHost = $hostLog.Replace($mutation[0],$mutation[1])
            $brokenGuest = $original.Replace($mutation[0],$mutation[1])
            if ($brokenHost -ceq $hostLog -and $brokenGuest -ceq $original) { throw "No mutation for $($mutation[0])." }
            Set-Content -LiteralPath "$dir/$token-host.log" -Value $brokenHost
            Set-Content -LiteralPath "$dir/$token-one.log" -Value $brokenGuest
            try { & $checker -Destination $dir -Token $token -PluginVersion $version }
            catch { $rejected++; continue }
            throw "Accepted invalid shared placement $($mutation[1])"
        }
        # Keep both actors and the altar coordinates consistent even in the rejected plans.
        if ($scenario -eq 17 -or $mode -ceq 'reorder-22') {
            $valid = if ($scenario -eq 17) { 1460 } else { 9 }
            foreach ($altar in 5,6) {
                $slot = ($valid -band (-bnot 7)) + $altar
                $point = if ($altar -eq 5) { '1180,0,240' } else { '685,0,-365' }
                foreach ($role in 'host','one') {
                    $log = if ($role -eq 'host') { $hostLog } else { $original }
                    $bad = $log.Replace("/None/None/$valid","/None/None/$slot") -creplace
                        "placement=$valid storage=False altar=\S+", "placement=$slot storage=False altar=$point"
                    Set-Content -LiteralPath "$dir/$token-$role.log" -Value $bad
                }
                try { & $checker -Destination $dir -Token $token -PluginVersion $version }
                catch {
                    if ($_.Exception.Message -cne 'East ramp blocks altar sites 5 and 6.') { throw }
                    $rejected++
                    continue
                }
                throw "Accepted blocked altar $altar."
            }
        }
        if ($shuffled -or $fourTables -or $dispatch -or $eastLoop -or ($newMap -and $mode -cne 'reorder-22')) {
            Set-Content -LiteralPath "$dir/$token-host.log" -Value $hostLog
            Set-Content -LiteralPath "$dir/$token-one.log" -Value $original
            continue
        }
        # Keep both frames, player records and physical items consistent with a forbidden plan.
        $site = if ($mode -ceq 'reorder-22') { 37 } else { 38 }
        foreach ($role in 'host','one') {
            $log = if ($role -eq 'host') { $hostLog } else { $original }
            $badWine = if ($site -eq 37) {
                $log.Replace('placement=9 storage=False altar=-1186,45,33 wine=280,222,-795',
                    'placement=265 storage=False altar=-1186,45,33 wine=-78,115,-222').Replace('/None/None/9','/None/None/265')
            } else {
                $log.Replace('placement=157 ','placement=925 ').Replace('/None/None/157','/None/None/925').
                    Replace('tape=65,61,-2191 bell=280,140,-663','tape=1043,61,-990 bell=280,140,-663').
                    Replace('altar=1180,0,240 wine=280,222,-795','altar=1180,0,240 wine=1352,113,-667')
            }
            Set-Content -LiteralPath "$dir/$token-$role.log" -Value $badWine
        }
        try {
            & $checker -Destination $dir -Token $token -PluginVersion $version
            throw "Accepted a task plan using unavailable site $site."
        } catch {
            $expected = if ($site -eq 37) { 'Turned kitchen island cannot support site 37.' } else { 'Moved long table cannot support site 38.' }
            if ($_.Exception.Message -cne $expected) { throw }
            $rejected++
        }
        Set-Content -LiteralPath "$dir/$token-host.log" -Value $hostLog
        Set-Content -LiteralPath "$dir/$token-one.log" -Value $original
        continue
    }
    foreach ($errorPattern in @('code=17 layout=1','goal=HackComputer points=1','actor=mouse lane=West input=axis',
            'owner=False at=-100','answer=91','REORDER_DOOR id=44','draw=natural','cards=3,12,8,7,1',
            'REORDER_CONTROL actor=chef','REORDER_NATURAL','COMBO_RETURN','REORDER_NOTICE','at=keyboard',
            'REORDER_ANSWER index=1','goal=RingBell points=1','rings=10','at=bell method=Unstuck',
            'pc=-522','box=-495','tape=65','1326,63,-597','active=HackComputer')) {
        $broken = $original.Replace($errorPattern,'broken')
        if ($broken -ceq $original) { throw "No mutation for $errorPattern." }
        Set-Content -LiteralPath "$dir/$token-one.log" -Value $broken
        try { & $checker -Destination $dir -Token $token -PluginVersion $version }
        catch { $rejected++; continue }
        throw "Accepted bad record $errorPattern"
    }
    Set-Content -LiteralPath "$dir/$token-one.log" -Value $original
}
Write-Host "PASS synthetic reorder checks, rejected $rejected mutations."
