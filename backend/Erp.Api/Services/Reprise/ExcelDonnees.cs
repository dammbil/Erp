using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services.Reprise;

/// <summary>Résultat d'un import direct (plan comptable, employés) : compteurs et anomalies par ligne.</summary>
public record ResultatImport(string Feuille, int Crees, int MisAJour, int Ignores, List<string> Anomalies);

/// <summary>
/// Import direct des feuilles que le moteur de reprise ne traite pas (plan comptable, employés) et export de toutes les données
/// au format du modèle Excel, pour une migration par fichiers dans les deux sens.
/// </summary>
public class ExcelDonnees(ErpDbContext db, RhService rh)
{
    // ------------------------------------------------------------------ Plan comptable
    static NatureCompte NatureDeduite(string code) => code[0] switch
    {
        '1' => code.Length >= 2 && code[1] <= '5' ? NatureCompte.CapitauxPropres : NatureCompte.Passif,
        '2' or '3' or '5' => NatureCompte.Actif,
        '4' => code.Length >= 2 && code[1] is '1' or '6' or '7' or '8' or '9' ? NatureCompte.Actif : NatureCompte.Passif,
        '6' => NatureCompte.Charge,
        '7' => NatureCompte.Produit,
        _ => NatureCompte.Actif,
    };

    static NatureCompte? Nature(string? s) => s == null ? null : Xlsx.Normaliser(s) switch
    {
        "actif" => NatureCompte.Actif, "passif" => NatureCompte.Passif, "capitauxpropres" or "capitaux" => NatureCompte.CapitauxPropres,
        "charge" or "charges" => NatureCompte.Charge, "produit" or "produits" => NatureCompte.Produit, _ => null,
    };

    public async Task<ResultatImport> PlanComptable(List<LigneExcel> lignes, bool mettreAJour)
    {
        var c = ModeleExcel.PlanComptable.Colonnes;
        var existants = await db.ComptesComptables.ToDictionaryAsync(x => x.Code);
        int crees = 0, maj = 0, ign = 0; var anomalies = new List<string>();
        foreach (var l in lignes)
        {
            var code = l.S(c[0])?.Replace(" ", "");
            var libelle = l.S(c[1]);
            if (code == null || libelle == null || !code.All(char.IsLetterOrDigit)) { ign++; anomalies.Add($"Ligne {l.Numero} : compte ou libellé manquant ou invalide."); continue; }
            if (code.Length > 20) { ign++; anomalies.Add($"Ligne {l.Numero} : numéro de compte trop long ({code})."); continue; }
            var nature = Nature(l.S(c[3]));
            if (l.S(c[3]) != null && nature == null) anomalies.Add($"Ligne {l.Numero} : nature « {l.S(c[3])} » inconnue, déduite de la classe.");
            if (existants.TryGetValue(code, out var x))
            {
                if (!mettreAJour) { ign++; continue; }
                x.Libelle = libelle; x.LibelleArabe = l.S(c[2]) ?? x.LibelleArabe; if (nature != null) x.Nature = nature.Value;
                x.Rubrique = l.S(c[4]) ?? x.Rubrique; x.Lettrable = l.B(c[5], x.Lettrable); x.Titre = l.B(c[6], x.Titre); x.Actif = l.B(c[7], x.Actif);
                maj++;
                continue;
            }
            x = new CompteComptable
            {
                Code = code, Libelle = libelle, LibelleArabe = l.S(c[2]), Nature = nature ?? NatureDeduite(code), Rubrique = l.S(c[4]) ?? "",
                Lettrable = l.B(c[5], code.StartsWith("40") || code.StartsWith("41")), Titre = l.B(c[6], code.Length <= 3), Actif = l.B(c[7], true),
            };
            db.ComptesComptables.Add(x); existants[code] = x; crees++;
        }
        await db.SaveChangesAsync();
        return new ResultatImport(ModeleExcel.PlanComptable.Nom, crees, maj, ign, anomalies);
    }

    // ------------------------------------------------------------------ Employés
    public async Task<ResultatImport> Employes(List<LigneExcel> lignes, bool mettreAJour)
    {
        if (!await db.Parametres.AsNoTracking().AnyAsync(p => p.RhActive)) throw new ErreurMetier("Activez le module RH avant d'importer les employés.");
        var c = ModeleExcel.Employes.Colonnes;
        var col = c.ToDictionary(x => x.Entete);
        var employes = await db.Employes.ToListAsync();
        var services = await db.ServicesRh.ToListAsync();
        var fonctions = await db.FonctionsRh.ToListAsync();
        int crees = 0, maj = 0, ign = 0; var anomalies = new List<string>();
        foreach (var l in lignes)
        {
            var nom = l.S(col["Nom"]); var prenom = l.S(col["Prénom"]);
            if (nom == null || prenom == null) { ign++; anomalies.Add($"Ligne {l.Numero} : nom ou prénom manquant."); continue; }
            var matricule = l.S(col["Matricule"]); var cin = l.S(col["CIN"]);
            if (cin != null && cin.All(char.IsDigit) && cin.Length < 8) cin = cin.PadLeft(8, '0');   // Excel a pu retirer les zéros de tête
            var e = employes.FirstOrDefault(x => matricule != null && string.Equals(x.Matricule, matricule, StringComparison.OrdinalIgnoreCase))
                    ?? employes.FirstOrDefault(x => cin != null && x.Cin == cin);
            var nouveau = e == null;
            if (!nouveau && !mettreAJour) { ign++; continue; }
            var embauche = l.Date(col["Date d'embauche"]);
            if (nouveau && embauche == null) { ign++; anomalies.Add($"Ligne {l.Numero} ({prenom} {nom}) : date d'embauche manquante ou invalide."); continue; }
            e ??= new Employe { Matricule = matricule ?? await rh.MatriculeSuivant() };
            if (nouveau && employes.Any(x => x.Matricule == e.Matricule)) e.Matricule = await rh.MatriculeSuivant();
            e.Nom = nom; e.Prenom = prenom;
            e.Civilite = l.S(col["Civilité"]) ?? e.Civilite; e.NomArabe = l.S(col["Nom arabe"]) ?? e.NomArabe;
            if (l.S(col["Sexe"]) is { } sx) e.Sexe = Xlsx.Normaliser(sx) is "femme" or "f" or "feminin" ? Sexe.Femme : Sexe.Homme;
            else if (nouveau && e.Civilite != null && Xlsx.Normaliser(e.Civilite) is "mme" or "mlle" or "madame" or "mademoiselle") e.Sexe = Sexe.Femme;
            e.DateNaissance = l.Date(col["Date de naissance"]) ?? e.DateNaissance; e.LieuNaissance = l.S(col["Lieu de naissance"]) ?? e.LieuNaissance;
            e.Nationalite = l.S(col["Nationalité"]) ?? e.Nationalite; e.Cin = cin ?? e.Cin;
            if (l.S(col["Situation familiale"]) is { } sf)
                e.SituationFamiliale = Xlsx.Normaliser(sf) switch { var v when v.StartsWith("mari") => SituationFamiliale.Marie, var v when v.StartsWith("divor") => SituationFamiliale.Divorce,
                    var v when v.StartsWith("veu") => SituationFamiliale.Veuf, _ => SituationFamiliale.Celibataire };
            if (LigneExcel.Nombre(l.S(col["Enfants à charge"])) is decimal enf) e.EnfantsACharge = (int)enf;
            e.ChefDeFamille = l.B(col["Chef de famille"], e.ChefDeFamille);
            e.Adresse = l.S(col["Adresse"]) ?? e.Adresse; e.Ville = l.S(col["Ville"]) ?? e.Ville; e.CodePostal = l.S(col["Code postal"]) ?? e.CodePostal;
            e.Telephone = l.S(col["Téléphone"]) ?? e.Telephone; e.Email = l.S(col["Email"]) ?? e.Email; e.NumeroCnss = l.S(col["N° CNSS"]) ?? e.NumeroCnss;
            if (l.S(col["RIB"]) is { } rib) e.Rib = new string(rib.Where(char.IsLetterOrDigit).ToArray());
            e.ModePaiementSalaire = l.S(col["Mode de paiement"]) ?? e.ModePaiementSalaire;
            if (LigneExcel.Nombre(l.S(col["Salaire de base"])) is decimal sal) e.SalaireBase = sal;
            if (l.S(col["Type de salaire"]) is { } ts)
                e.TypeSalaire = Xlsx.Normaliser(ts) switch { var v when v.StartsWith("jour") => "Journalier", var v when v.StartsWith("hor") => "Horaire", _ => "Mensuel" };
            if (embauche != null) e.DateEmbauche = embauche.Value;
            e.Categorie = l.S(col["Catégorie"]) ?? e.Categorie; e.Echelon = l.S(col["Échelon"]) ?? e.Echelon;
            e.CodePointeuse = l.S(col["Code pointeuse"]) ?? e.CodePointeuse; e.GroupeSanguin = l.S(col["Groupe sanguin"]) ?? e.GroupeSanguin;
            if (l.S(col["Service"]) is { } srv)
            {
                var s = services.FirstOrDefault(x => string.Equals(x.Libelle, srv, StringComparison.OrdinalIgnoreCase) || string.Equals(x.Code, srv, StringComparison.OrdinalIgnoreCase));
                if (s == null) { s = new ServiceRh { Code = CodeDe(srv, services.Select(x => x.Code)), Libelle = srv }; db.ServicesRh.Add(s); services.Add(s); await db.SaveChangesAsync(); }
                e.ServiceId = s.Id;
            }
            if (l.S(col["Fonction"]) is { } fn)
            {
                var f = fonctions.FirstOrDefault(x => string.Equals(x.Libelle, fn, StringComparison.OrdinalIgnoreCase) || string.Equals(x.Code, fn, StringComparison.OrdinalIgnoreCase));
                if (f == null) { f = new FonctionRh { Code = CodeDe(fn, fonctions.Select(x => x.Code)), Libelle = fn }; db.FonctionsRh.Add(f); fonctions.Add(f); await db.SaveChangesAsync(); }
                e.FonctionId = f.Id;
            }
            if (nouveau) { db.Employes.Add(e); employes.Add(e); crees++; } else maj++;
            await db.SaveChangesAsync();
        }
        return new ResultatImport(ModeleExcel.Employes.Nom, crees, maj, ign, anomalies);
    }

    static string CodeDe(string libelle, IEnumerable<string> pris)
    {
        var b = Xlsx.Normaliser(libelle).ToUpperInvariant();
        if (b.Length > 10) b = b[..10];
        if (b == "") b = "X";
        var deja = pris.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var code = b; var n = 2;
        while (deja.Contains(code)) code = $"{b}{n++}";
        return code;
    }

    // ------------------------------------------------------------------ Export
    public async Task<byte[]> Exporter(IReadOnlyCollection<string> feuilles, DateOnly? du, DateOnly? au)
    {
        bool Veut(FeuilleModele f) => feuilles.Count == 0 || feuilles.Contains(f.Cle);
        FeuilleXlsx F(FeuilleModele m, IEnumerable<object?[]> lignes) => new(m.Nom, m.Colonnes.Select(c => new ColonneXlsx(c.Entete, c.Largeur, c.Format)).ToList(), lignes);
        var res = new List<FeuilleXlsx>();
        static string TypeTiers(Tier t) => t.EstClient && t.EstFournisseur ? "Client et fournisseur" : t.EstFournisseur ? "Fournisseur" : t.EstProspect ? "Prospect" : "Client";

        if (Veut(ModeleExcel.Tiers))
        {
            var tiers = await db.Tiers.AsNoTracking().Include(t => t.Comptes).OrderBy(t => t.Code).ToListAsync();
            var contacts = (await db.Contacts.AsNoTracking().OrderByDescending(c => c.Principal).ToListAsync()).GroupBy(c => c.TierId).ToDictionary(g => g.Key, g => g.First());
            res.Add(F(ModeleExcel.Tiers, tiers.Select(t =>
            {
                var ct = contacts.GetValueOrDefault(t.Id);
                return new object?[] { t.Code, t.RaisonSociale, TypeTiers(t), t.MatriculeFiscal ?? t.Identifiant, t.RegistreCommerce, t.TypeIdentifiant == TypeIdentifiant.Cin,
                    t.Adresse, t.CodePostal, t.Ville, t.Pays, t.Telephone, t.Mobile, t.Email, t.Comptes.OrderByDescending(c => c.Principal).FirstOrDefault()?.Rib,
                    ct?.Nom, ct?.Fonction, ct?.Telephone, ct?.Email, t.Actif, t.Notes };
            })));
        }
        if (Veut(ModeleExcel.Depots))
            res.Add(F(ModeleExcel.Depots, (await db.Depots.AsNoTracking().OrderBy(d => d.Code).ToListAsync()).Select(d => new object?[] { d.Code, d.Libelle, d.Adresse, d.Actif })));
        if (Veut(ModeleExcel.Familles))
        {
            var fam = await db.Familles.AsNoTracking().OrderBy(f => f.Code).ToListAsync();
            res.Add(F(ModeleExcel.Familles, fam.Select(f => new object?[] { f.Code, f.Libelle, fam.FirstOrDefault(p => p.Id == f.ParentId)?.Code })));
        }
        if (Veut(ModeleExcel.Articles))
        {
            var arts = await db.Articles.AsNoTracking().Include(a => a.Famille).Include(a => a.Unite).Include(a => a.TauxTva).Include(a => a.FournisseurPrincipal)
                .OrderBy(a => a.Code).ToListAsync();
            res.Add(F(ModeleExcel.Articles, arts.Select(a => new object?[] { a.Code, a.Designation, a.Type == TypeArticle.Prestation ? "Service" : "Article", a.CodeBarre,
                a.Famille?.Code, a.Marque, a.Unite?.Code, a.PrixVenteHt, a.PrixAchatHt, a.CoutMoyen, a.TauxTva?.Taux,
                a.Suivi == TypeSuivi.Lot ? "Lot" : a.Suivi == TypeSuivi.Serie ? "Série" : "Aucun", a.StockMin, a.StockMax, a.FournisseurPrincipal?.Code, a.ReferenceFournisseur, a.Actif, a.Description })));
        }
        if (Veut(ModeleExcel.Stocks))
        {
            var st = await (from s in db.Stocks.AsNoTracking().Where(s => s.Quantite != 0)
                            from lot in db.Lots.Where(l => l.Id == s.LotId).DefaultIfEmpty()
                            select new { Article = s.Article!.Code, Depot = s.Depot!.Code, s.Quantite, Lot = lot != null ? lot.Numero : null, Exp = lot != null ? lot.DateExpiration : null })
                .ToListAsync();
            res.Add(F(ModeleExcel.Stocks, st.GroupBy(s => (s.Article, s.Depot, s.Lot, s.Exp)).OrderBy(g => g.Key.Article).ThenBy(g => g.Key.Depot)
                .Select(g => new object?[] { g.Key.Article, g.Key.Depot, g.Sum(x => x.Quantite), g.Key.Lot, g.Key.Exp })));
        }
        if (Veut(ModeleExcel.Factures) || Veut(ModeleExcel.LignesFactures) || Veut(ModeleExcel.Reglements))
        {
            var docs = await db.Documents.AsNoTracking().Include(d => d.Tier).Include(d => d.Lignes)
                .Where(d => (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir) && d.Statut != StatutDocument.Annule
                    && (du == null || d.Date >= du) && (au == null || d.Date <= au)).OrderBy(d => d.Date).ThenBy(d => d.Numero).ToListAsync();
            string Num(Document d) => d.Numero ?? $"BROUILLON-{d.Id}";
            if (Veut(ModeleExcel.Factures))
                res.Add(F(ModeleExcel.Factures, docs.Select(d => new object?[] { Num(d), d.Type == TypeDocument.Avoir ? "Avoir" : "Facture", d.Date, d.DateEcheance, d.Tier?.Code,
                    d.ReferenceClient, d.Statut == StatutDocument.Brouillon ? "Brouillon" : d.Statut == StatutDocument.Paye ? "Payée" : "Validée", d.MontantTimbre, d.Notes })));
            if (Veut(ModeleExcel.LignesFactures))
                res.Add(F(ModeleExcel.LignesFactures, docs.SelectMany(d => d.Lignes.OrderBy(l => l.Ordre).Where(l => l.Quantite != 0 || l.PrixUnitaireHt != 0)
                    .Select(l => new object?[] { Num(d), l.CodeArticle, l.Designation, l.Quantite, l.PrixUnitaireHt, l.RemisePct, l.TauxTvaValeur }))));
            if (Veut(ModeleExcel.Reglements))
            {
                var ids = docs.Select(d => d.Id).ToList();
                var imps = await db.Imputations.AsNoTracking().Where(i => ids.Contains(i.FactureId) && i.ReglementId != null)
                    .Join(db.Reglements, i => i.ReglementId, r => r.Id, (i, r) => new { i.FactureId, r.Date, i.Montant, Mode = r.ModePaiement!.Code, r.Reference }).ToListAsync();
                var nums = docs.ToDictionary(d => d.Id, Num);
                res.Add(F(ModeleExcel.Reglements, imps.OrderBy(i => i.Date).Select(i => new object?[] { nums[i.FactureId], i.Date, i.Montant, i.Mode, i.Reference })));
            }
        }
        if (Veut(ModeleExcel.FacturesAchat) || Veut(ModeleExcel.LignesAchats))
        {
            var fas = await db.FacturesAchat.AsNoTracking().Include(f => f.Fournisseur).Include(f => f.Lignes).ThenInclude(l => l.Article)
                .Where(f => (du == null || f.Date >= du) && (au == null || f.Date <= au)).OrderBy(f => f.Date).ToListAsync();
            string Num(FactureAchat f) => f.Numero ?? $"BROUILLON-{f.Id}";
            if (Veut(ModeleExcel.FacturesAchat))
                res.Add(F(ModeleExcel.FacturesAchat, fas.Select(f => new object?[] { Num(f), f.NumeroFournisseur, f.EstAvoir ? "Avoir" : "Facture", f.Date, f.DateEcheance,
                    f.Fournisseur?.Code, f.MontantTimbre, f.MontantRegle, f.Statut == StatutFactureAchat.Annulee, f.Notes })));
            if (Veut(ModeleExcel.LignesAchats))
                res.Add(F(ModeleExcel.LignesAchats, fas.SelectMany(f => f.Lignes.OrderBy(l => l.Ordre)
                    .Select(l => new object?[] { Num(f), l.Article?.Code, l.Designation, l.Quantite, l.PrixUnitaireHt, l.RemisePct, l.TauxTvaValeur }))));
        }
        if (Veut(ModeleExcel.PlanComptable))
            res.Add(F(ModeleExcel.PlanComptable, (await db.ComptesComptables.AsNoTracking().OrderBy(c => c.Code).ToListAsync())
                .Select(c => new object?[] { c.Code, c.Libelle, c.LibelleArabe, c.Nature switch { NatureCompte.CapitauxPropres => "Capitaux propres", var n => n.ToString() },
                    c.Rubrique, c.Lettrable, c.Titre, c.Actif })));
        if (Veut(ModeleExcel.Employes) && await db.Parametres.AsNoTracking().AnyAsync(p => p.RhActive))
            res.Add(F(ModeleExcel.Employes, (await db.Employes.AsNoTracking().Include(e => e.Service).Include(e => e.Fonction).OrderBy(e => e.Matricule).ToListAsync())
                .Select(e => new object?[] { e.Matricule, e.Civilite, e.Nom, e.Prenom, e.NomArabe, e.Sexe == Sexe.Femme ? "Femme" : "Homme", e.DateNaissance, e.LieuNaissance,
                    e.Nationalite, e.Cin, e.SituationFamiliale switch { SituationFamiliale.Marie => "Marié", SituationFamiliale.Divorce => "Divorcé", SituationFamiliale.Veuf => "Veuf", _ => "Célibataire" },
                    e.EnfantsACharge, e.ChefDeFamille, e.Adresse, e.Ville, e.CodePostal, e.Telephone, e.Email, e.NumeroCnss, e.Rib, e.ModePaiementSalaire, e.SalaireBase,
                    e.TypeSalaire, e.DateEmbauche, e.Service?.Libelle, e.Fonction?.Libelle, e.Categorie, e.Echelon, e.CodePointeuse, e.GroupeSanguin })));
        if (res.Count == 0) throw new ErreurMetier("Aucune feuille à exporter.");
        res.Add(ModeleExcel.Notice());
        return Xlsx.Ecrire(res);
    }
}
