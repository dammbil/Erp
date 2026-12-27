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
    }
}
