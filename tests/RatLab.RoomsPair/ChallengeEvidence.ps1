# Loaded by Check-ComboEvidence.ps1. Read the configured flags separately from effective round state.
function Assert-Preset([string]$Side, [string]$Epoch, [string]$Placement, [string]$Cook, [string]$Mouse) {
    $server = $Side -ceq 'host'
    $local = "roles=$($server -and $roles) tasks=$($server -and $tasks)"
    $set = $round -eq 1 -or ($mix -and $round -in 2,5)
    $chef = $server -eq ($round % 2 -eq 1)
    $actor = if ($chef) { 'chef' } else { 'rat' }
    $body = if ($chef) { $Cook } else { $Mouse }
    $owner = [int](!$server)
    $live = "$local set=False stations=$challenge epoch=$Epoch layout=$Placement"
    $expected = @(
        "PRESET stage=lobby $local set=$set stations=False epoch=0 layout=0"
        "PRESET stage=live $live"
        "CONTROL role=$actor owner=$owner body=$body control=True mask=False"
        'COMBO_WORLD'
        if ($challenge) { 'CHALLENGE_SCORE' }
        if ($nativeBell -and $room) { 'COMBO_END'; 'ANNEX' }
        "PRESET stage=done $live"
        "PRESET stage=returned $local set=False stations=False epoch=0 layout=0"
        'COMBO_RETURN'
    )
    $actual = @($records[$Side] -cmatch " r=$round (PRESET|CONTROL|COMBO_WORLD|CHALLENGE_SCORE|ANNEX|COMBO_RETURN|COMBO_END) " |
        ForEach-Object {
            $row = ($_ -split " r=$round ")[1]
            if ($row -cmatch '^(PRESET|CONTROL) ') { $row }
            elseif ($nativeBell -or !$row.StartsWith('COMBO_END ')) { ($row -split ' ')[0] }
        })
    if ($Cook -eq $Mouse -or ($actual -join '|') -cne ($expected -join '|')) {
        throw "Incorrect settings, ownership or round order for $Side in $mode round $round."
    }
}

function Assert-Challenge {
    $actual = $null
    if ($conflict) {
        $offer = Read-ComboLine host $round 'OFFER mode=3 bytes=6 seed=\d{1,6}'
        $number = [int]($offer -split 'seed=')[1]
        if ($number -ge 999984 -or $number % 24 -ne 10) { throw 'Expected the E1 remix.' }
        $remaining = 'TriggerAlarm'
        $rat = 'host'
    } else {
        $null = Read-ComboLine host $round 'DRAWING OFFER mode=0 bytes=6 code=1000001'
        $remaining = 'OverflowSinkKitchen'
        $rat = 'one'
    }
    foreach ($side in 'host','one') {
        $built = if ($side -ceq 'host') { 2 } else { 1 }
        $null = Read-ComboLine $side $round 'OK control blocked under loading mask after map release and restored on play'
        $null = Read-ComboLine $side $round 'OK challenge owns both native objectives with no Advanced frame'
        $null = Read-ComboLine $side $round 'OK cards on native game screen'
        $null = Read-ComboLine $side $round 'OK same geometry, task order, altar, bell, player IDs and epoch'
        $null = Read-ComboLine $side $round "NOTICE goal=RingBell title=$($rat)连续敲响了服务铃！"
        $null = Read-ComboLine $side $round "CHALLENGE_SCORE rings=10 points=1 stars=1 remaining=$remaining control=True"
        $null = Read-ComboLine $side $round 'OK combo cleanup releases roots, item anchor, sync, bell, and session'
        $null = Read-ComboLine $side $round 'COMBO_RETURN active=False room=0 epoch=0 placement=0 goals=4'
        if (@($records[$side] -cmatch " r=$round (COMBO_(ACTOR|ROSTER|ROW|WALK|SCORE|HINT|END)|NATIVE_DECK|BELL_DRAW|PASSAGE) ").Count) {
            throw 'Unexpected Advanced or passage evidence during a challenge.'
        }
        if ($conflict) {
            $null = Read-ComboLine $side $round "LIVE mode=3 seed=$number layout=4 spot=1 theme=1 built=$built mask=False"
            $null = Read-ComboLine $side $round 'OK native two-star bell and alarm draw'
            $null = Read-ComboLine $side $round 'OK both bodies at remix spawns'
            $world = Read-ComboLine $side $round "COMBO_WORLD remix/$number/4/1/1\|1:\d+\|0:\d+\|(RingBell,TriggerAlarm|TriggerAlarm,RingBell)\|\d+:51200,1000,58200\|\d+:43775,1384,58700\|\d+:55761,1248,47100"
        } else {
            $choice = $built - 1
            $null = Read-ComboLine $side $round "DRAWING LIVE name=Quayside code=1000001 local=$choice built=$built mask=False"
            $null = Read-ComboLine $side $round 'DRAWING SHAPE floors=24 edges=38 mismatch=0'
            $null = Read-ComboLine $side $round 'OK drawing stations and cage match cell offsets'
            $world = Read-ComboLine $side $round 'COMBO_WORLD 1000001/5/21/000112334122354466557776/01031100320001330110313120011302001001/\d+(,\d+)*\|0:\d+\|1:\d+\|(RingBell,OverflowSinkKitchen|OverflowSinkKitchen,RingBell)(\|-?\d+,-?\d+,-?\d+){3}'
        }
        if ($actual -and $world -cne $actual) { throw 'Challenge map or body disagreement.' }
        $actual = $world
        $parts = $world -split '\|'
        Assert-Preset $side 0 0 ($parts[1] -split ':')[1] ($parts[2] -split ':')[1]
    }
}
