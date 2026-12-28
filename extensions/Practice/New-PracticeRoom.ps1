#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$GameDir = $env:RATLAB_GAME_DIR,
    [switch]$Kitchen,
    [switch]$Cloak,
    [switch]$Puppet,
    [switch]$Bowler
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'This practice room requires Windows.' }
if ([int]$Kitchen.IsPresent + [int]$Cloak.IsPresent + [int]$Puppet.IsPresent + [int]$Bowler.IsPresent -gt 1) {
    throw 'Choose one starting course, -Kitchen, -Cloak, -Puppet or -Bowler.'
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
Set-Content -LiteralPath "$dest\.ratlab-solo" -Value 'Rat Lab solo practice' -Encoding ascii
$shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut("$dest\RatLab-Practice.lnk")
$shortcut.TargetPath = Join-Path $dest 'Rat Game.exe'
$shortcut.WorkingDirectory = $dest
$shortcut.Arguments = '-ratlab-practice -monitor 2 -ratlab-silent -noaudio -screen-fullscreen 0 -screen-width 1600 -screen-height 900 -logFile practice.log'
if ($Kitchen) { $shortcut.Arguments += ' -ratlab-kitchen' }
if ($Cloak) { $shortcut.Arguments += ' -ratlab-cloak' }
if ($Puppet) { $shortcut.Arguments += ' -ratlab-puppet' }
if ($Bowler) { $shortcut.Arguments += ' -ratlab-bowler' }
$shortcut.Save()
Write-Host "Practice copy ready in $dest"
