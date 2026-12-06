using System.Data.Common;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.Data.SqlClient;

namespace Erp.Api.Services.Reprise;

/// <summary>Connexion à la base SQL Server d'ASM (gestion commerciale et caisse de supérette, ex. base « superette2026 »).</summary>
public record ConnexionAsm(string Serveur, string Base, string Utilisateur, string MotDePasse, bool Chiffrer = false);

/// <summary>
/// ASM → modèle neutre de reprise, en lecture seule (requêtes SELECT) :
/// clients <c>client</c> et fournisseurs <c>fournisseur</c> ; dépôts <c>station</c> ; familles <c>famille</c> (famille parente) ;
/// articles <c>article</c> (+ <c>Unite_article</c> pour le prix de vente TTC, <c>marque</c>, <c>article_code_bar</c>) ;
/// stocks <c>StockCalculee</c> par station (sinon <c>article.ART_QteStock</c>) ;
/// factures clients <c>facture</c> / <c>ligne_facture</c>, avoirs <c>avoir_facture</c> / <c>LigneAvoir</c>, règlements
/// <c>Reglement</c> / <c>ReglementPiece</c> ; tickets de caisse <c>Ticket</c> / <c>LigneTicket</c> / <c>ReglementCaisse</c> ;
/// factures fournisseurs <c>facture</c> de type fournisseur et bons d'entrée sur facture <c>bon_entree</c> / <c>ligne_bon_entree</c>,
/// avoirs fournisseurs <c>Avoir_Fournisseur</c>. Les colonnes ou tables absentes d'une version sont ignorées.
/// </summary>
public class SourceAsm(ConnexionAsm c) : ISourceReprise, ISourceRepriseEtendue
{
    public string Nom => "ASM";
    public string Prefixe => "ASM";
    public const string ClientDivers = "C:#DIVERS";
    HashSet<string>? _colonnes;
    HashSet<string>? _codesClients;

    string Chaine()
    {
        if (string.IsNullOrWhiteSpace(c.Serveur) || string.IsNullOrWhiteSpace(c.Base) || string.IsNullOrWhiteSpace(c.Utilisateur))
            throw new ErreurMetier("Serveur SQL, base ASM et utilisateur SQL obligatoires.");
        return new SqlConnectionStringBuilder
        {
            DataSource = c.Serveur.Trim(), InitialCatalog = c.Base.Trim(), UserID = c.Utilisateur.Trim(), Password = c.MotDePasse,
            TrustServerCertificate = true, Encrypt = c.Chiffrer ? SqlConnectionEncryptOption.Mandatory : SqlConnectionEncryptOption.Optional,
            ApplicationIntent = ApplicationIntent.ReadOnly, ConnectTimeout = 20, ApplicationName = "ERP - reprise ASM (lecture seule)"
        }.ConnectionString;
    }

    async Task<DbConnection> Ouvrir()
    {
        var cn = new SqlConnection(Chaine());
        try { await cn.OpenAsync(); }
        catch (Exception ex) { await cn.DisposeAsync(); throw new ErreurMetier($"SQL Server injoignable ou accès refusé : {ex.Message}"); }
        return cn;
    }

    async IAsyncEnumerable<Dictionary<string, object?>> Lire(string sql)
    {
        await using var cn = await Ouvrir();
        await using var cmd = cn.CreateCommand();
        cmd.CommandText = sql;
        cmd.CommandTimeout = 900;
        DbDataReader r;
        try { r = await cmd.ExecuteReaderAsync(); }
        catch (Exception ex) { throw new ErreurMetier($"ASM : lecture impossible ({ex.Message}). La base est-elle bien celle d'ASM ?"); }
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
            await foreach (var x in Lire("SELECT TABLE_NAME, COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = 'dbo'"))
                _colonnes.Add($"{x["TABLE_NAME"]}.{x["COLUMN_NAME"]}");
        }
        return _colonnes.Contains($"{table}.{colonne}");
    }
    async Task<bool> Table(string table)
    {
        await Colonne(table, "");
        return _colonnes!.Any(k => k.StartsWith(table + ".", StringComparison.OrdinalIgnoreCase));
    }

    static string? S(Dictionary<string, object?> d, string n) => d.TryGetValue(n, out var v) && v != null && v.ToString()!.Trim() is { Length: > 0 } s ? s : null;
    static decimal D(Dictionary<string, object?> d, string n) => d.TryGetValue(n, out var v) && v != null && v is not string ? Convert.ToDecimal(v)
        : d.TryGetValue(n, out var t) && t is string x && decimal.TryParse(x.Replace(',', '.'), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : 0;
    static bool B(Dictionary<string, object?> d, string n) => d.TryGetValue(n, out var v) && v is bool b ? b : d.TryGetValue(n, out var w) && w != null && w is not bool && Convert.ToInt64(w) != 0;
    static DateTime? Dh(Dictionary<string, object?> d, string n) => d.TryGetValue(n, out var v) && v is DateTime t && t.Year > 1900 ? t : null;
    static DateOnly? Dt(Dictionary<string, object?> d, string n) => Dh(d, n) is { } t ? DateOnly.FromDateTime(t) : null;
    static string Sql(string s) => s.Replace("'", "''");

    /// <summary>Numéro unique : les pièces ASM sont numérotées par exercice (même numéro possible d'une année à l'autre).</summary>
    public static string Numero(string? num, string? exercice)
    {
        num = (num ?? "").Trim();
        exercice = (exercice ?? "").Trim();
        return exercice.Length == 0 || num.Contains(exercice) ? num : $"{num}/{exercice}";
    }

    /// <summary>Mode de paiement de l'ERP d'après le libellé ASM.</summary>
    public static string CodeMode(string? libelle)
    {
        var t = (libelle ?? "").ToLowerInvariant();
        return t.Contains("esp") || t.Contains("cash") ? "ESP" : t.Contains("chè") || t.Contains("che") || t.Contains("chq") ? "CHQ"
            : t.Contains("trait") || t.Contains("effet") ? "TRA" : t.Contains("carte") || t.Contains("cb") || t.Contains("tpe") ? "CB"
            : t.Contains("vir") ? "VIR" : t.Length == 0 ? "ESP" : "VIR";
    }

    public async Task<object> Tester()
    {
        async Task<string> N(string table, string sql) => await Table(table) ? $"{await Compter(sql)}" : "table absente";
        async Task<string?> Valeurs(string table, string col) => await Colonne(table, col)
            ? string.Join(", ", await LireListe($"SELECT DISTINCT TOP 12 CAST({col} AS nvarchar(100)) V FROM {table} WHERE {col} IS NOT NULL")) : null;
        string? version = null;
        await foreach (var v in Lire("SELECT @@VERSION AS V")) version = S(v, "V")?.Split('\n')[0];
        if (!await Table("article") || !await Table("client")) throw new ErreurMetier("Ce n'est pas une base ASM : tables « article » et « client » introuvables.");
        return new
        {
            version,
            tiers = $"{await N("client", "SELECT COUNT(*) N FROM client")} clients, {await N("fournisseur", "SELECT COUNT(*) N FROM fournisseur")} fournisseurs",
            produits = await N("article", "SELECT COUNT(*) N FROM article"),
            familles = await N("famille", "SELECT COUNT(*) N FROM famille"),
            entrepots = await N("station", "SELECT COUNT(*) N FROM station"),
            factures = await N("facture", "SELECT COUNT(*) N FROM facture"),
            tickets = await N("Ticket", "SELECT COUNT(*) N FROM Ticket"),
            bonsEntree = await N("bon_entree", "SELECT COUNT(*) N FROM bon_entree"),
            typesFacture = await Valeurs("facture", "FACT_Type"),
            typesPieceEntree = await Valeurs("bon_entree", "BON_ENT_TypePiece"),
            periodeTickets = await Table("Ticket") ? string.Join(" → ", await LireListe("SELECT CONVERT(nvarchar(10), MIN(TIK_DateHeureTicket), 103) V FROM Ticket UNION ALL SELECT CONVERT(nvarchar(10), MAX(TIK_DateHeureTicket), 103) FROM Ticket")) : null,
        };
    }

    async Task<int> Compter(string sql) { await foreach (var x in Lire(sql)) return (int)D(x, "N"); return 0; }
    async Task<List<string>> LireListe(string sql) { var l = new List<string>(); await foreach (var x in Lire(sql)) if (S(x, "V") is { } v) l.Add(v); return l; }

    async Task<HashSet<string>> CodesClients()
    {
        if (_codesClients != null) return _codesClients;
        _codesClients = new(StringComparer.OrdinalIgnoreCase);
        await foreach (var x in Lire("SELECT CLI_Code FROM client")) if (S(x, "CLI_Code") is { } code) _codesClients.Add(code);
        return _codesClients;
    }

    /// <summary>Type de facture ASM désignant un achat (la table facture sert aussi aux factures fournisseurs).</summary>
    public static bool EstTypeAchat(string? type)
    {
        var t = (type ?? "").ToLowerInvariant();
        return t.Contains("four") || t.Contains("frs") || t.Contains("achat");
    }

    // ------------------------------------------------------------------ Tiers

    public async IAsyncEnumerable<TiersSource> Tiers(bool details)
    {
        var clients = await CodesClients();
        await foreach (var x in Lire("SELECT * FROM client ORDER BY CLI_Code"))
        {
            var code = S(x, "CLI_Code")!;
            var etatCli = (S(x, "CLI_Etat") ?? "").ToLowerInvariant();
            var actif = !(etatCli.Contains("bloq") || etatCli.Contains("inact") || etatCli.Contains("supp") || etatCli.Contains("archiv"));
            var mf = S(x, "CLI_MatFisc");
            var cin = S(x, "Clt_CIN");
            var contacts = new List<ContactSource>();
            if (details && S(x, "CLI_Pers_Contact") is { } pc) contacts.Add(new ContactSource(pc, null, S(x, "CLI_PC_Tel1") ?? S(x, "CLI_PC_Tel2"), S(x, "CLI_PC_Email")));
            yield return new TiersSource("C:" + code, code, S(x, "CLI_NomPren") ?? code, true, false, false, [mf, cin], null,
                S(x, "CLI_Adresse"), S(x, "CLI_CodePostale"), S(x, "CLI_Ville"), "TN", S(x, "CLI_Tel1"), S(x, "CLI_Tel2"), S(x, "CLI_mail"), actif,
                S(x, "CLI_Obs"), mf == null && cin != null, new(), contacts);
        }
        yield return new TiersSource(ClientDivers, "ASM-DIVERS", "Clients divers (reprise ASM)", true, false, false, [], null, null, null, null, "TN",
            null, null, null, true, "Factures ASM sans client enregistré", true, new(), new());
        if (!await Table("fournisseur")) yield break;
        await foreach (var x in Lire("SELECT * FROM fournisseur ORDER BY FRS_codef"))
        {
            var code = S(x, "FRS_codef")!;
            // Un fournisseur dont le code est déjà celui d'un client ASM reçoit le préfixe F (sinon il serait fusionné avec ce client)
            var erp = clients.Contains(code) ? (clients.Contains("F" + code) ? "FRS-" + code : "F" + code) : code;
            var pays = S(x, "FRS_paysf");
            yield return new TiersSource("F:" + code, erp, S(x, "FRS_Nomf") ?? code, false, true, false, [S(x, "FRS_codeTVAf"), S(x, "FRS_Identifiant")], null,
                S(x, "FRS_adrf"), S(x, "FRS_Codepf"), S(x, "FRS_villef"),
                pays == null || pays.StartsWith("tun", StringComparison.OrdinalIgnoreCase) ? "TN" : pays.Length == 2 ? pays.ToUpperInvariant() : "TN",
                S(x, "FRS_telf"), S(x, "FRS_Gsm"), S(x, "FRS_Mail"), true, S(x, "FRS_remarque"), false, new(), new());
        }
    }

    // ------------------------------------------------------------------ Dépôts, familles, articles, stocks

    public async IAsyncEnumerable<DepotSource> Depots()
    {
        if (!await Table("station")) yield break;
        await foreach (var x in Lire("SELECT * FROM station ORDER BY STAT_Code"))
        {
            var code = S(x, "STAT_Code")!;
            var e = (S(x, "STAT_Etat") ?? "").ToLowerInvariant();
            yield return new DepotSource(code, code, S(x, "STAT_Desg") ?? $"Station {code}", S(x, "STAT_Adresse"), !(e.Contains("ferm") || e.Contains("inact")));
        }
    }

    public async IAsyncEnumerable<FamilleSource> Familles()
    {
        if (!await Table("famille")) yield break;
        var parent = await Colonne("famille", "FAMParent_Code");
        await foreach (var x in Lire("SELECT * FROM famille ORDER BY FAM_Code"))
        {
            var code = S(x, "FAM_Code")!;
            var p = parent ? S(x, "FAMParent_Code") : null;
            yield return new FamilleSource(code, code, S(x, "FAM_Lib") ?? S(x, "FAM_DesgCourte") ?? code, p == code ? null : p);
        }
    }

    public async IAsyncEnumerable<ArticleSource> Articles(bool stocks)
    {
        var marques = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (await Table("marque"))
            await foreach (var x in Lire("SELECT MAR_Code, MAR_Designation FROM marque"))
                if (S(x, "MAR_Code") is { } k) marques[k] = S(x, "MAR_Designation") ?? k;
        var familles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (await Table("famille")) await foreach (var x in Lire("SELECT FAM_Code FROM famille")) if (S(x, "FAM_Code") is { } f) familles.Add(f);
        // Prix de vente TTC et unité de l'unité de base (Unite_article.IsUnitaire)
        var prixTtc = new Dictionary<string, (decimal Prix, string Unite)>(StringComparer.OrdinalIgnoreCase);
        if (await Table("Unite_article"))
            await foreach (var x in Lire("SELECT UNITE_ARTICLE_CodeArt A, UNITE_ARTICLE_CodeUnite U, UNITE_ARTICLE_PrixVenteTTC P, UNITE_ARTICLE_IsUnitaire I FROM Unite_article ORDER BY UNITE_ARTICLE_IsUnitaire DESC"))
                if (S(x, "A") is { } a) prixTtc.TryAdd(a, (D(x, "P"), S(x, "U") ?? ""));
        var codesBarres = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (await Table("article_code_bar"))
            await foreach (var x in Lire("SELECT Parent_CodeBar P, Fils_CodeBar F FROM article_code_bar"))
                if (S(x, "P") is { } p && S(x, "F") is { } f) codesBarres.TryAdd(p, f);
        var frs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (await Table("article_fournisseur"))
            await foreach (var x in Lire("SELECT ART_FOU_CodeArt A, ART_FOU_CodeFou F FROM article_fournisseur"))
                if (S(x, "A") is { } a && S(x, "F") is { } f) frs.TryAdd(a, f);
        var stockParArticle = new Dictionary<string, List<StockSource>>(StringComparer.OrdinalIgnoreCase);
        var stockCalcule = stocks && await Table("StockCalculee") && await Compter("SELECT COUNT(*) N FROM StockCalculee") > 0;
        if (stockCalcule)
            await foreach (var x in Lire("SELECT CodeArticle A, CodeStation S, SUM(QteStkCal) Q FROM StockCalculee GROUP BY CodeArticle, CodeStation"))
                if (S(x, "A") is { } a)
                    (stockParArticle.TryGetValue(a, out var l) ? l : stockParArticle[a] = new()).Add(new StockSource(S(x, "S") ?? "", D(x, "Q"), new()));
        string? stationDefaut = null;
        if (stocks && !stockCalcule && await Table("station")) await foreach (var x in Lire("SELECT TOP 1 STAT_Code FROM station ORDER BY STAT_Code")) stationDefaut = S(x, "STAT_Code");

        await foreach (var x in Lire("SELECT * FROM article ORDER BY ART_Code"))
        {
            var code = S(x, "ART_Code")!;
            var tva = D(x, "ART_TVA");
            var service = B(x, "IsService") || (S(x, "Type_Produit") ?? "").StartsWith("serv", StringComparison.OrdinalIgnoreCase);
            // Prix de vente : TTC de l'unité de base (prix affiché en caisse), sinon ART_PrixUnitaireHTVA (HT, ou TTC selon ART_TypePrixUnitaireHTVA)
            decimal pvHt;
            if (prixTtc.TryGetValue(code, out var pu) && pu.Prix > 0) pvHt = Math.Round(pu.Prix / (1 + tva / 100m), 3);
            else
            {
                var pv = D(x, "ART_PrixUnitaireHTVA");
                pvHt = (S(x, "ART_TypePrixUnitaireHTVA") ?? "").Contains("TTC", StringComparison.OrdinalIgnoreCase) ? Math.Round(pv / (1 + tva / 100m), 3) : pv;
            }
            var achat = D(x, "ART_PrixUnitaireHT");
            var cmp = D(x, "CRPonderer");
            var sous = S(x, "Art_SousFamille");
            var fam = sous != null && familles.Contains(sous) ? sous : S(x, "ART_Famille") is { } f && familles.Contains(f) ? f : null;
            var st = new List<StockSource>();
            if (stocks && !service)
                st = stockCalcule ? stockParArticle.GetValueOrDefault(code) ?? new()
                    : [new StockSource(S(x, "ART_Station") ?? stationDefaut ?? "", D(x, "ART_QteStock"), new())];
            var frsCode = S(x, "ART_Fournisseur") ?? frs.GetValueOrDefault(code);
            yield return new ArticleSource(code, code, S(x, "ART_Designation") ?? S(x, "ART_DesgCourte") ?? code, service,
                S(x, "ART_CodeBar") ?? codesBarres.GetValueOrDefault(code), pvHt, achat, cmp > 0 ? cmp : achat, tva, TypeSuivi.Aucun, !B(x, "is_bloquer"),
                S(x, "Art_DesigFact"), st)
            {
                FamilleCle = fam, Marque = S(x, "ART_Marque") is { } m ? marques.GetValueOrDefault(m, m) : null,
                StockMin = D(x, "ART_QTEmin"), StockMax = D(x, "ART_QTEmax"), FournisseurCle = frsCode != null ? "F:" + frsCode : null,
                UniteCode = pu.Unite is { Length: > 0 } u ? u : null, ReferenceFournisseur = S(x, "ART_CodeFrs"),
            };
        }
    }

    // ------------------------------------------------------------------ Factures et avoirs clients, règlements

    async Task<Dictionary<string, List<PaiementSource>>> Paiements(bool fournisseurs)
    {
        var r = new Dictionary<string, List<PaiementSource>>(StringComparer.OrdinalIgnoreCase);
        if (!await Table("ReglementPiece") || !await Table("Reglement")) return r;
        var filtre = await Colonne("Reglement", "REG_Fournisseur")
            ? fournisseurs ? " WHERE R.REG_Fournisseur IS NOT NULL AND R.REG_Fournisseur <> ''" : " WHERE (R.REG_Fournisseur IS NULL OR R.REG_Fournisseur = '')" : "";
        await foreach (var x in Lire("SELECT P.REGP_NumReg, P.REGP_NumPiece, P.REGP_Montant, P.REGP_Date, R.REG_ModeReg, R.REG_DateReg, R.REG_NumPiece, R.REG_Etat " +
                                     $"FROM ReglementPiece P JOIN Reglement R ON R.REG_Code = P.REGP_NumReg{filtre}"))
        {
            if (S(x, "REGP_NumPiece") is not { } piece) continue;
            if ((S(x, "REG_Etat") ?? "").Contains("annul", StringComparison.OrdinalIgnoreCase)) continue;
            (r.TryGetValue(piece, out var l) ? l : r[piece] = new()).Add(new PaiementSource(S(x, "REGP_NumReg")!,
                Dt(x, "REG_DateReg") ?? Dt(x, "REGP_Date") ?? DateOnly.FromDateTime(DateTime.Today), D(x, "REGP_Montant"), CodeMode(S(x, "REG_ModeReg")), S(x, "REG_NumPiece")));
        }
        return r;
    }

    static LigneFactureSource LigneFacture(Dictionary<string, object?> l, string p = "LG_FACT_")
    {
        var qte = D(l, p + "Qte");
        var ht = D(l, p + "MntNetHt");
        var tva = D(l, p + "MntTva");
        var ttc = D(l, p + "MntTTC");
        if (ttc == 0) ttc = ht + tva;
        return new LigneFactureSource(S(l, p + "CodeLigne"), S(l, p + "CodeLigne"), S(l, p + "DesgLigne") ?? S(l, p + "CodeLigne") ?? "—", Math.Abs(qte),
            Math.Abs(D(l, p + "PUHT")), D(l, p + "TauxRemise"), D(l, p + "TauxTva"), Math.Abs(ht), Math.Abs(tva), Math.Abs(ttc));
    }

    public async IAsyncEnumerable<FactureSource> Factures(DateOnly? depuis, bool paiements)
    {
        if (!await Table("facture")) yield break;
        var clients = await CodesClients();
        var filtre = depuis != null ? $" AND FACT_Date >= '{depuis:yyyy-MM-dd}'" : "";
        var regs = paiements ? await Paiements(false) : new();
        var lignes = new Dictionary<string, List<LigneFactureSource>>(StringComparer.OrdinalIgnoreCase);
        await foreach (var l in Lire("SELECT L.* FROM ligne_facture L JOIN facture F ON F.FACT_Num = L.LG_FACT_NumFact AND F.FACT_Exerc = L.LG_FACT_Exerc" +
                                     $" WHERE 1 = 1{filtre.Replace("FACT_Date", "F.FACT_Date")} ORDER BY L.LG_FACT_NumFact, L.LG_FACT_Exerc, L.LG_FACT_NumOrdre"))
        {
            var k = $"{S(l, "LG_FACT_NumFact")}|{S(l, "LG_FACT_Exerc")}";
            (lignes.TryGetValue(k, out var x) ? x : lignes[k] = new()).Add(LigneFacture(l));
        }
        // Un même numéro sur deux exercices : le règlement (lié au seul numéro) n'est rattaché qu'au plus récent
        var vus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await foreach (var x in Lire($"SELECT * FROM facture WHERE 1 = 1{filtre} ORDER BY FACT_Date DESC, FACT_Num DESC"))
        {
            if (EstTypeAchat(S(x, "FACT_Type"))) continue;
            var num = S(x, "FACT_Num")!; var ex = S(x, "FACT_Exerc");
            var cle = $"{num}|{ex}";
            var client = S(x, "FACT_CodeClient");
            var ls = lignes.GetValueOrDefault(cle) ?? new();
            var ht = D(x, "FACT_MntNetHT") is var n and not 0 ? n : D(x, "FACT_MntHT");
            var timbre = D(x, "FACT_Timbre");
            var ttc = D(x, "FACT_MntTTC");
            var tvaTotal = Math.Max(0, Math.Round(ttc - ht - timbre, 3));   // TVA, FODEC et droit de consommation compris
            var etatF = (S(x, "FACT_Etat") ?? "").ToLowerInvariant();
            var statut = etatF.Contains("annul") ? StatutDocument.Annule : B(x, "FACT_Regler") ? StatutDocument.Paye : StatutDocument.Valide;
            var pays = vus.Add(num) ? regs.GetValueOrDefault(num) ?? new() : new();
            yield return new FactureSource(cle, Numero(num, ex), false, statut, Dt(x, "FACT_Date") ?? DateOnly.FromDateTime(DateTime.Today), null,
                client != null && clients.Contains(client) ? "C:" + client : ClientDivers, S(x, "FACT_NumBC"),
                client != null && !clients.Contains(client) || client == null ? $"Client ASM : {S(x, "FACT_NomPrenomCli") ?? client ?? "—"}" : null,
                ls, ht, tvaTotal, timbre, ttc, pays, null);
        }
        if (!await Table("avoir_facture")) yield break;
        var lignesAv = new Dictionary<string, List<LigneFactureSource>>(StringComparer.OrdinalIgnoreCase);
        if (await Table("LigneAvoir"))
            await foreach (var l in Lire("SELECT * FROM LigneAvoir ORDER BY LG_FACT_AVNumFact, LG_FACT_AVExerc, LG_FACT_NumOrdre"))
            {
                var k = $"{S(l, "LG_FACT_AVNumFact")}|{S(l, "LG_FACT_AVExerc")}";
                (lignesAv.TryGetValue(k, out var x) ? x : lignesAv[k] = new()).Add(LigneFacture(l, "LG_FACT_AV"));
            }
        await foreach (var x in Lire($"SELECT * FROM avoir_facture WHERE 1 = 1{(depuis != null ? $" AND AVFACT_Date >= '{depuis:yyyy-MM-dd}'" : "")} ORDER BY AVFACT_Date"))
        {
            var num = S(x, "AVFACT_Numero")!; var ex = S(x, "AVFACT_Exercice");
            var client = S(x, "AVFACT_CodeClient");
            var ht = D(x, "AVFACT_MntNetHT") is var n and not 0 ? n : D(x, "AVFACT_MntHt");
            var timbre = D(x, "AVFACT_Timbre");
            var ttc = D(x, "AVFACT_MntTTC");
            var ls = lignesAv.GetValueOrDefault($"{num}|{ex}") ?? new();
            if (ls.Count == 0 && ht != 0)
                ls.Add(new LigneFactureSource(null, null, "Avoir", 1, Math.Abs(ht), 0, D(x, "AVFACT_TauxTva"), Math.Abs(ht), Math.Abs(D(x, "AVFACT_Tva")), Math.Abs(ttc - timbre)));
            var origine = S(x, "AVFACT_FactNumero") is { } fn ? $"{fn}|{S(x, "AVFACT_FactExercice")}" : null;
            yield return new FactureSource("AV:" + num + "|" + ex, "AV-" + Numero(num, ex), true,
                (S(x, "AVFACT_Etat") ?? "").Contains("annul", StringComparison.OrdinalIgnoreCase) ? StatutDocument.Annule : StatutDocument.Valide,
                Dt(x, "AVFACT_Date") ?? DateOnly.FromDateTime(DateTime.Today), null, client != null && clients.Contains(client) ? "C:" + client : ClientDivers,
                null, null, ls, Math.Abs(ht), Math.Max(0, Math.Round(Math.Abs(ttc) - Math.Abs(ht) - Math.Abs(timbre), 3)), Math.Abs(timbre), Math.Abs(ttc), new(), origine);
        }
    }

    // ------------------------------------------------------------------ Tickets de caisse

    public async IAsyncEnumerable<TicketSource> Tickets(DateOnly? depuis)
    {
        if (!await Table("Ticket") || !await Table("LigneTicket")) yield break;
        var clients = await CodesClients();
        DateTime? min = null, max = null;
        await foreach (var x in Lire($"SELECT MIN(TIK_DateHeureTicket) A, MAX(TIK_DateHeureTicket) B FROM Ticket{(depuis != null ? $" WHERE TIK_DateHeureTicket >= '{depuis:yyyy-MM-dd}'" : "")}"))
        { min = Dh(x, "A"); max = Dh(x, "B"); }
        if (min == null || max == null) yield break;
        var reglementCaisse = await Table("ReglementCaisse");
        // Lecture mois par mois : lignes et règlements du mois en mémoire, puis ses tickets
        for (var debut = new DateTime(min.Value.Year, min.Value.Month, 1); debut <= max.Value; debut = debut.AddMonths(1))
        {
            var du = depuis != null && debut < depuis.Value.ToDateTime(TimeOnly.MinValue) ? depuis.Value.ToDateTime(TimeOnly.MinValue) : debut;
            var au = debut.AddMonths(1);
            var periode = $"T.TIK_DateHeureTicket >= '{du:yyyy-MM-dd HH:mm}' AND T.TIK_DateHeureTicket < '{au:yyyy-MM-dd}'";
            var lignes = new Dictionary<string, List<LigneTicketSource>>();
            await foreach (var l in Lire("SELECT L.LT_NumTicket, L.LT_IdCarnet, L.LT_Exerc, L.LT_CodArt, L.LT_PrixVente, L.LT_Remise, L.LT_Taux_Remise, L.LT_TVA, L.LT_MtHT, L.LT_MtTTC, " +
                                         "L.LT_Qte, L.LT_Annuler, L.LT_PACHAT, L.LT_NumOrdre, A.ART_Designation FROM LigneTicket L " +
                                         "JOIN Ticket T ON T.TIK_NumTicket = L.LT_NumTicket AND T.TIK_IdCarnet = L.LT_IdCarnet AND T.TIK_Exerc = L.LT_Exerc " +
                                         $"LEFT JOIN article A ON A.ART_Code = L.LT_CodArt WHERE {periode} ORDER BY L.LT_NumOrdre"))
            {
                if (B(l, "LT_Annuler")) continue;
                var qte = D(l, "LT_Qte");
                var ttc = D(l, "LT_MtTTC");
                if (qte == 0 && ttc == 0) continue;
                var ht = D(l, "LT_MtHT");
                var k = $"{S(l, "LT_IdCarnet")}|{S(l, "LT_Exerc")}|{D(l, "LT_NumTicket"):0}";
                var code = S(l, "LT_CodArt") ?? "";
                (lignes.TryGetValue(k, out var x) ? x : lignes[k] = new()).Add(new LigneTicketSource(code, code, S(l, "ART_Designation") ?? code, qte,
                    D(l, "LT_PrixVente"), D(l, "LT_Taux_Remise"), D(l, "LT_TVA"), ht, Math.Round(ttc - ht, 3), ttc, D(l, "LT_PACHAT")));
            }
            var paiements = new Dictionary<string, List<PaiementTicketSource>>();
            if (reglementCaisse)
                await foreach (var r in Lire("SELECT R.* FROM ReglementCaisse R JOIN Ticket T ON T.TIK_NumTicket = R.REGC_NumTicket AND T.TIK_IdCarnet = R.REGC_IdCarnet " +
                                             $"AND T.TIK_Exerc = R.REGC_Exercice WHERE {periode}"))
                {
                    if ((S(r, "REGC_Etat") ?? "").Contains("annul", StringComparison.OrdinalIgnoreCase)) continue;
                    var k = $"{S(r, "REGC_IdCarnet")}|{S(r, "REGC_Exercice")}|{D(r, "REGC_NumTicket"):0}";
                    var l = paiements.TryGetValue(k, out var x) ? x : paiements[k] = new();
                    void Ajouter(string col, string mode, string libelle, string? refCol = null)
                    {
                        var m = D(r, col);
                        if (m != 0) l.Add(new PaiementTicketSource(mode, libelle, m, refCol != null ? S(r, refCol) : null));
                    }
                    Ajouter("REGC_MntEspece", "ESP", "Espèces");
                    Ajouter("REGC_MntCarteBancaire", "CB", "Carte bancaire", "REGC_NumTransactCB");
                    Ajouter("REGC_MntChéque", "CHQ", "Chèque");
                    Ajouter("REGC_MntTraite", "TRA", "Traite");
                    Ajouter("REGC_MntTraite2", "TRA", "Traite");
                    Ajouter("REGC_MntBonAchat", "BA", "Bon d'achat", "REGC_NumBonAchat");
                    Ajouter("REGC_MntCarte_prepayee", "CPP", "Carte prépayée", "REGC_NumCarte_prepayee");
                    Ajouter("REGC_Mnt_PointMerci", "FID", "Points de fidélité");
                    Ajouter("REGC_MntFlouci", "FLOUCI", "Flouci");
                    Ajouter("REGC_MntD17", "D17", "D17 (La Poste)");
                    Ajouter("REGC_MntVoucher", "VOUCHER", "Voucher");
                }
            await foreach (var t in Lire($"SELECT T.* FROM Ticket T WHERE {periode} ORDER BY T.TIK_DateHeureTicket, T.TIK_NumTicket"))
            {
                var num = $"{D(t, "TIK_NumTicket"):0}";
                var k = $"{S(t, "TIK_IdCarnet")}|{S(t, "TIK_Exerc")}|{num}";
                var ls = lignes.GetValueOrDefault(k) ?? new();
                var ttc = D(t, "TIK_MtTTC");
                if (ls.Count == 0 && ttc == 0) continue;
                var pays = paiements.GetValueOrDefault(k) ?? new();
                if (pays.Count == 0)
                {
                    void Ajouter(string col, string mode, string libelle) { var m = D(t, col); if (m != 0) pays.Add(new PaiementTicketSource(mode, libelle, m, null)); }
                    Ajouter("TIK_MtEspece", "ESP", "Espèces"); Ajouter("TIK_MtCheque", "CHQ", "Chèque"); Ajouter("TIK_MtCarteBanq", "CB", "Carte bancaire");
                    if (pays.Count == 0 && ttc != 0) pays.Add(new PaiementTicketSource("ESP", "Espèces", ttc, null));
                }
                var client = S(t, "TIK_CodClt");
                var ht = D(t, "TIK_MtHT");
                yield return new TicketSource(k, $"{S(t, "TIK_IdCarnet")}-{S(t, "TIK_Exerc")}-{num}", Dh(t, "TIK_DateHeureTicket") ?? du, S(t, "TIK_station"),
                    client != null && clients.Contains(client) ? "C:" + client : null, S(t, "TIK_NomClient"), B(t, "TIK_Annuler"), ls, pays,
                    ht, D(t, "TIK_MtTVA") is var tv and not 0 ? tv : Math.Round(ttc - ht, 3), D(t, "TIK_MtRemise"), ttc, D(t, "TIK_Mtrecue"), D(t, "TIK_Mtrendue"),
                    S(t, "TIK_user"));
            }
        }
    }

    // ------------------------------------------------------------------ Factures et avoirs fournisseurs

    public async IAsyncEnumerable<FactureAchatSource> FacturesAchat(DateOnly? depuis)
    {
        var regs = await Paiements(true);
        decimal Regle(string num) => regs.GetValueOrDefault(num)?.Sum(p => p.Montant) ?? 0;
        var bonsFactures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // 1. Factures fournisseurs saisies dans la table facture (type fournisseur), regroupant éventuellement des bons d'entrée
        if (await Table("facture") && await Colonne("facture", "FACT_Type"))
        {
            var filtre = depuis != null ? $" AND F.FACT_Date >= '{depuis:yyyy-MM-dd}'" : "";
            var lignes = new Dictionary<string, List<Dictionary<string, object?>>>(StringComparer.OrdinalIgnoreCase);
            await foreach (var l in Lire("SELECT L.* FROM ligne_facture L JOIN facture F ON F.FACT_Num = L.LG_FACT_NumFact AND F.FACT_Exerc = L.LG_FACT_Exerc" +
                                         $" WHERE (F.FACT_Type LIKE '%four%' OR F.FACT_Type LIKE '%frs%' OR F.FACT_Type LIKE '%achat%'){filtre} ORDER BY L.LG_FACT_NumOrdre"))
            {
                var k = $"{S(l, "LG_FACT_NumFact")}|{S(l, "LG_FACT_Exerc")}";
                (lignes.TryGetValue(k, out var x) ? x : lignes[k] = new()).Add(l);
                if (S(l, "LG_FACT_BE") is { } be) bonsFactures.Add($"{be}|{S(l, "LG_FACT_BE_Exercice")}");
            }
            await foreach (var x in Lire($"SELECT * FROM facture F WHERE (F.FACT_Type LIKE '%four%' OR F.FACT_Type LIKE '%frs%' OR F.FACT_Type LIKE '%achat%'){filtre} ORDER BY F.FACT_Date"))
            {
                var num = S(x, "FACT_Num")!; var ex = S(x, "FACT_Exerc");
                var ls = (lignes.GetValueOrDefault($"{num}|{ex}") ?? new()).Select(l => LigneFacture(l))
                    .Select(l => new LigneAchatSource(l.ArticleCle, l.Designation, l.Quantite, l.PrixUnitaireHt, l.RemisePct, l.TauxTva, l.MontantHt, l.MontantTva)).ToList();
                var ht = D(x, "FACT_MntNetHT") is var n and not 0 ? n : D(x, "FACT_MntHT");
                var timbre = D(x, "FACT_Timbre"); var ttc = D(x, "FACT_MntTTC");
                yield return new FactureAchatSource("FF:" + num + "|" + ex, "ASM-FF-" + Numero(num, ex), S(x, "FACT_FactFournisseur") ?? num, false,
                    Dt(x, "FACT_Date") ?? DateOnly.FromDateTime(DateTime.Today), null, "F:" + (S(x, "FACT_CodeClient") ?? ""), ls, ht,
                    Math.Max(0, Math.Round(ttc - ht - timbre, 3)), timbre, ttc, B(x, "FACT_Regler") ? ttc : Regle(num),
                    (S(x, "FACT_Etat") ?? "").Contains("annul", StringComparison.OrdinalIgnoreCase), null);
            }
        }
        // 2. Bons d'entrée reçus sur facture du fournisseur (type de pièce « facture ») et non regroupés dans une facture
        if (await Table("bon_entree"))
        {
            var filtre = depuis != null ? $" AND B.BON_ENT_Date >= '{depuis:yyyy-MM-dd}'" : "";
            const string surFacture = "B.BON_ENT_TypePiece LIKE '%fact%'";
            var lignes = new Dictionary<string, List<LigneAchatSource>>(StringComparer.OrdinalIgnoreCase);
            await foreach (var l in Lire("SELECT L.*, A.ART_Designation FROM ligne_bon_entree L JOIN bon_entree B ON B.BON_ENT_Num = L.LIG_BonEntree_NumBon AND B.BON_ENT_Exer = L.LIG_BonEntree_Exerc " +
                                         $"LEFT JOIN article A ON A.ART_Code = L.LIG_BonEntree_CodeArt WHERE {surFacture}{filtre} ORDER BY L.LIG_BonEntree_NumOrdre"))
            {
                var k = $"{S(l, "LIG_BonEntree_NumBon")}|{S(l, "LIG_BonEntree_Exerc")}";
                var ht = D(l, "LIG_BonEntree_MntNetHt");
                var code = S(l, "LIG_BonEntree_CodeArt");
                (lignes.TryGetValue(k, out var x) ? x : lignes[k] = new()).Add(new LigneAchatSource(code, S(l, "ART_Designation") ?? code ?? "—", D(l, "LIG_BonEntree_Qte"),
                    D(l, "LIG_BonEntree_PUHT"), D(l, "LIG_BonEntree_Remise"), D(l, "LIG_BonEntree_Tva"), ht, D(l, "LIG_BonEntree_MntTva")));
            }
            await foreach (var x in Lire($"SELECT * FROM bon_entree B WHERE {surFacture}{filtre} ORDER BY B.BON_ENT_Date"))
            {
                var num = S(x, "BON_ENT_Num")!; var ex = S(x, "BON_ENT_Exer");
                if (bonsFactures.Contains($"{num}|{ex}")) continue;
                var ht = D(x, "BON_ENT_MntNetHt") is var n and not 0 ? n : D(x, "BON_ENT_MntHT");
                var timbre = D(x, "BON_Timbre"); var ttc = D(x, "BON_ENT_MntTTC");
                var piece = S(x, "BON_ENT_NumPiece");
                yield return new FactureAchatSource("BE:" + num + "|" + ex, "ASM-BE-" + Numero(num, ex), piece ?? num, false,
                    Dt(x, "BON_ENT_Date") ?? DateOnly.FromDateTime(DateTime.Today), null, "F:" + (S(x, "BON_ENT_CodeFrs") ?? ""),
                    lignes.GetValueOrDefault($"{num}|{ex}") ?? new(), ht, Math.Max(0, Math.Round(ttc - ht - timbre, 3)), timbre, ttc,
                    B(x, "BON_ENT_Regler") ? ttc : Math.Max(Regle(num), piece != null ? Regle(piece) : 0),
                    (S(x, "DocEtat") ?? "").Contains("annul", StringComparison.OrdinalIgnoreCase), $"Bon d'entrée ASM {num}");
            }
        }
        // 3. Avoirs fournisseurs
        if (await Table("Avoir_Fournisseur"))
            await foreach (var x in Lire($"SELECT * FROM Avoir_Fournisseur{(depuis != null ? $" WHERE AVFACT_Date >= '{depuis:yyyy-MM-dd}'" : "")} ORDER BY AVFACT_Date"))
            {
                var num = S(x, "AVFACT_Numero")!;
                var ht = Math.Abs(D(x, "AVFACT_MntHt")); var tva = Math.Abs(D(x, "AVFACT_Tva")); var ttc = Math.Abs(D(x, "AVFACT_MntTTC"));
                yield return new FactureAchatSource("AF:" + num, "ASM-AF-" + num, num, true, Dt(x, "AVFACT_Date") ?? DateOnly.FromDateTime(DateTime.Today), null,
                    "F:" + (S(x, "AVFACT_CodeClient") ?? ""),
                    [new LigneAchatSource(null, $"Avoir {num}" + (S(x, "AVFACT_FactNumero") is { } f ? $" sur facture {f}" : ""), 1, ht, 0, D(x, "AVFACT_TauxTva"), ht, tva)],
                    ht, tva, 0, ttc, B(x, "AVACT_Regler") ? ttc : 0, false, null);
            }
    }
}
