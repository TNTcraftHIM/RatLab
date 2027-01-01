#Requires -Version 7.0
[CmdletBinding()]
param(
    [string]$GameDir = $env:RATLAB_GAME_DIR,
    [string]$Destination,
    [switch]$Offline
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Test Room requires Windows.' }
. "$PSScriptRoot/../Practice/RoomCopy.ps1"

# A linked worktree under .ratlab-local/work shares the project's local room directory.
$repo = Get-Item -LiteralPath "$PSScriptRoot/../.."
$local = Join-Path $repo.FullName '.ratlab-local'
if ($repo.Parent.Name -eq 'work' -and $repo.Parent.Parent.Name -eq '.ratlab-local') {
    $local = $repo.Parent.Parent.FullName
}
if (!$Destination) { $Destination = Join-Path $local 'TestRoom' }
$room = Get-RatLabRoomSource $GameDir $Destination
$dest = $room.Destination
if (!$dest.StartsWith("$local\", [StringComparison]::OrdinalIgnoreCase) -or
    ($dest -split '[\\/]') -contains 'steamapps') {
    throw "Choose a new test room under $local, outside Steam."
}
for ($dir = [IO.DirectoryInfo]::new($dest); $dir; $dir = $dir.Parent) {
    if ($dir.Exists -and ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Linked directory in destination: $dir"
    }
}
$managed = 'Rat Game_Data/Managed/Assembly-CSharp.dll'
if ((Get-FileHash -LiteralPath (Join-Path $room.Source $managed)).Hash -ne
    '4D2DE415AB31946950F56421CBDE094F543128F13DD0E410EBB43CC107D5025A') {
    throw 'Expected the stock Rat Game managed assembly from Build 27255890.'
}

# Rebuild the standalone plugin. Never take a player plugin or an old practice DLL.
$flags = @('-p:UseSharedCompilation=false', "-p:GameDir=$($room.Source)")
$workload = $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE
Push-Location $room.Repo
try {
    if ($Offline) {
        $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
        $flags += @('-p:NuGetAudit=false', "-p:RestoreSources=$($room.Repo)/.deps")
    }
    dotnet build extensions/TestRoom/RatLab.TestRoom.csproj -c Release --no-incremental --nologo -m:1 @flags
    if ($LASTEXITCODE) { throw 'Test Room build failed.' }
} finally {
    Pop-Location
    if ($Offline) { $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = $workload }
}
$dll = "$PSScriptRoot/bin/Release/netstandard2.1/RatLab.TestRoom.dll"
$plugin = [Reflection.AssemblyName]::GetAssemblyName($dll)
if ($plugin.Name -cne 'RatLab.TestRoom' -or $plugin.Version -ne [version]"$($room.Version).0") {
    throw "Unexpected test plugin: $plugin"
}
Copy-RatLabRoom $room $dll -SkipLayouts
$runner = Join-Path $dest 'Start-TestRoom.ps1'
Copy-Item -LiteralPath "$PSScriptRoot/Start-TestRoom.ps1" -Destination $runner
$hashes = @{}
foreach ($name in 'Rat Game.exe','UnityPlayer.dll',$managed,'winhttp.dll','doorstop_config.ini',
    'BepInEx/plugins/RatLab.TestRoom.dll','Start-TestRoom.ps1') {
    $hashes[$name] = (Get-FileHash -LiteralPath (Join-Path $dest $name)).Hash
}
foreach ($file in Get-ChildItem -LiteralPath "$dest/BepInEx/core" -Filter '*.dll' -File) {
    $hashes["BepInEx/core/$($file.Name)"] = (Get-FileHash -LiteralPath $file.FullName).Hash
}
@{ version = $room.Version; hashes = $hashes } | ConvertTo-Json | Set-Content -LiteralPath "$dest/test-room.json" -Encoding utf8
Set-Content -LiteralPath "$dest/.ratlab-test-room" -Value 'Rat Lab test room' -Encoding ascii
& $runner -CheckOnly
$path = Join-Path $dest '进入测试房.lnk'
# The SDK shell may live inside a versioned developer tool. Keep the shortcut usable after updates.
$shell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
New-RatLabRoomShortcut $path $shell ('-NoLogo -NoProfile -File "{0}"' -f $runner) '测试房 · 副屏静音'
Write-Host "Test Room ready. Open $path"
