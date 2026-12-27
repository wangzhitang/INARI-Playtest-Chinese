param(
    [string]$GameDir = "",
    [string]$OutDll = ""
)

$ErrorActionPreference = "Stop"

# Auto-detect deployed game root (<GameRoot>\InariChineseMod\src\build.ps1 -> <GameRoot>)
if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $candidateRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))
    if (Test-Path (Join-Path $candidateRoot "Inari_Data\Managed")) {
        $GameDir = $candidateRoot
    } else {
        $pf86 = if (${env:ProgramFiles(x86)}) { ${env:ProgramFiles(x86)} } else { "C:\Program Files (x86)" }
        $GameDir = Join-Path $pf86 "Steam\steamapps\common\INARI Playtest"
    }
}

# Auto-detect output DLL path:
# - Deployed layout (...\InariChineseMod\src\build.ps1) -> ...\InariChineseMod\InariChineseMod.dll
# - Standalone layout                                   -> same directory as build.ps1
if ([string]::IsNullOrWhiteSpace($OutDll)) {
    if ((Split-Path -Leaf $PSScriptRoot) -ieq "src") {
        $OutDll = Join-Path (Split-Path -Parent $PSScriptRoot) "InariChineseMod.dll"
    } else {
        $OutDll = Join-Path $PSScriptRoot "InariChineseMod.dll"
    }
}

$CscExe = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$ManagedDir = Join-Path $GameDir "Inari_Data\Managed"
$SourceFile = Join-Path $PSScriptRoot "InariChineseMod.cs"

if (-not (Test-Path $CscExe)) {
    throw "csc.exe not found at $CscExe"
}
if (-not (Test-Path $ManagedDir)) {
    throw "Game Managed directory not found at $ManagedDir"
}
if (-not (Test-Path $SourceFile)) {
    throw "Source file not found at $SourceFile"
}

$RefNames = @(
    "mscorlib.dll",
    "netstandard.dll",
    "System.dll",
    "System.Core.dll",
    "UnityEngine.CoreModule.dll",
    "UnityEngine.AssetBundleModule.dll",
    "UnityEngine.TextRenderingModule.dll",
    "UnityEngine.TextCoreFontEngineModule.dll",
    "UnityEngine.UI.dll",
    "Unity.TextMeshPro.dll",
    "Unity.Localization.dll",
    "Unity.Addressables.dll",
    "Unity.ResourceManager.dll",
    "Unity.InputSystem.dll",
    "Newtonsoft.Json.dll",
    "Febucci.TextAnimator.Runtime.dll",
    "Inari.Runtime.dll"
)

$CscArgs = @(
    "/nologo",
    "/noconfig",
    "/nostdlib",
    "/target:library",
    "/optimize+",
    "/utf8output",
    "/warn:4",
    "/nowarn:1701",
    "/out:$OutDll"
)

foreach ($ref in $RefNames) {
    $refPath = Join-Path $ManagedDir $ref
    if (-not (Test-Path $refPath)) {
        throw "Required reference DLL missing: $refPath"
    }
    $CscArgs += "/r:$refPath"
}

$CscArgs += $SourceFile

Write-Host "[build] GameDir: $GameDir"
Write-Host "[build] Compiling $SourceFile -> $OutDll"
& $CscExe @CscArgs
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
}

$fi = Get-Item $OutDll
Write-Host "[build] OK: $($fi.FullName) ($($fi.Length) bytes)"
