# Vérification du module BTP et gestion de chantiers

## Résultats de la livraison du 1er décembre 2026

| Contrôle exécuté | Résultat |
| --- | --- |
| BTP, règles de calcul + vraie API/base neuve + évolution depuis `036f884` | **57 groupes réussis, 0 échec**. |
| Régression Restauration sur le code API incluant BTP | **26 groupes réussis, 0 échec**. |
| Suite globale `Erp.Core.Checks` | **229 contrôles réussis**. |
| Navigateur réel React + PostgreSQL | **17 étapes réussies, aucune erreur JavaScript** ; harness navigateur **1/1**. |
| Contrôles ciblés du frontend | **6 scénarios réussis sur 6**. |

La compilation Release du projet de contrôle et de ses références réussit. Le seul avertissement observé lors de la reconstruction complète de l'API est le `CS9113` préexistant dans `DocumentService` ; aucun avertissement BTP ne subsiste.

Le navigateur réel a vérifié les formulaires, le conflit 409, les comptes terrain et lecture seule, le stock par article/lot/série, les retours et l'arabe RTL à 390 px sans débordement. Une première exécution simultanée avec les suites API a dépassé le délai de capture d'écran, après des opérations métier réussies. Le parcours complet a ensuite réussi en exécution isolée, avec les animations désactivées pour les captures. Les sources métier n'ont pas changé pour résoudre ce délai de capture.

## Ce que la suite vérifie

`backend/Erp.Btp.Checks` exécute le code métier du projet et appelle la véritable API ASP.NET Core par HTTP, avec son authentification par cookie et sa base PostgreSQL. Les écritures métier passent par les routes du module. La base est utilisée directement uniquement pour préparer les données synthétiques, observer les effets persistés, simuler une modification extérieure ou établir une barrière de concurrence.

Le projet réutilise les fichiers d'infrastructure `CheckSuite.cs`, `LocalProcesses.cs` et `LocalApi.cs` de `Erp.Restauration.Checks` par liens de compilation. Il n'ajoute ni serveur API simulé, ni doublon du moteur de stock, ni dépendance de test extérieure. Les assertions de calcul portent sur `BtpCalculs` du projet.

| Périmètre | Vérifications principales |
| --- | --- |
| Installation | Module désactivé par défaut, tables et clés étrangères, séquences CHN et CSC, évolution depuis le modèle exact précédant BTP. |
| Activation et droits | Authentification requise, refus des comptes sans droits, lecture seule, séparation gestion/terrain, désactivation effective sur les sessions déjà ouvertes. |
| Dépôts | Référentiels, listes, dossiers, planning et tableau de bord limités aux dépôts affectés ; refus des identifiants étrangers sur les écritures. |
| Confidentialité | Parcours récursif du JSON terrain : aucune propriété de prix, budget, marché, coût ou marge ; absence des dépenses, consommations, pièces et notes de gestion. |
| Données et versions | Client actif, dates cohérentes, tâches dans la période du chantier, avancement cohérent avec le statut, heures du journal, trois décimales maximum, conflit HTTP 409 sans écrasement. |
| Budgets | Pondération par le budget des lots, moyenne des lots sans budget, cas vide, arrondi d'un demi-millième, reste budgétaire et marges. |
| Dépenses | Brouillons et annulations exclus du coût réel, validation seulement en cours de chantier, dates non futures à la validation, droits de validation/annulation et historique immuable. |
| Stock | Aucun mouvement en brouillon, rejet d'une prestation sans stock, validation et annulation atomiques, vraie allocation par le `StockService` commun, coûts figés. |
| Traçabilité | Lots, numéros de série, coûts individuels conservés au retour, doublons refusés, lots bloqués et séries expirées refusés, y compris l'allocation automatique quand le stock négatif est autorisé. |
| Concurrence | Validation simultanée et répétée sans double sortie ; annulation simultanée et répétée sans double retour ; progression simultanée avec un seul gagnant ; deux chantiers concurrents pour le dernier stock disponible. |
| Pièces liées | Droits du module d'origine, bon client, bon dépôt, rejet d'une facture d'achat dont les réceptions mélangent plusieurs dépôts, unicité du lien, masquage après changement de droits ou de périmètre. |
| Coûts | Une pièce commerciale reste informative : son rattachement n'ajoute pas un second coût à celui des matériaux consommés. |
| Cycle du chantier | Planification avant démarrage ; clôture après achèvement des lots/tâches et résolution des brouillons ; chantier clos immuable ; annulation impossible tant qu'un coût validé reste actif. |
| Non-régression | Exécution séparée de `Erp.Restauration.Checks` sur le même code API, dans une autre base éphémère. |

### Vérification de la concurrence

Les scénarios concurrents ne se limitent pas à lancer deux tâches au même moment. Une troisième connexion prend un verrou PostgreSQL sur le chantier ou l'article concerné. Deux requêtes HTTP indépendantes sont ensuite lancées ; le test attend de constater leurs deux sessions en attente de verrou dans `pg_stat_activity`, puis libère le verrou. L'assertion échoue si ce recouvrement n'a pas été observé. Les mouvements, quantités, statuts et versions persistés sont contrôlés après les deux réponses.

### Vérification d'un retour exact

Le scénario de traçabilité consomme deux numéros de série dont les coûts individuels valent **5,555** et **6,666**, puis un lot à **3,125**. Le coût des séries doit valoir **12,221**, et le total **15,346**. Cela détecte le défaut consistant à multiplier la quantité par un coût moyen déjà arrondi. L'annulation doit restaurer les séries, leur dépôt et chacun de leurs coûts originaux, ainsi que la quantité du lot.

## Exécuter la suite

Prérequis : SDK .NET 10, dépendances restaurées et exécutables PostgreSQL locaux `initdb`, `postgres`, `pg_ctl`. Exécuter avec un compte ordinaire ; PostgreSQL refuse `initdb` sous `root`.

```bash
dotnet build backend/Erp.sln -c Release -m:1 -nr:false -p:UseSharedCompilation=false
dotnet run --project backend/Erp.Btp.Checks -c Release --no-build -- \
  --postgres-bin "$(pg_config --bindir)" \
  --report /tmp/btp-tests.json
```

`--postgres-bin` peut aussi être fourni par `BTP_POSTGRES_BIN`. Sans cette option, seuls les **5 groupes de calcul et de règles métier** sont exécutés ; le rapport signale explicitement que l'intégration HTTP/PostgreSQL est ignorée. Un succès dans ce mode ne vaut pas validation de l'API ou des transactions.

Avec PostgreSQL, la suite exécute également **26 groupes HTTP/base** sur une base neuve, soit **31 groupes**. Avec l'option d'évolution ci-dessous, ces 26 groupes sont répétés après mise à jour du schéma de départ : **57 groupes au total**.

La CI construit la solution, exécute les contrôles globaux existants et exécute les suites Restauration et BTP avec les binaires PostgreSQL du runner. L'évolution depuis l'ancien schéma et le navigateur réel nécessitent leurs options explicites.

### Sécurité et nettoyage du banc de test

Le programme n'accepte aucune chaîne de connexion vers une base existante. Il initialise lui-même un cluster temporaire sur l'interface TCP `127.0.0.1`, sans socket Unix ni écoute publique. Il démarre ensuite l'API enfant avec cette connexion de test et des identifiants administrateur aléatoires. Chaque scénario utilise des données reconnaissables par leurs codes `QA-BTP-*`.

Les processus API/PostgreSQL sont arrêtés dans les blocs de nettoyage, même en cas d'échec ; le répertoire temporaire appartenant au harness est supprimé. Les mots de passe ne figurent ni dans la ligne de commande, ni dans les rapports. Le nom historique `restauration_checks` de la base isolée provient de l'infrastructure réutilisée : il ne désigne aucune base de l'application de l'utilisateur.

## Vérifier une évolution depuis la version précédente

Le schéma initial doit être produit depuis **exactement `036f884346fa1b0dd04c435683ac68a247cc1174`**, révision qui contient Restauration mais pas BTP. Il ne faut ni utiliser le nouveau modèle BTP pour produire ce schéma, ni réutiliser l'ancien schéma `a9690a1` employé lors des tests de Restauration.

Le test attend un fichier SQL contenant :

- le résultat de `ErpDbContext.Database.GenerateCreateScript()` exécuté depuis les sources de `036f884` ;
- l'en-tête de provenance `-- Exact source model: 036f884346fa1b0dd04c435683ac68a247cc1174` ;
- une ancienne ligne `Parametres` de l'ancien modèle, `Id = 1`, avec `RestaurationActive = true` ;
- un tiers `Id = 9000`, `Code = LEGACY_BTP_TEST`, `RaisonSociale = Legacy data preserved` ;
- un dépôt `Id = 9000`, `Code = LEGACY_BTP_DEPOT` ;
- une table de restaurant `Id = 9000`, `Code = LEGACY_BTP_TABLE`, `Libelle = Legacy restaurant preserved`, `DepotId = 9000`.

Créer un export ou un worktree détaché de cette révision, puis un petit projet console .NET 10 qui référence **son** `backend/Erp.Api/Erp.Api.csproj`. Le code de génération est :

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
    "-- Exact source model: 036f884346fa1b0dd04c435683ac68a247cc1174\n" +
    db.Database.GenerateCreateScript() +
    Insert("Parametres", new Parametres { Id = 1, RestaurationActive = true }) +
    Insert("Tiers", new Tier { Id = 9000, Code = "LEGACY_BTP_TEST",
        RaisonSociale = "Legacy data preserved", EstClient = true }) +
    Insert("Depots", new Depot { Id = 9000, Code = "LEGACY_BTP_DEPOT",
        Libelle = "Legacy depot preserved" }) +
    Insert("TablesRestauration", new TableRestauration { Id = 9000,
        Code = "LEGACY_BTP_TABLE", Libelle = "Legacy restaurant preserved",
        DepotId = 9000, Places = 4 }));
```

Cette génération ne contacte aucun serveur. Les valeurs de tous les autres champs obligatoires proviennent ainsi des valeurs par défaut du véritable ancien modèle.

```bash
dotnet run --project backend/Erp.Btp.Checks -c Release --no-build -- \
  --postgres-bin "$(pg_config --bindir)" \
  --baseline-schema /tmp/btp-baseline-036f884.sql \
  --report /tmp/btp-upgrade-tests.json
```

Le harness crée une première base neuve, puis une seconde base temporaire contenant le schéma ancien. Sur la seconde, c'est le démarrage réel de l'API et `MiseAJourBase` qui ajoutent les tables, colonnes, clés et index. La suite contrôle ensuite la conservation des données sentinelles et du module Restauration actif, puis répète les comportements métier.

## Non-régression Restauration

```bash
dotnet run --project backend/Erp.Restauration.Checks -c Release --no-build -- \
  --postgres-bin "$(pg_config --bindir)" \
  --report /tmp/restauration-regression-btp.json
```

Cette passe exécute les **8 groupes Core et 18 groupes API**, notamment stock, POS, encaissement répété, concurrence, annulation, cuisine, traiteur et clôture de caisse. Elle utilise un cluster distinct de ceux de BTP.

## Contrôle du frontend sur la vraie API

L'option navigateur prépare les référentiels et les comptes du banc de test, puis démarre un script Node local de confiance comme enfant du même processus. Cela permet de garder PostgreSQL, API, Vite et navigateur dans le même environnement réseau isolé.

```bash
dotnet run --project backend/Erp.Btp.Checks -c Release --no-build -- \
  --postgres-bin "$(pg_config --bindir)" \
  --browser-script /chemin/vers/btp-real-browser-smoke.cjs \
  --node node \
  --report /tmp/btp-browser-tests.json
```

Par réutilisation du harness, le script reçoit les variables historiques `RESTAURATION_API_URL`, `RESTAURATION_LOGIN`, `RESTAURATION_PASSWORD`, `RESTAURATION_ALLOW_TEST_WRITES=1` et `RESTAURATION_VITE_PORT`. Les comptes `btp-terrain` et `btp-reader` partagent le mot de passe de test aléatoire communiqué en environnement. Le script doit arrêter Vite et le navigateur et retourner un code non nul au moindre échec. Il ne faut jamais réutiliser ce parcours d'écriture sur une base de production.

Le parcours de livraison couvre les formulaires réels du chantier, lots, tâches, journal, dépenses, matériaux, pièces liées, gestion d'un conflit 409, permissions terrain/lecture, annulations et restitution de stock. Des captures de contrôle vérifient aussi le mobile et l'arabe RTL. Ce contrôle visuel est complémentaire aux assertions API ; il n'est pas remplacé par la seule compilation TypeScript.

## Portée et limites connues

La confidentialité vérifiée concerne les **écrans et routes BTP de terrain**, ainsi que les données des pièces commerciales liées. Les routes BTP de gestion demandent leur permission propre et la projection terrain exclut les champs financiers.

Le socle existant possède par ailleurs des routes marquées `LectureLibre`, notamment des lectures d'articles et de lots disponibles, qui peuvent exposer des tarifs ou coûts à un utilisateur authentifié sans permission de gestion BTP. Ces contrats historiques n'ont pas été modifiés par ce module. Les résultats ci-dessus ne constituent donc pas un audit global des autorisations de l'ERP, ni une garantie d'isolation financière sur toutes ses routes.

Les essais utilisent des jeux de données synthétiques limités. Ils ne mesurent pas la charge maximale, le dimensionnement en production ou l'évolution d'une base contenant des personnalisations manuelles de schéma. Le scénario d'évolution reproduit précisément le modèle `036f884` et les données sentinelles décrites plus haut.
