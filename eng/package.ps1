#Requires -Version 7.0
[CmdletBinding()]
param([string]$GameDir = $env:RATLAB_GAME_DIR, [switch]$Offline)

$ErrorActionPreference = 'Stop'
python -B "$PSScriptRoot/verify.py" --content-only
if ($LASTEXITCODE) { throw 'Project checks failed.' }
node "$PSScriptRoot/../guide/test_score.cjs"
if ($LASTEXITCODE) { throw 'Score checks failed.' }
& "$PSScriptRoot/build.ps1" -GameDir $GameDir -Offline:$Offline
python "$PSScriptRoot/package.py"
if ($LASTEXITCODE) { throw 'Package check failed.' }
