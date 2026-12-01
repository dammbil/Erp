# Contrat API — analytique V1 (stable)

Préfixe `/api/analytique`. JSON camelCase. Dates `YYYY-MM-DD`, enums chaînes. Montants TND signés à trois décimales maximum. Tous les changements renvoient `{ id, version }` (suppression `{ id }`). Erreurs 400 métier, 403 accès, 409 concurrence/doublon. Toutes les mutations de configuration exigent `gestionGlobale = true` et le droit approprié `analytique-parametrage`. Journal/budgets : module `analytique`; validation Modifier, extourne et suppression brouillon Supprimer. Pas de suppression des référentiels : désactiver.

## Enums

- `NatureAnalytique`: `Charge`, `Produit` (dérivée du compte, classe6 ou7).
- `StatutPieceAnalytique`: `Brouillon`, `Validee`.
- `TypeSourceAnalytique`: `Manuelle`, `FactureVente`, `FactureAchat`, `ConsommationBtp`.
- `StatutPeriodeAnalytique`: `Ouverte`, `Cloturee`.

## Contexte

`GET /contexte` : lecture autorisée avec un des deux modules.

```
{
 gestionGlobale: boolean,
 devise: "TND",
 depots: [{id,code,libelle,actif}],
 axes: [{id,code,libelle,actif,version}],
 centres: [{id,axeId,depotId,chantierId,code,libelle,actif,version}],
 comptes: [{id,code,libelle,nature,actif,version}],
 cles: [{id,axeId,depotId,code,libelle,actif,version,repartition:[{centreId,pourcentage}]}],
 periodes: [{id,code,libelle,debut,fin,statut,version,clotureeLe,clotureePar}],
 chantiers: [{id,numero,libelle,depotId}],
 sources: ["FactureVente", "FactureAchat", "ConsommationBtp"] // uniquement droits source disponibles
}
```

Centres/clés/dépôts/chantiers filtrés par dépôts autorisés. Chantiers uniquement si droit BTP lecture. Les écritures ne peuvent utiliser qu'un axe et des centres de leur dépôt. Les pièces validées conservent leurs codes/libellés historiques même après renommage.

## Configuration

POST collection / PUT collection/{id}; version dans PUT :

- `/axes` : `{code,libelle,actif,version}`
- `/centres` : `{axeId,depotId,chantierId:null,code,libelle,actif,version}`
- `/comptes` : `{code,libelle,nature:"Charge"|"Produit",actif,version}`. Code numérique classe6/7 cohérente.
- `/cles` : `{axeId,depotId,code,libelle,actif,repartition:[{centreId,pourcentage}],version}`. Somme100, centres distincts, actifs, même axe/dépôt.
- `/periodes` : `{code,libelle,debut,fin,version}`. Sans chevauchement, 1900–2199, bornes modifiables seulement sans pièce/budget.
- `POST /periodes/{id}/cloturer` : `{version}`. Aucun brouillon restant; irréversible dans cette V1.

## Journal

`GET /pieces?axeId=&periodeId=&depotId=&statut=&q=` : `{items:[PieceListe],total,tronque}`. 500 plus récentes, totaux/rapports calculés sans cette limite.

```
PieceListe = {id,numero,date,dateOperation,periodeId,axeId,depotId,compteId,
 axeCode,axeLibelle,compteCode,compteLibelle,nature,libelle,reference,
 montant,statut,typeSource,sourceId,sourceNumero,extourneDeId,extourneeParId,
 version,creeLe,creePar,valideeLe,valideePar}
```

`GET /pieces/{id}` : PieceListe + `{notes,motifExtourne,sourceUrl,repartition:[{id,centreId,centreCode,centreLibelle,pourcentage,montant}]}`. `sourceUrl` nul si droits natifs retirés; aucune requête frontend vers la source pour compléter les montants.

`POST /pieces` et `PUT /pieces/{id}` :

```
{date,dateOperation:null,periodeId,axeId,depotId,compteId,libelle,montant,reference:null,notes:null,
 cleId:null,repartition:[{centreId,pourcentage}],version:0}
```

`cleId` remplace le contenu de `repartition` par les lignes de la clé côté serveur. Pour une source importée, PUT conserve date/montant/nature/type/source et refuse de les changer; axe et dépôt immuables. Le compte peut changer vers la même nature; ventilation/libellé/notes restent modifiables au brouillon. Pas de montant zéro. Manuel positif ou négatif; négatif utile aux ajustements tracés (référence obligatoire pour manuel).

- `POST /pieces/{id}/valider`: `{version}`. Contrôle période/source/compte/centres; numérotation analytique.
- `DELETE /pieces/{id}?version=...`: brouillon seulement.
- `POST /pieces/{id}/extourner`: `{version,periodeId,date,motif}`. Renvoie `{id,version}` de la nouvelle extourne. Somme exacte originale+extourne=0; l'original reste validé; une extourne ne s'extourne pas. Réservation source libérée, permettant une réimportation après extourne.

## Sources et import

`GET /sources?type=FactureVente&axeId=...&depotId=...&q=...` : `{items:[{id,type,numero,date,libelle,montant,nature,depotId,chantierId,importe,pieceId}],total,tronque}` (200 récentes).

`POST /importer` :

```
{typeSource,sourceId,axeId,depotId,compteId,periodeId,
 libelle:null,notes:null,cleId:null,repartition:[{centreId,pourcentage}]}
```

Date, montant HT après remise et signe avoir sont imposés par la source serveur. `depotId` toujours explicite; si source avec dépôt prouvable il doit correspondre; sinon import uniquement tous dépôts. Factures fournisseurs entièrement hors stock seulement. Consommations BTP validées uniquement. Pas de POS, dépenses BTP, commandes, devis, règlements. Une réservation active par source/axe, brouillon inclus.

`dateOperation` conserve la date source. Normalement `date = dateOperation` dans la période choisie. Si la période de la source est clôturée, seule la première période ouverte suivante est admissible et `date` devient son premier jour (imputation tardive), sans altérer `dateOperation`. Les autres cas hors période sont refusés. Manuel : `dateOperation` facultative, par défaut `date`, ne peut être postérieure à `date`.

Longueurs : code 30 (compte 12 chiffres), libellé 200, référence 200, notes 4000, motif 1000. Les dimensions axe/dépôt/chantier d'un centre deviennent immuables dès utilisation dans une clé, pièce ou budget.

## Budgets

`GET /budgets?axeId=&periodeId=&depotId=` : tableau `[{id,periodeId,centreId,axeId,depotId,nature,montant,version,centreCode,centreLibelle}]`.

- `POST /budgets` / `PUT /budgets/{id}` : `{periodeId,centreId,nature,montant,version}`. Unique période/centre/nature, >=0, période ouverte. Les dimensions sont immuables sur PUT.
- `DELETE /budgets/{id}?version=...`: période ouverte, droit Supprimer.

## Tableau de bord, rapport et CSV

`GET /rapport?axeId=...&periodeId=...&depotId=...` : axe et période **obligatoires**, dépôt optionnel. Écritures validées seulement, extournes incluses, aucun double cumul entre axes.

```
{
 axe:{id,code,libelle},periode:{id,code,libelle,debut,fin,statut},
 synthese:{charges,produits,resultat,budgetCharges,budgetProduits,budgetResultat,
 ecartCharges,ecartProduits,ecartResultat},
 centres:[{centreId,centreCode,centreLibelle,depotId,charges,produits,resultat,
 budgetCharges,budgetProduits,budgetResultat,ecartCharges,ecartProduits,ecartResultat}],
 comptes:[{compteCode,compteLibelle,nature,montant}],
 nbBrouillons,nbPiecesValidees
}
```

`ecartCharges = budgetCharges - charges`; `ecartProduits = produits - budgetProduits`; `ecartResultat = resultat - budgetResultat`. Positif = favorable. `GET /tableau-de-bord` mêmes filtres et même DTO (alias utile UI). `GET /rapport.csv` mêmes paramètres, CSV UTF8 BOM avec séparateur `;`, protection cellules formule et toutes lignes centre (pas de limite500). Lien export direct authenticated fetch/blob selon `api.ts` existant.

## Annulation native et contrat de hook root

`DbSet<PieceAnalytique> PiecesAnalytiques`, champs `TypeSource`, `SourceId` nullable, `Statut`, `ExtourneeParId` nullable, `ExtourneDeId` nullable. Une source est bloquante quand TypeSource/SourceId correspondent, Statut == Validee, ExtourneeParId == null et ExtourneDeId == null. Sources enum `FactureAchat` et `ConsommationBtp`. Source réservée par `CleSource` string unique nullable (`type:sourceId:axeId`), libérée par extourne. Validation analytique verrouille factureachat ligne `FacturesAchat FOR UPDATE`, consommation BTP verrouille d'abord Chantier puis Consommation. Hook fournisseur doit verrouiller factureavantlecture+mutation; hook consommation déjà protège chantier. Ne dépend pas du flag activation : une trace validée reste protégée même module désactivé.
