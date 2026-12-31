#Requires -Version 7.0
# Work on generated samples or scratch copies, never on the original logs.
param([Parameter(Mandatory)][ValidateSet('Cards','Props','Spirit','Angel','Care','LastDraw')][string]$Scenario)
. "$PSScriptRoot/TrioPaths.ps1"
$checker = "$PSScriptRoot/Check-$($Scenario)Evidence.ps1"
$tag = $Scenario.ToLowerInvariant()
$work = Resolve-TrioDestination "$PSScriptRoot/../../.artifacts/evidence53/$tag"
$dir = Join-Path $work ([guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $dir -Force
$version = Get-RatLabVersion
$roles = 'host','one','two'
$count = 0
$synthetic = !$Token
if ($synthetic) {
    $Token = 'trio17_' + [guid]::NewGuid().ToString('N')
    @{ scope='RatLab.LocalTrio'; scenario=$Scenario; pluginVersion=$version; package=(Get-RatLabReleaseName $version)
        sha256=('A'*64); guestChef=$false; maps=$false } | ConvertTo-Json | Set-Content -LiteralPath "$dir/trio.json" -Encoding utf8
    Set-Content -LiteralPath "$dir/$Token-permit" -Value 'plain' -Encoding ascii
    Set-Content -LiteralPath "$dir/SYNTHETIC.txt" -Value "Offline $Scenario samples. No gameplay." -Encoding utf8
} else {
    $source = Resolve-TrioDestination $Destination
    & $checker -Destination $source -Token $Token | Out-Null
    foreach ($file in 'trio.json',"$Token-permit","$Token-host.log","$Token-one.log","$Token-two.log") {
        Copy-Item -LiteralPath "$source/$file" -Destination $dir
    }
}
function New-SeatHeader {
    "boot token=$Token batch=True loopback=127.0.0.1:27841"
    'OK exact plugin set and version','OK no ritual scaling setting is bound','OK role cage check defaults on and follows the host fixture','OK v53 wire sizes'
    if ($Scenario -ceq 'Props') { 'OK props request=52 bowl=23' }
    'channel=ratlab.advanced.v53 payload=383 frame=379 report=32 cast=40 action=5 aimed=8 tuning=67 sight=29'
    "plugins=$version maps=False MVID=$('a'*32),$('b'*32),$('c'*32),$('d'*32)"
    'profile stage=baseline saveHook=True isolated=True lookups=1/1 blocked=0','OK baseline native profile isolated'
    'voice stage=boot mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False'
    'OK Steam disabled','OK NGO loopback start','OK correct lobby role'
}
function Complete-SeatSample([string]$Role, [string[]]$Lines, [int]$Rounds) {
    $Lines += 'OK no NGO bindings after disconnect','profile stage=exit saveHook=True isolated=True lookups=3/2 blocked=1',
        'OK exit native profile isolated'
    $Lines += "PASS checks=$(@($Lines -cmatch '^OK ').Count) $tag=$Rounds voice=Disabled"
    $time = 0
    foreach ($line in $Lines) { "[Trio17] $Role t=$((++$time)).000 $line" }
}
function Invoke-SeatCheck {
    & $checker -Destination $dir -Token $Token | Out-Null
}
function Test-SeatRejection([string[]]$Role, [string]$Pattern, [string]$Replacement, [string]$Reason) {
    # Mutating all copies of a shared event also exercises the rule itself, beyond peer agreement.
    $original = @{}
    try {
        foreach ($seat in $Role) {
            $file = "$dir/$Token-$seat.log"
            $original[$file] = [IO.File]::ReadAllText($file)
            $changed = [regex]::new($Pattern).Replace($original[$file],$Replacement,1)
            if ($changed -ceq $original[$file]) { throw "No change for $seat $Pattern" }
            [IO.File]::WriteAllText($file,$changed)
        }
        try {
            Invoke-SeatCheck
        } catch {
            if (!$_.Exception.Message.Contains($Reason)) { throw }
            $script:count++
            return
        }
        throw "Accepted altered $Scenario evidence for $Role $Pattern"
    } finally {
        foreach ($file in $original.Keys) { [IO.File]::WriteAllText($file,$original[$file]) }
    }
}
function Test-SeatWire {
    Test-SeatRejection host 'loopback=127\.0\.0\.1:27841' 'loopback=wrong' 'loopback boot'
    Test-SeatRejection two 'advanced\.v53' 'advanced.v49' 'v53 wire layout'
    Test-SeatRejection two 'advanced\.v53' 'advanced.v50' 'v53 wire layout'
    Test-SeatRejection two 'advanced\.v53' 'advanced.v51' 'v53 wire layout'
    Test-SeatRejection two 'advanced\.v53' 'advanced.v52' 'v53 wire layout'
    Test-SeatRejection host 'advanced\.v53' 'advanced.v48' 'v53 wire layout'
    Test-SeatRejection one 'OK v53 wire sizes' 'OK v49 wire sizes' 'v53 wire sizes'
    Test-SeatRejection one 'OK v53 wire sizes' 'OK v50 wire sizes' 'v53 wire sizes'
    Test-SeatRejection one 'OK v53 wire sizes' 'OK v51 wire sizes' 'v53 wire sizes'
    Test-SeatRejection one 'OK v53 wire sizes' 'OK v52 wire sizes' 'v53 wire sizes'
    Test-SeatRejection one 'OK v53 wire sizes' 'OK v48 wire sizes' 'v53 wire sizes'
    Test-SeatRejection host 'OK no ritual scaling setting is bound' 'OK scaling on' 'no ritual scaling setting is bound'
    Test-SeatRejection host 'OK role cage check defaults on and follows the host fixture' 'OK skipped' 'cage timing preset'
    Test-SeatRejection host "plugins=$([regex]::Escape($version)) " 'plugins=0.0.51 ' 'four modules'
    Test-SeatRejection host "plugins=$([regex]::Escape($version)) " 'plugins=0.0.52 ' 'four modules'
    Test-SeatRejection two ' action=5 ' ' action=6 ' 'v53 wire layout'
    Test-SeatRejection one 'PASS checks=\d+' 'PASS checks=0' 'completion'
    Test-SeatRejection two 'PASS checks=' 'FAIL checks=' 'failed'
}
