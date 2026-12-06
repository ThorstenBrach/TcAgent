@echo off
setlocal
rem Installs TcAgent into Visual Studio 2022 (per user, no administrator rights). Close Visual Studio first.
rem Usage: double-click (takes the newest TcAgent-<version>.vsix in this folder) or: install-vsix.cmd <path of the .vsix>
rem Visual Studio 2022: its VSIXInstaller.exe (vswhere comes with every Visual Studio installer)
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%VSWHERE%" (echo Visual Studio 2022 not found ^(no vswhere.exe^). & goto :fail)
set "VSDIR="
for /f "usebackq delims=" %%d in (`"%VSWHERE%" -version [17.0^,18.0^) -latest -property installationPath`) do set "VSDIR=%%d"
if not defined VSDIR (echo Visual Studio 2022 not found. & goto :fail)
set "VSIXINSTALLER=%VSDIR%\Common7\IDE\VSIXInstaller.exe"
if not exist "%VSIXINSTALLER%" (echo VSIXInstaller.exe not found in "%VSDIR%". & goto :fail)
rem the package: given as argument, otherwise the newest TcAgent-*.vsix next to this file
set "VSIX=%~1"
if not defined VSIX for /f "delims=" %%f in ('dir /b /o:n "%~dp0TcAgent-*.vsix" 2^>nul') do set "VSIX=%~dp0%%f"
if not defined VSIX (echo No TcAgent-^<version^>.vsix next to this file - put it into "%~dp0" or pass its path. & goto :fail)
if not exist "%VSIX%" (echo Not found: "%VSIX%" & goto :fail)
echo Installing %VSIX% ...
"%VSIXINSTALLER%" "%VSIX%"
if errorlevel 1 (echo VSIXInstaller reported an error. & goto :fail)
echo Done. Start Visual Studio 2022 with a TwinCAT solution - TcAgent sets itself up on the first start.
pause
exit /b 0

:fail
echo.
pause
exit /b 1
