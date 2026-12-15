using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record CalculPaie(int Annee, int Mois, List<int>? EmployeIds);
public record ValidationPaie(int Annee, int Mois, List<int>? Ids);
public record PaiementPaie(List<int> Ids, DateOnly Date, bool Paye = true);
public record SimulationPaie(string? Sens, decimal Brut, decimal Net, bool ChefDeFamille, int Enfants, int Etudiants, int Handicapes, int Parents, string? TypeContrat,
    decimal Primes, decimal PrimesNonSoumises, decimal PrimeExceptionnelle, decimal Retenues, decimal? TauxAccidentTravail, int HeuresHebdomadaires = 48,
    decimal ExonerationsSupplementaires = 0);

/// <summary>Paie (Jordanie ou Tunisie selon les paramètres) : paramètres, rubriques, éléments fixes et variables, prêts, bulletins, clôture, états et déclarations.</summary>
[ApiController]
[Route("api/rh/paie")]
[Module(Modules.RhPaie)]
public class PaieController(ErpDbContext db, PaieService paie, RhService rh) : ControllerBase
{
    string Login => User.Identity?.Name ?? "";

    // ------------------------------------------------------------------ Paramètres et rubriques
    [HttpGet("parametres")]
    public async Task<ParametresPaie> Parametres() => await paie.Parametres();

    [HttpPut("parametres"), Droit(ActionDroit.Modifier)]
    public async Task<ParametresPaie> EnregistrerParametres(ParametresPaie s)
    {
        var bareme = PaieTunisie.Bareme(s.BaremeIrpp);
        if (bareme.Count < 2 || bareme.Any(t => t.Taux is < 0 or > 100)) throw new ErreurMetier("Barème de l'impôt invalide : « seuil:taux » séparés par « ; », ex. 0:5;5000:10;10000:15.");
        if (s.JoursMois <= 0) throw new ErreurMetier("Jours ouvrables du mois invalides.");
        s.BaremeIrpp = string.Join(";", bareme.Select(t => $"{t.Seuil.ToString(System.Globalization.CultureInfo.InvariantCulture)}:{t.Taux.ToString(System.Globalization.CultureInfo.InvariantCulture)}"));
        var p = await db.ParametresPaie.FirstOrDefaultAsync();
        if (p == null) { s.Id = 0; db.ParametresPaie.Add(s); p = s; }
        else { s.Id = p.Id; db.Entry(p).CurrentValues.SetValues(s); }
        await db.SaveChangesAsync();
        return p;
    }

    /// <summary>Simulation brut → net, ou net → brut (salaire de base brut nécessaire pour un net donné), avec tous les critères de paie.</summary>
    [HttpPost("simuler")]
    public async Task<object> Simuler(SimulationPaie s)
    {
        var p = await paie.Parametres();
        var enfants = Enumerable.Range(0, Math.Clamp(s.Enfants, 0, 30)).Select(_ => new EnfantCalcul())
            .Concat(Enumerable.Range(0, Math.Clamp(s.Etudiants, 0, 30)).Select(_ => new EnfantCalcul(true)))
            .Concat(Enumerable.Range(0, Math.Clamp(s.Handicapes, 0, 30)).Select(_ => new EnfantCalcul(false, true))).ToList();
        var rhp = await rh.Parametres();
        var situation = new SituationPaie(s.ChefDeFamille, enfants, Math.Clamp(s.Parents, 0, 4), s.TypeContrat, s.TauxAccidentTravail ?? rhp.TauxAccidentTravail,
            ExonerationsSupplementaires: s.ExonerationsSupplementaires);
        List<ElementCalcul> autres = [];
        if (s.Primes != 0) autres.Add(new("PR", "Primes et indemnités soumises", TypeRubrique.Gain, s.Primes, true, true));
        if (s.PrimeExceptionnelle != 0) autres.Add(new("EXC", "Prime exceptionnelle", TypeRubrique.Gain, s.PrimeExceptionnelle, true, true, Exceptionnelle: true));
        if (s.PrimesNonSoumises != 0) autres.Add(new("NS", "Indemnités non soumises", TypeRubrique.Gain, s.PrimesNonSoumises, false, false));
        if (s.Retenues != 0) autres.Add(new("RET", "Retenues sur le net", TypeRubrique.Retenue, s.Retenues, false, false));
        decimal @base; ResultatPaie r;
        if (s.Sens == "netVersBrut")
        {
            if (s.Net <= 0) throw new ErreurMetier("Indiquez le net à payer souhaité.");
            if (s.Net > 10_000_000) throw new ErreurMetier("Net trop élevé.");
            (@base, r) = MoteurPaie.BrutPourNet(p, situation, s.Net, autres);
        }
        else
        {
            @base = s.Brut;
            r = MoteurPaie.Calculer(p, situation, [new("SB", "Salaire de base", TypeRubrique.Gain, s.Brut, true, true), .. autres]);
        }
        var smig = s.HeuresHebdomadaires < 48 ? p.SmigMensuel40 : p.SmigMensuel48;
        var stage = s.TypeContrat is "Sivp" or "Stage" or "Apprentissage";
        return new
        {
            SalaireBase = @base, Resultat = r, Smig = smig,
            Alerte = !stage && @base < smig ? (MoteurPaie.Jordanie(p) ? $"Salaire de base inférieur au salaire minimum ({smig:0.000} JOD)." : $"Salaire de base inférieur au SMIG ({smig:0.000} pour un régime de {s.HeuresHebdomadaires} h).") : null,
            TauxPrelevement = r.Brut > 0 ? Math.Round((r.CnssSalarie + r.Irpp + r.Css) / r.Brut * 100, 2) : 0,
        };
    }

    [HttpGet("rubriques"), LectureLibre]
    public async Task<List<RubriquePaie>> Rubriques() => await db.RubriquesPaie.AsNoTracking().OrderBy(r => r.Ordre).ThenBy(r => r.Code).ToListAsync();

    [HttpPost("rubriques"), Droit(ActionDroit.Creer)]
    public async Task<RubriquePaie> CreerRubrique(RubriquePaie s) => await EnregistrerRubrique(null, s);

    [HttpPut("rubriques/{id:int}"), Droit(ActionDroit.Modifier)]
    public async Task<RubriquePaie> ModifierRubrique(int id, RubriquePaie s) => await EnregistrerRubrique(id, s);

    async Task<RubriquePaie> EnregistrerRubrique(int? id, RubriquePaie s)
    {
        if (string.IsNullOrWhiteSpace(s.Code) || string.IsNullOrWhiteSpace(s.Libelle)) throw new ErreurMetier("Code et libellé obligatoires.");
        s.Code = s.Code.Trim().ToUpperInvariant();
        if (s.Type == TypeRubrique.Cotisation) throw new ErreurMetier("Les cotisations sont calculées automatiquement.");
        if (new[] { "SB", "ABSJ", "HS", "NUIT", "CNSS", "AT", "IRPP", "CSS", "TFP", "FOPROLOS", "AVANCE", "PRET", "ARR" }.Contains(s.Code))
            throw new ErreurMetier($"Le code {s.Code} est réservé au calcul.");
        if (await db.RubriquesPaie.AnyAsync(r => r.Code == s.Code && r.Id != (id ?? 0))) throw new ErreurMetier($"Le code {s.Code} existe déjà.");
        if (s.Type == TypeRubrique.Retenue) { s.SoumisCnss = false; s.SoumisIrpp = false; s.Exceptionnelle = false; }
        if (id == null) { s.Id = 0; db.RubriquesPaie.Add(s); await db.SaveChangesAsync(); return s; }
        var r = await db.RubriquesPaie.FindAsync(id) ?? throw new ErreurMetier("Rubrique introuvable.");
        s.Id = r.Id;
        db.Entry(r).CurrentValues.SetValues(s);
        await db.SaveChangesAsync();
        return r;
    }

    [HttpDelete("rubriques/{id:int}"), Droit(ActionDroit.Supprimer)]
    public async Task<IActionResult> SupprimerRubrique(int id)
    {
        if (await db.ElementsFixesPaie.AnyAsync(x => x.RubriqueId == id) || await db.ElementsVariablesPaie.AnyAsync(x => x.RubriqueId == id))
            throw new ErreurMetier("Rubrique utilisée par des éléments de paie : désactivez-la plutôt.");
        db.RubriquesPaie.Remove(await db.RubriquesPaie.FindAsync(id) ?? throw new ErreurMetier("Rubrique introuvable."));
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ------------------------------------------------------------------ Éléments fixes, variables, prêts
    [HttpGet("elements-fixes")]
    public async Task<object> ElementsFixes(int? employeId) => await db.ElementsFixesPaie.AsNoTracking().Include(x => x.Rubrique)
        .Where(x => employeId == null || x.EmployeId == employeId).OrderBy(x => x.EmployeId).ThenBy(x => x.Rubrique!.Ordre)
        .Select(x => new { x.Id, x.EmployeId, Employe = db.Employes.Where(e => e.Id == x.EmployeId).Select(e => e.Prenom + " " + e.Nom).FirstOrDefault(),
            x.RubriqueId, Rubrique = x.Rubrique!.Libelle, x.Rubrique.Type, x.Rubrique.Mode, x.Montant, x.Quantite, x.Du, x.Au, x.Note }).ToListAsync();

    [HttpPost("elements-fixes"), Droit(ActionDroit.Creer)]
    public async Task<ElementFixePaie> AjouterFixe(ElementFixePaie s)
    {
        await Verifier(s.EmployeId, s.RubriqueId);
        if (s.Du != null && s.Au != null && s.Au < s.Du) throw new ErreurMetier("Période invalide.");
        s.Id = 0; s.Rubrique = null;
        db.ElementsFixesPaie.Add(s);
        await db.SaveChangesAsync();
        return s;
    }

    [HttpPut("elements-fixes/{id:int}"), Droit(ActionDroit.Modifier)]
    public async Task<ElementFixePaie> ModifierFixe(int id, ElementFixePaie s)
    {
        var x = await db.ElementsFixesPaie.FindAsync(id) ?? throw new ErreurMetier("Élément introuvable.");
        await Verifier(x.EmployeId, s.RubriqueId);
        x.RubriqueId = s.RubriqueId; x.Montant = s.Montant; x.Quantite = s.Quantite; x.Du = s.Du; x.Au = s.Au; x.Note = s.Note;
        await db.SaveChangesAsync();
        return x;
    }

    [HttpDelete("elements-fixes/{id:int}"), Droit(ActionDroit.Supprimer)]
    public async Task<IActionResult> SupprimerFixe(int id)
    {
        db.ElementsFixesPaie.Remove(await db.ElementsFixesPaie.FindAsync(id) ?? throw new ErreurMetier("Élément introuvable."));
        await db.SaveChangesAsync();
        return NoContent();
    }

    async Task Verifier(int employeId, int rubriqueId)
    {
        if (!await db.Employes.AnyAsync(e => e.Id == employeId)) throw new ErreurMetier("Employé introuvable.");
        if (!await db.RubriquesPaie.AnyAsync(r => r.Id == rubriqueId)) throw new ErreurMetier("Rubrique introuvable.");
    }

    [HttpGet("variables")]
    public async Task<object> Variables(int annee, int mois, int? employeId) => await db.ElementsVariablesPaie.AsNoTracking().Include(x => x.Rubrique)
        .Where(x => x.Annee == annee && x.Mois == mois && (employeId == null || x.EmployeId == employeId)).OrderBy(x => x.EmployeId)
        .Select(x => new { x.Id, x.EmployeId, Employe = db.Employes.Where(e => e.Id == x.EmployeId).Select(e => e.Prenom + " " + e.Nom).FirstOrDefault(),
            x.RubriqueId, Rubrique = x.Rubrique!.Libelle, x.Rubrique.Type, x.Rubrique.Mode, x.Montant, x.Quantite, x.Note, x.Utilisateur }).ToListAsync();

    [HttpPost("variables"), Droit(ActionDroit.Creer)]
    public async Task<ElementVariablePaie> AjouterVariable(ElementVariablePaie s)
    {
        await Verifier(s.EmployeId, s.RubriqueId);
        var periode = await db.PeriodesPaie.AsNoTracking().FirstOrDefaultAsync(p => p.Annee == s.Annee && p.Mois == s.Mois);
        if (periode?.Statut == StatutPeriodePaie.Cloturee) throw new ErreurMetier("Période de paie clôturée.");
        if (await db.BulletinsPaie.AnyAsync(b => b.Annee == s.Annee && b.Mois == s.Mois && b.EmployeId == s.EmployeId && b.Statut == StatutBulletin.Valide))
            throw new ErreurMetier("Le bulletin de ce mois est validé : annulez la validation pour ajouter un élément.");
        s.Id = 0; s.Rubrique = null; s.Utilisateur = Login;
        db.ElementsVariablesPaie.Add(s);
        await db.SaveChangesAsync();
        return s;
    }

    /// <summary>
    /// Saisie groupée d'un élément variable pour tous les employés du mois (ou d'un service, ou d'une sélection) : prime de 13e, 14e,
    /// 15e mois… en nombre de mois de salaire de base, en % du salaire de base ou en montant fixe, au prorata du temps de présence
    /// sur l'année si demandé. Avec Simulation, rend le détail sans rien enregistrer.
    /// </summary>
    [HttpPost("variables/groupe"), Droit(ActionDroit.Creer)]
    public async Task<object> AjouterGroupe(SaisieGroupee g)
    {
        await paie.VerifierActif();
        if (g.Mois is < 1 or > 12) throw new ErreurMetier("Mois invalide.");
        if (await db.PeriodesPaie.AnyAsync(p => p.Annee == g.Annee && p.Mois == g.Mois && p.Statut == StatutPeriodePaie.Cloturee)) throw new ErreurMetier("Période de paie clôturée.");
        if (g.Valeur <= 0) throw new ErreurMetier("Indiquez une valeur positive.");
        RubriquePaie? rub;
        if (!string.IsNullOrWhiteSpace(g.Prime))
        {
            var n = int.TryParse(g.Prime, out var x) && x is >= 13 and <= 20 ? x : throw new ErreurMetier("Prime invalide (13 à 20).");
            var code = $"{n}M";
            rub = await db.RubriquesPaie.FirstOrDefaultAsync(r => r.Code == code);
            if (rub == null && !g.Simulation)
            {
                rub = new RubriquePaie { Code = code, Libelle = n == 13 ? "Prime de fin d'année / 13e mois" : $"Prime de {n}e mois", Type = TypeRubrique.Gain,
                    Mode = ModeRubrique.Montant, Exceptionnelle = true, Ordre = 400 + n - 13 };
                db.RubriquesPaie.Add(rub);
                await db.SaveChangesAsync();
            }
            rub ??= new RubriquePaie { Code = code, Libelle = $"Prime de {n}e mois", Type = TypeRubrique.Gain, Mode = ModeRubrique.Montant };
        }
        else rub = await db.RubriquesPaie.FirstOrDefaultAsync(r => r.Id == g.RubriqueId) ?? throw new ErreurMetier("Choisissez la rubrique.");
        if (g.Calcul != "Montant" && rub.Mode != ModeRubrique.Montant)
            throw new ErreurMetier("Cette rubrique se calcule elle-même (taux ou quantité) : choisissez le calcul « Montant » ou une rubrique en montant.");

        var debut = new DateOnly(g.Annee, g.Mois, 1); var fin = debut.AddMonths(1).AddDays(-1);
        var q = db.Employes.AsNoTracking().Where(e => e.DateEmbauche <= fin && (e.DateSortie == null ? e.Statut != StatutEmploye.Sorti : e.DateSortie >= debut));
        if (g.ServiceId != null) q = q.Where(e => e.ServiceId == g.ServiceId);
        if (g.EmployeIds is { Count: > 0 }) q = q.Where(e => g.EmployeIds.Contains(e.Id));
        var employes = await q.OrderBy(e => e.Nom).ThenBy(e => e.Prenom).ToListAsync();
        if (employes.Count == 0) throw new ErreurMetier("Aucun employé présent ce mois-ci pour ce choix.");
        var ids = employes.Select(e => e.Id).ToList();
        var contrats = (await db.ContratsTravail.AsNoTracking().Where(c => ids.Contains(c.EmployeId) && c.Statut != StatutContrat.Brouillon && c.DateDebut <= fin).ToListAsync())
            .GroupBy(c => c.EmployeId).ToDictionary(x => x.Key, x => x.OrderByDescending(c => c.DateDebut).First());
        var hist = (await db.HistoriquesSalaire.AsNoTracking().Where(h => ids.Contains(h.EmployeId)).ToListAsync())
            .GroupBy(h => h.EmployeId).ToDictionary(x => x.Key, x => x.OrderBy(h => h.DateEffet).ToList());
        var valides = (await db.BulletinsPaie.AsNoTracking().Where(b => b.Annee == g.Annee && b.Mois == g.Mois && ids.Contains(b.EmployeId) && b.Statut != StatutBulletin.Brouillon)
            .Select(b => b.EmployeId).ToListAsync()).ToHashSet();
        var deja = (await db.ElementsVariablesPaie.AsNoTracking().Where(v => v.Annee == g.Annee && v.Mois == g.Mois && v.RubriqueId == rub.Id && rub.Id > 0 && ids.Contains(v.EmployeId))
            .Select(v => v.EmployeId).ToListAsync()).ToHashSet();
        var p = await paie.Parametres();
        var rhp = await db.ParametresRh.AsNoTracking().FirstOrDefaultAsync();
        var ayants = g.Calcul == "MoisSalaireNet"
            ? (await db.AyantsDroit.AsNoTracking().Where(a => ids.Contains(a.EmployeId) && a.ACharge).ToListAsync()).GroupBy(a => a.EmployeId).ToDictionary(x => x.Key, x => x.ToList())
            : [];
        // Période de référence du prorata : l'année civile du mois choisi (ou les 12 mois finissant ce mois-ci)
        var refDebut = g.Reference == "12mois" ? fin.AddMonths(-12).AddDays(1) : new DateOnly(g.Annee, 1, 1);
        var refFin = g.Reference == "12mois" ? fin : new DateOnly(g.Annee, 12, 31);
        var jours = refFin.DayNumber - refDebut.DayNumber + 1;
        var lignes = new List<object>();
        int crees = 0, remplaces = 0, ignores = 0;
        decimal total = 0;
        foreach (var e in employes)
        {
            var sv = PaieService.SalaireAu(e, contrats.GetValueOrDefault(e.Id), hist.GetValueOrDefault(e.Id) ?? [], fin);
            var hebdo = contrats.GetValueOrDefault(e.Id)?.HeuresHebdomadaires is > 0 ? contrats[e.Id].HeuresHebdomadaires : rhp?.HeuresHebdomadaires ?? 48;
            var mensuel = sv.Type switch
            {
                "Journalier" => sv.Salaire * p.JoursMois,
                "Horaire" => (sv.TauxHoraire > 0 ? sv.TauxHoraire : sv.Salaire) * hebdo * 52m / 12m,
                _ => sv.Salaire,
            };
            var de = e.DateEmbauche > refDebut ? e.DateEmbauche : refDebut;
            var a = e.DateSortie != null && e.DateSortie < refFin ? e.DateSortie.Value : refFin;
            var fraction = !g.Prorata ? 1m : a < de ? 0m : Math.Round((decimal)(a.DayNumber - de.DayNumber + 1) / jours, 4);
            decimal? netMensuel = null, netPrime = null;
            decimal montant;
            if (g.Calcul == "MoisSalaireNet")
            {
                // Prime brute telle que le salarié touche en plus N mois de son salaire net (salaire de base seul, sa situation familiale)
                var sit = PaieService.Situation(p, e, contrats.GetValueOrDefault(e.Id), ayants.GetValueOrDefault(e.Id) ?? [], rhp?.TauxAccidentTravail ?? 0, fin);
                List<ElementCalcul> baseEl = [new("SB", "Salaire de base", TypeRubrique.Gain, Montant.A3(mensuel), true, true)];
                netMensuel = PaieService.CalculerPaie(p, sit, baseEl).NetAPayer;
                netPrime = Montant.A3(netMensuel.Value * g.Valeur * fraction);
                montant = PrimeNette.BrutPour(els => PaieService.CalculerPaie(p, sit, els), baseEl, netPrime.Value, rub.Libelle);
            }
            else
            {
                var brut = g.Calcul switch { "MoisSalaire" => mensuel * g.Valeur, "PourcentageBase" => mensuel * g.Valeur / 100m, _ => g.Valeur };
                montant = Montant.A3(brut * fraction);
            }
            var statut = valides.Contains(e.Id) ? "Bulletin validé : ignoré" : deja.Contains(e.Id) ? (g.Remplacer ? "Remplacé" : "Déjà saisi : ignoré") : montant <= 0 ? "Montant nul : ignoré" : "Ajouté";
            lignes.Add(new { e.Id, e.Matricule, Employe = e.Prenom + " " + e.Nom, Salaire = Montant.A3(mensuel), Type = sv.Type, Fraction = fraction, NetMensuel = netMensuel, NetPrime = netPrime, Montant = montant, Statut = statut });
            if (!statut.EndsWith("ignoré")) total += montant;
            if (g.Simulation || statut.EndsWith("ignoré")) { if (statut.EndsWith("ignoré")) ignores++; continue; }
            if (statut == "Remplacé")
            {
                await db.ElementsVariablesPaie.Where(v => v.Annee == g.Annee && v.Mois == g.Mois && v.RubriqueId == rub.Id && v.EmployeId == e.Id).ExecuteDeleteAsync();
                remplaces++;
            }
            else crees++;
            db.ElementsVariablesPaie.Add(new ElementVariablePaie
            {
                EmployeId = e.Id, Annee = g.Annee, Mois = g.Mois, RubriqueId = rub.Id, Montant = montant, Utilisateur = Login,
                Note = g.Note ?? (g.Calcul == "MoisSalaire" ? $"{g.Valeur:0.##} mois de salaire{(g.Prorata && fraction < 1 ? $" × {fraction:0.####} (prorata)" : "")}"
                    : g.Calcul == "MoisSalaireNet" ? $"{g.Valeur:0.##} mois de salaire net ({netPrime:0.000} net){(g.Prorata && fraction < 1 ? $", prorata {fraction:0.####}" : "")}" : null),
            });
        }
        if (!g.Simulation)
        {
            await db.SaveChangesAsync();
            // Bulletins du mois déjà calculés (brouillons) : recalculés avec la prime
            var brouillons = await db.BulletinsPaie.AsNoTracking().Where(b => b.Annee == g.Annee && b.Mois == g.Mois && ids.Contains(b.EmployeId) && b.Statut == StatutBulletin.Brouillon)
                .Select(b => b.EmployeId).ToListAsync();
            if (brouillons.Count > 0) await paie.Calculer(g.Annee, g.Mois, brouillons, Login);
        }
        return new { Rubrique = rub.Libelle, Lignes = lignes, Total = total, Crees = crees, Remplaces = remplaces, Ignores = ignores };
    }

    /// <summary>Éléments modifiables : bulletin du mois non validé et période non clôturée. Rend les éléments et les employés dont le bulletin est figé.</summary>
    async Task<(List<ElementVariablePaie> Ok, int Figes)> Modifiables(List<int> ids)
    {
        var l = await db.ElementsVariablesPaie.Where(v => ids.Contains(v.Id)).ToListAsync();
        var res = new List<ElementVariablePaie>(); var figes = 0;
        foreach (var g in l.GroupBy(v => (v.Annee, v.Mois)))
        {
            if (await db.PeriodesPaie.AnyAsync(p => p.Annee == g.Key.Annee && p.Mois == g.Key.Mois && p.Statut == StatutPeriodePaie.Cloturee)) { figes += g.Count(); continue; }
            var emp = g.Select(v => v.EmployeId).Distinct().ToList();
            var valides = (await db.BulletinsPaie.Where(b => b.Annee == g.Key.Annee && b.Mois == g.Key.Mois && emp.Contains(b.EmployeId) && b.Statut != StatutBulletin.Brouillon)
                .Select(b => b.EmployeId).ToListAsync()).ToHashSet();
            foreach (var v in g) if (valides.Contains(v.EmployeId)) figes++; else res.Add(v);
        }
        return (res, figes);
    }

    async Task RecalculerApres(List<ElementVariablePaie> l)
    {
        foreach (var g in l.GroupBy(v => (v.Annee, v.Mois)))
        {
            var emp = g.Select(v => v.EmployeId).Distinct().ToList();
            var brouillons = await db.BulletinsPaie.AsNoTracking().Where(b => b.Annee == g.Key.Annee && b.Mois == g.Key.Mois && emp.Contains(b.EmployeId) && b.Statut == StatutBulletin.Brouillon)
                .Select(b => b.EmployeId).ToListAsync();
            if (brouillons.Count > 0) await paie.Calculer(g.Key.Annee, g.Key.Mois, brouillons, Login);
        }
    }

    /// <summary>Modifie un élément variable (montant, quantité, note).</summary>
    [HttpPut("variables/{id:int}"), Droit(ActionDroit.Modifier)]
    public async Task<object> ModifierVariable(int id, ElementVariablePaie s)
    {
        var (ok, figes) = await Modifiables([id]);
        if (ok.Count == 0) throw new ErreurMetier(figes > 0 ? "Le bulletin de ce mois est validé (ou la période clôturée) : annulez la validation pour modifier." : "Élément introuvable.");
        var v = ok[0];
        if (s.RubriqueId > 0 && s.RubriqueId != v.RubriqueId) { await Verifier(v.EmployeId, s.RubriqueId); v.RubriqueId = s.RubriqueId; }
        v.Montant = s.Montant; v.Quantite = s.Quantite; v.Note = s.Note; v.Utilisateur = Login;
        await db.SaveChangesAsync();
        await RecalculerApres(ok);
        return new { v.Id };
    }

    /// <summary>
    /// Modification par lot des éléments choisis : nouveau montant, montant multiplié par un coefficient (ex. 0,5 pour un demi-mois),
    /// ou nouvelle note. Les éléments des bulletins validés sont laissés tels quels.
    /// </summary>
    [HttpPost("variables/modifier"), Droit(ActionDroit.Modifier)]
    public async Task<object> ModifierVariables(ModificationVariables m)
    {
        if (m.Ids.Count == 0) throw new ErreurMetier("Aucun élément choisi.");
        if (m.Montant is < 0 || m.Coefficient is <= 0) throw new ErreurMetier("Valeur invalide.");
        var (ok, figes) = await Modifiables(m.Ids);
        foreach (var v in ok)
        {
            if (m.Montant != null) v.Montant = Montant.A3(m.Montant.Value);
            else if (m.Coefficient != null) v.Montant = Montant.A3(v.Montant * m.Coefficient.Value);
            if (m.Note != null) v.Note = m.Note == "" ? null : m.Note;
            v.Utilisateur = Login;
        }
        await db.SaveChangesAsync();
        await RecalculerApres(ok);
        return new { Modifies = ok.Count, Figes = figes };
    }

    /// <summary>Suppression par lot (sélection ou tous les éléments du mois affichés). Les bulletins concernés en brouillon sont recalculés.</summary>
    [HttpPost("variables/supprimer"), Droit(ActionDroit.Supprimer)]
    public async Task<object> SupprimerVariables(ModificationVariables m)
    {
        if (m.Ids.Count == 0) throw new ErreurMetier("Aucun élément choisi.");
        var (ok, figes) = await Modifiables(m.Ids);
        db.ElementsVariablesPaie.RemoveRange(ok);
        await db.SaveChangesAsync();
        await RecalculerApres(ok);
        return new { Supprimes = ok.Count, Figes = figes };
    }

    [HttpDelete("variables/{id:int}"), Droit(ActionDroit.Supprimer)]
    public async Task<IActionResult> SupprimerVariable(int id)
    {
        var v = await db.ElementsVariablesPaie.FindAsync(id) ?? throw new ErreurMetier("Élément introuvable.");
        if (await db.BulletinsPaie.AnyAsync(b => b.Annee == v.Annee && b.Mois == v.Mois && b.EmployeId == v.EmployeId && b.Statut == StatutBulletin.Valide))
            throw new ErreurMetier("Le bulletin de ce mois est validé.");
        db.ElementsVariablesPaie.Remove(v);
        await db.SaveChangesAsync();
        await RecalculerApres([v]);
        return NoContent();
    }

    [HttpGet("prets")]
    public async Task<object> Prets(int? employeId, bool tous = false) => await db.PretsSalaries.AsNoTracking().Include(x => x.Employe)
        .Where(x => (employeId == null || x.EmployeId == employeId) && (tous || !x.Solde)).OrderByDescending(x => x.Date)
        .Select(x => new { x.Id, x.EmployeId, Employe = x.Employe!.Prenom + " " + x.Employe.Nom, x.Employe.Matricule, x.Type, x.Date, x.Montant, x.Mensualite,
            x.DebutRetenue, x.Rembourse, Reste = x.Montant - x.Rembourse, x.Motif, x.Solde, x.MoisReportes, x.Utilisateur, x.VerseLe, x.ModeVersement,
            Ordre = db.OrdresPaiement.Where(o => o.PretSalarieId == x.Id && o.Statut != StatutOrdrePaiement.Annule).OrderByDescending(o => o.Id)
                .Select(o => new { o.Id, o.Numero, o.Statut, o.Mode, o.MotifRejet }).FirstOrDefault() }).ToListAsync();

    [HttpPost("prets"), Droit(ActionDroit.Creer)]
    public async Task<PretSalarie> AjouterPret(PretSalarie s)
    {
        if (!await db.Employes.AnyAsync(e => e.Id == s.EmployeId)) throw new ErreurMetier("Employé introuvable.");
        if (s.Montant <= 0 || s.Mensualite <= 0) throw new ErreurMetier("Montant et mensualité positifs.");
        if (s.Mensualite > s.Montant) s.Mensualite = s.Montant;
        if (s.DebutRetenue == 0) s.DebutRetenue = s.Date.Year * 100 + s.Date.Month;
        s.Id = 0; s.Employe = null; s.Rembourse = 0; s.Solde = false; s.Utilisateur = Login; s.CreeLe = DateTime.UtcNow;
        db.PretsSalaries.Add(s);
        await db.SaveChangesAsync();
        return s;
    }

    [HttpPut("prets/{id:int}"), Droit(ActionDroit.Modifier)]
    public async Task<PretSalarie> ModifierPret(int id, PretSalarie s)
    {
        var p = await db.PretsSalaries.FindAsync(id) ?? throw new ErreurMetier("Prêt introuvable.");
        if (s.Mensualite <= 0 || s.Montant < p.Rembourse) throw new ErreurMetier("Montant inférieur au déjà remboursé ou mensualité nulle.");
        p.Montant = s.Montant; p.Mensualite = s.Mensualite; p.DebutRetenue = s.DebutRetenue; p.Motif = s.Motif; p.Solde = s.Solde || p.Rembourse >= s.Montant;
        p.MoisReportes = string.Join(",", (s.MoisReportes ?? "").Split(',', ';', ' ').Select(x => x.Trim()).Where(x => int.TryParse(x, out var c) && c % 100 is >= 1 and <= 12).Distinct().OrderBy(x => x));
        if (p.MoisReportes == "") p.MoisReportes = null;
        await db.SaveChangesAsync();
        await paie.RecalculerBrouillons(p.EmployeId, new DateOnly(p.DebutRetenue / 100, Math.Clamp(p.DebutRetenue % 100, 1, 12), 1), DateOnly.FromDateTime(DateTime.Today).AddMonths(2), Login);
        return p;
    }

    [HttpDelete("prets/{id:int}"), Droit(ActionDroit.Supprimer)]
    public async Task<IActionResult> SupprimerPret(int id)
    {
        if (await db.LignesBulletin.AnyAsync(l => l.PretSalarieId == id)) throw new ErreurMetier("Des retenues ont déjà été faites : soldez le prêt plutôt que de le supprimer.");
        if (await db.OrdresPaiement.AnyAsync(o => o.PretSalarieId == id && (o.Statut == StatutOrdrePaiement.APayer || o.Statut == StatutOrdrePaiement.Paye)))
            throw new ErreurMetier("Un ordre de paiement est lié à cette avance : annulez-le (ou son paiement) d'abord.");
        db.PretsSalaries.Remove(await db.PretsSalaries.FindAsync(id) ?? throw new ErreurMetier("Prêt introuvable."));
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ------------------------------------------------------------------ Périodes et bulletins
    [HttpGet("periodes")]
    public async Task<object> Periodes() => await db.PeriodesPaie.AsNoTracking().OrderByDescending(p => p.Annee).ThenByDescending(p => p.Mois).Take(36)
        .Select(p => new { p.Id, p.Annee, p.Mois, p.Statut, p.DatePaiement, p.ClotureLe, p.CloturePar,
            Nb = db.BulletinsPaie.Count(b => b.PeriodePaieId == p.Id), Net = db.BulletinsPaie.Where(b => b.PeriodePaieId == p.Id).Sum(b => (decimal?)b.NetAPayer) ?? 0,
            Cout = db.BulletinsPaie.Where(b => b.PeriodePaieId == p.Id).Sum(b => (decimal?)b.CoutEmployeur) ?? 0 }).ToListAsync();

    [HttpGet("bulletins")]
    public async Task<object> Bulletins(int annee, int mois, int? serviceId, string? q)
    {
        var periode = await db.PeriodesPaie.AsNoTracking().FirstOrDefaultAsync(p => p.Annee == annee && p.Mois == mois);
        var r = db.BulletinsPaie.AsNoTracking().Where(b => b.Annee == annee && b.Mois == mois);
        if (serviceId != null) r = r.Where(b => db.Employes.Any(e => e.Id == b.EmployeId && e.ServiceId == serviceId));
        if (!string.IsNullOrWhiteSpace(q)) { var t = q.Trim().ToLower(); r = r.Where(b => b.NomComplet.ToLower().Contains(t) || b.Matricule.ToLower().Contains(t)); }
        var lignes = await r.OrderBy(b => b.Service).ThenBy(b => b.NomComplet).Select(b => new
        {
            b.Id, b.Numero, b.EmployeId, b.Matricule, b.NomComplet, b.Service, b.Fonction, b.TypeContrat, b.Statut, b.JoursTravailles, b.JoursAbsence, b.HeuresSup,
            b.Brut, b.CnssSalarie, b.NetImposable, b.Irpp, b.Css, b.AutresRetenues, b.NetAPayer, b.CnssPatronal, b.AccidentTravail, b.Tfp, b.Foprolos, b.CoutEmployeur,
            b.Paye, b.PayeLe, b.ModePaiement, b.Note,
            Ordre = db.OrdresPaiement.Where(o => o.BulletinPaieId == b.Id && o.Statut != StatutOrdrePaiement.Annule).OrderByDescending(o => o.Id)
                .Select(o => new { o.Id, o.Numero, o.Statut, o.Mode, o.MotifRejet }).FirstOrDefault(),
        }).ToListAsync();
        // Employés actifs sans bulletin
        var du = new DateOnly(annee, mois, 1); var au = du.AddMonths(1).AddDays(-1);
        var avec = lignes.Select(l => l.EmployeId).ToList();
        var sans = await db.Employes.AsNoTracking().Where(e => e.DateEmbauche <= au && (e.DateSortie == null || e.DateSortie >= du) && !avec.Contains(e.Id)
            && (serviceId == null || e.ServiceId == serviceId)).Select(e => new { e.Id, e.Matricule, Nom = e.Prenom + " " + e.Nom }).ToListAsync();
        return new { Periode = periode, Lignes = lignes, SansBulletin = sans };
    }

    [HttpGet("employes/{employeId:int}/bulletins")]
    public async Task<object> BulletinsEmploye(int employeId) => await db.BulletinsPaie.AsNoTracking().Where(b => b.EmployeId == employeId)
        .OrderByDescending(b => b.Annee).ThenByDescending(b => b.Mois).Take(36)
        .Select(b => new { b.Id, b.Numero, b.Annee, b.Mois, b.Statut, b.Brut, b.CnssSalarie, b.Irpp, b.Css, b.NetAPayer, b.Paye, b.PayeLe }).ToListAsync();

    [HttpGet("bulletins/{id:int}")]
    public async Task<object> Bulletin(int id)
    {
        var b = await db.BulletinsPaie.AsNoTracking().Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Bulletin introuvable.");
        b.Lignes = b.Lignes.OrderBy(l => l.Ordre).ThenBy(l => l.Id).ToList();
        // Cumuls de l'année jusqu'au mois du bulletin (bulletins validés + celui-ci)
        var cumul = await db.BulletinsPaie.AsNoTracking().Where(x => x.EmployeId == b.EmployeId && x.Annee == b.Annee && x.Mois <= b.Mois && (x.Statut == StatutBulletin.Valide || x.Id == id))
            .GroupBy(x => 1).Select(g => new { Brut = g.Sum(x => x.Brut), Cnss = g.Sum(x => x.CnssSalarie), Imposable = g.Sum(x => x.NetImposable), Irpp = g.Sum(x => x.Irpp),
                Css = g.Sum(x => x.Css), Net = g.Sum(x => x.NetAPayer) }).FirstOrDefaultAsync();
        var solde = (await rh.Soldes(new DateOnly(b.Annee, b.Mois, 1).AddMonths(1).AddDays(-1), [b.EmployeId])).FirstOrDefault();
        return new { Bulletin = b, Cumul = cumul, SoldeConges = solde?.Solde, Societe = await db.Societes.AsNoTracking().FirstOrDefaultAsync(),
            Rh = await rh.Parametres() };
    }

    [HttpPost("calculer"), Droit(ActionDroit.Modifier)]
    public async Task<object> Calculer(CalculPaie c) => new { n = await paie.Calculer(c.Annee, c.Mois, c.EmployeIds, Login) };

    [HttpPost("valider"), Droit(ActionDroit.Modifier)]
    public async Task<IActionResult> Valider(ValidationPaie v) { await paie.Valider(v.Annee, v.Mois, v.Ids, true); return NoContent(); }

    [HttpPost("devalider"), Droit(ActionDroit.Modifier)]
    public async Task<IActionResult> Devalider(ValidationPaie v) { await paie.Valider(v.Annee, v.Mois, v.Ids, false); return NoContent(); }

    [HttpPost("payer"), Droit(ActionDroit.Modifier)]
    public async Task<object> Payer(PaiementPaie p)
    {
        var liste = await db.BulletinsPaie.Where(b => p.Ids.Contains(b.Id)).ToListAsync();
        if (p.Paye && liste.Any(b => b.Statut != StatutBulletin.Valide)) throw new ErreurMetier("Seuls les bulletins validés se paient.");
        var ids = liste.Select(b => b.Id).ToList();
        var ordre = await db.OrdresPaiement.AsNoTracking().Where(o => o.BulletinPaieId != null && ids.Contains(o.BulletinPaieId.Value)
            && (o.Statut == StatutOrdrePaiement.APayer || o.Statut == StatutOrdrePaiement.Paye)).Select(o => new { o.Numero, o.Statut }).FirstOrDefaultAsync();
        if (ordre != null) throw new ErreurMetier(ordre.Statut == StatutOrdrePaiement.APayer
            ? $"L'ordre de paiement {ordre.Numero} est transmis à la trésorerie : le bulletin sera marqué payé à son exécution."
            : $"Payé par l'ordre de paiement {ordre.Numero} : annulez ce paiement depuis la trésorerie.");
        foreach (var b in liste) { b.Paye = p.Paye; b.PayeLe = p.Paye ? p.Date : null; }
        await db.SaveChangesAsync();
        return new { n = liste.Count };
    }

    [HttpPost("cloturer"), Droit(ActionDroit.Modifier)]
    public async Task<IActionResult> Cloturer(ValidationPaie v) { await paie.Cloturer(v.Annee, v.Mois, Login); return NoContent(); }

    [HttpPost("rouvrir"), Droit(ActionDroit.Modifier)]
    public async Task<IActionResult> Rouvrir(ValidationPaie v)
    {
        var p = await paie.Periode(v.Annee, v.Mois, false);
        p.Statut = StatutPeriodePaie.Ouverte; p.ClotureLe = null; p.CloturePar = null;
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// Supprime le calcul du mois (bulletins en brouillon de la sélection, ou de tout le mois) pour repartir de zéro après correction
    /// des salaires, contrats ou éléments. Les bulletins validés doivent d'abord repasser en brouillon (« Annuler la validation »).
    /// </summary>
    [HttpPost("supprimer"), Droit(ActionDroit.Supprimer)]
    public async Task<object> SupprimerCalcul(ValidationPaie v)
    {
        if (await db.PeriodesPaie.AnyAsync(p => p.Annee == v.Annee && p.Mois == v.Mois && p.Statut == StatutPeriodePaie.Cloturee))
            throw new ErreurMetier("La paie de ce mois est clôturée : rouvrez le mois d'abord.");
        var q = db.BulletinsPaie.Where(b => b.Annee == v.Annee && b.Mois == v.Mois);
        if (v.Ids is { Count: > 0 }) q = q.Where(b => v.Ids.Contains(b.Id));
        var liste = await q.Include(b => b.Lignes).ToListAsync();
        var valides = liste.Count(b => b.Statut != StatutBulletin.Brouillon);
        var brouillons = liste.Where(b => b.Statut == StatutBulletin.Brouillon).ToList();
        if (brouillons.Count == 0)
            throw new ErreurMetier(valides > 0 ? "Ces bulletins sont validés : cliquez d'abord sur « Annuler la validation », puis supprimez le calcul." : "Aucun bulletin à supprimer.");
        db.BulletinsPaie.RemoveRange(brouillons);
        await db.SaveChangesAsync();
        return new { n = brouillons.Count, valides };
    }

    [HttpDelete("bulletins/{id:int}"), Droit(ActionDroit.Supprimer)]
    public async Task<IActionResult> SupprimerBulletin(int id)
    {
        var b = await db.BulletinsPaie.Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Bulletin introuvable.");
        if (b.Statut != StatutBulletin.Brouillon) throw new ErreurMetier("Seul un bulletin en brouillon se supprime.");
        db.BulletinsPaie.Remove(b);
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ------------------------------------------------------------------ États
    /// <summary>Livre / journal de paie d'un mois ou d'une période (cumul par rubrique et par employé).</summary>
    [HttpGet("etats/journal")]
    public async Task<object> Journal(int annee, int moisDe, int moisA)
    {
        var b = await db.BulletinsPaie.AsNoTracking().Include(x => x.Lignes).Where(x => x.Annee == annee && x.Mois >= moisDe && x.Mois <= moisA).ToListAsync();
        var rubriques = b.SelectMany(x => x.Lignes).GroupBy(l => new { l.Code, l.Type }).Select(g => new
        {
            g.Key.Code, Libelle = g.OrderBy(x => x.Libelle.Length).First().Libelle, g.Key.Type, Gain = g.Sum(x => x.Gain), Retenue = g.Sum(x => x.Retenue), Patronal = g.Sum(x => x.Patronal),
            Ordre = g.Min(x => x.Ordre),
        }).OrderBy(x => x.Ordre).ToList();
        var totaux = new
        {
            Nb = b.Count, Brut = b.Sum(x => x.Brut), Cnss = b.Sum(x => x.CnssSalarie), Imposable = b.Sum(x => x.NetImposable), Irpp = b.Sum(x => x.Irpp), Css = b.Sum(x => x.Css),
            Retenues = b.Sum(x => x.AutresRetenues), Net = b.Sum(x => x.NetAPayer), Patronal = b.Sum(x => x.CnssPatronal), At = b.Sum(x => x.AccidentTravail),
            Tfp = b.Sum(x => x.Tfp), Foprolos = b.Sum(x => x.Foprolos), Cout = b.Sum(x => x.CoutEmployeur),
        };
        var employes = b.GroupBy(x => x.EmployeId).Select(g => new
        {
            EmployeId = g.Key, g.First().Matricule, g.First().NomComplet, g.First().Service, Brut = g.Sum(x => x.Brut), Cnss = g.Sum(x => x.CnssSalarie), Imposable = g.Sum(x => x.NetImposable),
            Irpp = g.Sum(x => x.Irpp), Css = g.Sum(x => x.Css), Retenues = g.Sum(x => x.AutresRetenues), Net = g.Sum(x => x.NetAPayer), Cout = g.Sum(x => x.CoutEmployeur),
        }).OrderBy(x => x.NomComplet).ToList();
        return new { Rubriques = rubriques, Totaux = totaux, Employes = employes };
    }

    /// <summary>Déclaration trimestrielle des salaires CNSS : salaires soumis par employé et par mois du trimestre.</summary>
    [HttpGet("etats/cnss")]
    public async Task<object> Cnss(int annee, int trimestre)
    {
        if (trimestre is < 1 or > 4) throw new ErreurMetier("Trimestre de 1 à 4.");
        var m1 = (trimestre - 1) * 3 + 1;
        var b = await db.BulletinsPaie.AsNoTracking().Where(x => x.Annee == annee && x.Mois >= m1 && x.Mois <= m1 + 2).ToListAsync();
        var rhp = await rh.Parametres();
        var lignes = b.GroupBy(x => x.EmployeId).Select(g =>
        {
            var f = g.OrderByDescending(x => x.Mois).First();
            decimal M(int i) => g.Where(x => x.Mois == m1 + i).Sum(x => x.BaseCnss);
            return new { EmployeId = g.Key, f.Matricule, f.NumeroCnss, f.Cin, f.NomComplet, Mois1 = M(0), Mois2 = M(1), Mois3 = M(2), Total = g.Sum(x => x.BaseCnss),
                Salarie = g.Sum(x => x.CnssSalarie), Patronal = g.Sum(x => x.CnssPatronal), At = g.Sum(x => x.AccidentTravail) };
        }).Where(x => x.Total > 0).OrderBy(x => x.NomComplet).ToList();
        return new { NumeroEmployeur = rhp.NumeroCnssEmployeur, CodeBureau = rhp.CodeBureauCnss, Annee = annee, Trimestre = trimestre, Lignes = lignes,
            Total = lignes.Sum(x => x.Total), Salarie = lignes.Sum(x => x.Salarie), Patronal = lignes.Sum(x => x.Patronal), At = lignes.Sum(x => x.At) };
    }

    /// <summary>Retenues à la source du mois sur salaires (déclaration mensuelle) : IRPP, CSS, TFP, FOPROLOS.</summary>
    [HttpGet("etats/retenues")]
    public async Task<object> Retenues(int annee)
    {
        var b = await db.BulletinsPaie.AsNoTracking().Where(x => x.Annee == annee).ToListAsync();
        return Enumerable.Range(1, 12).Select(m =>
        {
            var l = b.Where(x => x.Mois == m).ToList();
            return new { Mois = m, Nb = l.Count, Brut = l.Sum(x => x.Brut), Imposable = l.Sum(x => x.NetImposable), Irpp = l.Sum(x => x.Irpp), Css = l.Sum(x => x.Css),
                Tfp = l.Sum(x => x.Tfp), Foprolos = l.Sum(x => x.Foprolos), Cnss = l.Sum(x => x.CnssSalarie + x.CnssPatronal + x.AccidentTravail) };
        });
    }

    /// <summary>Récapitulatif annuel par salarié (certificats de retenue, déclaration d'employeur annexe I).</summary>
    [HttpGet("etats/annuel")]
    public async Task<object> Annuel(int annee)
    {
        var b = await db.BulletinsPaie.AsNoTracking().Where(x => x.Annee == annee).ToListAsync();
        return b.GroupBy(x => x.EmployeId).Select(g =>
        {
            var f = g.OrderByDescending(x => x.Mois).First();
            return new { EmployeId = g.Key, f.Matricule, f.NomComplet, f.Cin, f.NumeroCnss, f.SituationFamiliale, f.EnfantsACharge, f.ChefDeFamille,
                DuMois = g.Min(x => x.Mois), AuMois = g.Max(x => x.Mois), Brut = g.Sum(x => x.Brut), Cnss = g.Sum(x => x.CnssSalarie), Imposable = g.Sum(x => x.BrutImposable),
                Frais = g.Sum(x => x.FraisProfessionnels), Deductions = g.Sum(x => x.Deductions), NetImposable = g.Sum(x => x.NetImposable), Irpp = g.Sum(x => x.Irpp),
                Css = g.Sum(x => x.Css), Net = g.Sum(x => x.NetAPayer) };
        }).OrderBy(x => x.NomComplet).ToList();
    }

    /// <summary>Ordre de virement des salaires : bulletins validés payés par virement, avec RIB.</summary>
    [HttpGet("etats/virements")]
    public async Task<object> Virements(int annee, int mois) => await db.BulletinsPaie.AsNoTracking()
        .Where(b => b.Annee == annee && b.Mois == mois && b.Statut == StatutBulletin.Valide && b.NetAPayer > 0)
        .OrderBy(b => b.NomComplet)
        .Select(b => new { b.Id, b.Matricule, b.NomComplet, b.Cin, b.Rib, b.ModePaiement, b.NetAPayer, b.Paye,
            Banque = db.Employes.Where(e => e.Id == b.EmployeId).Select(e => db.Banques.Where(x => x.Id == e.BanqueId).Select(x => x.Nom).FirstOrDefault()).FirstOrDefault() })
        .ToListAsync();
}

public record SaisieGroupee(int Annee, int Mois, int? RubriqueId, string? Prime, string Calcul, decimal Valeur, bool Prorata, string? Reference,
    int? ServiceId, List<int>? EmployeIds, bool Remplacer, string? Note, bool Simulation);

public record ModificationVariables(List<int> Ids, decimal? Montant, decimal? Coefficient, string? Note);
