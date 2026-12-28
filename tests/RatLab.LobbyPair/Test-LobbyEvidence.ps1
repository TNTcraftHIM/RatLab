#Requires -Version 7.0
[CmdletBinding()]
param([string]$Destination = [IO.Path]::GetTempPath())
$ErrorActionPreference = 'Stop'
$label = 'synthetic-' + [guid]::NewGuid().ToString('N').Substring(0,10)
$dir = (New-Item -ItemType Directory -Path (Join-Path $Destination $label)).FullName
$checker = "$PSScriptRoot/Check-LobbyEvidence.ps1"
function Get-FixtureDigest([string]$Value) {
    $stream = [IO.MemoryStream]::new([Text.Encoding]::UTF8.GetBytes($Value))
    try { return (Get-FileHash -InputStream $stream).Hash }
    finally { $stream.Dispose() }
}
function Test-LobbySample([string]$Mode, [string]$Fault) {
    $token = 'lobby17_' + [guid]::NewGuid().ToString('N')
    $full = 'ratlab.advanced=0.0.19|ratlab.api=0.0.19|ratlab.config=0.0.19|ratlab.qol=0.0.19'
    $guest = if ($Mode -ceq 'both') { $full } else { 'ratlab.api=0.0.19|ratlab.config=0.0.19' }
    $status = if ($Mode -ceq 'both') { 'match' } else { 'missing' }
    $cfg = if ($Mode -ceq 'both') { 'ratlab.advanced.cfg:1:AB|ratlab.qol.cfg:1:CD' } else { '' }
    Set-Content -LiteralPath "$dir/$token-permit" -Encoding ascii -Value $Mode
    [IO.File]::WriteAllText("$dir/$token-one-config-before.txt",$cfg)
    [IO.File]::WriteAllText("$dir/$token-one-config-after.txt",$(if ($Fault -eq 'disk') { 'altered' } else { $cfg }))
    foreach ($role in 'host','one') {
        $local = if ($role -ceq 'host') { $full } else { $guest }
        $screen = if ($role -ceq 'host') { 'LobbySettingsScreen readonly=False' } else { 'PauseScreen readonly=True' }
        $rows = @(
            "boot token=$token mode=$Mode batch=True loopback=127.0.0.1:27841",
            'OK offline silent isolated','OK native names host and one',
            "reports local=$local host=$full one=$guest",
            'OK visible lobby note',
            "f8 screen=$screen",
            "roster host=match one=$status names=host,one version=0.0.19",
            'OK host module details','OK guest module details',
            'OK home enabled','OK rats magician off','OK map traps off','OK chef skills scarecrow 13',
            'OK chef cloak off','OK chef cloak on','OK chef cloak restored',
            'OK f8 closed and note restored','OK wall shows Use prompt','OK wall Use opened correct panel',
            'OK lobby state released','OK profile still isolated')
        foreach ($stage in 'before','on','restored') {
            $bit = if ($stage -eq 'on') { '1' } else { '0' }
            $rules = [regex]::Unescape("B\t隐行者\t$bit\nN\t稻草人时长\t13\t1\n")
            if ($Fault -eq 'stale' -and $role -eq 'one' -and $stage -eq 'on') { $rules += 'old' }
            $rows += "snapshot=$stage sha256=$(Get-FixtureDigest $rules) bytes=$([Text.Encoding]::UTF8.GetByteCount($rules))"
            if ($Fault -eq 'snapshot' -and $role -eq 'host') { $rules += 'lost' }
            [IO.File]::WriteAllText("$dir/$token-$role-rules-$stage.txt",$rules)
        }
        if ($role -ceq 'one') {
            $hash = Get-FixtureDigest $cfg
            $rows += 'OK original pause controls hidden','OK ordinary pause restored','OK guest close restored pause layout',
                'OK guest controls navigation only','OK guest config unchanged writes=0',
                "guest writes=0 baseline=$hash final=$hash",'sync=on elapsedMs=500','sync=restored elapsedMs=100'
            switch ($Fault) {
                'unsafe' { $rows = $rows -replace 'readonly=True','readonly=False' }
                'noNote' { $rows = $rows -notmatch 'visible lobby note' }
                'buttons' { $rows = $rows -notmatch 'navigation only' }
                'native' { $rows = $rows -notmatch 'original pause controls' }
                'restore' { $rows = $rows -notmatch 'ordinary pause restored' }
                'wall' { $rows = $rows -notmatch 'wall Use opened' }
                'details' { $rows = $rows -notmatch 'guest module details' }
                'writes' { $rows = $rows -replace 'writes=0','writes=1' }
                'wrongStatus' { $rows = $rows -replace 'one=missing','one=match' }
                'wrongModules' { $rows = $rows -replace 'ratlab.api=0.0.19','ratlab.api=0.0.15' }
                'slow' { $rows = $rows -replace 'elapsedMs=500','elapsedMs=501' }
                'exception' { $rows += 'InvalidOperationException: broken' }
                'duplicate' { $rows += 'OK home enabled' }
            }
        }
        $rows += "PASS checks=20 token=$token"
        $rows | ForEach-Object { "[Lobby17] $role $_" } | Set-Content -LiteralPath "$dir/$token-$role.log" -Encoding utf8
    }
    try { & $checker -Destination $dir -Token $token -PluginVersion '0.0.19' }
    catch {
        if (!$Fault) { throw }
        Write-Host "Rejected synthetic $Fault ($($_.Exception.Message))"
        return
    }
    if ($Fault) { throw "Checker accepted invalid synthetic record $Fault." }
}
Test-LobbySample both ''
Test-LobbySample missing ''
foreach ($fault in 'unsafe','noNote','buttons','native','restore','wall','details','writes','disk','wrongModules','stale','snapshot','slow','exception','duplicate') {
    Test-LobbySample both $fault
}
Test-LobbySample missing wrongStatus
Write-Host "Synthetic checks passed in $label. No games launched."
