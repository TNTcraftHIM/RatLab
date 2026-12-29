# Both endpoints must independently see the matching stock wall or the pantry hatch.
function Assert-PantryRound([string]$Side) {
    $open = $annex -and $room -eq 6
    $chef = ($Side -ceq 'host') -eq ($round % 2 -eq 1)
    $shape = if ($open) { 'original=0 panels=10 clear=4 walls=6 chefBlocks=2' }
        else { 'original=2 panels=0 clear=0 walls=10 chefBlocks=0' }
    $null = Read-ComboLine $Side $round "PANTRY_SHAPE $shape"
    foreach ($id in 38,39) {
        $null = Read-ComboLine $Side $round "OK kitchen wall $id and crawlspace edge match this round"
    }
    $null = Read-ComboLine $Side $round 'OK original kitchen rack above the pantry route'
    $order = @('PANTRY_SHAPE','COMBO_WORLD'
        if ($annex) { 'COMBO_END' }
        if ($open) {
            if ($chef) { 'PANTRY_CHEF' }
            'PANTRY_EXIT storage'
            foreach ($stop in 'kitchen','pantry') {
                if (!$chef) { "PANTRY_WALK $stop" }
                "PANTRY_EXIT $stop"
            }
        }
        'COMBO_RETURN'
    )
    $events = @(foreach ($line in $records[$Side]) {
        if ($line -cmatch " r=$round (PANTRY_\S+|COMBO_(?:WORLD|END|RETURN))(?: side=(\w+))? ") {
            if ($Matches[2]) { "$($Matches[1]) $($Matches[2])" } else { $Matches[1] }
        }
    })
    if (($order -join ',') -cne ($events -join ',')) { throw "Unexpected pantry actions on $Side round $round." }
    if (!$open) { return }
    foreach ($stop in 'storage','kitchen','pantry') {
        $kitchen = $stop -eq 'kitchen'
        $doors = $stop -eq 'storage'
        $x = if ($doors) { -495 } elseif ($kitchen) { -375 } else { -855 }
        $z = if ($doors) { -1600 } else { -960 }
        $tolerance = if ($doors) { 20 } else { 12 }
        $exit = Read-ComboLine $Side $round "PANTRY_EXIT side=$stop at=-\d+,-?\d+,-\d+"
        $point = ($exit -split ' at=')[1] -split ','
        if ([math]::Abs([int]$point[0] - $x) -gt $tolerance -or [math]::Abs([int]$point[2] - $z) -gt $tolerance) {
            throw "Wrong pantry exit $stop on $Side round $round."
        }
        if ($chef -ne $doors) { continue }
        $tag = if ($chef) { 'PANTRY_CHEF gates=2' } else { "PANTRY_WALK side=$stop z=-\d+" }
        $motion = Read-ComboLine $Side $round "$tag steps=\d+ distance=\d+ peak=\d+ span=\d+"
        $distance = if ($chef) { 13500 } else { 4500 }
        if ($motion -cnotmatch ' steps=(\d+) distance=(\d+) peak=(\d+) span=(\d+)$' -or
            [int]$Matches[1] -le 100 -or [int]$Matches[2] -lt $distance -or [int]$Matches[3] -notin 1..160 -or
            [int]$Matches[4] -gt 120) { throw "Discontinuous pantry walk to $stop." }
        if (!$chef -and ($motion -cnotmatch ' z=(-\d+) ' -or [math]::Abs([int]$Matches[1] + 9600) -gt 75)) {
            throw "Missed pantry opening towards $stop."
        }
    }
}
