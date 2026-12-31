#Requires -Version 7.0
# Exercise both client assignments or replay copies of the three actual logs.
[CmdletBinding(DefaultParameterSetName='Synthetic')]
param(
    [Parameter(ParameterSetName='Replay', Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Replay', Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/SeatSamples.ps1" -Scenario Spirit

function New-SpiritLog([string]$Role, [bool]$Swap) {
    $clients = @{host=0; one=8; two=5}
    $pilot,$partner = if ($Swap) { 'one','two' } else { 'two','one' }
    $actors = @{host=101; one=102; two=103}
    $cook = $Role -eq 'host'
    $owner = $clients[$pilot]
    $mouse = $clients[$partner]
    $m = $actors[$pilot]
    $n = $actors[$partner]
    $job = if ($cook) { 'Chef' } elseif ($Role -eq $pilot) { 'Medium' } else { 'None' }
    $lines = @(New-SeatHeader)
    $lines += 'OK assigned a real Listen, Medium and ordinary partner'
    $lines += "spirit r=1 epoch=49 local=$($clients[$Role]) job=$job actor=$($actors[$Role]) chef=101/0 medium=$m/$owner partner=$n/$mouse"
    $lines += 'voice stage=spirit1 mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False'
    $lines += 'OK three peers agree on assignments and builds'
    $lines += "ritual step=light stage=ready altar=0 lighter=42 actor=$m owner=$owner lit=0 uses=3"
    $lines += "ritual step=light stage=done altar=0 lighter=42 actor=$m owner=$owner lit=5 uses=3 released=True"

    function New-SpiritCapture($Step, $Body, $Client, $Score) {
        if ($cook) {
            $ratio = if ($Swap) { '1.975' } else { '2,025' }
            "cageDrain step=$Step measured=$ratio"
            "OK native drain twice the free rat $Step"
        }
        "OK one real prisoner and no second tier $Step"
        $mine = $Client -eq $clients[$Role]
        "spiritCage step=$Step actor=$Body owner=$Client score=$Score rate=$(2 * [int]$mine)"
        if (!$cook -and !$mine) { "OK native rescue permitted $Step" }
    }
    function New-SpiritGhost($Step, $Old, $Client, $Ghost, $Class) {
        "OK only the dead player's ghost has control $Step"
        "spiritDeath step=$Step actor=$Old owner=$Client ghost=$Ghost job=$Class"
    }
    function New-SpiritRitual($Step, $Old, $Client, $Ghost, $Body, $From, $To, $Class) {
        "ritual step=$Step stage=before altar=0 ghost=$Ghost owner=$Client lit=5 uses=$From"
        "ritual step=$Step stage=after altar=0 ghost=$Ghost owner=$Client lit=5 uses=$To rat=$Body released=True"
        "OK one new body without stealing its donor's owner $Step"
        "spiritLife step=$Step owner=$Client ghost=$Ghost body=$Body old=$Old donor=- job=$Class"
    }
    $lines += New-SpiritCapture normal $n $mouse 1
    $lines += New-SpiritGhost normal $n $mouse 201 Ghost
    $lines += New-SpiritRitual normal $n $mouse 201 301 3 2 None
    $lines += New-SpiritCapture reset 301 $mouse 2
    $lines += New-SpiritCapture medium $m $owner 1
    $lines += New-SpiritGhost medium $m $owner 202 Medium
    $lines += 'OK only a first ghost can use a teammate corpse seek','spiritAim step=seek ghost=202 donor=- ready=False'
    $lines += 'OK only a first ghost can use a teammate corpse rise',"spiritAim step=rise ghost=202 donor=$n ready=True"
    if ($Role -eq $pilot) { $lines += 'OK owner-controlled F on ghost rise','spiritF step=rise ghost=202' }
    if ($cook) { $lines += "spiritWire message=Press role=$(Get-RatLabRoleKey 'Medium') epoch=49 sender=$owner bytes=$($RatLabWire.Press)" }
    $lines += "OK one new body without stealing its donor's owner rise"
    $lines += "spiritLife step=rise owner=$owner ghost=202 body=302 old=$m donor=$n job=Medium"
    $lines += New-SpiritCapture rise 302 $owner 2
    # Reuse a long-retired ghost ID, never a still-spawned corpse.
    $lines += New-SpiritGhost donor 301 $mouse 201 Ghost
    $lines += New-SpiritRitual donor 301 $mouse 201 303 2 1 None
    $lines += New-SpiritGhost spent 302 $owner 204 Ghost
    $lines += 'OK only a first ghost can use a teammate corpse spent','spiritAim step=spent ghost=204 donor=301 ready=False'
    if ($Role -eq $pilot) { $lines += 'OK owner-controlled F on ghost spent','spiritF step=spent ghost=204' }
    $lines += 'OK spent passive leaves second ghost and valid corpse intact'
    $lines += New-SpiritRitual spent 302 $owner 204 304 1 0 Medium
    $lines += 'OK only one afterlife request and four first-tier captures'
    $lines += "spiritEnd epoch=49 frames=$([int](!$cook)*300) presses=$([int]($Role -eq $pilot)*2) requests=$([int]$cook) cages=4 clear=True"
    $lines += 'OK lobby retires match','OK spirit state retired in lobby','spiritLobby r=1 epoch=0 clear=True'
    Complete-SeatSample $Role $lines 1
}

if ($synthetic) {
    foreach ($swap in $true,$false) {
        foreach ($role in $roles) {
            New-SpiritLog $role $swap | Set-Content -LiteralPath "$dir/$Token-$role.log" -Encoding utf8
        }
        Invoke-SeatCheck
    }
}
$first = Get-Content -LiteralPath "$dir/$Token-one.log" -Encoding utf8
$pilot,$partner = if ($first -cmatch ' spirit r=1 .* job=Medium ') { 'one','two' } else { 'two','one' }
Test-SeatWire
Test-SeatRejection host ' voice stage=spirit1 mode=Disabled' ' voice stage=spirit1 mode=Open' 'silent round'
Test-SeatRejection $pilot '( spirit r=1 .*?job=)Medium' '${1}None' 'wrong roster'
Test-SeatRejection $partner '( spirit r=1 .*?medium=)\d+/' '${1}4999999/' 'wrong roster'
Test-SeatRejection host '( spirit r=1 epoch=)\d+' '${1}4294967296' 'Invalid epoch'
Test-SeatRejection host '(ritual step=light stage=ready .*?lit=)0' '${1}1' 'unlit ritual'
Test-SeatRejection $roles '(ritual step=light stage=ready altar=)(\d+) lighter=\d+' '${1}${2} lighter=${2}' 'Reused active object'
Test-SeatRejection two '(ritual step=light stage=ready altar=)\d+' '${1}4999999' 'inconsistent unlit ritual'
Test-SeatRejection one '(ritual step=light stage=done .*?owner=)\d+' '${1}0' 'lit ritual'
Test-SeatRejection host '(ritual step=light stage=done .*?lit=)5' '${1}4' 'lit ritual'
Test-SeatRejection $roles '(ritual step=light stage=done .*?uses=)3' '${1}2' 'lit ritual'

foreach ($step in 'normal','reset','medium','rise') {
    $who,$helper = if ($step -in 'normal','reset') { $partner,$pilot } else { $pilot,$partner }
    Test-SeatRejection $who "(spiritCage step=$step .*?rate=)2" '${1}3' "capture $step"
    Test-SeatRejection $helper "(spiritCage step=$step .*?rate=)0" '${1}2' "capture $step"
    Test-SeatRejection host "(spiritCage step=$step .*?rate=)0" '${1}2' "capture $step"
    Test-SeatRejection $roles "(spiritCage step=$step .*?score=)[12]" '${1}0' "capture $step"
    Test-SeatRejection $who "(spiritCage step=$step .*?owner=)\d+" '${1}0' "capture $step"
    Test-SeatRejection $helper "OK native rescue permitted $step" 'OK skipped' "rescue $step"
    Test-SeatRejection host "(cageDrain step=$step measured=)\S+" '${1}2.026' "Wrong native drain $step"
    Test-SeatRejection host "OK native drain twice the free rat $step" 'OK skipped' "host drain $step"
}
Test-SeatRejection host '(cageDrain step=rise measured=)\S+' '${1}1.974' 'Wrong native drain rise'
Test-SeatRejection $partner '(spiritCage step=reset actor=)\d+' '${1}4999999' 'capture reset'
Test-SeatRejection $pilot '(spiritCage step=rise actor=)\d+' '${1}4999999' 'capture rise'
foreach ($step in 'normal','medium','donor','spent') {
    Test-SeatRejection $roles "(spiritDeath step=$step actor=)(\d+)( owner=\d+ ghost=)\d+" '${1}${2}${3}${2}' "Reused active object"
    Test-SeatRejection two "(spiritDeath step=$step .*?ghost=)\d+" '${1}4999999' "inconsistent death $step"
    Test-SeatRejection host "OK only the dead player's ghost has control $step" 'OK skipped' "ghost control $step"
}
foreach ($step in 'normal','donor','spent') {
    Test-SeatRejection $roles "(ritual step=$step stage=before .*?uses=)\d" '${1}0' "altar before $step"
    Test-SeatRejection $roles "(ritual step=$step stage=after .*?uses=)\d" '${1}3' "altar after $step"
    Test-SeatRejection one "(ritual step=$step stage=after .*?released=)True" '${1}False' "altar after $step"
    Test-SeatRejection $roles "(ritual step=$step stage=after .*?rat=)\d+" '${1}4999999' "Wrong altar body $step"
    Test-SeatRejection $roles "(spiritLife step=$step .*?donor=)-" '${1}1' "new body $step"
}
Test-SeatRejection $roles '(spiritDeath step=medium .*?job=)Medium' '${1}Ghost' 'death medium'
Test-SeatRejection $roles '(spiritDeath step=spent .*?job=)Ghost' '${1}Medium' 'death spent'
Test-SeatRejection $roles '(spiritAim step=seek .*?ready=)False' '${1}True' 'aim seek'
Test-SeatRejection $roles '(spiritAim step=rise .*?donor=)\d+' '${1}-' 'aim rise'
Test-SeatRejection $roles '(spiritAim step=spent .*?ready=)False' '${1}True' 'aim spent'
Test-SeatRejection $roles '(spiritAim step=spent .*?donor=)\d+' '${1}-' 'aim spent'
foreach ($step in 'rise','spent') {
    Test-SeatRejection $pilot "OK owner-controlled F on ghost $step" 'OK skipped' "F control $step"
    Test-SeatRejection $pilot "(spiritF step=$step ghost=)\d+" '${1}4999999' "F press $step"
}
Test-SeatRejection host 'spiritWire message=Press' 'spiritWire message=Choice' 'afterlife request'
Test-SeatRejection host '(spiritWire .*?role=)[0-9a-f]{16}' ('${1}' + (Get-RatLabRoleKey 'Tarot')) 'afterlife request'
Test-SeatRejection host '(spiritWire .*?epoch=)\d+' '${1}0' 'afterlife request'
Test-SeatRejection host '(spiritWire .*?sender=)\d+' '${1}0' 'afterlife request'
Test-SeatRejection host '(spiritWire .*?)bytes=\d+' "`${1}bytes=$($RatLabWire.Choice)" 'afterlife request'
Test-SeatRejection host '(spiritWire .*?)bytes=\d+' '${1}bytes=1' 'afterlife request'
Test-SeatRejection $roles '(spiritLife step=rise .*?body=)\d+( old=\d+ donor=(\d+))' '${1}${3}${2}' 'Reused active object'
Test-SeatRejection $roles '(spiritLife step=rise .*?body=)\d+( old=(\d+))' '${1}${3}${2}' 'Reused active object'
Test-SeatRejection $roles '(spiritLife step=rise .*?ghost=)(\d+) body=\d+' '${1}${2} body=${2}' 'Reused active object'
Test-SeatRejection two '(spiritLife step=rise .*?body=)\d+' '${1}4999999' 'inconsistent new body rise'
Test-SeatRejection $roles '(spiritLife step=rise .*?job=)Medium' '${1}None' 'new body rise'
Test-SeatRejection $roles '(spiritLife step=rise .*?owner=)\d+' '${1}0' 'new body rise'
Test-SeatRejection host 'OK spent passive leaves second ghost and valid corpse intact' "spiritWire message=Press role=$(Get-RatLabRoleKey 'Medium') epoch=49 sender=5 bytes=$($RatLabWire.Press)" 'second request denied'
Test-SeatRejection $pilot '(spiritEnd .*?presses=)2' '${1}1' 'spirit counters'
Test-SeatRejection host '(spiritEnd .*?requests=)1' '${1}2' 'spirit counters'
Test-SeatRejection $partner '(spiritEnd .*?requests=)0' '${1}1' 'spirit counters'
Test-SeatRejection $partner '(spiritEnd .*?frames=)\d+' '${1}0' 'spirit counters'
Test-SeatRejection host '(spiritEnd .*?cages=)4' '${1}3' 'spirit counters'
Test-SeatRejection $pilot 'OK spirit state retired in lobby' 'OK skipped' 'spirit cleanup'
Test-SeatRejection $pilot 'spiritLobby r=1 epoch=0' 'spiritLobby r=1 epoch=49' 'lobby cleanup'
Invoke-SeatCheck
Write-Output "Spirit regression passed. Rejected $count altered samples. Evidence in $dir"
