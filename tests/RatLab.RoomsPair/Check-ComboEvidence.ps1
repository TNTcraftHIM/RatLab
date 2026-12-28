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
if ($mode -cnotin 'combo','combo-missing') { throw 'Unexpected shortcut scenario.' }
$missing = $mode -ceq 'combo-missing'
$rounds = if ($missing) { 2 } else { 4 }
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
    $modules[$role] = Read-ComboLine $role 0 "version=$version modules=[a-f0-9]{32}(?:,[a-f0-9]{32}){4} rooms=$dll"
    $count = @($records[$role] -cmatch ' r=\d+ OK ').Count
    $null = Read-ComboLine $role ($rounds+1) "PASS checks=$count token=$Token"
    $null = Read-ComboLine $role ($rounds+1) 'OK clean exit'
}
if (($modules.host -split ' rooms=')[0] -cne ($modules.one -split ' rooms=')[0] -or
    (!$missing -and $modules.host -cne $modules.one)) { throw 'Different build on the other endpoint.' }
$seen = @{}
for ($round = 1; $round -le $rounds; $round++) {
    $advanced = $round -lt $rounds
    $room = if (!$advanced) { 0 } elseif ($round -eq 1) { 1 } else { 2 }
    $offer = if ($advanced) { $room+3 } else { 0 }
    $code = if ($missing) { 0 } else { $offer }
    $theme = if ($round -eq 2 -and $advanced) { 2 } else { 1 }
    $threshold = if ($code) { 3 } else { 0 }
    $hostMode = [int]$advanced
    $null = Read-ComboLine host $round "COMBO_OFFER code=$offer"
    $null = Read-ComboLine host $round "COMBO_CONFIG case=$mode advanced=$advanced mode=$hostMode request=$room"
    $null = Read-ComboLine one $round "COMBO_CONFIG case=$mode advanced=False mode=3 request=$room"
    $identity = $hint = $null
    foreach ($role in 'host','one') {
        foreach ($wall in 2,3) {
            $null = Read-ComboLine $role $round "GATE wall=wall_ventilation_hole \($wall\) rays=18 threshold=$threshold"
        }
        $line = Read-ComboLine $role $round "COMBO_WORLD mode=$code era=\d+ layout=\d+ theme=$theme roles=\d+/\d+,\d+/\d+ cards=\d+(,\d+){4} bell=\S+ altar=\S+ tv=\d+ phone=\d+ any=\S+ geo=\S+"
        if ($identity -and $identity -cne $line) { throw "Round $round map, actor, event or layout disagreement" }
        $identity = $line
        $null = Read-ComboLine $role $round 'OK unmodified four-star five-card goal pool and expected native bell'
        $null = Read-ComboLine $role $round 'OK same geometry, task order, altar, bell, player IDs and epoch'
        $null = Read-ComboLine $role $round 'COMBO_RETURN active=False room=0 epoch=0 placement=0 goals=4'
        $null = Read-ComboLine $role $round 'OK combo cleanup releases roots, item anchor, sync, bell, and session'
        if (!$code) {
            if ($line -cnotmatch ' any=-534,107,-1534 geo=none$') { throw 'Fallback did not retain original geometry.' }
            if (@($records[$role] -cmatch " r=$round COMBO_(WALK|HINT|SCORE|END) ").Count) { throw 'Unexpected shortcut actions in the original restaurant.' }
            continue
        }
        $lights = if ($code -eq 4) { 2 } else { 4 }
        $null = Read-ComboLine $role $round 'OK control blocked under loading mask after map release and restored on play'
        if ($line -cnotmatch " any=-65,30,-1895 geo=\d{3,}/\d{3,}/$lights/[A-F0-9]{64}$") { throw 'Invalid geometry signature.' }
        $null = Read-ComboLine $role $round 'OK native bell card and live short list use the Advanced location'
        $label = Read-ComboLine $role $round 'COMBO_HINT location=.+ long=.+ short=.+'
        if ($label -cnotmatch '^COMBO_HINT location=(?<place>.+?) long=(?<full>.+) short=(?<short>.+)$' -or
            !$Matches.full.Contains($Matches.place) -or !$Matches.short.Contains($Matches.place)) { throw 'Bell hint omits its expected room.' }
        if ($hint -and $hint -cne $label) { throw 'Inconsistent bell hints.' }
        $hint = $label
        $null = Read-ComboLine $role $round 'COMBO_END at=-?\d+,-?\d+,-?\d+'
        if ($round -eq 2) {
            $null = Read-ComboLine $role $round 'COMBO_SCORE bell=120,140,-771 rings=[1-9]\d* points=1 remaining=3 cards=5'
        }
    }
    if (!$advanced) {
        if ($identity -cnotmatch ' era=0 layout=0 .* bell=0/\d+/-143,130,290 altar=0/' ) { throw 'Next round did not restore the original bell.' }
        continue
    }
    if ($identity -cnotmatch ' era=([1-9]\d*) layout=([1-9]\d*) theme=') { throw 'Missing Advanced state.' }
    $epoch = $Matches[1]
    $layout = [int]$Matches[2]
    if ($seen.ContainsKey($epoch) -or ($layout -band 7) -notin (1..6) -or ($layout -shr 3) -notin (1..384)) { throw 'Stale epoch or invalid placement.' }
    $seen[$epoch] = $true
    if ($round -eq 2 -and (($layout -shr 3) -ne 68 -or $identity -cnotmatch ' tv=26 phone=9 ')) { throw 'Expected office TV move and phone clue.' }
    if ($round -eq 3 -and (($layout -shr 3) -ne 5 -or $identity -cnotmatch ' tv=25 ')) { throw 'Expected office TV at home.' }
    $chef = if ($round % 2) { 'host' } else { 'one' }
    $rat = if ($round % 2) { 'one' } else { 'host' }
    $chefId = if ($round % 2) {0} else {1}
    $mouseId = 1 - $chefId
    if ($identity -cnotmatch " roles=$chefId/(?<cook>\d+),$mouseId/(?<mouse>\d+) " -or $Matches.cook -eq $Matches.mouse) {
        throw 'Wrong shortcut actor assignment.'
    }
    $chefObject, $ratObject = $Matches.cook, $Matches.mouse
    $chefFrame = (Read-ComboLine $chef $round "COMBO_ACTOR $chefObject/Chef/Listen/$layout").Substring(12)
    $ratFrame = (Read-ComboLine $rat $round "COMBO_ACTOR $ratObject/Scout/\w+/$layout").Substring(12)
    $null = Read-ComboLine host $round "COMBO_ROSTER rat=$ratFrame chef=$chefFrame"
    if ($code) {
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
