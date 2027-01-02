#Requires -Version 7.0
# Without arguments, synthesize both role orders. With a token, mutate scratch copies of a completed run.
[CmdletBinding(DefaultParameterSetName='Synthetic')]
param(
    [Parameter(ParameterSetName='Replay', Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Replay', Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/SeatSamples.ps1" -Scenario Props
$worn = "message=Press role=$(Get-RatLabRoleKey 'Puppeteer') bytes=$($RatLabWire.Press)"

function New-PropsLog([string]$Role, [bool]$Swap) {
    # Non-sequential guest IDs catch confusion between a client's seat and its network ID.
    $clients = @{ host=0; one=8; two=5 }
    $lines = @(New-SeatHeader)
    foreach ($r in 1,2) {
        $cook = if ($r -eq 1) { 'host' } else { 'one' }
        $pilot = if ($Swap) { 'two' } elseif ($r -eq 1) { 'one' } else { 'host' }
        $partner = $roles.Where({ $_ -notin $cook,$pilot })[0]
        $epoch = 41 + $r
        $job = if ($Role -eq $cook) { 'Chef' } elseif ($Role -eq $pilot) { 'Puppeteer' } else { 'Trickster' }
        $body = @{ host=100*$r+3; one=100*$r+1; two=100*$r+2 }
        $wearer = $body[$pilot]
        $rat = $body[$partner]
        $chef = $body[$cook]
        $lines += 'OK assigned a real Listen, Puppeteer and Trickster'
        $lines += "props r=$r epoch=$epoch local=$($clients[$Role]) job=$job actor=$($body[$Role]) " +
            "chef=$chef/$($clients[$cook]) puppeteer=$wearer/$($clients[$pilot]) partner=$rat/$($clients[$partner])"
        $lines += "voice stage=props$r mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False"
        $lines += 'OK three peers agree on assignments and builds','OK fresh props session with no stale shells'
        $item = 400 + $r
        foreach ($stage in 'ready','worn','moving','taken','clear') {
            if ($stage -eq 'worn') {
                if ($Role -eq $pilot) { $lines += "propsF r=$r actor=$wearer count=1 control=True" }
                if ($Role -eq 'host') {
                    if ($pilot -ne 'host') {
                        $lines += "wearRequest r=$r $worn sender=$($clients[$pilot]) item=$item epoch=$epoch valid=True"
                    }
                    $lines += 'OK wearing charges one five-point fee'
                }
            }
            $wait = $boost = 0
            if ($Role -eq $pilot) {
                $wait = @{ ready=0; worn=20; moving=19; taken=18; clear=16 }[$stage]
                if ($stage -eq 'taken') {
                    $lines += 'OK escape starts at the handoff'
                    $boost = '25.75'
                }
            }
            $holder = switch ($stage) {
                'worn'   { "by=$wearer owner=$($clients[$pilot]) rat=False pair=$wearer/$item masked=True third=True" }
                'moving' { "by=$wearer owner=$($clients[$pilot]) rat=False pair=$wearer/$item masked=True third=True" }
                'taken'  { "by=$chef owner=$($clients[$cook]) rat=False pair=0/0 masked=False third=False" }
                default  { 'by=- owner=0 rat=False pair=0/0 masked=False third=False' }
            }
            $lines += "props-item r=$r stage=$stage item=$item $holder wait=$wait.000 boost=$boost"
            $lines += "OK original object and control $stage","OK only the wearer spends cooldown or escapes $stage"
        }

        $bowl = 700 + $r
        $sample = "r=$r epoch=$epoch rat=$rat bowl=$bowl chef=$chef"
        $lines += 'OK bowl phase starts with empty hands and no previous doubles',
            'OK only the real bowl covers the original body before F',"BOWL_ARM $sample entered=True real=1 groups=0 casts=0"
        foreach ($press in 1,2) {
            if ($Role -eq $partner) { $lines += "propsF r=$r actor=$rat count=$press control=True" }
            $lines += 'OK one native occupied bowl, same real rat and original set of containers',
                'OK one local bowl effect without pickups, colliders, players or network identities'
            foreach ($i in 0..4) {
                $lines += "OK visible, separate source mesh and materials for bowl $i",
                    "OK grounded hexagon anchor, alternating scale and rendered chord for bowl $i"
            }
            if ($press -eq 1) {
                $lines += 'OK first F used the real bowl and started one cooldown',
                    "BOWL_SIX $sample entered=True real=1 groups=1 meshes=5 interactive=0 casts=1"
            } else {
                $lines += 'OK retry keeps all five original replicas and the covered body',
                    'OK lift clears the effect before natural expiry without catching the rat',
                    "BOWL_CLEAR $sample entered=False cause=Lift meshes=0 casts=1 elapsedMs=$(600 + $clients[$Role])"
            }
        }
        $lines += 'OK only the original trickster was caught',"BOWL_GRAB $sample held=True meshes=0 casts=1",
            'OK bowl phase leaves three free players and no copies',"BOWL_END $sample empty=True meshes=0 casts=1",
            'OK one original transfer and a single bowl cast'
        $frames = if ($Role -eq 'host') { 0 } else { 155 }
        $presses = if ($Role -eq $pilot) { 1 } elseif ($Role -eq $partner) { 2 } else { 0 }
        $request = [int]($Role -eq 'host' -and $pilot -ne 'host')
        $yaw = if ($Role -eq 'host' -and $partner -ne 'host') { 2 } else { 0 }
        $lines += "propsEnd r=$r epoch=$epoch frames=$frames taunts=$presses requests=$request yaw=$yaw " +
            "casts=1 wire=$([int]($Role -ne 'host')) bowl=$bowl start=$($r*40).125 clear=True"
        if ($Role -eq 'host' -and $r -eq 2 -and $Swap) {
            foreach ($mouse in $wearer,$rat) {
                $lines += "retired sight epoch=$epoch sender=$($clients[$cook]) chef=$chef rat=$mouse valid=True"
            }
        }
        $lines += 'OK lobby retires match','OK original props and bowls cleared in lobby',
            'OK trailing packets match retired round',"propsLobby r=$r epoch=0 clear=True"
    }
    Complete-SeatSample $Role $lines 2
}

if ($synthetic) {
    foreach ($swap in $true,$false) {
        foreach ($role in $roles) {
            New-PropsLog $role $swap | Set-Content -LiteralPath "$dir/$Token-$role.log" -Encoding utf8
        }
        Invoke-SeatCheck
        if ($swap) {
            Test-SeatRejection host 'retired sight epoch=43' 'retired sight epoch=42' 'retired sight'
            Test-SeatRejection host 'sender=8 chef=201' 'sender=0 chef=201' 'retired sight'
            Test-SeatRejection host 'rat=202 valid=True' 'rat=201 valid=True' 'retired sight'
            Test-SeatRejection host 'chef=201 rat=202 valid=True' 'chef=201 rat=202 valid=False' 'retired sight'
        } else {
            Test-SeatRejection host 'propsF r=2 actor=203 count=1' 'propsF r=2 actor=201 count=1' 'wear input 2'
            Test-SeatRejection one 'r=2 stage=worn item=402 by=203 owner=0' 'r=2 stage=worn item=402 by=- owner=0' 'item 2-worn'
            Test-SeatRejection host 'props r=2 epoch=43' 'props r=2 epoch=42' 'Invalid epoch'
            Test-SeatRejection host '(OK wearing charges one five-point fee)(?=\r?\n\[Trio17\] host t=[\d.]+ props-item r=2)' (
                "wearRequest r=2 $worn sender=0 item=402 epoch=43 valid=True" + [Environment]::NewLine +
                '[Trio17] host t=75.000 $1') 'wear fee 2'
            Test-SeatRejection two 'BOWL_SIX r=2 epoch=43 rat=202 bowl=702' 'BOWL_SIX r=2 epoch=43 rat=202 bowl=402' 'inconsistent real bowl'
        }
    }
}
$first = Get-Content -LiteralPath "$dir/$Token-one.log" -Encoding utf8
$pilot = if ($first -cmatch ' props r=1 .* job=Puppeteer ') { 'one' } else { 'two' }
$partner = if ($pilot -eq 'one') { 'two' } else { 'one' }
Test-SeatWire
Test-SeatRejection host $channelPattern 'advanced.v47' 'Advanced wire layout'
Test-SeatRejection one $channelPattern 'advanced.v46' 'Advanced wire layout'
Test-SeatRejection one 'OK props bowl=23' 'OK props bowl=22' 'props protocol'
Test-SeatRejection one 'plugins=\d+\.\d+\.\d+ ' 'plugins=0.0.0 ' 'four modules'
Test-SeatRejection two 'MVID=[a-f0-9]{32}' ('MVID=' + ('e'*32)) 'inconsistent module IDs'
Test-SeatRejection two 'profile stage=exit saveHook=True' 'profile stage=exit saveHook=False' 'final isolation'
Test-SeatRejection one 'voice stage=props2 mode=Disabled' 'voice stage=props2 mode=Open' 'silent round 2'
Test-SeatRejection one '( props r=2 .+?job=)Chef' '$1Puppeteer' 'wrong roster 2'
Test-SeatRejection two '( props r=1 .+?chef=)\d+/' '${1}4999999/' 'wrong roster 1'
Test-SeatRejection host '( props r=1 epoch=)\d+' '${1}4294967296' 'Invalid epoch'
Test-SeatRejection $pilot '(propsF r=1 .+?count=)1' '${1}2' 'wear input 1'
Test-SeatRejection $partner '(propsF r=1 .+?count=2 control=)True' '$1False' 'bowl input 1-CLEAR'
Test-SeatRejection host 'wearRequest r=1 message=Press' 'wearRequest r=1 message=Send' 'wear request 1'
Test-SeatRejection host '(wearRequest r=1 .+?role=)\w+' ('${1}' + (Get-RatLabRoleKey 'Tarot')) 'wear request 1'
Test-SeatRejection host '(wearRequest r=1 .+?bytes=)\d+' '${1}1' 'wear request 1'
Test-SeatRejection host '(wearRequest r=1 .+?sender=)\d+' '${1}0' 'wear request 1'
Test-SeatRejection host '(wearRequest r=1 .+?item=)\d+' '${1}4999999' 'wear request 1'
Test-SeatRejection host '(wearRequest r=1 .+?epoch=)\d+' '${1}0' 'wear request 1'
Test-SeatRejection host '(wearRequest r=1 .+?valid=)True' '$1False' 'wear request 1'
Test-SeatRejection host '(wearRequest r=1 [^\r\n]+)' ('$1' + [Environment]::NewLine + '[Trio17] host t=20.000 $1') 'wear fee 1'
Test-SeatRejection host 'OK wearing charges one five-point fee' 'OK skipped' 'wear fee 1'
Test-SeatRejection one '(props-item r=1 stage=ready item=)\d+' '${1}4999999' 'wrong object or disguise'
Test-SeatRejection two '(props-item r=1 stage=worn .*?by=)\d+' '$1-' 'item 1-worn'
Test-SeatRejection one '(props-item r=1 stage=moving .*?owner=)\d+' '${1}0' 'item 1-moving'
Test-SeatRejection $pilot '(props-item r=1 stage=moving .*?masked=)True' '$1False' 'item 1-moving'
Test-SeatRejection $partner '(props-item r=1 stage=worn .*?third=)True' '$1False' 'item 1-worn'
Test-SeatRejection host '(props-item r=1 stage=moving .*?pair=)\d+/\d+' '${1}0/0' 'wrong object or disguise'
Test-SeatRejection host '(props-item r=2 stage=taken .*?owner=)\d+' '${1}0' 'item 2-taken'
Test-SeatRejection two '(props-item r=2 stage=taken .*?rat=)False' '$1True' 'item 2-taken'
Test-SeatRejection host '(props-item r=2 stage=clear .*?third=)False' '$1True' 'item 2-clear'
Test-SeatRejection two '(props-item r=1 stage=taken .*?pair=)0/0' '${1}1/8' 'wrong object or disguise'
Test-SeatRejection $pilot '(props-item r=1 stage=worn .*?wait=)\S+' '${1}20.001' 'wrong cooldown'
Test-SeatRejection $partner '(props-item r=1 stage=taken .*?boost=)0' '${1}32' 'wrong cooldown'
Test-SeatRejection $pilot '(props-item r=1 stage=taken .*?boost=)\S+' '${1}0' 'wrong cooldown'
Test-SeatRejection $pilot '(props-item r=1 stage=clear .*?boost=)0' '${1}32' 'wrong cooldown'
Test-SeatRejection host 'OK original object and control moving' 'OK skipped' 'object and control 1-moving'
Test-SeatRejection one 'OK bowl phase starts with empty hands' 'OK skipped' 'bowl setup 1'
Test-SeatRejection two '(BOWL_ARM r=1 epoch=)\d+' '${1}0' 'bowl 1-ARM'
Test-SeatRejection one '(BOWL_ARM r=2 .*?rat=)\d+' '${1}4999999' 'bowl 2-ARM'
Test-SeatRejection host '(BOWL_SIX r=1 .*?bowl=)\d+' '${1}4999999' 'inconsistent real bowl'
Test-SeatRejection two '(BOWL_SIX r=2 .*?chef=)\d+' '${1}4999999' 'bowl 2-SIX'
Test-SeatRejection one 'entered=True real=1 groups=0' 'entered=False real=1 groups=0' 'bowl 1-ARM'
Test-SeatRejection two 'real=1 groups=1' 'real=2 groups=1' 'bowl 1-SIX'
Test-SeatRejection host 'groups=1 meshes=5' 'groups=2 meshes=5' 'bowl 1-SIX'
Test-SeatRejection one 'meshes=5 interactive=0' 'meshes=4 interactive=0' 'bowl 1-SIX'
Test-SeatRejection $roles 'meshes=5 interactive=0' 'meshes=6 interactive=0' 'bowl 1-SIX'
Test-SeatRejection two 'interactive=0 casts=1' 'interactive=1 casts=1' 'bowl 1-SIX'
Test-SeatRejection host 'OK visible, separate source mesh and materials for bowl 4' 'OK skipped' 'replica 4'
Test-SeatRejection two 'OK grounded hexagon anchor, alternating scale and rendered chord for bowl 4' 'OK skipped' 'geometry 4'
Test-SeatRejection one 'OK retry keeps all five original replicas' 'OK skipped' 'retry 1'
Test-SeatRejection host 'cause=Lift meshes=0 casts=1' 'cause=Lift meshes=0 casts=2' 'bowl 1-CLEAR'
Test-SeatRejection two 'cause=Lift meshes=0' 'cause=Timeout meshes=0' 'bowl 1-CLEAR'
Test-SeatRejection one '(BOWL_CLEAR r=1 .*?elapsedMs=)\d+' '${1}3000' 'late lift'
Test-SeatRejection host '(BOWL_SIX r=1 [^\r\n]+)' ('$1' + [Environment]::NewLine + '[Trio17] host t=40.000 $1') 'stock bowl 1-CLEAR'
Test-SeatRejection host 'held=True meshes=0' 'held=True meshes=1' 'bowl 1-GRAB'
Test-SeatRejection two 'empty=True meshes=0' 'empty=False meshes=0' 'bowl 1-END'
Test-SeatRejection host '(propsEnd r=1 .*?requests=)1' '${1}0' 'round 1 counters'
Test-SeatRejection host '(propsEnd r=1 .*?yaw=)2' '${1}1' 'round 1 counters'
Test-SeatRejection two '(propsEnd r=2 .*?casts=)1' '${1}2' 'round 2 counters'
Test-SeatRejection one '(propsEnd r=2 .*?wire=)1' '${1}0' 'round 2 counters'
Test-SeatRejection two '(propsEnd r=1 .*?frames=)\d+' '${1}0' 'round 1 counters'
Test-SeatRejection one '(propsEnd r=2 .*?start=)\S+' '${1}999999.1' 'Different bowl cast start'
Test-SeatRejection host 'propsLobby r=1 epoch=0' 'propsLobby r=1 epoch=1' 'round 1 lobby cleanup'
Test-SeatRejection two 'OK original props and bowls cleared in lobby' 'OK skipped' 'round 1 prop cleanup'
Test-SeatRejection host 'OK trailing packets match retired round' 'OK skipped' 'retired packets 1'
Invoke-SeatCheck
Write-Output "Props regression passed. Rejected $count altered samples. Evidence in $dir"
