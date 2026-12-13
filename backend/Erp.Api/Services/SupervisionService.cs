using System.Net;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record RegleSaisie(int? Id, string? Libelle, string? Variable, OperateurRegle Operateur, string? Valeur, NiveauAlarme Niveau = NiveauAlarme.Panne,
    PrioriteMaintenance? Priorite = null, bool EquipementArrete = false, int? ModeDefaillanceId = null, bool Actif = true);
public record ConnexionSaisie(string? Libelle, ProtocoleConnexion Protocole, bool Actif = true, string? Hote = null, int? Port = null, string? Url = null,
    string? Sujet = null, int UniteModbus = 1, bool Tls = false, string? Utilisateur = null, string? MotDePasse = null, int IntervalleSecondes = 60,
    bool AlarmePerteConnexion = true, int EchecsAvantAlarme = 3, int? SilenceMinutes = null, NiveauAlarme NiveauPerteConnexion = NiveauAlarme.Panne,
    bool DemandeSurAlarmeNonPrevue = true, List<RegleSaisie>? Regles = null);
public record SimulationSaisie(string? Contenu);

/// <summary>Résultat du traitement d'une lecture ou d'un envoi : alarmes déclenchées, levées et demandes ouvertes.</summary>
public record ResultatSupervision(int Declenchees, int Levees, List<string> Demandes);

/// <summary>
/// Supervision des équipements connectés : configuration des connexions et des règles d'alarme, réception des alarmes
/// (webhook, syslog, MQTT), lecture périodique (HTTP, Modbus TCP, ping) et ouverture automatique des demandes d'intervention.
/// </summary>
public class SupervisionService(ErpDbContext db, AccesDepots acces, Droits droits, SequenceService sequences, Secrets secrets, ILogger<SupervisionService> log)
{
    /// <summary>Un seul traitement d'alarme à la fois : pas de demande en double quand deux lectures arrivent ensemble.</summary>
    static readonly SemaphoreSlim Verrou = new(1, 1);
    static readonly string[] ClesCode = { "code", "alarm", "alarme", "alarmcode", "error_code", "errorcode", "code_erreur", "fault", "event", "evenement" };
    static readonly string[] ClesNiveau = { "niveau", "severity", "severite", "level", "gravite", "priority" };
    static readonly string[] ClesMessage = { "message", "msg", "description", "text", "texte", "libelle" };
    static readonly ProtocoleConnexion[] Interroges = { ProtocoleConnexion.HttpInterrogation, ProtocoleConnexion.ModbusTcp, ProtocoleConnexion.Ping };

    // ───────────── Configuration (écrans) ─────────────

    async Task Autoriser(ActionDroit action)
    {
        if (!await db.Parametres.AsNoTracking().Select(p => p.GmaoActive).FirstAsync())
            throw new ErreurMetier("Le module GMAO est désactivé (Administration › Modules).");
        await droits.Exiger(Modules.Gmao, action);
    }

    async Task<Equipement> EquipementAutorise(int id)
    {
        var e = await db.Equipements.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Équipement introuvable.");
        var ids = await acces.Depots();
        if (ids != null && !ids.Contains(e.DepotId)) throw new ErreurDroit("Ce site (dépôt) ne vous est pas affecté.");
        return e;
    }

    async Task<ConnexionEquipement> ConnexionAutorisee(int id)
    {
        var c = await db.ConnexionsEquipement.Include(x => x.Regles).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Connexion introuvable.");
        await EquipementAutorise(c.EquipementId);
        return c;
    }

    static string? Texte(string? v, int n, string champ)
    {
        var t = v?.Trim();
        if (t?.Length > n) throw new ErreurMetier($"{champ} : {n} caractères maximum.");
        return string.IsNullOrEmpty(t) ? null : t;
    }

    object Vue(ConnexionEquipement c, bool secretsVisibles) => new
    {
        c.Id, c.EquipementId, c.Libelle, Protocole = c.Protocole.ToString(), c.Actif, c.Hote, c.Port, c.Url, c.Sujet, c.UniteModbus, c.Tls, c.Utilisateur,
        MotDePasseDefini = !string.IsNullOrEmpty(c.MotDePasse), Jeton = secretsVisibles ? c.Jeton : c.Jeton == null ? null : c.Jeton[..6] + "…",
        c.IntervalleSecondes, c.AlarmePerteConnexion, c.EchecsAvantAlarme, c.SilenceMinutes, NiveauPerteConnexion = c.NiveauPerteConnexion.ToString(),
        c.DemandeSurAlarmeNonPrevue, c.DernierContact, c.DerniereLecture, c.EchecsConsecutifs, c.DerniereErreur,
        DernieresValeurs = string.IsNullOrEmpty(c.DernieresValeurs) ? null : JsonNode.Parse(c.DernieresValeurs),
        EnLigne = EnLigne(c),
        Regles = c.Regles.OrderBy(r => r.Ordre).Select(r => new
        {
            r.Id, r.Libelle, r.Variable, Operateur = r.Operateur.ToString(), r.Valeur, Niveau = r.Niveau.ToString(), Priorite = r.Priorite.ToString(),
            r.EquipementArrete, r.ModeDefaillanceId, r.Actif,
        }),
    };

    /// <summary>En ligne : dernier contact récent (3 intervalles pour une lecture, le silence toléré pour un envoi), sans échec en cours.</summary>
    static bool? EnLigne(ConnexionEquipement c)
    {
        if (!c.Actif) return null;
        if (c.DernierContact == null) return c.EchecsConsecutifs > 0 ? false : null;
        if (Interroges.Contains(c.Protocole)) return c.EchecsConsecutifs == 0 && c.DernierContact > DateTime.UtcNow.AddSeconds(-3 * Math.Max(10, c.IntervalleSecondes) - 30);
        if (c.Protocole == ProtocoleConnexion.Mqtt && c.EchecsConsecutifs > 0) return false;
        return c.SilenceMinutes == null ? true : c.DernierContact > DateTime.UtcNow.AddMinutes(-c.SilenceMinutes.Value);
    }

    public async Task<object> Connexions(int equipementId)
    {
        await Autoriser(ActionDroit.Lire);
        await EquipementAutorise(equipementId);
        var modif = await droits.Peut(Modules.Gmao, ActionDroit.Modifier);
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        var liste = await db.ConnexionsEquipement.AsNoTracking().Include(c => c.Regles).Where(c => c.EquipementId == equipementId).OrderBy(c => c.Id).ToListAsync();
        return new
        {
            Connexions = liste.Select(c => Vue(c, modif)),
            Alarmes = await Evenements(equipementId, null, null, 60, 100),
            SyslogPort = p.GmaoSyslogPort,
        };
    }

    public async Task<object> EnregistrerConnexion(int? id, int equipementId, ConnexionSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        ConnexionEquipement c;
        if (id == null)
        {
            var e = await EquipementAutorise(equipementId);
            if (e.Statut == StatutEquipement.Reforme) throw new ErreurMetier("Cet équipement est réformé.");
            c = new ConnexionEquipement { EquipementId = e.Id };
            db.ConnexionsEquipement.Add(c);
        }
        else c = await ConnexionAutorisee(id.Value);

        c.Libelle = Texte(s.Libelle, 120, "Le libellé") ?? s.Protocole switch
        {
            ProtocoleConnexion.Webhook => "Alarmes envoyées par l'équipement",
            ProtocoleConnexion.HttpInterrogation => "Lecture HTTP",
            ProtocoleConnexion.ModbusTcp => "Automate Modbus TCP",
            ProtocoleConnexion.Ping => "Présence réseau",
            ProtocoleConnexion.Syslog => "Journal syslog",
            _ => "Capteurs MQTT",
        };
        c.Protocole = s.Protocole; c.Actif = s.Actif;
        c.Hote = Texte(s.Hote, 255, "L'adresse"); c.Url = Texte(s.Url, 1000, "L'URL"); c.Sujet = Texte(s.Sujet, 500, "Le sujet MQTT");
        c.Port = s.Port is > 0 and <= 65535 ? s.Port : s.Port == null || s.Port == 0 ? null : throw new ErreurMetier("Port : 1 à 65535.");
        c.UniteModbus = s.UniteModbus is >= 0 and <= 255 ? s.UniteModbus : throw new ErreurMetier("Numéro d'esclave Modbus : 0 à 255.");
        c.Tls = s.Tls; c.Utilisateur = Texte(s.Utilisateur, 200, "L'utilisateur");
        if (s.MotDePasse != null) c.MotDePasse = s.MotDePasse.Length == 0 ? null : secrets.Chiffrer(Texte(s.MotDePasse, 500, "Le mot de passe"));
        c.IntervalleSecondes = Math.Clamp(s.IntervalleSecondes, 10, 86400);
        c.AlarmePerteConnexion = s.AlarmePerteConnexion; c.EchecsAvantAlarme = Math.Clamp(s.EchecsAvantAlarme, 1, 100);
        c.SilenceMinutes = s.SilenceMinutes is > 0 ? Math.Min(s.SilenceMinutes.Value, 100000) : null;
        c.NiveauPerteConnexion = s.NiveauPerteConnexion; c.DemandeSurAlarmeNonPrevue = s.DemandeSurAlarmeNonPrevue;
        switch (c.Protocole)
        {
            case ProtocoleConnexion.HttpInterrogation:
                if (!Uri.TryCreate(c.Url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https")) throw new ErreurMetier("Indiquez l'adresse http:// ou https:// à interroger.");
                break;
            case ProtocoleConnexion.ModbusTcp or ProtocoleConnexion.Ping or ProtocoleConnexion.Syslog or ProtocoleConnexion.Mqtt:
                if (c.Hote == null) throw new ErreurMetier(c.Protocole == ProtocoleConnexion.Mqtt ? "Indiquez l'adresse du serveur MQTT." : "Indiquez l'adresse IP ou le nom de l'équipement.");
                break;
        }
        if (c.Protocole == ProtocoleConnexion.Mqtt && c.Sujet == null) throw new ErreurMetier("Indiquez le sujet MQTT auquel s'abonner (ex. usine/presse1/#).");
        if (c.Protocole == ProtocoleConnexion.Webhook && c.Jeton == null) c.Jeton = PointeuseService.NouveauJeton();
        if (c.Protocole != ProtocoleConnexion.Webhook) c.Jeton = null;

        var saisies = s.Regles ?? new();
        if (saisies.Count > 100) throw new ErreurMetier("100 règles au plus par connexion.");
        var gardees = saisies.Where(r => r.Id != null).Select(r => r.Id!.Value).ToHashSet();
        c.Regles.RemoveAll(r => !gardees.Contains(r.Id));
        var ordre = 0;
        foreach (var r in saisies)
        {
            var regle = r.Id == null ? null : c.Regles.FirstOrDefault(x => x.Id == r.Id);
            if (regle == null) { regle = new RegleAlarme(); c.Regles.Add(regle); }
            var variable = Texte(r.Variable, 200, "La variable") ?? (r.Operateur == OperateurRegle.Toujours ? "" : throw new ErreurMetier($"Règle {ordre + 1} : indiquez la variable testée."));
            if (c.Protocole == ProtocoleConnexion.ModbusTcp && SupervisionCalculs.AnalyserAdresseModbus(variable) == null)
                throw new ErreurMetier($"Règle {ordre + 1} : variable Modbus « {variable} » non reconnue (ex. hr:100, ir:5:f, co:3, di:0).");
            if (r.Operateur == OperateurRegle.Expression && SupervisionCalculs.ExpressionValide(r.Valeur) is { } erreur)
                throw new ErreurMetier($"Règle {ordre + 1} : expression invalide ({erreur}).");
            if (r.Operateur is OperateurRegle.Superieur or OperateurRegle.SuperieurOuEgal or OperateurRegle.Inferieur or OperateurRegle.InferieurOuEgal
                && SupervisionCalculs.Decimal(r.Valeur) == null)
                throw new ErreurMetier($"Règle {ordre + 1} : un seuil numérique est attendu.");
            if (r.ModeDefaillanceId != null && !await db.CodesDefaillance.AnyAsync(x => x.Id == r.ModeDefaillanceId && x.Type == TypeCodeDefaillance.Mode))
                throw new ErreurMetier($"Règle {ordre + 1} : mode de défaillance introuvable.");
            regle.Ordre = ordre++;
            regle.Variable = variable;
            regle.Operateur = r.Operateur; regle.Valeur = Texte(r.Valeur, 500, "La valeur");
            regle.Libelle = Texte(r.Libelle, 200, "Le libellé de la règle") ?? SupervisionCalculs.Condition(variable, r.Operateur, regle.Valeur);
            regle.Niveau = r.Niveau; regle.EquipementArrete = r.EquipementArrete && r.Niveau == NiveauAlarme.Panne;
            regle.Priorite = r.Priorite ?? SupervisionCalculs.PrioriteParDefaut(r.Niveau, CriticiteEquipement.B);
            regle.ModeDefaillanceId = r.ModeDefaillanceId; regle.Actif = r.Actif;
        }
        c.ModifieLe = DateTime.UtcNow; c.ModifiePar = acces.Login;
        c.EchecsConsecutifs = 0; c.DerniereErreur = null; c.DerniereLecture = null;
        await db.SaveChangesAsync();
        return Vue(c, true);
    }

    public async Task<object> SupprimerConnexion(int id)
    {
        await Autoriser(ActionDroit.Supprimer);
        var c = await ConnexionAutorisee(id);
        await db.EvenementsEquipement.Where(e => e.ConnexionEquipementId == id).ExecuteUpdateAsync(s => s
            .SetProperty(e => e.ConnexionEquipementId, (int?)null).SetProperty(e => e.RegleAlarmeId, (int?)null));
        db.ConnexionsEquipement.Remove(c);
        await db.SaveChangesAsync();
        return new { Id = id };
    }

    public async Task<object> NouveauJeton(int id)
    {
        await Autoriser(ActionDroit.Modifier);
        var c = await ConnexionAutorisee(id);
        if (c.Protocole != ProtocoleConnexion.Webhook) throw new ErreurMetier("Seule une connexion par envoi HTTP (webhook) a un jeton.");
        c.Jeton = PointeuseService.NouveauJeton();
        await db.SaveChangesAsync();
        return new { c.Jeton };
    }

    /// <summary>Lecture réelle de l'équipement (HTTP, Modbus, ping, MQTT) et évaluation des règles, sans ouvrir de demande.</summary>
    public async Task<object> Tester(int id)
    {
        await Autoriser(ActionDroit.Modifier);
        var c = await ConnexionAutorisee(id);
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var vars = c.Protocole switch
            {
                ProtocoleConnexion.Mqtt => await LecteursSupervision.AttendreMqtt(c, secrets.Dechiffrer(c.MotDePasse), TimeSpan.FromSeconds(12), cts.Token),
                ProtocoleConnexion.Webhook or ProtocoleConnexion.Syslog => throw new ErreurMetier("Cette connexion attend les envois de l'équipement : utilisez « Simuler » avec un exemple de message, ou déclenchez une alarme sur l'équipement."),
                _ => await Lire(c, cts.Token),
            };
            return new { Ok = true, Erreur = (string?)null, Variables = vars, Regles = Simulation(c, vars) };
        }
        catch (ErreurMetier) { throw; }
        catch (Exception ex) { return new { Ok = false, Erreur = Message(ex), Variables = new Dictionary<string, string>(), Regles = Simulation(c, new()) }; }
    }

    /// <summary>Évaluation des règles sur un exemple de message (JSON, texte ou ligne syslog), sans rien enregistrer.</summary>
    public async Task<object> Simuler(int id, SimulationSaisie s)
    {
        await Autoriser(ActionDroit.Lire);
        var c = await ConnexionAutorisee(id);
        var contenu = s.Contenu ?? "";
        if (contenu.Length > 100_000) throw new ErreurMetier("Exemple trop long.");
        var vars = c.Protocole == ProtocoleConnexion.Syslog ? SupervisionCalculs.VariablesSyslog(SupervisionCalculs.AnalyserSyslog(contenu)) : SupervisionCalculs.Variables(contenu);
        var explicite = Explicite(vars);
        return new
        {
            Ok = true, Erreur = (string?)null, Variables = vars, Regles = Simulation(c, vars),
            Explicite = explicite == null ? null : new { explicite.Value.Code, Niveau = explicite.Value.Niveau?.ToString(), explicite.Value.RetourNormal, explicite.Value.Message },
        };
    }

    static object Simulation(ConnexionEquipement c, Dictionary<string, string> vars) => c.Regles.OrderBy(r => r.Ordre).Select(r =>
    {
        var lu = Valeur(r, vars);
        return new { r.Id, r.Libelle, Condition = SupervisionCalculs.Condition(r.Variable, r.Operateur, r.Valeur), Lu = lu, Declenchee = r.Actif && SupervisionCalculs.Evaluer(r.Operateur, lu, r.Valeur), Niveau = r.Niveau.ToString() };
    }).ToList();

    static string? Valeur(RegleAlarme r, Dictionary<string, string> vars)
    {
        if (r.Variable.Length == 0) return vars.GetValueOrDefault("message") ?? vars.GetValueOrDefault("code") ?? (vars.Count > 0 ? vars.First().Value : null);
        return vars.TryGetValue(r.Variable, out var v) ? v : null;
    }

    // ───────────── Vue d'ensemble et journal ─────────────

    async Task<object> Evenements(int? equipementId, bool? actives, NiveauAlarme? niveau, int jours, int max)
    {
        var ids = await acces.Depots();
        var depuis = DateTime.UtcNow.AddDays(-Math.Clamp(jours, 1, 3660));
        var q = db.EvenementsEquipement.AsNoTracking().Where(e => ids == null || db.Equipements.Any(x => x.Id == e.EquipementId && ids.Contains(x.DepotId)));
        if (equipementId != null) q = q.Where(e => e.EquipementId == equipementId);
        if (actives == true) q = q.Where(e => e.Active); else q = q.Where(e => e.Active || e.DerniereOccurrence >= depuis);
        if (niveau != null) q = q.Where(e => e.Niveau == niveau);
        var r = await q.OrderByDescending(e => e.Active).ThenByDescending(e => e.DerniereOccurrence).Take(max).Select(e => new
        {
            e.Id, e.EquipementId, Equipement = db.Equipements.Where(x => x.Id == e.EquipementId).Select(x => x.Code + " — " + x.Designation).FirstOrDefault(),
            e.ConnexionEquipementId, Connexion = db.ConnexionsEquipement.Where(x => x.Id == e.ConnexionEquipementId).Select(x => x.Libelle).FirstOrDefault(),
            e.Date, e.Niveau, e.Code, e.Message, e.Valeur, e.Occurrences, e.DerniereOccurrence, e.Active, e.RetourNormalLe,
            e.DemandeInterventionId, Demande = db.DemandesIntervention.Where(d => d.Id == e.DemandeInterventionId).Select(d => d.Numero).FirstOrDefault(),
            DemandeStatut = db.DemandesIntervention.Where(d => d.Id == e.DemandeInterventionId).Select(d => d.Statut).FirstOrDefault(),
            e.AcquitteLe, e.AcquittePar,
        }).ToListAsync();
        return r.Select(e => new
        {
            e.Id, e.EquipementId, e.Equipement, e.ConnexionEquipementId, e.Connexion, e.Date, Niveau = e.Niveau.ToString(), e.Code, e.Message, e.Valeur,
            e.Occurrences, e.DerniereOccurrence, e.Active, e.RetourNormalLe, e.DemandeInterventionId, e.Demande,
            DemandeStatut = e.DemandeInterventionId == null ? null : e.DemandeStatut.ToString(), e.AcquitteLe, e.AcquittePar,
        }).ToList();
    }

    public async Task<object> VueEnsemble(bool? actives, NiveauAlarme? niveau, int? equipementId, int jours = 7)
    {
        await Autoriser(ActionDroit.Lire);
        var ids = await acces.Depots();
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        var connexions = await db.ConnexionsEquipement.AsNoTracking().Include(c => c.Equipement)
            .Where(c => ids == null || ids.Contains(c.Equipement!.DepotId)).OrderBy(c => c.Equipement!.Code).ThenBy(c => c.Id).ToListAsync();
        var liste = connexions.Select(c => new
        {
            c.Id, c.EquipementId, Equipement = c.Equipement!.Code + " — " + c.Equipement.Designation, StatutEquipement = c.Equipement.Statut.ToString(),
            Criticite = c.Equipement.Criticite.ToString(), c.Libelle, Protocole = c.Protocole.ToString(), Adresse = c.Url ?? c.Hote, c.Actif,
            EnLigne = EnLigne(c), c.DernierContact, c.DerniereErreur, c.EchecsConsecutifs,
        }).ToList();
        return new
        {
            Connexions = liste,
            Total = liste.Count(c => c.Actif), EnLigne = liste.Count(c => c.EnLigne == true), HorsLigne = liste.Count(c => c.EnLigne == false),
            AlarmesActives = await db.EvenementsEquipement.CountAsync(e => e.Active && e.Niveau != NiveauAlarme.Information
                && (ids == null || db.Equipements.Any(x => x.Id == e.EquipementId && ids.Contains(x.DepotId)))),
            Evenements = await Evenements(equipementId, actives, niveau, jours, 500),
            SyslogPort = p.GmaoSyslogPort,
        };
    }

    async Task<EvenementEquipement> EvenementAutorise(int id)
    {
        var e = await db.EvenementsEquipement.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Alarme introuvable.");
        await EquipementAutorise(e.EquipementId);
        return e;
    }

    public async Task<object> Acquitter(int id)
    {
        await Autoriser(ActionDroit.Modifier);
        var e = await EvenementAutorise(id);
        e.AcquitteLe ??= DateTime.UtcNow; e.AcquittePar ??= acces.Login;
        await db.SaveChangesAsync();
        return new { e.Id, e.AcquitteLe, e.AcquittePar };
    }

    /// <summary>Clôture manuelle d'une alarme qui ne se lève pas d'elle-même (message syslog, alarme envoyée sans retour à la normale).</summary>
    public async Task<object> Clore(int id)
    {
        await Autoriser(ActionDroit.Modifier);
        var e = await EvenementAutorise(id);
        if (e.Active) { e.Active = false; e.RetourNormalLe = DateTime.UtcNow; }
        e.AcquitteLe ??= DateTime.UtcNow; e.AcquittePar ??= acces.Login;
        await db.SaveChangesAsync();
        return new { e.Id, e.Active };
    }

    // ───────────── Réception (sans utilisateur : équipement, tâches de fond) ─────────────

    async Task<bool> ModuleActif() => await db.Parametres.AsNoTracking().AnyAsync(p => p.GmaoActive);

    /// <summary>Connexion reconnue par son jeton (webhook) ; null si inconnue, inactive ou module désactivé.</summary>
    public async Task<ConnexionEquipement?> ParJeton(string? jeton)
    {
        if (string.IsNullOrWhiteSpace(jeton) || jeton.Length < 20 || jeton.Length > 64) return null;
        if (!await ModuleActif()) return null;
        return await db.ConnexionsEquipement.AsNoTracking().FirstOrDefaultAsync(c => c.Jeton == jeton && c.Actif && c.Protocole == ProtocoleConnexion.Webhook);
    }

    /// <summary>Alarmes envoyées par l'équipement : un objet JSON, un tableau ou « { evenements: [...] } », ou du texte.</summary>
    public async Task<ResultatSupervision> RecevoirWebhook(int connexionId, string contenu)
    {
        var t = contenu.Trim();
        var lots = new List<Dictionary<string, string>>();
        JsonNode? n = null;
        if (t.StartsWith('{') || t.StartsWith('['))
        {
            try { n = JsonNode.Parse(t); } catch (JsonException) { throw new ErreurMetier("JSON invalide."); }
        }
        var elements = n switch
        {
            JsonArray a => a.ToList(),
            JsonObject o when o["evenements"] is JsonArray a => a.ToList(),
            JsonObject o when o["events"] is JsonArray a => a.ToList(),
            JsonObject o when o["alarmes"] is JsonArray a => a.ToList(),
            _ => null,
        };
        if (elements != null)
        {
            if (elements.Count > 500) throw new ErreurMetier("500 événements au plus par envoi.");
            lots.AddRange(elements.Select(e => SupervisionCalculs.Aplatir(e)));
        }
        else lots.Add(n != null ? SupervisionCalculs.Aplatir(n) : SupervisionCalculs.Variables(t));
        var total = new ResultatSupervision(0, 0, new());
        foreach (var vars in lots)
        {
            var r = await Traiter(connexionId, vars, etat: true);
            total = new(total.Declenchees + r.Declenchees, total.Levees + r.Levees, total.Demandes.Concat(r.Demandes).ToList());
        }
        return total;
    }

    public Task<ResultatSupervision> RecevoirSyslog(int connexionId, MessageSyslog m) => Traiter(connexionId, SupervisionCalculs.VariablesSyslog(m), etat: false, syslog: m);

    public Task<ResultatSupervision> RecevoirMqtt(int connexionId, string sujet, string contenu)
    {
        var vars = SupervisionCalculs.Variables(contenu);
        vars["sujet"] = sujet;
        return Traiter(connexionId, vars, etat: true);
    }

    record struct AlarmeExplicite(string? Code, NiveauAlarme? Niveau, bool RetourNormal, string? Message);

    /// <summary>Alarme décrite par l'équipement lui-même (code, niveau, message), à défaut de règle.</summary>
    static AlarmeExplicite? Explicite(Dictionary<string, string> vars)
    {
        string? Premier(string[] cles) => cles.Select(k => vars.GetValueOrDefault(k)).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        var texteNiveau = Premier(ClesNiveau);
        var code = Premier(ClesCode);
        if (texteNiveau == null) return null;
        var niveau = SupervisionCalculs.Niveau(texteNiveau, out var retour);
        if (niveau == null && !retour) return null;
        return new AlarmeExplicite(code, niveau, retour, Premier(ClesMessage));
    }

    /// <summary>Traitement d'une lecture ou d'un envoi : règles, alarme explicite, retour de la connexion, demandes d'intervention.</summary>
    public async Task<ResultatSupervision> Traiter(int connexionId, Dictionary<string, string> vars, bool etat, MessageSyslog? syslog = null)
    {
        await Verrou.WaitAsync();
        try
        {
            if (!await ModuleActif()) return new(0, 0, new());
            var c = await db.ConnexionsEquipement.Include(x => x.Regles).Include(x => x.Equipement).FirstOrDefaultAsync(x => x.Id == connexionId);
            if (c == null || !c.Actif) return new(0, 0, new());
            var maintenant = DateTime.UtcNow;
            c.DernierContact = maintenant; c.EchecsConsecutifs = 0; c.DerniereErreur = null;
            c.DernieresValeurs = JsonSerializer.Serialize(vars.Take(60).ToDictionary(k => k.Key, k => SupervisionCalculs.Tronquer(k.Value, 300)));
            var declenchees = 0; var levees = 0; var demandes = new List<string>();
            await using var tx = await db.Database.BeginTransactionAsync();
            if (await Lever(c.EquipementId, SupervisionCalculs.ClePerteConnexion(c.Id), maintenant)) levees++;
            var regleDeclenchee = false;
            foreach (var r in c.Regles.Where(r => r.Actif).OrderBy(r => r.Ordre))
            {
                var lu = Valeur(r, vars);
                if (SupervisionCalculs.Evaluer(r.Operateur, lu, r.Valeur))
                {
                    regleDeclenchee = true;
                    var msg = $"{r.Libelle} ({SupervisionCalculs.Condition(r.Variable, r.Operateur, r.Valeur)}{(lu != null && r.Variable.Length > 0 && r.Operateur != OperateurRegle.Contient && r.Operateur != OperateurRegle.Expression ? $", valeur lue {lu}" : "")})";
                    if (syslog != null || (lu != null && lu.Length > 40)) msg += " : " + SupervisionCalculs.Tronquer(syslog?.Message ?? lu, 500);
                    var d = await Declencher(c, r, $"r{r.Id}", r.Niveau, r.Priorite, r.EquipementArrete, r.ModeDefaillanceId, vars.GetValueOrDefault("code"), msg, lu, maintenant);
                    declenchees++;
                    if (d != null) demandes.Add(d);
                }
                else if (etat && lu != null && await Lever(c.EquipementId, $"r{r.Id}", maintenant)) levees++;
            }
            var ex = Explicite(vars);
            if (ex != null)
            {
                var cle = "c:" + SupervisionCalculs.Tronquer(ex.Value.Code ?? "alarme", 200);
                if (ex.Value.RetourNormal) { if (await Lever(c.EquipementId, cle, maintenant)) levees++; }
                else if (!regleDeclenchee && ex.Value.Niveau is { } niv && (c.DemandeSurAlarmeNonPrevue || niv == NiveauAlarme.Information))
                {
                    var msg = ex.Value.Message ?? ex.Value.Code ?? "Alarme de l'équipement";
                    if (ex.Value.Code != null && ex.Value.Message != null) msg = $"{ex.Value.Code} : {ex.Value.Message}";
                    var d = await Declencher(c, null, cle, niv, SupervisionCalculs.PrioriteParDefaut(niv, c.Equipement!.Criticite), false, null, ex.Value.Code, msg, vars.GetValueOrDefault("valeur"), maintenant);
                    declenchees++;
                    if (d != null) demandes.Add(d);
                }
            }
            else if (syslog != null && !regleDeclenchee && c.DemandeSurAlarmeNonPrevue && SupervisionCalculs.NiveauSyslog(syslog.Severite) is var ns && ns != NiveauAlarme.Information)
            {
                // Syslog sans règle : les messages d'erreur (gravité 0 à 3) et d'avertissement (4) sont des alarmes, regroupées par programme.
                var d = await Declencher(c, null, "s:" + SupervisionCalculs.Tronquer(syslog.Programme ?? "syslog", 100) + ":" + ns, ns,
                    SupervisionCalculs.PrioriteParDefaut(ns, c.Equipement!.Criticite), false, null, syslog.Programme, syslog.Message, null, maintenant);
                declenchees++;
                if (d != null) demandes.Add(d);
            }
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return new(declenchees, levees, demandes);
        }
        finally { Verrou.Release(); }
    }

    /// <summary>Lecture ou réception en échec : après le nombre d'échecs ou le silence toléré, alarme « équipement injoignable ».</summary>
    public async Task Echec(int connexionId, string erreur)
    {
        await Verrou.WaitAsync();
        try
        {
            if (!await ModuleActif()) return;
            var c = await db.ConnexionsEquipement.Include(x => x.Equipement).FirstOrDefaultAsync(x => x.Id == connexionId);
            if (c == null || !c.Actif) return;
            c.EchecsConsecutifs++; c.DerniereErreur = SupervisionCalculs.Tronquer(erreur, 1000);
            await using var tx = await db.Database.BeginTransactionAsync();
            if (c.AlarmePerteConnexion && c.EchecsConsecutifs >= c.EchecsAvantAlarme)
                await Declencher(c, null, SupervisionCalculs.ClePerteConnexion(c.Id), c.NiveauPerteConnexion,
                    SupervisionCalculs.PrioriteParDefaut(c.NiveauPerteConnexion, c.Equipement!.Criticite), false, null, "INJOIGNABLE",
                    $"Équipement injoignable ({c.Libelle}, {c.Protocole}{((c.Url ?? c.Hote) is { } a ? " " + a : "")}) : {erreur}", null, DateTime.UtcNow);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        finally { Verrou.Release(); }
    }

    /// <summary>Connexions par envoi (webhook, syslog, MQTT) restées silencieuses au-delà du délai toléré.</summary>
    public async Task VerifierSilences()
    {
        if (!await ModuleActif()) return;
        var maintenant = DateTime.UtcNow;
        var silencieuses = await db.ConnexionsEquipement.AsNoTracking()
            .Where(c => c.Actif && c.AlarmePerteConnexion && c.SilenceMinutes != null && !Interroges.Contains(c.Protocole))
            .Select(c => new { c.Id, c.SilenceMinutes, Depuis = c.DernierContact ?? c.ModifieLe }).ToListAsync();
        foreach (var c in silencieuses.Where(c => c.Depuis < maintenant.AddMinutes(-c.SilenceMinutes!.Value)))
        {
            var cle = SupervisionCalculs.ClePerteConnexion(c.Id);
            var deja = await db.EvenementsEquipement.AnyAsync(e => e.ConnexionEquipementId == c.Id && e.Cle == cle && e.Active);
            if (!deja) await Echec(c.Id, $"aucun message depuis plus de {c.SilenceMinutes} minutes");
        }
    }

    async Task<bool> Lever(int equipementId, string cle, DateTime date)
    {
        var e = await db.EvenementsEquipement.FirstOrDefaultAsync(x => x.EquipementId == equipementId && x.Cle == cle && x.Active);
        if (e == null) return false;
        e.Active = false; e.RetourNormalLe = date;
        return true;
    }

    /// <summary>
    /// Alarme : une alarme déjà active est seulement comptée (pas de seconde demande). Une nouvelle alarme est journalisée et,
    /// pour un avertissement ou une panne, ouvre une demande d'intervention, sauf si l'équipement est déjà en maintenance,
    /// à l'arrêt ou réformé. Si la réparation précédente est terminée et que l'alarme persiste, une nouvelle demande est ouverte.
    /// </summary>
    async Task<string?> Declencher(ConnexionEquipement c, RegleAlarme? r, string cle, NiveauAlarme niveau, PrioriteMaintenance priorite, bool arrete,
        int? modeId, string? code, string message, string? valeur, DateTime date)
    {
        var eq = c.Equipement ?? await db.Equipements.FirstAsync(x => x.Id == c.EquipementId);
        var active = await db.EvenementsEquipement.FirstOrDefaultAsync(x => x.EquipementId == c.EquipementId && x.Cle == cle && x.Active);
        if (active != null)
        {
            active.Occurrences++; active.DerniereOccurrence = date; active.Valeur = SupervisionCalculs.Tronquer(valeur, 500);
            if (active.DemandeInterventionId == null || !await ReparationTerminee(active.DemandeInterventionId.Value)) return null;
            active.Active = false; active.RetourNormalLe = date;
        }
        var ev = new EvenementEquipement
        {
            EquipementId = c.EquipementId, ConnexionEquipementId = c.Id, RegleAlarmeId = r?.Id, Cle = cle, Date = date, DerniereOccurrence = date,
            Niveau = niveau, Code = SupervisionCalculs.Tronquer(code, 100), Message = SupervisionCalculs.Tronquer(message, 2000), Valeur = SupervisionCalculs.Tronquer(valeur, 500),
        };
        db.EvenementsEquipement.Add(ev);
        if (niveau == NiveauAlarme.Information || eq.Statut is StatutEquipement.Reforme or StatutEquipement.Arrete or StatutEquipement.EnMaintenance)
        {
            await db.SaveChangesAsync();
            return null;
        }
        var d = new DemandeIntervention
        {
            Numero = await sequences.Suivant("DIN", DateOnly.FromDateTime(DateTime.Today)), Date = date, EquipementId = eq.Id,
            Description = SupervisionCalculs.Tronquer($"[Alarme automatique — {(niveau == NiveauAlarme.Panne ? "panne" : "avertissement")}] {message} (source : {c.Libelle})", 2000),
            Priorite = priorite, EquipementArrete = arrete, Demandeur = "Supervision", Automatique = true, ModeDefaillanceId = modeId,
        };
        db.DemandesIntervention.Add(d);
        if (arrete && eq.Statut == StatutEquipement.EnService) eq.Statut = StatutEquipement.EnPanne;
        await db.SaveChangesAsync();
        ev.DemandeInterventionId = d.Id;
        await db.SaveChangesAsync();
        log.LogInformation("Supervision : demande {Numero} ouverte pour l'équipement {Code} ({Message})", d.Numero, eq.Code, message);
        return d.Numero;
    }

    /// <summary>La demande liée à l'alarme a abouti à une réparation terminée : une alarme qui persiste est une nouvelle défaillance.</summary>
    async Task<bool> ReparationTerminee(int demandeId)
    {
        var d = await db.DemandesIntervention.AsNoTracking().Where(x => x.Id == demandeId).Select(x => new { x.Statut, x.OrdreTravailId }).FirstOrDefaultAsync();
        if (d == null || d.Statut == StatutDemandeIntervention.Annulee) return true;
        if (d.OrdreTravailId == null) return false;
        var s = await db.OrdresTravail.AsNoTracking().Where(o => o.Id == d.OrdreTravailId).Select(o => o.Statut).FirstOrDefaultAsync();
        return s is StatutOrdreTravail.Termine or StatutOrdreTravail.Cloture or StatutOrdreTravail.Annule;
    }

    // ───────────── Lectures périodiques ─────────────

    /// <summary>Connexions interrogées dont la lecture est due.</summary>
    public async Task<List<int>> LecturesDues()
    {
        if (!await ModuleActif()) return new();
        var maintenant = DateTime.UtcNow;
        var l = await db.ConnexionsEquipement.AsNoTracking().Where(c => c.Actif && Interroges.Contains(c.Protocole))
            .Select(c => new { c.Id, c.DerniereLecture, c.IntervalleSecondes }).ToListAsync();
        return l.Where(c => c.DerniereLecture == null || c.DerniereLecture < maintenant.AddSeconds(-Math.Max(10, c.IntervalleSecondes))).Select(c => c.Id).ToList();
    }

    public async Task Interroger(int connexionId, CancellationToken ct)
    {
        var c = await db.ConnexionsEquipement.Include(x => x.Regles).FirstOrDefaultAsync(x => x.Id == connexionId, ct);
        if (c == null || !c.Actif) return;
        c.DerniereLecture = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        Dictionary<string, string> vars;
        try { vars = await Lire(c, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            db.ChangeTracker.Clear();
            await Echec(connexionId, Message(ex));
            return;
        }
        db.ChangeTracker.Clear();
        await Traiter(connexionId, vars, etat: true);
    }

    static string Message(Exception ex) => ex switch
    {
        TaskCanceledException or OperationCanceledException => "délai dépassé : l'équipement ne répond pas",
        SocketException s => $"réseau : {s.SocketErrorCode} ({s.Message})",
        HttpRequestException h => h.StatusCode != null ? $"HTTP {(int)h.StatusCode.Value} {h.StatusCode}" : h.InnerException?.Message ?? h.Message,
        _ => ex.Message,
    };

    async Task<Dictionary<string, string>> Lire(ConnexionEquipement c, CancellationToken ct) => c.Protocole switch
    {
        ProtocoleConnexion.HttpInterrogation => await LecteursSupervision.LireHttp(c, secrets.Dechiffrer(c.MotDePasse), ct),
        ProtocoleConnexion.ModbusTcp => await LecteursSupervision.LireModbus(c, ct),
        ProtocoleConnexion.Ping => await LecteursSupervision.Ping(c.Hote!),
        ProtocoleConnexion.Mqtt => await LecteursSupervision.AttendreMqtt(c, secrets.Dechiffrer(c.MotDePasse), TimeSpan.FromSeconds(12), ct),
        _ => throw new ErreurMetier("Cette connexion ne se lit pas : elle reçoit les envois de l'équipement."),
    };

    /// <summary>Connexions MQTT actives, avec leur mot de passe déchiffré (tâche d'abonnement).</summary>
    public async Task<List<(ConnexionEquipement Connexion, string? MotDePasse)>> ConnexionsMqtt()
    {
        if (!await ModuleActif()) return new();
        var l = await db.ConnexionsEquipement.AsNoTracking().Where(c => c.Actif && c.Protocole == ProtocoleConnexion.Mqtt).ToListAsync();
        var r = new List<(ConnexionEquipement, string?)>();
        foreach (var c in l)
        {
            try { r.Add((c, secrets.Dechiffrer(c.MotDePasse))); }
            catch (ErreurMetier ex) { await Echec(c.Id, ex.Message); }
        }
        return r;
    }

    /// <summary>Connexions syslog actives : adresse ou nom d'hôte de l'émetteur.</summary>
    public async Task<(int Port, List<(int Id, string Hote)> Connexions)> ConfigurationSyslog()
    {
        var p = await db.Parametres.AsNoTracking().Select(x => new { x.GmaoActive, x.GmaoSyslogPort }).FirstAsync();
        if (!p.GmaoActive || p.GmaoSyslogPort <= 0) return (0, new());
        var l = await db.ConnexionsEquipement.AsNoTracking().Where(c => c.Actif && c.Protocole == ProtocoleConnexion.Syslog && c.Hote != null)
            .Select(c => new { c.Id, c.Hote }).ToListAsync();
        return (p.GmaoSyslogPort, l.Select(c => (c.Id, c.Hote!)).ToList());
    }
}

/// <summary>Lecture des équipements : HTTP, Modbus TCP, ping et abonnement MQTT (protocole 3.1.1, QoS 0 et 1).</summary>
public static class LecteursSupervision
{
    public static async Task<Dictionary<string, string>> LireHttp(ConnexionEquipement c, string? motDePasse, CancellationToken ct)
    {
        // Les équipements industriels ont souvent un certificat autosigné : il est accepté pour une lecture d'état.
        using var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
        using var req = new HttpRequestMessage(HttpMethod.Get, c.Url);
        req.Headers.Accept.ParseAdd("application/json, text/plain, */*");
        if (!string.IsNullOrEmpty(c.Utilisateur))
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{c.Utilisateur}:{motDePasse}")));
        else if (!string.IsNullOrEmpty(motDePasse)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", motDePasse);
        using var rep = await http.SendAsync(req, ct);
        if (rep.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) throw new HttpRequestException("accès refusé par l'équipement (identifiants)", null, rep.StatusCode);
        if ((int)rep.StatusCode >= 500 || rep.StatusCode == HttpStatusCode.NotFound) throw new HttpRequestException(null, null, rep.StatusCode);
        var corps = await rep.Content.ReadAsStringAsync(ct);
        if (corps.Length > 1_000_000) corps = corps[..1_000_000];
        var vars = SupervisionCalculs.Variables(corps);
        vars["statut_http"] = ((int)rep.StatusCode).ToString();
        return vars;
    }

    public static async Task<Dictionary<string, string>> Ping(string hote)
    {
        using var p = new System.Net.NetworkInformation.Ping();
        var r = await p.SendPingAsync(hote, 3000);
        if (r.Status != IPStatus.Success)
        {
            await Task.Delay(500);
            r = await p.SendPingAsync(hote, 3000);
        }
        if (r.Status != IPStatus.Success) throw new Exception($"pas de réponse au ping ({r.Status})");
        return new(StringComparer.OrdinalIgnoreCase) { ["ping_ms"] = r.RoundtripTime.ToString(), ["adresse"] = r.Address?.ToString() ?? hote };
    }

    public static async Task<Dictionary<string, string>> LireModbus(ConnexionEquipement c, CancellationToken ct)
    {
        var adresses = c.Regles.Where(r => r.Actif).Select(r => r.Variable).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(v => (Variable: v, Adresse: SupervisionCalculs.AnalyserAdresseModbus(v))).Where(x => x.Adresse != null).Take(100).ToList();
        if (adresses.Count == 0) throw new Exception("aucune règle ne désigne de registre ou de bit à lire (ex. hr:100)");
        using var tcp = new TcpClient();
        using var delai = CancellationTokenSource.CreateLinkedTokenSource(ct);
        delai.CancelAfter(TimeSpan.FromSeconds(15));
        await tcp.ConnectAsync(c.Hote!, c.Port ?? 502, delai.Token);
        var flux = tcp.GetStream();
        var vars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        ushort transaction = 0;
        foreach (var (variable, a) in adresses)
        {
            transaction++;
            await flux.WriteAsync(SupervisionCalculs.TrameLectureModbus(transaction, (byte)c.UniteModbus, a!), delai.Token);
            var entete = new byte[7];
            await flux.ReadExactlyAsync(entete, delai.Token);
            var longueur = (entete[4] << 8) | entete[5];
            if (longueur is < 2 or > 260) throw new Exception("réponse Modbus invalide");
            var reponse = new byte[7 + longueur - 1];
            entete.CopyTo(reponse, 0);
            await flux.ReadExactlyAsync(reponse.AsMemory(7), delai.Token);
            vars[variable] = SupervisionCalculs.DecoderReponseModbus(reponse, a!);
        }
        return vars;
    }

    /// <summary>Connexion au serveur MQTT et abonnement au sujet de la connexion.</summary>
    public static async Task<Stream> ConnecterMqtt(ConnexionEquipement c, string? motDePasse, CancellationToken ct)
    {
        var tcp = new TcpClient();
        using (var delai = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            delai.CancelAfter(TimeSpan.FromSeconds(15));
            await tcp.ConnectAsync(c.Hote!, c.Port ?? (c.Tls ? 8883 : 1883), delai.Token);
        }
        Stream flux = tcp.GetStream();
        if (c.Tls)
        {
            var ssl = new SslStream(flux, false, (_, _, _, _) => true);
            await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = c.Hote }, ct);
            flux = ssl;
        }
        var corps = new List<byte>();
        corps.AddRange(SupervisionCalculs.ChaineMqtt("MQTT"));
        corps.Add(4);
        byte drapeaux = 0x02;
        if (!string.IsNullOrEmpty(c.Utilisateur)) drapeaux |= 0x80;
        if (!string.IsNullOrEmpty(c.Utilisateur) && motDePasse != null) drapeaux |= 0x40;
        corps.Add(drapeaux);
        corps.Add(0); corps.Add(60);
        corps.AddRange(SupervisionCalculs.ChaineMqtt($"erp-gmao-{c.Id}-{Environment.ProcessId}"));
        if (!string.IsNullOrEmpty(c.Utilisateur)) corps.AddRange(SupervisionCalculs.ChaineMqtt(c.Utilisateur));
        if (!string.IsNullOrEmpty(c.Utilisateur) && motDePasse != null) corps.AddRange(SupervisionCalculs.ChaineMqtt(motDePasse));
        await Envoyer(flux, 0x10, corps, ct);
        var (type, connack) = await Paquet(flux, ct);
        if (type != 2 || connack.Length < 2) throw new Exception("le serveur MQTT n'a pas accepté la connexion");
        if (connack[1] != 0)
            throw new Exception(connack[1] switch { 4 => "MQTT : identifiants refusés", 5 => "MQTT : connexion non autorisée", _ => $"MQTT : connexion refusée (code {connack[1]})" });
        var abonnement = new List<byte> { 0, 1 };
        abonnement.AddRange(SupervisionCalculs.ChaineMqtt(c.Sujet!));
        abonnement.Add(1);
        await Envoyer(flux, 0x82, abonnement, ct);
        return flux;
    }

    static async Task Envoyer(Stream flux, byte entete, List<byte> corps, CancellationToken ct)
    {
        var p = new List<byte> { entete };
        p.AddRange(SupervisionCalculs.LongueurMqtt(corps.Count));
        p.AddRange(corps);
        await flux.WriteAsync(p.ToArray(), ct);
        await flux.FlushAsync(ct);
    }

    public static Task PingMqtt(Stream flux, CancellationToken ct) => Envoyer(flux, 0xC0, new(), ct);

    /// <summary>Paquet MQTT suivant : type (4 bits de poids fort) et contenu ; l'octet de drapeaux est rendu en tête pour un PUBLISH.</summary>
    static async Task<(int Type, byte[] Corps)> Paquet(Stream flux, CancellationToken ct)
    {
        var un = new byte[1];
        await flux.ReadExactlyAsync(un, ct);
        var entete = un[0];
        int longueur = 0, mult = 1;
        for (var i = 0; i < 4; i++)
        {
            await flux.ReadExactlyAsync(un, ct);
            longueur += (un[0] & 0x7F) * mult;
            if ((un[0] & 0x80) == 0) break;
            mult *= 128;
        }
        if (longueur > 1_000_000) throw new Exception("message MQTT trop long");
        var corps = new byte[longueur];
        await flux.ReadExactlyAsync(corps, ct);
        return (entete >> 4, (entete >> 4) == 3 ? [entete, .. corps] : corps);
    }

    /// <summary>Message publié suivant (sujet, contenu) ; répond aux accusés et ignore les autres paquets.</summary>
    public static async Task<(string Sujet, string Contenu)> Message(Stream flux, CancellationToken ct)
    {
        while (true)
        {
            var (type, p) = await Paquet(flux, ct);
            if (type != 3) continue;
            var qos = (p[0] >> 1) & 3;
            var lg = (p[1] << 8) | p[2];
            var sujet = Encoding.UTF8.GetString(p, 3, lg);
            var pos = 3 + lg;
            if (qos > 0)
            {
                var id = new List<byte> { p[pos], p[pos + 1] };
                pos += 2;
                await Envoyer(flux, 0x40, id, ct);
            }
            return (sujet, Encoding.UTF8.GetString(p, pos, p.Length - pos));
        }
    }

    /// <summary>Test : attend un message sur le sujet pendant le délai donné.</summary>
    public static async Task<Dictionary<string, string>> AttendreMqtt(ConnexionEquipement c, string? motDePasse, TimeSpan delai, CancellationToken ct)
    {
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(delai + TimeSpan.FromSeconds(15));
        await using var flux = await ConnecterMqtt(c, motDePasse, limite.Token);
        using var attente = CancellationTokenSource.CreateLinkedTokenSource(limite.Token);
        attente.CancelAfter(delai);
        try
        {
            var (sujet, contenu) = await Message(flux, attente.Token);
            var vars = SupervisionCalculs.Variables(contenu);
            vars["sujet"] = sujet;
            return vars;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(StringComparer.OrdinalIgnoreCase) { ["info"] = $"connecté au serveur MQTT et abonné à « {c.Sujet} », mais aucun message reçu en {delai.TotalSeconds:0} secondes" };
        }
    }
}

/// <summary>Lecture périodique des équipements interrogés (HTTP, Modbus TCP, ping) et contrôle des silences.</summary>
public class SupervisionJob(IServiceScopeFactory scopes, ILogger<SupervisionJob> log) : BackgroundService
{
    readonly HashSet<int> enCours = new();

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(30), stop); } catch (OperationCanceledException) { return; }
        var silences = DateTime.MinValue;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                List<int> dues;
                using (var scope = scopes.CreateScope())
                {
                    var s = scope.ServiceProvider.GetRequiredService<SupervisionService>();
                    dues = await s.LecturesDues();
                    if (DateTime.UtcNow - silences > TimeSpan.FromMinutes(1)) { silences = DateTime.UtcNow; await s.VerifierSilences(); }
                }
                foreach (var id in dues.Take(50))
                {
                    lock (enCours) if (!enCours.Add(id)) continue;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            using var scope = scopes.CreateScope();
                            await scope.ServiceProvider.GetRequiredService<SupervisionService>().Interroger(id, stop);
                        }
                        catch (OperationCanceledException) { }
                        catch (Exception ex) { log.LogError(ex, "Supervision : lecture de la connexion {Id}", id); }
                        finally { lock (enCours) enCours.Remove(id); }
                    }, stop);
                }
            }
            catch (Exception ex) { log.LogError(ex, "Supervision des équipements"); }
            try { await Task.Delay(TimeSpan.FromSeconds(5), stop); } catch (OperationCanceledException) { return; }
        }
    }
}

/// <summary>Abonnements MQTT des équipements supervisés : une connexion par équipement, reconnectée en cas de coupure.</summary>
public class SupervisionMqttJob(IServiceScopeFactory scopes, ILogger<SupervisionMqttJob> log) : BackgroundService
{
    readonly Dictionary<int, (string Signature, CancellationTokenSource Arret)> abonnements = new();

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(20), stop); } catch (OperationCanceledException) { return; }
        while (!stop.IsCancellationRequested)
        {
            try
            {
                List<(ConnexionEquipement Connexion, string? MotDePasse)> liste;
                using (var scope = scopes.CreateScope()) liste = await scope.ServiceProvider.GetRequiredService<SupervisionService>().ConnexionsMqtt();
                var voulues = liste.ToDictionary(x => x.Connexion.Id, x => (x, Signature: $"{x.Connexion.Hote}|{x.Connexion.Port}|{x.Connexion.Tls}|{x.Connexion.Sujet}|{x.Connexion.Utilisateur}|{x.MotDePasse}"));
                foreach (var id in abonnements.Keys.ToList())
                    if (!voulues.TryGetValue(id, out var v) || v.Signature != abonnements[id].Signature)
                    {
                        abonnements[id].Arret.Cancel();
                        abonnements.Remove(id);
                    }
                foreach (var (id, v) in voulues)
                {
                    if (abonnements.ContainsKey(id)) continue;
                    var arret = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    abonnements[id] = (v.Signature, arret);
                    _ = Task.Run(() => Ecouter(v.x.Connexion, v.x.MotDePasse, arret.Token), stop);
                }
            }
            catch (Exception ex) { log.LogError(ex, "Supervision MQTT"); }
            try { await Task.Delay(TimeSpan.FromSeconds(30), stop); } catch (OperationCanceledException) { break; }
        }
        foreach (var a in abonnements.Values) a.Arret.Cancel();
    }

    async Task Ecouter(ConnexionEquipement c, string? motDePasse, CancellationToken ct)
    {
        var attente = TimeSpan.FromSeconds(10);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var flux = await LecteursSupervision.ConnecterMqtt(c, motDePasse, ct);
                attente = TimeSpan.FromSeconds(10);
                using var vie = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var maintien = Task.Run(async () =>
                {
                    while (!vie.IsCancellationRequested)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(30), vie.Token);
                        await LecteursSupervision.PingMqtt(flux, vie.Token);
                    }
                }, vie.Token);
                try
                {
                    while (!ct.IsCancellationRequested)
                    {
                        var (sujet, contenu) = await LecteursSupervision.Message(flux, ct);
                        using var scope = scopes.CreateScope();
                        await scope.ServiceProvider.GetRequiredService<SupervisionService>().RecevoirMqtt(c.Id, sujet, contenu);
                    }
                }
                finally { vie.Cancel(); }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                log.LogWarning("Supervision MQTT {Libelle} : {Erreur}", c.Libelle, ex.Message);
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<SupervisionService>().Echec(c.Id, ex is EndOfStreamException ? "connexion MQTT coupée par le serveur" : ex.Message);
                }
                catch (Exception e2) { log.LogError(e2, "Supervision MQTT"); }
            }
            try { await Task.Delay(attente, ct); } catch (OperationCanceledException) { return; }
            if (attente < TimeSpan.FromMinutes(5)) attente *= 2;
        }
    }
}

/// <summary>Réception syslog (UDP) des équipements supervisés, sur le port réglé dans le module GMAO.</summary>
public class SupervisionSyslogJob(IServiceScopeFactory scopes, ILogger<SupervisionSyslogJob> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(20), stop); } catch (OperationCanceledException) { return; }
        while (!stop.IsCancellationRequested)
        {
            int port = 0;
            List<(int Id, string Hote)> connexions = new();
            try
            {
                using var scope = scopes.CreateScope();
                (port, connexions) = await scope.ServiceProvider.GetRequiredService<SupervisionService>().ConfigurationSyslog();
            }
            catch (Exception ex) { log.LogError(ex, "Supervision syslog"); }
            if (port <= 0)
            {
                try { await Task.Delay(TimeSpan.FromMinutes(1), stop); } catch (OperationCanceledException) { return; }
                continue;
            }
            try { await Ecouter(port, connexions, stop); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                log.LogError("Supervision syslog : écoute impossible sur le port UDP {Port} ({Erreur})", port, ex.Message);
                try { await Task.Delay(TimeSpan.FromMinutes(1), stop); } catch (OperationCanceledException) { return; }
            }
        }
    }

    /// <summary>Écoute pendant une minute, puis rend la main pour relire la configuration (port, équipements).</summary>
    async Task Ecouter(int port, List<(int Id, string Hote)> connexions, CancellationToken stop)
    {
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Any, port));
        using var minute = CancellationTokenSource.CreateLinkedTokenSource(stop);
        minute.CancelAfter(TimeSpan.FromMinutes(1));
        var adresses = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, hote) in connexions)
        {
            void Ajouter(string cle) { if (!adresses.TryGetValue(cle, out var l)) adresses[cle] = l = new(); if (!l.Contains(id)) l.Add(id); }
            Ajouter(hote);
            if (!IPAddress.TryParse(hote, out _))
                try { foreach (var a in await Dns.GetHostAddressesAsync(hote, minute.Token)) Ajouter(a.ToString()); } catch (Exception) { }
        }
        while (true)
        {
            UdpReceiveResult r;
            try { r = await udp.ReceiveAsync(minute.Token); }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested) { return; }
            var texte = Encoding.UTF8.GetString(r.Buffer);
            var m = SupervisionCalculs.AnalyserSyslog(texte);
            var emetteur = r.RemoteEndPoint.Address.IsIPv4MappedToIPv6 ? r.RemoteEndPoint.Address.MapToIPv4().ToString() : r.RemoteEndPoint.Address.ToString();
            var ids = adresses.GetValueOrDefault(emetteur) ?? (m.Hote != null ? adresses.GetValueOrDefault(m.Hote) : null);
            if (ids == null) continue;
            try
            {
                using var scope = scopes.CreateScope();
                var s = scope.ServiceProvider.GetRequiredService<SupervisionService>();
                foreach (var id in ids) await s.RecevoirSyslog(id, m);
            }
            catch (Exception ex) { log.LogError(ex, "Supervision syslog : message de {Emetteur}", emetteur); }
        }
    }
}
