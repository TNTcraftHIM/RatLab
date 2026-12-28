#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^rooms17_[a-f0-9]{32}$')][string]$Token,
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$PluginVersion
)
$ErrorActionPreference = 'Stop'
$target = (Resolve-Path -LiteralPath $Destination).Path
if (!$PluginVersion) {
    $PluginVersion = (Get-Content -LiteralPath "$target/rooms-pair.json" -Raw | ConvertFrom-Json).pluginVersion
    if (!$PluginVersion) { throw 'Supply -PluginVersion for standalone log checks.' }
}
$mode = (Get-Content -LiteralPath "$target/$Token-permit" -Raw).Trim()
if ($mode -cnotin 'both','missing') { throw 'Unexpected scenario.' }
$missing = $mode -ceq 'missing'
$rounds = if ($missing) { 2 } else { 5 }
$ids = @{}
$modules = @{}
# 已通过练习实跳的六个位置。与游戏的 NativeAnnex 独立比对方向及毫米坐标。
$seats = @{
    1 = @('left/-9775,384,-14700','right/-6695,384,-12080','left/-13280,384,-13620')
    2 = @('left/-11855,452,-9670','back/-10855,842,-16595','right/-7170,1100,-10275')
}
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
        $null = Get-RoomsRecord " r=0 channel=ratlab\.rooms\.3\.$([regex]::Escape($PluginVersion))$"
    } elseif (@($lines -cmatch ' r=0 channel=').Count) { throw 'Unexpected Rooms channel on missing guest.' }
    foreach ($r in 1..$rounds) {
        $identity = (Get-RoomsRecord " r=$r identity=") -replace '^.* identity=', ''
        $ids["$role-$r"] = $identity
        $room = if ($missing) { $r - 1 } elseif ($r -in 3,4) { $r - 2 } else { 0 }
        $challenge = ($r -eq 1 -or (!$missing -and $r -eq 2))
        if ($role -ceq 'host') {
            $null = Get-RoomsRecord " r=$r SET enabled=$challenge shortcut=$($room -gt 0) room=$room$"
        }
        $null = Get-RoomsRecord " r=$r OK test draw confined to annex host$"
        $null = Get-RoomsRecord " r=$r OK expected game, roles and activation$"
        if (!$missing -and $r -le 2) {
            if ($identity -cnotmatch '^-?\d+/[45]/2[12]/[0-7]{24}/[0-3]{38}/\d+(?:,\d+)*\|\d+:\d+\|\d+:\d+\|(RingBell,OverflowSinkKitchen|OverflowSinkKitchen,RingBell)\|') {
                throw "$role malformed room layout or cards for round $r"
            }
            $plan = ($identity -split '\|')[0] -split '/'
            Test-RoomsLabel RingBell "$([char](65 + [int][string]$plan[3][[int]$plan[1]])) 区"
            Test-RoomsLabel OverflowSinkKitchen "$([char](65 + [int][string]$plan[3][[int]$plan[2]])) 区"
            $first = if ($r -eq 1) { 'RingBell' } else { 'OverflowSinkKitchen' }
            $second = if ($r -eq 1) { 'OverflowSinkKitchen' } else { 'RingBell' }
            $null = Get-RoomsRecord " r=$r OK native unstuck stays inside, no free points$"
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
                $place = if ($room -eq 1) { '备货间' } else { '值班室' }
                if ($parts[0] -cnotmatch "^annex$room/\d+/(?<seed>\d{1,6})/(?<spot>[0-2])/(?<seat>.+)$" -or
                    'RingBell' -cnotin ($parts[3] -split ',')[0..1]) { throw "Incorrect annex bell $role round $r" }
                $slot = [int]$Matches.spot
                $seat = $seats[$room][$slot]
                if ($slot -ne ([int]$Matches.seed % 3) -or $Matches.seat -cne $seat) {
                    throw "Wrong synced slot or bell approach for $role round $r"
                }
                $mm = ($seat -split '/')[1] -split ','
                $cm = $parts[5] -split ','
                if ($cm.Count -ne 3) { throw 'Malformed bell coordinates.' }
                foreach ($axis in 0..2) {
                    if ($cm[$axis] -cnotmatch '^-?\d+$' -or [Math]::Abs(10 * [int]$cm[$axis] - [int]$mm[$axis]) -gt 5) {
                        throw "Bell position differs from slot for $role round $r"
                    }
                }
                $null = Get-RoomsRecord " r=$r OK annex seed selects bell slot$"
                Test-RoomsLabel RingBell $place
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
    $null = Get-RoomsRecord " r=$($rounds+1) PASS checks=[1-9]\d* token=$Token$"
}
if ($modules.host.ids -cne $modules.one.ids -or (!$missing -and $modules.host.room -cne $modules.one.room)) {
    throw 'Loaded module IDs differ across peers.'
}
foreach ($r in 1..$rounds) {
    if ($ids["host-$r"] -cne $ids["one-$r"]) { throw "Map, roles, object IDs or cards differ in round $r" }
}
Write-Host "Validated both logs: $Token mode=$mode rounds=$rounds"
