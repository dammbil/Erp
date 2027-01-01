using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record LigneMetreSaisie(int PosteId, string? Localisation, decimal Nombre = 1, decimal? Longueur = null, decimal? Largeur = null, decimal? Hauteur = null);
public record AttachementSaisie(DateOnly Date, string? Objet, List<LigneMetreSaisie>? Lignes, string? SignePar = null, string? Notes = null, int Version = 0);

/// <summary>
/// Attachements (constats contradictoires) et métrés : lignes N × L × l × h par poste du bordereau. Les attachements validés
/// donnent les quantités cumulées exécutées reprises dans les situations ; photos et documents via les pièces jointes.
/// </summary>
public partial class BtpService
{
    public async Task<object> Attachements(int chantierId)
    {
        await Autoriser(ActionDroit.Lire);
        await LireChantier(chantierId);
        var l = await db.AttachementsChantier.AsNoTracking().Include(a => a.Lignes).Where(a => a.ChantierId == chantierId).OrderByDescending(a => a.Numero).ToListAsync();
        var ids = l.Select(a => a.Id).ToList();
        var pj = await db.PiecesJointes.AsNoTracking().Where(p => p.Entite == "AttachementChantier" && ids.Contains(p.EntiteId)).GroupBy(p => p.EntiteId)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        return l.Select(a => new
        {
            a.Id, a.Numero, a.Date, a.Objet, a.SignePar, a.Statut, a.Notes, a.MotifAnnulation, a.Version, a.CreePar, a.ValideLe, a.ValidePar,
            PiecesJointes = pj.GetValueOrDefault(a.Id),
            Lignes = a.Lignes.OrderBy(x => x.Ordre).Select(x => new { x.Id, x.PosteId, x.Localisation, x.Nombre, x.Longueur, x.Largeur, x.Hauteur, x.Quantite }),
        });
    }

    /// <summary>Quantités cumulées des attachements validés à une date, par poste.</summary>
    public async Task<object> CumulsMetres(int chantierId, DateOnly? au)
    {
        await Autoriser(ActionDroit.Lire);
        await LireChantier(chantierId);
        var date = au ?? AujourdHui;
        var q = await db.LignesMetre.AsNoTracking()
            .Where(l => db.AttachementsChantier.Any(a => a.Id == l.AttachementId && a.ChantierId == chantierId && a.Statut == StatutAttachement.Valide && a.Date <= date))
            .GroupBy(l => l.PosteId).Select(g => new { PosteId = g.Key, Quantite = g.Sum(l => l.Quantite) }).ToListAsync();
        return q.ToDictionary(x => x.PosteId.ToString(), x => Montant.A3(x.Quantite));
    }

    public async Task<object> EnregistrerAttachement(int chantierId, int? id, AttachementSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c); DateOperation(c, s.Date);
        if (s.Date > AujourdHui) throw new ErreurMetier("Un attachement constate des travaux exécutés : il ne peut pas être daté dans le futur.");
        var lignes = s.Lignes ?? [];
        if (lignes.Count == 0) throw new ErreurMetier("Ajoutez au moins une ligne de métré.");
        if (lignes.Count > 1000) throw new ErreurMetier("1 000 lignes au plus par attachement.");
        var postes = await db.PostesMarche.AsNoTracking().Where(p => p.ChantierId == chantierId).ToDictionaryAsync(p => p.Id);
        var a = id == null ? new AttachementChantier { ChantierId = chantierId, CreePar = acces.Login, Numero = (await db.AttachementsChantier.Where(x => x.ChantierId == chantierId).MaxAsync(x => (int?)x.Numero) ?? 0) + 1 }
            : await db.AttachementsChantier.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id && x.ChantierId == chantierId) ?? throw new ErreurMetier("Attachement introuvable.");
        if (id != null) { Version(s.Version, a.Version); if (a.Statut != StatutAttachement.Brouillon) throw new ErreurMetier("Seul un attachement en brouillon se modifie."); a.Version++; }
        a.Date = s.Date; a.Objet = Obligatoire(s.Objet, 300, "L'objet de l'attachement"); a.SignePar = Texte(s.SignePar, 200, "Le signataire"); a.Notes = Texte(s.Notes, 2000, "Notes");
        db.LignesMetre.RemoveRange(a.Lignes);
        a.Lignes = lignes.Select((x, i) =>
        {
            if (!postes.TryGetValue(x.PosteId, out var p)) throw new ErreurMetier($"Ligne {i + 1} : poste introuvable dans le bordereau du chantier.");
            decimal quantite;
            try { quantite = BtpCalculs.QuantiteMetre(x.Nombre, x.Longueur, x.Largeur, x.Hauteur); }
            catch (ErreurBtp e) { throw new ErreurMetier($"Ligne {i + 1} (poste {p.Numero}) : {e.Message}"); }
            foreach (var v in new[] { x.Nombre, x.Longueur ?? 0, x.Largeur ?? 0, x.Hauteur ?? 0 })
                if (Montant.A3(v) != v || Math.Abs(v) > 1_000_000) throw new ErreurMetier($"Ligne {i + 1} : trois décimales au maximum.");
            return new LigneMetre { Ordre = i, PosteId = x.PosteId, Localisation = Texte(x.Localisation, 200, "La localisation"), Nombre = x.Nombre, Longueur = x.Longueur, Largeur = x.Largeur, Hauteur = x.Hauteur, Quantite = quantite };
        }).ToList();
        foreach (var g in a.Lignes.GroupBy(l => l.PosteId))
            if (g.Sum(l => l.Quantite) < 0) throw new ErreurMetier($"Poste {postes[g.Key].Numero} : le métré de l'attachement est négatif.");
        if (id == null) db.AttachementsChantier.Add(a);
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { a.Id, a.Numero, a.Version };
    }

    /// <summary>Validation : le cumul métré de chaque poste ne dépasse pas sa quantité au marché (sinon avenant ou travaux supplémentaires).</summary>
    public async Task<object> ValiderAttachement(int chantierId, int id, VersionBtp s)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        var a = await db.AttachementsChantier.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id && x.ChantierId == chantierId) ?? throw new ErreurMetier("Attachement introuvable.");
        if (a.Statut == StatutAttachement.Valide) return new { a.Id, a.Version };
        Version(s.Version, a.Version);
        if (a.Statut != StatutAttachement.Brouillon) throw new ErreurMetier("Cet attachement ne peut plus être validé.");
        DateOperation(c, a.Date, true);
        var postesIds = a.Lignes.Select(l => l.PosteId).Distinct().ToList();
        var postes = await db.PostesMarche.AsNoTracking().Where(p => postesIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var deja = await db.LignesMetre.AsNoTracking().Where(l => postesIds.Contains(l.PosteId) && db.AttachementsChantier.Any(x => x.Id == l.AttachementId && x.Statut == StatutAttachement.Valide))
            .GroupBy(l => l.PosteId).Select(g => new { g.Key, Q = g.Sum(l => l.Quantite) }).ToDictionaryAsync(x => x.Key, x => x.Q);
        foreach (var g in a.Lignes.GroupBy(l => l.PosteId))
        {
            var p = postes[g.Key]; var cumul = deja.GetValueOrDefault(g.Key) + g.Sum(l => l.Quantite);
            if (cumul > p.QuantiteMarche) throw new ErreurMetier($"Poste {p.Numero} : le métré cumulé ({cumul:0.###} {p.Unite}) dépasse la quantité du marché ({p.QuantiteMarche:0.###}). Passez un avenant.");
        }
        a.Statut = StatutAttachement.Valide; a.ValideLe = DateTime.UtcNow; a.ValidePar = acces.Login; a.Version++;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { a.Id, a.Version };
    }

    /// <summary>Annulation motivée ; refusée pour un attachement validé déjà couvert par une situation validée (date ≤ arrêté de la situation).</summary>
    public async Task<object> AnnulerAttachement(int chantierId, int id, AnnulationBtp s)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        var a = await db.AttachementsChantier.FirstOrDefaultAsync(x => x.Id == id && x.ChantierId == chantierId) ?? throw new ErreurMetier("Attachement introuvable.");
        if (a.Statut == StatutAttachement.Annule) return new { a.Id, a.Version };
        Version(s.Version, a.Version);
        if (a.Statut == StatutAttachement.Valide && await db.SituationsTravaux.AnyAsync(x => x.ChantierId == chantierId && x.Statut == StatutSituation.Validee && x.Au >= a.Date))
            throw new ErreurMetier("Cet attachement est couvert par une situation validée : il ne s'annule plus.");
        a.MotifAnnulation = Obligatoire(s.Motif, 1000, "Le motif d'annulation"); a.Statut = StatutAttachement.Annule; a.Version++;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { a.Id, a.Version };
    }

    /// <summary>Photothèque du chantier : images jointes au dossier, au journal, aux réserves et aux attachements, les plus récentes d'abord.</summary>
    public async Task<object> Photos(int chantierId)
    {
        await Autoriser(ActionDroit.Lire);
        await LireChantier(chantierId);
        var journal = await db.JournalChantier.AsNoTracking().Where(j => j.ChantierId == chantierId).Select(j => new { j.Id, j.Date }).ToDictionaryAsync(j => j.Id, j => j.Date);
        var reserves = await db.ReservesChantier.AsNoTracking().Where(r => r.ChantierId == chantierId).Select(r => new { r.Id, r.Description }).ToDictionaryAsync(r => r.Id, r => r.Description);
        var attach = await db.AttachementsChantier.AsNoTracking().Where(r => r.ChantierId == chantierId).Select(r => new { r.Id, r.Numero }).ToDictionaryAsync(r => r.Id, r => r.Numero);
        var jIds = journal.Keys.ToList(); var rIds = reserves.Keys.ToList(); var aIds = attach.Keys.ToList();
        var l = await db.PiecesJointes.AsNoTracking().Where(p => p.TypeMime.StartsWith("image/") && (
                (p.Entite == "Chantier" && p.EntiteId == chantierId) || (p.Entite == "JournalChantier" && jIds.Contains(p.EntiteId))
                || (p.Entite == "ReserveChantier" && rIds.Contains(p.EntiteId)) || (p.Entite == "AttachementChantier" && aIds.Contains(p.EntiteId))))
            .OrderByDescending(p => p.AjouteLe).Take(500).Select(p => new { p.Id, p.Entite, p.EntiteId, p.NomFichier, p.AjouteLe, p.AjoutePar }).ToListAsync();
        return l.Select(p => new
        {
            p.Id, p.Entite, p.EntiteId, p.NomFichier, p.AjouteLe, p.AjoutePar,
            Detail = p.Entite switch
            {
                "JournalChantier" => journal[p.EntiteId].ToString("yyyy-MM-dd"),
                "ReserveChantier" => reserves[p.EntiteId].Length > 60 ? reserves[p.EntiteId][..60] + "…" : reserves[p.EntiteId],
                "AttachementChantier" => attach[p.EntiteId].ToString(),
                _ => null,
            },
        });
    }
}
