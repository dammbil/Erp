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

## Marché, situations de travaux et réception

Fonctions inspirées des logiciels de gestion BTP (facturation à l'avancement, décomptes, retenue de garantie).

### Marché et avenants (onglet « Marché et avenants »)

- **Bordereau des prix (BPU / DQE)** : postes numérotés (n°, désignation, unité, quantité du marché, prix unitaire HT, lot). Le
  **montant du marché** devient la somme des postes. Saisie poste par poste ou **collage depuis Excel** (n° ; désignation ; unité ;
  quantité ; prix unitaire ; code du lot facultatif), un n° existant non encore situé étant mis à jour.
- **Avenants** : numérotés, datés, avec objet ; leurs postes (travaux supplémentaires) s'ajoutent au marché.
- Un poste déjà situé garde son prix unitaire et sa quantité ne descend pas sous la quantité exécutée ; il ne se supprime plus.
- **Conditions du marché** : TVA des situations, **retenue de garantie** (% du TTC, 10 % par défaut), **avance de démarrage** (% du
  marché), **pénalités de retard** (montant HT par jour au-delà de la fin prévue, plafond en % du marché).
- **Avance** : « Facturer l'avance » crée la facture client (brouillon) de l'avance forfaitaire.

### Situations de travaux (onglet « Situations de travaux »)

1. **Nouvelle situation** : période arrêtée, quantités **cumulées** exécutées par poste (ou % cumulé), reprises de la situation précédente.
2. Le **décompte** est calculé : cumul HT − situations précédentes = travaux de la période ; **remboursement de l'avance** au prorata
   (avance × cumul / marché, moins le déjà remboursé) ; **pénalités** (proposées d'après le retard) ; TVA ; **retenue de garantie** sur le
   TTC ; **net à payer**.
3. **Valider** fige le décompte ; l'avancement des lots qui ont des postes suit le montant exécuté.
4. **Facturer** crée la facture client (brouillon) : une ligne par poste (quantité du mois × prix), lignes négatives pour l'avance et les
   pénalités, mention de la retenue de garantie et du net à payer. Elle se valide ensuite dans Ventes › Factures.
5. **Décompte** imprimable (détail par poste, récapitulatif, montant en lettres, signatures).

Une quantité cumulée ne dépasse pas la quantité du marché (passer un avenant). Seule la dernière situation validée s'annule, après
annulation de sa facture. La retenue de garantie reste due sur les factures des situations jusqu'à la réception définitive.

### Réception, réserves et cautions

- **Réception provisoire** (avec ou sans réserves) puis **réception définitive**, qui exige toutes les réserves levées et rend la retenue
  de garantie exigible.
- **Réserves** : description, localisation, lot, intervenant, échéance ; levée datée (ou réouverture) ; photos et procès-verbaux joints.
- **Cautions bancaires** : provisoire, définitive, restitution d'avance, retenue de garantie ; banque, n°, montant, échéance, **mainlevée**.
- **Photos et documents du chantier** (plans, PV, photos d'avancement) sous le journal.

## Exécution du marché : délais, ordres de service, révision (onglet « Délais et révision »)

- **Délai contractuel** en jours calendaires (à défaut, la fin prévue du chantier).
- **Ordres de service** numérotés : démarrage (le chantier passe en cours), arrêt (suspendu), reprise, prolongation de délai, autre.
  La **fin contractuelle** = démarrage + délai + jours d'arrêt + prolongations ; aucun retard ne court pendant un arrêt.
- **Pénalités de retard** proposées dans chaque situation d'après la fin contractuelle (pénalité journalière et plafond du marché).
- **Révision des prix** : P = P0 × (a + Σ bᵢ × Iₙ / I₀), part fixe et coefficients (somme = 1), mois de base ; les **index de prix**
  (BTP › Référentiels › Index de prix) reçoivent leurs valeurs mensuelles. Le coefficient K s'applique aux travaux de chaque situation
  (révision **provisoire** si l'index du mois n'est pas publié) et ajoute une ligne « Révision des prix » à la facture.

## Étude de prix, budget et marge à terminaison

- **Bibliothèque d'ouvrages** (BTP › Référentiels) : sous-détail de prix par unité (main-d'œuvre, matériaux, matériel, sous-traitance,
  frais), **déboursé sec** et **coefficient de vente** → prix de vente. Un ouvrage déjà utilisé est désactivé au lieu d'être supprimé.
- Bordereau : **« Depuis la bibliothèque »** crée un poste chiffré (prix de vente modifiable, déboursé unitaire conservé) ; le déboursé
  se saisit aussi à la main. **« Reprendre le budget de l'étude »** fixe le budget de chaque lot = Σ quantités × déboursés.
- Onglet **« Budget et marge »** : par lot, marché, étude, budget, réalisé par nature (main-d'œuvre, matériel, matériaux, sous-traitance,
  autres), avancement, **reste à faire** = budget × (1 − avancement), **coût à terminaison** = réalisé + reste à faire, écart ;
  **marge prévue** et **marge à terminaison** du chantier.

## Pointage de la main-d'œuvre et du matériel (onglet « Pointages »)

- Heures par jour, salarié (ou intervenant extérieur) ou engin (équipement / véhicule du parc, ou matériel loué), lot, coût horaire.
- Coût horaire proposé : salaire mensuel ÷ (heures hebdomadaires × 52 / 12), ou taux horaire / journalier, majoré des **charges
  patronales** du paramétrage de paie ; pour un engin, le dernier coût pointé. 24 heures par salarié et par jour au plus, tous chantiers confondus.
- Brouillon → validé (le montant entre dans le coût réel et la synthèse) → annulé avec motif.

## Planning ordonnancé (onglet « Planning »)

- **Liens** entre tâches : fin → début, début → début, fin → fin, avec **décalage** (séchage, ou chevauchement si négatif) ; les boucles
  sont refusées.
- **Chemin critique** (dates au plus tôt / au plus tard, **marge totale**), **diagramme de Gantt** avec flèches des liens, marges, fin
  prévue et date du jour ; **conflits** signalés (tâche prévue avant la fin de ses prédécesseurs).
- **« Recaler le planning »** décale les tâches non commencées à leur date au plus tôt (refusé au-delà de la fin prévue du chantier).

## Sous-traitance (onglet « Sous-traitance »)

- **Contrat** par sous-traitant (fournisseur) : objet, lot, montant HT, retenue de garantie (≤ 10 %), signature, **agrément du maître
  d'ouvrage**, **paiement direct** éventuel ; brouillon → signé (actif) → soldé, ou résilié avec motif.
- **Situations du sous-traitant** : avancement cumulé → cumul, montant de la période, retenue et net. La validation crée la **dépense de
  sous-traitance** du chantier (lot et fournisseur du contrat) ; seule la dernière situation s'annule (sa dépense avec elle).

## Attachements, métrés et photothèque (onglet « Attachements et métrés »)

- **Attachement** contradictoire (date, objet, signataire du maître d'œuvre) avec **lignes de métré** par poste : quantité = nombre ×
  longueur × largeur × hauteur (dimensions vides = 1, nombre négatif pour les déductions).
- Validation refusée si le métré cumulé dépasse la quantité du marché (passer un avenant) ; un attachement couvert par une situation
  validée ne s'annule plus.
- Dans une situation, **« Reprendre les métrés validés »** remplit les quantités cumulées à la date d'arrêté.
- **Photos et documents** sur le dossier, chaque journée du journal, les réserves et les attachements ; **photothèque** du chantier.

## Périmètre de cette version

Ne sont pas encore automatisés : l'affectation planifiée des engins (réservations), le nivellement des ressources et le fonctionnement
hors connexion.

## Structure technique et vérification

- `backend/Erp.Core/Domain/Btp.cs` : chantiers, lots, tâches, journal, dépenses, consommations et liens.
- `backend/Erp.Core/Services/BtpCalculs.cs` : règles d'état, avancement et synthèse financière.
- `backend/Erp.Api/Services/BtpService.cs` : permissions, dépôts, transactions et intégration stock.
- `backend/Erp.Api/Services/BtpMarche.cs` : marché, avenants, situations et facturation, réception, réserves, cautions.
- `backend/Erp.Api/Services/BtpExecution.cs` : délais, ordres de service, révision des prix et index.
- `backend/Erp.Api/Services/BtpEtude.cs` : bibliothèque d'ouvrages, budget et terminaison, pointages.
- `backend/Erp.Api/Services/BtpSousTraitance.cs` : dépendances, chemin critique, recalage ; sous-traitance.
- `backend/Erp.Api/Services/BtpAttachements.cs` : attachements, métrés, photothèque.
- `frontend/src/pages/BtpMarche.tsx` et `frontend/src/print/PrintSituation.tsx` : écrans du marché et décompte imprimable.
- `backend/Erp.Api/Controllers/BtpController.cs` : routes API de gestion et de terrain.
- `frontend/src/pages/Btp.tsx` et `btp.css` : interface du module ; `BtpExecution.tsx`, `BtpEtude.tsx`, `BtpPlanning.tsx`,
  `BtpAttachements.tsx` : délais et révision, étude et pointages, Gantt et sous-traitance, attachements et photothèque.
- `backend/Erp.Btp.Checks` : contrôles métier et intégration HTTP/PostgreSQL.

Les commandes et les scénarios de vérification sont décrits dans [BTP_TESTS.md](BTP_TESTS.md).
