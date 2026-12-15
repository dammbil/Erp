using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Erp.Core.Services;

public class ErreurModeleWord(string message) : Exception(message);

/// <summary>
/// Fusion de modèles Word (.docx) sans dépendance : les champs s'écrivent <c>{{employe.nom}}</c> dans le texte, ou sont des champs
/// de publipostage Word (MERGEFIELD employe_nom). Une ligne de tableau qui contient un champ de liste (<c>{{ligne.libelle}}</c>)
/// est répétée pour chaque élément de la liste. La mise en forme du modèle (polices, tableaux, en-têtes, pieds, logo) est conservée.
/// </summary>
public static class ModeleWord
{
    static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    static readonly XNamespace XmlNs = "http://www.w3.org/XML/1998/namespace";
    static readonly Regex Accolades = new(@"\{\{\s*([^{}]+?)\s*\}\}", RegexOptions.Compiled);
    static readonly Regex Fusion = new(@"^\s*MERGEFIELD\s+(?:""([^""]+)""|(\S+))", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Forme comparable d'un nom de champ : minuscules, sans accents, points, espaces et tirets remplacés par « _ ».</summary>
    public static string Cle(string nom)
    {
        var d = nom.Trim().Trim('«', '»').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '_');
        }
        return Regex.Replace(sb.ToString(), "_+", "_").Trim('_');
    }

    static bool EstPartie(string nom) => nom == "word/document.xml" || Regex.IsMatch(nom, @"^word/(header|footer|footnotes|endnotes)\d*\.xml$");

    static XDocument LirePartie(ZipArchiveEntry e)
    {
        using var s = e.Open();
        return XDocument.Load(s, LoadOptions.PreserveWhitespace);
    }

    static void Controler(ZipArchive zip)
    {
        if (zip.GetEntry("word/document.xml") == null) throw new ErreurModeleWord("Ce fichier n'est pas un document Word .docx (enregistrez-le au format « Document Word (.docx) »).");
    }

    static ZipArchive Ouvrir(Stream s, ZipArchiveMode mode)
    {
        try { return new ZipArchive(s, mode, leaveOpen: true); }
        catch (InvalidDataException) { throw new ErreurModeleWord("Ce fichier n'est pas un document Word .docx (enregistrez-le au format « Document Word (.docx) »)."); }
    }

    /// <summary>Champs utilisés par le modèle (formes comparables, sans doublon), pour contrôler un modèle à l'import.</summary>
    public static List<string> Champs(byte[] docx)
    {
        using var ms = new MemoryStream(docx);
        using var zip = Ouvrir(ms, ZipArchiveMode.Read);
        Controler(zip);
        var res = new List<string>();
        foreach (var e in zip.Entries.Where(e => EstPartie(e.FullName)))
        {
            var doc = LirePartie(e);
            foreach (var p in doc.Descendants(W + "p"))
            {
                var texte = string.Concat(Textes(p).Select(t => t.Value));
                res.AddRange(Accolades.Matches(texte).Select(m => Cle(m.Groups[1].Value)));
            }
            foreach (var f in doc.Descendants(W + "fldSimple"))
                if (NomFusion((string?)f.Attribute(W + "instr")) is { } n) res.Add(n);
            foreach (var p in doc.Descendants(W + "p"))
                foreach (var (_, _, instr) in ChampsComplexes(p.Descendants(W + "r").ToList()))
                    if (NomFusion(instr) is { } n) res.Add(n);
        }
        return res.Distinct().ToList();
    }

    /// <summary>
    /// Remplit le modèle. <paramref name="valeur"/> reçoit la forme comparable du champ et renvoie null pour un champ inconnu
    /// (laissé tel quel, pour que l'oubli se voie). <paramref name="listes"/> : lignes de tableau à répéter (clé = nom de la liste, ex. « ligne »).
    /// </summary>
    public static byte[] Fusionner(byte[] docx, Func<string, string?> valeur, IReadOnlyDictionary<string, List<Dictionary<string, string?>>>? listes = null)
    {
        var sortie = new MemoryStream();
        sortie.Write(docx);
        sortie.Position = 0;
        using (var zip = Ouvrir(sortie, ZipArchiveMode.Update))
        {
            Controler(zip);
            foreach (var e in zip.Entries.Where(e => EstPartie(e.FullName)).ToList())
            {
                var doc = LirePartie(e);
                if (listes != null)
                    foreach (var (nom, elements) in listes)
                        RepeterLignes(doc.Root!, Cle(nom), elements, valeur);
                Remplacer(doc.Root!, valeur);
                var nomEntree = e.FullName;
                e.Delete();
                var n = zip.CreateEntry(nomEntree, CompressionLevel.Optimal);
                using var s = n.Open();
                doc.Save(s, SaveOptions.DisableFormatting);
            }
        }
        return sortie.ToArray();
    }

    static IEnumerable<XElement> Textes(XElement p) =>
        p.Descendants(W + "t").Where(t => t.Ancestors(W + "p").FirstOrDefault() == p);

    static void RepeterLignes(XElement racine, string liste, List<Dictionary<string, string?>> elements, Func<string, string?> valeur)
    {
        var prefixe = liste + "_";
        foreach (var tr in racine.Descendants(W + "tr").ToList())
        {
            if (tr.Parent == null) continue;
            var texte = string.Concat(tr.Descendants(W + "t").Select(t => t.Value)) + " " + string.Concat(tr.Descendants(W + "instrText").Select(t => t.Value))
                        + " " + string.Concat(tr.Descendants(W + "fldSimple").Select(f => (string?)f.Attribute(W + "instr")));
            var cles = Accolades.Matches(texte).Select(m => Cle(m.Groups[1].Value))
                .Concat(Regex.Matches(texte, @"MERGEFIELD\s+""?([^""\s\\]+)", RegexOptions.IgnoreCase).Select(m => Cle(m.Groups[1].Value)));
            if (!cles.Any(c => c.StartsWith(prefixe))) continue;
            foreach (var el in elements)
            {
                var copie = new XElement(tr);
                var d = el.ToDictionary(k => Cle(k.Key), k => k.Value);
                Remplacer(copie, k => d.TryGetValue(k, out var v) ? v ?? "" : k.StartsWith(prefixe) ? "" : valeur(k));
                tr.AddBeforeSelf(copie);
            }
            tr.Remove();
        }
    }

    static void Remplacer(XElement portee, Func<string, string?> valeur)
    {
        foreach (var p in portee.DescendantsAndSelf(W + "p").ToList())
        {
            ChampsFusion(p, valeur);
            ChampsAccolades(p, valeur);
        }
    }

    /// <summary>Remplace {{champ}} même quand Word a découpé le texte en plusieurs morceaux (mise en forme du premier morceau conservée).</summary>
    static void ChampsAccolades(XElement p, Func<string, string?> valeur)
    {
        var t = Textes(p).ToList();
        if (t.Count == 0) return;
        var debuts = new int[t.Count];
        for (int i = 0, pos = 0; i < t.Count; pos += t[i].Value.Length, i++) debuts[i] = pos;
        var complet = string.Concat(t.Select(x => x.Value));
        var trouves = Accolades.Matches(complet).Cast<Match>().Reverse().ToList();
        if (trouves.Count == 0) return;
        int Noeud(int position)
        {
            for (var i = t.Count - 1; i >= 0; i--) if (debuts[i] <= position && (t[i].Value.Length > 0 || i == 0)) return i;
            return 0;
        }
        foreach (var m in trouves)
        {
            var v = valeur(Cle(m.Groups[1].Value));
            if (v == null) continue;
            var s = m.Index; var f = m.Index + m.Length - 1;
            int a = Noeud(s), b = Noeud(f);
            int oa = s - debuts[a], ob = f - debuts[b];
            if (a == b) t[a].Value = t[a].Value[..oa] + v + t[a].Value[(ob + 1)..];
            else
            {
                t[a].Value = t[a].Value[..oa] + v;
                for (var i = a + 1; i < b; i++) t[i].Value = "";
                t[b].Value = t[b].Value[(ob + 1)..];
            }
        }
        foreach (var x in t)
        {
            x.SetAttributeValue(XmlNs + "space", "preserve");
            if (x.Value.Contains('\n')) Couper(x);
        }
    }

    /// <summary>Un texte sur plusieurs lignes devient des morceaux séparés par des sauts de ligne Word.</summary>
    static void Couper(XElement t)
    {
        var lignes = t.Value.Replace("\r", "").Split('\n');
        var noeuds = new List<XElement>();
        for (var i = 0; i < lignes.Length; i++)
        {
            if (i > 0) noeuds.Add(new XElement(W + "br"));
            noeuds.Add(new XElement(W + "t", new XAttribute(XmlNs + "space", "preserve"), lignes[i]));
        }
        t.ReplaceWith(noeuds);
    }

    static string? NomFusion(string? instr)
    {
        if (instr == null) return null;
        var m = Fusion.Match(instr);
        return m.Success ? Cle(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value) : null;
    }

    static XElement Run(XElement? rPr, string v) =>
        new(W + "r", rPr == null ? null : new XElement(rPr), new XElement(W + "t", new XAttribute(XmlNs + "space", "preserve"), v));

    /// <summary>Champs complexes (début, instruction, séparateur, résultat, fin) d'un paragraphe : indices des runs de début et de fin.</summary>
    static IEnumerable<(int Debut, int Fin, string Instr)> ChampsComplexes(List<XElement> runs)
    {
        for (var i = 0; i < runs.Count; i++)
        {
            if (Type(runs[i]) != "begin") continue;
            var prof = 0; var instr = new StringBuilder(); var resultat = false;
            for (var j = i; j < runs.Count; j++)
            {
                var ty = Type(runs[j]);
                if (ty == "begin") prof++;
                else if (ty == "separate" && prof == 1) resultat = true;
                else if (ty == "end" && --prof == 0) { yield return (i, j, instr.ToString()); i = j; break; }
                if (!resultat && prof == 1) instr.Append(string.Concat(runs[j].Elements(W + "instrText").Select(x => x.Value)));
            }
        }
    }

    static string? Type(XElement run) => (string?)run.Element(W + "fldChar")?.Attribute(W + "fldCharType");

    static void ChampsFusion(XElement p, Func<string, string?> valeur)
    {
        foreach (var fs in p.Descendants(W + "fldSimple").ToList())
            if (NomFusion((string?)fs.Attribute(W + "instr")) is { } nom && valeur(nom) is { } v)
                fs.ReplaceWith(Run(fs.Descendants(W + "rPr").FirstOrDefault(), v));
        var runs = p.Descendants(W + "r").ToList();
        foreach (var (debut, fin, instr) in ChampsComplexes(runs).Reverse().ToList())
        {
            if (NomFusion(instr) is not { } nom || valeur(nom) is not { } v) continue;
            var plage = runs.Skip(debut).Take(fin - debut + 1).ToList();
            var sep = plage.FindIndex(r => Type(r) == "separate");
            var rPr = (sep >= 0 ? plage.Skip(sep + 1).FirstOrDefault(r => r.Element(W + "t") != null) : null)?.Element(W + "rPr") ?? plage[0].Element(W + "rPr");
            plage[0].AddBeforeSelf(Run(rPr, v));
            foreach (var r in plage) r.Remove();
        }
        foreach (var t in Textes(p).Where(t => t.Value.Contains('\n')).ToList()) Couper(t);
    }

    /// <summary>Texte brut du corps du document (un paragraphe par ligne) : contrôles et aperçu.</summary>
    public static string Texte(byte[] docx)
    {
        using var ms = new MemoryStream(docx);
        using var zip = Ouvrir(ms, ZipArchiveMode.Read);
        Controler(zip);
        var doc = LirePartie(zip.GetEntry("word/document.xml")!);
        return string.Join("\n", doc.Descendants(W + "p").Where(p => !p.Ancestors(W + "p").Any()).Select(p =>
            string.Concat(p.Descendants().Where(x => x.Name == W + "t" || x.Name == W + "br" || x.Name == W + "tab")
                .Select(x => x.Name == W + "t" ? x.Value : x.Name == W + "br" ? "\n" : "\t"))));
    }

    // ───────────── Modèle d'exemple ─────────────

    /// <summary>Paragraphe ou tableau d'un document d'exemple.</summary>
    public record Bloc(string Texte, bool Titre = false, bool Gras = false, string? Alignement = null, string[][]? Tableau = null);

    /// <summary>Document Word minimal (A4, Calibri 11) : sert de point de départ à modifier dans Word.</summary>
    public static byte[] Creer(IEnumerable<Bloc> blocs)
    {
        XElement Para(Bloc b) => new(W + "p",
            new XElement(W + "pPr", new XElement(W + "spacing", new XAttribute(W + "after", b.Titre ? "360" : "160"), new XAttribute(W + "line", "276"), new XAttribute(W + "lineRule", "auto")),
                b.Alignement == null && !b.Titre ? null : new XElement(W + "jc", new XAttribute(W + "val", b.Alignement ?? "center"))),
            b.Texte.Split('\n').SelectMany((l, i) => new[]
            {
                i > 0 ? new XElement(W + "r", new XElement(W + "br")) : null,
                new XElement(W + "r", b.Titre || b.Gras ? new XElement(W + "rPr", new XElement(W + "b"), b.Titre ? new XElement(W + "sz", new XAttribute(W + "val", "32")) : null) : null,
                    new XElement(W + "t", new XAttribute(XmlNs + "space", "preserve"), l)),
            }).Where(x => x != null));
        XElement Bord(string n) => new(W + n, new XAttribute(W + "val", "single"), new XAttribute(W + "sz", "4"), new XAttribute(W + "color", "999999"));
        XElement Table(string[][] lignes) => new(W + "tbl",
            new XElement(W + "tblPr", new XElement(W + "tblW", new XAttribute(W + "w", "5000"), new XAttribute(W + "type", "pct")),
                new XElement(W + "tblBorders", Bord("top"), Bord("left"), Bord("bottom"), Bord("right"), Bord("insideH"), Bord("insideV"))),
            lignes.Select((l, i) => new XElement(W + "tr", l.Select(c => new XElement(W + "tc",
                new XElement(W + "p", new XElement(W + "r", i == 0 ? new XElement(W + "rPr", new XElement(W + "b")) : null, new XElement(W + "t", new XAttribute(XmlNs + "space", "preserve"), c))))))));
        var corps = new XElement(W + "body", blocs.SelectMany(b => b.Tableau != null ? new[] { Table(b.Tableau), new XElement(W + "p") } : new[] { Para(b) }),
            new XElement(W + "sectPr", new XElement(W + "pgSz", new XAttribute(W + "w", "11906"), new XAttribute(W + "h", "16838")),
                new XElement(W + "pgMar", new XAttribute(W + "top", "1134"), new XAttribute(W + "right", "1134"), new XAttribute(W + "bottom", "1134"), new XAttribute(W + "left", "1134"),
                    new XAttribute(W + "header", "567"), new XAttribute(W + "footer", "567"), new XAttribute(W + "gutter", "0"))));
        var document = new XDocument(new XElement(W + "document", new XAttribute(XNamespace.Xmlns + "w", W), corps));
        var styles = new XDocument(new XElement(W + "styles", new XAttribute(XNamespace.Xmlns + "w", W),
            new XElement(W + "docDefaults", new XElement(W + "rPrDefault", new XElement(W + "rPr",
                new XElement(W + "rFonts", new XAttribute(W + "ascii", "Calibri"), new XAttribute(W + "hAnsi", "Calibri"), new XAttribute(W + "cs", "Arial")),
                new XElement(W + "sz", new XAttribute(W + "val", "22")), new XElement(W + "szCs", new XAttribute(W + "val", "22")))))));
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void Ecrire(string nom, string contenu)
            {
                using var s = new StreamWriter(zip.CreateEntry(nom, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
                s.Write(contenu);
            }
            Ecrire("[Content_Types].xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/><Override PartName="/word/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"/></Types>""");
            Ecrire("_rels/.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>""");
            Ecrire("word/_rels/document.xml.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>""");
            Ecrire("word/styles.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + styles.ToString(SaveOptions.DisableFormatting));
            Ecrire("word/document.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + document.ToString(SaveOptions.DisableFormatting));
        }
        return ms.ToArray();
    }
}
