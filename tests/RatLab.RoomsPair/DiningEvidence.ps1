# Called from Check-ComboEvidence.ps1. The offer describes a requested map, the shape the one actually built.
function Assert-DiningRound {
    $selection = if ($round -eq $rounds) { 0 } else { @(2,3,1)[$round-1] }
    if ($offer) {
        $proposal = Read-ComboLine host $round "SCREEN_OFFER code=$offer seed=\d{1,6} bytes=6"
        $number = [int](($proposal -split ' seed=')[1] -split ' ')[0]
        if ($number -ge 999984 -or ($number -band 1) -ne $theme-1 -or
            ($selection -ge 2 -and (($number -shr 1) -band 1) -ne $selection-2)) {
            throw 'Dining proposal has a wrong season or opening.'
        }
    } else {
        $null = Read-ComboLine host $round 'SCREEN_OFFER code=0 seed=-1 bytes=0'
        $number = -1
    }
    $east = $code -ne 0 -and ($number -band 2) -ne 0
    $x = if ($east) { 9800 } else { 7700 }
    $z = if ($east) { 316 } else { 268 }
    foreach ($side in 'host','one') {
        $server = $side -ceq 'host'
        $local = if ($server) { $selection } elseif ($selection -eq 2) { 3 } else { 2 }
        $config = if (!$server -and $missing) { 'absent' } else { "$local default=0" }
        $null = Read-ComboLine $side $round "SCREEN_CONFIG local=$config"
        $null = Read-ComboLine $side $round 'OK native listed cards, active pair and kitchen sink unchanged'
        $null = Read-ComboLine $side $round 'OK both peers agree on the dining screen, opening and seed'
        $null = Read-ComboLine $side $round 'OK dining screen released after returning to lobby'
        if (@($records[$side] -cmatch " r=$round (BELL_DRAW|COMBO_ROW|COMBO_HINT|COMBO_SCORE|CHALLENGE_SCORE|ANNEX) ").Count) {
            throw 'Unexpected goal intervention in a screen round.'
        }
        $mouse = $server -eq ($round % 2 -eq 0)
        $expected = @('CONFIG'
            if ($server) { 'OFFER' }
            'SHAPE'
            'COMBO_WORLD'
            if ($code) {
                if ($mouse) { 'WALK' }
                'EXIT'
            }
            'COMBO_RETURN'
        )
        $events = @($records[$side] -cmatch " r=$round (SCREEN_|COMBO_WORLD |COMBO_RETURN )" |
            ForEach-Object { ($_ -split " r=$round (?:SCREEN_)?")[1].Split(' ')[0] })
        if (($events -join ',') -cne ($expected -join ',')) { throw "Wrong dining events on $side round $round" }
        if (!$code) {
            $null = Read-ComboLine $side $round "SCREEN_SHAPE code=0 seed=-1 east=False theme=$theme clear=16 walls=0 chefBlocks=0 built=0"
            $null = Read-ComboLine $side $round 'OK no dining screen or offer left on the native map'
            continue
        }
        $built = if ($server) { 2 } else { 1 }
        $null = Read-ComboLine $side $round "SCREEN_SHAPE code=$code seed=$number east=$east theme=$theme clear=4 walls=12 chefBlocks=2 built=$built"
        $null = Read-ComboLine $side $round 'OK control blocked under loading mask after map release and restored on play'
        $null = Read-ComboLine $side $round 'OK five visible screen meshes with matching collisions'
        $null = Read-ComboLine $side $round 'OK screen blocks the chef capsule and has a solid top'
        if ($mouse) {
            $walk = Read-ComboLine $side $round 'SCREEN_WALK x=\d+ steps=\d+ distance=\d+ peak=\d+'
            if ($walk -cnotmatch ' x=(\d+) steps=(\d+) distance=(\d+) peak=(\d+)$' -or
                [math]::Abs([int]$Matches[1] - $x) -gt 75 -or [int]$Matches[2] -lt 35 -or
                [int]$Matches[3] -lt 1000 -or [int]$Matches[4] -notin 1..160) { throw 'Invalid dining walk.' }
        }
        $arrival = Read-ComboLine $side $round 'SCREEN_EXIT at=\d+,\d+,\d+'
        $position = ($arrival -split ' at=')[1] -split ','
        if ([math]::Abs([int]$position[0] - $x/10) -gt 12 -or [math]::Abs([int]$position[2] - $z) -gt 12) {
            throw 'The other player did not observe the dining exit.'
        }
    }
    return $number
}
