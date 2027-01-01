#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^rooms17_[a-f0-9]{32}$')][string]$Token,
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$PluginVersion
)
$ErrorActionPreference = 'Stop'
$target = (Resolve-Path -LiteralPath $Destination).Path
if (!$PSBoundParameters.ContainsKey('PluginVersion')) {
    $PluginVersion = (Get-Content -LiteralPath "$target/rooms-pair.json" -Raw | ConvertFrom-Json).pluginVersion
    if (!$PluginVersion) { throw 'Supply -PluginVersion for standalone log checks.' }
}
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
Assert-RatLabVersion $PluginVersion
$mode = (Get-Content -LiteralPath "$target/$Token-permit" -Raw).Trim()
if ($mode.StartsWith('interrupt-')) {
    & "$PSScriptRoot/Check-InterruptEvidence.ps1" -Destination $target -Token $Token -PluginVersion $PluginVersion
    return
}
if ($mode -cin 'combo','combo-missing','maps-only','mix','advanced-conflict','missing-challenge','native-bell','reorder','reorder-all','reorder-tasks','reorder-12','reorder-13','reorder-14','reorder-15','reorder-16','reorder-17' -or
    $mode -ceq 'shuffled-furniture' -or $mode -cmatch '^terrain-[1-6]$|^screen-([1-6]|missing|missing-6)$|^reorder-(18|2[0-2]|new)$') {
    & "$PSScriptRoot/Check-ComboEvidence.ps1" -Destination $target -Token $Token -PluginVersion $PluginVersion
    return
}
if ($mode -cin 'remix','missing-remix','reconnect' -or $mode -cmatch '^[a-f][01]$|^capture-(d|e|f|open|drop)$') {
    & "$PSScriptRoot/Check-RemixEvidence.ps1" -Destination $target -Token $Token -PluginVersion $PluginVersion
    return
}
if ($mode -cnotin 'both','missing','drawings','missing-drawing','guest-map','missing-guest-map','player-maps') { throw 'Unexpected scenario.' }
$drawings = $mode -cin 'drawings','missing-drawing'
$playerMaps = $mode -ceq 'player-maps'
$guest = $mode -cin 'guest-map','missing-guest-map','player-maps'
$missing = $mode -cin 'missing','missing-drawing','missing-guest-map'
$rounds = switch ($mode) { 'missing' {2} 'drawings' {3} 'missing-drawing' {1} 'guest-map' {4} 'missing-guest-map' {1} default {5} }
$guestMaps = @{
    2='/4/21/011122003332455566447776/10010113030013201031211003032101001001/'
    3='/5/22/001222011334566634557774/00131003031110312031001003031112001001/'
}
if ($playerMaps) {
    $rounds = 2
    $guestMaps = @{
        1='/4/21/000111223334256664557774/01031103011001301021301130030113001001/'
        2='/5/21/011222013444053666553777/10003101031102310010131120100301101100/'
    }
    $names = @('ScreenedHatch','SplitDining')
    $sources = @(
        '4980F2A28A41F664875F0898324416432F411851F2678126196A60C33516079F'
        '0099787701F8D0F92894356A93E69778F8330893D4B3BEBE5C86F0C7CF7E80FB'
    )
}
$drawingNames = @('Quayside','TwinLocks','Switchback')
$plans = @(
    '1000001/5/21/000112334122354466557776/01031100320001330110313120011302001001/'
    '1000002/4/22/001222011334566634557774/00131003021110312031001003031112001001/'
    '1000003/5/22/011122003332455566447776/10010113030012201031211003032101001001/'
)
$ids = @{}
$modules = @{}
function Get-RoomsRecord([string]$Pattern) {
    $found = @($lines -cmatch $Pattern)
    if ($found.Count -ne 1) { throw "$role expected exactly one record for $Pattern" }
    return $found[0]
}
function Test-RoomsLabel([string]$Goal, [string]$Place) {
    $line = Get-RoomsRecord " r=$r LABEL goal=$Goal "
    $placeText = [regex]::Escape($Place)
    $title = if ($Goal -ceq 'RingBell') { '连续敲响服务铃' } else { '让水槽溢水' }
    $notice = if ($Goal -ceq 'RingBell') { '连续敲响了服务铃！' } else { '让水槽溢水了！' }
    $rat = if ($r % 2 -eq 1) { 'one' } else { 'host' }
    if ($line -cnotmatch " location=$placeText title=• $title card=(?<detail>.+) short=• $title <size=70%>\($placeText\)</size>$" -or
        !$Matches.detail.Contains($Place) -or $Matches.detail -match '厨房|Kitchen') {
        throw "$role wrong native card or compact location for $Goal, expected $Place"
    }
    $null = Get-RoomsRecord " r=$r NOTICE goal=$Goal title=$rat$notice$"
}
foreach ($role in 'host','one') {
    $log = Get-Content -LiteralPath "$target/$Token-$role.log" -Encoding utf8
    $errors = @($log -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin|\[Rooms17\].* FAIL ')
    if ($errors.Count) { throw "$role has errors: $($errors | Select-Object -First 3)" }
    $lines = @($log -cmatch "\[Rooms17\] $role r=\d+ ")
    $null = Get-RoomsRecord " r=0 boot token=$Token missing=$missing batch=True loopback=127\.0\.0\.1:27841$"
    $null = Get-RoomsRecord ' r=0 OK silent, local transport, isolated profile$'
    $moduleLine = Get-RoomsRecord " r=0 version=$([regex]::Escape($PluginVersion)) modules="
    if ($moduleLine -cnotmatch ' modules=(?<ids>[a-f0-9]{32}(?:,[a-f0-9]{32}){4}) rooms=(?<room>[a-f0-9]{32}|absent)$') {
        throw "Missing or malformed module identifiers on $role"
    }
    if (($Matches.room -eq 'absent') -ne ($missing -and $role -eq 'one')) { throw "Unexpected Rooms plugin on $role" }
    $modules[$role] = $Matches
    if ($modules[$role].room -ne 'absent') {
        $null = Get-RoomsRecord " r=0 channel=ratlab\.rooms\.7\.$([regex]::Escape($PluginVersion))$"
    } elseif (@($lines -cmatch ' r=0 channel=').Count) { throw 'Unexpected Rooms channel on missing guest.' }
    $previous = 0
    foreach ($r in 1..$rounds) {
        $identity = (Get-RoomsRecord " r=$r identity=") -replace '^.* identity=', ''
        $ids["$role-$r"] = $identity
        $room = if ($drawings -or $guest) { 0 } elseif ($missing) { $r - 1 } elseif ($r -in 3,4) { $r - 2 } else { 0 }
        $challenge = ($drawings -or $guest -or $r -eq 1 -or (!$missing -and $r -eq 2))
        if ($role -ceq 'host') {
            $null = Get-RoomsRecord " r=$r SET enabled=$challenge shortcut=$($room -gt 0) room=$room$"
        }
        $null = Get-RoomsRecord " r=$r OK test draw confined to annex host$"
        $null = Get-RoomsRecord " r=$r OK expected game, roles and activation$"
        if ($drawings -and $role -ceq 'host') {
            $null = Get-RoomsRecord " r=$r DRAWING OFFER mode=0 bytes=6 code=$($r + 1000000)$"
        }
        $shared = $playerMaps -or ($guest -and !$missing -and $r -in 2,3)
        if ($shared -or ($drawings -and !$missing)) {
            $null = Get-RoomsRecord " r=$r OK control blocked under loading mask after map release and restored on play$"
        }
        if ($guest) {
            $bytes = if ($r -eq 3) { 1030 } else { 174 }
            if ($playerMaps) {
                $bytes = if ($r -eq 1) { 168 } else { 180 }
                $source = if ($role -ceq 'host') { $r - 1 } else { 2 - $r }
                $null = Get-RoomsRecord " r=$r PLAYER LOCAL file=$($names[$source]) sha256=$($sources[$source])$"
            }
            if ($role -ceq 'host') {
                if ($shared -or $missing) {
                    $offer = Get-RoomsRecord " r=$r GUEST OFFER "
                    if ($offer -cnotmatch " code=(?<code>\d{10}) bytes=$bytes$") { throw 'Wrong map offer size.' }
                    $offered = [int]$Matches.code
                    if ($offered -lt 0x40000000 -or $offered -gt 0x5fffffff) { throw 'Invalid map serial.' }
                } else {
                    $reason = if ($r -eq 1) { 'missing' } else { 'oversize' }
                    $null = Get-RoomsRecord " r=$r GUEST FALLBACK input=$reason bytes=0$"
                }
            } elseif ($playerMaps) {
                $null = Get-RoomsRecord " r=$r PLAYER RETAINED sha256=$($sources[$source])$"
            } else {
                $null = Get-RoomsRecord " r=$r GUEST NOFILE$"
            }
            if (!$shared) { $null = Get-RoomsRecord " r=$r GUEST ORIGINAL stars=4$" }
        }
        if (!$missing -and $challenge -and (!$guest -or $shared)) {
            if ($identity -cnotmatch '^-?\d+/[45]/2[12]/[0-7]{24}/[0-3]{38}/\d+(?:,\d+)*\|\d+:\d+\|\d+:\d+\|(RingBell,OverflowSinkKitchen|OverflowSinkKitchen,RingBell)\|') {
                throw "$role malformed room layout or cards for round $r"
            }
            $plan = ($identity -split '\|')[0] -split '/'
            if ($shared) {
                $code = [int]$plan[0]
                $built = if ($role -ceq 'host') { 2 } else { 1 }
                $local = if ($role -ceq 'host') { 4 } else { 0 }
                if ($code -lt 0x40000000 -or $code -gt 0x5fffffff -or $code -eq $previous -or
                    ($role -ceq 'host' -and $offered -ne $code) -or
                    !$identity.StartsWith("$code$($guestMaps[$r])",[StringComparison]::Ordinal)) {
                    throw "Wrong shared layout or stale round code on $role round $r."
                }
                $previous = $code
                if ($playerMaps -and $role -ceq 'one') {
                    $null = Get-RoomsRecord " r=$r PLAYER MEMORY code=$code decoded=1 sha256=$($sources[$r-1])$"
                }
                $null = Get-RoomsRecord " r=$r GUEST LIVE code=$code bytes=$bytes local=$local built=$built mask=False$"
                $null = Get-RoomsRecord " r=$r DRAWING SHAPE floors=24 edges=38 mismatch=0$"
                $null = Get-RoomsRecord " r=$r OK drawing stations and cage match cell offsets$"
            } elseif ($drawings) {
                $built = if ($role -ceq 'host') { 2 } else { 1 }
                $selected = if ($role -ceq 'host') { $r } else { 0 }
                $null = Get-RoomsRecord " r=$r DRAWING LIVE name=$($drawingNames[$r-1]) code=$($r + 1000000) local=$selected built=$built mask=False$"
                $null = Get-RoomsRecord " r=$r DRAWING SHAPE floors=24 edges=38 mismatch=0$"
                $null = Get-RoomsRecord " r=$r OK drawing stations and cage match cell offsets$"
                if (!$identity.StartsWith($plans[$r-1],[StringComparison]::Ordinal)) { throw "Wrong map for $role round $r" }
            } elseif ($plan[0] -cnotmatch '^\d{1,6}$') {
                throw 'Expected a generated layout, not a reserved drawing.'
            }
            Test-RoomsLabel RingBell "$([char](65 + [int][string]$plan[3][[int]$plan[1]])) 区"
            Test-RoomsLabel OverflowSinkKitchen "$([char](65 + [int][string]$plan[3][[int]$plan[2]])) 区"
            $first = if ($r -ne 2) { 'RingBell' } else { 'OverflowSinkKitchen' }
            $second = if ($r -ne 2) { 'OverflowSinkKitchen' } else { 'RingBell' }
            if ($playerMaps -and $r -eq 1) {
                $null = Get-RoomsRecord ' r=1 OK natural spawn inside, no free points$'
                $owner = $role -ceq 'one'
                $track = Get-RoomsRecord ' r=1 PLAYER TRACK '
                if ($track -cnotmatch " owner=$owner seen=(?<seen>\d+) doors=3 maxMm=(?<step>\d+)$" -or
                    [int]$Matches.seen -le 30 -or [int]$Matches.step -le 0 -or [int]$Matches.step -gt 1500) {
                    throw "Incomplete or discontinuous player track on $role."
                }
                if ($owner) {
                    $walk = Get-RoomsRecord ' r=1 PLAYER WALK '
                    if ($walk -cnotmatch ' steps=(?<ticks>\d+) distanceMm=(?<length>\d+) peakMm=(?<peak>\d+) floorMm=(?<floor>\d+) jump=True selected=True$' -or
                        [int]$Matches.ticks -le 450 -or [int]$Matches.length -lt 18000 -or [int]$Matches.length -gt 20500 -or
                        [int]$Matches.peak -gt 180 -or [int]$Matches.peak -le 0 -or
                        [int]$Matches.floor -lt 1455 -or [int]$Matches.floor -gt 1566) {
                        throw 'Wrong table height, no jump, no selection, or a non-walking displacement.'
                    }
                }
            } else {
                $null = Get-RoomsRecord " r=$r OK native unstuck stays inside, no free points$"
            }
            $null = Get-RoomsRecord " r=$r SCORE goal=$first points=1 remaining=1$"
            $null = Get-RoomsRecord " r=$r SCORE goal=$second points=2 remaining=0$"
            $null = Get-RoomsRecord " r=$r END result=RatsCompletedGoals points=2$"
        } else {
            $null = Get-RoomsRecord " r=$r OK original mouse, chef and cage spawn positions$"
            $floor = if (!$missing -and $room -gt 0) { 3 } else { 0 }
            foreach ($wall in 2,3) {
                $null = Get-RoomsRecord " r=$r GATE wall=wall_ventilation_hole \($wall\) rays=18 threshold=$floor$"
            }
            $parts = $identity -split '\|'
            if ($parts.Count -ne 7 -or $parts[3] -cnotmatch '^[A-Za-z]+(?:,[A-Za-z]+){4}$' -or $parts[6] -ne '-535,23,-769') {
                throw "Expected original five-card deck and kitchen sink for $role round $r"
            }
            if (!$missing -and $room -gt 0) {
                $lights = if ($room -eq 1) { 2 } else { 4 }
                if ($parts[0] -cnotmatch "^passage$room/\d+/(?<seed>\d{1,6})/\d{3,}/\d{3,}/$lights/[A-F0-9]{64}$" -or
                    $parts[5] -cne '-143,130,290' -or 'RingBell' -cnotin ($parts[3] -split ',')[0..1]) {
                    throw "Expected a terrain-only passage and original kitchen bell on $role round $r"
                }
                $seed = [int]$Matches.seed
                if ($seed -ge 999984) { throw 'Invalid passage seed.' }
                $theme = 1 + ($seed % 2)
                $built = if ($role -ceq 'host') { 2 } else { 1 }
                $null = Get-RoomsRecord " r=$r PASSAGE room=$room code=$($room+3) seed=$seed theme=$theme built=$built spot=-1$"
                $null = Get-RoomsRecord " r=$r OK control blocked under loading mask after map release and restored on play$"
                $null = Get-RoomsRecord " r=$r BELL_LABEL location=Kitchen card=True short=True$"
                $null = Get-RoomsRecord " r=$r BELL_NOTICE original=True count=1$"
                $null = Get-RoomsRecord " r=$r WORLD room=$room doors=open stars=4 cards=5$"
                $null = Get-RoomsRecord " r=$r ANNEX room=$room rings=10 points=1 remaining=3 result=None$"
            } else {
                if ($parts[0] -cne 'native' -or $parts[5] -cne '-143,130,290') { throw "Bell did not return home on $role round $r" }
                $null = Get-RoomsRecord " r=$r WORLD room=0 doors=closed stars=4 cards=5$"
                $null = Get-RoomsRecord " r=$r OK service bell restored$"
            }
        }
        $null = Get-RoomsRecord " r=$r OK cards on native game screen$"
        $null = Get-RoomsRecord " r=$r OK both bodies, cage, bell and tap in expected scene$"
        $null = Get-RoomsRecord " r=$r OK world and fixtures released$"
        $null = Get-RoomsRecord " r=$r RETURN count=4 enabled=False shortcut=0$"
    }
    if ($role -ceq 'host') { $null = Get-RoomsRecord " r=$($rounds+1) SET enabled=False shortcut=False room=0$" }
    $expected = 0
    if ($drawings -and $role -ceq 'host') { $expected += $rounds }
    if ($drawings -and !$missing) { $expected += 2 * $rounds }
    if ($guest -and !$missing) { $expected += 2 }
    $guestCount = if ($playerMaps -and $role -ceq 'one') { 2 } elseif ($guest) { 2 * $rounds } else { 0 }
    $playerCount = if (!$playerMaps) { 0 } elseif ($role -ceq 'host') { 3 } else { 8 }
    if (@($lines -cmatch ' GUEST ').Count -ne $guestCount -or @($lines -cmatch ' PLAYER ').Count -ne $playerCount) {
        throw "Unexpected custom map records on $role"
    }
    if (@($lines -cmatch ' DRAWING ').Count -ne $expected) { throw "Unexpected drawing records on $role" }
    $null = Get-RoomsRecord " r=$($rounds+1) PASS checks=[1-9]\d* token=$Token$"
}
if ($modules.host.ids -cne $modules.one.ids -or (!$missing -and $modules.host.room -cne $modules.one.room)) {
    throw 'Loaded module IDs differ across peers.'
}
foreach ($r in 1..$rounds) {
    if ($ids["host-$r"] -cne $ids["one-$r"]) { throw "Map, roles, object IDs or cards differ in round $r" }
}
Write-Host "Validated both logs: $Token mode=$mode rounds=$rounds"
