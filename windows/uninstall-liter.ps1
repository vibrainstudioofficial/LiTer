# Cleanly uninstalls LiTer Windows (autostart task, WSL2 distro, and optional data/cache folders)
param(
    [string]$DistroName = "LiTer",
    [string]$TaskName   = "LiTer-Docker-Autostart",
    [switch]$PurgeCache
)

$ErrorActionPreference = "Stop"
$WinDir   = $PSScriptRoot
$DataDir  = Join-Path $WinDir "data"
$CacheDir = Join-Path $WinDir "cache"

if (Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue) {
    Write-Host "[LiTer] Removing autostart task '$TaskName'..."
    Stop-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
    Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
}

Write-Host "[LiTer] Terminating and unregistering WSL2 distro '$DistroName'..."
wsl.exe --terminate $DistroName 2>$null | Out-Null
wsl.exe --unregister $DistroName 2>$null | Out-Null

if (Test-Path $DataDir) {
    Remove-Item -Recurse -Force $DataDir
    Write-Host "[LiTer] Removed $DataDir"
}

if ($PurgeCache -and (Test-Path $CacheDir)) {
    Remove-Item -Recurse -Force $CacheDir
    Write-Host "[LiTer] Removed $CacheDir"
}

Write-Host "[LiTer] Uninstall complete." -ForegroundColor Green
