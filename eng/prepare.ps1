#Requires -Version 7.0
[CmdletBinding()]
param([string]$Archive, [switch]$ForPackage, [string]$DoorstopArchive, [switch]$Offline)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$deps = Join-Path $root '.deps'
$props = ([xml](Get-Content -LiteralPath "$root/Directory.Build.props" -Raw)).Project.PropertyGroup
New-Item -ItemType Directory -Path $deps -Force | Out-Null

function Get-RatLabCachedArchive([string]$Name, [string]$Url, [string]$Digest, [string]$LocalFile) {
    $cached = Join-Path $deps $Name
    if (!$LocalFile -and (Test-Path -LiteralPath $cached -PathType Leaf)) { $LocalFile = $cached }
    if (!$LocalFile -and $Offline) { throw "Missing $Name in .deps. Offline preparation cannot download it." }
    $pending = $null
    try {
        if (!$LocalFile) {
            $pending = Join-Path $deps ([IO.Path]::GetRandomFileName())
            Invoke-WebRequest -Uri $Url -OutFile $pending
            $LocalFile = $pending
        }
        if ((Get-FileHash -LiteralPath $LocalFile -Algorithm SHA256).Hash -ne $Digest) {
            throw "$Name checksum mismatch. Check the official release before continuing."
        }
        $source = (Resolve-Path -LiteralPath $LocalFile).Path
        if ($source -ne $cached) { Copy-Item -LiteralPath $source -Destination $cached -Force }
        return $cached
    } finally {
        if ($pending -and (Test-Path -LiteralPath $pending)) { Remove-Item -LiteralPath $pending }
    }
}

$version = $props.BepInExVersion
$asset = "BepInEx_win_x64_$version.zip"
$url = "https://github.com/BepInEx/BepInEx/releases/download/v$version/$asset"
$cached = Get-RatLabCachedArchive $asset $url $props.BepInExSha256 $Archive
if ($ForPackage -or $DoorstopArchive) {
    $source = (Get-Content -LiteralPath "$root/notices/sources.json" -Raw | ConvertFrom-Json).UnityDoorstop
    $name = "UnityDoorstop-$($source.version)-source.zip"
    $url = "https://codeload.github.com/NeighTools/UnityDoorstop/zip/refs/tags/v$($source.version)"
    if ($source.source_url -cne $url) { throw 'Check UnityDoorstop source URL in notices/sources.json.' }
    $null = Get-RatLabCachedArchive $name $url $source.source_sha256 $DoorstopArchive
    Write-Host "$name verified and cached without extraction."
}
# Only the verified loader is unpacked for compilation. Never run or unpack Doorstop source.
[IO.Compression.ZipFile]::ExtractToDirectory($cached, $deps, $true)
Write-Host "BepInEx $version verified and extracted into .deps."
