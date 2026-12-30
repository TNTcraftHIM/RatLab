#Requires -Version 7.4
using namespace Microsoft.CodeAnalysis
using namespace Microsoft.CodeAnalysis.CSharp
using namespace System.Collections.Generic
using namespace System.IO

# Ask MSBuild for evaluated source paths only. Resolve project references as in-memory
# symbols, never from yesterday's bin folder. No restore, build target or DLL emission.
[CmdletBinding()]
param(
    [string[]]$Project,
    [string]$GameDir = $env:RATLAB_GAME_DIR
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if (!$GameDir) { throw 'Set RATLAB_GAME_DIR or supply -GameDir.' }
$game = (Get-Item -LiteralPath $GameDir).FullName
if (!$Project) {
    $Project = @('src/RatLab.*/*.csproj','extensions/RatLab.*/*.csproj','extensions/Practice/*.csproj') |
        ForEach-Object { Get-ChildItem -Path (Join-Path $root $_) -File } | Select-Object -ExpandProperty FullName
}
$versions = [xml](Get-Content -LiteralPath "$root/Directory.Build.targets" -Raw)
$versionTemplate = $versions.Project.Target.WriteLinesToFile.Lines
$projects = @{}
$references = @{}
$errorsFound = [List[string]]::new()
function Read-RatLabReference([string]$File) {
    if (!$references.ContainsKey($File)) {
        $references[$File] = [MetadataReference]::CreateFromFile($File)
    }
    $references[$File]
}
function Test-RatLabSource([string]$Path) {
    $file = (Get-Item -LiteralPath $Path).FullName
    if ($projects.ContainsKey($file)) { return $projects[$file] }
    $lines = & dotnet msbuild $file -nologo -nr:false "-p:GameDir=$game" -p:Configuration=Release `
        -getProperty:AssemblyName,Version,TargetFramework,LangVersion,DefineConstants,NetCoreTargetingPackRoot,RatLabVersionClass `
        -getItem:Compile,Reference,ProjectReference
    if ($LASTEXITCODE) { throw "Cannot read project $file" }
    $info = ($lines -join [Environment]::NewLine) | ConvertFrom-Json
    $p = $info.Properties
    if ($p.TargetFramework -ne 'netstandard2.1' -or $p.LangVersion -ne '10.0') {
        throw "Review compiler and targeting pack for $file"
    }
    $ref = [List[MetadataReference]]::new()
    $pack = Join-Path $p.NetCoreTargetingPackRoot 'NETStandard.Library.Ref/2.1.0/ref/netstandard2.1'
    foreach ($dll in Get-ChildItem -LiteralPath $pack -Filter '*.dll' -File) {
        $ref.Add((Read-RatLabReference $dll.FullName))
    }
    foreach ($dll in $info.Items.Reference) {
        $ref.Add((Read-RatLabReference $dll.FullPath))
    }
    foreach ($dependency in $info.Items.ProjectReference) {
        $related = Test-RatLabSource $dependency.FullPath
        $ref.Add($related.ToMetadataReference())
    }
    $defines = [string[]]($p.DefineConstants.Split(';', [StringSplitOptions]::RemoveEmptyEntries) + 'NETSTANDARD' + 'NETSTANDARD2_1')
    $parse = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp10).WithPreprocessorSymbols($defines)
    $sources = [List[SyntaxTree]]::new()
    foreach ($source in $info.Items.Compile) {
        $sources.Add([CSharpSyntaxTree]::ParseText([File]::ReadAllText($source.FullPath), $parse, $source.FullPath))
    }
    if ($p.RatLabVersionClass) {
        $code = $versionTemplate.Replace('$(RatLabVersionClass)', $p.RatLabVersionClass).Replace('$(Version)', $p.Version).Replace('%3B',';')
        $sources.Add([CSharpSyntaxTree]::ParseText($code, $parse, 'RatLabVersion.g.cs'))
    }
    $options = [CSharpCompilationOptions]::new([OutputKind]::DynamicallyLinkedLibrary).WithConcurrentBuild($false)
    $compilation = [CSharpCompilation]::Create($p.AssemblyName, $sources, $ref, $options)
    $issues = 0
    foreach ($d in $compilation.GetDiagnostics()) {
        if ($d.Severity -in [DiagnosticSeverity]::Error,[DiagnosticSeverity]::Warning) {
            $issues++
            $errorsFound.Add($d.ToString())
        }
    }
    Write-Host "$($p.AssemblyName) · $($sources.Count) inputs · $issues diagnostics"
    $projects[$file] = $compilation
    return $compilation
}
$prior = $env:DOTNET_CLI_USE_MSBUILD_SERVER
try {
    $env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
    foreach ($file in $Project) { $null = Test-RatLabSource $file }
    if ($errorsFound.Count) {
        $errorsFound | Select-Object -First 20 | ForEach-Object { Write-Host $_ }
        throw "$($errorsFound.Count) C# source diagnostics."
    }
    Write-Host "Verified $($projects.Count) project(s). No assemblies produced. Runtime patches and assets need separate tests."
} finally {
    $env:DOTNET_CLI_USE_MSBUILD_SERVER = $prior
}
