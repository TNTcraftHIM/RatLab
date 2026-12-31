#Requires -Version 7.0
# Offline regression. Generate only the records consumed by the checker.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Release.ps1"
$checker = "$PSScriptRoot/Check-PairEvidence.ps1"
$version = Get-RatLabVersion
$advancedChannel = "ratlab.advanced.$version"
$token = 'pair17_fixture'
$moduleIds = ('a','b','c','d' | ForEach-Object { $_ * 32 }) -join ','
$gameId = 'e' * 32
$rejected = 0
function New-PairLog([string]$Role) {
    $isHost = $Role -eq 'host'
    $prefix = "[Pair17] role=$Role"
    "$prefix round=0 t=1 boot token=$token batch=True timeout=240 transport=127.0.0.1:27841"
    "$prefix round=0 t=1 OK fighter default 8 and duel stun default 15 respect local presets"
    "$prefix round=0 t=1 OK MoveEmptyCage defaults on and respects the host opt-out"
    "$prefix round=0 t=1 OK cage timing defaults on but follows the local role switch before play"
    "$prefix round=0 t=1 MVID=$moduleIds assemblyCSharp=$gameId channel=$advancedChannel payload=383 frame=379 report=32 tuning=67 sight=29 tasks=33 rats=11 chefs=8 tarot=14 gambler=8 tarotPackets=28/39 gamblePackets=16/54 puppetAim=52 bowl=23 actionBytes=5 afterlife=5 care=30 snare=17 cageReport=21 trapEffects=13/24/25/26 plugins=$version"
    foreach ($round in 1..3) {
        $line = "$prefix round=$round t=$round"
        $epoch = @(4294967295, 27, 108)[$round - 1]
        $guest = if ($round -eq 3) { 2 } else { 1 }
        $local = if ($isHost) { 0 } else { $guest }
        $api = if ($isHost) { $round } else { 0 }
        $owners = if ($round -eq 2) { "chef=6/0 rat=5/$guest" } else { "chef=6/$guest rat=5/0" }
        if ($round -ne 2) { "$line FMOD=NOSOUND paused=True gfx=Direct3D12" }
        if ($isHost -eq ($round -eq 2)) {
            $actor, $job, $wire, $requests, $visual = 6, 'Chef style=Cloak', '4 style=2', 3, 0
        } else {
            $actor, $job, $wire, $requests, $visual = 5, 'Scout style=Listen', '1 style=0', 0, 15
        }
        if ($isHost) {
            $traffic = "remoteActions=$(3 - $requests) frames=0 wirePhases=0"
        } else {
            $traffic = 'remoteActions=0 frames=16 wirePhases=15'
            "$line first accepted bytes=383 epoch=$epoch sender=0 actor=$actor job=$wire layout=3078 cloak=0 fighterTugs=12 refillDelay=6/0 glide=25/45 puppet=7/13/27 hunt=11/32/14 cloakTuning=8/15/15/65/30 duel=10/3/15 exile=30/20 wisp=10/15 mole=30/10/25 warning=5 listen=25/6/4/12/5 huntTiming=30/15 patrol=16/28 gunRecallCd=137 tarotCd=43 gamble=9/7/53 gunRecallUntil=0 moleOwnerPlusOne=0 trapMeters=-1 features=24 cageMultiplier=0"
            if ($round -eq 2) { "$line scan reserveUs=2500000 waitUs=0 delayUs=6000000 laterUs=5600000" }
        }
        "$line OK host fighter and duel settings preserve the local preset"
        "$line match epoch=$epoch api=$api host=$isHost local=$local actor=$actor job=$job $owners layout=3078"
        $number = @('0123456789','9876543210','0246813579')[$round - 1]
        "$line phone target=$number note=$number"
        "$line OK both peers use host phone and cage timing"
        $readySent = [int](!$isHost -and $requests -eq 3)
        $readyReceived = [int]($isHost -and $requests -eq 0)
        "$line choice readySent=$readySent readyReceived=$readyReceived"
        if ($readySent) { "$line request action=4 epoch=$epoch sender=$guest valid=True" }
        if ($readyReceived) { "$line RX action=4 bytes=5 epoch=$epoch sender=$guest valid=True" }
        foreach ($i in 1..3) {
            if ($requests) { "$line request action=0 epoch=$epoch sender=$local valid=True" }
            if ($readyReceived) { "$line RX action=0 bytes=5 epoch=$epoch sender=$guest valid=True" }
        }
        $leave = if ($round -eq 1) { 23500000 } else { 12500000 }
        $shown = $leave + 1500000
        $again = $shown + 8150000
        $shake = if ($requests) { 0 } else { 135000 }
        "$line walk phase=None created=1 shakes=1 delta=$shake expected=$shake matched=True"
        "$line walk phase=Entering created=1 shakes=1 delta=$shake expected=$shake matched=True"
        $keys = 'Entering1','Entering2','Leaving1','Leaving2','Leaving3','Entering1','Entering2'
        foreach ($i in 0..6) {
            if ($i -eq 2) {
                "$line transition phase=Hidden cycle=1 start=10000000 duration=1520000"
                "$line walk phase=Hidden created=0 shakes=0 delta=0 expected=0 matched=True"
                "$line walk phase=Leaving created=1 shakes=1 delta=$shake expected=$shake matched=True"
            }
            if ($i -eq 5) {
                "$line transition phase=None cycle=1 start=$leave duration=1530000"
                if ($requests) { "$line recovery sample=0 age=80000 wait=7980000 cd=8000000" }
                "$line OK early sprint rejected 0"
                if ($requests) { "$line recovery sample=7 age=7020000 wait=1180000 cd=8000000" }
                "$line OK early sprint rejected 7"
                "$line OK no deferred sprint on recovery"
            }
            $at = @(10000000,10000000,$leave,$leave,$leave,$again,$again)[$i]
            $elapsed = @(20000,770000,20000,520000,1020000,20000,770000)[$i]
            "$line chime index=$($i+1) key=$($keys[$i]) start=$at elapsed=$elapsed sourceUm=10 params=True created=1 shakes=0 matched=True"
        }
        "$line transition phase=Hidden cycle=2 start=$again duration=1510000"
        "$line reentry start=$again visible=$shown gap=8150000"
        "$line music mask=$(if ($requests) { 0 } else { 1023 }) errors=0"
        "$line evidence requests=$requests $traffic wireErrors=0 visual=$visual beats=Entering1,Entering2,Leaving1,Leaving2,Leaving3,Entering1,Entering2 created=7 shakes=0 bells=7 leaks=0 taskRings=0->0"
        "$line ROUND END epoch=$epoch localErrors=0 peerErrors=0"
        if ($round -ge 2) { "$line OK closed connection drops NGO bindings and previous epoch" }
    }
    "$prefix round=3 t=4 CHECKS count=148 errors=0 exit=completed"
}

function Test-Rejection([string]$Side, [string]$From, [string]$To, [string]$Expected) {
    $original = Get-Content -LiteralPath $Side -Raw
    if (!$original.Contains($From)) { throw "Missing sample: $From" }
    try {
        Set-Content -LiteralPath $Side -Value $original.Replace($From, $To) -NoNewline
        & $checker @logs | Out-Null
    } catch {
        if (!$_.Exception.Message.Contains($Expected)) { throw }
        $script:rejected++
        return
    } finally {
        Set-Content -LiteralPath $Side -Value $original -NoNewline
    }
    throw "Accepted invalid evidence: $From -> $To"
}

$logs = @{ HostLog = (New-TemporaryFile).FullName; GuestLog = (New-TemporaryFile).FullName; Token = $token; PluginVersion = $version }
try {
    New-PairLog 'host' | Set-Content -LiteralPath $logs.HostLog
    New-PairLog 'one' | Set-Content -LiteralPath $logs.GuestLog
    & $checker @logs | Out-Null
    Test-Rejection $logs.HostLog "MVID=$moduleIds" 'MVID=' 'host wrong wire version or missing module IDs'
    Test-Rejection $logs.GuestLog "assemblyCSharp=$gameId" 'assemblyCSharp=e' 'one wrong wire version or missing module IDs'
    Test-Rejection $logs.HostLog 'chef=6/1 rat=5/0' 'chef=5/1 rat=5/0' 'host round 1 chef and rat share an actor'
    $completed = 'CHECKS count=148 errors=0 exit=completed'
    $failed = '[Pair17] role=one round=3 t=5 CHECKS count=149 errors=1 exit=aborted'
    Test-Rejection $logs.GuestLog $completed "$completed`n$failed" 'one missing unique successful completion'
    foreach ($old in 14..16 + 42 + (44..53)) {
        Test-Rejection $logs.HostLog $advancedChannel "ratlab.advanced.v$old" 'host wrong wire version'
    }
    foreach ($old in 23..53) {
        Test-Rejection $logs.GuestLog $advancedChannel "ratlab.advanced.v$old" 'one wrong wire version'
    }
    Test-Rejection $logs.HostLog $advancedChannel 'ratlab.advanced.0.0.55' 'host wrong wire version'
    Test-Rejection $logs.GuestLog $advancedChannel "ratlab.advanced.$($version.Replace('.','x'))" 'one wrong wire version'
    Test-Rejection $logs.GuestLog 'payload=383 frame=379 report=32' 'payload=185 frame=181' 'one wrong wire version'
    foreach ($size in 218,236,234,300,345,369,378,379,382,384,400,401,402,404,405,406) {
        Test-Rejection $logs.GuestLog 'payload=383 frame=379' "payload=$size frame=$($size - 4)" 'one wrong wire version'
    }
    Test-Rejection $logs.HostLog 'frame=379' 'frame=375' 'host wrong wire version'
    Test-Rejection $logs.HostLog 'frame=379' 'frame=397' 'host wrong wire version'
    Test-Rejection $logs.HostLog 'report=32' 'report=28' 'host wrong wire version'
    Test-Rejection $logs.GuestLog 'sight=29' 'sight=28' 'one wrong wire version'
    Test-Rejection $logs.GuestLog 'tasks=33' 'tasks=401' 'one wrong wire version'
    Test-Rejection $logs.GuestLog 'tasks=33' 'tasks=405' 'one wrong wire version'
    Test-Rejection $logs.HostLog 'rats=11' 'rats=10' 'host wrong wire version'
    Test-Rejection $logs.HostLog 'rats=11' 'rats=12' 'host wrong wire version'
    Test-Rejection $logs.GuestLog 'chefs=8' 'chefs=7' 'one wrong wire version'
    Test-Rejection $logs.GuestLog 'chefs=8' 'chefs=9' 'one wrong wire version'
    Test-Rejection $logs.HostLog 'tarot=14' 'tarot=15' 'host wrong wire version'
    Test-Rejection $logs.GuestLog 'gambler=8' 'gambler=9' 'one wrong wire version'
    Test-Rejection $logs.HostLog 'tarotPackets=28/39' 'tarotPackets=30/28' 'host wrong wire version'
    Test-Rejection $logs.GuestLog 'tarotPackets=28/39' 'tarotPackets=28/30' 'one wrong wire version'
    Test-Rejection $logs.HostLog 'tarotPackets=28/39' 'tarotPackets=28/35' 'host wrong wire version'
    Test-Rejection $logs.HostLog 'respects the host opt-out' 'overrides the host opt-out' 'host incorrect empty cage preset'
    Test-Rejection $logs.GuestLog 'MoveEmptyCage defaults on' 'MoveEmptyCage defaults off' 'one incorrect empty cage preset'
    Test-Rejection $logs.HostLog 'cage timing defaults on' 'cage timing defaults off' 'host incorrect cage timing preset'
    Test-Rejection $logs.GuestLog 'follows the local role switch' 'ignores the local role switch' 'one incorrect cage timing preset'
    Test-Rejection $logs.HostLog 'both peers use host phone and cage timing' 'only phone' 'host round 1 wrong active feature flags'
    Test-Rejection $logs.GuestLog 'care=30 snare=17' 'care=26 snare=17' 'one wrong wire version'
    Test-Rejection $logs.HostLog 'care=30 snare=17' 'care=30 snare=13' 'host wrong wire version'
    foreach ($size in '12','17','20','22','21/12') {
        Test-Rejection $logs.HostLog 'cageReport=21' "cageReport=$size" 'host wrong wire version'
    }
    foreach ($effects in '12/24/25/26','13/23/25/26','13/24/26/25','13/24/25/25') {
        Test-Rejection $logs.GuestLog 'trapEffects=13/24/25/26' "trapEffects=$effects" 'one wrong wire version'
    }
    Test-Rejection $logs.GuestLog 'gamblePackets=16/54' 'gamblePackets=5/27' 'one wrong wire version'
    foreach ($sizes in '9/31','9/54','16/31','12/50','15/54','17/54','16/53','16/55','54/16') {
        Test-Rejection $logs.HostLog 'gamblePackets=16/54' "gamblePackets=$sizes" 'host wrong wire version'
    }
    Test-Rejection $logs.HostLog 'RX action=4 bytes=5' 'RX action=4 bytes=16' 'invalid incoming actions'
    foreach ($size in 8,40,48,51,53) {
        Test-Rejection $logs.HostLog 'puppetAim=52' "puppetAim=$size" 'host wrong wire version'
    }
    Test-Rejection $logs.GuestLog 'bowl=23' 'bowl=22' 'one wrong wire version'
    Test-Rejection $logs.GuestLog 'puppetAim=52 bowl=23 ' '' 'one wrong wire version'
    Test-Rejection $logs.HostLog 'actionBytes=5' 'actionBytes=6' 'host wrong wire version'
    Test-Rejection $logs.GuestLog 'afterlife=5' 'afterlife=0' 'one wrong wire version'
    Test-Rejection $logs.HostLog 'afterlife=5' 'afterlife=4' 'host wrong wire version'
    Test-Rejection $logs.HostLog 'RX action=0 bytes=5' 'RX action=0 bytes=52' 'invalid incoming actions'
    foreach ($size in 37,38,61,62,63,66,68,71,72) {
        Test-Rejection $logs.HostLog 'tuning=67' "tuning=$size" 'host wrong wire version'
    }
    foreach ($size in 39,63,64,66,68,69,72,73) {
        Test-Rejection $logs.GuestLog 'tuning=67' "tuning=$size" 'one wrong wire version'
    }
    Test-Rejection $logs.HostLog 'readyReceived=1' 'readyReceived=2' 'invalid ready count'
    Test-Rejection $logs.GuestLog 'readySent=1' 'readySent=0' 'invalid ready count'
    Test-Rejection $logs.HostLog 'RX action=4 bytes=5' 'RX action=1 bytes=5' 'invalid incoming actions'
    Test-Rejection $logs.HostLog 'RX action=4 bytes=5' 'RX action=5 bytes=5' 'invalid incoming actions'
    Test-Rejection $logs.HostLog 'RX action=0 bytes=5' 'RX action=5 bytes=5' 'invalid incoming actions'
    Test-Rejection $logs.HostLog 'RX action=4 bytes=5 epoch=108 sender=2' 'RX action=4 bytes=5 epoch=108 sender=1' 'invalid incoming actions'
    Test-Rejection $logs.HostLog 'RX action=4 bytes=5 epoch=108' 'RX action=4 bytes=5 epoch=27' 'invalid incoming actions'
    Test-Rejection $logs.HostLog 'RX action=0 bytes=5' 'RX action=4 bytes=5' 'invalid incoming actions'
    Test-Rejection $logs.HostLog 'RX action=0 bytes=5' 'RX action=0 bytes=8' 'invalid incoming actions'
    Test-Rejection $logs.GuestLog 'request action=4' 'request action=0' 'invalid local actions'
    Test-Rejection $logs.GuestLog 'request action=4' 'request action=5' 'invalid local actions'
    Test-Rejection $logs.HostLog 'request action=0' 'request action=5' 'invalid local actions'
    Test-Rejection $logs.HostLog 'request action=0' 'request action=4' 'invalid local actions'
    foreach ($size in 5,9,12,16,17,21,28,30,31,33,39,52,54,185,209,210,217,218,233,234,235,236,237,238,299,300,301,344,345,346,368,369,370,377,378,379,380,382,384,400,401,402,404,405,406) {
        Test-Rejection $logs.GuestLog 'bytes=383 epoch=27 ' "bytes=$size epoch=27 " 'one round 2 expected one first frame'
    }
    Test-Rejection $logs.HostLog 'layout=3078' 'layout=3079' 'host round 2 invalid shuffled layout'
    Test-Rejection $logs.HostLog 'layout=3078' 'layout=3081' 'host round 2 invalid shuffled layout'
    Test-Rejection $logs.GuestLog 'bytes=383 epoch=27 ' 'bytes=383 epoch=4294967295 ' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'glide=25/45 puppet=7/13/27' 'glide=7/13 puppet=25/45/27' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'puppet=7/13/27' 'puppet=9/20/42' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'puppet=7/13/27' 'puppet=7/13/42' 'one round 2 expected one first frame'
    Test-Rejection $logs.HostLog 'fighter default 8' 'fighter default 10' 'host incorrect fighter or duel defaults'
    Test-Rejection $logs.GuestLog 'duel stun default 15' 'duel stun default 30' 'one incorrect fighter or duel defaults'
    Test-Rejection $logs.GuestLog 'preserve the local preset' 'overwrite the local preset' 'one round 2 incorrect fighter or duel preset'
    Test-Rejection $logs.GuestLog 'duel=10/3/15' 'duel=10/3/30' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'fighterTugs=12' 'fighterTugs=8' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'fighterTugs=12' 'fighterTugs=6' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'fighterTugs=12' 'fighterTugs=10' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'refillDelay=6/0' 'refillDelay=12/0' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'refillDelay=6/0' 'refillDelay=6/10' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'waitUs=0' 'waitUs=6000000' 'one round 2 invalid scout refill countdown'
    Test-Rejection $logs.GuestLog 'delayUs=6000000' 'delayUs=0' 'one round 2 invalid scout refill countdown'
    Test-Rejection $logs.GuestLog 'laterUs=5600000' 'laterUs=6000000' 'one round 2 invalid scout refill countdown'
    Test-Rejection $logs.GuestLog 'hunt=11/32/14' 'hunt=7/19/3' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'cloakTuning=8/15/15/65/30' 'cloakTuning=8/12/18/80/30' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'patrol=16/28' 'patrol=28/16' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'gunRecallCd=137' 'gunRecallCd=90' 'one round 2 expected one first frame'
    foreach ($cooldown in 19,30) {
        Test-Rejection $logs.GuestLog 'tarotCd=43' "tarotCd=$cooldown" 'one round 2 expected one first frame'
    }
    foreach ($gamble in '3/7/53','9/2/53','9/7/17','6/5/30','7/9/53') {
        Test-Rejection $logs.GuestLog 'gamble=9/7/53' "gamble=$gamble" 'one round 2 expected one first frame'
    }
    Test-Rejection $logs.GuestLog 'gunRecallUntil=0' 'gunRecallUntil=90' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'cageMultiplier=0' 'cageMultiplier=2' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'features=24' 'features=0' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'features=24' 'features=9' 'one round 2 expected one first frame'
    foreach ($flags in 2,8,10,16,25,26,31) {
        Test-Rejection $logs.GuestLog 'features=24' "features=$flags" 'one round 2 expected one first frame'
    }
    Test-Rejection $logs.GuestLog 'trapMeters=-1' 'trapMeters=12' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'warning=5' 'warning=18' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'listen=25/6/4/12/5' 'listen=15/6/4/12/5' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'listen=25/6/4/12/5' 'listen=25/6/4/6/5' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'note=0123456789' 'note=123456789' 'one round 1 phone number and note mismatch'
    Test-Rejection $logs.GuestLog '9876543210' '8976543210' 'one round 2 phone differs from host'
    Test-Rejection $logs.GuestLog 'trapMeters=-1' 'trapMeters=0' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'moleOwnerPlusOne=0' 'moleOwnerPlusOne=1' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'frames=16 wirePhases=15' 'frames=4 wirePhases=15' 'one round 2 incomplete input'
    Test-Rejection $logs.HostLog 'frames=0 wirePhases=0' 'frames=1 wirePhases=0' 'host round 2 incomplete input'
    Test-Rejection $logs.GuestLog 'created=7 ' 'created=70 ' 'one round 2 incomplete input'
    Test-Rejection $logs.HostLog 'shakes=0 bells=7 ' 'shakes=1 bells=7 ' 'host round 1 incomplete input'
    Test-Rejection $logs.GuestLog 'bells=7 ' 'bells=6 ' 'one round 2 incomplete input'
    Test-Rejection $logs.HostLog 'leaks=0 ' 'leaks=1 ' 'host round 1 incomplete input'
    Test-Rejection $logs.GuestLog 'taskRings=0->0' 'taskRings=0->1' 'one round 1 incomplete input'
    Test-Rejection $logs.HostLog 'phase=None created=1' 'phase=None created=0' 'host round 1 wrong native walk None'
    Test-Rejection $logs.GuestLog 'phase=Hidden created=0' 'phase=Hidden created=1' 'one round 1 wrong native walk Hidden'
    Test-Rejection $logs.HostLog 'phase=Entering created=1' 'phase=Entering created=0' 'host round 1 wrong native walk Entering'
    Test-Rejection $logs.HostLog 'phase=Leaving created=1' 'phase=Leaving created=0' 'host round 1 wrong native walk Leaving'
    Test-Rejection $logs.HostLog 'mask=1023 errors=0' 'mask=1022 errors=0' 'host round 1 wrong music window'
    Test-Rejection $logs.GuestLog 'mask=1023 errors=0' 'mask=1023 errors=1' 'one round 2 wrong music window'
    Test-Rejection $logs.HostLog 'early sprint rejected 7' 'late sprint accepted' 'host round 1 missing early sprint'
    Test-Rejection $logs.GuestLog 'duration=1520000' 'duration=700000' 'one round 1 wrong phase duration'
    Test-Rejection $logs.HostLog 'duration=1530000' 'duration=1820000' 'host round 1 wrong phase duration'
    Test-Rejection $logs.HostLog 'duration=1530000' 'duration=1050000' 'host round 1 wrong phase duration'
    Test-Rejection $logs.HostLog 'duration=1510000' 'duration=1190000' 'host round 1 wrong phase duration'
    Test-Rejection $logs.GuestLog 'start=10000000' 'start=10001000' 'one round 1 cloak timestamps differ'
    Test-Rejection $logs.HostLog 'elapsed=770000' 'elapsed=620000' 'host round 1 wrong step timing'
    Test-Rejection $logs.GuestLog 'elapsed=1020000' 'elapsed=820000' 'one round 1 wrong step timing'
    Test-Rejection $logs.GuestLog 'index=4 key=Leaving2' 'index=4 key=Leaving1' 'one round 1 wrong step timing'
    Test-Rejection $logs.HostLog 'sourceUm=10' 'sourceUm=20000' 'host round 1 misplaced chime'
    Test-Rejection $logs.GuestLog 'params=True' 'params=False' 'one round 1 missing native sound'
    Test-Rejection $logs.GuestLog 'params=True created=1 shakes=0' 'params=True created=0 shakes=0' 'one round 1 missing native sound'
    Test-Rejection $logs.HostLog 'params=True created=1 shakes=0' 'params=True created=1 shakes=1' 'host round 1 missing native sound'
    Test-Rejection $logs.HostLog 'delta=135000' 'delta=0' 'host round 1 wrong camera response'
    Test-Rejection $logs.GuestLog 'delta=0 expected=0' 'delta=10000 expected=10000' 'one round 1 wrong camera response'
    Test-Rejection $logs.HostLog 'cd=8000000' 'cd=0' 'host round 2 invalid cooldown sample'
    Test-Rejection $logs.GuestLog 'wait=7980000' 'wait=6200000' 'one round 1 cooldown not anchored'
    Test-Rejection $logs.HostLog 'wait=1180000' 'wait=0' 'host round 2 cooldown not anchored'
    Test-Rejection $logs.GuestLog 'gap=8150000' 'gap=0' 'one round 1 wrong re-entry deadline'
    Test-Rejection $logs.HostLog 'visible=14000000' 'visible=12500000' 'host round 2 wrong re-entry deadline'
    Test-Rejection $logs.GuestLog 'ROUND END epoch=27 ' 'ROUND END epoch=99 ' 'one round 2 expected one clean end'
    Test-Rejection $logs.HostLog 'ROUND END epoch=27 ' 'ROUND END epoch=270 ' 'host round 2 expected one clean end'
    Test-Rejection $logs.GuestLog 'epoch=27 ' 'epoch=99 ' 'one round 2 epoch 99 differs from host'
    Test-Rejection $logs.GuestLog 'epoch=27 ' 'epoch=108 ' 'one round 3 reused epoch'
    Test-Rejection $logs.GuestLog 'sender=0 actor=5' 'sender=0 actor=6' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'job=Scout' 'job=Chef' 'one round 2 role mismatch'
    Test-Rejection $logs.GuestLog 'chef=6/0' 'chef=9/0' 'one round 2 bodies, owners or layout'
    Test-Rejection $logs.HostLog "plugins=$version" 'plugins=0.0.0' 'host expected plugins'
    # Matching each other is insufficient when both logs came from a different release.
    $logs.Remove('PluginVersion')
    & $checker @logs | Out-Null
    foreach ($other in '0.0.38','0.0.39','0.0.43','0.0.44','0.0.45','0.0.46','0.0.47','0.0.48','0.0.49','0.0.50','0.0.51','0.0.52','0.0.0','0.0.999','1.2.39','0x0x39') {
        if ($other -ceq $version) { continue }
        foreach ($role in 'host','one') {
            $path = if ($role -ceq 'host') { $logs.HostLog } else { $logs.GuestLog }
            (New-PairLog $role).Replace("plugins=$version","plugins=$other") | Set-Content -LiteralPath $path
        }
        foreach ($options in @{},@{PluginVersion=$other}) {
            try { & $checker @logs @options | Out-Null }
            catch {
                if ($_.Exception.Message -cnotmatch 'host expected plugins|Expected Rat Lab plugins') { throw }
                $rejected++
                continue
            }
            throw "Accepted both endpoints from another release: $other"
        }
    }
    Write-Output "Pair evidence regression passed. Rejected $rejected changed samples."
} finally {
    Remove-Item -LiteralPath $logs.HostLog,$logs.GuestLog
}
