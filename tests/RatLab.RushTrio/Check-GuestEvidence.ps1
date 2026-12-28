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
    @(Get-ChildItem -LiteralPath $Destination -Filter "$Token*abort").Count) { throw 'Invalid or aborted guest run.' }
function Get-GuestLine([string]$pattern) {
    $found = @($lines -cmatch $pattern)
    if ($found.Count -ne 1) { throw "$role expected one match for $pattern, got $($found.Count)" }
    return $found[0]
}
function Get-GuestNumber([string]$value) {
    [double]::Parse($value.Replace(',','.'), [Globalization.CultureInfo]::InvariantCulture)
}
$seats = @{}
$identity = $null
$stamp = @{}
$direction = @{}
$balance = 0
foreach ($role in 'host','one','two') {
    $raw = Get-Content -LiteralPath "$Destination/$Token-$role.log" -Encoding utf8
    $errors = @($raw -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin|\[Trio17\].* FAIL | leaked pull | unexpected packet ')
    if ($errors.Count) { throw "$role unexpected errors $($errors | Select-Object -First 3)" }
    $lines = @($raw -cmatch "\[Trio17\] $role t=[0-9.,]+ ")
    $null = Get-GuestLine " boot token=$Token batch=True loopback=127\.0\.0\.1:27841$"
    $null = Get-GuestLine ' channel=ratlab\.advanced\.v24 payload=236 frame=232 report=32 cast=40 action=5 aimed=8 meal=21 intent=17$'
    $null = Get-GuestLine ' OK v24 meal 17 \+ epoch 4$'
    $null = Get-GuestLine ' OK v24 wire sizes$'
    $seat = Get-GuestLine ' match epoch='
    if ($seat -cnotmatch ' match epoch=(\d+) local=(\d+) job=(Chef|Strongman|None) actor=(\d+) identity=(.+)$') { throw 'Bad identity' }
    $epoch,$client,$job,$body,$fingerprint = $Matches[1],$Matches[2],$Matches[3],$Matches[4],$Matches[5]
    if (!$identity) {
        $identity = $fingerprint
        if ($identity -cnotmatch '^([1-9]\d*)\|(\d+)/([1-9]\d*)\|(\d+)/(\d+)\|(\d+)/(\d+)\|\d+\|([a-f0-9]{32}(?:,[a-f0-9]{32}){3})$') { throw 'Unexpected guest layout' }
        $chefId,$strongId,$strongClient,$ordinaryId = $Matches[3],$Matches[4],$Matches[5],$Matches[6]
        $modules = $Matches[8]
    }
    $isHost = $role -ceq 'host'
    $cook = $job -ceq 'Chef'
    $strong = $job -ceq 'Strongman'
    $ordinary = $job -ceq 'None'
    $seats.Add($job, "$body/$client")
    if ($identity -cne $fingerprint -or $identity.Split('|')[0] -cne $epoch -or $isHost -ne ($client -ceq '0') -or
        $cook -ne ($client -ceq $chefId)) { throw "$role mismatched chef, session or modules" }
    $null = Get-GuestLine " plugins=$versionPattern maps=False MVID=$modules$"
    foreach ($stage in 'initial','final') {
        $null = Get-GuestLine " voice stage=$stage mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False$"
    }
    foreach ($stage in 'baseline','exit') {
        $null = Get-GuestLine " profile stage=$stage saveHook=True isolated=True lookups=[1-9]\d*/[1-9]\d* "
    }
    foreach ($test in 'v24 Hunter Strongman versus setup','same epoch bodies owners layout and modules',
        'partial meal grants no energy','one native meal grants private power','non-host chef and two real rats',
        'guest signed displacement 1','guest signed displacement 3','replacement and ordinary taunt cause no motion or extra debit',
        'guest route clean and ownership unchanged','lobby retires match','no NGO bindings after disconnect') {
        $null = Get-GuestLine " OK $test$"
    }
    $outbound = [int]$isHost * 3
    $inbound = [int]$cook * 3
    $aims = [int]($isHost -and $strongClient -ne '0') * 3
    $frames = if ($isHost) { '0' } else { '[1-9]\d*' }
    $null = Get-GuestLine ' prices charge=35 pull=5 cooldown=5$'
    $null = Get-GuestLine ' tugSettings required=20 budget=13$'
    if ($strong) {
        $null = Get-GuestLine ' pullMeter stage=guest-1 progress=1/20 energy=95 held=True shown=True$'
        $null = Get-GuestLine ' pullMeter stage=guest-3 progress=1/20 energy=85 held=True shown=True$'
    }
    if (@($lines -cmatch ' pullMeter ').Count -ne 2 * [int]$strong) { throw "$role unexpected pull meter" }
    if ($isHost) { $null = Get-GuestLine " chefReady bytes=5 sender=$chefId action=4 epoch=$epoch count=1$" }
    if (@($lines -cmatch ' chefReady ').Count -ne [int]$isHost) { throw "$role unexpected chef readiness count" }
    $null = Get-GuestLine ' huntSettings seconds=20 speed=25 pressure=15$'
    $null = Get-GuestLine " meal id=\d+ score=0->1 amount=100 energy=$([int]$strong * 100) before=0$"
    $null = Get-GuestLine " PASS checks=[1-9]\d* epoch=$epoch frames=$frames aimed=$aims charges=0 tosses=0 pulls=$outbound/$inbound/0 voice=Disabled$"
    $null = Get-GuestLine " guestRoute issued=$outbound wire=$inbound played=$inbound delayed=$([int]$cook) resumed=$([int]$cook) aimed=$aims native=$([int]$strong * 3) ordinary=$([int]$ordinary) energy=$([int]$strong * 85) leaks=0$"
    if (@($lines -cmatch ' guestEmit ').Count -ne $outbound -or @($lines -cmatch ' guestWire ').Count -ne $inbound -or
        @($lines -cmatch ' guestPlay ').Count -ne $inbound -or @($lines -cmatch ' aim bytes=8 ').Count -ne $aims -or
        @($lines -cmatch ' nativeF ').Count -ne (3 * [int]$strong) -or @($lines -cmatch ' ordinaryF ').Count -ne [int]$ordinary -or
        @($lines -cmatch ' rush bytes=').Count) { throw "$role unexpected delivery, input or charge" }
    if ($ordinary) { $null = Get-GuestLine " ordinaryF actor=$ordinaryId count=1 input=True held=True$" }
    foreach ($i in 1..3) {
        if ($strong) { $null = Get-GuestLine " nativeF actor=$strongId count=$i eye=[0-9.,]+ input=True control=True$" }
        if ($aims) { $null = Get-GuestLine " aim bytes=8 sender=$strongClient count=$i " }
        if ($isHost) {
            $event = Get-GuestLine " guestEmit count=$i recipient=$chefId actor=$strongId "
            if ($event -cnotmatch ' x=(-?1) y=0 z=0 start=([0-9.,]+) held=True$') { throw 'Bad effect vector' }
            $direction[$i] = [int]$Matches[1]
            $balance += $direction[$i]
            if ([math]::Abs($balance) -gt 2) { throw "Direction balance exceeded at $i" }
            $stamp[$i] = $Matches[2]
            if ($i -gt 1 -and ((Get-GuestNumber $stamp[$i]) - (Get-GuestNumber $stamp[$i-1])) -lt .19999999) { throw 'Pull cadence changed' }
        }
        if ($cook) {
            $wireTime = [regex]::Escape($stamp[$i])
            $null = Get-GuestLine " guestWire bytes=40 kind=13 phase=4 count=$i sender=0 recipient=$chefId actor=$strongId x=$($direction[$i]) y=0 z=0 start=$wireTime held=True$"
            $null = Get-GuestLine " guestPlay count=$i local=$chefId start=$wireTime$"
        }
        if ($i -eq 2) { continue }
        $pulse = Get-GuestLine " guestPulse count=$i .* energy=$([int]$strong * (100-5*$i)) wait=0[.,]000 held=True "
        if ($pulse -cnotmatch ' side=(-?[0-9.,]+) y=(-?[0-9.,]+) forward=(-?[0-9.,]+) .* retained=([0-9.,]+)$' -or
            (Get-GuestNumber $Matches[1]) * $direction[$i] -lt .34 -or (Get-GuestNumber $Matches[1]) * $direction[$i] -gt .41 -or
            [math]::Abs((Get-GuestNumber $Matches[2])) -gt .005 -or [math]::Abs((Get-GuestNumber $Matches[3])) -gt .065 -or
            [math]::Abs((Get-GuestNumber $Matches[4]) - 10 * [int]$cook) -gt .5) { throw "$role wrong pulse direction or travel" }
    }
    $quiet = Get-GuestLine " guestQuiet .* energy=$([int]$strong * 90) held=True delayed=$([int]$cook) resumed=$([int]$cook)$"
    if ($quiet -cnotmatch ' drift=([0-9.,]+) heading=([0-9.,]+) ' -or
        (Get-GuestNumber $Matches[1]) -gt .012 -or (Get-GuestNumber $Matches[2]) -gt .45) { throw "$role wrong passenger was disturbed" }
    if ($cook) {
        & "$PSScriptRoot/Check-PullMotion.ps1" -Lines $lines -Sign $direction[1]
        foreach ($test in 'guest native pickup','guest first person camera and physical steps','pending effect was valid while held',
            'chef can change passengers','changed hands during packet lifetime','fresh wrong-passenger cast ignored','strongman available again') {
            $null = Get-GuestLine " OK $test$"
        }
        $swap = Get-GuestLine " guestSwap messageActor=$strongId heldActor=$ordinaryId age=.* first=$([regex]::Escape($stamp[1])) delayed=$([regex]::Escape($stamp[2]))$"
        if ($swap -cnotmatch ' age=(-?[0-9.,]+) ' -or (Get-GuestNumber $Matches[1]) -lt -.25 -or
            (Get-GuestNumber $Matches[1]) -ge .4) { throw 'Cannot attribute rejection to a passenger mismatch outside the freshness window' }
        $trace = Get-GuestLine ' guestMotion body='
        if ($trace -cnotmatch ' body=([0-9.,]+) head=([0-9.,]+) camera=([0-9.,]+) peak=([0-9.,]+) vertical=([0-9.,]+) pitch=([0-9.,]+) steps=(\d+)$' -or
            [math]::Abs((Get-GuestNumber $Matches[1]) - 10) -gt .35 -or [math]::Abs((Get-GuestNumber $Matches[2]) - 10) -gt .5 -or
            [math]::Abs((Get-GuestNumber $Matches[3]) - 10) -gt .5 -or
            (Get-GuestNumber $Matches[4]) -lt .036 -or (Get-GuestNumber $Matches[4]) -gt .055 -or
            (Get-GuestNumber $Matches[5]) -gt .005 -or (Get-GuestNumber $Matches[6]) -gt .2 -or
            [int]$Matches[7] -lt 7) { throw 'Bad guest movement sample' }
    }
    $lines | Where-Object { $_ -cmatch ' (prices charge=|guestEmit |guestWire |guestPulse |guestMotion |impulse sample=|correction input=|guestQuiet |guestSwap |guestRoute |PASS checks=)' }
}
$parts = $identity.Split('|')
if ($parts[1] -cne $seats.Chef -or $parts[2] -cne $seats.Strongman -or $parts[3] -cne $seats.None -or
    @($seats.Values | ForEach-Object { $_.Split('/')[0] } | Sort-Object -Unique).Count -ne 3 -or
    @($seats.Values | ForEach-Object { $_.Split('/')[1] } | Sort-Object -Unique).Count -ne 3) { throw 'Bad seat mapping' }
Write-Host "Verified guest chef $Token SHA256=$($meta.sha256)"
