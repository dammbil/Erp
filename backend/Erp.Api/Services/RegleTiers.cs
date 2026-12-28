using Erp.Core.Domain;

namespace Erp.Api.Services;

/// <summary>
/// Statut du tiers : un tiers bloqué ou inactif reste consultable (fiche, historique, relevé) et ses comptes peuvent être soldés
/// (règlements, paiements, avoirs), mais aucune nouvelle pièce commerciale ne peut être créée avec lui.
/// </summary>
public static class RegleTiers
{
    public static void ExigerUtilisable(Tier t, string piece)
    {
        if (t.Bloque)
            throw new ErreurMetier($"{t.NomComplet} est bloqué : impossible de créer {piece} avec ce tiers. Son historique reste consultable et ses règlements possibles ; débloquez-le depuis sa fiche si besoin.");
        if (!t.Actif)
            throw new ErreurMetier($"{t.NomComplet} est inactif : réactivez-le depuis sa fiche pour créer {piece}.");
    }
}
