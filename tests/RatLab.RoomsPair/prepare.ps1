#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Prepare')]
param(
    [Parameter(Mandatory)][string]$Package,
    [Parameter(Mandatory,ParameterSetName='Prepare')][string]$Destination,
    [Parameter(ParameterSetName='Prepare')][string]$GameDir = $env:RATLAB_GAME_DIR,
    [Parameter(ParameterSetName='Prepare')][string]$LoaderArchive,
    [Parameter(ParameterSetName='Prepare')][switch]$WithoutAdvanced,
    [Parameter(Mandatory,ParameterSetName='Check')][switch]$CheckPackage
)
$ErrorActionPreference = 'Stop'

# 两个发布包必须来自同一版。直接使用六件包的地图 DLL，不拿本地重新编译的模块代替。
$pair = "$PSScriptRoot/../RatLab.LocalPair"
$release = Get-Item -LiteralPath $Package
$versionText = ([xml](Get-Content -LiteralPath "$PSScriptRoot/../../Directory.Build.props" -Raw)).Project.PropertyGroup.Version
$stem = 'RatLab-v' + ([version]$versionText).Build
if ($release.Name -cne "$stem-Update.zip") { throw "Expected $stem-Update.zip." }
$baseDigest = & "$pair/prepare.ps1" -Package $release.FullName -CheckPackage
$maps = Get-Item -LiteralPath (Join-Path $release.DirectoryName "$stem-WithMaps-Update.zip")
$name = [regex]::Escape($maps.Name)
$expected = @(Get-Content -LiteralPath (Join-Path $release.DirectoryName 'SHA256SUMS.txt') |
    Where-Object { $_ -cmatch "^[0-9a-fA-F]{64}  $name$" })
$base = $zip = $null
$stream = $maps.OpenRead()
try {
    $digest = (Get-FileHash -InputStream $stream).Hash
    if ($expected.Count -ne 1 -or $digest -ne $expected[0].Substring(0,64)) { throw 'Maps release checksum mismatch.' }
    $stream.Position = 0
    $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Read)
    $base = [IO.Compression.ZipFile]::OpenRead($release.FullName)
    $entries = @($zip.Entries | Where-Object FullName -Like 'BepInEx/plugins/*')
    $mapBytes = @{}
    if ($entries.Count -ne 6) { throw 'Expected the six-module release.' }
    foreach ($module in 'API','Config','Advanced','QoL','MapLoader','Rooms') {
        $key = "BepInEx/plugins/RatLab.$module.dll"
        if ($key -cnotin $entries.FullName) { throw "Missing $key in maps package." }
        $data = $zip.GetEntry($key).Open()
        try {
            if ($module -in 'MapLoader','Rooms') {
                $bytes = [IO.MemoryStream]::new()
                try { $data.CopyTo($bytes); $mapBytes[$module] = $bytes.ToArray() }
                finally { $bytes.Dispose() }
            } else {
                $other = $base.GetEntry($key).Open()
                try {
                    if ((Get-FileHash -InputStream $data).Hash -cne (Get-FileHash -InputStream $other).Hash) {
                        throw "Different $module DLL in the two releases."
                    }
                } finally { $other.Dispose() }
            }
        } finally { $data.Dispose() }
    }
} finally {
    if ($base) { $base.Dispose() }
    if ($zip) { $zip.Dispose() }
    $stream.Dispose()
}
if ($CheckPackage) {
    Write-Host "Verified $($release.Name) $baseDigest and $($maps.Name) $digest"
    return
}
if (!$IsWindows -or !$GameDir) { throw 'Use Windows and set RATLAB_GAME_DIR or pass -GameDir.' }
. "$PSScriptRoot/../RatLab.LocalTrio/TrioPaths.ps1"
$dest = Resolve-TrioDestination $Destination
$game = (Resolve-Path -LiteralPath $GameDir).Path.TrimEnd('\')
if ((Test-Path -LiteralPath $dest) -or $dest.StartsWith("$game\", [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose a new directory outside the game installation.'
}
foreach ($name in 'Rat Game_Data','D3D12','MonoBleedingEdge') {
    $inputDir = Get-Item -LiteralPath "$game/$name"
    if (($inputDir.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        @(Get-ChildItem -LiteralPath $inputDir.FullName -Recurse -Force -Attributes ReparsePoint).Count) {
        throw "Unexpected link in game input: $name"
    }
}

# Reuse the exact release, loader and clean game checks for the two complete endpoints.
& "$pair/prepare.ps1" -Package $Package -Destination $dest -GameDir $game -LoaderArchive $LoaderArchive
& "$pair/run.ps1" -Destination $dest -CheckOnly
$manifest = Get-Content -LiteralPath "$dest/pair.json" -Raw | ConvertFrom-Json -AsHashtable
if ($manifest.sha256 -cne $baseDigest -or $manifest.pluginVersion -cne $versionText) { throw 'Base package changed while preparing.' }
$version = [version]$manifest.pluginVersion
if ($version.Revision -lt 0) { $version = [version]"$version.0" }
$hashes = $manifest.hashes
$modules = 'RatLab.MapLoader','RatLab.Rooms','RatLab.RoomsPair'
& dotnet build "$PSScriptRoot/RatLab.RoomsPair.csproj" -c Release --nologo -m:1 -p:UseSharedCompilation=false -p:NuGetAudit=false "-p:GameDir=$game" --artifacts-path "$dest/build" --source $PSScriptRoot
if ($LASTEXITCODE) { throw 'RoomsPair probe build failed.' }
foreach ($module in $mapBytes.Keys) {
    $output = (New-Item -ItemType Directory -Path "$dest/build/bin/RatLab.$module/release").FullName
    [IO.File]::WriteAllBytes("$output/RatLab.$module.dll", $mapBytes[$module])
}
foreach ($name in $modules) {
    $file = "$dest/build/bin/$name/release/$name.dll"
    $actual = [Reflection.AssemblyName]::GetAssemblyName($file)
    if ($actual.Version -ne $version -or $actual.Name -cne $name) { throw "Wrong assembly: $actual" }
    $hashes["BepInEx/plugins/$name.dll"] = (Get-FileHash -LiteralPath $file).Hash
}
foreach ($part in 'UnityPlayer.dll','UnityCrashHandler64.exe','Rat Game_Data/Managed/SokLoc.dll') {
    $hashes[$part] = (Get-FileHash -LiteralPath "$game/$part").Hash
}

# Archive the original probe and settings outside the plugin paths of these fresh copies.
$inputs = (New-Item -ItemType Directory -Path "$dest/build/input").FullName
foreach ($fixture in 'First.room','Second.room','ScreenedHatch.room','SplitDining.room') {
    Copy-Item -LiteralPath "$PSScriptRoot/Maps/$fixture" -Destination $inputs
}
$old = 'BepInEx/plugins/RatLab.LocalPair.dll'
foreach ($role in 'host','one') {
    $dir = Join-Path $dest $role
    if ((Get-FileHash -LiteralPath "$dir/$old").Hash -ne $hashes[$old]) { throw "Unexpected pair probe in $role" }
    Move-Item -LiteralPath "$dir/$old" -Destination "$inputs/$role-LocalPair.dll"
    Move-Item -LiteralPath "$dir/BepInEx/config/ratlab.advanced.cfg" -Destination "$inputs/$role-advanced.cfg"
    if ($WithoutAdvanced) {
        $plugin = 'BepInEx/plugins/RatLab.Advanced.dll'
        if ((Get-FileHash -LiteralPath "$dir/$plugin").Hash -cne $hashes[$plugin]) { throw 'Unexpected Advanced binary.' }
        Move-Item -LiteralPath "$dir/$plugin" -Destination "$inputs/$role-Advanced.dll"
    } else {
        Set-Content -LiteralPath "$dir/BepInEx/config/ratlab.advanced.cfg" -Encoding ascii -Value @('[Match]','Enabled = false','Tasks = false')
    }
    foreach ($name in $modules) {
        Copy-Item -LiteralPath "$dest/build/bin/$name/release/$name.dll" -Destination "$dir/BepInEx/plugins"
    }
}
$hashes.Remove($old)
Move-Item -LiteralPath "$dest/pair.json" -Destination "$inputs/pair.json"
if ($WithoutAdvanced) {
    $hashes.Remove('BepInEx/plugins/RatLab.Advanced.dll')
} else {
    Copy-Item -LiteralPath "$dest/one" -Destination "$dest/missing" -Recurse
    Move-Item -LiteralPath "$dest/missing/BepInEx/plugins/RatLab.Rooms.dll" -Destination $inputs
}
foreach ($role in 'host','one') {
    Set-Content -LiteralPath "$dest/$role/BepInEx/config/ratlab.rooms.cfg" -Encoding ascii -Value @(
        '[Match]','Mode = 0','Room = 0','Layout = 0','Drawing = 0','Screen = 0')
}
$manifest.scope = 'RatLab.RoomsPair'
$manifest.withoutAdvanced = $WithoutAdvanced.IsPresent
$manifest.basePackage = $manifest.package
$manifest.baseSha256 = $baseDigest
$manifest.package = $maps.Name
$manifest.sha256 = $digest
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$dest/rooms-pair.json" -Encoding utf8
$check = if ($WithoutAdvanced) { 'MapsOnly' } else { 'All' }
& "$PSScriptRoot/run.ps1" -Destination $dest -Scenario $check -CheckOnly
