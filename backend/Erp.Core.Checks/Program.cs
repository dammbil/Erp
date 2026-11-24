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
Eq(false, Validateurs.MatriculeFiscalValide("123456A/A/M/000"), "MF invalide");
Eq("1234567A/A/M/000", Validateurs.NormaliserMatriculeFiscal("1234567AAM000"), "MF normalisé");
Eq("1234567AAM000", Validateurs.MatriculeCompact("1234567A/A/M/000"), "MF compact");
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

// Tarification : prix client + règle de remise cumulable
var tva19 = new TauxTva { Id = 1, Taux = 19 };
var art = new Article { Id = 5, PrixVenteHt = 200, TauxTvaId = 1, TauxTva = tva19, FamilleId = 2 };
var cli = new Tier { Id = 9, RemisePct = 10 };
var pt = new[] { new PrixTier { TierId = 9, ArticleId = 5, PrixHt = 180 } };
var regles = new[] { new RegleRemise { Libelle = "Qté", Cible = CibleRemise.Famille, FamilleId = 2, QuantiteMin = 10, Taux = 5, Cumulable = true } };
var tarif = Tarification.Determiner(art, cli, pt, regles, p, new DateOnly(2026, 11, 24), 12);
Eq(180m, tarif.PrixHt, "prix client");
Eq(14.5m, tarif.RemisePct, "remise cumulée 10 % puis 5 %");

// TEIF
var soc = new Societe { RaisonSociale = "EHR TECH", MatriculeFiscal = "1234567A/A/M/000", Rib = rib, Ville = "Tunis" };
tier.MatriculeFiscal = "7654321B/A/M/000";
doc.Numero = "FA2026-00001";
doc.ClientNom = "Client";
var xml = TeifBuilder.VersTexte(TeifBuilder.Generer(doc, soc, p));
Eq(true, xml.Contains("<TEIF controlingAgency=\"TTN\" version=\"1.8.8\">"), "TEIF racine");
Eq(true, xml.Contains("1234567AAM000"), "TEIF émetteur");
Eq(true, xml.Contains("droit de timbre"), "TEIF timbre");
Eq(true, xml.Contains("I-1602"), "TEIF TVA");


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
    var req = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=Test Cachet ERP", rsaKey,
        System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
    using var certTest = req.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(1));
    var xmlSigne = Erp.Signature.XadesSigner.Signer(xml, certTest, new Erp.Signature.PolitiqueSignature("urn:2.16.788.1.2.1", null, "http://www.w3.org/2001/04/xmlenc#sha256"));
    Eq(true, Erp.Signature.XadesSigner.Verifier(xmlSigne, out var sujet), "XAdES : signature valide");
    Eq(true, xmlSigne.Contains("urn:2.16.788.1.2.1") && xmlSigne.Contains("SignedProperties"), "XAdES : politique TTN et propriétés signées");
    var altere = xmlSigne.Replace("FA2026-00001", "FA2026-99999");
    Eq(false, Erp.Signature.XadesSigner.Verifier(altere, out _), "XAdES : document altéré détecté");
}

Console.WriteLine(echecs == 0 ? "\nTous les contrôles passent." : $"\n{echecs} échec(s).");
return echecs == 0 ? 0 : 1;
