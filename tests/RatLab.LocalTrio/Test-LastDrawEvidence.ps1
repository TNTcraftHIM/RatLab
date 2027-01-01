#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Synthetic')]
param(
    [Parameter(ParameterSetName='Replay', Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Replay', Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
if ($Token -and (Test-Path -LiteralPath "$Destination/SYNTHETIC.txt")) {
    throw 'Replay requires recorded LastDraw logs, not synthetic samples.'
}
. "$PSScriptRoot/SeatSamples.ps1" -Scenario LastDraw

function New-LastDrawLog([string]$Role, [string]$First, [string]$Second, [string]$NewBody) {
    $clients = @{ host=0; one=8; two=5 }
    $lines = @(New-SeatHeader)
    foreach ($r in 1,2) {
        $epoch = 260 + $r
        $stars = 2 + $r
        $altar = 100 + $r
        $cook = $roles[$r - 1]
        $pilot = if ($r -eq 2) { $Second } else { $First }
        $mate = $roles | Where-Object { $_ -ne $cook -and $_ -ne $pilot }
        $chef = 201 + 10 * $r
        $old = $chef + 1
        $other = $chef + 2
        $ghost = 300 + $r
        $owner = $clients[$pilot]
        $job,$actor = if ($Role -eq $cook) { 'Chef',$chef } elseif ($Role -eq $pilot) { 'Tarot',$old } else { 'None',$other }
        $lines += 'OK assigned a real Listen, Tarot and ordinary partner'
        $lines += "lastdraw r=$r epoch=$epoch local=$($clients[$Role]) job=$job actor=$actor " +
            "chef=$chef/$($clients[$cook]) tarot=$old/$owner partner=$other/$($clients[$mate])"
        $lines += "voice stage=lastdraw$r mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False"
        $lines += 'OK three peers agree on assignments and builds'
        $lines += "lastStart r=$r altar=$altar uses=3 stars=$stars clean=True"
        $lines += "lastGhost r=$r old=$old ghost=$ghost owner=$owner job=Tarot parked=999 eligible=True"
        $pressRole = Get-RatLabRoleKey 'Tarot'
        if ($Role -eq 'host') {
            $lines += "lastRequest r=$r stage=wrong sender=$($clients[$mate]) message=Press role=$pressRole bytes=$([int]($mate -ne 'host') * $RatLabWire.Press)"
        }
        $lines += "lastReject r=$r stage=wrong ghost=$ghost eligible=True deals=0"
        $bytes = [int]($pilot -ne 'host') * $RatLabWire.Press
        $draws = if ($r -eq 1) { 2 } else { 1 }
        for ($deal = 1; $deal -le $draws; $deal++) {
            $win = $deal -eq $draws
            $stage = if ($deal -eq 1) { 'draw' } else { 'retry' }
            if ($Role -eq $pilot) {
                $lines += "lastReady r=$r stage=$stage ghost=$ghost wait=0 cooldown=10"
                $lines += "lastKey r=$r stage=$stage ghost=$ghost key=F count=$(2*$deal-1)"
            }
            $linked = if ($win) { $NewBody } else { '0' }
            $card = if ($win) { 15 } else { 7 }
            if ($Role -eq 'host') {
                $lines += "lastRequest r=$r stage=$stage sender=$owner message=Press role=$pressRole bytes=$bytes"
                $lines += "lastRoll r=$r ghost=$ghost chance=5 ticket=$(5-[int]$win) card=$card reveal=15 partner=$linked sent=2 revived=$([int]$win)"
            }
            $body,$gap = if ($win) { $NewBody,21 } else { $ghost,0 }
            $lines += "lastLife r=$r old=$old ghost=$ghost owner=$owner body=$body job=Tarot alive=$([int]$win) " +
                "eligible=$(!$win) uses=3 errorMm=$gap blocked=False"
            if ($Role -eq $cook) {
                $lines += "lastCard r=$r actor=$chef seen=0 wire=0 card=0 reveal=0 partner=0 until=0 face=0 flashed=False"
            } else {
                $viewer = if ($Role -eq $pilot) { $body } else { $other }
                $title,$effect = if ($win) { '天使','复活了' } else { '愚者','空牌，没有效果' }
                $heading = if (!$win) { '-' } elseif ($Role -eq $pilot) { '你' } else { $pilot }
                $by = if ($win) { '-' } elseif ($Role -eq $pilot) { '由你抽的' } else { "由 $pilot 抽的" }
                $lines += "lastCanvas r=$r viewer=$viewer caster=$ghost target=$ghost " +
                    "heading=$heading title=$title effect=$effect by=$by vertices=80"
                $lines += "lastCard r=$r actor=$viewer seen=1 wire=$([int]($Role -ne 'host')) card=$card reveal=15 " +
                    "partner=$linked until=$(10*$deal).625 face=$card flashed=$(!$win)"
            }
            if (!$win) {
                if ($Role -eq $pilot) { $lines += "lastKey r=$r stage=early ghost=$ghost key=F count=2" }
                $lines += "lastReject r=$r stage=early ghost=$ghost eligible=True deals=1"
                if ($Role -eq 'host') { $lines += "lastRequest r=$r stage=cooldown sender=$owner message=Press role=$pressRole bytes=$bytes" }
                $lines += "lastReject r=$r stage=cooldown ghost=$ghost eligible=True deals=1"
                if ($Role -eq $pilot) { $lines += "lastCooldown r=$r ghost=$ghost wait=4.25 cooldown=10" }
            }
        }
        if ($Role -eq 'host') { $lines += "lastRequest r=$r stage=replay sender=$owner message=Press role=$pressRole bytes=$bytes" }
        $lines += "lastReject r=$r stage=replay ghost=$ghost eligible=False deals=$draws"
        $ghost = 501 + $r
        $lines += "lastDead r=$r old=$body ghost=$ghost owner=$owner job=Ghost parked=999 eligible=False"
        if ($Role -eq $pilot) { $lines += "lastKey r=$r stage=spent ghost=$ghost key=F count=$(2*$draws)" }
        $lines += "lastReject r=$r stage=spent ghost=$ghost eligible=False deals=$draws"
        $lines += 'OK last draw score and altar unchanged'
        $packets = if ($Role -eq 'host') { [int]($mate -ne 'host') + 2 * $draws * [int]($pilot -ne 'host') } else { 0 }
        $lines += "lastEnd r=$r epoch=$epoch frames=$([int]($Role -ne 'host')*72) keys=$([int]($Role -eq $pilot)*2*$draws) " +
            "requests=$([int]($Role -eq 'host')*(2*$draws+1)) packets=$packets altar=$altar uses=3 stars=$stars clear=True"
        if ($r -eq 2 -and $Role -eq 'host' -and $First -eq 'one') {
            $lines += "retired sight epoch=$epoch sender=8 chef=$chef rat=$body valid=True"
        }
        $lines += 'OK lobby retires match','OK last draw state retired in lobby',"lastdrawLobby r=$r epoch=0 clear=True"
    }
    Complete-SeatSample $Role $lines 2
}

if ($synthetic) {
    foreach ($first in 'one','two') {
        foreach ($second in 'host','two') {
            # NetworkObjectId zero is a valid new body. Failure uses the same zero only as an empty field.
            $newBody = if ($second -eq 'host') { '0' } else { '401' }
            foreach ($role in $roles) {
                New-LastDrawLog $role $first $second $newBody | Set-Content -LiteralPath "$dir/$Token-$role.log" -Encoding utf8
            }
            Invoke-SeatCheck
        }
    }
}
$one = Get-Content -LiteralPath "$dir/$Token-one.log" -Encoding utf8
$hostLines = Get-Content -LiteralPath "$dir/$Token-host.log" -Encoding utf8
$first = if ($one -cmatch ' lastdraw r=1 .* job=Tarot ') { 'one' } else { 'two' }
$second = if ($hostLines -cmatch ' lastdraw r=2 .* job=Tarot ') { 'host' } else { 'two' }
Test-SeatWire
Test-SeatRejection host 'lastStart r=1 altar=\d+' 'lastStart r=1 altar=900077' 'inconsistent starting altar'
Test-SeatRejection $roles '(lastGhost r=2 old=)\d+' '${1}900077' 'first ghost 2'
Test-SeatRejection $roles '(lastGhost r=1 old=)(\d+) ghost=\d+' '${1}${2} ghost=${2}' 'Reused first ghost'
Test-SeatRejection host 'stage=wrong sender=\d+' 'stage=wrong sender=0' 'wrong request'
Test-SeatRejection $roles '(lastReject r=1 stage=wrong .*?)eligible=True' '${1}eligible=False' 'foreign refusal'
Test-SeatRejection $first 'stage=draw ghost=\d+ key=F' 'stage=draw ghost=0 key=E' 'reader F'
Test-SeatRejection host '(lastRequest r=1 stage=draw .*?)bytes=\d+' '${1}bytes=0' 'draw request'
Test-SeatRejection host '(lastRequest r=1 stage=draw .*?)bytes=\d+' "`${1}bytes=$($RatLabWire.Choice)" 'draw request'
Test-SeatRejection host '(lastRequest r=1 stage=draw .*?)role=\w+' ('${1}role=' + (Get-RatLabRoleKey 'Medium')) 'draw request'
Test-SeatRejection host 'chance=5 ticket=5' 'chance=5 ticket=4' 'host outcome'
Test-SeatRejection host 'chance=5 ticket=4' 'chance=2 ticket=4' 'host outcome'
Test-SeatRejection host 'card=7 reveal=15 partner=0 sent=2' 'card=7 reveal=1 partner=0 sent=2' 'host outcome'
Test-SeatRejection $roles '(lastLife r=2 old=)(\d+)( .*?)body=\d+' '${1}${2}${3}body=${2}' 'Reused revived rat'
Test-SeatRejection host '(lastRoll r=2 .*?)partner=\d+' '${1}partner=900077' 'Wrong last draw partner'
Test-SeatRejection $second '(lastLife r=2 .*?)errorMm=\d+' '${1}errorMm=301' 'wrong landing'
Test-SeatRejection $second '(lastLife r=2 .*?)blocked=False' '${1}blocked=True' 'body and collision'
Test-SeatRejection $roles '(lastLife r=2 .*?)uses=3' '${1}uses=2' 'body and collision'
Test-SeatRejection $first '(lastCard r=1 .*?)flashed=True' '${1}flashed=False' 'mouse receipt'
Test-SeatRejection $second '(lastCard r=2 .*?)seen=1' '${1}seen=0' 'mouse receipt'
Test-SeatRejection $second '(lastCanvas r=2 viewer=)\d+( caster=)(\d+)' '${1}${3}${2}${3}' 'named canvas'
Test-SeatRejection $second '(lastCard r=2 .*?)until=[\d.,]+' '${1}until=0' 'Different card deadline'
Test-SeatRejection $second '(lastCanvas r=2 .*?)heading=\w+' '${1}heading=unknown' 'named canvas'
Test-SeatRejection $second '(lastCanvas r=2 .*?)vertices=\d+' '${1}vertices=0' 'Missing card artwork'
Test-SeatRejection one '(lastCard r=2 .*?)wire=0' '${1}wire=1' 'chef privacy'
Test-SeatRejection host '(lastRequest r=2 stage=replay .*?)message=Press' '${1}message=Action' 'replay request'
Test-SeatRejection $first '(stage=draw ghost=\d+) wait=0' '${1} wait=10' 'ready to draw'
Test-SeatRejection $roles '(lastLife r=1 .*?)eligible=True' '${1}eligible=False' 'body and collision'
Test-SeatRejection $first 'stage=early ghost=\d+ key=F' 'stage=early ghost=0 key=E' 'early F'
Test-SeatRejection $roles '(lastReject r=1 stage=early .*?)deals=1' '${1}deals=2' 'early key'
Test-SeatRejection host '(lastRequest r=1 stage=cooldown .*?)bytes=\d+' '${1}bytes=0' 'cooldown request'
Test-SeatRejection $roles '(lastReject r=1 stage=cooldown .*?)eligible=True' '${1}eligible=False' 'cooldown refusal'
Test-SeatRejection $first '(lastCooldown r=1 .*?)wait=[\d.,]+' '${1}wait=0' 'ghost cooldown'
Test-SeatRejection $first '(lastCooldown r=1 .*?)cooldown=10' '${1}cooldown=30' 'ghost cooldown'
Test-SeatRejection $first '(lastReady r=1 stage=retry .*?)wait=0' '${1}wait=1' 'ready to retry'
Test-SeatRejection $first '(lastKey r=1 stage=retry .*?)count=3' '${1}count=2' 'reader F'
Test-SeatRejection host '(lastRequest r=1 stage=retry .*?)bytes=\d+' '${1}bytes=0' 'retry request'
Test-SeatRejection host '(lastRoll r=1 ghost=)\d+( chance=5 ticket=4)' '${1}900077${2}' 'host outcome'
Test-SeatRejection one,two '(lastCard r=1 .*?card=15 .*?)until=[\d.,]+' '${1}until=1' 'Retry before cooldown'
Test-SeatRejection $roles '(lastReject r=1 stage=replay .*?)deals=2' '${1}deals=1' 'spent request'
Test-SeatRejection $roles '(lastDead r=2 old=)(\d+) ghost=\d+' '${1}${2} ghost=${2}' 'Reused second ghost'
Test-SeatRejection $second '(lastDead r=2 .*?)eligible=False' '${1}eligible=True' 'second death'
Test-SeatRejection $second '(lastKey r=2 stage=spent .*?)count=2' '${1}count=1' 'spent F'
Test-SeatRejection $roles '(lastReject r=2 stage=spent .*?)deals=1' '${1}deals=2' 'expired eligibility'
Test-SeatRejection host '(lastEnd r=2 .*?)packets=\d+' '${1}packets=0' 'final snapshot'
Test-SeatRejection $roles 'lastEnd r=2 epoch=\d+' 'lastEnd r=2 epoch=0' 'final snapshot'
Test-SeatRejection $roles '(lastEnd r=2 .*?)uses=3' '${1}uses=2' 'final snapshot'
Test-SeatRejection one 'lastdrawLobby r=2 epoch=0 clear=True' 'lastdrawLobby r=2 epoch=0 clear=False' 'lobby cleanup'
$basis = if ($synthetic) { 'SYNTHETIC samples, no gameplay' } else { 'copies of recorded loopback logs' }
Write-Output "LastDraw checker passed on $basis. Rejected $count mutations in $dir"
