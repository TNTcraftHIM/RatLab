#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
. "$PSScriptRoot/../RatLab.LocalPair/Wire.ps1"
$versionPattern = [regex]::Escape((Get-RatLabVersion))
$reader = "$PSScriptRoot/Check-TrioEvidence.ps1"
& $reader -Destination $Destination -Token $Token *> $null
$seats = @{}
foreach ($role in 'host','one','two') {
    $hit = Select-String -LiteralPath "$Destination/$Token-$role.log" -Pattern ' identity local=\d+ seat=(chef|prisoner|helper) actor='
    $seats.Add($hit.Matches[0].Groups[1].Value, $role)
}
$temp = Join-Path ([IO.Path]::GetTempPath()) ('ratlab-rooms-trio-' + [guid]::NewGuid().ToString('N'))
$files = 'trio.json',"$Token-permit","$Token-host.log","$Token-one.log","$Token-two.log"
$count = 0
function Test-RoomsRejection([string]$Role, [string]$Pattern, [string]$Replacement, [string]$Expected) {
    $path = Join-Path $temp "$Token-$Role.log"
    $original = [IO.File]::ReadAllText($path)
    $changed = [regex]::new($Pattern).Replace($original, $Replacement, 1)
    if ($changed -ceq $original) { throw "Missing sample $Pattern" }
    [IO.File]::WriteAllText($path, $changed)
    try { & $reader -Destination $temp -Token $Token *> $null }
    catch {
        if (!$_.Exception.Message.Contains($Expected)) { throw }
        $script:count++
        return
    }
    finally { [IO.File]::WriteAllText($path, $original) }
    throw "Incorrectly accepted $Pattern"
}
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    foreach ($file in $files) { Copy-Item -LiteralPath "$Destination/$file" -Destination $temp }
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.23' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.24' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.25' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.26' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.27' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.28' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.29' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.30' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.31' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.32' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.33' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.34' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.35' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.36' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.37' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.38' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.39' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.43' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.44' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.45' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.46' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.47' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.48' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.49' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.50' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.51' 'roomChannel='
    Test-RoomsRejection host "roomChannel=ratlab\.rooms\.7\.$versionPattern" 'roomChannel=ratlab.rooms.7.0.0.52' 'roomChannel='
    Test-RoomsRejection one " plugins=$versionPattern " ' plugins=0.0.39 ' 'plugins='
    Test-RoomsRejection one " plugins=$versionPattern " ' plugins=0.0.43 ' 'plugins='
    Test-RoomsRejection one " plugins=$versionPattern " ' plugins=0.0.44 ' 'plugins='
    Test-RoomsRejection one " plugins=$versionPattern " ' plugins=0.0.45 ' 'plugins='
    Test-RoomsRejection one " plugins=$versionPattern " ' plugins=0.0.46 ' 'plugins='
    Test-RoomsRejection one " plugins=$versionPattern " ' plugins=0.0.47 ' 'plugins='
    Test-RoomsRejection one " plugins=$versionPattern " ' plugins=0.0.48 ' 'plugins='
    Test-RoomsRejection one " plugins=$versionPattern " ' plugins=0.0.49 ' 'plugins='
    Test-RoomsRejection one " plugins=$versionPattern " ' plugins=0.0.50 ' 'plugins='
    Test-RoomsRejection one " plugins=$versionPattern " ' plugins=0.0.51 ' 'plugins='
    Test-RoomsRejection one " plugins=$versionPattern " ' plugins=0.0.52 ' 'plugins='
    Test-RoomsRejection two 'Wisp enabled by default' 'Wisp disabled by default' 'Wisp enabled by default'
    $channel = "Advanced channel ratlab\.advanced\.$versionPattern idle"
    Test-RoomsRejection host $channel 'v53 Advanced protocol idle' 'Advanced channel'
    Test-RoomsRejection two $channel 'Advanced channel ratlab.advanced.0.0.55 idle' 'Advanced channel'
    foreach ($old in 44..53) {
        $peer = @('host','one','two')[($old - 44) % 3]
        Test-RoomsRejection $peer $channel "Advanced channel ratlab.advanced.v$old idle" 'Advanced channel'
    }
    foreach ($kind in $RatLabWire.Keys) {
        Test-RoomsRejection host "${kind}:$($RatLabWire[$kind])" "${kind}:$($RatLabWire[$kind] - 1)" 'wire='
    }
    Test-RoomsRejection two " settings=$RatLabSettings" " settings=$($RatLabSettings - 1)" 'wire='
    Test-RoomsRejection host 'FillRoles defaults on and follows the scenario preset' 'fill changed' 'FillRoles defaults on and follows the scenario preset'
    Test-RoomsRejection host 'TaskKick defaults on and only the host opts out' 'no host override' 'TaskKick defaults on and only the host opts out'
    Test-RoomsRejection one 'task kick wire contract' 'legacy wire contract' 'task kick wire contract'
    Test-RoomsRejection host 'cage timing is inactive without roles' 'cage timing active' 'cage timing is inactive'
    Test-RoomsRejection host 'manual rooms 16 and 17 use codes 25 and 26' 'manual rooms swapped' 'manual rooms 16 and 17'
    Test-RoomsRejection host 'all 8 manual maps' 'all 10 manual maps' 'all 8 manual maps'
    Test-RoomsRejection two 'all manual layouts support 2 to 16 players' 'all manual layouts support 2 to 4 players' 'all manual layouts'
    Test-RoomsRejection one 'layouts 17 22 23 16 24' 'layouts 16 17 22 23 24' 'manual rooms 18 and 20 to 23'
    Test-RoomsRejection two 'layouts 1 2 3 4 8 9 11 12 under room 7' 'layouts 1 2 3 4 8 9 under room 7' 'furniture codes 17 to 24'
    Test-RoomsRejection one 'skips the previous furniture code' 'allows immediate repeats' 'room 7 draws all eight layouts'
    Test-RoomsRejection host 'random overhaul draws all eight maps without repeating' 'random overhaul draws 16 to 22' 'random rooms stay'
    Test-RoomsRejection one 'random overhaul draws all eight maps without repeating' 'random overhaul only draws 16 and 17' 'random rooms stay'
    Test-RoomsRejection host 'random overhaul draws all eight maps without repeating' 'random overhaul draws all eight maps' 'random rooms stay'
    Test-RoomsRejection host 'mode=3 layout=4' 'mode=1 layout=4' 'unexpected room setting'
    Test-RoomsRejection one 'eleven rat roles and eight chef styles available' 'twelve rat roles and nine chef styles available' 'eleven rat roles'
    foreach ($old in 'nine','ten','twelve') {
        Test-RoomsRejection host 'eleven rat roles enabled by default' "$old rat roles enabled by default" 'eleven rat roles enabled by default'
    }
    foreach ($old in 'six','seven','nine') {
        Test-RoomsRejection two 'eight chef styles enabled by default' "$old chef styles enabled by default" 'eight chef styles enabled by default'
    }
    Test-RoomsRejection one 'Tarot and Gambler enabled by default' 'Tarot and Gambler disabled by default' 'Tarot and Gambler enabled by default'
    Test-RoomsRejection host 'sender=\d+ kind=2' 'sender=0 kind=2' 'wire index='
    Test-RoomsRejection one 'kind=1 mode=3 bytes=6' 'kind=1 mode=3 bytes=7' 'wire index=1'
    Test-RoomsRejection two 'kind=3 mode=3' 'kind=3 mode=0' 'wire index=2'
    Test-RoomsRejection host 'built=3 mask=False' 'built=2 mask=False' 'live seed='
    Test-RoomsRejection $seats.helper 'built=1 mask=False' 'built=1 mask=True' 'live seed='
    Test-RoomsRejection one ' value=\d+/' ' value=999999/' 'inconsistent world'
    Test-RoomsRejection host '45000,1000,56000' '45000,1000,58000' 'bad actors'
    Test-RoomsRejection $seats.prisoner ' stageBody owner=\d+' ' stageBody owner=99' 'test placement'
    Test-RoomsRejection $seats.prisoner 'walk id=approach owner=True' 'walk id=approach owner=False' 'walk id=approach'
    Test-RoomsRejection host 'carried=True' 'carried=False' 'walk id=carry'
    Test-RoomsRejection $seats.helper '(walk id=helper .*? fixed=)\S+' '${1}0.230' 'invalid walk helper'
    Test-RoomsRejection $seats.prisoner '(walk id=exit .*? delta=)\S+' '${1}0.010' 'invalid walk exit'
    Test-RoomsRejection host 'viaPlayer=True' 'viaPlayer=False' 'use action=grab'
    Test-RoomsRejection host 'use action=cage player=0 object=\d+' 'use action=cage player=0 object=999999' 'use action=cage'
    Test-RoomsRejection $seats.helper 'candidate=True' 'candidate=False' 'use action=rescue'
    Test-RoomsRejection host 'caught=1 trapped=1 freed=0' 'caught=1 trapped=1 freed=1' 'caged id='
    Test-RoomsRejection host 'fill=\S+ seconds=' 'fill=0.0000 seconds=' 'rescue timer'
    Test-RoomsRejection one 'opened helper=\d+' 'opened helper=0' 'opened helper='
    Test-RoomsRejection host 'bothFree=True' 'bothFree=False' 'rescued caught='
    Test-RoomsRejection one 'mask=False stars=4' 'mask=False stars=2' 'cleanup sync='
    Test-RoomsRejection two 'stage=exit saveHook=True' 'stage=exit saveHook=False' 'stage=exit'
    Test-RoomsRejection one ' OK no NGO bindings' ' stale NGO bindings' 'no NGO bindings'
    Write-Host "Rejected $count corrupt samples for $Token. Original logs untouched."
}
finally {
    foreach ($file in $files) {
        $path = Join-Path $temp $file
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
    Remove-Item -LiteralPath $temp
}
