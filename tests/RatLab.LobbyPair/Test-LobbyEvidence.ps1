#Requires -Version 7.0
[CmdletBinding()]
param([string]$Destination = [IO.Path]::GetTempPath())
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
$version = Get-RatLabVersion
$advancedChannel = "ratlab.advanced.$version"
. "$PSScriptRoot/LobbyLabels.ps1"
$catalog = Import-LobbyLabels
# Check a mixed module report and a note containing three localized role names.
$nested = 'rats.repeat,$roles:job.trickster,$roles:job.glider,$roles:job.scout'
if ((Get-LobbyLabel $nested) -cne '仅欺诈师、飞鼠和侦察员可重复。' -or
    (Get-LobbyLabel $nested $true) -cne 'Only Trickster, Glider and Scout can repeat.') {
    throw 'Could not resolve role-name arguments in both languages.'
}
$mixed = "P`tratlab.qol`t房间与救援`nD`t已连入 2 人`t@room.connected,2`nE`nP`tratlab.advanced`t职业与任务`nD`t`t@$nested`nE`n"
# An unreported external module must not inherit Advanced's compact-note flag.
$mixed += "P`tstudio.demo.RoomPack`tRoom Pack`nD`tCustom rules`nE`n"
if ((Expand-LobbyNotes $mixed @('ratlab.advanced') @{}) -cne $mixed.Replace("D`t`t@","D`t$(Get-LobbyLabel $nested)`t@")) {
    throw 'Note encoding must be checked per module.'
}
# Unknown module names keep the full GUID, with or without the bundled prefix.
foreach ($language in $false,$true) {
    foreach ($details in $false,$true) {
        foreach ($id in 'ratlab.rooms.extra','studio.demo.RoomPack') {
            if ((Get-LobbyModuleName $id $language -Details:$details) -cne $id) {
                throw "Unexpected translation of third-party module $id."
            }
        }
    }
}
$byTitle = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
# Card labels carry their own tags. The Chinese job and card called 魔术师 use different English names.
foreach ($key in $catalog.Keys) { if ($key -cnotmatch '^(tarot|api):') { $byTitle[$catalog[$key][0]] = $key } }
# The in-world sign uses the same display text. Menu choices must carry the layout key.
$fixtureLayouts = 'rooms.swap','rooms.dining','rooms.swap-dining','rooms.central','rooms.random-reorder',
    'rooms.tables','rooms.cross','rooms.dispatch-layout','rooms.east-layout','rooms.open-kitchen-layout','rooms.gravity-layout',
    'rooms.storm-layout','rooms.colossal-layout','rooms.mirror-layout','rooms.flooded-layout','rooms.closing-layout'
foreach ($key in $fixtureLayouts) { $byTitle[(Get-LobbyLabel $key)] = $key }
foreach ($tag in 'room.connected,2','rats.draw,1,0','map.goals,1','map.goals,2','map.goals,3','map.goals,4','chef.exile,30','chef.exile-return,20',
    'chef.cloak,8,1.5,1.5','chef.cloak-move,1,50','chef.listen,2.5','chef.listen-follow,6',
    'chef.shepherd,3','chef.mole-food,10','chef.gambler,6,6','chef.gambler,6,7',
    'pool.toilets-note,4','job.wisp,10,1.5','map.traps','skill.hunt-note,3','chef.gunslinger,10,3,3','chef.gunslinger,10,3,1.5') {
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
$chanceGroups = [ordered]@{
    rare = 'hierophant world death angel fool'
    food = 'sun moon wheelup wheeldown lovers'
    move = 'hangedman magician star devil tower'
}
function Get-FixtureTickets([string]$Stage) {
    $values = @{
        hierophant=2; world=2; death=2; angel=2; fool=4; free=100
        sun=6; moon=6; wheelup=12; wheeldown=10; lovers=12
        hangedman=8; magician=16; star=12; devil=3; tower=3
    }
    if ($Stage -in 'odds-zero','odds-pair') { $values.death = 0; $values.magician = 17 }
    if ($Stage -eq 'odds-zero') { $values.wheelup = 13 }
    if ($Stage -in 'odds-pair','odds-release') { $values.angel = 3; $values.free = 97 }
    if ($Stage -eq 'odds-release') { $values.magician = 15 }
    return $values
}
$fixtureOdds = @{}
foreach ($sample in 'odds-zero','odds-pair','odds-release','odds-restored') {
    $values = Get-FixtureTickets $sample
    $path = 'ratlab.advanced/page.rats/job.tarot/page.odds'
    $items = @("P\t$path\t$(Get-LobbyLabel 'page.odds')","D\t$(Get-LobbyLabel 'odds.help')")
    foreach ($group in $chanceGroups.Keys) {
        $items += "P\t$path/page.odds-$group\t$(Get-LobbyLabel "page.odds-$group")"
        $items += "D\t$(Get-LobbyLabel "odds.free,$($values.free)")\t@odds.free,$($values.free)"
        foreach ($card in $chanceGroups[$group].Split(' ')) {
            $items += "N\t$(Get-LobbyLabel "tarot:$card.name")\t$($values[$card])\t1\t@tarot:$card.name"
        }
        $items += 'E'
    }
    $fixtureOdds[$sample] = ($items + 'E') -join '\n'
}
function Get-FixtureChances([string]$Name, [string]$Group, [bool]$En = $english, [string]$Sample = $Name) {
    $back = if ($role -eq 'host' -or $Name -eq 'odds-move-zh') { '返回' } else { 'Back to ' }
    if (!$Group) {
        $items = @("Button=$back$(Get-LobbyLabel 'roles:job.tarot' $En)","Title=$(Get-LobbyLabel 'page.odds' $En)")
        if ($role -eq 'host') { $items += "Button=$(Get-LobbyLabel 'odds.reset')" }
        $items += "Note=$(Get-LobbyLabel 'odds.help' $En)"
        foreach ($g in $chanceGroups.Keys) { $items += "Button=$(Get-LobbyLabel "page.odds-$g" $En)" }
    } else {
        $values = Get-FixtureTickets $Sample
        $items = @("Button=$back$(Get-LobbyLabel 'page.odds' $En)","Title=$(Get-LobbyLabel "page.odds-$Group" $En)",
            "Note=$(Get-LobbyLabel "odds.free,$($values.free)" $En)")
        foreach ($card in $chanceGroups[$Group].Split(' ')) {
            $title = Get-LobbyLabel "tarot:$card.name" $En
            $amount = $values[$card]
            if ($role -eq 'host') {
                $items += "Step=$title/-/$amount/+"
                if (($card -eq 'death' -and !$amount) -or ($card -eq 'angel' -and $amount -eq 3)) {
                    $items += "Button=$($catalog['odds.release'][0] -f $title)"
                }
            } else { $items += "Value=$title/$amount" }
        }
    }
    return "view=$Name active=[$($items -join ' | ')]"
}
$ratSliders = [ordered]@{
    trickster='decoy-cd=30 decoy=30/10 boost=3 acceleration=35'
    fighter='fighter-cd=45 stamina=4 escape=10'
    puppeteer='mask-cost=5 mask-drain=10/10 puppet-cd=20'
    scout='scan=4 scan-rest=6 scan-refill=6'
    glider='glide-cost=18 glide-drop=6/10 glide-speed=25 glide-sprint=45 kick-cost=25'
    wildcard='rotation=30'
    wisp='wisp-opacity=10 wisp-full=15/10'
    medium='spirit=16 spirit-rest=0 spirit-refill=3'
    shaman='thunder-cd=90'
    magician='swap-cd=20 swap-cost=15'
    tarot='tarot-cd=30'
}
$ratRows = @(foreach ($job in $ratSliders.Keys) {
    "F\tratlab.advanced/page.rats/job.$job\t$(Get-LobbyLabel "roles:job.$job")\t$([int]($job -notin 'magician','wisp'))"
    if ($job -cin 'trickster','puppeteer','fighter') { "D\t$(Get-LobbyLabel "job.$job")" }
    if ($job -ceq 'tarot') { "D\t$(Get-LobbyLabel 'job.tarot')" }
    Get-FixtureSliders $ratSliders[$job]
    if ($job -ceq 'tarot') { '@ODDS@' }
    if ($job -ceq 'wisp') { "D\t$(Get-LobbyLabel 'job.wisp,10,1.5')\nD\t$(Get-LobbyLabel 'job.wisp.note')" }
    'E'
}) -join '\n'
$echoRows = (Get-FixtureSliders 'warning=5/10 listen-scan=25/10 echo=15/10') -join '\n'
$followRows = (Get-FixtureSliders 'listen-follow=6 listen-cast=4/10 listen-root=12/10 listen-extra-cd=5') -join '\n'
$cloakRows = (Get-FixtureSliders 'cloak-cd=8 cloak-enter=15/10 cloak-exit=15/10 cloak-slow=65 cloak-speed=30') -join '\n'
$moleRows = (Get-FixtureSliders 'mole-swap=30/10 mole-food=10 mole-boost=25') -join '\n'
$duelRows = (Get-FixtureSliders 'duel-time=10 duel-shots=3 duel-stun=30/10 gun-recall-cd=90') -join '\n'
$balancedDuelRows = (Get-FixtureSliders 'duel-time=10 duel-shots=3 duel-stun=15/10 gun-recall-cd=90') -join '\n'
$tasksSolo = Get-LobbyLabel 'tasks.solo'
$exileRows = (Get-FixtureSliders 'exile-time=30 exile-cost=20') -join '\n'
$gamblerRows = (Get-FixtureSliders 'gamble-range=6 gamble-time=6 gamble-cd=30') -join '\n'
$wardenRows = (Get-FixtureSliders 'scarecrow=13 patrol-speed=16/10 patrol-chase=28/10 chef.watch=6/10 recall-windup=8/10') -join '\n'
$hunterRows = (Get-FixtureSliders 'hunt-time=20 hunt-speed=25 hunt-pressure=15 hunt-interval=30/10 hunt-marker=15/10') -join '\n'
$cooldownRows = (Get-FixtureSliders 'chef-cd=30 chef-mid-cd=26 chef-large-cd=22') -join '\n'
$breathRows = (Get-FixtureSliders 'breath=5 breath-cd=20') -join '\n'
$cageRow = Get-FixtureSliders 'cage-cd=60'
$label = 'synthetic-' + [guid]::NewGuid().ToString('N').Substring(0,10)
$dir = (New-Item -ItemType Directory -Path (Join-Path $Destination $label)).FullName
$checker = "$PSScriptRoot/Check-LobbyEvidence.ps1"
# A changed translation can reject every later sample for the wrong reason.
$expectedErrors = @{
    wrongChanceRange = 'one expected one record matching  OK fifteen tarot chances default auto'
    misplacedChance = 'Missing or incorrect draw chances host-before'
    wrongChanceTag = 'Missing or incorrect draw chances host-before'
    rawAutoChance = 'Missing or incorrect draw chances host-before'
    oldTarotOdds = 'Missing or incorrect draw chances host-before'
    staleChance = 'Unexpected tarot snapshot host-odds-zero'
    lostAngel = 'Unexpected tarot snapshot host-odds-release'
    unrestoredChance = 'Unexpected tarot snapshot host-odds-restored'
    noReleaseButton = 'Wrong tarot chances or controls host-odds-zero'
    guestReleaseButton = 'Wrong tarot chances or controls one-odds-pair'
    guestResetChances = 'Unexpected chance controls one-odds'
    writableChance = 'Editable guest row odds-food'
    wrongChanceLanguage = 'Wrong tarot chances or controls one-odds-move'
    wrongChanceFallback = 'Wrong tarot chances or controls one-odds-food'
    staleAutoValue = 'Wrong tarot chances or controls one-odds-zero-auto'
    oldBalance = 'Wrong balance controls or order host-rules'
    guestBalance = 'Wrong balance controls or order one-rules'
    lateBalance = 'Wrong balance controls or order host-rules'
    nestedBalance = 'Misplaced balance scope host-before'
    duplicateBalance = 'Balance repeated on role details one-advanced'
    nestedCurrent = 'Balance repeated on role details one-advanced-current'
    guestMissingScope = 'Wrong balance controls or order one-rules'
    currentWithButton = 'Wrong balance controls or order host-balance-current'
    staleBalance = 'Wrong balance controls or order one-balance-applied'
    staleGuess = 'Unexpected balance snapshot host-balance-applied'
    resetOtherSkill = 'Unexpected balance snapshot host-balance-applied'
    unrestoredBalance = 'Unexpected balance snapshot host-balance-restored'
    oldRatsPath = 'Expected eleven rat jobs host-before'
    oldChefPath = 'Expected eight chef styles host-before'
    liftedUtilities = 'Unexpected page parent or duplicate ratlab.advanced/page.common'
    missingRatsLink = 'Wrong display one-rules Button=Rat Roles'
    missingChefsLink = 'Wrong display one-rules Button=Chef Styles'
    oldRatsBack = 'Wrong display one-rats Button=Back to Roles & Tasks'
    oldChefsBack = 'Wrong display one-chef Button=Back to Roles & Tasks'
    duplicateRoleLinks = 'Job list still nested on one'
    localCageMove = 'Wrong display one-common'
    staleMoveCage = 'Wrong display one-MoveEmptyCage-changed'
    writableMoveCage = 'Editable guest row common'
    linkedCageMove = 'Wrong move cage or page host-CageHunger-changed'
    linkedCageHunger = 'Wrong cage hunger or page host-MoveEmptyCage-changed'
    cageMoveNotRestored = 'Wrong move cage or page host-MoveEmptyCage-restored'
    wrongCageMoveFallback = 'Wrong display one-common'
    linkedCageTimingPhone = 'Misplaced cage timing note host-RandomPhone-changed'
    linkedCageTimingPool = 'Misplaced cage timing note host-ExpandedGoals-changed'
    missingCageTiming = 'Misplaced cage timing note host-neither'
    unrestoredCageTiming = 'Misplaced cage timing note host-CageCheck-restored'
    staleCageTimingView = 'Wrong display one-CageCheck-changed'
    writableCageTiming = 'Editable guest row advanced'
    wrongCageTimingFallback = 'Wrong display one-advanced'
    oldPoisonConfig = 'one expected one record matching  config keys=131 advanced=128'
    fastDefaultOn = 'one expected one record matching  OK quick poisoning defaults off'
    wrongFastFlag = 'one expected one record matching  OK quick poisoning flag 32, all features 63'
    staleFeatureMask = 'one expected one record matching  OK quick poisoning flag 32, all features 63'
    clippedRolePage = 'one expected one record matching  OK role page rows=15 readable and inside screen'
    fastLinkedAlarm = 'Wrong quick poisoning value or page host-PoisonAlarm-changed'
    alarmLinkedFast = 'Wrong poison alarm after cage timing host-FastPoison-changed'
    fastNotRestored = 'Wrong quick poisoning value or page host-FastPoison-restored'
    misplacedFastNote = 'Wrong quick poisoning value or page host-before'
    staleFastView = 'Wrong display one-FastPoison-changed'
    localFastView = 'Wrong display one-advanced'
    wrongFastFallback = 'Wrong display one-advanced'
    writableFast = 'Editable guest row advanced'
    fastBeforeAlarm = "Wrong display one-advanced Note=$(Get-LobbyLabel 'map.cage-check' $true) | Value=Poisoned bait alert/Off"
    ritualRebound = 'one expected one record matching  OK ritual scaling not bound'
    retiredRitualRow = 'Retired ritual option host-before'
    retiredRitualHint = 'Retired ritual option host-before'
    leftoverRitualView = 'Wrong role page size or poison order one-advanced'
    fullSameVersionNote = 'Wrong note encoding ratlab.advanced host-before'
    lostMapCompression = 'Wrong note encoding ratlab.rooms host-before'
    blankCompactTag = 'Unknown lobby label'
    compactBadNumber = 'Bad arguments room.connected,02'
    compactNoArgument = 'Bad arguments room.connected'
    compactWrongOwner = 'Unknown lobby label room.connected,2'
    compactBadReference = 'Bad reference rats.repeat'
    compressedMissingRoom = 'Wrong note encoding ratlab.qol host-before'
    expandedDigest = 'Snapshot evidence lost host-before'
    expandedSize = 'Snapshot evidence lost host-before'
    oldWardenView = 'Wrong display one-warden'
    misplacedWarden = 'Misplaced warden note host-before'
    misplacedHunt = 'Misplaced hunt note host-before'
    oldModuleId = 'Wrong module details one-host'
    wrongModuleShortCode = 'Wrong module details one-host'
    wrongModuleVersion = 'Wrong module details one-host'
    repeatedModule = 'Wrong module details one-host'
    oldApiVersionText = 'Wrong roster display one'
    wrongModulePage = 'Wrong display one-modules-one Title='
    oldMissingSummary = 'Wrong roster display one'
    wrongMissingModule = 'Wrong module details one-one'
    translatedApiFallback = 'Untranslated row one-modules-one'
    missingMapInterface = 'Wrong module details one-host'
    mapModuleNameMixup = 'Wrong module details one-host'
    renamedReport = 'one expected one record matching  reports local='
    oldFighterDefault = 'one expected one record matching  OK fighter default 8'
    oldDuelDefault = 'one expected one record matching  OK DuelStunTenths default 15'
    resetFighterOnBoot = 'host expected one record matching  preset fighter=10 duelStun=30'
    resetDuelOnBoot = 'host expected one record matching  preset fighter=10 duelStun=30'
    ignoredFighterBalance = 'Unexpected balance snapshot host-balance-current'
    ignoredDuelBalance = 'Unexpected balance snapshot host-balance-current'
    staleDuelHint = 'Unexpected balance snapshot host-balance-applied'
    lostFighterPreset = 'Unexpected balance snapshot host-balance-restored'
    lostDuelPreset = 'Unexpected balance snapshot host-balance-restored'
    staleBalancedFighter = 'Wrong display one-fighter-balanced'
    staleBalancedDuel = 'Wrong display one-gunslinger-balanced'
    staleBalancedDuelFallback = 'Wrong display one-gunslinger-balanced'
    rootsDefaultOff = 'one expected one record matching  OK both root switches default on'
    missingBothOff = 'Wrong root notice one-neither'
    extraBothOff = 'Wrong root notice one-combined'
    resetOnGuest = 'Wrong reset access one-neither'
    noResetOnHost = 'Wrong reset access host-neither'
    resetOnlyRoles = 'Wrong display one-reset-both'
    staleAfterReset = 'Wrong root notice one-reset-both'
    wrongResetDigest = 'Wrong reset state one-reset-both'
    wrongUndoDigest = 'Wrong reset state one-reset-neither'
    resetGuestWrites = 'Wrong reset state one-reset-both'
    resetHostOneWrite = 'Wrong reset state host-reset-both'
    resetMissingAck = 'one expected one record matching  OK matching root reset reset-both'
    wrongBothTag = 'Wrong root notice position or count host-neither'
    duplicateBothRow = 'Wrong root notice position or count host-neither'
    bothDuringChallenge = 'Wrong root notice position or count host-choice-neither-16'
    missingHomeNotice = 'Wrong display one-rules Note='
    noSoloDisplay = 'Wrong display one-tasks-only Note='
    soloOnCombined = 'Tasks-only notice on combined page one'
    oldTaskVariantsLabel = 'Wrong display one-tasks Title=Task variants'
    oldTaskVariantsFallback = 'Wrong display one-tasks Title=任务异化'
    wrongTaskOrder = 'Wrong visible task order one-tasks'
    wrongTaskOrderOnWire = 'Wrong task variants order host-before'
    oldNewSource = "Wrong display one-choice-tasks-only-1 ChoiceValue=$(Get-LobbyLabel 'rooms.select' $true)/$(Get-LobbyLabel 'rooms.original' $true)"
    oldRandomPool = 'Wrong display one-choice-tasks-only-1 Note='
    wrongManualOrder = 'Wrong visible map order one-choice-tasks-only-2'
    wrongSourceReturn = 'one expected one record matching  map stage=choice-combined-44 '
    lostManualPreset = 'one expected one record matching  map stage=choice-combined-43 '
    wrongDispatch = 'Wrong layout labels host-choice-combined-14'
    wrongDispatchNote = 'Wrong layout labels host-choice-combined-14'
    wrongDispatchTag = 'Host label mismatch host-choice-combined-14'
    staleDispatchOnReturn = 'Wrong display one-choice-combined-39'
    wrongDispatchLanguage = 'Untranslated row one-choice-combined-14'
    wrongKitchen = 'Wrong layout labels host-choice-tasks-only-2'
    wrongGravity = 'Wrong layout labels host-choice-combined-13'
    wrongKitchenTag = 'Host label mismatch host-choice-tasks-only-2'
    wrongGravityTag = 'Host label mismatch host-choice-combined-13'
    wrongKitchenNote = 'Wrong layout labels host-choice-tasks-only-2'
    wrongGravityNote = 'Wrong layout labels host-choice-combined-13'
    staleKitchenOnReturn = 'Wrong display one-choice-combined-41'
    staleGravityOnReturn = 'Wrong display one-choice-combined-40'
    wrongKitchenLanguage = 'Untranslated row one-choice-tasks-only-2'
    wrongGravityLanguage = 'Untranslated row one-choice-combined-13'
    visibleKitchenDivider = 'Divider shown for layout one-choice-tasks-only-2'
    visibleGravityDivider = 'Divider shown for layout one-choice-combined-13'
    wrongEast = 'Wrong layout labels host-choice-combined-15'
    wrongEastTag = 'Wrong layout labels host-choice-combined-15'
    wrongEastNote = 'Wrong layout labels host-choice-combined-15'
    staleEastOnReturn = 'Wrong display one-choice-combined-38'
    wrongEastLanguage = 'Untranslated row one-choice-combined-15'
    visibleEastDivider = 'Divider shown for layout one-choice-combined-15'
    linkedGambler = 'Expected eight chef styles host-Tarot-changed'
    tarotNotRestored = 'Expected eleven rat jobs host-Tarot-restored'
    oldCardTag = "Missing or duplicate rule host-before D`t$(Get-LobbyLabel 'chef.gambler,6,6')"
    wrongTarotScale = 'Wrong tuning value, scale or page host-before skill.tarot-cd'
    wrongGambleRange = 'Wrong tuning value, scale or page host-before skill.gamble-range'
    misplacedTarotNote = 'Misplaced Tarot note host-before'
    misplacedGamblerNote = 'Misplaced Gambler note host-before'
    misplacedGambleCooldown = 'Wrong tuning value, scale or page host-before skill.gamble-cd'
    staleTarot = 'Wrong display one-Tarot-changed'
    staleGambler = 'Wrong display one-Gambler-restored'
    localTarotCooldown = 'Wrong display one-tarot'
    localGambleTime = 'Wrong display one-gambler'
    wrongGambleSwitch = 'Wrong display one-gambler-zh'
    writableTarot = 'Editable guest row rats'
    writableGambler = 'Editable guest row chef'
    wrongTarotFallback = 'Wrong display one-tarot'
    wrongGamblerFallback = 'Wrong display one-gambler'
    misplacedRelightNote = 'Misplaced goal note host-before'
    relightDisablesHeist = 'Wrong task feature group or changed child setting.'
    wrongRelightTotal = 'Wrong pool count host-GoalRelight-changed'
    oldThreeGoalPool = 'Wrong pool count host-before'
    missingRelight = 'Wrong task feature group or changed child setting.'
    staleRelightView = 'Wrong display one-GoalRelight-changed'
    writableRelight = 'Editable guest row pool'
    localRelight = 'Wrong display one-pool-zh'
    wrongRelightFallback = 'Wrong display one-pool'
    wrongPlans = 'Wrong layout count host-before'
    noNoteData = 'Wrong note encoding ratlab.advanced host-before'
}
# Combined traverses 18 to 22 in steps 22–26 and steps back from each in 27–31.
foreach ($roomId in 18..22) {
    $forward = $roomId + 4
    $backward = 49 - $roomId
    $expectedErrors["manualCode-$roomId"] = "one expected one record matching  OK manual room $roomId code "
    $expectedErrors["manualLayout-$roomId"] = $expectedErrors["manualCode-$roomId"]
    $expectedErrors["manualNote-$roomId"] = "Wrong layout labels host-choice-combined-$forward"
    $expectedErrors["manualLanguage-$roomId"] = "Untranslated row one-choice-combined-$forward"
    $expectedErrors["manualBack-$roomId"] = "Wrong display one-choice-combined-$backward"
    $expectedErrors["manualScreen-$roomId"] = "one expected one record matching  map stage=choice-combined-$forward "
}
function Get-FixtureDigest([string]$Value) {
    $stream = [IO.MemoryStream]::new([Text.Encoding]::UTF8.GetBytes($Value))
    try { return (Get-FileHash -InputStream $stream).Hash }
    finally { $stream.Dispose() }
}
function Get-FixtureRootMode([string]$Name, [bool]$RolesOn, [bool]$TasksOn) {
    $key = if (!$RolesOn -and !$TasksOn) { 'home.both-off' } else { 'home.notice' }
    $items = @(
        $rulesTitle
        $balance
        "Note=$(Get-LobbyLabel $key $english)"
        if ($role -ceq 'host' -and !($Name -ceq 'neither' -and $Fault -ceq 'noResetOnHost')) {
            "Button=$(Get-LobbyLabel 'page.reset')"
        }
        "$featureKind=$(Get-LobbyLabel 'host.enabled' $english)/$($toggle[[int]$RolesOn])"
        $rulesLabel
        "$featureKind=$(Get-LobbyLabel 'host.tasks' $english)/$($toggle[[int]$TasksOn])"
        if ($TasksOn -and !$RolesOn) { $taskNotice } else { "Note=$(Get-LobbyLabel 'home.tasks' $english)" }
    )
    "view=$Name active=[$($items -join ' | ')]"
}
function Get-FixtureRoles([string]$Name, [int]$Timing = 1, [int]$Alarm = 0, [int]$Fast = 0) {
    $parent = Get-LobbyLabel 'page.advanced' $english
    $items = @(
        if ($role -ceq 'host') { "Button=返回$parent" } else { "Button=Back to $parent" }
        "Title=$(Get-LobbyLabel 'host.enabled' $english)"
        if ($role -ceq 'host') { "Button=$(Get-LobbyLabel 'page.reset')" }
        "$toggleKind=$(Get-LobbyLabel 'host.fill' $english)/$($toggle[0])"
        if ($role -ceq 'host') { 'Step=技能鼠上限/-/3/+' } else { "Value=$(Get-LobbyLabel 'rats.slots' $english)/3" }
        "Note=$(Get-LobbyLabel 'rats.draw,1,0' $english)"
        "Button=$(Get-LobbyLabel 'page.common' $english)"
        "$toggleKind=$(Get-LobbyLabel 'host.traps' $english)/$($toggle[0])"
        "Note=$(Get-LobbyLabel 'map.traps' $english)"
        "Note=$(Get-LobbyLabel 'map.heal' $english)"
        foreach ($item in @('cage-check',$Timing),@('poison-alarm',$Alarm),@('fast-poison',$Fast)) {
            $key,$value = $item
            "$toggleKind=$(Get-LobbyLabel "host.$key" $english)/$($toggle[$value])"
            "Note=$(Get-LobbyLabel "map.$key" $english)"
        }
    )
    if ($Fault -ceq 'fastBeforeAlarm' -and $role -ceq 'one' -and $Name -ceq 'advanced') {
        $items[-4],$items[-3],$items[-2],$items[-1] = $items[-2],$items[-1],$items[-4],$items[-3]
    }
    "view=$Name active=[$($items -join ' | ')]"
}

function Get-FixtureGunslinger([string]$Name, [string]$Stun) {
    $title = Get-LobbyLabel 'roles:style.gunslinger' $english
    $controls = foreach ($entry in @('duel-time','10'),@('duel-shots','3'),@('duel-stun',$Stun),@('gun-recall-cd','90')) {
        $label = Get-LobbyLabel "skill.$($entry[0])" $english
        if ($role -ceq 'host') { "Step=$label/-/$($entry[1])/+" } else { "Value=$label/$($entry[1])" }
    }
    $seconds = if ($Stun -ceq '1.5') { '1.5' } else { '3' }
    $hint = Get-LobbyLabel "chef.gunslinger,10,3,$seconds" $english
    "view=$Name active=[Title=$title | $($controls -join ' | ') | Note=$hint]"
}

function Get-FixtureFighter([string]$Name, [int]$Presses) {
    $heading = if ($english) { 'Button=Back to Rat Roles | Title=Brawler' } else { 'Title=格斗家' }
    $heading += " | Note=$(Get-LobbyLabel 'job.fighter' $english)"
    $stats = if ($role -ceq 'host') { "Step=爆发与挣脱冷却（秒）/-/45/+ | Step=冲刺免耗时长（秒）/-/4/+ | Step=挣脱所需按键（次）/-/$Presses/+" }
        elseif ($english) { "Value=Shared cooldown (s)/45 | Value=Free sprint (s)/4 | Value=Presses to escape/$Presses" }
        else { "Value=爆发与挣脱冷却（秒）/45 | Value=冲刺免耗时长（秒）/4 | Value=挣脱所需按键（次）/$Presses" }
    return "view=$Name active=[$heading | $stats]"
}
function Get-FixtureGambler([string]$Stage, [bool]$InEnglish) {
    $view = "Title=$(Get-LobbyLabel 'roles:style.gambler' $InEnglish)"
    foreach ($entry in @('gamble-range',6),@('gamble-time',6),@('gamble-cd',30)) {
        $title = Get-LobbyLabel "skill.$($entry[0])" $InEnglish
        $view += if ($role -ceq 'host') { " | Step=$title/-/$($entry[1])/+" } else { " | Value=$title/$($entry[1])" }
    }
    return "view=$Stage active=[$view | Note=$(Get-LobbyLabel 'chef.gambler,6,6' $InEnglish)]"
}
function Get-FixtureCommon([string]$Stage, [int]$Hunger, [int]$Move = 1) {
    $values = "$toggleKind=$(Get-LobbyLabel 'host.breath' $english)/$($toggle[1]) | $toggleKind=$(Get-LobbyLabel 'host.cage' $english)/$($toggle[$Move])"
    $values += " | $toggleKind=$(Get-LobbyLabel 'host.cage-hunger' $english)/$($toggle[$Hunger]) | Note=$(Get-LobbyLabel 'chef.cage-hunger' $english)"
    return "view=$Stage active=[Title=$(Get-LobbyLabel 'page.common' $english) | Button=$(Get-LobbyLabel 'page.cooldowns' $english) | $values]"
}
function Get-FixtureCooldowns([string]$Name, [bool]$InEnglish) {
    $back = if ($role -ceq 'host' -or $Name -ceq 'cooldowns-zh') { '返回' } else { 'Back to ' }
    $items = @("Button=$back$(Get-LobbyLabel 'page.common' $InEnglish)",
        "Title=$(Get-LobbyLabel 'page.cooldowns' $InEnglish)", "Note=$(Get-LobbyLabel 'skill.chef-note' $InEnglish)")
    foreach ($step in @('chef-cd',30),@('chef-mid-cd',26),@('chef-large-cd',22)) {
        $key,$seconds = $step
        $title = Get-LobbyLabel "skill.$key" $InEnglish
        $items += if ($role -ceq 'host') { "Step=$title/-/$seconds/+" } else { "Value=$title/$seconds" }
    }
    "view=$Name active=[$($items -join ' | ')]"
}
function Get-FixtureTasks([string]$Stage, [int]$Phone) {
    $values = "Title=$(Get-LobbyLabel 'host.tasks' $english) | $featureKind=$(Get-LobbyLabel 'host.expanded-goals' $english)/$($toggle[1])"
    $values += " | $featureKind=$(Get-LobbyLabel 'host.goals' $english)/$($toggle[1]) | $toggleKind=$(Get-LobbyLabel 'host.ritual' $english)/$($toggle[1])"
    $values += " | $toggleKind=$(Get-LobbyLabel 'host.random-phone' $english)/$($toggle[$Phone]) | Note=$(Get-LobbyLabel 'map.random-phone' $english)"
    $values += " | $toggleKind=$(Get-LobbyLabel 'host.lock' $english)/$($toggle[0]) | Note=$(Get-LobbyLabel 'map.lock-trigger' $english)"
    return "view=$Stage active=[$values]"
}
function Get-FixturePool([string]$Stage, [int]$Ovens = 1, [int]$Toilets = 1, [int]$Heist = 1, [int]$Relight = 1, [int]$Priority = 0) {
    $values = "$toggleKind=$(Get-LobbyLabel 'pool.priority' $english)/$($toggle[$Priority]) | Note=$(Get-LobbyLabel 'pool.priority-note' $english)"
    $values += " | $toggleKind=$(Get-LobbyLabel 'pool.ovens' $english)/$($toggle[$Ovens]) | Note=$(Get-LobbyLabel 'pool.ovens-note' $english)"
    $values += " | $toggleKind=$(Get-LobbyLabel 'pool.toilets' $english)/$($toggle[$Toilets]) | Note=$(Get-LobbyLabel 'pool.toilets-note,4' $english)"
    $values += " | $toggleKind=$(Get-LobbyLabel 'pool.heist' $english)/$($toggle[$Heist]) | Note=$(Get-LobbyLabel 'pool.heist-note' $english)"
    $values += " | $toggleKind=$(Get-LobbyLabel 'pool.relight' $english)/$($toggle[$Relight]) | Note=$(Get-LobbyLabel 'pool.relight-note' $english)"
    $count = Get-LobbyLabel "map.goals,$($Ovens + $Toilets + $Heist + $Relight)" $english
    return "view=$Stage active=[Note=$(Get-LobbyLabel 'pool.draw' $english) | $values | Note=$count]"
}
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
        $layout = $fixtureLayouts[$roomId-7]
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
    if ($Opening) { 'rooms.screen-note'; 'rooms.screen-requirements' }
    elseif ($modeId) { 'rooms.passage-requirements' }
    else { 'rooms.default' }
}

$quickRooms = 16,17,14,15,7,8,9,10,12,13,18,19,20,21,22
function Get-FixtureValue([string]$Key, [string]$Value, [bool]$InEnglish = $true) {
    "ChoiceValue=$(Get-LobbyLabel "rooms.$Key" $true)/$(Get-LobbyLabel "rooms.$Value" $InEnglish)"
}
function Get-FixtureChoice([string]$Key, [int]$RoomNumber, [string]$StateCode, [int]$ScreenId) {
    $type = [int]::Parse($StateCode[0])
    switch ($Key) {
        'rooms.select' { if ($type -eq 2) { '2/2' } else { '1/2' } }
        'rooms.choose' {
            if (!$type) { '1/5' } elseif ($type -eq 3) { '5/5' } elseif ($RoomNumber -eq 11) { '2/5' }
            elseif ($RoomNumber -le 6) { '4/5' } else { '3/5' }
        }
        'rooms.map' { "$([array]::IndexOf($quickRooms,$RoomNumber)+1)/15" }
        'rooms.screen' { "$($ScreenId+1)/4" }
        'rooms.annex' { "$($RoomNumber+1)/7" }
        'rooms.remix-layout' { "$([int]::Parse($StateCode[-2])+1)/7" }
        'rooms.drawing' { "$([int]::Parse($StateCode[-1])+1)/5" }
        default { throw "Unexpected fixture choice $Key" }
    }
}
function Get-FixtureBrowseButtons([int]$Page,[int]$CurrentRoom) {
    if (!$Page) { "Button=$(Get-LobbyLabel 'rooms.browse-open')"; return }
    "Button=$(Get-LobbyLabel "rooms.browse-close,$Page,3")"
    foreach ($slot in 1..5) {
        $number=($Page-1)*5+$slot
        $id=$quickRooms[$number-1]
        $dot=if ($CurrentRoom -eq $id) { '• ' } else { '' }
        "Button=$dot$number. $(Get-LobbyLabel $fixtureLayouts[$id-7])"
    }
    $interval = @('6,10','11,15','1,5')[$Page-1]
    "Button=$(Get-LobbyLabel "rooms.browse-next,$interval")"
}

function Get-FixtureModules([bool]$InEnglish, [string]$Scenario) {
    $missing = $Scenario -ceq 'missing'
    $maps = $Scenario -ceq 'maps'
    $rootRows = @("Button=$(Get-LobbyApiText 'status' $InEnglish)")
    $issue = ''
    if ($missing) {
        $label = Get-LobbyApiText 'missing' $InEnglish
        $rootRows += "Note=$label 1"
        $issue = " | Note=$label 1 (one)"
    }
    $rootRows += "Button=$(Get-LobbyLabel 'page.qol' ($InEnglish -and !$missing))"
    $rootRows += "Button=$(Get-LobbyLabel 'page.advanced' ($InEnglish -and !$missing))"
    if ($maps) { $rootRows += "Button=$(Get-LobbyLabel 'rooms.menu' $InEnglish)" }
    "view=home active=[$($rootRows -join ' | ')]"
    foreach ($kind in 'match','absent','missing','mismatch','both') {
        $reason = switch ($kind) {
            'absent' { Get-LobbyApiText 'unknown' $InEnglish }
            'missing' { Get-LobbyApiText 'missing' $InEnglish }
            'mismatch' { Get-LobbyApiText 'mismatch' $InEnglish }
            'both' { Get-LobbyApiText 'missing' $InEnglish; Get-LobbyApiText 'mismatch' $InEnglish }
        }
        $totals = if ($reason) { ($reason | ForEach-Object { "$_ 1" }) -join ' · ' } else { '-' }
        $peers = if ($reason) { ($reason | ForEach-Object { "$_ 1 (one)" }) -join ' · ' } else { '-' }
        "OK classified report $kind"
        "classification case=$kind root=[$totals] roster=[$peers]"
    }
    'OK classification kept the live reports and roster'
    if ($InEnglish) {
        $summary = if ($missing) { 'Not reported Roles & Tasks' } else { 'Reports match' }
        $names = 'Roles & Tasks','Core API','Settings','Map API','Room & Rescue','Maps & Rooms'
        $absent = 'Not reported'
        "view=roster active=[Note=2 of 2 players reported$issue | Note=Host Core API version $version | Note=Your Core API version $version | Note=host · Host    Reports match | Note=one · You    $summary | Button=Module details | Note=$(Get-LobbyApiText 'details' $true)]"
    } else {
        $summary = if ($missing) { '未上报 职业与任务' } else { '已报项一致' }
        $names = '职业与任务','核心接口','模组设置','地图接口','房间与救援','地图与房间'
        $absent = '未上报'
        "view=roster active=[Note=2 人 · 2 人已上报$issue | Note=房主核心接口版本 $version | Note=本机核心接口版本 $version | Note=host · 房主 · 你    已报项一致 | Note=one    $summary | Button=模块详情 | Note=$(Get-LobbyApiText 'details' $false)]"
    }
    $keys = 'advanced','api','config','maploader','qol','rooms'
    foreach ($page in 1,2) {
        $person = if ($page -eq 1) { 'host' } else { 'one' }
        $title = if ($InEnglish) { "Player $page/2 · $person" } else { "第 $page/2 人 · $person" }
        $arrow = if ($page -eq 1) { Get-LobbyApiText 'next' $InEnglish } else { Get-LobbyApiText 'previous' $InEnglish }
        $notes = for ($i=0; $i -lt $keys.Length; $i++) {
            $key = $keys[$i]
            if (!$maps -and $key -in 'maploader','rooms') { continue }
            $value = if ($missing -and $page -eq 2 -and $key -in 'advanced','qol') { $absent } else { $version }
            "Note=$($names[$i]) ($key)    $value"
        }
        "view=modules-$person active=[Title=$title | $($notes -join ' | ') | Button=$arrow]"
    }
}

function Test-LobbySample([string]$Mode, [string]$Fault) {
    $token = 'lobby17_' + [guid]::NewGuid().ToString('N')
    $faultRoom = if ($Fault -cmatch '^manual\w+-(\d+)$') { [int]$Matches[1] } else { 0 }
    $sitesTag = if ($Fault -eq 'wrongPlans') { 'map.sites,321' } else { 'map.sites,384' }
    $full = "ratlab.advanced=$version|ratlab.api=$version|ratlab.config=$version|ratlab.qol=$version"
    $maps = $Mode -ceq 'maps'
    if ($maps) { $full = $full.Replace('ratlab.qol=', "ratlab.maploader=$version|ratlab.qol=") + "|ratlab.rooms=$version" }
    $guest = if ($Mode -ceq 'missing') { "ratlab.api=$version|ratlab.config=$version" } else { $full }
    $status = if ($Mode -ceq 'missing') { 'missing' } else { 'match' }
    $cfg = if ($Mode -ceq 'missing') { '' } else { 'ratlab.advanced.cfg:1:AB|ratlab.qol.cfg:1:CD' }
    if ($Fault -eq 'unexpectedConfig') { $cfg = 'ratlab.advanced.cfg:1:AB' }
    $stages = @('before','on','restored','FighterTugs-increased','FighterTugs-restored')
    $writes = 'ratlab.advanced/Chef/Cloak,ratlab.advanced/Chef/Cloak,ratlab.advanced/Skills/FighterTugs,ratlab.advanced/Skills/FighterTugs'
    $stages += 'CageCheck-changed','CageCheck-restored'
    $writes += ',ratlab.advanced/Match/CageCheck,ratlab.advanced/Match/CageCheck'
    $stages += 'PoisonAlarm-changed','PoisonAlarm-restored','FastPoison-changed','FastPoison-restored',
        'MoveEmptyCage-changed','MoveEmptyCage-restored','CageHunger-changed','CageHunger-restored','Wisp-changed','Wisp-restored'
    $writes += ',ratlab.advanced/Match/PoisonAlarm,ratlab.advanced/Match/PoisonAlarm'
    $writes += ',ratlab.advanced/Match/FastPoison,ratlab.advanced/Match/FastPoison'
    $writes += ',ratlab.advanced/Match/MoveEmptyCage,ratlab.advanced/Match/MoveEmptyCage'
    $writes += ',ratlab.advanced/Match/CageHunger,ratlab.advanced/Match/CageHunger,ratlab.advanced/Rats/Wisp,ratlab.advanced/Rats/Wisp'
    foreach ($setting in 'Rats/Tarot','Chef/Gambler') {
        $key = $setting.Split('/')[-1]
        $stages += "$key-changed","$key-restored"
        $writes += ",ratlab.advanced/$setting,ratlab.advanced/$setting"
    }
    foreach ($key in 'ExpandedGoals','GoalPriority','GoalOvens','GoalToilets','GoalHeist','GoalRelight','ShuffleGoals','RandomPhone') {
        $stages += "$key-changed","$key-restored"
        $writes += ",ratlab.advanced/Match/$key,ratlab.advanced/Match/$key"
    }
    $root = if ($maps) { 'four' } else { 'three' }
    if ($maps) { $cfg += '|ratlab.rooms.cfg:1:EF' }
    $choices = @{}
    $stateFor = @{}
    $browseFor = @{}
    # Host input, saved settings, visible quick-pick page and emitted configuration keys.
    $browseSteps = @(
        '桌间隔断< 00003 0 Screen', '桌间隔断> 00000 0 Screen', '餐厅布局< 30000 0 Mode',
        '房间布局< 30600 0 Layout', '房间布局> 30000 0 Layout', '餐厅布局> 00000 0 Mode',
        '地图来源< 20000 0 Mode', '拼房地图< 20040 0 Drawing', '拼房地图> 20000 0 Drawing',
        '地图来源> 00000 0 Mode', '餐厅布局> 111000 0 Room,Mode', '餐厅布局> 116000 0 Room',
        'open 116000 1 -', '地图< 122000 3 Room', '地图> 116000 1 Room',
        'next 116000 2 -', 'next 116000 3 -', 'next 116000 1 -',
        'close 116000 0 -', 'open 116000 1 -', 'pick5 17000 0 Room',
        'open 17000 1 -', '地图> 18000 2 Room', 'pick6 18000 0 -',
        'open 18000 2 -', 'pick9 112000 0 Room', 'open 112000 2 -',
        'next 112000 3 -', 'pick14 121000 0 Room', 'open 121000 3 -',
        '餐厅布局< 111000 0 Room', '餐厅布局> 121000 0 Room', '餐厅布局> 10000 0 Room',
        '扩建房间< 16000 0 Room', '扩建房间> 10000 0 Room', '餐厅布局> 30000 0 Mode',
        '餐厅布局> 00000 0 Mode', '餐厅布局> 111000 0 Room,Mode', '餐厅布局> 121000 0 Room',
        'open 121000 3 -', '地图来源> 221000 0 Mode', '地图来源< 021000 0 Mode',
        '餐厅布局> 111000 0 Room,Mode', '餐厅布局> 121000 0 Room', 'open 121000 3 -',
        'next 121000 1 -', 'pick1 116000 0 Room', '餐厅布局> 10000 0 Room',
        '餐厅布局> 30000 0 Mode', '餐厅布局> 00000 0 Mode'
    )
    foreach ($state in 'tasks-only','neither','roles-only','combined') {
        $stages += $state
        $writes += if ($state -in 'tasks-only','roles-only') { ',ratlab.advanced/Match/Enabled' } else { ',ratlab.advanced/Match/Tasks' }
        if ($state -ceq 'neither') {
            $writes += ',ratlab.advanced/Match/Enabled,ratlab.advanced/Match/Tasks' * 2
        }
        if (!$maps) { continue }
        # Exercise native arrow order independently of the checker's saved-state list.
        $sequence = @('111000','116000','10000')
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
            foreach ($room in 16,17,14,15,7,8,9,10,12,13,18,19,20,21,22,21,20,19,18,13,12,10,9,8,7,15,14,17,16,11) {
                $sequence += "1$($room)002"; $keys += 'Room'
            }
            foreach ($kind in 0,2,0,1) { $sequence += "$($kind)11002"; $keys += 'Mode' }
            $sequence += '116002','10002'; $keys += 'Room','Room'
            foreach ($screenId in 1,0,1,2) { $sequence += "1000$screenId"; $keys += 'Screen' }
            foreach ($room in 1..6) { $sequence += "1$($room)002"; $keys += 'Room' }
            $sequence += '36002','10002','30002','20002','00002','00001','00000'
            $keys += 'Mode','Room,Mode','Mode','Mode','Mode','Screen','Screen'
            foreach ($step in $browseSteps) {
                $inputKey,$values,$page,$changes = $step.Split(' ')
                $sequence += $values
                $keys += $changes
                $browseFor["choice-combined-$($sequence.Count)"]=$step
            }
        }
        for ($i=0;$i -lt $sequence.Count;$i++) {
            $name="choice-$state-$($i+1)"
            $stages += $name
            $choices[$name]=$sequence[$i]
            $stateFor[$name]=$state
            if ($keys[$i] -cne '-') {
                foreach ($setting in $keys[$i].Split(',')) { $writes += ",ratlab.rooms/Match/$setting" }
            }
        }
    }
    $stages += 'balance-current','balance-guess','balance-applied','balance-restored'
    $writes += ',ratlab.advanced/Skills/FighterTugs,ratlab.advanced/Skills/Scarecrow,ratlab.advanced/Skills/DuelStunTenths'
    $writes += ',ratlab.advanced/Skills/GambleCooldown'
    $writes += ',ratlab.advanced/Skills/GambleSeconds,ratlab.advanced/Skills/GambleSeconds,ratlab.advanced/Skills/GambleCooldown'
    $writes += ',ratlab.advanced/Skills/DuelStunTenths' * 15
    $writes += ',ratlab.advanced/Skills/FighterTugs'
    $writes += ',ratlab.advanced/Skills/Scarecrow' * 3
    $stages += 'odds-zero','odds-pair','odds-release','odds-restored'
    $writes += ',ratlab.advanced/Tarot/Death,ratlab.advanced/Tarot/Death,ratlab.advanced/Tarot/Angel,ratlab.advanced/Tarot/Death,ratlab.advanced/Tarot/Angel'
    Set-Content -LiteralPath "$dir/$token-permit" -Encoding ascii -Value $Mode
    [IO.File]::WriteAllText("$dir/$token-one-config-before.txt",$cfg)
    [IO.File]::WriteAllText("$dir/$token-one-config-after.txt",$(if ($Fault -eq 'disk') { 'altered' } else { $cfg }))
    foreach ($role in 'host','one') {
        $local = if ($role -ceq 'host') { $full } else { $guest }
        $screen = if ($role -ceq 'host') { 'LobbySettingsScreen readonly=False' } else { 'PauseScreen readonly=True' }
        $rows = @(
            "boot token=$token mode=$Mode batch=True loopback=127.0.0.1:27841",
            'OK temporary language','OK offline silent isolated','OK channel ratlab.lobby.4','OK native names host and one',
            "reports local=$local host=$full one=$guest",
            'OK visible lobby note',
            "f8 screen=$screen",
            "roster host=match one=$status names=host,one version=$version",
            'OK host module details','OK guest module details',
            "OK $root top level buttons only",'OK room capacity and rescue live in one page','OK advanced enable and role settings',
            'OK independent role and task controls','OK all room rules restored',
            'OK fourteen balance values before switches on rules','OK no balance controls on role details','OK balance preset restored',
            'OK one rat role preview on versus','OK one rat role preview on roles','OK two independent task feature rows',
            'OK three shuffle choices and complete table','shuffle plans=384','OK four tasks selected and priority off',
            'OK disabled wisp opens without enabling','OK disabled gunslinger opens without enabling','OK disabled exiler opens without enabling',
            'OK disabled magician opens without enabling','OK fighter three settings and ten presses','OK fighter presses restored',
            'OK chef utilities separate from styles',
            'OK left details never toggle or write','OK nested back returns to each parent',
            'OK rats magician off','OK traps on role page only','OK chef skills scarecrow 13',
            'OK eight chef styles and cloak off','OK chef cloak on','OK chef cloak restored',
            'OK tarot details keep the preset','OK gambler details keep the preset',
            'OK f8 closed and note restored','OK wall shows Use prompt','OK wall Use opened correct panel',
            'OK lobby state released','OK profile still isolated')
        $rows += Get-FixtureModules ($role -ceq 'one') $Mode
        $installed = $role -ceq 'host' -or $Mode -cne 'missing'
        $english = $role -ceq 'one' -and $installed
        if ($installed) {
            $rows += if ($role -ceq 'host') { 'preset fighter=10 duelStun=30' } else { 'preset fighter=6 duelStun=15' }
            $rows += "OK channel $advancedChannel",'OK fighter default 8 and range 2 to 30',
                'OK DuelStunTenths default 15 and range 5 to 100',
                'OK advanced frame 383 including epoch and tuning 67, task frame 33',
                'OK action packet 5 bytes, medium afterlife command 5',
                'OK puppet request 52 and bowl effect 23',
                'OK tarot request 28 result 39, gamble ready 16 notice 54','OK tarot is support 14 and gambler is style 8',
                'OK TarotCooldown default 30 and range 10 to 120','OK GambleRange default 6 and range 2 to 12',
                'OK GambleSeconds default 6 and range 2 to 10','OK GambleCooldown default 30 and range 15 to 120',
                'OK gun recall default 90 and range 30 to 180',
                'OK cage hunger defaults on','OK move empty cage defaults on',
                'OK MoleSwapTenths default 30 and range 10 to 100',
                'OK ScoutRest default 6 and range 0 to 60','OK SpiritRest default 0 and range 0 to 60',
                'OK eleven mouse jobs and eight chef styles default on, poison and priority default off','OK wisp is ranger 13',
                'OK both root switches default on','OK cage timing defaults on','OK ritual scaling not bound','OK cage timing flag 16 and report 21',
                'OK quick poisoning defaults off','OK quick poisoning flag 32, all features 63',
                'OK fifteen tarot chances default auto and range -1 to 100',
                'OK care 30, snare 17 and prompt 24, warden ends 25 and holds 26',
                'OK random phone number defaults on','OK four goals default on and old settings unbound'
        }
        $rows += 'OK exact configuration inventory'
        $rows += if (!$installed) { 'config keys=0 advanced=0 synced=0 hostOnly=0 rats=0 styles=0' }
            elseif ($maps) { 'config keys=136 advanced=128 synced=67 hostOnly=1 rats=11 styles=8' }
            else { 'config keys=131 advanced=128 synced=67 hostOnly=1 rats=11 styles=8' }
        $rows += Get-FixtureFighter fighter 10
        $echo = "Title=$(Get-LobbyLabel 'roles:style.listen' $english) | Note=$(Get-LobbyLabel 'chef.listen,2.5' $english)"
        foreach ($id in 'skill.warning','skill.listen-scan','skill.echo') {
            $seconds = if ($id -ceq 'skill.warning') { '0.5' } elseif ($id -ceq 'skill.listen-scan') { '2.5' } else { '1.5' }
            $title = Get-LobbyLabel $id $english
            $echo += if ($role -ceq 'host') { " | Step=$title/-/$seconds/+" } else { " | Value=$title/$seconds" }
        }
        $rows += "view=echo active=[$echo]"
        $rows += "view=second-strike active=[Title=$(Get-LobbyLabel 'page.listen-follow' $english) | Note=$(Get-LobbyLabel 'chef.listen-follow,6' $english)]"
        $rows += "view=phantom active=[Title=$(Get-LobbyLabel 'roles:style.cloak' $english) | Note=$(Get-LobbyLabel 'chef.cloak,8,1.5,1.5' $english) | Note=$(Get-LobbyLabel 'chef.cloak-move,1,50' $english)]"
        $rows += "view=exile active=[Title=$(Get-LobbyLabel 'roles:style.exile' $english) | Note=$(Get-LobbyLabel 'chef.exile,30' $english) | Note=$(Get-LobbyLabel 'chef.exile-return,20' $english)]"
        $recallLabel = Get-LobbyLabel 'skill.gun-recall-cd' $english
        $jumpLabel = Get-LobbyLabel 'skill.mole-swap' $english
        $jump = if ($role -ceq 'host') { "Step=$jumpLabel/-/3.0/+" } else { "Value=$jumpLabel/3.0" }
        $rows += "view=shepherd active=[Title=$(Get-LobbyLabel 'roles:style.shepherd' $english) | $jump | Note=$(Get-LobbyLabel 'chef.shepherd,3' $english) | Note=$(Get-LobbyLabel 'chef.mole-food,10' $english)]"
        $rows += Get-FixtureGunslinger gunslinger '3.0'
        $toggleKind = if ($role -eq 'host') { 'Toggle' } else { 'Value' }
        $featureKind = if ($role -eq 'host') { 'Feature' } else { 'FeatureValue' }
        $toggle = if ($role -eq 'host') { '关闭','开启' } else { 'Off','On' }
        $links = "Button=$(Get-LobbyLabel 'page.rats' $english) | Button=$(Get-LobbyLabel 'page.chefs' $english)"
        $rulesLabel = "Note=$(Get-LobbyLabel 'home.roles' $english) | $links"
        $wardenNotes = "Note=$(Get-LobbyLabel 'chef.scarecrow' $english) | Note=$(Get-LobbyLabel 'chef.return' $english)"
        $wardenZh = "Note=$(Get-LobbyLabel 'chef.scarecrow') | Note=$(Get-LobbyLabel 'chef.return')"
        $rulesTitle = "Title=$(Get-LobbyLabel 'page.advanced' $english)"
        $balanceScope = "Note=$(Get-LobbyLabel 'skill.rebalance-scope' $english)"
        $balanceCurrent = "Note=$(Get-LobbyLabel 'skill.rebalance-current' $english)"
        $balance = if ($role -eq 'host') { "Button=$(Get-LobbyLabel 'skill.rebalance') | $balanceScope" } else { $balanceScope }
        $homeNotice = "Note=$(Get-LobbyLabel 'home.notice' $english)"
        $taskNotice = "Note=$(Get-LobbyLabel 'tasks.solo' $english)"
        $switchRows = "$homeNotice | $featureKind=$(Get-LobbyLabel 'host.enabled' $english)/$($toggle[1]) | $rulesLabel | $featureKind=$(Get-LobbyLabel 'host.tasks' $english)/$($toggle[1])"
        $scan = Get-LobbyLabel 'skill.scan-rest' $english
        $spirit = Get-LobbyLabel 'skill.spirit-rest' $english
        $scanRow = if ($role -eq 'host') { "Step=$scan/-/6/+" } else { "Value=$scan/6" }
        $spiritRow = if ($role -eq 'host') { "Step=$spirit/-/0/+" } else { "Value=$spirit/0" }
        $rows += "view=scout active=[Title=$(Get-LobbyLabel 'roles:job.scout' $english) | $scanRow | Note=$(Get-LobbyLabel 'job.scout' $english)]"
        $rows += "view=medium active=[Title=$(Get-LobbyLabel 'roles:job.medium' $english) | $spiritRow | Note=$(Get-LobbyLabel 'job.medium' $english)]"
        foreach ($job in 'trickster','puppeteer') {
            $visible = "Title=$(Get-LobbyLabel "roles:job.$job" $english) | Note=$(Get-LobbyLabel "job.$job" $english)"
            foreach ($stat in $ratSliders[$job].Split(' ')) {
                $name,$amount = $stat.Split('=')
                if ($name -ceq 'boost') { $visible += " | Note=$(Get-LobbyLabel 'job.trickster.boost' $english)" }
                if ($amount -match '^(\d+)0/10$') { $amount = $Matches[1] + '.0' }
                $title = Get-LobbyLabel "skill.$name" $english
                $visible += if ($role -ceq 'host') { " | Step=$title/-/$amount/+" } else { " | Value=$title/$amount" }
            }
            $rows += "view=$job active=[$visible]"
        }
        $tarotLabel = Get-LobbyLabel 'roles:job.tarot' $english
        $gamblerLabel = Get-LobbyLabel 'roles:style.gambler' $english
        $label = Get-LobbyLabel 'skill.tarot-cd' $english
        $skill = if ($role -ceq 'host') { "Step=$label/-/30/+" } else { "Value=$label/30" }
        $rows += "view=tarot active=[Title=$tarotLabel | Note=$(Get-LobbyLabel 'job.tarot' $english) | $skill | Button=$(Get-LobbyLabel 'page.odds' $english)]"
        $rows += Get-FixtureChances odds
        foreach ($group in $chanceGroups.Keys) { $rows += Get-FixtureChances "odds-$group" $group }
        if ($english) {
            $rows += Get-FixtureChances odds-move-zh move $false
            $rows += Get-FixtureChances odds-move-en move
            $rows += 'OK guest language switched without editing host or guest values odds-move'
        }
        $rows += 'OK tarot chance pages keep the preset','OK independent tarot edit odds-one','OK tarot chances fully restored'
        $rows += Get-FixtureGambler gambler $english
        $rows += Get-FixtureCommon common 1
        $rows += Get-FixtureCooldowns cooldowns $english
        $wispLabel = Get-LobbyLabel 'roles:job.wisp' $english
        $rows += "view=wisp active=[Title=$wispLabel | Note=$(Get-LobbyLabel 'job.wisp,10,1.5' $english) | Note=$(Get-LobbyLabel 'job.wisp.note' $english)]"
        $rows += Get-FixtureTasks tasks 1
        $rows += Get-FixturePool pool
        $rows += "view=rules active=[$rulesTitle | $balance | $switchRows]"
        $rows += "OK role page rows=$(if ($role -ceq 'host') { 16 } else { 15 }) readable and inside screen"
        $rows += Get-FixtureRoles advanced
        $chefIntro = "Title=$(Get-LobbyLabel 'page.chefs' $english) | Note=$(Get-LobbyLabel 'chef.draw' $english)"
        $rows += if ($role -eq 'host') {
                'view=rats active=[Button=返回职业与任务 | Feature=幽影鼠/关闭 | Feature=塔罗师/开启]',"view=chef active=[Button=返回职业与任务 | $chefIntro | Feature=赌徒/开启]"
        } elseif ($english) {
                'view=rats active=[Button=Back to Roles & Tasks | FeatureValue=Magician/Off | FeatureValue=Brawler/On | FeatureValue=Wisp/Off | FeatureValue=Tarot Reader/On]'
        } else {
                'view=rats active=[Button=Back to 职业与任务 | FeatureValue=幽影鼠/Off | FeatureValue=塔罗师/On]'
        }
        if ($role -ceq 'host') {
            $rows += 'labels language=zh source=host readonly=False',
                "view=warden active=[Title=守望者 | Step=机器厨师时长（秒）/-/13/+ | $wardenZh]"
        }
        elseif ($english) {
            $rows += 'labels language=en source=local readonly=True',
                'view=room active=[Title=Room & Rescue | Value=Player limit/12 | Note=2 connected]',
                "view=chef active=[Button=Back to Roles & Tasks | $chefIntro | FeatureValue=Echo/On | FeatureValue=Warden/On | FeatureValue=Phantom/Off | FeatureValue=Shepherd/On | FeatureValue=Hunter/On | FeatureValue=Gunslinger/Off | FeatureValue=Exiler/Off | FeatureValue=Gambler/On]",
                "view=warden active=[Title=Warden | Value=Robot chef duration (s)/13 | $wardenNotes]",
                "view=warden-zh active=[Title=守望者 | Value=机器厨师时长（秒）/13 | $wardenZh]",
                "view=warden-en active=[Title=Warden | Value=Robot chef duration (s)/13 | $wardenNotes]",
                'OK guest language switched without editing host or guest values warden',
                (Get-FixtureCooldowns cooldowns-zh $false),
                (Get-FixtureCooldowns cooldowns-en $true),
                'OK guest language switched without editing host or guest values cooldowns',
                "view=pool-zh active=[Note=$(Get-LobbyLabel 'pool.draw') | Value=扩展任务优先/关闭 | Note=$(Get-LobbyLabel 'pool.priority-note') | Value=两台微波炉同时运转/开启 | Note=$(Get-LobbyLabel 'pool.ovens-note') | Value=堵住男女厕马桶/开启 | Note=$(Get-LobbyLabel 'pool.toilets-note,4') | Value=偷走戒指和预订牌/开启 | Note=$(Get-LobbyLabel 'pool.heist-note') | Value=回头点灯/开启 | Note=$(Get-LobbyLabel 'pool.relight-note') | Note=$(Get-LobbyLabel 'map.goals,4')]",
                'OK guest language switched without editing host or guest values pool',
                "view=sites active=[Note=$(Get-LobbyLabel 'map.sites,384' $english)]"
            $rows += Get-FixturePool pool-en
            $rows += Get-FixtureGambler gambler-zh $false
            $rows += Get-FixtureGambler gambler-en $true
            $rows += 'OK guest language switched without editing host or guest values gambler'
        } else {
            $rows += 'labels language=zh source=fallback readonly=True',
                'view=room active=[Title=房间与救援 | Value=总人数/12 | Note=已连入 2 人]',
                "view=chef active=[Button=Back to 职业与任务 | $chefIntro | FeatureValue=回声者/On | FeatureValue=守望者/On | FeatureValue=隐行者/Off | FeatureValue=牧羊人/On | FeatureValue=追猎者/On | FeatureValue=枪手/Off | FeatureValue=放逐者/Off | FeatureValue=赌徒/On]",
                "view=warden active=[Title=守望者 | Value=机器厨师时长（秒）/13 | $wardenZh]"
        }
        if ($maps) {
            $rows += "OK channel ratlab.rooms.7.$version",'OK host drawing navigation preserves selections',
                'OK random overhaul draw 0 code 25','OK random overhaul draw 1 code 26',
                'OK manual room 7 code 17 layout 1','OK manual room 8 code 18 layout 2',
                'OK manual room 9 code 19 layout 3','OK manual room 10 code 20 layout 4',
                'OK manual room 12 code 21 layout 8','OK manual room 13 code 22 layout 9',
                'OK manual room 14 code 23 layout 11','OK manual room 15 code 24 layout 12',
                'OK manual room 16 code 25 layout 13','OK manual room 17 code 26 layout 15',
                'OK manual room 18 code 27 layout 17','OK manual room 19 code 28 layout 21',
                'OK manual room 20 code 29 layout 22','OK manual room 21 code 30 layout 23',
                'OK manual room 22 code 31 layout 16'
        }
        $rootDigests = @{}
        foreach ($stage in $stages) {
            $chanceBlock = if ($fixtureOdds.ContainsKey($stage)) { $fixtureOdds[$stage] } else { $fixtureOdds['odds-restored'] }
            $current = $stage -in 'balance-current','balance-applied'
            $balanced = $stage -cin 'balance-current','balance-guess','balance-applied'
            $applyFighter = $balanced -and $Fault -cne 'ignoredFighterBalance' -or ($stage -ceq 'balance-restored' -and $Fault -ceq 'lostFighterPreset')
            $applyDuel = $balanced -and $Fault -cne 'ignoredDuelBalance' -or ($stage -ceq 'balance-restored' -and $Fault -ceq 'lostDuelPreset')
            $stunRows = if ($applyDuel) { $balancedDuelRows } else { $duelRows }
            $stun = if ($applyDuel -and !($stage -ceq 'balance-applied' -and $Fault -ceq 'staleDuelHint')) { '1.5' } else { '3' }
            $presses = if ($applyFighter) { 8 } else { 10 }
            $balanceKey = if ($current) { 'skill.rebalance-current' } else { 'skill.rebalance-scope' }
            $balanceLine = "D\t$(Get-LobbyLabel $balanceKey)"
            $guess = if ($stage -eq 'balance-guess' -or ($stage -eq 'balance-applied' -and $Fault -eq 'staleGuess')) { 7 } else { 6 }
            $cooldown = if ($stage -eq 'balance-guess' -or ($stage -eq 'balance-applied' -and $Fault -ne 'resetOtherSkill')) { 31 } else { 30 }
            $warden = if ($stage -like 'balance-*' -and ($stage -ne 'balance-restored' -or $Fault -eq 'unrestoredBalance')) { 10 } else { 13 }
            $bit = if ($stage -eq 'on') { '1' } else { '0' }
            $shuffle = [int]($stage -ne 'ShuffleGoals-changed')
            $phone = [int]($stage -ne 'RandomPhone-changed')
            $timing = [int]($stage -ne 'CageCheck-changed')
            $pool = [int]($stage -ne 'ExpandedGoals-changed')
            $priority = [int]($stage -eq 'GoalPriority-changed')
            $ovens = [int]($stage -ne 'GoalOvens-changed')
            $toilets = [int]($stage -ne 'GoalToilets-changed')
            $heist = [int]($stage -ne 'GoalHeist-changed')
            $relight = [int]($stage -ne 'GoalRelight-changed')
            $poison = [int]($stage -eq 'PoisonAlarm-changed')
            $fast = [int]($stage -eq 'FastPoison-changed')
            $cageHunger = [int]($stage -ne 'CageHunger-changed')
            $moveCage = [int]($stage -ne 'MoveEmptyCage-changed')
            $wisp = [int]($stage -eq 'Wisp-changed')
            $tarot = [int]($stage -ne 'Tarot-changed')
            $gambler = [int]($stage -ne 'Gambler-changed')
            $state = if ($choices.ContainsKey($stage)) { $stateFor[$stage] } else { $stage }
            $roles = $state -notin 'tasks-only','neither'
            $tasks = $state -notin 'roles-only','neither'
            $selected = '0000'
            $screenId = 0
            $layoutKey = $null
            if ($choices.ContainsKey($stage)) {
                $selected = $choices[$stage].Substring(0,$choices[$stage].Length-1)
                $screenId = [int]::Parse($choices[$stage][-1])
                $roomNumber = [int]$selected.Substring(1,$selected.Length-3)
                $rows += "map stage=$stage mode=$($selected[0]) room=$roomNumber layout=$($selected[-2]) drawing=$($selected[-1]) screen=$screenId readonly=$($role -eq 'one')",
                    "OK restaurant presets preserved $stage","OK readable map hints $stage","OK named selection $stage","OK matching selection $stage"
                $page = 0
                if ($browseFor.ContainsKey($stage)) {
                    $inputKey,$values,$page,$changes = $browseFor[$stage].Split(' ')
                    $page = [int]$page
                    if ($changes -eq '-') { $rows += "OK browser navigation without edits $stage" }
                    $count = if ($changes -eq '-') { 0 } else { $changes.Split(',').Count }
                    $rows += if ($english) { "browser stage=$stage action=observe page=0 writes=0" }
                        else { "browser stage=$stage action=$inputKey page=$page writes=$count" }
                }
                $visible = @("Button=$($catalog['api:page.back'][[int]$english])", "Title=$(Get-LobbyLabel 'rooms.menu' $english)")
                $mapRows = @(Get-FixtureMap $selected $screenId)
                foreach ($row in $mapRows) {
                    $title,$option = $row.Split('|')
                    $name = Get-LobbyLabel $title $english
                    if (!$option) { $visible += "Note=$name"; continue }
                    $label = Get-LobbyLabel $option $english
                    if ($english -and $title -ceq 'rooms.map') {
                        $stale = @{
                            'choice-combined-32' = 'staleCrossOnReturn','rooms.cross'
                            'choice-combined-38' = 'staleEastOnReturn','rooms.east-layout'
                            'choice-combined-39' = 'staleDispatchOnReturn','rooms.dispatch-layout'
                            'choice-combined-40' = 'staleGravityOnReturn','rooms.gravity-layout'
                        }
                        if ($Fault -ceq "manualLanguage-$roomNumber") { $label = Get-LobbyLabel $option }
                        if ($Fault -ceq "manualBack-$faultRoom" -and $stage -ceq "choice-combined-$(49 - $faultRoom)") {
                            $label = Get-LobbyLabel $fixtureLayouts[$faultRoom - 7] $true
                        }
                        if ($stale.ContainsKey($stage) -and $Fault -ceq $stale[$stage][0]) {
                            $label = Get-LobbyLabel $stale[$stage][1] $true
                        }
                    }
                    if ($english -and $stage -eq 'choice-combined-41' -and $title -ceq 'rooms.choose' -and $Fault -eq 'staleKitchenOnReturn') {
                        $label = Get-LobbyLabel 'rooms.open-kitchen-layout' $true
                    }
                    if ($english) { $visible += "ChoiceValue=$name/$label" }
                    else {
                        $ordinal = Get-FixtureChoice $title $roomNumber $selected $screenId
                        $visible += "Choice=$name/$label ($ordinal)/</>"
                        if ($title -ceq 'rooms.map') { $visible += Get-FixtureBrowseButtons $page $roomNumber }
                    }
                }
                if ($selected[0] -eq '1' -and $roomNumber -ge 7) {
                    $layoutKey = $fixtureLayouts[$roomNumber - 7]
                    if ($Fault -eq 'visibleLayoutDivider' -or ($english -and
                        (($Fault -eq 'visibleCrossDivider' -and $roomNumber -eq 13) -or
                         ($Fault -eq 'visibleDispatchDivider' -and $roomNumber -eq 14) -or
                         ($Fault -eq 'visibleKitchenDivider' -and $roomNumber -eq 16) -or
                         ($Fault -eq 'visibleGravityDivider' -and $roomNumber -eq 17) -or
                         ($Fault -eq 'visibleEastDivider' -and $roomNumber -eq 15)))) {
                        $visible += Get-FixtureValue screen screen-west
                    }
                } elseif ($selected[0] -in '2','3' -and $Fault -eq 'visibleChallengeDivider') {
                    $visible += Get-FixtureValue screen screen-west
                }
                $rows += "view=$stage active=[$($visible -join ' | ')]"
            } elseif ($stage -in 'tasks-only','neither','roles-only','combined') {
                $rows += Get-FixtureRootMode $stage $roles $tasks
                $rows += "rules stage=$stage roles=$roles tasks=$tasks readonly=$($role -eq 'one')",
                    "OK independent root switch $stage","OK matching rules $stage"
                if ($maps) { $rows += "OK initial named map selection $stage","OK original map restored $stage" }
            } elseif ($stage -like 'odds-*') {
                $rows += "OK independent tarot edit $stage","OK matching tarot chances $stage"
                if ($stage -eq 'odds-restored') { $rows += Get-FixtureChances $stage }
                else { $rows += Get-FixtureChances $stage rare }
                if ($stage -eq 'odds-zero') { $rows += Get-FixtureChances "$stage-auto" food $english $stage }
                if ($stage -eq 'odds-release') { $rows += Get-FixtureChances "$stage-auto" move $english $stage }
            } elseif ($stage -like 'balance-*') {
                $shown = if ($current) { $balanceCurrent } else { $balance }
                if ($role -eq 'one' -and $stage -eq 'balance-applied' -and $Fault -eq 'staleBalance') { $shown = $balance }
                if ($role -eq 'host' -and $stage -eq 'balance-current' -and $Fault -eq 'currentWithButton') {
                    $shown += " | Button=$(Get-LobbyLabel 'skill.rebalance')"
                }
                $rows += "view=$stage active=[$rulesTitle | $shown | $switchRows]","OK matching balance $stage"
                if ($stage -eq 'balance-applied') {
                    $rows += Get-FixtureGunslinger gunslinger-balanced '1.5'
                    $rows += Get-FixtureGunslinger gunslinger-restored '3.0'
                    $rows += Get-FixtureFighter fighter-balanced 8
                    $rows += Get-FixtureFighter fighter-restored 10
                }
                if ($stage -eq 'balance-current') {
                    $rows += Get-FixtureRoles advanced-current
                }
            } elseif ($stage -like 'FighterTugs-*') {
                $rows += "OK independent fighter step $stage","OK matching fighter presses $stage"
                $rows += Get-FixtureFighter $stage $(if ($stage -eq 'FighterTugs-increased') { 12 } else { 10 })
            } elseif ($stage -match '-(changed|restored)$') {
                $rows += "OK isolated switch $stage","OK matching switch $stage"
                if ($stage -match '^Goal(Priority|Ovens|Toilets|Heist|Relight)-') {
                    $rows += "OK goal leaves master on $stage"
                    $rows += Get-FixturePool $stage $ovens $toilets $heist $relight $priority
                } elseif ($stage -like 'Wisp-*') {
                    $rows += "view=$stage active=[$featureKind=$wispLabel/$($toggle[$wisp])]"
                } elseif ($stage -like 'Tarot-*') {
                    $rows += "view=$stage active=[$featureKind=$tarotLabel/$($toggle[$tarot])]"
                } elseif ($stage -like 'Gambler-*') {
                    $rows += "view=$stage active=[$featureKind=$gamblerLabel/$($toggle[$gambler])]"
                } elseif ($stage -like 'CageHunger-*' -or $stage -like 'MoveEmptyCage-*') {
                    $rows += Get-FixtureCommon $stage $cageHunger $moveCage
                } elseif ($stage -like 'RandomPhone-*') {
                    $rows += Get-FixtureTasks $stage $phone
                } elseif ($stage -match '^(PoisonAlarm|FastPoison|CageCheck)-') {
                    $rows += Get-FixtureRoles $stage $timing $poison $fast
                }
            }
            $challenge = $selected[0] -in '2','3'
            $noticeKey = if ($challenge) { 'home.challenge' } elseif (!$roles -and !$tasks) { 'home.both-off' } else { 'home.notice' }
            if ($Fault -ceq 'wrongBothTag' -and $stage -ceq 'neither') { $noticeKey = 'home.notice' }
            if ($Fault -ceq 'bothDuringChallenge' -and $stage -ceq 'choice-neither-16') { $noticeKey = 'home.both-off' }
            $paused = Get-LobbyLabel 'home.challenge'
            $notice = Get-LobbyLabel $noticeKey
            if ($stage -in 'choice-combined-4','choice-combined-5','choice-combined-6') {
                $kind = if ($role -eq 'host') { 'Feature' } else { 'FeatureValue' }
                $on = if ($role -eq 'host') { '开启' } else { 'On' }
                $taskOn = if ($Fault -eq 'guestShowsOff' -and $role -eq 'one' -and $stage -eq 'choice-combined-5') { 'Off' } else { $on }
                $shownKey = if ($Fault -eq 'stalePausedView' -and $stage -eq 'choice-combined-6') { 'home.challenge' } else { $noticeKey }
                $visible = "Note=$(Get-LobbyLabel $shownKey $english) | $kind=$(Get-LobbyLabel 'host.enabled' $english)/$on | $kind=$(Get-LobbyLabel 'host.tasks' $english)/$taskOn"
                $rows += "view=rules-$stage active=[$visible | $links]","OK both presets visible without edits $stage"
            }
            $preview = if ($challenge) { "D\t$paused" }
                elseif ($roles) { 'D\t按当前人数，抽到职业 1 只，普通鼠 0 只。' } else { 'D\t职业对抗已关，开局不抽鼠职。' }
            $off = if (!$tasks) { 'D\t任务异化已关。可先设置，开启后生效。' }
            $solo = if (!$challenge -and $tasks -and !$roles) { "D\t$tasksSolo" }
            $taskHomeNote = if ($solo) { $solo } else { "D\t$(Get-LobbyLabel 'home.tasks')" }
            $misplaced = $null
            if ($solo) {
                if ($Fault -eq 'noSoloRoot') { $taskHomeNote = $null }
                if ($Fault -eq 'noSoloDetail') { $solo = $null }
                if ($Fault -eq 'wrongSoloParent') { $misplaced = $taskHomeNote; $taskHomeNote = $null }
            }
            $taskIntro = if ($challenge) { "D\t$paused" } elseif (!$tasks) { $off } else { $solo }
            if ($Fault -eq 'misplacedPause' -and $stage -eq 'choice-combined-4') { $misplaced = $taskIntro; $taskIntro = $null }
            if ($Fault -eq 'staleSolo' -and $stage -eq 'choice-tasks-only-4') { $taskHomeNote = "D\t$tasksSolo" }
            if ($Fault -eq 'staleOff' -and $stage -eq 'choice-neither-16') { $taskIntro += "\n$off" }
            if ($Fault -eq 'liveRoles' -and $stage -eq 'choice-combined-5') { $preview = 'D\t按当前人数，抽到职业 1 只，普通鼠 0 只。' }
            $scope = if ($tasks -and $shuffle) { "D\t$(Get-LobbyLabel $sitesTag)\t@$sitesTag" }
                elseif ($tasks -and $Fault -ne 'missingOriginalSites') { 'D\t任务保持原位。重新开启随机任务点后沿用预设。' }
            $summary = if ($tasks -and $pool) { "D\t$(Get-LobbyLabel "map.goals,$($ovens + $toilets + $heist + $relight)")" }
                elseif ($tasks -and $Fault -ne 'missingDisabledPool') { 'D\t扩展任务池已关。下局沿用原版任务，保留你的选择。' }
            $rules = [regex]::Unescape((@(
                'P\t\t','P\tratlab.qol\t房间与救援','N\t总人数\t12\t1','D\t已连入 2 人','E',
                'P\tratlab.advanced\t职业与任务',$balanceLine,"D\t$notice","F\tratlab.advanced/host.enabled\t职业对抗\t$([int]$roles)",'N\t技能鼠上限\t3\t1',$preview,
                'P\tratlab.advanced/host.enabled/page.common\t厨师通用',
                'P\tratlab.advanced/host.enabled/page.common/page.cooldowns\t基础冷却',"D\t$(Get-LobbyLabel 'skill.chef-note')",$cooldownRows,'E',
                'B\t大房抱鼠加速\t1','B\t屏息\t1',$breathRows,
                "B\t厨师可搬空笼\t$moveCage",$cageRow,"B\t笼内饥饿加速\t$cageHunger","D\t$(Get-LobbyLabel 'chef.cage-hunger')",'E',
                'B\t鼠夹与受伤\t0',"D\t$(Get-LobbyLabel 'map.traps')","D\t$(Get-LobbyLabel 'map.heal')",
                "B\t开笼时机判定\t$timing","D\t$(Get-LobbyLabel 'map.cage-check')",
                "B\t毒饵警报\t$poison","D\t$(Get-LobbyLabel 'map.poison-alarm')",
                "B\t快速下药\t$fast","D\t$(Get-LobbyLabel 'map.fast-poison')",'E',
                "D\t$(Get-LobbyLabel 'home.roles')",
                'P\tratlab.advanced/page.rats\t老鼠职业',
                $ratRows.Replace('10\t1\t@skill.escape',"$presses\t1\t@skill.escape").Replace('幽影鼠\t0',"幽影鼠\t$wisp").Replace('塔罗师\t1',"塔罗师\t$tarot").Replace('@ODDS@',$chanceBlock),$preview,'E',
                'P\tratlab.advanced/page.chefs\t厨师流派',"D\t$(Get-LobbyLabel 'chef.draw')",
                'F\tratlab.advanced/page.chefs/style.listen\t回声者\t1',$echoRows,"D\t$(Get-LobbyLabel 'chef.listen,2.5')",
                'P\tratlab.advanced/page.chefs/style.listen/page.listen-follow\t再次敲锅',
                $followRows,"D\t$(Get-LobbyLabel 'chef.listen-follow,6')",'E','E',
                'F\tratlab.advanced/page.chefs/style.scarecrow\t守望者\t1',"D\t$(Get-LobbyLabel 'chef.scarecrow')",
                $wardenRows.Replace('13\t1\t@skill.scarecrow',"$warden\t1\t@skill.scarecrow"),"D\t$(Get-LobbyLabel 'chef.return')",'E',
                "F\tratlab.advanced/page.chefs/style.cloak\t隐行者\t$bit",
                $cloakRows,"D\t$(Get-LobbyLabel 'chef.cloak,8,1.5,1.5')","D\t$(Get-LobbyLabel 'chef.cloak-move,1,50')",'E',
                'F\tratlab.advanced/page.chefs/style.shepherd\t牧羊人\t1',$moleRows,
                "D\t$(Get-LobbyLabel 'chef.shepherd,3')","D\t$(Get-LobbyLabel 'chef.mole-food,10')",'E',
                'F\tratlab.advanced/page.chefs/style.hunter\t追猎者\t1',$hunterRows,"D\t$(Get-LobbyLabel 'skill.hunt-note,3')",'E',
                'F\tratlab.advanced/page.chefs/style.gunslinger\t枪手\t0',$stunRows,"D\t$(Get-LobbyLabel "chef.gunslinger,10,3,$stun")",'E',
                'F\tratlab.advanced/page.chefs/style.exile\t放逐者\t0',$exileRows,"D\t$(Get-LobbyLabel 'chef.exile,30')","D\t$(Get-LobbyLabel 'chef.exile-return,20')",'E',
                "F\tratlab.advanced/page.chefs/style.gambler\t赌徒\t$gambler",
                $gamblerRows.Replace('6\t1\t@skill.gamble-time',"$guess\t1\t@skill.gamble-time").Replace('30\t1\t@skill.gamble-cd',"$cooldown\t1\t@skill.gamble-cd"),
                "D\t$(Get-LobbyLabel "chef.gambler,6,$guess")",'E','E',
                "F\tratlab.advanced/host.tasks\t任务异化\t$([int]$tasks)",$taskIntro,
                "F\tratlab.advanced/host.tasks/host.expanded-goals\t扩展任务池\t$pool",
                "D\t$(Get-LobbyLabel 'pool.draw')","B\t扩展任务优先\t$priority","D\t$(Get-LobbyLabel 'pool.priority-note')",
                "B\t两台微波炉同时运转\t$ovens","D\t$(Get-LobbyLabel 'pool.ovens-note')",
                "B\t堵住男女厕马桶\t$toilets","D\t$(Get-LobbyLabel 'pool.toilets-note,4')",
                "B\t偷走戒指和预订牌\t$heist","D\t$(Get-LobbyLabel 'pool.heist-note')",
                "B\t回头点灯\t$relight","D\t$(Get-LobbyLabel 'pool.relight-note')",$summary,$off,$misplaced,'E',
                $summary,
                "F\tratlab.advanced/host.tasks/host.goals\t随机任务点\t$shuffle",
                'B\t警报器和接线盒\t1','B\t咖啡机、电视、酒瓶和微波炉\t1','B\t保险箱和密码纸\t1',$scope,$off,'E',$scope,'B\t随机复活法阵\t1',
                "B\t随机电话号码\t$phone","D\t$(Get-LobbyLabel 'map.random-phone')",
                'B\t任务锁定\t0',"D\t$(Get-LobbyLabel 'map.lock-trigger')",'E',$taskHomeNote,'E','') -join '\n')) -replace '\n+',[char]10
            if ($maps) {
                $hint = '\nD\t短局固定两项任务，不分职业。切回餐厅后沿用原设置。'
                # Build the localized snapshot separately from the screen dump, including hidden presets.
                $parts = foreach ($row in Get-FixtureMap $selected $screenId) {
                    $title,$option = $row.Split('|')
                    $name = Get-LobbyLabel $title
                    if ($option) { "C\t$name\t$(Get-LobbyLabel $option)" }
                    else { "D\t$name" }
                }
                $choice = $parts -join '\n'
                if ($layoutKey) {
                    $swapTitle = switch ($Fault) {
                        'wrongTables' { '11200','随机大改' }
                        'wrongCross' { '11300','四桌换位' }
                        'wrongDispatch' { '11400','两间房，四张桌' }
                        'wrongEast' { '11500','三门配货间' }
                        'wrongKitchen' { '11600','洗杯后廊' }
                        'wrongGravity' { '11700','开放厨房' }
                    }
                    if ($swapTitle -and $selected -eq $swapTitle[0]) {
                        $choice = $choice.Replace("C\t地图\t$(Get-LobbyLabel $layoutKey)","C\t地图\t$($swapTitle[1])")
                    }
                    $swapNote = switch ($Fault) {
                        'wrongCrossNote' { '11300','rooms.tables-note' }
                        'wrongDispatchNote' { '11400','rooms.cross-note' }
                        'wrongEastNote' { '11500','rooms.dispatch-layout-note' }
                        'wrongKitchenNote' { '11600','rooms.east-layout-note' }
                        'wrongGravityNote' { '11700','rooms.open-kitchen-layout-note' }
                    }
                    if ($swapNote -and $selected -eq $swapNote[0]) {
                        $choice = $choice.Replace((Get-LobbyLabel "$layoutKey-note"),(Get-LobbyLabel $swapNote[1]))
                    }
                    if ($Fault -ceq "manualNote-$roomNumber") {
                        $choice = $choice.Replace((Get-LobbyLabel "$layoutKey-note"),(Get-LobbyLabel 'rooms.gravity-layout-note'))
                    }
                    if ($Fault -eq 'lostLayoutNote') { $choice = $choice.Replace("\nD\t$(Get-LobbyLabel 'rooms.reorder-settings')",'') }
                    if ($Fault -eq 'layoutChallenge') { $choice += $hint }
                    if ($Fault -eq 'wrongCentral') { $choice = $choice.Replace('长桌居中','前厅长桌横摆') }
                    if ($Fault -eq 'wrongRandom') { $choice = $choice.Replace('随机大改','随机') }
                    if ($Fault -eq 'layoutMismatch') { $choice = $choice.Replace('前厅长桌横摆','办公室与储藏室对调') }
                    if ($Fault -eq 'layoutDivider') { $choice += '\nC\t桌间隔断\t靠厨房开洞' }
                } elseif (!$challenge) {
                    if (($Fault -eq 'dividerNotRestored' -and $stage -eq 'choice-combined-62') -or
                        ($Fault -eq 'lostLayoutScreen' -and $stage -eq 'choice-combined-47')) {
                        $choice = $choice.Replace('靠厨房开洞','保留原布局')
                    }
                    if ($Fault -eq 'missingDividerNote') { $choice = $choice.Replace("\nD\t$(Get-LobbyLabel 'rooms.screen-note')",'') }
                }
                if ($Fault -eq 'leakedDividerChoice' -and $challenge) { $choice += '\nC\t桌间隔断\t保留原布局' }
                if ($Fault -eq 'wrongDivider' -and $stage -eq 'choice-combined-9') { $choice = $choice.Replace('靠窗开洞','靠厨房开洞') }
                if ($Fault -eq 'manualShutdown' -and $stage -eq 'choice-combined-4') {
                    $choice = $choice.Replace($hint,$hint + '\nD\t短局需在「职业与任务」关闭「职业对抗」和「任务异化」。')
                }
                if ($Fault -eq 'staleFolder' -and $stage -eq 'choice-neither-34') { $choice += '\nD\tBepInEx/config/RatLab/Layouts/' }
                if ($Fault -eq 'wrongPantry' -and $selected -eq '1600') { $choice = $choice.Replace('传菜间','转向值班室') }
                if ($Fault -eq 'randomPantry' -and $selected -eq '1000') { $choice = $choice.Replace((Get-LobbyLabel 'rooms.passage-random'), (Get-LobbyLabel 'rooms.passage')) }
                if ($Fault -eq 'pausedExpansion' -and $selected -eq '1000') { $choice += $hint }
                if ($Fault -eq 'missingPlainHint' -and $stage -eq 'choice-neither-16') { $choice = $choice.Replace($hint,'') }
                if ($Fault -eq 'missingRolesHint' -and $stage -eq 'choice-roles-only-4') { $choice = $choice.Replace($hint,'') }
                if ($Fault -eq 'missingTasksHint' -and $stage -eq 'choice-tasks-only-5') { $choice = $choice.Replace($hint,'') }
                if ($Fault -eq 'lostPreset' -and $stage -eq 'choice-combined-4') { $rules = $rules -creplace '职业对抗\t1','职业对抗	0' }
                if ($Fault -eq 'stalePause' -and $stage -eq 'choice-combined-6') { $rules = $rules.Replace($notice,$paused) }
                if ($Fault -eq 'noRequirements') { $choice = $choice.Replace('2–16 人','人数不限') }
                $rules += [regex]::Unescape("P\tratlab.rooms\t地图与房间\n$choice\nE\n")
            }
            if ($Fault -eq 'linkedTasks' -and $stage -eq 'tasks-only') { $rules = $rules -creplace '任务异化\t1','任务异化	0' }
            if ($Fault -eq 'linkedRoles' -and $stage -eq 'roles-only') { $rules = $rules -creplace '职业对抗\t1','职业对抗	0' }
            if ($Fault -eq 'staleDisabled' -and $stage -eq 'neither') { $rules = $rules.Replace('职业对抗已关，开局不抽鼠职。','按当前人数，抽到职业 1 只，普通鼠 0 只。') }
            if ($Fault -eq 'livePoolOff' -and $stage -eq 'roles-only') { $rules = $rules.Replace('任务异化已关。可先设置，开启后生效。',(Get-LobbyLabel 'map.goals,4')) }
            if ($Fault -eq 'oldPoolSize') { $rules = $rules.Replace('已选 4/4','已选 2/2') }
            if ($Fault -eq 'priorityCountedAsTask' -and $priority) { $rules = $rules.Replace('已选 4/4','已选 3/4') }
            if ($Fault -eq 'priorityDisablesOvens' -and $priority) { $rules = $rules.Replace("两台微波炉同时运转`t1","两台微波炉同时运转`t0") }
            if ($Fault -eq 'missingPriority' -and !$pool) { $rules = $rules.Replace("B`t扩展任务优先`t0`n",'') }
            if ($Fault -eq 'wrongOvensTotal' -and !$ovens) { $rules = $rules.Replace('已选 3/4','已选 4/4') }
            if ($Fault -eq 'wrongHeistTotal' -and !$heist) { $rules = $rules.Replace('已选 3/4','已选 4/4') }
            if ($Fault -eq 'wrongRelightTotal' -and !$relight) { $rules = $rules.Replace('已选 3/4','已选 4/4') }
            if ($Fault -eq 'relightDisablesHeist' -and !$relight) { $rules = $rules.Replace("偷走戒指和预订牌`t1","偷走戒指和预订牌`t0") }
            if ($Fault -eq 'missingRelight' -and !$pool) { $rules = $rules.Replace("B`t回头点灯`t1`n",'') }
            if ($Fault -eq 'wrongToiletsTotal' -and !$toilets) { $rules = $rules.Replace('已选 3/4','已选 4/4') }
            if ($Fault -eq 'ovensDisableToilets' -and !$ovens) { $rules = $rules.Replace("堵住男女厕马桶`t1","堵住男女厕马桶`t0") }
            if ($Fault -eq 'toiletsDisableOvens' -and !$toilets) { $rules = $rules.Replace("两台微波炉同时运转`t1","两台微波炉同时运转`t0") }
            if ($Fault -eq 'extraGoal') { $rules = $rules.Replace("B`t堵住男女厕马桶","B`t屏息`t1`nB`t堵住男女厕马桶") }
            if ($Fault -eq 'extraToggle') { $rules = $rules.Replace("B`t任务锁定","B`t屏息`t1`nB`t任务锁定") }
            if ($Fault -eq 'extraPage') { $rules = $rules.Replace("B`t任务锁定","P`tratlab.advanced/host.tasks/page.content`t厨师通用`nE`nB`t任务锁定") }
            if ($Fault -eq 'unexpectedWisp') { $rules = $rules.Replace("幽影鼠`t0","幽影鼠`t1") }
            if ($Fault -eq 'linkedGambler' -and !$tarot) { $rules = $rules.Replace("赌徒`t1","赌徒`t0") }
            if ($Fault -eq 'tarotNotRestored' -and $stage -eq 'Tarot-restored') { $rules = $rules.Replace("塔罗师`t1","塔罗师`t0") }
            if (($Fault -ceq 'fastLinkedAlarm' -and $poison) -or ($Fault -ceq 'fastNotRestored' -and $stage -ceq 'FastPoison-restored')) {
                $rules = $rules.Replace("快速下药`t0","快速下药`t1")
            }
            if ($Fault -ceq 'alarmLinkedFast' -and $fast) { $rules = $rules.Replace("毒饵警报`t0","毒饵警报`t1") }
            if ($Fault -eq 'unexpectedPoison') { $rules = $rules.Replace("毒饵警报`t0","毒饵警报`t1") }
            if ($Fault -eq 'linkedCageMove' -and !$cageHunger) { $rules = $rules.Replace("厨师可搬空笼`t1","厨师可搬空笼`t0") }
            if ($Fault -eq 'linkedCageHunger' -and !$moveCage) { $rules = $rules.Replace("笼内饥饿加速`t1","笼内饥饿加速`t0") }
            if ($Fault -eq 'cageMoveNotRestored' -and $stage -eq 'MoveEmptyCage-restored') { $rules = $rules.Replace("厨师可搬空笼`t1","厨师可搬空笼`t0") }
            if ($Fault -eq 'oldRatsPath') { $rules = $rules.Replace('ratlab.advanced/page.rats','ratlab.advanced/host.enabled/page.rats') }
            if ($Fault -eq 'oldChefPath') { $rules = $rules.Replace('ratlab.advanced/page.chefs','ratlab.advanced/host.enabled/page.chefs') }
            if ($Fault -eq 'liftedUtilities') { $rules = $rules.Replace('ratlab.advanced/host.enabled/page.common','ratlab.advanced/page.common') }
            if ($Fault -eq 'missingCageHunger') { $rules = $rules.Replace("B`t笼内饥饿加速`t1`n",'') }
            if ($Fault -eq 'linkedCageTimingPhone' -and !$phone) { $rules = $rules.Replace("开笼时机判定`t1","开笼时机判定`t0") }
            if ($Fault -eq 'linkedCageTimingPool' -and !$pool) { $rules = $rules.Replace("开笼时机判定`t1","开笼时机判定`t0") }
            if ($Fault -eq 'missingCageTiming' -and !$tasks) { $rules = $rules.Replace("B`t开笼时机判定`t1`n",'') }
            if ($Fault -eq 'unrestoredCageTiming' -and $stage -eq 'CageCheck-restored') { $rules = $rules.Replace("开笼时机判定`t1","开笼时机判定`t0") }
            if ($Fault -eq 'linkedPhone' -and !$shuffle) { $rules = $rules.Replace("随机电话号码`t1","随机电话号码`t0") }
            if ($Fault -eq 'missingPhone' -and !$tasks) { $rules = $rules.Replace("B`t随机电话号码`t1`n",'') }
            if ($Fault -eq 'poisonAlsoEnablesTraps' -and $poison) { $rules = $rules.Replace("鼠夹与受伤`t0","鼠夹与受伤`t1") }
            if ($Fault -eq 'ovensDisablePool' -and !$ovens) { $rules = $rules.Replace("扩展任务池`t1","扩展任务池`t0") }
            if ($Fault -eq 'lostSolo') { $rules = $rules.Replace($tasksSolo,'配置暂存') }
            if ($Fault -eq 'missingVersion') { $rules = $rules.Replace("D`t$(Get-LobbyLabel 'pool.draw')`n",'') }
            if ($Fault -eq 'wrongExpansion') { $rules = $rules.Replace('转向值班室','值班室') }
            if ($Fault -eq 'wrongMission' -and $selected -eq '3000') { $rules = $rules.Replace('警报器。','水槽。') }
            if ($Fault -eq 'oversize') { $rules += '单' * 5500 }
            if ($Fault -eq 'wrongPreview') { $rules = $rules.Replace('普通鼠 0 只','普通鼠 1 只') }
            if ($Fault -eq 'wrongGroup') { $rules = $rules.Replace('保险箱和密码纸','两台微波炉同时运转') }
            if ($Fault -eq 'otherSwitch' -and $stage -eq 'ShuffleGoals-changed') { $rules = $rules.Replace([regex]::Unescape('B\t屏息\t1'),[regex]::Unescape('B\t屏息\t0')) }
            if ($Fault -eq 'choiceIndex') { $rules = $rules.Replace('并排厨房','2') }
            if ($Fault -eq 'choiceLeak') { $rules = $rules.Replace('并排厨房',[regex]::Unescape('并排厨房\t交错厨房')) }
            if ($Fault -eq 'staleChoice' -and $role -eq 'one') { $rules = $rules.Replace('并排厨房','交错厨房') }
            if ($Fault -eq 'notRestored' -and $stage -eq 'choice-neither-38') { $rules = $rules.Replace('原版餐厅','自制地图') }
            if ($Fault -eq 'wrongHostDrawing') { $rules = $rules.Replace('房主自带图','折返廊') }
            if ($Fault -eq 'wrongFolder') { $rules = $rules.Replace('BepInEx/config/RatLab/Layouts/','Layouts/') }
            if ($Fault -eq 'wrongFile') { $rules = $rules.Replace('Practice.room','Practice.txt') }
            if ($Fault -eq 'guestCopy') { $rules = $rules.Replace('客机不用复制','客机必须复制') }
            if ($Fault -eq 'staleDrawing' -and $stage -eq 'choice-neither-34') { $rules = $rules.Replace('折返廊','房主自带图') }
            if ($Fault -eq 'wrongDrawing') { $rules = $rules.Replace('双闸回廊','折返廊') }
            if ($Fault -eq 'noDrawing') { $rules = $rules.Replace([regex]::Unescape('C\t拼房地图\t随机生成\n'),'') }
            if ($Fault -eq 'oldPool') { $rules = $rules.Replace('两台微波炉同时运转','过期任务标题') }
            if ($Fault -eq 'wrongParent') { $rules = $rules.Replace('page.chefs/style.cloak','page.rats/style.cloak') }
            if ($Fault -eq 'exileOn') { $rules = $rules.Replace("放逐者`t0","放逐者`t1") }
            if ($Fault -eq 'gunslingerOn') { $rules = $rules.Replace("枪手`t0","枪手`t1") }
            if ($Fault -eq 'extraChange' -and $stage -eq 'on') { $rules = $rules.Replace([regex]::Unescape('B\t屏息\t1'),[regex]::Unescape('B\t屏息\t0')) }
            if ($Fault -eq 'onePlayer') { $rules = $rules.Replace('已连入 2 人','已连入 1 人') }
            if ($Fault -eq 'badEnd') { $rules = $rules.Substring(0,$rules.Length - 2) }
            if ($Fault -eq 'wrongRoot') { $rules = $rules.Substring(4) }
            if ($Fault -eq 'duplicateFeature') { $rules += [regex]::Unescape("F\tratlab.advanced/page.chefs/style.cloak\t隐行者\t$bit\n") }
            if ($Fault -eq 'stale' -and $role -eq 'one') { $rules = $rules.Replace('完全显形','显形') }
            $rules = Add-FixtureLabels $rules
            if ($Fault -eq 'wrongChanceTag') { $rules = $rules.Replace('@tarot:magician.name','@roles:job.magician') }
            if ($Fault -eq 'misplacedChance') { $rules = $rules.Replace('/job.tarot/page.odds','/job.magician/page.odds') }
            if ($Fault -eq 'rawAutoChance') { $rules = $rules.Replace("`t6`t1`t@tarot:moon.name","`t-1`t1`t@tarot:moon.name") }
            if ($Fault -eq 'oldTarotOdds' -and $stage -eq 'before') {
                foreach ($card in 'hierophant','world') {
                    $rules = $rules.Replace("`t2`t1`t@tarot:$card.name","`t1`t1`t@tarot:$card.name")
                }
                $rules = $rules -creplace '\t\d+\t1\t@tarot:(sun|moon|wheelup|wheeldown|tower|hangedman|lovers|devil|magician|star)\.name',"`t9`t1`t@tarot:`$1.name"
            }
            if ($Fault -eq 'staleChance' -and $stage -eq 'odds-zero') { $rules = $rules.Replace("`t13`t1`t@tarot:wheelup.name","`t12`t1`t@tarot:wheelup.name") }
            if ($Fault -eq 'lostAngel' -and $stage -eq 'odds-release') { $rules = $rules.Replace("`t3`t1`t@tarot:angel.name","`t2`t1`t@tarot:angel.name") }
            if ($Fault -eq 'unrestoredChance' -and $stage -eq 'odds-restored') { $rules = $rules.Replace("`t2`t1`t@tarot:death.name","`t0`t1`t@tarot:death.name") }
            if ($Fault -eq 'nestedBalance' -and $stage -eq 'before') {
                $move = "D`t$(Get-LobbyLabel $balanceKey)`t@$balanceKey`n"
                $rules = $rules.Replace($move,'').Replace("N`t技能鼠上限","$($move)N`t技能鼠上限")
            }
            if ($Fault -eq 'wrongTaskOrderOnWire') {
                # Move the complete pool section after the sites page, keeping every tag and value.
                $rules = $rules -creplace '(?ms)^(F\tratlab\.advanced/host\.tasks/host\.expanded-goals\t.+?^E\n(?:D\t[^\n]*\n)?)(F\tratlab\.advanced/host\.tasks/host\.goals\t.+?^E\n(?:D\t[^\n]*\n)?)','$2$1'
            }
            if ($Fault -eq 'oldThreeGoalPool') {
                $rules = $rules.Replace('已选 4/4','已选 3/3').Replace('@map.goals,4','@map.goals,3')
            }
            if ($Fault -eq 'noNoteData' -and $stage -ceq 'before') {
                # Keep the real tag and change only its text, even when the translation changes.
                $tag = 'chef.cloak,8,1.5,1.5'
                $row = "D`t$(Get-LobbyLabel $tag)`t@$tag"
                if (!$rules.Contains($row)) { throw "Missing original cloak note on $role" }
                $rules = $rules.Replace($row,"D`t`t@$tag")
            }
            if ($Fault -in 'misplacedCooldown','misplacedCooldownNote','misplacedWispNote','misplacedTraps','misplacedHeal','misplacedPoison','misplacedFastNote',
                'misplacedTarotNote','misplacedGamblerNote','misplacedGambleCooldown',
                'misplacedCageTimingNote','misplacedWarden','misplacedHunt','misplacedPhoneNote','misplacedOvensNote','misplacedToiletsNote','misplacedPriorityNote','misplacedRelightNote') {
                $tag = switch ($Fault) {
                    'misplacedCooldown' { '@skill.chef-mid-cd' }
                    'misplacedCooldownNote' { '@skill.chef-note' }
                    'misplacedWispNote' { '@job.wisp.note' }
                    'misplacedTarotNote' { '@job.tarot' }
                    'misplacedGamblerNote' { '@chef.gambler,6,6' }
                    'misplacedGambleCooldown' { '@skill.gamble-cd' }
                    'misplacedTraps' { '@host.traps' }
                    'misplacedHeal' { '@map.heal' }
                    'misplacedPoison' { '@host.poison-alarm' }
                    'misplacedFastNote' { '@map.fast-poison' }
                    'misplacedCageTimingNote' { '@map.cage-check' }
                    'misplacedWarden' { '@chef.return' }
                    'misplacedHunt' { '@skill.hunt-note,3' }
                    'misplacedPhoneNote' { '@map.random-phone' }
                    'misplacedOvensNote' { '@pool.ovens-note' }
                    'misplacedToiletsNote' { '@pool.toilets-note,4' }
                    'misplacedRelightNote' { '@pool.relight-note' }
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
                $rules = $rules.Replace("F`tratlab.advanced/page.rats/job.fighter",
                    "F`tratlab.advanced/page.rats/job.extra`t格斗家`t1`t@roles:job.fighter`nE`nF`tratlab.advanced/page.rats/job.fighter")
            }
            if ($Fault -eq 'noTag') { $rules = $rules.Replace("`t@host.tasks",'') }
            if ($Fault -eq 'wrongTag') { $rules = $rules.Replace('@host.tasks','@host.enabled') }
            if ($Fault -eq 'wrongTagArg') { $rules = $rules.Replace('@rats.draw,1,0','@rats.draw,2,0') }
            if ($Fault -eq 'wrongTrapDistance') { $rules = $rules.Replace('@map.traps','@map.traps,12') }
            if ($Fault -eq 'oldCloakExit') { $rules = $rules.Replace("`t15`t10`t@skill.cloak-exit","`t18`t10`t@skill.cloak-exit") }
            if ($Fault -eq 'oldWarning') { $rules = $rules.Replace("`t5`t10`t@skill.warning","`t18`t10`t@skill.warning") }
            if ($Fault -eq 'wrongPatrolScale') { $rules = $rules.Replace("`t16`t10`t@skill.patrol-speed","`t16`t1`t@skill.patrol-speed") }
            if ($Fault -eq 'misplacedFollow') { $rules = $rules.Replace('style.listen/page.listen-follow','style.listen/page.other') }
            if ($Fault -eq 'oldDuelStun') { $rules = $rules.Replace('@chef.gunslinger,10,3,3','@chef.gunslinger,10,3,1.25') }
            if ($Fault -eq 'wrongRecallScale') { $rules = $rules.Replace("`t90`t1`t@skill.gun-recall-cd","`t90`t10`t@skill.gun-recall-cd") }
            if ($Fault -eq 'oldScoutRest') { $rules = $rules.Replace("`t6`t1`t@skill.scan-rest","`t12`t1`t@skill.scan-rest") }
            if ($Fault -eq 'oldSpiritRest') { $rules = $rules.Replace("`t0`t1`t@skill.spirit-rest","`t10`t1`t@skill.spirit-rest") }
            if ($Fault -eq 'wrongToiletsTag') { $rules = $rules.Replace('@pool.toilets-note,4','@pool.toilets-note,5') }
            if ($Fault -eq 'wrongGoalTag') { $rules = $rules.Replace('@map.goals,3','@map.goals,2') }
            if ($Fault -eq 'wrongWispTag') { $rules = $rules.Replace('@job.wisp,10,1.5','@job.wisp,0,1.5') }
            if ($Fault -eq 'oldCardTag') { $rules = $rules.Replace('@chef.gambler,6,6','@chef.gambler,5,6') }
            if ($Fault -eq 'wrongTarotScale') { $rules = $rules.Replace("`t30`t1`t@skill.tarot-cd","`t30`t10`t@skill.tarot-cd") }
            if ($Fault -eq 'wrongGambleRange') { $rules = $rules.Replace("`t6`t1`t@skill.gamble-range","`t9`t1`t@skill.gamble-range") }
            if ($Fault -eq 'wrongChoiceTag') { $rules = $rules.Replace('@rooms.choose|rooms.remix','@rooms.choose|rooms.title') }
            if ($Fault -eq 'wrongTablesTag') { $rules = $rules.Replace('@rooms.map|rooms.tables','@rooms.map|rooms.cross') }
            if ($Fault -eq 'wrongDispatchTag') { $rules = $rules.Replace('@rooms.map|rooms.dispatch-layout','@rooms.map|rooms.dispatch') }
            if ($Fault -eq 'wrongKitchenTag') { $rules = $rules.Replace('@rooms.map|rooms.open-kitchen-layout','@rooms.map|rooms.east-layout') }
            if ($Fault -eq 'wrongGravityTag') { $rules = $rules.Replace('@rooms.map|rooms.gravity-layout','@rooms.map|rooms.open-kitchen-layout') }
            if ($Fault -eq 'wrongEastTag') { $rules = $rules.Replace('@rooms.map|rooms.east-layout','@rooms.map|rooms.east-loop') }
            if ($Fault -eq 'swappedRefill') {
                $rules = $rules.Replace('@skill.scan-refill','@temp').Replace('@skill.spirit-refill','@skill.scan-refill').Replace('@temp','@skill.spirit-refill')
            }
            if ($Fault -eq 'extraStyle') { $rules = $rules.Replace("E`nE`nF`tratlab.advanced/host.tasks",
                "E`nF`tratlab.advanced/page.chefs/style.extra`t追猎者`t1`t@roles:style.hunter`nE`nE`nF`tratlab.advanced/host.tasks") }
            if ($Fault -eq 'missingParameter') { $rules = $rules -creplace '(?m)^N\t[^\n]+@skill\.hunt-pressure\n','' }
            # The missing guest lacks both QoL and Advanced. All other fixtures report
            # the same API and all of the host's listed modules before the first capture.
            if ($Fault -ceq 'duplicateBothRow' -and $stage -ceq 'neither') {
                $rules = $rules.Replace("D`t$notice`t@home.both-off`n",("D`t$notice`t@home.both-off`n" * 2))
            }
            $fullText = $rules
            if ($Mode -cne 'missing') { $rules = $rules -creplace '(?m)^D\t[^\t\r\n]*\t@',"D`t`t@" }
            if ($stage -ceq 'before') {
                switch ($Fault) {
                    'retiredRitualRow' { $rules += "B`t法阵次数随鼠数调整`t0`t@host.ritual-uses`n" }
                    'retiredRitualHint' { $rules += "D`t`t@map.ritual-uses`n" }
                    'fullSameVersionNote' { $rules = $rules.Replace("D`t`t@home.roles","D`t$(Get-LobbyLabel 'home.roles')`t@home.roles") }
                    'lostMapCompression' { $rules = $rules.Replace("D`t`t@rooms.default","D`t$(Get-LobbyLabel 'rooms.default')`t@rooms.default") }
                    'blankCompactTag' { $rules = $rules.Replace('@room.connected,2','@') }
                    'compactBadNumber' { $rules = $rules.Replace('@room.connected,2','@room.connected,02') }
                    'compactNoArgument' { $rules = $rules.Replace('@room.connected,2','@room.connected') }
                    'compactWrongOwner' { $rules = $rules.Replace('@home.roles','@room.connected,2') }
                    'compactBadReference' { $rules = $rules.Replace('@home.roles','@rats.repeat,$roles:job.scout,$roles:job.scout,$rooms.menu') }
                    'compressedMissingRoom' { $rules = $rules.Replace("D`t已连入 2 人`t@room.connected,2","D`t`t@room.connected,2") }
                }
            }
            $digest = Get-FixtureDigest $(if ($Fault -ceq 'expandedDigest') { $fullText } else { $rules })
            $bytes = [Text.Encoding]::UTF8.GetByteCount($(if ($Fault -ceq 'expandedSize') { $fullText } else { $rules }))
            $rows += "snapshot=$stage sha256=$digest bytes=$bytes"
            if ($stage -cin 'before','tasks-only','neither') { $rootDigests[$stage] = $digest }
            if ($stage -ceq 'neither') {
                foreach ($case in 'both','tasks','neither') {
                    $name = "reset-$case"
                    $enabled = $case -ceq 'both'
                    $tasksOn = $case -cne 'neither'
                    $savedStage = if ($enabled) { 'before' } elseif ($tasksOn) { 'tasks-only' } else { 'neither' }
                    $written = if ($role -ceq 'one') { 0 } elseif ($enabled) { 2 } else { 1 }
                    if ($Fault -ceq 'resetHostOneWrite' -and $written -eq 2) { $written = 1 }
                    $rows += Get-FixtureRootMode $name $enabled $tasksOn
                    $rows += "OK isolated root reset $name","OK matching root reset $name"
                    $rows += "reset stage=$name roles=$enabled tasks=$tasksOn writes=$written readonly=$($role -ceq 'one') sha256=$($rootDigests[$savedStage])"
                }
            }
            if ($Fault -eq 'snapshot' -and $role -eq 'host') { $rules += 'lost' }
            [IO.File]::WriteAllText("$dir/$token-$role-rules-$stage.txt",$rules)
        }
        if ($role -ceq 'host') {
            $rows += 'OK right switch changes only cloak on','OK right switch changes only cloak restored',
                'OK only cloak changed twice','OK only expected settings changed',"changes=$writes"
            if ($Fault -eq 'reversedMapWrites') {
                $rows = $rows.Replace('ratlab.rooms/Match/Room,ratlab.rooms/Match/Mode','ratlab.rooms/Match/Mode,ratlab.rooms/Match/Room')
            }
            if ($Fault -eq 'missingRoomWrite') {
                $rows = $rows.Replace('ratlab.rooms/Match/Room,ratlab.rooms/Match/Mode','ratlab.rooms/Match/Mode')
            }
            if ($Fault -eq 'wrongWrite') { $rows = $rows -replace '/ShuffleGoals,','/ShuffleSafe,' }
            if ($Fault -eq 'dividerWritesMode') { $rows = $rows -replace '/Screen,','/Mode,' }
            switch ($Fault) {
                'missingDividerBoundary' { $rows = $rows.Replace('choice-combined-65 action=桌间隔断<','choice-combined-65 action=桌间隔断>') }
                'missingUpperBound' { $rows = $rows -cnotmatch '^browser stage=choice-combined-73 ' }
                'missingLayoutBound' { $rows = $rows.Replace('choice-combined-78 action=地图<','choice-combined-78 action=地图>') }
                'tenMapBound' { $rows = $rows.Replace('(10/15)/</>','(10/10)/</>') }
                'earlyLayoutBound' { $rows = $rows.Replace('(15/15)/</>','(15/15)/<') }
                'oldCrossBound' { $rows = $rows.Replace('(10/15)/</>','(10/15)/<') }
                'oldEastBound' { $rows = $rows.Replace('(4/15)/</>','(4/15)/<') }
                'oldKitchenBound' { $rows = $rows.Replace('(1/15)/</>','(1/15)/>') }
                'oldDispatchBound' { $rows = $rows.Replace('(3/15)/</>','(3/15)/<') }
                'extraCrossBound' { $rows += 'OK layout stops at upper bound choice-combined-21' }
                'wrongMapOrdinal' { $rows = $rows.Replace(' (14/15)/</>',' (13/15)/</>') }
                'noMapOrdinal' { $rows = $rows.Replace(' (11/15)/</>','/</>') }
                'wrongQuickPage' { $rows = $rows.Replace('choice-combined-78 action=地图< page=3','choice-combined-78 action=地图< page=1') }
                'staleMapBullet' { $rows = $rows.Replace('Button=• 6. ','Button=6. ') }
                'wrongQuickTitle' { $rows = $rows.Replace((Get-LobbyLabel 'rooms.browse-close,3,3'),(Get-LobbyLabel 'rooms.browse-close,1,3')) }
                'wrongQuickRange' { $rows = $rows.Replace((Get-LobbyLabel 'rooms.browse-next,1,5'),(Get-LobbyLabel 'rooms.browse-next,6,10')) }
                'quickSelectionWrites' { $rows = $rows.Replace('action=pick6 page=0 writes=0','action=pick6 page=0 writes=1') }
                'missingQuickEntry' { $rows = $rows.Replace('Button=11. ','Button=12. ') }
                'stoppedVariant' { $rows = $rows.Replace('action=餐厅布局<','action=餐厅布局>') }
                'stoppedRemix' { $rows = $rows.Replace('action=房间布局<','action=房间布局>') }
                'stoppedAnnex' { $rows = $rows.Replace('action=扩建房间<','action=扩建房间>') }
                'stoppedSource' { $rows = $rows.Replace('action=地图来源<','action=地图来源>') }
            }
            if ($Fault -eq 'wrongSwitch') { $rows = $rows -notmatch 'right switch changes only cloak on' }
            if ($Fault -eq 'oldBalance') { $rows = $rows.Replace('应用本版平衡（14 项）','应用本版平衡（12 项）') }
            if ($Fault -eq 'resetFighterOnBoot') { $rows = $rows.Replace('preset fighter=10','preset fighter=8') }
            if ($Fault -eq 'resetDuelOnBoot') { $rows = $rows.Replace('duelStun=30','duelStun=15') }
            if ($Fault -eq 'lateBalance') { $rows = $rows.Replace("$balance | $switchRows","$switchRows | $balance") }
            if ($Fault -eq 'noReleaseButton') { $rows = $rows.Replace(" | Button=$($catalog['odds.release'][0] -f '死神')",'') }
        } else {
            $hash = Get-FixtureDigest $cfg
            $rows += 'OK guest collapse restores original pause controls','OK guest expanded read-only rules unchanged',
                'OK original pause controls hidden','OK ordinary pause restored','OK guest close restored pause layout',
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
                'oldModuleId' { $rows = $rows.Replace('Note=Roles & Tasks (advanced)    ','Note=advanced    ') }
                'wrongModuleShortCode' { $rows = $rows.Replace('Note=Settings (config)','Note=Settings (qol)') }
                'wrongModuleVersion' { $rows = $rows.Replace("Note=Core API (api)    $version",'Note=Core API (api)    0.0.1') }
                'repeatedModule' { $rows = $rows.Replace('Note=Settings (config)',"Note=Core API (api)    $version | Note=Settings (config)") }
                'oldApiVersionText' { $rows = $rows.Replace('Host Core API version','Host API version') }
                'wrongModulePage' { $rows = $rows.Replace('Player 2/2 · one','Player 2/2 · host') }
                'oldMissingSummary' { $rows = $rows.Replace('Not reported Roles & Tasks','Not reported advanced') }
                'wrongMissingModule' { $rows = $rows.Replace('Room & Rescue (qol)    Not reported',"Room & Rescue (qol)    $version") }
                'translatedApiFallback' { $rows = $rows.Replace('Roles & Tasks (advanced)    Not reported','职业与任务 (advanced)    未上报') }
                'missingMapInterface' { $rows = $rows.Replace("Note=Map API (maploader)    $version | ",'') }
                'mapModuleNameMixup' { $rows = $rows.Replace('Note=Maps & Rooms (rooms)','Note=Map API (rooms)') }
                'renamedReport' { $rows = $rows.Replace('ratlab.config=','Settings (config)=') }
                'wrongRootIssue' { $rows = $rows.Replace('Note=Not reported 1 | Button=房间与救援','Note=Not reported 2 | Button=房间与救援') }
                'wrongRosterIssue' { $rows = $rows.Replace('Note=Not reported 1 (one)','Note=Not reported 1 (host)') }
                'extraRootIssue' { $rows = $rows.Replace('view=home active=[','view=home active=[Note=Not detected 1 | ') }
                'issueAbsent' { $rows = $rows.Replace('case=absent root=[Not detected','case=absent root=[Not reported') }
                'issueMissing' { $rows = $rows.Replace('case=missing root=[Not reported','case=missing root=[Not detected') }
                'issueVersion' { $rows = $rows.Replace('case=mismatch root=[Version mismatch','case=mismatch root=[Not reported') }
                'issueBoth' { $rows = $rows.Replace('Not reported 1 · Version mismatch 1','Not reported 1') }
                'reportEdited' { $rows = $rows -cnotmatch '^OK classification kept the live' }
                'missingGuestCollapse' { $rows = $rows -cnotmatch '^OK guest collapse ' }
                'missingGuestExpand' { $rows = $rows -cnotmatch '^OK guest expanded ' }
                'wrongStatus' { $rows = $rows -replace 'one=missing','one=match' }
                'wrongModules' { $rows = $rows -replace "ratlab\.api=$([regex]::Escape($version))",'ratlab.api=0.0.15' }
                'slow' { $rows = $rows -replace 'elapsedMs=500','elapsedMs=501' }
                'exception' { $rows += 'InvalidOperationException: broken' }
                'duplicate' { $rows += 'OK three top level buttons only' }
                'oldChannel' { $rows = $rows.Replace('ratlab.lobby.4','ratlab.lobby.2') }
                'previousLobby' { $rows = $rows.Replace('ratlab.lobby.4','ratlab.lobby.3') }
                'oldConfig' { $rows = $rows -replace 'keys=136 advanced=128','keys=112 advanced=104' -replace 'keys=131 advanced=128','keys=107 advanced=104' }
                'v44Config' { $rows = $rows -replace 'advanced=128 synced=67 hostOnly=1 rats=11 styles=8','advanced=112 synced=68 hostOnly=1 rats=11 styles=8' }
                'v49Config' { $rows = $rows -replace 'keys=136 advanced=128','keys=119 advanced=111' -replace 'keys=131 advanced=128','keys=114 advanced=111' }
                'unscaledConfig' { $rows = $rows -replace 'keys=136 advanced=128','keys=120 advanced=112' -replace 'keys=131 advanced=128','keys=115 advanced=112' }
                'oldAward' { $rows = $rows.Replace('Hit for +2 bullets.', 'Hit for +1 bullet.') }
                'missingBowlNote' { $rows = $rows -notmatch '^view=trickster ' }
                'missingPuppetNote' { $rows = $rows -notmatch '^view=puppeteer ' }
                'oldCageDefault' { $rows = $rows -replace 'move empty cage defaults on','move empty cage defaults off' }
                'localCageMove' { $rows = $rows.Replace('Move empty cage/On','Move empty cage/Off') }
                'staleMoveCage' { $rows = $rows.Replace('Move empty cage/Off','Move empty cage/On') }
                'writableMoveCage' { $rows = $rows.Replace('Value=Move empty cage','Toggle=Move empty cage') }
                'wrongCageMoveFallback' { $rows = $rows.Replace('Value=厨师可搬空笼/On','Value=Move empty cage/On') }
                'missingRatsLink' { $rows = $rows.Replace('Button=Rat Roles','Button=Removed') }
                'missingChefsLink' { $rows = $rows.Replace('Button=Chef Styles','Button=Removed') }
                'oldRatsBack' { $rows = $rows.Replace('view=rats active=[Button=Back to Roles & Tasks','view=rats active=[Button=Back to Versus Roles') }
                'oldChefsBack' { $rows = $rows.Replace('view=chef active=[Button=Back to Roles & Tasks','view=chef active=[Button=Back to Versus Roles') }
                'duplicateRoleLinks' { $rows = $rows.Replace('view=advanced active=[','view=advanced active=[Button=Rat Roles | ') }
                'localCageHunger' { $rows = $rows.Replace('Cage hunger multiplier/On', 'Cage hunger multiplier/Off') }
                'writableCageHunger' { $rows = $rows.Replace('Value=Cage hunger multiplier','Toggle=Cage hunger multiplier') }
                'writableCooldown' {
                    $title = Get-LobbyLabel 'skill.chef-mid-cd' $true
                    $rows = $rows.Replace("Value=$title","Step=$title")
                }
                'localRecall' { $rows = $rows.Replace("Value=$recallLabel/90","Value=$recallLabel/30") }
                'wrongRecallRange' { $rows = $rows -replace 'range 30 to 180','range 30 to 181' }
                'oldSwapWindow' { $rows = $rows.Replace("Value=$jumpLabel/3.0","Value=Mole swap window (s)/3.0") }
                'renamedMoleKey' { $rows = $rows -replace 'MoleSwapTenths default','MoleJumpTenths default' }
                'wrongRestRange' { $rows = $rows -replace 'range 0 to 60','range 1 to 60' }
                'rootsDefaultOff' { $rows = $rows.Replace('both root switches default on','both root switches default off') }
                'missingBothOff' { $rows = $rows.Replace((Get-LobbyLabel 'home.both-off' $english),(Get-LobbyLabel 'home.notice' $english)) }
                'extraBothOff' { $rows = $rows.Replace('view=combined active=[',"view=combined active=[Note=$(Get-LobbyLabel 'home.both-off' $english) | ") }
                'resetOnGuest' { $rows = $rows.Replace('view=neither active=[',"view=neither active=[Button=$(Get-LobbyLabel 'page.reset' $true) | ") }
                'resetOnlyRoles' {
                    $rows = foreach ($item in $rows) {
                        if ($item.StartsWith('view=reset-both ')) { $item.Replace("$(Get-LobbyLabel 'host.tasks' $english)/On","$(Get-LobbyLabel 'host.tasks' $english)/Off") } else { $item }
                    }
                }
                'staleAfterReset' {
                    $rows = foreach ($item in $rows) {
                        if ($item.StartsWith('view=reset-both ')) { $item.Replace($homeNotice,"Note=$(Get-LobbyLabel 'home.both-off' $english)") } else { $item }
                    }
                }
                'wrongResetDigest' { $rows = $rows.Replace("readonly=True sha256=$($rootDigests.before)","readonly=True sha256=$($rootDigests.neither)") }
                'wrongUndoDigest' { $rows = $rows.Replace("readonly=True sha256=$($rootDigests.neither)","readonly=True sha256=$($rootDigests.before)") }
                'resetGuestWrites' { $rows = $rows.Replace('tasks=True writes=0 readonly=True','tasks=True writes=2 readonly=True') }
                'resetMissingAck' { $rows = $rows -cnotmatch '^OK matching root reset reset-both$' }
                'missingHomeNotice' { $rows = $rows.Replace($homeNotice,'Note=') }
                'noSoloDisplay' { $rows = $rows.Replace($taskNotice,'Note=') }
                'soloOnCombined' { $rows = $rows.Replace('view=rules active=[',"view=rules active=[$taskNotice | ") }
                'guestBalance' { $rows = $rows.Replace('view=rules active=[','view=rules active=[Button=Apply balance (14 values) | ') }
                'duplicateBalance' { $rows = $rows.Replace('view=advanced active=[',"view=advanced active=[$balanceScope | ") }
                'nestedCurrent' { $rows = $rows.Replace('view=advanced-current active=[',"view=advanced-current active=[$balanceCurrent | ") }
                'guestMissingScope' { $rows = $rows.Replace("$balanceScope | $switchRows",$switchRows) }
                'cageOffDefault' { $rows = $rows.Replace('cage timing defaults on','cage timing defaults off') }
                'oldCageTimingFlag' { $rows = $rows.Replace('cage timing flag 16','cage timing flag 2') }
                'wrongCageTimingReport' { $rows = $rows.Replace('flag 16 and report 21','flag 16 and report 17') }
                'obsoleteDone' { $rows = $rows.Replace('cage timing flag 16 and report 21','cage timing flag 16, report 21 and done 12') }
                'wrongCare' { $rows = $rows.Replace('care 30, snare 17','care 26, snare 17') }
                'wrongSnare' { $rows = $rows.Replace('snare 17 and prompt 24','snare 13 and prompt 24') }
                'wrongSnarePrompt' { $rows = $rows.Replace('snare 17 and prompt 24','snare 17 and prompt 23') }
                'swappedWarden' { $rows = $rows.Replace('warden ends 25 and holds 26','warden ends 26 and holds 25') }
                'staleCageTimingView' { $rows = $rows.Replace('Cage timing check/Off','Cage timing check/On') }
                'writableCageTiming' { $rows = $rows.Replace('Value=Cage timing check','Toggle=Cage timing check') }
                'wrongCageTimingFallback' { $rows = $rows.Replace('Value=开笼时机判定','Value=Cage timing check') }
                'oldPoisonConfig' { $rows = $rows.Replace('keys=131 advanced=128','keys=130 advanced=127') }
                'fastDefaultOn' { $rows = $rows.Replace('quick poisoning defaults off','quick poisoning defaults on') }
                'wrongFastFlag' { $rows = $rows.Replace('quick poisoning flag 32','quick poisoning flag 16') }
                'staleFeatureMask' { $rows = $rows.Replace('all features 63','all features 31') }
                'clippedRolePage' { $rows = $rows -cnotmatch 'role page rows=15 readable and inside screen' }
                'staleFastView' { $rows = $rows.Replace('Quick poisoning/On','Quick poisoning/Off') }
                'localFastView' { $rows = $rows.Replace('Quick poisoning/Off','Quick poisoning/On') }
                'wrongFastFallback' { $rows = $rows.Replace('Value=快速下药','Value=Quick poisoning') }
                'writableFast' { $rows = $rows.Replace('Value=快速下药','Toggle=快速下药') }
                'ritualRebound' { $rows = $rows.Replace('ritual scaling not bound','ritual scaling bound') }
                'leftoverRitualView' { $rows = $rows.Replace('view=advanced active=[','view=advanced active=[Value=Scale ritual uses/Off | ') }
                'wrongChanceRange' { $rows = $rows.Replace('auto and range -1 to 100','auto and range 0 to 100') }
                'guestReleaseButton' { $rows = $rows.Replace('view=odds-pair active=[','view=odds-pair active=[Button=Set Death to auto | ') }
                'guestResetChances' { $rows = $rows.Replace('view=odds active=[','view=odds active=[Button=Reset all chances | ') }
                'writableChance' { $rows = $rows.Replace('Value=The Sun/6','Step=The Sun/-/6/+') }
                'wrongChanceLanguage' { $rows = $rows.Replace('Value=The Magician/16','Value=Magician/16') }
                'wrongChanceFallback' { $rows = $rows.Replace('Value=太阳/6','Value=The Sun/6') }
                'staleAutoValue' { $rows = $rows.Replace('Value=Wheel of Fortune · Upright/13','Value=Wheel of Fortune · Upright/12') }
                'oldWardenView' { $rows = $rows.Replace((Get-LobbyLabel 'chef.scarecrow' $true),'Alarm on sight') }
                'stalePhoneView' { $rows = $rows -replace 'Random phone number/Off','Random phone number/On' }
                'writablePhone' { $rows = $rows -replace 'Value=Random phone number','Toggle=Random phone number' }
                'wrongPhoneFallback' { $rows = $rows -replace 'Value=随机电话号码','Value=Random phone number' }
                'oldWarningView' { $rows = $rows -replace 'Echo warning \(s\)/0\.5','Echo warning (s)/1.8' }
                'wrongWispRole' { $rows = $rows -replace 'wisp is ranger 13','wisp is support 13' }
                'wrongDefaults' { $rows = $rows -notmatch 'eleven mouse jobs and eight chef styles default on, poison and priority default off' }
                'oldRoleFrame' { $rows = $rows -replace 'frame 383 including epoch and tuning 67','frame 379 including epoch and tuning 63' }
                'v44RoleFrame' { $rows = $rows -replace 'frame 383 including epoch and tuning 67','frame 401 including epoch and tuning 68' }
                'wrongRosterIds' { $rows = $rows -replace 'tarot is support 14 and gambler is style 8','tarot is support 15 and gambler is style 9' }
                'v45RoleFrame' { $rows = $rows -replace 'frame 383 including epoch and tuning 67','frame 405 including epoch and tuning 72' }
                'v45Config' { $rows = $rows -replace 'advanced=128 synced=67 hostOnly=1 rats=11 styles=8','advanced=118 synced=72 hostOnly=1 rats=12 styles=9' }
                'wrongTaskFrame' { $rows = $rows -replace 'task frame 33','task frame 37' }
                'wrongTarotBytes' { $rows = $rows -replace 'tarot request 28 result 39','tarot request 24 result 26' }
                'wrongGambleBytes' { $rows = $rows -replace 'gamble ready 16 notice 54','gamble choice 5 notice 27' }
                'wrongTarotRole' { $rows = $rows -replace 'tarot is support 14','tarot is ranger 14' }
                'wrongGamblerId' { $rows = $rows -replace 'gambler is style 8','gambler is style 9' }
                'wrongTarotBounds' { $rows = $rows -replace 'TarotCooldown default 30 and range 10 to 120','TarotCooldown default 30 and range 5 to 120' }
                'shortGambleWindow' { $rows = $rows.Replace('GambleSeconds default 6','GambleSeconds default 5') }
                'v50GambleWindow' { $rows = $rows.Replace('GambleSeconds default 6','GambleSeconds default 8') }
                'wrongGamblerBounds' { $rows = $rows -replace 'GambleSeconds default 6 and range 2 to 10','GambleSeconds default 6 and range 1 to 10' }
                'cardsDefaultOff' { $rows = $rows -replace 'eleven mouse jobs and eight chef styles default on','ten mouse jobs and seven chef styles default on' }
                'staleTarot' { $rows = $rows -replace 'Tarot Reader/Off','Tarot Reader/On' }
                'staleGambler' { $rows = $rows -replace 'view=Gambler-restored active=\[FeatureValue=Gambler/On','view=Gambler-restored active=[FeatureValue=Gambler/Off' }
                'localTarotCooldown' { $rows = $rows.Replace("Value=$(Get-LobbyLabel 'skill.tarot-cd' $true)/30","Value=$(Get-LobbyLabel 'skill.tarot-cd' $true)/45") }
                'localGambleTime' { $rows = $rows.Replace("Value=$(Get-LobbyLabel 'skill.gamble-time' $true)/6","Value=$(Get-LobbyLabel 'skill.gamble-time' $true)/7") }
                'wrongGambleSwitch' { $rows = $rows.Replace("Value=$(Get-LobbyLabel 'skill.gamble-range')/6","Value=$(Get-LobbyLabel 'skill.gamble-range')/9") }
                'writableTarot' { $rows = $rows -replace 'FeatureValue=Tarot Reader/','Feature=Tarot Reader/' }
                'writableGambler' { $rows = $rows -replace 'FeatureValue=Gambler/','Feature=Gambler/' }
                'wrongTarotFallback' { $rows = $rows -replace 'Title=塔罗师','Title=Tarot Reader' }
                'wrongGamblerFallback' { $rows = $rows -replace 'Title=赌徒','Title=Gambler' }
                'legacyBound' { $rows = $rows -notmatch 'four goals default on and old settings unbound' }
                'staleHeistView' { $rows = $rows -replace 'Steal the ring and reserved sign/Off','Steal the ring and reserved sign/On' }
                'staleRelightView' { $rows = $rows -replace 'Relight the long table/Off','Relight the long table/On' }
                'writableRelight' { $rows = $rows -replace 'Value=Relight the long table','Toggle=Relight the long table' }
                'localRelight' { $rows = $rows -replace '回头点灯/开启','回头点灯/关闭' }
                'wrongRelightFallback' { $rows = $rows -replace 'Value=回头点灯','Value=Relight the long table' }
                'staleToiletsView' { $rows = $rows -replace 'Both toilets/Off','Both toilets/On' }
                'localToilets' { $rows = $rows -replace '堵住男女厕马桶/开启','堵住男女厕马桶/关闭' }
                'writableToilets' { $rows = $rows -replace 'Value=Both toilets','Toggle=Both toilets' }
                'wrongToiletsFallback' { $rows = $rows -replace 'Value=堵住男女厕马桶','Value=Both toilets' }
                'stalePriorityView' { $rows = $rows -replace 'Prioritize extra tasks/On','Prioritize extra tasks/Off' }
                'localPriority' { $rows = $rows -replace '扩展任务优先/关闭','扩展任务优先/开启' }
                'writablePriority' { $rows = $rows -replace 'Value=Prioritize extra tasks','Toggle=Prioritize extra tasks' }
                'wrongPriorityFallback' { $rows = $rows -replace 'Value=扩展任务优先','Value=Prioritize extra tasks' }
                'staleOvensView' { $rows = $rows -replace 'Both microwaves/Off','Both microwaves/On' }
                'legacyView' { $rows = $rows -replace 'Value=Both microwaves','Value=Kitchen doors/On | Value=Both microwaves' }
                'stalePoisonView' { $rows = $rows -replace 'Poisoned bait alert/On','Poisoned bait alert/Off' }
                'wrongTrapTitle' { $rows = $rows -replace 'Value=Traps & injuries/Off','Value=Traps/Off' }
                'wrongTrapFallback' { $rows = $rows -replace 'Value=鼠夹与受伤/Off','Value=Traps & injuries/Off' }
                'localTraps' { $rows = $rows -replace 'Value=Traps & injuries/Off','Value=Traps & injuries/On' }
                'staleWispView' { $rows = $rows -replace 'Wisp/On','Wisp/Off' }
                'writableWisp' { $rows = $rows -replace 'FeatureValue=Wisp','Feature=Wisp' }
                'writableOvens' { $rows = $rows -replace 'Value=Both microwaves','Toggle=Both microwaves' }
                'writablePoison' { $rows = $rows -replace 'Value=毒饵警报','Toggle=毒饵警报' }
                'wrongWispFallback' { $rows = $rows -replace 'Title=幽影鼠','Title=Wisp' }
                'wrongPantryLanguage' { $rows = $rows.Replace((Get-FixtureValue annex pantry),(Get-FixtureValue annex pantry $false)) }
                'oldTaskVariantsLabel' { $rows = $rows.Replace('Title=Task variants','Title=Vanilla Task Enhancements') }
                'oldTaskVariantsFallback' { $rows = $rows.Replace('Title=任务异化','Title=原版任务增强') }
                'wrongTaskOrder' {
                    $rows = $rows.Replace('FeatureValue=More tasks/On | FeatureValue=Shuffle task sites/On',
                        'FeatureValue=Shuffle task sites/On | FeatureValue=More tasks/On')
                }
                'oldNewSource' { $rows = $rows.Replace((Get-FixtureValue select original),'ChoiceValue=Match type/Original restaurant') }
                'wrongManualOrder' {
                    $layoutRow = Get-FixtureValue choose manual
                    $mapRow = Get-FixtureValue map open-kitchen-layout
                    $rows = $rows.Replace("$layoutRow | $mapRow","$mapRow | $layoutRow")
                }
                'lostManualPreset' { $rows = $rows.Replace('choice-combined-43 mode=2 room=11','choice-combined-43 mode=2 room=0') }
                'wrongSourceReturn' { $rows = $rows.Replace('choice-combined-44 mode=0 room=11','choice-combined-44 mode=1 room=11') }
                'oldRandomPool' { $rows = $rows.Replace((Get-LobbyLabel 'rooms.random-reorder-note' $true),'Draw one of six maps.') }
                'oldRandomWire' { $rows = $rows.Replace('random overhaul draw 0 code 25','random overhaul draw 0 code 17') }
                'sameRandomWire' { $rows = $rows.Replace('random overhaul draw 1 code 26','random overhaul draw 1 code 25') }
                'addedToRandom' { $rows = $rows.Replace('random overhaul draw 0 code 25','random overhaul draw 0 code 27') }
                "manualCode-$faultRoom" { $rows = $rows.Replace("room $faultRoom code $($faultRoom + 9)","room $faultRoom code 26") }
                "manualLayout-$faultRoom" { $rows = $rows -creplace "room $faultRoom code (\d+) layout \d+","room $faultRoom code `$1 layout 15" }
                "manualScreen-$faultRoom" {
                    $rows = $rows.Replace("room=$faultRoom layout=0 drawing=0 screen=2","room=$faultRoom layout=0 drawing=0 screen=0")
                }
                'manualOnlyMissing' { $rows = $rows -notmatch 'manual room 7 code 17 layout 1' }
                'leakedCustomRow' {
                    $sourceRow = Get-FixtureValue select title
                    $rows = $rows.Replace($sourceRow,"$sourceRow | $(Get-FixtureValue choose manual)")
                }
                'wrongLayoutLanguage' { $rows = $rows.Replace((Get-FixtureValue map dining),(Get-FixtureValue map dining $false)) }
                'wrongCrossLanguage' { $rows = $rows.Replace((Get-LobbyLabel 'rooms.cross' $true),(Get-LobbyLabel 'rooms.cross')) }
                'wrongDispatchLanguage' { $rows = $rows.Replace((Get-LobbyLabel 'rooms.dispatch-layout' $true),(Get-LobbyLabel 'rooms.dispatch-layout')) }
                # Both names also appear in the random layout note. Corrupt only the selected option.
                { $_ -in 'wrongKitchenLanguage','wrongGravityLanguage' } {
                    $key = if ($_ -eq 'wrongKitchenLanguage') { 'rooms.open-kitchen-layout' } else { 'rooms.gravity-layout' }
                    $prefix = "ChoiceValue=$(Get-LobbyLabel 'rooms.map' $true)/"
                    $rows = $rows.Replace("$prefix$(Get-LobbyLabel $key $true)","$prefix$(Get-LobbyLabel $key)")
                }
                'wrongEastLanguage' { $rows = $rows.Replace((Get-LobbyLabel 'rooms.east-layout' $true),(Get-LobbyLabel 'rooms.east-layout')) }
                'untranslated' { $rows = $rows -replace 'Title=Room & Rescue','Title=房间与救援' }
                'translatedMissing' { $rows = $rows -replace 'Title=房间与救援','Title=Room & Rescue' }
                'localValue' { $rows = $rows -replace 'Robot chef duration \(s\)/13','Robot chef duration (s)/6' }
                'badHotSwitch' { $rows = $rows -notmatch 'view=warden-en ' }
                'localizedWrongMap' { $rows = $rows.Replace((Get-FixtureValue drawing host-drawing),(Get-FixtureValue drawing quayside)) }
                'oldAdvanced' { $rows = $rows.Replace($advancedChannel,'ratlab.advanced.v38') }
                'previousAdvanced' { $rows = $rows.Replace($advancedChannel,'ratlab.advanced.v53') }
                'v52Advanced' { $rows = $rows.Replace($advancedChannel,'ratlab.advanced.v52') }
                'wrongAdvancedRelease' { $rows = $rows.Replace($advancedChannel,'ratlab.advanced.0.0.55') }
                'v42Advanced' { $rows = $rows.Replace($advancedChannel,'ratlab.advanced.v42') }
                'v44Advanced' { $rows = $rows.Replace($advancedChannel,'ratlab.advanced.v44') }
                'v45Advanced' { $rows = $rows.Replace($advancedChannel,'ratlab.advanced.v45') }
                'v49Advanced' { $rows = $rows.Replace($advancedChannel,'ratlab.advanced.v49') }
                'v50Advanced' { $rows = $rows.Replace($advancedChannel,'ratlab.advanced.v50') }
                'v48Advanced' { $rows = $rows.Replace($advancedChannel,'ratlab.advanced.v48') }
                'wrongAfterlifeBytes' { $rows = $rows -replace 'action packet 5 bytes','action packet 6 bytes' }
                'wrongAfterlifeCommand' { $rows = $rows -replace 'medium afterlife command 5','medium afterlife command 0' }
                'missingMediumNote' { $rows = $rows -notmatch '^view=medium ' }
                'v47Advanced' { $rows = $rows.Replace($advancedChannel,'ratlab.advanced.v47') }
                'v47GambleBytes' { $rows = $rows -replace 'gamble ready 16 notice 54','gamble choice 9 notice 31' }
                'v46Advanced' { $rows = $rows.Replace($advancedChannel,'ratlab.advanced.v46') }
                'shortPuppetRequest' { $rows = $rows -replace 'puppet request 52','puppet request 48' }
                'wrongBowlKind' { $rows = $rows -replace 'bowl effect 23','bowl effect 22' }
                'v45TarotBytes' { $rows = $rows -replace 'tarot request 28 result 39','tarot request 28 result 30' }
                'oldRooms' { $rows = $rows -replace "ratlab\.rooms\.7\.$([regex]::Escape($version))",'ratlab.rooms.7.0.0.38' }
                'oldMapRelease' { $rows = $rows.Replace("ratlab.rooms.7.$version",'ratlab.rooms.7.0.0.52') }
                'oldPluginRelease' { $rows = $rows.Replace("ratlab.advanced=$version",'ratlab.advanced=0.0.52') }
                'unloadedAdvanced' { $rows += "OK channel $advancedChannel" }
                'root' { $rows = $rows -notmatch 'three top level' }
                'back' { $rows = $rows -notmatch 'nested back' }
                'detailWrite' { $rows = $rows -notmatch 'left details' }
                'guestSwitch' { $rows = $rows -notmatch 'noninteractive value' }
                'missingFighter' { $rows = $rows -notmatch 'fighter three settings' }
                'oldFighterDefault' { $rows = $rows.Replace('fighter default 8','fighter default 10') }
                'oldDuelDefault' { $rows = $rows.Replace('DuelStunTenths default 15','DuelStunTenths default 30') }
                'staleBalancedFighter' { $rows = $rows.Replace('Presses to escape/8','Presses to escape/10') }
                'staleBalancedDuel' { $rows = $rows.Replace('Stun on loss (s)/1.5','Stun on loss (s)/3.0') }
                'staleBalancedDuelFallback' { $rows = $rows.Replace('落败眩晕（秒）/1.5','落败眩晕（秒）/3.0') }
                'wrongPressRange' { $rows = $rows -replace 'range 2 to 30','range 1 to 30' }
                'localPresses' { $rows = $rows -replace 'Presses to escape/12','Presses to escape/6' }
                'wrongPressHint' { $rows = $rows.Replace((Get-LobbyLabel 'job.fighter' $true),'Press once') }
                'stalePressFallback' { $rows = $rows -replace '挣脱所需按键（次）/12','挣脱所需按键（次）/10' }
                'editableChoice' { $rows = $rows -replace 'drawing=2 screen=0 readonly=True','drawing=2 screen=0 readonly=False' }
                'wrongDividerLanguage' { $rows = $rows.Replace((Get-FixtureValue screen screen-west),(Get-FixtureValue screen screen-west $false)) }
                'guestDividerArrows' { $caption = Get-LobbyLabel 'rooms.screen' $true; $rows = $rows.Replace("ChoiceValue=$caption/","Choice=$caption/") }
                'lostHiddenDivider' { $rows = $rows -replace 'mode=3 room=0 layout=0 drawing=0 screen=2','mode=3 room=0 layout=0 drawing=0 screen=0' }
                'lostTablesDivider' { $rows = $rows -replace 'room=12 layout=0 drawing=0 screen=2','room=12 layout=0 drawing=0 screen=0' }
                'lostDispatchDivider' { $rows = $rows -replace 'room=14 layout=0 drawing=0 screen=2','room=14 layout=0 drawing=0 screen=0' }
                'dispatchChoiceIndex' { $rows = $rows -replace 'room=14 layout=0 drawing=0 screen=2','room=15 layout=0 drawing=0 screen=2' }
                'clippedDispatch' { $rows = $rows -notmatch 'readable map hints choice-combined-14$' }
                'lostEastDivider' { $rows = $rows -replace 'room=15 layout=0 drawing=0 screen=2','room=15 layout=0 drawing=0 screen=0' }
                'eastChoiceIndex' { $rows = $rows -replace 'room=15 layout=0 drawing=0 screen=2','room=16 layout=0 drawing=0 screen=2' }
                'clippedKitchen' { $rows = $rows -notmatch 'readable map hints choice-combined-12$' }
                'clippedGravity' { $rows = $rows -notmatch 'readable map hints choice-combined-13$' }
                'lostKitchenDivider' { $rows = $rows.Replace('room=16 layout=0 drawing=0 screen=2','room=16 layout=0 drawing=0 screen=0') }
                'lostGravityDivider' { $rows = $rows.Replace('room=17 layout=0 drawing=0 screen=2','room=17 layout=0 drawing=0 screen=0') }
                'wrongKitchenWire' { $rows = $rows.Replace('room 16 code 25','room 16 code 24') }
                'wrongGravityWire' { $rows = $rows.Replace('room 17 code 26','room 17 code 25') }
                'wrongKitchenLayout' { $rows = $rows.Replace('code 25 layout 13','code 25 layout 12') }
                'wrongGravityLayout' { $rows = $rows.Replace('code 26 layout 15','code 26 layout 14') }
                'extraManualRoute' { $rows += 'OK manual room 17 code 27 layout 14' }
                'kitchenChoiceIndex' { $rows = $rows.Replace('room=16 layout=0 drawing=0 screen=2','room=17 layout=0 drawing=0 screen=2') }
                'gravityChoiceIndex' { $rows = $rows.Replace('room=17 layout=0 drawing=0 screen=2','room=18 layout=0 drawing=0 screen=2') }
                'shortRoomNumber' { $rows = $rows.Replace('room=16 layout=0 drawing=0 screen=2','room=1 layout=6 drawing=0 screen=0') }
                'clippedEast' { $rows = $rows -notmatch 'readable map hints choice-combined-15$' }
                'missingMapStep' { $rows = $rows -notmatch 'map stage=choice-neither-31 ' }
                'missingPresetCheck' { $rows = $rows -notmatch 'restaurant presets preserved choice-tasks-only-4$' }
                'missingPresetView' { $rows = $rows -notmatch 'both presets visible without edits choice-combined-5$' }
                'missingReadback' { $rows = $rows -notmatch 'host drawing navigation' }
                'guestWritableMode' { $rows = $rows -replace 'rules stage=roles-only roles=True tasks=False readonly=True','rules stage=roles-only roles=True tasks=False readonly=False' }
                'guestArrows' { $caption = Get-LobbyLabel 'rooms.drawing' $true; $rows = $rows.Replace("ChoiceValue=$caption/","Choice=$caption/") }
                'guestLayoutArrows' { $caption = Get-LobbyLabel 'rooms.map' $true; $rows = $rows.Replace("ChoiceValue=$caption/","Choice=$caption/") }
                'guestOrdinal' { $entry = Get-FixtureValue map open-kitchen-layout; $rows = $rows.Replace($entry,"$entry (1/1)") }
                'guestBrowser' { $entry = Get-FixtureValue map open-kitchen-layout; $rows = $rows.Replace($entry,"$entry | Button=$(Get-LobbyLabel 'rooms.browse-open' $true)") }
                'guestPageChange' { $rows = $rows.Replace('action=observe page=0','action=observe page=1') }
                'guestQuickWrite' { $rows = $rows.Replace('action=observe page=0 writes=0','action=observe page=0 writes=1') }
                'missingBrowseGuard' { $rows = $rows -cnotmatch 'browser navigation without edits choice-combined-88$' }
                'forgotRandomMap' { $rows = $rows.Replace('choice-combined-96 mode=1 room=21','choice-combined-96 mode=1 room=16') }
                'forgotAnnexMap' { $rows = $rows.Replace('choice-combined-103 mode=1 room=21','choice-combined-103 mode=1 room=16') }
                'forgotCustomMap' { $rows = $rows.Replace('choice-combined-108 mode=1 room=21','choice-combined-108 mode=1 room=16') }
                'clippedDrawing' { $rows = $rows -notmatch 'readable map hints choice-neither-32$' }
                'wrongRootCount' { $rows = $rows -replace 'four top level','three top level' }
            }
        }
        $checks = @($rows -cmatch '^OK ').Count
        if ($Fault -eq 'wrongCheckCount') { $checks++ }
        $rows += "PASS checks=$checks token=$token"
        $rows | ForEach-Object { "[Lobby17] $role $_" } | Set-Content -LiteralPath "$dir/$token-$role.log" -Encoding utf8
    }
    try { & $checker -Destination $dir -Token $token -PluginVersion $version }
    catch {
        if (!$Fault) { throw }
        if ($expectedErrors.ContainsKey($Fault) -and !$_.Exception.Message.StartsWith($expectedErrors[$Fault])) { throw }
        Write-Host "Rejected synthetic $Fault ($($_.Exception.Message))"
        return
    }
    if ($Fault) { throw "Checker accepted invalid synthetic record $Fault." }
}
Test-LobbySample both ''
Test-LobbySample missing ''
Test-LobbySample maps ''
foreach ($fault in 'oldModuleId','wrongModuleShortCode','wrongModuleVersion','repeatedModule','oldApiVersionText','wrongModulePage','renamedReport',
    'extraRootIssue','issueAbsent','issueMissing','issueVersion','issueBoth','reportEdited','missingGuestCollapse','missingGuestExpand',
    'oldFighterDefault','oldDuelDefault','resetFighterOnBoot','resetDuelOnBoot','ignoredFighterBalance','ignoredDuelBalance',
    'staleDuelHint','lostFighterPreset','lostDuelPreset','staleBalancedFighter','staleBalancedDuel',
    'missingHomeNotice','noSoloDisplay','soloOnCombined','rootsDefaultOff','missingBothOff','extraBothOff','resetOnGuest',
    'noResetOnHost','resetOnlyRoles','staleAfterReset','wrongResetDigest','wrongUndoDigest','resetGuestWrites',
    'resetHostOneWrite','resetMissingAck','wrongBothTag','duplicateBothRow',
    'oldTaskVariantsLabel','wrongTaskOrder','wrongTaskOrderOnWire','unsafe','noNote','buttons','native','restore','wall','details','writes','disk','wrongModules','stale','snapshot','slow','exception','duplicate',
    'oldChannel','previousLobby','oldAdvanced','previousAdvanced','v52Advanced','wrongAdvancedRelease','root','back','detailWrite','guestSwitch','wrongSwitch','missingFighter','wrongParent','extraChange','duplicateFeature',
    'extraRat','oddPresses','coupledCooldown','unrestoredPresses','wrongPressRange','localPresses','wrongPressHint',
    'badEnd','wrongRoot','onePlayer','oversize','wrongPreview','wrongGroup','otherSwitch','wrongWrite','wrongPlans','oldPool',
    'oldPoolSize','wrongHeistTotal','staleHeistView','exileOn','wrongOvensTotal','wrongToiletsTotal','staleOvensView','ovensDisablePool','wrongGoalTag','legacyBound','oldConfig',
    'oldThreeGoalPool','wrongRelightTotal','relightDisablesHeist','missingRelight','misplacedRelightNote','staleRelightView','writableRelight','localRelight',
    'priorityCountedAsTask','priorityDisablesOvens','missingPriority','misplacedPriorityNote','stalePriorityView','localPriority','writablePriority',
    'wrongToiletsTag','ovensDisableToilets','toiletsDisableOvens','misplacedToiletsNote','staleToiletsView','localToilets','writableToilets',
    'extraGoal','extraToggle','extraPage','legacyView','writableOvens','oldDuelStun','oldCloakExit','wrongPatrolScale','misplacedFollow',
    'wrongRecallScale','localRecall','wrongRecallRange',
    'oldSwapWindow','renamedMoleKey',
    'v50Advanced','v49Advanced','v49Config','v48Advanced','wrongAfterlifeBytes','wrongAfterlifeCommand','missingMediumNote',
    'v47Advanced','v47GambleBytes','v46Advanced','shortPuppetRequest','wrongBowlKind','v45Advanced','v45TarotBytes','oldCageDefault','localCageMove','staleMoveCage','writableMoveCage','linkedCageHunger','cageMoveNotRestored',
    'oldRatsPath','oldChefPath','liftedUtilities','missingRatsLink','missingChefsLink','oldRatsBack','oldChefsBack','duplicateRoleLinks',
    'oldAward','missingPuppetNote','missingBowlNote','linkedCageMove','missingCageHunger','localCageHunger','writableCageHunger',
    'misplacedCooldown','misplacedCooldownNote','writableCooldown',
    'oldScoutRest','oldSpiritRest','oldBalance','guestBalance','wrongRestRange','lateBalance','nestedBalance',
    'duplicateBalance','nestedCurrent','guestMissingScope','currentWithButton','staleBalance','staleGuess','resetOtherSkill','unrestoredBalance',
    'unexpectedWisp','wrongWispTag','wrongWispRole','staleWispView','writableWisp','wrongDefaults',
    'v44Advanced','v44Config','v44RoleFrame','wrongTaskFrame','wrongTarotBytes','wrongGambleBytes','wrongTarotRole','wrongGamblerId',
    'wrongTarotBounds','shortGambleWindow','v50GambleWindow','wrongGamblerBounds','cardsDefaultOff','wrongTarotScale','wrongGambleRange','oldCardTag',
    'linkedGambler','tarotNotRestored','staleTarot','staleGambler','localTarotCooldown','localGambleTime','wrongGambleSwitch',
    'writableTarot','writableGambler','misplacedTarotNote','misplacedGamblerNote','misplacedGambleCooldown',
    'v42Advanced','oldRoleFrame','v45RoleFrame','v45Config','wrongRosterIds',
    'unexpectedPoison','poisonAlsoEnablesTraps','stalePoisonView',
    'oldPoisonConfig','fastDefaultOn','wrongFastFlag','staleFeatureMask','clippedRolePage','fastLinkedAlarm','alarmLinkedFast',
    'fastNotRestored','misplacedFastNote','staleFastView','localFastView','fastBeforeAlarm',
    'cageOffDefault','oldCageTimingFlag','wrongCageTimingReport','obsoleteDone','wrongCare','wrongSnare','wrongSnarePrompt','swappedWarden',
    'linkedCageTimingPhone','linkedCageTimingPool','missingCageTiming','misplacedCageTimingNote','staleCageTimingView','writableCageTiming','unrestoredCageTiming',
    'unscaledConfig','ritualRebound','retiredRitualRow','retiredRitualHint','leftoverRitualView',
    'fullSameVersionNote','blankCompactTag','compactBadNumber','compactNoArgument','compactWrongOwner','compactBadReference',
    'expandedDigest','expandedSize',
    'wrongChanceRange','misplacedChance','wrongChanceTag','rawAutoChance','oldTarotOdds','staleChance','lostAngel','unrestoredChance',
    'noReleaseButton','guestReleaseButton','guestResetChances','writableChance','wrongChanceLanguage','staleAutoValue',
    'misplacedWarden','misplacedHunt','oldWardenView',
    'linkedPhone','missingPhone','misplacedPhoneNote','stalePhoneView','writablePhone','oldWarning','oldWarningView',
    'misplacedWispNote','misplacedPoison','misplacedOvensNote',
    'misplacedTraps','misplacedHeal','wrongTrapTitle','localTraps','wrongTrapDistance',
    'noTag','wrongTag','wrongTagArg','swappedRefill','extraStyle','gunslingerOn','missingParameter','untranslated','localValue','badHotSwitch',
    'linkedTasks','linkedRoles','staleDisabled','livePoolOff','lostSolo','noSoloRoot','noSoloDetail','wrongSoloParent',
    'missingOriginalSites','missingDisabledPool','wrongCheckCount',
    'missingVersion','guestWritableMode','oldPluginRelease') {
    Test-LobbySample both $fault
}
Test-LobbySample missing missingBothOff
Test-LobbySample missing resetOnGuest
Test-LobbySample missing wrongRootIssue
Test-LobbySample missing wrongRosterIssue
Test-LobbySample missing oldMissingSummary
Test-LobbySample missing wrongMissingModule
Test-LobbySample missing translatedApiFallback
Test-LobbySample missing unexpectedConfig
Test-LobbySample missing translatedMissing
Test-LobbySample missing stalePressFallback
Test-LobbySample missing staleBalancedDuelFallback
Test-LobbySample missing wrongWispFallback
Test-LobbySample missing wrongTarotFallback
Test-LobbySample missing wrongGamblerFallback
Test-LobbySample missing wrongPhoneFallback
Test-LobbySample missing oldTaskVariantsFallback
Test-LobbySample missing wrongCageTimingFallback
Test-LobbySample missing noNoteData
Test-LobbySample missing compressedMissingRoom
Test-LobbySample missing wrongChanceFallback
Test-LobbySample missing wrongTrapFallback
Test-LobbySample missing wrongPriorityFallback
Test-LobbySample missing wrongToiletsFallback
Test-LobbySample missing wrongCageMoveFallback
Test-LobbySample missing wrongRelightFallback
Test-LobbySample missing writablePoison
Test-LobbySample missing wrongFastFallback
Test-LobbySample missing writableFast
Test-LobbySample missing wrongStatus
Test-LobbySample missing unloadedAdvanced
foreach ($roomId in 18..22) {
    foreach ($field in 'manualCode','manualLayout','manualNote','manualLanguage','manualBack','manualScreen') {
        Test-LobbySample maps "$field-$roomId"
    }
}
foreach ($fault in 'bothDuringChallenge','lostMapCompression','tenMapBound','addedToRandom','missingMapInterface','mapModuleNameMixup','oldNewSource','wrongManualOrder','oldRandomPool','lostManualPreset','wrongSourceReturn',
    'reversedMapWrites','missingRoomWrite','oldRandomWire','sameRandomWire','manualOnlyMissing','leakedCustomRow',
    'oldRooms','oldMapRelease','choiceIndex','choiceLeak','staleChoice','notRestored','editableChoice','missingMapStep','wrongRootCount','wrongDrawing','noDrawing',
    'wrongExpansion','wrongMission','missingPlainHint','missingTasksHint','wrongHostDrawing','wrongFolder','wrongFile','guestCopy','missingRolesHint','noRequirements','staleDrawing','staleFolder','pausedExpansion','missingReadback',
    'manualShutdown','misplacedPause','staleSolo','staleOff','liveRoles','lostPreset','stalePause','guestShowsOff','stalePausedView','missingPresetCheck','missingPresetView',
    'oldConfig','wrongChoiceTag','localizedWrongMap','wrongPantry','randomPantry','missingLayoutBound','wrongPantryLanguage',
    'layoutMismatch','wrongCentral','wrongRandom','layoutChallenge','layoutDivider','lostLayoutNote','visibleLayoutDivider','lostLayoutScreen','wrongLayoutLanguage',
    'wrongTables','wrongCross','wrongTablesTag','wrongCrossNote','staleCrossOnReturn','wrongCrossLanguage',
    'wrongDispatch','wrongDispatchTag','wrongDispatchNote','staleDispatchOnReturn','wrongDispatchLanguage',
    'wrongKitchen','wrongKitchenTag','wrongKitchenNote','staleKitchenOnReturn','wrongKitchenLanguage','visibleKitchenDivider',
    'wrongGravity','wrongGravityTag','wrongGravityNote','staleGravityOnReturn','wrongGravityLanguage','visibleGravityDivider',
    'wrongKitchenWire','wrongGravityWire','wrongKitchenLayout','wrongGravityLayout','extraManualRoute',
    'oldEastBound','oldKitchenBound','lostKitchenDivider','lostGravityDivider','kitchenChoiceIndex','gravityChoiceIndex',
    'clippedKitchen','clippedGravity','shortRoomNumber',
    'wrongEast','wrongEastTag','wrongEastNote','staleEastOnReturn','wrongEastLanguage','visibleEastDivider',
    'oldDispatchBound','lostEastDivider','eastChoiceIndex','clippedEast',
    'oldCrossBound','extraCrossBound','lostDispatchDivider','visibleDispatchDivider','dispatchChoiceIndex','clippedDispatch',
    'earlyLayoutBound','guestLayoutArrows','lostTablesDivider','visibleCrossDivider',
    'dividerNotRestored','missingDividerNote','wrongDivider','leakedDividerChoice','visibleChallengeDivider','lostHiddenDivider',
    'dividerWritesMode','missingDividerBoundary','wrongDividerLanguage','guestDividerArrows',
    'wrongMapOrdinal','noMapOrdinal','wrongQuickPage','staleMapBullet','wrongQuickTitle','wrongQuickRange','quickSelectionWrites','missingQuickEntry',
    'stoppedVariant','stoppedRemix','stoppedAnnex','stoppedSource','guestOrdinal','guestBrowser','guestPageChange','guestQuickWrite','missingBrowseGuard',
    'forgotRandomMap','forgotAnnexMap','forgotCustomMap','missingUpperBound','guestArrows','clippedDrawing') {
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
