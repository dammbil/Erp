# Audit technique et optimisation — branche `optimisation`

Revue du code (backend .NET 10 / EF Core / PostgreSQL, frontend React 19 / Vite) avec un regard de développeur full stack
senior : poids de l'application, performances, robustesse, puis fonctionnalités attendues par les managers.
Cette branche n'est fusionnée ni dans `main` ni dans `jordanie`.

## 1. Constat de départ

| Point | Mesure | Commentaire |
|---|---|---|
| Script de l'interface au premier chargement | **2,55 Mo** (697 Ko compressé), un seul fichier | Les 46 écrans, toutes les impressions et les deux dictionnaires de langue sont chargés à l'ouverture, même pour un utilisateur qui n'ouvre que la caisse |
| Dictionnaires de traduction | 906 Ko (en + ar) | Chargés aussi en français, où ils ne servent à rien |
| Compression HTTP | absente | Scripts et listes JSON envoyés sans compression |
| Cache navigateur | par défaut | Les fichiers à empreinte (`/assets/…`) pouvaient être revalidés à chaque visite |
| Pagination | `taille` libre | Une requête pouvait demander une page démesurée ou un numéro de page négatif |
| Index de base | 155 index, bien couverts | Manquaient : pièces par type et date, par type et statut ; règlements par date |
| Volume de code | ~38 000 lignes C#, ~20 000 lignes TypeScript | Plusieurs fichiers dépassent 800 lignes (Parametrage.tsx, Pos.tsx, ComptabiliteService.cs) |

## 2. Optimisations réalisées

### Interface (frontend)
- **Écrans chargés à la demande** (`React.lazy`) : 140 écrans et impressions ne sont téléchargés qu'à leur première ouverture.
  Le menu reste affiché pendant le chargement d'un écran.
- **Dictionnaires de langue à la demande** : rien n'est téléchargé en français ; seul le dictionnaire de la langue
  choisie l'est en anglais ou en arabe, avant le premier affichage (aucun texte non traduit qui « clignote »).
- **React et le routeur dans un fichier séparé**, qui reste en cache du navigateur d'une version de l'ERP à l'autre.

| Premier chargement (JS + CSS, non compressé) | Avant | Après |
|---|---|---|
| Interface en français | 2 640 Ko | **414 Ko** (−84 %) |
| Interface en anglais | 2 640 Ko | **796 Ko** (−70 %) |
| Fichier principal de l'application | 2 553 Ko | **88 Ko** + 261 Ko de React (en cache) |

### Serveur (backend)
- **Compression Brotli / gzip** (niveau rapide) des scripts, styles et réponses JSON : les listes de pièces, d'articles
  ou de tiers pèsent 4 à 8 fois moins sur le réseau (gain net sur les connexions ADSL / 4G des dépôts et magasins).
- **Cache** : fichiers `/assets` (noms à empreinte) gardés un an par le navigateur ; `index.html` toujours revalidé,
  pour qu'une mise à jour de l'ERP soit vue dès le rechargement.
- **Index** ajoutés : pièces (type + date, type + statut), règlements clients (date, client + date), paiements
  fournisseurs (date). Créés automatiquement au démarrage par le rattrapage du schéma.
- **Pagination bornée** : taille de page de 1 à 2 000 et page ≥ 1 sur les listes de tiers, articles, pièces,
  règlements, mouvements de stock, ordres de fabrication et pointages.

## 3. Points relevés, non modifiés (à planifier)

1. **Fichiers trop longs** : `Parametrage.tsx` (1 166 lignes), `Pos.tsx` (~1 000), `ComptabiliteService.cs` (1 075).
   Les découper par onglet ou par journal faciliterait la maintenance et les revues.
2. **Typage `any` côté interface** (≈ 640 occurrences) : définir les types des réponses de l'API (génération depuis
   le schéma OpenAPI du serveur) éviterait des erreurs comme un champ renommé non répercuté.
3. **Tests automatisés** : les contrôles métier (`Erp.Core.Checks`) couvrent bien les calculs ; il manque des tests
   d'API (création → validation → paiement) et quelques tests d'écran sur les parcours critiques (POS, paie).
4. **Traduction par observation du DOM** : efficace, mais elle traduit chaque texte affiché. Sur les très grandes
   listes (milliers de lignes), privilégier la pagination (déjà en place) et marquer `data-no-i18n` les colonnes de
   données pures (codes, montants).
5. **Requêtes en boucle** : quelques services enchaînent des appels à la base dans des boucles (sorties de stock
   ligne par ligne, écritures comptables). Les volumes actuels le supportent ; à surveiller si un ticket ou une
   facture dépasse quelques centaines de lignes.

## 4. Fonctionnalités proposées pour les managers

Classées par valeur pour la direction et par effort estimé (S : quelques jours, M : 1 à 2 semaines, L : plus).

| # | Fonctionnalité | Ce que le manager y gagne | Effort |
|---|---|---|---|
| 1 | **Tableau de bord de direction** : CA, marge, encaissements du jour/mois, comparaison N-1, top clients et articles, par dépôt | Vue d'ensemble en une page chaque matin, sans exporter vers Excel | M |
| 2 | **Prévision de trésorerie à 90 jours** : échéances clients et fournisseurs, chèques et traites en portefeuille, paie, charges récurrentes | Anticiper les tensions de trésorerie et les besoins de découvert | M |
| 3 | **Circuits d'approbation** : bon de commande au-delà d'un montant, remise au-delà du plafond, avoir, annulation de ticket | Contrôle des engagements sans bloquer les équipes ; trace de qui a validé | M |
| 4 | **Journal d'audit** des opérations sensibles (prix, remises, suppressions, réouvertures, modifications de paie) | Traçabilité en cas de litige ou de contrôle ; dissuasion des abus | S |
| 5 | **Rapports envoyés automatiquement** (PDF chaque lundi : ventes, impayés, stock bas, présence) | Information sans se connecter | S |
| 6 | **Objectifs et commissions des commerciaux** (par mois, par famille, suivi du réalisé) | Pilotage de la force de vente et calcul de la prime sans tableur | M |
| 7 | **Alertes** : client au-delà de son plafond, stock sous le minimum, marge d'une vente sous le seuil, écart de caisse | Réagir le jour même plutôt qu'à la clôture | S |
| 8 | **Prévision des ventes et réapprovisionnement** (moyennes mobiles, saisonnalité) | Moins de ruptures et de surstock | M |
| 9 | **Portail client** : factures, relevé, paiement en ligne, téléchargement des documents | Moins d'appels pour des duplicatas ; encaissement plus rapide | L |
| 10 | **Application mobile hors ligne** pour les commerciaux (prise de commande, catalogue, encaissement) | Vente terrain même sans réseau | L |
| 11 | **Multi-sociétés et consolidation** | Groupes de plusieurs sociétés pilotés dans un seul ERP | L |
| 12 | **Budget et réalisé** par département et par mois, avec écarts (s'appuie sur l'analytique existante) | Contrôle de gestion mensuel | M |

**Ordre conseillé** : 4 (journal d'audit) et 7 (alertes) d'abord — peu coûteux, très demandés lors des démonstrations ;
puis 1 (tableau de bord) et 2 (trésorerie), qui s'appuient sur des données déjà présentes ; ensuite 3 et 5.

## 5. Vérifications faites

- Compilation de l'interface (TypeScript strict) et du serveur ; contrôles métier : tous passent.
- Parcours ouverts en français et en anglais : tableau de bord, réception sans commande, point de vente, paie,
  paramétrage ; textes traduits en anglais, aucune erreur nouvelle.
- Comparaison avec `main` sur la même page : même rendu, 2 640 Ko → 414 Ko téléchargés en français.
