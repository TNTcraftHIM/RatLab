#Requires -Version 7.0

# Practice and Test Room share the stock game files and verified loader.
function Get-RatLabRoomSource([string]$GameDir, [string]$Destination) {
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
    return @{
        Source = $source
        Destination = $dest
        Repo = $repo
        Loader = $archive
        Parts = $required
        Version = $props.Version
    }
}

function Copy-RatLabRoom([hashtable]$Room, [string]$Plugin, [switch]$SkipLayouts) {
    $dest = $Room.Destination
    $repo = $Room.Repo
    New-Item -Path $dest -ItemType Directory | Out-Null
    foreach ($name in $Room.Parts) {
        Copy-Item -LiteralPath (Join-Path $Room.Source $name) -Destination $dest -Recurse
    }
    [IO.Compression.ZipFile]::ExtractToDirectory($Room.Loader, $dest)
    New-Item -Path "$dest\BepInEx\plugins" -ItemType Directory -Force | Out-Null
    Copy-Item -LiteralPath $Plugin -Destination "$dest\BepInEx\plugins"
    if ($SkipLayouts) { return }
    New-Item -ItemType Directory -Path "$dest/Layouts" | Out-Null
    foreach ($drawing in 'Quayside','TwinLocks','Switchback','ScreenedHatch','SplitDining') {
        $rooms = "$repo/extensions/RatLab.Rooms"
        $file = "$rooms/Layouts/$drawing.room"
        if (!(Test-Path -LiteralPath $file)) { $file = "$rooms/Editor/Samples/$drawing.room" }
        Copy-Item -LiteralPath $file -Destination "$dest/Layouts"
    }
    Copy-Item -LiteralPath "$dest/Layouts/Quayside.room" -Destination "$dest/Layouts/Practice.room"
}

function New-RatLabRoomShortcut([string]$Path, [string]$Target, [string]$Launch, [string]$Description) {
    $dest = Split-Path -LiteralPath $Path
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($Path)
    $shortcut.TargetPath = $Target
    $shortcut.WorkingDirectory = $dest
    $shortcut.Arguments = $Launch
    $shortcut.Description = $Description
    $shortcut.Save()
    $saved = $shell.CreateShortcut((Resolve-Path -LiteralPath $Path).Path)
    if ($saved.TargetPath -ne $Target -or $saved.WorkingDirectory -ne $dest -or $saved.Arguments -cne $Launch) {
        throw "Unexpected room shortcut in $dest"
    }
}
