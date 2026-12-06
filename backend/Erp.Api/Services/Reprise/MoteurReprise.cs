using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services.Reprise;

// ---------------------------------------------------------------------- Modèle neutre lu dans l'ERP d'origine
public record RibSource(string Rib, string? Titulaire, string? Agence);
public record ContactSource(string Nom, string? Fonction, string? Telephone, string? Email);
public record TiersSource(string Cle, string Code, string RaisonSociale, bool Client, bool Fournisseur, bool Prospect,
    IReadOnlyList<string?> Identifiants, string? RegistreCommerce, string? Adresse, string? CodePostal, string? Ville, string? Pays,
    string? Telephone, string? Mobile, string? Email, bool Actif, string? Notes, bool Particulier, List<RibSource> Ribs, List<ContactSource> Contacts);
public record DepotSource(string Cle, string Code, string Libelle, string? Adresse, bool Actif);
public record LotSource(string Numero, decimal Quantite, DateOnly? Expiration);
public record StockSource(string DepotCle, decimal Quantite, List<LotSource> Lots);
public record ArticleSource(string Cle, string Code, string Designation, bool Prestation, string? CodeBarre, decimal PrixVenteHt, decimal PrixAchatHt,
    decimal CoutMoyen, decimal? TauxTva, TypeSuivi Suivi, bool Actif, string? Description, List<StockSource> Stocks)
{
    /// <summary>Famille (clé de <see cref="FamilleSource"/>), marque, seuils, fournisseur principal (clé de tiers) et unité, si la source les fournit.</summary>
    public string? FamilleCle { get; init; }
    public string? Marque { get; init; }
    public decimal StockMin { get; init; }
    public decimal StockMax { get; init; }
    public string? FournisseurCle { get; init; }
    public string? UniteCode { get; init; }
    public string? ReferenceFournisseur { get; init; }
}
public record LigneFactureSource(string? ArticleCle, string? Code, string Designation, decimal Quantite, decimal PrixUnitaireHt, decimal RemisePct,
    decimal TauxTva, decimal MontantHt, decimal MontantTva, decimal MontantTtc);
public record PaiementSource(string Cle, DateOnly Date, decimal Montant, string? ModeCode, string? Reference);
public record FactureSource(string Cle, string? Numero, bool Avoir, StatutDocument Statut, DateOnly Date, DateOnly? Echeance, string TiersCle,
    string? ReferenceClient, string? Notes, List<LigneFactureSource> Lignes, decimal TotalHt, decimal TotalTva, decimal Timbre, decimal TotalTtc,
    List<PaiementSource> Paiements, string? OrigineCle);

public record FamilleSource(string Cle, string Code, string Libelle, string? ParentCle);
public record LigneTicketSource(string? ArticleCle, string Code, string Designation, decimal Quantite, decimal PrixUnitaireTtc, decimal RemisePct, decimal TauxTva,
    decimal MontantHt, decimal MontantTva, decimal MontantTtc, decimal CoutUnitaire);
public record PaiementTicketSource(string ModeCode, string ModeLibelle, decimal Montant, string? Reference);
public record TicketSource(string Cle, string Numero, DateTime DateHeure, string? DepotCle, string? TiersCle, string? ClientNom, bool Annule,
    List<LigneTicketSource> Lignes, List<PaiementTicketSource> Paiements, decimal TotalHt, decimal TotalTva, decimal TotalRemise, decimal TotalTtc,
    decimal MontantRecu, decimal MontantRendu, string? Utilisateur);
public record LigneAchatSource(string? ArticleCle, string Designation, decimal Quantite, decimal PrixUnitaireHt, decimal RemisePct, decimal TauxTva,
    decimal MontantHt, decimal MontantTva);
public record FactureAchatSource(string Cle, string Numero, string NumeroFournisseur, bool Avoir, DateOnly Date, DateOnly? Echeance, string FournisseurCle,
    List<LigneAchatSource> Lignes, decimal TotalHt, decimal TotalTva, decimal Timbre, decimal TotalTtc, decimal MontantRegle, bool Annulee, string? Notes);

/// <summary>Données supplémentaires qu'une source peut fournir : familles d'articles, tickets de caisse, factures fournisseurs.</summary>
public interface ISourceRepriseEtendue
{
    IAsyncEnumerable<FamilleSource> Familles();
    IAsyncEnumerable<TicketSource> Tickets(DateOnly? depuis);
    IAsyncEnumerable<FactureAchatSource> FacturesAchat(DateOnly? depuis);
}

/// <summary>Lecture d'un ERP d'origine (Odoo, Sage…) : en lecture seule, sans rien écrire chez lui.</summary>
public interface ISourceReprise
{
    /// <summary>Nom affiché (« Odoo », « Sage 100 ») et préfixe des pièces reprises (« ODOO », « SAGE »).</summary>
    string Nom { get; }
    string Prefixe { get; }
    Task<object> Tester();
    IAsyncEnumerable<TiersSource> Tiers(bool details);
    IAsyncEnumerable<DepotSource> Depots();
    IAsyncEnumerable<ArticleSource> Articles(bool stocks);
    IAsyncEnumerable<FactureSource> Factures(DateOnly? depuis, bool paiements);
}

/// <summary>Données à reprendre (mêmes choix que la reprise Dolibarr).</summary>
public record OptionsReprise(bool Tiers, bool Articles, bool Depots, bool Stocks, bool Factures, bool Paiements, int? DepotId, DateOnly? FacturesDepuis, bool MettreAJour,
    bool Familles = false, bool Tickets = false, bool FacturesAchat = false, DateOnly? TicketsDepuis = null);

/// <summary>
/// Moteur commun des reprises Odoo et Sage, même logique que la reprise Dolibarr : rien n'est recréé s'il existe déjà
/// (tiers de même code ou de même matricule fiscal, dépôt de même code ou libellé, article de même code, facture de même numéro,
/// règlement de même numéro) ; les stocks sont ramenés aux quantités d'origine par un bon de correction par dépôt.
/// La reprise est donc relançable sans doublon. Une seule reprise à la fois (état partagé avec Dolibarr).
/// </summary>
public class MoteurReprise(IServiceScopeFactory scopes, EtatReprise etat, ILogger<MoteurReprise> log)
{
    public void Lancer(Func<IServiceProvider, ISourceReprise> source, OptionsReprise p, string? utilisateur)
    {
        lock (etat)
        {
            if (etat.EnCours) throw new ErreurMetier("Une reprise est déjà en cours.");
            etat.EnCours = true; etat.Erreur = null; etat.Debut = DateTime.Now; etat.Fin = null; etat.Etape = "Démarrage";
            etat.Compteurs.Clear(); while (etat.Journal.TryDequeue(out _)) { }
        }
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = scopes.CreateScope();
                var src = source(scope.ServiceProvider);
                etat.Log($"Reprise {src.Nom} démarrée.");
                await Executer(scope.ServiceProvider, src, p, utilisateur);
                etat.Etape = "Terminé"; etat.Log("Reprise terminée.");
            }
            catch (Exception ex)
            {
                etat.Erreur = ex is ErreurMetier ? ex.Message : $"{ex.GetType().Name} : {ex.Message}";
                etat.Log("ERREUR : " + etat.Erreur);
                log.LogError(ex, "Reprise");
            }
            finally { etat.EnCours = false; etat.Fin = DateTime.Now; }
        });
    }

    static Tier VersTier(TiersSource s)
    {
        var t = new Tier
        {
            Code = s.Code, RaisonSociale = string.IsNullOrWhiteSpace(s.RaisonSociale) ? s.Code : s.RaisonSociale.Trim(),
            EstClient = s.Client, EstFournisseur = s.Fournisseur, EstProspect = s.Prospect && !s.Client,
            Adresse = s.Adresse, CodePostal = s.CodePostal, Ville = s.Ville, Pays = string.IsNullOrWhiteSpace(s.Pays) ? "TN" : s.Pays,
            Telephone = s.Telephone, Mobile = s.Mobile, Email = s.Email, Actif = s.Actif, Notes = s.Notes,
        };
        if (!t.EstClient && !t.EstFournisseur && !t.EstProspect) t.EstProspect = true;
        var mf = s.Identifiants.FirstOrDefault(Validateurs.MatriculeFiscalValide);
        if (mf != null) { t.TypeIdentifiant = TypeIdentifiant.MatriculeFiscal; t.MatriculeFiscal = Validateurs.NormaliserMatriculeFiscal(mf); }
        else
        {
            var autre = s.Identifiants.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.Trim();
            t.TypeIdentifiant = s.Particulier && autre != null && autre.All(char.IsDigit) && autre.Length == 8 ? TypeIdentifiant.Cin : TypeIdentifiant.Autre;
            t.Identifiant = autre;
        }
        if (!string.IsNullOrWhiteSpace(s.RegistreCommerce) && s.RegistreCommerce != mf) t.RegistreCommerce = s.RegistreCommerce.Trim();
        if (t.Pays != "TN") t.FactureElectronique = false;
        return t;
    }

    async Task Executer(IServiceProvider sp, ISourceReprise src, OptionsReprise p, string? utilisateur)
    {
        var db = sp.GetRequiredService<ErpDbContext>();

        // ------------------------------------------------ Tiers (toujours lus : nécessaires pour rattacher les factures)
        etat.Etape = p.Tiers ? "Import des tiers" : "Lecture des tiers";
        var tiersIds = new Dictionary<string, int>();
        var parCode = await db.Tiers.ToDictionaryAsync(t => t.Code, t => t.Id);
        var parMf = await db.Tiers.Where(t => t.MatriculeFiscal != null).GroupBy(t => t.MatriculeFiscal!).Select(g => new { g.Key, Id = g.Min(t => t.Id) })
            .ToDictionaryAsync(x => x.Key, x => x.Id);
        var banques = await db.Banques.AsNoTracking().ToDictionaryAsync(b => b.Code, b => b.Id);
        var dejaContacts = (await db.Contacts.AsNoTracking().Select(c => new { c.TierId, c.Nom }).ToListAsync()).Select(c => $"{c.TierId}|{c.Nom}").ToHashSet();
        var lus = 0;
        await foreach (var s in src.Tiers(p.Tiers))
        {
            lus++;
            var t = VersTier(s);
            var existant = parCode.GetValueOrDefault(t.Code) is var c and > 0 ? c
                : t.MatriculeFiscal != null && parMf.TryGetValue(t.MatriculeFiscal, out var m) ? m : 0;
            if (existant > 0)
            {
                tiersIds[s.Cle] = existant;
                if (p.Tiers && p.MettreAJour && await db.Tiers.FindAsync(existant) is { } x)
                {
                    x.EstClient |= t.EstClient; x.EstFournisseur |= t.EstFournisseur; x.EstProspect = (x.EstProspect || t.EstProspect) && !x.EstClient;
                    x.RaisonSociale = t.RaisonSociale; x.Adresse = t.Adresse ?? x.Adresse; x.CodePostal = t.CodePostal ?? x.CodePostal; x.Ville = t.Ville ?? x.Ville;
                    x.Telephone = t.Telephone ?? x.Telephone; x.Mobile = t.Mobile ?? x.Mobile; x.Email = t.Email ?? x.Email;
                    await db.SaveChangesAsync();
                    etat.Compter("Tiers mis à jour");
                }
                else if (p.Tiers) etat.Compter("Tiers déjà présents");
                continue;
            }
            if (!p.Tiers) continue;
            foreach (var r in s.Ribs.Where(r => r.Rib.Length == 20))
                t.Comptes.Add(new CompteBancaire { Rib = r.Rib, Iban = Validateurs.IbanDepuisRib(r.Rib), Titulaire = r.Titulaire ?? t.RaisonSociale, Agence = r.Agence,
                    BanqueId = banques.GetValueOrDefault(r.Rib[..2]) is var b and > 0 ? b : null, Principal = t.Comptes.Count == 0 });
            db.Tiers.Add(t);
            await db.SaveChangesAsync();
            tiersIds[s.Cle] = t.Id; parCode[t.Code] = t.Id;
            if (t.MatriculeFiscal != null) parMf.TryAdd(t.MatriculeFiscal, t.Id);
            foreach (var ct in s.Contacts.Where(x => !string.IsNullOrWhiteSpace(x.Nom)))
                if (dejaContacts.Add($"{t.Id}|{ct.Nom}"))
                {
                    db.Contacts.Add(new Contact { TierId = t.Id, Nom = ct.Nom.Trim(), Fonction = ct.Fonction, Telephone = ct.Telephone, Email = ct.Email });
                    etat.Compter("Contacts créés");
                }
            await db.SaveChangesAsync();
            etat.Compter("Tiers créés");
            if (lus % 200 == 0) { db.ChangeTracker.Clear(); etat.Log($"{lus} tiers lus…"); }
        }
        etat.Log($"{lus} tiers lus dans {src.Nom}.");
        db.ChangeTracker.Clear();

        // ------------------------------------------------ Dépôts
        var entrepots = new Dictionary<string, int>();
        if (p.Depots || p.Stocks || p.Tickets)
        {
            etat.Etape = p.Depots ? "Import des dépôts" : "Lecture des dépôts";
            var depots = await db.Depots.ToListAsync();
            await foreach (var s in src.Depots())
            {
                var code = DolibarrMapping.CodeDepuis(s.Code, $"{src.Prefixe}{s.Cle}");
                var x = depots.FirstOrDefault(y => y.Code == code) ?? depots.FirstOrDefault(y => string.Equals(y.Libelle, s.Libelle, StringComparison.OrdinalIgnoreCase));
                if (x != null)
                {
                    entrepots[s.Cle] = x.Id;
                    if (p.Depots && p.MettreAJour) { x.Libelle = s.Libelle; x.Adresse = s.Adresse ?? x.Adresse; etat.Compter("Dépôts mis à jour"); }
                    else if (p.Depots) etat.Compter("Dépôts déjà présents");
                    continue;
                }
                if (!p.Depots) { etat.Log($"Dépôt « {s.Libelle} » absent de l'ERP : son stock va au dépôt de repli."); continue; }
                var d = new Depot { Code = code, Libelle = s.Libelle, Adresse = s.Adresse, Actif = s.Actif, ParDefaut = !depots.Any(y => y.ParDefaut) };
                db.Depots.Add(d);
                await db.SaveChangesAsync();
                depots.Add(d); entrepots[s.Cle] = d.Id;
                etat.Compter("Dépôts créés");
            }
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }

        // ------------------------------------------------ Familles (arborescence), si la source les fournit
        var familles = new Dictionary<string, int>();
        if (src is ISourceRepriseEtendue ext && (p.Familles || p.Articles))
        {
            etat.Etape = p.Familles ? "Import des familles" : "Lecture des familles";
            var erp = await db.Familles.ToListAsync();
            var lues = new List<FamilleSource>();
            await foreach (var f in ext.Familles()) lues.Add(f);
            foreach (var f in lues)
            {
                var code = f.Code.Trim();
                if (code.Length > 50) code = code[..50];
                var x = erp.FirstOrDefault(y => string.Equals(y.Code, code, StringComparison.OrdinalIgnoreCase));
                if (x == null)
                {
                    if (!p.Familles) continue;
                    x = new Famille { Code = code, Libelle = string.IsNullOrWhiteSpace(f.Libelle) ? code : f.Libelle.Trim() };
                    db.Familles.Add(x); erp.Add(x);
                    etat.Compter("Familles créées");
                }
                else if (p.Familles && p.MettreAJour) { x.Libelle = string.IsNullOrWhiteSpace(f.Libelle) ? x.Libelle : f.Libelle.Trim(); etat.Compter("Familles mises à jour"); }
                else if (p.Familles) etat.Compter("Familles déjà présentes");
            }
            await db.SaveChangesAsync();
            foreach (var f in lues)
                if (erp.FirstOrDefault(y => string.Equals(y.Code, f.Code.Trim().Length > 50 ? f.Code.Trim()[..50] : f.Code.Trim(), StringComparison.OrdinalIgnoreCase)) is { } x)
                    familles[f.Cle] = x.Id;
            // Rattachement aux familles parentes (sans boucle)
            if (p.Familles)
                foreach (var f in lues.Where(f => f.ParentCle != null && f.ParentCle != f.Cle))
                    if (familles.TryGetValue(f.Cle, out var id) && familles.TryGetValue(f.ParentCle!, out var parent) && erp.First(y => y.Id == id) is { ParentId: null } x)
                    {
                        var ancetre = (int?)parent; var boucle = false;
                        for (var n = 0; ancetre != null && n < 20; n++) { if (ancetre == id) { boucle = true; break; } ancetre = erp.FirstOrDefault(y => y.Id == ancetre)?.ParentId; }
                        if (!boucle) x.ParentId = parent;
                    }
            await db.SaveChangesAsync();
            etat.Log($"{lues.Count} familles lues dans {src.Nom}.");
            db.ChangeTracker.Clear();
        }
        var unites = await db.Unites.AsNoTracking().ToListAsync();

        // ------------------------------------------------ Articles
        etat.Etape = p.Articles ? "Import des articles" : "Lecture des articles";
        var tauxTva = await db.TauxTva.ToListAsync();
        int Tva(decimal taux)
        {
            taux = Math.Round(taux, 2);
            var t = tauxTva.FirstOrDefault(x => x.Taux == taux);
            if (t != null) return t.Id;
            t = new TauxTva { Code = $"TVA{taux:0.##}".Replace(",", "."), Libelle = $"TVA {taux:0.##} %", Taux = taux };
            db.TauxTva.Add(t); db.SaveChanges(); tauxTva.Add(t);
            etat.Log($"Taux de TVA {taux:0.##} % créé.");
            return t.Id;
        }
        var tvaDefaut = (tauxTva.FirstOrDefault(t => t.ParDefaut) ?? tauxTva.First()).Id;
        var articles = await db.Articles.AsNoTracking().Select(a => new { a.Id, a.Code }).ToDictionaryAsync(a => a.Code, a => a.Id);
        var produitsIds = new Dictionary<string, (int Id, string Code)>();
        var stocks = new List<(int ArticleId, List<StockSource> Stocks)>();
        lus = 0;
        await foreach (var s in src.Articles(p.Stocks))
        {
            lus++;
            var code = s.Code.Trim();
            if (articles.TryGetValue(code, out var exist))
            {
                produitsIds[s.Cle] = (exist, code);
                if (p.Articles && p.MettreAJour && await db.Articles.FindAsync(exist) is { } x)
                {
                    x.Designation = s.Designation; x.PrixVenteHt = s.PrixVenteHt; x.CodeBarre ??= s.CodeBarre;
                    if (s.FamilleCle != null && familles.TryGetValue(s.FamilleCle, out var famMaj)) x.FamilleId = famMaj;
                    x.Marque = s.Marque ?? x.Marque;
                    await db.SaveChangesAsync();
                    etat.Compter("Articles mis à jour");
                }
                else if (p.Articles) etat.Compter("Articles déjà présents");
                if (p.Stocks) stocks.Add((exist, s.Stocks));
                continue;
            }
            if (!p.Articles) continue;
            var a = new Article
            {
                Code = code, Designation = string.IsNullOrWhiteSpace(s.Designation) ? code : s.Designation.Trim(), Description = s.Description,
                Type = s.Prestation ? TypeArticle.Prestation : TypeArticle.Article, GereStock = !s.Prestation, CodeBarre = s.CodeBarre,
                PrixVenteHt = s.PrixVenteHt, PrixAchatHt = s.PrixAchatHt, DernierPrixAchat = s.PrixAchatHt, CoutMoyen = s.CoutMoyen > 0 ? s.CoutMoyen : s.PrixAchatHt,
                Suivi = s.Prestation ? TypeSuivi.Aucun : s.Suivi, Actif = s.Actif, TauxTvaId = s.TauxTva != null ? Tva(s.TauxTva.Value) : tvaDefaut,
            };
            a.FamilleId = s.FamilleCle != null && familles.TryGetValue(s.FamilleCle, out var fam) ? fam : null;
            a.Marque = s.Marque; a.StockMin = s.StockMin; a.StockMax = s.StockMax; a.ReferenceFournisseur = s.ReferenceFournisseur;
            a.FournisseurPrincipalId = s.FournisseurCle != null && tiersIds.TryGetValue(s.FournisseurCle, out var frs) ? frs : null;
            a.UniteId = s.UniteCode != null ? unites.FirstOrDefault(u => string.Equals(u.Code, s.UniteCode, StringComparison.OrdinalIgnoreCase))?.Id : null;
            if (a.CodeBarre != null && await db.Articles.AnyAsync(x => x.CodeBarre == a.CodeBarre)) a.CodeBarre = null;
            db.Articles.Add(a);
            await db.SaveChangesAsync();
            articles[code] = a.Id; produitsIds[s.Cle] = (a.Id, code);
            if (p.Stocks) stocks.Add((a.Id, s.Stocks));
            etat.Compter(a.Type == TypeArticle.Prestation ? "Prestations créées" : "Articles créés");
            if (lus % 200 == 0) { db.ChangeTracker.Clear(); etat.Log($"{lus} articles lus…"); }
        }
        etat.Log($"{lus} articles lus dans {src.Nom}.");
        db.ChangeTracker.Clear();

        if (p.Stocks) await ReprendreStocks(db, sp, src, p, stocks, entrepots);

        if (src is ISourceRepriseEtendue sx)
        {
            if (p.Tickets) await ReprendreTickets(db, src, sx, p, tiersIds, produitsIds, entrepots, utilisateur);
            if (p.FacturesAchat) await ReprendreAchats(db, src, sx, p, tiersIds, produitsIds, utilisateur);
        }

        // ------------------------------------------------ Factures, avoirs et paiements
        if (!p.Factures) return;
        etat.Etape = "Import des factures";
        var modes = await db.ModesPaiement.AsNoTracking().ToListAsync();
        var modeDefaut = modes.FirstOrDefault(m => m.Code == "ESP") ?? modes.First();
        var existants = (await db.Documents.AsNoTracking().Where(d => d.Numero != null).Select(d => new { d.Type, d.Numero, d.Id }).ToListAsync())
            .ToDictionary(d => $"{d.Type}|{d.Numero}", d => d.Id);
        var reglementsNum = (await db.Reglements.AsNoTracking().Select(r => r.Numero).ToListAsync()).ToHashSet();
        var facturesIds = new Dictionary<string, int>();
        var sources = new List<(int DocId, string Origine)>();
        var cacheTiers = new Dictionary<int, Tier>();
        await foreach (var f in src.Factures(p.FacturesDepuis, p.Paiements))
        {
            if (!tiersIds.TryGetValue(f.TiersCle, out var tierId))
            {
                etat.Log($"Facture {f.Numero} ignorée : tiers {f.TiersCle} non repris (cochez « Tiers »).");
                etat.Compter("Factures ignorées (tiers absent)");
                continue;
            }
            var type = f.Avoir ? TypeDocument.Avoir : TypeDocument.Facture;
            var numero = f.Statut == StatutDocument.Brouillon ? null : f.Numero;
            if (numero != null && existants.TryGetValue($"{type}|{numero}", out var deja)) { facturesIds[f.Cle] = deja; etat.Compter("Factures déjà présentes"); continue; }
            if (!cacheTiers.TryGetValue(tierId, out var tier)) cacheTiers[tierId] = tier = await db.Tiers.AsNoTracking().FirstAsync(t => t.Id == tierId);
            var doc = new Document
            {
                Type = type, Statut = f.Statut, Numero = numero, Date = f.Date, DateEcheance = f.Echeance, ReferenceClient = f.ReferenceClient, Notes = f.Notes,
                TierId = tierId, ClientNom = tier.NomComplet, ClientIdentifiant = tier.IdentifiantFiscal, ClientAdresse = tier.AdresseComplete,
                CreePar = utilisateur, CreeLe = DateTime.UtcNow, Objet = $"Repris de {src.Nom}",
                ValideLe = f.Statut == StatutDocument.Brouillon ? null : f.Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            };
            var ordre = 0;
            foreach (var l in f.Lignes)
            {
                var art = l.ArticleCle != null && produitsIds.TryGetValue(l.ArticleCle, out var pa) ? pa : ((int Id, string Code)?)null;
                var brut = Montant.A3(l.Quantite * l.PrixUnitaireHt);
                doc.Lignes.Add(new LigneDocument
                {
                    Ordre = ++ordre, ArticleId = art?.Id, CodeArticle = art?.Code ?? l.Code, Designation = string.IsNullOrWhiteSpace(l.Designation) ? (l.Code ?? "—") : l.Designation.Trim(),
                    Quantite = l.Quantite, PrixUnitaireHt = l.PrixUnitaireHt, RemisePct = l.RemisePct, TauxTvaId = Tva(l.TauxTva), TauxTvaValeur = l.TauxTva,
                    MontantBrut = brut, MontantRemise = Math.Max(0, brut - l.MontantHt), MontantHt = l.MontantHt, MontantTva = l.MontantTva, MontantTtc = l.MontantTtc,
                });
            }
            doc.TotalBrutHt = doc.Lignes.Sum(l => l.MontantBrut);
            doc.TotalRemiseLignes = doc.Lignes.Sum(l => l.MontantRemise);
            doc.TotalHt = f.TotalHt; doc.TotalTva = f.TotalTva; doc.MontantTimbre = f.Timbre; doc.AppliquerTimbre = f.Timbre > 0; doc.TotalTtc = f.TotalTtc;
            var statutOrigine = doc.Statut;
            if (doc.Statut == StatutDocument.Paye) doc.Statut = StatutDocument.Valide;
            db.Documents.Add(doc);
            await db.SaveChangesAsync();
            facturesIds[f.Cle] = doc.Id;
            if (numero != null) existants[$"{type}|{numero}"] = doc.Id;
            if (f.OrigineCle != null) sources.Add((doc.Id, f.OrigineCle));
            etat.Compter(f.Avoir ? "Avoirs créés" : f.Statut == StatutDocument.Brouillon ? "Brouillons de facture créés" : "Factures créées");

            if (p.Paiements && doc.Statut == StatutDocument.Valide && type == TypeDocument.Facture)
            {
                decimal regle = 0;
                foreach (var py in f.Paiements.Where(x => x.Montant > 0))
                {
                    var num = $"{src.Prefixe}-{py.Cle}";
                    if (num.Length > 50) num = num[..50];
                    var reg = db.Reglements.Local.FirstOrDefault(r => r.Numero == num)
                              ?? (reglementsNum.Contains(num) ? await db.Reglements.Include(r => r.Imputations).FirstOrDefaultAsync(r => r.Numero == num) : null);
                    if (reg == null)
                    {
                        reg = new Reglement { Numero = num, TierId = tierId, Date = py.Date, Reference = py.Reference, Notes = $"Repris de {src.Nom}",
                            ModePaiementId = modes.FirstOrDefault(m => m.Code == py.ModeCode)?.Id ?? modeDefaut.Id };
                        db.Reglements.Add(reg); reglementsNum.Add(num);
                        etat.Compter("Règlements créés");
                    }
                    if (reg.Imputations.Any(i => i.FactureId == doc.Id)) continue;
                    var m = Math.Min(py.Montant, doc.TotalTtc - regle);
                    if (m <= 0) continue;
                    reg.Montant += m;
                    reg.Imputations.Add(new Imputation { FactureId = doc.Id, Montant = m, Date = py.Date });
                    regle += m;
                }
                doc.MontantRegle = Math.Min(doc.TotalTtc, regle);
                if (statutOrigine == StatutDocument.Paye && doc.MontantRegle < doc.TotalTtc)
                {
                    etat.Log($"{doc.Numero} : soldée dans {src.Nom} avec {regle:0.000} de paiements sur {doc.TotalTtc:0.000} (avoir ou abandon) : soldée.");
                    doc.MontantRegle = doc.TotalTtc;
                }
                CalculDocument.MajStatutPaiement(doc);
            }
            else if (statutOrigine == StatutDocument.Paye) { doc.MontantRegle = doc.TotalTtc; doc.Statut = StatutDocument.Paye; }
            await db.SaveChangesAsync();
            if (facturesIds.Count % 100 == 0) { db.ChangeTracker.Clear(); etat.Log($"{facturesIds.Count} factures traitées…"); }
        }
        db.ChangeTracker.Clear();
        foreach (var (docId, origine) in sources)
            if (facturesIds.TryGetValue(origine, out var o))
                await db.Documents.Where(d => d.Id == docId).ExecuteUpdateAsync(x => x.SetProperty(d => d.DocumentOrigineId, (int?)o));
        etat.Log($"Pensez à régler la numérotation des factures (Paramétrage › Numérotation) pour poursuivre la suite de {src.Nom} sans doublon.");
    }

    /// <summary>Stocks : un bon de correction par dépôt ramène l'ERP aux quantités d'origine (par lot et n° de série), sans doublon à la relance.</summary>
    async Task ReprendreStocks(ErpDbContext db, IServiceProvider sp, ISourceReprise src, OptionsReprise p, List<(int ArticleId, List<StockSource> Stocks)> stocks,
        Dictionary<string, int> entrepots)
    {
        etat.Etape = "Stocks par dépôt";
        var repli = p.DepotId ?? await db.Depots.Where(d => d.Actif && !d.Virtuel).OrderByDescending(d => d.ParDefaut).Select(d => (int?)d.Id).FirstOrDefaultAsync();
        var ids = stocks.Select(s => s.ArticleId).Distinct().ToList();
        var arts = await db.Articles.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        var actuel = await db.Stocks.AsNoTracking().Where(s => ids.Contains(s.ArticleId))
            .GroupBy(s => new { s.ArticleId, s.DepotId, s.LotId }).Select(g => new { g.Key.ArticleId, g.Key.DepotId, g.Key.LotId, Q = g.Sum(s => s.Quantite) }).ToListAsync();
        var lotsErp = await db.Lots.AsNoTracking().Where(l => ids.Contains(l.ArticleId)).Select(l => new { l.Id, l.ArticleId, l.Numero }).ToListAsync();
        var seriesErp = await db.NumerosSerie.AsNoTracking().Where(s => ids.Contains(s.ArticleId) && s.Statut == StatutSerie.EnStock)
            .Select(s => new { s.ArticleId, s.Numero, s.DepotId }).ToListAsync();
        var lignes = new Dictionary<int, List<LigneBonSaisie>>();
        void Ajouter(int depot, LigneBonSaisie l) { if (!lignes.TryGetValue(depot, out var x)) lignes[depot] = x = new(); x.Add(l); }

        foreach (var (articleId, st) in stocks)
        {
            if (!arts.TryGetValue(articleId, out var a) || !a.Stockable) continue;
            var parDepot = st.GroupBy(s => entrepots.TryGetValue(s.DepotCle, out var d) ? d : repli)
                .Where(g => { if (g.Key == null) etat.Log($"Stock de {a.Code} ignoré : aucun dépôt de repli."); return g.Key != null; })
                .ToDictionary(g => g.Key!.Value, g => (Q: g.Sum(s => s.Quantite), Lots: g.SelectMany(s => s.Lots).ToList()));
            foreach (var d in actuel.Where(x => x.ArticleId == a.Id && x.Q != 0).Select(x => x.DepotId).Distinct()) parDepot.TryAdd(d, (0, []));
            foreach (var (depot, cible) in parDepot)
            {
                LigneBonSaisie L(decimal ecart, int? lotId = null, string? lot = null, DateOnly? exp = null, string? series = null) =>
                    new(a.Id, null, a.Designation, null, Math.Abs(ecart), ecart > 0 ? 1 : -1, null, lotId, lot, exp, series, a.CoutMoyen, 0, 0, null, $"Reprise {src.Nom}");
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
                            etat.Log($"{a.Code} : {src.Nom} ne donne pas le détail des lots ({cible.Q:0.###}) : à saisir par une correction de stock.");
                            etat.Compter("Stocks à saisir à la main");
                            break;
                        }
                        var faits = new HashSet<int>();
                        foreach (var lot in cible.Lots.GroupBy(l => l.Numero))
                        {
                            var lotId = lotsErp.FirstOrDefault(x => x.ArticleId == a.Id && x.Numero == lot.Key)?.Id;
                            var exp = lot.Select(l => l.Expiration).FirstOrDefault(x => x != null);
                            var ecart = lot.Sum(l => l.Quantite) - (lotId == null ? 0 : actuel.Where(x => x.ArticleId == a.Id && x.DepotId == depot && x.LotId == lotId).Sum(x => x.Q));
                            if (lotId != null) faits.Add(lotId.Value);
                            if (ecart == 0) continue;
                            if (lotId == null && a.GereExpiration && exp == null)
                            {
                                etat.Log($"{a.Code} lot {lot.Key} : date d'expiration absente : à saisir à la main.");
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
                        var orig = cible.Lots.Where(l => l.Quantite > 0).Select(l => l.Numero).ToHashSet();
                        if (orig.Count == 0 && cible.Q > 0)
                        {
                            etat.Log($"{a.Code} : {src.Nom} ne donne pas les n° de série ({cible.Q:0.###}) : à saisir par une correction de stock.");
                            etat.Compter("Stocks à saisir à la main");
                            break;
                        }
                        var ici = seriesErp.Where(s => s.ArticleId == a.Id && s.DepotId == depot).Select(s => s.Numero).ToHashSet();
                        var ailleurs = seriesErp.Where(s => s.ArticleId == a.Id && s.DepotId != depot).Select(s => s.Numero).ToHashSet();
                        var entrees = orig.Where(n => !ici.Contains(n) && !ailleurs.Contains(n)).ToList();
                        foreach (var n in orig.Where(ailleurs.Contains)) etat.Log($"{a.Code} n° {n} : en stock dans un autre dépôt de l'ERP : faites un transfert.");
                        var sorties = ici.Where(n => !orig.Contains(n)).ToList();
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
                        $"Reprise {src.Nom}", true, src.Prefixe, $"Stock repris de {src.Nom} (écart avec l'ERP)", paquet.ToList()));
                    try { await bons.Valider(bon.Id); etat.Compter("Lignes de stock ajustées", paquet.Length); }
                    catch (ErreurMetier ex) { etat.Log($"Bon de correction {bon.Id} laissé en brouillon : {ex.Message}"); etat.Compter("Bons de stock à vérifier"); }
                }
                catch (ErreurMetier ex) { etat.Log($"Stock du dépôt #{depot} non repris : {ex.Message}"); }
                db.ChangeTracker.Clear();
            }
        if (lignes.Count == 0) etat.Log($"Stocks : déjà identiques à {src.Nom}.");
    }
    /// <summary>Mode de paiement par code ; créé s'il manque (bon d'achat, ticket restaurant, carte prépayée…).</summary>
    async Task<int> Mode(ErpDbContext db, List<ModePaiement> modes, string code, string libelle)
    {
        var m = modes.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
        if (m != null) return m.Id;
        m = new ModePaiement { Code = code, Libelle = libelle };
        db.ModesPaiement.Add(m);
        await db.SaveChangesAsync();
        modes.Add(m);
        etat.Log($"Mode de paiement « {libelle} » ({code}) créé.");
        return m.Id;
    }

    /// <summary>Article de repli pour les lignes dont l'article d'origine n'est pas repris (ou supprimé).</summary>
    async Task<(int Id, string Code)> ArticleDivers(ErpDbContext db, ISourceReprise src, Dictionary<string, (int Id, string Code)> produits)
    {
        var code = $"{src.Prefixe}-DIVERS";
        if (produits.TryGetValue("#divers", out var d)) return d;
        var id = await db.Articles.Where(a => a.Code == code).Select(a => (int?)a.Id).FirstOrDefaultAsync();
        if (id == null)
        {
            var tva = await db.TauxTva.OrderByDescending(t => t.ParDefaut).Select(t => t.Id).FirstAsync();
            var a = new Article { Code = code, Designation = $"Article divers (reprise {src.Nom})", Type = TypeArticle.Prestation, GereStock = false, TauxTvaId = tva, Actif = false };
            db.Articles.Add(a);
            await db.SaveChangesAsync();
            id = a.Id;
            etat.Log($"Article {code} créé pour les lignes dont l'article n'existe plus dans {src.Nom}.");
        }
        return produits["#divers"] = (id.Value, code);
    }

    /// <summary>
    /// Tickets de caisse : historiques, sans mouvement de stock ni de caisse (le stock est repris à part) ; numéro conservé
    /// (préfixé), lignes, remises et paiements par mode. Relançable : un ticket de même numéro n'est pas recréé.
    /// </summary>
    async Task ReprendreTickets(ErpDbContext db, ISourceReprise src, ISourceRepriseEtendue sx, OptionsReprise p, Dictionary<string, int> tiersIds,
        Dictionary<string, (int Id, string Code)> produits, Dictionary<string, int> entrepots, string? utilisateur)
    {
        etat.Etape = "Import des tickets de caisse";
        var repli = p.DepotId ?? await db.Depots.Where(d => d.Actif && !d.Virtuel).OrderByDescending(d => d.ParDefaut).Select(d => (int?)d.Id).FirstOrDefaultAsync()
            ?? throw new ErreurMetier("Aucun dépôt : créez-en un ou cochez « Dépôts » pour reprendre les tickets.");
        var modes = await db.ModesPaiement.ToListAsync();
        var prefixe = src.Prefixe + "-";
        var existants = (await db.TicketsPos.AsNoTracking().Where(t => t.Numero.StartsWith(prefixe)).Select(t => t.Numero).ToListAsync()).ToHashSet();
        var n = 0;
        await foreach (var t in sx.Tickets(p.TicketsDepuis))
        {
            var numero = (prefixe + t.Numero).Length > 50 ? (prefixe + t.Numero)[..50] : prefixe + t.Numero;
            if (!existants.Add(numero)) { etat.Compter("Tickets déjà présents"); continue; }
            var ticket = new TicketPos
            {
                Numero = numero, Date = DateOnly.FromDateTime(t.DateHeure), DateHeure = DateTime.SpecifyKind(t.DateHeure, DateTimeKind.Local).ToUniversalTime(),
                DepotId = t.DepotCle != null && entrepots.TryGetValue(t.DepotCle, out var d) ? d : repli,
                TierId = t.TiersCle != null && tiersIds.TryGetValue(t.TiersCle, out var ti) ? ti : null,
                ClientNom = string.IsNullOrWhiteSpace(t.ClientNom) ? "Client comptoir" : t.ClientNom.Trim(),
                Statut = t.Annule ? StatutTicket.Annule : StatutTicket.Valide, AnnuleLe = t.Annule ? t.DateHeure.ToUniversalTime() : null,
                MotifAnnulation = t.Annule ? $"Annulé dans {src.Nom}" : null,
                TotalHt = t.TotalHt, TotalTva = t.TotalTva, TotalRemise = t.TotalRemise, TotalTtc = t.TotalTtc, MontantRecu = t.MontantRecu, MontantRendu = t.MontantRendu,
                Utilisateur = t.Utilisateur ?? utilisateur, Notes = $"Repris de {src.Nom}",
            };
            var ordre = 0;
            foreach (var l in t.Lignes)
            {
                var art = l.ArticleCle != null && produits.TryGetValue(l.ArticleCle, out var pa) ? pa : await ArticleDivers(db, src, produits);
                ticket.Lignes.Add(new LigneTicket
                {
                    Ordre = ++ordre, ArticleId = art.Id, Code = art.Code, Designation = string.IsNullOrWhiteSpace(l.Designation) ? l.Code : l.Designation.Trim(),
                    Quantite = l.Quantite, PrixUnitaireTtc = l.PrixUnitaireTtc, RemisePct = l.RemisePct, TauxTva = l.TauxTva,
                    MontantRemise = Math.Max(0, Montant.A3(l.Quantite * l.PrixUnitaireTtc) - l.MontantTtc),
                    MontantHt = l.MontantHt, MontantTva = l.MontantTva, MontantTtc = l.MontantTtc, CoutUnitaire = l.CoutUnitaire,
                });
            }
            foreach (var py in t.Paiements.Where(x => x.Montant != 0))
                ticket.Paiements.Add(new PaiementTicket { ModePaiementId = await Mode(db, modes, py.ModeCode, py.ModeLibelle), Montant = py.Montant, Reference = py.Reference });
            db.TicketsPos.Add(ticket);
            etat.Compter(t.Annule ? "Tickets annulés repris" : "Tickets créés");
            if (++n % 500 == 0)
            {
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();
                modes = await db.ModesPaiement.ToListAsync();
                etat.Log($"{n} tickets repris…");
            }
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        etat.Log($"{n} tickets de caisse repris de {src.Nom} (historique : sans mouvement de stock ni de caisse).");
    }

    /// <summary>
    /// Factures et avoirs fournisseurs : enregistrés validés (ou annulés), lignes et totaux d'origine, sans mouvement de stock ;
    /// le montant déjà réglé dans la source est repris comme réglé. Relançable : même numéro interne = déjà présente.
    /// </summary>
    async Task ReprendreAchats(ErpDbContext db, ISourceReprise src, ISourceRepriseEtendue sx, OptionsReprise p, Dictionary<string, int> tiersIds,
        Dictionary<string, (int Id, string Code)> produits, string? utilisateur)
    {
        etat.Etape = "Import des factures fournisseurs";
        var existants = (await db.FacturesAchat.AsNoTracking().Where(f => f.Numero != null).Select(f => f.Numero!).ToListAsync()).ToHashSet();
        var n = 0;
        await foreach (var f in sx.FacturesAchat(p.FacturesDepuis))
        {
            if (!tiersIds.TryGetValue(f.FournisseurCle, out var frs))
            {
                etat.Log($"Facture fournisseur {f.Numero} ignorée : fournisseur {f.FournisseurCle} non repris (cochez « Tiers »).");
                etat.Compter("Factures fournisseurs ignorées (fournisseur absent)");
                continue;
            }
            var numero = f.Numero.Length > 50 ? f.Numero[..50] : f.Numero;
            if (!existants.Add(numero)) { etat.Compter("Factures fournisseurs déjà présentes"); continue; }
            var fa = new FactureAchat
            {
                EstAvoir = f.Avoir, Numero = numero, NumeroFournisseur = string.IsNullOrWhiteSpace(f.NumeroFournisseur) ? numero : f.NumeroFournisseur.Trim(),
                FournisseurId = frs, Date = f.Date, DateReception = f.Date, DateEcheance = f.Echeance, MontantTimbre = f.Timbre,
                TotalHt = f.TotalHt, TotalTva = f.TotalTva, TotalTtc = f.TotalTtc, AjusterCouts = false, CreePar = utilisateur,
                Notes = string.Join(" — ", new[] { $"Reprise {src.Nom}", f.Notes }.Where(x => !string.IsNullOrWhiteSpace(x))),
                MontantRegle = f.Annulee ? 0 : Math.Min(f.TotalTtc, Math.Max(0, f.MontantRegle)),
            };
            fa.Statut = f.Annulee ? StatutFactureAchat.Annulee : fa.MontantRegle >= fa.TotalTtc - 0.001m && fa.TotalTtc > 0 ? StatutFactureAchat.Payee
                : fa.MontantRegle > 0 ? StatutFactureAchat.PayeePartiel : StatutFactureAchat.Validee;
            var ordre = 0;
            foreach (var l in f.Lignes)
                fa.Lignes.Add(new LigneFactureAchat
                {
                    Ordre = ++ordre, ArticleId = l.ArticleCle != null && produits.TryGetValue(l.ArticleCle, out var pa) ? pa.Id : null,
                    Designation = string.IsNullOrWhiteSpace(l.Designation) ? "—" : l.Designation.Trim(), Quantite = l.Quantite, PrixUnitaireHt = l.PrixUnitaireHt,
                    RemisePct = l.RemisePct, TauxTvaValeur = l.TauxTva, CoutReception = l.PrixUnitaireHt, MontantHt = l.MontantHt, MontantTva = l.MontantTva,
                });
            db.FacturesAchat.Add(fa);
            etat.Compter(f.Avoir ? "Avoirs fournisseurs créés" : "Factures fournisseurs créées");
            if (++n % 200 == 0) { await db.SaveChangesAsync(); db.ChangeTracker.Clear(); etat.Log($"{n} factures fournisseurs reprises…"); }
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        etat.Log($"{n} factures et avoirs fournisseurs repris de {src.Nom} (sans mouvement de stock : les quantités viennent de la reprise des stocks).");
    }
}
