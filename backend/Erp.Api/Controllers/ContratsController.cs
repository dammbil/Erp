using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record RevueContrat(string? Commentaire);
public record RenouvellementContrat(int? Mois);
public record EcheanceContratSaisie(string Libelle, DateOnly Date, TypeEcheanceContrat Type, string? Responsable, decimal? Montant, string? Notes);
public record CategorieContratSaisie(string Code, string Libelle, NatureContrat Nature, int? ModeleId, int DureeMois, int PreavisJours,
    bool ReconductionTacite, PeriodiciteContrat Periodicite, bool Actif);
public record ClauseContratSaisie(string Code, string Titre, string Texte, string? Theme, string? Langue, bool Obligatoire, int Ordre, bool Actif);
public record ModeleContratSaisie(string Code, string Libelle, string Titre, string? Langue, string Preambule, string RoleFournisseur, string RoleClient,
    List<string> Clauses, bool Actif);

/// <summary>Module Contrats : contrats clients, fournisseurs et partenaires, modèles, clauses, échéances.</summary>
[ApiController]
[Route("api/contrats")]
[Module(Modules.Contrats)]
public class ContratsController(ErpDbContext db, ContratService service) : ControllerBase
{
    string? Login => User.Identity?.Name;
    static DateOnly Auj => DateOnly.FromDateTime(DateTime.Today);

    [HttpGet]
    public async Task<object> Liste(StatutContratCommercial? statut, NatureContrat? nature, int? categorieId, int? tierId, string? q, int? echeanceJours, bool avenants = false)
    {
        await service.VerifierActif();
        await service.MajEcheances(Auj);
        var r = db.ContratsCommerciaux.AsNoTracking().AsQueryable();
        if (!avenants) r = r.Where(c => c.ContratParentId == null);
        if (statut != null) r = r.Where(c => c.Statut == statut);
        if (nature != null) r = r.Where(c => c.Nature == nature);
        if (categorieId != null) r = r.Where(c => c.CategorieId == categorieId);
        if (tierId != null) r = r.Where(c => c.TierId == tierId);
        if (echeanceJours != null) { var lim = Auj.AddDays(echeanceJours.Value); r = r.Where(c => c.Statut == StatutContratCommercial.EnVigueur && c.DateFin != null && c.DateFin <= lim); }
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.Trim().ToLower();
            r = r.Where(c => (c.Numero ?? "").ToLower().Contains(s) || c.Objet.ToLower().Contains(s) || (c.Reference ?? "").ToLower().Contains(s)
                || c.Tier!.RaisonSociale.ToLower().Contains(s) || c.Tier.Code.ToLower().Contains(s));
        }
        var items = await r.OrderByDescending(c => c.Id).Take(500).Select(c => new
        {
            c.Id, c.Numero, c.Objet, c.Titre, c.Statut, c.Nature, Categorie = c.Categorie!.Libelle, c.TierId, Tiers = c.Tier!.RaisonSociale,
            c.DateDebut, c.DateFin, c.DateSignature, c.ReconductionTacite, c.PreavisJours, c.MontantHt, c.Periodicite, c.ProchaineFacturation,
            c.ContratParentId, c.NumeroAvenant, c.Version, c.Responsable,
            NbAvenants = db.ContratsCommerciaux.Count(a => a.ContratParentId == c.Id),
        }).ToListAsync();
        var actifs = db.ContratsCommerciaux.AsNoTracking().Where(c => c.ContratParentId == null);
        var lim60 = Auj.AddDays(60);
        var parAn = await actifs.Where(c => c.Statut == StatutContratCommercial.EnVigueur && c.Nature == NatureContrat.Client && c.Periodicite != PeriodiciteContrat.Aucune)
            .Select(c => new { c.MontantHt, c.Periodicite }).ToListAsync();
        return new
        {
            items,
            indicateurs = new
            {
                EnVigueur = await actifs.CountAsync(c => c.Statut == StatutContratCommercial.EnVigueur),
                EnRedaction = await actifs.CountAsync(c => c.Statut == StatutContratCommercial.Brouillon || c.Statut == StatutContratCommercial.EnRevue || c.Statut == StatutContratCommercial.Approuve),
                AEcheance = await actifs.CountAsync(c => c.Statut == StatutContratCommercial.EnVigueur && c.DateFin != null && c.DateFin <= lim60),
                Expires = await actifs.CountAsync(c => c.Statut == StatutContratCommercial.Expire),
                RecurrentAnnuel = parAn.Sum(x => x.MontantHt * (x.Periodicite == PeriodiciteContrat.Unique ? 0 : 12m / RedactionContrat.Mois(x.Periodicite))),
            },
        };
    }

    [HttpGet("alertes")]
    public async Task<object> Alertes()
    {
        await service.VerifierActif();
        await service.MajEcheances(Auj);
        return await service.Alertes(Auj);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<object>> Lire(int id)
    {
        await service.VerifierActif();
        var c = await service.Charger(id);
        if (c == null) return NotFound();
        var (texte, manquantes, alertes) = await service.Rendu(c);
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        return new
        {
            contrat = new
            {
                c.Id, c.Numero, c.Objet, c.Titre, c.CategorieId, Categorie = c.Categorie?.Libelle, c.Nature, c.TierId, c.ModeleId, c.Langue, c.Reference,
                c.RoleSociete, c.RoleTiers, c.Preambule, Articles = c.Articles.Select(a => new { a.Id, a.Ordre, a.Titre, a.Texte, a.ClauseCode }),
                c.DateDebut, c.DateFin, c.DureeMois, c.ReconductionTacite, c.DureeReconductionMois, c.PreavisJours, c.NbReconductions,
                c.MontantHt, c.TauxTvaId, c.ArticleId, c.Periodicite, c.ProchaineFacturation, c.DelaiPaiementJours,
                c.SignataireSociete, c.QualiteSignataireSociete, c.SignataireTiers, c.QualiteSignataireTiers, c.LieuSignature, c.DateSignature, c.Exemplaires,
                c.Statut, c.Version, c.ContratParentId, c.NumeroAvenant, c.CommentaireRevue, c.ApprouvePar, c.ApprouveLe, c.DateResiliation, c.MotifResiliation,
                c.Responsable, c.Notes, c.CreePar, c.CreeLe, c.ModifieLe, Signe = c.TexteSigne != null,
                LimitePreavis = c.DateFin == null ? (DateOnly?)null : RedactionContrat.LimitePreavis(c.DateFin.Value, c.PreavisJours),
                Tier = new { c.Tier!.Id, c.Tier.Code, Nom = c.Tier.NomComplet, c.Tier.MatriculeFiscal, Adresse = c.Tier.AdresseComplete, c.Tier.Telephone, c.Tier.Email },
            },
            texte, manquantes = manquantes.Select(m => new { Cle = m, Libelle = RedactionContrat.Disponibles.FirstOrDefault(d => d.Cle == m).Description ?? m }),
            alertes, approbation = p.ContratsApprobation,
            parent = c.ContratParentId == null ? null : await db.ContratsCommerciaux.AsNoTracking().Where(x => x.Id == c.ContratParentId).Select(x => new { x.Id, x.Numero, x.Statut }).FirstOrDefaultAsync(),
            avenants = await db.ContratsCommerciaux.AsNoTracking().Where(x => x.ContratParentId == id).OrderBy(x => x.NumeroAvenant)
                .Select(x => new { x.Id, x.Numero, x.NumeroAvenant, x.Statut, x.DateSignature, x.MontantHt, x.DateFin }).ToListAsync(),
            echeances = await db.EcheancesContrat.AsNoTracking().Where(e => e.ContratId == id).OrderBy(e => e.Date).ToListAsync(),
            versions = await db.VersionsContrat.AsNoTracking().Where(v => v.ContratId == id).OrderByDescending(v => v.Id)
                .Select(v => new { v.Id, v.Version, v.Date, v.Utilisateur, v.Motif }).ToListAsync(),
            factures = await db.Documents.AsNoTracking().Where(d => d.ContratCommercialId == id).OrderByDescending(d => d.Date)
                .Select(d => new { d.Id, d.Numero, d.Date, d.Statut, d.TotalHt, d.TotalTtc, d.MontantRegle, d.Notes }).ToListAsync(),
            prochainePeriode = Periode(c),
        };
    }

    [HttpGet("{id:int}/versions/{vid:int}")]
    public async Task<object> Version(int id, int vid) =>
        await db.VersionsContrat.AsNoTracking().FirstOrDefaultAsync(v => v.Id == vid && v.ContratId == id) ?? throw new ErreurMetier("Version introuvable.");

    [HttpPost]
    public async Task<object> Creer(ContratCommercialSaisie s) { var c = await service.Creer(s, Login); return new { c.Id, c.Numero }; }

    [HttpPut("{id:int}")]
    public async Task<object> Modifier(int id, ContratCommercialSaisie s) { var c = await service.Modifier(id, s); return new { c.Id, c.Numero }; }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id) { await service.Supprimer(id); return NoContent(); }

    [HttpPost("{id:int}/dupliquer"), Droit(ActionDroit.Creer)]
    public async Task<object> Dupliquer(int id) { var c = await service.Dupliquer(id, Login); return new { c.Id, c.Numero }; }

    [HttpPost("{id:int}/avenant"), Droit(ActionDroit.Creer)]
    public async Task<object> Avenant(int id) { var c = await service.CreerAvenant(id, Login); return new { c.Id, c.Numero }; }

    [HttpPost("{id:int}/soumettre")]
    public async Task<object> Soumettre(int id) => Etat(await service.Soumettre(id));

    [HttpPost("{id:int}/approuver")]
    public async Task<object> Approuver(int id) => Etat(await service.Approuver(id, Login));

    [HttpPost("{id:int}/rejeter")]
    public async Task<object> Rejeter(int id, RevueContrat r) => Etat(await service.Rejeter(id, r.Commentaire));

    [HttpPost("{id:int}/signer")]
    public async Task<object> Signer(int id, SignatureContrat s) => Etat(await service.Signer(id, s, Login));

    [HttpPost("{id:int}/annuler")]
    public async Task<object> Annuler(int id) => Etat(await service.Annuler(id));

    [HttpPost("{id:int}/suspendre")]
    public async Task<object> Suspendre(int id) => Etat(await service.Suspendre(id, true, Login));

    [HttpPost("{id:int}/reprendre")]
    public async Task<object> Reprendre(int id) => Etat(await service.Suspendre(id, false, Login));

    [HttpPost("{id:int}/resilier")]
    public async Task<object> Resilier(int id, ResiliationContrat r) => Etat(await service.Resilier(id, r, Login));

    [HttpPost("{id:int}/renouveler")]
    public async Task<object> Renouveler(int id, RenouvellementContrat r) => Etat(await service.Renouveler(id, r.Mois, Login));

    /// <summary>Facture brouillon de la prochaine période (droit de création des factures exigé en plus).</summary>
    [HttpPost("{id:int}/facturer")]
    public async Task<object> Facturer(int id, [FromServices] Droits droits)
    {
        await droits.Exiger(Modules.Factures, ActionDroit.Creer);
        var f = await service.Facturer(id, Login);
        return new { f.Id, f.Numero };
    }

    static object? Periode(ContratCommercial c)
    {
        if (c.ProchaineFacturation == null || c.Periodicite == PeriodiciteContrat.Aucune) return null;
        var (du, au) = RedactionContrat.Periode(c.ProchaineFacturation.Value, c.Periodicite, c.DateFin);
        return new { Du = du, Au = au };
    }

    static object Etat(ContratCommercial c) => new { c.Id, c.Numero, c.Statut };

    // ---------- Échéances et obligations ----------

    [HttpPost("{id:int}/echeances"), Droit(ActionDroit.Creer)]
    public async Task<EcheanceContrat> AjouterEcheance(int id, EcheanceContratSaisie s)
    {
        await service.VerifierActif();
        if (!await db.ContratsCommerciaux.AnyAsync(c => c.Id == id)) throw new ErreurMetier("Contrat introuvable.");
        if (string.IsNullOrWhiteSpace(s.Libelle)) throw new ErreurMetier("Le libellé de l'échéance est obligatoire.");
        var e = new EcheanceContrat { ContratId = id, Libelle = s.Libelle.Trim(), Date = s.Date, Type = s.Type, Responsable = s.Responsable, Montant = s.Montant, Notes = s.Notes };
        db.EcheancesContrat.Add(e);
        await db.SaveChangesAsync();
        return e;
    }

    [HttpPut("echeances/{eid:int}")]
    public async Task<EcheanceContrat> ModifierEcheance(int eid, EcheanceContratSaisie s)
    {
        var e = await db.EcheancesContrat.FindAsync(eid) ?? throw new ErreurMetier("Échéance introuvable.");
        e.Libelle = s.Libelle.Trim(); e.Date = s.Date; e.Type = s.Type; e.Responsable = s.Responsable; e.Montant = s.Montant; e.Notes = s.Notes;
        await db.SaveChangesAsync();
        return e;
    }

    [HttpPost("echeances/{eid:int}/fait")]
    public async Task<EcheanceContrat> Fait(int eid)
    {
        var e = await db.EcheancesContrat.FindAsync(eid) ?? throw new ErreurMetier("Échéance introuvable.");
        e.Fait = !e.Fait; e.FaitLe = e.Fait ? DateTime.UtcNow : null;
        await db.SaveChangesAsync();
        return e;
    }

    [HttpDelete("echeances/{eid:int}")]
    public async Task<IActionResult> SupprimerEcheance(int eid)
    {
        await db.EcheancesContrat.Where(e => e.Id == eid).ExecuteDeleteAsync();
        return NoContent();
    }

    // ---------- Paramétrage : catégories, modèles, clauses ----------

    [HttpGet("referentiels")]
    public async Task<object> Referentiels()
    {
        var p = await service.VerifierActif();
        return new
        {
            categories = await db.CategoriesContrat.AsNoTracking().OrderBy(c => c.Libelle).ToListAsync(),
            modeles = await db.ModelesContrat.AsNoTracking().OrderBy(m => m.Libelle).ToListAsync(),
            clauses = await db.ClausesContrat.AsNoTracking().OrderBy(c => c.Ordre).ThenBy(c => c.Titre).ToListAsync(),
            variables = RedactionContrat.Disponibles.Select(v => new { v.Cle, v.Description }),
            defauts = new { p.ContratsSignataire, p.ContratsQualiteSignataire, p.ContratsLieuSignature, p.ContratsExemplaires, p.ContratsApprobation },
        };
    }

    [HttpPost("categories"), Droit(ActionDroit.Creer)]
    public async Task<CategorieContrat> CreerCategorie(CategorieContratSaisie s) => await EnregistrerCategorie(new CategorieContrat(), s, true);

    [HttpPut("categories/{cid:int}")]
    public async Task<CategorieContrat> ModifierCategorie(int cid, CategorieContratSaisie s) =>
        await EnregistrerCategorie(await db.CategoriesContrat.FindAsync(cid) ?? throw new ErreurMetier("Catégorie introuvable."), s, false);

    async Task<CategorieContrat> EnregistrerCategorie(CategorieContrat c, CategorieContratSaisie s, bool nouveau)
    {
        await service.VerifierActif();
        var code = (s.Code ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0 || string.IsNullOrWhiteSpace(s.Libelle)) throw new ErreurMetier("Code et libellé obligatoires.");
        if (await db.CategoriesContrat.AnyAsync(x => x.Code == code && x.Id != c.Id)) throw new ErreurMetier($"Le code {code} existe déjà.");
        c.Code = code; c.Libelle = s.Libelle.Trim(); c.Nature = s.Nature; c.ModeleId = s.ModeleId; c.DureeMois = s.DureeMois; c.PreavisJours = s.PreavisJours;
        c.ReconductionTacite = s.ReconductionTacite; c.Periodicite = s.Periodicite; c.Actif = s.Actif;
        if (nouveau) db.CategoriesContrat.Add(c);
        await db.SaveChangesAsync();
        return c;
    }

    [HttpDelete("categories/{cid:int}")]
    public async Task<IActionResult> SupprimerCategorie(int cid)
    {
        if (await db.ContratsCommerciaux.AnyAsync(c => c.CategorieId == cid)) throw new ErreurMetier("Catégorie utilisée par des contrats : désactivez-la plutôt.");
        await db.CategoriesContrat.Where(c => c.Id == cid).ExecuteDeleteAsync();
        return NoContent();
    }

    [HttpPost("clauses"), Droit(ActionDroit.Creer)]
    public async Task<ClauseContrat> CreerClause(ClauseContratSaisie s) => await EnregistrerClause(new ClauseContrat(), s, true);

    [HttpPut("clauses/{cid:int}")]
    public async Task<ClauseContrat> ModifierClause(int cid, ClauseContratSaisie s) =>
        await EnregistrerClause(await db.ClausesContrat.FindAsync(cid) ?? throw new ErreurMetier("Clause introuvable."), s, false);

    async Task<ClauseContrat> EnregistrerClause(ClauseContrat c, ClauseContratSaisie s, bool nouveau)
    {
        await service.VerifierActif();
        var code = (s.Code ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0 || string.IsNullOrWhiteSpace(s.Titre) || string.IsNullOrWhiteSpace(s.Texte)) throw new ErreurMetier("Code, titre et texte obligatoires.");
        if (await db.ClausesContrat.AnyAsync(x => x.Code == code && x.Id != c.Id)) throw new ErreurMetier($"Le code {code} existe déjà.");
        var inconnues = RedactionContrat.Inconnues(s.Texte + " " + s.Titre);
        if (inconnues.Count > 0) throw new ErreurMetier("Variable inconnue : " + string.Join(", ", inconnues.Select(v => "{{" + v + "}}")) + ".");
        c.Code = code; c.Titre = s.Titre.Trim(); c.Texte = s.Texte.Trim(); c.Theme = s.Theme; c.Langue = s.Langue ?? "fr"; c.Obligatoire = s.Obligatoire;
        c.Ordre = s.Ordre; c.Actif = s.Actif;
        if (nouveau) db.ClausesContrat.Add(c);
        await db.SaveChangesAsync();
        return c;
    }

    [HttpDelete("clauses/{cid:int}")]
    public async Task<IActionResult> SupprimerClause(int cid)
    {
        var c = await db.ClausesContrat.FindAsync(cid) ?? throw new ErreurMetier("Clause introuvable.");
        var modeles = await db.ModelesContrat.AsNoTracking().Select(m => new { m.Libelle, m.Clauses }).ToListAsync();
        var utilise = modeles.FirstOrDefault(m => m.Clauses.Split(',').Contains(c.Code));
        if (utilise != null) throw new ErreurMetier($"Clause utilisée par le modèle « {utilise.Libelle} » : retirez-la du modèle ou désactivez-la.");
        db.ClausesContrat.Remove(c);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("modeles"), Droit(ActionDroit.Creer)]
    public async Task<ModeleContrat> CreerModele(ModeleContratSaisie s) => await EnregistrerModele(new ModeleContrat(), s, true);

    [HttpPut("modeles/{mid:int}")]
    public async Task<ModeleContrat> ModifierModele(int mid, ModeleContratSaisie s) =>
        await EnregistrerModele(await db.ModelesContrat.FindAsync(mid) ?? throw new ErreurMetier("Modèle introuvable."), s, false);

    async Task<ModeleContrat> EnregistrerModele(ModeleContrat m, ModeleContratSaisie s, bool nouveau)
    {
        await service.VerifierActif();
        var code = (s.Code ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0 || string.IsNullOrWhiteSpace(s.Libelle) || string.IsNullOrWhiteSpace(s.Titre)) throw new ErreurMetier("Code, libellé et titre obligatoires.");
        if (await db.ModelesContrat.AnyAsync(x => x.Code == code && x.Id != m.Id)) throw new ErreurMetier($"Le code {code} existe déjà.");
        var inconnues = RedactionContrat.Inconnues(s.Preambule);
        if (inconnues.Count > 0) throw new ErreurMetier("Variable inconnue dans le préambule : " + string.Join(", ", inconnues.Select(v => "{{" + v + "}}")) + ".");
        var codes = s.Clauses.Select(x => x.Trim().ToUpperInvariant()).Where(x => x.Length > 0).Distinct().ToList();
        var connues = await db.ClausesContrat.Where(c => codes.Contains(c.Code)).Select(c => c.Code).ToListAsync();
        var absentes = codes.Except(connues).ToList();
        if (absentes.Count > 0) throw new ErreurMetier("Clause inconnue : " + string.Join(", ", absentes) + ".");
        m.Code = code; m.Libelle = s.Libelle.Trim(); m.Titre = s.Titre.Trim(); m.Langue = s.Langue ?? "fr"; m.Preambule = s.Preambule;
        m.RoleFournisseur = s.RoleFournisseur.Trim(); m.RoleClient = s.RoleClient.Trim(); m.Clauses = string.Join(",", codes); m.Actif = s.Actif;
        if (nouveau) db.ModelesContrat.Add(m);
        await db.SaveChangesAsync();
        return m;
    }

    [HttpDelete("modeles/{mid:int}")]
    public async Task<IActionResult> SupprimerModele(int mid)
    {
        if (await db.ContratsCommerciaux.AnyAsync(c => c.ModeleId == mid)) throw new ErreurMetier("Modèle utilisé par des contrats : désactivez-le plutôt.");
        await db.ModelesContrat.Where(m => m.Id == mid).ExecuteDeleteAsync();
        return NoContent();
    }
}
