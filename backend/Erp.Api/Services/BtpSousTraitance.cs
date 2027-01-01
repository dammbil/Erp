using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record DependanceSaisie(int PredecesseurId, int SuccesseurId, TypeDependance Type = TypeDependance.FinDebut, int DecalageJours = 0);
public record ContratSousTraitanceSaisie(int SousTraitantId, string? Objet, decimal MontantHt, DateOnly DateSignature, int? LotId = null, decimal RetenueGarantiePct = 0,
    DateOnly? AgreeLe = null, bool PaiementDirect = false, string? Numero = null, string? Notes = null, int Version = 0);
public record EtatContratSaisie(StatutContratSousTraitance Statut, int Version, string? Motif = null);
public record SituationSousTraitanceSaisie(DateOnly Date, decimal AvancementCumulePct, string? Reference = null, int Version = 0);

/// <summary>
/// Planning (dépendances entre tâches, chemin critique, recalage) et sous-traitance (contrats agréés, situations du sous-traitant
/// dont la validation crée la dépense de sous-traitance du chantier, retenue de garantie).
/// </summary>
public partial class BtpService
{
    // ───────────── Planning ─────────────

    async Task<(List<TacheChantier> Taches, List<DependanceTache> Liens, Dictionary<int, OrdonnancementTache> Ordo)> Ordonnancer(int chantierId, IEnumerable<DependanceTache>? enPlus = null)
    {
        var taches = await db.TachesChantier.AsNoTracking().Where(t => t.ChantierId == chantierId).OrderBy(t => t.DateDebut).ThenBy(t => t.Id).ToListAsync();
        var liens = await db.DependancesTache.AsNoTracking().Where(d => d.ChantierId == chantierId).ToListAsync();
        if (enPlus != null) liens.AddRange(enPlus);
        try
        {
            var o = BtpCalculs.CheminCritique(taches.Select(t => new TacheOrdo(t.Id, t.DateDebut, t.DateFin)), liens.Select(l => new LienOrdo(l.PredecesseurId, l.SuccesseurId, l.Type, l.DecalageJours)));
            return (taches, liens, o);
        }
        catch (ErreurBtp e) { throw new ErreurMetier(e.Message); }
    }

    /// <summary>Planning ordonnancé : tâches avec dates au plus tôt / au plus tard, marge, chemin critique et liens.</summary>
    public async Task<object> Ordonnancement(int chantierId)
    {
        await Autoriser(ActionDroit.Lire);
        var c = await LireChantier(chantierId);
        var (taches, liens, o) = await Ordonnancer(chantierId);
        var fin = o.Count == 0 ? (DateOnly?)null : o.Values.Max(x => x.FinTot);
        return new
        {
            c.Id, c.Version, c.DateDebut, c.DateFinPrevue, FinCalculee = fin, Depassement = fin != null && fin > c.DateFinPrevue,
            Critiques = o.Values.Count(x => x.Critique), Decalees = o.Values.Count(x => x.Decalee),
            Taches = taches.Select(t => new
            {
                t.Id, t.Libelle, t.LotId, t.Responsable, t.DateDebut, t.DateFin, t.Statut, t.AvancementPct, t.Version,
                o[t.Id].DebutTot, o[t.Id].FinTot, o[t.Id].DebutTard, o[t.Id].FinTard, o[t.Id].MargeJours, o[t.Id].Critique, o[t.Id].Decalee,
                Predecesseurs = liens.Where(l => l.SuccesseurId == t.Id).Select(l => new { l.Id, l.PredecesseurId, l.Type, l.DecalageJours }),
            }),
        };
    }

    public async Task<object> AjouterDependance(int chantierId, DependanceSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        if (!Enum.IsDefined(s.Type)) throw new ErreurMetier("Type de dépendance inconnu.");
        if (s.PredecesseurId == s.SuccesseurId) throw new ErreurMetier("Une tâche ne peut pas dépendre d'elle-même.");
        if (Math.Abs(s.DecalageJours) > 365) throw new ErreurMetier("Le décalage est compris entre −365 et 365 jours.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        var ids = new[] { s.PredecesseurId, s.SuccesseurId };
        if (await db.TachesChantier.CountAsync(t => t.ChantierId == chantierId && ids.Contains(t.Id)) != 2) throw new ErreurMetier("Les deux tâches doivent appartenir au chantier.");
        if (await db.DependancesTache.AnyAsync(d => (d.PredecesseurId == s.PredecesseurId && d.SuccesseurId == s.SuccesseurId) || (d.PredecesseurId == s.SuccesseurId && d.SuccesseurId == s.PredecesseurId)))
            throw new ErreurMetier("Ces deux tâches sont déjà liées.");
        var d = new DependanceTache { ChantierId = chantierId, PredecesseurId = s.PredecesseurId, SuccesseurId = s.SuccesseurId, Type = s.Type, DecalageJours = s.DecalageJours };
        await Ordonnancer(chantierId, [d]); // refuse les boucles
        db.DependancesTache.Add(d); Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { d.Id };
    }

    public async Task<object> SupprimerDependance(int chantierId, int id)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        var d = await db.DependancesTache.FirstOrDefaultAsync(x => x.Id == id && x.ChantierId == chantierId) ?? throw new ErreurMetier("Dépendance introuvable.");
        db.DependancesTache.Remove(d); Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { Id = id, Supprime = true };
    }

    /// <summary>
    /// Recalage : les tâches non commencées que leurs dépendances repoussent sont décalées à leur date au plus tôt (durée conservée).
    /// Refusé si le planning dépasse alors la fin prévue du chantier (prolongez d'abord le délai).
    /// </summary>
    public async Task<object> RecalerPlanning(int chantierId, VersionBtp s)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c); Version(s.Version, c.Version);
        var (_, _, o) = await Ordonnancer(chantierId);
        var decalees = o.Values.Where(x => x.Decalee).Select(x => x.Id).ToList();
        var taches = await db.TachesChantier.Where(t => decalees.Contains(t.Id)).ToListAsync();
        var commencees = taches.Where(t => t.Statut != StatutTacheChantier.AFaire || t.AvancementPct > 0).Select(t => t.Libelle).ToList();
        if (commencees.Count > 0) throw new ErreurMetier($"Tâche(s) déjà commencée(s) en conflit avec leurs dépendances : {string.Join(", ", commencees.Take(5))}. Corrigez leurs dates ou les liens.");
        var hors = taches.Where(t => o[t.Id].FinTot > c.DateFinPrevue).Select(t => t.Libelle).ToList();
        if (hors.Count > 0) throw new ErreurMetier($"Le recalage dépasserait la fin prévue du chantier ({c.DateFinPrevue:dd/MM/yyyy}) pour : {string.Join(", ", hors.Take(5))}. Reportez d'abord la fin prévue.");
        foreach (var t in taches) { t.DateDebut = o[t.Id].DebutTot; t.DateFin = o[t.Id].FinTot; t.Version++; t.ModifieLe = DateTime.UtcNow; t.ModifiePar = acces.Login; }
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { c.Id, c.Version, TachesDecalees = taches.Count };
    }

    // ───────────── Sous-traitance ─────────────

    public async Task<object> SousTraitance(int chantierId)
    {
        await Autoriser(ActionDroit.Lire);
        var c = await LireChantier(chantierId);
        var contrats = await db.ContratsSousTraitance.AsNoTracking().Where(x => x.ChantierId == chantierId).OrderBy(x => x.Numero).ToListAsync();
        var ids = contrats.Select(x => x.Id).ToList();
        var situations = await db.SituationsSousTraitance.AsNoTracking().Where(x => ids.Contains(x.ContratId)).OrderBy(x => x.Numero).ToListAsync();
        return new
        {
            c.Id, c.Statut, MarcheHt = c.MontantMarcheHt,
            TotalContratsHt = contrats.Where(x => x.Statut != StatutContratSousTraitance.Resilie).Sum(x => x.MontantHt),
            Contrats = contrats.Select(x =>
            {
                var v = situations.Where(s => s.ContratId == x.Id && s.Statut == StatutCoutChantier.Validee).ToList();
                var cumul = v.Count == 0 ? 0 : v.Max(s => s.MontantCumuleHt);
                return new
                {
                    x.Id, x.Numero, x.SousTraitantId, x.SousTraitantNom, x.LotId, x.Objet, x.MontantHt, x.RetenueGarantiePct, x.DateSignature, x.AgreeLe, x.PaiementDirect,
                    x.Statut, x.Notes, x.MotifResiliation, x.Version, CumulHt = cumul, ResteHt = Montant.A3(x.MontantHt - cumul),
                    AvancementPct = v.Count == 0 ? 0 : v.Max(s => s.AvancementCumulePct), RetenuesHt = v.Sum(s => s.RetenueGarantieHt), NetHt = v.Sum(s => s.NetHt),
                    Situations = situations.Where(s => s.ContratId == x.Id),
                };
            }),
        };
    }

    public async Task<object> EnregistrerContrat(int chantierId, int? id, ContratSousTraitanceSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c); await VerifierLot(chantierId, s.LotId);
        var st = await db.Tiers.AsNoTracking().Where(t => t.Id == s.SousTraitantId && t.EstFournisseur).Select(t => new { t.Id, t.RaisonSociale, t.Actif, t.Bloque }).FirstOrDefaultAsync()
            ?? throw new ErreurMetier("Sous-traitant introuvable (choisissez un fournisseur).");
        var x = id == null ? new ContratSousTraitance { ChantierId = chantierId, CreePar = acces.Login }
            : await db.ContratsSousTraitance.FirstOrDefaultAsync(k => k.Id == id && k.ChantierId == chantierId) ?? throw new ErreurMetier("Contrat introuvable.");
        if (id != null)
        {
            Version(s.Version, x.Version);
            if (x.Statut is StatutContratSousTraitance.Solde or StatutContratSousTraitance.Resilie) throw new ErreurMetier("Un contrat soldé ou résilié ne se modifie plus.");
        }
        if ((id == null || x.SousTraitantId != s.SousTraitantId) && (!st.Actif || st.Bloque)) throw new ErreurMetier($"{st.RaisonSociale} est inactif ou bloqué.");
        MontantValide(s.MontantHt, "Le montant du contrat", true);
        if (s.RetenueGarantiePct < 0 || s.RetenueGarantiePct > 10) throw new ErreurMetier("La retenue de garantie est comprise entre 0 et 10 %.");
        if (s.DateSignature.Year < 1900 || s.DateSignature > AujourdHui) throw new ErreurMetier("La date de signature ne peut pas être future.");
        if (s.AgreeLe != null && (s.AgreeLe > AujourdHui || s.AgreeLe < s.DateSignature.AddYears(-1))) throw new ErreurMetier("Date d'agrément invalide.");
        var situe = id == null ? 0 : await db.SituationsSousTraitance.Where(k => k.ContratId == id && k.Statut == StatutCoutChantier.Validee).MaxAsync(k => (decimal?)k.MontantCumuleHt) ?? 0;
        if (s.MontantHt < situe) throw new ErreurMetier($"Le montant ne peut pas être inférieur au cumul déjà situé ({situe:N3}).");
        if (id != null && situe > 0 && (s.SousTraitantId != x.SousTraitantId || s.RetenueGarantiePct != x.RetenueGarantiePct))
            throw new ErreurMetier("Le sous-traitant et la retenue ne se changent plus après une situation validée.");
        var numero = Texte(s.Numero, 30, "Le n° du contrat")?.ToUpperInvariant()
            ?? (string.IsNullOrEmpty(x.Numero) ? null : x.Numero) ?? $"ST-{(await db.ContratsSousTraitance.CountAsync(k => k.ChantierId == chantierId)) + 1:00}";
        if (await db.ContratsSousTraitance.AnyAsync(k => k.ChantierId == chantierId && k.Numero == numero && k.Id != x.Id)) throw new ErreurMetier($"Le contrat {numero} existe déjà.");
        x.Numero = numero; x.SousTraitantId = st.Id; x.SousTraitantNom = st.RaisonSociale; x.LotId = s.LotId; x.Objet = Obligatoire(s.Objet, 500, "L'objet du contrat");
        x.MontantHt = s.MontantHt; x.RetenueGarantiePct = s.RetenueGarantiePct; x.DateSignature = s.DateSignature; x.AgreeLe = s.AgreeLe; x.PaiementDirect = s.PaiementDirect;
        x.Notes = Texte(s.Notes, 2000, "Notes"); x.ModifieLe = DateTime.UtcNow; x.ModifiePar = acces.Login; if (id != null) x.Version++;
        if (id == null) db.ContratsSousTraitance.Add(x);
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { x.Id, x.Numero, x.Version };
    }

    /// <summary>Brouillon → Actif (signé) → Soldé ; résiliation motivée à tout moment. Un contrat sans situation validée en brouillon se supprime.</summary>
    public async Task<object> EtatContrat(int chantierId, int id, EtatContratSaisie s)
    {
        await Autoriser(s.Statut == StatutContratSousTraitance.Resilie ? ActionDroit.Supprimer : ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        var x = await db.ContratsSousTraitance.FirstOrDefaultAsync(k => k.Id == id && k.ChantierId == chantierId) ?? throw new ErreurMetier("Contrat introuvable.");
        Version(s.Version, x.Version);
        var brouillons = await db.SituationsSousTraitance.AnyAsync(k => k.ContratId == id && k.Statut == StatutCoutChantier.Brouillon);
        switch (s.Statut)
        {
            case StatutContratSousTraitance.Actif when x.Statut == StatutContratSousTraitance.Brouillon: break;
            case StatutContratSousTraitance.Solde when x.Statut == StatutContratSousTraitance.Actif:
                if (brouillons) throw new ErreurMetier("Validez ou annulez d'abord les situations en brouillon.");
                break;
            case StatutContratSousTraitance.Resilie when x.Statut is StatutContratSousTraitance.Brouillon or StatutContratSousTraitance.Actif:
                if (brouillons) throw new ErreurMetier("Validez ou annulez d'abord les situations en brouillon.");
                x.MotifResiliation = Obligatoire(s.Motif, 1000, "Le motif de résiliation"); break;
            default: throw new ErreurMetier("Changement d'état non autorisé pour ce contrat.");
        }
        x.Statut = s.Statut; x.Version++; x.ModifieLe = DateTime.UtcNow; x.ModifiePar = acces.Login;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { x.Id, x.Version };
    }

    public async Task<object> SupprimerContrat(int chantierId, int id, int version)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        var x = await db.ContratsSousTraitance.FirstOrDefaultAsync(k => k.Id == id && k.ChantierId == chantierId) ?? throw new ErreurMetier("Contrat introuvable.");
        Version(version, x.Version);
        if (x.Statut != StatutContratSousTraitance.Brouillon || await db.SituationsSousTraitance.AnyAsync(k => k.ContratId == id))
            throw new ErreurMetier("Seul un contrat en brouillon et sans situation se supprime ; sinon, résiliez-le.");
        db.ContratsSousTraitance.Remove(x); Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { Id = id, Supprime = true };
    }

    /// <summary>Situation du sous-traitant en brouillon (une seule à la fois) : décompte calculé d'après l'avancement cumulé.</summary>
    public async Task<object> EnregistrerSituationSt(int chantierId, int contratId, int? id, SituationSousTraitanceSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c); DateOperation(c, s.Date);
        var x = await db.ContratsSousTraitance.FirstOrDefaultAsync(k => k.Id == contratId && k.ChantierId == chantierId) ?? throw new ErreurMetier("Contrat introuvable.");
        if (x.Statut != StatutContratSousTraitance.Actif) throw new ErreurMetier("Activez d'abord le contrat (signé) pour saisir ses situations.");
        if (s.Date < x.DateSignature) throw new ErreurMetier("La situation suit la signature du contrat.");
        var toutes = await db.SituationsSousTraitance.Where(k => k.ContratId == contratId).ToListAsync();
        var sit = id == null ? new SituationSousTraitance { ContratId = contratId, CreePar = acces.Login, Numero = (toutes.Count == 0 ? 0 : toutes.Max(k => k.Numero)) + 1 }
            : toutes.FirstOrDefault(k => k.Id == id) ?? throw new ErreurMetier("Situation introuvable.");
        if (id == null && toutes.Any(k => k.Statut == StatutCoutChantier.Brouillon)) throw new ErreurMetier("Une situation est déjà en brouillon : validez-la ou annulez-la.");
        if (id != null) { Version(s.Version, sit.Version); if (sit.Statut != StatutCoutChantier.Brouillon) throw new ErreurMetier("Seule une situation en brouillon se modifie."); sit.Version++; }
        var prec = toutes.Where(k => k.Statut == StatutCoutChantier.Validee && k.Id != sit.Id).OrderByDescending(k => k.Numero).FirstOrDefault();
        if (prec != null && s.Date < prec.Date) throw new ErreurMetier("La situation ne peut pas précéder la précédente.");
        DecompteSousTraitance d;
        try { d = BtpCalculs.DecompteSousTraitance(x.MontantHt, s.AvancementCumulePct, prec?.MontantCumuleHt ?? 0, x.RetenueGarantiePct); }
        catch (ErreurBtp e) { throw new ErreurMetier(e.Message); }
        sit.Date = s.Date; sit.AvancementCumulePct = s.AvancementCumulePct; sit.MontantCumuleHt = d.CumulHt; sit.MontantPeriodeHt = d.PeriodeHt;
        sit.RetenueGarantieHt = d.RetenueHt; sit.NetHt = d.NetHt; sit.Reference = Texte(s.Reference, 140, "La référence");
        if (id == null) db.SituationsSousTraitance.Add(sit);
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { sit.Id, sit.Numero, sit.Version, d.PeriodeHt, d.NetHt };
    }

    /// <summary>Validation : crée la dépense de sous-traitance validée (montant de la période, lot et fournisseur du contrat).</summary>
    public async Task<object> ValiderSituationSt(int chantierId, int contratId, int id, VersionBtp s)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); EnCours(c);
        var x = await db.ContratsSousTraitance.FirstOrDefaultAsync(k => k.Id == contratId && k.ChantierId == chantierId) ?? throw new ErreurMetier("Contrat introuvable.");
        var sit = await db.SituationsSousTraitance.FirstOrDefaultAsync(k => k.Id == id && k.ContratId == contratId) ?? throw new ErreurMetier("Situation introuvable.");
        if (sit.Statut == StatutCoutChantier.Validee) return new { sit.Id, sit.Version, sit.DepenseId };
        Version(s.Version, sit.Version);
        if (sit.Statut != StatutCoutChantier.Brouillon || x.Statut != StatutContratSousTraitance.Actif) throw new ErreurMetier("Cette situation ne peut plus être validée.");
        DateOperation(c, sit.Date, true);
        var dep = new DepenseChantier
        {
            ChantierId = chantierId, LotId = x.LotId, Date = sit.Date, Categorie = CategorieDepenseChantier.SousTraitance, FournisseurId = x.SousTraitantId,
            Reference = Tronquer(sit.Reference ?? $"{x.Numero} / S{sit.Numero}", 140), Libelle = Tronquer($"Sous-traitance {x.Numero} — situation n° {sit.Numero} ({sit.AvancementCumulePct} %) — {x.SousTraitantNom}", 240),
            MontantHt = sit.MontantPeriodeHt, Statut = StatutCoutChantier.Validee, CreePar = acces.Login, ValideeLe = DateTime.UtcNow, ValideePar = acces.Login,
            Notes = x.PaiementDirect ? "Paiement direct par le maître d'ouvrage." : null,
        };
        db.DepensesChantier.Add(dep); await db.SaveChangesAsync();
        sit.DepenseId = dep.Id; sit.Statut = StatutCoutChantier.Validee; sit.ValideeLe = DateTime.UtcNow; sit.ValideePar = acces.Login; sit.Version++;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { sit.Id, sit.Version, sit.DepenseId };
    }

    /// <summary>Annulation motivée : brouillon, ou dernière situation validée (sa dépense est annulée avec elle).</summary>
    public async Task<object> AnnulerSituationSt(int chantierId, int contratId, int id, AnnulationBtp s)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        var x = await db.ContratsSousTraitance.FirstOrDefaultAsync(k => k.Id == contratId && k.ChantierId == chantierId) ?? throw new ErreurMetier("Contrat introuvable.");
        var sit = await db.SituationsSousTraitance.FirstOrDefaultAsync(k => k.Id == id && k.ContratId == contratId) ?? throw new ErreurMetier("Situation introuvable.");
        if (sit.Statut == StatutCoutChantier.Annulee) return new { sit.Id, sit.Version };
        Version(s.Version, sit.Version);
        var motif = Obligatoire(s.Motif, 1000, "Le motif d'annulation");
        if (sit.Statut == StatutCoutChantier.Validee)
        {
            if (x.Statut == StatutContratSousTraitance.Solde) throw new ErreurMetier("Le contrat est soldé : ses situations ne s'annulent plus.");
            if (await db.SituationsSousTraitance.AnyAsync(k => k.ContratId == contratId && k.Numero > sit.Numero && k.Statut != StatutCoutChantier.Annulee))
                throw new ErreurMetier("Seule la dernière situation du contrat s'annule.");
            var dep = sit.DepenseId == null ? null : await db.DepensesChantier.FirstOrDefaultAsync(d => d.Id == sit.DepenseId);
            if (dep != null && dep.Statut != StatutCoutChantier.Annulee)
            { dep.Statut = StatutCoutChantier.Annulee; dep.MotifAnnulation = Tronquer("Situation de sous-traitance annulée : " + motif, 1000); dep.AnnuleeLe = DateTime.UtcNow; dep.AnnuleePar = acces.Login; dep.Version++; }
        }
        sit.Statut = StatutCoutChantier.Annulee; sit.MotifAnnulation = motif; sit.Version++;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { sit.Id, sit.Version };
    }
}
