<#
.SYNOPSIS
  Restaure une sauvegarde de la base de l'ERP (fichier .dump). La base actuelle est remplacée : une sauvegarde en est faite avant.
.EXAMPLE
  .\Restaurer-ERP.ps1 -Fichier "C:\ProgramData\ERP\sauvegardes\erp-20261209-2100.dump"
#>
param([Parameter(Mandatory = $true)][string]$Fichier, [string]$DossierDonnees = (Join-Path $env:ProgramData "ERP"))

. (Join-Path $PSScriptRoot "Commun.ps1")
Verifier-Administrateur
if (-not (Test-Path $Fichier)) { throw "Fichier introuvable : $Fichier" }
$inst = Lire-Installation $DossierDonnees
$cx = Lire-Connexion $inst

$ok = Read-Host "La base « $($cx.Base) » va être remplacée par $Fichier. Tapez OUI pour continuer"
if ($ok -ne "OUI") { Write-Host "Restauration abandonnée."; exit 1 }

Ecrire-Etape "Sauvegarde de la base actuelle"
& (Join-Path $PSScriptRoot "Sauvegarder-ERP.ps1") -DossierDonnees $DossierDonnees

Ecrire-Etape "Arrêt du service"
Stop-Service $inst.Service -Force -ErrorAction SilentlyContinue
Start-Sleep 3

Ecrire-Etape "Restauration"
$env:PGPASSWORD = $cx.MotDePasse
try {
    & (Join-Path $inst.PgBin "pg_restore.exe") -h $cx.Hote -p $cx.Port -U $cx.Utilisateur -d $cx.Base --clean --if-exists --no-owner --role=$($cx.Utilisateur) $Fichier
    if ($LASTEXITCODE -ne 0) { Ecrire-Alerte "pg_restore a signalé des avertissements (code $LASTEXITCODE) : vérifiez les données." }
} finally { Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue }

Start-Service $inst.Service
if (Attendre-Demarrage $inst.Port) { Write-Host "Restauration terminée : http://localhost:$($inst.Port)" -ForegroundColor Green }
Ecrire-Alerte "Si la sauvegarde vient d'un autre serveur, restaurez aussi ses clés (archive erp-…-cles.zip, dossier « cles ») pour relire les secrets enregistrés."
