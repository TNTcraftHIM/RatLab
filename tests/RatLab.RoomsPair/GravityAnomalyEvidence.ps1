# Dot-sourced by ReorderEvidence.ps1. Validates GravityAnomaly (reorder-17, wire 26, layout 15).
# Note: vanilla CandleInteractable is extinguish-only here without a lighter and Relight.
function Assert-GravityAnomaly([hashtable]$World, [string]$Side, [string]$Actor) {
    # Only the launcher can observe a crash after the probe's PASS. Synthetic logs have no installed fixture.
    if ($round -eq 1 -and $Side -ceq 'host' -and (Test-Path -LiteralPath "$target/rooms-pair.json")) {
        $exits = Get-Content -LiteralPath "$target/$Token-exit.json" -Raw | ConvertFrom-Json -AsHashtable
        if ($exits.token -cne $Token -or $exits.host -isnot [long] -or $exits.one -isnot [long] -or $exits.host -or $exits.one) {
            throw 'Invalid gravity run process exits.'
        }
    }
    # Independent landing coordinates and tolerances in centimetres. Air samples use millimetres.
    $gates = @(
        @('ramp', 1101, 100, 425, 28, 12),
        @('float1', 1090, 148, 546, 22, 10),
        @('float2', 962, 135, 580, 22, 10),
        @('sky1', 862, 173, 692, 22, 10),
        @('sky2', 736, 190, 774, 22, 10),
        @('sky3', 606, 183, 778, 22, 10),
        @('floor', 606, 0, 645, 38, 12)
    )
    $decks = $gates.Count - 2
    $lastDeck = $gates[-2]
    $active = $room -eq 17
    $holidays = $theme -eq 2
    $expectedMenu = if ($Side -ceq 'host' -and $active) { 18 } else { 0 }
    $inv = [Globalization.CultureInfo]::InvariantCulture
    if ($Side -ceq 'host') {
        $null = Read-ComboLine host $round 'OK manual gravity anomaly layout uses the correct menu index'
    }

    $null = Read-ComboLine $Side $round 'OK gravity anomaly Tab floor plan omits the map title'
    if ($active) {
        $null = Read-ComboLine $Side $round 'OK gravity route has solid decks at the measured landing points'
        # Shortest horizontal edge gaps, accounting for the 14-degree rotation of the crate.
        $expected = 560,641,622,671,680
        $gaps = (Read-ComboLine $Side $round 'GRAVITY_GAPS mm=\d+(,\d+)*').Split('=')[1].Split(',')
        if ($gaps.Count -ne $decks) { throw "Missing deck gaps on $Side round $round." }
        for ($index = 0; $index -lt $decks; $index++) {
            if ([math]::Abs([int]$gaps[$index] - $expected[$index]) -gt 3) {
                throw "Wrong gap before $($gates[$index + 1][0]) on $Side round $round."
            }
        }
        $null = Read-ComboLine $Side $round "GRAVITY_REACH decks=$decks samples=$($decks * 5) clear=$($decks * 5)"
        $null = Read-ComboLine $Side $round 'OK gravity anomaly Tab covers, ramp, floating platforms, jump links and five relocated tables match the room'
        $null = Read-ComboLine $Side $round 'OK gravity anomaly Tab floor plan adds no labels'
    }

    $shape = Read-ComboLine $Side $round 'GRAVITY_SHAPE active=(True|False) root=(True|False) menu=\d+ netObjs=\d+ ceilingProps=\d+ ceilingCols=\d+ ceilingY=\S+ minPropY=\S+ headroomHits=\d+ lights=\d+ dualTone=(True|False) unshadowed=(True|False) stockMats=(True|False) floorHole=(True|False) food24Ok=(True|False) diningFood=\d+/\d+ spawnsOk=(True|False) vacatedClear=(True|False) windowChairsMaxX=\S+ tableOverlaps=\d+ aislesCm=\d+,\d+,\d+,\d+ floatCols=\d+ chefSightClear=(True|False) tab=\d+ tabLabels=\d+ tabTitles=\d+'
    $sf = @{}
    foreach ($tok in ($shape -split ' ' | Select-Object -Skip 1)) {
        $k,$v = $tok -split '=',2
        $sf[$k] = $v
    }
    $diningParts = $sf.diningFood -split '/'
    if ($sf.active -cne "$active" -or $sf.root -cne "$active" -or [int]$sf.menu -ne $expectedMenu -or
        [int]$sf.netObjs -ne 0 -or $sf.floorHole -cne 'True' -or $sf.food24Ok -cne 'True' -or
        [int]$diningParts[0] -le 0 -or [int]$diningParts[1] -ne 0 -or $sf.spawnsOk -cne 'True' -or
        [int]$sf.tabLabels -ne 0 -or [int]$sf.tabTitles -ne 0) {
        throw "Invalid GRAVITY_SHAPE invariant on $Side round $round."
    }

    # Style-resilient: accept both outline and filled-block Tab meshes while requiring non-zero ink
    # when active, zero after reset, and peer-identical vertex counts via COMBO_WORLD.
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
        if ([int]$sf.ceilingProps -ne 44 -or [int]$sf.ceilingCols -ne 0 -or $ceilingY -lt 3.80 -or $minPropY -lt 2.85 -or
            [int]$sf.headroomHits -ne 0 -or [int]$sf.lights -lt 2 -or $sf.dualTone -cne 'True' -or
            $sf.unshadowed -cne 'True' -or $sf.stockMats -cne 'True' -or $sf.vacatedClear -cne 'True' -or
            $windowMaxX -gt 15.78 -or $giftMaxX -gt 15.78 -or [int]$sf.tableOverlaps -ne 0 -or
            $aisles.Count -ne 4 -or @($aisles | Where-Object { $_ -lt 160 }).Count -or
            [int]$sf.floatCols -ne $decks -or $sf.chefSightClear -cne 'True') {
            throw "Invalid active gravity geometry, lighting, clearance or Tab state on $Side round $round."
        }
        Assert-ReorderAnchor $World.table6 '1440,113,490' 4
        Assert-ReorderAnchor $World.high1 '685,145,-285' 4
        Assert-ReorderAnchor $World.candle '689,154,-289' 4
        Assert-ReorderAnchor $World.gift '1460,123,582' 4
        Assert-ReorderAnchor $World.float1 ($gates[1][1..3] -join ',') 2
        Assert-ReorderAnchor $World.float2 ($gates[2][1..3] -join ',') 2
    } else {
        $null = Read-ComboLine $Side $round 'OK gravity platforms and grip cleared on the stock replay'
        if ([int]$sf.floatCols -or [int]$sf.ceilingProps) { throw "Gravity props left on the stock map on $Side." }
        Assert-ReorderAnchor $World.table6 '781,113,740' 4
        Assert-ReorderAnchor $World.high1 '1432,145,503' 4
        Assert-ReorderAnchor $World.candle '1436,154,499' 4
        Assert-ReorderAnchor $World.gift '801,123,832' 4
    }

    if (@($rows -cmatch ' (?:COMBO_ROSTER|COMBO_ROW|REORDER_WALK|REORDER_EXIT|REORDER_DOOR|REORDER_POINT|REORDER_NOTICE|REORDER_ANSWER) ').Count -or
        @($rows -cmatch ' COMBO_ACTOR ').Count -ne [int]$tasks -or
        @($rows -cmatch ' REORDER_PICKUP ').Count -ne [int]$tasks) {
        throw "Unexpected gravity role, task or scoring records on $Side round $round."
    }

    $owner = $Actor -ceq 'mouse'
    $order = @(
        if ($active) { 'GRAVITY_GAPS','GRAVITY_REACH' }
        'GRAVITY_GIFTS','GRAVITY_SHAPE','COMBO_WORLD'
        if ($active) {
            foreach ($g in $gates) {
                if ($g[0] -notin 'ramp','floor') { "GRAVITY_AIR $($g[0])" }
                "GRAVITY_PARKOUR $($g[0])"
            }
            if ($owner) { 'GRAVITY_CHAIN' }
            "GRAVITY_CHASE $($lastDeck[0])"
            'GRAVITY_BYPASS'
            if (!$owner) { 'gravity-grab' }
            'GRAVITY_GRAB held'
            if (!$owner) { 'gravity-release' }
            'GRAVITY_GRAB free'
            'GRAVITY_CANDLE before'
            'GRAVITY_CANDLE after'
            'REORDER_REVEALED'
        } else {
            'REORDER_NATURAL'
        }
        'COMBO_RETURN'
    )
    $events = @(foreach ($line in $rows) {
        if ($line -cmatch ' r=\d+ INPUT use=(gravity-grab|gravity-release) ') {
            $Matches[1]
        } elseif ($line -cmatch ' r=\d+ (GRAVITY_(?:GAPS|REACH|GIFTS|SHAPE|AIR|PARKOUR|CHAIN|CHASE|BYPASS|GRAB|CANDLE)|COMBO_WORLD|REORDER_REVEALED|REORDER_NATURAL|COMBO_RETURN)(?: stage=(\w+))? ') {
            if ($Matches[2]) { "$($Matches[1]) $($Matches[2])" } else { $Matches[1] }
        }
    })
    if (($events -join ',') -cne ($order -join ',')) {
        throw "Wrong gravity event order on $Side round $round."
    }
    if (!$active) { return }

    $priorPeak = 0
    foreach ($g in $gates) {
        $name,$ex,$ey,$ez,$xzTol,$yTol = $g
        if ($name -notin 'ramp','floor') {
            $air = Read-ComboLine $Side $round "GRAVITY_AIR stage=$name owner=$owner .+"
            if ($air -cnotmatch ' from=(\d+) apex=(\d+) end=(\d+) samples=(\d+)$') {
                throw "Invalid airborne record at $name on $Side round $round."
            }
            $from,$apex,$end,$samples = [int]$Matches[1],[int]$Matches[2],[int]$Matches[3],[int]$Matches[4]
            # The live probe uses > 5 cm before rounding each height to whole millimetres.
            if ($samples -lt 3 -or [math]::Abs($from - $lastHeight) -gt 100 -or
                [math]::Abs($end - $ey*10) -gt 100 -or $apex - [math]::Max($from,$end) -lt 50) {
                throw "Missing jump to $name from the preceding deck on $Side round $round."
            }
            $null = Read-ComboLine $Side $round "OK observed ascent and landing on chase-$name"
        }
        $lastHeight = $ey * 10
        $line = Read-ComboLine $Side $round "GRAVITY_PARKOUR stage=$name owner=$owner at=(-?\d+,-?\d+,-?\d+) grounded=(True|False) stunned=False peak=(\d+)"
        if ($line -cnotmatch 'at=(-?\d+),(-?\d+),(-?\d+) grounded=(True|False) stunned=False peak=(\d+)$') {
            throw "Malformed GRAVITY_PARKOUR stage=$name on $Side round $round."
        }
        $ax,$ay,$az,$grounded,$peak = [int]$Matches[1],[int]$Matches[2],[int]$Matches[3],$Matches[4],[int]$Matches[5]
        if ([math]::Abs($ax - $ex) -gt $xzTol -or [math]::Abs($az - $ez) -gt $xzTol -or
            [math]::Abs($ay - $ey) -gt $yTol -or $grounded -cne 'True' -or ($owner -and ($peak -ge 350 -or $peak -lt $priorPeak))) {
            throw "Invalid parkour coordinate or state at $name on $Side round $round."
        }
        $priorPeak = $peak
    }
    if ($owner) {
        $chain = Read-ComboLine $Side $round 'GRAVITY_CHAIN steps=(\d+) distance=(\d+) peak=(\d+) jumps=(\d+) grounded=True stunned=False'
        if ($chain -cnotmatch 'steps=(\d+) distance=(\d+) peak=(\d+) jumps=(\d+) grounded=True stunned=False$' -or
            [int]$Matches[1] -le 20 -or [int]$Matches[2] -le 9500 -or [int]$Matches[3] -ne $priorPeak -or
            $priorPeak -le 0 -or [int]$Matches[4] -ne $decks) {
            throw "Invalid parkour chain metrics on $Side round $round."
        }
    }

    $chase = Read-ComboLine $Side $round "GRAVITY_CHASE stage=$($lastDeck[0]) owner=$owner at=\S+ jumps=$(if ($owner) {$decks} else {0})"
    $at = ($chase -split ' at=')[1].Split(' ')[0]
    Assert-ReorderAnchor $at ($lastDeck[1..3] -join ',') $lastDeck[4]
    if ([math]::Abs([int]$at.Split(',')[1] - $lastDeck[2]) -gt $lastDeck[5]) { throw "Mouse missed the final platform on $Side." }
    $bypass = Read-ComboLine $Side $round "GRAVITY_BYPASS owner=$(!$owner) at=\S+ steps=\d+ distance=\d+ peak=\d+"
    if ($bypass -cnotmatch ' at=(\S+) steps=(\d+) distance=(\d+) peak=(\d+)$') { throw 'Invalid bypass record.' }
    $at,$steps,$distance,$peak = $Matches[1],[int]$Matches[2],[int]$Matches[3],[int]$Matches[4]
    Assert-ReorderAnchor $at '606,0,625' 16
    if (($owner -and ($steps -or $distance -or $peak)) -or
        (!$owner -and ($steps -le 30 -or $distance -le 6000 -or $peak -notin 1..160))) {
        throw "Invalid chef bypass movement on $Side round $round."
    }
    $chefObject,$mouseObject = ($World.ids -split ',')[0..1]
    if (!$owner) {
        $chefOwner = $World.owners.Split(',')[0]
        foreach ($use in 'gravity-grab','gravity-release') {
            $null = Read-ComboLine $Side $round "INPUT use=$use owner=$chefOwner target=$mouseObject ticks=[1-9]\d*"
        }
    }
    $null = Read-ComboLine $Side $round "GRAVITY_GRAB stage=held chef=$chefObject mouse=$mouseObject held=True caught=0 trapped=0"
    $null = Read-ComboLine $Side $round "GRAVITY_GRAB stage=free chef=$chefObject mouse=$mouseObject held=False caught=0 trapped=0"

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
