using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>Prime brute à verser pour qu'une prime exceptionnelle rapporte un net donné (« N mois de salaire net »).</summary>
public static class PrimeNette
{
    /// <summary>
    /// Prime brute exceptionnelle (soumise CNSS et IRPP) telle que le net à payer augmente de <paramref name="netVoulu"/>
    /// par rapport au bulletin des seuls <paramref name="elements"/>. Recherche par dichotomie, puis plus petite prime au millime.
    /// </summary>
    public static decimal BrutPour(Func<IReadOnlyList<ElementCalcul>, ResultatPaie> calculer, IReadOnlyList<ElementCalcul> elements, decimal netVoulu, string libelle = "Prime")
    {
        if (netVoulu <= 0) return 0;
        var netSans = calculer(elements).NetAPayer;
        decimal Gain(decimal brut) => calculer([.. elements, new("PRIME", libelle, TypeRubrique.Gain, Montant.A3(brut), true, true, Exceptionnelle: true)]).NetAPayer - netSans;
        decimal bas = 0, haut = Math.Max(1m, netVoulu * 2m);
        while (Gain(haut) < netVoulu && haut < 100_000_000m) haut *= 2;
        for (var i = 0; i < 80 && haut - bas > 0.0005m; i++)
        {
            var m = (bas + haut) / 2;
            if (Gain(m) < netVoulu) bas = m; else haut = m;
        }
        var b = Montant.A3(haut);
        while (b > 0.001m && Gain(b - 0.001m) >= netVoulu) b -= 0.001m;
        while (Gain(b) < netVoulu) b += 0.001m;
        return b;
    }
}
