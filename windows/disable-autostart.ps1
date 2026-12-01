# Removes the LiTer Windows autostart Scheduled Task
param(
    [string]$TaskName = "LiTer-Docker-Autostart"
)

$ErrorActionPreference = "Stop"

if (Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue) {
    Stop-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
    Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
    Write-Host "[LiTer] Autostart task '$TaskName' removed." -ForegroundColor Green
} else {
    Write-Host "[LiTer] Autostart task '$TaskName' was not registered." -ForegroundColor Yellow
}
