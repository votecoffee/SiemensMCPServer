@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build\Start-Desktop.ps1" %*
if errorlevel 1 pause
exit /b %ERRORLEVEL%
