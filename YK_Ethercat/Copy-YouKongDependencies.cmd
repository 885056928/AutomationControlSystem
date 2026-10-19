@echo off
setlocal
if exist "%~dp0YK_Ethercat.csproj" goto source
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Copy-YouKongDependencies.ps1" -DestinationDirectory "%~dp0." %*
goto finished

:source
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Copy-YouKongDependencies.ps1" %*

:finished
set "YouKongExitCode=%errorlevel%"
echo.
if "%YouKongExitCode%"=="0" (echo Dependency collection completed.) else (echo Dependency collection failed. Exit code: %YouKongExitCode%)
echo Press any key to close this window.
pause >nul
exit /b %YouKongExitCode%
