using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

/// <summary>Paramètres d'une reprise : l'adresse et la clé ne sont pas enregistrées.</summary>
public record ReprisDolibarr(string Url, string Cle, bool Tiers, bool Articles, bool Factures, bool Paiements, bool StockInitial,
    int? DepotId, DateOnly? FacturesDepuis, bool MettreAJour);

/// <summary>Avancement de la reprise en cours (une seule à la fois), consulté par l'écran.</summary>
public class EtatReprise
{
    public bool EnCours { get; set; }
    public string Etape { get; set; } = "";
    public DateTime? Debut { get; set; }
    public DateTime? Fin { get; set; }
    public ConcurrentDictionary<string, int> Compteurs { get; } = new();
    public ConcurrentQueue<string> Journal { get; } = new();
    public string? Erreur { get; set; }

    public void Log(string m) { Journal.Enqueue($"{DateTime.Now:HH:mm:ss} {m}"); while (Journal.Count > 2000) Journal.TryDequeue(out _); }
    public void Compter(string c, int n = 1) => Compteurs.AddOrUpdate(c, n, (_, v) => v + n);
}

public class RepriseDolibarr(IServiceScopeFactory scopes, EtatReprise etat, ILogger<RepriseDolibarr> log)
{
    public async Task<object> Tester(string url, string cle)
    {
        using var scope = scopes.CreateScope();
        var api = scope.ServiceProvider.GetRequiredService<DolibarrClient>();
        api.Configurer(url, cle);
        var st = await api.Get("status");
        var version = st?.TryGetProperty("success", out var s) == true ? s.Str("dolibarr_version") : null;
        async Task<string> Echantillon(string c) => (await api.Get($"{c}?limit=1")) is { ValueKind: JsonValueKind.Array } ? "lecture OK" : "aucune donnée ou droit manquant";
        return new
        {
            version,
            tiers = await Echantillon("thirdparties"),
            produits = await Echantillon("products"),
            factures = await Echantillon("invoices"),
        };
    }

    public void Lancer(ReprisDolibarr p, string? utilisateur)
    {
        lock (etat)
        {
            if (etat.EnCours) throw new ErreurMetier("Une reprise est déjà en cours.");
            etat.EnCours = true; etat.Erreur = null; etat.Debut = DateTime.Now; etat.Fin = null; etat.Etape = "Démarrage";
            etat.Compteurs.Clear(); while (etat.Journal.TryDequeue(out _)) { }
        }
        _ = Task.Run(async () =>
        {
            try { await Executer(p, utilisateur); etat.Etape = "Terminé"; etat.Log("Reprise terminée."); }
            catch (Exception ex)
            {
                etat.Erreur = ex is ErreurMetier ? ex.Message : $"{ex.GetType().Name} : {ex.Message}";
                etat.Log("ERREUR : " + etat.Erreur);
                log.LogError(ex, "Reprise Dolibarr");
            }
            finally { etat.EnCours = false; etat.Fin = DateTime.Now; }
        });
    }

    async Task Executer(ReprisDolibarr p, string? utilisateur)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<ErpDbContext>();
        var api = sp.GetRequiredService<DolibarrClient>();
        api.Configurer(p.Url, p.Cle);

        // ------------------------------------------------ Tiers (toujours lus : nécessaires pour rattacher les factures)
        etat.Etape = "Lecture des tiers";
        var tiersDol = new List<JsonElement>();
        await foreach (var e in api.Liste("thirdparties", 500)) tiersDol.Add(e);
        etat.Log($"{tiersDol.Count} tiers dans Dolibarr.");
        var tiersIds = new Dictionary<string, int>();            // id Dolibarr → id ERP
        var parCode = await db.Tiers.ToDictionaryAsync(t => t.Code, t => t.Id);
        var parMf = await db.Tiers.Where(t => t.MatriculeFiscal != null).GroupBy(t => t.MatriculeFiscal!).Select(g => new { g.Key, Id = g.Min(t => t.Id) })
            .ToDictionaryAsync(x => x.Key, x => x.Id);
        var banques = await db.Banques.AsNoTracking().ToDictionaryAsync(b => b.Code, b => b.Id);
        if (p.Tiers) etat.Etape = "Import des tiers";
        foreach (var e in tiersDol)
        {
            var idDol = e.Str("id")!;
            var t = DolibarrMapping.Tiers(e);
            var existant = parCode.GetValueOrDefault(t.Code) is var c and > 0 ? c
                : t.MatriculeFiscal != null && parMf.TryGetValue(t.MatriculeFiscal, out var m) ? m : 0;
            if (existant > 0)
            {
                tiersIds[idDol] = existant;
                if (p.Tiers && p.MettreAJour)
                {
                    var x = await db.Tiers.FindAsync(existant);
                    if (x != null)
                    {
                        x.EstClient |= t.EstClient; x.EstFournisseur |= t.EstFournisseur; x.EstProspect = (x.EstProspect || t.EstProspect) && !x.EstClient;
                        x.RaisonSociale = t.RaisonSociale; x.NomCommercial ??= t.NomCommercial; x.Adresse = t.Adresse ?? x.Adresse; x.CodePostal = t.CodePostal ?? x.CodePostal;
                        x.Ville = t.Ville ?? x.Ville; x.Telephone = t.Telephone ?? x.Telephone; x.Mobile = t.Mobile ?? x.Mobile; x.Email = t.Email ?? x.Email;
                        etat.Compter("Tiers mis à jour");
                    }
                }
                else if (p.Tiers) etat.Compter("Tiers déjà présents");
                continue;
            }
            if (!p.Tiers) continue;
            if (parCode.ContainsKey(t.Code)) t.Code = $"{t.Code}-D{idDol}";
            if (p.Tiers)
            {
                // RIB du tiers
                try
                {
                    if (await api.Get($"thirdparties/{idDol}/bankaccounts") is { ValueKind: JsonValueKind.Array } comptes)
                        foreach (var cb in comptes.EnumerateArray())
                        {
                            var rib = DolibarrMapping.Rib(cb);
                            if (rib == null) continue;
                            t.Comptes.Add(new CompteBancaire
                            {
                                Rib = rib, Iban = Validateurs.IbanDepuisRib(rib), Titulaire = cb.Str("proprio") ?? t.RaisonSociale, Agence = cb.Str("domiciliation"),
                                BanqueId = banques.GetValueOrDefault(rib[..2]) is var b and > 0 ? b : null, Principal = t.Comptes.Count == 0
                            });
                        }
                }
                catch (ErreurMetier ex) { etat.Log($"RIB de {t.Code} non lus : {ex.Message}"); }
            }
            db.Tiers.Add(t);
            await db.SaveChangesAsync();
            tiersIds[idDol] = t.Id; parCode[t.Code] = t.Id;
            if (t.MatriculeFiscal != null) parMf.TryAdd(t.MatriculeFiscal, t.Id);
            etat.Compter("Tiers créés");
        }
        if (p.Tiers)
        {
            etat.Etape = "Import des contacts";
            var dejaContacts = (await db.Contacts.AsNoTracking().Select(c => new { c.TierId, c.Nom }).ToListAsync()).Select(c => $"{c.TierId}|{c.Nom}").ToHashSet();
            try
            {
                await foreach (var e in api.Liste("contacts", 500))
                {
                    if (e.Str("socid") is not { } soc || !tiersIds.TryGetValue(soc, out var tid)) continue;
                    var c = DolibarrMapping.Contact(e);
                    if (!dejaContacts.Add($"{tid}|{c.Nom}")) continue;
                    c.TierId = tid;
                    db.Contacts.Add(c);
                    etat.Compter("Contacts créés");
                }
                await db.SaveChangesAsync();
            }
            catch (ErreurMetier ex) { etat.Log($"Contacts non importés : {ex.Message}"); }
            db.ChangeTracker.Clear();
        }

        // ------------------------------------------------ Articles
        etat.Etape = "Lecture des produits et services";
        var produitsDol = new List<JsonElement>();
        await foreach (var e in api.Liste("products", 500)) produitsDol.Add(e);
        etat.Log($"{produitsDol.Count} produits / services dans Dolibarr.");
        var tauxTva = await db.TauxTva.ToListAsync();
        int? Tva(decimal taux)
        {
            var t = tauxTva.FirstOrDefault(x => x.Taux == taux);
            if (t != null) return t.Id;
            t = new TauxTva { Code = $"TVA{taux:0.##}".Replace(",", "."), Libelle = $"TVA {taux:0.##} %", Taux = taux };
            db.TauxTva.Add(t); db.SaveChanges(); tauxTva.Add(t);
            etat.Log($"Taux de TVA {taux:0.##} % créé.");
            return t.Id;
        }
        var articles = await db.Articles.AsNoTracking().Select(a => new { a.Id, a.Code }).ToDictionaryAsync(a => a.Code, a => a.Id);
        var produitsIds = new Dictionary<string, (int Id, string Code)>();
        var stocks = new List<(int ArticleId, decimal Qte, decimal Cout, TypeSuivi Suivi, string Code)>();
        if (p.Articles) etat.Etape = "Import des articles";
        foreach (var e in produitsDol)
        {
            var idDol = e.Str("id")!;
            var a = DolibarrMapping.Article(e);
            if (articles.TryGetValue(a.Code, out var exist))
            {
                produitsIds[idDol] = (exist, a.Code);
                if (p.Articles && p.MettreAJour)
                {
                    var x = await db.Articles.FindAsync(exist);
                    if (x != null) { x.Designation = a.Designation; x.PrixVenteHt = a.PrixVenteHt; x.CodeBarre ??= a.CodeBarre; etat.Compter("Articles mis à jour"); }
                }
                else if (p.Articles) etat.Compter("Articles déjà présents");
                continue;
            }
            if (!p.Articles) continue;
            a.TauxTvaId = Tva(e.Dec("tva_tx")) ?? (tauxTva.FirstOrDefault(t => t.ParDefaut) ?? tauxTva.First()).Id;
            if (a.CodeBarre != null && await db.Articles.AnyAsync(x => x.CodeBarre == a.CodeBarre)) a.CodeBarre = null;
            if (a.CoutMoyen == 0) a.CoutMoyen = a.PrixAchatHt;
            db.Articles.Add(a);
            await db.SaveChangesAsync();
            articles[a.Code] = a.Id; produitsIds[idDol] = (a.Id, a.Code);
            etat.Compter(a.Type == TypeArticle.Prestation ? "Prestations créées" : "Articles créés");
            var q = e.Dec("stock_reel");
            if (a.Stockable && q > 0) stocks.Add((a.Id, q, a.CoutMoyen, a.Suivi, a.Code));
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // ------------------------------------------------ Stock initial (bon de correction « stock initial »)
        if (p.Articles && p.StockInitial && stocks.Count > 0)
        {
            etat.Etape = "Stock initial";
            var depot = p.DepotId ?? await db.Depots.Where(d => d.Actif && !d.Virtuel).OrderByDescending(d => d.ParDefaut).Select(d => d.Id).FirstAsync();
            var bons = sp.GetRequiredService<BonStockService>();
            foreach (var s in stocks.Where(s => s.Suivi != TypeSuivi.Aucun))
            {
                etat.Log($"Stock de {s.Code} ({s.Qte:0.###}) non repris : article suivi par lot / n° de série, à saisir par une correction de stock avec les lots ou séries.");
                etat.Compter("Stocks à saisir à la main");
            }
            foreach (var paquet in stocks.Where(s => s.Suivi == TypeSuivi.Aucun).Chunk(200))
            {
                var bon = await bons.Creer(new BonStockSaisie(TypeBonStock.Correction, DateOnly.FromDateTime(DateTime.Today), depot, null, null, null, null, null,
                    "Reprise Dolibarr", true, "DOLIBARR", "Stock initial repris de Dolibarr",
                    paquet.Select(s => new LigneBonSaisie(s.ArticleId, null, "", null, s.Qte, 1, null, null, null, null, null, s.Cout, 0, 0, null, null)).ToList()));
                await bons.Valider(bon.Id);
                etat.Compter("Lignes de stock initial", paquet.Length);
                db.ChangeTracker.Clear();
            }
        }

        // ------------------------------------------------ Factures et avoirs clients
        if (!p.Factures) return;
        etat.Etape = "Import des factures";
        var parametres = await db.Parametres.AsNoTracking().FirstAsync();
        var modes = await db.ModesPaiement.AsNoTracking().ToListAsync();
        var modeDefaut = modes.FirstOrDefault(m => m.Code == "ESP") ?? modes.First();
        var existants = (await db.Documents.AsNoTracking().Where(d => d.Numero != null).Select(d => new { d.Type, d.Numero, d.Id }).ToListAsync())
            .ToDictionary(d => $"{d.Type}|{d.Numero}", d => d.Id);
        var facturesIds = new Dictionary<string, int>();
        var sources = new List<(int DocId, string SourceDol)>();
        var reglementsNum = (await db.Reglements.AsNoTracking().Select(r => r.Numero).ToListAsync()).ToHashSet();
        var filtre = p.FacturesDepuis != null ? $"?sqlfilters={Uri.EscapeDataString($"(t.datef:>=:'{p.FacturesDepuis:yyyy-MM-dd}')")}" : "";
        var cacheTiers = new Dictionary<int, Tier>();

        await foreach (var e in api.Liste($"invoices{filtre}", 100))
        {
            var idDol = e.Str("id")!;
            var soc = e.Str("socid");
            if (soc == null || !tiersIds.TryGetValue(soc, out var tierId))
            {
                etat.Log($"Facture {e.Str("ref")} ignorée : tiers Dolibarr #{soc} non repris (cochez « Tiers »).");
                etat.Compter("Factures ignorées (tiers absent)");
                continue;
            }
            var doc = DolibarrMapping.Facture(e, Tva, id => id != null && produitsIds.TryGetValue(id, out var a) ? a : null);
            if (doc.Numero != null && existants.TryGetValue($"{doc.Type}|{doc.Numero}", out var dejaId))
            {
                facturesIds[idDol] = dejaId;
                etat.Compter("Factures déjà présentes");
                continue;
            }
            if (!cacheTiers.TryGetValue(tierId, out var tier)) cacheTiers[tierId] = tier = await db.Tiers.AsNoTracking().FirstAsync(t => t.Id == tierId);
            doc.TierId = tierId;
            doc.ClientNom = tier.NomComplet; doc.ClientIdentifiant = tier.IdentifiantFiscal; doc.ClientAdresse = tier.AdresseComplete;
            doc.ModePaiementId = modes.FirstOrDefault(m => m.Code == DolibarrMapping.CodeModePaiement(e.Str("mode_reglement_code")))?.Id;
            doc.CreePar = utilisateur;
            doc.ValideLe = doc.Statut == StatutDocument.Brouillon ? null : doc.Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            doc.Objet = "Repris de Dolibarr";
            var statutDol = doc.Statut;
            if (doc.Statut is StatutDocument.Paye) doc.Statut = StatutDocument.Valide;
            if (doc.Lignes.Count == 0) etat.Log($"Facture {doc.Numero} sans ligne (totaux repris).");
            db.Documents.Add(doc);
            await db.SaveChangesAsync();
            facturesIds[idDol] = doc.Id;
            if (doc.Numero != null) existants[$"{doc.Type}|{doc.Numero}"] = doc.Id;
            if (e.Str("fk_facture_source") is { } src && src != "0") sources.Add((doc.Id, src));
            etat.Compter(doc.Type == TypeDocument.Avoir ? "Avoirs créés" : doc.Statut == StatutDocument.Brouillon ? "Brouillons de facture créés" : "Factures créées");

            // Paiements de la facture
            if (p.Paiements && doc.Statut is StatutDocument.Valide && doc.Type == TypeDocument.Facture)
            {
                decimal regle = 0;
                try
                {
                    if (await api.Get($"invoices/{idDol}/payments") is { ValueKind: JsonValueKind.Array } pays)
                        foreach (var py in pays.EnumerateArray())
                        {
                            var montant = py.Dec("amount");
                            if (montant <= 0) continue;
                            var num = $"DOL-{py.Str("ref") ?? py.Str("rowid") ?? Guid.NewGuid().ToString("N")[..8]}";
                            var date = py.Date("date") ?? doc.Date;
                            var reg = db.Reglements.Local.FirstOrDefault(r => r.Numero == num)
                                      ?? (reglementsNum.Contains(num) ? await db.Reglements.Include(r => r.Imputations).FirstOrDefaultAsync(r => r.Numero == num) : null);
                            if (reg == null)
                            {
                                reg = new Reglement
                                {
                                    Numero = num, TierId = tierId, Date = date, Reference = py.Str("num"),
                                    ModePaiementId = modes.FirstOrDefault(m => m.Code == DolibarrMapping.CodeModePaiement(py.Str("type")))?.Id ?? modeDefaut.Id,
                                    Notes = "Repris de Dolibarr"
                                };
                                db.Reglements.Add(reg); reglementsNum.Add(num);
                                etat.Compter("Règlements créés");
                            }
                            if (reg.Imputations.Any(i => i.FactureId == doc.Id)) continue;
                            reg.Montant += montant;
                            reg.Imputations.Add(new Imputation { FactureId = doc.Id, Montant = montant, Date = date });
                            regle += montant;
                        }
                }
                catch (ErreurMetier ex) { etat.Log($"Paiements de {doc.Numero} non lus : {ex.Message}"); }
                doc.MontantRegle = Math.Min(doc.TotalTtc, regle);
                // Facture soldée dans Dolibarr (avoir, remise, perte) sans paiement correspondant : on la solde aussi
                if (statutDol == StatutDocument.Paye && doc.MontantRegle < doc.TotalTtc)
                {
                    etat.Log($"{doc.Numero} : classée payée dans Dolibarr avec {regle:0.000} de paiements sur {doc.TotalTtc:0.000} (avoir ou abandon) : soldée.");
                    doc.MontantRegle = doc.TotalTtc;
                }
                CalculDocument.MajStatutPaiement(doc);
            }
            else if (statutDol == StatutDocument.Paye)
            {
                doc.MontantRegle = doc.TotalTtc;
                doc.Statut = StatutDocument.Paye;
            }
            await db.SaveChangesAsync();
            if (facturesIds.Count % 100 == 0) { db.ChangeTracker.Clear(); etat.Log($"{facturesIds.Count} factures traitées…"); }
        }
        db.ChangeTracker.Clear();
        foreach (var (docId, src) in sources)
            if (facturesIds.TryGetValue(src, out var origine))
                await db.Documents.Where(d => d.Id == docId).ExecuteUpdateAsync(x => x.SetProperty(d => d.DocumentOrigineId, (int?)origine));
        etat.Log("Pensez à régler la numérotation des factures (Paramétrage › Numérotation) pour poursuivre la suite de Dolibarr sans doublon.");
    }
}
