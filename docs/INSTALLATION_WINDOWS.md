# Installation sur Windows

Le paquet `ERP-windows-x64-<version>.zip` contient le programme autonome (.NET inclus, aucun runtime à installer),
l'interface web et les scripts d'installation. Il fonctionne sur Windows 10/11 64 bits et Windows Server 2016 ou plus récent.

## Obtenir le paquet

- **Releases** du dépôt : chaque étiquette `v*` (ex. `git tag v1.0.0 && git push origin v1.0.0`) construit le paquet,
  le teste sur une machine Windows (installation, sauvegarde, mise à jour, désinstallation) et le joint à la release.
- **Actions › Paquet Windows › Run workflow** : même chose sans release ; le zip est dans les artefacts de l'exécution.
- **En local** (Linux, macOS ou WSL, avec SDK .NET 10 et Node 22) : `installation/windows/construire-paquet.sh 1.0.0`
  → `artefacts/ERP-windows-x64-1.0.0.zip`.

## Ce que fait `Installer.cmd`

| Étape | Détail |
|---|---|
| PostgreSQL | utilise l'installation existante (dernière version trouvée), sinon installe PostgreSQL 16 (winget, ou téléchargement EDB) ; le mot de passe du super-utilisateur généré est enregistré dans `C:\ProgramData\ERP\config\postgres-superutilisateur.txt` |
| Base | crée l'utilisateur `erp` (mot de passe aléatoire) et la base `erp` en UTF-8 ; une base existante est conservée |
| Programme | `C:\Program Files\ERP\app` |
| Données | `C:\ProgramData\ERP` : `config\erp.json` (connexion, compte admin initial), `cles` (clés de chiffrement des secrets), `teif`, `sauvegardes`, `journaux` ; `config`, `cles` et `sauvegardes` réservés au système et aux administrateurs |
| Service | « ERP — gestion commerciale » (nom `ERP`), démarrage automatique différé, dépend du service PostgreSQL local, redémarré automatiquement en cas d'arrêt |
| Pare-feu | port 8090 ouvert aux réseaux privés et de domaine |
| Sauvegarde | tâche planifiée « ERP - Sauvegarde » chaque jour à 21:00 (`pg_dump` + archive des clés), 30 jours conservés |

L'identifiant et le mot de passe administrateur initiaux s'affichent à la fin : changez le mot de passe à la première connexion.

Relancer `Installer.cmd` sur une installation existante la répare (programme, service, tâche) sans toucher à la configuration ni aux données.

### Options

```powershell
.\scripts\Installer-ERP.ps1 -Port 8080                           # autre port
.\scripts\Installer-ERP.ps1 -PgBin "D:\PostgreSQL\16\bin"        # PostgreSQL installé hors de Program Files
.\scripts\Installer-ERP.ps1 -PgHote 192.168.1.20 -PgPort 5432    # base sur un autre serveur (outils psql requis sur ce poste)
.\scripts\Installer-ERP.ps1 -Dossier D:\ERP -DossierDonnees D:\ERP-donnees
.\scripts\Installer-ERP.ps1 -HeureSauvegarde 13:00 | -SansSauvegarde | -SansPareFeu
.\scripts\Installer-ERP.ps1 -AdminLogin admin -AdminMotDePasse "…"
```

## Exploitation

- **Mise à jour** : décompresser la nouvelle version, `Mettre-a-jour.cmd`. Sauvegarde, arrêt du service, remplacement du
  programme, redémarrage ; la base est mise à niveau automatiquement (migrations) au démarrage.
- **Sauvegarde** : `Sauvegarder.cmd` ou la tâche planifiée. Copiez `C:\ProgramData\ERP\sauvegardes` hors du serveur.
  Sans le dossier `cles`, les secrets enregistrés (certificat de signature, mots de passe TTN, SMTP…) sont illisibles après restauration.
- **Restauration** : `.\scripts\Restaurer-ERP.ps1 -Fichier <sauvegarde.dump>` (la base actuelle est sauvegardée avant).
- **Réglages avancés** (signature électronique, etc.) : `C:\ProgramData\ERP\config\erp.json`, puis redémarrer le service ERP.
  Ex. `"EINVOICE_SIGN_COMMAND": "java -jar C:\\ProgramData\\ERP\\teif\\signer.jar {input} {output}"`.
- **Journaux** : Observateur d'événements › Journaux Windows › Application.
- **Désinstallation** : `Desinstaller.cmd` (base et données conservées) ou `Desinstaller-ERP.ps1 -SupprimerDonnees`.

## HTTPS

Le service écoute en HTTP sur le réseau local. Pour un accès depuis Internet, placez-le derrière un proxy inverse HTTPS
(IIS avec ARR et URL Rewrite, Caddy ou nginx pour Windows) plutôt que d'ouvrir directement le port.
