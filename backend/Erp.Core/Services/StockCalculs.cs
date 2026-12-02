using Erp.Core.Domain;

namespace Erp.Core.Services;

public record LotDisponible(int? LotId, int? ZoneId, decimal Quantite, DateOnly? DateExpiration, DateOnly DateReception);
public record Allocation(int? LotId, int? ZoneId, decimal Quantite);
public record ResultatMarge(decimal Marge, decimal TauxMarge, decimal TauxMarque, decimal Coefficient);
public record PropositionReappro(decimal Projete, decimal AQuantiteCommander, bool SousMinimum);

/// <summary>Règles de gestion du stock, sans accès base (testées dans Erp.Core.Checks).</summary>
public static class StockCalculs
{
    /// <summary>Coût moyen unitaire pondéré après une entrée.</summary>
    public static decimal NouveauCmup(decimal qteAvant, decimal cmupAvant, decimal qteEntree, decimal coutEntree)
    {
        if (qteEntree <= 0) return cmupAvant;
        if (qteAvant <= 0) return Montant.Cout(coutEntree);
        return Montant.Cout((qteAvant * cmupAvant + qteEntree * coutEntree) / (qteAvant + qteEntree));
    }

    /// <summary>
    /// Répartit une sortie sur les lots disponibles.
    /// FEFO : date d'expiration la plus proche d'abord ; sinon FIFO : réception la plus ancienne.
    /// Les lots expirés sont exclus si <paramref name="exclureExpires"/>.
    /// </summary>
    public static List<Allocation> Allouer(IEnumerable<LotDisponible> dispo, decimal quantite, bool fefo, DateOnly aujourdhui,
        bool exclureExpires = true)
    {
        var lots = dispo.Where(l => l.Quantite > 0 && (!exclureExpires || l.DateExpiration == null || l.DateExpiration >= aujourdhui));
        lots = fefo
            ? lots.OrderBy(l => l.DateExpiration ?? DateOnly.MaxValue).ThenBy(l => l.DateReception)
            : lots.OrderBy(l => l.DateReception).ThenBy(l => l.DateExpiration ?? DateOnly.MaxValue);
        var res = new List<Allocation>();
        var reste = quantite;
        foreach (var l in lots)
        {
            if (reste <= 0) break;
            var q = Math.Min(reste, l.Quantite);
            res.Add(new Allocation(l.LotId, l.ZoneId, q));
            reste -= q;
        }
        if (reste > 0) res.Add(new Allocation(null, null, reste)); // manquant : à refuser ou à passer en négatif
        return res;
    }

    public static ResultatMarge Marge(decimal prixVenteHt, decimal cout)
    {
        var m = prixVenteHt - cout;
        return new ResultatMarge(Montant.A3(m),
            cout == 0 ? 0 : Math.Round(m / cout * 100, 2),
            prixVenteHt == 0 ? 0 : Math.Round(m / prixVenteHt * 100, 2),
            cout == 0 ? 0 : Math.Round(prixVenteHt / cout, 4));
    }

    /// <summary>Prix de vente HT à partir d'un coût et d'un taux de marge sur coût.</summary>
    public static decimal PrixDepuisMarge(decimal cout, decimal tauxMarge) => Montant.A3(cout * (1 + tauxMarge / 100));

    /// <summary>Prix à partir d'un taux de marque (marge sur prix de vente).</summary>
    public static decimal PrixDepuisMarque(decimal cout, decimal tauxMarque) =>
        tauxMarque >= 100 ? 0 : Montant.A3(cout / (1 - tauxMarque / 100));

    /// <summary>Coût unitaire de référence selon la méthode de valorisation.</summary>
    public static decimal CoutReference(Article a, Lot? lot = null) => a.Valorisation switch
    {
        ModeValorisation.PrixLot when lot != null => lot.CoutUnitaire,
        ModeValorisation.DernierPrixAchat => a.DernierPrixAchat,
        ModeValorisation.Standard => a.PrixAchatHt,
        _ => a.CoutMoyen > 0 ? a.CoutMoyen : a.PrixAchatHt
    };

    /// <summary>Prix de vente catalogue HT selon le mode de prix de l'article (et le lot éventuel).</summary>
    public static decimal PrixVente(Article a, Lot? lot = null)
    {
        switch (a.ModePrix)
        {
            case ModePrixVente.ParLot when lot != null:
                return lot.PrixVenteHt ?? PrixDepuisMarge(lot.CoutUnitaire, a.TauxMarge);
            case ModePrixVente.MargeSurCout:
            case ModePrixVente.ParLot:
                var c = CoutReference(a, lot);
                return c > 0 ? PrixDepuisMarge(c, a.TauxMarge) : a.PrixVenteHt;
            default:
                return a.PrixVenteHt;
        }
    }

    /// <summary>
    /// Proposition de réapprovisionnement min/max : si le stock projeté (stock + commandes en cours)
    /// est inférieur ou égal au minimum, on commande jusqu'au maximum, en respectant la quantité
    /// minimale et le multiple de commande du fournisseur.
    /// </summary>
    public static PropositionReappro Reappro(decimal stock, decimal enCommande, decimal min, decimal max,
        decimal qteMinCommande = 0, decimal multiple = 0)
    {
        var projete = stock + enCommande;
        if (max <= 0 && min <= 0) return new(projete, 0, false);
        if (projete > min) return new(projete, 0, false);
        var cible = max > min ? max : min;
        var q = cible - projete;
        if (q <= 0) return new(projete, 0, true);
        if (qteMinCommande > 0 && q < qteMinCommande) q = qteMinCommande;
        if (multiple > 0) q = Math.Ceiling(q / multiple) * multiple;
        return new(projete, q, true);
    }

    /// <summary>Produit cartésien des valeurs d'attributs : une combinaison par variante.</summary>
    public static List<List<(int AttributId, int ValeurId)>> Combinaisons(IReadOnlyList<(int AttributId, IReadOnlyList<int> Valeurs)> attributs)
    {
        var res = new List<List<(int, int)>> { new() };
        foreach (var (attr, valeurs) in attributs.Where(a => a.Valeurs.Count > 0))
            res = res.SelectMany(c => valeurs.Select(v => new List<(int, int)>(c) { (attr, v) })).ToList();
        return res.Where(c => c.Count > 0).ToList();
    }

    public static IEnumerable<string> DecouperSeries(string? texte) =>
        (texte ?? "").Split(new[] { ',', ';', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase);

    public static bool ExpireBientot(DateOnly? exp, DateOnly aujourdhui, int jours) => exp != null && exp <= aujourdhui.AddDays(jours);
}

public static class CalculAchat
{
    /// <summary>Totaux d'une facture fournisseur (remise ligne, remise globale répartie, TVA par taux, timbre).</summary>
    public static void Recalculer(FactureAchat f)
    {
        var o = 1;
        foreach (var l in f.Lignes.OrderBy(x => x.Ordre))
        {
            l.Ordre = o++;
            l.MontantHt = Montant.A3(l.Quantite * l.PrixUnitaireHt * (1 - l.RemisePct / 100));
        }
        var recap = Recap(f);
        foreach (var l in f.Lignes)
            l.MontantTva = Montant.A3(l.MontantHt * (1 - f.RemiseGlobalePct / 100) * l.TauxTvaValeur / 100);
        f.TotalHt = recap.Sum(r => r.Base);
        f.TotalTva = recap.Sum(r => r.Montant);
        f.TotalTtc = f.TotalHt + f.TotalTva + f.MontantTimbre;
    }

    /// <summary>Part réglée de chaque échéance : le montant réglé de la facture solde les échéances dans l'ordre des dates.</summary>
    public static List<(EcheanceAchat Echeance, decimal Regle)> EtatEcheances(IEnumerable<EcheanceAchat> echeances, decimal montantRegle)
    {
        var reste = montantRegle;
        return echeances.OrderBy(e => e.Date).ThenBy(e => e.Ordre).Select(e =>
        {
            var r = Math.Min(e.Montant, Math.Max(0, reste));
            reste -= r;
            return (e, r);
        }).ToList();
    }

    /// <summary>Répartit un TTC en n échéances espacées de <paramref name="intervalle"/> jours (le reliquat d'arrondi sur la dernière).</summary>
    public static List<(DateOnly Date, decimal Montant)> Repartir(decimal total, int n, DateOnly premiere, int intervalle)
    {
        n = Math.Max(1, n);
        var part = Math.Floor(total / n * 1000) / 1000;
        return Enumerable.Range(0, n).Select(i => (premiere.AddDays(i * intervalle), i == n - 1 ? total - part * (n - 1) : part)).ToList();
    }

    public static List<LigneRecapTva> Recap(FactureAchat f) =>
        f.Lignes.GroupBy(l => l.TauxTvaValeur).OrderBy(g => g.Key).Select(g =>
        {
            var b = Montant.A3(g.Sum(l => l.MontantHt) * (1 - f.RemiseGlobalePct / 100));
            return new LigneRecapTva(g.Key, b, Montant.A3(b * g.Key / 100));
        }).ToList();

    /// <summary>
    /// Retenue à opérer sur la part brute <paramref name="brut"/> payée d'une facture.
    /// Le seuil s'apprécie sur le TTC total de la facture ou sur le total brut du paiement (<paramref name="totalPaiement"/>) ;
    /// la base est proratisée (TTC, HT ou TVA).
    /// </summary>
    public static (decimal Base, decimal Retenue) Retenue(TauxRetenue? t, FactureAchat f, decimal brut, decimal? totalPaiement = null)
    {
        if (t == null || brut <= 0 || f.EstAvoir || f.TotalTtc <= 0) return (0, 0);
        if (!CalculDocument.SeuilAtteint(t, f.TotalTtc, totalPaiement)) return (0, 0);
        var ratio = brut / f.TotalTtc;
        var b = t.Base switch
        {
            BaseRetenue.HT => f.TotalHt * ratio,
            BaseRetenue.TVA => f.TotalTva * ratio,
            _ => brut
        };
        b = Montant.A3(b);
        return (b, Montant.A3(b * t.Taux / 100));
    }

    public static void MajStatut(FactureAchat f)
    {
        if (!f.EstComptable) return;
        f.Statut = f.MontantRegle <= 0 ? StatutFactureAchat.Validee
            : f.MontantRegle >= f.TotalTtc ? StatutFactureAchat.Payee : StatutFactureAchat.PayeePartiel;
    }

    /// <summary>
    /// Correction du CMUP quand le prix facturé diffère du coût de réception : l'écart n'est
    /// imputé que sur la part encore en stock (le reste a déjà été consommé).
    /// </summary>
    public static decimal AjusterCmup(decimal cmup, decimal stockTotal, decimal qteRecue, decimal ecartUnitaire)
    {
        if (stockTotal <= 0 || ecartUnitaire == 0) return cmup;
        var q = Math.Min(qteRecue, stockTotal);
        return Montant.Cout(Math.Max(0, cmup + ecartUnitaire * q / stockTotal));
    }
}

public record OperationRetenue(decimal TauxTva, decimal Ht, decimal Tva, decimal Ttc, decimal Retenue);

public static class Operations
{
    /// <summary>
    /// Ventile la part payée d'une facture fournisseur par taux de TVA (une opération par taux, comme attendu
    /// dans le certificat TEJ). HT et TVA sont proratisés ; le timbre et les arrondis vont sur la dernière opération,
    /// de sorte que Σ TTC = brut payé et Σ retenue = retenue opérée.
    /// </summary>
    public static List<OperationRetenue> Ventiler(FactureAchat f, decimal brut, decimal retenue)
    {
        var recap = CalculAchat.Recap(f);
        if (recap.Count == 0 || f.TotalTtc == 0) return new() { new OperationRetenue(0, brut, 0, brut, retenue) };
        var ratio = brut / f.TotalTtc;
        var res = new List<OperationRetenue>();
        decimal cumTtc = 0, cumRs = 0;
        for (var i = 0; i < recap.Count; i++)
        {
            var r = recap[i];
            var ht = Montant.A3(r.Base * ratio);
            var tva = Montant.A3(r.Montant * ratio);
            var dernier = i == recap.Count - 1;
            var ttc = dernier ? brut - cumTtc : ht + tva;
            if (dernier) ht = ttc - tva; // le timbre et les arrondis sont rattachés au HT de la dernière opération
            var poids = f.TotalTtc == f.MontantTimbre ? 0 : (r.Base + r.Montant) / (f.TotalTtc - f.MontantTimbre);
            var rs = dernier ? retenue - cumRs : Montant.A3(retenue * poids);
            cumTtc += ttc; cumRs += rs;
            res.Add(new OperationRetenue(r.Taux, ht, tva, ttc, rs));
        }
        return res;
    }
}
