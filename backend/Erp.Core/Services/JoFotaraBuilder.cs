using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>Facture d'origine d'un avoir déjà acceptée par JoFotara : numéro, UUID, total et numéros de ligne.</summary>
public record OrigineJo(string Numero, string Uuid, decimal Total, DateOnly Date, string TypeNom);

/// <summary>Ligne calculée telle qu'envoyée à JoFotara.</summary>
public record LigneJo(int Id, string Nom, decimal Quantite, decimal PrixUnitaire, decimal Remise, decimal Montant, string Categorie, decimal Taux, decimal Taxe);

/// <summary>Résultat de la génération : XML (null si erreurs), erreurs, avertissements, totaux JoFotara, nom du type (ex. 012).</summary>
public record ResultatJo(string? Xml, List<string> Erreurs, List<string> Avertissements, string TypeNom, string TypeCode,
    decimal HorsTaxe, decimal Remises, decimal Taxe, decimal Total, IReadOnlyList<LigneJo> Lignes);

/// <summary>
/// Facture électronique jordanienne JoFotara (Income and Sales Tax Department, guide « API linking » v1.4 du 01/12/2023) :
/// XML UBL 2.1 « reporting:1.0 », type 388 facture / 381 avoir, nom 0PT (P : 1 comptant, 2 à crédit ; T : 1 revenu, 2 ventes
/// générales, 3 ventes spéciales), montants en JOD (attribut currencyID="JO"), compteur ICV, source de revenu, acheteur identifié
/// par NIN (numéro national), PN (numéro personnel, non-Jordanien) ou TN (numéro fiscal). La remise globale est répartie sur les
/// lignes (JoFotara n'accepte pas de remise au niveau du document). Envoi : POST {"invoice": base64(XML)} avec Client-Id et Secret-Key.
/// </summary>
public static class JoFotaraBuilder
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public static readonly XNamespace Ns = "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2";
    public static readonly XNamespace Cac = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
    public static readonly XNamespace Cbc = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";
    public static readonly XNamespace Ext = "urn:oasis:names:specification:ubl:schema:xsd:CommonExtensionComponents-2";

    /// <summary>Taux de taxe générale sur les ventes acceptés par JoFotara (guide p. 41).</summary>
    public static readonly decimal[] TauxAutorises = [0, 1, 2, 3, 4, 5, 7, 8, 10, 16];

    /// <summary>Codes des 12 gouvernorats (ISO 3166-2:JO) acceptés dans CountrySubentityCode.</summary>
    public static readonly (string Code, string Nom, string NomArabe)[] Gouvernorats =
    [
        ("JO-AM", "Amman", "العاصمة"), ("JO-IR", "Irbid", "إربد"), ("JO-AZ", "Zarqa", "الزرقاء"), ("JO-BA", "Balqa", "البلقاء"),
        ("JO-MA", "Mafraq", "المفرق"), ("JO-JA", "Jerash", "جرش"), ("JO-AJ", "Ajloun", "عجلون"), ("JO-MD", "Madaba", "مادبا"),
        ("JO-KA", "Karak", "الكرك"), ("JO-AT", "Tafilah", "الطفيلة"), ("JO-MN", "Ma'an", "معان"), ("JO-AQ", "Aqaba", "العقبة"),
    ];

    public static string Mt(decimal m) => Math.Round(m, 6, MidpointRounding.AwayFromZero).ToString("0.000000", Inv);
    static string Pct(decimal t) => Math.Round(t, 3).ToString("0.##", Inv);
    static string Chiffres(string? s) => Regex.Replace(s ?? "", @"\D", "");

    /// <summary>Code de gouvernorat depuis un code (JO-AM) ou un nom (Amman, العاصمة, Irbid…) ; null si inconnu.</summary>
    public static string? CodeGouvernorat(string? g)
    {
        if (string.IsNullOrWhiteSpace(g)) return null;
        var v = g.Trim();
        foreach (var x in Gouvernorats)
            if (v.Equals(x.Code, StringComparison.OrdinalIgnoreCase) || v.Equals(x.Nom, StringComparison.OrdinalIgnoreCase) || v == x.NomArabe
                || v.Replace("'", "").Equals(x.Nom.Replace("'", ""), StringComparison.OrdinalIgnoreCase))
                return x.Code;
        return null;
    }

    /// <summary>Régime « Ventes » (T=2), « Revenu » (T=1) ou « Special » (T=3).</summary>
    public static int Piste(string? regime) => (regime ?? "").Trim().ToLowerInvariant() switch
    {
        "revenu" or "income" => 1,
        "special" or "spécial" or "speciale" or "spéciale" => 3,
        _ => 2
    };

    /// <summary>Facture à crédit (échéance postérieure à la date, ou condition de paiement à terme) ou au comptant.</summary>
    public static bool ACredit(Document d) =>
        (d.DateEcheance != null && d.DateEcheance > d.Date) || d.ConditionPaiement is { Jours: > 0 } || d.ConditionPaiement is { FinDeMois: true };

    /// <summary>Schéma d'identification de l'acheteur : TN numéro fiscal, NIN numéro national, PN numéro personnel (non-Jordanien).</summary>
    public static (string Schema, string Id) IdentifiantAcheteur(Tier? t)
    {
        if (t == null) return ("TN", "0");
        if (t.TypeIdentifiant == TypeIdentifiant.MatriculeFiscal && Chiffres(t.MatriculeFiscal) is { Length: > 0 } tin) return ("TN", tin);
        var id = Chiffres(t.Identifiant);
        if (id.Length == 0) return ("TN", "0");
        return t.TypeIdentifiant == TypeIdentifiant.Cin ? ("NIN", id) : ("PN", id);
    }

    /// <summary>Lignes JoFotara : remise ligne + part de la remise globale, montant net, taxe = montant × taux.</summary>
    public static List<LigneJo> Lignes(Document d, IReadOnlyDictionary<int, string> categories)
    {
        var res = new List<LigneJo>();
        var g = 1 - d.RemiseGlobalePct / 100m;
        foreach (var l in d.Lignes.OrderBy(x => x.Ordre))
        {
            var q = Math.Abs(l.Quantite);
            var brut = q * l.PrixUnitaireHt;
            var montant = Montant.A3(Math.Abs(l.MontantHt) * g);
            var remise = Math.Max(0, brut - montant);
            var taux = d.ExonereTva ? 0 : l.TauxTvaValeur;
            var cat = d.ExonereTva ? "Z"
                : l.TauxTvaId is int tid && categories.TryGetValue(tid, out var c) && !string.IsNullOrWhiteSpace(c) ? c.Trim().ToUpperInvariant()
                : taux == 0 ? "Z" : "S";
            if (taux > 0) cat = "S";
            res.Add(new LigneJo(l.Ordre, string.IsNullOrWhiteSpace(l.Designation) ? (l.CodeArticle ?? "Article") : l.Designation.Trim(),
                q, l.PrixUnitaireHt, remise, montant, cat, taux, Montant.A3(montant * taux / 100m)));
        }
        return res;
    }

    public static ResultatJo Generer(Document d, Societe soc, Parametres p, string uuid, int icv,
        IReadOnlyDictionary<int, string> categories, OrigineJo? origine = null, DateOnly? aujourdhui = null)
    {
        var err = new List<string>(); var av = new List<string>();
        var avoir = d.Type == TypeDocument.Avoir;
        var piste = Piste(p.JoFotaraRegime);
        var credit = avoir && origine != null ? origine.TypeNom.Length == 3 && origine.TypeNom[1] == '2' : ACredit(d);
        var typeNom = $"0{(credit ? 2 : 1)}{piste}";
        var typeCode = avoir ? "381" : "388";
        var taxe = piste != 1;
        var lignes = Lignes(d, categories);

        if (d.Type is TypeDocument.Devis or TypeDocument.Commande) err.Add("Un devis ou une commande ne se déclare pas à JoFotara.");
        if (string.IsNullOrWhiteSpace(d.Numero)) err.Add("La pièce doit être validée (numéro attribué) avant l'envoi à JoFotara.");
        if (lignes.Count == 0) err.Add("La pièce ne comporte aucune ligne.");
        var tin = Chiffres(soc.MatriculeFiscal);
        if (tin.Length == 0) err.Add("Numéro fiscal (TIN) de la société manquant : Paramétrage › Société.");
        if (string.IsNullOrWhiteSpace(soc.RaisonSociale)) err.Add("Raison sociale de la société manquante.");
        var seq = Chiffres(p.JoFotaraSequenceRevenu);
        if (seq.Length == 0) err.Add("Séquence de la source de revenu manquante : Paramétrage › Paramètres généraux › JoFotara.");
        if (piste == 2 && string.IsNullOrWhiteSpace(soc.NumeroTaxeVentes))
            av.Add("Régime « ventes générales » choisi mais le numéro d'enregistrement à la taxe sur les ventes de la société est vide.");
        if (piste == 3) av.Add("Régime « ventes spéciales » : la taxe spéciale n'est pas gérée par l'ERP, elle est déclarée à 0.");
        if (aujourdhui is { } auj && d.Date > auj) av.Add("La date de la pièce est dans le futur.");
        foreach (var l in lignes)
        {
            if (l.Quantite <= 0) err.Add($"Ligne {l.Id} : quantité nulle (JoFotara exige une quantité positive).");
            if (l.PrixUnitaire < 0) err.Add($"Ligne {l.Id} : prix négatif (les montants JoFotara sont toujours positifs).");
            if (!taxe) continue;
            if (!TauxAutorises.Contains(l.Taux)) err.Add($"Ligne {l.Id} : taux {l.Taux:0.##} % refusé par JoFotara (0, 1, 2, 3, 4, 5, 7, 8, 10 ou 16 %).");
            if (l.Categorie is not ("S" or "Z" or "O")) err.Add($"Ligne {l.Id} : catégorie de taxe « {l.Categorie} » inconnue (S, Z ou O).");
            else if ((l.Categorie == "S") != (l.Taux > 0)) err.Add($"Ligne {l.Id} : la catégorie S correspond à un taux positif, Z (exonéré) et O (taux zéro) à 0 %.");
        }

        var horsTaxe = lignes.Sum(l => l.Quantite * l.PrixUnitaire);
        var remises = lignes.Sum(l => l.Remise);
        var totalTaxe = taxe ? lignes.Sum(l => l.Taxe) : 0;
        var total = horsTaxe - remises + totalTaxe;
        var ecart = Math.Abs(Montant.A3(total) - Math.Abs(d.TotalTtc - d.MontantTimbre));
        if (ecart > 0.010m) av.Add($"Total JoFotara {Montant.A3(total):0.000} différent du total de la pièce {Math.Abs(d.TotalTtc - d.MontantTimbre):0.000} (arrondis de taxe).");
        if (d.MontantTimbre != 0) av.Add("Le timbre fiscal (règle tunisienne) n'est pas transmis à JoFotara : désactivez-le en Jordanie.");

        var t = d.Tier;
        var (schema, idAch) = IdentifiantAcheteur(t);
        var nomAch = (t?.NomComplet ?? d.ClientNom ?? "").Trim();
        var anonyme = idAch == "0";
        var seuil = p.JoFotaraSeuilAcheteurNomme > 0 ? p.JoFotaraSeuilAcheteurNomme : 10000m;
        if (credit || total > seuil)
        {
            if (nomAch.Length == 0) err.Add($"Nom de l'acheteur obligatoire (facture à crédit ou au comptant de plus de {seuil:0} JOD).");
            if (anonyme) av.Add("Acheteur sans numéro fiscal ni numéro national : renseignez-le sur la fiche du tiers.");
        }

        if (avoir)
        {
            if (origine == null) err.Add("Avoir : la facture d'origine doit d'abord être acceptée par JoFotara (référence et UUID).");
            else
            {
                if (total > origine.Total + 0.001m) err.Add("Avoir : le total dépasse celui de la facture d'origine.");
                if (d.Date < origine.Date) err.Add("Avoir : daté avant la facture d'origine.");
            }
            if (string.IsNullOrWhiteSpace(d.Objet) && string.IsNullOrWhiteSpace(d.Notes)) err.Add("Avoir : motif du retour obligatoire (objet ou notes de l'avoir).");
        }
        if (err.Count > 0) return new ResultatJo(null, err, av, typeNom, typeCode, horsTaxe, remises, totalTaxe, total, lignes);

        XElement J(XName n, decimal v) => new(n, new XAttribute("currencyID", "JO"), Mt(v));
        XElement Cat(string id, decimal? pct, string schema5153) => new(Cac + "TaxCategory",
            new XElement(Cbc + "ID", new XAttribute("schemeAgencyID", "6"), new XAttribute("schemeID", "UN/ECE 5305"), id),
            pct == null ? null : new XElement(Cbc + "Percent", Pct(pct.Value)),
            new XElement(Cac + "TaxScheme", new XElement(Cbc + "ID", new XAttribute("schemeAgencyID", "6"), new XAttribute("schemeID", "UN/ECE 5153"), schema5153)));
        var retourVentes = avoir && piste == 2;

        var racine = new XElement(Ns + "Invoice",
            new XAttribute(XNamespace.Xmlns + "cac", Cac), new XAttribute(XNamespace.Xmlns + "cbc", Cbc), new XAttribute(XNamespace.Xmlns + "ext", Ext),
            new XElement(Cbc + "ProfileID", "reporting:1.0"),
            new XElement(Cbc + "ID", d.Numero),
            new XElement(Cbc + "UUID", uuid),
            new XElement(Cbc + "IssueDate", d.Date.ToString("yyyy-MM-dd", Inv)),
            new XElement(Cbc + "InvoiceTypeCode", new XAttribute("name", typeNom), typeCode),
            string.IsNullOrWhiteSpace(d.Objet) || avoir ? null : new XElement(Cbc + "Note", d.Objet!.Trim()),
            new XElement(Cbc + "DocumentCurrencyCode", "JOD"),
            new XElement(Cbc + "TaxCurrencyCode", "JOD"),
            origine == null ? null : new XElement(Cac + "BillingReference", new XElement(Cac + "InvoiceDocumentReference",
                new XElement(Cbc + "ID", origine.Numero), new XElement(Cbc + "UUID", origine.Uuid), new XElement(Cbc + "DocumentDescription", Mt(origine.Total)))),
            new XElement(Cac + "AdditionalDocumentReference", new XElement(Cbc + "ID", "ICV"), new XElement(Cbc + "UUID", icv.ToString(Inv))),
            new XElement(Cac + "AccountingSupplierParty", new XElement(Cac + "Party",
                new XElement(Cac + "PostalAddress", new XElement(Cac + "Country", new XElement(Cbc + "IdentificationCode", "JO"))),
                new XElement(Cac + "PartyTaxScheme", new XElement(Cbc + "CompanyID", tin), new XElement(Cac + "TaxScheme", new XElement(Cbc + "ID", "VAT"))),
                new XElement(Cac + "PartyLegalEntity", new XElement(Cbc + "RegistrationName", soc.RaisonSociale.Trim())))),
            new XElement(Cac + "AccountingCustomerParty",
                new XElement(Cac + "Party",
                    new XElement(Cac + "PartyIdentification", new XElement(Cbc + "ID", new XAttribute("schemeID", schema), idAch)),
                    new XElement(Cac + "PostalAddress",
                        string.IsNullOrWhiteSpace(t?.CodePostal) ? null : new XElement(Cbc + "PostalZone", t!.CodePostal!.Trim()),
                        taxe && CodeGouvernorat(t?.Gouvernorat) is { } gouv ? new XElement(Cbc + "CountrySubentityCode", gouv) : null,
                        new XElement(Cac + "Country", new XElement(Cbc + "IdentificationCode", "JO"))),
                    new XElement(Cac + "PartyTaxScheme", taxe ? new XElement(Cbc + "CompanyID", idAch) : null, new XElement(Cac + "TaxScheme", new XElement(Cbc + "ID", "VAT"))),
                    nomAch.Length == 0 ? null : new XElement(Cac + "PartyLegalEntity", new XElement(Cbc + "RegistrationName", nomAch))),
                string.IsNullOrWhiteSpace(t?.Telephone ?? t?.Mobile) ? null
                    : new XElement(Cac + "AccountingContact", new XElement(Cbc + "Telephone", Chiffres(t!.Telephone ?? t.Mobile)))),
            new XElement(Cac + "SellerSupplierParty", new XElement(Cac + "Party", new XElement(Cac + "PartyIdentification", new XElement(Cbc + "ID", seq)))),
            !avoir ? null : new XElement(Cac + "PaymentMeans",
                new XElement(Cbc + "PaymentMeansCode", new XAttribute("listID", "UN/ECE 4461"), "10"),
                new XElement(Cbc + "InstructionNote", (d.Objet ?? d.Notes ?? "").Trim())),
            new XElement(Cac + "AllowanceCharge",
                new XElement(Cbc + "ChargeIndicator", "false"), new XElement(Cbc + "AllowanceChargeReason", "discount"), J(Cbc + "Amount", remises)),
            !taxe ? null : new XElement(Cac + "TaxTotal", J(Cbc + "TaxAmount", totalTaxe),
                retourVentes ? lignes.GroupBy(l => (l.Categorie, l.Taux)).Select(gr => new XElement(Cac + "TaxSubtotal",
                    J(Cbc + "TaxableAmount", gr.Sum(l => l.Montant)), J(Cbc + "TaxAmount", gr.Sum(l => l.Taxe)), Cat(gr.Key.Categorie, gr.Key.Taux, "VAT"))) : null),
            new XElement(Cac + "LegalMonetaryTotal",
                J(Cbc + "TaxExclusiveAmount", horsTaxe), J(Cbc + "TaxInclusiveAmount", total), J(Cbc + "AllowanceTotalAmount", remises),
                retourVentes ? J(Cbc + "PrepaidAmount", 0) : null, J(Cbc + "PayableAmount", total)),
            lignes.Select(l => new XElement(Cac + "InvoiceLine",
                new XElement(Cbc + "ID", l.Id.ToString(Inv)),
                new XElement(Cbc + "InvoicedQuantity", new XAttribute("unitCode", "PCE"), Mt(l.Quantite)),
                J(Cbc + "LineExtensionAmount", l.Montant),
                !taxe ? null : new XElement(Cac + "TaxTotal", J(Cbc + "TaxAmount", l.Taxe), J(Cbc + "RoundingAmount", l.Montant + l.Taxe),
                    piste == 3 ? new XElement(Cac + "TaxSubtotal", J(Cbc + "TaxableAmount", l.Montant), J(Cbc + "TaxAmount", 0), Cat("S", null, "OTH")) : null,
                    new XElement(Cac + "TaxSubtotal", retourVentes || piste == 3 ? J(Cbc + "TaxableAmount", l.Montant) : null, J(Cbc + "TaxAmount", l.Taxe), Cat(l.Categorie, l.Taux, "VAT"))),
                new XElement(Cac + "Item", new XElement(Cbc + "Name", l.Nom)),
                new XElement(Cac + "Price", J(Cbc + "PriceAmount", l.PrixUnitaire),
                    retourVentes ? new XElement(Cbc + "BaseQuantity", new XAttribute("unitCode", "C62"), "1") : null,
                    new XElement(Cac + "AllowanceCharge", new XElement(Cbc + "ChargeIndicator", "false"),
                        new XElement(Cbc + "AllowanceChargeReason", "DISCOUNT"), J(Cbc + "Amount", l.Remise))))));

        var xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + racine.ToString(SaveOptions.None);
        return new ResultatJo(xml, err, av, typeNom, typeCode, horsTaxe, remises, totalTaxe, total, lignes);
    }

    /// <summary>Corps de la requête JoFotara : {"invoice": base64(UTF-8 XML)}.</summary>
    public static string Corps(string xml) =>
        System.Text.Json.JsonSerializer.Serialize(new { invoice = Convert.ToBase64String(Encoding.UTF8.GetBytes(xml)) });

    /// <summary>
    /// Lecture prudente de la réponse (guide p. 81, format d'erreur non documenté) : acceptée seulement si HTTP 2xx, statut de succès
    /// et QR code présents ; rejetée seulement avec une preuve explicite ; sinon inconnue (on garde XML, UUID et ICV pour vérifier).
    /// </summary>
    public static (string Etat, string? Qr, string Message) LireReponse(int http, string corps)
    {
        string? qr = null, statut = null, resultat = null; var erreurs = new List<string>();
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(corps);
            var r = doc.RootElement;
            string? S(System.Text.Json.JsonElement e, string n) =>
                e.ValueKind == System.Text.Json.JsonValueKind.Object && e.TryGetProperty(n, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
            qr = S(r, "EINV_QR"); statut = S(r, "EINV_STATUS");
            if (r.ValueKind == System.Text.Json.JsonValueKind.Object && r.TryGetProperty("EINV_RESULTS", out var res))
            {
                resultat = S(res, "status");
                if (res.ValueKind == System.Text.Json.JsonValueKind.Object && res.TryGetProperty("ERRORS", out var es) && es.ValueKind == System.Text.Json.JsonValueKind.Array)
                    foreach (var e in es.EnumerateArray())
                        erreurs.Add(e.ValueKind == System.Text.Json.JsonValueKind.Object
                            ? string.Join(" — ", new[] { S(e, "EINV_CODE"), S(e, "EINV_MESSAGE") ?? S(e, "message") }.Where(x => !string.IsNullOrWhiteSpace(x)))
                            : e.ToString());
            }
        }
        catch (System.Text.Json.JsonException) { }
        var ok = http is >= 200 and < 300;
        var succes = string.Equals(statut, "SUBMITTED", StringComparison.OrdinalIgnoreCase) || string.Equals(resultat, "PASS", StringComparison.OrdinalIgnoreCase);
        if (ok && succes && !string.IsNullOrWhiteSpace(qr)) return ("Accepte", qr, "Facture acceptée par JoFotara.");
        var rejet = string.Equals(statut, "NOT_SUBMITTED", StringComparison.OrdinalIgnoreCase) || string.Equals(resultat, "ERROR", StringComparison.OrdinalIgnoreCase)
                    || erreurs.Count > 0 || http is 400 or 422;
        if (rejet && string.IsNullOrWhiteSpace(qr))
            return ("Rejete", null, "Refusée par JoFotara" + (erreurs.Count > 0 ? " : " + string.Join(" ; ", erreurs) : $" (HTTP {http})."));
        if (http is 401 or 403) return ("Erreur", null, $"Accès refusé par JoFotara (HTTP {http}) : vérifiez le Client-Id et la Secret-Key.");
        return ("Inconnu", qr, $"Réponse JoFotara non concluante (HTTP {http}) : vérifiez sur le portail avant tout renvoi (même XML, même UUID, même ICV).");
    }
}
