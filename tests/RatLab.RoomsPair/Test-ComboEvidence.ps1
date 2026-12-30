#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
$version = Get-RatLabVersion
$dir = (New-Item -ItemType Directory -Path (Join-Path $Destination ('synthetic-combo-'+[guid]::NewGuid().ToString('N')))).FullName
Set-Content -LiteralPath "$dir/SYNTHETIC.txt" -Value 'Synthetic shortcut log tests only. No gameplay or live evidence.'
$checker = "$PSScriptRoot/Check-RoomsEvidence.ps1"
$ids = ((1..5 | ForEach-Object { [guid]::NewGuid().ToString('N') }) -join ',')
$rooms = [guid]::NewGuid().ToString('N')
$rejected = 0
function New-ComboLog([string]$role) {
    $server = $role -ceq 'host'
    $prefix = "[Rooms17] $role"
    $absent = !$server -and $missing
    $loaded = if ($mode -ceq 'maps-only') { ($ids -split ',',5)[0..3] -join ',' } else { $ids }
    $dll = if ($absent) {'absent'} else {$rooms}
    "$prefix r=0 boot token=$token missing=$missing batch=True loopback=127.0.0.1:27841"
    "$prefix r=0 OK silent, local transport, isolated profile"
    if (!$absent) {"$prefix r=0 channel=ratlab.rooms.7.$version"}
    if ($mode -cne 'maps-only') {
        "$prefix r=0 advancedChannel=ratlab.advanced.v53"
        "$prefix r=0 OK fresh room allows moving an empty cage"
        "$prefix r=0 OK 39-byte tarot result"
        "$prefix r=0 OK puppet request 52 and bowl effect 23"
        "$prefix r=0 OK cage check default 16, cage report 21, care 30, snare 17"
        "$prefix r=0 OK action packet 5 bytes, medium afterlife command 5"
        "$prefix r=0 OK gamble ready 16 and notice 54"
        "$prefix r=0 OK eleven mouse jobs and eight chef styles enabled by default, tarot 14 and gambler 8"
        "$prefix r=0 OK 383-byte Advanced state, 67 settings and current action numbers"
    }
    "$prefix r=0 version=$version modules=$loaded rooms=$dll"
    for ($r=1; $r -le $rounds; $r++) {
        $p="$prefix r=$r"
        $room = $matrix[$r-1]
        $jobs = $jobsOn[$r-1] -eq 'Y'
        $tasks = $tasksOn[$r-1] -eq 'Y'
        $challenge = ($mode -eq 'advanced-conflict' -and $r -eq 2) -or ($mode -eq 'mix' -and $r -eq 3)
        $broken = $mode -eq 'advanced-conflict' -and $r -eq 4
        $noReply = $mode -eq 'missing-challenge' -and $r -eq 1
        $native = $mode -eq 'native-bell'
        $preset = $mode -in 'advanced-conflict','mix','native-bell','missing-challenge'
        $offer = if ($room -eq 6) { 15+[int]$screen }
        elseif ($screen -and $r -lt $rounds){9+$room}elseif ($room){3+$room}elseif ($challenge -and $r -eq 2){3}else{0}
        $code = if ($missing){0}else{$offer}
        $annex = $code -and $room
        $cook = $server -eq ($r % 2 -eq 1)
        $roles = if ($r%2){'0/201,1/202'}else{'1/201,0/202'}
        $theme = if ($room -and $r -eq 2){2}else{1}
        $epoch = if (!$challenge -and ($tasks -or $jobs)){200+$r}else{0}
        $layout = if (!$tasks -or $challenge){0}elseif ($r -eq 2){546}elseif ($r -eq 3){42}else{10}
        $bell = if ($tasks){'7/100/120,140,-771'}else{'0/100/-143,130,290'}
        $moved = $tasks -and $r -eq 2
        $tv = if ($tasks){25+[int]$moved}else{0}
        $phone = if ($tasks){8+[int]$moved}else{0}
        $supply = if ($annex){'-65,30,-1895'}else{'-534,107,-1534'}
        $lights = if ($room -in 2,5){4}else{2}
        $hash = if (!$annex){'none'}else{"241/174/$lights/"+('A'*64)}
        $serverMode = if ($challenge -and $r -eq 2){3}elseif ($challenge -or $broken -or $noReply){2}else{[int][bool]$room}
        $seed = 199+$theme
        if ($screen) {
            $selection = if (!$offer) { 0 } else { @(2,3,1)[$r-1] }
            $local = if ($server) { $selection } elseif ($r -eq 1) { 3 } else { 2 }
            if ($absent) { "$p SCREEN_CONFIG local=absent" }
            else { "$p SCREEN_CONFIG local=$local default=0" }
            $east = $r -eq 2 -or ($r -eq 3 -and $mode -in 'screen-1','screen-3','screen-5')
            $seed = if (!$offer) { -1 } elseif ($r -eq 1) { 200 } elseif ($r -eq 2) { 203 } elseif ($east) { 206 } else { 204 }
            if ($server) { "$p SCREEN_OFFER code=$offer seed=$seed bytes=$(if ($offer){6}else{0})" }
        }
        "$p COMBO_CONFIG case=$mode roles=$($server -and $jobs) tasks=$($server -and $tasks) mode=$(if ($server){$serverMode}else{3}) request=$room"
        if ($preset) {
            $flags = "roles=$($server -and $jobs) tasks=$($server -and $tasks)"
            $set = $r -eq 1 -or ($mode -eq 'mix' -and $r -in 2,5)
            "$p PRESET stage=lobby $flags set=$set stations=False epoch=0 layout=0"
            $active = "$flags set=False stations=$challenge epoch=$epoch layout=$layout"
        }
        if ($server -and $broken) { "$p INVALID drawing=4 offered=False bytes=0" }
        if ($server -and ($noReply -or ($challenge -and $r -eq 3))) { "$p DRAWING OFFER mode=0 bytes=6 code=1000001" }
        if ($server -and $challenge -and $r -eq 2) { "$p OFFER mode=3 bytes=6 seed=250" }
        if ($server) { "$p COMBO_OFFER code=$offer" }
        if ($preset) {
            if ($noReply -or $broken) { "$p OK rejected challenge kept enhanced restaurant" }
            "$p PRESET stage=live $active"
            "$p CONTROL role=$(if ($cook){'chef'}else{'rat'}) owner=$([int](!$server)) body=$(if ($cook){201}else{202}) control=True mask=False"
        }
        if ($challenge) {
            "$p OK control blocked under loading mask after map release and restored on play"
            "$p OK challenge owns both native objectives with no Advanced frame"
            "$p OK cards on native game screen"
            $built = if ($server) { 2 } else { 1 }
            if ($r -eq 2) {
                "$p LIVE mode=3 seed=250 layout=4 spot=1 theme=1 built=$built mask=False"
                "$p OK native two-star bell and alarm draw"
                "$p OK both bodies at remix spawns"
                "$p COMBO_WORLD remix/250/4/1/1|1:201|0:202|RingBell,TriggerAlarm|19:51200,1000,58200|22:43775,1384,58700|23:55761,1248,47100"
                $rat = 'host'
                $remaining = 'TriggerAlarm'
            } else {
                "$p DRAWING LIVE name=Quayside code=1000001 local=$([int]$server) built=$built mask=False"
                "$p DRAWING SHAPE floors=24 edges=38 mismatch=0"
                "$p OK drawing stations and cage match cell offsets"
                "$p COMBO_WORLD 1000001/5/21/000112334122354466557776/01031100320001330110313120011302001001/2,4,8|0:201|1:202|RingBell,OverflowSinkKitchen|5784,100,4620|5700,151,5442|5027,123,4119"
                $rat = 'one'
                $remaining = 'OverflowSinkKitchen'
            }
            "$p OK same geometry, task order, altar, bell, player IDs and epoch"
            "$p NOTICE goal=RingBell title=$($rat)连续敲响了服务铃！"
            "$p CHALLENGE_SCORE rings=10 points=1 stars=1 remaining=$remaining control=True"
            "$p PRESET stage=done $active"
            "$p OK combo cleanup releases roots, item anchor, sync, bell, and session"
            "$p PRESET stage=returned $flags set=False stations=False epoch=0 layout=0"
            "$p COMBO_RETURN active=False room=0 epoch=0 placement=0 goals=4"
            continue
        }
        if ($code) { "$p OK control blocked under loading mask after map release and restored on play" }
        if ($annex) {
            "$p PASSAGE room=$room code=$code seed=$seed theme=$theme built=$(if($server){2}else{1}) spot=-1"
            "$p PASSAGE_POSE room=$room yaw=$(if ($room -in 4,5) {180} else {0}) center=-1000,0,-1200"
        }
        foreach ($wall in 2,3) { "$p GATE wall=wall_ventilation_hole ($wall) rays=18 threshold=$(if ($annex){3}else{0})" }
        foreach ($wall in 38,39) { "$p OK kitchen wall $wall and crawlspace edge match this round" }
        "$p OK original kitchen rack above the pantry route"
        if ($annex -and $room -eq 6) { "$p PANTRY_SHAPE original=0 panels=10 clear=4 walls=6 chefBlocks=2" }
        else { "$p PANTRY_SHAPE original=2 panels=0 clear=0 walls=10 chefBlocks=0" }
        "$p OK unmodified four-star five-card goal pool and expected native bell"
        $deck = if ($native -and $room) { '12,2,3,4,5' } else { '1,2,3,4,5' }
        if ($screen) {
            "$p OK native listed cards, active pair and kitchen sink unchanged"
            if (!$annex) {
                "$p OK natural task draw and native kitchen bell"
                "$p NATIVE_DECK cards=$deck"
            }
            if ($code) {
                "$p OK five visible screen meshes with matching collisions"
                "$p OK screen blocks the chef capsule and has a solid top"
                "$p SCREEN_SHAPE code=$code seed=$seed east=$east theme=$theme clear=4 walls=12 chefBlocks=2 built=$(if($server){2}else{1})"
            } else {
                "$p OK no dining screen or offer left on the native map"
                "$p SCREEN_SHAPE code=0 seed=-1 east=False theme=$theme clear=16 walls=0 chefBlocks=0 built=0"
            }
            "$p OK both peers agree on the dining screen, opening and seed"
        }
        "$p COMBO_WORLD mode=$code era=$epoch layout=$layout theme=$theme roles=$roles cards=$deck bell=$bell altar=$(2*[int]$tasks)/-150,0,-1050 tv=$tv phone=$phone any=$supply geo=$hash"
        "$p OK same geometry, task order, altar, bell, player IDs and epoch"
        if ($jobs -or $tasks) {
            $chef=if ($jobs) {"201/Chef/Listen/$layout"} else {"201/None/None/$layout"}
            $mouse=if ($jobs) {"202/Scout/Listen/$layout"} else {"202/None/None/$layout"}
            "$p COMBO_ACTOR $(if ($cook){$chef}else{$mouse})"
            if ($server -and $jobs) { "$p COMBO_ROSTER rat=$mouse chef=$chef" }
        }
        if ($annex) {
            if ($tasks) {
                "$p COMBO_HINT location=东厨 long=铃|东厨 short=铃(东厨)"
                "$p OK native bell card and live short list use the Advanced location"
            } elseif ($native) {
                "$p BELL_DRAW forced=True cards=$deck"
                "$p BELL_LABEL location=Kitchen card=True short=True"
            } else {
                "$p OK natural task draw and native kitchen bell"
                "$p NATIVE_DECK cards=1,2,3,4,5"
            }
            if ($room -eq 3) {
                foreach ($rack in 2,9) { "$p OK sorting room rack $rack has a clear mouse-height passage" }
                if (!$cook) { "$p COMBO_UNDER racks=2" }
            }
            if (!$cook) {
                "$p OK continuous mouse walk across both doors"
                "$p COMBO_WALK gates=2 distance=15.173 steps=720 peak=0.0200 feet=0.0100..0.0100"
            }
            "$p COMBO_END at=-360,11,-1600"
            if ($room -eq 6) {
                if ($cook) { "$p PANTRY_CHEF gates=2 steps=310 distance=14440 peak=54 span=40" }
                "$p PANTRY_EXIT side=storage at=-495,126,-1600"
                if (!$cook) { "$p PANTRY_WALK side=kitchen z=-9600 steps=232 distance=4760 peak=20 span=2" }
                "$p PANTRY_EXIT side=kitchen at=-380,11,-960"
                if (!$cook) { "$p PANTRY_WALK side=pantry z=-9598 steps=229 distance=4745 peak=20 span=2" }
                "$p PANTRY_EXIT side=pantry at=-851,11,-960"
            }
            if ($r -eq 2 -and $tasks) {"$p COMBO_SCORE bell=120,140,-771 rings=10 points=1 remaining=3 cards=5"}
            if ($native) {
                "$p BELL_NOTICE original=True count=1"
                "$p ANNEX room=3 rings=10 points=1 remaining=3 result=None"
            }
        }
        if ($noReply -or $broken) { "$p OK rejected challenge kept enhanced restaurant" }
        if ($screen -and $code) {
            if (!$cook) { "$p SCREEN_WALK x=$(if ($east){9800}else{7700}) steps=65 distance=1075 peak=20" }
            "$p SCREEN_EXIT at=$(if ($east){'980,11,312'}else{'770,11,264'})"
        }
        if ($preset) { "$p PRESET stage=done $active" }
        "$p OK combo cleanup releases roots, item anchor, sync, bell, and session"
        if ($screen) { "$p OK dining screen released after returning to lobby" }
        if ($preset) { "$p PRESET stage=returned $flags set=False stations=False epoch=0 layout=0" }
        "$p COMBO_RETURN active=False room=0 epoch=0 placement=0 goals=4"
    }
    "$prefix r=$r OK clean exit"
}
$modes = 'mix','advanced-conflict','missing-challenge','native-bell','combo','combo-missing','terrain-1','terrain-2','terrain-3','terrain-4','terrain-5','maps-only'
$modes = @('terrain-6','screen-6','screen-missing-6','screen-3','screen-missing','screen-1','screen-2','screen-4','screen-5') + $modes
foreach ($mode in $modes) {
    $missing = $mode -in 'combo-missing','missing-challenge','screen-missing','screen-missing-6'
    $screen = $mode.StartsWith('screen-')
    switch ($mode) {
        'combo' { $matrix=1,2,2,0; $jobsOn='YYYN'; $tasksOn='YYYN' }
        'combo-missing' { $matrix=1,0; $jobsOn='YN'; $tasksOn='YN' }
        'mix' { $matrix=4,5,0,0,0; $jobsOn='YNNNN'; $tasksOn='NYYYN' }
        'advanced-conflict' { $matrix=0,0,2,0,0; $jobsOn=$tasksOn='YYYYY' }
        'missing-challenge' { $matrix=0,0; $jobsOn=$tasksOn='YY' }
        'native-bell' { $matrix=3,3,0; $jobsOn='YYY'; $tasksOn='NNN' }
        'screen-missing' { $matrix=0,3,0; $jobsOn=$tasksOn='NNN' }
        'screen-missing-6' { $matrix=0,6,0; $jobsOn=$tasksOn='NNN' }
        default {
            if ($screen) {
                $matrix=0,([int]$mode.Substring(7)),0,0
                $jobsOn=$tasksOn='NNNN'
            } else {
                $id=if ($mode -eq 'maps-only'){3}else{[int]$mode.Substring(8)}
                $matrix=$id,$id,0
                $jobsOn=$tasksOn='NNN'
            }
        }
    }
    $rounds = $matrix.Count
    $token='rooms17_'+[guid]::NewGuid().ToString('N')
    Set-Content -LiteralPath "$dir/$token-permit" -Value $mode
    $logs=@{}
    foreach ($role in 'host','one') {
        $lines=@(New-ComboLog $role)
        $checks=@($lines -cmatch ' OK ').Count
        $logs[$role]=($lines+"[Rooms17] $role r=$($rounds+1) PASS checks=$checks token=$token") -join [Environment]::NewLine
        Set-Content -LiteralPath "$dir/$token-$role.log" -Value $logs[$role]
    }
    & $checker -Destination $dir -Token $token -PluginVersion $version
    $faults = @{
        'eight chef styles enabled by default'='seven chef styles enabled by default'; 'original=0 panels=10'='original=2 panels=10'
        'eleven mouse jobs'='ten mouse jobs'; '383-byte Advanced state'='379-byte Advanced state'
        'tarot 14 and gambler 8'='tarot 15 and gambler 9'
        '383-byte Advanced state, 67 settings'='405-byte Advanced state, 72 settings'
        '67 settings and current action numbers'='72 settings and current action numbers'
        'fresh room allows moving'='fresh room disallows moving'; '39-byte tarot'='30-byte tarot'
        'puppet request 52'='puppet request 48'; 'bowl effect 23'='bowl effect 22'
        'gamble ready 16'='gamble ready 9'; 'notice 54'='notice 31'
        'action packet 5 bytes'='action packet 6 bytes'; 'afterlife command 5'='afterlife command 0'
        '=0 advancedChannel=ratlab.advanced.v53'='=0 advancedChannel=ratlab.advanced.v48'
        'advanced.v53'='advanced.v49'
        'edChannel=ratlab.advanced.v53'='edChannel=ratlab.advanced.v52'
        ' advancedChannel=ratlab.advanced.v53'=' advancedChannel=ratlab.advanced.v51'
        'dChannel=ratlab.advanced.v53'='dChannel=ratlab.advanced.v50'
        'cage check default 16'='cage check default 8'; 'cage report 21'='cage report 22'
        'care 30'='care 29'; 'snare 17'='snare 16'
        '0 advancedChannel=ratlab.advanced.v53'='0 advancedChannel=ratlab.advanced.v47'
        'r=0 advancedChannel=ratlab.advanced.v53'='r=0 advancedChannel=ratlab.advanced.v46'
        ' r=0 advancedChannel=ratlab.advanced.v53'=' r=0 advancedChannel=ratlab.advanced.v45'
        'original=2 panels=0'='original=0 panels=10'; 'clear=4 walls=6'='clear=4 walls=4'
        'kitchen wall 39'='kitchen wall 42'; 'original kitchen rack'='moved kitchen rack'
        'PANTRY_CHEF gates=2'='PANTRY_CHEF gates=0'; 'steps=310'='steps=2'; 'span=40'='span=240'
        'distance=14440'='distance=12000'; 'peak=54'='peak=240'; 'z=-9600'='z=-9450'; 'z=-9598'='z=-9900'
        'PANTRY_EXIT side=kitchen'='PANTRY_EXIT side=pantry'; 'PANTRY_WALK side=pantry'='PANTRY_WALK side=kitchen'
        'at=-495,126'='at=-610,126'; 'at=-851,11'='at=-380,11'; 'distance=4745'='distance=50'
        'code=15'='code=9'; 'code=16'='code=15'
        'SCREEN_CONFIG local=absent'='SCREEN_CONFIG local=0'; 'default=0'='default=2'
        'SCREEN_CONFIG local=1'='SCREEN_CONFIG local=0'; 'SCREEN_OFFER code=9'='SCREEN_OFFER code=4'
        'seed=203'='seed=201'; 'SCREEN_SHAPE code=9'='SCREEN_SHAPE code=0'
        'clear=4 walls=12'='clear=8 walls=8'; 'clear=16 walls=0'='clear=4 walls=12'
        'east=True'='east=False'; 'chefBlocks=2'='chefBlocks=1'; 'SCREEN_WALK x=7700'='SCREEN_WALK x=9800'
        'SCREEN_EXIT at=980'='SCREEN_EXIT at=770'; 'distance=1075'='distance=50'; 'steps=65'='steps=5'
        'OK dining screen released'='OK dining screen retained'
        'OK native listed cards'='OK altered listed cards'
        'stations=True'='stations=False'; 'set=False stations=True'='set=True stations=True'
        'stations=True epoch=0'='stations=True epoch=998'; 'stage=done'='stage=absent'
        'stage=returned roles=True'='stage=returned roles=False'; 'stage=live roles=False tasks=True'='stage=live roles=False tasks=False'
        'CONTROL role=rat'='CONTROL role=chef'; 'control=True mask=False'='control=False mask=False'
        'INVALID drawing=4 offered=False'='INVALID drawing=4 offered=True'
        'OK rejected challenge kept enhanced restaurant'='OK unexpected enhanced state'
        'DRAWING OFFER mode=0'='DRAWING OFFER mode=1'; 'code=1000001'='code=1000002'
        'seed=250'='seed=244'; 'CHALLENGE_SCORE'='NO_CHALLENGE_SCORE'; 'stars=1 remaining='='stars=0 remaining='
        'remaining=TriggerAlarm'='remaining=OverflowSinkKitchen'; 'mismatch=0'='mismatch=1'
        'BELL_DRAW forced=True'='BELL_DRAW forced=False'; 'BELL_NOTICE original=True'='BELL_NOTICE original=False'
        'cards=12,2,3,4,5'='cards=2,3,12,4,5'; 'ANNEX room=3'='ANNEX room=2'
        'yaw=180'='yaw=0'; 'yaw=0'='yaw=180'; 'center=-1000,0,-1200'='center=-900,0,-1200'
        'COMBO_UNDER racks=2'='COMBO_UNDER racks=1'; 'NATIVE_DECK cards=1'='NATIVE_DECK cards=9'
        '201/None/None'='201/Chef/Listen'; '202/None/None'='202/Scout/Listen'; 'seed=200'='seed=201'
        'built=2'='built=1'; 'spot=-1'='spot=0'; ' COMBO_END at=-360'=' COMBO_END at=-470'
        'tasks=True'='tasks=False'; 'roles=True'='roles=False'; 'mode=2 request=0'='mode=1 request=0'
        'bell=0/100/-143'='bell=0/100/-978'; '.advanced.v53'='.advanced.v0'
        'advancedChannel=ratlab.advanced.v53'='advancedChannel=ratlab.advanced.v39'
        'ratlab.advanced.v53'='ratlab.advanced.v42'; 'Channel=ratlab.advanced.v53'='Channel=ratlab.advanced.v44'
        'rooms.7.'='rooms.6.'; 'control blocked'='control enabled'; 'COMBO_ACTOR'='NO_ACTOR'; 'COMBO_RETURN'='NO_RETURN'
        'threshold=0'='threshold=3'; 'COMBO_OFFER'='NO_OFFER'; 'goals=4'='goals=2'; 'tv=26'='tv=25'; 'epoch=0'='epoch=1'
        'rings=10'='rings=11'; 'COMBO_SCORE'='BAD_SCORE'; 'steps=720'='steps=1'; 'peak=0.0200'='peak=0.3700'; 'distance=15.173'='distance=1.000'
        '201/Chef/Listen'='211/Chef/Listen'; 'COMBO_ROSTER'='NO_ROSTER'; 'short=铃(东厨)'='short=铃(西厨)'
        'COMBO_WORLD mode=4'='COMBO_WORLD mode=1'; 'points=1'='points=2'; 'geo=241/174'='geo=1/1'; 'OK clean exit'='OK dirty exit'
    }
    foreach ($role in 'host','one') {
        foreach ($fault in $faults.GetEnumerator()) {
            $bad=$logs[$role].Replace($fault.Key,$fault.Value)
            if ($bad -ceq $logs[$role]) { continue }
            Set-Content -LiteralPath "$dir/$token-$role.log" -Value $bad
            $failed=$false
            try { & $checker -Destination $dir -Token $token -PluginVersion $version }
            catch { $failed=$true; $rejected++ }
            if (!$failed) {throw "Accepted invalid $mode $role record for $($fault.Key)"}
        }
        if ($mode -ceq 'combo') {
            $extra = "[Rooms17] $role r=1 COMBO_SCORE bell=120,140,-771 rings=10 points=1 remaining=3 cards=5"
            $line = "[Rooms17] $role r=2 COMBO_END at=-360,11,-1600"
            $badRecords = @(
                $logs[$role] + [Environment]::NewLine + $extra
                $logs[$role].Replace($line, '') + [Environment]::NewLine + $line
            )
            foreach ($bad in $badRecords) {
                Set-Content -LiteralPath "$dir/$token-$role.log" -Value $bad
                $failed = $false
                try { & $checker -Destination $dir -Token $token -PluginVersion $version }
                catch { $failed = $true; $rejected++ }
                if (!$failed) { throw "Accepted duplicate or misplaced action for $mode $role." }
            }
        }
        Set-Content -LiteralPath "$dir/$token-$role.log" -Value $logs[$role]
    }
    if ($mode -ceq 'advanced-conflict') {
        # Two matching logs may still describe an obsolete style or a disabled replacement.
        foreach ($fault in @{'202/Scout/Listen'='202/Scout/Bowler'; 'cards=1,2,3,4,5'='cards=1004,2,3,4,5'
            'cards=1,2,3,4,5 bell='='cards=1005,2,3,4,5 bell='
            'cards=1,2,3,4'='cards=1006,2,3,4'; 'cards=1,2,3'='cards=1007,2,3'}.GetEnumerator()) {
            foreach ($role in 'host','one') {
                $bad = $logs[$role].Replace($fault.Key, $fault.Value)
                if ($bad -ceq $logs[$role]) { throw "Missing sample for $($fault.Key)" }
                Set-Content -LiteralPath "$dir/$token-$role.log" -Value $bad
            }
            $failed = $false
            try { & $checker -Destination $dir -Token $token -PluginVersion $version }
            catch { $failed = $true; $rejected++ }
            if (!$failed) { throw "Accepted two matching invalid logs for $($fault.Key)" }
        }
        foreach ($role in 'host','one') { Set-Content -LiteralPath "$dir/$token-$role.log" -Value $logs[$role] }
    }
}
Write-Host "Synthetic shortcuts only. Accepted $($modes.Count) samples and rejected $rejected faults."
