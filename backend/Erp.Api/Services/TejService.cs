using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record GenerationTej(int Annee, int Mois, int ActeDepot = 0, List<int>? CertificatIds = null);
public record MajDepotTej(StatutDepotTej Statut, string? Message);

/// <summary>Dépôt des certificats de retenue à la source sur la plateforme TEJ (activable dans le paramétrage).</summary>
public class TejService(ErpDbContext db, AccesDepots acces, IConfiguration config)
{
    async Task<Parametres> ModuleActif()
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.TejActif) throw new ErreurMetier("Le module TEJ est désactivé (Paramétrage › Paramètres généraux).");
        return p;
    }

    public async Task<(DepotTej Depot, List<string> AlertesXsd)> Generer(GenerationTej g)
    {
        var p = await ModuleActif();
        var soc = await db.Societes.AsNoTracking().FirstAsync();
        var du = new DateOnly(g.Annee, g.Mois, 1);
        var au = du.AddMonths(1).AddDays(-1);
        var q = db.CertificatsRetenue.Include(c => c.Lignes).Include(c => c.Fournisseur).ThenInclude(f => f!.FormeJuridique)
            .Where(c => !c.Annule && c.Date >= du && c.Date <= au);
        q = g.CertificatIds is { Count: > 0 }
            ? q.Where(c => g.CertificatIds.Contains(c.Id))
            : q.Where(c => c.TejStatut == StatutTej.NonDeclare || c.TejStatut == StatutTej.Rejete);
        var certs = await q.OrderBy(c => c.Numero).ToListAsync();
        if (certs.Count == 0) throw new ErreurMetier("Aucun certificat à déclarer pour cette période.");
        var paiements = await db.PaiementsFournisseur.AsNoTracking().Where(x => certs.Select(c => c.PaiementId).Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Date);
        var lot = certs.Select(c => new TejBuilder.CertificatTej(c, c.Fournisseur?.TypeIdentifiant ?? TypeIdentifiant.MatriculeFiscal,
            c.Fournisseur?.FormeJuridique?.TypePersonne != TypePersonne.Physique,
            paiements.TryGetValue(c.PaiementId, out var d) ? d : c.Date)).ToList();
        var erreurs = TejBuilder.Controler(soc, lot);
        if (erreurs.Count > 0) throw new ErreurMetier("Dépôt TEJ impossible :\n" + string.Join("\n", erreurs.Take(30)));

        var xml = TejBuilder.Generer(soc, p, g.Annee, g.Mois, g.ActeDepot, lot);
        var texte = TeifBuilder.VersTexte(xml);
        var alertes = new List<string>();
        var xsd = config["TEJ_XSD_PATH"];
        if (!string.IsNullOrWhiteSpace(xsd) && File.Exists(xsd)) alertes = TeifBuilder.Valider(texte, xsd);
        else alertes.Add("XSD officiel TEJ non installé (dossier teif/) : structure non contrôlée.");

        var depot = new DepotTej
        {
            Annee = g.Annee, Mois = g.Mois, ActeDepot = g.ActeDepot, Xml = texte, NbCertificats = certs.Count,
            TotalRetenue = certs.Sum(c => c.MontantRetenue), CreePar = acces.Login, Message = alertes.Count > 0 ? string.Join("\n", alertes.Take(30)) : null
        };
        db.DepotsTej.Add(depot);
        await db.SaveChangesAsync();
        foreach (var c in certs) { c.TejStatut = StatutTej.Exporte; c.TejDepotId = depot.Id; c.TejMessage = null; }
        await db.SaveChangesAsync();
        return (depot, alertes);
    }

    public async Task<DepotTej> MajStatut(int id, MajDepotTej m)
    {
        await ModuleActif();
        var d = await db.DepotsTej.FindAsync(id) ?? throw new ErreurMetier("Dépôt introuvable.");
        d.Statut = m.Statut;
        d.Message = m.Message ?? d.Message;
        var certs = await db.CertificatsRetenue.Where(c => c.TejDepotId == id).ToListAsync();
        foreach (var c in certs)
        {
            c.TejStatut = m.Statut switch { StatutDepotTej.Accepte => StatutTej.Accepte, StatutDepotTej.Rejete => StatutTej.Rejete, _ => StatutTej.Exporte };
            if (m.Statut == StatutDepotTej.Rejete) c.TejMessage = m.Message;
        }
        await db.SaveChangesAsync();
        return d;
    }
}
