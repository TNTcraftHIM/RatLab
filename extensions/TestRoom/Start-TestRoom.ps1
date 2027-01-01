#Requires -Version 5.1
[CmdletBinding(DefaultParameterSetName='Launch')]
param(
    [string]$Destination,
    [Parameter(ParameterSetName='Check')][switch]$CheckOnly,
    [Parameter(ParameterSetName='Test')][switch]$SelfTest,
    [Parameter(ParameterSetName='Test')]
    [ValidateSet('Core','Rats','Chefs','Tasks','Maps','Sweep')]
    [string]$Group = 'Core'
)
$ErrorActionPreference = 'Stop'
$errorLog = $null
trap {
    if ($PSCmdlet.ParameterSetName -eq 'Launch') {
        $message = "测试房未启动。$($_.Exception.Message)"
        if ($errorLog) {
            Set-Content -LiteralPath $errorLog -Value "$(Get-Date -Format s) $message" -Encoding UTF8 -ErrorAction SilentlyContinue
        }
        Write-Host $message -ForegroundColor Yellow
        $null = Read-Host '按回车关闭窗口'
    }
    break
}
if ($PSCmdlet.ParameterSetName -eq 'Test' -and !$SelfTest) { throw '请将 -Group 与 -SelfTest 一起使用。' }
if ($env:OS -ne 'Windows_NT') { throw '测试房需要 Windows。' }
if (!$Destination) { $Destination = $PSScriptRoot }
$dir = (Resolve-Path -LiteralPath $Destination).Path
$parts = $dir -split '[\\/]'
if ($parts -notcontains '.ratlab-local' -or $parts -contains 'steamapps' -or
    (Get-Content -LiteralPath "$dir/.ratlab-test-room" -Raw).Trim() -cne 'Rat Lab test room' -or
    (Test-Path -LiteralPath "$dir/.ratlab-solo") -or (Test-Path -LiteralPath "$dir/.probe") -or
    (Test-Path -LiteralPath "$dir/.qa-empty-profile")) {
    throw '请使用独立测试房副本，不能混用练习房、联机探针或已有存档。'
}
for ($parent = [IO.DirectoryInfo]::new($dir); $parent; $parent = $parent.Parent) {
    if ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "副本路径含有目录链接：$parent" }
}
if (Get-ChildItem -LiteralPath $dir -Recurse -Force -Attributes ReparsePoint) {
    throw '副本内含文件或目录链接，请重新准备独立副本。'
}
$errorLog = Join-Path $dir 'start-error.log'
$record = Get-Content -LiteralPath "$dir/test-room.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$plugin = 'BepInEx/plugins/RatLab.TestRoom.dll'
$files = @('Rat Game.exe','UnityPlayer.dll','Rat Game_Data/Managed/Assembly-CSharp.dll','winhttp.dll',
    'doorstop_config.ini',$plugin,'Start-TestRoom.ps1')
$files += @($record.hashes.PSObject.Properties.Name -cmatch '^BepInEx/core/[A-Za-z0-9_.-]+\.dll$')
if ('BepInEx/core/BepInEx.Preloader.dll' -cnotin $files -or 'BepInEx/core/BepInEx.dll' -cnotin $files -or
    @(Get-ChildItem -LiteralPath "$dir/BepInEx/plugins" -File -Force -Recurse -Filter '*.dll').Count -ne 1) {
    throw '请检查加载器，plugins 目录内只应有 RatLab.TestRoom.dll。'
}
foreach ($name in $files) {
    if ((Get-FileHash -LiteralPath (Join-Path $dir $name)).Hash -cne $record.hashes.$name) {
        throw "文件校验失败，请重新准备副本。$name"
    }
}
Write-Host "Verified Test Room $($record.version) at $dir"
if ($CheckOnly) { return }
$options = @('--no-intro','-ratlab-test-room','-monitor','2','-ratlab-silent','-noaudio',
    '-screen-fullscreen','0','-screen-width','1600','-screen-height','900')
$log = 'test-room.log'
if ($SelfTest) {
    $suffix = $Group.ToLowerInvariant()
    $Group = [CultureInfo]::InvariantCulture.TextInfo.ToTitleCase($suffix)
    $options += '-ratlab-test-room-check'
    if ($Group -ne 'Core') { $options += "-ratlab-test-room-check-$suffix" }
    $log = "test-room-check-$suffix-" + [guid]::NewGuid().ToString('N') + '.log'
}
$options += '-logFile',$log
$launch = @{ FilePath = "$dir/Rat Game.exe"; WorkingDirectory = $dir; ArgumentList = $options }
$project = [regex]::Escape(($dir -split '\\[.]ratlab-local\\', 2)[0])
$first = $false
$gate = [Threading.Mutex]::new($false, 'Local\RatLab.TestRoom.Start', [ref]$first)
try {
    if (!$first) { throw '正在启动测试房，请稍候。' }
    foreach ($instance in Get-Process -Name 'Rat Game' -ErrorAction SilentlyContinue) {
        if ($SelfTest) { throw '自检需要独占游戏，请等其他 Rat Game 进程退出。' }
        if (!$instance.Path) { throw '无法确认已运行的 Rat Game 来源，请先正常退出游戏。' }
        $other = Split-Path -LiteralPath $instance.Path
        if ($other -eq $dir) { throw '测试房已打开，请用 Alt + Tab 切回游戏。' }
        if ($other -match "^$project\\(?:[.]ratlab-local|[.]artifacts)\\" -and
            ($other -split '\\') -notcontains 'steamapps' -and
            (Test-Path -LiteralPath "$other/.probe" -PathType Leaf) -and
            (Get-Content -LiteralPath "$other/.probe" -Raw).Trim() -cin 'host','one','two') { continue }
        throw '已有 Rat Game 在运行，请先正常退出再打开测试房。'
    }
    if ($SelfTest) { $game = Start-Process @launch -WindowStyle Hidden -PassThru }
    else { Start-Process @launch }
} finally {
    $gate.Dispose()
}
if ($SelfTest) {
    $path = Join-Path $dir $log
    if (!$game.WaitForExit(300000)) { throw "Test Room $Group check timed out. Inspect $path" }
    if ($game.ExitCode -ne 0 -or !(Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Test Room $Group check failed (exit $($game.ExitCode)). Inspect $path"
    }
    $markers = @(Select-String -LiteralPath $path -CaseSensitive -Pattern '\bTEST ROOM (?:CHECK GROUP|CHECKS COMPLETE|FAIL) .+$' |
        ForEach-Object { $_.Matches[0].Value.TrimEnd() } | Select-Object -Unique)
    if ($markers.Count -ne 2 -or $markers[0] -cne "TEST ROOM CHECK GROUP $Group" -or
        $markers[1] -cne 'TEST ROOM CHECKS COMPLETE failures=0') {
        throw "Missing or inconsistent Test Room $Group results. Inspect $path"
    }
    Write-Host "Test Room $Group checks passed. $path"
}
