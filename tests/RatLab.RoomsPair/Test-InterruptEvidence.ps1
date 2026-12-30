#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
$folder = (New-Item -ItemType Directory -Path (Join-Path $Destination ('synthetic-interrupt-' + [guid]::NewGuid().ToString('N')))).FullName
Set-Content -LiteralPath "$folder/SYNTHETIC.txt" -Value 'Synthetic interruption records only. No game has been launched.'
$checker = "$PSScriptRoot/Check-RoomsEvidence.ps1"
$version = Get-RatLabVersion
$ids = (1..5 | ForEach-Object { [guid]::NewGuid().ToString('N') }) -join ','
$rooms = [guid]::NewGuid().ToString('N')
$count = 0
foreach ($mode in 'interrupt-return','interrupt-drop','interrupt-bad','interrupt-baddrop','interrupt-terrain','interrupt-terraindrop') {
    $token='rooms17_'+[guid]::NewGuid().ToString('N')
    Set-Content -LiteralPath "$folder/$token-permit" -Value $mode -Encoding ascii
    $api=if ($mode -cin 'interrupt-drop','interrupt-baddrop','interrupt-terraindrop') { 'DisconnectAndRestart' } else { 'ReturnToLobbyServerRpc' }
    $target=if ($mode -cin 'interrupt-drop','interrupt-baddrop','interrupt-terraindrop') { 'menu' } else { 'lobby' }
    $same=$target -ceq 'lobby'
    $native=if ($same) { 'GameScreen' } else { 'StartScreen' }
    $offered=$mode -cnotin 'interrupt-bad','interrupt-baddrop'
    $terrain = $mode.StartsWith('interrupt-terrain')
    $code=if ($terrain) {333} elseif ($offered) {1000001} else {0}
    $guest = if ($same) { 1 } else { 2 }
    foreach ($role in 'host','one') {
        $invalid = !$offered -and $role -ceq 'host'
        $actor=if ($role -ceq 'host') {'rat'} else {'chef'}
        $prefix="[Rooms17] $role"
        $lines=@(
            "$prefix r=0 boot token=$token missing=False batch=True loopback=127.0.0.1:27841"
            "$prefix r=0 channel=ratlab.rooms.7.$version"
            "$prefix r=0 advancedChannel=ratlab.advanced.v53"
            "$prefix r=0 OK cage check default 16, cage report 21, care 30, snare 17"
            "$prefix r=0 OK action packet 5 bytes, medium afterlife command 5"
            "$prefix r=0 OK gamble ready 16 and notice 54"
            "$prefix r=0 version=$version modules=$ids rooms=$rooms"
            "$prefix r=0 OK silent, local transport, isolated profile"
            "$prefix r=1 MASK mode=$mode visible=True offered=$offered invalid=$invalid code=$code built=0 active=False lobby=True"
            if ($terrain) { "$prefix r=1 PASSAGE_WAIT room=5 wire=8 seed=$code theme=2" }
            if ($role -ceq 'host') { "$prefix r=1 INTERRUPT api=$api ready=2 pending=True built=0" }
            "$prefix r=1 OBSERVED screen=$native mask=False visible=False waiting=False sync=False active=False"
            "$prefix r=1 CLEAN to=$target mask=False waiting=False sync=False active=False sameConnection=$same"
            if (!$same) { "$prefix r=2 OK new network session after restart" }
            if (!$same) { "$prefix r=2 SESSION index=2 fresh=True guest=$guest" }
            "$prefix r=2 STOCK role=$actor control=True mask=False waiting=False active=False goals=4"
            "$prefix r=2 identity=native|$($guest):352|0:351|PushBottle,OverflowSinkKitchen,EmptyBeerTaps,RingBell,ChewCables|-222,0,-680|-143,130,290|-535,23,-769"
            "$prefix r=2 OK both peers agree on map, stations, players, cards"
            "$prefix r=2 RETURN count=4 enabled=False shortcut=0"
            "$prefix r=3 OK clean exit"
            "$prefix r=3 PASS checks=35 token=$token"
        )
        Set-Content -LiteralPath "$folder/$token-$role.log" -Encoding utf8 -Value $lines
    }
    & $checker -Destination $folder -Token $token -PluginVersion $version
    foreach ($role in 'host','one') {
        $log = "$folder/$token-$role.log"
        $before=Get-Content -LiteralPath $log -Encoding utf8 -Raw
        $broken = @(
            $before.Replace('visible=True','visible=False')
            $before.Replace('visible=False','visible=True')
            $before.Replace('OBSERVED screen=','SKIPPED screen=')
            $before.Replace("offered=$offered","offered=$(!$offered)")
            $before.Replace('built=0','built=1')
            if ($terrain) { $before.Replace('wire=8','wire=2'); $before.Replace('theme=2','theme=1') }
            $before.Replace('mask=False','mask=True')
            $before.Replace('waiting=False','waiting=True')
            $before.Replace('sync=False','sync=True')
            $before.Replace('control=True','control=False')
            $before.Replace('rooms.7.','rooms.6.')
            $before.Replace('advanced.v53','advanced.v0')
            $before.Replace('advanced.v53','advanced.v39')
            $before.Replace('advanced.v53','advanced.v42')
            $before.Replace('advanced.v53','advanced.v44')
            $before.Replace('advanced.v53','advanced.v45')
            $before.Replace('advanced.v53','advanced.v46')
            $before.Replace('advanced.v53','advanced.v47')
            $before.Replace('advanced.v53','advanced.v48')
            $before.Replace('advanced.v53','advanced.v49')
            $before.Replace('advanced.v53','advanced.v50')
            $before.Replace('advanced.v53','advanced.v51')
            $before.Replace('advanced.v53','advanced.v52')
            $before.Replace('action packet 5 bytes','action packet 6 bytes')
            $before.Replace('afterlife command 5','afterlife command 0')
            $before.Replace('gamble ready 16','gamble ready 9')
            $before.Replace('notice 54','notice 31')
            $before.Replace("version=$version",'version=0.0.0')
            $before.Replace('PASS checks=','FAIL checks=')
            $before.Replace("sameConnection=$same","sameConnection=$(!$same)")
            $before.Replace('goals=4','goals=2')
            $before.Replace('PushBottle','PlayTape')
            $before.Replace('-535,23,-769','-535,23,-768')
            $before.Replace($token,'rooms17_'+[guid]::NewGuid().ToString('N'))
            $before.Replace($rooms,[guid]::NewGuid().ToString('N'))
            $before.Replace('STOCK role=','CLEAN role=')
            $before + "[Rooms17] $role r=3 FAIL peer exit"
            if ($role -ceq 'host') { $before.Replace('ready=2 pending=True','ready=1 pending=False') }
            if (!$same) { $before.Replace('new network session','reused session') }
            if (!$same) { $before.Replace("guest=$guest",'guest=3') }
        )
        foreach ($bad in $broken) {
            if ($bad -ceq $before) { throw "Missing synthetic field for $mode $role" }
            Set-Content -LiteralPath $log -Encoding utf8 -Value $bad
            $rejected=$false
            try { & $checker -Destination $folder -Token $token -PluginVersion $version } catch { $rejected=$true }
            if (!$rejected) { throw "Accepted synthetic error $mode $role at case $count" }
            $count++
        }
        Set-Content -LiteralPath $log -Encoding utf8 -Value $before
    }
}
Write-Host "Synthetic only. Six valid scenarios, $count altered evidence records rejected."
