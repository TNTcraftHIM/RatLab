#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Check')]
param(
    [Parameter(Mandatory)][string]$Destination,
    [ValidateSet('All','Both','Missing','Drawings','MissingDrawing','GuestMap','MissingGuestMap','PlayerMaps','Combo','ComboMissing',
                 'Screen','Screen6','ScreenMatrix','MissingScreen','MissingScreen6','Reorder','ReorderAll','ReorderTasks','Reorder12','Reorder13','Reorder14','Reorder15','Reorder16','Reorder17',
                 'Reorder18','Reorder20','Reorder21','Reorder22','Reorder23','ReorderNew','ShuffledFurniture',
                 'Terrain','Terrain1','Terrain2','Terrain3','Terrain4','Terrain5','Terrain6','Mix','MapsOnly','TerrainReturn','TerrainDrop','MissingChallenge','NativeBell',
                 'Interrupt','Return','Drop','Bad','BadDrop',
                 'Remix','MissingRemix','AdvancedConflict','Reconnect','Trial','Matrix','A0','A1','B0','B1','C0','C1','D0','D1','E0','E1','F0','F1',
                 'Capture','CaptureD','CaptureE','CaptureF','CaptureOpen','CaptureDrop')][string]$Scenario = 'All',
    [switch]$InspectFixtures,
    [Parameter(ParameterSetName='Check')][switch]$CheckOnly,
    [Parameter(ParameterSetName='Launch',Mandatory)][switch]$Run
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Windows is required.' }
. "$PSScriptRoot/../RatLab.LocalTrio/TrioPaths.ps1"
$target = Resolve-TrioDestination $Destination
if ($InspectFixtures -and ($Scenario -notin 'Reorder','Reorder16','Reorder22' -or ($target -split '[\\/]') -contains 'steamapps')) {
    throw 'InspectFixtures requires Reorder, Reorder16 or Reorder22 in an isolated directory outside Steam.'
}
if (@(Get-ChildItem -LiteralPath $target -Recurse -Force -Attributes ReparsePoint).Count) { throw 'Linked fixture path.' }
$manifest = Get-Content -LiteralPath "$target/rooms-pair.json" -Raw | ConvertFrom-Json -AsHashtable
$version = Get-RatLabVersion
if (!$version -or $manifest.scope -cne 'RatLab.RoomsPair' -or $manifest.pluginVersion -cne $version -or
    $manifest.package -cne (Get-RatLabReleaseName $version) -or $manifest.sha256 -notmatch '^[a-f0-9]{64}$' -or
    $manifest.hashes['Rat Game_Data/Managed/Assembly-CSharp.dll'] -ne '4D2DE415AB31946950F56421CBDE094F543128F13DD0E410EBB43CC107D5025A') {
    throw 'Unexpected rooms fixture or game version.'
}
$plugins = @('API','Config','Advanced','QoL','MapLoader','Rooms','RoomsPair') | ForEach-Object { "BepInEx/plugins/RatLab.$_.dll" }
if ($manifest.withoutAdvanced -isnot [bool] -or $manifest.withoutAdvanced -ne ($Scenario -eq 'MapsOnly')) {
    throw 'MapsOnly requires a fresh -WithoutAdvanced fixture. All other scenarios require the complete package.'
}
if ($manifest.withoutAdvanced) { $plugins = @($plugins | Where-Object { $_ -cne 'BepInEx/plugins/RatLab.Advanced.dll' }) }
$core = @($manifest.hashes.Keys -cmatch '^BepInEx/core/[\w.-]+\.dll$')
$fixed = @('Rat Game.exe','UnityPlayer.dll','UnityCrashHandler64.exe','winhttp.dll','doorstop_config.ini',
    'Rat Game_Data/Managed/Assembly-CSharp.dll','Rat Game_Data/Managed/SokLoc.dll')
foreach ($name in $plugins + $fixed + $core + @('BepInEx/core/BepInEx.Preloader.dll','BepInEx/core/0Harmony.dll','BepInEx/core/BepInEx.dll')) {
    if ($manifest.hashes[$name] -cnotmatch '^[A-F0-9]{64}$') { throw "Missing checksum for $name" }
}
function Test-RoomsEndpoint([string]$Role, [string]$Subdir) {
    $dir = Join-Path $target $Subdir
    $missing = $Subdir -ceq 'missing'
    $expected = @($plugins | Where-Object { !$missing -or $_ -cnotmatch 'RatLab\.Rooms\.dll$' })
    if ((Get-Content -LiteralPath "$dir/.probe" -Raw).Trim() -cne $Role -or
        (Test-Path -LiteralPath "$dir/.ratlab-solo") -or (Test-Path -LiteralPath "$dir/.trio-no-profile") -or
        @(Get-ChildItem -LiteralPath "$dir/BepInEx/plugins" -File -Filter '*.dll' -Recurse -Force).Count -ne $expected.Count -or
        @(Get-ChildItem -LiteralPath "$dir/BepInEx/core" -File -Filter '*.dll' -Recurse -Force).Count -ne $core.Count -or
        ((Test-Path -LiteralPath "$dir/BepInEx/patchers") -and
            @(Get-ChildItem -LiteralPath "$dir/BepInEx/patchers" -File -Filter '*.dll' -Recurse -Force).Count)) {
        throw "Invalid endpoint or profile markers: $Subdir"
    }
    foreach ($file in $fixed + $core + $expected) {
        if ((Get-FileHash -LiteralPath "$dir/$file").Hash -cne $manifest.hashes[$file]) { throw "Changed fixture $Subdir/$file" }
    }
    $advanced = "$dir/BepInEx/config/ratlab.advanced.cfg"
    if ($manifest.withoutAdvanced) {
        if (Test-Path -LiteralPath $advanced) { throw "Unexpected Advanced config on $Subdir." }
    } else {
        $settings = Get-TrioSettings $advanced
        if ($settings['Match/Enabled'] -ne 'false' -or $settings['Match/Tasks'] -ne 'false') {
            throw "Both roles and tasks must start disabled on $Subdir."
        }
    }
    $rooms = "$dir/BepInEx/config/ratlab.rooms.cfg"
    if ($missing) {
        if (Test-Path -LiteralPath $rooms) { throw 'Unexpected Rooms config on guest with missing module.' }
        return
    }
    $settings = Get-TrioSettings $rooms
    if ($settings['Match/Mode'] -ne '0' -or $settings['Match/Room'] -ne '0' -or $settings['Match/Layout'] -ne '0' -or
        $settings['Match/Drawing'] -ne '0' -or $settings['Match/Screen'] -ne '0') {
        throw "Expected disabled Rooms switches in $Subdir. Prepare a fresh fixture if a previous run stopped mid-round."
    }
}
function Invoke-RoomsCase([string]$Mode) {
    $folders = @{ host='host'; one=$(if ($Mode -cin 'missing','missing-remix','missing-drawing','missing-guest-map','combo-missing','missing-challenge','screen-missing','screen-missing-6') { 'missing' } else { 'one' }) }
    foreach ($role in 'host','one') { Test-RoomsEndpoint $role $folders[$role] }
    if ($Mode -cin 'guest-map','missing-guest-map','player-maps') {
        $fixtures = if ($Mode -ceq 'player-maps') { 'ScreenedHatch.room','SplitDining.room' } else { 'First.room','Second.room' }
        foreach ($fixture in $fixtures) {
            $src = Get-FileHash -LiteralPath "$PSScriptRoot/Maps/$fixture"
            if ((Get-FileHash -LiteralPath "$target/build/input/$fixture").Hash -cne $src.Hash) {
                throw "Source layout mismatch. Prepare a fresh fixture for $fixture"
            }
        }
    }
    if ($Mode -cin 'guest-map','missing-guest-map','player-maps','advanced-conflict','missing-challenge' -or $Mode.StartsWith('interrupt-')) {
        foreach ($folder in $folders.Values) {
            if (Test-Path -LiteralPath "$target/$folder/BepInEx/config/RatLab/Layouts/Practice.room") {
                throw "Existing layout left untouched in $folder. Use a fresh isolated fixture."
            }
        }
    }
    Write-Host "Verified $($manifest.package) mode=$Mode version=$version SHA256=$($manifest.sha256)"
    if (!$Run) { return }
    if (Get-Process -Name 'Rat Game' -ErrorAction SilentlyContinue) { throw 'Another game is open and was left untouched.' }
    $token = 'rooms17_' + [guid]::NewGuid().ToString('N')
    Set-Content -LiteralPath "$target/$token-permit" -Encoding ascii -Value $Mode
    if ($InspectFixtures) { Set-Content -LiteralPath "$target/$token-inspect" -Encoding ascii -Value $Mode }
    $peers = @{}
    Write-Host "Rooms pair token=$token"
    try {
        foreach ($role in 'host','one') {
            $dir = Join-Path $target $folders[$role]
            $options = @('-batchmode','--no-intro','-monitor','2','-ratlab-silent','-noaudio',
                '-screen-fullscreen','0','-screen-width','640','-screen-height','360','-rooms-probe',$token)
            $options += @('-rooms-case',$Mode)
            $options += @('-logFile',('"{0}"' -f "$target/$token-$role.log"))
            $proc = Start-Process -FilePath "$dir/Rat Game.exe" -WorkingDirectory $dir -ArgumentList $options -WindowStyle Hidden -PassThru
            $peers[$role] = $proc
            $proc.PriorityClass = 'BelowNormal'
            Write-Host "$role PID $($proc.Id)"
        }
        $timer = [Diagnostics.Stopwatch]::StartNew()
        while (!$peers.host.HasExited -or !$peers.one.HasExited) {
            if ($timer.Elapsed.TotalSeconds -ge 455) { throw "Timed out. Check $token-*.log" }
            if (($peers.host.HasExited -and $peers.host.ExitCode) -or ($peers.one.HasExited -and $peers.one.ExitCode) -or
                @(Get-ChildItem -LiteralPath $target -Filter "$token-*-abort" -File).Count) { break }
            Start-Sleep -Milliseconds 400
        }
    } finally {
        if (@($peers.Values | Where-Object { !$_.HasExited }).Count) {
            Set-Content -LiteralPath "$target/$token-abort" -Value abort -ErrorAction Continue
        }
        foreach ($role in $peers.Keys) {
            $proc = $peers[$role]
            $exe = [IO.Path]::GetFullPath((Join-Path $target "$($folders[$role])/Rat Game.exe"))
            if (!$proc.WaitForExit(8500) -and $proc.Path -eq $exe) {
                $proc.Kill()
                $null = $proc.WaitForExit(8500)
            }
            Write-Host "$role exit $($proc.ExitCode)"
        }
        if ($Mode -cin 'shuffled-furniture','reorder-17','reorder-23' -and $peers.Count -eq 2) {
            # Keep the process result even if Unity fails after logging PASS.
            @{ token=$token; host=$peers.host.ExitCode; one=$peers.one.ExitCode } |
                ConvertTo-Json | Set-Content -LiteralPath "$target/$token-exit.json" -Encoding utf8
        }
    }
    if ($peers.Count -ne 2 -or $peers.host.ExitCode -ne 0 -or $peers.one.ExitCode -ne 0) { throw "Rooms pair failed. Check $token-*.log" }
    & "$PSScriptRoot/Check-RoomsEvidence.ps1" -Destination $target -Token $token -PluginVersion $version
    if ($InspectFixtures) {
        Write-Host "Fixtures recorded only. To verify the fix, run Check-FixtureEvidence.ps1 -Destination `"$target`" -Token $token"
    }
}
foreach ($case in 'Bad','BadDrop','Return','Drop') {
    if ($Scenario -in 'Interrupt',$case) { Invoke-RoomsCase ('interrupt-' + $case.ToLowerInvariant()) }
}
if ($Scenario -in 'Interrupt','TerrainReturn') { Invoke-RoomsCase 'interrupt-terrain' }
if ($Scenario -in 'Interrupt','TerrainDrop') { Invoke-RoomsCase 'interrupt-terraindrop' }
if ($Scenario -in 'Capture','CaptureD') { Invoke-RoomsCase 'capture-d' }
if ($Scenario -in 'Capture','CaptureE') { Invoke-RoomsCase 'capture-e' }
if ($Scenario -in 'Capture','CaptureF') { Invoke-RoomsCase 'capture-f' }
if ($Scenario -eq 'CaptureOpen') { Invoke-RoomsCase 'capture-open' }
if ($Scenario -eq 'CaptureDrop') { Invoke-RoomsCase 'capture-drop' }
foreach ($room in 1..6) {
    if ($Scenario -in 'Terrain',"Terrain$room") { Invoke-RoomsCase "terrain-$room" }
    if ($Scenario -in 'ScreenMatrix',"Screen$room" -or ($Scenario -eq 'Screen' -and $room -eq 3)) { Invoke-RoomsCase "screen-$room" }
}
if ($Scenario -eq 'MissingScreen') { Invoke-RoomsCase 'screen-missing' }
if ($Scenario -eq 'MissingScreen6') { Invoke-RoomsCase 'screen-missing-6' }
if ($Scenario -eq 'MapsOnly') { Invoke-RoomsCase 'maps-only' }
if ($Scenario -eq 'Mix') { Invoke-RoomsCase 'mix' }
if ($Scenario -eq 'NativeBell') { Invoke-RoomsCase 'native-bell' }
if ($Scenario -eq 'Reorder') { Invoke-RoomsCase 'reorder' }
if ($Scenario -eq 'ReorderAll') { Invoke-RoomsCase 'reorder-all' }
if ($Scenario -eq 'ReorderTasks') { Invoke-RoomsCase 'reorder-tasks' }
foreach ($room in @(12..18) + @(20..23)) {
    if ($Scenario -eq "Reorder$room") { Invoke-RoomsCase "reorder-$room" }
}
if ($Scenario -eq 'ReorderNew') { Invoke-RoomsCase 'reorder-new' }
if ($Scenario -eq 'ShuffledFurniture') { Invoke-RoomsCase 'shuffled-furniture' }
if ($Scenario -eq 'MissingChallenge') { Invoke-RoomsCase 'missing-challenge' }
if ($Scenario -eq 'Combo') { Invoke-RoomsCase 'combo' }
if ($Scenario -eq 'ComboMissing') { Invoke-RoomsCase 'combo-missing' }
if ($Scenario -eq 'Drawings') { Invoke-RoomsCase 'drawings' }
if ($Scenario -eq 'MissingDrawing') { Invoke-RoomsCase 'missing-drawing' }
if ($Scenario -eq 'GuestMap') { Invoke-RoomsCase 'guest-map' }
if ($Scenario -eq 'MissingGuestMap') { Invoke-RoomsCase 'missing-guest-map' }
if ($Scenario -eq 'PlayerMaps') { Invoke-RoomsCase 'player-maps' }
if ($Scenario -in 'All','Both') { Invoke-RoomsCase 'both' }
if ($Scenario -in 'All','Missing') { Invoke-RoomsCase 'missing' }
if ($Scenario -in 'Trial','Remix') { Invoke-RoomsCase 'remix' }
if ($Scenario -in 'Trial','MissingRemix') { Invoke-RoomsCase 'missing-remix' }
if ($Scenario -in 'Trial','AdvancedConflict') { Invoke-RoomsCase 'advanced-conflict' }
if ($Scenario -in 'Trial','Reconnect') { Invoke-RoomsCase 'reconnect' }
if ($Scenario -match '^[A-F][01]$') { Invoke-RoomsCase ($Scenario.ToLowerInvariant()) }
if ($Scenario -eq 'Matrix') {
    foreach ($case in 'e1','e0','a1','a0','b1','b0','c1','c0','d1','d0','f1','f0') { Invoke-RoomsCase $case }
}
if (!$Run) { Write-Host 'Only files checked. No games launched.' }
