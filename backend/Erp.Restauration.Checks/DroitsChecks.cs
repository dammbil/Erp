using System.Net;
using Erp.Core.Domain;

namespace Erp.Restauration.Checks;

/// <summary>Privilèges : données personnelles des employés hors module RH, pièces d'une session de caisse d'un autre caissier.</summary>
public static class DroitsChecks
{
    public static async Task Run(CheckSuite suite, LocalApi api)
    {
        await SecuriteChecks.CreerUtilisateur(api, "droits-gmao", RoleUtilisateur.Utilisateur, false,
            new ProfilDroit { Module = Modules.Gmao, Lire = true, Creer = true, Modifier = true });
        await SecuriteChecks.CreerUtilisateur(api, "droits-rh", RoleUtilisateur.Utilisateur, false,
            new ProfilDroit { Module = Modules.Rh, Lire = true });
        await SecuriteChecks.CreerUtilisateur(api, "droits-pos", RoleUtilisateur.Utilisateur, false,
            new ProfilDroit { Module = Modules.Pos, Lire = true, Creer = true, Modifier = true });
        await using (var db = api.Db())
        {
            db.Employes.Add(new Employe { Matricule = "DRT-001", Nom = "Confidentiel", Prenom = "Test", Cin = "09999999", Telephone = "20000000" });
            await db.SaveChangesAsync();
        }

        await suite.Check("Droits / sans lecture RH, la liste des employés ne montre ni CIN ni téléphone", async () =>
        {
            var gmao = await SecuriteChecks.Connecter(api, "droits-gmao", SecuriteChecks.MotDePasse);
            var r = await ApiResponse.Send(gmao.Client, HttpMethod.Get, "/rh/employes?q=DRT-001");
            CheckSuite.True(r.Ok, r.Raw);
            CheckSuite.True(r.Raw.Contains("Confidentiel"), "Employé absent de la liste réduite");
            CheckSuite.True(!r.Raw.Contains("09999999") && !r.Raw.Contains("20000000") && !r.Raw.Contains("\"cin\""), $"Données personnelles visibles : {r.Raw}");
            var parCin = await ApiResponse.Send(gmao.Client, HttpMethod.Get, "/rh/employes?q=09999999");
            CheckSuite.True(!parCin.Raw.Contains("Confidentiel"), "Recherche par CIN possible sans droit RH");

            var rh = await SecuriteChecks.Connecter(api, "droits-rh", SecuriteChecks.MotDePasse);
            var complet = await ApiResponse.Send(rh.Client, HttpMethod.Get, "/rh/employes?q=09999999");
            CheckSuite.True(complet.Raw.Contains("09999999"), "Le service RH ne voit plus le CIN");
        });

        await suite.Check("Droits / les chèques d'une session de caisse ne sont pas lisibles par un autre caissier", async () =>
        {
            int session;
            await using (var db = api.Db())
            {
                var admin = db.Utilisateurs.First(u => u.Login == LocalApi.AdminLogin).Id;
                var s = new SessionPos { Numero = "SES-DRT", UtilisateurId = admin, Utilisateur = LocalApi.AdminLogin, Statut = StatutSessionPos.Cloturee };
                db.SessionsPos.Add(s);
                await db.SaveChangesAsync();
                session = s.Id;
            }
            var pos = await SecuriteChecks.Connecter(api, "droits-pos", SecuriteChecks.MotDePasse);
            var r = await ApiResponse.Send(pos.Client, HttpMethod.Get, $"/pos/sessions/{session}/pieces");
            CheckSuite.Equal(HttpStatusCode.Forbidden, r.Status, r.Raw);
            CheckSuite.True((await ApiResponse.Send(api.Admin, HttpMethod.Get, $"/pos/sessions/{session}/pieces")).Ok, "L'administrateur doit les lire");
        });
    }
}
