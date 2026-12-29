#Requires -Version 7.0
[CmdletBinding()]
param([string]$GameDir = $env:RATLAB_GAME_DIR, [switch]$Offline)

$ErrorActionPreference = 'Stop'
python -B "$PSScriptRoot/package.py" --check-inputs
if ($LASTEXITCODE) { throw 'Check cached archives with ./eng/prepare.ps1 -ForPackage before packaging.' }
python -B "$PSScriptRoot/verify.py" --content-only
if ($LASTEXITCODE) { throw 'Project checks failed.' }
node "$PSScriptRoot/../guide/test_score.cjs"
if ($LASTEXITCODE) { throw 'Score checks failed.' }
node "$PSScriptRoot/install-card/check-files.test.mjs"
if ($LASTEXITCODE) { throw 'Offline file check tests failed.' }
& "$PSScriptRoot/build.ps1" -GameDir $GameDir -IncludeRooms -Offline:$Offline
python -B "$PSScriptRoot/package.py"
if ($LASTEXITCODE) { throw 'Package check failed.' }
python -B "$PSScriptRoot/install_card.py"
if ($LASTEXITCODE) { throw 'Bundle built. Do not share a previous file check page. Rerun eng/install_card.py and check this ZIP.' }
