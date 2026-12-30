#Requires -Version 7.0
# Without arguments, synthesize both role orders. With a token, mutate scratch copies of a completed run.
[CmdletBinding(DefaultParameterSetName='Synthetic')]
param(
    [Parameter(ParameterSetName='Replay', Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Replay', Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/TrioPaths.ps1"
$checker = "$PSScriptRoot/Check-PropsEvidence.ps1"
$work = Resolve-TrioDestination "$PSScriptRoot/../../.artifacts/evidence48/props"
$dir = Join-Path $work ([guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $dir -Force
$version = Get-RatLabVersion
$roles = 'host','one','two'

function New-PropsLog([string]$Role, [bool]$Swap) {
    # Non-sequential guest IDs catch confusion between a client's seat and its network ID.
    $clients = @{ host=0; one=8; two=5 }
    $lines = @(
        "boot token=$Token batch=True loopback=127.0.0.1:27841",
        'OK exact plugin set and version','OK v48 wire sizes','OK props request=52 bowl=23',
        'channel=ratlab.advanced.v48 payload=383 frame=379 report=32 cast=40 action=5 aimed=8 tuning=67 sight=29',
        "plugins=$version maps=False MVID=$('a'*32),$('b'*32),$('c'*32),$('d'*32)",
        'profile stage=baseline saveHook=True isolated=True lookups=1/1 blocked=0','OK baseline native profile isolated',
        'voice stage=boot mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False',
        'OK Steam disabled','OK NGO loopback start','OK correct lobby role')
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
                        $lines += "wearRequest r=$r bytes=52 sender=$($clients[$pilot]) actor=$wearer item=$item epoch=$epoch valid=True"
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
            foreach ($i in 0..5) { $lines += "OK visible, separate source mesh and materials for bowl $i" }
            if ($press -eq 1) {
                $lines += 'OK first F used the real bowl and started one cooldown',
                    "BOWL_SIX $sample entered=True real=1 groups=1 meshes=6 interactive=0 casts=1"
            } else {
                $lines += 'OK retry keeps all six original replicas and the covered body',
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
    $lines += 'OK no NGO bindings after disconnect','profile stage=exit saveHook=True isolated=True lookups=3/2 blocked=1',
        'OK exit native profile isolated'
    $lines += "PASS checks=$(@($lines -cmatch '^OK ').Count) props=2 voice=Disabled"
    $time = 0
    foreach ($line in $lines) { "[Trio17] $Role t=$((++$time)).000 $line" }
}

function Invoke-PropsCheck {
    & $checker -Destination $dir -Token $Token | Out-Null
}

$count = 0
function Test-PropsRejection([string]$Role, [string]$Pattern, [string]$Replacement, [string]$Reason) {
    $file = "$dir/$Token-$Role.log"
    $original = [IO.File]::ReadAllText($file)
    $changed = [regex]::new($Pattern).Replace($original,$Replacement,1)
    if ($changed -ceq $original) { throw "No change for $Role $Pattern" }
    [IO.File]::WriteAllText($file,$changed)
    try {
        Invoke-PropsCheck
    } catch {
        if (!$_.Exception.Message.Contains($Reason)) { throw }
        $script:count++
        return
    } finally {
        [IO.File]::WriteAllText($file,$original)
    }
    throw "Accepted altered Props evidence for $Role $Pattern"
}

if ($PSCmdlet.ParameterSetName -eq 'Replay') {
    $source = Resolve-TrioDestination $Destination
    & $checker -Destination $source -Token $Token | Out-Null
    foreach ($file in 'trio.json',"$Token-permit","$Token-host.log","$Token-one.log","$Token-two.log") {
        Copy-Item -LiteralPath "$source/$file" -Destination $dir
    }
} else {
    $Token = 'trio17_' + [guid]::NewGuid().ToString('N')
    @{ scope='RatLab.LocalTrio'; scenario='Props'; pluginVersion=$version; package=(Get-RatLabReleaseName $version)
        sha256=('A'*64); guestChef=$false; maps=$false } | ConvertTo-Json | Set-Content -LiteralPath "$dir/trio.json" -Encoding utf8
    Set-Content -LiteralPath "$dir/$Token-permit" -Value 'plain' -Encoding ascii
    foreach ($swap in $true,$false) {
        foreach ($role in $roles) {
            New-PropsLog $role $swap | Set-Content -LiteralPath "$dir/$Token-$role.log" -Encoding utf8
        }
        Invoke-PropsCheck
        if ($swap) {
            Test-PropsRejection host 'retired sight epoch=43' 'retired sight epoch=42' 'retired sight'
            Test-PropsRejection host 'sender=8 chef=201' 'sender=0 chef=201' 'retired sight'
            Test-PropsRejection host 'rat=202 valid=True' 'rat=201 valid=True' 'retired sight'
            Test-PropsRejection host 'chef=201 rat=202 valid=True' 'chef=201 rat=202 valid=False' 'retired sight'
        } else {
            Test-PropsRejection host 'propsF r=2 actor=203 count=1' 'propsF r=2 actor=201 count=1' 'wear input 2'
            Test-PropsRejection one 'r=2 stage=worn item=402 by=203 owner=0' 'r=2 stage=worn item=402 by=- owner=0' 'item 2-worn'
            Test-PropsRejection host 'props r=2 epoch=43' 'props r=2 epoch=42' 'Invalid epoch'
            Test-PropsRejection host '(OK wearing charges one five-point fee)(?=\r?\n\[Trio17\] host t=[\d.]+ props-item r=2)' (
                "wearRequest r=2 bytes=52 sender=0 actor=203 item=402 epoch=43 valid=True" + [Environment]::NewLine +
                '[Trio17] host t=75.000 $1') 'wear fee 2'
            Test-PropsRejection two 'BOWL_SIX r=2 epoch=43 rat=202 bowl=702' 'BOWL_SIX r=2 epoch=43 rat=202 bowl=402' 'inconsistent real bowl'
        }
    }
}
$first = Get-Content -LiteralPath "$dir/$Token-one.log" -Encoding utf8
$pilot = if ($first -cmatch ' props r=1 .* job=Puppeteer ') { 'one' } else { 'two' }
$partner = if ($pilot -eq 'one') { 'two' } else { 'one' }
Test-PropsRejection host 'loopback=127\.0\.0\.1:27841' 'loopback=wrong' 'loopback boot'
Test-PropsRejection host 'advanced\.v48' 'advanced.v47' 'v48 wire layout'
Test-PropsRejection one 'advanced\.v48' 'advanced.v46' 'v48 wire layout'
Test-PropsRejection two 'payload=383 frame=379' 'payload=405 frame=401' 'v48 wire layout'
Test-PropsRejection two 'tuning=67' 'tuning=72' 'v48 wire layout'
Test-PropsRejection host 'OK props request=52' 'OK props request=48' 'props protocol'
Test-PropsRejection one 'request=52 bowl=23' 'request=52 bowl=22' 'props protocol'
Test-PropsRejection one 'plugins=\d+\.\d+\.\d+ ' 'plugins=0.0.0 ' 'four modules'
Test-PropsRejection two 'MVID=[a-f0-9]{32}' ('MVID=' + ('e'*32)) 'inconsistent module IDs'
Test-PropsRejection two 'profile stage=exit saveHook=True' 'profile stage=exit saveHook=False' 'final isolation'
Test-PropsRejection one 'voice stage=props2 mode=Disabled' 'voice stage=props2 mode=Open' 'silent round 2'
Test-PropsRejection one '( props r=2 .+?job=)Chef' '$1Puppeteer' 'wrong roster 2'
Test-PropsRejection two '( props r=1 .+?chef=)\d+/' '${1}4999999/' 'wrong roster 1'
Test-PropsRejection host '( props r=1 epoch=)\d+' '${1}4294967296' 'Invalid epoch'
Test-PropsRejection $pilot '(propsF r=1 .+?count=)1' '${1}2' 'wear input 1'
Test-PropsRejection $partner '(propsF r=1 .+?count=2 control=)True' '$1False' 'bowl input 1-CLEAR'
Test-PropsRejection host 'wearRequest r=1 bytes=52' 'wearRequest r=1 bytes=48' 'wear request 1'
Test-PropsRejection host '(wearRequest r=1 .+?sender=)\d+' '${1}0' 'wear request 1'
Test-PropsRejection host '(wearRequest r=1 .+?actor=)\d+' '${1}4999999' 'wear request 1'
Test-PropsRejection host '(wearRequest r=1 .+?item=)\d+' '${1}4999999' 'wear request 1'
Test-PropsRejection host '(wearRequest r=1 .+?epoch=)\d+' '${1}0' 'wear request 1'
Test-PropsRejection host '(wearRequest r=1 .+?valid=)True' '$1False' 'wear request 1'
Test-PropsRejection host '(wearRequest r=1 [^\r\n]+)' ('$1' + [Environment]::NewLine + '[Trio17] host t=20.000 $1') 'wear fee 1'
Test-PropsRejection host 'OK wearing charges one five-point fee' 'OK skipped' 'wear fee 1'
Test-PropsRejection one '(props-item r=1 stage=ready item=)\d+' '${1}4999999' 'wrong object or disguise'
Test-PropsRejection two '(props-item r=1 stage=worn .*?by=)\d+' '$1-' 'item 1-worn'
Test-PropsRejection one '(props-item r=1 stage=moving .*?owner=)\d+' '${1}0' 'item 1-moving'
Test-PropsRejection $pilot '(props-item r=1 stage=moving .*?masked=)True' '$1False' 'item 1-moving'
Test-PropsRejection $partner '(props-item r=1 stage=worn .*?third=)True' '$1False' 'item 1-worn'
Test-PropsRejection host '(props-item r=1 stage=moving .*?pair=)\d+/\d+' '${1}0/0' 'wrong object or disguise'
Test-PropsRejection host '(props-item r=2 stage=taken .*?owner=)\d+' '${1}0' 'item 2-taken'
Test-PropsRejection two '(props-item r=2 stage=taken .*?rat=)False' '$1True' 'item 2-taken'
Test-PropsRejection host '(props-item r=2 stage=clear .*?third=)False' '$1True' 'item 2-clear'
Test-PropsRejection two '(props-item r=1 stage=taken .*?pair=)0/0' '${1}1/8' 'wrong object or disguise'
Test-PropsRejection $pilot '(props-item r=1 stage=worn .*?wait=)\S+' '${1}20.001' 'wrong cooldown'
Test-PropsRejection $partner '(props-item r=1 stage=taken .*?boost=)0' '${1}32' 'wrong cooldown'
Test-PropsRejection $pilot '(props-item r=1 stage=taken .*?boost=)\S+' '${1}0' 'wrong cooldown'
Test-PropsRejection $pilot '(props-item r=1 stage=clear .*?boost=)0' '${1}32' 'wrong cooldown'
Test-PropsRejection host 'OK original object and control moving' 'OK skipped' 'object and control 1-moving'
Test-PropsRejection one 'OK bowl phase starts with empty hands' 'OK skipped' 'bowl setup 1'
Test-PropsRejection two '(BOWL_ARM r=1 epoch=)\d+' '${1}0' 'bowl 1-ARM'
Test-PropsRejection one '(BOWL_ARM r=2 .*?rat=)\d+' '${1}4999999' 'bowl 2-ARM'
Test-PropsRejection host '(BOWL_SIX r=1 .*?bowl=)\d+' '${1}4999999' 'inconsistent real bowl'
Test-PropsRejection two '(BOWL_SIX r=2 .*?chef=)\d+' '${1}4999999' 'bowl 2-SIX'
Test-PropsRejection one 'entered=True real=1 groups=0' 'entered=False real=1 groups=0' 'bowl 1-ARM'
Test-PropsRejection two 'real=1 groups=1' 'real=2 groups=1' 'bowl 1-SIX'
Test-PropsRejection host 'groups=1 meshes=6' 'groups=2 meshes=6' 'bowl 1-SIX'
Test-PropsRejection one 'meshes=6 interactive=0' 'meshes=5 interactive=0' 'bowl 1-SIX'
Test-PropsRejection two 'interactive=0 casts=1' 'interactive=1 casts=1' 'bowl 1-SIX'
Test-PropsRejection host 'OK visible, separate source mesh and materials for bowl 5' 'OK skipped' 'replica 5'
Test-PropsRejection one 'OK retry keeps all six original replicas' 'OK skipped' 'retry 1'
Test-PropsRejection host 'cause=Lift meshes=0 casts=1' 'cause=Lift meshes=0 casts=2' 'bowl 1-CLEAR'
Test-PropsRejection two 'cause=Lift meshes=0' 'cause=Timeout meshes=0' 'bowl 1-CLEAR'
Test-PropsRejection one '(BOWL_CLEAR r=1 .*?elapsedMs=)\d+' '${1}3000' 'late lift'
Test-PropsRejection host '(BOWL_SIX r=1 [^\r\n]+)' ('$1' + [Environment]::NewLine + '[Trio17] host t=40.000 $1') 'stock bowl 1-CLEAR'
Test-PropsRejection host 'held=True meshes=0' 'held=True meshes=1' 'bowl 1-GRAB'
Test-PropsRejection two 'empty=True meshes=0' 'empty=False meshes=0' 'bowl 1-END'
Test-PropsRejection host '(propsEnd r=1 .*?requests=)1' '${1}0' 'round 1 counters'
Test-PropsRejection host '(propsEnd r=1 .*?yaw=)2' '${1}1' 'round 1 counters'
Test-PropsRejection two '(propsEnd r=2 .*?casts=)1' '${1}2' 'round 2 counters'
Test-PropsRejection one '(propsEnd r=2 .*?wire=)1' '${1}0' 'round 2 counters'
Test-PropsRejection two '(propsEnd r=1 .*?frames=)\d+' '${1}0' 'round 1 counters'
Test-PropsRejection one '(propsEnd r=2 .*?start=)\S+' '${1}999999.1' 'Different bowl cast start'
Test-PropsRejection host 'propsLobby r=1 epoch=0' 'propsLobby r=1 epoch=1' 'round 1 lobby cleanup'
Test-PropsRejection two 'OK original props and bowls cleared in lobby' 'OK skipped' 'round 1 prop cleanup'
Test-PropsRejection host 'OK trailing packets match retired round' 'OK skipped' 'retired packets 1'
Test-PropsRejection one 'PASS checks=\d+' 'PASS checks=0' 'completion'
Test-PropsRejection two 'PASS checks=' 'FAIL checks=' 'failed'
Invoke-PropsCheck
Write-Output "Props regression passed. Rejected $count altered samples. Evidence in $dir"
