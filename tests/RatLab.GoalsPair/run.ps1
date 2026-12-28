#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Check')]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Check')][switch]$CheckOnly,
    [Parameter(Mandatory,ParameterSetName='Launch')][switch]$Run,
    [string]$SourceRoot = "$PSScriptRoot/../.."
)
$ErrorActionPreference = 'Stop'
. "$SourceRoot/tests/RatLab.LocalTrio/TrioPaths.ps1"
$dest = Resolve-TrioDestination $Destination
if (!(Test-Path -LiteralPath "$dest/expanded.json")) { throw 'Expected an expanded goals pair.' }
& "$SourceRoot/tests/RatLab.LocalPair/run.ps1" -Destination $dest -CheckOnly:(!$Run) -RunGoals:$Run
