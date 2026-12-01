using Erp.Core.Domain;

namespace Erp.Core.Services;

public class ErreurRestauration(string message) : Exception(message);

/// <summary>Règles pures de la restauration ; aucun effet sur les stocks ou les paiements.</summary>
public static class RestaurationCalculs
{
    public static bool EstActive(StatutCommandeRestauration statut) => statut is
        StatutCommandeRestauration.Brouillon or StatutCommandeRestauration.Envoyee or
        StatutCommandeRestauration.EnPreparation or StatutCommandeRestauration.Prete or StatutCommandeRestauration.Servie;

    public static void VerifierTransition(StatutCommandeRestauration actuel, StatutCommandeRestauration cible, bool cuisine = false)
    {
        var permis = (actuel, cible) switch
        {
            (StatutCommandeRestauration.Brouillon, StatutCommandeRestauration.Envoyee) => !cuisine,
            (StatutCommandeRestauration.Envoyee, StatutCommandeRestauration.EnPreparation) => true,
            (StatutCommandeRestauration.EnPreparation, StatutCommandeRestauration.Prete) => true,
            (StatutCommandeRestauration.Prete, StatutCommandeRestauration.Servie) => !cuisine,
            _ => false
        };
        if (!permis) throw new ErreurRestauration("Ce changement d'état n'est pas autorisé. Actualisez la commande et suivez son avancement.");
    }

    public static void Totaliser(CommandeRestauration commande)
    {
        foreach (var l in commande.Lignes)
        {
            if (l.Quantite <= 0 || l.PrixUnitaireTtc < 0 || l.TauxTva < 0 || l.TauxTva > 100)
                throw new ErreurRestauration("Quantité, prix ou TVA de la commande invalide.");
            var ticket = new LigneTicket { Quantite = l.Quantite, PrixUnitaireTtc = l.PrixUnitaireTtc, TauxTva = l.TauxTva };
            PosCalculs.Calculer(ticket);
            l.MontantHt = ticket.MontantHt; l.MontantTva = ticket.MontantTva; l.MontantTtc = ticket.MontantTtc;
        }
        commande.TotalHt = commande.Lignes.Sum(l => l.MontantHt);
        commande.TotalTva = commande.Lignes.Sum(l => l.MontantTva);
        commande.TotalTtc = commande.Lignes.Sum(l => l.MontantTtc);
    }

    public static decimal BesoinComposant(decimal quantiteCommande, decimal quantiteNomenclature, decimal quantiteComposant, decimal pertePct)
    {
        if (quantiteCommande < 0 || quantiteNomenclature <= 0 || quantiteComposant < 0 || pertePct < 0 || pertePct > 100)
            throw new ErreurRestauration("Les quantités ou les pertes de la nomenclature sont invalides.");
        return Montant.A3(quantiteCommande / quantiteNomenclature * quantiteComposant * (1 + pertePct / 100m));
    }
}
