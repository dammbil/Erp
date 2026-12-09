@echo off
rem Installation de l'ERP (service Windows + PostgreSQL). Double-cliquez, puis acceptez l'elevation administrateur.
net session >nul 2>&1 || (powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs" & exit /b)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Installer-ERP.ps1" %*
pause
