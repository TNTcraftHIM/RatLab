#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Check')]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Check')][switch]$CheckOnly,
    [Parameter(Mandatory,ParameterSetName='Launch')][switch]$Run,
    [ValidateSet('Native','Expanded','Candles','Pour','Sinks','All')][string]$Scenario = 'All',
    [string]$SourceRoot = "$PSScriptRoot/../.."
)
$ErrorActionPreference = 'Stop'
. "$SourceRoot/tests/RatLab.LocalTrio/TrioPaths.ps1"
$dest = Resolve-TrioDestination $Destination
if (!(Test-Path -LiteralPath "$dest/expanded.json")) { throw 'Expected an expanded goals pair.' }
$previous = $env:RATLAB_GOALS_SCENARIO
try {
    $cases = if ($Scenario -eq 'All' -and $Run) { 'Native','Expanded' } else { $Scenario }
    foreach ($case in $cases) {
        $env:RATLAB_GOALS_SCENARIO = $case
        Write-Host "GoalsPair scenario=$case"
        & "$SourceRoot/tests/RatLab.LocalPair/run.ps1" -Destination $dest -CheckOnly:(!$Run) -RunGoals:$Run
    }
} finally {
    $env:RATLAB_GOALS_SCENARIO = $previous
}
