using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public class ConflitBtp(string message) : Exception(message);
public record ChantierSaisie(int ClientId, int DepotId, string? Libelle, DateOnly DateDebut, DateOnly DateFinPrevue,
    decimal MontantMarcheHt, string? Responsable = null, string? Adresse = null, string? Notes = null, int Version = 0);
public record LotChantierSaisie(string? Code, string? Libelle, decimal BudgetHt, decimal AvancementPct = 0, string? Notes = null, int Version = 0);
public record TacheChantierSaisie(string? Libelle, DateOnly DateDebut, DateOnly DateFin, StatutTacheChantier Statut,
    decimal AvancementPct = 0, int? LotId = null, string? Responsable = null, string? Notes = null, int Version = 0);
public record JournalChantierSaisie(DateOnly Date, int Effectif, decimal Heures, string? Travaux,
    int? LotId = null, string? Meteo = null, string? Incidents = null, int Version = 0);
public record DepenseChantierSaisie(DateOnly Date, CategorieDepenseChantier Categorie, string? Libelle, decimal MontantHt,
    int? LotId = null, int? FournisseurId = null, string? Reference = null, string? Notes = null, int Version = 0);
public record LigneConsommationChantierSaisie(int ArticleId, decimal Quantite, int? LotStockId = null, int? ZoneId = null, string? NumerosSerie = null);
public record ConsommationChantierSaisie(DateOnly Date, List<LigneConsommationChantierSaisie>? Lignes,
    int? LotId = null, string? Notes = null, int Version = 0);
public record VersionBtp(int Version);
public record EtatChantierSaisie(int Version, StatutChantier Statut);
public record AnnulationBtp(int Version, string? Motif);
public record AvancementLotChantierSaisie(int Version, decimal AvancementPct);
public record AvancementTacheChantierSaisie(int Version, StatutTacheChantier Statut, decimal AvancementPct);
public record PieceChantierSaisie(TypePieceChantier Type, int PieceId);

/// <summary>Gestion analytique des chantiers. Chaque écriture est sérialisée par le verrou du chantier.
/// Les DTO terrain sont construits explicitement et ne contiennent aucune propriété financière.</summary>
public partial class BtpService(ErpDbContext db, AccesDepots acces, Droits droits, SequenceService sequences, StockService stock, DocumentService documents)
{
    static DateOnly AujourdHui => DateOnly.FromDateTime(DateTime.Today);
    public async Task VerifierActif()
    {
        if (!await db.Parametres.AsNoTracking().Select(p => p.BtpActive).FirstAsync())
            throw new ErreurMetier("Le module BTP est désactivé (Administration › Modules).");
    }
    async Task Autoriser(ActionDroit action, bool terrain = false)
    {
        await VerifierActif();
        await droits.Exiger(terrain ? Modules.BtpTerrain : Modules.Btp, action);
    }
    async Task DepotAutorise(int id, bool actif = false)
    {
        var ids = await acces.Depots();
        if (ids != null && !ids.Contains(id)) throw new ErreurDroit("Ce dépôt ne vous est pas affecté.");
        if (!await db.Depots.AnyAsync(d => d.Id == id && !d.Virtuel && (!actif || d.Actif)))
            throw new ErreurMetier("Choisissez un dépôt réel et actif pour le chantier.");
    }
    static string? Texte(string? valeur, int longueur, string champ)
    {
        var t = valeur?.Trim();
        if (t?.Length > longueur) throw new ErreurMetier($"{champ} : {longueur} caractères maximum.");
        return string.IsNullOrEmpty(t) ? null : t;
    }
    static string Obligatoire(string? valeur, int longueur, string champ) => Texte(valeur, longueur, champ)
        ?? throw new ErreurMetier($"{champ} est obligatoire.");
    static void Version(int attendue, int actuelle)
    {
        if (attendue != actuelle) throw new ConflitBtp("Cet élément a été modifié entre-temps. Actualisez avant de recommencer.");
    }
    static void MontantValide(decimal montant, string champ, bool positif = false)
    {
        if (montant < 0 || (positif && montant == 0) || montant > 999999999999m || Montant.A3(montant) != montant)
            throw new ErreurMetier($"{champ} : valeur {(positif ? "positive" : "positive ou nulle")} avec trois décimales au maximum.");
    }
    static void Dates(DateOnly debut, DateOnly fin)
    {
        if (debut.Year < 1900 || fin.Year > 2199 || fin < debut) throw new ErreurMetier("La période doit être valide et la fin doit suivre le début.");
    }
    static void Modifiable(Chantier c)
    {
        if (BtpCalculs.EstClos(c.Statut)) throw new ErreurMetier("Un chantier terminé ou annulé est verrouillé.");
    }
    static void EnCours(Chantier c)
    {
        Modifiable(c);
        if (c.Statut != StatutChantier.EnCours) throw new ErreurMetier("Le chantier doit être en cours pour enregistrer cette opération.");
    }
    static void DateOperation(Chantier c, DateOnly date, bool definitive = false)
    {
        if (date.Year < 1900 || date.Year > 2199 || date < c.DateDebut || (definitive && date > AujourdHui))
            throw new ErreurMetier("La date doit suivre le début du chantier et ne peut être future lors de la validation.");
    }
    void Toucher(Chantier c) { c.Version++; c.ModifieLe = DateTime.UtcNow; c.ModifiePar = acces.Login; }
    async Task<Chantier> LireChantier(int id)
    {
        var c = await db.Chantiers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Chantier introuvable.");
        await DepotAutorise(c.DepotId); return c;
    }
    async Task<Chantier> Verrouiller(int id)
    {
        var c = (await db.Chantiers.FromSqlInterpolated($"SELECT * FROM \"Chantiers\" WHERE \"Id\" = {id} FOR UPDATE").ToListAsync())
            .FirstOrDefault() ?? throw new ErreurMetier("Chantier introuvable.");
        await DepotAutorise(c.DepotId); return c;
    }
    async Task VerifierLot(int chantierId, int? lotId)
    {
        if (lotId != null && !await db.LotsChantier.AnyAsync(l => l.Id == lotId && l.ChantierId == chantierId))
            throw new ErreurMetier("Ce lot n'appartient pas au chantier.");
    }
    async Task<IQueryable<Chantier>> ChantiersAutorises(int? depotId = null, StatutChantier? statut = null, string? q = null)
    {
        var ids = await acces.Depots();
        var query = db.Chantiers.AsNoTracking().Where(c => ids == null || ids.Contains(c.DepotId));
        if (depotId != null) { await DepotAutorise(depotId.Value); query = query.Where(c => c.DepotId == depotId); }
        if (statut != null) query = query.Where(c => c.Statut == statut);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var terme = q.Trim().ToLower();
            query = query.Where(c => c.Numero.ToLower().Contains(terme) || c.Libelle.ToLower().Contains(terme) || c.ClientNom.ToLower().Contains(terme));
        }
        return query;
    }
    async Task<Dictionary<int, SyntheseChantier>> Syntheses(List<Chantier> chantiers)
    {
        var ids = chantiers.Select(c => c.Id).ToList();
        var lots = (await db.LotsChantier.AsNoTracking().Where(x => ids.Contains(x.ChantierId)).ToListAsync()).ToLookup(x => x.ChantierId);
        var taches = (await db.TachesChantier.AsNoTracking().Where(x => ids.Contains(x.ChantierId)).ToListAsync()).ToLookup(x => x.ChantierId);
        var depenses = (await db.DepensesChantier.AsNoTracking().Where(x => ids.Contains(x.ChantierId)).ToListAsync()).ToLookup(x => x.ChantierId);
        var consommations = (await db.ConsommationsChantier.AsNoTracking().Where(x => ids.Contains(x.ChantierId)).ToListAsync()).ToLookup(x => x.ChantierId);
        var pointages = (await db.PointagesChantier.AsNoTracking().Where(x => ids.Contains(x.ChantierId) && x.Statut == StatutCoutChantier.Validee).ToListAsync()).ToLookup(x => x.ChantierId);
        return chantiers.ToDictionary(c => c.Id, c => BtpCalculs.Synthese(c, lots[c.Id], taches[c.Id], depenses[c.Id], consommations[c.Id], AujourdHui, pointages[c.Id]));
    }
    static object SyntheseTerrain(SyntheseChantier s) => new { s.AvancementPct, s.TachesTotal, s.TachesTerminees, s.TachesEnRetard };
    static object Entete(Chantier c, SyntheseChantier s, bool terrain) => terrain
        ? new { c.Id, c.Numero, c.Libelle, c.ClientId, c.ClientNom, c.DepotId, c.Responsable, c.Adresse, c.DateDebut, c.DateFinPrevue, c.Statut, c.Version,
            Synthese = SyntheseTerrain(s) }
        : new { c.Id, c.Numero, c.Libelle, c.ClientId, c.ClientNom, c.DepotId, c.Responsable, c.Adresse, c.DateDebut, c.DateFinPrevue,
            c.MontantMarcheHt, c.Notes, c.Statut, c.Version, c.CreeLe, c.ModifieLe, Synthese = s };
    static object LotVue(LotChantier l, bool terrain) => terrain
        ? new { l.Id, l.ChantierId, l.Code, l.Libelle, l.AvancementPct, l.Version }
        : l;
    static object TacheVue(TacheChantier t, bool terrain) => terrain
        ? new { t.Id, t.ChantierId, t.LotId, t.Libelle, t.Responsable, t.DateDebut, t.DateFin, t.Statut, t.AvancementPct, t.Version }
        : t;

    public async Task<object> Contexte()
    {
        await VerifierActif();
        var gestion = await droits.Peut(Modules.Btp, ActionDroit.Lire);
        if (!gestion) await droits.Exiger(Modules.BtpTerrain, ActionDroit.Lire);
        var depots = await (await acces.FiltrerDepots(db.Depots.AsNoTracking())).Where(d => d.Actif && !d.Virtuel)
            .OrderBy(d => d.Code).Select(d => new { d.Id, d.Code, d.Libelle }).ToListAsync();
        var articles = gestion ? await (await acces.FiltrerArticles(db.Articles.AsNoTracking()))
            .Where(a => a.Actif && !a.EstModele && a.GereStock && a.Type == TypeArticle.Article)
            .OrderBy(a => a.Designation).Select(a => new { a.Id, a.Code, a.Designation, a.Suivi }).ToListAsync() : [];
        var clients = gestion ? await db.Tiers.AsNoTracking().Where(t => t.Actif && t.EstClient && !t.Bloque)
            .OrderBy(t => t.RaisonSociale).Select(t => new { t.Id, t.Code, t.RaisonSociale }).ToListAsync() : [];
        var fournisseurs = gestion ? await db.Tiers.AsNoTracking().Where(t => t.Actif && t.EstFournisseur && !t.Bloque)
            .OrderBy(t => t.RaisonSociale).Select(t => new { t.Id, t.Code, t.RaisonSociale }).ToListAsync() : [];
        return new { Gestion = gestion, Depots = depots, Clients = clients, Fournisseurs = fournisseurs, Articles = articles };
    }
    public async Task<object> Chantiers(int? depotId, StatutChantier? statut, string? q, bool terrain = false)
    {
        await Autoriser(ActionDroit.Lire, terrain);
        var cs = await (await ChantiersAutorises(depotId, statut, q)).OrderByDescending(c => c.Id).ToListAsync();
        var syntheses = await Syntheses(cs);
        return cs.Select(c => Entete(c, syntheses[c.Id], terrain)).ToList();
    }
    public async Task<object> TableauDeBord(int? depotId)
    {
        await Autoriser(ActionDroit.Lire);
        var cs = await (await ChantiersAutorises(depotId)).ToListAsync();
        var syntheses = await Syntheses(cs);
        var actifs = cs.Where(c => c.Statut != StatutChantier.Annule).ToList();
        var ids = actifs.Select(c => c.Id).ToList();
        return new
        {
            ChantiersTotal = cs.Count, ChantiersEnCours = cs.Count(c => c.Statut == StatutChantier.EnCours),
            ChantiersTermines = cs.Count(c => c.Statut == StatutChantier.Termine),
            BudgetHt = actifs.Sum(c => syntheses[c.Id].BudgetHt), CoutReelHt = actifs.Sum(c => syntheses[c.Id].CoutReelHt),
            MontantMarcheHt = actifs.Sum(c => c.MontantMarcheHt), TachesEnRetard = actifs.Sum(c => syntheses[c.Id].TachesEnRetard),
            DepensesAValider = await db.DepensesChantier.CountAsync(d => ids.Contains(d.ChantierId) && d.Statut == StatutCoutChantier.Brouillon),
            ConsommationsAValider = await db.ConsommationsChantier.CountAsync(d => ids.Contains(d.ChantierId) && d.Statut == StatutCoutChantier.Brouillon)
        };
    }
    public async Task<object> Dossier(int id, bool terrain = false)
    {
        await Autoriser(ActionDroit.Lire, terrain);
        var c = await LireChantier(id);
        var lots = await db.LotsChantier.AsNoTracking().Where(l => l.ChantierId == id).OrderBy(l => l.Code).ToListAsync();
        var taches = await db.TachesChantier.AsNoTracking().Where(t => t.ChantierId == id).OrderBy(t => t.DateDebut).ThenBy(t => t.Id).ToListAsync();
        var journal = await db.JournalChantier.AsNoTracking().Where(j => j.ChantierId == id).OrderByDescending(j => j.Date).ThenByDescending(j => j.Id).ToListAsync();
        if (terrain)
        {
            var s = BtpCalculs.Synthese(c, lots, taches, [], [], AujourdHui);
            return new { c.Id, c.Numero, c.Libelle, c.ClientId, c.ClientNom, c.DepotId, c.Responsable, c.Adresse, c.DateDebut, c.DateFinPrevue,
                c.Statut, c.Version, Synthese = SyntheseTerrain(s), Lots = lots.Select(l => LotVue(l, true)), Taches = taches.Select(t => TacheVue(t, true)), Journal = journal };
        }
        var depenses = await db.DepensesChantier.AsNoTracking().Where(d => d.ChantierId == id).OrderByDescending(d => d.Date).ThenByDescending(d => d.Id).ToListAsync();
        var consommations = await db.ConsommationsChantier.AsNoTracking().Include(d => d.Lignes).Where(d => d.ChantierId == id).OrderByDescending(d => d.Date).ThenByDescending(d => d.Id).ToListAsync();
        var lotsStockIds = consommations.SelectMany(d => d.Lignes).Where(l => l.LotStockId != null).Select(l => l.LotStockId!.Value).Distinct().ToList();
        var zonesIds = consommations.SelectMany(d => d.Lignes).Where(l => l.ZoneId != null).Select(l => l.ZoneId!.Value).Distinct().ToList();
        var lotsStock = await db.Lots.AsNoTracking().Where(l => lotsStockIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Numero);
        var zones = await db.Zones.AsNoTracking().Where(z => zonesIds.Contains(z.Id) && z.DepotId == c.DepotId)
            .ToDictionaryAsync(z => z.Id, z => z.Code + " — " + z.Libelle);
        var pieces = new List<object>();
        foreach (var p in await db.PiecesChantier.AsNoTracking().Where(p => p.ChantierId == id).OrderByDescending(p => p.Id).ToListAsync())
            pieces.Add(await PieceVue(c, p));
        return new { c.Id, c.Numero, c.Libelle, c.ClientId, c.ClientNom, c.DepotId, c.Responsable, c.Adresse, c.DateDebut, c.DateFinPrevue,
            c.MontantMarcheHt, c.Notes, c.Statut, c.Version, c.CreeLe, c.ModifieLe, c.CreePar, c.ModifiePar, c.TermineLe, c.AnnuleLe, c.AnnulePar, c.MotifAnnulation,
            Synthese = BtpCalculs.Synthese(c, lots, taches, depenses, consommations, AujourdHui,
                await db.PointagesChantier.AsNoTracking().Where(x => x.ChantierId == id && x.Statut == StatutCoutChantier.Validee).ToListAsync()), Lots = lots, Taches = taches, Journal = journal,
            Depenses = depenses,
            Consommations = consommations.Select(d => new { d.Id, d.ChantierId, d.Numero, d.DepotId, d.LotId, d.Date, d.Notes, d.Statut,
                d.CoutTotalHt, d.Version, d.CreeLe, d.CreePar, d.ValideeLe, d.ValideePar, d.AnnuleeLe, d.AnnuleePar, d.MotifAnnulation,
                Lignes = d.Lignes.Select(l => new { l.Id, l.ConsommationId, l.ArticleId, l.Code, l.Designation, l.Quantite,
                    l.LotStockId, LotStockNumero = lotsStock.GetValueOrDefault(l.LotStockId ?? 0),
                    l.ZoneId, ZoneLibelle = zones.GetValueOrDefault(l.ZoneId ?? 0), l.NumerosSerie, l.CoutUnitaire, l.CoutTotalHt }) }),
            Pieces = pieces };
    }
    public async Task<object> Planning(int? depotId, DateOnly? du, DateOnly? au, bool terrain = false)
    {
        await Autoriser(ActionDroit.Lire, terrain);
        if (du != null && au != null) Dates(du.Value, au.Value);
        var cs = await (await ChantiersAutorises(depotId)).Where(c => c.Statut != StatutChantier.Annule).ToDictionaryAsync(c => c.Id);
        var ids = cs.Keys.ToList();
        var ts = await db.TachesChantier.AsNoTracking().Where(t => ids.Contains(t.ChantierId) && (du == null || t.DateFin >= du)
            && (au == null || t.DateDebut <= au)).OrderBy(t => t.DateDebut).ThenBy(t => t.Id).ToListAsync();
        return ts.Select(t => new { t.Id, t.ChantierId, ChantierNumero = cs[t.ChantierId].Numero, ChantierLibelle = cs[t.ChantierId].Libelle,
            cs[t.ChantierId].DepotId, t.LotId, t.Libelle, t.Responsable, t.DateDebut, t.DateFin, t.Statut, t.AvancementPct, t.Version }).ToList();
    }

    public async Task<object> EnregistrerChantier(int? id, ChantierSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        await DepotAutorise(s.DepotId, true);
        Dates(s.DateDebut, s.DateFinPrevue); MontantValide(s.MontantMarcheHt, "Montant du marché HT");
        var client = await db.Tiers.AsNoTracking().FirstOrDefaultAsync(t => t.Id == s.ClientId && t.Actif && t.EstClient && !t.Bloque)
            ?? throw new ErreurMetier("Choisissez un client actif et non bloqué.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = id == null ? new Chantier { CreePar = acces.Login } : await Verrouiller(id.Value);
        if (id != null)
        {
            Modifiable(c); Version(s.Version, c.Version);
            if ((s.ClientId != c.ClientId || s.DepotId != c.DepotId) && (c.Statut != StatutChantier.Brouillon
                || await db.PiecesChantier.AnyAsync(x => x.ChantierId == id)
                || await db.ConsommationsChantier.AnyAsync(x => x.ChantierId == id)
                || await db.DepensesChantier.AnyAsync(x => x.ChantierId == id)
                || await db.JournalChantier.AnyAsync(x => x.ChantierId == id)))
                throw new ErreurMetier("Le client et le dépôt d'un chantier ayant un historique ne peuvent plus être changés.");
            if (await db.TachesChantier.AnyAsync(t => t.ChantierId == id && (t.DateDebut < s.DateDebut || t.DateFin > s.DateFinPrevue))
                || await db.JournalChantier.AnyAsync(t => t.ChantierId == id && t.Date < s.DateDebut)
                || await db.DepensesChantier.AnyAsync(t => t.ChantierId == id && t.Date < s.DateDebut)
                || await db.ConsommationsChantier.AnyAsync(t => t.ChantierId == id && t.Date < s.DateDebut))
                throw new ErreurMetier("Cette période exclut des tâches ou des opérations déjà enregistrées.");
            Toucher(c);
        }
        c.Libelle = Obligatoire(s.Libelle, 180, "Le libellé du chantier"); c.ClientId = client.Id; c.ClientNom = client.NomComplet;
        c.DepotId = s.DepotId; c.Responsable = Texte(s.Responsable, 140, "Responsable"); c.Adresse = Texte(s.Adresse, 600, "Adresse");
        c.DateDebut = s.DateDebut; c.DateFinPrevue = s.DateFinPrevue; c.MontantMarcheHt = s.MontantMarcheHt; c.Notes = Texte(s.Notes, 4000, "Notes");
        if (id == null) { c.Numero = await sequences.Suivant("CHN", AujourdHui); db.Chantiers.Add(c); }
        await db.SaveChangesAsync(); await tx.CommitAsync(); return new { c.Id, c.Version };
    }
    public async Task<object> Etat(int id, EtatChantierSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(id);
        if (c.Statut == s.Statut) return new { c.Id, c.Version };
        Modifiable(c); Version(s.Version, c.Version); BtpCalculs.VerifierTransition(c.Statut, s.Statut);
        if (s.Statut == StatutChantier.Termine)
        {
            if (await db.TachesChantier.AnyAsync(t => t.ChantierId == id && t.Statut != StatutTacheChantier.Terminee)
                || await db.LotsChantier.AnyAsync(l => l.ChantierId == id && l.AvancementPct != 100))
                throw new ErreurMetier("Terminez toutes les tâches et portez les lots à 100 % avant de clôturer le chantier.");
            if (await db.DepensesChantier.AnyAsync(d => d.ChantierId == id && d.Statut == StatutCoutChantier.Brouillon)
                || await db.ConsommationsChantier.AnyAsync(d => d.ChantierId == id && d.Statut == StatutCoutChantier.Brouillon))
                throw new ErreurMetier("Validez ou annulez les dépenses et consommations en brouillon avant de clôturer.");
            c.TermineLe = DateTime.UtcNow;
        }
        c.Statut = s.Statut; Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { c.Id, c.Version };
    }
    public async Task<object> AnnulerChantier(int id, AnnulationBtp s)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(id);
        if (c.Statut == StatutChantier.Annule) return new { c.Id, c.Version };
        Modifiable(c); Version(s.Version, c.Version);
        if (await db.DepensesChantier.AnyAsync(d => d.ChantierId == id && d.Statut == StatutCoutChantier.Validee)
            || await db.ConsommationsChantier.AnyAsync(d => d.ChantierId == id && d.Statut == StatutCoutChantier.Validee))
            throw new ErreurMetier("Annulez d'abord les dépenses et consommations validées pour conserver la cohérence des coûts et du stock.");
        c.MotifAnnulation = Obligatoire(s.Motif, 1000, "Le motif d'annulation"); c.AnnuleLe = DateTime.UtcNow; c.AnnulePar = acces.Login;
        c.Statut = StatutChantier.Annule; Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { c.Id, c.Version };
    }
    public async Task<object> EnregistrerLot(int chantierId, int? id, LotChantierSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        MontantValide(s.BudgetHt, "Budget HT"); BtpCalculs.VerifierAvancement(s.AvancementPct);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        var l = id == null ? new LotChantier { ChantierId = chantierId } : await db.LotsChantier.FirstOrDefaultAsync(l => l.Id == id && l.ChantierId == chantierId)
            ?? throw new ErreurMetier("Lot de chantier introuvable.");
        if (id != null) { Version(s.Version, l.Version); l.Version++; }
        if (s.AvancementPct != l.AvancementPct) EnCours(c);
        l.Code = Obligatoire(s.Code, 40, "Le code du lot").ToUpperInvariant(); l.Libelle = Obligatoire(s.Libelle, 180, "Le libellé du lot");
        if (await db.LotsChantier.AnyAsync(x => x.ChantierId == chantierId && x.Code == l.Code && x.Id != l.Id))
            throw new ErreurMetier("Ce code de lot existe déjà dans le chantier.");
        l.BudgetHt = s.BudgetHt; l.AvancementPct = s.AvancementPct; l.Notes = Texte(s.Notes, 4000, "Notes");
        l.ModifieLe = DateTime.UtcNow; l.ModifiePar = acces.Login; if (id == null) db.LotsChantier.Add(l);
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { l.Id, l.Version };
    }
    public async Task<object> SupprimerLot(int chantierId, int id, int version)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        var l = await db.LotsChantier.FirstOrDefaultAsync(l => l.Id == id && l.ChantierId == chantierId) ?? throw new ErreurMetier("Lot de chantier introuvable.");
        Version(version, l.Version);
        if (l.AvancementPct != 0 || await db.TachesChantier.AnyAsync(x => x.LotId == id) || await db.JournalChantier.AnyAsync(x => x.LotId == id)
            || await db.DepensesChantier.AnyAsync(x => x.LotId == id) || await db.ConsommationsChantier.AnyAsync(x => x.LotId == id))
            throw new ErreurMetier("Ce lot a un historique ou des éléments associés et ne peut pas être supprimé.");
        db.LotsChantier.Remove(l); Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { Id = id, Supprime = true };
    }
    public async Task<object> EnregistrerTache(int chantierId, int? id, TacheChantierSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        Dates(s.DateDebut, s.DateFin); BtpCalculs.VerifierTache(s.Statut, s.AvancementPct);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c); await VerifierLot(chantierId, s.LotId);
        if (s.DateDebut < c.DateDebut || s.DateFin > c.DateFinPrevue)
            throw new ErreurMetier("La tâche doit être planifiée dans la période du chantier.");
        var t = id == null ? new TacheChantier { ChantierId = chantierId } : await db.TachesChantier.FirstOrDefaultAsync(t => t.Id == id && t.ChantierId == chantierId)
            ?? throw new ErreurMetier("Tâche introuvable.");
        if (id != null) { Version(s.Version, t.Version); t.Version++; }
        if (t.Statut != s.Statut || t.AvancementPct != s.AvancementPct) EnCours(c);
        t.LotId = s.LotId; t.Libelle = Obligatoire(s.Libelle, 180, "Le libellé de la tâche"); t.Responsable = Texte(s.Responsable, 140, "Responsable");
        t.DateDebut = s.DateDebut; t.DateFin = s.DateFin; t.Statut = s.Statut; t.AvancementPct = s.AvancementPct;
        t.Notes = Texte(s.Notes, 4000, "Notes"); t.ModifieLe = DateTime.UtcNow; t.ModifiePar = acces.Login;
        if (id == null) db.TachesChantier.Add(t);
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { t.Id, t.Version };
    }
    public async Task<object> SupprimerTache(int chantierId, int id, int version)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        var t = await db.TachesChantier.FirstOrDefaultAsync(t => t.Id == id && t.ChantierId == chantierId) ?? throw new ErreurMetier("Tâche introuvable.");
        Version(version, t.Version);
        if (t.Statut != StatutTacheChantier.AFaire || t.AvancementPct != 0) throw new ErreurMetier("Une tâche commencée ne peut plus être supprimée.");
        db.TachesChantier.Remove(t); Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { Id = id, Supprime = true };
    }
    public async Task<object> AvancementLot(int chantierId, int id, AvancementLotChantierSaisie s)
    {
        await Autoriser(ActionDroit.Modifier, true); BtpCalculs.VerifierAvancement(s.AvancementPct);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); EnCours(c);
        var l = await db.LotsChantier.FirstOrDefaultAsync(l => l.Id == id && l.ChantierId == chantierId) ?? throw new ErreurMetier("Lot de chantier introuvable.");
        Version(s.Version, l.Version); l.AvancementPct = s.AvancementPct; l.Version++; l.ModifieLe = DateTime.UtcNow; l.ModifiePar = acces.Login;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { l.Id, l.Version };
    }
    public async Task<object> AvancementTache(int chantierId, int id, AvancementTacheChantierSaisie s)
    {
        await Autoriser(ActionDroit.Modifier, true); BtpCalculs.VerifierTache(s.Statut, s.AvancementPct);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); EnCours(c);
        var t = await db.TachesChantier.FirstOrDefaultAsync(t => t.Id == id && t.ChantierId == chantierId) ?? throw new ErreurMetier("Tâche introuvable.");
        Version(s.Version, t.Version); t.Statut = s.Statut; t.AvancementPct = s.AvancementPct; t.Version++; t.ModifieLe = DateTime.UtcNow; t.ModifiePar = acces.Login;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { t.Id, t.Version };
    }
    public async Task<object> EnregistrerJournal(int chantierId, int? id, JournalChantierSaisie s, bool terrain = false)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier, terrain);
        if (s.Effectif < 0 || s.Effectif > 10000) throw new ErreurMetier("L'effectif doit être compris entre 0 et 10 000.");
        MontantValide(s.Heures, "Heures");
        if (s.Heures > s.Effectif * 24m) throw new ErreurMetier("Les heures cumulées ne peuvent pas dépasser 24 heures par personne et par jour.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); EnCours(c); DateOperation(c, s.Date, true); await VerifierLot(chantierId, s.LotId);
        var j = id == null ? new JournalChantier { ChantierId = chantierId, CreePar = acces.Login } : await db.JournalChantier.FirstOrDefaultAsync(j => j.Id == id && j.ChantierId == chantierId)
            ?? throw new ErreurMetier("Compte rendu introuvable.");
        if (id != null) { Version(s.Version, j.Version); j.Version++; }
        j.LotId = s.LotId; j.Date = s.Date; j.Meteo = Texte(s.Meteo, 120, "Météo"); j.Effectif = s.Effectif; j.Heures = s.Heures;
        j.Travaux = Obligatoire(s.Travaux, 6000, "Les travaux réalisés"); j.Incidents = Texte(s.Incidents, 4000, "Incidents");
        j.ModifieLe = DateTime.UtcNow; j.ModifiePar = acces.Login; if (id == null) db.JournalChantier.Add(j);
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { j.Id, j.Version };
    }

    public async Task<object> EnregistrerDepense(int chantierId, int? id, DepenseChantierSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        MontantValide(s.MontantHt, "Montant HT", true);
        if (!Enum.IsDefined(s.Categorie)) throw new ErreurMetier("Catégorie de dépense inconnue.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c); DateOperation(c, s.Date); await VerifierLot(chantierId, s.LotId);
        if (s.FournisseurId != null && !await db.Tiers.AnyAsync(t => t.Id == s.FournisseurId && t.Actif && t.EstFournisseur && !t.Bloque))
            throw new ErreurMetier("Choisissez un fournisseur actif et non bloqué.");
        var d = id == null ? new DepenseChantier { ChantierId = chantierId, CreePar = acces.Login } : await db.DepensesChantier.FirstOrDefaultAsync(d => d.Id == id && d.ChantierId == chantierId)
            ?? throw new ErreurMetier("Dépense introuvable.");
        if (id != null)
        {
            Version(s.Version, d.Version);
            if (d.Statut != StatutCoutChantier.Brouillon) throw new ErreurMetier("Seule une dépense en brouillon est modifiable.");
            d.Version++;
        }
        d.LotId = s.LotId; d.Date = s.Date; d.Categorie = s.Categorie; d.MontantHt = s.MontantHt; d.FournisseurId = s.FournisseurId;
        d.Libelle = Obligatoire(s.Libelle, 240, "Le libellé de la dépense"); d.Reference = Texte(s.Reference, 140, "Référence"); d.Notes = Texte(s.Notes, 4000, "Notes");
        if (id == null) db.DepensesChantier.Add(d);
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { d.Id, d.Version };
    }
    public async Task<object> ValiderDepense(int chantierId, int id, VersionBtp s)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId);
        var d = await db.DepensesChantier.FirstOrDefaultAsync(d => d.Id == id && d.ChantierId == chantierId) ?? throw new ErreurMetier("Dépense introuvable.");
        if (d.Statut == StatutCoutChantier.Validee) return new { d.Id, d.Version };
        EnCours(c); Version(s.Version, d.Version);
        if (d.Statut != StatutCoutChantier.Brouillon) throw new ErreurMetier("Cette dépense ne peut plus être validée.");
        DateOperation(c, d.Date, true); d.Statut = StatutCoutChantier.Validee; d.ValideeLe = DateTime.UtcNow; d.ValideePar = acces.Login; d.Version++;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { d.Id, d.Version };
    }
    public async Task<object> AnnulerDepense(int chantierId, int id, AnnulationBtp s)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId);
        var d = await db.DepensesChantier.FirstOrDefaultAsync(d => d.Id == id && d.ChantierId == chantierId) ?? throw new ErreurMetier("Dépense introuvable.");
        if (d.Statut == StatutCoutChantier.Annulee) return new { d.Id, d.Version };
        Modifiable(c); Version(s.Version, d.Version);
        if (await db.SituationsSousTraitance.AnyAsync(x => x.DepenseId == id && x.Statut == StatutCoutChantier.Validee))
            throw new ErreurMetier("Cette dépense provient d'une situation de sous-traitance : annulez la situation depuis l'onglet Sous-traitance.");
        d.MotifAnnulation = Obligatoire(s.Motif, 1000, "Le motif d'annulation"); d.Statut = StatutCoutChantier.Annulee;
        d.AnnuleeLe = DateTime.UtcNow; d.AnnuleePar = acces.Login; d.Version++;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { d.Id, d.Version };
    }
    static List<string> Series(string? numeros) => (numeros ?? "").Split([',', ';', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    async Task<Article> ArticleConsommable(int id)
    {
        var a = await (await acces.FiltrerArticles(db.Articles.AsNoTracking())).FirstOrDefaultAsync(a => a.Id == id && a.Actif && !a.EstModele && a.GereStock && a.Type == TypeArticle.Article)
            ?? throw new ErreurMetier("Article indisponible ou non géré en stock.");
        return a;
    }
    async Task VerifierTracabilite(Chantier c, Article a, LigneConsommationChantierSaisie l, bool definitive)
    {
        MontantValide(l.Quantite, "Quantité", true);
        if (l.ZoneId != null && !await db.Zones.AnyAsync(z => z.Id == l.ZoneId && z.DepotId == c.DepotId && z.Actif))
            throw new ErreurMetier("Cette zone est inactive ou n'appartient pas au dépôt du chantier.");
        if (l.LotStockId != null)
        {
            if (a.Suivi != TypeSuivi.Lot) throw new ErreurMetier("Cet article n'est pas suivi par lot.");
            var lot = await db.Lots.AsNoTracking().FirstOrDefaultAsync(x => x.Id == l.LotStockId && x.ArticleId == a.Id)
                ?? throw new ErreurMetier("Ce lot de stock n'appartient pas à l'article.");
            if (lot.Bloque || (lot.DateExpiration != null && lot.DateExpiration < AujourdHui))
                throw new ErreurMetier("Un lot bloqué ou expiré ne peut pas être consommé sur un chantier.");
            if (!await db.Stocks.AnyAsync(x => x.ArticleId == a.Id && x.DepotId == c.DepotId && x.LotId == lot.Id))
                throw new ErreurMetier("Ce lot n'est pas affecté au dépôt du chantier.");
        }
        var series = Series(l.NumerosSerie);
        if (a.Suivi == TypeSuivi.Serie)
        {
            if (series.Count != l.Quantite || series.Distinct(StringComparer.Ordinal).Count() != series.Count)
                throw new ErreurMetier("Indiquez exactement un numéro de série distinct par unité consommée.");
            if (definitive)
            {
                var disponibles = await db.NumerosSerie.CountAsync(x => x.ArticleId == a.Id && series.Contains(x.Numero)
                    && x.DepotId == c.DepotId && x.Statut == StatutSerie.EnStock && (l.ZoneId == null || x.ZoneId == l.ZoneId)
                    && (x.DateExpiration == null || x.DateExpiration >= AujourdHui));
                if (disponibles != series.Count) throw new ErreurMetier("Au moins un numéro de série est indisponible dans le dépôt ou la zone du chantier.");
            }
        }
        else if (series.Count != 0) throw new ErreurMetier("Cet article n'est pas suivi par numéro de série.");
    }
    public async Task<object> StockDisponible(int chantierId, int articleId)
    {
        await Autoriser(ActionDroit.Lire);
        var c = await LireChantier(chantierId); var a = await ArticleConsommable(articleId);
        var aujourdhui = AujourdHui;
        var lignes = await db.Stocks.AsNoTracking().Include(s => s.Lot).Where(s => s.ArticleId == articleId && s.DepotId == c.DepotId).ToListAsync();
        var eligibles = lignes.Where(l => l.Lot == null || (!l.Lot.Bloque && (l.Lot.DateExpiration == null || l.Lot.DateExpiration >= aujourdhui))).ToList();
        return new
        {
            QuantiteDisponible = eligibles.Sum(l => l.Quantite),
            Lots = eligibles.Where(l => l.Lot != null).GroupBy(l => l.LotId).Select(g => new { Id = g.Key, g.First().Lot!.Numero,
                Quantite = g.Sum(l => l.Quantite), g.First().Lot!.DateExpiration }).ToList(),
            Zones = await db.Zones.AsNoTracking().Where(z => z.DepotId == c.DepotId && z.Actif).OrderBy(z => z.Code).Select(z => new { z.Id, z.Code, z.Libelle }).ToListAsync(),
            Series = a.Suivi == TypeSuivi.Serie ? await db.NumerosSerie.AsNoTracking().Where(s => s.ArticleId == articleId && s.DepotId == c.DepotId && s.Statut == StatutSerie.EnStock
                && (s.DateExpiration == null || s.DateExpiration >= aujourdhui))
                .OrderBy(s => s.Numero).Select(s => new { s.Id, s.Numero, s.LotId, s.ZoneId }).ToListAsync() : []
        };
    }
    public async Task<object> EnregistrerConsommation(int chantierId, int? id, ConsommationChantierSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        if (s.Lignes == null || s.Lignes.Count == 0 || s.Lignes.Count > 200 || s.Lignes.Any(l => l == null))
            throw new ErreurMetier("La consommation doit comporter de 1 à 200 lignes complètes.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c); DateOperation(c, s.Date); await VerifierLot(chantierId, s.LotId);
        var d = id == null ? new ConsommationChantier { ChantierId = chantierId, DepotId = c.DepotId, CreePar = acces.Login } :
            await db.ConsommationsChantier.Include(d => d.Lignes).FirstOrDefaultAsync(d => d.Id == id && d.ChantierId == chantierId)
            ?? throw new ErreurMetier("Consommation introuvable.");
        if (id != null)
        {
            Version(s.Version, d.Version);
            if (d.Statut != StatutCoutChantier.Brouillon) throw new ErreurMetier("Seule une consommation en brouillon est modifiable.");
            d.Version++;
        }
        var lignes = new List<LigneConsommationChantier>();
        var numerosUtilises = new HashSet<(int, string)>();
        foreach (var saisie in s.Lignes)
        {
            var a = await ArticleConsommable(saisie.ArticleId); await VerifierTracabilite(c, a, saisie, false);
            foreach (var num in Series(saisie.NumerosSerie))
                if (!numerosUtilises.Add((a.Id, num))) throw new ErreurMetier("Un numéro de série apparaît dans plusieurs lignes.");
            lignes.Add(new LigneConsommationChantier { ArticleId = a.Id, Code = a.Code, Designation = a.Designation, Quantite = saisie.Quantite,
                LotStockId = saisie.LotStockId, ZoneId = saisie.ZoneId, NumerosSerie = Texte(saisie.NumerosSerie, 12000, "Numéros de série") });
        }
        if (id != null) db.LignesConsommationChantier.RemoveRange(d.Lignes);
        d.Lignes = lignes; d.LotId = s.LotId; d.Date = s.Date; d.Notes = Texte(s.Notes, 4000, "Notes");
        if (id == null) { d.Numero = await sequences.Suivant("CSC", s.Date); db.ConsommationsChantier.Add(d); }
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { d.Id, d.Version };
    }
    public async Task<object> ValiderConsommation(int chantierId, int id, VersionBtp s)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId);
        var d = await db.ConsommationsChantier.Include(d => d.Lignes).FirstOrDefaultAsync(d => d.Id == id && d.ChantierId == chantierId)
            ?? throw new ErreurMetier("Consommation introuvable.");
        if (d.Statut == StatutCoutChantier.Validee) return new { d.Id, d.Version };
        EnCours(c); Version(s.Version, d.Version); DateOperation(c, d.Date, true); await DepotAutorise(c.DepotId, true);
        if (d.Statut != StatutCoutChantier.Brouillon || d.DepotId != c.DepotId || d.Lignes.Count == 0)
            throw new ErreurMetier("Cette consommation ne peut plus être validée.");
        // Ordre stable des articles : deux chantiers consommant les mêmes références ne se verrouillent pas en sens inverse.
        foreach (var l in d.Lignes.OrderBy(l => l.ArticleId).ThenBy(l => l.Id))
        {
            var a = await ArticleConsommable(l.ArticleId);
            await VerifierTracabilite(c, a, new(l.ArticleId, l.Quantite, l.LotStockId, l.ZoneId, l.NumerosSerie), true);
            var dernierMouvement = await db.Mouvements.Where(m => m.ConsommationChantierId == d.Id).MaxAsync(m => (int?)m.Id) ?? 0;
            l.CoutUnitaire = await stock.Sortir(new SortieStock(l.ArticleId, d.DepotId, l.Quantite, l.LotStockId, l.ZoneId, Series(l.NumerosSerie)),
                new Contexte(TypeMouvement.ConsommationChantier, d.Numero, $"Chantier {c.Numero}", ConsommationChantierId: d.Id));
            // Même avec stock négatif autorisé, le lot choisi automatiquement ne doit être ni bloqué ni expiré.
            if (await db.Mouvements.AnyAsync(m => m.ConsommationChantierId == d.Id && m.Id > dernierMouvement
                && m.Type == TypeMouvement.ConsommationChantier && m.Lot != null
                && (m.Lot.Bloque || (m.Lot.DateExpiration != null && m.Lot.DateExpiration < AujourdHui))))
                throw new ErreurMetier("La sortie utiliserait un lot bloqué ou expiré. Choisissez un lot utilisable.");
            // Somme des allocations réelles : ne pas multiplier un coût moyen déjà arrondi par la quantité.
            l.CoutTotalHt = Montant.A3(await db.Mouvements.Where(m => m.ConsommationChantierId == d.Id && m.Id > dernierMouvement
                && m.Type == TypeMouvement.ConsommationChantier).SumAsync(m => -m.Quantite * m.CoutUnitaire));
        }
        d.CoutTotalHt = Montant.A3(d.Lignes.Sum(l => l.CoutTotalHt)); d.Statut = StatutCoutChantier.Validee;
        d.ValideeLe = DateTime.UtcNow; d.ValideePar = acces.Login; d.Version++;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { d.Id, d.Version };
    }
    public async Task<object> AnnulerConsommation(int chantierId, int id, AnnulationBtp s)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId);
        var d = await db.ConsommationsChantier.FirstOrDefaultAsync(d => d.Id == id && d.ChantierId == chantierId)
            ?? throw new ErreurMetier("Consommation introuvable.");
        if (d.Statut == StatutCoutChantier.Annulee) return new { d.Id, d.Version };
        Modifiable(c); Version(s.Version, d.Version);
        var motif = Obligatoire(s.Motif, 1000, "Le motif d'annulation");
        if (d.Statut == StatutCoutChantier.Validee)
        {
            // Le chantier est déjà verrouillé, comme lors de l'import/validation analytique.
            // Ce contrôle reste actif même si le module analytique a été désactivé.
            if (await db.PiecesAnalytiques.AnyAsync(p => p.TypeSource == TypeSourceAnalytique.ConsommationBtp && p.SourceId == id
                && p.Statut == StatutPieceAnalytique.Validee && p.ExtourneeParId == null && p.ExtourneDeId == null))
                throw new ErreurMetier("Cette consommation possède une imputation analytique validée. Extournez ses pièces analytiques avant de l'annuler.");
            var mouvements = await db.Mouvements.AsNoTracking().Include(m => m.NumeroSerie).Where(m => m.ConsommationChantierId == id
                && m.Type == TypeMouvement.ConsommationChantier && m.Quantite < 0).OrderBy(m => m.ArticleId).ThenBy(m => m.Id).ToListAsync();
            if (mouvements.Count == 0) throw new ErreurMetier("Les mouvements d'origine sont introuvables : aucune restitution n'a été effectuée.");
            foreach (var m in mouvements)
                await stock.Entrer(new EntreeStock(m.ArticleId, m.DepotId, m.ZoneId, -m.Quantite, m.CoutUnitaire, m.LotId,
                    Series: m.NumeroSerie == null ? null : [m.NumeroSerie.Numero]),
                    new Contexte(TypeMouvement.RetourChantier, d.Numero, motif, ConsommationChantierId: d.Id));
        }
        d.MotifAnnulation = motif; d.Statut = StatutCoutChantier.Annulee; d.AnnuleeLe = DateTime.UtcNow; d.AnnuleePar = acces.Login; d.Version++;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { d.Id, d.Version };
    }

    static string ModulePiece(TypePieceChantier type) => type switch
    {
        TypePieceChantier.Devis => Modules.Devis,
        TypePieceChantier.FactureClient => Modules.Factures,
        TypePieceChantier.FactureFournisseur => Modules.FacturesFournisseurs,
        TypePieceChantier.CommandeFournisseur => Modules.Commandes,
        _ => throw new ErreurMetier("Type de pièce inconnu.")
    };
    record SourcePiece(int PieceId, TypePieceChantier Type, string Numero, DateOnly Date, string Tiers, decimal TotalHt, string Statut);

    async Task<List<SourcePiece>> SourcesPieces(Chantier c, TypePieceChantier type, string? q = null, int? sourceId = null)
    {
        // La permission native est vérifiée pour la liste, le détail du lien et chaque nouvelle association.
        await droits.Exiger(ModulePiece(type), ActionDroit.Lire);
        var terme = (Texte(q, 120, "Recherche") ?? "").ToLower();
        if (type is TypePieceChantier.Devis or TypePieceChantier.FactureClient)
        {
            var typeDocument = type == TypePieceChantier.Devis ? TypeDocument.Devis : TypeDocument.Facture;
            var docs = await db.Documents.AsNoTracking().Include(d => d.Tier)
                .Where(d => d.Type == typeDocument && d.TierId == c.ClientId && (d.DepotId == null || d.DepotId == c.DepotId)
                    && (d.Statut == StatutDocument.Valide || d.Statut == StatutDocument.PayePartiel || d.Statut == StatutDocument.Paye
                        || (typeDocument == TypeDocument.Devis && d.Statut == StatutDocument.Transforme))
                    && (sourceId == null || d.Id == sourceId)
                    && (sourceId != null || !db.PiecesChantier.Any(p => p.DocumentId == d.Id))
                    && (terme == "" || (d.Numero != null && d.Numero.ToLower().Contains(terme))))
                .OrderByDescending(d => d.Date).ThenByDescending(d => d.Id).Take(sourceId == null ? 200 : 1).ToListAsync();
            return docs.Select(d => new SourcePiece(d.Id, type, d.Reference, d.Date, d.Tier?.NomComplet ?? c.ClientNom, d.TotalHt, d.Statut.ToString())).ToList();
        }
        if (type == TypePieceChantier.CommandeFournisseur)
        {
            var docs = await db.BonsCommande.AsNoTracking().Include(d => d.Fournisseur)
                .Where(d => d.DepotId == c.DepotId && !d.EstDemandePrix && d.Statut != StatutBonCommande.Brouillon && d.Statut != StatutBonCommande.Annule
                    && (sourceId == null || d.Id == sourceId)
                    && (sourceId != null || !db.PiecesChantier.Any(p => p.BonCommandeId == d.Id))
                    && (terme == "" || (d.Numero != null && d.Numero.ToLower().Contains(terme))))
                .OrderByDescending(d => d.Date).ThenByDescending(d => d.Id).Take(sourceId == null ? 200 : 1).ToListAsync();
            return docs.Select(d => new SourcePiece(d.Id, type, d.Numero ?? d.Id.ToString(), d.Date, d.Fournisseur?.NomComplet ?? "", d.TotalHt, d.Statut.ToString())).ToList();
        }
        // Une facture fournisseur n'a pas de dépôt : toutes ses réceptions doivent appartenir à celui du chantier.
        var facturesHorsDepot = (from lf in db.LignesFactureAchat
                                join lr in db.LignesReception on lf.LigneReceptionId equals lr.Id
                                join r in db.Receptions on lr.ReceptionId equals r.Id
                                where r.DepotId != c.DepotId || r.Annulee
                                select lf.FactureAchatId).Distinct();
        var factures = await db.FacturesAchat.AsNoTracking().Include(d => d.Fournisseur)
            .Where(d => !facturesHorsDepot.Contains(d.Id) && !d.EstAvoir
                && (d.Statut == StatutFactureAchat.Validee || d.Statut == StatutFactureAchat.PayeePartiel || d.Statut == StatutFactureAchat.Payee)
                && (sourceId == null || d.Id == sourceId)
                && (sourceId != null || !db.PiecesChantier.Any(p => p.FactureAchatId == d.Id))
                && (terme == "" || (d.Numero != null && d.Numero.ToLower().Contains(terme)) || d.NumeroFournisseur.ToLower().Contains(terme)))
            .OrderByDescending(d => d.Date).ThenByDescending(d => d.Id).Take(sourceId == null ? 200 : 1).ToListAsync();
        return factures.Select(d => new SourcePiece(d.Id, type, d.Numero ?? d.NumeroFournisseur, d.Date, d.Fournisseur?.NomComplet ?? "", d.TotalHt, d.Statut.ToString())).ToList();
    }
    async Task<object> PieceVue(Chantier c, PieceChantier p)
    {
        var sourceId = p.DocumentId ?? p.FactureAchatId ?? p.BonCommandeId;
        if (sourceId != null && await droits.Peut(ModulePiece(p.Type), ActionDroit.Lire))
        {
            var source = (await SourcesPieces(c, p.Type, sourceId: sourceId)).FirstOrDefault();
            if (source != null) return new { p.Id, p.Version, p.Type, Accessible = true, source.PieceId, source.Numero,
                source.Date, source.Tiers, source.TotalHt, source.Statut, p.CreeLe, p.CreePar };
        }
        // Aucune identité de tiers, référence ni somme n'est divulguée si la permission ou le périmètre a changé.
        return new { p.Id, p.Version, p.Type, Accessible = false };
    }
    public async Task<object> PiecesDisponibles(int chantierId, TypePieceChantier type, string? q)
    {
        await Autoriser(ActionDroit.Lire);
        var c = await LireChantier(chantierId);
        return await SourcesPieces(c, type, q);
    }
    public async Task<object> LierPiece(int chantierId, PieceChantierSaisie s)
    {
        await Autoriser(ActionDroit.Creer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        if ((await SourcesPieces(c, s.Type, sourceId: s.PieceId)).Count == 0)
            throw new ErreurMetier("Cette pièce doit être validée, correspondre au client et au dépôt du chantier, et être accessible.");
        if (await db.PiecesChantier.AnyAsync(p => (s.Type == TypePieceChantier.Devis || s.Type == TypePieceChantier.FactureClient) ? p.DocumentId == s.PieceId
            : s.Type == TypePieceChantier.FactureFournisseur ? p.FactureAchatId == s.PieceId : p.BonCommandeId == s.PieceId))
            throw new ConflitBtp("Cette pièce est déjà rattachée à un chantier.");
        var lien = new PieceChantier { ChantierId = chantierId, Type = s.Type, CreePar = acces.Login,
            DocumentId = s.Type is TypePieceChantier.Devis or TypePieceChantier.FactureClient ? s.PieceId : null,
            FactureAchatId = s.Type == TypePieceChantier.FactureFournisseur ? s.PieceId : null,
            BonCommandeId = s.Type == TypePieceChantier.CommandeFournisseur ? s.PieceId : null };
        db.PiecesChantier.Add(lien); Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { lien.Id, lien.Version };
    }
    public async Task<object> DelierPiece(int chantierId, int id, int version)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        var p = await db.PiecesChantier.FirstOrDefaultAsync(p => p.Id == id && p.ChantierId == chantierId) ?? throw new ErreurMetier("Lien introuvable.");
        Version(version, p.Version); db.PiecesChantier.Remove(p);
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { Id = id, Supprime = true };
    }
}
