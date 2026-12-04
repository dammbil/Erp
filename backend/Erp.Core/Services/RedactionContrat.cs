using System.Text;
using System.Text.RegularExpressions;
using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>
/// Rédaction des contrats : variables {{…}} fusionnées avec les données de la société, du tiers et du contrat,
/// calendrier (périodes de facturation, préavis, reconduction) et assemblage du texte imprimé.
/// </summary>
public static partial class RedactionContrat
{
    /// <summary>Blanc laissé à compléter à la main quand une donnée manque.</summary>
    public const string Blanc = "………………";

    [GeneratedRegex(@"\{\{\s*([a-z0-9_.]+)\s*\}\}")] private static partial Regex Var();

    /// <summary>Variables utilisables dans les modèles et les clauses, avec leur description.</summary>
    public static readonly (string Cle, string Description)[] Disponibles =
    [
        ("societe.raison_sociale", "Raison sociale de la société"), ("societe.forme_juridique", "Forme juridique de la société"),
        ("societe.capital", "Capital social"), ("societe.matricule_fiscal", "Matricule / numéro fiscal de la société"),
        ("societe.registre_commerce", "Registre de commerce (RNE) de la société"), ("societe.adresse", "Siège de la société"),
        ("societe.telephone", "Téléphone de la société"), ("societe.email", "Email de la société"),
        ("tiers.raison_sociale", "Nom ou raison sociale du cocontractant"), ("tiers.forme_juridique", "Forme juridique du cocontractant"),
        ("tiers.identifiant", "Matricule fiscal ou identifiant du cocontractant"), ("tiers.registre_commerce", "Registre de commerce du cocontractant"),
        ("tiers.adresse", "Adresse du cocontractant"), ("tiers.telephone", "Téléphone du cocontractant"), ("tiers.email", "Email du cocontractant"),
        ("role_societe", "Désignation de la société dans le contrat (ex. le Prestataire)"), ("role_tiers", "Désignation du cocontractant (ex. le Client)"),
        ("signataire_societe", "Représentant de la société"), ("qualite_signataire_societe", "Qualité du représentant de la société"),
        ("signataire_tiers", "Représentant du cocontractant"), ("qualite_signataire_tiers", "Qualité du représentant du cocontractant"),
        ("contrat.numero", "Numéro du contrat"), ("contrat.objet", "Objet du contrat"), ("contrat.reference", "Référence (appel d'offres, commande…)"),
        ("contrat.date_debut", "Date de prise d'effet"), ("contrat.date_fin", "Date d'échéance"), ("contrat.duree", "Durée (ex. 12 mois)"),
        ("contrat.reconduction", "Phrase sur la reconduction tacite ou son absence"), ("contrat.preavis_jours", "Préavis de non-reconduction ou de résiliation (jours)"),
        ("contrat.montant_ht", "Montant HT"), ("contrat.montant_lettres", "Montant HT en toutes lettres"), ("contrat.devise", "Devise"),
        ("contrat.taux_tva", "Taux de taxe applicable"), ("contrat.facturation", "Phrase sur la périodicité de facturation"),
        ("contrat.delai_paiement", "Délai de paiement (jours)"), ("contrat.lieu_signature", "Lieu de signature"),
        ("contrat.date_signature", "Date de signature"), ("contrat.exemplaires", "Nombre d'exemplaires originaux"),
        ("contrat_parent.numero", "Avenant : numéro du contrat modifié"), ("contrat_parent.date_signature", "Avenant : date de signature du contrat modifié"),
        ("avenant.numero", "Avenant : numéro d'ordre de l'avenant"),
        ("loi_applicable", "Loi applicable (Paramétrage du module)"), ("juridiction", "Juridiction compétente (Paramétrage du module)"),
        ("aujourd_hui", "Date du jour"),
    ];

    /// <summary>Variables présentes dans un texte.</summary>
    public static IEnumerable<string> Variables(string? texte) =>
        texte == null ? [] : Var().Matches(texte).Select(m => m.Groups[1].Value).Distinct();

    /// <summary>Variables inconnues d'un texte (fautes de frappe dans un modèle ou une clause).</summary>
    public static List<string> Inconnues(string? texte) =>
        Variables(texte).Where(v => Disponibles.All(d => d.Cle != v)).ToList();

    /// <summary>Remplace les variables ; une valeur absente laisse un blanc à compléter et est signalée.</summary>
    public static string Fusionner(string? texte, IReadOnlyDictionary<string, string?> valeurs, ICollection<string>? manquantes = null) =>
        Var().Replace(texte ?? "", m =>
        {
            var cle = m.Groups[1].Value;
            if (valeurs.TryGetValue(cle, out var v) && !string.IsNullOrWhiteSpace(v)) return v;
            if (manquantes != null && !manquantes.Contains(cle)) manquantes.Add(cle);
            return Blanc;
        });

    /// <summary>Texte complet du contrat : titre, préambule, articles numérotés.</summary>
    public static string Assembler(string titre, string preambule, IEnumerable<(string Titre, string Texte)> articles,
        IReadOnlyDictionary<string, string?> valeurs, ICollection<string>? manquantes = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine(titre.ToUpperInvariant()).AppendLine();
        sb.AppendLine(Fusionner(preambule, valeurs, manquantes).Trim()).AppendLine();
        var n = 0;
        foreach (var (t, x) in articles)
        {
            n++;
            sb.AppendLine($"Article {n} — {Fusionner(t, valeurs, manquantes)}");
            sb.AppendLine(Fusionner(x, valeurs, manquantes).Trim()).AppendLine();
        }
        return sb.ToString().TrimEnd();
    }

    public static int Mois(PeriodiciteContrat p) => p switch
    {
        PeriodiciteContrat.Mensuelle => 1, PeriodiciteContrat.Trimestrielle => 3, PeriodiciteContrat.Semestrielle => 6,
        PeriodiciteContrat.Annuelle => 12, _ => 0,
    };

    /// <summary>Période de facturation commençant à <paramref name="debut"/> (bornée par la fin du contrat).</summary>
    public static (DateOnly Du, DateOnly Au) Periode(DateOnly debut, PeriodiciteContrat p, DateOnly? fin)
    {
        var au = Mois(p) == 0 ? fin ?? debut : debut.AddMonths(Mois(p)).AddDays(-1);
        if (fin != null && au > fin) au = fin.Value;
        return (debut, au);
    }

    /// <summary>Date de la facturation suivante, ou rien si le contrat est entièrement facturé.</summary>
    public static DateOnly? Suivante(DateOnly courante, PeriodiciteContrat p, DateOnly? fin)
    {
        if (Mois(p) == 0) return null;
        var s = courante.AddMonths(Mois(p));
        return fin != null && s > fin ? null : s;
    }

    /// <summary>Dernier jour pour notifier la non-reconduction ou la résiliation à l'échéance.</summary>
    public static DateOnly LimitePreavis(DateOnly fin, int preavisJours) => fin.AddDays(-Math.Max(0, preavisJours));

    /// <summary>Échéance d'origine : date de début + durée (veille du même quantième).</summary>
    public static DateOnly? Echeance(DateOnly debut, int? dureeMois) => dureeMois is > 0 ? debut.AddMonths(dureeMois.Value).AddDays(-1) : null;

    public static string TextePeriodicite(PeriodiciteContrat p) => p switch
    {
        PeriodiciteContrat.Unique => "en une seule fois",
        PeriodiciteContrat.Mensuelle => "mensuellement, à terme à échoir",
        PeriodiciteContrat.Trimestrielle => "trimestriellement, à terme à échoir",
        PeriodiciteContrat.Semestrielle => "semestriellement, à terme à échoir",
        PeriodiciteContrat.Annuelle => "annuellement, à terme à échoir",
        _ => "selon l'avancement constaté par les Parties",
    };

    public static string TexteDuree(int? mois) => mois switch
    {
        null or <= 0 => "une durée indéterminée",
        12 => "une durée d'un (1) an",
        _ when mois % 12 == 0 => $"une durée de {MontantEnLettres.Nombre(mois.Value / 12)} ({mois / 12}) ans",
        _ => $"une durée de {MontantEnLettres.Nombre(mois.Value)} ({mois}) mois",
    };

    public static string TexteReconduction(bool tacite, int? dureeMois, int preavisJours) => tacite
        ? $"À son échéance, il est renouvelé par tacite reconduction pour des périodes successives de {(dureeMois is > 0 ? $"{dureeMois} mois" : "même durée")}, sauf dénonciation par l'une des Parties notifiée par lettre recommandée avec accusé de réception au moins {preavisJours} jours avant l'échéance en cours."
        : "Il prend fin de plein droit à son échéance, sans tacite reconduction ; il ne peut être renouvelé que par écrit signé des deux Parties.";
}
