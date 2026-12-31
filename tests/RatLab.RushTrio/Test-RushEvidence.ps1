#Requires -Version 7.0
# Validate one real run, then change one observation per test in disposable copies.
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
$versionPattern = [regex]::Escape((Get-RatLabVersion))
$seats = @{}
foreach ($role in 'host','one','two') {
    $match = Select-String -LiteralPath "$Destination/$Token-$role.log" -CaseSensitive -Pattern ' match epoch=\d+ local=\d+ job=(Chef|Fighter|None) actor='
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
    $channelPattern = "channel=ratlab\.advanced\.$versionPattern"
    Test-RushRejection host $channelPattern 'channel=ratlab.advanced.0.0.0' 'channel='
    foreach ($old in 23..53) {
        Test-RushRejection host $channelPattern "channel=ratlab.advanced.v$old" 'channel='
    }
    Test-RushRejection $seats.Chef "plugins=$versionPattern " 'plugins=0.0.23 ' 'plugins='
    Test-RushRejection $seats.Chef "plugins=$versionPattern " 'plugins=0.0.39 ' 'plugins='
    Test-RushRejection $seats.Chef "plugins=$versionPattern " 'plugins=0.0.43 ' 'plugins='
    Test-RushRejection $seats.Chef "plugins=$versionPattern " 'plugins=0.0.44 ' 'plugins='
    Test-RushRejection $seats.Chef "plugins=$versionPattern " 'plugins=0.0.45 ' 'plugins='
    Test-RushRejection $seats.Chef "plugins=$versionPattern " 'plugins=0.0.46 ' 'plugins='
    Test-RushRejection $seats.Chef "plugins=$versionPattern " 'plugins=0.0.47 ' 'plugins='
    Test-RushRejection $seats.Chef "plugins=$versionPattern " 'plugins=0.0.48 ' 'plugins='
    Test-RushRejection $seats.Chef "plugins=$versionPattern " 'plugins=0.0.49 ' 'plugins='
    Test-RushRejection $seats.Chef "plugins=$versionPattern " 'plugins=0.0.50 ' 'plugins='
    Test-RushRejection $seats.Chef "plugins=$versionPattern " 'plugins=0.0.51 ' 'plugins='
    Test-RushRejection $seats.Chef "plugins=$versionPattern " 'plugins=0.0.52 ' 'plugins='
    foreach ($size in 5,9,12,16,17,21,28,30,31,33,39,52,54,233,234,300,345,369,378,379,382,384,400,401,404,405,406) {
        Test-RushRejection host 'payload=383 frame=379' "payload=$size frame=$($size - 4)" 'channel='
    }
    Test-RushRejection host 'payload=383' 'payload=379' 'channel='
    Test-RushRejection host ' frame=379' ' frame=375' 'channel='
    Test-RushRejection host ' frame=379' ' frame=397' 'channel='
    foreach ($size in 62,63,66,68,71,72,73) {
        Test-RushRejection host 'tuning=67' "tuning=$size" 'channel='
    }
    Test-RushRejection host 'sight=29' 'sight=28' 'channel='
    Test-RushRejection host ' action=5 aimed=' ' action=6 aimed=' 'channel='
    Test-RushRejection $seats.None ' cast=40 ' ' cast=36 ' 'channel='
    Test-RushRejection $seats.Fighter ' OK Advanced wire sizes' ' unexpected packet bytes=99 sender=1' 'unexpected errors'
    Test-RushRejection host ' OK Advanced wire sizes' ' unexpected packet bytes=52 sender=1' 'unexpected errors'
    Test-RushRejection host ' OK Advanced wire sizes' ' unexpected packet bytes=16 sender=1' 'unexpected errors'
    Test-RushRejection one ' OK Advanced wire sizes' ' unexpected packet bytes=54 sender=0' 'unexpected errors'
    foreach ($size in 12,17,21,30) {
        Test-RushRejection one ' OK Advanced wire sizes' " unexpected packet bytes=$size sender=0" 'unexpected errors'
    }
    Test-RushRejection host 'host disables cage timing and traps' 'host enables traps' 'host disables cage timing and traps'
    foreach ($kind in 13,24,25,26) {
        Test-RushRejection host 'emit kind=12 count=1 ' "emit kind=$kind count=1 " 'emit kind=12'
    }
    Test-RushRejection host 'emit kind=12 count=1 ' 'emit kind=23 count=1 ' 'emit kind=12'
    Test-RushRejection host 'Tarot and Gambler default on but stay out of Rush' 'new roles enabled' 'Tarot and Gambler'
    Test-RushRejection two 'card settings follow the host' 'local card settings' 'card settings follow the host'
    Test-RushRejection $seats.None ' saveHook=True ' ' saveHook=False ' 'saveHook=True'
    Test-RushRejection one 'fighter and duel settings follow the host' 'guest settings active' 'fighter and duel settings'
    Test-RushRejection $seats.Fighter 'tugSettings required=8' 'tugSettings required=6' 'tugSettings required='
    Test-RushRejection host 'tugSettings required=8' 'tugSettings required=10' 'tugSettings required='
    Test-RushRejection two 'duelStunTenths=15' 'duelStunTenths=30' 'duelStunTenths='
    Test-RushRejection $seats.Chef 'huntSettings seconds=20' 'huntSettings seconds=7' 'huntSettings seconds='
    Test-RushRejection $seats.Fighter 'speed=25 pressure=15' 'speed=25 pressure=3' 'huntSettings seconds='
    Test-RushRejection host ' OK lobby retires match' ' bad session' 'lobby retires match'
    Test-RushRejection $seats.Chef ' impulse sample=\S+ turn=\S+' ' impulse sample=0.10020 turn=9.9999' 'Unexpected rise'
    Test-RushRejection $seats.Chef ' eye=\S+ peakSpeed=' ' eye=0.0000 peakSpeed=' 'retained heading'
    Test-RushRejection $seats.Chef ' bodyError=\S+' ' bodyError=8.0000' 'manual look correction'
    Test-RushRejection $seats.Chef ' feet=\S+ skin=' ' feet=0.035000 skin=' 'contact height'
    Test-RushRejection $seats.Chef ' maxXZ=\S+' ' maxXZ=0.013208' 'fixed step'
    Test-RushRejection $seats.Chef ' maxY=\S+' ' maxY=0.045000' 'fixed step'
    Test-RushRejection $seats.Chef ' step=\S+ steps=' ' step=0.06522 steps=' 'Bad chef motion'
    Test-RushRejection $seats.Chef ' head=\S+ camera=' ' head=0.1 camera=' 'Bad chef motion'
    Test-RushRejection $seats.Fighter 'single lateral=\S+' 'single lateral=0.1000' 'first displacement'
    Test-RushRejection host 'emit kind=12 count=1 ' 'emit kind=14 count=1 ' 'emit kind=12'
    Test-RushRejection host 'emit kind=12 count=2 epoch=\d+' 'emit kind=12 count=2 epoch=0' 'emit kind=12'
    Test-RushRejection host ' recipient=\d+ actor=' ' recipient=99999 actor=' 'emit kind=12'
    Test-RushRejection host ' yaw=0 start=' ' yaw=4 start=' 'Bad pull 1 fields'
    Test-RushRejection host '(emit kind=12 count=2 .*? start=)\S+' '${1}0' 'Bad pull 2 cadence'
    Test-RushRejection $seats.Chef 'play kind=12 count=2 local=\d+' 'play kind=12 count=2 local=99999' 'play kind=12'
    Test-RushRejection $seats.Fighter ' nativeF actor=\d+ count=1 ' ' nativeF actor=99999 count=1 ' 'nativeF actor'
    Test-RushRejection $seats.None ' nativeF actor=\d+ count=11 ' ' nativeF actor=99999 count=11 ' 'nativeF actor'
    Test-RushRejection $seats.None ' sample stage=ordinary tap=1 actor=\d+ progress=1' ' sample stage=ordinary tap=1 actor=99999 progress=0' 'sample stage=ordinary'
    Test-RushRejection $seats.None ' progress=0 bar=0[.,]0' ' progress=2 bar=0.0' 'sample stage=ordinary'
    Test-RushRejection $seats.None ' full=True wait=' ' full=False wait=' 'sample stage=ordinary'
    Test-RushRejection $seats.Fighter ' progress=7 bar=0[.,]5' ' progress=7 bar=0.0' 'sample stage=fighter'
    Test-RushRejection $seats.Fighter ' OK fighter starts empty' ' carried previous progress' 'fighter starts empty'
    Test-RushRejection $seats.Chef ' OK seven valid presses cannot release' ' premature escape' 'seven valid presses'
    Test-RushRejection $seats.None ' ordinary taps=11 pulls=5 held=True' ' ordinary taps=11 pulls=5 held=False' 'ordinary taps=11'
    Test-RushRejection $seats.None ' escape taps=8 pulls=4' ' escape taps=8 pulls=3' 'escape taps=8'
    Test-RushRejection $seats.Fighter ' escape taps=8 pulls=4' ' escape taps=10 pulls=5' 'escape taps=8'
    Test-RushRejection $seats.Fighter ' wait=\S+ boost=\S+' ' wait=0 boost=4' 'escape timers'
    Test-RushRejection $seats.None ' wait=\S+ boost=\S+' ' wait=45 boost=4' 'escape timers'
    Test-RushRejection $seats.Fighter ' after=\S+ held=True progress=0' ' after=45 held=True progress=0' 'bad cooldown pull'
    Test-RushRejection $seats.None ' cooldown side=\S+' ' cooldown side=0.01' 'bad cooldown pull'
    Test-RushRejection $seats.None ' leaks=0 voice=' ' leaks=1 voice=' 'PASS checks'
    Test-RushRejection $seats.Fighter ' PASS checks=' ' wire bytes=40 kind=12 leaked=True$0' 'event count mismatch'
    if ($guest) {
        Test-RushRejection host 'chefReady bytes=5 sender=\d+' 'chefReady bytes=5 sender=0' 'chefReady bytes=5'
        Test-RushRejection host ' action=4 epoch=' ' action=0 epoch=' 'chefReady bytes=5'
        Test-RushRejection host ' action=4 epoch=' ' action=5 epoch=' 'chefReady bytes=5'
        Test-RushRejection $seats.Chef 'wire bytes=40' 'wire bytes=39' 'wire bytes=40'
        Test-RushRejection $seats.Chef 'wire bytes=40 kind=12 ' 'wire bytes=40 kind=14 ' 'wire bytes=40'
        Test-RushRejection $seats.Chef ' yaw=0 start=' ' yaw=4 start=' 'wire bytes=40'
        Test-RushRejection $seats.Chef 'heldActor=\d+ age=' 'heldActor=999999 age=' 'guestSwap messageActor='
        Test-RushRejection $seats.Chef ' age=\S+ first=' ' age=0.410000 first=' 'freshness window'
        Test-RushRejection $seats.Chef 'guestQuiet drift=\S+' 'guestQuiet drift=0.1' 'wrong passenger'
        Test-RushRejection $seats.Chef ' retained=\S+' ' retained=0.000' 'ordinary pulse'
        Test-RushRejection $seats.Fighter ' ordinaryPulse side=\S+' ' ordinaryPulse side=0.11522' 'ordinary pulse'
    } else {
        Test-RushRejection host ' retained=\S+ eye=' ' retained=0.000 eye=' 'mid-pulse release'
        Test-RushRejection host ' eye=\S+ drift=' ' eye=0.000 drift=' 'mid-pulse release'
        Test-RushRejection host ' turn=\S+(?=\r?\n)' ' turn=99.000' 'cumulative turn'
        Test-RushRejection host ' steps=6/6 ratio=\S+' ' steps=6/6 ratio=1.0000' 'forward inertia comparison'
        Test-RushRejection host '(huntWindow before=\S+ observed=\S+ until=)\S+' '$1wrong' 'Missing hunt window'
        Test-RushRejection $seats.None 'prison tier=1 until=\S+' 'prison tier=1 until=0.0' 'prison tier=1'
        Test-RushRejection $seats.None 'cageMultiplier=2' 'cageMultiplier=0' 'prison tier=1'
        Test-RushRejection $seats.None 'cageMultiplier=2' 'cageMultiplier=4' 'prison tier=1'
        Test-RushRejection $seats.Fighter 'cageMultiplier=0' 'cageMultiplier=2' 'prison tier=1'
        Test-RushRejection $seats.None 'cageMultiplier=0' 'cageMultiplier=2' 'rescued tier=0'
        Test-RushRejection $seats.None 'Caged #1  ·  Hunger drain ×2' 'Caged #2  ·  Hunger drain ×4' 'Incorrect cage hunger display'
        Test-RushRejection $seats.Fighter 'rescued tier=0 ' 'rescued tier=1 ' 'rescued tier=0'
        Test-RushRejection host '(hunger free=\S+ prisoner=\S+ ratio=)\S+' '$1wrong' 'Bad hunger pressure sample'
        Test-RushRejection host '(hunger free=\S+ prisoner=\S+ ratio=)\S+' '${1}1.1500' 'Bad hunger pressure sample'
        Test-RushRejection $seats.Fighter '(sprint kind=pressure-cost .*? ratio=)\S+' '$1wrong' 'Bad sprint sample'
        Test-RushRejection $seats.Fighter 'sprint kind=released tier=0 ' 'sprint kind=released tier=1 ' 'sprint kind=released'
    }
    Write-Host "Rejected $count corrupt samples from $Token. Original logs unchanged."
} finally {
    foreach ($file in $files) {
        $item = Join-Path $temp $file
        if (Test-Path -LiteralPath $item) { Remove-Item -LiteralPath $item }
    }
    Remove-Item -LiteralPath $temp
}
