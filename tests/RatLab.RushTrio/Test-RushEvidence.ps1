#Requires -Version 7.0
# Validate one real run, then change one observation per test in disposable copies.
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
$seats = @{}
foreach ($role in 'host','one','two') {
    $match = Select-String -LiteralPath "$Destination/$Token-$role.log" -CaseSensitive -Pattern ' match epoch=\d+ local=\d+ job=(Chef|Strongman|None) actor='
    if (@($match).Count -ne 1) { throw "Missing or duplicate $role seat" }
    $seats.Add($match.Matches[0].Groups[1].Value, $role)
}
$guest = $seats.Chef -cne 'host'
$checker = if ($guest) { "$PSScriptRoot/Check-GuestEvidence.ps1" } else { "$PSScriptRoot/Check-TrioEvidence.ps1" }
& $checker -Destination $Destination -Token $Token *> $null
$temp = Join-Path ([IO.Path]::GetTempPath()) ("ratlab-rush-" + [guid]::NewGuid().ToString('N'))
$files = 'trio.json',"$Token-permit","$Token-host.log","$Token-one.log","$Token-two.log"
$count = 0
function Test-RushRejection([string]$Role,[string]$Pattern,[string]$Replacement,[string]$Expected) {
    $path = Join-Path $temp "$Token-$Role.log"
    $original = [IO.File]::ReadAllText($path)
    $changed = [regex]::new($Pattern).Replace($original,$Replacement,1)
    if ($original -ceq $changed) { throw "Missing sample $Pattern" }
    [IO.File]::WriteAllText($path,$changed)
    try {
        & $checker -Destination $temp -Token $Token *> $null
    } catch {
        if (!$_.Exception.Message.Contains($Expected)) { throw }
        $script:count++
        return
    } finally {
        [IO.File]::WriteAllText($path,$original)
    }
    throw "Incorrectly accepted $Pattern"
}
New-Item -Path $temp -ItemType Directory | Out-Null
try {
    foreach ($file in $files) { Copy-Item -LiteralPath "$Destination/$file" -Destination $temp }
    Test-RushRejection host 'channel=ratlab\.advanced\.v23' 'channel=ratlab.advanced.v22' 'channel='
    Test-RushRejection $seats.Chef 'plugins=0\.0\.23 ' 'plugins=0.0.22 ' 'plugins='
    Test-RushRejection $seats.Chef ' meal=21 ' ' meal=17 ' 'channel='
    Test-RushRejection $seats.None ' intent=17' ' intent=16' 'channel='
    Test-RushRejection $seats.Strongman ' OK v23 meal 17 \+ epoch 4' ' FAIL unexpected meal request' 'unexpected errors'
    Test-RushRejection host ' OK v23 wire sizes' ' unexpected packet bytes=21 sender=1' 'unexpected errors'
    Test-RushRejection $seats.Strongman ' payload=236 ' ' payload=218 ' 'payload='
    Test-RushRejection $seats.None ' saveHook=True ' ' saveHook=False ' 'saveHook=True'
    Test-RushRejection $seats.Strongman 'score=0->1 amount=100 energy=100' 'score=0->1 amount=100 energy=95' 'meal id='
    Test-RushRejection $seats.Strongman 'prices charge=35' 'prices charge=50' 'prices charge='
    Test-RushRejection $seats.None 'prices charge=35 pull=5' 'prices charge=35 pull=17' 'prices charge='
    Test-RushRejection $seats.Strongman 'tugSettings required=20' 'tugSettings required=10' 'tugSettings required='
    Test-RushRejection $seats.Strongman ' held=True shown=True' ' held=True shown=False' 'pullMeter stage='
    Test-RushRejection $seats.Chef 'huntSettings seconds=20' 'huntSettings seconds=7' 'huntSettings seconds='
    Test-RushRejection $seats.Strongman 'speed=25 pressure=15' 'speed=25 pressure=3' 'huntSettings seconds='
    Test-RushRejection host ' OK lobby retires match' ' bad session' 'lobby retires match'
    Test-RushRejection $seats.Chef ' impulse sample=\S+ turn=\S+' ' impulse sample=0.10020 turn=9.9999' 'Unexpected rise'
    Test-RushRejection $seats.Chef ' eye=\S+ peakSpeed=' ' eye=0.0000 peakSpeed=' 'retained heading'
    Test-RushRejection $seats.Chef ' bodyError=\S+' ' bodyError=8.0000' 'manual look correction'
    if ($guest) {
        Test-RushRejection $seats.Strongman 'guest-3 progress=1/20' 'guest-3 progress=3/20' 'pullMeter stage=guest-3'
        Test-RushRejection host 'chefReady bytes=5 sender=\d+' 'chefReady bytes=5 sender=0' 'chefReady bytes=5'
        Test-RushRejection host ' action=4 epoch=' ' action=0 epoch=' 'chefReady bytes=5'
        Test-RushRejection host 'guestEmit count=1 recipient=\d+' 'guestEmit count=1 recipient=0' 'guestEmit count=1'
        Test-RushRejection $seats.Chef 'guestWire bytes=40' 'guestWire bytes=39' 'guestWire bytes=40'
        Test-RushRejection $seats.Chef 'guestWire bytes=40 kind=13 phase=4' 'guestWire bytes=40 kind=13 phase=1' 'guestWire bytes=40'
        Test-RushRejection $seats.Chef 'guestPlay count=1 local=\d+ start=\S+' 'guestPlay count=1 local=0 start=0' 'guestPlay count=1'
        Test-RushRejection $seats.Chef 'heldActor=\d+ age=' 'heldActor=999999 age=' 'guestSwap messageActor='
        Test-RushRejection $seats.Chef ' age=\S+ first=' ' age=0.410000 first=' 'freshness window'
        Test-RushRejection $seats.Chef 'guestQuiet drift=\S+' 'guestQuiet drift=0.1' 'wrong passenger'
        Test-RushRejection $seats.Chef ' camera=\S+ peak=' ' camera=0.01 peak=' 'guest movement'
        Test-RushRejection $seats.Chef ' retained=\S+' ' retained=0.000' 'wrong pulse'
        Test-RushRejection $seats.Strongman ' side=\S+ y=' ' side=0.11522 y=' 'wrong pulse'
        Test-RushRejection $seats.Strongman 'energy=85 leaks=0' 'energy=80 leaks=0' 'guestRoute'
        Test-RushRejection $seats.None 'ordinaryF actor=\d+' 'ordinaryF actor=999999' 'ordinaryF actor='
    } else {
        Test-RushRejection $seats.Strongman 'empty progress=10/20' 'empty progress=13/20' 'pullMeter stage=empty'
        Test-RushRejection host '(emit kind=13 phase=4 .*? recipient=)0' '${1}1' 'emit kind=13'
        Test-RushRejection host ' feet=\S+ skin=' ' feet=0.035000 skin=' 'contact height'
        Test-RushRejection host ' maxXZ=\S+' ' maxXZ=0.013208' 'fixed step'
        Test-RushRejection host ' maxY=\S+' ' maxY=0.045000' 'fixed step'
        Test-RushRejection host ' step=\S+ steps=' ' step=0.06522 steps=' 'Bad chef motion'
        Test-RushRejection host ' earlyGap=\S+' ' earlyGap=0.245' 'Bad chef motion'
        Test-RushRejection host ' retained=\S+ eye=' ' retained=0.000 eye=' 'mid-pulse release'
        Test-RushRejection host ' eye=\S+ drift=' ' eye=0.000 drift=' 'mid-pulse release'
        Test-RushRejection host ' afterRegrab=(-?\d+) turn=\S+' ' afterRegrab=$1 turn=99.000' 'cumulative turn'
        Test-RushRejection host ' steps=6/6 ratio=\S+' ' steps=6/6 ratio=1.0000' 'forward inertia comparison'
        Test-RushRejection $seats.Strongman 'debit accepted=3 energy=50' 'debit accepted=3 energy=45' 'debit accepted=3'
        Test-RushRejection $seats.Strongman 'debit accepted=13 energy=0' 'debit accepted=13 energy=5' 'debit accepted=13'
        Test-RushRejection $seats.Strongman ' before=30' ' before=0' 'meal id='
        Test-RushRejection $seats.Strongman '(impact kind=push .*? energy=)65' '$1wrong' 'impact kind=push'
        Test-RushRejection host ' pushCast recipient=0 metres=\S+' ' pushCast recipient=0 metres=1.000' 'pushCast'
        Test-RushRejection $seats.Strongman '(impact kind=push .*? forward=)\S+' '${1}1.000' 'push angle or travel mismatch'
        Test-RushRejection $seats.Strongman 'solo metres=\S+' 'solo metres=1.000' 'free charge'
        Test-RushRejection host '(huntWindow before=\S+ observed=\S+ until=)\S+' '${1}0.0' 'Bad hunt duration'
        Test-RushRejection $seats.None 'prison tier=1 until=\S+' 'prison tier=1 until=0.0' 'prison tier=1'
        Test-RushRejection host '(hunger free=\S+ prisoner=\S+ ratio=)\S+' '${1}1.0000' 'Bad hunger pressure sample'
        Test-RushRejection $seats.Strongman '(sprint kind=pressure-cost .*? ratio=)\S+' '${1}1.0000' 'Bad sprint sample'
    }
    Write-Host "Rejected $count corrupt samples from $Token. Original logs unchanged."
} finally {
    foreach ($file in $files) {
        $item = Join-Path $temp $file
        if (Test-Path -LiteralPath $item) { Remove-Item -LiteralPath $item }
    }
    Remove-Item -LiteralPath $temp
}
