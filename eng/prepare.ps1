#Requires -Version 7.0
[CmdletBinding()]
param([string]$Archive)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$deps = Join-Path $root '.deps'
$asset = 'BepInEx_win_x64_5.4.23.5.zip'
$expected = '82F9878551030F54657792C0740D9D51A09500EEAE1FBA21106B0C441E6732C4'
New-Item -ItemType Directory -Path $deps -Force | Out-Null
if (!$Archive) {
    $Archive = Join-Path $deps $asset
    if (!(Test-Path -LiteralPath $Archive)) {
        Invoke-WebRequest "https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.5/$asset" -OutFile $Archive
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
Write-Host 'BepInEx 5.4.23.5 verified and extracted into .deps.'
