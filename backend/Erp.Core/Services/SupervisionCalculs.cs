using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>Lecture Modbus décodée d'une variable de règle : « hr:100 », « ir:5:f », « co:3 », « di:0 ».</summary>
public record AdresseModbus(byte Fonction, ushort Adresse, ushort Quantite, string Format);

/// <summary>Message syslog analysé (RFC 3164 ou RFC 5424).</summary>
public record MessageSyslog(int Severite, int Facilite, string? Hote, string? Programme, string Message);

/// <summary>
/// Règles de la supervision des équipements connectés, sans accès au réseau ni à la base :
/// lecture des valeurs reçues (JSON, texte, syslog, Modbus), évaluation des règles d'alarme, gravités.
/// </summary>
public static class SupervisionCalculs
{
    /// <summary>Clé de l'alarme « équipement injoignable » d'une connexion.</summary>
    public static string ClePerteConnexion(int connexionId) => $"connexion:{connexionId}";

    /// <summary>Aplatit un document JSON en variables « a.b[0].c » → valeur texte (noms insensibles à la casse).</summary>
    public static Dictionary<string, string> Aplatir(JsonNode? n, Dictionary<string, string>? d = null, string prefixe = "")
    {
        d ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (d.Count > 2000) return d;
        switch (n)
        {
            case null:
                if (prefixe.Length > 0) d[prefixe] = "";
                break;
            case JsonObject o:
                foreach (var (k, v) in o) Aplatir(v, d, prefixe.Length == 0 ? k : $"{prefixe}.{k}");
                break;
            case JsonArray a:
                for (var i = 0; i < a.Count; i++) Aplatir(a[i], d, $"{prefixe}[{i}]");
                break;
            case JsonValue v:
                d[prefixe.Length == 0 ? "valeur" : prefixe] = v.TryGetValue<string>(out var s) ? s
                    : v.TryGetValue<bool>(out var b) ? (b ? "true" : "false")
                    : v.ToJsonString();
                break;
        }
        return d;
    }

    /// <summary>Variables d'un contenu reçu : JSON aplati si possible, sinon le texte dans « message ».</summary>
    public static Dictionary<string, string> Variables(string? contenu)
    {
        var t = contenu?.Trim() ?? "";
        if (t.StartsWith('{') || t.StartsWith('['))
        {
            try { return Aplatir(JsonNode.Parse(t)); }
            catch (System.Text.Json.JsonException) { }
        }
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["message"] = t.Length > 2000 ? t[..2000] : t };
        if (Decimal(t) != null) d["valeur"] = t;
        return d;
    }

    public static decimal? Decimal(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return null;
        var t = v.Trim().Trim('"');
        if (t.Equals("true", StringComparison.OrdinalIgnoreCase)) return 1;
        if (t.Equals("false", StringComparison.OrdinalIgnoreCase)) return 0;
        return decimal.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    /// <summary>Condition d'une règle sur la valeur lue (null = variable absente : la règle ne s'applique pas).</summary>
    public static bool Evaluer(OperateurRegle op, string? lu, string? seuil)
    {
        if (op == OperateurRegle.Toujours) return true;
        if (lu == null) return false;
        var a = Decimal(lu);
        var b = Decimal(seuil);
        var egal = a != null && b != null ? a == b : string.Equals(lu.Trim(), seuil?.Trim() ?? "", StringComparison.OrdinalIgnoreCase);
        int? cmp = a != null && b != null ? a.Value.CompareTo(b.Value) : null;
        return op switch
        {
            OperateurRegle.Egal => egal,
            OperateurRegle.Different => !egal,
            OperateurRegle.Superieur => cmp > 0,
            OperateurRegle.SuperieurOuEgal => cmp >= 0,
            OperateurRegle.Inferieur => cmp < 0,
            OperateurRegle.InferieurOuEgal => cmp <= 0,
            OperateurRegle.Contient => !string.IsNullOrEmpty(seuil) && lu.Contains(seuil, StringComparison.OrdinalIgnoreCase),
            OperateurRegle.Expression => ExpressionValide(seuil) is null && Regex.IsMatch(lu, seuil!, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(200)),
            _ => false,
        };
    }

    /// <summary>Message d'erreur si l'expression régulière est invalide, sinon null.</summary>
    public static string? ExpressionValide(string? motif)
    {
        if (string.IsNullOrEmpty(motif)) return "Expression vide.";
        try { _ = new Regex(motif, RegexOptions.None, TimeSpan.FromMilliseconds(200)); return null; }
        catch (ArgumentException e) { return e.Message; }
    }

    /// <summary>Gravité exprimée par l'équipement (« fault », « critical », « warning », « avertissement »…) ; null pour un retour à la normale.</summary>
    public static NiveauAlarme? Niveau(string? texte, out bool retourNormal)
    {
        retourNormal = false;
        var t = (texte ?? "").Trim().ToLowerInvariant();
        switch (t)
        {
            case "ok" or "normal" or "clear" or "cleared" or "resolved" or "recovery" or "retour" or "fin" or "resolu" or "résolu" or "up":
                retourNormal = true; return null;
            case "panne" or "fault" or "failure" or "critical" or "critique" or "error" or "erreur" or "alarm" or "alarme" or "emergency" or "alert" or "fatal" or "down":
                return NiveauAlarme.Panne;
            case "warning" or "warn" or "avertissement" or "attention" or "minor" or "mineur":
                return NiveauAlarme.Avertissement;
            case "" or "info" or "information" or "notice" or "debug":
                return t.Length == 0 ? null : NiveauAlarme.Information;
        }
        return null;
    }

    /// <summary>Gravité d'un message syslog : 0-3 (urgence à erreur) = panne, 4 (warning) = avertissement, sinon information.</summary>
    public static NiveauAlarme NiveauSyslog(int severite) => severite <= 3 ? NiveauAlarme.Panne : severite == 4 ? NiveauAlarme.Avertissement : NiveauAlarme.Information;

    public static PrioriteMaintenance PrioriteParDefaut(NiveauAlarme n, CriticiteEquipement c) => n switch
    {
        NiveauAlarme.Panne => c == CriticiteEquipement.A ? PrioriteMaintenance.Urgente : PrioriteMaintenance.Haute,
        NiveauAlarme.Avertissement => c == CriticiteEquipement.A ? PrioriteMaintenance.Haute : PrioriteMaintenance.Normale,
        _ => PrioriteMaintenance.Basse,
    };

    static readonly Regex Rfc5424 = new(@"^<(\d{1,3})>\d{1,2} \S+ (\S+) (\S+) \S+ \S+ (?:-|(?:\[.*?\])+) ?(.*)$", RegexOptions.Singleline);
    static readonly Regex Rfc3164 = new(@"^<(\d{1,3})>(?:[A-Z][a-z]{2} [ \d]\d \d\d:\d\d:\d\d |\d{4}-\d\d-\d\dT\S+ )?(?:(\S+) )?([\w\-./]+)(?:\[\d+\])?: ?(.*)$", RegexOptions.Singleline);

    public static MessageSyslog AnalyserSyslog(string brut)
    {
        var t = brut.TrimEnd('\0', '\r', '\n');
        var m = Rfc5424.Match(t);
        if (m.Success)
        {
            var pri = int.Parse(m.Groups[1].Value);
            return new(pri % 8, pri / 8, Nul(m.Groups[2].Value), Nul(m.Groups[3].Value), m.Groups[4].Value.TrimStart('\uFEFF').Trim());
        }
        m = Rfc3164.Match(t);
        if (m.Success)
        {
            var pri = int.Parse(m.Groups[1].Value);
            return new(pri % 8, pri / 8, Nul(m.Groups[2].Value), Nul(m.Groups[3].Value), m.Groups[4].Value.Trim());
        }
        var p = Regex.Match(t, @"^<(\d{1,3})>(.*)$", RegexOptions.Singleline);
        if (p.Success) { var pri = int.Parse(p.Groups[1].Value); return new(pri % 8, pri / 8, null, null, p.Groups[2].Value.Trim()); }
        return new(6, 1, null, null, t.Trim());
        static string? Nul(string s) => string.IsNullOrEmpty(s) || s == "-" ? null : s;
    }

    public static Dictionary<string, string> VariablesSyslog(MessageSyslog m) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["message"] = m.Message, ["severite"] = m.Severite.ToString(CultureInfo.InvariantCulture), ["facilite"] = m.Facilite.ToString(CultureInfo.InvariantCulture),
        ["hote"] = m.Hote ?? "", ["programme"] = m.Programme ?? "",
    };

    /// <summary>Le sujet MQTT reçu correspond-il au filtre d'abonnement (jokers + et #) ?</summary>
    public static bool SujetCorrespond(string filtre, string sujet)
    {
        var f = filtre.Split('/');
        var s = sujet.Split('/');
        for (var i = 0; i < f.Length; i++)
        {
            if (f[i] == "#") return true;
            if (i >= s.Length) return false;
            if (f[i] != "+" && f[i] != s[i]) return false;
        }
        return f.Length == s.Length;
    }

    // ───────────── Modbus TCP ─────────────

    /// <summary>
    /// Variable Modbus : « hr:100 » registre de maintien, « ir:100 » registre d'entrée, « co:5 » bobine, « di:5 » entrée TOR
    /// (adresses du protocole, à partir de 0). Suffixe de format pour les registres : « :s » entier signé, « :u32 », « :s32 », « :f » réel 32 bits.
    /// </summary>
    public static AdresseModbus? AnalyserAdresseModbus(string? variable)
    {
        if (string.IsNullOrWhiteSpace(variable)) return null;
        var p = variable.Trim().ToLowerInvariant().Split(':');
        if (p.Length < 2 || !ushort.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out var adr)) return null;
        var format = p.Length > 2 ? p[2] : "u";
        if (format is not ("u" or "s" or "u32" or "s32" or "f")) return null;
        byte? fn = p[0] switch { "co" or "coil" => 1, "di" => 2, "hr" => 3, "ir" => 4, _ => null };
        if (fn == null) return null;
        var qte = (ushort)(fn <= 2 ? 1 : format is "u32" or "s32" or "f" ? 2 : 1);
        return new AdresseModbus(fn.Value, adr, qte, fn <= 2 ? "b" : format);
    }

    public static byte[] TrameLectureModbus(ushort transaction, byte unite, AdresseModbus a)
    {
        var t = new byte[12];
        BinaryPrimitives.WriteUInt16BigEndian(t.AsSpan(0), transaction);
        BinaryPrimitives.WriteUInt16BigEndian(t.AsSpan(2), 0);
        BinaryPrimitives.WriteUInt16BigEndian(t.AsSpan(4), 6);
        t[6] = unite; t[7] = a.Fonction;
        BinaryPrimitives.WriteUInt16BigEndian(t.AsSpan(8), a.Adresse);
        BinaryPrimitives.WriteUInt16BigEndian(t.AsSpan(10), a.Quantite);
        return t;
    }

    static readonly string[] ExceptionsModbus = { "", "fonction non supportée", "adresse invalide", "valeur invalide", "défaut de l'esclave", "acquittement", "esclave occupé", "", "erreur de parité mémoire", "", "passerelle indisponible", "pas de réponse de l'équipement derrière la passerelle" };

    /// <summary>Valeur lue dans la réponse Modbus TCP (en-tête MBAP compris).</summary>
    public static string DecoderReponseModbus(ReadOnlySpan<byte> r, AdresseModbus a)
    {
        if (r.Length < 9) throw new FormatException("Réponse Modbus trop courte.");
        var fn = r[7];
        if ((fn & 0x80) != 0)
        {
            var code = r[8];
            throw new FormatException($"Exception Modbus {code}{(code < ExceptionsModbus.Length && ExceptionsModbus[code].Length > 0 ? " : " + ExceptionsModbus[code] : "")}.");
        }
        if (fn != a.Fonction) throw new FormatException("Réponse Modbus inattendue.");
        var n = r[8];
        var d = r.Slice(9);
        if (d.Length < n) throw new FormatException("Réponse Modbus incomplète.");
        if (a.Format == "b") return (d[0] & 1) == 1 ? "1" : "0";
        if (n < a.Quantite * 2) throw new FormatException("Réponse Modbus incomplète.");
        return a.Format switch
        {
            "s" => BinaryPrimitives.ReadInt16BigEndian(d).ToString(CultureInfo.InvariantCulture),
            "u32" => BinaryPrimitives.ReadUInt32BigEndian(d).ToString(CultureInfo.InvariantCulture),
            "s32" => BinaryPrimitives.ReadInt32BigEndian(d).ToString(CultureInfo.InvariantCulture),
            "f" => Math.Round(BinaryPrimitives.ReadSingleBigEndian(d), 4).ToString(CultureInfo.InvariantCulture),
            _ => BinaryPrimitives.ReadUInt16BigEndian(d).ToString(CultureInfo.InvariantCulture),
        };
    }

    /// <summary>Texte de la condition d'une règle, pour la demande d'intervention.</summary>
    public static string Condition(string variable, OperateurRegle op, string? valeur) => op switch
    {
        OperateurRegle.Toujours => variable,
        OperateurRegle.Egal => $"{variable} = {valeur}",
        OperateurRegle.Different => $"{variable} ≠ {valeur}",
        OperateurRegle.Superieur => $"{variable} > {valeur}",
        OperateurRegle.SuperieurOuEgal => $"{variable} ≥ {valeur}",
        OperateurRegle.Inferieur => $"{variable} < {valeur}",
        OperateurRegle.InferieurOuEgal => $"{variable} ≤ {valeur}",
        OperateurRegle.Contient => $"{variable} contient « {valeur} »",
        _ => $"{variable} ~ {valeur}",
    };

    public static string Tronquer(string? s, int n) => string.IsNullOrEmpty(s) ? "" : s.Length <= n ? s : s[..(n - 1)] + "…";

    /// <summary>Encodage de la longueur restante MQTT (1 à 4 octets).</summary>
    public static byte[] LongueurMqtt(int n)
    {
        var o = new List<byte>();
        do { var b = (byte)(n % 128); n /= 128; if (n > 0) b |= 0x80; o.Add(b); } while (n > 0);
        return o.ToArray();
    }

    public static byte[] ChaineMqtt(string s)
    {
        var b = Encoding.UTF8.GetBytes(s);
        var r = new byte[b.Length + 2];
        BinaryPrimitives.WriteUInt16BigEndian(r, (ushort)b.Length);
        b.CopyTo(r, 2);
        return r;
    }
}
