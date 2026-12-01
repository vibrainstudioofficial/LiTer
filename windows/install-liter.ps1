# LiTer for Windows — Lightweight Alpine WSL2 + Native Docker Engine Installer
# License: GNU GPLv3
param(
    [string]$DistroName = "LiTer",
    [string]$InstallDir = "",
    [switch]$SkipWslConfig,
    [switch]$Force
)

$ErrorActionPreference = "Stop"

$WinDir = $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($InstallDir)) {
    $InstallDir = Join-Path $WinDir "data"
}
$CacheDir   = Join-Path $WinDir "cache"
$SetupSh    = Join-Path $WinDir "scripts\setup-alpine.sh"

# Official Alpine Linux minirootfs (x86_64, ~3.4 MB)
$FallbackAlpineUrl = "https://dl-cdn.alpinelinux.org/alpine/v3.21/releases/x86_64/alpine-minirootfs-3.21.3-x86_64.tar.gz"

function Write-Step([string]$Msg) {
    Write-Host "`n[LiTer] $Msg" -ForegroundColor Green
}

function Get-LatestAlpineMiniRootfsUrl {
    try {
        $yamlUrl = "https://dl-cdn.alpinelinux.org/alpine/latest-stable/releases/x86_64/latest-releases.yaml"
        $yaml = (curl.exe -fsSL --max-time 10 $yamlUrl) -join "`n"
        if ($yaml -match "file:\s*(alpine-minirootfs-[0-9\.]+-x86_64\.tar\.gz)") {
            $file = $Matches[1]
            return "https://dl-cdn.alpinelinux.org/alpine/latest-stable/releases/x86_64/$file"
        }
    } catch {
        # Fall back silently to pinned stable release
    }
    return $FallbackAlpineUrl
}

# 1. Verify WSL2 is available
Write-Step "Checking WSL2 availability..."
if (-not (Get-Command wsl.exe -ErrorAction SilentlyContinue)) {
    throw "wsl.exe not found. Please enable WSL2 first by running 'wsl --install --no-distribution' in an Administrator PowerShell, then reboot."
}

$existingDistros = (wsl.exe -l -q 2>$null | ForEach-Object { ($_ -replace "`0", "").Trim() }) | Where-Object { $_ -ne "" }
if ($existingDistros -contains $DistroName) {
    if (-not $Force) {
        Write-Host "[LiTer] Distro '$DistroName' is already installed." -ForegroundColor Yellow
        Write-Host "        Run '.\LiTer.cmd' to open it, or re-run with -Force to reinstall cleanly."
        exit 0
    }
    Write-Step "Removing existing '$DistroName' distro (-Force)..."
    wsl.exe --terminate $DistroName 2>$null | Out-Null
    wsl.exe --unregister $DistroName
}

# 2. Download Alpine minirootfs (~3.4 MB)
New-Item -ItemType Directory -Force -Path $InstallDir, $CacheDir | Out-Null
$RootfsUrl  = Get-LatestAlpineMiniRootfsUrl
$RootfsName = Split-Path -Leaf $RootfsUrl
$RootfsFile = Join-Path $CacheDir $RootfsName
$PartFile   = "$RootfsFile.part"

if (-not (Test-Path $RootfsFile) -or (Get-Item $RootfsFile).Length -lt 1MB) {
    Write-Step "Downloading Alpine Linux minirootfs ($RootfsName)..."
    try {
        curl.exe -fSL --retry 3 --retry-delay 2 -o $PartFile $RootfsUrl
        if ($LASTEXITCODE -ne 0) { throw "Failed to download Alpine minirootfs" }
        Move-Item -Force $PartFile $RootfsFile
    } catch {
        if (Test-Path $PartFile) { Remove-Item -Force $PartFile }
        throw
    }
} else {
    Write-Step "Using cached Alpine minirootfs: $RootfsFile"
}

# 3. Import Alpine as WSL2 distro into $InstallDir (keeps C: drive clean if run on D:)
Write-Step "Importing '$DistroName' (WSL2) into $InstallDir..."
wsl.exe --import $DistroName $InstallDir $RootfsFile --version 2
if ($LASTEXITCODE -ne 0) {
    throw "wsl --import failed. Ensure WSL2 and Virtual Machine Platform are enabled ('wsl --install --no-distribution')."
}

# 4. Enable sparseVhd so ext4.vhdx shrinks automatically when Docker images are pruned
Write-Step "Enabling sparseVhd=true for automatic disk space reclamation..."
wsl.exe --manage $DistroName --set-sparse true 2>$null | Out-Null

# 5. Provision Alpine inside WSL2 (Bash, Docker Engine, Docker Compose, clip-get/set, liter-help)
Write-Step "Provisioning Alpine with Docker Engine, Docker Compose, Bash, and LiTer CLI..."
$setupContent = (Get-Content -Raw -Path $SetupSh) -replace "`r`n", "`n"
$setupContent | wsl.exe -d $DistroName -u root -- /bin/sh -s
if ($LASTEXITCODE -ne 0) {
    throw "Provisioning inside Alpine failed (exit code $LASTEXITCODE)."
}

# 6. Optionally suggest / install memory-friendly ~/.wslconfig if none exists
$userWslConfig = Join-Path $env:USERPROFILE ".wslconfig"
if (-not $SkipWslConfig -and -not (Test-Path $userWslConfig)) {
    Write-Step "Creating memory-friendly $userWslConfig (autoMemoryReclaim=gradual)..."
    Copy-Item (Join-Path $WinDir "config\wslconfig.example") $userWslConfig
} elseif (Test-Path $userWslConfig) {
    Write-Host "[LiTer] Existing $userWslConfig preserved (see windows\config\wslconfig.example for recommended RAM-saving settings)." -ForegroundColor Cyan
}

# 7. Restart distro once so /etc/wsl.conf [boot] command starts dockerd cleanly
Write-Step "Restarting '$DistroName' to activate /etc/wsl.conf auto-boot (dockerd)..."
wsl.exe --terminate $DistroName 2>$null | Out-Null

Write-Host ""
Write-Host "==========================================================" -ForegroundColor Green
Write-Host " LiTer for Windows (Alpine WSL2 + Docker) is READY!" -ForegroundColor Green
Write-Host "==========================================================" -ForegroundColor Green
Write-Host "  Start terminal : .\LiTer.cmd"
Write-Host "  Stop VM (0 MB) : .\liter-stop.cmd"
Write-Host "  Enable autostart on Windows logon : .\enable-autostart.ps1"
Write-Host "  Install location                  : $InstallDir"
Write-Host ""
