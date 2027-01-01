using Erp.Core.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Data;

/// <summary>Données initiales (modifiables ensuite dans Paramétrage). Chaque table n'est remplie que si elle est vide.</summary>
public static class Seed
{
    public static async Task Executer(ErpDbContext db, IConfiguration config)
    {
        async Task Si<T>(DbSet<T> set, params T[] items) where T : class
        {
            if (!await set.AnyAsync()) { set.AddRange(items); await db.SaveChangesAsync(); }
        }

        await Si(db.Societes, new Societe { Id = 1 });
        await Si(db.Parametres, new Parametres { Id = 1 });
        await Si(db.AxesAnalytiques,
            new AxeAnalytique { Code = "ACTIVITE", Libelle = "Activités" },
            new AxeAnalytique { Code = "PROJET", Libelle = "Projets et chantiers" });
        // Extrait configurable de la nomenclature NC 01, sans prétendre créer un grand livre comptable.
        await Si(db.ComptesAnalytiques,
            new CompteAnalytique { Code = "601", Libelle = "Achats stockés — matières premières et fournitures liées", Nature = NatureAnalytique.Charge },
            new CompteAnalytique { Code = "604", Libelle = "Achats d'études et de prestations de services", Nature = NatureAnalytique.Charge },
            new CompteAnalytique { Code = "606", Libelle = "Achats non stockés de matières et fournitures", Nature = NatureAnalytique.Charge },
            new CompteAnalytique { Code = "611", Libelle = "Sous-traitance générale", Nature = NatureAnalytique.Charge },
            new CompteAnalytique { Code = "613", Libelle = "Locations", Nature = NatureAnalytique.Charge },
            new CompteAnalytique { Code = "615", Libelle = "Entretien et réparations", Nature = NatureAnalytique.Charge },
            new CompteAnalytique { Code = "622", Libelle = "Rémunérations d'intermédiaires et honoraires", Nature = NatureAnalytique.Charge },
            new CompteAnalytique { Code = "64", Libelle = "Charges de personnel", Nature = NatureAnalytique.Charge },
            new CompteAnalytique { Code = "681", Libelle = "Dotations aux amortissements et aux provisions — charges ordinaires", Nature = NatureAnalytique.Charge },
            new CompteAnalytique { Code = "701", Libelle = "Ventes de produits finis", Nature = NatureAnalytique.Produit },
            new CompteAnalytique { Code = "704", Libelle = "Travaux", Nature = NatureAnalytique.Produit },
            new CompteAnalytique { Code = "705", Libelle = "Études et prestations de services", Nature = NatureAnalytique.Produit },
            new CompteAnalytique { Code = "707", Libelle = "Ventes de marchandises", Nature = NatureAnalytique.Produit });
        await Si(db.Apparences, new Apparence { Id = 1 });
        await Si(db.ParametresRh, new ParametresRh { Id = 1 });
        await Si(db.ParametresPaie, new ParametresPaie { Id = 1 });
        // Base tunisienne mise à jour par rattrapage : la colonne Pays reçoit la valeur de l'initialiseur (« JO ») alors que les taux
        // déjà enregistrés sont tunisiens (CNSS 9,18 %) et la société en « TN » : on conserve la législation tunisienne.
        if (await db.ParametresPaie.FirstOrDefaultAsync() is { } ppTn && ppTn.Pays != "TN"
            && (string.IsNullOrEmpty(ppTn.Pays) || (ppTn.TauxCnssSalarie == 9.18m && await db.Societes.AnyAsync(x => x.Pays == "TN"))))
        { ppTn.Pays = "TN"; await db.SaveChangesAsync(); }
        if (await db.Parametres.FirstOrDefaultAsync() is { } prJo && (prJo.JoFotaraProchainIcv <= 0 || string.IsNullOrEmpty(prJo.JoFotaraUrl) || prJo.JoFotaraSeuilAcheteurNomme <= 0))
        {
            var d = new Parametres();
            if (prJo.JoFotaraProchainIcv <= 0) prJo.JoFotaraProchainIcv = 1;
            if (string.IsNullOrEmpty(prJo.JoFotaraUrl)) prJo.JoFotaraUrl = d.JoFotaraUrl;
            if (string.IsNullOrEmpty(prJo.JoFotaraRegime)) prJo.JoFotaraRegime = d.JoFotaraRegime;
            if (prJo.JoFotaraSeuilAcheteurNomme <= 0) prJo.JoFotaraSeuilAcheteurNomme = d.JoFotaraSeuilAcheteurNomme;
            await db.SaveChangesAsync();
        }
        // Comptabilité générale : plan du pays de la société (Tunisie NC 01, Jordanie IFRS), journaux, exercice en cours
        var paysCompta = await db.Societes.Select(x => x.Pays).FirstOrDefaultAsync() ?? "JO";
        if (!await db.ComptesComptables.AnyAsync())
        {
            var plan = PlansComptables.Pour(paysCompta);
            db.ComptesComptables.AddRange(plan.Select(c => new CompteComptable
            {
                Code = c.Code, Libelle = c.Libelle, LibelleArabe = c.Arabe, Nature = c.Nature, Rubrique = c.Rubrique, Lettrable = c.Lettrable, Titre = PlansComptables.EstTitre(c.Code, plan.Select(x => x.Code)),
            }));
            await db.SaveChangesAsync();
        }
        if (!await db.ParametresComptables.AnyAsync()) { var pc = PlansComptables.Parametres(paysCompta); pc.Id = 1; db.ParametresComptables.Add(pc); await db.SaveChangesAsync(); }
        await Si(db.JournauxComptables,
            new JournalComptable { Code = "VT", Libelle = "Ventes", Type = TypeJournal.Ventes },
            new JournalComptable { Code = "AC", Libelle = "Achats", Type = TypeJournal.Achats },
            new JournalComptable { Code = "BQ", Libelle = "Banque", Type = TypeJournal.Banque },
            new JournalComptable { Code = "CA", Libelle = "Caisse", Type = TypeJournal.Caisse },
            new JournalComptable { Code = "PA", Libelle = "Paie", Type = TypeJournal.Paie },
            new JournalComptable { Code = "OD", Libelle = "Opérations diverses", Type = TypeJournal.OperationsDiverses },
            new JournalComptable { Code = "AN", Libelle = "À-nouveaux", Type = TypeJournal.ANouveaux });
        var anCompta = DateTime.Today.Year;
        await Si(db.ExercicesComptables, new ExerciceComptable { Code = anCompta.ToString(), Debut = new DateOnly(anCompta, 1, 1), Fin = new DateOnly(anCompta, 12, 31) });
        if (!await db.RubriquesPaie.AnyAsync())
        {
            RubriquePaie R(string code, string lib, TypeRubrique t, int ordre, bool cnss = true, bool irpp = true, bool prorata = false, bool exc = false,
                ModeRubrique mode = ModeRubrique.Montant, decimal valeur = 0) =>
                new() { Code = code, Libelle = lib, Type = t, Ordre = ordre, SoumisCnss = cnss, SoumisIrpp = irpp, Proratisee = prorata, Exceptionnelle = exc, Mode = mode, Valeur = valeur };
            db.RubriquesPaie.AddRange(
                R("PRES", "Prime de présence", TypeRubrique.Gain, 200, prorata: true),
                R("TRANS", "Indemnité de transport", TypeRubrique.Gain, 210, prorata: true),
                R("PANIER", "Prime de panier", TypeRubrique.Gain, 220, prorata: true),
                R("REND", "Prime de rendement", TypeRubrique.Gain, 230),
                R("ANC", "Prime d'ancienneté", TypeRubrique.Gain, 240, mode: ModeRubrique.PourcentageBase),
                R("RESP", "Prime de responsabilité", TypeRubrique.Gain, 250),
                R("LOG", "Indemnité de logement", TypeRubrique.Gain, 260),
                R("COMM", "Commissions sur ventes", TypeRubrique.Gain, 270),
                R("PIECE", "Rémunération à la pièce / rendement", TypeRubrique.Gain, 280, mode: ModeRubrique.QuantiteTaux),
                R("HSMAN", "Heures supplémentaires (saisies)", TypeRubrique.Gain, 290, mode: ModeRubrique.QuantiteTaux),
                R("AVN", "Avantage en nature (véhicule, logement)", TypeRubrique.Gain, 300),
                R("COLA", "Indemnité de vie chère (علاوة غلاء معيشة)", TypeRubrique.Gain, 255),
                R("13M", "Prime de fin d'année / 13e mois", TypeRubrique.Gain, 400, exc: true),
                R("BILAN", "Prime de bilan / intéressement", TypeRubrique.Gain, 410, exc: true),
                R("RAPPEL", "Rappel de salaire", TypeRubrique.Gain, 420, exc: true),
                R("CONGP", "Indemnité compensatrice de congés payés", TypeRubrique.Gain, 430, exc: true),
                R("INDLIC", "Indemnité de licenciement (non imposable dans la limite légale)", TypeRubrique.Gain, 440, cnss: false, irpp: false, exc: true),
                R("FINSERV", "Indemnité de fin de service (مكافأة نهاية الخدمة, art. 32 du Code du travail)", TypeRubrique.Gain, 445, cnss: false, irpp: false, exc: true),
                R("REMB", "Remboursement de frais (non soumis)", TypeRubrique.Gain, 450, cnss: false, irpp: false),
                R("ABS", "Retenue diverse (soumise)", TypeRubrique.Gain, 500),
                R("OPPO", "Retenue sur opposition / saisie-arrêt", TypeRubrique.Retenue, 800, cnss: false, irpp: false),
                R("MUT", "Cotisation mutuelle / assurance groupe", TypeRubrique.Retenue, 810, cnss: false, irpp: false),
                R("SYND", "Cotisation syndicale", TypeRubrique.Retenue, 820, cnss: false, irpp: false),
                R("RETD", "Retenue diverse sur le net", TypeRubrique.Retenue, 830, cnss: false, irpp: false));
            await db.SaveChangesAsync();
        }
        if (!await db.TypesAbsence.AnyAsync())
        {
            db.TypesAbsence.AddRange(
                new TypeAbsence { Code = "CP", Libelle = "Congé annuel (14 jours, 21 après 5 ans)", DecompteConges = true, Couleur = "#16a34a" },
                new TypeAbsence { Code = "MAL", Libelle = "Congé maladie (14 jours payés par an, 14 de plus en hospitalisation)", JustificatifRequis = true, Couleur = "#dc2626" },
                new TypeAbsence { Code = "MAT", Libelle = "Maternité (90 jours, SSC) / paternité (3 jours)", JustificatifRequis = true, Couleur = "#db2777" },
                new TypeAbsence { Code = "HAJ", Libelle = "Congé de pèlerinage (14 jours, une fois, après 5 ans)", JustificatifRequis = true, Couleur = "#065f46" },
                new TypeAbsence { Code = "AT", Libelle = "Accident du travail", JustificatifRequis = true, Couleur = "#b91c1c" },
                new TypeAbsence { Code = "SS", Libelle = "Congé sans solde", Paye = false, Couleur = "#6b7280" },
                new TypeAbsence { Code = "EXC", Libelle = "Congé exceptionnel (mariage, naissance, décès…)", JustificatifRequis = true, Couleur = "#0891b2" },
                new TypeAbsence { Code = "MIS", Libelle = "Mission / déplacement", CommePresence = true, Couleur = "#2563eb" },
                new TypeAbsence { Code = "FOR", Libelle = "Formation", CommePresence = true, Couleur = "#7c3aed" },
                new TypeAbsence { Code = "TT", Libelle = "Télétravail", CommePresence = true, Couleur = "#0d9488" },
                new TypeAbsence { Code = "AUT", Libelle = "Autorisation d'absence", Couleur = "#ca8a04" },
                new TypeAbsence { Code = "ABI", Libelle = "Absence injustifiée", Paye = false, Couleur = "#991b1b" });
            await db.SaveChangesAsync();
        }
        if (!await db.HorairesTravail.AnyAsync())
        {
            db.HorairesTravail.AddRange(
                new HoraireTravail { Code = "J", Libelle = "Journée 8 h – 17 h", Debut = new(8, 0), Fin = new(17, 0), PauseMin = 60, Couleur = "#2f6f9f" },
                new HoraireTravail { Code = "SAM", Libelle = "Demi-journée 8 h – 13 h", Debut = new(8, 0), Fin = new(13, 0), PauseMin = 0, Couleur = "#64748b" },
                new HoraireTravail { Code = "RAM", Libelle = "Ramadan 9 h – 15 h", Debut = new(9, 0), Fin = new(15, 0), PauseMin = 0, Couleur = "#0f766e" },
                new HoraireTravail { Code = "M", Libelle = "Matin 6 h – 14 h", Debut = new(6, 0), Fin = new(14, 0), PauseMin = 30, Couleur = "#d97706" },
                new HoraireTravail { Code = "S", Libelle = "Soir 14 h – 22 h", Debut = new(14, 0), Fin = new(22, 0), PauseMin = 30, Couleur = "#7c3aed" },
                new HoraireTravail { Code = "N", Libelle = "Nuit 22 h – 6 h", Debut = new(22, 0), Fin = new(6, 0), PauseMin = 30, Couleur = "#1e293b" });
            await db.SaveChangesAsync();
        }
        if (!await db.PlanningsType.AnyAsync())
        {
            var j = await db.HorairesTravail.Where(h => h.Code == "J").Select(h => (int?)h.Id).FirstOrDefaultAsync();
            var sam = await db.HorairesTravail.Where(h => h.Code == "SAM").Select(h => (int?)h.Id).FirstOrDefaultAsync();
            if (j != null)
            {
                // Jordanie : semaine du dimanche au jeudi, repos vendredi et samedi (secteur public et la plupart des entreprises)
                var pt = new PlanningType { Code = "SEM", Libelle = "Semaine : dimanche – jeudi 8 h – 17 h (repos vendredi et samedi)" };
                for (var d = 0; d <= 4; d++) pt.Jours.Add(new JourPlanningType { Jour = d, HoraireId = j });
                db.PlanningsType.Add(pt);
                if (sam != null)
                {
                    var p6 = new PlanningType { Code = "SEM6", Libelle = "Six jours : samedi – jeudi, jeudi après-midi libre (48 h max.)" };
                    foreach (var d in new[] { 6, 0, 1, 2, 3 }) p6.Jours.Add(new JourPlanningType { Jour = d, HoraireId = j });
                    p6.Jours.Add(new JourPlanningType { Jour = 4, HoraireId = sam });
                    db.PlanningsType.Add(p6);
                }
                await db.SaveChangesAsync();
            }
        }
        if (!await db.JoursFeries.AnyAsync())
        {
            // Jours fériés jordaniens à date fixe ; les fêtes religieuses (calendrier lunaire : Aïd al-Fitr, Aïd al-Adha, jour d'Arafat,
            // Nouvel an de l'Hégire, Mawlid, Isra et Miraj) sont fixées chaque année par le Premier ministère et s'ajoutent au calendrier
            foreach (var an in new[] { DateTime.Today.Year, DateTime.Today.Year + 1 })
                foreach (var (m, j, lib) in new[] { (1, 1, "Jour de l'an"), (5, 1, "Fête du Travail"), (5, 25, "Fête de l'Indépendance"),
                    (12, 25, "Noël") })
                    db.JoursFeries.Add(new JourFerie { Date = new DateOnly(an, m, j), Libelle = lib });
            await db.SaveChangesAsync();
        }
        if (!await db.CategoriesImmobilisation.AnyAsync())
        {
            // Catégories usuelles selon le plan chargé (NC 01 ou plan IFRS jordanien) : comptes et durées modifiables dans Immobilisations › Catégories
            var plan = await db.ParametresComptables.AsNoTracking().Select(p => p.Plan).FirstOrDefaultAsync();
            foreach (var c in PlansImmo.Categories(plan))
                db.CategoriesImmobilisation.Add(new CategorieImmobilisation
                {
                    Code = c.Code, Libelle = c.Libelle, Nature = c.Nature, Methode = c.Methode, DureeMois = c.DureeMois, CompteImmobilisation = c.Compte,
                    CompteAmortissement = c.Amortissement, CompteDepreciation = c.Depreciation, Coefficient = ImmoCalculs.CoefficientDegressif(c.DureeMois),
                });
            await db.SaveChangesAsync();
        }
        if (!await db.CodesDefaillance.AnyAsync())
        {
            // Codes de défaillance usuels, d'après ISO 14224 (annexe B) : modifiables dans GMAO › Référentiels
            var codes = new (TypeCodeDefaillance, string, string)[]
            {
                (TypeCodeDefaillance.Mode, "BRD", "Panne / rupture"), (TypeCodeDefaillance.Mode, "FTS", "Ne démarre pas"),
                (TypeCodeDefaillance.Mode, "STP", "Ne s'arrête pas"), (TypeCodeDefaillance.Mode, "SPO", "Arrêt intempestif"),
                (TypeCodeDefaillance.Mode, "ELK", "Fuite externe"), (TypeCodeDefaillance.Mode, "INL", "Fuite interne"),
                (TypeCodeDefaillance.Mode, "VIB", "Vibrations anormales"), (TypeCodeDefaillance.Mode, "NOI", "Bruit anormal"),
                (TypeCodeDefaillance.Mode, "OHE", "Surchauffe"), (TypeCodeDefaillance.Mode, "LOO", "Rendement ou débit insuffisant"),
                (TypeCodeDefaillance.Mode, "PDE", "Dérive d'un paramètre"), (TypeCodeDefaillance.Mode, "ERO", "Fonctionnement erratique"),
                (TypeCodeDefaillance.Mode, "STD", "Défaut structurel"), (TypeCodeDefaillance.Mode, "SER", "Défaut mineur en service"),
                (TypeCodeDefaillance.Mode, "OTH", "Autre"),
                (TypeCodeDefaillance.Cause, "CON", "Conception"), (TypeCodeDefaillance.Cause, "FAB", "Fabrication ou installation"),
                (TypeCodeDefaillance.Cause, "EXP", "Erreur d'exploitation"), (TypeCodeDefaillance.Cause, "MAI", "Maintenance insuffisante ou inadaptée"),
                (TypeCodeDefaillance.Cause, "USU", "Usure normale (fin de vie)"), (TypeCodeDefaillance.Cause, "EXT", "Cause externe (environnement, alimentation)"),
                (TypeCodeDefaillance.Cause, "GES", "Organisation, procédure"), (TypeCodeDefaillance.Cause, "INC", "Inconnue"),
                (TypeCodeDefaillance.Mecanisme, "MUS", "Usure"), (TypeCodeDefaillance.Mecanisme, "MFA", "Fatigue"),
                (TypeCodeDefaillance.Mecanisme, "MDE", "Déformation"), (TypeCodeDefaillance.Mecanisme, "MRU", "Rupture"),
                (TypeCodeDefaillance.Mecanisme, "MDS", "Desserrage, jeu"), (TypeCodeDefaillance.Mecanisme, "COR", "Corrosion"),
                (TypeCodeDefaillance.Mecanisme, "ERS", "Érosion"), (TypeCodeDefaillance.Mecanisme, "COL", "Colmatage, encrassement"),
                (TypeCodeDefaillance.Mecanisme, "ECC", "Court-circuit"), (TypeCodeDefaillance.Mecanisme, "ECO", "Circuit ouvert"),
                (TypeCodeDefaillance.Mecanisme, "ESU", "Surcharge électrique"), (TypeCodeDefaillance.Mecanisme, "ETE", "Défaut d'isolement, de terre"),
                (TypeCodeDefaillance.Mecanisme, "ICA", "Dérive d'étalonnage"), (TypeCodeDefaillance.Mecanisme, "ICT", "Défaut de commande, d'automatisme"),
                (TypeCodeDefaillance.Mecanisme, "CTM", "Contamination"), (TypeCodeDefaillance.Mecanisme, "AUT", "Autre"),
                (TypeCodeDefaillance.Action, "REM", "Remplacement"), (TypeCodeDefaillance.Action, "REP", "Réparation"),
                (TypeCodeDefaillance.Action, "MOD", "Modification"), (TypeCodeDefaillance.Action, "REG", "Réglage, calibrage"),
                (TypeCodeDefaillance.Action, "RVS", "Révision, remise en état"), (TypeCodeDefaillance.Action, "SVC", "Nettoyage, lubrification"),
                (TypeCodeDefaillance.Action, "CTL", "Contrôle, inspection"), (TypeCodeDefaillance.Action, "TST", "Essai"),
                (TypeCodeDefaillance.Action, "PAL", "Dépannage provisoire"), (TypeCodeDefaillance.Action, "DIV", "Autre"),
            };
            db.CodesDefaillance.AddRange(codes.Select(c => new CodeDefaillance { Type = c.Item1, Code = c.Item2, Libelle = c.Item3 }));
            await db.SaveChangesAsync();
        }
        await Si(db.ModelesTraite, new ModeleTraite { Id = 1, Modele = await db.Parametres.AnyAsync(p => !p.TraiteImprimerCadre) ? "Lcn" : "Libre" });
        // Base mise à jour par rattrapage avant la prise en compte des valeurs par défaut : réglages du reçu à zéro
        if (await db.Parametres.FirstOrDefaultAsync() is { TicketLargeurMm: 0 } prm)
        {
            var d = new Parametres();
            prm.TicketLargeurMm = d.TicketLargeurMm; prm.TicketTaillePolice = d.TicketTaillePolice; prm.TicketCopies = d.TicketCopies;
            prm.TicketLogo = d.TicketLogo; prm.TicketDetailTva = d.TicketDetailTva; prm.TicketCodeBarre = d.TicketCodeBarre;
            prm.TicketAfficherCaissier = d.TicketAfficherCaissier; prm.TicketImpressionAuto = d.TicketImpressionAuto;
            prm.PosRemise = d.PosRemise; prm.PosTuiles = d.PosTuiles;
            if (string.IsNullOrWhiteSpace(prm.TicketPied)) prm.TicketPied = d.TicketPied;
            await db.SaveChangesAsync();
        }

        // Séquences : ajout de celles qui manquent (les existantes et leurs réglages sont conservés)
        var codesSeq = await db.Sequences.Select(x => x.Code).ToListAsync();
        Sequence Code(string code, string libelle, string prefixe, string format, ModeCodification mode = ModeCodification.AutomatiqueModifiable, bool parGroupe = false) =>
            new() { Code = code, Libelle = libelle, Groupe = GroupeSequence.Code, Mode = mode, Prefixe = prefixe, Format = format, RazAnnuelle = false, CompteurParGroupe = parGroupe };
        db.Sequences.AddRange(new[]
        {
            new Sequence { Code = "DEV", Libelle = "Devis", Prefixe = "DV" },
            new Sequence { Code = "CMD", Libelle = "Bons de commande clients", Prefixe = "CC" },
            new Sequence { Code = "DPX", Libelle = "Demandes de prix fournisseurs", Prefixe = "DP" },
            new Sequence { Code = "FAC", Libelle = "Factures", Prefixe = "FA" },
            new Sequence { Code = "AVO", Libelle = "Avoirs", Prefixe = "AV" },
            new Sequence { Code = "REG", Libelle = "Règlements", Prefixe = "RG" },
            new Sequence { Code = "TRA", Libelle = "Traites", Prefixe = "TR" },
            new Sequence { Code = "BL", Libelle = "Bons de livraison", Prefixe = "BL" },
            new Sequence { Code = "BRC", Libelle = "Bons de retour client", Prefixe = "RC" },
            new Sequence { Code = "BT", Libelle = "Bons de transfert", Prefixe = "BT" },
            new Sequence { Code = "BCS", Libelle = "Bons de correction de stock", Prefixe = "CS" },
            new Sequence { Code = "INV", Libelle = "Inventaires", Prefixe = "INV" },
            new Sequence { Code = "CTL", Libelle = "Contrats de location", Prefixe = "CL" },
            new Sequence { Code = "CTC", Libelle = "Contrats (clients, fournisseurs, partenaires)", Prefixe = "CN" },
            new Sequence { Code = "BLO", Libelle = "Bons de location (sortie)", Prefixe = "BLO" },
            new Sequence { Code = "BRL", Libelle = "Bons de retour de location", Prefixe = "BRL" },
            new Sequence { Code = "BC", Libelle = "Bons de commande fournisseur", Prefixe = "BC" },
            new Sequence { Code = "REC", Libelle = "Réceptions", Prefixe = "BR" },
            new Sequence { Code = "FFR", Libelle = "Factures fournisseurs (n° interne)", Prefixe = "FF" },
            new Sequence { Code = "AFR", Libelle = "Avoirs fournisseurs (n° interne)", Prefixe = "AF" },
            new Sequence { Code = "PFR", Libelle = "Paiements fournisseurs", Prefixe = "PF" },
            new Sequence { Code = "CRS", Libelle = "Certificats de retenue à la source", Prefixe = "CR" },
            new Sequence { Code = "MVC", Libelle = "Pièces de caisse", Prefixe = "PC" },
            new Sequence { Code = "TCK", Libelle = "Tickets de caisse (POS)", Prefixe = "TK" },
            new Sequence { Code = "RST", Libelle = "Commandes restauration et traiteur", Prefixe = "RS", RazAnnuelle = false },
            new Sequence { Code = "CHN", Libelle = "Chantiers BTP", Prefixe = "CH", RazAnnuelle = false },
            new Sequence { Code = "CSC", Libelle = "Consommations de chantier", Prefixe = "CCH", RazAnnuelle = false },
            new Sequence { Code = "ANA", Libelle = "Pièces analytiques", Prefixe = "AN", RazAnnuelle = false },
            new Sequence { Code = "ECR", Libelle = "Écritures comptables", Prefixe = "EC" },
            new Sequence { Code = "SPS", Libelle = "Sessions de caisse (POS)", Prefixe = "SC" },
            new Sequence { Code = "DTR", Libelle = "Demandes de transfert", Prefixe = "DT" },
            new Sequence { Code = "BRQ", Libelle = "Bordereaux de remise de chèques", Prefixe = "BQ" },
            new Sequence { Code = "BRT", Libelle = "Bordereaux de remise de traites", Prefixe = "BE" },
            new Sequence { Code = "TRS", Libelle = "Transferts caisse / banque", Prefixe = "TT" },
            new Sequence { Code = "MVB", Libelle = "Écritures bancaires diverses", Prefixe = "EB" },
            new Sequence { Code = "OFA", Libelle = "Ordres de fabrication", Prefixe = "OF" },
            new Sequence { Code = "CTR", Libelle = "Contrats de travail", Prefixe = "CT" },
            new Sequence { Code = "ABS", Libelle = "Demandes de congé / absence", Prefixe = "DA" },
            new Sequence { Code = "BUL", Libelle = "Bulletins de paie", Prefixe = "BP" },
            new Sequence { Code = "DIN", Libelle = "Demandes d'intervention (GMAO)", Prefixe = "DI" },
            new Sequence { Code = "OTM", Libelle = "Ordres de travail de maintenance (GMAO)", Prefixe = "OT" },
            Code("EQP", "Équipements (GMAO)", "EQ", "{P}{N:5}"),
            Code("PMP", "Plans de maintenance préventive (GMAO)", "PM", "{P}{N:4}"),
            Code("IMM", "Immobilisations", "IM", "{P}{N:5}"),
            new Sequence { Code = "DOT", Libelle = "Lots de dotations aux amortissements", Prefixe = "DA" },
            new Sequence { Code = "INI", Libelle = "Inventaires physiques des immobilisations", Prefixe = "II" },
            new Sequence { Code = "SIN", Libelle = "Sinistres du parc automobile", Prefixe = "SN" },
            new Sequence { Code = "RSV", Libelle = "Réservations de véhicules", Prefixe = "RV" },
            new Sequence { Code = "OPA", Libelle = "Ordres de paiement", Prefixe = "OP" },
            Code("TIE", "Tiers (code unique client / fournisseur / prospect)", "T", "{P}{N:5}"),
            Code("CLI", "Clients", "C", "{P}{N:5}"),
            Code("PRO", "Prospects", "P", "{P}{N:5}"),
            Code("FRS", "Fournisseurs", "F", "{P}{N:5}"),
            Code("ART", "Articles", "ART", "{P}{N:5}"),
            Code("PRE", "Prestations", "PRE", "{P}{N:4}"),
            Code("FAM", "Familles d'articles", "F", "{P}{N:3}"),
            Code("ATT", "Attributs de variantes", "AT", "{P}{N:2}"),
            Code("DEP", "Dépôts", "D", "{P}{N:2}"),
            Code("CAI", "Caisses", "CA", "{P}{N:2}"),
            Code("ZON", "Zones de dépôt", "Z", "{P}{N:2}", parGroupe: true),
            Code("MOT", "Motifs de correction de stock", "M", "{P}{N:2}"),
            Code("UNI", "Unités", "U", "{P}{N:2}", ModeCodification.Manuelle),
            Code("MPA", "Modes de paiement", "MP", "{P}{N:2}", ModeCodification.Manuelle),
            Code("CPA", "Conditions de paiement", "CP", "{P}{N:2}", ModeCodification.Manuelle),
            Code("TVA", "Taux de TVA", "TVA", "{P}{N:2}", ModeCodification.Manuelle),
            Code("RAS", "Taux de retenue à la source", "RS", "{P}{N:2}", ModeCodification.Manuelle),
            Code("FJU", "Formes juridiques", "FJ", "{P}{N:2}", ModeCodification.Manuelle),
            Code("RFI", "Régimes fiscaux", "RF", "{P}{N:2}", ModeCodification.Manuelle),
        }.Where(x => !codesSeq.Contains(x.Code)));
        await db.SaveChangesAsync();

        await Si(db.TauxTva,
            // Taxe générale sur les ventes (GST, loi n° 6 de 1994 modifiée) : 16 % taux général, taux réduits, taux zéro (export), exonéré
            new TauxTva { Code = "GST16", Libelle = "Taxe générale sur les ventes 16 %", Taux = 16, ParDefaut = true, CategorieTaxe = "S" },
            new TauxTva { Code = "GST10", Libelle = "Taux réduit 10 %", Taux = 10, CategorieTaxe = "S" },
            new TauxTva { Code = "GST8", Libelle = "Taux réduit 8 %", Taux = 8, CategorieTaxe = "S" },
            new TauxTva { Code = "GST5", Libelle = "Taux réduit 5 %", Taux = 5, CategorieTaxe = "S" },
            new TauxTva { Code = "GST4", Libelle = "Taux réduit 4 %", Taux = 4, CategorieTaxe = "S" },
            new TauxTva { Code = "GST2", Libelle = "Taux réduit 2 %", Taux = 2, CategorieTaxe = "S" },
            new TauxTva { Code = "GST1", Libelle = "Taux réduit 1 %", Taux = 1, CategorieTaxe = "S" },
            new TauxTva { Code = "ZERO", Libelle = "Taux zéro (export, biens soumis au taux 0)", Taux = 0, CategorieTaxe = "O" },
            new TauxTva { Code = "EXO", Libelle = "Exonéré de taxe sur les ventes", Taux = 0, CategorieTaxe = "Z" });

        await Si(db.ModesPaiement,
            new ModePaiement { Code = "ESP", Libelle = "Espèces", Especes = true },
            new ModePaiement { Code = "CHQ", Libelle = "Chèque", NecessiteReference = true, Cheque = true },
            new ModePaiement { Code = "VIR", Libelle = "Virement bancaire", NecessiteReference = true },
            new ModePaiement { Code = "TRA", Libelle = "Lettre de change (كمبيالة)", GenereTraite = true, NbEcheances = 1, IntervalleJours = 30 },
            new ModePaiement { Code = "CB", Libelle = "Carte bancaire", Carte = true },
            new ModePaiement { Code = "CLIQ", Libelle = "CliQ (paiement instantané)", NecessiteReference = true },
            new ModePaiement { Code = "EFAW", Libelle = "eFAWATEERcom", NecessiteReference = true });
        await Si(db.ModelesEtiquette,
            new ModeleEtiquette { Nom = "Planche A4 — 3 × 7 (63,5 × 38,1 mm)", ParDefaut = true },
            new ModeleEtiquette { Nom = "Planche A4 — 4 × 10 (48,5 × 25,4 mm)", LargeurMm = 48.5m, HauteurMm = 25.4m, Colonnes = 4, Lignes = 10,
                MargeHautMm = 21.5m, MargeGaucheMm = 8, EcartHorizontalMm = 0, TaillePolice = 7, TaillePrix = 11 },
            new ModeleEtiquette { Nom = "Rouleau 50 × 30 mm", Support = SupportEtiquette.Rouleau, LargeurMm = 50, HauteurMm = 30, Colonnes = 1, Lignes = 1,
                MargeHautMm = 0, MargeGaucheMm = 0, EcartHorizontalMm = 0, TaillePolice = 8, TaillePrix = 13 },
            new ModeleEtiquette { Nom = "Rouleau 40 × 25 mm (prix)", Support = SupportEtiquette.Rouleau, LargeurMm = 40, HauteurMm = 25, Colonnes = 1, Lignes = 1,
                MargeHautMm = 0, MargeGaucheMm = 0, EcartHorizontalMm = 0, TaillePolice = 7, TaillePrix = 12, AfficherCode = false });
        // Base antérieure au module Caisse : le mode « ESP » devient le mode espèces
        if (!await db.ModesPaiement.AnyAsync(m => m.Carte))
            await db.ModesPaiement.Where(m => m.Code == "CB").ExecuteUpdateAsync(x => x.SetProperty(m => m.Carte, true));
        if (!await db.ModesPaiement.AnyAsync(m => m.Cheque))
            await db.ModesPaiement.Where(m => m.Code == "CHQ").ExecuteUpdateAsync(x => x.SetProperty(m => m.Cheque, true));
        if (!await db.ModesPaiement.AnyAsync(m => m.Especes))
            await db.ModesPaiement.Where(m => m.Code == "ESP").ExecuteUpdateAsync(x => x.SetProperty(m => m.Especes, true));

        // Exemples à vérifier selon la loi de finances en vigueur : tous les taux et seuils sont modifiables.
        await Si(db.TauxRetenue,
            // Retenues à la source jordaniennes (loi 34/2014, art. 12) : non-résidents 10 %, commissions et services 5 %
            new TauxRetenue { Code = "WHT5", Libelle = "Retenue 5 % — commissions, services, honoraires (résidents)", Taux = 5, Base = BaseRetenue.HT },
            new TauxRetenue { Code = "WHT10", Libelle = "Retenue 10 % — paiements à des non-résidents", Taux = 10, Base = BaseRetenue.HT },
            new TauxRetenue { Code = "WHT7", Libelle = "Retenue 7 % — intérêts et commissions bancaires", Taux = 7, Base = BaseRetenue.HT });

        // Référentiel des adresses : pays, puis gouvernorats et villes de Tunisie et de Jordanie (Paramétrage › Pays, gouvernorats et villes)
        if (!await db.PaysReferences.AnyAsync())
        {
            db.PaysReferences.AddRange(Erp.Core.Services.Coordonnees.Pays.Select(p => new PaysReference
            {
                Code = p.Code, Nom = p.Nom,
                Gouvernorats = Erp.Core.Services.Coordonnees.Geographie.GetValueOrDefault(p.Code, []).Select(g => new GouvernoratReference
                {
                    Nom = g.Nom,
                    Villes = g.Villes.Select(v => new VilleReference
                    {
                        Nom = v, CodePostal = p.Code == "TN" ? Erp.Core.Services.Coordonnees.CodesPostauxTn.GetValueOrDefault(v) : null,
                    }).ToList(),
                }).ToList(),
            }));
            await db.SaveChangesAsync();
        }

        await Si(db.FormesJuridiques,
            // Loi jordanienne sur les sociétés n° 22 de 1997 et ses modifications
            new FormeJuridique { Code = "PP", Libelle = "Personne physique / entreprise individuelle (مؤسسة فردية)", TypePersonne = TypePersonne.Physique },
            new FormeJuridique { Code = "LLC", Libelle = "Société à responsabilité limitée (ذات مسؤولية محدودة)" },
            new FormeJuridique { Code = "PSC", Libelle = "Société privée par actions (مساهمة خاصة)" },
            new FormeJuridique { Code = "PLC", Libelle = "Société anonyme publique (مساهمة عامة)" },
            new FormeJuridique { Code = "GP", Libelle = "Société en nom collectif (تضامن)" },
            new FormeJuridique { Code = "LP", Libelle = "Société en commandite simple (توصية بسيطة)" },
            new FormeJuridique { Code = "LPS", Libelle = "Société en commandite par actions (توصية بالأسهم)" },
            new FormeJuridique { Code = "NPC", Libelle = "Société à but non lucratif (غير ربحية)" },
            new FormeJuridique { Code = "ASSOC", Libelle = "Association (جمعية)" },
            new FormeJuridique { Code = "ADM", Libelle = "Administration / établissement public" },
            new FormeJuridique { Code = "ETR", Libelle = "Société étrangère (succursale / bureau régional)" });

        await Si(db.RegimesFiscaux,
            new RegimeFiscal { Code = "GST", Libelle = "Enregistré à la taxe générale sur les ventes", ExonereTimbre = true },
            new RegimeFiscal { Code = "NREG", Libelle = "Non enregistré (consommateur, petite activité)", ExonereTimbre = true },
            new RegimeFiscal { Code = "EXO", Libelle = "Exonéré de taxe sur les ventes", ExonereTva = true, ExonereTimbre = true, MentionFacture = "Vente exonérée de la taxe générale sur les ventes" },
            new RegimeFiscal { Code = "ZONE", Libelle = "Zone franche / zone de développement / ASEZA (Aqaba)", ExonereTva = true, ExonereTimbre = true, MentionFacture = "Vente en zone franche / zone économique spéciale — taxe sur les ventes au taux zéro" },
            new RegimeFiscal { Code = "EXP", Libelle = "Export", ExonereTva = true, ExonereTimbre = true, MentionFacture = "Exportation — taxe sur les ventes au taux zéro" });

        // Banques agréées par la Banque centrale de Jordanie : code = 4 lettres de l'IBAN jordanien (JOkk BBBB …), BIC (à vérifier).
        await Si(db.Banques,
            new Banque { Code = "ARAB", Nom = "Arab Bank", Sigle = "Arab Bank", Bic = "ARABJOAX" },
            new Banque { Code = "HBHO", Nom = "Housing Bank for Trade and Finance", Sigle = "HBTF", Bic = "HBHOJOAX" },
            new Banque { Code = "JONB", Nom = "Jordan Ahli Bank", Sigle = "Ahli", Bic = "JONBJOAX" },
            new Banque { Code = "BJOR", Nom = "Bank of Jordan", Sigle = "BOJ", Bic = "BJORJOAX" },
            new Banque { Code = "CAAB", Nom = "Cairo Amman Bank", Sigle = "CAB", Bic = "CAABJOAM" },
            new Banque { Code = "JKBA", Nom = "Jordan Kuwait Bank", Sigle = "JKB", Bic = "JKBAJOAM" },
            new Banque { Code = "EFBK", Nom = "Capital Bank of Jordan", Sigle = "Capital", Bic = "EFBKJOAM" },
            new Banque { Code = "UBSI", Nom = "Bank al Etihad", Sigle = "Etihad", Bic = "UBSIJOAX" },
            new Banque { Code = "AJIB", Nom = "Arab Jordan Investment Bank", Sigle = "AJIB", Bic = "AJIBJOAX" },
            new Banque { Code = "JGBA", Nom = "Jordan Commercial Bank", Sigle = "JCB", Bic = "JGBAJOAM" },
            new Banque { Code = "JIFB", Nom = "Invest Bank", Sigle = "Invest", Bic = "JIFBJOAM" },
            new Banque { Code = "MEIN", Nom = "Société Générale de Banque – Jordanie", Sigle = "SGBJ", Bic = "MEINJOAX" },
            new Banque { Code = "ABCJ", Nom = "Bank ABC Jordan", Sigle = "ABC", Bic = "ABCJJOAX" },
            new Banque { Code = "JIBA", Nom = "Jordan Islamic Bank", Sigle = "JIB", Bic = "JIBAJOAM" },
            new Banque { Code = "IIBA", Nom = "Islamic International Arab Bank", Sigle = "IIAB", Bic = "IIBAJOAM" },
            new Banque { Code = "JDIB", Nom = "Safwa Islamic Bank", Sigle = "Safwa", Bic = "JDIBJOAM" });

        await Si(db.ConditionsPaiement,
            new ConditionPaiement { Code = "CPT", Libelle = "Comptant", Jours = 0 },
            new ConditionPaiement { Code = "30J", Libelle = "30 jours", Jours = 30 },
            new ConditionPaiement { Code = "30FM", Libelle = "30 jours fin de mois", Jours = 30, FinDeMois = true },
            new ConditionPaiement { Code = "60J", Libelle = "60 jours", Jours = 60 },
            new ConditionPaiement { Code = "90J", Libelle = "90 jours", Jours = 90 });

        await Si(db.Unites,
            new Unite { Code = "U", Libelle = "Unité" },
            new Unite { Code = "H", Libelle = "Heure", CodeTeif = "HUR" },
            new Unite { Code = "J", Libelle = "Jour", CodeTeif = "DAY" },
            new Unite { Code = "FF", Libelle = "Forfait" },
            new Unite { Code = "KG", Libelle = "Kilogramme", CodeTeif = "KGM" },
            new Unite { Code = "M", Libelle = "Mètre", CodeTeif = "MTR" });

        await Si(db.Familles, new Famille { Code = "GEN", Libelle = "Général" });

        await Si(db.Depots, new Depot { Code = "DEP01", Libelle = "Dépôt principal", ParDefaut = true,
            Zones = { new Zone { Code = "A", Libelle = "Zone A" }, new Zone { Code = "B", Libelle = "Zone B" } } });

        await Si(db.Attributs,
            new Attribut { Code = "TAILLE", Libelle = "Taille", Ordre = 1, Valeurs = Valeurs("XS", "S", "M", "L", "XL", "XXL") },
            new Attribut { Code = "COULEUR", Libelle = "Couleur", Ordre = 2, Valeurs =
            {
                new AttributValeur { Code = "NOIR", Libelle = "Noir", Ordre = 1 }, new AttributValeur { Code = "BLANC", Libelle = "Blanc", Ordre = 2 },
                new AttributValeur { Code = "BLEU", Libelle = "Bleu", Ordre = 3 }, new AttributValeur { Code = "ROUGE", Libelle = "Rouge", Ordre = 4 },
                new AttributValeur { Code = "VERT", Libelle = "Vert", Ordre = 5 }
            } },
            new Attribut { Code = "POINTURE", Libelle = "Pointure", Ordre = 3, Valeurs = Valeurs("38", "39", "40", "41", "42", "43", "44") },
            new Attribut { Code = "CONTENANCE", Libelle = "Contenance", Ordre = 4, Valeurs = Valeurs("250ML", "500ML", "1L", "5L") });

        await Si(db.MotifsAjustement,
            new MotifAjustement { Code = "CASSE", Libelle = "Casse / détérioration" },
            new MotifAjustement { Code = "PEREMP", Libelle = "Péremption" },
            new MotifAjustement { Code = "PERTE", Libelle = "Perte / vol" },
            new MotifAjustement { Code = "ERREUR", Libelle = "Correction d'erreur" },
            new MotifAjustement { Code = "ECHANT", Libelle = "Échantillon / usage interne" },
            new MotifAjustement { Code = "INIT", Libelle = "Stock initial" });

        await Si(db.CategoriesCharge,
            new CategorieCharge { Code = "LOYER", Libelle = "Loyer et charges locatives", CompteComptable = "6132" },
            new CategorieCharge { Code = "ELEC", Libelle = "Électricité et gaz (STEG)", CompteComptable = "6061" },
            new CategorieCharge { Code = "EAU", Libelle = "Eau (SONEDE)", CompteComptable = "6061" },
            new CategorieCharge { Code = "TELECOM", Libelle = "Téléphone et internet", CompteComptable = "626" },
            new CategorieCharge { Code = "CARBU", Libelle = "Carburant", CompteComptable = "6066" },
            new CategorieCharge { Code = "ENTRET", Libelle = "Entretien et réparations", CompteComptable = "615" },
            new CategorieCharge { Code = "HONOR", Libelle = "Honoraires", CompteComptable = "6226" },
            new CategorieCharge { Code = "ASSUR", Libelle = "Assurances", CompteComptable = "616" },
            new CategorieCharge { Code = "TRANSP", Libelle = "Transport et déplacements", CompteComptable = "624" },
            new CategorieCharge { Code = "FOURN", Libelle = "Fournitures de bureau", CompteComptable = "6064" },
            new CategorieCharge { Code = "PUB", Libelle = "Publicité et communication", CompteComptable = "623" },
            new CategorieCharge { Code = "BANQUE", Libelle = "Frais bancaires", CompteComptable = "627" },
            new CategorieCharge { Code = "LOGIC", Libelle = "Logiciels et abonnements", CompteComptable = "6135" },
            new CategorieCharge { Code = "AUTRE", Libelle = "Autres charges", CompteComptable = "628" });

        await ProfilsTypes(db);

        if (!await db.Utilisateurs.AnyAsync())
        {
            var admin = new Utilisateur { Login = config["ERP_ADMIN_LOGIN"] ?? "admin", NomComplet = "Administrateur", Role = RoleUtilisateur.Admin, TousDepots = true };
            admin.PasswordHash = new PasswordHasher<Utilisateur>().HashPassword(admin, config["ERP_ADMIN_PASSWORD"] ?? "ChangeMe!2026");
            db.Utilisateurs.Add(admin);
            await db.SaveChangesAsync();
        }
    }

    static ProfilDroit D(string m, string droits) => new()
    { Module = m, Lire = droits.Contains('L'), Creer = droits.Contains('C'), Modifier = droits.Contains('M'), Supprimer = droits.Contains('S') };

    /// <summary>Droits par défaut d'un module pour chaque profil type (vide = aucun).</summary>
    // L'assistant ne montre que les données des modules déjà autorisés au profil : lecture accordée à tous les profils types
    static string DroitsTypes(string profil, ModuleErp m) => m.Code == Modules.Assistant ? "L" : profil switch
    {
        "Commercial" => m.Code switch
        {
            Modules.TableauDeBord or Modules.Articles or Modules.Stock or Modules.Etiquettes => "L",
            Modules.Tiers or Modules.Factures or Modules.Livraisons or Modules.Location or Modules.Pos or Modules.Contrats or Modules.Communication => "LCM",
            Modules.Devis or Modules.CommandesClients => "LCMS", Modules.Reglements or Modules.Caisse => "LC", _ => "",
        },
        "Magasinier" => m.Code switch
        {
            Modules.Articles or Modules.Commandes or Modules.Depots or Modules.Location or Modules.Etiquettes or Modules.Fabrication => "L",
            Modules.Stock or Modules.Inventaires or Modules.Livraisons or Modules.Receptions => "LCM", Modules.DemandesTransfert => "LCMS", _ => "",
        },
        "Comptable" => m.Code switch
        {
            Modules.RhPaie => "L",
            Modules.Utilisateurs or Modules.Reprise => "",
            Modules.Reglements or Modules.FacturesFournisseurs or Modules.PaiementsFournisseurs or Modules.Caisse or Modules.Banque or Modules.OrdresPaiement
                or Modules.BordereauxCheques or Modules.BordereauxTraites or Modules.Comptabilite or Modules.Immobilisations => "LCMS",
            Modules.Tej => "LCM", Modules.Efacture or Modules.JoFotara => "LM", Modules.Communication => "LC", _ => "L",
        },
        "Consultation" => m.Groupe == "Administration" || m.Code == Modules.RhPaie ? "" : "L",
        "Responsable RH" => m.Code switch
        {
            Modules.Rh or Modules.RhPresence or Modules.RhConges or Modules.RhPaie => "LCMS", Modules.TableauDeBord or Modules.OrdresPaiement => "L", _ => "",
        },
        "Chef d'équipe (présence)" => m.Code switch
        {
            Modules.RhPresence => "LCM", Modules.RhConges => "LC", _ => "",
        },
        "Responsable production" => m.Code switch
        {
            Modules.Fabrication => "LCMS", Modules.Stock or Modules.DemandesTransfert => "LCM",
            Modules.Articles or Modules.Depots or Modules.Commandes or Modules.TableauDeBord => "L", _ => "",
        },
        "Responsable restauration" => m.Code switch
        {
            Modules.Restauration or Modules.Pos => "LCMS", Modules.Cuisine => "LM", Modules.Tiers => "LCM",
            Modules.Articles or Modules.Stock or Modules.Depots or Modules.Fabrication or Modules.TableauDeBord => "L", _ => "",
        },
        "Service en salle" => m.Code switch
        {
            Modules.Restauration => "LCM", Modules.Tiers => "L", _ => "",
        },
        "Cuisine" => m.Code == Modules.Cuisine ? "LM" : "",
        "Caissier restauration" => m.Code switch
        {
            Modules.Restauration => "LM", Modules.Pos => "LC", Modules.Tiers => "L", _ => "",
        },
        "Trésorier" => m.Code switch
        {
            Modules.Banque or Modules.Caisse or Modules.Reglements or Modules.BordereauxCheques or Modules.BordereauxTraites or Modules.PaiementsFournisseurs or Modules.OrdresPaiement => "LCMS",
            Modules.TableauDeBord or Modules.Tiers or Modules.Factures or Modules.FacturesFournisseurs => "L", _ => "",
        },
        "Responsable des immobilisations" => m.Code switch
        {
            Modules.Immobilisations => "LCMS", Modules.Gmao or Modules.FacturesFournisseurs or Modules.Comptabilite or Modules.Tiers or Modules.Depots or Modules.Rh => "L", _ => "",
        },
        "Responsable maintenance" => m.Code switch
        {
            Modules.Gmao => "LCMS", Modules.GmaoDemandes => "LCM", Modules.GmaoCloture => "LM", Modules.Immobilisations or Modules.Parc => "L",
            Modules.Articles or Modules.Stock or Modules.Depots or Modules.Tiers or Modules.Commandes or Modules.Rh => "L", _ => "",
        },
        "Technicien de maintenance" => m.Code switch
        {
            Modules.Gmao => "LM", Modules.GmaoDemandes => "LC", Modules.Articles or Modules.Stock => "L", _ => "",
        },
        "Demandeur d'intervention" => m.Code == Modules.GmaoDemandes ? "LC" : "",
        "Responsable BTP" => m.Code switch
        {
            Modules.Btp => "LCMS", Modules.BtpTerrain => "LCM",
            Modules.Tiers or Modules.Articles or Modules.Stock or Modules.Depots or Modules.Devis or Modules.CommandesClients or Modules.Factures
                or Modules.Commandes or Modules.FacturesFournisseurs => "L", _ => "",
        },
        "Conducteur de travaux" => m.Code switch
        {
            Modules.Btp or Modules.BtpTerrain => "LCM",
            Modules.Tiers or Modules.Articles or Modules.Stock or Modules.Depots => "L", _ => "",
        },
        "Chef de chantier" => m.Code == Modules.BtpTerrain ? "LCM" : "",
        "Responsable analytique" => m.Code switch
        {
            Modules.Analytique => "LCMS", Modules.AnalytiqueParametrage => "LCM",
            Modules.Factures or Modules.FacturesFournisseurs or Modules.Btp or Modules.Depots => "L", _ => "",
        },
        "Comptable analytique" => m.Code switch
        {
            Modules.Analytique => "LCM", Modules.AnalytiqueParametrage => "L",
            Modules.Factures or Modules.FacturesFournisseurs or Modules.Btp or Modules.Depots => "L", _ => "",
        },
        "Consultation analytique" => m.Code is Modules.Analytique or Modules.AnalytiqueParametrage ? "L" : "",
        "Gestionnaire du parc automobile" => m.Code switch
        {
            Modules.Parc or Modules.ParcReservations => "LCMS", Modules.GmaoDemandes => "LC",
            Modules.Gmao or Modules.Immobilisations or Modules.Rh or Modules.Tiers or Modules.Depots or Modules.FacturesFournisseurs => "L", _ => "",
        },
        "Conducteur (réservation de véhicules)" => m.Code == Modules.ParcReservations ? "LC" : m.Code == Modules.GmaoDemandes ? "LC" : "",
        "Gestionnaire des contrats" => m.Code switch
        {
            Modules.Contrats => "LCMS", Modules.Tiers => "LCM", Modules.Communication => "LC",
            Modules.TableauDeBord or Modules.Articles or Modules.Devis or Modules.CommandesClients or Modules.Factures or Modules.Reglements
                or Modules.FacturesFournisseurs => "L", _ => "",
        },
        _ => "",
    };

    static readonly (string Nom, string Description)[] Types =
    [
        ("Commercial", "Tiers, devis, factures, livraisons et encaissements"),
        ("Magasinier", "Stock, transferts, inventaires, réceptions et livraisons"),
        ("Comptable", "Consultation de tout, comptabilité générale, règlements, banque, achats, retenues et facture électronique"),
        ("Consultation", "Lecture seule sur tous les modules sauf l'administration"),
        ("Responsable RH", "Employés, contrats, planning, pointeuses, présence, congés et paie"),
        ("Chef d'équipe (présence)", "Planning, pointages et présence de son équipe, saisie des demandes de congé"),
        ("Responsable production", "Ordres de fabrication, nomenclatures, postes, consommations de stock"),
        ("Responsable restauration", "Salle, carte, commandes, cuisine, événements traiteur et encaissement POS"),
        ("Service en salle", "Tables, carte et commandes, envoi en cuisine et suivi du service"),
        ("Cuisine", "Bons de préparation et avancement en cuisine, sans prix ni encaissement"),
        ("Caissier restauration", "Consultation des commandes et encaissement dans une session POS"),
        ("Trésorier", "Banque, caisse, règlements, bordereaux, paiements fournisseurs"),
        ("Responsable des immobilisations", "Registre des immobilisations, acquisitions, mises en service, affectations, amortissements, dépréciations, sorties et inventaires ; consultation des achats, de la GMAO et de la comptabilité"),
        ("Responsable maintenance", "GMAO : équipements, plans préventifs, ordres de travail, demandes d'intervention, indicateurs ; consultation du stock et des achats"),
        ("Technicien de maintenance", "Réalisation des ordres de travail : tâches, temps, pièces, diagnostic ; signalement des pannes"),
        ("Demandeur d'intervention", "Signaler une panne ou une anomalie sur un équipement et suivre sa demande"),
        ("Responsable BTP", "Dossiers de chantier, budgets, coûts, consommations, suivi terrain et consultation des pièces commerciales"),
        ("Conducteur de travaux", "Organisation des chantiers, lots, planning, suivi des coûts, dépenses et matériaux"),
        ("Chef de chantier", "Planning, avancement et journal de terrain, sans budgets ni données financières"),
        ("Responsable analytique", "Configuration analytique (tous dépôts), journal, validations, extournes, budgets et rapports"),
        ("Comptable analytique", "Saisie et import des pièces, ventilation, validation, budgets et rapports des dépôts affectés"),
        ("Consultation analytique", "Lecture du journal, des référentiels, des budgets et des rapports analytiques des dépôts affectés"),
        ("Gestionnaire du parc automobile", "Véhicules, affectations, carburant, échéances, assurances, sinistres, réservations et coûts ; signalement des pannes à la maintenance"),
        ("Conducteur (réservation de véhicules)", "Demander un véhicule de pool, suivre ses réservations et signaler une panne"),
        ("Gestionnaire des contrats", "Rédaction, approbation, signature, suivi des échéances, renouvellements et facturation des contrats ; consultation des pièces commerciales"),
    ];

    /// <summary>
    /// Profils types : créés à la première installation ; à chaque mise à jour qui ajoute des modules, ceux-ci reçoivent
    /// leurs droits par défaut dans les profils types existants (sans toucher aux modules déjà réglés), et les profils types
    /// liés à ces nouveaux modules sont créés. Une seule fois par module : un réglage de l'administrateur n'est jamais écrasé.
    /// </summary>
    static async Task ProfilsTypes(ErpDbContext db)
    {
        var p = await db.Parametres.FirstAsync();
        var tous = Modules.Tous.Select(m => m.Code).ToList();
        var premiere = !await db.Profils.AnyAsync();
        // Installations antérieures à ce suivi : les modules récents sont considérés comme nouveaux
        string[] recents = [Modules.Banque, Modules.Fabrication, Modules.Rh, Modules.RhPresence, Modules.RhConges, Modules.RhPaie, Modules.Restauration, Modules.Cuisine, Modules.Btp, Modules.BtpTerrain, Modules.Analytique, Modules.AnalytiqueParametrage, Modules.Assistant, Modules.Comptabilite, Modules.CommandesClients];
        var connus = p.ModulesProfilsConnus != null ? p.ModulesProfilsConnus.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet()
            : premiere ? [] : tous.Except(recents).ToHashSet();
        var nouveaux = Modules.Tous.Where(m => premiere || !connus.Contains(m.Code)).ToList();
        if (nouveaux.Count == 0) return;
        var profils = await db.Profils.Include(x => x.Droits).ToListAsync();
        foreach (var (nom, description) in Types)
        {
            var droits = nouveaux.Select(m => D(m.Code, DroitsTypes(nom, m))).Where(d => d.Lire).ToList();
            var pr = profils.FirstOrDefault(x => x.Nom == nom);
            if (pr == null)
            {
                // Profil type créé à l'installation, ou quand un de ses modules arrive avec la mise à jour
                if (droits.Count == 0) continue;
                if (!premiere)
                    droits = Modules.Tous.Select(m => D(m.Code, DroitsTypes(nom, m))).Where(d => d.Lire).ToList();
                db.Profils.Add(new Profil { Nom = nom, Description = description, Droits = droits });
            }
            else
                foreach (var d in droits.Where(d => pr.Droits.All(x => x.Module != d.Module))) pr.Droits.Add(d);
        }
        p.ModulesProfilsConnus = string.Join(",", tous);
        await db.SaveChangesAsync();
    }

    static List<AttributValeur> Valeurs(params string[] v) =>
        v.Select((x, i) => new AttributValeur { Code = x, Libelle = x, Ordre = i + 1 }).ToList();
}
