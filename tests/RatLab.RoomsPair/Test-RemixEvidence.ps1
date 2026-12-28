#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination,[switch]$CaptureOnly)
$ErrorActionPreference='Stop'
$dir=(New-Item -ItemType Directory -Path (Join-Path $Destination ('synthetic-remix-'+[guid]::NewGuid().ToString('N')))).FullName
Set-Content -LiteralPath "$dir/SYNTHETIC.txt" -Value 'Offline validation samples only. No gameplay, permission or live evidence.'
$checker="$PSScriptRoot/Check-RoomsEvidence.ps1"
$ids=((1..5|ForEach-Object {[guid]::NewGuid().ToString('N')}) -join ',')
$module=[guid]::NewGuid().ToString('N')
$rejected=0
if ($CaptureOnly) { . "$PSScriptRoot/Test-CaptureRecords.ps1" }
function New-TrialLog([string]$role) {
    $line="[Rooms17] $role"
    $moduleHere=!$missing -or $role -ceq 'host'
    $moduleId=if($moduleHere){$module}else{'absent'}
    "$line r=0 boot token=$token missing=$missing batch=True loopback=127.0.0.1:27841"
    if($moduleHere){"$line r=0 channel=ratlab.rooms.7.0.0.23"}
    "$line r=0 version=0.0.23 modules=$ids rooms=$moduleId"
    "$line r=0 OK silent, local transport, isolated profile"
    foreach ($r in 1..$rounds) {
        $rat=if ($r -eq 1 -and $mode -ne 'capture-e'){'one'}else{'host'}
        $choice=if ($role -eq 'host'){$layout+1}else{0}
        $selected=if ($role -eq 'host'){3}else{0}
        $built=if ($role -eq 'host'){2}else{1}
        $mouse=$role -eq $rat
        $slot=if($CaptureOnly -and $layout -eq 4){0}elseif($single){[int][string]$mode[1]}else{2-$r}
        $theme=2-$slot
        $seed=240+12*($theme-1)+6*$slot+$layout
        $prefix="$line r=$r"
        $guest=if($mode -ceq 'reconnect' -and $r -eq 2){7}else{1}
        $chefId=if($rat -eq 'one'){0}else{$guest}
        $ratId=if($rat -eq 'one'){$guest}else{0}
        if($mode -ceq 'reconnect'){"$prefix SESSION index=$r fresh=True guest=$guest"}
        "$prefix TRIAL case=$mode module=$moduleHere mode=$selected room=0 layout=$choice advanced=$($role -eq 'host' -and $advanced) reset=False"
        if ($role -ceq 'host' -and !$advanced) {"$prefix OFFER mode=3 bytes=6 seed=$seed"}
        "$prefix OK expected game, roles and activation"
        if ($live) {
            "$prefix OK control blocked under loading mask after map release and restored on play"
            "$prefix LIVE mode=3 seed=$seed layout=$layout spot=$slot theme=$theme built=$built mask=False"
            "$prefix OK expected native geometry present"
            "$prefix OK native two-star bell and alarm draw"
            "$prefix OK cards on native game screen"
            $place=if ($slot -eq 0) { if ($layout -eq 3){'东南办公室茶几'}else{'办公室茶几'} } else { if ($layout -eq 3){'东北备货间货架'}else{'备货间货架'} }
            $bell=if ($slot -eq 0){@('53855,1452,37670','42145,1452,58330','50145,1452,58330','51855,1452,43670','53855,1452,37670','53855,1452,37670')[$layout]}
                else{@('43775,1384,58700','51775,1384,58700','43775,1384,58700','51775,1384,58700','43775,1384,58700','43775,1384,58700')[$layout]}
            $alarm=@('55761,1248,54000','53000,1248,35239','53000,1248,35239','43400,1248,41229','55761,1248,47100','55761,1248,47100')[$layout]
            $cage=@('51650,1000,58350','52100,1000,41450','52600,1000,44450','45000,1000,56000','51200,1000,58200','51200,1000,58200')[$layout]
            $where=@('东厨东墙','东厨南墙','东厨南墙','西侧备货间南墙','东厨东墙','东厨东墙')[$layout]
            "$prefix LABEL goal=RingBell location=$place title=• 连续敲响服务铃 card=<i>地点 $place short=• 连续敲响服务铃 <size=70%>($place)</size>"
            "$prefix LABEL goal=TriggerAlarm location=$where title=• 计时器出现指定数字时按警报器 card=<i>地点 $where short=• 计时器出现指定数字时按警报器 <size=70%>($where)</size>"
            if ($layout -eq 3) { "$prefix OK D cage faces east and starts closed" }
            "$prefix OK original network fixtures at expected positions"
            "$prefix OK both bodies at remix spawns"
            "$prefix identity=remix/$seed/$layout/$slot/$theme|${chefId}:11|${ratId}:12|RingBell,TriggerAlarm|19:$cage|22:$bell|23:$alarm"
            "$prefix OK both peers agree on map, stations, players, cards"
            "$prefix FOOD id=41 owner=0 site=0 mm=42250,1080,49720 delta=0"
            "$prefix FOOD id=42 owner=0 site=1 mm=46720,1080,54750 delta=0"
            "$prefix PANTRY count=2 ids=41,42 selected=41"
            "$prefix OK both peers agree on existing food and doorway sites"
            if ($mode -eq 'reconnect' -and $r -eq 1){
                "$prefix DETACHED menu=True sync=False root=False anchors=False mask=False"
                continue
            }
            if ($layout -ge 4) {
                "$prefix TRACK owner=$mouse startX=43000 endX=53000 endZ=48000 seen=90 near=7 largest=350"
                if ($mouse) { "$prefix WALK door=5 direction=east crossings=1 z=47998 steps=223 distance=11650 peak=75 low=1001 high=1012" }
            }
            if ($CaptureOnly) { New-CaptureRecords; return }
            if ($mouse) {"$prefix OK mouse is beside existing network food"}
            "$prefix HELD id=41 owner=$(2-$r) instant=False"
            "$prefix EAT id=41 meals=1 goals=0 stars=2"
            foreach ($n in 1,2) {
                if ($n -eq $r) {
                    $goal='RingBell'
                    if ($mouse) {
                        "$prefix OK mouse in reach of remix bell"
                        "$prefix BELL original=True rings=10"
                    }
                    "$prefix NOTICE goal=RingBell title=$($rat)连续敲响了服务铃！"
                } else {
                    $goal='TriggerAlarm'
                    if ($mouse) {
                        "$prefix OK mouse in reach of remix alarm"
                        "$prefix PRESS index=1 target=7 display=17:00"
                        "$prefix PRESS index=2 target=4 display=40:00"
                        "$prefix PRESS index=3 target=8 display=85:00"
                    }
                    "$prefix NOTICE goal=TriggerAlarm title=$($rat)触发了警报器！"
                }
                "$prefix SCORE goal=$goal points=$n remaining=$(2-$n)"
            }
            "$prefix OK native remix score screen and rat victory"
            "$prefix END result=RatsCompletedGoals points=2 rings=10 presses=3 stars=0"
        } elseif ($advanced) {
            "$prefix ADVANCED active=True epoch=121 map=False stars=4"
            "$prefix identity=advanced/121|0:11|1:12"
            "$prefix OK both peers agree on map, stations, players, cards"
        } else {
            "$prefix OK cards on native game screen"
            "$prefix GATE wall=wall_ventilation_hole (2) rays=18 threshold=0"
            "$prefix GATE wall=wall_ventilation_hole (3) rays=18 threshold=0"
            "$prefix OK original mouse, chef and cage spawn positions"
            "$prefix OK service bell restored"
            "$prefix WORLD room=0 doors=closed stars=4 cards=5"
            "$prefix DECLINED mode=3 active=False stars=4 cards=5"
            "$prefix identity=native|0:11|1:12|StealRing,GasLeak,ChewCables,PlayTape,RingBell|20,30,50|-143,130,290|-535,23,-769"
            "$prefix OK both peers agree on map, stations, players, cards"
        }
        "$prefix RELEASE sync=False plan=False root=False anchors=False mask=False"
        "$prefix OK world and fixtures released"
        "$prefix RETURN count=4 enabled=False shortcut=0"
    }
    "$line r=$($rounds+1) TRIAL case=$mode module=$moduleHere mode=0 room=0 layout=0 advanced=False reset=True"
    "$line r=$($rounds+1) OK clean exit"
    "$line r=$($rounds+1) PASS checks=31 token=$token"
}
$modes=if($CaptureOnly){'capture-d','capture-e','capture-f','capture-open','capture-drop'}
    else{'e1','e0','a0','a1','b0','b1','c0','c1','d0','d1','f0','f1','remix','reconnect','missing-remix','advanced-conflict'}
foreach ($mode in $modes) {
    $single=$mode -cmatch '^[a-f][01]$'
    $layout=if($single){[int]$mode[0]-[int][char]'a'}else{4}
    if ($CaptureOnly) { $layout=if($mode -in 'capture-d','capture-open'){3}elseif($mode -eq 'capture-f'){5}else{4} }
    $advanced=$mode -eq 'advanced-conflict'
    $missing=$mode -eq 'missing-remix'
    $live=!$advanced -and !$missing
    $rounds=if ($mode -cin 'remix','reconnect'){2}else{1}
    $token='rooms17_'+[guid]::NewGuid().ToString('N')
    Set-Content -LiteralPath "$dir/$token-permit" -Value $mode
    $original=@{}
    foreach ($role in 'host','one') {
        $original[$role]=(New-TrialLog $role) -join [Environment]::NewLine
        Set-Content -LiteralPath "$dir/$token-$role.log" -Value $original[$role]
    }
    & $checker -Destination $dir -Token $token -PluginVersion 0.0.23
    $faults=@(
        @{a='rooms.7.';b='rooms.6.'}
        @{a='OFFER mode=3 bytes=6';b='OFFER mode=3 bytes=5'}
        @{a='mode=0 room=0 layout=0 advanced=False reset=False';b='mode=3 room=0 layout=0 advanced=False reset=False'}
        @{a='RELEASE sync=False';b='RELEASE sync=True'}
        @{a='RETURN count=4';b='RETURN count=2'}
        @{a='OK clean exit';b='missing exit'}
        @{a=' PASS ';b=' SKIP '}
        @{a='OK both peers agree';b='OK peer absent'}
        @{a='|0:11|';b='|0:110|';single=$true}
    )
    if ($live) {
        $faults+=@(
            @{a='FOOD id=41 owner=0';b='FOOD id=41 owner=1'}
            @{a='site=1 mm=46720';b='site=1 mm=46920'}
            @{a='instant=False';b='instant=True';single=$true}
            @{a='delta=0';b='delta=1201'}
            @{a='42250,1080,49720';b='43250,1080,49720';single=$true}
            @{a='HELD id=41';b='HELD id=42'}
            @{a='meals=1 goals=0';b='meals=1 goals=1'}
            @{a='selected=41';b='selected=45'}
            @{a='SESSION index=2 fresh=True';b='SESSION index=2 fresh=False'}
            @{a='guest=7';b='guest=0'}
            @{a='guest=7';b='guest=1';single=$true}
            @{a='|7:11|0:12|';b='|1:11|0:12|'}
            @{a='|7:11|0:12|';b='|0:11|7:12|'}
            @{a='[Rooms17] one r=1 DETACHED ';b="NullReferenceException: TeleportTube.Update()`n[Rooms17] one r=1 DETACHED "}
            @{a='DETACHED menu=True';b='DETACHED menu=False'}
            @{a='built=2 mask';b='built=1 mask'}
            @{a='built=1 mask';b='built=2 mask'}
            @{a='control blocked';b='control allowed';single=$true}
            @{a='theme=1';b='theme=2'}
            @{a='layout=4 spot=';b='layout=3 spot='}
            @{a='door=5';b='door=4'}
            @{a='near=7';b='near=0'}
            @{a='z=47998';b='z=46500'}
            @{a='endX=53000';b='endX=47000'}
            @{a='peak=75';b='peak=600'}
            @{a='steps=223';b='steps=12'}
            @{a='distance=11650';b='distance=1640'}
            @{a='target=7';b='target=8'}
            @{a='index=2';b='index=1'}
            @{a='55761,1248,47100';b='53761,1248,47100'}
            @{a='45000,1000,56000';b='52400,1000,54850'}
            @{a='D cage faces east';b='D cage faces west';single=$true}
            @{a='22:';b='23:'}
            @{a='东厨东墙';b='东厨南墙'}
            @{a='one触发了警报器';b='host触发了警报器'}
            @{a='remaining=1';b='remaining=0'}
            @{a='points=2';b='points=1'}
            @{a='presses=3';b='presses=4'}
            @{a='RatsCompletedGoals';b='RatsCaught'}
            @{a='BELL original=True';b='BELL original=False'}
        )
    } else {
        $faults+=@(
            @{a='rooms=absent';b='rooms=unexpected'}
            @{a='ADVANCED active=True';b='ADVANCED active=False'}
            @{a='advanced=True reset=False';b='advanced=False reset=False'}
            @{a='DECLINED mode=3';b='DECLINED mode=2'}
            @{a='doors=closed';b='doors=open'}
            @{a='-143,130,290';b='53761,1248,47100'}
        )
    }
    if ($CaptureOnly) {$faults+=$captureFaults}
    foreach ($fault in $faults) {
        $changed=$false
        foreach ($role in 'host','one') {
            $sample=$original[$role]
            if (!$fault.single -or $role -eq 'one') {$sample=$sample.Replace($fault.a,$fault.b)}
            if ($sample -cne $original[$role]) {$changed=$true}
            Set-Content -LiteralPath "$dir/$token-$role.log" -Value $sample
        }
        if (!$changed) {continue}
        $failed=$false
        try { & $checker -Destination $dir -Token $token -PluginVersion 0.0.23 }
        catch {$failed=$true;$rejected++}
        if (!$failed) {throw "Accepted invalid trial record $($fault.a)"}
    }
    foreach ($role in 'host','one') {Set-Content -LiteralPath "$dir/$token-$role.log" -Value $original[$role]}
}
Write-Host "Synthetic remix logs only. Accepted $($modes.Count) mock runs, rejected $rejected faults."
