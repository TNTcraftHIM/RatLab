#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^rooms17_[a-f0-9]{32}$')][string]$Token,
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$PluginVersion
)
$ErrorActionPreference = 'Stop'
$target = (Resolve-Path -LiteralPath $Destination).Path
if (!$PSBoundParameters.ContainsKey('PluginVersion')) {
    $PluginVersion = (Get-Content -LiteralPath "$target/rooms-pair.json" -Raw | ConvertFrom-Json).pluginVersion
    if (!$PluginVersion) { throw 'Supply -PluginVersion for standalone log checks.' }
}
. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
Assert-RatLabVersion $PluginVersion
$mode = (Get-Content -LiteralPath "$target/$Token-permit" -Raw).Trim()
if ($mode.StartsWith('interrupt-')) {
    & "$PSScriptRoot/Check-InterruptEvidence.ps1" -Destination $target -Token $Token -PluginVersion $PluginVersion
    return
}
& "$PSScriptRoot/Check-ComboEvidence.ps1" -Destination $target -Token $Token -PluginVersion $PluginVersion
