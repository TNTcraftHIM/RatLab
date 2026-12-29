#Requires -Version 7.0
[CmdletBinding()]
param([string]$Destination = [IO.Path]::GetTempPath())
# Only exercise log validation. No games, real markers, or executable files in this directory.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
$version = Get-RatLabVersion
$label = 'synthetic-' + [guid]::NewGuid().ToString('N').Substring(0,10)
$dir = (New-Item -ItemType Directory -Path (Join-Path $Destination $label)).FullName
$checker = "$PSScriptRoot/Check-RoomsEvidence.ps1"
Set-Content -LiteralPath "$dir/SYNTHETIC.txt" -Value 'Generated examples for Check.ps1 only. Not evidence of a game run.'
$ids = ((1..5 | ForEach-Object { [guid]::NewGuid().ToString('N') }) -join ',')
$rooms = [guid]::NewGuid().ToString('N')
$rejected = 0
# 核对普通和节日标志、合法种子边界，以及缺件回退。
foreach ($seed in 0,301,999983,-1) {
    $missing = $seed -lt 0
    $mode = if ($missing) { 'missing' } else { 'both' }
    $token = 'rooms17_' + [guid]::NewGuid().ToString('N')
    $rounds = if ($missing) { 2 } else { 5 }
    Set-Content -LiteralPath "$dir/$token-permit" -Value $mode
    foreach ($role in 'host','one') {
        $prefix = "[Rooms17] $role"
        $module = if ($missing -and $role -eq 'one') { 'absent' } else { $rooms }
        $mock = @(
            "$prefix r=0 boot token=$token missing=$missing batch=True loopback=127.0.0.1:27841"
            "$prefix r=0 OK silent, local transport, isolated profile"
            "$prefix r=0 version=$version modules=$ids rooms=$module"
        )
        if ($module -ne 'absent') { $mock += "$prefix r=0 channel=ratlab.rooms.7.$version" }
        foreach ($r in 1..$rounds) {
            $challenge = ($r -eq 1 -or (!$missing -and $r -eq 2))
            $rat = if ($r % 2 -eq 1) { 'one' } else { 'host' }
            $room = if ($missing) { $r - 1 } elseif ($r -in 3,4) { $r - 2 } else { 0 }
            if ($role -ceq 'host') { $mock += "$prefix r=$r SET enabled=$challenge shortcut=$($room -gt 0) room=$room" }
            $mock += "$prefix r=$r OK test draw confined to annex host"
            $mock += "$prefix r=$r OK expected game, roles and activation"
            $mock += "$prefix r=$r OK cards on native game screen"
            $mock += "$prefix r=$r OK both bodies, cage, bell and tap in expected scene"
            if ($missing -or $r -gt 2) {
                $mock += "$prefix r=$r OK original mouse, chef and cage spawn positions"
                $floor = if ($missing -or $r -eq 5) { 0 } else { 3 }
                foreach ($wall in 2,3) { $mock += "$prefix r=$r GATE wall=wall_ventilation_hole ($wall) rays=18 threshold=$floor" }
                if ($missing -or $r -eq 5) {
                    $mock += "$prefix r=$r identity=native|0:11|1:12|StealRing,GasLeak,ChewCables,PlayTape,RingBell|20,30,50|-143,130,290|-535,23,-769"
                    $mock += "$prefix r=$r WORLD room=0 doors=closed stars=4 cards=5"
                    $mock += "$prefix r=$r OK service bell restored"
                } else {
                    $lights = if ($room -eq 1) {2} else {4}
                    $built = if ($role -ceq 'host') {2} else {1}
                    $theme = 1 + ($seed % 2)
                    $point = '-143,130,290'
                    $mock += "$prefix r=$r OK control blocked under loading mask after map release and restored on play"
                    $mock += "$prefix r=$r PASSAGE room=$room code=$($room+3) seed=$seed theme=$theme built=$built spot=-1"
                    $mock += "$prefix r=$r identity=passage$room/26/$seed/241/174/$lights/$('A'*64)|0:11|1:12|PlayTape,RingBell,StealRing,GasLeak,ChewCables|20,30,50|$point|-535,23,-769"
                    $mock += "$prefix r=$r WORLD room=$room doors=open stars=4 cards=5"
                    $mock += "$prefix r=$r BELL_LABEL location=Kitchen card=True short=True"
                    $mock += "$prefix r=$r BELL_NOTICE original=True count=1"
                    $mock += "$prefix r=$r ANNEX room=$room rings=10 points=1 remaining=3 result=None"
                }
            } else {
                $first = if ($r -eq 1) { 'RingBell' } else { 'OverflowSinkKitchen' }
                $second = if ($r -eq 1) { 'OverflowSinkKitchen' } else { 'RingBell' }
                $mock += "$prefix r=$r identity=11/5/21/012345670123456701234567/$('01'*19)/2,4,8|0:11|1:12|RingBell,OverflowSinkKitchen|20,30,50|40,10,10|20,30,90"
                $mock += "$prefix r=$r LABEL goal=RingBell location=F 区 title=• 连续敲响服务铃 card=<i>地点 F 区 short=• 连续敲响服务铃 <size=70%>(F 区)</size>"
                $mock += "$prefix r=$r LABEL goal=OverflowSinkKitchen location=F 区 title=• 让水槽溢水 card=<i>地点 F 区 short=• 让水槽溢水 <size=70%>(F 区)</size>"
                $mock += "$prefix r=$r NOTICE goal=RingBell title=${rat}连续敲响了服务铃！"
                $mock += "$prefix r=$r NOTICE goal=OverflowSinkKitchen title=${rat}让水槽溢水了！"
                $mock += "$prefix r=$r OK native unstuck stays inside, no free points"
                $mock += "$prefix r=$r SCORE goal=$first points=1 remaining=1"
                $mock += "$prefix r=$r SCORE goal=$second points=2 remaining=0"
                $mock += "$prefix r=$r END result=RatsCompletedGoals points=2"
            }
            $mock += "$prefix r=$r OK world and fixtures released"
            $mock += "$prefix r=$r RETURN count=4 enabled=False shortcut=0"
        }
        if ($role -ceq 'host') { $mock += "$prefix r=$($rounds+1) SET enabled=False shortcut=False room=0" }
        $mock += "$prefix r=$($rounds+1) PASS checks=31 token=$token"
        $mock | Set-Content -LiteralPath "$dir/$token-$role.log"
    }
    & $checker -Destination $dir -Token $token -PluginVersion $version
    $path = "$dir/$token-one.log"
    $original = Get-Content -LiteralPath $path -Raw
    $broken = @(
        $original.Replace('RETURN count=4','RETURN count=2')
        $original.Replace('0:11','1:11')
        $original.Replace($ids,'a'+$ids.Substring(1)).Replace('modules=a','modules=bc')
        $original.Replace(' PASS ', ' STOP ')
        $original.Replace('doors=closed','doors=open')
        $original.Replace('(2) rays=18','(2) rays=1')
        $original.Replace('threshold=0','threshold=3')
        $original.Replace('service bell restored','wrong bell')
        ($original + 'InvalidOperationException: test')
    )
    if (!$missing) {
        $broken += $original.Replace('identity=11','identity=99')
        $broken += $original.Replace('地点 F 区','地点 厨房')
        $broken += $original.Replace('location=Kitchen','location=Stockroom')
        $broken += $original.Replace('title=• 连续敲响服务铃','title=• 连续敲响厨房铃铛')
        $broken += $original.Replace('short=• 让水槽溢水','short=• 让厨房水槽溢水')
        $broken += $original.Replace('敲响了服务铃','敲响了厨房铃铛')
        $broken += $original.Replace('title=one让水槽','title=host让水槽')
        $broken += $original.Replace("rooms.7.$version","rooms.6.$version")
        $broken += $original.Replace("rooms.7.$version",'rooms.7.0.0.28')
        $broken += $original.Replace("rooms.7.$version",'rooms.7.0.0.29')
        $broken += $original.Replace("rooms.7.$version",'rooms.7.0.0.30')
        $broken += $original.Replace("rooms.7.$version",'rooms.7.0.0.31')
        $broken += $original.Replace("rooms.7.$version",'rooms.7.0.0.32')
        $broken += $original.Replace("rooms.7.$version",'rooms.7.0.0.33')
        $broken += $original.Replace("rooms.7.$version",'rooms.7.0.0.34')
        $broken += $original.Replace("rooms.7.$version",'rooms.7.0.0.35')
        $broken += $original.Replace("rooms.7.$version",'rooms.7.0.0.36')
        $broken += $original.Replace("rooms.7.$version",'rooms.7.0.0.37')
        $broken += $original.Replace("rooms.7.$version",'rooms.7.0.0.38')
        $broken += $original.Replace("rooms.7.$version",'rooms.7.0.0.39')
        $broken += $original.Replace("version=$version modules=",'version=0.0.39 modules=')
        $broken += $original.Replace('original=True count=1','original=False count=1')
        $broken += $original.Replace('doors=open','doors=closed')
        $broken += $original.Replace('rings=10 points=1','rings=9 points=1')
        $broken += $original.Replace('remaining=3','remaining=0')
        $broken += $original.Replace($point,'-978,38,-1470')
        $broken += $original.Replace("/26/$seed/","/26/$($seed + 3)/")
        $broken += $original.Replace('points=2 remaining=0','points=1 remaining=1')
        $broken += $original.Replace('END result=RatsCompletedGoals','END result=RatsCaught')
    } else {
        $broken += $original.Replace('rooms=absent',"rooms=$rooms")
        $broken += $original.Replace(',PlayTape,RingBell|','|')
    }
    foreach ($bad in $broken) {
        $bad | Set-Content -LiteralPath $path
        $failed = $false
        try { & $checker -Destination $dir -Token $token -PluginVersion $version }
        catch { $failed = $true; $rejected++ }
        if (!$failed) { throw 'Accepted a synthetic negative case.' }
    }
    $original | Set-Content -LiteralPath $path
    if (!$missing) {
        # 两端同步写错旧版移铃位置、房型或主题也应被拒绝。
        $hostPath = "$dir/$token-host.log"
        $hostLog = Get-Content -LiteralPath $hostPath -Raw
        foreach ($replacement in @(
            @{ Old="/26/$seed/"; New="/26/$($seed + 1)/" }
            @{ Old="code=4"; New="code=1" }
            @{ Old='spot=-1'; New='spot=0' }
            @{ Old=$point; New='-978,38,-1470' }
            @{ Old="theme=$theme"; New="theme=$(3-$theme)" }
        )) {
            $hostLog.Replace($replacement.Old, $replacement.New) | Set-Content -LiteralPath $hostPath
            $original.Replace($replacement.Old, $replacement.New) | Set-Content -LiteralPath $path
            $failed = $false
            try { & $checker -Destination $dir -Token $token -PluginVersion $version }
            catch { $failed = $true; $rejected++ }
            if (!$failed) { throw "Accepted identical but invalid passage data for seed $seed." }
        }
        $hostLog | Set-Content -LiteralPath $hostPath
        $original | Set-Content -LiteralPath $path
    }
}
Write-Host "Synthetic log checker only. Accepted 4 mock runs across the native bell and both passage themes and rejected $rejected altered records."
