#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$GameDir = $env:RATLAB_GAME_DIR,
    [switch]$Kitchen,
    [switch]$NightShift,
    [switch]$Ram,
    [switch]$Lidar,
    [switch]$Cloak,
    [switch]$Puppet,
    [switch]$Layout,
    [switch]$DrunkRun,
    [switch]$VaultSnack,
    [switch]$PhoneRelay,
    [switch]$Exile,
    [switch]$Duel,
    [switch]$Orders,
    [switch]$NorthSouth,
    [switch]$Dive,
    [switch]$Struggle,
    [switch]$Hunter,
    [switch]$Traps,
    [switch]$Computer,
    [switch]$Toilets,
    [switch]$Remix,
    [switch]$DoubleLoop,
    [switch]$MousePassage,
    [ValidateSet("Quayside","TwinLocks","Switchback","ScreenedHatch","SplitDining","Practice")][string]$Template,
    [ValidateSet('1','2','3','4','5','6','7','8','9','10','11','12','13','16','17','18','20','21','22','23','24')][string]$Reorder,
    [switch]$Branch,
    [switch]$Annex,
    [switch]$Sorting,
    [switch]$StorageTurn,
    [switch]$OfficeTurn,
    [switch]$MirrorSwap,
    [switch]$DecoyBurst,
    [switch]$Tubes,
    [switch]$Shepherd,
    [switch]$Warden,
    [switch]$Escort
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'This practice room requires Windows.' }
# Preview courses are available by direct launch without adding them to the main catalog.
$courses = @(
    'Layout','Annex','Remix','DoubleLoop','MousePassage','Branch','Kitchen','Toilets','Ram','NightShift','Lidar',
    'Computer','Struggle','Escort','Puppet','Traps','Shepherd','Hunter','Warden','Cloak',
    'Tubes','Sorting','StorageTurn','OfficeTurn','MirrorSwap','DecoyBurst','Exile',
    'Duel','Orders','NorthSouth','Dive','PhoneRelay','DrunkRun','VaultSnack'
)
function Get-CourseFlag([string]$Name) {
    switch ($Name) {
        'NightShift' { 'night-shift' }
        'StorageTurn' { 'storage-turn' }
        'OfficeTurn' { 'office-turn' }
        'MirrorSwap' { 'mirror-swap' }
        'DecoyBurst' { 'decoy-burst' }
        'PhoneRelay' { 'phone-relay' }
        'DrunkRun' { 'drunk-run' }
        'VaultSnack' { 'vault-snack' }
        default { $Name.ToLowerInvariant() }
    }
}
if ($Template -and $Reorder) { throw 'Choose only one starting course.' }
$start = if ($Template) { "-ratlab-template $Template" } else { '' }
if ($Reorder) { $start = "-ratlab-reorder $Reorder" }
foreach ($course in $courses) {
    if (!$PSBoundParameters[$course]) { continue }
    if ($start) { throw 'Choose only one starting course.' }
    $start = "-ratlab-$(Get-CourseFlag $course)"
}
if (!$start) { $start = '-ratlab-hub' }
. "$PSScriptRoot/RoomCopy.ps1"
$room = Get-RatLabRoomSource $GameDir $Destination
$repo = $room.Repo
$source = $room.Source
$dest = $room.Destination
Push-Location $repo
try {
    dotnet build extensions/Practice -c Release -m:1 --nologo -p:UseSharedCompilation=false "-p:GameDir=$source"
    if ($LASTEXITCODE -ne 0) { throw 'Practice build failed.' }
} finally {
    Pop-Location
}

Copy-RatLabRoom $room "$PSScriptRoot\bin\Release\netstandard2.1\RatLab.Practice.dll"
Set-Content -LiteralPath "$dest\.ratlab-solo" -Value 'Rat Lab solo practice' -Encoding ascii
$path = Join-Path $dest '进入练习房.lnk'
# 全黑餐厅要靠听脚步，单独开声音。
$sound = if ($Lidar) { '' } else { ' -ratlab-silent -noaudio' }
$launch = "--no-intro -ratlab-practice $start -monitor 2$sound -screen-fullscreen 0 -screen-width 1600 -screen-height 900 -logFile practice.log"
New-RatLabRoomShortcut $path (Join-Path $dest 'Rat Game.exe') $launch ($Lidar ? '全黑餐厅试玩 · R 重来 · L 开灯对照' : '单人练习 · H 选课 · R 重练 · 副屏静音')
Write-Host "Practice copy ready. Open $path"
