using System.Globalization;
using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

/// <summary>Champ utilisable dans un modèle Word : nom à écrire entre accolades, explication, exemple et types de document concernés.</summary>
public record ChampDocumentRh(string Nom, string Groupe, string Libelle, string Exemple, TypeDocumentRh[]? Types = null);

/// <summary>Modèles Word des documents RH : catalogue des champs, modèles d'exemple, contrôle à l'import et édition d'un document rempli.</summary>
public class DocumentsRh(ErpDbContext db, Droits droits)
{
    public const string TypeDocx = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    public const int TailleMax = 5 * 1024 * 1024;

    public static readonly Dictionary<TypeDocumentRh, string> Libelles = new()
    {
        [TypeDocumentRh.Attestation] = "Attestation de travail", [TypeDocumentRh.AttestationSalaire] = "Attestation de salaire", [TypeDocumentRh.Certificat] = "Certificat de travail",
        [TypeDocumentRh.FicheIndividuelle] = "Fiche individuelle", [TypeDocumentRh.Contrat] = "Contrat de travail / avenant",
        [TypeDocumentRh.Bulletin] = "Bulletin de paie", [TypeDocumentRh.Sanction] = "Sanction disciplinaire (lettre, convocation)",
        [TypeDocumentRh.CertificatRetenue] = "Certificat de retenue d'impôt", [TypeDocumentRh.Autre] = "Autre document (employé)",
    };

    static readonly TypeDocumentRh[] AvecContrat = [TypeDocumentRh.Attestation, TypeDocumentRh.AttestationSalaire, TypeDocumentRh.Certificat, TypeDocumentRh.FicheIndividuelle, TypeDocumentRh.Contrat, TypeDocumentRh.Autre];
    static readonly TypeDocumentRh[] Bul = [TypeDocumentRh.Bulletin];
    static readonly TypeDocumentRh[] San = [TypeDocumentRh.Sanction];
    static readonly TypeDocumentRh[] Ret = [TypeDocumentRh.CertificatRetenue];
    static readonly TypeDocumentRh[] Sal = [TypeDocumentRh.AttestationSalaire];
    static readonly TypeDocumentRh[] RetSal = [TypeDocumentRh.CertificatRetenue, TypeDocumentRh.AttestationSalaire];

    static ChampDocumentRh F(string nom, string groupe, string libelle, string exemple, TypeDocumentRh[]? types = null) => new(nom, groupe, libelle, exemple, types);

    public static readonly ChampDocumentRh[] Catalogue =
    [
        F("date", "Document", "Date du jour", "15/12/2026"), F("date_longue", "Document", "Date du jour en toutes lettres", "15 décembre 2026"),
        F("ville_signature", "Document", "Lieu de signature (ville de la société)", "Tunis"), F("signataire", "Document", "Signataire (responsable RH des paramètres)", "Le Directeur général"),
        F("annee", "Document", "Année en cours", "2026"),

        F("societe.raison_sociale", "Société", "Raison sociale", "Ma Société SARL"), F("societe.forme_juridique", "Société", "Forme juridique", "SARL"),
        F("societe.matricule_fiscal", "Société", "Matricule fiscal", "1234567/A/M/000"), F("societe.registre_commerce", "Société", "Registre du commerce", "B0123452020"),
        F("societe.adresse", "Société", "Adresse", "12 rue de Tunis"), F("societe.code_postal", "Société", "Code postal", "1000"), F("societe.ville", "Société", "Ville", "Tunis"),
        F("societe.adresse_complete", "Société", "Adresse, code postal et ville", "12 rue de Tunis 1000 Tunis"),
        F("societe.telephone", "Société", "Téléphone", "71 000 000"), F("societe.email", "Société", "Email", "contact@societe.tn"),
        F("societe.cnss_employeur", "Société", "N° d'affiliation employeur CNSS", "123456-78"), F("societe.convention_collective", "Société", "Convention collective", "Commerce"),

        F("employe.matricule", "Employé", "Matricule", "E0002"), F("employe.civilite", "Employé", "Civilité (M., Mme ou celle de la fiche)", "Mme"),
        F("employe.nom", "Employé", "Nom", "Ben Ali"), F("employe.prenom", "Employé", "Prénom", "Sonia"), F("employe.nom_complet", "Employé", "Prénom et nom", "Sonia Ben Ali"),
        F("employe.nom_arabe", "Employé", "Nom en arabe", "سنية بن علي"), F("employe.sexe", "Employé", "Sexe", "Femme"),
        F("employe.ne", "Employé", "« né » ou « née » selon le sexe", "née"), F("employe.e", "Employé", "« e » au féminin (employé{{employe.e}})", "e"),
        F("employe.il", "Employé", "« il » ou « elle »", "elle"),
        F("employe.date_naissance", "Employé", "Date de naissance", "12/03/1990"), F("employe.lieu_naissance", "Employé", "Lieu de naissance", "Sfax"),
        F("employe.nationalite", "Employé", "Nationalité", "Tunisienne"), F("employe.cin", "Employé", "N° CIN", "01234567"),
        F("employe.cin_delivree_le", "Employé", "CIN délivrée le", "05/06/2015"), F("employe.cin_delivree_a", "Employé", "CIN délivrée à", "Tunis"),
        F("employe.passeport", "Employé", "N° de passeport", ""), F("employe.cnss", "Employé", "N° CNSS", "1234567-89"),
        F("employe.date_affiliation_cnss", "Employé", "Date d'affiliation CNSS", "01/02/2020"),
        F("employe.adresse", "Employé", "Adresse", "5 rue Ibn Khaldoun"), F("employe.code_postal", "Employé", "Code postal", "2080"), F("employe.ville", "Employé", "Ville", "Ariana"),
        F("employe.gouvernorat", "Employé", "Gouvernorat", "Ariana"), F("employe.adresse_complete", "Employé", "Adresse, code postal et ville", "5 rue Ibn Khaldoun 2080 Ariana"),
        F("employe.telephone", "Employé", "Téléphone", "22 000 000"), F("employe.email", "Employé", "Email", "sonia@exemple.tn"),
        F("employe.situation_familiale", "Employé", "Situation familiale", "Mariée"), F("employe.enfants", "Employé", "Enfants à charge", "2"),
        F("employe.chef_de_famille", "Employé", "Chef de famille (Oui / Non)", "Non"),
        F("employe.date_embauche", "Employé", "Date d'embauche", "01/02/2020"), F("employe.date_anciennete", "Employé", "Date d'ancienneté (sinon embauche)", "01/02/2020"),
        F("employe.anciennete", "Employé", "Ancienneté à la date du document ou de sortie", "6 ans et 10 mois"),
        F("employe.date_sortie", "Employé", "Date de sortie", "31/12/2026"), F("employe.motif_sortie", "Employé", "Motif de sortie", "Démission"),
        F("employe.fonction", "Employé", "Fonction (sinon qualification)", "Comptable"), F("employe.service", "Employé", "Service", "Finance"),
        F("employe.categorie", "Employé", "Catégorie", "B"), F("employe.echelon", "Employé", "Échelon", "4"), F("employe.qualification", "Employé", "Qualification", "Cadre"),
        F("employe.lieu_travail", "Employé", "Lieu de travail", "Siège"), F("employe.salaire_base", "Employé", "Salaire de base", "1 400,000"),
        F("employe.mode_paiement", "Employé", "Mode de paiement du salaire", "Virement"), F("employe.rib", "Employé", "RIB", "08 000 0000000000000 00"),
        F("employe.niveau_etude", "Employé", "Niveau d'étude", "Bac + 3"), F("employe.diplome", "Employé", "Diplôme", "Licence"),

        F("contrat.numero", "Contrat", "N° du contrat (dernier contrat pour les autres documents)", "CT2026-0012", AvecContrat),
        F("contrat.type", "Contrat", "Type de contrat", "CDI", AvecContrat), F("contrat.date_debut", "Contrat", "Date de début", "01/02/2020", AvecContrat),
        F("contrat.date_fin", "Contrat", "Date de fin", "", AvecContrat), F("contrat.duree", "Contrat", "Durée (déterminée du … au … / indéterminée)", "indéterminée", AvecContrat),
        F("contrat.fin_essai", "Contrat", "Fin de la période d'essai", "31/07/2020", AvecContrat),
        F("contrat.salaire_base", "Contrat", "Salaire de base du contrat", "1 400,000", AvecContrat), F("contrat.salaire_lettres", "Contrat", "Salaire de base en lettres", "mille quatre cents dinars", AvecContrat),
        F("contrat.heures_hebdomadaires", "Contrat", "Heures par semaine", "48", AvecContrat), F("contrat.lieu_travail", "Contrat", "Lieu de travail", "Siège", AvecContrat),
        F("contrat.categorie", "Contrat", "Catégorie", "B", AvecContrat), F("contrat.echelon", "Contrat", "Échelon", "4", AvecContrat),
        F("contrat.avantages", "Contrat", "Avantages", "Prime de transport", AvecContrat), F("contrat.clauses", "Contrat", "Clauses particulières", "", AvecContrat),
        F("contrat.preavis_jours", "Contrat", "Préavis (jours)", "30", AvecContrat), F("contrat.signe_le", "Contrat", "Signé le", "28/01/2020", AvecContrat),
        F("contrat.date_rupture", "Contrat", "Date de rupture", "", AvecContrat), F("contrat.motif_rupture", "Contrat", "Motif de rupture", "", AvecContrat),

        F("bulletin.numero", "Bulletin", "N° du bulletin", "BP2026-11-0002", Bul), F("bulletin.periode", "Bulletin", "Période", "novembre 2026", Bul),
        F("bulletin.mois", "Bulletin", "Mois (nombre)", "11", Bul), F("bulletin.annee", "Bulletin", "Année", "2026", Bul),
        F("bulletin.type_contrat", "Bulletin", "Contrat", "CDI", Bul),
        F("bulletin.jours_travailles", "Bulletin", "Jours travaillés", "26", Bul), F("bulletin.jours_absence", "Bulletin", "Jours d'absence", "0", Bul),
        F("bulletin.jours_conges", "Bulletin", "Jours de congé", "0", Bul), F("bulletin.heures_travaillees", "Bulletin", "Heures travaillées", "208", Bul),
        F("bulletin.heures_sup", "Bulletin", "Heures supplémentaires", "4", Bul), F("bulletin.salaire_base", "Bulletin", "Salaire de base", "1 400,000", Bul),
        F("bulletin.brut", "Bulletin", "Salaire brut", "1 520,000", Bul), F("bulletin.base_cnss", "Bulletin", "Base CNSS", "1 520,000", Bul),
        F("bulletin.cnss", "Bulletin", "Retenue CNSS salarié", "140,688", Bul), F("bulletin.brut_imposable", "Bulletin", "Brut imposable", "1 379,312", Bul),
        F("bulletin.frais_professionnels", "Bulletin", "Frais professionnels", "137,931", Bul), F("bulletin.net_imposable", "Bulletin", "Net imposable", "1 141,381", Bul),
        F("bulletin.irpp", "Bulletin", "IRPP", "180,000", Bul), F("bulletin.css", "Bulletin", "Contribution sociale de solidarité", "6,897", Bul),
        F("bulletin.autres_retenues", "Bulletin", "Autres retenues (avances, prêts…)", "0,000", Bul), F("bulletin.net", "Bulletin", "Net à payer", "1 192,415", Bul),
        F("bulletin.net_lettres", "Bulletin", "Net à payer en lettres", "mille cent quatre-vingt-douze dinars et quatre cent quinze millimes", Bul),
        F("bulletin.cnss_patronal", "Bulletin", "Cotisations patronales", "250,000", Bul), F("bulletin.cout_employeur", "Bulletin", "Coût employeur", "1 800,000", Bul),
        F("bulletin.mode_paiement", "Bulletin", "Mode de paiement", "Virement", Bul), F("bulletin.rib", "Bulletin", "RIB", "", Bul),
        F("ligne.code", "Lignes du bulletin (ligne de tableau répétée)", "Code de la rubrique", "SB", Bul), F("ligne.libelle", "Lignes du bulletin (ligne de tableau répétée)", "Libellé", "Salaire de base", Bul),
        F("ligne.base", "Lignes du bulletin (ligne de tableau répétée)", "Base", "1 400,000", Bul), F("ligne.taux", "Lignes du bulletin (ligne de tableau répétée)", "Taux", "9,18", Bul),
        F("ligne.quantite", "Lignes du bulletin (ligne de tableau répétée)", "Nombre", "26", Bul), F("ligne.gain", "Lignes du bulletin (ligne de tableau répétée)", "Gain", "1 400,000", Bul),
        F("ligne.retenue", "Lignes du bulletin (ligne de tableau répétée)", "Retenue", "", Bul), F("ligne.patronal", "Lignes du bulletin (ligne de tableau répétée)", "Part patronale", "", Bul),

        F("sanction.numero", "Sanction", "N° de la sanction", "SAN2026-0002", San), F("sanction.type", "Sanction", "Type de sanction", "Avertissement", San),
        F("sanction.date_faits", "Sanction", "Date des faits", "02/12/2026", San), F("sanction.faits", "Sanction", "Faits reprochés", "Retards répétés", San),
        F("sanction.date_convocation", "Sanction", "Date de convocation", "05/12/2026", San), F("sanction.date_entretien", "Sanction", "Date de l'entretien", "08/12/2026", San),
        F("sanction.compte_rendu", "Sanction", "Explications du salarié (compte rendu)", "", San), F("sanction.date_decision", "Sanction", "Date de la décision", "10/12/2026", San),
        F("sanction.date_notification", "Sanction", "Date de notification", "11/12/2026", San), F("sanction.du", "Sanction", "Mise à pied du", "", San),
        F("sanction.au", "Sanction", "Mise à pied au", "", San), F("sanction.reprise", "Sanction", "Reprise du travail le (lendemain de la mise à pied)", "", San),
        F("sanction.sans_salaire", "Sanction", "Sans salaire (Oui / Non)", "Non", San), F("sanction.decision", "Sanction", "Décision", "", San),

        F("retenue.annee", "Certificat de retenue", "Année", "2026", Ret), F("retenue.brut", "Certificat de retenue", "Salaire brut de l'année", "18 240,000", Ret),
        F("retenue.cnss", "Certificat de retenue", "Retenues CNSS", "1 688,256", Ret), F("retenue.imposable", "Certificat de retenue", "Net imposable", "13 696,572", Ret),
        F("retenue.irpp", "Certificat de retenue", "IRPP retenu", "2 160,000", Ret), F("retenue.css", "Certificat de retenue", "CSS retenue", "82,764", Ret),
        F("retenue.total", "Certificat de retenue", "Total retenu (IRPP + CSS)", "2 242,764", Ret), F("retenue.net", "Certificat de retenue", "Net payé", "14 308,980", Ret),
        F("retenue.mois", "Certificat de retenue", "Nombre de bulletins", "12", Ret),
        F("salaire.periode", "Attestation de salaire", "Période couverte", "septembre 2026 à novembre 2026", Sal),
        F("salaire.nb_mois", "Attestation de salaire", "Nombre de mois (bulletins validés)", "3", Sal),
        F("salaire.brut_moyen", "Attestation de salaire", "Salaire brut mensuel moyen", "1 520,000", Sal),
        F("salaire.brut_moyen_lettres", "Attestation de salaire", "Salaire brut moyen en lettres", "mille cinq cent vingt dinars", Sal),
        F("salaire.net_moyen", "Attestation de salaire", "Salaire net mensuel moyen", "1 192,415", Sal),
        F("salaire.net_moyen_lettres", "Attestation de salaire", "Salaire net moyen en lettres", "mille cent quatre-vingt-douze dinars et quatre cent quinze millimes", Sal),
        F("salaire.brut_total", "Attestation de salaire", "Total brut de la période", "4 560,000", Sal),
        F("salaire.net_total", "Attestation de salaire", "Total net de la période", "3 577,245", Sal),
        F("salaire.dernier_brut", "Attestation de salaire", "Brut du dernier mois", "1 520,000", Sal),
        F("salaire.dernier_net", "Attestation de salaire", "Net du dernier mois", "1 192,415", Sal),
        F("salaire.dernier_mois", "Attestation de salaire", "Dernier mois payé", "novembre 2026", Sal),
        F("mois.periode", "Mois (ligne de tableau répétée)", "Mois", "janvier 2026", RetSal), F("mois.brut", "Mois (ligne de tableau répétée)", "Brut", "1 520,000", RetSal),
        F("mois.imposable", "Mois (ligne de tableau répétée)", "Net imposable", "1 141,381", RetSal), F("mois.irpp", "Mois (ligne de tableau répétée)", "IRPP", "180,000", RetSal),
        F("mois.css", "Mois (ligne de tableau répétée)", "CSS", "6,897", RetSal), F("mois.net", "Mois (ligne de tableau répétée)", "Net payé", "1 192,415", RetSal),
    ];

    static readonly HashSet<string> CatalogueCles = Catalogue.Select(c => ModeleWord.Cle(c.Nom)).ToHashSet();

    public static IEnumerable<ChampDocumentRh> ChampsDe(TypeDocumentRh type) => Catalogue.Where(c => c.Types == null || c.Types.Contains(type));

    // ───────────── Mise en forme ─────────────

    static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    static readonly NumberFormatInfo Nombres = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = " " };
    static string? D(DateOnly? d) => d?.ToString("dd/MM/yyyy");
    static string M(decimal m) => m.ToString("#,##0.000", Nombres);
    static string? Mn(decimal? m) => m == null || m == 0 ? null : M(m.Value);
    static string Q(decimal q) => q.ToString("#,##0.##", Nombres);
    static string On(bool b) => b ? "Oui" : "Non";
    static string Mois(int annee, int mois) => new DateTime(annee, mois, 1).ToString("MMMM yyyy", Fr);

    static readonly Dictionary<TypeContrat, string> TypesContrat = new()
    {
        [TypeContrat.Cdi] = "CDI", [TypeContrat.Cdd] = "CDD", [TypeContrat.Sivp] = "SIVP", [TypeContrat.Karama] = "Contrat Karama", [TypeContrat.Stage] = "Stage",
        [TypeContrat.Apprentissage] = "Apprentissage", [TypeContrat.Saisonnier] = "Saisonnier", [TypeContrat.Interim] = "Intérim", [TypeContrat.Chantier] = "Contrat de chantier",
        [TypeContrat.TempsPartiel] = "Temps partiel", [TypeContrat.Consultant] = "Consultant / prestataire",
    };
    static readonly Dictionary<TypeSanction, string> TypesSanction = new()
    {
        [TypeSanction.Avertissement] = "Avertissement", [TypeSanction.Blame] = "Blâme", [TypeSanction.MiseAPiedConservatoire] = "Mise à pied conservatoire",
        [TypeSanction.MiseAPiedDisciplinaire] = "Mise à pied disciplinaire", [TypeSanction.Mutation] = "Mutation disciplinaire", [TypeSanction.Retrogradation] = "Rétrogradation",
        [TypeSanction.Licenciement] = "Licenciement",
    };

    static string Anciennete(DateOnly debut, DateOnly fin)
    {
        var mois = (fin.Year - debut.Year) * 12 + fin.Month - debut.Month - (fin.Day < debut.Day ? 1 : 0);
        if (mois < 0) mois = 0;
        int a = mois / 12, m = mois % 12;
        var parts = new List<string>();
        if (a > 0) parts.Add(a == 1 ? "1 an" : $"{a} ans");
        if (m > 0 || a == 0) parts.Add($"{m} mois");
        return string.Join(" et ", parts);
    }

    // ───────────── Valeurs ─────────────

    async Task<Dictionary<string, string?>> Communs()
    {
        var s = await db.Societes.AsNoTracking().FirstOrDefaultAsync() ?? new Societe();
        var p = await db.ParametresRh.AsNoTracking().FirstOrDefaultAsync() ?? new ParametresRh();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        return new()
        {
            ["date"] = D(auj), ["date_longue"] = auj.ToString("d MMMM yyyy", Fr), ["ville_signature"] = s.Ville, ["signataire"] = p.ResponsableRh ?? "La Direction",
            ["annee"] = auj.Year.ToString(),
            ["societe.raison_sociale"] = s.RaisonSociale, ["societe.forme_juridique"] = s.FormeJuridique, ["societe.matricule_fiscal"] = s.MatriculeFiscal,
            ["societe.registre_commerce"] = s.RegistreCommerce, ["societe.adresse"] = s.Adresse, ["societe.code_postal"] = s.CodePostal, ["societe.ville"] = s.Ville,
            ["societe.adresse_complete"] = string.Join(" ", new[] { s.Adresse, s.CodePostal, s.Ville }.Where(x => !string.IsNullOrWhiteSpace(x))),
            ["societe.telephone"] = s.Telephone, ["societe.email"] = s.Email, ["societe.cnss_employeur"] = p.NumeroCnssEmployeur, ["societe.convention_collective"] = p.ConventionCollective,
        };
    }

    static void Employe(Dictionary<string, string?> v, Employe e)
    {
        var femme = e.Sexe == Sexe.Femme;
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var situation = e.SituationFamiliale switch
        {
            SituationFamiliale.Marie => femme ? "Mariée" : "Marié", SituationFamiliale.Divorce => femme ? "Divorcée" : "Divorcé",
            SituationFamiliale.Veuf => femme ? "Veuve" : "Veuf", _ => femme ? "Célibataire" : "Célibataire",
        };
        v["employe.matricule"] = e.Matricule; v["employe.civilite"] = e.Civilite ?? (femme ? "Mme" : "M."); v["employe.nom"] = e.Nom; v["employe.prenom"] = e.Prenom;
        v["employe.nom_complet"] = e.NomComplet; v["employe.nom_arabe"] = e.NomArabe; v["employe.sexe"] = femme ? "Femme" : "Homme";
        v["employe.ne"] = femme ? "née" : "né"; v["employe.e"] = femme ? "e" : ""; v["employe.il"] = femme ? "elle" : "il";
        v["employe.date_naissance"] = D(e.DateNaissance); v["employe.lieu_naissance"] = e.LieuNaissance; v["employe.nationalite"] = e.Nationalite;
        v["employe.cin"] = e.Cin; v["employe.cin_delivree_le"] = D(e.CinDelivreLe); v["employe.cin_delivree_a"] = e.CinDelivreA; v["employe.passeport"] = e.Passeport;
        v["employe.cnss"] = e.NumeroCnss; v["employe.date_affiliation_cnss"] = D(e.DateAffiliationCnss);
        v["employe.adresse"] = e.Adresse; v["employe.code_postal"] = e.CodePostal; v["employe.ville"] = e.Ville; v["employe.gouvernorat"] = e.Gouvernorat;
        v["employe.adresse_complete"] = string.Join(" ", new[] { e.Adresse, e.CodePostal, e.Ville }.Where(x => !string.IsNullOrWhiteSpace(x)));
        v["employe.telephone"] = e.Telephone; v["employe.email"] = e.Email; v["employe.situation_familiale"] = situation;
        v["employe.enfants"] = e.EnfantsACharge.ToString(); v["employe.chef_de_famille"] = On(e.ChefDeFamille);
        v["employe.date_embauche"] = D(e.DateEmbauche); v["employe.date_anciennete"] = D(e.DateAnciennete ?? e.DateEmbauche);
        v["employe.anciennete"] = Anciennete(e.DateAnciennete ?? e.DateEmbauche, e.DateSortie ?? auj);
        v["employe.date_sortie"] = D(e.DateSortie); v["employe.motif_sortie"] = e.MotifSortie;
        v["employe.fonction"] = e.Fonction?.Libelle ?? e.Qualification; v["employe.service"] = e.Service?.Libelle;
        v["employe.categorie"] = e.Categorie; v["employe.echelon"] = e.Echelon; v["employe.qualification"] = e.Qualification; v["employe.lieu_travail"] = e.LieuTravail;
        v["employe.salaire_base"] = M(e.SalaireBase); v["employe.mode_paiement"] = e.ModePaiementSalaire; v["employe.rib"] = e.Rib;
        v["employe.niveau_etude"] = e.NiveauEtude; v["employe.diplome"] = e.Diplome;
    }

    static void Contrat(Dictionary<string, string?> v, ContratTravail? c)
    {
        if (c == null) return;
        v["contrat.numero"] = c.Numero; v["contrat.type"] = TypesContrat.GetValueOrDefault(c.Type, c.Type.ToString());
        v["contrat.date_debut"] = D(c.DateDebut); v["contrat.date_fin"] = D(c.DateFin);
        v["contrat.duree"] = c.DateFin == null ? "indéterminée" : $"déterminée du {D(c.DateDebut)} au {D(c.DateFin)}";
        v["contrat.fin_essai"] = D(c.FinPeriodeEssai); v["contrat.salaire_base"] = M(c.SalaireBase);
        v["contrat.salaire_lettres"] = MontantEnLettres.Convertir(c.SalaireBase); v["contrat.heures_hebdomadaires"] = Q(c.HeuresHebdomadaires);
        v["contrat.lieu_travail"] = c.LieuTravail; v["contrat.categorie"] = c.Categorie; v["contrat.echelon"] = c.Echelon;
        v["contrat.avantages"] = c.Avantages; v["contrat.clauses"] = c.Clauses; v["contrat.preavis_jours"] = c.PreavisJours.ToString();
        v["contrat.signe_le"] = D(c.SigneLe); v["contrat.date_rupture"] = D(c.DateRupture); v["contrat.motif_rupture"] = c.MotifRupture;
    }

    /// <summary>Remplit le modèle ; renvoie le fichier et son nom.</summary>
    static (byte[] Fichier, string Nom) Remplir(ModeleDocumentRh m, Dictionary<string, string?> valeurs, string suffixe,
        Dictionary<string, List<Dictionary<string, string?>>>? listes = null)
    {
        var d = valeurs.ToDictionary(k => ModeleWord.Cle(k.Key), k => k.Value);
        // Champ connu mais sans valeur : vide ; champ inconnu : laissé visible pour être corrigé dans le modèle
        var fichier = ModeleWord.Fusionner(m.Contenu, k => d.TryGetValue(k, out var x) ? x ?? "" : CatalogueCles.Contains(k) ? "" : null, listes);
        var nom = string.Concat($"{m.Libelle} {suffixe}".Split(Path.GetInvalidFileNameChars())).Trim().Replace(' ', '_');
        return (fichier, nom + ".docx");
    }

    async Task<ModeleDocumentRh> Modele(int id, params TypeDocumentRh[] types)
    {
        var m = await db.ModelesDocumentsRh.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Modèle de document introuvable.");
        if (!m.Actif) throw new ErreurMetier("Ce modèle de document est désactivé.");
        if (!types.Contains(m.Type)) throw new ErreurMetier($"Ce modèle est prévu pour : {Libelles[m.Type].ToLowerInvariant()}.");
        return m;
    }

    async Task<Employe> ChargerEmploye(int id) =>
        await db.Employes.AsNoTracking().Include(x => x.Service).Include(x => x.Fonction).FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Employé introuvable.");

    /// <summary>Attestation, certificat, fiche individuelle, autre document ou certificat de retenue d'un employé.</summary>
    public async Task<(byte[], string)> PourEmploye(int modeleId, int employeId, int? annee, int? nbMois = null)
    {
        var m = await Modele(modeleId, TypeDocumentRh.Attestation, TypeDocumentRh.AttestationSalaire, TypeDocumentRh.Certificat, TypeDocumentRh.FicheIndividuelle, TypeDocumentRh.Autre, TypeDocumentRh.CertificatRetenue, TypeDocumentRh.Contrat);
        var e = await ChargerEmploye(employeId);
        var v = await Communs();
        Employe(v, e);
        var c = await db.ContratsTravail.AsNoTracking().Where(x => x.EmployeId == employeId && x.Statut != StatutContrat.Brouillon).OrderByDescending(x => x.DateDebut).FirstOrDefaultAsync();
        Contrat(v, c);
        Dictionary<string, List<Dictionary<string, string?>>>? listes = null;
        if (m.Type == TypeDocumentRh.CertificatRetenue)
        {
            await droits.Exiger(Modules.RhPaie, ActionDroit.Lire);
            var an = annee ?? DateTime.Today.Year;
            var bs = await db.BulletinsPaie.AsNoTracking().Where(b => b.EmployeId == employeId && b.Annee == an && b.Statut != StatutBulletin.Brouillon)
                .OrderBy(b => b.Mois).ToListAsync();
            v["retenue.annee"] = an.ToString(); v["retenue.brut"] = M(bs.Sum(b => b.Brut)); v["retenue.cnss"] = M(bs.Sum(b => b.CnssSalarie));
            v["retenue.imposable"] = M(bs.Sum(b => b.NetImposable)); v["retenue.irpp"] = M(bs.Sum(b => b.Irpp)); v["retenue.css"] = M(bs.Sum(b => b.Css));
            v["retenue.total"] = M(bs.Sum(b => b.Irpp + b.Css)); v["retenue.net"] = M(bs.Sum(b => b.NetAPayer)); v["retenue.mois"] = bs.Count.ToString();
            listes = new()
            {
                ["mois"] = bs.Select(b => new Dictionary<string, string?>
                {
                    ["mois.periode"] = Mois(b.Annee, b.Mois), ["mois.brut"] = M(b.Brut), ["mois.imposable"] = M(b.NetImposable), ["mois.irpp"] = M(b.Irpp),
                    ["mois.css"] = M(b.Css), ["mois.net"] = M(b.NetAPayer),
                }).ToList(),
            };
            return Remplir(m, v, $"{e.Matricule} {an}", listes);
        }
        if (m.Type == TypeDocumentRh.AttestationSalaire)
        {
            await droits.Exiger(Modules.RhPaie, ActionDroit.Lire);
            var bs = await DerniersBulletins(employeId, nbMois ?? 3);
            v["salaire.nb_mois"] = bs.Count.ToString();
            if (bs.Count > 0)
            {
                decimal brut = bs.Sum(b => b.Brut), net = bs.Sum(b => b.NetAPayer), bm = Math.Round(brut / bs.Count, 3), nm = Math.Round(net / bs.Count, 3);
                var der = bs[^1];
                v["salaire.periode"] = bs.Count == 1 ? Mois(der.Annee, der.Mois) : $"{Mois(bs[0].Annee, bs[0].Mois)} à {Mois(der.Annee, der.Mois)}";
                v["salaire.brut_moyen"] = M(bm); v["salaire.net_moyen"] = M(nm);
                v["salaire.brut_moyen_lettres"] = MontantEnLettres.Convertir(bm); v["salaire.net_moyen_lettres"] = MontantEnLettres.Convertir(nm);
                v["salaire.brut_total"] = M(brut); v["salaire.net_total"] = M(net);
                v["salaire.dernier_brut"] = M(der.Brut); v["salaire.dernier_net"] = M(der.NetAPayer); v["salaire.dernier_mois"] = Mois(der.Annee, der.Mois);
            }
            var lignes = new Dictionary<string, List<Dictionary<string, string?>>>
            {
                ["mois"] = bs.Select(b => new Dictionary<string, string?>
                {
                    ["mois.periode"] = Mois(b.Annee, b.Mois), ["mois.brut"] = M(b.Brut), ["mois.imposable"] = M(b.NetImposable), ["mois.irpp"] = M(b.Irpp),
                    ["mois.css"] = M(b.Css), ["mois.net"] = M(b.NetAPayer),
                }).ToList(),
            };
            return Remplir(m, v, e.Matricule, lignes);
        }
        return Remplir(m, v, e.Matricule);
    }

    /// <summary>Derniers bulletins validés de l'employé (du plus ancien au plus récent), pour l'attestation de salaire.</summary>
    public async Task<List<BulletinPaie>> DerniersBulletins(int employeId, int nbMois)
    {
        nbMois = Math.Clamp(nbMois, 1, 24);
        var bs = await db.BulletinsPaie.AsNoTracking().Where(b => b.EmployeId == employeId && b.Statut != StatutBulletin.Brouillon)
            .OrderByDescending(b => b.Annee).ThenByDescending(b => b.Mois).Take(nbMois).ToListAsync();
        bs.Reverse();
        return bs;
    }

    public async Task<(byte[], string)> PourContrat(int modeleId, int contratId)
    {
        var m = await Modele(modeleId, TypeDocumentRh.Contrat, TypeDocumentRh.Autre);
        var c = await db.ContratsTravail.AsNoTracking().FirstOrDefaultAsync(x => x.Id == contratId) ?? throw new ErreurMetier("Contrat introuvable.");
        var v = await Communs();
        Employe(v, await ChargerEmploye(c.EmployeId));
        Contrat(v, c);
        return Remplir(m, v, c.Numero);
    }

    public async Task<(byte[], string)> PourBulletin(int modeleId, int bulletinId)
    {
        var m = await Modele(modeleId, TypeDocumentRh.Bulletin);
        var b = await db.BulletinsPaie.AsNoTracking().Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == bulletinId) ?? throw new ErreurMetier("Bulletin introuvable.");
        var v = await Communs();
        Employe(v, await ChargerEmploye(b.EmployeId));
        // Données figées du bulletin (situation à la date de la paie)
        v["employe.categorie"] = b.Categorie ?? v["employe.categorie"]; v["employe.echelon"] = b.Echelon ?? v["employe.echelon"];
        v["employe.fonction"] = b.Fonction ?? v["employe.fonction"]; v["employe.service"] = b.Service ?? v["employe.service"];
        v["bulletin.numero"] = b.Numero; v["bulletin.periode"] = Mois(b.Annee, b.Mois); v["bulletin.mois"] = b.Mois.ToString(); v["bulletin.annee"] = b.Annee.ToString();
        v["bulletin.type_contrat"] = b.TypeContrat; v["bulletin.jours_travailles"] = Q(b.JoursTravailles); v["bulletin.jours_absence"] = Q(b.JoursAbsence);
        v["bulletin.jours_conges"] = Q(b.JoursConges); v["bulletin.heures_travaillees"] = Q(b.HeuresTravaillees); v["bulletin.heures_sup"] = Q(b.HeuresSup);
        v["bulletin.salaire_base"] = M(b.SalaireBase); v["bulletin.brut"] = M(b.Brut); v["bulletin.base_cnss"] = M(b.BaseCnss); v["bulletin.cnss"] = M(b.CnssSalarie);
        v["bulletin.brut_imposable"] = M(b.BrutImposable); v["bulletin.frais_professionnels"] = M(b.FraisProfessionnels); v["bulletin.net_imposable"] = M(b.NetImposable);
        v["bulletin.irpp"] = M(b.Irpp); v["bulletin.css"] = M(b.Css); v["bulletin.autres_retenues"] = M(b.AutresRetenues); v["bulletin.net"] = M(b.NetAPayer);
        v["bulletin.net_lettres"] = MontantEnLettres.Convertir(b.NetAPayer); v["bulletin.cnss_patronal"] = M(b.CnssPatronal + b.AccidentTravail + b.Tfp + b.Foprolos);
        v["bulletin.cout_employeur"] = M(b.CoutEmployeur); v["bulletin.mode_paiement"] = b.ModePaiement; v["bulletin.rib"] = b.Rib;
        var listes = new Dictionary<string, List<Dictionary<string, string?>>>
        {
            ["ligne"] = b.Lignes.OrderBy(l => l.Ordre).Select(l => new Dictionary<string, string?>
            {
                ["ligne.code"] = l.Code, ["ligne.libelle"] = l.Libelle, ["ligne.base"] = Mn(l.Base), ["ligne.taux"] = l.Taux == null ? null : Q(l.Taux.Value),
                ["ligne.quantite"] = l.Quantite == null ? null : Q(l.Quantite.Value), ["ligne.gain"] = Mn(l.Gain), ["ligne.retenue"] = Mn(l.Retenue), ["ligne.patronal"] = Mn(l.Patronal),
            }).ToList(),
        };
        return Remplir(m, v, $"{b.Matricule} {b.Annee}-{b.Mois:00}", listes);
    }

    public async Task<(byte[], string)> PourSanction(int modeleId, int sanctionId)
    {
        var m = await Modele(modeleId, TypeDocumentRh.Sanction);
        var s = await db.SanctionsDisciplinaires.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sanctionId) ?? throw new ErreurMetier("Sanction introuvable.");
        var v = await Communs();
        Employe(v, await ChargerEmploye(s.EmployeId));
        v["sanction.numero"] = s.Numero; v["sanction.type"] = TypesSanction.GetValueOrDefault(s.Type, s.Type.ToString());
        v["sanction.date_faits"] = D(s.DateFaits); v["sanction.faits"] = s.Faits; v["sanction.date_convocation"] = D(s.DateConvocation);
        v["sanction.date_entretien"] = D(s.DateEntretien); v["sanction.compte_rendu"] = s.CompteRenduEntretien; v["sanction.date_decision"] = D(s.DateDecision);
        v["sanction.date_notification"] = D(s.DateNotification); v["sanction.du"] = D(s.Du); v["sanction.au"] = D(s.Au); v["sanction.reprise"] = D(s.Au?.AddDays(1));
        v["sanction.sans_salaire"] = On(s.SansSalaire); v["sanction.decision"] = s.Decision;
        return Remplir(m, v, s.Numero);
    }

    // ───────────── Conversion PDF (LibreOffice, si installé sur le serveur) ─────────────

    /// <summary>Chemin de LibreOffice : variable ERP_SOFFICE, emplacements d'installation habituels, sinon recherche dans le PATH.</summary>
    public static string? LibreOffice()
    {
        var conf = Environment.GetEnvironmentVariable("ERP_SOFFICE");
        if (!string.IsNullOrWhiteSpace(conf) && File.Exists(conf)) return conf;
        string[] candidats = OperatingSystem.IsWindows()
            ? [@"C:\Program Files\LibreOffice\program\soffice.exe", @"C:\Program Files (x86)\LibreOffice\program\soffice.exe"]
            : ["/usr/bin/soffice", "/usr/local/bin/soffice", "/usr/lib/libreoffice/program/soffice", "/opt/libreoffice/program/soffice", "/Applications/LibreOffice.app/Contents/MacOS/soffice"];
        foreach (var c in candidats) if (File.Exists(c)) return c;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            var f = Path.Combine(dir, OperatingSystem.IsWindows() ? "soffice.exe" : "soffice");
            if (File.Exists(f)) return f;
        }
        return null;
    }

    static readonly SemaphoreSlim UneConversion = new(1, 1);

    /// <summary>Convertit le document rempli en PDF (une conversion à la fois, 60 s au plus).</summary>
    public static async Task<byte[]> EnPdf(byte[] docx)
    {
        var soffice = LibreOffice() ?? throw new ErreurMetier("La conversion en PDF demande LibreOffice sur le serveur : téléchargez le document Word, ou installez LibreOffice (ou indiquez son chemin dans ERP_SOFFICE).");
        var dossier = Path.Combine(Path.GetTempPath(), "erp-doc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dossier);
        await UneConversion.WaitAsync();
        try
        {
            var source = Path.Combine(dossier, "document.docx");
            await File.WriteAllBytesAsync(source, docx);
            var psi = new System.Diagnostics.ProcessStartInfo(soffice)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = dossier,
            };
            foreach (var a in new[] { $"-env:UserInstallation=file:///{Path.Combine(dossier, "profil").Replace('\\', '/').TrimStart('/')}", "--headless", "--norestore", "--convert-to", "pdf", "--outdir", dossier, source })
                psi.ArgumentList.Add(a);
            using var proc = System.Diagnostics.Process.Start(psi) ?? throw new ErreurMetier("LibreOffice n'a pas pu être lancé.");
            using var delai = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try { await proc.WaitForExitAsync(delai.Token); }
            catch (OperationCanceledException) { try { proc.Kill(true); } catch { } throw new ErreurMetier("La conversion en PDF a dépassé le délai : téléchargez le document Word."); }
            var pdf = Path.Combine(dossier, "document.pdf");
            if (!File.Exists(pdf)) throw new ErreurMetier("La conversion en PDF a échoué : téléchargez le document Word.");
            return await File.ReadAllBytesAsync(pdf);
        }
        finally
        {
            UneConversion.Release();
            try { Directory.Delete(dossier, true); } catch { }
        }
    }

    // ───────────── Modèles d'exemple ─────────────

    /// <summary>Document Word de départ pour un type : texte type et champs, à adapter dans Word puis à importer.</summary>
    public static byte[] Exemple(TypeDocumentRh type)
    {
        ModeleWord.Bloc P(string t, bool gras = false, string? al = null) => new(t, Gras: gras, Alignement: al);
        var entete = P("{{societe.raison_sociale}}\n{{societe.adresse_complete}}\nMF : {{societe.matricule_fiscal}} · N° employeur CNSS : {{societe.cnss_employeur}}", true);
        var signature = P("Fait à {{ville_signature}}, le {{date}}\n\n{{signataire}}\n(cachet et signature)", al: "right");
        var identite = "{{employe.civilite}} {{employe.nom_complet}}, {{employe.ne}} le {{employe.date_naissance}} à {{employe.lieu_naissance}}, titulaire de la CIN n° {{employe.cin}} délivrée le {{employe.cin_delivree_le}} à {{employe.cin_delivree_a}}, immatriculé{{employe.e}} à la CNSS sous le n° {{employe.cnss}},";
        List<ModeleWord.Bloc> b = type switch
        {
            TypeDocumentRh.Attestation =>
            [
                entete, new("ATTESTATION DE TRAVAIL", Titre: true),
                P("Nous soussignés, {{societe.raison_sociale}}, représentée par {{signataire}}, attestons par la présente que :"), P(identite),
                P("est employé{{employe.e}} au sein de notre société depuis le {{employe.date_anciennete}} en qualité de {{employe.fonction}}, au service {{employe.service}}, sous contrat {{contrat.type}}, et fait toujours partie de notre effectif à ce jour."),
                P("Cette attestation est délivrée à l'intéressé{{employe.e}}, sur sa demande, pour servir et valoir ce que de droit."), signature,
            ],
            TypeDocumentRh.AttestationSalaire =>
            [
                entete, new("ATTESTATION DE SALAIRE", Titre: true),
                P("Nous soussignés, {{societe.raison_sociale}}, représentée par {{signataire}}, attestons par la présente que :"), P(identite),
                P("est employé{{employe.e}} au sein de notre société depuis le {{employe.date_anciennete}} en qualité de {{employe.fonction}}, sous contrat {{contrat.type}}, et perçoit un salaire mensuel brut moyen de {{salaire.brut_moyen}} ({{salaire.brut_moyen_lettres}}), soit un net moyen de {{salaire.net_moyen}} ({{salaire.net_moyen_lettres}}), calculé sur {{salaire.nb_mois}} mois ({{salaire.periode}})."),
                new("", Tableau: [["Mois", "Salaire brut", "Net à payer"], ["{{mois.periode}}", "{{mois.brut}}", "{{mois.net}}"], ["Total", "{{salaire.brut_total}}", "{{salaire.net_total}}"]]),
                P("Cette attestation est délivrée à l'intéressé{{employe.e}}, sur sa demande, pour servir et valoir ce que de droit."), signature,
            ],
            TypeDocumentRh.Certificat =>
            [
                entete, new("CERTIFICAT DE TRAVAIL", Titre: true),
                P("Nous soussignés, {{societe.raison_sociale}}, représentée par {{signataire}}, certifions que :"), P(identite),
                P("a été employé{{employe.e}} au sein de notre société du {{employe.date_anciennete}} au {{employe.date_sortie}} ({{employe.anciennete}}) en qualité de {{employe.fonction}}, catégorie {{employe.categorie}}, échelon {{employe.echelon}}."),
                P("{{employe.civilite}} {{employe.nom}} nous quitte libre de tout engagement."), P("Le présent certificat est délivré pour servir et valoir ce que de droit."), signature,
            ],
            TypeDocumentRh.FicheIndividuelle =>
            [
                entete, new("FICHE INDIVIDUELLE — {{employe.matricule}}", Titre: true),
                new("", Tableau:
                [
                    ["Rubrique", "Renseignement"], ["Nom et prénom", "{{employe.civilite}} {{employe.nom_complet}}"], ["Nom en arabe", "{{employe.nom_arabe}}"],
                    ["Naissance", "{{employe.date_naissance}} à {{employe.lieu_naissance}}"], ["Nationalité", "{{employe.nationalite}}"],
                    ["CIN", "{{employe.cin}} du {{employe.cin_delivree_le}} à {{employe.cin_delivree_a}}"], ["Situation familiale", "{{employe.situation_familiale}} — {{employe.enfants}} enfant(s) à charge"],
                    ["Adresse", "{{employe.adresse_complete}}"], ["Téléphone / email", "{{employe.telephone}} {{employe.email}}"],
                    ["Embauche / ancienneté", "{{employe.date_embauche}} / {{employe.date_anciennete}} ({{employe.anciennete}})"], ["Service / fonction", "{{employe.service}} / {{employe.fonction}}"],
                    ["Catégorie / échelon", "{{employe.categorie}} {{employe.echelon}}"], ["Contrat", "{{contrat.type}} {{contrat.numero}} du {{contrat.date_debut}} {{contrat.date_fin}}"],
                    ["CNSS", "{{employe.cnss}} depuis le {{employe.date_affiliation_cnss}}"], ["Paiement du salaire", "{{employe.mode_paiement}} {{employe.rib}}"],
                    ["Formation", "{{employe.niveau_etude}} {{employe.diplome}}"], ["Sortie", "{{employe.date_sortie}} {{employe.motif_sortie}}"],
                ]),
                signature,
            ],
            TypeDocumentRh.Contrat =>
            [
                entete, new("CONTRAT DE TRAVAIL {{contrat.type}} — N° {{contrat.numero}}", Titre: true), P("Entre les soussignés :", true),
                P("{{societe.raison_sociale}}, {{societe.forme_juridique}}, sise {{societe.adresse_complete}}, MF {{societe.matricule_fiscal}}, affiliée à la CNSS sous le n° {{societe.cnss_employeur}}, représentée par {{signataire}}, ci-après « l'employeur »,"),
                P("Et " + identite + " demeurant {{employe.adresse_complete}}, ci-après « le salarié »."),
                P("Article 1 — Engagement et fonctions", true), P("Le salarié est engagé en qualité de {{employe.fonction}}, catégorie {{contrat.categorie}}, échelon {{contrat.echelon}}, à compter du {{contrat.date_debut}}, au lieu de travail : {{contrat.lieu_travail}}."),
                P("Article 2 — Durée", true), P("Le présent contrat est conclu pour une durée {{contrat.duree}}. Période d'essai jusqu'au {{contrat.fin_essai}}."),
                P("Article 3 — Durée du travail", true), P("La durée hebdomadaire du travail est fixée à {{contrat.heures_hebdomadaires}} heures."),
                P("Article 4 — Rémunération", true), P("Salaire de base brut : {{contrat.salaire_base}} ({{contrat.salaire_lettres}}). Avantages : {{contrat.avantages}}."),
                P("Article 5 — Clauses particulières", true), P("{{contrat.clauses}}"),
                P("Article 6 — Rupture", true), P("Hors période d'essai, chaque partie respectera un préavis de {{contrat.preavis_jours}} jours, sauf faute grave ou force majeure."),
                P("Fait à {{ville_signature}}, le {{date}}, en deux exemplaires."), new("", Tableau: [["L'employeur", "Le salarié"], ["(cachet et signature)", "(« lu et approuvé », signature)"]]),
            ],
            TypeDocumentRh.Bulletin =>
            [
                entete, new("BULLETIN DE PAIE — {{bulletin.periode}}", Titre: true),
                P("{{employe.nom_complet}} · matricule {{employe.matricule}} · CIN {{employe.cin}} · CNSS {{employe.cnss}}\n{{employe.fonction}} · {{employe.service}} · catégorie {{employe.categorie}} échelon {{employe.echelon}} · {{bulletin.type_contrat}}\nJours travaillés : {{bulletin.jours_travailles}} · heures : {{bulletin.heures_travaillees}} · heures sup. : {{bulletin.heures_sup}}"),
                new("", Tableau: [["Code", "Rubrique", "Base", "Taux / nombre", "Gain", "Retenue"],
                    ["{{ligne.code}}", "{{ligne.libelle}}", "{{ligne.base}}", "{{ligne.taux}}{{ligne.quantite}}", "{{ligne.gain}}", "{{ligne.retenue}}"]]),
                new("", Tableau: [["Brut", "CNSS", "Imposable", "IRPP", "CSS", "Autres retenues", "Net à payer"],
                    ["{{bulletin.brut}}", "{{bulletin.cnss}}", "{{bulletin.net_imposable}}", "{{bulletin.irpp}}", "{{bulletin.css}}", "{{bulletin.autres_retenues}}", "{{bulletin.net}}"]]),
                P("Arrêté le présent bulletin à la somme nette de : {{bulletin.net_lettres}}.", true), P("Paiement : {{bulletin.mode_paiement}} {{bulletin.rib}}"),
            ],
            TypeDocumentRh.Sanction =>
            [
                entete, P("{{employe.civilite}} {{employe.nom_complet}}\n{{employe.adresse_complete}}", al: "right"),
                P("Objet : notification d'une sanction disciplinaire — {{sanction.type}} (réf. {{sanction.numero}})", true),
                P("{{employe.civilite}} {{employe.nom}},"),
                P("Lors de l'entretien du {{sanction.date_entretien}}, les faits suivants vous ont été reprochés : {{sanction.faits}} (faits du {{sanction.date_faits}})."),
                P("Vos explications ont été les suivantes : {{sanction.compte_rendu}}"),
                P("En conséquence, nous avons décidé de vous notifier par la présente : {{sanction.type}}. {{sanction.decision}}"),
                P("Veuillez agréer, {{employe.civilite}} {{employe.nom}}, l'expression de nos salutations distinguées."), signature,
            ],
            TypeDocumentRh.CertificatRetenue =>
            [
                entete, new("CERTIFICAT DE RETENUE D'IMPÔT SUR TRAITEMENTS ET SALAIRES — ANNÉE {{retenue.annee}}", Titre: true),
                P("Bénéficiaire : {{employe.nom_complet}}, CIN {{employe.cin}}, matricule {{employe.matricule}}, {{employe.adresse_complete}}"),
                new("", Tableau: [["Mois", "Brut", "Net imposable", "IRPP", "CSS", "Net payé"], ["{{mois.periode}}", "{{mois.brut}}", "{{mois.imposable}}", "{{mois.irpp}}", "{{mois.css}}", "{{mois.net}}"],
                    ["Total", "{{retenue.brut}}", "{{retenue.imposable}}", "{{retenue.irpp}}", "{{retenue.css}}", "{{retenue.net}}"]]),
                P("Total des retenues : {{retenue.total}}", true), signature,
            ],
            _ =>
            [
                entete, new("TITRE DU DOCUMENT", Titre: true),
                P("Rédigez votre document dans Word et insérez les champs entre doubles accolades, par exemple : {{employe.civilite}} {{employe.nom_complet}}, matricule {{employe.matricule}}, en poste depuis le {{employe.date_embauche}} en qualité de {{employe.fonction}}."),
                signature,
            ],
        };
        return ModeleWord.Creer(b);
    }

    /// <summary>Contrôle d'un fichier importé : format .docx et champs reconnus pour ce type (les autres sont signalés).</summary>
    public static List<string> Controler(byte[] contenu, TypeDocumentRh type)
    {
        if (contenu.Length == 0) throw new ErreurMetier("Le fichier est vide.");
        if (contenu.Length > TailleMax) throw new ErreurMetier("Fichier trop volumineux (5 Mo au plus) : réduisez les images du modèle.");
        List<string> champs;
        try { champs = ModeleWord.Champs(contenu); }
        catch (ErreurModeleWord ex) { throw new ErreurMetier(ex.Message); }
        catch (Exception) { throw new ErreurMetier("Document Word illisible : ouvrez-le dans Word et enregistrez-le au format .docx."); }
        var connus = ChampsDe(type).Select(c => ModeleWord.Cle(c.Nom)).ToHashSet();
        var tous = Catalogue.ToDictionary(c => ModeleWord.Cle(c.Nom), c => c);
        return champs.Where(c => !connus.Contains(c)).Select(c => tous.TryGetValue(c, out var x)
            ? $"Champ {{{{{x.Nom}}}}} non disponible pour ce type de document : il restera vide."
            : $"Champ {{{{{c}}}}} inconnu : il restera tel quel dans le document (vérifiez l'orthographe).").ToList();
    }
}
