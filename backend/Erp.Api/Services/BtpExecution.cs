using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record DelaiChantierSaisie(int Version, int DelaiContractuelJours);
public record OrdreServiceSaisie(TypeOrdreService Type, DateOnly Date, string? Objet, int JoursProlongation = 0, string? Notes = null);
public record TermeRevisionSaisie(int IndexPrixId, decimal Coefficient);
public record RevisionChantierSaisie(int Version, bool Active, decimal PartFixe, DateOnly? MoisBase, List<TermeRevisionSaisie>? Termes);
public record IndexPrixSaisie(string? Code, string? Libelle, bool Actif = true);
public record ValeurIndexSaisie(DateOnly Mois, decimal Valeur);

/// <summary>
/// Exécution du marché : ordres de service (démarrage, arrêt, reprise, prolongation) et délai contractuel, qui fixent la fin
/// contractuelle et les pénalités de retard ; révision des prix par formule paramétrique et index mensuels, appliquée aux situations.
/// </summary>
public partial class BtpService
{
    static DateOnly Mois(DateOnly d) => new(d.Year, d.Month, 1);

    async Task<List<OrdreServiceChantier>> Ordres(int chantierId) =>
        await db.OrdresServiceChantier.AsNoTracking().Where(o => o.ChantierId == chantierId).OrderBy(o => o.Numero).ToListAsync();

    /// <summary>Délais du chantier à une date : fin contractuelle d'après le délai et les ordres de service.</summary>
    async Task<DelaisChantier> DelaisDe(Chantier c, DateOnly au)
    {
        var ordres = await Ordres(c.Id);
        try { return BtpCalculs.Delais(c.DateDebut, c.DateFinPrevue, c.DelaiContractuelJours, ordres.Select(o => new OrdreDelai(o.Type, o.Date, o.JoursProlongation)), au); }
        catch (ErreurBtp e) { throw new ErreurMetier(e.Message); }
    }

    /// <summary>
    /// Coefficient de révision du mois d'exécution : I0 au mois de base (obligatoire), In au mois de la période ;
    /// à défaut de valeur publiée pour ce mois, la dernière connue est retenue et la révision est provisoire.
    /// </summary>
    async Task<(decimal K, bool Provisoire)> CoefficientDuMois(Chantier c, DateOnly au)
    {
        if (!c.RevisionActive) return (1, false);
        if (c.RevisionMoisBase == null) throw new ErreurMetier("Révision des prix : indiquez le mois de base (mois de remise de l'offre) dans l'onglet Délais et révision.");
        var termes = await db.TermesRevision.AsNoTracking().Include(t => t.Index).Where(t => t.ChantierId == c.Id).ToListAsync();
        var ids = termes.Select(t => t.IndexPrixId).ToList();
        var valeurs = await db.ValeursIndexPrix.AsNoTracking().Where(v => ids.Contains(v.IndexPrixId)).ToListAsync();
        var mBase = Mois(c.RevisionMoisBase.Value); var mExec = Mois(au); var provisoire = false;
        var entree = termes.Select(t =>
        {
            var duIndex = valeurs.Where(v => v.IndexPrixId == t.IndexPrixId).ToList();
            var i0 = duIndex.FirstOrDefault(v => v.Mois == mBase)?.Valeur
                ?? throw new ErreurMetier($"Révision des prix : valeur de l'index {t.Index!.Code} manquante pour le mois de base ({mBase:MM/yyyy}).");
            var iN = duIndex.FirstOrDefault(v => v.Mois == mExec);
            if (iN == null)
            {
                iN = duIndex.Where(v => v.Mois < mExec).OrderByDescending(v => v.Mois).FirstOrDefault()
                    ?? throw new ErreurMetier($"Révision des prix : aucune valeur de l'index {t.Index!.Code} jusqu'au mois {mExec:MM/yyyy}.");
                provisoire = true;
            }
            return new TermeIndex(t.Index!.Code, t.Coefficient, i0, iN.Valeur);
        }).ToList();
        try { return (BtpCalculs.CoefficientRevision(c.RevisionPartFixe, entree), provisoire); }
        catch (ErreurBtp e) { throw new ErreurMetier(e.Message); }
    }

    // ───────────── Lecture ─────────────

    /// <summary>Délais (ordres de service, fin contractuelle, retard, pénalités encourues) et formule de révision du chantier.</summary>
    public async Task<object> Execution(int id)
    {
        await Autoriser(ActionDroit.Lire);
        var c = await LireChantier(id);
        var ordres = await Ordres(id);
        var delais = await DelaisDe(c, AujourdHui);
        var termes = await db.TermesRevision.AsNoTracking().Include(t => t.Index).Where(t => t.ChantierId == id).OrderBy(t => t.Index!.Code).ToListAsync();
        var ids = termes.Select(t => t.IndexPrixId).ToList();
        var valeurs = await db.ValeursIndexPrix.AsNoTracking().Where(v => ids.Contains(v.IndexPrixId)).ToListAsync();
        var mBase = c.RevisionMoisBase == null ? (DateOnly?)null : Mois(c.RevisionMoisBase.Value);
        var penalites = BtpCalculs.PenalitesCumulees(delais.FinContractuelle, AujourdHui, c.PenaliteJourHt, c.PenalitePlafondPct, c.MontantMarcheHt);
        (decimal K, bool Provisoire)? kCourant = null; string? erreurRevision = null;
        if (c.RevisionActive) try { kCourant = await CoefficientDuMois(c, AujourdHui); } catch (ErreurMetier e) { erreurRevision = e.Message; }
        return new
        {
            c.Id, c.Version, c.Statut, c.DateDebut, c.DateFinPrevue, c.DelaiContractuelJours, c.PenaliteJourHt, c.PenalitePlafondPct, c.MontantMarcheHt,
            Delais = delais, PenalitesEncouruesHt = penalites,
            Ordres = ordres.Select(o => new { o.Id, o.Numero, o.Type, o.Date, o.Objet, o.JoursProlongation, o.Notes, o.CreePar, o.CreeLe }),
            Revision = new
            {
                Active = c.RevisionActive, PartFixe = c.RevisionPartFixe, MoisBase = mBase,
                Termes = termes.Select(t => new
                {
                    t.IndexPrixId, t.Index!.Code, t.Index.Libelle, t.Coefficient,
                    I0 = mBase == null ? null : valeurs.FirstOrDefault(v => v.IndexPrixId == t.IndexPrixId && v.Mois == mBase)?.Valeur,
                    Dernier = valeurs.Where(v => v.IndexPrixId == t.IndexPrixId).OrderByDescending(v => v.Mois).Select(v => new { v.Mois, v.Valeur }).FirstOrDefault(),
                }),
                CoefficientCourant = kCourant?.K, Provisoire = kCourant?.Provisoire ?? false, Erreur = erreurRevision,
            },
            Index = await db.IndexPrix.AsNoTracking().Where(i => i.Actif).OrderBy(i => i.Code).Select(i => new { i.Id, i.Code, i.Libelle }).ToListAsync(),
        };
    }

    // ───────────── Délai et ordres de service ─────────────

    public async Task<object> EnregistrerDelai(int id, DelaiChantierSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        if (s.DelaiContractuelJours is < 0 or > 3650) throw new ErreurMetier("Le délai contractuel est compris entre 0 et 3 650 jours.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(id); Modifiable(c); Version(s.Version, c.Version);
        c.DelaiContractuelJours = s.DelaiContractuelJours;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { c.Id, c.Version };
    }

    /// <summary>
    /// Nouvel ordre de service, contrôlé dans l'enchaînement existant. Le démarrage fait passer un chantier planifié en cours,
    /// l'arrêt le suspend et la reprise le relance.
    /// </summary>
    public async Task<object> CreerOrdreService(int id, OrdreServiceSaisie s)
    {
        await Autoriser(ActionDroit.Creer);
        if (!Enum.IsDefined(s.Type)) throw new ErreurMetier("Type d'ordre de service inconnu.");
        if (s.Date.Year is < 2000 or > 2199) throw new ErreurMetier("Date d'ordre de service invalide.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(id); Modifiable(c);
        if (s.Date < c.DateDebut.AddYears(-1)) throw new ErreurMetier("La date de l'ordre de service précède de plus d'un an le début du chantier.");
        var ordres = await Ordres(id);
        var objet = Texte(s.Objet, 500, "L'objet") ?? s.Type switch
        {
            TypeOrdreService.Demarrage => "Ordre de commencer les travaux", TypeOrdreService.Arret => "Ordre d'arrêt des travaux",
            TypeOrdreService.Reprise => "Ordre de reprise des travaux", TypeOrdreService.Prolongation => $"Prolongation du délai de {s.JoursProlongation} jour(s)",
            _ => throw new ErreurMetier("L'objet de l'ordre de service est obligatoire."),
        };
        try { BtpCalculs.VerifierOrdres(ordres.Select(o => new OrdreDelai(o.Type, o.Date, o.JoursProlongation)).Append(new OrdreDelai(s.Type, s.Date, s.JoursProlongation)).ToList()); }
        catch (ErreurBtp e) { throw new ErreurMetier(e.Message); }
        var os = new OrdreServiceChantier
        {
            ChantierId = id, Numero = (ordres.Max(o => (int?)o.Numero) ?? 0) + 1, Type = s.Type, Date = s.Date, Objet = objet,
            JoursProlongation = s.JoursProlongation, Notes = Texte(s.Notes, 2000, "Notes"), CreePar = acces.Login,
        };
        db.OrdresServiceChantier.Add(os);
        // État du chantier suivant l'ordre (transitions déjà autorisées par ailleurs)
        var cible = (s.Type, c.Statut) switch
        {
            (TypeOrdreService.Demarrage, StatutChantier.Planifie) => StatutChantier.EnCours,
            (TypeOrdreService.Arret, StatutChantier.EnCours) => StatutChantier.Suspendu,
            (TypeOrdreService.Reprise, StatutChantier.Suspendu) => StatutChantier.EnCours,
            _ => (StatutChantier?)null,
        };
        if (cible != null) c.Statut = cible.Value;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync();
        return new { os.Id, os.Numero, c.Version, Statut = c.Statut };
    }

    /// <summary>Seul le dernier ordre de service se supprime (correction d'une saisie), pour garder l'enchaînement cohérent.</summary>
    public async Task<object> SupprimerOrdreService(int id, int ordreId)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(id); Modifiable(c);
        var dernier = await db.OrdresServiceChantier.Where(o => o.ChantierId == id).OrderByDescending(o => o.Numero).FirstOrDefaultAsync();
        if (dernier == null || dernier.Id != ordreId) throw new ErreurMetier("Seul le dernier ordre de service se supprime.");
        db.OrdresServiceChantier.Remove(dernier);
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { Id = ordreId, Supprime = true, c.Version };
    }

    // ───────────── Révision des prix ─────────────

    public async Task<object> EnregistrerRevision(int id, RevisionChantierSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        var termes = s.Termes ?? [];
        if (s.Active)
        {
            if (s.MoisBase == null) throw new ErreurMetier("Indiquez le mois de base de la révision (mois de remise de l'offre).");
            if (termes.Select(t => t.IndexPrixId).Distinct().Count() != termes.Count) throw new ErreurMetier("Chaque index ne figure qu'une fois dans la formule.");
            var ids = termes.Select(t => t.IndexPrixId).ToList();
            if (await db.IndexPrix.CountAsync(i => ids.Contains(i.Id)) != ids.Count) throw new ErreurMetier("Index de prix introuvable.");
            try { BtpCalculs.CoefficientRevision(s.PartFixe, termes.Select(t => new TermeIndex("", t.Coefficient, 1, 1)).ToList()); }
            catch (ErreurBtp e) { throw new ErreurMetier(e.Message); }
        }
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(id); Modifiable(c); Version(s.Version, c.Version);
        if (await db.SituationsTravaux.AnyAsync(x => x.ChantierId == id && x.Statut == StatutSituation.Validee && x.RevisionHt != 0))
            throw new ErreurMetier("Des situations validées comportent une révision : la formule ne se change plus.");
        c.RevisionActive = s.Active; c.RevisionPartFixe = Math.Round(s.PartFixe, 4);
        c.RevisionMoisBase = s.MoisBase == null ? null : Mois(s.MoisBase.Value);
        db.TermesRevision.RemoveRange(await db.TermesRevision.Where(t => t.ChantierId == id).ToListAsync());
        foreach (var t in termes) db.TermesRevision.Add(new TermeRevision { ChantierId = id, IndexPrixId = t.IndexPrixId, Coefficient = Math.Round(t.Coefficient, 4) });
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { c.Id, c.Version };
    }

    // ───────────── Index de prix ─────────────

    public async Task<object> Indices()
    {
        await Autoriser(ActionDroit.Lire);
        return await db.IndexPrix.AsNoTracking().OrderBy(i => i.Code).Select(i => new
        {
            i.Id, i.Code, i.Libelle, i.Actif,
            Valeurs = i.Valeurs.OrderByDescending(v => v.Mois).Take(36).Select(v => new { v.Id, v.Mois, v.Valeur }).ToList(),
            Utilise = db.TermesRevision.Count(t => t.IndexPrixId == i.Id),
        }).ToListAsync();
    }

    public async Task<object> EnregistrerIndex(int? id, IndexPrixSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        var code = Obligatoire(s.Code, 20, "Le code de l'index").ToUpperInvariant();
        var libelle = Obligatoire(s.Libelle, 200, "Le libellé de l'index");
        if (await db.IndexPrix.AnyAsync(i => i.Code == code && i.Id != id)) throw new ErreurMetier($"L'index {code} existe déjà.");
        var x = id == null ? new IndexPrix() : await db.IndexPrix.FindAsync(id.Value) ?? throw new ErreurMetier("Index introuvable.");
        x.Code = code; x.Libelle = libelle; x.Actif = s.Actif;
        if (id == null) db.IndexPrix.Add(x);
        await db.SaveChangesAsync(); return new { x.Id, x.Code };
    }

    /// <summary>Valeur mensuelle d'un index (création ou correction du mois).</summary>
    public async Task<object> EnregistrerValeurIndex(int indexId, ValeurIndexSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        if (s.Valeur <= 0 || Math.Round(s.Valeur, 4) != s.Valeur) throw new ErreurMetier("La valeur de l'index est positive, quatre décimales au maximum.");
        if (!await db.IndexPrix.AnyAsync(i => i.Id == indexId)) throw new ErreurMetier("Index introuvable.");
        var mois = Mois(s.Mois);
        var v = await db.ValeursIndexPrix.FirstOrDefaultAsync(x => x.IndexPrixId == indexId && x.Mois == mois);
        if (v == null) db.ValeursIndexPrix.Add(v = new ValeurIndexPrix { IndexPrixId = indexId, Mois = mois });
        v.Valeur = s.Valeur;
        await db.SaveChangesAsync(); return new { v.Id, v.Mois, v.Valeur };
    }

    public async Task<object> SupprimerValeurIndex(int indexId, int valeurId)
    {
        await Autoriser(ActionDroit.Supprimer);
        var v = await db.ValeursIndexPrix.FirstOrDefaultAsync(x => x.Id == valeurId && x.IndexPrixId == indexId) ?? throw new ErreurMetier("Valeur introuvable.");
        db.ValeursIndexPrix.Remove(v); await db.SaveChangesAsync(); return new { Id = valeurId, Supprime = true };
    }
}
