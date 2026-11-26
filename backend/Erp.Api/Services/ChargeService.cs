using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record LigneModeleSaisie(string Designation, decimal Quantite, decimal PrixUnitaireHt, int? TauxTvaId, int? CategorieChargeId);
public record ModeleChargeSaisie(string Libelle, int FournisseurId, PeriodiciteCharge Periodicite, DateOnly ProchaineDate, DateOnly? DateFin,
    int? DelaiPaiementJours, int? ModePaiementId, bool AppliquerTimbre, bool MontantVariable, bool Actif, string? Notes, List<LigneModeleSaisie> Lignes);

/// <summary>Charges récurrentes : génération des brouillons de factures fournisseurs à échéance.</summary>
public class ChargeService(ErpDbContext db, FactureAchatService factures)
{
    public async Task<ModeleCharge> Enregistrer(int id, ModeleChargeSaisie s)
    {
        var fr = await db.Tiers.AsNoTracking().FirstOrDefaultAsync(t => t.Id == s.FournisseurId) ?? throw new ErreurMetier("Fournisseur introuvable.");
        if (!fr.EstFournisseur) throw new ErreurMetier($"{fr.RaisonSociale} n'est pas déclaré comme fournisseur.");
        if (string.IsNullOrWhiteSpace(s.Libelle)) throw new ErreurMetier("Le libellé de la charge est obligatoire.");
        if (s.Lignes.Count(l => !string.IsNullOrWhiteSpace(l.Designation)) == 0) throw new ErreurMetier("Ajoutez au moins une ligne.");
        var m = id == 0 ? new ModeleCharge() : await db.ModelesCharge.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Charge introuvable.");
        m.Libelle = s.Libelle.Trim(); m.FournisseurId = fr.Id; m.Periodicite = s.Periodicite; m.ProchaineDate = s.ProchaineDate; m.DateFin = s.DateFin;
        m.DelaiPaiementJours = s.DelaiPaiementJours; m.ModePaiementId = s.ModePaiementId; m.AppliquerTimbre = s.AppliquerTimbre;
        m.MontantVariable = s.MontantVariable; m.Actif = s.Actif; m.Notes = s.Notes;
        db.LignesModeleCharge.RemoveRange(m.Lignes);
        m.Lignes = s.Lignes.Where(l => !string.IsNullOrWhiteSpace(l.Designation)).Select((l, i) => new LigneModeleCharge
        {
            Ordre = i + 1, Designation = l.Designation.Trim(), Quantite = l.Quantite == 0 ? 1 : l.Quantite, PrixUnitaireHt = l.PrixUnitaireHt,
            TauxTvaId = l.TauxTvaId, CategorieChargeId = l.CategorieChargeId
        }).ToList();
        if (id == 0) db.ModelesCharge.Add(m);
        await db.SaveChangesAsync();
        return m;
    }

    /// <summary>Génère le brouillon de la période courante du modèle puis avance sa prochaine date.</summary>
    public async Task<FactureAchat> Generer(int id)
    {
        var m = await db.ModelesCharge.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Charge introuvable.");
        if (!m.Actif) throw new ErreurMetier("Cette charge récurrente est désactivée.");
        if (m.DateFin != null && m.ProchaineDate > m.DateFin) throw new ErreurMetier("La charge récurrente est arrivée à son terme.");
        var date = m.ProchaineDate;
        var periode = m.Periodicite == PeriodiciteCharge.Mensuelle ? $"{date:MM/yyyy}" : $"du {date:dd/MM/yyyy} au {m.Suivante(date).AddDays(-1):dd/MM/yyyy}";
        var f = await factures.Creer(new FactureAchatSaisie(false, m.FournisseurId, "", date, date,
            m.DelaiPaiementJours != null ? date.AddDays(m.DelaiPaiementJours.Value) : null, m.ModePaiementId, null, 0, m.AppliquerTimbre, false,
            $"{m.Libelle} — {periode}" + (m.MontantVariable ? " (montant à compléter d'après la facture reçue)" : "") + (string.IsNullOrWhiteSpace(m.Notes) ? "" : $"\n{m.Notes}"),
            m.Lignes.OrderBy(l => l.Ordre).Select(l => new LigneFactureAchatSaisie(null, null, $"{l.Designation} — {periode}", l.Quantite,
                l.PrixUnitaireHt, 0, l.TauxTvaId, null, l.CategorieChargeId)).ToList()));
        f.ModeleChargeId = m.Id;
        m.ProchaineDate = m.Suivante(date);
        m.DerniereGeneration = DateTime.UtcNow;
        if (m.DateFin != null && m.ProchaineDate > m.DateFin) m.Actif = false;
        await db.SaveChangesAsync();
        return f;
    }

    /// <summary>Génère toutes les charges dont la date est atteinte (rattrapage des périodes manquées compris).</summary>
    public async Task<List<int>> GenererEchues(DateOnly date)
    {
        var res = new List<int>();
        var ids = await db.ModelesCharge.Where(m => m.Actif && m.ProchaineDate <= date).Select(m => m.Id).ToListAsync();
        foreach (var id in ids)
            for (var i = 0; i < 24; i++)
            {
                var m = await db.ModelesCharge.AsNoTracking().FirstAsync(x => x.Id == id);
                if (!m.Actif || m.ProchaineDate > date) break;
                res.Add((await Generer(id)).Id);
            }
        return res;
    }
}

/// <summary>Génération quotidienne des charges récurrentes (brouillons à compléter et valider).</summary>
public class ChargesRecurrentesJob(IServiceScopeFactory scopes, ILogger<ChargesRecurrentesJob> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        try { await Task.Delay(TimeSpan.FromMinutes(1), stop); } catch (OperationCanceledException) { return; }
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var n = await scope.ServiceProvider.GetRequiredService<ChargeService>().GenererEchues(DateOnly.FromDateTime(DateTime.Today));
                if (n.Count > 0) log.LogInformation("{N} facture(s) de charges récurrentes générée(s)", n.Count);
            }
            catch (Exception ex) { log.LogError(ex, "Charges récurrentes"); }
            try { await Task.Delay(TimeSpan.FromHours(6), stop); } catch (OperationCanceledException) { return; }
        }
    }
}
