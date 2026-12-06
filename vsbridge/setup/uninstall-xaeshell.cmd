@echo off
setlocal
rem TwinCAT XAE Shell package: removes TcAgent from the shell. Close the XAE Shell first; asks for administrator rights.
if not exist "%~dp0install-xaeshell.ps1" (echo install-xaeshell.ps1 not found - extract the whole ZIP. & goto :fail)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0install-xaeshell.ps1" -Uninstall
if errorlevel 1 goto :fail
pause
exit /b 0

:fail
echo.
pause
exit /b 1
