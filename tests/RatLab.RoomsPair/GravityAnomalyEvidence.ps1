# Dot-sourced by ReorderEvidence.ps1. Validates GravityAnomaly (reorder-17, wire 26, layout 15).
# Note: vanilla CandleInteractable is extinguish-only here without a lighter and Relight.
function Assert-FlatAnchor([string]$Observed, [int]$ExpX, [int]$ExpZ, [int]$Tolerance = 4) {
    if ($Observed -cnotmatch '^-?\d+,-?\d+,-?\d+$') { throw "Invalid anchor $Observed." }
    $parts = $Observed -split ','
    if ([math]::Abs([int]$parts[0] - $ExpX) -gt $Tolerance -or [math]::Abs([int]$parts[2] - $ExpZ) -gt $Tolerance) {
        throw "Wrong flat anchor $Observed, expected ($ExpX, *, $ExpZ)."
    }
}

function Assert-GravityAnomaly([hashtable]$World, [string]$Side, [string]$Actor) {
    $active = $room -eq 17
    $holidays = $theme -eq 2
    $expectedMenu = if ($Side -ceq 'host' -and $active) { 18 } else { 0 }
    $inv = [Globalization.CultureInfo]::InvariantCulture
    if ($Side -ceq 'host') {
        $null = Read-ComboLine host $round 'OK manual gravity anomaly layout uses the correct menu index'
    }

    $shape = Read-ComboLine $Side $round 'GRAVITY_SHAPE active=(True|False) root=(True|False) menu=\d+ netObjs=\d+ ceilingProps=\d+ ceilingCols=\d+ ceilingY=\S+ minPropY=\S+ headroomHits=\d+ lights=\d+ dualTone=(True|False) unshadowed=(True|False) stockMats=(True|False) floorHole=(True|False) food24Ok=(True|False) diningFood=\d+/\d+ spawnsOk=(True|False) vacatedClear=(True|False) windowChairsMaxX=\S+ tableOverlaps=\d+ aislesCm=\d+,\d+,\d+,\d+ floatCols=\d+ chefSightClear=(True|False) tab=\d+ label=.+'
    if ($shape -cnotmatch '^(?<head>.+) label=(?<label>.+)$') { throw "Malformed GRAVITY_SHAPE label on $Side round $round." }
    $sf = @{ label = $Matches.label }
    foreach ($tok in ($Matches.head -split ' ' | Select-Object -Skip 1)) {
        $k,$v = $tok -split '=',2
        $sf[$k] = $v
    }
    $diningParts = $sf.diningFood -split '/'
    if ($sf.active -cne "$active" -or $sf.root -cne "$active" -or [int]$sf.menu -ne $expectedMenu -or
        [int]$sf.netObjs -ne 0 -or $sf.floorHole -cne 'True' -or $sf.food24Ok -cne 'True' -or
        [int]$diningParts[0] -le 0 -or [int]$diningParts[1] -ne 0 -or $sf.spawnsOk -cne 'True') {
        throw "Invalid GRAVITY_SHAPE invariant on $Side round $round."
    }

    # Exact vertex count is intentionally unpinned; pin after the first live GPU run.
    $tab = [int]$World.tab
    if ([int]$sf.tab -ne $tab -or ($active -and $tab -le 0) -or (!$active -and $tab -ne 0)) {
        throw "Invalid gravity Tab vertex count ($tab) on $Side round $round."
    }

    $giftLine = Read-ComboLine $Side $round "GRAVITY_GIFTS active=$active theme=$theme giftPresent=(True|False) giftActive=(True|False) at=\S+ maxX=\S+"
    if ($giftLine -cnotmatch 'giftPresent=(True|False) giftActive=(True|False) at=(\S+) maxX=(\S+)$') {
        throw "Malformed GRAVITY_GIFTS on $Side round $round."
    }
    $giftPresent = $Matches[1]
    $giftActive = $Matches[2]
    $giftAt = $Matches[3]
    $giftMaxX = [double]::Parse($Matches[4].Replace(',','.'), $inv)
    if ($giftPresent -cne 'True' -or $giftActive -cne "$holidays" -or $World.giftOn -cne "$holidays" -or
        $giftAt -cne $World.gift) {
        throw "Invalid gravity holiday gift1 (4) state on $Side round $round."
    }

    if ($active) {
        $ceilingY = [double]::Parse($sf.ceilingY.Replace(',','.'), $inv)
        $minPropY = [double]::Parse($sf.minPropY.Replace(',','.'), $inv)
        $windowMaxX = [double]::Parse($sf.windowChairsMaxX.Replace(',','.'), $inv)
        $aisles = @($sf.aislesCm -split ',' | ForEach-Object { [int]$_ })
        if ([int]$sf.ceilingProps -lt 10 -or [int]$sf.ceilingCols -ne 0 -or $ceilingY -lt 3.80 -or $minPropY -lt 2.85 -or
            [int]$sf.headroomHits -ne 0 -or [int]$sf.lights -lt 2 -or $sf.dualTone -cne 'True' -or
            $sf.unshadowed -cne 'True' -or $sf.stockMats -cne 'True' -or $sf.vacatedClear -cne 'True' -or
            $windowMaxX -gt 15.78 -or $giftMaxX -gt 15.78 -or [int]$sf.tableOverlaps -ne 0 -or
            $aisles.Count -ne 4 -or @($aisles | Where-Object { $_ -lt 160 }).Count -or
            [int]$sf.floatCols -ne 2 -or $sf.chefSightClear -cne 'True' -or
            $sf.label -cnotin '失重厅','Gravity Hall') {
            throw "Invalid active gravity geometry, lighting, clearance or label on $Side round $round."
        }
        Assert-ReorderAnchor $World.table6 '1440,113,500' 4
        Assert-FlatAnchor $World.high1 685 -285 4
        Assert-FlatAnchor $World.candle 689 -289 4
        Assert-FlatAnchor $World.gift 1460 592 4
        Assert-ReorderAnchor $World.float1 '1090,148,546' 2
        Assert-ReorderAnchor $World.float2 '962,110,580' 2
    } else {
        if ($sf.label -cne '-') { throw "Unexpected gravity label after reset on $Side round $round." }
        Assert-ReorderAnchor $World.table6 '781,113,740' 4
        Assert-FlatAnchor $World.high1 1432 503 4
        Assert-FlatAnchor $World.candle 1436 499 4
        Assert-FlatAnchor $World.gift 801 832 4
    }

    if (@($rows -cmatch ' (?:COMBO_ROSTER|COMBO_ROW|REORDER_WALK|REORDER_EXIT|REORDER_DOOR|REORDER_POINT|REORDER_NOTICE|REORDER_ANSWER) ').Count -or
        @($rows -cmatch ' COMBO_ACTOR ').Count -ne [int]$tasks -or
        @($rows -cmatch ' REORDER_PICKUP ').Count -ne [int]$tasks) {
        throw "Unexpected gravity role, task or scoring records on $Side round $round."
    }

    $order = @('GRAVITY_GIFTS','GRAVITY_SHAPE','COMBO_WORLD'
        if ($active) {
            'GRAVITY_PARKOUR ramp'
            'GRAVITY_PARKOUR float1'
            'GRAVITY_PARKOUR float2'
            'GRAVITY_PARKOUR floor'
            if ($Actor -ceq 'mouse') { 'GRAVITY_CHAIN' }
            'GRAVITY_CANDLE before'
            'GRAVITY_CANDLE after'
            'REORDER_REVEALED'
        } else {
            'REORDER_NATURAL'
        }
        'COMBO_RETURN'
    )
    $events = @(foreach ($line in $rows) {
        if ($line -cmatch ' r=\d+ (GRAVITY_(?:GIFTS|SHAPE|PARKOUR|CHAIN|CANDLE)|COMBO_WORLD|REORDER_REVEALED|REORDER_NATURAL|COMBO_RETURN)(?: stage=(\w+))? ') {
            if ($Matches[2]) { "$($Matches[1]) $($Matches[2])" } else { $Matches[1] }
        }
    })
    if (($events -join ',') -cne ($order -join ',')) {
        throw "Wrong gravity event order on $Side round $round."
    }
    if (!$active) { return }

    $owner = $Actor -ceq 'mouse'
    $gates = @(
        @('ramp', 1101, 100, 425, 28, 12),
        @('float1', 1090, 148, 546, 28, 12),
        @('float2', 962, 110, 580, 28, 12),
        @('floor', 860, 0, 580, 38, 12)
    )
    foreach ($g in $gates) {
        $name,$ex,$ey,$ez,$xzTol,$yTol = $g
        $line = Read-ComboLine $Side $round "GRAVITY_PARKOUR stage=$name owner=$owner at=(-?\d+,-?\d+,-?\d+) grounded=(True|False) stunned=False peak=(\d+)"
        if ($line -cnotmatch 'at=(-?\d+),(-?\d+),(-?\d+) grounded=(True|False) stunned=False peak=(\d+)$') {
            throw "Malformed GRAVITY_PARKOUR stage=$name on $Side round $round."
        }
        $ax,$ay,$az,$grounded,$peak = [int]$Matches[1],[int]$Matches[2],[int]$Matches[3],$Matches[4],[int]$Matches[5]
        if ([math]::Abs($ax - $ex) -gt $xzTol -or [math]::Abs($az - $ez) -gt $xzTol -or
            [math]::Abs($ay - $ey) -gt $yTol -or ($owner -and ($grounded -cne 'True' -or $peak -ge 350))) {
            throw "Invalid parkour coordinate or state at $name on $Side round $round."
        }
    }
    if ($owner) {
        $chain = Read-ComboLine $Side $round 'GRAVITY_CHAIN steps=(\d+) distance=(\d+) peak=(\d+) jumps=(\d+) grounded=True stunned=False'
        if ($chain -cnotmatch 'steps=(\d+) distance=(\d+) peak=(\d+) jumps=(\d+) grounded=True stunned=False$' -or
            [int]$Matches[1] -le 20 -or [int]$Matches[2] -le 4500 -or [int]$Matches[3] -ge 350 -or [int]$Matches[4] -lt 2) {
            throw "Invalid parkour chain metrics on $Side round $round."
        }
    }

    $before = Read-ComboLine $Side $round 'GRAVITY_CANDLE stage=before id=(\d+) on=True amount=0 at=(\S+)'
    $after = Read-ComboLine $Side $round 'GRAVITY_CANDLE stage=after id=(\d+) on=False amount=1 at=(\S+)'
    if ($before -cnotmatch 'id=(\d+) on=True amount=0 at=(\S+)$') { throw 'Malformed candle before.' }
    $cidBefore,$posBefore = $Matches[1],$Matches[2]
    if ($after -cnotmatch 'id=(\d+) on=False amount=1 at=(\S+)$') { throw 'Malformed candle after.' }
    $cidAfter,$posAfter = $Matches[1],$Matches[2]
    if ($cidBefore -cne $cidAfter -or $posBefore -cne $World.candle -or $posAfter -cne $World.candle) {
        throw "Candle identity or position changed during extinguish on $Side round $round."
    }
    if ($script:gravityCandleId -and $script:gravityCandleId -cne $cidBefore) {
        throw "Peers disagree on extinguished Candle (1) network ID in round $round."
    }
    $script:gravityCandleId = $cidBefore
}
