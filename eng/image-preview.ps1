#Requires -Version 7.0
[CmdletBinding()]
param(
    [string]$Path,
    [string]$Crop,
    [switch]$Hook
)
$ErrorActionPreference = 'Stop'

# Keep source files intact. A crop always uses the source's pixel coordinates.
function New-ImagePreview([string]$Source, [string]$Region) {
    if (!$IsWindows) { throw 'This previewer uses Windows imaging.' }
    if ($Source.StartsWith('\\')) { throw 'Choose a local image.' }
    $file = Get-Item -LiteralPath $Source
    $cache = [IO.Path]::GetFullPath("$PSScriptRoot/../.artifacts/previews")
    if (!$Region -and $file.DirectoryName -eq $cache -and $file.Length -le 160KB) { return $file.FullName }
    $key = (Get-FileHash -LiteralPath $file.FullName).Hash
    if ($Region -and $Region -notmatch '^\d+,\d+,\d+,\d+$') { throw 'Crop expects x,y,width,height.' }
    if ($Region) { $key += "-$Region" }
    $output = Join-Path $cache "$key.jpg"
    if (Test-Path -LiteralPath $output -PathType Leaf) { return $output }

    Add-Type -AssemblyName System.Drawing
    $sourceImage = [Drawing.Image]::FromFile($file.FullName)
    try {
        $area = [Drawing.Rectangle]::new(0, 0, $sourceImage.Width, $sourceImage.Height)
        if ($Region) {
            [int[]]$r = $Region.Split(',')
            $box = [Drawing.Rectangle]::new($r[0], $r[1], $r[2], $r[3])
            if (!$area.Contains($box) -or !$box.Width -or !$box.Height) { throw 'Crop outside image.' }
            $area = $box
        }
        $edge = [Math]::Min(1024, [Math]::Max($area.Width, $area.Height))
        do {
            $scale = $edge / [Math]::Max($area.Width, $area.Height)
            $w = [Math]::Max(1, [int]($area.Width * $scale))
            $h = [Math]::Max(1, [int]($area.Height * $scale))
            $bitmap = [Drawing.Bitmap]::new($w, $h)
            $graphics = [Drawing.Graphics]::FromImage($bitmap)
            $stream = [IO.MemoryStream]::new()
            try {
                $graphics.Clear([Drawing.Color]::White)
                $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $graphics.DrawImage($sourceImage, [Drawing.Rectangle]::new(0, 0, $w, $h), $area, [Drawing.GraphicsUnit]::Pixel)
                $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Jpeg)
                $bytes = $stream.ToArray()
            } finally {
                $stream.Dispose()
                $graphics.Dispose()
                $bitmap.Dispose()
            }
            $edge = [int]($edge * .75)
        } while ($bytes.Length -gt 160KB)
        [IO.Directory]::CreateDirectory($cache) | Out-Null
        $temporary = "$output.$PID.tmp"
        [IO.File]::WriteAllBytes($temporary, $bytes)
        [IO.File]::Move($temporary, $output, $true)
        return $output
    } finally {
        $sourceImage.Dispose()
    }
}

if (!$Hook) {
    New-ImagePreview $Path $Crop
    return
}

$eventData = [Console]::In.ReadToEnd() | ConvertFrom-Json -AsHashtable
if ($eventData.tool_name -ne 'view_image') { return }
$arguments = $eventData.tool_input
try {
    $original = [IO.Path]::GetFullPath($arguments.path, $eventData.cwd)
    $arguments.path = New-ImagePreview $original
} catch {
    # Previewing is an optimization. Leave unsupported formats to the original viewer.
    return
}
@{ hookSpecificOutput = @{
    hookEventName = 'PreToolUse'
    permissionDecision = 'allow'
    updatedInput = $arguments
} } | ConvertTo-Json -Depth 6 -Compress
