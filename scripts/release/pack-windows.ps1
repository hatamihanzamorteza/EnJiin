# Packs the EnJiin Windows release(s) from published directories.
# Usage:
#   powershell -File scripts/release/pack-windows.ps1 -Version 0.2.1 `
#       -Channel win -PackDir publish/win-x64 -OutputDir releases `
#       -Icon assets/enjiin-icon.ico [-Msi] `
#       [-Framework "net10.0-x64-runtime,vcredist143-x64"] `
#       [-ReleaseNotes notes.md] [-SignArgs "from secret"]
#
# The framework-dependent package MUST pass -Framework (the installer
# then accepts an installed .NET 10 runtime and installs one only if
# missing); the self-contained package MUST NOT (ADR 0008: the variants
# are never combined). The framework-dependent list also names the
# Visual C++ 2022 Redistributable for x64 (vcredist143-x64), which the
# EDB PostgreSQL binaries - provisioned as a component - need on a clean
# machine. The same script runs in CI and locally.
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

    [string]$Framework = "",

    [switch]$Msi,

    [string]$ReleaseNotes = "",

    [string]$SignArgs = ""
)

$ErrorActionPreference = "Stop"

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

if ($Framework -ne "") {
    $arguments += @("--framework", $Framework)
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

Write-Host "Packing EnJiin $Version for channel $Channel from $PackDir"
& dotnet @arguments

if ($LASTEXITCODE -ne 0) {
    Write-Error "vpk pack failed with exit code $LASTEXITCODE."
}
