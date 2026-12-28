#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^rooms17_[a-f0-9]{32}$')][string]$Token,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$PluginVersion
)
$ErrorActionPreference = 'Stop'
$target = (Resolve-Path -LiteralPath $Destination).Path
$mode = (Get-Content -LiteralPath "$target/$Token-permit" -Raw).Trim()
$single=$mode -cmatch '^[a-f][01]$'
$capture=$mode -cmatch '^capture-(d|e|f|open|drop)$'
if (!$single -and !$capture -and $mode -cnotin 'remix','reconnect','missing-remix','advanced-conflict') { throw 'Unrecognized map case.' }
$missing=$mode -ceq 'missing-remix'
$advanced=$mode -ceq 'advanced-conflict'
$live=!$missing -and !$advanced
$rounds=if ($mode -cin 'remix','reconnect'){2}else{1}
$layout=if ($single){[int]$mode[0]-[int][char]'a'}else{4}
if ($capture) {
    . "$PSScriptRoot/CaptureEvidence.ps1"
    $layout=if ($mode -cin 'capture-d','capture-open'){3}elseif ($mode -ceq 'capture-f'){5}else{4}
}
$worlds = @{}
$foodRows = @{}
$pantries = @{}
$held = @{}
$places = @('东厨东墙','东厨南墙','东厨南墙','西侧备货间南墙','东厨东墙','东厨东墙')
$cages = @('51650,1000,58350','52100,1000,41450','52600,1000,44450','45000,1000,56000','51200,1000,58200','51200,1000,58200')
$alarms = @('55761,1248,54000','53000,1248,35239','53000,1248,35239','43400,1248,41229','55761,1248,47100','55761,1248,47100')
$bells = @('53855,1452,37670','42145,1452,58330','50145,1452,58330','51855,1452,43670','53855,1452,37670','53855,1452,37670')
$shelves = @('43775,1384,58700','51775,1384,58700','43775,1384,58700','51775,1384,58700','43775,1384,58700','43775,1384,58700')
$modules = @{}
$totals = @{}
$positions = @{}
function Read-TrialRecord([string]$Pattern) {
    $found = @($lines -cmatch $Pattern)
    if ($found.Count -ne 1) { throw "$role expected exactly one record for $Pattern" }
    return $found[0]
}
function Assert-TrialOrder([string[]]$Patterns) {
    $last = -1
    foreach ($pattern in $Patterns) {
        $record = Read-TrialRecord $pattern
        $index = [array]::IndexOf($lines, $record)
        if ($index -le $last) { throw "$role out of order at $pattern" }
        $last = $index
    }
}
function Assert-TrialCard([string]$Goal, [string]$Place, [string]$Title, [string]$Notice) {
    $line = Read-TrialRecord " r=$r LABEL goal=$Goal "
    if ($line -cnotmatch " location=$Place title=• $Title card=(?<card>.+) short=• $Title <size=70%>\($Place\)</size>$" -or
        !$Matches.card.Contains($Place) -or $Matches.card -match '厨房|Kitchen|值班室') { throw "Invalid $Goal card in r=$r $role" }
    if (!$capture) {$null = Read-TrialRecord " r=$r NOTICE goal=$Goal title=$rat$Notice$"}
}
function Assert-MiddleWalk {
    if ($layout -lt 4) {
        if (@($lines -cmatch " r=$r (TRACK|WALK) ").Count) { throw 'Only E and F have a central passage.' }
        return
    }
    $line = Read-TrialRecord " r=$r TRACK "
    $owner = $role -ceq $rat
    if ($line -cnotmatch " TRACK owner=$owner startX=(?<x>\d+) endX=(?<end>\d+) endZ=(?<z>\d+) seen=(?<n>\d+) near=(?<near>\d+) largest=(?<step>\d+)$" -or
        [Math]::Abs([int]$Matches.x - 43000) -gt 250 -or [Math]::Abs([int]$Matches.end - 53000) -gt 180 -or
        [Math]::Abs([int]$Matches.z - 48000) -gt 180 -or [int]$Matches.n -lt 8 -or [int]$Matches.near -lt 1 -or
        [int]$Matches.step -notin 1..1500) { throw "Missing continuous crossing on $role round $r" }
    $positions["$role-$r"] = @([int]$Matches.x,[int]$Matches.end,[int]$Matches.z)
    if (!$owner) {
        if (@($lines -cmatch " r=$r (WALK|PRESS|BELL) ").Count) { throw "Chef claimed a mouse action in round $r" }
        return
    }
    $walk = Read-TrialRecord " r=$r WALK "
    if ($walk -cnotmatch ' WALK door=5 direction=east crossings=1 z=(?<z>\d+) steps=(?<n>\d+) distance=(?<dist>\d+) peak=(?<step>\d+) low=(?<low>\d+) high=(?<high>\d+)$' -or
        [Math]::Abs([int]$Matches.z - 48000) -gt $(if ($layout -eq 5) {67} else {220}) -or [int]$Matches.n -lt 56 -or
        [int]$Matches.dist -lt 11000 -or [int]$Matches.dist -gt 14000 -or [int]$Matches.step -notin 1..180 -or
        [int]$Matches.low -lt 940 -or [int]$Matches.high -gt 1120 -or [int]$Matches.low -gt [int]$Matches.high) {
        throw "Invalid native walk in $role round $r"
    }
}
function Assert-RemixEvidence {
    $built = if ($role -ceq 'host') { 2 } else { 1 }
    $line = Read-TrialRecord " r=$r LIVE "
    if ($line -cnotmatch " LIVE mode=3 seed=(?<seed>\d{1,6}) layout=$layout spot=$slot theme=$theme built=$built mask=False$") {
        throw "Invalid synchronization state in $role round $r"
    }
    $seed = [int]$Matches.seed
    if ($seed -ge 999984 -or $seed % 6 -ne $layout -or [Math]::Floor($seed / 6) % 2 -ne $slot -or
        [Math]::Floor($seed / 12) % 2 + 1 -ne $theme -or ($role -ceq 'host' -and $seed -ne $offeredSeed)) {
        throw "Wrong layout, theme or bell seat in $role round $r"
    }
    $parts = $world -split '\|'
    $bell = if ($slot -eq 0) { $bells[$layout] } else { $shelves[$layout] }
    $place = if ($slot -eq 0) { if ($layout -eq 3){'东南办公室茶几'}else{'办公室茶几'} } else { if ($layout -eq 3){'东北备货间货架'}else{'备货间货架'} }
    $chefId = if ($rat -ceq 'one') { 0 } else { $guestId }
    $ratId = if ($rat -ceq 'one') { $guestId } else { 0 }
    if ($parts.Count -ne 7 -or $parts[0] -cne "remix/$seed/$layout/$slot/$theme" -or $parts[1] -cnotmatch "^$chefId\:\d+$" -or
        $parts[2] -cnotmatch "^$ratId\:\d+$" -or $parts[3] -cnotmatch '^(RingBell,TriggerAlarm|TriggerAlarm,RingBell)$' -or
        $parts[4] -cnotmatch "^\d+:$($cages[$layout])$" -or $parts[5] -cnotmatch "^\d+:$bell$" -or
        $parts[6] -cnotmatch "^\d+:$($alarms[$layout])$") { throw "Incorrect map world identity on $role in round $r" }
    $objectIds = @(($parts[1] -split ':')[1],($parts[2] -split ':')[1],($parts[4] -split ':')[0],($parts[5] -split ':')[0],($parts[6] -split ':')[0])
    if (@($objectIds | Sort-Object -Unique).Count -ne 5) { throw "Network object IDs overlap on $role round $r" }
    $null = Read-TrialRecord " r=$r OK expected native geometry present$"
    $null = Read-TrialRecord " r=$r OK control blocked under loading mask after map release and restored on play$"
    $null = Read-TrialRecord " r=$r OK both bodies at remix spawns$"
    if ($layout -eq 3) { $null = Read-TrialRecord " r=$r OK D cage faces east and starts closed$" }
    $null = Read-TrialRecord " r=$r OK native two-star bell and alarm draw$"
    $null = Read-TrialRecord " r=$r OK original network fixtures at expected positions$"
    Assert-TrialMeals
    if ($capture) {
        Assert-TrialCard RingBell $place '连续敲响服务铃' ''
        Assert-TrialCard TriggerAlarm $places[$layout] '计时器出现指定数字时按警报器' ''
        Assert-CaptureRound
        return
    }
    if ($detached) {
        $null = Read-TrialRecord " r=$r DETACHED menu=True sync=False root=False anchors=False mask=False$"
        if (@($lines -cmatch " r=$r (END|SCORE|RETURN|WALK|EAT) ").Count) {throw 'Expected a live interruption.'}
        Assert-TrialOrder @(" r=$r SESSION "," r=$r TRIAL "," r=$r LIVE "," r=$r identity="," r=$r PANTRY "," r=$r DETACHED ")
        return
    }
    $null = Read-TrialRecord " r=$r OK native remix score screen and rat victory$"
    Assert-TrialCard RingBell $place '连续敲响服务铃' '连续敲响了服务铃！'
    Assert-TrialCard TriggerAlarm $places[$layout] '计时器出现指定数字时按警报器' '触发了警报器！'
    Assert-MiddleWalk
    $first = if ($r -eq 1) { 'RingBell' } else { 'TriggerAlarm' }
    $second = if ($r -eq 2) { 'RingBell' } else { 'TriggerAlarm' }
    $end = Read-TrialRecord " r=$r END "
    if ($end -cnotmatch ' END result=RatsCompletedGoals points=2 rings=10 presses=(?<count>[1-9]\d*) stars=0$') {
        throw "Invalid native victory in $role round $r"
    }
    $total = [int]$Matches.count
    if ($total -ne 3) {throw 'Expected the three native alarm successes on Easy.'}
    $totals["$role-$r"] = $total
    $order = @(" r=$r TRIAL "," r=$r LIVE "," r=$r identity="," r=$r PANTRY ")
    if ($layout -ge 4) {
        $order += " r=$r TRACK "
        if ($role -ceq $rat) { $order += " r=$r WALK " }
    }
    $order += @(" r=$r HELD "," r=$r EAT ")
    if ($role -ceq $rat) {
        $presses = @($lines -cmatch " r=$r PRESS ")
        if ($presses.Count -ne $total) { throw "Alarm press count mismatch on $role in round $r" }
        $null = Read-TrialRecord " r=$r OK mouse in reach of remix alarm$"
        $null = Read-TrialRecord " r=$r OK mouse in reach of remix bell$"
        foreach ($index in 1..$total) {
            $press = $presses[$index-1]
            if ($press -cnotmatch " PRESS index=$index target=(?<digit>[1-9]) display=(?<time>\d\d):00$" -or
                !$Matches.time.Contains($Matches.digit)) { throw "Alarm press without matching digit at $index" }
        }
    }
    if (@($lines -cmatch " r=$r SCORE ").Count -ne 2) { throw "Unexpected score count in $role round $r" }
    foreach ($goal in $first,$second) {
        if ($role -ceq $rat) {
            if ($goal -ceq 'RingBell') { $order += " r=$r BELL original=True rings=10$" }
            else { foreach ($index in 1..$total) { $order += " r=$r PRESS index=$index " } }
        }
        $points = if ($goal -ceq $first) { 1 } else { 2 }
        $order += " r=$r SCORE goal=$goal points=$points remaining=$(2-$points)$"
    }
    $order += @(" r=$r END "," r=$r RELEASE "," r=$r RETURN ")
    Assert-TrialOrder $order
}
function Assert-TrialMeals {
    $list = Read-TrialRecord " r=$r PANTRY "
    if ($list -cnotmatch ' PANTRY count=(?<n>[1-4]) ids=(?<ids>\d+(?:,\d+)*) selected=(?<id>\d+)$'){throw "Malformed pantry $role r=$r"}
    $count=[int]$Matches.n
    $selected=$Matches.id
    $ids=@($Matches.ids -split ',')
    $pantries["$role-$r"]=$Matches.ids+'/'+$selected
    if ($ids.Count -ne $count -or @($ids | Sort-Object -Unique).Count -ne $count -or $selected -notin $ids -or
        @($lines -cmatch " r=$r FOOD ").Count -ne $count){throw 'Missing, extra, or duplicate food.'}
    # Independent expected coordinates in millimetres. Suspended items fall vertically before both peers observe them.
    $xSites = @(42250,46720,@(53750,51750,51750,51750,53750,53750)[$layout],@(49280,49280,49280,47280,49280,49280)[$layout])
    $zSites = @(49720,54750,@(46280,52280,52280,52280,46280,46280)[$layout],@(41250,44750,41450,47250,41250,41250)[$layout])
    $seen = @()
    foreach($id in $ids) {
        if ($id -in $objectIds) {throw 'A meal cannot be a player or fixture.'}
        $f=Read-TrialRecord " r=$r FOOD id=$id "
        if ($f -cnotmatch ' owner=0 site=(?<site>[0-3]) mm=(?<x>\d+),(?<y>\d+),(?<z>\d+) delta=(?<d>\d+)$' -or
            [int]$Matches.x -lt 37000 -or [int]$Matches.x -gt 57000 -or [int]$Matches.y -lt 900 -or [int]$Matches.y -gt 1850 -or
            [int]$Matches.z -lt 34000 -or [int]$Matches.z -gt 62000 -or [int]$Matches.d -gt 1200) {throw "Invalid food position $id"}
        $site=[int]$Matches.site
        $dx=[int]$Matches.x - $xSites[$site]
        $dz=[int]$Matches.z - $zSites[$site]
        if ($site -in $seen -or [Math]::Abs([Math]::Sqrt($dx*$dx + $dz*$dz) - [int]$Matches.d) -gt 2) {
            throw "Duplicate food location or inconsistent position $id"
        }
        $seen += $site
        $foodRows["$role-$r-$id"]=@($site,[int]$Matches.x,[int]$Matches.y,[int]$Matches.z)
    }
    $null=Read-TrialRecord " r=$r OK both peers agree on existing food and doorway sites$"
    if (!$detached -and !$capture) {
        $held["$role-$r"]=(Read-TrialRecord " r=$r HELD id=$selected owner=$ratId instant=(True|False)$") -replace '^.* HELD ',''
        $null=Read-TrialRecord " r=$r EAT id=$selected meals=1 goals=0 stars=2$"
        if ($role -ceq $rat){$null=Read-TrialRecord " r=$r OK mouse is beside existing network food$"}
    }
}
foreach ($role in 'host','one') {
    $log=Get-Content -LiteralPath "$target/$Token-$role.log" -Encoding utf8
    $errors=@($log -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin|\[Rooms17\].* FAIL ')
    if ($errors.Count) { throw "$role has errors: $($errors | Select-Object -First 3)" }
    $lines=@($log -cmatch "\[Rooms17\] $role r=\d+ ")
    $null=Read-TrialRecord " r=0 boot token=$Token missing=$missing batch=True loopback=127\.0\.0\.1:27841$"
    $null=Read-TrialRecord ' r=0 OK silent, local transport, isolated profile$'
    $module=!$missing -or $role -ceq 'host'
    if ($module) {$null=Read-TrialRecord " r=0 channel=ratlab\.rooms\.7\.$([regex]::Escape($PluginVersion))$"}
    elseif (@($lines -cmatch ' r=0 channel=').Count) {throw 'Unexpected channel on missing client.'}
    $mod=Read-TrialRecord " r=0 version=$([regex]::Escape($PluginVersion)) modules="
    if ($mod -cnotmatch ' modules=(?<list>[a-f0-9]{32}(?:,[a-f0-9]{32}){4}) rooms=(?<rooms>[a-f0-9]{32}|absent)$' -or
        ($Matches.rooms -ceq 'absent') -eq $module) {throw "Incorrect modules $role"}
    $modules[$role]=$Matches
    $selected=if ($role -ceq 'host'){3}else{0}
    $choice=if ($role -ceq 'host'){$layout+1}else{0}
    $adv=$role -ceq 'host' -and $advanced
    foreach ($r in 1..$rounds) {
        $detached=$mode -ceq 'reconnect' -and $r -eq 1
        $slot=if ($capture -and $layout -eq 4){0}elseif ($single){[int][string]$mode[1]}else{2-$r}
        $theme=2-$slot
        $rat=if ($r -eq 1 -and $mode -cne 'capture-e'){'one'}else{'host'}
        $guestId=1
        if ($mode -ceq 'reconnect') {
            $session=Read-TrialRecord " r=$r SESSION "
            if ($session -cnotmatch " SESSION index=$r fresh=True guest=(?<id>[1-9][0-9]{0,19})$") {
                throw "Missing current guest ID on $role in round $r."
            }
            $guestId=[uint64]$Matches.id
        }
        $null=Read-TrialRecord " r=$r TRIAL case=$mode module=$module mode=$selected room=0 layout=$choice advanced=$adv reset=False$"
        if ($role -ceq 'host' -and !$advanced) {
            $offer=Read-TrialRecord " r=$r OFFER "
            if ($offer -cnotmatch ' OFFER mode=3 bytes=6 seed=(?<seed>\d{1,6})$') {throw 'Malformed proposal.'}
            $offeredSeed=[int]$Matches.seed
            if ($offeredSeed -ge 999984 -or $offeredSeed%6 -ne $layout -or [Math]::Floor($offeredSeed/6)%2 -ne $slot -or
                [Math]::Floor($offeredSeed/12)%2+1 -ne $theme){throw 'Wrong proposal.'}
        } elseif (@($lines -cmatch " r=$r OFFER ").Count) { throw 'Unexpected proposal.' }
        $null=Read-TrialRecord " r=$r OK expected game, roles and activation$"
        if (!$advanced) {$null=Read-TrialRecord " r=$r OK cards on native game screen$"}
        $null=Read-TrialRecord " r=$r OK both peers agree on map, stations, players, cards$"
        $world=(Read-TrialRecord " r=$r identity=") -replace '^.* identity=', ''
        $worlds["$role-$r"]=$world
        if ($live) {Assert-RemixEvidence}
        elseif ($advanced) {
            $record=Read-TrialRecord " r=$r ADVANCED "
            if ($record -cnotmatch ' ADVANCED active=True epoch=(?<epoch>[1-9]\d*) map=False stars=4$' -or
                $world -cnotmatch "^advanced/$($Matches.epoch)\|0:\d+\|1:\d+$" -or @($lines -cmatch " r=$r (LIVE|FOOD|EAT|SCORE|END) ").Count){throw 'Expected exclusive Advanced session.'}
            Assert-TrialOrder @(" r=$r TRIAL "," r=$r ADVANCED "," r=$r identity="," r=$r RELEASE "," r=$r RETURN ")
        } else {
            if ($world -cnotmatch '^native\|0:\d+\|1:\d+\|[A-Za-z]+(?:,[A-Za-z]+){4}\|-?\d+,-?\d+,-?\d+\|-143,130,290\|-535,23,-769$' -or
                @($lines -cmatch " r=$r (LIVE|WALK|TRACK|PRESS|BELL|END|SCORE|FOOD|EAT) ").Count){throw 'Fallback must preserve the original restaurant.'}
            foreach ($wall in 2,3) {$null=Read-TrialRecord " r=$r GATE wall=wall_ventilation_hole \($wall\) rays=18 threshold=0$"}
            $null=Read-TrialRecord " r=$r OK original mouse, chef and cage spawn positions$"
            $null=Read-TrialRecord " r=$r OK service bell restored$"
            $null=Read-TrialRecord " r=$r WORLD room=0 doors=closed stars=4 cards=5$"
            $null=Read-TrialRecord " r=$r DECLINED mode=3 active=False stars=4 cards=5$"
            Assert-TrialOrder @(" r=$r TRIAL "," r=$r DECLINED "," r=$r identity="," r=$r RELEASE "," r=$r RETURN ")
        }
        if (!$detached) {
            $null=Read-TrialRecord " r=$r RELEASE sync=False plan=False root=False anchors=False mask=False$"
            $null=Read-TrialRecord " r=$r OK world and fixtures released$"
            $null=Read-TrialRecord " r=$r RETURN count=4 enabled=False shortcut=0$"
        }
    }
    if ($capture) { Assert-OriginalAfterCapture; continue }
    Assert-TrialOrder @(" r=$rounds RETURN "," r=$($rounds+1) TRIAL case=$mode module=$module mode=0 room=0 layout=0 advanced=False reset=True$",
        " r=$($rounds+1) OK clean exit$"," r=$($rounds+1) PASS checks=[1-9]\d* token=$Token$")
}
if ($modules.host.list -cne $modules.one.list -or (!$missing -and $modules.host.rooms -cne $modules.one.rooms)){throw 'Module identity mismatch.'}
if ($capture -and $worlds['host-2'] -cne $worlds['one-2']) {throw 'World mismatch after capture.'}
foreach ($r in 1..$rounds) {
    if ($worlds["host-$r"] -cne $worlds["one-$r"]) { throw "World mismatch for round $r." }
    if ($live) {
        if ($pantries["host-$r"] -cne $pantries["one-$r"]){throw "Unmatched food identity."}
        foreach($id in (($pantries["host-$r"] -split '/')[0] -split ',')) {
            foreach($axis in 0..3) {
                $tolerance=if($axis -eq 0){0}else{300}
                if([Math]::Abs($foodRows["host-$r-$id"][$axis]-$foodRows["one-$r-$id"][$axis]) -gt $tolerance){throw "Disagreement on food position $id."}
            }
        }
        if($mode -ceq 'reconnect' -and $r -eq 1){continue}
        if ($held["host-$r"] -cne $held["one-$r"]) {throw "Different pickup actors or food types in $r."}
        if ($totals["host-$r"] -ne $totals["one-$r"]) { throw "Alarm totals differ in $r." }
        if($layout -ge 4) {
            foreach ($axis in 0..2) {
                if ([Math]::Abs($positions["host-$r"][$axis] - $positions["one-$r"][$axis]) -gt 200) { throw "Observed positions diverge in round $r." }
            }
        }
    }
}
Write-Host "Validated both logs: $Token mode=$mode rounds=$($rounds+[int]$capture)"
