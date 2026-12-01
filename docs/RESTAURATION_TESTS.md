# Vérifications du module Restauration / café / traiteur

Le projet `backend/Erp.Restauration.Checks` vérifie les règles de calcul et le fonctionnement de la vraie API contre un PostgreSQL local éphémère. Il utilise les contrôleurs, l’authentification par cookie, les services, le démarrage et le mécanisme `MiseAJourBase` de l’application. Il ne remplace pas les transactions ou les contraintes PostgreSQL par des mocks.

## Résultat de la validation de livraison

Le lancement complet avec PostgreSQL **17.7** et le schéma de référence du commit `a9690a1e115820957081d84306a6968b96307b59` a terminé avec **44 groupes réussis, 0 échec, 0 groupe ignoré**, code de sortie `0` : huit groupes Core, dix-huit sur base neuve et dix-huit après mise à jour. La compilation complète a réussi avec le seul avertissement préexistant `CS9113` de `DocumentService` ; la recompilation du mode navigateur a également réussi. Aucun répertoire de cluster temporaire ne subsiste après le lancement. Ces résultats incluent les gardes finales empêchant le déplacement des références de table/carte déjà utilisées et les assertions de retour arrière du compteur de tickets et des mouvements de caisse.

Un lancement navigateur séparé a ensuite réussi **onze étapes** contre une nouvelle base isolée et la vraie API : authentification par cookie, cinq vues, création React d’une commande à emporter, envoi, préparation puis état prêt, ouverture du POS lié et verrouillé, puis cuisine arabe à 390 px sans débordement. Aucune erreur JavaScript n’a été observée et l’annulation de la seule commande de ce smoke a été confirmée. Le navigateur n’a envoyé aucun paiement ; les encaissements réels dans la base de test sont couverts par les groupes HTTP ci-dessus.

La vérification finale de la solution complète en Release réussit. La suite globale `Erp.Core.Checks` affiche **227 contrôles réussis** ; elle inclut aussi les nouveaux modules dans ses contrôles du catalogue de droits. Le build frontend TypeScript/Vite réussit également. Vite conserve son avertissement sur la taille du JavaScript principal (1 648,19 ko, soit 454,94 ko compressés) ; cet avertissement ne bloque pas la génération des fichiers de production.

## Lancement

Prérequis : SDK .NET 10 et exécutables PostgreSQL `initdb`, `postgres`, `pg_ctl` disponibles dans un même répertoire. Exécuter avec un compte utilisateur ordinaire pouvant démarrer `initdb` et ouvrir des ports TCP locaux.

Depuis la racine du dépôt :

```sh
dotnet build backend/Erp.Restauration.Checks/Erp.Restauration.Checks.csproj \
  -c Release -m:1 -nr:false -p:UseSharedCompilation=false

dotnet backend/Erp.Restauration.Checks/bin/Release/net10.0/Erp.Restauration.Checks.dll \
  --postgres-bin "$(pg_config --bindir)" \
  --report /tmp/restauration-results.json
```

`RESTAURATION_POSTGRES_BIN` peut remplacer `--postgres-bin`. Le rapport JSON indique chaque groupe réussi, échoué ou ignoré ; un échec donne un code de sortie `1`. Sans chemin PostgreSQL, seuls les huit groupes Core sont exécutés et l’intégration est explicitement marquée `SKIP`. Ce lancement réduit ne prouve donc pas le bon fonctionnement de l’API ou des transactions. La CI fournit le chemin PostgreSQL pour exécuter aussi l’intégration.

L’option `--report` est facultative ; son répertoire parent doit déjà exister. Les paramètres `-m:1`, `-nr:false` et `UseSharedCompilation=false` permettent également la compilation dans des environnements où les processus de compilation partagés ne sont pas disponibles.

## Mode navigateur séparé

`--browser-script` lance uniquement de nouvelles fixtures puis un script Node local de confiance : les 44 groupes ne sont pas rejoués. Le script doit disposer de Playwright, d’un navigateur et du frontend, puis démarrer son propre Vite en utilisant l’API transmise dans son environnement. Ce mode est facultatif et ne fait pas partie de la CI PostgreSQL.

```sh
dotnet backend/Erp.Restauration.Checks/bin/Release/net10.0/Erp.Restauration.Checks.dll \
  --postgres-bin "$(pg_config --bindir)" \
  --browser-script /chemin/restauration-real-browser-smoke.cjs \
  --report /tmp/restauration-browser-results.json
```

Le harness transmet `RESTAURATION_API_URL`, `RESTAURATION_LOGIN`, `RESTAURATION_PASSWORD`, `RESTAURATION_ALLOW_TEST_WRITES=1` et un `RESTAURATION_VITE_PORT` libre uniquement au processus enfant. Le script doit sortir avec un code non nul à la première anomalie, arrêter ses propres processus dans un `finally` et ne jamais afficher les identifiants. `--node /chemin/node` permet de choisir l’exécutable Node. L’API et PostgreSQL restent arrêtés par le harness, quel que soit le résultat. Le script de smoke utilisé lors de cette validation était un outil local de contrôle ; aucune dépendance Playwright n’est ajoutée à l’application de production.

## Isolement et arrêt

Le programme crée un répertoire temporaire avec son propre marqueur de propriété, un nouveau cluster et une nouvelle base. Il choisit des ports libres, écoute uniquement sur `127.0.0.1` et désactive le socket Unix, inutile pour les tests. L’authentification PostgreSQL locale de ce cluster de test est sans mot de passe ; le cluster ne doit pas être exposé ni conservé comme serveur partagé.

Aucune chaîne de connexion à une base existante n’est acceptée. L’API reçoit exclusivement celle du cluster créé par le programme. Les comptes applicatifs sont fictifs et utilisent un mot de passe aléatoire créé en mémoire, non écrit dans les rapports. Les clés locales de protection des cookies sont stockées dans le même répertoire temporaire.

Les blocs `await using` arrêtent l’API puis PostgreSQL et suppriment le répertoire possédé par le programme, y compris lorsqu’une vérification échoue. Les requêtes concurrentes et l’API sont lancées dans le même arbre de processus que le cluster ; le test fonctionne aussi lorsque chaque commande de terminal possède son propre espace réseau.

## Couverture Core

Les huit groupes appellent les fonctions de production `RestaurationCalculs` :

- Occupation d’une table pendant les états actifs, puis libération après encaissement ou annulation.
- Matrice complète des transitions d’état : étapes sautées, retours en arrière et états terminaux.
- Matrice des transitions autorisées à la cuisine : préparation puis prêt.
- Calcul d’une commande avec TVA à 19 % et 7 %.
- Quantités fractionnaires et arrondi à trois décimales, y compris la demi-millime.
- Rejet des quantités, prix et taux de TVA invalides.
- Mise à l’échelle d’une recette selon son rendement, avec pertes en pourcentage.
- Rejet d’un rendement de recette ou de pertes invalides.

## Couverture PostgreSQL et HTTP

Dix-huit groupes sont exécutés sur chaque base de test. Un groupe rassemble plusieurs requêtes et assertions ; leur nombre ne doit pas être présenté comme un nombre de cas unitaires indépendants.

| Groupe | Résultat attendu contrôlé |
| --- | --- |
| Schéma et activation | Nouvelles tables accessibles, index unique partiel présent, clés étrangères présentes, module désactivé par défaut. |
| Module désactivé | Lecture et création refusées, aucune table créée. |
| Authentification et droits | Réponse `401` sans session ; `403` sans droit ; lecture possible mais écritures interdites au profil en lecture seule. |
| Périmètre des dépôts | Contexte limité au dépôt autorisé ; accès direct, création, envoi et besoins d’un autre dépôt refusés. |
| Réservation concurrente d’une table | Deux créations réellement en attente du verrou PostgreSQL ; une seule réussit, l’autre répond `409` ; une seule commande active reste associée à la table. |
| Anciennes révisions | Les anciennes versions d’une commande, d’une table ou d’un élément de carte répondent `409` sans écraser la modification acceptée. |
| Parcours cuisine | Pas de saut d’étape ; données de prix absentes du contrat cuisine ; passage préparation → prêt → servi ; aucun ticket, paiement, mouvement ou prélèvement de stock avant encaissement. |
| Identité des références utilisées | Déplacement d’une table ayant un historique refusé même après libération ; changement d’article ou de dépôt d’un élément de carte utilisé refusé ; anciennes références et versions conservées. |
| Conditions d’encaissement | État prêt/servi, droit de création POS et session POS ouverte exigés. |
| Paiement insuffisant | Rejet et absence de changement de commande, stock, tickets, paiements, mouvements de caisse et compteur de tickets. |
| Stock insuffisant | Retour arrière de toute la transaction POS, sans changement de version de commande ni consommation du compteur de tickets. |
| Encaissement concurrent et rejoué | Deux requêtes réellement en attente sur la même commande ; un seul ticket, paiement, mouvement de sortie, prélèvement de stock et numéro de ticket ; réponse perdue rejouable sans duplication. |
| Besoins traiteur | Pour 20 portions, recette de rendement 10, composant 0,5 et pertes 10 % : besoin 1,100 ; stock 0,400 ; manque 0,700. Filtres de date et exclusion d’une commande annulée ; aucun mouvement de stock. |
| Prix et TVA figés | Modification du catalogue après prise de commande sans changement de la commande ; champs POS supplémentaires falsifiés ignorés ; ticket conforme aux lignes enregistrées. |
| POS existant | Vente normale, remplacement d’un ticket non lié à une commande restaurant, annulation et restitution du stock. |
| Annulation POS liée | Commande restaurant annulée, lien du ticket conservé, nouvel encaissement refusé et table réutilisable. |
| Clôture de session | Clôture avec montants attendus, puis nouvelle réception d’un encaissement déjà réussi sans créer de ticket supplémentaire. |
| Désactivation immédiate | API refusée après désactivation, y compris pour une commande déjà stockée et une session déjà connectée. |

La concurrence est rendue observable : une troisième connexion garde le verrou de la ligne cible ; le test attend que **les deux requêtes HTTP** soient en attente d’un verrou dans `pg_stat_activity`, puis le libère. Le groupe échoue si cette simultanéité n’est pas observée. Un simple lancement de deux tâches sans chevauchement effectif ne suffit donc pas à faire réussir ces scénarios.

Les fixtures initiales de stock, articles, recette et profils sont écrites directement dans la base isolée. Les tables, la carte, les commandes, les transitions, l’encaissement et les opérations POS sont ensuite exécutés par HTTP. Les effets sont relus directement dans PostgreSQL, indépendamment du JSON retourné par le service.

## Vérification d’une mise à jour depuis un ancien schéma

Pour reproduire une évolution de base réelle, préparer un fichier SQL obtenu avec `ErpDbContext.Database.GenerateCreateScript()` depuis le modèle de l’ancienne révision. Ce fichier doit inclure une ancienne ligne `Parametres` avec `Id = 1` et un tiers sentinelle dont `Code = 'LEGACY_RESTAURATION_TEST'` et `RaisonSociale = 'Legacy data preserved'`. Les autres champs obligatoires doivent provenir des valeurs par défaut de ce même ancien modèle. Ne pas générer le schéma initial avec la nouvelle version.

```sh
dotnet backend/Erp.Restauration.Checks/bin/Release/net10.0/Erp.Restauration.Checks.dll \
  --postgres-bin "$(pg_config --bindir)" \
  --baseline-schema /chemin/ancien-schema.sql \
  --report /tmp/restauration-upgrade-results.json
```

Le programme réalise alors deux passages dans deux clusters distincts : base neuve, puis ancien schéma chargé avant démarrage de l’API actuelle. Le démarrage réel applique `MiseAJourBase`. Le deuxième passage vérifie également la conservation du tiers sentinelle et la valeur `false` du nouveau paramètre dans l’ancienne ligne. Tous les scénarios HTTP sont rejoués sur cette base mise à jour.

Pour cette livraison, le schéma de référence a été généré depuis un checkout détaché du commit **`a9690a1e115820957081d84306a6968b96307b59`**. Le schéma généré et les bases temporaires ne sont pas livrés dans le dépôt ; la CI exécute les scénarios sur une base neuve. L’essai de migration locale couvre le schéma de ce commit et ces données sentinelles ; il ne constitue pas un inventaire des variantes de données présentes dans des installations réelles.

## Portée des résultats

Ces vérifications portent sur le nouveau module et les parcours POS directement concernés. Elles ne remplacent pas une recette avec les données d’un établissement, un test de charge soutenue ou les vérifications d’impression et de matériel de caisse. La suite API ne valide pas la présentation visuelle du frontend ; celle-ci est vérifiée séparément avec les composants réels du navigateur.
