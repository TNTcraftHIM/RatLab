#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory,ParameterSetName='Fixture')][string]$Destination,
    [Parameter(ParameterSetName='Fixture')][switch]$Archive,
    [Parameter(Mandatory,ParameterSetName='LocalPair')][string]$HostLog,
    [Parameter(Mandatory,ParameterSetName='LocalPair')][string]$GuestLog,
    [Parameter(Mandatory)][ValidatePattern('^pair17_[0-9a-f]{32}$')][string]$Token,
    [string]$PluginVersion
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
. "$PSScriptRoot/../RatLab.LocalPair/Wire.ps1"
if ($PSBoundParameters.ContainsKey('PluginVersion')) { Assert-RatLabVersion $PluginVersion }
else { $PluginVersion = Get-RatLabVersion }
if ($PSCmdlet.ParameterSetName -eq 'LocalPair') {
    $Destination = Split-Path -Parent (Resolve-Path -LiteralPath $HostLog).Path
    if ((Resolve-Path -LiteralPath $HostLog).Path -cne (Join-Path $Destination "$Token-host.log") -or
        (Resolve-Path -LiteralPath $GuestLog).Path -cne (Join-Path $Destination "$Token-one.log")) {
        throw 'Logs must belong to this run and directory.'
    }
} else {
    $HostLog = "$Destination/$Token-host.log"
    $GuestLog = "$Destination/$Token-one.log"
}
$meta = Get-Content -LiteralPath "$Destination/pair.json" -Raw | ConvertFrom-Json -AsHashtable
$fixture = Get-Content -LiteralPath "$Destination/expanded.json" -Raw | ConvertFrom-Json -AsHashtable
if ($meta.pluginVersion -cne $PluginVersion -or
    $meta.package -cne (Get-RatLabReleaseName $PluginVersion) -or $meta.sha256 -notmatch '^[a-f0-9]{64}$' -or
    $fixture.scope -cne 'Expanded39' -or $fixture.probe -notmatch '^[a-f0-9]{64}$' -or
    $fixture.probe -cne $meta.hashes['BepInEx/plugins/RatLab.LocalPair.dll'] -or
    (Get-Content -LiteralPath "$Destination/$Token-permit" -Raw).Trim() -cne 'Expanded39' -or
    @(Get-ChildItem -LiteralPath $Destination -Filter "$Token*abort").Count) {
    throw 'Invalid or aborted goals pair.'
}
$snapshots=@{}
function Get-ExpandedRecord([string]$Pattern) {
    $found=@($rows -cmatch $Pattern)
    if ($found.Count -ne 1) { throw "$role r=$round expected exactly one $Pattern, found $($found.Count)" }
    return $found[0]
}
function Compare-ExpandedRecord([string]$Key,[string]$Value) {
    $keyName="$round-$Key"
    if ($role -eq 'host') { $snapshots.Add($keyName,$Value) }
    elseif (!$snapshots.ContainsKey($keyName) -or $snapshots[$keyName] -cne $Value) { throw "Peers disagree on $keyName" }
}
function Get-GoalDeadline([long]$Stamp, [double]$Previous) {
    # The host checks each award + 27s in the probe. A later award cannot occur during that lock.
    $until = [BitConverter]::Int64BitsToDouble($Stamp)
    if (![double]::IsFinite($until) -or $until - $Previous -lt 27) {
        throw "Invalid one-rat lock deadline on $role r=$round."
    }
    return $until
}
function Test-GoalInput([string]$Station, [string[]]$Ids) {
    $actual = @($rows -cmatch "^INPUT station=$Station ")
    if ($actual.Count -ne $Ids.Count) { throw "Wrong input count for $Station" }
    for ($i = 0; $i -lt $Ids.Count; $i++) {
        if ($actual[$i] -cne "INPUT station=$Station id=$($Ids[$i]) owner=$owner") {
            throw "Unexpected $Station object or owner on $role r=$round"
        }
    }
}
$kitchen = [bool](Select-String -LiteralPath $HostLog -Pattern ' r=0 scenario=Kitchen$' -Quiet)
$native = [bool](Select-String -LiteralPath $HostLog -Pattern ' r=0 scenario=Native$' -Quiet)
$candles = [bool](Select-String -LiteralPath $HostLog -Pattern ' r=0 scenario=Candles$' -Quiet)
$relight = [bool](Select-String -LiteralPath $HostLog -Pattern ' r=0 scenario=Relight$' -Quiet)
$kick = [bool](Select-String -LiteralPath $HostLog -Pattern ' r=0 scenario=Kick$' -Quiet)
$pour = [bool](Select-String -LiteralPath $HostLog -Pattern ' r=0 scenario=Pour$' -Quiet)
$sinks = [bool](Select-String -LiteralPath $HostLog -Pattern ' r=0 scenario=Sinks$' -Quiet)
if (($native -or $candles -or $pour -or $sinks) -ne $Archive.IsPresent) {
    throw 'Only Expanded, Relight, Kick and Kitchen are supported. Archived experiments require -Archive for offline replay.'
}
if ($PSCmdlet.ParameterSetName -eq 'LocalPair' -and $env:RATLAB_GOALS_SCENARIO -and
    $env:RATLAB_GOALS_SCENARIO -cne $(if ($kick) {'Kick'} elseif ($kitchen) {'Kitchen'} elseif ($relight) {'Relight'} else {'Expanded'})) {
    throw 'The observed task scenario differs from the requested run.'
}
if ($kitchen) { . "$PSScriptRoot/Check-KitchenEvidence.ps1" }
if ($native) { . "$PSScriptRoot/Check-NativeEvidence.ps1" }
if ($relight) { . "$PSScriptRoot/Check-RelightEvidence.ps1" }
if ($kick) { . "$PSScriptRoot/Check-KickEvidence.ps1" }
if ($candles) { . "$PSScriptRoot/Check-CandleEvidence.ps1" }
if ($pour) { . "$PSScriptRoot/Check-PourEvidence.ps1" }
if ($sinks) { . "$PSScriptRoot/Check-SinkEvidence.ps1" }
foreach ($role in 'host','one') {
    if (Test-Path -LiteralPath "$Destination/$role/.trio-no-profile") { throw "$role escaped profile isolation." }
    $path=if ($role -eq 'host') { $HostLog } else { $GuestLog }
    $log=Get-Content -LiteralPath $path -Encoding utf8
    $bad=@($log -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin|\[Expanded39\].* FAIL |No goal object found for goal')
    if ($bad.Count) { throw "$role errors $($bad | Select-Object -First 3)" }
    $events=@($log | Where-Object { $_ -cmatch '\[Expanded39\]' } | ForEach-Object { $_ -creplace '^.*?\[Expanded39\] ','' })
    $end = if ($kick) { 7 } elseif ($native) { 4 } else { 3 }
    if (@($events -cnotmatch "^$role r=[0-$end] ").Count) { throw "Wrong peer or round in $role" }
    $round=0
    $rows=@($events -cmatch "^$role r=0 " -creplace "^$role r=0 ",'')
    $null=Get-ExpandedRecord "^boot token=$Token batch=True monitor=2 loopback=127\.0\.0\.1:27841$"
    $null=Get-ExpandedRecord '^OK silent, local transport, isolated profile$'
    $null=Get-ExpandedRecord '^OK runtime plugin set and protocol$'
    $null=Get-ExpandedRecord '^OK host task settings only, roles disabled on both peers$'
    Compare-ExpandedRecord modules (Get-ExpandedRecord "^version=$([regex]::Escape($PluginVersion)) modules=[0-9a-f]{32}(?:,[0-9a-f]{32}){3}$")
    Compare-ExpandedRecord scenario (Get-ExpandedRecord '^scenario=(Native|Expanded|Candles|Relight|Kick|Kitchen|Pour|Sinks)$')
    if ($sinks) {
        Test-SinkRecords
        continue
    }
    if ($pour) {
        Test-PourRecords
        continue
    }
    if ($candles) {
        Test-CandleRecords
        continue
    }
    if ($native) {
        Test-NativeRecords
        continue
    }
    $null=Get-ExpandedRecord "^channel=ratlab\.advanced\.$([regex]::Escape($PluginVersion)) $([regex]::Escape($RatLabLayout))$"
    $null=Get-ExpandedRecord '^OK cage timing defaults on but remains inactive in tasks-only rounds$'
    if ((Get-ExpandedRecord '^OK goal lock defaults ') -cne 'OK goal lock defaults on and uses the fixed 30s base') {
        throw "Wrong goal lock defaults on $role."
    }
    $timings = @($events -cmatch '^\w+ r=\d+ OK one rat uses ' -creplace '^host r=(\d+) OK one rat uses a 27-second lock$', '$1')
    if (($timings -join ',') -cne $(if ($role -ceq 'host' -and !$kick -and !$kitchen) { '1,2' } else { '' })) {
        throw "Wrong one-rat lock evidence for $role."
    }
    $null=Get-ExpandedRecord '^OK Tarot and Gambler default on, disabled in the host preset$'
    $null=Get-ExpandedRecord '^OK eight legacy keys preserved and unbound$'
    $retired=if ($role -eq 'host') { 8 } else { 0 }
    $null=Get-ExpandedRecord "^PRESET retired=$retired bound=0$"
    if ($kick) {
        Test-KickRecords
        continue
    }
    if ($relight) {
        Test-RelightRecords
        continue
    }
    if ($kitchen) {
        Test-KitchenRecords
        continue
    }
    $previous=0
    foreach ($round in 1,2) {
        $rows=@($events -cmatch "^$role r=$round " -creplace "^$role r=$round ",'')
        $rat=if ($round -eq 1) { 'one' } else { 'host' }
        $chef=$role -ne $rat
        $middle=if ($round -eq 1) { 12 } else { 1002 }
        $spare=if ($round -eq 1) { 0 } else { 3 }
        $stockSpare=if ($round -eq 1) { 'ClogToiletMale' } else { 'HackComputer' }
        $id=Get-ExpandedRecord "^identity=.+ chefHere=$chef$"
        if ($id -cnotmatch "^identity=(?<body>(?<epoch>[1-9]\d*)\|(?<c>\d+)\|(?<r>\d+)\|(?<chef>\d+)\|(?<rat>\d+)\|1001,$middle,7,$spare\|\d+(?:,\d+){8}) ") {
            throw "Invalid actor, station or deck identity $id"
        }
        $epoch=$Matches.epoch
        if (($Matches.chef -eq '0') -ne ($round -eq 1) -or ($Matches.rat -eq '0') -ne ($round -eq 2) -or
            $Matches.r -eq $Matches.c -or $epoch -eq $previous) { throw 'Wrong role or stale round.' }
        Compare-ExpandedRecord identity $Matches.body
        $previous=$epoch
        $owner=if ($role -eq $rat) { $Matches.rat } else { $Matches.chef }
        $devices=($Matches.body.Split('|')[-1]).Split(',')
        if (@($devices | Select-Object -Unique).Count -ne 9) { throw 'Reused station id.' }
        $pool=3
        $draws=[int]($role -ceq 'host')
        $null=Get-ExpandedRecord "^REGISTRY service=1001,1002,1007,1008,1009,1010,1011 draws=$draws stock=$draws points=0$"
        $priority=if ($round -eq 1) {1} else {0}
        $null=Get-ExpandedRecord '^OK only the host edits the opening priority$'
        if ($role -eq 'host' -and $priority) {
            $null=Get-ExpandedRecord '^PRIORITY ordinary=3 slot=0 restored=ClogToiletMale$'
        } elseif (@($rows -cmatch '^PRIORITY ').Count) { throw 'Unexpected priority draw.' }
        $active=if ($round -eq 1) {'3,1,0,2,64,67,3'} else {'3'}
        $options=@($rows -cmatch '^POOL ')
        $masks=$active.Split(',')
        if ($options.Count -ne $masks.Count) { throw 'Wrong number of selections.' }
        for ($i=0; $i -lt $masks.Count; $i++) {
            if ($options[$i] -cne "POOL step=$($i+1) enabled=$($masks[$i]) lock=30 priority=$priority retired=0") { throw 'Unexpected lobby selection.' }
        }
        $supply=Get-ExpandedRecord "^SUPPLY pool=$pool selected=\d+ ids="
        Compare-ExpandedRecord paperStock $supply
        if ($round -eq 1) {
            if ($supply -cne 'SUPPLY pool=3 selected=0 ids=none') { throw 'Conflicting toilet received supply.' }
        } else {
            if ($supply -cnotmatch '^SUPPLY pool=3 selected=8 ids=(?<ids>\d+(?:,\d+){7})$') { throw 'Expected eight networked paper balls.' }
            $paperIds=$Matches.ids.Split(',')
            if (@($paperIds | Select-Object -Unique).Count -ne 8) { throw 'Duplicate paper ID.' }
        }
        if ($role -eq 'host') {
            $clog=$round -eq 2
            $draw=Get-ExpandedRecord '^DRAW '
            if ($draw -cnotmatch "^DRAW stock=ChewCables,RingBell,PushBottle,$stockSpare count=[1-9]\d* seed=[1-9]\d* pool=$pool canClog=$clog nearby=(?<near>\d+) spawned=(?<added>\d+) total=(?<total>\d+)$") {
                throw "Invalid draw $draw"
            }
            $expected=if ($clog) { [Math]::Max(0,8-[int]$Matches.near) } else { 0 }
            if ([int]$Matches.added -ne $expected -or [int]$Matches.total -ne $expected+[int]$Matches.near) { throw "Invalid supply $draw" }
            $null=Get-ExpandedRecord '^OK production goal filter, stock preserved and only missing paper supplied$'
        } elseif (@($rows -cmatch '^DRAW ').Count) { throw 'Server-only records on guest.' }
        if (@($rows -cmatch '^(TIMER|HOLD|RESUME|COUNTDOWN|THIRD) ').Count) { throw 'Retired door task ran.' }
        foreach ($label in 'clean lobby and both Advanced reports','real actors and native restaurant',
            'production draw and native goal registry','same world and chosen goals','native book visible only to mouse',
            'stock doors earn no credit','same usable paper ids','bottle duration and labels',
            'final stock bottle credit, reserve unused and no final lock','raw NGO locks, toilet counters and no retired flags',
            'real native score rows and exact input count','cleared tasks and local session') {
            $null=Get-ExpandedRecord "^OK $([regex]::Escape($label))$"
        }
        $early=if ($round -eq 1) { 0 } else { 256 }
        $caption=if ($round -eq 1) { '去储藏室开微波炉 1/2' } else { '去厨房开微波炉 1/2' }
        $steps=[ordered]@{
            initial=@((1+$early),0,'关好炉门，让厨房和储藏室的微波炉同时运转','让两台微波炉同时运转 0/2')
            oven=@((1+$round+$early),0,$caption,$caption)
            bottle=@((4+$early),1,'瓶','瓶')
        }
        $extra=8
        if ($round -eq 1) {
            $bell=Get-ExpandedRecord '^BELL rings=10 points=2 stars=1$'
            $extra=10
            Compare-ExpandedRecord bell $bell
            if (@($rows -cmatch '^DROP ').Count) { throw 'Unexpected paper delivery.' }
        } else {
            $null=Get-ExpandedRecord '^OK all eight papers credited on the book$'
            $drops=@($rows -cmatch '^DROP ')
            if ($drops.Count -ne 8) { throw 'Expected eight distinct deliveries.' }
            for ($i=1;$i -le 8;$i++) {
                $side=if ($i -le 4) { 'M' } else { 'F' }
                $m=[Math]::Min(4,$i)
                $f=[Math]::Max(0,$i-4)
                $code=1+$m+5*$f
                $credit=if ($i -eq 8) {2} else {1}
                if ($drops[$i-1] -cne "DROP n=$i side=$side paper=$($paperIds[$i-1]) points=$credit stars=$(3-$credit) code=$code stock=0,0") {
                    throw "Wrong drop or credit $i"
                }
                if ($i -lt 8) {
                    $text=if ($i -ge 4) { "去女厕丢纸团 · 男 $m/4 女 $f/4" } else { "男 $m/4 女 $f/4" }
                    $steps["paper-$i"]=@((4+256*$code),1,$text,$text)
                }
            }
        }
        if (@($rows -cmatch '^BOOK ').Count -ne $steps.Count) { throw "Wrong book count for $role r=$round" }
        foreach ($step in $steps.Keys) {
            $code,$points,$long,$short=$steps[$step]
            $book=Get-ExpandedRecord "^BOOK step=$step progress=$code points=$points stars=$(3-$points) cards=.+ short=.+$"
            $cards,$todo=($book -split ' cards=',2)[1] -split ' short=',2
            if (!$cards.Contains($long) -or !$todo.Contains($short) -or $book.Contains('---MISSING---') -or
                $todo.Contains('???') -or [regex]::Matches($cards,'\?\?\?').Count -ne 2-$points -or
                [regex]::Matches($cards,'<s>').Count -ne $points -or $book -match '厨房门|两桌吹烛|吧台接酒|两边放水') {
                throw "Wrong task text at $role r=$round $step"
            }
            if ($round -eq 2 -and $step -in 'initial','oven','bottle' -and
                (!$cards.Contains('男 0/4 女 0/4') -or !$todo.Contains('男 0/4 女 0/4'))) { throw 'Missing initial toilet counters.' }
            Compare-ExpandedRecord $step $book
        }
        $awards=@($rows -cmatch '^AWARD ')
        $ids=1001,$middle,7
        if ($awards.Count -ne 3) { throw "Duplicate or missing score in $role r=$round" }
        for ($i=0;$i -lt 3;$i++) {
            if ($awards[$i] -cne "AWARD id=$($ids[$i]) left=$(2-$i) actor=$rat titleAndCredit=True") { throw "Bad award $($awards[$i])" }
        }
        $deadline=0
        if (@($rows -cmatch '^LOCK ').Count -ne 2) { throw 'Wrong number of task locks.' }
        foreach ($n in 1,2) {
            $lock=Get-ExpandedRecord "^LOCK n=$n "
            # frozenMs is the blocked interaction sample, bounded by its own three-second wait.
            if ($lock -cnotmatch "^LOCK n=$n until=(?<stamp>\d+) packed=(?<packed>\d+) frozenMs=(?<frozen>\d+) points=$n stars=$(3-$n)$" -or
                [int]$Matches.frozen -lt 1050 -or [int]$Matches.frozen -ge 3000) { throw "Bad lock $lock" }
            $deadline=Get-GoalDeadline $Matches.stamp $deadline
            $packed=[int]$Matches.packed
            $expectedPacked=if ($n -eq 1) { 4+$early } else { 4+25*$early }
            if ($packed -ne $expectedPacked) {
                throw 'Invalid frozen progress.'
            }
            Compare-ExpandedRecord "lock-$n" "$($Matches.stamp)/$packed"
            $null=Get-ExpandedRecord "^OK lock tied to native star $n$"
            $null=Get-ExpandedRecord "^OK same lock deadline and progress $n$"
            $null=Get-ExpandedRecord "^OK lock ends on server clock $n$"
        }
        Compare-ExpandedRecord stockBottle (Get-ExpandedRecord '^NATIVE bottle grade=-1 stockMs=10000 durationMs=10000 text=.+ bar=.+$')
        $wire=Get-ExpandedRecord '^WIRE '
        if ($role -eq 'host') {
            if ($wire -cne 'WIRE frames=0 locks=0 features=0 toilets= invalid=0') { throw 'Host should not receive guest frames.' }
        } else {
            $codes=if ($round -eq 1) { '' } else { '1,2,3,4,5,10,15,20,25' }
            if ($wire -cnotmatch "^WIRE frames=(?<f>\d+) locks=2 features=0 toilets=$codes invalid=0$" -or
                [int]$Matches.f -le 20) { throw 'Invalid guest wire evidence.' }
        }
        $inputs=if ($chef) { 0 } else { 7+$extra }
        if (@($rows -cmatch '^INPUT ').Count -ne $inputs) { throw "Wrong local input count in $role r=$round" }
        # VerifyWorld reports east/north/west, kitchen/storage, male/female, the bell and bottle.
        if (!$chef) {
            Test-GoalInput BigRotatingDoorInteractable $devices[0,1]
            $null=Get-ExpandedRecord '^AIM station=PushableBottle eye=\([^)]+\) key=Hold \S.* label=.+$'
            if ($round -eq 1) {
                Test-GoalInput MicrowaveTimerInteractable $devices[3,4]
                Test-GoalInput BellInteractable (@($devices[7]) * ($extra+1))
                Test-GoalInput PushableBottle (@($devices[8]) * 2)
            } else {
                Test-GoalInput MicrowaveTimerInteractable $devices[4,3]
                Test-GoalInput PickUpInteractable $paperIds
                Test-GoalInput PushableBottle (@($devices[8]) * 3)
            }
        }
        $null=Get-ExpandedRecord "^END result=RatsCompletedGoals rat=$rat goals=3 stars=0 awards=3 inputs=$inputs$"
        $null=Get-ExpandedRecord "^RETURN epoch=$epoch progress=0$"
    }
    $round=3
    $rows=@($events -cmatch "^$role r=3 " -creplace "^$role r=3 ",'')
    $null=Get-ExpandedRecord '^OK clean exit$'
    $null=Get-ExpandedRecord "^PASS checks=[1-9]\d* token=$Token$"
}
if ($Archive) { Write-Host "Replayed archived experimental logs for $Token. Excluded from $PluginVersion acceptance." }
elseif ($kick) { Write-Host "Verified Kick token=$Token, both chef owners, six rounds, valve and counter progress, rejected actions and counts." }
elseif ($relight) { Write-Host "Verified Relight token=$Token, both rat owners, long-table flames, held lighter, progress, alerts, locks and scores." }
elseif ($kitchen) { Write-Host "Verified Kitchen token=$Token, both rat owners and themes, flour sacks, duplicate cuts, both paper burns and cleanup." }
else { Write-Host "Verified Expanded39 token=$Token, two goal types, restroom exclusion, priority, eight paper IDs, four locks and six native scores." }
