#Requires -Version 7.0
[CmdletBinding()]
param([string]$Destination = [IO.Path]::GetTempPath())
$ErrorActionPreference = 'Stop'
$label = 'synthetic-' + [guid]::NewGuid().ToString('N').Substring(0,10)
$dir = (New-Item -ItemType Directory -Path (Join-Path $Destination $label)).FullName
$checker = "$PSScriptRoot/Check-LobbyEvidence.ps1"
function Get-FixtureDigest([string]$Value) {
    $stream = [IO.MemoryStream]::new([Text.Encoding]::UTF8.GetBytes($Value))
    try { return (Get-FileHash -InputStream $stream).Hash }
    finally { $stream.Dispose() }
}
function Test-LobbySample([string]$Mode, [string]$Fault) {
    $token = 'lobby17_' + [guid]::NewGuid().ToString('N')
    $full = 'ratlab.advanced=0.0.24|ratlab.api=0.0.24|ratlab.config=0.0.24|ratlab.qol=0.0.24'
    $maps = $Mode -ceq 'maps'
    if ($maps) { $full = $full.Replace('ratlab.qol=', 'ratlab.maploader=0.0.24|ratlab.qol=') + '|ratlab.rooms=0.0.24' }
    $guest = if ($Mode -ceq 'missing') { 'ratlab.api=0.0.24|ratlab.config=0.0.24' } else { $full }
    $status = if ($Mode -ceq 'missing') { 'missing' } else { 'match' }
    $cfg = if ($Mode -ceq 'missing') { '' } else { 'ratlab.advanced.cfg:1:AB|ratlab.qol.cfg:1:CD' }
    $stages = 'before','on','restored','ShuffleGoals-off','ShuffleGoals-restored','ExpandedGoals-off','ExpandedGoals-restored'
    $writes = 'ratlab.advanced/Chef/Cloak,ratlab.advanced/Chef/Cloak,ratlab.advanced/Match/ShuffleGoals,ratlab.advanced/Match/ShuffleGoals,ratlab.advanced/Match/ExpandedGoals,ratlab.advanced/Match/ExpandedGoals'
    $root = 'three'
    if ($maps) {
        $root = 'four'
        $cfg += '|ratlab.rooms.cfg:1:EF'
        $stages += @(1..20 | ForEach-Object { "choice-$_" })
        $writes += ',' + (('Mode,Room,Room,Mode,Drawing,Drawing,Drawing,Drawing,Drawing,Drawing,Drawing,Drawing,Mode,Layout,Layout,Layout,Layout,Mode,Mode,Mode'.Split(',') |
            ForEach-Object { 'ratlab.rooms/Match/' + $_ }) -join ',')
    }
    Set-Content -LiteralPath "$dir/$token-permit" -Encoding ascii -Value $Mode
    [IO.File]::WriteAllText("$dir/$token-one-config-before.txt",$cfg)
    [IO.File]::WriteAllText("$dir/$token-one-config-after.txt",$(if ($Fault -eq 'disk') { 'altered' } else { $cfg }))
    foreach ($role in 'host','one') {
        $local = if ($role -ceq 'host') { $full } else { $guest }
        $screen = if ($role -ceq 'host') { 'LobbySettingsScreen readonly=False' } else { 'PauseScreen readonly=True' }
        $rows = @(
            "boot token=$token mode=$Mode batch=True loopback=127.0.0.1:27841",
            'OK offline silent isolated','OK channel ratlab.lobby.2','OK native names host and one',
            "reports local=$local host=$full one=$guest",
            'OK visible lobby note',
            "f8 screen=$screen",
            "roster host=match one=$status names=host,one version=0.0.24",
            'OK host module details','OK guest module details',
            "OK $root top level buttons only",'OK room capacity and rescue live in one page','OK advanced enable and role settings',
            'OK one rat role preview on advanced','OK one rat role preview on roles','OK two independent task feature rows',
            'OK three shuffle choices and complete table','shuffle plans=123','OK three selected tasks and full pool',
            'OK disabled magician opens without enabling','OK strongman five separate settings','OK chef utilities separate from styles',
            'OK left details never toggle or write','OK nested back returns to each parent',
            'OK rats magician off','OK map traps off','OK chef skills scarecrow 13',
            'OK chef cloak off','OK chef cloak on','OK chef cloak restored',
            'OK f8 closed and note restored','OK wall shows Use prompt','OK wall Use opened correct panel',
            'OK lobby state released','OK profile still isolated')
        if ($role -ceq 'host' -or $Mode -cne 'missing') { $rows += 'OK channel ratlab.advanced.v24' }
        if ($maps) { $rows += 'OK channel ratlab.rooms.7.0.0.24','OK initial named map selection','OK host drawing navigation preserves selections','OK original map restored' }
        if ($maps -and $role -ceq 'host') { $rows += 'OK host drawing stops at upper bound' }
        foreach ($stage in $stages) {
            $bit = if ($stage -eq 'on') { '1' } else { '0' }
            $shuffle = [int]($stage -ne 'ShuffleGoals-off')
            $pool = [int]($stage -ne 'ExpandedGoals-off')
            $selected = '0000'
            if ($stage -match '^choice-(\d+)$') {
                $selected = @('1000','1100','1000','2000','2001','2002','2003','2004','2003','2002','2001','2000',
                    '3000','3010','3020','3010','3000','2000','1000','0000')[[int]$Matches[1] - 1]
                $rows += "map stage=$stage mode=$($selected[0]) room=$($selected[1]) layout=$($selected[2]) drawing=$($selected[3]) readonly=$($role -eq 'one')",
                    "OK readable map hints $stage","OK named selection $stage","OK matching selection $stage"
            } elseif ($stage -match '^(ShuffleGoals|ExpandedGoals)-') {
                $rows += "OK isolated switch $stage","OK matching switch $stage"
            }
            $preview = 'D\t按当前人数，抽到职业 1 只，普通鼠 0 只。'
            $rules = [regex]::Unescape((@(
                'P\t\t','P\tratlab.qol\t房间与救援','N\t总人数\t12\t1','D\t已连入 2 人','E',
                'P\tratlab.advanced\t进阶对抗','B\t启用进阶对抗\t1',$preview,
                'P\tratlab.advanced/page.rats\t老鼠职业','F\tratlab.advanced/page.rats/job.magician\t魔术师\t0','E',$preview,'E',
                'P\tratlab.advanced/page.chefs\t厨师流派','F\tratlab.advanced/page.chefs/style.scarecrow\t守望者\t1',
                'N\t稻草人时长（秒）\t13\t1','E',"F\tratlab.advanced/page.chefs/style.cloak\t隐行者\t$bit",
                'D\t空手隐身，完全显形后冷却 8 秒。','E','E','P\tratlab.advanced/page.common\t厨师通用','B\t屏息\t1','E',
                'P\tratlab.advanced/page.map\t地图与任务','B\t强化鼠夹\t0',
                "F\tratlab.advanced/page.map/host.goals\t随机任务点\t$shuffle",
                'B\t警报器和接线盒\t1','B\t咖啡机、电视和酒瓶\t1','B\t保险箱和密码纸\t1','D\t当前有 123 套摆位。','E',
                "F\tratlab.advanced/page.map/host.expanded-goals\t扩展任务池\t$pool",
                'B\t两台微波炉同时运转\t1','B\t堵住男女厕马桶\t1','B\t厨房门留缝\t1','E','E','E','') -join '\n'))
            if ($maps) {
                $choice = switch ($selected) {
                    '0000' { '原餐厅' }
                    '1000' { '餐厅捷径\nC\t捷径房间\t随机' }
                    '1100' { '餐厅捷径\nC\t捷径房间\t备货间' }
                    '2000' { '拼房挑战\nC\t拼房地图\t随机生成' }
                    '2001' { '拼房挑战\nC\t拼房地图\t码头' }
                    '2002' { '拼房挑战\nC\t拼房地图\t双闸回廊' }
                    '2003' { '拼房挑战\nC\t拼房地图\t折返廊' }
                    '2004' { '拼房挑战\nC\t拼房地图\t房主自带图' }
                    '3000' { '原房重组\nC\t房间布局\t随机' }
                    '3010' { '原房重组\nC\t房间布局\t交错厨房' }
                    '3020' { '原房重组\nC\t房间布局\t并排厨房' }
                }
                # Deliberately vary the surrounding copy. Only the information needed to act matters.
                if ($selected[0] -eq '1') {
                    $choice += '\nD\t增加近路，服务铃按进阶设置。\nD\t全员使用同版进阶和地图扩展。'
                } elseif ($selected[0] -in '2','3') {
                    $choice += '\nD\t本局沿用原餐厅。保留进阶时可选捷径。'
                }
                if ($selected -eq '2004') {
                    $choice += '\nD\t开局时房主共享 Practice.room，客机无需复制。\nD\tBepInEx/config/RatLab/Layouts/'
                }
                if ($Fault -eq 'staleFolder' -and $stage -eq 'choice-9') { $choice += '\nD\tBepInEx/config/RatLab/Layouts/' }
                if ($Fault -eq 'blockedShortcut' -and $selected -eq '1000') { $choice += '\nD\t进阶下捷径禁用，本局用原餐厅。' }
                $rules += [regex]::Unescape("P\tratlab.rooms\t地图玩法\nC\t地图模式\t$choice\nE\n")
            }
            if ($Fault -eq 'oversize') { $rules += '单' * 5500 }
            if ($Fault -eq 'wrongPreview') { $rules = $rules.Replace('普通鼠 0 只','普通鼠 1 只') }
            if ($Fault -eq 'wrongGroup') { $rules = $rules.Replace('保险箱和密码纸','厨房门留缝') }
            if ($Fault -eq 'otherSwitch' -and $stage -eq 'ShuffleGoals-off') { $rules = $rules.Replace([regex]::Unescape('B\t屏息\t1'),[regex]::Unescape('B\t屏息\t0')) }
            if ($Fault -eq 'choiceIndex') { $rules = $rules.Replace('并排厨房','2') }
            if ($Fault -eq 'choiceLeak') { $rules = $rules.Replace('并排厨房',[regex]::Unescape('并排厨房\t交错厨房')) }
            if ($Fault -eq 'staleChoice' -and $role -eq 'one') { $rules = $rules.Replace('并排厨房','交错厨房') }
            if ($Fault -eq 'notRestored' -and $stage -eq 'choice-20') { $rules = $rules.Replace('原餐厅','拼房挑战') }
            if ($Fault -eq 'wrongHostDrawing') { $rules = $rules.Replace('房主自带图','折返廊') }
            if ($Fault -eq 'wrongFolder') { $rules = $rules.Replace('BepInEx/config/RatLab/Layouts/','Layouts/') }
            if ($Fault -eq 'wrongFile') { $rules = $rules.Replace('Practice.room','Practice.txt') }
            if ($Fault -eq 'guestCopy') { $rules = $rules.Replace('客机无需复制','客机必须复制') }
            if ($Fault -eq 'noConflict') { $rules = $rules.Replace('本局沿用原餐厅','当前地图可用') }
            if ($Fault -eq 'noRequirements') { $rules = $rules.Replace('同版进阶和地图扩展','各自的配置') }
            if ($Fault -eq 'staleDrawing' -and $stage -eq 'choice-9') { $rules = $rules.Replace('折返廊','房主自带图') }
            if ($Fault -eq 'wrongDrawing') { $rules = $rules.Replace('双闸回廊','折返廊') }
            if ($Fault -eq 'noDrawing') { $rules = $rules.Replace([regex]::Unescape('C\t拼房地图\t随机生成\n'),'') }
            if ($Fault -eq 'wrongPlans') { $rules = $rules.Replace('123 套摆位','321 套摆位') }
            if ($Fault -eq 'oldPool') { $rules = $rules.Replace('两台微波炉同时运转','过期任务标题') }
            if ($Fault -eq 'wrongParent') { $rules = $rules.Replace('page.chefs/style.cloak','page.rats/style.cloak') }
            if ($Fault -eq 'noNoteData') { $rules = $rules.Replace('隐身，','潜行，') }
            if ($Fault -eq 'extraChange' -and $stage -eq 'on') { $rules = $rules.Replace([regex]::Unescape('B\t屏息\t1'),[regex]::Unescape('B\t屏息\t0')) }
            if ($Fault -eq 'onePlayer') { $rules = $rules.Replace('已连入 2 人','已连入 1 人') }
            if ($Fault -eq 'badEnd') { $rules = $rules.Substring(0,$rules.Length - 2) }
            if ($Fault -eq 'wrongRoot') { $rules = $rules.Substring(4) }
            if ($Fault -eq 'duplicateFeature') { $rules += [regex]::Unescape("F\tratlab.advanced/page.chefs/style.cloak\t隐行者\t$bit\n") }
            if ($Fault -eq 'stale' -and $role -eq 'one') { $rules = $rules.Replace('完全显形','显形') }
            $rows += "snapshot=$stage sha256=$(Get-FixtureDigest $rules) bytes=$([Text.Encoding]::UTF8.GetByteCount($rules))"
            if ($Fault -eq 'snapshot' -and $role -eq 'host') { $rules += 'lost' }
            [IO.File]::WriteAllText("$dir/$token-$role-rules-$stage.txt",$rules)
        }
        if ($role -ceq 'host') {
            $rows += 'OK right switch changes only cloak on','OK right switch changes only cloak restored',
                'OK only cloak changed twice','OK only expected settings changed',"changes=$writes"
            if ($Fault -eq 'wrongWrite') { $rows = $rows -replace '/ShuffleGoals,','/ShuffleSafe,' }
            if ($Fault -eq 'missingUpperBound') { $rows = $rows -notmatch 'host drawing stops at upper bound' }
            if ($Fault -eq 'wrongSwitch') { $rows = $rows -notmatch 'right switch changes only cloak on' }
        } else {
            $hash = Get-FixtureDigest $cfg
            $rows += 'OK original pause controls hidden','OK ordinary pause restored','OK guest close restored pause layout',
                'OK guest has details button and noninteractive value',
                'OK guest controls navigation only','OK guest config unchanged writes=0',
                "guest writes=0 baseline=$hash final=$hash",'sync=on elapsedMs=500','sync=restored elapsedMs=100'
            switch ($Fault) {
                'unsafe' { $rows = $rows -replace 'readonly=True','readonly=False' }
                'noNote' { $rows = $rows -notmatch 'visible lobby note' }
                'buttons' { $rows = $rows -notmatch 'navigation only' }
                'native' { $rows = $rows -notmatch 'original pause controls' }
                'restore' { $rows = $rows -notmatch 'ordinary pause restored' }
                'wall' { $rows = $rows -notmatch 'wall Use opened' }
                'details' { $rows = $rows -notmatch 'guest module details' }
                'writes' { $rows = $rows -replace 'writes=0','writes=1' }
                'wrongStatus' { $rows = $rows -replace 'one=missing','one=match' }
                'wrongModules' { $rows = $rows -replace 'ratlab.api=0.0.24','ratlab.api=0.0.15' }
                'slow' { $rows = $rows -replace 'elapsedMs=500','elapsedMs=501' }
                'exception' { $rows += 'InvalidOperationException: broken' }
                'duplicate' { $rows += 'OK three top level buttons only' }
                'oldChannel' { $rows = $rows -replace 'ratlab\.lobby\.2','ratlab.lobby.1' }
                'oldAdvanced' { $rows = $rows -replace 'ratlab\.advanced\.v24','ratlab.advanced.v23' }
                'oldRooms' { $rows = $rows -replace 'ratlab\.rooms\.7\.0\.0\.24','ratlab.rooms.7.0.0.23' }
                'unloadedAdvanced' { $rows += 'OK channel ratlab.advanced.v24' }
                'root' { $rows = $rows -notmatch 'three top level' }
                'back' { $rows = $rows -notmatch 'nested back' }
                'detailWrite' { $rows = $rows -notmatch 'left details' }
                'guestSwitch' { $rows = $rows -notmatch 'noninteractive value' }
                'missingStrongman' { $rows = $rows -notmatch 'strongman five' }
                'editableChoice' { $rows = $rows -replace 'drawing=2 readonly=True','drawing=2 readonly=False' }
                'missingMapStep' { $rows = $rows -notmatch 'map stage=choice-7 ' }
                'missingReadback' { $rows = $rows -notmatch 'host drawing navigation' }
                'guestArrows' { $rows += 'OK host drawing stops at upper bound' }
                'clippedDrawing' { $rows = $rows -notmatch 'readable map hints choice-8$' }
                'wrongRootCount' { $rows = $rows -replace 'four top level','three top level' }
            }
        }
        $rows += "PASS checks=20 token=$token"
        $rows | ForEach-Object { "[Lobby17] $role $_" } | Set-Content -LiteralPath "$dir/$token-$role.log" -Encoding utf8
    }
    try { & $checker -Destination $dir -Token $token -PluginVersion '0.0.24' }
    catch {
        if (!$Fault) { throw }
        Write-Host "Rejected synthetic $Fault ($($_.Exception.Message))"
        return
    }
    if ($Fault) { throw "Checker accepted invalid synthetic record $Fault." }
}
Test-LobbySample both ''
Test-LobbySample missing ''
Test-LobbySample maps ''
foreach ($fault in 'unsafe','noNote','buttons','native','restore','wall','details','writes','disk','wrongModules','stale','snapshot','slow','exception','duplicate',
    'oldChannel','oldAdvanced','root','back','detailWrite','guestSwitch','wrongSwitch','missingStrongman','wrongParent','noNoteData','extraChange','duplicateFeature',
    'badEnd','wrongRoot','onePlayer','oversize','wrongPreview','wrongGroup','otherSwitch','wrongWrite','wrongPlans','oldPool') {
    Test-LobbySample both $fault
}
Test-LobbySample missing wrongStatus
Test-LobbySample missing unloadedAdvanced
foreach ($fault in 'oldRooms','choiceIndex','choiceLeak','staleChoice','notRestored','editableChoice','missingMapStep','wrongRootCount','wrongDrawing','noDrawing',
    'wrongHostDrawing','wrongFolder','wrongFile','guestCopy','noConflict','noRequirements','staleDrawing','staleFolder','blockedShortcut','missingReadback',
    'missingUpperBound','guestArrows','clippedDrawing') {
    Test-LobbySample maps $fault
}
Write-Host "Synthetic checks passed in $label. No games launched."
