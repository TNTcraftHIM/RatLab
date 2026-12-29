#Requires -Version 7.0
# Read the same two peer logs as the other goal scenarios. Flowing cup levels may
# differ slightly between deliveries. A paused level and deadline must match.
function Test-PourRecords {
    $previous = '0'
    foreach ($round in 1,2) {
        $rows = @($events -cmatch "^$role r=$round " -creplace "^$role r=$round ",'')
        $rat = if ($round -eq 1) { 'one' } else { 'host' }
        $chef = $role -ne $rat
        $identity = Get-ExpandedRecord '^identity='
        if ($identity -cnotmatch "^identity=(?<body>(?<epoch>[1-9]\d*)\|(?<c>\d+)\|(?<r>\d+)\|(?<chef>\d+)\|(?<rat>\d+)\|7,12,1005,3\|(?<devices>\d+(?:,\d+){4})\|(?<z>-?\d+,-?\d+,-?\d+)) chefHere=$chef$") {
            throw "Invalid pour identity $identity"
        }
        $epoch = $Matches.epoch
        $owner = if ($chef) { $Matches.chef } else { $Matches.rat }
        $devices = $Matches.devices.Split(',')
        $z = [int[]]$Matches.z.Split(',')
        if ($Matches.c -eq $Matches.r -or $epoch -eq $previous -or
            ($Matches.rat -eq '0') -ne ($round -eq 2) -or ($Matches.chef -eq '0') -ne ($round -eq 1) -or
            $z[0] -ge $z[1] -or $z[1] -ge $z[2]) { throw 'Invalid pour roles, stations or round.' }
        Compare-ExpandedRecord identity $Matches.body
        $previous = $epoch
        $null = Get-ExpandedRecord '^POOL step=1 enabled=16 lock=3$'
        if (@($rows -cmatch '^POOL ').Count -ne 1) { throw 'Unexpected pour options.' }
        if ($role -eq 'host') {
            $null = Get-ExpandedRecord '^POUR-DRAW stock=7,12,5,3 count=[1-9]\d* seed=[1-9]\d* pool=16$'
            $null = Get-ExpandedRecord '^OK pour replaces the third stock goal only$'
        } elseif (@($rows -cmatch '^POUR-DRAW ').Count) { throw 'Pour draw on guest.' }
        foreach ($item in 'clean lobby and both Advanced reports','real actors and native restaurant',
            'three closed stock beer taps with separate streams and a sober rat',
            'one rat, a third main pour card and the original reserve','same world and chosen goals',
            'hidden bar has no prompt, short entry or scout point',
            'revealed bar points to the tap and only the rat can open it',
            'one running tap is the active scout point','closing actor in reach',
            'no reserve, scout point or extra lock after pouring',
            'one pour credit on the native scoreboard and exact input count',
            'cleared tasks and local session','bar, cup and actor released at lobby') {
            $null = Get-ExpandedRecord "^OK $([regex]::Escape($item))$"
        }
        $locks = @($rows -cmatch '^POUR-LOCK ')
        if ($locks.Count -ne 2) { throw 'Missing pour lock.' }
        $last = 0
        foreach ($n in 1,2) {
            $null = Get-ExpandedRecord "^OK paused tap rejects input and preserves the cup $n$"
            $null = Get-ExpandedRecord "^OK resumes without counting paused time $n$"
            if ($locks[$n-1] -cnotmatch "^POUR-LOCK n=$n until=(?<deadline>[1-9]\d*) marks=(?<marks>\d+) open=$($n-1) points=$n stars=$(3-$n)$" -or
                ($n -eq 1 -and $Matches.marks -ne '0') -or ($n -eq 2 -and [int]$Matches.marks -notin 1..84)) {
                throw "Invalid pour lock $n."
            }
            $next = [BitConverter]::Int64BitsToDouble([long]$Matches.deadline)
            if (![double]::IsFinite($next) -or $next -le $last) { throw 'Stale pour lock.' }
            $last = $next
            Compare-ExpandedRecord "pour-lock-$n" $locks[$n-1]
        }
        $pages = @($rows -cmatch '^POUR-PAGE ')
        $target = '85～100 格全关，厨师关完也算。'
        if ($pages.Count -ne (2+$round) -or
            $pages[0] -cne "POUR-PAGE marks=0 plan=去吧台开酒头，每开一个每秒加 5 格。$target short=去吧台开酒头，85～100 格全关" -or
            $pages[1] -cnotmatch "^POUR-PAGE marks=([4-9]|[1-7]\d|8[0-4]) plan=吧台接酒 \1 格 · 开着 1 个酒头~$target short=开着 1 个酒头 · \1 格，85～100 格全关$" -or
            $pages[-1] -cnotmatch "^POUR-PAGE marks=(8[6-9]|9\d) plan=快关酒头，还剩 1 个 · \1 格~$target short=快关酒头，还剩 1 个 · \1 格$") {
            throw 'Wrong pour task pages.'
        }
        $closeMark = $Matches[1]
        $sips = @($rows -cmatch '^POUR-SIP ')
        if ($sips.Count -ne ($round-1) -or ($round -eq 2 -and (
            $sips[0] -cnotmatch '^POUR-SIP before=(?<a>10[1-8]) after=(?<b>8[5-9]|9\d|100) drunk=200 points=2$' -or
            ([int]$Matches.a - [int]$Matches.b) -notin 5..16))) { throw 'Invalid pour rescue.' }
        if ($round -eq 2) {
            $level = $Matches.a
            if ($pages[2] -cne "POUR-PAGE marks=$level plan=对准酒流喝一口 · $level 格。每口最多减 15 格，醉满无效。超量时全关会清零。 short=对准酒流喝一口 · $level 格") {
                throw 'Wrong pour rescue page.'
            }
        }
        $closer = if ($round -eq 1) { 'rat' } else { 'chef' }
        $close = Get-ExpandedRecord '^POUR-CLOSE '
        if ($close -cne "POUR-CLOSE marks=$closeMark by=$closer points=2 stars=1") { throw 'Wrong pour close.' }
        $awards = @($rows -cmatch '^AWARD ')
        $goals = 7,12,1005
        if ($awards.Count -ne 3) { throw 'Wrong count of native awards.' }
        for ($i=0; $i -lt 3; $i++) {
            if ($awards[$i] -cne "AWARD id=$($goals[$i]) left=$(2-$i) actor=$rat titleAndCredit=True") {
                throw "Wrong pour award $i."
            }
        }
        $bell = Get-ExpandedRecord '^BELL rings=[1-9]\d* points=2 stars=1$'
        Compare-ExpandedRecord bell $bell
        $rings = [int]($bell.Split(' ')[1].Split('=')[1])
        if ($rings -notin 2..100) { throw 'Invalid pour bell count.' }
        $inputs = if ($chef) { $round - 1 } else { 5 + $rings }
        if (@($rows -cmatch '^INPUT ').Count -ne $inputs) { throw 'Wrong pour input count.' }
        if ($chef) {
            if ($round -eq 2) { Test-GoalInput BeerTapInteractable @($devices[3]) }
        } else {
            if (@($rows -cmatch '^AIM station=BeerTapInteractable eye=.+ key=.+ label=.+$').Count -ne (3-$round) -or
                @($rows -cmatch '^AIM station=AlcoholInteractable eye=.+ key=.+ label=.+$').Count -ne ($round-1)) {
                throw 'Wrong pour aim.'
            }
            Test-GoalInput PushableBottle @($devices[0])
            Test-GoalInput BellInteractable (@($devices[1]) * $rings)
            Test-GoalInput BeerTapInteractable (@($devices[3]) * (5-$round))
            if ($round -eq 2) { Test-GoalInput AlcoholInteractable @($devices[4]) }
        }
        $null = Get-ExpandedRecord "^END result=RatsCompletedGoals rat=$rat goals=3 stars=0 awards=3 inputs=$inputs$"
        $wire = Get-ExpandedRecord '^POUR-WIRE '
        if ($wire -cnotmatch '^POUR-WIRE frames=(?<frames>\d+) locks=(?<locks>\d+) levels=(?<levels>\d+) invalid=0$' -or
            ($role -eq 'host' -and $wire -cne 'POUR-WIRE frames=0 locks=0 levels=0 invalid=0') -or
            ($role -eq 'one' -and ([int]$Matches.frames -le 20 -or $Matches.locks -ne '2' -or
                [int]$Matches.levels -notin 21..117 -or [int]$Matches.levels -gt [int]$Matches.frames))) { throw 'Invalid pour wire.' }
        $null = Get-ExpandedRecord "^RETURN epoch=$epoch progress=0$"
    }
    $round = 3
    $rows = @($events -cmatch "^$role r=3 " -creplace "^$role r=3 ",'')
    $null = Get-ExpandedRecord '^OK clean exit$'
    $null = Get-ExpandedRecord "^PASS checks=[1-9]\d* token=$Token$"
}
