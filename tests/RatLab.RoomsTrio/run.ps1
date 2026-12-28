#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Check')]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Check')][switch]$CheckOnly,
    [Parameter(ParameterSetName='Launch',Mandatory)][switch]$Run
)
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/../RatLab.LocalTrio/run.ps1" -Scenario Rooms @PSBoundParameters
