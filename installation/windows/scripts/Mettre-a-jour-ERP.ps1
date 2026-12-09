<#
.SYNOPSIS
  Met à jour l'ERP avec la version de ce paquet : sauvegarde de la base, arrêt du service, remplacement du programme, redémarrage.
  La configuration, les clés et les données sont conservées ; la base est mise à niveau automatiquement au démarrage.
#>
param([string]$DossierDonnees = (Join-Path $env:ProgramData "ERP"), [switch]$SansSauvegarde)

. (Join-Path $PSScriptRoot "Commun.ps1")
Verifier-Administrateur
$inst = Lire-Installation $DossierDonnees
$paquet = Split-Path $PSScriptRoot -Parent
$sourceApp = Join-Path $paquet "app"
if (-not (Test-Path (Join-Path $sourceApp "Erp.Api.exe"))) { throw "Dossier « app » introuvable dans le paquet ($sourceApp)." }
$nouvelle = (Get-Item (Join-Path $sourceApp "Erp.Api.exe")).VersionInfo.ProductVersion
Write-Host "Mise à jour de l'ERP : $($inst.Version) -> $nouvelle" -ForegroundColor White

if (-not $SansSauvegarde) {
    Ecrire-Etape "Sauvegarde avant mise à jour"
    & (Join-Path $PSScriptRoot "Sauvegarder-ERP.ps1") -DossierDonnees $DossierDonnees
}

Ecrire-Etape "Arrêt du service"
Stop-Service $inst.Service -Force -ErrorAction SilentlyContinue
(Get-Service $inst.Service).WaitForStatus("Stopped", (New-TimeSpan -Seconds 60))
Start-Sleep 2

Ecrire-Etape "Remplacement du programme"
& robocopy $sourceApp (Join-Path $inst.Dossier "app") /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Copie des fichiers impossible (robocopy $LASTEXITCODE)." }
& robocopy $PSScriptRoot (Join-Path $inst.Dossier "scripts") /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
if (Test-Path (Join-Path $paquet "teif")) { & robocopy (Join-Path $paquet "teif") (Join-Path $DossierDonnees "teif") /E /XO /NFL /NDL /NJH /NJS /NP | Out-Null }

$inst.Version = $nouvelle
$inst | Add-Member -NotePropertyName MisAJourLe -NotePropertyValue (Get-Date).ToString("s") -Force
Ecrire-Fichier (Join-Path $DossierDonnees "installation.json") ($inst | ConvertTo-Json)

Ecrire-Etape "Redémarrage (mise à niveau de la base)"
Start-Service $inst.Service
if (Attendre-Demarrage $inst.Port 300) { Write-Host "Mise à jour terminée : http://localhost:$($inst.Port)" -ForegroundColor Green }
else { Ecrire-Alerte "L'ERP ne répond pas encore : consultez l'Observateur d'événements (Application, source « ERP »)." }
