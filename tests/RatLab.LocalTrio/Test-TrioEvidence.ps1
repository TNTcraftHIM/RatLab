#Requires -Version 7.0
# Replay a successful run and change one fact at a time in scratch copies. No game is started.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/TrioPaths.ps1"
$dest = Resolve-TrioDestination $Destination
$checker = "$PSScriptRoot/Check-TrioEvidence.ps1"
& $checker -Destination $dest -Token $Token | Out-Null
$temp = Join-Path ([IO.Path]::GetTempPath()) ("ratlab-trio-" + [guid]::NewGuid().ToString('N'))
$files = 'trio.json',"$Token-permit","$Token-host.log","$Token-one.log","$Token-two.log"
$count = 0
function Test-TrioRejection([string]$Role, [string]$Pattern, [string]$Replacement, [string]$Expected) {
    $file = "$temp/$Token-$Role.log"
    $original = [IO.File]::ReadAllText($file)
    $changed = [regex]::Replace($original, $Pattern, $Replacement)
    if ($changed -ceq $original) { throw "Missing sample: $Pattern" }
    try {
        [IO.File]::WriteAllText($file, $changed)
        & $checker -Destination $temp -Token $Token | Out-Null
    } catch {
        if (!$_.Exception.Message.Contains($Expected)) { throw }
        $script:count++
        return
    } finally {
        [IO.File]::WriteAllText($file, $original)
    }
    throw "Accepted changed sample: $Pattern"
}
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    foreach ($file in $files) { Copy-Item -LiteralPath "$dest/$file" -Destination $temp }
    $shell = if (Select-String -LiteralPath "$temp/$Token-one.log" -CaseSensitive -Pattern ' match epoch=.* job=None ' -Quiet) { 'one' } else { 'two' }
    $pilot = if ($shell -ceq 'one') { 'two' } else { 'one' }
    Test-TrioRejection host 'loopback=127\.0\.0\.1:27841' 'loopback=wrong' 'loopback boot'
    Test-TrioRejection host ' OK only Shepherd enabled' ' missing preset' 'Shepherd preset'
    Test-TrioRejection host ' OK two rats exclude the sole enabled style' ' missing draw' 'two-rat draw'
    Test-TrioRejection host ' style-fixture ' ' omitted-fixture ' 'Missing or invalid Shepherd fixture'
    Test-TrioRejection host ' enabled=Shepherd drawn=None' ' enabled=Shepherd drawn=Shepherd' 'Missing or invalid Shepherd fixture'
    Test-TrioRejection host ' style-fixture epoch=\d+' ' style-fixture epoch=0' 'Missing or invalid Shepherd fixture'
    Test-TrioRejection $pilot ' channel=ratlab\.advanced' ' style-fixture channel=ratlab.advanced' 'Shepherd fixture on a guest'
    $channelPattern = [regex]::Escape(" channel=ratlab.advanced.$(Get-RatLabVersion)")
    Test-TrioRejection host $channelPattern ' channel=ratlab.advanced.0.0.0' 'Advanced wire layout'
    foreach ($old in @(15) + (23..53)) {
        Test-TrioRejection host $channelPattern " channel=ratlab.advanced.v$old" 'Advanced wire layout'
    }
    Test-TrioRejection host " plugins=$([regex]::Escape((Get-RatLabVersion))) " ' plugins=0.0.39 ' 'unexpected plugin set'
    Test-TrioRejection host " plugins=$([regex]::Escape((Get-RatLabVersion))) " ' plugins=0.0.43 ' 'unexpected plugin set'
    foreach ($size in 33,218,234,236,300,345,369,378,379,381,383,400,401,404,405) {
        Test-TrioRejection $pilot ' payload=382 frame=378' " payload=$size frame=$($size - 4)" 'Advanced wire layout'
    }
    Test-TrioRejection $pilot ' payload=382' ' payload=379' 'Advanced wire layout'
    Test-TrioRejection $pilot ' frame=378' ' frame=375' 'Advanced wire layout'
    foreach ($size in 62,63,67,68,71,72) {
        Test-TrioRejection $pilot ' tuning=66' " tuning=$size" 'Advanced wire layout'
    }
    Test-TrioRejection $pilot ' sight=29' ' sight=28' 'Advanced wire layout'
    Test-TrioRejection $shell ' aimed=8' ' aimed=7' 'Advanced wire layout'
    Test-TrioRejection host ' action=5' ' action=4' 'Advanced wire layout'
    Test-TrioRejection $pilot ' cast=40' ' cast=36' 'Advanced wire layout'
    Test-TrioRejection host ' OK no ritual scaling setting is bound' ' missing altar setting check' 'removed altar setting'
    Test-TrioRejection host ' OK role cage check defaults on and follows the host fixture' ' missing cage preset' 'cage timing preset'
    Test-TrioRejection $pilot ' OK Advanced wire sizes' ' missing layout check' 'Advanced wire sizes'
    Test-TrioRejection $shell ' PASS checks=' ' FAIL unexpected packet checks=' 'failed'
    Test-TrioRejection $pilot ' OK shuffled layout and no hunt or trap' ' missing settings' 'round settings'
    Test-TrioRejection host ' profile stage=exit saveHook=True' ' profile stage=exit saveHook=False' 'profile guard'
    Test-TrioRejection host ' report bytes=32' ' report bytes=31' 'Wrong report sender'
    Test-TrioRejection host ' sender=\d+ actor=' ' sender=0 actor=' 'Wrong report sender'
    Test-TrioRejection host ' Echo id=ratlab-echo-\d+' ' Echo id=ratlab-echo-missing' 'Wrong report sender'
    Test-TrioRejection $pilot ' voice stage=moving mode=Disabled' ' voice stage=moving mode=Open' 'silent voice'
    Test-TrioRejection $pilot ' match epoch=' ' missing epoch=' 'unique match'
    Test-TrioRejection $pilot ' hud stage=worn lang=Chinese \(Simplified\)' ' hud stage=worn lang=English' 'HUD at worn'
    Test-TrioRejection $shell ' echoes=0 voice=' ' echoes=1 voice=' 'clean exit'
    Test-TrioRejection $shell ' goalNextFrame age=\S+ rawError=\S+ cameraError=\S+' ' goalNextFrame age=0.1 rawError=0.0 cameraError=35.0' 'first frame after target'
    Test-TrioRejection $shell ' turn step=2 .*? cameraError=\S+' ' turn step=2 elapsed=0.5 cameraError=12.0' 'camera follow at sample 2'
    Test-TrioRejection $shell ' view stage=stale follows=\d+' ' view stage=stale follows=missing' 'Wrong camera or controls'
    Test-TrioRejection $shell '=Struggle' '=Taunt' 'struggle prompt while held'
    $gripError = 'wrong recruitment, grip or manual release sequence'
    Test-TrioRejection host 'recruitInput key=Shift held=True' 'recruitInput key=Shift held=False' $gripError
    Test-TrioRejection host 'recruitInput key=E held=True' 'automatic drop' $gripError
    Test-TrioRejection host 'recruitInput key=E held=True' 'recruitInput key=E held=False' $gripError
    Test-TrioRejection host '放下内鬼' '继续抱住' 'manual release prompt'
    Test-TrioRejection $shell '(recruit stage=held .+?job=)Mole' '$1None' $gripError
    Test-TrioRejection $pilot '(recruit stage=held .+?held=)True' '$1False' $gripError
    Test-TrioRejection $shell '(recruit stage=free .+?rat=)\d+' '${1}4999999' $gripError
    Test-TrioRejection $pilot '(recruit stage=free .+?owner=)\d+' '${1}0' $gripError
    Test-TrioRejection $shell '(recruit stage=free .+?held=)False' '$1True' $gripError
    Test-TrioRejection $shell '(buttons stage=recruited .+?=)Struggle' '$1Taunt' 'struggle after recruitment'
    Test-TrioRejection $shell 'Ping for chef' 'Taunt' 'English ping prompt'
    Test-TrioRejection $shell ' overflow=0 ' ' overflow=1 ' 'HUD at'
    if (Select-String -LiteralPath "$temp/$Token-host.log" -CaseSensitive -Pattern ' mark-profile=' -Quiet) {
        Test-TrioRejection host ' mark-send kind=8 ' ' mark-send kind=17 ' 'invalid mark evidence'
        Test-TrioRejection host ' mark-send kind=17 epoch=\d+ to=\d+' ' mark-send kind=17 epoch=0 to=0' 'invalid mark evidence'
        Test-TrioRejection $shell ' mark-rx kind=17 ' ' mark-rx kind=8 ' 'invalid mark evidence'
        Test-TrioRejection $shell ' mark-rx kind=17 bytes=40' ' mark-rx kind=17 bytes=39' 'invalid mark evidence'
        Test-TrioRejection $shell ' mark-rx kind=17 bytes=40 epoch=\d+' ' mark-rx kind=17 bytes=40 epoch=0' 'invalid mark evidence'
        Test-TrioRejection $shell ' from=0 actor=' ' from=7 actor=' 'invalid mark evidence'
        Test-TrioRejection $shell ' mark-caption target=\d+' ' mark-caption target=9999999' 'invalid mark evidence'
        Test-TrioRejection $shell ' text=\[Marked \w+\]' ' text=[Marked unknown]' 'invalid mark evidence'
        Test-TrioRejection $shell '\] visible=True' '] visible=False' 'invalid mark evidence'
        Test-TrioRejection $shell ' mark-fixed actor=\d+ xyz=[A-F0-9]+' ' mark-fixed actor=0 xyz=0' 'invalid mark evidence'
        Test-TrioRejection host ' movedMm=\d+' ' movedMm=1' 'target never moved'
        Test-TrioRejection host ' mark-jump kind=16' ' mark-jump kind=17' 'invalid mark evidence'
        Test-TrioRejection host ' yaw=\S+ radiusMm=' ' yaw=360 radiusMm=' 'Invalid jump heading'
        Test-TrioRejection host ' yaw=\S+ radiusMm=' ' yaw=-1 radiusMm=' 'Invalid jump heading'
        Test-TrioRejection host ' xyz=[0-9A-F]{24} yaw=' ' xyz=7F8000000000000000000000 yaw=' 'Nonfinite jump position'
        Test-TrioRejection $shell ' driftMm=\d+' ' driftMm=1000' 'chef did not move alone'
        Test-TrioRejection $pilot ' travelMm=\d+' ' travelMm=0' 'chef did not move alone'
        Test-TrioRejection $shell ' hitMs=\d+' ' hitMs=400' 'expiry outside'
        Test-TrioRejection $pilot ' received=0 reports=' ' received=1 reports=' 'invalid mark evidence'
        Test-TrioRejection $pilot ' mark-count ' " mark-rx kind=17 leaked=True`n[Trio17] $pilot t=1 mark-count " 'private data leak'
        if (Select-String -LiteralPath "$temp/$Token-host.log" -CaseSensitive -Pattern ' mark-profile=hit-miss' -Quiet) {
            Test-TrioRejection $shell ' xyz=0{24} empty=True' ' xyz=100000000000000000000000 empty=True' 'invalid mark evidence'
            Test-TrioRejection $shell 'No rats in sight' 'No display' 'invalid mark evidence'
            Test-TrioRejection $shell ' missMs=\d+' ' missMs=500' 'expiry outside'
        }
    }
    if ((Get-Content -LiteralPath "$temp/$Token-permit" -Raw).Trim() -ceq 'maps') {
        Test-TrioRejection $shell '\[MapNotes\] listening' '[MapNotes] snapshot' 'Guest must load'
        Test-TrioRejection host '\[MapNotes\] cleared' '[MapNotes] still-visible' 'Invalid map event'
    }
    & $checker -Destination $temp -Token $Token | Out-Null
    Write-Output "Trio evidence regression passed. Rejected $count changed samples."
} finally {
    foreach ($file in $files) {
        $path = Join-Path $temp $file
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
    Remove-Item -LiteralPath $temp
}
