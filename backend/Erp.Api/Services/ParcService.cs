using System.Globalization;
using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record VehiculeSaisie(string? Immatriculation, string? Vin, string? Marque, string? Modele, string? Finition, CategorieVehicule Categorie, EnergieVehicule Energie,
    int DepotId, int? PuissanceFiscale = null, int? Cylindree = null, int? Places = null, int? Ptac = null, string? Couleur = null,
    DateOnly? DatePremiereCirculation = null, string? NumeroCarteGrise = null, DateOnly? CarteGriseLe = null, decimal? Reservoir = null,
    decimal? ConsommationReference = null, ProprieteVehicule Propriete = ProprieteVehicule.Propriete, int? LoueurId = null, string? ContratLocation = null,
    DateOnly? DebutLocation = null, DateOnly? FinLocation = null, decimal LoyerMensuel = 0, decimal? KmContractuel = null, bool Pool = false,
    bool UsagePersonnel = false, DateOnly? DateAcquisition = null, int? FournisseurId = null, int? FactureAchatId = null, decimal CoutAcquisition = 0,
    DateOnly? DateMiseEnService = null, DateOnly? FinGarantie = null, int? DureeVieAnnees = null, decimal? KmInitial = null, string? Localisation = null,
    int? GestionnaireId = null, string? Notes = null, int? EquipementId = null, int Version = 0);
public record AffectationVehiculeSaisie(TypeAffectationVehicule Type, int? EmployeId, int? ServiceId, DateTime? Debut, decimal? Km, string? Etat, string? Motif, int Version);
public record FinAffectationSaisie(DateTime? Date, decimal? Km, string? Etat, int Version);
public record CoutVehiculeResume(int Id, string Immatriculation, string Libelle, decimal Carburant, decimal Entretien, decimal Autres, decimal Total, decimal Km, decimal? CoutKm);
public record KmSaisie(decimal Km, DateTime? Date, string? Notes);
public record PleinSaisie(int VehiculeId, DateTime Date, decimal Kilometrage, decimal Litres, decimal? PrixLitre, decimal? Montant, bool PleinComplet = true,
    string? Station = null, ModePaiementCarburant Mode = ModePaiementCarburant.Carte, int? CarteId = null, string? Reference = null, int? ConducteurId = null);
public record ImportCarburantSaisie(string Contenu);
public record CarteCarburantSaisie(string? Numero, string? Fournisseur, int? VehiculeId, int? EmployeId, decimal? PlafondMensuel, DateOnly? Expiration, bool Active = true);
public record PermisSaisie(int EmployeId, string? Numero, string? Categories, DateOnly? Delivrance, DateOnly? Expiration, string? Notes);
public record EcheanceVehiculeSaisie(int VehiculeId, TypeEcheanceVehicule Type, string? Libelle, DateOnly? Debut, DateOnly Fin, decimal Montant, string? Reference, string? Organisme, string? Notes);
public record AssuranceSaisie(int VehiculeId, int? AssureurId, string? NomAssureur, string? NumeroPolice, FormuleAssurance Formule, DateOnly Debut, DateOnly Fin,
    decimal Prime, decimal Franchise, string? Garanties, string? Attestation, string? Intermediaire);
public record SinistreSaisie(int VehiculeId, DateTime Date, string? Lieu, TypeSinistre Type, int? ConducteurId, string? Description, string? TiersImplique,
    bool ConstatAmiable, bool Blesses, bool VehiculeImmobilise, ResponsabiliteSinistre Responsabilite, int? AssuranceId, DateOnly? DeclareLe,
    string? NumeroDossier, string? Expert, DateOnly? ExpertiseLe, decimal MontantDegats, decimal Franchise, decimal Indemnite, DateOnly? IndemniseLe,
    decimal RetenueConducteur, StatutSinistre Statut, string? Notes, int Version = 0);
public record DepenseVehiculeSaisie(int VehiculeId, DateOnly Date, TypeDepenseVehicule Type, string? Libelle, decimal Montant, decimal? Kilometrage,
    int? FournisseurId, int? FactureAchatId, string? Reference, int? ConducteurId, bool ImputeeConducteur);
public record ReservationSaisie(DateTime Debut, DateTime Fin, string? Destination, string? Motif, int? Passagers, int? ConducteurId, int? VehiculeId);
public record DecisionReservationSaisie(bool Accepter, int? VehiculeId, string? Motif);
public record MouvementReservationSaisie(decimal? Km, string? Etat, DateTime? Date);
public record ReformeVehiculeSaisie(DateOnly Date, TypeReformeVehicule Type, decimal? Km, decimal? Prix, int? AcheteurId, string? Motif, int Version);

/// <summary>
/// Parc automobile, de l'acquisition à la réforme : chaque véhicule est un équipement GMAO (compteur en km, plans d'entretien,
/// ordres de travail, réforme et immobilisation liée) enrichi de ses données propres. Affectations aux employés avec contrôle du permis,
/// carburant (pleins, cartes, import, consommation et anomalies), échéances réglementaires (vignette, visite technique…), assurances,
/// sinistres (réparation demandée à la maintenance), dépenses, réservations de véhicules de pool, carnet de vie et coût de possession.
/// </summary>
public class ParcService(ErpDbContext db, Droits droits, AccesDepots acces, SequenceService sequences, GmaoService gmao)
{
    static string? Texte(string? v, int n, string champ)
    {
        var t = v?.Trim();
        if (t?.Length > n) throw new ErreurMetier($"{champ} : {n} caractères au plus.");
        return string.IsNullOrEmpty(t) ? null : t;
    }

    static string Obligatoire(string? v, int n, string champ) => Texte(v, n, champ) ?? throw new ErreurMetier($"{champ} est obligatoire.");

    static void Positif(decimal v, string champ, bool strict = false)
    {
        if (v < 0 || (strict && v == 0)) throw new ErreurMetier($"{champ} doit être {(strict ? "positif" : "positif ou nul")}.");
    }

    static void Version(int attendue, int actuelle)
    {
        if (attendue != 0 && attendue != actuelle) throw new ConflitGmao("Cette fiche a été modifiée par quelqu'un d'autre : rechargez-la.");
    }

    static decimal A3(decimal v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);

    async Task<Parametres> Autoriser(ActionDroit action, string module = Modules.Parc)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.ParcActive) throw new ErreurMetier("Le module Parc automobile est désactivé (Administration › Modules).");
        await droits.Exiger(module, action);
        return p;
    }

    async Task<IQueryable<Vehicule>> Visibles()
    {
        var ids = await acces.Depots();
        return db.Vehicules.Where(v => ids == null || ids.Contains(v.Equipement!.DepotId));
    }

    async Task<Vehicule> Fiche(int id)
    {
        var v = await (await Visibles()).Include(x => x.Equipement).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Véhicule introuvable.");
        return v;
    }

    static void EnService(Vehicule v)
    {
        if (v.Statut == StatutVehicule.Reforme) throw new ErreurMetier($"Le véhicule {v.Immatriculation} est réformé.");
    }

    async Task VerifierDepot(int depotId)
    {
        if (!await db.Depots.AnyAsync(d => d.Id == depotId && !d.Virtuel)) throw new ErreurMetier("Choisissez le site (dépôt) du véhicule.");
        var ids = await acces.Depots();
        if (ids != null && !ids.Contains(depotId)) throw new ErreurDroit("Ce site (dépôt) ne vous est pas affecté.");
    }

    void Evenement(Vehicule v, TypeEvenementVehicule type, string libelle, decimal? km = null, DateTime? date = null) =>
        db.EvenementsVehicule.Add(new EvenementVehicule { VehiculeId = v.Id, Date = date ?? DateTime.UtcNow, Type = type, Libelle = SupervisionCalculs.Tronquer(libelle, 500), Kilometrage = km, Utilisateur = acces.Login });

    static string Nom(Employe? e) => e == null ? "" : $"{e.Prenom} {e.Nom}".Trim();

    /// <summary>Conducteur au moment donné : affectation nominative, sinon réservation en cours.</summary>
    async Task<int?> ConducteurA(int vehiculeId, DateTime date)
    {
        var a = await db.AffectationsVehicule.AsNoTracking().Where(x => x.VehiculeId == vehiculeId && x.EmployeId != null && x.Debut <= date && (x.Fin == null || x.Fin > date))
            .OrderByDescending(x => x.Debut).Select(x => x.EmployeId).FirstOrDefaultAsync();
        if (a != null) return a;
        return await db.ReservationsVehicule.AsNoTracking().Where(r => r.VehiculeId == vehiculeId && r.ConducteurId != null
                && (r.Statut == StatutReservationVehicule.EnCours || r.Statut == StatutReservationVehicule.Terminee)
                && (r.SortieLe ?? r.Debut) <= date && (r.RetourLe ?? r.Fin) >= date)
            .Select(r => r.ConducteurId).FirstOrDefaultAsync();
    }

    /// <summary>Kilométrage du véhicule : relevé de compteur de l'équipement GMAO s'il avance.</summary>
    async Task Kilometrage(Vehicule v, decimal km, DateTime? date, string notes)
    {
        var e = v.Equipement ?? await db.Equipements.FirstAsync(x => x.Id == v.EquipementId);
        if (km > e.Compteur) await gmao.ReleveInterne(e, km, date is { } d && d < DateTime.UtcNow ? d : null, notes);
    }

    async Task VerifierPermis(int employeId, Vehicule v, DateTime date)
    {
        var p = await db.PermisConduire.AsNoTracking().Include(x => x.Employe).FirstOrDefaultAsync(x => x.EmployeId == employeId);
        var nom = p?.Employe != null ? Nom(p.Employe) : await db.Employes.Where(x => x.Id == employeId).Select(x => x.Prenom + " " + x.Nom).FirstOrDefaultAsync();
        if (p == null) throw new ErreurMetier($"{nom} n'a pas de permis de conduire enregistré (Parc automobile › Conducteurs).");
        if (p.Expiration is { } exp && exp < DateOnly.FromDateTime(date)) throw new ErreurMetier($"Le permis de {nom} a expiré le {exp:dd/MM/yyyy}.");
        var exige = ParcCalculs.PermisExige(v.Categorie, v.Ptac);
        if (!ParcCalculs.PermisCouvre(p.Categories, exige)) throw new ErreurMetier($"Le permis de {nom} ({p.Categories}) ne couvre pas ce véhicule : catégorie {exige} exigée.");
    }

    async Task<int> FamilleVehicules()
    {
        var f = await db.FamillesEquipement.FirstOrDefaultAsync(x => x.Code == "VEH");
        if (f != null) return f.Id;
        f = new FamilleEquipement { Code = "VEH", Libelle = "Véhicules", Description = "Parc automobile (compteur en km)", Actif = true };
        db.FamillesEquipement.Add(f);
        await db.SaveChangesAsync();
        return f.Id;
    }

    // ───────────── Contexte et tableau de bord ─────────────

    public async Task<object> Contexte()
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.ParcActive) throw new ErreurMetier("Le module Parc automobile est désactivé (Administration › Modules).");
        if (!await droits.Peut(Modules.Parc, ActionDroit.Lire) && !await droits.Peut(Modules.ParcReservations, ActionDroit.Lire))
            throw new ErreurDroit("Accès refusé au parc automobile.");
        var depots = await acces.FiltrerDepots(db.Depots.AsNoTracking().Where(d => !d.Virtuel));
        return new
        {
            Depots = await depots.OrderBy(d => d.Libelle).Select(d => new { d.Id, Nom = d.Libelle }).ToListAsync(),
            Services = await db.Set<ServiceRh>().AsNoTracking().Where(s => s.Actif).OrderBy(s => s.Libelle).Select(s => new { s.Id, s.Code, s.Libelle }).ToListAsync(),
            Employes = await db.Employes.AsNoTracking().Where(e => e.Statut == StatutEmploye.Actif).OrderBy(e => e.Nom)
                .Select(e => new { e.Id, Nom = e.Prenom + " " + e.Nom, e.Matricule,
                    Permis = db.PermisConduire.Where(x => x.EmployeId == e.Id).Select(x => new { x.Categories, x.Expiration }).FirstOrDefault() }).ToListAsync(),
            Cartes = await db.CartesCarburant.AsNoTracking().Where(c => c.Active).OrderBy(c => c.Numero).Select(c => new { c.Id, c.Numero, c.Fournisseur, c.VehiculeId }).ToListAsync(),
            Vehicules = await (await Visibles()).AsNoTracking().Where(v => v.Statut == StatutVehicule.EnService).OrderBy(v => v.Immatriculation)
                .Select(v => new { v.Id, v.Immatriculation, Libelle = v.Immatriculation + " — " + v.Equipement!.Fabricant + " " + v.Equipement.Modele, v.Pool, v.Energie, v.Reservoir }).ToListAsync(),
            p.ParcAlerteJours, p.ParcEcartConsommation, p.GmaoActive, p.ImmoActive,
            Peut = new
            {
                Parc = await droits.Peut(Modules.Parc, ActionDroit.Lire),
                Modifier = await droits.Peut(Modules.Parc, ActionDroit.Modifier),
                Reservations = await droits.Peut(Modules.ParcReservations, ActionDroit.Modifier),
                Panne = p.GmaoActive && await droits.Peut(Modules.GmaoDemandes, ActionDroit.Creer),
            },
        };
    }

    public async Task<object> TableauDeBord(int? depotId)
    {
        var p = await Autoriser(ActionDroit.Lire);
        var aujourdhui = DateOnly.FromDateTime(DateTime.Today);
        var limite = aujourdhui.AddDays(p.ParcAlerteJours);
        var maintenant = DateTime.UtcNow;
        var vs = (await Visibles()).AsNoTracking().Where(v => depotId == null || v.Equipement!.DepotId == depotId);
        var actifs = vs.Where(v => v.Statut == StatutVehicule.EnService);
        var ids = await actifs.Select(v => v.Id).ToListAsync();
        var eqs = await actifs.Select(v => v.EquipementId).ToListAsync();
        var affectes = await db.AffectationsVehicule.Where(a => ids.Contains(a.VehiculeId) && a.Fin == null && a.Type != TypeAffectationVehicule.Pool).Select(a => a.VehiculeId).Distinct().CountAsync();
        var debutMois = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var debutMoisD = DateOnly.FromDateTime(debutMois);
        var carburantMois = await db.PleinsCarburant.Where(x => ids.Contains(x.VehiculeId) && x.Date >= debutMois).SumAsync(x => (decimal?)x.Montant) ?? 0;
        var depensesMois = await db.DepensesVehicule.Where(x => ids.Contains(x.VehiculeId) && x.Date >= debutMoisD).SumAsync(x => (decimal?)x.Montant) ?? 0;
        var entretienMois = await db.OrdresTravail.Where(o => eqs.Contains(o.EquipementId) && o.Fin >= debutMois
            && (o.Statut == StatutOrdreTravail.Termine || o.Statut == StatutOrdreTravail.Cloture)).SumAsync(o => (decimal?)o.CoutTotal) ?? 0;

        var alertes = new List<object>();
        foreach (var e in await db.EcheancesVehicule.AsNoTracking().Include(x => x.Vehicule).Where(x => ids.Contains(x.VehiculeId) && !x.Renouvelee && x.Fin <= limite).OrderBy(x => x.Fin).ToListAsync())
            alertes.Add(new { Type = e.Type.ToString(), Nature = "Echeance", e.VehiculeId, e.Vehicule!.Immatriculation, e.Fin, Etat = ParcCalculs.Etat(e.Fin, aujourdhui, p.ParcAlerteJours).ToString(), Libelle = e.Libelle });
        foreach (var a in await db.AssurancesVehicule.AsNoTracking().Include(x => x.Vehicule).Where(x => ids.Contains(x.VehiculeId) && !x.Renouvelee && x.Fin <= limite).OrderBy(x => x.Fin).ToListAsync())
            alertes.Add(new { Type = "Assurance", Nature = "Assurance", a.VehiculeId, a.Vehicule!.Immatriculation, a.Fin, Etat = ParcCalculs.Etat(a.Fin, aujourdhui, p.ParcAlerteJours).ToString(), Libelle = (string?)a.NumeroPolice });
        // Véhicules sans assurance en cours
        foreach (var v in await actifs.Where(v => !db.AssurancesVehicule.Any(a => a.VehiculeId == v.Id && a.Debut <= aujourdhui && a.Fin >= aujourdhui)).Select(v => new { v.Id, v.Immatriculation }).ToListAsync())
            alertes.Add(new { Type = "SansAssurance", Nature = "Assurance", VehiculeId = v.Id, v.Immatriculation, Fin = (DateOnly?)null, Etat = "Expiree", Libelle = (string?)null });
        foreach (var v in await actifs.Where(v => v.FinLocation != null && v.FinLocation <= limite).Select(v => new { v.Id, v.Immatriculation, v.FinLocation }).ToListAsync())
            alertes.Add(new { Type = "FinLocation", Nature = "Location", VehiculeId = v.Id, v.Immatriculation, Fin = v.FinLocation, Etat = ParcCalculs.Etat(v.FinLocation!.Value, aujourdhui, p.ParcAlerteJours).ToString(), Libelle = (string?)null });
        foreach (var v in await actifs.Where(v => v.KmContractuel != null && v.Equipement!.Compteur > v.KmContractuel * 0.9m)
                     .Select(v => new { v.Id, v.Immatriculation, v.KmContractuel, Km = v.Equipement!.Compteur }).ToListAsync())
            alertes.Add(new { Type = "KmContractuel", Nature = "Location", VehiculeId = v.Id, v.Immatriculation, Fin = (DateOnly?)null,
                Etat = v.Km > v.KmContractuel ? "Expiree" : "Proche", Libelle = (string?)$"{v.Km:0} / {v.KmContractuel:0} km" });
        // Permis des conducteurs affectés
        foreach (var x in await db.AffectationsVehicule.AsNoTracking().Where(a => ids.Contains(a.VehiculeId) && a.Fin == null && a.EmployeId != null)
                     .Join(db.PermisConduire, a => a.EmployeId, pc => pc.EmployeId, (a, pc) => new { a.VehiculeId, a.Vehicule!.Immatriculation, pc.Expiration, Nom = pc.Employe!.Prenom + " " + pc.Employe.Nom })
                     .Where(x => x.Expiration != null && x.Expiration <= limite).ToListAsync())
            alertes.Add(new { Type = "Permis", Nature = "Conducteur", x.VehiculeId, x.Immatriculation, Fin = x.Expiration, Etat = ParcCalculs.Etat(x.Expiration!.Value, aujourdhui, p.ParcAlerteJours).ToString(), Libelle = (string?)x.Nom });
        // Entretiens préventifs échus (plans GMAO des véhicules)
        foreach (var pl in await db.PlansMaintenance.AsNoTracking().Where(pl => pl.Actif && eqs.Contains(pl.EquipementId)
                     && ((pl.ProchaineDate != null && pl.ProchaineDate <= limite) || (pl.ProchainCompteur != null && db.Equipements.Any(e => e.Id == pl.EquipementId && e.Compteur >= pl.ProchainCompteur - 500))))
                     .Join(db.Vehicules, pl => pl.EquipementId, v => v.EquipementId, (pl, v) => new { v.Id, v.Immatriculation, pl.Libelle, pl.ProchaineDate, pl.ProchainCompteur }).ToListAsync())
            alertes.Add(new { Type = "Entretien", Nature = "Entretien", VehiculeId = pl.Id, pl.Immatriculation, Fin = pl.ProchaineDate,
                Etat = pl.ProchaineDate is { } d && d < aujourdhui ? "Expiree" : "Proche", Libelle = (string?)(pl.Libelle + (pl.ProchainCompteur != null ? $" ({pl.ProchainCompteur:0} km)" : "")) });

        var depuis = maintenant.AddDays(-90);
        var pleins90 = await db.PleinsCarburant.AsNoTracking().Where(x => ids.Contains(x.VehiculeId) && x.Date >= depuis).OrderBy(x => x.Date).ThenBy(x => x.Kilometrage)
            .Select(x => new { x.VehiculeId, x.Date, x.Kilometrage, x.Litres, x.PleinComplet }).ToListAsync();
        var consos = pleins90.GroupBy(x => x.VehiculeId).Select(g => ParcCalculs.ConsommationMoyenne(g.Select(x => new PleinCalcul(x.Date, x.Kilometrage, x.Litres, x.PleinComplet)).ToList()))
            .Where(c => c != null).ToList();
        var etats = await actifs.GroupBy(v => v.Equipement!.Statut).Select(g => new { Statut = g.Key.ToString(), Nombre = g.Count() }).ToListAsync();
        return new
        {
            Total = ids.Count, Affectes = affectes, Pool = await actifs.CountAsync(v => v.Pool), Reformes = await vs.CountAsync(v => v.Statut == StatutVehicule.Reforme),
            Etats = etats,
            Indisponibles = await actifs.CountAsync(v => v.Equipement!.Statut != StatutEquipement.EnService),
            SinistresOuverts = await db.SinistresVehicule.CountAsync(s => ids.Contains(s.VehiculeId) && s.Statut != StatutSinistre.Clos && s.Statut != StatutSinistre.SansSuite),
            ReservationsEnAttente = await db.ReservationsVehicule.CountAsync(r => r.Statut == StatutReservationVehicule.Demandee),
            ReservationsEnCours = await db.ReservationsVehicule.CountAsync(r => r.Statut == StatutReservationVehicule.EnCours),
            CarburantMois = carburantMois, EntretienMois = entretienMois, DepensesMois = depensesMois, CoutMois = carburantMois + entretienMois + depensesMois,
            ConsommationMoyenne = consos.Count == 0 ? (decimal?)null : Math.Round(consos.Average(c => c!.Value), 2),
            AnomaliesCarburant = await db.PleinsCarburant.CountAsync(x => ids.Contains(x.VehiculeId) && x.Anomalies != null && x.Date >= maintenant.AddDays(-30)),
            KmTotal = await actifs.SumAsync(v => (decimal?)v.Equipement!.Compteur) ?? 0,
            Alertes = alertes,
            ParCategorie = await actifs.GroupBy(v => v.Categorie).Select(g => new { Categorie = g.Key.ToString(), Nombre = g.Count() }).ToListAsync(),
            ParEnergie = await actifs.GroupBy(v => v.Energie).Select(g => new { Energie = g.Key.ToString(), Nombre = g.Count() }).ToListAsync(),
        };
    }

    // ───────────── Véhicules ─────────────

    public async Task<object> Vehicules(string? q, StatutVehicule? statut, CategorieVehicule? categorie, int? depotId, string? disponibilite)
    {
        await Autoriser(ActionDroit.Lire);
        var r = (await Visibles()).AsNoTracking().Where(v => v.Statut == (statut ?? StatutVehicule.EnService));
        if (categorie != null) r = r.Where(v => v.Categorie == categorie);
        if (depotId != null) r = r.Where(v => v.Equipement!.DepotId == depotId);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim().ToLower(); var im = ParcCalculs.NormaliserImmatriculation(q);
            r = r.Where(v => v.Immatriculation == im || v.Immatriculation.ToLower().Contains(t) || (v.Vin != null && v.Vin.ToLower().Contains(t))
                || v.Equipement!.Code.ToLower().Contains(t) || (v.Equipement.Fabricant != null && v.Equipement.Fabricant.ToLower().Contains(t))
                || (v.Equipement.Modele != null && v.Equipement.Modele.ToLower().Contains(t)));
        }
        if (disponibilite == "pool") r = r.Where(v => v.Pool);
        if (disponibilite == "affectes") r = r.Where(v => db.AffectationsVehicule.Any(a => a.VehiculeId == v.Id && a.Fin == null && a.Type != TypeAffectationVehicule.Pool));
        if (disponibilite == "libres") r = r.Where(v => !db.AffectationsVehicule.Any(a => a.VehiculeId == v.Id && a.Fin == null && a.Type != TypeAffectationVehicule.Pool));
        if (disponibilite == "indisponibles") r = r.Where(v => v.Equipement!.Statut != StatutEquipement.EnService);
        var aujourdhui = DateOnly.FromDateTime(DateTime.Today);
        var alerte = aujourdhui.AddDays((await db.Parametres.AsNoTracking().FirstAsync()).ParcAlerteJours);
        return await r.OrderBy(v => v.Immatriculation).Take(1000).Select(v => new
        {
            v.Id, v.Immatriculation, v.EquipementId, Code = v.Equipement!.Code, Marque = v.Equipement.Fabricant, v.Equipement.Modele, v.Finition,
            Categorie = v.Categorie.ToString(), Energie = v.Energie.ToString(), Propriete = v.Propriete.ToString(), v.Pool, Statut = v.Statut.ToString(),
            Etat = v.Equipement.Statut.ToString(), Km = v.Equipement.Compteur, Site = db.Depots.Where(d => d.Id == v.Equipement.DepotId).Select(d => d.Libelle).FirstOrDefault(),
            Affectation = db.AffectationsVehicule.Where(a => a.VehiculeId == v.Id && a.Fin == null).OrderByDescending(a => a.Debut)
                .Select(a => new { Type = a.Type.ToString(), Employe = a.Employe != null ? a.Employe.Prenom + " " + a.Employe.Nom : null,
                    Service = db.Set<ServiceRh>().Where(s => s.Id == a.ServiceId).Select(s => s.Libelle).FirstOrDefault() }).FirstOrDefault(),
            Alertes = db.EcheancesVehicule.Count(e => e.VehiculeId == v.Id && !e.Renouvelee && e.Fin <= alerte)
                + db.AssurancesVehicule.Count(a => a.VehiculeId == v.Id && !a.Renouvelee && a.Fin <= alerte)
                + (db.AssurancesVehicule.Any(a => a.VehiculeId == v.Id && a.Debut <= aujourdhui && a.Fin >= aujourdhui) ? 0 : 1),
            v.DateReforme,
        }).ToListAsync();
    }

    public async Task<object> Vehicule(int id)
    {
        var p = await Autoriser(ActionDroit.Lire);
        var v = await (await Visibles()).AsNoTracking().Include(x => x.Equipement).Include(x => x.Loueur).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Véhicule introuvable.");
        var e = v.Equipement!;
        var aujourdhui = DateOnly.FromDateTime(DateTime.Today);
        var affectations = await db.AffectationsVehicule.AsNoTracking().Where(a => a.VehiculeId == id).OrderByDescending(a => a.Debut)
            .Select(a => new { a.Id, Type = a.Type.ToString(), a.EmployeId, Employe = a.Employe != null ? a.Employe.Prenom + " " + a.Employe.Nom : null, a.ServiceId,
                Service = db.Set<ServiceRh>().Where(s => s.Id == a.ServiceId).Select(s => s.Libelle).FirstOrDefault(),
                a.Debut, a.Fin, a.KmDebut, a.KmFin, a.EtatDepart, a.EtatRetour, a.Motif, a.Utilisateur }).ToListAsync();
        var encours = affectations.FirstOrDefault(a => a.Fin == null);
        var permis = encours?.EmployeId is { } emp ? await db.PermisConduire.AsNoTracking().Where(x => x.EmployeId == emp).Select(x => new { x.Numero, x.Categories, x.Expiration }).FirstOrDefaultAsync() : null;
        var pleins = await db.PleinsCarburant.AsNoTracking().Where(x => x.VehiculeId == id).OrderBy(x => x.Date).ThenBy(x => x.Kilometrage)
            .Select(x => new { x.Id, x.Date, x.Kilometrage, x.Litres, x.PrixLitre, x.Montant, x.PleinComplet, x.Station, Mode = x.Mode.ToString(),
                Carte = x.Carte != null ? x.Carte.Numero : null, x.Reference, x.Anomalies, Conducteur = x.Conducteur != null ? x.Conducteur.Prenom + " " + x.Conducteur.Nom : null }).ToListAsync();
        var consos = ParcCalculs.Consommations(pleins.Select(x => new PleinCalcul(x.Date, x.Kilometrage, x.Litres, x.PleinComplet)).ToList());
        var ordres = await db.OrdresTravail.AsNoTracking().Where(o => o.EquipementId == e.Id).OrderByDescending(o => o.DatePrevue).Take(100)
            .Select(o => new { o.Id, o.Numero, o.Titre, Type = o.Type.ToString(), Statut = o.Statut.ToString(), o.DatePrevue, o.Fin, o.CoutTotal }).ToListAsync();
        var plans = await db.PlansMaintenance.AsNoTracking().Where(pl => pl.EquipementId == e.Id && pl.Actif)
            .Select(pl => new { pl.Id, pl.Code, pl.Libelle, Periodicite = pl.Periodicite.ToString(), pl.Intervalle, pl.ProchaineDate, pl.ProchainCompteur }).ToListAsync();
        var totaux = await CoutsVehicule(v, null, null);
        return new
        {
            Vehicule = new
            {
                v.Id, v.Immatriculation, v.Vin, Marque = e.Fabricant, e.Modele, v.Finition, Categorie = v.Categorie.ToString(), Energie = v.Energie.ToString(),
                v.PuissanceFiscale, v.Cylindree, v.Places, v.Ptac, v.Couleur, v.DatePremiereCirculation, v.NumeroCarteGrise, v.CarteGriseLe, v.Reservoir,
                v.ConsommationReference, Propriete = v.Propriete.ToString(), v.LoueurId, Loueur = v.Loueur != null ? v.Loueur.RaisonSociale : null, v.ContratLocation,
                v.DebutLocation, v.FinLocation, v.LoyerMensuel, v.KmContractuel, v.Pool, v.UsagePersonnel, Statut = v.Statut.ToString(), v.DateReforme,
                TypeReforme = v.TypeReforme.ToString(), v.KmReforme, v.PrixCession, v.MotifReforme, v.Notes, v.Version,
                v.EquipementId, Code = e.Code, Etat = e.Statut.ToString(), Km = e.Compteur, KmLe = e.CompteurLe, e.DepotId,
                Site = await db.Depots.Where(d => d.Id == e.DepotId).Select(d => d.Libelle).FirstOrDefaultAsync(), e.Localisation,
                e.DateAcquisition, e.FournisseurId, Fournisseur = await db.Tiers.Where(t => t.Id == e.FournisseurId).Select(t => t.RaisonSociale).FirstOrDefaultAsync(),
                e.FactureAchatId, e.CoutAcquisition, e.DateMiseEnService, e.FinGarantie, e.DureeVieAnnees, GestionnaireId = e.ResponsableId,
                Gestionnaire = await db.Employes.Where(x => x.Id == e.ResponsableId).Select(x => x.Prenom + " " + x.Nom).FirstOrDefaultAsync(),
                PermisExige = ParcCalculs.PermisExige(v.Categorie, v.Ptac),
            },
            Affectation = encours, Permis = permis, Affectations = affectations,
            Pleins = pleins.Select((x, i) => new { x.Id, x.Date, x.Kilometrage, x.Litres, x.PrixLitre, x.Montant, x.PleinComplet, x.Station, x.Mode, x.Carte, x.Reference, x.Anomalies, x.Conducteur, Consommation = consos[i] })
                .OrderByDescending(x => x.Date).Take(300).ToList(),
            ConsommationMoyenne = ParcCalculs.ConsommationMoyenne(pleins.Select(x => new PleinCalcul(x.Date, x.Kilometrage, x.Litres, x.PleinComplet)).ToList()),
            Echeances = await db.EcheancesVehicule.AsNoTracking().Where(x => x.VehiculeId == id).OrderByDescending(x => x.Fin)
                .Select(x => new { x.Id, Type = x.Type.ToString(), x.Libelle, x.Debut, x.Fin, x.Montant, x.Reference, x.Organisme, x.Renouvelee, x.Notes }).ToListAsync(),
            Assurances = await db.AssurancesVehicule.AsNoTracking().Where(x => x.VehiculeId == id).OrderByDescending(x => x.Fin)
                .Select(x => new { x.Id, x.AssureurId, Assureur = x.Assureur != null ? x.Assureur.RaisonSociale : x.NomAssureur, x.NomAssureur, x.NumeroPolice, Formule = x.Formule.ToString(),
                    x.Debut, x.Fin, x.Prime, x.Franchise, x.Garanties, x.Attestation, x.Intermediaire, x.Renouvelee }).ToListAsync(),
            Sinistres = await db.SinistresVehicule.AsNoTracking().Where(x => x.VehiculeId == id).OrderByDescending(x => x.Date)
                .Select(x => new { x.Id, x.Numero, x.Date, Type = x.Type.ToString(), Statut = x.Statut.ToString(), Responsabilite = x.Responsabilite.ToString(), x.MontantDegats, x.Indemnite,
                    Conducteur = x.Conducteur != null ? x.Conducteur.Prenom + " " + x.Conducteur.Nom : null }).ToListAsync(),
            Depenses = await db.DepensesVehicule.AsNoTracking().Where(x => x.VehiculeId == id).OrderByDescending(x => x.Date).Take(300)
                .Select(x => new { x.Id, x.Date, Type = x.Type.ToString(), x.Libelle, x.Montant, x.Kilometrage, Fournisseur = x.Fournisseur != null ? x.Fournisseur.RaisonSociale : null,
                    x.FactureAchatId, x.Reference, Conducteur = x.Conducteur != null ? x.Conducteur.Prenom + " " + x.Conducteur.Nom : null, x.ImputeeConducteur }).ToListAsync(),
            Cartes = await db.CartesCarburant.AsNoTracking().Where(c => c.VehiculeId == id).Select(c => new { c.Id, c.Numero, c.Fournisseur, c.PlafondMensuel, c.Expiration, c.Active }).ToListAsync(),
            Ordres = ordres, Plans = plans, Couts = Ligne(totaux),
            Releves = await db.RelevesCompteur.AsNoTracking().Where(r => r.EquipementId == e.Id).OrderByDescending(r => r.Date).Take(50)
                .Select(r => new { r.Date, r.Valeur, r.Notes, r.Utilisateur }).ToListAsync(),
            AlerteJours = p.ParcAlerteJours,
        };
    }

    public async Task<object> Enregistrer(int? id, VehiculeSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        await VerifierDepot(s.DepotId);
        var immat = ParcCalculs.NormaliserImmatriculation(s.Immatriculation);
        if (immat.Length < 3 || immat.Length > 30) throw new ErreurMetier("Saisissez l'immatriculation (ex. 123 TU 4567).");
        var vin = Texte(s.Vin, 17, "Le VIN")?.ToUpperInvariant();
        if (vin != null && !ParcCalculs.VinValide(vin)) throw new ErreurMetier("Le VIN compte 17 caractères (chiffres et lettres, sans I, O ni Q).");
        Vehicule v;
        Equipement e;
        if (id == null)
        {
            v = new Vehicule { CreePar = acces.Login };
            if (s.EquipementId is { } eqId)
            {
                e = await db.Equipements.FirstOrDefaultAsync(x => x.Id == eqId) ?? throw new ErreurMetier("Équipement introuvable.");
                if (await db.Vehicules.AnyAsync(x => x.EquipementId == eqId)) throw new ErreurMetier("Cet équipement est déjà un véhicule du parc.");
                if (e.Statut == StatutEquipement.Reforme) throw new ErreurMetier("Cet équipement est réformé.");
            }
            else e = new Equipement { CreePar = acces.Login, Criticite = CriticiteEquipement.B };
        }
        else
        {
            v = await Fiche(id.Value);
            Version(s.Version, v.Version);
            EnService(v);
            e = v.Equipement!;
        }
        if (await db.Vehicules.AnyAsync(x => x.Immatriculation == immat && x.Id != v.Id)) throw new ErreurMetier($"L'immatriculation {immat} existe déjà.");
        if (vin != null && await db.Vehicules.AnyAsync(x => x.Vin == vin && x.Id != v.Id)) throw new ErreurMetier($"Le VIN {vin} existe déjà.");
        if (s.LoueurId != null && !await db.Tiers.AnyAsync(t => t.Id == s.LoueurId)) throw new ErreurMetier("Loueur introuvable.");
        if (s.FournisseurId != null && !await db.Tiers.AnyAsync(t => t.Id == s.FournisseurId)) throw new ErreurMetier("Fournisseur introuvable.");
        if (s.FactureAchatId != null && !await db.FacturesAchat.AnyAsync(f => f.Id == s.FactureAchatId)) throw new ErreurMetier("Facture fournisseur introuvable.");
        if (s.GestionnaireId != null && !await db.Employes.AnyAsync(x => x.Id == s.GestionnaireId)) throw new ErreurMetier("Gestionnaire introuvable.");
        if (s.DebutLocation != null && s.FinLocation != null && s.FinLocation < s.DebutLocation) throw new ErreurMetier("La fin de location précède son début.");
        // Véhicule loué (crédit-bail, location…) : pas de date d'acquisition propre, c'est le début du contrat qui compte
        var enLocation = s.Propriete != ProprieteVehicule.Propriete;
        var acquisition = enLocation ? s.DebutLocation : s.DateAcquisition;
        if (s.DateMiseEnService != null && acquisition != null && s.DateMiseEnService < acquisition)
            throw new ErreurMetier(enLocation
                ? $"La mise en service ({s.DateMiseEnService:dd/MM/yyyy}) ne peut pas précéder le début de la location ({acquisition:dd/MM/yyyy})."
                : $"La mise en service ({s.DateMiseEnService:dd/MM/yyyy}) ne peut pas précéder l'acquisition ({acquisition:dd/MM/yyyy}).");
        foreach (var (val, champ) in new[] { (s.LoyerMensuel, "Le loyer"), (s.CoutAcquisition, "Le coût d'acquisition"), (s.Reservoir ?? 0, "Le réservoir"),
                     (s.ConsommationReference ?? 0, "La consommation de référence"), (s.KmContractuel ?? 0, "Le kilométrage contractuel"), (s.KmInitial ?? 0, "Le kilométrage") })
            Positif(val, champ);
        var marque = Obligatoire(s.Marque, 120, "La marque");
        var modele = Obligatoire(s.Modele, 120, "Le modèle");
        v.Immatriculation = immat; v.Vin = vin; v.Finition = Texte(s.Finition, 120, "La finition"); v.Categorie = s.Categorie; v.Energie = s.Energie;
        v.PuissanceFiscale = s.PuissanceFiscale; v.Cylindree = s.Cylindree; v.Places = s.Places; v.Ptac = s.Ptac; v.Couleur = Texte(s.Couleur, 40, "La couleur");
        v.DatePremiereCirculation = s.DatePremiereCirculation; v.NumeroCarteGrise = Texte(s.NumeroCarteGrise, 40, "Le n° de carte grise"); v.CarteGriseLe = s.CarteGriseLe;
        v.Reservoir = s.Reservoir; v.ConsommationReference = s.ConsommationReference; v.Propriete = s.Propriete;
        var loue = s.Propriete != ProprieteVehicule.Propriete;
        v.LoueurId = loue ? s.LoueurId : null; v.ContratLocation = loue ? Texte(s.ContratLocation, 80, "Le contrat de location") : null;
        v.DebutLocation = loue ? s.DebutLocation : null; v.FinLocation = loue ? s.FinLocation : null; v.LoyerMensuel = loue ? A3(s.LoyerMensuel) : 0; v.KmContractuel = loue ? s.KmContractuel : null;
        v.Pool = s.Pool; v.UsagePersonnel = s.UsagePersonnel; v.Notes = Texte(s.Notes, 4000, "Les notes");
        v.ModifieLe = DateTime.UtcNow; v.ModifiePar = acces.Login;
        // Équipement GMAO : identité, site, acquisition et compteur
        e.Designation = SupervisionCalculs.Tronquer($"{marque} {modele} — {immat}", 200);
        e.FamilleId ??= await FamilleVehicules();
        e.DepotId = s.DepotId; e.Localisation = Texte(s.Localisation, 200, "L'emplacement"); e.Fabricant = marque; e.Modele = modele; e.NumeroSerie = vin;
        e.AnneeFabrication = s.DatePremiereCirculation?.Year ?? e.AnneeFabrication; e.UniteCompteur = "km";
        e.DateAcquisition = acquisition; e.FournisseurId = s.FournisseurId; e.FactureAchatId = s.FactureAchatId; e.CoutAcquisition = A3(s.CoutAcquisition);
        e.DateMiseEnService = s.DateMiseEnService; e.FinGarantie = s.FinGarantie; e.DureeVieAnnees = s.DureeVieAnnees; e.ResponsableId = s.GestionnaireId;
        e.ReferenceAcquisition = Texte(loue ? s.ContratLocation : e.ReferenceAcquisition, 120, "La référence");
        e.ModifieLe = DateTime.UtcNow; e.ModifiePar = acces.Login;
        await using var tx = await db.Database.BeginTransactionAsync();
        if (e.Id == 0)
        {
            e.Code = await sequences.Code("EQP", null, c => db.Equipements.AnyAsync(x => x.Code == c));
            db.Equipements.Add(e);
        }
        else e.Version++;
        await db.SaveChangesAsync();
        if (id == null)
        {
            v.EquipementId = e.Id;
            db.Vehicules.Add(v);
            await db.SaveChangesAsync();
            Evenement(v, TypeEvenementVehicule.Creation, $"Entrée au parc : {marque} {modele}, {immat}" + (s.EquipementId != null ? $" (équipement {e.Code})" : ""), s.KmInitial ?? e.Compteur);
            if (s.KmInitial is { } km && km > e.Compteur) await gmao.ReleveInterne(e, km, null, "Kilométrage à l'entrée au parc");
        }
        else
        {
            v.Version++;
            Evenement(v, TypeEvenementVehicule.Modification, "Fiche modifiée");
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { v.Id, v.Immatriculation, v.EquipementId, v.Version };
    }

    /// <summary>Suppression d'une fiche saisie par erreur : seulement sans historique (pleins, affectations, sinistres, ordres de travail…).</summary>
    public async Task<object> Supprimer(int id)
    {
        await Autoriser(ActionDroit.Supprimer);
        var v = await Fiche(id);
        if (await db.PleinsCarburant.AnyAsync(x => x.VehiculeId == id) || await db.AffectationsVehicule.AnyAsync(x => x.VehiculeId == id)
            || await db.SinistresVehicule.AnyAsync(x => x.VehiculeId == id) || await db.DepensesVehicule.AnyAsync(x => x.VehiculeId == id)
            || await db.ReservationsVehicule.AnyAsync(x => x.VehiculeId == id) || await db.OrdresTravail.AnyAsync(o => o.EquipementId == v.EquipementId)
            || await db.Immobilisations.AnyAsync(i => i.EquipementId == v.EquipementId))
            throw new ErreurMetier("Ce véhicule a un historique : réformez-le au lieu de le supprimer.");
        await using var tx = await db.Database.BeginTransactionAsync();
        db.EcheancesVehicule.RemoveRange(db.EcheancesVehicule.Where(x => x.VehiculeId == id));
        db.AssurancesVehicule.RemoveRange(db.AssurancesVehicule.Where(x => x.VehiculeId == id));
        db.EvenementsVehicule.RemoveRange(db.EvenementsVehicule.Where(x => x.VehiculeId == id));
        foreach (var c in await db.CartesCarburant.Where(x => x.VehiculeId == id).ToListAsync()) c.VehiculeId = null;
        db.Vehicules.Remove(v);
        await db.SaveChangesAsync();
        var autres = await db.PlansMaintenance.AnyAsync(x => x.EquipementId == v.EquipementId) || await db.DemandesIntervention.AnyAsync(x => x.EquipementId == v.EquipementId);
        if (!autres)
        {
            db.RelevesCompteur.RemoveRange(db.RelevesCompteur.Where(x => x.EquipementId == v.EquipementId));
            db.Equipements.Remove(v.Equipement!);
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();
        return new { Supprime = true };
    }

    public async Task<object> Releve(int id, KmSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        var v = await Fiche(id);
        EnService(v);
        await gmao.ReleveInterne(v.Equipement!, s.Km, s.Date, Texte(s.Notes, 500, "La note") ?? "Relevé du parc automobile");
        await db.SaveChangesAsync();
        return new { v.Id, Km = v.Equipement!.Compteur };
    }

    // ───────────── Affectations ─────────────

    /// <summary>Nouvelle affectation : l'affectation en cours est close à la même date ; le permis du conducteur est contrôlé.</summary>
    public async Task<object> Affecter(int id, AffectationVehiculeSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        var v = await Fiche(id);
        Version(s.Version, v.Version);
        EnService(v);
        var debut = s.Debut ?? DateTime.UtcNow;
        if (debut > DateTime.UtcNow.AddDays(1)) throw new ErreurMetier("L'affectation ne peut pas commencer dans le futur.");
        if (s.Type == TypeAffectationVehicule.Nominative && s.EmployeId == null) throw new ErreurMetier("Choisissez le conducteur attitré.");
        if (s.Type == TypeAffectationVehicule.Service && s.ServiceId == null) throw new ErreurMetier("Choisissez le service.");
        if (s.EmployeId != null)
        {
            if (!await db.Employes.AnyAsync(x => x.Id == s.EmployeId && x.Statut == StatutEmploye.Actif)) throw new ErreurMetier("Conducteur introuvable ou inactif.");
            await VerifierPermis(s.EmployeId.Value, v, debut);
            var autre = await db.AffectationsVehicule.Where(a => a.EmployeId == s.EmployeId && a.Fin == null && a.VehiculeId != id && a.Type == TypeAffectationVehicule.Nominative)
                .Select(a => a.Vehicule!.Immatriculation).FirstOrDefaultAsync();
            if (autre != null && s.Type == TypeAffectationVehicule.Nominative) throw new ErreurMetier($"Ce conducteur a déjà le véhicule {autre} : terminez cette affectation d'abord.");
        }
        if (s.ServiceId != null && !await db.Set<ServiceRh>().AnyAsync(x => x.Id == s.ServiceId)) throw new ErreurMetier("Service introuvable.");
        var km = s.Km ?? v.Equipement!.Compteur;
        Positif(km, "Le kilométrage");
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var a in await db.AffectationsVehicule.Where(x => x.VehiculeId == id && x.Fin == null).ToListAsync())
        {
            if (a.Debut > debut) throw new ErreurMetier("L'affectation en cours a commencé après cette date.");
            a.Fin = debut; a.KmFin = km;
        }
        await Kilometrage(v, km, debut, "Affectation");
        var n = new AffectationVehicule
        {
            VehiculeId = id, Type = s.Type, EmployeId = s.Type == TypeAffectationVehicule.Pool ? null : s.EmployeId, ServiceId = s.ServiceId,
            Debut = debut, KmDebut = km, EtatDepart = Texte(s.Etat, 1000, "L'état au départ"), Motif = Texte(s.Motif, 500, "Le motif"), Utilisateur = acces.Login,
        };
        db.AffectationsVehicule.Add(n);
        if (s.Type == TypeAffectationVehicule.Pool) v.Pool = true;
        v.Version++;
        var qui = s.EmployeId != null ? await db.Employes.Where(x => x.Id == s.EmployeId).Select(x => x.Prenom + " " + x.Nom).FirstAsync()
            : s.ServiceId != null ? await db.Set<ServiceRh>().Where(x => x.Id == s.ServiceId).Select(x => x.Libelle).FirstAsync() : "pool";
        Evenement(v, TypeEvenementVehicule.Affectation, $"Affecté : {qui}", km, debut);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { n.Id, v.Version };
    }

    public async Task<object> FinAffectation(int id, FinAffectationSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        var v = await Fiche(id);
        Version(s.Version, v.Version);
        var a = await db.AffectationsVehicule.Where(x => x.VehiculeId == id && x.Fin == null).OrderByDescending(x => x.Debut).FirstOrDefaultAsync()
            ?? throw new ErreurMetier("Ce véhicule n'a pas d'affectation en cours.");
        var fin = s.Date ?? DateTime.UtcNow;
        if (fin < a.Debut) throw new ErreurMetier("Le retour précède la remise du véhicule.");
        var km = s.Km ?? v.Equipement!.Compteur;
        if (a.KmDebut != null && km < a.KmDebut) throw new ErreurMetier($"Kilométrage inférieur à celui de la remise ({a.KmDebut:0} km).");
        await using var tx = await db.Database.BeginTransactionAsync();
        a.Fin = fin; a.KmFin = km; a.EtatRetour = Texte(s.Etat, 1000, "L'état au retour");
        await Kilometrage(v, km, fin, "Fin d'affectation");
        v.Version++;
        Evenement(v, TypeEvenementVehicule.FinAffectation, $"Fin d'affectation ({(km - (a.KmDebut ?? km)):0} km parcourus)", km, fin);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { a.Id, v.Version };
    }

    public async Task<object> Conducteurs()
    {
        await Autoriser(ActionDroit.Lire);
        var aujourdhui = DateOnly.FromDateTime(DateTime.Today);
        return await db.Employes.AsNoTracking().Where(e => e.Statut == StatutEmploye.Actif).OrderBy(e => e.Nom).Select(e => new
        {
            e.Id, Nom = e.Prenom + " " + e.Nom, e.Matricule,
            Permis = db.PermisConduire.Where(p => p.EmployeId == e.Id).Select(p => new { p.Id, p.Numero, p.Categories, p.Delivrance, p.Expiration, p.Notes }).FirstOrDefault(),
            Vehicule = db.AffectationsVehicule.Where(a => a.EmployeId == e.Id && a.Fin == null).Select(a => new { a.VehiculeId, a.Vehicule!.Immatriculation }).FirstOrDefault(),
            Sinistres = db.SinistresVehicule.Count(s => s.ConducteurId == e.Id && s.Responsabilite == ResponsabiliteSinistre.Responsable),
            Amendes = db.DepensesVehicule.Count(d => d.ConducteurId == e.Id && d.Type == TypeDepenseVehicule.Amende),
        }).ToListAsync();
    }

    public async Task<object> EnregistrerPermis(PermisSaisie s)
    {
        await Autoriser(ActionDroit.Modifier);
        if (!await db.Employes.AnyAsync(e => e.Id == s.EmployeId)) throw new ErreurMetier("Employé introuvable.");
        if (s.Delivrance != null && s.Expiration != null && s.Expiration < s.Delivrance) throw new ErreurMetier("L'expiration précède la délivrance.");
        var p = await db.PermisConduire.FirstOrDefaultAsync(x => x.EmployeId == s.EmployeId);
        if (p == null) { p = new PermisConduire { EmployeId = s.EmployeId }; db.PermisConduire.Add(p); }
        p.Numero = Obligatoire(s.Numero, 40, "Le n° de permis");
        var cats = (s.Categories ?? "").ToUpperInvariant().Split([',', ';', ' ', '/'], StringSplitOptions.RemoveEmptyEntries).Distinct().ToList();
        if (cats.Count == 0) throw new ErreurMetier("Indiquez au moins une catégorie (B, C, D…).");
        p.Categories = SupervisionCalculs.Tronquer(string.Join(", ", cats), 60);
        p.Delivrance = s.Delivrance; p.Expiration = s.Expiration; p.Notes = Texte(s.Notes, 500, "La note");
        await db.SaveChangesAsync();
        return new { p.Id };
    }

    // ───────────── Carburant ─────────────

    public async Task<object> Pleins(int? vehiculeId, DateOnly? du, DateOnly? au, bool anomalies = false)
    {
        await Autoriser(ActionDroit.Lire);
        var ids = await (await Visibles()).Select(v => v.Id).ToListAsync();
        var d1 = (du ?? DateOnly.FromDateTime(DateTime.Today.AddMonths(-1))).ToDateTime(TimeOnly.MinValue);
        var d2 = (au ?? DateOnly.FromDateTime(DateTime.Today)).ToDateTime(TimeOnly.MaxValue);
        var r = db.PleinsCarburant.AsNoTracking().Where(x => ids.Contains(x.VehiculeId) && x.Date >= d1 && x.Date <= d2);
        if (vehiculeId != null) r = r.Where(x => x.VehiculeId == vehiculeId);
        if (anomalies) r = r.Where(x => x.Anomalies != null);
        var lignes = await r.OrderByDescending(x => x.Date).Take(2000).Select(x => new
        {
            x.Id, x.VehiculeId, x.Vehicule!.Immatriculation, x.Date, x.Kilometrage, x.Litres, x.PrixLitre, x.Montant, x.PleinComplet, x.Station, Mode = x.Mode.ToString(),
            Carte = x.Carte != null ? x.Carte.Numero : null, x.Reference, x.Anomalies, Conducteur = x.Conducteur != null ? x.Conducteur.Prenom + " " + x.Conducteur.Nom : null,
        }).ToListAsync();
        return new { Lignes = lignes, Litres = lignes.Sum(x => x.Litres), Montant = lignes.Sum(x => x.Montant), Anomalies = lignes.Count(x => x.Anomalies != null) };
    }

    public async Task<object> AjouterPlein(PleinSaisie s)
    {
        var p = await Autoriser(ActionDroit.Creer);
        var v = await Fiche(s.VehiculeId);
        EnService(v);
        await using var tx = await db.Database.BeginTransactionAsync();
        var plein = await CreerPlein(v, s, p);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { plein.Id, plein.Anomalies };
    }

    async Task<PleinCarburant> CreerPlein(Vehicule v, PleinSaisie s, Parametres p)
    {
        Positif(s.Litres, "La quantité (litres)", true);
        Positif(s.Kilometrage, "Le kilométrage", true);
        if (s.Date > DateTime.UtcNow.AddHours(14)) throw new ErreurMetier("Le plein ne peut pas être daté dans le futur.");
        var prix = s.PrixLitre ?? (s.Montant is { } m ? m / s.Litres : throw new ErreurMetier("Indiquez le prix au litre ou le montant."));
        Positif(prix, "Le prix au litre", true);
        var montant = A3(s.Montant ?? prix * s.Litres);
        if (s.CarteId != null)
        {
            var c = await db.CartesCarburant.FirstOrDefaultAsync(x => x.Id == s.CarteId) ?? throw new ErreurMetier("Carte carburant introuvable.");
            if (!c.Active) throw new ErreurMetier($"La carte {c.Numero} est désactivée.");
        }
        var reference = Texte(s.Reference, 80, "La référence");
        if (reference != null && await db.PleinsCarburant.AnyAsync(x => x.Reference == reference && x.VehiculeId == v.Id && x.Date.Date == s.Date.Date))
            throw new ErreurMetier($"Le plein de référence {reference} est déjà enregistré.");
        var conducteur = s.ConducteurId ?? await ConducteurA(v.Id, s.Date);
        // Anomalies : plein précédent (dans l'ordre des dates) et consommation de l'intervalle
        var avant = await db.PleinsCarburant.AsNoTracking().Where(x => x.VehiculeId == v.Id && x.Date <= s.Date).OrderBy(x => x.Date).ThenBy(x => x.Kilometrage)
            .Select(x => new { x.Date, x.Kilometrage, x.Litres, x.PleinComplet }).ToListAsync();
        var serie = avant.Select(x => new PleinCalcul(x.Date, x.Kilometrage, x.Litres, x.PleinComplet)).Append(new PleinCalcul(s.Date, s.Kilometrage, s.Litres, s.PleinComplet)).ToList();
        var conso = ParcCalculs.Consommations(serie).Last();
        var anomalies = ParcCalculs.Anomalies(avant.LastOrDefault()?.Kilometrage, s.Kilometrage, s.Litres, v.Reservoir, conso, v.ConsommationReference, p.ParcEcartConsommation);
        if (s.CarteId != null)
        {
            var c = await db.CartesCarburant.AsNoTracking().FirstAsync(x => x.Id == s.CarteId);
            if (c.VehiculeId != null && c.VehiculeId != v.Id) anomalies.Add("Carte affectée à un autre véhicule");
            if (c.PlafondMensuel is > 0)
            {
                var debut = new DateTime(s.Date.Year, s.Date.Month, 1);
                var cumul = await db.PleinsCarburant.Where(x => x.CarteId == c.Id && x.Date >= debut && x.Date < debut.AddMonths(1)).SumAsync(x => (decimal?)x.Montant) ?? 0;
                if (cumul + montant > c.PlafondMensuel) anomalies.Add($"Plafond mensuel de la carte dépassé ({c.PlafondMensuel:0.###})");
            }
        }
        var plein = new PleinCarburant
        {
            VehiculeId = v.Id, Date = s.Date, ConducteurId = conducteur, Kilometrage = s.Kilometrage, Litres = Math.Round(s.Litres, 2), PrixLitre = Math.Round(prix, 3),
            Montant = montant, PleinComplet = s.PleinComplet, Energie = v.Energie, Station = Texte(s.Station, 120, "La station"), Mode = s.Mode, CarteId = s.CarteId,
            Reference = reference, Anomalies = anomalies.Count == 0 ? null : SupervisionCalculs.Tronquer(string.Join(" ; ", anomalies), 1000), Utilisateur = acces.Login,
        };
        db.PleinsCarburant.Add(plein);
        await Kilometrage(v, s.Kilometrage, s.Date, "Plein de carburant");
        return plein;
    }

    public async Task<object> SupprimerPlein(int id)
    {
        await Autoriser(ActionDroit.Supprimer);
        var ids = await (await Visibles()).Select(v => v.Id).ToListAsync();
        var p = await db.PleinsCarburant.FirstOrDefaultAsync(x => x.Id == id && ids.Contains(x.VehiculeId)) ?? throw new ErreurMetier("Plein introuvable.");
        db.PleinsCarburant.Remove(p);
        await db.SaveChangesAsync();
        return new { Supprime = true };
    }

    /// <summary>
    /// Import d'un relevé de cartes carburant (CSV ; ou ,) : colonnes reconnues par leur en-tête (date, immatriculation ou carte, litres,
    /// montant ou prix, kilométrage, station, référence). Les lignes déjà importées (même référence) sont ignorées.
    /// </summary>
    public async Task<object> ImporterPleins(ImportCarburantSaisie s)
    {
        var p = await Autoriser(ActionDroit.Creer);
        var lignes = (s.Contenu ?? "").Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lignes.Length < 2) throw new ErreurMetier("Le fichier doit contenir une ligne d'en-tête et au moins une ligne.");
        if (lignes.Length > 5001) throw new ErreurMetier("5 000 lignes au plus par import.");
        var sep = lignes[0].Count(c => c == ';') >= lignes[0].Count(c => c == ',') ? ';' : ',';
        string Cle(string h) => new string(h.Trim().Trim('"').ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c)).ToArray());
        var entetes = lignes[0].Split(sep).Select(Cle).ToList();
        int Col(params string[] noms) => entetes.FindIndex(h => noms.Any(n => h == n || h.StartsWith(n)));
        int cDate = Col("date"), cImmat = Col("immatriculation", "immat", "vehicule", "matricule", "plaque"), cCarte = Col("carte", "numerocarte", "card"),
            cLitres = Col("litres", "quantite", "qte", "volume", "litre"), cMontant = Col("montant", "total", "ttc", "amount"), cPrix = Col("prix", "pu", "prixunitaire"),
            cKm = Col("kilometrage", "km", "compteur", "odometre"), cStation = Col("station", "lieu", "site"), cRef = Col("reference", "ref", "transaction", "ticket", "numero");
        if (cDate < 0 || cLitres < 0 || (cImmat < 0 && cCarte < 0) || (cMontant < 0 && cPrix < 0) || cKm < 0)
            throw new ErreurMetier("Colonnes attendues : date, immatriculation (ou carte), litres, montant (ou prix), kilométrage ; facultatives : station, référence.");
        var vehicules = await (await Visibles()).Include(v => v.Equipement).Where(v => v.Statut == StatutVehicule.EnService).ToListAsync();
        var cartes = await db.CartesCarburant.AsNoTracking().ToListAsync();
        int importes = 0, ignores = 0;
        var erreurs = new List<string>();
        static decimal? Nombre(string? t)
        {
            t = t?.Trim().Trim('"').Replace(" ", "").Replace(" ", "");
            if (string.IsNullOrEmpty(t)) return null;
            if (t.Contains(',') && t.Contains('.')) t = t.LastIndexOf(',') > t.LastIndexOf('.') ? t.Replace(".", "").Replace(',', '.') : t.Replace(",", "");
            else t = t.Replace(',', '.');
            return decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;
        }
        static DateTime? DateDe(string? t)
        {
            t = t?.Trim().Trim('"');
            string[] formats = ["dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm", "dd/MM/yyyy", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd", "dd-MM-yyyy", "dd.MM.yyyy"];
            return DateTime.TryParseExact(t, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        }
        await using var tx = await db.Database.BeginTransactionAsync();
        for (var i = 1; i < lignes.Length; i++)
        {
            var c = lignes[i].Split(sep);
            string? Val(int k) => k >= 0 && k < c.Length ? c[k].Trim().Trim('"') : null;
            try
            {
                var date = DateDe(Val(cDate)) ?? throw new ErreurMetier("date illisible");
                var carte = cCarte >= 0 ? cartes.FirstOrDefault(x => x.Numero == Val(cCarte)) : null;
                var immat = cImmat >= 0 ? ParcCalculs.NormaliserImmatriculation(Val(cImmat)) : null;
                var v = vehicules.FirstOrDefault(x => immat != null && x.Immatriculation == immat) ?? (carte?.VehiculeId is { } vid ? vehicules.FirstOrDefault(x => x.Id == vid) : null)
                    ?? throw new ErreurMetier($"véhicule introuvable ({immat ?? Val(cCarte)})");
                var reference = Val(cRef);
                if (!string.IsNullOrEmpty(reference) && await db.PleinsCarburant.AnyAsync(x => x.Reference == reference && x.VehiculeId == v.Id)) { ignores++; continue; }
                var litres = Nombre(Val(cLitres)) ?? throw new ErreurMetier("litres illisibles");
                var km = Nombre(Val(cKm)) ?? throw new ErreurMetier("kilométrage illisible");
                await CreerPlein(v, new PleinSaisie(v.Id, date, km, litres, Nombre(Val(cPrix)), Nombre(Val(cMontant)), true, Val(cStation), ModePaiementCarburant.Carte,
                    carte?.Id, string.IsNullOrEmpty(reference) ? null : reference), p);
                await db.SaveChangesAsync();
                importes++;
            }
            catch (ErreurMetier ex)
            {
                if (erreurs.Count < 100) erreurs.Add($"Ligne {i + 1} : {ex.Message}");
                db.ChangeTracker.Clear();
                vehicules = await (await Visibles()).Include(v => v.Equipement).Where(v => v.Statut == StatutVehicule.EnService).ToListAsync();
            }
        }
        await tx.CommitAsync();
        return new { Importes = importes, Ignores = ignores, Erreurs = erreurs };
    }

    public async Task<object> Cartes()
    {
        await Autoriser(ActionDroit.Lire);
        var debut = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        return await db.CartesCarburant.AsNoTracking().OrderBy(c => c.Numero).Select(c => new
        {
            c.Id, c.Numero, c.Fournisseur, c.VehiculeId, Vehicule = c.Vehicule != null ? c.Vehicule.Immatriculation : null, c.EmployeId,
            Employe = db.Employes.Where(e => e.Id == c.EmployeId).Select(e => e.Prenom + " " + e.Nom).FirstOrDefault(), c.PlafondMensuel, c.Expiration, c.Active,
            ConsommeMois = db.PleinsCarburant.Where(p => p.CarteId == c.Id && p.Date >= debut).Sum(p => (decimal?)p.Montant) ?? 0,
        }).ToListAsync();
    }

    public async Task<object> EnregistrerCarte(int? id, CarteCarburantSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        var c = id == null ? new CarteCarburant() : await db.CartesCarburant.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Carte introuvable.");
        c.Numero = Obligatoire(s.Numero, 40, "Le n° de carte").Replace(" ", "");
        if (await db.CartesCarburant.AnyAsync(x => x.Numero == c.Numero && x.Id != c.Id)) throw new ErreurMetier("Ce n° de carte existe déjà.");
        if (s.VehiculeId != null) await Fiche(s.VehiculeId.Value);
        if (s.EmployeId != null && !await db.Employes.AnyAsync(e => e.Id == s.EmployeId)) throw new ErreurMetier("Employé introuvable.");
        if (s.PlafondMensuel is { } pl) Positif(pl, "Le plafond");
        c.Fournisseur = Texte(s.Fournisseur, 80, "Le fournisseur"); c.VehiculeId = s.VehiculeId; c.EmployeId = s.EmployeId; c.PlafondMensuel = s.PlafondMensuel;
        c.Expiration = s.Expiration; c.Active = s.Active;
        if (id == null) db.CartesCarburant.Add(c);
        await db.SaveChangesAsync();
        return new { c.Id };
    }

    // ───────────── Échéances réglementaires et assurances ─────────────

    public async Task<object> Echeances(string? etat, int? vehiculeId)
    {
        var p = await Autoriser(ActionDroit.Lire);
        var ids = await (await Visibles()).Where(v => v.Statut == StatutVehicule.EnService).Select(v => v.Id).ToListAsync();
        var aujourdhui = DateOnly.FromDateTime(DateTime.Today);
        var ech = await db.EcheancesVehicule.AsNoTracking().Where(x => ids.Contains(x.VehiculeId) && !x.Renouvelee && (vehiculeId == null || x.VehiculeId == vehiculeId))
            .Select(x => new { x.Id, Nature = "Echeance", x.VehiculeId, x.Vehicule!.Immatriculation, Type = x.Type.ToString(), x.Libelle, x.Debut, x.Fin, x.Montant, x.Reference, x.Organisme })
            .ToListAsync();
        var ass = await db.AssurancesVehicule.AsNoTracking().Where(x => ids.Contains(x.VehiculeId) && !x.Renouvelee && (vehiculeId == null || x.VehiculeId == vehiculeId))
            .Select(x => new { x.Id, Nature = "Assurance", x.VehiculeId, x.Vehicule!.Immatriculation, Type = "Assurance", Libelle = (string?)(x.Assureur != null ? x.Assureur.RaisonSociale : x.NomAssureur),
                Debut = (DateOnly?)x.Debut, x.Fin, Montant = x.Prime, Reference = (string?)x.NumeroPolice, Organisme = (string?)x.Intermediaire }).ToListAsync();
        var tout = ech.Concat(ass).Select(x => new { x.Id, x.Nature, x.VehiculeId, x.Immatriculation, x.Type, x.Libelle, x.Debut, x.Fin, x.Montant, x.Reference, x.Organisme,
            Etat = ParcCalculs.Etat(x.Fin, aujourdhui, p.ParcAlerteJours).ToString(), Jours = x.Fin.DayNumber - aujourdhui.DayNumber })
            .Where(x => etat == null || x.Etat == etat).OrderBy(x => x.Fin).ToList();
        return tout;
    }

    public async Task<object> EnregistrerEcheance(int? id, EcheanceVehiculeSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        var v = await Fiche(s.VehiculeId);
        EnService(v);
        if (s.Debut != null && s.Fin < s.Debut) throw new ErreurMetier("La fin de validité précède son début.");
        Positif(s.Montant, "Le montant");
        var e = id == null ? new EcheanceVehicule() : await db.EcheancesVehicule.FirstOrDefaultAsync(x => x.Id == id && x.VehiculeId == v.Id) ?? throw new ErreurMetier("Échéance introuvable.");
        e.VehiculeId = v.Id; e.Type = s.Type; e.Libelle = Texte(s.Libelle, 120, "Le libellé"); e.Debut = s.Debut; e.Fin = s.Fin; e.Montant = A3(s.Montant);
        e.Reference = Texte(s.Reference, 80, "La référence"); e.Organisme = Texte(s.Organisme, 120, "L'organisme"); e.Notes = Texte(s.Notes, 1000, "Les notes");
        if (s.Type == TypeEcheanceVehicule.Autre && e.Libelle == null) throw new ErreurMetier("Précisez le libellé de l'échéance.");
        await using var tx = await db.Database.BeginTransactionAsync();
        if (id == null)
        {
            db.EcheancesVehicule.Add(e);
            // Renouvellement : l'échéance précédente du même type n'alerte plus
            foreach (var x in await db.EcheancesVehicule.Where(x => x.VehiculeId == v.Id && x.Type == s.Type && !x.Renouvelee && x.Fin <= s.Fin
                         && (s.Type != TypeEcheanceVehicule.Autre || x.Libelle == e.Libelle)).ToListAsync()) x.Renouvelee = true;
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { e.Id };
    }

    public async Task<object> SupprimerEcheance(int id)
    {
        await Autoriser(ActionDroit.Supprimer);
        var ids = await (await Visibles()).Select(v => v.Id).ToListAsync();
        var e = await db.EcheancesVehicule.FirstOrDefaultAsync(x => x.Id == id && ids.Contains(x.VehiculeId)) ?? throw new ErreurMetier("Échéance introuvable.");
        db.EcheancesVehicule.Remove(e);
        await db.SaveChangesAsync();
        return new { Supprime = true };
    }

    public async Task<object> EnregistrerAssurance(int? id, AssuranceSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        var v = await Fiche(s.VehiculeId);
        EnService(v);
        if (s.Fin < s.Debut) throw new ErreurMetier("La fin du contrat précède son début.");
        Positif(s.Prime, "La prime"); Positif(s.Franchise, "La franchise");
        if (s.AssureurId == null && string.IsNullOrWhiteSpace(s.NomAssureur)) throw new ErreurMetier("Choisissez l'assureur.");
        if (s.AssureurId != null && !await db.Tiers.AnyAsync(t => t.Id == s.AssureurId)) throw new ErreurMetier("Assureur introuvable.");
        var a = id == null ? new AssuranceVehicule() : await db.AssurancesVehicule.FirstOrDefaultAsync(x => x.Id == id && x.VehiculeId == v.Id) ?? throw new ErreurMetier("Contrat introuvable.");
        a.VehiculeId = v.Id; a.AssureurId = s.AssureurId; a.NomAssureur = Texte(s.NomAssureur, 120, "L'assureur"); a.NumeroPolice = Obligatoire(s.NumeroPolice, 60, "Le n° de police");
        a.Formule = s.Formule; a.Debut = s.Debut; a.Fin = s.Fin; a.Prime = A3(s.Prime); a.Franchise = A3(s.Franchise); a.Garanties = Texte(s.Garanties, 2000, "Les garanties");
        a.Attestation = Texte(s.Attestation, 60, "L'attestation"); a.Intermediaire = Texte(s.Intermediaire, 120, "L'intermédiaire");
        await using var tx = await db.Database.BeginTransactionAsync();
        if (id == null)
        {
            db.AssurancesVehicule.Add(a);
            foreach (var x in await db.AssurancesVehicule.Where(x => x.VehiculeId == v.Id && !x.Renouvelee && x.Fin <= s.Fin).ToListAsync()) x.Renouvelee = true;
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { a.Id };
    }

    public async Task<object> SupprimerAssurance(int id)
    {
        await Autoriser(ActionDroit.Supprimer);
        var ids = await (await Visibles()).Select(v => v.Id).ToListAsync();
        var a = await db.AssurancesVehicule.FirstOrDefaultAsync(x => x.Id == id && ids.Contains(x.VehiculeId)) ?? throw new ErreurMetier("Contrat introuvable.");
        if (await db.SinistresVehicule.AnyAsync(s => s.AssuranceId == id)) throw new ErreurMetier("Un sinistre est rattaché à ce contrat.");
        db.AssurancesVehicule.Remove(a);
        await db.SaveChangesAsync();
        return new { Supprime = true };
    }

    // ───────────── Sinistres ─────────────

    public async Task<object> Sinistres(StatutSinistre? statut, int? vehiculeId, bool ouverts = false)
    {
        await Autoriser(ActionDroit.Lire);
        var ids = await (await Visibles()).Select(v => v.Id).ToListAsync();
        var r = db.SinistresVehicule.AsNoTracking().Where(x => ids.Contains(x.VehiculeId));
        if (statut != null) r = r.Where(x => x.Statut == statut);
        if (ouverts) r = r.Where(x => x.Statut != StatutSinistre.Clos && x.Statut != StatutSinistre.SansSuite);
        if (vehiculeId != null) r = r.Where(x => x.VehiculeId == vehiculeId);
        return await r.OrderByDescending(x => x.Date).Take(1000).Select(x => new
        {
            x.Id, x.Numero, x.VehiculeId, x.Vehicule!.Immatriculation, x.Date, x.Lieu, Type = x.Type.ToString(), Statut = x.Statut.ToString(),
            Responsabilite = x.Responsabilite.ToString(), Conducteur = x.Conducteur != null ? x.Conducteur.Prenom + " " + x.Conducteur.Nom : null,
            x.MontantDegats, x.Franchise, x.Indemnite, x.NumeroDossier, x.VehiculeImmobilise, x.DemandeInterventionId,
        }).ToListAsync();
    }

    public async Task<object> Sinistre(int id)
    {
        await Autoriser(ActionDroit.Lire);
        var ids = await (await Visibles()).Select(v => v.Id).ToListAsync();
        var s = await db.SinistresVehicule.AsNoTracking().Include(x => x.Vehicule).Include(x => x.Conducteur).FirstOrDefaultAsync(x => x.Id == id && ids.Contains(x.VehiculeId))
            ?? throw new ErreurMetier("Sinistre introuvable.");
        var demande = s.DemandeInterventionId == null ? null : await db.DemandesIntervention.AsNoTracking().Where(d => d.Id == s.DemandeInterventionId)
            .Select(d => new { d.Id, d.Numero, Statut = d.Statut.ToString(), d.OrdreTravailId,
                Ordre = db.OrdresTravail.Where(o => o.Id == d.OrdreTravailId).Select(o => new { o.Numero, Statut = o.Statut.ToString(), o.CoutTotal }).FirstOrDefault() }).FirstOrDefaultAsync();
        return new
        {
            s.Id, s.Numero, s.VehiculeId, s.Vehicule!.Immatriculation, s.Date, s.Lieu, Type = s.Type.ToString(), s.ConducteurId, Conducteur = Nom(s.Conducteur), s.Description,
            s.TiersImplique, s.ConstatAmiable, s.Blesses, s.VehiculeImmobilise, Responsabilite = s.Responsabilite.ToString(), s.AssuranceId, s.DeclareLe, s.NumeroDossier,
            s.Expert, s.ExpertiseLe, s.MontantDegats, s.Franchise, s.Indemnite, s.IndemniseLe, s.RetenueConducteur, Statut = s.Statut.ToString(), s.Notes, s.Version,
            s.DemandeInterventionId, Demande = demande, s.CreeLe, s.CreePar,
            ResteACharge = Math.Max(0, s.MontantDegats - s.Indemnite),
            Assurances = await db.AssurancesVehicule.AsNoTracking().Where(a => a.VehiculeId == s.VehiculeId).OrderByDescending(a => a.Fin)
                .Select(a => new { a.Id, a.NumeroPolice, Assureur = a.Assureur != null ? a.Assureur.RaisonSociale : a.NomAssureur, a.Debut, a.Fin, a.Franchise }).ToListAsync(),
        };
    }

    public async Task<object> EnregistrerSinistre(int? id, SinistreSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        var v = await Fiche(s.VehiculeId);
        if (id == null) EnService(v);
        if (s.Date > DateTime.UtcNow.AddHours(14)) throw new ErreurMetier("Le sinistre ne peut pas être daté dans le futur.");
        foreach (var (val, champ) in new[] { (s.MontantDegats, "Le montant des dégâts"), (s.Franchise, "La franchise"), (s.Indemnite, "L'indemnité"), (s.RetenueConducteur, "La retenue") })
            Positif(val, champ);
        if (s.AssuranceId != null && !await db.AssurancesVehicule.AnyAsync(a => a.Id == s.AssuranceId && a.VehiculeId == v.Id)) throw new ErreurMetier("Contrat d'assurance introuvable pour ce véhicule.");
        if (s.Statut == StatutSinistre.Indemnise && s.Indemnite <= 0) throw new ErreurMetier("Indiquez le montant de l'indemnité reçue.");
        SinistreVehicule x;
        await using var tx = await db.Database.BeginTransactionAsync();
        if (id == null)
        {
            x = new SinistreVehicule { Numero = await sequences.Suivant("SIN", DateOnly.FromDateTime(s.Date)), CreePar = acces.Login };
            db.SinistresVehicule.Add(x);
        }
        else
        {
            var ids = await (await Visibles()).Select(w => w.Id).ToListAsync();
            x = await db.SinistresVehicule.FirstOrDefaultAsync(y => y.Id == id && ids.Contains(y.VehiculeId)) ?? throw new ErreurMetier("Sinistre introuvable.");
            Version(s.Version, x.Version);
            x.Version++;
        }
        x.VehiculeId = v.Id; x.Date = s.Date; x.Lieu = Texte(s.Lieu, 200, "Le lieu"); x.Type = s.Type;
        x.ConducteurId = s.ConducteurId ?? (id == null ? await ConducteurA(v.Id, s.Date) : x.ConducteurId);
        x.Description = Obligatoire(s.Description, 4000, "La description des faits"); x.TiersImplique = Texte(s.TiersImplique, 1000, "Le tiers impliqué");
        x.ConstatAmiable = s.ConstatAmiable; x.Blesses = s.Blesses; x.VehiculeImmobilise = s.VehiculeImmobilise; x.Responsabilite = s.Responsabilite;
        x.AssuranceId = s.AssuranceId ?? (id == null ? await db.AssurancesVehicule.Where(a => a.VehiculeId == v.Id && a.Debut <= DateOnly.FromDateTime(s.Date) && a.Fin >= DateOnly.FromDateTime(s.Date))
            .Select(a => (int?)a.Id).FirstOrDefaultAsync() : null);
        x.DeclareLe = s.DeclareLe; x.NumeroDossier = Texte(s.NumeroDossier, 60, "Le n° de dossier"); x.Expert = Texte(s.Expert, 120, "L'expert");
        x.ExpertiseLe = s.ExpertiseLe; x.MontantDegats = A3(s.MontantDegats); x.Franchise = A3(s.Franchise); x.Indemnite = A3(s.Indemnite); x.IndemniseLe = s.IndemniseLe;
        x.RetenueConducteur = A3(s.RetenueConducteur); x.Statut = s.Statut; x.Notes = Texte(s.Notes, 4000, "Les notes");
        if (id == null && x.Franchise == 0 && x.AssuranceId is { } aid) x.Franchise = await db.AssurancesVehicule.Where(a => a.Id == aid).Select(a => a.Franchise).FirstAsync();
        await db.SaveChangesAsync();
        if (id == null)
            Evenement(v, TypeEvenementVehicule.Sinistre, $"Sinistre {x.Numero} : {L(x.Type)} — {x.Description}", v.Equipement!.Compteur, s.Date);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { x.Id, x.Numero, x.Version };
    }

    /// <summary>Réparation demandée à la maintenance : demande d'intervention GMAO sur l'équipement du véhicule, rattachée au sinistre.</summary>
    public async Task<object> DemanderReparation(int id)
    {
        var p = await Autoriser(ActionDroit.Modifier);
        if (!p.GmaoActive) throw new ErreurMetier("La GMAO n'est pas active : saisissez la réparation en dépense du véhicule.");
        var ids = await (await Visibles()).Select(w => w.Id).ToListAsync();
        var x = await db.SinistresVehicule.Include(y => y.Vehicule).FirstOrDefaultAsync(y => y.Id == id && ids.Contains(y.VehiculeId)) ?? throw new ErreurMetier("Sinistre introuvable.");
        if (x.DemandeInterventionId != null) throw new ErreurMetier("La réparation est déjà demandée à la maintenance.");
        // La demande d'intervention est créée dans sa propre transaction (droit « signaler une panne » exigé)
        var r = await gmao.CreerDemande(new DemandeInterventionSaisie(x.Vehicule!.EquipementId,
            SupervisionCalculs.Tronquer($"Réparation après sinistre {x.Numero} ({x.Date:dd/MM/yyyy}) : {x.Description}", 2000),
            x.VehiculeImmobilise ? PrioriteMaintenance.Haute : PrioriteMaintenance.Normale, x.VehiculeImmobilise));
        x.DemandeInterventionId = (int)r.GetType().GetProperty("Id")!.GetValue(r)!;
        if (x.Statut is StatutSinistre.Declare or StatutSinistre.EnExpertise) x.Statut = StatutSinistre.EnReparation;
        x.Version++;
        await db.SaveChangesAsync();
        return new { x.Id, x.DemandeInterventionId, x.Version };
    }

    // ───────────── Dépenses ─────────────

    public async Task<object> Depenses(int? vehiculeId, TypeDepenseVehicule? type, DateOnly? du, DateOnly? au)
    {
        await Autoriser(ActionDroit.Lire);
        var ids = await (await Visibles()).Select(v => v.Id).ToListAsync();
        var d1 = du ?? DateOnly.FromDateTime(DateTime.Today.AddMonths(-3)); var d2 = au ?? DateOnly.FromDateTime(DateTime.Today);
        var r = db.DepensesVehicule.AsNoTracking().Where(x => ids.Contains(x.VehiculeId) && x.Date >= d1 && x.Date <= d2);
        if (vehiculeId != null) r = r.Where(x => x.VehiculeId == vehiculeId);
        if (type != null) r = r.Where(x => x.Type == type);
        var l = await r.OrderByDescending(x => x.Date).Take(2000).Select(x => new
        {
            x.Id, x.VehiculeId, x.Vehicule!.Immatriculation, x.Date, Type = x.Type.ToString(), x.Libelle, x.Montant, x.Kilometrage,
            Fournisseur = x.Fournisseur != null ? x.Fournisseur.RaisonSociale : null, x.FactureAchatId, x.Reference,
            Conducteur = x.Conducteur != null ? x.Conducteur.Prenom + " " + x.Conducteur.Nom : null, x.ImputeeConducteur,
        }).ToListAsync();
        return new { Lignes = l, Total = l.Sum(x => x.Montant) };
    }

    public async Task<object> EnregistrerDepense(int? id, DepenseVehiculeSaisie s)
    {
        await Autoriser(id == null ? ActionDroit.Creer : ActionDroit.Modifier);
        var v = await Fiche(s.VehiculeId);
        Positif(s.Montant, "Le montant", true);
        if (s.FournisseurId != null && !await db.Tiers.AnyAsync(t => t.Id == s.FournisseurId)) throw new ErreurMetier("Fournisseur introuvable.");
        if (s.FactureAchatId != null && !await db.FacturesAchat.AnyAsync(f => f.Id == s.FactureAchatId)) throw new ErreurMetier("Facture fournisseur introuvable.");
        var d = id == null ? new DepenseVehicule { Utilisateur = acces.Login } : await db.DepensesVehicule.FirstOrDefaultAsync(x => x.Id == id && x.VehiculeId == v.Id) ?? throw new ErreurMetier("Dépense introuvable.");
        d.VehiculeId = v.Id; d.Date = s.Date; d.Type = s.Type; d.Libelle = Texte(s.Libelle, 250, "Le libellé") ?? L(s.Type); d.Montant = A3(s.Montant);
        d.Kilometrage = s.Kilometrage; d.FournisseurId = s.FournisseurId; d.FactureAchatId = s.FactureAchatId; d.Reference = Texte(s.Reference, 80, "La référence");
        // Amende : le conducteur est celui qui avait le véhicule à la date de l'infraction
        d.ConducteurId = s.ConducteurId ?? (s.Type == TypeDepenseVehicule.Amende ? await ConducteurA(v.Id, s.Date.ToDateTime(new TimeOnly(12, 0))) : null);
        d.ImputeeConducteur = s.ImputeeConducteur && d.ConducteurId != null;
        if (id == null) db.DepensesVehicule.Add(d);
        await using var tx = await db.Database.BeginTransactionAsync();
        if (s.Kilometrage is { } km && v.Statut == StatutVehicule.EnService) await Kilometrage(v, km, s.Date.ToDateTime(new TimeOnly(12, 0)), d.Libelle);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { d.Id, d.ConducteurId };
    }

    public async Task<object> SupprimerDepense(int id)
    {
        await Autoriser(ActionDroit.Supprimer);
        var ids = await (await Visibles()).Select(v => v.Id).ToListAsync();
        var d = await db.DepensesVehicule.FirstOrDefaultAsync(x => x.Id == id && ids.Contains(x.VehiculeId)) ?? throw new ErreurMetier("Dépense introuvable.");
        db.DepensesVehicule.Remove(d);
        await db.SaveChangesAsync();
        return new { Supprime = true };
    }

    // ───────────── Réservations de véhicules de pool ─────────────

    async Task<int?> EmployeConnecte() =>
        await db.Employes.Where(e => db.Utilisateurs.Any(u => u.Id == e.UtilisateurId && u.Login == acces.Login)).Select(e => (int?)e.Id).FirstOrDefaultAsync();

    public async Task<object> Reservations(StatutReservationVehicule? statut, bool miennes, DateTime? du, DateTime? au)
    {
        await Autoriser(ActionDroit.Lire, Modules.ParcReservations);
        var gestion = await droits.Peut(Modules.ParcReservations, ActionDroit.Modifier);
        var r = db.ReservationsVehicule.AsNoTracking().AsQueryable();
        if (miennes || !gestion) r = r.Where(x => x.Demandeur == acces.Login);
        if (statut != null) r = r.Where(x => x.Statut == statut);
        if (du != null) r = r.Where(x => x.Fin >= du);
        if (au != null) r = r.Where(x => x.Debut <= au);
        return new
        {
            Gestion = gestion,
            Lignes = await r.OrderByDescending(x => x.Debut).Take(500).Select(x => new
            {
                x.Id, x.Numero, x.VehiculeId, Vehicule = x.Vehicule != null ? x.Vehicule.Immatriculation + " — " + x.Vehicule.Equipement!.Fabricant + " " + x.Vehicule.Equipement.Modele : null,
                x.ConducteurId, Conducteur = x.Conducteur != null ? x.Conducteur.Prenom + " " + x.Conducteur.Nom : null, x.Demandeur, x.Debut, x.Fin, x.Destination, x.Motif,
                x.Passagers, Statut = x.Statut.ToString(), x.MotifRefus, x.SortieLe, x.KmDepart, x.RetourLe, x.KmRetour, x.EtatRetour, x.TraitePar,
            }).ToListAsync(),
        };
    }

    /// <summary>Véhicules de pool libres sur la période : en service, sans réservation acceptée qui chevauche ni affectation nominative.</summary>
    public async Task<object> Disponibles(DateTime debut, DateTime fin, int? sauf = null)
    {
        await Autoriser(ActionDroit.Lire, Modules.ParcReservations);
        if (fin <= debut) throw new ErreurMetier("La fin doit suivre le début.");
        return await db.Vehicules.AsNoTracking().Where(v => v.Pool && v.Statut == StatutVehicule.EnService && v.Equipement!.Statut == StatutEquipement.EnService
                && !db.AffectationsVehicule.Any(a => a.VehiculeId == v.Id && a.Fin == null && a.Type != TypeAffectationVehicule.Pool)
                && !db.ReservationsVehicule.Any(r => r.Id != sauf && r.VehiculeId == v.Id
                    && (r.Statut == StatutReservationVehicule.Acceptee || r.Statut == StatutReservationVehicule.EnCours) && r.Debut < fin && debut < r.Fin))
            .OrderBy(v => v.Immatriculation)
            .Select(v => new { v.Id, v.Immatriculation, Marque = v.Equipement!.Fabricant, v.Equipement.Modele, Categorie = v.Categorie.ToString(), v.Places, Km = v.Equipement.Compteur })
            .ToListAsync();
    }

    public async Task<object> Reserver(ReservationSaisie s)
    {
        await Autoriser(ActionDroit.Creer, Modules.ParcReservations);
        if (s.Fin <= s.Debut) throw new ErreurMetier("Le retour doit suivre le départ.");
        if (s.Fin < DateTime.UtcNow) throw new ErreurMetier("La période est déjà passée.");
        if ((s.Fin - s.Debut).TotalDays > 60) throw new ErreurMetier("60 jours au plus par réservation.");
        var conducteur = s.ConducteurId ?? await EmployeConnecte();
        if (conducteur != null && !await db.Employes.AnyAsync(e => e.Id == conducteur)) throw new ErreurMetier("Conducteur introuvable.");
        if (s.VehiculeId != null && !await db.Vehicules.AnyAsync(v => v.Id == s.VehiculeId && v.Pool && v.Statut == StatutVehicule.EnService))
            throw new ErreurMetier("Ce véhicule n'est pas disponible à la réservation.");
        var r = new ReservationVehicule
        {
            Numero = await sequences.Suivant("RSV", DateOnly.FromDateTime(s.Debut)), Demandeur = acces.Login ?? "", ConducteurId = conducteur, VehiculeId = s.VehiculeId,
            Debut = s.Debut, Fin = s.Fin, Destination = Texte(s.Destination, 200, "La destination"), Motif = Obligatoire(s.Motif, 500, "Le motif du déplacement"),
            Passagers = s.Passagers, Statut = StatutReservationVehicule.Demandee,
        };
        db.ReservationsVehicule.Add(r);
        await db.SaveChangesAsync();
        return new { r.Id, r.Numero };
    }

    async Task<ReservationVehicule> Reservation(int id) =>
        await db.ReservationsVehicule.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Réservation introuvable.");

    public async Task<object> Decider(int id, DecisionReservationSaisie s)
    {
        await Autoriser(ActionDroit.Modifier, Modules.ParcReservations);
        var r = await Reservation(id);
        if (r.Statut != StatutReservationVehicule.Demandee) throw new ErreurMetier("Cette demande est déjà traitée.");
        if (s.Accepter)
        {
            var vid = s.VehiculeId ?? r.VehiculeId ?? throw new ErreurMetier("Choisissez le véhicule.");
            var libres = await db.Vehicules.AnyAsync(v => v.Id == vid && v.Statut == StatutVehicule.EnService
                && !db.ReservationsVehicule.Any(x => x.Id != r.Id && x.VehiculeId == vid && (x.Statut == StatutReservationVehicule.Acceptee || x.Statut == StatutReservationVehicule.EnCours)
                    && x.Debut < r.Fin && r.Debut < x.Fin));
            if (!libres) throw new ErreurMetier("Ce véhicule est déjà réservé sur cette période.");
            var v = await db.Vehicules.Include(x => x.Equipement).FirstAsync(x => x.Id == vid);
            if (r.ConducteurId is { } c) await VerifierPermis(c, v, r.Debut);
            r.VehiculeId = vid; r.Statut = StatutReservationVehicule.Acceptee;
        }
        else
        {
            r.MotifRefus = Obligatoire(s.Motif, 500, "Le motif du refus");
            r.Statut = StatutReservationVehicule.Refusee;
        }
        r.TraitePar = acces.Login;
        await db.SaveChangesAsync();
        return new { r.Id, Statut = r.Statut.ToString() };
    }

    public async Task<object> Sortie(int id, MouvementReservationSaisie s)
    {
        await Autoriser(ActionDroit.Modifier, Modules.ParcReservations);
        var r = await Reservation(id);
        if (r.Statut != StatutReservationVehicule.Acceptee) throw new ErreurMetier("Seule une réservation acceptée peut sortir.");
        var v = await db.Vehicules.Include(x => x.Equipement).FirstAsync(x => x.Id == r.VehiculeId);
        EnService(v);
        if (v.Equipement!.Statut != StatutEquipement.EnService) throw new ErreurMetier($"Le véhicule {v.Immatriculation} n'est pas en état de rouler (maintenance ou panne).");
        await using var tx = await db.Database.BeginTransactionAsync();
        r.SortieLe = s.Date ?? DateTime.UtcNow; r.KmDepart = s.Km ?? v.Equipement.Compteur; r.Statut = StatutReservationVehicule.EnCours;
        await Kilometrage(v, r.KmDepart.Value, r.SortieLe, $"Sortie {r.Numero}");
        Evenement(v, TypeEvenementVehicule.Reservation, $"Sortie {r.Numero} : {r.Motif}{(r.Destination != null ? $" ({r.Destination})" : "")}", r.KmDepart, r.SortieLe);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { r.Id, Statut = r.Statut.ToString() };
    }

    public async Task<object> Retour(int id, MouvementReservationSaisie s)
    {
        await Autoriser(ActionDroit.Modifier, Modules.ParcReservations);
        var r = await Reservation(id);
        if (r.Statut != StatutReservationVehicule.EnCours) throw new ErreurMetier("Le véhicule n'est pas sorti.");
        var v = await db.Vehicules.Include(x => x.Equipement).FirstAsync(x => x.Id == r.VehiculeId);
        var km = s.Km ?? throw new ErreurMetier("Relevez le kilométrage au retour.");
        if (km < (r.KmDepart ?? 0)) throw new ErreurMetier($"Kilométrage inférieur à celui du départ ({r.KmDepart:0} km).");
        await using var tx = await db.Database.BeginTransactionAsync();
        r.RetourLe = s.Date ?? DateTime.UtcNow; r.KmRetour = km; r.EtatRetour = Texte(s.Etat, 1000, "L'état au retour"); r.Statut = StatutReservationVehicule.Terminee;
        await Kilometrage(v, km, r.RetourLe, $"Retour {r.Numero}");
        Evenement(v, TypeEvenementVehicule.Reservation, $"Retour {r.Numero} : {km - (r.KmDepart ?? km):0} km" + (r.EtatRetour != null ? $" — {r.EtatRetour}" : ""), km, r.RetourLe);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { r.Id, Statut = r.Statut.ToString() };
    }

    public async Task<object> AnnulerReservation(int id)
    {
        await Autoriser(ActionDroit.Lire, Modules.ParcReservations);
        var r = await Reservation(id);
        var proprietaire = r.Demandeur == acces.Login;
        if (r.Statut == StatutReservationVehicule.Demandee ? !proprietaire && !await droits.Peut(Modules.ParcReservations, ActionDroit.Modifier)
            : r.Statut != StatutReservationVehicule.Acceptee || !(proprietaire || await droits.Peut(Modules.ParcReservations, ActionDroit.Supprimer)))
            throw new ErreurMetier("Cette réservation ne peut plus être annulée par vous.");
        r.Statut = StatutReservationVehicule.Annulee; r.TraitePar = acces.Login;
        await db.SaveChangesAsync();
        return new { r.Id };
    }

    // ───────────── Réforme ─────────────

    /// <summary>
    /// Réforme (fin de vie) : affectation close, réservations à venir annulées, cartes désactivées, équipement GMAO réformé
    /// (plans désactivés) et, si le véhicule est immobilisé, sortie de l'immobilisation (cession, mise au rebut ou vol).
    /// </summary>
    public async Task<object> Reformer(int id, ReformeVehiculeSaisie s)
    {
        await Autoriser(ActionDroit.Supprimer);
        var v = await Fiche(id);
        Version(s.Version, v.Version);
        EnService(v);
        var motif = Obligatoire(s.Motif, 1000, "Le motif de réforme");
        if (s.Prix is { } px) Positif(px, "Le prix de cession");
        if (s.Type == TypeReformeVehicule.Cession && (s.Prix ?? 0) <= 0) throw new ErreurMetier("Indiquez le prix de cession.");
        if (s.AcheteurId != null && !await db.Tiers.AnyAsync(t => t.Id == s.AcheteurId)) throw new ErreurMetier("Acheteur introuvable.");
        var e = v.Equipement!;
        if (await db.ReservationsVehicule.AnyAsync(x => x.VehiculeId == id && x.Statut == StatutReservationVehicule.EnCours)) throw new ErreurMetier("Le véhicule est sorti sur une réservation : enregistrez son retour d'abord.");
        await using var tx = await db.Database.BeginTransactionAsync();
        if (s.Km is { } km && km > e.Compteur) await gmao.ReleveInterne(e, km, null, "Kilométrage à la réforme");
        var typeSortie = s.Type switch { TypeReformeVehicule.Cession => TypeSortie.Cession, TypeReformeVehicule.Vol => TypeSortie.PerteOuVol, _ => TypeSortie.MiseAuRebut };
        await gmao.ReformerInterne(e, s.Date, $"{L(s.Type)} : {motif}", s.Type == TypeReformeVehicule.Cession ? s.Prix : null, depuisParc: true, typeSortie, s.AcheteurId);
        var fin = s.Date.ToDateTime(TimeOnly.MinValue);
        foreach (var a in await db.AffectationsVehicule.Where(x => x.VehiculeId == id && x.Fin == null).ToListAsync()) { a.Fin = fin; a.KmFin = e.Compteur; }
        foreach (var r in await db.ReservationsVehicule.Where(x => x.VehiculeId == id && (x.Statut == StatutReservationVehicule.Acceptee || x.Statut == StatutReservationVehicule.Demandee)).ToListAsync())
        { r.Statut = StatutReservationVehicule.Annulee; r.MotifRefus = "Véhicule réformé"; }
        foreach (var c in await db.CartesCarburant.Where(x => x.VehiculeId == id && x.Active).ToListAsync()) c.Active = false;
        v.Statut = StatutVehicule.Reforme; v.DateReforme = s.Date; v.TypeReforme = s.Type; v.KmReforme = e.Compteur; v.PrixCession = s.Prix;
        v.AcheteurId = s.AcheteurId; v.MotifReforme = motif; v.Pool = false; v.Version++;
        Evenement(v, TypeEvenementVehicule.Reforme, $"Réforme ({L(s.Type)}) : {motif}" + (s.Prix is > 0 ? $" — prix {s.Prix:0.###}" : ""), e.Compteur, fin);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new { v.Id, v.Version };
    }

    public async Task<object> ParEquipement(int equipementId)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.ParcActive || !await droits.Peut(Modules.Parc, ActionDroit.Lire)) return new { Actif = false };
        var v = await db.Vehicules.AsNoTracking().Where(x => x.EquipementId == equipementId).Select(x => new { x.Id, x.Immatriculation, Statut = x.Statut.ToString() }).FirstOrDefaultAsync();
        return new { Actif = true, Vehicule = v };
    }

    // ───────────── Carnet de vie et coûts ─────────────

    /// <summary>Carnet de vie : tous les événements du véhicule, du plus récent au plus ancien.</summary>
    public async Task<object> Carnet(int id)
    {
        await Autoriser(ActionDroit.Lire);
        var v = await Fiche(id);
        var l = new List<(DateTime Date, string Type, string Libelle, decimal? Km, decimal? Montant, string? Lien)>();
        foreach (var e in await db.EvenementsVehicule.AsNoTracking().Where(x => x.VehiculeId == id).ToListAsync())
            l.Add((e.Date, e.Type.ToString(), e.Libelle, e.Kilometrage, null, null));
        foreach (var p in await db.PleinsCarburant.AsNoTracking().Where(x => x.VehiculeId == id).ToListAsync())
            l.Add((p.Date, "Plein", $"{p.Litres:0.##} L{(p.Station != null ? $" — {p.Station}" : "")}{(p.Anomalies != null ? $" ⚠ {p.Anomalies}" : "")}", p.Kilometrage, p.Montant, null));
        foreach (var d in await db.DepensesVehicule.AsNoTracking().Where(x => x.VehiculeId == id).ToListAsync())
            l.Add((d.Date.ToDateTime(new TimeOnly(12, 0)), "Depense", $"{L(d.Type)} : {d.Libelle}", d.Kilometrage, d.Montant, null));
        foreach (var e in await db.EcheancesVehicule.AsNoTracking().Where(x => x.VehiculeId == id).ToListAsync())
            l.Add(((e.Debut ?? e.Fin).ToDateTime(TimeOnly.MinValue), "Echeance", $"{L(e.Type)}{(e.Libelle != null ? $" ({e.Libelle})" : "")} valable jusqu'au {e.Fin:dd/MM/yyyy}", null, e.Montant, null));
        foreach (var a in await db.AssurancesVehicule.AsNoTracking().Where(x => x.VehiculeId == id).ToListAsync())
            l.Add((a.Debut.ToDateTime(TimeOnly.MinValue), "Assurance", $"Police {a.NumeroPolice} ({L(a.Formule)}) jusqu'au {a.Fin:dd/MM/yyyy}", null, a.Prime, null));
        foreach (var s in await db.SinistresVehicule.AsNoTracking().Where(x => x.VehiculeId == id).ToListAsync())
            l.Add((s.Date, "Sinistre", $"{s.Numero} — {L(s.Type)}, {L(s.Statut)}", null, s.MontantDegats, $"/parc/sinistres/{s.Id}"));
        foreach (var o in await db.OrdresTravail.AsNoTracking().Where(x => x.EquipementId == v.EquipementId && x.Statut != StatutOrdreTravail.Annule).ToListAsync())
            l.Add((o.Fin ?? o.DatePrevue.ToDateTime(TimeOnly.MinValue), "Maintenance", $"{o.Numero} — {o.Titre} ({L(o.Statut)})", o.CompteurReleve, o.CoutTotal > 0 ? o.CoutTotal : null, $"/gmao/ordres/{o.Id}"));
        return l.OrderByDescending(x => x.Date).Take(2000).Select(x => new { x.Date, x.Type, x.Libelle, x.Km, x.Montant, x.Lien }).ToList();
    }

    static readonly Dictionary<string, string> Libelles = new()
    {
        ["Vignette"] = "Vignette", ["VisiteTechnique"] = "Visite technique", ["CarteGrise"] = "Carte grise", ["AutorisationTransport"] = "Autorisation de transport",
        ["Tachygraphe"] = "Tachygraphe", ["Extincteur"] = "Extincteur", ["ControlePollution"] = "Contrôle de pollution", ["Autre"] = "Autre",
        ["ResponsabiliteCivile"] = "responsabilité civile", ["TiersEtendu"] = "tiers étendu", ["TousRisques"] = "tous risques", ["Flotte"] = "flotte",
        ["Accident"] = "accident", ["BrisDeGlace"] = "bris de glace", ["Vol"] = "vol", ["TentativeVol"] = "tentative de vol", ["Incendie"] = "incendie", ["Vandalisme"] = "vandalisme",
        ["EvenementNaturel"] = "événement naturel", ["Declare"] = "déclaré", ["EnExpertise"] = "en expertise", ["EnReparation"] = "en réparation", ["Indemnise"] = "indemnisé",
        ["Clos"] = "clos", ["SansSuite"] = "sans suite", ["Entretien"] = "Entretien", ["Reparation"] = "Réparation", ["Pneumatiques"] = "Pneumatiques", ["Lavage"] = "Lavage",
        ["Peage"] = "Péage", ["Parking"] = "Parking", ["Amende"] = "Amende", ["Taxe"] = "Taxe", ["Location"] = "Location", ["Accessoire"] = "Accessoire",
        ["Brouillon"] = "brouillon", ["Planifie"] = "planifié", ["EnCours"] = "en cours", ["AttentePieces"] = "attente de pièces", ["Termine"] = "terminé", ["Cloture"] = "clôturé",
        ["Cession"] = "cession", ["Epave"] = "épave", ["Restitution"] = "restitution",
    };
    static string L(Enum e) => Libelles.TryGetValue(e.ToString(), out var l) ? l : e.ToString();

    record Couts(decimal Carburant, decimal Litres, decimal Entretien, decimal Depenses, decimal Assurance, decimal Taxes, decimal Location, decimal Sinistres,
        decimal Amortissement, decimal Km, decimal? Consommation)
    {
        public decimal Total => Carburant + Entretien + Depenses + Assurance + Taxes + Location + Sinistres + Amortissement;
    }

    static decimal Prorata(decimal montant, DateOnly debut, DateOnly fin, DateOnly du, DateOnly au)
    {
        var jours = fin.DayNumber - debut.DayNumber + 1;
        if (jours <= 0) return 0;
        var recouvre = Math.Min(fin.DayNumber, au.DayNumber) - Math.Max(debut.DayNumber, du.DayNumber) + 1;
        return recouvre <= 0 ? 0 : A3(montant * recouvre / jours);
    }

    /// <summary>Coût de possession sur la période (tout l'historique si non précisée).</summary>
    async Task<Couts> CoutsVehicule(Vehicule v, DateOnly? du, DateOnly? au)
    {
        var d1 = du ?? DateOnly.MinValue.AddDays(1); var d2 = au ?? DateOnly.FromDateTime(DateTime.Today);
        var t1 = d1.ToDateTime(TimeOnly.MinValue); var t2 = d2.ToDateTime(TimeOnly.MaxValue);
        var pleins = await db.PleinsCarburant.AsNoTracking().Where(x => x.VehiculeId == v.Id && x.Date >= t1 && x.Date <= t2).OrderBy(x => x.Date).ThenBy(x => x.Kilometrage)
            .Select(x => new { x.Date, x.Kilometrage, x.Litres, x.PleinComplet, x.Montant }).ToListAsync();
        var entretien = await db.OrdresTravail.Where(o => o.EquipementId == v.EquipementId && o.Fin >= t1 && o.Fin <= t2
            && (o.Statut == StatutOrdreTravail.Termine || o.Statut == StatutOrdreTravail.Cloture)).SumAsync(o => (decimal?)o.CoutTotal) ?? 0;
        var depenses = await db.DepensesVehicule.Where(x => x.VehiculeId == v.Id && x.Date >= d1 && x.Date <= d2 && !x.ImputeeConducteur).SumAsync(x => (decimal?)x.Montant) ?? 0;
        var assurance = (await db.AssurancesVehicule.AsNoTracking().Where(x => x.VehiculeId == v.Id && x.Debut <= d2 && x.Fin >= d1).ToListAsync())
            .Sum(a => du == null ? a.Prime : Prorata(a.Prime, a.Debut, a.Fin, d1, d2));
        var taxes = (await db.EcheancesVehicule.AsNoTracking().Where(x => x.VehiculeId == v.Id && x.Fin >= d1 && (x.Debut ?? x.Fin) <= d2).ToListAsync())
            .Sum(e => du == null || e.Debut == null ? e.Montant : Prorata(e.Montant, e.Debut.Value, e.Fin, d1, d2));
        decimal location = 0;
        if (v.Propriete != ProprieteVehicule.Propriete && v.LoyerMensuel > 0 && v.DebutLocation is { } dl)
        {
            var fl = v.FinLocation ?? d2; var a = dl > d1 ? dl : d1; var b = fl < d2 ? fl : d2;
            if (b >= a) location = A3(v.LoyerMensuel * (b.DayNumber - a.DayNumber + 1) * 12m / 365m);
        }
        // Sinistres : reste à charge (franchise et dégâts non indemnisés) quand la réparation n'est pas suivie en GMAO, moins les indemnités reçues sinon
        var sinistres = (await db.SinistresVehicule.AsNoTracking().Where(x => x.VehiculeId == v.Id && x.Date >= t1 && x.Date <= t2).ToListAsync())
            .Sum(s => s.DemandeInterventionId == null ? Math.Max(0, s.MontantDegats - s.Indemnite) - s.RetenueConducteur : -s.Indemnite - s.RetenueConducteur);
        var amort = await db.DotationsImmobilisation.Where(d => db.Immobilisations.Any(i => i.Id == d.ImmobilisationId && i.EquipementId == v.EquipementId) && d.Au >= d1 && d.Au <= d2)
            .SumAsync(d => (decimal?)d.Montant) ?? 0;
        var releves = await db.RelevesCompteur.AsNoTracking().Where(r => r.EquipementId == v.EquipementId && r.Date >= t1 && r.Date <= t2).Select(r => r.Valeur).ToListAsync();
        var kmAvant = await db.RelevesCompteur.AsNoTracking().Where(r => r.EquipementId == v.EquipementId && r.Date < t1).OrderByDescending(r => r.Date).Select(r => (decimal?)r.Valeur).FirstOrDefaultAsync();
        var km = releves.Count == 0 ? 0 : releves.Max() - (kmAvant ?? releves.Min());
        var conso = ParcCalculs.ConsommationMoyenne(pleins.Select(x => new PleinCalcul(x.Date, x.Kilometrage, x.Litres, x.PleinComplet)).ToList());
        return new Couts(pleins.Sum(x => x.Montant), pleins.Sum(x => x.Litres), entretien, depenses, assurance, taxes, location, sinistres, amort, Math.Max(0, km), conso);
    }

    static object Ligne(Couts c) => new
    {
        c.Carburant, c.Litres, c.Entretien, c.Depenses, c.Assurance, c.Taxes, c.Location, c.Sinistres, c.Amortissement, c.Total, c.Km, c.Consommation,
        CoutKm = ParcCalculs.CoutKm(c.Total, c.Km),
    };

    /// <summary>Coûts de possession par véhicule sur la période, pour l'assistant (carburant, entretien, autres postes, total, coût au km).</summary>
    public async Task<List<CoutVehiculeResume>> CoutsResume(DateOnly du, DateOnly au, string? recherche)
    {
        await Autoriser(ActionDroit.Lire);
        var q = (await Visibles()).AsNoTracking().Include(v => v.Equipement).Where(v => v.Statut == StatutVehicule.EnService || v.DateReforme >= du);
        if (!string.IsNullOrWhiteSpace(recherche))
        {
            var r = recherche.Trim().ToLower(); var immat = ParcCalculs.NormaliserImmatriculation(recherche);
            var f = q.Where(v => v.Immatriculation == immat || v.Immatriculation.ToLower().Contains(r) || (v.Equipement!.Fabricant ?? "").ToLower().Contains(r) || (v.Equipement!.Modele ?? "").ToLower().Contains(r));
            if (await f.AnyAsync()) q = f;
        }
        var res = new List<CoutVehiculeResume>();
        foreach (var v in await q.OrderBy(v => v.Immatriculation).ToListAsync())
        {
            var c = await CoutsVehicule(v, du, au);
            res.Add(new(v.Id, v.Immatriculation, $"{v.Equipement!.Fabricant} {v.Equipement.Modele}", c.Carburant, c.Entretien,
                c.Depenses + c.Assurance + c.Taxes + c.Location + c.Sinistres + c.Amortissement, c.Total, c.Km, ParcCalculs.CoutKm(c.Total, c.Km)));
        }
        return res;
    }

    public async Task<object> CoutsParc(DateOnly du, DateOnly au, int? depotId, CategorieVehicule? categorie)
    {
        await Autoriser(ActionDroit.Lire);
        if (au < du) throw new ErreurMetier("La fin de période précède son début.");
        var vs = await (await Visibles()).AsNoTracking().Include(v => v.Equipement)
            .Where(v => (depotId == null || v.Equipement!.DepotId == depotId) && (categorie == null || v.Categorie == categorie)
                && (v.Statut == StatutVehicule.EnService || v.DateReforme >= du)).OrderBy(v => v.Immatriculation).ToListAsync();
        var lignes = new List<object>();
        Couts total = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, null);
        foreach (var v in vs)
        {
            var c = await CoutsVehicule(v, du, au);
            total = new Couts(total.Carburant + c.Carburant, total.Litres + c.Litres, total.Entretien + c.Entretien, total.Depenses + c.Depenses, total.Assurance + c.Assurance,
                total.Taxes + c.Taxes, total.Location + c.Location, total.Sinistres + c.Sinistres, total.Amortissement + c.Amortissement, total.Km + c.Km, null);
            lignes.Add(new { v.Id, v.Immatriculation, Libelle = $"{v.Equipement!.Fabricant} {v.Equipement.Modele}", Categorie = v.Categorie.ToString(), Couts = Ligne(c) });
        }
        return new { Lignes = lignes, Total = Ligne(total with { Consommation = total.Km > 0 ? Math.Round(total.Litres * 100 / total.Km, 2) : null }) };
    }

}
