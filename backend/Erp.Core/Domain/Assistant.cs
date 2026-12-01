namespace Erp.Core.Domain;

/// <summary>Journal de l'assistant : chaque question, sa résolution (local, cache, raccourci, IA) et les jetons consommés.</summary>
public class JournalAssistant : Entity
{
    public string Utilisateur { get; set; } = "";
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public string Question { get; set; } = "";
    public string? Outil { get; set; }
    /// <summary>local | raccourci | cache | ia | aucun | erreur</summary>
    public string Source { get; set; } = "local";
    public int JetonsEntree { get; set; }
    public int JetonsSortie { get; set; }
    public int DureeMs { get; set; }
    public string? Erreur { get; set; }
}

/// <summary>
/// Apprentissage : une question que seul le LLM a su router est mémorisée (forme normalisée, sans la période) avec l'outil choisi,
/// pour être résolue localement la fois suivante, sans nouvel appel.
/// </summary>
public class RaccourciAssistant : Entity
{
    public string Cle { get; set; } = "";
    public string Outil { get; set; } = "";
    public string? Recherche { get; set; }
    public int Utilisations { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public DateTime? DerniereUtilisation { get; set; }
}

/// <summary>Conversation de l'assistant, conservée par utilisateur jusqu'à ce qu'il l'efface : question et réponse (JSON).</summary>
public class MessageAssistant : Entity
{
    public string Utilisateur { get; set; } = "";
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public string Question { get; set; } = "";
    /// <summary>Réponse complète sérialisée (texte, tableau, lien, source) pour réafficher la conversation telle quelle.</summary>
    public string Reponse { get; set; } = "";
    public string? Outil { get; set; }
    public string? Recherche { get; set; }
}
