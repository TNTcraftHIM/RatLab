#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^lobby17_[a-f0-9]{32}$')][string]$Token,
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$PluginVersion
)
$ErrorActionPreference = 'Stop'
$dir = (Resolve-Path -LiteralPath $Destination).Path
if (!$PluginVersion) {
    $PluginVersion = (Get-Content -LiteralPath "$dir/lobby-pair.json" -Raw | ConvertFrom-Json).pluginVersion
    if (!$PluginVersion) { throw 'Set -PluginVersion for standalone log checks.' }
}
$mode = (Get-Content -LiteralPath "$dir/$Token-permit" -Raw).Trim()
if ($mode -cnotin 'both','missing','maps') { throw 'Unexpected lobby scenario.' }
$maps = $mode -ceq 'maps'
$full = "ratlab.advanced=$PluginVersion|ratlab.api=$PluginVersion|ratlab.config=$PluginVersion|ratlab.qol=$PluginVersion"
if ($maps) { $full = $full.Replace('ratlab.qol=',"ratlab.maploader=$PluginVersion|ratlab.qol=") + "|ratlab.rooms=$PluginVersion" }
$guest = if ($mode -ceq 'missing') { "ratlab.api=$PluginVersion|ratlab.config=$PluginVersion" } else { $full }
$status = if ($mode -ceq 'missing') { 'missing' } else { 'match' }
$stages = 'before','on','restored','ShuffleGoals-off','ShuffleGoals-restored','ExpandedGoals-off','ExpandedGoals-restored'
$writes = @('ratlab.advanced/Chef/Cloak') * 2 + @('ratlab.advanced/Match/ShuffleGoals') * 2 +
    @('ratlab.advanced/Match/ExpandedGoals') * 2
$selections = '1000','1100','1000','2000','2001','2002','2003','2004','2003','2002','2001','2000',
    '3000','3010','3020','3010','3000','2000','1000','0000'
if ($maps) {
    $previous = '0000'
    foreach ($state in $selections) {
        $changed = @(0..3 | Where-Object { $previous[$_] -cne $state[$_] })
        if ($changed.Count -ne 1) { throw 'Each expected selection must change exactly one key.' }
        $writes += 'ratlab.rooms/Match/' + @('Mode','Room','Layout','Drawing')[$changed[0]]
        $previous = $state
    }
    $stages += @(1..$selections.Count | ForEach-Object { "choice-$_" })
}
$digests = @{}
$original = @{}
function Get-LobbyDigest([string]$Value) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Value))).Replace('-','') }
    finally { $sha.Dispose() }
}
function Get-LobbyRecord([string]$Pattern) {
    $matchesForPattern = @($lines -cmatch $Pattern)
    if ($matchesForPattern.Count -ne 1) { throw "$role expected one record matching $Pattern" }
    return $matchesForPattern[0]
}
foreach ($role in 'host','one') {
    $log = Get-Content -LiteralPath "$dir/$Token-$role.log" -Encoding utf8
    $errors = @($log -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin|\[Lobby17\].* FAIL ')
    if ($errors.Count) { throw "$role errors $($errors | Select-Object -First 3)" }
    $lines = @($log -cmatch "\[Lobby17\] $role ")
    $local = if ($role -ceq 'host') { $full } else { $guest }
    $screen = if ($role -ceq 'host') { 'LobbySettingsScreen readonly=False' } else { 'PauseScreen readonly=True' }
    $null = Get-LobbyRecord " boot token=$Token mode=$mode batch=True loopback=127\.0\.0\.1:27841$"
    $null = Get-LobbyRecord ' OK offline silent isolated$'
    $null = Get-LobbyRecord ' OK channel ratlab\.lobby\.2$'
    $channels = @($lines -cmatch ' OK channel ratlab\.')
    $advanced = $role -ceq 'host' -or $mode -cne 'missing'
    if ($advanced) { $null = Get-LobbyRecord ' OK channel ratlab\.advanced\.v24$' }
    if ($maps) { $null = Get-LobbyRecord ' OK channel ratlab\.rooms\.7\.0\.0\.24$' }
    if ($channels.Count -ne 1 + [int]$advanced + [int]$maps) { throw "Unexpected channels on $role." }
    $null = Get-LobbyRecord ' OK native names host and one$'
    $null = Get-LobbyRecord " reports local=$([regex]::Escape($local)) host=$([regex]::Escape($full)) one=$([regex]::Escape($guest))$"
    $null = Get-LobbyRecord ' OK visible lobby note$'
    $null = Get-LobbyRecord " f8 screen=$screen$"
    $null = Get-LobbyRecord " roster host=match one=$status names=host,one version=$([regex]::Escape($PluginVersion))$"
    $null = Get-LobbyRecord ' OK host module details$'
    $null = Get-LobbyRecord ' OK guest module details$'
    if ($maps) {
        $null = Get-LobbyRecord ' OK four top level buttons only$'
        $null = Get-LobbyRecord ' OK initial named map selection$'
        $null = Get-LobbyRecord ' OK host drawing navigation preserves selections$'
        if ($role -ceq 'host') {
            $null = Get-LobbyRecord ' OK host drawing stops at upper bound$'
        } elseif ($lines -cmatch ' OK host drawing stops at upper bound$') {
            throw 'Guest cannot operate the host drawing arrows.'
        }
        $null = Get-LobbyRecord ' OK original map restored$'
        if (@($lines -cmatch ' map stage=').Count -ne $selections.Count) { throw "Incorrect number of map selections $role" }
    } else {
        $null = Get-LobbyRecord ' OK three top level buttons only$'
        if (@($lines -cmatch ' map stage=').Count) { throw 'Unexpected map selections.' }
    }
    $null = Get-LobbyRecord ' OK one rat role preview on advanced$'
    $null = Get-LobbyRecord ' OK one rat role preview on roles$'
    $null = Get-LobbyRecord ' OK two independent task feature rows$'
    $null = Get-LobbyRecord ' OK three shuffle choices and complete table$'
    $planLine = Get-LobbyRecord ' shuffle plans='
    if ($planLine -cnotmatch ' shuffle plans=(?<count>[1-9]\d*)$') { throw "Invalid plan count $role" }
    $planCount = $Matches.count
    $null = Get-LobbyRecord ' OK three selected tasks and full pool$'
    if (@($lines -cmatch ' snapshot=').Count -ne $stages.Count) { throw "Unexpected snapshot count $role" }
    foreach ($stage in $stages) {
        $line = Get-LobbyRecord " snapshot=$stage "
        if ($line -cnotmatch ' sha256=(?<hash>[A-F0-9]{64}) bytes=(?<length>[1-9][0-9]*)$') { throw "Malformed snapshot $stage" }
        $digests["$role-$stage"] = $Matches.hash
        $rules = [IO.File]::ReadAllText("$dir/$Token-$role-rules-$stage.txt")
        if ([long]$Matches.length -gt 16384 -or $Matches.length -ne [Text.Encoding]::UTF8.GetByteCount($rules).ToString() -or
            $digests["$role-$stage"] -cne (Get-LobbyDigest $rules)) { throw "Snapshot evidence lost $role-$stage" }
        $bit = if ($stage -ceq 'on') { '1' } else { '0' }
        $shuffle = [int]($stage -cne 'ShuffleGoals-off')
        $pool = [int]($stage -cne 'ExpandedGoals-off')
        $selection = '0000'
        if ($stage -cmatch '^choice-(\d+)$') {
            $selection = $selections[[int]$Matches[1] - 1]
            $null = Get-LobbyRecord " map stage=$stage mode=$($selection[0]) room=$($selection[1]) layout=$($selection[2]) drawing=$($selection[3]) readonly=$($role -ceq 'one')$"
            $null = Get-LobbyRecord " OK named selection $stage$"
            $null = Get-LobbyRecord " OK readable map hints $stage$"
            $null = Get-LobbyRecord " OK matching selection $stage$"
        } elseif ($stage -cmatch '^(ShuffleGoals|ExpandedGoals)-') {
            $null = Get-LobbyRecord " OK isolated switch $stage$"
            $null = Get-LobbyRecord " OK matching switch $stage$"
        }
        $required = @(
            'P\tratlab.qol\t房间与救援','N\t总人数\t12\t1','D\t已连入 2 人','P\tratlab.advanced\t进阶对抗','B\t启用进阶对抗\t1',
            'P\tratlab.advanced/page.rats\t老鼠职业','F\tratlab.advanced/page.rats/job.magician\t魔术师\t0',
            'P\tratlab.advanced/page.chefs\t厨师流派','F\tratlab.advanced/page.chefs/style.scarecrow\t守望者\t1',
            'N\t稻草人时长（秒）\t13\t1','P\tratlab.advanced/page.common\t厨师通用','P\tratlab.advanced/page.map\t地图与任务',
            'B\t强化鼠夹\t0',"F\tratlab.advanced/page.chefs/style.cloak\t隐行者\t$bit",
            "F\tratlab.advanced/page.map/host.goals\t随机任务点\t$shuffle",
            "F\tratlab.advanced/page.map/host.expanded-goals\t扩展任务池\t$pool")
        if ($maps) { $required += 'P\tratlab.rooms\t地图玩法' }
        $records = $rules.Split([char]10) | ForEach-Object { $_.TrimEnd([char]13) }
        if ($records[0] -cne [regex]::Unescape('P\t\t')) { throw "Missing root $role-$stage" }
        $parents = [Collections.Generic.Stack[string]]::new()
        $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $groups = @{ 'ratlab.advanced/page.map/host.goals'=@(); 'ratlab.advanced/page.map/host.expanded-goals'=@() }
        $choices = @()
        $mapNotes = @()
        $previews = @()
        $siteCount = 0
        for ($index = 1; $index -lt $records.Count; $index++) {
            $row = $records[$index]
            if (!$row) { continue }
            if ($row -ceq 'E') {
                if (!$parents.Count) { throw "Unmatched page end $role-$stage" }
                $null = $parents.Pop()
                continue
            }
            $parent = if ($parents.Count) { $parents.Peek() } else { '' }
            if ($row -cnotmatch '^(?:P\t[^\t]+\t[^\t]+|F\t[^\t]+\t[^\t]+\t[01]|D\t[^\t]*|B\t[^\t]+\t[01]|N\t[^\t]+\t-?\d+\t[1-9]\d*|C\t[^\t]+\t[^\t]+)$') {
                throw "Invalid lobby record $role-$stage"
            }
            if ($row -cmatch '^[PF]\t([^\t]+)\t') {
                $key = $Matches[1]
                $separator = $key.LastIndexOf('/')
                $owner = if ($separator -lt 0) { '' } else { $key.Substring(0,$separator) }
                if ($owner -cne $parent -or !$seen.Add($key)) { throw "Unexpected page parent or duplicate $key" }
                $parents.Push($key)
            } elseif (!$parent) {
                throw "Setting outside a module $role-$stage"
            } elseif ($row -cmatch '^C\t') {
                if (!$maps -or $parent -cne 'ratlab.rooms') { throw 'Choice outside map module.' }
                $choices += $row
            } elseif ($parent -ceq 'ratlab.rooms' -and $row -cmatch '^D\t') {
                $mapNotes += $row.Substring(2)
            } elseif ($row -ceq [regex]::Unescape('D\t按当前人数，抽到职业 1 只，普通鼠 0 只。')) {
                $previews += $parent
            } elseif ($parent -ceq 'ratlab.advanced/page.map/host.goals' -and $row -cmatch "^D\t[^\t]* $planCount 套摆位。$") {
                $siteCount++
            } elseif ($groups.ContainsKey($parent) -and $row -cmatch '^B\t([^\t]+)\t([01])$') {
                $groups[$parent] += "$($Matches[1])=$($Matches[2])"
            } elseif ($row -cmatch '^N\t稻草人时长（秒）\t' -and $parent -cne 'ratlab.advanced/page.chefs/style.scarecrow') {
                throw 'Scarecrow duration outside its details page.'
            } elseif ($row -cmatch '^D\t.*隐身.*冷却' -and $parent -cne 'ratlab.advanced/page.chefs/style.cloak') {
                throw 'Cloak description outside its details page.'
            }
        }
        if ($parents.Count) { throw "Unclosed settings page $role-$stage" }
        if ($shuffle -and $siteCount -ne 1) { throw "Missing or duplicate count in shuffle details $role-$stage" }
        if (($previews -join '|') -cne 'ratlab.advanced|ratlab.advanced/page.rats') { throw 'Wrong two-player preview.' }
        if (($groups['ratlab.advanced/page.map/host.goals'] -join '|') -cne '警报器和接线盒=1|咖啡机、电视和酒瓶=1|保险箱和密码纸=1' -or
            ($groups['ratlab.advanced/page.map/host.expanded-goals'] -join '|') -cne '两台微波炉同时运转=1|堵住男女厕马桶=1|厨房门留缝=1') {
            throw 'Wrong task feature group or changed child setting.'
        }
        if ($maps) {
            $names = '原餐厅','餐厅捷径','拼房挑战','原房重组'
            $layouts = '随机','交错厨房','并排厨房'
            $drawings = '随机生成','码头','双闸回廊','折返廊','房主自带图'
            $expected = @('C\t地图模式\t' + $names[[int]::Parse($selection[0])])
            if ($selection[0] -ceq '1') { $expected += 'C\t捷径房间\t' + @('随机','备货间')[[int]::Parse($selection[1])] }
            if ($selection[0] -ceq '2') { $expected += 'C\t拼房地图\t' + $drawings[[int]::Parse($selection[3])] }
            if ($selection[0] -ceq '3') { $expected += 'C\t房间布局\t' + $layouts[[int]::Parse($selection[2])] }
            if (($choices -join '|') -cne [regex]::Unescape($expected -join '|')) { throw "Wrong named map choices $role-$stage" }
            $hints = $mapNotes -join ' '
            $blocked = $hints.Contains('进阶') -and $hints.Contains('原餐厅') -and $hints.Contains('捷径')
            $passage = $hints.Contains('近路') -and $hints.Contains('服务铃') -and $hints.Contains('进阶') -and
                $hints.Contains('全员') -and $hints.Contains('同版') -and $hints.Contains('地图扩展')
            if ($blocked -ne ($selection[0] -in '2','3') -or $passage -ne ($selection[0] -eq '1')) {
                throw "Wrong Advanced map compatibility hint $role-$stage"
            }
            if ($selection -ceq '2004') {
                if (!$hints.Contains('BepInEx/config/RatLab/Layouts/') -or !$hints.Contains('Practice.room') -or
                    !$hints.Contains('房主') -or !$hints.Contains('开局') -or !$hints.Contains('共享') -or !$hints.Contains('客机') -or
                    $hints -cnotmatch '(不用|无需)复制') { throw "Incomplete host drawing instructions $role-$stage" }
            } elseif ($hints.Contains('Practice.room') -or $hints.Contains('BepInEx/config/')) {
                throw "Stale host drawing instructions $role-$stage"
            }
        }
        foreach ($record in $required) {
            $value = [regex]::Unescape($record)
            if (@($records -ceq $value).Count -ne 1) { throw "Missing or duplicate rule $role-$stage $value" }
        }
        if ($rules -cnotmatch '(?m)^D\t[^\t\r\n]*隐身[^\t\r\n]*冷却[^\t\r\n]*\r?$') { throw "Missing cloak description $role-$stage" }
        $normalized = $rules -creplace '(?m)^(F\tratlab\.advanced/page\.chefs/style\.cloak\t隐行者\t)[01](?=\r?$)','${1}0'
        $stable = (($records -cnotmatch '^(D|C)\t') -join '|') -creplace '(host.goals\t随机任务点|host.expanded-goals\t扩展任务池)\t[01]', '${1}' -creplace '(style.cloak\t隐行者)\t[01]', '${1}'
        if ($stage -ceq 'before') { $original[$role] = $normalized; $config = $stable }
        elseif ($stable -cne $config) { throw "Unrelated settings changed $role-$stage" }
        elseif (($stage -ceq 'on' -or $stage -clike '*restored' -or $stage -ceq $stages[-1]) -and $normalized -cne $original[$role]) {
            throw "Another setting changed or was not restored $role-$stage"
        }
    }
    $null = Get-LobbyRecord ' OK room capacity and rescue live in one page$'
    $null = Get-LobbyRecord ' OK advanced enable and role settings$'
    $null = Get-LobbyRecord ' OK disabled magician opens without enabling$'
    $null = Get-LobbyRecord ' OK strongman five separate settings$'
    $null = Get-LobbyRecord ' OK chef utilities separate from styles$'
    $null = Get-LobbyRecord ' OK left details never toggle or write$'
    $null = Get-LobbyRecord ' OK nested back returns to each parent$'
    $null = Get-LobbyRecord ' OK rats magician off$'
    $null = Get-LobbyRecord ' OK map traps off$'
    $null = Get-LobbyRecord ' OK chef skills scarecrow 13$'
    $null = Get-LobbyRecord ' OK chef cloak off$'
    $null = Get-LobbyRecord ' OK chef cloak on$'
    $null = Get-LobbyRecord ' OK chef cloak restored$'
    $null = Get-LobbyRecord ' OK f8 closed and note restored$'
    $null = Get-LobbyRecord ' OK wall shows Use prompt$'
    $null = Get-LobbyRecord ' OK wall Use opened correct panel$'
    $null = Get-LobbyRecord ' OK lobby state released$'
    $null = Get-LobbyRecord ' OK profile still isolated$'
    $null = Get-LobbyRecord " PASS checks=[1-9]\d* token=$Token$"
    if ($role -ceq 'host') {
        $null = Get-LobbyRecord ' OK right switch changes only cloak on$'
        $null = Get-LobbyRecord ' OK right switch changes only cloak restored$'
        $null = Get-LobbyRecord ' OK only cloak changed twice$'
        $null = Get-LobbyRecord ' OK only expected settings changed$'
        $null = Get-LobbyRecord " changes=$([regex]::Escape($writes -join ','))$"
        if (@($lines -cmatch ' changes=').Count -ne 1) { throw 'Expected a single host write list.' }
    } else {
        $null = Get-LobbyRecord ' OK guest has details button and noninteractive value$'
        $null = Get-LobbyRecord ' OK original pause controls hidden$'
        $null = Get-LobbyRecord ' OK ordinary pause restored$'
        $null = Get-LobbyRecord ' OK guest close restored pause layout$'
        $null = Get-LobbyRecord ' OK guest controls navigation only$'
        $null = Get-LobbyRecord ' OK guest config unchanged writes=0$'
        $before = [IO.File]::ReadAllText("$dir/$Token-one-config-before.txt")
        $after = [IO.File]::ReadAllText("$dir/$Token-one-config-after.txt")
        if ($before -cne $after -or ($maps -and $before -cnotmatch 'ratlab\.rooms\.cfg:') -or ($mode -cne 'missing' -and
            ($before -cnotmatch 'ratlab\.advanced\.cfg:' -or $before -cnotmatch 'ratlab\.qol\.cfg:'))) { throw 'Guest config changed.' }
        $hash = Get-LobbyDigest $before
        $null = Get-LobbyRecord " guest writes=0 baseline=$hash final=$hash$"
        foreach ($edge in 'on','restored') {
            $line = Get-LobbyRecord " sync=$edge "
            if ($line -cnotmatch ' elapsedMs=(?<ms>\d+)$' -or [int]$Matches.ms -gt 500) { throw "Lobby $edge refresh outside 500 ms on $role" }
        }
    }
}
foreach ($stage in $stages) {
    if ($digests["host-$stage"] -cne $digests["one-$stage"]) { throw "Snapshot mismatch $stage" }
}
if ($digests['host-before'] -ceq $digests['host-on'] -or $digests['host-before'] -cne $digests['host-restored']) {
    throw 'Unexpected transition or rollback.'
}
Write-Host "Validated both Lobby17 logs token=$Token mode=$mode"
