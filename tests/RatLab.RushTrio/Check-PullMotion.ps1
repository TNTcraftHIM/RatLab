#Requires -Version 7.0
# Shared by the guest and host validations, only on the actual chef's process.
param([Parameter(Mandatory)][string[]]$Lines, [Parameter(Mandatory)][int]$Sign)
$ErrorActionPreference = 'Stop'
function Read-PullNumber([string]$value) {
    [double]::Parse($value.Replace(',','.'), [Globalization.CultureInfo]::InvariantCulture)
}
foreach ($rule in 'smooth ten degree turn is retained','native controller sensitivity available','native look countersteers the held turn') {
    if (@($Lines -cmatch " OK $rule$").Count -ne 1) { throw "Missing chef check $rule" }
}
$impulse = @($Lines -cmatch ' impulse sample=')
if ($impulse.Count -ne 1 -or
    $impulse[0] -cnotmatch ' sample=([0-9.,]+) turn=([0-9.,]+) body=([0-9.,]+) eye=([0-9.,]+) peakSpeed=([0-9.,]+)$' -or
    (Read-PullNumber $Matches[1]) -lt .1 -or (Read-PullNumber $Matches[1]) -ge .12 -or
    (Read-PullNumber $Matches[2]) -lt 5 -or (Read-PullNumber $Matches[2]) -gt 6.5 -or
    [math]::Abs((Read-PullNumber $Matches[3]) - 10) -gt .35 -or [math]::Abs((Read-PullNumber $Matches[4]) - 10) -gt .5 -or
    (Read-PullNumber $Matches[5]) -lt 2.25 -or (Read-PullNumber $Matches[5]) -gt 2.65) {
    throw 'Unexpected rise, retained heading or lateral speed'
}
$correction = @($Lines -cmatch ' correction input=')
if ($correction.Count -ne 1 -or
    $correction[0] -cnotmatch ' input=(-?[0-9.,]+) bodyError=([0-9.,]+) eyeError=([0-9.,]+) held=True$' -or
    (Read-PullNumber $Matches[1]) * $Sign -ge 0 -or (Read-PullNumber $Matches[2]) -gt .45 -or
    (Read-PullNumber $Matches[3]) -gt .5) { throw 'Bad manual look correction' }
