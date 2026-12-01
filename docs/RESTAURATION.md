# Restauration, café et traiteur

Ce module ajoute la gestion du service et des événements à l'ERP existant. Il réutilise les articles, tiers, dépôts, nomenclatures, droits et tickets POS du projet. Il ne crée ni catalogue de stock ni moteur de paiement parallèle.

## Activer et préparer

1. Dans **Administration → Paramétrage → Modules**, activer **Restauration, café et traiteur**. Le module est désactivé par défaut après la mise à jour. L'activation actualise aussi le menu déjà ouvert.
2. Activer le **Point de vente (POS)** pour l'encaissement. Configurer ses modes de paiement, les dépôts autorisés et les sessions de caisse comme pour les ventes habituelles.
3. Affecter les profils et les dépôts aux utilisateurs dans **Utilisateurs et profils**.
4. Dans **Restauration → Plan de salle**, créer les tables : code, libellé, salle ou terrasse, nombre de places et dépôt.
5. Dans **Carte et recettes**, sélectionner les articles existants pour chaque dépôt. Renseigner la catégorie, le poste de préparation (Cuisine, Bar ou Dessert), la disponibilité et les informations sur les allergènes. Une recette peut être associée depuis les nomenclatures de Fabrication.
6. Faire une commande de contrôle, la suivre jusqu'à son ticket et vérifier les mouvements dans le dépôt concerné.

Le module peut servir à la prise de commandes et au suivi cuisine sans POS actif. L'encaissement exige le POS actif, le droit correspondant et une session ouverte. La gestion des recettes et des préparations utilise le module **Fabrication**.

## Parcours de service

| État | Usage |
|---|---|
| Brouillon | Ajouter ou retirer des lignes, ajuster les quantités et les consignes. |
| Envoyée | La commande apparaît dans l'écran cuisine. Les lignes sont figées. |
| En préparation | La préparation a commencé. |
| Prête | La commande peut être remise au client, servie ou encaissée. |
| Servie | Le service a confirmé la remise ; l'encaissement reste possible. |
| Encaissée | Un ticket POS est lié à la commande. La table est disponible. |
| Annulée | La commande est conservée avec son motif ; la table est disponible. |

Les commandes existent en trois modes : **sur place**, **à emporter** et **traiteur**. Une table ne peut avoir qu'une commande active à la fois. Cette règle est appliquée en base de données, y compris si deux utilisateurs ouvrent la même table simultanément.

Le suivi de préparation porte sur la **commande entière**. Les postes Cuisine, Bar et Dessert identifient les lignes ; ils ne possèdent pas de circuit d'état indépendant. Marquer une commande prête signifie que l'ensemble est prêt.

Après l'envoi, une correction des lignes nécessite l'annulation de la commande non encaissée et la création d'une nouvelle commande. Cette règle préserve la concordance entre le bon visible en cuisine et la commande encaissée.

## Encaisser

Depuis une commande **prête** ou **servie**, ouvrir l'encaissement. Le POS charge les lignes, le client et le dépôt de la commande. Le panier est verrouillé dans ce parcours ; les moyens de paiement et le rendu de monnaie restent ceux du POS.

La création du ticket, les paiements, les mouvements de stock et le passage à l'état encaissé appartiennent à la même transaction. Une nouvelle tentative sur une commande déjà encaissée retrouve son ticket sans en créer un second. Deux caissiers ne peuvent pas encaisser simultanément la même commande.

Les prix TTC, la TVA et la désignation sont conservés dans la commande : changer ensuite le catalogue ne modifie pas le montant à encaisser. Les totaux utilisent les calculs POS existants et leurs arrondis au millime.

Un ticket lié à une commande de restauration ne peut pas être modifié directement. Son annulation passe par le parcours d'annulation POS existant : il restitue le stock selon ses règles, annule les paiements et met aussi la commande à l'état annulé. Le ticket et la commande restent consultables pour garder l'historique.

## Café et carte

Les cafés, boissons, plats, desserts et prestations sont des articles ordinaires de l'ERP, présentés dans une carte propre à chaque dépôt. Les catégories sont libres. Une boisson peut être affectée au poste Bar et un dessert au poste Dessert.

Une indisponibilité retire un article de la prise de nouvelles commandes sans effacer les anciennes lignes. Les consignes de préparation se saisissent par ligne. Les informations de la carte sont copiées sur les lignes pour préserver ce qui a été commandé.

Après une première utilisation, le dépôt d'une table et l'identité article/dépôt d'une entrée de carte sont conservés. Pour les déplacer, créer une nouvelle table ou une nouvelle entrée. Les prix futurs, catégories et disponibilités restent modifiables. Une suppression avec historique désactive l'élément et conserve les commandes associées.

## Événements traiteur et besoins

Le parcours traiteur ajoute le client, la date et l'heure locales de l'événement, le lieu, le contact, le nombre de couverts et les consignes. Les quantités des lignes constituent les quantités réellement prévues ; changer le nombre de couverts ne multiplie pas automatiquement les lignes.

L'écran **Besoins en ingrédients** permet de préparer les événements à partir des recettes associées. Le calcul tient compte du rendement de la nomenclature et des pertes prévues :

`besoin = quantité commandée / quantité produite par la recette × quantité du composant × (1 + perte / 100)`

Exemple : une recette produit 10 portions et utilise 2 kg d'un ingrédient avec 5 % de perte. Pour 30 portions, le besoin prévisionnel est de **6,300 kg**. L'écran rapproche les besoins du stock du dépôt et fait ressortir les manquants.

Ces besoins sont **prévisionnels** : ils ne réservent ni ne consomment de stock. Les ordres de fabrication existants consomment les ingrédients et entrent les produits préparés en stock ; le POS sort ensuite les produits vendus. Un article vendu directement, comme une boisson conditionnée, peut être utilisé sans recette.

Les événements sont encaissés par le POS dans cette version. Les devis, acomptes, factures à échéance, réservations de tables, commandes en ligne, livraison et partage d'une addition ne sont pas automatisés par ce module.

## Profils et droits

Deux modules de permissions sont ajoutés : **restauration** et **restauration-cuisine**. Les profils types sont créés lors de la mise à jour ; les réglages déjà présents dans les profils ne sont pas écrasés.

| Profil type | Droits principaux |
|---|---|
| Responsable restauration | Salle, carte, commandes, annulation, cuisine et POS ; consultation du stock et des recettes. |
| Service en salle | Lecture, création et modification en restauration ; pas d'encaissement POS ni d'annulation. |
| Cuisine | Consultation des bons et passage en préparation/prêt ; pas de prix ni de paiements. |
| Caissier restauration | Consultation et suivi des commandes ; ouverture de session et encaissement POS. |

Le droit de création en restauration couvre les tables, la carte et les commandes, conformément aux permissions par module utilisées par le projet. L'administrateur peut adapter les profils. L'encaissement exige **restauration : modifier** et **pos : créer** ; l'annulation d'une commande non encaissée exige **restauration : supprimer**.

Tous les accès métier restent limités aux dépôts affectés à l'utilisateur. Les contrôles sont appliqués côté serveur ; masquer un menu ou un bouton n'est pas le contrôle d'autorisation.

## Mise à jour du projet

La modification ajoute des tables et la propriété `Parametres.RestaurationActive`. Elle suit le mécanisme `MiseAJourBase` du projet : création sur base vide ou rattrapage additif sur une base sans migrations. La séquence **RST**, préfixe **RS**, est ajoutée sans modifier les séquences existantes ; sa remise à zéro annuelle est désactivée par défaut.

Pour une installation utilisant déjà ses propres migrations EF, générer et relire une migration incluant le nouveau modèle avant le déploiement. Conserver une sauvegarde de la base et appliquer la procédure de mise à jour habituelle du projet. Désactiver le module masque les écrans et bloque les accès métier, tout en conservant ses données.

## Structure du code et contrôles

- `backend/Erp.Core/Domain/Restauration.cs` : tables, carte, commandes et lignes.
- `backend/Erp.Core/Services/RestaurationCalculs.cs` : états, totaux et besoins.
- `backend/Erp.Api/Services/RestaurationService.cs` : règles métier, dépôts, transactions et intégration POS.
- `backend/Erp.Api/Controllers/RestaurationController.cs` : API et droits.
- `frontend/src/pages/Restauration.tsx` : écrans du module.
- `frontend/src/pages/Pos.tsx` : encaissement d'une commande liée.
- `backend/Erp.Restauration.Checks` : contrôles métier et intégration sur PostgreSQL temporaire.

Le protocole de vérification et les commandes se trouvent dans [RESTAURATION_TESTS.md](RESTAURATION_TESTS.md).
