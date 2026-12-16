using System.Text.Json;
using Erp.Core.Domain;
using Erp.Core.Services;
using Erp.Restauration.Checks;
using Microsoft.EntityFrameworkCore;
using static Erp.Analytique.Checks.Assertions;

namespace Erp.Analytique.Checks;

/// <summary>Synthetic fixtures are inserted only in the harness-owned ephemeral local database.</summary>
internal sealed class Fixtures(LocalApi api)
{
    public int DepotA { get; private set; }
    public int DepotB { get; private set; }
    public int Client { get; private set; }
    public int Supplier { get; private set; }
    public int ServiceArticle { get; private set; }
    public int Material { get; private set; }
    public int Invoice { get; private set; }
    public int Credit { get; private set; }
    public int ForeignInvoice { get; private set; }
    public int UnscopedInvoice { get; private set; }
    public int DraftInvoice { get; private set; }
    public int Quote { get; private set; }
    public int Purchase { get; private set; }
    public int PurchaseCredit { get; private set; }
    public int StockPurchase { get; private set; }
    public int MixedPurchase { get; private set; }
    public int CancelledPurchase { get; private set; }
    public int ForeignPurchase { get; private set; }
    public decimal InvoiceAmount { get; private set; }
    public decimal PurchaseAmount { get; private set; }
    public int Axe { get; private set; }
    public int OtherAxe { get; private set; }
    public int Centre1 { get; private set; }
    public int Centre2 { get; private set; }
    public int Centre3 { get; private set; }
    public int ForeignCentre { get; private set; }
    public int OtherCentre { get; private set; }
    public int ChargeAccount { get; private set; }
    public int ProductAccount { get; private set; }
    public int Period { get; private set; }
    public int NextPeriod { get; private set; }
    public int Key { get; private set; }
    public HttpClient Reader { get; private set; } = null!;
    public HttpClient Restricted { get; private set; } = null!;
    public HttpClient WithoutRights { get; private set; } = null!;
    public HttpClient WithoutSources { get; private set; } = null!;
    public HttpClient ConfigScoped { get; private set; } = null!;
    public HttpClient ConfigOnly { get; private set; } = null!;
    public HttpClient Operator { get; private set; } = null!;
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);
    public static DateOnly MonthStart => new(Today.Year, Today.Month, 1);
    public static string Date(DateOnly value) => value.ToString("yyyy-MM-dd");
    static ProfilDroit Right(string module, bool write = false, bool remove = false) =>
        new() { Module = module, Lire = true, Creer = write, Modifier = write, Supprimer = remove };

    public async Task Create()
    {
        await using (var db = api.Db())
        {
            var parameters = await db.Parametres.FirstAsync();
            parameters.AnalytiqueActive = true; parameters.BtpActive = true;
            // Montants des contrôles calculés à 19 % : taux de contrôle ajouté si le pays de l'édition n'en a pas (Jordanie : 16 %)
            if (!await db.TauxTva.AnyAsync(x => x.Taux == 19))
            {
                db.TauxTva.Add(new TauxTva { Code = "QA19", Libelle = "TVA de contrôle 19 %", Taux = 19 });
                await db.SaveChangesAsync();
            }
            var vat = await db.TauxTva.Where(x => x.Taux == 19).Select(x => x.Id).FirstAsync();
            var depotA = new Depot { Code = "QA-ANA-A", Libelle = "Dépôt analytique autorisé", Actif = true };
            var depotB = new Depot { Code = "QA-ANA-B", Libelle = "Dépôt analytique confidentiel", Actif = true };
            var client = new Tier { Code = "QA-ANA-CLIENT", RaisonSociale = "Client analytique QA", EstClient = true };
            var supplier = new Tier { Code = "QA-ANA-FOUR", RaisonSociale = "Fournisseur analytique QA", EstClient = false, EstFournisseur = true };
            var service = new Article { Code = "QA-ANA-SERVICE", Designation = "Prestation analytique QA", Type = TypeArticle.Prestation, GereStock = false, TauxTvaId = vat };
            var material = new Article { Code = "QA-ANA-MATIERE", Designation = "Matière analytique QA", TauxTvaId = vat, CoutMoyen = 3.457m, PrixAchatHt = 3.457m };
            db.AddRange(depotA, depotB, client, supplier, service, material); await db.SaveChangesAsync();
            DepotA = depotA.Id; DepotB = depotB.Id; Client = client.Id; Supplier = supplier.Id; ServiceArticle = service.Id; Material = material.Id;
            db.Stocks.Add(new StockLigne { DepotId = DepotA, ArticleId = Material, Quantite = 100 });

            Document Sale(string number, TypeDocument type = TypeDocument.Facture, int? depot = null, bool unscoped = false, StatutDocument status = StatutDocument.Valide)
            {
                var document = new Document { Numero = number, Type = type, TierId = Client, Date = Today,
                    DepotId = unscoped ? null : depot ?? DepotA, Statut = status, RemiseGlobalePct = 7.5m, AppliquerTimbre = false,
                    Lignes = [new() { ArticleId = ServiceArticle, Designation = "Service A", Quantite = 3, PrixUnitaireHt = 12.345m, TauxTvaValeur = 19 },
                        new() { ArticleId = ServiceArticle, Designation = "Service B", Quantite = 2, PrixUnitaireHt = 19.876m, RemisePct = 10, TauxTvaValeur = 7 }] };
                CalculDocument.Recalculer(document, parameters); return document;
            }
            var invoice = Sale("QA-ANA-FACTURE");
            var credit = Sale("QA-ANA-AVOIR", TypeDocument.Avoir);
            var foreign = Sale("QA-ANA-FACTURE-SECRET", depot: DepotB);
            var unscoped = Sale("QA-ANA-FACTURE-SANS-DEPOT", unscoped: true);
            var draft = Sale("QA-ANA-FACTURE-BROUILLON", status: StatutDocument.Brouillon);
            var quote = Sale("QA-ANA-DEVIS", TypeDocument.Devis);
            db.Documents.AddRange(invoice, credit, foreign, unscoped, draft, quote);

            FactureAchat Buy(string number, bool isCredit = false, bool stock = false, bool mixed = false, bool cancelled = false)
            {
                var purchase = new FactureAchat { Numero = number, NumeroFournisseur = number, FournisseurId = Supplier, Date = Today,
                    EstAvoir = isCredit, Statut = cancelled ? StatutFactureAchat.Annulee : StatutFactureAchat.Validee, RemiseGlobalePct = 12.5m,
                    Lignes = [new() { ArticleId = stock ? Material : ServiceArticle, Designation = "Charge A", Quantite = 3, PrixUnitaireHt = 11.111m, TauxTvaValeur = 19 },
                        new() { ArticleId = stock || mixed ? Material : ServiceArticle, Designation = "Charge B", Quantite = 2, PrixUnitaireHt = 7.777m, RemisePct = 5, TauxTvaValeur = 7 }] };
                CalculAchat.Recalculer(purchase); return purchase;
            }
            var purchase = Buy("QA-ANA-ACHAT");
            var purchaseCredit = Buy("QA-ANA-AVOIR-ACHAT", isCredit: true);
            var stockPurchase = Buy("QA-ANA-ACHAT-STOCK", stock: true);
            var mixedPurchase = Buy("QA-ANA-ACHAT-MIXTE", mixed: true);
            var cancelledPurchase = Buy("QA-ANA-ACHAT-ANNULE", cancelled: true);
            var receipt = new Reception { Numero = "QA-ANA-RECEPTION-SECRET", FournisseurId = Supplier, DepotId = DepotB,
                Lignes = [new() { ArticleId = ServiceArticle, Quantite = 3, CoutUnitaire = 11.111m }, new() { ArticleId = ServiceArticle, Quantite = 2, CoutUnitaire = 7.777m }] };
            db.Receptions.Add(receipt); await db.SaveChangesAsync();
            var foreignPurchase = Buy("QA-ANA-ACHAT-SECRET");
            for (var i = 0; i < foreignPurchase.Lignes.Count; i++) foreignPurchase.Lignes[i].LigneReceptionId = receipt.Lignes[i].Id;
            db.FacturesAchat.AddRange(purchase, purchaseCredit, stockPurchase, mixedPurchase, cancelledPurchase, foreignPurchase);
            await db.SaveChangesAsync();
            Invoice = invoice.Id; Credit = credit.Id; InvoiceAmount = invoice.TotalHt;
            ForeignInvoice = foreign.Id; UnscopedInvoice = unscoped.Id; DraftInvoice = draft.Id; Quote = quote.Id;
            Purchase = purchase.Id; PurchaseCredit = purchaseCredit.Id; PurchaseAmount = purchase.TotalHt;
            StockPurchase = stockPurchase.Id; MixedPurchase = mixedPurchase.Id; CancelledPurchase = cancelledPurchase.Id; ForeignPurchase = foreignPurchase.Id;
        }
        Reader = await api.CreateUser("analytique-reader", DepotA, Right("analytique"));
        Restricted = await api.CreateUser("analytique-depot-a", DepotA, Right("analytique", true, true), Right(Modules.Factures), Right(Modules.FacturesFournisseurs), Right(Modules.Btp, true, true));
        WithoutRights = await api.CreateUser("analytique-no-rights", DepotA);
        WithoutSources = await api.CreateUser("analytique-no-sources", DepotA, Right("analytique", true, true));
        ConfigScoped = await api.CreateUser("analytique-scoped-config", DepotA, Right("analytique", true, true), Right("analytique-parametrage", true, true));
        ConfigOnly = await api.CreateUser("analytique-only-config", DepotA, Right("analytique-parametrage", true, true));
        Operator = await api.CreateUser("analytique-operator", DepotA, Right("analytique", true));
        await using var users = api.Db();
        (await users.Utilisateurs.SingleAsync(x => x.Login == "analytique-only-config")).TousDepots = true;
        await users.SaveChangesAsync();
    }

    public async Task Configure()
    {
        Axe = Id(await Post("/analytique/axes", new { code = "QA-ACT", libelle = "Activités QA", actif = true }));
        OtherAxe = Id(await Post("/analytique/axes", new { code = "QA-PROJ", libelle = "Projets QA", actif = true }));
        Centre1 = Id(await Post("/analytique/centres", CentrePayload("CUISINE", "Cuisine QA")));
        Centre2 = Id(await Post("/analytique/centres", CentrePayload("SALLE", "Salle QA")));
        Centre3 = Id(await Post("/analytique/centres", CentrePayload("TRAITEUR", "Traiteur QA")));
        ForeignCentre = Id(await Post("/analytique/centres", CentrePayload("CONFIDENTIEL", "Centre financier secret QA", depot: DepotB)));
        OtherCentre = Id(await Post("/analytique/centres", CentrePayload("CHANTIER", "Projet QA", axe: OtherAxe)));
        ChargeAccount = Id(await Post("/analytique/comptes", new { code = "606901", libelle = "Fournitures de contrôle QA", nature = "Charge", actif = true }));
        ProductAccount = Id(await Post("/analytique/comptes", new { code = "705901", libelle = "Prestations de contrôle QA", nature = "Produit", actif = true }));
        Period = Id(await Post("/analytique/periodes", PeriodPayload("QA-MOIS", MonthStart, MonthStart.AddMonths(1).AddDays(-1))));
        NextPeriod = Id(await Post("/analytique/periodes", PeriodPayload("QA-SUIVANT", MonthStart.AddMonths(1), MonthStart.AddMonths(2).AddDays(-1))));
        Key = Id(await Post("/analytique/cles", new { axeId = Axe, depotId = DepotA, code = "QA-REPARTITION", libelle = "Clé des surfaces QA", actif = true,
            repartition = new[] { new { centreId = Centre1, pourcentage = 33.333m }, new { centreId = Centre2, pourcentage = 33.333m }, new { centreId = Centre3, pourcentage = 33.334m } } }));
    }

    public object CentrePayload(string code, string name, int? depot = null, int? axe = null, int version = 0, bool active = true, int? chantier = null) =>
        new { code, libelle = name, depotId = depot ?? DepotA, axeId = axe ?? Axe, chantierId = chantier, actif = active, version };
    public static object PeriodPayload(string code, DateOnly start, DateOnly end, int version = 0) =>
        new { code, libelle = code, debut = Date(start), fin = Date(end), version };
    public object PiecePayload(decimal amount = 100.001m, int? centre = null, int? axe = null, int? depot = null, int? account = null,
        int? period = null, DateOnly? date = null, int version = 0, string? reference = "QA-JUSTIFICATIF", int? key = null, object? allocation = null, string name = "Pièce analytique QA") =>
        new { date = Date(date ?? Today), periodeId = period ?? Period, axeId = axe ?? Axe, depotId = depot ?? DepotA,
            compteId = account ?? ChargeAccount, libelle = name, montant = amount, reference, notes = "Justification analytique QA", cleId = key,
            repartition = allocation ?? new[] { new { centreId = centre ?? Centre1, pourcentage = 100m } }, version };
    public object ImportPayload(string type, int source, int? centre = null, int? axe = null, int? depot = null, int? account = null, int? period = null) =>
        new { typeSource = type, sourceId = source, axeId = axe ?? Axe, depotId = depot ?? DepotA, compteId = account ?? (type == "FactureVente" ? ProductAccount : ChargeAccount),
            periodeId = period ?? Period, notes = "Import exact QA", repartition = new[] { new { centreId = centre ?? Centre1, pourcentage = 100m } } };
    public object BudgetPayload(decimal amount = 120.001m, string nature = "Charge", int? centre = null, int? period = null, int version = 0) =>
        new { periodeId = period ?? Period, centreId = centre ?? Centre1, nature, montant = amount, version };
    public Task<JsonElement> Detail(int id, HttpClient? client = null) => Get($"/analytique/pieces/{id}", client);
    public async Task<JsonElement> NewPiece(object? payload = null, HttpClient? client = null) => await Detail(Id(await Post("/analytique/pieces", payload ?? PiecePayload(), client)), client);
    public async Task<JsonElement> Import(string type, int source, int? centre = null, int? axe = null, int? depot = null, int? account = null, int? period = null, HttpClient? client = null) =>
        await Detail(Id(await Post("/analytique/importer", ImportPayload(type, source, centre, axe, depot, account, period), client)), client);
    public async Task<JsonElement> Validate(JsonElement piece, HttpClient? client = null)
    {
        await Post($"/analytique/pieces/{Id(piece)}/valider", new { version = Version(piece) }, client);
        return await Detail(Id(piece), client);
    }
    public async Task<JsonElement> Reverse(JsonElement piece, int? period = null, DateOnly? date = null, HttpClient? client = null)
    {
        var saved = await Post($"/analytique/pieces/{Id(piece)}/extourner", new { version = Version(piece), periodeId = period ?? Period,
            date = Date(date ?? Today), motif = "Correction documentée QA" }, client);
        return await Detail(Id(saved), client);
    }
    public Task<JsonElement> Report(int? axe = null, int? period = null, int? depot = null, HttpClient? client = null) =>
        Get($"/analytique/rapport?axeId={axe ?? Axe}&periodeId={period ?? Period}" + (depot.HasValue ? $"&depotId={depot}" : ""), client);
    public async Task<JsonElement> Get(string path, HttpClient? client = null) => (await ApiResponse.Send(client ?? api.Admin, HttpMethod.Get, path)).RequireSuccess();
    public async Task<JsonElement> Post(string path, object body, HttpClient? client = null) => (await ApiResponse.Send(client ?? api.Admin, HttpMethod.Post, path, body)).RequireSuccess();
    public async Task<JsonElement> Put(string path, object body, HttpClient? client = null) => (await ApiResponse.Send(client ?? api.Admin, HttpMethod.Put, path, body)).RequireSuccess();

    public async Task<Document> AdditionalSale(DateOnly? date = null, int? depot = null, decimal amount = 123.456m)
    {
        await using var db = api.Db();
        var document = new Document { Numero = "QA-ANA-" + Guid.NewGuid().ToString("N"), Type = TypeDocument.Facture, TierId = Client,
            DepotId = depot ?? DepotA, Date = date ?? Today, Statut = StatutDocument.Valide, TotalHt = amount, TotalTtc = amount,
            Lignes = [new() { ArticleId = ServiceArticle, Designation = "Source isolée QA", Quantite = 1, PrixUnitaireHt = amount, MontantHt = amount, MontantTtc = amount }] };
        db.Documents.Add(document); await db.SaveChangesAsync(); return document;
    }

    public async Task<FactureAchat> AdditionalPurchase(decimal amount = 23.456m)
    {
        await using var db = api.Db();
        var purchase = new FactureAchat { Numero = "QA-ANA-" + Guid.NewGuid().ToString("N"), NumeroFournisseur = "QA-ANA-" + Guid.NewGuid().ToString("N"),
            FournisseurId = Supplier, Date = Today, Statut = StatutFactureAchat.Validee, TotalHt = amount, TotalTtc = amount,
            Lignes = [new() { ArticleId = ServiceArticle, Designation = "Charge isolée QA", Quantite = 1, PrixUnitaireHt = amount, MontantHt = amount }] };
        db.FacturesAchat.Add(purchase); await db.SaveChangesAsync(); return purchase;
    }

    public async Task<(int Project, JsonElement Consumption)> NewConsumption()
    {
        var project = await Post("/btp/chantiers", new { libelle = "Chantier analytique QA", clientId = Client, depotId = DepotA,
            dateDebut = Date(Today.AddDays(-7)), dateFinPrevue = Date(Today.AddDays(7)), montantMarcheHt = 1000 });
        var id = Id(project);
        project = await Post($"/btp/chantiers/{id}/etat", new { version = Version(project), statut = "Planifie" });
        await Post($"/btp/chantiers/{id}/etat", new { version = Version(project), statut = "EnCours" });
        var consumption = await Post($"/btp/chantiers/{id}/consommations", new { date = Date(Today), notes = "Consommation analytique QA",
            lignes = new[] { new { articleId = Material, quantite = 1.234m } } });
        consumption = await Post($"/btp/chantiers/{id}/consommations/{Id(consumption)}/valider", new { version = Version(consumption) });
        var dossier = await Get($"/btp/chantiers/{id}");
        return (id, dossier.GetProperty("consommations").EnumerateArray().Single(x => Id(x) == Id(consumption)));
    }
}
