@echo off
rem Mise a jour de l'ERP installe avec la version de ce paquet (sauvegarde automatique avant).
net session >nul 2>&1 || (powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs" & exit /b)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Mettre-a-jour-ERP.ps1" %*
pause
