using System.Globalization;
using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record ArticleContratSaisie(string Titre, string Texte, string? ClauseCode);

public record ContratCommercialSaisie(int TierId, string Objet, int? CategorieId, int? ModeleId, NatureContrat? Nature, string? Titre,
    string? Reference, string? Langue, string? RoleSociete, string? RoleTiers, DateOnly DateDebut, DateOnly? DateFin, int? DureeMois,
    bool ReconductionTacite, int? DureeReconductionMois, int PreavisJours, decimal MontantHt, int? TauxTvaId, int? ArticleId,
    PeriodiciteContrat Periodicite, DateOnly? ProchaineFacturation, int DelaiPaiementJours, string? SignataireSociete, string? QualiteSignataireSociete,
    string? SignataireTiers, string? QualiteSignataireTiers, string? LieuSignature, int Exemplaires, string? Responsable, string? Notes,
    string? Preambule = null, List<ArticleContratSaisie>? Articles = null);

public record SignatureContrat(DateOnly DateSignature, string? LieuSignature, string? SignataireSociete, string? QualiteSignataireSociete,
    string? SignataireTiers, string? QualiteSignataireTiers);

public record ResiliationContrat(DateOnly Date, string Motif);

/// <summary>
/// Module Contrats : rédaction à partir de modèles et de clauses types, revue et approbation, signature (texte figé),
/// avenants, échéances et obligations, reconduction tacite, préavis, résiliation et facturation périodique.
/// </summary>
public class ContratService(ErpDbContext db, SequenceService sequences, DocumentService documents, AccesDepots acces)
{
    static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    public async Task<Parametres> VerifierActif()
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.ContratsActive) throw new ErreurMetier("Le module Contrats est désactivé (Administration › Modules).");
        if (!await db.ClausesContrat.AnyAsync()) await InitialiserBibliotheque();
        return p;
    }

    /// <summary>Bibliothèque de départ (clauses, modèles, catégories) selon le pays de la société, une seule fois.</summary>
    public async Task InitialiserBibliotheque()
    {
        var pays = await db.Societes.Select(s => s.Pays).FirstOrDefaultAsync() ?? "TN";
        var ordre = 0;
        foreach (var c in ContratsTypes.Clauses(pays).Where(c => !db.ClausesContrat.Any(x => x.Code == c.Code)))
            db.ClausesContrat.Add(new ClauseContrat { Code = c.Code, Titre = c.Titre, Texte = c.Texte, Theme = c.Theme, Obligatoire = c.Obligatoire, Ordre = ++ordre * 10 });
        foreach (var m in ContratsTypes.Modeles().Where(m => !db.ModelesContrat.Any(x => x.Code == m.Code)))
            db.ModelesContrat.Add(new ModeleContrat { Code = m.Code, Libelle = m.Libelle, Titre = m.Titre, RoleFournisseur = m.RoleFournisseur,
                RoleClient = m.RoleClient, Preambule = m.Preambule, Clauses = string.Join(",", m.Clauses) });
        await db.SaveChangesAsync();
        var modeles = await db.ModelesContrat.ToDictionaryAsync(m => m.Code, m => m.Id);
        foreach (var c in ContratsTypes.Categories().Where(c => !db.CategoriesContrat.Any(x => x.Code == c.Code)))
            db.CategoriesContrat.Add(new CategorieContrat { Code = c.Code, Libelle = c.Libelle, Nature = c.Nature, ModeleId = modeles.GetValueOrDefault(c.Modele),
                DureeMois = c.DureeMois, PreavisJours = c.PreavisJours, ReconductionTacite = c.Reconduction, Periodicite = c.Periodicite });
        await db.SaveChangesAsync();
    }

    public async Task<ContratCommercial?> Charger(int id)
    {
        var c = await db.ContratsCommerciaux.Include(x => x.Articles).Include(x => x.Tier).ThenInclude(t => t!.FormeJuridique)
            .Include(x => x.Categorie).FirstOrDefaultAsync(x => x.Id == id);
        if (c != null) c.Articles = c.Articles.OrderBy(a => a.Ordre).ToList();
        return c;
    }

    async Task<ContratCommercial> ChargerOuErreur(int id) => await Charger(id) ?? throw new ErreurMetier("Contrat introuvable.");

    // ---------- Rédaction ----------

    /// <summary>Valeurs des variables {{…}} pour un contrat.</summary>
    public async Task<Dictionary<string, string?>> Valeurs(ContratCommercial c)
    {
        var s = await db.Societes.AsNoTracking().FirstAsync();
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        var t = c.Tier ?? await db.Tiers.AsNoTracking().Include(x => x.FormeJuridique).FirstAsync(x => x.Id == c.TierId);
        var taux = c.TauxTvaId == null ? null : await db.TauxTva.AsNoTracking().Where(x => x.Id == c.TauxTvaId).Select(x => (decimal?)x.Taux).FirstOrDefaultAsync();
        var parent = c.ContratParentId == null ? null : await db.ContratsCommerciaux.AsNoTracking().FirstOrDefaultAsync(x => x.Id == c.ContratParentId);
        var formeSociete = s.FormeJuridique;
        string? D(DateOnly? d) => d?.ToString("dd/MM/yyyy");
        var fin = c.DateFin ?? RedactionContrat.Echeance(c.DateDebut, c.DureeMois);
        var (unite, sous) = s.Pays == "JO" ? ("dinar", "fils") : ("dinar", "millime");
        return new()
        {
            ["societe.raison_sociale"] = s.RaisonSociale, ["societe.forme_juridique"] = formeSociete, ["societe.capital"] = s.Capital,
            ["societe.matricule_fiscal"] = s.MatriculeFiscal, ["societe.registre_commerce"] = s.RegistreCommerce,
            ["societe.adresse"] = string.Join(", ", new[] { s.Adresse, $"{s.CodePostal} {s.Ville}".Trim() }.Where(x => !string.IsNullOrWhiteSpace(x))),
            ["societe.telephone"] = s.Telephone, ["societe.email"] = s.Email,
            ["tiers.raison_sociale"] = t.NomComplet, ["tiers.forme_juridique"] = t.FormeJuridique?.Libelle,
            ["tiers.identifiant"] = t.TypeIdentifiant == TypeIdentifiant.MatriculeFiscal ? t.MatriculeFiscal : t.Identifiant ?? t.MatriculeFiscal,
            ["tiers.registre_commerce"] = t.RegistreCommerce, ["tiers.adresse"] = t.AdresseComplete, ["tiers.telephone"] = t.Telephone ?? t.Mobile, ["tiers.email"] = t.Email,
            ["role_societe"] = c.RoleSociete, ["role_tiers"] = c.RoleTiers,
            ["signataire_societe"] = c.SignataireSociete, ["qualite_signataire_societe"] = c.QualiteSignataireSociete,
            ["signataire_tiers"] = c.SignataireTiers, ["qualite_signataire_tiers"] = c.QualiteSignataireTiers,
            ["contrat.numero"] = c.Numero, ["contrat.objet"] = c.Objet, ["contrat.reference"] = c.Reference,
            ["contrat.date_debut"] = D(c.DateDebut), ["contrat.date_fin"] = D(fin) ?? "son terme",
            ["contrat.duree"] = RedactionContrat.TexteDuree(c.DureeMois ?? (fin == null ? null : MoisEntre(c.DateDebut, fin.Value))),
            ["contrat.reconduction"] = RedactionContrat.TexteReconduction(c.ReconductionTacite, c.DureeReconductionMois ?? c.DureeMois, c.PreavisJours),
            ["contrat.preavis_jours"] = c.PreavisJours.ToString(Fr),
            ["contrat.montant_ht"] = c.MontantHt > 0 ? c.MontantHt.ToString("N3", Fr) : null,
            ["contrat.montant_lettres"] = c.MontantHt > 0 ? MontantEnLettres.Convertir(c.MontantHt, unite, sous) : null,
            ["contrat.devise"] = s.Devise, ["contrat.taux_tva"] = taux == null ? "taux légal en vigueur" : $"{taux.Value.ToString("0.##", Fr)} %",
            ["contrat.facturation"] = RedactionContrat.TextePeriodicite(c.Periodicite),
            ["contrat.delai_paiement"] = c.DelaiPaiementJours.ToString(Fr),
            ["contrat.lieu_signature"] = c.LieuSignature, ["contrat.date_signature"] = D(c.DateSignature),
            ["contrat.exemplaires"] = $"{MontantEnLettres.Nombre(c.Exemplaires)} ({c.Exemplaires})",
            ["contrat_parent.numero"] = parent?.Numero, ["contrat_parent.date_signature"] = D(parent?.DateSignature),
            ["avenant.numero"] = c.NumeroAvenant > 0 ? c.NumeroAvenant.ToString(Fr) : null,
            ["loi_applicable"] = string.IsNullOrWhiteSpace(p.ContratsLoi) ? ContratsTypes.LoiParDefaut(s.Pays) : p.ContratsLoi,
            ["juridiction"] = (string.IsNullOrWhiteSpace(p.ContratsJuridiction) ? ContratsTypes.JuridictionParDefaut(s.Pays) : p.ContratsJuridiction) is var j
                && (j.StartsWith("le ") || j.StartsWith("les ")) ? "d" + (j.StartsWith("les ") ? "es " + j[4..] : "u " + j[3..]) : "de " + j,
            ["aujourd_hui"] = DateTime.Today.ToString("dd/MM/yyyy"),
        };
    }

    static int MoisEntre(DateOnly debut, DateOnly fin) => Math.Max(1, (fin.Year - debut.Year) * 12 + fin.Month - debut.Month + (fin.Day >= debut.Day - 1 ? 0 : -1) + 1);

    /// <summary>Texte complet (fusionné) et variables à compléter ; texte figé une fois signé.</summary>
    public async Task<(string Texte, List<string> Manquantes, List<string> Alertes)> Rendu(ContratCommercial c)
    {
        var alertes = new List<string>();
        if (c.TexteSigne != null) return (c.TexteSigne, [], alertes);
        var manquantes = new List<string>();
        var texte = RedactionContrat.Assembler(c.Titre, c.Preambule, c.Articles.OrderBy(a => a.Ordre).Select(a => (a.Titre, a.Texte)), await Valeurs(c), manquantes);
        var obligatoires = await db.ClausesContrat.AsNoTracking().Where(x => x.Obligatoire && x.Actif).Select(x => new { x.Code, x.Titre }).ToListAsync();
        if (c.ModeleId != null)
        {
            var codes = (await db.ModelesContrat.AsNoTracking().Where(m => m.Id == c.ModeleId).Select(m => m.Clauses).FirstOrDefaultAsync() ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries);
            foreach (var o in obligatoires.Where(o => codes.Contains(o.Code) && c.Articles.All(a => a.ClauseCode != o.Code)))
                alertes.Add($"Clause essentielle retirée : « {o.Titre} ».");
        }
        foreach (var v in c.Articles.SelectMany(a => RedactionContrat.Inconnues(a.Texte + " " + a.Titre)).Concat(RedactionContrat.Inconnues(c.Preambule)).Distinct())
            alertes.Add($"Variable inconnue : {{{{{v}}}}}.");
        return (texte, manquantes, alertes);
    }

    // ---------- Création et modification ----------

    public async Task<ContratCommercial> Creer(ContratCommercialSaisie s, string? login)
    {
        var p = await VerifierActif();
        var cat = s.CategorieId == null ? null : await db.CategoriesContrat.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.CategorieId);
        var modeleId = s.ModeleId ?? cat?.ModeleId;
        var modele = modeleId == null ? null : await db.ModelesContrat.AsNoTracking().FirstOrDefaultAsync(m => m.Id == modeleId);
        var nature = s.Nature ?? cat?.Nature ?? NatureContrat.Client;
        var c = new ContratCommercial
        {
            CreePar = login, ModeleId = modele?.Id, Titre = s.Titre ?? modele?.Titre ?? "Contrat", Nature = nature,
            RoleSociete = s.RoleSociete ?? (nature == NatureContrat.Fournisseur ? modele?.RoleClient : modele?.RoleFournisseur) ?? (nature == NatureContrat.Fournisseur ? "le Client" : "le Prestataire"),
            RoleTiers = s.RoleTiers ?? (nature == NatureContrat.Fournisseur ? modele?.RoleFournisseur : modele?.RoleClient) ?? (nature == NatureContrat.Fournisseur ? "le Prestataire" : "le Client"),
            Preambule = s.Preambule ?? modele?.Preambule ?? "",
            SignataireSociete = s.SignataireSociete ?? p.ContratsSignataire, QualiteSignataireSociete = s.QualiteSignataireSociete ?? p.ContratsQualiteSignataire,
            LieuSignature = s.LieuSignature ?? p.ContratsLieuSignature, Exemplaires = s.Exemplaires > 0 ? s.Exemplaires : p.ContratsExemplaires,
        };
        if (s.Articles is { Count: > 0 }) c.Articles = s.Articles.Select((a, i) => new ArticleContrat { Ordre = i + 1, Titre = a.Titre, Texte = a.Texte, ClauseCode = a.ClauseCode }).ToList();
        else if (modele != null)
        {
            var codes = modele.Clauses.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            var clauses = await db.ClausesContrat.AsNoTracking().Where(x => codes.Contains(x.Code) && x.Actif).ToDictionaryAsync(x => x.Code);
            c.Articles = codes.Where(clauses.ContainsKey).Select((code, i) => new ArticleContrat { Ordre = i + 1, Titre = clauses[code].Titre, Texte = clauses[code].Texte, ClauseCode = code }).ToList();
        }
        await Appliquer(c, s with { Nature = nature }, p);
        // le contact principal du tiers signe par défaut
        if (string.IsNullOrWhiteSpace(c.SignataireTiers))
        {
            var contact = await db.Contacts.AsNoTracking().Where(x => x.TierId == c.TierId).OrderByDescending(x => x.Principal).FirstOrDefaultAsync();
            if (contact != null) { c.SignataireTiers = string.Join(" ", new[] { contact.Civilite, contact.Nom }.Where(x => !string.IsNullOrWhiteSpace(x))); c.QualiteSignataireTiers ??= contact.Fonction; }
        }
        await using var tx = await db.Database.BeginTransactionAsync();
        c.Numero = await sequences.Suivant("CTC", c.DateDebut);
        db.ContratsCommerciaux.Add(c);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return c;
    }

    async Task Appliquer(ContratCommercial c, ContratCommercialSaisie s, Parametres p)
    {
        var t = await db.Tiers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == s.TierId) ?? throw new ErreurMetier("Choisissez le cocontractant.");
        if (string.IsNullOrWhiteSpace(s.Objet)) throw new ErreurMetier("L'objet du contrat est obligatoire.");
        if (s.DateFin != null && s.DateFin < s.DateDebut) throw new ErreurMetier("La date d'échéance précède la date de prise d'effet.");
        if (s.MontantHt < 0) throw new ErreurMetier("Le montant ne peut pas être négatif.");
        if (s.PreavisJours < 0) throw new ErreurMetier("Le préavis ne peut pas être négatif.");
        c.TierId = t.Id; c.Tier = null; c.Objet = s.Objet.Trim(); c.CategorieId = s.CategorieId; c.Nature = s.Nature ?? c.Nature;
        if (!string.IsNullOrWhiteSpace(s.Titre)) c.Titre = s.Titre.Trim();
        c.Reference = s.Reference; c.Langue = s.Langue ?? c.Langue;
        if (!string.IsNullOrWhiteSpace(s.RoleSociete)) c.RoleSociete = s.RoleSociete.Trim();
        if (!string.IsNullOrWhiteSpace(s.RoleTiers)) c.RoleTiers = s.RoleTiers.Trim();
        c.DateDebut = s.DateDebut; c.DureeMois = s.DureeMois is > 0 ? s.DureeMois : null;
        c.DateFin = s.DateFin ?? RedactionContrat.Echeance(s.DateDebut, c.DureeMois);
        c.ReconductionTacite = s.ReconductionTacite && c.DateFin != null; c.DureeReconductionMois = s.DureeReconductionMois is > 0 ? s.DureeReconductionMois : null;
        c.PreavisJours = s.PreavisJours; c.MontantHt = Montant.A3(s.MontantHt); c.TauxTvaId = s.TauxTvaId; c.ArticleId = s.ArticleId;
        c.Periodicite = c.Nature == NatureContrat.Client ? s.Periodicite : PeriodiciteContrat.Aucune;
        c.ProchaineFacturation = c.Periodicite == PeriodiciteContrat.Aucune ? null : s.ProchaineFacturation ?? c.ProchaineFacturation ?? c.DateDebut;
        c.DelaiPaiementJours = s.DelaiPaiementJours;
        if (s.SignataireSociete != null) c.SignataireSociete = s.SignataireSociete;
        if (s.QualiteSignataireSociete != null) c.QualiteSignataireSociete = s.QualiteSignataireSociete;
        if (s.SignataireTiers != null) c.SignataireTiers = s.SignataireTiers;
        if (s.QualiteSignataireTiers != null) c.QualiteSignataireTiers = s.QualiteSignataireTiers;
        if (s.LieuSignature != null) c.LieuSignature = s.LieuSignature;
        if (s.Exemplaires > 0) c.Exemplaires = s.Exemplaires;
        c.Responsable = s.Responsable; c.Notes = s.Notes;
        if (c.ArticleId != null && !await db.Articles.AnyAsync(a => a.Id == c.ArticleId)) throw new ErreurMetier("Article de facturation introuvable.");
        _ = p;
    }

    public async Task<ContratCommercial> Modifier(int id, ContratCommercialSaisie s)
    {
        var p = await VerifierActif();
        var c = await ChargerOuErreur(id);
        if (c.Statut != StatutContratCommercial.Brouillon) throw new ErreurMetier("Seul un contrat en rédaction (brouillon) se modifie : un contrat signé évolue par avenant.");
        await Appliquer(c, s, p);
        if (s.Preambule != null) c.Preambule = s.Preambule;
        if (s.Articles != null)
        {
            db.ArticlesContrat.RemoveRange(c.Articles);
            c.Articles = s.Articles.Where(a => !string.IsNullOrWhiteSpace(a.Titre) || !string.IsNullOrWhiteSpace(a.Texte))
                .Select((a, i) => new ArticleContrat { Ordre = i + 1, Titre = a.Titre.Trim(), Texte = a.Texte, ClauseCode = a.ClauseCode }).ToList();
        }
        c.ModifieLe = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return c;
    }

    public async Task Supprimer(int id)
    {
        await VerifierActif();
        var c = await ChargerOuErreur(id);
        if (c.Statut is not (StatutContratCommercial.Brouillon or StatutContratCommercial.Annule)) throw new ErreurMetier("Seul un brouillon ou un contrat annulé se supprime.");
        if (await db.Documents.AnyAsync(d => d.ContratCommercialId == id)) throw new ErreurMetier("Des factures ont été établies pour ce contrat.");
        if (await db.ContratsCommerciaux.AnyAsync(x => x.ContratParentId == id)) throw new ErreurMetier("Ce contrat a des avenants.");
        await using var tx = await db.Database.BeginTransactionAsync();
        await sequences.Liberer("CTC", c.Numero, c.DateDebut);
        await db.PiecesJointes.Where(x => x.Entite == "ContratCommercial" && x.EntiteId == id).ExecuteDeleteAsync();
        db.ContratsCommerciaux.Remove(c);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    public async Task<ContratCommercial> Dupliquer(int id, string? login)
    {
        var c = await ChargerOuErreur(id);
        if (c.EstAvenant) throw new ErreurMetier("Un avenant ne se duplique pas.");
        var s = Saisie(c) with { DateDebut = DateOnly.FromDateTime(DateTime.Today), DateFin = null, ProchaineFacturation = null };
        var copie = await Creer(s with { Articles = c.Articles.Select(a => new ArticleContratSaisie(a.Titre, a.Texte, a.ClauseCode)).ToList(), Preambule = c.Preambule }, login);
        copie.ModeleId = c.ModeleId;
        await db.SaveChangesAsync();
        return copie;
    }

    static ContratCommercialSaisie Saisie(ContratCommercial c) => new(c.TierId, c.Objet, c.CategorieId, c.ModeleId, c.Nature, c.Titre, c.Reference, c.Langue,
        c.RoleSociete, c.RoleTiers, c.DateDebut, c.DateFin, c.DureeMois, c.ReconductionTacite, c.DureeReconductionMois, c.PreavisJours, c.MontantHt,
        c.TauxTvaId, c.ArticleId, c.Periodicite, c.ProchaineFacturation, c.DelaiPaiementJours, c.SignataireSociete, c.QualiteSignataireSociete,
        c.SignataireTiers, c.QualiteSignataireTiers, c.LieuSignature, c.Exemplaires, c.Responsable, c.Notes);

    // ---------- Cycle de vie ----------

    void Controler(ContratCommercial c)
    {
        if (c.Articles.Count == 0) throw new ErreurMetier("Le contrat ne contient aucun article.");
        if (string.IsNullOrWhiteSpace(c.Objet)) throw new ErreurMetier("L'objet du contrat est obligatoire.");
    }

    public async Task<ContratCommercial> Soumettre(int id)
    {
        await VerifierActif();
        var c = await ChargerOuErreur(id);
        if (c.Statut != StatutContratCommercial.Brouillon) throw new ErreurMetier("Seul un brouillon se soumet à la revue.");
        Controler(c);
        c.Statut = StatutContratCommercial.EnRevue; c.CommentaireRevue = null;
        await db.SaveChangesAsync();
        return c;
    }

    public async Task<ContratCommercial> Approuver(int id, string? login)
    {
        await VerifierActif();
        var c = await ChargerOuErreur(id);
        if (c.Statut != StatutContratCommercial.EnRevue) throw new ErreurMetier("Seul un contrat en revue s'approuve.");
        if (c.CreePar != null && c.CreePar == login && !acces.EstAdmin)
            throw new ErreurMetier("Le rédacteur du contrat ne peut pas l'approuver lui-même : faites-le approuver par un autre utilisateur.");
        c.Statut = StatutContratCommercial.Approuve; c.ApprouvePar = login; c.ApprouveLe = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return c;
    }

    public async Task<ContratCommercial> Rejeter(int id, string? commentaire)
    {
        await VerifierActif();
        var c = await ChargerOuErreur(id);
        if (c.Statut is not (StatutContratCommercial.EnRevue or StatutContratCommercial.Approuve)) throw new ErreurMetier("Seul un contrat en revue ou approuvé (non signé) revient en rédaction.");
        c.Statut = StatutContratCommercial.Brouillon; c.CommentaireRevue = commentaire; c.ApprouvePar = null; c.ApprouveLe = null;
        await db.SaveChangesAsync();
        return c;
    }

    public async Task<ContratCommercial> Signer(int id, SignatureContrat s, string? login)
    {
        var p = await VerifierActif();
        var c = await ChargerOuErreur(id);
        var attendu = p.ContratsApprobation ? StatutContratCommercial.Approuve : StatutContratCommercial.Brouillon;
        if (c.Statut != attendu && c.Statut != StatutContratCommercial.Approuve)
            throw new ErreurMetier(p.ContratsApprobation ? "Le contrat doit être approuvé avant la signature (revue obligatoire)." : "Seul un contrat en rédaction ou approuvé se signe.");
        Controler(c);
        if (s.DateSignature > DateOnly.FromDateTime(DateTime.Today)) throw new ErreurMetier("La date de signature ne peut pas être future.");
        c.DateSignature = s.DateSignature;
        c.LieuSignature = s.LieuSignature ?? c.LieuSignature;
        c.SignataireSociete = s.SignataireSociete ?? c.SignataireSociete; c.QualiteSignataireSociete = s.QualiteSignataireSociete ?? c.QualiteSignataireSociete;
        c.SignataireTiers = s.SignataireTiers ?? c.SignataireTiers; c.QualiteSignataireTiers = s.QualiteSignataireTiers ?? c.QualiteSignataireTiers;
        var (texte, manquantes, _) = await Rendu(c);
        if (manquantes.Count > 0)
            throw new ErreurMetier("Complétez avant la signature : " + string.Join(", ", manquantes.Select(Libelle)) + ". Renseignez la fiche (société, tiers, contrat) ou retirez la mention du texte.");
        await using var tx = await db.Database.BeginTransactionAsync();
        c.TexteSigne = texte;
        c.Statut = StatutContratCommercial.EnVigueur;
        c.ModifieLe = DateTime.UtcNow;
        Historiser(c, c.EstAvenant ? "Signature de l'avenant" : "Signature", login);
        if (c.EstAvenant)
        {
            // l'avenant signé porte les nouvelles conditions du contrat modifié
            var parent = await db.ContratsCommerciaux.FirstAsync(x => x.Id == c.ContratParentId);
            parent.MontantHt = c.MontantHt; parent.TauxTvaId = c.TauxTvaId; parent.ArticleId = c.ArticleId; parent.Periodicite = c.Periodicite;
            parent.DateFin = c.DateFin ?? parent.DateFin; parent.DureeReconductionMois = c.DureeReconductionMois; parent.PreavisJours = c.PreavisJours;
            parent.ReconductionTacite = c.ReconductionTacite; parent.DelaiPaiementJours = c.DelaiPaiementJours;
            if (parent.Periodicite == PeriodiciteContrat.Aucune) parent.ProchaineFacturation = null;
            else parent.ProchaineFacturation ??= c.DateDebut;
            parent.Version++;
            if (parent.Statut == StatutContratCommercial.Expire && parent.DateFin >= DateOnly.FromDateTime(DateTime.Today)) parent.Statut = StatutContratCommercial.EnVigueur;
            db.VersionsContrat.Add(new VersionContrat { ContratId = parent.Id, Version = parent.Version, Utilisateur = login,
                Motif = $"Avenant n° {c.NumeroAvenant} ({c.Numero})", Contenu = texte });
            c.Periodicite = PeriodiciteContrat.Aucune; c.ProchaineFacturation = null;   // la facturation se fait sur le contrat modifié
        }
        else if (c.Periodicite != PeriodiciteContrat.Aucune) c.ProchaineFacturation ??= c.DateDebut;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return c;
    }

    static string Libelle(string variable) => RedactionContrat.Disponibles.FirstOrDefault(d => d.Cle == variable).Description ?? variable;

    void Historiser(ContratCommercial c, string motif, string? login)
    {
        db.VersionsContrat.Add(new VersionContrat { ContratId = c.Id, Version = c.Version, Utilisateur = login, Motif = motif,
            Contenu = c.TexteSigne ?? "" });
    }

    public async Task<ContratCommercial> Annuler(int id)
    {
        await VerifierActif();
        var c = await ChargerOuErreur(id);
        if (c.Statut is not (StatutContratCommercial.Brouillon or StatutContratCommercial.EnRevue or StatutContratCommercial.Approuve)) throw new ErreurMetier("Un contrat signé ne s'annule pas : résiliez-le.");
        c.Statut = StatutContratCommercial.Annule;
        await db.SaveChangesAsync();
        return c;
    }

    public async Task<ContratCommercial> Suspendre(int id, bool suspendre, string? login)
    {
        await VerifierActif();
        var c = await ChargerOuErreur(id);
        if (suspendre && c.Statut != StatutContratCommercial.EnVigueur) throw new ErreurMetier("Seul un contrat en vigueur se suspend.");
        if (!suspendre && c.Statut != StatutContratCommercial.Suspendu) throw new ErreurMetier("Ce contrat n'est pas suspendu.");
        c.Statut = suspendre ? StatutContratCommercial.Suspendu : StatutContratCommercial.EnVigueur;
        Historiser(c, suspendre ? "Suspension" : "Reprise", login);
        await db.SaveChangesAsync();
        return c;
    }

    public async Task<ContratCommercial> Resilier(int id, ResiliationContrat r, string? login)
    {
        await VerifierActif();
        var c = await ChargerOuErreur(id);
        if (c.Statut is not (StatutContratCommercial.EnVigueur or StatutContratCommercial.Suspendu)) throw new ErreurMetier("Seul un contrat en vigueur ou suspendu se résilie.");
        if (c.EstAvenant) throw new ErreurMetier("Résiliez le contrat principal, pas l'avenant.");
        if (string.IsNullOrWhiteSpace(r.Motif)) throw new ErreurMetier("Indiquez le motif de la résiliation.");
        if (r.Date < c.DateDebut) throw new ErreurMetier("La date de résiliation précède la prise d'effet.");
        c.Statut = StatutContratCommercial.Resilie; c.DateResiliation = r.Date; c.MotifResiliation = r.Motif.Trim();
        if (c.ProchaineFacturation != null && c.ProchaineFacturation > r.Date) c.ProchaineFacturation = null;
        Historiser(c, $"Résiliation au {r.Date:dd/MM/yyyy} : {c.MotifResiliation}", login);
        await db.ContratsCommerciaux.Where(x => x.ContratParentId == id && x.Statut != StatutContratCommercial.EnVigueur && x.Statut != StatutContratCommercial.Annule)
            .ExecuteUpdateAsync(x => x.SetProperty(a => a.Statut, StatutContratCommercial.Annule));
        await db.SaveChangesAsync();
        return c;
    }

    public async Task<ContratCommercial> Renouveler(int id, int? mois, string? login)
    {
        await VerifierActif();
        var c = await ChargerOuErreur(id);
        if (c.Statut is not (StatutContratCommercial.EnVigueur or StatutContratCommercial.Expire)) throw new ErreurMetier("Seul un contrat en vigueur ou expiré se renouvelle.");
        if (c.EstAvenant || c.DateFin == null) throw new ErreurMetier("Contrat sans échéance : rien à renouveler.");
        Reconduire(c, mois);
        Historiser(c, $"Renouvellement jusqu'au {c.DateFin:dd/MM/yyyy}", login);
        await db.SaveChangesAsync();
        return c;
    }

    static void Reconduire(ContratCommercial c, int? mois = null)
    {
        var duree = mois ?? c.DureeReconductionMois ?? c.DureeMois ?? 12;
        if (duree <= 0) throw new ErreurMetier("Durée de renouvellement invalide.");
        c.DateFin = c.DateFin!.Value.AddDays(1).AddMonths(duree).AddDays(-1);
        c.NbReconductions++;
        c.Version++;
        c.Statut = StatutContratCommercial.EnVigueur;
        if (c.Periodicite != PeriodiciteContrat.Aucune && c.ProchaineFacturation == null) c.ProchaineFacturation = c.DateFin.Value.AddMonths(-duree).AddDays(1);
    }

    public async Task<ContratCommercial> CreerAvenant(int id, string? login)
    {
        await VerifierActif();
        var c = await ChargerOuErreur(id);
        if (c.EstAvenant) throw new ErreurMetier("Un avenant se rattache au contrat principal.");
        if (c.Statut is not (StatutContratCommercial.EnVigueur or StatutContratCommercial.Suspendu or StatutContratCommercial.Expire)) throw new ErreurMetier("Seul un contrat signé reçoit un avenant.");
        if (await db.ContratsCommerciaux.AnyAsync(x => x.ContratParentId == id && (x.Statut == StatutContratCommercial.Brouillon || x.Statut == StatutContratCommercial.EnRevue || x.Statut == StatutContratCommercial.Approuve)))
            throw new ErreurMetier("Un avenant de ce contrat est déjà en cours de rédaction.");
        var modele = await db.ModelesContrat.AsNoTracking().FirstOrDefaultAsync(m => m.Code == "AVENANT");
        var n = await db.ContratsCommerciaux.CountAsync(x => x.ContratParentId == id) + 1;
        var codes = (modele?.Clauses ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        var clauses = await db.ClausesContrat.AsNoTracking().Where(x => codes.Contains(x.Code)).ToDictionaryAsync(x => x.Code);
        var a = new ContratCommercial
        {
            Numero = $"{c.Numero}-AV{n}", ContratParentId = c.Id, NumeroAvenant = n, CreePar = login, ModeleId = modele?.Id,
            Titre = $"Avenant n° {n} au contrat {c.Numero}", Objet = c.Objet, CategorieId = c.CategorieId, Nature = c.Nature, TierId = c.TierId,
            Langue = c.Langue, Reference = c.Reference, RoleSociete = c.RoleSociete, RoleTiers = c.RoleTiers,
            Preambule = modele?.Preambule ?? c.Preambule.Split("IL A ÉTÉ PRÉALABLEMENT")[0],
            Articles = codes.Where(clauses.ContainsKey).Select((x, i) => new ArticleContrat { Ordre = i + 1, Titre = clauses[x].Titre, Texte = clauses[x].Texte, ClauseCode = x }).ToList(),
            DateDebut = DateOnly.FromDateTime(DateTime.Today), DateFin = c.DateFin, DureeMois = null, ReconductionTacite = c.ReconductionTacite,
            DureeReconductionMois = c.DureeReconductionMois, PreavisJours = c.PreavisJours, MontantHt = c.MontantHt, TauxTvaId = c.TauxTvaId,
            ArticleId = c.ArticleId, Periodicite = c.Periodicite, DelaiPaiementJours = c.DelaiPaiementJours, SignataireSociete = c.SignataireSociete,
            QualiteSignataireSociete = c.QualiteSignataireSociete, SignataireTiers = c.SignataireTiers, QualiteSignataireTiers = c.QualiteSignataireTiers,
            LieuSignature = c.LieuSignature, Exemplaires = c.Exemplaires, Responsable = c.Responsable,
        };
        db.ContratsCommerciaux.Add(a);
        await db.SaveChangesAsync();
        return a;
    }

    // ---------- Échéancier : reconduction, expiration, facturation ----------

    /// <summary>Contrats échus : reconduction tacite (si le paramètre l'applique) ou expiration. Appelé chaque jour et à l'ouverture de la liste.</summary>
    public async Task<int> MajEcheances(DateOnly auj)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.ContratsActive) return 0;
        var echus = await db.ContratsCommerciaux.Where(c => c.ContratParentId == null && c.Statut == StatutContratCommercial.EnVigueur && c.DateFin != null && c.DateFin < auj).ToListAsync();
        foreach (var c in echus)
        {
            if (c.ReconductionTacite && p.ContratsReconductionAuto)
            {
                for (var i = 0; i < 100 && c.DateFin < auj; i++) Reconduire(c);
                db.VersionsContrat.Add(new VersionContrat { ContratId = c.Id, Version = c.Version, Utilisateur = "système",
                    Motif = $"Tacite reconduction jusqu'au {c.DateFin:dd/MM/yyyy}", Contenu = c.TexteSigne ?? "" });
            }
            else
            {
                c.Statut = StatutContratCommercial.Expire;
                db.VersionsContrat.Add(new VersionContrat { ContratId = c.Id, Version = c.Version, Utilisateur = "système", Motif = $"Expiré le {c.DateFin:dd/MM/yyyy}", Contenu = c.TexteSigne ?? "" });
            }
        }
        if (echus.Count > 0) await db.SaveChangesAsync();
        return echus.Count;
    }

    /// <summary>Facture brouillon de la prochaine période du contrat ; la date suivante avance d'une période.</summary>
    public async Task<Document> Facturer(int id, string? login)
    {
        await VerifierActif();
        var c = await ChargerOuErreur(id);
        if (c.Nature != NatureContrat.Client) throw new ErreurMetier("Seuls les contrats clients se facturent.");
        if (c.Statut != StatutContratCommercial.EnVigueur) throw new ErreurMetier("Seul un contrat en vigueur se facture.");
        if (c.Periodicite == PeriodiciteContrat.Aucune || c.ProchaineFacturation == null) throw new ErreurMetier("Aucune période à facturer pour ce contrat.");
        if (c.MontantHt <= 0) throw new ErreurMetier("Indiquez le montant HT facturé par période.");
        var (du, au) = RedactionContrat.Periode(c.ProchaineFacturation.Value, c.Periodicite, c.DateFin);
        var article = c.ArticleId == null ? null : await db.Articles.AsNoTracking().Include(a => a.Unite).FirstOrDefaultAsync(a => a.Id == c.ArticleId);
        var periode = c.Periodicite == PeriodiciteContrat.Unique ? "" : $" — période du {du:dd/MM/yyyy} au {au:dd/MM/yyyy}";
        var tauxId = c.TauxTvaId ?? article?.TauxTvaId;
        var saisie = new DocumentSaisie(TypeDocument.Facture, c.TierId, DateOnly.FromDateTime(DateTime.Today), null, null, null, c.Numero,
            c.Objet.Length > 200 ? c.Objet[..200] : c.Objet, 0, true, $"Facturation du contrat {c.Numero}{periode}.", null,
            [new LigneSaisie(article?.Id, article?.Code, (article?.Designation ?? c.Objet) + periode, article?.Unite?.Code, 1, c.MontantHt, 0, tauxId)]);
        var f = await documents.Creer(saisie, login);
        f.ContratCommercialId = c.Id;
        c.ProchaineFacturation = c.Periodicite == PeriodiciteContrat.Unique ? null : RedactionContrat.Suivante(du, c.Periodicite, c.DateResiliation ?? c.DateFin);
        await db.SaveChangesAsync();
        return f;
    }

    /// <summary>Facturation automatique (paramètre) : une facture brouillon par période échue de chaque contrat client en vigueur.</summary>
    public async Task<int> FacturerEchus(DateOnly auj)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.ContratsActive || !p.ContratsFacturationAuto) return 0;
        var ids = await db.ContratsCommerciaux.Where(c => c.ContratParentId == null && c.Statut == StatutContratCommercial.EnVigueur && c.Nature == NatureContrat.Client
            && c.Periodicite != PeriodiciteContrat.Aucune && c.MontantHt > 0 && c.ProchaineFacturation != null && c.ProchaineFacturation <= auj).Select(c => c.Id).ToListAsync();
        var n = 0;
        foreach (var id in ids)
            for (var i = 0; i < 24; i++)
            {
                var prochaine = await db.ContratsCommerciaux.AsNoTracking().Where(c => c.Id == id).Select(c => c.ProchaineFacturation).FirstAsync();
                if (prochaine == null || prochaine > auj) break;
                await Facturer(id, "système");
                n++;
            }
        return n;
    }

    /// <summary>Points d'attention : préavis à envoyer, échéances proches, contrats à renouveler, obligations en retard, périodes à facturer.</summary>
    public async Task<List<object>> Alertes(DateOnly auj)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        var r = new List<object>();
        var vigueur = await db.ContratsCommerciaux.AsNoTracking().Where(c => c.ContratParentId == null && c.Statut == StatutContratCommercial.EnVigueur && c.DateFin != null)
            .Select(c => new { c.Id, c.Numero, c.Objet, Tiers = c.Tier!.RaisonSociale, c.DateFin, c.PreavisJours, c.ReconductionTacite }).ToListAsync();
        foreach (var c in vigueur)
        {
            var limite = RedactionContrat.LimitePreavis(c.DateFin!.Value, c.PreavisJours);
            if (limite >= auj && limite <= auj.AddDays(p.ContratsAlerteJours))
                r.Add(new { Type = "Preavis", c.Id, c.Numero, c.Objet, c.Tiers, Date = limite,
                    Message = c.ReconductionTacite ? $"Reconduit tacitement le {c.DateFin.Value.AddDays(1):dd/MM/yyyy} sauf dénonciation avant le {limite:dd/MM/yyyy}"
                        : $"Échéance le {c.DateFin:dd/MM/yyyy} : décider du renouvellement avant le {limite:dd/MM/yyyy}" });
            else if (!c.ReconductionTacite && c.DateFin >= auj && c.DateFin <= auj.AddDays(p.ContratsAlerteJours))
                r.Add(new { Type = "Echeance", c.Id, c.Numero, c.Objet, c.Tiers, Date = c.DateFin.Value, Message = $"Prend fin le {c.DateFin:dd/MM/yyyy}" });
        }
        r.AddRange(await db.ContratsCommerciaux.AsNoTracking().Where(c => c.ContratParentId == null && c.Statut == StatutContratCommercial.Expire)
            .Select(c => new { Type = "Expire", c.Id, c.Numero, c.Objet, Tiers = c.Tier!.RaisonSociale, Date = c.DateFin!.Value, Message = "Expiré : à renouveler ou à clôturer" }).ToListAsync());
        r.AddRange(await db.ContratsCommerciaux.AsNoTracking().Where(c => c.Statut == StatutContratCommercial.EnVigueur && c.Periodicite != PeriodiciteContrat.Aucune
                && c.ProchaineFacturation != null && c.ProchaineFacturation <= auj)
            .Select(c => new { Type = "Facturation", c.Id, c.Numero, c.Objet, Tiers = c.Tier!.RaisonSociale, Date = c.ProchaineFacturation!.Value, Message = "Période à facturer" }).ToListAsync());
        r.AddRange(await db.EcheancesContrat.AsNoTracking().Where(e => !e.Fait && e.Date <= auj.AddDays(15))
            .Join(db.ContratsCommerciaux.Where(c => c.Statut == StatutContratCommercial.EnVigueur || c.Statut == StatutContratCommercial.Suspendu), e => e.ContratId, c => c.Id,
                (e, c) => new { Type = e.Date < auj ? "Retard" : "Obligation", c.Id, c.Numero, c.Objet, Tiers = c.Tier!.RaisonSociale, e.Date, Message = e.Libelle })
            .ToListAsync());
        r.AddRange(await db.ContratsCommerciaux.AsNoTracking().Where(c => c.Statut == StatutContratCommercial.EnRevue)
            .Select(c => new { Type = "Revue", c.Id, c.Numero, c.Objet, Tiers = c.Tier!.RaisonSociale, Date = DateOnly.FromDateTime(c.ModifieLe ?? c.CreeLe), Message = "En attente d'approbation" }).ToListAsync());
        return r;
    }
}

/// <summary>Tâche quotidienne : reconduction ou expiration des contrats échus, facturation automatique des périodes échues.</summary>
public class ContratsJob(IServiceScopeFactory scopes, ILogger<ContratsJob> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        try { await Task.Delay(TimeSpan.FromMinutes(2), stop); } catch (OperationCanceledException) { return; }
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var s = scope.ServiceProvider.GetRequiredService<ContratService>();
                var auj = DateOnly.FromDateTime(DateTime.Today);
                var n = await s.MajEcheances(auj);
                var f = await s.FacturerEchus(auj);
                if (n + f > 0) log.LogInformation("Contrats : {N} échéance(s) traitée(s), {F} facture(s) brouillon générée(s)", n, f);
            }
            catch (Exception ex) { log.LogError(ex, "Contrats : échéances"); }
            try { await Task.Delay(TimeSpan.FromHours(6), stop); } catch (OperationCanceledException) { return; }
        }
    }
}
