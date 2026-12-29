#Requires -Version 7.0
# Reconstruct the two running intervals from receiver-side changes and native credit times.
function Test-SinkRecords {
    $previous = '0'
    foreach ($round in 1,2) {
        $rows = @($events -cmatch "^$role r=$round " -creplace "^$role r=$round ",'')
        $rat = if ($round -eq 1) { 'one' } else { 'host' }
        $chef = $role -ne $rat
        $first = $round - 1
        $other = 1 - $first
        $startMask = 1 -shl $first
        $stopMask = 1 -shl $other
        $identity = Get-ExpandedRecord '^identity='
        if ($identity -cnotmatch "^identity=(?<body>(?<epoch>[1-9]\d*)\|(?<c>\d+)\|(?<r>\d+)\|(?<chef>\d+)\|(?<rat>\d+)\|12,1006,7,3\|(?<ids>\d+(?:,\d+){3})) chefHere=$chef$") {
            throw "Invalid faucet identity $identity"
        }
        $epoch = $Matches.epoch
        $devices = $Matches.ids.Split(',')
        $owner = if ($chef) { $Matches.chef } else { $Matches.rat }
        if ($epoch -eq $previous -or $Matches.c -eq $Matches.r -or $devices[0] -eq $devices[1] -or
            ($Matches.rat -eq '0') -ne ($round -eq 2) -or ($Matches.chef -eq '0') -ne ($round -eq 1)) {
            throw 'Wrong faucet round, owner or handle.'
        }
        Compare-ExpandedRecord identity $Matches.body
        $previous = $epoch
        $null = Get-ExpandedRecord '^POOL step=1 enabled=32 lock=3 priority=1$'
        if (@($rows -cmatch '^POOL ').Count -ne 1) { throw 'Unexpected faucet options.' }
        foreach ($label in 'only the host edits the opening priority','only the host enables both faucets',
            'clean lobby and both Advanced reports','real actors and native restaurant','same world and chosen goals',
            'both original sinks idle and excluded from the opening deck','priority faucet card visible in a task-only round',
            'unopened faucet allows rat and excludes chef','single faucet stays empty and points to the other station',
            'chef interruption freezes water and leaves the rat a restart','reopen preserves accumulated flow',
            'faucets score only once and the spare stays unused','three rat credits and exact faucet inputs on native scoreboard',
            'both faucet locks arrive without a custom progress byte','cleared tasks and local session',
            'faucets, actor and time cleared in lobby') {
            $null = Get-ExpandedRecord "^OK $([regex]::Escape($label))$"
        }
        $paused = Get-ExpandedRecord '^SINK-PAUSE '
        if ($paused -cnotmatch "^SINK-PAUSE mask=$stopMask seconds=([2-4]) points=0 stars=3$") { throw 'Invalid faucet interruption.' }
        $saved = [int]$Matches[1]
        Compare-ExpandedRecord pause $paused
        $locks = @($rows -cmatch '^SINK-LOCK ')
        if ($locks.Count -ne 2) { throw 'Wrong number of faucet locks.' }
        $until = 0.0
        foreach ($n in 1,2) {
            $mask = if ($n -eq 1) {3} else {0}
            if ($locks[$n-1] -cnotmatch "^SINK-LOCK n=$n until=(?<stamp>\d+) mask=$mask seconds=(?<level>\d+) points=$n stars=$(3-$n)$") {
                throw "Wrong faucet lock $n."
            }
            $deadline = [BitConverter]::Int64BitsToDouble([long]$Matches.stamp)
            $level = [int]$Matches.level
            if (![double]::IsFinite($deadline) -or $deadline -le $until -or
                ($n -eq 1 -and $level -notin $saved..7) -or ($n -eq 2 -and $level -ne 8)) { throw 'Invalid frozen faucet state.' }
            if ($n -eq 1) { $locked = $level }
            $until = $deadline
            Compare-ExpandedRecord "flow-$n" $locks[$n-1]
            $null = Get-ExpandedRecord "^OK same frozen water and deadline $n$"
            $null = Get-ExpandedRecord "^OK flow excludes the native lock $n$"
        }
        $pages = @($rows -cmatch '^SINK-PAGE ')
        $places = '厨房','洗手间'
        $single = "去$($places[$other])开水龙头 · 0/8 秒"
        $closed = "去$($places[$first])开水龙头 · $saved/8 秒"
        if ($pages.Count -ne 5 -or
            $pages[0] -cne 'SINK-PAGE step=opening mask=0 seconds=0 plan=打开厨房和洗手间的水龙头，同时放水累计 0/8 秒。关水暂停，重开继续。 short=厨房和洗手间同时放水 · 0/8 秒' -or
            $pages[1] -cne "SINK-PAGE step=single mask=$startMask seconds=0 plan=$single short=$single" -or
            $pages[2] -cne 'SINK-PAGE step=both mask=3 seconds=2 plan=两边都在放水 · 2/8 秒 short=两边都在放水 · 2/8 秒' -or
            $pages[3] -cne "SINK-PAGE step=closed mask=$stopMask seconds=$saved plan=$closed short=$closed" -or
            $pages[4] -cnotmatch '^SINK-PAGE step=resumed mask=3 seconds=([1-7]) plan=两边都在放水 · \1/8 秒 short=两边都在放水 · \1/8 秒$' -or
            [int]$Matches[1] -lt $locked) { throw 'Wrong faucet book or short list.' }
        if ($role -eq 'host') {
            $draw = Get-ExpandedRecord '^SINK-DRAW '
            if ($draw -cnotmatch '^SINK-DRAW stock=12,5,7,3 count=18 seed=[1-9]\d* ordinary=([4-9]|1[0-8]) pool=32$') {
                throw 'Expected an ordinary miss before faucet priority.'
            }
            $null = Get-ExpandedRecord '^OK priority adds faucets to the second slot after a miss$'
            $edges = @($rows -cmatch '^SINK-EDGE ')
            $masks = $startMask,3,$stopMask,3
            if ($edges.Count -ne 4) { throw 'Wrong accepted faucet toggle count.' }
            $times = @()
            for ($i=0; $i -lt 4; $i++) {
                if ($edges[$i] -cnotmatch "^SINK-EDGE mask=$($masks[$i]) at=(\d+)$") { throw 'Wrong faucet toggle order.' }
                $time = [BitConverter]::Int64BitsToDouble([long]$Matches[1])
                if (![double]::IsFinite($time) -or ($i -gt 0 -and $time -le $times[-1])) { throw 'Stale faucet event.' }
                $times += $time
            }
            $before = $times[2] - $times[1]
            # The second native award's lock ends three seconds after the award. The first lock pauses flow for three seconds.
            $after = $until - 6 - $times[3]
            $total = $before + $after
            $flow = Get-ExpandedRecord '^SINK-TIME '
            if ($times[1] - $times[0] -lt 1 -or $times[3] - $times[2] -lt 1 -or
                [Math]::Floor($before + 0.000001) -ne $saved -or $after -le 0 -or $total -lt 7.999 -or $total -ge 8.4 -or
                $flow -cnotmatch '^SINK-TIME before=(\d+) after=(\d+) total=(\d+)$' -or
                [Math]::Abs($before*1000 - [int]$Matches[1]) -gt 1 -or
                [Math]::Abs($after*1000 - [int]$Matches[2]) -gt 1 -or
                [Math]::Abs($total*1000 - [int]$Matches[3]) -gt 1) { throw 'Incorrect faucet time budget.' }
        } elseif (@($rows -cmatch '^SINK-(DRAW|EDGE|TIME) ').Count) { throw 'Server-only faucet evidence on guest.' }
        $bell = Get-ExpandedRecord '^SINK-BELL rings=[1-9]\d* points=1 stars=2$'
        Compare-ExpandedRecord bell $bell
        $rings = [int]($bell.Split(' ')[1].Split('=')[1])
        if ($rings -notin 2..100) { throw 'Invalid faucet bell count.' }
        $awards = @($rows -cmatch '^AWARD ')
        $ids = 12,1006,7
        if ($awards.Count -ne 3) { throw 'Wrong faucet credit count.' }
        for ($i=0; $i -lt 3; $i++) {
            if ($awards[$i] -cne "AWARD id=$($ids[$i]) left=$(2-$i) actor=$rat titleAndCredit=True") { throw "Wrong faucet award $i." }
        }
        $uses = @($rows -cmatch '^SINK-USE ')
        $steps = if ($chef) { 'interrupt' } else { 'first','both','resume' }
        $indexes = $first,$other,$first
        if ($uses.Count -ne $steps.Count) { throw 'Wrong faucet action count.' }
        for ($i=0; $i -lt $uses.Count; $i++) {
            if ($uses[$i] -cnotmatch "^SINK-USE step=$(@($steps)[$i]) index=$($indexes[$i]) mm=(\d+) reach=(\d+)$" -or
                [int]$Matches[1] -gt [int]$Matches[2] -or (!$chef -and [int]$Matches[2] -ne 750)) { throw 'Wrong faucet reach.' }
        }
        $inputs = if ($chef) { 2 } else { $rings + 4 }
        if (@($rows -cmatch '^INPUT ').Count -ne $inputs) { throw 'Wrong faucet input count.' }
        if ($chef) {
            Test-GoalInput OpenFaucetInteractable @($devices[$first],$devices[$first])
        } else {
            Test-GoalInput OpenFaucetInteractable $devices[$indexes]
            Test-GoalInput BellInteractable (@($devices[2]) * $rings)
            Test-GoalInput PushableBottle @($devices[3])
        }
        $null = Get-ExpandedRecord "^END result=RatsCompletedGoals rat=$rat goals=3 stars=0 awards=3 inputs=$inputs$"
        $wire = Get-ExpandedRecord '^SINK-WIRE '
        if (($role -eq 'host' -and $wire -cne 'SINK-WIRE frames=0 locks=0 invalid=0') -or
            ($role -eq 'one' -and ($wire -cnotmatch '^SINK-WIRE frames=(\d+) locks=2 invalid=0$' -or [int]$Matches[1] -le 20))) {
            throw 'Invalid faucet wire evidence.'
        }
        $null = Get-ExpandedRecord "^RETURN epoch=$epoch progress=0$"
    }
    $round = 3
    $rows = @($events -cmatch "^$role r=3 " -creplace "^$role r=3 ",'')
    $null = Get-ExpandedRecord '^OK clean exit$'
    $null = Get-ExpandedRecord "^PASS checks=[1-9]\d* token=$Token$"
}
