#Requires -Version 7.0
# The packaging tests in eng/test_package.py exercise the same naming contract.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Release.ps1"
foreach ($case in @(
    @('0.0.39','v39'), @('0.1.0','v0.1.0'), @('1.0.0','v1.0.0'),
    @('1.2.39','v1.2.39'), @('0.39.0','v0.39.0')
)) {
    if ((Get-RatLabReleaseName $case[0]) -cne "RatLab-$($case[1])-WithMaps.zip") {
        throw "Wrong ZIP name for $($case[0])."
    }
}
foreach ($value in $null,'','0.0.0','v39','1.0','0.0.39.0','0.01.0','0.0.65535','1.0.0-rc','1.0.0+test','1.２.0',"1.0.0`n") {
    try { $null = Get-RatLabReleaseName $value }
    catch {
        if ($_.Exception.Message.StartsWith('Invalid Rat Lab release version:')) { continue }
        throw
    }
    throw "Accepted invalid release version '$value'."
}
Write-Host 'Checked release names for legacy and three-part versions.'

# In-memory entries only. Four core DLLs are extracted after all six paths pass.
$buffer = [IO.MemoryStream]::new()
$zip = [IO.Compression.ZipArchive]::new($buffer, [IO.Compression.ZipArchiveMode]::Update)
try {
    foreach ($file in 'winhttp.dll','doorstop_config.ini','BepInEx/core/BepInEx.dll',
        'BepInEx/core/BepInEx.Preloader.dll','BepInEx/core/0Harmony.dll') {
        $null = $zip.CreateEntry($file)
    }
    $core = 'API','Config','QoL','Advanced' | ForEach-Object { "BepInEx/plugins/RatLab.$_.dll" }
    foreach ($file in $core) { $null = $zip.CreateEntry($file) }
    foreach ($extra in '','Rooms','MapLoader','MapLoader,Rooms','MapLoader,Rooms,Unexpected','Rooms,Rooms') {
        $added = foreach ($module in $extra.Split(',')) {
            if ($module) { $zip.CreateEntry("BepInEx/plugins/RatLab.$module.dll") }
        }
        try { $entries = @(Get-RatLabCoreEntries $zip) }
        catch {
            if ($extra -eq 'MapLoader,Rooms' -or !$_.Exception.Message.StartsWith('Expected exactly the six production plugins')) { throw }
            continue
        }
        finally { foreach ($entry in $added) { $entry.Delete() } }
        if ($extra -ne 'MapLoader,Rooms' -or ($entries.FullName -join ',') -cne ($core -join ',')) {
            throw "Wrong accepted plugin set after adding '$extra'."
        }
    }
} finally {
    $zip.Dispose()
    $buffer.Dispose()
}
Write-Host 'Checked six release plugins, four core entries, missing map modules, duplicates and extras.'
