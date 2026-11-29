using System.Data.Common;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.Data.SqlClient;

namespace Erp.Api.Services.Reprise;

/// <summary>Connexion à la base SQL Server d'une société Sage 100 (Gestion commerciale, versions SQL : i7, 100c, 100cloud).</summary>
public record ConnexionSage(string Serveur, string Base, string Utilisateur, string MotDePasse, bool Chiffrer = false);

/// <summary>
/// Sage 100 Gestion commerciale → modèle neutre, en lecture seule (requêtes SELECT) :
/// tiers F_COMPTET (+ F_BANQUET, F_CONTACTT), dépôts F_DEPOT, articles F_ARTICLE (+ F_ARTSTOCK, F_LOTSERIE),
/// factures de vente F_DOCENTETE / F_DOCLIGNE (types 6 et 7, retours et avoirs), échéances F_DOCREGL,
/// règlements F_CREGLEMENT / F_REGLECH. Les colonnes absentes d'une version sont ignorées.
/// </summary>
public class SourceSage(ConnexionSage c) : ISourceReprise
{
    public string Nom => "Sage 100";
    public string Prefixe => "SAGE";
    HashSet<string>? _colonnes;

    string Chaine()
    {
        if (string.IsNullOrWhiteSpace(c.Serveur) || string.IsNullOrWhiteSpace(c.Base) || string.IsNullOrWhiteSpace(c.Utilisateur))
            throw new ErreurMetier("Serveur SQL, base de la société et utilisateur SQL obligatoires.");
        return new SqlConnectionStringBuilder
        {
            DataSource = c.Serveur.Trim(), InitialCatalog = c.Base.Trim(), UserID = c.Utilisateur.Trim(), Password = c.MotDePasse,
            TrustServerCertificate = true, Encrypt = c.Chiffrer ? SqlConnectionEncryptOption.Mandatory : SqlConnectionEncryptOption.Optional,
            ApplicationIntent = ApplicationIntent.ReadOnly, ConnectTimeout = 20, ApplicationName = "ERP - reprise Sage (lecture seule)"
        }.ConnectionString;
    }

    async Task<DbConnection> Ouvrir()
    {
        var cn = new SqlConnection(Chaine());
        try { await cn.OpenAsync(); }
        catch (Exception ex) { await cn.DisposeAsync(); throw new ErreurMetier($"SQL Server injoignable ou accès refusé : {ex.Message}"); }
        return cn;
    }

    /// <summary>Lignes d'une requête, colonnes par nom (insensible à la casse).</summary>
    async IAsyncEnumerable<Dictionary<string, object?>> Lire(string sql)
    {
        await using var cn = await Ouvrir();
        await using var cmd = cn.CreateCommand();
        cmd.CommandText = sql;
        cmd.CommandTimeout = 600;
        DbDataReader r;
        try { r = await cmd.ExecuteReaderAsync(); }
        catch (Exception ex) { throw new ErreurMetier($"Sage : lecture impossible ({ex.Message}). La base est-elle bien celle d'une société Sage 100 Gestion commerciale ?"); }
        await using (r)
            while (await r.ReadAsync())
            {
                var d = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < r.FieldCount; i++) d[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
                yield return d;
            }
    }

    async Task<bool> Colonne(string table, string colonne)
    {
        if (_colonnes == null)
        {
            _colonnes = new(StringComparer.OrdinalIgnoreCase);
            await foreach (var x in Lire("SELECT TABLE_NAME, COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME LIKE 'F[_]%' OR TABLE_NAME LIKE 'P[_]%'"))
                _colonnes.Add($"{x["TABLE_NAME"]}.{x["COLUMN_NAME"]}");
        }
        return _colonnes.Contains($"{table}.{colonne}");
    }
    Task<bool> Table(string table) => Colonne(table, table switch
    {
        "F_COMPTET" or "F_BANQUET" or "F_CONTACTT" => "CT_Num", "F_DEPOT" => "DE_No", "F_ARTICLE" or "F_ARTSTOCK" or "F_LOTSERIE" => "AR_Ref",
        "F_DOCENTETE" or "F_DOCLIGNE" or "F_DOCREGL" => "DO_Piece", "F_CREGLEMENT" => "RG_No", "F_REGLECH" => "RG_No", "P_REGLEMENT" => "R_Intitule", _ => "?"
    });

    static string? S(Dictionary<string, object?> d, string n) => d.TryGetValue(n, out var v) && v != null && v.ToString()!.Trim() is { Length: > 0 } s ? s : null;
    static decimal D(Dictionary<string, object?> d, string n) => d.TryGetValue(n, out var v) && v != null ? Convert.ToDecimal(v) : 0;
    static int I(Dictionary<string, object?> d, string n) => (int)D(d, n);
    static DateOnly? Dt(Dictionary<string, object?> d, string n) =>
        d.TryGetValue(n, out var v) && v is DateTime t && t.Year > 1900 ? DateOnly.FromDateTime(t) : null;

    public async Task<object> Tester()
    {
        async Task<string> N(string table, string sql) => await Table(table) ? $"{(await Compter(sql))}" : "table absente";
        string? version = null;
        await foreach (var v in Lire("SELECT @@VERSION AS V")) version = S(v, "V")?.Split('\n')[0];
        return new
        {
            version,
            tiers = await N("F_COMPTET", "SELECT COUNT(*) N FROM F_COMPTET WHERE CT_Type IN (0, 1)"),
            produits = await N("F_ARTICLE", "SELECT COUNT(*) N FROM F_ARTICLE"),
            entrepots = await N("F_DEPOT", "SELECT COUNT(*) N FROM F_DEPOT"),
            factures = await N("F_DOCENTETE", "SELECT COUNT(*) N FROM F_DOCENTETE WHERE DO_Domaine = 0 AND DO_Type IN (6, 7)"),
        };
    }

    async Task<int> Compter(string sql) { await foreach (var x in Lire(sql)) return I(x, "N"); return 0; }

    static string? Rib(Dictionary<string, object?> b)
    {
        var parts = string.Concat(new[] { S(b, "BT_Banque"), S(b, "BT_Guichet"), S(b, "BT_Compte"), S(b, "BT_Cle") }.Where(x => x != null));
        var chiffres = new string(parts.Where(char.IsDigit).ToArray());
        if (chiffres.Length == 20) return chiffres;
        var iban = (S(b, "BT_IBAN") ?? "").Replace(" ", "").ToUpperInvariant();
        return iban.StartsWith("TN") && iban.Length == 24 && iban[4..].All(char.IsDigit) ? iban[4..] : null;
    }

    static string Pays(string? p) => p == null || p.StartsWith("Tun", StringComparison.OrdinalIgnoreCase) || p.Equals("TN", StringComparison.OrdinalIgnoreCase) ? "TN"
        : p.Length == 2 ? p.ToUpperInvariant() : p.StartsWith("Fr", StringComparison.OrdinalIgnoreCase) ? "FR" : p.StartsWith("Alg", StringComparison.OrdinalIgnoreCase) ? "DZ"
        : p.StartsWith("Lib", StringComparison.OrdinalIgnoreCase) ? "LY" : p.StartsWith("Ma", StringComparison.OrdinalIgnoreCase) ? "MA" : "TN";

    public async IAsyncEnumerable<TiersSource> Tiers(bool details)
    {
        var ribs = new Dictionary<string, List<RibSource>>(StringComparer.OrdinalIgnoreCase);
        var contacts = new Dictionary<string, List<ContactSource>>(StringComparer.OrdinalIgnoreCase);
        if (details && await Table("F_BANQUET"))
            await foreach (var b in Lire("SELECT * FROM F_BANQUET"))
                if (S(b, "CT_Num") is { } ct && Rib(b) is { } rib)
                    (ribs.TryGetValue(ct, out var l) ? l : ribs[ct] = new()).Add(new RibSource(rib, null, S(b, "BT_Intitule")));
        if (details && await Table("F_CONTACTT"))
            await foreach (var x in Lire("SELECT * FROM F_CONTACTT"))
                if (S(x, "CT_Num") is { } ct)
                {
                    var nom = string.Join(" ", new[] { S(x, "CT_Prenom"), S(x, "CT_Nom") }.Where(v => v != null));
                    if (nom.Length > 0)
                        (contacts.TryGetValue(ct, out var l) ? l : contacts[ct] = new()).Add(new ContactSource(nom, S(x, "CT_Fonction"),
                            S(x, "CT_Telephone") ?? S(x, "CT_TelPortable"), S(x, "CT_EMail")));
                }
        await foreach (var x in Lire("SELECT * FROM F_COMPTET WHERE CT_Type IN (0, 1) ORDER BY CT_Num"))
        {
            var code = S(x, "CT_Num")!;
            var type = I(x, "CT_Type");
            yield return new TiersSource(code, code, S(x, "CT_Intitule") ?? code, type == 0, type == 1, false,
                [S(x, "CT_Identifiant"), S(x, "CT_Siret"), S(x, "CT_Ape")], S(x, "CT_Siret"),
                string.Join(", ", new[] { S(x, "CT_Adresse"), S(x, "CT_Complement") }.Where(v => v != null)) is { Length: > 0 } adr ? adr : null,
                S(x, "CT_CodePostal"), S(x, "CT_Ville"), Pays(S(x, "CT_Pays")), S(x, "CT_Telephone"), null,
                S(x, "CT_EMail"), I(x, "CT_Sommeil") == 0, S(x, "CT_Commentaire"), S(x, "CT_Qualite")?.StartsWith("Part", StringComparison.OrdinalIgnoreCase) == true,
                ribs.GetValueOrDefault(code) ?? new(), contacts.GetValueOrDefault(code) ?? new());
        }
    }

    public async IAsyncEnumerable<DepotSource> Depots()
    {
        if (!await Table("F_DEPOT")) yield break;
        await foreach (var x in Lire("SELECT * FROM F_DEPOT ORDER BY DE_No"))
        {
            var lib = S(x, "DE_Intitule") ?? $"Dépôt {S(x, "DE_No")}";
            var adr = string.Join(", ", new[] { S(x, "DE_Adresse"), string.Join(" ", new[] { S(x, "DE_CodePostal"), S(x, "DE_Ville") }.Where(v => v != null)) }
                .Where(v => !string.IsNullOrWhiteSpace(v)));
            yield return new DepotSource(S(x, "DE_No")!, S(x, "DE_Code") ?? lib, lib, adr.Length > 0 ? adr : null, true);
        }
    }

    public async IAsyncEnumerable<ArticleSource> Articles(bool stocks)
    {
        // Taux de TVA le plus fréquent de chaque article dans les ventes (Sage le déduit de la catégorie comptable)
        var tva = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        if (await Colonne("F_DOCLIGNE", "DL_Taxe1"))
        {
            var filtreType = await Colonne("F_DOCLIGNE", "DL_TypeTaux1") ? " AND DL_TypeTaux1 = 0" : "";
            await foreach (var x in Lire($"SELECT AR_Ref, DL_Taxe1, COUNT(*) N FROM F_DOCLIGNE WHERE DO_Domaine = 0 AND AR_Ref IS NOT NULL{filtreType} GROUP BY AR_Ref, DL_Taxe1 ORDER BY AR_Ref, COUNT(*) DESC"))
                if (S(x, "AR_Ref") is { } r) tva.TryAdd(r, D(x, "DL_Taxe1"));
        }
        var cmup = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var parArticle = new Dictionary<string, List<StockSource>>(StringComparer.OrdinalIgnoreCase);
        if (await Table("F_ARTSTOCK"))
        {
            var lots = new Dictionary<(string, string), List<LotSource>>();
            if (stocks && await Table("F_LOTSERIE"))
            {
                var colRestant = await Colonne("F_LOTSERIE", "LS_QteRestant") ? "LS_QteRestant" : "LS_Qte";
                await foreach (var x in Lire($"SELECT AR_Ref, DE_No, LS_NoSerie, {colRestant} AS Q, LS_Peremption FROM F_LOTSERIE WHERE {colRestant} > 0"))
                    if (S(x, "AR_Ref") is { } r && S(x, "LS_NoSerie") is { } num)
                    {
                        var k = (r.ToUpperInvariant(), S(x, "DE_No") ?? "");
                        (lots.TryGetValue(k, out var l) ? l : lots[k] = new()).Add(new LotSource(num, D(x, "Q"), Dt(x, "LS_Peremption")));
                    }
            }
            await foreach (var x in Lire("SELECT AR_Ref, DE_No, AS_QteSto, AS_MontSto FROM F_ARTSTOCK"))
            {
                if (S(x, "AR_Ref") is not { } r) continue;
                var q = D(x, "AS_QteSto");
                if (stocks)
                    (parArticle.TryGetValue(r, out var l) ? l : parArticle[r] = new()).Add(new StockSource(S(x, "DE_No") ?? "", q,
                        lots.GetValueOrDefault((r.ToUpperInvariant(), S(x, "DE_No") ?? "")) ?? new()));
            }
            await foreach (var x in Lire("SELECT AR_Ref, SUM(AS_QteSto) Q, SUM(AS_MontSto) M FROM F_ARTSTOCK GROUP BY AR_Ref HAVING SUM(AS_QteSto) > 0"))
                if (S(x, "AR_Ref") is { } r) cmup[r] = Math.Round(D(x, "M") / D(x, "Q"), 3);
        }
        await foreach (var x in Lire("SELECT * FROM F_ARTICLE ORDER BY AR_Ref"))
        {
            var r = S(x, "AR_Ref")!;
            var suivi = I(x, "AR_SuiviStock");     // 0 aucun, 1 sérialisé, 2 CMUP, 3 FIFO, 4 LIFO, 5 par lot
            yield return new ArticleSource(r, r, S(x, "AR_Design") ?? r, suivi == 0, S(x, "AR_CodeBarre"), D(x, "AR_PrixVen"), D(x, "AR_PrixAch"),
                cmup.GetValueOrDefault(r), tva.TryGetValue(r, out var t) ? t : null,
                suivi switch { 1 => TypeSuivi.Serie, 5 => TypeSuivi.Lot, _ => TypeSuivi.Aucun }, I(x, "AR_Sommeil") == 0, S(x, "AR_Langue1"),
                suivi == 0 ? new() : parArticle.GetValueOrDefault(r) ?? new());
        }
    }

    static string CodeMode(string? intitule)
    {
        var t = (intitule ?? "").ToLowerInvariant();
        return t.Contains("esp") || t.Contains("caisse") ? "ESP" : t.Contains("chè") || t.Contains("che") || t.Contains("chq") ? "CHQ"
            : t.Contains("trait") || t.Contains("effet") || t.Contains("lcr") || t.Contains("lettre") ? "TRA" : t.Contains("carte") || t.Contains("cb") ? "CB" : "VIR";
    }

    public async IAsyncEnumerable<FactureSource> Factures(DateOnly? depuis, bool paiements)
    {
        if (!await Table("F_DOCENTETE")) throw new ErreurMetier("Sage : table F_DOCENTETE absente (la base est-elle celle de la Gestion commerciale ?).");
        var filtre = depuis != null ? $" AND DO_Date >= '{depuis:yyyy-MM-dd}'" : "";
        // Lignes, échéances et règlements lus d'avance pour les factures de la période
        var lignes = new Dictionary<string, List<Dictionary<string, object?>>>(StringComparer.OrdinalIgnoreCase);
        await foreach (var l in Lire($"SELECT L.* FROM F_DOCLIGNE L WHERE L.DO_Domaine = 0 AND L.DO_Type IN (6, 7)" +
                                     (depuis != null ? $" AND L.DO_Piece IN (SELECT DO_Piece FROM F_DOCENTETE WHERE DO_Domaine = 0 AND DO_Type IN (6, 7){filtre})" : "") +
                                     " ORDER BY L.DO_Piece, L.DL_Ligne"))
            (lignes.TryGetValue(S(l, "DO_Piece")!, out var x) ? x : lignes[S(l, "DO_Piece")!] = new()).Add(l);
        var echeances = new Dictionary<string, DateOnly>(StringComparer.OrdinalIgnoreCase);
        if (await Table("F_DOCREGL"))
            await foreach (var e in Lire("SELECT DO_Piece, MAX(DR_Date) D FROM F_DOCREGL WHERE DO_Domaine = 0 AND DO_Type IN (6, 7) GROUP BY DO_Piece"))
                if (Dt(e, "D") is { } d) echeances[S(e, "DO_Piece")!] = d;
        var regs = new Dictionary<string, List<PaiementSource>>(StringComparer.OrdinalIgnoreCase);
        if (paiements && await Table("F_REGLECH") && await Table("F_CREGLEMENT"))
        {
            var modes = new Dictionary<int, string>();
            if (await Table("P_REGLEMENT"))
                try
                {
                    var i = 0;
                    await foreach (var m in Lire("SELECT R_Intitule FROM P_REGLEMENT ORDER BY cbIndice")) modes[++i] = CodeMode(S(m, "R_Intitule"));
                }
                catch (ErreurMetier) { }
            var colMode = await Colonne("F_CREGLEMENT", "N_Reglement") ? ", R.N_Reglement" : "";
            await foreach (var p in Lire($"SELECT E.DO_Piece, E.RC_Montant, R.RG_No, R.RG_Date, R.RG_Reference, R.RG_Libelle{colMode} FROM F_REGLECH E " +
                                         "JOIN F_CREGLEMENT R ON R.RG_No = E.RG_No WHERE E.DO_Domaine = 0 AND E.DO_Type IN (6, 7)"))
                (regs.TryGetValue(S(p, "DO_Piece")!, out var l) ? l : regs[S(p, "DO_Piece")!] = new()).Add(new PaiementSource(S(p, "RG_No")!,
                    Dt(p, "RG_Date") ?? DateOnly.FromDateTime(DateTime.Today), D(p, "RC_Montant"),
                    modes.GetValueOrDefault(I(p, "N_Reglement"), CodeMode(S(p, "RG_Libelle"))), S(p, "RG_Reference")));
        }
        var colTtc = await Colonne("F_DOCENTETE", "DO_TotalTTC");
        var colHt = await Colonne("F_DOCENTETE", "DO_TotalHT");
        await foreach (var x in Lire($"SELECT * FROM F_DOCENTETE WHERE DO_Domaine = 0 AND DO_Type IN (6, 7){filtre} ORDER BY DO_Date, DO_Piece"))
        {
            var piece = S(x, "DO_Piece")!;
            var avoir = I(x, "DO_Provenance") is 1 or 2;
            var ls = (lignes.GetValueOrDefault(piece) ?? new()).Select(l =>
            {
                var ht = Math.Abs(D(l, "DL_MontantHT"));
                var ttc = Math.Abs(D(l, "DL_MontantTTC"));
                var remise = I(l, "DL_Remise01REM_Type") == 1 ? D(l, "DL_Remise01REM_Valeur") : 0;
                var taux = I(l, "DL_TypeTaux1") == 0 ? D(l, "DL_Taxe1") : (ht > 0 ? Math.Round((ttc - ht) / ht * 100, 2) : 0);
                return new LigneFactureSource(S(l, "AR_Ref"), S(l, "AR_Ref"), S(l, "DL_Design") ?? S(l, "AR_Ref") ?? "—", Math.Abs(D(l, "DL_Qte")),
                    Math.Abs(D(l, "DL_PrixUnitaire")), remise, taux, ht, Math.Max(0, ttc - ht), ttc);
            }).Where(l => l.Quantite != 0 || l.MontantHt != 0).ToList();
            var totalHt = colHt ? Math.Abs(D(x, "DO_TotalHT")) : ls.Sum(l => l.MontantHt);
            var totalTva = ls.Sum(l => l.MontantTva);
            var totalTtc = colTtc ? Math.Abs(D(x, "DO_TotalTTC")) : ls.Sum(l => l.MontantTtc);
            var timbre = Math.Max(0, Math.Round(totalTtc - totalHt - totalTva, 3));
            if (timbre > 50) { totalTva += timbre; timbre = 0; }    // écart non lié au timbre : rattaché à la TVA (taxes annexes)
            var pays = regs.GetValueOrDefault(piece) ?? new();
            var paye = !avoir && pays.Sum(p => p.Montant) >= totalTtc - 0.001m && totalTtc > 0;
            yield return new FactureSource(piece, piece, avoir, paye ? StatutDocument.Paye : StatutDocument.Valide,
                Dt(x, "DO_Date") ?? DateOnly.FromDateTime(DateTime.Today), echeances.TryGetValue(piece, out var ech) ? ech : null, S(x, "DO_Tiers") ?? "",
                S(x, "DO_Ref"), null, ls, totalHt, totalTva, timbre, totalTtc, pays, null);
        }
    }
}
