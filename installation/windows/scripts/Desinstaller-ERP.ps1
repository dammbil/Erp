<#
.SYNOPSIS
  Désinstalle l'ERP : service, tâche de sauvegarde, règle de pare-feu et programme.
  La base de données, PostgreSQL et le dossier des données (configuration, clés, sauvegardes) sont conservés,
  sauf avec -SupprimerDonnees (une dernière sauvegarde est alors copiée sur le Bureau).
#>
param([string]$DossierDonnees = (Join-Path $env:ProgramData "ERP"), [switch]$SupprimerDonnees)

. (Join-Path $PSScriptRoot "Commun.ps1")
Verifier-Administrateur
$inst = Lire-Installation $DossierDonnees

if ($SupprimerDonnees) {
    $ok = Read-Host "La base « erp » et $DossierDonnees seront SUPPRIMÉS. Tapez SUPPRIMER pour continuer"
    if ($ok -ne "SUPPRIMER") { Write-Host "Désinstallation abandonnée."; exit 1 }
    $bureau = [Environment]::GetFolderPath("Desktop")
    & (Join-Path $PSScriptRoot "Sauvegarder-ERP.ps1") -DossierDonnees $DossierDonnees -Destination (Join-Path $bureau "Sauvegarde ERP")
}

Ecrire-Etape "Service et tâches"
Stop-Service $inst.Service -Force -ErrorAction SilentlyContinue
& sc.exe delete $inst.Service | Out-Null
Unregister-ScheduledTask -TaskName "ERP - Sauvegarde" -Confirm:$false -ErrorAction SilentlyContinue
Get-NetFirewallRule -DisplayName "ERP (TCP *" -ErrorAction SilentlyContinue | Remove-NetFirewallRule

if ($SupprimerDonnees) {
    Ecrire-Etape "Base de données"
    $cx = Lire-Connexion $inst
    $super = Read-Host "Utilisateur PostgreSQL administrateur (postgres)"
    if (-not $super) { $super = "postgres" }
    $mdp = En-Clair (Read-Host "Mot de passe de « $super »" -AsSecureString)
    Psql $inst.PgBin $cx.Hote $cx.Port $super $mdp "postgres" "DROP DATABASE IF EXISTS $($cx.Base) WITH (FORCE)" | Out-Null
    Psql $inst.PgBin $cx.Hote $cx.Port $super $mdp "postgres" "DROP ROLE IF EXISTS erp" | Out-Null
}

Ecrire-Etape "Programme"
$dossierProg = $inst.Dossier
Set-Location $env:TEMP
Remove-Item -Recurse -Force (Join-Path $dossierProg "app") -ErrorAction SilentlyContinue
if ($SupprimerDonnees) { Remove-Item -Recurse -Force $DossierDonnees -ErrorAction SilentlyContinue }
# Le dossier des scripts (celui-ci) est supprimé à la fin, une fois PowerShell sorti.
Start-Process cmd.exe -ArgumentList "/c timeout /t 3 >nul & rmdir /s /q `"$dossierProg`"" -WindowStyle Hidden
Write-Host "ERP désinstallé." -ForegroundColor Green
if (-not $SupprimerDonnees) { Write-Host "Données conservées : base « erp » et $DossierDonnees (réinstallation possible sans perte)." }
