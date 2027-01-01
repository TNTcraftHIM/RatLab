#Requires -Version 7.0

. "$PSScriptRoot/../RatLab.LocalPair/Release.ps1"
. "$PSScriptRoot/../RatLab.LocalPair/Wire.ps1"

function Resolve-TrioDestination([string]$Path) {
    $repo = (Resolve-Path -LiteralPath "$PSScriptRoot/../..").Path
    $dest = [IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)).TrimEnd('\')
    $comparison = [StringComparison]::OrdinalIgnoreCase
    if ($dest -eq $repo -or ($dest.StartsWith("$repo\", $comparison) -and
        !$dest.StartsWith("$repo\.artifacts\", $comparison))) {
        throw 'Use a destination outside the repository or a subdirectory of .artifacts.'
    }
    # Check existing parents too. A junction inside .artifacts must not redirect copies back into source.
    for ($dir = [IO.DirectoryInfo]::new($dest); $dir; $dir = $dir.Parent) {
        if ($dir.Exists -and ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Linked directory in destination: $dir"
        }
    }
    return $dest
}

function Get-TrioSettings([string]$Path) {
    # BepInEx expands defaults, reorders entries and adds comments on the first run.
    $values = @{}
    $section = ''
    foreach ($line in Get-Content -LiteralPath $Path -Encoding utf8) {
        if ($line -match '^\s*\[([^\]]+)\]\s*$') { $section = $Matches[1] }
        elseif ($line -match '^\s*([\w-]+)\s*=\s*(.*?)\s*$') { $values.Add("$section/$($Matches[1])", $Matches[2]) }
    }
    return $values
}

# Cage timing follows roles. Local also enables tasks. The seat scenarios leave them off.
function Assert-TrioHostRules([string]$Scenario, [hashtable]$Settings) {
    if ($Settings['Chef/TaskKick'] -cne 'false') { throw "The $Scenario host must disable TaskKick." }
    if ($Scenario -cnotin 'Local','Cards','Props','Spirit','Angel','Care','LastDraw','Duel') { return }
    $check = if ($Settings.ContainsKey('Match/CageCheck')) { $Settings['Match/CageCheck'] } else { 'true' }
    if ($Settings['Match/Enabled'] -cne 'true' -or $Settings['Match/RandomPhone'] -cne 'false' -or
        $Settings['Match/FastPoison'] -cne 'false' -or $Settings['Match/PoisonTraps'] -cne 'false' -or
        $Settings['Match/Tasks'] -cne ($Scenario -ceq 'Local').ToString().ToLowerInvariant() -or
        ($Scenario -ceq 'LastDraw' -and $Settings['Tarot/Angel'] -cne '5') -or
        ($Scenario -ceq 'Care' -and $Settings['Match/Traps'] -cne 'true') -or
        ($Scenario -ceq 'Duel' -and ($Settings['Match/FillRoles'] -cne 'false' -or
            $Settings['gunslinger/Enabled'] -cne 'true' -or $Settings['scout/Enabled'] -cne 'true')) -or
        $check -cne ($Scenario -cne 'Spirit').ToString().ToLowerInvariant()) {
        throw "Unexpected $Scenario role, task or cage timing settings."
    }
}

# Called only with a validated scenario name. Neither code nor script paths come from trio.json.
function Get-TrioCase([string]$Scenario, [bool]$Maps, [bool]$GuestChef) {
    if ($GuestChef -and $Scenario -cne 'Rush') { throw 'Only Rush supports -GuestChef.' }
    if ($Maps -and $Scenario -cnotin 'Local','Rooms','LateJoin') { throw 'Unexpected map plugins for this scenario.' }
    $join = $Scenario -ceq 'LateJoin'
    $rooms = $join -or $Scenario -ceq 'Rooms'
    if ($rooms -and !$Maps) { throw 'Rooms requires the map loader.' }
    $paired = $Scenario -cin 'Cards','Props','Spirit','Angel','Care','LastDraw','Duel'
    $root = if ($rooms) { "$PSScriptRoot/../RatLab.RoomsTrio" } elseif ($paired) { $PSScriptRoot } else { "$PSScriptRoot/../RatLab.${Scenario}Trio" }
    $extensions = @()
    if ($rooms) { $extensions = 'RatLab.MapLoader','RatLab.Rooms' }
    elseif ($Maps) { $extensions = 'RatLab.MapLoader','RatLab.MapNotes' }
    return @{
        root = $root
        id = if ($GuestChef) { 'RushGuest' } else { $Scenario }
        extensions = $extensions
        scope = if ($rooms) { 'RatLab.RoomTrio' } else { 'RatLab.LocalTrio' }
        permit = if ($join) { 'late-join' } elseif ($rooms) { 'room-cage' } elseif ($Maps) { 'maps' } else { 'plain' }
        hostTemplate = if ($join) { "$PSScriptRoot/../RatLab.LocalPair/host.ini.example" }
            elseif ($paired) { "$root/$($Scenario.ToLowerInvariant()).ini.example" } else { "$root/host.ini.example" }
        guestTemplate = if ($Scenario -ceq 'Rush') { "$root/one.ini.example" } else { "$PSScriptRoot/../RatLab.LocalPair/one.ini.example" }
        checker = if ($join) { "$PSScriptRoot/Check-LateJoinEvidence.ps1" }
            elseif ($paired) { "$root/Check-${Scenario}Evidence.ps1" }
            elseif ($GuestChef) { "$root/Check-GuestEvidence.ps1" } else { "$root/Check-TrioEvidence.ps1" }
    }
}
