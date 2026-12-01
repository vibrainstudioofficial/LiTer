# Registers a hidden Windows logon Scheduled Task to autostart LiTer + dockerd in the background
param(
    [string]$DistroName = "LiTer",
    [string]$TaskName   = "LiTer-Docker-Autostart"
)

$ErrorActionPreference = "Stop"

# Run wsl.exe hidden via wscript/powershell so no console window flashes on Windows logon
$actionArgs = "-NoProfile -WindowStyle Hidden -Command `"wsl.exe -d $DistroName --exec /usr/local/bin/liter-keepalive`""
$action     = New-ScheduledTaskAction -Execute "powershell.exe" -Argument $actionArgs
$trigger    = New-ScheduledTaskTrigger -AtLogOn -User $env:USERNAME
$settings   = New-ScheduledTaskSettingsSet `
    -AllowStartIfOnBatteries `
    -DontStopIfGoingOnBatteries `
    -ExecutionTimeLimit (New-TimeSpan -Seconds 0) `
    -RestartCount 3 `
    -RestartInterval (New-TimeSpan -Minutes 1)

Register-ScheduledTask `
    -TaskName $TaskName `
    -Action $action `
    -Trigger $trigger `
    -Settings $settings `
    -Description "Autostarts LiTer Alpine WSL2 and native Docker Engine (dockerd) silently on Windows logon." `
    -Force | Out-Null

Write-Host "[LiTer] Autostart enabled! Scheduled Task '$TaskName' will start dockerd silently on logon." -ForegroundColor Green
Write-Host "        To start it right now without rebooting: Start-ScheduledTask -TaskName '$TaskName'"
Write-Host "        To disable later: .\disable-autostart.ps1"
