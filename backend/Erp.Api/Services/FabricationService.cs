using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record ComposantSaisie(int ArticleId, decimal Quantite, decimal PertePct = 0, string? Notes = null, int? LotId = null, string? NumerosSerie = null);
public record OperationSaisie(string Libelle, int PosteTravailId, decimal TempsPreparationMin, decimal TempsMin, string? Instructions = null);
public record NomenclatureSaisie(string Code, string Libelle, int ArticleId, decimal Quantite, decimal FraisFixes, decimal FraisUnitaires,
    bool ParDefaut, bool Actif, string? Notes, List<ComposantSaisie> Composants, List<OperationSaisie> Operations);

public record OrdreSaisie(int ArticleId, int? NomenclatureId, decimal Quantite, int DepotComposantsId, int DepotProduitId, int? ZoneProduitId,
    DateOnly DatePrevue, int Priorite, string? Responsable, string? Origine, string? Notes,
    /// <summary>Composants / opérations modifiés (brouillon ou confirmé) ; null = recalculés depuis la nomenclature.</summary>
    List<ComposantSaisie>? Composants = null, List<OperationOfSaisie>? Operations = null);
public record OperationOfSaisie(string Libelle, int PosteTravailId, decimal TempsPrevuMin, string? Instructions = null);

public record ConsommationSaisie(int ComposantId, decimal QuantiteConsommee, int? LotId, string? NumerosSerie);
public record TerminaisonOf(decimal QuantiteProduite, decimal QuantiteRebut, string? NumeroLot, DateOnly? DateExpiration, string? NumerosSerie,
    List<ConsommationSaisie> Consommations, Dictionary<int, decimal>? TempsReels);
public record TempsSaisie(int OperationOfId, decimal Minutes, string? Operateur, DateOnly? Date, string? Notes);
public record FraisSaisie(string Libelle, decimal Montant, DateOnly? Date, string? Reference);

/// <summary>
/// Fabrication à la manière des ERP de référence (Odoo MRP, Dolibarr MRP, SAP PP) :
/// nomenclature + gamme → ordre de fabrication (brouillon → confirmé → en cours → terminé) ;
/// pointage des temps par opération ; frais réels ; clôture = consommation des composants (coût réel de sortie),
/// valorisation des temps aux taux des postes, et entrée du produit fini à son coût de revient réel (CMUP mis à jour).
/// </summary>
public class FabricationService(ErpDbContext db, SequenceService sequences, StockService stock, AccesDepots acces)
{
    public async Task VerifierActif()
    {
        if (!await db.Parametres.AsNoTracking().AnyAsync(p => p.FabricationActive))
            throw new ErreurMetier("Le module Fabrication est désactivé (Administration › Modules).");
    }

    // ------------------------------------------------------------------ Nomenclatures
    public async Task<Nomenclature> EnregistrerNomenclature(int? id, NomenclatureSaisie s)
    {
        await VerifierActif();
        if (string.IsNullOrWhiteSpace(s.Code)) throw new ErreurMetier("Code de la nomenclature obligatoire.");
        if (s.Quantite <= 0) throw new ErreurMetier("La quantité produite doit être positive.");
        var a = await db.Articles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.ArticleId) ?? throw new ErreurMetier("Article fabriqué introuvable.");
        if (!a.Stockable) throw new ErreurMetier($"{a.Code} : l'article fabriqué doit être un article géré en stock.");
        var comps = s.Composants.Where(c => c.Quantite > 0).ToList();
        if (comps.Count == 0) throw new ErreurMetier("Ajoutez au moins un composant.");
        if (comps.Any(c => c.ArticleId == s.ArticleId)) throw new ErreurMetier("L'article fabriqué ne peut pas être son propre composant.");
        if (comps.Any(c => c.PertePct < 0 || c.PertePct > 100)) throw new ErreurMetier("Perte invalide (0 à 100 %).");
        var ids = comps.Select(c => c.ArticleId).Distinct().ToList();
        var arts = await db.Articles.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        if (arts.Count != ids.Count || arts.Values.Any(x => x.EstModele)) throw new ErreurMetier("Composant introuvable (ou modèle de variantes).");
        var postes = s.Operations.Select(o => o.PosteTravailId).Distinct().ToList();
        if (await db.PostesTravail.CountAsync(p => postes.Contains(p.Id)) != postes.Count) throw new ErreurMetier("Poste de travail introuvable.");
        if (s.Operations.Any(o => string.IsNullOrWhiteSpace(o.Libelle) || o.TempsMin < 0 || o.TempsPreparationMin < 0)) throw new ErreurMetier("Opération incomplète (libellé, temps).");
        if (await db.Nomenclatures.AnyAsync(n => n.Code == s.Code.Trim() && n.Id != (id ?? 0))) throw new ErreurMetier($"Le code {s.Code} est déjà utilisé.");

        Nomenclature n;
        if (id == null) { n = new Nomenclature(); db.Nomenclatures.Add(n); }
        else
        {
            n = await db.Nomenclatures.Include(x => x.Composants).Include(x => x.Operations).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Nomenclature introuvable.");
            db.ComposantsNomenclature.RemoveRange(n.Composants);
            db.OperationsNomenclature.RemoveRange(n.Operations);
            n.Composants.Clear(); n.Operations.Clear();
        }
        n.Code = s.Code.Trim(); n.Libelle = string.IsNullOrWhiteSpace(s.Libelle) ? a.Designation : s.Libelle.Trim(); n.ArticleId = a.Id; n.Quantite = s.Quantite;
        n.FraisFixes = Montant.A3(s.FraisFixes); n.FraisUnitaires = Montant.A3(s.FraisUnitaires); n.ParDefaut = s.ParDefaut; n.Actif = s.Actif; n.Notes = s.Notes;
        var o = 0;
        foreach (var c in comps) n.Composants.Add(new ComposantNomenclature { Ordre = ++o, ArticleId = c.ArticleId, Quantite = c.Quantite, PertePct = c.PertePct, Notes = c.Notes });
        o = 0;
        foreach (var x in s.Operations) n.Operations.Add(new OperationNomenclature { Ordre = ++o, Libelle = x.Libelle.Trim(), PosteTravailId = x.PosteTravailId,
            TempsPreparationMin = x.TempsPreparationMin, TempsMin = x.TempsMin, Instructions = x.Instructions });
        if (n.ParDefaut)
            foreach (var autre in await db.Nomenclatures.Where(x => x.ArticleId == a.Id && x.Id != n.Id && x.ParDefaut).ToListAsync()) autre.ParDefaut = false;
        await db.SaveChangesAsync();
        return n;
    }

    /// <summary>Coût unitaire prévu d'une nomenclature : composants au coût moyen, temps aux taux des postes, frais.</summary>
    public async Task<object> CoutNomenclature(int id)
    {
        var n = await db.Nomenclatures.AsNoTracking().Include(x => x.Composants).ThenInclude(c => c.Article).Include(x => x.Operations).ThenInclude(o => o.PosteTravail)
                    .FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Nomenclature introuvable.");
        var comp = n.Composants.Sum(c => c.Quantite * (1 + c.PertePct / 100) * Cout(c.Article!));
        var machine = n.Operations.Sum(o => (o.TempsPreparationMin + o.TempsMin) / 60 * o.PosteTravail!.CoutHoraireMachine);
        var mo = n.Operations.Sum(o => (o.TempsPreparationMin + o.TempsMin) / 60 * o.PosteTravail!.CoutHoraireMainOeuvre * o.PosteTravail.NbOperateurs);
        var frais = n.FraisFixes + n.FraisUnitaires * n.Quantite;
        var total = comp + machine + mo + frais;
        return new { Composants = Montant.A3(comp), Machine = Montant.A3(machine), MainOeuvre = Montant.A3(mo), Frais = Montant.A3(frais),
            Total = Montant.A3(total), Unitaire = Montant.A3(total / n.Quantite), n.Quantite };
    }

    static decimal Cout(Article a) => a.CoutMoyen > 0 ? a.CoutMoyen : a.DernierPrixAchat > 0 ? a.DernierPrixAchat : a.PrixAchatHt;

    // ------------------------------------------------------------------ Ordres
    public async Task<OrdreFabrication> Creer(OrdreSaisie s, string? login)
    {
        await VerifierActif();
        var of = new OrdreFabrication { Numero = await sequences.Suivant("OFA", s.DatePrevue), Utilisateur = login };
        await Appliquer(of, s, nouvelle: true);
        db.OrdresFabrication.Add(of);
        await db.SaveChangesAsync();
        return of;
    }

    public async Task<OrdreFabrication> Modifier(int id, OrdreSaisie s)
    {
        await VerifierActif();
        var of = await Charger(id);
        if (of.Statut is not (StatutOrdreFabrication.Brouillon or StatutOrdreFabrication.Confirme))
            throw new ErreurMetier("Seul un ordre en brouillon ou confirmé se modifie (les temps et frais d'un ordre en cours se saisissent à part).");
        await Appliquer(of, s, nouvelle: false);
        await db.SaveChangesAsync();
        return of;
    }

    public async Task<OrdreFabrication> Charger(int id) => await db.OrdresFabrication
        .Include(o => o.Composants).Include(o => o.Operations).Include(o => o.Temps).Include(o => o.Frais)
        .FirstOrDefaultAsync(o => o.Id == id) ?? throw new ErreurMetier("Ordre de fabrication introuvable.");

    async Task Appliquer(OrdreFabrication of, OrdreSaisie s, bool nouvelle)
    {
        if (s.Quantite <= 0) throw new ErreurMetier("La quantité à fabriquer doit être positive.");
        var a = await db.Articles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.ArticleId) ?? throw new ErreurMetier("Article introuvable.");
        if (!a.Stockable) throw new ErreurMetier($"{a.Code} : l'article fabriqué doit être géré en stock.");
        await acces.Verifier(s.DepotComposantsId);
        await acces.Verifier(s.DepotProduitId);
        Nomenclature? n = null;
        if (s.NomenclatureId != null)
            n = await db.Nomenclatures.AsNoTracking().Include(x => x.Composants).Include(x => x.Operations)
                    .FirstOrDefaultAsync(x => x.Id == s.NomenclatureId && x.ArticleId == a.Id) ?? throw new ErreurMetier("Nomenclature introuvable pour cet article.");
        var changeBase = nouvelle || of.NomenclatureId != s.NomenclatureId || of.Quantite != s.Quantite || of.ArticleId != a.Id;
        of.ArticleId = a.Id; of.NomenclatureId = n?.Id; of.Quantite = s.Quantite; of.DepotComposantsId = s.DepotComposantsId; of.DepotProduitId = s.DepotProduitId;
        of.ZoneProduitId = s.ZoneProduitId; of.DatePrevue = s.DatePrevue; of.Priorite = s.Priorite; of.Responsable = s.Responsable; of.Origine = s.Origine; of.Notes = s.Notes;

        var postes = await db.PostesTravail.AsNoTracking().ToDictionaryAsync(p => p.Id);
        if (s.Composants != null)
        {
            var comps = s.Composants.Where(c => c.Quantite > 0).ToList();
            if (comps.Any(c => c.ArticleId == a.Id)) throw new ErreurMetier("L'article fabriqué ne peut pas être son propre composant.");
            db.ComposantsOf.RemoveRange(of.Composants); of.Composants.Clear();
            var o = 0;
            foreach (var c in comps) of.Composants.Add(new ComposantOf { Ordre = ++o, ArticleId = c.ArticleId, QuantitePrevue = c.Quantite, LotId = c.LotId, NumerosSerie = c.NumerosSerie });
        }
        else if (changeBase)
        {
            db.ComposantsOf.RemoveRange(of.Composants); of.Composants.Clear();
            if (n != null)
            {
                var k = s.Quantite / n.Quantite;
                foreach (var c in n.Composants.OrderBy(c => c.Ordre))
                    of.Composants.Add(new ComposantOf { Ordre = c.Ordre, ArticleId = c.ArticleId, QuantitePrevue = Math.Round(c.Quantite * k * (1 + c.PertePct / 100), 3) });
            }
        }
        if (s.Operations != null)
        {
            if (s.Operations.Any(x => !postes.ContainsKey(x.PosteTravailId))) throw new ErreurMetier("Poste de travail introuvable.");
            db.OperationsOf.RemoveRange(of.Operations); of.Operations.Clear();
            var o = 0;
            foreach (var x in s.Operations) of.Operations.Add(NouvelleOperation(++o, x.Libelle, postes[x.PosteTravailId], x.TempsPrevuMin, x.Instructions));
        }
        else if (changeBase)
        {
            db.OperationsOf.RemoveRange(of.Operations); of.Operations.Clear();
            if (n != null)
            {
                var k = s.Quantite / n.Quantite;
                foreach (var x in n.Operations.OrderBy(x => x.Ordre))
                    of.Operations.Add(NouvelleOperation(x.Ordre, x.Libelle, postes[x.PosteTravailId], Math.Round(x.TempsPreparationMin + x.TempsMin * k, 1), x.Instructions));
            }
        }
        if (of.Composants.Count == 0) throw new ErreurMetier("L'ordre n'a aucun composant : choisissez une nomenclature ou ajoutez les composants.");
        // Frais prévus de la nomenclature, repris une fois comme frais de l'ordre
        if (nouvelle && n != null && n.FraisFixes + n.FraisUnitaires > 0)
            of.Frais.Add(new FraisOf { Libelle = "Frais prévus de la nomenclature", Montant = Montant.A3(n.FraisFixes + n.FraisUnitaires * s.Quantite), Reference = n.Code });
        await CalculerPrevu(of);
    }

    static OperationOf NouvelleOperation(int ordre, string libelle, PosteTravail p, decimal tempsMin, string? instructions) => new()
    {
        Ordre = ordre, Libelle = libelle, PosteTravailId = p.Id, TempsPrevuMin = tempsMin, Instructions = instructions,
        CoutHoraireMachine = p.CoutHoraireMachine, CoutHoraireMainOeuvre = p.CoutHoraireMainOeuvre, NbOperateurs = p.NbOperateurs
    };

    async Task CalculerPrevu(OrdreFabrication of)
    {
        var ids = of.Composants.Select(c => c.ArticleId).ToList();
        var arts = await db.Articles.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        var comp = of.Composants.Sum(c => c.QuantitePrevue * (arts.TryGetValue(c.ArticleId, out var a) ? Cout(a) : 0));
        var temps = of.Operations.Sum(o => o.TempsPrevuMin / 60 * (o.CoutHoraireMachine + o.CoutHoraireMainOeuvre * o.NbOperateurs));
        of.CoutPrevu = Montant.A3(comp + temps + of.Frais.Sum(f => f.Montant));
    }

    public async Task Confirmer(int id)
    {
        await VerifierActif();
        var of = await Charger(id);
        if (of.Statut != StatutOrdreFabrication.Brouillon) throw new ErreurMetier("Seul un brouillon se confirme.");
        of.Statut = StatutOrdreFabrication.Confirme;
        await db.SaveChangesAsync();
    }

    public async Task Demarrer(int id)
    {
        await VerifierActif();
        var of = await Charger(id);
        if (of.Statut is not (StatutOrdreFabrication.Brouillon or StatutOrdreFabrication.Confirme)) throw new ErreurMetier("Ordre déjà démarré, terminé ou annulé.");
        of.Statut = StatutOrdreFabrication.EnCours;
        of.DateDebut ??= DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task Annuler(int id)
    {
        var of = await Charger(id);
        if (of.Statut == StatutOrdreFabrication.Termine) throw new ErreurMetier("Ordre terminé : la production est en stock, il ne s'annule plus.");
        of.Statut = StatutOrdreFabrication.Annule;
        foreach (var t in of.Temps.Where(t => t.Fin == null)) Arreter(t);
        await db.SaveChangesAsync();
    }

    public async Task Supprimer(int id)
    {
        var of = await Charger(id);
        if (of.Statut is not (StatutOrdreFabrication.Brouillon or StatutOrdreFabrication.Annule)) throw new ErreurMetier("Seul un brouillon ou un ordre annulé se supprime.");
        db.OrdresFabrication.Remove(of);
        await db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ Temps et frais
    OrdreFabrication EnCours(OrdreFabrication of)
    {
        if (of.Statut is StatutOrdreFabrication.Termine or StatutOrdreFabrication.Annule) throw new ErreurMetier("Ordre terminé ou annulé.");
        return of;
    }

    /// <summary>Démarre le chronomètre de l'opérateur sur une opération (l'ordre passe « en cours »).</summary>
    public async Task<TempsOf> DemarrerOperation(int id, int operationId, string operateur)
    {
        await VerifierActif();
        var of = EnCours(await Charger(id));
        var op = of.Operations.FirstOrDefault(o => o.Id == operationId) ?? throw new ErreurMetier("Opération introuvable.");
        if (of.Temps.Any(t => t.OperationOfId == op.Id && t.Operateur == operateur && t.Fin == null)) throw new ErreurMetier("Votre chronomètre tourne déjà sur cette opération.");
        if (of.Statut != StatutOrdreFabrication.EnCours) { of.Statut = StatutOrdreFabrication.EnCours; of.DateDebut ??= DateTime.UtcNow; }
        op.Statut = StatutOperationOf.EnCours;
        var t = new TempsOf { OperationOfId = op.Id, Operateur = operateur, Debut = DateTime.UtcNow };
        of.Temps.Add(t);
        await db.SaveChangesAsync();
        return t;
    }

    static void Arreter(TempsOf t)
    {
        t.Fin = DateTime.UtcNow;
        t.Minutes = Math.Round((decimal)(t.Fin.Value - t.Debut).TotalMinutes, 1);
    }

    public async Task ArreterOperation(int id, int tempsId, bool terminer)
    {
        var of = EnCours(await Charger(id));
        var t = of.Temps.FirstOrDefault(x => x.Id == tempsId) ?? throw new ErreurMetier("Pointage introuvable.");
        if (t.Fin == null) Arreter(t);
        var op = of.Operations.First(o => o.Id == t.OperationOfId);
        if (terminer) op.Statut = StatutOperationOf.Terminee;
        else if (!of.Temps.Any(x => x.OperationOfId == op.Id && x.Fin == null)) op.Statut = StatutOperationOf.AFaire;
        await db.SaveChangesAsync();
    }

    public async Task MarquerOperation(int id, int operationId, StatutOperationOf statut)
    {
        var of = EnCours(await Charger(id));
        var op = of.Operations.FirstOrDefault(o => o.Id == operationId) ?? throw new ErreurMetier("Opération introuvable.");
        if (statut == StatutOperationOf.Terminee) foreach (var t in of.Temps.Where(t => t.OperationOfId == op.Id && t.Fin == null)) Arreter(t);
        op.Statut = statut;
        await db.SaveChangesAsync();
    }

    /// <summary>Saisie manuelle d'un temps passé (minutes).</summary>
    public async Task AjouterTemps(int id, TempsSaisie s, string operateur)
    {
        var of = EnCours(await Charger(id));
        if (!of.Operations.Any(o => o.Id == s.OperationOfId)) throw new ErreurMetier("Opération introuvable.");
        if (s.Minutes <= 0 || s.Minutes > 60 * 24 * 7) throw new ErreurMetier("Durée invalide.");
        var debut = (s.Date ?? DateOnly.FromDateTime(DateTime.Today)).ToDateTime(new TimeOnly(8, 0), DateTimeKind.Utc);
        of.Temps.Add(new TempsOf { OperationOfId = s.OperationOfId, Operateur = string.IsNullOrWhiteSpace(s.Operateur) ? operateur : s.Operateur.Trim(),
            Debut = debut, Fin = debut.AddMinutes((double)s.Minutes), Minutes = Math.Round(s.Minutes, 1), Notes = s.Notes });
        await db.SaveChangesAsync();
    }

    public async Task SupprimerTemps(int id, int tempsId)
    {
        var of = EnCours(await Charger(id));
        var t = of.Temps.FirstOrDefault(x => x.Id == tempsId) ?? throw new ErreurMetier("Pointage introuvable.");
        db.TempsOf.Remove(t);
        await db.SaveChangesAsync();
    }

    public async Task AjouterFrais(int id, FraisSaisie s)
    {
        var of = EnCours(await Charger(id));
        if (string.IsNullOrWhiteSpace(s.Libelle) || s.Montant <= 0) throw new ErreurMetier("Frais : libellé et montant positif obligatoires.");
        of.Frais.Add(new FraisOf { Libelle = s.Libelle.Trim(), Montant = Montant.A3(s.Montant), Date = s.Date ?? DateOnly.FromDateTime(DateTime.Today), Reference = s.Reference });
        await db.SaveChangesAsync();
    }

    public async Task SupprimerFrais(int id, int fraisId)
    {
        var of = EnCours(await Charger(id));
        var f = of.Frais.FirstOrDefault(x => x.Id == fraisId) ?? throw new ErreurMetier("Frais introuvable.");
        db.FraisOf.Remove(f);
        await db.SaveChangesAsync();
    }

    /// <summary>Temps réel d'une opération : saisie forcée, sinon somme des pointages (chronomètres en cours compris jusqu'à maintenant).</summary>
    public static decimal TempsReel(OrdreFabrication of, OperationOf op) =>
        op.TempsReelSaisiMin ?? of.Temps.Where(t => t.OperationOfId == op.Id)
            .Sum(t => t.Fin != null ? t.Minutes : Math.Round((decimal)(DateTime.UtcNow - t.Debut).TotalMinutes, 1));

    // ------------------------------------------------------------------ Clôture
    /// <summary>
    /// Termine la production : consommation réelle des composants (sortie du dépôt des composants, coût réel de sortie),
    /// valorisation des temps réels (machine + main-d'œuvre), frais réels, puis entrée du produit fini (quantité bonne)
    /// au coût unitaire réel = coût total / quantité produite (le rebut est absorbé par la production bonne).
    /// </summary>
    public async Task<OrdreFabrication> Terminer(int id, TerminaisonOf s)
    {
        await VerifierActif();
        var of = await Charger(id);
        if (of.Statut is StatutOrdreFabrication.Termine or StatutOrdreFabrication.Annule) throw new ErreurMetier("Ordre déjà terminé ou annulé.");
        if (s.QuantiteProduite <= 0) throw new ErreurMetier("Indiquez la quantité produite (bonne).");
        if (s.QuantiteRebut < 0) throw new ErreurMetier("Rebut invalide.");
        var produit = await db.Articles.AsNoTracking().FirstAsync(a => a.Id == of.ArticleId);
        var series = StockCalculs.DecouperSeries(s.NumerosSerie).ToList();
        if (produit.Suivi == TypeSuivi.Serie && series.Count != s.QuantiteProduite)
            throw new ErreurMetier($"{produit.Code} : saisissez {s.QuantiteProduite:0.###} n° de série pour la production.");
        if (produit.Suivi == TypeSuivi.Lot && string.IsNullOrWhiteSpace(s.NumeroLot)) throw new ErreurMetier($"{produit.Code} : indiquez le n° de lot produit.");

        await using var tx = await db.Database.BeginTransactionAsync();
        var ctxConso = new Contexte(TypeMouvement.ConsommationFabrication, of.Numero, $"Consommation de l'OF {of.Numero}", OrdreFabricationId: of.Id);
        foreach (var c in of.Composants.OrderBy(c => c.Ordre))
        {
            var saisie = s.Consommations.FirstOrDefault(x => x.ComposantId == c.Id);
            var q = Math.Round(saisie?.QuantiteConsommee ?? c.QuantitePrevue, 3);
            if (q < 0) throw new ErreurMetier("Quantité consommée négative.");
            c.QuantiteConsommee = q;
            c.LotId = saisie?.LotId ?? c.LotId;
            c.NumerosSerie = string.IsNullOrWhiteSpace(saisie?.NumerosSerie) ? c.NumerosSerie : string.Join(",", StockCalculs.DecouperSeries(saisie!.NumerosSerie));
            if (q == 0) { c.CoutUnitaire = 0; c.CoutTotal = 0; continue; }
            var art = await db.Articles.AsNoTracking().FirstAsync(a => a.Id == c.ArticleId);
            if (!art.Stockable) { c.CoutUnitaire = Cout(art); c.CoutTotal = Montant.A3(q * c.CoutUnitaire); continue; }
            var cu = await stock.Sortir(new SortieStock(c.ArticleId, of.DepotComposantsId, q, c.LotId,
                Series: art.Suivi == TypeSuivi.Serie ? StockCalculs.DecouperSeries(c.NumerosSerie).ToList() : null), ctxConso);
            c.CoutUnitaire = Montant.Cout(cu);
            c.CoutTotal = Montant.A3(cu * q);
        }
        foreach (var t in of.Temps.Where(t => t.Fin == null)) Arreter(t);
        foreach (var op in of.Operations)
        {
            if (s.TempsReels != null && s.TempsReels.TryGetValue(op.Id, out var saisi)) op.TempsReelSaisiMin = saisi < 0 ? null : saisi;
            op.TempsReelMin = TempsReel(of, op);
            op.CoutMachine = Montant.A3(op.TempsReelMin / 60 * op.CoutHoraireMachine);
            op.CoutMainOeuvre = Montant.A3(op.TempsReelMin / 60 * op.CoutHoraireMainOeuvre * op.NbOperateurs);
            op.Statut = StatutOperationOf.Terminee;
        }
        of.CoutComposants = Montant.A3(of.Composants.Sum(c => c.CoutTotal));
        of.CoutMachine = Montant.A3(of.Operations.Sum(o => o.CoutMachine));
        of.CoutMainOeuvre = Montant.A3(of.Operations.Sum(o => o.CoutMainOeuvre));
        of.CoutFrais = Montant.A3(of.Frais.Sum(f => f.Montant));
        of.CoutTotal = Montant.A3(of.CoutComposants + of.CoutMachine + of.CoutMainOeuvre + of.CoutFrais);
        of.QuantiteProduite = s.QuantiteProduite;
        of.QuantiteRebut = s.QuantiteRebut;
        of.CoutUnitaire = Montant.Cout(of.CoutTotal / s.QuantiteProduite);
        of.NumeroLot = produit.Suivi == TypeSuivi.Lot ? s.NumeroLot!.Trim() : null;
        of.DateExpiration = s.DateExpiration;
        of.NumerosSerie = series.Count > 0 ? string.Join(",", series) : null;
        await stock.Entrer(new EntreeStock(of.ArticleId, of.DepotProduitId, of.ZoneProduitId, s.QuantiteProduite, of.CoutUnitaire,
                NumeroLot: of.NumeroLot, DateExpiration: s.DateExpiration, DateFabrication: DateOnly.FromDateTime(DateTime.Today), Series: series.Count > 0 ? series : null),
            new Contexte(TypeMouvement.ProductionFabrication, of.Numero, $"Production de l'OF {of.Numero}", OrdreFabricationId: of.Id));
        of.Statut = StatutOrdreFabrication.Termine;
        of.DateDebut ??= DateTime.UtcNow;
        of.DateFin = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return of;
    }

    /// <summary>Disponibilité des composants dans le dépôt des composants (stock physique).</summary>
    public async Task<Dictionary<int, decimal>> Disponibles(int depotId, IEnumerable<int> articles)
    {
        var ids = articles.Distinct().ToList();
        return await db.Stocks.AsNoTracking().Where(x => x.DepotId == depotId && ids.Contains(x.ArticleId))
            .GroupBy(x => x.ArticleId).Select(g => new { g.Key, Q = g.Sum(x => x.Quantite) }).ToDictionaryAsync(x => x.Key, x => x.Q);
    }
}
