#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$GameDir = $env:RATLAB_GAME_DIR,
    [switch]$Kitchen,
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
    [ValidateSet('1','2','3','4','5','6','7','8','9','10','11','12','13','16','17','18','19','20','21','22','23')][string]$Reorder,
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
# Only offer direct starts that are still playable in the interactive catalog.
$courses = @(
    'Layout','Annex','Remix','DoubleLoop','MousePassage','Branch','Kitchen','Toilets',
    'Computer','Struggle','Escort','Puppet','Traps','Shepherd','Hunter','Warden','Cloak',
    'Tubes','Sorting','StorageTurn','OfficeTurn','MirrorSwap','DecoyBurst','Exile',
    'Duel','Orders','NorthSouth','Dive','PhoneRelay','DrunkRun','VaultSnack'
)
function Get-CourseFlag([string]$Name) {
    switch ($Name) {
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
if (!$GameDir) { throw 'Set RATLAB_GAME_DIR or pass -GameDir.' }
$source = [IO.Path]::TrimEndingDirectorySeparator((Resolve-Path -LiteralPath $GameDir).Path)
$dest = [IO.Path]::TrimEndingDirectorySeparator($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination))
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
foreach ($drawing in 'Quayside','TwinLocks','Switchback','ScreenedHatch','SplitDining') {
    $rooms = "$repo/extensions/RatLab.Rooms"
    $file = "$rooms/Layouts/$drawing.room"
    if (!(Test-Path -LiteralPath $file)) { $file = "$rooms/Editor/Samples/$drawing.room" }
    Copy-Item -LiteralPath $file -Destination "$dest/Layouts"
}
Copy-Item -LiteralPath "$dest/Layouts/Quayside.room" -Destination "$dest/Layouts/Practice.room"
Set-Content -LiteralPath "$dest\.ratlab-solo" -Value 'Rat Lab solo practice' -Encoding ascii
$shell = New-Object -ComObject WScript.Shell
$path = Join-Path $dest '进入练习房.lnk'
$exe = Join-Path $dest 'Rat Game.exe'
$launch = "--no-intro -ratlab-practice $start -monitor 2 -ratlab-silent -noaudio -screen-fullscreen 0 -screen-width 1600 -screen-height 900 -logFile practice.log"
$shortcut = $shell.CreateShortcut($path)
$shortcut.TargetPath = $exe
$shortcut.WorkingDirectory = $dest
$shortcut.Arguments = $launch
$shortcut.Description = '单人练习 · H 选课 · R 重练 · 副屏静音'
$shortcut.Save()
$saved = $shell.CreateShortcut((Resolve-Path -LiteralPath $path).Path)
if ($saved.TargetPath -ne $exe -or $saved.WorkingDirectory -ne $dest -or $saved.Arguments -cne $launch) {
    throw "Unexpected practice shortcut in $dest"
}
Write-Host "Practice copy ready. Open $path"
