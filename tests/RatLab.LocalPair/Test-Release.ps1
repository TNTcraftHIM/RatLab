#Requires -Version 7.0
# The packaging tests in eng/test_package.py exercise the same naming contract.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Release.ps1"
foreach ($case in @(
    @('0.0.39','v39'), @('0.1.0','v0.1.0'), @('1.0.0','v1.0.0'),
    @('1.2.39','v1.2.39'), @('0.39.0','v0.39.0')
)) {
    if ((Get-RatLabReleaseName $case[0]) -cne "RatLab-$($case[1])-WithMaps.zip") {
        throw "Wrong ZIP name for $($case[0])."
    }
}
foreach ($value in $null,'','0.0.0','v39','1.0','0.0.39.0','0.01.0','0.0.65535','1.0.0-rc','1.0.0+test','1.２.0',"1.0.0`n") {
    try { $null = Get-RatLabReleaseName $value }
    catch {
        if ($_.Exception.Message.StartsWith('Invalid Rat Lab release version:')) { continue }
        throw
    }
    throw "Accepted invalid release version '$value'."
}
Write-Host 'Checked release names for legacy and three-part versions.'
