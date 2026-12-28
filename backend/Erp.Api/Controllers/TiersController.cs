using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record RolesTier(bool Client, bool Fournisseur, bool Prospect);

[ApiController]
[Route("api/tiers")]
[Module(Modules.Tiers)]
public class TiersController(ErpDbContext db, TierService service) : ControllerBase
{
    /// <param name="type">client | fournisseur | prospect</param>
    [LectureLibre, HttpGet]
    public async Task<object> Liste(string? q, string? type, bool? actif, int page = 1, int taille = 50,
        string? code = null, string? ville = null, string? gouvernorat = null, bool? bloque = null, bool? soumisRetenue = null)
    {
        var r = db.Tiers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.Trim().ToLower();
            r = r.Where(t => t.RaisonSociale.ToLower().Contains(s) || t.Code.ToLower().Contains(s) || (t.NomCommercial ?? "").ToLower().Contains(s)
                             || (t.MatriculeFiscal ?? "").ToLower().Contains(s) || (t.Telephone ?? "").Contains(s) || (t.Email ?? "").ToLower().Contains(s));
        }
        r = type switch
        {
            "client" => r.Where(t => t.EstClient),
            "clientOuProspect" => r.Where(t => t.EstClient || t.EstProspect),
            "multi" => r.Where(t => (t.EstClient ? 1 : 0) + (t.EstFournisseur ? 1 : 0) + (t.EstProspect ? 1 : 0) > 1),
            "fournisseur" => r.Where(t => t.EstFournisseur),
            "prospect" => r.Where(t => t.EstProspect),
            _ => r
        };
        if (actif != null) r = r.Where(t => t.Actif == actif);
        if (!string.IsNullOrWhiteSpace(code)) { var c = code.Trim().ToLower(); r = r.Where(t => t.Code.ToLower().Contains(c)); }
        if (!string.IsNullOrWhiteSpace(ville)) { var v = ville.Trim().ToLower(); r = r.Where(t => (t.Ville ?? "").ToLower().Contains(v)); }
        if (!string.IsNullOrWhiteSpace(gouvernorat)) { var g = gouvernorat.Trim().ToLower(); r = r.Where(t => (t.Gouvernorat ?? "").ToLower().Contains(g)); }
        if (bloque != null) r = r.Where(t => t.Bloque == bloque);
        if (soumisRetenue != null) r = r.Where(t => t.SoumisRetenue == soumisRetenue);
        var total = await r.CountAsync();
        var items = await r.OrderBy(t => t.RaisonSociale).Skip((page - 1) * taille).Take(taille)
            .Select(t => new
            {
                t.Id, t.Code, t.RaisonSociale, t.Prenom, t.EstClient, t.EstFournisseur, t.EstProspect,
                t.MatriculeFiscal, t.Identifiant, t.Ville, t.Telephone, t.Email, t.Actif, t.Bloque, t.PlafondEncours, t.TimbreAchat, t.ModePaiementId,
                ExonereTimbre = !t.SoumisTimbre || (t.RegimeFiscal != null && t.RegimeFiscal.ExonereTimbre)
            }).ToListAsync();
        return new { total, items };
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<object>> Lire(int id)
    {
        var t = await db.Tiers.AsNoTracking().Include(x => x.Contacts).Include(x => x.Comptes).ThenInclude(c => c.Banque)
            .Include(x => x.FormeJuridique).Include(x => x.RegimeFiscal).Include(x => x.TauxRetenue).Include(x => x.TauxRetenueAchat)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return NotFound();
        return new { tier = t, encours = await service.Encours(id, t.PlafondEncours) };
    }

    [HttpPost]
    public async Task<Tier> Creer(Tier t) => await service.Creer(t);

    /// <summary>Tiers déjà enregistrés avec le même matricule fiscal / identifiant (contrôle à la saisie).</summary>
    [LectureLibre, HttpGet("doublons")]
    public async Task<object> Doublons(TypeIdentifiant typeIdentifiant, string? matriculeFiscal, string? identifiant, int id = 0) =>
        (await service.Doublons(new Tier { Id = id, TypeIdentifiant = typeIdentifiant, MatriculeFiscal = matriculeFiscal, Identifiant = identifiant })).Select(d => new
    {
        d.Id, d.Code, Nom = d.NomComplet, d.EstClient, d.EstFournisseur, d.EstProspect, d.Actif
    });

    /// <summary>Ajoute ou retire un rôle sans repasser par toute la fiche (ex. « Convertir en client », « Ajouter le rôle fournisseur »).</summary>
    [HttpPost("{id:int}/roles")]
    public async Task<Tier> Roles(int id, RolesTier r)
    {
        var t = await db.Tiers.AsNoTracking().Include(x => x.Contacts).Include(x => x.Comptes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Tiers introuvable.");
        t.EstClient = r.Client; t.EstFournisseur = r.Fournisseur; t.EstProspect = r.Prospect;
        return await service.Modifier(id, t);
    }

    [HttpPut("{id:int}")]
    public async Task<Tier> Modifier(int id, Tier t) => await service.Modifier(id, t);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        var t = await db.Tiers.FindAsync(id);
        if (t == null) return NotFound();
        if (await db.Documents.AnyAsync(d => d.TierId == id) || await db.Reglements.AnyAsync(r => r.TierId == id)
            || await db.FacturesAchat.AnyAsync(f => f.FournisseurId == id) || await db.Receptions.AnyAsync(r => r.FournisseurId == id)
            || await db.BonsCommande.AnyAsync(b => b.FournisseurId == id) || await db.PaiementsFournisseur.AnyAsync(p => p.FournisseurId == id)
            || await db.ContratsLocation.AnyAsync(c => c.TierId == id) || await db.TicketsPos.AnyAsync(x => x.TierId == id)
            || await db.Traites.AnyAsync(x => x.TierId == id) || await db.BonsStock.AnyAsync(b => b.TierId == id)
            || await db.MouvementsCaisse.AnyAsync(m => m.TierId == id) || await db.Parametres.AnyAsync(p => p.PosClientId == id))
        {
            t.Actif = false;
            await db.SaveChangesAsync();
            return Ok(new { message = "Ce tiers a des pièces (ventes, achats, règlements, traites, tickets, locations, caisse…) : il a été désactivé au lieu d'être supprimé." });
        }
        db.Tiers.Remove(t);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [LectureLibre, HttpGet("{id:int}/encours")]
    public async Task<ActionResult<EncoursTier>> Encours(int id)
    {
        var t = await db.Tiers.FindAsync(id);
        return t == null ? NotFound() : await service.Encours(id, t.PlafondEncours);
    }

    /// <summary>Relevé : factures, avoirs, règlements.</summary>
    [HttpGet("{id:int}/releve")]
    public async Task<object> Releve(int id) => new
    {
        documents = await db.Documents.AsNoTracking().Where(d => d.TierId == id && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir)
                && d.Statut != StatutDocument.Brouillon)
            .OrderBy(d => d.Date).Select(d => new { d.Id, d.Type, d.Numero, d.Date, d.DateEcheance, d.TotalTtc, d.MontantRegle, d.Statut })
            .ToListAsync(),
        // factures de tickets de caisse : réglées au comptoir (crédit du montant réglé)
        tickets = await db.Documents.AsNoTracking().Where(d => d.TierId == id && d.TicketPosId != null && d.MontantRegle != 0)
            .Join(db.TicketsPos, d => d.TicketPosId, t => t.Id, (d, t) => new { d.Date, Facture = d.Numero, Ticket = t.Numero, d.MontantRegle })
            .ToListAsync(),
        reglements = await db.Reglements.AsNoTracking().Where(r => r.TierId == id).OrderBy(r => r.Date)
            .Select(r => new { r.Id, r.Numero, r.Date, r.Montant, r.MontantRetenue, Mode = r.ModePaiement!.Libelle, r.Reference })
            .ToListAsync(),
        // Chèques revenus impayés (débit à la date de l'impayé) et représentés (crédit à la date de représentation)
        impayes = await db.LignesBordereau.AsNoTracking()
            .Where(l => l.ReglementId != null && l.DateImpaye != null && db.Reglements.Any(r => r.Id == l.ReglementId && r.TierId == id))
            .Select(l => new { l.Id, l.Numero, l.Montant, l.DateImpaye, l.MotifImpaye, l.Etat, l.DateSuite,
                Bordereau = db.Bordereaux.Where(b => b.Id == l.BordereauId).Select(b => b.Numero).First() })
            .ToListAsync()
    };

    // --- Prix spécifiques par client ------------------------------------------
    [HttpGet("{id:int}/prix")]
    public Task<List<PrixTier>> Prix(int id) =>
        db.PrixTiers.AsNoTracking().Include(p => p.Article).Where(p => p.TierId == id).OrderBy(p => p.Article!.Code).ToListAsync();

    [HttpPost("{id:int}/prix")]
    public async Task<PrixTier> AjouterPrix(int id, PrixTier p)
    {
        p.Id = 0; p.TierId = id; p.Tier = null; p.Article = null;
        db.PrixTiers.Add(p);
        await db.SaveChangesAsync();
        return p;
    }

    [HttpPut("{id:int}/prix/{prixId:int}")]
    public async Task<ActionResult<PrixTier>> ModifierPrix(int id, int prixId, PrixTier p)
    {
        var ex = await db.PrixTiers.FirstOrDefaultAsync(x => x.Id == prixId && x.TierId == id);
        if (ex == null) return NotFound();
        p.Id = prixId; p.TierId = id;
        db.Entry(ex).CurrentValues.SetValues(p);
        await db.SaveChangesAsync();
        return ex;
    }

    [HttpDelete("{id:int}/prix/{prixId:int}")]
    public async Task<IActionResult> SupprimerPrix(int id, int prixId)
    {
        await db.PrixTiers.Where(x => x.Id == prixId && x.TierId == id).ExecuteDeleteAsync();
        return NoContent();
    }

    /// <summary>Listes de saisie de la fiche tiers : pays, gouvernorats et villes (pays couverts), civilités et fonctions des contacts.</summary>
    [LectureLibre, HttpGet("referentiel")]
    public object Referentiel() => new
    {
        Pays = Coordonnees.Pays.Select(p => new { p.Code, p.Nom }),
        Geographie = Coordonnees.Geographie.ToDictionary(g => g.Key, g => g.Value.Select(x => new { x.Nom, x.Villes })),
        Coordonnees.Civilites,
        Coordonnees.Fonctions,
    };

    [LectureLibre, HttpGet("verifier-mf")]
    public object VerifierMf(string mf, string? pays = "JO") => new
    {
        valide = Validateurs.IdentifiantFiscalValide(mf, pays),
        normalise = Validateurs.NormaliserIdentifiantFiscal(mf, pays),
        erreur = Validateurs.ErreurIdentifiantFiscal(mf, pays)
    };
}
