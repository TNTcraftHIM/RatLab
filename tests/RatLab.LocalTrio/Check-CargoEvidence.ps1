#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/TrioPaths.ps1"
$dest = Resolve-TrioDestination $Destination
$version = Get-RatLabVersion
$manifest = Get-Content -LiteralPath "$dest/trio.json" -Raw | ConvertFrom-Json -AsHashtable
if ($manifest.scenario -cne 'Cargo' -or $manifest.scope -cne 'RatLab.LocalTrio' -or
    $manifest.pluginVersion -cne $version -or $manifest.package -cne (Get-RatLabReleaseName $version) -or
    $manifest.sha256 -notmatch '^[0-9a-f]{64}$' -or $manifest.maps -isnot [bool] -or $manifest.maps -or
    $manifest.guestChef -isnot [bool] -or $manifest.guestChef -or
    (Get-Content -LiteralPath "$dest/$Token-permit" -Raw).Trim() -cne 'plain' -or
    @(Get-ChildItem -LiteralPath $dest -Filter "$Token*abort").Count) {
    throw 'Invalid or aborted Cargo run.'
}

# Consume only the probe's records, in order. A duplicated or late phase cannot fill a gap in another round.
function Read-CargoRecord([string]$Pattern, [string]$Stage) {
    $line = if ($events.Count) { $events.Dequeue() } else { '<end>' }
    if ($line -cnotmatch "^(?:$Pattern)$") { throw "$role expected $Stage, got $line" }
    return $Matches
}
$shared = @{}
function Compare-CargoRecord([string]$Key, [string]$Value) {
    if (!$shared.ContainsKey($Key)) { $shared[$Key] = $Value }
    elseif ($shared[$Key] -cne $Value) { throw "$role disagrees on $Key ($Value, expected $($shared[$Key]))" }
}
function Read-CargoNumber([string]$Text) {
    $value = [double]::Parse($Text.Replace(',','.'), [Globalization.CultureInfo]::InvariantCulture)
    if (![double]::IsFinite($value)) { throw "$role nonfinite measurement" }
    return $value
}
$number = '[0-9]+(?:[.,][0-9]+)?'
$id = '(?:0|[1-9][0-9]{0,19})'
$wire = 'channel=ratlab\.advanced\.v44 payload=401 frame=397 report=32 cast=40 action=5 aimed=8 tuning=68 sight=29'
$voice = 'mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False'
$profile = 'saveHook=True isolated=True lookups=[1-9]\d*/[1-9]\d* blocked=\d+'
$seat = "local=(?<client>$id) job=(?<job>Chef|Packer|None) actor=(?<actor>$id) " +
    "chef=(?<Chef>$id/$id) packer=(?<Packer>$id/$id) partner=(?<None>$id/$id)"
$items = "food=(?<food>$id) other=(?<other>$id) kind=(?<kind>ring|sign|cheese) " +
    "foodBy=(?<foodBy>-|$id) foodOwner=(?<foodOwner>$id) otherBy=(?<otherBy>-|$id) otherOwner=(?<otherOwner>$id) " +
    "bags=(?<bags>[0-2]) visible=(?<visible>[0-2]) until=(?<until>$number) wait=(?<wait>$number) taunts=(?<taunts>[0-2])"

function Test-CargoPacking {
    $wait = 30
    $taunts = 0
    foreach ($stage in 'empty','ready','active','drop','transfer','expired','clear') {
        if ($pilot -and $stage -cin 'empty','active') {
            $taunts++
            $null = Read-CargoRecord "cargoF r=$round actor=$($who.actor) count=$taunts control=True" "native F $round-$stage"
        }
        if ($stage -cin 'ready','active') {
            $null = Read-CargoRecord "hud stage=pack-$stage lang=Chinese \(Simplified\) job=$($who.job) labels=\d+ cjk=\d+ overflow=0 text=\[.*\]" "pack HUD $round-$stage"
        }
        $record = Read-CargoRecord "cargo-pack stage=$stage r=$round epoch=$epoch $items" "packing $round-$stage"
        if ($record.food -ceq $record.other -or $record.food -cin $actors -or $record.other -cin $actors) {
            throw "$role reused an object ID in packing $round-$stage"
        }
        Compare-CargoRecord "items $round" "$([uint64]$record.food)/$([uint64]$record.other)/$($record.kind)"
        # A host rat can own a held object as client 0. Check the holder body as well as network ownership.
        $food = "$($record.foodBy)/$($record.foodOwner)"
        $other = "$($record.otherBy)/$($record.otherOwner)"
        $expected = switch ($stage) {
            { $_ -cin 'empty','clear' }   { '-/0','-/0' }
            { $_ -cin 'ready','active' } { $who.Packer,$who.None }
            'drop'                        { $who.Packer,'-/0' }
            { $_ -cin 'transfer','expired' } { $who.None,$who.Packer }
        }
        if ($food -cne $expected[0] -or $other -cne $expected[1]) { throw "$role wrong holders $round-$stage" }
        $active = $stage -cin 'active','drop','transfer'
        $bags = if (!$cook -or !$active) { 0 } elseif ($stage -ceq 'drop') { 1 } else { 2 }
        if ([int]$record.bags -ne $bags -or [int]$record.visible -ne 2 - $bags) {
            throw "$role wrong parcel visibility $round-$stage"
        }
        $until = Read-CargoNumber $record.until
        if (($until -gt 0) -ne $active) { throw "$role wrong packing lifetime $round-$stage" }
        if ($active) { Compare-CargoRecord "packing expiry $round" $record.until }
        $remaining = Read-CargoNumber $record.wait
        if ([int]$record.taunts -ne $taunts -or ($remaining -gt 0) -ne ($taunts -eq 2) -or $remaining -gt $wait) {
            throw "$role wrong packing cooldown or F count $round-$stage"
        }
        if ($remaining -gt 0) { $wait = $remaining }
        foreach ($check in 'holders and controls','deadline and cooldown','local models and original cargo') {
            $null = Read-CargoRecord "OK pack $check $stage" "pack $check $round-$stage"
        }
    }
}

function Test-CargoCurtain {
    $runner = if ($round -eq 1) { $who.Packer.Split('/')[0] } else { $shared['host actor 2'] }
    $owner = if ($round -eq 1) { $who.Packer.Split('/')[1] } else { '0' }
    $null = Read-CargoRecord "cargoAim r=$round eye=.+ forward=.+ leaf=.+ chef=-?$number mouse=-?$number owner=$owner" "runner at door $round"
    $actor = if ($cook) { 'chef' } elseif ($who.actor -ceq $runner) { 'mouse' } else { 'observer' }
    $log = "curtain r=$round phase="
    $armed = Read-CargoRecord ($log + "armed door=$round leaf=(?<leaf>$id) runner=$runner raised=(?<time>$number) gate=False") "armed door $round"
    $leaf = $armed.leaf
    if ($leaf -cin $actors -or $leaf -cin $shared["items $round"].Split('/')) {
        throw "$role reused an object ID for door $round"
    }
    foreach ($step in 1..3) {
        $null = Read-CargoRecord 'OK turning back leaves the curtain raised' "threshold test $round-$step"
    }
    $down = Read-CargoRecord ($log + "down door=$($round + 2) leaf=$leaf runner=$runner until=(?<time>$number) gate=True") "closed door $round"
    Compare-CargoRecord "door $round" "$([uint64]$leaf)/$($armed.time)/$($down.time)"
    $until = Read-CargoNumber $down.time
    if ($until -le 0 -or $until -ge (Read-CargoNumber $armed.time)) { throw "$role wrong curtain lifetime $round" }
    $motion = "actor=$actor depth=(?<depth>-?$number) steps=(?<steps>\d+)"
    $contact = Read-CargoRecord ($log + "contact $motion hit=True") "contact $round"
    $open = Read-CargoRecord ($log + "open door=0 leaf=$leaf $motion gate=False") "reopened door $round"
    $before = Read-CargoNumber $contact.depth
    $after = Read-CargoNumber $open.depth
    $walked = [int]$contact.steps -in 1..65 -and [int]$open.steps -in 1..65
    $valid = switch ($actor) {
        'chef' { $walked -and $before -gt -.62 -and $before -lt -.20 -and $after -gt .43 }
        'mouse' { $walked -and $before -gt .035 -and $before -lt .30 -and $after -lt -.32 }
        'observer' { $before -eq 0 -and $after -eq 0 -and [int]$contact.steps -eq 0 -and [int]$open.steps -eq 0 }
    }
    if (!$valid) { throw "$role wrong $actor movement at door $round" }
}

$roles = 'host','one','two'
$clients = [Collections.Generic.HashSet[uint64]]::new()
foreach ($role in $roles) {
    $all = Get-Content -LiteralPath "$dest/$Token-$role.log" -Encoding utf8
    $errors = @($all -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin|\[Trio17\].* FAIL |unexpected cargo packet')
    if ($errors.Count) { throw "$role failed $($errors[0])" }
    $lines = @(foreach ($line in $all -cmatch '\[Trio17\]') {
        if ($line -cnotmatch "\[Trio17\] $role t=$number (.+)$") { throw "$role invalid log prefix $line" }
        $Matches[1]
    })
    $checks = @($lines -cmatch '^OK ').Count
    foreach ($check in 'exact plugin set and version','v44 wire sizes','baseline native profile isolated',
        'Steam disabled','NGO loopback start','correct lobby role','no NGO bindings after disconnect','exit native profile isolated') {
        if (@($lines -ceq "OK $check").Count -ne 1) { throw "$role expected one $check" }
    }
    $events = [Collections.Generic.Queue[string]]::new([string[]]@($lines -cmatch (
        '^(boot |channel=|plugins=|profile stage=(baseline|exit)|voice |cargo|curtain |hud stage=pack-|' +
        'OK pack |OK turning back |OK cargo input |OK no cargo models |OK no NGO bindings|PASS )')))
    $null = Read-CargoRecord "boot token=$Token batch=True loopback=127\.0\.0\.1:27841" 'loopback boot'
    $null = Read-CargoRecord $wire 'v44 wire layout'
    $plugins = Read-CargoRecord "plugins=$([regex]::Escape($version)) maps=False MVID=(?<ids>[a-f0-9]{32}(?:,[a-f0-9]{32}){3})" 'four modules'
    if (($plugins.ids.Split(',') | Select-Object -Unique).Count -ne 4) { throw "$role duplicate module IDs" }
    Compare-CargoRecord 'module IDs' $plugins.ids
    $null = Read-CargoRecord "profile stage=baseline $profile" 'initial isolation'
    $null = Read-CargoRecord "voice stage=boot $voice" 'silent boot'
    $hostSide = $role -ceq 'host'
    $frames = if ($hostSide) { '0' } else { '[1-9]\d*' }
    $previous = $null
    foreach ($round in 1,2) {
        $who = Read-CargoRecord "cargo r=$round epoch=(?<epoch>[1-9]\d{0,9}) $seat" "round $round identity"
        $epoch = $who.epoch
        $cook = $who.job -ceq 'Chef'
        $pilot = $who.job -ceq 'Packer'
        $pairs = $who.Chef,$who.Packer,$who.None
        $actors = @($pairs | ForEach-Object { [uint64]$_.Split('/')[0] })
        $owners = @($pairs | ForEach-Object { [uint64]$_.Split('/')[1] })
        if ([uint64]$epoch -gt [uint32]::MaxValue -or
            ($round -eq 1 -and !$clients.Add($who.client)) -or
            ($previous -and ($previous.epoch -ceq $epoch -or $previous.client -cne $who.client)) -or
            $hostSide -ne ($who.client -ceq '0') -or $cook -ne ($role -ceq $roles[$round - 1]) -or
            $who[$who.job] -cne "$($who.actor)/$($who.client)" -or
            ($actors | Select-Object -Unique).Count -ne 3 -or ($owners | Select-Object -Unique).Count -ne 3) {
            throw "$role invalid epoch, job or seat in round $round"
        }
        Compare-CargoRecord "roster $round" "$epoch/$($pairs -join '/')"
        if ($hostSide) { $shared["host actor $round"] = $who.actor }
        $null = Read-CargoRecord "voice stage=cargo$round $voice" "silent round $round"
        Test-CargoPacking
        Test-CargoCurtain
        $requests = [int]($hostSide -and $round -eq 2)
        $null = Read-CargoRecord 'OK cargo input and real server frames complete' "frame confirmations $round"
        $null = Read-CargoRecord ("cargoEnd r=$round epoch=$epoch frames=$frames taunts=$([int]$pilot * 2) " +
            "shifts=$([int]$cook) requests=$requests clear=True") "round $round counters"
        $null = Read-CargoRecord 'OK no cargo models or barrier after return' "model cleanup $round"
        $null = Read-CargoRecord "cargoLobby r=$round epoch=0 clear=True" "round $round lobby cleanup"
        $previous = $who
    }
    $null = Read-CargoRecord 'OK no NGO bindings after disconnect' 'disconnect'
    $null = Read-CargoRecord "profile stage=exit $profile" 'final isolation'
    $null = Read-CargoRecord "PASS checks=$checks cargo=2 voice=Disabled" 'completion'
    if ($events.Count) { throw "$role unexpected extra Cargo evidence" }
}
Write-Output "Cargo evidence complete for $Token"
