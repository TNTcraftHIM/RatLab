#Requires -Version 7.0
[CmdletBinding()]
param([string]$Destination = [IO.Path]::GetTempPath())
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
. "$PSScriptRoot/../RatLab.LocalPair/Wire.ps1"
$version = Get-RatLabVersion
$advancedChannel = "ratlab.advanced.$version"
. "$PSScriptRoot/LobbyLabels.ps1"
$catalog = Import-LobbyLabels

# Unit checks on LobbyLabels.ps1
$nested = 'rats.repeat,$trickster:trickster,$glider:glider,$scout:scout'
if ((Get-LobbyLabel $nested) -cne '仅欺诈师、飞鼠和侦察员可重复。' -or
    (Get-LobbyLabel $nested $true) -cne 'Only Trickster, Glider and Scout can repeat.') {
    throw 'Could not resolve ported role-name arguments in both languages.'
}
if ((Get-LobbyLabel 'api:tab.match' $false 'ratlab.advanced' -AllowApiPage) -cne '本局' -or
    (Get-LobbyLabel 'api:group.harm' $true 'ratlab.advanced' -AllowApiPage) -cne 'Injuries & poison') {
    throw 'Could not resolve API tab/group labels on module pages.'
}
$mixed = "P`tratlab.qol`t房间与救援`nP`tratlab.qol/match`t本局`tt=match`t@api:tab.match`nE`nE`n" +
    "P`tratlab.advanced`t职业与任务`nD`t`t@$nested`nE`n" +
    "P`tstudio.demo.RoomPack`tRoom Pack`nD`tCustom rules`nE`n"
if ((Expand-LobbyNotes $mixed @('ratlab.advanced') @{}) -cne $mixed.Replace("D`t`t@","D`t$(Get-LobbyLabel $nested)`t@")) {
    throw 'Note encoding must be checked per module.'
}
foreach ($language in $false,$true) {
    foreach ($details in $false,$true) {
        foreach ($id in 'ratlab.rooms.extra','studio.demo.RoomPack') {
            if ((Get-LobbyModuleName $id $language -Details:$details) -cne $id) {
                throw "Unexpected translation of third-party module $id."
            }
        }
    }
}
function Test-FixPorted([string]$Name) { return $catalog.ContainsKey("$Name`:$Name") }
function Get-FixRolePath([string]$Name, [bool]$Rat) {
    $tab = if ($Rat) { 'ratlab.advanced/rats' } else { 'ratlab.advanced/chef' }
    if (Test-FixPorted $Name) { return "$tab/$Name" }
    return "$tab/$(if ($Rat) {'job.'} else {'style.'})$Name"
}
function Get-FixRoleTitleTag([string]$Name, [bool]$Rat) {
    if (Test-FixPorted $Name) { return "$Name`:$Name" }
    return "roles:$(if ($Rat) {'job.'} else {'style.'})$Name"
}
function Get-FixRoleWrite([string]$Name, [string]$PortedKey, [string]$LegacySection, [string]$LegacyKey) {
    if (Test-FixPorted $Name) { return "ratlab.advanced/$Name/$PortedKey" }
    return "ratlab.advanced/$LegacySection/$LegacyKey"
}
function Get-FixRoleStepTag([string]$Name, [string]$PortedKey, [string]$LegacyKey) {
    if (Test-FixPorted $Name) { return "$Name`:$Name.$PortedKey" }
    if ($LegacyKey.Contains('.')) { return $LegacyKey }
    return "skill.$LegacyKey"
}
function Get-FixRowN([string]$Tag, [int]$Value, [int]$Scale, [int]$Initial) {
    "N`t$(Get-LobbyLabel $Tag)`t$Value`t$Scale`td=$Initial`t@$Tag"
}
function Get-FixRowB([string]$Tag, [int]$Value, [int]$Initial) {
    "B`t$(Get-LobbyLabel $Tag)`t$Value`td=$Initial`t@$Tag"
}

$chanceGroups = [ordered]@{
    rare = 'hierophant world death angel fool'
    food = 'sun moon wheelup wheeldown lovers'
    move = 'hangedman magician star devil tower'
}
$defaultCardValues = @{
    hierophant=2; world=2; death=2; angel=2; fool=4
    sun=6; moon=6; wheelup=12; wheeldown=10; lovers=12
    hangedman=8; magician=16; star=12; devil=3; tower=3
}
function Get-FixtureTickets([string]$Stage) {
    $values = @{}
    foreach ($k in $defaultCardValues.Keys) { $values[$k] = $defaultCardValues[$k] }
    $values.free = 100
    if ($Stage -in 'odds-zero','odds-pair') { $values.death = 0; $values.magician = 17 }
    if ($Stage -eq 'odds-zero') { $values.wheelup = 13 }
    if ($Stage -in 'odds-pair','odds-release') { $values.angel = 3; $values.free = 97 }
    if ($Stage -eq 'odds-release') { $values.magician = 15 }
    return $values
}
$tarotPath = Get-FixRolePath 'tarot' $true
$fixtureOdds = @{}
foreach ($sample in 'odds-zero','odds-pair','odds-release','odds-restored') {
    $values = Get-FixtureTickets $sample
    $items = @("D`t$(Get-LobbyLabel 'odds.help')`t@odds.help")
    foreach ($group in $chanceGroups.Keys) {
        $items += "P`t$tarotPath/page.odds-$group`t$(Get-LobbyLabel "page.odds-$group")`t@page.odds-$group"
        $items += "D`t$(Get-LobbyLabel "odds.free,$($values.free)")`t@odds.free,$($values.free)"
        foreach ($card in $chanceGroups[$group].Split(' ')) {
            $cur = $values[$card]
            $fixed = ($card -ceq 'death' -and $sample -cin 'odds-zero','odds-pair') -or
                ($card -ceq 'angel' -and $sample -cin 'odds-pair','odds-release')
            $init = if ($fixed) { $defaultCardValues[$card] } else { $cur }
            $items += "N`t$(Get-LobbyLabel "tarot:$card.name")`t$cur`t1`td=$init`t@tarot:$card.name"
        }
        $items += 'E'
    }
    $fixtureOdds[$sample] = $items -join "`n"
}

$fixtureLayouts = @{
    7 = 'rooms.furniture-layout'; 11 = 'rooms.random-reorder'
    17 = 'rooms.gravity-layout'; 18 = 'rooms.storm-layout'
    20 = 'rooms.mirror-layout'; 21 = 'rooms.flooded-layout'; 23 = 'rooms.unfinished-layout'
}
$quickRooms = 17,7,18,20,21,23

function Get-FixtureMap([string]$StateCode, [int]$Opening) {
    $modeId = [int]::Parse($StateCode[0])
    $roomId = [int]$StateCode.Substring(1,$StateCode.Length - 3)
    if ($modeId -eq 2) {
        $plan = [int]::Parse($StateCode[-1])
        'rooms.select|rooms.title'; 'rooms.challenge'
        'rooms.drawing|' + @('rooms.generated','rooms.quayside','rooms.twin-locks','rooms.switchback','rooms.host-drawing')[$plan]
        "rooms.drawing-$plan"
        if ($plan -eq 4) { 'rooms.host-folder' }
        'rooms.note'
        return
    }
    'rooms.select|rooms.original'
    if ($modeId -eq 3) {
        $plan = [int]::Parse($StateCode[-2])
        'rooms.choose|rooms.remix'; 'rooms.challenge'
        if ($plan) { "rooms.remix-layout|rooms.layout-$plan"; "rooms.route-$plan" }
        else { 'rooms.remix-layout|rooms.random'; 'rooms.random-note' }
        'rooms.remix-note'
        return
    }
    if ($modeId -eq 1 -and $roomId -ge 7) {
        $layout = $fixtureLayouts[$roomId]
        if ($roomId -eq 11) { "rooms.choose|$layout" }
        else { 'rooms.choose|rooms.manual'; "rooms.map|$layout" }
        "$layout-note"; 'rooms.reorder-rules'; 'rooms.reorder-settings'
        return
    }
    if ($modeId) {
        'rooms.choose|rooms.expansion'
        'rooms.annex|' + @('rooms.random','rooms.store','rooms.office','rooms.sorting','rooms.turned-store','rooms.turned-office','rooms.pantry')[$roomId]
    } else { 'rooms.choose|rooms.off' }
    'rooms.screen|' + @('rooms.no-screen','rooms.random','rooms.screen-west','rooms.screen-east')[$Opening]
    if ($modeId) {
        switch ($roomId) { 0 { 'rooms.passage-random' } 6 { 'rooms.pantry-note' } default { 'rooms.passage' } }
    }
    if ($Opening) { 'rooms.screen-note' }
    if ($modeId -or $Opening) { 'rooms.passage-requirements' }
    else { 'rooms.default' }
}

function Get-FixtureBrowseButtons([int]$Page,[int]$CurrentRoom) {
    if (!$Page) { "Button=$(Get-LobbyLabel 'rooms.browse-open')"; return }
    $pages = [int][math]::Ceiling($quickRooms.Count / 5)
    "Button=$(Get-LobbyLabel "rooms.browse-close,$Page,$pages")"
    $start = ($Page - 1) * 5
    $end = [math]::Min($quickRooms.Count, $start + 5)
    for ($i = $start; $i -lt $end; $i++) {
        $number = $i + 1
        $id = $quickRooms[$i]
        $dot = if ($CurrentRoom -eq $id) { '✓ ' } else { '' }
        "Button=$dot$number. $(Get-LobbyLabel $fixtureLayouts[$id])"
    }
    $first = ($Page % $pages) * 5 + 1
    $last = [math]::Min($quickRooms.Count, $first + 4)
    "Button=$(Get-LobbyLabel "rooms.browse-next,$first,$last")"
}

function Get-FixtureDigest([string]$Value) {
    $stream = [IO.MemoryStream]::new([Text.Encoding]::UTF8.GetBytes($Value))
    try { return (Get-FileHash -InputStream $stream).Hash }
    finally { $stream.Dispose() }
}

$label = 'synthetic-' + [guid]::NewGuid().ToString('N').Substring(0,10)
$dir = (New-Item -ItemType Directory -Path (Join-Path $Destination $label)).FullName
$checker = "$PSScriptRoot/Check-LobbyEvidence.ps1"

$expectedErrors = @{
    retiredBalanceRow = 'Retired rebalance row host-before'
    retiredBalanceView = 'Retired balance UI on one-match'
    wrongTabCount = 'one expected one record matching  OK five board tabs'
    guestEditableToggle = 'Editable guest row match'
    guestEditableStep = 'Editable guest row fighter'
    guestEditableChoice = 'Editable guest row choice-tasks-only-1'
    guestEditableHead = 'Editable guest row match'
    guestEditableItem = 'Editable guest row rats'
    guestPaneReset = 'Editable guest row warden'
    guestResetChances = 'Editable guest row odds'
    untranslatedGuest = 'Untranslated row one-match'
    translatedMissing = 'Wrong display one-match'
    wrongTaskOrder = 'Wrong visible task order one-tasks'
    staleFillDefault = 'Missing or duplicate rule host-before B'
    guestFillPreset = 'Wrong display one-match Value='
    staleFlourView = 'Wrong display one-GoalFlour-changed Value='
    coupledNapkins = 'Wrong task feature group or changed child setting.'
    poisonTimerLeaked = 'Poison timer still visible when PoisonTraps off one-PoisonTraps-changed'
    wrongResetDigest = 'Wrong reset digest one-reset-preset'
    resetHostWrongWrites = 'Wrong reset state host-reset-match'
    resetGuestWrites = 'Wrong reset state one-reset-match'
    wrongResetCount = 'Wrong reset record count one'
    missingArmCheck = 'host expected one record matching  OK first reset click only arms confirmation'
    oldConfigInventory = 'one expected one record matching  config keys=130 advanced=127'
    oldSkillCount = 'one expected one record matching  config keys=130 advanced=127 numeric=65'
    extraWardenStep = 'Wrong slider count one-warden'
    wrongRoleFrame = "one expected one record matching  $([regex]::Escape($RatLabLayout))"
    wrongTaskFrame = "one expected one record matching  $([regex]::Escape($RatLabLayout))"
    reversedPaper = "one expected one record matching  $([regex]::Escape($RatLabLayout))"
    wrongSettingsCount = "one expected one record matching  $([regex]::Escape($RatLabLayout))"
    wrongPoisonFlag = 'one expected one record matching  OK quick poisoning flag 32, poison traps 64, task kick 128, paper 256, all features 511'
    wrongTaskKickFlag = 'one expected one record matching  OK quick poisoning flag 32, poison traps 64, task kick 128, paper 256, all features 511'
    wrongPaperFlag = 'one expected one record matching  OK quick poisoning flag 32, poison traps 64, task kick 128, paper 256, all features 511'
    oldFeatureMask = 'one expected one record matching  OK quick poisoning flag 32, poison traps 64, task kick 128, paper 256, all features 511'
    wrongTaskKickDefault = 'one expected one record matching  OK chef task kick defaults on'
    guestTaskKickPreset = 'Wrong display one-common Value='
    taskKickInCooldowns = 'Wrong task kick page host-before'
    oldRelightDefault = 'one expected one record matching  OK seven goals and task lock default on'
    oldFastPoisonDefault = 'one expected one record matching  OK quick poisoning defaults on'
    oldScarecrowDefault = 'one expected one record matching  OK Scarecrow default 15'
    oldFighterDefault = 'one expected one record matching  OK fighter default 8'
    oldDuelDefault = 'one expected one record matching  OK DuelStunTenths default 15'
    wrongRestRange = 'one expected one record matching  OK ScoutRest default 6 and range 0 to 60'
    wrongChanceRange = 'one expected one record matching  OK fifteen tarot chances default auto'
    retiredRitualRow = 'Retired ritual option host-before'
    retiredRitualHint = 'Retired ritual option host-before'
    wrongBalanceRowReset = 'Unexpected balance snapshot host-balance-row-reset'
    wrongBalanceEntryReset = 'Unexpected balance snapshot host-balance-entry-reset'
    wrongBalanceWarden = 'Unexpected balance snapshot host-balance-warden-default'
    wrongBalanceFighter = 'Unexpected balance snapshot host-balance-fighter-default'
    wrongBalanceGunslinger = 'Unexpected balance snapshot host-balance-gunslinger-default'
    staleBalanceRestored = 'Unexpected balance snapshot host-balance-restored'
    misplacedChance = 'Missing or incorrect draw chances host-before'
    wrongChanceTag = 'Missing or incorrect draw chances host-before'
    rawAutoChance = 'Missing or incorrect draw chances host-before'
    staleChance = 'Unexpected tarot snapshot host-odds-zero'
    lostAngel = 'Unexpected tarot snapshot host-odds-release'
    unrestoredChance = 'Unexpected tarot snapshot host-odds-restored'
    noReleaseButton = 'Wrong display host-odds-zero'
    guestReleaseButton = 'Editable guest row odds-pair'
    wrongChanceLanguage = 'Wrong display one-tarot'
    wrongChanceFallback = 'Wrong display one-tarot'
    fullSameVersionNote = 'Wrong note encoding ratlab.advanced host-before'
    lostMapCompression = 'Wrong note encoding ratlab.rooms host-before'
    compressedMissingAdvanced = 'Wrong note encoding ratlab.advanced host-before'
    blankCompactTag = 'Unknown lobby label'
    compactBadNumber = 'Bad arguments rats.draw,01,0'
    compactNoArgument = 'Bad arguments rats.draw'
    compactWrongOwner = 'Unknown lobby label room.connected,2'
    expandedDigest = 'Snapshot evidence lost host-before'
    expandedSize = 'Snapshot evidence lost host-before'
    noTag = 'Missing lobby.4 label host-before'
    wrongTag = 'Host label mismatch host-before'
    badEnd = 'Unclosed settings page host-before'
    wrongRoot = 'Missing root host-before'
    oversize = 'Snapshot evidence lost host-before'
    oldModuleId = 'Wrong module details one-host'
    wrongModuleShortCode = 'Wrong module details one-host'
    wrongModuleVersion = 'Wrong module details one-host'
    wrongMissingModule = 'Wrong module details one-one'
    visibleLayoutDivider = 'Divider shown for layout one-choice-tasks-only-2'
    visibleChallengeDivider = 'Divider visible in challenge one-choice-tasks-only-4'
    leakedDividerChoice = 'Wrong layout labels host-choice-tasks-only-4'
    wrongMapOrder = 'Wrong visible map order one-choice-tasks-only-2'
    guestBrowser = 'Editable guest row choice-tasks-only-2'
    missingLastMap = 'Wrong display host-choice-combined-60 Button=✓ 6.'
    gravityMarkedChanged = 'Wrong named map choices host-choice-tasks-only-2'
    missingFurnitureDraw = 'one expected one record matching  OK shuffled furniture draw 7 code 24 layout 12'
    missingKitchenDraw = 'one expected one record matching  OK shuffled furniture draw 8 code 25 layout 13'
    wrongClosingDraw = 'one expected one record matching  OK shuffled furniture draw 9 code 31 layout 16'
    oldRandomPool = 'Wrong random overhaul size one'
    kitchenStillManual = 'Unexpected manual rooms one'
    closingStillManual = 'Unexpected manual rooms one'
    missingBaseline = 'one expected one record matching  OK configuration keys match the release inventory'
    oldMapInventory = 'one expected one record matching  config keys=133 advanced=127'
    extraMapPlugin = 'one expected one record matching  reports local='
    retiredManualRoom = 'Unexpected manual rooms one'
    oldFloodedName = 'Wrong display one-choice-combined-16 ChoiceValue=Map/Sinking Bistro'
    wrongCheckCount = 'one expected one record matching  PASS checks='
}
# First visit and first step back from that room.
$manualStepMap = @{ 7 = @(13, 22); 18 = @(14, 21); 20 = @(15, 20); 21 = @(16, 19); 23 = @(17, 18) }
foreach ($roomId in $manualStepMap.Keys) {
    $forward, $backward = $manualStepMap[$roomId]
    $expectedErrors["manualCode-$roomId"] = "one expected one record matching  OK manual room $roomId code "
    $expectedErrors["manualLayout-$roomId"] = $expectedErrors["manualCode-$roomId"]
    $expectedErrors["manualNote-$roomId"] = "Wrong layout labels host-choice-combined-$forward"
    $expectedErrors["manualLanguage-$roomId"] = "Untranslated row one-choice-combined-$forward"
    $expectedErrors["manualBack-$roomId"] = "Wrong display one-choice-combined-$backward"
    $expectedErrors["manualScreen-$roomId"] = "one expected one record matching  map stage=choice-combined-$forward "
}

function Test-LobbySample([string]$Mode, [string]$Fault) {
    $token = 'lobby17_' + [guid]::NewGuid().ToString('N')
    $faultRoom = if ($Fault -cmatch '^manual\w+-(\d+)$') { [int]$Matches[1] } else { 0 }
    $full = "ratlab.advanced=$version|ratlab.api=$version|ratlab.config=$version|ratlab.qol=$version"
    $maps = $Mode -ceq 'maps'
    if ($maps) { $full += "|ratlab.rooms=$version" }
    $guest = if ($Mode -ceq 'missing') { "ratlab.api=$version|ratlab.config=$version" } else { $full }
    $status = if ($Mode -ceq 'missing') { 'missing' } else { 'match' }
    $cfg = if ($Mode -ceq 'missing') { '' } else { 'ratlab.advanced.cfg:1:AB|ratlab.qol.cfg:1:CD' }
    if ($Fault -eq 'unexpectedConfig') { $cfg = 'ratlab.advanced.cfg:1:AB' }
    if ($maps) { $cfg += '|ratlab.rooms.cfg:1:EF' }

    $stages = @('before','on','restored','FighterTugs-increased','FighterTugs-restored')
    $writes = @(Get-FixRoleWrite 'cloak' 'Enabled' 'Chef' 'Cloak') * 2
    $writes += @(Get-FixRoleWrite 'fighter' 'escape' 'Skills' 'FighterTugs') * 2
    foreach ($key in 'CageCheck','CageHunger','PoisonTraps','PoisonAlarm','FastPoison','MoveEmptyCage',
        'Wisp','Tarot','Gambler',
        'ExpandedGoals','GoalOvens','GoalToilets','GoalHeist','GoalPaper','GoalRelight','GoalFlour','GoalNapkins',
        'ShuffleGoals','RandomPhone') {
        $stages += "$key-changed","$key-restored"
        $w = switch ($key) {
            'Wisp' { Get-FixRoleWrite 'wisp' 'Enabled' 'Rats' 'Wisp' }
            'Tarot' { Get-FixRoleWrite 'tarot' 'Enabled' 'Rats' 'Tarot' }
            'Gambler' { Get-FixRoleWrite 'gambler' 'Enabled' 'Chef' 'Gambler' }
            default { "ratlab.advanced/Match/$key" }
        }
        $writes += @($w) * 2
    }

    $choices = @{}
    $stateFor = @{}
    $browseFor = @{}
    $browseSteps = @(
        '桌间隔断< 00003 0 Screen', '桌间隔断> 00000 0 Screen', '餐厅布局< 30000 0 Mode',
        '房间布局< 30600 0 Layout', '房间布局> 30000 0 Layout', '餐厅布局> 00000 0 Mode',
        '地图来源< 20000 0 Mode', '拼房地图< 20040 0 Drawing', '拼房地图> 20000 0 Drawing',
        '地图来源> 00000 0 Mode', '餐厅布局> 111000 0 Room,Mode', '餐厅布局> 117000 0 Room',
        'open 117000 1 -', '地图< 123000 2 Room', '地图> 117000 1 Room',
        'next 117000 2 -', 'next 117000 1 -',
        'close 117000 0 -', 'open 117000 1 -', 'pick5 121000 0 Room',
        'open 121000 1 -', '地图> 123000 2 Room', 'pick6 123000 0 -',
        'open 123000 2 -', '地图< 121000 1 Room', 'next 121000 2 -',
        'pick6 123000 0 Room', 'open 123000 2 -',
        '餐厅布局< 111000 0 Room', '餐厅布局> 123000 0 Room', '餐厅布局> 10000 0 Room',
        '扩建房间< 16000 0 Room', '扩建房间> 10000 0 Room', '餐厅布局> 30000 0 Mode',
        '餐厅布局> 00000 0 Mode', '餐厅布局> 111000 0 Room,Mode', '餐厅布局> 123000 0 Room',
        'open 123000 2 -', '地图来源> 223000 0 Mode', '地图来源< 023000 0 Mode',
        '餐厅布局> 111000 0 Room,Mode', '餐厅布局> 123000 0 Room', 'open 123000 2 -',
        'next 123000 1 -', 'pick1 117000 0 Room', '餐厅布局> 10000 0 Room',
        '餐厅布局> 30000 0 Mode', '餐厅布局> 00000 0 Mode'
    )
    foreach ($state in 'tasks-only','neither','roles-only','combined') {
        $stages += $state
        $writes += 'ratlab.advanced/Match/' + $(if ($state -in 'tasks-only','roles-only') { 'Enabled' } else { 'Tasks' })
        if ($state -ceq 'neither') {
            $writes += 'ratlab.advanced/Match/FastPoison','ratlab.advanced/Match/PoisonAlarm','ratlab.advanced/Match/Traps',
                'ratlab.advanced/Match/Tasks','ratlab.advanced/Match/Enabled','ratlab.qol/Room/Players'
            $writes += @('ratlab.qol/Room/Players') * 4
            $writes += 'ratlab.advanced/Match/Traps','ratlab.advanced/Match/PoisonAlarm','ratlab.advanced/Match/FastPoison',
                'ratlab.advanced/Match/Enabled','ratlab.advanced/Match/Tasks'
        }
        if (!$maps) { continue }
        $sequence = @('111000','117000','10000')
        $keys = @('Room,Mode','Room','Room')
        if ($state -eq 'neither') {
            foreach ($room in 1..6 + 5..0) { $sequence += "1$($room)000"; $keys += 'Room' }
        }
        $sequence += '30000'; $keys += 'Mode'
        if ($state -eq 'neither') {
            foreach ($layout in 1..6 + 5..0) { $sequence += "30$($layout)00"; $keys += 'Layout' }
        }
        $sequence += '20000'; $keys += 'Mode'
        if ($state -eq 'neither') {
            foreach ($drawing in 1..4 + 3..0) { $sequence += "200$($drawing)0"; $keys += 'Drawing' }
        }
        $sequence += '00000'; $keys += 'Mode'
        if ($state -eq 'combined') {
            foreach ($screenId in 1,2,3,2) { $sequence += "0000$screenId"; $keys += 'Screen' }
            $sequence += '111002'; $keys += 'Room,Mode'
            foreach ($room in $quickRooms + $quickRooms[($quickRooms.Count - 2)..0] + 11) {
                $sequence += "1$($room)002"; $keys += 'Room'
            }
            foreach ($kind in 0,2,0,1) { $sequence += "$($kind)11002"; $keys += 'Mode' }
            $sequence += '117002','10002'; $keys += 'Room','Room'
            foreach ($screenId in 1,0,1,2) { $sequence += "1000$screenId"; $keys += 'Screen' }
            foreach ($room in 1..6) { $sequence += "1$($room)002"; $keys += 'Room' }
            $sequence += '36002','10002','30002','20002','00002','00001','00000'
            $keys += 'Mode','Room,Mode','Mode','Mode','Mode','Screen','Screen'
            foreach ($step in $browseSteps) {
                $inputKey,$values,$page,$changes = $step.Split(' ')
                $sequence += $values
                $keys += $changes
                $browseFor["choice-combined-$($sequence.Count)"] = $step
            }
        }
        for ($i=0;$i -lt $sequence.Count;$i++) {
            $name = "choice-$state-$($i+1)"
            $stages += $name
            $choices[$name] = $sequence[$i]
            $stateFor[$name] = $state
            if ($keys[$i] -cne '-') {
                foreach ($setting in $keys[$i].Split(',')) { $writes += "ratlab.rooms/Match/$setting" }
            }
        }
    }
    $stages += 'balance-guess','balance-row-reset','balance-entry-reset','balance-warden-default',
        'balance-fighter-default','balance-gunslinger-default','balance-restored'
    $gamblerCdWrite = Get-FixRoleWrite 'gambler' 'cooldown' 'Skills' 'GambleCooldown'
    $gamblerTimeWrite = Get-FixRoleWrite 'gambler' 'time' 'Skills' 'GambleSeconds'
    $wardenDurWrite = Get-FixRoleWrite 'scarecrow' 'duration' 'Skills' 'Scarecrow'
    $fighterEscWrite = Get-FixRoleWrite 'fighter' 'escape' 'Skills' 'FighterTugs'
    $duelStunWrite = Get-FixRoleWrite 'gunslinger' 'stun' 'Skills' 'DuelStunTenths'
    $writes += $gamblerCdWrite,$gamblerTimeWrite,$gamblerTimeWrite,$gamblerCdWrite,
        $wardenDurWrite,$wardenDurWrite,$wardenDurWrite,
        $fighterEscWrite,$fighterEscWrite,$duelStunWrite
    $writes += @($duelStunWrite) * 15

    $stages += 'odds-zero','odds-pair','odds-release','odds-restored'
    foreach ($card in 'Death','Death','Angel','Death','Angel') { $writes += "ratlab.advanced/Tarot/$card" }

    Set-Content -LiteralPath "$dir/$token-permit" -Encoding ascii -Value $Mode
    [IO.File]::WriteAllText("$dir/$token-one-config-before.txt",$cfg)
    [IO.File]::WriteAllText("$dir/$token-one-config-after.txt",$(if ($Fault -eq 'disk') { 'altered' } else { $cfg }))

    foreach ($role in 'host','one') {
        $isHost = $role -ceq 'host'
        $inEnglish = !$isHost
        $installed = $isHost -or $Mode -cne 'missing'
        $english = !$isHost -and $installed
        $local = if ($isHost) { $full } else { $guest }
        $screen = if ($isHost) { 'LobbySettingsScreen readonly=False' } else { 'PauseScreen readonly=True' }
        $toggleKind = if ($isHost) { 'Toggle' } else { 'Value' }
        $headKind = if ($isHost) { 'Head' } else { 'HeadValue' }
        $itemKind = if ($isHost) { 'Item' } else { 'ItemValue' }
        $toggle = if ($isHost) { '关闭','开启' } else { 'Off','On' }
        $tabCount = if ($maps) { 'six' } else { 'five' }

        function Make-MatchView([string]$Name, [bool]$RolesOn, [bool]$TasksOn, [int]$Timing = 1, [int]$Hunger = 1,
            [int]$Traps = 0, [int]$PoisonTraps = 1, [int]$Alarm = 0, [int]$Fast = 0, [int]$Players = 12, [bool]$Challenge = $false) {
            $tab = Get-LobbyBoardText 'api:tab.match' $inEnglish
            $same = Get-LobbyApiText 'match' $inEnglish
            $miss = Get-LobbyApiText 'missing' $inEnglish
            $fStatus = (Get-LobbyApiText 'header' $inEnglish @(2,2)) + ' · ' + $(if ($Mode -ceq 'missing') { "$miss 1" } else { $same })
            $previewKey = if ($Challenge) { 'home.challenge' } elseif ($RolesOn) { 'rats.draw,1,0' } else { 'rats.off' }
            $items = @(
                "Tab=$tab",
                "$headKind=$(Get-LobbyLabel 'host.enabled' $english)/$($toggle[[int]$RolesOn])",
                "$toggleKind=$(Get-LobbyLabel 'host.fill' $english)/$($toggle[1])",
                "Note=$(Get-LobbyLabel $previewKey $english)",
                "$headKind=$(Get-LobbyLabel 'host.tasks' $english)/$($toggle[[int]$TasksOn])",
                $(if ($isHost) { "Step=$(Get-LobbyLabel 'room.limit')/-/$Players/+" } else { "Value=$(Get-LobbyLabel 'room.limit' $english)/$Players" }),
                "$toggleKind=$(Get-LobbyLabel 'host.cage-check' $english)/$($toggle[$Timing])",
                "$toggleKind=$(Get-LobbyLabel 'host.cage-hunger' $english)/$($toggle[$Hunger])",
                "$toggleKind=$(Get-LobbyLabel 'host.traps' $english)/$($toggle[$Traps])",
                "$toggleKind=$(Get-LobbyLabel 'host.poison-traps' $english)/$($toggle[$PoisonTraps])"
            )
            if ($PoisonTraps -or ($Fault -ceq 'poisonTimerLeaked' -and !$isHost -and $Name -ceq 'PoisonTraps-changed')) {
                $psLabel = Get-LobbyLabel 'trap.poison-seconds' $english
                $items += if ($isHost) { "Step=$psLabel/-/45/+" } else { "Value=$psLabel/45" }
            }
            $items += "$toggleKind=$(Get-LobbyLabel 'host.poison-alarm' $english)/$($toggle[$Alarm])",
                "$toggleKind=$(Get-LobbyLabel 'host.fast-poison' $english)/$($toggle[$Fast])",
                "Status=$fStatus"
            "view=$Name active=[$($items -join ' | ')]"
        }

        function Make-TasksView([string]$Name, [int]$Pool = 1, [int]$Sites = 1, [int]$Ovens = 1, [int]$Toilets = 1,
            [int]$Heist = 1, [int]$Paper = 1, [int]$Relight = 1, [int]$Flour = 1, [int]$Napkins = 1,
            [int]$Phone = 1, [bool]$En = $english) {
            $t = if ($isHost -or $Name -ceq 'tasks-zh') { '关闭','开启' } else { 'Off','On' }
            $tabEn = $inEnglish -and $Name -cne 'tasks-zh'
            $items = @(
                "Tab=$(Get-LobbyBoardText 'api:tab.tasks' $tabEn)",
                "$headKind=$(Get-LobbyLabel 'host.expanded-goals' $En)/$($t[$Pool])",
                "$toggleKind=$(Get-LobbyLabel 'pool.ovens' $En)/$($t[$Ovens])",
                "$toggleKind=$(Get-LobbyLabel 'pool.toilets' $En)/$($t[$Toilets])",
                "$toggleKind=$(Get-LobbyLabel 'pool.heist' $En)/$($t[$Heist])",
                "$toggleKind=$(Get-LobbyLabel 'pool.paper' $En)/$($t[$Paper])",
                "$toggleKind=$(Get-LobbyLabel 'pool.relight' $En)/$($t[$Relight])",
                "$toggleKind=$(Get-LobbyLabel 'pool.flour' $En)/$($t[$Flour])",
                "$toggleKind=$(Get-LobbyLabel 'pool.napkins' $En)/$($t[$Napkins])",
                "$headKind=$(Get-LobbyLabel 'host.goals' $En)/$($t[$Sites])",
                "$toggleKind=$(Get-LobbyLabel 'map.walls' $En)/$($t[1])",
                "$toggleKind=$(Get-LobbyLabel 'map.equipment' $En)/$($t[1])",
                "$toggleKind=$(Get-LobbyLabel 'map.safe' $En)/$($t[1])",
                "$toggleKind=$(Get-LobbyLabel 'host.ritual' $En)/$($t[1])",
                "$toggleKind=$(Get-LobbyLabel 'host.random-phone' $En)/$($t[$Phone])",
                "$toggleKind=$(Get-LobbyLabel 'host.lock' $En)/$($t[1])"
            )
            "view=$Name active=[$($items -join ' | ')]"
        }

        function Make-CommonView([string]$Name, [int]$Move = 1, [bool]$En = $english) {
            $t = if ($isHost -or $Name -ceq 'common-zh') { '关闭','开启' } else { 'Off','On' }
            $items = @(
                "Pane=$(Get-LobbyLabel 'page.common' $En)",
                "$toggleKind=$(Get-LobbyLabel 'host.carry' $En)/$($t[1])",
                "$toggleKind=$(Get-LobbyLabel 'host.cage' $En)/$($t[$Move])",
                "$toggleKind=$(Get-LobbyLabel 'host.task-kick' $En)/$($t[1])",
                "Note=$(Get-LobbyLabel 'chef.task-kick' $En)",
                "Head=$(Get-LobbyLabel 'page.cooldowns' $En)"
            )
            foreach ($entry in @('skill.cage-cd',60),@('skill.chef-cd',30)) {
                $lbl = Get-LobbyLabel $entry[0] $En
                $items += if ($isHost) { "Step=$lbl/-/$($entry[1])/+" } else { "Value=$lbl/$($entry[1])" }
            }
            "view=$Name active=[$($items -join ' | ')]"
        }

        function Make-RolePane([string]$Name, [string]$RoleKey, [bool]$Rat, [string]$NoteTag, [object[]]$Sliders, [bool]$En = $english) {
            if ($Sliders.Count -gt 0 -and $Sliders[0] -is [string]) { $Sliders = @(,$Sliders) }
            $items = @("Pane=$(Get-LobbyLabel (Get-FixRoleTitleTag $RoleKey $Rat) $En)")
            if ($NoteTag) { $items += "Note=$(Get-LobbyLabel $NoteTag $En)" }
            foreach ($s in $Sliders) {
                $lbl = Get-LobbyLabel $s[0] $En
                $items += if ($isHost) { "Step=$lbl/-/$($s[1])/+" } else { "Value=$lbl/$($s[1])" }
            }
            "view=$Name active=[$($items -join ' | ')]"
        }

        function Make-TarotPane([string]$Name, [string]$Sample = 'odds-restored', [bool]$En = $english) {
            $values = Get-FixtureTickets $Sample
            $cdLbl = Get-LobbyLabel 'tarot:tarot.cooldown' $En
            $items = @(
                "Pane=$(Get-LobbyLabel 'tarot:tarot' $En)",
                "Note=$(Get-LobbyLabel 'tarot:tarot.note' $En)",
                $(if ($isHost) { "Step=$cdLbl/-/30/+" } else { "Value=$cdLbl/30" })
            )
            if ($isHost) { $items += "Button=$(Get-LobbyLabel 'odds.reset')" }
            $items += "Note=$(Get-LobbyLabel 'odds.help' $En)"
            foreach ($group in $chanceGroups.Keys) {
                $items += "Head=$(Get-LobbyLabel "page.odds-$group" $En)"
                $items += "Note=$(Get-LobbyLabel "odds.free,$($values.free)" $En)"
                foreach ($card in $chanceGroups[$group].Split(' ')) {
                    $lbl = Get-LobbyLabel "tarot:$card.name" $En
                    $amt = $values[$card]
                    $items += if ($isHost) { "Step=$lbl/-/$amt/+" } else { "Value=$lbl/$amt" }
                    if ($isHost -and (($card -ceq 'death' -and $Sample -cin 'odds-zero','odds-pair') -or
                        ($card -ceq 'angel' -and $Sample -cin 'odds-pair','odds-release'))) {
                        $items += "Button=$($catalog['odds.release'][0] -f $lbl)"
                    }
                }
            }
            "view=$Name active=[$($items -join ' | ')]"
        }

        $rows = @(
            "boot token=$token mode=$Mode batch=True loopback=127.0.0.1:27841",
            'OK temporary language','OK offline silent isolated','OK channel ratlab.lobby.4','OK native names host and one',
            "reports local=$local host=$full one=$guest",
            'OK visible lobby note',
            "f8 screen=$screen",
            "roster host=match one=$status names=host,one version=$version",
            'OK host module details','OK guest module details',
            "OK $tabCount board tabs",'OK brand identifies access','OK footer status matches reports',
            'OK footer reports twelve preset overrides','OK board fits inside screen without truncated rows',
            'OK board resets replace retired balance button','OK balance preset restored',
            'OK tarot chance pages keep the preset','OK independent tarot edit odds-one','OK tarot chances fully restored',
            'OK tasks sheet layout and order','OK all room rules restored',
            'OK fighter four settings and ten presses','OK fighter presses restored',
            'OK disabled wisp opens without enabling','OK disabled magician opens without enabling',
            'OK disabled gunslinger opens without enabling','OK disabled exiler opens without enabling',
            'OK tarot details keep the preset','OK gambler details keep the preset',
            'OK rats magician off','OK chef skills scarecrow 13','OK eight chef styles and cloak off',
            'OK left details never toggle or write','OK chef cloak on','OK chef cloak restored',
            'OK match tab reset visible on host only','OK isolated match tab reset',
            'OK f8 closed and note restored','OK wall shows Use prompt','OK wall Use opened correct panel',
            'OK lobby state released','OK profile still isolated'
        )
        if ($isHost) { $rows += 'OK first reset click only arms confirmation' }

        # Players tab views & classifier checks
        $self = ' · ' + (Get-LobbyApiText 'you' $inEnglish)
        $ownerName = 'host · ' + (Get-LobbyApiText 'host' $inEnglish) + $(if ($isHost) { $self } else { '' })
        $peerName = 'one' + $(if ($isHost) { '' } else { $self })
        $sameText = Get-LobbyApiText 'match' $inEnglish
        $missText = Get-LobbyApiText 'missing' $inEnglish
        $fStatus = (Get-LobbyApiText 'header' $inEnglish @(2,2)) + ' · ' + $(if ($Mode -ceq 'missing') { "$missText 1" } else { $sameText })
        foreach ($kind in 'match','absent','missing','mismatch','both') {
            $reason = switch ($kind) {
                'absent' { Get-LobbyApiText 'unknown' $inEnglish }
                'missing' { Get-LobbyApiText 'missing' $inEnglish }
                'mismatch' { Get-LobbyApiText 'mismatch' $inEnglish }
                'both' { Get-LobbyApiText 'missing' $inEnglish; Get-LobbyApiText 'mismatch' $inEnglish }
            }
            $totals = if ($reason) { ($reason | ForEach-Object { "$_ 1" }) -join ' · ' } else { '-' }
            $peers = if ($reason) { ($reason | ForEach-Object { "$_ 1 (one)" }) -join ' · ' } else { '-' }
            $rows += "OK classified report $kind","classification case=$kind root=[$totals] roster=[$peers]"
        }
        $rows += 'OK classification kept the live reports and roster'
        $peerMark = if ($Mode -ceq 'missing') { '!' } else { '✓' }
        foreach ($person in 'host','one') {
            $first = $person -ceq 'host'
            $paneName = if ($first) { $ownerName } else { $peerName }
            $rep = if ($first) { $full } else { $guest }
            $sum = if ($first -or $Mode -cne 'missing') { $sameText } else { "$missText $(Get-LobbyModuleName 'ratlab.advanced' $inEnglish)" }
            $notes = @("Note=$sum") + @(foreach ($part in $full.Split('|')) {
                $cap = Get-LobbyModuleName ($part.Split('=')[0]) $inEnglish -Details
                $val = if ($rep.Split('|') -ccontains $part) { $version } else { $missText }
                "Note=$cap    $val"
            })
            $rows += "view=players-$person active=[Tab=$(Get-LobbyBoardText 'api:tab.players' $inEnglish) | Item=$ownerName/✓ | Item=$peerName/$peerMark | Pane=$paneName | $($notes -join ' | ') | Status=$fStatus]"
        }

        if ($installed) {
            $rows += if ($isHost) { 'preset fighter=10 duelStun=30' } else { 'preset fighter=6 duelStun=15' }
            $rows += "OK channel $advancedChannel",'OK fighter default 8 and range 2 to 30','OK Scarecrow default 15 and range 1 to 20',
                'OK DuelStunTenths default 15 and range 5 to 100',
                $RatLabLayout,'OK medium uses role ghost press and choice retired action','OK bowl effect 23','OK tarot is support 14 and gambler is style 8',
                'OK TarotCooldown default 30 and range 10 to 120','OK GambleRange default 6 and range 2 to 12',
                'OK GambleSeconds default 6 and range 2 to 10','OK GambleCooldown default 30 and range 15 to 120',
                'OK gun recall default 90 and range 30 to 180','OK MoleSwapTenths default 30 and range 10 to 100',
                'OK ScoutRest default 6 and range 0 to 60','OK SpiritRest default 0 and range 0 to 60',
                'OK eleven mouse jobs, eight chef styles, poison alarm and FillRoles default on','OK wisp is ranger 13',
                'OK both root switches default on','OK cage timing defaults on','OK ritual scaling not bound',
                'OK traps and poison traps default on','OK PoisonSeconds default 45 and range 20 to 90',
                'OK quick poisoning defaults on','OK quick poisoning flag 32, poison traps 64, task kick 128, paper 256, all features 511',
                'OK chef task kick defaults on',
                'OK fifteen tarot chances default auto and range -1 to 100','OK cage timing flag 16',
                'OK snare prompt 24, warden ends 25 and holds 26','OK random phone number defaults on',
                'OK cage hunger defaults on','OK move empty cage defaults on',
                'OK seven goals and task lock default on and old settings unbound'
        }
        $rows += 'OK exact configuration inventory'
        $rows += if (!$installed) { 'config keys=0 advanced=0 numeric=0 hostOnly=0 rats=0 styles=0' }
            elseif ($maps) { 'config keys=133 advanced=127 numeric=65 hostOnly=1 rats=11 styles=8' }
            else { 'config keys=130 advanced=127 numeric=65 hostOnly=1 rats=11 styles=8' }

        $source = if ($isHost) { 'zh source=host' } elseif ($english) { 'en source=local' } else { 'zh source=fallback' }
        $rows += "labels language=$source readonly=$(!$isHost)"
        $rows += Make-MatchView match $true $true
        $rows += Make-TasksView tasks
        $rows += Make-CommonView common 1
        $rows += "view=rats active=[Tab=$(Get-LobbyBoardText 'api:tab.rats' $inEnglish) | Count=$(Get-LobbyBoardText 'config:board.in-play' $inEnglish @(9,11)) | $itemKind=$(Get-LobbyLabel 'wisp:wisp' $english)/$($toggle[0]) | $itemKind=$(Get-LobbyLabel 'magician:magician' $english)/$($toggle[0]) | $itemKind=$(Get-LobbyLabel 'tarot:tarot' $english)/$($toggle[1])]"
        $rows += "view=chef active=[Tab=$(Get-LobbyBoardText 'api:tab.chef' $inEnglish) | Count=$(Get-LobbyBoardText 'config:board.in-play' $inEnglish @(5,8)) | Item=$(Get-LobbyLabel 'page.common' $english) | $itemKind=$(Get-LobbyLabel 'listen:listen' $english)/$($toggle[1]) | $itemKind=$(Get-LobbyLabel 'scarecrow:scarecrow' $english)/$($toggle[1]) | $itemKind=$(Get-LobbyLabel 'cloak:cloak' $english)/$($toggle[0]) | $itemKind=$(Get-LobbyLabel (Get-FixRoleTitleTag 'gunslinger' $false) $english)/$($toggle[0]) | $itemKind=$(Get-LobbyLabel 'exile:exile' $english)/$($toggle[0]) | $itemKind=$(Get-LobbyLabel 'gambler:gambler' $english)/$($toggle[1])]"
        $rows += Make-RolePane trickster 'trickster' $true '' @(@('trickster:trickster.cooldown',30),@('trickster:trickster.boost',3),@('trickster:trickster.decoy','3.0'),@('trickster:trickster.acceleration',35))
        $rows += Make-RolePane fighter 'fighter' $true 'fighter:fighter.note' @(@('fighter:fighter.cooldown',45),@('fighter:fighter.stamina',4),@('fighter:fighter.escape',10),@('fighter:fighter.stun','1.0'))
        $rows += Make-RolePane puppeteer 'puppeteer' $true 'puppeteer:puppeteer.note' @(@('puppeteer:puppeteer.cooldown',20),@('puppeteer:puppeteer.cost',5),@('puppeteer:puppeteer.drain','1.0'))
        $rows += Make-RolePane scout 'scout' $true 'scout:scout.note' @(@('scout:scout.reserve',4),@('scout:scout.rest',6),@('scout:scout.refill',6))
        $rows += Make-RolePane wisp 'wisp' $true 'wisp:wisp.note' @(@('wisp:wisp.opacity',10))
        $rows += Make-RolePane medium 'medium' $true 'medium:medium.note' @(@('medium:medium.reserve',16),@('medium:medium.rest',0),@('medium:medium.refill',3))
        $rows += Make-RolePane magician 'magician' $true '' @(@('magician:magician.cooldown',20),@('magician:magician.cost',15))
        $rows += Make-TarotPane tarot
        $rows += Make-TarotPane odds
        $rows += Make-RolePane echo 'listen' $false 'listen:listen.note' @(@('listen:listen.warning','0.5'),@('listen:listen.scan','2.5'),@('listen:listen.marker','1.5'),@('listen:listen.follow-window',6),@('listen:listen.cast','0.4'),@('listen:listen.root','1.2'),@('listen:listen.extra-cd',5))
        $wardenSteps = @(@('scarecrow:scarecrow.duration',13),@('scarecrow:scarecrow.patrol-speed','1.6'),@('scarecrow:scarecrow.patrol-chase','2.8'),@('scarecrow:scarecrow.recall-windup','0.8'))
        $rows += Make-RolePane warden 'scarecrow' $false 'scarecrow:scarecrow.note' $wardenSteps
        $rows += Make-RolePane shepherd 'shepherd' $false 'shepherd:shepherd.note' @(@('shepherd:shepherd.swap','3.0'),@('shepherd:shepherd.boost',25))
        $rows += Make-RolePane hunter 'hunter' $false 'hunter:hunter.note' @(@('hunter:hunter.time',20),@('hunter:hunter.speed',25),@('hunter:hunter.pressure',15),@('hunter:hunter.interval','3.0'),@('hunter:hunter.marker','1.5'))
        $rows += Make-RolePane gunslinger 'gunslinger' $false 'gunslinger:gunslinger.note' @(@('gunslinger:gunslinger.time',10),@('gunslinger:gunslinger.shots',4),@('gunslinger:gunslinger.stun','3.0'),@('gunslinger:gunslinger.recall-cooldown',90))
        $rows += Make-RolePane exile 'exile' $false 'exile:exile.note' @(@('exile:exile.time',30),@('exile:exile.cost',20),@('exile:exile.ring','2.0'),@('exile:exile.stay','0.5'))
        $rows += Make-RolePane gambler 'gambler' $false 'gambler:gambler.note' @(@('gambler:gambler.cooldown',30),@('gambler:gambler.range',6),@('gambler:gambler.time',6))
        $rows += Make-RolePane phantom 'cloak' $false 'cloak:cloak.note' @(@('cloak:cloak.cooldown',8),@('cloak:cloak.enter','1.5'),@('cloak:cloak.exit','1.5'),@('cloak:cloak.slow',65),@('cloak:cloak.speed',30))

        if ($english) {
            $rows += Make-TarotPane odds-zh 'odds-restored' $false
            $rows += Make-TarotPane odds-en 'odds-restored' $true
            $rows += Make-TasksView tasks-zh -En $false
            $rows += Make-TasksView tasks-en -En $true
            $rows += Make-CommonView common-zh 1 $false
            $rows += Make-CommonView common-en 1 $true
            $rows += Make-RolePane warden-zh 'scarecrow' $false 'scarecrow:scarecrow.note' $wardenSteps $false
            $rows += Make-RolePane warden-en 'scarecrow' $false 'scarecrow:scarecrow.note' $wardenSteps $true
            $rows += Make-RolePane gambler-zh 'gambler' $false 'gambler:gambler.note' @(@('gambler:gambler.cooldown',30),@('gambler:gambler.range',6),@('gambler:gambler.time',6)) $false
            $rows += Make-RolePane gambler-en 'gambler' $false 'gambler:gambler.note' @(@('gambler:gambler.cooldown',30),@('gambler:gambler.range',6),@('gambler:gambler.time',6)) $true
            foreach ($page in 'odds','tasks','common','warden','gambler') {
                $rows += "OK guest language switched without editing host or guest values $page"
            }
        }

        if ($maps) {
            $rows += "OK channel ratlab.rooms.7.$version",'OK host drawing navigation preserves selections',
                'OK configuration keys match the release inventory',
                'OK random overhaul draw 0 code 26','OK random overhaul draw 2 code 27','OK random overhaul draw 3 code 29',
                'OK random overhaul draw 4 code 30','OK random overhaul draw 5 code 32',
                'OK shuffled furniture draw 0 code 17 layout 1','OK shuffled furniture draw 1 code 18 layout 2',
                'OK shuffled furniture draw 2 code 19 layout 3','OK shuffled furniture draw 3 code 20 layout 4',
                'OK shuffled furniture draw 4 code 21 layout 8','OK shuffled furniture draw 5 code 22 layout 9',
                'OK shuffled furniture draw 6 code 23 layout 11','OK shuffled furniture draw 7 code 24 layout 12',
                'OK shuffled furniture draw 8 code 25 layout 13','OK shuffled furniture draw 9 code 31 layout 16',
                'OK manual room 17 code 26 layout 15','OK manual room 7 code 17 layout 1',
                'OK manual room 18 code 27 layout 17',
                'OK manual room 20 code 29 layout 22','OK manual room 21 code 30 layout 23',
                'OK manual room 23 code 32 layout 24'
        }

        $rootDigests = @{}
        foreach ($stage in $stages) {
            $chanceBlock = if ($fixtureOdds.ContainsKey($stage)) { $fixtureOdds[$stage] } else { $fixtureOdds['odds-restored'] }
            $bit = if ($stage -ceq 'on') { 1 } else { 0 }
            $shuffle = [int]($stage -cne 'ShuffleGoals-changed')
            $phone = [int]($stage -cne 'RandomPhone-changed')
            $timing = [int]($stage -cne 'CageCheck-changed')
            $pool = [int]($stage -cne 'ExpandedGoals-changed')
            $ovens = [int]($stage -cne 'GoalOvens-changed')
            $toilets = [int]($stage -cne 'GoalToilets-changed')
            $heist = [int]($stage -cne 'GoalHeist-changed')
            $paper = [int]($stage -cne 'GoalPaper-changed')
            $relight = [int]($stage -cne 'GoalRelight-changed')
            $flour = [int]($stage -cne 'GoalFlour-changed')
            $napkins = [int]($stage -cne 'GoalNapkins-changed')
            $poisonTraps = [int]($stage -cne 'PoisonTraps-changed')
            $poison = [int]($stage -ceq 'PoisonAlarm-changed')
            $fast = [int]($stage -ceq 'FastPoison-changed')
            $cageHunger = [int]($stage -cne 'CageHunger-changed')
            $moveCage = [int]($stage -cne 'MoveEmptyCage-changed')
            $wisp = [int]($stage -ceq 'Wisp-changed')
            $tarot = [int]($stage -cne 'Tarot-changed')
            $gambler = [int]($stage -cne 'Gambler-changed')

            $presses = if ($stage -ceq 'FighterTugs-increased') { 12 }
                elseif ($stage -ceq 'balance-fighter-default' -and $Fault -cne 'wrongBalanceFighter') { 8 }
                elseif ($stage -ceq 'balance-restored' -and $Fault -ceq 'staleBalanceRestored') { 8 } else { 10 }
            $wardenDur = if ($stage -ceq 'balance-warden-default' -and $Fault -cne 'wrongBalanceWarden') { 15 } else { 13 }
            $gamblerCd = if ($stage -cin 'balance-guess','balance-row-reset' -or ($stage -ceq 'balance-entry-reset' -and $Fault -ceq 'wrongBalanceEntryReset')) { 31 } else { 30 }
            $gamblerTime = if ($stage -ceq 'balance-guess' -or ($stage -ceq 'balance-row-reset' -and $Fault -ceq 'wrongBalanceRowReset')) { 7 } else { 6 }
            $duelStun = if ($stage -ceq 'balance-gunslinger-default' -and $Fault -cne 'wrongBalanceGunslinger') { 15 } else { 30 }
            $duelText = if ($duelStun -eq 15) { '1.5' } else { '3' }

            $state = if ($choices.ContainsKey($stage)) { $stateFor[$stage] } else { $stage }
            $roles = $state -cnotin 'tasks-only','neither'
            $tasks = $state -cnotin 'roles-only','neither'
            $selected = '0000'
            $screenId = 0
            $layoutKey = $null

            if ($choices.ContainsKey($stage)) {
                $selected = $choices[$stage].Substring(0,$choices[$stage].Length-1)
                $screenId = [int]::Parse($choices[$stage][-1])
                $roomNumber = [int]$selected.Substring(1,$selected.Length-3)
                $rows += "map stage=$stage mode=$($selected[0]) room=$roomNumber layout=$($selected[-2]) drawing=$($selected[-1]) screen=$screenId readonly=$(!$isHost)",
                    "OK restaurant presets preserved $stage","OK readable map hints $stage","OK named selection $stage","OK matching selection $stage"
                $page = 0
                if ($browseFor.ContainsKey($stage)) {
                    $inputKey,$values,$page,$changes = $browseFor[$stage].Split(' ')
                    $page = [int]$page
                    if ($changes -eq '-') { $rows += "OK browser navigation without edits $stage" }
                    $cnt = if ($changes -eq '-') { 0 } else { $changes.Split(',').Count }
                    $rows += if (!$isHost) { "browser stage=$stage action=observe page=0 writes=0" }
                        else { "browser stage=$stage action=$inputKey page=$page writes=$cnt" }
                }
                $visible = @("Tab=$(Get-LobbyBoardText 'api:tab.maps' $inEnglish)")
                $mapRows = @(Get-FixtureMap $selected $screenId)
                foreach ($row in $mapRows) {
                    $title,$option = $row.Split('|')
                    $name = Get-LobbyLabel $title $english
                    if (!$option) { $visible += "Note=$name"; continue }
                    $lbl = Get-LobbyLabel $option $english
                    if ($english -and $title -ceq 'rooms.map') {
                        if ($Fault -ceq "manualLanguage-$roomNumber") { $lbl = Get-LobbyLabel $option }
                        if ($Fault -ceq "manualBack-$faultRoom" -and $stage -ceq "choice-combined-$($manualStepMap[$faultRoom][1])") {
                            $lbl = Get-LobbyLabel $fixtureLayouts[$faultRoom] $true
                        }
                    }
                    if (!$isHost) { $visible += "ChoiceValue=$name/$lbl" }
                    else {
                        $visible += "Choice=$name/$lbl/</>"
                        if ($title -ceq 'rooms.map') { $visible += Get-FixtureBrowseButtons $page $roomNumber }
                    }
                }
                if ($selected[0] -eq '1' -and $roomNumber -ge 7) {
                    $layoutKey = $fixtureLayouts[$roomNumber]
                    if ($Fault -ceq 'visibleLayoutDivider' -and !$isHost -and $stage -ceq 'choice-tasks-only-2') {
                        $visible += "ChoiceValue=$(Get-LobbyLabel 'rooms.screen' $true)/$(Get-LobbyLabel 'rooms.screen-west' $true)"
                    }
                } elseif ($selected[0] -in '2','3' -and $Fault -ceq 'visibleChallengeDivider' -and !$isHost -and $stage -ceq 'choice-tasks-only-4') {
                    $visible += "ChoiceValue=$(Get-LobbyLabel 'rooms.screen' $true)/$(Get-LobbyLabel 'rooms.screen-west' $true)"
                }
                if ($Fault -ceq 'wrongMapOrder' -and !$isHost -and $stage -ceq 'choice-tasks-only-2') {
                    $visible[2],$visible[3] = $visible[3],$visible[2]
                }
                if ($Fault -ceq 'guestBrowser' -and !$isHost -and $stage -ceq 'choice-tasks-only-2') {
                    $visible += "Button=$(Get-LobbyLabel 'rooms.browse-open' $true)"
                }
                $rows += "view=$stage active=[$($visible -join ' | ')]"
            } elseif ($stage -in 'tasks-only','neither','roles-only','combined') {
                $rows += Make-MatchView $stage $roles $tasks
                $rows += "rules stage=$stage roles=$roles tasks=$tasks readonly=$(!$isHost)",
                    "OK independent root switch $stage","OK matching rules $stage"
                if ($maps) { $rows += "OK initial named map selection $stage","OK original map restored $stage" }
            } elseif ($stage -clike 'odds-*') {
                $rows += "OK independent tarot edit $stage","OK matching tarot chances $stage"
                $rows += Make-TarotPane $stage $stage
            } elseif ($stage -clike 'balance-*') {
                $rows += "OK matching balance $stage"
                if ($stage -ceq 'balance-restored') { $rows += Make-MatchView $stage $true $true }
                else { $rows += "view=$stage active=[Tab=$(Get-LobbyBoardText 'api:tab.chef' $inEnglish)]" }
            } elseif ($stage -clike 'FighterTugs-*') {
                $rows += "OK independent fighter step $stage","OK matching fighter presses $stage"
                $rows += Make-RolePane $stage 'fighter' $true 'fighter:fighter.note' @(@('fighter:fighter.cooldown',45),@('fighter:fighter.stamina',4),@('fighter:fighter.escape',$presses),@('fighter:fighter.stun','1.0'))
            } elseif ($stage -cmatch '-(changed|restored)$') {
                $rows += "OK isolated switch $stage","OK matching switch $stage"
                if ($stage -cmatch '^Goal(Ovens|Toilets|Heist|Paper|Relight|Flour|Napkins)-') {
                    $rows += "OK goal leaves master on $stage"
                    $rows += Make-TasksView $stage $pool $shuffle $ovens $toilets $heist $paper $relight $flour $napkins $phone
                } elseif ($stage -cmatch '^(ExpandedGoals|ShuffleGoals|RandomPhone)-') {
                    $rows += Make-TasksView $stage $pool $shuffle $ovens $toilets $heist $paper $relight $flour $napkins $phone
                } elseif ($stage -clike 'Wisp-*') {
                    $rows += "view=$stage active=[$itemKind=$(Get-LobbyLabel 'wisp:wisp' $english)/$($toggle[$wisp])]"
                } elseif ($stage -clike 'Tarot-*') {
                    $rows += "view=$stage active=[$itemKind=$(Get-LobbyLabel 'tarot:tarot' $english)/$($toggle[$tarot])]"
                } elseif ($stage -clike 'Gambler-*') {
                    $rows += "view=$stage active=[$itemKind=$(Get-LobbyLabel 'gambler:gambler' $english)/$($toggle[$gambler])]"
                } elseif ($stage -clike 'MoveEmptyCage-*') {
                    $rows += Make-CommonView $stage $moveCage
                } elseif ($stage -cmatch '^(CageCheck|CageHunger|PoisonTraps|PoisonAlarm|FastPoison)-') {
                    $rows += Make-MatchView $stage $true $true $timing $cageHunger 0 $poisonTraps $poison $fast
                }
            }

            $challenge = $selected[0] -in '2','3'
            if ($stage -cin 'choice-combined-4','choice-combined-5','choice-combined-6') {
                $rows += Make-MatchView "rules-$stage" $true $true -Challenge:$challenge
                $rows += "OK both presets visible without edits $stage"
            }

            $previewLine = if ($challenge) { "D`t$(Get-LobbyLabel 'home.challenge')`t@home.challenge" }
                elseif ($roles) { "D`t$(Get-LobbyLabel 'rats.draw,1,0')`t@rats.draw,1,0" }
                else { "D`t$(Get-LobbyLabel 'rats.off')`t@rats.off" }
            $taskNote = if ($challenge) { "D`t$(Get-LobbyLabel 'home.challenge')`t@home.challenge" } else { $null }
            $poisonSecLine = if ($poisonTraps) { Get-FixRowN 'trap.poison-seconds' 45 1 45 } else { $null }

            $snapLines = @(
                "P`t`t",
                "P`tratlab.qol`t房间与救援`t@page.qol",
                "P`tratlab.qol/match`t本局`tt=match`t@api:tab.match",
                "P`tratlab.qol/match/room`t",
                (Get-FixRowN 'room.limit' 12 1 16),
                'E',
                "P`tratlab.qol/match/cage`t笼子`t@api:group.cage",
                (Get-FixRowB 'rescue.title' 1 1),
                (Get-FixRowB 'sudoku.title' 1 1),
                'E','E','E',
                "P`tratlab.advanced`t职业与任务`t@page.advanced",
                "P`tratlab.advanced/match`t本局`tt=match`t@api:tab.match",
                "F`tratlab.advanced/match/host.enabled`t职业对抗`t$([int]$roles)`td=1`t@host.enabled",
                (Get-FixRowB 'host.fill' 1 1),
                $previewLine,'E',
                "F`tratlab.advanced/match/host.tasks`t任务异化`t$([int]$tasks)`td=1`t@host.tasks",
                $taskNote,'E',
                "P`tratlab.advanced/match/cage`t笼子`t@api:group.cage",
                (Get-FixRowB 'host.cage-check' $timing 1),
                (Get-FixRowB 'host.cage-hunger' $cageHunger 1),'E',
                "P`tratlab.advanced/match/harm`t受伤和下药`t@api:group.harm",
                (Get-FixRowB 'host.traps' 0 1),
                (Get-FixRowB 'host.poison-traps' $poisonTraps 1),
                $poisonSecLine,
                (Get-FixRowB 'host.poison-alarm' $poison 1),
                (Get-FixRowB 'host.fast-poison' $fast 1),'E','E',

                "P`tratlab.advanced/rats`t老鼠`tt=rats`t@api:tab.rats",
                "F`t$(Get-FixRolePath 'trickster' $true)`t欺诈师`t1`td=1`t@trickster:trickster",
                (Get-FixRowN 'trickster:trickster.cooldown' 30 1 30),
                (Get-FixRowN 'trickster:trickster.boost' 3 1 3),
                (Get-FixRowN 'trickster:trickster.decoy' 30 10 30),
                (Get-FixRowN 'trickster:trickster.acceleration' 35 1 35),'E',
                "F`t$(Get-FixRolePath 'fighter' $true)`t格斗家`t1`td=1`t@fighter:fighter",
                "D`t$(Get-LobbyLabel 'fighter:fighter.note')`t@fighter:fighter.note",
                (Get-FixRowN 'fighter:fighter.cooldown' 45 1 45),
                (Get-FixRowN 'fighter:fighter.stamina' 4 1 4),
                (Get-FixRowN 'fighter:fighter.escape' $presses 1 8),
                (Get-FixRowN 'fighter:fighter.stun' 10 10 10),'E',
                "F`t$(Get-FixRolePath 'puppeteer' $true)`t傀儡师`t1`td=1`t@puppeteer:puppeteer",
                "D`t$(Get-LobbyLabel 'puppeteer:puppeteer.note')`t@puppeteer:puppeteer.note",
                (Get-FixRowN 'puppeteer:puppeteer.cooldown' 20 1 20),
                (Get-FixRowN 'puppeteer:puppeteer.cost' 5 1 5),
                (Get-FixRowN 'puppeteer:puppeteer.drain' 10 10 10),'E',
                "F`t$(Get-FixRolePath 'scout' $true)`t侦察员`t1`td=1`t@scout:scout",
                "D`t$(Get-LobbyLabel 'scout:scout.note')`t@scout:scout.note",
                (Get-FixRowN 'scout:scout.reserve' 4 1 4),
                (Get-FixRowN 'scout:scout.rest' 6 1 6),
                (Get-FixRowN 'scout:scout.refill' 6 1 6),'E',
                "F`t$(Get-FixRolePath 'glider' $true)`t飞鼠`t1`td=1`t@glider:glider",
                "D`t$(Get-LobbyLabel 'glider:glider.note')`t@glider:glider.note",
                (Get-FixRowN 'glider:glider.glide-cost' 18 1 18),
                (Get-FixRowN 'glider:glider.glide-drop' 6 10 6),
                (Get-FixRowN 'glider:glider.glide-speed' 25 1 25),
                (Get-FixRowN 'glider:glider.glide-sprint' 45 1 45),
                (Get-FixRowN 'glider:glider.kick-cost' 25 1 25),'E',
                "F`t$(Get-FixRolePath 'wildcard' $true)`t百变鼠`t1`td=1`t@wildcard:wildcard",
                "D`t$(Get-LobbyLabel 'wildcard:wildcard.note')`t@wildcard:wildcard.note",
                (Get-FixRowN 'wildcard:wildcard.rotation' 30 1 30),'E',
                "F`t$(Get-FixRolePath 'wisp' $true)`t幽影`t$wisp`td=1`t@wisp:wisp",
                "D`t$(Get-LobbyLabel 'wisp:wisp.note')`t@wisp:wisp.note",
                (Get-FixRowN 'wisp:wisp.opacity' 10 1 10),'E',
                "F`t$(Get-FixRolePath 'medium' $true)`t通灵师`t1`td=1`t@medium:medium",
                "D`t$(Get-LobbyLabel 'medium:medium.note')`t@medium:medium.note",
                (Get-FixRowN 'medium:medium.reserve' 16 1 16),
                (Get-FixRowN 'medium:medium.rest' 0 1 0),
                (Get-FixRowN 'medium:medium.refill' 3 1 3),'E',
                "F`t$(Get-FixRolePath 'shaman' $true)`t萨满`t1`td=1`t@shaman:shaman",
                "D`t$(Get-LobbyLabel 'shaman:shaman.note')`t@shaman:shaman.note",
                (Get-FixRowN 'shaman:shaman.cooldown' 90 1 90),
                (Get-FixRowN 'shaman:shaman.stun' 10 10 10),'E',
                "F`t$(Get-FixRolePath 'magician' $true)`t魔术师`t0`td=1`t@magician:magician",
                (Get-FixRowN 'magician:magician.cooldown' 20 1 20),
                (Get-FixRowN 'magician:magician.cost' 15 1 15),'E',
                "F`t$tarotPath`t塔罗师`t$tarot`td=1`t@tarot:tarot",
                "D`t$(Get-LobbyLabel 'tarot:tarot.note')`t@tarot:tarot.note",
                (Get-FixRowN 'tarot:tarot.cooldown' 30 1 30),
                $chanceBlock,'E','E',

                "P`tratlab.advanced/chef`t厨师`tt=chef`t@api:tab.chef",
                "P`tratlab.advanced/chef/page.common`t厨师通用`t@page.common",
                (Get-FixRowB 'host.carry' 1 1),
                (Get-FixRowB 'host.cage' $moveCage 1),
                (Get-FixRowN 'skill.cage-cd' 60 1 60),
                (Get-FixRowB 'host.task-kick' 1 1),
                "D`t$(Get-LobbyLabel 'chef.task-kick')`t@chef.task-kick",
                "P`tratlab.advanced/chef/page.common/page.cooldowns`t基础冷却`t@page.cooldowns",
                (Get-FixRowN 'skill.chef-cd' 30 1 30),'E','E',
                "F`t$(Get-FixRolePath 'listen' $false)`t循声者`t1`td=1`t@listen:listen",
                "D`t$(Get-LobbyLabel 'listen:listen.note')`t@listen:listen.note",
                (Get-FixRowN 'listen:listen.warning' 5 10 5),
                (Get-FixRowN 'listen:listen.scan' 25 10 25),
                (Get-FixRowN 'listen:listen.marker' 15 10 15),
                (Get-FixRowN 'listen:listen.follow-window' 6 1 6),
                (Get-FixRowN 'listen:listen.cast' 4 10 4),
                (Get-FixRowN 'listen:listen.root' 12 10 12),
                (Get-FixRowN 'listen:listen.extra-cd' 5 1 5),'E',
                "F`t$(Get-FixRolePath 'scarecrow' $false)`t守望者`t1`td=1`t@scarecrow:scarecrow",
                "D`t$(Get-LobbyLabel 'scarecrow:scarecrow.note')`t@scarecrow:scarecrow.note",
                (Get-FixRowN 'scarecrow:scarecrow.duration' $wardenDur 1 15),
                (Get-FixRowN 'scarecrow:scarecrow.patrol-speed' 16 10 16),
                (Get-FixRowN 'scarecrow:scarecrow.patrol-chase' 28 10 28),
                (Get-FixRowN 'scarecrow:scarecrow.recall-windup' 8 10 8),'E',
                "F`t$(Get-FixRolePath 'cloak' $false)`t隐行者`t$bit`td=1`t@cloak:cloak",
                "D`t$(Get-LobbyLabel 'cloak:cloak.note')`t@cloak:cloak.note",
                (Get-FixRowN 'cloak:cloak.cooldown' 8 1 8),
                (Get-FixRowN 'cloak:cloak.enter' 15 10 15),
                (Get-FixRowN 'cloak:cloak.exit' 15 10 15),
                (Get-FixRowN 'cloak:cloak.slow' 65 1 65),
                (Get-FixRowN 'cloak:cloak.speed' 30 1 30),'E',
                "F`t$(Get-FixRolePath 'shepherd' $false)`t牧羊人`t1`td=1`t@shepherd:shepherd",
                "D`t$(Get-LobbyLabel 'shepherd:shepherd.note')`t@shepherd:shepherd.note",
                (Get-FixRowN 'shepherd:shepherd.swap' 30 10 30),
                (Get-FixRowN 'shepherd:shepherd.boost' 25 1 25),'E',
                "F`t$(Get-FixRolePath 'hunter' $false)`t追猎者`t1`td=1`t@hunter:hunter",
                "D`t$(Get-LobbyLabel 'hunter:hunter.note')`t@hunter:hunter.note",
                (Get-FixRowN 'hunter:hunter.time' 20 1 20),
                (Get-FixRowN 'hunter:hunter.speed' 25 1 25),
                (Get-FixRowN 'hunter:hunter.pressure' 15 1 15),
                (Get-FixRowN 'hunter:hunter.interval' 30 10 30),
                (Get-FixRowN 'hunter:hunter.marker' 15 10 15),'E',
                "F`t$(Get-FixRolePath 'gunslinger' $false)`t枪手`t0`td=1`t@gunslinger:gunslinger",
                "D`t$(Get-LobbyLabel 'gunslinger:gunslinger.note')`t@gunslinger:gunslinger.note",
                (Get-FixRowN 'gunslinger:gunslinger.time' 10 1 10),
                (Get-FixRowN 'gunslinger:gunslinger.shots' 4 1 4),
                (Get-FixRowN 'gunslinger:gunslinger.stun' $duelStun 10 15),
                (Get-FixRowN 'gunslinger:gunslinger.recall-cooldown' 90 1 90),'E',
                "F`t$(Get-FixRolePath 'exile' $false)`t放逐者`t0`td=1`t@exile:exile",
                "D`t$(Get-LobbyLabel 'exile:exile.note')`t@exile:exile.note",
                (Get-FixRowN 'exile:exile.time' 30 1 30),
                (Get-FixRowN 'exile:exile.cost' 20 1 20),
                (Get-FixRowN 'exile:exile.ring' 20 10 20),
                (Get-FixRowN 'exile:exile.stay' 5 10 5),'E',
                "F`t$(Get-FixRolePath 'gambler' $false)`t赌徒`t$gambler`td=1`t@gambler:gambler",
                "D`t$(Get-LobbyLabel 'gambler:gambler.note')`t@gambler:gambler.note",
                (Get-FixRowN 'gambler:gambler.cooldown' $gamblerCd 1 30),
                (Get-FixRowN 'gambler:gambler.range' 6 1 6),
                (Get-FixRowN 'gambler:gambler.time' $gamblerTime 1 6),'E','E',

                "P`tratlab.advanced/tasks`t任务`tt=tasks`t@api:tab.tasks",
                "F`tratlab.advanced/tasks/host.expanded-goals`t扩展任务池`t$pool`td=1`t@host.expanded-goals",
                (Get-FixRowB 'pool.ovens' $ovens 1),
                (Get-FixRowB 'pool.toilets' $toilets 1),
                (Get-FixRowB 'pool.heist' $heist 1),
                (Get-FixRowB 'pool.paper' $paper 1),
                (Get-FixRowB 'pool.relight' $relight 1),
                (Get-FixRowB 'pool.flour' $flour 1),
                (Get-FixRowB 'pool.napkins' $napkins 1),'E',
                "F`tratlab.advanced/tasks/host.goals`t随机任务点`t$shuffle`td=1`t@host.goals",
                (Get-FixRowB 'map.walls' 1 1),
                (Get-FixRowB 'map.equipment' 1 1),
                (Get-FixRowB 'map.safe' 1 1),'E',
                "P`tratlab.advanced/tasks/extras`t",
                (Get-FixRowB 'host.ritual' 1 1),
                (Get-FixRowB 'host.random-phone' $phone 1),
                (Get-FixRowB 'host.lock' 1 1),'E','E','E'
            )
            if ($maps) {
                $mapLines = foreach ($row in Get-FixtureMap $selected $screenId) {
                    $title,$option = $row.Split('|')
                    $name = Get-LobbyLabel $title
                    # The first option of each row is its default. The divider starts at none, so Random counts there.
                    $mark = if ($option -in 'rooms.original','rooms.off','rooms.no-screen','rooms.generated',$fixtureLayouts[$quickRooms[0]] -or
                        ($option -ceq 'rooms.random' -and $title -cne 'rooms.screen')) { '' } else { "`tm=1" }
                    if ($Fault -ceq 'gravityMarkedChanged' -and $option -ceq 'rooms.gravity-layout') { $mark = "`tm=1" }
                    if ($option) { "C`t$name`t$(Get-LobbyLabel $option)$mark`t@$title|$option" }
                    else { "D`t$name`t@$title" }
                }
                if ($Fault -ceq "manualNote-$roomNumber" -and $layoutKey) {
                    $mapLines = $mapLines -replace [regex]::Escape("@$layoutKey-note"),'@rooms.gravity-layout-note'
                    $mapLines = $mapLines -replace [regex]::Escape((Get-LobbyLabel "$layoutKey-note")),(Get-LobbyLabel 'rooms.gravity-layout-note')
                }
                if ($Fault -ceq 'leakedDividerChoice' -and $challenge) {
                    $mapLines += "C`t桌间隔断`t不加隔断`t@rooms.screen|rooms.no-screen"
                }
                $snapLines += "P`tratlab.rooms`t地图与房间`t@rooms.menu",
                    "P`tratlab.rooms/maps`t地图`tt=maps`t@api:tab.maps",
                    "P`tratlab.rooms/maps/rooms`t"
                $snapLines += $mapLines
                $snapLines += 'E','E','E'
            }
            $rules = (($snapLines | Where-Object { $null -ne $_ }) -join "`n") + "`n"

            # Wire-level fault injections
            if ($Fault -ceq 'staleFillDefault' -and $stage -ceq 'before') {
                $rules = $rules.Replace((Get-FixRowB 'host.fill' 1 1),(Get-FixRowB 'host.fill' 1 0))
            }
            if ($Fault -ceq 'taskKickInCooldowns' -and $stage -ceq 'before') {
                $row = (Get-FixRowB 'host.task-kick' 1 1) + "`n"
                $rules = $rules.Replace($row,'').Replace("@page.cooldowns`n","@page.cooldowns`n$row")
            }
            if ($Fault -ceq 'coupledNapkins' -and $stage -ceq 'GoalFlour-changed') {
                $rules = $rules.Replace((Get-FixRowB 'pool.napkins' 1 1),(Get-FixRowB 'pool.napkins' 0 1))
            }
            if ($Fault -ceq 'retiredBalanceRow' -and $stage -ceq 'before') { $rules += "D`t$(Get-LobbyLabel 'skill.rebalance-scope')`t@skill.rebalance-scope`n" }
            if ($Fault -ceq 'wrongChanceTag') { $rules = $rules.Replace('@tarot:magician.name','@magician:magician') }
            if ($Fault -ceq 'misplacedChance') { $rules = $rules.Replace('/tarot/page.odds-rare','/magician/page.odds-rare') }
            if ($Fault -ceq 'rawAutoChance') { $rules = $rules.Replace("`t6`t1`td=6`t@tarot:moon.name","`t-1`t1`td=-1`t@tarot:moon.name") }
            if ($Fault -ceq 'staleChance' -and $stage -ceq 'odds-zero') { $rules = $rules.Replace("`t13`t1`td=13`t@tarot:wheelup.name","`t12`t1`td=12`t@tarot:wheelup.name") }
            if ($Fault -ceq 'lostAngel' -and $stage -ceq 'odds-release') { $rules = $rules.Replace("`t3`t1`td=2`t@tarot:angel.name","`t2`t1`td=2`t@tarot:angel.name") }
            if ($Fault -ceq 'unrestoredChance' -and $stage -ceq 'odds-restored') { $rules = $rules.Replace("`t2`t1`td=2`t@tarot:death.name","`t0`t1`td=2`t@tarot:death.name") }
            if ($Fault -ceq 'noTag' -and $stage -ceq 'before') { $rules = $rules.Replace("`t@host.tasks",'') }
            if ($Fault -ceq 'wrongTag' -and $stage -ceq 'before') { $rules = $rules.Replace('@host.tasks','@host.enabled') }
            if ($Fault -ceq 'badEnd' -and $stage -ceq 'before') { $rules = $rules.Substring(0,$rules.Length - 2) }
            if ($Fault -ceq 'wrongRoot' -and $stage -ceq 'before') { $rules = $rules.Substring(4) }
            if ($Fault -ceq 'oversize' -and $stage -ceq 'before') { $rules += '单' * 11000 }
            if ($Fault -ceq 'extraChange' -and $stage -ceq 'on') { $rules = $rules.Replace("B`t大房抱鼠加速`t1`td=1","B`t大房抱鼠加速`t0`td=1") }
            if ($Fault -ceq 'stale' -and !$isHost -and $stage -ceq 'on') {
                $rules = $rules.Replace("F`t$(Get-FixRolePath 'cloak' $false)`t隐行者`t1","F`t$(Get-FixRolePath 'cloak' $false)`t隐行者`t0")
            }

            $fullText = $rules
            if ($Mode -cne 'missing') { $rules = $rules -creplace '(?m)^D\t[^\t\r\n]*\t@',"D`t`t@" }
            if ($stage -ceq 'before') {
                switch ($Fault) {
                    'retiredRitualRow' { $rules += "B`t法阵次数随鼠数调整`t0`td=0`t@host.ritual-uses`n" }
                    'retiredRitualHint' { $rules += "D`t`t@map.ritual-uses`n" }
                    'fullSameVersionNote' { $rules = $rules.Replace("D`t`t@rats.draw,1,0","D`t$(Get-LobbyLabel 'rats.draw,1,0')`t@rats.draw,1,0") }
                    'lostMapCompression' { $rules = $rules.Replace("D`t`t@rooms.default","D`t$(Get-LobbyLabel 'rooms.default')`t@rooms.default") }
                    'compressedMissingAdvanced' { $rules = $rules.Replace("D`t$(Get-LobbyLabel 'rats.draw,1,0')`t@rats.draw,1,0","D`t`t@rats.draw,1,0") }
                    'blankCompactTag' { $rules = $rules.Replace('@rats.draw,1,0','@') }
                    'compactBadNumber' { $rules = $rules.Replace('@rats.draw,1,0','@rats.draw,01,0') }
                    'compactNoArgument' { $rules = $rules.Replace('@rats.draw,1,0','@rats.draw') }
                    'compactWrongOwner' { $rules = $rules.Replace('@rats.draw,1,0','@room.connected,2') }
                }
            }
            $digest = Get-FixtureDigest $(if ($Fault -ceq 'expandedDigest') { $fullText } else { $rules })
            $bytes = [Text.Encoding]::UTF8.GetByteCount($(if ($Fault -ceq 'expandedSize') { $fullText } else { $rules }))
            $rows += "snapshot=$stage sha256=$digest bytes=$bytes"
            if ($stage -cin 'before','tasks-only','neither') { $rootDigests[$stage] = $digest }
            if ($stage -ceq 'neither') {
                $matchResetDigest = Get-FixtureDigest 'reset-match-synthetic'
                foreach ($step in @('reset-match',$matchResetDigest,$true,$true,6),
                    @('reset-preset',$rootDigests['before'],$true,$true,7),
                    @('reset-tasks',$rootDigests['tasks-only'],$false,$true,1),
                    @('reset-neither',$rootDigests['neither'],$false,$false,1)) {
                    $rName,$rDigest,$rRoles,$rTasks,$rWrites = $step
                    $wCount = if ($isHost) { $rWrites } else { 0 }
                    if ($Fault -ceq 'resetHostWrongWrites' -and $isHost -and $rName -ceq 'reset-match') { $wCount = 2 }
                    if ($Fault -ceq 'resetGuestWrites' -and !$isHost -and $rName -ceq 'reset-match') { $wCount = 6 }
                    if ($Fault -ceq 'wrongResetDigest' -and !$isHost -and $rName -ceq 'reset-preset') { $rDigest = $rootDigests['neither'] }
                    if ($rName -ceq 'reset-match') { $rows += Make-MatchView $rName $true $true 1 1 1 1 1 1 16 }
                    else { $rows += Make-MatchView $rName $rRoles $rTasks; $rows += "OK isolated root reset $rName" }
                    $rows += "OK matching root reset $rName"
                    $rows += "reset stage=$rName roles=$rRoles tasks=$rTasks writes=$wCount readonly=$(!$isHost) sha256=$rDigest"
                }
            }
            if ($Fault -ceq 'snapshot' -and $isHost) { $rules += 'lost' }
            [IO.File]::WriteAllText("$dir/$token-$role-rules-$stage.txt",$rules)
        }

        if ($isHost) {
            $rows += 'OK right switch changes only cloak on','OK right switch changes only cloak restored',
                'OK only cloak changed twice','OK only expected settings changed',"changes=$($writes -join ',')"
            switch ($Fault) {
                'reversedMapWrites' { $rows = $rows.Replace('ratlab.rooms/Match/Room,ratlab.rooms/Match/Mode','ratlab.rooms/Match/Mode,ratlab.rooms/Match/Room') }
                'missingRoomWrite' { $rows = $rows.Replace('ratlab.rooms/Match/Room,ratlab.rooms/Match/Mode','ratlab.rooms/Match/Mode') }
                'wrongWrite' { $rows = $rows -replace '/ShuffleGoals,','/ShuffleSafe,' }
                'dividerWritesMode' { $rows = $rows -replace '/Screen,','/Mode,' }
                'missingArmCheck' { $rows = $rows -cnotmatch '^OK first reset click only arms' }
                'noReleaseButton' { $rows = $rows.Replace(" | Button=$($catalog['odds.release'][0] -f '死神')",'') }
                'quickSelectionWrites' { $rows = $rows.Replace('action=pick6 page=0 writes=0','action=pick6 page=0 writes=1') }
                'lostLastSelection' { $rows = $rows.Replace('action=pick6 page=0 writes=1','action=pick6 page=0 writes=0') }
                'wrongQuickPage' { $rows = $rows.Replace('choice-combined-60 action=地图< page=2','choice-combined-60 action=地图< page=1') }
                'missingLastMap' { $rows = $rows.Replace(" | Button=✓ 6. $(Get-LobbyLabel 'rooms.unfinished-layout')",'') }
                'staleMapBullet' { $rows = $rows.Replace('Button=✓ 5. ','Button=5. ') }
            }
        } else {
            $hash = Get-FixtureDigest $cfg
            $rows += 'OK guest collapse restores original pause controls','OK guest expanded read-only rules unchanged',
                'OK original pause controls hidden','OK ordinary pause restored','OK guest close restored pause layout',
                'OK guest has details button and noninteractive value',
                'OK guest controls navigation only','OK guest config unchanged writes=0',
                "guest writes=0 baseline=$hash final=$hash",'sync=on elapsedMs=500','sync=restored elapsedMs=100'
            switch ($Fault) {
                'retiredBalanceView' { $rows = $rows.Replace('view=match active=[',"view=match active=[Note=$(Get-LobbyLabel 'skill.rebalance-scope' $true) | ") }
                'wrongTabCount' { $rows = $rows.Replace('OK five board tabs','OK four board tabs') }
                'guestEditableToggle' { $rows = $rows.Replace('Value=Quick poisoning/Off','Toggle=Quick poisoning/Off') }
                'guestEditableStep' { $rows = $rows.Replace('Value=Presses to escape/10','Step=Presses to escape/-/10/+') }
                'guestEditableChoice' { $rows = $rows.Replace('ChoiceValue=Restaurant layout/','Choice=Restaurant layout/') }
                'guestEditableHead' { $rows = $rows.Replace('HeadValue=Versus roles/On','Head=Versus roles/On') }
                'guestEditableItem' { $rows = $rows.Replace('ItemValue=Wisp/Off','Item=Wisp/Off') }
                'guestPaneReset' { $rows = $rows.Replace('view=warden active=[','view=warden active=[PaneReset=Reset | ') }
                'guestResetChances' { $rows = $rows.Replace('view=odds active=[',"view=odds active=[Button=$(Get-LobbyLabel 'odds.reset' $true) | ") }
                'guestReleaseButton' { $rows = $rows.Replace('view=odds-pair active=[','view=odds-pair active=[Button=Set Death to auto | ') }
                'untranslatedGuest' { $rows = $rows.Replace('Value=Player limit/12','Value=总人数/12') }
                'translatedMissing' { $rows = $rows.Replace('Value=总人数/12','Value=Player limit/12') }
                'wrongTaskOrder' { $rows = $rows.Replace('Value=Run both microwaves/On | Value=Clog both toilets/On','Value=Clog both toilets/On | Value=Run both microwaves/On') }
                'guestFillPreset' {
                    $title = Get-LobbyLabel 'host.fill' $true
                    $rows = $rows.Replace("Value=$title/On","Value=$title/Off")
                }
                'staleFlourView' {
                    $title = Get-LobbyLabel 'pool.flour' $true
                    $rows = $rows.Replace("Value=$title/Off","Value=$title/On")
                }
                'wrongResetCount' { $rows = $rows -cnotmatch '^reset stage=reset-tasks ' }
                'oldConfigInventory' { $rows = $rows.Replace('keys=130 advanced=127','keys=131 advanced=128') }
                'oldSkillCount' { $rows = $rows.Replace('numeric=65','numeric=66') }
                'extraWardenStep' { $rows = $rows.Replace('view=warden active=[','view=warden active=[Value=Time to alert (s)/0.6 | ') }
                'wrongRoleFrame' { $rows = $rows.Replace("State:$($RatLabWire.State)","State:$($RatLabWire.State - 1)") }
                'wrongTaskFrame' { $rows = $rows.Replace("Tasks:$($RatLabWire.Tasks)","Tasks:$($RatLabWire.Tasks - 1)") }
                'reversedPaper' { $rows = $rows.Replace("Paper:$($RatLabWire.Paper),PaperEffect:$($RatLabWire.PaperEffect)","Paper:$($RatLabWire.PaperEffect),PaperEffect:$($RatLabWire.Paper)") }
                'wrongSettingsCount' { $rows = $rows.Replace("settings=$RatLabSettings","settings=$($RatLabSettings - 1)") }
                'wrongPoisonFlag' { $rows = $rows.Replace('poison traps 64','poison traps 32') }
                'wrongTaskKickFlag' { $rows = $rows.Replace('task kick 128','task kick 64') }
                'wrongPaperFlag' { $rows = $rows.Replace('paper 256','paper 128') }
                'oldFeatureMask' { $rows = $rows.Replace('all features 511','all features 255') }
                'wrongTaskKickDefault' { $rows = $rows.Replace('chef task kick defaults on','chef task kick defaults off') }
                'guestTaskKickPreset' {
                    $title = Get-LobbyLabel 'host.task-kick' $true
                    $rows = $rows.Replace("Value=$title/On","Value=$title/Off")
                }
                'oldRelightDefault' { $rows = $rows.Replace('seven goals and task lock default on','three goals default on, relight defaults off') }
                'oldFastPoisonDefault' { $rows = $rows.Replace('quick poisoning defaults on','quick poisoning defaults off') }
                'oldScarecrowDefault' { $rows = $rows.Replace('Scarecrow default 15','Scarecrow default 10') }
                'oldFighterDefault' { $rows = $rows.Replace('fighter default 8','fighter default 10') }
                'oldDuelDefault' { $rows = $rows.Replace('DuelStunTenths default 15','DuelStunTenths default 30') }
                'wrongRestRange' { $rows = $rows.Replace('ScoutRest default 6 and range 0 to 60','ScoutRest default 6 and range 1 to 60') }
                'wrongChanceRange' { $rows = $rows.Replace('auto and range -1 to 100','auto and range 0 to 100') }
                'wrongChanceLanguage' { $rows = $rows.Replace('Value=The Magician/16','Value=Magician/16') }
                'wrongChanceFallback' { $rows = $rows.Replace('Value=太阳/6','Value=The Sun/6') }
                'unsafe' { $rows = $rows -replace 'readonly=True','readonly=False' }
                'noNote' { $rows = $rows -notmatch 'visible lobby note' }
                'buttons' { $rows = $rows -notmatch 'navigation only' }
                'native' { $rows = $rows -notmatch 'original pause controls' }
                'restore' { $rows = $rows -notmatch 'ordinary pause restored' }
                'wall' { $rows = $rows -notmatch 'wall Use opened' }
                'details' { $rows = $rows -notmatch 'guest module details' }
                'writes' { $rows = $rows -replace 'writes=0','writes=1' }
                'wrongModules' { $rows = $rows -replace "ratlab\.api=$([regex]::Escape($version))",'ratlab.api=0.0.15' }
                'slow' { $rows = $rows -replace 'elapsedMs=500','elapsedMs=501' }
                'exception' { $rows += 'InvalidOperationException: broken' }
                'oldChannel' { $rows = $rows.Replace('ratlab.lobby.4','ratlab.lobby.3') }
                'oldAdvanced' { $rows = $rows.Replace($advancedChannel,'ratlab.advanced.v53') }
                'oldRooms' { $rows = $rows.Replace("ratlab.rooms.7.$version",'ratlab.rooms.7.0.0.52') }
                'oldModuleId' { $rows = $rows.Replace('Note=Roles & Tasks (advanced)    ','Note=advanced    ') }
                'wrongModuleShortCode' { $rows = $rows.Replace('Note=Settings (config)','Note=Settings (qol)') }
                'wrongModuleVersion' { $rows = $rows.Replace("Note=Core API (api)    $version",'Note=Core API (api)    0.0.1') }
                'wrongMissingModule' { $rows = $rows.Replace('Room & Rescue (qol)    Not reported',"Room & Rescue (qol)    $version") }
                'issueAbsent' { $rows = $rows.Replace('case=absent root=[Not detected','case=absent root=[Not reported') }
                'issueMissing' { $rows = $rows.Replace('case=missing root=[Not reported','case=missing root=[Not detected') }
                'issueVersion' { $rows = $rows.Replace('case=mismatch root=[Version mismatch','case=mismatch root=[Not reported') }
                'issueBoth' { $rows = $rows.Replace('Not reported 1 · Version mismatch 1','Not reported 1') }
                'reportEdited' { $rows = $rows -cnotmatch '^OK classification kept the live' }
                'missingGuestCollapse' { $rows = $rows -cnotmatch '^OK guest collapse ' }
                'missingGuestExpand' { $rows = $rows -cnotmatch '^OK guest expanded ' }
                'wrongStatus' { $rows = $rows -replace 'one=missing','one=match' }
                'unloadedAdvanced' { $rows += "OK channel $advancedChannel" }
                'missingBrowseGuard' { $rows = $rows -cnotmatch 'browser navigation without edits choice-combined-69$' }
                'missingFurnitureDraw' { $rows = $rows -cnotmatch '^OK shuffled furniture draw 7 code 24 layout 12$' }
                'missingKitchenDraw' { $rows = $rows -cnotmatch '^OK shuffled furniture draw 8 code 25 layout 13$' }
                'wrongClosingDraw' { $rows = $rows.Replace('draw 9 code 31 layout 16','draw 9 code 26 layout 16') }
                'oldRandomPool' { $rows += 'OK random overhaul draw 6 code 31' }
                'kitchenStillManual' { $rows += 'OK manual room 16 code 25 layout 13' }
                'closingStillManual' { $rows += 'OK manual room 22 code 31 layout 16' }
                'missingBaseline' { $rows = $rows -cnotmatch '^OK configuration keys match the release inventory$' }
                'oldMapInventory' { $rows = $rows.Replace('keys=133 advanced=127','keys=135 advanced=127') }
                'extraMapPlugin' { $rows = $rows.Replace("reports local=$local ", "reports local=$local|ratlab.extra=$version ") }
                'retiredManualRoom' { $rows += 'OK manual room 19 code 28 layout 21' }
                'oldFloodedName' { $rows = $rows.Replace('ChoiceValue=Map/Sinking Bistro','ChoiceValue=Map/Flooded Bistro') }
                "manualCode-$faultRoom" { $rows = $rows -creplace "manual room $faultRoom code \d+","manual room $faultRoom code 26" }
                "manualLayout-$faultRoom" { $rows = $rows -creplace "room $faultRoom code (\d+) layout \d+","room $faultRoom code `$1 layout 15" }
                "manualScreen-$faultRoom" { $rows = $rows.Replace("room=$faultRoom layout=0 drawing=0 screen=2","room=$faultRoom layout=0 drawing=0 screen=0") }
            }
        }
        $checks = @($rows -cmatch '^OK ').Count
        if ($Fault -ceq 'wrongCheckCount' -and !$isHost) { $checks++ }
        $rows += "PASS checks=$checks token=$token"
        $rows | ForEach-Object { "[Lobby17] $role $_" } | Set-Content -LiteralPath "$dir/$token-$role.log" -Encoding utf8
    }
    try { & $checker -Destination $dir -Token $token -PluginVersion $version }
    catch {
        if (!$Fault) { throw }
        if ($expectedErrors.ContainsKey($Fault) -and !$_.Exception.Message.StartsWith($expectedErrors[$Fault])) {
            throw "Fault $Fault failed with unexpected message: $($_.Exception.Message) (expected prefix: $($expectedErrors[$Fault]))"
        }
        Write-Host "Rejected synthetic $Fault ($($_.Exception.Message))"
        return
    }
    if ($Fault) { throw "Checker accepted invalid synthetic record $Fault." }
}

# Positive cases
Test-LobbySample both ''
Test-LobbySample missing ''
Test-LobbySample maps ''

# Negative cases: Both
foreach ($fault in 'retiredBalanceRow','retiredBalanceView','wrongTabCount',
    'guestEditableToggle','guestEditableStep','guestEditableHead','guestEditableItem','guestPaneReset','guestResetChances','guestReleaseButton',
    'untranslatedGuest','wrongTaskOrder','staleFillDefault','guestFillPreset','staleFlourView','coupledNapkins','poisonTimerLeaked',
    'wrongResetDigest','resetHostWrongWrites','resetGuestWrites','wrongResetCount','missingArmCheck',
    'oldConfigInventory','oldSkillCount','extraWardenStep','wrongRoleFrame','wrongSettingsCount','wrongPoisonFlag',
    'wrongTaskFrame','reversedPaper','wrongPaperFlag','oldFeatureMask',
    'wrongTaskKickFlag','wrongTaskKickDefault','guestTaskKickPreset','taskKickInCooldowns',
    'oldRelightDefault','oldFastPoisonDefault','oldScarecrowDefault','oldFighterDefault','oldDuelDefault','wrongRestRange','wrongChanceRange',
    'retiredRitualRow','retiredRitualHint','wrongWrite','extraChange',
    'wrongBalanceRowReset','wrongBalanceEntryReset','wrongBalanceWarden','wrongBalanceFighter','wrongBalanceGunslinger','staleBalanceRestored',
    'misplacedChance','wrongChanceTag','rawAutoChance','staleChance','lostAngel','unrestoredChance','noReleaseButton','wrongChanceLanguage',
    'fullSameVersionNote','blankCompactTag','compactBadNumber','compactNoArgument','compactWrongOwner','expandedDigest','expandedSize',
    'noTag','wrongTag','badEnd','wrongRoot','oversize',
    'unsafe','noNote','buttons','native','restore','wall','details','writes','disk','wrongModules','stale','snapshot','slow','exception',
    'oldChannel','oldAdvanced','oldModuleId','wrongModuleShortCode','wrongModuleVersion',
    'issueAbsent','issueMissing','issueVersion','issueBoth','reportEdited','missingGuestCollapse','missingGuestExpand','wrongCheckCount') {
    Test-LobbySample both $fault
}

# Negative cases: Missing
foreach ($fault in 'translatedMissing','wrongMissingModule','unexpectedConfig','wrongStatus','unloadedAdvanced',
    'compressedMissingAdvanced','wrongChanceFallback') {
    Test-LobbySample missing $fault
}

# Negative cases: Maps
foreach ($roomId in $manualStepMap.Keys) {
    foreach ($field in 'manualCode','manualLayout','manualNote','manualLanguage','manualBack','manualScreen') {
        Test-LobbySample maps "$field-$roomId"
    }
}
foreach ($fault in 'lostMapCompression','oldRooms','reversedMapWrites','missingRoomWrite','dividerWritesMode',
    'guestEditableChoice','visibleLayoutDivider','visibleChallengeDivider','leakedDividerChoice','wrongMapOrder',
    'guestBrowser','quickSelectionWrites','lostLastSelection','missingBrowseGuard','wrongQuickPage','staleMapBullet','gravityMarkedChanged',
    'missingLastMap','missingFurnitureDraw','missingKitchenDraw','wrongClosingDraw','oldRandomPool',
    'kitchenStillManual','closingStillManual','missingBaseline','oldMapInventory','extraMapPlugin','retiredManualRoom','oldFloodedName') {
    Test-LobbySample maps $fault
}

$current = Import-LobbyLabels
foreach ($key in $catalog.Keys) {
    if (($current[$key] -join "`t") -cne ($catalog[$key] -join "`t")) {
        throw "Lobby label $key changed during the run. Repeat the checks on a single revision."
    }
}
Assert-RatLabVersion $version
Write-Host "Synthetic checks passed in $label. No games launched."
