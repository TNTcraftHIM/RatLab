#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Synthetic')]
param(
    [Parameter(ParameterSetName='Replay', Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Replay', Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/SeatSamples.ps1" -Scenario Care

function New-CareLog([string]$Role, [bool]$Swap) {
    $clients = @{ host=0; one=8; two=5 }
    $pilot,$partner = if ($Swap) { 'one','two' } else { 'two','one' }
    $actors = @{ host=101; one=102; two=103 }
    $cook = $Role -eq 'host'
    $job = if ($cook) { 'Chef' } elseif ($Role -eq $pilot) { 'Tarot' } else { 'None' }
    $patient = $actors[$pilot]
    $helper = $actors[$partner]
    $lines = @(New-SeatHeader)
    $lines += 'OK assigned a real Listen, Tarot and ordinary partner'
    $lines += "care r=1 epoch=52 local=$($clients[$Role]) job=$job actor=$($actors[$Role]) chef=101/0 tarot=$patient/$($clients[$pilot]) partner=$helper/$($clients[$partner])"
    $lines += 'voice stage=care1 mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False'
    $lines += 'OK three peers agree on assignments and builds'
    if ($Role -eq $pilot) {
        $lines += "careSudoku actor=$patient key=E cell=4,5 value=0/1 heldClear=True"
        $lines += "careSlip actor=$patient key=E fill=0.5020 released=True"
    }
    if ($cook) {
        foreach ($action in 1,3) {
            $lines += "careWire epoch=52 sender=$($clients[$pilot]) actor=$patient bytes=$($RatLabWire.Slip) slip=$action"
        }
    }
    if ($Role -eq $partner) {
        $lines += "careTone stage=cage actor=$helper lead=350 event=AlertSound atCamera=True"
        $lines += 'careKey stage=cage held=E tap=C ms=52 before=0.4120 after=0.4360'
    }
    $lines += 'OK only the chef saw the cage alert'
    $lines += "careCage door=200 helper=$helper reports=$([int]$cook) alert=$cook saved=1"
    $lines += "careTrap trap=333 target=$patient injury=10.5625 stunned=True caught=True"
    if ($Role -eq $partner) {
        $lines += "careTone stage=untrap actor=$helper lead=293 event=AlertSound atCamera=True"
        $lines += 'careKey stage=untrap held=E tap=C ms=45 before=0.4100 after=0.4200'
    }
    $lines += 'OK the disarm is independent of healing'
    $lines += "careFree target=$patient injury=10.5625 caught=False cries=1 progress=0"
    if ($Role -eq $pilot) {
        $lines += "careTone stage=self actor=$patient lead=255 event=AlertSound atCamera=True"
        $lines += "careSelf actor=$patient held=Q progress=0.4125"
    }
    if ($Role -eq $partner) {
        $lines += "careResume helper=$helper progress=0.4470 delay=0.142"
        $lines += 'careKey stage=treat held=E tap=C ms=275 before=0.4560 after=0.4900'
    } else {
        $lines += "carePause target=$patient progress=0.4250"
    }
    $lines += 'OK two distinct cues, one wound, no extra cry or retained input'
    $pulse = if ($cook) { '1/19/1' } else { '0/0/0' }
    $tones = if ($cook) { 0 } elseif ($Role -eq $pilot) { 1 } else { 2 }
    $lines += "careEnd epoch=52 frames=$([int](!$cook)*128) q=$pulse untrap=$([int]$cook) treat=$([int]$cook) cries=2 received=$([int](!$cook)*2) tones=$tones healed=True free=True"
    $lines += 'OK lobby retires match','OK care state retired in lobby','careLobby r=1 epoch=0 clear=True'
    Complete-SeatSample $Role $lines 1
}

if ($synthetic) {
    foreach ($swap in $true,$false) {
        foreach ($role in $roles) {
            New-CareLog $role $swap | Set-Content -LiteralPath "$dir/$Token-$role.log" -Encoding utf8
        }
        Invoke-SeatCheck
    }
}
$first = Get-Content -LiteralPath "$dir/$Token-one.log" -Encoding utf8
$pilot,$partner = if ($first -cmatch ' care r=1 .* job=Tarot ') { 'one','two' } else { 'two','one' }
Test-SeatWire
Test-SeatRejection $pilot 'key=E cell=' 'key=Q cell=' 'native Sudoku'
Test-SeatRejection $pilot 'value=0/1' 'value=0/2' 'native Sudoku'
Test-SeatRejection $pilot 'heldClear=True' 'heldClear=False' 'native Sudoku'
Test-SeatRejection $pilot 'key=E fill=[\d.,]+' 'key=E fill=1' 'partial slip'
Test-SeatRejection $pilot 'released=True' 'released=False' 'slip cancellation'
Test-SeatRejection host 'careWire epoch=\d+' 'careWire epoch=0' 'slip action 1'
Test-SeatRejection host 'sender=\d+ actor=' 'sender=0 actor=' 'slip action 1'
Test-SeatRejection host 'actor=\d+ bytes=' 'actor=99999999 bytes=' 'slip action 1'
Test-SeatRejection host 'bytes=\d+ slip=1' 'bytes=6 slip=1' 'slip action 1'
Test-SeatRejection host 'slip=3' 'slip=1' 'slip action 3'
Test-SeatRejection host 'slip=3' 'slip=2' 'slip action 3'
Test-SeatRejection host 'reports=1 alert=True' 'reports=0 alert=True' 'scored rescue'
Test-SeatRejection $partner 'alert=False saved=1' 'alert=True saved=1' 'scored rescue'
Test-SeatRejection $partner 'stage=cage held=E' 'stage=cage held=Q' 'input cage'
Test-SeatRejection $partner 'stage=untrap held=E tap=\w+' 'stage=untrap held=E tap=E' 'Invalid early tap'
Test-SeatRejection $partner 'stage=treat held=E tap=\w+ ms=\d+' 'stage=treat held=E tap=C ms=800' 'Invalid early tap'
Test-SeatRejection two 'careTrap trap=\d+' 'careTrap trap=9000099' 'Inconsistent rescue'
Test-SeatRejection $roles 'caught=False cries=1 progress=0' 'caught=False cries=1 progress=0.4' 'disarm without care'
Test-SeatRejection $pilot 'held=Q progress=' 'held=E progress=' 'self treatment'
Test-SeatRejection $pilot 'carePause target=\d+ progress=[\d.,]+' 'carePause target=0 progress=0' 'saved treatment'
Test-SeatRejection $partner 'delay=[\d.,]+' 'delay=1.4' 'E did not inherit'
Test-SeatRejection host 'untrap=1 treat=1' 'untrap=2 treat=0' 'care counters'
Test-SeatRejection one 'received=2 tones=' 'received=1 tones=' 'care counters'
Test-SeatRejection $partner '(careTone stage=cage actor=\d+ lead=)\d+' '${1}351' 'Invalid warning lead cage'
Test-SeatRejection $partner '(careTone stage=untrap actor=\d+ lead=)\d+' '${1}0' 'Invalid warning lead untrap'
Test-SeatRejection $pilot 'careTone stage=self actor=\d+' 'careTone stage=self actor=0' 'local warning self'
Test-SeatRejection $partner 'event=AlertSound' 'event=ButtonHover' 'local warning cage'
Test-SeatRejection $pilot 'atCamera=True' 'atCamera=False' 'local warning self'
Test-SeatRejection $partner 'careTone stage=cage ' 'skipped cage tone ' 'local warning cage'
Test-SeatRejection $partner 'tones=2 healed=True' 'tones=3 healed=True' 'care counters'
Test-SeatRejection host 'tones=0 healed=True' 'tones=1 healed=True' 'care counters'
Test-SeatRejection $roles 'careLobby r=1 epoch=0 clear=True' 'careLobby r=1 epoch=52 clear=False' 'lobby cleanup'
Write-Output "Care evidence tests passed, $count altered samples rejected. Scratch logs in $dir"
