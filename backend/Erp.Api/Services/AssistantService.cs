using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Erp.Api.Services;

public record QuestionAssistant(string Question);

/// <summary>Réponse : texte, tableau, lien, outil utilisé, source (local, raccourci, cache, ia, aucun) et jetons consommés.</summary>
public record ReponseAssistant(string Reponse, string? Titre, string[] Colonnes, List<object?[]> Lignes, string? Lien, string? Outil, string Source,
    int Jetons, DateOnly? Du, DateOnly? Au, List<string>? Suggestions = null);

/// <summary>Appel minimal à un LLM : choix d'un outil (et rédaction facultative), sans historique ni données brutes.</summary>
public class AssistantLlm(HttpClient http)
{
    public record Choix(string? Outil, DateOnly? Du, DateOnly? Au, string? Recherche, int JetonsEntree, int JetonsSortie);

    static JsonObject Schema() => new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["du"] = new JsonObject { ["type"] = "string", ["description"] = "début AAAA-MM-JJ" },
            ["au"] = new JsonObject { ["type"] = "string", ["description"] = "fin AAAA-MM-JJ" },
            ["recherche"] = new JsonObject { ["type"] = "string", ["description"] = "nom du client, article, chantier… si cité" },
        },
    };

    static string Systeme(DateOnly auj) =>
        $"Assistant d'un ERP. Aujourd'hui : {auj:yyyy-MM-dd}. Choisis l'unique outil qui répond à la question et ses arguments. Si aucun ne convient, appelle « aucun ».";

    static string Url(Parametres p, string defaut) => string.IsNullOrWhiteSpace(p.AssistantUrl) ? defaut : p.AssistantUrl.TrimEnd('/');

    /// <summary>Un seul appel, sortie plafonnée : le modèle ne fait que choisir l'outil (≈ 30 jetons générés).</summary>
    public async Task<Choix> Router(Parametres p, string cle, string question, IReadOnlyList<IntentionAssistant> outils, DateOnly auj, CancellationToken ct)
    {
        var liste = outils.Select(o => (o.Outil, o.Description)).Append(("aucun", "La question ne porte pas sur les données de l'ERP")).ToList();
        var anthropic = p.AssistantFournisseur == "Anthropic";
        JsonObject corps;
        using var req = new HttpRequestMessage(HttpMethod.Post, anthropic ? Url(p, "https://api.anthropic.com/v1") + "/messages"
            : Url(p, p.AssistantFournisseur == "Ollama" ? "http://localhost:11434/v1" : "https://api.openai.com/v1") + "/chat/completions");
        if (anthropic)
        {
            req.Headers.Add("x-api-key", cle);
            req.Headers.Add("anthropic-version", "2023-06-01");
            corps = new JsonObject
            {
                ["model"] = p.AssistantModele ?? "claude-haiku-5-5",
                ["max_tokens"] = Math.Clamp(p.AssistantMaxJetons, 50, 2000),
                ["system"] = Systeme(auj),
                ["tool_choice"] = new JsonObject { ["type"] = "any" },
                ["tools"] = new JsonArray(liste.Select(o => (JsonNode)new JsonObject { ["name"] = o.Item1, ["description"] = o.Item2, ["input_schema"] = Schema() }).ToArray()),
                ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = question }),
            };
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(cle)) req.Headers.Authorization = new("Bearer", cle);
            corps = new JsonObject
            {
                ["model"] = p.AssistantModele ?? (p.AssistantFournisseur == "Ollama" ? "llama3.2" : "gpt-4o-mini"),
                ["max_tokens"] = Math.Clamp(p.AssistantMaxJetons, 50, 2000),
                ["temperature"] = 0,
                ["tool_choice"] = p.AssistantFournisseur == "Ollama" ? "auto" : "required",
                ["tools"] = new JsonArray(liste.Select(o => (JsonNode)new JsonObject
                {
                    ["type"] = "function",
                    ["function"] = new JsonObject { ["name"] = o.Item1, ["description"] = o.Item2, ["parameters"] = Schema() },
                }).ToArray()),
                ["messages"] = new JsonArray(new JsonObject { ["role"] = "system", ["content"] = Systeme(auj) }, new JsonObject { ["role"] = "user", ["content"] = question }),
            };
        }
        req.Content = new StringContent(corps.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
        using var res = await http.SendAsync(req, ct);
        var texte = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode) throw new ErreurMetier($"Le service d'IA a répondu {(int)res.StatusCode}" + (texte.Length > 0 ? " : " + texte[..Math.Min(200, texte.Length)] : "."));
        var j = JsonNode.Parse(texte)!;
        string? nom; JsonNode? args; int entree, sortie;
        if (anthropic)
        {
            var bloc = j["content"]?.AsArray().FirstOrDefault(b => b?["type"]?.GetValue<string>() == "tool_use");
            nom = bloc?["name"]?.GetValue<string>(); args = bloc?["input"];
            entree = j["usage"]?["input_tokens"]?.GetValue<int>() ?? 0; sortie = j["usage"]?["output_tokens"]?.GetValue<int>() ?? 0;
        }
        else
        {
            var f = j["choices"]?[0]?["message"]?["tool_calls"]?[0]?["function"];
            nom = f?["name"]?.GetValue<string>();
            var a = f?["arguments"];
            args = a is JsonValue v && v.TryGetValue<string>(out var s) ? JsonNode.Parse(string.IsNullOrWhiteSpace(s) ? "{}" : s) : a;
            entree = j["usage"]?["prompt_tokens"]?.GetValue<int>() ?? 0; sortie = j["usage"]?["completion_tokens"]?.GetValue<int>() ?? 0;
        }
        DateOnly? D(string k) => DateOnly.TryParse(args?[k]?.GetValue<string>(), out var d) ? d : null;
        var rech = args?["recherche"]?.GetValue<string>();
        return new(nom == "aucun" ? null : nom, D("du"), D("au"), string.IsNullOrWhiteSpace(rech) ? null : rech.Trim(), entree, sortie);
    }

    /// <summary>Rédaction facultative (deuxième appel) à partir du seul résumé et de 8 lignes au plus.</summary>
    public async Task<(string Texte, int Entree, int Sortie)> Rediger(Parametres p, string cle, string question, ResultatOutil r, CancellationToken ct)
    {
        var donnees = r.Reponse + "\n" + string.Join(" | ", r.Colonnes) + "\n" + string.Join("\n", r.Lignes.Take(8).Select(l => string.Join(" | ", l.Select(x => x?.ToString()))));
        var consigne = "Réponds en 2 phrases au plus, dans la langue de la question, uniquement avec ces données :\n" + donnees;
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
    IMemoryCache cache, ILogger<AssistantService> log)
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
            if (m == null) continue;
            if (m.Activation != null && typeof(Parametres).GetProperty(m.Activation)?.GetValue(p) is false) continue;
            if (i.Module == Modules.RhPaie && !p.RhActive) continue;
            if (await droits.Peut(i.Module, ActionDroit.Lire)) res.Add(i);
        }
        return res;
    }

    public async Task<object> Capacites()
    {
        var p = await Actif();
        var a = await Autorisees(p);
        var login = acces.Login ?? "";
        var depuis = DateTime.UtcNow.Date;
        var appels = await db.JournalAssistant.CountAsync(j => j.Utilisateur == login && j.Source == "ia" && j.Date >= depuis);
        return new
        {
            Capacites = a.Select(i => new { i.Outil, i.Description, i.Exemple }),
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

    async Task<ReponseAssistant> Executer(string outil, DateOnly du, DateOnly au, string? recherche, string source, int jetons)
    {
        var r = await outils.Executer(outil, new ArgsOutil(du, au, recherche));
        return new(r.Reponse, r.Titre, r.Colonnes, r.Lignes, r.Lien, outil, source, jetons, du.Year <= 2000 ? null : du, au);
    }

    public async Task<ReponseAssistant> Demander(string question, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var p = await Actif();
        question = (question ?? "").Trim();
        if (question.Length is < 2 or > 500) throw new ErreurMetier("Posez une question de 2 à 500 caractères.");
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var autorisees = await Autorisees(p);
        var noms = autorisees.Select(i => i.Outil).ToHashSet();
        var analyse = AssistantRouteur.Analyser(question, auj, autorisees);
        var login = acces.Login ?? "";

        // 1. Cache : même utilisateur, même question normalisée, même jour
        var cleCache = $"assistant|{login}|{auj:yyyyMMdd}|{analyse.Normalisee}";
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

        // 2. Routage local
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
        var suggestions = autorisees.Take(6).Select(i => i.Exemple).ToList();
        string Refus(string pourquoi) => (analyse.Outil != null ? "Je ne suis pas certain de la question. " : "Je n'ai pas reconnu la question. ") + pourquoi;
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
            return new(Refus("Essayez par exemple :"), null, [], [], null, null, "aucun", 0, null, null, suggestions);
        }
        var depuis = DateTime.UtcNow.Date;
        if (await db.JournalAssistant.CountAsync(j => j.Utilisateur == login && j.Source == "ia" && j.Date >= depuis, ct) >= p.AssistantQuotaJour)
        {
            await Journaliser(question, null, "aucun", 0, 0, sw, "quota");
            return new(Refus($"Votre quota de {p.AssistantQuotaJour} question(s) à l'IA est atteint pour aujourd'hui. Reformulez avec un mot-clé, par exemple :"),
                null, [], [], null, null, "aucun", 0, null, null, suggestions);
        }
        if (p.AssistantBudgetJetonsMois > 0)
        {
            var mois = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var conso = await db.JournalAssistant.Where(j => j.Date >= mois).SumAsync(j => (int?)(j.JetonsEntree + j.JetonsSortie), ct) ?? 0;
            if (conso >= p.AssistantBudgetJetonsMois)
            {
                await Journaliser(question, null, "aucun", 0, 0, sw, "budget");
                return new(Refus("Le budget mensuel de l'IA est épuisé. Essayez par exemple :"), null, [], [], null, null, "aucun", 0, null, null, suggestions);
            }
        }
        var cle = secrets.Dechiffrer(p.AssistantCle) ?? "";
        if (p.AssistantFournisseur != "Ollama" && cle.Length == 0) throw new ErreurMetier("Clé d'API de l'assistant manquante (Administration › Modules › Assistant IA).");
        AssistantLlm.Choix choix;
        try { choix = await llm.Router(p, cle, question, autorisees, auj, ct); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            log.LogWarning(e, "Assistant : appel IA impossible");
            await Journaliser(question, null, "erreur", 0, 0, sw, e.Message);
            return new(Refus("Le service d'IA est injoignable. Essayez par exemple :"), null, [], [], null, null, "aucun", 0, null, null, suggestions);
        }
        var jetons = choix.JetonsEntree + choix.JetonsSortie;
        if (choix.Outil == null || !noms.Contains(choix.Outil))
        {
            await Journaliser(question, null, "ia", choix.JetonsEntree, choix.JetonsSortie, sw);
            return new("Cette question ne porte pas sur des données accessibles à votre profil. Exemples :", null, [], [], null, null, "ia", jetons, null, null, suggestions);
        }
        var defo = autorisees.First(i => i.Outil == choix.Outil);
        var periode = AssistantRouteur.Periode(analyse.Normalisee, auj, defo.PeriodeDefaut);
        var duF = periode.Explicite ? periode.Du : choix.Du ?? periode.Du;
        var auF = periode.Explicite ? periode.Au : choix.Au ?? periode.Au;
        if (auF < duF) (duF, auF) = (auF, duF);
        var resultat = await outils.Executer(choix.Outil, new ArgsOutil(duF, auF, choix.Recherche ?? analyse.Recherche));
        var texte = resultat.Reponse; int e2 = 0, s2 = 0;
        if (p.AssistantSynthese) (texte, e2, s2) = await llm.Rediger(p, cle, question, resultat, ct);
        if (p.AssistantApprentissage && analyse.Cle.Length is > 0 and <= 300 && !await db.RaccourcisAssistant.AnyAsync(x => x.Cle == analyse.Cle, ct))
            db.RaccourcisAssistant.Add(new RaccourciAssistant { Cle = analyse.Cle, Outil = choix.Outil, Recherche = choix.Recherche?.Length > 120 ? null : choix.Recherche });
        await Journaliser(question, choix.Outil, "ia", choix.JetonsEntree + e2, choix.JetonsSortie + s2, sw);
        return Memoriser(new(texte, resultat.Titre, resultat.Colonnes, resultat.Lignes, resultat.Lien, choix.Outil, "ia", jetons + e2 + s2,
            duF.Year <= 2000 ? null : duF, auF));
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
