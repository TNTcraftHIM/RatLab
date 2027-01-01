#Requires -Version 7.0
[CmdletBinding()]
param(
    [string]$GameDir = $env:RATLAB_GAME_DIR,
    [switch]$IncludeRooms,
    [switch]$Offline
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if (!$GameDir) { throw 'Set RATLAB_GAME_DIR or supply -GameDir.' }
# MSBuild resolves relative reference paths in each project directory.
$GameDir = (Resolve-Path -LiteralPath $GameDir).Path
$managed = (Resolve-Path -LiteralPath (Join-Path $GameDir 'Rat Game_Data/Managed')).Path
$core = Join-Path $root '.deps/BepInEx/core'
if (!(Test-Path -LiteralPath "$core/BepInEx.dll")) { throw 'Run ./eng/prepare.ps1 first.' }

function Invoke-DotnetChecked {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) failed." }
}

$previousWorkloadSetting = $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE
Push-Location $root
try {
    $flags = @('-m:1', '-p:UseSharedCompilation=false', "-p:GameDir=$GameDir")
    if ($Offline) {
        $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
        $flags += @('-p:NuGetAudit=false', "-p:RestoreSources=$root/.deps")
    }
    Invoke-DotnetChecked restore tests/RatLab.Tests --locked-mode @flags
    Invoke-DotnetChecked build RatLab.slnx -c Release --nologo @flags
    Invoke-DotnetChecked test tests/RatLab.Tests -c Release --no-build --no-restore --nologo '--' RunConfiguration.TreatNoTestsAsError=true
    foreach ($area in 'src','tests') {
        Invoke-DotnetChecked format whitespace $area --folder --verify-no-changes
    }
    $plugins = Join-Path $root '.artifacts/plugins'
    New-Item -Type Directory -Path $plugins -Force | Out-Null
    foreach ($name in 'RatLab.API','RatLab.Config','RatLab.QoL','RatLab.Advanced') {
        Copy-Item -LiteralPath "src/$name/bin/Release/netstandard2.1/$name.dll" -Destination $plugins -Force
    }
    Invoke-DotnetChecked tests/RatLab.ContractCheck/bin/Release/net10.0/RatLab.ContractCheck.dll $managed $core $plugins
    if ($IncludeRooms) {
        Invoke-DotnetChecked build extensions/RatLab.Rooms -c Release --nologo @flags
        Invoke-DotnetChecked tests/RatLab.ContractCheck/bin/Release/net10.0/RatLab.ContractCheck.dll --check-api `
            extensions/RatLab.MapLoader/bin/Release/netstandard2.1/RatLab.MapLoader.dll `
            --rooms extensions/RatLab.Rooms/bin/Release/netstandard2.1/RatLab.Rooms.dll
    }
} finally {
    if ($Offline) { $env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = $previousWorkloadSetting }
    Pop-Location
}
