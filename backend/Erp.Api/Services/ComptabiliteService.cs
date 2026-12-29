using System.Globalization;
using System.Text;
using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record LigneEcritureSaisie(string Compte, string? Libelle, decimal Debit, decimal Credit, int? TierId = null, DateOnly? Echeance = null);
public record EcritureSaisie(string Journal, DateOnly Date, string Libelle, string? Reference, List<LigneEcritureSaisie> Lignes);
public record CompteSaisie(string Code, string Libelle, string? LibelleArabe, NatureCompte? Nature, string? Rubrique, bool Lettrable, bool Actif = true);
/// <param name="DureeMaxSecondes">Durée d'un appel : au-delà, le traitement s'arrête entre deux pièces et répond « Restantes » ;
/// l'écran relance jusqu'au bout (évite l'expiration du proxy sur un gros volume).</param>
public record FiltreEcritures(string? Journal = null, DateOnly? Du = null, DateOnly? Au = null, string? Compte = null, StatutEcriture? Statut = null,
    string? Q = null, string? Numero = null, int? TierId = null, string? Source = null, decimal? MontantMin = null, decimal? MontantMax = null,
    int? DureeMaxSecondes = null);
public record ComptabilisationSaisie(DateOnly Du, DateOnly Au, List<string>? Sources = null, int? DureeMaxSecondes = null);
public record LettrageSaisie(List<int> Lignes);
public record ExerciceSaisie(string Code, DateOnly Debut, DateOnly Fin);
public record AffectationArticle(string? CompteVente, string? CompteAchat);
public record AffectationLot(List<int> Ids, string? CompteVente, string? CompteAchat, bool Vente = true, bool Achat = true);
public record AffectationTiers(string? CompteClient, string? CompteFournisseur, string? CompteAuxiliaire);
public record GenerationAuxiliaires(bool Fournisseurs, string? Prefixe, int Chiffres = 5, bool Individuel = false);

/// <summary>
/// Comptabilité générale. Écritures en partie double, brouillard puis validation (numéro définitif, plus de modification :
/// correction par contre-passation). Comptabilisation automatique des pièces de l'ERP, une seule fois par pièce (clé de source).
/// États : journal, grand livre, balance, bilan, état de résultat, déclaration de TVA, export CSV.
/// </summary>
public class ComptabiliteService(ErpDbContext db, Droits droits, AccesDepots acces, SequenceService sequences)
{
    static readonly StatutDocument[] Comptables = [StatutDocument.Valide, StatutDocument.PayePartiel, StatutDocument.Paye];

    public async Task<Parametres> Actif(ActionDroit action = ActionDroit.Lire)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.ComptabiliteActive) throw new ErreurMetier("Le module Comptabilité est désactivé (Administration › Modules).");
        await droits.Exiger(Modules.Comptabilite, action);
        return p;
    }

    public async Task<ParametresComptables> Comptes() => await db.ParametresComptables.AsNoTracking().FirstOrDefaultAsync() ?? new ParametresComptables();

    // ------------------------------------------------------------------ Plan comptable, journaux, exercices
    public async Task<object> Plan()
    {
        await Actif();
        return await db.ComptesComptables.AsNoTracking().OrderBy(c => c.Code).ToListAsync();
    }

    public async Task<CompteComptable> EnregistrerCompte(int? id, CompteSaisie s)
    {
        await Actif(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        var code = (s.Code ?? "").Trim();
        if (code.Length is < 1 or > 20 || !code.All(char.IsLetterOrDigit)) throw new ErreurMetier("Code de compte : 1 à 20 chiffres ou lettres.");
        if (string.IsNullOrWhiteSpace(s.Libelle)) throw new ErreurMetier("Libellé obligatoire.");
        var plan = await db.ComptesComptables.AsNoTracking().ToListAsync();
        if (plan.Any(c => c.Code == code && c.Id != id)) throw new ErreurMetier("Ce compte existe déjà.");
        var parent = PlansComptables.Parent(code, plan);
        var c = id == null ? new CompteComptable() : await db.ComptesComptables.FindAsync(id.Value) ?? throw new ErreurMetier("Compte introuvable.");
        if (id != null && c.Code != code && await db.LignesEcriture.AnyAsync(l => l.CompteId == c.Id)) throw new ErreurMetier("Le code d'un compte mouvementé ne se modifie plus.");
        c.Code = code; c.Libelle = s.Libelle.Trim(); c.LibelleArabe = string.IsNullOrWhiteSpace(s.LibelleArabe) ? null : s.LibelleArabe.Trim();
        c.Nature = s.Nature ?? parent?.Nature ?? throw new ErreurMetier("Précisez la nature du compte (aucun compte parent).");
        c.Rubrique = string.IsNullOrWhiteSpace(s.Rubrique) ? parent?.Rubrique ?? "" : s.Rubrique.Trim();
        c.Lettrable = s.Lettrable; c.Actif = s.Actif; c.Titre = PlansComptables.EstTitre(code, plan.Where(x => x.Id != id).Select(x => x.Code));
        if (id == null) db.ComptesComptables.Add(c);
        await db.SaveChangesAsync();
        return c;
    }

    /// <summary>Comptes imputables pour les listes de choix des référentiels (articles, familles, tiers, TVA, modes de paiement…).</summary>
    public async Task<object> Choix()
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.ComptabiliteActive) return Array.Empty<object>();
        return await db.ComptesComptables.AsNoTracking().Where(c => c.Actif && !c.Titre).OrderBy(c => c.Code)
            .Select(c => new { c.Code, c.Libelle, c.LibelleArabe, c.Nature }).ToListAsync();
    }

    public async Task<object> Journaux() { await Actif(); return await db.JournauxComptables.AsNoTracking().OrderBy(j => j.Id).ToListAsync(); }

    public async Task<object> Exercices() { await Actif(); return await db.ExercicesComptables.AsNoTracking().OrderByDescending(e => e.Debut).ToListAsync(); }

    public async Task<ExerciceComptable> CreerExercice(ExerciceSaisie s)
    {
        await Actif(ActionDroit.Creer);
        if (s.Fin <= s.Debut || s.Fin > s.Debut.AddMonths(24)) throw new ErreurMetier("Un exercice dure au plus 24 mois.");
        if (await db.ExercicesComptables.AnyAsync(e => e.Debut <= s.Fin && e.Fin >= s.Debut)) throw new ErreurMetier("Cet exercice chevauche un exercice existant.");
        var e = new ExerciceComptable { Code = (s.Code ?? "").Trim(), Debut = s.Debut, Fin = s.Fin };
        if (e.Code.Length == 0) e.Code = s.Debut.Year == s.Fin.Year ? s.Debut.Year.ToString() : $"{s.Debut.Year}-{s.Fin.Year}";
        db.ExercicesComptables.Add(e);
        await db.SaveChangesAsync();
        return e;
    }

    /// <summary>Clôture mensuelle : verrouille les écritures jusqu'à une date (les brouillards de la période doivent être validés).</summary>
    public async Task<ExerciceComptable> Verrouiller(int id, DateOnly jusquau)
    {
        await Actif(ActionDroit.Modifier);
        var e = await db.ExercicesComptables.FindAsync(id) ?? throw new ErreurMetier("Exercice introuvable.");
        if (jusquau < e.Debut || jusquau > e.Fin) throw new ErreurMetier("La date doit être dans l'exercice.");
        if (await db.Ecritures.AnyAsync(x => x.ExerciceId == id && x.Statut == StatutEcriture.Brouillard && x.Date <= jusquau))
            throw new ErreurMetier("Validez ou supprimez d'abord les écritures en brouillard de la période.");
        e.VerrouilleJusquau = jusquau;
        await db.SaveChangesAsync();
        return e;
    }

    async Task<ExerciceComptable> ExerciceOuvert(DateOnly date)
    {
        var e = await db.ExercicesComptables.FirstOrDefaultAsync(x => x.Debut <= date && x.Fin >= date)
                ?? throw new ErreurMetier($"Aucun exercice comptable ne couvre le {date:dd/MM/yyyy} : créez-le (Comptabilité › Exercices).");
        if (e.Statut == StatutExercice.Cloture) throw new ErreurMetier($"L'exercice {e.Code} est clôturé.");
        if (e.VerrouilleJusquau != null && date <= e.VerrouilleJusquau) throw new ErreurMetier($"La période est verrouillée jusqu'au {e.VerrouilleJusquau:dd/MM/yyyy}.");
        return e;
    }

    /// <summary>Compte du plan par son code ; créé à la volée sous son parent (même nature, même rubrique) s'il manque.</summary>
    async Task<CompteComptable> Compte(string code, Dictionary<string, CompteComptable> cache)
    {
        code = code.Trim();
        if (cache.TryGetValue(code, out var c)) return c;
        c = await db.ComptesComptables.FirstOrDefaultAsync(x => x.Code == code);
        if (c == null)
        {
            var parent = PlansComptables.Parent(code, await db.ComptesComptables.AsNoTracking().ToListAsync())
                         ?? throw new ErreurMetier($"Le compte {code} n'existe pas dans le plan comptable.");
            c = new CompteComptable { Code = code, Libelle = $"Compte {code}", Nature = parent.Nature, Rubrique = parent.Rubrique };
            db.ComptesComptables.Add(c);
            await db.SaveChangesAsync();
        }
        if (c.Titre) throw new ErreurMetier($"Le compte {code} est un compte de regroupement : utilisez un sous-compte.");
        if (!c.Actif) throw new ErreurMetier($"Le compte {code} est inactif.");
        return cache[code] = c;
    }

    public async Task<EcritureComptable> Construire(string journal, DateOnly date, string libelle, string? reference, List<LigneEcriture> lignes,
        string source, int? sourceId, string? cleSource)
    {
        var j = await db.JournauxComptables.FirstOrDefaultAsync(x => x.Code == journal) ?? throw new ErreurMetier($"Journal {journal} introuvable.");
        var ex = await ExerciceOuvert(date);
        lignes = ComptaCalculs.Regrouper(lignes);
        if (ComptaCalculs.Erreur(lignes) is { } err) throw new ErreurMetier($"{libelle} : {err}");
        var cache = new Dictionary<string, CompteComptable>();
        // Compte auxiliaire des lignes de tiers : celui de la fiche, à défaut son code
        var tierIds = lignes.Where(l => l.TierId != null).Select(l => l.TierId!.Value).Distinct().ToList();
        var aux = tierIds.Count == 0 ? new Dictionary<int, string>() : await db.Tiers.AsNoTracking().Where(t => tierIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, t => string.IsNullOrWhiteSpace(t.CompteAuxiliaire) ? t.Code : t.CompteAuxiliaire.Trim());
        foreach (var l in lignes)
        {
            if (l.TierId is { } tid) l.Auxiliaire = aux.GetValueOrDefault(tid) ?? throw new ErreurMetier($"Tiers {tid} introuvable.");
            var c = await Compte(l.CompteCode, cache);
            l.CompteId = c.Id; l.CompteCode = c.Code;
            if (string.IsNullOrWhiteSpace(l.Libelle)) l.Libelle = libelle;
            if (l.Libelle.Length > 250) l.Libelle = l.Libelle[..250];
        }
        return new EcritureComptable
        {
            JournalId = j.Id, ExerciceId = ex.Id, Date = date, Libelle = libelle.Length > 250 ? libelle[..250] : libelle, Reference = reference,
            Source = source, SourceId = sourceId, CleSource = cleSource, Lignes = lignes, CreePar = acces.Login,
            TotalDebit = lignes.Sum(l => l.Debit), TotalCredit = lignes.Sum(l => l.Credit),
        };
    }

    // ------------------------------------------------------------------ Écritures
    public async Task<object> Ecritures(string? journal, DateOnly? du, DateOnly? au, string? compte, StatutEcriture? statut, string? q, int page = 1,
        string? numero = null, int? tierId = null, string? source = null, decimal? montantMin = null, decimal? montantMax = null)
    {
        await Actif();
        var r = Filtrer(new FiltreEcritures(journal, du, au, compte, statut, q, numero, tierId, source, montantMin, montantMax));
        var total = await r.CountAsync();
        // Brouillards correspondant aux filtres (toutes pages) : bouton « Valider tous les brouillards »
        var brouillards = statut is null or StatutEcriture.Brouillard ? await r.CountAsync(e => e.Statut == StatutEcriture.Brouillard) : 0;
        var items = await r.OrderByDescending(e => e.Date).ThenByDescending(e => e.Id).Skip((Math.Max(1, page) - 1) * 50).Take(50)
            .Select(e => new
            {
                e.Id, e.Numero, Journal = e.Journal!.Code, e.Date, e.Libelle, e.Reference, e.Statut, e.Source, e.SourceId, e.TotalDebit, e.TotalCredit,
                Lignes = e.Lignes.OrderBy(l => l.Ordre).Select(l => new { l.Id, l.CompteCode, l.Auxiliaire, l.Libelle, l.Debit, l.Credit, l.TierId, l.Lettrage })
            }).ToListAsync();
        return new { total, brouillards, items };
    }

    IQueryable<EcritureComptable> Filtrer(FiltreEcritures f)
    {
        var r = db.Ecritures.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(f.Journal)) r = r.Where(e => e.Journal!.Code == f.Journal);
        if (f.Du != null) r = r.Where(e => e.Date >= f.Du);
        if (f.Au != null) r = r.Where(e => e.Date <= f.Au);
        if (f.Statut != null) r = r.Where(e => e.Statut == f.Statut);
        if (!string.IsNullOrWhiteSpace(f.Compte)) r = r.Where(e => e.Lignes.Any(l => l.CompteCode.StartsWith(f.Compte)));
        if (!string.IsNullOrWhiteSpace(f.Q)) { var s = f.Q.Trim().ToLower(); r = r.Where(e => e.Libelle.ToLower().Contains(s) || (e.Numero ?? "").ToLower().Contains(s) || (e.Reference ?? "").ToLower().Contains(s)); }
        if (!string.IsNullOrWhiteSpace(f.Numero)) { var n = f.Numero.Trim().ToLower(); r = r.Where(e => (e.Numero ?? "").ToLower().Contains(n)); }
        if (f.TierId != null) r = r.Where(e => e.Lignes.Any(l => l.TierId == f.TierId));
        if (!string.IsNullOrWhiteSpace(f.Source)) r = r.Where(e => e.Source == f.Source);
        if (f.MontantMin != null) r = r.Where(e => e.TotalDebit >= f.MontantMin);
        if (f.MontantMax != null) r = r.Where(e => e.TotalDebit <= f.MontantMax);
        return r;
    }

    static readonly SemaphoreSlim VerrouValidation = new(1, 1);

    /// <summary>
    /// Validation de tous les brouillards correspondant aux filtres, par paquets de 200 dans un budget de temps
    /// (l'écran relance tant qu'il en reste : pas de 504 derrière un proxy). Un seul traitement à la fois.
    /// </summary>
    public async Task<object> ValiderTout(FiltreEcritures f, int? dureeMaxSecondes)
    {
        await Actif(ActionDroit.Modifier);
        if (!await VerrouValidation.WaitAsync(TimeSpan.FromSeconds(20))) return new { Validees = 0, Restantes = -1, EnCours = true };
        try
        {
            var chrono = System.Diagnostics.Stopwatch.StartNew();
            var budget = TimeSpan.FromSeconds(Math.Clamp(dureeMaxSecondes ?? 8, 1, 60));
            var brouillards = Filtrer(f with { Statut = StatutEcriture.Brouillard });
            var n = 0;
            while (chrono.Elapsed < budget)
            {
                var ids = await brouillards.OrderBy(e => e.Date).ThenBy(e => e.Id).Select(e => e.Id).Take(200).ToListAsync();
                if (ids.Count == 0) break;
                var v = await Valider(ids);
                db.ChangeTracker.Clear();
                n += v;
                if (v == 0) break;
            }
            return new { Validees = n, Restantes = await brouillards.CountAsync() };
        }
        finally { VerrouValidation.Release(); }
    }

    public async Task<EcritureComptable> Saisir(int? id, EcritureSaisie s)
    {
        await Actif(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        var lignes = (s.Lignes ?? []).Select(l => new LigneEcriture
        {
            CompteCode = (l.Compte ?? "").Trim(), Libelle = (l.Libelle ?? "").Trim(), Debit = l.Debit, Credit = l.Credit, TierId = l.TierId, Echeance = l.Echeance,
        }).ToList();
        if (string.IsNullOrWhiteSpace(s.Libelle)) throw new ErreurMetier("Libellé de l'écriture obligatoire.");
        if (ComptaCalculs.Erreur(lignes) is { } err) throw new ErreurMetier(err);
        await using var tx = await db.Database.BeginTransactionAsync();
        if (id != null)
        {
            var ex = await db.Ecritures.Include(e => e.Lignes).FirstOrDefaultAsync(e => e.Id == id) ?? throw new ErreurMetier("Écriture introuvable.");
            if (ex.Statut == StatutEcriture.Validee) throw new ErreurMetier("Écriture validée : corrigez-la par une contre-passation.");
            if (ex.Source != "Manuelle") throw new ErreurMetier("Une écriture générée depuis une pièce de l'ERP ne se modifie pas : supprimez-la puis recomptabilisez.");
            db.Ecritures.Remove(ex);
            await db.SaveChangesAsync();
        }
        var e = await Construire(s.Journal, s.Date, s.Libelle.Trim(), s.Reference, lignes, "Manuelle", null, null);
        db.Ecritures.Add(e);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return e;
    }

    public async Task Supprimer(int id)
    {
        await Actif(ActionDroit.Supprimer);
        var e = await db.Ecritures.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Écriture introuvable.");
        if (e.Statut == StatutEcriture.Validee) throw new ErreurMetier("Une écriture validée ne se supprime pas : contre-passez-la.");
        db.Ecritures.Remove(e);
        await db.SaveChangesAsync();
    }

    /// <summary>Validation : numéro définitif (séquence ECR), écriture figée.</summary>
    public async Task<int> Valider(List<int> ids)
    {
        await Actif(ActionDroit.Modifier);
        var n = 0;
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var e in await db.Ecritures.Include(x => x.Journal).Where(x => ids.Contains(x.Id) && x.Statut == StatutEcriture.Brouillard).OrderBy(x => x.Date).ThenBy(x => x.Id).ToListAsync())
        {
            await ExerciceOuvert(e.Date);
            e.Numero = $"{e.Journal!.Code}-{await sequences.Suivant("ECR", e.Date)}";
            e.Statut = StatutEcriture.Validee; e.ValideeLe = DateTime.UtcNow; e.ValideePar = acces.Login;
            n++;
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return n;
    }

    /// <summary>Contre-passation d'une écriture validée (débits et crédits inversés), datée dans une période ouverte.</summary>
    public async Task<EcritureComptable> ContrePasser(int id, DateOnly? date)
    {
        await Actif(ActionDroit.Modifier);
        var e = await db.Ecritures.AsNoTracking().Include(x => x.Lignes).Include(x => x.Journal).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Écriture introuvable.");
        if (e.Statut != StatutEcriture.Validee) throw new ErreurMetier("Une écriture en brouillard se modifie ou se supprime directement.");
        var cle = $"CP:{e.Id}";
        if (await db.Ecritures.AnyAsync(x => x.CleSource == cle)) throw new ErreurMetier("Cette écriture a déjà été contre-passée.");
        var lignes = e.Lignes.Select(l => new LigneEcriture { CompteCode = l.CompteCode, TierId = l.TierId, Libelle = l.Libelle, Debit = l.Credit, Credit = l.Debit }).ToList();
        var cp = await Construire(e.Journal!.Code, date ?? DateOnly.FromDateTime(DateTime.Today), $"Contre-passation {e.Numero} — {e.Libelle}", e.Numero, lignes, "ContrePassation", e.Id, cle);
        db.Ecritures.Add(cp);
        // La pièce d'origine peut être recomptabilisée : on libère sa clé
        if (e.CleSource != null) await db.Ecritures.Where(x => x.Id == e.Id).ExecuteUpdateAsync(x => x.SetProperty(y => y.CleSource, (string?)(e.CleSource + "#annule" + e.Id)));
        await db.SaveChangesAsync();
        return cp;
    }

    /// <summary>Lettrage : lignes d'un même compte lettrable dont le solde est nul.</summary>
    public async Task<string> Lettrer(LettrageSaisie s)
    {
        await Actif(ActionDroit.Modifier);
        var l = await db.LignesEcriture.Where(x => s.Lignes.Contains(x.Id)).ToListAsync();
        if (l.Count < 2) throw new ErreurMetier("Sélectionnez au moins deux lignes.");
        if (l.Select(x => x.CompteId).Distinct().Count() > 1) throw new ErreurMetier("Les lignes doivent porter sur le même compte.");
        if (l.Sum(x => x.Debit) != l.Sum(x => x.Credit)) throw new ErreurMetier($"Lignes non soldées : écart {l.Sum(x => x.Debit) - l.Sum(x => x.Credit):0.000}.");
        if (l.Any(x => x.Lettrage != null)) throw new ErreurMetier("Une des lignes est déjà lettrée.");
        var code = "L" + DateTime.UtcNow.ToString("yyMMddHHmmss", CultureInfo.InvariantCulture) + l.Min(x => x.Id) % 1000;
        foreach (var x in l) x.Lettrage = code;
        await db.SaveChangesAsync();
        return code;
    }

    public async Task Delettrer(string code)
    {
        await Actif(ActionDroit.Modifier);
        await db.LignesEcriture.Where(x => x.Lettrage == code).ExecuteUpdateAsync(x => x.SetProperty(y => y.Lettrage, (string?)null));
    }

    // ------------------------------------------------------------------ Comptabilisation automatique
    public static readonly string[] SourcesAuto = ["ventes", "achats", "reglements", "paiements", "paie", "pos", "bordereaux", "ordres"];

    /// <summary>Pièces de la période pas encore comptabilisées, par source.</summary>
    public async Task<object> AComptabiliser(DateOnly du, DateOnly au)
    {
        await Actif();
        var cles = await db.Ecritures.AsNoTracking().Where(e => e.CleSource != null && e.Date >= du.AddDays(-31) && e.Date <= au.AddDays(31)).Select(e => e.CleSource!).ToListAsync();
        var set = cles.ToHashSet();
        var fv = await db.Documents.AsNoTracking().Where(d => Comptables.Contains(d.Statut) && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir) && d.TicketPosId == null && d.Date >= du && d.Date <= au).Select(d => d.Id).ToListAsync();
        var fa = await db.FacturesAchat.AsNoTracking().Where(f => f.Statut != StatutFactureAchat.Brouillon && f.Statut != StatutFactureAchat.Annulee && f.Date >= du && f.Date <= au).Select(f => f.Id).ToListAsync();
        var rg = await db.Reglements.AsNoTracking().Where(r => r.Date >= du && r.Date <= au).Select(r => r.Id).ToListAsync();
        var pf = await db.PaiementsFournisseur.AsNoTracking().Where(r => r.Date >= du && r.Date <= au).Select(r => r.Id).ToListAsync();
        var paie = await db.BulletinsPaie.AsNoTracking().Where(b => b.Statut == StatutBulletin.Valide).Select(b => new { b.Annee, b.Mois }).Distinct().ToListAsync();
        var mois = paie.Where(m => new DateOnly(m.Annee, m.Mois, 1) >= new DateOnly(du.Year, du.Month, 1) && new DateOnly(m.Annee, m.Mois, 1) <= au).ToList();
        var pos = await db.TicketsPos.AsNoTracking().Where(t => t.Statut == StatutTicket.Valide && t.Date >= du && t.Date <= au).Select(t => new { t.Date, t.DepotId }).Distinct().ToListAsync();
        return new
        {
            Ventes = fv.Count(id => !set.Contains($"FV:{id}")), Achats = fa.Count(id => !set.Contains($"FA:{id}")),
            Reglements = rg.Count(id => !set.Contains($"RG:{id}")), Paiements = pf.Count(id => !set.Contains($"PF:{id}")),
            Paie = mois.Count(m => !set.Contains($"PAIE:{m.Annee}-{m.Mois:00}")), Pos = pos.Count(x => !set.Contains($"POS:{x.Date:yyyyMMdd}:{x.DepotId}")),
            Bordereaux = (await PiecesBordereaux(du, au)).Count(c => !set.Contains(c.Cle)),
            Ordres = (await db.OrdresPaiement.AsNoTracking().Where(o => o.Statut == StatutOrdrePaiement.Paye && o.PayeLe >= du && o.PayeLe <= au).Select(o => o.Id).ToListAsync())
                .Count(id => !set.Contains($"OP:{id}")),
            Brouillards = await db.Ecritures.CountAsync(e => e.Statut == StatutEcriture.Brouillard),
        };
    }

    /// <summary>Génère les écritures (brouillard) des pièces de la période, sans doublon. Les erreurs sont rapportées pièce par pièce.</summary>
    /// <summary>Un seul lot de comptabilisation à la fois : un appel coupé par un proxy (504) peut encore tourner quand l'écran relance.</summary>
    static readonly SemaphoreSlim VerrouComptabilisation = new(1, 1);

    public async Task<object> Comptabiliser(ComptabilisationSaisie s)
    {
        await Actif(ActionDroit.Creer);
        if (s.Au < s.Du || s.Au > s.Du.AddYears(1)) throw new ErreurMetier("Période invalide (un an au plus).");
        if (!await VerrouComptabilisation.WaitAsync(TimeSpan.FromSeconds(20)))
            return new { Creees = 0, Erreurs = new List<string>(), Restantes = true, EnCours = true };
        try { return await ComptabiliserLot(s); }
        finally { VerrouComptabilisation.Release(); }
    }

    async Task<object> ComptabiliserLot(ComptabilisationSaisie s)
    {
        var sources = (s.Sources is { Count: > 0 } ? s.Sources : SourcesAuto.ToList()).Select(x => x.ToLowerInvariant()).ToHashSet();
        var k = await Comptes();
        var creees = 0; var erreurs = new List<string>();
        var chrono = System.Diagnostics.Stopwatch.StartNew();
        // Durée d'un lot : courte pour rester sous le délai des proxys (souvent 30 à 60 s) ; l'écran relance jusqu'au bout
        var budget = TimeSpan.FromSeconds(Math.Clamp(s.DureeMaxSecondes ?? 10, 1, 120));
        var restantes = false;
        // Pièces déjà comptabilisées : lues une fois (au lieu d'une requête par pièce)
        var deja = (await db.Ecritures.AsNoTracking().Where(e => e.CleSource != null).Select(e => e.CleSource!).ToListAsync()).ToHashSet();
        // Pièces restantes seulement, chargées par paquets : un lot ne relit pas tout l'exercice, et le budget est contrôlé entre deux paquets
        bool Epuise() { if (chrono.Elapsed > budget) restantes = true; return restantes; }
        List<int> Restantes(IEnumerable<int> ids, string prefixe) => ids.Where(id => !deja.Contains($"{prefixe}:{id}")).ToList();
        async Task Generer(string cle, Func<Task<EcritureComptable?>> fabrique)
        {
            if (restantes || deja.Contains(cle)) return;
            if (chrono.Elapsed > budget) { restantes = true; return; }
            try
            {
                var e = await fabrique();
                if (e == null) return;
                db.Ecritures.Add(e);
                await db.SaveChangesAsync();
                deja.Add(cle);
                creees++;
            }
            catch (ErreurMetier ex) { erreurs.Add(ex.Message); }
            // Écriture déjà créée entre-temps (autre instance, appel concurrent) : la clé de source unique l'a refusée, rien à refaire
            catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" } pg && pg.ConstraintName?.Contains("CleSource") == true)
            { deja.Add(cle); }
            // Rien à garder en suivi d'une pièce à l'autre : le suivi qui grossit ralentissait chaque enregistrement
            finally { db.ChangeTracker.Clear(); }
        }

        const int Paquet = 50;
        if (sources.Contains("ventes") && !Epuise())
        {
            // facture d'un ticket de caisse : la vente est comptabilisée par le journal du point de vente
            var ids = Restantes(await db.Documents.AsNoTracking()
                .Where(d => Comptables.Contains(d.Statut) && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir) && d.TicketPosId == null && d.Date >= s.Du && d.Date <= s.Au)
                .OrderBy(d => d.Date).ThenBy(d => d.Id).Select(d => d.Id).ToListAsync(), "FV");
            foreach (var lot in ids.Chunk(Paquet))
            {
                if (Epuise()) break;
                var docs = await db.Documents.AsNoTracking().AsSplitQuery().Include(d => d.Lignes).ThenInclude(l => l.Article).Include(d => d.Tier)
                    .Where(d => lot.Contains(d.Id)).OrderBy(d => d.Date).ThenBy(d => d.Id).ToListAsync();
                foreach (var d in docs) await Generer($"FV:{d.Id}", () => Vente(d, k));
            }
        }
        if (sources.Contains("achats") && !Epuise())
        {
            var ids = Restantes(await db.FacturesAchat.AsNoTracking()
                .Where(f => f.Statut != StatutFactureAchat.Brouillon && f.Statut != StatutFactureAchat.Annulee && f.Date >= s.Du && f.Date <= s.Au)
                .OrderBy(f => f.Date).ThenBy(f => f.Id).Select(f => f.Id).ToListAsync(), "FA");
            foreach (var lot in ids.Chunk(Paquet))
            {
                if (Epuise()) break;
                var fs = await db.FacturesAchat.AsNoTracking().AsSplitQuery().Include(f => f.Lignes).ThenInclude(l => l.CategorieCharge).Include(f => f.Lignes).ThenInclude(l => l.Article)
                    .Include(f => f.Fournisseur).Where(f => lot.Contains(f.Id)).OrderBy(f => f.Date).ThenBy(f => f.Id).ToListAsync();
                foreach (var f in fs) await Generer($"FA:{f.Id}", () => Achat(f, k));
            }
        }
        if (sources.Contains("reglements") && !Epuise())
        {
            var ids = Restantes(await db.Reglements.AsNoTracking().Where(r => r.Date >= s.Du && r.Date <= s.Au).OrderBy(r => r.Date).ThenBy(r => r.Id).Select(r => r.Id).ToListAsync(), "RG");
            foreach (var lot in ids.Chunk(Paquet))
            {
                if (Epuise()) break;
                var rs = await db.Reglements.AsNoTracking().Include(r => r.ModePaiement).Include(r => r.Tier).Include(r => r.TauxRetenue)
                    .Where(r => lot.Contains(r.Id)).OrderBy(r => r.Date).ThenBy(r => r.Id).ToListAsync();
                foreach (var r in rs) await Generer($"RG:{r.Id}", () => Reglement(r, k));
            }
        }
        if (sources.Contains("paiements") && !Epuise())
        {
            var ids = Restantes(await db.PaiementsFournisseur.AsNoTracking().Where(r => r.Date >= s.Du && r.Date <= s.Au).OrderBy(r => r.Date).ThenBy(r => r.Id).Select(r => r.Id).ToListAsync(), "PF");
            foreach (var lot in ids.Chunk(Paquet))
            {
                if (Epuise()) break;
                var ps = await db.PaiementsFournisseur.AsNoTracking().Include(r => r.ModePaiement).Include(r => r.Fournisseur)
                    .Where(r => lot.Contains(r.Id)).OrderBy(r => r.Date).ThenBy(r => r.Id).ToListAsync();
                foreach (var r in ps) await Generer($"PF:{r.Id}", () => Paiement(r, k));
            }
        }
        if (sources.Contains("paie") && !Epuise())
        {
            for (var m = new DateOnly(s.Du.Year, s.Du.Month, 1); m <= s.Au; m = m.AddMonths(1))
            {
                var mm = m;
                await Generer($"PAIE:{mm.Year}-{mm.Month:00}", () => Paie(mm.Year, mm.Month, k));
            }
        }
        if (sources.Contains("pos") && !Epuise())
        {
            var jours = await db.TicketsPos.AsNoTracking().Where(t => t.Statut == StatutTicket.Valide && t.Date >= s.Du && t.Date <= s.Au)
                .Select(t => new { t.Date, t.DepotId }).Distinct().OrderBy(x => x.Date).ToListAsync();
            foreach (var j in jours) await Generer($"POS:{j.Date:yyyyMMdd}:{j.DepotId}", () => Pos(j.Date, j.DepotId, k));
        }
        if (sources.Contains("bordereaux") && !Epuise())
            foreach (var x in await PiecesBordereaux(s.Du, s.Au))
                await Generer(x.Cle, () => x.Type switch
                {
                    "BRC" => CreditBordereau(x.Id, k),
                    "IMP" => ImpayeCheque(x.Id, false, k),
                    _ => ImpayeCheque(x.Id, true, k),
                });
        if (sources.Contains("ordres") && !Epuise())
        {
            var ids = Restantes(await db.OrdresPaiement.AsNoTracking().Where(o => o.Statut == StatutOrdrePaiement.Paye && o.PayeLe >= s.Du && o.PayeLe <= s.Au)
                .OrderBy(o => o.PayeLe).ThenBy(o => o.Id).Select(o => o.Id).ToListAsync(), "OP");
            foreach (var lot in ids.Chunk(Paquet))
            {
                if (Epuise()) break;
                var os = await db.OrdresPaiement.AsNoTracking().Include(o => o.Caisse).Include(o => o.CompteBanque)
                    .Where(o => lot.Contains(o.Id)).OrderBy(o => o.PayeLe).ThenBy(o => o.Id).ToListAsync();
                foreach (var o in os) await Generer($"OP:{o.Id}", () => Ordre(o, k));
            }
        }
        return new { Creees = creees, Erreurs = erreurs.Distinct().Take(50).ToList(), Restantes = restantes };
    }

    /// <summary>Ordre de paiement exécuté : débit selon l'origine (avances au personnel, rémunérations dues, compte de l'ordre), crédit caisse ou banque.</summary>
    async Task<EcritureComptable?> Ordre(OrdrePaiement o, ParametresComptables k)
    {
        var debit = Renseigne(o.CompteComptable) ?? o.Origine switch
        {
            OrigineOrdrePaiement.Avance or OrigineOrdrePaiement.Pret => k.PersonnelAvances,
            OrigineOrdrePaiement.Salaire or OrigineOrdrePaiement.DemandeEmploye => k.PersonnelRemunerations,
            _ => throw new ErreurMetier($"Ordre de paiement {o.Numero} : indiquez le compte à débiter (ordre divers sans compte comptable)."),
        };
        var especes = o.Mode == ModeOrdrePaiement.Especes;
        var credit = especes ? Renseigne(o.Caisse?.CompteComptable) ?? k.Caisse : Renseigne(o.CompteBanque?.CompteComptable) ?? k.Banque;
        var lib = $"{o.Numero} — {o.Beneficiaire} — {o.Motif}";
        if (lib.Length > 200) lib = lib[..200];
        var lignes = new List<LigneEcriture>();
        ComptaCalculs.Ajouter(lignes, debit, o.Montant, lib);
        ComptaCalculs.Ajouter(lignes, credit, -o.Montant, lib);
        return await Construire(especes ? "CA" : "BQ", o.PayeLe!.Value, lib, o.Reference ?? o.Numero, lignes, "OrdrePaiement", o.Id, $"OP:{o.Id}");
    }

    // ---- Bordereaux de remise : crédit en banque, chèques impayés, représentations
    record PieceBordereau(string Type, int Id, string Cle);

    async Task<List<PieceBordereau>> PiecesBordereaux(DateOnly du, DateOnly au)
    {
        var l = new List<PieceBordereau>();
        l.AddRange((await db.Bordereaux.AsNoTracking().Where(b => b.Statut == StatutBordereau.Credite && b.DateCredit >= du && b.DateCredit <= au && b.MontantCredite > 0)
            .Select(b => b.Id).ToListAsync()).Select(id => new PieceBordereau("BRC", id, $"BRC:{id}")));
        var imp = await db.LignesBordereau.AsNoTracking().Where(x => x.TraiteId == null && x.DateImpaye >= du && x.DateImpaye <= au).Select(x => x.Id).ToListAsync();
        l.AddRange(imp.Select(id => new PieceBordereau("IMP", id, $"IMP:{id}")));
        var rep = await db.LignesBordereau.AsNoTracking().Where(x => x.TraiteId == null && x.Etat == EtatRemise.Represente && x.DateSuite >= du && x.DateSuite <= au).Select(x => x.Id).ToListAsync();
        l.AddRange(rep.Select(id => new PieceBordereau("REP", id, $"REP:{id}")));
        return l;
    }

    /// <summary>Compte d'attente de l'élément remis (chèques ou effets à l'encaissement, selon le mode de paiement de la pièce).</summary>
    async Task<string> CompteRemis(LigneBordereau l, ParametresComptables k)
    {
        ModePaiement? mode = null;
        if (l.ReglementId != null) mode = await db.Reglements.AsNoTracking().Where(r => r.Id == l.ReglementId).Select(r => r.ModePaiement).FirstOrDefaultAsync();
        else if (l.TraiteId != null) mode = await db.Traites.AsNoTracking().Where(t => t.Id == l.TraiteId && t.ReglementId != null)
            .Select(t => db.Reglements.Where(r => r.Id == t.ReglementId).Select(r => r.ModePaiement).FirstOrDefault()).FirstOrDefaultAsync();
        else if (l.PaiementTicketId != null) mode = await db.PaiementsTicket.AsNoTracking().Where(p => p.Id == l.PaiementTicketId).Select(p => p.ModePaiement).FirstOrDefaultAsync();
        return mode == null ? k.ValeursEncaissement : Tresorerie(mode, k);
    }

    /// <summary>Crédit du bordereau : banque au débit, compte d'attente (chèques / effets à l'encaissement) au crédit, lignes créditées seulement.</summary>
    async Task<EcritureComptable?> CreditBordereau(int id, ParametresComptables k)
    {
        var b = await db.Bordereaux.AsNoTracking().Include(x => x.Lignes).Include(x => x.CompteBanque).FirstAsync(x => x.Id == id);
        var lignes = new List<LigneEcriture>();
        var lib = $"Crédit du bordereau {b.Numero} — {b.CompteBanque?.Libelle}";
        foreach (var l in b.Lignes.Where(l => l.Etat is EtatRemise.Credite))
        {
            var attente = await CompteRemis(l, k);
            if (attente == k.Banque) continue;   // déjà porté en banque par le règlement
            ComptaCalculs.Ajouter(lignes, k.Banque, l.Montant, lib);
            ComptaCalculs.Ajouter(lignes, attente, -l.Montant, $"{lib} — n° {l.Numero}");
        }
        if (lignes.Count == 0) return null;
        return await Construire("BQ", b.DateCredit ?? b.Date, lib, b.Numero, lignes, "Bordereau", b.Id, $"BRC:{b.Id}");
    }

    /// <summary>Chèque impayé : le client redevient débiteur (compte d'attente soldé) ; représenté : écriture inverse.</summary>
    async Task<EcritureComptable?> ImpayeCheque(int ligneId, bool represente, ParametresComptables k)
    {
        var l = await db.LignesBordereau.AsNoTracking().FirstAsync(x => x.Id == ligneId);
        var b = await db.Bordereaux.AsNoTracking().FirstAsync(x => x.Id == l.BordereauId);
        var reg = l.ReglementId == null ? null : await db.Reglements.AsNoTracking().Include(r => r.Tier).FirstOrDefaultAsync(r => r.Id == l.ReglementId);
        var attente = await CompteRemis(l, k);
        var client = Collectif(reg?.Tier, true, k);
        var lib = $"{(represente ? "Représentation du chèque" : "Chèque impayé")} n° {l.Numero} — {l.Tireur} (bordereau {b.Numero})";
        var lignes = new List<LigneEcriture>();
        var signe = represente ? -1 : 1;
        ComptaCalculs.Ajouter(lignes, client, signe * l.Montant, lib, reg?.TierId);
        ComptaCalculs.Ajouter(lignes, attente, -signe * l.Montant, lib);
        var date = represente ? l.DateSuite ?? l.DateImpaye!.Value : l.DateImpaye!.Value;
        return await Construire(attente == k.Caisse ? "CA" : "BQ", date, lib, l.Numero, lignes, represente ? "Representation" : "Impaye", l.Id, $"{(represente ? "REP" : "IMP")}:{l.Id}");
    }

    string Tiers(Tier? t) => t == null ? "" : $" — {t.RaisonSociale}";

    // ---- Affectation des comptes : article › famille (et ses parents) › compte par défaut ; tiers › compte collectif par défaut
    Dictionary<int, (int? Parent, string? Vente, string? Achat)>? familles;
    async Task<Dictionary<int, (int? Parent, string? Vente, string? Achat)>> Familles() => familles ??=
        await db.Familles.AsNoTracking().ToDictionaryAsync(f => f.Id, f => (f.ParentId, f.CompteVente, f.CompteAchat));

    async Task<string> CompteVente(Article? a, bool location, ParametresComptables k)
    {
        if (!string.IsNullOrWhiteSpace(a?.CompteVente)) return a.CompteVente.Trim();
        var f = await Familles();
        return ComptaCalculs.Herite(a?.FamilleId, f.ToDictionary(x => x.Key, x => (x.Value.Parent, x.Value.Vente)))
               ?? (a?.Type == TypeArticle.Prestation || a == null && location ? k.VentesServices : k.VentesMarchandises);
    }

    /// <summary>Compte de charge ou d'achat d'une ligne de facture fournisseur (catégorie de charge, article, famille), comme à la comptabilisation.</summary>
    public async Task<string> CompteLigneAchat(LigneFactureAchat l, ParametresComptables k)
    {
        var plan = await db.ComptesComptables.AsNoTracking().Select(c => c.Code).ToListAsync();
        bool DansLePlan(string? c) => !string.IsNullOrWhiteSpace(c) && plan.Any(p => c.Trim().StartsWith(p));
        return l.CategorieCharge != null && DansLePlan(l.CategorieCharge.CompteComptable) ? l.CategorieCharge.CompteComptable!.Trim()
            : l.CategorieCharge != null && l.Article == null ? k.AchatsNonStockes : await CompteAchat(l.Article, k);
    }

    async Task<string> CompteAchat(Article? a, ParametresComptables k)
    {
        if (!string.IsNullOrWhiteSpace(a?.CompteAchat)) return a.CompteAchat.Trim();
        var f = await Familles();
        return ComptaCalculs.Herite(a?.FamilleId, f.ToDictionary(x => x.Key, x => (x.Value.Parent, x.Value.Achat)))
               ?? (a != null ? k.Achats : k.AchatsNonStockes);
    }

    // ---- Comptes des référentiels : taux de TVA, modes de paiement, retenues à la source, rubriques de paie
    List<TauxTva>? taux;
    async Task<List<TauxTva>> Taux() => taux ??= await db.TauxTva.AsNoTracking().OrderByDescending(t => t.Actif).ThenBy(t => t.Id).ToListAsync();
    static string? Renseigne(string? c) => string.IsNullOrWhiteSpace(c) ? null : c.Trim();

    async Task<string> CompteTvaCollectee(int? tauxId, decimal? valeur, ParametresComptables k)
    {
        var t = (await Taux()).FirstOrDefault(x => tauxId != null ? x.Id == tauxId : x.Taux == valeur);
        return Renseigne(t?.CompteCollectee) ?? k.TvaCollectee;
    }

    async Task<string> CompteTvaDeductible(int? tauxId, decimal? valeur, ParametresComptables k)
    {
        var t = (await Taux()).FirstOrDefault(x => tauxId != null ? x.Id == tauxId : x.Taux == valeur);
        return Renseigne(t?.CompteDeductible) ?? k.TvaDeductible;
    }

    /// <summary>TVA de la pièce répartie par compte (taux), ramenée au total de la pièce (remise globale incluse).</summary>
    static void AjouterTva(List<LigneEcriture> lignes, Dictionary<string, decimal> poids, string defaut, decimal total, string lib)
    {
        if (total == 0) return;
        if (poids.Count == 0 || poids.Values.Sum() == 0) poids = new() { [defaut] = 1 };
        foreach (var (compte, m) in ComptaCalculs.Repartir(total, poids)) ComptaCalculs.Ajouter(lignes, compte, m, lib);
    }

    async Task<HashSet<string>> ComptesTva(bool collectee, ParametresComptables k) =>
        (await Taux()).Select(t => Renseigne(collectee ? t.CompteCollectee : t.CompteDeductible)).Where(c => c != null).Select(c => c!)
            .Append(collectee ? k.TvaCollectee : k.TvaDeductible).ToHashSet();

    /// <summary>Compte propre de la caisse qui a enregistré le mouvement d'espèces, s'il est renseigné.</summary>
    async Task<string?> CompteCaisse(System.Linq.Expressions.Expression<Func<MouvementCaisse, bool>> filtre) =>
        Renseigne(await db.MouvementsCaisse.AsNoTracking().Where(filtre).Select(m => db.Caisses.Where(c => c.Id == m.CaisseId).Select(c => c.CompteComptable).FirstOrDefault()).FirstOrDefaultAsync());

    static string Collectif(Tier? t, bool client, ParametresComptables k) =>
        (client ? t?.CompteClient : t?.CompteFournisseur) is { } c && !string.IsNullOrWhiteSpace(c) ? c.Trim() : client ? k.Clients : k.Fournisseurs;

    async Task<EcritureComptable?> Vente(Document d, ParametresComptables k)
    {
        var signe = d.Type == TypeDocument.Avoir ? -1 : 1;
        var lignes = new List<LigneEcriture>();
        var lib = $"{(d.Type == TypeDocument.Avoir ? "Avoir" : "Facture")} {d.Numero}{Tiers(d.Tier)}";
        ComptaCalculs.Ajouter(lignes, Collectif(d.Tier, true, k), signe * d.TotalTtc, lib, d.TierId, d.DateEcheance);
        // Ventes HT par compte affecté (article, famille, sinon marchandises / services), ramenées au total HT (remise globale incluse)
        var poids = new Dictionary<string, decimal>();
        foreach (var l in d.Lignes) { var c = await CompteVente(l.Article, l.Location, k); poids[c] = poids.GetValueOrDefault(c) + l.MontantHt; }
        if (poids.Count == 0) poids[k.VentesMarchandises] = d.TotalHt;
        foreach (var (compte, ht) in ComptaCalculs.Repartir(d.TotalHt, poids)) ComptaCalculs.Ajouter(lignes, compte, -signe * ht, lib);
        var tva = new Dictionary<string, decimal>();
        foreach (var l in d.Lignes) { var c = await CompteTvaCollectee(l.TauxTvaId, l.TauxTvaValeur, k); tva[c] = tva.GetValueOrDefault(c) + l.MontantTva; }
        AjouterTva(lignes, tva, k.TvaCollectee, -signe * d.TotalTva, lib);
        ComptaCalculs.Ajouter(lignes, k.TimbreVentes, -signe * d.MontantTimbre, lib);
        var ecart = ComptaCalculs.A3(d.TotalTtc - d.TotalHt - d.TotalTva - d.MontantTimbre);
        if (ecart != 0) ComptaCalculs.Ajouter(lignes, k.VentesMarchandises, -signe * ecart, lib);
        return await Construire("VT", d.Date, lib, d.Numero, lignes, "FactureVente", d.Id, $"FV:{d.Id}");
    }

    async Task<EcritureComptable?> Achat(FactureAchat f, ParametresComptables k)
    {
        var signe = f.EstAvoir ? -1 : 1;
        var lignes = new List<LigneEcriture>();
        var lib = $"{(f.EstAvoir ? "Avoir" : "Facture")} fournisseur {f.NumeroFournisseur} ({f.Numero}){Tiers(f.Fournisseur)}";
        ComptaCalculs.Ajouter(lignes, Collectif(f.Fournisseur, false, k), -signe * f.TotalTtc, lib, f.FournisseurId, f.DateEcheance);
        // Compte de la catégorie de charge s'il appartient au plan (ou à une de ses classes), sinon achats non stockés
        var plan = await db.ComptesComptables.AsNoTracking().Select(c => c.Code).ToListAsync();
        bool DansLePlan(string? c) => !string.IsNullOrWhiteSpace(c) && plan.Any(p => c.Trim().StartsWith(p));
        var poids = new Dictionary<string, decimal>();
        // Lignes immobilisées (module Immobilisations) : la part rattachée à un bien va au compte d'immobilisation de sa catégorie
        var ids = f.Lignes.Select(l => l.Id).ToList();
        var immo = await db.ElementsCoutImmobilisation.AsNoTracking().Where(e => e.LigneFactureAchatId != null && ids.Contains(e.LigneFactureAchatId.Value) && e.EcritureId == null)
            .Join(db.Immobilisations, e => e.ImmobilisationId, i => i.Id, (e, i) => new { Ligne = e.LigneFactureAchatId!.Value, e.Montant, i.Categorie!.CompteImmobilisation })
            .ToListAsync();
        foreach (var l in f.Lignes)
        {
            var c = l.CategorieCharge != null && DansLePlan(l.CategorieCharge.CompteComptable) ? l.CategorieCharge.CompteComptable!.Trim()
                : l.CategorieCharge != null && l.Article == null ? k.AchatsNonStockes : await CompteAchat(l.Article, k);
            var reste = l.MontantHt;
            foreach (var x in immo.Where(x => x.Ligne == l.Id))
            {
                var m = Math.Min(Math.Abs(reste), x.Montant) * Math.Sign(l.MontantHt);
                poids[x.CompteImmobilisation] = poids.GetValueOrDefault(x.CompteImmobilisation) + m;
                reste -= m;
            }
            if (reste != 0) poids[c] = poids.GetValueOrDefault(c) + reste;
        }
        if (poids.Count == 0) poids[k.Achats] = f.TotalHt;
        foreach (var (compte, ht) in ComptaCalculs.Repartir(f.TotalHt, poids)) ComptaCalculs.Ajouter(lignes, compte, signe * ht, lib);
        var tva = new Dictionary<string, decimal>();
        foreach (var l in f.Lignes) { var c = await CompteTvaDeductible(null, l.TauxTvaValeur, k); tva[c] = tva.GetValueOrDefault(c) + l.MontantTva; }
        AjouterTva(lignes, tva, k.TvaDeductible, signe * f.TotalTva, lib);
        ComptaCalculs.Ajouter(lignes, k.TimbreAchats, signe * f.MontantTimbre, lib);
        var ecart = ComptaCalculs.A3(f.TotalTtc - f.TotalHt - f.TotalTva - f.MontantTimbre);
        if (ecart != 0) ComptaCalculs.Ajouter(lignes, k.Achats, signe * ecart, lib);
        return await Construire("AC", f.Date, lib, f.Numero, lignes, "FactureAchat", f.Id, $"FA:{f.Id}");
    }

    static string Tresorerie(ModePaiement? m, ParametresComptables k) =>
        Renseigne(m?.CompteComptable) is { } c ? c : m?.Especes == true ? k.Caisse : m?.Cheque == true || m?.GenereTraite == true ? k.ValeursEncaissement : k.Banque;

    async Task<EcritureComptable?> Reglement(Reglement r, ParametresComptables k)
    {
        var lignes = new List<LigneEcriture>();
        var lib = $"Règlement {r.Numero}{Tiers(r.Tier)}" + (r.Reference != null ? $" ({r.ModePaiement?.Libelle} {r.Reference})" : "");
        // Virement : compte comptable du compte bancaire crédité, sinon celui du mode / banque
        var compteBanque = r.CompteBanqueId == null ? null
            : Renseigne(await db.ComptesBanque.AsNoTracking().Where(c => c.Id == r.CompteBanqueId).Select(c => c.CompteComptable).FirstOrDefaultAsync());
        var compte = r.ModePaiement?.Especes == true && await CompteCaisse(x => x.ReglementId == r.Id) is { } cc ? cc : compteBanque ?? Tresorerie(r.ModePaiement, k);
        ComptaCalculs.Ajouter(lignes, compte, r.Montant, lib);
        ComptaCalculs.Ajouter(lignes, Renseigne(r.TauxRetenue?.CompteRetenueSubie) ?? k.RetenueSubie, r.MontantRetenue, lib);
        ComptaCalculs.Ajouter(lignes, Collectif(r.Tier, true, k), -(r.Montant + r.MontantRetenue), lib, r.TierId);
        return await Construire(r.ModePaiement?.Especes == true ? "CA" : "BQ", r.Date, lib, r.Numero, lignes, "Reglement", r.Id, $"RG:{r.Id}");
    }

    async Task<EcritureComptable?> Paiement(PaiementFournisseur p, ParametresComptables k)
    {
        var lignes = new List<LigneEcriture>();
        var lib = $"Paiement {p.Numero}{Tiers(p.Fournisseur)}" + (p.Reference != null ? $" ({p.ModePaiement?.Libelle} {p.Reference})" : "");
        ComptaCalculs.Ajouter(lignes, Collectif(p.Fournisseur, false, k), p.MontantBrut, lib, p.FournisseurId);
        var compteBanque = p.CompteBanqueId == null ? null
            : Renseigne(await db.ComptesBanque.AsNoTracking().Where(c => c.Id == p.CompteBanqueId).Select(c => c.CompteComptable).FirstOrDefaultAsync());
        var tresor = p.ModePaiement?.Especes == true && await CompteCaisse(x => x.PaiementFournisseurId == p.Id) is { } cc ? cc
            : compteBanque ?? Renseigne(p.ModePaiement?.CompteComptable) ?? (p.ModePaiement?.Especes == true ? k.Caisse : k.Banque);
        ComptaCalculs.Ajouter(lignes, tresor, -p.MontantNet, lib);
        // Retenue opérée : compte du taux de retenue de chaque facture réglée
        if (p.MontantRetenue != 0)
        {
            var imp = await db.ImputationsAchat.AsNoTracking().Where(i => i.PaiementId == p.Id && i.MontantRetenue != 0)
                .Select(i => new { i.MontantRetenue, Compte = i.TauxRetenueId == null ? null : db.TauxRetenue.Where(t => t.Id == i.TauxRetenueId).Select(t => t.CompteRetenueOperee).FirstOrDefault() })
                .ToListAsync();
            var poids = imp.GroupBy(i => Renseigne(i.Compte) ?? k.RetenueOperee).ToDictionary(g => g.Key, g => g.Sum(i => i.MontantRetenue));
            if (poids.Count == 0 || poids.Values.Sum() == 0) poids = new() { [k.RetenueOperee] = 1 };
            foreach (var (compte, m) in ComptaCalculs.Repartir(p.MontantRetenue, poids)) ComptaCalculs.Ajouter(lignes, compte, -m, lib);
        }
        return await Construire(p.ModePaiement?.Especes == true ? "CA" : "BQ", p.Date, lib, p.Numero, lignes, "PaiementFournisseur", p.Id, $"PF:{p.Id}");
    }

    /// <summary>Paie du mois (bulletins validés) : charges brutes et patronales, dettes envers le personnel, les organismes sociaux et l'État.</summary>
    async Task<EcritureComptable?> Paie(int annee, int mois, ParametresComptables k)
    {
        var b = await db.BulletinsPaie.AsNoTracking().Include(x => x.Lignes).Where(x => x.Annee == annee && x.Mois == mois && x.Statut == StatutBulletin.Valide).ToListAsync();
        var rubriques = (await db.RubriquesPaie.AsNoTracking().Where(r => r.CompteComptable != null && r.CompteComptable != "").ToListAsync())
            .ToDictionary(r => r.Code, r => r.CompteComptable!.Trim());
        if (b.Count == 0) return null;
        var lignes = new List<LigneEcriture>();
        var lib = $"Paie {mois:00}/{annee} ({b.Count} bulletin(s))";
        var brut = b.Sum(x => x.Brut);
        var patronal = b.Sum(x => x.CnssPatronal + x.AccidentTravail);
        var taxes = b.Sum(x => x.Tfp + x.Foprolos);
        var social = b.Sum(x => x.CnssSalarie) + patronal;
        var impots = b.Sum(x => x.Irpp + x.Css);
        var autres = b.Sum(x => x.AutresRetenues);
        // Brut réparti par compte des rubriques de gain (primes, indemnités…), le reste en salaires
        var gains = new Dictionary<string, decimal>();
        foreach (var l in b.SelectMany(x => x.Lignes).Where(l => l.Gain != 0))
        { var c = rubriques.GetValueOrDefault(l.Code) ?? k.Salaires; gains[c] = gains.GetValueOrDefault(c) + l.Gain; }
        if (gains.Count == 0 || gains.Values.Sum() == 0) gains = new() { [k.Salaires] = 1 };
        foreach (var (compte, m) in ComptaCalculs.Repartir(brut, gains)) ComptaCalculs.Ajouter(lignes, compte, m, lib);
        ComptaCalculs.Ajouter(lignes, k.ChargesSociales, patronal, lib);
        ComptaCalculs.Ajouter(lignes, k.TaxesSalaires, taxes, lib);
        ComptaCalculs.Ajouter(lignes, k.OrganismesSociaux, -social, lib);
        ComptaCalculs.Ajouter(lignes, k.ImpotsRetenusSalaires, -impots, lib);
        ComptaCalculs.Ajouter(lignes, k.TaxesSalairesAPayer, -taxes, lib);
        // Retenues sur le net (avances, prêts, oppositions) : compte de leur rubrique, sinon personnel - avances
        var ret = b.SelectMany(x => x.Lignes).Where(l => l.Type == TypeRubrique.Retenue && l.Retenue != 0 && rubriques.ContainsKey(l.Code))
            .GroupBy(l => rubriques[l.Code]).ToDictionary(g => g.Key, g => g.Sum(l => l.Retenue));
        var affectees = Math.Min(autres, ret.Values.Sum());
        if (affectees > 0) foreach (var (compte, m) in ComptaCalculs.Repartir(affectees, ret)) ComptaCalculs.Ajouter(lignes, compte, -m, lib);
        ComptaCalculs.Ajouter(lignes, k.PersonnelAvances, -(autres - Math.Max(0, affectees)), lib);
        // Net dû au personnel : solde de l'écriture (absorbe l'arrondi du net)
        var net = lignes.Sum(l => l.Debit) - lignes.Sum(l => l.Credit);
        ComptaCalculs.Ajouter(lignes, k.PersonnelRemunerations, -net, lib);
        var date = new DateOnly(annee, mois, 1).AddMonths(1).AddDays(-1);
        return await Construire("PA", date, lib, $"{mois:00}/{annee}", lignes, "Paie", annee * 100 + mois, $"PAIE:{annee}-{mois:00}");
    }

    /// <summary>Ventes du point de vente d'un jour et d'un dépôt : encaissements par mode, ventes HT par taux, TVA collectée.</summary>
    async Task<EcritureComptable?> Pos(DateOnly date, int depotId, ParametresComptables k)
    {
        var t = await db.TicketsPos.AsNoTracking().Include(x => x.Paiements).ThenInclude(p => p.ModePaiement).Include(x => x.Depot).Include(x => x.Lignes)
            .Where(x => x.Statut == StatutTicket.Valide && x.Date == date && x.DepotId == depotId).ToListAsync();
        if (t.Count == 0) return null;
        var lignes = new List<LigneEcriture>();
        var lib = $"Ventes POS {date:dd/MM/yyyy} — {t[0].Depot?.Libelle} ({t.Count} ticket(s))";
        // Encaissements nets du rendu (le rendu sort des espèces) ; espèces sur le compte propre de la caisse du ticket s'il existe
        var caisses = await db.Caisses.AsNoTracking().Where(c => c.CompteComptable != null && c.CompteComptable != "").ToDictionaryAsync(c => c.Id, c => c.CompteComptable!.Trim());
        // Cartes : compte comptable du compte bancaire crédité, s'il en a un
        var banques = await db.ComptesBanque.AsNoTracking().Where(c => c.CompteComptable != null && c.CompteComptable != "").ToDictionaryAsync(c => c.Id, c => c.CompteComptable!.Trim());
        foreach (var x in t)
        {
            var especes = x.CaisseId is { } cid && caisses.TryGetValue(cid, out var cc) ? cc : k.Caisse;
            var paye = x.Paiements.Sum(p => p.Montant);
            var rendu = paye - x.TotalTtc;
            foreach (var p in x.Paiements) ComptaCalculs.Ajouter(lignes,
                p.CompteBanqueId is { } cb && banques.TryGetValue(cb, out var cpt) ? cpt
                : p.ModePaiement?.Especes == true && Renseigne(p.ModePaiement.CompteComptable) == null ? especes : Tresorerie(p.ModePaiement, k), p.Montant, lib);
            if (rendu != 0) ComptaCalculs.Ajouter(lignes, especes, -rendu, lib);
            if (x.Paiements.Count == 0) ComptaCalculs.Ajouter(lignes, especes, x.TotalTtc, lib);
        }
        // Ventes HT par compte affecté aux articles (ou à leur famille)
        var ids = t.SelectMany(x => x.Lignes).Select(l => l.ArticleId).Distinct().ToList();
        var arts = await db.Articles.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id);
        var poids = new Dictionary<string, decimal>();
        foreach (var l in t.SelectMany(x => x.Lignes)) { var c = await CompteVente(arts.GetValueOrDefault(l.ArticleId), false, k); poids[c] = poids.GetValueOrDefault(c) + l.MontantHt; }
        if (poids.Count == 0) poids[k.VentesMarchandises] = 1;
        foreach (var (compte, ht) in ComptaCalculs.Repartir(t.Sum(x => x.TotalHt), poids)) ComptaCalculs.Ajouter(lignes, compte, -ht, lib);
        var tva = new Dictionary<string, decimal>();
        foreach (var l in t.SelectMany(x => x.Lignes)) { var c = await CompteTvaCollectee(null, l.TauxTva, k); tva[c] = tva.GetValueOrDefault(c) + l.MontantTva; }
        AjouterTva(lignes, tva, k.TvaCollectee, -t.Sum(x => x.TotalTva), lib);
        ComptaCalculs.Ajouter(lignes, k.TimbreVentes, -t.Sum(x => x.Timbre), lib);
        var ecart = lignes.Sum(l => l.Debit) - lignes.Sum(l => l.Credit);
        if (ecart != 0) ComptaCalculs.Ajouter(lignes, k.VentesMarchandises, -ecart, lib);
        return await Construire(t.All(x => x.Paiements.All(p => p.ModePaiement?.Especes == true)) ? "CA" : "VT", date, lib, null, lignes, "Pos", depotId, $"POS:{date:yyyyMMdd}:{depotId}");
    }

    // ------------------------------------------------------------------ États
    IQueryable<LigneEcriture> Lignes(DateOnly du, DateOnly au, bool brouillard) =>
        db.LignesEcriture.AsNoTracking().Where(l => db.Ecritures.Any(e => e.Id == l.EcritureId && e.Date >= du && e.Date <= au && (brouillard || e.Statut == StatutEcriture.Validee)));

    public async Task<object> GrandLivre(string compte, DateOnly du, DateOnly au, bool brouillard, int? tierId = null,
        string? journal = null, string? lettrage = null, string? q = null, decimal? montantMin = null, decimal? montantMax = null)
    {
        await Actif();
        var c = (compte ?? "").Trim();
        IQueryable<LigneEcriture> L(DateOnly d1, DateOnly d2) => tierId == null ? Lignes(d1, d2, brouillard) : Lignes(d1, d2, brouillard).Where(l => l.TierId == tierId);
        var ex = await db.ExercicesComptables.AsNoTracking().Where(e => e.Debut <= du && e.Fin >= du).FirstOrDefaultAsync();
        var debutEx = ex?.Debut ?? new DateOnly(du.Year, 1, 1);
        var report = await L(debutEx, du.AddDays(-1)).Where(l => l.CompteCode.StartsWith(c)).GroupBy(l => 1)
            .Select(g => new { D = g.Sum(l => l.Debit), C = g.Sum(l => l.Credit) }).FirstOrDefaultAsync();
        var lignes = await L(du, au).Where(l => l.CompteCode.StartsWith(c))
            .Join(db.Ecritures, l => l.EcritureId, e => e.Id, (l, e) => new { l.Id, l.CompteCode, e.Date, e.Numero, Journal = e.Journal!.Code, l.Libelle, l.Debit, l.Credit, l.Lettrage, e.Statut, EcritureId = e.Id, l.Auxiliaire })
            .OrderBy(x => x.CompteCode).ThenBy(x => x.Date).ThenBy(x => x.Id).Take(5000).ToListAsync();
        var noms = await db.ComptesComptables.AsNoTracking().Where(x => x.Code.StartsWith(c)).ToDictionaryAsync(x => x.Code, x => x.Libelle);
        var t = q?.Trim().ToLower();
        var tiers = tierId == null ? null : await db.Tiers.AsNoTracking().Where(x => x.Id == tierId)
            .Select(x => new { x.Id, x.Code, Nom = (x.RaisonSociale + " " + (x.Prenom ?? "")).Trim(), Auxiliaire = x.CompteAuxiliaire ?? x.Code }).FirstOrDefaultAsync();
        return new
        {
            Tiers = tiers,
            ReportDebit = report?.D ?? 0, ReportCredit = report?.C ?? 0,
            Comptes = lignes.GroupBy(l => l.CompteCode).Select(g =>
            {
                decimal solde = 0;
                return new
                {
                    Compte = g.Key, Libelle = noms.GetValueOrDefault(g.Key), Debit = g.Sum(x => x.Debit), Credit = g.Sum(x => x.Credit),
                    // Filtres appliqués après le solde progressif : chaque ligne garde le solde réel du compte
                    Lignes = g.Select(x => { solde += x.Debit - x.Credit; return new { x.Id, x.Date, x.Numero, x.Journal, x.Libelle, x.Debit, x.Credit, Solde = solde, x.Lettrage, x.Statut, x.EcritureId, x.Auxiliaire }; })
                        .Where(x => string.IsNullOrEmpty(journal) || x.Journal == journal)
                        .Where(x => lettrage != "lettrees" || x.Lettrage != null).Where(x => lettrage != "non" || x.Lettrage == null)
                        .Where(x => string.IsNullOrEmpty(t) || x.Libelle.ToLower().Contains(t) || (x.Numero ?? "").ToLower().Contains(t) || (x.Auxiliaire ?? "").ToLower().Contains(t))
                        .Where(x => montantMin == null || Math.Max(x.Debit, x.Credit) >= montantMin).Where(x => montantMax == null || Math.Max(x.Debit, x.Credit) <= montantMax)
                        .ToList()
                };
            }).Where(c => c.Lignes.Count > 0 || (string.IsNullOrEmpty(journal) && lettrage == null && string.IsNullOrEmpty(t) && montantMin == null && montantMax == null)).ToList()
        };
    }

    record SoldeCompte(string Code, string Libelle, NatureCompte Nature, string Rubrique, decimal Debit, decimal Credit);

    async Task<List<SoldeCompte>> Soldes(DateOnly du, DateOnly au, bool brouillard)
    {
        var mvts = await Lignes(du, au, brouillard).GroupBy(l => l.CompteId).Select(g => new { g.Key, D = g.Sum(l => l.Debit), C = g.Sum(l => l.Credit) }).ToListAsync();
        var comptes = await db.ComptesComptables.AsNoTracking().ToDictionaryAsync(c => c.Id);
        return mvts.Where(m => comptes.ContainsKey(m.Key)).Select(m => { var c = comptes[m.Key]; return new SoldeCompte(c.Code, c.Libelle, c.Nature, c.Rubrique, m.D, m.C); })
            .OrderBy(x => x.Code).ToList();
    }

    public async Task<object> Balance(DateOnly du, DateOnly au, int? niveau, bool brouillard)
    {
        await Actif();
        var s = await Soldes(du, au, brouillard);
        var noms = await db.ComptesComptables.AsNoTracking().ToDictionaryAsync(c => c.Code, c => c.Libelle);
        var lignes = (niveau is > 0 ? s.GroupBy(x => x.Code.Length > niveau ? x.Code[..niveau.Value] : x.Code)
                .Select(g => new { Code = g.Key, Libelle = noms.GetValueOrDefault(g.Key) ?? g.First().Libelle, Debit = g.Sum(x => x.Debit), Credit = g.Sum(x => x.Credit) })
            : s.Select(x => new { x.Code, x.Libelle, x.Debit, x.Credit }))
            .Select(x => new { x.Code, x.Libelle, x.Debit, x.Credit, SoldeDebiteur = Math.Max(0, x.Debit - x.Credit), SoldeCrediteur = Math.Max(0, x.Credit - x.Debit) })
            .OrderBy(x => x.Code).ToList();
        return new
        {
            Lignes = lignes,
            Totaux = new { Debit = lignes.Sum(x => x.Debit), Credit = lignes.Sum(x => x.Credit), SoldeDebiteur = lignes.Sum(x => x.SoldeDebiteur), SoldeCrediteur = lignes.Sum(x => x.SoldeCrediteur) },
            Equilibree = lignes.Sum(x => x.Debit) == lignes.Sum(x => x.Credit),
        };
    }

    /// <summary>Bilan (NC 01 / IAS 1) à une date : rubriques d'actif, de capitaux propres et de passif, résultat de l'exercice en cours inclus.</summary>
    public async Task<object> Bilan(DateOnly au, bool brouillard)
    {
        await Actif();
        var ex = await db.ExercicesComptables.AsNoTracking().Where(e => e.Debut <= au && e.Fin >= au).FirstOrDefaultAsync();
        var s = await Soldes(ex?.Debut ?? new DateOnly(au.Year, 1, 1), au, brouillard);
        var resultat = s.Where(x => x.Nature is NatureCompte.Produit or NatureCompte.Charge).Sum(x => x.Credit - x.Debit);
        // Comptes de tiers à solde inversé (client créditeur, fournisseur débiteur) : reclassés côté actif ou passif selon le solde
        var bilan = s.Where(x => x.Nature is NatureCompte.Actif or NatureCompte.Passif or NatureCompte.CapitauxPropres).ToList();
        object Rubriques(IEnumerable<(string Rubrique, string Code, string Libelle, decimal Montant)> l) => l.GroupBy(x => x.Rubrique)
            .Select(g => new { Rubrique = g.Key, Montant = g.Sum(x => x.Montant), Comptes = g.OrderBy(x => x.Code).Select(x => new { x.Code, x.Libelle, x.Montant }) })
            .OrderBy(g => g.Rubrique).ToList();
        var actif = bilan.Where(x => x.Nature == NatureCompte.Actif).Select(x => (x.Rubrique, x.Code, x.Libelle, Montant: x.Debit - x.Credit)).Where(x => x.Montant != 0).ToList();
        var passif = bilan.Where(x => x.Nature == NatureCompte.Passif).Select(x => (x.Rubrique, x.Code, x.Libelle, Montant: x.Credit - x.Debit)).Where(x => x.Montant != 0).ToList();
        var capitaux = bilan.Where(x => x.Nature == NatureCompte.CapitauxPropres).Select(x => (x.Rubrique, x.Code, x.Libelle, Montant: x.Credit - x.Debit)).Where(x => x.Montant != 0).ToList();
        capitaux.Add((capitaux.FirstOrDefault().Rubrique ?? "Capitaux propres", "", "Résultat de l'exercice en cours", resultat));
        var totalActif = actif.Sum(x => x.Montant); var totalPassif = passif.Sum(x => x.Montant) + capitaux.Sum(x => x.Montant);
        return new
        {
            Au = au, Actif = Rubriques(actif), CapitauxPropres = Rubriques(capitaux), Passif = Rubriques(passif),
            TotalActif = totalActif, TotalCapitauxPropres = capitaux.Sum(x => x.Montant), TotalPassif = passif.Sum(x => x.Montant),
            TotalCapitauxEtPassif = totalPassif, Equilibre = ComptaCalculs.A3(totalActif - totalPassif) == 0, Resultat = resultat,
        };
    }

    public async Task<object> Resultat(DateOnly du, DateOnly au, bool brouillard)
    {
        await Actif();
        var s = (await Soldes(du, au, brouillard)).Where(x => x.Nature is NatureCompte.Produit or NatureCompte.Charge).ToList();
        var rub = s.GroupBy(x => x.Rubrique).Select(g => new
        {
            Rubrique = g.Key, Montant = g.Sum(x => x.Credit - x.Debit),
            Comptes = g.Select(x => new { x.Code, x.Libelle, Montant = x.Credit - x.Debit }).Where(x => x.Montant != 0).ToList()
        }).OrderBy(g => g.Rubrique).ToList();
        var produits = s.Where(x => x.Nature == NatureCompte.Produit).Sum(x => x.Credit - x.Debit);
        var charges = s.Where(x => x.Nature == NatureCompte.Charge).Sum(x => x.Debit - x.Credit);
        return new { Du = du, Au = au, Rubriques = rub, Produits = produits, Charges = charges, Resultat = produits - charges };
    }

    /// <summary>Déclaration de TVA (Tunisie) ou de taxe générale sur les ventes (Jordanie) : collectée, déductible, à payer ou crédit.</summary>
    public async Task<object> Tva(DateOnly du, DateOnly au, bool brouillard)
    {
        await Actif();
        var k = await Comptes();
        var l = Lignes(du, au, brouillard);
        var (detailC, detailD) = await SoldesTva(l, k);
        var collectee = detailC.Sum(x => x.Montant);
        var deductible = detailD.Sum(x => x.Montant);
        var ca = await l.Where(x => db.ComptesComptables.Any(c => c.Id == x.CompteId && c.Nature == NatureCompte.Produit)
                && db.Ecritures.Any(e => e.Id == x.EcritureId && (e.Source == "FactureVente" || e.Source == "Pos"))).SumAsync(x => (decimal?)(x.Credit - x.Debit)) ?? 0;
        var solde = collectee - deductible;
        return new
        {
            Du = du, Au = au, ChiffreAffairesHt = ca, Collectee = collectee, Deductible = deductible,
            APayer = Math.Max(0, solde), Credit = Math.Max(0, -solde), CompteCollectee = k.TvaCollectee, CompteDeductible = k.TvaDeductible, Plan = k.Plan,
            DetailCollectee = detailC, DetailDeductible = detailD,
        };
    }

    public record SoldeTva(string Compte, string? Libelle, decimal Montant);

    /// <summary>Soldes des comptes de TVA collectée et déductible (comptes des paramètres, des taux et leurs sous-comptes).</summary>
    async Task<(List<SoldeTva> Collectee, List<SoldeTva> Deductible)> SoldesTva(IQueryable<LigneEcriture> l, ParametresComptables k)
    {
        var parCompte = await l.GroupBy(x => x.CompteCode).Select(g => new { Compte = g.Key, D = g.Sum(x => x.Debit), C = g.Sum(x => x.Credit) }).ToListAsync();
        var noms = await db.ComptesComptables.AsNoTracking().ToDictionaryAsync(c => c.Code, c => c.Libelle);
        var coll = await ComptesTva(true, k); var ded = await ComptesTva(false, k);
        List<SoldeTva> Filtrer(HashSet<string> prefixes, bool credit) => parCompte.Where(x => prefixes.Any(p => x.Compte.StartsWith(p)))
            .Select(x => new SoldeTva(x.Compte, noms.GetValueOrDefault(x.Compte), credit ? x.C - x.D : x.D - x.C)).Where(x => x.Montant != 0).OrderBy(x => x.Compte).ToList();
        var c = Filtrer(coll, true);
        return (c, Filtrer(ded, false).Where(x => !c.Any(y => y.Compte == x.Compte)).ToList());
    }

    /// <summary>Écriture de liquidation de la TVA du mois : solde les comptes collectée et déductible vers « à payer » ou « crédit ».</summary>
    public async Task<EcritureComptable> LiquiderTva(DateOnly du, DateOnly au)
    {
        await Actif(ActionDroit.Creer);
        var k = await Comptes();
        var cle = $"TVA:{du:yyyyMMdd}-{au:yyyyMMdd}";
        if (await db.Ecritures.AnyAsync(e => e.CleSource == cle)) throw new ErreurMetier("La TVA de cette période est déjà liquidée.");
        var (detailC, detailD) = await SoldesTva(Lignes(du, au, true), k);
        var collectee = detailC.Sum(x => x.Montant);
        var deductible = detailD.Sum(x => x.Montant);
        var lignes = new List<LigneEcriture>();
        var lib = $"Liquidation de la TVA du {du:dd/MM/yyyy} au {au:dd/MM/yyyy}";
        foreach (var x in detailC) ComptaCalculs.Ajouter(lignes, x.Compte, x.Montant, lib);
        foreach (var x in detailD) ComptaCalculs.Ajouter(lignes, x.Compte, -x.Montant, lib);
        if (lignes.Count == 0) throw new ErreurMetier("Aucune TVA à liquider sur la période.");
        var solde = collectee - deductible;
        ComptaCalculs.Ajouter(lignes, solde >= 0 ? k.TvaAPayer : k.CreditTva, -solde, lib);
        var e = await Construire("OD", au, lib, null, lignes, "LiquidationTva", null, cle);
        db.Ecritures.Add(e);
        await db.SaveChangesAsync();
        return e;
    }

    /// <summary>
    /// Clôture de l'exercice : contrôle (aucun brouillard, balance équilibrée), écriture de détermination du résultat (comptes de gestion
    /// soldés vers le résultat bénéficiaire ou déficitaire), à-nouveaux des comptes de bilan au premier jour de l'exercice suivant.
    /// </summary>
    public async Task<object> Cloturer(int id)
    {
        await Actif(ActionDroit.Modifier);
        var k = await Comptes();
        var ex = await db.ExercicesComptables.FirstOrDefaultAsync(e => e.Id == id) ?? throw new ErreurMetier("Exercice introuvable.");
        if (ex.Statut == StatutExercice.Cloture) throw new ErreurMetier("Exercice déjà clôturé.");
        if (await db.Ecritures.AnyAsync(e => e.ExerciceId == id && e.Statut == StatutEcriture.Brouillard)) throw new ErreurMetier("Validez ou supprimez d'abord les écritures en brouillard.");
        var suivant = await db.ExercicesComptables.FirstOrDefaultAsync(e => e.Debut == ex.Fin.AddDays(1))
                      ?? throw new ErreurMetier("Créez d'abord l'exercice suivant (il reçoit les à-nouveaux).");
        await using var tx = await db.Database.BeginTransactionAsync();
        var s = await Soldes(ex.Debut, ex.Fin, false);
        var gestion = s.Where(x => x.Nature is NatureCompte.Produit or NatureCompte.Charge && x.Debit != x.Credit).ToList();
        var resultat = gestion.Sum(x => x.Credit - x.Debit);
        var compteResultat = resultat >= 0 ? k.ResultatBeneficiaire : k.ResultatDeficitaire;
        if (gestion.Count > 0)
        {
            var l = new List<LigneEcriture>();
            foreach (var x in gestion) ComptaCalculs.Ajouter(l, x.Code, x.Credit - x.Debit, "Solde des comptes de gestion");
            ComptaCalculs.Ajouter(l, compteResultat, -resultat, $"Résultat de l'exercice {ex.Code}");
            var e = await Construire("OD", ex.Fin, $"Détermination du résultat de l'exercice {ex.Code}", ex.Code, l, "Cloture", ex.Id, $"CLO:{ex.Id}");
            e.Statut = StatutEcriture.Validee; e.Numero = $"OD-CLO-{ex.Code}"; e.ValideeLe = DateTime.UtcNow; e.ValideePar = acces.Login;
            db.Ecritures.Add(e);
            await db.SaveChangesAsync();
        }
        var bilan = (await Soldes(ex.Debut, ex.Fin, false)).Where(x => x.Nature is NatureCompte.Actif or NatureCompte.Passif or NatureCompte.CapitauxPropres && x.Debit != x.Credit).ToList();
        if (bilan.Count > 0)
        {
            var l = new List<LigneEcriture>();
            foreach (var x in bilan) ComptaCalculs.Ajouter(l, x.Code, x.Debit - x.Credit, $"À-nouveau {ex.Code}");
            var an = await Construire("AN", suivant.Debut, $"À-nouveaux de l'exercice {ex.Code}", ex.Code, l, "ANouveaux", ex.Id, $"AN:{ex.Id}");
            an.Statut = StatutEcriture.Validee; an.Numero = $"AN-{suivant.Code}"; an.ValideeLe = DateTime.UtcNow; an.ValideePar = acces.Login;
            db.Ecritures.Add(an);
        }
        ex.Statut = StatutExercice.Cloture; ex.ClotureLe = DateTime.UtcNow; ex.CloturePar = acces.Login;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { Resultat = resultat, Compte = compteResultat, ComptesReportes = bilan.Count };
    }

    /// <summary>Export CSV des écritures (format proche du fichier des écritures comptables : journal, date, compte, débit, crédit).</summary>
    public async Task<byte[]> Export(DateOnly du, DateOnly au)
    {
        await Actif();
        var l = await Lignes(du, au, false).Join(db.Ecritures, x => x.EcritureId, e => e.Id, (x, e) => new { e.Journal!.Code, e.Numero, e.Date, e.Reference, x.CompteCode, x.Libelle, x.Debit, x.Credit, x.Lettrage, x.TierId, x.Auxiliaire, e.ValideeLe })
            .OrderBy(x => x.Date).ThenBy(x => x.Numero).ToListAsync();
        var noms = await db.Tiers.AsNoTracking().Where(t => db.LignesEcriture.Any(l => l.TierId == t.Id)).ToDictionaryAsync(t => t.Id, t => t.NomComplet);
        var sb = new StringBuilder("JournalCode;EcritureNum;EcritureDate;CompteNum;CompAuxNum;CompAuxLib;EcritureLib;PieceRef;Debit;Credit;EcritureLet;ValidDate\n");
        string Cell(string? t) => "\"" + AnalytiqueCalculs.CelluleCsv(t).Trim('"') + "\"";
        foreach (var x in l)
            sb.Append($"{x.Code};{x.Numero};{x.Date:yyyyMMdd};{x.CompteCode};{Cell(x.Auxiliaire)};{Cell(x.TierId is { } t ? noms.GetValueOrDefault(t) : null)};{Cell(x.Libelle)};{Cell(x.Reference)};"
                + $"{x.Debit.ToString("0.000", CultureInfo.InvariantCulture)};{x.Credit.ToString("0.000", CultureInfo.InvariantCulture)};{x.Lettrage};{x.ValideeLe:yyyyMMdd}\n");
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    // ------------------------------------------------------------------ Affectation des comptes (articles, familles, tiers) et comptes auxiliaires
    async Task<List<CompteComptable>> PlanListe() => await db.ComptesComptables.AsNoTracking().ToListAsync();

    static string? Norm(string? c) => string.IsNullOrWhiteSpace(c) ? null : c.Trim().ToUpperInvariant();

    /// <summary>Familles avec leurs comptes et ceux qu'elles héritent de leurs parents.</summary>
    public async Task<object> AffectationsFamilles()
    {
        await Actif();
        var k = await Comptes();
        var f = await Familles();
        return (await db.Familles.AsNoTracking().OrderBy(x => x.Libelle).ToListAsync()).Select(x => new
        {
            x.Id, x.Code, x.Libelle, x.ParentId, x.CompteVente, x.CompteAchat,
            VenteHerite = ComptaCalculs.Herite(x.ParentId, f.ToDictionary(y => y.Key, y => (y.Value.Parent, y.Value.Vente))) ?? k.VentesMarchandises,
            AchatHerite = ComptaCalculs.Herite(x.ParentId, f.ToDictionary(y => y.Key, y => (y.Value.Parent, y.Value.Achat))) ?? k.Achats,
        });
    }

    public async Task<object> AffecterFamille(int id, AffectationArticle s)
    {
        await Actif(ActionDroit.Modifier);
        var plan = await PlanListe();
        if (ComptaCalculs.ErreurAffectation(s.CompteVente, plan, "Compte de vente", NatureCompte.Produit) is { } e1) throw new ErreurMetier(e1);
        if (ComptaCalculs.ErreurAffectation(s.CompteAchat, plan, "Compte d'achat", NatureCompte.Charge, NatureCompte.Actif) is { } e2) throw new ErreurMetier(e2);
        var f = await db.Familles.FindAsync(id) ?? throw new ErreurMetier("Famille introuvable.");
        f.CompteVente = Norm(s.CompteVente); f.CompteAchat = Norm(s.CompteAchat);
        await db.SaveChangesAsync();
        return new { f.Id, f.CompteVente, f.CompteAchat };
    }

    /// <summary>Articles avec leur compte propre et le compte effectivement utilisé (article › famille › défaut).</summary>
    public async Task<object> AffectationsArticles(string? q, int? familleId, bool sansCompte, int page)
    {
        await Actif();
        var k = await Comptes();
        var r = db.Articles.AsNoTracking().Where(a => !a.EstModele);
        if (!string.IsNullOrWhiteSpace(q)) { var t = q.Trim().ToLower(); r = r.Where(a => a.Code.ToLower().Contains(t) || a.Designation.ToLower().Contains(t)); }
        if (familleId != null) r = r.Where(a => a.FamilleId == familleId);
        if (sansCompte) r = r.Where(a => a.CompteVente == null || a.CompteAchat == null);
        var total = await r.CountAsync();
        var items = await r.OrderBy(a => a.Code).Skip((Math.Max(1, page) - 1) * 50).Take(50).ToListAsync();
        var noms = await db.Familles.AsNoTracking().ToDictionaryAsync(f => f.Id, f => f.Libelle);
        var liste = new List<object>();
        foreach (var a in items)
            liste.Add(new
            {
                a.Id, a.Code, a.Designation, a.Type, a.FamilleId, Famille = a.FamilleId is { } fid ? noms.GetValueOrDefault(fid) : null,
                a.CompteVente, a.CompteAchat, VenteEffectif = await CompteVente(a, false, k), AchatEffectif = await CompteAchat(a, k),
            });
        return new { total, items = liste };
    }

    public async Task<int> AffecterArticles(AffectationLot s)
    {
        await Actif(ActionDroit.Modifier);
        var plan = await PlanListe();
        if (ComptaCalculs.ErreurAffectation(s.CompteVente, plan, "Compte de vente", NatureCompte.Produit) is { } e1) throw new ErreurMetier(e1);
        if (ComptaCalculs.ErreurAffectation(s.CompteAchat, plan, "Compte d'achat", NatureCompte.Charge, NatureCompte.Actif) is { } e2) throw new ErreurMetier(e2);
        if (s.Ids is not { Count: > 0 }) throw new ErreurMetier("Sélectionnez au moins un article.");
        var arts = await db.Articles.Where(a => s.Ids.Contains(a.Id)).ToListAsync();
        foreach (var a in arts)
        {
            if (s.Vente) a.CompteVente = Norm(s.CompteVente);
            if (s.Achat) a.CompteAchat = Norm(s.CompteAchat);
        }
        await db.SaveChangesAsync();
        return arts.Count;
    }

    /// <summary>Clients ou fournisseurs avec compte collectif, compte auxiliaire et solde comptable.</summary>
    public async Task<object> AffectationsTiers(bool fournisseurs, string? q, int page)
    {
        await Actif();
        var k = await Comptes();
        var r = db.Tiers.AsNoTracking().Where(t => fournisseurs ? t.EstFournisseur : t.EstClient);
        if (!string.IsNullOrWhiteSpace(q)) { var x = q.Trim().ToLower(); r = r.Where(t => t.Code.ToLower().Contains(x) || t.RaisonSociale.ToLower().Contains(x) || (t.CompteAuxiliaire ?? "").ToLower().Contains(x)); }
        var total = await r.CountAsync();
        var items = await r.OrderBy(t => t.Code).Skip((Math.Max(1, page) - 1) * 50).Take(50).ToListAsync();
        var ids = items.Select(t => t.Id).ToList();
        var soldes = await db.LignesEcriture.AsNoTracking().Where(l => l.TierId != null && ids.Contains(l.TierId.Value))
            .GroupBy(l => new { l.TierId, l.CompteCode }).Select(g => new { g.Key.TierId, g.Key.CompteCode, S = g.Sum(l => l.Debit - l.Credit) }).ToListAsync();
        return new
        {
            total,
            items = items.Select(t =>
            {
                var coll = Collectif(t, !fournisseurs, k);
                return new
                {
                    t.Id, t.Code, Nom = t.NomComplet, t.CompteClient, t.CompteFournisseur, t.CompteAuxiliaire, Collectif = coll,
                    Auxiliaire = string.IsNullOrWhiteSpace(t.CompteAuxiliaire) ? t.Code : t.CompteAuxiliaire,
                    Solde = soldes.Where(x => x.TierId == t.Id && x.CompteCode.StartsWith(coll)).Sum(x => x.S),
                };
            })
        };
    }

    public async Task<object> AffecterTiers(int id, AffectationTiers s)
    {
        await Actif(ActionDroit.Modifier);
        var plan = await PlanListe();
        if (ComptaCalculs.ErreurAffectation(s.CompteClient, plan, "Compte client", NatureCompte.Actif, NatureCompte.Passif) is { } e1) throw new ErreurMetier(e1);
        if (ComptaCalculs.ErreurAffectation(s.CompteFournisseur, plan, "Compte fournisseur", NatureCompte.Passif, NatureCompte.Actif) is { } e2) throw new ErreurMetier(e2);
        var aux = Norm(s.CompteAuxiliaire);
        if (aux != null && (aux.Length > 30 || !aux.All(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' or '.'))) throw new ErreurMetier("Compte auxiliaire : 30 caractères au plus (lettres, chiffres, - _ .).");
        if (aux != null && await db.Tiers.AnyAsync(t => t.Id != id && (t.CompteAuxiliaire == aux || t.CompteAuxiliaire == null && t.Code == aux)))
            throw new ErreurMetier($"Le compte auxiliaire {aux} est déjà attribué à un autre tiers.");
        var t = await db.Tiers.FindAsync(id) ?? throw new ErreurMetier("Tiers introuvable.");
        t.CompteClient = Norm(s.CompteClient); t.CompteFournisseur = Norm(s.CompteFournisseur); t.CompteAuxiliaire = aux;
        await db.SaveChangesAsync();
        return new { t.Id, t.CompteClient, t.CompteFournisseur, t.CompteAuxiliaire };
    }

    /// <summary>
    /// Génère les comptes auxiliaires manquants : préfixe + numéro sur n chiffres (ex. C00001, F00001), ou le code du tiers ;
    /// en mode « individuel », crée en plus un sous-compte par tiers sous le collectif (ex. 4110001) et l'affecte.
    /// </summary>
    public async Task<int> GenererAuxiliaires(GenerationAuxiliaires s)
    {
        await Actif(ActionDroit.Modifier);
        var k = await Comptes();
        var tiers = await db.Tiers.Where(t => s.Fournisseurs ? t.EstFournisseur : t.EstClient).OrderBy(t => t.Code).ToListAsync();
        var pris = (await db.Tiers.AsNoTracking().Select(t => t.CompteAuxiliaire ?? t.Code).ToListAsync()).ToHashSet();
        var prefixe = (s.Prefixe ?? "").Trim().ToUpperInvariant();
        var chiffres = Math.Clamp(s.Chiffres, 3, 8);
        var n = 0; var num = 0;
        var plan = (await PlanListe()).Select(c => c.Code).ToHashSet();
        foreach (var t in tiers)
        {
            if (s.Individuel)
            {
                var collectif = s.Fournisseurs ? k.Fournisseurs : k.Clients;
                if (string.IsNullOrWhiteSpace(s.Fournisseurs ? t.CompteFournisseur : t.CompteClient))
                {
                    string code;
                    do code = collectif + (++num).ToString().PadLeft(chiffres, '0'); while (plan.Contains(code));
                    plan.Add(code);
                    db.ComptesComptables.Add(new CompteComptable
                    {
                        Code = code, Libelle = t.NomComplet.Length > 200 ? t.NomComplet[..200] : t.NomComplet,
                        Nature = s.Fournisseurs ? NatureCompte.Passif : NatureCompte.Actif,
                        Rubrique = (await db.ComptesComptables.AsNoTracking().FirstOrDefaultAsync(c => c.Code == collectif))?.Rubrique ?? "", Lettrable = true,
                    });
                    if (s.Fournisseurs) t.CompteFournisseur = code; else t.CompteClient = code;
                    n++;
                }
                continue;
            }
            if (!string.IsNullOrWhiteSpace(t.CompteAuxiliaire)) continue;
            string aux;
            if (prefixe.Length == 0) aux = t.Code;
            else do aux = prefixe + (++num).ToString().PadLeft(chiffres, '0'); while (pris.Contains(aux));
            pris.Add(aux);
            t.CompteAuxiliaire = aux; n++;
        }
        await db.SaveChangesAsync();
        return n;
    }

    /// <summary>Balance auxiliaire des clients ou des fournisseurs : mouvements et solde par tiers sur les comptes collectifs.</summary>
    public async Task<object> BalanceAuxiliaire(bool fournisseurs, DateOnly du, DateOnly au, bool brouillard, bool nonSoldes,
        int? tierId = null, string? q = null, string? collectif = null, string? sens = null, decimal? soldeMin = null, decimal? soldeMax = null)
    {
        var t0 = q?.Trim().ToLower();
        await Actif();
        var k = await Comptes();
        var collectifs = (await db.Tiers.AsNoTracking().Select(t => fournisseurs ? t.CompteFournisseur : t.CompteClient).Where(c => c != null).Distinct().ToListAsync())
            .Select(c => c!).Append(fournisseurs ? k.Fournisseurs : k.Clients).Distinct().ToList();
        var lignes = await Lignes(du, au, brouillard).Where(l => l.TierId != null)
            .Select(l => new { l.TierId, l.CompteCode, l.Debit, l.Credit }).ToListAsync();
        var g = lignes.Where(l => collectifs.Any(c => l.CompteCode.StartsWith(c))).GroupBy(l => l.TierId!.Value)
            .Select(x => new { TierId = x.Key, Debit = x.Sum(l => l.Debit), Credit = x.Sum(l => l.Credit) }).ToList();
        var ids = g.Select(x => x.TierId).ToList();
        var tiers = await db.Tiers.AsNoTracking().Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id);
        var res = g.Select(x =>
        {
            var t = tiers.GetValueOrDefault(x.TierId);
            return new
            {
                x.TierId, Code = t?.Code, Nom = t?.NomComplet, Auxiliaire = t == null ? null : string.IsNullOrWhiteSpace(t.CompteAuxiliaire) ? t.Code : t.CompteAuxiliaire,
                Collectif = Collectif(t, !fournisseurs, k), x.Debit, x.Credit,
                SoldeDebiteur = Math.Max(0, x.Debit - x.Credit), SoldeCrediteur = Math.Max(0, x.Credit - x.Debit),
            };
        }).Where(x => !nonSoldes || x.Debit != x.Credit)
            .Where(x => tierId == null || x.TierId == tierId)
            .Where(x => string.IsNullOrEmpty(t0) || (x.Nom ?? "").ToLower().Contains(t0) || (x.Auxiliaire ?? "").ToLower().Contains(t0) || (x.Code ?? "").ToLower().Contains(t0))
            .Where(x => string.IsNullOrWhiteSpace(collectif) || x.Collectif == collectif.Trim())
            .Where(x => sens switch { "debiteurs" => x.SoldeDebiteur > 0, "crediteurs" => x.SoldeCrediteur > 0, "soldes" => x.Debit == x.Credit, _ => true })
            .Where(x => soldeMin == null || Math.Abs(x.Debit - x.Credit) >= soldeMin)
            .Where(x => soldeMax == null || Math.Abs(x.Debit - x.Credit) <= soldeMax)
            .OrderBy(x => x.Auxiliaire).ToList();
        return new
        {
            Lignes = res, Collectifs = collectifs,
            Totaux = new { Debit = res.Sum(x => x.Debit), Credit = res.Sum(x => x.Credit), SoldeDebiteur = res.Sum(x => x.SoldeDebiteur), SoldeCrediteur = res.Sum(x => x.SoldeCrediteur) },
        };
    }

    public async Task<ParametresComptables> LireParametres() { await Actif(); return await Comptes(); }

    public async Task<ParametresComptables> MajParametres(ParametresComptables s)
    {
        await Actif(ActionDroit.Modifier);
        var p = await db.ParametresComptables.FirstOrDefaultAsync() ?? db.ParametresComptables.Add(new ParametresComptables()).Entity;
        var plan = await db.ComptesComptables.AsNoTracking().Select(c => c.Code).ToListAsync();
        foreach (var prop in typeof(ParametresComptables).GetProperties().Where(x => x.PropertyType == typeof(string) && x.Name != nameof(ParametresComptables.Plan)))
        {
            var v = ((string?)prop.GetValue(s))?.Trim();
            if (string.IsNullOrEmpty(v)) throw new ErreurMetier($"Compte manquant : {prop.Name}.");
            if (!plan.Any(c => v.StartsWith(c))) throw new ErreurMetier($"{prop.Name} : le compte {v} n'appartient à aucune classe du plan.");
            prop.SetValue(p, v);
        }
        await db.SaveChangesAsync();
        return p;
    }
}
