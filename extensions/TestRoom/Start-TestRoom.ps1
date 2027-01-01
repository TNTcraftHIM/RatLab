#Requires -Version 5.1
[CmdletBinding(DefaultParameterSetName='Launch')]
param(
    [string]$Destination,
    [Parameter(ParameterSetName='Check')][switch]$CheckOnly,
    [Parameter(ParameterSetName='Test')][switch]$SelfTest
)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Test Room requires Windows.' }
if (!$Destination) { $Destination = $PSScriptRoot }
$dir = (Resolve-Path -LiteralPath $Destination).Path
$parts = $dir -split '[\\/]'
if ($parts -notcontains '.ratlab-local' -or $parts -contains 'steamapps' -or
    (Get-Content -LiteralPath "$dir/.ratlab-test-room" -Raw).Trim() -cne 'Rat Lab test room' -or
    (Test-Path -LiteralPath "$dir/.ratlab-solo") -or (Test-Path -LiteralPath "$dir/.probe") -or
    (Test-Path -LiteralPath "$dir/.qa-empty-profile")) {
    throw 'Expected an isolated Test Room copy with an empty profile.'
}
for ($parent = [IO.DirectoryInfo]::new($dir); $parent; $parent = $parent.Parent) {
    if ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked path: $parent" }
}
if (Get-ChildItem -LiteralPath $dir -Recurse -Force -Attributes ReparsePoint) {
    throw 'A linked file or directory could redirect writes outside Test Room.'
}
$record = Get-Content -LiteralPath "$dir/test-room.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$plugin = 'BepInEx/plugins/RatLab.TestRoom.dll'
$files = @('Rat Game.exe','UnityPlayer.dll','Rat Game_Data/Managed/Assembly-CSharp.dll','winhttp.dll',
    'doorstop_config.ini',$plugin,'Start-TestRoom.ps1')
$files += @($record.hashes.PSObject.Properties.Name -cmatch '^BepInEx/core/[A-Za-z0-9_.-]+\.dll$')
if ('BepInEx/core/BepInEx.Preloader.dll' -cnotin $files -or 'BepInEx/core/BepInEx.dll' -cnotin $files -or
    @(Get-ChildItem -LiteralPath "$dir/BepInEx/plugins" -File -Force -Recurse -Filter '*.dll').Count -ne 1) {
    throw 'Expected the original loader and only RatLab.TestRoom.dll in plugins.'
}
foreach ($name in $files) {
    if ((Get-FileHash -LiteralPath (Join-Path $dir $name)).Hash -cne $record.hashes.$name) {
        throw "Changed Test Room file: $name"
    }
}
Write-Host "Verified Test Room $($record.version) at $dir"
if ($CheckOnly) { return }
if (Get-Process -Name 'Rat Game' -ErrorAction SilentlyContinue) {
    throw 'Another game is open. Close it before launching Test Room.'
}
$options = @('--no-intro','-ratlab-test-room','-monitor','2','-ratlab-silent','-noaudio',
    '-screen-fullscreen','0','-screen-width','1600','-screen-height','900')
$log = 'test-room.log'
if ($SelfTest) {
    $options += '-ratlab-test-room-check'
    $log = 'test-room-check-' + [guid]::NewGuid().ToString('N') + '.log'
}
$options += '-logFile',$log
$launch = @{ FilePath = "$dir/Rat Game.exe"; WorkingDirectory = $dir; ArgumentList = $options }
if ($SelfTest) {
    $game = Start-Process @launch -WindowStyle Hidden -PassThru
    if (!$game.WaitForExit(300000)) { throw "Test Room check timed out. Inspect $dir/$log" }
    if ($game.ExitCode -ne 0 -or !(Select-String -LiteralPath "$dir/$log" -SimpleMatch 'TEST ROOM CHECKS COMPLETE failures=0' -Quiet)) {
        throw "Test Room check failed (exit $($game.ExitCode)). Inspect $dir/$log"
    }
    Write-Host "Test Room checks passed. $dir/$log"
} else {
    Start-Process @launch
}
