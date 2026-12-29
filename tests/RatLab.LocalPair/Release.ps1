#Requires -Version 7.0

function Get-RatLabReleaseName([string]$Version) {
    # Keep this check usable with just PowerShell when inspecting an existing ZIP.
    $number = $Version -as [version]
    if (!$number -or !$Version.Equals($number.ToString(), [StringComparison]::Ordinal) -or
        $number.Build -lt 0 -or $number.Revision -ge 0 -or $Version -ceq '0.0.0' -or
        $number.Major -gt 65534 -or $number.Minor -gt 65534 -or $number.Build -gt 65534) {
        throw "Invalid Rat Lab release version: '$Version'"
    }
    $tag = $Version -creplace '^0\.0\.', ''
    return "RatLab-v$tag-WithMaps.zip"
}

function Get-RatLabVersion {
    $props = [xml](Get-Content -LiteralPath "$PSScriptRoot/../../Directory.Build.props" -Raw)
    $version = $props.Project.PropertyGroup.Version
    $null = Get-RatLabReleaseName $version
    return $version
}

function Assert-RatLabVersion([string]$Actual) {
    $expected = Get-RatLabVersion
    if (![string]::Equals($Actual, $expected, [StringComparison]::Ordinal)) {
        throw "Expected Rat Lab plugins $expected, got '$Actual'."
    }
}

# Check the whole bundle even for scenarios that intentionally load only the core.
function Get-RatLabCoreEntries([IO.Compression.ZipArchive]$Archive) {
    $core = 'API','Config','QoL','Advanced' | ForEach-Object { "BepInEx/plugins/RatLab.$_.dll" }
    $plugins = $core + 'BepInEx/plugins/RatLab.MapLoader.dll','BepInEx/plugins/RatLab.Rooms.dll'
    $entries = @($Archive.Entries | Where-Object { $_.FullName -match '^BepInEx[/\\]plugins[/\\]' })
    if ($entries.Count -ne $plugins.Count -or @($plugins | Where-Object { $_ -cnotin $entries.FullName }).Count) {
        throw 'Expected exactly the six production plugins in the full release.'
    }
    foreach ($name in 'winhttp.dll','doorstop_config.ini','BepInEx/core/BepInEx.dll',
        'BepInEx/core/BepInEx.Preloader.dll','BepInEx/core/0Harmony.dll') {
        if (!$Archive.GetEntry($name)) { throw "Missing loader component in the full release: $name" }
    }
    return $entries | Where-Object { $_.FullName -cin $core }
}

# LocalPair already checked the signed-off digest. Pin the reopened stream to that
# same digest so both extensions and all core plugins come from the exact same ZIP.
function Copy-RatLabMapPlugins([string]$Package, [hashtable]$Manifest, [string[]]$Endpoints, [switch]$LoaderOnly) {
    $file = Get-Item -LiteralPath $Package
    $stream = $file.OpenRead()
    $zip = $null
    try {
        if ($file.Name -cne $Manifest.package -or (Get-FileHash -InputStream $stream).Hash -cne $Manifest.sha256) {
            throw 'Release changed after preparing the core plugins.'
        }
        $stream.Position = 0
        $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Read)
        $modules = if ($LoaderOnly) { 'RatLab.MapLoader' } else { 'RatLab.MapLoader','RatLab.Rooms' }
        foreach ($module in $modules) {
            $key = "BepInEx/plugins/$module.dll"
            $entry = $zip.GetEntry($key)
            $data = $entry.Open()
            try { $Manifest.hashes[$key] = (Get-FileHash -InputStream $data).Hash }
            finally { $data.Dispose() }
            foreach ($endpoint in $Endpoints) {
                $path = Join-Path $endpoint $key
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $path)
                $actual = [Reflection.AssemblyName]::GetAssemblyName($path)
                if ($actual.Name -cne $module -or $actual.Version -ne [version]"$($Manifest.pluginVersion).0") {
                    throw "Unexpected release plugin: $actual"
                }
            }
        }
    } finally {
        if ($zip) { $zip.Dispose() }
        $stream.Dispose()
    }
}
