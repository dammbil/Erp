using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record LigneFactureAchatSaisie(int? ArticleId, int? LigneReceptionId, string Designation, decimal Quantite, decimal PrixUnitaireHt,
    decimal RemisePct, int? TauxTvaId, decimal? TauxTvaValeur = null, int? CategorieChargeId = null);

public record EcheanceSaisie(DateOnly Date, decimal Montant);

public record FactureAchatSaisie(bool EstAvoir, int FournisseurId, string NumeroFournisseur, DateOnly Date, DateOnly? DateReception,
    DateOnly? DateEcheance, int? ModePaiementId, int? FactureOrigineId, decimal RemiseGlobalePct, bool AppliquerTimbre, bool AjusterCouts,
    string? Notes, List<LigneFactureAchatSaisie> Lignes, decimal? MontantTimbre = null, List<EcheanceSaisie>? Echeances = null);

public record ImputationAchatSaisie(int FactureId, decimal MontantBrut);
public record PaiementSaisie(int FournisseurId, DateOnly Date, int ModePaiementId, decimal? MontantBrut, int? TauxRetenueId, bool SansRetenue,
    string? Reference, int? BanqueId, DateOnly? DateEcheance, string? Notes, List<ImputationAchatSaisie>? Imputations, int? CaisseId = null, int? CompteBanqueId = null);

/// <summary>Factures et avoirs fournisseurs, paiements, retenues à la source opérées et certificats.</summary>
public class FactureAchatService(ErpDbContext db, SequenceService sequences, AccesDepots acces, CaisseService caisses, BanqueService banque)
{
    static readonly StatutFactureAchat[] Ouvertes = { StatutFactureAchat.Validee, StatutFactureAchat.PayeePartiel };

    public async Task<FactureAchat?> Charger(int id)
    {
        var f = await db.FacturesAchat
            .Include(x => x.Lignes).ThenInclude(l => l.Article)
            .Include(x => x.Lignes).ThenInclude(l => l.CategorieCharge)
            .Include(x => x.Echeances)
            .Include(x => x.Fournisseur).ThenInclude(t => t!.TauxRetenueAchat)
            .Include(x => x.ModePaiement).Include(x => x.FactureOrigine)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (f != null)
        {
            f.Lignes = f.Lignes.OrderBy(l => l.Ordre).ToList();
            f.Echeances = f.Echeances.OrderBy(e => e.Ordre).ToList();
        }
        return f;
    }

    async Task Appliquer(FactureAchat f, FactureAchatSaisie s)
    {
        var fr = await db.Tiers.AsNoTracking().FirstOrDefaultAsync(t => t.Id == s.FournisseurId) ?? throw new ErreurMetier("Fournisseur introuvable.");
        if (!fr.EstFournisseur) throw new ErreurMetier($"{fr.RaisonSociale} n'est pas déclaré comme fournisseur.");
        if ((f.Id == 0 || f.FournisseurId != fr.Id) && !s.EstAvoir) RegleTiers.ExigerUtilisable(fr, "une facture fournisseur");
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        f.EstAvoir = s.EstAvoir; f.FournisseurId = fr.Id; f.NumeroFournisseur = (s.NumeroFournisseur ?? "").Trim(); f.Date = s.Date;
        f.DateReception = s.DateReception ?? DateOnly.FromDateTime(DateTime.Today);
        f.ModePaiementId = s.ModePaiementId ?? fr.ModePaiementId;
        f.DateEcheance = s.DateEcheance ?? (fr.ConditionPaiementId != null
            ? (await db.ConditionsPaiement.FindAsync(fr.ConditionPaiementId))!.Echeance(s.Date) : s.Date.AddDays(p.EcheanceDefautJours));
        f.FactureOrigineId = s.FactureOrigineId; f.RemiseGlobalePct = Math.Clamp(s.RemiseGlobalePct, 0, 100);
        // Timbre fiscal en option, comme sur les factures clients : montant du paramétrage, modifiable (0 = sans timbre)
        f.MontantTimbre = s.AppliquerTimbre && (!s.EstAvoir || p.TimbreSurAvoir) ? Math.Max(0, s.MontantTimbre ?? p.TimbreMontant) : 0;
        f.AjusterCouts = s.AjusterCouts; f.Notes = s.Notes;

        var lrIds = s.Lignes.Where(l => l.LigneReceptionId != null).Select(l => l.LigneReceptionId!.Value).ToList();
        var lignesRec = await db.LignesReception.AsNoTracking().Where(l => lrIds.Contains(l.Id))
            .Join(db.Receptions, l => l.ReceptionId, r => r.Id, (l, r) => new { l.Id, l.CoutUnitaire, r.FournisseurId, r.FactureAchatId })
            .ToDictionaryAsync(x => x.Id);
        var tvas = await db.TauxTva.AsNoTracking().ToDictionaryAsync(t => t.Id);
        var artIds = s.Lignes.Where(l => l.ArticleId != null).Select(l => l.ArticleId!.Value).ToList();
        var arts = await db.Articles.AsNoTracking().Include(a => a.TauxTva).Where(a => artIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        // Avoir fournisseur : retour d'un article déjà acheté, accepté même s'il est passé depuis en « vente seulement »
        if (!s.EstAvoir && arts.Values.FirstOrDefault(a => !a.Achetable) is { } venteSeule)
            throw new ErreurMetier($"{venteSeule.Code} est un article de vente seulement : il ne peut pas être acheté.");

        db.LignesFactureAchat.RemoveRange(f.Lignes);
        f.Lignes = s.Lignes.Where(l => !string.IsNullOrWhiteSpace(l.Designation) && l.Quantite != 0).Select((l, i) =>
        {
            decimal cout = 0;
            if (l.LigneReceptionId != null)
            {
                var lr = lignesRec.GetValueOrDefault(l.LigneReceptionId.Value) ?? throw new ErreurMetier("Ligne de réception introuvable.");
                if (lr.FournisseurId != fr.Id) throw new ErreurMetier("La réception appartient à un autre fournisseur.");
                if (lr.FactureAchatId != null && lr.FactureAchatId != f.Id) throw new ErreurMetier("Cette réception est déjà facturée.");
                cout = lr.CoutUnitaire;
            }
            var taux = l.TauxTvaValeur ?? (l.TauxTvaId != null && tvas.TryGetValue(l.TauxTvaId.Value, out var tv) ? tv.Taux
                : l.ArticleId != null && arts.TryGetValue(l.ArticleId.Value, out var ar) ? ar.TauxTva?.Taux ?? 0 : 0);
            return new LigneFactureAchat
            {
                Ordre = i + 1, ArticleId = l.ArticleId, LigneReceptionId = l.LigneReceptionId, Designation = l.Designation,
                Quantite = l.Quantite, PrixUnitaireHt = l.PrixUnitaireHt, RemisePct = l.RemisePct, TauxTvaValeur = taux, CoutReception = cout,
                CategorieChargeId = l.ArticleId == null ? l.CategorieChargeId : null
            };
        }).ToList();
        CalculAchat.Recalculer(f);
        db.EcheancesAchat.RemoveRange(f.Echeances);
        f.Echeances = (s.Echeances ?? []).Where(e => e.Montant != 0).OrderBy(e => e.Date)
            .Select((e, i) => new EcheanceAchat { Ordre = i + 1, Date = e.Date, Montant = Montant.A3(e.Montant) }).ToList();
        if (f.Echeances.Count > 0) f.DateEcheance = f.Echeances[0].Date;
    }

    public async Task<FactureAchat> Creer(FactureAchatSaisie s)
    {
        var f = new FactureAchat { CreePar = acces.Login };
        await Appliquer(f, s);
        db.FacturesAchat.Add(f);
        await db.SaveChangesAsync();
        return f;
    }

    public async Task<FactureAchat> Modifier(int id, FactureAchatSaisie s)
    {
        var f = await db.FacturesAchat.Include(x => x.Lignes).Include(x => x.Echeances).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Facture introuvable.");
        if (f.Statut != StatutFactureAchat.Brouillon) throw new ErreurMetier("Seul un brouillon est modifiable : remettez d'abord la facture en brouillon.");
        await Appliquer(f, s with { EstAvoir = f.EstAvoir });
        await db.SaveChangesAsync();
        return f;
    }

    /// <summary>Brouillon de facture reprenant les réceptions non facturées d'un fournisseur.</summary>
    public async Task<FactureAchat> DepuisReceptions(List<int> receptionIds)
    {
        var recs = await db.Receptions.AsNoTracking().Include(r => r.Lignes).ThenInclude(l => l.Article).ThenInclude(a => a!.TauxTva)
            .Where(r => receptionIds.Contains(r.Id)).ToListAsync();
        if (recs.Count == 0) throw new ErreurMetier("Aucune réception sélectionnée.");
        if (recs.Select(r => r.FournisseurId).Distinct().Count() > 1) throw new ErreurMetier("Les réceptions doivent concerner le même fournisseur.");
        if (recs.Any(r => r.FactureAchatId != null)) throw new ErreurMetier("Une des réceptions est déjà facturée.");
        if (recs.Any(r => r.Annulee)) throw new ErreurMetier("Une des réceptions est annulée.");
        foreach (var r in recs) await acces.Verifier(r.DepotId);
        var lignes = recs.OrderBy(r => r.Date).SelectMany(r => r.Lignes.Select(l => new LigneFactureAchatSaisie(l.ArticleId, l.Id,
            $"{l.Article!.Designation}{(l.NumeroLot != null ? $" — lot {l.NumeroLot}" : "")} (réc. {r.Numero})",
            l.Quantite, l.CoutUnitaire, 0, l.Article.TauxTvaId))).ToList();
        var timbre = await db.Tiers.Where(t => t.Id == recs[0].FournisseurId).Select(t => t.TimbreAchat).FirstAsync();
        return await Creer(new FactureAchatSaisie(false, recs[0].FournisseurId, "", DateOnly.FromDateTime(DateTime.Today), null, null, null, null,
            0, timbre, true, "Réceptions : " + string.Join(", ", recs.Select(r => r.Numero + (r.ReferenceBl != null ? $" (BL {r.ReferenceBl})" : ""))), lignes));
    }

    public async Task<FactureAchat> Valider(int id)
    {
        var f = await Charger(id) ?? throw new ErreurMetier("Facture introuvable.");
        if (f.Statut != StatutFactureAchat.Brouillon) throw new ErreurMetier("Document déjà validé.");
        if (f.Lignes.Count == 0) throw new ErreurMetier("La facture ne contient aucune ligne.");
        if (string.IsNullOrWhiteSpace(f.NumeroFournisseur)) throw new ErreurMetier("Saisissez le numéro de la facture du fournisseur.");
        if (await db.FacturesAchat.AnyAsync(x => x.Id != f.Id && x.FournisseurId == f.FournisseurId && x.NumeroFournisseur == f.NumeroFournisseur
                                                 && x.EstAvoir == f.EstAvoir && x.Statut != StatutFactureAchat.Annulee && x.Statut != StatutFactureAchat.Brouillon))
            throw new ErreurMetier($"La facture n° {f.NumeroFournisseur} de ce fournisseur est déjà enregistrée (doublon).");

        // Échéancier : une échéance unique à défaut ; sinon le total des échéances doit égaler le TTC
        if (f.Echeances.Count == 0)
            f.Echeances.Add(new EcheanceAchat { Ordre = 1, Date = f.DateEcheance ?? f.Date, Montant = f.TotalTtc });
        else if (Math.Abs(f.Echeances.Sum(e => e.Montant) - f.TotalTtc) > 0.0005m)
            throw new ErreurMetier($"Le total des échéances ({f.Echeances.Sum(e => e.Montant):0.000}) doit égaler le TTC de la facture ({f.TotalTtc:0.000}).");
        f.DateEcheance = f.Echeances.Min(e => e.Date);

        await using var tx = await db.Database.BeginTransactionAsync();
        var lrIds = f.Lignes.Where(l => l.LigneReceptionId != null).Select(l => l.LigneReceptionId!.Value).ToList();
        var lignesRec = await db.LignesReception.Where(l => lrIds.Contains(l.Id)).ToListAsync();
        var recIds = lignesRec.Select(l => l.ReceptionId).Distinct().ToList();
        var recs = await db.Receptions.Where(r => recIds.Contains(r.Id)).ToListAsync();
        if (recs.Any(r => r.FactureAchatId != null && r.FactureAchatId != f.Id)) throw new ErreurMetier("Une réception est déjà facturée par une autre facture.");
        foreach (var r in recs) r.FactureAchatId = f.Id;

        // Écarts de prix facture / réception → correction du coût moyen (et du coût du lot)
        if (f.AjusterCouts && !f.EstAvoir)
            foreach (var l in f.Lignes.Where(l => l.LigneReceptionId != null && l.ArticleId != null))
            {
                var net = Montant.A3(l.PrixUnitaireHt * (1 - l.RemisePct / 100) * (1 - f.RemiseGlobalePct / 100));
                var ecart = net - l.CoutReception;
                if (Montant.A3(ecart) == 0) continue;   // résidu d'arrondi (coût de réception au millionième) : pas de correction
                var a = (await db.Articles.FromSqlInterpolated($"SELECT * FROM \"Articles\" WHERE \"Id\" = {l.ArticleId} FOR UPDATE").ToListAsync()).First();
                var stock = await db.Stocks.Where(s => s.ArticleId == a.Id).SumAsync(s => s.Quantite);
                a.CoutMoyen = CalculAchat.AjusterCmup(a.CoutMoyen, stock, l.Quantite, ecart);
                a.DernierPrixAchat = net;
                var lr = lignesRec.First(x => x.Id == l.LigneReceptionId);
                if (lr.LotId != null && await db.Lots.FindAsync(lr.LotId) is { } lot) lot.CoutUnitaire = Math.Max(0, lot.CoutUnitaire + ecart);
                foreach (var sn in StockCalculs.DecouperSeries(lr.NumerosSerie))
                    await db.NumerosSerie.Where(x => x.ArticleId == a.Id && x.Numero == sn && x.Statut == StatutSerie.EnStock)
                        .ExecuteUpdateAsync(x => x.SetProperty(p => p.CoutUnitaire, net));
            }

        f.Numero ??= await sequences.Suivant(f.EstAvoir ? "AFR" : "FFR", f.Date);   // remise en brouillon puis revalidée : même numéro
        f.Statut = StatutFactureAchat.Validee;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return f;
    }

    /// <summary>Brouillon ou facture annulée : supprimée, si aucun autre document ne s'y rattache.</summary>
    public async Task Supprimer(int id)
    {
        var f = await db.FacturesAchat.FindAsync(id) ?? throw new ErreurMetier("Facture introuvable.");
        if (f.Statut != StatutFactureAchat.Brouillon && f.Statut != StatutFactureAchat.Annulee)
            throw new ErreurMetier("Une facture validée ne se supprime pas directement : remettez-la en brouillon (si elle n'est pas réglée) ou annulez-la.");
        if (await Rattachement(id) is { } lien) throw new ErreurMetier($"Suppression impossible : {lien}.");
        db.FacturesAchat.Remove(f);
        await db.SaveChangesAsync();
    }

    /// <summary>Document qui s'appuie sur la facture (et la rend non modifiable / non supprimable), ou null.</summary>
    async Task<string?> Rattachement(int id)
    {
        if (await db.ImputationsAchat.AnyAsync(i => i.FactureId == id || i.AvoirId == id)) return "un paiement ou un avoir est imputé sur cette facture";
        if (await db.FacturesAchat.AnyAsync(a => a.FactureOrigineId == id && a.Statut != StatutFactureAchat.Annulee)) return "un avoir fournisseur a été établi sur cette facture";
        if (await db.Immobilisations.AnyAsync(x => x.FactureAchatId == id) || await db.ElementsCoutImmobilisation.AnyAsync(x => x.FactureAchatId == id))
            return "une immobilisation a été créée depuis cette facture";
        if (await db.PiecesChantier.AnyAsync(x => x.FactureAchatId == id)) return "elle est rattachée à un chantier";
        if (await db.Equipements.AnyAsync(x => x.FactureAchatId == id)) return "elle est rattachée à un équipement (GMAO)";
        if (await db.DepensesVehicule.AnyAsync(x => x.FactureAchatId == id)) return "elle est rattachée à une dépense de véhicule";
        if (await db.PiecesAnalytiques.AnyAsync(p => p.TypeSource == TypeSourceAnalytique.FactureAchat && p.SourceId == id
            && p.Statut == StatutPieceAnalytique.Validee && p.ExtourneeParId == null && p.ExtourneDeId == null))
            return "elle possède une imputation analytique validée (extournez d'abord ses pièces analytiques)";
        return null;
    }

    /// <summary>
    /// Facture validée non réglée remise en brouillon pour la corriger (ou la supprimer) : les réceptions redeviennent à facturer,
    /// la correction du coût moyen faite à la validation est reprise, le numéro est conservé pour la revalidation.
    /// </summary>
    public async Task<FactureAchat> RemettreEnBrouillon(int id)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        // Même verrou que le paiement et l'annulation : pas de règlement entre le contrôle et la remise en brouillon
        _ = (await db.FacturesAchat.FromSqlInterpolated($"SELECT * FROM \"FacturesAchat\" WHERE \"Id\" = {id} FOR UPDATE").ToListAsync()).FirstOrDefault()
            ?? throw new ErreurMetier("Facture introuvable.");
        var f = await Charger(id) ?? throw new ErreurMetier("Facture introuvable.");
        if (f.Statut == StatutFactureAchat.Brouillon) throw new ErreurMetier("La facture est déjà en brouillon.");
        if (f.Statut == StatutFactureAchat.Annulee) throw new ErreurMetier("Une facture annulée ne se remet pas en brouillon : créez-en une nouvelle.");
        if (f.MontantRegle != 0) throw new ErreurMetier("Facture déjà (partiellement) réglée : supprimez d'abord les paiements ou imputations.");
        if (await Rattachement(id) is { } lien) throw new ErreurMetier($"Remise en brouillon impossible : {lien}.");

        // Reprise de la correction du coût moyen (écart facture / réception) appliquée à la validation
        if (f.AjusterCouts && !f.EstAvoir)
        {
            var lrIds = f.Lignes.Where(l => l.LigneReceptionId != null).Select(l => l.LigneReceptionId!.Value).ToList();
            var lignesRec = await db.LignesReception.Where(l => lrIds.Contains(l.Id)).ToListAsync();
            foreach (var l in f.Lignes.Where(l => l.LigneReceptionId != null && l.ArticleId != null))
            {
                var net = Montant.A3(l.PrixUnitaireHt * (1 - l.RemisePct / 100) * (1 - f.RemiseGlobalePct / 100));
                var ecart = net - l.CoutReception;
                if (Montant.A3(ecart) == 0) continue;
                var a = (await db.Articles.FromSqlInterpolated($"SELECT * FROM \"Articles\" WHERE \"Id\" = {l.ArticleId} FOR UPDATE").ToListAsync()).First();
                var stock = await db.Stocks.Where(x => x.ArticleId == a.Id).SumAsync(x => x.Quantite);
                a.CoutMoyen = CalculAchat.AjusterCmup(a.CoutMoyen, stock, l.Quantite, -ecart);
                var lr = lignesRec.First(x => x.Id == l.LigneReceptionId);
                if (lr.LotId != null && await db.Lots.FindAsync(lr.LotId) is { } lot) lot.CoutUnitaire = Math.Max(0, lot.CoutUnitaire - ecart);
                foreach (var sn in StockCalculs.DecouperSeries(lr.NumerosSerie))
                    await db.NumerosSerie.Where(x => x.ArticleId == a.Id && x.Numero == sn && x.Statut == StatutSerie.EnStock)
                        .ExecuteUpdateAsync(x => x.SetProperty(p => p.CoutUnitaire, l.CoutReception));
            }
        }
        await db.Receptions.Where(r => r.FactureAchatId == id).ExecuteUpdateAsync(x => x.SetProperty(p => p.FactureAchatId, (int?)null));
        // Échéance unique créée par défaut à la validation : retirée (recalculée à la revalidation)
        if (f.Echeances.Count == 1 && Math.Abs(f.Echeances[0].Montant - f.TotalTtc) < 0.0005m) db.EcheancesAchat.RemoveRange(f.Echeances);
        f.Statut = StatutFactureAchat.Brouillon;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return f;
    }

    public async Task<FactureAchat> Annuler(int id)
    {
        // Même verrou que la validation analytique : la source ne peut pas être annulée
        // entre son contrôle et l'enregistrement d'une imputation définitive.
        await using var tx = await db.Database.BeginTransactionAsync();
        var f = (await db.FacturesAchat.FromSqlInterpolated($"SELECT * FROM \"FacturesAchat\" WHERE \"Id\" = {id} FOR UPDATE").ToListAsync())
            .FirstOrDefault() ?? throw new ErreurMetier("Facture introuvable.");
        if (!f.EstComptable) throw new ErreurMetier("Seule une facture validée s'annule.");
        if (f.MontantRegle != 0) throw new ErreurMetier("Facture déjà (partiellement) réglée : supprimez d'abord les paiements ou imputations.");
        if (await db.PiecesAnalytiques.AnyAsync(p => p.TypeSource == TypeSourceAnalytique.FactureAchat && p.SourceId == id
            && p.Statut == StatutPieceAnalytique.Validee && p.ExtourneeParId == null && p.ExtourneDeId == null))
            throw new ErreurMetier("Cette facture possède une imputation analytique validée. Extournez ses pièces analytiques avant de l'annuler.");
        f.Statut = StatutFactureAchat.Annulee;
        await db.Receptions.Where(r => r.FactureAchatId == id).ExecuteUpdateAsync(x => x.SetProperty(p => p.FactureAchatId, (int?)null));
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return f;
    }

    public async Task<FactureAchat> CreerAvoir(int factureId)
    {
        var f = await Charger(factureId) ?? throw new ErreurMetier("Facture introuvable.");
        if (f.EstAvoir || !f.EstComptable) throw new ErreurMetier("Un avoir s'établit sur une facture validée.");
        return await Creer(new FactureAchatSaisie(true, f.FournisseurId, "", DateOnly.FromDateTime(DateTime.Today), null, null, f.ModePaiementId, f.Id,
            f.RemiseGlobalePct, false, false, $"Avoir sur facture {f.NumeroFournisseur}",
            f.Lignes.Select(l => new LigneFactureAchatSaisie(l.ArticleId, null, l.Designation, l.Quantite, l.PrixUnitaireHt, l.RemisePct, null, l.TauxTvaValeur)).ToList()));
    }

    public async Task ImputerAvoir(int avoirId, int factureId, decimal montant)
    {
        var a = await db.FacturesAchat.FindAsync(avoirId) ?? throw new ErreurMetier("Avoir introuvable.");
        var f = await db.FacturesAchat.FindAsync(factureId) ?? throw new ErreurMetier("Facture introuvable.");
        if (!a.EstAvoir || !a.EstComptable || f.EstAvoir || !f.EstComptable) throw new ErreurMetier("Avoir et facture doivent être validés.");
        if (a.FournisseurId != f.FournisseurId) throw new ErreurMetier("Fournisseurs différents.");
        montant = Montant.A3(montant);
        if (montant <= 0 || montant > a.ResteAPayer || montant > f.ResteAPayer) throw new ErreurMetier("Montant invalide.");
        db.ImputationsAchat.Add(new ImputationAchat { AvoirId = a.Id, FactureId = f.Id, MontantBrut = montant });
        a.MontantRegle += montant; f.MontantRegle += montant;
        CalculAchat.MajStatut(a); CalculAchat.MajStatut(f);
        await db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ Paiements
    public async Task<PaiementFournisseur> Payer(PaiementSaisie s)
    {
        var fr = await db.Tiers.AsNoTracking().FirstOrDefaultAsync(t => t.Id == s.FournisseurId) ?? throw new ErreurMetier("Fournisseur introuvable.");
        var mode = await db.ModesPaiement.FindAsync(s.ModePaiementId) ?? throw new ErreurMetier("Mode de paiement introuvable.");
        if (mode.NecessiteReference && string.IsNullOrWhiteSpace(s.Reference)) throw new ErreurMetier($"Référence obligatoire pour « {mode.Libelle} ».");
        var taux = s.SansRetenue ? null : await db.TauxRetenue.FindAsync(s.TauxRetenueId ?? fr.TauxRetenueAchatId ?? 0);
        var caisse = await caisses.PourPaiement(mode, s.CaisseId);
        // Chèque, virement, traite : compte bancaire de la société débité (obligatoire dès qu'un compte est déclaré)
        CompteBanque? compte = null;
        if (!mode.Especes)
        {
            if (s.CompteBanqueId != null)
                compte = await db.ComptesBanque.AsNoTracking().FirstOrDefaultAsync(c => c.Id == s.CompteBanqueId && c.Actif)
                         ?? throw new ErreurMetier("Compte bancaire introuvable ou inactif.");
            else if (await db.ComptesBanque.AnyAsync(c => c.Actif))
                throw new ErreurMetier($"Choisissez le compte bancaire de la société débité par ce paiement ({mode.Libelle}).");
        }
        var factures = await db.FacturesAchat.Where(f => f.FournisseurId == fr.Id && !f.EstAvoir && Ouvertes.Contains(f.Statut))
            .OrderBy(f => f.DateEcheance).ThenBy(f => f.Date).ToListAsync();

        var imput = s.Imputations?.Where(i => i.MontantBrut > 0).ToList() ?? new();
        if (imput.Count == 0)
        {
            var reste = s.MontantBrut ?? 0;
            if (reste <= 0) throw new ErreurMetier("Indiquez les factures à régler ou un montant.");
            foreach (var f in factures)
            {
                if (reste <= 0) break;
                var m = Math.Min(reste, f.ResteAPayer);
                imput.Add(new ImputationAchatSaisie(f.Id, m));
                reste -= m;
            }
        }

        await using var tx = await db.Database.BeginTransactionAsync();
        var p = new PaiementFournisseur
        {
            Numero = await sequences.Suivant("PFR", s.Date), FournisseurId = fr.Id, Date = s.Date, ModePaiementId = mode.Id,
            Reference = s.Reference, BanqueId = compte?.BanqueId ?? s.BanqueId, CompteBanqueId = compte?.Id, DateEcheance = s.DateEcheance, Notes = s.Notes, CreePar = acces.Login
        };
        foreach (var i in imput)
        {
            var f = factures.FirstOrDefault(x => x.Id == i.FactureId) ?? throw new ErreurMetier("Facture non réglable (autre fournisseur, soldée ou non validée).");
            var brut = Montant.A3(i.MontantBrut);
            if (brut > f.ResteAPayer + 0.0005m) throw new ErreurMetier($"Montant supérieur au reste dû de {f.NumeroFournisseur} ({f.ResteAPayer:0.000}).");
            var (b, r) = CalculAchat.Retenue(taux, f, brut, imput.Sum(x => x.MontantBrut));
            p.Imputations.Add(new ImputationAchat
            {
                FactureId = f.Id, MontantBrut = brut, MontantRetenue = r, BaseRetenue = b, TauxRetenueId = r > 0 ? taux!.Id : null,
                TauxRetenueValeur = r > 0 ? taux!.Taux : 0, Date = s.Date
            });
            f.MontantRegle += brut;
            f.MontantRetenu += r;
            CalculAchat.MajStatut(f);
        }
        p.MontantBrut = p.Imputations.Sum(x => x.MontantBrut);
        p.MontantRetenue = p.Imputations.Sum(x => x.MontantRetenue);
        p.MontantNet = p.MontantBrut - p.MontantRetenue;
        db.PaiementsFournisseur.Add(p);
        await db.SaveChangesAsync();
        if (caisse != null && p.MontantNet > 0) await caisses.DecaisserPaiement(caisse, p, fr.RaisonSociale);
        if (compte != null && p.MontantNet > 0)
        {
            banque.Ecrire(compte.Id, s.DateEcheance ?? s.Date, TypeMouvementBanque.PaiementFournisseur, -p.MontantNet, p.Numero,
                $"{mode.Libelle} {p.Numero} — {fr.RaisonSociale}", s.Reference, paiementFournisseurId: p.Id);
            await db.SaveChangesAsync();
        }

        if (p.MontantRetenue > 0)
        {
            var parId = factures.ToDictionary(x => x.Id);
            var lignesCert = new List<LigneCertificat>();
            foreach (var imp in p.Imputations.Where(x => x.MontantRetenue > 0))
            {
                var fa = parId[imp.FactureId];
                await db.Entry(fa).Collection(x => x.Lignes).LoadAsync();
                foreach (var op in Operations.Ventiler(fa, imp.MontantBrut, imp.MontantRetenue))
                    lignesCert.Add(new LigneCertificat
                    {
                        Nature = taux!.Libelle, CodeTej = taux.CodeTej, AnneeFacturation = fa.Date.Year, Factures = fa.NumeroFournisseur,
                        Taux = imp.TauxRetenueValeur, TauxTva = op.TauxTva, MontantHt = op.Ht, MontantTva = op.Tva, MontantTtc = op.Ttc,
                        Base = Montant.A3(imp.BaseRetenue * (imp.MontantBrut == 0 ? 0 : op.Ttc / imp.MontantBrut)),
                        MontantBrut = op.Ttc, MontantRetenue = op.Retenue
                    });
            }
            var cert = new CertificatRetenue
            {
                Numero = await sequences.Suivant("CRS", s.Date), Date = s.Date, FournisseurId = fr.Id, PaiementId = p.Id,
                BeneficiaireNom = fr.NomComplet, BeneficiaireIdentifiant = fr.IdentifiantFiscal, BeneficiaireAdresse = fr.AdresseComplete,
                MontantBrut = lignesCert.Sum(x => x.MontantBrut), MontantRetenue = p.MontantRetenue, Lignes = lignesCert
            };
            cert.MontantNet = cert.MontantBrut - cert.MontantRetenue;
            db.CertificatsRetenue.Add(cert);
            await db.SaveChangesAsync();
            p.CertificatId = cert.Id;
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();
        return p;
    }

    public async Task SupprimerPaiement(int id)
    {
        var p = await db.PaiementsFournisseur.Include(x => x.Imputations).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Paiement introuvable.");
        foreach (var i in p.Imputations)
        {
            var f = await db.FacturesAchat.FindAsync(i.FactureId);
            if (f == null) continue;
            f.MontantRegle -= i.MontantBrut;
            f.MontantRetenu -= i.MontantRetenue;
            CalculAchat.MajStatut(f);
        }
        // Le certificat n'est jamais supprimé (numérotation continue) : il est annulé.
        if (p.CertificatId != null && await db.CertificatsRetenue.FindAsync(p.CertificatId) is { } c) c.Annule = true;
        await caisses.AnnulerPaiement(null, p.Id, p.Numero);
        await banque.Annuler(db.MouvementsBanque.Where(m => m.PaiementFournisseurId == p.Id), $"paiement {p.Numero} supprimé");
        db.PaiementsFournisseur.Remove(p);
        await db.SaveChangesAsync();
    }
}
