using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Erp.Core.Services;

/// <summary>Colonne d'une feuille à écrire : en-tête, largeur (en caractères) et format (« texte », « date », « montant », « nombre »).</summary>
public record ColonneXlsx(string Entete, double Largeur = 16, string Format = "texte", string? Note = null);

/// <summary>Feuille à écrire : nom (31 caractères au plus), colonnes et lignes de valeurs.</summary>
public record FeuilleXlsx(string Nom, IReadOnlyList<ColonneXlsx> Colonnes, IEnumerable<object?[]> Lignes);

/// <summary>Feuille lue : nom et cellules (texte, dates en « aaaa-mm-jj », nombres en notation invariante), ligne par ligne.</summary>
public record FeuilleLue(string Nom, List<string?[]> Lignes)
{
    /// <summary>Lignes sous la première ligne (en-têtes), en dictionnaire « en-tête normalisé » → valeur ; lignes vides ignorées.</summary>
    public (List<string> Entetes, List<Dictionary<string, string?>> Lignes) Tableau()
    {
        if (Lignes.Count == 0) return ([], []);
        var entetes = Lignes[0].Select(x => Xlsx.Normaliser(x ?? "")).ToList();
        var res = new List<Dictionary<string, string?>>();
        foreach (var l in Lignes.Skip(1))
        {
            if (l.All(string.IsNullOrWhiteSpace)) continue;
            var d = new Dictionary<string, string?>();
            for (var i = 0; i < entetes.Count; i++)
                if (entetes[i] != "" && !d.ContainsKey(entetes[i])) d[entetes[i]] = i < l.Length ? l[i]?.Trim() : null;
            if (d.Values.Any(x => !string.IsNullOrWhiteSpace(x))) res.Add(d);
        }
        return (entetes.Where(x => x != "").ToList(), res);
    }
}

/// <summary>
/// Lecture et écriture de classeurs Excel (.xlsx, Office Open XML) sans dépendance : valeurs, dates, formats de base,
/// ligne d'en-tête figée avec filtre. Suffisant pour les modèles d'import et les exports de données.
/// </summary>
public static class Xlsx
{
    static readonly XNamespace Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static readonly XNamespace NsR = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    static readonly XNamespace NsRel = "http://schemas.openxmlformats.org/package/2006/relationships";
    static readonly DateTime Origine = new(1899, 12, 30);

    /// <summary>En-tête comparable : minuscules, sans accents, espaces ni ponctuation (« N° de TVA » → « ndetva »).</summary>
    public static string Normaliser(string s)
    {
        var d = s.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c)) sb.Append(c);
        return sb.ToString();
    }

    public static double SerieExcel(DateTime d) => (d - Origine).TotalDays;
    public static DateTime DepuisSerie(double s) => Origine.AddDays(s);

    // ------------------------------------------------------------------ Lecture
    public static List<FeuilleLue> Lire(Stream flux)
    {
        using var zip = new ZipArchive(flux, ZipArchiveMode.Read, leaveOpen: true);
        XDocument Doc(string chemin)
        {
            var e = zip.GetEntry(chemin) ?? throw new InvalidDataException($"Fichier Excel incomplet ({chemin}).");
            using var s = e.Open();
            return XDocument.Load(s, LoadOptions.PreserveWhitespace);
        }
        if (zip.GetEntry("xl/workbook.xml") == null) throw new InvalidDataException("Ce fichier n'est pas un classeur Excel .xlsx (enregistrez-le au format « Classeur Excel (.xlsx) »).");
        var partages = zip.GetEntry("xl/sharedStrings.xml") == null ? []
            : Doc("xl/sharedStrings.xml").Root!.Elements(Ns + "si").Select(si => string.Concat(si.Descendants(Ns + "t").Select(t => t.Value))).ToList();
        var stylesDate = StylesDate(zip.GetEntry("xl/styles.xml") == null ? null : Doc("xl/styles.xml"));
        var rels = Doc("xl/_rels/workbook.xml.rels").Root!.Elements(NsRel + "Relationship")
            .ToDictionary(r => (string)r.Attribute("Id")!, r => (string)r.Attribute("Target")!);
        var res = new List<FeuilleLue>();
        foreach (var f in Doc("xl/workbook.xml").Root!.Element(Ns + "sheets")!.Elements(Ns + "sheet"))
        {
            var cible = rels[(string)f.Attribute(NsR + "id")!];
            var chemin = cible.StartsWith('/') ? cible.TrimStart('/') : "xl/" + cible;
            if (zip.GetEntry(chemin) == null) continue;
            var lignes = new List<string?[]>();
            foreach (var row in Doc(chemin).Root!.Element(Ns + "sheetData")?.Elements(Ns + "row") ?? [])
            {
                var num = (int?)row.Attribute("r") ?? lignes.Count + 1;
                while (lignes.Count < num - 1) lignes.Add([]);
                var cellules = new List<string?>();
                var col = 0;
                foreach (var c in row.Elements(Ns + "c"))
                {
                    var r = (string?)c.Attribute("r");
                    if (r != null) col = Colonne(r);
                    while (cellules.Count < col) cellules.Add(null);
                    cellules.Add(Valeur(c, partages, stylesDate));
                    col++;
                }
                lignes.Add(cellules.ToArray());
            }
            res.Add(new FeuilleLue((string)f.Attribute("name")!, lignes));
        }
        return res;
    }

    static int Colonne(string reference)
    {
        var n = 0;
        foreach (var ch in reference)
        {
            if (!char.IsLetter(ch)) break;
            n = n * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
        }
        return n - 1;
    }

    static string? Valeur(XElement c, List<string> partages, HashSet<int> stylesDate)
    {
        var t = (string?)c.Attribute("t");
        var v = c.Element(Ns + "v")?.Value;
        switch (t)
        {
            case "s": return int.TryParse(v, out var i) && i < partages.Count ? partages[i] : null;
            case "inlineStr": return string.Concat(c.Element(Ns + "is")?.Descendants(Ns + "t").Select(x => x.Value) ?? []);
            case "b": return v == "1" ? "Oui" : "Non";
            case "str": case "e": return v;
        }
        if (v == null) return null;
        var style = (int?)c.Attribute("s") ?? 0;
        if (stylesDate.Contains(style) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var serie))
        {
            var d = DepuisSerie(serie);
            return d.TimeOfDay == TimeSpan.Zero ? d.ToString("yyyy-MM-dd") : d.ToString("yyyy-MM-dd HH:mm");
        }
        // Nombre : sans exposant ni décimales parasites (0.1 + 0.2)
        return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)
            ? ((decimal)Math.Round(n, 6)).ToString(CultureInfo.InvariantCulture) : v;
    }

    /// <summary>Index des styles de cellule dont le format est une date (formats intégrés 14 à 22, 45 à 47, ou format personnalisé j/m/a).</summary>
    static HashSet<int> StylesDate(XDocument? styles)
    {
        var res = new HashSet<int>();
        if (styles == null) return res;
        var dates = new HashSet<int>(Enumerable.Range(14, 9).Concat([45, 46, 47]));
        foreach (var f in styles.Root!.Element(Ns + "numFmts")?.Elements(Ns + "numFmt") ?? [])
        {
            var code = System.Text.RegularExpressions.Regex.Replace((string?)f.Attribute("formatCode") ?? "", "\"[^\"]*\"|\\[[^\\]]*\\]", "").ToLowerInvariant();
            if (code.Contains('d') || code.Contains('y') || (code.Contains('m') && !code.Contains('0') && !code.Contains('#'))) dates.Add((int)f.Attribute("numFmtId")!);
        }
        var i = 0;
        foreach (var xf in styles.Root!.Element(Ns + "cellXfs")?.Elements(Ns + "xf") ?? [])
        {
            if (dates.Contains((int?)xf.Attribute("numFmtId") ?? 0)) res.Add(i);
            i++;
        }
        return res;
    }

    // ------------------------------------------------------------------ Écriture
    public static byte[] Ecrire(IEnumerable<FeuilleXlsx> feuilles)
    {
        var liste = feuilles.ToList();
        if (liste.Count == 0) throw new ArgumentException("Aucune feuille.");
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Ajouter(string chemin, string contenu)
            {
                using var w = new StreamWriter(zip.CreateEntry(chemin, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
                w.Write(contenu);
            }
            var noms = new List<string>();
            foreach (var f in liste)
            {
                var n = new string(f.Nom.Where(c => !"[]:*?/\\".Contains(c)).ToArray()).Trim();
                if (n.Length > 31) n = n[..31];
                if (n == "") n = "Feuille";
                var b = n; var k = 2;
                while (noms.Contains(n, StringComparer.OrdinalIgnoreCase)) n = (b.Length > 28 ? b[..28] : b) + $" {k++}";
                noms.Add(n);
            }
            var sb = new StringBuilder();
            sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>""");
            for (var i = 1; i <= liste.Count; i++) sb.Append($"""<Override PartName="/xl/worksheets/sheet{i}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
            sb.Append("</Types>");
            Ajouter("[Content_Types].xml", sb.ToString());
            Ajouter("_rels/.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            sb.Clear().Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets>""");
            for (var i = 0; i < liste.Count; i++) sb.Append($"""<sheet name="{Echapper(noms[i])}" sheetId="{i + 1}" r:id="rId{i + 1}"/>""");
            sb.Append("</sheets></workbook>");
            Ajouter("xl/workbook.xml", sb.ToString());
            sb.Clear().Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
            for (var i = 0; i < liste.Count; i++) sb.Append($"""<Relationship Id="rId{i + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet{i + 1}.xml"/>""");
            sb.Append($"""<Relationship Id="rId{liste.Count + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>""");
            Ajouter("xl/_rels/workbook.xml.rels", sb.ToString());
            // Styles : 0 normal, 1 en-tête, 2 date, 3 montant (3 décimales), 4 nombre, 5 texte (@)
            Ajouter("xl/styles.xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><numFmts count="2"><numFmt numFmtId="164" formatCode="dd/mm/yyyy"/><numFmt numFmtId="165" formatCode="#,##0.000"/></numFmts><fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font></fonts><fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF0F766E"/><bgColor indexed="64"/></patternFill></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="6"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/><xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="165" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="49" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""");
            for (var i = 0; i < liste.Count; i++) Ajouter($"xl/worksheets/sheet{i + 1}.xml", Feuille(liste[i]));
        }
        return ms.ToArray();
    }

    static string Feuille(FeuilleXlsx f)
    {
        var sb = new StringBuilder();
        var nbCol = Math.Max(1, f.Colonnes.Count);
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">""");
        sb.Append("""<sheetViews><sheetView workbookViewId="0"><pane ySplit="1" topLeftCell="A2" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>""");
        sb.Append("<cols>");
        for (var i = 0; i < f.Colonnes.Count; i++) sb.Append($"""<col min="{i + 1}" max="{i + 1}" width="{f.Colonnes[i].Largeur.ToString(CultureInfo.InvariantCulture)}" customWidth="1"/>""");
        sb.Append("</cols><sheetData>");
        sb.Append("""<row r="1">""");
        for (var i = 0; i < f.Colonnes.Count; i++) sb.Append($"""<c r="{Ref(i, 1)}" t="inlineStr" s="1"><is><t>{Echapper(f.Colonnes[i].Entete)}</t></is></c>""");
        sb.Append("</row>");
        var r = 1;
        foreach (var ligne in f.Lignes)
        {
            r++;
            sb.Append($"""<row r="{r}">""");
            for (var i = 0; i < ligne.Length && i < nbCol; i++)
            {
                var v = ligne[i];
                if (v == null || v is string { Length: 0 }) continue;
                var format = i < f.Colonnes.Count ? f.Colonnes[i].Format : "texte";
                var rf = Ref(i, r);
                switch (v)
                {
                    case DateOnly d: sb.Append($"""<c r="{rf}" s="2"><v>{SerieExcel(d.ToDateTime(TimeOnly.MinValue)).ToString(CultureInfo.InvariantCulture)}</v></c>"""); break;
                    case DateTime dt: sb.Append($"""<c r="{rf}" s="2"><v>{SerieExcel(dt.Date).ToString(CultureInfo.InvariantCulture)}</v></c>"""); break;
                    case bool b: sb.Append($"""<c r="{rf}" t="inlineStr"><is><t>{(b ? "Oui" : "Non")}</t></is></c>"""); break;
                    case decimal or double or float or int or long or short:
                        var n = Convert.ToDecimal(v, CultureInfo.InvariantCulture);
                        sb.Append($"""<c r="{rf}" s="{(format == "montant" ? 3 : 4)}"><v>{n.ToString(CultureInfo.InvariantCulture)}</v></c>""");
                        break;
                    default:
                        var s = Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
                        sb.Append($"""<c r="{rf}" t="inlineStr"{(format == "texte" ? " s=\"5\"" : "")}><is><t xml:space="preserve">{Echapper(s)}</t></is></c>""");
                        break;
                }
            }
            sb.Append("</row>");
        }
        sb.Append("</sheetData>");
        sb.Append($"""<autoFilter ref="A1:{Ref(nbCol - 1, Math.Max(r, 1))}"/>""");
        sb.Append("</worksheet>");
        return sb.ToString();
    }

    static string Ref(int col, int ligne)
    {
        var s = "";
        for (var c = col + 1; c > 0; c = (c - 1) / 26) s = (char)('A' + (c - 1) % 26) + s;
        return s + ligne;
    }

    static string Echapper(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
        {
            if (!XmlConvert.IsXmlChar(c) && !char.IsSurrogate(c)) continue;   // caractères de contrôle interdits en XML
            sb.Append(c switch { '<' => "&lt;", '>' => "&gt;", '&' => "&amp;", '"' => "&quot;", _ => c.ToString() });
        }
        return sb.ToString();
    }
}
