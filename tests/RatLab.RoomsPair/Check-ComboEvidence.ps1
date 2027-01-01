#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^rooms17_[a-f0-9]{32}$')][string]$Token,
    [Parameter(Mandatory)][string]$PluginVersion
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
. "$PSScriptRoot/../RatLab.LocalPair/Wire.ps1"
Assert-RatLabVersion $PluginVersion
$target = (Resolve-Path -LiteralPath $Destination).Path
$mode = (Get-Content -LiteralPath "$target/$Token-permit" -Raw).Trim()
$mapsOnly = $mode -ceq 'maps-only'
$screen = $mode -cmatch '^screen-([1-6]|missing|missing-6)$'
$screenRoom = if ($mode -ceq 'screen-missing') { 3 } elseif ($screen) { [int]$mode.Substring($mode.Length-1) } else { 0 }
$terrain = if ($mapsOnly) { 3 } elseif ($mode -cmatch '^terrain-([1-6])$') { [int]$Matches[1] } else { 0 }
$mix = $mode -ceq 'mix'
$conflict = $mode -ceq 'advanced-conflict'
$missingChallenge = $mode -ceq 'missing-challenge'
$nativeBell = $mode -ceq 'native-bell'
$fourTables = $mode -cin 'reorder-12','reorder-13'
$dispatch = $mode -ceq 'reorder-14'
$eastLoop = $mode -ceq 'reorder-15'
$openKitchen = $mode -ceq 'reorder-16'
$gravityAnomaly = $mode -ceq 'reorder-17'
$splitDiner = $mode -ceq 'reorder-23'
$newMap = $mode -cmatch '^reorder-(18|2[0-3]|new)$'
$shuffled = $mode -ceq 'shuffled-furniture'
$reorder = $shuffled -or $newMap -or $fourTables -or $dispatch -or $eastLoop -or $openKitchen -or $gravityAnomaly -or $mode -cin 'reorder','reorder-all','reorder-tasks'
$preset = $mix -or $conflict -or $missingChallenge -or $nativeBell
if (!$terrain -and !$screen -and !$preset -and !$reorder -and $mode -cnotin 'combo','combo-missing') { throw 'Unexpected shortcut scenario.' }
$missing = $mode -cin 'combo-missing','screen-missing','screen-missing-6' -or $missingChallenge
$rounds = if ($mode -ceq 'reorder-tasks') { 6 } elseif ($shuffled -or $mode -ceq 'reorder-new') { 5 } elseif ($newMap -or $eastLoop -or $openKitchen -or $gravityAnomaly) { 3 }
    elseif ($dispatch) { 5 } elseif ($fourTables) { 2 }
    elseif ($reorder) { if ($mode -ceq 'reorder') { 3 } else { 4 } }
    elseif ($screen) { if ($missing) { 3 } else { 4 } }
    elseif ($missing) { 2 } elseif ($terrain -or $nativeBell) { 3 } elseif ($mix -or $conflict) { 5 } else { 4 }
if ($preset) { . "$PSScriptRoot/ChallengeEvidence.ps1" }
if ($screen) { . "$PSScriptRoot/DiningEvidence.ps1" }
if ($reorder) { . "$PSScriptRoot/ReorderEvidence.ps1" }
if ($splitDiner) { . "$PSScriptRoot/SplitEvidence.ps1" }
. "$PSScriptRoot/PantryEvidence.ps1"
$records = @{}
foreach ($role in 'host','one') {
    $lines = Get-Content -LiteralPath "$target/$Token-$role.log" -Encoding utf8
    if ($lines -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin|\[Rooms17\].* FAIL ') {
        throw "Runtime failure on $role"
    }
    $records[$role] = @($lines -cmatch "^\[Rooms17\] $role r=\d+ ")
}
function Read-ComboLine([string]$Role, [int]$Round, [string]$Pattern) {
    $match = @($records[$Role] -cmatch "^\[Rooms17\] $Role r=$Round $Pattern$")
    if ($match.Count -ne 1) { throw "$Role $Round expected one $Pattern" }
    return $match[0] -creplace "^\[Rooms17\] $Role r=$Round ", ''
}
$version = [regex]::Escape($PluginVersion)
$modules = @{}
foreach ($role in 'host','one') {
    $null = Read-ComboLine $role 0 "boot token=$Token missing=$missing batch=True loopback=127\.0\.0\.1:27841"
    $null = Read-ComboLine $role 0 'OK silent, local transport, isolated profile'
    $absent = $missing -and $role -ceq 'one'
    if (!$absent) { $null = Read-ComboLine $role 0 "channel=ratlab\.rooms\.7\.$version" }
    elseif (@($records[$role] -cmatch ' r=0 channel=').Count) { throw 'Unexpected channel on the missing endpoint.' }
    $dll = if ($absent) { 'absent' } else { '[a-f0-9]{32}' }
    $more = if ($mapsOnly) { 3 } else { 4 }
    if ($mapsOnly) {
        if (@($records[$role] -cmatch ' advancedChannel=').Count) { throw 'Unexpected Advanced in map-only installation.' }
    } else {
        $null = Read-ComboLine $role 0 "advancedChannel=ratlab\.advanced\.$version"
        $null = Read-ComboLine $role 0 'OK fresh room allows moving an empty cage'
        $null = Read-ComboLine $role 0 ([regex]::Escape($RatLabLayout))
        $null = Read-ComboLine $role 0 'OK cage check default 16'
        $null = Read-ComboLine $role 0 'OK task kick wire contract'
        $null = Read-ComboLine $role 0 'OK choice wire replaces legacy afterlife command'
        $null = Read-ComboLine $role 0 'OK eleven mouse jobs and eight chef styles enabled by default, tarot 14 and gambler 8'
        $null = Read-ComboLine $role 0 'OK current action numbers'
    }
    $modules[$role] = Read-ComboLine $role 0 "version=$version modules=[a-f0-9]{32}(?:,[a-f0-9]{32}){$more} rooms=$dll"
    $count = @($records[$role] -cmatch ' r=\d+ OK ').Count
    $null = Read-ComboLine $role ($rounds+1) "PASS checks=$count token=$Token"
    $null = Read-ComboLine $role ($rounds+1) 'OK clean exit'
}
if (($modules.host -split ' rooms=')[0] -cne ($modules.one -split ' rooms=')[0] -or
    (!$missing -and $modules.host -cne $modules.one)) { throw 'Different build on the other endpoint.' }
if ($shuffled) {
    foreach ($role in 'host','one') {
        if (@($records[$role] -cmatch ' SHUFFLED_FURNITURE ').Count -ne $rounds -or $records[$role] -cmatch ' FURNITURE_CONTROLLED ') {
            throw "Expected one unforced furniture observation per round on $role."
        }
    }
}
if ($shuffled -or $splitDiner) {
    $exits = Get-Content -LiteralPath "$target/$Token-exit.json" -Raw | ConvertFrom-Json -AsHashtable
    if ($exits.token -cne $Token -or $exits.host -isnot [long] -or $exits.one -isnot [long] -or $exits.host -or $exits.one) {
        throw "Missing or unsuccessful $mode process exits."
    }
}
$seen = @{}
for ($round = 1; $round -le $rounds; $round++) {
    if ($reorder) {
        Assert-ReorderRound
        if ($splitDiner) { Assert-SplitRound }
        continue
    }
    $challenge = ($mix -and $round -eq 3) -or ($conflict -and $round -eq 2)
    $invalid = $conflict -and $round -eq 4
    $noReply = $missingChallenge -and $round -eq 1
    $roles = $nativeBell -or $conflict -or $missingChallenge -or
        (!$terrain -and !$screen -and $round -lt $rounds -and (!$mix -or $round -eq 1))
    $tasks = !$nativeBell -and ($conflict -or $missingChallenge -or
        (!$terrain -and !$screen -and $round -lt $rounds -and (!$mix -or $round -ne 1)))
    $advanced = $roles -or $tasks
    $room = if ($screen) { if ($round -eq 2) { $screenRoom } else { 0 } }
    elseif ($round -eq $rounds -or $missingChallenge) { 0 } elseif ($terrain) { $terrain } elseif ($nativeBell) { 3 }
    elseif ($conflict) { if ($round -eq 3) { 2 } else { 0 } } elseif ($mix) {
        @(4,5,0,0)[$round-1]
    } elseif ($round -eq 1) { 1 } else { 2 }
    $offer = if ($room -eq 6) { if ($screen) { 16 } else { 15 } }
    elseif ($screen -and $round -lt $rounds) { 9+$room }
    elseif ($room) { $room+3 } elseif ($challenge -and $conflict) { 3 } else { 0 }
    $code = if ($missing) { 0 } else { $offer }
    $theme = if ($round -eq 2 -and $room) { 2 } else { 1 }
    $annex = $code -and $room
    $threshold = if ($annex) { 3 } else { 0 }
    $hostMode = if ($challenge -and $conflict) { 3 } elseif ($challenge -or $invalid -or $noReply) { 2 } else { [int][bool]$room }
    $null = Read-ComboLine host $round "COMBO_OFFER code=$offer"
    $null = Read-ComboLine host $round "COMBO_CONFIG case=$mode roles=$roles tasks=$tasks mode=$hostMode request=$room"
    $null = Read-ComboLine one $round "COMBO_CONFIG case=$mode roles=False tasks=False mode=3 request=$room"
    if ($challenge) {
        Assert-Challenge
        continue
    }
    if ($invalid) { $null = Read-ComboLine host $round 'INVALID drawing=4 offered=False bytes=0' }
    if ($noReply) { $null = Read-ComboLine host $round 'DRAWING OFFER mode=0 bytes=6 code=1000001' }
    if ($screen) { $screenSeed = Assert-DiningRound }
    $identity = $hint = $seed = $score = $null
    foreach ($role in 'host','one') {
        Assert-PantryRound $role
        foreach ($wall in 2,3) {
            $null = Read-ComboLine $role $round "GATE wall=wall_ventilation_hole \($wall\) rays=18 threshold=$threshold"
        }
        $line = Read-ComboLine $role $round "COMBO_WORLD mode=$code era=\d+ layout=\d+ theme=$theme roles=\d+/\d+,\d+/\d+ cards=\d+(,\d+){4} bell=\S+ altar=\S+ tv=\d+ phone=\d+ any=\S+ geo=\S+"
        if ($identity -and $identity -cne $line) { throw "Round $round map, actor, event or layout disagreement" }
        $identity = $line
        $cards = (($line -split ' cards=')[1] -split ' ')[0]
        if (($cards -split ',') -cmatch '^100[1-7]$') { throw 'A custom goal entered the disabled expanded pool.' }
        $null = Read-ComboLine $role $round 'OK unmodified four-star five-card goal pool and expected native bell'
        $null = Read-ComboLine $role $round 'OK same geometry, task order, altar, bell, player IDs and epoch'
        $null = Read-ComboLine $role $round 'COMBO_RETURN active=False room=0 epoch=0 placement=0 goals=4'
        $null = Read-ComboLine $role $round 'OK combo cleanup releases roots, item anchor, sync, bell, and session'
        if ($preset) {
            if ($line -cnotmatch ' era=(\d+) layout=(\d+) theme=\d+ roles=\d+/(\d+),\d+/(\d+) ') { throw 'Missing body or epoch.' }
            Assert-Preset $role $Matches[1] $Matches[2] $Matches[3] $Matches[4]
            if ($invalid -or $noReply) {
                if (@($records[$role] -cmatch " r=$round OK rejected challenge kept enhanced restaurant$").Count -ne 2) {
                    throw 'Failed map did not retain the enhanced round through cleanup.'
                }
            }
        }
        $events = @($records[$role] -cmatch " r=$round COMBO_(WORLD|WALK|END|SCORE|RETURN) " |
            ForEach-Object { ($_ -split ' COMBO_')[1].Split(' ')[0] })
        $walks = $annex -and (($role -ceq 'host') -eq ($round % 2 -eq 0))
        $expected = @('WORLD'
            if ($walks) { 'WALK' }
            if ($annex) { 'END' }
            if ($annex -and $tasks -and $round -eq 2) { 'SCORE' }
            'RETURN')
        if (($events -join ',') -cne ($expected -join ',')) { throw "Unexpected action order for $role round $round." }
        if (!$annex) {
            if ($screen) {
                $null = Read-ComboLine $role $round 'OK natural task draw and native kitchen bell'
                $null = Read-ComboLine $role $round "NATIVE_DECK cards=$cards"
            }
            if ($line -cnotmatch ' any=-534,107,-1534 geo=none$') { throw 'Fallback did not retain original geometry.' }
            if (@($records[$role] -cmatch " r=$round (COMBO_(WALK|HINT|SCORE|END|UNDER)|PASSAGE) ").Count) { throw 'Unexpected shortcut actions in the original restaurant.' }
            continue
        }
        $lights = if ($room -in 2,5) { 4 } else { 2 }
        $built = if ($role -ceq 'host') { 2 } else { 1 }
        $yaw = if ($room -in 4,5) { 180 } else { 0 }
        $null = Read-ComboLine $role $round "PASSAGE_POSE room=$room yaw=$yaw center=-1000,0,-1200"
        $passage = Read-ComboLine $role $round "PASSAGE room=$room code=$code seed=\d{1,6} theme=$theme built=$built spot=-1"
        $value = [int](($passage -split ' seed=')[1] -split ' ')[0]
        if ($value -ge 999984 -or $value % 2 -ne $theme-1 -or ($null -ne $seed -and $value -ne $seed) -or
            ($screen -and $value -ne $screenSeed)) {
            throw 'Wrong shortcut seed, theme or peer.'
        }
        $seed = $value
        $null = Read-ComboLine $role $round 'OK control blocked under loading mask after map release and restored on play'
        if ($line -cnotmatch " any=-65,30,-1895 geo=(?<mesh>\d+)/(?<solid>\d+)/$lights/[A-F0-9]{64}$" -or
            [int]$Matches.mesh -lt 150 -or [int]$Matches.solid -lt 115) { throw 'Invalid geometry signature.' }
        if ($tasks) {
            $null = Read-ComboLine $role $round 'OK native bell card and live short list use the Advanced location'
            $label = Read-ComboLine $role $round 'COMBO_HINT location=.+ long=.+ short=.+'
            if ($label -cnotmatch '^COMBO_HINT location=(?<place>.+?) long=(?<full>.+) short=(?<short>.+)$' -or
                !$Matches.full.Contains($Matches.place) -or !$Matches.short.Contains($Matches.place)) { throw 'Bell hint omits its expected room.' }
            if ($hint -and $hint -cne $label) { throw 'Inconsistent bell hints.' }
            $hint = $label
            if ($round -eq 2) {
                $current = Read-ComboLine $role $round 'COMBO_SCORE bell=120,140,-771 rings=[1-9]\d* points=1 remaining=3 cards=5'
                if ($score -and $score -cne $current) { throw 'Different native bell scores.' }
                $score = $current
            }
        } elseif ($nativeBell) {
            if (($cards -split ',')[0..1] -cnotcontains '12') { throw 'Bell is not in the two revealed cards.' }
            $null = Read-ComboLine $role $round "BELL_DRAW forced=True cards=$cards"
            $null = Read-ComboLine $role $round 'BELL_LABEL location=Kitchen card=True short=True'
            $null = Read-ComboLine $role $round 'BELL_NOTICE original=True count=1'
            $null = Read-ComboLine $role $round 'ANNEX room=3 rings=10 points=1 remaining=3 result=None'
            if (@($records[$role] -cmatch " r=$round NATIVE_DECK ").Count) { throw 'Controlled draw was labelled natural.' }
        } else {
            $null = Read-ComboLine $role $round 'OK natural task draw and native kitchen bell'
            $null = Read-ComboLine $role $round "NATIVE_DECK cards=$cards"
            if (@($records[$role] -cmatch " r=$round COMBO_(HINT|SCORE|ROW) ").Count) { throw 'Unexpected task intervention.' }
        }
        $end = Read-ComboLine $role $round 'COMBO_END at=-?\d+,-?\d+,-?\d+'
        $xyz = ($end -split ' at=')[1] -split ','
        if ([math]::Abs([int]$xyz[0]+360) -gt 20 -or [math]::Abs([int]$xyz[2]+1600) -gt 20) {
            throw 'Other endpoint did not observe the storage exit.'
        }
    }
    if (!$tasks -and $identity -cnotmatch ' layout=0 .* bell=0/\d+/-143,130,290 altar=0/\S+ tv=0 phone=0 ') {
        throw 'Native kitchen bell or unmodified layout lost.'
    }
    if (!$advanced) {
        if ($identity -cnotmatch ' era=0 layout=0 ' -or @($records.host + $records.one | Where-Object { $_ -cmatch " r=$round COMBO_(ACTOR|ROSTER) " }).Count) {
            throw 'Unexpected role or task frame in a native round.'
        }
    } else {
        if ($identity -cnotmatch ' era=([1-9]\d*) layout=(\d+) theme=') { throw 'Missing Advanced state.' }
        $epoch = $Matches[1]
        $layout = [int]$Matches[2]
        if ($seen.ContainsKey($epoch) -or ($tasks -and (($layout -band 7) -notin (1..6) -or ($layout -shr 3) -notin (1..384)))) {
            throw 'Stale epoch or invalid placement.'
        }
        $seen[$epoch] = $true
        if ($code -and $tasks -and $round -eq 2 -and (($layout -shr 3) -ne 68 -or $identity -cnotmatch ' tv=26 phone=9 ')) { throw 'Expected office TV move and phone clue.' }
        if ($code -and $tasks -and $round -eq 3 -and (($layout -shr 3) -ne 5 -or $identity -cnotmatch ' tv=25 ')) { throw 'Expected office TV at home.' }
    }
    $chef = if ($round % 2) { 'host' } else { 'one' }
    $rat = if ($round % 2) { 'one' } else { 'host' }
    $chefId = if ($round % 2) {0} else {1}
    $mouseId = 1 - $chefId
    if ($identity -cnotmatch " roles=$chefId/(?<cook>\d+),$mouseId/(?<mouse>\d+) " -or $Matches.cook -eq $Matches.mouse) {
        throw 'Wrong shortcut actor assignment.'
    }
    $chefObject, $ratObject = $Matches.cook, $Matches.mouse
    if ($roles) {
        $chefFrame = (Read-ComboLine $chef $round "COMBO_ACTOR $chefObject/Chef/Listen/$layout").Substring(12)
        $ratFrame = (Read-ComboLine $rat $round "COMBO_ACTOR $ratObject/Scout/(Listen|Scarecrow|Cloak|Shepherd|Hunter|None)/$layout").Substring(12)
        $null = Read-ComboLine host $round "COMBO_ROSTER rat=$ratFrame chef=$chefFrame"
    } elseif ($tasks) {
        $null = Read-ComboLine $chef $round "COMBO_ACTOR $chefObject/None/None/$layout"
        $null = Read-ComboLine $rat $round "COMBO_ACTOR $ratObject/None/None/$layout"
        if (@($records.host -cmatch " r=$round COMBO_ROSTER ").Count) { throw 'Unexpected job roster in task-only round.' }
    }
    if ($annex) {
        if ($room -eq 3) {
            $null = Read-ComboLine $rat $round 'COMBO_UNDER racks=2'
            foreach ($role in 'host','one') {
                foreach ($rack in 2,9) {
                    $null = Read-ComboLine $role $round "OK sorting room rack $rack has a clear mouse-height passage"
                }
            }
        }
        $walk = Read-ComboLine $rat $round 'COMBO_WALK gates=2 distance=\d+\.\d+ steps=\d+ peak=\d+\.\d+ feet=\S+'
        if ($walk -cnotmatch 'distance=(?<m>\S+) steps=(?<n>\d+) peak=(?<step>\S+) feet=(?<low>-?\d+\.\d+)\.\.(?<high>-?\d+\.\d+)$' -or
            [double]$Matches.m -lt 13.5 -or [int]$Matches.n -le 300 -or [double]$Matches.step -gt .16 -or
            [double]$Matches.low -lt -.06 -or [double]$Matches.high -gt .12 -or
            [double]$Matches.high -lt [double]$Matches.low -or [double]$Matches.high - [double]$Matches.low -gt .1201) {
            throw 'Missing continuous movement through the shortcut.'
        }
        $null = Read-ComboLine $rat $round 'OK continuous mouse walk across both doors'
    }
}
Write-Host "PASS $mode $Token. Both endpoints agreed for $rounds rounds."
