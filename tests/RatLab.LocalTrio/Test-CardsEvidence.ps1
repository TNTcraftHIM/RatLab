#Requires -Version 7.0
# Without arguments, exercise the eight card effects and both chefs. With a token, mutate copies of the three real logs.
[CmdletBinding(DefaultParameterSetName='Synthetic')]
param(
    [Parameter(ParameterSetName='Replay', Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Replay', Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/TrioPaths.ps1"
$checker = "$PSScriptRoot/Check-CardsEvidence.ps1"
$work = Resolve-TrioDestination "$PSScriptRoot/../../.artifacts/evidence47/cards"
$dir = Join-Path $work ([guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $dir -Force
$version = Get-RatLabVersion
$roles = 'host','one','two'

function New-CardsLog([string]$Role, [int]$Case) {
    $clients = @{ host=0; one=8; two=5 }
    $lines = @(
        "boot token=$Token batch=True loopback=127.0.0.1:27841",
        'OK exact plugin set and version','OK v47 wire sizes',
        'channel=ratlab.advanced.v47 payload=383 frame=379 report=32 cast=40 action=5 aimed=8 tuning=67 sight=29',
        "plugins=$version maps=False MVID=$('a'*32),$('b'*32),$('c'*32),$('d'*32)",
        'profile stage=baseline saveHook=True isolated=True lookups=1/1 blocked=0','OK baseline native profile isolated',
        'voice stage=boot mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False',
        'OK Steam disabled','OK NGO loopback start','OK correct lobby role')
    # Caster starts at 1/8 and the better-fed partner at 7/8. Both wheel directions must clamp appropriately.
    $effects = @('0.125000 1.000000','0.125000 0.000000','0.375000 1.000000','0.000000 0.625000',
        '0.125000 0.875000','0.125000 0.875000','0.125000 0.875000','0.500000 0.500000')
    foreach ($r in 1,2) {
        $chef = if ($r -eq 1) { 'host' } else { 'one' }
        $caster = if ($Case % 2) { 'two' } elseif ($r -eq 1) { 'one' } else { 'host' }
        $partner = $roles.Where({ $_ -notin $chef,$caster })[0]
        $epoch = 80 + $r
        $pilot = $Role -eq $caster
        $cook = $Role -eq $chef
        $job = if ($cook) { 'Chef' } elseif ($pilot) { 'Tarot' } else { 'None' }
        $body = @{ host=100*$r+3; one=100*$r+1; two=100*$r+2 }
        $local = $body[$Role]
        $lines += 'OK assigned a real Gambler, Tarot and ordinary partner'
        $lines += "cards r=$r epoch=$epoch local=$($clients[$Role]) job=$job actor=$local " +
            "chef=$($body[$chef])/$($clients[$chef]) tarot=$($body[$caster])/$($clients[$caster]) partner=$($body[$partner])/$($clients[$partner])"
        $lines += "voice stage=cards$r mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False"
        $lines += 'OK three peers agree on assignments and builds','OK new Cards preset keeps empty cage movement enabled'
        $lines += "tarot meal r=$r caster=0.13000 target=0.88000"
        if ($pilot) {
            $lines += "tarot eye r=$r selected=$($body[$partner]) expected=$($body[$partner])",'OK tarot original eye selected partner'
        }
        $lines += 'OK tarot pair in reach and empty caster'
        $card = if ($r -eq 1) { $Case } else { 8 }
        $mode = if ($r -eq 1) { 'natural' } else { 'lovers' }
        $beforeA,$beforeB = '0.125000','0.875000'
        $afterA,$afterB = $effects[$card-1].Split(' ')
        if ($r -eq 2) {
            $beforeA,$beforeB = '0.843750','0.968750'
            $afterA = $afterB = '0.906250'
        }
        foreach ($stage in 'setup','draw','retry','expired') {
            $drawn = $stage -ne 'setup'
            $calls = $wait = 0
            if ($pilot -and $drawn) {
                $calls = if ($stage -eq 'draw') {1} else {2}
                $wait = @{ draw=29; retry=28; expired=25 }[$stage]
                if ($stage -ne 'expired') { $lines += "cardsF r=$r actor=$local count=$calls control=True" }
            }
            if ($Role -eq 'host' -and $stage -eq 'draw') {
                $lines += "cards-effect r=$r epoch=$epoch casterBefore=$beforeA targetBefore=$beforeB casterAfter=$afterA targetAfter=$afterB draw=$mode"
            }
            $seen = $result = $reveal = $face = 0
            $until = '0.000000'
            if (!$cook -and $drawn) {
                $seen = 1
                $result = $card
                # The Fool pretends to be the Tower. Neither the food nor the alarm should change.
                $reveal = if ($card -eq 7) {5} else {$card}
                $until = '68.123456'
                if ($stage -ne 'expired') { $face = $card }
            }
            $full = !$cook -and $stage -in 'draw','retry'
            $mate = $delta = $shown = 0
            if (!$cook -and $drawn -and $card -eq 8) {
                $mate = $body[$caster]
                $delta = if ($r -eq 1) { -38 } else { -6 }
                if ($full) { $shown = if ($pilot) { -$delta } else { $delta } }
            }
            if ($full) {
                $captions = '','太阳','月亮','命运之轮 · 正位','命运之轮 · 逆位','高塔','审判','愚者','恋人'
                $text = '','饱食度回满','饱食度清零','鼠队饱食度 +25%','鼠队饱食度 −25%',
                    '暴露位置，手里的东西掉落','唤醒所有昏迷的鼠','空牌，没有效果'
                $who = if ($pilot) { "替${partner}抽的牌" } else { "${caster}替你抽的牌" }
                if ($card -eq 8) {
                    $name = if ($pilot) { $partner } else { $caster }
                    $sign = if ($pilot) { '+' } else { '−' }
                    $text += "与${name}平分 · 你的饱食度 $sign$([Math]::Abs($shown))%"
                }
                $lines += "tarot canvas r=$r target=$who title=$($captions[$card]) effect=$($text[$card]) vertices=32 culled=False legible=True"
            }
            $held = [int](!$drawn -or $card -ne 5)
            $owner = if ($held) { $clients[$partner] } else { 0 }
            $alerts = [int]($cook -and !$held)
            $lines += "cards-tarot stage=$stage r=$r epoch=$epoch food=404 held=$held owner=$owner seen=$seen " +
                "card=$result reveal=$reveal until=$until face=$face alerts=$alerts wait=$wait.000 taunts=$calls " +
                "partner=$mate delta=$delta shown=$shown full=$full"
            $lines += "OK tarot original custody and alarm $stage","OK tarot one real draw and mouse recipients $stage",
                "OK tarot original deadline and cooldown $stage","OK tarot actual mouse card window $stage"
        }

        $victim = if (($Case + $r) % 2) { $caster } else { $partner }
        $target = $body[$victim]
        $drop,$keep = if ($victim -eq $caster) { 601,602 } else { 602,601 }
        $secret = $Role -eq $victim
        $side = if ($secret) { 'Rat' } elseif ($cook) { 'Chef' } else { 'Observer' }
        $playing = $secret -or $cook
        $answer = 1 + ($Case - 1) % 3
        $pending = if ($secret) { $answer } else { 0 }
        $turn = [int]$playing
        $wire = [int]($playing -and $Role -ne 'host')
        $end = if ($playing) { '75.625' } else { '0' }
        $lines += 'OK both meals settled in the original grips',"bowls r=$r stage=ready first=601 second=602 held=2"
        $lines += 'OK both endpoints and witness saw the same native drop','OK only the drawn rat sees the secret before the guess'
        $lines += "bowls r=$r stage=blind side=$side actor=$local target=$target turn=$turn until=$end bowl=$pending " +
            "choice=0 notices=$turn wire=$wire locked=$playing secret=$secret dropped=$drop kept=$keep"
        $choice = if ($r -eq 1) { @(2,3,1)[$answer-1] } else { $answer }
        if ($cook) {
            $key = if ($r -eq 1) { @('Digit2','Digit3','Digit1')[$answer-1] } else { @('A','S','D')[$answer-1] }
            $lines += "OK blind chef uses only the selected rat's observed hand"
            $lines += "bowls r=$r stage=pick target=$target turn=1 key=$key choice=$choice"
        }
        $held = if ($r -eq 1) { '-' } else { $target }
        $outcome = if (!$playing) { 'None' } elseif ($r -eq 1) { 'Miss' } else { 'Hit' }
        $until = if ($playing) { '72.500' } else { '0' }
        $lines += 'OK choice resolved once without moving a free body'
        $lines += "bowls r=$r stage=result side=$side actor=$local target=$target turn=$turn until=$until bowl=$($answer*$turn) " +
            "choice=$($choice*$turn) result=$outcome notices=$(2*$turn) wire=$(2*$wire) held=$held free=True"
        $lines += "OK original body back under its owner's control","bowls r=$r stage=return target=$target moved=True released=True clear=True"
        $frames = if ($Role -eq 'host') { 0 } else { 244 }
        $hostInput = [int]($r -eq 2 -and $Role -eq 'host')
        $request = [int]($Role -eq 'host' -and !$pilot)
        $message = [int]($Role -ne 'host' -and !$cook)
        $lines += 'OK no late tarot events or views','OK cards messages and private renderers complete'
        $lines += "cardsEnd r=$r epoch=$epoch frames=$frames taunts=$calls shifts=$([int]$cook) requests=$hostInput " +
            "choices=$hostInput tarotIn=$request tarotOut=$message clear=True"
        if ($Role -eq 'host' -and $r -eq 2 -and $Case % 2 -eq 0) {
            foreach ($rat in $caster,$partner) {
                $lines += "retired sight epoch=$epoch sender=$($clients[$chef]) chef=$($body[$chef]) rat=$($body[$rat]) valid=True"
            }
        }
        $lines += 'OK lobby retires match','OK private card views retired in lobby',
            'OK trailing packets match retired round',"cardsLobby r=$r epoch=0 clear=True"
    }
    $lines += 'OK no NGO bindings after disconnect','profile stage=exit saveHook=True isolated=True lookups=3/2 blocked=1',
        'OK exit native profile isolated'
    $lines += "PASS checks=$(@($lines -cmatch '^OK ').Count) cards=2 voice=Disabled"
    $time = 0
    foreach ($line in $lines) { "[Trio17] $Role t=$((++$time)).000 $line" }
}

function Invoke-CardsCheck {
    & $checker -Destination $dir -Token $Token | Out-Null
}

$count = 0
function Test-CardsRejection([string]$Role, [string]$Pattern, [string]$Replacement, [string]$Reason) {
    $file = "$dir/$Token-$Role.log"
    $original = [IO.File]::ReadAllText($file)
    $changed = [regex]::new($Pattern).Replace($original,$Replacement,1)
    if ($changed -ceq $original) { throw "No change for $Role $Pattern" }
    [IO.File]::WriteAllText($file,$changed)
    try {
        Invoke-CardsCheck
    } catch {
        if (!$_.Exception.Message.Contains($Reason)) { throw }
        $script:count++
        return
    } finally {
        [IO.File]::WriteAllText($file,$original)
    }
    throw "Accepted altered Cards evidence for $Role $Pattern"
}

if ($PSCmdlet.ParameterSetName -eq 'Replay') {
    $source = Resolve-TrioDestination $Destination
    & $checker -Destination $source -Token $Token | Out-Null
    foreach ($file in 'trio.json',"$Token-permit","$Token-host.log","$Token-one.log","$Token-two.log") {
        Copy-Item -LiteralPath "$source/$file" -Destination $dir
    }
} else {
    $Token = 'trio17_' + [guid]::NewGuid().ToString('N')
    @{ scope='RatLab.LocalTrio'; scenario='Cards'; pluginVersion=$version; package=(Get-RatLabReleaseName $version)
        sha256=('A'*64); guestChef=$false; maps=$false } | ConvertTo-Json | Set-Content -LiteralPath "$dir/trio.json" -Encoding utf8
    Set-Content -LiteralPath "$dir/$Token-permit" -Value 'plain' -Encoding ascii
    foreach ($case in 1..8) {
        foreach ($role in $roles) {
            New-CardsLog $role $case | Set-Content -LiteralPath "$dir/$Token-$role.log" -Encoding utf8
        }
        Invoke-CardsCheck
        foreach ($r in 1,2) {
            Test-CardsRejection host "(cards-effect r=$r .+?targetAfter=)\S+" '${1}0.123456' 'Wrong hunger change'
            Test-CardsRejection host "(cards-effect r=$r .+?casterAfter=)\S+" '${1}0.123456' 'Wrong hunger change'
        }
        if ($case -eq 2) {
            # Same final average, different change. Agreement between peers alone is insufficient.
            Test-CardsRejection host 'casterBefore=0.843750 targetBefore=0.968750' 'casterBefore=0.873750 targetBefore=0.938750' 'Wrong Lovers share round 2'
            Test-CardsRejection host '(retired sight epoch=)82' '${1}81' 'retired sight'
            Test-CardsRejection host '(retired sight .*?sender=)8' '${1}5' 'retired sight'
            Test-CardsRejection host '(retired sight .*?rat=)\d+' '${1}201' 'retired sight'
            Test-CardsRejection host '(retired sight .*?valid=)True' '${1}False' 'retired sight'
            Test-CardsRejection two '(cards-tarot stage=draw r=1 .*?partner=)0' '${1}102' 'Wrong mouse draw'
            Test-CardsRejection host '(cards-tarot stage=draw r=2 .*?shown=)6' '${1}-6' 'wrong personalized card'
            Test-CardsRejection two '(cards-tarot stage=draw r=2 .*?shown=)-6' '${1}6' 'wrong personalized card'
        }
        if ($case -eq 5) {
            Test-CardsRejection host '(cards-tarot stage=draw r=1 .+?alerts=)1' '${1}0' 'Wrong tarot display or possession'
            Test-CardsRejection one '(cards-tarot stage=draw r=1 .+?held=)0' '${1}1' 'Wrong tarot display or possession'
        }
        if ($case -eq 7) {
            Test-CardsRejection two 'card=7 reveal=5' 'card=7 reveal=7' 'Wrong mouse draw'
            Test-CardsRejection one 'card=7 reveal=5' 'card=7 reveal=4' 'Wrong mouse draw'
            Test-CardsRejection host '(cards-tarot stage=draw r=1 .+?alerts=)0' '${1}1' 'Wrong tarot display or possession'
        }
    }
}

$first = Get-Content -LiteralPath "$dir/$Token-one.log" -Encoding utf8
$pilot = if ($first -cmatch ' cards r=1 .* job=Tarot ') { 'one' } else { 'two' }
$observer = if ($first -cmatch ' bowls r=1 stage=blind side=Observer ') { 'one' } else { 'two' }
$mouse = if ($observer -eq 'one') { 'two' } else { 'one' }
Test-CardsRejection host 'loopback=127\.0\.0\.1:27841' 'loopback=wrong' 'loopback boot'
Test-CardsRejection one 'advanced\.v47' 'advanced.v44' 'v47 wire layout'
Test-CardsRejection two 'advanced\.v47' 'advanced.v45' 'v47 wire layout'
Test-CardsRejection host 'advanced\.v47' 'advanced.v46' 'v47 wire layout'
Test-CardsRejection two ' payload=383 frame=379' ' payload=401 frame=397' 'v47 wire layout'
Test-CardsRejection host ' tuning=67 ' ' tuning=68 ' 'v47 wire layout'
Test-CardsRejection host ' payload=383 frame=379' ' payload=405 frame=401' 'v47 wire layout'
Test-CardsRejection one ' tuning=67 ' ' tuning=72 ' 'v47 wire layout'
Test-CardsRejection $pilot '( cards r=1 .+?job=)Tarot' '${1}Unknown' 'round 1 identity'
Test-CardsRejection one 'plugins=\d+\.\d+\.\d+ ' 'plugins=0.0.0 ' 'four modules'
Test-CardsRejection one 'MVID=[a-f0-9]{32}' ('MVID=' + ('e'*32)) 'inconsistent module IDs'
Test-CardsRejection two ' profile stage=exit saveHook=True' ' profile stage=exit saveHook=False' 'final isolation'
Test-CardsRejection one ' voice stage=cards2 mode=Disabled' ' voice stage=cards2 mode=Open' 'silent round 2'
Test-CardsRejection one '( cards r=2 .+?job=)Chef' '$1None' 'wrong roster 2'
Test-CardsRejection two '( cards r=1 .+?chef=)\d+/' '${1}4999999/' 'wrong roster 1'
Test-CardsRejection host '( cards r=1 epoch=)\d+' '${1}4294967296' 'Invalid epoch'
Test-CardsRejection $pilot '(tarot eye r=1 selected=)\d+' '${1}4999999' 'tarot aim'
Test-CardsRejection host 'tarot meal r=1 caster=\S+ target=\S+' 'tarot meal r=1 caster=0.5 target=0.5' 'No hunger difference'
Test-CardsRejection $pilot '(cardsF r=1 actor=\d+ count=)1' '${1}2' 'native F 1-draw'
Test-CardsRejection $pilot '(cardsF r=1 .+?count=2 control=)True' '$1False' 'native F 1-retry'
Test-CardsRejection one 'cards-tarot stage=draw r=1' 'cards-tarot stage=retry r=1' 'draw 1-draw'
Test-CardsRejection host 'cards-effect r=1' 'cards-effect r=2' 'hunger sample 1'
Test-CardsRejection host '(cards-effect r=2 .*?casterAfter=)\S+' '${1}1.500000' 'Invalid hunger range'
Test-CardsRejection host '(cards-tarot stage=setup r=1 .*?seen=)0' '${1}1' 'Leaked tarot result'
Test-CardsRejection one '(cards-tarot stage=setup r=2 .*?card=)0' '${1}3' 'Leaked tarot result'
# Neither the host chef in round one nor the guest chef in round two may receive a card, even an anonymous one.
foreach ($r in 1,2) {
    $cook = if ($r -eq 1) { 'host' } else { 'one' }
    foreach ($field in 'seen','card','reveal','until','face','partner','delta','shown') {
        Test-CardsRejection $cook "(cards-tarot stage=draw r=$r .*? $field=)\S+" '${1}1' 'Leaked tarot result'
    }
    Test-CardsRejection $cook "(cards-tarot stage=retry r=$r .*?full=)False" '${1}True' 'Leaked tarot result'
    Test-CardsRejection $cook "(cards-tarot stage=expired r=$r .*?seen=)0" '${1}1' 'Leaked tarot result'
    Test-CardsRejection $cook "(cardsEnd r=$r .*?tarotOut=)0" '${1}1' "round $r counters"
    $leakedView = "tarot canvas r=$r target=塔罗师翻牌 title=恋人 effect=两只鼠平分饱食度 vertices=32 culled=False legible=True"
    Test-CardsRejection $cook "cards-tarot stage=draw r=$r " "$leakedView`n[Trio17] $cook t=1.000 cards-tarot stage=draw r=$r " 'unexpected chef tarot canvas'
    Test-CardsRejection $cook "(bowls r=$r stage=return .*?clear=True)" ('${1}' + "`n[Trio17] $cook t=1.000 $leakedView") "late tarot guard $r"
}
Test-CardsRejection two 'OK no late tarot events or views' 'OK skipped' 'late tarot guard'
Test-CardsRejection two '(cards-tarot stage=draw r=2 .*?card=)8' '${1}3' 'Wrong mouse draw'
Test-CardsRejection host '(cards-tarot stage=retry r=2 .*?shown=)-?\d+' '${1}0' 'wrong personalized card'
Test-CardsRejection two '(cards-tarot stage=expired r=2 .*?shown=)0' '${1}2' 'wrong personalized card'
Test-CardsRejection two '(cards-tarot stage=expired r=2 .*?partner=)\d+' '${1}4999999' 'Wrong mouse draw'
Test-CardsRejection two '(cards-tarot stage=retry r=2 .*?delta=)-?\d+' '${1}0' 'Wrong mouse draw'
Test-CardsRejection one '(cards-tarot stage=draw r=1 .*?full=)True' '${1}False' 'wrong personalized card'
Test-CardsRejection host '(tarot canvas r=2 target=).+? title=' '${1}塔罗师翻牌 title=' 'wrong tarot canvas'
Test-CardsRejection two '(tarot canvas r=2 .*?effect=).+? vertices=' '${1}饱食度 +6% vertices=' 'wrong tarot canvas'
Test-CardsRejection host '(tarot canvas r=2 .*?effect=).+? vertices=' '${1}饱食度 0% vertices=' 'wrong tarot canvas'
Test-CardsRejection two '(tarot canvas r=2 .*?title=)恋人' '${1}太阳' 'wrong tarot canvas'
Test-CardsRejection one '(tarot canvas r=1 .*?vertices=)\d+' '${1}0' 'wrong tarot canvas'
Test-CardsRejection two 'culled=False legible=True' 'culled=True legible=True' 'readable tarot'
Test-CardsRejection host 'culled=False legible=True' 'culled=False legible=False' 'readable tarot'
Test-CardsRejection host ' draw=lovers' ' draw=natural' 'hunger sample 2'
Test-CardsRejection one 'OK new Cards preset keeps empty cage movement enabled' 'OK missing' 'cage default'
Test-CardsRejection two '(cards-tarot stage=draw r=1 .*?seen=)1' '${1}0' 'Wrong mouse draw'
Test-CardsRejection one '(cards-tarot stage=retry r=1 .*?until=)\S+' '${1}0.000001' 'Wrong mouse draw'
Test-CardsRejection two '(cards-tarot stage=retry r=2 .*?food=)\d+' '${1}4999999' 'Wrong tarot item'
Test-CardsRejection $pilot '(cards-tarot stage=draw r=1 .*?wait=)\S+' '${1}0.000' 'Wrong tarot cooldown'
Test-CardsRejection $pilot '(cards-tarot stage=retry r=1 .*?taunts=)2' '${1}1' 'Wrong tarot cooldown'
Test-CardsRejection $pilot '(cards-tarot stage=expired r=1 .*?face=)0' '${1}1' 'Wrong tarot display'
Test-CardsRejection host '(cards-tarot stage=setup r=1 .*?owner=)\d+' '${1}0' 'Wrong tarot display'
Test-CardsRejection one 'OK tarot actual mouse card window draw' 'OK skipped' 'tarot actual mouse card window 1-draw'
Test-CardsRejection host 'bowls r=1 stage=ready first=\d+ second=\d+' 'bowls r=1 stage=ready first=5 second=5' 'Wrong bowl items'
Test-CardsRejection one '(bowls r=1 stage=blind .*?target=)\d+' '${1}4999999' 'Wrong target'
Test-CardsRejection two '(bowls r=1 stage=blind .*?dropped=)\d+' '${1}4999999' 'Wrong dropped or retained item'
Test-CardsRejection host '(bowls r=1 stage=blind .*?bowl=)0' '${1}1' 'bad private bowl state'
Test-CardsRejection $mouse '(bowls r=1 stage=blind .*?secret=)True' '$1False' 'bad private bowl state'
Test-CardsRejection $observer '(bowls r=1 stage=blind .*?wire=)0' '${1}1' 'bad private bowl state'
Test-CardsRejection $observer '(bowls r=1 stage=blind .*?locked=)False' '$1True' 'bad private bowl state'
Test-CardsRejection $observer '(bowls r=1 stage=result .*?bowl=)0' '${1}1' 'bowl result'
Test-CardsRejection $mouse '(bowls r=1 stage=blind .*?until=)\S+' '${1}0.000001' 'Different decision deadlines'
Test-CardsRejection $mouse '(bowls r=1 stage=result .*?until=)\S+' '${1}0.000001' 'Different result deadlines'
Test-CardsRejection host 'key=Digit[123]' 'key=A' 'chef choice 1'
Test-CardsRejection host 'OK only the drawn rat sees the secret before the guess' 'OK skipped' 'blind panel 1'
Test-CardsRejection one "OK blind chef uses only the selected rat's observed hand" 'OK skipped' 'choice source 2'
Test-CardsRejection two "OK original body back under its owner's control" 'OK skipped' 'body ownership 1'
Test-CardsRejection one 'key=[ASD] choice=' 'key=Digit1 choice=' 'chef choice 2'
Test-CardsRejection host 'result=Miss notices=2' 'result=Hit notices=2' 'bowl result 1'
Test-CardsRejection one '(bowls r=2 stage=result .+?held=)\d+' '$1-' 'bowl result 2'
Test-CardsRejection two 'stage=return target=\d+ moved=True' 'stage=return target=0 moved=False' 'return to play'
Test-CardsRejection host '(cardsEnd r=2 .*?choices=)1' '${1}0' 'round 2 counters'
Test-CardsRejection one '(cardsEnd r=2 .*?shifts=)1' '${1}0' 'round 2 counters'
Test-CardsRejection host '(cardsEnd r=1 .*?tarotIn=)1' '${1}0' 'round 1 counters'
Test-CardsRejection two '(cardsEnd r=2 .*?tarotOut=)1' '${1}0' 'round 2 counters'
Test-CardsRejection two '(cardsEnd r=1 .*?frames=)\d+' '${1}0' 'round 1 counters'
Test-CardsRejection host 'OK trailing packets match retired round' 'OK missing' 'retired packets'
Test-CardsRejection two 'cardsLobby r=2 epoch=0' 'cardsLobby r=2 epoch=2' 'round 2 lobby cleanup'
Test-CardsRejection one 'OK cards messages and private renderers complete' 'OK skipped' 'private renderers 1'
Test-CardsRejection two 'OK private card views retired in lobby' 'OK skipped' 'round 1 view cleanup'
Test-CardsRejection one 'PASS checks=\d+' 'PASS checks=0' 'completion'
Test-CardsRejection two 'PASS checks=' 'FAIL checks=' 'failed'
Invoke-CardsCheck
Write-Output "Cards evidence regression passed. Rejected $count altered samples. Evidence in $dir"
