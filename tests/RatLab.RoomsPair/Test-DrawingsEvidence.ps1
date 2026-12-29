#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
$version = Get-RatLabVersion
$dir = (New-Item -ItemType Directory -Path (Join-Path $Destination ('synthetic-' + [guid]::NewGuid().ToString('N')))).FullName
$checker = "$PSScriptRoot/Check-RoomsEvidence.ps1"
Set-Content -LiteralPath "$dir/SYNTHETIC.txt" -Value 'Synthetic drawings only. No game has been launched.'
$ids = (1..5 | ForEach-Object { [guid]::NewGuid().ToString('N') }) -join ','
$rooms = [guid]::NewGuid().ToString('N')
$names = @('Quayside','TwinLocks','Switchback')
$maps = @(
    '1000001/5/21/000112334122354466557776/01031100320001330110313120011302001001/'
    '1000002/4/22/001222011334566634557774/00131003021110312031001003031112001001/'
    '1000003/5/22/011122003332455566447776/10010113030012201031211003032101001001/'
)
$rejected = 0
$sharedMaps = @{
    2 = '1200000002/4/21/011122003332455566447776/10010113030013201031211003032101001001/'
    3 = '1200000003/5/22/001222011334566634557774/00131003031110312031001003031112001001/'
}
foreach ($mode in 'drawings','missing-drawing','guest-map','missing-guest-map','player-maps') {
    $missing = $mode.StartsWith('missing-')
    $player = $mode -ceq 'player-maps'
    $guest = $mode.EndsWith('guest-map') -or $player
    $rounds = if ($player) { 2 } elseif ($missing) { 1 } elseif ($guest) { 4 } else { 3 }
    if ($player) {
        $sharedMaps = @{
            1 = '1200000001/4/21/000111223334256664557774/01031103011001301021301130030113001001/'
            2 = '1200000002/5/21/011222013444053666553777/10003101031102310010131120100301101100/'
        }
        $authors = @('ScreenedHatch','SplitDining')
        $hashes = @('4980F2A28A41F664875F0898324416432F411851F2678126196A60C33516079F',
                    '0099787701F8D0F92894356A93E69778F8330893D4B3BEBE5C86F0C7CF7E80FB')
    }
    $token = 'rooms17_' + [guid]::NewGuid().ToString('N')
    Set-Content -LiteralPath "$dir/$token-permit" -Value $mode
    $log = @{}
    foreach ($role in 'host','one') {
        $prefix = "[Rooms17] $role"
        $module = if ($missing -and $role -ceq 'one') { 'absent' } else { $rooms }
        $lines = @(
            "$prefix r=0 boot token=$token missing=$missing batch=True loopback=127.0.0.1:27841"
            "$prefix r=0 OK silent, local transport, isolated profile"
            "$prefix r=0 version=$version modules=$ids rooms=$module"
        )
        if ($module -ne 'absent') { $lines += "$prefix r=0 channel=ratlab.rooms.7.$version" }
        for ($r=1; $r -le $rounds; $r++) {
            $row = "$prefix r=$r"
            $shared = $player -or ($guest -and !$missing -and $r -in 2,3)
            $bytes = if ($r -eq 3) { 1030 } else { 174 }
            if ($player) {
                $source = if ($role -ceq 'host') { $r-1 } else { 2-$r }
                $lines += "$row PLAYER LOCAL file=$($authors[$source]) sha256=$($hashes[$source])"
                $bytes = if ($r -eq 1) { 168 } else { 180 }
            }
            if ($role -ceq 'host') {
                $lines += "$row SET enabled=True shortcut=False room=0"
                if (!$guest) { $lines += "$row DRAWING OFFER mode=0 bytes=6 code=$($r+1000000)" }
                elseif ($shared -or $missing) { $lines += "$row GUEST OFFER code=$($r+1200000000) bytes=$bytes" }
                else {
                    $reason = if ($r -eq 1) { 'missing' } else { 'oversize' }
                    $lines += "$row GUEST FALLBACK input=$reason bytes=0"
                }
            } elseif ($player) {
                $lines += "$row PLAYER RETAINED sha256=$($hashes[$source])"
                $lines += "$row PLAYER MEMORY code=$($r+1200000000) decoded=1 sha256=$($hashes[$r-1])"
            } elseif ($guest) { $lines += "$row GUEST NOFILE" }
            $lines += "$row OK test draw confined to annex host"
            $lines += "$row OK expected game, roles and activation"
            $lines += "$row OK cards on native game screen"
            $lines += "$row OK both bodies, cage, bell and tap in expected scene"
            if ($missing -or ($guest -and !$shared)) {
                if ($guest) { $lines += "$row GUEST ORIGINAL stars=4" }
                $lines += "$row OK original mouse, chef and cage spawn positions"
                foreach ($wall in 2,3) { $lines += "$row GATE wall=wall_ventilation_hole ($wall) rays=18 threshold=0" }
                $lines += "$row identity=native|0:11|1:12|StealRing,GasLeak,ChewCables,PlayTape,RingBell|20,30,50|-143,130,290|-535,23,-769"
                $lines += "$row WORLD room=0 doors=closed stars=4 cards=5"
                $lines += "$row OK service bell restored"
            } else {
                $built = if ($role -ceq 'host') { 2 } else { 1 }
                $lines += "$row OK control blocked under loading mask after map release and restored on play"
                $local = if ($role -ceq 'one') { 0 } elseif ($guest) { 4 } else { $r }
                $rat = if ($r -eq 2) { 'host' } else { 'one' }
                if ($shared) {
                    $lines += "$row GUEST LIVE code=$($r+1200000000) bytes=$bytes local=$local built=$built mask=False"
                    $plan = $sharedMaps[$r]
                } else {
                    $lines += "$row DRAWING LIVE name=$($names[$r-1]) code=$($r+1000000) local=$local built=$built mask=False"
                    $plan = $maps[$r-1]
                }
                $lines += "$row DRAWING SHAPE floors=24 edges=38 mismatch=0"
                $lines += "$row OK drawing stations and cage match cell offsets"
                $lines += "$row identity=$($plan)2,4,8|0:11|1:12|RingBell,OverflowSinkKitchen|20,30,50|40,10,10|20,30,90"
                $sink = 'H 区'
                $bell = if ($player -and $r -eq 1) { 'B 区' } else { 'C 区' }
                $lines += "$row LABEL goal=RingBell location=$bell title=• 连续敲响服务铃 card=<i>地点 $bell short=• 连续敲响服务铃 <size=70%>($bell)</size>"
                $lines += "$row LABEL goal=OverflowSinkKitchen location=$sink title=• 让水槽溢水 card=<i>地点 $sink short=• 让水槽溢水 <size=70%>($sink)</size>"
                $lines += "$row NOTICE goal=RingBell title=$($rat)连续敲响了服务铃！"
                $lines += "$row NOTICE goal=OverflowSinkKitchen title=$($rat)让水槽溢水了！"
                if ($player -and $r -eq 1) {
                    $lines += "$row OK natural spawn inside, no free points"
                    $lines += "$row PLAYER TRACK owner=$($role -ceq 'one') seen=244 doors=3 maxMm=140"
                    if ($role -ceq 'one') { $lines += "$row PLAYER WALK steps=940 distanceMm=18780 peakMm=98 floorMm=1520 jump=True selected=True" }
                } else { $lines += "$row OK native unstuck stays inside, no free points" }
                $first = if ($r -eq 2) { 'OverflowSinkKitchen' } else { 'RingBell' }
                $second = if ($r -eq 2) { 'RingBell' } else { 'OverflowSinkKitchen' }
                $lines += "$row SCORE goal=$first points=1 remaining=1"
                $lines += "$row SCORE goal=$second points=2 remaining=0"
                $lines += "$row END result=RatsCompletedGoals points=2"
            }
            $lines += "$row OK world and fixtures released"
            $lines += "$row RETURN count=4 enabled=False shortcut=0"
        }
        if ($role -ceq 'host') { $lines += "$prefix r=$r SET enabled=False shortcut=False room=0" }
        $lines += "$prefix r=$r PASS checks=99 token=$token"
        $log[$role] = $lines -join [Environment]::NewLine
        Set-Content -LiteralPath "$dir/$token-$role.log" -Value $log[$role]
    }
    & $checker -Destination $dir -Token $token -PluginVersion $version
    $faults = @('rooms.7.','RETURN count=4')
    if ($player) { $faults += @('PLAYER LOCAL','PLAYER RETAINED','PLAYER MEMORY','bytes=168','bytes=180','decoded=1','doors=3','jump=True','selected=True') }
    elseif ($guest) { $faults += @('GUEST NOFILE','GUEST ORIGINAL','bytes=174') }
    else { $faults += @('mode=0 bytes=6','code=1000001') }
    if (!$missing) {
        $faults += @('local=0','built=2','built=1','mask=False','edges=38','floors=24','mismatch=0','points=2 remaining=0','control blocked')
        if ($player) { $faults += @('1200000002','floorMm=1520','distanceMm=18780','owner=False','peakMm=98','ScreenedHatch','SplitDining','10003101031102310010131120100301101100',$hashes[0]) }
        elseif ($guest) { $faults += @('1200000002','bytes=1030','input=oversize','input=missing','10010113030013201031211003032101001001','local=4') }
        else { $faults += @('name=Switchback','1000001/5/21','01031100320001330110313120011302001001','1000003/5/22') }
    } else { $faults += 'doors=closed' }
    if ($guest -and !$missing -and !$player) { $faults += '1200000003' }
    foreach ($fault in $faults) {
        $replacement = switch ($fault) {
            '1200000003' { '1200000002' }
            'floorMm=1520' { 'floorMm=1010' }
            'distanceMm=18780' { 'distanceMm=16000' }
            'peakMm=98' { 'peakMm=710' }
            '1200000002' { if ($player) { '1200000001' } else { 'corrupt' } }
            default { if ($player -and $fault -ceq $hashes[0]) { $hashes[1] } else { 'corrupt' } }
        }
        foreach ($role in 'host','one') {
            Set-Content -LiteralPath "$dir/$token-$role.log" -Value ($log[$role].Replace($fault,$replacement))
        }
        $failed = $false
        try { & $checker -Destination $dir -Token $token -PluginVersion $version }
        catch { $failed = $true; $rejected++ }
        if (!$failed) { throw "Both peers had bad synthetic records for $fault" }
    }
    foreach ($role in 'host','one') { Set-Content -LiteralPath "$dir/$token-$role.log" -Value $log[$role] }
}
Write-Host "Synthetic drawings only. Accepted 5 cases and rejected $rejected faults."
