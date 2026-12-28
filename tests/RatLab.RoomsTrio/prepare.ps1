#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Prepare')]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory,ParameterSetName='Prepare')][string]$Package,
    [Parameter(Mandatory,ParameterSetName='Build')][switch]$BuildOnly,
    [string]$GameDir = $env:RATLAB_GAME_DIR
)
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot/../RatLab.LocalTrio/prepare.ps1" -Scenario Rooms @PSBoundParameters
