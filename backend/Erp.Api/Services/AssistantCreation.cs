using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;
using static Erp.Core.Services.Traduction;

namespace Erp.Api.Services;

/// <summary>
/// Assistant : fiche client / fournisseur / prospect préparée depuis une phrase. La fiche est montrée à l'utilisateur, qui la crée
/// d'un clic (ou en répondant « créer ») ; les contrôles habituels de la création (matricule fiscal, doublons, code) s'appliquent.
/// </summary>
public class AssistantCreation(ErpDbContext db, TierService tiers)
{
    public async Task<(Tier Tier, List<string> Avertissements, List<object> Doublons)> Preparer(DemandeTiers d)
    {
        var avert = new List<string>();
        var pays = await db.Societes.AsNoTracking().Select(s => s.Pays).FirstOrDefaultAsync();
        var t = new Tier
        {
            EstClient = d.Client || (!d.Fournisseur && !d.Prospect), EstFournisseur = d.Fournisseur, EstProspect = d.Prospect && !d.Client,
            RaisonSociale = d.Nom ?? "", Mobile = d.Mobile, Telephone = d.Telephone, Email = d.Email, Adresse = d.Adresse, Ville = d.Ville,
            Actif = d.Actif, Pays = string.IsNullOrWhiteSpace(pays) ? "TN" : pays!,
        };
        if (d.MatriculeFiscal != null) { t.TypeIdentifiant = TypeIdentifiant.MatriculeFiscal; t.MatriculeFiscal = d.MatriculeFiscal; }
        else if (d.Cin != null) { t.TypeIdentifiant = TypeIdentifiant.Cin; t.Identifiant = d.Cin; }
        if (d.MatriculeFiscal != null && !Validateurs.MatriculeFiscalValide(d.MatriculeFiscal))
            avert.Add(F($"Le matricule fiscal {d.MatriculeFiscal} ne semble pas valide : vérifiez-le."));
        if (d.FormeJuridique != null)
        {
            var formes = await db.FormesJuridiques.AsNoTracking().Where(f => f.Actif).ToListAsync();
            var f = formes.FirstOrDefault(x => string.Equals(x.Code, d.FormeJuridique, StringComparison.OrdinalIgnoreCase))
                    ?? formes.FirstOrDefault(x => x.Libelle.StartsWith(d.FormeJuridique, StringComparison.OrdinalIgnoreCase)
                        || x.Libelle.Contains($"({d.FormeJuridique})", StringComparison.OrdinalIgnoreCase));
            if (f != null) t.FormeJuridiqueId = f.Id;
            else avert.Add(F($"Forme juridique {d.FormeJuridique} absente du paramétrage : à choisir dans la fiche."));
        }
        if (d.RetenuePct is { } pct)
        {
            var taux = await db.TauxRetenue.AsNoTracking().Where(x => x.Taux == pct).OrderBy(x => x.Id).FirstOrDefaultAsync();
            if (taux != null)
            {
                t.SoumisRetenue = true;
                if (t.EstFournisseur) t.TauxRetenueAchatId = taux.Id;
                if (t.EstClient || t.EstProspect) t.TauxRetenueId = taux.Id;
            }
            else avert.Add(F($"Aucun taux de retenue à {pct} % dans le paramétrage : à ajouter (Paramétrage › Fiscalité) ou à choisir dans la fiche."));
        }
        if (d.Contact != null)
            t.Contacts.Add(new Contact { Nom = d.Contact, Telephone = d.Mobile ?? d.Telephone, Email = d.Email, Principal = true });
        if (string.IsNullOrWhiteSpace(t.RaisonSociale)) avert.Add(T("Nom ou raison sociale introuvable dans la demande : précisez-le (ex. « crée le client Société X »)."));
        var doublons = (await tiers.Doublons(t)).Select(x => (object)new { x.Id, x.Code, Nom = x.NomComplet, x.EstClient, x.EstFournisseur }).ToList();
        if (doublons.Count == 0 && t.RaisonSociale.Length > 0)
        {
            var nom = t.RaisonSociale.ToLower();
            doublons = await db.Tiers.AsNoTracking().Where(x => x.RaisonSociale.ToLower() == nom)
                .Select(x => (object)new { x.Id, x.Code, Nom = x.RaisonSociale, x.EstClient, x.EstFournisseur }).ToListAsync();
        }
        return (t, avert, doublons);
    }

    /// <summary>Lignes de la fiche préparée, pour l'affichage dans la conversation.</summary>
    public async Task<List<string[]>> Resume(Tier t)
    {
        var l = new List<string[]>
        {
            new[] { T("Rôle"), string.Join(", ", new[] { t.EstClient ? T("Client") : null, t.EstFournisseur ? T("Fournisseur") : null, t.EstProspect ? T("Prospect") : null }.Where(x => x != null)) },
            new[] { T("Raison sociale"), t.RaisonSociale },
        };
        void A(string k, string? v) { if (!string.IsNullOrWhiteSpace(v)) l.Add([T(k), v!]); }
        if (t.FormeJuridiqueId != null) A("Forme juridique", await db.FormesJuridiques.Where(f => f.Id == t.FormeJuridiqueId).Select(f => f.Libelle).FirstOrDefaultAsync());
        A("Matricule fiscal", t.MatriculeFiscal);
        A("CIN", t.TypeIdentifiant == TypeIdentifiant.Cin ? t.Identifiant : null);
        A("Contact", t.Contacts.FirstOrDefault()?.Nom);
        A("Mobile", t.Mobile);
        A("Téléphone", t.Telephone);
        A("Email", t.Email);
        A("Adresse", t.Adresse);
        A("Ville", t.Ville);
        var rs = t.TauxRetenueId ?? t.TauxRetenueAchatId;
        if (rs != null) A("Retenue à la source", await db.TauxRetenue.Where(x => x.Id == rs).Select(x => x.Libelle).FirstOrDefaultAsync());
        l.Add([T("Statut"), t.Actif ? T("Actif") : T("Inactif")]);
        return l;
    }

    public Task<Tier> Creer(Tier t) => tiers.Creer(t);
}
