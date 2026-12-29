#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Prepare')]
param(
    [Parameter(Mandatory)][string]$Package,
    [Parameter(Mandatory,ParameterSetName='Prepare')][string]$Destination,
    [Parameter(ParameterSetName='Prepare')][string]$GameDir = $env:RATLAB_GAME_DIR,
    [Parameter(ParameterSetName='Prepare')][string]$LoaderArchive,
    [Parameter(ParameterSetName='Prepare')][switch]$Goals,
    [Parameter(Mandatory,ParameterSetName='Check')][switch]$CheckPackage
)
$ErrorActionPreference = 'Stop'

# Verify the exact distribution archive. Never extract arbitrary paths from it.
$file = Get-Item -LiteralPath $Package
$manifest = @(Get-Content -LiteralPath (Join-Path $file.DirectoryName 'SHA256SUMS.txt'))
$name = [regex]::Escape($file.Name)
$lines = @($manifest -cmatch "^[a-fA-F0-9]{64}  $name$")
if ($lines.Count -ne 1) { throw 'Expected one checksum for this package.' }
$stream = $file.OpenRead()
try {
    $digest = (Get-FileHash -InputStream $stream).Hash
    if ($digest -ne $lines[0].Substring(0, 64)) { throw 'Release ZIP checksum mismatch.' }
    $stream.Position = 0
    $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Read)
    $plugins = 'API','Config','QoL','Advanced' | ForEach-Object { "BepInEx/plugins/RatLab.$_.dll" }
    $entries = @($zip.Entries | Where-Object { $_.FullName -like 'BepInEx/plugins/*' })
    if ($entries.Count -ne 4 -or @($plugins | Where-Object { $_ -cnotin $entries.FullName }).Count) {
        throw 'Supply the full or update ZIP containing exactly four production plugins.'
    }
    if ($PSCmdlet.ParameterSetName -eq 'Check') { return $digest }

    if (!$IsWindows -or !$GameDir) { throw 'Use Windows and set RATLAB_GAME_DIR or pass -GameDir.' }
    $repo = (Resolve-Path -LiteralPath "$PSScriptRoot/../..").Path
    $game = (Resolve-Path -LiteralPath $GameDir).Path.TrimEnd('\')
    $dest = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
    if ($Goals) {
        . "$PSScriptRoot/../RatLab.LocalTrio/TrioPaths.ps1"
        $dest = Resolve-TrioDestination $Destination
        if (Test-Path -LiteralPath (Resolve-TrioDestination "$dest.goals")) { throw 'Choose a new goals build directory.' }
    }
    if ((Test-Path -LiteralPath $dest) -or $dest.StartsWith("$game\", [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Choose a new directory outside the game installation.'
    }
    $parts = 'Rat Game.exe','UnityPlayer.dll','UnityCrashHandler64.exe','Rat Game_Data','D3D12','MonoBleedingEdge'
    foreach ($part in $parts) {
        if (!(Test-Path -LiteralPath "$game/$part")) { throw "Missing game component: $part" }
    }
    $assembly = 'Rat Game_Data/Managed/Assembly-CSharp.dll'
    $stock = (Get-FileHash -LiteralPath "$game/$assembly").Hash
    if ($stock -ne '4D2DE415AB31946950F56421CBDE094F543128F13DD0E410EBB43CC107D5025A') {
        throw 'This fixture targets the original managed assembly from Build 27255890.'
    }

    $props = ([xml](Get-Content -LiteralPath "$repo/Directory.Build.props" -Raw)).Project.PropertyGroup
    $assemblyVersion = [version]$props.Version
    if ($assemblyVersion.Revision -lt 0) { $assemblyVersion = [version]"$assemblyVersion.0" }
    $loader = "$repo/.deps/BepInEx_win_x64_$($props.BepInExVersion).zip"
    if ($LoaderArchive) { & "$repo/eng/prepare.ps1" -Archive $LoaderArchive }
    if (!(Test-Path -LiteralPath $loader)) { throw 'Run eng/prepare.ps1 first or supply -LoaderArchive.' }
    if ((Get-FileHash -LiteralPath $loader).Hash -ne $props.BepInExSha256) { throw 'Unverified loader.' }
    $build = @("-p:GoalsPair=$($Goals.IsPresent)")
    if ($Goals) { $build += '--artifacts-path',"$dest.goals" }
    & dotnet build "$PSScriptRoot/RatLab.LocalPair.csproj" -c Release --nologo -m:1 -p:UseSharedCompilation=false "-p:GameDir=$game" @build
    if ($LASTEXITCODE) { throw 'Local probe build failed.' }

    $probe = 'RatLab.LocalPair.dll'
    $dll = if ($Goals) { "$dest.goals/bin/RatLab.LocalPair/release/$probe" } else { "$PSScriptRoot/bin/Release/netstandard2.1/$probe" }
    $hashes = @{
        'Rat Game.exe' = (Get-FileHash -LiteralPath "$game/Rat Game.exe").Hash
        $assembly = $stock
        "BepInEx/plugins/$probe" = (Get-FileHash -LiteralPath $dll).Hash
    }
    # A missing bootstrapper would start an ordinary game without the isolation patches.
    $bootstrap = [IO.Compression.ZipFile]::OpenRead($loader)
    try {
        $bootFiles = @($bootstrap.Entries | Where-Object { $_.FullName -match '^(winhttp\.dll|doorstop_config\.ini|BepInEx/core/[^/]+\.dll)$' })
        foreach ($entry in $entries + $bootFiles) {
            $data = $entry.Open()
            try { $hashes[$entry.FullName] = (Get-FileHash -InputStream $data).Hash }
            finally { $data.Dispose() }
        }
    } finally { $bootstrap.Dispose() }
    New-Item -ItemType Directory -Path $dest | Out-Null
    foreach ($role in 'host','one') {
        $copy = (New-Item -ItemType Directory -Path "$dest/$role").FullName
        [IO.Compression.ZipFile]::ExtractToDirectory($loader, $copy)
        New-Item -ItemType Directory -Path "$copy/BepInEx/plugins","$copy/BepInEx/config" -Force | Out-Null
        foreach ($entry in $entries) {
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $copy $entry.FullName))
        }
        Copy-Item -LiteralPath $dll -Destination "$copy/BepInEx/plugins"
        foreach ($plugin in $plugins + "BepInEx/plugins/$probe") {
            $actual = [Reflection.AssemblyName]::GetAssemblyName("$copy/$plugin")
            if ($actual.Version -ne $assemblyVersion -or $actual.Name -cne [IO.Path]::GetFileNameWithoutExtension($plugin)) {
                throw "Expected $plugin from version $($props.Version), found $actual"
            }
        }
        foreach ($part in $parts) {
            Copy-Item -LiteralPath "$game/$part" -Destination $copy -Recurse
        }
        Copy-Item -LiteralPath "$PSScriptRoot/$role.ini.example" -Destination "$copy/BepInEx/config/ratlab.advanced.cfg"
        Set-Content -LiteralPath "$copy/.probe" -Value $role -Encoding ascii
    }
    # Written last so a partial copy cannot be run.
    $manifest = @{ package = $file.Name; sha256 = $digest; pluginVersion = $props.Version; hashes = $hashes }
    if ($Goals) { $manifest.scope = 'Expanded26' }
    $manifest | ConvertTo-Json | Set-Content -LiteralPath "$dest/pair.json" -Encoding utf8
    Write-Host "Prepared $($file.Name) plugins=$($props.Version) SHA256=$digest"
} finally {
    if ($zip) { $zip.Dispose() }
    $stream.Dispose()
}
