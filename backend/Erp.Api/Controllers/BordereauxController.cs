using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record BordereauSaisie(TypeBordereau Type, DateOnly Date, int CompteBanqueId, List<int> Ids, string? Notes);
public record CreditSaisie(DateOnly? Date);

/// <summary>
/// Bordereaux de remise en banque des chèques clients et des traites à l'encaissement.
/// Un chèque ou une traite ne figure que sur un bordereau non annulé ; une traite remise passe « remise à l'encaissement »,
/// puis « payée » (avec son règlement) quand le bordereau est crédité.
/// </summary>
[ApiController]
[Route("api/bordereaux")]
[ModuleDynamique]
public class BordereauxController(ErpDbContext db, Droits droits, SequenceService sequences, ReglementService reglements, AccesDepots acces) : ControllerBase
{
    static string ModuleDe(TypeBordereau t) => t == TypeBordereau.Cheques ? Modules.BordereauxCheques : Modules.BordereauxTraites;

    async Task Verifier(TypeBordereau t, ActionDroit a)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (t == TypeBordereau.Cheques ? !p.BordereauChequesActive : !p.BordereauTraitesActive)
            throw new ErreurMetier($"Les bordereaux de {(t == TypeBordereau.Cheques ? "chèques" : "traites")} sont désactivés (Administration › Modules).");
        await droits.Exiger(ModuleDe(t), a);
    }

    IQueryable<int> Remis(TypeBordereau t) => db.LignesBordereau
        .Where(l => db.Bordereaux.Any(b => b.Id == l.BordereauId && b.Statut != StatutBordereau.Annule))
        .Select(l => (t == TypeBordereau.Cheques ? l.ReglementId : l.TraiteId) ?? 0);

    [HttpGet]
    public async Task<object> Liste(TypeBordereau type, DateOnly? du, DateOnly? au, StatutBordereau? statut)
    {
        await Verifier(type, ActionDroit.Lire);
        return await db.Bordereaux.AsNoTracking()
            .Where(b => b.Type == type && (du == null || b.Date >= du) && (au == null || b.Date <= au) && (statut == null || b.Statut == statut))
            .OrderByDescending(b => b.Date).ThenByDescending(b => b.Id).Take(500)
            .Select(b => new { b.Id, b.Numero, b.Date, b.Statut, b.DateCredit, b.Total, b.Nombre, b.Utilisateur, Compte = b.CompteBanque!.Libelle })
            .ToListAsync();
    }

    /// <summary>Chèques (règlements par chèque) ou traites (émises / acceptées) pas encore remis.</summary>
    [HttpGet("disponibles")]
    public async Task<object> Disponibles(TypeBordereau type, DateOnly? echeanceAu)
    {
        await Verifier(type, ActionDroit.Lire);
        var remis = Remis(type);
        if (type == TypeBordereau.Cheques)
            return await db.Reglements.AsNoTracking()
                .Where(r => r.ModePaiement!.Cheque && r.Montant > 0 && !remis.Contains(r.Id) && (echeanceAu == null || (r.DateEcheance ?? r.Date) <= echeanceAu))
                .OrderBy(r => r.DateEcheance ?? r.Date).ThenBy(r => r.Id)
                .Select(r => new { r.Id, Numero = r.Reference ?? r.Numero, Piece = r.Numero, Tireur = r.Tier!.RaisonSociale, Banque = r.Banque == null ? null : r.Banque.Nom,
                    r.Date, DateEcheance = r.DateEcheance ?? r.Date, r.Montant })
                .ToListAsync();
        return await db.Traites.AsNoTracking()
            .Where(t => (t.Statut == StatutTraite.Emise || t.Statut == StatutTraite.Acceptee) && !remis.Contains(t.Id) && (echeanceAu == null || t.DateEcheance <= echeanceAu))
            .OrderBy(t => t.DateEcheance).ThenBy(t => t.Id)
            .Select(t => new { t.Id, t.Numero, Piece = t.Numero, Tireur = t.NomTire, Banque = t.Banque == null ? null : t.Banque.Nom, Date = t.DateCreation, t.DateEcheance, t.Montant, t.Statut })
            .ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<object>> Lire(int id)
    {
        var b = await db.Bordereaux.AsNoTracking().Include(x => x.Lignes).Include(x => x.CompteBanque).ThenInclude(c => c!.Banque).FirstOrDefaultAsync(x => x.Id == id);
        if (b == null) return NotFound();
        await Verifier(b.Type, ActionDroit.Lire);
        return new
        {
            b.Id, b.Numero, b.Type, b.Date, b.Statut, b.DateCredit, b.Total, b.Nombre, b.Notes, b.Utilisateur,
            Compte = new { b.CompteBanque!.Libelle, b.CompteBanque.Rib, b.CompteBanque.Iban, b.CompteBanque.Agence, Banque = b.CompteBanque.Banque?.Nom },
            Lignes = b.Lignes.OrderBy(l => l.Ordre).Select(l => new { l.Numero, l.Tireur, l.Banque, l.Rib, l.DateEcheance, l.Montant, l.ReglementId, l.TraiteId })
        };
    }

    [HttpPost]
    public async Task<object> Creer(BordereauSaisie s)
    {
        await Verifier(s.Type, ActionDroit.Creer);
        var ids = s.Ids.Distinct().ToList();
        if (ids.Count == 0) throw new ErreurMetier(s.Type == TypeBordereau.Cheques ? "Sélectionnez les chèques à remettre." : "Sélectionnez les traites à remettre.");
        if (!await db.ComptesBanque.AnyAsync(c => c.Id == s.CompteBanqueId && c.Actif))
            throw new ErreurMetier("Compte bancaire de la société obligatoire (Paramétrage › Comptes bancaires).");
        var remis = await Remis(s.Type).Where(x => ids.Contains(x)).ToListAsync();
        if (remis.Count > 0) throw new ErreurMetier("Certains éléments figurent déjà sur un bordereau.");
        var b = new BordereauRemise { Type = s.Type, Date = s.Date, CompteBanqueId = s.CompteBanqueId, Notes = s.Notes, Utilisateur = acces.Login };
        var ordre = 0;
        if (s.Type == TypeBordereau.Cheques)
        {
            var regs = await db.Reglements.Include(r => r.Tier).Include(r => r.Banque).Include(r => r.ModePaiement)
                .Where(r => ids.Contains(r.Id)).OrderBy(r => r.DateEcheance ?? r.Date).ThenBy(r => r.Id).ToListAsync();
            if (regs.Count != ids.Count || regs.Any(r => !r.ModePaiement!.Cheque)) throw new ErreurMetier("Seuls les règlements par chèque se remettent sur ce bordereau.");
            foreach (var r in regs)
                b.Lignes.Add(new LigneBordereau
                {
                    Ordre = ++ordre, ReglementId = r.Id, Numero = r.Reference ?? r.Numero, Tireur = r.Tier?.RaisonSociale ?? "",
                    Banque = r.Banque?.Nom, DateEcheance = r.DateEcheance ?? r.Date, Montant = r.Montant
                });
        }
        else
        {
            var traites = await db.Traites.Include(t => t.Banque).Where(t => ids.Contains(t.Id)).OrderBy(t => t.DateEcheance).ThenBy(t => t.Id).ToListAsync();
            if (traites.Count != ids.Count || traites.Any(t => t.Statut is not (StatutTraite.Emise or StatutTraite.Acceptee)))
                throw new ErreurMetier("Seules les traites émises ou acceptées se remettent à l'encaissement.");
            foreach (var t in traites)
            {
                b.Lignes.Add(new LigneBordereau
                {
                    Ordre = ++ordre, TraiteId = t.Id, Numero = t.Numero, Tireur = t.NomTire, Banque = t.Banque?.Nom, Rib = t.RibTire,
                    DateEcheance = t.DateEcheance, Montant = t.Montant, StatutAvant = t.Statut
                });
                t.Statut = StatutTraite.RemiseEncaissement;
            }
        }
        b.Total = b.Lignes.Sum(l => l.Montant);
        b.Nombre = b.Lignes.Count;
        await using var tx = await db.Database.BeginTransactionAsync();
        b.Numero = await sequences.Suivant(s.Type == TypeBordereau.Cheques ? "BRQ" : "BRT", s.Date);
        db.Bordereaux.Add(b);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { b.Id, b.Numero, b.Total, b.Nombre };
    }

    /// <summary>La banque a crédité le compte : les traites remises deviennent payées (règlement créé).</summary>
    [HttpPost("{id:int}/crediter")]
    public async Task<object> Crediter(int id, CreditSaisie s)
    {
        var b = await db.Bordereaux.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Bordereau introuvable.");
        await Verifier(b.Type, ActionDroit.Modifier);
        if (b.Statut != StatutBordereau.Remis) throw new ErreurMetier("Seul un bordereau remis peut être crédité.");
        var payees = 0;
        if (b.Type == TypeBordereau.Traites)
            foreach (var l in b.Lignes.Where(l => l.TraiteId != null))
            {
                var t = await db.Traites.AsNoTracking().FirstAsync(x => x.Id == l.TraiteId);
                if (t.Statut != StatutTraite.RemiseEncaissement) continue;   // impayée ou traitée à part
                await reglements.ChangerStatutTraite(t.Id, StatutTraite.Payee);
                payees++;
            }
        b.Statut = StatutBordereau.Credite;
        b.DateCredit = s.Date ?? DateOnly.FromDateTime(DateTime.Today);
        await db.SaveChangesAsync();
        return new { b.Id, b.Statut, payees };
    }

    [HttpPost("{id:int}/annuler")]
    public async Task<object> Annuler(int id)
    {
        var b = await db.Bordereaux.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Bordereau introuvable.");
        await Verifier(b.Type, ActionDroit.Modifier);
        if (b.Statut != StatutBordereau.Remis) throw new ErreurMetier("Un bordereau crédité ou annulé ne s'annule plus.");
        foreach (var l in b.Lignes.Where(l => l.TraiteId != null))
            if (await db.Traites.FindAsync(l.TraiteId) is { Statut: StatutTraite.RemiseEncaissement } t) t.Statut = l.StatutAvant ?? StatutTraite.Acceptee;
        b.Statut = StatutBordereau.Annule;
        await db.SaveChangesAsync();
        return new { b.Id, b.Statut };
    }
}
