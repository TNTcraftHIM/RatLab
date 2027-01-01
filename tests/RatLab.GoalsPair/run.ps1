#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Check')]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Check')][switch]$CheckOnly,
    [Parameter(Mandatory,ParameterSetName='Launch')][switch]$Run,
    [ValidateSet('Expanded','Relight','Kick','Kitchen','All')][string]$Scenario = 'Expanded',
    [string]$SourceRoot = "$PSScriptRoot/../..",
    [switch]$Pictures
)
$ErrorActionPreference = 'Stop'
if ($Pictures -and $Scenario -notin 'Expanded','All') { throw 'Alert pictures require Expanded.' }
. "$SourceRoot/tests/RatLab.LocalTrio/TrioPaths.ps1"
$dest = Resolve-TrioDestination $Destination
if (!(Test-Path -LiteralPath "$dest/expanded.json")) { throw 'Expected an expanded goals pair.' }
$previous = $env:RATLAB_GOALS_SCENARIO
try {
    # All remains an alias for callers of the old launcher.
    $env:RATLAB_GOALS_SCENARIO = switch ($Scenario) {
        'Kick' { 'Kick' }
        'Kitchen' { 'Kitchen' }
        'Relight' { 'Relight' }
        default { 'Expanded' }
    }
    Write-Host "GoalsPair scenario=$env:RATLAB_GOALS_SCENARIO"
    & "$SourceRoot/tests/RatLab.LocalPair/run.ps1" -Destination $dest -CheckOnly:(!$Run) -RunGoals:$Run -Pictures:$Pictures
} finally {
    $env:RATLAB_GOALS_SCENARIO = $previous
}
