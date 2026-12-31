#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^lobby17_[a-f0-9]{32}$')][string]$Token,
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$PluginVersion
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/LobbyLabels.ps1"
$dir = (Resolve-Path -LiteralPath $Destination).Path
$catalog = Import-LobbyLabels $dir
$decoded = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
$rowWidths = @{P=3; F=4; D=2; B=3; N=4; C=3}
if (!$PSBoundParameters.ContainsKey('PluginVersion')) {
    $PluginVersion = (Get-Content -LiteralPath "$dir/lobby-pair.json" -Raw | ConvertFrom-Json).pluginVersion
    if (!$PluginVersion) { throw 'Set -PluginVersion for standalone log checks.' }
}
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
Assert-RatLabVersion $PluginVersion
$mode = (Get-Content -LiteralPath "$dir/$Token-permit" -Raw).Trim()
if ($mode -cnotin 'both','missing','maps') { throw 'Unexpected lobby scenario.' }
$maps = $mode -ceq 'maps'
$full = "ratlab.advanced=$PluginVersion|ratlab.api=$PluginVersion|ratlab.config=$PluginVersion|ratlab.qol=$PluginVersion"
if ($maps) { $full = $full.Replace('ratlab.qol=',"ratlab.maploader=$PluginVersion|ratlab.qol=") + "|ratlab.rooms=$PluginVersion" }
$guest = if ($mode -ceq 'missing') { "ratlab.api=$PluginVersion|ratlab.config=$PluginVersion" } else { $full }
# The reports are validated against these manifests below.
$reported = $guest.Split('|')
$compactModules = @(foreach ($item in $full.Split('|')) {
    if ($reported -ccontains "ratlab.api=$PluginVersion" -and $reported -ccontains $item) { $item.Split('=')[0] }
})
$expandedNotes = [hashtable]::new([StringComparer]::Ordinal)
$utf8 = [Text.UTF8Encoding]::new($false,$true)
$status = if ($mode -ceq 'missing') { 'missing' } else { 'match' }
$stages = @('before','on','restored','FighterTugs-increased','FighterTugs-restored')
$writes = @('ratlab.advanced/Chef/Cloak') * 2
$writes += @('ratlab.advanced/Skills/FighterTugs') * 2
$switches = 'CageCheck','PoisonAlarm','FastPoison','MoveEmptyCage','CageHunger','Wisp','Tarot','Gambler',
    'ExpandedGoals','GoalPriority','GoalOvens','GoalToilets','GoalHeist','GoalRelight','ShuffleGoals','RandomPhone'
foreach ($key in $switches) {
    $stages += "$key-changed","$key-restored"
    $section = if ($key -cin 'Wisp','Tarot') { 'Rats' } elseif ($key -ceq 'Gambler') { 'Chef' } else { 'Match' }
    $writes += @("ratlab.advanced/$section/$key") * 2
}
$rolePage = 'ratlab.advanced/host.enabled'
$ratsPage = 'ratlab.advanced/page.rats'
$chefsPage = 'ratlab.advanced/page.chefs'
$fighterPage = "$ratsPage/job.fighter"
$tricksterPage = "$ratsPage/job.trickster"
$puppetPage = "$ratsPage/job.puppeteer"
$tricksterNote = Get-LobbyLabel 'job.trickster'
$puppetNote = Get-LobbyLabel 'job.puppeteer'
$wispPage = "$ratsPage/job.wisp"
$tarotPage = "$ratsPage/job.tarot"
$chancePage = "$tarotPage/page.odds"
$cardGroups = [ordered]@{
    rare = 'hierophant','world','death','angel','fool'
    food = 'sun','moon','wheelup','wheeldown','lovers'
    move = 'hangedman','magician','star','devil','tower'
}
# Each row holds the three groups in menu order. These are effective tickets, never the -1 config sentinel.
$tickets = @{
    'odds-restored' = @(2,2,2,2,4, 6,6,12,10,12, 8,16,12,3,3)
    'odds-zero'     = @(2,2,0,2,4, 6,6,13,10,12, 8,17,12,3,3)
    'odds-pair'     = @(2,2,0,3,4, 6,6,12,10,12, 8,17,12,3,3)
    'odds-release'  = @(2,2,2,3,4, 6,6,12,10,12, 8,15,12,3,3)
}
$chanceRows = @{}
foreach ($sample in $tickets.Keys) {
    $free = if ($sample -cin 'odds-pair','odds-release') { 97 } else { 100 }
    $n = 0
    $rows = @("P`t$chancePage`t$(Get-LobbyLabel 'page.odds')`t@page.odds","D`t$(Get-LobbyLabel 'odds.help')`t@odds.help")
    foreach ($group in $cardGroups.Keys) {
        $key = "page.odds-$group"
        $rows += "P`t$chancePage/$key`t$(Get-LobbyLabel $key)`t@$key","D`t$(Get-LobbyLabel "odds.free,$free")`t@odds.free,$free"
        foreach ($card in $cardGroups[$group]) {
            $tag = "tarot:$card.name"
            $rows += "N`t$(Get-LobbyLabel $tag)`t$($tickets[$sample][$n++])`t1`t@$tag"
        }
        $rows += 'E'
    }
    $chanceRows[$sample] = ($rows + 'E' + '') -join "`n"
}
$gamblerPage = "$chefsPage/style.gambler"
$tarotNote = Get-LobbyLabel 'job.tarot'
$gamblerNote = Get-LobbyLabel 'chef.gambler,6,6'
$fighterHint = Get-LobbyLabel 'job.fighter'
$tasksSolo = Get-LobbyLabel 'tasks.solo'
$roleNote = Get-LobbyLabel 'home.roles'
$balanceNote = Get-LobbyLabel 'skill.rebalance-scope'
$balanceCurrent = Get-LobbyLabel 'skill.rebalance-current'
$balanceAction = Get-LobbyLabel 'skill.rebalance'
if ($balanceAction -cne '应用本版平衡（14 项）' -or (Get-LobbyLabel 'skill.rebalance' $true) -cne 'Apply balance (14 values)') {
    throw 'Expected a fourteen-value balance update.'
}
$wispHint = Get-LobbyLabel 'job.wisp,10,1.5'
$wispNote = Get-LobbyLabel 'job.wisp.note'
$duelNote = Get-LobbyLabel 'chef.gunslinger,10,3,3'
$chefDraw = Get-LobbyLabel 'chef.draw'
$jumpNote = Get-LobbyLabel 'chef.shepherd,3'
$mealNote = Get-LobbyLabel 'chef.mole-food,10'
$exileNote = Get-LobbyLabel 'chef.exile,30'
$returnNote = Get-LobbyLabel 'chef.exile-return,20'
$cloakNote = Get-LobbyLabel 'chef.cloak,8,1.5,1.5'
$followNote = Get-LobbyLabel 'chef.listen-follow,6'
$followPage = "$chefsPage/style.listen/page.listen-follow"
$cooldownPage = "$rolePage/page.common/page.cooldowns"
$cooldownNote = Get-LobbyLabel 'skill.chef-note'
$lockNote = Get-LobbyLabel 'map.lock-trigger'
# The two peers must agree on each new value, its scale and the page that owns it.
$tuningPages = @{
    $tricksterPage = 'decoy-cd=30/1 decoy=30/10 boost=3/1 acceleration=35/1'
    $puppetPage = 'mask-cost=5/1 mask-drain=10/10 puppet-cd=20/1'
    "$ratsPage/job.scout" = 'scan=4/1 scan-rest=6/1 scan-refill=6/1'
    "$ratsPage/job.medium" = 'spirit=16/1 spirit-rest=0/1 spirit-refill=3/1'
    $wispPage = 'wisp-opacity=10/1 wisp-full=15/10'
    $tarotPage = 'tarot-cd=30/1'
    $gamblerPage = 'gamble-range=6/1 gamble-time=6/1 gamble-cd=30/1'
    "$chefsPage/style.listen" = 'warning=5/10 listen-scan=25/10 echo=15/10'
    $followPage = 'listen-follow=6/1 listen-cast=4/10 listen-root=12/10 listen-extra-cd=5/1'
    "$chefsPage/style.scarecrow" = 'patrol-speed=16/10 patrol-chase=28/10'
    "$chefsPage/style.cloak" = 'cloak-cd=8/1 cloak-enter=15/10 cloak-exit=15/10 cloak-slow=65/1 cloak-speed=30/1'
    "$chefsPage/style.shepherd" = 'mole-swap=30/10 mole-food=10/1 mole-boost=25/1'
    "$chefsPage/style.hunter" = 'hunt-interval=30/10 hunt-marker=15/10'
    "$chefsPage/style.gunslinger" = 'duel-time=10/1 duel-shots=3/1 duel-stun=30/10 gun-recall-cd=90/1'
    "$chefsPage/style.exile" = 'exile-time=30/1 exile-cost=20/1'
    "$rolePage/page.common" = 'breath=5/1 breath-cd=20/1 cage-cd=60/1'
    $cooldownPage = 'chef-cd=30/1 chef-mid-cd=26/1 chef-large-cd=22/1'
}
$tuningRows = @{}
foreach ($page in $tuningPages.Keys) {
    foreach ($entry in $tuningPages[$page].Split(' ')) {
        $field,$amount,$scale = $entry -split '[=/]'
        $id = "skill.$field"
        $tuningRows.Add($id, @($page,"N`t$(Get-LobbyLabel $id)`t$amount`t$scale"))
    }
}
$wardenNote = Get-LobbyLabel 'chef.scarecrow'
$handoffNote = Get-LobbyLabel 'chef.return'
$huntNote = Get-LobbyLabel 'skill.hunt-note,3'
$trapNote = Get-LobbyLabel 'map.traps'
$healNote = Get-LobbyLabel 'map.heal'
$poisonNote = Get-LobbyLabel 'map.poison-alarm'
$fastNote = Get-LobbyLabel 'map.fast-poison'
if ((Get-LobbyLabel 'host.fast-poison') -cne '快速下药' -or (Get-LobbyLabel 'host.fast-poison' $true) -cne 'Quick poisoning') {
    throw 'Wrong quick poisoning title.'
}
$cageNote = Get-LobbyLabel 'chef.cage-hunger'
$cageTitle = Get-LobbyLabel 'host.cage-hunger'
$phoneNote = Get-LobbyLabel 'map.random-phone'
$timingNote = Get-LobbyLabel 'map.cage-check'
$taskHome = Get-LobbyLabel 'home.tasks'
$priorityNote = Get-LobbyLabel 'pool.priority-note'
$ovensNote = Get-LobbyLabel 'pool.ovens-note'
$toiletsNote = Get-LobbyLabel 'pool.toilets-note,4'
$heistNote = Get-LobbyLabel 'pool.heist-note'
$relightNote = Get-LobbyLabel 'pool.relight-note'
$drawNote = Get-LobbyLabel 'pool.draw'
$taskPage = 'ratlab.advanced/host.tasks'
$restaurantNote = Get-LobbyLabel 'home.notice'
$bothOffNote = Get-LobbyLabel 'home.both-off'
$pausedNote = Get-LobbyLabel 'home.challenge'
$challengeNote = '短局固定两项任务，不分职业。切回餐厅后沿用原设置。'
$states = [ordered]@{'tasks-only'='01';'neither'='00';'roles-only'='10';'combined'='11'}
# The final three digits are Layout, Drawing and Screen. Room can contain two decimal digits.
$checks = '111000','116000','10000','30000','20000','00000'
$allMaps = '111000','116000','10000','11000','12000','13000','14000','15000','16000',
    '15000','14000','13000','12000','11000','10000',
    '30000','30100','30200','30300','30400','30500','30600','30500','30400','30300','30200','30100','30000',
    '20000','20010','20020','20030','20040','20030','20020','20010','20000','00000'
$dividerSteps = '00001','00002','00003','00002','111002',
    '116002','117002','114002','115002','17002','18002','19002','110002','112002','113002',
    '118002','119002','120002','121002','122002','121002','120002','119002','118002','113002',
    '112002','110002','19002','18002','17002','115002','114002','117002','116002',
    '111002','011002','211002','011002','111002','116002',
    '10002','10001','10000','10001','10002','11002','12002','13002','14002','15002','16002',
    '36002','10002','30002','20002','00002','00001','00000'
$reorders = @{'1700'='rooms.swap'; '1800'='rooms.dining'; '1900'='rooms.swap-dining'
    '11000'='rooms.central'; '11100'='rooms.random-reorder'; '11200'='rooms.tables'; '11300'='rooms.cross'
    '11400'='rooms.dispatch-layout'; '11500'='rooms.east-layout'
    '11600'='rooms.open-kitchen-layout'; '11700'='rooms.gravity-layout'
    '11800'='rooms.storm-layout'; '11900'='rooms.colossal-layout'; '12000'='rooms.mirror-layout'
    '12100'='rooms.flooded-layout'; '12200'='rooms.closing-layout'}
function Get-MapTags([string]$Code, [int]$Screen) {
    # Check localization keys in their actual order, including notes between choice rows.
    $type = [int]::Parse($Code[0])
    $room = [int]$Code.Substring(1,$Code.Length - 3)
    if ($type -eq 2) {
        'rooms.select|rooms.title'
        'rooms.challenge'
        $drawing = [int]::Parse($Code[-1])
        'rooms.drawing|' + @('rooms.generated','rooms.quayside','rooms.twin-locks','rooms.switchback','rooms.host-drawing')[$drawing]
        "rooms.drawing-$drawing"
        if ($drawing -eq 4) { 'rooms.host-folder' }
        'rooms.note'
        return
    }
    'rooms.select|rooms.original'
    if ($type -eq 3) {
        'rooms.choose|rooms.remix'
        'rooms.challenge'
        $layout = [int]::Parse($Code[-2])
        if ($layout) { "rooms.remix-layout|rooms.layout-$layout"; "rooms.route-$layout" }
        else { 'rooms.remix-layout|rooms.random'; 'rooms.random-note' }
        'rooms.remix-note'
        return
    }
    if ($reorders.ContainsKey($Code)) {
        $key = $reorders[$Code]
        if ($room -eq 11) { 'rooms.choose|rooms.random-reorder' }
        else { 'rooms.choose|rooms.manual'; "rooms.map|$key" }
        "$key-note"
        'rooms.reorder-rules'
        'rooms.reorder-settings'
        return
    }
    if ($type -eq 1) {
        'rooms.choose|rooms.expansion'
        'rooms.annex|' + @('rooms.random','rooms.store','rooms.office','rooms.sorting','rooms.turned-store','rooms.turned-office','rooms.pantry')[$room]
    } else { 'rooms.choose|rooms.off' }
    'rooms.screen|' + @('rooms.no-screen','rooms.random','rooms.screen-west','rooms.screen-east')[$Screen]
    if ($type -eq 1) {
        if (!$room) { 'rooms.passage-random' } elseif ($room -eq 6) { 'rooms.pantry-note' } else { 'rooms.passage' }
    }
    if ($Screen) { 'rooms.screen-note'; 'rooms.screen-requirements' }
    elseif ($type -eq 1) { 'rooms.passage-requirements' }
    else { 'rooms.default' }
}
# Later actions intentionally cover wrap-around in both directions and no-write browser navigation.
$browserPlan = @(
    '00003 桌间隔断< 0', '00000 桌间隔断> 0', '30000 餐厅布局< 0', '30600 房间布局< 0',
    '30000 房间布局> 0', '00000 餐厅布局> 0', '20000 地图来源< 0', '20040 拼房地图< 0',
    '20000 拼房地图> 0', '00000 地图来源> 0', '111000 餐厅布局> 0', '116000 餐厅布局> 0',
    '116000 open 1', '122000 地图< 3', '116000 地图> 1', '116000 next 2',
    '116000 next 3', '116000 next 1', '116000 close 0', '116000 open 1',
    '17000 pick5 0', '17000 open 1', '18000 地图> 2', '18000 pick6 0',
    '18000 open 2', '112000 pick9 0', '112000 open 2', '112000 next 3',
    '121000 pick14 0', '121000 open 3', '111000 餐厅布局< 0', '121000 餐厅布局> 0',
    '10000 餐厅布局> 0', '16000 扩建房间< 0', '10000 扩建房间> 0', '30000 餐厅布局> 0',
    '00000 餐厅布局> 0', '111000 餐厅布局> 0', '121000 餐厅布局> 0', '121000 open 3',
    '221000 地图来源> 0', '021000 地图来源< 0', '111000 餐厅布局> 0', '121000 餐厅布局> 0',
    '121000 open 3', '121000 next 1', '116000 pick1 0', '10000 餐厅布局> 0',
    '30000 餐厅布局> 0', '00000 餐厅布局> 0'
)
$browser = @{}
$manualKeys = @('rooms.open-kitchen-layout','rooms.gravity-layout','rooms.dispatch-layout','rooms.east-layout',
    'rooms.swap','rooms.dining','rooms.swap-dining','rooms.central','rooms.tables','rooms.cross',
    'rooms.storm-layout','rooms.colossal-layout','rooms.mirror-layout','rooms.flooded-layout','rooms.closing-layout')
$choiceKeys = @{
    'rooms.select' = 'rooms.original','rooms.title'
    'rooms.choose' = 'rooms.off','rooms.random-reorder','rooms.manual','rooms.expansion','rooms.remix'
    'rooms.map' = $manualKeys
    'rooms.annex' = 'rooms.random','rooms.store','rooms.office','rooms.sorting','rooms.turned-store','rooms.turned-office','rooms.pantry'
    'rooms.screen' = 'rooms.no-screen','rooms.random','rooms.screen-west','rooms.screen-east'
    'rooms.remix-layout' = 'rooms.random','rooms.layout-1','rooms.layout-2','rooms.layout-3','rooms.layout-4','rooms.layout-5','rooms.layout-6'
    'rooms.drawing' = 'rooms.generated','rooms.quayside','rooms.twin-locks','rooms.switchback','rooms.host-drawing'
}
function Get-MapButtons([int]$Page, [int]$Index) {
    if (!$Page) { "Button=$(Get-LobbyLabel 'rooms.browse-open')"; return }
    "Button=$(Get-LobbyLabel "rooms.browse-close,$Page,3")"
    $start = ($Page - 1) * 5
    for ($i=$start; $i -lt $start+5; $i++) {
        $marker = if ($Index -eq $i) { '• ' } else { '' }
        "Button=$marker$($i+1). $(Get-LobbyLabel $manualKeys[$i])"
    }
    $first = 1 + ($Page % 3) * 5
    "Button=$(Get-LobbyLabel "rooms.browse-next,$first,$($first+4)")"
}
function Assert-MapView([string]$Name, [string[]]$Tags) {
    $view = Get-LobbyRecord " view=$Name active="
    if ($reorders.ContainsKey($selection) -and $view -cmatch 'Choice(Value)?=(桌间隔断|Dining divider)/') {
        throw "Divider shown for layout $role-$Name"
    }
    if ($selection[0] -in '2','3' -and $view -cmatch '桌间隔断|Dining divider|隔断|through the divider') {
        throw "Divider visible in challenge $role-$Name"
    }
    $expected = @("Button=$($catalog['api:page.back'][[int]$english])", "Title=$(Get-LobbyLabel 'rooms.menu' $english)")
    foreach ($tag in $Tags) {
        $key,$value = $tag.Split('|')
        $caption = Get-LobbyLabel $key $english
        if (!$value) { $expected += "Note=$caption"; continue }
        $label = Get-LobbyLabel $value $english
        if ($role -ceq 'host') {
            $options = $choiceKeys[$key]
            $index = [array]::IndexOf($options,$value)
            if ($index -lt 0) { throw "Unknown choice option $tag" }
            $expected += "Choice=$caption/$label ($($index+1)/$($options.Count))/</>"
            if ($key -ceq 'rooms.map') {
                $page = if ($browser.ContainsKey($Name)) { $browser[$Name].Page } else { 0 }
                $expected += Get-MapButtons $page $index
            }
        } else { $expected += "ChoiceValue=$caption/$label" }
    }
    Assert-LobbyView $Name $expected
    $rows = @((($view -split ' active=\[',2)[1].TrimEnd(']') -split ' \| ') -cnotmatch '^Edge=')
    if (($rows -join '|') -cne ($expected -join '|')) { throw "Wrong visible map order $role-$Name" }
}
$selections = @{}
$parentStage = @{}
foreach ($state in $states.Keys) {
    $stages += $state
    $writes += 'ratlab.advanced/Match/' + $(if ($state -in 'tasks-only','roles-only') {'Enabled'} else {'Tasks'})
    if ($state -ceq 'neither') {
        $writes += @('ratlab.advanced/Match/Enabled','ratlab.advanced/Match/Tasks') * 2
    }
    if (!$maps) { continue }
    $previous = 0,0,0,0,0
    $next = 0
    $originalSteps = if ($state -ceq 'neither') { $allMaps } else { $checks }
    $sequence = @($originalSteps)
    if ($state -ceq 'combined') {
        $sequence += $dividerSteps
        $offset = $sequence.Count
        foreach ($entry in $browserPlan) { $sequence += $entry.Split(' ')[0] }
    }
    foreach ($code in $sequence) {
        # The room number spans every digit between mode and the three trailing settings.
        $fields = $code[0],$code.Substring(1,$code.Length-4),$code[-3],$code[-2],$code[-1]
        $changed = @(0..4 | Where-Object { [string]$previous[$_] -cne [string]$fields[$_] })
        if ($state -ceq 'combined' -and $next -ge $offset) {
            $saved,$action,$page = $browserPlan[$next-$offset].Split(' ')
            $browser["choice-$state-$($next+1)"] = @{
                Page=[int]$page; Action=$action; Changes=$changed.Count; Prior="choice-$state-$next"
            }
        } elseif (!$changed.Count) { throw "Empty map step $state $next" }
        if ($changed.Count -gt 1 -and ($changed -join ',') -cne '0,1') {
            throw 'Only a change of layout may write Room and Mode together.'
        }
        foreach ($index in 1,0,2,3,4) {
            if ($index -in $changed) { $writes += 'ratlab.rooms/Match/' + @('Mode','Room','Layout','Drawing','Screen')[$index] }
        }
        $previous = $fields
        $next++
        $stage = "choice-$state-$next"
        $selections[$stage] = $code
        $parentStage[$stage] = $state
        $stages += $stage
    }
}
$stages += 'balance-current','balance-guess','balance-applied','balance-restored'
$balanceWrites = 'FighterTugs','Scarecrow','DuelStunTenths','GambleCooldown','GambleSeconds','GambleSeconds','GambleCooldown'
$balanceWrites += @('DuelStunTenths') * 15
$balanceWrites += 'FighterTugs','Scarecrow','Scarecrow','Scarecrow'
foreach ($key in $balanceWrites) { $writes += "ratlab.advanced/Skills/$key" }
$stages += 'odds-zero','odds-pair','odds-release','odds-restored'
foreach ($card in 'Death','Death','Angel','Death','Angel') { $writes += "ratlab.advanced/Tarot/$card" }
$peakBytes = 0
$peakStage = ''
$digests = @{}
$original = @{}
function Get-LobbyDigest([byte[]]$Value) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($Value)).Replace('-','') }
    finally { $sha.Dispose() }
}
function Get-LobbyRecord([string]$Pattern) {
    $matchesForPattern = @($lines -cmatch $Pattern)
    if ($matchesForPattern.Count -ne 1) { throw "$role expected one record matching $Pattern" }
    return $matchesForPattern[0]
}
function Get-LobbyRows([string]$Text) {
    foreach ($raw in $Text.Split([char]10)) {
        $wire = $raw.TrimEnd([char]13)
        if (!$wire -or $wire -ceq 'E' -or $wire -ceq "P`t`t") { $wire; continue }
        if (!$decoded.ContainsKey($wire)) {
            $parts = $wire.Split([char]9)
            $width = $rowWidths[$parts[0]]
            if (!$width -or $parts.Count -ne $width + 1 -or !$parts[-1].StartsWith('@')) {
                throw "Missing lobby.4 label $role-$stage $wire"
            }
            $tags = $parts[-1].Substring(1).Split('|')
            $column = if ($parts[0] -cin 'F','P') { 2 } else { 1 }
            if ($tags.Length -ne 1 + [int]($parts[0] -ceq 'C') -or ($tags -clike 'api:*') -or
                (Get-LobbyLabel $tags[0]) -cne $parts[$column] -or
                ($parts[0] -ceq 'C' -and (Get-LobbyLabel $tags[1]) -cne $parts[2])) {
                throw "Host label mismatch $role-$stage $wire"
            }
            $decoded.Add($wire,$wire.Substring(0,$wire.LastIndexOf([char]9)))
        }
        $decoded[$wire]
    }
}
function Assert-LobbyView([string]$Name, [string[]]$Expected, [bool]$InEnglish = $english) {
    $line = Get-LobbyRecord " view=$Name active="
    if ($InEnglish -and $line -cmatch '[\u3400-\u9fff]') { throw "Untranslated row $role-$Name" }
    if ($role -ceq 'one' -and $line -cmatch '(?:Toggle|Step|Feature|Choice)=') { throw "Editable guest row $Name" }
    foreach ($text in $Expected) {
        if (!$line.Contains($text)) { throw "Wrong display $role-$Name $text" }
    }
}
function Assert-ModuleViews {
    # UI language comes from the viewer's API, independent of the other installed plugins.
    $inEnglish = $role -ceq 'one'
    $self = ' · ' + (Get-LobbyApiText 'you' $inEnglish)
    $owner = 'host · ' + (Get-LobbyApiText 'host' $inEnglish)
    $peer = 'one'
    if ($inEnglish) { $peer += $self } else { $owner += $self }
    $same = Get-LobbyApiText 'match' $inEnglish
    $missing = Get-LobbyApiText 'missing' $inEnglish
    $summary = if ($mode -ceq 'missing') { $missing + ' ' + (Get-LobbyModuleName 'ratlab.advanced' $inEnglish) } else { $same }
    $rootView = Get-LobbyRecord ' view=home active='
    $rows = @(($rootView -creplace '^.* active=\[|\]$','' -csplit ' \| ') -cnotmatch '^Edge=')
    $root = @("Button=$(Get-LobbyApiText 'status' $inEnglish)")
    $expected = @((Get-LobbyApiText 'header' $inEnglish @(2,2)))
    if ($mode -ceq 'missing') {
        $root += "Note=$missing 1"
        $expected += "$missing 1 (one)"
    }
    $root += "Button=$(Get-LobbyLabel 'page.qol' $english)", "Button=$(Get-LobbyLabel 'page.advanced' $english)"
    if ($maps) { $root += "Button=$(Get-LobbyLabel 'rooms.menu' $english)" }
    if ($rows.Count -ne $root.Count -or $rows[0] -cne $root[0] -or
        ($mode -ceq 'missing' -and $rows[1] -cne $root[1]) -or @($root | Where-Object { $_ -cnotin $rows }).Count) {
        throw "Wrong root report summary $role"
    }
    $expected += (Get-LobbyApiText 'version' $inEnglish $PluginVersion), (Get-LobbyApiText 'your-version' $inEnglish $PluginVersion),
        "$owner    $same", "$peer    $summary", (Get-LobbyApiText 'details' $inEnglish)
    Assert-LobbyView roster @("Button=$(Get-LobbyApiText 'modules' $inEnglish)") $inEnglish
    $view = Get-LobbyRecord ' view=roster active='
    $notes = @(($view -creplace '^.* active=\[|\]$','' -csplit ' \| ') -cmatch '^Note=')
    if (($notes -join '|') -cne ('Note=' + ($expected -join '|Note='))) { throw "Wrong roster display $role" }

    # These are controlled inputs to the installed classifier, not altered peer reports.
    $issues = [ordered]@{ match=@(); absent=@('unknown'); missing=@('missing'); mismatch=@('mismatch'); both=@('missing','mismatch') }
    foreach ($case in $issues.Keys) {
        $labels = @($issues[$case] | ForEach-Object { (Get-LobbyApiText $_ $inEnglish) + ' 1' })
        $bare = if ($labels.Count) { $labels -join ' · ' } else { '-' }
        $named = if ($labels.Count) { ($labels | ForEach-Object { "$_ (one)" }) -join ' · ' } else { '-' }
        $message = " classification case=$case root=[$bare] roster=[$named]"
        $null = Get-LobbyRecord "$([regex]::Escape($message))$"
        $null = Get-LobbyRecord " OK classified report $case$"
    }
    if (@($lines -cmatch ' classification case=').Count -ne $issues.Count) { throw "Unexpected classification count $role" }
    $null = Get-LobbyRecord ' OK classification kept the live reports and roster$'
    foreach ($person in 'host','one') {
        $first = $person -ceq 'host'
        $page = if ($first) { 1 } else { 2 }
        $arrow = if ($first) { 'next' } else { 'previous' }
        $report = if ($first) { $full } else { $guest }
        $title = Get-LobbyApiText 'single' $inEnglish @($page,2,$person)
        Assert-LobbyView "modules-$person" @("Title=$title","Button=$(Get-LobbyApiText $arrow $inEnglish)") $inEnglish
        $expected = foreach ($part in $full.Split('|')) {
            $caption = Get-LobbyModuleName ($part.Split('=')[0]) $inEnglish -Details
            $value = if ($report.Split('|') -ccontains $part) { $PluginVersion } else { $missing }
            "Note=$caption    $value"
        }
        $view = Get-LobbyRecord " view=modules-$person active="
        $notes = @(($view -creplace '^.* active=\[|\]$','' -csplit ' \| ') -cmatch '^Note=')
        if (($notes -join '|') -cne ($expected -join '|')) { throw "Wrong module details $role-$person" }
    }
}

function Assert-BalanceView([string]$Name, [bool]$Current = $false) {
    $view = Get-LobbyRecord " view=$Name active="
    $items = ($view -creplace '^.* active=\[|\]$','') -csplit ' \| '
    $controls = @($items | Where-Object {
        $_ -cmatch '^(?:Button=(?:应用本版平衡|Apply balance)|Note=(?:已采用本版平衡|All \d+ balance values|只恢复|Resets only))' -or
            $_ -cin "Note=$balanceNote","Note=$(Get-LobbyLabel 'skill.rebalance-scope' $true)"
    })
    if ($Name -clike 'advanced*') {
        if ($controls.Count) { throw "Balance repeated on role details $role-$Name" }
        return
    }
    $expected = @()
    if (!$Current -and $role -ceq 'host') { $expected += "Button=$balanceAction" }
    $key = if ($Current) { 'skill.rebalance-current' } else { 'skill.rebalance-scope' }
    $expected += "Note=$(Get-LobbyLabel $key $english)"
    $title = "Title=$(Get-LobbyLabel 'page.advanced' $english)"
    $first = "$featureKind=$(Get-LobbyLabel 'host.enabled' $english)/$($toggle[1])"
    $second = "$featureKind=$(Get-LobbyLabel 'host.tasks' $english)/$($toggle[1])"
    Assert-LobbyView $Name @($title,$first,$second)
    $start = [array]::IndexOf($items,$title)
    $last = $start + $expected.Count
    if (($controls -join '|') -cne ($expected -join '|') -or $start -lt 0 -or
        ($items[($start+1)..$last] -join '|') -cne ($expected -join '|') -or
        [array]::IndexOf($items,$first) -le $last -or [array]::IndexOf($items,$second) -le $last) {
        throw "Wrong balance controls or order $role-$Name"
    }
}
function Assert-BalanceSnapshot([string]$Stage, [string]$Rules) {
    # Compare every row, including the other 53 synced values and the host-only watch delay.
    $expected = $original[$role]
    if ($Stage -cne 'balance-restored') {
        $expected = $expected.Replace("`t10`t1`t@skill.escape","`t8`t1`t@skill.escape").
            Replace("`t13`t1`t@skill.scarecrow","`t10`t1`t@skill.scarecrow").
            Replace("`t30`t10`t@skill.duel-stun","`t15`t10`t@skill.duel-stun").
            Replace("$duelNote`t@chef.gunslinger,10,3,3","$(Get-LobbyLabel 'chef.gunslinger,10,3,1.5')`t@chef.gunslinger,10,3,1.5")
    }
    if ($Stage -cin 'balance-guess','balance-applied') {
        $expected = $expected.Replace("`t30`t1`t@skill.gamble-cd","`t31`t1`t@skill.gamble-cd")
    }
    if ($Stage -ceq 'balance-guess') {
        $expected = $expected.Replace("`t6`t1`t@skill.gamble-time","`t7`t1`t@skill.gamble-time").
            Replace("$gamblerNote`t@chef.gambler,6,6","$(Get-LobbyLabel 'chef.gambler,6,7')`t@chef.gambler,6,7")
    }
    $current = $Stage -cin 'balance-current','balance-applied'
    if ($current) {
        $expected = $expected.Replace("$balanceNote`t@skill.rebalance-scope","$balanceCurrent`t@skill.rebalance-current")
    }
    if ($Rules -cne $expected) { throw "Unexpected balance snapshot $role-$Stage" }
    Assert-BalanceView $Stage $current
    $null = Get-LobbyRecord " OK matching balance $Stage$"
}
function Assert-ChanceHome([string]$Name) {
    $expected = @("Title=$(Get-LobbyLabel 'page.odds' $english)","Note=$(Get-LobbyLabel 'odds.help' $english)")
    foreach ($group in $cardGroups.Keys) { $expected += "Button=$(Get-LobbyLabel "page.odds-$group" $english)" }
    $count = 4 # back and three groups
    if ($role -ceq 'host') { $expected += "Button=$(Get-LobbyLabel 'odds.reset')"; $count++ }
    Assert-LobbyView $Name $expected
    if ([regex]::Matches((Get-LobbyRecord " view=$Name active="),'Button=').Count -ne $count) {
        throw "Unexpected chance controls $role-$Name"
    }
}
function Assert-ChanceGroup([string]$Name, [string]$Group, [string]$Sample = 'odds-restored', [bool]$InEnglish = $english) {
    $free = if ($Sample -cin 'odds-pair','odds-release') { 97 } else { 100 }
    Assert-LobbyView $Name @("Title=$(Get-LobbyLabel "page.odds-$Group" $InEnglish)",
        "Note=$(Get-LobbyLabel "odds.free,$free" $InEnglish)") $InEnglish
    $n = 5 * [array]::IndexOf(@($cardGroups.Keys),$Group)
    $expected = foreach ($card in $cardGroups[$Group]) {
        $label = Get-LobbyLabel "tarot:$card.name" $InEnglish
        $amount = $tickets[$Sample][$n++]
        if ($role -ceq 'host') { "Step=$label/-/$amount/+" } else { "Value=$label/$amount" }
        if ($role -ceq 'host' -and (($card -ceq 'death' -and $Sample -cin 'odds-zero','odds-pair') -or
            ($card -ceq 'angel' -and $Sample -cin 'odds-pair','odds-release'))) {
            "Button=$($catalog['odds.release'][0] -f $label)"
        }
    }
    $back = if ($role -ceq 'host' -or $Name -ceq 'odds-move-zh') { '返回' } else { 'Back to ' }
    $items = (((Get-LobbyRecord " view=$Name active=") -creplace '^.* active=\[|\]$','') -csplit ' \| ')
    $actual = $items -cmatch '^(?:Button|Step|Value|Toggle|Choice|Feature)='
    if (($actual -join '|') -cne ((@("Button=$back$(Get-LobbyLabel 'page.odds' $InEnglish)") + $expected) -join '|')) {
        throw "Wrong tarot chances or controls $role-$Name"
    }
}
function Assert-SkillView([string]$Name, [string]$Page, [string]$Note, [bool]$InEnglish = $english, [string]$Sliders = $tuningPages[$Page]) {
    $roleKey = $Page.Split('/')[-1]
    $expected = @("Title=$(Get-LobbyLabel "roles:$roleKey" $InEnglish)","Note=$(Get-LobbyLabel $Note $InEnglish)")
    foreach ($step in $Sliders.Split(' ')) {
        $key,$amount,$scale = $step -split '[=/]'
        if ($scale -eq 10) { $amount = ([decimal]$amount / 10).ToString('0.0',[Globalization.CultureInfo]::InvariantCulture) }
        $label = Get-LobbyLabel "skill.$key" $InEnglish
        $expected += if ($role -ceq 'host') { "Step=$label/-/$amount/+" } else { "Value=$label/$amount" }
    }
    Assert-LobbyView $Name $expected $InEnglish
}
function Assert-FighterView([string]$Name, [int]$Presses) {
    $title = Get-LobbyLabel 'roles:job.fighter' $english
    $hint = Get-LobbyLabel 'job.fighter' $english
    $required = @("Title=$title","Note=$hint")
    foreach ($entry in @('skill.fighter-cd',45),@('skill.stamina',4),@('skill.escape',$Presses)) {
        $label = Get-LobbyLabel $entry[0] $english
        $required += if ($role -ceq 'host') { "Step=$label/-/$($entry[1])/+" } else { "Value=$label/$($entry[1])" }
    }
    Assert-LobbyView $Name $required
}
function Assert-PoisonView([string]$Name, [int]$Alarm = 0, [int]$Fast = 0) {
    $last = @("$toggleKind=$(Get-LobbyLabel 'host.poison-alarm' $english)/$($toggle[$Alarm])",
        "Note=$(Get-LobbyLabel 'map.poison-alarm' $english)",
        "$toggleKind=$(Get-LobbyLabel 'host.fast-poison' $english)/$($toggle[$Fast])",
        "Note=$(Get-LobbyLabel 'map.fast-poison' $english)")
    Assert-LobbyView $Name $last
    $view = Get-LobbyRecord " view=$Name active="
    $rows = @(($view -creplace '^.* active=\[|\]$','' -csplit ' \| ') -cnotmatch '^Edge=')
    if ($rows.Count -ne $roleRows -or ($rows[-4..-1] -join '|') -cne ($last -join '|')) {
        throw "Wrong role page size or poison order $role-$Name"
    }
}
function Assert-CommonView([string]$Name, [int]$Hunger, [int]$Move = 1) {
    Assert-LobbyView $Name @("Title=$(Get-LobbyLabel 'page.common' $english)",
        "Button=$(Get-LobbyLabel 'page.cooldowns' $english)",
        "$toggleKind=$(Get-LobbyLabel 'host.breath' $english)/$($toggle[1])",
        "$toggleKind=$(Get-LobbyLabel 'host.cage' $english)/$($toggle[$Move])",
        "$toggleKind=$(Get-LobbyLabel 'host.cage-hunger' $english)/$($toggle[$Hunger])",
        "Note=$(Get-LobbyLabel 'chef.cage-hunger' $english)")
}
function Assert-RootMode([string]$Name, [bool]$RolesOn, [bool]$TasksOn) {
    $notice = if ($RolesOn -or $TasksOn) { 'home.notice' } else { 'home.both-off' }
    $expected = "Note=$(Get-LobbyLabel $notice $english)"
    $view = Get-LobbyRecord " view=$Name active="
    $rows = @((($view -split ' active=\[',2)[1].TrimEnd(']') -csplit ' \| '))
    $notices = foreach ($key in 'home.notice','home.both-off','home.challenge') { "Note=$(Get-LobbyLabel $key $english)" }
    if ((@($rows | Where-Object { $_ -cin $notices }) -join '|') -cne $expected) {
        throw "Wrong root notice $role-$Name"
    }
    $resetKeys = "Button=$(Get-LobbyLabel 'page.reset')","Button=$(Get-LobbyLabel 'page.reset' $true)"
    $resets = @($rows | Where-Object { $_ -cin $resetKeys })
    if ($resets.Count -ne [int]($role -ceq 'host') -or ($resets.Count -and $resets[0] -cne "Button=$(Get-LobbyLabel 'page.reset')")) {
        throw "Wrong reset access $role-$Name"
    }
    $features = @("$featureKind=$(Get-LobbyLabel 'host.enabled' $english)/$($toggle[[int]$RolesOn])",
        "$featureKind=$(Get-LobbyLabel 'host.tasks' $english)/$($toggle[[int]$TasksOn])")
    Assert-LobbyView $Name $features
    if ((($rows -cmatch '^Feature(Value)?=') -join '|') -cne ($features -join '|')) { throw "Wrong root switches $role-$Name" }
}
function Assert-CooldownView([string]$Name, [bool]$InEnglish = $english) {
    $items = @("Title=$(Get-LobbyLabel 'page.cooldowns' $InEnglish)", "Note=$(Get-LobbyLabel 'skill.chef-note' $InEnglish)")
    foreach ($entry in @('skill.chef-cd',30),@('skill.chef-mid-cd',26),@('skill.chef-large-cd',22)) {
        $title = Get-LobbyLabel $entry[0] $InEnglish
        $items += if ($role -ceq 'host') { "Step=$title/-/$($entry[1])/+" } else { "Value=$title/$($entry[1])" }
    }
    Assert-LobbyView $Name $items $InEnglish
}
function Assert-TaskView([string]$Name, [int]$Phone) {
    $controls = @("$featureKind=$(Get-LobbyLabel 'host.expanded-goals' $english)/$($toggle[1])",
        "$featureKind=$(Get-LobbyLabel 'host.goals' $english)/$($toggle[1])",
        "$toggleKind=$(Get-LobbyLabel 'host.ritual' $english)/$($toggle[1])",
        "$toggleKind=$(Get-LobbyLabel 'host.random-phone' $english)/$($toggle[$Phone])",
        "$toggleKind=$(Get-LobbyLabel 'host.lock' $english)/$($toggle[0])")
    Assert-LobbyView $Name ($controls + @("Title=$(Get-LobbyLabel 'host.tasks' $english)",
        "Note=$(Get-LobbyLabel 'map.random-phone' $english)","$($controls[-1]) | Note=$(Get-LobbyLabel 'map.lock-trigger' $english)"))
    $view = Get-LobbyRecord " view=$Name active="
    $rows = @((($view -split ' active=\[',2)[1].TrimEnd(']') -split ' \| ') -cmatch '^(FeatureValue|Feature|Value|Toggle)=')
    if (($rows -join '|') -cne ($controls -join '|')) { throw "Wrong visible task order $role-$Name" }
}
function Assert-PoolView([string]$Name, [int]$Ovens = 1, [int]$Toilets = 1, [int]$Heist = 1, [int]$Relight = 1, [int]$Priority = 0) {
    $line = Get-LobbyRecord " view=$Name active="
    if ([regex]::Matches($line,'(?:Toggle|Value)=').Count -ne 5) { throw "Unexpected pool switches $role-$Name" }
    Assert-LobbyView $Name @("$toggleKind=$(Get-LobbyLabel 'pool.priority' $english)/$($toggle[$Priority])",
        "Note=$(Get-LobbyLabel 'pool.priority-note' $english)","Note=$(Get-LobbyLabel 'pool.draw' $english)",
        "$toggleKind=$(Get-LobbyLabel 'pool.ovens' $english)/$($toggle[$Ovens])",
        "$toggleKind=$(Get-LobbyLabel 'pool.toilets' $english)/$($toggle[$Toilets])",
        "$toggleKind=$(Get-LobbyLabel 'pool.heist' $english)/$($toggle[$Heist])","Note=$(Get-LobbyLabel 'pool.heist-note' $english)",
        "$toggleKind=$(Get-LobbyLabel 'pool.relight' $english)/$($toggle[$Relight])","Note=$(Get-LobbyLabel 'pool.relight-note' $english)",
        "Note=$(Get-LobbyLabel "map.goals,$($Ovens + $Toilets + $Heist + $Relight)" $english)",
        "Note=$(Get-LobbyLabel 'pool.ovens-note' $english)","Note=$(Get-LobbyLabel 'pool.toilets-note,4' $english)")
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
    $null = Get-LobbyRecord ' OK channel ratlab\.lobby\.4$'
    $channels = @($lines -cmatch ' OK channel ratlab\.')
    $advanced = $role -ceq 'host' -or $mode -cne 'missing'
    $english = $role -ceq 'one' -and $advanced
    $null = Get-LobbyRecord ' OK exact configuration inventory$'
    $keyCount = if ($maps) { 136 } elseif ($advanced) { 131 } else { 0 }
    $inventory = if ($advanced) { 'advanced=128 synced=67 hostOnly=1 rats=11 styles=8' } else { 'advanced=0 synced=0 hostOnly=0 rats=0 styles=0' }
    $null = Get-LobbyRecord " config keys=$keyCount $inventory$"
    if ($advanced) {
        $null = Get-LobbyRecord ' OK fighter default 8 and range 2 to 30$'
        $null = Get-LobbyRecord ' OK DuelStunTenths default 15 and range 5 to 100$'
        $preset = if ($role -ceq 'host') { 'fighter=10 duelStun=30' } else { 'fighter=6 duelStun=15' }
        $null = Get-LobbyRecord " preset $preset$"
        $null = Get-LobbyRecord ' OK gun recall default 90 and range 30 to 180$'
        $null = Get-LobbyRecord ' OK MoleSwapTenths default 30 and range 10 to 100$'
        $null = Get-LobbyRecord ' OK ScoutRest default 6 and range 0 to 60$'
        $null = Get-LobbyRecord ' OK SpiritRest default 0 and range 0 to 60$'
        $null = Get-LobbyRecord ' OK eleven mouse jobs and eight chef styles default on, poison and priority default off$'
        $null = Get-LobbyRecord ' OK advanced frame 383 including epoch and tuning 67, task frame 33$'
        $null = Get-LobbyRecord ' OK tarot request 28 result 39, gamble ready 16 notice 54$'
        $null = Get-LobbyRecord ' OK action packet 5 bytes, medium afterlife command 5$'
        $null = Get-LobbyRecord ' OK puppet request 52 and bowl effect 23$'
        $null = Get-LobbyRecord ' OK tarot is support 14 and gambler is style 8$'
        $null = Get-LobbyRecord ' OK TarotCooldown default 30 and range 10 to 120$'
        $null = Get-LobbyRecord ' OK GambleRange default 6 and range 2 to 12$'
        $null = Get-LobbyRecord ' OK GambleSeconds default 6 and range 2 to 10$'
        $null = Get-LobbyRecord ' OK GambleCooldown default 30 and range 15 to 120$'
        $null = Get-LobbyRecord ' OK both root switches default on$'
        $null = Get-LobbyRecord ' OK cage timing defaults on$'
        $null = Get-LobbyRecord ' OK ritual scaling not bound$'
        $null = Get-LobbyRecord ' OK quick poisoning defaults off$'
        $null = Get-LobbyRecord ' OK quick poisoning flag 32, all features 63$'
        $null = Get-LobbyRecord ' OK fifteen tarot chances default auto and range -1 to 100$'
        $null = Get-LobbyRecord ' OK cage timing flag 16 and report 21$'
        $null = Get-LobbyRecord ' OK care 30, snare 17 and prompt 24, warden ends 25 and holds 26$'
        $null = Get-LobbyRecord ' OK random phone number defaults on$'
        $null = Get-LobbyRecord ' OK cage hunger defaults on$'
        $null = Get-LobbyRecord ' OK move empty cage defaults on$'
        $null = Get-LobbyRecord ' OK four goals default on and old settings unbound$'
        $null = Get-LobbyRecord ' OK wisp is ranger 13$'
    }
    $roleRows = if ($role -ceq 'host') { 16 } else { 15 }
    $null = Get-LobbyRecord " OK role page rows=$roleRows readable and inside screen$"
    $toggleKind = if ($role -ceq 'host') { 'Toggle' } else { 'Value' }
    $featureKind = if ($role -ceq 'host') { 'Feature' } else { 'FeatureValue' }
    $toggle = if ($role -ceq 'host') { '关闭','开启' } else { 'Off','On' }
    $lists = @("Button=$(Get-LobbyLabel 'page.rats' $english)","Button=$(Get-LobbyLabel 'page.chefs' $english)")
    Assert-LobbyView rules ($lists + @("Note=$(Get-LobbyLabel 'home.roles' $english)"))
    $homeNotice = "Note=$(Get-LobbyLabel 'home.notice' $english)"
    $taskNotice = "Note=$(Get-LobbyLabel 'tasks.solo' $english)"
    Assert-LobbyView rules @($homeNotice)
    Assert-LobbyView tasks-only @($homeNotice, $taskNotice)
    if ((Get-LobbyRecord ' view=rules active=').Contains($taskNotice)) { throw "Tasks-only notice on combined page $role" }
    $advancedView = Get-LobbyRecord ' view=advanced active='
    if ($lists.Where({ $advancedView.Contains($_) }).Count) { throw "Job list still nested on $role" }
    $parent = if ($role -ceq 'host') { '返回职业与任务' } else { 'Back to ' + (Get-LobbyLabel 'page.advanced' $english) }
    Assert-LobbyView rats @("Button=$parent")
    Assert-LobbyView chef @("Button=$parent","Title=$(Get-LobbyLabel 'page.chefs' $english) | Note=$(Get-LobbyLabel 'chef.draw' $english)")
    Assert-LobbyView advanced @("$toggleKind=$(Get-LobbyLabel 'host.traps' $english)/$($toggle[0])",
        "Note=$(Get-LobbyLabel 'map.traps' $english)","Note=$(Get-LobbyLabel 'map.heal' $english)",
        "$toggleKind=$(Get-LobbyLabel 'host.cage-check' $english)/$($toggle[1])","Note=$(Get-LobbyLabel 'map.cage-check' $english)",
        "Note=$(Get-LobbyLabel 'map.cage-check' $english) | $toggleKind=$(Get-LobbyLabel 'host.poison-alarm' $english)/$($toggle[0])")
    $null = Get-LobbyRecord ' OK fourteen balance values before switches on rules$'
    $null = Get-LobbyRecord ' OK no balance controls on role details$'
    $null = Get-LobbyRecord ' OK balance preset restored$'
    Assert-BalanceView rules
    Assert-BalanceView advanced
    Assert-LobbyView advanced-current @("$toggleKind=$(Get-LobbyLabel 'host.traps' $english)/$($toggle[0])")
    Assert-BalanceView advanced-current
    Assert-PoisonView advanced
    Assert-PoisonView advanced-current
    foreach ($item in @('scout','skill.scan-rest',6),@('medium','skill.spirit-rest',0)) {
        $job,$key,$delay = $item
        $caption = Get-LobbyLabel $key $english
        $shown = if ($role -ceq 'host') { "Step=$caption/-/$delay/+" } else { "Value=$caption/$delay" }
        Assert-LobbyView $job @("Title=$(Get-LobbyLabel "roles:job.$job" $english)",$shown,
            "Note=$(Get-LobbyLabel "job.$job" $english)")
    }
    Assert-LobbyView rats @("$featureKind=$(Get-LobbyLabel 'roles:job.wisp' $english)/$($toggle[0])",
        "$featureKind=$(Get-LobbyLabel 'roles:job.tarot' $english)/$($toggle[1])")
    Assert-LobbyView chef @("$featureKind=$(Get-LobbyLabel 'roles:style.gambler' $english)/$($toggle[1])")
    Assert-SkillView tarot $tarotPage 'job.tarot'
    Assert-LobbyView tarot @("Button=$(Get-LobbyLabel 'page.odds' $english)")
    Assert-ChanceHome odds
    foreach ($group in $cardGroups.Keys) { Assert-ChanceGroup "odds-$group" $group }
    if ($english) {
        Assert-ChanceGroup odds-move-zh move odds-restored $false
        Assert-ChanceGroup odds-move-en move
        $null = Get-LobbyRecord ' OK guest language switched without editing host or guest values odds-move$'
    }
    $null = Get-LobbyRecord ' OK tarot chance pages keep the preset$'
    $null = Get-LobbyRecord ' OK independent tarot edit odds-one$'
    $null = Get-LobbyRecord ' OK tarot chances fully restored$'
    Assert-SkillView gambler $gamblerPage 'chef.gambler,6,6'
    $null = Get-LobbyRecord ' OK tarot details keep the preset$'
    $null = Get-LobbyRecord ' OK gambler details keep the preset$'
    Assert-CommonView common 1
    Assert-CooldownView cooldowns
    Assert-SkillView puppeteer $puppetPage 'job.puppeteer'
    Assert-SkillView trickster $tricksterPage 'job.trickster'
    Assert-LobbyView trickster @("Note=$(Get-LobbyLabel 'job.trickster.boost' $english)")
    Assert-LobbyView wisp @("Title=$(Get-LobbyLabel 'roles:job.wisp' $english)",
        "Note=$(Get-LobbyLabel 'job.wisp,10,1.5' $english)","Note=$(Get-LobbyLabel 'job.wisp.note' $english)")
    $null = Get-LobbyRecord ' OK disabled wisp opens without enabling$'
    $null = Get-LobbyRecord ' OK disabled gunslinger opens without enabling$'
    $jumpLabel = Get-LobbyLabel 'skill.mole-swap' $english
    $jump = if ($role -ceq 'host') { "Step=$jumpLabel/-/3.0/+" } else { "Value=$jumpLabel/3.0" }
    Assert-LobbyView shepherd @("Title=$(Get-LobbyLabel 'roles:style.shepherd' $english)",$jump,
        "Note=$(Get-LobbyLabel 'chef.shepherd,3' $english)","Note=$(Get-LobbyLabel 'chef.mole-food,10' $english)")
    $gunPage = "$chefsPage/style.gunslinger"
    Assert-SkillView gunslinger $gunPage 'chef.gunslinger,10,3,3'
    Assert-SkillView gunslinger-balanced $gunPage 'chef.gunslinger,10,3,1.5' $english ($tuningPages[$gunPage].Replace('duel-stun=30/10','duel-stun=15/10'))
    Assert-SkillView gunslinger-restored $gunPage 'chef.gunslinger,10,3,3'
    Assert-FighterView fighter-balanced 8
    Assert-FighterView fighter-restored 10
    $null = Get-LobbyRecord ' OK disabled exiler opens without enabling$'
    Assert-LobbyView exile @("Title=$(Get-LobbyLabel 'roles:style.exile' $english)",
        "Note=$(Get-LobbyLabel 'chef.exile,30' $english)","Note=$(Get-LobbyLabel 'chef.exile-return,20' $english)")
    $echo = @("Title=$(Get-LobbyLabel 'roles:style.listen' $english)","Note=$(Get-LobbyLabel 'chef.listen,2.5' $english)")
    foreach ($entry in @('skill.warning','0.5'),@('skill.listen-scan','2.5'),@('skill.echo','1.5')) {
        $label = Get-LobbyLabel $entry[0] $english
        $echo += if ($role -ceq 'host') { "Step=$label/-/$($entry[1])/+" } else { "Value=$label/$($entry[1])" }
    }
    Assert-LobbyView echo $echo
    Assert-LobbyView second-strike @("Title=$(Get-LobbyLabel 'page.listen-follow' $english)",
        "Note=$(Get-LobbyLabel 'chef.listen-follow,6' $english)")
    Assert-LobbyView phantom @("Title=$(Get-LobbyLabel 'roles:style.cloak' $english)",
        "Note=$(Get-LobbyLabel 'chef.cloak,8,1.5,1.5' $english)","Note=$(Get-LobbyLabel 'chef.cloak-move,1,50' $english)")
    Assert-TaskView tasks 1
    Assert-LobbyView warden @("Note=$(Get-LobbyLabel 'chef.scarecrow' $english)","Note=$(Get-LobbyLabel 'chef.return' $english)")
    Assert-PoolView pool
    Assert-FighterView fighter 10
    $source = if ($role -ceq 'host') { 'zh source=host' } elseif ($english) { 'en source=local' } else { 'zh source=fallback' }
    $null = Get-LobbyRecord " labels language=$source readonly=$($role -ceq 'one')$"
    if ($english) {
        Assert-LobbyView home @('Button=Room & Rescue','Button=Roles & Tasks')
        Assert-LobbyView room @('Title=Room & Rescue','Value=Player limit/12','Note=2 connected')
        Assert-LobbyView rules @('FeatureValue=Versus Roles/On','FeatureValue=Task variants/On')
        Assert-LobbyView advanced @('Back to Roles & Tasks','Value=Traps & injuries/Off','Current lobby · Roles 1 · Ordinary rats 0')
        Assert-LobbyView rats @('FeatureValue=Magician/Off','FeatureValue=Brawler/On')
        Assert-LobbyView fighter @('Back to Rat Roles','Value=Presses to escape/10',(Get-LobbyLabel 'job.fighter' $true))
        Assert-LobbyView chef @('Title=Chef Styles','Echo/On','Warden/On','Phantom/Off','Shepherd/On','Hunter/On','Gunslinger/Off','Exiler/Off')
        Assert-LobbyView warden @('Title=Warden','Value=Robot chef duration (s)/13')
        Assert-LobbyView warden-zh @('Title=守望者','Value=机器厨师时长（秒）/13',"Note=$wardenNote","Note=$handoffNote") $false
        Assert-LobbyView warden-en @('Title=Warden','Value=Robot chef duration (s)/13',
            "Note=$(Get-LobbyLabel 'chef.scarecrow' $true)","Note=$(Get-LobbyLabel 'chef.return' $true)")
        Assert-LobbyView pool-zh @('Value=扩展任务优先/关闭',"Note=$priorityNote","Note=$drawNote",
            'Value=两台微波炉同时运转/开启',"Note=$ovensNote",'Value=堵住男女厕马桶/开启',"Note=$toiletsNote",
            'Value=偷走戒指和预订牌/开启',"Note=$heistNote",'Value=回头点灯/开启',"Note=$relightNote",'Note=已选 4/4 项。') $false
        Assert-PoolView pool-en
        Assert-CooldownView cooldowns-zh $false
        Assert-CooldownView cooldowns-en $true
        Assert-LobbyView cooldowns-zh @('Button=返回厨师通用') $false
        Assert-LobbyView cooldowns-en @('Button=Back to Chef Utilities')
        Assert-SkillView gambler-zh $gamblerPage 'chef.gambler,6,6' $false
        Assert-SkillView gambler-en $gamblerPage 'chef.gambler,6,6'
        foreach ($page in 'warden','pool','cooldowns','gambler') {
            $null = Get-LobbyRecord " OK guest language switched without editing host or guest values $page$"
        }
    } elseif ($role -ceq 'one') {
        Assert-LobbyView home @('Button=房间与救援','Button=职业与任务')
        Assert-LobbyView room @('Title=房间与救援','Value=总人数/12','Note=已连入 2 人')
        Assert-LobbyView rules @('FeatureValue=职业对抗/On','FeatureValue=任务异化/On')
        Assert-LobbyView advanced @('Back to 职业与任务','Value=鼠夹与受伤/Off','按当前人数，抽到职业 1 只，普通鼠 0 只。')
        Assert-LobbyView chef @('Title=厨师流派','回声者/On','守望者/On','隐行者/Off','牧羊人/On','追猎者/On','枪手/Off','放逐者/Off')
        Assert-LobbyView warden @('Title=守望者','Value=机器厨师时长（秒）/13')
    }
    if ($advanced) { $null = Get-LobbyRecord " OK channel ratlab\.advanced\.$([regex]::Escape($PluginVersion))$" }
    if ($maps) {
        $null = Get-LobbyRecord " OK channel ratlab\.rooms\.7\.$([regex]::Escape($PluginVersion))$"
        foreach ($route in '7 code 17 layout 1','8 code 18 layout 2','9 code 19 layout 3','10 code 20 layout 4',
            '12 code 21 layout 8','13 code 22 layout 9','14 code 23 layout 11','15 code 24 layout 12','16 code 25 layout 13','17 code 26 layout 15',
            '18 code 27 layout 17','19 code 28 layout 21','20 code 29 layout 22','21 code 30 layout 23','22 code 31 layout 16') {
            $null = Get-LobbyRecord " OK manual room $route$"
        }
    }
    if ($maps) {
        $null = Get-LobbyRecord ' OK random overhaul draw 0 code 25$'
        $null = Get-LobbyRecord ' OK random overhaul draw 1 code 26$'
    }
    if (@($lines -cmatch ' OK random overhaul draw ').Count -ne 2 * [int]$maps) { throw "Wrong random overhaul size $role" }
    if (@($lines -cmatch ' OK manual room ').Count -ne 15 * [int]$maps) { throw "Unexpected manual rooms $role" }
    if ($channels.Count -ne 1 + [int]$advanced + [int]$maps) { throw "Unexpected channels on $role." }
    $null = Get-LobbyRecord ' OK native names host and one$'
    $null = Get-LobbyRecord " reports local=$([regex]::Escape($local)) host=$([regex]::Escape($full)) one=$([regex]::Escape($guest))$"
    $null = Get-LobbyRecord ' OK visible lobby note$'
    $null = Get-LobbyRecord " f8 screen=$screen$"
    $null = Get-LobbyRecord " roster host=match one=$status names=host,one version=$([regex]::Escape($PluginVersion))$"
    $null = Get-LobbyRecord ' OK host module details$'
    $null = Get-LobbyRecord ' OK guest module details$'
    Assert-ModuleViews
    if ($maps) {
        $null = Get-LobbyRecord ' OK four top level buttons only$'
        foreach ($state in $states.Keys) {
            $null = Get-LobbyRecord " OK initial named map selection $state$"
            $null = Get-LobbyRecord " OK original map restored $state$"
        }
        $null = Get-LobbyRecord ' OK host drawing navigation preserves selections$'
        if ($lines -cmatch ' OK .*stops at (?:upper bound|boundary)') { throw "Obsolete stopped arrow $role" }
        if (@($lines -cmatch ' browser stage=').Count -ne $browser.Count) { throw "Wrong browser action count $role" }
        $noWrites = @($browser.Values | Where-Object { !$_.Changes }).Count
        if (@($lines -cmatch ' OK browser navigation without edits ').Count -ne $noWrites) { throw "Wrong browser no-write count $role" }
        if (@($lines -cmatch ' map stage=').Count -ne $selections.Count) { throw "Incorrect number of map selections $role" }
    } else {
        $null = Get-LobbyRecord ' OK three top level buttons only$'
        if ($lines -cmatch ' (?:map|browser) stage=') { throw 'Unexpected map selections.' }
    }
    $null = Get-LobbyRecord ' OK temporary language$'
    $null = Get-LobbyRecord ' OK independent role and task controls$'
    $null = Get-LobbyRecord ' OK one rat role preview on versus$'
    $null = Get-LobbyRecord ' OK all room rules restored$'
    if (@($lines -cmatch ' rules stage=').Count -ne $states.Count) { throw "Unexpected rules transitions $role" }
    if ((@($lines -cmatch ' snapshot=' -creplace '^.* snapshot=([^\s]+) .*$','$1') -join '|') -cne ($stages -join '|')) {
        throw "Wrong snapshot order $role"
    }
    $null = Get-LobbyRecord ' OK one rat role preview on roles$'
    $null = Get-LobbyRecord ' OK two independent task feature rows$'
    $null = Get-LobbyRecord ' OK three shuffle choices and complete table$'
    $planLine = Get-LobbyRecord ' shuffle plans='
    if ($planLine -cnotmatch ' shuffle plans=(?<count>[1-9]\d*)$') { throw "Invalid plan count $role" }
    $planCount = $Matches.count
    if ($english) { Assert-LobbyView sites @("Note=$(Get-LobbyLabel "map.sites,$planCount" $english)") }
    $null = Get-LobbyRecord ' OK four tasks selected and priority off$'
    if (@($lines -cmatch ' snapshot=').Count -ne $stages.Count) { throw "Unexpected snapshot count $role" }
    foreach ($stage in $stages) {
        $line = Get-LobbyRecord " snapshot=$stage "
        if ($line -cnotmatch ' sha256=(?<hash>[A-F0-9]{64}) bytes=(?<length>[1-9][0-9]*)$') { throw "Malformed snapshot $stage" }
        $digests["$role-$stage"] = $Matches.hash
        $raw = [IO.File]::ReadAllBytes("$dir/$Token-$role-rules-$stage.txt")
        if ($raw.Length -gt 16384 -or $Matches.length -cne $raw.Length.ToString() -or
            $digests["$role-$stage"] -cne (Get-LobbyDigest $raw)) { throw "Snapshot evidence lost $role-$stage" }
        if ($role -ceq 'host' -and [int]$Matches.length -gt $peakBytes) {
            $peakBytes = [int]$Matches.length
            $peakStage = $stage
        }
        $wire = $utf8.GetString($raw)
        if ($wire -cmatch '\t@(?:host|map)\.ritual-uses(?:\r?\n|$)') { throw "Retired ritual option $role-$stage" }
        $rules = Expand-LobbyNotes $wire $compactModules $expandedNotes
        if ($stage -clike 'balance-*') {
            Assert-BalanceSnapshot $stage $rules
            continue
        }
        if ($tickets.ContainsKey($stage)) {
            $expected = $original[$role].Replace($chanceRows['odds-restored'],$chanceRows[$stage])
            if ($rules -cne $expected) { throw "Unexpected tarot snapshot $role-$stage" }
            $null = Get-LobbyRecord " OK independent tarot edit $stage$"
            $null = Get-LobbyRecord " OK matching tarot chances $stage$"
            if ($stage -ceq 'odds-restored') { Assert-ChanceHome $stage }
            else { Assert-ChanceGroup $stage rare $stage }
            if ($stage -ceq 'odds-zero') { Assert-ChanceGroup "$stage-auto" food $stage }
            if ($stage -ceq 'odds-release') { Assert-ChanceGroup "$stage-auto" move $stage }
            continue
        }
        $bit = if ($stage -ceq 'on') { '1' } else { '0' }
        $shuffle = [int]($stage -cne 'ShuffleGoals-changed')
        $phone = [int]($stage -cne 'RandomPhone-changed')
        $timing = [int]($stage -cne 'CageCheck-changed')
        $pool = [int]($stage -cne 'ExpandedGoals-changed')
        $priority = [int]($stage -ceq 'GoalPriority-changed')
        $ovens = [int]($stage -cne 'GoalOvens-changed')
        $toilets = [int]($stage -cne 'GoalToilets-changed')
        $heist = [int]($stage -cne 'GoalHeist-changed')
        $relight = [int]($stage -cne 'GoalRelight-changed')
        $poison = [int]($stage -ceq 'PoisonAlarm-changed')
        $fast = [int]($stage -ceq 'FastPoison-changed')
        $cageHunger = [int]($stage -cne 'CageHunger-changed')
        $moveCage = [int]($stage -cne 'MoveEmptyCage-changed')
        $wisp = [int]($stage -ceq 'Wisp-changed')
        $tarot = [int]($stage -cne 'Tarot-changed')
        $gambler = [int]($stage -cne 'Gambler-changed')
        $presses = if ($stage -ceq 'FighterTugs-increased') { 12 } else { 10 }
        $state = if ($parentStage.ContainsKey($stage)) { $parentStage[$stage] } else { $stage }
        $roles = $state -cnotin 'tasks-only','neither'
        $tasks = $state -cnotin 'roles-only','neither'
        $selection = '0000'
        $screenIndex = 0
        if ($selections.ContainsKey($stage)) {
            $selection = $selections[$stage].Substring(0,$selections[$stage].Length-1)
            $screenIndex = [int]::Parse($selections[$stage][-1])
            $roomNumber = [int]$selection.Substring(1,$selection.Length-3)
            $null = Get-LobbyRecord " map stage=$stage mode=$($selection[0]) room=$roomNumber layout=$($selection[-2]) drawing=$($selection[-1]) screen=$screenIndex readonly=$($role -ceq 'one')$"
            $null = Get-LobbyRecord " OK named selection $stage$"
            $null = Get-LobbyRecord " OK readable map hints $stage$"
            $null = Get-LobbyRecord " OK restaurant presets preserved $stage$"
            $null = Get-LobbyRecord " OK matching selection $stage$"
            if ($browser.ContainsKey($stage)) {
                $step = $browser[$stage]
                $expected = if ($role -ceq 'host') { "action=$($step.Action) page=$($step.Page) writes=$($step.Changes)" }
                    else { 'action=observe page=0 writes=0' }
                $null = Get-LobbyRecord " browser stage=$stage $([regex]::Escape($expected))$"
                if (!$step.Changes) {
                    $null = Get-LobbyRecord " OK browser navigation without edits $stage$"
                    if ($digests["$role-$stage"] -cne $digests["$role-$($step.Prior)"]) { throw "Browsing changed snapshot $role-$stage" }
                }
            }
            Assert-MapView $stage @(Get-MapTags $selection $screenIndex)
            if ($stage -cin 'choice-combined-4','choice-combined-5','choice-combined-6') {
                $null = Get-LobbyRecord " OK both presets visible without edits $stage$"
                $view = Get-LobbyRecord " view=rules-$stage active="
                $kind = if ($role -ceq 'host') { 'Feature' } else { 'FeatureValue' }
                $on = if ($role -ceq 'host') { '开启' } else { 'On' }
                Assert-LobbyView "rules-$stage" $lists
                Assert-LobbyView "rules-$stage" @("$kind=$(Get-LobbyLabel 'host.enabled' $english)/$on","$kind=$(Get-LobbyLabel 'host.tasks' $english)/$on")
                if ($view.Contains((Get-LobbyLabel 'home.challenge' $english)) -ne ($selection[0] -in '2','3') -or
                    $view.Contains((Get-LobbyLabel 'home.notice' $english)) -ne ($selection[0] -eq '0')) {
                    throw "Wrong visible restaurant presets $role-$stage"
                }
            }
        } elseif ($states.Contains($stage)) {
            $null = Get-LobbyRecord " rules stage=$stage roles=$roles tasks=$tasks readonly=$($role -ceq 'one')$"
            $null = Get-LobbyRecord " OK independent root switch $stage$"
            $null = Get-LobbyRecord " OK matching rules $stage$"
            Assert-RootMode $stage $roles $tasks
        } elseif ($stage -clike 'FighterTugs-*') {
            $null = Get-LobbyRecord " OK independent fighter step $stage$"
            $null = Get-LobbyRecord " OK matching fighter presses $stage$"
            Assert-FighterView $stage $presses
        } elseif ($stage -cmatch '-(changed|restored)$') {
            $null = Get-LobbyRecord " OK isolated switch $stage$"
            $null = Get-LobbyRecord " OK matching switch $stage$"
            if ($stage -cmatch '^Goal(Priority|Ovens|Toilets|Heist|Relight)-') {
                $null = Get-LobbyRecord " OK goal leaves master on $stage$"
                Assert-PoolView $stage $ovens $toilets $heist $relight $priority
            } elseif ($stage -clike 'Wisp-*') {
                Assert-LobbyView $stage @("$featureKind=$(Get-LobbyLabel 'roles:job.wisp' $english)/$($toggle[$wisp])")
            } elseif ($stage -clike 'Tarot-*') {
                Assert-LobbyView $stage @("$featureKind=$(Get-LobbyLabel 'roles:job.tarot' $english)/$($toggle[$tarot])")
            } elseif ($stage -clike 'Gambler-*') {
                Assert-LobbyView $stage @("$featureKind=$(Get-LobbyLabel 'roles:style.gambler' $english)/$($toggle[$gambler])")
            } elseif ($stage -clike 'CageHunger-*' -or $stage -clike 'MoveEmptyCage-*') {
                Assert-CommonView $stage $cageHunger $moveCage
            } elseif ($stage -clike 'RandomPhone-*') {
                Assert-TaskView $stage $phone
            } elseif ($stage -cmatch '^(PoisonAlarm|FastPoison|CageCheck)-') {
                Assert-LobbyView $stage @("$toggleKind=$(Get-LobbyLabel 'host.cage-check' $english)/$($toggle[$timing])",
                    "Note=$(Get-LobbyLabel 'map.cage-check' $english) | $toggleKind=$(Get-LobbyLabel 'host.poison-alarm' $english)/$($toggle[$poison])")
                Assert-PoisonView $stage $poison $fast
            }
        }
        $challenge = $selection[0] -in '2','3'
        $required = @(
            'P\tratlab.qol\t房间与救援','N\t总人数\t12\t1','D\t已连入 2 人','P\tratlab.advanced\t职业与任务',
            "F\t$rolePage\t职业对抗\t$([int]$roles)","F\t$taskPage\t任务异化\t$([int]$tasks)",
            "P\t$ratsPage\t老鼠职业","F\t$ratsPage/job.magician\t魔术师\t0",
            "P\t$followPage\t再次敲锅","D\t$followNote","D\t$cloakNote",
            "D\t$roleNote","D\t$wispHint","D\t$wispNote","B\t毒饵警报\t$poison","D\t$poisonNote",
            "B\t快速下药\t$fast","D\t$fastNote","D\t$balanceNote",
            "D\t$tarotNote","D\t$gamblerNote","D\t$tricksterNote","D\t$puppetNote",
            "D\t$fighterHint",'N\t爆发与挣脱冷却（秒）\t45\t1','N\t冲刺免耗时长（秒）\t4\t1',"N\t挣脱所需按键（次）\t$presses\t1",
            "P\t$chefsPage\t厨师流派","D\t$chefDraw","F\t$chefsPage/style.scarecrow\t守望者\t1",
            'N\t机器厨师时长（秒）\t13\t1',"P\t$rolePage/page.common\t厨师通用","D\t$duelNote","D\t$exileNote","D\t$returnNote",
            "P\t$cooldownPage\t基础冷却","D\t$cooldownNote",
            "B\t$cageTitle\t$cageHunger","D\t$cageNote","B\t厨师可搬空笼\t$moveCage",
            "D\t$jumpNote","D\t$mealNote",
            'B\t鼠夹与受伤\t0',"D\t$trapNote","D\t$healNote","D\t$wardenNote","D\t$handoffNote","D\t$huntNote","F\t$chefsPage/style.cloak\t隐行者\t$bit",
            "F\t$taskPage/host.goals\t随机任务点\t$shuffle","F\t$taskPage/host.expanded-goals\t扩展任务池\t$pool",
            'B\t随机复活法阵\t1',"B\t随机电话号码\t$phone","D\t$phoneNote",
            "B\t开笼时机判定\t$timing","D\t$timingNote",
            'B\t任务锁定\t0',"D\t$lockNote","D\t$drawNote",
            "B\t扩展任务优先\t$priority","D\t$priorityNote","D\t$ovensNote","D\t$toiletsNote","D\t$heistNote","D\t$relightNote")
        if ($maps) { $required += 'P\tratlab.rooms\t地图与房间' }
        $records = @(Get-LobbyRows $rules)
        $tagged = $rules.Split([char]10)
        if ($records[0] -cne [regex]::Unescape('P\t\t')) { throw "Missing root $role-$stage" }
        $jobs = @($records -cmatch '^F\tratlab\.advanced/page\.rats/')
        $expectedJobs = @('trickster\t欺诈师\t1','fighter\t格斗家\t1','puppeteer\t傀儡师\t1','scout\t侦察员\t1',
            'glider\t飞鼠\t1','wildcard\t百变鼠\t1',"wisp\t幽影鼠\t$wisp",'medium\t通灵师\t1','shaman\t萨满\t1',
            'magician\t魔术师\t0',"tarot\t塔罗师\t$tarot") |
            ForEach-Object { [regex]::Unescape("F\t$ratsPage/job.$_") }
        if (($jobs -join '|') -cne ($expectedJobs -join '|')) { throw "Expected eleven rat jobs $role-$stage" }
        if (!$rules.Contains($chanceRows['odds-restored'])) { throw "Missing or incorrect draw chances $role-$stage" }
        $styles = @($records -cmatch '^F\tratlab\.advanced/page\.chefs/')
        $expectedStyles = @("listen\t回声者\t1","scarecrow\t守望者\t1","cloak\t隐行者\t$bit","shepherd\t牧羊人\t1",
            "hunter\t追猎者\t1","gunslinger\t枪手\t0","exile\t放逐者\t0","gambler\t赌徒\t$gambler") |
            ForEach-Object { [regex]::Unescape("F\t$chefsPage/style.$_") }
        if (($styles -join '|') -cne ($expectedStyles -join '|')) { throw "Expected eight chef styles $role-$stage" }
        # 67 synced parameters, 15 effective card percentages, one watch delay, player limit and skilled rat cap.
        if (@($records -cmatch '^N\t').Count -ne 85 -or $records -cnotcontains [regex]::Unescape('N\t技能鼠上限\t3\t1')) {
            throw "Wrong numeric settings inventory $role-$stage"
        }
        $parents = [Collections.Generic.Stack[string]]::new()
        $rootPages = @()
        $taskOrder = @()
        $numericKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $tuningSeen = 0
        $fighterKeys = @()
        $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $groups = @{ "$taskPage/host.goals"=@(); "$taskPage/host.expanded-goals"=@() }
        $inactive = @()
        $solo = @()
        $taskSummary = @()
        $scope = @()
        $summary = @()
        $originalSites = @()
        $disabledPool = @()
        $choices = @()
        $mapNotes = @()
        $mapTags = @()
        $previews = @()
        $paused = @()
        $restaurant = @()
        $bothOff = @()
        for ($index = 1; $index -lt $records.Count; $index++) {
            $row = $records[$index]
            if (!$row) { continue }
            if ($row -ceq 'E') {
                if (!$parents.Count) { throw "Unmatched page end $role-$stage" }
                $null = $parents.Pop()
                continue
            }
            $parent = if ($parents.Count) { $parents.Peek() } else { '' }
            if ($parent -ceq $taskPage -and $row -cmatch '^[FB]\t') { $taskOrder += $tagged[$index].Split('@')[-1].TrimEnd([char]13) }
            if ($parent -ceq 'ratlab.rooms' -and $row -cmatch '^[CD]\t') {
                $mapTags += $tagged[$index].Split('@')[-1].TrimEnd([char]13)
            }
            if ($row -cnotmatch '^(?:P\t[^\t]+\t[^\t]+|F\t[^\t]+\t[^\t]+\t[01]|D\t[^\t]*|B\t[^\t]+\t[01]|N\t[^\t]+\t-?\d+\t[1-9]\d*|C\t[^\t]+\t[^\t]+)$') {
                throw "Invalid lobby record $role-$stage"
            }
            if ($row -cmatch '^[PF]\t([^\t]+)\t') {
                $key = $Matches[1]
                if ($key.StartsWith("$taskPage/") -and !$groups.ContainsKey($key)) { throw "Unexpected task page $key" }
                $separator = $key.LastIndexOf('/')
                $owner = if ($separator -lt 0) { '' } else { $key.Substring(0,$separator) }
                if ($owner -cne $parent -or !$seen.Add($key)) { throw "Unexpected page parent or duplicate $key" }
                if ($parent -ceq 'ratlab.advanced') { $rootPages += $key }
                $parents.Push($key)
            } elseif (!$parent) {
                throw "Setting outside a module $role-$stage"
            } elseif ($row -cmatch '^N\t') {
                # Match numeric settings by stable key. Localized captions alone may be ambiguous.
                $id = $tagged[$index].Split('@')[-1].TrimEnd([char]13)
                if ($tuningRows.ContainsKey($id)) {
                    if ($parent -cne $tuningRows[$id][0] -or $row -cne $tuningRows[$id][1]) {
                        throw "Wrong tuning value, scale or page $role-$stage $id"
                    }
                    $tuningSeen++
                }
                if ($parent -ceq $fighterPage) { $fighterKeys += $id }
                if (!$numericKeys.Add($id) -or
                    ($id -ceq 'skill.scarecrow' -and $parent -cne "$chefsPage/style.scarecrow")) {
                    throw "Duplicate or misplaced numeric label $role-$stage $id"
                }
            } elseif ($row -cmatch '^C\t') {
                if (!$maps -or $parent -cne 'ratlab.rooms') { throw 'Choice outside map module.' }
                $choices += $row
            } elseif ($row -ceq "D`t$pausedNote") {
                $paused += $parent
            } elseif ($row -ceq "D`t$restaurantNote") {
                $restaurant += $parent
            } elseif ($row -ceq "D`t$bothOffNote") {
                $bothOff += $parent
            } elseif ($row -cin "D`t$priorityNote","D`t$drawNote","D`t$ovensNote","D`t$toiletsNote","D`t$heistNote","D`t$relightNote" -and $parent -cne "$taskPage/host.expanded-goals") {
                throw "Misplaced goal note $role-$stage"
            } elseif ($row -cin "D`t$wardenNote","D`t$handoffNote" -and $parent -cne "$chefsPage/style.scarecrow") {
                throw "Misplaced warden note $role-$stage"
            } elseif ($row -ceq "D`t$huntNote" -and $parent -cne "$chefsPage/style.hunter") {
                throw "Misplaced hunt note $role-$stage"
            } elseif ($row -ceq "D`t$roleNote" -and $parent -cne 'ratlab.advanced') {
                throw "Misplaced roles summary $role-$stage"
            } elseif ($row -cin "D`t$balanceCurrent","D`t$balanceAction" -or
                ($row -ceq "D`t$balanceNote" -and ($parent -cne 'ratlab.advanced' -or
                    $records[$index-1] -cne "P`tratlab.advanced`t职业与任务" -or
                    !$tagged[$index].TrimEnd([char]13).EndsWith("`t@skill.rebalance-scope")))) {
                throw "Misplaced balance scope $role-$stage"
            } elseif (($row -ceq "D`t$wispNote" -or $row -ceq "D`t$wispHint") -and $parent -cne $wispPage) {
                throw "Misplaced Wisp note $role-$stage"
            } elseif ($row -ceq "D`t$tricksterNote" -and $parent -cne $tricksterPage) {
                throw "Misplaced Trickster note $role-$stage"
            } elseif ($row -ceq "D`t$puppetNote" -and $parent -cne $puppetPage) {
                throw "Misplaced Puppeteer note $role-$stage"
            } elseif ($row -ceq "D`t$tarotNote" -and $parent -cne $tarotPage) {
                throw "Misplaced Tarot note $role-$stage"
            } elseif ($row -ceq "D`t$gamblerNote" -and $parent -cne $gamblerPage) {
                throw "Misplaced Gambler note $role-$stage"
            } elseif (($row -ceq "D`t$poisonNote" -or $row -cmatch '^B\t毒饵警报\t') -and $parent -cne $rolePage) {
                throw "Poison setting outside roles $role-$stage"
            } elseif ($row -ceq "D`t$fastNote" -and ($parent -cne $rolePage -or
                $records[$index-3] -cne "B`t毒饵警报`t$poison" -or $records[$index-2] -cne "D`t$poisonNote" -or
                $records[$index-1] -cne "B`t快速下药`t$fast" -or $records[$index+1] -cne 'E' -or
                !$tagged[$index-1].TrimEnd([char]13).EndsWith("`t@host.fast-poison") -or
                !$tagged[$index].TrimEnd([char]13).EndsWith("`t@map.fast-poison"))) {
                throw "Wrong quick poisoning value or page $role-$stage"
            } elseif ($row.StartsWith("B`t厨师可搬空笼`t",[StringComparison]::Ordinal)) {
                if ($parent -cne "$rolePage/page.common" -or $row -cne "B`t厨师可搬空笼`t$moveCage") {
                    throw "Wrong move cage or page $role-$stage"
                }
            } elseif ($row.StartsWith("B`t$cageTitle`t",[StringComparison]::Ordinal)) {
                if ($parent -cne "$rolePage/page.common" -or $row -cne "B`t$cageTitle`t$cageHunger" -or
                    $records[$index-1] -cne "N`t搬笼冷却（秒）`t60`t1" -or $records[$index+1] -cne "D`t$cageNote") {
                    throw "Wrong cage hunger or page $role-$stage"
                }
            } elseif ($row -ceq "D`t$cooldownNote" -and $parent -cne $cooldownPage) {
                throw "Misplaced cooldown note $role-$stage"
            } elseif ($row -ceq "D`t$fighterHint" -and $parent -cne $fighterPage) {
                throw "Misplaced fighter note $role-$stage"
            } elseif ($row -ceq "D`t$duelNote" -and $parent -cne "$chefsPage/style.gunslinger") {
                throw "Misplaced gunslinger note $role-$stage"
            } elseif ($row -ceq "D`t$chefDraw" -and ($parent -cne $chefsPage -or
                $records[$index-1] -cne "P`t$chefsPage`t厨师流派" -or
                !$tagged[$index].TrimEnd([char]13).EndsWith("`t@chef.draw"))) {
                throw "Misplaced chef draw note $role-$stage"
            } elseif ($row -cin "D`t$jumpNote","D`t$mealNote" -and $parent -cne "$chefsPage/style.shepherd") {
                throw "Misplaced shepherd note $role-$stage"
            } elseif ($row -cin "D`t$exileNote","D`t$returnNote" -and $parent -cne "$chefsPage/style.exile") {
                throw "Misplaced exiler note $role-$stage"
            } elseif ($parent -ceq 'ratlab.rooms' -and $row -cmatch '^D\t') {
                $mapNotes += $row.Substring(2)
            } elseif ($row -cmatch '^D\t(按当前人数，抽到职业 1 只，普通鼠 0 只。|职业对抗已关，开局不抽鼠职。)$') {
                if (($Matches[1].StartsWith('按当前人数')) -ne $roles) { throw "Wrong preview state $stage" }
                $previews += $parent
            } elseif ($row -cmatch '^D\t任务异化已关。可先设置，开启后生效。$') {
                $inactive += $parent
            } elseif ($row -ceq "D`t$tasksSolo") {
                $solo += $parent
            } elseif ($row -ceq "D`t$taskHome") {
                $taskSummary += $parent
            } elseif ($tagged[$index] -cmatch '^D\t[^\t]*\t@map\.sites,([^\r]+)\r?$') {
                if ($Matches[1] -cne $planCount) { throw "Wrong layout count $role-$stage" }
                $scope += $parent
            } elseif ($row -cmatch '^D\t任务保持原位。重新开启随机任务点后沿用预设。$') {
                $originalSites += $parent
            } elseif ($row -cmatch '^D\t扩展任务池已关。下局沿用原版任务，保留你的选择。$') {
                $disabledPool += $parent
            } elseif ($row -cmatch '^D\t已选 (\d+)/(\d+) 项。') {
                if ($Matches[1] -cne [string]($ovens + $toilets + $heist + $relight) -or $Matches[2] -cne '4') { throw "Wrong pool count $role-$stage" }
                $summary += $parent
            } elseif (($row -cmatch '^B\t鼠夹与受伤\t' -or $row -ceq "D`t$trapNote" -or $row -ceq "D`t$healNote") -and $parent -cne $rolePage) {
                throw 'Trap and injury setting outside roles.'
            } elseif ($row -ceq "D`t$phoneNote" -and ($parent -cne $taskPage -or $records[$index-1] -cne "B`t随机电话号码`t$phone")) {
                throw "Misplaced phone note $role-$stage"
            } elseif ($row -ceq "D`t$lockNote" -and ($parent -cne $taskPage -or
                $records[$index-1] -cne "B`t任务锁定`t0" -or !$tagged[$index].TrimEnd([char]13).EndsWith("`t@map.lock-trigger"))) {
                throw "Misplaced goal lock note $role-$stage"
            } elseif ($row -ceq "D`t$timingNote" -and ($parent -cne $rolePage -or
                $records[$index-2] -cne "D`t$healNote" -or $records[$index-1] -cne "B`t开笼时机判定`t$timing")) {
                throw "Misplaced cage timing note $role-$stage"
            } elseif ($row -cmatch '^B\t毒饵警报\t' -and
                ($records[$index-1] -cne "D`t$timingNote" -or $row -cne "B`t毒饵警报`t$poison")) {
                throw "Wrong poison alarm after cage timing $role-$stage"
            } elseif ($row -cmatch '^B\t(随机复活法阵|随机电话号码|任务锁定)\t' -and $parent -cne $taskPage) {
                throw 'Task setting outside task page.'
            } elseif ($parent -ceq $taskPage -and $row -cmatch '^B\t' -and $row -cnotmatch '^B\t(随机复活法阵|随机电话号码|任务锁定)\t') {
                throw "Extra toggle on task page $role-$stage"
            } elseif ($groups.ContainsKey($parent) -and $row -cmatch '^B\t([^\t]+)\t([01])$') {
                $groups[$parent] += "$($Matches[1])=$($Matches[2])"
            } elseif ($row -ceq "D`t$followNote" -and $parent -cne $followPage) {
                throw 'Second strike description outside its details page.'
            } elseif ($row -ceq "D`t$cloakNote" -and $parent -cne "$chefsPage/style.cloak") {
                throw 'Cloak description outside its details page.'
            }
        }
        if ($parents.Count) { throw "Unclosed settings page $role-$stage" }
        if (($taskOrder -join '|') -cne 'host.expanded-goals|host.goals|host.ritual|host.random-phone|host.lock') {
            throw "Wrong task variants order $role-$stage"
        }
        if (($rootPages -join '|') -cne "$rolePage|$ratsPage|$chefsPage|$taskPage") {
            throw "Wrong roles and tasks navigation $role-$stage"
        }
        if (($fighterKeys -join '|') -cne 'skill.fighter-cd|skill.stamina|skill.escape') { throw "Wrong fighter settings $role-$stage" }
        $offPages = if ($tasks) { '' } else { "$taskPage/host.expanded-goals|$taskPage/host.goals" }
        if (!$tasks -and !$challenge) { $offPages = "$taskPage|$offPages" }
        $tasksOnly = !$challenge -and $tasks -and !$roles
        $soloPages = if ($tasksOnly) { "$taskPage|ratlab.advanced" } else { '' }
        $summaryPage = if ($tasksOnly) { '' } else { 'ratlab.advanced' }
        if (($inactive -join '|') -cne $offPages -or ($solo -join '|') -cne $soloPages -or
            ($taskSummary -join '|') -cne $summaryPage) {
            throw "Wrong task availability $role-$stage"
        }
        $previewPages = "$rolePage|$ratsPage"
        $off = !$challenge -and !$roles -and !$tasks
        $noticeKey = if ($challenge) { 'home.challenge' } elseif ($off) { 'home.both-off' } else { 'home.notice' }
        $rootIndex = [array]::IndexOf($records,"P`tratlab.advanced`t职业与任务")
        if ($rootIndex -lt 0 -or !$tagged[$rootIndex+2].TrimEnd([char]13).EndsWith("`t@$noticeKey") -or
            !$records[$rootIndex+3].StartsWith("F`t$rolePage`t") -or
            ($bothOff -join '|') -cne $(if ($off) { 'ratlab.advanced' } else { '' })) {
            throw "Wrong root notice position or count $role-$stage"
        }
        if ($challenge) {
            if (($paused -join '|') -cne "ratlab.advanced|$previewPages|$taskPage" -or $restaurant.Count -or $previews.Count) {
                throw "Missing or stale challenge preview $role-$stage"
            }
        } elseif (($restaurant -join '|') -cne $(if ($off) { '' } else { 'ratlab.advanced' }) -or
            ($previews -join '|') -cne $previewPages -or $paused.Count) {
            throw "Wrong restaurant preview $role-$stage"
        }
        if (($scope -join '|') -cne $(if ($tasks -and $shuffle) { "$taskPage/host.goals|$taskPage" } else { '' }) -or
            ($summary -join '|') -cne $(if ($tasks -and $pool) { "$taskPage/host.expanded-goals|$taskPage" } else { '' })) {
            throw "Incorrect active task counts $role-$stage"
        }
        if (($originalSites -join '|') -cne $(if ($tasks -and !$shuffle) { "$taskPage/host.goals|$taskPage" } else { '' }) -or
            ($disabledPool -join '|') -cne $(if ($tasks -and !$pool) { "$taskPage/host.expanded-goals|$taskPage" } else { '' })) {
            throw "Incorrect inactive task hints $role-$stage"
        }
        if (($groups["$taskPage/host.goals"] -join '|') -cne '警报器和接线盒=1|咖啡机、电视、酒瓶和微波炉=1|保险箱和密码纸=1' -or
            ($groups["$taskPage/host.expanded-goals"] -join '|') -cne "扩展任务优先=$priority|两台微波炉同时运转=$ovens|堵住男女厕马桶=$toilets|偷走戒指和预订牌=$heist|回头点灯=$relight") {
            throw 'Wrong task feature group or changed child setting.'
        }
        if ($maps) {
            $type = [int]::Parse($selection[0])
            $tags = @(Get-MapTags $selection $screenIndex)
            if (($mapTags -join ',') -cne ($tags -join ',')) { throw "Wrong layout labels $role-$stage" }
            $expected = @()
            $notes = @()
            foreach ($tag in $tags) {
                $key,$value = $tag.Split('|')
                if ($value) { $expected += "C\t$(Get-LobbyLabel $key)\t$(Get-LobbyLabel $value)" }
                else { $notes += Get-LobbyLabel $key }
            }
            if (($mapNotes -join '|') -cne ($notes -join '|')) { throw "Wrong layout hints $role-$stage" }
            if (($choices -join '|') -cne [regex]::Unescape($expected -join '|')) { throw "Wrong named map choices $role-$stage" }
            $hints = $mapNotes -join ' '
            $objectives = if ($type -eq 2) { '2–4 人，真人单厨。敲响服务铃，让水槽溢水。' } else { '2–4 人，真人单厨。敲响服务铃，触发警报器。' }
            if ($challenge -and ($hints.Contains('职业对抗') -or $hints.Contains('任务异化') -or
                $hints.Contains('隔断') -or $hints.Contains('2–16') -or @($mapNotes -ceq $challengeNote).Count -ne 1 -or
                $mapNotes[0] -cne $challengeNote -or $mapNotes[-1] -cne $objectives)) {
                throw "Wrong role/task map compatibility hint $role-$stage"
            }
            if ($selection -ceq '2004') {
                if (!$hints.Contains('BepInEx/config/RatLab/Layouts/') -or !$hints.Contains('Practice.room') -or
                    !$hints.Contains('房主') -or !$hints.Contains('开局') -or !$hints.Contains('共享') -or !$hints.Contains('客机') -or
                    $hints -cnotmatch '(不用|无需)复制') { throw "Incomplete host drawing instructions $role-$stage" }
            } elseif ($hints.Contains('Practice.room') -or $hints.Contains('BepInEx/config/')) {
                throw "Stale host drawing instructions $role-$stage"
            }
        }
        # Match -ceq's case-sensitive invariant comparison, counting each row just once.
        $countByRow = [Collections.Generic.Dictionary[string,int]]::new([StringComparer]::InvariantCulture)
        foreach ($entry in $records) { $countByRow[$entry] = 1 + $countByRow[$entry] }
        foreach ($record in $required) {
            $value = [regex]::Unescape($record)
            if ($countByRow[$value] -ne 1) { throw "Missing or duplicate rule $role-$stage $value" }
        }
        if ($tuningSeen -ne $tuningRows.Count) { throw "Missing tuning settings $role-$stage" }
        $normalized = $rules -creplace '(?m)^(F\tratlab\.advanced/page\.chefs/style\.cloak\t隐行者\t)[01](?=\t@)','${1}0'
        # Normalize only the validated switches and the single fighter increment.
        $stable = (($records -cnotmatch '^(D|C)\t') -join '|') -creplace
            '((?:host\.enabled\t职业对抗|host\.tasks\t任务异化|host\.goals\t随机任务点|host\.expanded-goals\t扩展任务池|style\.cloak\t隐行者|job\.wisp\t幽影鼠|job\.tarot\t塔罗师|style\.gambler\t赌徒|B\t(?:毒饵警报|快速下药|厨师可搬空笼|笼内饥饿加速|随机电话号码|开笼时机判定|扩展任务优先|两台微波炉同时运转|堵住男女厕马桶|偷走戒指和预订牌|回头点灯))\t)[01](?=\||$)', '${1}0'
        if ($stage -ceq 'FighterTugs-increased') {
            $stable = $stable.Replace("N`t挣脱所需按键（次）`t12`t1","N`t挣脱所需按键（次）`t10`t1")
        }
        if ($stage -ceq 'before') { $original[$role] = $normalized; $config = $stable }
        elseif ($stable -cne $config) { throw "Unrelated settings changed $role-$stage" }
        elseif (($stage -ceq 'on' -or $stage -clike '*restored' -or $stage -ceq 'combined') -and $normalized -cne $original[$role]) {
            throw "Another setting changed or was not restored $role-$stage"
        }
    }
    if ($maps) {
        foreach ($state in $states.Keys) {
            $count = if ($state -ceq 'neither') { $allMaps.Count } else { $checks.Count }
            if ($state -ceq 'combined') { $count += $dividerSteps.Count + $browserPlan.Count }
            if ($digests["$role-choice-$state-$count"] -cne $digests["$role-$state"]) {
                throw "Map changes not fully undone $role-$state"
            }
        }
    }
    # The reset and its two undo clicks must reproduce the already verified raw snapshots exactly.
    $resetRecords = @($lines -cmatch ' reset stage=')
    if ($resetRecords.Count -ne 3) { throw "Wrong reset record count $role" }
    $stepIndex = 0
    foreach ($step in @('reset-both','before',$true,$true,2),@('reset-tasks','tasks-only',$false,$true,1),
        @('reset-neither','neither',$false,$false,1)) {
        $name,$originalStage,$activeRoles,$activeTasks,$count = $step
        if ($role -ceq 'one') { $count = 0 }
        $saved = $digests["$role-$originalStage"]
        $suffix = " reset stage=$name roles=$activeRoles tasks=$activeTasks writes=$count readonly=$($role -ceq 'one') sha256=$saved"
        if (!$resetRecords[$stepIndex++].EndsWith($suffix,[StringComparison]::Ordinal)) { throw "Wrong reset state $role-$name" }
        $null = Get-LobbyRecord " OK isolated root reset $name$"
        $null = Get-LobbyRecord " OK matching root reset $name$"
        Assert-RootMode $name $activeRoles $activeTasks
    }
    $null = Get-LobbyRecord ' OK room capacity and rescue live in one page$'
    $null = Get-LobbyRecord ' OK advanced enable and role settings$'
    $null = Get-LobbyRecord ' OK disabled magician opens without enabling$'
    $null = Get-LobbyRecord ' OK fighter three settings and ten presses$'
    $null = Get-LobbyRecord ' OK fighter presses restored$'
    $null = Get-LobbyRecord ' OK chef utilities separate from styles$'
    $null = Get-LobbyRecord ' OK left details never toggle or write$'
    $null = Get-LobbyRecord ' OK nested back returns to each parent$'
    $null = Get-LobbyRecord ' OK rats magician off$'
    $null = Get-LobbyRecord ' OK traps on role page only$'
    $null = Get-LobbyRecord ' OK chef skills scarecrow 13$'
    $null = Get-LobbyRecord ' OK eight chef styles and cloak off$'
    $null = Get-LobbyRecord ' OK chef cloak on$'
    $null = Get-LobbyRecord ' OK chef cloak restored$'
    $null = Get-LobbyRecord ' OK f8 closed and note restored$'
    $null = Get-LobbyRecord ' OK wall shows Use prompt$'
    $null = Get-LobbyRecord ' OK wall Use opened correct panel$'
    $null = Get-LobbyRecord ' OK lobby state released$'
    $null = Get-LobbyRecord ' OK profile still isolated$'
    $checkCount = @($lines -cmatch "\[Lobby17\] $role OK ").Count
    $null = Get-LobbyRecord " PASS checks=$checkCount token=$Token$"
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
        $null = Get-LobbyRecord ' OK guest collapse restores original pause controls$'
        $null = Get-LobbyRecord ' OK guest expanded read-only rules unchanged$'
        $null = Get-LobbyRecord ' OK ordinary pause restored$'
        $null = Get-LobbyRecord ' OK guest close restored pause layout$'
        $null = Get-LobbyRecord ' OK guest controls navigation only$'
        $null = Get-LobbyRecord ' OK guest config unchanged writes=0$'
        $before = [IO.File]::ReadAllText("$dir/$Token-one-config-before.txt")
        $after = [IO.File]::ReadAllText("$dir/$Token-one-config-after.txt")
        if ($mode -ceq 'missing' -and $before.Length) { throw 'Unexpected guest config in Missing.' }
        if ($before -cne $after -or ($maps -and $before -cnotmatch 'ratlab\.rooms\.cfg:') -or ($mode -cne 'missing' -and
            ($before -cnotmatch 'ratlab\.advanced\.cfg:' -or $before -cnotmatch 'ratlab\.qol\.cfg:'))) { throw 'Guest config changed.' }
        $hash = Get-LobbyDigest ($utf8.GetBytes($before))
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
Write-Host "Validated both Lobby17 logs token=$Token mode=$mode peakBytes=$peakBytes remainingBytes=$(16384 - $peakBytes) stage=$peakStage"
