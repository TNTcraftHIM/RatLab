# Read the archived build's resource bytes without loading the assembly or calling game code.
function Read-ProbeTables([string]$Path, [string]$Digest) {
    if ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $Digest) { throw 'Lobby probe digest mismatch.' }
    $stream = [IO.File]::OpenRead($Path)
    try {
        $pe = [Reflection.PortableExecutable.PEReader]::new($stream)
        try {
            $metadata = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
            $dir = $pe.PEHeaders.CorHeader.ResourcesDirectory
            $block = $pe.GetSectionData($dir.RelativeVirtualAddress)
            $tables = @{}
            foreach ($handle in $metadata.ManifestResources) {
                $resource = $metadata.GetManifestResource($handle)
                $name = $metadata.GetString($resource.Name)
                if ($name -cnotmatch '^LobbyPair\.(api|settings|roles|tarot|qol|rooms)\.tsv$') { continue }
                if (!$resource.Implementation.IsNil) { throw "External lobby table $name" }
                $reader = $block.GetReader([int]$resource.Offset, $dir.Size - [int]$resource.Offset)
                $size = $reader.ReadInt32()
                $tables.Add($Matches[1],$reader.ReadUTF8($size) -split '\r?\n')
            }
            if ($tables.Count -ne 6) { throw 'Incomplete lobby probe translation tables.' }
            return $tables
        } finally { $pe.Dispose() }
    } finally { $stream.Dispose() }
}

function Import-LobbyLabels([string]$EvidencePath) {
    $tables = @{
        'api' = '../../src/RatLab.API/Text/api.tsv'
        'settings' = '../../src/RatLab.Advanced/Text/settings.tsv'
        'roles' = '../../src/RatLab.Advanced/Text/roles.tsv'
        'tarot' = '../../src/RatLab.Advanced/Text/tarot.tsv'
        'qol' = '../../src/RatLab.QoL/Text/qol.tsv'
        'rooms' = '../../extensions/RatLab.Rooms/Text/rooms.tsv'
    }
    $saved = $null
    $plugin = 'BepInEx/plugins/RatLab.LobbyPair.dll'
    $endpoint = if ($EvidencePath -and (Test-Path -LiteralPath "$EvidencePath/host/$plugin")) { 'host' } else { 'maps-host' }
    if ($EvidencePath -and (Test-Path -LiteralPath "$EvidencePath/$endpoint/$plugin")) {
        $manifest = Get-Content -LiteralPath "$EvidencePath/lobby-pair.json" -Raw | ConvertFrom-Json
        $saved = Read-ProbeTables "$EvidencePath/$endpoint/$plugin" $manifest.hashes.$plugin
    }
    $labels = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($table in $tables.Keys) {
        $prefix = if ($table -cin 'api','roles','tarot') { "$($table):" } else { '' }
        $entries = if ($saved) { $saved[$table] } else { [IO.File]::ReadAllLines((Join-Path $PSScriptRoot $tables[$table])) }
        foreach ($entry in $entries) {
            $fields = $entry.Split([char]9)
            if (!$entry -or $fields[0] -ceq 'key') { continue }
            $labels.Add($prefix + $fields[0],@($fields[1],$fields[2]))
        }
    }
    return $labels
}

# The API renders these locally, even on a guest without the named plugin.
function Get-LobbyApiText([string]$Key, [bool]$InEnglish, [object[]]$Values = @()) {
    $pair = $catalog["api:lobby.$Key"]
    if (!$pair) { throw "Unknown API label $Key" }
    return [string]::Format([Globalization.CultureInfo]::InvariantCulture,$pair[[int]$InEnglish],$Values)
}

function Get-LobbyModuleName([string]$Id, [bool]$InEnglish, [switch]$Details) {
    if (!$Id.StartsWith('ratlab.', [StringComparison]::Ordinal)) { return $Id }
    $short = $Id.Substring('ratlab.'.Length)
    $label = $catalog["api:lobby.mod-$short"]
    if (!$label) { return $Id }
    $name = $label[[int]$InEnglish]
    if ($Details) { return "$name ($short)" }
    return $name
}

function Get-LobbyLabel([string]$TokenText, [bool]$English = $false) {
    $parts = $TokenText.Split(',')
    $pair = $catalog[$parts[0]]
    if (!$pair) { throw "Unknown lobby label $TokenText" }
    $template = $pair[[int]$English]
    $values = [object[]]::new($parts.Length - 1)
    for ($i = 0; $i -lt $values.Length; $i++) {
        if (!$template.Contains("{$i") -or $parts[$i+1] -cnotmatch '^-?\d+(\.\d+)?$') { throw "Bad arguments $TokenText" }
        $values[$i] = [decimal]::Parse($parts[$i+1],[Globalization.CultureInfo]::InvariantCulture)
    }
    return [string]::Format([Globalization.CultureInfo]::InvariantCulture,$template,$values)
}
