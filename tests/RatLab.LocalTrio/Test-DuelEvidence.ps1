#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Synthetic')]
param(
    [Parameter(ParameterSetName='Replay',Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Replay',Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/SeatSamples.ps1" -Scenario Duel

function New-DuelLog([string]$Role, [bool]$Swap) {
    $clients = @{ host=0; one=7; two=5 }
    # Initial ammo observed in the default Gunslinger run, independent of the checker.
    $ammo = 4
    $lines = @(New-SeatHeader)
    foreach ($r in 1..4) {
        $cook,$mouse = if ($r % 2) { 'host','one' } else { 'one','host' }
        $scout,$partner = if ($Swap -xor ($r -le 2)) { $mouse,'two' } else { 'two',$mouse }
        $job = if ($Role -eq $cook) { 'Chef' } elseif ($Role -eq $scout) { 'Scout' } else { 'None' }
        $body = @{ host=(100*$r+1); one=(100*$r+2); two=(100*$r+3) }
        $epoch = 3158+$r
        $mode = @('hit','hit','empty','timeout')[$r-1]
        $won = $r -le 2
        $flash = $r -in 1,3
        $lines += 'OK assigned a real Gunslinger, Scout and ordinary partner'
        $lines += "duel r=$r epoch=$epoch local=$($clients[$Role]) job=$job actor=$($body[$Role]) " +
            "chef=$($body[$cook])/$($clients[$cook]) scout=$($body[$scout])/$($clients[$scout]) partner=$($body[$partner])/$($clients[$partner])"
        $lines += "voice stage=duel$r mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False"
        $lines += 'OK three peers agree on assignments and builds'
        $lines += 'OK independent third seat and updated wire','OK temporary flash preference'
        $lines += "duelReady r=$r mode=$mode target=$($body[$mouse])/$($clients[$mouse]) witness=$($body.two)/5 gun=$(640+$r) flash=$flash"
        $lines += 'OK same gun, target, spectator and flash preference'
        $frame = $r*800
        if ($Role -eq $cook) { $lines += "duelInput r=$r action=challenge frame=$frame" }

        $lock = 30000*$r
        $pull = $lock+250
        $start = $pull+23
        $deadline = $start+10000
        $lag = @{ host=0; one=35; two=64 }[$Role]
        if ($Role -eq $mouse) {
            $lines += "duelWarning r=$r packets=$([int]($Role -ne 'host')) sounds=1 red=$flash actor=$($body[$mouse]) at=$($lock+$lag) due=$pull"
        } else {
            $lines += "duelWarning r=$r packets=0 sounds=0 red=False actor=0 at=0 due=0"
        }
        $lines += 'OK duel warning reached only the target'
        $lines += "duelStage r=$r lock=$(if ($Role -eq 'host') {$lock} else {0}) pull=$(if ($Role -eq 'host') {$pull} else {0}) " +
            "entered=$($start+$lag) deadline=$deadline ammo=$ammo"
        $lines += 'OK active personal view identifies both players and gun'
        $spent = @(1,1,$ammo,0)[$r-1]
        if ($Role -eq $cook) {
            $actions = if ($won) { 'hit','refire' } else { @('miss') * $spent }
            foreach ($action in $actions) {
                $frame += 6
                $lines += "duelInput r=$r action=$action frame=$frame"
            }
        }
        $shot = $start+1450
        $until = if ($won) { $shot+300 } else { 0 }
        $hit = if ($won) { $shot+$lag } else { 0 }
        $left = $(if ($won) { $until+12 } elseif ($r -eq 3) { $shot } else { $deadline+16 }) + $lag
        $lines += "duelEnd r=$r phase=$(if ($won) {'Won'} else {'Lost'}) shots=$(if ($Role -eq 'host') {$spent} else {0}) " +
            "last=$(if ($Role -eq 'host' -and $spent) {$shot} else {0}) hit=$hit until=$until left=$left " +
            "frozen=$(if ($won) {6} else {0}) drift=$(if ($won -and $Role -ne 'two') {3} else {0}) " +
            "refire=$($won -and $Role -eq $cook) home=$(if ($Role -eq 'two') {0} else {28}) ammo=$($ammo-$spent)"
        if ($won) { $lines += 'OK duel held the result and blocked movement and firing' }
        else { $lines += 'OK loss returned without the hit pause' }
        $lines += 'OK duel returned both bodies without an extra shot','OK temporary flash preference','OK lobby retires match',
            'OK duel state retired in lobby',"duelLobby r=$r epoch=0 clear=True"
    }
    Complete-SeatSample $Role $lines 4
}

if ($synthetic) {
    foreach ($swap in $true,$false) {
        foreach ($role in $roles) {
            New-DuelLog $role $swap | Set-Content -LiteralPath "$dir/$Token-$role.log" -Encoding utf8
        }
        Invoke-SeatCheck
    }
}
Test-SeatWire
Test-SeatRejection host 'OK independent third seat and updated wire' 'OK skipped' 'duel protocol 1'
Test-SeatRejection one 'OK temporary flash preference' 'OK skipped' 'flash preference 1'
Test-SeatRejection two 'OK active personal view identifies both players and gun' 'OK skipped' 'active view 1'
Test-SeatRejection one 'duel r=4 epoch=\d+' 'duel r=4 epoch=0' 'round 4 identity'
Test-SeatRejection $roles 'duelReady r=3 mode=empty' 'duelReady r=3 mode=hit' 'participants 3'
Test-SeatRejection $roles 'target=\d+/\d+ witness=(\d+/\d+)' 'target=$1 witness=$1' 'participants 1'
Test-SeatRejection host 'gun=\d+ flash=True' 'gun=18446744073709551615 flash=True' 'Different duel gun 1'
Test-SeatRejection one 'duelWarning r=1 packets=1' 'duelWarning r=1 packets=0' 'private warning 1'
Test-SeatRejection host 'duelWarning r=2 packets=0' 'duelWarning r=2 packets=1' 'private warning 2'
Test-SeatRejection two 'duelWarning r=1 packets=0' 'duelWarning r=1 packets=1' 'private warning 1'
Test-SeatRejection two 'sounds=0 red=False actor=0' 'sounds=0 red=True actor=0' 'private warning 1'
Test-SeatRejection host 'duelWarning r=3 packets=0 sounds=0' 'duelWarning r=3 packets=0 sounds=1' 'private warning 3'
Test-SeatRejection one '(duelWarning r=1 .*?) actor=\d+' '$1 actor=18446744073709551615' 'private warning 1'
Test-SeatRejection one 'packets=1 sounds=1 red=True' 'packets=1 sounds=1 red=False' 'private warning 1'
Test-SeatRejection host 'packets=0 sounds=1 red=False' 'packets=0 sounds=1 red=True' 'private warning 2'
Test-SeatRejection host 'duelWarning r=4 packets=0 sounds=1' 'duelWarning r=4 packets=0 sounds=0' 'private warning 4'
Test-SeatRejection one '(duelWarning r=1 .*?) due=\d+' '$1 due=1' 'Wrong warning deadline'
Test-SeatRejection host '(duelWarning r=2 .*?) at=\d+' '$1 at=9999999999' 'Wrong warning deadline'
Test-SeatRejection host '(duelStage r=1 lock=\d+) pull=\d+' '$1 pull=1' 'Wrong beam timing'
Test-SeatRejection one '(duelStage r=2 .*?) deadline=\d+' '$1 deadline=1' 'Wrong duel clock 2'
Test-SeatRejection $roles '(duelStage r=1 .*?) ammo=\d+' '$1 ammo=3' 'entry 1'
Test-SeatRejection one 'duelInput r=2 action=refire' 'duelInput r=2 action=hit' 'refire input 2'
Test-SeatRejection host 'duelInput r=3 action=miss frame=\d+' 'duelInput r=3 action=miss frame=1' 'out-of-order shot frame 3'
Test-SeatRejection host '(duelEnd r=1 .*?) until=\d+' '$1 until=1' 'Wrong 300 ms hold 1'
$hold = Select-String -LiteralPath "$dir/$Token-host.log" -Pattern 'duelEnd r=1 .*? until=(\d+) '
$early = [long]$hold.Matches[0].Groups[1].Value - 1
Test-SeatRejection host '(duelEnd r=1 .*?) left=\d+' ('$1 left=' + $early) 'Wrong 300 ms hold 1'
Test-SeatRejection two '(duelEnd r=2 .*?) until=\d+' '$1 until=1' 'Invalid hit observation 2'
Test-SeatRejection one '(duelEnd r=1 .*?) frozen=\d+' '$1 frozen=1' 'Invalid hit observation 1'
Test-SeatRejection host '(duelEnd r=2 .*?) drift=\d+' '$1 drift=41' 'Unexpected movement or return 2'
Test-SeatRejection two '(duelEnd r=1 .*?) drift=\d+' '$1 drift=1' 'Unexpected movement or return 1'
Test-SeatRejection host 'refire=True' 'refire=False' 'duel result 1'
Test-SeatRejection host 'phase=Won shots=1' 'phase=Won shots=2' 'duel result 1'
Test-SeatRejection one '(duelEnd r=2 .*?) ammo=\d+' '$1 ammo=2' 'duel result 2'
Test-SeatRejection two 'OK duel held the result and blocked movement and firing' 'OK skipped' 'frozen controls 1'
Test-SeatRejection host '(duelEnd r=3 .*?) shots=\d+' '$1 shots=3' 'duel result 3'
Test-SeatRejection two '(duelEnd r=3 .*?) ammo=\d+' '$1 ammo=1' 'duel result 3'
Test-SeatRejection host '(duelEnd r=3 .*?) left=\d+' '$1 left=9999999999' 'Delayed empty-gun return'
Test-SeatRejection $roles '(duelEnd r=4 .*?) ammo=\d+' '$1 ammo=3' 'duel result 4'
Test-SeatRejection one '(duelEnd r=4 .*?) left=\d+' '$1 left=9999999999' 'Incorrect timeout return'
Test-SeatRejection one '(duelEnd r=4 .*?) home=\d+' '$1 home=181' 'Unexpected movement or return 4'
Test-SeatRejection two 'OK loss returned without the hit pause' 'OK skipped' 'loss without hold 3'
Test-SeatRejection $roles 'duelLobby r=4 epoch=0' 'duelLobby r=4 epoch=1' 'lobby cleanup 4'
Invoke-SeatCheck
Write-Output "Duel evidence tests passed. Rejected $count altered samples. Scratch logs in $dir"
