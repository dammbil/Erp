using System.Globalization;
using System.Text.Json;
using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>
/// Lecture des objets renvoyés par l'API REST de Dolibarr (v14 à v20) et conversion vers le modèle de l'ERP.
/// Dolibarr renvoie la plupart des nombres sous forme de chaînes, parfois null ou "" : tout est lu avec tolérance.
/// </summary>
public static class DolibarrMapping
{
    public static string? Str(this JsonElement e, string nom)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(nom, out var v)) return null;
        var s = v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            JsonValueKind.True => "1",
            JsonValueKind.False => "0",
            _ => null
        };
        s = s?.Trim();
        return string.IsNullOrEmpty(s) ? null : s;
    }

    public static decimal Dec(this JsonElement e, string nom) =>
        decimal.TryParse(e.Str(nom)?.Replace(",", "."), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;

    public static int Int(this JsonElement e, string nom) => (int)e.Dec(nom);

    /// <summary>Date Dolibarr : horodatage Unix (secondes) ou texte AAAA-MM-JJ.</summary>
    public static DateOnly? Date(this JsonElement e, string nom)
    {
        var s = e.Str(nom);
        if (s == null) return null;
        if (long.TryParse(s, out var ts) && ts > 0)
            return DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(ts).ToOffset(TimeSpan.FromHours(1)).DateTime);
        return DateOnly.TryParse(s.Length >= 10 ? s[..10] : s, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    public static IEnumerable<JsonElement> Tableau(this JsonElement e, string nom) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];

    /// <summary>
    /// Tiers Dolibarr → fiche tiers (sans identifiant base). En Tunisie, Dolibarr range le matricule fiscal dans
    /// « Id. prof. 2 » (Id. prof. 1 = registre de commerce) ; on cherche le premier matricule valide parmi idprof2, idprof1, tva_intra.
    /// </summary>
    public static Tier Tiers(JsonElement e)
    {
        var client = e.Int("client");          // 0 aucun, 1 client, 2 prospect, 3 client + prospect
        var fournisseur = e.Int("fournisseur") == 1;
        var t = new Tier
        {
            EstClient = client is 1 or 3,
            EstProspect = client is 2 or 3,
            EstFournisseur = fournisseur,
            RaisonSociale = e.Str("name") ?? e.Str("nom") ?? $"Tiers Dolibarr {e.Str("id")}",
            NomCommercial = e.Str("name_alias"),
            Adresse = e.Str("address"),
            CodePostal = e.Str("zip"),
            Ville = e.Str("town"),
            Gouvernorat = e.Str("state"),
            Pays = (e.Str("country_code") ?? "TN").ToUpperInvariant(),
            Telephone = e.Str("phone"),
            Mobile = e.Str("phone_mobile"),
            Email = e.Str("email"),
            RemisePct = e.Dec("remise_percent"),
            PlafondEncours = e.Dec("outstanding_limit"),
            Actif = e.Str("status") != "0",
            Notes = e.Str("note_private"),
        };
        if (!t.EstClient && !t.EstProspect && !t.EstFournisseur) t.EstProspect = true;
        t.Code = (t.EstClient || t.EstProspect ? e.Str("code_client") : null) ?? e.Str("code_fournisseur") ?? e.Str("code_client") ?? $"DOL{e.Str("id")}";

        var mf = new[] { e.Str("idprof2"), e.Str("idprof1"), e.Str("tva_intra") }.FirstOrDefault(Validateurs.MatriculeFiscalValide);
        var particulier = e.Str("typent_code") == "TE_PRIVATE";
        if (mf != null)
        {
            t.TypeIdentifiant = TypeIdentifiant.MatriculeFiscal;
            t.MatriculeFiscal = Validateurs.NormaliserMatriculeFiscal(mf);
        }
        else
        {
            var autre = new[] { e.Str("idprof2"), e.Str("idprof1"), e.Str("tva_intra") }.FirstOrDefault(x => x != null);
            t.TypeIdentifiant = particulier && autre != null && autre.All(char.IsDigit) && autre.Length == 8 ? TypeIdentifiant.Cin : TypeIdentifiant.Autre;
            t.Identifiant = autre;
        }
        var rc = e.Str("idprof1");
        if (rc != null && rc != mf) t.RegistreCommerce = rc;
        if (t.Pays != "TN") t.FactureElectronique = false;
        return t;
    }

    public static Contact Contact(JsonElement e) => new()
    {
        Civilite = e.Str("civility_code"),
        Nom = string.Join(" ", new[] { e.Str("firstname"), e.Str("lastname") }.Where(x => x != null)) is { Length: > 0 } n ? n : "Contact",
        Fonction = e.Str("poste"),
        Telephone = e.Str("phone_pro") ?? e.Str("phone_mobile") ?? e.Str("phone_perso"),
        Email = e.Str("email"),
    };

    /// <summary>RIB tunisien (20 chiffres) depuis les champs du compte Dolibarr ou depuis l'IBAN TN.</summary>
    public static string? Rib(JsonElement e)
    {
        var parts = string.Concat(new[] { e.Str("code_banque"), e.Str("code_guichet"), e.Str("number"), e.Str("cle_rib") }.Where(x => x != null));
        var chiffres = new string(parts.Where(char.IsDigit).ToArray());
        if (chiffres.Length == 20) return chiffres;
        var iban = (e.Str("iban") ?? e.Str("iban_prefix") ?? "").Replace(" ", "").ToUpperInvariant();
        if (iban.StartsWith("TN") && iban.Length == 24 && iban[4..].All(char.IsDigit)) return iban[4..];
        return null;
    }

    /// <summary>Produit ou service Dolibarr → article (TVA et famille résolues par l'appelant).</summary>
    public static Article Article(JsonElement e)
    {
        var service = e.Str("type") == "1";
        var batch = e.Int("status_batch");     // 0 non, 1 lot, 2 n° de série
        var a = new Article
        {
            Code = (e.Str("ref") ?? $"DOL{e.Str("id")}").Trim(),
            Designation = e.Str("label") ?? e.Str("ref") ?? "",
            Description = e.Str("description"),
            Type = service ? TypeArticle.Prestation : TypeArticle.Article,
            GereStock = !service,
            CodeBarre = e.Str("barcode"),
            PrixVenteHt = e.Dec("price"),
            PrixVenteMinHt = e.Dec("price_min"),
            PrixAchatHt = e.Dec("cost_price"),
            CoutMoyen = e.Dec("pmp"),
            DernierPrixAchat = e.Dec("cost_price"),
            StockMin = e.Dec("seuil_stock_alerte"),
            StockMax = e.Dec("desiredstock"),
            Suivi = service ? TypeSuivi.Aucun : batch switch { 1 => TypeSuivi.Lot, 2 => TypeSuivi.Serie, _ => TypeSuivi.Aucun },
            Actif = e.Str("status") != "0" || e.Str("status_buy") == "1",
        };
        if (a.StockMax > 0 && a.StockMin > a.StockMax) a.StockMax = a.StockMin;
        return a;
    }

    /// <summary>
    /// Entrepôt Dolibarr → dépôt. Le « Réf. » Dolibarr (nom court, ex. « Entrepôt principal ») devient le libellé ;
    /// le code est tiré de la réf. (majuscules, lettres et chiffres, 20 caractères au plus).
    /// </summary>
    public static Depot Depot(JsonElement e)
    {
        var reference = e.Str("ref") ?? e.Str("label") ?? e.Str("libelle") ?? $"Entrepôt {e.Str("id")}";
        var adresse = string.Join(", ", new[] { e.Str("address"), string.Join(" ", new[] { e.Str("zip"), e.Str("town") }.Where(x => x != null)) }
            .Where(x => !string.IsNullOrWhiteSpace(x)));
        var lieu = e.Str("lieu");
        return new Depot
        {
            Code = CodeDepuis(reference, $"DOL{e.Str("id")}"),
            Libelle = reference,
            Adresse = string.IsNullOrWhiteSpace(adresse) ? lieu : lieu != null && lieu != reference ? $"{lieu} — {adresse}" : adresse,
            Actif = (e.Str("statut") ?? e.Str("status")) != "0",
        };
    }

    /// <summary>Code court : sans accents, majuscules, lettres / chiffres / tiret, 20 caractères.</summary>
    public static string CodeDepuis(string texte, string sinon)
    {
        var norm = texte.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder();
        foreach (var ch in norm)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsAsciiLetterOrDigit(ch)) sb.Append(char.ToUpperInvariant(ch));
            else if ((ch is ' ' or '-' or '_' or '.') && sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        var code = sb.ToString().Trim('-');
        if (code.Length > 20) code = code[..20].TrimEnd('-');
        return code.Length == 0 ? sinon : code;
    }

    public record LotDolibarr(string Numero, decimal Quantite, DateOnly? Expiration, DateOnly? Fabrication);
    public record StockEntrepot(string EntrepotId, decimal Quantite, List<LotDolibarr> Lots);

    /// <summary>
    /// Stock d'un produit par entrepôt : « stock_warehouse » d'un produit lu avec includestockdata=1, ou « stock_warehouses »
    /// de GET products/{id}/stock. Lots / n° de série dans « detail_batch » quand Dolibarr les fournit.
    /// </summary>
    public static List<StockEntrepot> Stocks(JsonElement e)
    {
        var res = new List<StockEntrepot>();
        foreach (var nom in new[] { "stock_warehouse", "stock_warehouses" })
        {
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(nom, out var sw)) continue;
            foreach (var (cle, v) in Elements(sw))
            {
                var id = v.Str("fk_entrepot") ?? v.Str("warehouse_id") ?? cle;
                if (id == null) continue;
                var lots = new List<LotDolibarr>();
                if (v.ValueKind == JsonValueKind.Object && v.TryGetProperty("detail_batch", out var db))
                    foreach (var (cleLot, b) in Elements(db))
                    {
                        var num = b.Str("batch") ?? cleLot;
                        var q = b.Dec("qty");
                        if (num != null && q != 0) lots.Add(new LotDolibarr(num.Trim(), q, b.Date("eatby") ?? b.Date("eatby_date"), b.Date("sellby") ?? b.Date("sellby_date")));
                    }
                res.Add(new StockEntrepot(id, v.Dec("real"), lots));
            }
            if (res.Count > 0) break;
        }
        return res;
    }

    /// <summary>Objet (clé → valeur) ou tableau d'objets.</summary>
    static IEnumerable<(string? Cle, JsonElement Valeur)> Elements(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => e.EnumerateObject().Select(p => ((string?)p.Name, p.Value)),
        JsonValueKind.Array => e.EnumerateArray().Select(v => ((string?)null, v)),
        _ => []
    };

    /// <summary>Type de facture Dolibarr : 0 standard, 1 remplacement, 2 avoir, 3 acompte, 4 situation.</summary>
    public static TypeDocument TypeFacture(JsonElement e) => e.Int("type") == 2 ? TypeDocument.Avoir : TypeDocument.Facture;

    /// <summary>Statut Dolibarr : 0 brouillon, 1 validée, 2 payée / classée, 3 abandonnée.</summary>
    public static StatutDocument StatutFacture(JsonElement e) => (e.Str("status") ?? e.Str("statut")) switch
    {
        "0" => StatutDocument.Brouillon,
        "2" => StatutDocument.Paye,
        "3" => StatutDocument.Annule,
        _ => StatutDocument.Valide,
    };

    /// <summary>
    /// Facture Dolibarr → document avec lignes et totaux repris tels quels (montants de la facture légale, avoirs en positif).
    /// <paramref name="tva"/> donne l'identifiant du taux de TVA, <paramref name="article"/> l'article de l'ERP d'un produit Dolibarr.
    /// </summary>
    public static Document Facture(JsonElement e, Func<decimal, int?> tva, Func<string?, (int Id, string Code)?> article)
    {
        var d = new Document
        {
            Type = TypeFacture(e),
            Statut = StatutFacture(e),
            Date = e.Date("date") ?? e.Date("datef") ?? DateOnly.FromDateTime(DateTime.Today),
            DateEcheance = e.Date("date_lim_reglement"),
            ReferenceClient = e.Str("ref_client"),
            Notes = e.Str("note_public"),
            CreeLe = DateTime.UtcNow,
        };
        d.Numero = d.Statut == StatutDocument.Brouillon ? null : e.Str("ref");
        var ordre = 0;
        foreach (var l in e.Tableau("lines"))
        {
            var taux = e.Str("type") == "2" ? Math.Abs(l.Dec("tva_tx")) : l.Dec("tva_tx");
            var qte = Math.Abs(l.Dec("qty"));
            var pu = Math.Abs(l.Dec("subprice"));
            var art = article(l.Str("fk_product"));
            var lib = l.Str("product_label") ?? l.Str("label") ?? l.Str("libelle");
            var desc = l.Str("desc") ?? l.Str("description");
            var designation = string.Join("\n", new[] { lib, desc }.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct());
            var brut = Montant.A3(qte * pu);
            var ht = Math.Abs(l.Dec("total_ht"));
            d.Lignes.Add(new LigneDocument
            {
                Ordre = ++ordre,
                ArticleId = art?.Id,
                CodeArticle = art?.Code ?? l.Str("product_ref") ?? l.Str("ref"),
                Designation = string.IsNullOrWhiteSpace(designation) ? (l.Str("product_ref") ?? "—") : HtmlVersTexte(designation),
                Quantite = qte,
                PrixUnitaireHt = pu,
                RemisePct = l.Dec("remise_percent"),
                TauxTvaId = tva(taux),
                TauxTvaValeur = taux,
                MontantBrut = brut,
                MontantRemise = Math.Max(0, brut - ht),
                MontantHt = ht,
                MontantTva = Math.Abs(l.Dec("total_tva")),
                MontantTtc = Math.Abs(l.Dec("total_ttc")),
            });
        }
        d.TotalBrutHt = d.Lignes.Sum(l => l.MontantBrut);
        d.TotalRemiseLignes = d.Lignes.Sum(l => l.MontantRemise);
        d.TotalHt = Math.Abs(e.Dec("total_ht"));
        d.TotalTva = Math.Abs(e.Dec("total_tva"));
        d.MontantTimbre = Math.Abs(e.Dec("revenuestamp"));
        d.AppliquerTimbre = d.MontantTimbre > 0;
        d.TotalTtc = Math.Abs(e.Dec("total_ttc"));
        // Dolibarr inclut le timbre fiscal dans total_ttc depuis la v12 ; s'il ne l'inclut pas, on l'ajoute
        if (d.MontantTimbre > 0 && Math.Abs(d.TotalHt + d.TotalTva - d.TotalTtc) < 0.0005m) d.TotalTtc += d.MontantTimbre;
        return d;
    }

    /// <summary>
    /// Facture fournisseur Dolibarr (supplierinvoices) → facture d'achat : réf. Dolibarr = numéro interne, réf. fournisseur, type
    /// (2 = avoir), statut (0 brouillon, 1 validée, 2 payée, 3 abandonnée), lignes et totaux tels quels (avoirs en positif).
    /// Le timbre est repris de revenuestamp, sinon de l'écart TTC − HT − TVA. Le montant réglé est fixé ensuite (paiements).
    /// </summary>
    public static FactureAchat FactureFournisseur(JsonElement e, Func<string?, int?> article)
    {
        var statut = e.Str("status") ?? e.Str("statut");
        var f = new FactureAchat
        {
            EstAvoir = e.Int("type") == 2,
            Numero = statut == "0" ? null : e.Str("ref"),
            NumeroFournisseur = e.Str("ref_supplier") ?? e.Str("ref") ?? "",
            Date = e.Date("date") ?? e.Date("datef") ?? DateOnly.FromDateTime(DateTime.Today),
            DateEcheance = e.Date("date_echeance") ?? e.Date("date_lim_reglement"),
            AjusterCouts = false,
            Statut = statut switch
            {
                "0" => StatutFactureAchat.Brouillon,
                "3" => StatutFactureAchat.Annulee,
                _ => e.Str("paye") == "1" || statut == "2" ? StatutFactureAchat.Payee : StatutFactureAchat.Validee,
            },
        };
        f.DateReception = f.Date;
        if (f.NumeroFournisseur.Length > 100) f.NumeroFournisseur = f.NumeroFournisseur[..100];
        var ordre = 0;
        foreach (var l in e.Tableau("lines"))
        {
            var lib = l.Str("product_label") ?? l.Str("label") ?? l.Str("libelle");
            var desc = l.Str("description") ?? l.Str("desc");
            var designation = string.Join("\n", new[] { lib, desc }.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct());
            var pu = Math.Abs(l.Dec("subprice") != 0 ? l.Dec("subprice") : l.Dec("pu_ht"));
            f.Lignes.Add(new LigneFactureAchat
            {
                Ordre = ++ordre,
                ArticleId = article(l.Str("fk_product")),
                Designation = string.IsNullOrWhiteSpace(designation) ? (l.Str("product_ref") ?? l.Str("ref") ?? "—") : HtmlVersTexte(designation),
                Quantite = Math.Abs(l.Dec("qty")),
                PrixUnitaireHt = pu,
                CoutReception = pu,
                RemisePct = l.Dec("remise_percent"),
                TauxTvaValeur = Math.Abs(l.Dec("tva_tx")),
                MontantHt = Math.Abs(l.Dec("total_ht")),
                MontantTva = Math.Abs(l.Dec("total_tva")),
            });
        }
        f.TotalHt = Math.Abs(e.Dec("total_ht"));
        f.TotalTva = Math.Abs(e.Dec("total_tva"));
        f.TotalTtc = Math.Abs(e.Dec("total_ttc"));
        var timbre = Math.Abs(e.Dec("revenuestamp"));
        if (timbre > 0 && Math.Abs(f.TotalHt + f.TotalTva - f.TotalTtc) < 0.0005m) f.TotalTtc += timbre;
        else if (timbre == 0) timbre = Math.Max(0, Montant.A3(f.TotalTtc - f.TotalHt - f.TotalTva));
        f.MontantTimbre = timbre;
        f.Notes = e.Str("note_public") is { } n ? HtmlVersTexte(n) : null;
        return f;
    }

    /// <summary>Les descriptions Dolibarr peuvent contenir du HTML (éditeur riche).</summary>
    public static string HtmlVersTexte(string s)
    {
        if (!s.Contains('<') && !s.Contains('&')) return s.Trim();
        s = System.Text.RegularExpressions.Regex.Replace(s, @"<\s*br\s*/?>|</p>|</div>|</li>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        s = System.Text.RegularExpressions.Regex.Replace(s, "<[^>]+>", "");
        s = System.Net.WebUtility.HtmlDecode(s);
        return System.Text.RegularExpressions.Regex.Replace(s, @"\n{3,}", "\n\n").Trim();
    }

    /// <summary>Correspondance des codes de mode de paiement Dolibarr avec ceux de l'ERP.</summary>
    public static string CodeModePaiement(string? dolibarr) => (dolibarr ?? "").ToUpperInvariant() switch
    {
        "LIQ" => "ESP",
        "CHQ" => "CHQ",
        "VIR" or "PRE" => "VIR",
        "LCR" or "TRA" => "TRA",
        "CB" => "CB",
        var x => x,
    };
}
