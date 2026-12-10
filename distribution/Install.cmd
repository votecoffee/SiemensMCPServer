@echo off
setlocal
rem Installs the prebuilt desktop app and its Start menu shortcut. No SDK required.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build\Install-PortableDesktop.ps1" -Run %*
if errorlevel 1 pause
exit /b %ERRORLEVEL%
