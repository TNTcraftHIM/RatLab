#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Synthetic')]
param(
    [Parameter(ParameterSetName='Replay', Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Replay', Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/SeatSamples.ps1" -Scenario Door

function New-DoorLog([string]$Role, [bool]$Swap) {
    $lines = @(New-SeatHeader)
    $clients = @{ host=0; one=8; two=5 }
    foreach ($r in 1,2) {
        $cook = $roles[$r - 1]
        $pilot,$partner = $roles.Where({ $_ -ne $cook })
        if ($Swap) { $pilot,$partner = $partner,$pilot }
        $job,$actor = if ($Role -eq $cook) { 'Chef',101 } elseif ($Role -eq $pilot) { 'Magician',102 } else { 'None',103 }
        $lines += 'OK assigned a real Listen, Magician and ordinary partner'
        $lines += "door r=$r epoch=5$r local=$($clients[$Role]) job=$job actor=$actor chef=101/$($clients[$cook]) magician=102/$($clients[$pilot]) partner=103/$($clients[$partner])"
        $lines += "voice stage=door$r mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False"
        $lines += 'OK three peers agree on assignments and builds'
        $lines += "doorGhost r=$r old=102 ghost=104 owner=$($clients[$pilot]) live=103 door=77/0 small=35 full=90"
        foreach ($key in 'straight','swing','carry') {
            $held = $key -eq 'carry'
            $swing = $key -eq 'swing'
            $stage = "r=$r key=$key"
            $across = if ($held) { 390 } else { 0 }
            $angles = if ($held) { -35,-35,0,90,90,90,90,90,0 } else { 0,35,0,-90,-90,-90,-90,-90,0,-90,-90 }
            $actions = if ($held) { 1,2,0,3,4,5,6,7,8 } elseif ($swing) { 3,9,8 } else { 1,2,3,4,10,5,6,7,8 }
            $before = 0
            $depth = if ($held) { -1150 } else { 933 }
            $lines += "doorAt $stage door=77/0 depth=$depth across=$across held=$held"
            foreach ($n in $actions) {
                if ($key -eq 'straight' -and $n -eq 3) {
                    # Measured against the closed west door before the first failed idle close.
                    $depth = 528
                    $lines += 'OK straight closed door contact at rest'
                    if ($Role -eq $cook) {
                        $lines += "doorContact r=$r door=77/0 depth=$depth across=-36 radius=400 skin=80 face=48 gap=80 push=52 moved=0 min=1 sync=10 still=True"
                    }
                }
                if ($n -eq 10) { $lines += "OK chef still at the closed leaf's contact position" }
                if (!$swing -and $n -in 6,8) {
                    $depth = if ($n -eq 6) { 8 } else { -1800 }
                    if ($held) { $depth = -$depth }
                    $leg = if ($n -eq 6) { 'in' } else { 'out' }
                    if ($Role -eq $cook) { $lines += "OK $key-walk-$leg continuous native movement" }
                    $lines += "doorAt $stage door=77/0 depth=$depth across=0 held=$held"
                }
                $action = "$stage n=$n door=77/0"
                $sender,$body = if ($n -eq 3) { $cook,101 } else { $pilot,104 }
                if ($Role -eq $sender) {
                    $lines += "OK stock interaction $n on the controlled body","doorSend $action actor=$body"
                }
                if ($Role -eq 'host') {
                    $ran = $n -in 0,1,2,3,8
                    $errorMdeg = if ($n -eq 4) { 64000 } else { 0 }
                    $motion = if ($n -eq 10) {
                        ' side=-36 dx=0 dz=0 radius=400 reach=2250 half=600'
                    } elseif ($n -eq 9) {
                        $depth = -670
                        ' side=50 dx=-53 dz=0 radius=400 reach=2250 half=600'
                    } elseif ($n -eq 5) {
                        if ($held) { ' side=390 dx=50 dz=-20 radius=400 reach=2000 half=600' }
                        else { ' side=0 dx=-50 dz=0 radius=400 reach=2000 half=600' }
                    }
                    $lines += "doorRecv $action sender=$($clients[$sender]) ran=$ran before=$before after=$($angles[$n]) error=$errorMdeg depth=$depth held=$held$motion"
                    $before = $angles[$n]
                }
                if ($n -eq 9) {
                    if ($Role -eq $cook) {
                        $lines += "doorSwingWalk r=$r steps=65 zone=22 stopped=0 reverseMm=0 peakMm=54"
                        $lines += 'OK swing-walk-out continuous native movement'
                    }
                    $depth = -1800
                    $lines += "doorAt $stage door=77/0 depth=$depth across=50 held=False"
                }
                if ($n -in 0,1,2,4,7,9,10) { $lines += "doorSeen $action angle=$($angles[$n]) error=0" }
                if ($n -eq 10) {
                    $lines += 'OK straight stepped back at rest'
                    $depth = 925
                }
            }
            $lines += "doorClosed $stage door=77/0 angle=0 error=0 held=$held"
            $lines += 'OK only the host received the complete sequence'
        }
        $lines += 'OK no role input during door interactions','OK lobby retires match','OK door and ghost retired',"doorLobby r=$r epoch=0 clear=True"
    }
    Complete-SeatSample $Role $lines 2
}

if ($synthetic) {
    foreach ($swap in $false,$true) {
        foreach ($role in $roles) {
            New-DoorLog $role $swap | Set-Content -LiteralPath "$dir/$Token-$role.log" -Encoding utf8
        }
        Invoke-SeatCheck
    }
}
Test-SeatWire
Test-SeatRejection one 'door r=2 epoch=\d+ local=\d+ job=Chef' 'door r=2 epoch=1 local=0 job=Chef' 'wrong roster 2'
$pilot = if ((Get-Content -LiteralPath "$dir/$Token-one.log") -cmatch ' door r=1 .* job=Magician ') { 'one' } else { 'two' }
Test-SeatRejection $roles '(doorGhost r=1 old=\d+ ghost=\d+ owner=)\d+' '${1}0' 'dead rat'
Test-SeatRejection $roles '(doorGhost r=1 old=(\d+) ghost=)\d+' '$1$2' 'Reused'
Test-SeatRejection two '(doorGhost r=1 .* door=\d+/)\d+' '${1}999' 'Inconsistent'
Test-SeatRejection $roles '(doorAt r=1 key=carry .* across=)-?\d+' '${1}0' 'path carry'
Test-SeatRejection one '(doorAt r=2 key=straight .* depth=)-?\d+' '${1}-750' 'depth straight 1'
Test-SeatRejection $pilot 'doorSend r=1 key=straight n=4 ' 'absent ' 'send straight 4'
Test-SeatRejection $pilot 'OK stock interaction 4' 'OK stock interaction 2' 'stock straight 4'
Test-SeatRejection one 'OK carry-walk-out continuous native movement' 'OK exit' 'chef walk carry out'
Test-SeatRejection host '(doorSend r=1 key=carry n=3 .* actor=)\d+' '${1}999999' 'send carry 3'
Test-SeatRejection host '(doorRecv r=1 key=straight n=4 .* sender=)\d+' '${1}0' 'receive straight 4'
Test-SeatRejection host 'doorRecv r=1 key=carry n=6 ' 'missing ' 'receive carry 6'
Test-SeatRejection host '(?m)^.* doorRecv r=1 key=straight n=6 [^\r\n]*' "`$0`n`$0" 'receive straight 7'
Test-SeatRejection host 'ran=False' 'ran=True' 'receive straight 4'
Test-SeatRejection host '(n=4 .* after=)-?\d+' '${1}0' 'target straight 4'
Test-SeatRejection host '(doorRecv r=1 key=carry n=3 .* before=)-?\d+' '${1}0' 'receive carry 3'
Test-SeatRejection host '(n=4 .* error=)\d+' '${1}999' 'swing straight 4'
Test-SeatRejection one '(doorContact r=2 .* push=)\d+' '${1}0' 'contact'
Test-SeatRejection host '(doorContact r=1 .* moved=)\d+' '${1}99' 'contact'
Test-SeatRejection host '(doorContact r=1 .* gap=)-?\d+' '${1}300' 'contact'
Test-SeatRejection host '(doorContact r=1 .* skin=)\d+' '${1}1' 'contact'
Test-SeatRejection host '(key=straight n=3 .* depth=)\d+' '${1}900' 'depth straight 3'
Test-SeatRejection two "OK chef still at the closed leaf's contact position" 'OK skipped' 'stationary'
Test-SeatRejection host '(n=10 .* ran=)False before=-90 after=-90' '${1}True before=-90 after=0' 'receive straight 10'
Test-SeatRejection host '(n=10 .* error=)\d+' '${1}1000' 'swing straight 10'
Test-SeatRejection host '(n=10 .* dx=)0' '${1}-1' 'stationary'
Test-SeatRejection host '(n=10 .* dz=)0' '${1}1' 'stationary'
Test-SeatRejection host '(n=10 .* depth=)\d+' '${1}900' 'depth straight 10'
Test-SeatRejection host '(n=10 .* side=)-?\d+' '${1}999' 'stationary'
Test-SeatRejection one 'OK straight stepped back at rest' 'OK skipped' 'retreat'
Test-SeatRejection two '(doorSeen r=2 key=straight n=10 .* angle=)-90' '${1}0' 'replication straight 10'
Test-SeatRejection host '(n=5 .* error=)\d+' '${1}1000' 'swing straight 5'
Test-SeatRejection host '(key=carry n=5 .* dx=)-?\d+' '${1}-10' 'approach carry'
Test-SeatRejection host '(key=straight n=5 .* dz=)-?\d+' '${1}999' 'approach straight'
Test-SeatRejection host '(key=carry n=5 .* reach=)\d+' '${1}1' 'approach carry'
Test-SeatRejection host '(key=straight n=5 .* radius=)\d+' '${1}5000' 'approach straight'
Test-SeatRejection host '(n=6 .* depth=)-?\d+' '${1}151' 'depth straight 6'
Test-SeatRejection host '(doorRecv r=2 key=carry n=7 .* held=)True' '${1}False' 'receive carry 7'
Test-SeatRejection host '(n=8 .* depth=)-?\d+' '${1}950' 'depth straight 8'
Test-SeatRejection host '(n=8 .* ran=)True' '${1}False' 'receive straight 8'
Test-SeatRejection host '(key=straight n=8 .* depth=)-?\d+' '${1}-1600' 'depth straight 8'
Test-SeatRejection host '(key=carry n=8 .* depth=)-?\d+' '${1}1600' 'depth carry 8'
Test-SeatRejection two '(doorAt r=1 key=swing .* depth=)-\d+' '${1}-1600' 'depth swing 8'
Test-SeatRejection host '(key=swing n=8 .* ran=)True' '${1}False' 'receive swing 8'
Test-SeatRejection host '(key=swing n=8 .* after=)0' '${1}-90' 'target swing 8'
Test-SeatRejection $pilot 'doorSend r=1 key=swing n=9 ' 'missing ' 'send swing 9'
Test-SeatRejection host '(doorRecv r=1 key=swing n=9 .* sender=)\d+' '${1}0' 'receive swing 9'
Test-SeatRejection host '(key=swing n=9 .* ran=)False before=-90 after=-90' '${1}True before=-90 after=0' 'receive swing 9'
Test-SeatRejection host '(key=swing n=9 .* depth=)-?\d+' '${1}-1' 'swing exit'
Test-SeatRejection host '(key=swing n=9 .* depth=)-?\d+' '${1}-1800' 'swing exit'
Test-SeatRejection host '(key=swing n=9 .* depth=)-?\d+ held=False side=-?\d+' '${1}-1190 held=False side=580' 'swing exit'
Test-SeatRejection host '(key=swing n=9 .* dx=)-?\d+' '${1}0' 'swing exit'
Test-SeatRejection host '(key=swing n=9 .* after=)-?\d+' '${1}35' 'target swing 9'
Test-SeatRejection host '(doorSwingWalk r=1 .* zone=)\d+' '${1}0' 'swing walk'
Test-SeatRejection one '(doorSwingWalk r=2 .* stopped=)0' '${1}1' 'swing walk'
Test-SeatRejection one '(doorSwingWalk r=2 .* reverseMm=)0' '${1}20' 'swing walk'
# The first westbound run logged 475 mm in one step after the close, with no stop or reversal.
Test-SeatRejection host '(doorSwingWalk r=1 .* peakMm=)\d+' '${1}475' 'swing walk'
Test-SeatRejection two '(doorSeen r=2 key=swing n=9 .* angle=)-?\d+' '${1}35' 'replication swing 9'
Test-SeatRejection one '(doorSeen r=2 key=carry n=7 .* angle=)-?\d+' '${1}0' 'replication carry 7'
Test-SeatRejection $roles '(doorSeen r=1 key=straight n=1 .* error=)\d+' '${1}1000' 'replication straight 1'
Test-SeatRejection two '(doorClosed r=2 key=carry .* held=)True' '${1}False' 'closed carry'
Test-SeatRejection one 'OK only the host received the complete sequence' 'OK missing count' 'request count straight'
Test-SeatRejection $roles '(doorClosed r=2 key=straight .* angle=)0' '${1}90' 'closed straight'
Test-SeatRejection two 'OK door and ghost retired' 'OK door retained' 'objects retired'
Test-SeatRejection two 'doorLobby r=2 epoch=0' 'doorLobby r=2 epoch=1' 'door cleanup'
Test-SeatRejection host 'OK no NGO bindings after disconnect' 'OK bindings retained' 'no NGO bindings'
Test-SeatRejection one 'profile stage=exit saveHook=True isolated=True' 'profile stage=exit saveHook=True isolated=False' 'final isolation'
Test-SeatRejection two 'door=2 voice=Disabled' 'door=1 voice=Disabled' 'completion'
Invoke-SeatCheck
Write-Output "Door evidence validated with $count rejections. Synthetic=$synthetic"
