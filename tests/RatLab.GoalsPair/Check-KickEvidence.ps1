# Called after the shared fixture, protocol and startup checks in Check-PairEvidence.
function Test-KickRecords {
    # Consume the two peers' records independently, including unsuccessful inputs.
    function Read-KickRecord([string]$Pattern) {
        $line = if ($trace.Count) { $trace.Dequeue() } else { '<end>' }
        if ($line -cmatch "^$Pattern$") { return $Matches }
        throw "$role r=$round expected $Pattern, got $line"
    }

    $server = $role -ceq 'host'
    $epochs = [Collections.Generic.HashSet[uint32]]::new()
    $rounds = ($events -creplace "^$role r=(\d+) .*",'$1') -join ''
    if ($rounds -cnotmatch '^0+1+2+3+4+5+6+7+$' -or
        @($events -cmatch ' r=[07] (KICK_|identity=|RETURN )| r=[0-6] PASS ').Count) {
        throw "Invalid Kick round order on $role."
    }
    foreach ($round in 1..6) {
        $rows = @($events -cmatch "^$role r=$round " -creplace "^$role r=$round ",'')
        $trace = [Collections.Generic.Queue[string]]::new([string[]]@($rows -cmatch '^(KICK_|identity=|RETURN |OK cleared kick )'))
        $cook = [int]($round % 2 -eq 0)
        $chef = $server -eq ($cook -eq 0)
        $deck = if ($round -le 2) { '4,11,7,3' } elseif ($round -le 4) { '1009,12,7,3' } else { '3,12,7,1' }
        foreach ($label in 'clean lobby and both Advanced reports','real actors and native restaurant',
            'two revealed goals in an unlocked tasks-only kick round','same world and chosen goals',
            'kick requests and counts stay on the expected endpoints','no unearned credit or extra star lost',
            'cleared tasks and local session') {
            $null = Get-ExpandedRecord "^OK $label$"
        }
        if ($server) { $null = Get-ExpandedRecord '^OK task kick defaults on and is active for the host only$' }
        $features = if ($round -in 3,4) { 384 } else { 128 }
        $world = Read-KickRecord "KICK_WORLD (?<body>epoch=(?<epoch>[1-9]\d*) chef=$cook rat=$(1-$cook) features=$features lock=0 stars=3 deck=$deck)"
        $epoch = [uint32]$world.epoch
        if (!$epochs.Add($epoch)) { throw "Reused Kick epoch $epoch on $role." }
        Compare-ExpandedRecord world $world.body
        $null = Read-KickRecord "identity=$($world.body) chefHere=$chef"

        $points = 0
        if ($round -le 2) {
            # Only the server owns the barrel timer. The sink's fill level is a network variable.
            $owner = [int](!$server)
            foreach ($goal in 'water','beer') {
                $devices = @()
                # KickValve waits for 6% fill or 0.9 s. Medium beer completes at 45 s.
                $minimum, $limit = if ($goal -eq 'water') { 60,1000 } else { 900,45000 }
                foreach ($attempt in 1,2) {
                    $step = "goal=$goal attempt=$attempt"
                    if ($server) {
                        $loss = Read-KickRecord "KICK_LOSS $step before=(?<before>[1-9]\d*) after=(?<after>\d+)"
                        $before = [int]$loss.before
                        $after = [int]$loss.after
                        $expected = if ($attempt -eq 1) { $before * .5 } else { $before * .75 }
                        if ($before -lt $minimum -or $before -gt $limit -or [math]::Abs($after - $expected) -gt 1) {
                            throw "Wrong valve reduction $step."
                        }
                    }
                    $count = if ($server) { $attempt } else { 0 }
                    $valve = Read-KickRecord "KICK_VALVE $step id=(?<id>0|[1-9]\d*) z=(?<z>-?\d+) open=False local=(?<value>-1|\d+) count=$count"
                    $devices += $valve.id
                    $station = "$($valve.id),$($valve.z)"
                    Compare-ExpandedRecord "$goal-$attempt" $station
                    if ($server -and [int]$valve.value -ne $after) { throw "Wrong host valve value $step." }
                    if ($goal -eq 'water') {
                        Compare-ExpandedRecord "fill-$attempt" $valve.value
                        if ($attempt -eq 1) { $water = $station }
                        elseif ($station -cne $water) { throw 'Kitchen faucet changed between kicks.' }
                    } else {
                        if (!$server -and $valve.value -cne '-1') { throw 'Guest reported a server-only beer timer.' }
                        # The three handles can share one NetworkObject. The probe orders them by Z.
                        if ($attempt -eq 1) { $firstZ = [int]$valve.z }
                        elseif ([int]$valve.z -le $firstZ) { throw 'Expected two different beer taps.' }
                    }
                }
                $type = if ($goal -eq 'water') { 'OpenFaucetInteractable' } else { 'BeerTapInteractable' }
                Test-GoalInput $type $devices
            }
        } else {
            $goals = if ($round -le 4) { 'paper','bell' } else { 'computer' }
            foreach ($goal in $goals) {
                $count = 0
                $station = $null
                $target = if ($goal -eq 'paper') { '0' } else { '[1-9]\d*' }
                $point = '-?\d+,-?\d+,-?\d+'
                $progress = if ($goal -eq 'computer') { 2 } else { 8 }
                $limit = @{ paper=20; bell=15; computer=4 }[$goal]
                foreach ($stage in 'cancel','first','second','zero','done') {
                    if ($stage -eq 'second' -and $goal -eq 'computer') { continue }
                    $step = "goal=$goal stage=$stage"
                    $submits = $stage -in 'first','second'
                    if ($chef) {
                        $bar = $stage -notin 'zero','done'
                        $use = Read-KickRecord "KICK_USE $step heldMs=(?<ms>[1-9]\d*) bar=$bar atMs=(?<sent>-1|\d+)"
                        $minHold = if ($stage -eq 'first') { 2100 } else { 1100 }
                        if (($stage -eq 'cancel' -and [int]$use.ms -ge 1000) -or
                            ($stage -ne 'cancel' -and [int]$use.ms -lt $minHold)) {
                            throw "Wrong hold duration $step."
                        }
                        if (($submits -and ([int]$use.sent -lt 1000 -or [int]$use.sent -gt [int]$use.ms)) -or
                            (!$submits -and [int]$use.sent -ne -1)) {
                            throw "Wrong kick submission $step."
                        }
                    }
                    # The rat finishes the goal before the final attempt. Only positive losses spend a kick.
                    if ($stage -eq 'done') { $progress = $limit; $points++ }
                    $before = $progress
                    if ($stage -in 'first','second','zero') {
                        $loss = [math]::Floor($before / (2 -shl $count))
                        $progress -= $loss
                        if ($loss -gt 0) { $count++ }
                    }
                    $visible = if ($server -or $chef) { $count } else { 0 }
                    $request = [int]($submits -and $server -and !$chef)
                    $ack = [int]($submits -and !$server -and $chef)
                    $previous = if ($submits -and ($server -or $chef)) { $count - 1 } else { -1 }
                    # Only successful progress changes make a sound. The host uses a local call, the guest a packet.
                    $play = [int]($progress -lt $before)
                    $packet = if ($server) { 0 } else { $play }
                    $at = if ($play) { $point } else { '-' }
                    $audio = Read-KickRecord "KICK_AUDIO $step target=(?<id>$target) packets=$packet calls=$play plays=$play source=(?<source>$point) at=(?<pos>$at)"
                    if ($play -and $audio.pos -cne $audio.source) { throw "Wrong sabotage sound position $step." }
                    $location = "$($audio.id):$($audio.source)"
                    if ($null -eq $station) {
                        $station = $location
                        Compare-ExpandedRecord "sound-$goal" $station
                    } elseif ($location -cne $station) { throw "Changed sabotage station $step." }
                    $null = Read-KickRecord "KICK_SAMPLE $step before=$before after=$progress count=$visible stars=$(3-$points) points=$points requests=$request previous=$previous counts=$ack"
                    $null = Get-ExpandedRecord "^OK one completion per successful kick $goal-$stage$"
                    $null = Get-ExpandedRecord "^OK score protection $goal-$stage$"
                    if ($goal -eq 'computer' -and $stage -ne 'done') {
                        $null = Get-ExpandedRecord "^OK same question after computer-$stage$"
                    }
                }
            }
        }
        $requests = if ($server -and $round -eq 4) { 4 } elseif ($server -and $round -eq 6) { 1 } else { 0 }
        $counts = if (!$server -and $round -eq 4) { 4 } elseif (!$server -and $round -eq 6) { 1 } else { 0 }
        $frames = if ($server) { '0' } else { '[1-9]\d*' }
        $sounds = if ($round -le 2) { 0 } elseif ($round -le 4) { 4 } else { 1 }
        $packets = if ($server) { 0 } else { $sounds }
        $null = Read-KickRecord "KICK_WIRE requests=$requests counts=$counts frames=$frames invalid=0 audioPackets=$packets calls=$sounds plays=$sounds"
        $null = Read-KickRecord "KICK_END epoch=$epoch stars=$(3-$points) points=$points"
        $null = Read-KickRecord "RETURN epoch=$epoch progress=0"
        $null = Read-KickRecord 'OK cleared kick counts and inputs'
        if ($trace.Count) { throw "Extra Kick observation on $role r=$round." }
    }
    $round = 7
    $rows = @($events -cmatch "^$role r=7 " -creplace "^$role r=7 ",'')
    $null = Get-ExpandedRecord '^OK clean exit$'
    $null = Get-ExpandedRecord "^PASS checks=[1-9]\d* token=$Token$"
}
