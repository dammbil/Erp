using System.Data;
using System.Text;
using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Erp.Api.Services;

public class ConflitAnalytique(string message) : Exception(message);
public record ReferenceAnalytiqueSaisie(string? Code, string? Libelle, bool Actif = true, int Version = 0);
public record CentreAnalytiqueSaisie(int AxeId, int DepotId, string? Code, string? Libelle, int? ChantierId = null, bool Actif = true, int Version = 0);
public record CompteAnalytiqueSaisie(string? Code, string? Libelle, NatureAnalytique Nature, bool Actif = true, int Version = 0);
public record CleAnalytiqueSaisie(int AxeId, int DepotId, string? Code, string? Libelle, List<PartAnalytique>? Repartition, bool Actif = true, int Version = 0);
public record PeriodeAnalytiqueSaisie(string? Code, string? Libelle, DateOnly Debut, DateOnly Fin, int Version = 0);
public record VersionAnalytique(int Version);
public record PieceAnalytiqueSaisie(DateOnly Date, int PeriodeId, int AxeId, int DepotId, int CompteId, string? Libelle, decimal Montant,
    string? Reference = null, string? Notes = null, int? CleId = null, List<PartAnalytique>? Repartition = null, int Version = 0, DateOnly? DateOperation = null);
public record ImportAnalytiqueSaisie(TypeSourceAnalytique TypeSource, int SourceId, int AxeId, int DepotId, int CompteId, int PeriodeId,
    string? Libelle = null, string? Notes = null, int? CleId = null, List<PartAnalytique>? Repartition = null);
public record ExtourneAnalytiqueSaisie(int Version, int PeriodeId, DateOnly Date, string? Motif);
public record BudgetAnalytiqueSaisie(int PeriodeId, int CentreId, NatureAnalytique Nature, decimal Montant, int Version = 0);
public record SourceAnalytiqueVue(int Id, TypeSourceAnalytique Type, string Numero, DateOnly Date, string Libelle,
    decimal Montant, NatureAnalytique Nature, int? DepotId, int? ChantierId = null);
public record TotauxAnalytiques(decimal Charges, decimal Produits, decimal Resultat, decimal BudgetCharges, decimal BudgetProduits,
    decimal BudgetResultat, decimal EcartCharges, decimal EcartProduits, decimal EcartResultat);
public record CentreRapportAnalytique(int CentreId, string CentreCode, string CentreLibelle, int DepotId,
    decimal Charges, decimal Produits, decimal Resultat, decimal BudgetCharges, decimal BudgetProduits, decimal BudgetResultat,
    decimal EcartCharges, decimal EcartProduits, decimal EcartResultat);
public record CompteRapportAnalytique(string CompteCode, string CompteLibelle, NatureAnalytique Nature, decimal Montant);
public record RapportAnalytique(AxeAnalytique Axe, PeriodeAnalytique Periode, TotauxAnalytiques Synthese,
    List<CentreRapportAnalytique> Centres, List<CompteRapportAnalytique> Comptes, int NbBrouillons, int NbPiecesValidees);

/// <summary>Analytique de gestion : montants sources conservés, aucune écriture générale ni mouvement de stock.</summary>
public class AnalytiqueService(ErpDbContext db, AccesDepots acces, Droits droits, SequenceService sequences)
{
    static DateOnly AujourdHui => DateOnly.FromDateTime(DateTime.Today);
    const long VerrouModule = 714023901;

    async Task Actif()
    {
        if (!await db.Parametres.AsNoTracking().Select(p => p.AnalytiqueActive).FirstAsync())
            throw new ErreurAnalytique("Le module Comptabilité analytique est désactivé (Administration › Modules).");
        if (!string.Equals(await db.Societes.AsNoTracking().Select(s => s.Devise).FirstAsync(), "TND", StringComparison.OrdinalIgnoreCase))
            throw new ErreurAnalytique("Cette version analytique utilise le dinar tunisien (TND). Vérifiez la devise de la société.");
    }
    async Task Autoriser(ActionDroit action, bool configuration = false)
    {
        await Actif(); await droits.Exiger(configuration ? Modules.AnalytiqueParametrage : Modules.Analytique, action);
        if (configuration && action != ActionDroit.Lire && !await acces.TousDepots())
            throw new ErreurDroit("La configuration analytique commune exige l'accès à tous les dépôts.");
    }
    async Task Depot(int id, bool actif = false)
    {
        var ids = await acces.Depots();
        if (ids != null && !ids.Contains(id)) throw new ErreurDroit("Ce dépôt ne vous est pas affecté.");
        if (!await db.Depots.AnyAsync(d => d.Id == id && !d.Virtuel && (!actif || d.Actif)))
            throw new ErreurAnalytique("Choisissez un dépôt réel" + (actif ? " et actif." : "."));
    }
    // Un verrou de transaction commun protège également les créations de périodes et réservations
    // sans ligne préexistante. Toutes les mutations analytiques suivent le même ordre de verrouillage.
    async Task<IDbContextTransaction> Transaction()
    {
        var tx = await db.Database.BeginTransactionAsync();
        try { await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({VerrouModule})"); return tx; }
        catch { await tx.DisposeAsync(); throw; }
    }
    static void Version(int attendue, int actuelle)
    {
        if (attendue != actuelle) throw new ConflitAnalytique("Cet élément a été modifié entre-temps. Actualisez avant de recommencer.");
    }
    static string? Texte(string? s, int longueur, string champ)
    {
        var t = s?.Trim();
        if (t?.Length > longueur) throw new ErreurAnalytique($"{champ} : {longueur} caractères maximum.");
        return string.IsNullOrEmpty(t) ? null : t;
    }
    static string Obligatoire(string? s, int longueur, string champ) => Texte(s, longueur, champ)
        ?? throw new ErreurAnalytique($"{champ} est obligatoire.");
    static string Code(string? s) => Obligatoire(s, 30, "Le code").ToUpperInvariant();
    static void DateValide(DateOnly date)
    {
        if (date.Year is < 1900 or > 2199) throw new ErreurAnalytique("La date doit être comprise entre 1900 et 2199.");
    }
    static void DansPeriode(PeriodeAnalytique periode, DateOnly date)
    {
        DateValide(date);
        if (date < periode.Debut || date > periode.Fin) throw new ErreurAnalytique("La date d'imputation doit appartenir à la période choisie.");
    }
    static void Ouverte(PeriodeAnalytique p)
    {
        if (p.Statut != StatutPeriodeAnalytique.Ouverte) throw new ErreurAnalytique("Cette période analytique est clôturée.");
    }
    async Task<PeriodeAnalytique> Periode(int id, bool ouverte = true)
    {
        var p = (await db.PeriodesAnalytiques.FromSqlInterpolated($"SELECT * FROM \"PeriodesAnalytiques\" WHERE \"Id\" = {id} FOR UPDATE").ToListAsync())
            .FirstOrDefault() ?? throw new ErreurAnalytique("Période analytique introuvable.");
        if (ouverte) Ouverte(p); return p;
    }
    async Task<AxeAnalytique> AxeActif(int id) => await db.AxesAnalytiques.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id && a.Actif)
        ?? throw new ErreurAnalytique("Choisissez un axe analytique actif.");
    async Task<CompteAnalytique> CompteActif(int id) => await db.ComptesAnalytiques.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id && a.Actif)
        ?? throw new ErreurAnalytique("Choisissez un compte analytique actif.");
    async Task<List<PartAnalytique>> Parts(int axeId, int depotId, int? cleId, List<PartAnalytique>? saisie)
    {
        var parts = saisie ?? [];
        if (cleId != null)
        {
            var cle = await db.ClesAnalytiques.AsNoTracking().Include(c => c.Repartition).FirstOrDefaultAsync(c => c.Id == cleId && c.Actif)
                ?? throw new ErreurAnalytique("Clé de répartition inactive ou introuvable.");
            if (cle.AxeId != axeId || cle.DepotId != depotId) throw new ErreurAnalytique("La clé doit appartenir au même axe et au même dépôt.");
            parts = cle.Repartition.Select(l => new PartAnalytique(l.CentreId, l.Pourcentage)).ToList();
        }
        AnalytiqueCalculs.VerifierRepartition(parts);
        var ids = parts.Select(p => p.CentreId).ToList();
        if (await db.CentresAnalytiques.CountAsync(c => ids.Contains(c.Id) && c.AxeId == axeId && c.DepotId == depotId && c.Actif) != ids.Count)
            throw new ErreurAnalytique("Les centres doivent être actifs et appartenir au même axe et au même dépôt que la pièce.");
        return parts;
    }
    async Task Ventiler(PieceAnalytique p, List<PartAnalytique> parts)
    {
        var ids = parts.Select(x => x.CentreId).ToList();
        var centres = await db.CentresAnalytiques.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id);
        db.LignesPiecesAnalytiques.RemoveRange(p.Repartition);
        p.Repartition = AnalytiqueCalculs.Repartir(p.Montant, parts).Select(x => new LignePieceAnalytique
        {
            CentreId = x.CentreId, CentreCode = centres[x.CentreId].Code, CentreLibelle = centres[x.CentreId].Libelle,
            Pourcentage = x.Pourcentage, Montant = x.Montant
        }).ToList();
    }
    void Toucher(PieceAnalytique p) { p.Version++; p.ModifieLe = DateTime.UtcNow; p.ModifiePar = acces.Login; }

    public async Task<object> Contexte()
    {
        await Actif();
        if (!await droits.Peut(Modules.Analytique, ActionDroit.Lire) && !await droits.Peut(Modules.AnalytiqueParametrage, ActionDroit.Lire))
            throw new ErreurDroit("Vous n'avez pas accès au module analytique.");
        var ids = await acces.Depots();
        var sources = new List<TypeSourceAnalytique>();
        foreach (var type in new[] { TypeSourceAnalytique.FactureVente, TypeSourceAnalytique.FactureAchat, TypeSourceAnalytique.ConsommationBtp })
            if (await SourcePermise(type)) sources.Add(type);
        return new
        {
            GestionGlobale = ids == null, Devise = "TND",
            Depots = await db.Depots.AsNoTracking().Where(d => !d.Virtuel && (ids == null || ids.Contains(d.Id)))
                .OrderBy(d => d.Code).Select(d => new { d.Id, d.Code, d.Libelle, d.Actif }).ToListAsync(),
            Axes = await db.AxesAnalytiques.AsNoTracking().OrderBy(a => a.Code).ToListAsync(),
            Centres = await db.CentresAnalytiques.AsNoTracking().Where(c => ids == null || ids.Contains(c.DepotId)).OrderBy(c => c.Code).ToListAsync(),
            Comptes = await db.ComptesAnalytiques.AsNoTracking().OrderBy(c => c.Code).ToListAsync(),
            Cles = await db.ClesAnalytiques.AsNoTracking().Include(c => c.Repartition).Where(c => ids == null || ids.Contains(c.DepotId)).OrderBy(c => c.Code).ToListAsync(),
            Periodes = await db.PeriodesAnalytiques.AsNoTracking().OrderByDescending(p => p.Debut).ToListAsync(),
            Chantiers = sources.Contains(TypeSourceAnalytique.ConsommationBtp)
                ? await db.Chantiers.AsNoTracking().Where(c => ids == null || ids.Contains(c.DepotId)).OrderBy(c => c.Numero)
                    .Select(c => new { c.Id, c.Numero, c.Libelle, c.DepotId }).ToListAsync() : [],
            Sources = sources
        };
    }

    public async Task<object> EnregistrerAxe(int? id, ReferenceAnalytiqueSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier, true);
        await using var tx = await Transaction();
        var a = id == null ? new AxeAnalytique() : await db.AxesAnalytiques.FindAsync(id) ?? throw new ErreurAnalytique("Axe introuvable.");
        if (id != null) { Version(s.Version, a.Version); a.Version++; }
        a.Code = Code(s.Code); a.Libelle = Obligatoire(s.Libelle, 200, "Le libellé"); a.Actif = s.Actif;
        if (id == null) db.AxesAnalytiques.Add(a);
        await db.SaveChangesAsync(); await tx.CommitAsync(); return new { a.Id, a.Version };
    }
    public async Task<object> EnregistrerCompte(int? id, CompteAnalytiqueSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier, true);
        var code = Obligatoire(s.Code, 12, "Le compte"); AnalytiqueCalculs.VerifierCompte(code, s.Nature);
        await using var tx = await Transaction();
        var c = id == null ? new CompteAnalytique() : await db.ComptesAnalytiques.FindAsync(id) ?? throw new ErreurAnalytique("Compte introuvable.");
        if (id != null)
        {
            Version(s.Version, c.Version);
            if ((c.Code != code || c.Nature != s.Nature) && await db.PiecesAnalytiques.AnyAsync(p => p.CompteId == c.Id))
                throw new ErreurAnalytique("Le code et la nature d'un compte déjà utilisé ne sont plus modifiables.");
            c.Version++;
        }
        c.Code = code; c.Libelle = Obligatoire(s.Libelle, 200, "Le libellé"); c.Nature = s.Nature; c.Actif = s.Actif;
        if (id == null) db.ComptesAnalytiques.Add(c);
        await db.SaveChangesAsync(); await tx.CommitAsync(); return new { c.Id, c.Version };
    }
    public async Task<object> EnregistrerCentre(int? id, CentreAnalytiqueSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier, true);
        await using var tx = await Transaction();
        await Depot(s.DepotId, s.Actif); await AxeActif(s.AxeId);
        if (s.ChantierId != null)
        {
            await droits.Exiger(Modules.Btp, ActionDroit.Lire);
            if (!await db.Chantiers.AnyAsync(c => c.Id == s.ChantierId && c.DepotId == s.DepotId))
                throw new ErreurAnalytique("Le chantier doit appartenir au dépôt du centre.");
        }
        var c = id == null ? new CentreAnalytique() : await db.CentresAnalytiques.FindAsync(id) ?? throw new ErreurAnalytique("Centre introuvable.");
        if (id != null)
        {
            Version(s.Version, c.Version);
            if ((c.AxeId != s.AxeId || c.DepotId != s.DepotId || c.ChantierId != s.ChantierId)
                && (await db.LignesPiecesAnalytiques.AnyAsync(l => l.CentreId == c.Id) || await db.BudgetsAnalytiques.AnyAsync(b => b.CentreId == c.Id)
                    || await db.LignesClesAnalytiques.AnyAsync(l => l.CentreId == c.Id)))
                throw new ErreurAnalytique("L'axe, le dépôt et le chantier d'un centre utilisé ne sont plus modifiables.");
            c.Version++;
        }
        c.Code = Code(s.Code); c.Libelle = Obligatoire(s.Libelle, 200, "Le libellé"); c.AxeId = s.AxeId; c.DepotId = s.DepotId;
        c.ChantierId = s.ChantierId; c.Actif = s.Actif;
        if (id == null) db.CentresAnalytiques.Add(c);
        await db.SaveChangesAsync(); await tx.CommitAsync(); return new { c.Id, c.Version };
    }
    public async Task<object> EnregistrerCle(int? id, CleAnalytiqueSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier, true);
        await using var tx = await Transaction();
        await Depot(s.DepotId, s.Actif); await AxeActif(s.AxeId);
        var parts = await Parts(s.AxeId, s.DepotId, null, s.Repartition);
        var c = id == null ? new CleAnalytique() : await db.ClesAnalytiques.Include(c => c.Repartition).FirstOrDefaultAsync(c => c.Id == id)
            ?? throw new ErreurAnalytique("Clé introuvable.");
        if (id != null) { Version(s.Version, c.Version); c.Version++; }
        c.Code = Code(s.Code); c.Libelle = Obligatoire(s.Libelle, 200, "Le libellé"); c.AxeId = s.AxeId; c.DepotId = s.DepotId; c.Actif = s.Actif;
        db.LignesClesAnalytiques.RemoveRange(c.Repartition);
        c.Repartition = parts.Select(p => new LigneCleAnalytique { CentreId = p.CentreId, Pourcentage = p.Pourcentage }).ToList();
        if (id == null) db.ClesAnalytiques.Add(c);
        await db.SaveChangesAsync(); await tx.CommitAsync(); return new { c.Id, c.Version };
    }
    public async Task<object> EnregistrerPeriode(int? id, PeriodeAnalytiqueSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier, true);
        DateValide(s.Debut); DateValide(s.Fin);
        if (s.Fin < s.Debut) throw new ErreurAnalytique("La fin de période doit suivre son début.");
        await using var tx = await Transaction();
        var p = id == null ? new PeriodeAnalytique() : await Periode(id.Value);
        if (await db.PeriodesAnalytiques.AnyAsync(p => p.Id != (id ?? 0) && p.Debut <= s.Fin && p.Fin >= s.Debut))
            throw new ErreurAnalytique("Cette période chevauche une période existante.");
        if (id != null)
        {
            Version(s.Version, p.Version);
            if ((p.Debut != s.Debut || p.Fin != s.Fin) && (await db.PiecesAnalytiques.AnyAsync(x => x.PeriodeId == id) || await db.BudgetsAnalytiques.AnyAsync(x => x.PeriodeId == id)))
                throw new ErreurAnalytique("Les bornes d'une période utilisée ne sont plus modifiables.");
            p.Version++;
        }
        p.Code = Code(s.Code); p.Libelle = Obligatoire(s.Libelle, 200, "Le libellé"); p.Debut = s.Debut; p.Fin = s.Fin;
        if (id == null) db.PeriodesAnalytiques.Add(p);
        await db.SaveChangesAsync(); await tx.CommitAsync(); return new { p.Id, p.Version };
    }
    public async Task<object> Cloturer(int id, VersionAnalytique s)
    {
        await Autoriser(ActionDroit.Modifier, true); await using var tx = await Transaction();
        var p = await Periode(id); Version(s.Version, p.Version);
        if (p.Fin > AujourdHui) throw new ErreurAnalytique("Une période future ne peut pas être clôturée.");
        if (await db.PiecesAnalytiques.AnyAsync(x => x.PeriodeId == id && x.Statut == StatutPieceAnalytique.Brouillon))
            throw new ErreurAnalytique("Validez ou supprimez les brouillons de cette période avant de la clôturer.");
        p.Statut = StatutPeriodeAnalytique.Cloturee; p.Version++; p.ClotureeLe = DateTime.UtcNow; p.ClotureePar = acces.Login;
        await db.SaveChangesAsync(); await tx.CommitAsync(); return new { p.Id, p.Version };
    }

    static string ModuleSource(TypeSourceAnalytique type) => type switch
    {
        TypeSourceAnalytique.FactureVente => Modules.Factures,
        TypeSourceAnalytique.FactureAchat => Modules.FacturesFournisseurs,
        TypeSourceAnalytique.ConsommationBtp => Modules.Btp,
        _ => throw new ErreurAnalytique("Ce type de source n'est pas disponible à l'import.")
    };
    async Task<bool> SourcePermise(TypeSourceAnalytique type) => await droits.Peut(ModuleSource(type), ActionDroit.Lire)
        && (type != TypeSourceAnalytique.ConsommationBtp || await db.Parametres.AsNoTracking().Select(p => p.BtpActive).FirstAsync());
    async Task AutoriserSource(TypeSourceAnalytique type)
    {
        await droits.Exiger(ModuleSource(type), ActionDroit.Lire);
        if (type == TypeSourceAnalytique.ConsommationBtp && !await db.Parametres.AsNoTracking().Select(p => p.BtpActive).FirstAsync())
            throw new ErreurAnalytique("Le module BTP doit être actif pour importer ses consommations.");
    }
    static bool AchatHorsStock(FactureAchat f) => f.Lignes.Count > 0 && f.Lignes.All(l => l.ArticleId == null
        || l.Article != null && (!l.Article.GereStock || l.Article.Type == TypeArticle.Prestation));
    async Task<int?> DepotAchat(FactureAchat f)
    {
        if (f.Lignes.Count == 0 || f.Lignes.Any(l => l.LigneReceptionId == null)) return null;
        var ids = f.Lignes.Select(l => l.LigneReceptionId!.Value).Distinct().ToList();
        var recs = await db.LignesReception.AsNoTracking().Where(l => ids.Contains(l.Id))
            .Join(db.Receptions.AsNoTracking(), l => l.ReceptionId, r => r.Id, (l, r) => new { l.Id, r.DepotId, r.Annulee }).ToListAsync();
        if (recs.Count != ids.Count || recs.Any(r => r.Annulee) || recs.Select(r => r.DepotId).Distinct().Count() != 1) return null;
        return recs[0].DepotId;
    }
    async Task VerifierDepotSource(SourceAnalytiqueVue s, int? cible = null)
    {
        if (s.DepotId == null)
        {
            if (!await acces.TousDepots()) throw new ErreurDroit("Cette source ne possède pas de dépôt prouvable : son import exige l'accès à tous les dépôts.");
        }
        else
        {
            await Depot(s.DepotId.Value);
            if (cible != null && cible != s.DepotId) throw new ErreurAnalytique("Le dépôt cible doit correspondre au dépôt de la source.");
        }
        if (cible != null) await Depot(cible.Value, true);
    }
    async Task<SourceAnalytiqueVue> LireSource(TypeSourceAnalytique type, int id, bool verrou = false)
    {
        await AutoriserSource(type);
        SourceAnalytiqueVue s;
        switch (type)
        {
            case TypeSourceAnalytique.FactureVente:
                if (verrou) await db.Documents.FromSqlInterpolated($"SELECT * FROM \"Documents\" WHERE \"Id\" = {id} FOR UPDATE").ToListAsync();
                var d = await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id) ?? throw new ErreurAnalytique("Facture client introuvable.");
                if (!d.EstComptable) throw new ErreurAnalytique("Seules les factures et avoirs clients validés sont importables.");
                s = new(id, type, d.Reference, d.Date, $"{(d.Type == TypeDocument.Avoir ? "Avoir" : "Facture")} {d.Reference} — {d.ClientNom}",
                    d.Type == TypeDocument.Avoir ? -d.TotalHt : d.TotalHt, NatureAnalytique.Produit, d.DepotId);
                break;
            case TypeSourceAnalytique.FactureAchat:
                if (verrou) await db.FacturesAchat.FromSqlInterpolated($"SELECT * FROM \"FacturesAchat\" WHERE \"Id\" = {id} FOR UPDATE").ToListAsync();
                var f = await db.FacturesAchat.AsNoTracking().Include(f => f.Lignes).ThenInclude(l => l.Article).FirstOrDefaultAsync(f => f.Id == id)
                    ?? throw new ErreurAnalytique("Facture fournisseur introuvable.");
                if (!f.EstComptable) throw new ErreurAnalytique("Seules les factures et avoirs fournisseurs validés sont importables.");
                if (!AchatHorsStock(f)) throw new ErreurAnalytique("Import réservé aux factures entièrement hors stock. Les matières sont reprises à leur consommation pour éviter un double coût.");
                s = new(id, type, f.Numero ?? f.NumeroFournisseur, f.Date, $"{(f.EstAvoir ? "Avoir fournisseur" : "Facture fournisseur")} {f.NumeroFournisseur}",
                    f.EstAvoir ? -f.TotalHt : f.TotalHt, NatureAnalytique.Charge, await DepotAchat(f));
                break;
            case TypeSourceAnalytique.ConsommationBtp:
                var chantierId = await db.ConsommationsChantier.AsNoTracking().Where(c => c.Id == id).Select(c => (int?)c.ChantierId).FirstOrDefaultAsync()
                    ?? throw new ErreurAnalytique("Consommation de chantier introuvable.");
                if (verrou)
                {
                    // Même ordre que BtpService : chantier puis consommation, avant contrôle de statut.
                    await db.Chantiers.FromSqlInterpolated($"SELECT * FROM \"Chantiers\" WHERE \"Id\" = {chantierId} FOR UPDATE").ToListAsync();
                    await db.ConsommationsChantier.FromSqlInterpolated($"SELECT * FROM \"ConsommationsChantier\" WHERE \"Id\" = {id} FOR UPDATE").ToListAsync();
                }
                var c = await db.ConsommationsChantier.AsNoTracking().FirstAsync(c => c.Id == id);
                if (c.Statut != StatutCoutChantier.Validee) throw new ErreurAnalytique("Seules les consommations BTP validées sont importables.");
                var chantier = await db.Chantiers.AsNoTracking().FirstAsync(x => x.Id == chantierId);
                if (chantier.Statut == StatutChantier.Annule) throw new ErreurAnalytique("Le chantier de cette consommation est annulé.");
                s = new(id, type, c.Numero ?? $"CCH-{c.Id}", c.Date, $"Consommation {c.Numero} — {chantier.Libelle}", c.CoutTotalHt,
                    NatureAnalytique.Charge, c.DepotId, chantier.Id);
                break;
            default: throw new ErreurAnalytique("Type de source non importable.");
        }
        await VerifierDepotSource(s); return s;
    }

    sealed class SourceCandidate
    {
        public int Id { get; set; }
        public TypeSourceAnalytique Type { get; set; }
        public string Numero { get; set; } = "";
        public DateOnly Date { get; set; }
        public string Libelle { get; set; } = "";
        public decimal Montant { get; set; }
        public NatureAnalytique Nature { get; set; }
        public int? DepotId { get; set; }
        public int? ChantierId { get; set; }
    }

    public async Task<object> Sources(TypeSourceAnalytique type, int axeId, int? depotId, string? q)
    {
        await Autoriser(ActionDroit.Lire); await AutoriserSource(type);
        if (!await db.AxesAnalytiques.AnyAsync(a => a.Id == axeId)) throw new ErreurAnalytique("Choisissez un axe analytique.");
        if (depotId != null) await Depot(depotId.Value);
        var depots = await acces.Depots();
        IQueryable<SourceCandidate> query;
        if (type == TypeSourceAnalytique.FactureVente)
        {
            query = db.Documents.AsNoTracking().Where(d => (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir) && d.TicketPosId == null
                && (d.Statut == StatutDocument.Valide || d.Statut == StatutDocument.PayePartiel || d.Statut == StatutDocument.Paye)
                && (depots == null || d.DepotId != null && depots.Contains(d.DepotId.Value))
                && (depotId == null || d.DepotId == null || d.DepotId == depotId))
                .Select(d => new SourceCandidate
                {
                    Id = d.Id, Type = type, Numero = d.Numero ?? "BROUILLON-" + d.Id, Date = d.Date,
                    Libelle = (d.Type == TypeDocument.Avoir ? "Avoir " : "Facture ") + (d.Numero ?? "BROUILLON-" + d.Id) + " — " + d.ClientNom,
                    Montant = d.Type == TypeDocument.Avoir ? -d.TotalHt : d.TotalHt, Nature = NatureAnalytique.Produit, DepotId = d.DepotId
                });
        }
        else if (type == TypeSourceAnalytique.FactureAchat)
        {
            // Une preuve de dépôt n'existe que si CHAQUE ligne a une réception valide
            // et si toutes ces réceptions partagent le même dépôt. L'agrégat est exécuté
            // en SQL : aucune lecture complète des lignes ni requête par facture.
            var preuves = from l in db.LignesFactureAchat.AsNoTracking()
                          join lr in db.LignesReception.AsNoTracking() on l.LigneReceptionId equals (int?)lr.Id
                          join r in db.Receptions.AsNoTracking() on lr.ReceptionId equals r.Id
                          where !r.Annulee
                          group r by l.FactureAchatId into g
                          select new { FactureId = g.Key, Nombre = g.Count(), DepotMin = g.Min(r => r.DepotId), DepotMax = g.Max(r => r.DepotId) };
            var achats = db.FacturesAchat.AsNoTracking()
                .Where(f => (f.Statut == StatutFactureAchat.Validee || f.Statut == StatutFactureAchat.PayeePartiel || f.Statut == StatutFactureAchat.Payee)
                    && f.Lignes.Any() && f.Lignes.All(l => l.ArticleId == null || l.Article != null && (!l.Article.GereStock || l.Article.Type == TypeArticle.Prestation)));
            query = from f in achats
                    join preuve in preuves on f.Id equals preuve.FactureId into groupe
                    from preuve in groupe.DefaultIfEmpty()
                    select new SourceCandidate
                    {
                        Id = f.Id, Type = type, Numero = f.Numero ?? f.NumeroFournisseur, Date = f.Date,
                        Libelle = (f.EstAvoir ? "Avoir fournisseur " : "Facture fournisseur ") + f.NumeroFournisseur,
                        Montant = f.EstAvoir ? -f.TotalHt : f.TotalHt, Nature = NatureAnalytique.Charge,
                        DepotId = preuve.Nombre == f.Lignes.Count && preuve.DepotMin == preuve.DepotMax ? (int?)preuve.DepotMin : null
                    };
        }
        else
        {
            query = db.ConsommationsChantier.AsNoTracking().Where(c => c.Statut == StatutCoutChantier.Validee
                    && (depots == null || depots.Contains(c.DepotId)) && (depotId == null || c.DepotId == depotId))
                .Join(db.Chantiers.Where(c => c.Statut != StatutChantier.Annule), c => c.ChantierId, ch => ch.Id,
                    (c, ch) => new SourceCandidate
                    {
                        Id = c.Id, Type = type, Numero = c.Numero, Date = c.Date, Libelle = "Consommation " + c.Numero + " — " + ch.Libelle,
                        Montant = c.CoutTotalHt, Nature = NatureAnalytique.Charge, DepotId = c.DepotId, ChantierId = c.ChantierId
                    });
        }
        // Le filtre commun s'applique aussi aux achats projetés et aux dépôts virtuels.
        query = query.Where(s => (depots == null || s.DepotId != null && depots.Contains(s.DepotId.Value))
            && (depotId == null || s.DepotId == null || s.DepotId == depotId)
            && (s.DepotId == null || db.Depots.Any(d => d.Id == s.DepotId && !d.Virtuel)));
        var recherche = Texte(q, 200, "La recherche");
        if (recherche != null)
        {
            var terme = recherche.ToLowerInvariant();
            query = query.Where(s => s.Numero.ToLower().Contains(terme) || s.Libelle.ToLower().Contains(terme));
        }
        var total = await query.CountAsync();
        var sources = await query.OrderByDescending(s => s.Date).ThenByDescending(s => s.Id).Take(200).ToListAsync();
        var sourceIds = sources.Select(s => s.Id).ToList();
        var reserves = await db.PiecesAnalytiques.AsNoTracking().Where(p => p.AxeId == axeId && p.TypeSource == type && p.CleSource != null
                && p.SourceId != null && sourceIds.Contains(p.SourceId.Value))
            .Select(p => new { p.Id, p.SourceId }).ToDictionaryAsync(p => p.SourceId!.Value);
        return new
        {
            Items = sources.Select(s => new
            {
                s.Id, s.Type, s.Numero, s.Date, s.Libelle, s.Montant, s.Nature, s.DepotId, s.ChantierId,
                Importe = reserves.ContainsKey(s.Id), PieceId = reserves.TryGetValue(s.Id, out var p) ? (int?)p.Id : null
            }), Total = total, Tronque = total > 200
        };
    }

    async Task<DateOnly> DateImputation(DateOnly operation, PeriodeAnalytique cible)
    {
        DateValide(operation);
        if (operation >= cible.Debut && operation <= cible.Fin) return operation;
        var origine = await db.PeriodesAnalytiques.AsNoTracking().FirstOrDefaultAsync(p => p.Debut <= operation && p.Fin >= operation);
        if (origine?.Statut == StatutPeriodeAnalytique.Cloturee && operation < cible.Debut)
        {
            var premiere = await db.PeriodesAnalytiques.AsNoTracking().Where(p => p.Statut == StatutPeriodeAnalytique.Ouverte && p.Debut > origine.Fin)
                .OrderBy(p => p.Debut).Select(p => (int?)p.Id).FirstOrDefaultAsync();
            if (premiere == cible.Id) return cible.Debut;
        }
        throw new ErreurAnalytique("La date source doit appartenir à la période choisie ; après clôture, choisissez la première période ouverte suivante.");
    }
    async Task VerifierDatesManuelles(DateOnly date, DateOnly operation, PeriodeAnalytique p)
    {
        DansPeriode(p, date); DateValide(operation);
        if (operation > date) throw new ErreurAnalytique("La date d'opération ne peut pas suivre la date d'imputation.");
        if (operation < date && await db.PeriodesAnalytiques.AnyAsync(x => x.Debut <= operation && x.Fin >= operation && x.Statut == StatutPeriodeAnalytique.Cloturee)
            && date != await DateImputation(operation, p))
            throw new ErreurAnalytique("Une opération d'une période clôturée s'impute au premier jour de la première période ouverte suivante.");
    }
    async Task<PieceAnalytique> PieceVerrouillee(int id)
    {
        var p = (await db.PiecesAnalytiques.FromSqlInterpolated($"SELECT * FROM \"PiecesAnalytiques\" WHERE \"Id\" = {id} FOR UPDATE").ToListAsync())
            .FirstOrDefault() ?? throw new ErreurAnalytique("Pièce analytique introuvable.");
        await Depot(p.DepotId); await db.Entry(p).Collection(x => x.Repartition).LoadAsync(); return p;
    }
    static void Brouillon(PieceAnalytique p)
    {
        if (p.Statut != StatutPieceAnalytique.Brouillon) throw new ErreurAnalytique("Une pièce validée est figée : utilisez une extourne.");
    }
    static void FigerReferentiels(PieceAnalytique p, AxeAnalytique axe, CompteAnalytique compte)
    {
        p.AxeCode = axe.Code; p.AxeLibelle = axe.Libelle; p.CompteCode = compte.Code; p.CompteLibelle = compte.Libelle; p.Nature = compte.Nature;
    }
    public async Task<object> EnregistrerPiece(int? id, PieceAnalytiqueSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        AnalytiqueCalculs.VerifierMontant(s.Montant);
        await using var tx = await Transaction();
        var p = id == null ? new PieceAnalytique { CreePar = acces.Login } : await PieceVerrouillee(id.Value);
        if (id != null)
        {
            Version(s.Version, p.Version); Brouillon(p); await Periode(p.PeriodeId);
            if (p.TypeSource != TypeSourceAnalytique.Manuelle)
            {
                await AutoriserSource(p.TypeSource);
                if (s.Montant != p.Montant || s.Date != p.Date || s.DateOperation != null && s.DateOperation != p.DateOperation
                    || s.AxeId != p.AxeId || s.DepotId != p.DepotId || s.PeriodeId != p.PeriodeId)
                    throw new ErreurAnalytique("La date, le montant, l'axe, le dépôt et la période d'un import sont figés. Supprimez ce brouillon pour le réimporter.");
            }
        }
        var periode = await Periode(s.PeriodeId); await Depot(s.DepotId, true);
        var axe = await AxeActif(s.AxeId); var compte = await CompteActif(s.CompteId);
        if (p.TypeSource != TypeSourceAnalytique.Manuelle && compte.Nature != p.Nature)
            throw new ErreurAnalytique("Le compte doit conserver la nature de la source importée.");
        var operation = p.TypeSource == TypeSourceAnalytique.Manuelle ? s.DateOperation ?? s.Date : p.DateOperation;
        await VerifierDatesManuelles(s.Date, operation, periode);
        var parts = await Parts(s.AxeId, s.DepotId, s.CleId, s.Repartition);
        p.Date = s.Date; p.DateOperation = operation; p.PeriodeId = s.PeriodeId; p.AxeId = s.AxeId; p.DepotId = s.DepotId;
        p.CompteId = s.CompteId; p.Libelle = Obligatoire(s.Libelle, 200, "Le libellé"); p.Montant = s.Montant;
        p.Reference = p.TypeSource == TypeSourceAnalytique.Manuelle ? Obligatoire(s.Reference, 200, "La référence justificative") : p.Reference;
        p.Notes = Texte(s.Notes, 4000, "Les notes"); FigerReferentiels(p, axe, compte); await Ventiler(p, parts);
        if (id == null) db.PiecesAnalytiques.Add(p); else Toucher(p);
        await db.SaveChangesAsync(); await tx.CommitAsync(); return new { p.Id, p.Version };
    }
    public async Task<object> Importer(ImportAnalytiqueSaisie s)
    {
        await Autoriser(ActionDroit.Creer); await using var tx = await Transaction();
        var periode = await Periode(s.PeriodeId); var source = await LireSource(s.TypeSource, s.SourceId, true);
        await VerifierDepotSource(source, s.DepotId); AnalytiqueCalculs.VerifierMontant(source.Montant);
        var axe = await AxeActif(s.AxeId); var compte = await CompteActif(s.CompteId);
        if (compte.Nature != source.Nature) throw new ErreurAnalytique("Le compte doit correspondre à la nature de la source (charge ou produit).");
        var cleSource = $"{s.TypeSource}:{s.SourceId}:{s.AxeId}";
        if (await db.PiecesAnalytiques.AnyAsync(p => p.CleSource == cleSource)) throw new ConflitAnalytique("Cette source est déjà importée dans cet axe. Retrouvez sa pièce ou extournez-la avant de la réimporter.");
        var parts = await Parts(s.AxeId, s.DepotId, s.CleId, s.Repartition);
        var p = new PieceAnalytique
        {
            Date = await DateImputation(source.Date, periode), DateOperation = source.Date, PeriodeId = periode.Id,
            AxeId = s.AxeId, DepotId = s.DepotId, CompteId = s.CompteId, Montant = source.Montant,
            Libelle = Texte(s.Libelle, 200, "Le libellé") ?? source.Libelle[..Math.Min(source.Libelle.Length, 200)],
            Reference = source.Numero[..Math.Min(source.Numero.Length, 200)], Notes = Texte(s.Notes, 4000, "Les notes"),
            TypeSource = source.Type, SourceId = source.Id, SourceNumero = source.Numero, SourceChantierId = source.ChantierId,
            CleSource = cleSource, CreePar = acces.Login
        };
        FigerReferentiels(p, axe, compte); await Ventiler(p, parts); db.PiecesAnalytiques.Add(p);
        await db.SaveChangesAsync(); await tx.CommitAsync(); return new { p.Id, p.Version };
    }
    public async Task<object> Valider(int id, VersionAnalytique s)
    {
        await Autoriser(ActionDroit.Modifier); await using var tx = await Transaction();
        var p = await PieceVerrouillee(id); Version(s.Version, p.Version); Brouillon(p);
        var periode = await Periode(p.PeriodeId); DansPeriode(periode, p.Date); await Depot(p.DepotId, true);
        if (p.Date > AujourdHui || p.DateOperation > AujourdHui) throw new ErreurAnalytique("Une pièce future ne peut pas être validée.");
        var axe = await AxeActif(p.AxeId); var compte = await CompteActif(p.CompteId);
        if (p.TypeSource != TypeSourceAnalytique.Manuelle)
        {
            var source = await LireSource(p.TypeSource, p.SourceId!.Value, true); await VerifierDepotSource(source, p.DepotId);
            if (source.Date != p.DateOperation || source.Montant != p.Montant || source.Nature != compte.Nature || source.Numero != p.SourceNumero
                || p.Date != await DateImputation(source.Date, periode))
                throw new ErreurAnalytique("La source a changé depuis l'import. Supprimez ce brouillon et réimportez la source.");
        }
        else await VerifierDatesManuelles(p.Date, p.DateOperation, periode);
        var parts = await Parts(p.AxeId, p.DepotId, null, p.Repartition.Select(l => new PartAnalytique(l.CentreId, l.Pourcentage)).ToList());
        FigerReferentiels(p, axe, compte); await Ventiler(p, parts);
        p.Numero = await sequences.Suivant("ANA", p.Date); p.Statut = StatutPieceAnalytique.Validee;
        p.ValideeLe = DateTime.UtcNow; p.ValideePar = acces.Login; Toucher(p);
        await db.SaveChangesAsync(); await tx.CommitAsync(); return new { p.Id, p.Version };
    }
    public async Task<object> SupprimerPiece(int id, int version)
    {
        await Autoriser(ActionDroit.Supprimer); await using var tx = await Transaction();
        var p = await PieceVerrouillee(id); Version(version, p.Version); Brouillon(p); await Periode(p.PeriodeId);
        db.PiecesAnalytiques.Remove(p); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { p.Id };
    }
    public async Task<object> Extourner(int id, ExtourneAnalytiqueSaisie s)
    {
        await Autoriser(ActionDroit.Supprimer); await using var tx = await Transaction();
        var p = await PieceVerrouillee(id); Version(s.Version, p.Version);
        if (p.Statut != StatutPieceAnalytique.Validee || p.ExtourneDeId != null || p.ExtourneeParId != null)
            throw new ErreurAnalytique("Seule une pièce validée non encore extournée peut être extournée.");
        var periode = await Periode(s.PeriodeId); DansPeriode(periode, s.Date);
        if (s.Date < p.Date || s.Date > AujourdHui) throw new ErreurAnalytique("L'extourne doit être datée entre la pièce d'origine et aujourd'hui.");
        var motif = Obligatoire(s.Motif, 1000, "Le motif d'extourne");
        var e = new PieceAnalytique
        {
            Date = s.Date, DateOperation = s.Date, PeriodeId = periode.Id, AxeId = p.AxeId, DepotId = p.DepotId, CompteId = p.CompteId,
            AxeCode = p.AxeCode, AxeLibelle = p.AxeLibelle, CompteCode = p.CompteCode, CompteLibelle = p.CompteLibelle, Nature = p.Nature,
            Montant = -p.Montant, Libelle = $"Extourne {p.Numero}", Reference = p.Numero, MotifExtourne = motif,
            TypeSource = p.TypeSource, SourceId = p.SourceId, SourceNumero = p.SourceNumero, SourceChantierId = p.SourceChantierId,
            ExtourneDeId = p.Id, Statut = StatutPieceAnalytique.Validee, CreePar = acces.Login, ValideePar = acces.Login, ValideeLe = DateTime.UtcNow,
            Repartition = p.Repartition.Select(l => new LignePieceAnalytique
            {
                CentreId = l.CentreId, CentreCode = l.CentreCode, CentreLibelle = l.CentreLibelle,
                Pourcentage = l.Pourcentage, Montant = -l.Montant
            }).ToList()
        };
        e.Numero = await sequences.Suivant("ANA", e.Date); db.PiecesAnalytiques.Add(e);
        await db.SaveChangesAsync(); p.ExtourneeParId = e.Id; p.CleSource = null; Toucher(p);
        await db.SaveChangesAsync(); await tx.CommitAsync(); return new { e.Id, e.Version };
    }

    static object PieceVue(PieceAnalytique p, string? sourceUrl = null) => new
    {
        p.Id, p.Numero, p.Date, p.DateOperation, p.PeriodeId, p.AxeId, p.DepotId, p.CompteId,
        p.AxeCode, p.AxeLibelle, p.CompteCode, p.CompteLibelle, p.Nature, p.Libelle, p.Reference,
        p.Montant, p.Statut, p.TypeSource, p.SourceId, p.SourceNumero, p.ExtourneDeId, p.ExtourneeParId,
        p.Version, p.CreeLe, p.CreePar, p.ModifieLe, p.ModifiePar, p.ValideeLe, p.ValideePar,
        p.Notes, p.MotifExtourne, SourceUrl = sourceUrl,
        Repartition = p.Repartition.OrderBy(l => l.CentreCode).Select(l => new
        {
            l.Id, l.CentreId, l.CentreCode, l.CentreLibelle, l.Pourcentage, l.Montant
        })
    };
    async Task<IQueryable<PieceAnalytique>> PiecesAutorisees(int? axeId = null, int? periodeId = null, int? depotId = null)
    {
        var ids = await acces.Depots();
        if (depotId != null) await Depot(depotId.Value);
        return db.PiecesAnalytiques.AsNoTracking().Where(p => (ids == null || ids.Contains(p.DepotId))
            && (axeId == null || p.AxeId == axeId) && (periodeId == null || p.PeriodeId == periodeId) && (depotId == null || p.DepotId == depotId));
    }
    public async Task<object> Pieces(int? axeId, int? periodeId, int? depotId, StatutPieceAnalytique? statut, string? q,
        DateOnly? du = null, DateOnly? au = null, TypeSourceAnalytique? source = null, NatureAnalytique? nature = null, string? compte = null,
        decimal? montantMin = null, decimal? montantMax = null)
    {
        await Autoriser(ActionDroit.Lire);
        if (statut != null && !Enum.IsDefined(statut.Value)) throw new ErreurAnalytique("Statut de pièce invalide.");
        var query = await PiecesAutorisees(axeId, periodeId, depotId);
        if (statut != null) query = query.Where(p => p.Statut == statut);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var terme = q.Trim().ToLower();
            query = query.Where(p => (p.Numero ?? "").ToLower().Contains(terme) || p.Libelle.ToLower().Contains(terme)
                || (p.Reference ?? "").ToLower().Contains(terme));
        }
        if (du != null) query = query.Where(p => p.Date >= du);
        if (au != null) query = query.Where(p => p.Date <= au);
        if (source != null) query = query.Where(p => p.TypeSource == source);
        if (nature != null) query = query.Where(p => p.Nature == nature);
        if (!string.IsNullOrWhiteSpace(compte)) { var c = compte.Trim().ToLower(); query = query.Where(p => p.CompteCode.ToLower().StartsWith(c) || p.CompteLibelle.ToLower().Contains(c)); }
        if (montantMin != null) query = query.Where(p => (p.Montant < 0 ? -p.Montant : p.Montant) >= montantMin);
        if (montantMax != null) query = query.Where(p => (p.Montant < 0 ? -p.Montant : p.Montant) <= montantMax);
        var total = await query.CountAsync();
        var pieces = await query.OrderByDescending(p => p.Date).ThenByDescending(p => p.Id).Take(500).ToListAsync();
        return new { Items = pieces.Select(p => PieceVue(p)), Total = total, Tronque = total > 500 };
    }
    public async Task<object> Detail(int id)
    {
        await Autoriser(ActionDroit.Lire);
        var p = await db.PiecesAnalytiques.AsNoTracking().Include(p => p.Repartition).FirstOrDefaultAsync(p => p.Id == id)
            ?? throw new ErreurAnalytique("Pièce analytique introuvable.");
        await Depot(p.DepotId);
        string? url = null;
        if (p.TypeSource != TypeSourceAnalytique.Manuelle && await SourcePermise(p.TypeSource))
            url = p.TypeSource switch
            {
                TypeSourceAnalytique.FactureVente => $"/documents/voir/{p.SourceId}",
                TypeSourceAnalytique.FactureAchat => $"/achats/factures/{p.SourceId}",
                TypeSourceAnalytique.ConsommationBtp => $"/btp/chantiers/{p.SourceChantierId}",
                _ => null
            };
        return PieceVue(p, url);
    }

    public async Task<object> Budgets(int? axeId, int? periodeId, int? depotId)
    {
        await Autoriser(ActionDroit.Lire); var ids = await acces.Depots();
        if (depotId != null) await Depot(depotId.Value);
        return await db.BudgetsAnalytiques.AsNoTracking()
            .Join(db.CentresAnalytiques.AsNoTracking(), b => b.CentreId, c => c.Id, (b, c) => new { Budget = b, Centre = c })
            .Where(x => (ids == null || ids.Contains(x.Centre.DepotId)) && (axeId == null || x.Centre.AxeId == axeId)
                && (periodeId == null || x.Budget.PeriodeId == periodeId) && (depotId == null || x.Centre.DepotId == depotId))
            .OrderBy(x => x.Centre.Code).ThenBy(x => x.Budget.Nature).Select(x => new
            {
                x.Budget.Id, x.Budget.PeriodeId, x.Budget.CentreId, x.Centre.AxeId, x.Centre.DepotId,
                x.Budget.Nature, x.Budget.Montant, x.Budget.Version, CentreCode = x.Centre.Code, CentreLibelle = x.Centre.Libelle
            }).ToListAsync();
    }
    public async Task<object> EnregistrerBudget(int? id, BudgetAnalytiqueSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        AnalytiqueCalculs.VerifierMontant(s.Montant, true, true);
        if (!Enum.IsDefined(s.Nature)) throw new ErreurAnalytique("Nature de budget invalide.");
        await using var tx = await Transaction();
        BudgetAnalytique b;
        if (id == null) b = new BudgetAnalytique();
        else
        {
            b = await db.BudgetsAnalytiques.FindAsync(id) ?? throw new ErreurAnalytique("Budget introuvable.");
            var origine = await db.CentresAnalytiques.AsNoTracking().FirstAsync(c => c.Id == b.CentreId);
            await Depot(origine.DepotId); Version(s.Version, b.Version);
            if (b.PeriodeId != s.PeriodeId || b.CentreId != s.CentreId || b.Nature != s.Nature)
                throw new ErreurAnalytique("La période, le centre et la nature d'un budget sont immuables. Créez un autre budget.");
            b.Version++;
        }
        await Periode(s.PeriodeId);
        var c = await db.CentresAnalytiques.AsNoTracking().FirstOrDefaultAsync(c => c.Id == s.CentreId && c.Actif)
            ?? throw new ErreurAnalytique("Choisissez un centre analytique actif.");
        await Depot(c.DepotId, true); await AxeActif(c.AxeId);
        b.PeriodeId = s.PeriodeId; b.CentreId = s.CentreId; b.Nature = s.Nature; b.Montant = s.Montant; b.ModifieLe = DateTime.UtcNow; b.ModifiePar = acces.Login;
        if (id == null) db.BudgetsAnalytiques.Add(b);
        await db.SaveChangesAsync(); await tx.CommitAsync(); return new { b.Id, b.Version };
    }
    public async Task<object> SupprimerBudget(int id, int version)
    {
        await Autoriser(ActionDroit.Supprimer); await using var tx = await Transaction();
        var b = await db.BudgetsAnalytiques.FindAsync(id) ?? throw new ErreurAnalytique("Budget introuvable.");
        var c = await db.CentresAnalytiques.AsNoTracking().FirstAsync(c => c.Id == b.CentreId);
        await Depot(c.DepotId); Version(version, b.Version); await Periode(b.PeriodeId);
        db.BudgetsAnalytiques.Remove(b); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { b.Id };
    }

    static TotauxAnalytiques Totaux(decimal charges, decimal produits, decimal budgetCharges, decimal budgetProduits) => new(
        charges, produits, produits - charges, budgetCharges, budgetProduits, budgetProduits - budgetCharges,
        budgetCharges - charges, produits - budgetProduits, produits - charges - (budgetProduits - budgetCharges));

    public async Task<RapportAnalytique> Rapport(int axeId, int periodeId, int? depotId)
    {
        await Autoriser(ActionDroit.Lire);
        // Un même instantané pour les écritures, budgets, libellés et état de clôture, sans bloquer les écritures.
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var axe = await db.AxesAnalytiques.AsNoTracking().FirstOrDefaultAsync(a => a.Id == axeId)
            ?? throw new ErreurAnalytique("Choisissez un axe pour le rapport : les axes ne se cumulent pas.");
        var periode = await db.PeriodesAnalytiques.AsNoTracking().FirstOrDefaultAsync(p => p.Id == periodeId)
            ?? throw new ErreurAnalytique("Choisissez une période analytique pour le rapport.");
        var ids = await acces.Depots(); if (depotId != null) await Depot(depotId.Value);
        var query = await PiecesAutorisees(axeId, periodeId, depotId);
        var nbBrouillons = await query.CountAsync(p => p.Statut == StatutPieceAnalytique.Brouillon);
        var pieces = await query.Include(p => p.Repartition).Where(p => p.Statut == StatutPieceAnalytique.Validee).ToListAsync();
        var centres = await db.CentresAnalytiques.AsNoTracking().Where(c => c.AxeId == axeId && (ids == null || ids.Contains(c.DepotId))
            && (depotId == null || c.DepotId == depotId)).OrderBy(c => c.Code).ToListAsync();
        var centreIds = centres.Select(c => c.Id).ToList();
        var budgets = await db.BudgetsAnalytiques.AsNoTracking().Where(b => b.PeriodeId == periodeId && centreIds.Contains(b.CentreId)).ToListAsync();
        var lignes = pieces.SelectMany(p => p.Repartition.Select(l => new { Piece = p, Ligne = l })).ToList();
        var etat = new List<CentreRapportAnalytique>();
        foreach (var c in centres)
        {
            var ls = lignes.Where(l => l.Ligne.CentreId == c.Id).ToList();
            var bs = budgets.Where(b => b.CentreId == c.Id).ToList();
            var t = Totaux(ls.Where(l => l.Piece.Nature == NatureAnalytique.Charge).Sum(l => l.Ligne.Montant),
                ls.Where(l => l.Piece.Nature == NatureAnalytique.Produit).Sum(l => l.Ligne.Montant),
                bs.Where(b => b.Nature == NatureAnalytique.Charge).Sum(b => b.Montant), bs.Where(b => b.Nature == NatureAnalytique.Produit).Sum(b => b.Montant));
            var historique = ls.OrderByDescending(l => l.Piece.Date).ThenByDescending(l => l.Piece.Id).Select(l => l.Ligne).FirstOrDefault();
            etat.Add(new(c.Id, historique?.CentreCode ?? c.Code, historique?.CentreLibelle ?? c.Libelle, c.DepotId,
                t.Charges, t.Produits, t.Resultat, t.BudgetCharges, t.BudgetProduits, t.BudgetResultat, t.EcartCharges, t.EcartProduits, t.EcartResultat));
        }
        var synthese = Totaux(etat.Sum(c => c.Charges), etat.Sum(c => c.Produits), etat.Sum(c => c.BudgetCharges), etat.Sum(c => c.BudgetProduits));
        var comptes = pieces.GroupBy(p => new { p.CompteId, p.CompteCode, p.Nature }).OrderBy(g => g.Key.CompteCode)
            .Select(g => new CompteRapportAnalytique(g.Key.CompteCode, g.OrderByDescending(p => p.Date).ThenByDescending(p => p.Id).First().CompteLibelle,
                g.Key.Nature, g.Sum(p => p.Montant))).ToList();
        await tx.CommitAsync(); return new(axe, periode, synthese, etat, comptes, nbBrouillons, pieces.Count);
    }
    public async Task<byte[]> RapportCsv(int axeId, int periodeId, int? depotId)
    {
        var r = await Rapport(axeId, periodeId, depotId);
        var texte = new StringBuilder("Axe;Période;Centre;Libellé;Dépôt;Charges;Produits;Résultat;Budget charges;Budget produits;Budget résultat;Écart charges favorable;Écart produits favorable;Écart résultat favorable\r\n");
        foreach (var c in r.Centres)
            texte.AppendLine(string.Join(';', AnalytiqueCalculs.CelluleCsv(r.Axe.Code), AnalytiqueCalculs.CelluleCsv(r.Periode.Code),
                AnalytiqueCalculs.CelluleCsv(c.CentreCode), AnalytiqueCalculs.CelluleCsv(c.CentreLibelle), c.DepotId.ToString(),
                AnalytiqueCalculs.MontantCsv(c.Charges), AnalytiqueCalculs.MontantCsv(c.Produits), AnalytiqueCalculs.MontantCsv(c.Resultat),
                AnalytiqueCalculs.MontantCsv(c.BudgetCharges), AnalytiqueCalculs.MontantCsv(c.BudgetProduits), AnalytiqueCalculs.MontantCsv(c.BudgetResultat),
                AnalytiqueCalculs.MontantCsv(c.EcartCharges), AnalytiqueCalculs.MontantCsv(c.EcartProduits), AnalytiqueCalculs.MontantCsv(c.EcartResultat)));
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(texte.ToString())).ToArray();
    }
}
