#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/../RatLab.LocalTrio/TrioPaths.ps1"
$version = Get-TrioVersion
$versionPattern = [regex]::Escape($version)
$metadata = Get-Content -LiteralPath "$Destination/trio.json" -Raw | ConvertFrom-Json
if ($metadata.scope -cne 'RatLab.LocalTrio' -or $metadata.pluginVersion -cne $version -or $metadata.maps -ne $false -or
    $metadata.sha256 -notmatch '^[a-fA-F0-9]{64}$' -or (Get-Content -LiteralPath "$Destination/$Token-permit" -Raw).Trim() -cne 'plain' -or
    @(Get-ChildItem -LiteralPath $Destination -Filter "$Token*abort").Count) {throw 'Invalid or aborted meal lobby'}
function Read-MealRecord([string]$Pattern) {
    $found = @($lines -cmatch $Pattern)
    if ($found.Count -ne 1) { throw "$role expected exactly one $Pattern, found $($found.Count)" }
    return $found[0]
}
function Read-MealNumber([string]$Value) {
    return [double]::Parse($Value.Replace(',','.'),[Globalization.CultureInfo]::InvariantCulture)
}
$jobs=@{}
$identity=$ghost=$replacement=$deadline=$null
foreach($role in 'host','one','two') {
    if (Test-Path -LiteralPath "$Destination/$role/.trio-no-profile") {throw "$role native profile escaped isolation"}
    $raw=Get-Content -LiteralPath "$Destination/$Token-$role.log" -Encoding utf8
    $errors=@($raw -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin|\[Trio17\].* FAIL | unexpected packet ')
    if($errors.Count){throw "$role errors $($errors | Select-Object -First 3)"}
    $lines=@($raw -cmatch "\[Trio17\] $role t=[0-9.,]+ ")
    $null=Read-MealRecord " boot token=$Token batch=True loopback=127\.0\.0\.1:27841$"
    $null=Read-MealRecord ' channel=ratlab\.advanced\.v24 payload=236 frame=232 report=32 cast=40 action=5 aimed=8 meal=21 intent=17$'
    $row=Read-MealRecord ' match epoch='
    if($row -cnotmatch ' match epoch=(\d+) local=(\d+) job=(Chef|Strongman|None) actor=(\d+) identity=(.+)$'){throw 'invalid match record'}
    $epoch,$client,$job,$actor,$fingerprint=$Matches[1],$Matches[2],$Matches[3],$Matches[4],$Matches[5]
    $jobs.Add($job,"$actor/$client")
    if(!$identity) {
        $identity=$fingerprint
        if($identity -cnotmatch '^([1-9]\d*)\|(\d+)/0\|(\d+)/([1-9]\d*)\|(\d+)/([1-9]\d*)\|([a-f0-9]{32}(?:,[a-f0-9]{32}){3})$'){throw 'unexpected seat layout'}
        $eater,$sender,$victim,$victimPeer,$modules=$Matches[3],$Matches[4],$Matches[5],$Matches[6],$Matches[7]
    }
    $chef=$job -ceq 'Chef'
    $strong=$job -ceq 'Strongman'
    $prey=$job -ceq 'None'
    if($identity -cne $fingerprint -or $epoch -cne $identity.Split('|')[0] -or $chef -ne ($role -ceq 'host')){throw "$role wrong epoch or owner"}
    $null=Read-MealRecord " plugins=$versionPattern maps=False MVID=$modules$"
    foreach ($stage in 'boot','initial','final') {
        $null=Read-MealRecord " voice stage=$stage mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False$"
    }
    foreach ($stage in 'baseline','exit') {
        $null=Read-MealRecord " profile stage=$stage saveHook=True isolated=True lookups=[1-9]\d*/[1-9]\d* "
        $null=Read-MealRecord " OK $stage native profile isolated$"
    }
    foreach ($test in 'Steam disabled','v24 meal 17 \+ epoch 4','v24 wire sizes','same lobby actors and four plugin builds','cancelled with no debit or death',
        'devour warning only on victim','one owner receives fifteen seconds and 35 power','old body removed after stock ghost spawn',
        'shared ghost identity','one stock revive with the same owner and new body','one paid charge and original knockback',
        'revival stable past feast expiry','only two matching meal intents and no stale state','lobby retires match','no NGO bindings after disconnect'){
        $null=Read-MealRecord " OK $test$"
    }
    $sequence=@($lines -cmatch ' (OK lobby retires match|OK no NGO bindings after disconnect|OK exit native profile isolated|PASS checks=)')
    if($sequence.Count -ne 4 -or $sequence[0] -cnotmatch ' OK lobby retires match$' -or
        $sequence[1] -cnotmatch ' OK no NGO bindings after disconnect$' -or
        $sequence[2] -cnotmatch ' OK exit native profile isolated$') { throw "$role incomplete teardown" }
    $counts = @{mealWire=2*[int]$chef; mealSend=2*[int]$strong; danger=2*[int]$prey;
        targetHit=2*[int]$strong; keyDown=2*[int]$strong; keyUp=[int]$strong; 'progress attempt='=2*[int]$strong;
        altarPrompt=[int]$prey; altarKey=[int]$prey}
    foreach($event in $counts.Keys) {
        if(@($lines -cmatch " $event").Count -ne $counts[$event]){throw "$role wrong $event count"}
    }
    foreach($i in 1,2){
        if($chef){
            $null=Read-MealRecord " mealWire index=$i bytes=21 epoch=$epoch sender=$sender eater=$eater target=$victim corpse=0$"
            $hold=Read-MealRecord " hold attempt=$i "
            if($hold -cnotmatch ' elapsed=([0-9.,]+) peak=([0-9.,]+) duration=1[.,]0 cancelled=(True|False)$'){throw 'missing timer'}
            $elapsed=Read-MealNumber $Matches[1]
            if(($i -eq 1) -ne ($Matches[3] -ceq 'True') -or ($i -eq 1 -and ($elapsed -le .1 -or $elapsed -ge .95)) -or
                ($i -eq 2 -and ($elapsed -lt .68 -or $elapsed -ge 1.3))){throw 'bad timer span'}
        }
        if($strong){
            $null=Read-MealRecord " mealSend index=$i eater=$eater target=$victim corpse=0$"
            $null=Read-MealRecord " targetHit attempt=$i body=$victim candidate=True ray=True stable=3$"
            $null=Read-MealRecord " offer attempt=$i allowed=True nativeCandidate=True shown=True key=\[.+\] dist=[0-9.,]+ text=吃掉这只鼠$"
            $edge=Read-MealRecord " keyDown attempt=$i viaPlayer=True frame=\d+ binding=Use$"
            if($edge -cnotmatch ' frame=(\d+) '){throw 'missing native input frame'}
            $down=[int]$Matches[1]
            $meter=Read-MealRecord " progress attempt=$i native=True inputFrame=$down fill=\S+ text=正在吃鼠$"
            if($meter -cnotmatch ' fill=([0-9.,]+) ' -or (Read-MealNumber $Matches[1]) -le 0 -or
                (Read-MealNumber $Matches[1]) -ge 1){throw 'incorrect native status bar'}
            if($i -eq 1) {
                $up=Read-MealRecord ' keyUp count=1 viaPlayer=True frame=\d+ fill='
                if($up -cnotmatch ' frame=(\d+) fill=([0-9.,]+)$' -or [int]$Matches[1] -le $down -or
                    (Read-MealNumber $Matches[2]) -lt .39 -or (Read-MealNumber $Matches[2]) -ge 1){throw 'incorrect cancel edge'}
            }
        }
        if($prey){
            $danger=Read-MealRecord " danger attempt=$i actor=$victim "
            if($danger -cnotmatch ' font=([0-9.,]+) left=\S+ visible=True overflow=False text=你要被吃了，快跑！$' -or
                (Read-MealNumber $Matches[1]) -lt 24){throw 'warning not visible or too small'}
        }
    }
    if ($prey) {
        $null=Read-MealRecord ' altarPrompt shown=True key=\[.+\] action=.+$'
        $null=Read-MealRecord ' altarKey count=1 viaPlayer=True frame=\d+ binding=Use$'
    }
    $null=Read-MealRecord " death actor=$victim owner=$victimPeer state=Dead "
    $eat=Read-MealRecord " feed power=$([int]$strong*35) actor=$eater "
    if($eat -cnotmatch ' buff=(\S+) timerEnd=(\S+) diff=(\S+)$'){throw 'missing feast timing'}
    if(!$deadline){$deadline=$Matches[1]}
    if($deadline -cne $Matches[1] -or ($chef -and [math]::Abs((Read-MealNumber $deadline)-(Read-MealNumber $Matches[2])-15) -gt .08)){throw 'bad feast deadline'}
    $old=Read-MealRecord " ghost old=$victim "
    if($old -cnotmatch " ghost=(\d+) owner=$victimPeer delay=([0-9.,]+) rats=1 job="){throw "bad ghost $role"}
    if(!$ghost){$ghost=$Matches[1]}
    if($ghost -cne $Matches[1] -or $ghost -ceq $victim -or (Read-MealNumber $Matches[2]) -le 2.2){throw "unexpected ghost identity or transition"}
    $new=Read-MealRecord " revive old=$victim ghost=$ghost "
    if($new -cnotmatch " fresh=(\d+) client=$victimPeer uses=(\d+)->(\d+) job=$job$"){throw 'bad revive'}
    if(!$replacement){$replacement=$Matches[1]}
    if($replacement -cne $Matches[1] -or $replacement -in $victim,$ghost,$eater -or
        [int]$Matches[2]-[int]$Matches[3] -ne 1){throw 'wrong revived body or altar charge'}
    if($strong){
        foreach ($phase in 'buff','normal'){
            $meter=Read-MealRecord " meter phase=$phase "
            if($meter -cnotmatch ' samples=(\d+) native=([0-9.,]+) actual=(-?[0-9.,]+) metres=([0-9.,]+) left=(-?[0-9.,]+)$'){throw 'bad sprint sample'}
            $expected=Read-MealNumber $Matches[2]
            $actual=Read-MealNumber $Matches[3]
            if([int]$Matches[1] -lt 12 -or $expected -le .01 -or (Read-MealNumber $Matches[4]) -le .035 -or
                ($phase -eq 'buff' -and ([math]::Abs($actual) -gt .0002 -or (Read-MealNumber $Matches[5]) -le 0)) -or
                ($phase -eq 'normal' -and ([math]::Abs($actual/$expected-1) -gt .01 -or (Read-MealNumber $Matches[5]) -gt 0))) { throw 'stamina mismatch' }
        }
    }
    if($chef){
        $null=Read-MealRecord ' fedHit count=1 phase=5 metres=3[.,]5 stamp='
        $window=Read-MealRecord ' chefStun first='
        if($window -cnotmatch ' span=([0-9.,]+) held=False controlled=True$' -or
            (Read-MealNumber $Matches[1]) -lt .97 -or (Read-MealNumber $Matches[1]) -gt 1.6){throw 'bad stun window'}
    }
    $rush=Read-MealRecord " rushResult travel=\S+ power=0 taunts=$([int]$strong) actor=$eater$"
    if($rush -cnotmatch ' travel=([0-9.,]+) ' -or [math]::Abs((Read-MealNumber $Matches[1])-3.5) -gt .18){throw 'bad shove'}
    $frames=if($chef){'0'}else{'[1-9]\d*'}
    $null=Read-MealRecord " PASS checks=[1-9]\d* epoch=$epoch frames=$frames sent=$([int]$strong*2) received=$([int]$chef*2) warnings=$([int]$prey*6) voice=Disabled$"
    $lines | Where-Object {$_ -cmatch ' (mealWire |ray |offer |keyDown |keyUp |progress attempt=|hold |danger |death |feed |ghost old|altarPrompt |altarKey |revive old|meter |chefStun |rushResult |PASS checks=)'}
}
$parts=$identity.Split('|')
if($parts[1] -cne $jobs.Chef -or $parts[2] -cne $jobs.Strongman -or $parts[3] -cne $jobs.None -or
    $victimPeer -ceq $sender -or $eater -ceq $victim){throw 'incorrect seat mapping'}
Write-Host "Verified meal, ghost and revival $Token $($metadata.sha256)"
