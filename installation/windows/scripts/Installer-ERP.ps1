<#
.SYNOPSIS
  Installe l'ERP sur Windows : PostgreSQL (si absent), base de données, service Windows « ERP », pare-feu et sauvegarde quotidienne.

.DESCRIPTION
  À lancer en administrateur depuis le dossier décompressé du paquet (Installer.cmd le fait pour vous).
  Relancer le script sur une installation existante la répare (fichiers, service) sans toucher aux données.

.EXAMPLE
  .\Installer-ERP.ps1
  .\Installer-ERP.ps1 -Port 8080 -PgBin "D:\PostgreSQL\16\bin"
  .\Installer-ERP.ps1 -PgHote 192.168.1.20 -PgSuperUtilisateur postgres     # base sur un autre serveur
#>
param(
    [string]$Dossier = (Join-Path $env:ProgramFiles "ERP"),
    [string]$DossierDonnees = (Join-Path $env:ProgramData "ERP"),
    [int]$Port = 8090,
    [string]$PgHote = "localhost",
    [int]$PgPort = 5432,
    [string]$PgSuperUtilisateur = "postgres",
    [string]$PgSuperMotDePasse,
    [string]$PgBin,
    [ValidatePattern('^[a-z_][a-z0-9_]*$')][string]$Base = "erp",
    [string]$AdminLogin = "admin",
    [string]$AdminMotDePasse,
    [string]$HeureSauvegarde = "21:00",
    [switch]$SansSauvegarde,
    [switch]$SansPareFeu
)

. (Join-Path $PSScriptRoot "Commun.ps1")
Verifier-Administrateur
$paquet = Split-Path $PSScriptRoot -Parent
$sourceApp = Join-Path $paquet "app"
if (-not (Test-Path (Join-Path $sourceApp "Erp.Api.exe"))) { throw "Dossier « app » introuvable dans le paquet ($sourceApp)." }
# Fichiers téléchargés : retire le marquage « provenant d'Internet »
Get-ChildItem $paquet -Recurse -File | Unblock-File -ErrorAction SilentlyContinue

Write-Host "Installation de l'ERP" -ForegroundColor White
Write-Host "  Programme : $Dossier"
Write-Host "  Données   : $DossierDonnees"
Write-Host "  Adresse   : http://localhost:$Port"

$fichierInstall = Join-Path $DossierDonnees "installation.json"
$fichierConfig = Join-Path $DossierDonnees "config\erp.json"
$reinstallation = Test-Path $fichierConfig

# ------------------------------------------------------------------ 1. PostgreSQL
Ecrire-Etape "PostgreSQL"
$local = $PgHote -in @("localhost", "127.0.0.1", ".")
$PgBin = Trouver-PgBin $PgBin
if (-not $PgBin) {
    if (-not $local) { throw "psql.exe introuvable : installez les outils clients PostgreSQL ou indiquez -PgBin." }
    if (-not $PgSuperMotDePasse) { $PgSuperMotDePasse = Nouveau-MotDePasse 20 }
    Write-Host "    PostgreSQL n'est pas installé : installation de PostgreSQL 16 (quelques minutes)…"
    $options = "--mode unattended --unattendedmodeui none --superpassword $PgSuperMotDePasse --serverport $PgPort"
    $winget = Get-Command winget -ErrorAction SilentlyContinue
    if ($winget) {
        & winget install --id PostgreSQL.PostgreSQL.16 --exact --silent --accept-package-agreements --accept-source-agreements --override $options
    } else {
        $exe = Join-Path $env:TEMP "postgresql-16-windows-x64.exe"
        Write-Host "    Téléchargement depuis get.enterprisedb.com…"
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        Invoke-WebRequest -Uri "https://get.enterprisedb.com/postgresql/postgresql-16.4-1-windows-x64.exe" -OutFile $exe -UseBasicParsing
        Start-Process -FilePath $exe -ArgumentList $options -Wait
    }
    $PgBin = Trouver-PgBin $null
    if (-not $PgBin) { throw "L'installation de PostgreSQL a échoué. Installez PostgreSQL 16 (https://www.postgresql.org/download/windows/) puis relancez avec -PgBin." }
    $mdpFichier = Join-Path $DossierDonnees "config\postgres-superutilisateur.txt"
    New-Item -ItemType Directory -Force -Path (Split-Path $mdpFichier) | Out-Null
    Proteger-Dossier (Split-Path $mdpFichier)
    Set-Content -Path $mdpFichier -Value "Utilisateur : $PgSuperUtilisateur`r`nMot de passe : $PgSuperMotDePasse" -Encoding UTF8
    Ecrire-Ok "PostgreSQL installé ($PgBin). Mot de passe du super-utilisateur enregistré dans $mdpFichier"
} else {
    Ecrire-Ok "PostgreSQL trouvé : $PgBin"
}
if ($local) {
    $svcPg = Service-PostgreSQL
    if ($svcPg -and $svcPg.Status -ne "Running") { Start-Service $svcPg.Name; Start-Sleep 3 }
}

# ------------------------------------------------------------------ 2. Base et utilisateur de l'ERP
Ecrire-Etape "Base de données « $Base »"
if ($reinstallation) {
    $config = Get-Content $fichierConfig -Raw -Encoding UTF8 | ConvertFrom-Json
    Ecrire-Ok "Configuration existante conservée ($fichierConfig)."
} else {
    if (-not $PgSuperMotDePasse) {
        $PgSuperMotDePasse = En-Clair (Read-Host "    Mot de passe de l'utilisateur PostgreSQL « $PgSuperUtilisateur »" -AsSecureString)
    }
    $mdpErp = Nouveau-MotDePasse
    $existe = Psql $PgBin $PgHote $PgPort $PgSuperUtilisateur $PgSuperMotDePasse "postgres" "SELECT 1 FROM pg_roles WHERE rolname = 'erp'"
    if ($existe -eq "1") { Psql $PgBin $PgHote $PgPort $PgSuperUtilisateur $PgSuperMotDePasse "postgres" "ALTER ROLE erp WITH LOGIN PASSWORD '$mdpErp'" | Out-Null }
    else { Psql $PgBin $PgHote $PgPort $PgSuperUtilisateur $PgSuperMotDePasse "postgres" "CREATE ROLE erp WITH LOGIN PASSWORD '$mdpErp'" | Out-Null }
    $baseExiste = Psql $PgBin $PgHote $PgPort $PgSuperUtilisateur $PgSuperMotDePasse "postgres" "SELECT 1 FROM pg_database WHERE datname = '$Base'"
    if ($baseExiste -ne "1") {
        Psql $PgBin $PgHote $PgPort $PgSuperUtilisateur $PgSuperMotDePasse "postgres" "CREATE DATABASE $Base OWNER erp ENCODING 'UTF8' TEMPLATE template0" | Out-Null
        Ecrire-Ok "Base « $Base » créée."
    } else {
        Psql $PgBin $PgHote $PgPort $PgSuperUtilisateur $PgSuperMotDePasse "postgres" "ALTER DATABASE $Base OWNER TO erp" | Out-Null
        Ecrire-Alerte "La base « $Base » existait déjà : elle est conservée."
    }
    if (-not $AdminMotDePasse) { $AdminMotDePasse = Nouveau-MotDePasse 12 }
    $config = [ordered]@{
        ConnectionStrings = [ordered]@{ Erp = "Host=$PgHote;Port=$PgPort;Database=$Base;Username=erp;Password=$mdpErp" }
        ERP_ADMIN_LOGIN = $AdminLogin
        ERP_ADMIN_PASSWORD = $AdminMotDePasse
        EINVOICE_SIGN_COMMAND = ""
    }
}

# ------------------------------------------------------------------ 3. Dossiers et fichiers
Ecrire-Etape "Fichiers de l'application"
$svc = Get-Service -Name $NomService -ErrorAction SilentlyContinue
if ($svc -and $svc.Status -ne "Stopped") { Stop-Service $NomService -Force; Start-Sleep 2 }
foreach ($d in @($Dossier, $DossierDonnees, "$DossierDonnees\config", "$DossierDonnees\cles", "$DossierDonnees\teif", "$DossierDonnees\sauvegardes", "$DossierDonnees\journaux")) {
    New-Item -ItemType Directory -Force -Path $d | Out-Null
}
Proteger-Dossier "$DossierDonnees\config"
Proteger-Dossier "$DossierDonnees\cles"
Proteger-Dossier "$DossierDonnees\sauvegardes"
& robocopy $sourceApp (Join-Path $Dossier "app") /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Copie des fichiers impossible (robocopy $LASTEXITCODE)." }
& robocopy $PSScriptRoot (Join-Path $Dossier "scripts") /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
if (Test-Path (Join-Path $paquet "teif")) { & robocopy (Join-Path $paquet "teif") "$DossierDonnees\teif" /E /XC /XN /XO /NFL /NDL /NJH /NJS /NP | Out-Null }
Ecrire-Fichier $fichierConfig ($config | ConvertTo-Json -Depth 5)
Ecrire-Ok "Programme copié dans $Dossier\app"

# ------------------------------------------------------------------ 4. Service Windows
Ecrire-Etape "Service Windows « $NomService »"
$exe = Join-Path $Dossier "app\Erp.Api.exe"
$binaire = "`"$exe`" --urls http://0.0.0.0:$Port"
if (-not $svc) {
    New-Service -Name $NomService -BinaryPathName $binaire -DisplayName "ERP — gestion commerciale" -StartupType Automatic `
        -Description "ERP (facturation, stock, comptabilité, paie) — http://localhost:$Port" | Out-Null
} else {
    Set-ItemProperty -Path "HKLM:\SYSTEM\CurrentControlSet\Services\$NomService" -Name ImagePath -Value $binaire
}
& sc.exe config $NomService start= delayed-auto | Out-Null
& sc.exe failure $NomService reset= 86400 actions= restart/5000/restart/15000/restart/60000 | Out-Null
if ($local -and ($svcPg = Service-PostgreSQL)) { & sc.exe config $NomService depend= $($svcPg.Name) | Out-Null }
$envService = @(
    "ERP_CONFIG_FILE=$fichierConfig",
    "ERP_KEYS_DIR=$DossierDonnees\cles",
    "TEJ_XSD_PATH=$DossierDonnees\teif\TEJ.xsd",
    "EINVOICE_XSD_PATH=$DossierDonnees\teif\TEIF.xsd",
    "ASPNETCORE_ENVIRONMENT=Production"
)
Set-ItemProperty -Path "HKLM:\SYSTEM\CurrentControlSet\Services\$NomService" -Name Environment -Type MultiString -Value $envService
Ecrire-Ok "Service configuré (démarrage automatique, redémarrage en cas d'arrêt)."

# ------------------------------------------------------------------ 5. Pare-feu
if (-not $SansPareFeu) {
    Ecrire-Etape "Pare-feu"
    $regle = "ERP (TCP $Port)"
    Get-NetFirewallRule -DisplayName "ERP (TCP *" -ErrorAction SilentlyContinue | Remove-NetFirewallRule
    New-NetFirewallRule -DisplayName $regle -Direction Inbound -Protocol TCP -LocalPort $Port -Action Allow -Profile Domain, Private | Out-Null
    Ecrire-Ok "Port $Port ouvert aux réseaux privés et de domaine (postes du réseau local)."
}

# ------------------------------------------------------------------ 6. Sauvegarde quotidienne
$installation = [ordered]@{
    Dossier = $Dossier; DossierDonnees = $DossierDonnees; Port = $Port; PgBin = $PgBin; FichierConfig = $fichierConfig
    Service = $NomService; Version = (Get-Item $exe).VersionInfo.ProductVersion; InstalleLe = (Get-Date).ToString("s")
}
Ecrire-Fichier $fichierInstall ($installation | ConvertTo-Json)
if (-not $SansSauvegarde) {
    Ecrire-Etape "Sauvegarde quotidienne"
    $action = New-ScheduledTaskAction -Execute "powershell.exe" `
        -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$Dossier\scripts\Sauvegarder-ERP.ps1`" -DossierDonnees `"$DossierDonnees`""
    $declencheur = New-ScheduledTaskTrigger -Daily -At $HeureSauvegarde
    $reglages = New-ScheduledTaskSettingsSet -StartWhenAvailable -ExecutionTimeLimit (New-TimeSpan -Hours 2)
    Register-ScheduledTask -TaskName "ERP - Sauvegarde" -Action $action -Trigger $declencheur -Settings $reglages -User "SYSTEM" -RunLevel Highest -Force | Out-Null
    Ecrire-Ok "Tous les jours à $HeureSauvegarde dans $DossierDonnees\sauvegardes (30 jours conservés)."
}

# ------------------------------------------------------------------ 7. Démarrage
Ecrire-Etape "Démarrage"
Start-Service $NomService
if (Attendre-Demarrage $Port) {
    Ecrire-Ok "L'ERP répond sur http://localhost:$Port"
} else {
    Ecrire-Alerte "L'ERP ne répond pas encore : consultez l'Observateur d'événements (Journaux Windows > Application, source « ERP »)."
}

$ip = (Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress -notlike "127.*" -and $_.IPAddress -notlike "169.254.*" } | Select-Object -First 1).IPAddress
Write-Host ""
Write-Host "Installation terminée." -ForegroundColor Green
Write-Host "  Sur ce poste       : http://localhost:$Port"
if ($ip) { Write-Host "  Depuis le réseau   : http://$($ip):$Port" }
if (-not $reinstallation) {
    Write-Host "  Connexion          : $AdminLogin / $AdminMotDePasse   (changez ce mot de passe à la première connexion)" -ForegroundColor Yellow
}
Write-Host "  Données et réglages: $DossierDonnees  (à inclure dans vos sauvegardes : config, cles, sauvegardes)"
try { Start-Process "http://localhost:$Port" } catch { }
