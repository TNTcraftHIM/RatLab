#Requires -Version 7.0

# Preserve the source freshness check without cloning or rewriting the shared project.
function Get-GoalsInputs {
    $files = @(
        '../Directory.Build.props','../Directory.Build.targets','../src/Directory.Build.props',
        'RatLab.LocalPair/RatLab.LocalPair.csproj','RatLab.LocalPair/Directory.Build.props',
        'RatLab.LocalPair/Isolation.cs','RatLab.LocalPair/LoopbackTransport.cs','RatLab.LocalPair/HudCapture.cs',
        'RatLab.LocalPair/Packet.cs','RatLab.LocalPair/Wire.ps1',
        'RatLab.LocalPair/prepare.ps1','RatLab.LocalPair/run.ps1','RatLab.LocalPair/Release.ps1',
        'RatLab.LocalPair/host.ini.example','RatLab.LocalPair/one.ini.example',
        'RatLab.LocalTrio/TrioIsolation.cs','RatLab.LocalTrio/TrioPaths.ps1',
        'RatLab.GoalsPair/Fixture.ps1','RatLab.GoalsPair/Check-PairEvidence.ps1',
        'RatLab.GoalsPair/Check-KitchenEvidence.ps1',
        'RatLab.GoalsPair/Check-NativeEvidence.ps1','RatLab.GoalsPair/Check-CandleEvidence.ps1',
        'RatLab.GoalsPair/Check-RelightEvidence.ps1','RatLab.GoalsPair/Check-KickEvidence.ps1',
        'RatLab.GoalsPair/Check-PourEvidence.ps1','RatLab.GoalsPair/Check-SinkEvidence.ps1','RatLab.GoalsPair/run.ps1'
    )
    $files += @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File | ForEach-Object { "RatLab.GoalsPair/$($_.Name)" })
    $hashes = @{}
    foreach ($file in $files) { $hashes[$file] = (Get-FileHash -LiteralPath "$PSScriptRoot/../$file").Hash }
    return $hashes
}

function Get-GoalsSettings([string]$Role) {
    $values = Get-TrioSettings "$PSScriptRoot/../RatLab.LocalPair/$Role.ini.example"
    $values['Match/Enabled'] = 'false'
    $values['Match/RandomPhone'] = 'false'
    # Keep Expanded and Relight on their original zero-feature task frames.
    # Kick restores the host's real default while the guest keeps the opposite preset.
    $values['Chef/TaskKick'] = 'false'
    # This exercise needs both original expanded tasks in its two-round draw.
    $values['Match/GoalHeist'] = 'false'
    $values['Match/GoalPaper'] = 'false'
    # Relight uses its own lobby selection and leaves the expanded pair reusable.
    $values['Match/GoalRelight'] = 'false'
    # Keep the earlier task pools unchanged. Kitchen restores both defaults on the host.
    $values['Match/GoalFlour'] = $values['Match/GoalNapkins'] = 'false'
    # Leave all eight retired switches on in the host's old preset. Nothing in
    # the running probe binds, deletes or rewrites these fixture entries.
    foreach ($key in 'Tasks','ExpandedGoals','Puzzles','ShuffleCables','BottleWeight','SafeSum',
        'GoalDoors','GoalCandles','GoalPour','GoalSinks') {
        $values["Match/$key"] = if ($Role -eq 'host') { 'true' } else { 'false' }
    }
    if ($Role -eq 'host') {
        foreach ($key in 'GoalLock','GoalOvens','GoalToilets') { $values["Match/$key"] = 'true' }
        $values['Match/ShuffleGoals'] = $values['Match/ShuffleRitual'] = 'false'
    } else {
        $values['Match/GoalLock'] = 'false'
    }
    return $values
}

function Test-GoalsFixture([string]$Destination, [hashtable]$Meta) {
    $dest = Resolve-TrioDestination $Destination
    $root = Resolve-TrioDestination "$dest.goals"
    if (@(Get-ChildItem -LiteralPath $dest,$root -Recurse -Force -Attributes ReparsePoint).Count) {
        throw 'Unexpected linked staging files.'
    }
    $manifest = Get-Content -LiteralPath "$dest/expanded.json" -Raw | ConvertFrom-Json -AsHashtable
    if ($manifest.scope -cne 'Expanded39' -or $meta.pluginVersion -cne (Get-RatLabVersion) -or
        $meta.package -cne (Get-RatLabReleaseName $meta.pluginVersion) -or
        [IO.Path]::GetFileName($manifest.archive) -cne $meta.package -or
        $meta.hashes['BepInEx/plugins/RatLab.LocalPair.dll'] -cne $manifest.probe -or
        (Get-FileHash -LiteralPath "$root/bin/RatLab.LocalPair/release/RatLab.LocalPair.dll").Hash -cne $manifest.probe) {
        throw 'Wrong archive or probe. Prepare a fresh fixture.'
    }
    $digest = & "$PSScriptRoot/../RatLab.LocalPair/prepare.ps1" -Package $manifest.archive -CheckPackage
    if ($digest -ne $meta.sha256) { throw 'Archive changed.' }
    $inputs = Get-GoalsInputs
    if ($inputs.Count -ne $manifest.inputs.Count) { throw 'Changed probe inputs. Prepare a fresh fixture.' }
    foreach ($key in $inputs.Keys) {
        if ($inputs[$key] -cne $manifest.inputs[$key]) { throw "Changed $key. Prepare a fresh fixture." }
    }
    foreach ($role in 'host','one') {
        $dir = "$dest/$role"
        if ((Test-Path -LiteralPath "$dir/.trio-no-profile") -or
            ((Test-Path -LiteralPath "$dir/BepInEx/patchers") -and
             @(Get-ChildItem -LiteralPath "$dir/BepInEx/patchers" -Filter '*.dll' -File -Recurse -Force).Count)) {
            throw 'Unexpected local profile or patchers.'
        }
        foreach ($file in 'UnityPlayer.dll','UnityCrashHandler64.exe','Rat Game_Data/Managed/SokLoc.dll') {
            if ((Get-FileHash -LiteralPath "$dir/$file").Hash -cne $manifest.hashes[$file]) { throw "Changed $role/$file" }
        }
        $expected = Get-GoalsSettings $role
        $actual = Get-TrioSettings "$dir/BepInEx/config/ratlab.advanced.cfg"
        foreach ($key in $expected.Keys) {
            if ($expected[$key] -ne $actual[$key]) { throw "Changed setting $role $key" }
        }
    }
}
