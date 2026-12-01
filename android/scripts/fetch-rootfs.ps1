# Downloads the official Debian 13 (Trixie) ARM64 rootfs tarball for offline APK bundling
param(
    [switch]$Force
)

$ErrorActionPreference = "Stop"

$RootDir    = Split-Path -Parent $PSScriptRoot
$AssetsDir  = Join-Path $RootDir "app\src\main\assets"
$TargetFile = Join-Path $AssetsDir "debian-arm64-rootfs.tar.xz"
$PartFile   = "$TargetFile.part"
$Url        = "https://github.com/termux/proot-distro/releases/download/v4.29.0/debian-trixie-aarch64-pd-v4.29.0.tar.xz"

if (-not $Force -and (Test-Path $TargetFile) -and (Get-Item $TargetFile).Length -gt 10MB) {
    $existing = Get-Item $TargetFile
    Write-Host ("Debian rootfs already present: {0} ({1:N2} MB). Use -Force to re-download." -f $existing.FullName, ($existing.Length / 1MB))
    exit 0
}

New-Item -ItemType Directory -Force -Path $AssetsDir | Out-Null

try {
    Write-Host "Downloading Debian ARM64 rootfs from $Url ..."
    curl.exe -fSL --retry 3 --retry-delay 2 -C - -o $PartFile $Url
    if ($LASTEXITCODE -ne 0) { throw "curl exited with code $LASTEXITCODE" }

    Move-Item -Force $PartFile $TargetFile
    $item = Get-Item $TargetFile
    Write-Host ("Done! Saved {0} ({1:N2} MB)" -f $item.FullName, ($item.Length / 1MB))
}
catch {
    if (Test-Path $PartFile) { Remove-Item -Force $PartFile }
    throw
}
