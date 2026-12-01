# BTP et gestion de chantiers

Le module suit les chantiers depuis leur préparation jusqu'à leur clôture : client, dépôt, lots, budgets, tâches, avancement, journal de terrain, dépenses et matériaux consommés. Il réutilise les tiers, articles, dépôts, documents commerciaux, droits et mouvements de stock de l'ERP.

Les coûts sont des données de suivi analytique **hors taxes**. Leur validation dans BTP ne crée pas de paiement, de facture ni d'écriture comptable. Ces opérations restent dans les modules habituels.

## Activer et préparer

1. Dans **Administration → Paramétrage → Modules**, activer **BTP et gestion de chantiers**. Il est désactivé par défaut après la mise à jour ; l'activation actualise le menu.
2. Dans **Utilisateurs et profils**, choisir un profil BTP et affecter les dépôts autorisés.
3. Vérifier les clients et les fournisseurs existants ainsi que les articles gérés en stock. Le dépôt d'un chantier doit être réel et actif.
4. Dans **BTP → Nouveau chantier**, sélectionner le client et le dépôt, puis renseigner le libellé, le responsable, l'adresse, les dates et le montant du marché HT.
5. Créer les lots et leurs budgets, puis les tâches prévues. Passer le chantier de **Brouillon** à **Planifié**, puis **En cours** pour enregistrer l'activité.
6. Suivre les dépenses, matériaux et observations ; contrôler la synthèse avant de clôturer.

Le responsable d'un chantier est un texte libre. Le module fonctionne sans activation des Ressources humaines, de la Paie, du POS ou de la Fabrication.

## Écrans disponibles

| Écran | Fonction |
|---|---|
| Tableau de bord BTP | Chantiers, budgets, coûts validés, tâches en retard et pièces de coût à valider, selon le dépôt. |
| Chantiers | Recherche et filtres ; accès aux dossiers. |
| Fiche chantier | Synthèse, lots, planning, coûts, matériaux et documents rattachés. |
| Planning des chantiers | Vue transversale des tâches, de leurs périodes, responsables, états et avancements. |
| Suivi terrain | Avancement des lots et tâches ; journal daté avec météo, effectif, heures, travaux et incidents. |

Le suivi terrain possède ses propres autorisations. Ses réponses API omettent les budgets, montants du marché, dépenses, prix, coûts de matériaux et pièces commerciales. Il conserve les informations opérationnelles nécessaires : chantier, client, dépôt, adresse, responsable, dates, tâches et journal.

## Cycle du chantier

| État | Usage et passage suivant |
|---|---|
| Brouillon | Préparer le dossier, les lots et le planning ; passer à **Planifié**. |
| Planifié | Organisation prête ; passer à **En cours** au démarrage. |
| En cours | Saisir l'activité et valider les coûts ; **Suspendre** ou **Terminer**. |
| Suspendu | Conserver le dossier et réorganiser le planning ; **Reprendre** pour poursuivre l'activité. |
| Terminé | Dossier clôturé, consultable et verrouillé. |
| Annulé | Dossier conservé avec auteur, date et motif d'annulation ; verrouillé. |

La clôture exige toutes les tâches terminées, tous les lots à 100 % et aucune dépense ou consommation encore en brouillon. Un chantier terminé ne se rouvre pas dans cette version.

L'annulation d'un chantier exige le droit **btp : supprimer** et un motif. Toute dépense ou consommation validée doit être annulée auparavant afin de préserver la cohérence des coûts et du stock. Le chantier et son historique sont conservés.

Les opérations portent un numéro de version. Si deux utilisateurs modifient le même élément, la version périmée reçoit un conflit : actualiser les données avant de recommencer. Les opérations de stock et les changements d'état sont aussi protégés par des transactions et des verrous en base.

## Lots, budgets et avancement

Chaque lot porte un code unique dans son chantier, un libellé, un budget HT et un avancement compris entre 0 et 100 %. Exemples : gros œuvre, électricité, plomberie, peinture. Une tâche peut être affectée à un lot ; les dépenses et consommations peuvent également lui être rattachées.

L'avancement global utilise les budgets des lots comme pondération :

`avancement chantier = somme(budget du lot × avancement du lot) / somme(budgets)`

Si tous les budgets valent zéro, l'application prend la moyenne simple des avancements des lots. Sans lot, l'avancement vaut zéro. L'avancement des tâches est suivi séparément : terminer une tâche ne met pas automatiquement un lot à 100 %.

Exemple : un lot budgété à 60 000 avec 50 % d'avancement et un lot à 40 000 avec 25 % donnent **40 %** d'avancement global. Les tâches et lots restent modifiables pendant l'exécution, avant la clôture.

Les tâches utilisent quatre états : **À faire**, **En cours**, **Bloquée**, **Terminée**. Une tâche à faire est à 0 % ; une tâche terminée est à 100 %. Les dates doivent être cohérentes avec la période du chantier.

Les mises à jour de l'avancement et du journal exigent un chantier **En cours**. Un compte rendu ne peut pas être daté dans le futur. Les heures saisies sont le total des heures de travail du compte rendu ; elles ne sont pas multipliées automatiquement par l'effectif.

Une suppression de lot est refusée s'il possède un avancement ou des éléments associés. Le journal de terrain se corrige avec un numéro de version ; il ne possède pas de suppression métier.

## Dépenses et indicateurs HT

Les catégories de dépense sont **main-d'œuvre**, **sous-traitance**, **location de matériel**, **frais généraux** et **autre**. Une dépense renseigne sa date, son libellé et son montant HT ; le fournisseur, le lot, la référence et les notes sont facultatifs.

Une dépense en brouillon est modifiable et n'entre pas dans les coûts réels. Sa validation la fige et l'inclut dans la synthèse. Pour corriger une dépense validée, l'annuler avec un motif puis saisir la bonne dépense. L'annulation conserve la pièce et la retire des coûts réels.

Les montants acceptent jusqu'à **trois décimales**, conformément aux montants au millime du projet.

| Indicateur | Calcul et interprétation |
|---|---|
| Marché HT | Montant saisi dans la fiche chantier ; il ne représente pas le total facturé. |
| Budget HT | Somme des budgets des lots. |
| Coût réel HT | Dépenses validées + coûts figés des consommations validées. |
| Budget restant HT | Budget HT − coût réel HT ; négatif en cas de dépassement. |
| Marge prévisionnelle HT | Marché HT − budget HT. |
| Marge courante HT | Marché HT − coût réel HT ; ce solde n'est pas un bénéfice final tant que les coûts futurs restent à engager. |

Les dépenses n'automatisent ni la paie ni les paiements fournisseurs. Pour les matériaux stockés, utiliser les consommations afin de valoriser leur sortie réelle. Ne pas ressaisir le même coût matériel comme dépense analytique.

La validation d'une dépense ou d'une consommation refuse une date future et exige un chantier en cours. Les valeurs figées d'une pièce annulée restent visibles dans son historique, mais sont exclues de la synthèse.

## Consommations de matériaux

Une consommation appartient au dépôt du chantier. Elle contient les articles, quantités et, selon leur suivi, les lots, zones ou numéros de série. La saisie en brouillon ne réserve et ne sort aucun stock.

À la validation, le service BTP appelle le **StockService** existant. La sortie respecte les règles de l'article, du dépôt, du stock disponible, des lots et des séries. Les coûts réellement utilisés par les mouvements sont enregistrés dans la consommation ; une évolution ultérieure du catalogue ne recalcule pas l'ancien coût du chantier.

La validation est atomique : une erreur sur une ligne annule l'ensemble de la sortie. Une nouvelle tentative de validation d'une consommation déjà validée ne crée pas une deuxième sortie.

L'annulation exige un motif et restitue les quantités aux lots, zones et séries d'origine, avec les coûts mémorisés. Une nouvelle tentative d'annulation ne crée pas une deuxième restitution. Les mouvements de sortie et de retour restent reliés à la consommation pour l'historique.

Le droit **btp : modifier** autorise la validation ; **btp : supprimer** autorise l'annulation. L'utilisateur doit toujours avoir accès au dépôt du chantier. Il n'est pas nécessaire de lui attribuer en plus le droit de modifier directement le module Stock.

## Devis, factures et achats rattachés

Le dossier peut rattacher un **devis**, une **facture client**, une **facture fournisseur** ou un **bon de commande fournisseur** existant. Les droits de consultation du module d'origine sont vérifiés, en plus du droit BTP. Le client des pièces de vente doit correspondre au client du chantier ; les contraintes de dépôt sont contrôlées lorsque la pièce porte un dépôt.

Seules les pièces validées sont proposées au rattachement ; un devis déjà transformé reste admissible. Les brouillons et pièces annulées ne sont pas proposés. Pour une facture fournisseur issue de réceptions, toutes ses réceptions doivent appartenir au dépôt du chantier et être non annulées.

Une même pièce ne peut pas être affectée à plusieurs chantiers. Son montant reste visible selon les autorisations du module d'origine. Le rattachement n'écrit pas dans la pièce d'origine et ne change pas son processus de validation, de paiement ou d'annulation.

**Ces liens sont informatifs.** Le montant d'une facture ou d'une commande liée n'est pas ajouté automatiquement au coût réel. Cette règle évite notamment d'additionner l'achat d'un matériau à sa consommation. La version initiale ne calcule pas de chiffre d'affaires facturé consolidé dans BTP.

## Profils et périmètres

Deux modules de droits sont ajoutés : **btp** et **btp-terrain**. Les profils types apparaissent à la mise à jour ; les droits déjà personnalisés ne sont pas écrasés.

| Profil type | Gestion BTP | Suivi terrain | Référentiels et pièces |
|---|---|---|---|
| Responsable BTP | Lire, créer, modifier, supprimer/annuler | Lire, créer, modifier | Consultation tiers, articles, stock, dépôts, devis, factures et achats. |
| Conducteur de travaux | Lire, créer, modifier | Lire, créer, modifier | Consultation tiers, articles, stock et dépôts. Les pièces commerciales nécessitent des droits supplémentaires. |
| Chef de chantier | Aucun accès financier BTP | Lire, créer, modifier | Informations opérationnelles du chantier uniquement. |

Les profils et leurs droits restent configurables. Toutes les listes, fiches et mutations appliquent le périmètre des dépôts côté serveur. Un accès direct à une URL ou à l'API ne contourne pas ces contrôles.

La séparation financière décrite ici concerne les écrans et les API **BTP**. Certains points d'accès historiques de l'ERP marqués `LectureLibre`, notamment la consultation des articles et des lots disponibles, peuvent encore communiquer des tarifs ou coûts à un compte authentifié sans droit de gestion BTP. Ils nécessitent un durcissement global des autorisations pour garantir une confidentialité financière sur l'ensemble de l'ERP ; cette livraison ne constitue pas un audit complet de ces accès historiques.

## Mise à jour d'une installation existante

Le module ajoute ses tables, les relations de stock et la propriété `Parametres.BtpActive`. Il suit le mécanisme `MiseAJourBase` : création sur base vide ou rattrapage additif sur une base du projet sans migrations. Les données existantes, notamment celles de Restauration, sont conservées.

Deux séquences sont ajoutées sans modifier les séquences existantes : **CHN**, préfixe **CH**, pour les chantiers ; **CSC**, préfixe **CCH**, pour les consommations. Leur remise à zéro annuelle est désactivée par défaut. Elles se règlent dans **Numérotation et codification**.

Pour une installation utilisant déjà ses propres migrations EF, générer et relire une migration correspondant au nouveau modèle avant déploiement. Utiliser la procédure habituelle de sauvegarde et de mise à jour du projet. Désactiver BTP masque le menu et bloque les opérations métier, tout en gardant ses données.

## Périmètre de cette version

La version initiale couvre la gestion opérationnelle, les budgets, les coûts validés et le suivi de matériaux. Elle n'automatise pas les situations de travaux, les décomptes, les retenues de garantie, la facturation à l'avancement, les acomptes contractuels, les pointages salariés, les engins, les pièces jointes de chantier, la planification de dépendances entre tâches ou le fonctionnement hors connexion.

Les devis, factures, règlements, salaires et locations continuent à être gérés avec leurs fonctions ERP existantes. Ces extensions pourront être ajoutées au-dessus des liens et des coûts de cette première version.

## Structure technique et vérification

- `backend/Erp.Core/Domain/Btp.cs` : chantiers, lots, tâches, journal, dépenses, consommations et liens.
- `backend/Erp.Core/Services/BtpCalculs.cs` : règles d'état, avancement et synthèse financière.
- `backend/Erp.Api/Services/BtpService.cs` : permissions, dépôts, transactions et intégration stock.
- `backend/Erp.Api/Controllers/BtpController.cs` : routes API de gestion et de terrain.
- `frontend/src/pages/Btp.tsx` et `btp.css` : interface du module.
- `backend/Erp.Btp.Checks` : contrôles métier et intégration HTTP/PostgreSQL.

Les commandes et les scénarios de vérification sont décrits dans [BTP_TESTS.md](BTP_TESTS.md).
