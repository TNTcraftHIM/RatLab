#Requires -Version 7.0
# Work on generated samples or scratch copies, never on the original logs.
param([Parameter(Mandatory)][ValidateSet('Cards','Props','Spirit','Angel','Care','LastDraw','Duel','Sign','Door')][string]$Scenario)
. "$PSScriptRoot/TrioPaths.ps1"
$checker = "$PSScriptRoot/Check-$($Scenario)Evidence.ps1"
$tag = $Scenario.ToLowerInvariant()
$work = Resolve-TrioDestination "$PSScriptRoot/../../.artifacts/evidence-trio/$tag"
$dir = Join-Path $work ([guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $dir -Force
$version = Get-RatLabVersion
$channelPattern = [regex]::Escape("advanced.$version")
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
    'OK exact plugin set and version','OK FillRoles defaults on and follows the scenario preset'
    'OK TaskKick defaults on and only the host opts out','OK task kick wire contract'
    'OK no ritual scaling setting is bound','OK role cage check defaults on and follows the host fixture','OK Advanced wire contract'
    if ($Scenario -ceq 'Props') { 'OK props bowl=23' }
    "channel=ratlab.advanced.$version $RatLabLayout"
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
    foreach ($old in 49..53) {
        Test-SeatRejection two $channelPattern "advanced.v$old" 'Advanced wire layout'
    }
    Test-SeatRejection host $channelPattern 'advanced.0.0.0' 'Advanced wire layout'
    Test-SeatRejection two $channelPattern ("advanced." + $version.Replace('.', '-')) 'Advanced wire layout'
    Test-SeatRejection host $channelPattern 'advanced.v48' 'Advanced wire layout'
    foreach ($old in 48..53) {
        Test-SeatRejection one 'OK Advanced wire contract' "OK v$old wire sizes" 'Advanced wire contract'
    }
    Test-SeatRejection one 'OK FillRoles defaults on and follows the scenario preset' 'OK fill changed' 'FillRoles defaults on and follows the scenario preset'
    Test-SeatRejection host 'OK TaskKick defaults on and only the host opts out' 'OK skipped' 'TaskKick defaults on and only the host opts out'
    Test-SeatRejection one 'OK task kick wire contract' 'OK skipped' 'task kick wire contract'
    Test-SeatRejection host 'OK no ritual scaling setting is bound' 'OK scaling on' 'no ritual scaling setting is bound'
    Test-SeatRejection host 'OK role cage check defaults on and follows the host fixture' 'OK skipped' 'cage timing preset'
    Test-SeatRejection host "plugins=$([regex]::Escape($version)) " 'plugins=0.0.51 ' 'four modules'
    Test-SeatRejection host "plugins=$([regex]::Escape($version)) " 'plugins=0.0.52 ' 'four modules'
    foreach ($kind in $RatLabWire.Keys) {
        Test-SeatRejection two "${kind}:$($RatLabWire[$kind])" "${kind}:$($RatLabWire[$kind] - 1)" 'Advanced wire layout'
    }
    Test-SeatRejection host "settings=$RatLabSettings" "settings=$($RatLabSettings - 1)" 'Advanced wire layout'
    Test-SeatRejection one 'OK lobby retires match' 'unexpected wire message=Press bytes=1 epoch=1 sender=1 valid=False' 'failed'
    Test-SeatRejection one 'PASS checks=\d+' 'PASS checks=0' 'completion'
    Test-SeatRejection two 'PASS checks=' 'FAIL checks=' 'failed'
}
