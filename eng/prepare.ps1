#Requires -Version 7.0
[CmdletBinding()]
param([string]$Archive)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$deps = Join-Path $root '.deps'
$props = ([xml](Get-Content -LiteralPath "$root/Directory.Build.props" -Raw)).Project.PropertyGroup
$version = $props.BepInExVersion
$asset = "BepInEx_win_x64_$version.zip"
$expected = $props.BepInExSha256
New-Item -ItemType Directory -Path $deps -Force | Out-Null
if (!$Archive) {
    $Archive = Join-Path $deps $asset
    if (!(Test-Path -LiteralPath $Archive)) {
        Invoke-WebRequest "https://github.com/BepInEx/BepInEx/releases/download/v$version/$asset" -OutFile $Archive
    }
}
if ((Get-FileHash -LiteralPath $Archive -Algorithm SHA256).Hash -ne $expected) {
    throw 'BepInEx archive checksum mismatch. Check the official release before continuing.'
}
# Pack from the verified archive, never from a user's live game directory.
$source = (Resolve-Path -LiteralPath $Archive).Path
$cached = Join-Path $deps $asset
if ($source -ne $cached) { Copy-Item -LiteralPath $source -Destination $cached -Force }
[IO.Compression.ZipFile]::ExtractToDirectory($cached, $deps, $true)
Write-Host "BepInEx $version verified and extracted into .deps."
