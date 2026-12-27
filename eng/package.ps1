#Requires -Version 7.0
[CmdletBinding()]
param([string]$GameDir = $env:RATLAB_GAME_DIR, [switch]$Offline)

$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    python -B eng/verify.py --content-only
    if ($LASTEXITCODE) { throw 'Project checks failed.' }
    & "$PSScriptRoot/build.ps1" -GameDir $GameDir -Offline:$Offline
    python eng/package.py
    if ($LASTEXITCODE) { throw 'Package check failed.' }
} finally {
    Pop-Location
}
