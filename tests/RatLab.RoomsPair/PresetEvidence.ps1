# Loaded by Check-ComboEvidence.ps1. Read the configured flags separately from effective round state.
function Assert-Preset([string]$Side, [string]$Epoch, [string]$Placement, [string]$Cook, [string]$Mouse) {
    $server = $Side -ceq 'host'
    $local = "roles=$($server -and $roles) tasks=$($server -and $tasks)"
    $set = $round -eq 1 -or ($mix -and $round -in 2,4)
    $chef = $server -eq ($round % 2 -eq 1)
    $actor = if ($chef) { 'chef' } else { 'rat' }
    $body = if ($chef) { $Cook } else { $Mouse }
    $owner = [int](!$server)
    $live = "$local set=False epoch=$Epoch layout=$Placement"
    $expected = @(
        "PRESET stage=lobby $local set=$set epoch=0 layout=0"
        "PRESET stage=live $live"
        "CONTROL role=$actor owner=$owner body=$body control=True mask=False"
        'COMBO_WORLD'
        if ($nativeBell -and $room) { 'COMBO_END'; 'ANNEX' }
        "PRESET stage=done $live"
        "PRESET stage=returned $local set=False epoch=0 layout=0"
        'COMBO_RETURN'
    )
    $actual = @($records[$Side] -cmatch " r=$round (PRESET|CONTROL|COMBO_WORLD|ANNEX|COMBO_RETURN|COMBO_END) " |
        ForEach-Object {
            $row = ($_ -split " r=$round ")[1]
            if ($row -cmatch '^(PRESET|CONTROL) ') { $row }
            elseif ($nativeBell -or !$row.StartsWith('COMBO_END ')) { ($row -split ' ')[0] }
        })
    if ($Cook -eq $Mouse -or ($actual -join '|') -cne ($expected -join '|')) {
        throw "Incorrect settings, ownership or round order for $Side in $mode round $round."
    }
}
