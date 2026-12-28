#Requires -Version 7.0
[CmdletBinding(DefaultParameterSetName='Prepare')]
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory,ParameterSetName='Prepare')][string]$Package,
    [Parameter(Mandatory,ParameterSetName='Build')][switch]$BuildOnly,
    [string]$GameDir = $env:RATLAB_GAME_DIR,
    [switch]$GuestChef,
    [string]$SourceRoot = "$PSScriptRoot/../.."
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or !$GameDir) { throw 'Use PowerShell 7 on Windows and supply -GameDir.' }
$source = (Resolve-Path -LiteralPath $SourceRoot).Path
$game = (Resolve-Path -LiteralPath $GameDir).Path.TrimEnd('\')
$origin = "$source/tests/RatLab.LocalTrio"
. "$origin/TrioPaths.ps1"
$dest = Resolve-TrioDestination $Destination
$root = Resolve-TrioDestination "$dest.rush"
if ((Test-Path -LiteralPath $dest) -or (Test-Path -LiteralPath $root) -or
    $dest.StartsWith("$game\", [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose a fresh destination outside the game and source tree, or within the repository .artifacts directory.'
}
$props = ([xml](Get-Content -LiteralPath "$source/Directory.Build.props" -Raw)).Project.PropertyGroup
if ($props.Version -cne '0.0.17' -or
    (Get-FileHash -LiteralPath "$game/Rat Game_Data/Managed/Assembly-CSharp.dll").Hash -ne
        '4D2DE415AB31946950F56421CBDE094F543128F13DD0E410EBB43CC107D5025A') {
    throw 'This probe targets v17 and stock game Build 27255890.'
}

# Keep the shipped LocalTrio launch guard, transport, profile isolation and lifecycle.
# Stop on upstream harness changes instead of silently dropping a required observer.
function Set-ProbeFragment([string]$Find, [string]$Replace) {
    if ([regex]::Matches($script:probe, [regex]::Escape($Find)).Count -ne 1) {
        throw "Review the LocalTrio integration at $Find"
    }
    $script:probe = $script:probe.Replace($Find, $Replace)
}
$probe = Get-Content -LiteralPath "$origin/TrioProbe.cs" -Raw -Encoding utf8
Set-ProbeFragment 'TrackTurn();' 'ObserveGrip();'
Set-ProbeFragment 'Require("turn samples recorded", _turnIndex == TurnTimes.Length);' ''
Set-ProbeFragment 'Require("received pilot heading converged with actual pilot camera", !_eyeMismatch);' ''
Set-ProbeFragment ' dropped={_dropped} reports={_reports} echoes={_echoes}' ' aimed={_aimed} charges={_charges} tosses={_tosses} pulls={_issued}/{_played}/{_leaks}'
Set-ProbeFragment ' paired={Paired} dropped={_dropped}' ' tier={Tier} energy={Power} aimed={_aimed} casts={_charges}/{_tosses}'
Set-ProbeFragment '_plan = Run().GetEnumerator();' 'WatchCasts(harmony); _plan = Run().GetEnumerator();'
Set-ProbeFragment 'if (!Host && _language == Chinese && Fresh && Job == "None")' 'if (_language == Chinese && Fresh && Job == "None")'
Set-ProbeFragment 'Game.ChefClientIdVar.Value = Net.LocalClientId;' 'Game.ChefClientIdVar.Value = GuestCooks ? Net.ConnectedClientsIds.First(id => id != Net.LocalClientId) : Net.LocalClientId;'
$mode = if ($GuestChef) { 'true' } else { 'false' }
Set-ProbeFragment 'private const int FrameBytes = 236;' "private const int FrameBytes = 236; private static bool GuestCooks => $mode;"
$diag = Get-Content -LiteralPath "$origin/Diagnostics.cs" -Raw -Encoding utf8
$at = $diag.IndexOf('    private static readonly float[] TurnTimes')
if ($at -lt 0) { throw 'Review the LocalTrio HUD and locale helpers.' }

$pair = "$root/tests/RatLab.LocalPair"
$trio = "$root/tests/RatLab.LocalTrio"
New-Item -ItemType Directory -Path $root | Out-Null
New-Item -ItemType Directory -Path "$root/src",$pair,$trio,"$root/.deps/BepInEx/core" -Force | Out-Null
Copy-Item -LiteralPath "$source/global.json","$source/Directory.Build.props" -Destination $root
Copy-Item -LiteralPath "$source/src/Directory.Build.props" -Destination "$root/src"
Copy-Item -Path "$source/.deps/BepInEx/core/*.dll" -Destination "$root/.deps/BepInEx/core"
Copy-Item -LiteralPath "$source/.deps/BepInEx_win_x64_$($props.BepInExVersion).zip" -Destination "$root/.deps"
foreach ($mask in '*.cs','*.csproj','*.ini.example','Directory.Build.props','prepare.ps1','run.ps1') {
    Copy-Item -Path "$source/tests/RatLab.LocalPair/$mask" -Destination $pair
}
$client = Get-Content -LiteralPath "$pair/one.ini.example" -Raw
if ($client -match '(?m)^\s*PullCost\s*=' -or $client -notmatch '(?m)^\[Skills\]\s*$') { throw 'Review client skill template.' }
$client = $client.Replace('[Skills]', '[Skills]' + [Environment]::NewLine + 'PullCost = 17')
Set-Content -LiteralPath "$pair/one.ini.example" -Value $client -Encoding utf8
foreach ($file in 'Directory.Build.props','RatLab.LocalTrio.csproj','TrioIsolation.cs','TrioPaths.ps1','prepare.ps1','run.ps1') {
    Copy-Item -LiteralPath "$origin/$file" -Destination $trio
}
Set-Content -LiteralPath "$trio/TrioProbe.cs" -Value $probe -Encoding utf8
Set-Content -LiteralPath "$trio/Diagnostics.cs" -Value ($diag.Substring(0, $at) + '}') -Encoding utf8
Copy-Item -Path "$PSScriptRoot/*.cs","$PSScriptRoot/host.ini.example","$PSScriptRoot/Check-PullMotion.ps1" -Destination $trio
$check = if ($GuestChef) { 'Check-GuestEvidence.ps1' } else { 'Check-TrioEvidence.ps1' }
Copy-Item -LiteralPath "$PSScriptRoot/$check" -Destination "$trio/Check-TrioEvidence.ps1"
if ($BuildOnly) {
    & dotnet build "$trio/RatLab.LocalTrio.csproj" -c Release --nologo -m:1 -p:UseSharedCompilation=false -p:NuGetAudit=false "-p:GameDir=$game" --source $trio
    if ($LASTEXITCODE) { throw 'RushTrio build failed.' }
    return
}
& "$trio/prepare.ps1" -Package $Package -GameDir $game -Destination $dest
Set-Content -LiteralPath "$root/validator.txt" -Value $check -Encoding ascii
Write-Host "Prepared RushTrio guestChef=$([bool]$GuestChef) at $dest"
