#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Synthetic')]
param(
    [Parameter(ParameterSetName='Replay', Mandatory)][string]$Destination,
    [Parameter(ParameterSetName='Replay', Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/SeatSamples.ps1" -Scenario Sign

function New-SignLog([string]$Role, [bool]$Swap) {
    $lines = [Collections.Generic.List[string]]::new()
    $lines.AddRange([string[]](New-SeatHeader))
    $clients = @{ host=0; one=8; two=5 }
    foreach ($round in 1,2) {
        $cook = if ($round -eq 1) { 'host' } else { 'one' }
        $m,$p = $roles.Where({ $_ -ne $cook })
        if ($Swap) { $m,$p = $p,$m }
        $job,$body = if ($Role -eq $cook) { 'Chef',101 } elseif ($Role -eq $m) { 'Magician',102 } else { 'None',103 }
        $lines.Add('OK assigned a real Listen, Magician and ordinary partner')
        $lines.Add("sign r=$round epoch=5$round local=$($clients[$Role]) job=$job actor=$body chef=101/$($clients[$cook]) magician=102/$($clients[$m]) partner=103/$($clients[$p])")
        $lines.Add("voice stage=sign$round mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False")
        $lines.Add('OK three peers agree on assignments and builds')
        $lines.Add("signItems r=$round sign=400 ring=401 loose=402")
        $owners = @{ 102=$clients[$m]; 103=$clients[$p] }
        function Add-SignStep($Key, $Calls, [int]$Sign, [int]$Ring, [int]$Loose) {
            if ($Role -eq 'host') {
                foreach ($call in $Calls.Split(',')) {
                    $by = if ($Key -eq 'race' -and $call -eq "S+$loss") { $win }
                        elseif ($Key -eq 'ring' -and $call.StartsWith('R-')) { $mate }
                    $hand = if ($Key -in 'ring','loose' -and !$call.StartsWith('S+')) { 400 }
                    $lines.Add("itemRequest r=$round call=$call held=$by hand=$hand")
                }
            }
            if ($Key -in 'ring','loose' -and $body -eq $g) { $lines.Add("OK $Key second use precedes pickup acknowledgement") }
            $links = foreach ($actor in $Sign,$Ring,$Loose) {
                if ($actor) { "$actor/$($owners[$actor])" } else { '-/0' }
            }
            $hands = foreach ($actor in 102,103) {
                if ($actor -eq $Sign) { 400 } elseif ($actor -eq $Ring) { 401 } elseif ($actor -eq $Loose) { 402 } else { '-' }
            }
            $lines.Add("signStep r=$round key=$Key calls=$Calls sign=$($links[0]) ring=$($links[1]) loose=$($links[2]) hands=$($hands -join '/') control=True")
        }
        function Add-SignWalk($Key, [int]$Holder) {
            $lines.Add("signWalk r=$round key=$Key magicianMm=210 partnerMm=215 input=$($Role -ne $cook) holder=$Holder owner=$($owners[$Holder])")
        }
        $win,$loss = if ($Swap -xor ($round -eq 1)) { 102,103 } else { 103,102 }
        Add-SignStep race "S+$win,S+$loss" $win
        Add-SignStep foreign "S-$loss" $win
        Add-SignWalk race $win
        if ($win -eq 103) {
            Add-SignStep pass 'S-103'
            Add-SignStep take 'S+102' 102
        }
        if ($Role -eq $m) { $lines.Add("signF r=$round actor=102 count=1 control=True") }
        Add-SignStep exchange 'S-102'
        $lines.Add("signSwap r=$round distanceMm=740 driftMm=35 magicianErrorMm=18 partnerErrorMm=15")
        Add-SignStep retake 'S+103' 103
        Add-SignStep stale 'S-102' 103
        Add-SignWalk stale 103
        Add-SignStep release 'S-103'
        $g,$mate = if ($m -eq 'host') { 103,102 } else { 102,103 }
        Add-SignStep loose "S+$g,L+$g" $g
        Add-SignWalk loose $g
        Add-SignStep loose-drop "S-$g"
        Add-SignStep loose-resume "L+$g" 0 0 $g
        Add-SignStep loose-clear "L-$g"
        Add-SignStep carry "R+$mate" 0 $mate
        Add-SignStep ring "S+$g,R-$g" $g $mate
        Add-SignWalk ring $g
        Add-SignStep ring-drop "S-$g" 0 $mate
        Add-SignStep ring-resume "L+$g" 0 $mate $g
        Add-SignStep ring-clear "L-$g" 0 $mate
        Add-SignStep done "R-$mate"
        $lines.Add('OK lobby retires match')
        $lines.Add('OK sign objects retired')
        $lines.Add("signLobby r=$round epoch=0 clear=True")
    }
    Complete-SeatSample $Role $lines.ToArray() 2
}

if ($synthetic) {
    foreach ($swap in $false,$true) {
        foreach ($role in $roles) {
            New-SignLog $role $swap | Set-Content -LiteralPath "$dir/$Token-$role.log" -Encoding utf8
        }
        Invoke-SeatCheck
    }
}
Test-SeatWire
Test-SeatRejection host 'call=L\+' 'call=S+' 'host request loose'
Test-SeatRejection host '(call=L\+\d+ held= hand=)\d+' '$1' 'Unconfirmed sign before loose'
Test-SeatRejection host '(call=R-\d+ held=)\d+( hand=\d+)' '$1$2' 'Unconfirmed sign before ring'
Test-SeatRejection host '(call=S\+\d+ held=)\d+' '$1' 'First pickup missing'
Test-SeatRejection $roles 'key=foreign calls=S-\d+ sign=\d+/\d+' 'key=foreign calls=S-1 sign=-/0' 'ownership foreign'
Test-SeatRejection two 'key=race magicianMm=\d+' 'key=race magicianMm=0' 'no replicated movement race'
$caster = if ((Get-Content -LiteralPath "$dir/$Token-one.log" -Encoding utf8) -cmatch ' signF r=1 ') { 'one' } else { 'two' }
Test-SeatRejection $caster '(signF r=1 actor=\d+ count=)1' '${1}2' 'magician input'
Test-SeatRejection $roles 'driftMm=\d+' 'driftMm=99999' 'Incorrect landing'
Test-SeatRejection one 'key=stale calls=(S-\d+) sign=\d+/\d+' 'key=stale calls=$1 sign=-/0' 'ownership stale'
Test-SeatRejection $roles 'key=ring calls=(\S+) sign=(\S+) ring=\d+/\d+' 'key=ring calls=$1 sign=$2 ring=-/0' 'ownership ring'
Test-SeatRejection one 'key=ring-resume (.*) control=True' 'key=ring-resume $1 control=False' 'ownership ring-resume'
Test-SeatRejection two 'key=loose (.*) hands=[^ ]+' 'key=loose $1 hands=-/-' 'ownership loose'
Test-SeatRejection host 'OK sign objects retired' 'OK leftover sign' 'items retired'
Invoke-SeatCheck
Write-Output "Sign evidence validated with $count rejections. Synthetic=$synthetic"
