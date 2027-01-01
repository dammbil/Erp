using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

/// <summary>Paramètres d'une reprise : l'adresse et la clé ne sont pas enregistrées.</summary>
/// <param name="Depots">Entrepôts Dolibarr → dépôts.</param>
/// <param name="Stocks">Stocks par dépôt, lots et n° de série : ajustés aux quantités Dolibarr (relançable sans doublon).</param>
/// <param name="DepotId">Dépôt de repli pour un stock sans entrepôt connu.</param>
public record ReprisDolibarr(string Url, string Cle, bool Tiers, bool Articles, bool Factures, bool Paiements, bool Stocks,
    int? DepotId, DateOnly? FacturesDepuis, bool MettreAJour, bool Depots = true, bool FacturesFournisseurs = false);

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
        static async Task<string> FacultatifAsync(Func<Task<string>> f) { try { return await f(); } catch (ErreurMetier) { return "droit de lecture manquant"; } }
        async Task<string> Echantillon(string c) => (await api.Get($"{c}?limit=1")) is { ValueKind: JsonValueKind.Array } ? "lecture OK" : "aucune donnée ou droit manquant";
        return new
        {
            version,
            tiers = await Echantillon("thirdparties"),
            produits = await Echantillon("products"),
            factures = await Echantillon("invoices"),
            entrepots = await Echantillon("warehouses"),
            facturesFournisseurs = await FacultatifAsync(() => Echantillon("supplierinvoices")),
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

        // ------------------------------------------------ Entrepôts → dépôts
        var entrepots = new Dictionary<string, int>();         // id entrepôt Dolibarr → id dépôt ERP
        if (p.Depots || p.Stocks)
        {
            etat.Etape = p.Depots ? "Import des entrepôts" : "Lecture des entrepôts";
            var depots = await db.Depots.ToListAsync();
            try
            {
                await foreach (var e in api.Liste("warehouses", 200))
                {
                    var idDol = e.Str("id")!;
                    var d = DolibarrMapping.Depot(e);
                    var x = depots.FirstOrDefault(y => y.Code == d.Code)
                            ?? depots.FirstOrDefault(y => string.Equals(y.Libelle, d.Libelle, StringComparison.OrdinalIgnoreCase));
                    if (x != null)
                    {
                        entrepots[idDol] = x.Id;
                        if (p.Depots && p.MettreAJour) { x.Libelle = d.Libelle; x.Adresse = d.Adresse ?? x.Adresse; etat.Compter("Dépôts mis à jour"); }
                        else if (p.Depots) etat.Compter("Dépôts déjà présents");
                        continue;
                    }
                    if (!p.Depots) { etat.Log($"Entrepôt « {d.Libelle} » absent de l'ERP : son stock va au dépôt de repli."); continue; }
                    d.ParDefaut = !depots.Any(y => y.ParDefaut);
                    db.Depots.Add(d);
                    await db.SaveChangesAsync();
                    depots.Add(d); entrepots[idDol] = d.Id;
                    etat.Compter("Dépôts créés");
                }
                await db.SaveChangesAsync();
            }
            catch (ErreurMetier ex) { etat.Log($"Entrepôts non lus : {ex.Message}"); }
            db.ChangeTracker.Clear();
        }

        // ------------------------------------------------ Articles
        etat.Etape = "Lecture des produits et services";
        var produitsDol = new List<JsonElement>();
        await foreach (var e in api.Liste(p.Stocks ? "products?includestockdata=1" : "products", 500)) produitsDol.Add(e);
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
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        if (p.Stocks) await ReprendreStocks(db, sp, api, p, produitsDol, produitsIds, entrepots);
        if (p.FacturesFournisseurs) await ReprendreFacturesFournisseurs(db, api, p, tiersIds, produitsIds, utilisateur);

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

    /// <summary>
    /// Factures et avoirs fournisseurs (supplierinvoices) : réf. Dolibarr conservée comme numéro, réf. fournisseur, lignes, TVA,
    /// timbre et totaux tels quels, sans mouvement de stock ni ajustement des coûts (le stock vient de sa propre reprise).
    /// Montant réglé : total si Dolibarr la classe payée, sinon somme de ses paiements (si « Paiements » est coché).
    /// Relançable : une facture de même numéro n'est pas recréée ; les brouillons (sans numéro définitif) ne sont pas repris.
    /// </summary>
    async Task ReprendreFacturesFournisseurs(ErpDbContext db, DolibarrClient api, ReprisDolibarr p, Dictionary<string, int> tiersIds,
        Dictionary<string, (int Id, string Code)> produitsIds, string? utilisateur)
    {
        etat.Etape = "Import des factures fournisseurs";
        var modes = await db.ModesPaiement.AsNoTracking().ToListAsync();
        var existants = (await db.FacturesAchat.AsNoTracking().Where(f => f.Numero != null).Select(f => new { f.Numero, f.Id }).ToListAsync())
            .ToDictionary(f => f.Numero!, f => f.Id);
        var ids = new Dictionary<string, int>();
        var origines = new List<(int Id, string SourceDol)>();
        var filtre = p.FacturesDepuis != null ? $"?sqlfilters={Uri.EscapeDataString($"(t.datef:>=:'{p.FacturesDepuis:yyyy-MM-dd}')")}" : "";
        var n = 0;
        try
        {
        await foreach (var e in api.Liste($"supplierinvoices{filtre}", 100))
        {
            var idDol = e.Str("id")!;
            var f = DolibarrMapping.FactureFournisseur(e, id => id != null && produitsIds.TryGetValue(id, out var a) ? a.Id : null);
            if (f.Numero == null) { etat.Log($"Facture fournisseur brouillon {e.Str("ref")} non reprise (validez-la dans Dolibarr)."); etat.Compter("Brouillons fournisseurs ignorés"); continue; }
            if (f.Numero.Length > 50) f.Numero = f.Numero[..50];
            if (existants.TryGetValue(f.Numero, out var deja)) { ids[idDol] = deja; etat.Compter("Factures fournisseurs déjà présentes"); continue; }
            var soc = e.Str("socid");
            if (soc == null || !tiersIds.TryGetValue(soc, out var frs))
            {
                etat.Log($"Facture fournisseur {f.Numero} ignorée : tiers Dolibarr #{soc} non repris (cochez « Tiers »).");
                etat.Compter("Factures fournisseurs ignorées (fournisseur absent)");
                continue;
            }
            f.FournisseurId = frs; f.CreePar = utilisateur;
            f.ModePaiementId = modes.FirstOrDefault(m => m.Code == DolibarrMapping.CodeModePaiement(e.Str("mode_reglement_code")))?.Id;
            f.Notes = string.Join(" — ", new[] { "Repris de Dolibarr", f.Notes }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (string.IsNullOrWhiteSpace(f.NumeroFournisseur)) f.NumeroFournisseur = f.Numero;
            if (f.Statut == StatutFactureAchat.Payee) f.MontantRegle = f.TotalTtc;
            else if (f.Statut == StatutFactureAchat.Validee && p.Paiements)
            {
                try
                {
                    if (await api.Get($"supplierinvoices/{idDol}/payments") is { ValueKind: JsonValueKind.Array } pays)
                        f.MontantRegle = Math.Min(f.TotalTtc, pays.EnumerateArray().Sum(py => Math.Max(0, py.Dec("amount"))));
                }
                catch (ErreurMetier ex) { etat.Log($"Paiements de la facture fournisseur {f.Numero} non lus : {ex.Message}"); }
                if (f.MontantRegle >= f.TotalTtc - 0.001m && f.TotalTtc > 0) f.Statut = StatutFactureAchat.Payee;
                else if (f.MontantRegle > 0) f.Statut = StatutFactureAchat.PayeePartiel;
            }
            db.FacturesAchat.Add(f);
            await db.SaveChangesAsync();
            ids[idDol] = f.Id; existants[f.Numero] = f.Id;
            if (e.Str("fk_facture_source") is { } src && src != "0") origines.Add((f.Id, src));
            etat.Compter(f.EstAvoir ? "Avoirs fournisseurs créés" : "Factures fournisseurs créées");
            if (++n % 100 == 0) { db.ChangeTracker.Clear(); etat.Log($"{n} factures fournisseurs reprises…"); }
        }
        }
        catch (ErreurMetier ex)
        {
            // Droits « Fournisseurs » absents côté Dolibarr : on signale et on poursuit la reprise (factures clients…)
            etat.Log($"Factures fournisseurs non lues : {ex.Message} Activez le module Fournisseurs et le droit de lecture des factures fournisseurs de l'utilisateur.");
            etat.Compter("Factures fournisseurs : lecture impossible");
        }
        db.ChangeTracker.Clear();
        foreach (var (id, src) in origines)
            if (ids.TryGetValue(src, out var origine))
                await db.FacturesAchat.Where(x => x.Id == id).ExecuteUpdateAsync(x => x.SetProperty(y => y.FactureOrigineId, (int?)origine));
        etat.Log($"{n} factures et avoirs fournisseurs repris de Dolibarr (sans mouvement de stock : les quantités viennent de la reprise des stocks).");
    }

    /// <summary>
    /// Stocks par dépôt : un bon de correction par dépôt amène le stock de l'ERP aux quantités Dolibarr (écart en plus ou en moins),
    /// par lot pour les articles suivis par lot, et par n° de série. Une seconde reprise ne crée donc pas de doublon.
    /// </summary>
    async Task ReprendreStocks(ErpDbContext db, IServiceProvider sp, DolibarrClient api, ReprisDolibarr p, List<JsonElement> produitsDol,
        Dictionary<string, (int Id, string Code)> produitsIds, Dictionary<string, int> entrepots)
    {
        etat.Etape = "Stocks par dépôt";
        var repli = p.DepotId ?? await db.Depots.Where(d => d.Actif && !d.Virtuel).OrderByDescending(d => d.ParDefaut).Select(d => (int?)d.Id).FirstOrDefaultAsync();
        var ids = produitsIds.Values.Select(v => v.Id).Distinct().ToList();
        var arts = await db.Articles.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        var actuel = (await db.Stocks.AsNoTracking().Where(s => ids.Contains(s.ArticleId))
                .GroupBy(s => new { s.ArticleId, s.DepotId, s.LotId }).Select(g => new { g.Key.ArticleId, g.Key.DepotId, g.Key.LotId, Q = g.Sum(s => s.Quantite) })
                .ToListAsync());
        var lotsErp = (await db.Lots.AsNoTracking().Where(l => ids.Contains(l.ArticleId)).Select(l => new { l.Id, l.ArticleId, l.Numero }).ToListAsync())
            .ToDictionary(l => l.Id);
        var seriesErp = (await db.NumerosSerie.AsNoTracking().Where(s => ids.Contains(s.ArticleId) && s.Statut == StatutSerie.EnStock)
            .Select(s => new { s.ArticleId, s.Numero, s.DepotId }).ToListAsync());
        var lignes = new Dictionary<int, List<LigneBonSaisie>>();
        void Ajouter(int depot, LigneBonSaisie l) { if (!lignes.TryGetValue(depot, out var x)) lignes[depot] = x = new(); x.Add(l); }

        foreach (var e in produitsDol)
        {
            if (!produitsIds.TryGetValue(e.Str("id")!, out var pa) || !arts.TryGetValue(pa.Id, out var a) || !a.Stockable) continue;
            var st = DolibarrMapping.Stocks(e);
            if (st.Count == 0 && e.Dec("stock_reel") != 0)
            {
                try { if (await api.Get($"products/{e.Str("id")}/stock") is { } js) st = DolibarrMapping.Stocks(js); }
                catch (ErreurMetier ex) { etat.Log($"Stock de {a.Code} non lu : {ex.Message}"); }
                if (st.Count == 0) st = [new DolibarrMapping.StockEntrepot("", e.Dec("stock_reel"), [])];
            }
            // Dépôts connus de l'ERP pour cet article : un dépôt absent de Dolibarr est ramené à zéro
            var parDepot = st.GroupBy(s => entrepots.TryGetValue(s.EntrepotId, out var d) ? d : repli)
                .Where(g => { if (g.Key == null) etat.Log($"Stock de {a.Code} ignoré : aucun dépôt de repli."); return g.Key != null; })
                .ToDictionary(g => g.Key!.Value, g => (Q: g.Sum(s => s.Quantite), Lots: g.SelectMany(s => s.Lots).ToList()));
            foreach (var d in actuel.Where(x => x.ArticleId == a.Id && x.Q != 0).Select(x => x.DepotId).Distinct())
                parDepot.TryAdd(d, (0, []));

            foreach (var (depot, cible) in parDepot)
            {
                LigneBonSaisie L(decimal ecart, int? lotId = null, string? lot = null, DateOnly? exp = null, string? series = null) =>
                    new(a.Id, null, a.Designation, null, Math.Abs(ecart), ecart > 0 ? 1 : -1, null, lotId, lot, exp, series, a.CoutMoyen, 0, 0, null, "Reprise Dolibarr");
                switch (a.Suivi)
                {
                    case TypeSuivi.Aucun:
                    {
                        var ecart = cible.Q - actuel.Where(x => x.ArticleId == a.Id && x.DepotId == depot).Sum(x => x.Q);
                        if (ecart != 0) Ajouter(depot, L(ecart));
                        break;
                    }
                    case TypeSuivi.Lot:
                    {
                        if (cible.Lots.Count == 0 && cible.Q != 0)
                        {
                            etat.Log($"{a.Code} : Dolibarr ne donne pas le détail des lots ({cible.Q:0.###}) : à saisir par une correction de stock.");
                            etat.Compter("Stocks à saisir à la main");
                            break;
                        }
                        var faits = new HashSet<int>();
                        foreach (var lot in cible.Lots.GroupBy(l => l.Numero))
                        {
                            var lotId = lotsErp.Values.FirstOrDefault(x => x.ArticleId == a.Id && x.Numero == lot.Key)?.Id;
                            var exp = lot.Select(l => l.Expiration).FirstOrDefault(x => x != null);
                            var ecart = lot.Sum(l => l.Quantite) - (lotId == null ? 0 : actuel.Where(x => x.ArticleId == a.Id && x.DepotId == depot && x.LotId == lotId).Sum(x => x.Q));
                            if (lotId != null) faits.Add(lotId.Value);
                            if (ecart == 0) continue;
                            if (lotId == null && a.GereExpiration && exp == null)
                            {
                                etat.Log($"{a.Code} lot {lot.Key} : date d'expiration absente dans Dolibarr : à saisir à la main.");
                                etat.Compter("Stocks à saisir à la main");
                                continue;
                            }
                            Ajouter(depot, ecart > 0 ? L(ecart, lotId, lotId == null ? lot.Key : null, exp) : L(ecart, lotId));
                        }
                        foreach (var x in actuel.Where(x => x.ArticleId == a.Id && x.DepotId == depot && x.LotId != null && x.Q > 0 && !faits.Contains(x.LotId.Value)))
                            Ajouter(depot, L(-x.Q, x.LotId));
                        break;
                    }
                    case TypeSuivi.Serie:
                    {
                        var dol = cible.Lots.Where(l => l.Quantite > 0).Select(l => l.Numero).ToHashSet();
                        if (dol.Count == 0 && cible.Q > 0)
                        {
                            etat.Log($"{a.Code} : Dolibarr ne donne pas les n° de série ({cible.Q:0.###}) : à saisir par une correction de stock.");
                            etat.Compter("Stocks à saisir à la main");
                            break;
                        }
                        var ici = seriesErp.Where(s => s.ArticleId == a.Id && s.DepotId == depot).Select(s => s.Numero).ToHashSet();
                        var ailleurs = seriesErp.Where(s => s.ArticleId == a.Id && s.DepotId != depot).Select(s => s.Numero).ToHashSet();
                        var entrees = dol.Where(n => !ici.Contains(n) && !ailleurs.Contains(n)).ToList();
                        foreach (var n in dol.Where(ailleurs.Contains)) etat.Log($"{a.Code} n° {n} : en stock dans un autre dépôt de l'ERP : faites un transfert.");
                        var sorties = ici.Where(n => !dol.Contains(n)).ToList();
                        if (entrees.Count > 0) Ajouter(depot, L(entrees.Count, series: string.Join(",", entrees)));
                        if (sorties.Count > 0) Ajouter(depot, L(-sorties.Count, series: string.Join(",", sorties)));
                        break;
                    }
                }
            }
        }

        var bons = sp.GetRequiredService<BonStockService>();
        foreach (var (depot, ls) in lignes)
            foreach (var paquet in ls.Chunk(200))
            {
                try
                {
                    var bon = await bons.Creer(new BonStockSaisie(TypeBonStock.Correction, DateOnly.FromDateTime(DateTime.Today), depot, null, null, null, null, null,
                        "Reprise Dolibarr", true, "DOLIBARR", "Stock repris de Dolibarr (écart avec l'ERP)", paquet.ToList()));
                    try { await bons.Valider(bon.Id); etat.Compter("Lignes de stock ajustées", paquet.Length); }
                    catch (ErreurMetier ex) { etat.Log($"Bon de correction {bon.Id} laissé en brouillon : {ex.Message}"); etat.Compter("Bons de stock à vérifier"); }
                }
                catch (ErreurMetier ex) { etat.Log($"Stock du dépôt #{depot} non repris : {ex.Message}"); }
                db.ChangeTracker.Clear();
            }
        if (lignes.Count == 0) etat.Log("Stocks : déjà identiques à Dolibarr.");
    }
}
