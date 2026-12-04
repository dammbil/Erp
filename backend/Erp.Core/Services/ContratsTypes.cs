using Erp.Core.Domain;

namespace Erp.Core.Services;

public record ClauseType(string Code, string Titre, string Theme, bool Obligatoire, string Texte);
public record ModeleType(string Code, string Libelle, string Titre, string RoleFournisseur, string RoleClient, string Preambule, string[] Clauses);
public record CategorieType(string Code, string Libelle, NatureContrat Nature, string Modele, int DureeMois, int PreavisJours, bool Reconduction, PeriodiciteContrat Periodicite);

/// <summary>
/// Bibliothèque de départ du module Contrats, selon le pays de la société : clauses types, modèles et catégories.
/// Tunisie : Code des obligations et des contrats, loi organique n° 2004-63 (données personnelles), droits d'enregistrement.
/// Jordanie : Code civil jordanien (loi n° 43 de 1976), loi n° 24 de 2023 (données personnelles).
/// Les modèles sont des points de départ à faire valider par le conseil juridique de l'entreprise.
/// </summary>
public static class ContratsTypes
{
    public static string LoiParDefaut(string pays) => pays == "JO"
        ? "le droit jordanien, notamment le Code civil jordanien (loi n° 43 de 1976)"
        : "le droit tunisien, notamment le Code des obligations et des contrats";

    public static string JuridictionParDefaut(string pays) => pays == "JO"
        ? "les tribunaux d'Amman"
        : "les tribunaux de Tunis";

    const string Comparution = """
        ENTRE LES SOUSSIGNÉS :

        {{societe.raison_sociale}}, {{societe.forme_juridique}} au capital de {{societe.capital}}, immatriculée au registre national des entreprises sous le numéro {{societe.registre_commerce}}, matricule fiscal {{societe.matricule_fiscal}}, dont le siège est situé {{societe.adresse}}, représentée par {{signataire_societe}}, en sa qualité de {{qualite_signataire_societe}}, dûment habilité(e) aux fins des présentes,
        ci-après dénommée « {{role_societe}} »,
        D'UNE PART,

        ET :

        {{tiers.raison_sociale}}, {{tiers.forme_juridique}}, identifiant {{tiers.identifiant}}, registre de commerce {{tiers.registre_commerce}}, dont le siège est situé {{tiers.adresse}}, représentée par {{signataire_tiers}}, en sa qualité de {{qualite_signataire_tiers}}, dûment habilité(e) aux fins des présentes,
        ci-après dénommée « {{role_tiers}} »,
        D'AUTRE PART,

        ci-après désignées ensemble « les Parties » et individuellement « une Partie ».
        """;

    static string Preambule(string expose) => Comparution + "\n\nIL A ÉTÉ PRÉALABLEMENT EXPOSÉ CE QUI SUIT :\n\n" + expose
        + "\n\nCECI EXPOSÉ, IL A ÉTÉ CONVENU ET ARRÊTÉ CE QUI SUIT :";

    public static List<ClauseType> Clauses(string pays)
    {
        var jo = pays == "JO";
        return
        [
            new("OBJET", "Objet", "Objet", true,
                "Le présent contrat a pour objet {{contrat.objet}}, dans les conditions et selon les modalités définies ci-après."),
            new("DOCUMENTS", "Documents contractuels", "Objet", false,
                "Le contrat est constitué, par ordre de priorité décroissant : (i) le présent document et ses éventuels avenants ; (ii) ses annexes ; (iii) l'offre ou la commande de référence {{contrat.reference}}. En cas de contradiction, le document de rang supérieur prévaut. Les conditions générales de l'une ou l'autre des Parties ne s'appliquent pas."),
            new("DUREE", "Durée", "Durée", true,
                "Le présent contrat prend effet le {{contrat.date_debut}} pour {{contrat.duree}}, soit jusqu'au {{contrat.date_fin}}. {{contrat.reconduction}}"),
            new("PRIX", "Prix", "Prix", true,
                "En contrepartie de l'exécution du présent contrat, le Client verse la somme de {{contrat.montant_ht}} {{contrat.devise}} hors taxes ({{contrat.montant_lettres}}), majorée de la taxe au taux en vigueur à la date de facturation ({{contrat.taux_tva}}). Ce prix est facturé {{contrat.facturation}}. Il est ferme pour la période contractuelle en cours ; toute révision fait l'objet d'un avenant."),
            new("PAIEMENT", "Facturation et paiement", "Paiement", true,
                "Les factures sont payables dans un délai de {{contrat.delai_paiement}} jours à compter de leur date d'émission, par virement, chèque ou tout autre moyen accepté par écrit. Toute somme non payée à l'échéance peut, après mise en demeure restée sans effet pendant quinze (15) jours, entraîner la suspension de l'exécution du contrat par la Partie créancière, sans préjudice de ses autres droits."),
            new("OBLIG_PRESTATAIRE", "Obligations du Prestataire", "Obligations", false,
                "Le Prestataire s'engage à exécuter les prestations avec diligence, selon les règles de l'art et les usages de la profession, avec un personnel qualifié placé sous sa seule autorité. Il est tenu d'une obligation de moyens, sauf stipulation contraire expresse. Il informe sans délai le Client de toute difficulté susceptible d'affecter l'exécution des prestations."),
            new("OBLIG_CLIENT", "Obligations du Client", "Obligations", false,
                "Le Client s'engage à collaborer de bonne foi, à communiquer en temps utile les informations et documents nécessaires, à donner accès à ses locaux et systèmes lorsque l'exécution le requiert, et à régler le prix dans les conditions prévues au contrat."),
            new("SLA", "Niveaux de service", "Obligations", false,
                "Le Prestataire assure la maintenance aux jours et heures ouvrables. Les demandes d'intervention sont prises en compte dans un délai de quatre (4) heures ouvrables pour un incident bloquant et d'un (1) jour ouvrable pour un incident non bloquant. Un rapport d'intervention est remis au Client après chaque intervention. Les interventions consécutives à une mauvaise utilisation ou à une modification non autorisée sont facturées en sus."),
            new("LIVRAISON", "Livraison", "Exécution", false,
                "Les fournitures sont livrées à l'adresse indiquée par le Client, aux dates convenues. La livraison est constatée par un bon de livraison signé des deux Parties. Les réserves éventuelles sont formulées par écrit dans un délai de huit (8) jours à compter de la livraison ; à défaut, les fournitures sont réputées conformes."),
            new("PROPRIETE", "Transfert de propriété et des risques", "Exécution", false,
                "Le transfert des risques intervient à la livraison. Le Fournisseur conserve la propriété des fournitures jusqu'au paiement intégral du prix ; cette clause ne fait pas obstacle au transfert des risques."),
            new("GARANTIE", "Garantie", "Exécution", false,
                "Le Fournisseur garantit les fournitures contre tout vice caché et tout défaut de conformité dans les conditions de la loi, ainsi que contre tout défaut de fabrication pendant une durée de douze (12) mois à compter de la livraison. La garantie couvre le remplacement ou la réparation des éléments reconnus défectueux, à l'exclusion de l'usure normale et des dommages résultant d'une utilisation non conforme."),
            new("CONFIDENTIALITE", "Confidentialité", "Confidentialité", false,
                "Chaque Partie s'engage à garder strictement confidentielles les informations de toute nature communiquées par l'autre Partie à l'occasion du contrat, à ne les utiliser que pour son exécution et à ne les divulguer qu'aux membres de son personnel et à ses conseils qui ont besoin d'en connaître et sont tenus à la même obligation. Cette obligation demeure en vigueur pendant trois (3) ans après la fin du contrat, quelle qu'en soit la cause."),
            new("DONNEES", "Données à caractère personnel", "Confidentialité", false, jo
                ? "Les Parties s'engagent à traiter les données à caractère personnel auxquelles elles ont accès dans le cadre du contrat conformément à la loi n° 24 de 2023 relative à la protection des données personnelles et à ses textes d'application, à ne les traiter que pour les finalités du contrat et à en assurer la sécurité et la confidentialité."
                : "Les Parties s'engagent à traiter les données à caractère personnel auxquelles elles ont accès dans le cadre du contrat conformément à la loi organique n° 2004-63 du 27 juillet 2004 portant sur la protection des données à caractère personnel, à ne les traiter que pour les finalités du contrat et à en assurer la sécurité et la confidentialité."),
            new("RESPONSABILITE", "Responsabilité", "Responsabilité", false,
                "Chaque Partie est responsable des dommages directs causés à l'autre Partie par sa faute prouvée dans l'exécution du contrat. Sauf faute lourde ou dolosive, la responsabilité de chaque Partie est limitée, toutes causes confondues, au montant hors taxes perçu ou dû au titre du contrat au cours des douze (12) derniers mois. Aucune Partie n'est responsable des dommages indirects, notamment le manque à gagner ou la perte d'exploitation."),
            new("ASSURANCE", "Assurances", "Responsabilité", false,
                "Chaque Partie déclare être titulaire d'une police d'assurance responsabilité civile couvrant les conséquences pécuniaires des dommages qu'elle pourrait causer dans l'exécution du contrat, et s'engage à la maintenir pendant toute sa durée."),
            new("FORCE_MAJEURE", "Force majeure", "Responsabilité", true, jo
                ? "Aucune Partie n'est responsable d'un manquement à ses obligations résultant d'un cas de force majeure au sens du Code civil jordanien. La Partie empêchée en informe l'autre par écrit dans les meilleurs délais. Les obligations affectées sont suspendues pendant la durée de l'empêchement ; si celui-ci excède soixante (60) jours, chaque Partie peut résilier le contrat par lettre recommandée, sans indemnité."
                : "Aucune Partie n'est responsable d'un manquement à ses obligations résultant d'un cas de force majeure ou d'un cas fortuit au sens de l'article 283 du Code des obligations et des contrats. La Partie empêchée en informe l'autre par écrit dans les meilleurs délais. Les obligations affectées sont suspendues pendant la durée de l'empêchement ; si celui-ci excède soixante (60) jours, chaque Partie peut résilier le contrat par lettre recommandée, sans indemnité."),
            new("RESILIATION", "Résiliation", "Fin du contrat", true,
                "En cas de manquement grave de l'une des Parties à ses obligations, non réparé dans un délai de trente (30) jours suivant la réception d'une mise en demeure adressée par lettre recommandée avec accusé de réception, l'autre Partie peut résilier le contrat de plein droit, sans préjudice des dommages et intérêts auxquels elle pourrait prétendre. Chaque Partie peut en outre mettre fin au contrat à son échéance en respectant un préavis de {{contrat.preavis_jours}} jours. Les prestations exécutées jusqu'à la date de fin restent dues."),
            new("FIN_EFFETS", "Effets de la fin du contrat", "Fin du contrat", false,
                "À la fin du contrat, pour quelque cause que ce soit, chaque Partie restitue à l'autre les documents, matériels et informations qui lui appartiennent. Les clauses relatives à la confidentialité, à la responsabilité et au règlement des litiges survivent à la fin du contrat."),
            new("CESSION", "Incessibilité", "Dispositions générales", false,
                "Le contrat est conclu en considération de la personne des Parties. Aucune Partie ne peut le céder ni le transférer, en tout ou en partie, sans l'accord préalable et écrit de l'autre Partie. Le recours à la sous-traitance est soumis au même accord."),
            new("NON_SOLLICITATION", "Non-sollicitation", "Dispositions générales", false,
                "Pendant la durée du contrat et douze (12) mois après sa fin, chaque Partie s'interdit de solliciter ou d'engager, directement ou indirectement, tout membre du personnel de l'autre Partie ayant participé à l'exécution du contrat, sauf accord écrit préalable."),
            new("INTEGRALITE", "Intégralité et modification", "Dispositions générales", false,
                "Le contrat exprime l'intégralité de l'accord des Parties sur son objet et annule tout accord antérieur. Il ne peut être modifié que par un avenant écrit et signé par les représentants habilités des deux Parties. La tolérance par une Partie d'un manquement de l'autre ne vaut pas renonciation à s'en prévaloir."),
            new("LOI", "Loi applicable et règlement des litiges", "Litiges", true,
                "Le présent contrat est régi par {{loi_applicable}}. Les Parties s'efforcent de régler à l'amiable tout différend relatif à sa formation, son interprétation ou son exécution. À défaut d'accord dans un délai de trente (30) jours à compter de la notification du différend, celui-ci est soumis à la compétence exclusive {{juridiction}}."),
            new("ENREGISTREMENT", "Frais, enregistrement et timbre", "Dispositions générales", false, jo
                ? "Les droits de timbre et frais éventuellement exigibles au titre du présent contrat sont supportés à parts égales par les Parties, sauf disposition légale contraire."
                : "Les droits d'enregistrement et de timbre éventuellement exigibles au titre du présent contrat sont supportés à parts égales par les Parties, sauf disposition légale contraire. La Partie la plus diligente procède à l'enregistrement auprès de la recette des finances compétente."),
            new("DOMICILE", "Élection de domicile et notifications", "Dispositions générales", true,
                "Pour l'exécution du contrat, les Parties élisent domicile en leurs sièges respectifs indiqués en tête des présentes. Toute notification est faite par écrit, remise en main propre contre décharge ou adressée par lettre recommandée avec accusé de réception ; elle peut être doublée d'un courriel. Tout changement de domicile est notifié à l'autre Partie."),
            new("NDA_DEFINITION", "Informations confidentielles", "Confidentialité", true,
                "Sont confidentielles toutes les informations, de quelque nature et sur quelque support que ce soit (techniques, commerciales, financières, juridiques, savoir-faire, données, fichiers), communiquées par une Partie (la « Partie émettrice ») à l'autre (la « Partie réceptrice ») à l'occasion de {{contrat.objet}}, qu'elles soient ou non désignées comme telles. Ne sont pas confidentielles les informations tombées dans le domaine public sans faute de la Partie réceptrice, déjà connues d'elle de manière licite ou reçues licitement d'un tiers non tenu au secret."),
            new("NDA_OBLIGATIONS", "Engagements de confidentialité", "Confidentialité", true,
                "La Partie réceptrice s'engage à ne pas divulguer les informations confidentielles, à ne les utiliser qu'aux fins mentionnées à l'article Objet, à n'en donner accès qu'aux personnes qui ont besoin d'en connaître et qui sont tenues à une obligation équivalente, et à les protéger avec le même soin que ses propres informations de même nature, et au minimum avec un soin raisonnable. Elle ne peut en faire aucune copie sauf nécessité, ni les communiquer à un tiers sans l'accord écrit de la Partie émettrice, sauf injonction d'une autorité judiciaire ou administrative, auquel cas elle en informe préalablement la Partie émettrice."),
            new("NDA_DUREE", "Durée des engagements", "Durée", true,
                "Le présent accord prend effet le {{contrat.date_debut}} pour {{contrat.duree}}. Les obligations de confidentialité demeurent en vigueur pendant cinq (5) ans à compter de la fin de l'accord, quelle qu'en soit la cause."),
            new("NDA_RESTITUTION", "Restitution des informations", "Fin du contrat", false,
                "À la demande de la Partie émettrice, et en tout état de cause à la fin de l'accord, la Partie réceptrice restitue ou détruit les informations confidentielles et leurs copies et en atteste par écrit. Aucune licence ni aucun droit de propriété intellectuelle n'est conféré par le présent accord."),
            new("AVENANT_MODIF", "Modifications", "Avenant", true,
                "Par le présent avenant, les Parties conviennent de modifier le contrat n° {{contrat_parent.numero}} signé le {{contrat_parent.date_signature}} comme suit :\n\n(décrire ici les modifications : prix, durée, périmètre, conditions…)"),
            new("AVENANT_EFFET", "Prise d'effet et autres dispositions", "Avenant", true,
                "Le présent avenant n° {{avenant.numero}} prend effet le {{contrat.date_debut}}. Toutes les autres clauses et conditions du contrat initial et de ses éventuels avenants antérieurs, non modifiées par le présent avenant, demeurent inchangées et continuent de produire leurs effets."),
        ];
    }

    public static List<ModeleType> Modeles() =>
    [
        new("PRESTATION", "Contrat de prestation de services", "Contrat de prestation de services", "le Prestataire", "le Client",
            Preambule("Le Prestataire exerce une activité dans le domaine objet du présent contrat et dispose des compétences et des moyens nécessaires. Le Client souhaite lui confier les prestations décrites ci-après, après avoir pris connaissance de son offre."),
            ["OBJET", "DOCUMENTS", "DUREE", "PRIX", "PAIEMENT", "OBLIG_PRESTATAIRE", "OBLIG_CLIENT", "CONFIDENTIALITE", "DONNEES", "RESPONSABILITE",
             "ASSURANCE", "FORCE_MAJEURE", "RESILIATION", "FIN_EFFETS", "CESSION", "NON_SOLLICITATION", "INTEGRALITE", "LOI", "ENREGISTREMENT", "DOMICILE"]),
        new("MAINTENANCE", "Contrat de maintenance", "Contrat de maintenance", "le Prestataire", "le Client",
            Preambule("Le Client exploite des équipements et/ou des logiciels dont il souhaite confier la maintenance préventive et corrective au Prestataire, qui dispose des compétences et des moyens nécessaires."),
            ["OBJET", "DOCUMENTS", "DUREE", "PRIX", "PAIEMENT", "OBLIG_PRESTATAIRE", "OBLIG_CLIENT", "SLA", "CONFIDENTIALITE", "RESPONSABILITE",
             "FORCE_MAJEURE", "RESILIATION", "FIN_EFFETS", "CESSION", "INTEGRALITE", "LOI", "ENREGISTREMENT", "DOMICILE"]),
        new("FOURNITURE", "Contrat de fourniture", "Contrat de fourniture", "le Fournisseur", "le Client",
            Preambule("Le Fournisseur commercialise les produits objet du présent contrat. Le Client souhaite s'approvisionner auprès de lui selon les conditions convenues ci-après."),
            ["OBJET", "DOCUMENTS", "DUREE", "PRIX", "PAIEMENT", "LIVRAISON", "PROPRIETE", "GARANTIE", "RESPONSABILITE", "FORCE_MAJEURE",
             "RESILIATION", "CESSION", "INTEGRALITE", "LOI", "ENREGISTREMENT", "DOMICILE"]),
        new("ABONNEMENT", "Contrat d'abonnement", "Contrat d'abonnement", "le Prestataire", "le Client",
            Preambule("Le Prestataire propose un service par abonnement. Le Client souhaite y souscrire aux conditions définies ci-après."),
            ["OBJET", "DUREE", "PRIX", "PAIEMENT", "OBLIG_PRESTATAIRE", "OBLIG_CLIENT", "DONNEES", "RESPONSABILITE", "FORCE_MAJEURE",
             "RESILIATION", "INTEGRALITE", "LOI", "DOMICILE"]),
        new("CONFIDENTIALITE", "Accord de confidentialité", "Accord de confidentialité", "la Société", "le Partenaire",
            Preambule("Les Parties envisagent d'échanger des informations confidentielles dans le cadre de discussions relatives à {{contrat.objet}} et souhaitent en définir les conditions de protection."),
            ["OBJET", "NDA_DEFINITION", "NDA_OBLIGATIONS", "NDA_DUREE", "NDA_RESTITUTION", "DONNEES", "INTEGRALITE", "LOI", "DOMICILE"]),
        new("AVENANT", "Avenant", "Avenant", "le Prestataire", "le Client",
            Comparution + "\n\nIL A ÉTÉ CONVENU ET ARRÊTÉ CE QUI SUIT :",
            ["AVENANT_MODIF", "AVENANT_EFFET"]),
    ];

    public static List<CategorieType> Categories() =>
    [
        new("PRESTATION", "Prestation de services", NatureContrat.Client, "PRESTATION", 12, 30, true, PeriodiciteContrat.Mensuelle),
        new("MAINTENANCE", "Maintenance", NatureContrat.Client, "MAINTENANCE", 12, 60, true, PeriodiciteContrat.Annuelle),
        new("FOURNITURE", "Fourniture / vente", NatureContrat.Client, "FOURNITURE", 12, 30, false, PeriodiciteContrat.Aucune),
        new("ABONNEMENT", "Abonnement", NatureContrat.Client, "ABONNEMENT", 12, 30, true, PeriodiciteContrat.Mensuelle),
        new("ACHAT", "Achat de prestations / sous-traitance", NatureContrat.Fournisseur, "PRESTATION", 12, 30, true, PeriodiciteContrat.Aucune),
        new("APPRO", "Approvisionnement fournisseur", NatureContrat.Fournisseur, "FOURNITURE", 12, 30, false, PeriodiciteContrat.Aucune),
        new("NDA", "Confidentialité (NDA)", NatureContrat.Partenaire, "CONFIDENTIALITE", 24, 0, false, PeriodiciteContrat.Aucune),
    ];
}
