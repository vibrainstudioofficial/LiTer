@echo off
setlocal
set "DISTRO=LiTer"

where wt.exe >nul 2>&1
if %ERRORLEVEL%==0 (
    start "" wt.exe --title "LiTer - Linux Terminal" --tabColor "#121216" wsl.exe -d "%DISTRO%" --cd ~
) else (
    wsl.exe -d "%DISTRO%" --cd ~
)
endlocal
