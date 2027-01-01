using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record ComposantOuvrageSaisie(NatureComposant Nature, string? Designation, string? Unite, decimal Quantite, decimal CoutUnitaireHt, int? ArticleId = null);
public record OuvrageSaisie(string? Code, string? Designation, string? Unite, decimal CoefficientVente, List<ComposantOuvrageSaisie>? Composants,
    string? Famille = null, string? Notes = null, bool Actif = true);
public record PosteDepuisOuvrageSaisie(int OuvrageId, decimal Quantite, string? Numero = null, int? LotId = null, int? AvenantId = null, decimal? PrixUnitaireHt = null);
public record PointageChantierSaisie(TypePointage Type, DateOnly Date, decimal Heures, decimal CoutHoraireHt, int? EmployeId = null, int? EquipementId = null,
    string? Ressource = null, int? LotId = null, string? Notes = null, int Version = 0);

/// <summary>
/// Étude de prix (bibliothèque d'ouvrages avec sous-détail, déboursé sec et coefficient de vente), budget du chantier repris de
/// l'étude et suivi jusqu'à la terminaison ; pointage des heures de main-d'œuvre et de matériel, valorisées au coût horaire.
/// </summary>
public partial class BtpService
{
    // ───────────── Bibliothèque d'ouvrages ─────────────

    public async Task<object> Ouvrages(string? q, bool tous = false)
    {
        await Autoriser(ActionDroit.Lire);
        var r = db.OuvragesBtp.AsNoTracking().Where(o => tous || o.Actif);
        if (!string.IsNullOrWhiteSpace(q)) { var t = q.Trim().ToLower(); r = r.Where(o => o.Code.ToLower().Contains(t) || o.Designation.ToLower().Contains(t) || (o.Famille ?? "").ToLower().Contains(t)); }
        var l = await r.Include(o => o.Composants).OrderBy(o => o.Famille).ThenBy(o => o.Code).Take(500).ToListAsync();
        return l.Select(o =>
        {
            var ds = BtpCalculs.DebourseSec(o.Composants);
            return new
            {
                o.Id, o.Code, o.Designation, o.Unite, o.Famille, o.CoefficientVente, o.Actif, o.Notes, DebourseSecHt = ds, PrixVenteHt = BtpCalculs.PrixVente(ds, o.CoefficientVente),
                ParNature = o.Composants.GroupBy(c => c.Nature).ToDictionary(g => g.Key.ToString(), g => Montant.A3(g.Sum(c => c.Quantite * c.CoutUnitaireHt))),
                Composants = o.Composants.OrderBy(c => c.Ordre).Select(c => new { c.Id, c.Nature, c.ArticleId, c.Designation, c.Unite, c.Quantite, c.CoutUnitaireHt, MontantHt = Montant.A3(c.Quantite * c.CoutUnitaireHt) }),
            };
        });
    }

    public async Task<object> EnregistrerOuvrage(int? id, OuvrageSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        var code = Obligatoire(s.Code, 30, "Le code de l'ouvrage").ToUpperInvariant();
        if (await db.OuvragesBtp.AnyAsync(o => o.Code == code && o.Id != id)) throw new ErreurMetier($"L'ouvrage {code} existe déjà.");
        var comps = s.Composants ?? [];
        if (comps.Count == 0) throw new ErreurMetier("Détaillez au moins un composant (main-d'œuvre, matériau, matériel…).");
        if (comps.Count > 100) throw new ErreurMetier("100 composants au plus par ouvrage.");
        var o = id == null ? new OuvrageBtp() : await db.OuvragesBtp.Include(x => x.Composants).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Ouvrage introuvable.");
        o.Code = code; o.Designation = Obligatoire(s.Designation, 500, "La désignation de l'ouvrage"); o.Unite = Texte(s.Unite, 20, "L'unité") ?? "U";
        o.Famille = Texte(s.Famille, 100, "La famille"); o.Notes = Texte(s.Notes, 2000, "Notes"); o.Actif = s.Actif;
        try { BtpCalculs.PrixVente(1, s.CoefficientVente); } catch (ErreurBtp e) { throw new ErreurMetier(e.Message); }
        o.CoefficientVente = Math.Round(s.CoefficientVente, 4);
        db.ComposantsOuvrage.RemoveRange(o.Composants);
        o.Composants = comps.Select((c, i) =>
        {
            if (!Enum.IsDefined(c.Nature)) throw new ErreurMetier("Nature de composant inconnue.");
            if (c.Quantite < 0 || Math.Round(c.Quantite, 4) != c.Quantite) throw new ErreurMetier($"Composant {i + 1} : quantité positive, quatre décimales au maximum.");
            MontantValide(c.CoutUnitaireHt, $"Composant {i + 1} : coût unitaire HT");
            return new ComposantOuvrage { Ordre = i, Nature = c.Nature, ArticleId = c.ArticleId, Designation = Obligatoire(c.Designation, 300, $"Composant {i + 1} : la désignation"),
                Unite = Texte(c.Unite, 20, "L'unité") ?? "U", Quantite = c.Quantite, CoutUnitaireHt = c.CoutUnitaireHt };
        }).ToList();
        if (id == null) db.OuvragesBtp.Add(o);
        await db.SaveChangesAsync(); return new { o.Id, o.Code };
    }

    /// <summary>Suppression, ou désactivation si des postes de marché en proviennent.</summary>
    public async Task<object> SupprimerOuvrage(int id)
    {
        await Autoriser(ActionDroit.Supprimer);
        var o = await db.OuvragesBtp.FindAsync(id) ?? throw new ErreurMetier("Ouvrage introuvable.");
        if (await db.PostesMarche.AnyAsync(p => p.OuvrageId == id)) { o.Actif = false; await db.SaveChangesAsync(); return new { Id = id, Desactive = true }; }
        db.OuvragesBtp.Remove(o); await db.SaveChangesAsync(); return new { Id = id, Supprime = true };
    }

    /// <summary>Poste du bordereau chiffré depuis un ouvrage : désignation, unité, déboursé sec et prix de vente (modifiable) repris.</summary>
    public async Task<object> PosteDepuisOuvrage(int chantierId, PosteDepuisOuvrageSaisie s)
    {
        await Autoriser(ActionDroit.Creer);
        var o = await db.OuvragesBtp.AsNoTracking().Include(x => x.Composants).FirstOrDefaultAsync(x => x.Id == s.OuvrageId && x.Actif) ?? throw new ErreurMetier("Ouvrage introuvable ou inactif.");
        var ds = BtpCalculs.DebourseSec(o.Composants);
        var pu = s.PrixUnitaireHt ?? BtpCalculs.PrixVente(ds, o.CoefficientVente);
        var numero = Texte(s.Numero, 20, "Le n° du poste")
            ?? ((await db.PostesMarche.CountAsync(p => p.ChantierId == chantierId)) + 1).ToString();
        var r = await EnregistrerPoste(chantierId, null, new PosteMarcheSaisie(numero, o.Designation, o.Unite, s.Quantite, pu, s.LotId, s.AvenantId) { OuvrageId = o.Id, DebourseUnitaireHt = ds });
        return r;
    }

    // ───────────── Budget et terminaison ─────────────

    /// <summary>Budget des lots repris de l'étude : Σ quantité × déboursé sec des postes de chaque lot.</summary>
    public async Task<object> BudgetDepuisEtude(int chantierId, VersionBtp s)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c); Version(s.Version, c.Version);
        var postes = await db.PostesMarche.AsNoTracking().Where(p => p.ChantierId == chantierId && p.LotId != null && p.DebourseUnitaireHt > 0).ToListAsync();
        if (postes.Count == 0) throw new ErreurMetier("Aucun poste rattaché à un lot n'a de déboursé : chiffrez le bordereau depuis la bibliothèque d'ouvrages ou saisissez le déboursé des postes.");
        var n = 0;
        foreach (var lot in await db.LotsChantier.Where(l => l.ChantierId == chantierId).ToListAsync())
        {
            var b = Montant.A3(postes.Where(p => p.LotId == lot.Id).Sum(p => p.QuantiteMarche * p.DebourseUnitaireHt));
            if (b > 0 && b != lot.BudgetHt) { lot.BudgetHt = b; lot.Version++; lot.ModifieLe = DateTime.UtcNow; lot.ModifiePar = acces.Login; n++; }
        }
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { c.Id, c.Version, LotsMisAJour = n };
    }

    /// <summary>
    /// Suivi budgétaire par lot : budget, budget de l'étude, réalisé par nature (dépenses, matériaux, main-d'œuvre, matériel),
    /// avancement, reste à faire, coût et écart à terminaison ; marge prévue et marge à terminaison du chantier.
    /// </summary>
    public async Task<object> Budget(int chantierId)
    {
        await Autoriser(ActionDroit.Lire);
        var c = await LireChantier(chantierId);
        var lots = await db.LotsChantier.AsNoTracking().Where(l => l.ChantierId == chantierId).OrderBy(l => l.Code).ToListAsync();
        var postes = await db.PostesMarche.AsNoTracking().Where(p => p.ChantierId == chantierId).ToListAsync();
        var dep = await db.DepensesChantier.AsNoTracking().Where(d => d.ChantierId == chantierId && d.Statut == StatutCoutChantier.Validee)
            .GroupBy(d => new { d.LotId, d.Categorie }).Select(g => new { g.Key.LotId, g.Key.Categorie, M = g.Sum(d => d.MontantHt) }).ToListAsync();
        var mat = await db.ConsommationsChantier.AsNoTracking().Where(x => x.ChantierId == chantierId && x.Statut == StatutCoutChantier.Validee)
            .GroupBy(x => x.LotId).Select(g => new { LotId = g.Key, M = g.Sum(x => x.CoutTotalHt) }).ToListAsync();
        var pts = await db.PointagesChantier.AsNoTracking().Where(x => x.ChantierId == chantierId && x.Statut == StatutCoutChantier.Validee)
            .GroupBy(x => new { x.LotId, x.Type }).Select(g => new { g.Key.LotId, g.Key.Type, M = g.Sum(x => x.MontantHt), H = g.Sum(x => x.Heures) }).ToListAsync();
        object Ligne(int? lotId, string code, string libelle, decimal budget, decimal avancement)
        {
            var depenses = dep.Where(x => x.LotId == lotId).Sum(x => x.M);
            var sousTraitance = dep.Where(x => x.LotId == lotId && x.Categorie == CategorieDepenseChantier.SousTraitance).Sum(x => x.M);
            var materiaux = mat.Where(x => x.LotId == lotId).Sum(x => x.M);
            var mo = pts.Where(x => x.LotId == lotId && x.Type == TypePointage.MainOeuvre).Sum(x => x.M);
            var engins = pts.Where(x => x.LotId == lotId && x.Type == TypePointage.Materiel).Sum(x => x.M);
            var realise = Montant.A3(depenses + materiaux + mo + engins);
            var t = BtpCalculs.Terminaison(budget, realise, avancement);
            return new
            {
                LotId = lotId, Code = code, Libelle = libelle, BudgetHt = budget,
                EtudeHt = Montant.A3(postes.Where(p => p.LotId == lotId).Sum(p => p.QuantiteMarche * p.DebourseUnitaireHt)),
                MarcheHt = Montant.A3(postes.Where(p => p.LotId == lotId).Sum(p => p.MontantHt)),
                MainOeuvreHt = mo, MaterielHt = engins, MateriauxHt = materiaux, SousTraitanceHt = sousTraitance, AutresHt = Montant.A3(depenses - sousTraitance),
                HeuresMainOeuvre = pts.Where(x => x.LotId == lotId && x.Type == TypePointage.MainOeuvre).Sum(x => x.H),
                RealiseHt = realise, AvancementPct = avancement, t.ResteAFaireHt, t.CoutTerminaisonHt, t.EcartHt,
            };
        }
        var lignes = lots.Select(l => Ligne(l.Id, l.Code, l.Libelle, l.BudgetHt, l.AvancementPct)).ToList();
        var horsLot = dep.Any(x => x.LotId == null) || mat.Any(x => x.LotId == null) || pts.Any(x => x.LotId == null);
        if (horsLot) lignes.Add(Ligne(null, "—", "Non affecté à un lot", 0, 100));
        var budget = Montant.A3(lots.Sum(l => l.BudgetHt));
        var realiseTotal = Montant.A3(dep.Sum(x => x.M) + mat.Sum(x => x.M) + pts.Sum(x => x.M));
        var tot = BtpCalculs.Terminaison(budget, realiseTotal, BtpCalculs.Avancement(lots));
        // Coût à terminaison du chantier : somme des lots (le réalisé hors lot est compté tel quel)
        var catLots = lots.Sum(l => BtpCalculs.Terminaison(l.BudgetHt, 0, l.AvancementPct).ResteAFaireHt);
        var cat = Montant.A3(realiseTotal + catLots);
        var marche = c.MontantMarcheHt;
        return new
        {
            c.Id, c.Version, c.Statut, MarcheHt = marche, BudgetHt = budget, EtudeHt = Montant.A3(postes.Sum(p => p.QuantiteMarche * p.DebourseUnitaireHt)),
            RealiseHt = realiseTotal, AvancementPct = tot.AvancementPct, CoutTerminaisonHt = cat, EcartHt = Montant.A3(budget - cat),
            MargePrevueHt = Montant.A3(marche - budget), MargeTerminaisonHt = Montant.A3(marche - cat),
            MargeTerminaisonPct = marche > 0 ? Montant.A3((marche - cat) * 100 / marche) : 0,
            PostesSansDebourse = postes.Count(p => p.DebourseUnitaireHt == 0), Lignes = lignes,
        };
    }

    // ───────────── Pointages ─────────────

    public async Task<object> Pointages(int chantierId, DateOnly? du, DateOnly? au)
    {
        await Autoriser(ActionDroit.Lire);
        await LireChantier(chantierId);
        var r = db.PointagesChantier.AsNoTracking().Where(p => p.ChantierId == chantierId && (du == null || p.Date >= du) && (au == null || p.Date <= au));
        var l = await r.OrderByDescending(p => p.Date).ThenByDescending(p => p.Id).Take(1000).ToListAsync();
        return new
        {
            Pointages = l,
            Totaux = new
            {
                HeuresMainOeuvre = l.Where(p => p.Type == TypePointage.MainOeuvre && p.Statut == StatutCoutChantier.Validee).Sum(p => p.Heures),
                HeuresMateriel = l.Where(p => p.Type == TypePointage.Materiel && p.Statut == StatutCoutChantier.Validee).Sum(p => p.Heures),
                MainOeuvreHt = l.Where(p => p.Type == TypePointage.MainOeuvre && p.Statut == StatutCoutChantier.Validee).Sum(p => p.MontantHt),
                MaterielHt = l.Where(p => p.Type == TypePointage.Materiel && p.Statut == StatutCoutChantier.Validee).Sum(p => p.MontantHt),
            },
        };
    }

    /// <summary>Salariés et engins pointables, avec le coût horaire proposé (salarié : salaire chargé ; engin : dernier coût pointé).</summary>
    public async Task<object> RessourcesPointage(int chantierId)
    {
        await Autoriser(ActionDroit.Lire);
        var c = await LireChantier(chantierId);
        var prh = await db.ParametresRh.AsNoTracking().Select(p => new { p.HeuresHebdomadaires, p.HeuresJour }).FirstOrDefaultAsync();
        var rh = prh?.HeuresHebdomadaires > 0 ? prh.HeuresHebdomadaires : 48;
        var hj = prh?.HeuresJour > 0 ? prh.HeuresJour : 8;
        var paie = await db.ParametresPaie.AsNoTracking().FirstOrDefaultAsync();
        var charges = paie == null ? 0 : paie.TauxCnssPatronal + paie.TauxPerteEmploiPatronal + paie.TauxTfp + paie.TauxFoprolos;
        var employes = await db.Employes.AsNoTracking().Where(e => e.Actif).OrderBy(e => e.Nom).ThenBy(e => e.Prenom)
            .Select(e => new { e.Id, e.Matricule, e.Nom, e.Prenom, e.SalaireBase, e.TypeSalaire, e.TauxHoraire, e.DepotId }).Take(2000).ToListAsync();
        var derniers = await db.PointagesChantier.AsNoTracking().Where(p => p.EquipementId != null && p.Statut != StatutCoutChantier.Annulee)
            .GroupBy(p => p.EquipementId).Select(g => new { Id = g.Key, Cout = g.OrderByDescending(p => p.Id).Select(p => p.CoutHoraireHt).First() }).ToDictionaryAsync(x => x.Id!.Value, x => x.Cout);
        var engins = await db.Equipements.AsNoTracking().Where(e => e.Statut != StatutEquipement.Reforme).OrderBy(e => e.Code)
            .Select(e => new { e.Id, e.Code, e.Designation, Immatriculation = db.Vehicules.Where(v => v.EquipementId == e.Id).Select(v => v.Immatriculation).FirstOrDefault() }).Take(2000).ToListAsync();
        return new
        {
            ChargesPatronalesPct = charges, HeuresHebdomadaires = rh,
            Employes = employes.Select(e => new
            {
                e.Id, Libelle = $"{e.Matricule} — {(e.Prenom + " " + e.Nom).Trim()}", MemeDepot = e.DepotId == null || e.DepotId == c.DepotId,
                CoutHoraireHt = e.TypeSalaire switch
                {
                    "Horaire" => BtpCalculs.CoutHoraireCharge(0, true, e.TauxHoraire > 0 ? e.TauxHoraire : e.SalaireBase, rh, charges),
                    "Journalier" => BtpCalculs.CoutHoraireCharge(0, true, e.SalaireBase / hj, rh, charges),
                    _ => BtpCalculs.CoutHoraireCharge(e.SalaireBase, false, 0, rh, charges),
                },
            }),
            Engins = engins.Select(e => new { e.Id, Libelle = $"{e.Code} — {e.Designation}{(e.Immatriculation != null ? $" ({e.Immatriculation})" : "")}", CoutHoraireHt = derniers.GetValueOrDefault(e.Id) }),
        };
    }

    async Task AppliquerPointage(Chantier c, PointageChantier p, PointageChantierSaisie s)
    {
        if (!Enum.IsDefined(s.Type)) throw new ErreurMetier("Type de pointage inconnu.");
        DateOperation(c, s.Date);
        if (s.Date > AujourdHui) throw new ErreurMetier("Un pointage ne peut pas être daté dans le futur.");
        if (s.Heures <= 0 || s.Heures > 24 || Montant.A3(s.Heures) != s.Heures) throw new ErreurMetier("Les heures d'un pointage sont comprises entre 0 et 24 par jour.");
        MontantValide(s.CoutHoraireHt, "Le coût horaire");
        await VerifierLot(c.Id, s.LotId);
        string ressource;
        if (s.Type == TypePointage.MainOeuvre)
        {
            if (s.EquipementId != null) throw new ErreurMetier("Un pointage de main-d'œuvre ne porte pas sur un engin.");
            if (s.EmployeId != null)
            {
                var e = await db.Employes.AsNoTracking().Where(x => x.Id == s.EmployeId).Select(x => new { x.Matricule, x.Nom, x.Prenom }).FirstOrDefaultAsync() ?? throw new ErreurMetier("Salarié introuvable.");
                ressource = $"{e.Matricule} — {(e.Prenom + " " + e.Nom).Trim()}";
                if (await db.PointagesChantier.Where(x => x.EmployeId == s.EmployeId && x.Date == s.Date && x.Id != p.Id && x.Statut != StatutCoutChantier.Annulee).SumAsync(x => (decimal?)x.Heures) + s.Heures > 24)
                    throw new ErreurMetier($"{ressource} dépasserait 24 heures pointées le {s.Date:dd/MM/yyyy} (tous chantiers confondus).");
            }
            else ressource = Obligatoire(s.Ressource, 200, "Le nom de l'intervenant");
        }
        else
        {
            if (s.EmployeId != null) throw new ErreurMetier("Un pointage de matériel ne porte pas sur un salarié.");
            if (s.EquipementId != null)
                ressource = await db.Equipements.AsNoTracking().Where(x => x.Id == s.EquipementId).Select(x => x.Code + " — " + x.Designation).FirstOrDefaultAsync() ?? throw new ErreurMetier("Engin introuvable.");
            else ressource = Obligatoire(s.Ressource, 200, "La désignation du matériel");
        }
        p.Type = s.Type; p.Date = s.Date; p.Heures = s.Heures; p.CoutHoraireHt = s.CoutHoraireHt; p.MontantHt = Montant.A3(s.Heures * s.CoutHoraireHt);
        p.EmployeId = s.EmployeId; p.EquipementId = s.EquipementId; p.Ressource = ressource; p.LotId = s.LotId; p.Notes = Texte(s.Notes, 1000, "Notes");
    }

    public async Task<object> EnregistrerPointage(int chantierId, int? id, PointageChantierSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId); Modifiable(c);
        var p = id == null ? new PointageChantier { ChantierId = chantierId, CreePar = acces.Login }
            : await db.PointagesChantier.FirstOrDefaultAsync(x => x.Id == id && x.ChantierId == chantierId) ?? throw new ErreurMetier("Pointage introuvable.");
        if (id != null) { Version(s.Version, p.Version); if (p.Statut != StatutCoutChantier.Brouillon) throw new ErreurMetier("Seul un pointage en brouillon se modifie."); p.Version++; }
        await AppliquerPointage(c, p, s);
        if (id == null) db.PointagesChantier.Add(p);
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { p.Id, p.Version, p.MontantHt };
    }

    public async Task<object> ValiderPointage(int chantierId, int id, VersionBtp s)
    {
        await Autoriser(ActionDroit.Modifier);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId);
        var p = await db.PointagesChantier.FirstOrDefaultAsync(x => x.Id == id && x.ChantierId == chantierId) ?? throw new ErreurMetier("Pointage introuvable.");
        if (p.Statut == StatutCoutChantier.Validee) return new { p.Id, p.Version };
        EnCours(c); Version(s.Version, p.Version);
        if (p.Statut != StatutCoutChantier.Brouillon) throw new ErreurMetier("Ce pointage ne peut plus être validé.");
        p.Statut = StatutCoutChantier.Validee; p.ValideeLe = DateTime.UtcNow; p.ValideePar = acces.Login; p.Version++;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { p.Id, p.Version };
    }

    public async Task<object> AnnulerPointage(int chantierId, int id, AnnulationBtp s)
    {
        await Autoriser(ActionDroit.Supprimer);
        await using var tx = await db.Database.BeginTransactionAsync();
        var c = await Verrouiller(chantierId);
        var p = await db.PointagesChantier.FirstOrDefaultAsync(x => x.Id == id && x.ChantierId == chantierId) ?? throw new ErreurMetier("Pointage introuvable.");
        if (p.Statut == StatutCoutChantier.Annulee) return new { p.Id, p.Version };
        Modifiable(c); Version(s.Version, p.Version);
        p.MotifAnnulation = Obligatoire(s.Motif, 1000, "Le motif d'annulation"); p.Statut = StatutCoutChantier.Annulee; p.Version++;
        Toucher(c); await db.SaveChangesAsync(); await tx.CommitAsync(); return new { p.Id, p.Version };
    }
}
