# Intégrer le module analytique dans Git

Le module est préparé depuis la révision **`67ba27653de9deb754486edad0e78394b860047f`**, qui contient déjà les modules Restauration et BTP. Le patch ajoute uniquement l'analytique et les protections nécessaires dans les services sources.

## Depuis PowerShell

Télécharger le patch `ERP_Comptabilite_Analytique_TN_depuis_67ba276.patch`. Adapter son chemin si le navigateur l'a enregistré ailleurs que dans `Downloads`.

Commencer dans votre dossier habituel :

```powershell
Set-Location C:\dev\erp1
git status
```

Le dossier doit être propre avant de créer la branche : terminer les conflits/merge en cours et enregistrer les changements locaux à conserver. Le patch est destiné à une seule application.

```powershell
git fetch origin
git switch -c feature/comptabilite-analytique-tn 67ba27653de9deb754486edad0e78394b860047f

$patchAnalytique = Join-Path $env:USERPROFILE "Downloads\ERP_Comptabilite_Analytique_TN_depuis_67ba276.patch"
git apply --check --index "$patchAnalytique"
```

Si cette vérification réussit, appliquer et examiner les changements :

```powershell
git apply --index "$patchAnalytique"
git diff --cached --check
git diff --cached --stat
git status
```

Le choix explicite de la révision de départ évite le décalage de contexte rencontré avec l'ancien patch BTP. Si la branche existe déjà, inspecter son état avant de la réutiliser. Si `git apply --check` échoue, ne pas enchaîner l'application : vérifier le chemin du patch, le commit de départ et l'absence de modifications locales.

## Compiler et contrôler

```powershell
dotnet build backend/Erp.sln -c Release
dotnet run --project backend/Erp.Core.Checks -c Release --no-build
dotnet run --project backend/Erp.Analytique.Checks -c Release --no-build

Push-Location frontend
npm ci
npm run build
Pop-Location
```

Sans `--postgres-bin`, le projet analytique exécute les contrôles de calcul et signale que l'intégration PostgreSQL est ignorée. La [documentation des contrôles](ANALYTIQUE_TESTS.md) précise comment lancer la suite complète. La CI du dépôt inclut les contrôles API sur PostgreSQL.

## Enregistrer puis pousser votre branche

Après examen des changements et des résultats :

```powershell
git commit -m "Ajouter la comptabilite analytique tunisienne"
git push -u origin feature/comptabilite-analytique-tn
```

Ouvrir ensuite une pull request vers `main` et attendre la réussite de la CI. Si `main` a avancé depuis la révision de base, fusionner ses changements dans la branche et résoudre les conflits avant de finaliser la pull request. Les étapes CI Restauration et BTP doivent rester présentes avec la nouvelle étape Analytique.

Ces commandes de publication sont à exécuter depuis votre environnement Git authentifié. La préparation du module et de ses archives ne publie pas automatiquement les changements sur GitHub.

## Installer l'application mise à jour

Sauvegarder la base PostgreSQL et les pièces jointes utilisées, puis vérifier la mise à jour sur une copie. Le démarrage de l'API applique le rattrapage de schéma de l'ERP et ajoute les référentiels et profils nécessaires.

Activer ensuite **Administration → Paramétrage → Modules → Comptabilité analytique**. Configurer les dépôts des utilisateurs, les centres, les périodes et les clés avant les premiers imports. Le [guide du module](ANALYTIQUE.md) explique les règles de validation, d'extourne, de clôture et les références tunisiennes.
