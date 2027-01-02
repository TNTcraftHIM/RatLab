#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^pair17_[0-9a-f]{32}$')][string]$Token,
    [switch]$Archive
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
. "$PSScriptRoot/../RatLab.LocalPair/Wire.ps1"
$versionPattern = [regex]::Escape((Get-RatLabVersion))
$check = "$PSScriptRoot/Check-PairEvidence.ps1"
& $check -Destination $Destination -Token $Token -Archive:$Archive

# Change one observation in a temporary copy of a successful run. Require the
# intended diagnostic, so an unrelated read error cannot count as a rejection.
$temp = Join-Path ([IO.Path]::GetTempPath()) ('ratlab-goals-' + [guid]::NewGuid().ToString('N'))
$files = 'pair.json','expanded.json',"$Token-permit","$Token-host.log","$Token-one.log"
$count = 0
function Test-GoalRejection([string]$Role, [string]$Pattern, [string]$Replacement, [string]$Expected) {
    $path = Join-Path $temp "$Token-$Role.log"
    $original = [IO.File]::ReadAllText($path)
    $changed = [regex]::new($Pattern).Replace($original, $Replacement, 1)
    if ($changed -ceq $original) { throw "Missing sample $Pattern" }
    [IO.File]::WriteAllText($path, $changed)
    try { & $check -Destination $temp -Token $Token -Archive:$Archive *> $null }
    catch {
        if (!$_.Exception.Message.Contains($Expected)) { throw }
        $script:count++
        return
    }
    finally { [IO.File]::WriteAllText($path, $original) }
    throw "Incorrectly accepted $Pattern"
}
New-Item -Path $temp -ItemType Directory | Out-Null
try {
    foreach ($file in $files) { Copy-Item -LiteralPath "$Destination/$file" -Destination $temp }
    & $check -Destination $temp -Token $Token -Archive:$Archive *> $null
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.24 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.25 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.26 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.27 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.28 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.29 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.30 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.31 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.32 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.33 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.34 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.35 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.36 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.37 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.38 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.39 modules=' 'expected exactly one ^version='
    if (Select-String -LiteralPath "$temp/$Token-host.log" -Pattern ' r=0 scenario=Sinks$' -Quiet) {
        Test-GoalRejection one 'scenario=Sinks' 'scenario=Expanded' 'Peers disagree on 0-scenario'
        Test-GoalRejection one 'enabled=32 lock=3 priority=1' 'enabled=32 lock=3 priority=0' 'POOL step=1 enabled=32'
        Test-GoalRejection host 'ordinary=\d+ pool=32' 'ordinary=1 pool=32' 'Expected an ordinary miss'
        Test-GoalRejection one '12,1006,7,3' '12,7,1006,3' 'Invalid faucet identity'
        Test-GoalRejection one 'SINK-PAUSE mask=2' 'SINK-PAUSE mask=3' 'Invalid faucet interruption'
        Test-GoalRejection host 'SINK-EDGE mask=3' 'SINK-EDGE mask=1' 'Wrong faucet toggle order'
        Test-GoalRejection host '(SINK-TIME before=\d+ after=\d+ total=)\d+' '${1}7500' 'Incorrect faucet time budget'
        Test-GoalRejection one 'SINK-PAGE step=single mask=1 seconds=0' 'SINK-PAGE step=single mask=1 seconds=1' 'Wrong faucet book'
        Test-GoalRejection one 'short=两边都在放水 · 2/8 秒' 'short=两边都在放水 · 2/7 秒' 'Wrong faucet book'
        Test-GoalRejection one 'SINK-LOCK n=1 until=\d+' 'SINK-LOCK n=1 until=0' 'Invalid frozen faucet state'
        Test-GoalRejection host 'mask=0 seconds=8 points=2' 'mask=0 seconds=7 points=2' 'Invalid frozen faucet state'
        Test-GoalRejection one 'SINK-USE step=first index=0 mm=\d+' 'SINK-USE step=first index=0 mm=850' 'Wrong faucet reach'
        Test-GoalRejection host 'INPUT station=OpenFaucetInteractable id=\d+' 'INPUT station=OpenFaucetInteractable id=999999' 'Unexpected OpenFaucetInteractable'
        Test-GoalRejection host 'id=1006 left=1 actor=one' 'id=1006 left=1 actor=host' 'Wrong faucet award 1'
        Test-GoalRejection one 'goals=3 stars=0 awards=3' 'goals=3 stars=0 awards=4' 'END result'
        Test-GoalRejection one 'locks=2 invalid=0' 'locks=1 invalid=0' 'Invalid faucet wire'
        Test-GoalRejection host 'faucets, actor and time cleared' 'faucet leaked' 'expected exactly one ^OK faucets,'
        Write-Host "Rejected $count changed faucet observations for $Token. Original logs untouched."
        return
    }
    if (Select-String -LiteralPath "$temp/$Token-host.log" -Pattern ' r=0 scenario=Pour$' -Quiet) {
        Test-GoalRejection one 'scenario=Pour' 'scenario=Expanded' 'Peers disagree on 0-scenario'
        Test-GoalRejection host 'enabled=16 lock=3' 'enabled=8 lock=3' 'POOL step=1 enabled=16'
        Test-GoalRejection one '7,12,1005,3' '7,12,3,1005' 'Invalid pour identity'
        Test-GoalRejection host 'stock=7,12,5,3' 'stock=7,12,5,11' 'POUR-DRAW stock='
        Test-GoalRejection one 'POUR-LOCK n=1 until=\d+ marks=0' 'POUR-LOCK n=1 until=0 marks=1' 'Invalid pour lock 1'
        Test-GoalRejection one 'POUR-LOCK n=2 until=\d+' 'POUR-LOCK n=2 until=1' 'Stale pour lock'
        Test-GoalRejection one 'short=开着 1 个酒头 · (\d+) 格，85～100 格全关' 'short=吧台接酒 $1 格 · 开着 1 个酒头' 'Wrong pour task pages'
        Test-GoalRejection host 'plan=吧台接酒 \d+ 格' 'plan=吧台接酒 85 格' 'Wrong pour task pages'
        Test-GoalRejection one 'short=快关酒头，还剩 1 个' 'short=快关酒头，还剩 2 个' 'Wrong pour task pages'
        Test-GoalRejection host '超量时全关会清零 short=' 'short=' 'Wrong pour rescue page'
        Test-GoalRejection one 'short=对准酒流喝一口 · \d+ 格' 'short=对准酒流喝一口 · 95 格' 'Wrong pour rescue page'
        Test-GoalRejection host 'POUR-SIP before=\d+' 'POUR-SIP before=85' 'Invalid pour rescue'
        Test-GoalRejection one 'drunk=200 points=2' 'drunk=400 points=2' 'Invalid pour rescue'
        Test-GoalRejection one 'POUR-CLOSE marks=\d+' 'POUR-CLOSE marks=101' 'Wrong pour close'
        Test-GoalRejection host 'by=chef points=2' 'by=rat points=2' 'Wrong pour close'
        Test-GoalRejection one 'AIM station=BeerTapInteractable' 'AIM station=Unknown' 'Wrong pour aim'
        Test-GoalRejection host 'INPUT station=AlcoholInteractable id=\d+' 'INPUT station=AlcoholInteractable id=999999' 'Unexpected AlcoholInteractable'
        Test-GoalRejection one 'id=1005 left=0 actor=host' 'id=1005 left=0 actor=one' 'Wrong pour award 2'
        Test-GoalRejection host 'goals=3 stars=0 awards=3' 'goals=4 stars=0 awards=4' 'END result'
        Test-GoalRejection one 'locks=2 levels=\d+' 'locks=2 levels=0' 'Invalid pour wire'
        Test-GoalRejection one 'bar, cup and actor released' 'bar not released' 'expected exactly one ^OK bar,'
        Write-Host "Rejected $count changed pour observations for $Token. Original logs untouched."
        return
    }
    if (Select-String -LiteralPath "$temp/$Token-host.log" -Pattern ' r=0 scenario=Candles$' -Quiet) {
        . "$PSScriptRoot/Test-CandleEvidence.ps1"
        Write-Host "Rejected $count changed candle observations for $Token. Original logs untouched."
        return
    }
    if (Select-String -LiteralPath "$temp/$Token-host.log" -Pattern ' r=0 scenario=Native$' -Quiet) {
        Test-GoalRejection one 'scenario=Native' 'scenario=Expanded' 'Peers disagree on 0-scenario'
        Test-GoalRejection one 'RULES roles=0 tasks=1' 'RULES roles=1 tasks=1' 'RULES roles=0'
        Test-GoalRejection host 'phase=2 features=7' 'phase=1 features=7' 'Invalid task frame'
        Test-GoalRejection one 'phase=2 features=7' 'phase=2 features=5' 'Invalid task frame'
        Test-GoalRejection host '(MATH questions=[^\r\n]*?)/' '${1}+' 'Wrong computer mode'
        Test-GoalRejection one 'same untouched computer question' 'changed computer question' 'same untouched computer question'
        Test-GoalRejection one 'NATIVE wires order=\d+' 'NATIVE wires order=0' 'Wrong physical cable'
        Test-GoalRejection host 'sequence=\d{4}' 'sequence=9999' 'Wrong physical cable'
        Test-GoalRejection one 'colors=3012' 'colors=1230' 'Wrong physical cable'
        Test-GoalRejection one ' geometry=' ' geometry=extra;' 'Missing cable geometry'
        Test-GoalRejection host 'redbroken/CablePurple@' 'redbroken/CableRed@' 'Incorrect intact, cut or copper material'
        Test-GoalRejection one '/copper@' '/CableGreen@' 'Incorrect intact, cut or copper material'
        Test-GoalRejection one 'path=\d broken=\d+' 'path=9 broken=0' 'NATIVE bite-0'
        Test-GoalRejection host 'broken=15' 'broken=7' 'NATIVE bite-3'
        Test-GoalRejection one 'RESET wires=16' 'RESET wires=0' 'RESET wires='
        Test-GoalRejection host 'CHOICE epoch=\d+' 'CHOICE epoch=0' 'CHOICE epoch='
        Test-GoalRejection host 'NATIVE bite-0 color=\d' 'NATIVE bite-0 color=8' 'NATIVE bite-0'
        Test-GoalRejection one 'slot=\d masks=15,15' 'slot=5 masks=15,15' 'Missing safe paper'
        Test-GoalRejection host 'compact=0 scout=0' 'compact=1 scout=0' 'leaked clue'
        Test-GoalRejection one 'compact=0 scout=0' 'compact=0 scout=1' 'leaked clue'
        Test-GoalRejection host 'chef=0 keys=9' 'chef=0 keys=0' 'Incorrect safe hint visibility'
        Test-GoalRejection host 'sum=0 card=' 'sum=9 card=' 'Incorrect safe hint visibility'
        Test-GoalRejection one 'NATIVE refill-1 ' 'NATIVE no-refill ' 'NATIVE refill-1'
        Test-GoalRejection one 'durationMs=\d+' 'durationMs=1' 'Incorrect bottle time'
        Test-GoalRejection host 'elapsedMs=\d+' 'elapsedMs=99999' 'Invalid bottle progress'
        Test-GoalRejection host 'PUSH-TIME elapsedMs=\d+' 'PUSH-TIME elapsedMs=99999' 'Wrong remaining push time'
        Test-GoalRejection one 'PUSH-END resumed=\d+' 'PUSH-END resumed=0' 'resume incorrect'
        Test-GoalRejection one 'key=Hold ' 'key=' 'Missing held bottle prompt'
        Test-GoalRejection host 'AIM station=PushableBottle' 'AIM station=Unknown' 'Missing held bottle prompt'
        Test-GoalRejection one '(AIM station=SafeButtonInteractable .*? key=)' '${1}Hold ' 'Missing instant prompt for SafeButtonInteractable'
        Test-GoalRejection host 'INPUT station=SafeButtonInteractable id=\d+' 'INPUT station=SafeButtonInteractable id=999999' 'Unexpected SafeButtonInteractable'
        Test-GoalRejection one 'INPUT station=CutCableInteractable id=\d+' 'INPUT station=CutCableInteractable id=999999' 'Unexpected CutCableInteractable'
        Test-GoalRejection host 'titleAndCredit=True' 'titleAndCredit=False' 'Bad native award'
        Test-GoalRejection one 'RESET wires=\d+ order=0' 'RESET wires=16 order=1' 'RESET wires='
        Test-GoalRejection host 'r=3 TASKWIRE frames=0' 'r=3 TASKWIRE frames=2' 'Invalid task frame'
        Test-GoalRejection one 'r=4 PASS' 'r=4 FAIL' 'one errors'
        Write-Host "Rejected $count changed observations for $Token. Original logs untouched."
        return
    }
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.43 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.44 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.45 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.46 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.47 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.48 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.49 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.50 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.51 modules=' 'expected exactly one ^version='
    Test-GoalRejection one "version=$versionPattern modules=" 'version=0.0.52 modules=' 'expected exactly one ^version='
    Test-GoalRejection host 'cage timing defaults on' 'cage timing defaults off' 'cage timing defaults on'
    Test-GoalRejection host 'goal lock defaults on and uses the fixed 30s base' 'goal lock defaults off, only the host sets 3 seconds at 7 rats' 'Wrong goal lock defaults'
    Test-GoalRejection one 'fixed 30s base' 'fixed 3s base' 'Wrong goal lock defaults'
    Test-GoalRejection one 'remains inactive in tasks-only rounds' 'active in tasks-only rounds' 'remains inactive in tasks-only rounds'
    Test-GoalRejection host 'Tarot and Gambler default on' 'Tarot and Gambler default off' 'Tarot and Gambler default on'
    $advancedPattern = "channel=ratlab\.advanced\.$versionPattern"
    foreach ($old in 39,42,43,44,45,46,47,48,49,50,51,52,53) {
        Test-GoalRejection host $advancedPattern "channel=ratlab.advanced.v$old" 'expected exactly one ^channel='
    }
    Test-GoalRejection one $advancedPattern 'channel=ratlab.advanced.0.0.55' 'expected exactly one ^channel='
    Test-GoalRejection host "State:$($RatLabWire.State)" "State:$($RatLabWire.State - 1)" 'expected exactly one ^channel='
    Test-GoalRejection one "Tasks:$($RatLabWire.Tasks)" "Tasks:$($RatLabWire.Tasks + 1)" 'expected exactly one ^channel='
    # Every live scenario checks the request, the chef's count update and the sound message.
    Test-GoalRejection host "Kick:$($RatLabWire.Kick)," 'Kick:25,' 'expected exactly one ^channel='
    Test-GoalRejection one "KickCounts:$($RatLabWire.KickCounts)," '' 'expected exactly one ^channel='
    Test-GoalRejection one "SabotageSound:$($RatLabWire.SabotageSound)," '' 'expected exactly one ^channel='
    Test-GoalRejection one "settings=$RatLabSettings" "settings=$($RatLabSettings - 1)" 'expected exactly one ^channel='
    if (Select-String -LiteralPath "$temp/$Token-host.log" -Pattern ' r=0 scenario=Kick$' -Quiet) {
        . "$PSScriptRoot/Test-KickEvidence.ps1"
        Write-Host "Rejected $count changed Kick observations for $Token. Original logs untouched."
        return
    }
    if (Select-String -LiteralPath "$temp/$Token-host.log" -Pattern ' r=0 scenario=Kitchen$' -Quiet) {
        . "$PSScriptRoot/Test-KitchenEvidence.ps1"
        Write-Host "Rejected $count changed Kitchen observations for $Token. Original logs untouched."
        return
    }
    Test-GoalRejection host 'one rat uses a 27-second lock' 'one rat uses a three-second lock' 'Wrong one-rat lock'
    Test-GoalRejection host 'r=2 OK one rat uses a 27-second lock' 'r=1 OK one rat uses a 27-second lock' 'Wrong one-rat lock'
    Test-GoalRejection one 'r=1 OK real actors and native restaurant' 'r=1 OK one rat uses a 27-second lock' 'Wrong one-rat lock'
    # Both scenarios encode absolute server deadlines as double-precision bit patterns.
    $firstLock = Select-String -LiteralPath "$temp/$Token-host.log" -Pattern '\[Expanded39\] host r=1 (?:RELIGHT-)?LOCK n=1 until=(\d+)'
    $firstDeadline = [BitConverter]::Int64BitsToDouble([long]$firstLock.Matches[0].Groups[1].Value)
    $tooSoon = [BitConverter]::DoubleToInt64Bits($firstDeadline + 3)
    $infinite = [BitConverter]::DoubleToInt64Bits([double]::PositiveInfinity)
    $otherDeadline = [BitConverter]::DoubleToInt64Bits($firstDeadline + 1)
    Test-GoalRejection host 'LOCK n=2 until=\d+' "LOCK n=2 until=$tooSoon" 'Invalid one-rat lock deadline'
    Test-GoalRejection one 'LOCK n=1 until=\d+' "LOCK n=1 until=$infinite" 'Invalid one-rat lock deadline'
    if (Select-String -LiteralPath "$temp/$Token-host.log" -Pattern ' r=0 scenario=Relight$' -Quiet) {
        . "$PSScriptRoot/Test-RelightEvidence.ps1"
        Write-Host "Rejected $count changed observations for $Token. Original logs untouched."
        return
    }
    Test-GoalRejection one 'enabled=64 lock=30' 'enabled=4 lock=30' 'Unexpected lobby selection'
    Test-GoalRejection host 'enabled=67 lock=30' 'enabled=3 lock=30' 'Unexpected lobby selection'
    Test-GoalRejection one 'enabled=0 lock=30' 'enabled=1 lock=30' 'Unexpected lobby selection'
    Test-GoalRejection one 'step=2 enabled=1 ' 'step=4 enabled=1 ' 'Unexpected lobby selection'
    Test-GoalRejection host 'lock=30 retired=0' 'lock=3 retired=0' 'Unexpected lobby selection'
    Test-GoalRejection one 'lock=30 retired=0' 'lock=27 retired=0' 'Unexpected lobby selection'
    Test-GoalRejection one '1008,1009,1010,1011 draws=' '1008,1010,1011 draws=' 'REGISTRY service='
    Test-GoalRejection host 'scenario=Expanded' 'scenario=Sinks' 'Archived experiments require -Archive'
    Test-GoalRejection host 'PRESET retired=8' 'PRESET retired=0' 'PRESET retired=8'
    Test-GoalRejection one 'PRESET retired=0 bound=0' 'PRESET retired=0 bound=1' 'PRESET retired=0'
    Test-GoalRejection one 'lock=30 retired=0' 'lock=30 retired=1' 'Unexpected lobby selection'
    Test-GoalRejection host 'same lobby task options options-1' 'different lobby task options' 'same lobby task options options-1'
    Test-GoalRejection host 'pool=3 canClog=False' 'pool=3 canClog=True' 'Invalid draw'
    Test-GoalRejection host 'pool=3 canClog=True' 'pool=63 canClog=True' 'Invalid draw'
    Test-GoalRejection one '1001,12,7,0' '1001,12,7,1002' 'Invalid actor'
    foreach ($goal in 1003..1011) {
        Test-GoalRejection host '1001,1002,7,3' "1001,1002,$goal,3" 'Invalid actor'
    }
    Test-GoalRejection host '(pool=3 canClog=True nearby=\d+ spawned=)\d+' '$1x' 'Invalid draw'
    Test-GoalRejection host '(pool=3 canClog=True nearby=\d+ spawned=)\d+' '${1}9' 'Invalid supply'
    Test-GoalRejection one 'BOOK step=initial' 'BOOK step=absent' 'BOOK step=initial'
    Test-GoalRejection one '打开储藏室的微波炉 1/2' '打开储藏室的微波炉 1/2 差异' 'Peers disagree on 1-oven'
    Test-GoalRejection host '微波炉位置：厨房、储藏室' '微波炉位置：储藏室' 'Wrong task text'
    Test-GoalRejection one 'BOOK step=oven progress=259' 'BOOK step=oven progress=258' 'BOOK step=oven'
    Test-GoalRejection one '用厕纸团堵住女厕马桶 2/4' '用厕纸团堵住女厕马桶 1/4' 'Wrong task text'
    Test-GoalRejection host '男 0/4 女 0/4~' '男 0/4 女 0/4~<i>厕纸团位置：卫生间</i>~' 'Wrong toilet text at initial'
    Test-GoalRejection one '女厕马桶 0/4 <size' '女厕马桶 0/4~厕纸团位置：卫生间 <size' 'Wrong toilet text at paper-4'
    Test-GoalRejection host '(selected=8 ids=)(\d+),\d+' '$1$2,$2' 'Duplicate paper ID'
    Test-GoalRejection one '(DROP n=2 side=M paper=)\d+' '${1}999999' 'Wrong drop or credit 2'
    Test-GoalRejection host 'DROP n=4 side=M' 'DROP n=4 side=F' 'Wrong drop or credit 4'
    Test-GoalRejection one '(DROP n=7 side=F paper=\d+ points=)1' '${1}2' 'Wrong drop or credit 7'
    Test-GoalRejection host 'stock=0,0' 'stock=1,0' 'Wrong drop or credit 1'
    Test-GoalRejection one 'LOCK n=1 until=\d+' "LOCK n=1 until=$otherDeadline" 'Peers disagree on 1-lock-1'
    Test-GoalRejection one 'frozenMs=\d+' 'frozenMs=400' 'Bad lock'
    Test-GoalRejection host 'frozenMs=\d+' 'frozenMs=3000' 'Bad lock'
    Test-GoalRejection host 'packed=6404 frozenMs=' 'packed=71940 frozenMs=' 'Invalid frozen progress'
    Test-GoalRejection host 'durationMs=10000' 'durationMs=12500' 'NATIVE bottle'
    Test-GoalRejection one 'locks=2 features=0' 'locks=1 features=0' 'Invalid guest wire evidence'
    Test-GoalRejection one 'locks=2 features=0' 'locks=2 features=7' 'Invalid guest wire evidence'
    Test-GoalRejection one 'locks=2 features=0' 'locks=2 features=16' 'Invalid guest wire evidence'
    Test-GoalRejection host 'PushableBottle id=\d+' 'PushableBottle id=999999' 'Unexpected PushableBottle'
    Test-GoalRejection one '10,15,20,25 invalid=0' '10,15,25 invalid=0' 'Invalid guest wire evidence'
    Test-GoalRejection one 'actor=one titleAndCredit' 'actor=host titleAndCredit' 'Bad award'
    Test-GoalRejection host 'titleAndCredit=True' 'titleAndCredit=False' 'Bad award'
    Test-GoalRejection host 'goals=3 stars=0 awards=3' 'goals=3 stars=0 awards=4' 'END result'
    Test-GoalRejection one 'MicrowaveTimerInteractable id=\d+' 'MicrowaveTimerInteractable id=999999' 'Unexpected MicrowaveTimerInteractable'
    Test-GoalRejection host 'PickUpInteractable id=\d+' 'PickUpInteractable id=999999' 'Unexpected PickUpInteractable'
    Test-GoalRejection one '(BigRotatingDoorInteractable id=\d+ owner=)1' '${1}0' 'Unexpected BigRotatingDoorInteractable'
    Test-GoalRejection one 'r=2 identity=\d+' 'r=2 identity=0' 'Invalid actor'
    Test-GoalRejection one 'r=3 PASS' 'r=3 FAIL' 'one errors'
    Write-Host "Rejected $count changed observations for $Token. Original logs untouched."
}
finally {
    foreach ($file in $files) {
        $path = Join-Path $temp $file
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
    Remove-Item -LiteralPath $temp
}
