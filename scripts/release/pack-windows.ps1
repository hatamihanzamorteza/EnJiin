# Packs the EnJiin Windows release(s) from published directories.
# Usage:
#   powershell -File scripts/release/pack-windows.ps1 -Version 0.2.1 `
#       -Channel win -PackDir publish/win-x64 -OutputDir releases `
#       -Prerequisites [-Msi] [-SplashImage path] [-ReleaseNotes notes.md] `
#       [-SignArgs "from secret"]
#
# Prerequisites live HERE, once, and no caller ever spells out a
# framework list (ADR 0019): the framework-dependent package is packed
# with -Prerequisites, which bundles every runtime the app needs on a
# clean machine; the self-contained package is packed without it and
# MUST stay without it (ADR 0008: the variants are never combined).
# The drift this rule removed: the nightly channel once packed without
# the Visual C++ Redistributable, so a clean machine got an app whose
# native SkiaSharp/ANGLE libraries could not load.
#
# The framework-dependent package MUST pass -Prerequisites (the
# installer then accepts an installed .NET 10 runtime and installs one
# only if missing); the self-contained package MUST NOT (ADR 0008: the
# variants are never combined). The prerequisite list also names the
# Visual C++ 2022 Redistributable for x64 (vcredist143-x64), which the
# EDB PostgreSQL binaries - provisioned as a component - need on a
# clean machine. The same script runs in CI and locally.
param(
    [Parameter(Mandatory = $true)]
    [string]$Version,

    [Parameter(Mandatory = $true)]
    [string]$Channel,

    [Parameter(Mandatory = $true)]
    [string]$PackDir,

    [Parameter(Mandatory = $true)]
    [string]$OutputDir,

    [string]$Icon = "src/GameStudio.Desktop/assets/enjiin-icon.ico",

    # The single source of truth for the runtime prerequisites of the
    # framework-dependent package (ADR 0019). The nightly and release
    # workflows both pass -Prerequisites and never name a framework;
    # the pack-parity test fails the build when a caller does.
    [switch]$Prerequisites,

    [string]$SplashImage = "src/GameStudio.UI/assets/enjiin-icon-256.png",

    [switch]$Msi,

    [string]$ReleaseNotes = "",

    [string]$SignArgs = ""
)

$ErrorActionPreference = "Stop"

# net10.0-x64-runtime:  the .NET 10 desktop runtime the app targets.
# vcredist143-x64:      the Visual C++ 2022 Redistributable the native
#                      SkiaSharp/ANGLE and EDB PostgreSQL binaries need.
$PrerequisiteFrameworks = "net10.0-x64-runtime,vcredist143-x64"

if (-not (Test-Path $PackDir)) {
    Write-Error "The publish directory '$PackDir' does not exist. Run dotnet publish first."
}

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

$arguments = @(
    "vpk",
    "pack",
    "--packId", "EnJiin",
    "--packVersion", $Version,
    "--packTitle", "EnJiin",
    "--packAuthors", "hatamihanzamorteza",
    "--channel", $Channel,
    "--packDir", $PackDir,
    "--mainExe", "EnJiin.exe",
    "--icon", $Icon,
    "--shortcuts", "Desktop,StartMenuRoot",
    "--outputDir", $OutputDir
)

if ($Prerequisites) {
    $arguments += @("--framework", $PrerequisiteFrameworks)
}

if ($SplashImage -ne "" -and (Test-Path $SplashImage)) {
    # vpk shows the image (png/jpg/gif) while the Setup.exe installs.
    $arguments += @("--splashImage", $SplashImage)
}
else {
    Write-Host "::notice::No installer splash image found at '$SplashImage'; the Setup.exe falls back to a plain progress bar."
}

if ($Msi) {
    $arguments += "--msi"
}

if ($ReleaseNotes -ne "" -and (Test-Path $ReleaseNotes)) {
    $arguments += @("--releaseNotes", $ReleaseNotes)
}

if ($SignArgs -ne "") {
    $arguments += @("--signParams", $SignArgs)
}
else {
    Write-Host "::notice::Windows package is unsigned (no signing configuration); labelled as a development build."
}

Write-Host "Packing EnJiin $Version for channel $Channel from $PackDir (prerequisites: $(if ($Prerequisites) { $PrerequisiteFrameworks } else { 'none, self-contained' }))"
& dotnet @arguments

if ($LASTEXITCODE -ne 0) {
    Write-Error "vpk pack failed with exit code $LASTEXITCODE."
}
