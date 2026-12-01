# Comptabilité analytique — Tunisie

Ce module mesure les charges, les produits et le résultat par activité, service ou chantier. Il s'appuie sur les pièces réelles de l'ERP, ses dépôts et ses droits. Les axes et centres sont des choix de gestion de l'entreprise ; les comptes de charges et de produits se réfèrent à la nomenclature tunisienne.

Le résultat présenté est un **résultat analytique sur le périmètre imputé**. Son exhaustivité dépend des pièces importées et des ajustements saisis. Il ne constitue pas à lui seul le résultat comptable annuel, un grand livre légal, une déclaration fiscale ni une certification de conformité.

## Activer et préparer

1. Ouvrir **Administration → Paramétrage → Modules → Comptabilité analytique**, puis activer le module. Il est désactivé par défaut après installation ou mise à jour.
2. Affecter un profil **Responsable analytique**, **Comptable analytique** ou **Consultation analytique**, avec les dépôts nécessaires. Les profils existants personnalisés sont conservés.
3. Dans **Axes, centres et périodes**, créer au moins un axe. Exemples : `ACT` pour les activités, `SER` pour les services, `CHT` pour les chantiers.
4. Créer les centres de cet axe. Chaque centre appartient à un dépôt réel. Un centre de chantier peut pointer vers un chantier de ce même dépôt.
5. Vérifier les comptes proposés et les adapter au plan de l'entreprise. Les charges utilisent la classe 6 ; les produits utilisent la classe 7. La nature doit correspondre au numéro du compte.
6. Créer les périodes sans chevauchement, de préférence mensuelles pour organiser les contrôles. Une période doit exister avant la saisie d'une pièce ou d'un budget.
7. Préparer les clés de ventilation et les budgets, puis saisir ou importer les opérations dans le journal.

La configuration est commune à l'entreprise : ses mutations et les clôtures exigent le droit de paramétrage analytique et un accès **tous dépôts**. Un comptable limité à un dépôt utilise les référentiels disponibles et travaille sur son propre périmètre.

## Axes, centres et comptes

Une pièce porte **un seul axe**, un dépôt et un compte. Ses lignes ventilent la totalité du montant entre les centres de cet axe et de ce dépôt.

La même source peut être analysée dans plusieurs axes, par exemple « activités » et « services ». Ce sont plusieurs vues d'une même opération. Tous les états exigent donc la sélection d'un axe ; le logiciel n'additionne pas des axes entre eux.

Cette version ne ventile pas automatiquement une même pièce entre plusieurs dépôts. Un frais commun sans dépôt d'origine doit recevoir une affectation documentée ; son import entier vise un dépôt explicite. Une répartition de gestion entre établissements nécessite des pièces manuelles justifiées et un rapprochement de leur total avec le justificatif commun.

Les comptes proposés sont une sélection de la nomenclature NC 01, à adapter au plan documenté de l'entreprise. La vérification du premier chiffre garantit la cohérence charge/produit, pas la pertinence économique de chaque sous-compte personnalisé. Le numéro du compte ne détermine pas à lui seul si un coût est incorporable dans la valeur d'un stock.

Les référentiels se désactivent plutôt que de se supprimer. Les pièces validées conservent les codes et libellés historiques nécessaires pour relire l'imputation après un renommage. La modification d'un référentiel ne réécrit pas une ventilation validée.

## Ventilation exacte au millime

La devise du module est le **dinar tunisien (TND)**. Il conserve les montants sources de l'ERP à leur précision de trois décimales. Une saisie plus précise est refusée ; elle n'est pas arrondie silencieusement.

Les centres doivent être distincts et leurs pourcentages strictement positifs, avec une somme égale exactement à **100 %**. Une clé réutilisable fournit ces lignes ; la pièce conserve sa propre ventilation. Modifier la clé ensuite ne modifie pas les pièces déjà enregistrées.

Le calcul s'effectue en décimal. Les fractions de millime sont distribuées selon une règle déterministe de plus forts restes. La somme des montants ventilés reste exactement égale au montant de la pièce, y compris pour les montants négatifs. Il s'agit d'une règle de répartition de gestion, et non d'un droit à arrondir le montant comptable source.

Exemple : une charge de **100,001 TND**, répartie à 50 % / 30 % / 20 %, produit **50,001 + 30,000 + 20,000 = 100,001 TND**. Son extourne reprend exactement les trois valeurs opposées.

## Journal et cycle d'une pièce

Une pièce manuelle renseigne la date, la période, l'axe, le dépôt, le compte, le libellé, une référence justificative et le montant signé. Les notes documentent le motif et la méthode d'imputation. Les pièces justificatives originales doivent être conservées selon l'organisation documentaire de l'entreprise ; une référence textuelle ne remplace pas leur archivage.

| Étape | Effet |
|---|---|
| Brouillon | Modifiable, exclu des états de réalisé. Une source importée est réservée pour cet axe dès le brouillon. |
| Validation | Contrôle de la période, des centres, du compte, des droits et de la source ; attribution du numéro ; ventilation figée. |
| Extourne | Création d'une nouvelle pièce validée, liée à l'original et portant les montants exactement opposés ; motif obligatoire. |
| Clôture | Gel de la période, après résolution de tous ses brouillons. |

Une pièce validée ne se modifie et ne se supprime pas. Pour corriger son imputation, l'extourner dans une période ouverte, puis créer ou importer la pièce correcte. Une extourne possède un lien unique vers l'original ; elle ne peut pas être extournée à son tour.

La date de l'opération est conservée séparément de la date d'imputation. Pour une source reçue tardivement dont la période d'origine est déjà clôturée, l'import utilise le premier jour de la première période ouverte suivante et garde la date d'origine visible dans le détail. Une période arbitraire ne peut pas être choisie pour contourner ce contrôle.

**Les états conservent l'original et l'extourne.** S'ils sont dans la même période, leur somme est nulle. Dans deux périodes différentes, l'original reste dans sa période et la correction apparaît dans la période choisie. La période historique n'est pas réécrite.

Les modifications portent une version. Une tentative fondée sur une ancienne version reçoit un conflit : actualiser avant de recommencer. Les transactions et verrous de période/source protègent aussi les imports simultanés, la validation, l'extourne et la clôture.

## Import des sources de l'ERP

L'import crée un **brouillon analytique**. Le montant et la nature sont déterminés par le serveur à partir de la pièce d'origine ; l'utilisateur choisit le compte adapté et la ventilation.

| Source | Montant et conditions |
|---|---|
| Facture client | Total HT après remise globale ; facture validée, partiellement réglée ou réglée. |
| Avoir client | Même base HT, avec un signe négatif dans les produits. |
| Facture fournisseur | Total HT après remise globale, uniquement si la facture est entièrement composée de lignes hors stock. |
| Avoir fournisseur | Même règle d'éligibilité, avec un signe négatif dans les charges. |
| Consommation BTP | Coût total HT figé lors de la sortie réelle de matériaux, uniquement après validation. |

L'import exige le droit de lecture du module d'origine en plus du droit analytique. Lorsque le dépôt est déterminable, il doit correspondre au dépôt de la pièce analytique. Pour une source sans dépôt prouvable, seul un utilisateur **tous dépôts** peut choisir explicitement un dépôt cible. Une affectation libre ne permet pas à un utilisateur limité de consulter les factures d'un autre périmètre.

Les connecteurs reprennent le HT disponible dans l'ERP. Ils n'ajoutent pas automatiquement la TVA non récupérable, les droits ou d'autres retraitements de coût. Lorsque ces montants doivent entrer dans l'analyse, saisir les ajustements justifiés correspondants et rapprocher le coût total avec la comptabilité. Le choix de ces ajustements dépend du régime et de la destination de l'opération.

Une source ne possède qu'une réservation active par axe. Deux tentatives simultanées ne créent pas deux imputations. La suppression de son brouillon ou l'extourne de sa pièce validée libère cette réservation et autorise une nouvelle imputation tracée.

Une facture fournisseur ou une consommation BTP ne peut pas être annulée tant qu'au moins une de ses pièces analytiques validées reste sans extourne, **tous axes confondus**. Extourner d'abord ces pièces, puis annuler la source. Cette protection reste active même si l'option du module est ensuite désactivée. Si une source réservée en brouillon est annulée, la validation analytique de ce brouillon est refusée.

### Prévenir le double comptage

- Les achats stockés et les factures mixtes ne sont pas importés automatiquement. Compter leur achat puis leur consommation sur chantier créerait un doublon de charges. Un futur import ligne par ligne devra aussi répartir exactement la remise globale.
- Les devis, commandes et paiements ne sont pas des coûts ou produits réalisés supplémentaires : ils sont exclus des imports.
- Les liens de pièces BTP restent documentaires. Ils ne génèrent pas de nouvelle charge.
- Les dépenses libres BTP ne sont pas importées automatiquement : leur modèle ne permet pas de prouver qu'une facture fournisseur n'enregistre pas déjà la même charge. Choisir la facture d'origine lorsqu'elle existe ; sinon saisir une pièce manuelle justifiée, une seule fois.
- Les tickets POS/restauration, la paie, les amortissements et les mouvements généraux de fabrication ne disposent pas d'un connecteur automatique dans cette version. Les écritures de gestion correspondantes se saisissent avec justificatif et rapprochement, ou via une facture éligible déjà enregistrée.

Ces contrôles préviennent les doublons techniques et plusieurs doublons économiques identifiables. Ils ne peuvent pas reconnaître automatiquement deux références manuelles décrivant la même dépense.

## Budgets et états

Le budget se définit par **période, centre et nature** (charge ou produit), avec un montant positif ou nul. Une seule ligne existe pour cette combinaison. Les budgets sont modifiables dans les périodes ouvertes, selon les droits et dépôts de l'utilisateur.

Le tableau de bord et les résultats par centre sélectionnent un axe et une période, avec un filtre de dépôt facultatif. Les données restent limitées aux dépôts autorisés, même sans filtre explicite. Le réalisé repose uniquement sur les pièces validées, extournes incluses.

| Indicateur | Calcul |
|---|---|
| Charges | Somme signée des allocations de nature Charge. |
| Produits | Somme signée des allocations de nature Produit. |
| Résultat analytique | Produits − charges. |
| Résultat budgété | Budget produits − budget charges. |
| Écart charges | Budget charges − charges réelles. |
| Écart produits | Produits réels − budget produits. |
| Écart résultat | Résultat réel − résultat budgété. |

Un écart positif est favorable selon cette convention. Les avoirs diminuent la nature d'origine ; ils ne deviennent pas une opération de l'autre nature.

Le CSV reprend les résultats autorisés par centre, en UTF-8, séparés par des points-virgules, avec trois décimales. Les textes pouvant être interprétés comme une formule sont neutralisés. Les états et exports calculent tout le périmètre sélectionné ; la limite d'affichage de la liste du journal ne limite pas les totaux.

## Droits et confidentialité

| Droit | Usage |
|---|---|
| `analytique : lire` | Journal, détails, budgets, résultats et export de son périmètre. |
| `analytique : creer` | Nouvelles pièces/imports et budgets. |
| `analytique : modifier` | Modification des brouillons/budgets et validation. |
| `analytique : supprimer` | Suppression des brouillons/budgets ouverts et extourne. |
| `analytique-parametrage` | Consultation et gestion des axes, centres, comptes, clés et périodes selon l'action autorisée. |

Une pièce analytique déjà comptabilisée reste consultable avec les droits analytiques de son dépôt. L'accès à sa pièce native dépend également du droit de lecture du module source. Retirer ce droit masque le lien natif sans effacer l'historique analytique.

La protection décrite ici concerne les routes et écrans de ce module. Les autorisations des autres modules de l'ERP restent indépendantes ; un profil analytique ne constitue pas un audit global de confidentialité du logiciel.

## Références tunisiennes et portée

Références consultées le **1er décembre 2026** :

| Texte institutionnel | Référence utilisée | Traduction dans le module |
|---|---|---|
| [NC 01 — OECT](https://oect.org.tn/wp-content/uploads/2023/01/NC_01.pdf) | Deuxième partie, §§ 51–63 ; troisième partie, nomenclature classes 6 et 7, pp. 43–49. | Origine et références des pièces, validation définitive, clôture, TND, conservation exacte du montant source, comptes de charges et produits. |
| [Loi n° 96-112 — Conseil du Marché Financier](https://www.cmf.tn/sites/default/files/pdfs/reglementation/textes-reference/loi_96-112_301296_fr.pdf) | Articles 2, 11–15, 23 et 25. | Documentation du traitement et liens justificatifs. La conservation légale d'au moins dix ans exige aussi sauvegardes et archivage organisés par l'entreprise. |
| [NC 04 — OECT](https://oect.org.tn/wp-content/uploads/2023/01/NC_04.pdf) | §§ 4, 12–23. | Distinction entre analyse de gestion et coût incorporable aux stocks ; aucun recalcul automatique de valorisation dans ce module. |
| [Conseil national de la comptabilité — Ministère des Finances](https://www.finances.gov.tn/fr/conseil-national-de-la-comptabilite-cnc) | Présentation du système comptable et des normes. | Cadre de référence et distinction des normes générales, techniques et sectorielles. |

**NC 04** encadre les coûts d'acquisition/production, notamment la capacité normale et les frais exclus. Un coût utile au pilotage n'est donc pas automatiquement incorporable dans un stock. La norme exclut de son champ les travaux en cours liés aux contrats de construction ; leur traitement relève des dispositions propres aux contrats, dont NC 09. La ventilation analytique ne remplace pas ces règles.

La sélection des centres, le contrôle des pourcentages à 100 %, le budget par nature et la réservation source/axe sont des **choix de gestion et de contrôle du logiciel**. Ils ne sont pas présentés comme une « classe 9 obligatoire » ni comme une nomenclature analytique imposée à toutes les entreprises.

## Installation et conservation

Le rattrapage de schéma de l'ERP crée les tables analytiques, leurs contraintes et l'option d'activation. La mise à niveau conserve les données commerciales, restauration et BTP. Les comptes types et profils sont ajoutés sans remplacer les personnalisations existantes.

Avant installation sur une base utilisée, effectuer une sauvegarde PostgreSQL et des pièces jointes, puis vérifier la restauration sur une copie. Après installation, contrôler les profils, les périodes et un premier rapprochement de montants avant la généralisation des imports.

La validation rend les données immuables par les opérations métier de l'application. Elle n'est pas un mécanisme d'archivage probant autonome contre les modifications d'un administrateur de base. Les sauvegardes, contrôles d'accès administrateur, durées de conservation et rapprochements avec la comptabilité générale restent nécessaires dans l'organisation de l'entreprise.

Voir [les contrôles du module](ANALYTIQUE_TESTS.md) pour les commandes reproductibles et le périmètre vérifié, le [contrat API](ANALYTIQUE_API.md) pour les intégrations et le [guide Git/installation](INSTALLATION_ANALYTIQUE.md) pour appliquer cette livraison.
