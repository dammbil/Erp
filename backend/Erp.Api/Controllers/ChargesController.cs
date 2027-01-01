using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

/// <summary>Charges et frais généraux, échéancier et relevé fournisseurs.</summary>
[ApiController]
[Route("api/achats")]
[Module(Modules.FacturesFournisseurs)]
public class ChargesController(ErpDbContext db, ChargeService charges) : ControllerBase
{
    // ------------------------------------------------ Charges récurrentes
    [HttpGet("modeles-charges")]
    public async Task<object> Modeles() => await db.ModelesCharge.AsNoTracking().OrderBy(m => m.ProchaineDate).Select(m => new
    {
        m.Id, m.Libelle, m.FournisseurId, Fournisseur = m.Fournisseur!.RaisonSociale, m.Periodicite, m.ProchaineDate, m.DateFin, m.Actif,
        m.MontantVariable, m.DerniereGeneration, MontantHt = m.Lignes.Sum(l => l.Quantite * l.PrixUnitaireHt),
        Generees = db.FacturesAchat.Count(f => f.ModeleChargeId == m.Id)
    }).ToListAsync();

    [HttpGet("modeles-charges/{id:int}")]
    public async Task<ActionResult<object>> Modele(int id)
    {
        var m = await db.ModelesCharge.AsNoTracking().Include(x => x.Lignes).Include(x => x.Fournisseur).FirstOrDefaultAsync(x => x.Id == id);
        if (m == null) return NotFound();
        return new
        {
            m.Id, m.Libelle, m.FournisseurId, Fournisseur = m.Fournisseur!.RaisonSociale, FournisseurCode = m.Fournisseur.Code, m.Periodicite, m.ProchaineDate,
            m.DateFin, m.DelaiPaiementJours, m.ModePaiementId, m.AppliquerTimbre, m.MontantVariable, m.Actif, m.Notes, m.DerniereGeneration,
            Lignes = m.Lignes.OrderBy(l => l.Ordre).Select(l => new { l.Designation, l.Quantite, l.PrixUnitaireHt, l.TauxTvaId, l.CategorieChargeId }),
            Factures = await db.FacturesAchat.AsNoTracking().Where(f => f.ModeleChargeId == id).OrderByDescending(f => f.Date)
                .Select(f => new { f.Id, f.Numero, f.NumeroFournisseur, f.Date, f.Statut, f.TotalTtc }).Take(24).ToListAsync()
        };
    }

    [HttpPost("modeles-charges")]
    public async Task<object> Creer(ModeleChargeSaisie s) => new { (await charges.Enregistrer(0, s)).Id };

    [HttpPut("modeles-charges/{id:int}")]
    public async Task<object> Modifier(int id, ModeleChargeSaisie s) => new { (await charges.Enregistrer(id, s)).Id };

    [HttpDelete("modeles-charges/{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        await db.FacturesAchat.Where(f => f.ModeleChargeId == id).ExecuteUpdateAsync(x => x.SetProperty(f => f.ModeleChargeId, (int?)null));
        await db.ModelesCharge.Where(m => m.Id == id).ExecuteDeleteAsync();
        return NoContent();
    }

    [HttpPost("modeles-charges/{id:int}/generer")]
    public async Task<object> Generer(int id) => new { (await charges.Generer(id)).Id };

    [HttpPost("modeles-charges/generer-echues"), Droit(ActionDroit.Creer)]
    public async Task<object> GenererEchues() => new { ids = await charges.GenererEchues(DateOnly.FromDateTime(DateTime.Today)) };

    // ------------------------------------------------ Analyse des charges
    /// <summary>Charges HT par catégorie et par mois (factures et avoirs validés, lignes sans article).</summary>
    [HttpGet("charges/analyse")]
    public async Task<object> Analyse(int? annee)
    {
        var a = annee ?? DateTime.Today.Year;
        var lignes = await db.LignesFactureAchat.AsNoTracking()
            .Join(db.FacturesAchat, l => l.FactureAchatId, f => f.Id, (l, f) => new { l, f })
            .Where(x => x.f.Date.Year == a && x.f.Statut != StatutFactureAchat.Brouillon && x.f.Statut != StatutFactureAchat.Annulee && x.l.ArticleId == null)
            .Select(x => new
            {
                x.l.CategorieChargeId, Categorie = x.l.CategorieCharge != null ? x.l.CategorieCharge.Libelle : null, x.f.Date.Month,
                Ht = (x.f.EstAvoir ? -1 : 1) * x.l.MontantHt * (1 - x.f.RemiseGlobalePct / 100), Tva = (x.f.EstAvoir ? -1 : 1) * x.l.MontantTva
            }).ToListAsync();
        var parCat = lignes.GroupBy(x => new { x.CategorieChargeId, x.Categorie }).Select(g => new
        {
            g.Key.CategorieChargeId, Categorie = g.Key.Categorie ?? "Non classé",
            Mois = Enumerable.Range(1, 12).Select(m => Montant.A3(g.Where(x => x.Month == m).Sum(x => x.Ht))).ToArray(),
            Total = Montant.A3(g.Sum(x => x.Ht)), Tva = Montant.A3(g.Sum(x => x.Tva))
        }).OrderByDescending(x => x.Total).ToList();
        return new
        {
            annee = a, categories = parCat,
            totalMois = Enumerable.Range(0, 12).Select(i => parCat.Sum(c => c.Mois[i])).ToArray(),
            total = parCat.Sum(c => c.Total), tva = parCat.Sum(c => c.Tva)
        };
    }

    // ------------------------------------------------ Échéancier fournisseurs
    /// <summary>Échéances non réglées des factures validées, en retard puis à venir.</summary>
    [Module(Modules.PaiementsFournisseurs), HttpGet("echeancier")]
    public async Task<object> Echeancier(DateOnly? jusquau, int? fournisseurId)
    {
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var q = db.FacturesAchat.AsNoTracking().Include(f => f.Echeances).Include(f => f.Fournisseur)
            .Where(f => !f.EstAvoir && (f.Statut == StatutFactureAchat.Validee || f.Statut == StatutFactureAchat.PayeePartiel));
        if (fournisseurId != null) q = q.Where(f => f.FournisseurId == fournisseurId);
        var res = (await q.ToListAsync()).SelectMany(f =>
        {
            var ech = f.Echeances.Count > 0 ? f.Echeances : [new EcheanceAchat { Ordre = 1, Date = f.DateEcheance ?? f.Date, Montant = f.TotalTtc }];
            return CalculAchat.EtatEcheances(ech, f.MontantRegle).Where(x => x.Regle < x.Echeance.Montant).Select(x => new
            {
                FactureId = f.Id, f.Numero, f.NumeroFournisseur, f.FournisseurId, Fournisseur = f.Fournisseur!.RaisonSociale, x.Echeance.Date,
                x.Echeance.Montant, x.Regle, Reste = x.Echeance.Montant - x.Regle, Jours = x.Echeance.Date.DayNumber - auj.DayNumber,
                Echeance = $"{x.Echeance.Ordre}/{ech.Count}"
            });
        }).Where(x => jusquau == null || x.Date <= jusquau).OrderBy(x => x.Date).ToList();
        return new
        {
            items = res,
            enRetard = res.Where(x => x.Jours < 0).Sum(x => x.Reste),
            sous7 = res.Where(x => x.Jours is >= 0 and <= 7).Sum(x => x.Reste),
            sous30 = res.Where(x => x.Jours is >= 0 and <= 30).Sum(x => x.Reste),
            total = res.Sum(x => x.Reste)
        };
    }

    // ------------------------------------------------ Relevé fournisseur
    /// <summary>Relevé de compte d'un fournisseur : factures (crédit), avoirs et paiements (débit), solde progressif.</summary>
    [Module(Modules.PaiementsFournisseurs), HttpGet("releve")]
    public async Task<object> Releve(int fournisseurId, DateOnly? du, DateOnly? au)
    {
        var debut = du ?? new DateOnly(DateTime.Today.Year, 1, 1);
        var fin = au ?? DateOnly.FromDateTime(DateTime.Today);
        var fr = await db.Tiers.AsNoTracking().Where(t => t.Id == fournisseurId).Select(t => new { t.Id, t.Code, t.RaisonSociale, t.MatriculeFiscal }).FirstOrDefaultAsync()
                 ?? throw new ErreurMetier("Fournisseur introuvable.");
        var facts = await db.FacturesAchat.AsNoTracking().Where(f => f.FournisseurId == fournisseurId && f.Statut != StatutFactureAchat.Brouillon && f.Statut != StatutFactureAchat.Annulee)
            .Select(f => new { f.Id, f.Date, f.Numero, f.NumeroFournisseur, f.EstAvoir, f.TotalTtc, f.DateEcheance }).ToListAsync();
        var pays = await db.PaiementsFournisseur.AsNoTracking().Where(p => p.FournisseurId == fournisseurId)
            .Select(p => new { p.Id, p.Date, p.Numero, p.Reference, p.MontantBrut, p.MontantRetenue, Mode = p.ModePaiement!.Libelle }).ToListAsync();
        var mouvements = facts.Select(f => new Mvt(f.Date, f.EstAvoir ? "Avoir" : "Facture", f.Numero ?? "", f.NumeroFournisseur, f.EstAvoir ? f.TotalTtc : 0, f.EstAvoir ? 0 : f.TotalTtc, f.Id, null, f.DateEcheance))
            .Concat(pays.Select(p => new Mvt(p.Date, "Paiement", p.Numero, $"{p.Mode}{(p.Reference != null ? " " + p.Reference : "")}{(p.MontantRetenue > 0 ? $" — dont retenue {p.MontantRetenue:0.000}" : "")}", p.MontantBrut, 0, null, p.Id, null)))
            .OrderBy(m => m.Date).ThenBy(m => m.Type == "Paiement" ? 1 : 0).ToList();
        var anterieur = mouvements.Where(m => m.Date < debut).Sum(m => m.Credit - m.Debit);
        var solde = anterieur;
        var lignes = mouvements.Where(m => m.Date >= debut && m.Date <= fin).Select(m => { solde += m.Credit - m.Debit; return new { m.Date, m.Type, m.Numero, m.Libelle, m.Debit, m.Credit, Solde = solde, m.FactureId, m.PaiementId, m.Echeance }; }).ToList();
        return new { fournisseur = fr, du = debut, au = fin, soldeAnterieur = anterieur, lignes, totalDebit = lignes.Sum(l => l.Debit), totalCredit = lignes.Sum(l => l.Credit), solde };
    }

    record Mvt(DateOnly Date, string Type, string Numero, string? Libelle, decimal Debit, decimal Credit, int? FactureId, int? PaiementId, DateOnly? Echeance);
}

/// <summary>Pièces jointes des documents (PDF, images) : droits du module du document.</summary>
[ApiController]
[Route("api/pieces-jointes")]
[ModuleDynamique]
public class PiecesJointesController(ErpDbContext db, Droits droits) : ControllerBase
{
    public const long TailleMax = 10 * 1024 * 1024;
    static readonly Dictionary<string, string> Entites = new()
    {
        ["FactureAchat"] = Modules.FacturesFournisseurs, ["Document"] = Modules.Factures, ["Tier"] = Modules.Tiers,
        ["ContratLocation"] = Modules.Location, ["ContratCommercial"] = Modules.Contrats, ["BonCommande"] = Modules.Commandes, ["Reception"] = Modules.Receptions,
        ["Employe"] = Modules.Rh, ["ContratTravail"] = Modules.Rh, ["DemandeAbsence"] = Modules.RhConges,
        ["Equipement"] = Modules.Gmao, ["OrdreTravail"] = Modules.Gmao, ["Immobilisation"] = Modules.Immobilisations, ["Vehicule"] = Modules.Parc, ["SinistreVehicule"] = Modules.Parc,
        ["DemandeEmploye"] = Modules.Rh,
        ["Chantier"] = Modules.Btp, ["JournalChantier"] = Modules.Btp, ["ReserveChantier"] = Modules.Btp,
        ["ContratSousTraitance"] = Modules.Btp, ["AttachementChantier"] = Modules.Btp,
    };

    async Task Exiger(string entite, ActionDroit a)
    {
        if (!Entites.TryGetValue(entite, out var m)) throw new ErreurMetier("Type de document inconnu.");
        await droits.Exiger(m, a);
    }

    [HttpGet]
    public async Task<object> Liste(string entite, int id)
    {
        await Exiger(entite, ActionDroit.Lire);
        return await db.PiecesJointes.AsNoTracking().Where(p => p.Entite == entite && p.EntiteId == id).OrderBy(p => p.AjouteLe)
            .Select(p => new { p.Id, p.NomFichier, p.TypeMime, p.Taille, p.AjouteLe, p.AjoutePar }).ToListAsync();
    }

    [HttpGet("{pid:int}")]
    public async Task<IActionResult> Telecharger(int pid, bool apercu = false)
    {
        var p = await db.PiecesJointes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == pid);
        if (p == null) return NotFound();
        await Exiger(p.Entite, ActionDroit.Lire);
        return Servir(this, p, apercu);
    }

    [HttpPost, RequestSizeLimit(TailleMax + 1024 * 1024)]
    public async Task<object> Ajouter([FromForm] string entite, [FromForm] int id, IFormFile fichier)
    {
        await Exiger(entite, ActionDroit.Modifier);
        var p = await Lire(fichier, entite, id, User.Identity?.Name);
        db.PiecesJointes.Add(p);
        await db.SaveChangesAsync();
        return new { p.Id };
    }

    /// <summary>Contrôle (taille, format) et lecture d'un fichier joint : partagé avec l'espace employé.</summary>
    public static async Task<PieceJointe> Lire(IFormFile? fichier, string entite, int id, string? par)
    {
        if (fichier == null || fichier.Length == 0) throw new ErreurMetier("Fichier vide.");
        if (fichier.Length > TailleMax) throw new ErreurMetier("Fichier trop volumineux (10 Mo maximum).");
        var ext = Path.GetExtension(fichier.FileName).ToLowerInvariant();
        if (!Types.TryGetValue(ext, out var mime)) throw new ErreurMetier("Format accepté : PDF, JPG, PNG, XML, XLSX, DOCX.");
        using var ms = new MemoryStream();
        await fichier.CopyToAsync(ms);
        return new PieceJointe { Entite = entite, EntiteId = id, NomFichier = Path.GetFileName(fichier.FileName), TypeMime = mime, Taille = ms.Length, Contenu = ms.ToArray(), AjoutePar = par };
    }

    /// <summary>Formats affichés dans le navigateur (aperçu) : tout le reste, XML compris, part en téléchargement.</summary>
    static readonly HashSet<string> Affichables = ["application/pdf", "image/jpeg", "image/png"];

    /// <summary>
    /// Renvoie une pièce jointe déposée par un utilisateur sans jamais la laisser s'exécuter sur le domaine de l'ERP :
    /// aperçu seulement pour PDF / JPG / PNG, téléchargement (Content-Disposition: attachment) pour le reste,
    /// nosniff et Content-Security-Policy sandbox (le lecteur PDF du navigateur ne fonctionne pas en bac à sable : PDF exclu).
    /// </summary>
    public static IActionResult Servir(ControllerBase c, PieceJointe p, bool apercu)
    {
        var h = c.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff";
        h["Cache-Control"] = "private, no-store";
        if (apercu && Affichables.Contains(p.TypeMime))
        {
            if (p.TypeMime != "application/pdf") h["Content-Security-Policy"] = "default-src 'none'; img-src 'self'; style-src 'unsafe-inline'; sandbox";
            return c.File(p.Contenu, p.TypeMime);
        }
        h["Content-Security-Policy"] = "default-src 'none'; sandbox";
        return c.File(p.Contenu, Affichables.Contains(p.TypeMime) || Types.ContainsValue(p.TypeMime) ? p.TypeMime : "application/octet-stream", p.NomFichier);
    }

    static readonly Dictionary<string, string> Types = new()
    {
        [".pdf"] = "application/pdf", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".png"] = "image/png", [".xml"] = "application/xml",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
    };

    [HttpDelete("{pid:int}")]
    public async Task<IActionResult> Supprimer(int pid)
    {
        var p = await db.PiecesJointes.FirstOrDefaultAsync(x => x.Id == pid);
        if (p == null) return NotFound();
        await Exiger(p.Entite, ActionDroit.Supprimer);
        db.PiecesJointes.Remove(p);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
