using System.Text.Json;
using Erp.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Erp.Restauration.Checks;

public sealed record LedgerState(decimal Stock, int Tickets, int Payments, int Movements, int CashMovements, int NextTicketNumber);

public sealed class Fixtures(LocalApi api)
{
    public LocalApi Api => api;
    public int DepotA { get; private set; }
    public int DepotB { get; private set; }
    public int Dish { get; private set; }
    public int Ingredient { get; private set; }
    public int Recipe { get; private set; }
    public int Vat19 { get; private set; }
    public int Vat0 { get; private set; }
    public int CashMode { get; private set; }
    public int TableA { get; private set; }
    public int TableB { get; private set; }
    public int CardA { get; private set; }
    public int CardB { get; private set; }
    public int Session { get; private set; }
    public HttpClient Reader { get; private set; } = null!;
    public HttpClient Restricted { get; private set; } = null!;
    public HttpClient Kitchen { get; private set; } = null!;
    public HttpClient WithoutRights { get; private set; } = null!;
    public HttpClient WithoutSession { get; private set; } = null!;
    public HttpClient WithoutPos { get; private set; } = null!;

    public static ProfilDroit Right(string module, bool read = true, bool create = false, bool modify = false, bool delete = false) =>
        new() { Module = module, Lire = read, Creer = create, Modifier = modify, Supprimer = delete };

    public async Task Create()
    {
        await using (var db = api.Db())
        {
            var parameters = await db.Parametres.FirstAsync();
            parameters.RestaurationActive = true; parameters.PosActive = true; parameters.FabricationActive = true;
            parameters.PosRemise = true;
            // Montants des contrôles hors timbre ; le timbre a son propre contrôle (IntegrationChecks)
            parameters.PosTimbreActif = false;
            // Montants des contrôles calculés à 19 % : taux de contrôle ajouté si le pays de l'édition n'en a pas (Jordanie : 16 %)
            if (!await db.TauxTva.AnyAsync(x => x.Taux == 19))
            {
                db.TauxTva.Add(new TauxTva { Code = "QA19", Libelle = "TVA de contrôle 19 %", Taux = 19 });
                await db.SaveChangesAsync();
            }
            Vat19 = await db.TauxTva.Where(x => x.Taux == 19).Select(x => x.Id).FirstAsync();
            Vat0 = await db.TauxTva.Where(x => x.Taux == 0).Select(x => x.Id).FirstAsync();
            CashMode = await db.ModesPaiement.Where(x => x.Actif && x.Especes).Select(x => x.Id).FirstAsync();
            var a = new Depot { Code = "QA-REST-A", Libelle = "Test salle A", Actif = true };
            var b = new Depot { Code = "QA-REST-B", Libelle = "Test salle B", Actif = true };
            var dish = new Article { Code = "QA-REST-PLAT", Designation = "Plat QA figé", TauxTvaId = Vat19, PrixVenteHt = 10, CoutMoyen = 2, PrixAchatHt = 2 };
            var ingredient = new Article { Code = "QA-REST-ING", Designation = "Ingrédient QA", TauxTvaId = Vat0, PrixVenteHt = 1, CoutMoyen = 1 };
            db.AddRange(a, b, dish, ingredient); await db.SaveChangesAsync();
            DepotA = a.Id; DepotB = b.Id; Dish = dish.Id; Ingredient = ingredient.Id;
            db.Stocks.AddRange(new StockLigne { ArticleId = Dish, DepotId = DepotA, Quantite = 100 },
                new StockLigne { ArticleId = Dish, DepotId = DepotB, Quantite = 100 },
                new StockLigne { ArticleId = Ingredient, DepotId = DepotA, Quantite = 0.4m });
            var recipe = new Nomenclature { Code = "QA-REST-RECETTE", Libelle = "Recette pour dix portions", ArticleId = Dish, Quantite = 10,
                Composants = [new() { ArticleId = Ingredient, Quantite = 0.5m, PertePct = 10, Ordre = 1 }] };
            db.Nomenclatures.Add(recipe); await db.SaveChangesAsync(); Recipe = recipe.Id;
        }
        TableA = (await Post("/restauration/tables", new { code = "A01", libelle = "Table A01", salle = "Salle A", places = 6, depotId = DepotA })).GetProperty("id").GetInt32();
        TableB = (await Post("/restauration/tables", new { code = "B01", libelle = "Table B01", salle = "Salle B", places = 6, depotId = DepotB })).GetProperty("id").GetInt32();
        CardA = (await Post("/restauration/carte", CardPayload(DepotA))).GetProperty("id").GetInt32();
        CardB = (await Post("/restauration/carte", CardPayload(DepotB))).GetProperty("id").GetInt32();
        Session = (await Post("/pos/session/ouvrir", new { fondInitial = 0, caisseFondId = (int?)null })).GetProperty("id").GetInt32();
        Reader = await api.CreateUser("restauration-reader", DepotA, Right(Modules.Restauration));
        Restricted = await api.CreateUser("restauration-depot-a", DepotA, Right(Modules.Restauration, create: true, modify: true, delete: true), Right(Modules.Pos, create: true));
        Kitchen = await api.CreateUser("restauration-kitchen", DepotA, Right(Modules.Cuisine, modify: true));
        WithoutRights = await api.CreateUser("restauration-no-rights", DepotA);
        WithoutSession = await api.CreateUser("restauration-no-session", DepotA, Right(Modules.Restauration, create: true, modify: true), Right(Modules.Pos, create: true));
        WithoutPos = await api.CreateUser("restauration-no-pos", DepotA, Right(Modules.Restauration, create: true, modify: true));
    }

    public object CardPayload(int depot, int version = 0, decimal price = 11.900m) => new { articleId = Dish, depotId = depot, categorie = "Plats", poste = "Cuisine", allergenes = "Lait",
        disponible = true, actif = true, nomenclatureId = Recipe, prixTtc = price, version };

    public object OrderPayload(decimal quantity = 2, string mode = "Emporter", int? table = null, int? depot = null, int version = 0, int lineId = 0) => new {
        mode, depotId = depot ?? DepotA, tableId = table, clientNom = "Client de test", couverts = 2, version,
        dateEvenement = mode == "Traiteur" ? DateTime.SpecifyKind(DateTime.Today.AddDays(7).AddHours(12), DateTimeKind.Unspecified) : (DateTime?)null,
        lieuEvenement = mode == "Traiteur" ? "Salle de test" : null, contact = "Contact de test",
        lignes = new[] { new { carteId = (depot ?? DepotA) == DepotA ? CardA : CardB, quantite = quantity, id = lineId, notes = "Sans sel" } } };

    public object Payment(int version, decimal amount) => new { version, paiements = new[] { new { modePaiementId = CashMode, montant = amount, reference = "QA" } } };
    public Task<JsonElement> NewOrder(decimal quantity = 2, string mode = "Emporter", int? table = null, int? depot = null) => Post("/restauration/commandes", OrderPayload(quantity, mode, table, depot));
    public async Task<JsonElement> Ready(JsonElement order)
    {
        var id = order.GetProperty("id").GetInt32();
        order = await Post($"/restauration/commandes/{id}/envoyer", new { version = order.GetProperty("version").GetInt32() });
        order = await Post($"/restauration/cuisine/{id}/etat", new { version = order.GetProperty("version").GetInt32(), statut = "EnPreparation" });
        await Post($"/restauration/cuisine/{id}/etat", new { version = order.GetProperty("version").GetInt32(), statut = "Prete" });
        return await Get($"/restauration/commandes/{id}");
    }
    public async Task<JsonElement> Get(string path, HttpClient? client = null) => (await ApiResponse.Send(client ?? api.Admin, HttpMethod.Get, path)).RequireSuccess();
    public async Task<JsonElement> Post(string path, object body, HttpClient? client = null) => (await ApiResponse.Send(client ?? api.Admin, HttpMethod.Post, path, body)).RequireSuccess();
    public async Task<JsonElement> Put(string path, object body, HttpClient? client = null) => (await ApiResponse.Send(client ?? api.Admin, HttpMethod.Put, path, body)).RequireSuccess();
    public async Task<LedgerState> Ledger()
    {
        await using var db = api.Db();
        return new(await db.Stocks.Where(s => s.ArticleId == Dish && s.DepotId == DepotA).SumAsync(s => s.Quantite),
            await db.TicketsPos.CountAsync(), await db.PaiementsTicket.CountAsync(), await db.Mouvements.CountAsync(),
            await db.MouvementsCaisse.CountAsync(), await db.Sequences.Where(s => s.Code == "TCK").Select(s => s.ProchainNumero).SingleAsync());
    }
}
