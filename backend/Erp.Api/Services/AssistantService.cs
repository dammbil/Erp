using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using static Erp.Core.Services.Traduction;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Erp.Api.Services;

public record EchangeAssistant(string Question, string? Reponse, string? Outil = null, string? Recherche = null);
/// <summary>Question et, pour la conversation, les derniers échanges (4 au plus, tronqués côté serveur).</summary>
/// <remarks>Langue : celle de l'interface (fr, en, ar), utilisée quand la langue de la question ne se reconnaît pas.</remarks>
public record QuestionAssistant(string Question, List<EchangeAssistant>? Historique = null, string? Langue = null);

/// <summary>Réponse : texte, tableau, lien, outil utilisé, source (local, raccourci, cache, ia, aucun) et jetons consommés.</summary>
public record ReponseAssistant(string Reponse, string? Titre, string[] Colonnes, List<object?[]> Lignes, string? Lien, string? Outil, string Source,
    int Jetons, DateOnly? Du, DateOnly? Au, List<string>? Suggestions = null, string? Recherche = null)
{
    /// <summary>Langue de la réponse (fr, en, ar) : textes du serveur traduits, consigne de langue donnée au modèle.</summary>
    public string Langue { get; init; } = "fr";
    /// <summary>Texte rédigé par le modèle d'IA (déjà dans la langue demandée).</summary>
    public bool Redige { get; init; }
    /// <summary>Brouillon d'email ou de SMS préparé (module Communication) : relu et envoyé par l'utilisateur, jamais envoyé par l'assistant.</summary>
    public object? Message { get; init; }
    /// <summary>Fiche préparée à créer (tiers) : données, résumé, doublons possibles et avertissements ; créée par l'utilisateur.</summary>
    public object? Creation { get; init; }
}

/// <summary>
/// Appel au LLM en mode conversation : le modèle répond librement (salutations, aide sur l'ERP, reformulation) et n'appelle un
/// outil de lecture que si la question porte sur les données. Aucune donnée de l'ERP n'est envoyée, seulement la question,
/// les derniers échanges (texte court) et la liste des outils autorisés.
/// </summary>
public class AssistantLlm(HttpClient http)
{
    /// <summary>Outil choisi (et ses arguments), ou réponse libre du modèle (Texte) quand aucun outil n'est nécessaire.</summary>
    public record Choix(string? Outil, DateOnly? Du, DateOnly? Au, string? Recherche, string? Texte, int JetonsEntree, int JetonsSortie);

    static JsonObject Schema() => new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["du"] = new JsonObject { ["type"] = "string", ["description"] = "AAAA-MM-JJ" },
            ["au"] = new JsonObject { ["type"] = "string", ["description"] = "AAAA-MM-JJ" },
            ["recherche"] = new JsonObject { ["type"] = "string", ["description"] = "nom cité (client, article…)" },
        },
    };

    static string Systeme(DateOnly auj, string societe, string langue) =>
        $"Tu es l'assistant de l'ERP de {societe}. Aujourd'hui : {auj:yyyy-MM-dd}. Pour toute question sur les données (ventes, factures, stock, "
        + "trésorerie, RH, paie, production, chantiers…), appelle l'outil adapté au lieu d'inventer des chiffres. Sinon, réponds brièvement "
        + $"(3 phrases au plus), toujours en {NomLangue(langue)} (langue de l'utilisateur), en restant sur l'usage de l'ERP et la gestion de l'entreprise. "
        + "N'écris jamais l'appel d'outil sous forme de texte ou de JSON : utilise le mécanisme d'appel d'outil.";

    static string Url(Parametres p, string defaut) => string.IsNullOrWhiteSpace(p.AssistantUrl) ? defaut : p.AssistantUrl.TrimEnd('/');

    static string Court(string? t, int n) => string.IsNullOrEmpty(t) ? "" : t.Length <= n ? t : t[..n] + "…";

    public async Task<Choix> Router(Parametres p, string cle, string question, IReadOnlyList<IntentionAssistant> outils, DateOnly auj,
        IReadOnlyList<EchangeAssistant> historique, string societe, string langue, CancellationToken ct)
    {
        var anthropic = p.AssistantFournisseur == "Anthropic";
        var echanges = historique.TakeLast(4).ToList();
        JsonArray Messages(bool systemeDansMessages)
        {
            var m = new JsonArray();
            if (systemeDansMessages) m.Add(new JsonObject { ["role"] = "system", ["content"] = Systeme(auj, societe, langue) });
            foreach (var e in echanges)
            {
                m.Add(new JsonObject { ["role"] = "user", ["content"] = Court(e.Question, 300) });
                if (!string.IsNullOrWhiteSpace(e.Reponse)) m.Add(new JsonObject { ["role"] = "assistant", ["content"] = Court(e.Reponse, 300) });
            }
            m.Add(new JsonObject { ["role"] = "user", ["content"] = question });
            return m;
        }
        using var req = new HttpRequestMessage(HttpMethod.Post, anthropic ? Url(p, "https://api.anthropic.com/v1") + "/messages"
            : Url(p, p.AssistantFournisseur == "Ollama" ? "http://localhost:11434/v1" : "https://api.openai.com/v1") + "/chat/completions");
        JsonObject corps;
        if (anthropic)
        {
            req.Headers.Add("x-api-key", cle);
            req.Headers.Add("anthropic-version", "2023-06-01");
            corps = new JsonObject
            {
                ["model"] = p.AssistantModele ?? "claude-haiku-5-5",
                ["max_tokens"] = Math.Clamp(p.AssistantMaxJetons, 50, 2000),
                ["system"] = Systeme(auj, societe, langue),
                ["tool_choice"] = new JsonObject { ["type"] = "auto" },
                ["tools"] = new JsonArray(outils.Select(o => (JsonNode)new JsonObject { ["name"] = o.Outil, ["description"] = o.Description, ["input_schema"] = Schema() }).ToArray()),
                ["messages"] = Messages(false),
            };
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(cle)) req.Headers.Authorization = new("Bearer", cle);
            corps = new JsonObject
            {
                ["model"] = p.AssistantModele ?? (p.AssistantFournisseur == "Ollama" ? "llama3.2" : "gpt-4o-mini"),
                ["max_tokens"] = Math.Clamp(p.AssistantMaxJetons, 50, 2000),
                ["temperature"] = 0.2,
                ["tool_choice"] = "auto",
                ["tools"] = new JsonArray(outils.Select(o => (JsonNode)new JsonObject
                {
                    ["type"] = "function",
                    ["function"] = new JsonObject { ["name"] = o.Outil, ["description"] = o.Description, ["parameters"] = Schema() },
                }).ToArray()),
                ["messages"] = Messages(true),
            };
        }
        req.Content = new StringContent(corps.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
        using var res = await http.SendAsync(req, ct);
        var texte = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
        {
            // Groq et d'autres renvoient 400 « tool_use_failed » quand le modèle répond en texte : on garde ce texte comme réponse
            try
            {
                var err = JsonNode.Parse(texte)?["error"];
                var gen = err?["failed_generation"]?.GetValue<string>();
                if (err?["code"]?.GetValue<string>() == "tool_use_failed" && !string.IsNullOrWhiteSpace(gen) && !gen.TrimStart().StartsWith('<'))
                    return new(null, null, null, null, gen.Trim(), 0, 0);
            }
            catch (JsonException) { }
            throw new ErreurMetier($"Le service d'IA a répondu {(int)res.StatusCode}" + (texte.Length > 0 ? " : " + texte[..Math.Min(200, texte.Length)] : "."));
        }
        var j = JsonNode.Parse(texte)!;
        string? nom; JsonNode? args; string? libre; int entree, sortie;
        if (anthropic)
        {
            var blocs = j["content"]?.AsArray() ?? new JsonArray();
            var bloc = blocs.FirstOrDefault(b => b?["type"]?.GetValue<string>() == "tool_use");
            nom = bloc?["name"]?.GetValue<string>(); args = bloc?["input"];
            libre = string.Join("\n", blocs.Where(b => b?["type"]?.GetValue<string>() == "text").Select(b => b!["text"]?.GetValue<string>()));
            entree = j["usage"]?["input_tokens"]?.GetValue<int>() ?? 0; sortie = j["usage"]?["output_tokens"]?.GetValue<int>() ?? 0;
        }
        else
        {
            var msg = j["choices"]?[0]?["message"];
            var f = msg?["tool_calls"]?[0]?["function"];
            nom = f?["name"]?.GetValue<string>();
            var a = f?["arguments"];
            args = a is JsonValue v && v.TryGetValue<string>(out var s) ? JsonNode.Parse(string.IsNullOrWhiteSpace(s) ? "{}" : s) : a;
            libre = msg?["content"] is JsonValue c && c.TryGetValue<string>(out var t) ? t : null;
            entree = j["usage"]?["prompt_tokens"]?.GetValue<int>() ?? 0; sortie = j["usage"]?["completion_tokens"]?.GetValue<int>() ?? 0;
        }
        // Certains modèles (Llama via Groq, Ollama…) écrivent l'appel d'outil en texte : on le reconnaît et on l'exécute
        if (nom == null && OutilEnTexte(libre, outils) is { } enTexte) { nom = enTexte.Nom; args = enTexte.Args; libre = null; }
        string? A(string k) => args?[k] is JsonValue x && x.TryGetValue<string>(out var y) ? y : null;
        DateOnly? D(string k) => DateOnly.TryParse(A(k), out var d) ? d : null;
        var rech = A("recherche");
        return new(nom, D("du"), D("au"), string.IsNullOrWhiteSpace(rech) ? null : rech.Trim(), string.IsNullOrWhiteSpace(libre) ? null : libre.Trim(), entree, sortie);
    }

    /// <summary>
    /// Appel d'outil écrit en texte par le modèle : {"name": "outil", "arguments": {…}} (ou "parameters"), éventuellement entouré de texte
    /// ou d'un bloc de code, ou &lt;function=outil&gt;{…}&lt;/function&gt;. Seuls les outils proposés sont retenus.
    /// </summary>
    public static (string Nom, JsonNode? Args)? OutilEnTexte(string? texte, IReadOnlyList<IntentionAssistant> outils)
    {
        if (string.IsNullOrWhiteSpace(texte)) return null;
        var fn = System.Text.RegularExpressions.Regex.Match(texte, @"<function=([a-z_]+)>\s*(\{.*?\})?\s*</function>", System.Text.RegularExpressions.RegexOptions.Singleline);
        if (fn.Success && outils.Any(o => o.Outil == fn.Groups[1].Value))
            return (fn.Groups[1].Value, fn.Groups[2].Success ? Lire(fn.Groups[2].Value) : null);
        var debut = texte.IndexOf('{');
        var fin = texte.LastIndexOf('}');
        if (debut < 0 || fin <= debut) return null;
        var j = Lire(texte[debut..(fin + 1)]);
        var nom = j?["name"] is JsonValue v && v.TryGetValue<string>(out var n) ? n : j?["function"]?["name"]?.GetValue<string>();
        if (nom == null || !outils.Any(o => o.Outil == nom)) return null;
        var args = j?["arguments"] ?? j?["parameters"] ?? j?["function"]?["arguments"];
        if (args is JsonValue s && s.TryGetValue<string>(out var brut)) args = Lire(brut);
        return (nom, args);
        static JsonNode? Lire(string s) { try { return JsonNode.Parse(s); } catch (JsonException) { return null; } }
    }

    /// <summary>Appel simple (consigne système + demande) : texte rendu par le modèle et jetons consommés.</summary>
    public async Task<(string Texte, int Entree, int Sortie)> Completer(Parametres p, string cle, string systeme, string demande, int maxJetons, CancellationToken ct)
    {
        var anthropic = p.AssistantFournisseur == "Anthropic";
        using var req = new HttpRequestMessage(HttpMethod.Post, anthropic ? Url(p, "https://api.anthropic.com/v1") + "/messages"
            : Url(p, p.AssistantFournisseur == "Ollama" ? "http://localhost:11434/v1" : "https://api.openai.com/v1") + "/chat/completions");
        JsonObject corps;
        if (anthropic)
        {
            req.Headers.Add("x-api-key", cle); req.Headers.Add("anthropic-version", "2023-06-01");
            corps = new JsonObject
            {
                ["model"] = p.AssistantModele ?? "claude-haiku-5-5", ["max_tokens"] = Math.Clamp(maxJetons, 50, 2000), ["system"] = systeme,
                ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = demande }),
            };
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(cle)) req.Headers.Authorization = new("Bearer", cle);
            corps = new JsonObject
            {
                ["model"] = p.AssistantModele ?? (p.AssistantFournisseur == "Ollama" ? "llama3.2" : "gpt-4o-mini"), ["max_tokens"] = Math.Clamp(maxJetons, 50, 2000), ["temperature"] = 0.3,
                ["messages"] = new JsonArray(new JsonObject { ["role"] = "system", ["content"] = systeme }, new JsonObject { ["role"] = "user", ["content"] = demande }),
            };
        }
        req.Content = new StringContent(corps.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
        using var res = await http.SendAsync(req, ct);
        var brut = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode) throw new ErreurMetier($"Le service d'IA a répondu {(int)res.StatusCode}" + (brut.Length > 0 ? " : " + brut[..Math.Min(200, brut.Length)] : "."));
        var j = JsonNode.Parse(brut)!;
        var texte = anthropic ? j["content"]?[0]?["text"]?.GetValue<string>() : j["choices"]?[0]?["message"]?["content"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(texte)) throw new ErreurMetier("Le service d'IA n'a rien rédigé.");
        return (texte.Trim(), j["usage"]?[anthropic ? "input_tokens" : "prompt_tokens"]?.GetValue<int>() ?? 0,
            j["usage"]?[anthropic ? "output_tokens" : "completion_tokens"]?.GetValue<int>() ?? 0);
    }

    /// <summary>Rédaction facultative (deuxième appel) à partir du seul résumé et de 8 lignes au plus.</summary>
    public async Task<(string Texte, int Entree, int Sortie)> Rediger(Parametres p, string cle, string question, ResultatOutil r, string langue, CancellationToken ct)
    {
        var donnees = r.Reponse + "\n" + string.Join(" | ", r.Colonnes) + "\n" + string.Join("\n", r.Lignes.Take(8).Select(l => string.Join(" | ", l.Select(x => x?.ToString()))));
        var consigne = $"Réponds en 2 phrases au plus, en {NomLangue(langue)}, uniquement avec ces données :\n" + donnees;
        var anthropic = p.AssistantFournisseur == "Anthropic";
        using var req = new HttpRequestMessage(HttpMethod.Post, anthropic ? Url(p, "https://api.anthropic.com/v1") + "/messages"
            : Url(p, p.AssistantFournisseur == "Ollama" ? "http://localhost:11434/v1" : "https://api.openai.com/v1") + "/chat/completions");
        JsonObject corps;
        if (anthropic)
        {
            req.Headers.Add("x-api-key", cle); req.Headers.Add("anthropic-version", "2023-06-01");
            corps = new JsonObject
            {
                ["model"] = p.AssistantModele ?? "claude-haiku-5-5", ["max_tokens"] = Math.Clamp(p.AssistantMaxJetons, 50, 2000), ["system"] = consigne,
                ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = question }),
            };
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(cle)) req.Headers.Authorization = new("Bearer", cle);
            corps = new JsonObject
            {
                ["model"] = p.AssistantModele ?? (p.AssistantFournisseur == "Ollama" ? "llama3.2" : "gpt-4o-mini"), ["max_tokens"] = Math.Clamp(p.AssistantMaxJetons, 50, 2000), ["temperature"] = 0,
                ["messages"] = new JsonArray(new JsonObject { ["role"] = "system", ["content"] = consigne }, new JsonObject { ["role"] = "user", ["content"] = question }),
            };
        }
        req.Content = new StringContent(corps.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
        using var res = await http.SendAsync(req, ct);
        var j = JsonNode.Parse(await res.Content.ReadAsStringAsync(ct));
        if (!res.IsSuccessStatusCode || j == null) return (r.Reponse, 0, 0);
        var texte = anthropic ? j["content"]?[0]?["text"]?.GetValue<string>() : j["choices"]?[0]?["message"]?["content"]?.GetValue<string>();
        return (string.IsNullOrWhiteSpace(texte) ? r.Reponse : texte.Trim(),
            j["usage"]?[anthropic ? "input_tokens" : "prompt_tokens"]?.GetValue<int>() ?? 0, j["usage"]?[anthropic ? "output_tokens" : "completion_tokens"]?.GetValue<int>() ?? 0);
    }
}

/// <summary>
/// Assistant IA économe en jetons : (1) cache de la même question, (2) routage local par mots-clés et périodes, (3) raccourcis appris,
/// (4) LLM en dernier recours, un seul appel de routage plafonné, avec quota par utilisateur et budget mensuel. Les outils sont des
/// requêtes de lecture seule filtrées par les droits du profil et les dépôts ; seuls la question et la liste des outils autorisés sont
/// envoyés au fournisseur d'IA (aucune donnée de l'ERP, sauf si la rédaction par l'IA est activée : résumé de 8 lignes au plus).
/// </summary>
public class AssistantService(ErpDbContext db, Droits droits, AccesDepots acces, AssistantOutils outils, AssistantLlm llm, Secrets secrets,
    IMemoryCache cache, ILogger<AssistantService> log, IServiceProvider services)
{
    async Task<Parametres> Actif()
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.AssistantActive) throw new ErreurMetier("L'assistant IA est désactivé (Administration › Modules).");
        await droits.Exiger(Modules.Assistant, ActionDroit.Lire);
        return p;
    }

    /// <summary>Capacités accessibles : module actif (paramètres) et droit de lecture du profil.</summary>
    public async Task<List<IntentionAssistant>> Autorisees(Parametres p)
    {
        var res = new List<IntentionAssistant>();
        foreach (var i in AssistantRouteur.Catalogue)
        {
            var m = Modules.Tous.FirstOrDefault(x => x.Code == i.Module);
            if (m == null) continue;   // intentions de conversation (module vide) : traitées à part
            if (m.Activation != null && typeof(Parametres).GetProperty(m.Activation)?.GetValue(p) is false) continue;
            if (i.Module == Modules.RhPaie && !p.RhActive) continue;
            if (await droits.Peut(i.Module, ActionDroit.Lire)) res.Add(i);
        }
        return res;
    }

    public async Task<object> Capacites(string? langue = null)
    {
        var p = await Actif();
        Traduction.Langue = langue ?? "fr";
        var a = await Autorisees(p);
        var login = acces.Login ?? "";
        var depuis = DateTime.UtcNow.Date;
        var appels = await db.JournalAssistant.CountAsync(j => j.Utilisateur == login && j.Source == "ia" && j.Date >= depuis);
        return new
        {
            Capacites = a.Select(i => new { i.Outil, Description = T(i.Description), Exemple = T(i.Exemple) }),
            Ia = p.AssistantFournisseur != "Aucun" && p.AssistantQuotaJour > 0,
            QuotaJour = p.AssistantQuotaJour, AppelsAujourdhui = appels,
        };
    }

    async Task Journaliser(string question, string? outil, string source, int entree, int sortie, Stopwatch sw, string? erreur = null)
    {
        db.JournalAssistant.Add(new JournalAssistant
        {
            Utilisateur = acces.Login ?? "", Question = question.Length > 500 ? question[..500] : question, Outil = outil, Source = source,
            JetonsEntree = entree, JetonsSortie = sortie, DureeMs = (int)sw.ElapsedMilliseconds, Erreur = erreur?.Length > 1000 ? erreur[..1000] : erreur,
        });
        await db.SaveChangesAsync();
    }

    List<IntentionAssistant>? autoriseesCourantes;

    async Task<ReponseAssistant> Executer(string outil, DateOnly du, DateOnly au, string? recherche, string source, int jetons)
    {
        var r = await outils.Executer(outil, new ArgsOutil(du, au, recherche));
        return new(r.Reponse, r.Titre, r.Colonnes, r.Lignes, r.Lien, outil, source, jetons, du.Year <= 2000 ? null : du, au, Suites(outil), recherche);
    }

    /// <summary>Questions de suite proposées sous la réponse (outils voisins autorisés), pour prolonger la discussion sans retaper.</summary>
    List<string>? Suites(string outil)
    {
        if (autoriseesCourantes == null || !AssistantRouteur.Suites.TryGetValue(outil, out var voisins)) return null;
        var l = voisins.Select(v => autoriseesCourantes.FirstOrDefault(i => i.Outil == v)?.Exemple).Where(x => x != null && !x.Contains('…')).Select(x => T(x!)).Take(3).ToList();
        return l.Count == 0 ? null : l;
    }

    static string Salut()
    {
        var h = DateTime.Now.Hour;
        return h < 5 || h >= 18 ? T("Bonsoir") : T("Bonjour");
    }

    public async Task<ReponseAssistant> Demander(string question, IReadOnlyList<EchangeAssistant>? historique = null, CancellationToken ct = default, string? langue = null)
    {
        var sw = Stopwatch.StartNew();
        var p = await Actif();
        question = (question ?? "").Trim();
        langue = Traduction.Langues.Contains(langue ?? "") ? langue! : Detecter(question, null);
        Traduction.Langue = langue;   // textes du serveur dans la langue de la réponse
        if (question.Length is < 2 or > 500) throw new ErreurMetier("Posez une question de 2 à 500 caractères.");
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var autorisees = await Autorisees(p);
        autoriseesCourantes = autorisees;
        var noms = autorisees.Select(i => i.Outil).ToHashSet();
        var conversation = AssistantRouteur.Catalogue.Where(i => i.Module == "").ToList();
        var analyse = AssistantRouteur.Analyser(question, auj, autorisees.Concat(conversation));
        var login = acces.Login ?? "";

        // 0. Création d'un client, fournisseur ou prospect décrit dans la question : fiche préparée, créée sur confirmation
        var demandeTiers = CreationTiers.Analyser(question);
        var confirmation = demandeTiers == null && CreationTiers.EstConfirmation(question) && historique?.LastOrDefault() is { Outil: "creation_tiers" } prec
            ? CreationTiers.Analyser(prec.Question) : null;
        if ((demandeTiers ?? confirmation) is { } dt)
        {
            if (!await droits.Peut(Modules.Tiers, ActionDroit.Creer))
                return new ReponseAssistant(T("Vous n'avez pas le droit de créer des tiers (module Tiers, création)."), null, [], [], null, "creation_tiers", "local", 0, null, null);
            var crea = services.GetRequiredService<AssistantCreation>();
            var (tier, avert, doublons) = await crea.Preparer(dt);
            var quoi = tier.EstFournisseur && !tier.EstClient ? T("fournisseur") : tier.EstProspect ? T("prospect") : T("client");
            if (confirmation != null && avert.Count == 0 && doublons.Count == 0 && tier.RaisonSociale.Length > 0)
            {
                try
                {
                    var cree = await crea.Creer(tier);
                    await Journaliser(question, "creation_tiers", "local", 0, 0, sw);
                    return new ReponseAssistant(F($"Le {quoi} {cree.RaisonSociale} est créé (code {cree.Code})."), null, [], [], $"/tiers/{cree.Id}", "creation_tiers", "local", 0, null, null);
                }
                catch (ErreurMetier e) { avert.Add(e.Message); }
            }
            await Journaliser(question, "creation_tiers", "local", 0, 0, sw);
            var texteCrea = tier.RaisonSociale.Length == 0 ? avert[0]
                : doublons.Count > 0 ? F($"Attention : un tiers existe déjà avec ce matricule fiscal ou ce nom. Vérifiez avant de créer le {quoi} {tier.RaisonSociale}.")
                : F($"Voici la fiche du {quoi} {tier.RaisonSociale}. Vérifiez-la puis cliquez sur « Créer » (ou répondez « créer »).");
            return new ReponseAssistant(texteCrea, null, [], [], null, "creation_tiers", "local", 0, null, null)
            {
                Creation = tier.RaisonSociale.Length == 0 ? null : new
                {
                    Type = "tiers", Donnees = tier, Resume = await crea.Resume(tier), Doublons = doublons, Avertissements = avert,
                },
            };
        }

        // 0. Demande d'écriture d'un email ou d'un SMS (module Communication) : brouillon à relire, jamais envoyé sans l'utilisateur
        if (p.CommunicationActive && Messagerie.Demande(question) is { } demande && await droits.Peut(Modules.Communication, ActionDroit.Creer))
        {
            var com = services.GetRequiredService<CommunicationService>();
            var (texteMsg, brouillon) = await com.PreparerPourAssistant(question, demande, langue);
            await Journaliser(question, "communication", "local", 0, 0, sw);
            return new ReponseAssistant(texteMsg, null, [], [], brouillon == null ? null : "/communication", "communication", "local", 0, null, null) { Message = brouillon };
        }

        // 1. Cache : même utilisateur, même question normalisée, même jour
        var cleCache = $"assistant|{login}|{langue}|{auj:yyyyMMdd}|{analyse.Normalisee}";
        if (p.AssistantCacheMinutes > 0 && cache.TryGetValue(cleCache, out ReponseAssistant? enCache) && enCache != null)
        {
            await Journaliser(question, enCache.Outil, "cache", 0, 0, sw);
            return enCache with { Source = "cache", Jetons = 0 };
        }
        ReponseAssistant Memoriser(ReponseAssistant r)
        {
            if (p.AssistantCacheMinutes > 0) cache.Set(cleCache, r, TimeSpan.FromMinutes(p.AssistantCacheMinutes));
            return r;
        }

        // 2a. Conversation simple (bonjour, merci, aide…) : réponse locale ; la salutation présente les points d'attention du jour
        if (AssistantRouteur.Conversation(analyse.Outil))
        {
            var exemples = autorisees.Where(i => !i.Exemple.Contains('…')).OrderBy(_ => Random.Shared.Next()).Take(6).Select(i => T(i.Exemple)).ToList();
            var prenom = await db.Utilisateurs.AsNoTracking().Where(u => u.Login == login).Select(u => u.NomComplet).FirstOrDefaultAsync();
            prenom = string.IsNullOrWhiteSpace(prenom) ? "" : " " + prenom.Split(' ')[0];
            var culture = System.Globalization.CultureInfo.GetCultureInfo(langue switch { "en" => "en-GB", "ar" => "ar-TN", _ => "fr-FR" });
            ReponseAssistant Local(string texte, List<string>? sugg = null) => new(texte, null, [], [], null, analyse.Outil, "local", 0, null, null, sugg);
            ReponseAssistant rep;
            switch (analyse.Outil)
            {
                case "salutation" when noms.Contains("alertes"):
                {
                    var al = await outils.Executer("alertes", new ArgsOutil(auj, auj, null));
                    rep = new($"{Salut()}{prenom} ! " + (al.Lignes.Count == 0 ? T("Bonne nouvelle : ") + al.Reponse.TrimStart('✅', ' ') : F($"Voici vos {al.Lignes.Count} point(s) d'attention du jour. Posez-moi une question pour le détail :")),
                        al.Lignes.Count == 0 ? null : al.Titre, al.Colonnes, al.Lignes, al.Lien, "alertes", "local", 0, null, null, exemples.Take(4).ToList());
                    break;
                }
                case "salutation":
                    rep = Local(F($"{Salut()}{prenom} ! Je réponds à vos questions sur les données de l'ERP. Par exemple :"), exemples);
                    break;
                case "merci":
                    rep = Local(T("Avec plaisir ! Autre chose ? Je peux aussi vous donner :"), exemples.Take(3).ToList());
                    break;
                case "ca_va":
                    rep = Local(F($"Très bien, merci{prenom} ! Prêt à analyser vos chiffres. Une idée :"), exemples.Take(3).ToList());
                    break;
                case "qui_es_tu":
                    rep = Local(F($"Je suis l'assistant de votre ERP. Je lis vos données en temps réel ({autorisees.Count} types de questions selon vos droits) : ventes, ")
                        + T("trésorerie, caisse, comptes courants, stock, achats, RH, maintenance… Je réponds le plus souvent sans IA, instantanément. Essayez :"), exemples);
                    break;
                case "au_revoir":
                    rep = Local(F($"À bientôt{prenom} ! Votre historique est conservé : vous reprendrez la discussion où vous l'avez laissée."));
                    break;
                case "date_heure":
                    var maintenant = DateTime.Now;
                    rep = Local(F($"Nous sommes le {maintenant.ToString("dddd d MMMM yyyy", culture)}, il est {maintenant:HH:mm}. Semaine {System.Globalization.ISOWeek.GetWeekOfYear(maintenant)}, ")
                        + F($"jour {maintenant.DayOfYear} de l'année."), exemples.Take(3).ToList());
                    break;
                default:
                    rep = Local(F($"Je peux répondre à {autorisees.Count} types de questions sur vos modules : ") + string.Join(", ", autorisees.Select(i => T(i.Description).Split(':')[0].Trim().ToLowerInvariant()).Take(16))
                        + T(". Précisez une période (aujourd'hui, ce mois, mars 2026, T2…) ou un nom (client, article, banque, caisse). Vous pouvez enchaîner : « et le mois dernier ? », « et pour le client X ». Exemples :"), exemples);
                    break;
            }
            await Journaliser(question, analyse.Outil, "local", 0, 0, sw);
            return rep;
        }

        // 2b. Question de suite (« et le mois dernier ? ») : même outil que l'échange précédent, nouvelle période ou entité
        var precedent = historique?.LastOrDefault(h => h.Outil != null && !AssistantRouteur.Conversation(h.Outil));
        if (AssistantRouteur.Suite(analyse) && precedent?.Outil is { } outilPrec && noms.Contains(outilPrec))
        {
            var def = autorisees.First(i => i.Outil == outilPrec);
            var (du, au, _) = AssistantRouteur.Periode(analyse.Normalisee, auj, def.PeriodeDefaut);
            var r = await Executer(outilPrec, du, au, analyse.Recherche ?? precedent.Recherche, "local", 0);
            await Journaliser(question, outilPrec, "local", 0, 0, sw);
            return r;
        }

        // 2c. Routage local
        if (analyse.Outil != null && analyse.Confiant)
        {
            var r = await Executer(analyse.Outil, analyse.Du, analyse.Au, analyse.Recherche, "local", 0);
            await Journaliser(question, analyse.Outil, "local", 0, 0, sw);
            return Memoriser(r);
        }

        // 3. Raccourci appris d'une question déjà routée par l'IA
        if (p.AssistantApprentissage && analyse.Cle.Length > 0)
        {
            var rc = await db.RaccourcisAssistant.FirstOrDefaultAsync(x => x.Cle == analyse.Cle, ct);
            if (rc != null && noms.Contains(rc.Outil))
            {
                var def = autorisees.First(i => i.Outil == rc.Outil);
                var (du, au, _) = AssistantRouteur.Periode(analyse.Normalisee, auj, def.PeriodeDefaut);
                rc.Utilisations++; rc.DerniereUtilisation = DateTime.UtcNow;
                var r = await Executer(rc.Outil, du, au, analyse.Recherche ?? rc.Recherche, "raccourci", 0);
                await Journaliser(question, rc.Outil, "raccourci", 0, 0, sw);
                return Memoriser(r);
            }
        }

        // 4. LLM en dernier recours (quota, budget, clé)
        var suggestions = autorisees.Take(6).Select(i => T(i.Exemple)).ToList();
        string Refus(string pourquoi) => (analyse.Outil != null ? T("Je ne suis pas certain de la question. ") : T("Je n'ai pas reconnu la question. ")) + pourquoi;
        if (p.AssistantFournisseur == "Aucun" || p.AssistantQuotaJour <= 0)
        {
            if (analyse.Outil != null)
            {
                // Sans IA, on tente la meilleure piste locale plutôt que de ne rien répondre
                var r = await Executer(analyse.Outil, analyse.Du, analyse.Au, analyse.Recherche, "local", 0);
                await Journaliser(question, analyse.Outil, "local", 0, 0, sw);
                return Memoriser(r);
            }
            await Journaliser(question, null, "aucun", 0, 0, sw);
            return new(Refus(T("Essayez par exemple :")), null, [], [], null, null, "aucun", 0, null, null, suggestions);
        }
        var depuis = DateTime.UtcNow.Date;
        if (await db.JournalAssistant.CountAsync(j => j.Utilisateur == login && j.Source == "ia" && j.Date >= depuis, ct) >= p.AssistantQuotaJour)
        {
            await Journaliser(question, null, "aucun", 0, 0, sw, "quota");
            return new(Refus(F($"Votre quota de {p.AssistantQuotaJour} question(s) à l'IA est atteint pour aujourd'hui. Reformulez avec un mot-clé, par exemple :")),
                null, [], [], null, null, "aucun", 0, null, null, suggestions);
        }
        if (p.AssistantBudgetJetonsMois > 0)
        {
            var mois = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var conso = await db.JournalAssistant.Where(j => j.Date >= mois).SumAsync(j => (int?)(j.JetonsEntree + j.JetonsSortie), ct) ?? 0;
            if (conso >= p.AssistantBudgetJetonsMois)
            {
                await Journaliser(question, null, "aucun", 0, 0, sw, "budget");
                return new(Refus(T("Le budget mensuel de l'IA est épuisé. Essayez par exemple :")), null, [], [], null, null, "aucun", 0, null, null, suggestions);
            }
        }
        var cle = secrets.Dechiffrer(p.AssistantCle) ?? "";
        if (p.AssistantFournisseur != "Ollama" && cle.Length == 0) throw new ErreurMetier("Clé d'API de l'assistant manquante (Administration › Modules › Assistant IA).");
        AssistantLlm.Choix choix;
        var societe = await db.Societes.AsNoTracking().Select(x => x.RaisonSociale).FirstOrDefaultAsync(ct) ?? "la société";
        try { choix = await llm.Router(p, cle, question, AssistantRouteur.OutilsPourIa(question, autorisees), auj, historique ?? [], societe, langue, ct); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or ErreurMetier)
        {
            log.LogWarning(e, "Assistant : appel IA impossible");
            await Journaliser(question, null, "erreur", 0, 0, sw, e.Message);
            var motif = e is ErreurMetier ? T("Le service d'IA a refusé la demande (vérifiez le modèle et la clé dans les réglages).")
                : T("Le service d'IA est injoignable.");
            return new(Refus(motif + T(" Essayez par exemple :")), null, [], [], null, null, "aucun", 0, null, null, suggestions);
        }
        var jetons = choix.JetonsEntree + choix.JetonsSortie;
        if (choix.Outil == null || !noms.Contains(choix.Outil))
        {
            // Conversation : réponse libre du modèle (non mise en cache, elle dépend des échanges précédents)
            await Journaliser(question, null, "ia", choix.JetonsEntree, choix.JetonsSortie, sw);
            return new(choix.Texte ?? T("Je n'ai pas compris la demande. Exemples de questions :"), null, [], [], null, null, "ia", jetons, null, null,
                choix.Texte == null ? suggestions : null) { Redige = choix.Texte != null };
        }
        var defo = autorisees.First(i => i.Outil == choix.Outil);
        var periode = AssistantRouteur.Periode(analyse.Normalisee, auj, defo.PeriodeDefaut);
        var duF = periode.Explicite ? periode.Du : choix.Du ?? periode.Du;
        var auF = periode.Explicite ? periode.Au : choix.Au ?? periode.Au;
        if (auF < duF) (duF, auF) = (auF, duF);
        var resultat = await outils.Executer(choix.Outil, new ArgsOutil(duF, auF, choix.Recherche ?? analyse.Recherche));
        var texte = resultat.Reponse; int e2 = 0, s2 = 0;
        if (p.AssistantSynthese) (texte, e2, s2) = await llm.Rediger(p, cle, question, resultat, langue, ct);
        if (p.AssistantApprentissage && analyse.Cle.Length is > 0 and <= 300 && !await db.RaccourcisAssistant.AnyAsync(x => x.Cle == analyse.Cle, ct))
            db.RaccourcisAssistant.Add(new RaccourciAssistant { Cle = analyse.Cle, Outil = choix.Outil, Recherche = choix.Recherche?.Length > 120 ? null : choix.Recherche });
        await Journaliser(question, choix.Outil, "ia", choix.JetonsEntree + e2, choix.JetonsSortie + s2, sw);
        return Memoriser(new ReponseAssistant(texte, resultat.Titre, resultat.Colonnes, resultat.Lignes, resultat.Lien, choix.Outil, "ia", jetons + e2 + s2,
            duF.Year <= 2000 ? null : duF, auF, null, choix.Recherche ?? analyse.Recherche) { Redige = texte != resultat.Reponse });
    }

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Conversation conservée : le contexte (4 derniers échanges) est relu en base, la question et sa réponse y sont enregistrées.
    /// L'historique reste disponible sur tous les appareils jusqu'à ce que l'utilisateur l'efface.
    /// </summary>
    public async Task<object> Converser(string question, string? langueInterface, CancellationToken ct)
    {
        await Actif();
        var login = acces.Login ?? "";
        var derniers = await db.MessagesAssistant.AsNoTracking().Where(m => m.Utilisateur == login).OrderByDescending(m => m.Id).Take(4).ToListAsync(ct);
        var contexte = derniers.OrderBy(m => m.Id).Select(m => new EchangeAssistant(m.Question, Texte(m.Reponse), m.Outil, m.Recherche)).ToList();
        var langue = Detecter(question ?? "", langueInterface);
        var r = await Demander(question ?? "", contexte, ct, langue) with { Langue = langue };
        var msg = new MessageAssistant
        {
            Utilisateur = login, Question = question.Trim().Length > 500 ? question.Trim()[..500] : question.Trim(), Reponse = JsonSerializer.Serialize(r, Json),
            Outil = r.Outil, Recherche = r.Recherche?.Length > 120 ? null : r.Recherche,
        };
        db.MessagesAssistant.Add(msg);
        await db.SaveChangesAsync(ct);
        return new { msg.Id, msg.Date, msg.Question, Reponse = r };
    }

    static string? Texte(string json)
    {
        try { return JsonNode.Parse(json)?["reponse"]?.GetValue<string>(); } catch (JsonException) { return null; }
    }

    /// <summary>Historique de l'utilisateur (200 derniers échanges), du plus ancien au plus récent.</summary>
    public async Task<object> Historique()
    {
        await Actif();
        var login = acces.Login ?? "";
        var l = await db.MessagesAssistant.AsNoTracking().Where(m => m.Utilisateur == login).OrderByDescending(m => m.Id).Take(200).ToListAsync();
        return l.OrderBy(m => m.Id).Select(m => new { m.Id, m.Date, m.Question, Reponse = JsonNode.Parse(m.Reponse) });
    }

    /// <summary>Efface la conversation de l'utilisateur (à sa demande seulement).</summary>
    public async Task<object> Effacer()
    {
        await Actif();
        var login = acces.Login ?? "";
        var n = await db.MessagesAssistant.Where(m => m.Utilisateur == login).ExecuteDeleteAsync();
        return new { Supprimes = n };
    }

    /// <summary>Statistiques du mois pour l'administrateur : questions, part résolue sans IA, jetons.</summary>
    public async Task<object> Statistiques()
    {
        await droits.Exiger(Modules.Parametrage, ActionDroit.Lire);
        var mois = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var l = await db.JournalAssistant.AsNoTracking().Where(j => j.Date >= mois).GroupBy(j => j.Source)
            .Select(g => new { Source = g.Key, Nb = g.Count(), Jetons = g.Sum(j => j.JetonsEntree + j.JetonsSortie) }).ToListAsync();
        var total = l.Sum(x => x.Nb);
        return new
        {
            Questions = total, Jetons = l.Sum(x => x.Jetons),
            SansIa = total == 0 ? 0 : Math.Round(100m * l.Where(x => x.Source != "ia").Sum(x => x.Nb) / total, 1),
            ParSource = l, Raccourcis = await db.RaccourcisAssistant.CountAsync(),
        };
    }
}
