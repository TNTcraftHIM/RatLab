#Requires -Version 7.0
[CmdletBinding()]
param([string]$Destination = [IO.Path]::GetTempPath())
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/LobbyLabels.ps1"
$catalog = Import-LobbyLabels
$byTitle = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
foreach ($key in $catalog.Keys) { $byTitle[$catalog[$key][0]] = $key }
foreach ($tag in 'room.connected,2','rats.draw,1,0','map.sites,384','map.goals,3','map.goals,4','chef.cloak,8',
    'pool.pour-note,85,100,15','pool.sinks-note,8','job.wisp,10,1.5','map.traps,12') {
    $byTitle[(Get-LobbyLabel $tag)] = $tag
}
$taggedRows = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
function Add-FixtureLabels([string]$Text) {
    $result = foreach ($entry in $Text.Split([char]10)) {
        if (!$entry -or $entry -ceq 'E' -or $entry -ceq "P`t`t" -or $entry.Contains("`t@")) { $entry; continue }
        if (!$taggedRows.ContainsKey($entry)) {
            $parts = $entry.Split([char]9)
            $column = if ($parts[0] -in 'P','F') { 2 } else { 1 }
            $tag = $byTitle[[string]$parts[$column]]
            if ($parts[0] -eq 'C') { $tag += '|' + $byTitle[[string]$parts[2]] }
            $taggedRows[$entry] = "$entry`t@$tag"
        }
        $taggedRows[$entry]
    }
    return $result -join [char]10
}
function Get-FixtureSliders([string]$List) {
    foreach ($pair in $List.Split(' ')) {
        $key,$value = $pair.Split('=')
        if ($key -ne 'chef.watch') { $key = 'skill.' + $key }
        $number,$scale = $value.Split('/')
        if (!$scale) { $scale = 1 }
        "N\t$(Get-LobbyLabel $key)\t$number\t$scale\t@$key"
    }
}
$ratSliders = [ordered]@{
    trickster='decoy-cd=30 decoy=22/10 boost=2 acceleration=35'
    fighter='fighter-cd=45 stamina=4 escape=10'
    puppeteer='mask-cost=5 mask-drain=10/10 puppet-cd=20'
    scout='scan=4 scan-rest=12 scan-refill=6'
    glider='glide-cost=18 glide-drop=6/10 glide-speed=25 glide-sprint=45 kick-cost=25'
    wildcard='rotation=30'
    wisp=''
    medium='spirit=16 spirit-rest=10 spirit-refill=3'
    shaman='thunder-cd=90'
    magician='swap-cd=20 swap-cost=15'
}
$ratRows = @(foreach ($job in $ratSliders.Keys) {
    "F\tratlab.advanced/host.enabled/page.rats/job.$job\t$(Get-LobbyLabel "roles:job.$job")\t$([int]($job -notin 'magician','wisp'))"
    if ($job -ceq 'fighter') { 'D\t爆发时冲刺不耗体力。被抓后连按技能键可挣脱并爆发，两招共用冷却。' }
    if ($job -ceq 'wisp') { "D\t$(Get-LobbyLabel 'job.wisp,10,1.5')\nD\t$(Get-LobbyLabel 'job.wisp.note')" }
    else { Get-FixtureSliders $ratSliders[$job] }
    'E'
}) -join '\n'
$echoRows = (Get-FixtureSliders 'warning=18/10 echo=15/10') -join '\n'
$wardenRows = (Get-FixtureSliders 'scarecrow=13 chef.watch=6/10 recall-windup=8/10') -join '\n'
$hunterRows = (Get-FixtureSliders 'hunt-time=20 hunt-speed=25 hunt-pressure=15') -join '\n'
$commonRows = (Get-FixtureSliders 'chef-cd=30 chef-mid-cd=26 chef-large-cd=22 breath=5 breath-cd=20 cage-cd=60') -join '\n'
$label = 'synthetic-' + [guid]::NewGuid().ToString('N').Substring(0,10)
$dir = (New-Item -ItemType Directory -Path (Join-Path $Destination $label)).FullName
$checker = "$PSScriptRoot/Check-LobbyEvidence.ps1"
function Get-FixtureDigest([string]$Value) {
    $stream = [IO.MemoryStream]::new([Text.Encoding]::UTF8.GetBytes($Value))
    try { return (Get-FileHash -InputStream $stream).Hash }
    finally { $stream.Dispose() }
}
function Get-FixtureFighter([string]$Name, [int]$Presses) {
    $heading = if ($english) { 'Button=Back to Rat Roles | Title=Brawler | Note=Burst lets you sprint for free. Tap your skill repeatedly when caught to break free and burst. Both share a cooldown.' }
        else { 'Title=格斗家 | Note=爆发时冲刺不耗体力。被抓后连按技能键可挣脱并爆发，两招共用冷却。' }
    $stats = if ($role -ceq 'host') { "Step=爆发与挣脱冷却（秒）/-/45/+ | Step=冲刺免耗时长（秒）/-/4/+ | Step=挣脱所需按键（次）/-/$Presses/+" }
        elseif ($english) { "Value=Shared cooldown (s)/45 | Value=Free sprint (s)/4 | Value=Presses to escape/$Presses" }
        else { "Value=爆发与挣脱冷却（秒）/45 | Value=冲刺免耗时长（秒）/4 | Value=挣脱所需按键（次）/$Presses" }
    return "view=$Name active=[$heading | $stats]"
}
function Get-FixturePool([string]$Stage, [int]$Candles, [int]$Pour, [int]$Priority = 0, [int]$Sinks = 0) {
    $values = "$toggleKind=$(Get-LobbyLabel 'pool.priority' $english)/$($toggle[$Priority]) | Note=$(Get-LobbyLabel 'pool.priority-note' $english)"
    $values += " | $toggleKind=$(Get-LobbyLabel 'pool.candles' $english)/$($toggle[$Candles]) | $toggleKind=$(Get-LobbyLabel 'pool.pour' $english)/$($toggle[$Pour])"
    $notes = "Note=$(Get-LobbyLabel 'pool.candles-note' $english) | Note=$(Get-LobbyLabel 'pool.pour-note,85,100,15' $english)"
    $values += " | $toggleKind=$(Get-LobbyLabel 'pool.sinks' $english)/$($toggle[$Sinks])"
    $notes += " | Note=$(Get-LobbyLabel 'pool.sinks-note,8' $english)"
    $count = Get-LobbyLabel "map.goals,$(3 + $Candles + $Pour + $Sinks)" $english
    return "view=$Stage active=[$values | $notes | Note=$count]"
}
function Test-LobbySample([string]$Mode, [string]$Fault) {
    $token = 'lobby17_' + [guid]::NewGuid().ToString('N')
    $full = 'ratlab.advanced=0.0.27|ratlab.api=0.0.27|ratlab.config=0.0.27|ratlab.qol=0.0.27'
    $maps = $Mode -ceq 'maps'
    if ($maps) { $full = $full.Replace('ratlab.qol=', 'ratlab.maploader=0.0.27|ratlab.qol=') + '|ratlab.rooms=0.0.27' }
    $guest = if ($Mode -ceq 'missing') { 'ratlab.api=0.0.27|ratlab.config=0.0.27' } else { $full }
    $status = if ($Mode -ceq 'missing') { 'missing' } else { 'match' }
    $cfg = if ($Mode -ceq 'missing') { '' } else { 'ratlab.advanced.cfg:1:AB|ratlab.qol.cfg:1:CD' }
    $candleNote = '餐厅双人桌和长桌各吹灭一支蜡烛，顺序不限。原版吹烛已入选时跳过。'
    if ($Fault -eq 'unexpectedConfig') { $cfg = 'ratlab.advanced.cfg:1:AB' }
    $stages = @('before','on','restored','FighterTugs-increased','FighterTugs-restored')
    $writes = 'ratlab.advanced/Chef/Cloak,ratlab.advanced/Chef/Cloak,ratlab.advanced/Skills/FighterTugs,ratlab.advanced/Skills/FighterTugs'
    $stages += 'PoisonAlarm-changed','PoisonAlarm-restored','Wisp-changed','Wisp-restored'
    $writes += ',ratlab.advanced/Match/PoisonAlarm,ratlab.advanced/Match/PoisonAlarm,ratlab.advanced/Rats/Wisp,ratlab.advanced/Rats/Wisp'
    foreach ($key in 'ShuffleGoals','ExpandedGoals','GoalPriority','GoalCandles','GoalPour','GoalSinks','Puzzles','ShuffleCables','BottleWeight','SafeSum') {
        $stages += "$key-changed","$key-restored"
        $writes += ",ratlab.advanced/Match/$key,ratlab.advanced/Match/$key"
    }
    $root = if ($maps) { 'four' } else { 'three' }
    if ($maps) { $cfg += '|ratlab.rooms.cfg:1:EF' }
    $choices = @{}
    $stateFor = @{}
    foreach ($state in 'tasks-only','neither','roles-only','combined') {
        $stages += $state
        $writes += if ($state -in 'tasks-only','roles-only') { ',ratlab.advanced/Match/Enabled' } else { ',ratlab.advanced/Match/Tasks' }
        if (!$maps) { continue }
        $sequence = @('1000')
        $keys = @('Mode')
        if ($state -eq 'neither') {
            foreach ($room in 1..6 + 5..0) { $sequence += "1$($room)00"; $keys += 'Room' }
            $sequence += '0000'; $keys += 'Mode'
        }
        $sequence += '3000'; $keys += 'Mode'
        if ($state -eq 'neither') {
            foreach ($layout in 1..6 + 5..0) { $sequence += "30$($layout)0"; $keys += 'Layout' }
        }
        $sequence += '2000'; $keys += 'Mode'
        if ($state -eq 'neither') {
            foreach ($drawing in 1..4 + 3..0) { $sequence += "200$drawing"; $keys += 'Drawing' }
        }
        $sequence += '3000','0000'; $keys += 'Mode','Mode'
        $sequence = @($sequence | ForEach-Object { $_ + '0' })
        if ($state -eq 'combined') {
            foreach ($screenId in 1..3) { $sequence += "0000$screenId"; $keys += 'Screen' }
            $sequence += '10003'; $keys += 'Mode'
            foreach ($screenId in 2,1,0,1,2) { $sequence += "1000$screenId"; $keys += 'Screen' }
            foreach ($match in 3,2,3,0) { $sequence += "$($match)0002"; $keys += 'Mode' }
            foreach ($screenId in 1,0) { $sequence += "0000$screenId"; $keys += 'Screen' }
        }
        for ($i=0;$i -lt $sequence.Count;$i++) {
            $name="choice-$state-$($i+1)"
            $stages += $name
            $choices[$name]=$sequence[$i]
            $stateFor[$name]=$state
            $writes += ",ratlab.rooms/Match/$($keys[$i])"
        }
    }
    Set-Content -LiteralPath "$dir/$token-permit" -Encoding ascii -Value $Mode
    [IO.File]::WriteAllText("$dir/$token-one-config-before.txt",$cfg)
    [IO.File]::WriteAllText("$dir/$token-one-config-after.txt",$(if ($Fault -eq 'disk') { 'altered' } else { $cfg }))
    foreach ($role in 'host','one') {
        $local = if ($role -ceq 'host') { $full } else { $guest }
        $screen = if ($role -ceq 'host') { 'LobbySettingsScreen readonly=False' } else { 'PauseScreen readonly=True' }
        $rows = @(
            "boot token=$token mode=$Mode batch=True loopback=127.0.0.1:27841",
            'OK temporary language','OK offline silent isolated','OK channel ratlab.lobby.3','OK native names host and one',
            "reports local=$local host=$full one=$guest",
            'OK visible lobby note',
            "f8 screen=$screen",
            "roster host=match one=$status names=host,one version=0.0.27",
            'OK host module details','OK guest module details',
            "OK $root top level buttons only",'OK room capacity and rescue live in one page','OK advanced enable and role settings',
            'OK independent role and task controls','OK task content opens with all four presets','OK all room rules restored',
            'OK one rat role preview on versus','OK one rat role preview on roles','OK two independent task feature rows',
            'OK three shuffle choices and complete table','shuffle plans=384','OK three of six tasks with candles pour and sinks off',
            'OK disabled wisp opens without enabling',
            'OK disabled magician opens without enabling','OK fighter three settings and ten presses','OK fighter presses restored',
            'OK chef utilities separate from styles',
            'OK left details never toggle or write','OK nested back returns to each parent',
            'OK rats magician off','OK traps on role page only','OK chef skills scarecrow 13',
            'OK six chef styles and cloak off','OK chef cloak on','OK chef cloak restored',
            'OK f8 closed and note restored','OK wall shows Use prompt','OK wall Use opened correct panel',
            'OK lobby state released','OK profile still isolated')
        $installed = $role -ceq 'host' -or $Mode -cne 'missing'
        $english = $role -ceq 'one' -and $installed
        if ($installed) {
            $rows += 'OK channel ratlab.advanced.v27','OK fighter default 10 and range 2 to 30',
                'OK gunslinger wisp poison pour sinks and priority default off','OK wisp is ranger 13'
        }
        $rows += 'OK exact configuration inventory'
        $rows += if (!$installed) { 'config keys=0 advanced=0 synced=0 hostOnly=0 rats=0 styles=0' }
            elseif ($maps) { 'config keys=91 advanced=83 synced=38 hostOnly=1 rats=10 styles=6' }
            else { 'config keys=86 advanced=83 synced=38 hostOnly=1 rats=10 styles=6' }
        $rows += Get-FixtureFighter fighter 10
        $toggleKind = if ($role -eq 'host') { 'Toggle' } else { 'Value' }
        $featureKind = if ($role -eq 'host') { 'Feature' } else { 'FeatureValue' }
        $toggle = if ($role -eq 'host') { '关闭','开启' } else { 'Off','On' }
        $rulesLabel = "Note=$(Get-LobbyLabel 'home.roles' $english)"
        $trapNotes = "Note=$(Get-LobbyLabel 'map.traps,12' $english) | Note=$(Get-LobbyLabel 'map.heal' $english)"
        $alarm = Get-LobbyLabel 'host.poison-alarm' $english
        $alarmNote = Get-LobbyLabel 'map.poison-alarm' $english
        $wispLabel = Get-LobbyLabel 'roles:job.wisp' $english
        $rows += "view=wisp active=[Title=$wispLabel | Note=$(Get-LobbyLabel 'job.wisp,10,1.5' $english) | Note=$(Get-LobbyLabel 'job.wisp.note' $english)]"
        $rows += Get-FixturePool pool 0 0
        $rows += if ($role -eq 'host') {
            "view=rules active=[$rulesLabel]","view=advanced active=[Toggle=鼠夹与受伤/关闭 | $trapNotes | Toggle=毒饵警报/关闭 | Note=$alarmNote]","view=rats active=[Feature=幽影鼠/关闭]"
        } elseif ($english) {
            "view=rules active=[FeatureValue=Versus Roles/On | FeatureValue=Vanilla Task Enhancements/On | $rulesLabel]",
                "view=advanced active=[Button=Back to Roles & Tasks | Value=Traps & injuries/Off | $trapNotes | Note=Current lobby · Roles 1 · Ordinary rats 0 | Value=Poisoned bait alert/Off | Note=$alarmNote]",
                'view=rats active=[FeatureValue=Magician/Off | FeatureValue=Brawler/On | FeatureValue=Wisp/Off]'
        } else {
            "view=rules active=[FeatureValue=职业对抗/On | FeatureValue=原版任务增强/On | $rulesLabel]",
                "view=advanced active=[Button=Back to 职业与任务 | Value=鼠夹与受伤/Off | $trapNotes | Note=按当前人数，抽到职业 1 只，普通鼠 0 只。 | Value=毒饵警报/Off | Note=$alarmNote]",
                'view=rats active=[FeatureValue=幽影鼠/Off]'
        }
        if ($role -ceq 'host') { $rows += 'labels language=zh source=host readonly=False' }
        elseif ($english) {
            $rows += 'labels language=en source=local readonly=True',
                'view=home active=[Button=Room & Rescue | Button=Roles & Tasks]',
                'view=room active=[Title=Room & Rescue | Value=Player limit/12 | Note=2 connected]',
                'view=chef active=[Title=Chef Styles | FeatureValue=Echo/On | FeatureValue=Warden/On | FeatureValue=Phantom/Off | FeatureValue=Shepherd/On | FeatureValue=Hunter/On | FeatureValue=Gunslinger/Off]',
                'view=warden active=[Title=Warden | Value=Scarecrow duration (s)/13]',
                'view=warden-zh active=[Title=守望者 | Value=稻草人时长（秒）/13]',
                'view=warden-en active=[Title=Warden | Value=Scarecrow duration (s)/13]',
                'OK guest language switched without editing host or guest values warden',
                "view=pool-zh active=[Value=扩展任务优先/关闭 | Note=$(Get-LobbyLabel 'pool.priority-note') | Value=两边放水/关闭 | Note=$(Get-LobbyLabel 'pool.sinks-note,8') | Note=$(Get-LobbyLabel 'map.goals,3')]",
                'OK guest language switched without editing host or guest values pool',
                'view=sites active=[Note=384 layouts available.]',
                'view=content active=[Value=Mixed math puzzles/On | Value=Shuffle cable positions/Off | Value=Vary bottle weight/Off | Value=Missing safe digit/Off]'
            $rows += Get-FixturePool pool-en 0 0
            if ($maps) {
                $rows += 'view=choice-combined-2 active=[ChoiceValue=Match type/Remix challenge | Note=Challenges use two fixed tasks and no roles.]'
            }
        } else {
            $rows += 'labels language=zh source=fallback readonly=True',
                'view=home active=[Button=房间与救援 | Button=职业与任务]',
                'view=room active=[Title=房间与救援 | Value=总人数/12 | Note=已连入 2 人]',
                'view=chef active=[Title=厨师流派 | FeatureValue=回声者/On | FeatureValue=守望者/On | FeatureValue=隐行者/Off | FeatureValue=牧羊人/On | FeatureValue=追猎者/On | FeatureValue=枪手/Off]',
                'view=warden active=[Title=守望者 | Value=稻草人时长（秒）/13]'
        }
        if ($maps) { $rows += 'OK channel ratlab.rooms.7.0.0.27','OK host drawing navigation preserves selections' }
        if ($maps -and $role -ceq 'host') {
            $rows += 'OK host drawing stops at upper bound','OK pantry stops at upper bound','OK divider stops at boundary choice-combined-8',
                'OK divider stops at boundary choice-combined-20'
        }
        foreach ($stage in $stages) {
            $bit = if ($stage -eq 'on') { '1' } else { '0' }
            $shuffle = [int]($stage -ne 'ShuffleGoals-changed')
            $pool = [int]($stage -ne 'ExpandedGoals-changed')
            $priority = [int]($stage -eq 'GoalPriority-changed')
            $candles = [int]($stage -eq 'GoalCandles-changed')
            $pour = [int]($stage -eq 'GoalPour-changed')
            $sinks = [int]($stage -eq 'GoalSinks-changed')
            $poison = [int]($stage -eq 'PoisonAlarm-changed')
            $wisp = [int]($stage -eq 'Wisp-changed')
            $state = if ($choices.ContainsKey($stage)) { $stateFor[$stage] } else { $stage }
            $roles = $state -notin 'tasks-only','neither'
            $tasks = $state -notin 'roles-only','neither'
            $selected = '0000'
            $screenId = 0
            if ($choices.ContainsKey($stage)) {
                $selected = $choices[$stage].Substring(0,4)
                $screenId = [int]::Parse($choices[$stage][4])
                $rows += "map stage=$stage mode=$($selected[0]) room=$($selected[1]) layout=$($selected[2]) drawing=$($selected[3]) screen=$screenId readonly=$($role -eq 'one')",
                    "OK restaurant presets preserved $stage","OK readable map hints $stage","OK named selection $stage","OK matching selection $stage"
                if ($english -and $selected -eq '2004') {
                    $rows += "view=$stage active=[Title=Maps & Rooms | ChoiceValue=Match type/Custom map challenge | ChoiceValue=Room map/Host drawing]"
                }
                if ($stage -match '^choice-combined-(?:[6-9]|1\d|20)$' -or $selected -in '1000','1600') {
                    $visible = 'Title=' + (Get-LobbyLabel 'rooms.menu' $english)
                    if ($selected -in '1000','1600') {
                        $option = if ($selected -eq '1600') { 'rooms.pantry' } else { 'rooms.random' }
                        $note = if ($selected -eq '1600') { 'rooms.pantry-note' } else { 'rooms.passage-random' }
                        $label = Get-LobbyLabel $option $english
                        $visible += if ($english) { " | ChoiceValue=Restaurant expansion/$label" } else { " | Choice=原版地图增强/$label/</>" }
                        $visible += " | Note=$(Get-LobbyLabel $note $english)"
                    }
                    if ($selected[0] -in '0','1' -or $Fault -eq 'visibleChallengeDivider') {
                        $name = Get-LobbyLabel (@('rooms.no-screen','rooms.random','rooms.screen-west','rooms.screen-east')[$screenId]) $english
                        $visible += if ($english) { " | ChoiceValue=Dining divider/$name" } else { " | Choice=桌间隔断/$name/</>" }
                        if ($screenId) {
                            $visible += " | Note=$(Get-LobbyLabel 'rooms.screen-note' $english) | Note=$(Get-LobbyLabel 'rooms.screen-requirements' $english)"
                        }
                    }
                    $rows += "view=$stage active=[$visible]"
                }
            } elseif ($stage -in 'tasks-only','neither','roles-only','combined') {
                $rows += "rules stage=$stage roles=$roles tasks=$tasks readonly=$($role -eq 'one')",
                    "OK independent root switch $stage","OK matching rules $stage"
                if ($maps) { $rows += "OK initial named map selection $stage","OK original map restored $stage" }
            } elseif ($stage -like 'FighterTugs-*') {
                $rows += "OK independent fighter step $stage","OK matching fighter presses $stage"
                $rows += Get-FixtureFighter $stage $(if ($stage -eq 'FighterTugs-increased') { 12 } else { 10 })
            } elseif ($stage -match '-(changed|restored)$') {
                $rows += "OK isolated switch $stage","OK matching switch $stage"
                if ($stage -match '^Goal(Priority|Candles|Pour|Sinks)-') {
                    $rows += "OK goal leaves master on $stage"
                    $rows += Get-FixturePool $stage $candles $pour $priority $sinks
                } elseif ($stage -like 'Wisp-*') {
                    $rows += "view=$stage active=[$featureKind=$wispLabel/$($toggle[$wisp])]"
                } elseif ($stage -like 'PoisonAlarm-*') {
                    $rows += "view=$stage active=[$toggleKind=$alarm/$($toggle[$poison]) | Note=$alarmNote]"
                }
            }
            $challenge = $selected[0] -in '2','3'
            $paused = '短局暂停职业和任务增强。切回餐厅后沿用这里的设置。'
            $notice = if ($challenge) { $paused } else { '点名称看设置，右侧分别开关。下局生效。' }
            if ($stage -in 'choice-combined-2','choice-combined-3','choice-combined-5') {
                $kind = if ($role -eq 'host') { 'Feature' } else { 'FeatureValue' }
                $on = if ($role -eq 'host') { '开启' } else { 'On' }
                $visible = "Note=$notice | $kind=职业对抗/$on | $kind=原版任务增强/$on"
                if ($english) {
                    $text = if ($challenge) { 'Roles and task enhancements pause during challenges. Your settings are saved.' }
                        else { 'Select a name for settings. Each switch applies next round.' }
                    $visible = "Note=$text | FeatureValue=Versus Roles/On | FeatureValue=Vanilla Task Enhancements/On"
                }
                if ($Fault -eq 'guestShowsOff' -and $role -eq 'one' -and $stage -eq 'choice-combined-3') {
                    $visible = $visible.Replace('Vanilla Task Enhancements/On','Vanilla Task Enhancements/Off')
                }
                if ($Fault -eq 'stalePausedView' -and $stage -eq 'choice-combined-5') { $visible = $visible.Replace($notice,$paused) }
                $rows += "view=rules-$stage active=[$visible]","OK both presets visible without edits $stage"
            }
            $preview = if ($challenge) { "D\t$paused" }
                elseif ($roles) { 'D\t按当前人数，抽到职业 1 只，普通鼠 0 只。' } else { 'D\t职业对抗已关，开局不抽鼠职。' }
            $off = if (!$tasks) { 'D\t原版任务增强已关。可以先设置，开启后生效。' }
            $solo = if (!$challenge -and $tasks -and !$roles) { 'D\t只开任务时，全员需使用同版插件，否则沿用原版任务。' }
            $taskHomeNote = if ($solo) { $solo } else { 'D\t任务点、复活法阵、扩展任务和谜题。可单独开启。' }
            $misplaced = $null
            if ($solo) {
                if ($Fault -eq 'noSoloRoot') { $taskHomeNote = $null }
                if ($Fault -eq 'noSoloDetail') { $solo = $null }
                if ($Fault -eq 'wrongSoloParent') { $misplaced = $taskHomeNote; $taskHomeNote = $null }
            }
            $taskIntro = if ($challenge) { "D\t$paused" } elseif (!$tasks) { $off } else { $solo }
            if ($Fault -eq 'misplacedPause' -and $stage -eq 'choice-combined-2') { $misplaced = $taskIntro; $taskIntro = $null }
            if ($Fault -eq 'staleSolo' -and $stage -eq 'choice-tasks-only-2') { $taskHomeNote = 'D\t只开任务时，全员需使用同版插件，否则沿用原版任务。' }
            if ($Fault -eq 'staleOff' -and $stage -eq 'choice-neither-15') { $taskIntro += "\n$off" }
            if ($Fault -eq 'liveRoles' -and $stage -eq 'choice-combined-3') { $preview = 'D\t按当前人数，抽到职业 1 只，普通鼠 0 只。' }
            $scope = if ($tasks -and $shuffle) { 'D\t当前有 384 套摆位。' }
                elseif ($tasks -and $Fault -ne 'missingOriginalSites') { 'D\t任务保持原位。重新开启随机任务点后沿用预设。' }
            $summary = if ($tasks -and $pool) { "D\t已选 $(3 + $candles + $pour + $sinks)/6 项。抽中时替换原版任务，总数不变。" }
                elseif ($tasks -and $Fault -ne 'missingDisabledPool') { 'D\t扩展任务池已关。下局沿用原版任务，保留你的选择。' }
            $rules = [regex]::Unescape((@(
                'P\t\t','P\tratlab.qol\t房间与救援','N\t总人数\t12\t1','D\t已连入 2 人','E',
                'P\tratlab.advanced\t职业与任务',"D\t$notice","F\tratlab.advanced/host.enabled\t职业对抗\t$([int]$roles)",'N\t技能鼠上限\t3\t1',$preview,
                'P\tratlab.advanced/host.enabled/page.rats\t老鼠职业',$ratRows.Replace('幽影鼠\t0',"幽影鼠\t$wisp"),$preview,'E',
                'P\tratlab.advanced/host.enabled/page.chefs\t厨师流派',
                'F\tratlab.advanced/host.enabled/page.chefs/style.listen\t回声者\t1',$echoRows,'E',
                'F\tratlab.advanced/host.enabled/page.chefs/style.scarecrow\t守望者\t1',$wardenRows,'E',
                "F\tratlab.advanced/host.enabled/page.chefs/style.cloak\t隐行者\t$bit",
                'D\t空手隐身，再按技能或交互键显形。完全显形后才能抓鼠，冷却 8 秒。','E',
                'F\tratlab.advanced/host.enabled/page.chefs/style.shepherd\t牧羊人\t1','E',
                'F\tratlab.advanced/host.enabled/page.chefs/style.hunter\t追猎者\t1',$hunterRows,'E',
                'F\tratlab.advanced/host.enabled/page.chefs/style.gunslinger\t枪手\t0','E','E',
                'P\tratlab.advanced/host.enabled/page.common\t厨师通用',$commonRows,'B\t屏息\t1','E',
                'B\t鼠夹与受伤\t0',"D\t$(Get-LobbyLabel 'map.traps,12')","D\t$(Get-LobbyLabel 'map.heal')",
                "B\t毒饵警报\t$poison","D\t$(Get-LobbyLabel 'map.poison-alarm')",'E',
                "D\t$(Get-LobbyLabel 'home.roles')","F\tratlab.advanced/host.tasks\t原版任务增强\t$([int]$tasks)",$taskIntro,
                "F\tratlab.advanced/host.tasks/host.goals\t随机任务点\t$shuffle",
                'B\t警报器和接线盒\t1','B\t咖啡机、电视和酒瓶\t1','B\t保险箱和密码纸\t1',$scope,$off,'E',$scope,'B\t随机复活法阵\t1',
                "F\tratlab.advanced/host.tasks/host.expanded-goals\t扩展任务池\t$pool",
                "B\t扩展任务优先\t$priority","D\t$(Get-LobbyLabel 'pool.priority-note')",
                'B\t两台微波炉同时运转\t1','B\t堵住男女厕马桶\t1','B\t厨房门留缝\t1',"B\t两桌吹烛\t$candles","D\t$candleNote",
                "B\t别让这杯溢了\t$pour","D\t$(Get-LobbyLabel 'pool.pour-note,85,100,15')",
                "B\t两边放水\t$sinks","D\t$(Get-LobbyLabel 'pool.sinks-note,8')",$summary,$off,'E',$summary,'B\t任务锁定\t0',
                'P\tratlab.advanced/host.tasks/page.content\t任务内容',$off,
                "B\t电脑题型混排\t$([int]($stage -ne 'Puzzles-changed'))",'D\t以下三项需全员使用同版插件。',
                "B\t咬线换位\t$([int]($stage -eq 'ShuffleCables-changed'))","B\t酒瓶重量变化\t$([int]($stage -eq 'BottleWeight-changed'))",
                "B\t保险箱缺位提示\t$([int]($stage -eq 'SafeSum-changed'))",$misplaced,'E','E',$taskHomeNote,'E','') -join '\n')) -replace '\n+',[char]10
            if ($maps) {
                $hint = '\nD\t短局固定两项任务，不分职业。切回餐厅后沿用原设置。'
                $choice = switch ($selected[0]) {
                    '0' { '原版餐厅\nC\t原版地图增强\t关闭' }
                    '1' {
                        $item = @('随机','备货间','值班室','分拣间','转向备货间','转向值班室','传菜间')[[int]::Parse($selected[1])]
                        "原版餐厅\nC\t原版地图增强\t$item"
                    }
                    '2' {
                        $item = @('随机生成','码头','双闸回廊','折返廊','房主自带图')[[int]::Parse($selected[3])]
                        $drawing = if ($selected -eq '2004') { '\nD\t房主放好一份 Practice.room。开局自动共享，客机不用复制。\nD\tBepInEx/config/RatLab/Layouts/' }
                        "自定义地图挑战$hint\nC\t拼房地图\t$item$drawing\nD\t2–4 人，真人单厨。敲响服务铃，让水槽溢水。"
                    }
                    '3' {
                        $item = @('随机','交错厨房','并排厨房','双厨换向','交错库房','双环厨房','鼠道厨房')[[int]::Parse($selected[2])]
                        "原房重组挑战$hint\nC\t房间布局\t$item\nD\t2–4 人，真人单厨。敲响服务铃，触发警报器。"
                    }
                }
                if (!$challenge) {
                    $divider = @('保留原布局','随机','靠厨房开洞','靠窗开洞')[$screenId]
                    if ($Fault -eq 'dividerNotRestored' -and $stage -eq 'choice-combined-18') { $divider = '保留原布局' }
                    $choice += "\nC\t桌间隔断\t$divider"
                    if ($selected -eq '1000') { $choice += "\nD\t$(Get-LobbyLabel 'rooms.passage-random')" }
                    elseif ($selected -eq '1600') { $choice += "\nD\t$(Get-LobbyLabel 'rooms.pantry-note')" }
                    elseif ($selected[0] -eq '1') { $choice += '\nD\t在办公室与储藏室之间加一间房，双方都能走近路。' }
                    if ($screenId) {
                        if ($Fault -ne 'missingDividerNote') { $choice += '\nD\t餐厅桌间加一道隔断，老鼠钻洞，厨师从两侧绕行。' }
                        $choice += '\nD\t2–16 人，真人单厨。原有任务和服务铃不变。'
                    } elseif ($selected[0] -eq '1') { $choice += '\nD\t2–16 人，真人单厨。扩建不改变任务和服务铃。' }
                    else { $choice += '\nD\t保留原版房间。职业和任务可独立设置。' }
                }
                if ($Fault -eq 'leakedDividerChoice' -and $challenge) { $choice += '\nC\t桌间隔断\t保留原布局' }
                if ($Fault -eq 'wrongDivider' -and $stage -eq 'choice-combined-9') { $choice = $choice.Replace('靠窗开洞','靠厨房开洞') }
                if ($Fault -eq 'manualShutdown' -and $stage -eq 'choice-combined-2') {
                    $choice = $choice.Replace($hint,$hint + '\nD\t短局需在「职业与任务」关闭「职业对抗」和「原版任务增强」。')
                }
                if ($Fault -eq 'staleFolder' -and $stage -eq 'choice-neither-33') { $choice += '\nD\tBepInEx/config/RatLab/Layouts/' }
                if ($Fault -eq 'wrongPantry' -and $selected -eq '1600') { $choice = $choice.Replace('传菜间','转向值班室') }
                if ($Fault -eq 'randomPantry' -and $selected -eq '1000') { $choice = $choice.Replace((Get-LobbyLabel 'rooms.passage-random'), (Get-LobbyLabel 'rooms.passage')) }
                if ($Fault -eq 'pausedExpansion' -and $selected -eq '1000') { $choice += $hint }
                if ($Fault -eq 'missingPlainHint' -and $stage -eq 'choice-neither-15') { $choice = $choice.Replace($hint,'') }
                if ($Fault -eq 'missingRolesHint' -and $stage -eq 'choice-roles-only-2') { $choice = $choice.Replace($hint,'') }
                if ($Fault -eq 'missingTasksHint' -and $stage -eq 'choice-tasks-only-3') { $choice = $choice.Replace($hint,'') }
                if ($Fault -eq 'lostPreset' -and $stage -eq 'choice-combined-2') { $rules = $rules -creplace '职业对抗\t1','职业对抗	0' }
                if ($Fault -eq 'stalePause' -and $stage -eq 'choice-combined-5') { $rules = $rules.Replace($notice,$paused) }
                if ($Fault -eq 'noRequirements') { $choice = $choice.Replace('2–16 人','人数不限') }
                $rules += [regex]::Unescape("P\tratlab.rooms\t地图与房间\nC\t对局类型\t$choice\nE\n")
            }
            if ($Fault -eq 'linkedTasks' -and $stage -eq 'tasks-only') { $rules = $rules -creplace '原版任务增强\t1','原版任务增强	0' }
            if ($Fault -eq 'linkedRoles' -and $stage -eq 'roles-only') { $rules = $rules -creplace '职业对抗\t1','职业对抗	0' }
            if ($Fault -eq 'staleDisabled' -and $stage -eq 'neither') { $rules = $rules.Replace('职业对抗已关，开局不抽鼠职。','按当前人数，抽到职业 1 只，普通鼠 0 只。') }
            if ($Fault -eq 'livePoolOff' -and $stage -eq 'roles-only') { $rules = $rules.Replace('原版任务增强已关。可以先设置，开启后生效。','已选 3/6 项。抽中时替换原版任务，总数不变。') }
            if ($Fault -eq 'unexpectedCandles') { $rules = $rules.Replace([regex]::Unescape('B\t两桌吹烛\t0'),[regex]::Unescape('B\t两桌吹烛\t1')) }
            if ($Fault -eq 'oldPoolSize') { $rules = $rules.Replace('已选 3/6','已选 3/5') }
            if ($Fault -eq 'priorityCountedAsTask' -and $priority) { $rules = $rules.Replace('已选 3/6','已选 4/6') }
            if ($Fault -eq 'priorityEnablesPour' -and $priority) { $rules = $rules.Replace("别让这杯溢了`t0","别让这杯溢了`t1") }
            if ($Fault -eq 'missingPriority' -and !$pool) { $rules = $rules.Replace("B`t扩展任务优先`t0`n",'') }
            if ($Fault -eq 'wrongCandleTotal' -and $candles) { $rules = $rules.Replace('已选 4/6','已选 3/6') }
            if ($Fault -eq 'wrongPourTotal' -and $pour) { $rules = $rules.Replace('已选 4/6','已选 3/6') }
            if ($Fault -eq 'unexpectedSinks') { $rules = $rules.Replace("两边放水`t0","两边放水`t1") }
            if ($Fault -eq 'wrongSinksTotal' -and $sinks) { $rules = $rules.Replace('已选 4/6','已选 3/6') }
            if ($Fault -eq 'sinksAlsoEnablesPour' -and $sinks) { $rules = $rules.Replace("别让这杯溢了`t0","别让这杯溢了`t1") }
            if ($Fault -eq 'unexpectedPour') { $rules = $rules.Replace("别让这杯溢了`t0","别让这杯溢了`t1") }
            if ($Fault -eq 'pourAlsoEnablesCandles' -and $pour) { $rules = $rules.Replace("两桌吹烛`t0","两桌吹烛`t1") }
            if ($Fault -eq 'unexpectedWisp') { $rules = $rules.Replace("幽影鼠`t0","幽影鼠`t1") }
            if ($Fault -eq 'unexpectedPoison') { $rules = $rules.Replace("毒饵警报`t0","毒饵警报`t1") }
            if ($Fault -eq 'poisonAlsoEnablesTraps' -and $poison) { $rules = $rules.Replace("鼠夹与受伤`t0","鼠夹与受伤`t1") }
            if ($Fault -eq 'wrongCandleHint') { $rules = $rules.Replace($candleNote,'吹灭任意两支蜡烛。') }
            if ($Fault -eq 'candleDisablesPool' -and $candles) { $rules = $rules -creplace '扩展任务池\t1','扩展任务池	0' }
            if ($Fault -eq 'lostSolo') { $rules = $rules.Replace('只开任务时，全员需使用同版插件，否则沿用原版任务。','配置暂存') }
            if ($Fault -eq 'wrongVariant' -and $stage -eq 'SafeSum-changed') { $rules = $rules -creplace '保险箱缺位提示\t1','保险箱缺位提示	0' }
            if ($Fault -eq 'otherVariant' -and $stage -eq 'ShuffleCables-changed') { $rules = $rules -creplace '酒瓶重量变化\t0','酒瓶重量变化	1' }
            if ($Fault -eq 'missingVersion') { $rules = $rules.Replace('以下三项需全员使用同版插件。','') }
            if ($Fault -eq 'wrongExpansion') { $rules = $rules.Replace('转向值班室','值班室') }
            if ($Fault -eq 'wrongMission' -and $selected -eq '3000') { $rules = $rules.Replace('警报器。','水槽。') }
            if ($Fault -eq 'oversize') { $rules += '单' * 5500 }
            if ($Fault -eq 'wrongPreview') { $rules = $rules.Replace('普通鼠 0 只','普通鼠 1 只') }
            if ($Fault -eq 'wrongGroup') { $rules = $rules.Replace('保险箱和密码纸','厨房门留缝') }
            if ($Fault -eq 'otherSwitch' -and $stage -eq 'ShuffleGoals-changed') { $rules = $rules.Replace([regex]::Unescape('B\t屏息\t1'),[regex]::Unescape('B\t屏息\t0')) }
            if ($Fault -eq 'choiceIndex') { $rules = $rules.Replace('并排厨房','2') }
            if ($Fault -eq 'choiceLeak') { $rules = $rules.Replace('并排厨房',[regex]::Unescape('并排厨房\t交错厨房')) }
            if ($Fault -eq 'staleChoice' -and $role -eq 'one') { $rules = $rules.Replace('并排厨房','交错厨房') }
            if ($Fault -eq 'notRestored' -and $stage -eq 'choice-neither-38') { $rules = $rules.Replace('原版餐厅','自定义地图挑战') }
            if ($Fault -eq 'wrongHostDrawing') { $rules = $rules.Replace('房主自带图','折返廊') }
            if ($Fault -eq 'wrongFolder') { $rules = $rules.Replace('BepInEx/config/RatLab/Layouts/','Layouts/') }
            if ($Fault -eq 'wrongFile') { $rules = $rules.Replace('Practice.room','Practice.txt') }
            if ($Fault -eq 'guestCopy') { $rules = $rules.Replace('客机不用复制','客机必须复制') }
            if ($Fault -eq 'staleDrawing' -and $stage -eq 'choice-neither-33') { $rules = $rules.Replace('折返廊','房主自带图') }
            if ($Fault -eq 'wrongDrawing') { $rules = $rules.Replace('双闸回廊','折返廊') }
            if ($Fault -eq 'noDrawing') { $rules = $rules.Replace([regex]::Unescape('C\t拼房地图\t随机生成\n'),'') }
            if ($Fault -eq 'wrongPlans') { $rules = $rules.Replace('384 套摆位','321 套摆位') }
            if ($Fault -eq 'oldPool') { $rules = $rules.Replace('两台微波炉同时运转','过期任务标题') }
            if ($Fault -eq 'wrongParent') { $rules = $rules.Replace('page.chefs/style.cloak','page.rats/style.cloak') }
            if ($Fault -eq 'gunslingerOn') { $rules = $rules.Replace("枪手`t0","枪手`t1") }
            if ($Fault -eq 'noNoteData') { $rules = $rules.Replace('隐身，','潜行，') }
            if ($Fault -eq 'extraChange' -and $stage -eq 'on') { $rules = $rules.Replace([regex]::Unescape('B\t屏息\t1'),[regex]::Unescape('B\t屏息\t0')) }
            if ($Fault -eq 'onePlayer') { $rules = $rules.Replace('已连入 2 人','已连入 1 人') }
            if ($Fault -eq 'badEnd') { $rules = $rules.Substring(0,$rules.Length - 2) }
            if ($Fault -eq 'wrongRoot') { $rules = $rules.Substring(4) }
            if ($Fault -eq 'duplicateFeature') { $rules += [regex]::Unescape("F\tratlab.advanced/host.enabled/page.chefs/style.cloak\t隐行者\t$bit\n") }
            if ($Fault -eq 'stale' -and $role -eq 'one') { $rules = $rules.Replace('完全显形','显形') }
            $rules = Add-FixtureLabels $rules
            if ($Fault -in 'misplacedWispNote','misplacedTraps','misplacedHeal','misplacedPoison','misplacedPourNote','misplacedSinksNote','misplacedPriorityNote') {
                $tag = switch ($Fault) {
                    'misplacedWispNote' { '@job.wisp.note' }
                    'misplacedTraps' { '@host.traps' }
                    'misplacedHeal' { '@map.heal' }
                    'misplacedPoison' { '@host.poison-alarm' }
                    'misplacedPourNote' { '@pool.pour-note,85,100,15' }
                    'misplacedSinksNote' { '@pool.sinks-note,8' }
                    'misplacedPriorityNote' { '@pool.priority-note' }
                }
                $moved = ($rules.Split([char]10) | Where-Object { $_.EndsWith($tag) }) + "`n"
                $anchor = "B`t屏息`t1"
                $rules = $rules.Replace($moved,'').Replace($anchor,$moved + $anchor)
            }
            if ($stage -eq 'FighterTugs-increased') {
                $rules = $rules.Replace("挣脱所需按键（次）`t10`t1","挣脱所需按键（次）`t12`t1")
                if ($Fault -eq 'oddPresses') { $rules = $rules.Replace("按键（次）`t12","按键（次）`t11") }
                if ($Fault -eq 'coupledCooldown') { $rules = $rules.Replace("爆发与挣脱冷却（秒）`t45","爆发与挣脱冷却（秒）`t46") }
            }
            if ($Fault -eq 'unrestoredPresses' -and $stage -eq 'FighterTugs-restored') {
                $rules = $rules.Replace("按键（次）`t10","按键（次）`t12")
            }
            if ($Fault -eq 'extraRat') {
                $rules = $rules.Replace("F`tratlab.advanced/host.enabled/page.rats/job.fighter",
                    "F`tratlab.advanced/host.enabled/page.rats/job.extra`t格斗家`t1`t@roles:job.fighter`nE`nF`tratlab.advanced/host.enabled/page.rats/job.fighter")
            }
            if ($Fault -eq 'noTag') { $rules = $rules.Replace("`t@host.tasks",'') }
            if ($Fault -eq 'wrongTag') { $rules = $rules.Replace('@host.tasks','@host.enabled') }
            if ($Fault -eq 'wrongTagArg') { $rules = $rules.Replace('@rats.draw,1,0','@rats.draw,2,0') }
            if ($Fault -eq 'wrongTrapDistance') { $rules = $rules.Replace('@map.traps,12','@map.traps,6') }
            if ($Fault -eq 'wrongSinksTag') { $rules = $rules.Replace('@pool.sinks-note,8','@pool.sinks-note,5') }
            if ($Fault -eq 'wrongPourTag') { $rules = $rules.Replace('@pool.pour-note,85,100,15','@pool.pour-note,85,100,10') }
            if ($Fault -eq 'wrongWispTag') { $rules = $rules.Replace('@job.wisp,10,1.5','@job.wisp,0,1.5') }
            if ($Fault -eq 'wrongChoiceTag') { $rules = $rules.Replace('@rooms.select|rooms.remix','@rooms.select|rooms.title') }
            if ($Fault -eq 'swappedRefill') {
                $rules = $rules.Replace('@skill.scan-refill','@temp').Replace('@skill.spirit-refill','@skill.scan-refill').Replace('@temp','@skill.spirit-refill')
            }
            if ($Fault -eq 'extraStyle') { $rules = $rules.Replace("E`nE`nP`tratlab.advanced/host.enabled/page.common",
                "E`nF`tratlab.advanced/host.enabled/page.chefs/style.extra`t追猎者`t1`t@roles:style.hunter`nE`nE`nP`tratlab.advanced/host.enabled/page.common") }
            if ($Fault -eq 'missingParameter') { $rules = $rules -creplace '(?m)^N\t[^\n]+@skill\.hunt-pressure\n','' }
            $rows += "snapshot=$stage sha256=$(Get-FixtureDigest $rules) bytes=$([Text.Encoding]::UTF8.GetByteCount($rules))"
            if ($Fault -eq 'snapshot' -and $role -eq 'host') { $rules += 'lost' }
            [IO.File]::WriteAllText("$dir/$token-$role-rules-$stage.txt",$rules)
        }
        if ($role -ceq 'host') {
            $rows += 'OK right switch changes only cloak on','OK right switch changes only cloak restored',
                'OK only cloak changed twice','OK only expected settings changed',"changes=$writes"
            if ($Fault -eq 'wrongWrite') { $rows = $rows -replace '/ShuffleGoals,','/ShuffleSafe,' }
            if ($Fault -eq 'dividerWritesMode') { $rows = $rows -replace '/Screen,','/Mode,' }
            if ($Fault -eq 'missingDividerBoundary') { $rows = $rows -notmatch 'divider stops at boundary choice-combined-20' }
            if ($Fault -eq 'missingUpperBound') { $rows = $rows -notmatch 'host drawing stops at upper bound' }
            if ($Fault -eq 'missingPantryBound') { $rows = $rows -notmatch 'pantry stops at upper bound' }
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
                'wrongModules' { $rows = $rows -replace 'ratlab.api=0.0.27','ratlab.api=0.0.15' }
                'slow' { $rows = $rows -replace 'elapsedMs=500','elapsedMs=501' }
                'exception' { $rows += 'InvalidOperationException: broken' }
                'duplicate' { $rows += 'OK three top level buttons only' }
                'oldChannel' { $rows = $rows -replace 'ratlab\.lobby\.3','ratlab.lobby.2' }
                'oldConfig' { $rows = $rows -replace 'keys=91 advanced=83','keys=90 advanced=82' }
                'wrongWispRole' { $rows = $rows -replace 'wisp is ranger 13','wisp is support 13' }
                'wrongDefaults' { $rows = $rows -notmatch 'gunslinger wisp poison pour sinks and priority default off' }
                'staleSinksView' { $rows = $rows -replace 'Both faucets/On','Both faucets/Off' }
                'localSinks' { $rows = $rows -replace '两边放水/关闭','两边放水/开启' }
                'writableSinks' { $rows = $rows -replace 'Value=Both faucets','Toggle=Both faucets' }
                'wrongSinksFallback' { $rows = $rows -replace 'Value=两边放水','Value=Both faucets' }
                'stalePriorityView' { $rows = $rows -replace 'Prioritize extra tasks/On','Prioritize extra tasks/Off' }
                'localPriority' { $rows = $rows -replace '扩展任务优先/关闭','扩展任务优先/开启' }
                'writablePriority' { $rows = $rows -replace 'Value=Prioritize extra tasks','Toggle=Prioritize extra tasks' }
                'wrongPriorityFallback' { $rows = $rows -replace 'Value=扩展任务优先','Value=Prioritize extra tasks' }
                'staleCandleView' { $rows = $rows -replace 'Candles at two tables/On','Candles at two tables/Off' }
                'stalePourView' { $rows = $rows -replace "Don't spill it/On","Don't spill it/Off" }
                'stalePoisonView' { $rows = $rows -replace 'Poisoned bait alert/On','Poisoned bait alert/Off' }
                'wrongTrapTitle' { $rows = $rows -replace 'Value=Traps & injuries/Off','Value=Traps/Off' }
                'wrongTrapFallback' { $rows = $rows -replace 'Value=鼠夹与受伤/Off','Value=Traps & injuries/Off' }
                'localTraps' { $rows = $rows -replace 'Value=Traps & injuries/Off','Value=Traps & injuries/On' }
                'staleWispView' { $rows = $rows -replace 'Wisp/On','Wisp/Off' }
                'writableWisp' { $rows = $rows -replace 'FeatureValue=Wisp','Feature=Wisp' }
                'writablePour' { $rows = $rows -replace "Value=Don't spill it","Toggle=Don't spill it" }
                'writablePoison' { $rows = $rows -replace 'Value=毒饵警报','Toggle=毒饵警报' }
                'wrongWispFallback' { $rows = $rows -replace 'Title=幽影鼠','Title=Wisp' }
                'wrongPantryLanguage' { $rows = $rows -replace 'Restaurant expansion/Service pantry','Restaurant expansion/传菜间' }
                'untranslated' { $rows = $rows -replace 'Title=Room & Rescue','Title=房间与救援' }
                'translatedMissing' { $rows = $rows -replace 'Title=房间与救援','Title=Room & Rescue' }
                'localValue' { $rows = $rows -replace 'Scarecrow duration \(s\)/13','Scarecrow duration (s)/6' }
                'badHotSwitch' { $rows = $rows -notmatch 'view=warden-en ' }
                'localizedWrongMap' { $rows = $rows -replace 'Room map/Host drawing','Room map/Quayside' }
                'oldAdvanced' { $rows = $rows -replace 'ratlab\.advanced\.v27','ratlab.advanced.v26' }
                'oldRooms' { $rows = $rows -replace 'ratlab\.rooms\.7\.0\.0\.27','ratlab.rooms.7.0.0.26' }
                'unloadedAdvanced' { $rows += 'OK channel ratlab.advanced.v27' }
                'root' { $rows = $rows -notmatch 'three top level' }
                'back' { $rows = $rows -notmatch 'nested back' }
                'detailWrite' { $rows = $rows -notmatch 'left details' }
                'guestSwitch' { $rows = $rows -notmatch 'noninteractive value' }
                'missingFighter' { $rows = $rows -notmatch 'fighter three settings' }
                'wrongPressRange' { $rows = $rows -replace 'range 2 to 30','range 1 to 30' }
                'localPresses' { $rows = $rows -replace 'Presses to escape/12','Presses to escape/6' }
                'wrongPressHint' { $rows = $rows -replace 'Tap your skill repeatedly','Press once' }
                'stalePressFallback' { $rows = $rows -replace '挣脱所需按键（次）/12','挣脱所需按键（次）/10' }
                'editableChoice' { $rows = $rows -replace 'drawing=2 screen=0 readonly=True','drawing=2 screen=0 readonly=False' }
                'wrongDividerLanguage' { $rows = $rows -replace 'Dining divider/Kitchen side','桌间隔断/靠厨房开洞' }
                'guestDividerArrows' { $rows = $rows -replace 'ChoiceValue=Dining divider','Choice=Dining divider' }
                'lostHiddenDivider' { $rows = $rows -replace 'mode=3 room=0 layout=0 drawing=0 screen=2','mode=3 room=0 layout=0 drawing=0 screen=0' }
                'missingMapStep' { $rows = $rows -notmatch 'map stage=choice-neither-31 ' }
                'missingPresetCheck' { $rows = $rows -notmatch 'restaurant presets preserved choice-tasks-only-2$' }
                'missingPresetView' { $rows = $rows -notmatch 'both presets visible without edits choice-combined-3$' }
                'missingReadback' { $rows = $rows -notmatch 'host drawing navigation' }
                'guestWritableMode' { $rows = $rows -replace 'rules stage=roles-only roles=True tasks=False readonly=True','rules stage=roles-only roles=True tasks=False readonly=False' }
                'guestArrows' { $rows += 'OK host drawing stops at upper bound' }
                'clippedDrawing' { $rows = $rows -notmatch 'readable map hints choice-neither-32$' }
                'wrongRootCount' { $rows = $rows -replace 'four top level','three top level' }
            }
        }
        $checks = @($rows -cmatch '^OK ').Count
        if ($Fault -eq 'wrongCheckCount') { $checks++ }
        $rows += "PASS checks=$checks token=$token"
        $rows | ForEach-Object { "[Lobby17] $role $_" } | Set-Content -LiteralPath "$dir/$token-$role.log" -Encoding utf8
    }
    try { & $checker -Destination $dir -Token $token -PluginVersion '0.0.27' }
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
    'oldChannel','oldAdvanced','root','back','detailWrite','guestSwitch','wrongSwitch','missingFighter','wrongParent','noNoteData','extraChange','duplicateFeature',
    'extraRat','oddPresses','coupledCooldown','unrestoredPresses','wrongPressRange','localPresses','wrongPressHint',
    'badEnd','wrongRoot','onePlayer','oversize','wrongPreview','wrongGroup','otherSwitch','wrongWrite','wrongPlans','oldPool',
    'unexpectedCandles','oldPoolSize','wrongCandleTotal','wrongCandleHint','staleCandleView','candleDisablesPool',
    'priorityCountedAsTask','priorityEnablesPour','missingPriority','misplacedPriorityNote','stalePriorityView','localPriority','writablePriority',
    'unexpectedSinks','wrongSinksTotal','wrongSinksTag','sinksAlsoEnablesPour','misplacedSinksNote','staleSinksView','localSinks','writableSinks',
    'unexpectedPour','wrongPourTotal','wrongPourTag','pourAlsoEnablesCandles','stalePourView','writablePour',
    'unexpectedWisp','wrongWispTag','wrongWispRole','staleWispView','writableWisp','wrongDefaults',
    'unexpectedPoison','poisonAlsoEnablesTraps','stalePoisonView',
    'misplacedWispNote','misplacedPoison','misplacedPourNote',
    'misplacedTraps','misplacedHeal','wrongTrapTitle','localTraps','wrongTrapDistance',
    'noTag','wrongTag','wrongTagArg','swappedRefill','extraStyle','gunslingerOn','missingParameter','untranslated','localValue','badHotSwitch',
    'linkedTasks','linkedRoles','staleDisabled','livePoolOff','lostSolo','noSoloRoot','noSoloDetail','wrongSoloParent',
    'missingOriginalSites','missingDisabledPool','wrongCheckCount',
    'wrongVariant','otherVariant','missingVersion','guestWritableMode') {
    Test-LobbySample both $fault
}
Test-LobbySample missing unexpectedConfig
Test-LobbySample missing translatedMissing
Test-LobbySample missing stalePressFallback
Test-LobbySample missing wrongWispFallback
Test-LobbySample missing wrongTrapFallback
Test-LobbySample missing wrongPriorityFallback
Test-LobbySample missing wrongSinksFallback
Test-LobbySample missing writablePoison
Test-LobbySample missing wrongStatus
Test-LobbySample missing unloadedAdvanced
foreach ($fault in 'oldRooms','choiceIndex','choiceLeak','staleChoice','notRestored','editableChoice','missingMapStep','wrongRootCount','wrongDrawing','noDrawing',
    'wrongExpansion','wrongMission','missingPlainHint','missingTasksHint','wrongHostDrawing','wrongFolder','wrongFile','guestCopy','missingRolesHint','noRequirements','staleDrawing','staleFolder','pausedExpansion','missingReadback',
    'manualShutdown','misplacedPause','staleSolo','staleOff','liveRoles','lostPreset','stalePause','guestShowsOff','stalePausedView','missingPresetCheck','missingPresetView',
    'oldConfig','wrongChoiceTag','localizedWrongMap','wrongPantry','randomPantry','missingPantryBound','wrongPantryLanguage',
    'dividerNotRestored','missingDividerNote','wrongDivider','leakedDividerChoice','visibleChallengeDivider','lostHiddenDivider',
    'dividerWritesMode','missingDividerBoundary','wrongDividerLanguage','guestDividerArrows',
    'missingUpperBound','guestArrows','clippedDrawing') {
    Test-LobbySample maps $fault
}
Write-Host "Synthetic checks passed in $label. No games launched."
