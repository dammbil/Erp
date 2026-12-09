<#
.SYNOPSIS
  Sauvegarde la base de l'ERP (pg_dump, format personnalisé) et les clés de chiffrement des secrets.
  Lancé chaque jour par la tâche planifiée « ERP - Sauvegarde » ; peut aussi être lancé à la main (Sauvegarder.cmd).
#>
param(
    [string]$DossierDonnees = (Join-Path $env:ProgramData "ERP"),
    [string]$Destination,
    [int]$JoursConserves = 30
)

. (Join-Path $PSScriptRoot "Commun.ps1")
$inst = Lire-Installation $DossierDonnees
$cx = Lire-Connexion $inst
if (-not $Destination) { $Destination = Join-Path $DossierDonnees "sauvegardes" }
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$horodatage = Get-Date -Format "yyyyMMdd-HHmm"
$fichier = Join-Path $Destination "erp-$horodatage.dump"
$journal = Join-Path $DossierDonnees "journaux\sauvegarde.log"

$env:PGPASSWORD = $cx.MotDePasse
try {
    & (Join-Path $inst.PgBin "pg_dump.exe") -h $cx.Hote -p $cx.Port -U $cx.Utilisateur -d $cx.Base -Fc -f $fichier
    if ($LASTEXITCODE -ne 0) { throw "pg_dump a échoué (code $LASTEXITCODE)." }
} finally { Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue }

# Clés de chiffrement (certificat de signature, mots de passe TTN, SMTP…) : sans elles, ces secrets sont illisibles après restauration.
Compress-Archive -Path (Join-Path $DossierDonnees "cles\*"), (Join-Path $DossierDonnees "config\erp.json") `
    -DestinationPath (Join-Path $Destination "erp-$horodatage-cles.zip") -Force -ErrorAction SilentlyContinue

Get-ChildItem $Destination -File | Where-Object { $_.Name -like "erp-*" -and $_.LastWriteTime -lt (Get-Date).AddDays(-$JoursConserves) } | Remove-Item -Force
$taille = [math]::Round((Get-Item $fichier).Length / 1MB, 1)
Add-Content -Path $journal -Value "$(Get-Date -Format s)  $fichier  $taille Mo" -Encoding UTF8
Write-Host "Sauvegarde : $fichier ($taille Mo)" -ForegroundColor Green
