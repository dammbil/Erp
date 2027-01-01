// Tests de la logique métier (sans dépendance externe) : dotnet run --project backend/Erp.Core.Checks
using Erp.Core.Domain;
using Erp.Core.Services;

int echecs = 0;
void Eq<T>(T attendu, T obtenu, string nom)
{
    if (!EqualityComparer<T>.Default.Equals(attendu, obtenu))
    {
        echecs++;
        Console.WriteLine($"ÉCHEC {nom} : attendu «{attendu}», obtenu «{obtenu}»");
    }
    else Console.WriteLine($"ok   {nom}");
}

// Montant en lettres
Eq("Mille deux cent trente-quatre dinars et cinq cents millimes", MontantEnLettres.Convertir(1234.5m), "lettres 1234,500");
Eq("Quatre-vingts dinars", MontantEnLettres.Convertir(80m), "lettres 80");
Eq("Quatre-vingt mille dinars", MontantEnLettres.Convertir(80000m), "lettres 80000");
Eq("Deux cent mille soixante et onze dinars", MontantEnLettres.Convertir(200071m), "lettres 200071");
Eq("Un dinar et un millime", MontantEnLettres.Convertir(1.001m), "lettres 1,001");
Eq("Vingt et un dinars", MontantEnLettres.Convertir(21m), "lettres 21");
Eq("Quatre-vingt-dix-neuf dinars", MontantEnLettres.Convertir(99m), "lettres 99");
Eq("Un million deux cents dinars", MontantEnLettres.Convertir(1_000_200m), "lettres 1000200");

// Matricule fiscal / RIB / IBAN
Eq(true, Validateurs.MatriculeFiscalValide("1234567A/A/M/000"), "MF complet");
Eq(true, Validateurs.MatriculeFiscalValide("1234567a am 000"), "MF sans séparateurs");
Eq(false, Validateurs.MatriculeFiscalValide("12345A/A/M/000"), "MF invalide (5 chiffres)");
Eq("1234567A/A/M/000", Validateurs.NormaliserMatriculeFiscal("1234567AAM000"), "MF normalisé");
Eq("1234567AAM000", Validateurs.MatriculeCompact("1234567A/A/M/000"), "MF compact");
Eq("1850617R/A/M/000", Validateurs.NormaliserMatriculeFiscal("1850617R/MA/000"), "MF : code TVA et catégorie inversés rétablis");
Eq("1850617R/A/M/000", Validateurs.NormaliserMatriculeFiscal("1850617/R/A/M/000"), "MF : barre entre identifiant et clé");
Eq("1850617R/A/M/000", Validateurs.NormaliserMatriculeFiscal("1850617 r a m"), "MF : établissement absent = 000");
Eq("0817570V/A/M/000", Validateurs.NormaliserMatriculeFiscal("817570/V/A/M/000"), "MF : identifiant à 6 chiffres complété");
Eq("1850617R/N/N/000", Validateurs.NormaliserMatriculeFiscal("1850617R.N.N.000"), "MF : non assujetti, points");
Eq("1850617R", Validateurs.NormaliserMatriculeFiscal("1850617R"), "MF : identifiant + clé seuls");
Eq(false, Validateurs.MatriculeFiscalValide("1850617R/X/M/000"), "MF : code TVA inconnu refusé");
Eq(true, Validateurs.ErreurMatriculeFiscal("1850617R/X/M/000")!.Contains("code TVA"), "MF : message explicite");
Eq("1850617RAM000", TeifBuilder.MatriculeTeif("1850617R/M/A/000"), "TEIF : ordre rétabli");
var rib18 = "080010000123456789";
var rib = rib18 + Validateurs.CleRib(rib18).ToString("00");
Eq(null, Validateurs.ErreurRib(rib, true), "RIB clé correcte");
Eq(true, Validateurs.ErreurRib("08001000012345678900", true) != null || Validateurs.CleRib(rib18) == 0, "RIB clé fausse détectée");
Eq(true, Validateurs.IbanValide(Validateurs.IbanDepuisRib(rib)), "IBAN depuis RIB");

// Calcul d'une facture : 2 taux, remise ligne, remise globale, timbre, retenue
var p = new Parametres { TimbreActif = true, TimbreMontant = 1.000m };
var retenue = new TauxRetenue { Taux = 1.5m, Seuil = 1000m, Base = BaseRetenue.TTC };
var tier = new Tier { RaisonSociale = "Client", SoumisTimbre = true };
var doc = new Document
{
    Type = TypeDocument.Facture, Tier = tier, AppliquerTimbre = true, RemiseGlobalePct = 10, TauxRetenue = retenue,
    Lignes =
    {
        new LigneDocument { Designation = "A", Quantite = 10, PrixUnitaireHt = 100m, RemisePct = 5, TauxTvaValeur = 19 },
        new LigneDocument { Designation = "B", Quantite = 3, PrixUnitaireHt = 33.333m, TauxTvaValeur = 7 },
    }
};
CalculDocument.Recalculer(doc, p);
Eq(1099.999m, doc.TotalBrutHt, "brut");
Eq(50.000m, doc.TotalRemiseLignes, "remise lignes");
// HT 19% = 950 * 0,9 = 855 ; HT 7% = 99,999 * 0,9 = 89,999
Eq(944.999m, doc.TotalHt, "net HT");
Eq(162.450m + 6.300m, doc.TotalTva, "TVA");
Eq(944.999m + 168.750m + 1m, doc.TotalTtc, "TTC avec timbre");
Eq(Montant.A3(doc.TotalTtc * 1.5m / 100), doc.RetenuePrevue, "retenue 1,5 % au-dessus du seuil");

// Exonération : client en suspension de TVA et non soumis au timbre
var exo = new Tier { RaisonSociale = "Export", SoumisTimbre = false, RegimeFiscal = new RegimeFiscal { ExonereTva = true } };
var d2 = new Document { Tier = exo, ExonereTva = true, AppliquerTimbre = true,
    Lignes = { new LigneDocument { Quantite = 1, PrixUnitaireHt = 500, TauxTvaValeur = 19 } } };
CalculDocument.Recalculer(d2, p);
Eq(0m, d2.TotalTva, "exonéré TVA");
Eq(500m, d2.TotalTtc, "exonéré timbre");

// Échéancier de traites
var ech = CalculDocument.Echeancier(100m, 3, new DateOnly(2026, 1, 31), 30);
Eq(100m, ech.Sum(e => e.Montant), "échéancier total");
Eq(33.334m, ech[2].Montant, "échéancier reliquat");

// Séquence
var seq = new Sequence { Prefixe = "FA", Format = "{P}{AA}{MM}-{N:4}", AnneeCourante = 2025, ProchainNumero = 57 };
Eq("FA2611-0001", seq.Reserver(new DateOnly(2026, 11, 24)), "séquence RAZ annuelle");
Eq("FA2611-0002", seq.Reserver(new DateOnly(2026, 11, 24)), "séquence suivante");
var seqArt = new Sequence { Prefixe = "", Format = "{FAM}-{N:4}", RazAnnuelle = false, CompteurParGroupe = true, ProchainNumero = 12 };
var jetonsArt = new Dictionary<string, string> { ["FAM"] = "INF", ["FAMR"] = "IT" };
Eq("INF-0012", seqArt.Apercu(new DateOnly(2026, 11, 24), jetonsArt), "code article : aperçu avec jeton famille");
Eq("INF-0012", seqArt.Reserver(new DateOnly(2026, 11, 24), jetonsArt), "code article : réservation");
Eq("FAM", seqArt.JetonGroupe(), "code article : jeton de regroupement");
Eq("-0013", seqArt.Apercu(new DateOnly(2026, 11, 24)), "jeton absent = vide");
Eq("FAMR", new Sequence { Format = "{FAMR}{N:3}" }.JetonGroupe(), "jeton famille racine prioritaire");

// Tarification : prix client + règle de remise cumulable
var tva19 = new TauxTva { Id = 1, Taux = 19 };
var art = new Article { Id = 5, PrixVenteHt = 200, TauxTvaId = 1, TauxTva = tva19, FamilleId = 2 };
var cli = new Tier { Id = 9, RemisePct = 10 };
var pt = new[] { new PrixTier { TierId = 9, ArticleId = 5, PrixHt = 180 } };
var regles = new[] { new RegleRemise { Libelle = "Qté", Cible = CibleRemise.Famille, FamilleId = 2, QuantiteMin = 10, Taux = 5, Cumulable = true } };
var tarif = Tarification.Determiner(art, cli, pt, regles, p, new DateOnly(2026, 11, 24), 12);
Eq(180m, tarif.PrixHt, "prix client");
Eq(14.5m, tarif.RemisePct, "remise cumulée 10 % puis 5 %");

// TEIF (structure du module Dolibarr OxyPro, validée contre le XSD TTN 1.8.8 embarqué)
Eq("0817570VAM000", TeifBuilder.MatriculeTeif("817570/V/A/M/000"), "MF TEIF : 6 chiffres complétés");
Eq("1234567AAM000", TeifBuilder.MatriculeTeif("1234567 a a m"), "MF TEIF : établissement absent = 000");
Eq("", TeifBuilder.MatriculeTeif("1234567I/A/M/000"), "MF TEIF : lettre clé interdite");
Eq("I-02", TeifBuilder.IdentifiantClient(new Tier { TypeIdentifiant = TypeIdentifiant.Cin, Identifiant = "01234567" })?.Type, "identifiant CIN");
Eq("I-04", TeifBuilder.IdentifiantClient(new Tier { TypeIdentifiant = TypeIdentifiant.Autre, Identifiant = "I-04:FR123" })?.Type, "identifiant étranger");
Eq("MILLE DEUX CENT TRENTE-QUATRE DINARS ET CINQ CENTS MILLIMES", TeifBuilder.MontantLettresTeif(1234.5m), "lettres TEIF");
var soc = new Societe { RaisonSociale = "EHR TECH", MatriculeFiscal = "1234567A/A/M/000", Rib = rib, Ville = "Tunis", Adresse = "Rue 1", Telephone = "71000000", Email = "a@b.tn" };
tier.MatriculeFiscal = "7654321B/A/M/000";
tier.Code = "C00001";
doc.Numero = "FA2026-00001";
doc.Statut = StatutDocument.Valide;
doc.ClientNom = "Client";
doc.ModePaiement = new ModePaiement { Code = "VIR", Libelle = "Virement" };
var res = TeifBuilder.Generer(doc, soc);
Eq("", string.Join(" | ", res.Erreurs), "TEIF conforme au XSD 1.8.8 (remise globale répartie)");
var xml = res.Xml ?? "";
Eq(true, xml.Contains("<TEIF version=\"1.8.8\" controlingAgency=\"TTN\">"), "TEIF racine");
Eq(true, xml.Contains("1234567AAM000"), "TEIF émetteur");
Eq(true, xml.Contains("I-1601") && xml.Contains("I-1602"), "TEIF timbre et TVA");
var av = new Document { Type = TypeDocument.Avoir, Numero = "AV2026-00001", Statut = StatutDocument.Valide, Tier = tier, ClientNom = "Client",
    DocumentOrigine = doc, Lignes = { new LigneDocument { Designation = "Retour", Quantite = 1, PrixUnitaireHt = 100, TauxTvaValeur = 19 } } };
CalculDocument.Recalculer(av, p);
var resAv = TeifBuilder.Generer(av, soc);
Eq("", string.Join(" | ", resAv.Erreurs), "TEIF avoir conforme (I-12, référence I-89)");

// ================= Stock =================
Eq(10.000m, StockCalculs.NouveauCmup(0, 0, 5, 10), "CMUP première entrée");
Eq(12.000m, StockCalculs.NouveauCmup(10, 10, 10, 14), "CMUP moyenne pondérée");
Eq(8.000m, StockCalculs.NouveauCmup(-3, 5, 4, 8), "CMUP depuis stock négatif");
var j = new DateOnly(2026, 11, 24);
var lots = new[]
{
    new LotDisponible(1, null, 5, new DateOnly(2027, 3, 1), new DateOnly(2026, 1, 1)),
    new LotDisponible(2, null, 5, new DateOnly(2026, 12, 15), new DateOnly(2026, 6, 1)),
    new LotDisponible(3, null, 9, new DateOnly(2026, 11, 1), new DateOnly(2025, 1, 1)), // expiré
};
var fefo = StockCalculs.Allouer(lots, 7, true, j);
Eq("2:5,1:2", string.Join(",", fefo.Select(a => $"{a.LotId}:{a.Quantite}")), "FEFO hors lots expirés");
var fifo = StockCalculs.Allouer(lots, 7, false, j);
Eq("1:5,2:2", string.Join(",", fifo.Select(a => $"{a.LotId}:{a.Quantite}")), "FIFO");
var manque = StockCalculs.Allouer(lots, 12, true, j);
Eq(2m, manque.Single(a => a.LotId == null).Quantite, "manquant détecté");
var mg = StockCalculs.Marge(125, 100);
Eq(25m, mg.TauxMarge, "taux de marge");
Eq(20m, mg.TauxMarque, "taux de marque");
Eq(125.000m, StockCalculs.PrixDepuisMarque(100, 20), "prix depuis marque");
var artM = new Article { ModePrix = ModePrixVente.MargeSurCout, TauxMarge = 30, CoutMoyen = 50, PrixVenteHt = 1 };
Eq(65.000m, StockCalculs.PrixVente(artM), "prix coût + marge");
var artL = new Article { ModePrix = ModePrixVente.ParLot, Valorisation = ModeValorisation.PrixLot, TauxMarge = 10, CoutMoyen = 50 };
Eq(44.000m, StockCalculs.PrixVente(artL, new Lot { CoutUnitaire = 40 }), "prix par lot (coût lot + marge)");
Eq(99m, StockCalculs.PrixVente(artL, new Lot { CoutUnitaire = 40, PrixVenteHt = 99 }), "prix fixé sur le lot");
Eq(40m, StockCalculs.CoutReference(artL, new Lot { CoutUnitaire = 40 }), "coût du lot");
var r1 = StockCalculs.Reappro(stock: 4, enCommande: 2, min: 10, max: 50, qteMinCommande: 0, multiple: 12);
Eq(48m, r1.AQuantiteCommander, "réappro jusqu'au max, multiple de 12");
Eq(0m, StockCalculs.Reappro(20, 0, 10, 50).AQuantiteCommander, "au-dessus du min : pas de commande");
Eq(30m, StockCalculs.Reappro(5, 0, 10, 20, qteMinCommande: 30).AQuantiteCommander, "quantité minimale fournisseur");
var comb = StockCalculs.Combinaisons(new (int, IReadOnlyList<int>)[] { (1, new[] { 10, 11, 12 }), (2, new[] { 20, 21 }) });
Eq(6, comb.Count, "variantes : 3 tailles × 2 couleurs");
Eq(3, StockCalculs.DecouperSeries("SN1, SN2\nSN3;sn1").Count(), "découpage des n° de série");

// ================= Factures fournisseurs / retenue =================
var fa = new FactureAchat { MontantTimbre = 1, Lignes = {
    new LigneFactureAchat { Quantite = 10, PrixUnitaireHt = 100, TauxTvaValeur = 19 },
    new LigneFactureAchat { Quantite = 2, PrixUnitaireHt = 50, RemisePct = 10, TauxTvaValeur = 7 } } };
CalculAchat.Recalculer(fa);
Eq(1090.000m, fa.TotalHt, "achat HT");
Eq(196.300m, fa.TotalTva, "achat TVA");
Eq(1287.300m, fa.TotalTtc, "achat TTC + timbre");
var rs15 = new TauxRetenue { Taux = 1.5m, Seuil = 1000, Base = BaseRetenue.TTC };
Eq(19.310m, CalculAchat.Retenue(rs15, fa, fa.TotalTtc).Retenue, "retenue 1,5 % sur TTC payé");
Eq(9.655m, CalculAchat.Retenue(rs15, fa, fa.TotalTtc / 2).Retenue, "retenue sur paiement partiel");
var rtva = new TauxRetenue { Taux = 25, Seuil = 1000, Base = BaseRetenue.TVA };
Eq(49.075m, CalculAchat.Retenue(rtva, fa, fa.TotalTtc).Retenue, "retenue 25 % de la TVA");
var petite = new FactureAchat { Lignes = { new LigneFactureAchat { Quantite = 1, PrixUnitaireHt = 500, TauxTvaValeur = 19 } } };
CalculAchat.Recalculer(petite);
Eq(0m, CalculAchat.Retenue(rs15, petite, petite.TotalTtc).Retenue, "pas de retenue sous le seuil");
Eq(Montant.A3(petite.TotalTtc * 1.5m / 100), CalculAchat.Retenue(rs15, petite, petite.TotalTtc, 2014.6m).Retenue, "retenue : seuil atteint par le total du paiement");
Eq(9.003m, CalculDocument.CalculerRetenue(rs15, 504.37m, 95.83m, 600.2m, 2014.6m), "retenue client : 1,5 % d'une facture de 600,200 réglée avec d'autres (total ≥ 1 000)");
Eq(0m, CalculDocument.CalculerRetenue(rs15, 504.37m, 95.83m, 600.2m, 600.2m), "retenue client : facture seule sous le seuil");
Eq(84m, CalculDocument.CalculerRetenuePart(rs15, 13193.277m, 2506.723m, 15700m, 5600m), "retenue client : encaissement partiel de 5 600 sur une facture de 15 700 → 1,5 % de 5 600");
var rs1 = new TauxRetenue { Taux = 1m, Base = BaseRetenue.TTC, Seuil = 1000m };
Eq(97.376m, CalculDocument.CalculerRetenueSolde(rs1, 33136.712m, 2957.235m, 36094.947m, 9834.947m), "retenue client : solde de 9 834,947 après deux encaissements → encaissé 9 737,571 + 1 % = reste");
var pTimbre = new Parametres { PosTimbreActif = true, PosTimbreMontant = 0.1m, PosTimbreSeuil = 5m };
Eq(0.1m, PosCalculs.Timbre(pTimbre, 12.5m, false), "POS : timbre de 100 millimes au-dessus du seuil");
Eq(0m, PosCalculs.Timbre(pTimbre, 4.9m, false), "POS : pas de timbre sous le seuil du ticket");
Eq(0m, PosCalculs.Timbre(pTimbre, 12.5m, true), "POS : client exonéré de timbre");
Eq(11.000m, CalculAchat.AjusterCmup(10, 50, 50, 1), "écart de prix sur stock intact");
Eq(10.200m, CalculAchat.AjusterCmup(10, 50, 10, 1), "écart réparti sur le stock");
Eq(10.000m, CalculAchat.AjusterCmup(10, 0, 10, 1), "stock consommé : pas d'ajustement");

// ================= TEJ =================
var ops = Operations.Ventiler(fa, fa.TotalTtc, 19.310m);
Eq(2, ops.Count, "ventilation : une opération par taux de TVA");
Eq(fa.TotalTtc, ops.Sum(o => o.Ttc), "Σ TTC = brut payé (timbre inclus)");
Eq(19.310m, ops.Sum(o => o.Retenue), "Σ retenue = retenue opérée");
Eq(fa.TotalTva, ops.Sum(o => o.Tva), "Σ TVA");
Eq("1234500", TejBuilder.Millimes(1234.5m), "montant en millimes");
Eq("1234567A", TejBuilder.IdentifiantTej("1234567A/A/M/000"), "identifiant TEJ");
var cert = new CertificatRetenue { Numero = "CR2026-00001", BeneficiaireNom = "Fournisseur", BeneficiaireIdentifiant = "7654321B/A/M/000", MontantRetenue = 19.310m,
    Lignes = ops.Select(o => new LigneCertificat { Nature = "RS 1,5 %", CodeTej = "RS1_000001", Taux = 1.5m, TauxTva = o.TauxTva, MontantHt = o.Ht, MontantTva = o.Tva,
        MontantTtc = o.Ttc, MontantBrut = o.Ttc, MontantRetenue = o.Retenue }).ToList() };
var socT = new Societe { MatriculeFiscal = "1234567A/A/M/000" };
var lotTej = new[] { new TejBuilder.CertificatTej(cert, TypeIdentifiant.MatriculeFiscal, true, new DateOnly(2026, 11, 20)) };
Eq(0, TejBuilder.Controler(socT, lotTej).Count, "contrôles TEJ");
var tej = TejBuilder.Generer(socT, new Parametres(), 2026, 11, 0, lotTej).ToString();
Eq(true, tej.Contains("<Ref_certif_chez_declarant>CR2026-00001</Ref_certif_chez_declarant>"), "TEJ référence certificat");
Eq(true, tej.Contains("IdTypeOperation=\"RS1_000001\""), "TEJ code opération");
var netOk = ops.All(o => tej.Contains($"<MontantNetServi>{TejBuilder.Millimes(o.Ttc - o.Retenue)}</MontantNetServi>"));
Eq(true, netOk, "TEJ net servi = TTC − RS");

// ================= Signature XAdES (certificat de test auto-signé) =================
{
    using var rsaKey = System.Security.Cryptography.RSA.Create(2048);
    var req = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=Test Cachet ERP, O=EHR TECH, C=TN", rsaKey,
        System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
    using var certTest = req.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(1));
    var xmlSigne = Erp.Signature.XadesSigner.Signer(xml, certTest, new Erp.Signature.PolitiqueSignature());
    var v = Erp.Signature.XadesSigner.Verifier(xmlSigne);
    Eq("", string.Join(" | ", v.Erreurs), "XAdES : signature valide");
    Eq(true, xmlSigne.Contains("Id=\"SigFrs\"") && xmlSigne.Contains("r-id-frs") && xmlSigne.Contains("xades-SigFrs") && xmlSigne.Contains("IssuerSerialV2"), "XAdES : structure TTN");
    Eq("", string.Join(" | ", TeifBuilder.ValiderSchema(xmlSigne, signe: true)), "XAdES : TEIF signé conforme au XSD withSig");
    var altere = xmlSigne.Replace("FA2026-00001", "FA2026-99999");
    Eq(false, Erp.Signature.XadesSigner.Verifier(altere).Ok, "XAdES : document altéré détecté");
    // RefTtnVal ajouté par TTN : hors périmètre de la signature
    var avecTtn = xmlSigne.Replace("<ds:Signature Id=\"SigFrs\"", "<RefTtnVal><ReferenceTTN refID=\"I-88\">X</ReferenceTTN></RefTtnVal><ds:Signature Id=\"SigFrs\"");
    Eq(true, avecTtn.Contains("<RefTtnVal>"), "XAdES : bloc RefTtnVal inséré (test)");
    Eq(true, Erp.Signature.XadesSigner.Verifier(avecTtn).Ok, "XAdES : bloc RefTtnVal de TTN exclu de l'empreinte");
    var dossier = Environment.GetEnvironmentVariable("ERP_EXPORT_SIGNATURE");
    if (!string.IsNullOrEmpty(dossier))
    {
        File.WriteAllText(Path.Combine(dossier, "signe.xml"), xmlSigne);
        File.WriteAllText(Path.Combine(dossier, "cert.pem"), certTest.ExportCertificatePem());
    }
}

// ---------- Location
{
    var d = (int j, int m) => new DateOnly(2026, m, j);
    var mv = new List<MouvementLocation> { new(d(10, 1), 2, false), new(d(20, 1), 1, true), new(d(5, 2), 1, true) };
    var jan = LocationCalculs.Calculer(mv, new PeriodeLocation(d(1, 1), d(31, 1)), UniteLocation.Jour);
    Eq(2 * 11m + 1 * 11m, jan.Unites, "location : quantité-jours janvier (jour de retour facturé)");
    var janSansRetour = LocationCalculs.Calculer(mv, new PeriodeLocation(d(1, 1), d(31, 1)), UniteLocation.Jour, jourRetourFacture: false);
    Eq(2 * 10m + 1 * 12m, janSansRetour.Unites, "location : jour de retour non facturé");
    var fev = LocationCalculs.Calculer(mv, new PeriodeLocation(d(1, 2), d(28, 2)), UniteLocation.Jour);
    Eq(5m, fev.Unites, "location : février jusqu'au retour");
    var moisPlein = LocationCalculs.Calculer(new List<MouvementLocation> { new(d(1, 1), 3, false) }, new PeriodeLocation(d(1, 3), d(31, 3)), UniteLocation.Mois);
    Eq(3m, moisPlein.Unites, "location : mois calendaire entier = 1 mois par article");
    var semaine = LocationCalculs.Calculer(new List<MouvementLocation> { new(d(1, 3), 1, false), new(d(14, 3), 1, true) }, new PeriodeLocation(d(1, 3), d(31, 3)), UniteLocation.Semaine);
    Eq(2m, semaine.Unites, "location : 14 jours = 2 semaines");
    var mini = LocationCalculs.Calculer(new List<MouvementLocation> { new(d(1, 3), 2, false), new(d(1, 3), 2, true) }, new PeriodeLocation(d(1, 3), d(31, 3)), UniteLocation.Jour, minimum: 3);
    Eq(6m, mini.Unites, "location : minimum facturé (3 jours × 2)");
    Eq(new PeriodeLocation(d(15, 2), d(28, 2)), LocationCalculs.ProchainePeriode(d(15, 2), PeriodiciteLocation.Mensuelle, d(31, 12)), "location : période mensuelle → fin de mois");
    Eq(new PeriodeLocation(d(15, 2), d(20, 2)), LocationCalculs.ProchainePeriode(d(15, 2), PeriodiciteLocation.Mensuelle, d(20, 2)), "location : période plafonnée au retour");
}

// ---------- Reprise Dolibarr
{
    var ff = System.Text.Json.JsonDocument.Parse("""
    {"id":"12","ref":"SI2401-0007","ref_supplier":"FA-889","socid":"4","type":"0","status":"1","paye":"0","date":1704067200,"date_echeance":"2024-02-01",
     "total_ht":"100.00000000","total_tva":"19.00000000","total_ttc":"120.00000000","note_public":"<p>Livraison janvier</p>",
     "lines":[{"fk_product":"7","product_label":"Ciment","qty":"10","subprice":"10","remise_percent":"0","tva_tx":"19.000","total_ht":"100","total_tva":"19"}]}
    """).RootElement;
    var ffa = DolibarrMapping.FactureFournisseur(ff, id => id == "7" ? 70 : null);
    Eq("SI2401-0007", ffa.Numero, "Dolibarr fournisseur : réf. interne");
    Eq("FA-889", ffa.NumeroFournisseur, "Dolibarr fournisseur : réf. fournisseur");
    Eq(StatutFactureAchat.Validee, ffa.Statut, "Dolibarr fournisseur : validée non payée");
    Eq(1m, ffa.MontantTimbre, "Dolibarr fournisseur : timbre déduit de l'écart TTC");
    Eq(70, ffa.Lignes[0].ArticleId ?? 0, "Dolibarr fournisseur : article de la ligne");
    Eq("Livraison janvier", ffa.Notes, "Dolibarr fournisseur : note sans HTML");
    Eq(new DateOnly(2024, 2, 1), ffa.DateEcheance ?? default, "Dolibarr fournisseur : échéance");
    var ffav = DolibarrMapping.FactureFournisseur(System.Text.Json.JsonDocument.Parse("""{"ref":"SA1","type":"2","status":"2","total_ht":"-50","total_tva":"-9.5","total_ttc":"-59.5","lines":[]}""").RootElement, _ => null);
    Eq(true, ffav.EstAvoir && ffav.Statut == StatutFactureAchat.Payee && ffav.TotalTtc == 59.5m && ffav.MontantTimbre == 0, "Dolibarr fournisseur : avoir payé en positif");
    Eq(StatutFactureAchat.Brouillon, DolibarrMapping.FactureFournisseur(System.Text.Json.JsonDocument.Parse("""{"ref":"(PROV3)","status":"0"}""").RootElement, _ => null).Statut, "Dolibarr fournisseur : brouillon");
}
{
    var tj = System.Text.Json.JsonDocument.Parse("""
    {"id":"12","name":"Société Alpha","client":"3","fournisseur":"1","code_client":"CU2401-0003","code_fournisseur":"SU2401-0001",
     "idprof1":"B01234562015","idprof2":"1234567APM000","tva_intra":"","address":"Rue 1","zip":"1000","town":"Tunis","country_code":"TN",
     "status":"1","typent_code":"TE_SMALL","remise_percent":"5"}
    """).RootElement;
    var t = DolibarrMapping.Tiers(tj);
    Eq("CU2401-0003", t.Code, "Dolibarr : code client");
    Eq(true, t.EstClient && t.EstProspect && t.EstFournisseur, "Dolibarr : rôles client + prospect + fournisseur");
    Eq("1234567A/P/M/000", t.MatriculeFiscal, "Dolibarr : matricule fiscal trouvé dans idprof2 et normalisé");
    Eq("B01234562015", t.RegistreCommerce, "Dolibarr : RC depuis idprof1");
    var ribJ = System.Text.Json.JsonDocument.Parse("""{"code_banque":"08","code_guichet":"080","number":"0123456789012","cle_rib":"97"}""").RootElement;
    Eq("08080012345678901297", DolibarrMapping.Rib(ribJ), "Dolibarr : RIB 20 chiffres");
    var pj = System.Text.Json.JsonDocument.Parse("""{"id":5,"ref":"PRD-01","label":"Perceuse","type":"0","price":"120.50000000","tva_tx":"19.000","status_batch":"2","pmp":"80","seuil_stock_alerte":"2","desiredstock":"10","status":"1"}""").RootElement;
    var a = DolibarrMapping.Article(pj);
    Eq(TypeSuivi.Serie, a.Suivi, "Dolibarr : produit suivi par n° de série");
    Eq(120.5m, a.PrixVenteHt, "Dolibarr : prix de vente");
    var fj = System.Text.Json.JsonDocument.Parse("""
    {"id":"40","ref":"AV2601-0002","type":"2","status":"2","date":1767225600,"total_ht":"-100.00000000","total_tva":"-19.00000000","total_ttc":"-120.000","revenuestamp":"1.000",
     "lines":[{"fk_product":"5","qty":"1","subprice":"100","remise_percent":"0","tva_tx":"19.000","total_ht":"-100","total_tva":"-19","total_ttc":"-119","desc":"<p>Retour <b>perceuse</b></p>","product_label":"Perceuse"}]}
    """).RootElement;
    var f = DolibarrMapping.Facture(fj, taux => taux == 19 ? 3 : null, id => id == "5" ? (7, "PRD-01") : null);
    Eq(TypeDocument.Avoir, f.Type, "Dolibarr : avoir");
    Eq(StatutDocument.Paye, f.Statut, "Dolibarr : statut payé");
    Eq(120m, f.TotalTtc, "Dolibarr : total TTC en positif, timbre compris");
    Eq(1m, f.MontantTimbre, "Dolibarr : timbre fiscal (revenuestamp)");
    Eq("Perceuse\nRetour perceuse", f.Lignes[0].Designation, "Dolibarr : description HTML convertie");
    Eq(7, f.Lignes[0].ArticleId ?? 0, "Dolibarr : article rattaché");
    Eq(new DateOnly(2026, 1, 1), f.Date, "Dolibarr : date (horodatage Unix)");
    var wj = System.Text.Json.JsonDocument.Parse("""{"id":"3","ref":"Entrepôt principal","lieu":"Zone ind.","address":"Rue 2","zip":"2000","town":"Ariana","statut":"1"}""").RootElement;
    var dep = DolibarrMapping.Depot(wj);
    Eq("ENTREPOT-PRINCIPAL", dep.Code, "Dolibarr : code dépôt sans accent");
    Eq("Zone ind. — Rue 2, 2000 Ariana", dep.Adresse, "Dolibarr : adresse du dépôt");
    var sj = System.Text.Json.JsonDocument.Parse("""
    {"stock_warehouse":{"3":{"real":"12","detail_batch":{"L01":{"batch":"L01","qty":"8","eatby":"2027-06-30"},"L02":{"batch":"L02","qty":"4"}}},"4":{"real":"0"}}}
    """).RootElement;
    var stk = DolibarrMapping.Stocks(sj);
    Eq(2, stk.Count, "Dolibarr : stock par entrepôt");
    Eq(12m, stk[0].Quantite, "Dolibarr : quantité réelle");
    Eq(new DateOnly(2027, 6, 30), stk[0].Lots[0].Expiration, "Dolibarr : lot avec date limite");
    var sj2 = System.Text.Json.JsonDocument.Parse("""{"stock_warehouses":{"7":{"real":5}}}""").RootElement;
    Eq("7", DolibarrMapping.Stocks(sj2)[0].EntrepotId, "Dolibarr : stock via products/{id}/stock");
}

// ---------- Échéancier fournisseur
{
    var echA = new List<EcheanceAchat> { new() { Ordre = 1, Date = new DateOnly(2026, 1, 31), Montant = 400 }, new() { Ordre = 2, Date = new DateOnly(2026, 2, 28), Montant = 600 } };
    var et = CalculAchat.EtatEcheances(echA, 550);
    Eq(400m, et[0].Regle, "échéancier : 1re échéance soldée");
    Eq(150m, et[1].Regle, "échéancier : 2e échéance partiellement réglée");
    var rep = CalculAchat.Repartir(1000.001m, 3, new DateOnly(2026, 1, 1), 30);
    Eq(1000.001m, rep.Sum(x => x.Montant), "échéancier : répartition sans perte d'arrondi");
    Eq(new DateOnly(2026, 3, 2), rep[2].Date, "échéancier : dates espacées");
    var mc = new ModeleCharge { Periodicite = PeriodiciteCharge.Trimestrielle };
    Eq(new DateOnly(2026, 4, 15), mc.Suivante(new DateOnly(2026, 1, 15)), "charge récurrente trimestrielle");
}

// ---------- Point de vente
{
    var lt = new LigneTicket { Quantite = 2, PrixUnitaireTtc = 11.9m, RemisePct = 10, TauxTva = 19 };
    PosCalculs.Calculer(lt);
    Eq(21.42m, lt.MontantTtc, "POS : TTC = 2 × 11,900 − 10 %");
    Eq(18m, lt.MontantHt, "POS : HT extrait du TTC");
    Eq(3.42m, lt.MontantTva, "POS : TVA = TTC − HT");
    Eq(null, PosCalculs.ControlerPaiement(21.42m, 30, 0, out var rendu), "POS : espèces suffisantes");
    Eq(8.58m, rendu, "POS : rendu de monnaie");
    Eq(true, PosCalculs.ControlerPaiement(21.42m, 0, 25, out _) != null, "POS : pas de rendu sur la carte");
    Eq(true, PosCalculs.ControlerPaiement(21.42m, 10, 5, out _) != null, "POS : paiement insuffisant refusé");
    var tg = new TicketPos { RemiseGlobalePct = 10 };
    tg.Lignes.Add(new LigneTicket { Quantite = 1, PrixUnitaireTtc = 10.7m, TauxTva = 7 });
    tg.Lignes.Add(new LigneTicket { Quantite = 2, PrixUnitaireTtc = 11.9m, RemisePct = 50, TauxTva = 19 });
    PosCalculs.Totaliser(tg);
    Eq(20.34m, tg.TotalTtc, "POS : remise globale 10 % après remise de ligne (10,700 + 11,900 → 22,600 − 2,260)");
    Eq(14.16m, tg.TotalRemise, "POS : remises de ligne (11,900) + remise globale (2,260)");
    Eq(tg.TotalTtc, tg.TotalHt + tg.TotalTva, "POS : HT + TVA = TTC avec remise globale");
    var artPos = new Article { PrixVenteHt = 10 };
    Eq(11.9m, PosCalculs.PrixTtc(artPos, 19), "POS : prix catalogue TTC");
}

{
    // ---------------------------------------------------------------- RH : présence
    var j8 = new HoraireTravail { Debut = new(8, 0), Fin = new(17, 0), PauseMin = 60 };
    var d = new DateOnly(2026, 11, 2);
    var r = new ReglesPresence();
    PointageCalc P(int id, int h, int m, int jour = 0) => new(id, d.AddDays(jour).ToDateTime(new TimeOnly(h, m)), SensPointage.Auto);
    var rhRes = PresenceCalculs.Calculer(new JourneeCalc(d, j8, false, null, false, false), [P(1, 8, 5), P(2, 8, 6), P(3, 17, 30)], r);
    Eq(StatutPresence.Present, rhRes.Statut, "Présence : 8 h 05 dans la tolérance de 10 min");
    Eq(2, rhRes.NbPointages, "Présence : double badge à 1 min dédoublonné");
    Eq(505, rhRes.MinutesTravaillees, "Présence : 8 h 05 – 17 h 30 moins 1 h de pause");
    Eq(25, rhRes.HeuresSupMin, "Présence : 8 h 25 travaillées − 8 h prévues = 25 min sup (≥ seuil 15)");
    rhRes = PresenceCalculs.Calculer(new JourneeCalc(d, j8, false, null, false, false), [P(1, 8, 25), P(2, 12, 0), P(3, 13, 0), P(4, 19, 0)], r);
    Eq(StatutPresence.Retard, rhRes.Statut, "Présence : retard de 25 min");
    Eq(25, rhRes.RetardMin, "Présence : minutes de retard");
    Eq(215 + 360, rhRes.MinutesTravaillees, "Présence : pause pointée (deux intervalles), pas de déduction");
    Eq(95, rhRes.HeuresSupMin, "Présence : 9 h 35 travaillées − 8 h prévues");
    rhRes = PresenceCalculs.Calculer(new JourneeCalc(d, j8, false, null, false, false), [P(1, 8, 0)], r);
    Eq(StatutPresence.Incomplet, rhRes.Statut, "Présence : entrée sans sortie = incomplet");
    rhRes = PresenceCalculs.Calculer(new JourneeCalc(d, j8, false, null, false, false), [], r);
    Eq(StatutPresence.Absent, rhRes.Statut, "Présence : aucun pointage = absent");
    rhRes = PresenceCalculs.Calculer(new JourneeCalc(d, null, false, null, false, false), [], r);
    Eq(StatutPresence.Repos, rhRes.Statut, "Présence : pas d'horaire = repos");
    rhRes = PresenceCalculs.Calculer(new JourneeCalc(d, j8, true, null, false, false), [], r);
    Eq(StatutPresence.Ferie, rhRes.Statut, "Présence : férié chômé");
    var cp = new TypeAbsence { Id = 1, DecompteConges = true };
    rhRes = PresenceCalculs.Calculer(new JourneeCalc(d, j8, false, cp, false, false), [], r);
    Eq(StatutPresence.Conge, rhRes.Statut, "Présence : congé approuvé");
    var nuit = new HoraireTravail { Debut = new(22, 0), Fin = new(6, 0), PauseMin = 30 };
    Eq(450, nuit.DureeMin, "Horaire de nuit : 8 h − 30 min");
    rhRes = PresenceCalculs.Calculer(new JourneeCalc(d, nuit, false, null, false, false), [P(1, 21, 55), P(2, 6, 5, 1)], r);
    Eq(StatutPresence.Present, rhRes.Statut, "Présence : poste de nuit sur deux jours");
    Eq(490 - 30, rhRes.MinutesTravaillees, "Présence : nuit 21 h 55 – 6 h 05 moins pause");
    Eq(485, rhRes.MinutesNuit, "Présence : minutes entre 21 h et 6 h (21 h 00 → 6 h 00 sur l'intervalle 21 h 55 – 6 h 05)");
    var fen = PresenceCalculs.Fenetre(d, nuit);
    Eq(d.ToDateTime(new TimeOnly(20, 0)), fen.De, "Fenêtre : 2 h avant le début");
    var coupe = new HoraireTravail { Debut = new(8, 0), Fin = new(12, 0), Debut2 = new(15, 0), Fin2 = new(19, 0) };
    Eq(480, coupe.DureeMin, "Horaire coupé : 4 h + 4 h");
    var sens = new List<PointageCalc> { new(1, d.ToDateTime(new TimeOnly(8, 0)), SensPointage.Sortie), new(2, d.ToDateTime(new TimeOnly(9, 0)), SensPointage.Entree),
        new(3, d.ToDateTime(new TimeOnly(17, 0)), SensPointage.Sortie) };
    var ap = PresenceCalculs.Apparier(sens);
    Eq(1, ap.Intervalles.Count, "Appariement : sortie orpheline ignorée");
    Eq(true, ap.Orphelin, "Appariement : orphelin signalé");
    var rot = new PlanningType { Rotation = true, DureeCycle = 3, DateReference = new DateOnly(2026, 11, 1) };
    Eq(2, PresenceCalculs.JourCycle(rot, new DateOnly(2026, 11, 6)), "Rotation 3 jours : 6/11 = jour 2 du cycle");
    Eq(1, PresenceCalculs.JourCycle(new PlanningType(), d), "Planning fixe : lundi = 1");
    var repos = PresenceCalculs.JoursRepos("0");
    // du lundi 2 au dimanche 8 novembre 2026 : 6 jours ouvrables (samedi compté), 5 sans samedi, 5,5 avec demi-journée
    Eq(6m, PresenceCalculs.JoursDecomptes(d, d.AddDays(6), repos, true, new HashSet<DateOnly>()), "Congé : semaine = 6 jours (samedi compté)");
    Eq(5m, PresenceCalculs.JoursDecomptes(d, d.AddDays(6), repos, false, new HashSet<DateOnly>()), "Congé : sans samedi");
    Eq(3.5m, PresenceCalculs.JoursDecomptes(d, d.AddDays(6), repos, false, new HashSet<DateOnly> { d.AddDays(1) }, debutApresMidi: true), "Congé : férié et demi-journée");
    var l = PresenceCalculs.LireLigne("  123\t2026-11-02 08:01:33\t1\t15\t0\t0");
    Eq("123", l?.Code, "Import ZK : code");
    Eq(new DateTime(2026, 11, 2, 8, 1, 33), l?.DateHeure, "Import ZK : date et heure");
    Eq(SensPointage.Sortie, l?.Sens, "Import ZK : état 1 = sortie");
    var l2 = PresenceCalculs.LireLigne("E0007;02/11/2026;17:45");
    Eq(new DateTime(2026, 11, 2, 17, 45, 0), l2?.DateHeure, "Import CSV : date et heure séparées");
}

{
    // ---------------------------------------------------------------- Profils : aide par action pour chaque module
    foreach (var m in Modules.Tous)
        Eq(true, Modules.Aide.TryGetValue(m.Code, out var a) && a.Length == 4 && !string.IsNullOrWhiteSpace(a[0]), $"Aide des droits du module {m.Code}");
}

{
    // ---------------------------------------------------------------- Paie tunisienne 2026
    var pp = new ParametresPaie();
    pp.AppliquerTunisie();
    var seul = new SituationPaie(false, []);
    ElementCalcul Base(decimal m) => new("SB", "Salaire de base", TypeRubrique.Gain, m, true, true);
    var b1 = PaieTunisie.Calculer(pp, seul, [Base(1500)]);
    Eq(145.200m, b1.CnssSalarie, "Paie : CNSS 9,68 % de 1 500");
    Eq(158.997m, b1.Irpp, "Paie : IRPP mensuel de 1 500 brut (barème LF 2025, frais pro 10 %)");
    Eq(6.097m, b1.Css, "Paie : CSS 0,5 %");
    Eq(1189.706m, b1.NetAPayer, "Paie : net de 1 500 brut");
    Eq(256.050m, b1.CnssPatronal, "Paie : CNSS patronale 17,07 %");
    var b2 = PaieTunisie.Calculer(pp, seul, [Base(2000)]);
    Eq(264.100m, b2.Irpp, "Paie : IRPP de 2 000 brut, frais professionnels plafonnés à 2 000 / an");
    var fam = new SituationPaie(true, [new(), new()]);
    var b3 = PaieTunisie.Calculer(pp, fam, [Base(2000)]);
    Eq(253.683m, b3.Irpp, "Paie : chef de famille + 2 enfants (500 / an déduits)");
    var b4 = PaieTunisie.Calculer(pp, seul, [Base(450)]);
    Eq(0m, b4.Irpp, "Paie : revenu annuel sous 5 000 exonéré");
    Eq(0m, b4.Css, "Paie : CSS nulle sous 5 000");
    var sivp = PaieTunisie.Calculer(pp, new SituationPaie(false, [], TypeContrat: "Sivp"), [Base(500)]);
    Eq(0m, sivp.CnssSalarie + sivp.CnssPatronal + sivp.Tfp, "Paie : SIVP sans CNSS ni taxes");
    var prime = PaieTunisie.Calculer(pp, seul, [Base(1500), new("13M", "13e mois", TypeRubrique.Gain, 1500, true, true, Exceptionnelle: true)]);
    // La prime est imposée à la marge sur le revenu annuel (pas d'annualisation ×12)
    Eq(true, prime.Irpp > b1.Irpp && prime.Irpp < b1.Irpp * 3, "Paie : prime exceptionnelle imposée sans annualisation");
    var bAv = PaieTunisie.Calculer(pp, seul, [Base(1500), new("AV", "Avance", TypeRubrique.Retenue, 200, false, false)]);
    Eq(989.706m, bAv.NetAPayer, "Paie : avance retenue sur le net");
    Eq(1500m * 0.02m, b1.Tfp, "Paie : TFP 2 %");
    Eq(750m + 2500m, PaieTunisie.ImpotAnnuel(20000, PaieTunisie.Bareme(pp.BaremeIrpp)), "Paie : impôt sur 20 000");
    var inv = PaieTunisie.BrutPourNet(pp, seul, 1189.706m, []);
    Eq(true, Math.Abs(inv.Base - 1500m) <= 0.002m && inv.Resultat.NetAPayer == 1189.706m, "Paie : net → brut retrouve 1 500 (au millime)");
    var inv2 = PaieTunisie.BrutPourNet(pp, fam, 2000m, [new("NS", "Transport non soumis", TypeRubrique.Gain, 50, false, false)]);
    Eq(true, inv2.Resultat.NetAPayer >= 2000m && inv2.Resultat.NetAPayer < 2000.002m, "Paie : net → brut au millime avec famille et indemnité non soumise");

    // ---------------------------------------------------------------- Prime en mois de salaire net
    {
        var sitP = new SituationPaie(true, [new EnfantCalcul(), new EnfantCalcul()], 0, "Cdi", 0.5m);
        List<ElementCalcul> baseP = [new("SB", "Salaire de base", TypeRubrique.Gain, 2000m, true, true)];
        var netMois = PaieTunisie.Calculer(pp, sitP, baseP).NetAPayer;
        var primeB = PrimeNette.BrutPour(els => PaieTunisie.Calculer(pp, sitP, els), baseP, netMois);
        var avec = PaieTunisie.Calculer(pp, sitP, [.. baseP, new("13M", "13e mois", TypeRubrique.Gain, primeB, true, true, Exceptionnelle: true)]).NetAPayer;
        Eq(netMois * 2, avec, "Prime nette : un mois de net en plus, au millime");
        Eq(true, primeB > netMois, "Prime nette : prime brute supérieure au net visé");
    }

    // ---------------------------------------------------------------- Classeur Excel
    var octets = Xlsx.Ecrire([new FeuilleXlsx("Tiers", [new("Code"), new("Raison sociale", 30), new("Créé le", 12, "date"), new("Plafond", 12, "montant"), new("Client")],
        [["00123", "Société <A & B>", new DateOnly(2026, 12, 10), 1500.5m, true], [null, "Sans code", null, 0m, false]])]);
    var lu = Xlsx.Lire(new MemoryStream(octets));
    var (ent, lignesXl) = lu[0].Tableau();
    Eq("Tiers", lu[0].Nom, "Excel : nom de feuille relu");
    Eq("raisonsociale", ent[1], "Excel : en-tête normalisé (sans accents ni espaces)");
    Eq("00123", lignesXl[0]["code"], "Excel : code texte conservé avec ses zéros");
    Eq("Société <A & B>", lignesXl[0]["raisonsociale"], "Excel : caractères spéciaux relus");
    Eq("2026-12-10", lignesXl[0]["creele"], "Excel : date relue au format ISO");
    Eq("1500.5", lignesXl[0]["plafond"], "Excel : nombre relu");
    Eq("Oui", lignesXl[0]["client"], "Excel : booléen écrit Oui / Non");
    Eq(2, lignesXl.Count, "Excel : deux lignes de données");
    Eq(46366.0, Xlsx.SerieExcel(new DateTime(2026, 12, 10)), "Excel : numéro de série d'une date");

    // ---------------------------------------------------------------- Retenues sur salaire
    var rep = RetenuesSalaire.Repartir(1000m, 50m, 0m, [
        new(1, TypeCession.CessionVolontaire, new DateOnly(2026, 1, 1), 300m, null),
        new(2, TypeCession.SaisieArret, new DateOnly(2026, 2, 1), 400m, 1000m),
        new(3, TypeCession.PensionAlimentaire, new DateOnly(2026, 3, 1), 200m, null)]);
    Eq(200m, rep.First(x => x.Id == 3).Montant, "Cessions : pension alimentaire retenue en premier, hors plafond");
    Eq(400m, rep.First(x => x.Id == 2).Montant, "Cessions : saisie-arrêt avant la cession volontaire");
    Eq(100m, rep.First(x => x.Id == 1).Montant, "Cessions : cession volontaire limitée au reste de la quotité (50 % de 1 000)");
    Eq(200m, rep.First(x => x.Id == 1).NonRetenu, "Cessions : part non retenue faute de quotité");
    var rep2 = RetenuesSalaire.Repartir(500m, 50m, 400m, [new(1, TypeCession.PensionAlimentaire, new DateOnly(2026, 1, 1), 300m, null)]);
    Eq(100m, rep2[0].Montant, "Cessions : net minimum protégé laissé au salarié");
    Eq(50m, RetenuesSalaire.Repartir(1000m, 50m, 0m, [new(1, TypeCession.CessionVolontaire, new DateOnly(2026, 1, 1), 300m, 50m)])[0].Montant, "Cessions : limitée au reste dû");
    Eq(6, RetenuesSalaire.JoursOuvrables(new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 13)), "Mise à pied : 6 jours ouvrables du lundi au dimanche");
    Eq(5, RetenuesSalaire.JoursOuvrables(new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 13), new HashSet<DateOnly> { new(2026, 12, 8) }), "Mise à pied : jour férié exclu");
    Eq(25m, RetenuesSalaire.Majoration(pp, CategorieHeuresSup.Complementaires, 40), "Heures sup. : complémentaires à 25 %");
    Eq(100m, RetenuesSalaire.Majoration(pp, CategorieHeuresSup.ReposHebdomadaire, 48), "Heures sup. : jour de repos à 100 %");
    Eq(60m, RetenuesSalaire.Majoration(pp, CategorieHeuresSup.Supplementaires, 48, 60m), "Heures sup. : majoration propre");
    var echPret = RetenuesSalaire.Echeancier(1000m, 300m, 202611, c => c == 202612);
    Eq(4, echPret.Count, "Prêt : 4 échéances pour 1 000 à 300 / mois");
    Eq(202701, echPret[1].Mois, "Prêt : mois reporté sauté");
    Eq(100m, echPret[3].Montant, "Prêt : dernière échéance ajustée au reste");
}


// ---------------------------------------------------------------- Jordanie : identifiants, lettres, JoFotara
Eq(null, Validateurs.ErreurIdentifiantFiscal("12345678", "JO"), "TIN JO : 8 chiffres");
Eq("12345678", Validateurs.NormaliserIdentifiantFiscal("1234-5678", "JO"), "TIN JO : séparateurs retirés");
Eq(true, Validateurs.ErreurIdentifiantFiscal("1234567A", "JO") != null, "TIN JO : lettres refusées");
Eq(true, Validateurs.ErreurIdentifiantFiscal("1234567A", "TN") == null, "pays TN : matricule tunisien toujours contrôlé");
Eq("Mille deux cent trente-quatre dinars jordaniens et cinq cents fils", MontantEnLettres.EnLettres(1234.5m, "JOD"), "lettres JOD");
Eq("Un dinar jordanien et un fils", MontantEnLettres.EnLettres(1.001m, "JOD"), "lettres JOD singulier");
Eq("JO-AM", JoFotaraBuilder.CodeGouvernorat("Amman"), "gouvernorat Amman");
Eq("JO-MN", JoFotaraBuilder.CodeGouvernorat("معان"), "gouvernorat en arabe");
{
    var pj = new Parametres { JoFotaraActive = true, JoFotaraSequenceRevenu = "4412345", JoFotaraRegime = "Ventes" };
    var sj = new Societe { RaisonSociale = "Shams Trading LLC", MatriculeFiscal = "12345678", NumeroTaxeVentes = "9988776" };
    var tj = new Tier { Id = 3, RaisonSociale = "Petra Foods", TypeIdentifiant = TypeIdentifiant.MatriculeFiscal, MatriculeFiscal = "87654321", Gouvernorat = "Irbid" };
    var dj = new Document { Id = 1, Type = TypeDocument.Facture, Numero = "FA2026-00007", Statut = StatutDocument.Valide, Tier = tj, TierId = 3,
        Date = new DateOnly(2026, 12, 1), RemiseGlobalePct = 10 };
    dj.Lignes.Add(new LigneDocument { Ordre = 1, Designation = "Huile d'olive 1 L", Quantite = 10, PrixUnitaireHt = 5, TauxTvaId = 1, TauxTvaValeur = 16 });
    dj.Lignes.Add(new LigneDocument { Ordre = 2, Designation = "Pain", Quantite = 4, PrixUnitaireHt = 2.5m, RemisePct = 20, TauxTvaId = 2, TauxTvaValeur = 0 });
    CalculDocument.Recalculer(dj, pj, tj);
    var cats = new Dictionary<int, string> { [1] = "S", [2] = "Z" };
    var rj = JoFotaraBuilder.Generer(dj, sj, pj, "6f1c2b4e-1111-4a7b-9c3d-123456789abc", 7, cats);
    Eq("", string.Join(" | ", rj.Erreurs), "JoFotara : facture conforme");
    Eq("012", rj.TypeNom, "JoFotara : ventes générales au comptant (012)");
    Eq(dj.TotalTtc, Montant.A3(rj.Total), "JoFotara : total = total de la facture (remise globale répartie)");
    Eq(60m, rj.HorsTaxe, "JoFotara : TaxExclusive = Σ prix × qté");
    Eq(true, rj.Lignes.All(l => l.Quantite * l.PrixUnitaire - l.Remise == l.Montant), "JoFotara : montant ligne = prix × qté − remise");
    var xj = System.Xml.Linq.XDocument.Parse(rj.Xml!);
    var cbc = JoFotaraBuilder.Cbc;
    Eq("reporting:1.0", xj.Root!.Element(cbc + "ProfileID")?.Value, "JoFotara : ProfileID");
    Eq("388", xj.Root!.Element(cbc + "InvoiceTypeCode")?.Value, "JoFotara : type 388");
    Eq("JO-IR", xj.Descendants(cbc + "CountrySubentityCode").FirstOrDefault()?.Value, "JoFotara : gouvernorat de l'acheteur");
    Eq("TN", xj.Descendants(cbc + "ID").First(e => e.Attribute("schemeID")?.Value is "TN" or "NIN" or "PN").Attribute("schemeID")!.Value, "JoFotara : acheteur identifié par son TIN");
    Eq("7", xj.Descendants(cbc + "UUID").Skip(1).First().Value, "JoFotara : compteur ICV");
    Eq(true, xj.Descendants().Where(e => e.Attribute("currencyID") != null).All(e => e.Attribute("currencyID")!.Value == "JO"), "JoFotara : montants en currencyID JO");
    var ordre = xj.Root!.Elements().Select(e => e.Name.LocalName).Distinct().ToList();
    Eq("ProfileID,ID,UUID,IssueDate,InvoiceTypeCode,DocumentCurrencyCode,TaxCurrencyCode,AdditionalDocumentReference,AccountingSupplierParty,AccountingCustomerParty,SellerSupplierParty,AllowanceCharge,TaxTotal,LegalMonetaryTotal,InvoiceLine",
        string.Join(",", ordre), "JoFotara : ordre des éléments UBL");
    // À crédit : nom obligatoire, type 022
    dj.DateEcheance = dj.Date.AddDays(30);
    Eq("022", JoFotaraBuilder.Generer(dj, sj, pj, "u", 8, cats).TypeNom, "JoFotara : à crédit (022)");
    // Taux non autorisé
    dj.Lignes[0].TauxTvaValeur = 19; CalculDocument.Recalculer(dj, pj, tj);
    Eq(true, JoFotaraBuilder.Generer(dj, sj, pj, "u", 8, cats).Erreurs.Any(e => e.Contains("refusé")), "JoFotara : taux 19 % refusé");
    // Avoir sans facture d'origine acceptée
    var avj = new Document { Type = TypeDocument.Avoir, Numero = "AV2026-00001", Statut = StatutDocument.Valide, Tier = tj, Date = new DateOnly(2026, 12, 2), Objet = "Retour" };
    avj.Lignes.Add(new LigneDocument { Ordre = 1, Designation = "Huile", Quantite = 1, PrixUnitaireHt = 5, TauxTvaValeur = 16, TauxTvaId = 1 });
    CalculDocument.Recalculer(avj, pj, tj);
    Eq(true, JoFotaraBuilder.Generer(avj, sj, pj, "u", 9, cats).Erreurs.Any(e => e.Contains("origine")), "JoFotara : avoir exige la facture d'origine");
    var ra = JoFotaraBuilder.Generer(avj, sj, pj, "u", 9, cats, new OrigineJo("FA2026-00007", "6f1c2b4e-1111-4a7b-9c3d-123456789abc", 100m, new DateOnly(2026, 12, 1), "012"));
    Eq("", string.Join(" | ", ra.Erreurs), "JoFotara : avoir conforme");
    Eq(true, ra.Xml!.Contains("PrepaidAmount") && ra.Xml.Contains("BaseQuantity") && ra.Xml.Contains("InstructionNote"), "JoFotara : retour ventes (PrepaidAmount, BaseQuantity, motif)");
    // Régime revenu : pas de TaxTotal
    pj.JoFotaraRegime = "Revenu"; dj.Lignes[0].TauxTvaValeur = 16; dj.DateEcheance = null; CalculDocument.Recalculer(dj, pj, tj);
    var ri = JoFotaraBuilder.Generer(dj, sj, pj, "u", 10, cats);
    Eq("011", ri.TypeNom, "JoFotara : régime revenu (011)");
    Eq(false, ri.Xml!.Contains("TaxTotal"), "JoFotara : revenu sans TaxTotal");
    Eq("Accepte", JoFotaraBuilder.LireReponse(200, "{\"EINV_STATUS\":\"SUBMITTED\",\"EINV_QR\":\"QR==\",\"EINV_RESULTS\":{\"status\":\"PASS\"}}").Etat, "JoFotara : réponse acceptée");
    Eq("Rejete", JoFotaraBuilder.LireReponse(200, "{\"EINV_STATUS\":\"NOT_SUBMITTED\",\"EINV_RESULTS\":{\"status\":\"ERROR\",\"ERRORS\":[{\"EINV_CODE\":\"E1\",\"EINV_MESSAGE\":\"x\"}]}}").Etat, "JoFotara : réponse refusée");
    Eq("Inconnu", JoFotaraBuilder.LireReponse(502, "<html>").Etat, "JoFotara : réponse inconnue");
}

// ---------------------------------------------------------------- Paie jordanienne
{
    var pj = new ParametresPaie();
    ElementCalcul SB(decimal m) => new("SB", "Salaire de base", TypeRubrique.Gain, m, true, true);
    var seul = new SituationPaie(false, []);
    var marie = new SituationPaie(true, [new EnfantCalcul(), new EnfantCalcul()]);
    var j1 = MoteurPaie.Calculer(pj, seul, [SB(1000)]);
    Eq(75m, j1.CnssSalarie, "Paie JO : SSC salarié 7,5 %");
    Eq(142.5m, j1.CnssPatronal, "Paie JO : SSC employeur 14,25 %");
    Eq(12.5m, j1.Irpp, "Paie JO : impôt (12 000 − 9 000) × 5 % / 12");
    Eq(912.5m, j1.NetAPayer, "Paie JO : net 1 000 célibataire");
    Eq(0m, j1.Tfp + j1.Foprolos, "Paie JO : pas de TFP / FOPROLOS");
    var j2 = MoteurPaie.Calculer(pj, marie, [SB(2000)]);
    Eq(29.167m, j2.Irpp, "Paie JO : exonération personnes à charge (18 000), impôt 350 / 12");
    Eq(1820.833m, j2.NetAPayer, "Paie JO : net 2 000 marié");
    var j3 = MoteurPaie.Calculer(pj, seul, [SB(5000)]);
    Eq(3733m, j3.BaseCnss, "Paie JO : base SSC plafonnée à 3 733");
    Eq(279.975m, j3.CnssSalarie, "Paie JO : SSC sur le plafond");
    Eq(854.167m, j3.Irpp, "Paie JO : barème 5 → 25 %");
    var j4 = MoteurPaie.Calculer(pj, seul, [SB(20000)]);
    Eq(25.833m, j4.Css, "Paie JO : contribution nationale 1 % au-delà de 200 000");
    var j5 = MoteurPaie.Calculer(pj, new SituationPaie(false, [], ExonerationsSupplementaires: 5000), [SB(1000)]);
    Eq(0m, j5.Irpp, "Paie JO : exonérations supplémentaires plafonnées à 3 000 (impôt nul)");
    var j6 = MoteurPaie.Calculer(pj, seul, [SB(1000), new("BON", "Bonus", TypeRubrique.Gain, 1000, true, true, Exceptionnelle: true)]);
    Eq(true, j6.Irpp > j1.Irpp && j6.Irpp < j1.Irpp + 1000m * 0.10m + 0.01m, "Paie JO : prime exceptionnelle imposée à la marge");
    var invj = MoteurPaie.BrutPourNet(pj, seul, 912.5m, []);
    Eq(true, Math.Abs(invj.Base - 1000m) <= 0.002m, "Paie JO : net → brut retrouve 1 000");
    var stage = MoteurPaie.Calculer(pj, new SituationPaie(false, [], TypeContrat: "Stage"), [SB(300)]);
    Eq(0m, stage.CnssSalarie + stage.CnssPatronal, "Paie JO : stage sans SSC");
}


// ---------------------------------------------------------------- Assistant : routage local sans LLM
{
    var auj = new DateOnly(2026, 12, 2);
    string? O(string q) { var a = AssistantRouteur.Analyser(q, auj); return a.Confiant ? a.Outil : "?" + a.Outil; }
    foreach (var (q, outil) in new[]
    {
        ("Quel est le chiffre d'affaires de ce mois ?", "ventes_ca"), ("CA du mois dernier", "ventes_ca"), ("sales this year", "ventes_ca"),
        ("liste de factures", "factures_liste"), ("facture", "factures_liste"), ("factures du client Dupont", "factures_liste"),
        ("factures", "factures_liste"), ("avoirs du mois dernier", "factures_liste"), ("invoices", "factures_liste"),
        ("liste des clients", "liste_clients"), ("clients", "liste_clients"), ("nouveaux clients", "liste_clients"), ("fournisseurs", "liste_fournisseurs"),
        ("liste des articles", "liste_articles"), ("produits", "liste_articles"), ("liste des employés", "liste_employes"),
        ("paiements fournisseurs du mois", "paiements_fournisseurs"), ("réceptions non facturées", "receptions"), ("mouvements de stock cette semaine", "mouvements_stock"),
        ("lots périmés", "lots_expiration"), ("quels produits expirent bientôt", "lots_expiration"), ("traites à échéance", "traites"),
        ("contrats qui expirent", "contrats_echeance"), ("fin de période d'essai", "contrats_echeance"), ("résumé de l'activité", "resume"), ("tableau de bord", "resume"),
        ("bonjour", "salutation"), ("merci beaucoup", "merci"), ("que peux-tu faire ?", "aide"), ("مرحبا", "salutation"),
        ("bonjour, quel est le chiffre d'affaires ?", "ventes_ca"), ("stock", "stock_article"),
        ("Quelles factures clients sont impayées ?", "impayes_clients"), ("factures échues", "impayes_clients"), ("ما هي الفواتير غير مدفوعة", "impayes_clients"),
        ("Situation du client Dupont", "tiers_fiche"), ("fiche fournisseur Alpha", "tiers_fiche"),
        ("Combien doit-on aux fournisseurs ?", "dettes_fournisseurs"), ("reste à payer", "dettes_fournisseurs"),
        ("Total des achats du mois dernier", "achats"), ("Quels devis sont en cours ?", "devis_ouverts"),
        ("Quels articles sont en rupture ?", "stock_alertes"), ("Quel est le stock de l'article ciment ?", "stock_article"), ("valeur du stock", "valeur_stock"),
        ("articles les plus vendus cette année", "top_articles"), ("Quelle est la marge de ce mois ?", "marges"),
        ("solde de la trésorerie", "tresorerie"), ("Combien a-t-on encaissé cette semaine ?", "encaissements"), ("ventes du point de vente aujourd'hui", "pos_ventes"),
        ("Combien d'employés avons-nous ?", "rh_effectif"), ("Qui est en congé aujourd'hui ?", "rh_absences"), ("combien de retards aujourd'hui", "rh_presence"),
        ("masse salariale du mois", "paie_masse"), ("ordres de fabrication en cours", "fabrication_of"), ("contrats de location en cours", "location"),
        ("combien de tables sont occupées", "restauration"), ("où en sont les chantiers", "btp_chantiers"), ("résultat analytique par centre", "analytique"),
        ("factures électroniques refusées", "efacture"), ("كم عدد الموظفين", "rh_effectif"), ("رصيد البنك", "compte_courant"),
        ("trésorerie", "tresorerie"), ("solde du compte courant", "compte_courant"), ("compte courant BIAT", "compte_courant"), ("mouvements bancaires du mois", "compte_courant"),
        ("solde de la banque", "compte_courant"), ("état de caisse", "etat_caisse"), ("solde de caisse aujourd'hui", "etat_caisse"), ("caisse", "etat_caisse"),
        ("fond de caisse", "etat_caisse"), ("compte courant du client Dupont", "releve_tiers"), ("relevé du client Atlas", "releve_tiers"), ("solde du fournisseur Alpha", "releve_tiers"),
        ("prévision de trésorerie", "previsions_tresorerie"), ("TVA à payer ce mois", "tva_periode"), ("chèques impayés", "cheques_impayes"), ("chèques sans provision", "cheques_impayes"),
        ("évolution du CA", "comparaison_ca"), ("ventes par rapport au mois dernier", "comparaison_ca"), ("factures à échéance", "echeances_clients"),
        ("points d'attention", "alertes"), ("quoi de neuf ?", "alertes"), ("résultat comptable de l'année", "resultat_comptable"),
        ("ça va ?", "ca_va"), ("qui es-tu ?", "qui_es_tu"), ("au revoir", "au_revoir"), ("quelle date sommes-nous ?", "date_heure"),
        ("Quelles demandes d'intervention sont à traiter ?", "gmao_demandes"), ("pannes signalées", "gmao_demandes"), ("maintenance requests", "gmao_demandes"), ("طلبات التدخل", "gmao_demandes"),
        ("Quels ordres de travail de maintenance sont en retard ?", "gmao_ordres"), ("ordres de travail en cours", "gmao_ordres"), ("open work orders", "gmao_ordres"), ("أوامر العمل المفتوحة", "gmao_ordres"),
        ("Quels entretiens préventifs sont en retard ?", "gmao_preventif"), ("vidange du compresseur", "gmao_preventif"), ("preventive maintenance due", "gmao_preventif"), ("الصيانة الوقائية", "gmao_preventif"),
        ("Quels équipements sont en panne ?", "gmao_equipements"), ("état du parc machines", "gmao_equipements"), ("équipement compresseur", "gmao_equipements"), ("which machines are broken down", "gmao_equipements"), ("المعدات المعطلة", "gmao_equipements"),
        ("Quelle est la disponibilité des équipements cette année ?", "gmao_indicateurs"), ("MTBF et MTTR", "gmao_indicateurs"), ("coût de maintenance du mois", "gmao_indicateurs"), ("equipment availability", "gmao_indicateurs"), ("تكلفة الصيانة", "gmao_indicateurs"),
        ("Quelles alarmes sont actives sur les équipements ?", "gmao_alarmes"), ("équipements hors ligne", "gmao_alarmes"), ("active alarms", "gmao_alarmes"), ("الإنذارات النشطة", "gmao_alarmes"),
        ("ordres de fabrication en cours", "fabrication_of"), ("points d'attention aujourd'hui", "alertes"),
        ("Quelle est la valeur nette des immobilisations ?", "immo_registre"), ("registre des immobilisations", "immo_registre"), ("fixed assets net book value", "immo_registre"), ("الأصول الثابتة", "immo_registre"),
        ("Dotations aux amortissements de cette année", "immo_dotations"), ("amortissements du mois dernier", "immo_dotations"), ("depreciation this year", "immo_dotations"), ("مخصصات الإهلاك", "immo_dotations"),
        ("Quels véhicules sont disponibles ?", "parc_vehicules"), ("Quels véhicules sont en panne ?", "parc_vehicules"), ("fiche du véhicule 215 TU 4587", "parc_vehicules"), ("fleet status", "parc_vehicules"), ("السيارات المتوفرة", "parc_vehicules"),
        ("Quelles assurances et vignettes sont à renouveler ?", "parc_echeances"), ("visites techniques à faire", "parc_echeances"), ("permis de conduire expirés", "parc_echeances"), ("vehicle insurance renewals", "parc_echeances"), ("رخصة السياقة", "parc_echeances"),
        ("Consommation de carburant de ce mois", "parc_carburant"), ("combien de gasoil ce mois", "parc_carburant"), ("fuel consumption last month", "parc_carburant"), ("استهلاك الوقود", "parc_carburant"),
        ("Coût du parc automobile cette année", "parc_couts"), ("coût au km des véhicules", "parc_couts"), ("fleet costs this year", "parc_couts"), ("تكلفة الأسطول", "parc_couts"),
        ("Quels sinistres sont en cours ?", "parc_sinistres"), ("accidents de voiture cette année", "parc_sinistres"), ("insurance claims", "parc_sinistres"), ("حوادث السيارات", "parc_sinistres"),
        ("Quelles demandes de véhicules sont à traiter ?", "parc_reservations"), ("réservations de véhicules", "parc_reservations"), ("vehicle bookings", "parc_reservations"), ("حجوزات السيارات", "parc_reservations"),
        ("Quelles commandes clients sont à livrer ?", "commandes_clients"), ("commandes clients en cours", "commandes_clients"), ("open sales orders", "commandes_clients"), ("طلبيات العملاء", "commandes_clients"),
        ("Quels bons de livraison ne sont pas encore facturés ?", "livraisons"), ("livraisons du mois", "livraisons"), ("delivery notes this month", "livraisons"), ("وصولات التسليم", "livraisons"),
        ("Quels inventaires sont en cours ?", "inventaires"), ("écarts d'inventaire de l'année", "inventaires"), ("stock count", "inventaires"), ("الجرد", "inventaires"),
        ("Quelles demandes de transfert sont à traiter ?", "demandes_transfert"), ("transfer requests", "demandes_transfert"), ("طلبات التحويل", "demandes_transfert"),
        ("Total des retenues à la source de ce mois ?", "retenues_source"), ("certificats de retenue non déclarés", "retenues_source"), ("withholding tax this month", "retenues_source"), ("الخصم من المورد", "retenues_source"),
        ("Quels ordres de paiement sont à payer ?", "ordres_paiement"), ("payment orders", "ordres_paiement"), ("أوامر الدفع", "ordres_paiement"),
        ("Combien d'écritures sont en brouillard ?", "compta_a_valider"), ("pièces à comptabiliser", "compta_a_valider"), ("draft entries", "compta_a_valider"), ("القيود المسودة", "compta_a_valider"),
        ("Balance générale de cette année", "balance_comptable"), ("trial balance", "balance_comptable"), ("ميزان المراجعة", "balance_comptable"),
        ("Solde du compte comptable 512", "solde_compte"), ("grand livre du compte 411", "solde_compte"), ("general ledger 401", "solde_compte"), ("دفتر الأستاذ", "solde_compte"),
        ("Quels comptes auxiliaires ne sont pas soldés ?", "comptes_auxiliaires"), ("balance auxiliaire", "comptes_auxiliaires"), ("subsidiary accounts", "comptes_auxiliaires"), ("الحسابات الفرعية", "comptes_auxiliaires"),
        ("Quelles situations de travaux sont à facturer ?", "situations_btp"), ("décomptes du chantier", "situations_btp"), ("progress billing", "situations_btp"), ("المستخلصات", "situations_btp"),
        ("Quels clients sont bloqués ?", "tiers_bloques"), ("tiers inactifs", "tiers_bloques"), ("blocked customers", "tiers_bloques"), ("Which customers are blocked?", "tiers_bloques"), ("which items are inactive?", "articles_inactifs"), ("العملاء المحظورون", "tiers_bloques"),
        ("Quels articles sont inactifs ?", "articles_inactifs"), ("produits inactifs", "articles_inactifs"), ("inactive items", "articles_inactifs"), ("الأصناف غير النشطة", "articles_inactifs"),
    })
        Eq(outil, O(q), $"Assistant : « {q} »");
    // Économie de jetons : liste d'outils envoyée à l'IA réduite aux pistes locales, sinon descriptions courtes
    var tous = AssistantRouteur.Catalogue.Where(i => i.Module != "").ToList();
    var pistes = AssistantRouteur.OutilsPourIa("situation maintenance et alarmes des machines", tous);
    Eq(true, pistes.Count is >= 2 and <= 12 && pistes.Any(i => i.Outil == "gmao_alarmes"), "Assistant IA : seulement les pistes locales envoyées");
    var aucune = AssistantRouteur.OutilsPourIa("raconte une blague", tous);
    Eq(tous.Count, aucune.Count, "Assistant IA : sans piste, tous les outils");
    Eq(true, aucune.Sum(i => i.Description.Length) < tous.Sum(i => i.Description.Length) * 0.75, "Assistant IA : descriptions courtes (−25 % au moins)");
    Eq("Ordres de travail de maintenance ouverts", AssistantRouteur.DescriptionCourte("Ordres de travail de maintenance ouverts : en retard, urgents"), "Assistant IA : description courte");
    var mDernier = AssistantRouteur.Analyser("CA du mois dernier", auj);
    Eq((new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), (mDernier.Du, mDernier.Au), "Assistant : mois dernier");
    var mars = AssistantRouteur.Analyser("ventes de mars 2025", auj);
    Eq((new DateOnly(2025, 3, 1), new DateOnly(2025, 3, 31)), (mars.Du, mars.Au), "Assistant : mois nommé et année");
    var t2 = AssistantRouteur.Analyser("achats T2", auj);
    Eq((new DateOnly(2026, 4, 1), new DateOnly(2026, 6, 30)), (t2.Du, t2.Au), "Assistant : trimestre");
    Eq("dupont", AssistantRouteur.Analyser("Situation du client Dupont ce mois", auj).Recherche, "Assistant : entité extraite sans la période");
    Eq("biat", AssistantRouteur.Analyser("solde de la banque BIAT", auj).Recherche, "Assistant : banque recherchée");
    Eq("dupont", AssistantRouteur.Analyser("compte courant du client Dupont", auj).Recherche, "Assistant : client du compte courant");
    Eq("ciment", AssistantRouteur.Analyser("Quel est le stock de l'article ciment ?", auj).Recherche, "Assistant : article extrait");
    Eq("215 tu 4587", AssistantRouteur.Analyser("fiche du véhicule 215 TU 4587", auj).Recherche, "Assistant : immatriculation extraite");
    Eq("512", AssistantRouteur.Analyser("Solde du compte comptable 512", auj).Recherche, "Assistant : compte comptable extrait");
    Eq("411", AssistantRouteur.Analyser("grand livre du compte 411", auj).Recherche, "Assistant : compte du grand livre extrait");
    Eq(null, AssistantRouteur.Analyser("raconte une blague", auj).Outil, "Assistant : question hors ERP non routée");
    Eq(true, AssistantRouteur.Suite(AssistantRouteur.Analyser("et le mois dernier ?", auj)), "Assistant : question de suite (période seule)");
    Eq(false, AssistantRouteur.Suite(AssistantRouteur.Analyser("raconte une blague", auj)), "Assistant : pas de suite sans période ni entité");
    Eq(AssistantRouteur.Analyser("CA de ce mois", auj).Cle, AssistantRouteur.Analyser("CA du mois dernier", auj).Cle, "Assistant : clé indépendante de la période");
}

// ---- Comptabilité générale
foreach (var pays in new[] { "TN", "JO" })
{
    var plan = PlansComptables.Pour(pays);
    var codes = plan.Select(c => c.Code).ToList();
    Eq(codes.Count, codes.Distinct().Count(), $"Plan {pays} : codes uniques");
    Eq(true, plan.All(c => c.Code.Length == 1 || codes.Contains(c.Code[..1])), $"Plan {pays} : chaque compte sous une classe");
    var pc = PlansComptables.Parametres(pays);
    foreach (var prop in typeof(ParametresComptables).GetProperties().Where(x => x.PropertyType == typeof(string) && x.Name != nameof(ParametresComptables.Plan)))
    {
        var v = (string)prop.GetValue(pc)!;
        Eq(true, codes.Contains(v), $"Plan {pays} : compte {prop.Name} ({v}) présent");
        Eq(false, PlansComptables.EstTitre(v, codes), $"Plan {pays} : compte {prop.Name} ({v}) imputable");
    }
    Eq(true, plan.Where(c => c.Code.StartsWith("6") || c.Code.StartsWith("7")).All(c => pays == "JO" || c.Nature is NatureCompte.Charge or NatureCompte.Produit), $"Plan {pays} : classes 6 et 7 de gestion");
}
Eq("JO", PlansComptables.Parametres("jo").Plan, "Plan jordanien choisi par le pays");
Eq("411", PlansComptables.Parametres("TN").Clients, "Plan tunisien par défaut : clients 411");
{
    LigneEcriture L(decimal d, decimal c) => new() { CompteCode = "411", Debit = d, Credit = c };
    Eq(null, ComptaCalculs.Erreur([L(10, 0), L(0, 10)]), "Écriture équilibrée acceptée");
    Eq(true, ComptaCalculs.Erreur([L(10, 0), L(0, 9)])!.Contains("déséquilibrée"), "Écriture déséquilibrée refusée");
    Eq(true, ComptaCalculs.Erreur([L(10, 0)]) != null, "Écriture d'une seule ligne refusée");
    Eq(true, ComptaCalculs.Erreur([L(10, 10), L(0, 0)]) != null, "Ligne débit et crédit refusée");
    Eq(true, ComptaCalculs.Erreur([L(1.0005m, 0), L(0, 1.0005m)]) != null, "Plus de trois décimales refusé");
    var l = new List<LigneEcriture>();
    ComptaCalculs.Ajouter(l, "411", 119m, "F1"); ComptaCalculs.Ajouter(l, "707", -100m, "F1"); ComptaCalculs.Ajouter(l, "43671", -19m, "F1"); ComptaCalculs.Ajouter(l, "437", 0m, "F1");
    Eq(3, l.Count, "Ajouter ignore les montants nuls");
    Eq(100m, l.Single(x => x.CompteCode == "707").Credit, "Montant négatif au crédit");
    ComptaCalculs.Ajouter(l, "707", -1m, "F1");
    var g = ComptaCalculs.Regrouper(l);
    Eq(101m, g.Single(x => x.CompteCode == "707").Credit, "Regroupement par compte et sens");
    Eq("411", g[0].CompteCode, "Débits en premier");
    var r = ComptaCalculs.Repartir(100m, new Dictionary<string, decimal> { ["707"] = 1, ["705"] = 1, ["706"] = 1 });
    Eq(100m, r.Values.Sum(), "Répartition sans écart d'arrondi");
    Eq(5m, ComptaCalculs.SoldeNaturel(NatureCompte.Passif, 5, 10), "Solde naturel d'un passif créditeur");
}

// ---- Réouverture de la dernière pièce : le numéro revient à la séquence
{
    var sq = new Sequence { Code = "FAC", Prefixe = "FA", Format = "{P}{AAAA}-{N:5}" };
    var d1 = new DateOnly(2026, 12, 1);
    var n1 = sq.Reserver(d1); var n2 = sq.Reserver(d1);
    Eq(false, sq.Liberer(n1, d1), "Réouverture refusée : la facture n'est pas la dernière");
    Eq(true, sq.Liberer(n2, d1), "Réouverture de la dernière facture : numéro rendu");
    Eq(n2, sq.Reserver(d1), "Revalidation : même numéro, sans trou");
    Eq(false, sq.Liberer(n2, new DateOnly(2027, 1, 2)), "Réouverture refusée sur une autre année");
    Eq(false, sq.Liberer(null, d1), "Réouverture refusée sans numéro");
}

// ---- Affectation des comptes : héritage par famille, contrôle de nature
{
    var fam = new Dictionary<int, (int? Parent, string? Compte)> { [1] = (null, "7071"), [2] = (1, null), [3] = (2, " 7072 "), [4] = (5, null), [5] = (4, null) };
    Eq("7071", ComptaCalculs.Herite(2, fam), "Sous-famille : compte hérité du parent");
    Eq("7072", ComptaCalculs.Herite(3, fam), "Famille : son propre compte");
    Eq(null, ComptaCalculs.Herite(4, fam), "Familles en boucle : pas de blocage");
    Eq(null, ComptaCalculs.Herite(null, fam), "Article sans famille : compte par défaut");
    var planTn = PlansComptables.Tunisie.Select(c => new CompteComptable { Code = c.Code, Nature = c.Nature, Rubrique = c.Rubrique }).ToList();
    Eq(null, ComptaCalculs.ErreurAffectation("7073", planTn, "Vente", NatureCompte.Produit), "Sous-compte de 707 accepté en vente");
    Eq(true, ComptaCalculs.ErreurAffectation("607", planTn, "Vente", NatureCompte.Produit) != null, "Compte de charge refusé en vente");
    Eq(true, ComptaCalculs.ErreurAffectation("9999", planTn, "Vente", NatureCompte.Produit) != null || planTn.Any(c => c.Code == "9"), "Compte hors plan refusé");
    Eq(null, ComptaCalculs.ErreurAffectation("4110012", planTn, "Client", NatureCompte.Actif, NatureCompte.Passif), "Compte individuel client accepté");
}

// ---- Coûts unitaires : 6 décimales, pas de dérive d'un millime
Eq(75m, Montant.Cout(74.9999996m), "Coût : résidu d'arrondi ramené à 75");
Eq(75m, Montant.Cout(75.000001m), "Coût : résidu d'un millionième ramené au millime");
Eq(75.0004m, Montant.Cout(75.0004m), "Coût : fraction réelle conservée");
Eq(75m, StockCalculs.NouveauCmup(1, 100, 2, 62.5m), "CMUP exact : 1 × 100 + 2 × 62,5 = 75");
{
    // 100 DT pour 3 unités (33,333333…), puis 3 unités à 116,666667 : la moyenne vaut 75, sans millime parasite
    var c1 = StockCalculs.NouveauCmup(0, 0, 3, 100m / 3);
    Eq(75m, StockCalculs.NouveauCmup(3, c1, 3, 350m / 3 - 0.0000003m), "CMUP sans dérive après des coûts fractionnaires");
    // Entrées successives au même coût : le CMUP reste 75
    var c = 75m;
    for (var i = 1; i <= 50; i++) c = StockCalculs.NouveauCmup(i * 7 % 13 + 1, c, i % 5 + 1, 75m);
    Eq(75m, c, "CMUP stable sur 50 entrées au même coût");
}
// ---- Assistant : langue de la réponse et traduction des textes du serveur
{
    Eq("ar", Traduction.Detecter("ما هو رقم المعاملات", "fr"), "Langue : question en arabe");
    Eq("en", Traduction.Detecter("list of employees", "fr"), "Langue : question en anglais");
    Eq("fr", Traduction.Detecter("liste des employés", "en"), "Langue : question en français");
    Eq("en", Traduction.Detecter("ok", "en"), "Langue : question neutre → langue de l'interface");
    Traduction.Langue = "en";
    var nb = 3; var d = new DateOnly(2026, 12, 3);
    Eq("3 active employee(s); 0 contract(s) ending within 60 days.", Traduction.F($"{nb} employé(s) actif(s) ; {0} contrat(s) arrivent à échéance dans les 60 jours."), "Traduction : gabarit interpolé");
    Eq("as of 03/12/2026", Traduction.F($"au {d:dd/MM/yyyy}"), "Traduction : format de date conservé");
    Eq(" (blocked)", Traduction.T(" (bloqué)"), "Traduction : espaces de bord conservés");
    Eq("Inconnu", Traduction.T("Inconnu"), "Traduction : texte absent laissé en français");
    Traduction.Langue = "fr";
    Eq("3 employé(s) actif(s).", Traduction.F($"{nb} employé(s) actif(s)."), "Traduction : français inchangé");
    // Toutes les questions d'exemple et descriptions du catalogue sont traduites
    foreach (var l in new[] { "en", "ar" })
    {
        var dico = Traduction.Dictionnaire(l);
        var manquants = AssistantRouteur.Catalogue.SelectMany(i => new[] { i.Description, i.Exemple }).Select(Traduction.Normaliser).Where(x => !dico.ContainsKey(x)).ToList();
        Eq(0, manquants.Count, $"Assistant : catalogue traduit en {l}" + (manquants.Count > 0 ? " (manque : " + manquants[0] + ")" : ""));
        var mal = dico.Where(x => System.Text.RegularExpressions.Regex.Matches(x.Key, @"\{\d+\}").Count != System.Text.RegularExpressions.Regex.Matches(x.Value, @"\{\d+\}").Count).Select(x => x.Key).ToList();
        Eq(0, mal.Count, $"Assistant : emplacements {{n}} conservés en {l}" + (mal.Count > 0 ? " (" + mal[0] + ")" : ""));
    }
}
// ---- Contrats : modèles, variables, calendrier
{
    foreach (var pays in new[] { "TN", "JO" })
    {
        var clauses = ContratsTypes.Clauses(pays);
        var inconnues = clauses.SelectMany(c => RedactionContrat.Inconnues(c.Texte + " " + c.Titre))
            .Concat(ContratsTypes.Modeles().SelectMany(m => RedactionContrat.Inconnues(m.Preambule))).Distinct().ToList();
        Eq(0, inconnues.Count, $"Contrats {pays} : variables des modèles connues" + (inconnues.Count > 0 ? " (" + inconnues[0] + ")" : ""));
        var absentes = ContratsTypes.Modeles().SelectMany(m => m.Clauses).Where(c => clauses.All(x => x.Code != c)).Distinct().ToList();
        Eq(0, absentes.Count, $"Contrats {pays} : clauses des modèles présentes" + (absentes.Count > 0 ? " (" + absentes[0] + ")" : ""));
        Eq(clauses.Count, clauses.Select(c => c.Code).Distinct().Count(), $"Contrats {pays} : codes de clauses uniques");
    }
    Eq(0, ContratsTypes.Categories().Count(c => ContratsTypes.Modeles().All(m => m.Code != c.Modele)), "Contrats : modèle de chaque catégorie présent");
    var manquantes = new List<string>();
    var t = RedactionContrat.Fusionner("Entre {{tiers.raison_sociale}} et {{societe.capital}}.", new Dictionary<string, string?> { ["tiers.raison_sociale"] = "ACME" }, manquantes);
    Eq("Entre ACME et " + RedactionContrat.Blanc + ".", t, "Contrats : fusion, blanc pour une donnée manquante");
    Eq(1, manquantes.Count, "Contrats : variable manquante signalée");
    Eq(new DateOnly(2026, 12, 31), RedactionContrat.Echeance(new DateOnly(2026, 1, 1), 12), "Contrats : échéance d'un contrat d'un an");
    Eq((new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31)), RedactionContrat.Periode(new DateOnly(2026, 1, 1), PeriodiciteContrat.Trimestrielle, null), "Contrats : période trimestrielle");
    Eq((new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 15)), RedactionContrat.Periode(new DateOnly(2026, 10, 1), PeriodiciteContrat.Trimestrielle, new DateOnly(2026, 11, 15)), "Contrats : période bornée par l'échéance");
    Eq<DateOnly?>(null, RedactionContrat.Suivante(new DateOnly(2026, 12, 1), PeriodiciteContrat.Mensuelle, new DateOnly(2026, 12, 31)), "Contrats : plus de période après l'échéance");
    Eq(new DateOnly(2026, 11, 1), RedactionContrat.LimitePreavis(new DateOnly(2026, 12, 31), 60), "Contrats : date limite de préavis");
    Eq("une durée de vingt-quatre (24) mois".Replace("vingt-quatre (24) mois", "deux (2) ans"), RedactionContrat.TexteDuree(24), "Contrats : durée en années");
}
// ---- Communication : modèles, téléphones, SMS, emails, MIME, demandes à l'assistant
{
    var types = MessagesTypes.Tous();
    var inconnues = types.SelectMany(m => Messagerie.Inconnues(m.Corps + " " + m.Sujet)).Distinct().ToList();
    Eq(0, inconnues.Count, "Communication : variables des modèles connues" + (inconnues.Count > 0 ? " (" + inconnues[0] + ")" : ""));
    Eq(types.Count, types.Select(m => m.Code).Distinct().Count(), "Communication : codes de modèles uniques");
    foreach (var l in new[] { "fr", "en", "ar" })
        Eq(types.Count(m => m.Langue == "fr"), types.Count(m => m.Langue == l), $"Communication : mêmes modèles en {l}");
    Eq(0, types.Count(m => m.Canal == CanalMessage.Email && string.IsNullOrWhiteSpace(m.Sujet)), "Communication : objet de chaque modèle d'email");
    Eq("+21698123456", Messagerie.Telephone("98 123 456", "216"), "Communication : mobile tunisien local");
    Eq("+21698123456", Messagerie.Telephone("0021698123456", "216"), "Communication : préfixe 00");
    Eq("+21698123456", Messagerie.Telephone("216 98-123-456", "216"), "Communication : indicatif sans +");
    Eq("+962791234567", Messagerie.Telephone("079 123 4567", "962"), "Communication : mobile jordanien, 0 national retiré");
    Eq("+33612345678", Messagerie.Telephone("+33 6 12 34 56 78", "216"), "Communication : numéro international conservé");
    Eq<string?>(null, Messagerie.Telephone("12-34", "216"), "Communication : numéro trop court refusé");
    var (ok, ko) = Messagerie.Telephones("98123456; abc, 0021698123456", "216");
    Eq(1, ok.Count, "Communication : numéros en double fusionnés"); Eq(1, ko.Count, "Communication : numéro invalide isolé");
    Eq((false, 160, 1), Messagerie.Sms(new string('a', 160)), "Communication : SMS GSM de 160 caractères");
    Eq((false, 161, 2), Messagerie.Sms(new string('a', 161)), "Communication : SMS GSM concaténé");
    Eq((false, 2, 1), Messagerie.Sms("€"), "Communication : caractère GSM étendu compté double");
    Eq((true, 71, 2), Messagerie.Sms(new string('ب', 71)), "Communication : SMS arabe en Unicode (70/67)");
    Eq(true, Messagerie.EmailValide("compta@client.com.tn"), "Communication : email valide");
    Eq(false, Messagerie.EmailValide("compta@client"), "Communication : email sans domaine refusé");
    var fusion = Messagerie.Fusionner("Bonjour {{tiers.contact}}, facture {{document.numero}} .", new Dictionary<string, string?> { ["document.numero"] = "FA26-0001" });
    Eq("Bonjour, facture FA26-0001.", fusion, "Communication : variable vide sans espace orphelin");
    Eq("{\"to\": \"+216\", \"message\": \"Il a dit \\\"ok\\\"\\nmerci\"}",
        Messagerie.CorpsApi("{\"to\": \"{{telephone}}\", \"message\": \"{{message}}\"}", "+216", "Il a dit \"ok\"\nmerci", null, null, "json"), "Communication : corps JSON échappé");
    Eq("to=%2B21698123456&text=a%20b", Messagerie.CorpsApi("to={{telephone}}&text={{message}}", "+21698123456", "a b", null, null, "form"), "Communication : corps de formulaire encodé");
    Eq(1, Messagerie.Entetes("Authorization: Bearer {{cle}}\nmauvaise ligne", "K1").Count, "Communication : en-têtes de l'API SMS");
    var mime = Messagerie.Mime("a@b.tn", "Société é", ["c@d.tn"], null, null, "Facture n° 1", "Texte", "<p>Texte</p>",
        [new PieceMime("f.pdf", "application/pdf", [1, 2, 3])], "id@b.tn", new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.FromHours(1)));
    Eq(true, mime.Contains("Subject: =?UTF-8?B?") && mime.Contains("multipart/mixed") && mime.Contains("Date: Sat, 05 Dec 2026 10:00:00 +0100"), "Communication : email MIME");
    Eq(false, mime.Contains("\n") && mime.Replace("\r\n", "").Contains('\n'), "Communication : lignes MIME en CRLF");
    Eq("..ligne\r\nok", Messagerie.PointsSmtp(".ligne\r\nok"), "Communication : point en début de ligne doublé (SMTP)");
    var d1 = Messagerie.Demande("Envoie un rappel de paiement par SMS à Clinique El Amen");
    Eq((CanalMessage?)CanalMessage.Sms, d1?.Canal, "Communication : demande SMS reconnue");
    Eq(ObjetMessage.RappelPaiement, d1?.Objet, "Communication : objet rappel de paiement");
    Eq(ObjetMessage.Devis, Messagerie.Demande("Send the quotation by email to ACME")?.Objet, "Communication : demande en anglais");
    Eq(ObjetMessage.Facture, Messagerie.Demande("أرسل الفاتورة عبر البريد إلى شركة الأمل")?.Objet, "Communication : demande en arabe");
    Eq("FA2026-00012", Messagerie.Demande("prépare un mail pour la facture FA2026-00012")?.Numero, "Communication : numéro de pièce cité");
    Eq(true, Messagerie.Demande("Combien de relances ce mois ?") == null, "Communication : question sur les données non prise pour une demande");
    Eq(true, Messagerie.Demande("Quel est le CA du mois ?") == null, "Communication : question ordinaire ignorée");
    Eq(true, Messagerie.Correspondance("envoie un sms a clinique el amen", "Clinique El Amen SARL") > 0, "Communication : tiers reconnu dans la demande");
    Eq(0, Messagerie.Correspondance("envoie un sms a clinique el amen", "Polyclinique Les Oliviers"), "Communication : autre tiers non retenu");
}
// ---- Assistant : création de tiers en langage naturel
{
    var d = CreationTiers.Analyser("creer un nouveau client oxypro tunisie mf 1234183D/B/M/000 contact wadii Abid mobile 94460077 email wadii@oxypro.tn ste SARL retenue a la rourece de 1.5% active");
    Eq(true, d?.Client, "Création tiers : client reconnu (faute « creer »)");
    Eq("Oxypro Tunisie", d?.Nom, "Création tiers : nom");
    Eq("1234183D/B/M/000", d?.MatriculeFiscal, "Création tiers : matricule fiscal");
    Eq("Wadii Abid", d?.Contact, "Création tiers : contact");
    Eq("94460077", d?.Mobile, "Création tiers : mobile");
    Eq("wadii@oxypro.tn", d?.Email, "Création tiers : email");
    Eq("SARL", d?.FormeJuridique, "Création tiers : forme juridique");
    Eq((decimal?)1.5m, d?.RetenuePct, "Création tiers : retenue à la source");
    Eq(true, d?.Actif, "Création tiers : actif");
    var f = CreationTiers.Analyser("crrer fournisseur MedSupply SARL, mf 1234567A/A/M/000, tel 71 000 000, adresse rue de Marseille, ville Tunis");
    Eq(true, f?.Fournisseur, "Création tiers : fournisseur (faute « crrer »)");
    Eq("MedSupply", f?.Nom, "Création tiers : nom sans la forme juridique");
    Eq("71000000", f?.Telephone, "Création tiers : téléphone");
    Eq("Tunis", f?.Ville, "Création tiers : ville");
    Eq("rue de Marseille", f?.Adresse, "Création tiers : adresse");
    Eq(true, CreationTiers.Analyser("add a new customer ACME Ltd email info@acme.com")?.Client, "Création tiers : anglais");
    Eq(true, CreationTiers.Analyser("Quels clients ont été créés ce mois ?") == null, "Création tiers : question non prise pour une demande");
    Eq(true, CreationTiers.Analyser("Fiche tiers Oxypro") == null, "Création tiers : consultation ignorée");
    Eq(true, CreationTiers.EstConfirmation("crrer"), "Création tiers : confirmation « crrer »");
    Eq(false, CreationTiers.EstConfirmation("Quelles factures sont impayées ?"), "Création tiers : question ordinaire non prise pour une confirmation");
}
// ───────────── GMAO (EN 13306, ISO 14224, EN 15341) ─────────────
{
    // Échéances calendaires et au compteur
    Eq(new DateOnly(2027, 2, 28), GmaoCalculs.Ajouter(new DateOnly(2027, 1, 31), PeriodiciteMaintenance.Mois, 1), "GMAO : +1 mois depuis le 31 janvier → fin février");
    Eq(new DateOnly(2027, 1, 22), GmaoCalculs.Ajouter(new DateOnly(2027, 1, 1), PeriodiciteMaintenance.Semaines, 3), "GMAO : +3 semaines");
    Eq(new DateOnly(2028, 1, 1), GmaoCalculs.Ajouter(new DateOnly(2027, 1, 1), PeriodiciteMaintenance.Annees, 1), "GMAO : +1 an");
    var planCal = new PlanMaintenance { Periodicite = PeriodiciteMaintenance.Mois, Intervalle = 3, Anticipation = 7 };
    GmaoCalculs.Replanifier(planCal, new DateOnly(2027, 3, 10), null);
    Eq((DateOnly?)new DateOnly(2027, 6, 10), planCal.ProchaineDate, "GMAO : plan trimestriel replanifié depuis la réalisation");
    Eq(false, GmaoCalculs.AGenerer(planCal, new DateOnly(2027, 6, 2), 0), "GMAO : pas d'ordre 8 jours avant l'échéance (anticipation 7)");
    Eq(true, GmaoCalculs.AGenerer(planCal, new DateOnly(2027, 6, 3), 0), "GMAO : ordre généré 7 jours avant l'échéance");
    Eq(false, GmaoCalculs.EnRetard(planCal, new DateOnly(2027, 6, 10), 0), "GMAO : pas en retard le jour de l'échéance");
    Eq(true, GmaoCalculs.EnRetard(planCal, new DateOnly(2027, 6, 11), 0), "GMAO : en retard le lendemain");
    var planCpt = new PlanMaintenance { Periodicite = PeriodiciteMaintenance.Compteur, Intervalle = 500, Anticipation = 50 };
    GmaoCalculs.Replanifier(planCpt, new DateOnly(2027, 1, 1), 1200);
    Eq((decimal?)1700, planCpt.ProchainCompteur, "GMAO : vidange toutes les 500 h → 1 700 h");
    Eq(false, GmaoCalculs.AGenerer(planCpt, new DateOnly(2027, 1, 1), 1649), "GMAO : compteur 1 649 h → pas encore");
    Eq(true, GmaoCalculs.AGenerer(planCpt, new DateOnly(2027, 1, 1), 1650), "GMAO : compteur 1 650 h → ordre (anticipation 50 h)");
    Eq(false, GmaoCalculs.AGenerer(new PlanMaintenance { Actif = false, Periodicite = PeriodiciteMaintenance.Jours, Intervalle = 1, ProchaineDate = new DateOnly(2020, 1, 1) },
        new DateOnly(2027, 1, 1), 0), "GMAO : plan inactif ignoré");

    // Transitions d'état d'un ordre de travail
    Eq(true, GmaoCalculs.TransitionPermise(StatutOrdreTravail.Planifie, StatutOrdreTravail.EnCours), "GMAO : planifié → en cours");
    Eq(false, GmaoCalculs.TransitionPermise(StatutOrdreTravail.Planifie, StatutOrdreTravail.Cloture), "GMAO : pas de clôture sans réalisation");
    Eq(false, GmaoCalculs.TransitionPermise(StatutOrdreTravail.Cloture, StatutOrdreTravail.Annule), "GMAO : ordre clôturé non annulable");
    {
        var fin = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        Eq(true, GmaoCalculs.ValidationRequise("sonia", false), "GMAO : demande d'un utilisateur → validation des travaux requise");
        Eq(false, GmaoCalculs.ValidationRequise("Supervision", true), "GMAO : demande automatique → pas de validation");
        Eq(false, GmaoCalculs.ValidationRequise(null, false), "GMAO : sans demandeur → pas de validation");
        Eq(false, GmaoCalculs.ValidationAcquise(true, null, fin, 0, fin.AddDays(60)), "GMAO : sans délai tacite, la validation du demandeur reste exigée");
        Eq(true, GmaoCalculs.ValidationAcquise(true, fin.AddHours(2), fin, 0, fin.AddHours(3)), "GMAO : travaux validés → clôture possible");
        Eq(false, GmaoCalculs.ValidationAcquise(true, null, fin, 7, fin.AddDays(6)), "GMAO : délai tacite non écoulé");
        Eq(true, GmaoCalculs.ValidationAcquise(true, null, fin, 7, fin.AddDays(7)), "GMAO : validation tacite après le délai");
        Eq(true, GmaoCalculs.ValidationAcquise(false, null, null, 0, fin), "GMAO : ordre préventif → clôture sans validation");
    }
    {
        // Parc automobile
        Eq("123 TU 4567", ParcCalculs.NormaliserImmatriculation(" 123tu4567 "), "Parc : immatriculation tunisienne collée");
        Eq("45 TU 789", ParcCalculs.NormaliserImmatriculation("045 تونس 0789"), "Parc : immatriculation en arabe");
        Eq("RS 123456", ParcCalculs.NormaliserImmatriculation("rs-123456"), "Parc : régime suspendu");
        Eq("12-34567", ParcCalculs.NormaliserImmatriculation("12-34567"), "Parc : autre format conservé");
        Eq(true, ParcCalculs.VinValide("VF1RFB00X56789012"), "Parc : VIN valide");
        Eq(false, ParcCalculs.VinValide("VF1RFB00O56789012"), "Parc : VIN avec O refusé");
        Eq(false, ParcCalculs.VinValide("ABC"), "Parc : VIN trop court");
        var pd0 = new DateTime(2026, 1, 1);
        var pleins = new List<PleinCalcul> { new(pd0, 10000, 40, true), new(pd0.AddDays(5), 10300, 15, false), new(pd0.AddDays(9), 10600, 27, true), new(pd0.AddDays(15), 11000, 30, true) };
        var cs = ParcCalculs.Consommations(pleins);
        Eq(null, cs[0], "Parc : premier plein sans consommation");
        Eq(null, cs[1], "Parc : plein partiel sans consommation");
        Eq(7m, cs[2], "Parc : 42 L sur 600 km = 7 L/100 (plein partiel inclus)");
        Eq(7.5m, cs[3], "Parc : 30 L sur 400 km = 7,5 L/100");
        Eq(7.2m, ParcCalculs.ConsommationMoyenne(pleins), "Parc : consommation moyenne 72 L / 1 000 km");
        var an = ParcCalculs.Anomalies(11000, 10900, 70, 60, 10m, 7m, 25);
        Eq(3, an.Count, "Parc : recul du compteur, réservoir dépassé et surconsommation");
        Eq(0, ParcCalculs.Anomalies(10000, 10500, 35, 60, 7.5m, 7m, 25).Count, "Parc : plein normal sans anomalie");
        var pj = new DateOnly(2026, 6, 1);
        Eq(EtatEcheance.Expiree, ParcCalculs.Etat(pj.AddDays(-1), pj, 30), "Parc : échéance expirée");
        Eq(EtatEcheance.Proche, ParcCalculs.Etat(pj.AddDays(30), pj, 30), "Parc : échéance dans le délai d'alerte");
        Eq(EtatEcheance.Valide, ParcCalculs.Etat(pj.AddDays(31), pj, 30), "Parc : échéance lointaine");
        Eq(true, ParcCalculs.Chevauche(pd0, pd0.AddDays(3), pd0.AddDays(2), null), "Parc : affectations qui se chevauchent");
        Eq(false, ParcCalculs.Chevauche(pd0, pd0.AddDays(3), pd0.AddDays(3), pd0.AddDays(5)), "Parc : périodes bout à bout");
        Eq("C", ParcCalculs.PermisExige(CategorieVehicule.Utilitaire, 5000), "Parc : utilitaire lourd → permis C");
        Eq(true, ParcCalculs.PermisCouvre("B", "B"), "Parc : permis B pour une voiture");
        Eq(true, ParcCalculs.PermisCouvre("C, D", "B"), "Parc : permis C couvre B");
        Eq(false, ParcCalculs.PermisCouvre("B", "C"), "Parc : permis B ne couvre pas un camion");
        Eq(0.25m, ParcCalculs.CoutKm(2500, 10000), "Parc : coût au kilomètre");
    }
    Eq(true, GmaoCalculs.TransitionPermise(StatutOrdreTravail.Termine, StatutOrdreTravail.EnCours), "GMAO : réouverture d'un ordre terminé");

    // Coûts : main d'œuvre + pièces consommées (pas les prévues ni les retournées) + externe
    var ot = new OrdreTravail();
    ot.MainOeuvre.Add(new MainOeuvreOrdreTravail { Heures = 2.5m, TauxHoraire = 18 });
    ot.Pieces.Add(new PieceOrdreTravail { Statut = StatutPieceMaintenance.Consommee, CoutTotal = 120.450m });
    ot.Pieces.Add(new PieceOrdreTravail { Statut = StatutPieceMaintenance.Prevue, CoutTotal = 999 });
    ot.Pieces.Add(new PieceOrdreTravail { Statut = StatutPieceMaintenance.Retournee, CoutTotal = 50 });
    ot.CoutsExternes.Add(new CoutExterneOrdreTravail { MontantHt = 300 });
    GmaoCalculs.Totaliser(ot);
    Eq(45m, ot.CoutMainOeuvre, "GMAO : main d'œuvre 2,5 h × 18");
    Eq(465.450m, ot.CoutTotal, "GMAO : coût total 45 + 120,450 + 300");

    // Indicateurs EN 15341 : 30 jours à 8 h/jour = 240 h requises ; 2 pannes de 24 h et 12 h calendaires → 8 h + 4 h d'exploitation
    var d0 = new DateTime(2027, 4, 1);
    var kpi = GmaoCalculs.Indicateurs([new ArretEquipement(d0.AddDays(3), d0.AddDays(4)), new ArretEquipement(d0.AddDays(10), d0.AddDays(10).AddHours(12)),
        new ArretEquipement(d0.AddDays(20), d0.AddDays(20).AddHours(6), Defaillance: false)], d0, d0.AddDays(30), 8);
    Eq(240m, kpi.HeuresRequises, "GMAO : temps requis 30 j × 8 h");
    Eq(2, kpi.Defaillances, "GMAO : 2 défaillances (l'arrêt préventif ne compte pas)");
    Eq(14m, kpi.HeuresArret, "GMAO : arrêts 36 h + 6 h calendaires → 14 h d'exploitation");
    Eq((decimal?)113m, kpi.Mtbf, "GMAO : MTBF = (240 − 14) / 2");
    Eq((decimal?)6m, kpi.Mttr, "GMAO : MTTR = 12 h d'arrêt sur panne / 2");
    Eq(94.17m, kpi.Disponibilite, "GMAO : disponibilité 226 / 240");
    var sansPanne = GmaoCalculs.Indicateurs([], d0, d0.AddDays(10), 24, 3);
    Eq(720m, sansPanne.HeuresRequises, "GMAO : parc de 3 équipements en 24/24");
    Eq((decimal?)null, sansPanne.Mtbf, "GMAO : MTBF non défini sans défaillance");
    Eq(100m, sansPanne.Disponibilite, "GMAO : disponibilité 100 % sans arrêt");
    var enCours = GmaoCalculs.Indicateurs([new ArretEquipement(d0.AddDays(-2), null)], d0, d0.AddDays(1), 24);
    Eq(24m, enCours.HeuresArret, "GMAO : arrêt commencé avant et non terminé, borné à la période");
}

// Supervision des équipements connectés
{
    var v = SupervisionCalculs.Variables("{\"code\":\"E104\",\"niveau\":\"panne\",\"donnees\":{\"temperature\":92.5,\"ok\":false},\"capteurs\":[{\"t\":40}]}");
    Eq("E104", v["code"], "Supervision : champ JSON");
    Eq("92.5", v["DONNEES.temperature"], "Supervision : champ imbriqué, nom insensible à la casse");
    Eq("false", v["donnees.ok"], "Supervision : booléen");
    Eq("40", v["capteurs[0].t"], "Supervision : tableau");
    Eq("Défaut pompe", SupervisionCalculs.Variables("Défaut pompe")["message"], "Supervision : texte brut dans message");
    Eq(true, SupervisionCalculs.Evaluer(OperateurRegle.Superieur, "92.5", "90"), "Supervision : 92,5 > 90");
    Eq(false, SupervisionCalculs.Evaluer(OperateurRegle.Superieur, "85", "90"), "Supervision : 85 > 90 faux");
    Eq(true, SupervisionCalculs.Evaluer(OperateurRegle.SuperieurOuEgal, "90,0", "90"), "Supervision : virgule décimale");
    Eq(true, SupervisionCalculs.Evaluer(OperateurRegle.Egal, "true", "1"), "Supervision : vrai = 1");
    Eq(true, SupervisionCalculs.Evaluer(OperateurRegle.Egal, "FAULT", "fault"), "Supervision : égalité de texte sans casse");
    Eq(true, SupervisionCalculs.Evaluer(OperateurRegle.Different, "RUN", "STOP"), "Supervision : différent");
    Eq(false, SupervisionCalculs.Evaluer(OperateurRegle.Superieur, null, "90"), "Supervision : variable absente");
    Eq(false, SupervisionCalculs.Evaluer(OperateurRegle.Inferieur, "abc", "3"), "Supervision : seuil numérique sur du texte");
    Eq(true, SupervisionCalculs.Evaluer(OperateurRegle.Contient, "Toner low on tray 2", "toner low"), "Supervision : contient");
    Eq(true, SupervisionCalculs.Evaluer(OperateurRegle.Expression, "UPS on battery, 12 min left", "on battery|overload"), "Supervision : expression");
    Eq(NiveauAlarme.Panne, SupervisionCalculs.Niveau("Critical", out _), "Supervision : critical = panne");
    Eq(NiveauAlarme.Avertissement, SupervisionCalculs.Niveau("warning", out _), "Supervision : warning = avertissement");
    SupervisionCalculs.Niveau("cleared", out var retour);
    Eq(true, retour, "Supervision : cleared = retour à la normale");
    Eq(PrioriteMaintenance.Urgente, SupervisionCalculs.PrioriteParDefaut(NiveauAlarme.Panne, CriticiteEquipement.A), "Supervision : panne sur équipement critique A = urgente");

    var s1 = SupervisionCalculs.AnalyserSyslog("<34>Oct 11 22:14:15 onduleur1 upsd[321]: UPS on battery");
    Eq(2, s1.Severite, "Syslog 3164 : gravité");
    Eq("onduleur1", s1.Hote, "Syslog 3164 : hôte");
    Eq("upsd", s1.Programme, "Syslog 3164 : programme");
    Eq("UPS on battery", s1.Message, "Syslog 3164 : message");
    var s2 = SupervisionCalculs.AnalyserSyslog("<165>1 2026-12-13T10:00:00.000Z imprimante2 spooler 77 ID47 [exampleSDID@32473 iut=\"3\"] Paper jam");
    Eq(5, s2.Severite, "Syslog 5424 : gravité");
    Eq("imprimante2", s2.Hote, "Syslog 5424 : hôte");
    Eq("Paper jam", s2.Message, "Syslog 5424 : message");
    Eq(NiveauAlarme.Avertissement, SupervisionCalculs.NiveauSyslog(4), "Syslog : warning");
    Eq(NiveauAlarme.Information, SupervisionCalculs.NiveauSyslog(6), "Syslog : info");

    Eq(true, SupervisionCalculs.SujetCorrespond("usine/+/alarmes/#", "usine/presse1/alarmes/moteur/temp"), "MQTT : jokers + et #");
    Eq(false, SupervisionCalculs.SujetCorrespond("usine/+/alarmes", "usine/presse1/etat"), "MQTT : sujet différent");

    var hr = SupervisionCalculs.AnalyserAdresseModbus("hr:100")!;
    Eq((byte)3, hr.Fonction, "Modbus : registre de maintien = fonction 3");
    Eq("000100000006010300640001", Convert.ToHexString(SupervisionCalculs.TrameLectureModbus(1, 1, hr)), "Modbus : trame de lecture");
    Eq("1234", SupervisionCalculs.DecoderReponseModbus(Convert.FromHexString("00010000000501030204D2"), hr), "Modbus : registre 16 bits");
    Eq("-2", SupervisionCalculs.DecoderReponseModbus(Convert.FromHexString("00010000000501030" + "2FFFE"), SupervisionCalculs.AnalyserAdresseModbus("hr:0:s")!), "Modbus : entier signé");
    Eq("1.5", SupervisionCalculs.DecoderReponseModbus(Convert.FromHexString("000100000007010404" + "3FC00000"), SupervisionCalculs.AnalyserAdresseModbus("ir:4:f")!), "Modbus : réel 32 bits");
    Eq("1", SupervisionCalculs.DecoderReponseModbus(Convert.FromHexString("00010000000401010101"), SupervisionCalculs.AnalyserAdresseModbus("co:7")!), "Modbus : bobine");
    var exc = "";
    try { SupervisionCalculs.DecoderReponseModbus(Convert.FromHexString("000100000003018302"), hr); } catch (FormatException e) { exc = e.Message; }
    Eq(true, exc.Contains("adresse invalide"), "Modbus : exception 2 expliquée");
    Eq(null, SupervisionCalculs.AnalyserAdresseModbus("temperature"), "Modbus : variable non Modbus refusée");
    Eq("C001", Convert.ToHexString(SupervisionCalculs.LongueurMqtt(192)), "MQTT : longueur variable");
}

// Immobilisations : amortissements (NCT 5 / IAS 16), dépréciation (IAS 36), sortie
{
    var vide = new List<AjustementAmortissement>();
    var lin = new ParametresAmortissement(MethodeAmortissement.Lineaire, new DateOnly(2026, 1, 1), 12000, 0, 60, null, vide);
    Eq(12000m, ImmoCalculs.Cumul(lin, new DateOnly(2030, 12, 31)), "Immo linéaire : amorti en totalité à la fin");
    Eq(new DateOnly(2030, 12, 31), ImmoCalculs.FinPrevue(lin), "Immo linéaire : fin d'utilité");
    Eq(Math.Round(12000m * 365 / 1826, 3), ImmoCalculs.Cumul(lin, new DateOnly(2026, 12, 31)), "Immo linéaire : prorata des jours");
    var plan = ImmoCalculs.Plan(lin);
    Eq(5, plan.Count, "Immo linéaire : 5 exercices");
    Eq(12000m, plan.Sum(x => x.Dotation), "Immo linéaire : somme des dotations = base");
    Eq(0m, plan[^1].ValeurNette, "Immo linéaire : valeur nette finale nulle");
    var milieu = ImmoCalculs.Plan(lin with { Debut = new DateOnly(2026, 7, 1) });
    Eq(6, milieu.Count, "Immo linéaire mise en service en juillet : 6 exercices");
    Eq(12000m, milieu.Sum(x => x.Dotation), "Immo linéaire mi-année : somme = base");
    var resid = ImmoCalculs.Plan(lin with { Residuelle = 2000 });
    Eq(10000m, resid.Sum(x => x.Dotation), "Immo : la valeur résiduelle n'est pas amortie");
    Eq(2000m, resid[^1].ValeurNette, "Immo : valeur nette finale = valeur résiduelle");

    var deg = new ParametresAmortissement(MethodeAmortissement.Degressif, new DateOnly(2026, 4, 15), 10000, 0, 60, 2m, vide);
    Eq("3000,2800,1680,1080,1080,360", string.Join(",", ImmoCalculs.Plan(deg).Select(x => x.Dotation.ToString("0", System.Globalization.CultureInfo.InvariantCulture))),
        "Immo dégressif 5 ans coefficient 2 : annuités avec bascule en linéaire");
    Eq(2m, ImmoCalculs.CoefficientDegressif(60), "Immo : coefficient dégressif 5 ans = 2");
    Eq(true, ImmoCalculs.Erreur(MethodeAmortissement.Degressif, 1000, 0, 24, 1.5m, null) != null, "Immo : dégressif refusé sous 3 ans");
    Eq(true, ImmoCalculs.Erreur(MethodeAmortissement.Lineaire, 1000, 1200, 24, null, null) != null, "Immo : valeur résiduelle > brut refusée");

    var releves = new List<(DateOnly, decimal)> { (new DateOnly(2026, 6, 30), 1500), (new DateOnly(2026, 12, 31), 3500) };
    var uo = new ParametresAmortissement(MethodeAmortissement.UnitesOeuvre, new DateOnly(2026, 1, 1), 20000, 0, 0, null, vide, 10000,
        d => ImmoCalculs.UnitesConsommees(releves, 1000, d));
    Eq(1000m, ImmoCalculs.Cumul(uo, new DateOnly(2026, 6, 30)), "Immo unités d'œuvre : 500 h sur 10 000 = 1 000");
    Eq(5000m, ImmoCalculs.Cumul(uo, new DateOnly(2026, 12, 31)), "Immo unités d'œuvre : 2 500 h sur 10 000 = 5 000");

    var dep = lin with { Ajustements = [new AjustementAmortissement(new DateOnly(2028, 1, 1), Depreciation: 1000)] };
    Eq(11000m, ImmoCalculs.Cumul(dep, new DateOnly(2030, 12, 31)), "Immo dépréciation : base amortissable réduite de la dépréciation");
    Eq(0m, ImmoCalculs.ValeurNette(dep, new DateOnly(2030, 12, 31)), "Immo dépréciation : valeur nette finale nulle");
    var avantDep = ImmoCalculs.ValeurNette(dep, new DateOnly(2027, 12, 31));
    Eq(avantDep - 1000, ImmoCalculs.ValeurNette(dep, new DateOnly(2028, 1, 1)) + (ImmoCalculs.Cumul(dep, new DateOnly(2028, 1, 1)) - ImmoCalculs.Cumul(dep, new DateOnly(2027, 12, 31))),
        "Immo dépréciation : la valeur nette baisse du montant déprécié");
    var ajout = lin with { Ajustements = [new AjustementAmortissement(new DateOnly(2028, 1, 1), AjoutBrut: 3000)] };
    Eq(15000m, ImmoCalculs.Cumul(ajout, new DateOnly(2030, 12, 31)), "Immo dépense capitalisée : amortie sur la durée restante");
    var revise = lin with { Ajustements = [new AjustementAmortissement(new DateOnly(2028, 1, 1), NouvelleDureeMois: 84)] };
    Eq(true, ImmoCalculs.Cumul(revise, new DateOnly(2030, 12, 31)) < 12000, "Immo révision de durée : amortissement étalé");
    Eq(12000m, ImmoCalculs.Cumul(revise, new DateOnly(2032, 12, 31)), "Immo révision de durée : amorti à la nouvelle fin");
    var reprise = new ParametresAmortissement(MethodeAmortissement.Lineaire, new DateOnly(2020, 1, 1), 10000, 0, 120, null,
        [new AjustementAmortissement(new DateOnly(2026, 1, 1), CumulImpose: 6000)]);
    Eq(Math.Round(6000m + 4000m * 365 / 1461, 3), ImmoCalculs.Cumul(reprise, new DateOnly(2026, 12, 31)), "Immo reprise d'un bien amorti : reste étalé sur la durée restante");
    Eq(10000m, ImmoCalculs.Cumul(reprise, new DateOnly(2029, 12, 31)), "Immo reprise : amorti en totalité à la fin");
    Eq(0m, ImmoCalculs.Cumul(new ParametresAmortissement(MethodeAmortissement.NonAmortissable, new DateOnly(2026, 1, 1), 50000, 0, 0, null, vide), new DateOnly(2040, 1, 1)),
        "Immo : terrain non amorti");
    var so = ImmoCalculs.Sortie(12000, 7000, 0, 4000);
    Eq(5000m, so.ValeurNette, "Immo sortie : valeur nette");
    Eq(-1000m, so.Resultat, "Immo sortie : moins-value");
    Eq(500m, ImmoCalculs.Sortie(12000, 7000, 1000, 4500).Resultat, "Immo sortie : plus-value après dépréciation");
    Eq("333.333,333.333,333.334", string.Join(",", ImmoCalculs.Repartir(1000, 3).Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture))), "Immo : répartition d'une facture en 3 biens");
    Eq(1000m, ImmoCalculs.Dotation(lin, new DateOnly(2026, 12, 31), ImmoCalculs.Cumul(lin, new DateOnly(2026, 12, 31)) - 1000), "Immo : dotation = cumul théorique − déjà comptabilisé");
}
// ---- Modèles Word (documents RH)
{
    var modele = ModeleWord.Creer([
        new("ATTESTATION DE TRAVAIL", Titre: true),
        new("Nous attestons que {{Employé.Nom complet}} ({{employe.matricule}}) est employé depuis le {{employe.date_embauche}}.\nFait à {{societe.ville}}."),
        new("", Tableau: [["Rubrique", "Gain"], ["{{ligne.libelle}}", "{{ligne.gain}}"], ["Net", "{{bulletin.net}}"]]),
        new("Champ inconnu : {{inconnu}}"),
    ]);
    Eq("employe_nom_complet,employe_matricule,employe_date_embauche,societe_ville,ligne_libelle,ligne_gain,bulletin_net,inconnu",
        string.Join(",", ModeleWord.Champs(modele)), "Word : champs du modèle");
    var vals = new Dictionary<string, string?> { ["employe_nom_complet"] = "Sonia Ben Ali", ["employe_matricule"] = "E0002", ["employe_date_embauche"] = "01/02/2020",
        ["societe_ville"] = "Tunis\nLac 2", ["bulletin_net"] = "1 250,000" };
    var lignes = new Dictionary<string, List<Dictionary<string, string?>>> { ["ligne"] = [new() { ["ligne.libelle"] = "Salaire de base", ["ligne.gain"] = "1 400,000" }, new() { ["ligne.libelle"] = "Prime", ["ligne.gain"] = "100,000" }] };
    var txt = ModeleWord.Texte(ModeleWord.Fusionner(modele, k => vals.TryGetValue(k, out var v) ? v : null, lignes));
    Eq(true, txt.Contains("Nous attestons que Sonia Ben Ali (E0002) est employé depuis le 01/02/2020."), "Word : champs remplacés");
    Eq(true, txt.Contains("Fait à Tunis\nLac 2."), "Word : valeur sur deux lignes");
    Eq(true, txt.Contains("Salaire de base\n1 400,000\nPrime\n100,000\nNet\n1 250,000"), "Word : ligne de tableau répétée");
    Eq(true, txt.Contains("{{inconnu}}"), "Word : champ inconnu laissé visible");
    // Texte découpé par Word en plusieurs morceaux et champ de publipostage
    var w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    var corps = """<w:document xmlns:w="W_NS"><w:body><w:p><w:r><w:rPr><w:b/></w:rPr><w:t>Bonjour {{emp</w:t></w:r><w:r><w:t>loye.pre</w:t></w:r><w:r><w:t>nom}} !</w:t></w:r></w:p><w:p><w:r><w:fldChar w:fldCharType="begin"/></w:r><w:r><w:instrText xml:space="preserve"> MERGEFIELD employe_nom \* MERGEFORMAT </w:instrText></w:r><w:r><w:fldChar w:fldCharType="separate"/></w:r><w:r><w:t>«employe_nom»</w:t></w:r><w:r><w:fldChar w:fldCharType="end"/></w:r><w:r><w:t> / </w:t></w:r><w:fldSimple w:instr=" MERGEFIELD Matricule "><w:r><w:t>«Matricule»</w:t></w:r></w:fldSimple></w:p></w:body></w:document>""".Replace("W_NS", w);
    var ms = new MemoryStream();
    using (var z = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
    using (var sw = new StreamWriter(z.CreateEntry("word/document.xml").Open())) sw.Write(corps);
    var v2 = new Dictionary<string, string?> { ["employe_prenom"] = "Sonia", ["employe_nom"] = "Ben Ali", ["matricule"] = "E0002" };
    Eq("Bonjour Sonia !\nBen Ali / E0002", ModeleWord.Texte(ModeleWord.Fusionner(ms.ToArray(), k => v2.TryGetValue(k, out var v) ? v : null)), "Word : morceaux et publipostage");
    try { ModeleWord.Champs([1, 2, 3]); Eq("erreur", "aucune", "Word : fichier non docx refusé"); }
    catch (ErreurModeleWord) { Eq(1, 1, "Word : fichier non docx refusé"); }
}
// BTP : décompte d'une situation de travaux
{
    var postes = new List<PosteCumul> { new(1, "1.1", 100, 50, 40, 10), new(2, "1.2", 20, 1000, 5, 0) };
    // marché 100×50 + 20×1000 = 25 000 ; avance 10 % = 2 500 ; cumul 40×50 + 5×1000 = 7 000 ; précédent 500
    var d = BtpCalculs.Decompte(postes, 25000, 2500, 50, 0, 19, 10);
    Eq(7000m, d.CumulHt, "BTP : cumul HT");
    Eq(6500m, d.TravauxHt, "BTP : travaux du mois");
    Eq(650m, d.RemboursementAvanceHt, "BTP : remboursement d'avance au prorata (700 − 50 déjà)");
    Eq(5850m, d.NetHt, "BTP : net HT");
    Eq(6961.5m, d.Ttc, "BTP : TTC (TVA 19 %)");
    Eq(696.15m, d.RetenueGarantie, "BTP : retenue de garantie 10 % du TTC");
    Eq(6265.35m, d.NetAPayer, "BTP : net à payer");
    var fin = BtpCalculs.Decompte([new(1, "1.1", 100, 50, 100, 40), new(2, "1.2", 20, 1000, 20, 5)], 25000, 2500, 700, 0, 0, 0);
    Eq(1800m, fin.RemboursementAvanceHt, "BTP : solde de l'avance à 100 % du marché");
    try { BtpCalculs.Decompte([new(1, "1.1", 10, 5, 11, 0)], 50, 0, 0, 0, 0, 0); Eq("erreur", "aucune", "BTP : dépassement de quantité refusé"); }
    catch (ErreurBtp) { Eq(1, 1, "BTP : dépassement de quantité refusé"); }
    Eq(0m, BtpCalculs.PenalitesCumulees(new DateOnly(2026, 6, 30), new DateOnly(2026, 6, 30), 100, 10, 25000), "BTP : pas de pénalité dans le délai");
    Eq(1000m, BtpCalculs.PenalitesCumulees(new DateOnly(2026, 6, 30), new DateOnly(2026, 7, 10), 100, 10, 25000), "BTP : 10 jours de retard");
    Eq(2500m, BtpCalculs.PenalitesCumulees(new DateOnly(2026, 6, 30), new DateOnly(2026, 12, 31), 100, 10, 25000), "BTP : pénalités plafonnées à 10 %");
}
// BTP : ordres de service, délais, révision des prix
{
    var debut = new DateOnly(2026, 3, 1); var finPrevue = new DateOnly(2026, 8, 31);
    OrdreDelai Os(TypeOrdreService t, int m, int j, int jours = 0) => new(t, new DateOnly(2026, m, j), jours);
    var ordres = new List<OrdreDelai> { Os(TypeOrdreService.Demarrage, 3, 10), Os(TypeOrdreService.Arret, 5, 1), Os(TypeOrdreService.Reprise, 5, 21), Os(TypeOrdreService.Prolongation, 6, 1, 15) };
    BtpCalculs.VerifierOrdres(ordres);
    var dl = BtpCalculs.Delais(debut, finPrevue, 150, ordres, new DateOnly(2026, 9, 1));
    Eq(new DateOnly(2026, 3, 10), dl.Demarrage, "BTP délais : démarrage à l'OS");
    Eq(20, dl.JoursArret, "BTP délais : 20 jours d'arrêt");
    Eq(new DateOnly(2026, 8, 7).AddDays(35), dl.FinContractuelle, "BTP délais : fin = OS + 150 j + 20 j d'arrêt + 15 j de prolongation");
    Eq(0, dl.JoursRetard, "BTP délais : pas de retard avant la fin contractuelle");
    var retard = BtpCalculs.Delais(debut, finPrevue, 150, ordres, dl.FinContractuelle.AddDays(12));
    Eq(12, retard.JoursRetard, "BTP délais : 12 jours de retard");
    var arrete = BtpCalculs.Delais(debut, finPrevue, 0, [Os(TypeOrdreService.Demarrage, 3, 1), Os(TypeOrdreService.Arret, 8, 21)], new DateOnly(2026, 9, 10));
    Eq(true, arrete.Suspendu, "BTP délais : arrêt en cours");
    Eq(finPrevue.AddDays(20), arrete.FinContractuelle, "BTP délais : arrêt en cours compté jusqu'à la date, sans délai : fin prévue");
    Eq(0, arrete.JoursRetard, "BTP délais : pas de retard compté pendant l'arrêt");
    foreach (var (liste, nom) in new[]
    {
        (new List<OrdreDelai> { Os(TypeOrdreService.Arret, 3, 1) }, "arrêt avant le démarrage"),
        (new List<OrdreDelai> { Os(TypeOrdreService.Demarrage, 3, 1), Os(TypeOrdreService.Reprise, 4, 1) }, "reprise sans arrêt"),
        (new List<OrdreDelai> { Os(TypeOrdreService.Demarrage, 3, 1), Os(TypeOrdreService.Demarrage, 4, 1) }, "deux démarrages"),
        (new List<OrdreDelai> { Os(TypeOrdreService.Demarrage, 3, 10), Os(TypeOrdreService.Arret, 3, 1) }, "date antérieure"),
        (new List<OrdreDelai> { Os(TypeOrdreService.Prolongation, 3, 1, 0) }, "prolongation sans jours"),
    })
        try { BtpCalculs.VerifierOrdres(liste); Eq("erreur", "aucune", $"BTP ordres : {nom} refusé"); } catch (ErreurBtp) { Eq(1, 1, $"BTP ordres : {nom} refusé"); }
    // K = 0,15 + 0,60 × 110/100 + 0,25 × 96/100 = 0,15 + 0,66 + 0,24 = 1,05
    var k = BtpCalculs.CoefficientRevision(0.15m, [new("BT01", 0.60m, 100, 110), new("MAT", 0.25m, 100, 96)]);
    Eq(1.05m, k, "BTP révision : coefficient K");
    Eq(500m, BtpCalculs.RevisionHt(10000, k), "BTP révision : travaux × (K − 1)");
    var dr = BtpCalculs.Decompte([new(1, "1.1", 100, 100, 100, 0)], 10000, 0, 0, 0, 19, 0, BtpCalculs.RevisionHt(10000, k));
    Eq(10500m, dr.NetHt, "BTP révision : ajoutée au net HT de la situation");
    try { BtpCalculs.CoefficientRevision(0.15m, [new("BT01", 0.60m, 100, 110)]); Eq("erreur", "aucune", "BTP révision : somme ≠ 1 refusée"); }
    catch (ErreurBtp) { Eq(1, 1, "BTP révision : somme ≠ 1 refusée"); }
}
// BTP : étude de prix, coût horaire, terminaison
{
    var comp = new List<ComposantOuvrage>
    {
        new() { Nature = NatureComposant.Materiau, Quantite = 0.35m, CoutUnitaireHt = 180 },   // béton 0,35 m³
        new() { Nature = NatureComposant.MainOeuvre, Quantite = 1.5m, CoutUnitaireHt = 12 },  // 1,5 h
        new() { Nature = NatureComposant.Materiel, Quantite = 0.2m, CoutUnitaireHt = 40 },    // 0,2 h de bétonnière
    };
    Eq(89m, BtpCalculs.DebourseSec(comp), "BTP étude : déboursé sec 63 + 18 + 8");
    Eq(111.25m, BtpCalculs.PrixVente(89, 1.25m), "BTP étude : prix de vente × 1,25");
    // 1 040 / (48 × 52 / 12 = 208 h) = 5 ; charges 20 % → 6
    Eq(6m, BtpCalculs.CoutHoraireCharge(1040, false, 0, 48, 20), "BTP pointage : coût horaire chargé d'un mensuel");
    Eq(6.6m, BtpCalculs.CoutHoraireCharge(0, true, 5.5m, 48, 20), "BTP pointage : coût horaire chargé d'un horaire");
    var t = BtpCalculs.Terminaison(10000, 7000, 60);
    Eq(4000m, t.ResteAFaireHt, "BTP budget : reste à faire 40 %");
    Eq(11000m, t.CoutTerminaisonHt, "BTP budget : coût à terminaison");
    Eq(-1000m, t.EcartHt, "BTP budget : dépassement prévisible");
}
// BTP : chemin critique et sous-traitance
{
    var j0 = new DateOnly(2026, 3, 2);
    // A (5 j) → B (3 j, FD +2) ; A → C (2 j, FD) ; B, C → D (2 j) : chemin critique A-B-D, C a de la marge
    var taches = new List<TacheOrdo> { new(1, j0, j0.AddDays(4)), new(2, j0, j0.AddDays(2)), new(3, j0, j0.AddDays(1)), new(4, j0, j0.AddDays(1)) };
    var liens = new List<LienOrdo> { new(1, 2, TypeDependance.FinDebut, 2), new(1, 3, TypeDependance.FinDebut, 0), new(2, 4, TypeDependance.FinDebut, 0), new(3, 4, TypeDependance.FinDebut, 0) };
    var o = BtpCalculs.CheminCritique(taches, liens);
    Eq(j0.AddDays(7), o[2].DebutTot, "BTP planning : B après A + 2 jours de séchage");
    Eq(j0.AddDays(10), o[4].DebutTot, "BTP planning : D après B");
    Eq(j0.AddDays(11), o[4].FinTot, "BTP planning : fin du projet");
    Eq(true, o[1].Critique && o[2].Critique && o[4].Critique, "BTP planning : A, B, D critiques");
    Eq(3, o[3].MargeJours, "BTP planning : marge de C");
    Eq(false, o[3].Critique, "BTP planning : C non critique");
    Eq(true, o[2].Decalee, "BTP planning : B décalée par ses dépendances");
    var dd = BtpCalculs.CheminCritique([new(1, j0, j0.AddDays(9)), new(2, j0, j0.AddDays(2))], [new(1, 2, TypeDependance.FinFin, 0)]);
    Eq(j0.AddDays(7), dd[2].DebutTot, "BTP planning : fin-fin");
    try { BtpCalculs.CheminCritique(taches, [.. liens, new(4, 1, TypeDependance.FinDebut, 0)]); Eq("erreur", "aucune", "BTP planning : boucle refusée"); }
    catch (ErreurBtp) { Eq(1, 1, "BTP planning : boucle refusée"); }

    var st = BtpCalculs.DecompteSousTraitance(50000, 40, 12500, 10);
    Eq(20000m, st.CumulHt, "BTP sous-traitance : cumul 40 %");
    Eq(7500m, st.PeriodeHt, "BTP sous-traitance : période");
    Eq(750m, st.RetenueHt, "BTP sous-traitance : retenue 10 %");
    Eq(6750m, st.NetHt, "BTP sous-traitance : net");
    Eq(10.8m, BtpCalculs.QuantiteMetre(4, 3, 0.3m, 3), "BTP métré : 4 poteaux 3 × 0,30 × 3");
    Eq(-3.6m, BtpCalculs.QuantiteMetre(-2, 1.2m, null, 1.5m), "BTP métré : déduction de 2 ouvertures");
    Eq(12m, BtpCalculs.QuantiteMetre(12, null, null, null), "BTP métré : comptage simple");
    try { BtpCalculs.DecompteSousTraitance(50000, 20, 12500, 10); Eq("erreur", "aucune", "BTP sous-traitance : recul refusé"); }
    catch (ErreurBtp) { Eq(1, 1, "BTP sous-traitance : recul refusé"); }
}
Console.WriteLine(echecs == 0 ? "\nTous les contrôles passent." : $"\n{echecs} échec(s).");
return echecs == 0 ? 0 : 1;
