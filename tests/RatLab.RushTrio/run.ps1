#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Check')]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Check')][switch]$CheckOnly,
    [Parameter(Mandatory,ParameterSetName='Launch')][switch]$Run,
    [string]$SourceRoot = "$PSScriptRoot/../.."
)
$ErrorActionPreference = 'Stop'
$origin = (Resolve-Path -LiteralPath "$SourceRoot/tests/RatLab.LocalTrio").Path
. "$origin/TrioPaths.ps1"
$dest = Resolve-TrioDestination $Destination
$root = Resolve-TrioDestination "$dest.rush"
$trio = "$root/tests/RatLab.LocalTrio"
if (@(Get-ChildItem -LiteralPath $root -Recurse -Force -Attributes ReparsePoint).Count) {
    throw 'Unexpected linked files in the staging directory.'
}
$check = (Get-Content -LiteralPath "$root/validator.txt" -Raw).Trim()
if ($check -cnotin 'Check-GuestEvidence.ps1','Check-TrioEvidence.ps1') { throw 'Unknown RushTrio mode.' }
foreach ($file in 'run.ps1','TrioPaths.ps1','Check-TrioEvidence.ps1','Check-PullMotion.ps1') {
    $expected = switch ($file) {
        'Check-TrioEvidence.ps1' { "$PSScriptRoot/$check" }
        'Check-PullMotion.ps1' { "$PSScriptRoot/$file" }
        default { "$origin/$file" }
    }
    if ((Get-FileHash -LiteralPath "$trio/$file").Hash -cne (Get-FileHash -LiteralPath $expected).Hash) {
        throw "Staged verification script changed. Prepare a new copy for $file."
    }
}
Write-Host "RushTrio evidence script $check"
if ($Run) { & "$trio/run.ps1" -Destination $dest -Run }
else { & "$trio/run.ps1" -Destination $dest -CheckOnly }
