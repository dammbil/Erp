using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public class ConflitRestauration(string message) : Exception(message);
public record TableRestaurationSaisie(string? Code, string? Libelle, string? Salle, int Places, int DepotId, bool Actif = true, int Version = 0);
public record CarteRestaurationSaisie(int ArticleId, int DepotId, string? Categorie, PosteRestauration Poste, string? Allergenes,
    bool Disponible = true, bool Actif = true, int? NomenclatureId = null, decimal? PrixTtc = null, int Version = 0);
public record LigneCommandeRestaurationSaisie(int CarteId, decimal Quantite, string? Notes = null, int Id = 0);
public record CommandeRestaurationSaisie(ModeCommandeRestauration Mode, int DepotId, List<LigneCommandeRestaurationSaisie>? Lignes,
    int? TableId = null, int? TierId = null, string? ClientNom = null, int Couverts = 1, DateTime? DateEvenement = null,
    string? LieuEvenement = null, string? Contact = null, string? Notes = null, int Version = 0);
public record VersionRestauration(int Version);
public record EtatRestauration(int Version, StatutCommandeRestauration Statut);
public record AnnulationRestauration(int Version, string? Motif);
public record EncaissementRestauration(int Version, List<PaiementTicketSaisie>? Paiements);

/// <summary>Commandes et préparation ; les flux de stock et de paiement restent ceux du POS et de la fabrication.</summary>
public class RestaurationService(ErpDbContext db, AccesDepots acces, Droits droits, SequenceService sequences, PosService pos)
{
    public async Task<Parametres> VerifierActif()
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.RestaurationActive) throw new ErreurMetier("Le module Restauration est désactivé (Administration › Modules).");
        return p;
    }

    async Task Autoriser(ActionDroit action, bool cuisine = false)
    {
        await VerifierActif();
        await droits.Exiger(cuisine ? Modules.Cuisine : Modules.Restauration, action);
    }

    async Task DepotAutorise(int depotId, bool actif = false)
    {
        var ids = await acces.Depots();
        if (ids != null && !ids.Contains(depotId)) throw new ErreurDroit("Ce dépôt ne vous est pas affecté.");
        if (!await db.Depots.AnyAsync(d => d.Id == depotId && !d.Virtuel && (!actif || d.Actif)))
            throw new ErreurMetier("Choisissez un dépôt réel et actif pour cette commande.");
    }

    static string? Texte(string? valeur, int longueur, string champ)
    {
        var v = valeur?.Trim();
        if (v?.Length > longueur) throw new ErreurMetier($"{champ} : {longueur} caractères maximum.");
        return string.IsNullOrEmpty(v) ? null : v;
    }

    static void Version(int attendue, int actuelle)
    {
        if (attendue != actuelle) throw new ConflitRestauration("Cet élément a été modifié entre-temps. Actualisez avant de recommencer.");
    }

    static void Toucher(CommandeRestauration c) { c.Version++; c.ModifieLe = DateTime.UtcNow; }

    async Task<IQueryable<CommandeRestauration>> CommandesAutorisees()
    {
        var ids = await acces.Depots();
        var q = db.CommandesRestauration.AsNoTracking();
        return ids == null ? q : q.Where(c => ids.Contains(c.DepotId));
    }

    static IQueryable<CommandeRestauration> Actives(IQueryable<CommandeRestauration> q) =>
        q.Where(c => c.Statut != StatutCommandeRestauration.Encaissee && c.Statut != StatutCommandeRestauration.Annulee);

    static IQueryable<CommandeRestauration> Dates(IQueryable<CommandeRestauration> q, DateOnly? du, DateOnly? au)
    {
        if (du != null && au != null && du > au) throw new ErreurMetier("La date de fin doit suivre la date de début.");
        if (du != null)
        {
            var local = du.Value.ToDateTime(TimeOnly.MinValue);
            var utc = DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime(); // CreeLe est en UTC : borne du jour local
            q = q.Where(c => c.DateEvenement != null ? c.DateEvenement >= local : c.CreeLe >= utc);
        }
        if (au != null && au.Value < DateOnly.MaxValue)
        {
            var local = au.Value.AddDays(1).ToDateTime(TimeOnly.MinValue);
            var utc = DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime(); // CreeLe est en UTC : borne du jour local
            q = q.Where(c => c.DateEvenement != null ? c.DateEvenement < local : c.CreeLe < utc);
        }
        return q;
    }

    async Task<List<object>> TablesVues()
    {
        var ids = await acces.Depots();
        var tables = await db.TablesRestauration.AsNoTracking().Where(t => ids == null || ids.Contains(t.DepotId))
            .OrderBy(t => t.Salle).ThenBy(t => t.Code).ToListAsync();
        var occupees = await Actives(await CommandesAutorisees()).Where(c => c.TableId != null)
            .Select(c => new { c.TableId, c.Id, c.Numero, c.Statut }).ToListAsync();
        return tables.Select(t =>
        {
            var c = occupees.FirstOrDefault(c => c.TableId == t.Id);
            return (object)new { t.Id, t.Code, t.Libelle, t.Salle, t.Places, t.DepotId, t.Actif, t.Version,
                CommandeId = c?.Id, CommandeNumero = c?.Numero, CommandeStatut = c?.Statut };
        }).ToList();
    }

    static object CarteVue(CarteRestauration c) => new
    {
        c.Id, c.ArticleId, c.DepotId, Code = c.Article!.Code, c.Article.Designation, c.Categorie, c.Poste, c.Allergenes,
        c.Disponible, c.Actif, c.NomenclatureId, PrixTtc = c.PrixTtc ?? PosCalculs.PrixTtc(c.Article, c.Article.TauxTva?.Taux ?? 0),
        PrixPersonnaliseTtc = c.PrixTtc, TauxTva = c.Article.TauxTva?.Taux ?? 0, c.Version
    };

    async Task<List<object>> CarteVues()
    {
        var ids = await acces.Depots();
        return (await db.CarteRestauration.AsNoTracking().Include(c => c.Article).ThenInclude(a => a!.TauxTva)
            .Where(c => ids == null || ids.Contains(c.DepotId)).OrderBy(c => c.Categorie).ThenBy(c => c.Article!.Designation).ToListAsync()).Select(CarteVue).ToList();
    }

    public async Task<object> Contexte()
    {
        var p = await VerifierActif();
        var salle = await droits.Peut(Modules.Restauration, ActionDroit.Lire);
        if (!salle) await droits.Exiger(Modules.Cuisine, ActionDroit.Lire);
        var depots = await (await acces.FiltrerDepots(db.Depots.AsNoTracking())).Where(d => d.Actif && !d.Virtuel)
            .OrderBy(d => d.Code).Select(d => new { d.Id, d.Code, d.Libelle }).ToListAsync();
        var articles = salle ? await (await acces.FiltrerArticles(db.Articles.AsNoTracking().Include(a => a.TauxTva)))
            .Where(a => a.Actif && !a.EstModele && a.Suivi != TypeSuivi.Serie && a.Usage != UsageArticle.Achat).OrderBy(a => a.Designation).ToListAsync() : [];
        var articleIds = articles.Select(a => a.Id).ToList();
        return new
        {
            Depots = depots, Tables = await TablesVues(), Carte = salle ? await CarteVues() : [],
            Articles = articles.Select(a => new { a.Id, a.Code, a.Designation, PrixTtc = PosCalculs.PrixTtc(a, a.TauxTva?.Taux ?? 0), TauxTva = a.TauxTva?.Taux ?? 0 }),
            Nomenclatures = salle && p.FabricationActive ? await db.Nomenclatures.AsNoTracking().Where(n => n.Actif && articleIds.Contains(n.ArticleId))
                .OrderBy(n => n.Code).Select(n => new { n.Id, n.Code, n.Libelle, n.ArticleId, n.Quantite }).ToListAsync() : [],
            Clients = salle ? await db.Tiers.AsNoTracking().Where(t => t.Actif && t.EstClient && !t.Bloque).OrderBy(t => t.RaisonSociale)
                .Select(t => new { t.Id, t.Code, t.RaisonSociale }).ToListAsync() : [],
            p.PosActive, p.FabricationActive
        };
    }

    public async Task<object> Tables() { await Autoriser(ActionDroit.Lire); return await TablesVues(); }
    public async Task<object> Carte() { await Autoriser(ActionDroit.Lire); return await CarteVues(); }

    async Task<TableRestauration> VerrouillerTable(int id) =>
        (await db.TablesRestauration.FromSqlInterpolated($"SELECT * FROM \"TablesRestauration\" WHERE \"Id\" = {id} FOR UPDATE").ToListAsync())
            .FirstOrDefault() ?? throw new ErreurMetier("Table introuvable.");

    public async Task<object> EnregistrerTable(int? id, TableRestaurationSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        await DepotAutorise(s.DepotId, true);
        var code = Texte(s.Code, 40, "Code")?.ToUpperInvariant() ?? throw new ErreurMetier("Le code de la table est obligatoire.");
        if (s.Places < 1 || s.Places > 500) throw new ErreurMetier("Indiquez de 1 à 500 places.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var t = id == null ? new TableRestauration() : await VerrouillerTable(id.Value);
        if (id != null)
        {
            await DepotAutorise(t.DepotId); Version(s.Version, t.Version);
            if (t.DepotId != s.DepotId && await db.CommandesRestauration.AnyAsync(c => c.TableId == t.Id))
                throw new ErreurMetier("Le dépôt d'une table ayant un historique ne se modifie plus. Créez une autre table dans le nouveau dépôt.");
            if (await Actives(db.CommandesRestauration).AnyAsync(c => c.TableId == t.Id) && (t.DepotId != s.DepotId || !s.Actif || s.Places < t.Places))
                throw new ErreurMetier("La table est occupée : son dépôt, sa capacité et sa disponibilité se changent après libération.");
            t.Version++;
        }
        t.Code = code; t.Libelle = Texte(s.Libelle, 120, "Libellé") ?? code; t.Salle = Texte(s.Salle, 100, "Salle") ?? "Salle";
        t.Places = s.Places; t.DepotId = s.DepotId; t.Actif = s.Actif;
        if (id == null) db.TablesRestauration.Add(t);
        await db.SaveChangesAsync(); await tx.CommitAsync();
        return new { t.Id, t.Code, t.Libelle, t.Salle, t.Places, t.DepotId, t.Actif, t.Version };
    }

    public async Task<object> SupprimerTable(int id, int version)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var t = await VerrouillerTable(id); await DepotAutorise(t.DepotId); Version(version, t.Version);
        if (await Actives(db.CommandesRestauration).AnyAsync(c => c.TableId == id)) throw new ErreurMetier("Cette table est occupée.");
        var historique = await db.CommandesRestauration.AnyAsync(c => c.TableId == id);
        if (historique) { t.Actif = false; t.Version++; } else db.TablesRestauration.Remove(t);
        await db.SaveChangesAsync(); await tx.CommitAsync(); return new { Id = id, Actif = false, Supprime = !historique };
    }

    public async Task<object> EnregistrerCarte(int? id, CarteRestaurationSaisie s)
    {
        var p = await VerifierActif();
        await droits.Exiger(Modules.Restauration, id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        await DepotAutorise(s.DepotId, true);
        if (!Enum.IsDefined(s.Poste)) throw new ErreurMetier("Poste de préparation inconnu.");
        if (s.PrixTtc is < 0 or > 100000000) throw new ErreurMetier("Prix TTC invalide.");
        var article = await (await acces.FiltrerArticles(db.Articles.AsNoTracking().Include(a => a.TauxTva)))
            .FirstOrDefaultAsync(a => a.Id == s.ArticleId && a.Actif && !a.EstModele) ?? throw new ErreurMetier("Article introuvable dans votre périmètre.");
        if (article.Suivi == TypeSuivi.Serie) throw new ErreurMetier("Les articles suivis par numéro de série se vendent directement au POS.");
        if (!article.Vendable) throw new ErreurMetier($"{article.Code} est un article d'achat seulement : il ne peut pas être vendu.");
        if (s.NomenclatureId != null && (!p.FabricationActive || !await db.Nomenclatures.AnyAsync(n => n.Id == s.NomenclatureId && n.ArticleId == s.ArticleId && n.Actif)))
            throw new ErreurMetier("Choisissez une nomenclature active de cet article (module Fabrication actif).");
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = id == null ? new CarteRestauration() : (await db.CarteRestauration
            .FromSqlInterpolated($"SELECT * FROM \"CarteRestauration\" WHERE \"Id\" = {id.Value} FOR UPDATE").ToListAsync()).FirstOrDefault()
            ?? throw new ErreurMetier("Élément de carte introuvable.");
        if (id != null)
        {
            await DepotAutorise(c.DepotId); Version(s.Version, c.Version);
            if ((c.DepotId != s.DepotId || c.ArticleId != s.ArticleId) && await db.LignesCommandesRestauration.AnyAsync(l => l.CarteId == c.Id))
                throw new ErreurMetier("L'article et le dépôt d'un élément de carte utilisé ne se modifient plus. Créez un autre élément de carte.");
            c.Version++;
        }
        c.ArticleId = s.ArticleId; c.DepotId = s.DepotId; c.Categorie = Texte(s.Categorie, 100, "Catégorie") ?? "Carte";
        c.Poste = s.Poste; c.Allergenes = Texte(s.Allergenes, 1000, "Allergènes"); c.Disponible = s.Disponible; c.Actif = s.Actif;
        c.NomenclatureId = s.NomenclatureId; c.PrixTtc = s.PrixTtc == null ? null : Montant.A3(s.PrixTtc.Value);
        if (id == null) db.CarteRestauration.Add(c);
        await db.SaveChangesAsync(); await tx.CommitAsync(); c.Article = article; return CarteVue(c);
    }

    public async Task<object> SupprimerCarte(int id, int version)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = (await db.CarteRestauration.FromSqlInterpolated($"SELECT * FROM \"CarteRestauration\" WHERE \"Id\" = {id} FOR UPDATE").ToListAsync())
            .FirstOrDefault() ?? throw new ErreurMetier("Élément de carte introuvable.");
        await DepotAutorise(c.DepotId); Version(version, c.Version);
        var historique = await db.LignesCommandesRestauration.AnyAsync(l => l.CarteId == id);
        if (historique) { c.Actif = false; c.Disponible = false; c.Version++; } else db.CarteRestauration.Remove(c);
        await db.SaveChangesAsync(); await tx.CommitAsync(); return new { Id = id, Actif = false, Supprime = !historique };
    }

    static object Vue(CommandeRestauration c, bool cuisine = false, PosteRestauration? poste = null)
    {
        var lignes = c.Lignes.OrderBy(l => l.Ordre).Where(l => poste == null || l.Poste == poste).ToList();
        if (cuisine) return new
        {
            c.Id, c.Numero, c.Version, c.Mode, c.Statut, c.DepotId, c.TableId, TableCode = c.Table?.Code, Salle = c.Table?.Salle,
            c.Couverts, c.DateEvenement, c.LieuEvenement, c.Notes, c.CreeLe, c.ModifieLe, c.EnvoyeeLe, c.PreteLe, c.ServieLe,
            Lignes = lignes.Select(l => new { l.Id, l.CarteId, l.ArticleId, l.Ordre, l.Code, l.Designation, l.Categorie, l.Poste, l.Allergenes, l.Quantite, l.Notes })
        };
        return new
        {
            c.Id, c.Numero, c.Version, c.Mode, c.Statut, c.DepotId, c.TableId, TableCode = c.Table?.Code, Salle = c.Table?.Salle,
            c.TierId, c.ClientNom, c.Couverts, c.DateEvenement, c.LieuEvenement, c.Contact, c.Notes, c.Utilisateur,
            c.CreeLe, c.ModifieLe, c.EnvoyeeLe, c.PreteLe, c.ServieLe, c.EncaisseeLe, c.AnnuleeLe, c.MotifAnnulation,
            c.TicketPosId, TicketNumero = c.TicketPos?.Numero, c.TotalHt, c.TotalTva, c.TotalTtc,
            Lignes = lignes.Select(l => new { l.Id, l.CarteId, l.ArticleId, l.Ordre, l.Code, l.Designation, l.Categorie, l.Poste, l.Allergenes,
                l.NomenclatureId, l.Quantite, l.PrixUnitaireTtc, l.TauxTva, l.MontantHt, l.MontantTva, l.MontantTtc, l.Notes })
        };
    }

    async Task<object> VueCommande(int id, bool cuisine = false)
    {
        var c = await (await CommandesAutorisees()).Include(c => c.Lignes).Include(c => c.Table).Include(c => c.TicketPos)
            .FirstOrDefaultAsync(c => c.Id == id) ?? throw new ErreurDroit("Cette commande n'est plus accessible depuis vos dépôts.");
        return Vue(c, cuisine);
    }

    public async Task<object> Commandes(int? depotId, ModeCommandeRestauration? mode, StatutCommandeRestauration? statut,
        string? recherche, bool archives, DateOnly? du, DateOnly? au)
    {
        await Autoriser(ActionDroit.Lire);
        var q = await CommandesAutorisees();
        if (depotId != null) { await DepotAutorise(depotId.Value); q = q.Where(c => c.DepotId == depotId); }
        if (mode != null) q = q.Where(c => c.Mode == mode);
        if (statut != null) q = q.Where(c => c.Statut == statut); else if (!archives) q = Actives(q);
        if (!string.IsNullOrWhiteSpace(recherche))
        {
            var s = recherche.Trim().ToLower();
            q = q.Where(c => c.Numero.ToLower().Contains(s) || c.ClientNom.ToLower().Contains(s)
                || (c.Table != null && (c.Table.Code.ToLower().Contains(s) || c.Table.Libelle.ToLower().Contains(s) || c.Table.Salle.ToLower().Contains(s))));
        }
        q = Dates(q, du, au);
        return (await q.Include(c => c.Lignes).Include(c => c.Table).Include(c => c.TicketPos).OrderByDescending(c => c.Id).Take(300).ToListAsync())
            .Select(c => Vue(c)).ToList();
    }

    public async Task<object> Commande(int id)
    {
        await Autoriser(ActionDroit.Lire);
        var c = await db.CommandesRestauration.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id) ?? throw new ErreurMetier("Commande introuvable.");
        await DepotAutorise(c.DepotId); return await VueCommande(id);
    }

    async Task<CommandeRestauration> VerrouillerCommande(int id)
    {
        var c = (await db.CommandesRestauration.FromSqlInterpolated($"SELECT * FROM \"CommandesRestauration\" WHERE \"Id\" = {id} FOR UPDATE").ToListAsync())
            .FirstOrDefault() ?? throw new ErreurMetier("Commande introuvable.");
        await DepotAutorise(c.DepotId);
        await db.Entry(c).Collection(x => x.Lignes).LoadAsync(); return c;
    }

    async Task Appliquer(CommandeRestauration c, CommandeRestaurationSaisie s)
    {
        await DepotAutorise(s.DepotId, true);
        if (!Enum.IsDefined(s.Mode)) throw new ErreurMetier("Mode de commande inconnu.");
        if (s.Couverts < 1 || s.Couverts > 100000) throw new ErreurMetier("Indiquez un nombre de couverts positif.");
        if (s.Mode == ModeCommandeRestauration.SurPlace && s.TableId == null) throw new ErreurMetier("Choisissez une table pour le service sur place.");
        if (s.Mode != ModeCommandeRestauration.SurPlace && s.TableId != null) throw new ErreurMetier("Une table est réservée aux commandes sur place.");
        foreach (var tableId in new[] { c.TableId, s.TableId }.Where(x => x != null).Select(x => x!.Value).Distinct().OrderBy(x => x))
        {
            var t = await VerrouillerTable(tableId); await DepotAutorise(t.DepotId);
            if (s.TableId == tableId)
            {
                if (!t.Actif || t.DepotId != s.DepotId) throw new ErreurMetier("La table doit être active dans le dépôt de la commande.");
                if (s.Couverts > t.Places) throw new ErreurMetier($"Cette table dispose de {t.Places} places.");
                if (await Actives(db.CommandesRestauration).AnyAsync(x => x.TableId == tableId && x.Id != c.Id))
                    throw new ConflitRestauration("Cette table est déjà occupée. Actualisez le plan de salle.");
            }
        }
        var client = s.TierId == null ? null : await db.Tiers.AsNoTracking().FirstOrDefaultAsync(t => t.Id == s.TierId && t.Actif && t.EstClient && !t.Bloque)
            ?? (s.TierId == null ? null : throw new ErreurMetier("Client introuvable, inactif ou bloqué."));
        c.Mode = s.Mode; c.DepotId = s.DepotId; c.TableId = s.TableId; c.TierId = client?.Id;
        c.ClientNom = client?.RaisonSociale ?? Texte(s.ClientNom, 200, "Nom du client") ?? "";
        c.Couverts = s.Couverts; c.DateEvenement = s.DateEvenement == null ? null : DateTime.SpecifyKind(s.DateEvenement.Value, DateTimeKind.Unspecified);
        c.LieuEvenement = Texte(s.LieuEvenement, 500, "Lieu de l'événement"); c.Contact = Texte(s.Contact, 200, "Contact"); c.Notes = Texte(s.Notes, 4000, "Notes");
        if (s.Mode == ModeCommandeRestauration.Traiteur && (c.DateEvenement == null || c.LieuEvenement == null || c.ClientNom.Length == 0))
            throw new ErreurMetier("Pour un événement traiteur, indiquez le client, la date et le lieu.");
        if (s.Lignes == null || s.Lignes.Count == 0 || s.Lignes.Count > 200) throw new ErreurMetier("La commande doit contenir de 1 à 200 lignes.");
        if (s.Lignes.Any(l => l.Quantite <= 0 || l.Quantite > 100000 || l.Quantite != Montant.A3(l.Quantite)))
            throw new ErreurMetier("Quantité invalide : utilisez un nombre positif avec au plus trois décimales.");
        var nonNuls = s.Lignes.Where(l => l.Id != 0).Select(l => l.Id).ToList();
        if (nonNuls.Count != nonNuls.Distinct().Count()) throw new ErreurMetier("Une ligne a été envoyée plusieurs fois.");
        var precedentes = c.Lignes.ToDictionary(l => l.Id);
        var cartesIds = s.Lignes.Select(l => l.CarteId).Distinct().ToList();
        var cartes = await db.CarteRestauration.AsNoTracking().Include(x => x.Article).ThenInclude(a => a!.TauxTva)
            .Where(x => cartesIds.Contains(x.Id) && x.DepotId == s.DepotId).ToDictionaryAsync(x => x.Id);
        var lignes = new List<LigneCommandeRestauration>();
        foreach (var l in s.Lignes)
        {
            if (!cartes.TryGetValue(l.CarteId, out var carte) || !carte.Actif || !carte.Disponible || carte.Article is not { Actif: true, EstModele: false })
                throw new ErreurMetier("Un article de la carte est indisponible dans ce dépôt.");
            if (carte.Article.Suivi == TypeSuivi.Serie) throw new ErreurMetier("Cet article suivi par numéro de série doit être vendu directement au POS.");
            LigneCommandeRestauration n;
            if (l.Id != 0)
            {
                if (!precedentes.TryGetValue(l.Id, out var avant) || avant.CarteId != l.CarteId || avant.ArticleId != carte.ArticleId)
                    throw new ErreurMetier("Une ligne n'appartient pas à cette commande ou a changé d'article.");
                n = new() { CarteId = avant.CarteId, ArticleId = avant.ArticleId, Code = avant.Code, Designation = avant.Designation,
                    Categorie = avant.Categorie, Poste = avant.Poste, Allergenes = avant.Allergenes, NomenclatureId = avant.NomenclatureId,
                    PrixUnitaireTtc = avant.PrixUnitaireTtc, TauxTva = avant.TauxTva };
            }
            else n = new() { CarteId = carte.Id, ArticleId = carte.ArticleId, Code = carte.Article.Code, Designation = carte.Article.Designation,
                Categorie = carte.Categorie, Poste = carte.Poste, Allergenes = carte.Allergenes, NomenclatureId = carte.NomenclatureId,
                PrixUnitaireTtc = carte.PrixTtc ?? PosCalculs.PrixTtc(carte.Article, carte.Article.TauxTva?.Taux ?? 0), TauxTva = carte.Article.TauxTva?.Taux ?? 0 };
            n.Ordre = lignes.Count + 1; n.Quantite = l.Quantite; n.Notes = Texte(l.Notes, 1000, "Note de préparation"); lignes.Add(n);
        }
        if (c.Id != 0) db.LignesCommandesRestauration.RemoveRange(c.Lignes);
        c.Lignes = lignes; RestaurationCalculs.Totaliser(c);
    }

    public async Task<object> EnregistrerCommande(int? id, CommandeRestaurationSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = id == null ? new CommandeRestauration { Utilisateur = acces.Login } : await VerrouillerCommande(id.Value);
        if (id != null)
        {
            Version(s.Version, c.Version);
            if (c.Statut != StatutCommandeRestauration.Brouillon) throw new ErreurMetier("Seules les commandes en brouillon se modifient.");
        }
        await Appliquer(c, s);
        if (id == null) { c.Numero = await sequences.Suivant("RST", DateOnly.FromDateTime(DateTime.Today)); db.CommandesRestauration.Add(c); }
        else Toucher(c);
        await db.SaveChangesAsync(); await tx.CommitAsync(); return await VueCommande(c.Id);
    }

    public async Task<object> ChangerEtat(int id, EtatRestauration s, bool cuisine = false)
    {
        await Autoriser(ActionDroit.Modifier, cuisine);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await VerrouillerCommande(id); Version(s.Version, c.Version);
        RestaurationCalculs.VerifierTransition(c.Statut, s.Statut, cuisine);
        if (s.Statut == StatutCommandeRestauration.Envoyee)
        {
            if (c.Lignes.Count == 0) throw new ErreurMetier("La commande est vide.");
            var ids = c.Lignes.Select(l => l.CarteId).Distinct().ToList();
            if (await db.CarteRestauration.CountAsync(x => ids.Contains(x.Id) && x.DepotId == c.DepotId && x.Actif && x.Disponible && x.Article!.Actif) != ids.Count)
                throw new ErreurMetier("Un article n'est plus disponible. Corrigez la commande avant de l'envoyer.");
            c.EnvoyeeLe = DateTime.UtcNow;
        }
        c.Statut = s.Statut;
        if (s.Statut == StatutCommandeRestauration.Prete) c.PreteLe = DateTime.UtcNow;
        if (s.Statut == StatutCommandeRestauration.Servie) c.ServieLe = DateTime.UtcNow;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return await VueCommande(id, cuisine);
    }

    public async Task<object> Annuler(int id, AnnulationRestauration s)
    {
        await Autoriser(ActionDroit.Supprimer);
        var motif = Texte(s.Motif, 1000, "Motif") ?? throw new ErreurMetier("Indiquez le motif d'annulation.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await VerrouillerCommande(id); Version(s.Version, c.Version);
        if (!RestaurationCalculs.EstActive(c.Statut)) throw new ErreurMetier("Cette commande est déjà annulée ou encaissée. Un ticket encaissé s'annule depuis le POS.");
        c.Statut = StatutCommandeRestauration.Annulee; c.AnnuleeLe = DateTime.UtcNow; c.MotifAnnulation = motif; Toucher(c);
        await db.SaveChangesAsync(); await tx.CommitAsync(); return await VueCommande(id);
    }

    public async Task<object> Cuisine(int? depotId, PosteRestauration? poste)
    {
        await Autoriser(ActionDroit.Lire, true);
        if (depotId != null) await DepotAutorise(depotId.Value);
        var q = (await CommandesAutorisees()).Where(c => c.Statut == StatutCommandeRestauration.Envoyee || c.Statut == StatutCommandeRestauration.EnPreparation || c.Statut == StatutCommandeRestauration.Prete);
        if (depotId != null) q = q.Where(c => c.DepotId == depotId);
        if (poste != null) q = q.Where(c => c.Lignes.Any(l => l.Poste == poste));
        // Le filtre sélectionne des commandes ; leur état concerne toujours tous les postes et toutes les lignes.
        return (await q.Include(c => c.Lignes).Include(c => c.Table).OrderBy(c => c.EnvoyeeLe).Take(300).ToListAsync()).Select(c => Vue(c, true)).ToList();
    }

    public async Task<object> Encaisser(int id, EncaissementRestauration s)
    {
        await Autoriser(ActionDroit.Modifier);
        await droits.Exiger(Modules.Pos, ActionDroit.Creer);
        await pos.VerifierActif();
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await VerrouillerCommande(id);
        // Une réponse perdue peut être rejouée après clôture de session : aucun paiement supplémentaire n'est créé.
        if (c.Statut == StatutCommandeRestauration.Encaissee && c.TicketPosId != null)
        {
            var deja = await db.TicketsPos.AsNoTracking().FirstAsync(t => t.Id == c.TicketPosId);
            if (deja.Statut != StatutTicket.Valide) throw new ConflitRestauration("Le ticket lié a été annulé. Actualisez la commande.");
            await tx.CommitAsync(); return EncaissementVue(c, deja, true);
        }
        Version(s.Version, c.Version);
        if (c.Statut is not (StatutCommandeRestauration.Prete or StatutCommandeRestauration.Servie))
            throw new ErreurMetier("La commande doit être prête ou servie avant l'encaissement.");
        if (c.TicketPosId != null) throw new ConflitRestauration("Cette commande possède déjà un ticket.");
        var saisie = new TicketSaisie(c.TierId, null, $"Commande {c.Numero}" + (c.Notes == null ? "" : $" — {c.Notes}"),
            c.Lignes.OrderBy(l => l.Ordre).Select(l => new LigneTicketSaisie(l.ArticleId, l.Quantite, l.PrixUnitaireTtc, 0, null)).ToList(), s.Paiements ?? [], c.DepotId);
        var figees = c.Lignes.OrderBy(l => l.Ordre).Select(l => new LigneTicket { ArticleId = l.ArticleId, Ordre = l.Ordre, Code = l.Code,
            Designation = l.Designation, Quantite = l.Quantite, PrixUnitaireTtc = l.PrixUnitaireTtc, TauxTva = l.TauxTva }).ToList();
        var ticket = await pos.Valider(saisie, figees);
        // Le timbre du ticket s'ajoute au total de la commande (lignes) : comparaison hors timbre
        if (ticket.TotalTtc - ticket.Timbre != c.TotalTtc || ticket.TotalTva != c.TotalTva || ticket.TotalHt != c.TotalHt)
            throw new ErreurMetier("Le total du ticket ne correspond pas à la commande. Aucun paiement n'a été enregistré.");
        if (!string.IsNullOrEmpty(c.ClientNom)) ticket.ClientNom = c.ClientNom;
        c.TicketPosId = ticket.Id; c.Statut = StatutCommandeRestauration.Encaissee; c.EncaisseeLe = DateTime.UtcNow; Toucher(c);
        await db.SaveChangesAsync(); await tx.CommitAsync(); return EncaissementVue(c, ticket, false);
    }

    static object EncaissementVue(CommandeRestauration c, TicketPos t, bool deja) => new
    { t.Id, t.Numero, t.TotalTtc, t.MontantRendu, CommandeId = c.Id, CommandeNumero = c.Numero, CommandeVersion = c.Version, DejaEncaissee = deja };

    public async Task<object> Besoins(int? depotId, int? commandeId, DateOnly? du, DateOnly? au)
    {
        await Autoriser(ActionDroit.Lire);
        if (depotId != null) await DepotAutorise(depotId.Value);
        var q = Actives(await CommandesAutorisees());
        if (depotId != null) q = q.Where(c => c.DepotId == depotId);
        if (commandeId != null)
        {
            var d = await db.CommandesRestauration.AsNoTracking().Where(c => c.Id == commandeId).Select(c => (int?)c.DepotId).FirstOrDefaultAsync()
                ?? throw new ErreurMetier("Commande introuvable.");
            await DepotAutorise(d); q = q.Where(c => c.Id == commandeId);
        }
        var commandes = await Dates(q, du, au).Include(c => c.Lignes).ToListAsync();
        var nomenclatureIds = commandes.SelectMany(c => c.Lignes).Where(l => l.NomenclatureId != null).Select(l => l.NomenclatureId!.Value).Distinct().ToList();
        var nomenclatures = await db.Nomenclatures.AsNoTracking().Include(n => n.Composants).ThenInclude(c => c.Article).ThenInclude(a => a!.Unite)
            .Where(n => nomenclatureIds.Contains(n.Id)).ToDictionaryAsync(n => n.Id);
        var besoins = new Dictionary<(int Depot, int Article), (Article Article, decimal Quantite)>();
        var sans = new List<object>();
        foreach (var commande in commandes)
            foreach (var ligne in commande.Lignes)
            {
                if (ligne.NomenclatureId == null || !nomenclatures.TryGetValue(ligne.NomenclatureId.Value, out var n) || n.Quantite <= 0 || n.Composants.Count == 0)
                { sans.Add(new { CommandeId = commande.Id, commande.Numero, ligne.Designation, ligne.Quantite }); continue; }
                foreach (var composant in n.Composants)
                {
                    var cle = (commande.DepotId, composant.ArticleId);
                    var quantite = RestaurationCalculs.BesoinComposant(ligne.Quantite, n.Quantite, composant.Quantite, composant.PertePct);
                    besoins[cle] = (composant.Article!, besoins.GetValueOrDefault(cle).Quantite + quantite);
                }
            }
        var depots = commandes.Select(c => c.DepotId).Distinct().ToList();
        var articles = besoins.Keys.Select(k => k.Article).Distinct().ToList();
        var stocks = await db.Stocks.AsNoTracking().Where(s => depots.Contains(s.DepotId) && articles.Contains(s.ArticleId))
            .GroupBy(s => new { s.DepotId, s.ArticleId }).Select(g => new { g.Key.DepotId, g.Key.ArticleId, Quantite = g.Sum(x => x.Quantite) }).ToListAsync();
        return new
        {
            Commandes = commandes.Count,
            Lignes = besoins.OrderBy(x => x.Key.Depot).ThenBy(x => x.Value.Article.Designation).Select(x =>
            {
                var stock = stocks.FirstOrDefault(s => s.DepotId == x.Key.Depot && s.ArticleId == x.Key.Article)?.Quantite ?? 0;
                return new { DepotId = x.Key.Depot, ArticleId = x.Key.Article, x.Value.Article.Code, x.Value.Article.Designation, Unite = x.Value.Article.Unite?.Libelle,
                    QuantiteNecessaire = x.Value.Quantite, StockDisponible = stock, Manquant = Math.Max(0, x.Value.Quantite - stock) };
            }).ToList(), SansNomenclature = sans
        };
    }
}
