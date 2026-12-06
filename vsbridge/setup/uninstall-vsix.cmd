@echo off
setlocal
rem Removes TcAgent from Visual Studio 2022. Close Visual Studio first.
rem %LOCALAPPDATA%\TcAgent and the entries in the AI clients stay (backups *.bak-* next to each config file).
rem Visual Studio 2022: its VSIXInstaller.exe (vswhere comes with every Visual Studio installer)
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%VSWHERE%" (echo Visual Studio 2022 not found ^(no vswhere.exe^). & goto :fail)
set "VSDIR="
for /f "usebackq delims=" %%d in (`"%VSWHERE%" -version [17.0^,18.0^) -latest -property installationPath`) do set "VSDIR=%%d"
if not defined VSDIR (echo Visual Studio 2022 not found. & goto :fail)
set "VSIXINSTALLER=%VSDIR%\Common7\IDE\VSIXInstaller.exe"
if not exist "%VSIXINSTALLER%" (echo VSIXInstaller.exe not found in "%VSDIR%". & goto :fail)
echo Removing TcAgent (TcAgentBridge.86c8609c) ...
"%VSIXINSTALLER%" /uninstall:TcAgentBridge.86c8609c
if errorlevel 1 (echo VSIXInstaller reported an error - maybe TcAgent was not installed. & goto :fail)
echo Done.
pause
exit /b 0

:fail
echo.
pause
exit /b 1
