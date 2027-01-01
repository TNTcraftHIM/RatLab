#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token,
    [switch]$GuestChef
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../RatLab.LocalTrio/TrioPaths.ps1"
$version = Get-RatLabVersion
$versionPattern = [regex]::Escape($version)
$meta = Get-Content -LiteralPath "$Destination/trio.json" -Raw | ConvertFrom-Json
if ($meta.scope -cne 'RatLab.LocalTrio' -or $meta.pluginVersion -cne $version -or
    $meta.package -cne (Get-RatLabReleaseName $version) -or $meta.maps -ne $false -or
    $meta.scenario -cne 'Rush' -or $meta.guestChef -isnot [bool] -or $meta.guestChef -ne [bool]$GuestChef -or
    $meta.sha256 -notmatch '^[0-9a-f]{64}$' -or (Get-Content -LiteralPath "$Destination/$Token-permit" -Raw).Trim() -cne 'plain' -or
    @(Get-ChildItem -LiteralPath $Destination -Filter "$Token*abort").Count) { throw 'Invalid or aborted remote run.' }
function Get-RemoteLine([string]$pattern) {
    $found = @($lines -cmatch $pattern)
    if ($found.Count -ne 1) { throw "$role expected a single match for $pattern, got $($found.Count)" }
    return $found[0]
}
function Read-RemoteNumber([string]$value) {
    return [double]::Parse($value.Replace(',','.'), [Globalization.CultureInfo]::InvariantCulture)
}
$jobs = @{}
$first = $null
$opening = if ($GuestChef) { 2 } else { 3 }
$fighterPresses = 8
$fighterPulls = $fighterPresses / 2
$escapePull = $opening + 5 + $fighterPulls
$count = $escapePull + 1
$stamp = @{}
$sign = @{}
$last = -1
$balance = $series = 0
foreach ($role in 'host','one','two') {
    $all = Get-Content -LiteralPath "$Destination/$Token-$role.log" -Encoding utf8
    $errors = @($all -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin|\[Trio17\].* FAIL | leaked pull | unexpected wire ')
    if ($errors.Count) { throw "$role unexpected errors $($errors | Select-Object -First 3)" }
    $lines = @($all -cmatch "\[Trio17\] $role t=[0-9.,]+ ")
    $null = Get-RemoteLine " boot token=$Token batch=True loopback=127\.0\.0\.1:27841$"
    $null = Get-RemoteLine " channel=ratlab\.advanced\.$versionPattern $([regex]::Escape($RatLabLayout))$"
    $null = Get-RemoteLine ' OK FillRoles defaults on and follows the scenario preset$'
    $null = Get-RemoteLine ' OK Advanced wire contract$'
    $null = Get-RemoteLine ' OK host disables cage timing and traps without changing guest presets$'
    $null = Get-RemoteLine ' OK Tarot and Gambler default on but stay out of Rush$'
    $null = Get-RemoteLine ' OK card settings follow the host$'
    $null = Get-RemoteLine ' OK fighter and duel settings follow the host$'
    $matchLine = Get-RemoteLine ' match epoch='
    if ($matchLine -cnotmatch ' match epoch=(?<epoch>[1-9]\d*) local=(?<client>\d+) job=(?<job>Chef|Fighter|None) actor=(?<actor>\d+) identity=(?<identity>.+)$') {
        throw "$role bad identity"
    }
    $seat = $Matches
    $jobs.Add($seat.job, $seat)
    if (!$first) {
        $first = $seat.identity
        if ($first -cnotmatch '^([1-9]\d*)\|(\d+)/(\d+)\|(\d+)/(\d+)\|(\d+)/(\d+)\|\d+\|([a-f0-9]{32}(?:,[a-f0-9]{32}){3})$') {
            throw 'Bad seat and module signature'
        }
        $epoch,$chefId,$fighterId,$ordinaryId,$modules = $Matches[1],$Matches[3],$Matches[4],$Matches[6],$Matches[8]
        if ([uint64]$epoch -gt [uint32]::MaxValue -or ($chefId -cne '0') -ne [bool]$GuestChef) { throw 'Wrong epoch or chef' }
    }
    $hostSide = $role -ceq 'host'
    $cook = $seat.job -ceq 'Chef'
    $fighter = $seat.job -ceq 'Fighter'
    $ordinary = $seat.job -ceq 'None'
    if ($seat.identity -cne $first -or $seat.epoch -cne $epoch -or $hostSide -ne ($seat.client -ceq '0') -or
        $cook -ne ($seat.client -ceq $chefId)) { throw "$role wrong match, owners or modules" }
    $frames = if ($hostSide) { '0' } else { '[1-9]\d*' }
    $sent = [int]$hostSide * $count
    $wire = [int]($GuestChef -and $cook) * $count
    $played = [int]$cook * $count
    $taps = if ($fighter) { 2 * $opening + $fighterPresses + 2 } elseif ($ordinary) { 11 } else { 0 }
    $null = Get-RemoteLine " tugSettings required=$fighterPresses cooldown=45 stamina=4 duelStunTenths=15$"
    $null = Get-RemoteLine ' huntSettings seconds=20 speed=25 pressure=15$'
    $null = Get-RemoteLine " PASS checks=[1-9]\d* epoch=$epoch frames=$frames taps=$taps pulls=$sent/$wire/$played leaks=0 voice=Disabled$"
    $null = Get-RemoteLine " plugins=$versionPattern maps=False MVID=$modules$"
    foreach ($stage in 'initial','final') {
        $null = Get-RemoteLine " voice stage=$stage mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False$"
    }
    foreach ($stage in 'baseline','exit') {
        $null = Get-RemoteLine " profile stage=$stage saveHook=True isolated=True lookups=[1-9]\d*/[1-9]\d* "
    }
    foreach ($rule in 'tug wire contract','Hunter Fighter versus setup','same epoch bodies owners layout and modules',
        'opening starts empty','single F preserves position','single pull moves the held chef sideways',
        'first ordinary F is quiet','ordinary passenger stays held after five pulls','fighter starts empty',
        'seven valid presses cannot release','eight presses release only the fighter','cooldown starts empty',
        'cooling fighter pulls without refreshing escape','remote outcome and ownership retained',
        'lobby retires match','no NGO bindings after disconnect') {
        $null = Get-RemoteLine " OK $rule$"
    }
    if ($hostSide -and $GuestChef) { $null = Get-RemoteLine " chefReady message=Choice bytes=$($RatLabWire.Choice) sender=$chefId choice=4 epoch=$epoch count=1$" }
    if (@($lines -cmatch ' chefReady ').Count -ne [int]($hostSide -and $GuestChef) -or
        @($lines -cmatch ' emit kind=').Count -ne $sent -or @($lines -cmatch ' wire bytes=').Count -ne $wire -or
        @($lines -cmatch ' play kind=').Count -ne $played -or @($lines -cmatch ' nativeF actor=').Count -ne $taps -or
        @($lines -cmatch ' sample stage=').Count -ne ($taps - 2 * [int]$fighter)) { throw "$role event count mismatch" }

    for ($i=1; $i -le $taps; $i++) {
        $null = Get-RemoteLine " nativeF actor=$($seat.actor) count=$i input=True control=True held=True$"
    }
    $stages = [ordered]@{ opening=2*$opening-1; ordinary=11; fighter=$fighterPresses-1; cooldown=2 }
    foreach ($stage in $stages.Keys) {
        foreach ($i in 1..$stages[$stage]) {
            $null = Get-RemoteLine " OK $stage-$i same grip and event count$"
            if ($cook -or ($stage -ceq 'ordinary') -ne $ordinary) { continue }
            $pair = $stage -in 'cooldown','ordinary'
            $progress = if ($pair) { $i % 2 } else { $i }
            $total = if ($pair) { 2 } else { $fighterPresses }
            $fill = ($progress / $total).ToString('F3', [Globalization.CultureInfo]::InvariantCulture).Replace('.', '[.,]')
            $full = $pair -and $progress -eq 0
            $center = if ($ordinary) {
                if ($progress) { 'Struggle · 1 more tap' } else { 'Struggle · 2 more taps' }
            } elseif ($pair) { "挣扎 · 再按 $(2-$progress) 下" } else { "挣脱 · 再按 $($total-$progress) 下" }
            $left = if ($ordinary) { '-' } elseif ($pair) { '冷却 [1-9]\d? 秒' } else { '被抱住' }
            $action = if ($ordinary) { 'Struggle' } else { '挣扎' }
            $sample = Get-RemoteLine (" sample stage=$stage tap=$i actor=$($seat.actor) progress=$progress bar=$fill " +
                "full=$full wait=[0-9.,]+ held=True center=$center left=$left action=$action$")
            if ($sample -cnotmatch ' wait=([0-9.,]+) ') { throw 'Bad meter wait' }
            $wait = Read-RemoteNumber $Matches[1]
            if (($wait -gt 0) -ne ($stage -eq 'cooldown') -or $wait -ge 45) { throw 'Unexpected skill cooldown' }
            if ($stage -eq 'cooldown' -and ($sample -cnotmatch ' left=冷却 (\d+) 秒 ' -or
                [Math]::Abs([int]$Matches[1] - $wait) -gt 1)) { throw 'Wrong displayed escape cooldown' }
        }
    }

    foreach ($i in 1..$count) {
        $normal = $i -gt $opening -and $i -le ($opening + 5)
        $actor = if ($normal) { $ordinaryId } else { $fighterId }
        if ($hostSide) {
            $event = Get-RemoteLine " emit kind=12 count=$i epoch=$epoch recipient=$chefId actor=$actor "
            if ($event -cnotmatch ' x=(-?1) y=0 z=0 yaw=0 start=([0-9.,]+) held=True$') { throw "Bad pull $i fields" }
            $sign[$i] = [int]$Matches[1]
            $stamp[$i] = $Matches[2]
            $when = Read-RemoteNumber $stamp[$i]
            if ($when - $last -lt .19999999) { throw "Bad pull $i cadence" }
            $last = $when
            $balance += $sign[$i]
            if ([math]::Abs($balance) -gt 2) { throw "Direction balance exceeded at $i" }
            if ($normal) { $series += $sign[$i]; $seriesBalance = $balance }
        }
        if ($cook) {
            $time = [regex]::Escape($stamp[$i])
            $held = if ($GuestChef -and $i -eq $escapePull) { '(True|False)' } else { 'True' }
            if ($GuestChef) {
                $event = Get-RemoteLine " wire bytes=$($RatLabWire.Effect) kind=12 count=$i epoch=$epoch sender=0 recipient=$chefId actor=$actor x=$($sign[$i]) y=0 z=0 yaw=0 start=$time held=$held$"
                $held = $event.Split('=')[-1]
            }
            $null = Get-RemoteLine " play kind=12 count=$i local=$chefId actor=$actor start=$time held=$held$"
        }
    }

    $single = Get-RemoteLine ' single lateral='
    if ($single -cnotmatch ' lateral=(-?[0-9.,]+) vertical=(-?[0-9.,]+) body=([0-9.,]+) head=([0-9.,]+) camera=([0-9.,]+) step=([0-9.,]+) steps=(\d+) held=True$' -or
        (Read-RemoteNumber $Matches[1]) * $sign[1] -lt .34 -or (Read-RemoteNumber $Matches[1]) * $sign[1] -gt .41 -or
        [math]::Abs((Read-RemoteNumber $Matches[2])) -gt .005) { throw "$role wrong first displacement" }
    if ($cook) {
        $maxStep = Read-RemoteNumber $Matches[6]
        if ((Read-RemoteNumber $Matches[1]) * $sign[1] -lt .355 -or
            [math]::Abs((Read-RemoteNumber $Matches[3]) - 10) -gt .35 -or
            [math]::Abs((Read-RemoteNumber $Matches[4]) - 10) -gt .5 -or [math]::Abs((Read-RemoteNumber $Matches[5]) - 10) -gt .5 -or
            $maxStep -le 0 -or $maxStep -gt .055 -or [int]$Matches[7] -lt 7) { throw 'Bad chef motion' }
        & "$PSScriptRoot/Check-PullMotion.ps1" -Lines $lines -Sign $sign[1]
        $null = Get-RemoteLine ' OK chef starts at native contact height$'
        $null = Get-RemoteLine ' OK single fixed steps stay level and within drag cap$'
        $place = Get-RemoteLine ' placement ground='
        if ($place -cnotmatch ' feet=([0-9.,]+) skin=([0-9.,]+) height=([0-9.,]+) minMove=([0-9.,]+)$' -or
            [math]::Abs((Read-RemoteNumber $Matches[1]) - (Read-RemoteNumber $Matches[2])) -gt .002 -or
            [math]::Abs((Read-RemoteNumber $Matches[2]) - .08) -gt .0001) { throw 'Chef did not start at native contact height' }
        $physics = Get-RemoteLine ' fixed dt='
        if ($physics -cnotmatch ' dt=([0-9.,]+) drag=([0-9.,]+) firstXZ=([0-9.,]+) firstY=(-?[0-9.,]+) first3D=([0-9.,]+) maxXZ=([0-9.,]+) maxY=([0-9.,]+) height=([0-9.,]+) cap=([0-9.,]+) stepsInFrame=(\d+) control=True drop=True$') {
            throw 'Missing physical-step evidence'
        }
        $dt = Read-RemoteNumber $Matches[1]
        $cap = 3.7 * $dt * (Read-RemoteNumber $Matches[2]) + .0005
        if ((Read-RemoteNumber $Matches[3]) -le 0 -or [math]::Abs((Read-RemoteNumber $Matches[4])) -gt .003 -or
            (Read-RemoteNumber $Matches[5]) -gt $cap -or (Read-RemoteNumber $Matches[6]) -gt ($cap + .000001) -or
            (Read-RemoteNumber $Matches[6]) / $dt -lt 2.25 -or (Read-RemoteNumber $Matches[6]) / $dt -gt 2.65 -or
            [math]::Abs($maxStep - (Read-RemoteNumber $Matches[6])) -gt .0002 -or
            (Read-RemoteNumber $Matches[7]) -gt .003 -or (Read-RemoteNumber $Matches[8]) -gt .005 -or
            [math]::Abs((Read-RemoteNumber $Matches[9]) - $cap) -gt .000001 -or [int]$Matches[10] -lt 1) {
            throw 'Excessive horizontal or vertical motion in a fixed step'
        }
    }
    $end = Get-RemoteLine ' ordinary taps=11 pulls=5 held=True '
    if ($end -cnotmatch ' drift=([0-9.,]+) yawDrift=([0-9.,]+) height=([0-9.,]+) pitch=([0-9.,]+)$' -or
        (Read-RemoteNumber $Matches[1]) -gt .035 -or (Read-RemoteNumber $Matches[3]) -gt .005 -or
        (Read-RemoteNumber $Matches[4]) -gt .2 -or ($cook -and (Read-RemoteNumber $Matches[2]) -gt .2)) {
        throw "$role residual motion or pitch change"
    }
    $escaped = Get-RemoteLine " escape taps=$fighterPresses pulls=$fighterPulls free=True progress=0 "
    if ($escaped -cnotmatch ' wait=([0-9.,]+) boost=([0-9.,]+) escapeSeconds=(\d+) signals=([01]) immunity=(True|False)$') {
        throw 'Missing escape timers'
    }
    $remaining = [int]$Matches[3]
    if ((Read-RemoteNumber $Matches[1]) -ne 0 -or (Read-RemoteNumber $Matches[2]) -ne 0 -or
        [int]$Matches[4] -ne [int]($fighter -and !$hostSide) -or $Matches[5] -cne [string]$cook -or
        ($fighter -and ($remaining -le 41 -or $remaining -gt 45)) -or
        (!$fighter -and $remaining -ne 0)) { throw "$role wrong escape timers" }
    $cooldown = Get-RemoteLine ' cooldown side='
    if ($cooldown -cnotmatch ' side=(-?[0-9.,]+) before=([0-9.,]+) after=([0-9.,]+) held=True progress=0$' -or
        (Read-RemoteNumber $Matches[1]) * $sign[$count] -lt .34 -or (Read-RemoteNumber $Matches[1]) * $sign[$count] -gt .41 -or
        ($fighter -and ((Read-RemoteNumber $Matches[3]) -le 0 -or (Read-RemoteNumber $Matches[2]) -ge $remaining -or
            (Read-RemoteNumber $Matches[3]) -ge (Read-RemoteNumber $Matches[2])))) { throw "$role bad cooldown pull" }

    if ($GuestChef) {
        $null = Get-RemoteLine ' OK replacement passenger causes no motion$'
        $null = Get-RemoteLine ' OK new passenger moves guest chef$'
        $quiet = Get-RemoteLine " guestQuiet .* held=True delayed=$([int]$cook) resumed=$([int]$cook)$"
        if ($quiet -cnotmatch ' drift=([0-9.,]+) heading=([0-9.,]+) ' -or
            (Read-RemoteNumber $Matches[1]) -gt .012 -or (Read-RemoteNumber $Matches[2]) -gt .45) {
            throw "$role wrong passenger was disturbed"
        }
        $pulse = Get-RemoteLine ' ordinaryPulse side='
        if ($pulse -cnotmatch ' side=(-?[0-9.,]+) retained=([0-9.,]+) held=True$' -or
            (Read-RemoteNumber $Matches[1]) * $sign[3] -lt .34 -or (Read-RemoteNumber $Matches[1]) * $sign[3] -gt .41 -or
            [math]::Abs((Read-RemoteNumber $Matches[2]) - 10 * [int]$cook) -gt .5) { throw "$role bad ordinary pulse" }
        if ($cook) {
            foreach ($rule in 'pending effect was valid while held','chef can change passengers',
                'changed hands during packet lifetime','fresh wrong-passenger cast ignored') {
                $null = Get-RemoteLine " OK $rule$"
            }
            $swap = Get-RemoteLine " guestSwap messageActor=$fighterId heldActor=$ordinaryId age=.* first=$([regex]::Escape($stamp[1])) delayed=$([regex]::Escape($stamp[2]))$"
            if ($swap -cnotmatch ' age=(-?[0-9.,]+) ' -or (Read-RemoteNumber $Matches[1]) -lt -.25 -or
                (Read-RemoteNumber $Matches[1]) -ge .4) { throw 'Passenger change outside freshness window' }
        }
    } else {
        foreach ($rule in 'one hunt and chef-only forward footprints','one caged rat raises live tier','rescue lowers same active hunt',
            'hunt expired without resetting session','synchronized computer text') {
            $null = Get-RemoteLine " OK $rule$"
        }
        if ($hostSide) {
            $null = Get-RemoteLine ' OK twenty second hunt begins on Shift$'
            $window = Get-RemoteLine ' huntWindow before='
            if ($window -cnotmatch ' before=([0-9.,]+) observed=([0-9.,]+) until=([0-9.,]+)$') { throw 'Missing hunt window' }
            $before = Read-RemoteNumber $Matches[1]
            $observed = Read-RemoteNumber $Matches[2]
            $until = Read-RemoteNumber $Matches[3]
            if ($observed -lt $before -or $observed - $before -ge 1 -or $until -lt ($before + 20) -or $until -gt ($observed + 20)) {
                throw 'Bad hunt duration'
            }
            $huntDeadline = [regex]::Escape($Matches[3])
            $hunger = Get-RemoteLine ' hunger free='
            if ($hunger -cnotmatch ' free=([0-9.,]+) prisoner=([0-9.,]+) ratio=([0-9.,]+)$' -or
                (Read-RemoteNumber $Matches[2]) -le 0 -or
                [math]::Abs((Read-RemoteNumber $Matches[1]) / (Read-RemoteNumber $Matches[2]) - .575) -gt .02 -or
                [math]::Abs((Read-RemoteNumber $Matches[3]) - .575) -gt .02) { throw 'Bad hunger pressure sample' }
        }
        $null = Get-RemoteLine " trail before=\d+ after=\d+ vertices=\d+ forward=$hostSide until=$huntDeadline tier=0 "
        $rate = if ($ordinary) { 2 } else { 0 }
        $null = Get-RemoteLine " prison tier=1 until=$huntDeadline guestFrames=$frames score=1 cageMultiplier=$rate$"
        $null = Get-RemoteLine " rescued tier=0 until=$huntDeadline score=1 cageMultiplier=0$"
        $pressure = Get-RemoteLine ' hud stage=pressure '
        $released = Get-RemoteLine ' hud stage=released '
        if (($pressure.Contains('Caged #1 · Hunger drain ×2')) -ne $ordinary -or
            (!$ordinary -and $pressure -cmatch 'Hunger drain ×|饥饿 ×') -or
            $released.Contains('Hunger drain ×') -or $released.Contains('饥饿 ×')) {
            throw "Incorrect cage hunger display $role"
        }
        if ($hostSide) {
            foreach ($rule in 'chef caging immediately closes open door','first cage doubles drain without hunt pressure','original difficulty with valid mixed questions') {
                $null = Get-RemoteLine " OK $rule$"
            }
            $null = Get-RemoteLine ' OK native opposing walk and interaction still work$'
            $null = Get-RemoteLine ' OK turning chef can deliberately let go$'
            $null = Get-RemoteLine ' OK native mid-pulse release takes effect$'
            $null = Get-RemoteLine ' OK release stops side force and preserves partial turn$'
            $release = Get-RemoteLine ' earlyDrop turn='
            if ($release -cnotmatch ' turn=([0-9.,]+) immediate=([0-9.,]+) retained=([0-9.,]+) eye=([0-9.,]+) drift=([0-9.,]+) control=True$' -or
                (Read-RemoteNumber $Matches[1]) -lt 1 -or (Read-RemoteNumber $Matches[1]) -gt 9.5 -or
                [math]::Abs((Read-RemoteNumber $Matches[2]) - (Read-RemoteNumber $Matches[1])) -gt .1 -or
                [math]::Abs((Read-RemoteNumber $Matches[3]) - (Read-RemoteNumber $Matches[1])) -gt .2 -or
                [math]::Abs((Read-RemoteNumber $Matches[4]) - (Read-RemoteNumber $Matches[1])) -gt .45 -or
                (Read-RemoteNumber $Matches[5]) -gt .012) { throw 'Bad mid-pulse release' }
            $counter = Get-RemoteLine ' counter opposite='
            if ($counter -cnotmatch ' opposite=([0-9.,]+) steps=(\d+) control=True drop=True$' -or
                (Read-RemoteNumber $Matches[1]) -lt .15 -or [int]$Matches[2] -lt 10) { throw 'Counter walk or interaction failed' }
            $null = Get-RemoteLine ' OK bounded random signs accumulate after regrab$'
            $seriesLine = Get-RemoteLine " series balance=$seriesBalance ordinary=$series turn="
            if ($seriesLine -cnotmatch ' turn=(-?[0-9.,]+)$' -or
                [math]::Abs((Read-RemoteNumber $Matches[1]) - 10 * $series) -gt .65) { throw 'Wrong cumulative turn' }
            $null = Get-RemoteLine ' OK pull reduces forward inertia without disabling walking$'
            $walk = Get-RemoteLine ' walk tug='
            if ($walk -cnotmatch ' tug=([0-9.,]+) free=([0-9.,]+) steps=6/6 ratio=([0-9.,]+) held=True$' -or
                (Read-RemoteNumber $Matches[1]) -le .02 -or (Read-RemoteNumber $Matches[2]) -le .12 -or
                (Read-RemoteNumber $Matches[3]) -gt .85 -or
                [math]::Abs((Read-RemoteNumber $Matches[3]) - (Read-RemoteNumber $Matches[1]) / (Read-RemoteNumber $Matches[2])) -gt .001) {
                throw 'Bad forward inertia comparison'
            }
        }
        if ($fighter) {
            foreach ($label in 'baseline','pressure-cost','released') {
                $meter = Get-RemoteLine " sprint kind=$label tier=$([int]($label -ceq 'pressure-cost')) steps=\d+ "
                $ratio = if ($label -ceq 'pressure-cost') { 1.15 } else { 1.0 }
                if ($meter -cnotmatch ' steps=(\d+) native=([0-9.,]+) actual=([0-9.,]+) ratio=([0-9.,]+)$' -or
                    [int]$Matches[1] -lt 12 -or (Read-RemoteNumber $Matches[2]) -le 0 -or
                    [math]::Abs((Read-RemoteNumber $Matches[3]) / (Read-RemoteNumber $Matches[2]) - $ratio) -gt .006 -or
                    [math]::Abs((Read-RemoteNumber $Matches[4]) - $ratio) -gt .006) { throw "Bad sprint sample $label" }
                $null = Get-RemoteLine " OK $label physical sprint multiplier$"
            }
        }
    }
    $lines | Where-Object { $_ -cmatch ' (tugSettings |placement ground=|single lateral=|fixed dt=|impulse sample=|correction input=|counter opposite=|earlyDrop turn=|ordinary taps=|series balance=|walk tug=|escape taps=|cooldown side=|guestQuiet |guestSwap |ordinaryPulse |huntSettings |huntWindow |trail before=|cage closeBefore=|sprint kind=|hunger free=|prison tier=|rescued tier=|computer generated=|roomDoor |PASS checks=)' }
}
$parts = $first.Split('|')
if ($parts[1] -cne "$($jobs.Chef.actor)/$($jobs.Chef.client)" -or $parts[2] -cne "$($jobs.Fighter.actor)/$($jobs.Fighter.client)" -or
    $parts[3] -cne "$($jobs.None.actor)/$($jobs.None.client)" -or
    @($jobs.Values.client | Sort-Object -Unique).Count -ne 3 -or @($jobs.Values.actor | Sort-Object -Unique).Count -ne 3) {
    throw 'Wrong body, seat or plugin mapping.'
}
Write-Host "Verified tug trio guestChef=$([bool]$GuestChef) $Token SHA256=$($meta.sha256)"
