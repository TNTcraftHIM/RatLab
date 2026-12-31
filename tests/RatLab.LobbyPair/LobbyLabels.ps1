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
                if ($name -cnotmatch '^LobbyPair\.(api|config|settings|roles|tarot|qol|rooms)\.tsv$') { continue }
                if (!$resource.Implementation.IsNil) { throw "External lobby table $name" }
                $reader = $block.GetReader([int]$resource.Offset, $dir.Size - [int]$resource.Offset)
                $size = $reader.ReadInt32()
                $tables.Add($Matches[1],$reader.ReadUTF8($size) -split '\r?\n')
            }
            if ($tables.Count -ne 7) { throw 'Incomplete lobby probe translation tables.' }
            return $tables
        } finally { $pe.Dispose() }
    } finally { $stream.Dispose() }
}

function Import-LobbyLabels([string]$EvidencePath) {
    $tables = @{
        'api' = '../../src/RatLab.API/Text/api.tsv'
        'config' = '../../src/RatLab.Config/Text/config.tsv'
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
        $prefix = if ($table -cin 'api','config','roles','tarot') { "$($table):" } else { '' }
        $owner = if ($table -cin 'settings','roles','tarot') { 'ratlab.advanced' } elseif ($table -ceq 'config') { 'ratlab.config' } else { "ratlab.$table" }
        $entries = if ($saved) { $saved[$table] } else { [IO.File]::ReadAllLines((Join-Path $PSScriptRoot $tables[$table])) }
        foreach ($entry in $entries) {
            $fields = $entry.Split([char]9)
            if (!$entry -or $fields[0] -ceq 'key') { continue }
            $labels.Add($prefix + $fields[0],@($fields[1],$fields[2],$owner))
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

function Get-LobbyLabel([string]$TokenText, [bool]$English = $false, [string]$Module = '') {
    $parts = $TokenText.Split(',')
    $pair = $catalog[$parts[0]]
    if (!$pair -or ($Module -and $pair[2] -cne $Module)) { throw "Unknown lobby label $TokenText" }
    if ($TokenText.Length -gt 192 -or $parts.Count -gt 4) { throw "Bad arguments $TokenText" }
    $template = $pair[[int]$English]
    $values = [object[]]::new($parts.Length - 1)
    for ($i = 0; $i -lt $values.Length; $i++) {
        $item = $parts[$i+1]
        if (!$template.Contains("{$i")) { throw "Bad arguments $TokenText" }
        if ($item.StartsWith('$')) {
            $child = $catalog[$item.Substring(1)]
            if (!$child -or $child[2] -cne $pair[2] -or !$child[[int]$English] -or $child[[int]$English].Contains('{')) {
                throw "Bad reference $TokenText"
            }
            $values[$i] = $child[[int]$English]
        } else {
            if ($item.Length -gt 16 -or $item -cnotmatch '^-?\d+(\.\d+)?$') { throw "Bad arguments $TokenText" }
            $values[$i] = [decimal]::Parse($item,[Globalization.CultureInfo]::InvariantCulture)
            if ($values[$i].ToString([Globalization.CultureInfo]::InvariantCulture) -cne $item) { throw "Bad arguments $TokenText" }
        }
    }
    try { return [string]::Format([Globalization.CultureInfo]::InvariantCulture,$template,$values) }
    catch [FormatException] { throw "Bad arguments $TokenText" }
}

# This fixture has complete bilingual tables. Only same-version modules omit the D-row text.
# Resolve a separate copy so the files, digest comparison and byte budget stay on the original wire.
function Expand-LobbyNotes([string]$Wire, [string[]]$CompactModules, [hashtable]$Cache) {
    $rows = $Wire.Split([char]10)
    $owner = ''
    $compact = $false
    for ($i = 0; $i -lt $rows.Length; $i++) {
        $row = $rows[$i]
        # A top-level page names the module. A nested path keeps its parent's translation table.
        if ($row.StartsWith("P`t") -and $row -cmatch '^P\t([^/\t]+)\t') {
            $owner = $Matches[1]
            $compact = $owner -cin $CompactModules
        }
        if (!$row.StartsWith("D`t")) { continue }
        $short = $row.StartsWith("D`t`t@")
        if ($short -ne $compact) { throw "Wrong note encoding $owner $role-$stage" }
        if (!$short) { continue }
        $token = $row.Substring(4)
        $key = "$owner|$token"
        if (!$Cache.ContainsKey($key)) {
            $zh = Get-LobbyLabel $token $false $owner
            $en = Get-LobbyLabel $token $true $owner
            if (!$zh -or !$en -or $en -cmatch '[\u3400-\u9fff]') { throw "Invalid bilingual note $token" }
            $Cache[$key] = "D`t$zh`t@$token"
        }
        $rows[$i] = $Cache[$key]
    }
    return $rows -join [char]10
}
