using System.Text;
using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record DepuisReceptions(List<int> ReceptionIds);
public record ImputationAvoirAchat(int FactureId, decimal Montant);

[ApiController]
[Route("api/achats")]
[Module(Modules.FacturesFournisseurs)]
public class FacturesAchatController(ErpDbContext db, FactureAchatService service) : ControllerBase
{
    [HttpGet("factures")]
    public async Task<object> Liste(bool? avoirs, StatutFactureAchat? statut, int? fournisseurId, string? q, bool? nonSoldees, DateOnly? du, DateOnly? au,
        string? numero = null, DateOnly? echeanceDu = null, DateOnly? echeanceAu = null, decimal? montantMin = null, decimal? montantMax = null, bool? enRetard = null)
    {
        var r = db.FacturesAchat.AsNoTracking();
        if (avoirs != null) r = r.Where(f => f.EstAvoir == avoirs);
        if (statut != null) r = r.Where(f => f.Statut == statut);
        if (fournisseurId != null) r = r.Where(f => f.FournisseurId == fournisseurId);
        if (nonSoldees == true) r = r.Where(f => f.Statut == StatutFactureAchat.Validee || f.Statut == StatutFactureAchat.PayeePartiel);
        if (du != null) r = r.Where(f => f.Date >= du);
        if (au != null) r = r.Where(f => f.Date <= au);
        if (!string.IsNullOrWhiteSpace(numero))
        {
            var n = numero.Trim().ToLower();
            r = r.Where(f => (f.Numero ?? "").ToLower().Contains(n) || f.NumeroFournisseur.ToLower().Contains(n));
        }
        if (echeanceDu != null) r = r.Where(f => f.DateEcheance >= echeanceDu);
        if (echeanceAu != null) r = r.Where(f => f.DateEcheance <= echeanceAu);
        if (montantMin != null) r = r.Where(f => f.TotalTtc >= montantMin);
        if (montantMax != null) r = r.Where(f => f.TotalTtc <= montantMax);
        if (enRetard == true)
        {
            var aujourdhui = DateOnly.FromDateTime(DateTime.Today);
            r = r.Where(f => (f.Statut == StatutFactureAchat.Validee || f.Statut == StatutFactureAchat.PayeePartiel) && f.DateEcheance < aujourdhui);
        }
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.Trim().ToLower();
            r = r.Where(f => (f.Numero ?? "").ToLower().Contains(s) || f.NumeroFournisseur.ToLower().Contains(s) || f.Fournisseur!.RaisonSociale.ToLower().Contains(s)
                             || (f.Notes ?? "").ToLower().Contains(s));
        }
        var items = await r.OrderByDescending(f => f.Date).ThenByDescending(f => f.Id).Take(500).Select(f => new
        {
            f.Id, f.EstAvoir, f.Numero, f.NumeroFournisseur, f.Statut, f.Date, f.DateEcheance, f.FournisseurId,
            Fournisseur = f.Fournisseur!.RaisonSociale, f.TotalHt, f.TotalTva, f.TotalTtc, f.MontantRegle, f.MontantRetenu,
            Reste = f.TotalTtc - f.MontantRegle
        }).ToListAsync();
        return new { items, totalTtc = items.Sum(x => x.TotalTtc), reste = items.Where(x => x.Statut != StatutFactureAchat.Brouillon && x.Statut != StatutFactureAchat.Annulee).Sum(x => x.Reste) };
    }

    [HttpGet("factures/{id:int}")]
    public async Task<ActionResult<object>> Lire(int id)
    {
        var f = await service.Charger(id);
        if (f == null) return NotFound();
        return new
        {
            facture = f,
            recapTva = CalculAchat.Recap(f),
            imputations = await db.ImputationsAchat.AsNoTracking().Where(i => i.FactureId == id || i.AvoirId == id).Select(i => new
            {
                i.Id, i.Date, i.MontantBrut, i.MontantRetenue, i.TauxRetenueValeur, i.PaiementId, i.AvoirId, i.FactureId,
                Paiement = db.PaiementsFournisseur.Where(p => p.Id == i.PaiementId).Select(p => p.Numero).FirstOrDefault(),
                Certificat = db.CertificatsRetenue.Where(c => c.PaiementId == i.PaiementId && i.PaiementId != null).Select(c => new { c.Id, c.Numero }).FirstOrDefault(),
                Avoir = i.Avoir != null ? i.Avoir.Numero : null, Facture = i.Facture!.Numero
            }).ToListAsync(),
            receptions = await db.Receptions.AsNoTracking().Where(r => r.FactureAchatId == id).Select(r => new { r.Id, r.Numero, r.Date, r.ReferenceBl }).ToListAsync(),
            retenuePrevue = f.EstAvoir ? 0 : CalculAchat.Retenue(f.Fournisseur?.TauxRetenueAchat, f, f.ResteAPayer).Retenue,
            avoirs = await db.FacturesAchat.AsNoTracking().Where(a => a.FactureOrigineId == id).Select(a => new { a.Id, a.Numero, a.Statut, a.TotalTtc }).ToListAsync(),
            echeances = CalculAchat.EtatEcheances(f.Echeances, f.EstComptable ? f.MontantRegle : 0).Select(x => new
            {
                x.Echeance.Date, x.Echeance.Montant, x.Regle, Reste = x.Echeance.Montant - x.Regle,
                EnRetard = x.Regle < x.Echeance.Montant && x.Echeance.Date < DateOnly.FromDateTime(DateTime.Today) && f.EstComptable
            }),
            nbPiecesJointes = await db.PiecesJointes.CountAsync(p => p.Entite == "FactureAchat" && p.EntiteId == id)
        };
    }

    [HttpPost("factures")]
    public async Task<FactureAchat> Creer(FactureAchatSaisie s) => await service.Creer(s);

    [HttpPut("factures/{id:int}")]
    public async Task<FactureAchat> Modifier(int id, FactureAchatSaisie s) => await service.Modifier(id, s);

    [HttpDelete("factures/{id:int}")]
    public async Task<IActionResult> Supprimer(int id) { await service.Supprimer(id); return NoContent(); }

    /// <summary>Facture validée non réglée remise en brouillon pour la corriger ou la supprimer (droit Modifier).</summary>
    [HttpPost("factures/{id:int}/brouillon")]
    public async Task<FactureAchat> RemettreEnBrouillon(int id) => await service.RemettreEnBrouillon(id);

    [HttpPost("factures/depuis-receptions")]
    public async Task<object> DepuisReceptions(DepuisReceptions d) => new { (await service.DepuisReceptions(d.ReceptionIds)).Id };

    [HttpPost("factures/{id:int}/valider")]
    public async Task<FactureAchat> Valider(int id) => await service.Valider(id);

    [HttpPost("factures/{id:int}/annuler")]
    public async Task<FactureAchat> Annuler(int id) => await service.Annuler(id);

    [HttpPost("factures/{id:int}/avoir")]
    public async Task<object> Avoir(int id) => new { (await service.CreerAvoir(id)).Id };

    [HttpPost("factures/{id:int}/imputer-avoir")]
    public async Task<IActionResult> ImputerAvoir(int id, ImputationAvoirAchat i) { await service.ImputerAvoir(id, i.FactureId, i.Montant); return NoContent(); }

    /// <summary>Réceptions non encore facturées (à rapprocher des factures fournisseurs).</summary>
    [HttpGet("receptions-a-facturer")]
    public async Task<object> ReceptionsAFacturer(int? fournisseurId) =>
        await db.Receptions.AsNoTracking().Where(r => r.FactureAchatId == null && !r.Annulee && (fournisseurId == null || r.FournisseurId == fournisseurId))
            .OrderBy(r => r.Date).Select(r => new
            {
                r.Id, r.Numero, r.Date, r.ReferenceBl, r.FournisseurId, Fournisseur = r.Fournisseur!.RaisonSociale, r.TotalHt,
                Commande = r.BonCommande != null ? r.BonCommande.Numero : null
            }).ToListAsync();

    // ------------------------------------------------------------------ Paiements
    [Module(Modules.PaiementsFournisseurs), HttpGet("paiements")]
    public async Task<object> Paiements(int? fournisseurId, DateOnly? du, DateOnly? au, string? numero = null, int? modePaiementId = null,
        decimal? montantMin = null, decimal? montantMax = null, string? q = null)
    {
        var r = db.PaiementsFournisseur.AsNoTracking()
            .Where(p => (fournisseurId == null || p.FournisseurId == fournisseurId) && (du == null || p.Date >= du) && (au == null || p.Date <= au));
        if (!string.IsNullOrWhiteSpace(numero)) { var n = numero.Trim().ToLower(); r = r.Where(p => p.Numero.ToLower().Contains(n)); }
        if (modePaiementId != null) r = r.Where(p => p.ModePaiementId == modePaiementId);
        if (montantMin != null) r = r.Where(p => p.MontantBrut >= montantMin);
        if (montantMax != null) r = r.Where(p => p.MontantBrut <= montantMax);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.Trim().ToLower();
            r = r.Where(p => (p.Reference ?? "").ToLower().Contains(s) || p.Fournisseur!.RaisonSociale.ToLower().Contains(s)
                             || p.Imputations.Any(i => i.Facture!.NumeroFournisseur.ToLower().Contains(s) || (i.Facture.Numero ?? "").ToLower().Contains(s)));
        }
        return await r
            .OrderByDescending(p => p.Date).ThenByDescending(p => p.Id).Take(500).Select(p => new
            {
                p.Id, p.Numero, p.Date, p.FournisseurId, Fournisseur = p.Fournisseur!.RaisonSociale, Mode = p.ModePaiement!.Libelle, p.Reference,
                Compte = p.CompteBanque != null ? p.CompteBanque.Libelle : null,
                p.MontantBrut, p.MontantRetenue, p.MontantNet, p.CertificatId,
                Certificat = db.CertificatsRetenue.Where(c => c.Id == p.CertificatId).Select(c => c.Numero).FirstOrDefault(),
                Factures = p.Imputations.Select(i => i.Facture!.NumeroFournisseur).ToList(),
                FactureIds = p.Imputations.Select(i => i.FactureId).ToList()
            }).ToListAsync();
    }

    [Module(Modules.PaiementsFournisseurs), HttpPost("paiements")]
    public async Task<object> Payer(PaiementSaisie s)
    {
        var p = await service.Payer(s);
        return new { p.Id, p.CertificatId, p.MontantNet, p.MontantRetenue };
    }

    [Module(Modules.PaiementsFournisseurs), HttpDelete("paiements/{id:int}")]
    public async Task<IActionResult> SupprimerPaiement(int id) { await service.SupprimerPaiement(id); return NoContent(); }

    /// <summary>Simulation de la retenue pour une facture et un montant brut.</summary>
    [Module(Modules.PaiementsFournisseurs), HttpGet("retenue")]
    public async Task<ActionResult<object>> Retenue(int factureId, decimal brut, int? tauxRetenueId, decimal? totalPaiement)
    {
        var f = await db.FacturesAchat.AsNoTracking().Include(x => x.Fournisseur).FirstOrDefaultAsync(x => x.Id == factureId);
        if (f == null) return NotFound();
        var t = await db.TauxRetenue.AsNoTracking().FirstOrDefaultAsync(x => x.Id == (tauxRetenueId ?? f.Fournisseur!.TauxRetenueAchatId ?? 0));
        var (b, r) = CalculAchat.Retenue(t, f, brut, totalPaiement);
        return new { baseRetenue = b, retenue = r, net = brut - r, taux = t?.Taux, libelle = t?.Libelle };
    }

    // ------------------------------------------------------------------ Certificats & déclaration
    [Module(Modules.PaiementsFournisseurs), HttpGet("certificats")]
    public async Task<object> Certificats(int? fournisseurId, DateOnly? du, DateOnly? au) =>
        await db.CertificatsRetenue.AsNoTracking()
            .Where(c => (fournisseurId == null || c.FournisseurId == fournisseurId) && (du == null || c.Date >= du) && (au == null || c.Date <= au))
            .OrderByDescending(c => c.Date).ThenByDescending(c => c.Id)
            .Select(c => new { c.Id, c.Numero, c.Date, c.BeneficiaireNom, c.BeneficiaireIdentifiant, c.MontantBrut, c.MontantRetenue, c.MontantNet, c.Annule, c.PaiementId })
            .ToListAsync();

    [Module(Modules.PaiementsFournisseurs), HttpGet("certificats/{id:int}")]
    public async Task<ActionResult<object>> Certificat(int id)
    {
        var c = await db.CertificatsRetenue.AsNoTracking().Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        var p = await db.PaiementsFournisseur.AsNoTracking().Include(x => x.ModePaiement).FirstOrDefaultAsync(x => x.Id == c.PaiementId);
        return new { certificat = c, paiement = p == null ? null : new { p.Numero, p.Date, Mode = p.ModePaiement!.Libelle, p.Reference },
            montantEnLettres = MontantEnLettres.Convertir(c.MontantRetenue) };
    }

    /// <summary>État des retenues opérées (préparation de la déclaration mensuelle), par taux et par bénéficiaire.</summary>
    [Module(Modules.PaiementsFournisseurs), HttpGet("etat-retenues")]
    public async Task<object> EtatRetenues(int annee, int mois)
    {
        var du = new DateOnly(annee, mois, 1);
        var au = du.AddMonths(1).AddDays(-1);
        var lignes = await db.LignesCertificat.AsNoTracking()
            .Join(db.CertificatsRetenue.Where(c => !c.Annule && c.Date >= du && c.Date <= au), l => l.CertificatRetenueId, c => c.Id,
                (l, c) => new { c.Numero, c.Date, c.BeneficiaireNom, c.BeneficiaireIdentifiant, l.Nature, l.Taux, l.Base, l.MontantBrut, l.MontantRetenue, l.Factures })
            .OrderBy(x => x.Date).ToListAsync();
        return new
        {
            du, au, lignes,
            parTaux = lignes.GroupBy(x => new { x.Nature, x.Taux }).Select(g => new
            {
                g.Key.Nature, g.Key.Taux, Nombre = g.Count(), Base = g.Sum(x => x.Base), Brut = g.Sum(x => x.MontantBrut), Retenue = g.Sum(x => x.MontantRetenue)
            }),
            total = lignes.Sum(x => x.MontantRetenue)
        };
    }

    [Module(Modules.PaiementsFournisseurs), HttpGet("etat-retenues.csv")]
    public async Task<IActionResult> EtatRetenuesCsv(int annee, int mois)
    {
        var du = new DateOnly(annee, mois, 1);
        var au = du.AddMonths(1).AddDays(-1);
        var lignes = await db.LignesCertificat.AsNoTracking()
            .Join(db.CertificatsRetenue.Where(c => !c.Annule && c.Date >= du && c.Date <= au), l => l.CertificatRetenueId, c => c.Id,
                (l, c) => new { c.Numero, c.Date, c.BeneficiaireNom, c.BeneficiaireIdentifiant, c.BeneficiaireAdresse, l.Nature, l.Taux, l.Base, l.MontantBrut, l.MontantRetenue, l.Factures })
            .OrderBy(x => x.Date).ToListAsync();
        var sb = new StringBuilder("Certificat;Date;Beneficiaire;Identifiant;Adresse;Nature;Taux;Base;Brut;Retenue;Net;Factures\n");
        string E(string? v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
        foreach (var x in lignes)
            sb.AppendLine(string.Join(";", E(x.Numero), x.Date.ToString("dd/MM/yyyy"), E(x.BeneficiaireNom), E(x.BeneficiaireIdentifiant), E(x.BeneficiaireAdresse),
                E(x.Nature), x.Taux.ToString("0.###"), x.Base.ToString("0.000"), x.MontantBrut.ToString("0.000"), x.MontantRetenue.ToString("0.000"),
                (x.MontantBrut - x.MontantRetenue).ToString("0.000"), E(x.Factures)));
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv", $"retenues_{annee}_{mois:00}.csv");
    }

    /// <summary>Balance âgée des dettes fournisseurs.</summary>
    [Module(Modules.PaiementsFournisseurs), HttpGet("dettes")]
    public async Task<object> Dettes()
    {
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var f = await db.FacturesAchat.AsNoTracking().Where(x => x.Statut == StatutFactureAchat.Validee || x.Statut == StatutFactureAchat.PayeePartiel)
            .Select(x => new { x.FournisseurId, Fournisseur = x.Fournisseur!.RaisonSociale, x.EstAvoir, Reste = x.TotalTtc - x.MontantRegle, x.DateEcheance }).ToListAsync();
        return f.GroupBy(x => new { x.FournisseurId, x.Fournisseur }).Select(g =>
        {
            decimal S(Func<int?, bool> cond) => g.Where(x => !x.EstAvoir && cond(x.DateEcheance == null ? 0 : auj.DayNumber - x.DateEcheance.Value.DayNumber)).Sum(x => x.Reste);
            return new
            {
                g.Key.FournisseurId, g.Key.Fournisseur,
                NonEchu = S(j => j <= 0), Echu30 = S(j => j is > 0 and <= 30), Echu60 = S(j => j is > 30 and <= 60), Echu90Plus = S(j => j > 60),
                Avoirs = g.Where(x => x.EstAvoir).Sum(x => x.Reste),
                Total = g.Where(x => !x.EstAvoir).Sum(x => x.Reste) - g.Where(x => x.EstAvoir).Sum(x => x.Reste)
            };
        }).OrderByDescending(x => x.Total).ToList();
    }
}
