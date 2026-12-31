# Dot-sourced by ReorderEvidence.ps1. Validates OpenKitchen (reorder-16, wire 25, layout 13).
function Assert-OpenKitchen([hashtable]$World, [string]$Side, [string]$Actor) {
    $active = $room -eq 16
    $holidays = $theme -eq 2
    $expectedMenu = if ($Side -ceq 'host' -and $active) { 17 } else { 0 }
    if ($Side -ceq 'host') {
        $null = Read-ComboLine host $round 'OK manual open kitchen layout uses the correct menu index'
    }

    $null = Read-ComboLine $Side $round 'OK open kitchen Tab floor plan omits the map title'
    if ($active) {
        $null = Read-ComboLine $Side $round 'OK open kitchen Tab cuts four openings, outlines island and south alley, and names only South Alley'
    }

    $shape = Read-ComboLine $Side $round 'KITCHEN_SHAPE active=(True|False) root=(True|False) menu=\d+ netObjs=\d+ doorsOff=(True|False) grillesOff=(True|False) eastPipeOff=(True|False) westOk=(True|False) phone=(True|False) kitchenSink=(True|False) gas=(True|False) switch=\S+ basin=\S+ water=\S+ waterAligned=(True|False) bell=\S+ screenBarBlocked=(True|False) screenNorthBlocked=(True|False) screenWestClear=(True|False) islandClear=(True|False) shelfClear=(True|False) archClear=(True|False) seamTrim=(True|False) tab=\d+ tabOpenings=\d+ tabTitles=\d+ roomLabel=.+'
    if ($shape -cnotmatch '^(?<head>.+) roomLabel=(?<roomLabel>.+)$') { throw "Malformed KITCHEN_SHAPE roomLabel on $Side round $round." }
    $sf = @{ roomLabel = $Matches.roomLabel }
    foreach ($tok in ($Matches.head -split ' ' | Select-Object -Skip 1)) {
        $k,$v = $tok -split '=',2
        $sf[$k] = $v
    }
    if ($sf.active -cne "$active" -or $sf.root -cne "$active" -or [int]$sf.menu -ne $expectedMenu -or
        [int]$sf.netObjs -ne 0 -or $sf.doorsOff -cne 'True' -or $sf.grillesOff -cne 'True' -or
        $sf.eastPipeOff -cne 'True' -or $sf.westOk -cne 'True' -or $sf.phone -cne 'True' -or
        $sf.kitchenSink -cne 'True' -or $sf.gas -cne 'True' -or $sf.waterAligned -cne 'True' -or
        $sf.archClear -cne 'True' -or $sf.seamTrim -cne 'True' -or [int]$sf.tabTitles -ne 0) {
        throw "Invalid KITCHEN_SHAPE invariant on $Side round $round."
    }
    if ($active) {
        if ($sf.screenBarBlocked -cne 'True' -or $sf.screenNorthBlocked -cne 'True' -or
            $sf.screenWestClear -cne 'True' -or $sf.islandClear -cne 'True' -or $sf.shelfClear -cne 'True' -or
            [int]$sf.tabOpenings -ne 4 -or $sf.roomLabel -cnotin '南巷','South Alley') {
            throw "Invalid active open-kitchen screen, clearance, openings or roomLabel on $Side round $round."
        }
        $expectedSwitch = '180,155,-130'
        $expectedBasin = '656,127,-1190'
        $expectedWater = '658,122,-1188'
        if (!$tasks) { Assert-ReorderAnchor $sf.bell '-252,114,-242' 2 }
    } else {
        if ([int]$sf.tabOpenings -ne 0 -or $sf.roomLabel -cne '-') {
            throw "Unexpected open-kitchen Tab openings or roomLabel after reset on $Side round $round."
        }
        $expectedSwitch = '180,155,-290'
        $expectedBasin = '656,127,-1255'
        $expectedWater = '658,122,-1253'
        Assert-ReorderAnchor $sf.bell '-143,130,290' 2
    }
    Assert-ReorderAnchor $World.switch $expectedSwitch 3
    Assert-ReorderAnchor $World.basin $expectedBasin 3
    Assert-ReorderAnchor $World.water $expectedWater 3
    Assert-ReorderAnchor $sf.switch $World.switch 0
    Assert-ReorderAnchor $sf.basin $World.basin 0
    Assert-ReorderAnchor $sf.water $World.water 0

    # Style-resilient: accept both stroke-outline and filled-block Tab meshes while still requiring
    # non-zero ink when active, zero after reset, and peer-identical counts via COMBO_WORLD.
    $tab = [int]$World.tab
    if ([int]$sf.tab -ne $tab -or ($active -and $tab -le 0) -or (!$active -and $tab -ne 0)) {
        throw "Invalid open-kitchen Tab vertex count ($tab) on $Side round $round."
    }

    $giftsLine = Read-ComboLine $Side $round "KITCHEN_GIFTS active=$active theme=$theme count=(\d+)/(\d+) items=.+"
    if ($giftsLine -cnotmatch 'count=(\d+)/(\d+) ') { throw "Malformed KITCHEN_GIFTS on $Side round $round." }
    $present = [int]$Matches[1]
    $shown = [int]$Matches[2]
    if ($World.gifts -cne "$present/$shown" -or $present -lt 0 -or $present -gt 3 -or
        (!$holidays -and $shown -ne 0) -or ($holidays -and $shown -ne $present)) {
        throw "Invalid open-kitchen holiday gift counts ($present/$shown) on $Side round $round."
    }

    $hasSinkGoal = $active -and ($cards[0..1] -contains '8')
    if (@($rows -cmatch ' (?:COMBO_ROSTER|COMBO_ROW|REORDER_WALK|REORDER_EXIT|REORDER_DOOR|REORDER_POINT|REORDER_NOTICE|REORDER_ANSWER|REORDER_REVEALED) ').Count -or
        @($rows -cmatch ' COMBO_ACTOR ').Count -ne [int]$tasks -or
        @($rows -cmatch ' REORDER_PICKUP ').Count -ne [int]$tasks) {
        throw "Unexpected open-kitchen role, task or scoring records on $Side round $round."
    }
    if (!$hasSinkGoal -and @($rows -cmatch ' EAST_(?:USE|TAP) ').Count) {
        throw "Unexpected washroom tap interaction without OverflowSinkToilet active on $Side round $round."
    }

    $order = @('KITCHEN_GIFTS','KITCHEN_SHAPE','COMBO_WORLD'
        if ($active) {
            'KITCHEN_WALK start'
            if ($Actor -ceq 'mouse') { 'KITCHEN_CROSS' }
            'KITCHEN_WALK end'
            if ($hasSinkGoal) {
                foreach ($stage in 'open','close') {
                    if ($Actor -ceq 'mouse') { "EAST_USE $stage" }
                    "EAST_TAP $stage"
                }
            }
        }
        'REORDER_NATURAL'
        'COMBO_RETURN'
    )
    $events = @(foreach ($line in $rows) {
        if ($line -cmatch ' r=\d+ (KITCHEN_(?:GIFTS|SHAPE|WALK|CROSS)|EAST_(?:USE|TAP)|COMBO_WORLD|REORDER_NATURAL|COMBO_RETURN)(?: stage=(\w+))? ') {
            if ($Matches[2]) { "$($Matches[1]) $($Matches[2])" } else { $Matches[1] }
        }
    })
    if (($events -join ',') -cne ($order -join ',')) {
        throw "Wrong open-kitchen event order on $Side round $round."
    }
    if (!$active) { return }

    $owner = $Actor -ceq 'mouse'
    $startWalk = Read-ComboLine $Side $round "KITCHEN_WALK stage=start owner=$owner at=-?\d+,-?\d+,-?\d+"
    $endWalk = Read-ComboLine $Side $round "KITCHEN_WALK stage=end owner=$owner at=-?\d+,-?\d+,-?\d+"
    Assert-ReorderAnchor ($startWalk -split ' at=')[1] '495,0,-1345' 25
    $endPos = ($endWalk -split ' at=')[1] -split ','
    if ([math]::Abs([int]$endPos[0] - 690) -gt 22 -or [math]::Abs([int]$endPos[2] + 1345) -gt 22) {
        throw "Mouse did not exit east of the EastGate seam on $Side round $round."
    }
    if ($owner) {
        $cross = Read-ComboLine $Side $round 'KITCHEN_CROSS owner=True steps=(\d+) distance=(\d+) peak=(\d+) span=(\d+) crossings=1'
        if ($cross -cnotmatch 'steps=(\d+) distance=(\d+) peak=(\d+) span=(\d+) crossings=1$' -or
            [int]$Matches[1] -le 15 -or [int]$Matches[2] -le 1700 -or [int]$Matches[3] -ge 160 -or [int]$Matches[4] -ge 120) {
            throw "Invalid EastGate seam crossing metrics on $Side round $round."
        }
    }
    if ($hasSinkGoal) {
        $ids = $World.ids -split ','
        $fill = 0
        foreach ($stage in 'open','close') {
            if ($owner) { $null = Read-ComboLine $Side $round "EAST_USE stage=$stage actor=$($ids[1])" }
            $sample = Read-ComboLine $Side $round "EAST_TAP stage=$stage sink=\d+ tap=\d+ mouse=$($ids[1]) fill=\d+(?:[.,]\d+)? completed=False"
            $value = ($sample -split ' fill=')[1].Split(' ')[0].Replace(',','.')
            $next = [double]::Parse($value, [Globalization.CultureInfo]::InvariantCulture)
            if ($next -le 0 -or $next -lt $fill -or $next -ge 1) { throw "Invalid washroom fill on $Side round $round." }
            $fill = $next
        }
    }
}
