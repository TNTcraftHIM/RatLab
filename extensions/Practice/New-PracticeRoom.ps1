#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$GameDir = $env:RATLAB_GAME_DIR,
    [switch]$AllCourses,
    [switch]$Kitchen,
    [switch]$Cloak,
    [switch]$Puppet,
    [switch]$Layout,
    [switch]$Struggle,
    [switch]$Hunter,
    [switch]$Traps,
    [switch]$Computer,
    [switch]$Toilets,
    [switch]$Remix,
    [switch]$DoubleLoop,
    [switch]$MousePassage,
    [ValidateSet("Quayside","TwinLocks","Switchback","ScreenedHatch","SplitDining","Practice")][string]$Template,
    [switch]$Candles,
    [switch]$CoffeeReturn,
    [switch]$LastCall,
    [switch]$SafeSum,
    [switch]$WireShuffle,
    [switch]$BottleWeight,
    [switch]$Branch,
    [switch]$Annex,
    [switch]$Sorting,
    [switch]$StorageTurn,
    [switch]$OfficeTurn,
    [switch]$MirrorSwap,
    [switch]$DecoyBurst,
    [switch]$Tubes,
    [switch]$Doors,
    [switch]$Shepherd,
    [switch]$Warden,
    [switch]$Escort
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'This practice room requires Windows.' }
$courses = [ordered]@{
    Layout = '01 原餐厅换位'; Annex = '02 扩建餐厅'; Remix = '03 原房重组'
    DoubleLoop = '04 双环厨房'; MousePassage = '05 鼠道厨房'; Branch = '06 随机拼房'
    Candles = '12 两桌吹烛'; CoffeeReturn = '13 鼠药咖啡'; Kitchen = '14 两台微波炉'
    Toilets = '15 两厕投纸'; Doors = '16 厨房门留缝'; Computer = '17 电脑题型'
    Struggle = '18 被抱挣扎'; Escort = '19 厨师押送'; Puppet = '20 傀儡师'
    Traps = '21 强化鼠夹'; Shepherd = '22 牧羊人和内鬼'; Hunter = '23 追猎者'
    Warden = '24 守望者'; Cloak = '25 隐行者'
    LastCall = '26 吧台尾酒'; Tubes = '27 鼠道换位'
    SafeSum = '28 保险箱缺位提示'; WireShuffle = '29 咬线换位'; BottleWeight = '30 酒瓶重量变化'
    Sorting = '31 分拣间'; StorageTurn = '32 转向备货间'; OfficeTurn = '33 转向值班室'
    MirrorSwap = '34 欺诈师 A 镜像换身'; DecoyBurst = '35 欺诈师 B 六鼠分身'
}
$drawings = [ordered]@{
    Quayside = '07 码头'; TwinLocks = '08 双闸回廊'; Switchback = '09 折返廊'
    ScreenedHatch = '10 传菜窗'; SplitDining = '11 分席厅'; Practice = '自制地图'
}
function Get-CourseFlag([string]$Name) {
    switch ($Name) {
        'CoffeeReturn' { 'coffee-return' }
        'LastCall' { 'last-call' }
        'SafeSum' { 'safe-sum' }
        'WireShuffle' { 'wire-shuffle' }
        'BottleWeight' { 'bottle-weight' }
        'StorageTurn' { 'storage-turn' }
        'OfficeTurn' { 'office-turn' }
        'MirrorSwap' { 'mirror-swap' }
        'DecoyBurst' { 'decoy-burst' }
        default { $Name.ToLowerInvariant() }
    }
}
$start = if ($Template) { "template $Template" } else { '' }
foreach ($course in $courses.Keys) {
    if (!$PSBoundParameters[$course]) { continue }
    if ($start) { throw 'Choose only one starting course.' }
    $start = Get-CourseFlag $course
}
if (!$GameDir) { throw 'Set RATLAB_GAME_DIR or pass -GameDir.' }
$source = (Resolve-Path -LiteralPath $GameDir).Path
$dest = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
if ((Test-Path -LiteralPath $dest) -or $dest.StartsWith($source + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose a new directory outside your existing game installation.'
}
$repo = (Resolve-Path -LiteralPath "$PSScriptRoot\..\..").Path
$props = ([xml](Get-Content -LiteralPath "$repo/Directory.Build.props" -Raw)).Project.PropertyGroup
$archive = Join-Path $repo ".deps\BepInEx_win_x64_$($props.BepInExVersion).zip"
if (!(Test-Path -LiteralPath $archive)) { throw 'Run ./eng/prepare.ps1 first.' }
if ((Get-FileHash -LiteralPath $archive).Hash -ne $props.BepInExSha256) {
    throw 'BepInEx archive verification failed.'
}
$required = 'Rat Game.exe','UnityPlayer.dll','UnityCrashHandler64.exe','Rat Game_Data','D3D12','MonoBleedingEdge'
foreach ($name in $required) {
    if (!(Test-Path -LiteralPath (Join-Path $source $name))) { throw "Missing game component: $name" }
}
Push-Location $repo
try {
    dotnet build extensions/Practice -c Release -m:1 --nologo -p:UseSharedCompilation=false "-p:GameDir=$source"
    if ($LASTEXITCODE -ne 0) { throw 'Practice build failed.' }
} finally {
    Pop-Location
}

New-Item -Path $dest -Type Directory | Out-Null
foreach ($name in $required) {
    Copy-Item -LiteralPath (Join-Path $source $name) -Destination $dest -Recurse
}
[IO.Compression.ZipFile]::ExtractToDirectory($archive, $dest)
New-Item -Path "$dest\BepInEx\plugins" -ItemType Directory -Force | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot\bin\Release\netstandard2.1\RatLab.Practice.dll" -Destination "$dest\BepInEx\plugins"
New-Item -ItemType Directory -Path "$dest/Layouts" | Out-Null
foreach ($drawing in $drawings.Keys) {
    if ($drawing -eq 'Practice') { continue }
    $rooms = "$repo/extensions/RatLab.Rooms"
    $file = "$rooms/Layouts/$drawing.room"
    if (!(Test-Path -LiteralPath $file)) { $file = "$rooms/Editor/Samples/$drawing.room" }
    Copy-Item -LiteralPath $file -Destination "$dest/Layouts"
}
Copy-Item -LiteralPath "$dest/Layouts/Quayside.room" -Destination "$dest/Layouts/Practice.room"
Set-Content -LiteralPath "$dest\.ratlab-solo" -Value 'Rat Lab solo practice' -Encoding ascii
$shell = New-Object -ComObject WScript.Shell
function New-PracticeShortcut([string]$Path, [string]$Flag) {
    $shortcut = $shell.CreateShortcut($Path)
    $shortcut.TargetPath = Join-Path $dest 'Rat Game.exe'
    $shortcut.WorkingDirectory = $dest
    $shortcut.Arguments = '--no-intro -ratlab-practice -monitor 2 -ratlab-silent -noaudio -screen-fullscreen 0 -screen-width 1600 -screen-height 900 -logFile practice.log'
    if ($Flag) { $shortcut.Arguments += " -ratlab-$Flag" }
    $shortcut.Save()
}
New-PracticeShortcut "$dest\RatLab-Practice.lnk" $start
if ($AllCourses) {
    $menu = (New-Item -ItemType Directory -Path "$dest/课程").FullName
    New-PracticeShortcut "$menu/00 自由练习（魔术师）.lnk" ''
    foreach ($course in $courses.Keys) {
        New-PracticeShortcut "$menu/$($courses[$course]).lnk" (Get-CourseFlag $course)
    }
    foreach ($drawing in $drawings.Keys) {
        New-PracticeShortcut "$menu/$($drawings[$drawing]).lnk" "template $drawing"
    }
}
Write-Host "Practice copy ready in $dest"
