#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Check')]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Check')][switch]$CheckOnly,
    [Parameter(ParameterSetName='Launch',Mandatory)][switch]$Run,
    [string]$SourceRoot="$PSScriptRoot/../.."
)
$ErrorActionPreference = 'Stop'
$null = $PSBoundParameters.Remove('SourceRoot')
& "$SourceRoot/tests/RatLab.LocalTrio/run.ps1" -Scenario Meal @PSBoundParameters
