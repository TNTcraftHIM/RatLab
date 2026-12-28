#Requires -Version 7.0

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
        elseif ($line -match '^\s*(\w+)\s*=\s*(.*?)\s*$') { $values.Add("$section/$($Matches[1])", $Matches[2]) }
    }
    return $values
}
