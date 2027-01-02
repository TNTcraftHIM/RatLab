#Requires -Version 7.0
# Offline regression. Generate only the records consumed by the checker.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Release.ps1"
. "$PSScriptRoot/Wire.ps1"
$checker = "$PSScriptRoot/Check-PairEvidence.ps1"
$version = Get-RatLabVersion
$advancedChannel = "ratlab.advanced.$version"
$token = 'pair17_fixture'
$moduleIds = ('a','b','c','d' | ForEach-Object { $_ * 32 }) -join ','
$gameId = 'e' * 32
$frame = "message=State bytes=$($RatLabWire.State)"
$choiceBytes = "bytes=$($RatLabWire.Choice)"
$cloakPress = "message=Press role=Cloak bytes=$($RatLabWire.Press)"
$cloakSend = 'message=Send role=Cloak code=1 bytes=14'
$aimed = "message=Press role=Scout bytes=$($RatLabWire.Press)"
$portedRoles = 'Cloak,Exile,Fighter,Gambler,Glider,Gunslinger,Hunter,Listen,Magician,Medium,Mole,Puppeteer,Scarecrow,Scout,Shaman,Shepherd,Tarot,Trickster,Wildcard,Wisp'
$sheets = 'cloak:8/15/15/65/30,magician:43/35,mole:30,scout:4/6/6,shepherd:30/25/57/30'
$settings = $RatLabWire.Numbers + (12 + 4 * 5) + (12 + 4 * 2) + (12 + 4 * 1) + (12 + 4 * 3) + (12 + 4 * 4)
$scout = Get-RatLabRoleKey 'Scout'
$cloak = Get-RatLabRoleKey 'Cloak'
$rejected = 0
function New-PairLog([string]$Role, [switch]$Pictures) {
    $isHost = $Role -eq 'host'
    $arrivals = 0
    $prefix = "[Pair17] role=$Role"
    "$prefix round=0 t=1 boot token=$token batch=True timeout=240 transport=127.0.0.1:27841"
    "$prefix round=0 t=1 ported=$portedRoles"
    "$prefix round=0 t=1 OK local presets differ from the host and moved settings are gone"
    "$prefix round=0 t=1 OK MoveEmptyCage defaults on and respects the host opt-out"
    "$prefix round=0 t=1 OK TaskKick defaults on and only the host opts out"
    "$prefix round=0 t=1 OK FillRoles defaults on and preserves the host opt-out"
    "$prefix round=0 t=1 OK cage timing defaults on but follows the local role switch before play"
    "$prefix round=0 t=1 MVID=$moduleIds assemblyCSharp=$gameId channel=$advancedChannel $RatLabLayout rats=11 chefs=8 tarot=14 gambler=8 bowl=23 trapEffects=13/24/25/26 plugins=$version"
    foreach ($round in 1..3) {
        $line = "$prefix round=$round t=$round"
        $epoch = @(4294967295, 27, 108)[$round - 1]
        $guest = if ($round -eq 3) { 2 } else { 1 }
        $local = if ($isHost) { 0 } else { $guest }
        $api = if ($isHost) { $round } else { 0 }
        $owners = if ($round -eq 2) { "chef=6/0 rat=5/$guest" } else { "chef=6/$guest rat=5/0" }
        $roundSheets = if ($Pictures -and $round -eq 1) {
            $sheets.Replace('magician:', 'listen:5/25/15/6/4/12/5/30,magician:')
        } else { $sheets }
        $roundSettings = if ($Pictures -and $round -eq 1) { $settings + 12 + 4 * 8 } else { $settings }
        if ($round -ne 2) { "$line FMOD=NOSOUND paused=True gfx=Direct3D12" }
        if ($Pictures -and $round -eq 1) { "$line picture=intro bytes=12345" }
        if ($isHost -eq ($round -eq 2)) {
            $actor, $job, $wire, $requests, $visual = 6, 'Chef style=Cloak', "role=$cloak job=4 style=2", 3, 0
        } else {
            $actor, $job, $wire, $requests, $visual = 5, 'Scout style=Listen', "role=$scout job=1 style=0", 0, 15
        }
        if ($isHost) {
            $traffic = "remoteActions=$(3 - $requests) frames=0 wirePhases=0"
        } else {
            $traffic = 'remoteActions=0 frames=16 wirePhases=15'
            "$line first accepted $frame epoch=$epoch sender=0 actor=$actor $wire layout=3078 cloak=0 numbers=$roundSettings roles=$roundSheets gunRecallUntil=0 moleOwnerPlusOne=0 trapMeters=-1 features=24 cageMultiplier=0"
            if ($round -eq 2) { "$line scan reserveUs=2500000 waitUs=0 delayUs=6000000 laterUs=5600000" }
        }
        if ($round -eq 2) {
            foreach ($i in 1..2) {
                if ($isHost) { "$line RX $aimed epoch=$epoch sender=$guest valid=True" }
                else { "$line request press=scout epoch=$epoch sender=$guest valid=True" }
            }
        }
        "$line OK host skill settings apply and preserve the local preset"
        "$line sheets=$roundSheets"
        "$line match epoch=$epoch api=$api host=$isHost local=$local actor=$actor job=$job $owners layout=3078"
        $number = @('0123456789','9876543210','0246813579')[$round - 1]
        "$line phone target=$number note=$number"
        "$line OK both peers use host phone and cage timing"
        $readySent = [int](!$isHost -and $requests -eq 3)
        $readyReceived = [int]($isHost -and $requests -eq 0)
        "$line choice readySent=$readySent readyReceived=$readyReceived"
        if ($readySent) { "$line request choice=4 epoch=$epoch sender=$guest valid=True" }
        if ($readyReceived) { "$line RX message=Choice choice=4 $choiceBytes epoch=$epoch sender=$guest valid=True" }
        foreach ($i in 1..3) {
            $useReveal = ($round -ne 2) -and ($i -eq 2)
            if ($requests) {
                if ($useReveal) { "$line request send=cloak code=1 epoch=$epoch sender=$local valid=True" }
                else { "$line request press=cloak epoch=$epoch sender=$local valid=True" }
            }
            if ($readyReceived) {
                if ($useReveal) { "$line RX $cloakSend epoch=$epoch sender=$guest valid=True" }
                else { "$line RX $cloakPress epoch=$epoch sender=$guest valid=True" }
            }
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
        if (!$Pictures -and !$requests) {
            $from = if ($round -eq 2) { 0 } else { $guest }
            $arrivals++
            "$line OK ignored Sight epoch=$epoch sender=$from chef=6 rat=5 consumed=0"
        }
        "$line OK returned epoch=$epoch gameSends=23 pairedSight=12 lobbyArrivals=$arrivals"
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
    # Verify Round 1 -Pictures mode passes cleanly.
    New-PairLog 'host' -Pictures | Set-Content -LiteralPath $logs.HostLog
    New-PairLog 'one' -Pictures | Set-Content -LiteralPath $logs.GuestLog
    & $checker @logs | Out-Null

    # Baseline 20/20 fixture for all negative rejections.
    New-PairLog 'host' | Set-Content -LiteralPath $logs.HostLog
    New-PairLog 'one' | Set-Content -LiteralPath $logs.GuestLog
    & $checker @logs | Out-Null
    Test-Rejection $logs.HostLog 'OK returned epoch=108 ' 'OK returned epoch=27 ' 'host round 3 missing clean return'
    Test-Rejection $logs.GuestLog 'OK returned epoch=27 ' "OK returned epoch=27 gameSends=1 pairedSight=0 lobbyArrivals=0`n[Pair17] role=one round=2 t=2 OK returned epoch=27 " 'one round 2 missing clean return'
    Test-Rejection $logs.HostLog 'gameSends=23' 'gameSends=0' 'host round 1 missing clean return'
    Test-Rejection $logs.GuestLog 'pairedSight=12' 'pairedSight=0' 'one round 1 unmatched sight'
    Test-Rejection $logs.HostLog 'ignored Sight epoch=108' 'ignored Sight epoch=27' 'host round 3 invalid lobby receipt'
    Test-Rejection $logs.HostLog 'ignored Sight epoch=108 sender=2' 'ignored Sight epoch=108 sender=1' 'host round 3 invalid lobby receipt'
    Test-Rejection $logs.HostLog 'rat=5 consumed=0' 'rat=5 consumed=1' 'host round 1 invalid lobby receipt'
    Test-Rejection $logs.GuestLog 'OK ignored Sight epoch=27' 'OK ignored State epoch=27' 'one round 2 invalid lobby receipt'
    Test-Rejection $logs.HostLog 'lobbyArrivals=2' 'lobbyArrivals=1' 'host round 3 invalid lobby receipt'
    Test-Rejection $logs.HostLog 'OK ignored Sight epoch=108' 'OK skipped Sight epoch=108' 'host round 3 invalid lobby receipt'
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
    foreach ($side in 'host','one') {
        $path = if ($side -ceq 'host') { $logs.HostLog } else { $logs.GuestLog }
        foreach ($kind in $RatLabWire.Keys) {
            Test-Rejection $path "${kind}:$($RatLabWire[$kind])" "${kind}:$($RatLabWire[$kind] - 1)" "$side wrong wire version"
        }
        Test-Rejection $path "settings=$RatLabSettings" "settings=$($RatLabSettings - 1)" "$side wrong wire version"
    }
    Test-Rejection $logs.GuestLog "KickCounts:$($RatLabWire.KickCounts)," '' 'one wrong wire version'
    Test-Rejection $logs.GuestLog "PaperEffect:$($RatLabWire.PaperEffect)," '' 'one wrong wire version'
    Test-Rejection $logs.HostLog "Paper:$($RatLabWire.Paper)," "Paper:$($RatLabWire.PaperEffect)," 'host wrong wire version'
    Test-Rejection $logs.HostLog 'rats=11' 'rats=10' 'host wrong wire version'
    Test-Rejection $logs.HostLog 'rats=11' 'rats=12' 'host wrong wire version'
    Test-Rejection $logs.GuestLog 'chefs=8' 'chefs=7' 'one wrong wire version'
    Test-Rejection $logs.GuestLog 'chefs=8' 'chefs=9' 'one wrong wire version'
    Test-Rejection $logs.HostLog 'tarot=14' 'tarot=15' 'host wrong wire version'
    Test-Rejection $logs.GuestLog 'gambler=8' 'gambler=9' 'one wrong wire version'
    Test-Rejection $logs.HostLog 'respects the host opt-out' 'overrides the host opt-out' 'host incorrect empty cage preset'
    Test-Rejection $logs.GuestLog 'MoveEmptyCage defaults on' 'MoveEmptyCage defaults off' 'one incorrect empty cage preset'
    Test-Rejection $logs.HostLog 'TaskKick defaults on' 'TaskKick defaults off' 'host incorrect task kick preset'
    Test-Rejection $logs.GuestLog 'only the host opts out' 'both peers opt out' 'one incorrect task kick preset'
    Test-Rejection $logs.HostLog 'preserves the host opt-out' 'overrides the host opt-out' 'host incorrect FillRoles preset'
    Test-Rejection $logs.GuestLog 'FillRoles defaults on' 'FillRoles defaults off' 'one incorrect FillRoles preset'
    Test-Rejection $logs.HostLog 'cage timing defaults on' 'cage timing defaults off' 'host incorrect cage timing preset'
    Test-Rejection $logs.GuestLog 'follows the local role switch' 'ignores the local role switch' 'one incorrect cage timing preset'
    Test-Rejection $logs.HostLog 'both peers use host phone and cage timing' 'only phone' 'host round 1 wrong active feature flags'
    foreach ($effects in '12/24/25/26','13/23/25/26','13/24/26/25','13/24/25/25') {
        Test-Rejection $logs.GuestLog 'trapEffects=13/24/25/26' "trapEffects=$effects" 'one wrong wire version'
    }
    foreach ($kind in 'State','Press','Sight') {
        Test-Rejection $logs.HostLog 'RX message=Choice' "RX message=$kind" 'invalid incoming actions'
    }
    Test-Rejection $logs.HostLog "RX $aimed" "RX $($aimed.Replace('Scout','Shaman'))" 'host round 2 invalid incoming actions'
    Test-Rejection $logs.HostLog "RX $aimed" "RX message=Press role=Scout bytes=$($RatLabWire.Press - 1)" 'host round 2 invalid incoming actions'
    Test-Rejection $logs.HostLog 'round=2 t=2 RX message=Press' 'round=3 t=2 RX message=Press' 'host round 2 invalid incoming actions'
    Test-Rejection $logs.GuestLog 'request press=scout' 'request press=shaman' 'one round 2 invalid local actions'
    Test-Rejection $logs.HostLog "RX $cloakPress" "RX message=Choice choice=0 $choiceBytes" 'host round 1 invalid incoming actions'
    Test-Rejection $logs.HostLog "RX $cloakPress" "RX message=Press role=Cloak bytes=$($RatLabWire.Press - 1)" 'host round 1 invalid incoming actions'
    Test-Rejection $logs.HostLog "RX $cloakSend" "RX $cloakPress" 'host round 1 invalid incoming actions'
    Test-Rejection $logs.HostLog "RX $cloakSend" 'RX message=Send role=Cloak code=2 bytes=14' 'host round 1 invalid incoming actions'
    Test-Rejection $logs.HostLog "RX $cloakSend" 'RX message=Send role=Cloak code=1 bytes=15' 'host round 1 invalid incoming actions'
    Test-Rejection $logs.GuestLog 'request press=cloak' 'request choice=0' 'one round 1 invalid local actions'
    Test-Rejection $logs.GuestLog 'request send=cloak code=1' 'request send=cloak code=2' 'one round 1 invalid local actions'
    Test-Rejection $logs.GuestLog 'request send=cloak code=1' 'request press=cloak' 'one round 1 invalid local actions'
    Test-Rejection $logs.HostLog 'request press=cloak' 'request choice=0' 'host round 2 invalid local actions'
    Test-Rejection $logs.GuestLog 'Cloak,Exile,' 'Exile,' 'one lost a ported role'
    Test-Rejection $logs.GuestLog ',Gunslinger,' ',' 'one lost a ported role'
    Test-Rejection $logs.GuestLog ',Medium,' ',' 'one lost a ported role'
    Test-Rejection $logs.GuestLog ',Mole,' ',' 'one lost a ported role'
    Test-Rejection $logs.GuestLog ',Puppeteer,' ',' 'one lost a ported role'
    Test-Rejection $logs.GuestLog 'Trickster,Wildcard,Wisp' 'Trickster,Wildcard,Wisp,Extra' 'Different ported roles'
    Test-Rejection $logs.HostLog "sheets=$sheets" "sheets=$($sheets.Replace('cloak:8/15/15/65/30','cloak:12/10/10/40/15'))" 'wrong numbers for the registered roles'
    Test-Rejection $logs.HostLog "sheets=$sheets" "sheets=$($sheets.Replace('magician:43/35','magician:19/10'))" 'wrong numbers for the registered roles'
    Test-Rejection $logs.GuestLog "sheets=$sheets" "sheets=$($sheets.Replace('mole:30','mole:26'))" 'wrong numbers for the registered roles'
    Test-Rejection $logs.GuestLog "sheets=$sheets" "sheets=$($sheets.Replace('scout:4/6/6','scout:4/12/6'))" 'wrong numbers for the registered roles'
    Test-Rejection $logs.GuestLog "sheets=$sheets" "sheets=$($sheets.Replace('shepherd:30/25/57/30','shepherd:30/25/23/30'))" 'wrong numbers for the registered roles'
    Test-Rejection $logs.GuestLog "sheets=$sheets" "sheets=$sheets,tarot:43" 'wrong numbers for the registered roles'
    Test-Rejection $logs.GuestLog "roles=$sheets" "roles=$($sheets.Replace(',mole:30',''))" 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog "roles=$sheets" "roles=$($sheets.Replace('shepherd:30/25/57/30','shepherd:30/25/30'))" 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'bowl=23' 'bowl=22' 'one wrong wire version'
    Test-Rejection $logs.GuestLog ' bowl=23' '' 'one wrong wire version'
    Test-Rejection $logs.HostLog 'readyReceived=1' 'readyReceived=2' 'invalid ready count'
    Test-Rejection $logs.GuestLog 'readySent=1' 'readySent=0' 'invalid ready count'
    Test-Rejection $logs.HostLog 'RX message=Choice choice=4' 'RX message=Choice choice=1' 'invalid incoming actions'
    Test-Rejection $logs.HostLog 'RX message=Choice choice=4' 'RX message=Choice choice=5' 'invalid incoming actions'
    Test-Rejection $logs.HostLog "choice=4 $choiceBytes epoch=108 sender=2" "choice=4 $choiceBytes epoch=108 sender=1" 'invalid incoming actions'
    Test-Rejection $logs.HostLog "choice=4 $choiceBytes epoch=108" "choice=4 $choiceBytes epoch=27" 'invalid incoming actions'
    Test-Rejection $logs.HostLog "choice=4 $choiceBytes" "choice=4 bytes=$($RatLabWire.Choice + 1)" 'invalid incoming actions'
    Test-Rejection $logs.GuestLog 'request choice=4' 'request choice=0' 'invalid local actions'
    Test-Rejection $logs.GuestLog 'request choice=4' 'request choice=5' 'invalid local actions'
    Test-Rejection $logs.GuestLog $frame "message=Tasks bytes=$($RatLabWire.State)" 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog $frame "message=State bytes=$($RatLabWire.State + 1)" 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog "role=$scout" "role=$cloak" 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog "role=$scout" "role=$('0' * 16)" 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog "numbers=$settings" "numbers=$($settings - 1)" 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog "numbers=$settings" "numbers=$($RatLabWire.Numbers)" 'one round 2 expected one first frame'
    Test-Rejection $logs.HostLog 'layout=3078' 'layout=3079' 'host round 2 invalid shuffled layout'
    Test-Rejection $logs.HostLog 'layout=3078' 'layout=3081' 'host round 2 invalid shuffled layout'
    Test-Rejection $logs.GuestLog "$frame epoch=27 " "$frame epoch=4294967295 " 'one round 2 expected one first frame'
    Test-Rejection $logs.HostLog 'local presets differ from the host' 'local presets match the host' 'host incorrect local presets'
    Test-Rejection $logs.GuestLog 'moved settings are gone' 'moved settings remain' 'one incorrect local presets'
    Test-Rejection $logs.GuestLog 'preserve the local preset' 'overwrite the local preset' 'one round 2 incorrect skill preset'
    Test-Rejection $logs.GuestLog 'waitUs=0' 'waitUs=6000000' 'one round 2 invalid scout refill countdown'
    Test-Rejection $logs.GuestLog 'delayUs=6000000' 'delayUs=0' 'one round 2 invalid scout refill countdown'
    Test-Rejection $logs.GuestLog 'laterUs=5600000' 'laterUs=6000000' 'one round 2 invalid scout refill countdown'
    Test-Rejection $logs.GuestLog 'gunRecallUntil=0' 'gunRecallUntil=90' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'cageMultiplier=0' 'cageMultiplier=2' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'features=24' 'features=0' 'one round 2 expected one first frame'
    Test-Rejection $logs.GuestLog 'features=24' 'features=9' 'one round 2 expected one first frame'
    foreach ($flags in 2,8,10,16,25,26,31,152,256,280,511) {
        Test-Rejection $logs.GuestLog 'features=24' "features=$flags" 'one round 2 expected one first frame'
    }
    Test-Rejection $logs.GuestLog 'trapMeters=-1' 'trapMeters=12' 'one round 2 expected one first frame'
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
