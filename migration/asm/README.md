# Migration ASM → ERP

Ce modèle reprend les données d'**ASM**, la gestion commerciale et caisse de supérette sous SQL Server (base du type `superette2026`), dans l'ERP.

**Principe :** l'ERP lit la base ASM en lecture seule et ne modifie rien dans ASM.

La reprise passe par le moteur commun aux migrations Dolibarr, Odoo et Sage, qui comporte deux parties :

| Partie | Fichier | Rôle |
|---|---|---|
| Lecture d'ASM | `backend/Erp.Api/Services/Reprise/SourceAsm.cs` | Transforme les données ASM en un modèle neutre |
| Écriture dans l'ERP | `backend/Erp.Api/Services/Reprise/MoteurReprise.cs` | Crée les éléments dans l'ERP |

La reprise peut être **relancée sans créer de doublon**. Un élément déjà présent n'est pas recréé :

- un tiers de même code ou de même matricule fiscal ;
- un article ou une famille de même code ;
- une pièce de même numéro.

## Procédure

1. Sur le serveur SQL d'ASM, créez un utilisateur SQL **en lecture seule** (rôle `db_datareader` sur la base ASM). Le serveur doit être joignable depuis l'ERP, sur le port 1433 ou par une instance nommée.
2. Exécutez `apercu_reprise_asm.sql` dans SSMS pour voir, colonne par colonne, ce qui sera repris. Vérifiez en particulier :
   - les types de facture (`FACT_Type`) ;
   - les types de pièce des bons d'entrée (`BON_ENT_TypePiece`) ;
   - les codes communs à un client et à un fournisseur ;
   - les codes-barres en double.
3. Dans l'ERP, ouvrez **Paramétrage › Migration › ASM**, saisissez le serveur, la base et l'utilisateur, puis cliquez sur **Tester la connexion**. Le test affiche les volumes et les types de pièces.
4. Faites une **première reprise du référentiel** : tiers, familles, dépôts, articles et stocks. Contrôlez le résultat.
5. Faites ensuite la **reprise des pièces** : factures clients et règlements, factures fournisseurs, puis tickets de caisse. Vous pouvez la limiter à une date de début.
6. Réglez la numérotation de l'ERP (**Paramétrage › Numérotation**) pour continuer après les derniers numéros d'ASM.

## Correspondances

| ASM | ERP | Règles |
|---|---|---|
| `client` | Tiers client | Le code est conservé. Le matricule fiscal est repris ; à défaut, le CIN (le client est alors un particulier). Sont aussi repris l'adresse, les téléphones, l'email, la personne à contacter et les observations. Un client à l'état bloqué ou inactif devient inactif. |
| `fournisseur` | Tiers fournisseur | Si le code est déjà celui d'un client, il reçoit le préfixe `F`. Le code TVA ou l'identifiant devient le matricule fiscal. Un client et un fournisseur de même matricule fiscal donnent un seul tiers. |
| *(factures sans client)* | Tiers `ASM-DIVERS` | Le nom du client ASM est repris dans les notes de la facture. |
| `station` | Dépôt | Le code et le libellé sont conservés. |
| `famille` (`FAMParent_Code`) | Famille, avec sa famille parente | Une famille qui serait sa propre parente (boucle) n'est pas rattachée. |
| `article` | Article ou prestation | Voir le détail des articles ci-dessous. |
| `StockCalculee`, ou à défaut `article.ART_QteStock` | Stock par dépôt | Un bon de correction validé par dépôt ramène le stock de l'ERP aux quantités d'ASM. |
| `facture` / `ligne_facture` (hors types fournisseur) | Facture client | Voir le détail des factures clients ci-dessous. |
| `avoir_facture` / `LigneAvoir` | Avoir client | Préfixe `AV-`. L'avoir est relié à sa facture d'origine. |
| `Reglement` / `ReglementPiece` (règlements clients) | Règlement `ASM-<code>` | Le règlement est imputé sur ses factures. Le mode est déduit du libellé : espèces, chèque, traite, carte ou virement. |
| `facture` de type fournisseur, `bon_entree` sur facture, `Avoir_Fournisseur` | Facture ou avoir fournisseur `ASM-FF-…`, `ASM-BE-…`, `ASM-AF-…` | Voir le détail des factures fournisseurs ci-dessous. |
| `Ticket` / `LigneTicket` / `ReglementCaisse` | Ticket du point de vente `ASM-<carnet>-<exercice>-<n°>` | Voir le détail des tickets de caisse ci-dessous. |

### Articles

- **Repris tels quels :** code, désignation, marque, taux de TVA, seuils mini et maxi, référence fournisseur.
- **Famille :** la sous-famille si elle existe, sinon la famille.
- **Code-barres :** celui de l'article, sinon un code-barres secondaire.
- **Prix de vente HT :** prix TTC de l'unité de base (`Unite_article`) ramené en HT. À défaut, `ART_PrixUnitaireHTVA`, ramené en HT si son type indique TTC.
- **Prix d'achat :** `ART_PrixUnitaireHT`.
- **Coût moyen :** `CRPonderer`.
- **Fournisseur principal :** `ART_Fournisseur`, sinon `article_fournisseur`.
- Un article bloqué devient **inactif** ; un service devient une **prestation**.

### Factures clients

- **Numéro :** conservé, complété de `/exercice` s'il ne le contient pas déjà, car ASM numérote par exercice.
- **Repris :** lignes, remises, TVA, timbre.
- **FODEC et droit de consommation :** comptés avec la TVA.
- **Statut :** une facture réglée devient payée ; une facture annulée reste annulée.

### Factures fournisseurs

- Les bons d'entrée déjà regroupés dans une facture fournisseur ne sont pas repris une seconde fois.
- Le montant déjà réglé est repris : bon réglé, ou règlements fournisseurs.
- Ces factures ne créent **pas de mouvement de stock**.

### Tickets de caisse

- **Repris :** date et heure, station (qui devient le dépôt), client, lignes non annulées, remises.
- **Paiements par mode :** espèces, carte, chèque, traite, bon d'achat, carte prépayée, points de fidélité, Flouci, D17, voucher. Un mode absent de l'ERP est créé.
- Il s'agit d'un **historique** : ni le stock ni la caisse ne bougent.
- La lecture se fait mois par mois.

## Non repris

- Devis, commandes clients et fournisseurs.
- Bons de livraison, de transfert et de retour.
- Inventaires.
- Chèques et traites en portefeuille.
- Fidélité, cartes prépayées et promotions.
- Comptabilité et utilisateurs.

Une ligne dont l'article n'existe plus est rattachée à l'article inactif `ASM-DIVERS`.

## Hypothèses à vérifier sur vos données

Le script SQL fourni ne contient que le schéma, pas les données. Les points suivants sont des déductions à confirmer avec `apercu_reprise_asm.sql` avant la reprise définitive :

- **Factures fournisseurs.** Le type de facture qui les désigne contient « four », « frs » ou « achat ». Un bon d'entrée est sur facture si son type de pièce contient « fact ».
- **Prix de vente.** Le prix de vente affiché en caisse est le TTC de l'unité de base dans `Unite_article`.
- **Stocks.** `StockCalculee.QteStkCal` est le stock courant par station.
- **Règlements.** `ReglementPiece.REGP_NumPiece` porte le numéro de la facture réglée. Un règlement de fournisseur se reconnaît à `Reglement.REG_Fournisseur`, renseigné.
