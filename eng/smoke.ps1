#Requires -Version 7.0
# Windows-only. Exercise the real HarmonyX with synthetic game objects in isolated CLR processes.
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'The Harmony smoke test requires Windows and .NET Framework 4.8.' }
$root = Split-Path $PSScriptRoot
$base = Join-Path $root '.artifacts/smoke'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$dotnet = Split-Path (Get-Command dotnet).Source
$compiler = Get-ChildItem "$dotnet\sdk\10.*\Roslyn\bincore\csc.dll" | Select-Object -Last 1 -ExpandProperty FullName
if (!$compiler) { throw 'Install the .NET 10 SDK.' }
New-Item -Type Directory -Path $base -Force | Out-Null
foreach ($library in '0Harmony','MonoMod.Utils','MonoMod.RuntimeDetour','Mono.Cecil') {
    Copy-Item -LiteralPath "$root/.deps/BepInEx/core/$library.dll" -Destination $base -Force
}
$flags = @('/noconfig','/nologo','/langversion:10','/nostdlib','/codepage:65001','/warnaserror+',
    "/r:$framework\mscorlib.dll", "/r:$framework\System.dll", "/r:$framework\System.Core.dll", '/r:0Harmony.dll')
function Compile-Fixture {
    & dotnet $compiler @flags @args
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $args" }
}

Push-Location $base
try {
    $fixture = "$root/tests/RatLab.Smoke"
    Compile-Fixture /out:Engine.dll /target:library "$root/tests/TestTransport.cs" "$fixture/Engine.cs" "$fixture/World.cs"
    $flags += '/r:Engine.dll'
    foreach ($mod in 'API','Multiplayer','QoL','Advanced') {
        $paths = Get-ChildItem "$root/src/RatLab.$mod" -Recurse -Filter '*.cs' |
            Where-Object FullName -NotMatch '[\\/](bin|obj)[\\/]' | Select-Object -ExpandProperty FullName
        Compile-Fixture /target:library "/out:RatLab.$mod.dll" @paths
        if ($mod -eq 'API') { $flags += '/r:RatLab.API.dll' }
    }
    Compile-Fixture /out:Run.exe /target:exe "$fixture/Scenarios.cs"
    foreach ($mask in 0..7) {
        & .\Run.exe $mask
        if ($LASTEXITCODE -ne 0) { throw "Simulated module combination $mask failed." }
    }
} finally {
    Pop-Location
}
