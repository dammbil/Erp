using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record PointageRecu(string Code, DateTime DateHeure, SensPointage Sens = SensPointage.Auto, string? Verification = null);
public record ResultatCollecte(int Recus, int Nouveaux, int Doublons, int NonReconnus, string? Message = null);

/// <summary>
/// Liaison avec les pointeuses :
/// <list type="bullet">
/// <item>ZKTeco et compatibles (ADMS / « push » HTTP iclock) : l'appareil se connecte à l'ERP, envoie ses pointages en temps réel
/// et récupère les commandes en attente (envoi des employés, relecture des pointages, redémarrage).</item>
/// <item>Hikvision (ISAPI, authentification Digest) : l'ERP interroge l'appareil, lit les événements de contrôle d'accès et y inscrit les employés.</item>
/// <item>API générique avec jeton : tout appareil, logiciel de pointage ou application mobile peut envoyer des pointages et lire la liste des employés.</item>
/// <item>Import de fichier (attlog ZKTeco .dat / .txt, CSV, export Excel enregistré en CSV) pour les autres marques ou un appareil hors réseau.</item>
/// </list>
/// Les pointages sont rattachés à l'employé par son code pointeuse (ou son matricule), dédoublonnés, puis la présence est recalculée.
/// </summary>
public class PointeuseService(ErpDbContext db, PresenceService presence, Secrets secrets, ILogger<PointeuseService> log)
{
    // ------------------------------------------------------------------ Réception commune
    /// <summary>Enregistre des pointages (dédoublonnage, rattachement à l'employé, décalage horaire, sens fixe) puis recalcule la présence des jours touchés.</summary>
    public async Task<ResultatCollecte> Recevoir(Pointeuse? pt, IReadOnlyCollection<PointageRecu> recus, SourcePointage source, string? login = null, bool respecterSens = true)
    {
        if (recus.Count == 0) return new(0, 0, 0, 0);
        var codes = recus.Select(r => r.Code.Trim()).Distinct().ToList();
        var employes = await db.Employes.AsNoTracking()
            .Where(e => (e.CodePointeuse != null && codes.Contains(e.CodePointeuse)) || codes.Contains(e.Matricule))
            .Select(e => new { e.Id, e.CodePointeuse, e.Matricule }).ToListAsync();
        int? Emp(string c) => employes.FirstOrDefault(e => e.CodePointeuse == c)?.Id ?? employes.FirstOrDefault(e => e.Matricule == c)?.Id;
        var decalage = pt?.DecalageHoraireMin ?? 0;
        var lignes = recus.Select(r =>
        {
            var dh = DateTime.SpecifyKind(r.DateHeure.AddMinutes(decalage), DateTimeKind.Unspecified);
            dh = new DateTime(dh.Year, dh.Month, dh.Day, dh.Hour, dh.Minute, dh.Second, DateTimeKind.Unspecified);
            var sens = pt?.SensFixe switch
            {
                "Entree" => SensPointage.Entree,
                "Sortie" => SensPointage.Sortie,
                "Appareil" => r.Sens,
                _ => respecterSens ? r.Sens : SensPointage.Auto,
            };
            return new { Code = r.Code.Trim(), DateHeure = dh, Sens = sens, r.Verification };
        }).DistinctBy(x => (x.Code, x.DateHeure)).ToList();
        var min = lignes.Min(l => l.DateHeure);
        var max = lignes.Max(l => l.DateHeure);
        var existants = (await db.Pointages.AsNoTracking().Where(p => codes.Contains(p.Code) && p.DateHeure >= min && p.DateHeure <= max)
            .Select(p => new { p.Code, p.DateHeure }).ToListAsync()).Select(x => (x.Code, x.DateHeure)).ToHashSet();
        var nouveaux = new List<Pointage>();
        foreach (var l in lignes.Where(l => !existants.Contains((l.Code, l.DateHeure))))
            nouveaux.Add(new Pointage
            {
                Code = l.Code, DateHeure = l.DateHeure, Sens = l.Sens, Source = source, PointeuseId = pt?.Id, Verification = l.Verification,
                EmployeId = Emp(l.Code), Utilisateur = login,
            });
        db.Pointages.AddRange(nouveaux);
        if (pt != null)
        {
            var suivi = await db.Pointeuses.FirstAsync(x => x.Id == pt.Id);
            suivi.DerniereCollecte = DateTime.UtcNow; suivi.DernierContact = DateTime.UtcNow;
            if (nouveaux.Count > 0) { suivi.DernierPointageRecu = nouveaux.Max(n => n.DateHeure); suivi.NbPointages += nouveaux.Count; }
        }
        await db.SaveChangesAsync();
        await RecalculerPour(nouveaux);
        return new(recus.Count, nouveaux.Count, lignes.Count - nouveaux.Count, nouveaux.Count(n => n.EmployeId == null));
    }

    /// <summary>Recalcule la présence des employés et jours touchés par de nouveaux pointages (la veille comprise, pour les postes de nuit).</summary>
    public async Task RecalculerPour(IEnumerable<Pointage> pointages)
    {
        var auj = DateOnly.FromDateTime(DateTime.Today).AddDays(1);
        foreach (var g in pointages.Where(p => p.EmployeId != null).GroupBy(p => p.EmployeId!.Value))
        {
            var du = DateOnly.FromDateTime(g.Min(p => p.DateHeure)).AddDays(-1);
            var au = DateOnly.FromDateTime(g.Max(p => p.DateHeure));
            if (au > auj) au = auj;
            try { await presence.Calculer(du, au, [g.Key]); }
            catch (ErreurMetier) { /* mois clôturé : les pointages restent consultables */ }
        }
    }

    /// <summary>Rattache les pointages « non reconnus » d'un code à un employé (code pointeuse renseigné sur sa fiche au passage).</summary>
    public async Task<int> Rattacher(string code, int employeId)
    {
        var e = await db.Employes.FirstOrDefaultAsync(x => x.Id == employeId) ?? throw new ErreurMetier("Employé introuvable.");
        if (string.IsNullOrWhiteSpace(e.CodePointeuse)) e.CodePointeuse = code;
        else if (e.CodePointeuse != code && await db.Employes.AnyAsync(x => x.CodePointeuse == code && x.Id != employeId))
            throw new ErreurMetier("Ce code pointeuse est déjà attribué à un autre employé.");
        var p = await db.Pointages.Where(x => x.Code == code && x.EmployeId == null).ToListAsync();
        foreach (var x in p) x.EmployeId = employeId;
        await db.SaveChangesAsync();
        await RecalculerPour(p);
        return p.Count;
    }

    // ------------------------------------------------------------------ Import de fichier
    public async Task<ResultatCollecte> Importer(int? pointeuseId, string contenu, bool respecterSens, string login)
    {
        var pt = pointeuseId is int id ? await db.Pointeuses.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id) : null;
        var lus = new List<PointageRecu>();
        var rejets = 0;
        foreach (var ligne in contenu.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => !string.IsNullOrWhiteSpace(l)))
        {
            var r = PresenceCalculs.LireLigne(ligne);
            if (r == null) { rejets++; continue; }
            lus.Add(new PointageRecu(r.Value.Code, r.Value.DateHeure, respecterSens ? r.Value.Sens : SensPointage.Auto, "Import"));
        }
        if (lus.Count == 0) throw new ErreurMetier("Aucune ligne reconnue : attendu « code ; date heure [; sens] » ou le fichier attlog de la pointeuse.");
        var res = await Recevoir(pt, lus, SourcePointage.Import, login, respecterSens);
        return res with { Message = rejets > 0 ? $"{rejets} ligne(s) ignorée(s) (en-tête ou format non reconnu)." : null };
    }

    // ------------------------------------------------------------------ Employés à inscrire
    public async Task<List<Employe>> EmployesAPousser(Pointeuse pt) =>
        await db.Employes.AsNoTracking().Where(e => e.Statut != StatutEmploye.Sorti && !e.DispenseePointage && e.CodePointeuse != null && e.CodePointeuse != ""
            && (pt.ServiceId == null || e.ServiceId == pt.ServiceId)).OrderBy(e => e.CodePointeuse).ToListAsync();

    static string Nettoyer(string s, int max) => new string(s.Where(c => c != '\t' && c != '\n' && c != '\r').ToArray()).Trim() is var t && t.Length > max ? t[..max] : t;

    /// <summary>
    /// Envoi des employés. ZKTeco : mise en file de commandes USERINFO (l'appareil les prend à sa prochaine connexion) ;
    /// Hikvision : inscription immédiate par ISAPI. Les employés sortis peuvent être retirés de l'appareil.
    /// </summary>
    public async Task<string> EnvoyerEmployes(int id, bool retirerSortis)
    {
        var pt = await db.Pointeuses.FirstOrDefaultAsync(p => p.Id == id) ?? throw new ErreurMetier("Pointeuse introuvable.");
        var emp = await EmployesAPousser(pt);
        var sortis = retirerSortis
            ? await db.Employes.AsNoTracking().Where(e => e.Statut == StatutEmploye.Sorti && e.CodePointeuse != null && e.CodePointeuse != "").Select(e => e.CodePointeuse!).ToListAsync()
            : [];
        switch (pt.Type)
        {
            case TypePointeuse.ZktecoAdms:
                foreach (var e in emp)
                    db.CommandesPointeuse.Add(new CommandePointeuse
                    {
                        PointeuseId = pt.Id,
                        Commande = $"DATA UPDATE USERINFO PIN={Nettoyer(e.CodePointeuse!, 24)}\tName={Nettoyer(e.NomComplet, 24)}\tPri=0\tPasswd=\tCard={Nettoyer(e.CarteRfid ?? "", 20)}\tGrp=1\tTZ=0000000100000000\tVerify=-1",
                    });
                foreach (var c in sortis) db.CommandesPointeuse.Add(new CommandePointeuse { PointeuseId = pt.Id, Commande = $"DATA DELETE USERINFO PIN={Nettoyer(c, 24)}" });
                await db.SaveChangesAsync();
                return $"{emp.Count} employé(s) en file d'envoi{(sortis.Count > 0 ? $", {sortis.Count} retrait(s)" : "")} : la pointeuse les prend à sa prochaine connexion (quelques secondes).";
            case TypePointeuse.Hikvision:
                var ok = 0; var erreurs = new List<string>();
                using (var http = Client(pt))
                {
                    foreach (var e in emp)
                    {
                        try { await HikUtilisateur(http, pt, e); ok++; }
                        catch (Exception ex) { erreurs.Add($"{e.CodePointeuse} : {ex.Message}"); if (erreurs.Count > 5) break; }
                    }
                    foreach (var c in sortis)
                    {
                        try
                        {
                            await Envoyer(http, HttpMethod.Put, Url(pt, "/ISAPI/AccessControl/UserInfo/Delete?format=json"),
                                new JsonObject { ["UserInfoDelCond"] = new JsonObject { ["EmployeeNoList"] = new JsonArray(new JsonObject { ["employeeNo"] = c }) } });
                        }
                        catch { /* déjà absent */ }
                    }
                }
                pt.NbUtilisateurs = ok; pt.DernierContact = DateTime.UtcNow;
                pt.DernierMessage = erreurs.Count == 0 ? $"{ok} employé(s) inscrit(s)" : string.Join(" ; ", erreurs);
                await db.SaveChangesAsync();
                if (ok == 0 && erreurs.Count > 0) throw new ErreurMetier("Aucun employé inscrit : " + pt.DernierMessage);
                return $"{ok} employé(s) inscrit(s) sur la pointeuse." + (erreurs.Count > 0 ? " Erreurs : " + string.Join(" ; ", erreurs) : "");
            case TypePointeuse.ApiGenerique:
                return $"{emp.Count} employé(s) disponibles pour l'appareil sur GET /api/pointeuse-api/employes (jeton requis).";
            default:
                return "Pointeuse par import de fichier : inscrivez les employés sur l'appareil avec leur code pointeuse.";
        }
    }

    /// <summary>Collecte à la demande. Hikvision : lecture des événements depuis la dernière collecte ; ZKTeco : demande de renvoi des pointages de la période.</summary>
    public async Task<ResultatCollecte> Collecter(int id, DateTime? depuis, DateTime? jusqua)
    {
        var pt = await db.Pointeuses.FirstOrDefaultAsync(p => p.Id == id) ?? throw new ErreurMetier("Pointeuse introuvable.");
        var de = depuis ?? (pt.DernierPointageRecu?.AddHours(-1) ?? DateTime.Today.AddDays(-7));
        var a = jusqua ?? DateTime.Now.AddMinutes(5);
        switch (pt.Type)
        {
            case TypePointeuse.ZktecoAdms:
                db.CommandesPointeuse.Add(new CommandePointeuse { PointeuseId = pt.Id, Commande = $"DATA QUERY ATTLOG StartTime={de:yyyy-MM-dd HH:mm:ss}\tEndTime={a:yyyy-MM-dd HH:mm:ss}" });
                await db.SaveChangesAsync();
                return new(0, 0, 0, 0, "Demande envoyée : la pointeuse renverra les pointages de la période à sa prochaine connexion.");
            case TypePointeuse.Hikvision:
                var recus = await HikEvenements(pt, de, a);
                var r = await Recevoir(pt, recus, SourcePointage.Pointeuse, respecterSens: false);
                pt.DernierMessage = $"Collecte : {r.Nouveaux} nouveau(x) sur {r.Recus}";
                await db.SaveChangesAsync();
                return r;
            default:
                throw new ErreurMetier("Cette pointeuse envoie elle-même ses pointages (API) ou s'importe par fichier.");
        }
    }

    /// <summary>Collecte automatique des pointeuses Hikvision actives (appelée périodiquement).</summary>
    public async Task CollecterTout()
    {
        foreach (var id in await db.Pointeuses.AsNoTracking().Where(p => p.Actif && p.Type == TypePointeuse.Hikvision && p.AdresseIp != null).Select(p => p.Id).ToListAsync())
        {
            try { await Collecter(id, null, null); }
            catch (Exception ex)
            {
                log.LogWarning("Collecte pointeuse {Id} : {Msg}", id, ex.Message);
                var pt = await db.Pointeuses.FirstAsync(p => p.Id == id);
                pt.DernierMessage = "Collecte : " + ex.Message;
                await db.SaveChangesAsync();
            }
        }
    }

    /// <summary>Test de connexion : informations de l'appareil (Hikvision) ou état de la dernière connexion (ZKTeco, API).</summary>
    public async Task<string> Tester(int id)
    {
        var pt = await db.Pointeuses.FirstOrDefaultAsync(p => p.Id == id) ?? throw new ErreurMetier("Pointeuse introuvable.");
        switch (pt.Type)
        {
            case TypePointeuse.Hikvision:
                using (var http = Client(pt))
                {
                    var rep = await http.GetAsync(Url(pt, "/ISAPI/System/deviceInfo"));
                    if (rep.StatusCode == HttpStatusCode.Unauthorized) throw new ErreurMetier("Identifiant ou mot de passe refusé par la pointeuse.");
                    rep.EnsureSuccessStatusCode();
                    var x = XDocument.Parse(await rep.Content.ReadAsStringAsync());
                    string? V(string n) => x.Descendants().FirstOrDefault(d => d.Name.LocalName == n)?.Value;
                    pt.Modele = V("model") ?? pt.Modele; pt.NumeroSerie = V("serialNumber") ?? pt.NumeroSerie; pt.Firmware = V("firmwareVersion");
                    pt.Marque ??= "Hikvision";
                    pt.DernierContact = DateTime.UtcNow; pt.DernierMessage = "Connexion réussie";
                    await db.SaveChangesAsync();
                    return $"Connexion réussie : {V("deviceName")} {pt.Modele} — n° de série {pt.NumeroSerie}, micrologiciel {pt.Firmware}.";
                }
            case TypePointeuse.ZktecoAdms:
                if (string.IsNullOrWhiteSpace(pt.NumeroSerie)) throw new ErreurMetier("Renseignez le numéro de série (SN) de la pointeuse : il l'identifie à sa connexion.");
                if (pt.DernierContact == null) return "La pointeuse ne s'est encore jamais connectée : vérifiez l'adresse du serveur dans son menu Communication › ADMS (Cloud Server).";
                db.CommandesPointeuse.Add(new CommandePointeuse { PointeuseId = pt.Id, Commande = "INFO" });
                await db.SaveChangesAsync();
                var ilya = DateTime.UtcNow - pt.DernierContact.Value;
                return ilya.TotalMinutes < 5 ? $"Pointeuse connectée (dernier contact il y a {(int)ilya.TotalSeconds} s)." : $"Dernier contact le {pt.DernierContact.Value.ToLocalTime():dd/MM/yyyy HH:mm} : la pointeuse ne se connecte plus (réseau, alimentation, adresse du serveur).";
            case TypePointeuse.ApiGenerique:
                return pt.DernierContact == null ? "Aucun appel reçu pour l'instant avec ce jeton." : $"Dernier appel reçu le {pt.DernierContact.Value.ToLocalTime():dd/MM/yyyy HH:mm}.";
            default:
                return "Pointeuse par import de fichier : aucun test réseau.";
        }
    }

    // ------------------------------------------------------------------ Hikvision ISAPI
    HttpClient Client(Pointeuse pt)
    {
        if (string.IsNullOrWhiteSpace(pt.AdresseIp)) throw new ErreurMetier("Adresse IP de la pointeuse non renseignée.");
        var cred = new NetworkCredential(pt.Utilisateur ?? "admin", secrets.Dechiffrer(pt.MotDePasse) ?? "");
        var cache = new CredentialCache { { new Uri(Url(pt, "/")), "Digest", cred }, { new Uri(Url(pt, "/")), "Basic", cred } };
        var handler = new HttpClientHandler { Credentials = cache, PreAuthenticate = false, ServerCertificateCustomValidationCallback = (_, _, _, _) => true };
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
    }

    static string Url(Pointeuse pt, string chemin)
    {
        var hote = pt.AdresseIp!.Trim().TrimEnd('/');
        if (!hote.StartsWith("http")) hote = (pt.Port == 443 ? "https://" : "http://") + hote + (pt.Port is 80 or 443 or 0 ? "" : ":" + pt.Port);
        return hote + chemin;
    }

    static async Task<JsonNode?> Envoyer(HttpClient http, HttpMethod m, string url, JsonNode corps)
    {
        using var req = new HttpRequestMessage(m, url) { Content = new StringContent(corps.ToJsonString(), Encoding.UTF8, "application/json") };
        var rep = await http.SendAsync(req);
        var txt = await rep.Content.ReadAsStringAsync();
        if (rep.StatusCode == HttpStatusCode.Unauthorized) throw new ErreurMetier("Identifiant ou mot de passe refusé par la pointeuse.");
        JsonNode? j = null;
        try { j = JsonNode.Parse(txt); } catch { }
        if (!rep.IsSuccessStatusCode)
            throw new ErreurMetier(j?["subStatusCode"]?.GetValue<string>() ?? j?["errorMsg"]?.GetValue<string>() ?? $"HTTP {(int)rep.StatusCode}");
        return j;
    }

    static async Task HikUtilisateur(HttpClient http, Pointeuse pt, Employe e)
    {
        var info = new JsonObject
        {
            ["employeeNo"] = e.CodePointeuse, ["name"] = Nettoyer(e.NomComplet, 32), ["userType"] = "normal",
            ["Valid"] = new JsonObject { ["enable"] = true, ["beginTime"] = "2020-01-01T00:00:00", ["endTime"] = "2037-12-31T23:59:59", ["timeType"] = "local" },
            ["doorRight"] = "1", ["RightPlan"] = new JsonArray(new JsonObject { ["doorNo"] = 1, ["planTemplateNo"] = "1" }),
        };
        try { await Envoyer(http, HttpMethod.Post, Url(pt, "/ISAPI/AccessControl/UserInfo/Record?format=json"), new JsonObject { ["UserInfo"] = info }); }
        catch (ErreurMetier ex) when (ex.Message.Contains("employeeNoAlreadyExist") || ex.Message.Contains("Exist"))
        {
            await Envoyer(http, HttpMethod.Put, Url(pt, "/ISAPI/AccessControl/UserInfo/Modify?format=json"), new JsonObject { ["UserInfo"] = JsonNode.Parse(info.ToJsonString()) });
        }
        if (!string.IsNullOrWhiteSpace(e.CarteRfid))
        {
            try
            {
                await Envoyer(http, HttpMethod.Post, Url(pt, "/ISAPI/AccessControl/CardInfo/Record?format=json"),
                    new JsonObject { ["CardInfo"] = new JsonObject { ["employeeNo"] = e.CodePointeuse, ["cardNo"] = e.CarteRfid.Trim(), ["cardType"] = "normalCard" } });
            }
            catch (ErreurMetier) { /* carte déjà inscrite */ }
        }
    }

    async Task<List<PointageRecu>> HikEvenements(Pointeuse pt, DateTime de, DateTime a)
    {
        var res = new List<PointageRecu>();
        using var http = Client(pt);
        var pos = 0;
        var tz = TimeZoneInfo.Local.GetUtcOffset(de);
        string Iso(DateTime d) => d.ToString("yyyy-MM-ddTHH:mm:ss") + (tz < TimeSpan.Zero ? "-" : "+") + tz.ToString(@"hh\:mm");
        for (var page = 0; page < 200; page++)
        {
            var corps = new JsonObject
            {
                ["AcsEventCond"] = new JsonObject
                {
                    ["searchID"] = "erp-" + pt.Id, ["searchResultPosition"] = pos, ["maxResults"] = 30, ["major"] = 5, ["minor"] = 0,
                    ["startTime"] = Iso(de), ["endTime"] = Iso(a),
                },
            };
            var j = await Envoyer(http, HttpMethod.Post, Url(pt, "/ISAPI/AccessControl/AcsEvent?format=json"), corps);
            var ev = j?["AcsEvent"];
            var liste = ev?["InfoList"] as JsonArray;
            var n = liste?.Count ?? 0;
            foreach (var x in liste ?? [])
            {
                var code = x?["employeeNoString"]?.GetValue<string>() ?? x?["employeeNo"]?.ToString();
                var t = x?["time"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(code) || t == null || !DateTimeOffset.TryParse(t, out var dto)) continue;
                var att = x?["attendanceStatus"]?.GetValue<string>();
                var sens = att switch { "checkIn" => SensPointage.Entree, "checkOut" => SensPointage.Sortie, "breakOut" => SensPointage.DebutPause, "breakIn" => SensPointage.FinPause, _ => SensPointage.Auto };
                res.Add(new PointageRecu(code, dto.DateTime, sens, x?["currentVerifyMode"]?.GetValue<string>()));
            }
            pos += n;
            var statut = ev?["responseStatusStrg"]?.GetValue<string>();
            if (n == 0 || statut != "MORE") break;
        }
        return res;
    }

    // ------------------------------------------------------------------ ZKTeco ADMS (iclock)
    public async Task<Pointeuse?> ParNumeroSerie(string? sn)
    {
        if (string.IsNullOrWhiteSpace(sn)) return null;
        var pt = await db.Pointeuses.FirstOrDefaultAsync(p => p.Type == TypePointeuse.ZktecoAdms && p.NumeroSerie == sn.Trim());
        if (pt == null) { log.LogWarning("Pointeuse ADMS inconnue : SN {Sn}", sn); return null; }
        if (!pt.Actif) return null;
        pt.DernierContact = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return pt;
    }

    /// <summary>Réponse à la poignée de main ADMS : options de transmission (temps réel, journaux à envoyer).</summary>
    public static string OptionsAdms(string sn) => string.Join("\n",
        $"GET OPTION FROM: {sn}", "ATTLOGStamp=None", "OPERLOGStamp=9999", "ATTPHOTOStamp=None", "ErrorDelay=30", "Delay=10",
        "TransTimes=00:00;14:05", "TransInterval=1", "TransFlag=TransData AttLog OpLog EnrollUser ChgUser", "TimeZone=1", "Realtime=1", "Encrypt=None", "ServerVer=2.4.1", "");

    /// <summary>Lignes ATTLOG : PIN, date heure, état (0 entrée, 1 sortie, 2/3 pause, 4/5 heures sup), mode de vérification.</summary>
    public async Task<int> RecevoirAttlog(Pointeuse pt, string corps)
    {
        var recus = new List<PointageRecu>();
        foreach (var ligne in corps.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0))
        {
            var c = ligne.Split('\t');
            if (c.Length < 2 || !DateTime.TryParseExact(c[1].Trim(), "yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var dh)) continue;
            var sens = c.Length > 2 ? c[2].Trim() switch
            {
                "0" or "4" => SensPointage.Entree, "1" or "5" => SensPointage.Sortie, "2" => SensPointage.DebutPause, "3" => SensPointage.FinPause, _ => SensPointage.Auto,
            } : SensPointage.Auto;
            var verif = c.Length > 3 ? c[3].Trim() switch { "0" => "Mot de passe", "1" => "Empreinte", "2" or "4" => "Carte", "15" => "Visage", var v => v } : null;
            recus.Add(new PointageRecu(c[0].Trim(), dh, sens, verif));
        }
        if (recus.Count == 0) return 0;
        await Recevoir(pt, recus, SourcePointage.Pointeuse, respecterSens: false);
        return recus.Count;
    }

    /// <summary>Journal des opérations : compte des utilisateurs inscrits et informations de l'appareil.</summary>
    public async Task<int> RecevoirOperlog(Pointeuse pt, string corps)
    {
        var lignes = corps.Split('\n').Where(l => l.Trim().Length > 0).ToList();
        var users = lignes.Count(l => l.StartsWith("USER "));
        var p = await db.Pointeuses.FirstAsync(x => x.Id == pt.Id);
        if (users > 0) p.DernierMessage = $"{users} fiche(s) utilisateur reçue(s) de l'appareil";
        await db.SaveChangesAsync();
        return lignes.Count;
    }

    public async Task MettreAJourInfo(Pointeuse pt, string? info)
    {
        if (string.IsNullOrWhiteSpace(info)) return;
        // INFO=Ver 8.0.4.2,nbUtilisateurs,nbEmpreintes,nbPointages,IP,…
        var c = info.Split(',');
        var p = await db.Pointeuses.FirstAsync(x => x.Id == pt.Id);
        if (c.Length > 0) p.Firmware = c[0].Trim();
        if (c.Length > 1 && int.TryParse(c[1], out var u)) p.NbUtilisateurs = u;
        await db.SaveChangesAsync();
    }

    /// <summary>Commandes en attente au format ADMS « C:id:commande » ; marquées envoyées.</summary>
    public async Task<string> CommandesEnAttente(Pointeuse pt)
    {
        var cmd = await db.CommandesPointeuse.Where(c => c.PointeuseId == pt.Id && c.EnvoyeeLe == null).OrderBy(c => c.Id).Take(50).ToListAsync();
        // Relance des commandes envoyées sans accusé depuis plus de 10 minutes
        if (cmd.Count == 0)
        {
            var limite = DateTime.UtcNow.AddMinutes(-10);
            cmd = await db.CommandesPointeuse.Where(c => c.PointeuseId == pt.Id && c.AcquitteeLe == null && c.EnvoyeeLe < limite && c.Retour == null).OrderBy(c => c.Id).Take(50).ToListAsync();
        }
        if (cmd.Count == 0) return "OK";
        foreach (var c in cmd) c.EnvoyeeLe = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return string.Join("\n", cmd.Select(c => $"C:{c.Id}:{c.Commande}")) + "\n";
    }

    /// <summary>Accusés de réception des commandes : « ID=12&amp;Return=0&amp;CMD=DATA » par ligne (0 = succès).</summary>
    public async Task AccuserCommandes(Pointeuse pt, string corps)
    {
        foreach (var ligne in corps.Split('\n').Where(l => l.Contains("ID=")))
        {
            var champs = ligne.Trim().Split('&').Select(x => x.Split('=', 2)).Where(x => x.Length == 2).ToDictionary(x => x[0], x => x[1]);
            if (!champs.TryGetValue("ID", out var ids) || !int.TryParse(ids, out var id)) continue;
            var c = await db.CommandesPointeuse.FirstOrDefaultAsync(x => x.Id == id && x.PointeuseId == pt.Id);
            if (c == null) continue;
            c.AcquitteeLe = DateTime.UtcNow;
            c.Retour = champs.GetValueOrDefault("Return") is var r && r == "0" ? "OK" : $"Erreur {r}";
        }
        await db.SaveChangesAsync();
    }

    /// <summary>Jeton aléatoire pour l'API générique.</summary>
    public static string NouveauJeton() => Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
}

/// <summary>Collecte périodique (toutes les 5 minutes) des pointeuses interrogées par l'ERP (Hikvision), si le module RH est actif.</summary>
public class CollectePointeusesJob(IServiceScopeFactory scopes, ILogger<CollectePointeusesJob> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        try { await Task.Delay(TimeSpan.FromMinutes(2), stop); } catch (OperationCanceledException) { return; }
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
                if (await db.Parametres.AsNoTracking().AnyAsync(p => p.RhActive, stop))
                    await scope.ServiceProvider.GetRequiredService<PointeuseService>().CollecterTout();
            }
            catch (Exception ex) { log.LogError(ex, "Collecte des pointeuses"); }
            try { await Task.Delay(TimeSpan.FromMinutes(5), stop); } catch (OperationCanceledException) { return; }
        }
    }
}
