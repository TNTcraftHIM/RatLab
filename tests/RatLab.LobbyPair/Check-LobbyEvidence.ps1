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
. "$PSScriptRoot/../RatLab.LocalPair/Wire.ps1"
Assert-RatLabVersion $PluginVersion
$mode = (Get-Content -LiteralPath "$dir/$Token-permit" -Raw).Trim()
if ($mode -cnotin 'both','missing','maps') { throw 'Unexpected lobby scenario.' }
$maps = $mode -ceq 'maps'
$full = "ratlab.advanced=$PluginVersion|ratlab.api=$PluginVersion|ratlab.config=$PluginVersion|ratlab.qol=$PluginVersion"
if ($maps) { $full = $full.Replace('ratlab.qol=',"ratlab.maploader=$PluginVersion|ratlab.qol=") + "|ratlab.rooms=$PluginVersion" }
$guest = if ($mode -ceq 'missing') { "ratlab.api=$PluginVersion|ratlab.config=$PluginVersion" } else { $full }
$reported = $guest.Split('|')
$compactModules = @(foreach ($item in $full.Split('|')) {
    if ($reported -ccontains "ratlab.api=$PluginVersion" -and $reported -ccontains $item) { $item.Split('=')[0] }
})
$expandedNotes = [hashtable]::new([StringComparer]::Ordinal)
$utf8 = [Text.UTF8Encoding]::new($false,$true)
$status = if ($mode -ceq 'missing') { 'missing' } else { 'match' }

# Dynamic role helpers so porting Puppeteer, Medium or Gunslinger onto Role API stays compatible.
function Test-RolePorted([string]$Name) { return $catalog.ContainsKey("$Name`:$Name") }
function Get-RolePath([string]$Name, [bool]$Rat) {
    $tab = if ($Rat) { 'ratlab.advanced/rats' } else { 'ratlab.advanced/chef' }
    if (Test-RolePorted $Name) { return "$tab/$Name" }
    return "$tab/$(if ($Rat) {'job.'} else {'style.'})$Name"
}
function Get-RoleTitleTag([string]$Name, [bool]$Rat) {
    if (Test-RolePorted $Name) { return "$Name`:$Name" }
    return "roles:$(if ($Rat) {'job.'} else {'style.'})$Name"
}
function Get-RoleWriteKey([string]$Name, [string]$PortedKey, [string]$LegacySection, [string]$LegacyKey) {
    if (Test-RolePorted $Name) { return "ratlab.advanced/$Name/$PortedKey" }
    return "ratlab.advanced/$LegacySection/$LegacyKey"
}
function Get-RoleStepTag([string]$Name, [string]$PortedKey, [string]$LegacyKey) {
    if (Test-RolePorted $Name) { return "$Name`:$Name.$PortedKey" }
    if ($LegacyKey.Contains('.')) { return $LegacyKey }
    return "skill.$LegacyKey"
}

$matchTab = 'ratlab.advanced/match'
$rolePage = "$matchTab/host.enabled"
$taskMaster = "$matchTab/host.tasks"
$ratsPage = 'ratlab.advanced/rats'
$chefsPage = 'ratlab.advanced/chef'
$tasksTab = 'ratlab.advanced/tasks'
$commonPage = "$chefsPage/page.common"
$cooldownPage = "$commonPage/page.cooldowns"

$fighterPage = Get-RolePath 'fighter' $true
$tricksterPage = Get-RolePath 'trickster' $true
$puppetPage = Get-RolePath 'puppeteer' $true
$scoutPage = Get-RolePath 'scout' $true
$gliderPage = Get-RolePath 'glider' $true
$wildcardPage = Get-RolePath 'wildcard' $true
$wispPage = Get-RolePath 'wisp' $true
$mediumPage = Get-RolePath 'medium' $true
$shamanPage = Get-RolePath 'shaman' $true
$magicianPage = Get-RolePath 'magician' $true
$tarotPage = Get-RolePath 'tarot' $true

$listenPage = Get-RolePath 'listen' $false
$wardenPage = Get-RolePath 'scarecrow' $false
$cloakPage = Get-RolePath 'cloak' $false
$shepherdPage = Get-RolePath 'shepherd' $false
$hunterPage = Get-RolePath 'hunter' $false
$gunslingerPage = Get-RolePath 'gunslinger' $false
$exilePage = Get-RolePath 'exile' $false
$gamblerPage = Get-RolePath 'gambler' $false

$stages = @('before','on','restored','FighterTugs-increased','FighterTugs-restored')
$writes = @(Get-RoleWriteKey 'cloak' 'Enabled' 'Chef' 'Cloak') * 2
$writes += @(Get-RoleWriteKey 'fighter' 'escape' 'Skills' 'FighterTugs') * 2
$switches = 'CageCheck','CageHunger','PoisonTraps','PoisonAlarm','FastPoison','MoveEmptyCage',
    'Wisp','Tarot','Gambler',
    'ExpandedGoals','GoalPriority','GoalOvens','GoalToilets','GoalHeist','GoalRelight','ShuffleGoals','RandomPhone'
foreach ($key in $switches) {
    $stages += "$key-changed","$key-restored"
    $writeKey = switch ($key) {
        'Wisp' { Get-RoleWriteKey 'wisp' 'Enabled' 'Rats' 'Wisp' }
        'Tarot' { Get-RoleWriteKey 'tarot' 'Enabled' 'Rats' 'Tarot' }
        'Gambler' { Get-RoleWriteKey 'gambler' 'Enabled' 'Chef' 'Gambler' }
        default { "ratlab.advanced/Match/$key" }
    }
    $writes += @($writeKey) * 2
}

$cardGroups = [ordered]@{
    rare = 'hierophant','world','death','angel','fool'
    food = 'sun','moon','wheelup','wheeldown','lovers'
    move = 'hangedman','magician','star','devil','tower'
}
$defaultTickets = @(2,2,2,2,4, 6,6,12,10,12, 8,16,12,3,3)
$tickets = @{
    'odds-restored' = $defaultTickets
    'odds-zero'     = @(2,2,0,2,4, 6,6,13,10,12, 8,17,12,3,3)
    'odds-pair'     = @(2,2,0,3,4, 6,6,12,10,12, 8,17,12,3,3)
    'odds-release'  = @(2,2,2,3,4, 6,6,12,10,12, 8,15,12,3,3)
}
$chanceRows = @{}
foreach ($sample in $tickets.Keys) {
    $free = if ($sample -cin 'odds-pair','odds-release') { 97 } else { 100 }
    $n = 0
    $rows = @("D`t$(Get-LobbyLabel 'odds.help')`t@odds.help")
    foreach ($group in $cardGroups.Keys) {
        $key = "page.odds-$group"
        $rows += "P`t$tarotPage/$key`t$(Get-LobbyLabel $key)`t@$key","D`t$(Get-LobbyLabel "odds.free,$free")`t@odds.free,$free"
        foreach ($card in $cardGroups[$group]) {
            $tag = "tarot:$card.name"
            $current = $tickets[$sample][$n]
            $fixed = ($card -ceq 'death' -and $sample -cin 'odds-zero','odds-pair') -or
                ($card -ceq 'angel' -and $sample -cin 'odds-pair','odds-release')
            $initial = if ($fixed) { $defaultTickets[$n] } else { $current }
            $n++
            $rows += "N`t$(Get-LobbyLabel $tag)`t$current`t1`td=$initial`t@$tag"
        }
        $rows += 'E'
    }
    $chanceRows[$sample] = ($rows + '') -join "`n"
}

$retiredBalanceTags = 'skill.rebalance','skill.rebalance-scope','skill.rebalance-current'
$retiredBalanceTexts = @(foreach ($k in $retiredBalanceTags) { Get-LobbyLabel $k; Get-LobbyLabel $k $true })

$fighterNote = Get-LobbyLabel 'fighter:fighter.note'
$scoutNote = Get-LobbyLabel 'scout:scout.note'
$wildcardNote = Get-LobbyLabel 'wildcard:wildcard.note'
$wispNote = Get-LobbyLabel 'wisp:wisp.note'
$shamanNote = Get-LobbyLabel 'shaman:shaman.note'
$tarotNote = Get-LobbyLabel 'tarot:tarot.note'
$puppetNote = Get-LobbyLabel $(if (Test-RolePorted 'puppeteer') { 'puppeteer:puppeteer.note' } else { 'job.puppeteer' })
$mediumNote = Get-LobbyLabel $(if (Test-RolePorted 'medium') { 'medium:medium.note' } else { 'job.medium' })
$listenNote = Get-LobbyLabel 'listen:listen.note'
$wardenNote = Get-LobbyLabel 'scarecrow:scarecrow.note'
$cloakNote = Get-LobbyLabel 'cloak:cloak.note'
$shepherdNote = Get-LobbyLabel 'shepherd:shepherd.note'
$hunterNote = Get-LobbyLabel 'hunter:hunter.note'
$exileNote = Get-LobbyLabel 'exile:exile.note'
$gamblerNote = Get-LobbyLabel 'gambler:gambler.note'
$duelNote = Get-LobbyLabel $(if (Test-RolePorted 'gunslinger') { 'gunslinger:gunslinger.note' } else { 'chef.gunslinger,10,3,3' })

# Expected numeric tuning entries: tag -> @(parentPage, "N\tTitle\tValue\tScale\td=Initial")
$tuningRows = @{}
function Add-Tuning([string]$Page, [string]$Tag, [int]$Value, [int]$Scale, [int]$Initial) {
    $tuningRows.Add($Tag, @($Page, "N`t$(Get-LobbyLabel $Tag)`t$Value`t$Scale`td=$Initial"))
}
Add-Tuning $tricksterPage 'trickster:trickster.cooldown' 30 1 30
Add-Tuning $tricksterPage 'trickster:trickster.boost' 3 1 3
Add-Tuning $tricksterPage 'trickster:trickster.decoy' 30 10 30
Add-Tuning $tricksterPage 'trickster:trickster.acceleration' 35 1 35
Add-Tuning $fighterPage 'fighter:fighter.cooldown' 45 1 45
Add-Tuning $fighterPage 'fighter:fighter.stamina' 4 1 4
Add-Tuning $fighterPage 'fighter:fighter.stun' 10 10 10
Add-Tuning $puppetPage (Get-RoleStepTag 'puppeteer' 'cost' 'mask-cost') 5 1 5
Add-Tuning $puppetPage (Get-RoleStepTag 'puppeteer' 'drain' 'mask-drain') 10 10 10
Add-Tuning $puppetPage (Get-RoleStepTag 'puppeteer' 'cooldown' 'puppet-cd') 20 1 20
Add-Tuning $scoutPage 'scout:scout.reserve' 4 1 4
Add-Tuning $scoutPage 'scout:scout.rest' 6 1 6
Add-Tuning $scoutPage 'scout:scout.refill' 6 1 6
Add-Tuning $gliderPage 'glider:glider.glide-cost' 18 1 18
Add-Tuning $gliderPage 'glider:glider.glide-drop' 6 10 6
Add-Tuning $gliderPage 'glider:glider.glide-speed' 25 1 25
Add-Tuning $gliderPage 'glider:glider.glide-sprint' 45 1 45
Add-Tuning $gliderPage 'glider:glider.kick-cost' 25 1 25
Add-Tuning $wildcardPage 'wildcard:wildcard.rotation' 30 1 30
Add-Tuning $wispPage 'wisp:wisp.opacity' 10 1 10
Add-Tuning $mediumPage (Get-RoleStepTag 'medium' 'reserve' 'spirit') 16 1 16
Add-Tuning $mediumPage (Get-RoleStepTag 'medium' 'rest' 'spirit-rest') 0 1 0
Add-Tuning $mediumPage (Get-RoleStepTag 'medium' 'refill' 'spirit-refill') 3 1 3
Add-Tuning $shamanPage 'shaman:shaman.cooldown' 90 1 90
Add-Tuning $magicianPage 'magician:magician.cooldown' 20 1 20
Add-Tuning $magicianPage 'magician:magician.cost' 15 1 15
Add-Tuning $tarotPage 'tarot:tarot.cooldown' 30 1 30

Add-Tuning $commonPage 'skill.breath' 5 1 5
Add-Tuning $commonPage 'skill.breath-cd' 20 1 20
Add-Tuning $commonPage 'skill.cage-cd' 60 1 60
Add-Tuning $cooldownPage 'skill.chef-cd' 30 1 30
Add-Tuning $cooldownPage 'skill.chef-mid-cd' 26 1 26
Add-Tuning $cooldownPage 'skill.chef-large-cd' 22 1 22

Add-Tuning $listenPage 'listen:listen.warning' 5 10 5
Add-Tuning $listenPage 'listen:listen.scan' 25 10 25
Add-Tuning $listenPage 'listen:listen.marker' 15 10 15
Add-Tuning $listenPage 'listen:listen.follow-window' 6 1 6
Add-Tuning $listenPage 'listen:listen.cast' 4 10 4
Add-Tuning $listenPage 'listen:listen.root' 12 10 12
Add-Tuning $listenPage 'listen:listen.extra-cd' 5 1 5
Add-Tuning $wardenPage 'scarecrow:scarecrow.duration' 13 1 15
Add-Tuning $wardenPage 'scarecrow:scarecrow.patrol-speed' 16 10 16
Add-Tuning $wardenPage 'scarecrow:scarecrow.patrol-chase' 28 10 28
Add-Tuning $wardenPage 'scarecrow:scarecrow.watch' 6 10 6
Add-Tuning $wardenPage 'scarecrow:scarecrow.recall-windup' 8 10 8
Add-Tuning $cloakPage 'cloak:cloak.cooldown' 8 1 8
Add-Tuning $cloakPage 'cloak:cloak.enter' 15 10 15
Add-Tuning $cloakPage 'cloak:cloak.exit' 15 10 15
Add-Tuning $cloakPage 'cloak:cloak.slow' 65 1 65
Add-Tuning $cloakPage 'cloak:cloak.speed' 30 1 30
Add-Tuning $shepherdPage 'shepherd:shepherd.swap' 30 10 30
Add-Tuning $shepherdPage 'shepherd:shepherd.food' 10 1 10
Add-Tuning $shepherdPage 'shepherd:shepherd.boost' 25 1 25
Add-Tuning $hunterPage 'hunter:hunter.time' 20 1 20
Add-Tuning $hunterPage 'hunter:hunter.speed' 25 1 25
Add-Tuning $hunterPage 'hunter:hunter.pressure' 15 1 15
Add-Tuning $hunterPage 'hunter:hunter.interval' 30 10 30
Add-Tuning $hunterPage 'hunter:hunter.marker' 15 10 15
Add-Tuning $gunslingerPage (Get-RoleStepTag 'gunslinger' 'time' 'duel-time') 10 1 10
Add-Tuning $gunslingerPage (Get-RoleStepTag 'gunslinger' 'shots' 'duel-shots') 3 1 3
Add-Tuning $gunslingerPage (Get-RoleStepTag 'gunslinger' 'stun' 'duel-stun') 30 10 15
Add-Tuning $gunslingerPage (Get-RoleStepTag 'gunslinger' 'recall-cd' 'gun-recall-cd') 90 1 90
Add-Tuning $exilePage 'exile:exile.time' 30 1 30
Add-Tuning $exilePage 'exile:exile.cost' 20 1 20
Add-Tuning $exilePage 'exile:exile.ring' 20 10 20
Add-Tuning $exilePage 'exile:exile.stay' 5 10 5
Add-Tuning $gamblerPage 'gambler:gambler.cooldown' 30 1 30
Add-Tuning $gamblerPage 'gambler:gambler.range' 6 1 6
Add-Tuning $gamblerPage 'gambler:gambler.time' 6 1 6

if ((Get-LobbyLabel 'host.fast-poison') -cne '快速下药' -or (Get-LobbyLabel 'host.fast-poison' $true) -cne 'Quick poisoning') {
    throw 'Wrong quick poisoning title.'
}
$pausedNote = Get-LobbyLabel 'home.challenge'
$challengeNote = '短局固定两项任务，不分职业。切回餐厅后沿用原设置。'
$states = [ordered]@{'tasks-only'='01';'neither'='00';'roles-only'='10';'combined'='11'}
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
    $expected = @("Tab=$(Get-LobbyBoardText 'api:tab.maps' ($role -ceq 'one'))")
    foreach ($tag in $Tags) {
        $key,$value = $tag.Split('|')
        $caption = Get-LobbyLabel $key $english
        if (!$value) { $expected += "Note=$caption"; continue }
        $label = Get-LobbyLabel $value $english
        if ($role -ceq 'host') {
            $options = $choiceKeys[$key]
            $index = [array]::IndexOf($options,$value)
            if ($index -lt 0) { throw "Unknown choice option $tag" }
            $expected += "Choice=$caption/$label/</>"
            if ($key -ceq 'rooms.map') {
                $page = if ($browser.ContainsKey($Name)) { $browser[$Name].Page } else { 0 }
                $expected += Get-MapButtons $page $index
            }
        } else { $expected += "ChoiceValue=$caption/$label" }
    }
    Assert-LobbyView $Name $expected
    $rows = @((($view -split ' active=\[',2)[1].TrimEnd(']') -csplit ' \| ') -cnotmatch '^(?:Foot|Status)=')
    if (($rows -join '|') -cne ($expected -join '|')) { throw "Wrong visible map order $role-$Name" }
}
$selections = @{}
$parentStage = @{}
foreach ($state in $states.Keys) {
    $stages += $state
    $writes += 'ratlab.advanced/Match/' + $(if ($state -in 'tasks-only','roles-only') {'Enabled'} else {'Tasks'})
    if ($state -ceq 'neither') {
        # Match tab 2-click sweep (6 reverse writes) + preset restore (4 Players + 3 harm + Enabled + Tasks = 9 writes)
        $writes += 'ratlab.advanced/Match/FastPoison','ratlab.advanced/Match/PoisonAlarm','ratlab.advanced/Match/Traps',
            'ratlab.advanced/Match/Tasks','ratlab.advanced/Match/Enabled','ratlab.qol/Room/Players'
        $writes += @('ratlab.qol/Room/Players') * 4
        $writes += 'ratlab.advanced/Match/Traps','ratlab.advanced/Match/PoisonAlarm','ratlab.advanced/Match/FastPoison',
            'ratlab.advanced/Match/Enabled','ratlab.advanced/Match/Tasks'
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
$stages += 'balance-guess','balance-row-reset','balance-entry-reset','balance-warden-default',
    'balance-fighter-default','balance-gunslinger-default','balance-restored'
$gamblerCdWrite = Get-RoleWriteKey 'gambler' 'cooldown' 'Skills' 'GambleCooldown'
$gamblerTimeWrite = Get-RoleWriteKey 'gambler' 'time' 'Skills' 'GambleSeconds'
$wardenDurWrite = Get-RoleWriteKey 'scarecrow' 'duration' 'Skills' 'Scarecrow'
$fighterEscWrite = Get-RoleWriteKey 'fighter' 'escape' 'Skills' 'FighterTugs'
$duelStunWrite = Get-RoleWriteKey 'gunslinger' 'stun' 'Skills' 'DuelStunTenths'
$writes += $gamblerCdWrite,$gamblerTimeWrite,$gamblerTimeWrite,$gamblerCdWrite,
    $wardenDurWrite,$wardenDurWrite,$wardenDurWrite,
    $fighterEscWrite,$fighterEscWrite,$duelStunWrite
$writes += @($duelStunWrite) * 15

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
    $owner = ''
    foreach ($raw in $Text.Split([char]10)) {
        $wire = $raw.TrimEnd([char]13)
        if (!$wire -or $wire -ceq 'E' -or $wire -ceq "P`t`t") { $wire; continue }
        $parts = $wire.Split([char]9)
        if ($parts[0] -ceq 'P' -and !$parts[1].Contains('/')) { $owner = $parts[1] }
        # Untitled Card rows carry no title and no tag.
        if ($parts[0] -ceq 'P' -and $parts.Count -eq 3 -and $parts[2] -ceq '') { $wire; continue }
        $cacheKey = "$owner|$wire"
        if (!$decoded.ContainsKey($cacheKey)) {
            $kind = $parts[0]
            $width = $rowWidths[$kind]
            if (!$width -or $parts.Count -lt $width + 1 -or !$parts[-1].StartsWith('@')) {
                throw "Missing lobby.4 label $role-$stage $wire"
            }
            $extras = @()
            for ($c = $width; $c -lt $parts.Count - 1; $c++) {
                $col = $parts[$c]
                if (($col.StartsWith('t=') -and $kind -cin 'P','F') -or
                    ($col.StartsWith('d=') -and $kind -cin 'F','B','N' -and $col.Substring(2) -cmatch '^-?\d+$') -or
                    ($col -ceq 'm=1' -and $kind -ceq 'C')) {
                    $extras += $col
                } else {
                    throw "Unknown lobby.4 column $role-$stage $wire"
                }
            }
            $tags = $parts[-1].Substring(1).Split('|')
            $column = if ($kind -cin 'F','P') { 2 } else { 1 }
            $allowApi = $kind -ceq 'P'
            if ($tags.Length -ne 1 + [int]($kind -ceq 'C') -or
                (!$allowApi -and ($tags -clike 'api:*')) -or
                (Get-LobbyLabel $tags[0] $false $owner -AllowApiPage:$allowApi) -cne $parts[$column] -or
                ($kind -ceq 'C' -and (Get-LobbyLabel $tags[1] $false $owner) -cne $parts[2])) {
                throw "Host label mismatch $role-$stage $wire"
            }
            $stripped = (@($parts[0..($width-1)]) + $extras) -join "`t"
            $decoded.Add($cacheKey,$stripped)
        }
        $decoded[$cacheKey]
    }
}
function Assert-LobbyView([string]$Name, [string[]]$Expected, [bool]$InEnglish = $english) {
    $line = Get-LobbyRecord " view=$Name active="
    if ($InEnglish -and $line -cmatch '[\u3400-\u9fff]') { throw "Untranslated row $role-$Name" }
    if ($role -ceq 'one' -and $line -cmatch '(?:Toggle|Step|Choice|Button|PaneReset)=|(?:Head|Item)=[^|\]]+/(?:On|Off|开启|关闭)(?= \||\]|$)') {
        throw "Editable guest row $Name"
    }
    foreach ($text in $Expected) {
        if (!$line.Contains($text)) { throw "Wrong display $role-$Name $text" }
    }
}
function Assert-NoRetiredBalance([string]$Name) {
    $line = Get-LobbyRecord " view=$Name active="
    foreach ($bad in $retiredBalanceTexts) {
        if ($line.Contains($bad)) { throw "Retired balance UI on $role-$Name" }
    }
}
function Assert-PlayersViews {
    $inEnglish = $role -ceq 'one'
    $self = ' · ' + (Get-LobbyApiText 'you' $inEnglish)
    $owner = 'host · ' + (Get-LobbyApiText 'host' $inEnglish)
    $peer = 'one'
    if ($inEnglish) { $peer += $self } else { $owner += $self }
    $same = Get-LobbyApiText 'match' $inEnglish
    $missing = Get-LobbyApiText 'missing' $inEnglish
    $summary = if ($mode -ceq 'missing') { $missing + ' ' + (Get-LobbyModuleName 'ratlab.advanced' $inEnglish) } else { $same }
    $footerStatus = (Get-LobbyApiText 'header' $inEnglish @(2,2)) + ' · ' + $(if ($mode -ceq 'missing') { "$missing 1" } else { $same })
    Assert-LobbyView match @("Tab=$(Get-LobbyBoardText 'api:tab.match' $inEnglish)","Status=$footerStatus") $english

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
        $paneName = if ($first) { $owner } else { $peer }
        $report = if ($first) { $full } else { $guest }
        $expectedSummary = if ($first) { $same } else { $summary }
        $peerMark = if ($mode -ceq 'missing') { '!' } else { '✓' }
        Assert-LobbyView "players-$person" @(
            "Tab=$(Get-LobbyBoardText 'api:tab.players' $inEnglish)",
            "Item=$owner/✓","Item=$peer/$peerMark","Pane=$paneName","Status=$footerStatus") $inEnglish
        $expectedNotes = @("Note=$expectedSummary") + @(foreach ($part in $full.Split('|')) {
            $caption = Get-LobbyModuleName ($part.Split('=')[0]) $inEnglish -Details
            $value = if ($report.Split('|') -ccontains $part) { $PluginVersion } else { $missing }
            "Note=$caption    $value"
        })
        $view = Get-LobbyRecord " view=players-$person active="
        $notes = @(($view -creplace '^.* active=\[|\]$','' -csplit ' \| ') -cmatch '^Note=')
        if (($notes -join '|') -cne ($expectedNotes -join '|')) { throw "Wrong module details $role-$person" }
    }
}
function Assert-MatchView([string]$Name, [bool]$RolesOn, [bool]$TasksOn, [int]$Timing = 1, [int]$Hunger = 1,
    [int]$Traps = 0, [int]$PoisonTraps = 1, [int]$Alarm = 0, [int]$Fast = 0, [int]$Players = 12, [bool]$Challenge = $false) {
    Assert-NoRetiredBalance $Name
    $inEnglish = $role -ceq 'one'
    $expected = @(
        "Tab=$(Get-LobbyBoardText 'api:tab.match' $inEnglish)",
        "$headKind=$(Get-LobbyLabel 'host.enabled' $english)/$($toggle[[int]$RolesOn])",
        "$headKind=$(Get-LobbyLabel 'host.tasks' $english)/$($toggle[[int]$TasksOn])",
        $(if ($role -ceq 'host') { "Step=$(Get-LobbyLabel 'room.limit')/-/$Players/+" } else { "Value=$(Get-LobbyLabel 'room.limit' $english)/$Players" }),
        "$toggleKind=$(Get-LobbyLabel 'host.cage-check' $english)/$($toggle[$Timing])",
        "$toggleKind=$(Get-LobbyLabel 'host.cage-hunger' $english)/$($toggle[$Hunger])",
        "$toggleKind=$(Get-LobbyLabel 'host.traps' $english)/$($toggle[$Traps])",
        "$toggleKind=$(Get-LobbyLabel 'host.poison-traps' $english)/$($toggle[$PoisonTraps])",
        "$toggleKind=$(Get-LobbyLabel 'host.poison-alarm' $english)/$($toggle[$Alarm])",
        "$toggleKind=$(Get-LobbyLabel 'host.fast-poison' $english)/$($toggle[$Fast])"
    )
    if ($PoisonTraps) {
        $psLabel = Get-LobbyLabel 'trap.poison-seconds' $english
        $expected += if ($role -ceq 'host') { "Step=$psLabel/-/45/+" } else { "Value=$psLabel/45" }
    }
    $previewKey = if ($Challenge) { 'home.challenge' } elseif ($RolesOn) { 'rats.draw,1,0' } else { 'rats.off' }
    $expected += "Note=$(Get-LobbyLabel $previewKey $english)"
    Assert-LobbyView $Name $expected
    $line = Get-LobbyRecord " view=$Name active="
    if (!$PoisonTraps -and $line.Contains((Get-LobbyLabel 'trap.poison-seconds' $english))) {
        throw "Poison timer still visible when PoisonTraps off $role-$Name"
    }
}
function Assert-TasksView([string]$Name, [int]$Pool = 1, [int]$Sites = 1, [int]$Ovens = 1, [int]$Toilets = 1,
    [int]$Heist = 1, [int]$Relight = 1, [int]$Priority = 0, [int]$Phone = 1, [bool]$InEnglish = $english) {
    $t = if ($role -ceq 'host' -or $Name -ceq 'tasks-zh') { '关闭','开启' } else { 'Off','On' }
    $tabEn = $role -ceq 'one' -and $Name -cne 'tasks-zh'
    $controls = @(
        "$headKind=$(Get-LobbyLabel 'host.expanded-goals' $InEnglish)/$($t[$Pool])",
        "$toggleKind=$(Get-LobbyLabel 'pool.ovens' $InEnglish)/$($t[$Ovens])",
        "$toggleKind=$(Get-LobbyLabel 'pool.toilets' $InEnglish)/$($t[$Toilets])",
        "$toggleKind=$(Get-LobbyLabel 'pool.heist' $InEnglish)/$($t[$Heist])",
        "$toggleKind=$(Get-LobbyLabel 'pool.relight' $InEnglish)/$($t[$Relight])",
        "$toggleKind=$(Get-LobbyLabel 'pool.priority' $InEnglish)/$($t[$Priority])",
        "$headKind=$(Get-LobbyLabel 'host.goals' $InEnglish)/$($t[$Sites])",
        "$toggleKind=$(Get-LobbyLabel 'map.walls' $InEnglish)/$($t[1])",
        "$toggleKind=$(Get-LobbyLabel 'map.equipment' $InEnglish)/$($t[1])",
        "$toggleKind=$(Get-LobbyLabel 'map.safe' $InEnglish)/$($t[1])",
        "$toggleKind=$(Get-LobbyLabel 'host.ritual' $InEnglish)/$($t[1])",
        "$toggleKind=$(Get-LobbyLabel 'host.random-phone' $InEnglish)/$($t[$Phone])",
        "$toggleKind=$(Get-LobbyLabel 'host.lock' $InEnglish)/$($t[0])"
    )
    Assert-LobbyView $Name (@("Tab=$(Get-LobbyBoardText 'api:tab.tasks' $tabEn)") + $controls) $InEnglish
    $view = Get-LobbyRecord " view=$Name active="
    $rows = @((($view -split ' active=\[',2)[1].TrimEnd(']') -csplit ' \| ') -cmatch '^(?:HeadValue|Head|Value|Toggle)=')
    if (($rows -join '|') -cne ($controls -join '|')) { throw "Wrong visible task order $role-$Name" }
}
function Assert-CommonView([string]$Name, [int]$Move = 1, [bool]$InEnglish = $english) {
    $t = if ($role -ceq 'host' -or $Name -ceq 'common-zh') { '关闭','开启' } else { 'Off','On' }
    $items = @(
        "Pane=$(Get-LobbyLabel 'page.common' $InEnglish)",
        "$toggleKind=$(Get-LobbyLabel 'host.carry' $InEnglish)/$($t[1])",
        "$toggleKind=$(Get-LobbyLabel 'host.breath' $InEnglish)/$($t[1])",
        "$toggleKind=$(Get-LobbyLabel 'host.cage' $InEnglish)/$($t[$Move])",
        "Head=$(Get-LobbyLabel 'page.cooldowns' $InEnglish)"
    )
    foreach ($entry in @('skill.breath',5),@('skill.breath-cd',20),@('skill.cage-cd',60),
        @('skill.chef-cd',30),@('skill.chef-mid-cd',26),@('skill.chef-large-cd',22)) {
        $label = Get-LobbyLabel $entry[0] $InEnglish
        $items += if ($role -ceq 'host') { "Step=$label/-/$($entry[1])/+" } else { "Value=$label/$($entry[1])" }
    }
    Assert-LobbyView $Name $items $InEnglish
}
function Assert-RolePane([string]$Name, [string]$RoleKey, [bool]$Rat, [string]$NoteTag, [object[]]$Sliders, [bool]$InEnglish = $english) {
    if ($Sliders.Count -gt 0 -and $Sliders[0] -is [string]) { $Sliders = @(,$Sliders) }
    $title = Get-LobbyLabel (Get-RoleTitleTag $RoleKey $Rat) $InEnglish
    $expected = @("Pane=$title")
    if ($NoteTag) { $expected += "Note=$(Get-LobbyLabel $NoteTag $InEnglish)" }
    foreach ($step in $Sliders) {
        $tag,$amount = $step[0],$step[1]
        $label = Get-LobbyLabel $tag $InEnglish
        $expected += if ($role -ceq 'host') { "Step=$label/-/$amount/+" } else { "Value=$label/$amount" }
    }
    Assert-LobbyView $Name $expected $InEnglish
}
function Assert-TarotPane([string]$Name, [string]$Sample = 'odds-restored', [bool]$InEnglish = $english) {
    $free = if ($Sample -cin 'odds-pair','odds-release') { 97 } else { 100 }
    $cdLabel = Get-LobbyLabel 'tarot:tarot.cooldown' $InEnglish
    $expected = @(
        "Pane=$(Get-LobbyLabel 'tarot:tarot' $InEnglish)",
        "Note=$(Get-LobbyLabel 'tarot:tarot.note' $InEnglish)",
        $(if ($role -ceq 'host') { "Step=$cdLabel/-/30/+" } else { "Value=$cdLabel/30" })
    )
    if ($role -ceq 'host') { $expected += "Button=$(Get-LobbyLabel 'odds.reset')" }
    $expected += "Note=$(Get-LobbyLabel 'odds.help' $InEnglish)"
    $n = 0
    foreach ($group in $cardGroups.Keys) {
        $expected += "Head=$(Get-LobbyLabel "page.odds-$group" $InEnglish)"
        $expected += "Note=$(Get-LobbyLabel "odds.free,$free" $InEnglish)"
        foreach ($card in $cardGroups[$group]) {
            $label = Get-LobbyLabel "tarot:$card.name" $InEnglish
            $amount = $tickets[$Sample][$n++]
            $expected += if ($role -ceq 'host') { "Step=$label/-/$amount/+" } else { "Value=$label/$amount" }
            if ($role -ceq 'host' -and (($card -ceq 'death' -and $Sample -cin 'odds-zero','odds-pair') -or
                ($card -ceq 'angel' -and $Sample -cin 'odds-pair','odds-release'))) {
                $expected += "Button=$($catalog['odds.release'][0] -f $label)"
            }
        }
    }
    Assert-LobbyView $Name $expected $InEnglish
    $view = Get-LobbyRecord " view=$Name active="
    $buttonCount = [regex]::Matches($view,'Button=').Count
    $expectedButtons = if ($role -ceq 'host') {
        1 + $(if ($Sample -ceq 'odds-pair') { 2 } elseif ($Sample -cin 'odds-zero','odds-release') { 1 } else { 0 })
    } else { 0 }
    if ($buttonCount -ne $expectedButtons) { throw "Unexpected tarot button count $role-$Name ($buttonCount != $expectedButtons)" }
}
function Assert-BalanceSnapshot([string]$Stage, [string]$Rules) {
    $expected = $original[$role]
    switch ($Stage) {
        'balance-guess' {
            $expected = $expected.Replace("`t30`t1`td=30`t@gambler:gambler.cooldown","`t31`t1`td=30`t@gambler:gambler.cooldown").
                Replace("`t6`t1`td=6`t@gambler:gambler.time","`t7`t1`td=6`t@gambler:gambler.time")
        }
        'balance-row-reset' {
            $expected = $expected.Replace("`t30`t1`td=30`t@gambler:gambler.cooldown","`t31`t1`td=30`t@gambler:gambler.cooldown")
        }
        'balance-entry-reset' { }
        'balance-warden-default' {
            $expected = $expected.Replace("`t13`t1`td=15`t@scarecrow:scarecrow.duration","`t15`t1`td=15`t@scarecrow:scarecrow.duration")
        }
        'balance-fighter-default' {
            $expected = $expected.Replace("`t10`t1`td=8`t@fighter:fighter.escape","`t8`t1`td=8`t@fighter:fighter.escape")
        }
        'balance-gunslinger-default' {
            $stunTag = Get-RoleStepTag 'gunslinger' 'stun' 'duel-stun'
            $expected = $expected.Replace("`t30`t10`td=15`t@$stunTag","`t15`t10`td=15`t@$stunTag")
            if (!(Test-RolePorted 'gunslinger')) {
                $expected = $expected.Replace("$duelNote`t@chef.gunslinger,10,3,3","$(Get-LobbyLabel 'chef.gunslinger,10,3,1.5')`t@chef.gunslinger,10,3,1.5")
            }
        }
        'balance-restored' { }
    }
    if ($Rules -cne $expected) { throw "Unexpected balance snapshot $role-$Stage" }
    Assert-NoRetiredBalance $Stage
    $null = Get-LobbyRecord " OK matching balance $Stage$"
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
    $keyCount = if ($maps) { 140 } elseif ($advanced) { 135 } else { 0 }
    $inventory = if ($advanced) { 'advanced=132 numeric=70 hostOnly=1 rats=11 styles=8' } else { 'advanced=0 numeric=0 hostOnly=0 rats=0 styles=0' }
    $null = Get-LobbyRecord " config keys=$keyCount $inventory$"
    if ($advanced) {
        $null = Get-LobbyRecord ' OK fighter default 8 and range 2 to 30$'
        $null = Get-LobbyRecord ' OK Scarecrow default 15 and range 1 to 20$'
        $null = Get-LobbyRecord ' OK DuelStunTenths default 15 and range 5 to 100$'
        $preset = if ($role -ceq 'host') { 'fighter=10 duelStun=30' } else { 'fighter=6 duelStun=15' }
        $null = Get-LobbyRecord " preset $preset$"
        $null = Get-LobbyRecord ' OK gun recall default 90 and range 30 to 180$'
        $null = Get-LobbyRecord ' OK MoleSwapTenths default 30 and range 10 to 100$'
        $null = Get-LobbyRecord ' OK ScoutRest default 6 and range 0 to 60$'
        $null = Get-LobbyRecord ' OK SpiritRest default 0 and range 0 to 60$'
        $null = Get-LobbyRecord ' OK eleven mouse jobs and eight chef styles default on, poison defaults on and priority off$'
        $null = Get-LobbyRecord " $([regex]::Escape($RatLabLayout))$"
        $null = Get-LobbyRecord ' OK medium afterlife command 5$'
        $null = Get-LobbyRecord ' OK bowl effect 23$'
        $null = Get-LobbyRecord ' OK tarot is support 14 and gambler is style 8$'
        $null = Get-LobbyRecord ' OK TarotCooldown default 30 and range 10 to 120$'
        $null = Get-LobbyRecord ' OK GambleRange default 6 and range 2 to 12$'
        $null = Get-LobbyRecord ' OK GambleSeconds default 6 and range 2 to 10$'
        $null = Get-LobbyRecord ' OK GambleCooldown default 30 and range 15 to 120$'
        $null = Get-LobbyRecord ' OK both root switches default on$'
        $null = Get-LobbyRecord ' OK cage timing defaults on$'
        $null = Get-LobbyRecord ' OK ritual scaling not bound$'
        $null = Get-LobbyRecord ' OK traps and poison traps default on$'
        $null = Get-LobbyRecord ' OK PoisonSeconds default 45 and range 20 to 90$'
        $null = Get-LobbyRecord ' OK quick poisoning defaults on$'
        $null = Get-LobbyRecord ' OK quick poisoning flag 32, poison traps 64, all features 127$'
        $null = Get-LobbyRecord ' OK fifteen tarot chances default auto and range -1 to 100$'
        $null = Get-LobbyRecord ' OK cage timing flag 16$'
        $null = Get-LobbyRecord ' OK snare prompt 24, warden ends 25 and holds 26$'
        $null = Get-LobbyRecord ' OK random phone number defaults on$'
        $null = Get-LobbyRecord ' OK cage hunger defaults on$'
        $null = Get-LobbyRecord ' OK move empty cage defaults on$'
        $null = Get-LobbyRecord ' OK three goals default on, relight defaults off and old settings unbound$'
        $null = Get-LobbyRecord ' OK wisp is ranger 13$'
    }
    $toggleKind = if ($role -ceq 'host') { 'Toggle' } else { 'Value' }
    $headKind = if ($role -ceq 'host') { 'Head' } else { 'HeadValue' }
    $itemKind = if ($role -ceq 'host') { 'Item' } else { 'ItemValue' }
    $toggle = if ($role -ceq 'host') { '关闭','开启' } else { 'Off','On' }
    $tabLabel = if ($maps) { 'six board tabs' } else { 'five board tabs' }
    $null = Get-LobbyRecord " OK $tabLabel$"
    $null = Get-LobbyRecord ' OK brand identifies access$'
    $null = Get-LobbyRecord ' OK footer status matches reports$'
    $null = Get-LobbyRecord ' OK footer reports thirteen preset overrides$'
    $null = Get-LobbyRecord ' OK board fits inside screen without truncated rows$'
    $null = Get-LobbyRecord ' OK board resets replace retired balance button$'
    $null = Get-LobbyRecord ' OK balance preset restored$'
    $null = Get-LobbyRecord ' OK tarot chance pages keep the preset$'
    $null = Get-LobbyRecord ' OK independent tarot edit odds-one$'
    $null = Get-LobbyRecord ' OK tarot chances fully restored$'
    $null = Get-LobbyRecord ' OK tasks sheet layout and order$'
    $null = Get-LobbyRecord ' OK fighter four settings and ten presses$'
    $null = Get-LobbyRecord ' OK fighter presses restored$'
    $null = Get-LobbyRecord ' OK disabled wisp opens without enabling$'
    $null = Get-LobbyRecord ' OK disabled magician opens without enabling$'
    $null = Get-LobbyRecord ' OK disabled gunslinger opens without enabling$'
    $null = Get-LobbyRecord ' OK disabled exiler opens without enabling$'
    $null = Get-LobbyRecord ' OK tarot details keep the preset$'
    $null = Get-LobbyRecord ' OK gambler details keep the preset$'
    $null = Get-LobbyRecord ' OK rats magician off$'
    $null = Get-LobbyRecord ' OK chef skills scarecrow 13$'
    $null = Get-LobbyRecord ' OK eight chef styles and cloak off$'
    $null = Get-LobbyRecord ' OK left details never toggle or write$'
    $null = Get-LobbyRecord ' OK chef cloak on$'
    $null = Get-LobbyRecord ' OK chef cloak restored$'

    Assert-PlayersViews
    Assert-MatchView match $true $true
    Assert-TasksView tasks
    Assert-CommonView common 1

    Assert-LobbyView rats @("Count=$(Get-LobbyBoardText 'config:board.in-play' ($role -ceq 'one') @(9,11))",
        "$itemKind=$(Get-LobbyLabel 'wisp:wisp' $english)/$($toggle[0])",
        "$itemKind=$(Get-LobbyLabel 'magician:magician' $english)/$($toggle[0])",
        "$itemKind=$(Get-LobbyLabel 'tarot:tarot' $english)/$($toggle[1])")
    Assert-LobbyView chef @("Count=$(Get-LobbyBoardText 'config:board.in-play' ($role -ceq 'one') @(5,8))",
        "Item=$(Get-LobbyLabel 'page.common' $english)",
        "$itemKind=$(Get-LobbyLabel 'cloak:cloak' $english)/$($toggle[0])",
        "$itemKind=$(Get-LobbyLabel 'gambler:gambler' $english)/$($toggle[1])")

    Assert-RolePane trickster 'trickster' $true '' @(@('trickster:trickster.cooldown',30),@('trickster:trickster.boost',3),@('trickster:trickster.decoy','3.0'),@('trickster:trickster.acceleration',35))
    Assert-RolePane fighter 'fighter' $true 'fighter:fighter.note' @(@('fighter:fighter.cooldown',45),@('fighter:fighter.stamina',4),@('fighter:fighter.escape',10),@('fighter:fighter.stun','1.0'))
    Assert-RolePane puppeteer 'puppeteer' $true $(if (Test-RolePorted 'puppeteer') {'puppeteer:puppeteer.note'} else {'job.puppeteer'}) @(@((Get-RoleStepTag 'puppeteer' 'cost' 'mask-cost'),5),@((Get-RoleStepTag 'puppeteer' 'drain' 'mask-drain'),'1.0'),@((Get-RoleStepTag 'puppeteer' 'cooldown' 'puppet-cd'),20))
    Assert-RolePane scout 'scout' $true 'scout:scout.note' @(@('scout:scout.reserve',4),@('scout:scout.rest',6),@('scout:scout.refill',6))
    Assert-RolePane wisp 'wisp' $true 'wisp:wisp.note' @(@('wisp:wisp.opacity',10))
    Assert-RolePane medium 'medium' $true $(if (Test-RolePorted 'medium') {'medium:medium.note'} else {'job.medium'}) @(@((Get-RoleStepTag 'medium' 'reserve' 'spirit'),16),@((Get-RoleStepTag 'medium' 'rest' 'spirit-rest'),0),@((Get-RoleStepTag 'medium' 'refill' 'spirit-refill'),3))
    Assert-RolePane magician 'magician' $true '' @(@('magician:magician.cooldown',20),@('magician:magician.cost',15))
    Assert-TarotPane tarot
    Assert-TarotPane odds

    Assert-RolePane echo 'listen' $false 'listen:listen.note' @(@('listen:listen.warning','0.5'),@('listen:listen.scan','2.5'),@('listen:listen.marker','1.5'),@('listen:listen.follow-window',6),@('listen:listen.cast','0.4'),@('listen:listen.root','1.2'),@('listen:listen.extra-cd',5))
    Assert-RolePane warden 'scarecrow' $false 'scarecrow:scarecrow.note' @(@('scarecrow:scarecrow.duration',13),@('scarecrow:scarecrow.patrol-speed','1.6'),@('scarecrow:scarecrow.patrol-chase','2.8'),@('scarecrow:scarecrow.watch','0.6'),@('scarecrow:scarecrow.recall-windup','0.8'))
    Assert-RolePane shepherd 'shepherd' $false 'shepherd:shepherd.note' @(@('shepherd:shepherd.swap','3.0'),@('shepherd:shepherd.food',10),@('shepherd:shepherd.boost',25))
    Assert-RolePane hunter 'hunter' $false 'hunter:hunter.note' @(@('hunter:hunter.time',20),@('hunter:hunter.speed',25),@('hunter:hunter.pressure',15),@('hunter:hunter.interval','3.0'),@('hunter:hunter.marker','1.5'))
    Assert-RolePane gunslinger 'gunslinger' $false $(if (Test-RolePorted 'gunslinger') {'gunslinger:gunslinger.note'} else {'chef.gunslinger,10,3,3'}) @(@((Get-RoleStepTag 'gunslinger' 'time' 'duel-time'),10),@((Get-RoleStepTag 'gunslinger' 'shots' 'duel-shots'),3),@((Get-RoleStepTag 'gunslinger' 'stun' 'duel-stun'),'3.0'),@((Get-RoleStepTag 'gunslinger' 'recall-cd' 'gun-recall-cd'),90))
    Assert-RolePane exile 'exile' $false 'exile:exile.note' @(@('exile:exile.time',30),@('exile:exile.cost',20),@('exile:exile.ring','2.0'),@('exile:exile.stay','0.5'))
    Assert-RolePane gambler 'gambler' $false 'gambler:gambler.note' @(@('gambler:gambler.cooldown',30),@('gambler:gambler.range',6),@('gambler:gambler.time',6))
    Assert-RolePane phantom 'cloak' $false 'cloak:cloak.note' @(@('cloak:cloak.cooldown',8),@('cloak:cloak.enter','1.5'),@('cloak:cloak.exit','1.5'),@('cloak:cloak.slow',65),@('cloak:cloak.speed',30))

    $source = if ($role -ceq 'host') { 'zh source=host' } elseif ($english) { 'en source=local' } else { 'zh source=fallback' }
    $null = Get-LobbyRecord " labels language=$source readonly=$($role -ceq 'one')$"
    if ($english) {
        Assert-TarotPane odds-zh 'odds-restored' $false
        Assert-TarotPane odds-en 'odds-restored' $true
        Assert-TasksView tasks-zh 1 1 1 1 1 1 0 1 $false
        Assert-TasksView tasks-en 1 1 1 1 1 1 0 1 $true
        Assert-CommonView common-zh 1 $false
        Assert-CommonView common-en 1 $true
        Assert-RolePane warden-zh 'scarecrow' $false 'scarecrow:scarecrow.note' @(@('scarecrow:scarecrow.duration',13)) $false
        Assert-RolePane warden-en 'scarecrow' $false 'scarecrow:scarecrow.note' @(@('scarecrow:scarecrow.duration',13)) $true
        Assert-RolePane gambler-zh 'gambler' $false 'gambler:gambler.note' @(@('gambler:gambler.cooldown',30),@('gambler:gambler.range',6),@('gambler:gambler.time',6)) $false
        Assert-RolePane gambler-en 'gambler' $false 'gambler:gambler.note' @(@('gambler:gambler.cooldown',30),@('gambler:gambler.range',6),@('gambler:gambler.time',6)) $true
        foreach ($page in 'odds','tasks','common','warden','gambler') {
            $null = Get-LobbyRecord " OK guest language switched without editing host or guest values $page$"
        }
    } elseif ($role -ceq 'one') {
        Assert-LobbyView match @('Tab=Match','HeadValue=职业对抗/On','HeadValue=任务异化/On','Value=总人数/12') $false
        Assert-LobbyView chef @('Tab=Chef','ItemValue=循声者/On','ItemValue=守望者/On','ItemValue=隐行者/Off','ItemValue=枪手/Off','ItemValue=放逐者/Off','ItemValue=赌徒/On') $false
        Assert-LobbyView warden @('Pane=守望者','Value=机器厨师时长（秒）/13') $false
    }

    if ($advanced) { $null = Get-LobbyRecord " OK channel ratlab\.advanced\.$([regex]::Escape($PluginVersion))$" }
    if ($maps) {
        $null = Get-LobbyRecord " OK channel ratlab\.rooms\.7\.$([regex]::Escape($PluginVersion))$"
        foreach ($route in '7 code 17 layout 1','8 code 18 layout 2','9 code 19 layout 3','10 code 20 layout 4',
            '12 code 21 layout 8','13 code 22 layout 9','14 code 23 layout 11','15 code 24 layout 12','16 code 25 layout 13','17 code 26 layout 15',
            '18 code 27 layout 17','19 code 28 layout 21','20 code 29 layout 22','21 code 30 layout 23','22 code 31 layout 16') {
            $null = Get-LobbyRecord " OK manual room $route$"
        }
        $null = Get-LobbyRecord ' OK random overhaul draw 0 code 25$'
        $null = Get-LobbyRecord ' OK random overhaul draw 1 code 26$'
        foreach ($state in $states.Keys) {
            $null = Get-LobbyRecord " OK initial named map selection $state$"
            $null = Get-LobbyRecord " OK original map restored $state$"
        }
        $null = Get-LobbyRecord ' OK host drawing navigation preserves selections$'
        if (@($lines -cmatch ' browser stage=').Count -ne $browser.Count) { throw "Wrong browser action count $role" }
        $noWrites = @($browser.Values | Where-Object { !$_.Changes }).Count
        if (@($lines -cmatch ' OK browser navigation without edits ').Count -ne $noWrites) { throw "Wrong browser no-write count $role" }
        if (@($lines -cmatch ' map stage=').Count -ne $selections.Count) { throw "Incorrect number of map selections $role" }
    } else {
        if ($lines -cmatch ' (?:map|browser) stage=') { throw 'Unexpected map selections.' }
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
    $null = Get-LobbyRecord ' OK temporary language$'
    $null = Get-LobbyRecord ' OK all room rules restored$'
    if (@($lines -cmatch ' rules stage=').Count -ne $states.Count) { throw "Unexpected rules transitions $role" }
    if ((@($lines -cmatch ' snapshot=' -creplace '^.* snapshot=([^\s]+) .*$','$1') -join '|') -cne ($stages -join '|')) {
        throw "Wrong snapshot order $role"
    }
    if (@($lines -cmatch ' snapshot=').Count -ne $stages.Count) { throw "Unexpected snapshot count $role" }

    foreach ($stage in $stages) {
        $line = Get-LobbyRecord " snapshot=$stage "
        if ($line -cnotmatch ' sha256=(?<hash>[A-F0-9]{64}) bytes=(?<length>[1-9][0-9]*)$') { throw "Malformed snapshot $stage" }
        $digests["$role-$stage"] = $Matches.hash
        $raw = [IO.File]::ReadAllBytes("$dir/$Token-$role-rules-$stage.txt")
        if ($raw.Length -gt 32768 -or $Matches.length -cne $raw.Length.ToString() -or
            $digests["$role-$stage"] -cne (Get-LobbyDigest $raw)) { throw "Snapshot evidence lost $role-$stage" }
        if ($role -ceq 'host' -and [int]$Matches.length -gt $peakBytes) {
            $peakBytes = [int]$Matches.length
            $peakStage = $stage
        }
        $wire = $utf8.GetString($raw)
        if ($wire -cmatch '\t@(?:host|map)\.ritual-uses(?:\r?\n|$)') { throw "Retired ritual option $role-$stage" }
        if ($wire -cmatch '\t@skill\.rebalance') { throw "Retired rebalance row $role-$stage" }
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
            Assert-TarotPane $stage $stage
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
        $poisonTraps = [int]($stage -cne 'PoisonTraps-changed')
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
                Assert-MatchView "rules-$stage" $true $true -Challenge:($selection[0] -in '2','3')
            }
        } elseif ($states.Contains($stage)) {
            $null = Get-LobbyRecord " rules stage=$stage roles=$roles tasks=$tasks readonly=$($role -ceq 'one')$"
            $null = Get-LobbyRecord " OK independent root switch $stage$"
            $null = Get-LobbyRecord " OK matching rules $stage$"
            Assert-MatchView $stage $roles $tasks
        } elseif ($stage -clike 'FighterTugs-*') {
            $null = Get-LobbyRecord " OK independent fighter step $stage$"
            $null = Get-LobbyRecord " OK matching fighter presses $stage$"
            Assert-RolePane $stage 'fighter' $true 'fighter:fighter.note' @(@('fighter:fighter.cooldown',45),@('fighter:fighter.stamina',4),@('fighter:fighter.escape',$presses),@('fighter:fighter.stun','1.0'))
        } elseif ($stage -cmatch '-(changed|restored)$') {
            $null = Get-LobbyRecord " OK isolated switch $stage$"
            $null = Get-LobbyRecord " OK matching switch $stage$"
            if ($stage -cmatch '^Goal(Priority|Ovens|Toilets|Heist|Relight)-') {
                $null = Get-LobbyRecord " OK goal leaves master on $stage$"
                Assert-TasksView $stage $pool $shuffle $ovens $toilets $heist $relight $priority $phone
            } elseif ($stage -cmatch '^(ExpandedGoals|ShuffleGoals|RandomPhone)-') {
                Assert-TasksView $stage $pool $shuffle $ovens $toilets $heist $relight $priority $phone
            } elseif ($stage -clike 'Wisp-*') {
                Assert-LobbyView $stage @("$itemKind=$(Get-LobbyLabel 'wisp:wisp' $english)/$($toggle[$wisp])")
            } elseif ($stage -clike 'Tarot-*') {
                Assert-LobbyView $stage @("$itemKind=$(Get-LobbyLabel 'tarot:tarot' $english)/$($toggle[$tarot])")
            } elseif ($stage -clike 'Gambler-*') {
                Assert-LobbyView $stage @("$itemKind=$(Get-LobbyLabel 'gambler:gambler' $english)/$($toggle[$gambler])")
            } elseif ($stage -clike 'MoveEmptyCage-*') {
                Assert-CommonView $stage $moveCage
            } elseif ($stage -cmatch '^(CageCheck|CageHunger|PoisonTraps|PoisonAlarm|FastPoison)-') {
                Assert-MatchView $stage $true $true $timing $cageHunger 0 $poisonTraps $poison $fast
            }
        }

        $challenge = $selection[0] -in '2','3'
        $required = @(
            'P\tratlab.qol\t房间与救援','P\tratlab.qol/match\t本局\tt=match','P\tratlab.qol/match/room\t',
            'N\t总人数\t12\t1\td=16','P\tratlab.qol/match/cage\t笼子','B\t逆风开笼\t0\td=0','B\t数独开笼\t0\td=0',
            'P\tratlab.advanced\t职业与任务',"P\t$matchTab\t本局\tt=match",
            "F\t$rolePage\t职业对抗\t$([int]$roles)\td=1","F\t$taskMaster\t任务异化\t$([int]$tasks)\td=1",
            "P\t$matchTab/cage\t笼子","B\t开笼时机判定\t$timing\td=1","B\t笼内饥饿加速\t$cageHunger\td=1",
            "P\t$matchTab/harm\t受伤和下药",'B\t鼠夹与受伤\t0\td=1',"B\t鼠夹抹药\t$poisonTraps\td=1",
            "B\t毒饵警报\t$poison\td=1","B\t快速下药\t$fast\td=1",
            "P\t$ratsPage\t老鼠\tt=rats","P\t$chefsPage\t厨师\tt=chef","P\t$tasksTab\t任务\tt=tasks",
            "P\t$commonPage\t厨师通用","P\t$cooldownPage\t基础冷却","B\t厨师可搬空笼\t$moveCage\td=1",
            "N\t挣脱所需按键（次）\t$presses\t1\td=8",'N\t机器厨师时长（秒）\t13\t1\td=15',
            "D\t$fighterNote","D\t$scoutNote","D\t$wildcardNote","D\t$wispNote","D\t$shamanNote","D\t$tarotNote",
            "D\t$puppetNote","D\t$mediumNote","D\t$listenNote","D\t$wardenNote","D\t$cloakNote","D\t$shepherdNote",
            "D\t$hunterNote","D\t$duelNote","D\t$exileNote","D\t$gamblerNote",
            "F\t$tasksTab/host.expanded-goals\t扩展任务池\t$pool\td=1","F\t$tasksTab/host.goals\t随机任务点\t$shuffle\td=1",
            "P\t$tasksTab/extras\t",'B\t随机复活法阵\t1\td=1',"B\t随机电话号码\t$phone\td=1",'B\t任务锁定\t0\td=0')
        if ($poisonTraps) { $required += 'N\t药夹毒发时间（秒）\t45\t1\td=45' }
        if ($maps) { $required += 'P\tratlab.rooms\t地图与房间','P\tratlab.rooms/maps\t地图\tt=maps','P\tratlab.rooms/maps/rooms\t' }

        $records = @(Get-LobbyRows $rules)
        $tagged = $rules.Split([char]10)
        if ($records[0] -cne [regex]::Unescape('P\t\t')) { throw "Missing root $role-$stage" }
        $jobs = @($records -cmatch '^F\tratlab\.advanced/rats/')
        $expectedJobs = @(
            @('trickster','欺诈师',1),@('fighter','格斗家',1),@('puppeteer','傀儡师',1),@('scout','侦察员',1),
            @('glider','飞鼠',1),@('wildcard','百变鼠',1),@('wisp','幽影',$wisp),@('medium','通灵师',1),
            @('shaman','萨满',1),@('magician','魔术师',0),@('tarot','塔罗师',$tarot)
        ) | ForEach-Object { "F`t$(Get-RolePath $_[0] $true)`t$($_[1])`t$($_[2])`td=1" }
        if (($jobs -join '|') -cne ($expectedJobs -join '|')) { throw "Expected eleven rat jobs $role-$stage" }
        if (!$rules.Contains($chanceRows['odds-restored'])) { throw "Missing or incorrect draw chances $role-$stage" }
        $styles = @($records -cmatch '^F\tratlab\.advanced/chef/')
        $expectedStyles = @(
            @('listen','循声者',1),@('scarecrow','守望者',1),@('cloak','隐行者',$bit),@('shepherd','牧羊人',1),
            @('hunter','追猎者',1),@('gunslinger','枪手',0),@('exile','放逐者',0),@('gambler','赌徒',$gambler)
        ) | ForEach-Object { "F`t$(Get-RolePath $_[0] $false)`t$($_[1])`t$($_[2])`td=1" }
        if (($styles -join '|') -cne ($expectedStyles -join '|')) { throw "Expected eight chef styles $role-$stage" }
        $expectedN = 87 + $poisonTraps
        if (@($records -cmatch '^N\t').Count -ne $expectedN -or $records -cnotcontains [regex]::Unescape('N\t技能鼠上限\t3\t1\td=3')) {
            throw "Wrong numeric settings inventory $role-$stage (expected $expectedN)"
        }

        $parents = [Collections.Generic.Stack[string]]::new()
        $numericKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $tuningSeen = 0
        $fighterKeys = @()
        $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $groups = @{ "$tasksTab/host.goals"=@(); "$tasksTab/host.expanded-goals"=@() }
        $choices = @()
        $mapNotes = @()
        $mapTags = @()
        $previews = @()
        $paused = @()
        for ($index = 1; $index -lt $records.Count; $index++) {
            $row = $records[$index]
            if (!$row) { continue }
            if ($row -ceq 'E') {
                if (!$parents.Count) { throw "Unmatched page end $role-$stage" }
                $null = $parents.Pop()
                continue
            }
            $parent = if ($parents.Count) { $parents.Peek() } else { '' }
            if ($parent -ceq 'ratlab.rooms/maps/rooms' -and $row -cmatch '^[CD]\t') {
                $mapTags += $tagged[$index].Split('@')[-1].TrimEnd([char]13)
            }
            if ($row -cmatch '^[PF]\t([^\t]+)\t') {
                $key = $Matches[1]
                $separator = $key.LastIndexOf('/')
                $owner = if ($separator -lt 0) { '' } else { $key.Substring(0,$separator) }
                if ($owner -cne $parent -or !$seen.Add($key)) { throw "Unexpected page parent or duplicate $key" }
                $parents.Push($key)
            } elseif (!$parent) {
                throw "Setting outside a module $role-$stage"
            } elseif ($row -cmatch '^N\t') {
                $id = $tagged[$index].Split('@')[-1].TrimEnd([char]13)
                if ($tuningRows.ContainsKey($id)) {
                    if ($parent -cne $tuningRows[$id][0] -or $row -cne $tuningRows[$id][1]) {
                        throw "Wrong tuning value, scale or page $role-$stage $id"
                    }
                    $tuningSeen++
                }
                if ($parent -ceq $fighterPage) { $fighterKeys += $id }
                if (!$numericKeys.Add($id)) { throw "Duplicate numeric label $role-$stage $id" }
            } elseif ($row -cmatch '^C\t') {
                if (!$maps -or $parent -cne 'ratlab.rooms/maps/rooms') { throw 'Choice outside map module.' }
                $choices += $row
            } elseif ($row -ceq "D`t$pausedNote") {
                $paused += $parent
            } elseif ($parent -ceq 'ratlab.rooms/maps/rooms' -and $row -cmatch '^D\t') {
                $mapNotes += $row.Substring(2)
            } elseif ($row -cmatch '^D\t(按当前人数，抽到职业 1 只，普通鼠 0 只。|职业对抗已关，开局不抽鼠职。)$') {
                if (($Matches[1].StartsWith('按当前人数')) -ne $roles) { throw "Wrong preview state $stage" }
                $previews += $parent
            } elseif ($groups.ContainsKey($parent) -and $row -cmatch '^B\t([^\t]+)\t([01])\td=[01]$') {
                $groups[$parent] += "$($Matches[1])=$($Matches[2])"
            }
        }
        if ($parents.Count) { throw "Unclosed settings page $role-$stage" }
        if (($fighterKeys -join '|') -cne 'fighter:fighter.cooldown|fighter:fighter.stamina|fighter:fighter.escape|fighter:fighter.stun') {
            throw "Wrong fighter settings $role-$stage"
        }
        if ($challenge) {
            if (($paused -join '|') -cne "$rolePage|$taskMaster" -or $previews.Count) {
                throw "Missing or stale challenge preview $role-$stage"
            }
        } elseif (($previews -join '|') -cne $rolePage -or $paused.Count) {
            throw "Wrong restaurant preview $role-$stage"
        }
        if (($groups["$tasksTab/host.goals"] -join '|') -cne '警报器和接线盒=1|咖啡机、电视、酒瓶和微波炉=1|保险箱和密码纸=1' -or
            ($groups["$tasksTab/host.expanded-goals"] -join '|') -cne "两台微波炉同时运转=$ovens|堵住男女厕马桶=$toilets|偷走戒指和预订牌=$heist|回头点灯=$relight|扩展任务优先=$priority") {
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
            $objectives = if ($type -eq 2) { '2～4 人，真人单厨。敲响服务铃，让水槽溢水。' } else { '2～4 人，真人单厨。敲响服务铃，触发警报器。' }
            if ($challenge -and ($hints.Contains('职业对抗') -or $hints.Contains('任务异化') -or
                $hints.Contains('隔断') -or $hints.Contains('2～16') -or @($mapNotes -ceq $challengeNote).Count -ne 1 -or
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
        $countByRow = [Collections.Generic.Dictionary[string,int]]::new([StringComparer]::InvariantCulture)
        foreach ($entry in $records) { $countByRow[$entry] = 1 + $countByRow[$entry] }
        foreach ($record in $required) {
            $value = [regex]::Unescape($record)
            if ($countByRow[$value] -ne 1) { throw "Missing or duplicate rule $role-$stage $value" }
        }
        if ($tuningSeen -ne $tuningRows.Count) { throw "Missing tuning settings $role-$stage ($tuningSeen != $($tuningRows.Count))" }

        $cloakPathEsc = [regex]::Escape($cloakPage)
        $normalized = $rules -creplace "(?m)^(F\t$cloakPathEsc\t隐行者\t)[01](?=\td=1\t@)",'${1}0'
        $stable = (($records -cnotmatch '^(D|C)\t') -join '|') -creplace
            '((?:host\.enabled\t职业对抗|host\.tasks\t任务异化|host\.goals\t随机任务点|host\.expanded-goals\t扩展任务池|cloak\t隐行者|wisp\t幽影|tarot\t塔罗师|gambler\t赌徒|B\t(?:鼠夹抹药|毒饵警报|快速下药|厨师可搬空笼|笼内饥饿加速|随机电话号码|开笼时机判定|扩展任务优先|两台微波炉同时运转|堵住男女厕马桶|偷走戒指和预订牌|回头点灯))\t)[01](?=\td=)', '${1}0'
        if ($stage -ceq 'FighterTugs-increased') {
            $stable = $stable.Replace("N`t挣脱所需按键（次）`t12`t1`td=8","N`t挣脱所需按键（次）`t10`t1`td=8")
        }
        if ($stage -ceq 'PoisonTraps-changed') {
            $stable = $stable.Replace("B`t鼠夹抹药`t0`td=1","B`t鼠夹抹药`t0`td=1|N`t药夹毒发时间（秒）`t45`t1`td=45")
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

    # Verify the 2-click Match tab reset and preset restoration steps.
    $null = Get-LobbyRecord ' OK match tab reset visible on host only$'
    if ($role -ceq 'host') { $null = Get-LobbyRecord ' OK first reset click only arms confirmation$' }
    $null = Get-LobbyRecord ' OK isolated match tab reset$'
    $resetRecords = @($lines -cmatch ' reset stage=')
    if ($resetRecords.Count -ne 4) { throw "Wrong reset record count $role" }
    $stepIndex = 0
    foreach ($step in @('reset-match','',$true,$true,6),
        @('reset-preset','before',$true,$true,7),
        @('reset-tasks','tasks-only',$false,$true,1),
        @('reset-neither','neither',$false,$false,1)) {
        $name,$originalStage,$activeRoles,$activeTasks,$count = $step
        if ($role -ceq 'one') { $count = 0 }
        $rec = $resetRecords[$stepIndex++]
        $prefix = " reset stage=$name roles=$activeRoles tasks=$activeTasks writes=$count readonly=$($role -ceq 'one') sha256="
        if (!$rec.Contains($prefix)) { throw "Wrong reset state $role-$name" }
        if ($originalStage) {
            $saved = $digests["$role-$originalStage"]
            if (!$rec.EndsWith("sha256=$saved",[StringComparison]::Ordinal)) { throw "Wrong reset digest $role-$name" }
            $null = Get-LobbyRecord " OK isolated root reset $name$"
        }
        $null = Get-LobbyRecord " OK matching root reset $name$"
        if ($name -ceq 'reset-match') {
            Assert-MatchView $name $true $true 1 1 1 1 1 1 16
        } else {
            Assert-MatchView $name $activeRoles $activeTasks
        }
    }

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
Write-Host "Validated both Lobby17 logs token=$Token mode=$mode peakBytes=$peakBytes remainingBytes=$(32768 - $peakBytes) stage=$peakStage"
