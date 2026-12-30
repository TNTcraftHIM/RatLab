#Requires -Version 7.0
# Omit both parameters for synthetic logs, or replay real evidence in an isolated scratch folder.
[CmdletBinding(DefaultParameterSetName='Synthetic')]
param(
    [Parameter(ParameterSetName='Replay', Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Replay', Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/TrioPaths.ps1"
$checker = "$PSScriptRoot/Check-CargoEvidence.ps1"
$work = Resolve-TrioDestination "$PSScriptRoot/../../.artifacts/cargo45"
$dir = Join-Path $work ([guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $dir -Force
$version = Get-RatLabVersion
$roles = 'host','one','two'

function New-CargoLog([string]$Role, [bool]$Swap) {
    # Guest IDs are deliberately not tied to seat order. The host rat runs through the second door in both variants.
    $clients = @{ host=0; one=8; two=5 }
    $records = @(
        "boot token=$Token batch=True loopback=127.0.0.1:27841",
        'OK exact plugin set and version','OK v45 wire sizes',
        'channel=ratlab.advanced.v45 payload=405 frame=401 report=32 cast=40 action=5 aimed=8 tuning=72 sight=29',
        "plugins=$version maps=False MVID=$('a'*32),$('b'*32),$('c'*32),$('d'*32)",
        'profile stage=baseline saveHook=True isolated=True lookups=1/1 blocked=0','OK baseline native profile isolated',
        'voice stage=boot mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False',
        'OK Steam disabled','OK NGO loopback start','OK correct lobby role')
    foreach ($r in 1,2) {
        $chef = if ($r -eq 1) { 'host' } else { 'one' }
        $pilot = if ($Swap) { 'two' } elseif ($r -eq 1) { 'one' } else { 'host' }
        $partner = $roles.Where({ $_ -notin $chef,$pilot })[0]
        $epoch = 40 + $r
        $lead = $Role -eq $pilot
        $cook = $Role -eq $chef
        $job = if ($cook) { 'Chef' } elseif ($lead) { 'Packer' } else { 'None' }
        $body = @{ host=100*$r+3; one=100*$r+1; two=100*$r+2 }
        $records += "cargo r=$r epoch=$epoch local=$($clients[$Role]) job=$job actor=$($body[$Role]) " +
            "chef=$($body[$chef])/$($clients[$chef]) packer=$($body[$pilot])/$($clients[$pilot]) partner=$($body[$partner])/$($clients[$partner])"
        $records += "voice stage=cargo$r mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False"
        $kind = if ($Swap) { 'cheese' } elseif ($r -eq 1) { 'ring' } else { 'sign' }
        $food = "foodBy=$($body[$pilot]) foodOwner=$($clients[$pilot])"
        $item = "otherBy=$($body[$partner]) otherOwner=$($clients[$partner])"
        $empty = 'foodBy=- foodOwner=0 otherBy=- otherOwner=0'
        $traded = "foodBy=$($body[$partner]) foodOwner=$($clients[$partner]) otherBy=$($body[$pilot]) otherOwner=$($clients[$pilot])"
        $samples = @(
            @('empty',    $empty,                         0, '0.000000', 0, 1),
            @('ready',    "$food $item",                  0, '0.000000', 0, 1),
            @('active',   "$food $item",                  2, '69.718750',29,2),
            @('drop',     "$food otherBy=- otherOwner=0", 1, '69.718750',28,2),
            @('transfer', $traded,                        2, '69.718750',27,2),
            @('expired',  $traded,                        0, '0.000000', 23,2),
            @('clear',    $empty,                         0, '0.000000', 22,2)
        )
        foreach ($sample in $samples) {
            $stage,$owners,$bags,$until,$wait,$calls = $sample
            if (!$lead) { $wait = $calls = 0 }
            if (!$cook) { $bags = 0 }
            if ($lead -and $stage -in 'empty','active') {
                $records += "cargoF r=$r actor=$($body[$pilot]) count=$calls control=True"
            }
            if ($stage -in 'ready','active') {
                $records += "hud stage=pack-$stage lang=Chinese (Simplified) job=$job labels=0 cjk=0 overflow=0 text=[]"
            }
            $records += "cargo-pack stage=$stage r=$r epoch=$epoch food=414 other=499 kind=$kind $owners " +
                "bags=$bags visible=$(2 - $bags) until=$until wait=$wait.000 taunts=$calls"
            $records += "OK pack holders and controls $stage","OK pack deadline and cooldown $stage",
                "OK pack local models and original cargo $stage"
        }
        $runner = if ($r -eq 1) { $pilot } else { 'host' }
        $records += "cargoAim r=$r eye=(0,1,0) forward=(1,0,0) leaf=(2,1,-4) chef=-1.350 mouse=-0.550 owner=$($clients[$runner])"
        $records += "curtain r=$r phase=armed door=$r leaf=97 runner=$($body[$runner]) raised=78.35 gate=False"
        $records += @('OK turning back leaves the curtain raised') * 3
        $records += "curtain r=$r phase=down door=$($r + 2) leaf=97 runner=$($body[$runner]) until=74.12 gate=True"
        $actor,$before,$after,$steps = if ($cook) { 'chef','-0.432','0.580',20 }
            elseif ($Role -eq $runner) { 'mouse','0.123','-0.510',22 }
            else { 'observer','0.000','0.000',0 }
        $records += "curtain r=$r phase=contact actor=$actor depth=$before steps=$steps hit=True"
        $records += "curtain r=$r phase=open door=0 leaf=97 actor=$actor depth=$after steps=$steps gate=False"
        $frames = if ($Role -eq 'host') { 0 } else { 231 }
        $requests = [int]($r -eq 2 -and $Role -eq 'host')
        $records += 'OK cargo input and real server frames complete'
        $records += "cargoEnd r=$r epoch=$epoch frames=$frames taunts=$calls shifts=$([int]$cook) requests=$requests clear=True"
        $records += 'OK no cargo models or barrier after return'
        $records += "cargoLobby r=$r epoch=0 clear=True"
    }
    $records += 'OK no NGO bindings after disconnect','profile stage=exit saveHook=True isolated=True lookups=3/2 blocked=1',
        'OK exit native profile isolated'
    $records += "PASS checks=$(@($records -cmatch '^OK ').Count) cargo=2 voice=Disabled"
    $time = 0
    foreach ($line in $records) { "[Trio17] $Role t=$((++$time)).000 $line" }
}

function Invoke-CargoCheck {
    & $checker -Destination $dir -Token $Token | Out-Null
}
if ($PSCmdlet.ParameterSetName -eq 'Replay') {
    $source = Resolve-TrioDestination $Destination
    & $checker -Destination $source -Token $Token | Out-Null
    foreach ($file in 'trio.json',"$Token-permit","$Token-host.log","$Token-one.log","$Token-two.log") {
        Copy-Item -LiteralPath "$source/$file" -Destination $dir
    }
} else {
    $Token = 'trio17_' + [guid]::NewGuid().ToString('N')
    @{ scope='RatLab.LocalTrio'; scenario='Cargo'; pluginVersion=$version; package=(Get-RatLabReleaseName $version)
        sha256=('A'*64); guestChef=$false; maps=$false } | ConvertTo-Json | Set-Content -LiteralPath "$dir/trio.json" -Encoding utf8
    Set-Content -LiteralPath "$dir/$Token-permit" -Value 'plain' -Encoding ascii
    foreach ($swap in $true,$false) {
        foreach ($role in $roles) {
            New-CargoLog $role $swap | Set-Content -LiteralPath "$dir/$Token-$role.log" -Encoding utf8
        }
        Invoke-CargoCheck
    }
}

# Change one record at a time. Verify the rejection reason and restore the working copy, never the source logs.
$count = 0
function Test-CargoRejection([string]$Role, [string]$Pattern, [string]$Replacement, [string]$Reason) {
    $file = "$dir/$Token-$Role.log"
    $original = [IO.File]::ReadAllText($file)
    $changed = [regex]::new($Pattern).Replace($original, $Replacement, 1)
    if ($changed -ceq $original) { throw "No change for $Role $Pattern" }
    [IO.File]::WriteAllText($file, $changed)
    try {
        Invoke-CargoCheck
    } catch {
        if (!$_.Exception.Message.Contains($Reason)) { throw }
        $script:count++
        return
    } finally {
        [IO.File]::WriteAllText($file, $original)
    }
    throw "Accepted altered Cargo evidence for $Role $Pattern"
}
$pilot = if (Select-String -LiteralPath "$dir/$Token-one.log" -Pattern ' cargo r=1 .* job=Packer ' -Quiet) { 'one' } else { 'two' }
Test-CargoRejection host 'loopback=127\.0\.0\.1:27841' 'loopback=wrong' 'loopback boot'
Test-CargoRejection one 'advanced\.v45' 'advanced.v42' 'v45 wire layout'
Test-CargoRejection one 'advanced\.v45' 'advanced.v44' 'v45 wire layout'
Test-CargoRejection two ' payload=405 frame=401' ' payload=401 frame=397' 'v45 wire layout'
Test-CargoRejection host ' tuning=72 ' ' tuning=68 ' 'v45 wire layout'
Test-CargoRejection two ' payload=405 frame=401' ' payload=379 frame=375' 'v45 wire layout'
Test-CargoRejection host ' tuning=72 ' ' tuning=63 ' 'v45 wire layout'
Test-CargoRejection one 'plugins=\d+\.\d+\.\d+ ' 'plugins=0.0.0 ' 'four modules'
Test-CargoRejection one 'MVID=[a-f0-9]' 'MVID=Z' 'four modules'
Test-CargoRejection one 'MVID=[a-f0-9]{32}' ('MVID=' + ('e' * 32)) 'disagrees on module IDs'
Test-CargoRejection one ' voice stage=cargo2 mode=Disabled' ' voice stage=cargo2 mode=Open' 'silent round 2'
Test-CargoRejection two ' profile stage=exit saveHook=True' ' profile stage=exit saveHook=False' 'final isolation'
Test-CargoRejection host ' cargo r=1 ' ' cargo r=2 ' 'round 1 identity'
Test-CargoRejection host ' cargo r=1 epoch=\d+' ' cargo r=1 epoch=0' 'round 1 identity'
Test-CargoRejection one '( cargo r=2 .+?job=)Chef' '$1None' 'invalid epoch, job or seat'
Test-CargoRejection two '( cargo r=2 .+?local=)\d+' '${1}0' 'invalid epoch, job or seat'
Test-CargoRejection one '( cargo r=1 .+?chef=)\d+/' '${1}9999999/' 'disagrees on roster 1'
Test-CargoRejection two '( cargo r=1 epoch=)\d+' '${1}4294967296' 'invalid epoch, job or seat'
Test-CargoRejection two '( cargo r=1 .+?packer=)\d+/\d+ partner=\d+/\d+' '${1}888/5 partner=888/5' 'invalid epoch, job or seat'
Test-CargoRejection $pilot ' cargoF r=1 actor=\d+ count=1' ' cargoF r=1 actor=0 count=2' 'native F 1-empty'
Test-CargoRejection $pilot '( cargoF r=1 .+?count=2 control=)True' '$1False' 'native F 1-active'
Test-CargoRejection one 'cargo-pack stage=ready r=1' 'cargo-pack stage=active r=1' 'packing 1-ready'
Test-CargoRejection one '(cargo-pack stage=ready r=2 .+?food=)\d+' '${1}5999999' 'disagrees on items 2'
Test-CargoRejection host '(cargo-pack stage=drop r=1 .+?food=)(\d+) other=\d+' '$1$2 other=$2' 'reused an object ID'
Test-CargoRejection one '(cargo-pack stage=active r=1 epoch=)\d+' '${1}0' 'packing 1-active'
Test-CargoRejection one '(hud stage=pack-ready .*?overflow=)0' '${1}1' 'pack HUD 1-ready'
Test-CargoRejection two 'OK pack holders and controls drop' 'OK pack holders and controls active' 'pack holders and controls 1-drop'
Test-CargoRejection two 'OK pack local models and original cargo active' 'OK skipped models' 'pack local models and original cargo 1-active'
Test-CargoRejection host '(cargo-pack stage=active r=1 .+?bags=)2' '${1}0' 'wrong parcel visibility'
Test-CargoRejection two '(cargo-pack stage=active r=1 .+?bags=)0 visible=2' '${1}1 visible=1' 'wrong parcel visibility'
Test-CargoRejection host '(cargo-pack stage=drop r=1 .+?visible=)1' '${1}2' 'wrong parcel visibility'
Test-CargoRejection host '(cargo-pack stage=transfer r=1 .+?foodBy=)\d+' '$1-' 'wrong holders'
Test-CargoRejection two '(cargo-pack stage=drop r=1 .+?otherOwner=)0' '${1}8' 'wrong holders'
Test-CargoRejection one '(cargo-pack stage=active r=2 .+?otherBy=)\d+' '$1-' 'wrong holders'
Test-CargoRejection one '(cargo-pack stage=transfer r=1 .+?until=)\S+' '${1}99999.999999' 'packing expiry'
Test-CargoRejection host '(cargo-pack stage=expired r=2 .+?until=)\S+' '${1}1.0' 'packing lifetime'
Test-CargoRejection host '(cargo-pack stage=empty r=2 .+?until=)\S+' '${1}1.0' 'packing lifetime'
Test-CargoRejection $pilot '(cargo-pack stage=ready r=1 .+?wait=)\S+' '${1}30.000' 'cooldown or F count'
Test-CargoRejection $pilot '(cargo-pack stage=clear r=1 .+?wait=)\S+' '${1}0.000' 'cooldown or F count'
Test-CargoRejection one '(curtain r=2 phase=armed door=)2' '${1}1' 'armed door 2'
Test-CargoRejection one '(cargoAim r=2 .+?owner=)0' '${1}1' 'runner at door 2'
Test-CargoRejection host 'OK turning back leaves the curtain raised' 'OK skipped' 'threshold test 1'
Test-CargoRejection host '(curtain r=1 phase=down door=)3' '${1}4' 'closed door 1'
Test-CargoRejection two '(curtain r=2 phase=down .+?gate=)True' '$1False' 'closed door 2'
Test-CargoRejection two '(curtain r=2 phase=down .+?leaf=)\d+' '${1}5999999' 'closed door 2'
Test-CargoRejection one '(curtain r=1 phase=contact .+?hit=)True' '$1False' 'contact 1'
Test-CargoRejection one '(curtain r=1 phase=down .+?until=)\S+' '${1}0.001' 'disagrees on door 1'
Test-CargoRejection host '(curtain r=1 phase=contact actor=chef depth=)\S+' '${1}0.25' 'wrong chef movement'
Test-CargoRejection host '(curtain r=2 phase=contact actor=mouse depth=)\S+' '$1-0.45' 'wrong mouse movement'
Test-CargoRejection two '(curtain r=2 phase=contact actor=observer depth=)\S+' '${1}0.20' 'wrong observer movement'
Test-CargoRejection one '(curtain r=2 phase=open .+?depth=)\S+' '${1}0.05' 'wrong chef movement'
Test-CargoRejection host '(curtain r=2 phase=open .+?steps=)\d+' '${1}0' 'wrong mouse movement'
Test-CargoRejection host '(cargoEnd r=2 .+?requests=)1' '${1}0' 'round 2 counters'
Test-CargoRejection one '(cargoEnd r=2 .+?shifts=)1' '${1}0' 'round 2 counters'
Test-CargoRejection two '(cargoEnd r=1 .+?frames=)\d+' '${1}0' 'round 1 counters'
Test-CargoRejection one 'cargoLobby r=1 epoch=0 clear=True' 'cargoLobby r=1 epoch=0 clear=False' 'round 1 lobby cleanup'
Test-CargoRejection two 'OK no cargo models or barrier after return' 'OK cleanup skipped' 'model cleanup 1'
Test-CargoRejection two 'cargoLobby r=2 epoch=0' 'cargoLobby r=2 epoch=2' 'round 2 lobby cleanup'
Test-CargoRejection one 'PASS checks=\d+' 'PASS checks=0' 'completion'
Test-CargoRejection two 'PASS checks=' 'FAIL checks=' 'failed'
Invoke-CargoCheck
Write-Output "Cargo evidence regression passed. Rejected $count altered samples. Evidence in $dir"
