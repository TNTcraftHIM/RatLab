#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][ValidatePattern('^trio17_[a-f0-9]{32}$')][string]$Token,
    [ValidateSet('Roles','Tasks','Map','Stock',IgnoreCase=$false)][string]$JoinMode = 'Roles'
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/TrioPaths.ps1"
$dest = Resolve-TrioDestination $Destination
$meta = Get-Content -LiteralPath "$dest/trio.json" -Raw | ConvertFrom-Json -AsHashtable
$version = Get-RatLabVersion
if ($meta.scenario -cne 'LateJoin' -or $meta.scope -cne 'RatLab.LocalTrio' -or $meta.maps -isnot [bool] -or !$meta.maps -or
    $meta.guestChef -isnot [bool] -or $meta.guestChef -or $meta.pluginVersion -cne $version -or
    $meta.package -cne (Get-RatLabReleaseName $version) -or $meta.sha256 -cnotmatch '^[0-9A-Fa-f]{64}$' -or
    (Get-Content -LiteralPath "$dest/$Token-permit" -Raw).Trim() -cne "late-join-$JoinMode" -or
    @(Get-ChildItem -LiteralPath $dest -Filter "$Token*abort").Count) {
    throw 'Wrong or aborted LateJoin run.'
}

function Read-JoinStep([string]$Pattern) {
    $row = if ($steps.Count) { $steps.Dequeue() } else { '<end>' }
    if ($row -cnotmatch "^(?:$Pattern)$") { throw "$role expected $Pattern, got $row" }
    return $Matches
}

$stock = $JoinMode -ceq 'Stock'
$epoch = if ($JoinMode -cin 'Roles','Tasks') { '[1-9]\d*' } else { '0' }
$room = if ($JoinMode -ceq 'Map') { 26 } else { 0 }
$reason = [regex]::Escape('Rat Lab · Match in progress. Please join in the lobby.')
$notice = [regex]::Escape((Import-Csv "$PSScriptRoot/../../src/RatLab.API/Text/api.tsv" -Delimiter ([char]9) |
    Where-Object key -CEQ 'match.late').'Chinese (Simplified)')
if (!$notice) { throw 'Missing match.late translation.' }
$join = 'OK NGO loopback start'
$versionPattern = [regex]::Escape($version)
$number = '\d+(?:[.,]\d+)?'
$profile = 'saveHook=True isolated=True lookups=[1-9]\d*/[1-9]\d* blocked=\d+'
$select = '^(boot token=|OK fresh five-module lobby|plugins=|profile stage=(baseline|exit)|voice stage=boot|OK NGO loopback start|JOIN |PASS )'
foreach ($role in 'host','one','two') {
    $all = Get-Content -LiteralPath "$dest/$Token-$role.log" -Encoding utf8
    $errors = @($all -match 'Exception:|\[Error\s*:|\[Fatal\s*:|Send error on connection|Assertion failed|Failed to load plugin|\[Trio17\].* FAIL ')
    if ($errors.Count) { throw "$role failed $($errors[0])" }
    $rows = @(foreach ($line in $all -cmatch '\[Trio17\]') {
        if ($line -cnotmatch "\[Trio17\] $role t=$number (.+)$") { throw "Invalid $role line $line" }
        $Matches[1]
    })
    $checks = @($rows -cmatch '^OK ').Count
    foreach ($check in 'exact plugin set and version','FillRoles defaults on and follows the scenario preset',
            'TaskKick defaults on and only the host opts out','task kick wire contract','Steam disabled','no NGO bindings after disconnect','exit native profile isolated') {
        if (@($rows -ceq "OK $check").Count -ne 1) { throw "$role missing $check" }
    }
    $steps = [Collections.Generic.Queue[string]]::new([string[]]($rows -cmatch $select))
    $null = Read-JoinStep "boot token=$Token batch=True loopback=127\.0\.0\.1:27841"
    $null = Read-JoinStep "OK fresh five-module lobby channel=ratlab\.advanced\.$versionPattern"
    $plugins = Read-JoinStep "plugins=$versionPattern maps=True MVID=(?<ids>[a-f0-9]{32}(?:,[a-f0-9]{32}){4})"
    if ($role -ceq 'host') { $ids = $plugins.ids }
    if ($ids -cne $plugins.ids -or ($ids.Split(',') | Select-Object -Unique).Count -ne 5) { throw 'Inconsistent five-module build.' }
    $null = Read-JoinStep "profile stage=baseline $profile"
    $null = Read-JoinStep 'voice stage=boot mode=Disabled triggerMuted=True output=NOSOUND actorMuted=False shellMuted=False'
    if ($role -ceq 'two') {
        $null = Read-JoinStep "JOIN attempt $identity"
        $null = Read-JoinStep $join
        if ($stock) {
            $null = Read-JoinStep "JOIN ghost id=$visitor"
        } else {
            $null = Read-JoinStep "JOIN refused reason=\[$reason\] label=\[$notice\]"
            $null = Read-JoinStep $join
        }
    } else {
        $null = Read-JoinStep $join
        if ($role -ceq 'host') {
            $live = Read-JoinStep ("JOIN ready (?<identity>mode=$JoinMode epoch=$epoch map=$room " +
                'chef=0/(?<chef>\d+) rat=(?<owner>[1-9]\d*)/(?<rat>\d+))')
            if ($live.chef -ceq $live.rat) { throw 'Repeated body ID' }
            $identity = [regex]::Escape($live.identity)
            $cause = if ($stock) { '' } else { $reason }
            $approval = Read-JoinStep "JOIN approval id=(?<id>[1-9]\d*) approved=$stock reason=\[$cause\]"
            $visitor = $approval.id
            if ($visitor -ceq $live.owner) { throw 'Approval was for the original rat.' }
        } else {
            $null = Read-JoinStep "JOIN ready $identity"
        }
        $move = Read-JoinStep "JOIN continued $identity approved=True movedMm=(?<chef>\d+)/(?<rat>\d+)"
        if ([int]$move.chef -lt 120 -or [int]$move.rat -lt 120) { throw "$role did not see both players move" }
    }
    $lobby = Read-JoinStep "JOIN lobby mode=$JoinMode id=(?<id>\d+) players=3"
    if (($role -ceq 'host' -and $lobby.id -cne '0') -or ($role -ceq 'one' -and $lobby.id -cne $live.owner) -or
        ($role -ceq 'two' -and ($lobby.id -cin '0',$live.owner -or ($stock -and $lobby.id -cne $visitor)))) {
        throw "$role unexpected lobby ownership."
    }
    $null = Read-JoinStep "profile stage=exit $profile"
    $null = Read-JoinStep "PASS checks=$checks join=$JoinMode lobby=3 voice=Disabled"
    if ($steps.Count) { throw "$role additional records" }
}
Write-Host "Verified LateJoin mode=$JoinMode visitorApproved=$stock moving=2 lobby=3 token=$Token SHA256=$($meta.sha256)"
