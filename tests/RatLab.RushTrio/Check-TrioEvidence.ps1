#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../RatLab.LocalTrio/TrioPaths.ps1"
$version = Get-TrioVersion
$versionPattern = [regex]::Escape($version)
$meta = Get-Content -LiteralPath "$Destination/trio.json" -Raw | ConvertFrom-Json
if ($meta.scope -cne 'RatLab.LocalTrio' -or $meta.pluginVersion -cne $version -or $meta.maps -ne $false -or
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
$shared = @{}
$charges = 3
$afterCharge = 100 - 35
$pullCount = [int]($afterCharge / 5)
$pressCount = $charges + $pullCount + 2
foreach ($role in 'host','one','two') {
    $all = Get-Content -LiteralPath "$Destination/$Token-$role.log" -Encoding utf8
    $errors = @($all -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin|\[Trio17\].* FAIL | leaked pull | unexpected packet ')
    if ($errors.Count) { throw "$role unexpected errors $($errors | Select-Object -First 3)" }
    $lines = @($all -cmatch "\[Trio17\] $role t=[0-9.,]+ ")
    $null = Get-RemoteLine " boot token=$Token batch=True loopback=127\.0\.0\.1:27841$"
    $null = Get-RemoteLine ' channel=ratlab\.advanced\.v24 payload=236 frame=232 report=32 cast=40 action=5 aimed=8 meal=21 intent=17$'
    $null = Get-RemoteLine ' OK v24 meal 17 \+ epoch 4$'
    $null = Get-RemoteLine ' OK v24 wire sizes$'
    $matchLine = Get-RemoteLine ' match epoch='
    if ($matchLine -cnotmatch ' match epoch=(?<epoch>[1-9]\d*) local=(?<client>\d+) job=(?<job>Chef|Strongman|None) actor=(?<actor>\d+) identity=(?<identity>.+)$') {
        throw "$role bad identity"
    }
    $seat = $Matches
    $jobs.Add($seat.job, $seat)
    if (!$first) { $first = $seat.identity }
    if ($seat.identity -cne $first -or ($role -ceq 'host') -ne ($seat.job -ceq 'Chef')) { throw "$role wrong match, owners or modules" }
    $hostSide = $role -ceq 'host'
    $strong = $seat.job -ceq 'Strongman'
    $guest = $seat.job -ceq 'None'
    $frames = if ($hostSide) { '0' } else { '[1-9]\d*' }
    $count = [int]$hostSide * $pullCount
    $null = Get-RemoteLine ' prices charge=35 pull=5 cooldown=5$'
    $null = Get-RemoteLine ' tugSettings required=20 budget=13$'
    if ($strong) {
        $null = Get-RemoteLine ' pullMeter stage=opening progress=0/20 energy=65 held=True shown=True$'
        $null = Get-RemoteLine ' pullMeter stage=empty progress=10/20 energy=0 held=True shown=True$'
    }
    if (@($lines -cmatch ' pullMeter ').Count -ne 2 * [int]$strong) { throw "$role unexpected pull meter" }
    if (@($lines -cmatch ' chefReady ').Count) { throw "$role unexpected chef readiness packet" }
    $null = Get-RemoteLine ' huntSettings seconds=20 speed=25 pressure=15$'
    $null = Get-RemoteLine " PASS checks=[1-9]\d* epoch=$($seat.epoch) frames=$frames aimed=$([int]$hostSide * $pressCount) charges=$([int]$strong * $charges) tosses=$([int]$guest) pulls=$count/$count/0 voice=Disabled$"
    $null = Get-RemoteLine " plugins=$versionPattern maps=False MVID=$($first.Split('|')[5])$"
    foreach ($stage in 'initial','final') {
        $null = Get-RemoteLine " voice stage=$stage mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False$"
    }
    foreach ($stage in 'baseline','exit') {
        $null = Get-RemoteLine " profile stage=$stage saveHook=True isolated=True lookups=[1-9]\d*/[1-9]\d* "
    }
    foreach ($rule in 'v24 Hunter Strongman versus setup','same epoch bodies owners layout and modules',
        'partial meal grants no energy','one native meal grants private power','push follows owned camera once',
        'toss follows owned camera once','push physical result and witness','toss physical result and witness',
        'refill-partial meal grants no energy','refill-one native meal grants private power',
        'two metre free charge and natural stop','held while charge cooling',
        'one billed pull during cooldown and fast repeat refused','single pull moves the held chef sideways',
        'native regrab preserves the reserve',
        'paid pulls exhaust reserve without escape leakage or drift','only explicit native drop releases the strongman',
        'one hunt and chef-only forward footprints','one caged rat raises live tier','rescue lowers same active hunt',
        'hunt expired without resetting session','synchronized computer text','remote outcome and ownership retained',
        'lobby retires match','no NGO bindings after disconnect') {
        $null = Get-RemoteLine " OK $rule$"
    }
    $energy = if ($strong) { 100 } else { 0 }
    $null = Get-RemoteLine " meal id=\d+ score=0->1 amount=100 energy=$energy before=0$"
    $null = Get-RemoteLine " meal id=\d+ score=1->2 amount=100 energy=$energy before=$([int]$strong * 30)$"
    $solo = Get-RemoteLine " solo metres=.* energy=$([int]$strong * $afterCharge) wait=[0-9.,]+$"
    if ($solo -cnotmatch ' metres=([0-9.,]+) side=(-?[0-9.,]+) steps=(\d+) duration=([0-9.,]+) drift=([0-9.,]+) other=([0-9.,]+) ' -or
        [math]::Abs((Read-RemoteNumber $Matches[1]) - 2) -gt .06 -or [math]::Abs((Read-RemoteNumber $Matches[2])) -gt .06 -or
        (Read-RemoteNumber $Matches[5]) -gt .04 -or (Read-RemoteNumber $Matches[6]) -gt .06 -or
        ($strong -and ([int]$Matches[3] -lt 3 -or [math]::Abs((Read-RemoteNumber $Matches[4]) - .28) -gt .041))) {
        throw "$role free charge did not travel two metres in 0.28s"
    }
    $single = Get-RemoteLine " single lateral=.* energy=$([int]$strong * 60) wait=[0-9.,]+->[0-9.,]+ held=True$"
    if ($single -cnotmatch ' lateral=(-?[0-9.,]+) sign=(-?[01]) body=([0-9.,]+) head=([0-9.,]+) camera=([0-9.,]+) step=([0-9.,]+) steps=(\d+) earlyGap=([0-9.,]+) energy=\d+ wait=([0-9.,]+)->([0-9.,]+) held=True$') {
        throw "$role missing single pulse data"
    }
    $lateral = Read-RemoteNumber $Matches[1]
    if ($hostSide) {
        $side = [int]$Matches[2]
        $maxStep = Read-RemoteNumber $Matches[6]
        if ([math]::Abs($side) -ne 1 -or $lateral * $side -lt .355 -or
            [math]::Abs((Read-RemoteNumber $Matches[3]) - 10) -gt .35 -or
            [math]::Abs((Read-RemoteNumber $Matches[4]) - 10) -gt .5 -or [math]::Abs((Read-RemoteNumber $Matches[5]) - 10) -gt .5 -or
            $maxStep -le 0 -or $maxStep -gt .055 -or [int]$Matches[7] -lt 7 -or (Read-RemoteNumber $Matches[8]) -ge .2) {
            throw 'Bad chef motion or fast-repeat timing'
        }
        & "$PSScriptRoot/Check-PullMotion.ps1" -Lines $lines -Sign $side
    }
    if ($lateral * $side -lt .34 -or $lateral * $side -gt .41 -or ($strong -and
        ((Read-RemoteNumber $Matches[10]) -le 0 -or (Read-RemoteNumber $Matches[10]) -ge (Read-RemoteNumber $Matches[9])))) {
        throw "$role side or charge cooldown mismatch"
    }
    $end = Get-RemoteLine " pulls issued=$count played=$count leaked=0 taps=$([int]$strong * $pressCount) aimed=$([int]$hostSide * $pressCount) energy=0 wait=0[.,]000 held=True lost=False "
    if ($end -cnotmatch ' drift=([0-9.,]+) yawDrift=([0-9.,]+) height=([0-9.,]+) pitch=([0-9.,]+)$' -or
        (Read-RemoteNumber $Matches[1]) -gt .035 -or (Read-RemoteNumber $Matches[3]) -gt .005 -or
        (Read-RemoteNumber $Matches[4]) -gt .2 -or ($hostSide -and (Read-RemoteNumber $Matches[2]) -gt .2)) {
        throw "$role residual motion or pitch change"
    }
    if (@($lines -cmatch ' emit kind=13 phase=4 ').Count -ne $count -or @($lines -cmatch ' play phase=4 ').Count -ne $count -or
        @($lines -cmatch ' rush bytes=40 .* phase=4 ').Count -or @($lines -cmatch ' aim bytes=8 ').Count -ne ($pressCount * [int]$hostSide) -or
        @($lines -cmatch ' nativeF actor=').Count -ne ($pressCount * [int]$strong)) { throw "$role event count mismatch" }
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
            [math]::Abs((Read-RemoteNumber $Matches[1]) / (Read-RemoteNumber $Matches[2]) - 1.15) -gt .02 -or
            [math]::Abs((Read-RemoteNumber $Matches[3]) - 1.15) -gt .02) { throw 'Bad hunger pressure sample' }
    }
    $null = Get-RemoteLine " trail before=\d+ after=\d+ vertices=\d+ forward=$hostSide until=$huntDeadline tier=0 "
    $null = Get-RemoteLine " prison tier=1 until=$huntDeadline guestFrames=$frames score=1$"
    foreach ($kind in 'push','toss') {
        $reserve = if (!$strong) { 0 } elseif ($kind -ceq 'push') { 65 } else { 30 }
        $line = Get-RemoteLine " impact kind=$kind .* energy=$reserve wait="
        if ($line -cnotmatch ' eye=([0-9.,]+) wire=([0-9.,]+) dash=([0-9.,]+) .* forward=([0-9.,]+) peak=([0-9.,]+) ') { throw "$role missing impact data" }
        $yaw = if ($kind -ceq 'push') { 90 } else { 270 }
        $dist = if ($kind -ceq 'push') { 3.5 } else { 2 }
        $tolerance = if ($kind -ceq 'push') { .17 } else { .4 }
        if ([math]::Abs((Read-RemoteNumber $Matches[1]) - $yaw) -gt .3 -or
            [math]::Abs((Read-RemoteNumber $Matches[2]) - $yaw) -gt .3 -or
            (Read-RemoteNumber $Matches[3]) -lt .044 -or [math]::Abs((Read-RemoteNumber $Matches[4]) - $dist) -gt $tolerance -or
            ($guest -and $kind -ceq 'toss' -and (Read-RemoteNumber $Matches[5]) -lt .8)) { throw "$role $kind angle or travel mismatch" }
        if ($shared.ContainsKey($kind) -and $shared[$kind] -cne $Matches[1]) { throw "$role different F angle" }
        $shared[$kind] = $Matches[1]
    }
    if ($hostSide) {
        $null = Get-RemoteLine ' pushCast recipient=0 metres=3[.,]500$'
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
        foreach ($rule in 'chef caging immediately closes open door','native hunger pressure excludes prisoner','original difficulty with valid mixed questions') {
            $null = Get-RemoteLine " OK $rule$"
        }
        $owner = $first.Split('|')[2].Split('/')
        foreach ($i in 1..$pressCount) { $null = Get-RemoteLine " aim bytes=8 sender=$($owner[1]) count=$i " }
        $last = -1
        $balance = $series = 0
        foreach ($i in 1..$pullCount) {
            $request = if ($i -eq 1) { 4 } else { $i + 4 }
            $emit = Get-RemoteLine " emit kind=13 phase=4 count=$i request=$request recipient=0 actor=$($owner[0]) x=-?1 y=0 z=0 "
            if ($emit -cnotmatch ' x=(-?1) y=0 z=0 start=([0-9.,]+) gap=([0-9.,]+) held=True$') { throw "Bad pull $i fields" }
            $stamp = Read-RemoteNumber $Matches[2]
            $balance += [int]$Matches[1]
            if ([math]::Abs($balance) -gt 2) { throw "Direction balance exceeded at $i" }
            if ($i -ge 4) { $series += [int]$Matches[1] }
            if ($stamp - $last -lt .19999999 -or ($i -eq 1 -and [int]$Matches[1] -ne $side)) { throw "Bad pull $i timing or side" }
            $last = $stamp
            $null = Get-RemoteLine " play phase=4 count=$i local=0 held=True start=$([regex]::Escape($Matches[2]))$"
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
        $seriesLine = Get-RemoteLine " series balance=$balance afterRegrab=$series turn="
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
    if ($strong) {
        foreach ($i in 1..$pressCount) { $null = Get-RemoteLine " nativeF actor=$($seat.actor) count=$i eye=[0-9.,]+ input=True control=True$" }
        foreach ($i in 2..$pullCount) { $null = Get-RemoteLine " debit accepted=$i energy=$($afterCharge - 5 * $i) wait=[0-9.,]+ held=$($i -ne 3)$" }
        foreach ($phase in 0,3) {
            if (@($lines -cmatch " rush bytes=40 id=$($seat.actor) phase=$phase ").Count -ne 3) { throw "Bad charge phase $phase count" }
        }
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
    if ($guest) {
        foreach ($phase in 2,3) { $null = Get-RemoteLine " rush bytes=40 id=$($seat.actor) phase=$phase " }
    }
    $lines | Where-Object { $_ -cmatch ' (prices charge=|meal id=|impact kind=|solo metres=|placement ground=|single lateral=|fixed dt=|impulse sample=|correction input=|counter opposite=|earlyDrop turn=|pulls issued=|series balance=|walk tug=|huntSettings |huntWindow |trail before=|cage closeBefore=|sprint kind=|hunger free=|prison tier=|computer generated=|roomDoor |PASS checks=)' }
}
$parts = $first.Split('|')
if ($parts.Count -ne 6 -or $parts[0] -cne $jobs.Chef.epoch -or $jobs.Chef.client -cne '0' -or
    $parts[1] -cne "$($jobs.Chef.actor)/0" -or $parts[2] -cne "$($jobs.Strongman.actor)/$($jobs.Strongman.client)" -or
    $parts[3] -cne "$($jobs.None.actor)/$($jobs.None.client)" -or $parts[5] -cnotmatch '^[a-f0-9]{32}(,[a-f0-9]{32}){3}$' -or
    @($jobs.Values.client | Sort-Object -Unique).Count -ne 3 -or @($jobs.Values.actor | Sort-Object -Unique).Count -ne 3) {
    throw 'Wrong body, seat or plugin mapping.'
}
Write-Host "Verified remote trio $Token SHA256=$($meta.sha256)"
