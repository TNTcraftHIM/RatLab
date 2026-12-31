#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Synthetic')]
param(
    [Parameter(ParameterSetName='Replay', Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Replay', Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/SeatSamples.ps1" -Scenario Angel

function New-AngelLog([string]$Role, [string]$First, [string]$Second, [string]$NewBody) {
    $clients = @{ host=0; one=8; two=5 }
    $lines = @(New-SeatHeader)
    foreach ($r in 1,2) {
        $secondRound = $r -eq 2
        $cook = if ($secondRound) { 'one' } else { 'host' }
        $pilot = if ($secondRound) { $Second } else { $First }
        $partner = $roles.Where({ $_ -ne $cook -and $_ -ne $pilot })[0]
        $job = if ($Role -eq $cook) { 'Chef' } elseif ($Role -eq $pilot) { 'Tarot' } else { 'None' }
        $actor = @{ host=101; one=102; two=103 }
        $epoch,$chef,$caster,$old,$owner = (2700+$r),$actor[$cook],$actor[$pilot],$actor[$partner],$clients[$partner]
        $ghost,$body,$card = if ($secondRound) { '231',$NewBody,15 } else { '-',$old,1 }
        $linked = if ($secondRound) { $body } else { '0' }
        $altar = if ($secondRound) { '342' } else { '0' }
        $mm = 80 + 20 * $clients[$Role]
        $lines += 'OK assigned a real Listen, Tarot and ordinary partner'
        $lines += "angel r=$r epoch=$epoch local=$($clients[$Role]) job=$job actor=$($actor[$Role]) " +
            "chef=$chef/$($clients[$cook]) tarot=$caster/$($clients[$pilot]) partner=$old/$owner"
        $lines += "voice stage=angel$r mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False"
        $lines += 'OK three peers agree on assignments and builds'
        $stars = if ($First -ceq 'one') { 4 } else { 3 }
        $lines += "angelStart r=$r altar=$altar uses=3 stars=$stars clean=True"
        if ($secondRound) {
            if ($Role -eq $partner) { $lines += 'OK ghost has native owner controls' }
            $lines += 'OK ghost retains native ownership'
            $lines += "angelGhost r=2 old=$old ghost=$ghost owner=$owner parked=999 splitMm=1450 altarMm=2000 movedMm=$mm control=True"
        }
        if ($Role -eq $pilot) {
            $lines += "angelAim r=$r actor=$caster target=$caster empty=True"
        }
        $lines += 'OK same pre-draw original scores on all peers'
        if ($Role -eq $pilot) { $lines += "angelF r=$r actor=$caster count=1 control=True" }
        if ($Role -eq 'host') {
            if (!$secondRound) {
                $retry = if ($First -eq 'one') { 6 } else { 11 }
                $lines += "angelRedraw r=1 ticket=$retry excluded=32896 before=0.980000 after=1.000000 mateBefore=0.976500 mateAfter=0.976500"
            }
            $lines += "angelDraw r=$r ticket=$(7+$r) caster=$caster target=$caster card=$card reveal=$card sent=2 revived=$([int]$secondRound) partner=$linked picks=$(3-$r)"
        }
        $gap = if ($secondRound) { $mm } else { 0 }
        $lines += "angelLife r=$r owner=$owner old=$old ghost=$ghost body=$body actor=$owner live=1 corpse=$secondRound gone=True errorMm=$gap"
        if ($Role -eq $cook) {
            $lines += "angelCard r=$r actor=$chef seen=0 wire=0 card=0 reveal=0 until=0 face=0 flashed=False view=none partner=0"
        } else {
            $current = if ($Role -eq $partner) { $body } else { $caster }
            $title = if ($secondRound) { '天使' } else { '太阳' }
            $effect = if ($secondRound) { '复活了' } else { '饱食度回满了' }
            $shown = if ($secondRound) { $partner } else { $pilot }
            $heading = if ($Role -eq $shown) { '你' } else { $shown }
            $by = if (!$secondRound) { '-' } elseif ($Role -eq $pilot) { '由你抽的' } else { "由 $pilot 抽的" }
            $lines += "angelCanvas r=$r viewer=$current caster=$caster target=$caster revived=$linked " +
                "heading=$heading title=$title effect=$effect by=$by vertices=96"
            $lines += "angelCard r=$r actor=$current seen=1 wire=$([int]($Role -ne 'host')) card=$card reveal=$card " +
                "until=$r.875 face=$card flashed=False view=rat partner=$linked"
        }
        if ($Role -eq $partner) { $lines += 'OK mouse has native owner controls' }
        $lines += 'OK mouse retains native ownership'
        $lines += "angelMove r=$r body=$body owner=$owner movedMm=$mm input=$($Role -eq $partner)"
        $lines += 'OK angel score and altar unchanged'
        $lines += "angelEnd r=$r epoch=$epoch frames=$([int]($Role -ne 'host')*77) taunts=$([int]($Role -eq $pilot)) " +
            "requests=$([int]($Role -eq 'host' -and $pilot -ne 'host')) altar=$altar uses=3 stars=$stars scores=True clear=True"
        if ($secondRound -and $Role -ceq 'host' -and $First -ceq 'two') {
            $lines += "retired sight epoch=$epoch sender=8 chef=$chef rat=$body valid=True"
        }
        $lines += 'OK lobby retires match','OK angel state retired in lobby',"angelLobby r=$r epoch=0 clear=True"
    }
    Complete-SeatSample $Role $lines 2
}

# Each role can be a guest or the local host in round two. Include a legitimate zero body ID.
if ($synthetic) {
    foreach ($first in 'one','two') {
        foreach ($second in 'host','two') {
            foreach ($newBody in '0','243') {
                foreach ($role in $roles) {
                    New-AngelLog $role $first $second $newBody | Set-Content -LiteralPath "$dir/$Token-$role.log" -Encoding utf8
                }
                $message = & $checker -Destination $dir -Token $Token -WarningAction Stop
                if ($message -cne "Angel evidence complete for $Token") { throw 'Expected complete display evidence' }
            }
        }
    }
}

function Get-AngelSeat([int]$Round, [string]$Job) {
    foreach ($role in $roles) {
        if (Select-String -Quiet -LiteralPath "$dir/$Token-$role.log" -CaseSensitive -Pattern " angel r=$Round .* job=$Job ") {
            return $role
        }
    }
    throw "Missing $Job seat $Round"
}
Test-SeatWire
$revived = Get-AngelSeat 2 None
$reader = Get-AngelSeat 2 Tarot
Test-SeatRejection host 'angelRedraw r=1 ' 'missingRedraw r=1 ' 'weighted Sun redraw'
Test-SeatRejection host 'angelRedraw r=1 ticket=\d+' 'angelRedraw r=1 ticket=5' 'weighted Sun redraw'
Test-SeatRejection host 'angelRedraw r=1 ticket=\d+' 'angelRedraw r=1 ticket=12' 'weighted Sun redraw'
Test-SeatRejection host 'excluded=32896' 'excluded=32768' 'weighted Sun redraw'
Test-SeatRejection host 'excluded=32896' 'excluded=128' 'weighted Sun redraw'
Test-SeatRejection host '(angelRedraw r=1 .*?before=)\S+' '${1}1.000000' 'Wrong Sun fullness change'
Test-SeatRejection host '(angelRedraw r=1 .*?after=)\S+' '${1}0.950000' 'Wrong Sun fullness change'
Test-SeatRejection host '(angelRedraw r=1 .*?mateAfter=)\S+' '${1}1.100000' 'Wrong Sun fullness change'
Test-SeatRejection host '(angelDraw r=1 ticket=)[89]' '${1}12' 'Angel draw 1'
Test-SeatRejection host '(angelDraw r=1 .*?card=)1 reveal=1 ' '${1}7 reveal=15 ' 'Angel draw 1'
Test-SeatRejection one '(angelCard r=1 .*?card=)1 reveal=1 ' '${1}7 reveal=15 ' 'mouse result 1'
Test-SeatRejection host '(angelDraw r=2 .*?reveal=)15' '${1}1' 'Angel draw 2'
Test-SeatRejection $roles '( angel r=1 epoch=)\d+' '${1}0' 'round 1 identity'
Test-SeatRejection host 'voice stage=angel1 mode=Disabled' 'voice stage=angel1 mode=Open' 'silent round'
Test-SeatRejection $roles '(angelStart r=1 altar=)\d+' '${1}18446744073709551616' 'UInt64'
foreach ($r in 1,2) {
    $cook = Get-AngelSeat $r Chef
    $caster = Get-AngelSeat $r Tarot
    $mate = Get-AngelSeat $r None
    $flip = [int]($r -eq 1)
    foreach ($role in $roles) {
        Test-SeatRejection $role "(angelStart r=$r .*?uses=)3" '${1}2' "initial snapshot $r"
        Test-SeatRejection $role "(angelEnd r=$r .*?scores=)True" '${1}False' "final snapshot $r"
        Test-SeatRejection $role "(angelEnd r=$r .*?clear=)True" '${1}False' "final snapshot $r"
        Test-SeatRejection $role "(angelEnd r=$r .*?uses=)3" '${1}2' "final snapshot $r"
        Test-SeatRejection $role "(angelEnd r=$r .*?stars=)\d+" '${1}0' "final snapshot $r"
        Test-SeatRejection $role "(angelMove r=$r .*?movedMm=)\d+" '${1}79' "unconfirmed movement $r"
        Test-SeatRejection $role "(angelLife r=$r .*?live=)1" '${1}2' "control and custody $r"
        Test-SeatRejection $role "(angelLobby r=$r epoch=)0" '${1}5' "clean lobby $r"
    }
    Test-SeatRejection $roles "(angelStart r=$r .*?clean=)True" '${1}False' "initial snapshot $r"
    Test-SeatRejection $roles "(angelStart r=$r .*?stars=)\d+" '${1}0' "initial snapshot $r"
    Test-SeatRejection one "(angelStart r=$r .*?stars=)\d+" '${1}9999' "Different initial rating $r"
    Test-SeatRejection $roles "(angelEnd r=$r .*?stars=)\d+" '${1}9999' "final snapshot $r"
    Test-SeatRejection $roles "(angelEnd r=$r .*?altar=)\d+" '${1}987654321' "final snapshot $r"
    Test-SeatRejection $roles "(angelEnd r=$r epoch=)\d+" '${1}0' "final snapshot $r"
    Test-SeatRejection $caster "(angelEnd r=$r .*?taunts=)1" '${1}2' "final snapshot $r"
    Test-SeatRejection $mate "(angelEnd r=$r .*?taunts=)0" '${1}1' "final snapshot $r"
    Test-SeatRejection host "(angelEnd r=$r .*?requests=)[01]" ('${1}' + [int]($caster -eq 'host')) "final snapshot $r"
    Test-SeatRejection $mate "(angelStart r=$r altar=)\d+" '${1}987654321' "Different altar $r"
    Test-SeatRejection $caster "(angelAim r=$r .*?target=)\d+" '${1}987654321' "self aim $r"
    Test-SeatRejection $caster "(angelF r=$r .*?control=)True" '${1}False' "caster F $r"
    Test-SeatRejection host "(angelDraw r=$r ticket=)[89]" '${1}4' "Angel draw $r"
    Test-SeatRejection host "(angelDraw r=$r .*?picks=)\d+" ('${1}' + $r) "Angel draw $r"
    Test-SeatRejection host "(angelDraw r=$r .*?sent=)2" '${1}3' "Angel draw $r"
    Test-SeatRejection host "(angelDraw r=$r .*?target=)\d+" '${1}987654321' "Angel draw $r"
    Test-SeatRejection host "(angelDraw r=$r .*?card=)\d+" ('${1}' + $(if ($r -eq 1) {'15'} else {'7'})) "Angel draw $r"
    Test-SeatRejection host "(angelDraw r=$r .*?revived=)[01]" ('${1}' + $flip) "Angel draw $r"
    Test-SeatRejection host "(angelDraw r=$r .*?partner=)\d+" '${1}987654321' "Wrong Angel partner $r"
    Test-SeatRejection $cook "(angelCard r=$r .*?partner=)0" '${1}987654321' "chef privacy $r"
    Test-SeatRejection $cook "(angelCard r=$r )" "angelCanvas r=$r " "chef privacy $r"
    Test-SeatRejection $cook "(angelCard r=$r .*?seen=)0" '${1}1' "chef privacy $r"
    Test-SeatRejection $cook "(angelCard r=$r .*?wire=)0" '${1}1' "chef privacy $r"
    Test-SeatRejection $cook "(angelCard r=$r .*?face=)0" '${1}15' "chef privacy $r"
    Test-SeatRejection $cook "(angelCard r=$r .*?flashed=)False" '${1}True' "chef privacy $r"
    Test-SeatRejection $roles "(angelLife r=$r .*?owner=)\d+" '${1}987654321' "control and custody $r"
    Test-SeatRejection $roles "(angelLife r=$r .*?actor=)\d+" '${1}987654321' "control and custody $r"
    Test-SeatRejection $mate "(angelMove r=$r .*?input=)True" '${1}False' "owner input $r"
    Test-SeatRejection $caster "(angelMove r=$r .*?input=)False" '${1}True' "owner input $r"
    foreach ($mouse in $mate,$caster) {
        Test-SeatRejection $mouse "(angelCanvas r=$r .*?viewer=)\d+" '${1}987654321' "named Angel canvas $r"
        Test-SeatRejection $mouse "(angelCanvas r=$r .*?caster=)\d+" '${1}987654321' "named Angel canvas $r"
        Test-SeatRejection $mouse "(angelCanvas r=$r .*?target=)\d+" '${1}987654321' "named Angel canvas $r"
        Test-SeatRejection $mouse "(angelCanvas r=$r .*?revived=)\d+" '${1}987654321' "named Angel canvas $r"
        Test-SeatRejection $mouse "(angelCanvas r=$r .*?heading=)\S+" '${1}塔罗师翻牌' "named Angel canvas $r"
        Test-SeatRejection $mouse "(angelCanvas r=$r .*?title=)\S+" '${1}愚者' "named Angel canvas $r"
        Test-SeatRejection $mouse "(angelCanvas r=$r .*?effect=)\S+" '${1}随机复活一名已死队友' "named Angel canvas $r"
        Test-SeatRejection $mouse "(angelCanvas r=$r .*?vertices=)\d+" '${1}3' "incomplete card mesh $r"
        Test-SeatRejection $mouse "(angelCard r=$r .*?partner=)\d+" '${1}987654321' "mouse result $r"
        Test-SeatRejection $mouse "(angelCard r=$r .*?face=)\d+" '${1}0' "mouse result $r"
        Test-SeatRejection $mouse "(angelCard r=$r .*?view=)rat" '${1}ghost' "mouse result $r"
        Test-SeatRejection $mouse "(angelCard r=$r .*?view=)rat" '${1}none' "mouse result $r"
        Test-SeatRejection $mouse "(angelCard r=$r .*?reveal=)\d+" '${1}9' "mouse result $r"
        Test-SeatRejection $mouse "(angelCard r=$r .*?flashed=)False" '${1}True' "mouse result $r"
        Test-SeatRejection $mouse "(angelCard r=$r .*?until=)\S+" '${1}0.000001' "Wrong card deadline $r"
        Test-SeatRejection $mouse "(angelCard r=$r .*?seen=)1" '${1}0' "mouse result $r"
        Test-SeatRejection $mouse "(angelCard r=$r .*?until=)\S+" '${1}0' "Wrong card deadline $r"
        Test-SeatRejection $mouse "(angelCard r=$r .*?wire=)[01]" ('${1}' + [int]($mouse -eq 'host')) "mouse result $r"
    }
}
Test-SeatRejection $roles '(angelLife r=1 .*?body=)\d+' '${1}987654321' 'wrong body or landing 1'
Test-SeatRejection $roles '(angelLife r=1 .*?corpse=)False' '${1}True' 'control and custody 1'
Test-SeatRejection $roles '(angelGhost r=2 old=)(\d+)( ghost=)\d+' '${1}${2}${3}${2}' 'Reused ghost object'
Test-SeatRejection $roles '(angelLife r=2 .*?old=)(\d+)( ghost=\d+ body=)\d+' '${1}${2}${3}${2}' 'Reused new rat object'
Test-SeatRejection $roles '(angelLife r=2 .*?ghost=)(\d+)( body=)\d+' '${1}${2}${3}${2}' 'Reused new rat object'
Test-SeatRejection $roles '(angelLife r=2 .*?corpse=)True' '${1}False' 'control and custody 2'
Test-SeatRejection $roles '(angelLife r=2 .*?gone=)True' '${1}False' 'control and custody 2'
Test-SeatRejection $roles '(angelGhost r=2 .*?parked=)999' '${1}0' 'controlled death ghost'
Test-SeatRejection $roles '(angelGhost r=2 .*?control=)True' '${1}False' 'controlled death ghost'
foreach ($key in 'splitMm','altarMm','movedMm') {
    $limit = if ($key -ceq 'movedMm') { '79' } else { '999' }
    Test-SeatRejection $roles "(angelGhost r=2 .*?$key=)\d+" ('${1}' + $limit) 'wrong ghost or position'
}
Test-SeatRejection one '(angelGhost r=2 .*?ghost=)\d+' '${1}987654321' 'wrong ghost or position'
Test-SeatRejection one '(angelLife r=2 .*?body=)\d+' '${1}987654321' 'wrong body or landing 2'
Test-SeatRejection $roles '(angelLife r=2 .*?errorMm=)\d+' '${1}301' 'wrong body or landing 2'
Test-SeatRejection $revived '(angelCard r=2 actor=)\d+' '${1}987654321' 'mouse result 2'
# Neither an owner ID, the old corpse, the original ghost nor the previous protocol's zero is the new body.
$life = Select-String -LiteralPath "$dir/$Token-host.log" -Pattern ' angelLife r=2 owner=(\d+) old=(\d+) ghost=(\d+) body=(\d+) '
$ids = $life.Matches[0].Groups
foreach ($wrong in (@($ids[1].Value,$ids[2].Value,$ids[3].Value,'0') | Select-Object -Unique)) {
    if ($wrong -ceq $ids[4].Value) { continue }
    foreach ($row in 'angelDraw','angelCanvas','angelCard') {
        $field = if ($row -ceq 'angelCanvas') { 'revived' } else { 'partner' }
        $why = switch ($row) {
            angelDraw { 'Wrong Angel partner 2' }
            angelCanvas { 'named Angel canvas 2' }
            angelCard { 'mouse result 2' }
        }
        $participants = if ($row -ceq 'angelDraw') { 'host' } else { $reader,$revived }
        Test-SeatRejection $participants "($row r=2 .*?$field=)\d+" ('${1}' + $wrong) $why
    }
}
Test-SeatRejection $revived 'angelCanvas r=2 ' 'missingCanvas r=2 ' 'named Angel canvas 2'
Test-SeatRejection $revived '(angelCard r=2 .*?face=)15 flashed=False view=rat' '${1}0 flashed=False view=none' 'mouse result 2'
Test-SeatRejection $reader,$revived '(angelCanvas r=2 .*?heading=)\S+' ('${1}' + $reader) 'named Angel canvas 2'
Test-SeatRejection $reader,$revived '(angelCanvas r=2 .*? by=).+? vertices=' ('${1}由 ' + $revived + ' 抽的 vertices=') 'named Angel canvas 2'
Test-SeatRejection host '(angelDraw r=2 .*?caster=)(\d+)( .*?partner=)\d+' '${1}${2}${3}${2}' 'Wrong Angel partner 2'
Test-SeatRejection host 'OK angel score and altar unchanged' 'OK unchecked' 'score check 1'
Test-SeatRejection $roles 'OK same pre-draw original scores on all peers' 'OK skipped' 'pre-draw snapshot 1'
Test-SeatRejection $revived 'OK ghost has native owner controls' 'OK skipped' 'ghost owner controls'
Test-SeatRejection $roles 'OK ghost retains native ownership' 'OK skipped' 'replicated ghost movement'
Test-SeatRejection (Get-AngelSeat 1 None) 'OK mouse has native owner controls' 'OK skipped' 'mouse owner controls 1'
Test-SeatRejection $roles 'OK mouse retains native ownership' 'OK skipped' 'replicated mouse movement 1'
Test-SeatRejection one 'OK angel state retired in lobby' 'OK skipped' 'view teardown 1'
Test-SeatRejection $roles '(angelLife r=2 [^\r\n]+)' 'ritual step=normal stage=after uses=2' 'control and custody 2'
Test-SeatRejection $roles '(angelEnd r=2 .*?scores=)True' '${1}False' 'final snapshot 2'
Test-SeatRejection host '(angelEnd r=2 [^\r\n]+)' ('${1}' + [Environment]::NewLine + '[Trio17] host t=85.000 retired sight epoch=1 sender=0 chef=0 rat=0 valid=True') 'retired sight'
Test-SeatRejection host '(angelDraw r=1 [^\r\n]+)' ('${1}' + [Environment]::NewLine + '[Trio17] host t=85.000 angelDraw r=1 duplicate') 'control and custody 1'
Test-SeatRejection two '(angelEnd r=2 [^\r\n]+)' ('${1}' + [Environment]::NewLine + '[Trio17] two t=85.000 angelCard r=2 late') 'lobby 2'
Invoke-SeatCheck
Write-Output "Angel evidence regression passed. Rejected $count altered samples. Evidence in $dir"
