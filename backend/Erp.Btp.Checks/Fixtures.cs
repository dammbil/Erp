using System.Text.Json;
using Erp.Core.Domain;
using Erp.Restauration.Checks;
using Microsoft.EntityFrameworkCore;

namespace Erp.Btp.Checks;

internal sealed record LedgerState(decimal Stock, decimal RareStock, int Movements, int NextConsumptionNumber);

/// <summary>Only this harness's newly initialized local database receives these synthetic fixtures.</summary>
internal sealed class Fixtures(LocalApi api)
{
    public int DepotA { get; private set; }
    public int DepotB { get; private set; }
    public int ClientA { get; private set; }
    public int ClientB { get; private set; }
    public int Supplier { get; private set; }
    public int Material { get; private set; }
    public int RareMaterial { get; private set; }
    public int TrackedMaterial { get; private set; }
    public int SerialMaterial { get; private set; }
    public int ServiceArticle { get; private set; }
    public int Lot { get; private set; }
    public int Quote { get; private set; }
    public int Invoice { get; private set; }
    public int ForeignClientQuote { get; private set; }
    public int ForeignDepotInvoice { get; private set; }
    public int Purchase { get; private set; }
    public int ForeignPurchase { get; private set; }
    public int MixedPurchase { get; private set; }
    public HttpClient Reader { get; private set; } = null!;
    public HttpClient Restricted { get; private set; } = null!;
    public HttpClient Terrain { get; private set; } = null!;
    public HttpClient WithoutRights { get; private set; } = null!;
    public HttpClient WithoutDocuments { get; private set; } = null!;
    public HttpClient StockOnly { get; private set; } = null!;
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);
    public static string Date(DateOnly value) => value.ToString("yyyy-MM-dd");

    static ProfilDroit Right(string module, bool write = false) => new() { Module = module, Lire = true, Creer = write, Modifier = write, Supprimer = write };

    public async Task Create()
    {
        await using (var db = api.Db())
        {
            (await db.Parametres.FirstAsync()).BtpActive = true;
            // Montants des contrôles calculés à 19 % : taux de contrôle ajouté si le pays de l'édition n'en a pas (Jordanie : 16 %)
            if (!await db.TauxTva.AnyAsync(x => x.Taux == 19))
            {
                db.TauxTva.Add(new TauxTva { Code = "QA19", Libelle = "TVA de contrôle 19 %", Taux = 19 });
                await db.SaveChangesAsync();
            }
            var vat = await db.TauxTva.Where(x => x.Taux == 19).Select(x => x.Id).FirstAsync();
            var a = new Depot { Code = "QA-BTP-A", Libelle = "Dépôt BTP autorisé", Actif = true };
            var b = new Depot { Code = "QA-BTP-B", Libelle = "Dépôt BTP hors périmètre", Actif = true };
            var clientA = new Tier { Code = "QA-BTP-CLIENT", RaisonSociale = "Client chantier QA", EstClient = true };
            var clientB = new Tier { Code = "QA-BTP-AUTRE", RaisonSociale = "Autre client QA", EstClient = true };
            var supplier = new Tier { Code = "QA-BTP-FOUR", RaisonSociale = "Fournisseur chantier QA", EstClient = false, EstFournisseur = true };
            var material = new Article { Code = "QA-BTP-CIMENT", Designation = "Ciment QA", TauxTvaId = vat, CoutMoyen = 2.345m, PrixAchatHt = 2.345m, PrixVenteHt = 4.690m };
            var rare = new Article { Code = "QA-BTP-RARE", Designation = "Matériau stock limité QA", TauxTvaId = vat, CoutMoyen = 4, PrixAchatHt = 4 };
            var tracked = new Article { Code = "QA-BTP-LOT", Designation = "Matériau suivi par lot QA", TauxTvaId = vat, CoutMoyen = 3.125m, PrixAchatHt = 3.125m, Suivi = TypeSuivi.Lot };
            var serial = new Article { Code = "QA-BTP-SERIE", Designation = "Équipement suivi par série QA", TauxTvaId = vat, CoutMoyen = 6.111m, Suivi = TypeSuivi.Serie, Valorisation = ModeValorisation.PrixLot };
            var service = new Article { Code = "QA-BTP-SERVICE", Designation = "Prestation QA sans stock", TauxTvaId = vat, Type = TypeArticle.Prestation, GereStock = false };
            db.AddRange(a, b, clientA, clientB, supplier, material, rare, tracked, serial, service);
            await db.SaveChangesAsync();
            DepotA = a.Id; DepotB = b.Id; ClientA = clientA.Id; ClientB = clientB.Id; Supplier = supplier.Id;
            Material = material.Id; RareMaterial = rare.Id; TrackedMaterial = tracked.Id; SerialMaterial = serial.Id; ServiceArticle = service.Id;
            var lot = new Lot { ArticleId = tracked.Id, Numero = "QA-BTP-LOT-01", CoutUnitaire = 3.125m, DateExpiration = Today.AddDays(90) };
            db.Lots.Add(lot); await db.SaveChangesAsync(); Lot = lot.Id;
            db.Stocks.AddRange(
                new StockLigne { ArticleId = Material, DepotId = DepotA, Quantite = 100 },
                new StockLigne { ArticleId = Material, DepotId = DepotB, Quantite = 50 },
                new StockLigne { ArticleId = RareMaterial, DepotId = DepotA, Quantite = .2m },
                new StockLigne { ArticleId = TrackedMaterial, DepotId = DepotA, LotId = Lot, Quantite = 10 },
                new StockLigne { ArticleId = SerialMaterial, DepotId = DepotA, Quantite = 2 });
            db.NumerosSerie.AddRange(new NumeroSerie { ArticleId = SerialMaterial, Numero = "QA-BTP-SN-1", DepotId = DepotA, CoutUnitaire = 5.555m },
                new NumeroSerie { ArticleId = SerialMaterial, Numero = "QA-BTP-SN-2", DepotId = DepotA, CoutUnitaire = 6.666m });
            Document Doc(string number, TypeDocument type, int client, int depot, decimal ht) => new() {
                Numero = number, Type = type, TierId = client, DepotId = depot, Date = Today,
                Statut = StatutDocument.Valide, TotalHt = ht, TotalTva = ht * .19m, TotalTtc = ht * 1.19m
            };
            var quote = Doc("QA-BTP-DEVIS", TypeDocument.Devis, ClientA, DepotA, 1000);
            var invoice = Doc("QA-BTP-FACTURE", TypeDocument.Facture, ClientA, DepotA, 200);
            var foreignQuote = Doc("QA-BTP-DEVIS-AUTRE", TypeDocument.Devis, ClientB, DepotA, 700);
            var foreignInvoice = Doc("QA-BTP-FACTURE-AUTRE", TypeDocument.Facture, ClientA, DepotB, 900);
            db.Documents.AddRange(quote, invoice, foreignQuote, foreignInvoice);
            var receiptA = new Reception { Numero = "QA-BTP-REC-A", FournisseurId = Supplier, DepotId = DepotA,
                Lignes = [new() { ArticleId = Material, Quantite = 10, CoutUnitaire = 2.345m }], TotalHt = 23.45m };
            var receiptB = new Reception { Numero = "QA-BTP-REC-B", FournisseurId = Supplier, DepotId = DepotB,
                Lignes = [new() { ArticleId = Material, Quantite = 10, CoutUnitaire = 2.345m }], TotalHt = 23.45m };
            db.Receptions.AddRange(receiptA, receiptB); await db.SaveChangesAsync();
            Quote = quote.Id; Invoice = invoice.Id; ForeignClientQuote = foreignQuote.Id; ForeignDepotInvoice = foreignInvoice.Id;
            FactureAchat PurchaseDoc(string number, params LigneReception[] receipts) => new() {
                Numero = number, NumeroFournisseur = number, FournisseurId = Supplier, Statut = StatutFactureAchat.Validee, TotalHt = 23.45m * receipts.Length,
                TotalTva = 4.455m * receipts.Length, TotalTtc = 27.905m * receipts.Length,
                Lignes = receipts.Select(line => new LigneFactureAchat { ArticleId = Material, LigneReceptionId = line.Id,
                    Designation = "Ciment QA", Quantite = 10, PrixUnitaireHt = 2.345m, CoutReception = 2.345m, MontantHt = 23.45m, MontantTva = 4.455m }).ToList()
            };
            var purchase = PurchaseDoc("QA-BTP-ACHAT", receiptA.Lignes[0]);
            var foreignPurchase = PurchaseDoc("QA-BTP-ACHAT-AUTRE", receiptB.Lignes[0]);
            var mixedPurchase = PurchaseDoc("QA-BTP-ACHAT-MIXTE", receiptA.Lignes[0], receiptB.Lignes[0]);
            db.FacturesAchat.AddRange(purchase, foreignPurchase, mixedPurchase); await db.SaveChangesAsync();
            Purchase = purchase.Id; ForeignPurchase = foreignPurchase.Id; MixedPurchase = mixedPurchase.Id;
        }
        Reader = await api.CreateUser("btp-reader", DepotA, Right(Modules.Btp), Right(Modules.BtpTerrain));
        Restricted = await api.CreateUser("btp-depot-a", DepotA, Right(Modules.Btp, true), Right(Modules.BtpTerrain, true), Right(Modules.Devis), Right(Modules.Factures), Right(Modules.FacturesFournisseurs), Right(Modules.Stock));
        Terrain = await api.CreateUser("btp-terrain", DepotA, Right(Modules.BtpTerrain, true));
        WithoutRights = await api.CreateUser("btp-no-rights", DepotA);
        WithoutDocuments = await api.CreateUser("btp-no-documents", DepotA, Right(Modules.Btp, true));
        StockOnly = await api.CreateUser("btp-stock-only", DepotA, Right(Modules.Stock));
    }

    public object ProjectPayload(string name = "Chantier QA", int? depot = null, int? client = null, int version = 0,
        decimal contract = 1000, DateOnly? start = null, DateOnly? end = null) => new {
        libelle = name, clientId = client ?? ClientA, depotId = depot ?? DepotA,
        responsable = "Responsable QA", adresse = "Zone chantier QA", dateDebut = Date(start ?? Today.AddDays(-7)),
        dateFinPrevue = Date(end ?? Today.AddDays(30)), montantMarcheHt = contract, notes = "Note financière privée QA", version
    };
    public Task<JsonElement> NewProject(string name = "Chantier QA", int? depot = null) => Post("/btp/chantiers", ProjectPayload(name, depot));
    public async Task<JsonElement> RunningProject(string name = "Chantier QA", int? depot = null)
    {
        var project = await NewProject(name, depot); var id = Assertions.Id(project);
        project = await Post($"/btp/chantiers/{id}/etat", new { version = Assertions.Version(project), statut = "Planifie" });
        await Post($"/btp/chantiers/{id}/etat", new { version = Assertions.Version(project), statut = "EnCours" });
        return await Detail(id);
    }
    public static object LotPayload(string code = "GO", decimal budget = 100, decimal progress = 0, int version = 0) =>
        new { code, libelle = "Lot gros œuvre QA", budgetHt = budget, avancementPct = progress, notes = "Note budget privée QA", version };
    public static object TaskPayload(int? lot = null, int version = 0, string status = "AFaire", decimal progress = 0, DateOnly? start = null, DateOnly? end = null) =>
        new { libelle = "Fondations QA", lotId = lot, dateDebut = Date(start ?? Today), dateFin = Date(end ?? Today.AddDays(5)),
            statut = status, avancementPct = progress, responsable = "Chef QA", notes = "Note gestion privée QA", version };
    public object ExpensePayload(decimal amount = 33.333m, int? lot = null, int version = 0, DateOnly? date = null) =>
        new { date = Date(date ?? Today), categorie = "MainOeuvre", libelle = "Main d’œuvre QA", montantHt = amount,
            lotId = lot, fournisseurId = Supplier, reference = "QA", notes = "Dépense QA", version };
    public object ConsumptionPayload(decimal quantity = 2, int version = 0, int? lot = null, DateOnly? date = null) =>
        new { date = Date(date ?? Today), lotId = lot, notes = "Matériaux QA", version, lignes = new[] { new { articleId = Material, quantite = quantity } } };
    public static object JournalPayload(int? lot = null, int version = 0, DateOnly? date = null, decimal hours = 16) =>
        new { date = Date(date ?? Today), lotId = lot, travaux = "Coulage des fondations QA", effectif = 2, heures = hours, meteo = "Clair", incidents = "Aucun", version };
    public Task<JsonElement> Detail(int id, HttpClient? client = null) => Get($"/btp/chantiers/{id}", client);
    public async Task<JsonElement> Get(string path, HttpClient? client = null) => (await ApiResponse.Send(client ?? api.Admin, HttpMethod.Get, path)).RequireSuccess();
    public async Task<JsonElement> Post(string path, object body, HttpClient? client = null) => (await ApiResponse.Send(client ?? api.Admin, HttpMethod.Post, path, body)).RequireSuccess();
    public async Task<JsonElement> Put(string path, object body, HttpClient? client = null) => (await ApiResponse.Send(client ?? api.Admin, HttpMethod.Put, path, body)).RequireSuccess();
    public async Task<LedgerState> Ledger()
    {
        await using var db = api.Db();
        return new(await db.Stocks.Where(s => s.ArticleId == Material && s.DepotId == DepotA).SumAsync(s => s.Quantite),
            await db.Stocks.Where(s => s.ArticleId == RareMaterial && s.DepotId == DepotA).SumAsync(s => s.Quantite),
            await db.Mouvements.CountAsync(), await db.Sequences.Where(s => s.Code == "CSC").Select(s => s.ProchainNumero).SingleAsync());
    }
}
