#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token,
    [switch]$Marks,
    [switch]$Miss
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/TrioPaths.ps1"
$dest = Resolve-TrioDestination $Destination
$manifest = Get-Content -LiteralPath "$dest/trio.json" -Raw | ConvertFrom-Json -AsHashtable
$version = Get-RatLabVersion
if ($manifest.scenario -cne 'Local' -or $manifest.sha256 -notmatch '^[a-f0-9]{64}$' -or
    $manifest.scope -cne 'RatLab.LocalTrio' -or $manifest.pluginVersion -cne $version -or
    $manifest.package -cne (Get-RatLabReleaseName $version) -or
    $manifest.maps -isnot [bool] -or $manifest.maps -or
    (Get-Content -LiteralPath "$dest/$Token-permit" -Raw).Trim() -cne 'plain') {
    throw 'Version or map profile differs from the recorded run.'
}
$seats = @{}
$recruitment = @{}
$markLines = @{}
$requested = if ($Miss) { 'hit-miss' } elseif ($Marks) { 'hit' } else { '' }
$profile = ''
function Require-TrioRecord([string]$Pattern, [string]$What) {
    if (@($lines -cmatch $Pattern).Count -ne 1) { throw "$role expected one $What" }
}
foreach ($role in 'host','one','two') {
    $all = Get-Content -LiteralPath "$dest/$Token-$role.log" -Encoding utf8
    $problems = @($all -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin|\[Trio17\].* (FAIL|unexpected wire) ')
    if ($problems.Count) { throw "$role failed: $($problems | Select-Object -First 3)" }
    $lines = @($all -cmatch "\[Trio17\] $role t=[0-9.,]+ ")
    $markLines[$role] = @($lines -cmatch ' mark-')
    if ($role -ceq 'host' -and @($lines -cmatch ' mark-profile=').Count) {
        $profile = (@($lines -cmatch ' mark-profile=')[0] -split ' mark-profile=')[-1]
    }
    if (($requested -and $profile -cne $requested) -or $profile -cnotin '','hit','hit-miss' -or
        (!$profile -and $markLines[$role].Count)) { throw "Invalid or missing mark profile on $role" }
    # The second successful report follows a refused low-fullness F and a native cheese pickup.
    $reportCount = if ($profile -ceq 'hit-miss') { 3 } else { 1 }
    Require-TrioRecord ' boot token=' 'boot record'
    Require-TrioRecord " boot token=$Token batch=True loopback=127\.0\.0\.1:27841$" 'silent loopback boot'
    Require-TrioRecord " channel=ratlab\.advanced\.$([regex]::Escape($version)) $([regex]::Escape($RatLabLayout))$" 'Advanced wire layout'
    Require-TrioRecord ' OK no ritual scaling setting is bound$' 'removed altar setting'
    Require-TrioRecord ' OK role cage check defaults on and follows the host fixture$' 'cage timing preset'
    Require-TrioRecord ' OK FillRoles defaults on and follows the scenario preset$' 'role fill preset'
    Require-TrioRecord ' OK TaskKick defaults on and only the host opts out$' 'task kick preset'
    Require-TrioRecord ' OK task kick wire contract$' 'task kick wire contract'
    Require-TrioRecord ' OK Advanced wire contract$' 'Advanced wire contract'
    Require-TrioRecord ' OK shuffled layout and no hunt or trap$' 'round settings'
    $modules = @($lines -cmatch ' plugins=')
    if ($modules.Count -ne 1 -or $modules[0] -cnotmatch " plugins=$([regex]::Escape($version)) maps=False MVID=([a-f0-9]{32}(?:,[a-f0-9]{32}){3})$" -or
        ($Matches[1].Split(',') | Select-Object -Unique).Count -ne 4) {
        throw "$role unexpected plugin set"
    }
    $ids = $Matches[1]
    $match = @($lines -cmatch ' match epoch=')
    $pattern = ' match epoch=(?<epoch>[1-9]\d{0,9}) local=(?<local>\d+) job=(?<job>Chef|Puppeteer|None) ' +
        'actor=(?<actor>\d+) identity=(?<identity>.+)$'
    if ($match.Count -ne 1 -or $match[0] -cnotmatch $pattern -or [uint64]$Matches.epoch -gt [uint32]::MaxValue) {
        throw "$role missing unique match"
    }
    $seat = $Matches
    $seats[$role] = $seat
    $epoch = $seat.epoch
    $shell = $seat.job -ceq 'None'
    $hostSide = $role -ceq 'host'
    $fixture = @($lines -cmatch ' style-fixture ')
    if ($hostSide) {
        Require-TrioRecord ' OK only Shepherd enabled$' 'Shepherd preset'
        Require-TrioRecord ' OK two rats exclude the sole enabled style$' 'two-rat draw'
        if ($fixture.Count -ne 1 -or $fixture[0] -cnotmatch " style-fixture epoch=$epoch rats=2 enabled=Shepherd drawn=None fixed=Shepherd$") {
            throw 'Missing or invalid Shepherd fixture'
        }
    } elseif ($fixture.Count) { throw 'Shepherd fixture on a guest' }
    if (!$seat.identity.EndsWith("|$ids")) { throw "$role module IDs changed" }
    $frames = if ($hostSide) { '0' } else { '[1-9]\d*' }
    $lost = if ($shell) { '[1-9]\d*' } else { '0' }
    $reports = if ($hostSide) { $reportCount } else { 0 }
    Require-TrioRecord ' PASS checks=' 'completion record'
    Require-TrioRecord " PASS checks=[1-9]\d* epoch=$epoch frames=$frames dropped=$lost reports=$reports echoes=0 voice=Disabled$" 'clean exit'
    foreach ($phase in 'baseline','exit') {
        Require-TrioRecord " profile stage=$phase saveHook=True isolated=True lookups=[1-9]\d*/[1-9]\d* " "profile guard at $phase"
    }
    foreach ($phase in 'boot','initial','worn','moving','resumed','caught','free') {
        Require-TrioRecord " voice stage=$phase mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False$" "silent voice at $phase"
    }
    # The two stock 0.10 m bodies must be separate and within their 0.05 m contact gap.
    Require-TrioRecord ' ready separation=0[.,](?:2[0-4]\d|250) pilot=' 'puppet contact distance'
    if ($seat.job -ceq 'Puppeteer') {
        Require-TrioRecord ' OK puppet ignores the off-axis partner$' 'off-axis partner'
        Require-TrioRecord ' OK puppet selects the aimed partner$' 'aimed partner'
    }
    foreach ($rule in 'independent bodies within native reach','one native cast',
        'remote pilot moved and turned','shell cannot sprint turn or taunt','grab hit outer shell and restored controls',
        'shepherd kept the same rat through recruitment','manual release preserved the mole and other jobs',
        'recruited owners preserved','released owners preserved','one private camera report no leaked echo','lobby retires match',
        'no NGO bindings after disconnect','received pilot heading converged with actual pilot camera') {
        Require-TrioRecord " OK $rule$" $rule
    }
    foreach ($index in 0..3) { Require-TrioRecord " turn step=$index " "turn sample $index" }
    $locale = if ($shell) { 'English' } else { 'Chinese \(Simplified\)' }
    foreach ($stage in 'before','worn','moving','resumed','caught','recruited','free','cooldown') {
        Require-TrioRecord " hud stage=$stage lang=$locale .* overflow=0 " "HUD at $stage"
        Require-TrioRecord " buttons stage=$stage lang=$locale " "controls at $stage"
    }
    $recruitment[$role] = @(foreach ($line in $lines) {
        if ($line -cmatch ' (recruit(?:Input)? .+)$') { $Matches[1] }
        elseif ($line -cmatch ' hud stage=(caught|recruited|free) ') { $Matches[1] }
    })
    if ($hostSide) {
        Require-TrioRecord ' hud stage=recruited .*job=Chef .*放下内鬼' 'manual release prompt'
    }
    if (!$hostSide) {
        if (@($lines -cmatch ' (report bytes=|Echo id=)').Count) { throw "$role received a private report" }
        foreach ($stage in 'before','worn','moving','resumed','free') {
            Require-TrioRecord " OK $stage first-person camera follows correct body$" "view at $stage"
        }
        Require-TrioRecord " nativeF actor=$($seat.actor) count=1 canControl=True$" 'owned F press'
        Require-TrioRecord ' wire accepted=[1-9]\d* paired=[1-9]\d* recruited=[1-9]\d* ' 'paired and recruited snapshots'
    } else {
        if (@($lines -cmatch ' report bytes=').Count -ne $reportCount) { throw 'Unexpected number of camera reports.' }
        Require-TrioRecord ' Echo id=' 'private echo'
        if ($profile) {
            Require-TrioRecord ' OK jump heading and blocked response bounds$' 'jump response boundaries'
            Require-TrioRecord ' OK chef landed facing the original ping 1$' 'jump landing'
            if ($reportCount -eq 3) {
                Require-TrioRecord ' OK chef landed facing the original ping 2$' 'empty report landing'
            }
        }
        $hostLines = $lines
    }
    if ($shell) {
        $shellLines = $lines
        # Compare the spectator camera to the owner's view, not the delayed interpolated eye.
        Require-TrioRecord ' goalNextFrame age=\S+ rawError=0[.,]\d+ cameraError=0[.,]\d+ ' 'first frame after target'
        foreach ($index in 2,3) {
            Require-TrioRecord " turn step=$index .* cameraError=[0-5][.,]\d+ " "camera follow at sample $index"
        }
        foreach ($rule in 'stale frame frees only local controls','stale first-person camera follows correct body',
            'native held third-person camera','unblocked native F starts private cooldown') {
            Require-TrioRecord " OK $rule$" $rule
        }
        Require-TrioRecord ' hud stage=worn lang=English .*cjk=0 .*Puppeteer' 'spectator hint'
        Require-TrioRecord ' hud stage=free lang=English job=Mole .*cjk=0 .*chef' 'mole hint'
        Require-TrioRecord ' hud stage=free lang=English job=Mole .*Costs 50% Fullness' 'report cost'
        Require-TrioRecord ' hud stage=cooldown lang=English job=Mole .*cjk=0 .*Cooldown' 'mole cooldown'
        Require-TrioRecord ' buttons stage=caught lang=English native=.*taunt\[.+?\]=Struggle(?: \| |\] notices=)' 'struggle prompt while held'
        Require-TrioRecord ' buttons stage=recruited lang=English native=.*taunt\[.+?\]=Struggle(?: \| |\] notices=)' 'struggle after recruitment'
        Require-TrioRecord ' buttons stage=free lang=English native=.*taunt\[.+?\]=Ping for chef' 'English ping prompt'
        Require-TrioRecord ' buttons stage=cooldown lang=English native=.*taunt\[.+?\]=Taunt' 'restored native taunt'
        if ($reportCount -eq 3) {
            Require-TrioRecord ' hud stage=hungry lang=English job=Mole .*cjk=0 overflow=0 .*You need 50% Fullness to ping\.' 'hungry hint'
            Require-TrioRecord ' buttons stage=hungry lang=English native=.*taunt\[.+?\]=Taunt' 'hungry native taunt'
            Require-TrioRecord ' OK empty report target behind camera$' 'empty camera view'
            foreach ($index in 2,3) {
                Require-TrioRecord " nativeF actor=$($seat.actor) count=$index canControl=True$" "owned F press $index"
            }
        }
    } else {
        Require-TrioRecord ' hud stage=worn .*cjk=[1-9]\d* ' 'Chinese skill text'
    }
    Write-Output $match[0]
    Write-Output ($lines -cmatch ' (goalNextFrame |turn step=2 |motion moved=|stale delta=|report bytes=|Echo id=|wire accepted=|PASS checks=)')
}
$pilots = @($seats.Values | Where-Object { $_.job -ceq 'Puppeteer' })
$shells = @($seats.Values | Where-Object { $_.job -ceq 'None' })
$chef = $seats.host
if ($chef.job -cne 'Chef' -or $chef.local -cne '0' -or $pilots.Count -ne 1 -or $shells.Count -ne 1) {
    throw 'Expected one host chef, one puppeteer and one ordinary rat.'
}
$pilot = $pilots[0]
$outer = $shells[0]
$prefix = "$($chef.epoch)|$($chef.actor)/0|$($pilot.actor)/$($pilot.local)|$($outer.actor)/$($outer.local)|"
if (!$chef.identity.StartsWith($prefix) -or $chef.identity -cne $pilot.identity -or $chef.identity -cne $outer.identity -or
    @($seats.Values.epoch | Select-Object -Unique).Count -ne 1 -or @($seats.Values.local | Select-Object -Unique).Count -ne 3 -or
    @($seats.Values.actor | Select-Object -Unique).Count -ne 3) { throw 'Different epochs, actors, owners, layouts or module IDs.' }
$press = @($hostLines -cmatch ' puppetRequest ')
if ($press.Count -ne 1 -or $press[0] -cnotmatch (" puppetRequest bytes=$($RatLabWire.Press) epoch=$($chef.epoch) " +
        "sender=$($pilot.local) targetPlusOne=$([uint64]$outer.actor + 1)$")) { throw 'Wrong puppet request.' }
# Shift changes allegiance in the original grip. Only a later E may release that same body.
$grip = "epoch=$($chef.epoch) chef=$($chef.actor) rat=$($outer.actor) owner=$($outer.local)"
foreach ($role in 'host','one','two') {
    $job = if ($seats[$role].job -ceq 'None') { 'Mole' } else { $seats[$role].job }
    $order = @('caught')
    if ($role -ceq 'host') { $order += 'recruitInput key=Shift held=True' }
    $order += "recruit stage=held $grip job=$job held=True",'recruited'
    if ($role -ceq 'host') { $order += 'recruitInput key=E held=True' }
    $order += "recruit stage=free $grip job=$job held=False",'free'
    if (($recruitment[$role] -join '|') -cne ($order -join '|')) {
        throw "$role wrong recruitment, grip or manual release sequence."
    }
}
if (@($hostLines -cmatch " report bytes=$($RatLabWire.Report) epoch=$($chef.epoch) sender=$($outer.local) actor=$($outer.actor) .* valid=True$").Count -ne $reportCount -or
    @($hostLines -cmatch " Echo id=ratlab-echo-$($pilot.actor) ").Count -ne 1) { throw 'Wrong report sender, body or target.' }
foreach ($stage in 'worn','moving','stale','resumed','free') {
    $free = $stage -in 'stale','free'
    $follow = if ($free) { $outer.actor } else { $pilot.actor }
    $pattern = " view stage=$stage follows=$follow own=$($outer.actor) angle=[0-5][.,]\d+ .* control=$free$"
    if (@($shellLines -cmatch $pattern).Count -ne 1) { throw "Wrong camera or controls at $stage." }
}
if ($profile) {
    & "$PSScriptRoot/Check-Marks.ps1" -Records $markLines -Seats $seats -Profile $profile
}
Write-Output "Trio evidence complete for $Token (two rats, Shepherd fixed by the host probe)"
