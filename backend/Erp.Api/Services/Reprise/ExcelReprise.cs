using System.Globalization;
using Erp.Core.Domain;
using Erp.Core.Services;

namespace Erp.Api.Services.Reprise;

/// <summary>Colonne d'une feuille du modèle Excel : en-tête, autres en-têtes acceptés, format, obligatoire, explication.</summary>
public record ColonneModele(string Entete, string Format = "texte", double Largeur = 16, bool Obligatoire = false, string? Aide = null, params string[] Alias)
{
    public IEnumerable<string> Cles => new[] { Entete }.Concat(Alias).Select(Xlsx.Normaliser);
}

/// <summary>Feuille du modèle : nom, clé (pour les options), colonnes, explication.</summary>
public record FeuilleModele(string Cle, string Nom, string Description, ColonneModele[] Colonnes, params string[] Alias)
{
    public IEnumerable<string> Noms => new[] { Nom, Cle }.Concat(Alias).Select(Xlsx.Normaliser);
}

/// <summary>
/// Modèle du classeur d'import / export : une feuille par type de données, mêmes colonnes à l'export et à l'import,
/// de sorte qu'un export modifié dans Excel se réimporte tel quel.
/// </summary>
public static class ModeleExcel
{
    static ColonneModele C(string e, string f = "texte", double l = 16, bool o = false, string? a = null, params string[] al) => new(e, f, l, o, a, al);

    public static readonly FeuilleModele Tiers = new("tiers", "Tiers", "Clients, fournisseurs et prospects. Un tiers existant (même code ou même matricule fiscal) n'est pas recréé.", [
        C("Code", l: 12, o: true, a: "Code unique du tiers", al: ["Code tiers", "Code client", "Référence"]),
        C("Raison sociale", l: 32, o: true, a: "Nom de la société ou nom et prénom", al: ["Nom", "Société", "Client", "Fournisseur"]),
        C("Type", l: 22, a: "Client, Fournisseur, Client et fournisseur ou Prospect (défaut : Client)", al: ["Nature", "Catégorie"]),
        C("Matricule fiscal", l: 18, a: "Ex. 1234567A/B/M/000 (ou CIN pour un particulier)", al: ["MF", "Identifiant fiscal", "Code TVA", "N° TVA", "Identifiant"]),
        C("Registre de commerce", l: 16, al: ["RC", "RNE"]),
        C("Particulier", l: 11, a: "Oui pour une personne physique"),
        C("Adresse", l: 30), C("Code postal", l: 10, al: ["CP"]), C("Ville", l: 16), C("Pays", l: 8, a: "Code pays, défaut TN"),
        C("Téléphone", l: 14, al: ["Tel", "Tél"]), C("Mobile", l: 14, al: ["GSM", "Portable"]), C("Email", l: 26, al: ["E-mail", "Courriel"]),
        C("RIB", l: 24, a: "20 chiffres", al: ["Compte bancaire"]),
        C("Contact", l: 20, a: "Nom de l'interlocuteur", al: ["Nom du contact"]), C("Fonction du contact", l: 16), C("Téléphone du contact", l: 14), C("Email du contact", l: 22),
        C("Actif", l: 8, a: "Oui / Non (défaut Oui)"), C("Notes", l: 30)]);

    public static readonly FeuilleModele Depots = new("depots", "Dépôts", "Dépôts et magasins.", [
        C("Code", l: 10, o: true), C("Libellé", l: 26, o: true, al: ["Nom", "Dépôt"]), C("Adresse", l: 30), C("Actif", l: 8)], "Depots", "Magasins");

    public static readonly FeuilleModele Familles = new("familles", "Familles", "Familles d'articles, avec leur famille parente éventuelle.", [
        C("Code", l: 12, o: true), C("Libellé", l: 28, o: true, al: ["Nom", "Famille"]), C("Famille parente", l: 14, a: "Code de la famille parente", al: ["Parent", "Code parent"])]);

    public static readonly FeuilleModele Articles = new("articles", "Articles", "Articles et prestations. Un article existant (même code) n'est pas recréé.", [
        C("Code", l: 14, o: true, al: ["Référence", "Code article", "Réf"]), C("Désignation", l: 34, o: true, al: ["Libellé", "Nom", "Article"]),
        C("Type", l: 12, a: "Article ou Service (défaut : Article)"), C("Code-barres", l: 16, al: ["EAN", "Code barre", "Codebarre"]),
        C("Famille", l: 12, a: "Code de la famille", al: ["Code famille", "Catégorie"]), C("Marque", l: 14), C("Unité", l: 8, a: "Code de l'unité (U, KG…)"),
        C("Prix de vente HT", "montant", 14, a: "Prix unitaire hors taxes", al: ["Prix vente", "PV HT", "Prix HT"]),
        C("Prix d'achat HT", "montant", 14, al: ["Prix achat", "PA HT"]), C("Coût moyen", "montant", 12, al: ["CMUP", "PMP"]),
        C("TVA %", "nombre", 8, a: "Taux en %, ex. 19", al: ["TVA", "Taux TVA"]), C("Suivi", l: 10, a: "Aucun, Lot ou Série"),
        C("Stock minimum", "nombre", 10, al: ["Stock min"]), C("Stock maximum", "nombre", 10, al: ["Stock max"]),
        C("Fournisseur", l: 12, a: "Code du fournisseur principal", al: ["Code fournisseur"]), C("Référence fournisseur", l: 16),
        C("Actif", l: 8), C("Description", l: 30)]);

    public static readonly FeuilleModele Stocks = new("stocks", "Stocks", "Quantités en stock par article et dépôt (une ligne par lot pour les articles suivis par lot). Le stock de l'ERP est ramené à ces quantités.", [
        C("Article", l: 14, o: true, a: "Code article", al: ["Code article", "Code"]), C("Dépôt", l: 10, o: true, a: "Code dépôt", al: ["Code dépôt", "Magasin"]),
        C("Quantité", "nombre", 10, o: true, al: ["Qté", "Stock"]), C("Lot", l: 14, a: "Numéro de lot", al: ["N° lot", "Numéro de lot"]),
        C("Date d'expiration", "date", 14, al: ["Expiration", "DLC", "Péremption"])]);

    public static readonly FeuilleModele Factures = new("factures", "Factures", "Factures et avoirs clients (en-têtes). Les lignes sont dans « Lignes factures », les règlements dans « Règlements ».", [
        C("Numéro", l: 16, o: true, al: ["N°", "Numéro facture", "Facture"]), C("Type", l: 10, a: "Facture ou Avoir"), C("Date", "date", 12, o: true),
        C("Échéance", "date", 12), C("Client", l: 12, o: true, a: "Code du client", al: ["Code client", "Tiers"]),
        C("Référence client", l: 16), C("Statut", l: 12, a: "Brouillon, Validée ou Payée (défaut : Validée)"), C("Timbre", "montant", 10, al: ["Droit de timbre"]),
        C("Notes", l: 26)], "Factures clients");

    public static readonly FeuilleModele LignesFactures = new("lignesfactures", "Lignes factures", "Lignes des factures et avoirs clients.", [
        C("Numéro facture", l: 16, o: true, al: ["Facture", "N° facture", "Numéro"]), C("Article", l: 14, a: "Code article (facultatif)", al: ["Code article", "Code"]),
        C("Désignation", l: 32, o: true, al: ["Libellé"]), C("Quantité", "nombre", 10, o: true, al: ["Qté"]), C("Prix unitaire HT", "montant", 14, o: true, al: ["PU HT", "Prix HT"]),
        C("Remise %", "nombre", 10, al: ["Remise"]), C("TVA %", "nombre", 8, al: ["TVA", "Taux TVA"])]);

    public static readonly FeuilleModele Reglements = new("reglements", "Règlements", "Règlements reçus des clients, imputés à leur facture.", [
        C("Numéro facture", l: 16, o: true, al: ["Facture", "N° facture"]), C("Date", "date", 12, o: true), C("Montant", "montant", 12, o: true),
        C("Mode", l: 10, a: "Code du mode de paiement (ESP, CHQ, VIR…)", al: ["Mode de paiement"]), C("Référence", l: 16, al: ["N° chèque", "Pièce"])], "Reglements clients", "Paiements");

    public static readonly FeuilleModele FacturesAchat = new("facturesachat", "Factures fournisseurs", "Factures et avoirs fournisseurs (en-têtes). Lignes dans « Lignes achats ».", [
        C("Numéro", l: 16, o: true, a: "Numéro interne"), C("Numéro fournisseur", l: 16, a: "Numéro de la facture chez le fournisseur", al: ["N° fournisseur", "Référence fournisseur"]),
        C("Type", l: 10, a: "Facture ou Avoir"), C("Date", "date", 12, o: true), C("Échéance", "date", 12),
        C("Fournisseur", l: 12, o: true, a: "Code du fournisseur", al: ["Code fournisseur", "Tiers"]), C("Timbre", "montant", 10), C("Montant réglé", "montant", 12, al: ["Réglé", "Payé"]),
        C("Annulée", l: 9), C("Notes", l: 26)], "Achats", "Factures achat");

    public static readonly FeuilleModele LignesAchats = new("lignesachats", "Lignes achats", "Lignes des factures fournisseurs.", [
        C("Numéro facture", l: 16, o: true, al: ["Facture", "N° facture", "Numéro"]), C("Article", l: 14, al: ["Code article", "Code"]), C("Désignation", l: 32, o: true, al: ["Libellé"]),
        C("Quantité", "nombre", 10, o: true, al: ["Qté"]), C("Prix unitaire HT", "montant", 14, o: true, al: ["PU HT"]), C("Remise %", "nombre", 10, al: ["Remise"]),
        C("TVA %", "nombre", 8, al: ["TVA", "Taux TVA"])], "Lignes factures fournisseurs");

    public static readonly FeuilleModele PlanComptable = new("plancomptable", "Plan comptable", "Comptes du plan comptable. Un compte existant (même numéro) est mis à jour si demandé.", [
        C("Compte", l: 12, o: true, a: "Numéro du compte", al: ["Numéro", "N° compte", "Code"]), C("Libellé", l: 40, o: true, al: ["Intitulé", "Nom"]),
        C("Libellé arabe", l: 30), C("Nature", l: 16, a: "Actif, Passif, Capitaux propres, Charge ou Produit (déduite de la classe si vide)"),
        C("Rubrique", l: 34, a: "Rubrique des états financiers"), C("Lettrable", l: 10, a: "Oui pour les comptes de tiers (défaut : 40 et 41)"),
        C("Titre", l: 8, a: "Oui pour un compte de regroupement (défaut : 3 chiffres ou moins)"), C("Actif", l: 8)], "Comptes", "Plan");

    public static readonly FeuilleModele Employes = new("employes", "Employés", "Fiches des employés. Un employé existant (même matricule ou même CIN) est mis à jour si demandé ; services et fonctions sont créés au besoin.", [
        C("Matricule", l: 10, a: "Vide : attribué automatiquement"), C("Civilité", l: 8), C("Nom", l: 18, o: true), C("Prénom", l: 18, o: true, al: ["Prenom"]),
        C("Nom arabe", l: 22), C("Sexe", l: 8, a: "Homme ou Femme"), C("Date de naissance", "date", 14, al: ["Né le", "Naissance"]), C("Lieu de naissance", l: 16),
        C("Nationalité", l: 12), C("CIN", l: 11, al: ["N° CIN", "Carte d'identité"]), C("Situation familiale", l: 14, a: "Célibataire, Marié, Divorcé ou Veuf"),
        C("Enfants à charge", "nombre", 10, al: ["Enfants"]), C("Chef de famille", l: 10), C("Adresse", l: 28), C("Ville", l: 14), C("Code postal", l: 10),
        C("Téléphone", l: 14), C("Email", l: 24), C("N° CNSS", l: 14, al: ["CNSS", "Matricule CNSS"]), C("RIB", l: 24), C("Mode de paiement", l: 12, a: "Virement, Chèque ou Espèces"),
        C("Salaire de base", "montant", 14, al: ["Salaire"]), C("Type de salaire", l: 12, a: "Mensuel, Journalier ou Horaire"), C("Date d'embauche", "date", 14, o: true, al: ["Embauche", "Date d'entrée"]),
        C("Service", l: 18, a: "Libellé (créé s'il n'existe pas)", al: ["Département"]), C("Fonction", l: 20, a: "Libellé (créée si elle n'existe pas)", al: ["Poste"]),
        C("Catégorie", l: 10), C("Échelon", l: 8), C("Code pointeuse", l: 10), C("Groupe sanguin", l: 8)], "Employes", "Personnel", "Salariés");

    public static readonly FeuilleModele[] Toutes = [Tiers, Depots, Familles, Articles, Stocks, Factures, LignesFactures, Reglements, FacturesAchat, LignesAchats, PlanComptable, Employes];

    public static FeuilleModele? Reconnaitre(string nomFeuille)
    {
        var n = Xlsx.Normaliser(nomFeuille);
        return Toutes.FirstOrDefault(f => f.Noms.Contains(n));
    }

    /// <summary>Feuille « Notice » : description de chaque feuille et de ses colonnes.</summary>
    public static FeuilleXlsx Notice() => new("Notice", [new("Feuille", 20), new("Colonne", 24), new("Obligatoire", 11), new("Explication", 90)],
        Toutes.SelectMany(f => new object?[][] { [f.Nom, "", "", f.Description] }
            .Concat(f.Colonnes.Select(c => new object?[] { "", c.Entete, c.Obligatoire ? "Oui" : "", c.Aide }))));

    public static FeuilleXlsx Vide(FeuilleModele f) => new(f.Nom, f.Colonnes.Select(c => new ColonneXlsx(c.Entete + (c.Obligatoire ? " *" : ""), c.Largeur, c.Format)).ToList(), []);
}

/// <summary>Ligne lue d'une feuille : accès aux valeurs par colonne du modèle (en-tête ou alias), conversions tolérantes.</summary>
public class LigneExcel(Dictionary<string, string?> v, int numero)
{
    public int Numero { get; } = numero;
    public string? S(ColonneModele c)
    {
        foreach (var k in c.Cles)
        {
            if (v.TryGetValue(k, out var x) && !string.IsNullOrWhiteSpace(x)) return x.Trim();
            if (v.TryGetValue(k + "*", out x) && !string.IsNullOrWhiteSpace(x)) return x.Trim();
        }
        return null;
    }
    public string S(ColonneModele c, string defaut) => S(c) ?? defaut;
    public decimal D(ColonneModele c, decimal defaut = 0) => Nombre(S(c)) ?? defaut;
    public DateOnly? Date(ColonneModele c) => LireDate(S(c));
    public bool B(ColonneModele c, bool defaut) => S(c) is { } s ? Oui(s) : defaut;

    public static bool Oui(string s) => Xlsx.Normaliser(s) is "oui" or "o" or "yes" or "y" or "1" or "vrai" or "true" or "x" or "actif";

    public static decimal? Nombre(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Replace(" ", "").Replace(" ", "").Replace("%", "").Trim();
        if (t.Contains(',') && t.Contains('.')) t = t.LastIndexOf(',') > t.LastIndexOf('.') ? t.Replace(".", "").Replace(',', '.') : t.Replace(",", "");
        else t = t.Replace(',', '.');
        return decimal.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    public static DateOnly? LireDate(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim();
        if (s.Length > 10 && s[10] == ' ') s = s[..10];
        string[] formats = ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "dd.MM.yyyy", "yyyy/MM/dd", "dd/MM/yy", "d/M/yy"];
        if (DateOnly.TryParseExact(s, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d;
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var serie) && serie is > 1000 and < 80000)
            return DateOnly.FromDateTime(Xlsx.DepuisSerie(serie));
        return null;
    }
}

/// <summary>Classeur lu, rangé par feuille reconnue du modèle, avec les anomalies relevées.</summary>
public class ClasseurReprise
{
    public Dictionary<string, List<LigneExcel>> Feuilles { get; } = new();
    public List<object> Analyse { get; } = new();
    public List<string> Ignorees { get; } = new();

    public List<LigneExcel> Lignes(FeuilleModele f) => Feuilles.GetValueOrDefault(f.Cle) ?? [];

    public static ClasseurReprise Lire(Stream flux)
    {
        var c = new ClasseurReprise();
        List<FeuilleLue> feuilles;
        try { feuilles = Xlsx.Lire(flux); }
        catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException) { throw new ErreurMetier(ex.Message.StartsWith("Ce fichier") ? ex.Message : "Fichier Excel illisible : enregistrez-le au format .xlsx."); }
        foreach (var f in feuilles)
        {
            var m = ModeleExcel.Reconnaitre(f.Nom);
            if (m == null) { if (!Xlsx.Normaliser(f.Nom).StartsWith("notice")) c.Ignorees.Add(f.Nom); continue; }
            var (entetes, lignes) = f.Tableau();
            var connues = m.Colonnes.SelectMany(x => x.Cles).ToHashSet();
            var reconnues = m.Colonnes.Where(x => x.Cles.Any(k => entetes.Contains(k) || entetes.Contains(k + "*"))).Select(x => x.Entete).ToList();
            var inconnues = f.Lignes.Count > 0 ? f.Lignes[0].Where(h => !string.IsNullOrWhiteSpace(h) && !connues.Contains(Xlsx.Normaliser(h!).TrimEnd('*'))).Select(h => h!).ToList() : [];
            var manquantes = m.Colonnes.Where(x => x.Obligatoire && !reconnues.Contains(x.Entete)).Select(x => x.Entete).ToList();
            var rangees = lignes.Select((l, i) => new LigneExcel(l, i + 2)).ToList();
            var erreurs = new List<string>();
            foreach (var l in rangees)
                foreach (var col in m.Colonnes.Where(x => x.Obligatoire && reconnues.Contains(x.Entete)))
                    if (l.S(col) == null) { if (erreurs.Count < 20) erreurs.Add($"Ligne {l.Numero} : « {col.Entete} » vide."); }
                    else if (col.Format == "date" && l.Date(col) == null && erreurs.Count < 20) erreurs.Add($"Ligne {l.Numero} : date « {l.S(col)} » non reconnue ({col.Entete}).");
                    else if (col.Format is "montant" or "nombre" && LigneExcel.Nombre(l.S(col)) == null && erreurs.Count < 20) erreurs.Add($"Ligne {l.Numero} : nombre « {l.S(col)} » non reconnu ({col.Entete}).");
            c.Feuilles[m.Cle] = rangees;
            c.Analyse.Add(new { m.Cle, Feuille = f.Nom, Modele = m.Nom, Lignes = rangees.Count, Reconnues = reconnues, Inconnues = inconnues, Manquantes = manquantes, Erreurs = erreurs });
        }
        return c;
    }
}

/// <summary>Source de reprise lue dans un classeur Excel au format du modèle : alimente le moteur commun (tiers, articles, stocks, factures…).</summary>
public class SourceExcel(ClasseurReprise x) : ISourceReprise, ISourceRepriseEtendue
{
    public string Nom => "Excel";
    public string Prefixe => "XLS";
    public Task<object> Tester() => Task.FromResult<object>(new { ok = true });

    public async IAsyncEnumerable<TiersSource> Tiers(bool details)
    {
        var f = ModeleExcel.Tiers; var c = f.Colonnes;
        foreach (var l in x.Lignes(f))
        {
            var code = l.S(c[0]); if (code == null) continue;
            var type = Xlsx.Normaliser(l.S(c[2], "client"));
            var client = type.Contains("client") || (!type.Contains("fournisseur") && !type.Contains("prospect"));
            var ribs = l.S(c[13]) is { } rib && new string(rib.Where(char.IsDigit).ToArray()) is { Length: 20 } r ? new List<RibSource> { new(r, null, null) } : [];
            var contacts = l.S(c[14]) is { } nc ? new List<ContactSource> { new(nc, l.S(c[15]), l.S(c[16]), l.S(c[17])) } : [];
            yield return new TiersSource(code, code, l.S(c[1], code), client, type.Contains("fournisseur"), type.Contains("prospect"), [l.S(c[3])], l.S(c[4]),
                l.S(c[6]), l.S(c[7]), l.S(c[8]), l.S(c[9])?.ToUpperInvariant(), l.S(c[10]), l.S(c[11]), l.S(c[12]), l.B(c[18], true), l.S(c[19]), l.B(c[5], false), ribs, contacts);
        }
        // Tiers cités par les factures sans figurer dans la feuille Tiers : rattachés au tiers de même code déjà présent dans l'ERP
        var vus = x.Lignes(f).Select(l => l.S(c[0])).Where(v => v != null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var code in x.Lignes(ModeleExcel.Factures).Select(l => l.S(ModeleExcel.Factures.Colonnes[4])).Where(v => v != null && vus.Add(v)))
            yield return new TiersSource(code!, code!, code!, true, false, false, [], null, null, null, null, null, null, null, null, true, null, false, [], []);
        foreach (var code in x.Lignes(ModeleExcel.FacturesAchat).Select(l => l.S(ModeleExcel.FacturesAchat.Colonnes[5])).Where(v => v != null && vus.Add(v)))
            yield return new TiersSource(code!, code!, code!, false, true, false, [], null, null, null, null, null, null, null, null, true, null, false, [], []);
        await Task.CompletedTask;
    }

    public async IAsyncEnumerable<DepotSource> Depots()
    {
        var c = ModeleExcel.Depots.Colonnes;
        foreach (var l in x.Lignes(ModeleExcel.Depots))
            if (l.S(c[0]) is { } code) yield return new DepotSource(code, code, l.S(c[1], code), l.S(c[2]), l.B(c[3], true));
        // Dépôts cités dans la feuille Stocks mais absents de la feuille Dépôts
        var connus = x.Lignes(ModeleExcel.Depots).Select(l => l.S(c[0])).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var d in x.Lignes(ModeleExcel.Stocks).Select(l => l.S(ModeleExcel.Stocks.Colonnes[1])).Where(d => d != null && connus.Add(d)))
            yield return new DepotSource(d!, d!, d!, null, true);
        await Task.CompletedTask;
    }

    public async IAsyncEnumerable<FamilleSource> Familles()
    {
        var c = ModeleExcel.Familles.Colonnes;
        foreach (var l in x.Lignes(ModeleExcel.Familles))
            if (l.S(c[0]) is { } code) yield return new FamilleSource(code, code, l.S(c[1], code), l.S(c[2]));
        await Task.CompletedTask;
    }

    public async IAsyncEnumerable<ArticleSource> Articles(bool stocks)
    {
        var c = ModeleExcel.Articles.Colonnes; var cs = ModeleExcel.Stocks.Colonnes;
        var parArticle = stocks
            ? x.Lignes(ModeleExcel.Stocks).Where(l => l.S(cs[0]) != null && l.S(cs[1]) != null).GroupBy(l => l.S(cs[0])!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.GroupBy(l => l.S(cs[1])!, StringComparer.OrdinalIgnoreCase).Select(d => new StockSource(d.Key, d.Sum(l => l.D(cs[2])),
                    d.Where(l => l.S(cs[3]) != null).Select(l => new LotSource(l.S(cs[3])!, l.D(cs[2]), l.Date(cs[4]))).ToList())).ToList(), StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, List<StockSource>>(StringComparer.OrdinalIgnoreCase);
        var vus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in x.Lignes(ModeleExcel.Articles))
        {
            var code = l.S(c[0]); if (code == null || !vus.Add(code)) continue;
            var suivi = Xlsx.Normaliser(l.S(c[11], "aucun")) switch { "lot" or "lots" => TypeSuivi.Lot, "serie" or "series" or "numerodeserie" => TypeSuivi.Serie, _ => TypeSuivi.Aucun };
            var prestation = Xlsx.Normaliser(l.S(c[2], "article")) is "service" or "prestation" or "prestations" or "services";
            yield return new ArticleSource(code, code, l.S(c[1], code), prestation, l.S(c[3]), l.D(c[7]), l.D(c[8]), l.D(c[9]), LigneExcel.Nombre(l.S(c[10])), suivi,
                l.B(c[16], true), l.S(c[17]), parArticle.GetValueOrDefault(code) ?? [])
            {
                FamilleCle = l.S(c[4]), Marque = l.S(c[5]), UniteCode = l.S(c[6]), StockMin = l.D(c[12]), StockMax = l.D(c[13]), FournisseurCle = l.S(c[14]), ReferenceFournisseur = l.S(c[15]),
            };
        }
        // Stocks d'articles absents de la feuille Articles : rattachés aux articles déjà présents dans l'ERP (même code)
        foreach (var (code, st) in parArticle.Where(kv => !vus.Contains(kv.Key)))
            yield return new ArticleSource(code, code, code, false, null, 0, 0, 0, null, TypeSuivi.Aucun, true, null, st);
        // Articles cités par les lignes de factures sans figurer dans la feuille Articles (rattachés à l'article de même code)
        foreach (var (f, col) in new[] { (ModeleExcel.LignesFactures, 1), (ModeleExcel.LignesAchats, 1) })
            foreach (var l in x.Lignes(f))
                if (l.S(f.Colonnes[col]) is { } code && vus.Add(code) && !parArticle.ContainsKey(code))
                    yield return new ArticleSource(code, code, l.S(f.Colonnes[2], code), false, null, f == ModeleExcel.LignesFactures ? l.D(f.Colonnes[4]) : 0,
                        f == ModeleExcel.LignesAchats ? l.D(f.Colonnes[4]) : 0, 0, LigneExcel.Nombre(l.S(f.Colonnes[6])), TypeSuivi.Aucun, true, null, []);
        await Task.CompletedTask;
    }

    static (decimal Ht, decimal Tva) Montants(decimal q, decimal pu, decimal remise, decimal tva)
    {
        var ht = Montant.A3(q * pu * (1 - remise / 100m));
        return (ht, Montant.A3(ht * tva / 100m));
    }

    public async IAsyncEnumerable<FactureSource> Factures(DateOnly? depuis, bool paiements)
    {
        var c = ModeleExcel.Factures.Colonnes; var cl = ModeleExcel.LignesFactures.Colonnes; var cr = ModeleExcel.Reglements.Colonnes;
        var lignes = x.Lignes(ModeleExcel.LignesFactures).Where(l => l.S(cl[0]) != null).ToLookup(l => l.S(cl[0])!, StringComparer.OrdinalIgnoreCase);
        var regs = x.Lignes(ModeleExcel.Reglements).Where(l => l.S(cr[0]) != null).ToLookup(l => l.S(cr[0])!, StringComparer.OrdinalIgnoreCase);
        foreach (var l in x.Lignes(ModeleExcel.Factures))
        {
            var num = l.S(c[0]); var date = l.Date(c[2]); var client = l.S(c[4]);
            if (num == null || date == null || client == null) continue;
            if (depuis != null && date < depuis) continue;
            var statut = Xlsx.Normaliser(l.S(c[6], "validee")) switch { "brouillon" => StatutDocument.Brouillon, "payee" or "paye" or "soldee" or "reglee" => StatutDocument.Paye, _ => StatutDocument.Valide };
            var ls = lignes[num].Select(y =>
            {
                var q = y.D(cl[3], 1); var pu = y.D(cl[4]); var r = y.D(cl[5]); var t = y.D(cl[6]);
                var (ht, tva) = Montants(q, pu, r, t);
                return new LigneFactureSource(y.S(cl[1]), y.S(cl[1]), y.S(cl[2], y.S(cl[1]) ?? "—"), q, pu, r, t, ht, tva, ht + tva);
            }).ToList();
            var timbre = l.D(c[7]);
            var pys = paiements ? regs[num].Select((y, i) => new PaiementSource($"{num}-{i + 1}", y.Date(cr[1]) ?? date.Value, y.D(cr[2]), y.S(cr[3])?.ToUpperInvariant(), y.S(cr[4]))).ToList() : [];
            yield return new FactureSource(num, num, Xlsx.Normaliser(l.S(c[1], "facture")).StartsWith("avoir"), statut, date.Value, l.Date(c[3]), client, l.S(c[5]), l.S(c[8]), ls,
                ls.Sum(y => y.MontantHt), ls.Sum(y => y.MontantTva), timbre, ls.Sum(y => y.MontantTtc) + timbre, pys, null);
        }
        await Task.CompletedTask;
    }

    public async IAsyncEnumerable<TicketSource> Tickets(DateOnly? depuis) { await Task.CompletedTask; yield break; }

    public async IAsyncEnumerable<FactureAchatSource> FacturesAchat(DateOnly? depuis)
    {
        var c = ModeleExcel.FacturesAchat.Colonnes; var cl = ModeleExcel.LignesAchats.Colonnes;
        var lignes = x.Lignes(ModeleExcel.LignesAchats).Where(l => l.S(cl[0]) != null).ToLookup(l => l.S(cl[0])!, StringComparer.OrdinalIgnoreCase);
        foreach (var l in x.Lignes(ModeleExcel.FacturesAchat))
        {
            var num = l.S(c[0]); var date = l.Date(c[3]); var frs = l.S(c[5]);
            if (num == null || date == null || frs == null) continue;
            if (depuis != null && date < depuis) continue;
            var ls = lignes[num].Select(y =>
            {
                var q = y.D(cl[3], 1); var pu = y.D(cl[4]); var r = y.D(cl[5]); var t = y.D(cl[6]);
                var (ht, tva) = Montants(q, pu, r, t);
                return new LigneAchatSource(y.S(cl[1]), y.S(cl[2], y.S(cl[1]) ?? "—"), q, pu, r, t, ht, tva);
            }).ToList();
            var timbre = l.D(c[6]);
            var ttc = ls.Sum(y => y.MontantHt + y.MontantTva) + timbre;
            yield return new FactureAchatSource(num, num, l.S(c[1], num), Xlsx.Normaliser(l.S(c[2], "facture")).StartsWith("avoir"), date.Value, l.Date(c[4]), frs, ls,
                ls.Sum(y => y.MontantHt), ls.Sum(y => y.MontantTva), timbre, ttc, l.D(c[7]), l.B(c[8], false), l.S(c[9]));
        }
        await Task.CompletedTask;
    }
}
