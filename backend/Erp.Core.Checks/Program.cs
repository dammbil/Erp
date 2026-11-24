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

Console.WriteLine(echecs == 0 ? "\nTous les contrôles passent." : $"\n{echecs} échec(s).");
return echecs == 0 ? 0 : 1;
