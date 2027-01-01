#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/../RatLab.LocalTrio/TrioPaths.ps1"
$version = Get-RatLabVersion
$versionPattern = [regex]::Escape($version)
$meta=Get-Content -LiteralPath "$Destination/trio.json" -Raw | ConvertFrom-Json
if ($meta.scope -cne 'RatLab.RoomTrio' -or $meta.pluginVersion -cne $version -or
    $meta.package -cne (Get-RatLabReleaseName $version) -or $meta.maps -ne $true -or
    $meta.sha256 -notmatch '^[a-fA-F0-9]{64}$' -or (Get-Content -LiteralPath "$Destination/$Token-permit" -Raw).Trim() -cne 'room-cage' -or
    @(Get-ChildItem -LiteralPath $Destination -Filter "$Token*abort").Count) {throw 'Invalid or aborted room trio'}
function Get-RoomRecord([string]$Pattern) {
    $hits=@($lines -cmatch $Pattern)
    if($hits.Count -ne 1){throw "$role expected exactly one $Pattern, found $($hits.Count)"}
    return $hits[0]
}
function Read-RoomNumber([string]$Value) {
    return [double]::Parse($Value.Replace(',','.'),[Globalization.CultureInfo]::InvariantCulture)
}
$seats=@{}
$identity=$null
foreach($role in 'host','one','two'){
    if(Test-Path -LiteralPath "$Destination/$role/.trio-no-profile"){throw "$role profile not isolated"}
    $raw=Get-Content -LiteralPath "$Destination/$Token-$role.log" -Encoding utf8
    $errors=@($raw -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin|\[Trio17\].* FAIL | bad packet | valid=False|\[RatLab\.Rooms\].*(?:abort|fail|fallback)')
    if($errors.Count){throw "$role errors $($errors | Select-Object -First 3)"}
    $lines=@($raw -cmatch "\[Trio17\] $role t=[0-9.,]+ ")
    $null=Get-RoomRecord " boot token=$Token batch=True loopback=127\.0\.0\.1:27841$"
    $null=Get-RoomRecord " roomChannel=ratlab\.rooms\.7\.$versionPattern bytes=6$"
    $row=Get-RoomRecord ' identity local='
    if($row -cnotmatch ' identity local=(\d+) seat=(chef|prisoner|helper) actor=(\d+) value=(.+)$'){throw 'invalid identity'}
    $client,$seat,$body,$stamp=$Matches[1],$Matches[2],$Matches[3],$Matches[4]
    $seats.Add($seat,"$body/$client")
    if (!$identity) {
        $identity=$stamp
        $parts=$identity.Split('|')
        if($parts.Count -ne 9 -or $parts[0] -cnotmatch '^(\d+)/([01])$'){throw 'invalid world identity'}
        $seed=[int]$Matches[1]
        $spot=[int]$Matches[2]
        if ($seed -ge 999984 -or ($seed%6) -ne 3 -or [math]::Floor($seed/6)%2 -ne $spot -or [math]::Floor($seed/12)%2 -ne 0){throw 'invalid D seed'}
        $chefBody,$hostId=$parts[1].Split('/')
        $ratBody,$ratId=$parts[2].Split('/')
        $helperBody,$helperId=$parts[3].Split('/')
        $cage=$parts[4].Split('/')[0]
        $modules=$parts[8]
        if($hostId -cne '0' -or [int]$ratId -le 0 -or [int]$helperId -le [int]$ratId -or
            $parts[4] -cnotmatch '^\d+/45000,1000,56000$' -or $parts[5] -cnotmatch '^\d+/[0-9,]+$' -or
            $parts[6] -cnotmatch '^\d+/[0-9,]+$' -or $parts[7] -cnotin 'RingBell,TriggerAlarm','TriggerAlarm,RingBell' -or
            $modules -cnotmatch '^[a-f0-9]{32}(,[a-f0-9]{32}){5}$' -or
            @($chefBody,$ratBody,$helperBody | Sort-Object -Unique).Count -ne 3){throw 'bad actors, cage, goals or module set'}
    }
    $chef=$seat -ceq 'chef'
    if($identity -cne $stamp -or $chef -ne ($role -ceq 'host')){throw "$role inconsistent world"}
    $null=Get-RoomRecord " plugins=$versionPattern maps=True MVID=$modules$"
    $configs=@($lines -cmatch ' config mode=')
    $firstConfig=if($chef){'mode=3 layout=4'}else{'mode=0 layout=0'}
    if($configs.Count -ne 2 -or $configs[0] -cnotmatch " config $firstConfig advanced=False$" -or
        $configs[1] -cnotmatch ' config mode=0 layout=0 advanced=False$'){throw "$role unexpected room setting or cleanup"}
    $wire=if($chef){4}else{2}
    $built=if($chef){3}else{1}
    if (@($lines -cmatch ' wire index=').Count -ne $wire) {throw "$role extra or missing packets"}
    if($chef){
        $null=Get-RoomRecord ' OK offered original-room remix$'
        foreach($id in $ratId,$helperId){
            foreach($kind in 2,4){
                $indexes=if($kind -eq 2){'[12]'}else{'[34]'}
                $null=Get-RoomRecord " wire index=$indexes sender=$id kind=$kind mode=3 bytes=6 seed=$seed valid=True$"
            }
        }
    } else {
        $null=Get-RoomRecord " wire index=1 sender=0 kind=1 mode=3 bytes=6 seed=$seed valid=True$"
        $null=Get-RoomRecord " wire index=2 sender=0 kind=3 mode=3 bytes=6 seed=$seed valid=True$"
    }
    $null=Get-RoomRecord " live seed=$seed layout=3 slot=$spot theme=Regular built=$built mask=False count=$wire$"
    foreach($step in 'boot','initial','final') {
        $null=Get-RoomRecord " voice stage=$step mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False$"
    }
    foreach($step in 'baseline','exit') {
        $null=Get-RoomRecord " profile stage=$step saveHook=True isolated=True lookups=[1-9]\d*/[1-9]\d* "
    }
    $placements=if($chef){2}elseif($seat -eq 'helper'){3}else{1}
    if(@($lines -cmatch ' stageBody owner=').Count -ne $placements -or
        @($lines -cmatch " stageBody owner=$client ").Count -ne $placements){throw "$role unexpected test placement"}
    $null=Get-RoomRecord " OK Advanced channel ratlab\.advanced\.$versionPattern idle$"
    $null=Get-RoomRecord " $([regex]::Escape($RatLabLayout))$"
    foreach($test in 'Steam disabled','eleven rat roles and eight chef styles available',
        'FillRoles defaults on and follows the scenario preset',
        'TaskKick defaults on and only the host opts out','task kick wire contract',
        'cage timing is inactive without roles',
        'manual rooms 16 and 17 use codes 25 and 26',
        'all 8 manual maps keep their selection order','all manual layouts support 2 to 16 players',
        'manual rooms 18 and 20 to 23 use codes 27 and 29 to 32 and layouts 17 22 23 16 24',
        'furniture codes 17 to 24 keep layouts 1 2 3 4 8 9 11 12 under room 7',
        'room 7 draws all eight layouts and skips the previous furniture code',
        'random rooms stay in 1 to 5 and random overhaul draws all eight maps without repeating',
        'eleven rat roles enabled by default','eight chef styles enabled by default','Tarot and Gambler enabled by default',
        'Wisp enabled by default',
        'correct lobby role','all clients built before release','layout D matches the server seed',
        'real room geometry, bell, alarm and closed east cage','original cards and untouched two-star draw','three native bodies at remix spawns',
        'identical seed, bodies, stations, cards and modules','one real caging','one native rescue and both free',
        'no role, map or task change','lobby releases map and restores stars','no NGO bindings after disconnect','exit native profile isolated'){
        $null=Get-RoomRecord " OK $test$"
    }
    foreach ($leg in 'approach','carry','helper','exit'){
        $owner=if ($leg -eq 'carry'){$chef}elseif($leg -eq 'helper'){$seat -eq 'helper'}else{$seat -eq 'prisoner'}
        $carry=$leg -eq 'carry'
        $walk=Get-RoomRecord " walk id=$leg owner=$owner .* carried=$carry$"
        if($walk -cnotmatch ' seen=(\d+) delta=([0-9.,]+) gap=([0-9.,]+) peak=([0-9.,]+) ticks=(\d+) fixed=([0-9.,]+) ' -or
            (Read-RoomNumber $Matches[2]) -le .31 -or (Read-RoomNumber $Matches[3]) -gt .19 -or
            (Read-RoomNumber $Matches[4]) -ge 1.60 -or
            ($owner -and ([int]$Matches[5] -lt 5 -or (Read-RoomNumber $Matches[6]) -le 0 -or (Read-RoomNumber $Matches[6]) -gt .18)) -or
            (!$owner -and ([int]$Matches[5] -ne 0 -or (Read-RoomNumber $Matches[6]) -ne 0))){throw "$role invalid walk $leg"}
    }
    $uses=@(if($chef){'grab','cage'}elseif($seat -eq 'helper'){'rescue'})
    if(@($lines -cmatch ' use action=').Count -ne $uses.Count){throw "$role wrong number of inputs"}
    foreach ($use in $uses) {
        $objectId=if($use -eq 'grab'){$ratBody}else{$cage}
        $null=Get-RoomRecord " use action=$use player=$client object=$objectId candidate=True viaPlayer=True stable=2$"
    }
    $null=Get-RoomRecord " grip chef=$chefBody prisoner=$ratBody released=False dropAllowed=True$"
    $null=Get-RoomRecord " caged id=$cage caught=1 trapped=1 freed=0 open=False stars=2$"
    $timer=Get-RoomRecord " timer helper=$helperId fill="
    if ($timer -cnotmatch ' fill=([0-9.,]+) seconds=([0-9.,]+)$' -or
        (Read-RoomNumber $Matches[1]) -le 0 -or (Read-RoomNumber $Matches[1]) -ge 1 -or (Read-RoomNumber $Matches[2]) -le 0){throw 'missing native rescue timer'}
    $null=Get-RoomRecord " opened helper=$helperId caught=1 trapped=1 freed=1 open=True$"
    $null=Get-RoomRecord ' rescued caught=1 trapped=1 freed=1 bothFree=True open=False stars=2$'
    $null=Get-RoomRecord ' cleanup sync=False root=False anchors=False active=False mask=False stars=4$'
    $null=Get-RoomRecord " PASS checks=[1-9]\d* seed=$seed wire=$wire voice=Disabled$"
    $order=@($lines -cmatch ' (grip chef=|caged id=|timer helper=|opened helper=|walk id=exit |rescued caught=|cleanup sync=|OK no NGO bindings after disconnect|profile stage=exit |PASS checks=)')
    if ($order.Count -ne 10 -or $order[0] -cnotmatch ' grip chef=' -or $order[1] -cnotmatch ' caged id=' -or
        $order[2] -cnotmatch ' timer helper=' -or $order[3] -cnotmatch ' opened helper=' -or $order[4] -cnotmatch ' walk id=exit ' -or
        $order[5] -cnotmatch ' rescued caught=' -or $order[6] -cnotmatch ' cleanup sync=' -or
        $order[7] -cnotmatch ' OK no NGO bindings after disconnect' -or $order[8] -cnotmatch ' profile stage=exit '){
        throw "$role capture, rescue or teardown out of order"
    }
    $lines | Where-Object {$_ -cmatch ' (wire index=|live seed=|identity local=|walk id=|use action=|grip chef=|caged id=|timer helper=|opened helper=|rescued caught=|cleanup sync=|PASS checks=)'}
}
if ($parts[1] -cne $seats.chef -or $parts[2] -cne $seats.prisoner -or $parts[3] -cne $seats.helper){throw 'seat mapping changed'}
Write-Host "Verified three peers in original-room remix $Token SHA256=$($meta.sha256)"
