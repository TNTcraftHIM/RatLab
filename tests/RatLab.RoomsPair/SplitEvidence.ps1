# COMBO_WORLD already agrees on both peers. Check live transitions and each side's physical contact.
function Assert-SplitRound {
    $peer = @{}
    foreach ($side in 'host','one') {
        $null = Read-ComboLine $side $round 'OK NativeUnfinishedDiner root follows the selected map'
        $events = @($records[$side] -cmatch " r=$round (COMBO_WORLD|SPLIT_\w+|REORDER_NATURAL) ")
        if ($round -eq 3) {
            $null = Read-ComboLine $side $round 'OK split geometry and collision overrides cleared on stock replay'
            if ($events.Count -ne 2) { throw "Unexpected split events in stock round on $side." }
            continue
        }
        if ($events.Count -ne 9 -or $events[-1] -cnotmatch ' REORDER_NATURAL ' -or
            $events[0] -cnotmatch ' COMBO_WORLD .+ pieces=(\d+) tab=\d+$') {
            throw "Missing or misplaced split observations on $side round $round."
        }
        $total = [int]$Matches[1]
        $mouse = ($side -ceq 'one') -eq ($round -eq 1)
        $peer[$side] = $states = @{}
        $ngo = $wall = 0
        foreach ($phase in 'initial','warning','first','second') {
            $i = @{ initial=1; warning=2; first=3; second=5 }[$phase]
            if ($events[$i] -cnotmatch " SPLIT_STATE phase=$phase half=(?<half>\d+) east=(?<east>True|False) west=(?<west>True|False) warned=(?<warning>True|False) ngo=(?<ngo>\d+\.\d+) due=(?<due>\d+\.\d+) wall=(?<wall>\d+\.\d+) twins=(?<active>\d+)/$total$") {
                throw "Invalid split observation $phase on $side round $round."
            }
            $states[$phase] = $s = $Matches
            $offset = if ($phase -ceq 'first') { 1 } elseif ($phase -ceq 'second') { 2 } else { 0 }
            $half = [int]$states.initial.half + $offset
            $east = $half % 2 -eq 0
            $due = [double]$s.due
            if ([int]$s.half -ne $half -or $s.east -cne "$east" -or $s.west -cne "$(!$east)" -or
                $s.warning -cne "$($phase -ceq 'warning')" -or [int]$s.active -le 0 -or [int]$s.active -ge $total -or
                [double]$s.ngo -le $ngo -or [double]$s.wall -le $wall -or
                ($phase -cne 'second' -and $s.due -cne $states.initial.due)) {
                throw "Invalid material, collision or clock at $phase on $side round $round."
            }
            $ngo,$wall = [double]$s.ngo,[double]$s.wall
            if (!$offset) {
                if (($i -eq 1 -and $due - $ngo -lt 2) -or ($i -eq 2 -and ($due - $ngo -lt 1 -or $due - $ngo -gt 2))) {
                    throw "Incorrect split warning window on $side round $round."
                }
                continue
            }

            # Each 25-second slot contains one swap, scheduled 18 to 25 seconds into the slot.
            $slotTime = $due - ($half - 1) * 25
            if ($slotTime -lt 18 -or $slotTime -gt 25 -or [math]::Abs($ngo - $due) -gt .25) {
                throw "Off-schedule furniture swap on $side round $round."
            }
            $contact = $events[$i+1]
            if ($east) {
                if ($contact -cnotmatch " SPLIT_TOP half=$half owner=$mouse at=(\S+) top=(\d+) settled=True$" -or
                    [int]$Matches[2] -notin 1100..1200 -or [math]::Abs([int]$Matches[1].Split(',')[1]*10 - [int]$Matches[2]) -gt 65) {
                    throw "Mouse did not settle on the white table on $side."
                }
                Assert-ReorderAnchor $Matches[1] '1245,115,-630' 15
            } else {
                if ($contact -cnotmatch " SPLIT_CROSS half=$half owner=$mouse from=(\S+) to=(\S+) samples=(\d+) step=(\d+)$" -or
                    [int]$Matches[3] -lt 8 -or [int]$Matches[4] -notin 1..550) {
                    throw "Missing continuous white-bar crossing on $side."
                }
                $from,$to = $Matches[1],$Matches[2]
                Assert-ReorderAnchor $from '675,0,-930' 16
                Assert-ReorderAnchor $to '430,0,-930' 16
                if ([math]::Abs([int]$from.Split(',')[1]) -gt 12 -or [math]::Abs([int]$to.Split(',')[1]) -gt 12) {
                    throw "Bar crossing left the floor on $side."
                }
            }
        }
        $null = Read-ComboLine $side $round 'OK two observed real swaps match the server schedule and peer'
        $interval = [double]$states.second.ngo - [double]$states.first.ngo
        if ($events[7] -cnotmatch ' SPLIT_PAIR interval=(?<interval>\d+\.\d+) serverMs=(?<ngo>\d+\.\d+) wallMs=(?<wall>\d+\.\d+)$' -or
            $interval -lt 18 -or $interval -gt 32 -or [math]::Abs($interval - [double]$Matches.interval) -gt .0002 -or
            [math]::Abs($interval - ([double]$states.second.due - [double]$states.first.due)) -gt .2502) {
            throw "Invalid split interval on $side round $round."
        }
        $states.pair = $Matches
    }
    if ($round -eq 3) { return }
    foreach ($phase in 'initial','warning','first','second') {
        $a,$b = $peer.host[$phase],$peer.one[$phase]
        if ($a.half -ne $b.half -or $a.due -ne $b.due -or $a.active -ne $b.active) {
            throw "Different split state at $phase in round $round."
        }
    }
    foreach ($clock in 'ngo','wall') {
        $skew = [math]::Max([math]::Abs([double]$peer.host.first[$clock] - [double]$peer.one.first[$clock]),
            [math]::Abs([double]$peer.host.second[$clock] - [double]$peer.one.second[$clock])) * 1000
        foreach ($side in 'host','one') {
            $reported = [double]$peer[$side].pair[$clock]
            if ($reported -ge 250 -or [math]::Abs($reported - $skew) -gt .11) {
                throw "Peer split timing mismatch on $clock in round $round."
            }
        }
    }
    Write-Host "Split round $round interval=$($peer.host.pair.interval)s serverMs=$($peer.host.pair.ngo) wallMs=$($peer.host.pair.wall)"
}
