#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
$dir = (New-Item -ItemType Directory -Path (Join-Path $Destination ('synthetic-combo-'+[guid]::NewGuid().ToString('N')))).FullName
Set-Content -LiteralPath "$dir/SYNTHETIC.txt" -Value 'Synthetic shortcut log tests only. No gameplay or live evidence.'
$checker = "$PSScriptRoot/Check-RoomsEvidence.ps1"
$ids = ((1..5 | ForEach-Object { [guid]::NewGuid().ToString('N') }) -join ',')
$rooms = [guid]::NewGuid().ToString('N')
$rejected = 0
function New-ComboLog([string]$role) {
    $server = $role -ceq 'host'
    $prefix = "[Rooms17] $role"
    $absent = !$server -and $missing
    $dll = if ($absent) {'absent'} else {$rooms}
    "$prefix r=0 boot token=$token missing=$missing batch=True loopback=127.0.0.1:27841"
    "$prefix r=0 OK silent, local transport, isolated profile"
    if (!$absent) {"$prefix r=0 channel=ratlab.rooms.7.0.0.24"}
    "$prefix r=0 version=0.0.24 modules=$ids rooms=$dll"
    for ($r=1; $r -le $rounds; $r++) {
        $p="$prefix r=$r"
        $adv = $r -lt $rounds
        $room = if (!$adv){0}elseif ($r -eq 1){1}else{2}
        $offer = if ($adv){3+$room}else{0}
        $code = if ($missing){0}else{$offer}
        $cook = $server -eq ($r % 2 -eq 1)
        $roles = if ($r%2){'0/201,1/202'}else{'1/201,0/202'}
        $theme = if ($adv -and $r -eq 2){2}else{1}
        $epoch = if ($adv){200+$r}else{0}
        $layout = if (!$adv){0}elseif ($r -eq 2){546}elseif ($r -eq 3){42}else{10}
        $bell = if ($adv){'7/100/120,140,-771'}else{'0/100/-143,130,290'}
        $moved = $adv -and $r -eq 2
        $supply = if ($code){'-65,30,-1895'}else{'-534,107,-1534'}
        $hash = if (!$code){'none'}else{"241/174/$(if ($code -eq 4){2}else{4})/"+('A'*64)}
        "$p COMBO_CONFIG case=$mode advanced=$($server -and $adv) mode=$(if ($server){[int]$adv}else{3}) request=$room"
        if ($server) { "$p COMBO_OFFER code=$offer" }
        if ($code) { "$p OK control blocked under loading mask after map release and restored on play" }
        foreach ($wall in 2,3) { "$p GATE wall=wall_ventilation_hole ($wall) rays=18 threshold=$(if ($code){3}else{0})" }
        "$p OK unmodified four-star five-card goal pool and expected native bell"
        "$p COMBO_WORLD mode=$code era=$epoch layout=$layout theme=$theme roles=$roles cards=1,2,3,4,5 bell=$bell altar=$(2*[int]$adv)/-150,0,-1050 tv=$(25+[int]$moved) phone=$(8+[int]$moved) any=$supply geo=$hash"
        "$p OK same geometry, task order, altar, bell, player IDs and epoch"
        if ($adv) {
            $chef="201/Chef/Listen/$layout"
            $mouse="202/Scout/Listen/$layout"
            "$p COMBO_ACTOR $(if ($cook){$chef}else{$mouse})"
            if ($server) { "$p COMBO_ROSTER rat=$mouse chef=$chef" }
        }
        if ($code) {
            "$p COMBO_HINT location=东厨 long=铃|东厨 short=铃(东厨)"
            "$p OK native bell card and live short list use the Advanced location"
            if (!$cook) {
                "$p OK continuous mouse walk across both doors"
                "$p COMBO_WALK gates=2 distance=15.173 steps=720 peak=0.0200 feet=0.0100..0.0100"
            }
            "$p COMBO_END at=-360,11,-1600"
            if ($r -eq 2) {"$p COMBO_SCORE bell=120,140,-771 rings=10 points=1 remaining=3 cards=5"}
        }
        "$p OK combo cleanup releases roots, item anchor, sync, bell, and session"
        "$p COMBO_RETURN active=False room=0 epoch=0 placement=0 goals=4"
    }
    "$prefix r=$r OK clean exit"
}
foreach ($mode in 'combo','combo-missing') {
    $missing = $mode -eq 'combo-missing'
    $rounds = if ($missing){2}else{4}
    $token='rooms17_'+[guid]::NewGuid().ToString('N')
    Set-Content -LiteralPath "$dir/$token-permit" -Value $mode
    $logs=@{}
    foreach ($role in 'host','one') {
        $lines=@(New-ComboLog $role)
        $checks=@($lines -cmatch ' OK ').Count
        $logs[$role]=($lines+"[Rooms17] $role r=$($rounds+1) PASS checks=$checks token=$token") -join [Environment]::NewLine
        Set-Content -LiteralPath "$dir/$token-$role.log" -Value $logs[$role]
    }
    & $checker -Destination $dir -Token $token -PluginVersion 0.0.24
    $faults = @{
        'rooms.7.'='rooms.6.'; 'control blocked'='control enabled'; 'COMBO_ACTOR'='NO_ACTOR'; 'COMBO_RETURN'='NO_RETURN'
        'threshold=0'='threshold=3'; 'COMBO_OFFER'='NO_OFFER'; 'goals=4'='goals=2'; 'tv=26'='tv=25'; 'epoch=0'='epoch=1'
        'COMBO_SCORE'='BAD_SCORE'; 'steps=720'='steps=1'; 'peak=0.0200'='peak=0.3700'; 'distance=15.173'='distance=1.000'
        '201/Chef/Listen'='211/Chef/Listen'; 'COMBO_ROSTER'='NO_ROSTER'; 'short=铃(东厨)'='short=铃(西厨)'
        'COMBO_WORLD mode=4'='COMBO_WORLD mode=1'; 'points=1'='points=2'; 'geo=241/174'='geo=1/1'; 'OK clean exit'='OK dirty exit'
    }
    foreach ($role in 'host','one') {
        foreach ($fault in $faults.GetEnumerator()) {
            $bad=$logs[$role].Replace($fault.Key,$fault.Value)
            if ($bad -ceq $logs[$role]) { continue }
            Set-Content -LiteralPath "$dir/$token-$role.log" -Value $bad
            $failed=$false
            try { & $checker -Destination $dir -Token $token -PluginVersion 0.0.24 }
            catch { $failed=$true; $rejected++ }
            if (!$failed) {throw "Accepted invalid $mode $role record for $($fault.Key)"}
        }
        Set-Content -LiteralPath "$dir/$token-$role.log" -Value $logs[$role]
    }
}
Write-Host "Synthetic shortcuts only. Accepted 2 samples and rejected $rejected faults."
