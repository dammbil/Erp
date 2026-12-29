namespace Erp.Restauration.Checks;

/// <summary>Bandeau de filtres des listes : chaque liste répond avec tous ses filtres (requêtes traduites par la base).</summary>
public static class FiltresChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api)
    {
        const string d = "du=2026-01-01&au=2026-12-31";
        var routes = new[]
        {
            $"/documents?type=Facture&numero=FA&tierId=1&{d}&echeanceDu=2026-01-01&echeanceAu=2026-12-31&statut=Valide&montantMin=1&montantMax=999999&depotId=1&q=x&nonSoldees=true&enRetard=true",
            $"/bons-stock?type=Livraison&numero=BL&tierId=1&{d}&statut=Valide&depotId=1&q=x&nonFactures=true",
            $"/achats/commandes?numero=BC&fournisseurId=1&{d}&statut=Valide&depotId=1&montantMin=1&montantMax=999999&q=x",
            $"/achats/receptions?numero=REC&fournisseurId=1&{d}&depotId=1&q=x&nonFacturees=true",
            $"/achats/factures?avoirs=false&numero=FF&fournisseurId=1&{d}&echeanceDu=2026-01-01&echeanceAu=2026-12-31&statut=Validee&montantMin=1&montantMax=999999&q=x&nonSoldees=true&enRetard=true",
            $"/achats/paiements?numero=PF&fournisseurId=1&{d}&modePaiementId=1&montantMin=1&montantMax=999999&q=x",
            $"/reglements?numero=RG&tierId=1&{d}&modePaiementId=1&montantMin=1&montantMax=999999&q=x",
            "/rh/employes?matricule=M&q=x&serviceId=1&fonctionId=1&statut=Actif&typeContrat=Cdd&embaucheDu=2020-01-01&embaucheAu=2026-12-31&finContratDu=2026-01-01&finContratAu=2027-12-31&sexe=Femme&tous=true&sansContrat=true",
            "/tiers?code=C&q=x&type=client&ville=Tunis&gouvernorat=Tunis&actif=true&bloque=true&soumisRetenue=true",
        };
        foreach (var r in routes)
            await suite.Check($"Filtres / {r.Split('?')[0]}", async () =>
            {
                var rep = await ApiResponse.Send(api.Admin, HttpMethod.Get, r);
                CheckSuite.True(rep.Ok, $"{(int)rep.Status} {rep.Raw}");
            });

        // Journaux : certains dépendent d'un paramétrage (caisse, compte bancaire, comptabilité, axe analytique) et peuvent répondre
        // 400 (règle métier) ou 403 (module désactivé) ; l'essentiel est qu'aucun filtre ne fasse échouer la requête (500) ni ne soit ignoré (404).
        static async Task<int> PremierId(LocalApi api, string route)
        {
            var rep = await ApiResponse.Send(api.Admin, HttpMethod.Get, route);
            if (!rep.Ok || rep.Body.ValueKind != System.Text.Json.JsonValueKind.Array || rep.Body.GetArrayLength() == 0) return 0;
            return rep.Body[0].GetProperty("id").GetInt32();
        }
        var caisseId = await PremierId(api, "/caisse");
        var compteId = await PremierId(api, "/caisse/comptes-banque");
        var journaux = new[]
        {
            $"/caisse/mouvements?caisseId={caisseId}&{d}&numero=X&type=Vente&sens=entrees&tierId=1&montantMin=1&montantMax=999999&categorieChargeId=1&q=x&utilisateur=admin&nonClotures=true",
            $"/caisse/transferts?{d}&type=CaisseVersBanque&numero=X&montantMin=1&montantMax=999999&etat=actifs&utilisateur=admin&q=x",
            $"/banque/releve?compteBanqueId={compteId}&{d}&numero=X&sens=credits&pointe=false&montantMin=1&montantMax=999999&q=x&utilisateur=admin",
            $"/stock/mouvements?{d}&article=x&familleId=1&depotId=1&sens=entrees&lot=L&utilisateur=admin&q=x",
            $"/comptabilite/ecritures?{d}&journal=VT&numero=X&compte=411&tierId=1&source=Manuelle&statut=Validee&montantMin=1&montantMax=999999&q=x",
            $"/comptabilite/grand-livre?compte=4&{d}&tierId=1&journal=VT&lettrage=non&q=x&montantMin=1&montantMax=999999&brouillard=true",
            $"/comptabilite/balance-auxiliaire?{d}&fournisseurs=false&nonSoldes=true&brouillard=true&tierId=1&q=C0&collectif=411&sens=debiteurs&soldeMin=1&soldeMax=999999",
            $"/analytique/pieces?{d}&source=Manuelle&nature=Charge&compte=6&montantMin=1&montantMax=999999&statut=Validee&q=x",
            $"/traites?echeanceDu=2026-01-01&echeanceAu=2026-12-31&{d}&numero=X&facture=FA&tierId=1&banqueId=1&statut=Emise&montantMin=1&montantMax=999999&echues=true&q=x",
        };
        foreach (var r in journaux)
            await suite.Check($"Filtres journal / {r.Split('?')[0]}", async () =>
            {
                var rep = await ApiResponse.Send(api.Admin, HttpMethod.Get, r);
                CheckSuite.True((int)rep.Status is 200 or 400 or 403, $"{(int)rep.Status} {rep.Raw}");
            });
    }
}
