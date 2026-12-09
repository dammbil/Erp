# Fonctions communes aux scripts d'installation Windows de l'ERP.
# Encodage : UTF-8 avec BOM (lu correctement par Windows PowerShell 5.1).

$ErrorActionPreference = "Stop"
$NomService = "ERP"
$DossierDonneesDefaut = Join-Path $env:ProgramData "ERP"

function Ecrire-Etape([string]$Texte) { Write-Host ""; Write-Host "==> $Texte" -ForegroundColor Cyan }
function Ecrire-Ok([string]$Texte) { Write-Host "    $Texte" -ForegroundColor Green }
function Ecrire-Alerte([string]$Texte) { Write-Host "    $Texte" -ForegroundColor Yellow }

function Verifier-Administrateur {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    if (-not (New-Object Security.Principal.WindowsPrincipal $id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw "Lancez ce script en tant qu'administrateur (clic droit > Exécuter en tant qu'administrateur)."
    }
}

function Nouveau-MotDePasse([int]$Longueur = 24) {
    $car = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789".ToCharArray()
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    $octets = New-Object byte[] $Longueur
    $rng.GetBytes($octets)
    -join ($octets | ForEach-Object { $car[$_ % $car.Length] })
}

function En-Clair([Security.SecureString]$s) {
    $p = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($s)
    try { [Runtime.InteropServices.Marshal]::PtrToStringBSTR($p) } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($p) }
}

# Dossier bin de PostgreSQL (psql.exe, pg_dump.exe) : celui donné, sinon la version la plus récente installée.
function Trouver-PgBin([string]$PgBin) {
    if ($PgBin -and (Test-Path (Join-Path $PgBin "psql.exe"))) { return $PgBin }
    $racines = @("$env:ProgramFiles\PostgreSQL", "${env:ProgramFiles(x86)}\PostgreSQL") | Where-Object { $_ -and (Test-Path $_) }
    $bins = foreach ($r in $racines) {
        Get-ChildItem $r -Directory | Where-Object { Test-Path (Join-Path $_.FullName "bin\psql.exe") } |
            ForEach-Object { [pscustomobject]@{ Version = [double]($_.Name -replace '[^\d.]', ''); Bin = Join-Path $_.FullName "bin" } }
    }
    ($bins | Sort-Object Version -Descending | Select-Object -First 1).Bin
}

function Service-PostgreSQL {
    Get-Service -Name "postgresql*" -ErrorAction SilentlyContinue | Sort-Object Name -Descending | Select-Object -First 1
}

# Exécute une requête psql ; renvoie la sortie (texte brut, sans alignement).
function Psql([string]$PgBin, [string]$Hote, [int]$Port, [string]$Utilisateur, [string]$MotDePasse, [string]$Base, [string]$Sql) {
    $env:PGPASSWORD = $MotDePasse
    $ErrorActionPreference = "Continue"   # les avis de psql (stderr) ne sont pas des erreurs
    try {
        $sortie = & (Join-Path $PgBin "psql.exe") -h $Hote -p $Port -U $Utilisateur -d $Base -v ON_ERROR_STOP=1 -tAc $Sql 2>&1
        if ($LASTEXITCODE -ne 0) { throw "PostgreSQL : $sortie" }
        return ($sortie | Out-String).Trim()
    } finally { Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue }
}

function Lire-Installation([string]$DossierDonnees = $DossierDonneesDefaut) {
    $f = Join-Path $DossierDonnees "installation.json"
    if (-not (Test-Path $f)) { throw "Installation introuvable ($f). Lancez d'abord Installer.cmd." }
    Get-Content $f -Raw -Encoding UTF8 | ConvertFrom-Json
}

# Paramètres de connexion à la base, lus dans le fichier de configuration de l'ERP.
function Lire-Connexion($Installation) {
    $cfg = Get-Content $Installation.FichierConfig -Raw -Encoding UTF8 | ConvertFrom-Json
    $c = @{}
    foreach ($p in $cfg.ConnectionStrings.Erp.Split(';')) {
        $kv = $p.Split('=', 2)
        if ($kv.Count -eq 2) { $c[$kv[0].Trim().ToLowerInvariant()] = $kv[1].Trim() }
    }
    [pscustomobject]@{ Hote = $c["host"]; Port = $(if ($c["port"]) { [int]$c["port"] } else { 5432 }); Base = $c["database"]; Utilisateur = $c["username"]; MotDePasse = $c["password"] }
}

function Attendre-Demarrage([int]$Port, [int]$Secondes = 180) {
    $fin = (Get-Date).AddSeconds($Secondes)
    while ((Get-Date) -lt $fin) {
        try {
            $r = Invoke-WebRequest -Uri "http://localhost:$Port/api/sante" -UseBasicParsing -TimeoutSec 5
            if ($r.StatusCode -eq 200) { return $true }
        } catch { }
        Start-Sleep -Seconds 3
    }
    return $false
}

# Écrit un fichier texte en UTF-8 sans BOM (lu par l'ERP).
function Ecrire-Fichier([string]$Chemin, [string]$Texte) {
    [IO.File]::WriteAllText($Chemin, $Texte, (New-Object Text.UTF8Encoding $false))
}

# Accès au dossier réservé au système et aux administrateurs (secrets : configuration, clés de chiffrement).
function Proteger-Dossier([string]$Dossier) {
    & icacls $Dossier /inheritance:r /grant:r "*S-1-5-18:(OI)(CI)F" "*S-1-5-32-544:(OI)(CI)F" | Out-Null
}
