# Contrôles de la comptabilité analytique

Le projet `backend/Erp.Analytique.Checks` exécute les calculs réels et appelle l'API ASP.NET Core authentifiée sur PostgreSQL. Il utilise les fichiers de harnais déjà présents dans `Erp.Restauration.Checks`, sans simuler les règles financières ni les réponses HTTP.

Les fixtures directes en base servent à préparer des pièces de test, à observer les effets persistés ou à établir les barrières de concurrence. Les opérations analytiques testées passent par les routes de l'application.

## Résultats de la livraison du 1er décembre 2026

Les contrôles ci-dessous ont été exécutés sur le module préparé depuis `67ba27653de9deb754486edad0e78394b860047f`. Les nombres correspondent aux contrôles ou groupes de scénarios annoncés par chaque harnais, et non à une mesure de couverture de lignes.

| Vérification | Résultat observé |
|---|---|
| Calculs et intégration analytique | **65 réussis, 0 échec** : 7 contrôles purs, 29 groupes API sur une base neuve, 29 sur la mise à niveau depuis BTP. |
| Régression BTP | **31 réussis, 0 échec**, avec PostgreSQL et API réels. |
| Régression Restauration | **26 réussis, 0 échec**, avec PostgreSQL et API réels. |
| Métier général `Erp.Core.Checks` | **231 contrôles réussis**. |
| Parcours React principal | **9 groupes réussis, aucune erreur JavaScript** : cinq écrans, configuration, ventilation, double clic à la validation, import, budget, CSV, extourne, droits et arabe mobile. |
| Risques UI ciblés | **6 scénarios réussis, aucune erreur JavaScript** : réponses tardives, échec de rechargement, conflit HTTP 409, formulaire mobile, valeurs de nature sous interface arabe et refus des imports sans droits sources. |
| Compilation de la solution .NET | Réussie, aucune erreur. L'avertissement `CS9113` du paramètre `stock` dans `DocumentService` existait avant ce module. |
| Compilation frontend de production | `npm run build` réussi : TypeScript et Vite. L'avertissement de taille du bundle global reste présent ; le JavaScript principal produit mesure environ 1,935 Mo, ou 524 ko compressé. |

Le parcours navigateur utilise un vrai navigateur Chromium avec le frontend React, l'API et PostgreSQL éphémères. Il rapproche les montants affichés et exportés avec les réponses réelles du serveur. L'affichage a aussi été inspecté visuellement sur ordinateur et à 390 pixels en arabe, avec les thèmes clair et minuit. Les pièces et montants des captures sont des données de test.

Dans les six scénarios ciblés, seules la latence et une panne HTTP 503 sont simulées pour observer le comportement de l'interface. Le conflit de version HTTP 409 provient d'une modification concurrente réellement enregistrée par l'API. Le formulaire conserve le texte et le montant saisis localement, tandis que la base garde la nouvelle version du serveur. Après un échec de rechargement, les anciens résultats sont masqués et l'export CSV est désactivé jusqu'au rétablissement des données.

## Exécution

Prérequis : SDK .NET 10 et exécutables PostgreSQL `initdb`, `postgres`, `pg_ctl`, accessibles depuis un compte autorisé à initialiser un cluster local.

```bash
dotnet build backend/Erp.sln -c Release -m:1 -nr:false -p:UseSharedCompilation=false
dotnet run --project backend/Erp.Analytique.Checks -c Release --no-build -- \
  --postgres-bin "$(pg_config --bindir)" \
  --report /tmp/analytique-tests.json
```

L'option peut aussi être fournie par `ANALYTIQUE_POSTGRES_BIN`. Sans exécutables PostgreSQL, seuls les contrôles purs sont exécutés ; le rapport signale explicitement l'intégration ignorée. Un succès de ce mode ne valide pas les transactions ni les droits HTTP.

Le harnais crée ses propres bases éphémères. Il n'accepte pas de chaîne de connexion vers une base existante. API et PostgreSQL écoutent localement ; les identifiants aléatoires restent dans l'environnement des processus enfants, et les processus/répertoires temporaires sont nettoyés après les essais.

## Périmètre vérifié

| Domaine | Contrôles |
|---|---|
| Calcul | Millime unique, pourcentages fractionnaires, plus forts restes déterministes, valeurs négatives, somme exacte et refus d'une précision supérieure à trois décimales. |
| Configuration | Comptes 6/7 cohérents, centres et clés du même axe/dépôt, pourcentages 100 %, versions, périodes non chevauchantes. |
| Activation et profils | Module désactivé par défaut, refus sur sessions existantes après désactivation, profils types, droits personnalisés préservés, configuration globale réservée au périmètre tous dépôts. |
| Confidentialité | Journal, détail, sources, budgets, rapports et CSV filtrés par dépôts ; refus d'identifiants étrangers ; droits natifs requis pour les sources. |
| Imports | Total HT après remise globale, signe des avoirs, exclusions stock/mixte/brouillon/annulation/devis, dépôt prouvable ou utilisateur tous dépôts, réservation unique source/axe. |
| Recherche | Filtrage et comptage SQL avant la limite de 200 résultats ; sources anciennes retrouvées par recherche ; preuve de dépôt sur toutes les réceptions ; dépôts virtuels exclus. |
| Journal | Référence manuelle obligatoire, modification de brouillon seulement, version périmée refusée, numérotation à validation, ventilation historique conservée. |
| Extourne | Une seule extourne liée, montants exactement opposés, original conservé dans les agrégats, correction entre périodes, réservation libérée. |
| Dates et clôture | Brouillons bloquants, écritures/budgets fermés immuables, opérations futures refusées à la validation, date d'origine conservée pour import tardif. |
| Sources annulées | Annulation fournisseur/BTP refusée tant qu'une imputation validée reste active ; annulation possible après les extournes ; protection conservée si module désactivé. |
| Rapports | Axe/période obligatoires, absence de cumul d'axes, réalisé validé, budgets, écarts et totaux sur toutes les pièces, y compris au-delà des 500 lignes affichées au journal. |
| CSV | UTF-8, trois décimales, échappement des textes et neutralisation des formules, données du périmètre autorisé. |
| Évolution | Mise à niveau depuis le modèle exact `67ba276`, conservation des données Restauration/BTP et des personnalisations de droits. |

### Concurrence et cohérence des lectures

Les scénarios concurrents établissent d'abord un verrou PostgreSQL, lancent deux requêtes HTTP indépendantes et observent leur attente dans `pg_stat_activity` avant de libérer le verrou. L'assertion échoue si le chevauchement n'a pas été constaté. Ils couvrent l'import d'une même source, l'extourne unique, les périodes, la validation face à la clôture et la validation face à l'annulation native.

Les mutations analytiques utilisent un verrou transactionnel commun, puis les verrous de période/pièce/source nécessaires. Ce choix privilégie la cohérence dans cette version et sérialise ces mutations ; aucun benchmark de débit maximal n'est revendiqué. Les rapports utilisent un instantané PostgreSQL en lecture répétable pour lire pièces, budgets, libellés et clôture de façon cohérente, sans prendre ce verrou global.

## Reproduire la mise à niveau

L'option `--baseline-schema` charge un schéma **produit depuis les sources exactes de `67ba27653de9deb754486edad0e78394b860047f`**. Le harnais refuse un fichier sans cet en-tête de provenance. Ne pas produire l'ancien schéma depuis le modèle analytique courant.

Créer un worktree/export détaché de ce commit, puis un petit projet console .NET 10 qui référence son `backend/Erp.Api/Erp.Api.csproj`. La génération ne contacte aucun serveur :

```csharp
using Erp.Api.Data;
using Erp.Core.Domain;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

var options = new DbContextOptionsBuilder<ErpDbContext>()
    .UseNpgsql("Host=127.0.0.1;Database=schema_only;Username=unused").Options;
using var db = new ErpDbContext(options);
string Insert(string table, object row) =>
    $"\nINSERT INTO \"{table}\" SELECT (jsonb_populate_record(NULL::\"{table}\", " +
    $"'{JsonSerializer.Serialize(row).Replace("'", "''")}'::jsonb)).*;\n";
File.WriteAllText(args[0],
    "-- Exact source model: 67ba27653de9deb754486edad0e78394b860047f\n" +
    db.Database.GenerateCreateScript() +
    Insert("Parametres", new Parametres { Id = 1, RestaurationActive = true,
        BtpActive = true, ModulesProfilsConnus = string.Join(",", Modules.Tous.Select(m => m.Code)) }) +
    Insert("Profils", new Profil { Id = 9000, Nom = "Comptable",
        Description = "Customized before analytical module" }) +
    Insert("ProfilDroits", new ProfilDroit { Id = 9000, ProfilId = 9000,
        Module = Modules.FacturesFournisseurs, Lire = true,
        Creer = false, Modifier = false, Supprimer = false }) +
    Insert("Tiers", new Tier { Id = 9000, Code = "LEGACY_ANA_TEST",
        RaisonSociale = "Legacy data preserved", EstClient = true }) +
    Insert("Depots", new Depot { Id = 9000, Code = "LEGACY_ANA_DEPOT",
        Libelle = "Legacy depot preserved" }) +
    Insert("TablesRestauration", new TableRestauration { Id = 9000,
        Code = "LEGACY_ANA_TABLE", Libelle = "Legacy restaurant preserved",
        DepotId = 9000, Places = 4 }) +
    Insert("Chantiers", new Chantier { Id = 9000, Numero = "LEGACY-ANA-CH",
        Libelle = "Legacy construction preserved", DepotId = 9000, ClientId = 9000,
        ClientNom = "Legacy data preserved", DateDebut = new DateOnly(2026, 1, 1),
        DateFinPrevue = new DateOnly(2026, 12, 31), MontantMarcheHt = 12345.678m,
        Statut = StatutChantier.EnCours }) +
    Insert("DepensesChantier", new DepenseChantier { Id = 9000, ChantierId = 9000,
        Date = new DateOnly(2026, 11, 30), Categorie = CategorieDepenseChantier.MainOeuvre,
        Libelle = "Legacy cost preserved", MontantHt = 456.789m,
        Statut = StatutCoutChantier.Validee, ValideeLe = DateTime.UtcNow, ValideePar = "legacy" }));
```

Puis exécuter depuis le code mis à jour :

```bash
dotnet run --project backend/Erp.Analytique.Checks -c Release --no-build -- \
  --postgres-bin "$(pg_config --bindir)" \
  --baseline-schema /tmp/analytique-baseline-67ba276.sql \
  --report /tmp/analytique-upgrade-tests.json
```

La suite s'exécute une fois sur une base neuve et une fois sur l'ancien schéma après le démarrage réel de l'API mise à jour. Les montants témoins, les modules actifs et les droits personnalisés doivent être conservés.

## Frontend réel et régressions

```bash
dotnet run --project backend/Erp.Core.Checks -c Release --no-build
dotnet run --project backend/Erp.Btp.Checks -c Release --no-build -- \
  --postgres-bin "$(pg_config --bindir)"
dotnet run --project backend/Erp.Restauration.Checks -c Release --no-build -- \
  --postgres-bin "$(pg_config --bindir)"
cd frontend
npm ci
npm run build
```

Le harnais analytique accepte aussi `--browser-script /chemin/script.cjs --node node`. Il prépare les fixtures et démarre un script Node local de confiance avec `RESTAURATION_API_URL`, `RESTAURATION_LOGIN`, `RESTAURATION_PASSWORD`, `RESTAURATION_ALLOW_TEST_WRITES=1` et `RESTAURATION_VITE_PORT`. Ces noms sont hérités du harnais commun. Le script doit arrêter son navigateur et son serveur de développement, et échouer si une assertion ne passe pas.

Les comptes de contrôle `analytique-reader`, `analytique-depot-a`, `analytique-no-sources` et `analytique-only-config` permettent de vérifier les parcours selon les droits. Leurs identifiants servent exclusivement aux bases temporaires. Les fixtures du mode navigateur conservent la période courante ouverte.

La CI construit la solution et exécute les contrôles Core, Restauration, BTP et Analytique sur une base neuve. La mise à niveau et le navigateur utilisent leurs options dédiées. Les tests ne constituent pas un audit général des routes historiques de l'ERP ni un essai de charge en production.
