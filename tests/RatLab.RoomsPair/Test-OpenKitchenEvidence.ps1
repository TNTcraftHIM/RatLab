#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
. "$PSScriptRoot/../RatLab.LocalPair/Wire.ps1"
$version = Get-RatLabVersion
$advancedChannel = "ratlab.advanced.$version"
$dir = (New-Item -ItemType Directory -Path (Join-Path $Destination ('synthetic-openkitchen-'+[guid]::NewGuid().ToString('N')))).FullName
Set-Content -LiteralPath "$dir/SYNTHETIC.txt" -Value 'Synthetic open-kitchen log tests. No gameplay or live evidence.'
$checker = "$PSScriptRoot/Check-RoomsEvidence.ps1"
$ids = ((1..5 | ForEach-Object { [guid]::NewGuid().ToString('N') }) -join ',')
$rooms = [guid]::NewGuid().ToString('N')

function New-OpenKitchenLog([string]$token, [string]$role, [int]$tabVerts = 64, [bool]$withSinkGoal = $false) {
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
    $matrix = 16,16,0
    for ($r=1; $r -le 3; $r++) {
        $p = "[Rooms17] $role r=$r"
        $room = $matrix[$r-1]
        $active = $room -eq 16
        $tasks = $r -eq 2
        $code = if ($active) { 25 } else { 0 }
        $layout = if ($active) { 13 } else { 0 }
        $theme = if ($active -and $r -eq 2) { 2 } else { 1 }
        $seed = if ($active) { 101 + $theme } else { -1 }
        $owner = 1 - ($r % 2)
        $actor = if ($owner -eq $id) { 'chef' } else { 'mouse' }
        $built = if ($active) { 2 - $id } else { 0 }
        $preset = if ($id) { 3 } else { [int]$active }
        $menu = if (!$id -and $active) { 8 } else { 0 }
        "$p OK reorder state and extra geometry released in lobby"
        if (!$id) { "$p OK open kitchen fixture uses the furniture menu" }
        "$p COMBO_CONFIG case=reorder-16 roles=False tasks=$(!$id -and $tasks) mode=$preset request=$(if ($active) { 7 } else { 0 })"
        if (!$id -and $active) {
            if ($r -eq 2) { "$p FURNITURE_FIXTURE previous=25 input=0" }
            "$p FURNITURE_CONTROLLED code=25"
        }
        if (!$id) { "$p COMBO_OFFER code=$code" }
        if ($active) { "$p OK control blocked under loading mask after map release and restored on play" }
        "$p REORDER_CONTROL actor=$actor owner=$id bot=False built=$built"

        $switch = if ($active) { '180,155,-130' } else { '180,155,-290' }
        $basin = if ($active) { '656,127,-1190' } else { '656,127,-1255' }
        $water = if ($active) { '658,122,-1188' } else { '658,122,-1253' }
        $bell = if ($tasks) { '120,140,-771' } elseif ($active) { '-252,114,-242' } else { '-143,130,290' }
        $shownGifts = if ($theme -eq 2) { 3 } else { 0 }
        $tab = if ($active) { $tabVerts } else { 0 }
        $tabOpenings = if ($active) { 4 } else { 0 }
        $roomLabel = if ($active) { '南巷' } else { '-' }
        $cards = if ($withSinkGoal -and $active -and $r -eq 2) { '8,12,3,7,1' } else { '3,12,7,1,4' }
        $extra = ''
        if ($tasks) {
            $extra = ' epoch=2 placement=9 storage=False altar=-1186,45,33 wine=280,222,-795 ring=-1084,89,-651 items=45,46 signs=1278,0,-799/1023,0,156'
            "$p REORDER_PICKUP id=45 at=-1084,89,-651"
            "$p COMBO_ACTOR $(if ($actor -ceq 'chef') { 200 } else { 201 })/None/None/9"
        }
        $giftFlag = [int]($theme -eq 2)
        $gItems = if ($active) {
            "gift3@${giftFlag}:-174,112,-156,gift3 (1)@${giftFlag}:-320,32,-585,gift1_open (1)@${giftFlag}:395,285,-1630"
        } else {
            "gift3@${giftFlag}:-295,112,-213,gift3 (1)@${giftFlag}:-74,32,304,gift1_open (1)@${giftFlag}:126,285,-1828"
        }
        "$p KITCHEN_GIFTS active=$active theme=$theme count=3/$shownGifts items=$gItems"
        "$p OK open kitchen Tab floor plan omits the map title"
        if ($active) {
            "$p OK open kitchen Tab cuts four openings, outlines island and south alley, and names only South Alley"
        }
        "$p KITCHEN_SHAPE active=$active root=$active menu=$menu netObjs=0 doorsOff=True grillesOff=True eastPipeOff=True westOk=True phone=True kitchenSink=True gas=True switch=$switch basin=$basin water=$water waterAligned=True bell=$bell screenBarBlocked=$active screenNorthBlocked=$active screenWestClear=$active islandClear=$active shelfClear=$active archClear=True seamTrim=True tab=$tab tabOpenings=$tabOpenings tabTitles=0 roomLabel=$roomLabel"
        $extra += " switch=$switch basin=$basin water=$water gifts=3/$shownGifts tab=$tab"
        "$p COMBO_WORLD code=$code layout=$layout theme=$theme seed=$seed goals=4 stars=4 points=0 draw=natural cards=$cards owners=$owner,$(1-$owner) ids=200,201,44,37,12,68,47,89 cage=0,0,0 pc=-679,110,85 box=-495,175,-1410 tape=-1265,61,191 bell=$bell sink=-535,23,-769 tables=1326,63,-597/781,113,740$extra"
        if ($active) {
            $isMouse = $actor -ceq 'mouse'
            "$p KITCHEN_WALK stage=start owner=$isMouse at=495,0,-1345"
            if ($isMouse) {
                "$p KITCHEN_CROSS owner=True steps=55 distance=1950 peak=68 span=32 crossings=1"
            }
            "$p KITCHEN_WALK stage=end owner=$isMouse at=690,0,-1345"
            if ($withSinkGoal -and $r -eq 2) {
                if ($isMouse) { "$p EAST_USE stage=open actor=201" }
                "$p EAST_TAP stage=open sink=82 tap=83 mouse=201 fill=0.04100 completed=False"
                if ($isMouse) { "$p EAST_USE stage=close actor=201" }
                "$p EAST_TAP stage=close sink=82 tap=83 mouse=201 fill=0.07250 completed=False"
            }
        }
        "$p OK open kitchen inspection leaves native goals and score intact"
        "$p REORDER_NATURAL points=0 stars=4"
        "$p OK reorder state and extra geometry released in lobby"
        "$p COMBO_RETURN active=False room=0 epoch=0 placement=0 goals=4"
    }
    "[Rooms17] $role r=4 OK clean exit"
}

function Write-Pair([string]$tok, [int]$hostTab, [int]$guestTab, [bool]$sinkGoal = $false) {
    Set-Content -LiteralPath "$dir/$tok-permit" -Value 'reorder-16'
    foreach ($pair in @(@('host', $hostTab), @('one', $guestTab))) {
        $role,$tab = $pair
        $rows = @(New-OpenKitchenLog $tok $role $tab $sinkGoal)
        $checks = @($rows -cmatch ' OK ').Count
        $rows += "[Rooms17] $role r=4 PASS checks=$checks token=$tok"
        Set-Content -LiteralPath "$dir/$tok-$role.log" -Value $rows
    }
}

$token = 'rooms17_'+[guid]::NewGuid().ToString('N')
# Outline-style (64 verts) and filled-block-style (40 verts) Tab overlays must both pass.
Write-Pair $token 64 64 $false
& $checker -Destination $dir -Token $token -PluginVersion $version

$tokenFilled = 'rooms17_'+[guid]::NewGuid().ToString('N')
Write-Pair $tokenFilled 40 40 $false
& $checker -Destination $dir -Token $tokenFilled -PluginVersion $version

# The second sample includes the optional OverflowSinkToilet interaction.
$token2 = 'rooms17_'+[guid]::NewGuid().ToString('N')
Write-Pair $token2 64 64 $true
& $checker -Destination $dir -Token $token2 -PluginVersion $version

# English room-clue variant with a space must also parse cleanly (without any map title).
$enHost = (Get-Content -LiteralPath "$dir/$token-host.log" -Raw).Replace('roomLabel=南巷','roomLabel=South Alley')
$enOne = (Get-Content -LiteralPath "$dir/$token-one.log" -Raw).Replace('roomLabel=南巷','roomLabel=South Alley')
Set-Content -LiteralPath "$dir/$token-host.log" -Value $enHost
Set-Content -LiteralPath "$dir/$token-one.log" -Value $enOne
& $checker -Destination $dir -Token $token -PluginVersion $version

$hostBase = Get-Content -LiteralPath "$dir/$token2-host.log" -Raw
$oneBase = Get-Content -LiteralPath "$dir/$token2-one.log" -Raw
Set-Content -LiteralPath "$dir/$token-host.log" -Value (Get-Content -LiteralPath "$dir/$token-host.log" -Raw).Replace('roomLabel=South Alley','roomLabel=南巷')
Set-Content -LiteralPath "$dir/$token-one.log" -Value (Get-Content -LiteralPath "$dir/$token-one.log" -Raw).Replace('roomLabel=South Alley','roomLabel=南巷')
$origHost = Get-Content -LiteralPath "$dir/$token-host.log" -Raw
$origOne = Get-Content -LiteralPath "$dir/$token-one.log" -Raw

$rejected = 0
$sharedMutations = @(
    @($advancedChannel,'ratlab.advanced.v49'),
    @($advancedChannel,'ratlab.advanced.v50'),
    @($advancedChannel,'ratlab.advanced.v51'),
    @($advancedChannel,'ratlab.advanced.v52'),
    @($advancedChannel,'ratlab.advanced.v53'),
    @($advancedChannel,'ratlab.advanced.0.0.55'),
    @('cage check default 16','cage check default 8'),
    @("State:$($RatLabWire.State)","State:$($RatLabWire.State - 1)"),
    @("settings=$RatLabSettings","settings=$($RatLabSettings - 1)"),
    @('COMBO_OFFER code=25','COMBO_OFFER code=24'),
    @('code=25 layout=13','code=25 layout=12'),
    @('netObjs=0','netObjs=1'),
    @('doorsOff=True','doorsOff=False'),
    @('grillesOff=True','grillesOff=False'),
    @('eastPipeOff=True','eastPipeOff=False'),
    @('westOk=True','westOk=False'),
    @('phone=True','phone=False'),
    @('kitchenSink=True','kitchenSink=False'),
    @('gas=True','gas=False'),
    @('waterAligned=True','waterAligned=False'),
    @('screenBarBlocked=True','screenBarBlocked=False'),
    @('screenNorthBlocked=True','screenNorthBlocked=False'),
    @('screenWestClear=True','screenWestClear=False'),
    @('islandClear=True','islandClear=False'),
    @('shelfClear=True','shelfClear=False'),
    @('archClear=True','archClear=False'),
    @('seamTrim=True','seamTrim=False'),
    @('switch=180,155,-130','switch=180,155,-290'),
    @('basin=656,127,-1190','basin=656,127,-1255'),
    @('water=658,122,-1188','water=658,122,-1253'),
    @('bell=-252,114,-242','bell=-143,130,290'),
    @('count=3/0','count=3/1'),
    @('count=3/3','count=3/2'),
    @('gifts=3/3','gifts=2/2'),
    @('tab=64','tab=0'),
    @('tabOpenings=4','tabOpenings=2'),
    @('tabOpenings=4','tabOpenings=0'),
    @('tabTitles=0','tabTitles=1'),
    @('r=3 KITCHEN_SHAPE active=False root=False menu=0 netObjs=0 doorsOff=True grillesOff=True eastPipeOff=True westOk=True phone=True kitchenSink=True gas=True switch=180,155,-290 basin=656,127,-1255 water=658,122,-1253 waterAligned=True bell=-143,130,290 screenBarBlocked=False screenNorthBlocked=False screenWestClear=False islandClear=False shelfClear=False archClear=True seamTrim=True tab=0 tabOpenings=0 tabTitles=0 roomLabel=-','r=3 KITCHEN_SHAPE active=False root=False menu=0 netObjs=0 doorsOff=True grillesOff=True eastPipeOff=True westOk=True phone=True kitchenSink=True gas=True switch=180,155,-290 basin=656,127,-1255 water=658,122,-1253 waterAligned=True bell=-143,130,290 screenBarBlocked=False screenNorthBlocked=False screenWestClear=False islandClear=False shelfClear=False archClear=True seamTrim=True tab=12 tabOpenings=0 tabTitles=0 roomLabel=-'),
    @('tab=0 tabOpenings=0 tabTitles=0 roomLabel=-','tab=0 tabOpenings=2 tabTitles=0 roomLabel=-'),
    @('tab=0 tabOpenings=0 tabTitles=0 roomLabel=-','tab=0 tabOpenings=0 tabTitles=0 roomLabel=南巷'),
    @('roomLabel=南巷','roomLabel=开放厨房/南巷'),
    @('roomLabel=南巷','roomLabel=开放厨房'),
    @('roomLabel=南巷','roomLabel=Open Kitchen/South Alley'),
    @('roomLabel=南巷','roomLabel=Open Kitchen'),
    @('roomLabel=南巷','roomLabel=洗杯后廊'),
    @('roomLabel=南巷','roomLabel=-'),
    @('OK open kitchen Tab floor plan omits the map title','OK open kitchen Tab floor plan leaked a title'),
    @('OK open kitchen Tab cuts four openings, outlines island and south alley, and names only South Alley','OK open kitchen Tab skipped geometry'),
    @('crossings=1','crossings=0'),
    @('distance=1950','distance=800'),
    @('peak=68','peak=210'),
    @('at=690,0,-1345','at=580,0,-1345'),
    @('request=7','request=16'),
    @('FURNITURE_CONTROLLED code=25','FURNITURE_CONTROLLED code=31'),
    @('FURNITURE_FIXTURE previous=25','FURNITURE_FIXTURE previous=17'),
    @('menu=8','menu=17')
)
foreach ($m in $sharedMutations) {
    $bh = $origHost.Replace($m[0], $m[1])
    $bo = $origOne.Replace($m[0], $m[1])
    if ($bh -ceq $origHost -and $bo -ceq $origOne) { throw "No mutation applied for $($m[0])." }
    Set-Content -LiteralPath "$dir/$token-host.log" -Value $bh
    Set-Content -LiteralPath "$dir/$token-one.log" -Value $bo
    try { & $checker -Destination $dir -Token $token -PluginVersion $version }
    catch { $rejected++; continue }
    throw "Accepted invalid open-kitchen mutation: $($m[1])"
}

# Site 37 was previously tested in the random overhaul fixture. Room 7 now supplies this map.
foreach ($role in 'host','one') {
    $log = if ($role -eq 'host') { $origHost } else { $origOne }
    $badWine = $log.Replace('placement=9 storage=False altar=-1186,45,33 wine=280,222,-795',
        'placement=265 storage=False altar=-1186,45,33 wine=-78,115,-222').Replace('/None/None/9','/None/None/265')
    Set-Content -LiteralPath "$dir/$token-$role.log" -Value $badWine
}
try {
    & $checker -Destination $dir -Token $token -PluginVersion $version
    throw 'Accepted wine on the turned island.'
} catch {
    if ($_.Exception.Message -cne 'Turned kitchen island cannot support site 37.') { throw }
    $rejected++
}

# Peer-mismatch checks: different tab count and different gift count across peers.
$tokenMismatch = 'rooms17_'+[guid]::NewGuid().ToString('N')
Write-Pair $tokenMismatch 64 60 $false
try { & $checker -Destination $dir -Token $tokenMismatch -PluginVersion $version; throw 'Accepted mismatched tab count.' }
catch { if ($_.Exception.Message -eq 'Accepted mismatched tab count.') { throw }; $rejected++ }

Set-Content -LiteralPath "$dir/$token-host.log" -Value $origHost
Set-Content -LiteralPath "$dir/$token-one.log" -Value $origOne.Replace('count=3/3','count=2/2').Replace('gifts=3/3','gifts=2/2')
try { & $checker -Destination $dir -Token $token -PluginVersion $version; throw 'Accepted mismatched gift count.' }
catch { if ($_.Exception.Message -eq 'Accepted mismatched gift count.') { throw }; $rejected++ }

# Unexpected EAST_TAP when OverflowSinkToilet is not active.
Set-Content -LiteralPath "$dir/$token2-host.log" -Value $hostBase.Replace('cards=8,12,3,7,1','cards=3,12,7,1,4')
Set-Content -LiteralPath "$dir/$token2-one.log" -Value $oneBase.Replace('cards=8,12,3,7,1','cards=3,12,7,1,4')
try { & $checker -Destination $dir -Token $token2 -PluginVersion $version; throw 'Accepted stray EAST_TAP without sink goal.' }
catch { if ($_.Exception.Message -eq 'Accepted stray EAST_TAP without sink goal.') { throw }; $rejected++ }

Set-Content -LiteralPath "$dir/$token-host.log" -Value $origHost
Set-Content -LiteralPath "$dir/$token-one.log" -Value $origOne
Write-Host "PASS synthetic open-kitchen checks, rejected $rejected mutations."
