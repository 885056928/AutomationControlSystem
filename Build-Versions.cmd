@echo off
setlocal
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Build-Versions.ps1" %*
set "BuildExitCode=%errorlevel%"
echo.
if "%BuildExitCode%"=="0" (echo Build completed successfully.) else (echo Build failed. Exit code: %BuildExitCode%)
echo Press any key to close this window.
pause >nul
exit /b %BuildExitCode%
