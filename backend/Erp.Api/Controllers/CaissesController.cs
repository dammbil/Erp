using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

/// <summary>Opérations de caisse : soldes, journal, entrées / sorties diverses, transferts caisse ↔ banque, clôtures.</summary>
[ApiController]
[Route("api/caisse")]
[Module(Modules.Caisse)]
public class CaissesController(ErpDbContext db, CaisseService service) : ControllerBase
{
    /// <summary>Caisses accessibles à l'utilisateur, avec solde, dernière clôture et mouvements non clôturés.</summary>
    [HttpGet]
    public async Task<object> Caisses()
    {
        await service.VerifierActive();
        var defaut = await service.ParDefaut();
        var cs = await (await service.Filtrer(db.Caisses.AsNoTracking())).OrderByDescending(c => c.Actif).ThenBy(c => c.Code)
            .Select(c => new
            {
                c.Id, c.Code, c.Libelle, c.Actif, c.Plafond, c.SoldeOuverture,
                Responsable = c.Responsable == null ? null : c.Responsable.NomComplet,
                Partage = c.Utilisateurs.Count,
                Mouvements = db.MouvementsCaisse.Where(m => m.CaisseId == c.Id).Sum(m => (decimal?)m.Montant) ?? 0,
                Aujourdhui = db.MouvementsCaisse.Where(m => m.CaisseId == c.Id && m.Date == DateOnly.FromDateTime(DateTime.Today)).Sum(m => (decimal?)m.Montant) ?? 0,
                NonClotures = db.MouvementsCaisse.Count(m => m.CaisseId == c.Id && m.ClotureId == null),
                DerniereCloture = db.CloturesCaisse.Where(x => x.CaisseId == c.Id).OrderByDescending(x => x.Date).ThenByDescending(x => x.Id)
                    .Select(x => new { x.Date, x.Ecart }).FirstOrDefault(),
            }).ToListAsync();
        return cs.Select(c => new
        {
            c.Id, c.Code, c.Libelle, c.Actif, c.Plafond, c.Responsable, c.Partage, Solde = c.SoldeOuverture + c.Mouvements, c.Aujourdhui,
            c.NonClotures, c.DerniereCloture, ParDefaut = c.Id == defaut,
            AuDessusPlafond = c.Plafond > 0 && c.SoldeOuverture + c.Mouvements > c.Plafond
        });
    }

    /// <summary>Journal d'une caisse sur une période, avec report (solde au début) et solde progressif.</summary>
    [HttpGet("mouvements")]
    public async Task<object> Mouvements(int caisseId, DateOnly? du, DateOnly? au, string? type,
        int? tierId = null, string? numero = null, string? q = null, string? sens = null, decimal? montantMin = null, decimal? montantMax = null,
        int? categorieChargeId = null, string? utilisateur = null, bool? nonClotures = null)
    {
        await service.VerifierActive();
        var c = await service.Acceder(caisseId);
        var debut = du ?? DateOnly.FromDateTime(DateTime.Today).AddDays(-30);
        var fin = au ?? DateOnly.FromDateTime(DateTime.Today);
        var report = c.SoldeOuverture + (await db.MouvementsCaisse.Where(m => m.CaisseId == caisseId && m.Date < debut).SumAsync(m => (decimal?)m.Montant) ?? 0);
        var requete = db.MouvementsCaisse.AsNoTracking().Where(m => m.CaisseId == caisseId && m.Date >= debut && m.Date <= fin);
        var lignes = await requete.OrderBy(m => m.Date).ThenBy(m => m.Id).Select(m => new
        {
            m.Id, m.Numero, m.Date, m.Type, m.Montant, m.Libelle, m.Reference, m.TierId, Tier = m.Tier == null ? null : m.Tier.RaisonSociale,
            m.ReglementId, m.PaiementFournisseurId, m.TransfertId, m.ClotureId, m.Utilisateur, m.CategorieChargeId, m.TicketPosId, m.SessionPosId
        }).ToListAsync();
        var solde = report;
        // Filtres appliqués après le calcul du solde progressif : chaque ligne garde le solde réel de la caisse
        var n = numero?.Trim().ToLower(); var t = q?.Trim().ToLower(); var u = utilisateur?.Trim().ToLower();
        var res = lignes.Select(l => { solde += l.Montant; return new { l, Solde = solde }; })
            .Where(x => string.IsNullOrEmpty(type) || x.l.Type.ToString() == type)
            .Where(x => tierId == null || x.l.TierId == tierId)
            .Where(x => string.IsNullOrEmpty(n) || x.l.Numero.ToLower().Contains(n))
            .Where(x => string.IsNullOrEmpty(t) || x.l.Libelle.ToLower().Contains(t) || (x.l.Reference ?? "").ToLower().Contains(t) || (x.l.Tier ?? "").ToLower().Contains(t))
            .Where(x => sens != "entrees" || x.l.Montant > 0).Where(x => sens != "sorties" || x.l.Montant < 0)
            .Where(x => montantMin == null || Math.Abs(x.l.Montant) >= montantMin).Where(x => montantMax == null || Math.Abs(x.l.Montant) <= montantMax)
            .Where(x => categorieChargeId == null || x.l.CategorieChargeId == categorieChargeId)
            .Where(x => string.IsNullOrEmpty(u) || (x.l.Utilisateur ?? "").ToLower().Contains(u))
            .Where(x => nonClotures != true || x.l.ClotureId == null)
            .Select(x => new
            {
                x.l.Id, x.l.Numero, x.l.Date, x.l.Type, x.l.Montant, x.l.Libelle, x.l.Reference, x.l.TierId, x.l.Tier, x.l.ReglementId,
                x.l.PaiementFournisseurId, x.l.TransfertId, x.l.TicketPosId, x.l.SessionPosId, Cloture = x.l.ClotureId != null, x.l.Utilisateur, x.Solde
            }).ToList();
        return new
        {
            Caisse = new { c.Id, c.Code, c.Libelle }, Du = debut, Au = fin, Report = report,
            Entrees = lignes.Where(l => l.Montant > 0).Sum(l => l.Montant), Sorties = -lignes.Where(l => l.Montant < 0).Sum(l => l.Montant),
            SoldeFin = solde, Lignes = res,
            Selection = new { Nombre = res.Count, Entrees = res.Where(x => x.Montant > 0).Sum(x => x.Montant), Sorties = -res.Where(x => x.Montant < 0).Sum(x => x.Montant) }
        };
    }

    [HttpPost("mouvements")]
    public async Task<object> Saisir(MouvementCaisseSaisie s) { var m = await service.Saisir(s); return new { m.Id, m.Numero }; }

    [HttpDelete("mouvements/{id:int}")]
    public async Task<IActionResult> Supprimer(int id) { await service.SupprimerMouvement(id); return NoContent(); }

    // ------------------------------------------------------------------ Transferts
    [HttpGet("transferts")]
    public async Task<object> Transferts(DateOnly? du, DateOnly? au, int? caisseId, int? compteBanqueId,
        TypeTransfert? type = null, string? numero = null, string? q = null, decimal? montantMin = null, decimal? montantMax = null,
        string? utilisateur = null, string? etat = null)
    {
        await service.VerifierActive();
        var autorisees = await service.Autorisees();
        var n = numero?.Trim().ToLower(); var t0 = q?.Trim().ToLower(); var u = utilisateur?.Trim().ToLower();
        return await db.TransfertsTresorerie.AsNoTracking()
            .Where(t => (du == null || t.Date >= du) && (au == null || t.Date <= au)
                        && (caisseId == null || t.CaisseSourceId == caisseId || t.CaisseCibleId == caisseId)
                        && (compteBanqueId == null || t.CompteBanqueId == compteBanqueId)
                        && (autorisees == null || autorisees.Contains(t.CaisseSourceId ?? 0) || autorisees.Contains(t.CaisseCibleId ?? 0)))
            .Where(t => type == null || t.Type == type)
            .Where(t => string.IsNullOrEmpty(n) || t.Numero.ToLower().Contains(n))
            .Where(t => string.IsNullOrEmpty(t0) || (t.Reference ?? "").ToLower().Contains(t0) || (t.Notes ?? "").ToLower().Contains(t0) || t.Numero.ToLower().Contains(t0))
            .Where(t => montantMin == null || t.Montant >= montantMin).Where(t => montantMax == null || t.Montant <= montantMax)
            .Where(t => string.IsNullOrEmpty(u) || (t.Utilisateur ?? "").ToLower().Contains(u))
            .Where(t => etat != "actifs" || !t.Annule).Where(t => etat != "annules" || t.Annule)
            .OrderByDescending(t => t.Date).ThenByDescending(t => t.Id).Take(500)
            .Select(t => new
            {
                t.Id, t.Numero, t.Date, t.Type, t.Montant, t.Reference, t.Notes, t.Annule, t.Utilisateur,
                Source = t.CaisseSource == null ? null : t.CaisseSource.Libelle, Cible = t.CaisseCible == null ? null : t.CaisseCible.Libelle,
                Banque = t.CompteBanque == null ? null : t.CompteBanque.Libelle
            }).ToListAsync();
    }

    [HttpPost("transferts")]
    public async Task<object> Transferer(TransfertSaisie s) { var t = await service.Transferer(s); return new { t.Id, t.Numero }; }

    [Droit(ActionDroit.Modifier), HttpPost("transferts/{id:int}/annuler")]
    public async Task<IActionResult> AnnulerTransfert(int id) { await service.AnnulerTransfert(id); return NoContent(); }

    /// <summary>Comptes bancaires de la société et cumul des versements / retraits de caisse.</summary>
    [HttpGet("comptes-banque")]
    public async Task<object> ComptesBanque() => await db.ComptesBanque.AsNoTracking().Where(c => c.Actif).OrderBy(c => c.Code).Select(c => new
    {
        c.Id, c.Code, c.Libelle, c.Rib, Banque = c.Banque == null ? null : c.Banque.Nom,
        Verse = db.TransfertsTresorerie.Where(t => t.CompteBanqueId == c.Id && !t.Annule && t.Type == TypeTransfert.CaisseVersBanque).Sum(t => (decimal?)t.Montant) ?? 0,
        Retire = db.TransfertsTresorerie.Where(t => t.CompteBanqueId == c.Id && !t.Annule && t.Type == TypeTransfert.BanqueVersCaisse).Sum(t => (decimal?)t.Montant) ?? 0,
        Solde = c.SoldeOuverture + (db.MouvementsBanque.Where(m => m.CompteBanqueId == c.Id).Sum(m => (decimal?)m.Montant) ?? 0),
    }).ToListAsync();

    // ------------------------------------------------------------------ Clôtures
    [HttpGet("clotures")]
    public async Task<object> Clotures(int? caisseId)
    {
        await service.VerifierActive();
        var autorisees = await service.Autorisees();
        return await db.CloturesCaisse.AsNoTracking()
            .Where(c => (caisseId == null || c.CaisseId == caisseId) && (autorisees == null || autorisees.Contains(c.CaisseId)))
            .OrderByDescending(c => c.Date).ThenByDescending(c => c.Id).Take(300)
            .Select(c => new { c.Id, c.Date, Caisse = c.Caisse!.Libelle, c.CaisseId, c.SoldeTheorique, c.MontantCompte, c.Ecart, c.Billetage, c.Notes, c.Utilisateur, c.CreeLe })
            .ToListAsync();
    }

    /// <summary>Solde théorique à arrêter pour une date (avant comptage).</summary>
    [HttpGet("clotures/apercu")]
    public async Task<object> Apercu(int caisseId, DateOnly? date)
    {
        await service.VerifierActive();
        var c = await service.Acceder(caisseId);
        var d = date ?? DateOnly.FromDateTime(DateTime.Today);
        return new
        {
            SoldeTheorique = await service.Solde(c.Id, d),
            Mouvements = await db.MouvementsCaisse.CountAsync(m => m.CaisseId == c.Id && m.ClotureId == null && m.Date <= d),
            DerniereCloture = await service.DerniereCloture(c.Id)
        };
    }

    [HttpPost("clotures")]
    public async Task<ClotureCaisse> Cloturer(ClotureSaisie s) => await service.Cloturer(s);
}

public record CaisseParamSaisie(string? Code, string Libelle, int? ResponsableId, List<int>? Utilisateurs, decimal SoldeOuverture,
    DateOnly DateOuverture, decimal Plafond, bool AutoriserNegatif, bool Actif, string? Notes, string? CompteComptable = null);

/// <summary>Paramétrage des caisses : titulaire, utilisateurs avec qui la caisse est partagée, solde d'ouverture.</summary>
[ApiController]
[Route("api/param/caisses")]
[Module(Modules.Parametrage)]
public class CaissesParamController(ErpDbContext db, SequenceService sequences) : ControllerBase
{
    /// <summary>Utilisateurs actifs proposés comme titulaire ou en partage.</summary>
    [HttpGet("utilisateurs")]
    public async Task<object> Utilisateurs() => await db.Utilisateurs.AsNoTracking().Where(u => u.Actif).OrderBy(u => u.NomComplet)
        .Select(u => new { u.Id, u.Login, u.NomComplet }).ToListAsync();

    [HttpGet]
    public async Task<object> Liste() => await db.Caisses.AsNoTracking().OrderBy(c => c.Code).Select(c => new
    {
        c.Id, c.Code, c.Libelle, c.ResponsableId, Responsable = c.Responsable == null ? null : c.Responsable.NomComplet,
        Utilisateurs = c.Utilisateurs.Select(u => u.UtilisateurId).ToList(), c.SoldeOuverture, c.DateOuverture, c.Plafond, c.AutoriserNegatif, c.Actif, c.Notes, c.CompteComptable,
        Mouvements = db.MouvementsCaisse.Count(m => m.CaisseId == c.Id)
    }).ToListAsync();

    [HttpPost]
    public async Task<object> Creer(CaisseParamSaisie s)
    {
        var c = new Caisse();
        c.Code = await sequences.Code("CAI", s.Code, code => db.Caisses.AnyAsync(x => x.Code == code));
        await Appliquer(c, s, nouvelle: true);
        db.Caisses.Add(c);
        await db.SaveChangesAsync();
        return new { c.Id, c.Code };
    }

    [HttpPut("{id:int}")]
    public async Task<object> Modifier(int id, CaisseParamSaisie s)
    {
        var c = await db.Caisses.Include(x => x.Utilisateurs).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Caisse introuvable.");
        if (!string.IsNullOrWhiteSpace(s.Code) && s.Code.Trim() != c.Code)
        {
            if (await sequences.Mode("CAI") == ModeCodification.Automatique) throw new ErreurMetier("Code attribué automatiquement : non modifiable.");
            if (await db.Caisses.AnyAsync(x => x.Code == s.Code.Trim() && x.Id != id)) throw new ErreurMetier($"Le code {s.Code} existe déjà.");
            c.Code = s.Code.Trim();
        }
        var mouvements = await db.MouvementsCaisse.AnyAsync(m => m.CaisseId == id);
        if (mouvements && (s.SoldeOuverture != c.SoldeOuverture || s.DateOuverture != c.DateOuverture)
            && await db.CloturesCaisse.AnyAsync(x => x.CaisseId == id))
            throw new ErreurMetier("Caisse déjà clôturée : le solde et la date d'ouverture ne se modifient plus (passez une entrée ou une sortie).");
        await Appliquer(c, s, nouvelle: false);
        await db.SaveChangesAsync();
        return new { c.Id, c.Code };
    }

    async Task Appliquer(Caisse c, CaisseParamSaisie s, bool nouvelle)
    {
        if (string.IsNullOrWhiteSpace(s.Libelle)) throw new ErreurMetier("Le libellé est obligatoire.");
        if (s.SoldeOuverture < 0) throw new ErreurMetier("Solde d'ouverture négatif.");
        var ids = (s.Utilisateurs ?? new()).Where(u => u != s.ResponsableId).Distinct().ToList();
        if (ids.Count > 0 && await db.Utilisateurs.CountAsync(u => ids.Contains(u.Id)) != ids.Count) throw new ErreurMetier("Utilisateur inconnu.");
        if (s.ResponsableId != null && !await db.Utilisateurs.AnyAsync(u => u.Id == s.ResponsableId)) throw new ErreurMetier("Titulaire inconnu.");
        c.Libelle = s.Libelle.Trim(); c.ResponsableId = s.ResponsableId; c.SoldeOuverture = Montant.A3(s.SoldeOuverture); c.DateOuverture = s.DateOuverture;
        c.Plafond = s.Plafond; c.AutoriserNegatif = s.AutoriserNegatif; c.Actif = s.Actif; c.Notes = s.Notes;
        c.CompteComptable = string.IsNullOrWhiteSpace(s.CompteComptable) ? null : s.CompteComptable.Trim();
        c.Utilisateurs.RemoveAll(u => !ids.Contains(u.UtilisateurId));
        foreach (var u in ids.Where(u => c.Utilisateurs.All(x => x.UtilisateurId != u))) c.Utilisateurs.Add(new CaisseUtilisateur { UtilisateurId = u });
        await Task.CompletedTask;
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        var c = await db.Caisses.Include(x => x.Utilisateurs).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Caisse introuvable.");
        if (await db.MouvementsCaisse.AnyAsync(m => m.CaisseId == id) || await db.TransfertsTresorerie.AnyAsync(t => t.CaisseSourceId == id || t.CaisseCibleId == id))
            throw new ErreurMetier("Cette caisse a des mouvements : désactivez-la plutôt.");
        db.Caisses.Remove(c);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
