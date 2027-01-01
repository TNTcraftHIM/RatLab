#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
. "$PSScriptRoot/../RatLab.LocalPair/Wire.ps1"
$version = Get-RatLabVersion
$advancedChannel = "ratlab.advanced.$version"
$dir = (New-Item -ItemType Directory -Path (Join-Path $Destination ('synthetic-gravity-'+[guid]::NewGuid().ToString('N')))).FullName
Set-Content -LiteralPath "$dir/SYNTHETIC.txt" -Value 'Synthetic gravity-anomaly log tests. No gameplay or live evidence.'
$checker = "$PSScriptRoot/Check-RoomsEvidence.ps1"
$ids = ((1..5 | ForEach-Object { [guid]::NewGuid().ToString('N') }) -join ',')
$rooms = [guid]::NewGuid().ToString('N')

function New-GravityLog([string]$token, [string]$role, [int]$tabVerts = 452, [string]$candleId = '71') {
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
    $matrix = 17,17,0
    for ($r=1; $r -le 3; $r++) {
        $p = "[Rooms17] $role r=$r"
        $room = $matrix[$r-1]
        $active = $room -eq 17
        $tasks = $r -eq 2
        $code = if ($active) { 26 } else { 0 }
        $layout = if ($active) { 15 } else { 0 }
        $theme = if ($active -and $r -eq 2) { 2 } else { 1 }
        $holidays = $theme -eq 2
        $seed = if ($active) { 101 + $theme } else { -1 }
        $draw = if ($active) { 'ExtinguishCandles' } else { 'natural' }
        $owner = 1 - ($r % 2)
        $actor = if ($owner -eq $id) { 'chef' } else { 'mouse' }
        $isMouse = $actor -ceq 'mouse'
        $built = if ($active) { 2 - $id } else { 0 }
        $preset = if ($id) { 3 } else { [int]$active }
        $menu = if (!$id -and $active) { 18 } else { 0 }
        "$p OK reorder state and extra geometry released in lobby"
        if (!$id) { "$p OK manual gravity anomaly layout uses the correct menu index" }
        "$p COMBO_CONFIG case=reorder-17 roles=False tasks=$(!$id -and $tasks) mode=$preset request=$room"
        if (!$id) { "$p COMBO_OFFER code=$code" }
        if ($active) { "$p OK control blocked under loading mask after map release and restored on play" }
        "$p REORDER_CONTROL actor=$actor owner=$id bot=False built=$built"

        $table6 = if ($active) { '1440,113,490' } else { '781,113,740' }
        $high1 = if ($active) { '685,145,-285' } else { '1432,145,503' }
        $candle = if ($active) { '689,154,-289' } else { '1436,154,499' }
        $gift = if ($active) { '1460,123,582' } else { '801,123,832' }
        $giftMaxX = if ($active) { '14.820' } else { '8.220' }
        $bell = if ($tasks) { '120,140,-771' } else { '-143,130,290' }
        $tab = if ($active) { $tabVerts } else { 0 }
        $cards = if ($active) { '16,3,12,7,1' } else { '3,12,7,1,4' }
        $extra = ''
        if ($tasks) {
            $extra = ' epoch=2 placement=265 storage=False altar=-1186,45,33 wine=-78,115,-222 ring=-1084,89,-651 items=45,46 signs=1278,0,-799/110,0,540'
            "$p REORDER_PICKUP id=45 at=-1084,89,-651"
            "$p COMBO_ACTOR $(if ($actor -ceq 'chef') { 200 } else { 201 })/None/None/265"
        }
        if ($active) {
            "$p OK gravity route has solid decks at the measured landing points"
            "$p GRAVITY_GAPS mm=560,641,622,671,680"
            "$p GRAVITY_REACH decks=5 samples=25 clear=25"
        }
        "$p GRAVITY_GIFTS active=$active theme=$theme giftPresent=True giftActive=$holidays at=$gift maxX=$giftMaxX"
        "$p OK gravity anomaly Tab floor plan omits the map title"
        if ($active) {
            "$p OK gravity anomaly Tab covers, ramp, floating platforms, jump links and five relocated tables match the room"
            "$p OK gravity anomaly Tab floor plan adds no labels"
            "$p GRAVITY_SHAPE active=True root=True menu=$menu netObjs=0 ceilingProps=44 ceilingCols=0 ceilingY=4.380 minPropY=2.960 headroomHits=0 lights=8 dualTone=True unshadowed=True stockMats=True floorHole=True food24Ok=True diningFood=6/0 spawnsOk=True vacatedClear=True windowChairsMaxX=15.620 tableOverlaps=0 aislesCm=190,179,210,209 floatCols=5 chefSightClear=True tab=$tab tabLabels=0 tabTitles=0"
        } else {
            "$p OK gravity platforms and grip cleared on the stock replay"
            "$p GRAVITY_SHAPE active=False root=False menu=0 netObjs=0 ceilingProps=0 ceilingCols=0 ceilingY=0.000 minPropY=0.000 headroomHits=0 lights=0 dualTone=True unshadowed=True stockMats=True floorHole=True food24Ok=True diningFood=6/0 spawnsOk=True vacatedClear=True windowChairsMaxX=0.000 tableOverlaps=0 aislesCm=0,0,0,0 floatCols=0 chefSightClear=True tab=0 tabLabels=0 tabTitles=0"
        }
        $extra += " table6=$table6 high1=$high1 candle=$candle gift=$gift giftOn=$holidays float1=1090,148,546 float2=962,135,580 tab=$tab"
        "$p COMBO_WORLD code=$code layout=$layout theme=$theme seed=$seed goals=4 stars=4 points=0 draw=$draw cards=$cards owners=$owner,$(1-$owner) ids=200,201,44,37,12,68,47,89 cage=0,0,0 pc=-679,110,85 box=-495,175,-1410 tape=-1265,61,191 bell=$bell sink=-535,23,-769 tables=1326,63,-597/$table6$extra"
        if ($active) {
            "$p GRAVITY_PARKOUR stage=ramp owner=$isMouse at=1101,100,425 grounded=True stunned=False peak=92"
            "$p GRAVITY_AIR stage=float1 owner=$isMouse from=1000 apex=1870 end=1480 samples=12"
            "$p GRAVITY_PARKOUR stage=float1 owner=$isMouse at=1090,148,546 grounded=True stunned=False peak=118"
            "$p GRAVITY_AIR stage=float2 owner=$isMouse from=1480 apex=2350 end=1350 samples=15"
            "$p GRAVITY_PARKOUR stage=float2 owner=$isMouse at=962,135,580 grounded=True stunned=False peak=124"
            "$p GRAVITY_AIR stage=sky1 owner=$isMouse from=1350 apex=2220 end=1730 samples=10"
            "$p GRAVITY_PARKOUR stage=sky1 owner=$isMouse at=862,173,692 grounded=True stunned=False peak=124"
            "$p GRAVITY_AIR stage=sky2 owner=$isMouse from=1730 apex=2600 end=1900 samples=13"
            "$p GRAVITY_PARKOUR stage=sky2 owner=$isMouse at=736,190,774 grounded=True stunned=False peak=126"
            "$p GRAVITY_AIR stage=sky3 owner=$isMouse from=1900 apex=2770 end=1830 samples=14"
            "$p GRAVITY_PARKOUR stage=sky3 owner=$isMouse at=606,183,778 grounded=True stunned=False peak=126"
            "$p GRAVITY_PARKOUR stage=floor owner=$isMouse at=606,0,645 grounded=True stunned=False peak=130"
            if ($isMouse) {
                "$p GRAVITY_CHAIN steps=450 distance=11650 peak=130 jumps=5 grounded=True stunned=False"
            }
            foreach ($stage in 'float1','float2','sky1','sky2','sky3') {
                "$p OK observed ascent and landing on chase-$stage"
            }
            if ($isMouse) {
                "$p GRAVITY_CHASE stage=sky3 owner=True at=606,183,778 jumps=5"
                "$p GRAVITY_BYPASS owner=False at=606,0,625 steps=0 distance=0 peak=0"
            } else {
                "$p GRAVITY_CHASE stage=sky3 owner=False at=606,183,778 jumps=0"
                "$p GRAVITY_BYPASS owner=True at=606,0,625 steps=253 distance=7680 peak=93"
                "$p INPUT use=gravity-grab owner=$id target=201 ticks=3"
            }
            "$p GRAVITY_GRAB stage=held chef=200 mouse=201 held=True caught=0 trapped=0"
            if (!$isMouse) { "$p INPUT use=gravity-release owner=$id target=201 ticks=3" }
            "$p GRAVITY_GRAB stage=free chef=200 mouse=201 held=False caught=0 trapped=0"
            "$p GRAVITY_CANDLE stage=before id=$candleId on=True amount=0 at=$candle"
            "$p GRAVITY_CANDLE stage=after id=$candleId on=False amount=1 at=$candle"
        }
        "$p OK gravity inspection leaves native goals and score intact"
        if ($active) { "$p REORDER_REVEALED goal=ExtinguishCandles points=0 stars=4" }
        else { "$p REORDER_NATURAL points=0 stars=4" }
        "$p OK reorder state and extra geometry released in lobby"
        "$p COMBO_RETURN active=False room=0 epoch=0 placement=0 goals=4"
    }
    "[Rooms17] $role r=4 OK clean exit"
}

function Write-Pair([string]$tok, [int]$hostTab, [int]$guestTab, [string]$hostCandle = '71', [string]$guestCandle = '71') {
    Set-Content -LiteralPath "$dir/$tok-permit" -Value 'reorder-17'
    foreach ($pair in @(@('host', $hostTab, $hostCandle), @('one', $guestTab, $guestCandle))) {
        $role,$tab,$cid = $pair
        $rows = @(New-GravityLog $tok $role $tab $cid)
        $checks = @($rows -cmatch ' OK ').Count
        $rows += "[Rooms17] $role r=4 PASS checks=$checks token=$tok"
        Set-Content -LiteralPath "$dir/$tok-$role.log" -Value $rows
    }
}

$token = 'rooms17_'+[guid]::NewGuid().ToString('N')
# Outline-style (452 verts) and filled-block-style (188 verts: 4v per rect, 20v per circle) must both pass.
Write-Pair $token 452 452
& $checker -Destination $dir -Token $token -PluginVersion $version

$tokenFilled = 'rooms17_'+[guid]::NewGuid().ToString('N')
Write-Pair $tokenFilled 188 188
& $checker -Destination $dir -Token $tokenFilled -PluginVersion $version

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
    @('COMBO_OFFER code=26','COMBO_OFFER code=25'),
    @('code=26 layout=15','code=26 layout=13'),
    @('menu=18','menu=17'),
    @('netObjs=0','netObjs=2'),
    @('ceilingCols=0','ceilingCols=1'),
    @('minPropY=2.960','minPropY=2.700'),
    @('headroomHits=0','headroomHits=1'),
    @('dualTone=True','dualTone=False'),
    @('unshadowed=True','unshadowed=False'),
    @('stockMats=True','stockMats=False'),
    @('floorHole=True','floorHole=False'),
    @('food24Ok=True','food24Ok=False'),
    @('diningFood=6/0','diningFood=6/1'),
    @('spawnsOk=True','spawnsOk=False'),
    @('vacatedClear=True','vacatedClear=False'),
    @('windowChairsMaxX=15.620','windowChairsMaxX=15.850'),
    @('maxX=14.820','maxX=15.900'),
    @('tableOverlaps=0','tableOverlaps=1'),
    @('aislesCm=190,179,210,209','aislesCm=190,152,210,209'),
    @('ceilingProps=44','ceilingProps=18'),
    @('floatCols=5','floatCols=2'),
    @('floatCols=0','floatCols=1'),
    @('solid decks at the measured landing points','unchecked decks'),
    @('mm=560,641,622,671,680','mm=560,641,622,671'),
    @('mm=560,641,622,671,680','mm=560,641,671,622,680'),
    @('decks=5 samples=25 clear=25','decks=5 samples=25 clear=24'),
    @('decks=5 samples=25 clear=25','decks=4 samples=20 clear=20'),
    @('gravity platforms and grip cleared on the stock replay','skipped stock replay'),
    @('chefSightClear=True','chefSightClear=False'),
    @('tabLabels=0 tabTitles=0','tabLabels=1 tabTitles=0'),
    @('tabLabels=0 tabTitles=0','tabLabels=0 tabTitles=1'),
    @('tabLabels=0 tabTitles=0','label=失重厅'),
    @('tabLabels=0 tabTitles=0','label=Gravity Hall'),
    @('OK gravity anomaly Tab floor plan omits the map title','OK gravity anomaly Tab floor plan leaked a title'),
    @('OK gravity anomaly Tab covers, ramp, floating platforms, jump links and five relocated tables match the room','OK gravity anomaly Tab skipped geometry'),
    @('OK gravity anomaly Tab floor plan adds no labels','OK gravity anomaly Tab added a stray label'),
    @('tab=452','tab=0'),
    @('685,145,-285','685,100,-285'),
    @('689,154,-289','689,113,-289'),
    @('1460,123,582','1460,113,582'),
    @('1440,113,490','1440,113,500'),
    @('1460,123,582','1460,123,592'),
    @('110,0,540','1256,0,740'),
    @('r=3 GRAVITY_SHAPE active=False root=False menu=0 netObjs=0 ceilingProps=0 ceilingCols=0 ceilingY=0.000 minPropY=0.000 headroomHits=0 lights=0 dualTone=True unshadowed=True stockMats=True floorHole=True food24Ok=True diningFood=6/0 spawnsOk=True vacatedClear=True windowChairsMaxX=0.000 tableOverlaps=0 aislesCm=0,0,0,0 floatCols=0 chefSightClear=True tab=0 tabLabels=0 tabTitles=0','r=3 GRAVITY_SHAPE active=False root=False menu=0 netObjs=0 ceilingProps=0 ceilingCols=0 ceilingY=0.000 minPropY=0.000 headroomHits=0 lights=0 dualTone=True unshadowed=True stockMats=True floorHole=True food24Ok=True diningFood=6/0 spawnsOk=True vacatedClear=True windowChairsMaxX=0.000 tableOverlaps=0 aislesCm=0,0,0,0 floatCols=0 chefSightClear=True tab=40 tabLabels=0 tabTitles=0'),
    @('giftActive=False at=1460,123,582','giftActive=True at=1460,123,582'),
    @('giftActive=True at=1460,123,582','giftActive=False at=1460,123,582'),
    @('gift=1460,123,582','gift=801,123,832'),
    @('110,0,540','1023,0,156'),
    @('candle=689,154,-289','candle=1436,154,499'),
    @('candle=1436,154,499','candle=689,154,-289'),
    @('jumps=5','jumps=4'),
    @('peak=130 jumps=5','peak=410 jumps=5'),
    @('distance=11650','distance=9500'),
    @('stage=float1 owner=True at=1090,148,546 grounded=True stunned=False','stage=float1 owner=True at=1090,148,546 grounded=True stunned=True'),
    @('float2=962,135,580','float2=962,110,580'),
    @('at=962,135,580','at=962,110,580'),
    @('end=1350 samples=15','end=1100 samples=15'),
    @('from=1350 apex=2220','from=1100 apex=2220'),
    @('stage=float2 owner=True at=962,135,580 grounded=True stunned=False','stage=float2 owner=True at=962,135,580 grounded=False stunned=False'),
    @('stage=floor owner=True at=606,0,645','stage=floor owner=True at=606,110,645'),
    @('GRAVITY_AIR stage=sky2','GRAVITY_AIR stage=sky3'),
    @('GRAVITY_PARKOUR stage=sky3','SKIPPED stage=sky3'),
    @('owner=True from=1350 apex=2220','owner=True from=1350 apex=1779'),
    @('owner=False from=1350 apex=2220','owner=False from=1350 apex=1600'),
    @('from=1730 apex=2600','from=1350 apex=2600'),
    @('end=1830 samples=14','end=1700 samples=14'),
    @('end=1900 samples=13','end=1900 samples=2'),
    @('at=862,173,692','at=862,115,692'),
    @('at=736,190,774','at=596,190,485'),
    @('stage=sky3 owner=False at=606','stage=sky3 owner=True at=606'),
    @('owner=False at=606,183,778 grounded=True','owner=False at=606,183,778 grounded=False'),
    @('observed ascent and landing on chase-sky2','skipped chase-sky2'),
    @('GRAVITY_CHASE stage=sky3 owner=True at=606,183,778 jumps=5','GRAVITY_CHASE stage=sky3 owner=True at=606,183,778 jumps=0'),
    @('GRAVITY_BYPASS owner=True at=606,0,625','GRAVITY_BYPASS owner=True at=606,183,625'),
    @('steps=253 distance=7680 peak=93','steps=253 distance=5500 peak=93'),
    @('steps=253 distance=7680 peak=93','steps=253 distance=7680 peak=250'),
    @('steps=0 distance=0 peak=0','steps=1 distance=0 peak=0'),
    @('use=gravity-grab','use=gravity-release'),
    @('use=gravity-release owner=1 target=201','use=gravity-release owner=1 target=200'),
    @('stage=held chef=200 mouse=201','stage=held chef=200 mouse=202'),
    @('held=False caught=0 trapped=0','held=True caught=0 trapped=0'),
    @('held=True caught=0 trapped=0','held=True caught=1 trapped=1'),
    @('stage=after id=71 on=False amount=1','stage=after id=71 on=True amount=1'),
    @('stage=after id=71 on=False amount=1','stage=after id=72 on=False amount=1'),
    @('REORDER_REVEALED goal=ExtinguishCandles points=0 stars=4','REORDER_REVEALED goal=ExtinguishCandles points=1 stars=4'),
    @('cards=16,3,12,7,1','cards=3,12,7,1,4')
)
foreach ($m in $sharedMutations) {
    $bh = $origHost.Replace($m[0], $m[1])
    $bo = $origOne.Replace($m[0], $m[1])
    if ($bh -ceq $origHost -and $bo -ceq $origOne) { throw "No mutation applied for $($m[0])." }
    Set-Content -LiteralPath "$dir/$token-host.log" -Value $bh
    Set-Content -LiteralPath "$dir/$token-one.log" -Value $bo
    try { & $checker -Destination $dir -Token $token -PluginVersion $version }
    catch { $rejected++; continue }
    throw "Accepted invalid gravity mutation: $($m[1])"
}

# Peer-mismatch checks: different tab count and different Candle (1) network ID across peers.
$tokenMismatchTab = 'rooms17_'+[guid]::NewGuid().ToString('N')
Write-Pair $tokenMismatchTab 452 448
try { & $checker -Destination $dir -Token $tokenMismatchTab -PluginVersion $version; throw 'Accepted mismatched gravity tab count.' }
catch { if ($_.Exception.Message -eq 'Accepted mismatched gravity tab count.') { throw }; $rejected++ }

$tokenMismatchCandle = 'rooms17_'+[guid]::NewGuid().ToString('N')
Write-Pair $tokenMismatchCandle 452 452 '71' '79'
try { & $checker -Destination $dir -Token $tokenMismatchCandle -PluginVersion $version; throw 'Accepted mismatched candle ID.' }
catch { if ($_.Exception.Message -eq 'Accepted mismatched candle ID.') { throw }; $rejected++ }

Set-Content -LiteralPath "$dir/$token-host.log" -Value $origHost
Set-Content -LiteralPath "$dir/$token-one.log" -Value $origOne
Write-Host "PASS synthetic gravity-anomaly checks, rejected $rejected mutations."
