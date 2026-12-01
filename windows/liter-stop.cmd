@echo off
setlocal
set "DISTRO=LiTer"

echo [LiTer] Stopping WSL2 distro "%DISTRO%" to release RAM...
wsl.exe --terminate "%DISTRO%"
if %ERRORLEVEL%==0 (
    echo [LiTer] Stopped cleanly.
) else (
    echo [LiTer] Distro "%DISTRO%" was not running or not installed.
)
endlocal
