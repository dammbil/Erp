using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Erp.Core.Domain;
using Erp.Core.Services;

namespace Erp.Api.Services.Reprise;

public record ConnexionOdoo(string Url, string Base, string Utilisateur, string MotDePasse);

/// <summary>
/// Client en lecture seule de l'API externe d'Odoo (JSON-RPC, versions 13 à 18) : authenticate puis search_read.
/// Le mot de passe peut être une clé API (Préférences › Sécurité du compte). Aucune écriture dans Odoo.
/// </summary>
public class OdooClient(HttpClient http)
{
    string _url = "", _base = "", _mdp = "";
    int _uid;
    readonly Dictionary<string, HashSet<string>> _champs = new();
    public string? Version { get; private set; }

    public async Task Connecter(ConnexionOdoo c)
    {
        var url = c.Url.Trim().TrimEnd('/');
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https"))
            throw new ErreurMetier("Adresse Odoo invalide (ex. https://societe.odoo.com).");
        if (string.IsNullOrWhiteSpace(c.Base) || string.IsNullOrWhiteSpace(c.Utilisateur) || string.IsNullOrWhiteSpace(c.MotDePasse))
            throw new ErreurMetier("Base de données, utilisateur et mot de passe (ou clé API) d'Odoo obligatoires.");
        _url = url; _base = c.Base.Trim(); _mdp = c.MotDePasse;
        http.Timeout = TimeSpan.FromMinutes(3);
        var v = await Appel("common", "version");
        Version = v.TryGetProperty("server_version", out var sv) ? sv.GetString() : null;
        var uid = await Appel("common", "authenticate", _base, c.Utilisateur.Trim(), _mdp, new Dictionary<string, object>());
        if (uid.ValueKind != JsonValueKind.Number) throw new ErreurMetier("Odoo refuse la connexion : vérifiez la base, l'utilisateur et le mot de passe ou la clé API.");
        _uid = uid.GetInt32();
    }

    async Task<JsonElement> Appel(string service, string methode, params object[] args)
    {
        HttpResponseMessage r;
        try
        {
            r = await http.PostAsJsonAsync($"{_url}/jsonrpc", new { jsonrpc = "2.0", method = "call", id = 1, @params = new { service, method = methode, args } });
        }
        catch (Exception ex) { throw new ErreurMetier($"Odoo injoignable : {ex.Message}"); }
        if (!r.IsSuccessStatusCode) throw new ErreurMetier($"Odoo a répondu HTTP {(int)r.StatusCode} : l'adresse est-elle celle d'Odoo (sans /web) ?");
        JsonElement js;
        try { js = JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.Clone(); }
        catch { throw new ErreurMetier("Réponse Odoo illisible : vérifiez l'adresse."); }
        if (js.TryGetProperty("error", out var err))
        {
            var msg = err.TryGetProperty("data", out var d) && d.TryGetProperty("message", out var m) ? m.GetString() : err.GetRawText();
            throw new ErreurMetier($"Odoo : {msg}");
        }
        return js.GetProperty("result");
    }

    public Task<JsonElement> Executer(string modele, string methode, object[] args, object? kw = null) =>
        Appel("object", "execute_kw", _base, _uid, _mdp, modele, methode, args, kw ?? new Dictionary<string, object>());

    /// <summary>Champs existants d'un modèle (les noms changent selon la version d'Odoo).</summary>
    public async Task<HashSet<string>> Champs(string modele)
    {
        if (_champs.TryGetValue(modele, out var c)) return c;
        try
        {
            var r = await Executer(modele, "fields_get", [], new { attributes = new[] { "type" } });
            c = r.EnumerateObject().Select(p => p.Name).ToHashSet();
        }
        catch (ErreurMetier) { c = new(); }
        return _champs[modele] = c;
    }

    public async Task<bool> Existe(string modele) => (await Champs(modele)).Count > 0;

    public async Task<int> Compter(string modele, object[] domaine) => (await Executer(modele, "search_count", [domaine])).GetInt32();

    /// <summary>Lecture paginée (search_read) des seuls champs présents dans cette version.</summary>
    public async IAsyncEnumerable<JsonElement> Lire(string modele, object[] domaine, IEnumerable<string> champs, int lot = 500, bool inactifs = false)
    {
        var dispo = await Champs(modele);
        var f = champs.Where(dispo.Contains).Distinct().ToArray();
        for (var offset = 0; ; offset += lot)
        {
            var r = await Executer(modele, "search_read", [domaine], new Dictionary<string, object>
            {
                ["fields"] = f, ["limit"] = lot, ["offset"] = offset, ["order"] = "id",
                ["context"] = new Dictionary<string, object> { ["active_test"] = !inactifs, ["lang"] = "fr_FR" }
            });
            var n = 0;
            foreach (var e in r.EnumerateArray()) { n++; yield return e; }
            if (n < lot) yield break;
        }
    }

    public async Task<List<JsonElement>> LireIds(string modele, IEnumerable<int> ids, IEnumerable<string> champs)
    {
        var res = new List<JsonElement>();
        foreach (var paquet in ids.Distinct().Chunk(400))
            await foreach (var e in Lire(modele, [new object[] { "id", "in", paquet }], champs, 1000, true)) res.Add(e);
        return res;
    }
}

static class OdooJson
{
    public static string? S(this JsonElement e, string n)
    {
        if (!e.TryGetProperty(n, out var v)) return null;
        var s = v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null };
        return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }
    public static decimal D(this JsonElement e, string n) =>
        e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal()
        : decimal.TryParse(e.S(n), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;
    public static bool B(this JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;
    /// <summary>Many2one : [id, "nom"] ou false.</summary>
    public static int? Id(this JsonElement e, string n) =>
        e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() > 0 ? v[0].GetInt32()
        : e.TryGetProperty(n, out v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
    public static string? Nom(this JsonElement e, string n) =>
        e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() > 1 ? v[1].GetString() : null;
    public static List<int> Ids(this JsonElement e, string n) =>
        e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Number).Select(x => x.GetInt32()).ToList() : new();
    public static DateOnly? Date(this JsonElement e, string n) =>
        e.S(n) is { Length: >= 10 } s && DateOnly.TryParseExact(s[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
}

/// <summary>
/// Odoo → modèle neutre : partenaires (res.partner, contacts, comptes bancaires), entrepôts (stock.warehouse), articles (product.product,
/// taxes de vente, suivi lot / série, quantités stock.quant par entrepôt et par lot), factures et avoirs clients (account.move) avec lignes
/// et paiements (invoice_payments_widget).
/// </summary>
public class SourceOdoo(OdooClient odoo, ConnexionOdoo connexion) : ISourceReprise
{
    public string Nom => "Odoo";
    public string Prefixe => "ODOO";
    bool _connecte;
    async Task Connecter() { if (_connecte) return; await odoo.Connecter(connexion); _connecte = true; }

    public async Task<object> Tester()
    {
        await Connecter();
        async Task<string> N(string modele, object[] dom) { try { return (await odoo.Existe(modele)) ? $"{await odoo.Compter(modele, dom)}" : "module absent"; } catch (ErreurMetier ex) { return ex.Message; } }
        var factures = await odoo.Existe("account.move") ? await N("account.move", [new object[] { "move_type", "in", new[] { "out_invoice", "out_refund" } }]) : "module Facturation absent";
        return new
        {
            version = odoo.Version,
            tiers = await N("res.partner", [new object[] { "parent_id", "=", false }]),
            produits = await N("product.product", []),
            entrepots = await N("stock.warehouse", []),
            factures,
        };
    }

    static string? CodeMode(string? texte)
    {
        var t = (texte ?? "").ToLowerInvariant();
        return t.Contains("esp") || t.Contains("cash") || t.Contains("caisse") ? "ESP"
            : t.Contains("chè") || t.Contains("che") || t.Contains("check") || t.Contains("chq") ? "CHQ"
            : t.Contains("trait") || t.Contains("effet") || t.Contains("lcr") ? "TRA"
            : t.Contains("carte") || t.Contains("card") ? "CB" : "VIR";
    }

    static string? Rib(string? compte)
    {
        var c = (compte ?? "").Replace(" ", "").ToUpperInvariant();
        if (c.StartsWith("TN") && c.Length == 24) c = c[4..];
        return c.Length == 20 && c.All(char.IsDigit) ? c : null;
    }

    public async IAsyncEnumerable<TiersSource> Tiers(bool details)
    {
        await Connecter();
        var champs = await odoo.Champs("res.partner");
        // Comptes bancaires et contacts lus d'un coup, rattachés à leur société
        var ribs = new Dictionary<int, List<RibSource>>();
        var contacts = new Dictionary<int, List<ContactSource>>();
        if (details)
        {
            if (await odoo.Existe("res.partner.bank"))
                await foreach (var b in odoo.Lire("res.partner.bank", [], ["partner_id", "acc_number", "bank_id", "acc_holder_name"]))
                    if (b.Id("partner_id") is { } pid && Rib(b.S("acc_number")) is { } rib)
                        (ribs.TryGetValue(pid, out var l) ? l : ribs[pid] = new()).Add(new RibSource(rib, b.S("acc_holder_name"), b.Nom("bank_id")));
            await foreach (var c in odoo.Lire("res.partner", [new object[] { "parent_id", "!=", false }], ["parent_id", "name", "function", "phone", "mobile", "email"]))
                if (c.Id("parent_id") is { } pid && c.S("name") is { } nom)
                    (contacts.TryGetValue(pid, out var l) ? l : contacts[pid] = new()).Add(new ContactSource(nom, c.S("function"), c.S("phone") ?? c.S("mobile"), c.S("email")));
        }
        await foreach (var e in odoo.Lire("res.partner", [new object[] { "parent_id", "=", false }],
            ["name", "ref", "vat", "company_registry", "street", "street2", "zip", "city", "country_code", "country_id", "phone", "mobile", "email",
             "is_company", "customer_rank", "supplier_rank", "customer", "supplier", "active", "comment"], 500, inactifs: true))
        {
            var id = e.GetProperty("id").GetInt32();
            var client = champs.Contains("customer_rank") ? e.D("customer_rank") > 0 : e.B("customer");
            var fournisseur = champs.Contains("supplier_rank") ? e.D("supplier_rank") > 0 : e.B("supplier");
            var pays = e.S("country_code") ?? (e.Nom("country_id") is { } pn && pn.StartsWith("Tunis", StringComparison.OrdinalIgnoreCase) ? "TN" : null);
            yield return new TiersSource($"{id}", e.S("ref") ?? $"ODOO{id}", e.S("name") ?? $"Partenaire Odoo {id}", client, fournisseur, !client && !fournisseur,
                [e.S("vat"), e.S("company_registry")], e.S("company_registry"),
                string.Join(", ", new[] { e.S("street"), e.S("street2") }.Where(x => x != null)) is { Length: > 0 } adr ? adr : null,
                e.S("zip"), e.S("city"), pays?.ToUpperInvariant(), e.S("phone"), e.S("mobile"), e.S("email"), !e.TryGetProperty("active", out var a) || a.ValueKind != JsonValueKind.False,
                e.S("comment") is { } note ? DolibarrMapping.HtmlVersTexte(note) : null, !e.B("is_company"),
                ribs.GetValueOrDefault(id) ?? new(), contacts.GetValueOrDefault(id) ?? new());
        }
    }

    public async IAsyncEnumerable<DepotSource> Depots()
    {
        await Connecter();
        if (!await odoo.Existe("stock.warehouse")) yield break;
        await foreach (var e in odoo.Lire("stock.warehouse", [], ["name", "code", "active", "partner_id"], 200, inactifs: true))
            yield return new DepotSource($"{e.GetProperty("id").GetInt32()}", e.S("code") ?? e.S("name") ?? "ODOO", e.S("name") ?? e.S("code") ?? "Entrepôt",
                e.Nom("partner_id"), !e.TryGetProperty("active", out var a) || a.ValueKind != JsonValueKind.False);
    }

    public async IAsyncEnumerable<ArticleSource> Articles(bool stocks)
    {
        await Connecter();
        // Taxes : pourcentage des taxes de vente
        var taxes = new Dictionary<int, decimal>();
        if (await odoo.Existe("account.tax"))
            await foreach (var t in odoo.Lire("account.tax", [], ["amount", "amount_type", "type_tax_use"], 500, true))
                if (t.S("amount_type") is null or "percent" or "division") taxes[t.GetProperty("id").GetInt32()] = t.D("amount");
        // Stocks par entrepôt et par lot
        var parProduit = new Dictionary<int, List<StockSource>>();
        if (stocks && await odoo.Existe("stock.quant"))
        {
            var entrepotDe = new Dictionary<int, string>();
            await foreach (var l in odoo.Lire("stock.location", [new object[] { "usage", "=", "internal" }], ["warehouse_id"], 1000, true))
                if (l.Id("warehouse_id") is { } w) entrepotDe[l.GetProperty("id").GetInt32()] = $"{w}";
            var modeleLot = await odoo.Existe("stock.lot") ? "stock.lot" : "stock.production.lot";
            var quants = new List<JsonElement>();
            await foreach (var q in odoo.Lire("stock.quant", [new object[] { "location_id.usage", "=", "internal" }], ["product_id", "location_id", "quantity", "lot_id"], 2000)) quants.Add(q);
            var expirations = new Dictionary<int, DateOnly?>();
            var lotIds = quants.Select(q => q.Id("lot_id")).Where(x => x != null).Select(x => x!.Value).ToList();
            if (lotIds.Count > 0 && await odoo.Existe(modeleLot))
                foreach (var l in await odoo.LireIds(modeleLot, lotIds, ["expiration_date", "life_date", "use_date"]))
                    expirations[l.GetProperty("id").GetInt32()] = l.Date("expiration_date") ?? l.Date("life_date") ?? l.Date("use_date");
            foreach (var g in quants.Where(q => q.Id("product_id") != null).GroupBy(q => q.Id("product_id")!.Value))
                parProduit[g.Key] = g.GroupBy(q => entrepotDe.GetValueOrDefault(q.Id("location_id") ?? 0) ?? "")
                    .Select(w => new StockSource(w.Key, w.Sum(q => q.D("quantity")),
                        w.Where(q => q.Id("lot_id") != null).GroupBy(q => (Id: q.Id("lot_id")!.Value, Nom: q.Nom("lot_id") ?? "")).Select(l =>
                            new LotSource(l.Key.Nom, l.Sum(q => q.D("quantity")), expirations.GetValueOrDefault(l.Key.Id))).ToList())).ToList();
        }
        var champs = await odoo.Champs("product.product");
        await foreach (var e in odoo.Lire("product.product", [], ["default_code", "name", "display_name", "type", "detailed_type", "is_storable", "barcode", "list_price",
            "standard_price", "taxes_id", "tracking", "active", "description_sale"], 500, inactifs: true))
        {
            var id = e.GetProperty("id").GetInt32();
            var type = e.S("detailed_type") ?? e.S("type");
            var stockable = champs.Contains("is_storable") ? e.B("is_storable") : type == "product";
            var service = type == "service";
            var nom = e.S("display_name") ?? e.S("name") ?? "";
            if (e.S("default_code") is { } code0 && nom.StartsWith($"[{code0}] ")) nom = nom[(code0.Length + 3)..];
            var tva = e.Ids("taxes_id").Select(t => taxes.TryGetValue(t, out var v) ? v : (decimal?)null).FirstOrDefault(v => v != null);
            yield return new ArticleSource($"{id}", e.S("default_code") ?? $"ODOO{id}", nom, service || (!stockable && type != "consu" && type != "product"),
                e.S("barcode"), e.D("list_price"), e.D("standard_price"), e.D("standard_price"), tva,
                e.S("tracking") switch { "lot" => TypeSuivi.Lot, "serial" => TypeSuivi.Serie, _ => TypeSuivi.Aucun },
                !e.TryGetProperty("active", out var a) || a.ValueKind != JsonValueKind.False, e.S("description_sale"),
                stockable ? parProduit.GetValueOrDefault(id) ?? new() : new());
        }
    }

    public async IAsyncEnumerable<FactureSource> Factures(DateOnly? depuis, bool paiements)
    {
        await Connecter();
        if (!await odoo.Existe("account.move")) throw new ErreurMetier("Odoo : module Facturation (account) absent.");
        var champsMove = await odoo.Champs("account.move");
        var champType = champsMove.Contains("move_type") ? "move_type" : "type";
        var taxes = new Dictionary<int, decimal>();
        await foreach (var t in odoo.Lire("account.tax", [], ["amount", "amount_type"], 500, true)) taxes[t.GetProperty("id").GetInt32()] = t.D("amount");
        var domaine = new List<object> { new object[] { champType, "in", new[] { "out_invoice", "out_refund" } } };
        if (depuis != null) domaine.Add(new object[] { "invoice_date", ">=", depuis.Value.ToString("yyyy-MM-dd") });
        var champsLigne = await odoo.Champs("account.move.line");
        var lot = new List<JsonElement>();
        await foreach (var e in odoo.Lire("account.move", domaine.ToArray(), [champType, "name", "state", "invoice_date", "date", "invoice_date_due", "partner_id",
            "commercial_partner_id", "ref", "narration", "amount_untaxed", "amount_tax", "amount_total", "amount_residual", "payment_state", "invoice_payment_state",
            "reversed_entry_id", "invoice_line_ids", "invoice_payments_widget"], 200))
        {
            lot.Add(e);
            if (lot.Count < 200) continue;
            foreach (var f in await Convertir(lot, champType, champsLigne, taxes, paiements)) yield return f;
            lot.Clear();
        }
        foreach (var f in await Convertir(lot, champType, champsLigne, taxes, paiements)) yield return f;
    }

    async Task<List<FactureSource>> Convertir(List<JsonElement> moves, string champType, HashSet<string> champsLigne, Dictionary<int, decimal> taxes, bool paiements)
    {
        var res = new List<FactureSource>();
        if (moves.Count == 0) return res;
        var lignes = (await odoo.LireIds("account.move.line", moves.SelectMany(m => m.Ids("invoice_line_ids")),
                ["move_id", "product_id", "name", "quantity", "price_unit", "discount", "price_subtotal", "price_total", "tax_ids", "display_type", "exclude_from_invoice_tab", "sequence"]))
            .Where(l => (!l.TryGetProperty("display_type", out var dt) || dt.ValueKind is JsonValueKind.False or JsonValueKind.Null || dt.GetString() == "product")
                        && !l.B("exclude_from_invoice_tab"))
            .GroupBy(l => l.Id("move_id") ?? 0).ToDictionary(g => g.Key, g => g.OrderBy(l => l.D("sequence")).ThenBy(l => l.GetProperty("id").GetInt32()).ToList());
        foreach (var m in moves)
        {
            var id = m.GetProperty("id").GetInt32();
            var avoir = m.S(champType) == "out_refund";
            var etatPaiement = m.S("payment_state") ?? m.S("invoice_payment_state");
            var statut = m.S("state") switch
            {
                "draft" => StatutDocument.Brouillon, "cancel" => StatutDocument.Annule,
                _ => etatPaiement is "paid" or "in_payment" or "reversed" ? StatutDocument.Paye : StatutDocument.Valide
            };
            var ls = lignes.GetValueOrDefault(id) ?? new();
            var lf = ls.Select(l =>
            {
                var taux = l.Ids("tax_ids").Sum(t => taxes.GetValueOrDefault(t));
                var ht = Math.Abs(l.D("price_subtotal"));
                var ttc = Math.Abs(l.D("price_total"));
                return new LigneFactureSource(l.Id("product_id") is { } p ? $"{p}" : null, null, l.S("name") ?? l.Nom("product_id") ?? "—", Math.Abs(l.D("quantity")),
                    Math.Abs(l.D("price_unit")), l.D("discount"), taux, ht, Math.Max(0, ttc - ht), ttc);
            }).ToList();
            var ht = Math.Abs(m.D("amount_untaxed"));
            var tva = Math.Abs(m.D("amount_tax"));
            var ttc = Math.Abs(m.D("amount_total"));
            var pays = new List<PaiementSource>();
            if (paiements && statut is StatutDocument.Valide or StatutDocument.Paye && !avoir)
                foreach (var w in Widget(m))
                {
                    var montant = w.D("amount");
                    if (montant <= 0) continue;
                    var cle = w.S("account_payment_id") is { } pid ? $"P{pid}" : $"M{w.S("move_id") ?? w.S("name")}-{w.S("date")}";
                    pays.Add(new PaiementSource(cle, w.Date("date") ?? m.Date("invoice_date") ?? DateOnly.FromDateTime(DateTime.Today), montant,
                        CodeMode(w.S("payment_method_name") ?? w.S("journal_name")), w.S("ref") ?? w.S("name")));
                }
            res.Add(new FactureSource($"{id}", m.S("name") is { } n && n != "/" ? n : null, avoir, statut,
                m.Date("invoice_date") ?? m.Date("date") ?? DateOnly.FromDateTime(DateTime.Today), m.Date("invoice_date_due"),
                $"{m.Id("commercial_partner_id") ?? m.Id("partner_id")}", m.S("ref"), m.S("narration") is { } nar ? DolibarrMapping.HtmlVersTexte(nar) : null,
                lf, ht, tva, Math.Max(0, Math.Round(ttc - ht - tva, 3)), ttc, pays, m.Id("reversed_entry_id") is { } o ? $"{o}" : null));
        }
        return res;
    }

    /// <summary>Paiements rapprochés de la facture : invoice_payments_widget (texte JSON jusqu'à la v16, objet ensuite).</summary>
    static IEnumerable<JsonElement> Widget(JsonElement m)
    {
        if (!m.TryGetProperty("invoice_payments_widget", out var w)) return [];
        if (w.ValueKind == JsonValueKind.String)
        {
            try { w = JsonDocument.Parse(w.GetString()!).RootElement.Clone(); } catch { return []; }
        }
        return w.ValueKind == JsonValueKind.Object && w.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.Array ? c.EnumerateArray().ToList() : [];
    }
}
