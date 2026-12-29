#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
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
    "$p channel=ratlab.rooms.7.0.0.29"
    "$p advancedChannel=ratlab.advanced.v29"
    "$p OK nine default mouse jobs, optional Wisp and six chef styles"
    "$p version=0.0.29 modules=$ids rooms=$rooms"
    for ($r=1; $r -le $matrix.Count; $r++) {
        $p = "[Rooms17] $role r=$r"
        $room = $matrix[$r-1]
        $code = if ($room) { 10+$room } else { 0 }
        $layout = if ($room) { $room-6 } else { 0 }
        $theme = if ($r -eq 2) { 2 } else { 1 }
        $seed = if ($room) { 101+$theme } else { -1 }
        $draw = if ($r -eq 1) { 'HackComputer' } elseif ($r -eq 2) { 'natural' } else { 'RingBell' }
        $owner = 1-($r%2)
        $actor = if ($owner -eq $id) { 'chef' } else { 'mouse' }
        $built = if ($room) { 2-$id } else { 0 }
        $preset = if ($id) { 3 } else { [int][bool]$room }
        "$p OK reorder state and extra geometry released in lobby"
        "$p COMBO_CONFIG case=$mode roles=False tasks=False mode=$preset request=$room"
        if (!$id) { "$p COMBO_OFFER code=$code" }
        if ($room) { "$p OK control blocked under loading mask after map release and restored on play" }
        "$p REORDER_CONTROL actor=$actor owner=$id bot=False built=$built"
        $back = if ($room -in 7,9) { 'pc=-522,110,-2085 box=-705,175,-590 tape=65,61,-2191' }
            else { 'pc=-679,110,85 box=-495,175,-1410 tape=-1265,61,191' }
        $front = if ($room -in 8,9) { '1481,63,-787/1052,113,562' } else { '1326,63,-597/781,113,740' }
        "$p COMBO_WORLD code=$code layout=$layout theme=$theme seed=$seed goals=4 stars=4 points=0 draw=$draw cards=3,12,8,7,1 owners=$owner,$(1-$owner) ids=200,201,44,37,12,68,47,89 cage=0,0,0 $back bell=-143,130,290 sink=-535,23,-769 tables=$front"
        if ($room -in 7,9) {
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
        "$p OK movement leaves native goals and score intact"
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
foreach ($mode in 'reorder','reorder-all') {
    $matrix = if ($mode -ceq 'reorder') { 7,7,0 } else { 7,9,8,0 }
    $token = 'rooms17_'+[guid]::NewGuid().ToString('N')
    Set-Content -LiteralPath "$dir/$token-permit" -Value $mode
    foreach ($role in 'host','one') {
        $rows = @(New-ReorderLog $role)
        $checks = @($rows -cmatch ' OK ').Count
        $rows += "[Rooms17] $role r=$($matrix.Count+1) PASS checks=$checks token=$token"
        Set-Content -LiteralPath "$dir/$token-$role.log" -Value $rows
    }
    & $checker -Destination $dir -Token $token -PluginVersion 0.0.29
    $original = Get-Content -LiteralPath "$dir/$token-one.log" -Raw
    foreach ($errorPattern in @('code=17 layout=1','goal=HackComputer points=1','actor=mouse lane=West input=axis',
            'owner=False at=-100','answer=91','REORDER_DOOR id=44','draw=natural','cards=3,12,8,7,1',
            'REORDER_CONTROL actor=chef','REORDER_NATURAL','COMBO_RETURN','REORDER_NOTICE','at=keyboard',
            'REORDER_ANSWER index=1','goal=RingBell points=1','rings=10','at=bell method=Unstuck',
            'pc=-522','box=-495','tape=65','1326,63,-597','active=HackComputer')) {
        $broken = $original.Replace($errorPattern,'broken')
        if ($broken -ceq $original) { throw "No mutation for $errorPattern." }
        Set-Content -LiteralPath "$dir/$token-one.log" -Value $broken
        try { & $checker -Destination $dir -Token $token -PluginVersion 0.0.29 }
        catch { $rejected++; continue }
        throw "Accepted bad record $errorPattern"
    }
    Set-Content -LiteralPath "$dir/$token-one.log" -Value $original
}
Write-Host "PASS synthetic reorder checks, rejected $rejected mutations."
