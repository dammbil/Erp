using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record LigneContratSaisie(int? ArticleId, string? CodeArticle, string Designation, decimal Quantite, UniteLocation Unite,
    decimal PrixUnitaireHt, decimal RemisePct, int? TauxTvaId, bool NonRecuperable, string? NumerosSerie);

public record ContratSaisie(int TierId, DateOnly Date, int DepotId, DateOnly DateDebut, DateOnly? DateFin, PeriodiciteLocation Periodicite,
    string? AdresseChantier, string? Reference, decimal Caution, DateOnly? CautionRecueLe, string? CautionMode, decimal RemisePct,
    int? ModePaiementId, string? Conditions, string? Notes, List<LigneContratSaisie> Lignes);

public record FacturationLocation(DateOnly? Du, DateOnly? Au);

/// <summary>Ligne de facture calculée pour une période (aperçu ou facturation).</summary>
public record LigneFactureLocation(int? LigneContratId, int? LigneBonStockId, int? ArticleId, string? CodeArticle, string Designation, string Unite,
    decimal Quantite, decimal PrixUnitaireHt, decimal RemisePct, int? TauxTvaId, decimal CoutUnitaire, decimal MontantHt);

/// <summary>
/// Location : contrats, bons de sortie / retour (via <see cref="BonStockService"/>) et facturation par période
/// sur la présence réelle du matériel chez le client.
/// </summary>
public class LocationService(ErpDbContext db, SequenceService sequences, BonStockService bons, DocumentService documents, AccesDepots acces)
{
    public async Task VerifierActif()
    {
        if (!await db.Parametres.AnyAsync(p => p.LocationActive)) throw new ErreurMetier("Le module Location est désactivé (Paramétrage › Location).");
    }

    public async Task<ContratLocation?> Charger(int id)
    {
        var c = await db.ContratsLocation.Include(x => x.Lignes).ThenInclude(l => l.Article).Include(x => x.Tier).Include(x => x.Depot)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (c != null) c.Lignes = c.Lignes.OrderBy(l => l.Ordre).ToList();
        return c;
    }

    async Task Appliquer(ContratLocation c, ContratSaisie s)
    {
        await acces.Verifier(s.DepotId);
        var tier = await db.Tiers.AsNoTracking().FirstOrDefaultAsync(t => t.Id == s.TierId) ?? throw new ErreurMetier("Choisissez le client.");
        if (!await db.Depots.AnyAsync(d => d.Id == s.DepotId && !d.Virtuel)) throw new ErreurMetier("Dépôt de location introuvable.");
        if (s.DateFin != null && s.DateFin < s.DateDebut) throw new ErreurMetier("La date de fin précède la date de début.");
        c.TierId = tier.Id; c.Date = s.Date; c.DepotId = s.DepotId; c.DateDebut = s.DateDebut; c.DateFin = s.DateFin; c.Periodicite = s.Periodicite;
        c.AdresseChantier = s.AdresseChantier; c.Reference = s.Reference; c.Caution = s.Caution; c.CautionRecueLe = s.CautionRecueLe; c.CautionMode = s.CautionMode;
        c.RemisePct = s.RemisePct; c.ModePaiementId = s.ModePaiementId ?? tier.ModePaiementId; c.Conditions = s.Conditions; c.Notes = s.Notes;
        var ids = s.Lignes.Where(l => l.ArticleId != null).Select(l => l.ArticleId!.Value).ToList();
        var arts = await db.Articles.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        db.LignesContratLocation.RemoveRange(c.Lignes);
        c.Lignes = s.Lignes.Where(l => l.ArticleId != null || !string.IsNullOrWhiteSpace(l.Designation)).Select((l, i) =>
        {
            var a = l.ArticleId != null ? arts.GetValueOrDefault(l.ArticleId.Value) ?? throw new ErreurMetier("Article introuvable.") : null;
            if (a != null && a.EstModele) throw new ErreurMetier($"{a.Code} est un modèle : choisissez une variante.");
            if (a != null && !l.NonRecuperable && !a.Louable) throw new ErreurMetier($"{a.Code} n'est pas un article louable (cochez « Louable » sur sa fiche ou « non récupérable »).");
            if (l.Quantite <= 0) throw new ErreurMetier($"Ligne {i + 1} : quantité invalide.");
            return new LigneContratLocation
            {
                Ordre = i + 1, ArticleId = a?.Id, CodeArticle = a?.Code ?? l.CodeArticle, Designation = string.IsNullOrWhiteSpace(l.Designation) ? a!.Designation : l.Designation,
                Quantite = l.Quantite, Unite = l.Unite, PrixUnitaireHt = l.PrixUnitaireHt, RemisePct = l.RemisePct, TauxTvaId = l.TauxTvaId ?? a?.TauxTvaId,
                NonRecuperable = l.NonRecuperable, NumerosSerie = l.NumerosSerie
            };
        }).ToList();
        if (c.Lignes.Count == 0) throw new ErreurMetier("Ajoutez au moins un article au contrat.");
    }

    public async Task<ContratLocation> Creer(ContratSaisie s)
    {
        await VerifierActif();
        var c = new ContratLocation { CreePar = acces.Login };
        await Appliquer(c, s);
        db.ContratsLocation.Add(c);
        await db.SaveChangesAsync();
        return c;
    }

    /// <summary>Un contrat en cours reste modifiable (tarifs, lignes, dates) ; les périodes déjà facturées ne changent pas.</summary>
    public async Task<ContratLocation> Modifier(int id, ContratSaisie s)
    {
        var c = await db.ContratsLocation.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Contrat introuvable.");
        if (c.Statut is StatutContratLocation.Termine or StatutContratLocation.Annule) throw new ErreurMetier("Contrat clôturé ou annulé.");
        if (c.Statut == StatutContratLocation.EnCours)
        {
            // Lignes déjà mouvementées : on les met à jour sur place (les bons y font référence)
            var idsLignes = c.Lignes.Select(x => x.Id).ToList();
            var utilisees = await db.LignesBonStock.Where(l => l.LigneContratId != null && idsLignes.Contains(l.LigneContratId.Value))
                .Select(l => l.LigneContratId!.Value).Distinct().ToListAsync();
            if (utilisees.Count > 0)
            {
                var tmp = new ContratLocation();
                await Appliquer(tmp, s);
                c.TierId = tmp.TierId; c.Date = tmp.Date; c.DepotId = tmp.DepotId; c.DateDebut = tmp.DateDebut; c.DateFin = tmp.DateFin; c.Periodicite = tmp.Periodicite;
                c.AdresseChantier = tmp.AdresseChantier; c.Reference = tmp.Reference; c.Caution = tmp.Caution; c.CautionRecueLe = tmp.CautionRecueLe; c.CautionMode = tmp.CautionMode;
                c.RemisePct = tmp.RemisePct; c.ModePaiementId = tmp.ModePaiementId; c.Conditions = tmp.Conditions; c.Notes = tmp.Notes;
                foreach (var l in c.Lignes.Where(l => utilisees.Contains(l.Id)))
                {
                    var n = tmp.Lignes.FirstOrDefault(x => x.ArticleId == l.ArticleId && x.NonRecuperable == l.NonRecuperable)
                            ?? throw new ErreurMetier($"La ligne {l.CodeArticle} a déjà du matériel sorti : elle ne peut pas être retirée.");
                    tmp.Lignes.Remove(n);
                    l.Designation = n.Designation; l.Quantite = n.Quantite; l.Unite = n.Unite; l.PrixUnitaireHt = n.PrixUnitaireHt; l.RemisePct = n.RemisePct;
                    l.TauxTvaId = n.TauxTvaId; l.NumerosSerie = n.NumerosSerie;
                }
                db.LignesContratLocation.RemoveRange(c.Lignes.Where(l => !utilisees.Contains(l.Id)));
                var ordre = c.Lignes.Where(l => utilisees.Contains(l.Id)).Max(l => l.Ordre);
                foreach (var n in tmp.Lignes) { n.Ordre = ++ordre; n.ContratLocationId = c.Id; db.LignesContratLocation.Add(n); }
                await db.SaveChangesAsync();
                return c;
            }
        }
        await Appliquer(c, s);
        await db.SaveChangesAsync();
        return c;
    }

    public async Task Supprimer(int id)
    {
        var c = await db.ContratsLocation.FindAsync(id) ?? throw new ErreurMetier("Contrat introuvable.");
        if (c.Statut != StatutContratLocation.Brouillon) throw new ErreurMetier("Seul un brouillon se supprime (sinon : annuler ou clôturer).");
        db.BonsStock.RemoveRange(db.BonsStock.Where(b => b.ContratLocationId == id && b.Statut == StatutBonStock.Brouillon));
        db.ContratsLocation.Remove(c);
        await db.SaveChangesAsync();
    }

    public async Task<ContratLocation> Valider(int id)
    {
        await VerifierActif();
        var c = await Charger(id) ?? throw new ErreurMetier("Contrat introuvable.");
        if (c.Statut != StatutContratLocation.Brouillon) throw new ErreurMetier("Contrat déjà validé.");
        if (c.Tier!.Bloque) throw new ErreurMetier("Ce client est bloqué.");
        await using var tx = await db.Database.BeginTransactionAsync();
        c.Numero = await sequences.Suivant("CTL", c.Date);
        c.Statut = StatutContratLocation.EnCours;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return c;
    }

    public async Task<ContratLocation> Annuler(int id)
    {
        var c = await db.ContratsLocation.FindAsync(id) ?? throw new ErreurMetier("Contrat introuvable.");
        if (await db.BonsStock.AnyAsync(b => b.ContratLocationId == id && b.Statut != StatutBonStock.Brouillon && b.Statut != StatutBonStock.Annule))
            throw new ErreurMetier("Du matériel a été sorti sur ce contrat : retournez-le puis clôturez le contrat.");
        if (await db.FacturesLocation.AnyAsync(f => f.ContratLocationId == id)) throw new ErreurMetier("Le contrat a des factures.");
        c.Statut = StatutContratLocation.Annule;
        await db.SaveChangesAsync();
        return c;
    }

    public async Task<ContratLocation> Cloturer(int id, DateOnly? restitutionCaution)
    {
        var c = await db.ContratsLocation.FindAsync(id) ?? throw new ErreurMetier("Contrat introuvable.");
        if (c.Statut != StatutContratLocation.EnCours) throw new ErreurMetier("Seul un contrat en cours se clôture.");
        if ((await bons.ChezClient(id)).Any(x => x.Value > 0)) throw new ErreurMetier("Du matériel est encore chez le client : établissez le bon de retour.");
        var dernier = await DernierRetour(id);
        if (dernier != null && (c.FactureJusquau == null || c.FactureJusquau < dernier))
            throw new ErreurMetier($"La location n'est pas facturée jusqu'au dernier retour ({dernier:dd/MM/yyyy}) : facturez la dernière période.");
        if (await NonRecuperablesAFacturer(id, DateOnly.MaxValue).AnyAsync()) throw new ErreurMetier("Des articles non récupérables restent à facturer.");
        c.Statut = StatutContratLocation.Termine;
        c.ClotureLe = DateTime.UtcNow;
        if (restitutionCaution != null) c.CautionRestitueeLe = restitutionCaution;
        await db.SaveChangesAsync();
        return c;
    }

    IQueryable<BonStock> BonsValides(int contratId) =>
        db.BonsStock.AsNoTracking().Where(b => b.ContratLocationId == contratId && (b.Statut == StatutBonStock.Valide || b.Statut == StatutBonStock.Facture));

    async Task<DateOnly?> DernierRetour(int contratId) =>
        await BonsValides(contratId).Where(b => b.Type == TypeBonStock.LocationRetour).Select(b => (DateOnly?)b.Date).MaxAsync();

    IQueryable<LigneBonStock> NonRecuperablesAFacturer(int contratId, DateOnly au)
    {
        var ids = BonsValides(contratId).Where(b => b.Type == TypeBonStock.LocationSortie && b.Date <= au).Select(b => b.Id);
        return db.LignesBonStock.AsNoTracking().Where(l => ids.Contains(l.BonStockId) && l.NonRecuperable && l.FactureId == null);
    }

    /// <summary>Mouvements de matériel récupérable par ligne de contrat (dates des bons validés, hors annulés).</summary>
    async Task<Dictionary<int, List<MouvementLocation>>> Mouvements(ContratLocation c)
    {
        var lignes = await BonsValides(c.Id).Where(b => b.Type == TypeBonStock.LocationSortie || b.Type == TypeBonStock.LocationRetour)
            .SelectMany(b => b.Lignes.Where(l => !l.NonRecuperable).Select(l => new { b.Date, b.Type, l.ArticleId, l.LigneContratId, l.Quantite }))
            .ToListAsync();
        var res = c.Lignes.Where(l => !l.NonRecuperable).ToDictionary(l => l.Id, _ => new List<MouvementLocation>());
        foreach (var m in lignes)
        {
            var cible = m.LigneContratId is { } id && res.ContainsKey(id) ? id
                : c.Lignes.FirstOrDefault(l => !l.NonRecuperable && l.ArticleId == m.ArticleId)?.Id;
            if (cible != null) res[cible.Value].Add(new MouvementLocation(m.Date, m.Quantite, m.Type == TypeBonStock.LocationRetour));
        }
        return res;
    }

    /// <summary>Période à facturer par défaut : du lendemain de la dernière facturation à la fin de période (mois, semaine…) ou au dernier retour.</summary>
    public async Task<PeriodeLocation> PeriodeParDefaut(ContratLocation c, DateOnly? au = null)
    {
        var premiere = await BonsValides(c.Id).Where(b => b.Type == TypeBonStock.LocationSortie).Select(b => (DateOnly?)b.Date).MinAsync();
        var du = c.FactureJusquau?.AddDays(1) ?? (premiere != null && premiere < c.DateDebut ? premiere.Value : c.DateDebut);
        var toutRetourne = !(await bons.ChezClient(c.Id)).Any(x => x.Value > 0) && premiere != null;
        var finMax = toutRetourne ? await DernierRetour(c.Id) ?? du : DateOnly.MaxValue;
        if (au != null) return new PeriodeLocation(du, au.Value);
        if (c.Periodicite is PeriodiciteLocation.FinDeContrat or PeriodiciteLocation.Manuelle)
            return new PeriodeLocation(du, toutRetourne ? finMax : DateOnly.FromDateTime(DateTime.Today));
        var p = LocationCalculs.ProchainePeriode(du, c.Periodicite, finMax);
        return p.Au < du ? new PeriodeLocation(du, du) : p;
    }

    /// <summary>Lignes de la facture d'une période : location au prorata de la présence, plus les articles non récupérables sortis.</summary>
    public async Task<List<LigneFactureLocation>> Calculer(ContratLocation c, PeriodeLocation per)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        var mvts = await Mouvements(c);
        var res = new List<LigneFactureLocation>();
        foreach (var l in c.Lignes.Where(l => !l.NonRecuperable))
        {
            var calc = LocationCalculs.Calculer(mvts.GetValueOrDefault(l.Id) ?? new(), per, l.Unite, p.LocationJourRetourFacture, p.LocationJoursParMois, p.LocationMinimumFacture);
            if (calc.Unites <= 0) continue;
            var detail = l.Unite == UniteLocation.Forfait ? $"forfait × {calc.QuantiteMax:0.###}"
                : calc.QuantiteJours == calc.Jours ? $"{calc.Jours} jour(s)"
                : $"{calc.QuantiteJours:0.###} jours-article (jusqu'à {calc.QuantiteMax:0.###} article(s))";
            var designation = $"{l.Designation}\nLocation du {per.Du:dd/MM/yyyy} au {per.Au:dd/MM/yyyy} — {detail}";
            res.Add(new LigneFactureLocation(l.Id, null, l.ArticleId, l.CodeArticle, designation, LocationCalculs.LibelleUnite(l.Unite, calc.Unites),
                calc.Unites, l.PrixUnitaireHt, l.RemisePct, l.TauxTvaId, 0, Montant.A3(calc.Unites * l.PrixUnitaireHt * (1 - l.RemisePct / 100))));
        }
        var lignesContrat = c.Lignes.ToDictionary(l => l.Id);
        var nr = await NonRecuperablesAFacturer(c.Id, per.Au).Include(l => l.Article).ToListAsync();
        foreach (var l in nr)
        {
            var lc = l.LigneContratId != null ? lignesContrat.GetValueOrDefault(l.LigneContratId.Value) : c.Lignes.FirstOrDefault(x => x.NonRecuperable && x.ArticleId == l.ArticleId);
            var prix = lc?.PrixUnitaireHt ?? (l.PrixUnitaireHt > 0 ? l.PrixUnitaireHt : l.Article?.PrixVenteHt ?? 0);
            var remise = lc?.RemisePct ?? l.RemisePct;
            res.Add(new LigneFactureLocation(lc?.Id, l.Id, l.ArticleId, l.CodeArticle, $"{l.Designation} (non récupérable)", l.Unite ?? "",
                l.Quantite, prix, remise, l.TauxTvaId ?? lc?.TauxTvaId, l.CoutUnitaire ?? 0, Montant.A3(l.Quantite * prix * (1 - remise / 100))));
        }
        return res;
    }

    public async Task<object> Apercu(int id, DateOnly? du, DateOnly? au)
    {
        var c = await Charger(id) ?? throw new ErreurMetier("Contrat introuvable.");
        var per = await PeriodeParDefaut(c, au);
        if (du != null) per = per with { Du = du.Value };
        var lignes = await Calculer(c, per);
        return new { periode = per, lignes, totalHt = lignes.Sum(l => l.MontantHt) };
    }

    public async Task<Document> Facturer(int id, FacturationLocation f)
    {
        await VerifierActif();
        var c = await Charger(id) ?? throw new ErreurMetier("Contrat introuvable.");
        await acces.Verifier(c.DepotId);
        if (c.Statut != StatutContratLocation.EnCours) throw new ErreurMetier("Seul un contrat en cours se facture.");
        var per = await PeriodeParDefaut(c, f.Au);
        if (f.Du != null)
        {
            if (c.FactureJusquau != null && f.Du <= c.FactureJusquau) throw new ErreurMetier($"Déjà facturé jusqu'au {c.FactureJusquau:dd/MM/yyyy}.");
            per = per with { Du = f.Du.Value };
        }
        if (per.Au < per.Du) throw new ErreurMetier("La fin de période précède son début.");
        if (per.Au > DateOnly.FromDateTime(DateTime.Today).AddDays(366)) throw new ErreurMetier("Fin de période invalide.");
        var lignes = await Calculer(c, per);
        if (lignes.Count == 0) throw new ErreurMetier($"Rien à facturer du {per.Du:dd/MM/yyyy} au {per.Au:dd/MM/yyyy} (aucun matériel chez le client).");

        await using var tx = await db.Database.BeginTransactionAsync();
        var doc = await documents.Creer(new DocumentSaisie(TypeDocument.Facture, c.TierId, DateOnly.FromDateTime(DateTime.Today), null, c.ModePaiementId, null,
            c.Reference, $"Location {c.Numero} du {per.Du:dd/MM/yyyy} au {per.Au:dd/MM/yyyy}", c.RemisePct, true, c.AdresseChantier, null,
            lignes.Select(l => new LigneSaisie(l.ArticleId, l.CodeArticle, l.Designation, l.Unite, l.Quantite, l.PrixUnitaireHt, l.RemisePct, l.TauxTvaId,
                null, null, l.CoutUnitaire, null, l.LigneBonStockId == null)).ToList(), c.DepotId), acces.Login);
        db.FacturesLocation.Add(new FactureLocation { ContratLocationId = c.Id, DocumentId = doc.Id, Du = per.Du, Au = per.Au, MontantHt = lignes.Sum(l => l.MontantHt) });
        var nr = lignes.Where(l => l.LigneBonStockId != null).Select(l => l.LigneBonStockId!.Value).ToList();
        await db.LignesBonStock.Where(l => nr.Contains(l.Id)).ExecuteUpdateAsync(x => x.SetProperty(l => l.FactureId, (int?)doc.Id));
        c.FactureJusquau = per.Au;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return doc;
    }

    /// <summary>Contrats en cours dont la période suivante est échue à la date donnée (facturation groupée).</summary>
    public async Task<List<object>> AFacturer(DateOnly date)
    {
        var res = new List<object>();
        var ids = await db.ContratsLocation.AsNoTracking().Where(c => c.Statut == StatutContratLocation.EnCours && c.Periodicite != PeriodiciteLocation.Manuelle)
            .Select(c => c.Id).ToListAsync();
        foreach (var id in ids)
        {
            var c = (await Charger(id))!;
            if (!await acces.Autorise(c.DepotId)) continue;
            var per = await PeriodeParDefaut(c);
            if (per.Au > date) continue;
            var lignes = await Calculer(c, per);
            if (lignes.Count == 0) continue;
            res.Add(new { c.Id, c.Numero, Client = c.Tier!.NomComplet, c.Periodicite, periode = per, totalHt = lignes.Sum(l => l.MontantHt) });
        }
        return res;
    }

    /// <summary>Bon de sortie brouillon : quantités prévues au contrat non encore sorties.</summary>
    public async Task<BonStock> BonSortie(int id)
    {
        var c = await Charger(id) ?? throw new ErreurMetier("Contrat introuvable.");
        var sortis = await QuantitesParLigne(c, TypeBonStock.LocationSortie);
        var lignes = c.Lignes.Select(l => new { l, reste = l.Quantite - sortis.GetValueOrDefault(l.Id) }).Where(x => x.reste > 0)
            .Select(x => new LigneBonSaisie(x.l.ArticleId, x.l.CodeArticle, x.l.Designation, null, x.reste, 1, null, null, null, null, x.l.NumerosSerie, null,
                x.l.PrixUnitaireHt, x.l.RemisePct, x.l.TauxTvaId, null, x.l.NonRecuperable, x.l.Id)).ToList();
        if (lignes.Count == 0) throw new ErreurMetier("Tout le matériel du contrat est déjà sorti (ajoutez des lignes au contrat pour en sortir davantage).");
        return await bons.Creer(new BonStockSaisie(TypeBonStock.LocationSortie, DateOnly.FromDateTime(DateTime.Today) < c.DateDebut ? c.DateDebut : DateOnly.FromDateTime(DateTime.Today),
            c.DepotId, null, null, null, c.TierId, c.AdresseChantier, null, false, c.Numero, null, lignes, c.Id));
    }

    /// <summary>Bon de retour brouillon : matériel actuellement chez le client.</summary>
    public async Task<BonStock> BonRetour(int id)
    {
        var c = await Charger(id) ?? throw new ErreurMetier("Contrat introuvable.");
        var sortis = await QuantitesParLigne(c, TypeBonStock.LocationSortie);
        var rendus = await QuantitesParLigne(c, TypeBonStock.LocationRetour);
        var lignes = c.Lignes.Where(l => !l.NonRecuperable).Select(l => new { l, reste = sortis.GetValueOrDefault(l.Id) - rendus.GetValueOrDefault(l.Id) }).Where(x => x.reste > 0)
            .Select(x => new LigneBonSaisie(x.l.ArticleId, x.l.CodeArticle, x.l.Designation, null, x.reste, 1, null, null, null, null, null, null,
                0, 0, x.l.TauxTvaId, null, false, x.l.Id)).ToList();
        if (lignes.Count == 0) throw new ErreurMetier("Aucun matériel chez le client.");
        return await bons.Creer(new BonStockSaisie(TypeBonStock.LocationRetour, DateOnly.FromDateTime(DateTime.Today), c.DepotId, null, null, null, c.TierId,
            null, null, false, c.Numero, null, lignes, c.Id));
    }

    async Task<Dictionary<int, decimal>> QuantitesParLigne(ContratLocation c, TypeBonStock type)
    {
        var l = await BonsValides(c.Id).Where(b => b.Type == type).SelectMany(b => b.Lignes).Select(x => new { x.LigneContratId, x.ArticleId, x.NonRecuperable, x.Quantite }).ToListAsync();
        var res = new Dictionary<int, decimal>();
        foreach (var x in l)
        {
            var cible = x.LigneContratId is { } id && c.Lignes.Any(y => y.Id == id) ? id
                : c.Lignes.FirstOrDefault(y => y.ArticleId == x.ArticleId && y.NonRecuperable == x.NonRecuperable)?.Id;
            if (cible != null) res[cible.Value] = res.GetValueOrDefault(cible.Value) + x.Quantite;
        }
        return res;
    }

    /// <summary>Suivi du contrat : par ligne, prévu / sorti / retourné / chez le client ; bons et factures.</summary>
    public async Task<object> Suivi(ContratLocation c)
    {
        var sortis = await QuantitesParLigne(c, TypeBonStock.LocationSortie);
        var rendus = await QuantitesParLigne(c, TypeBonStock.LocationRetour);
        var listeBons = await db.BonsStock.AsNoTracking().Where(b => b.ContratLocationId == c.Id).OrderBy(b => b.Date).ThenBy(b => b.Id)
            .Select(b => new { b.Id, b.Type, b.Numero, b.Statut, b.Date, NbLignes = b.Lignes.Count, Quantite = b.Lignes.Sum(l => l.Quantite) }).ToListAsync();
        var factures = await db.FacturesLocation.AsNoTracking().Where(f => f.ContratLocationId == c.Id).OrderBy(f => f.Du)
            .Join(db.Documents, f => f.DocumentId, d => d.Id, (f, d) => new { f.Du, f.Au, f.MontantHt, d.Id, d.Numero, d.Statut, d.TotalTtc }).ToListAsync();
        return new
        {
            lignes = c.Lignes.Select(l => new
            {
                l.Id, Sorti = sortis.GetValueOrDefault(l.Id), Retourne = rendus.GetValueOrDefault(l.Id),
                ChezClient = l.NonRecuperable ? 0 : sortis.GetValueOrDefault(l.Id) - rendus.GetValueOrDefault(l.Id)
            }),
            bons = listeBons, factures
        };
    }
}
