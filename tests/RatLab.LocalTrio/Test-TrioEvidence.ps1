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
    foreach ($kind in $RatLabWire.Keys) {
        Test-TrioRejection $pilot "${kind}:$($RatLabWire[$kind])" "${kind}:$($RatLabWire[$kind] - 1)" 'Advanced wire layout'
    }
    Test-TrioRejection host " settings=$RatLabSettings" " settings=$($RatLabSettings - 1)" 'Advanced wire layout'
    Test-TrioRejection host ' OK no ritual scaling setting is bound' ' missing altar setting check' 'removed altar setting'
    Test-TrioRejection host ' OK role cage check defaults on and follows the host fixture' ' missing cage preset' 'cage timing preset'
    Test-TrioRejection host ' OK FillRoles defaults on and follows the scenario preset' ' missing role fill preset' 'role fill preset'
    Test-TrioRejection host ' OK TaskKick defaults on and only the host opts out' ' missing task kick preset' 'task kick preset'
    Test-TrioRejection $shell ' OK task kick wire contract' ' missing task kick contract' 'task kick wire contract'
    Test-TrioRejection $pilot ' OK Advanced wire contract' ' missing layout check' 'Advanced wire contract'
    Test-TrioRejection $shell ' PASS checks=' ' FAIL unexpected packet checks=' 'failed'
    Test-TrioRejection $shell ' OK lobby retires match' ' unexpected wire message=Press bytes=1 epoch=1 sender=1 valid=False' 'failed'
    Test-TrioRejection $pilot ' OK shuffled layout and no hunt or trap' ' missing settings' 'round settings'
    Test-TrioRejection host ' ready separation=\S+' ' ready separation=0.625' 'puppet contact distance'
    Test-TrioRejection $pilot ' OK puppet ignores the off-axis partner' ' skipped miss' 'off-axis partner'
    Test-TrioRejection $pilot ' OK puppet selects the aimed partner' ' skipped hit' 'aimed partner'
    Test-TrioRejection host '( puppetRequest .+?targetPlusOne=)\d+' '${1}0' 'puppet request'
    Test-TrioRejection host '( puppetRequest .+?sender=)\d+' '${1}0' 'puppet request'
    Test-TrioRejection host ' profile stage=exit saveHook=True' ' profile stage=exit saveHook=False' 'profile guard'
    Test-TrioRejection host ' report bytes=\d+' ' report bytes=1' 'Wrong report sender'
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
    Test-TrioRejection $shell '=Ping for chef(?= \| emote|\] notices=)' '=Taunt' 'English ping prompt'
    Test-TrioRejection $shell 'Costs 50% Fullness' 'Costs 75% Fullness' 'report cost'
    Test-TrioRejection $shell ' overflow=0 ' ' overflow=1 ' 'HUD at'
    if (Select-String -LiteralPath "$temp/$Token-host.log" -CaseSensitive -Pattern ' mark-profile=' -Quiet) {
        Test-TrioRejection host ' mark-send kind=8 ' ' mark-send kind=17 ' 'invalid mark evidence'
        Test-TrioRejection host ' mark-send kind=17 epoch=\d+ to=\d+' ' mark-send kind=17 epoch=0 to=0' 'invalid mark evidence'
        Test-TrioRejection $shell ' mark-rx kind=17 ' ' mark-rx kind=8 ' 'invalid mark evidence'
        Test-TrioRejection $shell ' mark-rx kind=17 bytes=\d+' ' mark-rx kind=17 bytes=1' 'invalid mark evidence'
        Test-TrioRejection $shell '( mark-rx kind=17 bytes=\d+) epoch=\d+' '$1 epoch=0' 'invalid mark evidence'
        Test-TrioRejection $shell ' from=0 actor=' ' from=7 actor=' 'invalid mark evidence'
        Test-TrioRejection $shell ' mark-pin target=\d+' ' mark-pin target=9999999' 'invalid mark evidence'
        Test-TrioRejection $shell ' text=\[Pinged 1\]' ' text=[Pinged 2]' 'invalid mark evidence'
        Test-TrioRejection $shell '\] visible=True' '] visible=False' 'invalid mark evidence'
        Test-TrioRejection $shell ' visible=True cooldown=45 ' ' visible=True cooldown=30 ' 'invalid mark evidence'
        Test-TrioRejection $pilot ' eatSounds=1 ' ' eatSounds=0 ' 'invalid mark evidence'
        Test-TrioRejection $shell ' cooldown=45 waitMs=\d+' ' cooldown=45 waitMs=1' 'Wrong report cooldown'
        foreach ($peer in 'host',$shell) {
            Test-TrioRejection $peer '( mark-cooldown now=\d+ waitMs=)\d+' '${1}1' 'meal changed report deadline'
            Test-TrioRejection $peer '( mark-meal .+? after=)\S+' '${1}00000000' 'missing native meal'
        }
        Test-TrioRejection host ' tones=1 ' ' tones=2 ' 'invalid mark evidence'
        Test-TrioRejection host ' mark-eyes tx data=8 ' ' mark-eyes tx data=4 ' 'invalid mark evidence'
        Test-TrioRejection host ' mark-cue target=\d+' ' mark-cue target=x' 'invalid mark evidence'
        Test-TrioRejection $pilot '( mark-look .+? visible=)True' '$1False' 'invalid mark evidence'
        Test-TrioRejection $shell ' mark-fixed actor=\d+ xyz=[A-F0-9]+' ' mark-fixed actor=0 xyz=0' 'invalid mark evidence'
        Test-TrioRejection host ' movedMm=\d+' ' movedMm=1' 'target never moved'
        Test-TrioRejection host ' mark-jump kind=16' ' mark-jump kind=17' 'invalid mark evidence'
        Test-TrioRejection host ' yaw=\S+ radiusMm=' ' yaw=360 radiusMm=' 'Invalid jump heading'
        Test-TrioRejection host ' yaw=\S+ radiusMm=' ' yaw=-1 radiusMm=' 'Invalid jump heading'
        Test-TrioRejection host ' xyz=[0-9A-F]{24} yaw=' ' xyz=7F8000000000000000000000 yaw=' 'Nonfinite jump position'
        Test-TrioRejection $shell ' driftMm=\d+' ' driftMm=1000' 'chef did not move alone'
        Test-TrioRejection $pilot ' travelMm=\d+' ' travelMm=0' 'chef did not move alone'
        Test-TrioRejection host '( mark-arrived .+? code=)1' '$1x' 'invalid mark evidence'
        Test-TrioRejection host '( mark-arrived .+? until=)\d+' '$1x' 'invalid mark evidence'
        Test-TrioRejection host '( mark-paid .+? mole=)\d+' '$1x' 'invalid mark evidence'
        Test-TrioRejection host '( mark-paid .+? before=)\S+ after=\S+' '${1}3F800000 after=3E800000' 'Wrong report payment'
        Test-TrioRejection host '( mark-paid .+? before=)\S+' '${1}7FC00000' 'Invalid hunger'
        Test-TrioRejection host '( mark-landed .+? after=)\S+' '${1}00000000' 'Landing changed fullness'
        Test-TrioRejection host '( mark-arrived .+? end=)\S+' '${1}000000000000000000000000' 'Receipt differs'
        Test-TrioRejection host '( mark-smoke tx .+? owner=)0' '${1}1' 'invalid mark evidence'
        Test-TrioRejection host '( mark-smoke tx .+? start=)\S+' '${1}000000000000000000000000' 'invalid mark evidence'
        Test-TrioRejection host '([^\r\n]+ mark-paid [^\r\n]+)(\r?\n)([^\r\n]+ mark-send [^\r\n]+)' '$3$2$1' 'wrong report order'
        foreach ($peer in $shell,$pilot) {
            Test-TrioRejection $peer ' mark-eyes rx bytes=30 ' ' mark-eyes rx bytes=29 ' 'invalid mark evidence'
            Test-TrioRejection $peer ' mark-eyes rx bytes=30 from=0' ' mark-eyes rx bytes=30 from=1' 'invalid mark evidence'
            Test-TrioRejection $peer '( mark-eyes rx .+? owner=)\d+' '${1}0' 'invalid mark evidence'
            Test-TrioRejection $peer '( mark-eyes rx .+? role=)\S+' '${1}0000000000000000' 'invalid mark evidence'
            Test-TrioRejection $peer '( mark-eyes rx .+? code=)1' '${1}2' 'invalid mark evidence'
            Test-TrioRejection $peer '( mark-eyes rx .+? until=)\d+' '${1}1' 'invalid mark evidence'
            Test-TrioRejection $peer '( mark-restored .+? until=)\d+' '${1}1' 'invalid mark evidence'
            Test-TrioRejection $peer '( mark-motion .+? red=)True' '$1False' 'invalid mark evidence'
            Test-TrioRejection $peer ' mark-smoke rx bytes=46 ' ' mark-smoke rx bytes=45 ' 'invalid mark evidence'
            Test-TrioRejection $peer ' mark-smoke rx bytes=46 from=0' ' mark-smoke rx bytes=46 from=1' 'invalid mark evidence'
            Test-TrioRejection $peer '( mark-smoke rx .+? epoch=)\d+' '${1}0' 'invalid mark evidence'
            Test-TrioRejection $peer '( mark-smoke rx .+? role=)\S+' '${1}0000000000000000' 'invalid mark evidence'
            Test-TrioRejection $peer '( mark-smoke rx .+? owner=)0' '${1}1' 'invalid mark evidence'
            Test-TrioRejection $peer '( mark-smoke rx .+? code=)2' '${1}1' 'invalid mark evidence'
            Test-TrioRejection $peer '( mark-smoke rx .+? job=)\w+' '$1Chef' 'invalid mark evidence'
            Test-TrioRejection $peer '( mark-smoke rx .+? actor=)\d+' '$1x' 'invalid mark evidence'
            Test-TrioRejection $peer '( mark-smoke rx .+? at=)\d+' '${1}1' 'outside jump window'
            Test-TrioRejection $peer '( mark-smoke rx .+? start=)\S+' '${1}000000000000000000000000' 'invalid mark evidence'
            Test-TrioRejection $peer '( mark-smoke rx .+? end=)\S+' '${1}000000000000000000000000' 'invalid mark evidence'
            Test-TrioRejection $peer ' mark-smoke rx ' ' missing smoke ' 'wrong report order'
            Test-TrioRejection $peer '([^\r\n]+ mark-smoke rx [^\r\n]+)' ('$1' + [Environment]::NewLine + '$1') 'wrong report order'
            Test-TrioRejection $peer '( mark-ready .+? after=)\S+' '${1}3F800000' 'missing replicated report payment'
            Test-TrioRejection $peer '( mark-motion .+? after=)\S+' '${1}3F800000' 'wrong balance across jump'
            Test-TrioRejection $peer ' puffs=2 ' ' puffs=4 ' 'invalid mark evidence'
            Test-TrioRejection $peer ' sounds=\d+' ' sounds=0' 'invalid mark evidence'
        }
        Test-TrioRejection $shell ' lateMs=\d+' ' lateMs=400' 'expiry outside'
        Test-TrioRejection $pilot ' received=0 reports=' ' received=1 reports=' 'invalid mark evidence'
        Test-TrioRejection $pilot ' mark-count ' " mark-rx kind=17 leaked=True`n[Trio17] $pilot t=1 mark-count " 'private data leak'
        if (Select-String -LiteralPath "$temp/$Token-host.log" -CaseSensitive -Pattern ' mark-profile=hit-miss' -Quiet) {
            Test-TrioRejection $shell ' xyz=[0-9A-F]{24} empty=True' ' xyz=000000000000000000000000 empty=True' 'invalid mark evidence'
            Test-TrioRejection $shell 'Pinged your location\.' 'No rats in sight' 'invalid mark evidence'
            Test-TrioRejection $shell 'You need 50% Fullness to ping\.' 'Unavailable' 'hungry hint'
            Test-TrioRejection $shell ' key=mole\.hungry' ' key=mole.empty' 'invalid mark evidence'
            Test-TrioRejection $shell ' behind=True ' ' behind=False ' 'invalid mark evidence'
            Test-TrioRejection $shell '( mark-view .+? xyz=)\S+' '${1}000000000000000000000000' 'Empty ping missed'
            Test-TrioRejection $shell ' OK empty report target behind camera' ' skipped empty view' 'empty camera view'
            Test-TrioRejection host '( mark-denied .+? after=)\S+' '${1}3F800000' 'Wrong hungry refusal'
            Test-TrioRejection host '( mark-snack .+? after=)\S+' '${1}00000000' 'missing native snack'
            Test-TrioRejection host '( mark-cue .+? text=\[按 ).+?( 传送\] visible=True tones=1 phase=2)' '$1报空$2' 'Chef prompt disclosed'
            Test-TrioRejection host ' OK chef landed facing the original ping 2' ' skipped empty jump' 'empty report landing'
        }
    }
    Test-TrioRejection host 'maps=False MVID=' 'maps=True MVID=' 'unexpected plugin set'
    Test-TrioRejection $shell 'maps=False MVID=' ('maps=False MVID=' + ('f' * 32) + ',') 'unexpected plugin set'
    & $checker -Destination $temp -Token $Token | Out-Null
    Write-Output "Trio evidence regression passed. Rejected $count changed samples."
} finally {
    foreach ($file in $files) {
        $path = Join-Path $temp $file
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
    Remove-Item -LiteralPath $temp
}
