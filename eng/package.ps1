#Requires -Version 7.0
[CmdletBinding()]
param([string]$GameDir = $env:RATLAB_GAME_DIR, [switch]$Offline)

$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    python eng/check.py
    if ($LASTEXITCODE) { throw 'Source check failed.' }
    python guide/build.py
    if ($LASTEXITCODE) { throw 'Guide build failed.' }
    & "$PSScriptRoot/build.ps1" -GameDir $GameDir -Offline:$Offline
    python eng/package.py
    if ($LASTEXITCODE) { throw 'Package check failed.' }
} finally {
    Pop-Location
}
