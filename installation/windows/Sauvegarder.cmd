@echo off
rem Sauvegarde immediate de la base de l'ERP.
net session >nul 2>&1 || (powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs" & exit /b)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Sauvegarder-ERP.ps1" %*
pause
