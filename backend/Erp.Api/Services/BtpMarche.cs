using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record ConditionsMarcheSaisie(int Version, int? TauxTvaId, decimal RetenueGarantiePct, decimal AvancePct, decimal PenaliteJourHt, decimal PenalitePlafondPct);
public record PosteMarcheSaisie(string? Numero, string? Designation, string? Unite, decimal QuantiteMarche, decimal PrixUnitaireHt,
    int? LotId = null, int? AvenantId = null, int Version = 0)
{
    /// <summary>Déboursé sec unitaire (étude de prix) ; absent = inchangé.</summary>
    public decimal? DebourseUnitaireHt { get; init; }
    public int? OuvrageId { get; init; }
}
public record AvenantSaisie(DateOnly Date, string? Objet, string? Notes = null, int Version = 0);
public record LigneSituationSaisie(int PosteId, decimal QuantiteCumulee);
public record SituationSaisie(DateOnly Date, DateOnly Au, decimal PenalitesHt, List<LigneSituationSaisie>? Lignes, string? Notes = null, int Version = 0);
public record ReserveSaisie(string? Description, DateOnly ConstateeLe, int? LotId = null, string? Localisation = null, string? Intervenant = null,
    DateOnly? Echeance = null, string? Notes = null, int Version = 0);
public record LeveeReserveSaisie(int Version, DateOnly? Date);
public record CautionSaisie(TypeCautionChantier Type, string? Banque, decimal Montant, DateOnly DateEmission, string? Numero = null,
    DateOnly? DateEcheance = null, string? Notes = null, int Version = 0);
public record RestitutionCautionSaisie(int Version, DateOnly? Date);
public record ReceptionChantierSaisie(int Version, DateOnly? Date, bool AvecReserves = false);

/// <summary>
/// Marché du chantier (bordereau des prix, avenants), situations de travaux facturées au client avec remboursement
/// de l'avance, pénalités et retenue de garantie, réception provisoire / définitive avec réserves, cautions bancaires.
/// </summary>
public partial class BtpService
{
    // ───────────── Lecture ─────────────

    /// <summary>Marché, situations, réception, réserves et cautions du chantier, avec les cumuls de facturation.</summary>
    public async Task<object> Marche(int id)
    {
        await Autoriser(ActionDroit.Lire);
        var c = await LireChantier(id);
        var postes = await db.PostesMarche.AsNoTracking().Where(p => p.ChantierId == id).OrderBy(p => p.Ordre).ThenBy(p => p.Id).ToListAsync();
        var avenants = await db.AvenantsChantier.AsNoTracking().Where(a => a.ChantierId == id).OrderBy(a => a.Numero).ToListAsync();
        var situations = await db.SituationsTravaux.AsNoTracking().Include(s => s.Lignes).Where(s => s.ChantierId == id).OrderBy(s => s.Numero).ToListAsync();
        var docIds = situations.Where(s => s.DocumentId != null).Select(s => s.DocumentId!.Value).Append(c.AvanceDocumentId ?? 0).ToList();
        var docs = await db.Documents.AsNoTracking().Where(d => docIds.Contains(d.Id))
            .Select(d => new { d.Id, d.Numero, d.Statut, d.TotalTtc, d.MontantRegle }).ToDictionaryAsync(d => d.Id);
        var valides = situations.Where(s => s.Statut == StatutSituation.Validee).ToList();
        var tva = c.TauxTvaId == null ? null : await db.TauxTva.AsNoTracking().Where(t => t.Id == c.TauxTvaId).Select(t => new { t.Id, t.Taux }).FirstOrDefaultAsync();
        var precedent = valides.LastOrDefault();
        var dejaRemb = valides.Sum(s => s.RemboursementAvanceHt);
        var dejaPen = valides.Sum(s => s.PenalitesHt);
        var marche = c.MontantMarcheHt;
        var cumul = precedent?.CumulHt ?? 0;
        var delais = await DelaisDe(c, AujourdHui);
        return new
        {
            c.Id, c.Numero, c.Libelle, c.ClientNom, c.Statut, c.Version, c.MontantMarcheHt, c.DateDebut, c.DateFinPrevue,
            c.TauxTvaId, TauxTva = tva?.Taux ?? 0, c.RetenueGarantiePct, c.AvancePct, c.AvanceMontantHt, c.PenaliteJourHt, c.PenalitePlafondPct,
            c.DateReceptionProvisoire, c.ReceptionAvecReserves, c.DateReceptionDefinitive, c.RevisionActive,
            FinContractuelle = delais.FinContractuelle, JoursRetard = delais.JoursRetard,
            Avance = c.AvanceDocumentId == null ? null : docs.GetValueOrDefault(c.AvanceDocumentId.Value),
            Postes = postes, Avenants = avenants.Select(a => new { a.Id, a.Numero, a.Date, a.Objet, a.Notes, a.Version,
                MontantHt = postes.Where(p => p.AvenantId == a.Id).Sum(p => p.MontantHt) }),
            Situations = situations.Select(s => new
            {
                s.Id, s.Numero, s.Date, s.Au, s.Statut, s.CumulHt, s.PrecedentHt, s.TravauxHt, s.RemboursementAvanceHt, s.PenalitesHt, s.NetHt,
                s.CoefficientRevision, s.RevisionHt, s.RevisionProvisoire,
                s.TauxTva, s.TvaMontant, s.Ttc, s.RetenueGarantiePct, s.RetenueGarantie, s.NetAPayer, s.Notes, s.Version, s.ValideeLe, s.ValideePar, s.MotifAnnulation,
                Facture = s.DocumentId == null ? null : docs.GetValueOrDefault(s.DocumentId.Value),
                Lignes = s.Lignes.Select(l => new { l.PosteId, l.QuantiteCumulee, l.QuantitePrecedente, l.PrixUnitaireHt, l.MontantCumuleHt, l.MontantPrecedentHt, l.MontantMoisHt }),
            }),
            Cumuls = new
            {
                MarcheHt = marche, BaseHt = postes.Where(p => p.AvenantId == null).Sum(p => p.MontantHt), AvenantsHt = postes.Where(p => p.AvenantId != null).Sum(p => p.MontantHt),
                ExecuteHt = cumul, ExecutePct = marche > 0 ? Montant.A3(cumul * 100 / marche) : 0, ResteAFacturerHt = Montant.A3(marche - cumul),
                AvanceRembourseeHt = dejaRemb, AvanceRestanteHt = Montant.A3(c.AvanceMontantHt - dejaRemb), PenalitesHt = dejaPen,
                RetenuesGarantie = valides.Sum(s => s.RetenueGarantie), NetFactureTtc = valides.Sum(s => s.Ttc), RevisionHt = valides.Sum(s => s.RevisionHt),
                // Pénalités : retard sur la fin contractuelle (délai + arrêts + prolongations des ordres de service)
                PenalitesProposeesHt = Math.Max(0, Montant.A3(BtpCalculs.PenalitesCumulees(delais.FinContractuelle, AujourdHui, c.PenaliteJourHt, c.PenalitePlafondPct, marche) - dejaPen)),
            },
            Reserves = await db.ReservesChantier.AsNoTracking().Where(r => r.ChantierId == id).OrderBy(r => r.LeveeLe != null).ThenBy(r => r.ConstateeLe).ThenBy(r => r.Id).ToListAsync(),
            Cautions = await db.CautionsChantier.AsNoTracking().Where(k => k.ChantierId == id).OrderBy(k => k.DateEmission).ThenBy(k => k.Id).ToListAsync(),
        };
    }

    // ───────────── Conditions du marché ─────────────

    public async Task<object> Conditions(int id, ConditionsMarcheSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        foreach (var (v, champ) in new[] { (s.RetenueGarantiePct, "La retenue de garantie"), (s.AvancePct, "L'avance"), (s.PenalitePlafondPct, "Le plafond des pénalités") })
            if (v < 0 || v > 100 || Montant.A3(v) != v) throw new ErreurMetier($"{champ} : pourcentage entre 0 et 100.");
        MontantValide(s.PenaliteJourHt, "La pénalité journalière");
        if (s.TauxTvaId != null && !await db.TauxTva.AnyAsync(t => t.Id == s.TauxTvaId)) throw new ErreurMetier("Taux de TVA introuvable.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(id); Modifiable(c); Version(s.Version, c.Version);
        if (c.AvanceDocumentId != null && s.AvancePct != c.AvancePct && await AvanceActive(c))
            throw new ErreurMetier("L'avance est déjà facturée : annulez sa facture avant de changer son pourcentage.");
        if (await db.SituationsTravaux.AnyAsync(x => x.ChantierId == id && x.Statut == StatutSituation.Validee)
            && (s.RetenueGarantiePct != c.RetenueGarantiePct || s.TauxTvaId != c.TauxTvaId))
            throw new ErreurMetier("Des situations sont validées : la TVA et la retenue de garantie du marché ne se changent plus.");
        c.TauxTvaId = s.TauxTvaId; c.RetenueGarantiePct = s.RetenueGarantiePct; c.AvancePct = s.AvancePct;
        c.PenaliteJourHt = s.PenaliteJourHt; c.PenalitePlafondPct = s.PenalitePlafondPct;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { c.Id, c.Version };
    }

    async Task<bool> AvanceActive(Chantier c) => c.AvanceDocumentId != null
        && await db.Documents.AnyAsync(d => d.Id == c.AvanceDocumentId && d.Statut != StatutDocument.Annule);

    // ───────────── Bordereau des prix ─────────────

    /// <summary>Le montant du marché suit le bordereau dès qu'il contient des postes (base + avenants).</summary>
    async Task RecalculerMarche(Chantier c)
    {
        await db.SaveChangesAsync();
        var postes = await db.PostesMarche.Where(p => p.ChantierId == c.Id).Select(p => p.MontantHt).ToListAsync();
        if (postes.Count > 0) c.MontantMarcheHt = Montant.A3(postes.Sum());
    }

    async Task<decimal> QuantiteExecutee(int posteId) =>
        await db.LignesSituation.Where(l => l.PosteId == posteId && db.SituationsTravaux.Any(s => s.Id == l.SituationId && s.Statut == StatutSituation.Validee))
            .Select(l => (decimal?)l.QuantiteCumulee).MaxAsync() ?? 0;

    PosteMarche AppliquerPoste(PosteMarche p, PosteMarcheSaisie s)
    {
        p.Numero = Obligatoire(s.Numero, 20, "Le n° du poste"); p.Designation = Obligatoire(s.Designation, 500, "La désignation du poste");
        p.Unite = Texte(s.Unite, 20, "L'unité") ?? "U";
        if (s.QuantiteMarche < 0 || Montant.A3(s.QuantiteMarche) != s.QuantiteMarche) throw new ErreurMetier($"Poste {p.Numero} : quantité positive, trois décimales au maximum.");
        MontantValide(s.PrixUnitaireHt, $"Poste {p.Numero} : prix unitaire HT");
        p.QuantiteMarche = s.QuantiteMarche; p.PrixUnitaireHt = s.PrixUnitaireHt; p.LotId = s.LotId; p.AvenantId = s.AvenantId;
        p.MontantHt = BtpCalculs.MontantPoste(s.QuantiteMarche, s.PrixUnitaireHt);
        if (s.DebourseUnitaireHt is { } d) { MontantValide(d, $"Poste {p.Numero} : déboursé unitaire HT"); p.DebourseUnitaireHt = d; }
        if (s.OuvrageId != null) p.OuvrageId = s.OuvrageId;
        return p;
    }

    async Task VerifierPosteSaisie(int chantierId, PosteMarcheSaisie s)
    {
        await VerifierLot(chantierId, s.LotId);
        if (s.AvenantId != null && !await db.AvenantsChantier.AnyAsync(a => a.Id == s.AvenantId && a.ChantierId == chantierId))
            throw new ErreurMetier("Cet avenant n'appartient pas au chantier.");
    }

    public async Task<object> EnregistrerPoste(int chantierId, int? id, PosteMarcheSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c); await VerifierPosteSaisie(chantierId, s);
        var p = id == null ? new PosteMarche { ChantierId = chantierId } : await db.PostesMarche.FirstOrDefaultAsync(x => x.Id == id && x.ChantierId == chantierId)
            ?? throw new ErreurMetier("Poste introuvable.");
        if (id != null)
        {
            Version(s.Version, p.Version); p.Version++;
            var execute = await QuantiteExecutee(p.Id);
            if (execute > 0 && s.PrixUnitaireHt != p.PrixUnitaireHt) throw new ErreurMetier($"Poste {p.Numero} déjà situé : son prix unitaire ne se change plus (passez un avenant).");
            if (s.QuantiteMarche < execute) throw new ErreurMetier($"Poste {p.Numero} : {execute} déjà exécuté(s) en situation ; la quantité du marché ne peut pas être inférieure.");
        }
        else p.Ordre = (await db.PostesMarche.Where(x => x.ChantierId == chantierId).MaxAsync(x => (int?)x.Ordre) ?? 0) + 1;
        AppliquerPoste(p, s);
        if (await db.PostesMarche.AnyAsync(x => x.ChantierId == chantierId && x.Numero == p.Numero && x.Id != p.Id))
            throw new ErreurMetier($"Le poste n° {p.Numero} existe déjà.");
        if (id == null) db.PostesMarche.Add(p);
        await RecalculerMarche(c); Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { p.Id, p.Version };
    }

    /// <summary>Import du bordereau (collé depuis Excel) : postes ajoutés, ou mis à jour quand le n° existe et n'est pas encore situé.</summary>
    public async Task<object> ImporterPostes(int chantierId, List<PosteMarcheSaisie> postes)
    {
        await Autoriser(ActionDroit.Creer);
        if (postes.Count == 0 || postes.Count > 2000) throw new ErreurMetier("Collez entre 1 et 2 000 lignes.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        var existants = await db.PostesMarche.Where(x => x.ChantierId == chantierId).ToListAsync();
        var ordre = existants.Count == 0 ? 0 : existants.Max(x => x.Ordre);
        int ajoutes = 0, modifies = 0;
        foreach (var s in postes)
        {
            await VerifierPosteSaisie(chantierId, s);
            var numero = Obligatoire(s.Numero, 20, "Le n° du poste");
            var p = existants.FirstOrDefault(x => x.Numero == numero);
            if (p == null) { p = new PosteMarche { ChantierId = chantierId, Ordre = ++ordre }; db.PostesMarche.Add(p); existants.Add(p); ajoutes++; }
            else
            {
                if (await QuantiteExecutee(p.Id) > 0) throw new ErreurMetier($"Poste {numero} déjà situé : il ne se remplace pas par import.");
                p.Version++; modifies++;
            }
            AppliquerPoste(p, s);
        }
        await RecalculerMarche(c); Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync();
        return new { Ajoutes = ajoutes, Modifies = modifies, c.MontantMarcheHt };
    }

    public async Task<object> SupprimerPoste(int chantierId, int id, int version)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        var p = await db.PostesMarche.FirstOrDefaultAsync(x => x.Id == id && x.ChantierId == chantierId) ?? throw new ErreurMetier("Poste introuvable.");
        Version(version, p.Version);
        if (await db.LignesSituation.AnyAsync(l => l.PosteId == id && db.SituationsTravaux.Any(s => s.Id == l.SituationId && s.Statut != StatutSituation.Annulee)))
            throw new ErreurMetier($"Le poste {p.Numero} figure dans une situation : il ne se supprime plus.");
        if (await db.LignesMetre.AnyAsync(l => l.PosteId == id))
            throw new ErreurMetier($"Le poste {p.Numero} a des lignes de métré dans un attachement : retirez-les d'abord.");
        db.LignesSituation.RemoveRange(db.LignesSituation.Where(l => l.PosteId == id));
        db.PostesMarche.Remove(p);
        await RecalculerMarche(c);
        if (!await db.PostesMarche.AnyAsync(x => x.ChantierId == chantierId && x.Id != id)) c.MontantMarcheHt = 0;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { Id = id, Supprime = true };
    }

    public async Task<object> EnregistrerAvenant(int chantierId, int? id, AvenantSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        if (s.Date < c.DateDebut || s.Date.Year > 2199) throw new ErreurMetier("L'avenant doit suivre le début du chantier.");
        var a = id == null ? new AvenantChantier { ChantierId = chantierId, CreePar = acces.Login } : await db.AvenantsChantier.FirstOrDefaultAsync(x => x.Id == id && x.ChantierId == chantierId)
            ?? throw new ErreurMetier("Avenant introuvable.");
        if (id != null) { Version(s.Version, a.Version); a.Version++; }
        else { a.Numero = (await db.AvenantsChantier.Where(x => x.ChantierId == chantierId).MaxAsync(x => (int?)x.Numero) ?? 0) + 1; db.AvenantsChantier.Add(a); }
        a.Date = s.Date; a.Objet = Obligatoire(s.Objet, 300, "L'objet de l'avenant"); a.Notes = Texte(s.Notes, 4000, "Notes");
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { a.Id, a.Numero, a.Version };
    }

    public async Task<object> SupprimerAvenant(int chantierId, int id, int version)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        var a = await db.AvenantsChantier.FirstOrDefaultAsync(x => x.Id == id && x.ChantierId == chantierId) ?? throw new ErreurMetier("Avenant introuvable.");
        Version(version, a.Version);
        if (await db.PostesMarche.AnyAsync(p => p.AvenantId == id)) throw new ErreurMetier("Supprimez d'abord les postes de cet avenant.");
        db.AvenantsChantier.Remove(a); Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { Id = id, Supprime = true };
    }

    // ───────────── Avance de démarrage ─────────────

    /// <summary>Facture brouillon de l'avance forfaitaire (% du marché) ; elle est remboursée au prorata des situations.</summary>
    public async Task<object> FacturerAvance(int chantierId)
    {
        await Autoriser(ActionDroit.Modifier);
        await droits.Exiger(Modules.Factures, ActionDroit.Creer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        if (c.AvancePct <= 0 || c.MontantMarcheHt <= 0) throw new ErreurMetier("Renseignez le marché et le pourcentage d'avance dans les conditions du marché.");
        if (await AvanceActive(c)) throw new ErreurMetier("L'avance est déjà facturée.");
        if (await db.SituationsTravaux.AnyAsync(s => s.ChantierId == chantierId && s.Statut == StatutSituation.Validee && s.RemboursementAvanceHt != 0))
            throw new ErreurMetier("Des situations ont déjà remboursé une avance : annulez-les d'abord.");
        var montant = Montant.A3(c.MontantMarcheHt * c.AvancePct / 100);
        var f = await documents.Creer(new DocumentSaisie(TypeDocument.Facture, c.ClientId, AujourdHui, null, null, null, c.Numero,
            Tronquer($"{c.Libelle} — avance de démarrage", 200), 0, true,
            $"Avance forfaitaire de démarrage ({c.AvancePct:0.###} % du marché de {c.MontantMarcheHt:N3} HT), remboursée par déduction sur les situations de travaux.", null,
            [new LigneSaisie(null, null, $"Avance forfaitaire de démarrage — {c.AvancePct:0.###} % du marché {c.Numero}", null, 1, montant, 0, c.TauxTvaId)], c.DepotId), acces.Login);
        c.AvanceDocumentId = f.Id; c.AvanceMontantHt = montant;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync();
        return new { c.Id, c.Version, DocumentId = f.Id };
    }

    static string Tronquer(string t, int n) => t.Length > n ? t[..n] : t;

    // ───────────── Situations de travaux ─────────────

    static void SituationPossible(Chantier c)
    {
        Modifiable(c);
        if (c.Statut is not (StatutChantier.EnCours or StatutChantier.Suspendu))
            throw new ErreurMetier("Les situations de travaux s'établissent sur un chantier en cours (ou suspendu).");
    }

    async Task<SituationTravaux?> DerniereValidee(int chantierId, int? avant = null) =>
        await db.SituationsTravaux.AsNoTracking().Include(s => s.Lignes)
            .Where(s => s.ChantierId == chantierId && s.Statut == StatutSituation.Validee && (avant == null || s.Numero < avant))
            .OrderByDescending(s => s.Numero).FirstOrDefaultAsync();

    /// <summary>Recalcule le décompte d'une situation à partir des quantités cumulées saisies et de la situation validée précédente.</summary>
    async Task Calculer(Chantier c, SituationTravaux sit, Dictionary<int, decimal> cumuls)
    {
        var postes = await db.PostesMarche.AsNoTracking().Where(p => p.ChantierId == c.Id).OrderBy(p => p.Ordre).ToListAsync();
        if (postes.Count == 0) throw new ErreurMetier("Établissez d'abord le bordereau des prix du marché (onglet Marché).");
        var prec = await DerniereValidee(c.Id, sit.Numero);
        var precQ = prec?.Lignes.ToDictionary(l => l.PosteId, l => l.QuantiteCumulee) ?? [];
        var valides = await db.SituationsTravaux.AsNoTracking().Where(s => s.ChantierId == c.Id && s.Statut == StatutSituation.Validee && s.Numero < sit.Numero).ToListAsync();
        var avance = await AvanceActive(c) ? c.AvanceMontantHt : 0;
        var tauxTva = c.TauxTvaId == null ? 0 : await db.TauxTva.Where(t => t.Id == c.TauxTvaId).Select(t => t.Taux).FirstAsync();
        var entree = postes.Select(p => new PosteCumul(p.Id, p.Numero, p.QuantiteMarche, p.PrixUnitaireHt,
            cumuls.TryGetValue(p.Id, out var q) ? q : precQ.GetValueOrDefault(p.Id), precQ.GetValueOrDefault(p.Id))).ToList();
        DecompteSituation d;
        var (k, provisoire) = await CoefficientDuMois(c, sit.Au);
        try
        {
            d = BtpCalculs.Decompte(entree, c.MontantMarcheHt, avance, valides.Sum(s => s.RemboursementAvanceHt), sit.PenalitesHt, tauxTva, c.RetenueGarantiePct);
            // Révision des prix sur les travaux du mois (coefficient K du mois de la période)
            var revision = BtpCalculs.RevisionHt(d.TravauxHt, k);
            if (revision != 0) d = BtpCalculs.Decompte(entree, c.MontantMarcheHt, avance, valides.Sum(s => s.RemboursementAvanceHt), sit.PenalitesHt, tauxTva, c.RetenueGarantiePct, revision);
            sit.CoefficientRevision = k; sit.RevisionHt = revision; sit.RevisionProvisoire = c.RevisionActive && provisoire;
        }
        catch (ErreurBtp e) { throw new ErreurMetier(e.Message); }
        db.LignesSituation.RemoveRange(sit.Lignes);
        sit.Lignes = entree.Zip(d.Lignes, (p, l) => new LigneSituation
        {
            PosteId = p.PosteId, QuantiteCumulee = p.QuantiteCumulee, QuantitePrecedente = p.QuantitePrecedente,
            PrixUnitaireHt = p.PrixUnitaireHt, MontantCumuleHt = l.CumulHt, MontantPrecedentHt = l.PrecedentHt, MontantMoisHt = l.MoisHt,
        }).Where(l => l.QuantiteCumulee != 0 || l.QuantitePrecedente != 0).ToList();
        sit.CumulHt = d.CumulHt; sit.PrecedentHt = d.PrecedentHt; sit.TravauxHt = d.TravauxHt; sit.RemboursementAvanceHt = d.RemboursementAvanceHt;
        sit.PenalitesHt = d.PenalitesHt; sit.NetHt = d.NetHt; sit.TauxTva = tauxTva; sit.TvaMontant = d.Tva; sit.Ttc = d.Ttc;
        sit.RetenueGarantiePct = c.RetenueGarantiePct; sit.RetenueGarantie = d.RetenueGarantie; sit.NetAPayer = d.NetAPayer;
    }

    void DatesSituation(Chantier c, SituationSaisie s)
    {
        if (s.Au < c.DateDebut || s.Date < s.Au || s.Date.Year > 2199)
            throw new ErreurMetier("La période arrêtée doit suivre le début du chantier, et la situation être datée du jour de l'arrêté ou après.");
        MontantValide(s.PenalitesHt, "Les pénalités");
    }

    /// <summary>Nouvelle situation en brouillon : quantités reprises de la précédente, à compléter.</summary>
    public async Task<object> CreerSituation(int chantierId, SituationSaisie s)
    {
        await Autoriser(ActionDroit.Creer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); SituationPossible(c); DatesSituation(c, s);
        if (await db.SituationsTravaux.AnyAsync(x => x.ChantierId == chantierId && x.Statut == StatutSituation.Brouillon))
            throw new ErreurMetier("Une situation est déjà en brouillon : validez-la ou supprimez-la.");
        var prec = await DerniereValidee(chantierId);
        if (prec != null && s.Au <= prec.Au) throw new ErreurMetier($"La période doit suivre celle de la situation n° {prec.Numero} ({prec.Au:dd/MM/yyyy}).");
        var sit = new SituationTravaux
        {
            ChantierId = chantierId, Date = s.Date, Au = s.Au, PenalitesHt = s.PenalitesHt, Notes = Texte(s.Notes, 2000, "Notes"), CreePar = acces.Login,
            Numero = (await db.SituationsTravaux.Where(x => x.ChantierId == chantierId).MaxAsync(x => (int?)x.Numero) ?? 0) + 1,
        };
        db.SituationsTravaux.Add(sit);
        await Calculer(c, sit, (s.Lignes ?? []).ToDictionary(l => l.PosteId, l => l.QuantiteCumulee));
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { sit.Id, sit.Numero, sit.Version };
    }

    async Task<SituationTravaux> LireSituation(int chantierId, int id) =>
        await db.SituationsTravaux.Include(s => s.Lignes).FirstOrDefaultAsync(s => s.Id == id && s.ChantierId == chantierId) ?? throw new ErreurMetier("Situation introuvable.");

    public async Task<object> ModifierSituation(int chantierId, int id, SituationSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); SituationPossible(c); DatesSituation(c, s);
        var sit = await LireSituation(chantierId, id); Version(s.Version, sit.Version);
        if (sit.Statut != StatutSituation.Brouillon) throw new ErreurMetier("Seule une situation en brouillon se modifie.");
        var prec = await DerniereValidee(chantierId, sit.Numero);
        if (prec != null && s.Au <= prec.Au) throw new ErreurMetier($"La période doit suivre celle de la situation n° {prec.Numero} ({prec.Au:dd/MM/yyyy}).");
        sit.Date = s.Date; sit.Au = s.Au; sit.PenalitesHt = s.PenalitesHt; sit.Notes = Texte(s.Notes, 2000, "Notes"); sit.Version++;
        await Calculer(c, sit, (s.Lignes ?? []).ToDictionary(l => l.PosteId, l => l.QuantiteCumulee));
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { sit.Id, sit.Version };
    }

    public async Task<object> SupprimerSituation(int chantierId, int id, int version)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId);
        var sit = await LireSituation(chantierId, id); Version(version, sit.Version);
        if (sit.Statut != StatutSituation.Brouillon) throw new ErreurMetier("Seule une situation en brouillon se supprime ; une situation validée s'annule.");
        db.SituationsTravaux.Remove(sit); Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { Id = id, Supprime = true };
    }

    /// <summary>Validation : décompte recalculé et figé ; l'avancement des lots qui ont des postes suit le montant exécuté.</summary>
    public async Task<object> ValiderSituation(int chantierId, int id, VersionBtp s)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); SituationPossible(c);
        var sit = await LireSituation(chantierId, id); Version(s.Version, sit.Version);
        if (sit.Statut != StatutSituation.Brouillon) throw new ErreurMetier("Cette situation n'est pas en brouillon.");
        if (sit.Au > AujourdHui) throw new ErreurMetier("Une situation ne se valide pas avant la fin de sa période.");
        await Calculer(c, sit, sit.Lignes.ToDictionary(l => l.PosteId, l => l.QuantiteCumulee));
        if (sit.TravauxHt == 0 && sit.PenalitesHt == 0) throw new ErreurMetier("Aucun travail nouveau dans cette situation.");
        sit.Statut = StatutSituation.Validee; sit.ValideeLe = DateTime.UtcNow; sit.ValideePar = acces.Login; sit.Version++;
        await db.SaveChangesAsync();
        // Avancement des lots : montant cumulé exécuté / montant des postes du lot
        var postes = await db.PostesMarche.AsNoTracking().Where(p => p.ChantierId == chantierId && p.LotId != null).ToListAsync();
        foreach (var lot in await db.LotsChantier.Where(l => l.ChantierId == chantierId).ToListAsync())
        {
            var duLot = postes.Where(p => p.LotId == lot.Id).ToList();
            var total = duLot.Sum(p => p.MontantHt);
            if (total <= 0 || c.Statut != StatutChantier.EnCours) continue;
            var execute = sit.Lignes.Where(l => duLot.Any(p => p.Id == l.PosteId)).Sum(l => l.MontantCumuleHt);
            var pct = Math.Min(100, Montant.A3(execute * 100 / total));
            if (pct != lot.AvancementPct) { lot.AvancementPct = pct; lot.Version++; lot.ModifieLe = DateTime.UtcNow; lot.ModifiePar = acces.Login; }
        }
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { sit.Id, sit.Version };
    }

    /// <summary>Facture client (brouillon) de la situation validée : travaux du mois par poste, déductions de l'avance et des pénalités.</summary>
    public async Task<object> FacturerSituation(int chantierId, int id)
    {
        await Autoriser(ActionDroit.Modifier);
        await droits.Exiger(Modules.Factures, ActionDroit.Creer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId);
        var sit = await LireSituation(chantierId, id);
        if (sit.Statut != StatutSituation.Validee) throw new ErreurMetier("Validez la situation avant de la facturer.");
        if (sit.DocumentId != null && await db.Documents.AnyAsync(d => d.Id == sit.DocumentId && d.Statut != StatutDocument.Annule))
            throw new ErreurMetier("Cette situation est déjà facturée.");
        var postes = await db.PostesMarche.AsNoTracking().Where(p => p.ChantierId == chantierId).ToDictionaryAsync(p => p.Id);
        var lignes = sit.Lignes.Where(l => l.MontantMoisHt != 0).OrderBy(l => postes[l.PosteId].Ordre)
            .Select(l => { var p = postes[l.PosteId]; return new LigneSaisie(null, null, Tronquer($"{p.Numero} — {p.Designation}", 500), p.Unite,
                Montant.A3(l.QuantiteCumulee - l.QuantitePrecedente), l.PrixUnitaireHt, 0, c.TauxTvaId); }).ToList();
        if (sit.RevisionHt != 0)
            lignes.Add(new LigneSaisie(null, null, Tronquer($"Révision des prix (K = {sit.CoefficientRevision:0.0000}{(sit.RevisionProvisoire ? ", provisoire" : "")})", 500), null, 1, sit.RevisionHt, 0, c.TauxTvaId));
        if (sit.RemboursementAvanceHt != 0)
            lignes.Add(new LigneSaisie(null, null, "Remboursement de l'avance de démarrage", null, 1, -sit.RemboursementAvanceHt, 0, c.TauxTvaId));
        if (sit.PenalitesHt != 0) lignes.Add(new LigneSaisie(null, null, "Pénalités de retard", null, 1, -sit.PenalitesHt, 0, c.TauxTvaId));
        var notes = $"Situation de travaux n° {sit.Numero} arrêtée au {sit.Au:dd/MM/yyyy} — travaux cumulés HT : {sit.CumulHt:N3} (précédent : {sit.PrecedentHt:N3})."
            + (sit.RetenueGarantie > 0 ? $"\nRetenue de garantie {sit.RetenueGarantiePct:0.###} % : {sit.RetenueGarantie:N3}, à déduire du règlement (restituée à la réception définitive). Net à payer : {sit.NetAPayer:N3}." : "");
        var f = await documents.Creer(new DocumentSaisie(TypeDocument.Facture, c.ClientId, sit.Date, null, null, null, c.Numero,
            Tronquer($"{c.Libelle} — situation n° {sit.Numero}", 200), 0, true, notes, null, lignes, c.DepotId), acces.Login);
        sit.DocumentId = f.Id; sit.Version++;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { sit.Id, sit.Version, DocumentId = f.Id };
    }

    /// <summary>Annule la dernière situation validée (sa facture doit être annulée ou absente) ; l'avancement des lots n'est pas rétabli.</summary>
    public async Task<object> AnnulerSituation(int chantierId, int id, AnnulationBtp s)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        var sit = await LireSituation(chantierId, id); Version(s.Version, sit.Version);
        if (sit.Statut != StatutSituation.Validee) throw new ErreurMetier("Seule une situation validée s'annule.");
        if (await db.SituationsTravaux.AnyAsync(x => x.ChantierId == chantierId && x.Numero > sit.Numero && x.Statut != StatutSituation.Annulee))
            throw new ErreurMetier("Annulez d'abord les situations suivantes.");
        if (sit.DocumentId != null && await db.Documents.AnyAsync(d => d.Id == sit.DocumentId && d.Statut != StatutDocument.Annule))
            throw new ErreurMetier("Sa facture existe : annulez-la (ou supprimez le brouillon) dans Ventes › Factures d'abord.");
        sit.MotifAnnulation = Obligatoire(s.Motif, 1000, "Le motif d'annulation"); sit.Statut = StatutSituation.Annulee; sit.Version++;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { sit.Id, sit.Version };
    }

    /// <summary>Données du décompte imprimé (situation, postes, chantier, société).</summary>
    public async Task<object> Decompte(int chantierId, int id)
    {
        await Autoriser(ActionDroit.Lire);
        var c = await LireChantier(chantierId);
        var sit = await db.SituationsTravaux.AsNoTracking().Include(s => s.Lignes).FirstOrDefaultAsync(s => s.Id == id && s.ChantierId == chantierId)
            ?? throw new ErreurMetier("Situation introuvable.");
        var postes = await db.PostesMarche.AsNoTracking().Where(p => p.ChantierId == chantierId).OrderBy(p => p.Ordre).ToListAsync();
        var q = sit.Lignes.ToDictionary(l => l.PosteId);
        var valides = await db.SituationsTravaux.AsNoTracking().Where(s => s.ChantierId == chantierId && s.Statut == StatutSituation.Validee && s.Numero <= sit.Numero).ToListAsync();
        return new
        {
            Chantier = new { c.Numero, c.Libelle, c.ClientNom, c.Adresse, c.MontantMarcheHt, c.DateDebut, c.DateFinPrevue, c.Responsable },
            Societe = await db.Societes.AsNoTracking().FirstOrDefaultAsync(),
            Situation = sit,
            Facture = sit.DocumentId == null ? null : await db.Documents.AsNoTracking().Where(d => d.Id == sit.DocumentId).Select(d => new { d.Numero, d.Statut }).FirstOrDefaultAsync(),
            Postes = postes.Select(p => new
            {
                p.Numero, p.Designation, p.Unite, p.QuantiteMarche, p.PrixUnitaireHt, p.MontantHt,
                QuantitePrecedente = q.TryGetValue(p.Id, out var l) ? l.QuantitePrecedente : 0, QuantiteCumulee = l?.QuantiteCumulee ?? 0,
                MontantPrecedentHt = l?.MontantPrecedentHt ?? 0, MontantCumuleHt = l?.MontantCumuleHt ?? 0, MontantMoisHt = l?.MontantMoisHt ?? 0,
            }),
            CumulRetenues = valides.Sum(s => s.RetenueGarantie), CumulAvanceRemboursee = valides.Sum(s => s.RemboursementAvanceHt), AvanceHt = c.AvanceMontantHt,
            MontantLettres = MontantEnLettres.Convertir(sit.NetAPayer),
        };
    }

    // ───────────── Réception, réserves, cautions ─────────────

    static void NonAnnule(Chantier c)
    {
        if (c.Statut == StatutChantier.Annule) throw new ErreurMetier("Chantier annulé.");
    }

    /// <summary>Réception provisoire (avec ou sans réserves) ; date vide = annulation de la réception provisoire.</summary>
    public async Task<object> ReceptionProvisoire(int chantierId, ReceptionChantierSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); NonAnnule(c); Version(s.Version, c.Version);
        if (c.DateReceptionDefinitive != null) throw new ErreurMetier("La réception définitive est prononcée.");
        if (s.Date != null)
        {
            if (c.Statut is StatutChantier.Brouillon or StatutChantier.Planifie) throw new ErreurMetier("Le chantier n'a pas démarré.");
            if (s.Date < c.DateDebut || s.Date > AujourdHui) throw new ErreurMetier("La réception se date entre le début du chantier et aujourd'hui.");
        }
        c.DateReceptionProvisoire = s.Date; c.ReceptionAvecReserves = s.Date != null && s.AvecReserves;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { c.Id, c.Version };
    }

    /// <summary>Réception définitive : toutes les réserves levées ; la retenue de garantie devient exigible.</summary>
    public async Task<object> ReceptionDefinitive(int chantierId, ReceptionChantierSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); NonAnnule(c); Version(s.Version, c.Version);
        if (s.Date != null)
        {
            if (c.DateReceptionProvisoire == null) throw new ErreurMetier("Prononcez d'abord la réception provisoire.");
            if (s.Date < c.DateReceptionProvisoire || s.Date > AujourdHui) throw new ErreurMetier("La réception définitive suit la réception provisoire et n'est pas future.");
            var ouvertes = await db.ReservesChantier.CountAsync(r => r.ChantierId == chantierId && r.LeveeLe == null);
            if (ouvertes > 0) throw new ErreurMetier($"{ouvertes} réserve(s) non levée(s) : levez-les avant la réception définitive.");
        }
        c.DateReceptionDefinitive = s.Date;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { c.Id, c.Version };
    }

    public async Task<object> EnregistrerReserve(int chantierId, int? id, ReserveSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); NonAnnule(c); await VerifierLot(chantierId, s.LotId);
        if (c.DateReceptionDefinitive != null) throw new ErreurMetier("La réception définitive est prononcée.");
        if (s.ConstateeLe < c.DateDebut || s.ConstateeLe > AujourdHui) throw new ErreurMetier("La réserve se date entre le début du chantier et aujourd'hui.");
        if (s.Echeance != null && s.Echeance < s.ConstateeLe) throw new ErreurMetier("L'échéance de levée suit la constatation.");
        var r = id == null ? new ReserveChantier { ChantierId = chantierId } : await db.ReservesChantier.FirstOrDefaultAsync(x => x.Id == id && x.ChantierId == chantierId)
            ?? throw new ErreurMetier("Réserve introuvable.");
        if (id != null) { Version(s.Version, r.Version); r.Version++; }
        r.Description = Obligatoire(s.Description, 2000, "La description de la réserve"); r.LotId = s.LotId; r.Localisation = Texte(s.Localisation, 200, "La localisation");
        r.Intervenant = Texte(s.Intervenant, 200, "L'intervenant"); r.ConstateeLe = s.ConstateeLe; r.Echeance = s.Echeance; r.Notes = Texte(s.Notes, 4000, "Notes");
        if (id == null) db.ReservesChantier.Add(r);
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { r.Id, r.Version };
    }

    /// <summary>Lève la réserve à la date donnée, ou la rouvre (date vide).</summary>
    public async Task<object> LeverReserve(int chantierId, int id, LeveeReserveSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); NonAnnule(c);
        if (c.DateReceptionDefinitive != null) throw new ErreurMetier("La réception définitive est prononcée.");
        var r = await db.ReservesChantier.FirstOrDefaultAsync(x => x.Id == id && x.ChantierId == chantierId) ?? throw new ErreurMetier("Réserve introuvable.");
        Version(s.Version, r.Version);
        if (s.Date != null && (s.Date < r.ConstateeLe || s.Date > AujourdHui)) throw new ErreurMetier("La levée se date entre la constatation et aujourd'hui.");
        r.LeveeLe = s.Date; r.LeveePar = s.Date == null ? null : acces.Login; r.Version++;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { r.Id, r.Version };
    }

    public async Task<object> SupprimerReserve(int chantierId, int id, int version)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); NonAnnule(c);
        var r = await db.ReservesChantier.FirstOrDefaultAsync(x => x.Id == id && x.ChantierId == chantierId) ?? throw new ErreurMetier("Réserve introuvable.");
        Version(version, r.Version);
        if (r.LeveeLe != null) throw new ErreurMetier("Une réserve levée ne se supprime pas.");
        db.ReservesChantier.Remove(r); Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { Id = id, Supprime = true };
    }

    public async Task<object> EnregistrerCaution(int chantierId, int? id, CautionSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        if (!Enum.IsDefined(s.Type)) throw new ErreurMetier("Type de caution inconnu.");
        MontantValide(s.Montant, "Le montant de la caution", true);
        if (s.DateEcheance != null && s.DateEcheance < s.DateEmission) throw new ErreurMetier("L'échéance suit l'émission.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); NonAnnule(c);
        var k = id == null ? new CautionChantier { ChantierId = chantierId } : await db.CautionsChantier.FirstOrDefaultAsync(x => x.Id == id && x.ChantierId == chantierId)
            ?? throw new ErreurMetier("Caution introuvable.");
        if (id != null) { Version(s.Version, k.Version); k.Version++; }
        k.Type = s.Type; k.Banque = Obligatoire(s.Banque, 120, "La banque"); k.Numero = Texte(s.Numero, 60, "Le n° de caution"); k.Montant = s.Montant;
        k.DateEmission = s.DateEmission; k.DateEcheance = s.DateEcheance; k.Notes = Texte(s.Notes, 2000, "Notes");
        if (id == null) db.CautionsChantier.Add(k);
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { k.Id, k.Version };
    }

    /// <summary>Mainlevée (restitution) de la caution à la date donnée, ou annulation de la mainlevée (date vide).</summary>
    public async Task<object> RestituerCaution(int chantierId, int id, RestitutionCautionSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); NonAnnule(c);
        var k = await db.CautionsChantier.FirstOrDefaultAsync(x => x.Id == id && x.ChantierId == chantierId) ?? throw new ErreurMetier("Caution introuvable.");
        Version(s.Version, k.Version);
        if (s.Date != null && (s.Date < k.DateEmission || s.Date > AujourdHui)) throw new ErreurMetier("La mainlevée se date entre l'émission et aujourd'hui.");
        k.RestitueeLe = s.Date; k.Version++;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { k.Id, k.Version };
    }

    public async Task<object> SupprimerCaution(int chantierId, int id, int version)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); NonAnnule(c);
        var k = await db.CautionsChantier.FirstOrDefaultAsync(x => x.Id == id && x.ChantierId == chantierId) ?? throw new ErreurMetier("Caution introuvable.");
        Version(version, k.Version);
        db.CautionsChantier.Remove(k); Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { Id = id, Supprime = true };
    }
}
