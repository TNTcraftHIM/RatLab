#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
$version = Get-RatLabVersion
$dir = (New-Item -ItemType Directory -Path (Join-Path $Destination ('synthetic-reorder-'+[guid]::NewGuid().ToString('N')))).FullName
Set-Content -LiteralPath "$dir/SYNTHETIC.txt" -Value 'Synthetic restaurant log tests. No gameplay or live evidence.'
$checker = "$PSScriptRoot/Check-RoomsEvidence.ps1"
$ids = ((1..5 | ForEach-Object { [guid]::NewGuid().ToString('N') }) -join ',')
$rooms = [guid]::NewGuid().ToString('N')

function New-ReorderLog([string]$role) {
    $id = [int]($role -ceq 'one')
    $p = "[Rooms17] $role r=0"
    "$p boot token=$token missing=False batch=True loopback=127.0.0.1:27841"
    "$p OK silent, local transport, isolated profile"
    "$p channel=ratlab.rooms.7.$version"
    "$p advancedChannel=ratlab.advanced.v42"
    "$p OK ten mouse jobs and seven chef styles enabled by default"
    "$p version=$version modules=$ids rooms=$rooms"
    for ($r=1; $r -le $matrix.Count; $r++) {
        $p = "[Rooms17] $role r=$r"
        $room = $matrix[$r-1]
        $taskCase = $fourTables -or $mode -ceq 'reorder-tasks'
        $tasks = $taskCase -and $room
        $request = if ($tasks -and $r -eq 5) { 11 } else { $room }
        $code = if ($room) { 10+$room } else { 0 }
        $layout = if ($room) { $room-6 } else { 0 }
        if ($room -eq 12) { $code = 21; $layout = 8 }
        if ($room -eq 13) { $code = 22; $layout = 9 }
        $theme = if ($room -and ($r -eq 2 -or $room -eq 13)) { 2 } else { 1 }
        $seed = if ($room) { 101+$theme } else { -1 }
        $draw = if ($taskCase) { 'natural' } elseif ($r -eq 1) { 'HackComputer' } elseif ($r -eq 2) { 'natural' } else { 'RingBell' }
        $owner = 1-($r%2)
        $actor = if ($owner -eq $id) { 'chef' } else { 'mouse' }
        $built = if ($room) { 2-$id } else { 0 }
        $preset = if ($id) { 3 } else { [int][bool]$room }
        "$p OK reorder state and extra geometry released in lobby"
        "$p COMBO_CONFIG case=$mode roles=False tasks=$(!$id -and $tasks) mode=$preset request=$request"
        if (!$id) { "$p COMBO_OFFER code=$code" }
        if ($room) { "$p OK control blocked under loading mask after map release and restored on play" }
        "$p REORDER_CONTROL actor=$actor owner=$id bot=False built=$built"
        $back = if ($room -in 7,9) { 'pc=-522,110,-2085 box=-705,175,-590 tape=65,61,-2191' }
            else { 'pc=-679,110,85 box=-495,175,-1410 tape=-1265,61,191' }
        $front = if ($room -in 8,9) { '1481,63,-787/1052,113,562' } else { '1326,63,-597/781,113,740' }
        $bell = '-143,130,290'
        $extra = ''
        $cage = '0,0,0'
        if ($tasks) {
            # Five valid frames exercise both ring sites, all wine sites and both TV locations.
            $pc = if ($room -in 8,12) { '-679,110,85' } else { '-522,110,-2085' }
            $box = if ($room -in 8,12) { '-1084,89,-651' } else { '-396,89,-1349' }
            $slot,$wire,$tv,$bell,$altar,$wine,$ring = switch ($r) {
                1 { 779,'-705,175,-590','1043,61,-990','120,140,-771','-850,0,-60','1352,113,-667',$box }
                2 { 273,'-495,175,-1410','-1265,61,191','289,175,-118','-1186,45,33','-78,115,-222','0,119,723' }
                3 { 682,'-416,265,795','1043,61,-990','-396,84,-1349','-150,0,-1050','280,222,-795','0,119,723' }
                4 { 157,'-1295,231,-565','65,61,-2191','280,140,-663','1180,0,240','280,222,-795',$box }
                5 { 1462,'-416,265,795','1043,61,-990','0,115,723','685,0,-365','-78,115,-222',$box }
            }
            if ($room -eq 12) { $slot,$wire,$altar = 781,'-495,175,-1410','1180,0,240' }
            $back = "pc=$pc box=$wire tape=$tv"
            if ($room -eq 10) { $front = '1041,63,71/1260,113,-621' }
            $spawns = if ($room -eq 10) { '839,0,120/1270,0,-938' } elseif ($room -eq 7) { '1278,0,-799/1023,0,156' }
                elseif ($fourTables) { '1278,0,-799/408,0,630' } else { '1279,0,-738/860,0,137' }
            if ($r -eq 4) { $cage = '-1019,0,-337' }
            $extra = " epoch=$r placement=$slot storage=$($r -eq 4) altar=$altar wine=$wine ring=$ring items=45,46 signs=$spawns"
            "$p REORDER_PICKUP id=45 at=$ring"
            "$p COMBO_ACTOR $(if ($actor -ceq 'chef') { 200 } else { 201 })/None/None/$slot"
        }
        if ($fourTables) {
            "$p OK kitchen wall 38 and crawlspace edge match this round"
            "$p OK kitchen wall 39 and crawlspace edge match this round"
            "$p OK original kitchen rack above the pantry route"
            "$p PANTRY_SHAPE original=2 panels=0 clear=0 walls=10 chefBlocks=0"
            "$p OK single Tab overlay on reorder, none after reset"
            if ($room) {
                "$p OK Tab outlines real tables and connects the moved vents"
                "$p OK east altar site 5 has floor and two metres of mouse clearance"
                $front = '1326,63,-597/1165,113,489'
                $tab = if ($room -eq 12) { 272 } else { 288 }
                $extra += " roundTables=798,105,743/415,105,575/1040,105,90 markers=1201,0,446/787,0,793/408,0,630/1019,0,147 tab=$tab"
            } else {
                $extra += ' roundTables=1074,105,494/1004,105,104/445,105,414 markers=824,0,776/1030,0,522/1023,0,156/424,0,470 tab=0'
            }
        }
        "$p COMBO_WORLD code=$code layout=$layout theme=$theme seed=$seed goals=4 stars=4 points=0 draw=$draw cards=3,12,8,7,1 owners=$owner,$(1-$owner) ids=200,201,44,37,12,68,47,89 cage=$cage $back bell=$bell sink=-535,23,-769 tables=$front$extra"
        if (!$tasks -and $room -in 7,9) {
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
        $action = if ($taskCase) { 'task placement' } else { 'movement' }
        "$p OK $action leaves native goals and score intact"
        if ($draw -ceq 'natural') { "$p REORDER_NATURAL points=0 stars=4" }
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
foreach ($scenario in 'reorder','reorder-all',7,8,9,10,'reorder-12','reorder-13') {
    $mode = if ($scenario -is [int]) { 'reorder-tasks' } else { $scenario }
    $fourTables = $mode -cin 'reorder-12','reorder-13'
    $matrix = if ($mode -ceq 'reorder-12') { 12,0 } elseif ($mode -ceq 'reorder-13') { 13,0 }
        elseif ($mode -ceq 'reorder-tasks') { 7,8,9,10,$scenario,0 } elseif ($mode -ceq 'reorder') { 7,7,0 } else { 7,9,8,0 }
    $token = 'rooms17_'+[guid]::NewGuid().ToString('N')
    Set-Content -LiteralPath "$dir/$token-permit" -Value $mode
    foreach ($role in 'host','one') {
        $rows = @(New-ReorderLog $role)
        $checks = @($rows -cmatch ' OK ').Count
        $rows += "[Rooms17] $role r=$($matrix.Count+1) PASS checks=$checks token=$token"
        Set-Content -LiteralPath "$dir/$token-$role.log" -Value $rows
    }
    & $checker -Destination $dir -Token $token -PluginVersion $version
    $original = Get-Content -LiteralPath "$dir/$token-one.log" -Raw
    if ($fourTables -or $mode -ceq 'reorder-tasks') {
        if (!$fourTables -and $scenario -ne 10) { continue }
        $hostLog = Get-Content -LiteralPath "$dir/$token-host.log" -Raw
        # Alter both worlds together. Equality between peers must not rescue an impossible placement.
        $mutations = @(
            @('placement=779 storage=False','placement=779 storage=True'),
            @('cage=-1019,0,-337','cage=-181,0,-1664'),
            @('epoch=5 ','epoch=4 '),
            @('request=11','request=10'),
            @('r=5 COMBO_OFFER code=20','r=5 COMBO_OFFER code=16'),
            @('r=5 COMBO_OFFER code=20','r=5 COMBO_OFFER code=21'),
            @('r=5 COMBO_OFFER code=20','r=5 COMBO_OFFER code=22'),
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
        if ($fourTables) {
            $tab = if ($matrix[0] -eq 12) { 272 } else { 288 }
            $pc = if ($matrix[0] -eq 12) { '-679,110,85' } else { '-522,110,-2085' }
            $mutations = @(
                @("request=$($matrix[0])",'request=11'),
                @("layout=$($matrix[0]-4)",'layout=5'),
                @('1165,113,489','781,113,740'),
                @('415,105,575','1004,105,104'),
                @('445,105,414','1040,105,90'),
                @('1201,0,446','824,0,776'),
                @('408,0,630','1023,0,156'),
                @('1019,0,147','424,0,470'),
                @('original=2 panels=0 clear=0 walls=10','original=0 panels=10 clear=4 walls=6'),
                @("tab=$tab",'tab=192'),
                @('tab=0','tab=272'),
                @('east altar site 5','east altar site 4'),
                @('wine=1352,113,-667','wine=280,222,-795'),
                @("pc=$pc",'pc=0,110,0')
            )
        }
        foreach ($mutation in $mutations) {
            $brokenHost = $hostLog.Replace($mutation[0],$mutation[1])
            if ($brokenHost -ceq $hostLog) { throw "No mutation for $($mutation[0])." }
            Set-Content -LiteralPath "$dir/$token-host.log" -Value $brokenHost
            Set-Content -LiteralPath "$dir/$token-one.log" -Value $original.Replace($mutation[0],$mutation[1])
            try { & $checker -Destination $dir -Token $token -PluginVersion $version }
            catch { $rejected++; continue }
            throw "Accepted invalid shared placement $($mutation[1])"
        }
        if ($fourTables) {
            Set-Content -LiteralPath "$dir/$token-host.log" -Value $hostLog
            Set-Content -LiteralPath "$dir/$token-one.log" -Value $original
            continue
        }
        # Keep the frame consistent with both actors, but use a real site-38 plan on the central table.
        foreach ($role in 'host','one') {
            $log = if ($role -eq 'host') { $hostLog } else { $original }
            $badWine = $log.Replace('placement=157 ','placement=925 ').Replace('/None/None/157','/None/None/925')
            Set-Content -LiteralPath "$dir/$token-$role.log" -Value $badWine
        }
        try {
            & $checker -Destination $dir -Token $token -PluginVersion $version
            throw 'Accepted a site-38 task plan on the central table.'
        } catch {
            if ($_.Exception.Message -cne 'Moved long table cannot support site 38.') { throw }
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
