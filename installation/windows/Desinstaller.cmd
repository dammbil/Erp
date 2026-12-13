@echo off
rem Desinstallation de l'ERP (la base et les donnees sont conservees).
net session >nul 2>&1 || (powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs" & exit /b)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Desinstaller-ERP.ps1" %*
pause
