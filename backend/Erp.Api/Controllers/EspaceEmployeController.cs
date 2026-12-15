using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record DemandeAbsenceEspace(int TypeAbsenceId, DateOnly Du, DateOnly Au, bool DebutApresMidi, bool FinMatin, decimal? Heures, string? Motif);
public record DemandeEmployeSaisie(TypeDemandeEmploye Type, string Objet, string? Details, decimal? Montant, int? Mensualites);
public record TraitementDemande(StatutDemandeEmploye Statut, string? Reponse);
public record PretDepuisDemande(decimal Montant, decimal Mensualite, int DebutRetenue, string? Motif, DestinationPaiement? Paiement = null);
public record AccesEspace(string? Login, string? MotDePasse);
public record DocumentPourDemande(int ModeleId, bool Pdf, int? Annee, int? Mois = null);

/// <summary>
/// Espace employé (libre-service) : l'utilisateur connecté relié à une fiche employé consulte son profil, son solde de congés,
/// ses prêts, sa présence et ses bulletins validés, et envoie ses demandes (congé, autorisation, attestation, avance…).
/// Aucune donnée d'un autre employé n'est accessible : tout part de l'employé relié au compte connecté.
/// </summary>
[ApiController]
[Route("api/espace")]
public class EspaceEmployeController(ErpDbContext db, RhService rh, SequenceService sequences) : ControllerBase
{
    string Login => User.Identity?.Name ?? "";

    async Task<(Employe E, ParametresRh P)> Moi()
    {
        if (!await db.Parametres.AsNoTracking().AnyAsync(p => p.RhActive)) throw new ErreurMetier("Le module RH n'est pas activé.");
        var p = await rh.Parametres();
        if (!p.EspaceEmployeActif) throw new ErreurMetier("L'espace employé est désactivé (RH › Paramètres).");
        var uid = await db.Utilisateurs.AsNoTracking().Where(u => u.Login == Login && u.Actif).Select(u => (int?)u.Id).FirstOrDefaultAsync();
        var e = uid == null ? null : await db.Employes.AsNoTracking().Include(x => x.Service).Include(x => x.Fonction)
            .FirstOrDefaultAsync(x => x.UtilisateurId == uid && x.Statut != StatutEmploye.Sorti);
        if (e == null)
            throw new ErreurMetier("Votre compte n'est relié à aucune fiche employé : contactez le service RH.");
        return (e, p);
    }

    [HttpGet]
    public async Task<object> Accueil()
    {
        var (e, p) = await Moi();
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var solde = (await rh.Soldes(auj, [e.Id])).FirstOrDefault();
        var contrat = await db.ContratsTravail.AsNoTracking().Where(c => c.EmployeId == e.Id && c.Statut == StatutContrat.Actif)
            .OrderByDescending(c => c.DateDebut).Select(c => new { c.Numero, c.Type, c.DateDebut, c.DateFin, c.FinPeriodeEssai }).FirstOrDefaultAsync();
        var responsable = e.ResponsableId == null ? null
            : await db.Employes.AsNoTracking().Where(x => x.Id == e.ResponsableId).Select(x => x.Prenom + " " + x.Nom).FirstOrDefaultAsync();
        var absences = await db.DemandesAbsence.AsNoTracking().Include(d => d.TypeAbsence).Where(d => d.EmployeId == e.Id)
            .OrderByDescending(d => d.Du).Take(30)
            .Select(d => new { d.Id, d.Numero, Type = d.TypeAbsence!.Libelle, d.TypeAbsence.Couleur, d.Du, d.Au, d.Heures, d.NbJours, d.Statut, d.Motif, d.Reponse, d.CreeLe }).ToListAsync();
        var login = Login;
        var demandes = await db.DemandesEmploye.AsNoTracking().Where(d => d.EmployeId == e.Id).OrderByDescending(d => d.CreeLe).Take(30)
            .Select(d => new
            {
                d.Id, d.Numero, d.Type, d.Objet, d.Details, d.Montant, d.Mensualites, d.Statut, d.Reponse, d.CreeLe, d.TraiteLe,
                Pieces = db.PiecesJointes.Where(p => p.Entite == EntitePiece && p.EntiteId == d.Id).OrderBy(p => p.AjouteLe)
                    .Select(p => new { p.Id, p.NomFichier, p.Taille, p.AjouteLe, DeMoi = p.AjoutePar == login }).ToList(),
            }).ToListAsync();
        var paieActive = await db.Parametres.AsNoTracking().AnyAsync(x => x.PaieActive);
        var prets = paieActive
            ? await db.PretsSalaries.AsNoTracking().Where(x => x.EmployeId == e.Id && !x.Solde).OrderBy(x => x.Date)
                .Select(x => new { x.Id, x.Type, x.Date, x.Montant, x.Mensualite, x.Rembourse, Reste = x.Montant - x.Rembourse, x.Motif }).ToListAsync<object>()
            : [];
        var debutMois = new DateOnly(auj.Year, auj.Month, 1);
        var presence = await db.PresencesJour.AsNoTracking().Where(x => x.EmployeId == e.Id && x.Date >= debutMois && x.Date <= auj)
            .GroupBy(x => 1).Select(g => new
            {
                Presents = g.Count(x => x.Statut == StatutPresence.Present || x.Statut == StatutPresence.Retard),
                Retards = g.Count(x => x.RetardMin > 0), MinutesRetard = g.Sum(x => x.RetardMin),
                Absents = g.Count(x => x.Statut == StatutPresence.Absent), HeuresSupMin = g.Sum(x => x.HeuresSupMin),
                MinutesTravaillees = g.Sum(x => x.MinutesTravaillees),
            }).FirstOrDefaultAsync();
        return new
        {
            Employe = new
            {
                e.Id, e.Matricule, e.Civilite, e.Nom, e.Prenom, e.NomArabe, e.PhotoBase64, e.DateEmbauche, e.DateAnciennete, Service = e.Service?.Libelle,
                Fonction = e.Fonction?.Libelle, e.Categorie, e.Echelon, e.LieuTravail, Responsable = responsable, e.Email, e.EmailPro, e.Telephone, e.TelephonePro,
                e.Adresse, e.Ville, e.CodePostal, e.SituationFamiliale, e.EnfantsACharge, e.NumeroCnss, Rib = Masquer(e.Rib), e.Cin,
                e.UrgenceNom, e.UrgenceLien, e.UrgenceTelephone,
            },
            Contrat = contrat, Solde = solde, Absences = absences, Demandes = demandes, Prets = prets, Presence = presence,
            Parametres = new { p.EspaceBulletins, p.EspaceDemandesAbsence, p.EspaceMessage, p.EmailRh, p.ResponsableRh, PaieActive = paieActive },
            TypesAbsence = await db.TypesAbsence.AsNoTracking().Where(t => t.Actif).OrderBy(t => t.Libelle)
                .Select(t => new { t.Id, t.Code, t.Libelle, t.DecompteConges, t.JustificatifRequis }).ToListAsync(),
        };
    }

    static string? Masquer(string? rib) => string.IsNullOrWhiteSpace(rib) || rib.Length <= 6 ? rib : new string('•', rib.Length - 4) + rib[^4..];

    // ------------------------------------------------------------------ Congés et autorisations
    [HttpPost("absences")]
    public async Task<object> DemanderAbsence(DemandeAbsenceEspace s)
    {
        var (e, p) = await Moi();
        if (!p.EspaceDemandesAbsence) throw new ErreurMetier("Les demandes d'absence en ligne sont désactivées : adressez-vous au service RH.");
        if (s.Du < DateOnly.FromDateTime(DateTime.Today).AddDays(-30)) throw new ErreurMetier("Date trop ancienne : adressez-vous au service RH.");
        var d = await rh.EnregistrerDemande(null, new DemandeAbsenceSaisie(e.Id, s.TypeAbsenceId, s.Du, s.Au, s.DebutApresMidi, s.FinMatin, s.Heures, s.Motif), Login);
        return new { d.Id, d.Numero, d.NbJours };
    }

    /// <summary>L'employé retire une demande encore en attente.</summary>
    [HttpPost("absences/{id:int}/retirer")]
    public async Task<IActionResult> RetirerAbsence(int id)
    {
        var (e, _) = await Moi();
        var d = await db.DemandesAbsence.FirstOrDefaultAsync(x => x.Id == id && x.EmployeId == e.Id) ?? throw new ErreurMetier("Demande introuvable.");
        if (d.Statut != StatutDemandeAbsence.Demandee) throw new ErreurMetier("Demande déjà traitée : adressez-vous au service RH.");
        await rh.Decider(id, StatutDemandeAbsence.Annulee, "Retirée par l'employé", false, Login);
        return NoContent();
    }

    // ------------------------------------------------------------------ Autres demandes
    [HttpPost("demandes")]
    public async Task<object> Demander(DemandeEmployeSaisie s)
    {
        var (e, _) = await Moi();
        if (string.IsNullOrWhiteSpace(s.Objet)) throw new ErreurMetier("Indiquez l'objet de la demande.");
        if (s.Type is TypeDemandeEmploye.Avance or TypeDemandeEmploye.Pret && s.Montant is null or <= 0) throw new ErreurMetier("Indiquez le montant demandé.");
        if (await db.DemandesEmploye.CountAsync(d => d.EmployeId == e.Id && d.Statut == StatutDemandeEmploye.Envoyee) >= 10)
            throw new ErreurMetier("Vous avez déjà 10 demandes en attente.");
        var d = new DemandeEmploye
        {
            Numero = await sequences.Suivant("DEM", DateOnly.FromDateTime(DateTime.Today)), EmployeId = e.Id, Type = s.Type, Objet = s.Objet.Trim(),
            Details = s.Details?.Trim(), Montant = s.Montant, Mensualites = s.Mensualites, CreePar = Login,
        };
        db.DemandesEmploye.Add(d);
        await db.SaveChangesAsync();
        return new { d.Id, d.Numero };
    }

    [HttpPost("demandes/{id:int}/retirer")]
    public async Task<IActionResult> RetirerDemande(int id)
    {
        var (e, _) = await Moi();
        var d = await db.DemandesEmploye.FirstOrDefaultAsync(x => x.Id == id && x.EmployeId == e.Id) ?? throw new ErreurMetier("Demande introuvable.");
        if (d.Statut != StatutDemandeEmploye.Envoyee) throw new ErreurMetier("Demande déjà prise en charge : adressez-vous au service RH.");
        d.Statut = StatutDemandeEmploye.Annulee; d.TraiteLe = DateTime.UtcNow; d.TraitePar = Login;
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ------------------------------------------------------------------ Pièces jointes des demandes
    public const string EntitePiece = "DemandeEmploye";

    async Task<(PieceJointe P, DemandeEmploye D)> MaPiece(int pid, bool suivi)
    {
        var (e, _) = await Moi();
        var q = suivi ? db.PiecesJointes : db.PiecesJointes.AsNoTracking();
        var p = await q.FirstOrDefaultAsync(x => x.Id == pid && x.Entite == EntitePiece) ?? throw new ErreurMetier("Pièce jointe introuvable.");
        var d = await db.DemandesEmploye.AsNoTracking().FirstOrDefaultAsync(x => x.Id == p.EntiteId && x.EmployeId == e.Id) ?? throw new ErreurMetier("Pièce jointe introuvable.");
        return (p, d);
    }

    /// <summary>Document joint à une demande (réponse du service RH ou justificatif de l'employé) : seulement pour ses propres demandes.</summary>
    [HttpGet("pieces/{pid:int}")]
    public async Task<IActionResult> Piece(int pid, bool apercu = false)
    {
        var (p, _) = await MaPiece(pid, false);
        return PiecesJointesController.Servir(this, p, apercu);
    }

    /// <summary>L'employé joint un justificatif (copie de CIN, RIB, certificat…) à sa demande tant qu'elle n'est pas traitée.</summary>
    [HttpPost("demandes/{id:int}/pieces"), RequestSizeLimit(PiecesJointesController.TailleMax + 1024 * 1024)]
    public async Task<object> JoindrePiece(int id, IFormFile? fichier)
    {
        var (e, _) = await Moi();
        var d = await db.DemandesEmploye.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.EmployeId == e.Id) ?? throw new ErreurMetier("Demande introuvable.");
        if (d.Statut is not (StatutDemandeEmploye.Envoyee or StatutDemandeEmploye.EnCours))
            throw new ErreurMetier("Demande déjà traitée : adressez-vous au service RH.");
        if (await db.PiecesJointes.CountAsync(x => x.Entite == EntitePiece && x.EntiteId == id && x.AjoutePar == Login) >= 5)
            throw new ErreurMetier("5 pièces jointes au plus par demande.");
        var p = await PiecesJointesController.Lire(fichier, EntitePiece, id, Login);
        db.PiecesJointes.Add(p);
        await db.SaveChangesAsync();
        return new { p.Id, p.NomFichier };
    }

    [HttpDelete("pieces/{pid:int}")]
    public async Task<IActionResult> SupprimerPiece(int pid)
    {
        var (p, d) = await MaPiece(pid, true);
        if (p.AjoutePar != Login) throw new ErreurMetier("Seuls vos propres fichiers peuvent être retirés.");
        if (d.Statut != StatutDemandeEmploye.Envoyee) throw new ErreurMetier("Demande déjà prise en charge : adressez-vous au service RH.");
        db.PiecesJointes.Remove(p);
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ------------------------------------------------------------------ Bulletins
    [HttpGet("bulletins")]
    public async Task<object> Bulletins()
    {
        var (e, p) = await Moi();
        if (!p.EspaceBulletins || !await db.Parametres.AsNoTracking().AnyAsync(x => x.PaieActive)) return Array.Empty<object>();
        return await db.BulletinsPaie.AsNoTracking().Where(b => b.EmployeId == e.Id && b.Statut == StatutBulletin.Valide)
            .OrderByDescending(b => b.Annee).ThenByDescending(b => b.Mois)
            .Select(b => new { b.Id, b.Annee, b.Mois, b.Brut, b.NetAPayer, b.Paye }).ToListAsync();
    }

    [HttpGet("bulletins/{id:int}")]
    public async Task<object> Bulletin(int id)
    {
        var (e, p) = await Moi();
        if (!p.EspaceBulletins) throw new ErreurMetier("La consultation des bulletins est désactivée.");
        var b = await db.BulletinsPaie.AsNoTracking().Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id && x.EmployeId == e.Id && x.Statut == StatutBulletin.Valide)
                ?? throw new ErreurMetier("Bulletin introuvable.");
        b.Lignes = b.Lignes.OrderBy(l => l.Ordre).ThenBy(l => l.Id).ToList();
        var cumul = await db.BulletinsPaie.AsNoTracking().Where(x => x.EmployeId == e.Id && x.Annee == b.Annee && x.Mois <= b.Mois && x.Statut == StatutBulletin.Valide)
            .GroupBy(x => 1).Select(g => new { Brut = g.Sum(x => x.Brut), Cnss = g.Sum(x => x.CnssSalarie), Imposable = g.Sum(x => x.NetImposable), Irpp = g.Sum(x => x.Irpp),
                Css = g.Sum(x => x.Css), Net = g.Sum(x => x.NetAPayer) }).FirstOrDefaultAsync();
        var solde = (await rh.Soldes(new DateOnly(b.Annee, b.Mois, 1).AddMonths(1).AddDays(-1), [e.Id])).FirstOrDefault();
        return new { Bulletin = b, Cumul = cumul, SoldeConges = solde?.Solde, Societe = await db.Societes.AsNoTracking().FirstOrDefaultAsync(), Rh = p };
    }

    /// <summary>Données du badge de l'employé connecté.</summary>
    [HttpGet("badge")]
    public async Task<object> Badge()
    {
        var (e, _) = await Moi();
        return await BadgesController.Donnees(db, rh, [e.Id]);
    }
}

// ====================================================================== RH : demandes des employés, accès à l'espace, badges
[ApiController]
[Route("api/rh")]
[Module(Modules.Rh)]
public class DemandesEmployeController(ErpDbContext db, PaieService paie, OrdresPaiementService ordres, DocumentsRh documents, Droits droits) : ControllerBase
{
    static readonly PasswordHasher<Utilisateur> Hasher = new();
    string Login => User.Identity?.Name ?? "";

    [HttpGet("demandes-employes")]
    public async Task<object> Liste(StatutDemandeEmploye? statut, int? employeId, bool toutes = false) => await db.DemandesEmploye.AsNoTracking().Include(d => d.Employe)
        .Where(d => (employeId == null || d.EmployeId == employeId) && (statut == null ? (toutes || d.Statut == StatutDemandeEmploye.Envoyee || d.Statut == StatutDemandeEmploye.EnCours) : d.Statut == statut))
        .OrderByDescending(d => d.CreeLe).Take(500)
        .Select(d => new
        {
            d.Id, d.Numero, d.EmployeId, Employe = d.Employe!.Prenom + " " + d.Employe.Nom, d.Employe.Matricule, d.Type, d.Objet, d.Details, d.Montant, d.Mensualites,
            d.Statut, d.Reponse, d.TraitePar, d.TraiteLe, d.PretSalarieId, d.CreeLe, ModeSalaire = d.Employe.ModePaiementSalaire,
            NbPieces = db.PiecesJointes.Count(p => p.Entite == EspaceEmployeController.EntitePiece && p.EntiteId == d.Id),
            PretMontant = db.PretsSalaries.Where(p => p.Id == d.PretSalarieId).Select(p => (decimal?)p.Montant).FirstOrDefault(),
            Ordre = db.OrdresPaiement.Where(o => (o.DemandeEmployeId == d.Id || (d.PretSalarieId != null && o.PretSalarieId == d.PretSalarieId)) && o.Statut != StatutOrdrePaiement.Annule)
                .OrderByDescending(o => o.Id).Select(o => new { o.Id, o.Numero, o.Statut, o.Mode, o.MotifRejet, o.PayeLe }).FirstOrDefault(),
        }).ToListAsync();

    [HttpGet("demandes-employes/compteur")]
    public async Task<object> Compteur() => new
    {
        Demandes = await db.DemandesEmploye.CountAsync(d => d.Statut == StatutDemandeEmploye.Envoyee),
        Absences = await db.DemandesAbsence.CountAsync(d => d.Statut == StatutDemandeAbsence.Demandee),
    };

    [HttpPost("demandes-employes/{id:int}/traiter"), Droit(ActionDroit.Modifier)]
    public async Task<object> Traiter(int id, TraitementDemande t)
    {
        var d = await db.DemandesEmploye.FindAsync(id) ?? throw new ErreurMetier("Demande introuvable.");
        if (d.Statut is StatutDemandeEmploye.Annulee) throw new ErreurMetier("Demande retirée par l'employé.");
        if (t.Statut is StatutDemandeEmploye.Envoyee or StatutDemandeEmploye.Annulee) throw new ErreurMetier("Statut invalide.");
        if (t.Statut == StatutDemandeEmploye.Refusee && string.IsNullOrWhiteSpace(t.Reponse)) throw new ErreurMetier("Indiquez le motif du refus.");
        d.Statut = t.Statut; d.Reponse = t.Reponse?.Trim(); d.TraitePar = Login; d.TraiteLe = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return new { d.Id, d.Statut };
    }

    /// <summary>
    /// Remplit un modèle Word des paramètres RH (attestation, certificat, fiche individuelle…) pour l'employé de la demande
    /// et le joint à la réponse, en Word ou en PDF : l'employé le télécharge depuis son espace.
    /// </summary>
    [HttpPost("demandes-employes/{id:int}/document"), Droit(ActionDroit.Modifier)]
    public async Task<object> JoindreDocument(int id, DocumentPourDemande s)
    {
        var d = await db.DemandesEmploye.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Demande introuvable.");
        if (d.Statut == StatutDemandeEmploye.Annulee) throw new ErreurMetier("Demande retirée par l'employé.");
        var (fichier, nom) = await documents.PourEmploye(s.ModeleId, d.EmployeId, s.Annee, s.Mois);
        var p = new PieceJointe { Entite = EspaceEmployeController.EntitePiece, EntiteId = id, NomFichier = nom, TypeMime = DocumentsRh.TypeDocx, AjoutePar = Login };
        if (s.Pdf) { fichier = await DocumentsRh.EnPdf(fichier); p.NomFichier = Path.ChangeExtension(nom, ".pdf"); p.TypeMime = "application/pdf"; }
        p.Contenu = fichier; p.Taille = fichier.Length;
        db.PiecesJointes.Add(p);
        await db.SaveChangesAsync();
        return new { p.Id, p.NomFichier };
    }

    /// <summary>Accorde l'avance ou le prêt demandé : crée la fiche de prêt (retenue automatique en paie) et clôt la demande.</summary>
    [HttpPost("demandes-employes/{id:int}/pret"), Droit(ActionDroit.Modifier)]
    public async Task<object> CreerPret(int id, PretDepuisDemande s)
    {
        await paie.VerifierActif();
        // Avance et ordre de paiement ensemble : un ordre refusé (caisse manquante…) n'enregistre pas l'avance
        await using var tx = await db.Database.BeginTransactionAsync();
        var d = await db.DemandesEmploye.FindAsync(id) ?? throw new ErreurMetier("Demande introuvable.");
        if (d.PretSalarieId != null) throw new ErreurMetier("Le prêt de cette demande est déjà créé.");
        if (s.Montant <= 0 || s.Mensualite <= 0) throw new ErreurMetier("Montant et mensualité positifs.");
        var p = new PretSalarie
        {
            EmployeId = d.EmployeId, Type = d.Type == TypeDemandeEmploye.Pret ? TypePret.Pret : TypePret.Avance, Date = DateOnly.FromDateTime(DateTime.Today),
            Montant = Montant.A3(s.Montant), Mensualite = Montant.A3(Math.Min(s.Mensualite, s.Montant)), DebutRetenue = s.DebutRetenue,
            Motif = string.IsNullOrWhiteSpace(s.Motif) ? $"Demande {d.Numero}" : s.Motif, Utilisateur = Login,
        };
        db.PretsSalaries.Add(p);
        await db.SaveChangesAsync();
        d.PretSalarieId = p.Id; d.Statut = StatutDemandeEmploye.Traitee; d.TraitePar = Login; d.TraiteLe = DateTime.UtcNow;
        d.Reponse ??= $"Accordé : {p.Montant:0.000}, retenue de {p.Mensualite:0.000} par mois à partir de {p.DebutRetenue % 100:00}/{p.DebutRetenue / 100}.";
        await db.SaveChangesAsync();
        // Ordre de paiement transmis à la caisse ou à la banque dans la foulée (sinon plus tard depuis la demande ou l'avance)
        OrdrePaiement? o = null;
        if (s.Paiement != null) o = await ordres.DepuisOrigine(new OrdreDepuisOrigine(p.Id, null, null, null, s.Paiement));
        await tx.CommitAsync();
        return new { p.Id, Ordre = o == null ? null : new { o.Id, o.Numero } };
    }

    /// <summary>Crée (ou réactive) le compte de l'employé pour l'espace employé, ou relie un compte existant.</summary>
    [HttpPost("employes/{id:int}/acces-espace"), Droit(ActionDroit.Modifier)]
    public async Task<object> DonnerAcces(int id, AccesEspace a)
    {
        var e = await db.Employes.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Employé introuvable.");
        var login = (a.Login ?? "").Trim();
        if (login == "") login = !string.IsNullOrWhiteSpace(e.EmailPro) ? e.EmailPro.Trim().ToLowerInvariant() : e.Matricule.ToLowerInvariant();
        var u = e.UtilisateurId == null ? null : await db.Utilisateurs.FirstOrDefaultAsync(x => x.Id == e.UtilisateurId);
        var admin = await droits.EstAdmin();
        if (u == null && (u = await db.Utilisateurs.FirstOrDefaultAsync(x => x.Login.ToLower() == login.ToLower())) != null)
        {
            // Relier un compte existant (non créé ici) : réservé à l'administrateur, et jamais un compte administrateur.
            // Sinon, un utilisateur RH pourrait s'approprier n'importe quel compte en le reliant à un employé et en fixant son mot de passe.
            if (u.Role == RoleUtilisateur.Admin) throw new ErreurMetier($"« {u.Login} » est un compte administrateur : il ne peut pas servir d'accès à l'espace employé. Choisissez un autre identifiant.");
            if (!admin) throw new ErreurMetier($"Un compte « {u.Login} » existe déjà : choisissez un autre identifiant, ou demandez à un administrateur de le relier.");
        }
        if (u != null && await db.Employes.AnyAsync(x => x.UtilisateurId == u.Id && x.Id != id))
            throw new ErreurMetier($"Le compte « {u.Login} » est déjà relié à un autre employé.");
        // Un compte qui a d'autres droits que l'espace employé (administrateur ou profil de droits) ne se réactive
        // ni ne change de mot de passe depuis la fiche employé : Paramétrage › Utilisateurs.
        if (u != null && (!u.Actif || !string.IsNullOrWhiteSpace(a.MotDePasse)) && await Privilegie(u) && !(admin && u.Role != RoleUtilisateur.Admin))
            throw new ErreurMetier($"Le compte « {u.Login} » a des droits sur l'ERP : réactivez-le ou changez son mot de passe depuis Paramétrage › Utilisateurs.");
        string? mdp = null;
        if (u == null)
        {
            mdp = string.IsNullOrWhiteSpace(a.MotDePasse) ? MotDePasseTemporaire() : a.MotDePasse;
            if (mdp.Length < 8) throw new ErreurMetier("Mot de passe : 8 caractères minimum.");
            u = new Utilisateur { Login = login, NomComplet = e.NomComplet, Role = RoleUtilisateur.Utilisateur, Actif = true, MotDePasseAChanger = true };
            u.PasswordHash = Hasher.HashPassword(u, mdp);
            db.Utilisateurs.Add(u);
            await db.SaveChangesAsync();
        }
        else
        {
            u.Actif = true;
            if (!string.IsNullOrWhiteSpace(a.MotDePasse))
            {
                if (a.MotDePasse.Length < 8) throw new ErreurMetier("Mot de passe : 8 caractères minimum.");
                mdp = a.MotDePasse; u.PasswordHash = Hasher.HashPassword(u, mdp); u.MotDePasseAChanger = true;
            }
        }
        e.UtilisateurId = u.Id;
        await db.SaveChangesAsync();
        return new { u.Id, u.Login, MotDePasse = mdp };
    }

    /// <summary>Nouveau mot de passe temporaire pour le compte de l'employé.</summary>
    [HttpPost("employes/{id:int}/acces-espace/reinitialiser"), Droit(ActionDroit.Modifier)]
    public async Task<object> Reinitialiser(int id)
    {
        var e = await db.Employes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Employé introuvable.");
        var u = await db.Utilisateurs.FirstOrDefaultAsync(x => x.Id == e.UtilisateurId) ?? throw new ErreurMetier("Aucun compte relié.");
        if (u.Role == RoleUtilisateur.Admin) throw new ErreurMetier("Compte administrateur : changez son mot de passe depuis Paramétrage › Utilisateurs.");
        if (await Privilegie(u) && !await droits.EstAdmin())
            throw new ErreurMetier($"Le compte « {u.Login} » a des droits sur l'ERP : changez son mot de passe depuis Paramétrage › Utilisateurs.");
        var mdp = MotDePasseTemporaire();
        u.PasswordHash = Hasher.HashPassword(u, mdp);
        u.MotDePasseAChanger = true;
        await db.SaveChangesAsync();
        return new { u.Login, MotDePasse = mdp };
    }

    /// <summary>Retire l'accès : le compte est délié, et désactivé s'il ne servait qu'à l'espace employé (aucun profil de droits).</summary>
    [HttpDelete("employes/{id:int}/acces-espace"), Droit(ActionDroit.Modifier)]
    public async Task<IActionResult> RetirerAcces(int id)
    {
        var e = await db.Employes.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Employé introuvable.");
        if (e.UtilisateurId is int uid && await db.Utilisateurs.Include(x => x.ProfilsSupplementaires).FirstOrDefaultAsync(x => x.Id == uid) is { } u
            && u.Role != RoleUtilisateur.Admin && u.ProfilId == null && u.ProfilsSupplementaires.Count == 0)
            u.Actif = false;
        e.UtilisateurId = null;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("employes/{id:int}/acces-espace")]
    public async Task<object> Acces(int id)
    {
        var e = await db.Employes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Employé introuvable.");
        var u = e.UtilisateurId == null ? null : await db.Utilisateurs.AsNoTracking().Where(x => x.Id == e.UtilisateurId)
            .Select(x => new { x.Id, x.Login, x.Actif, x.Role, AvecDroits = x.ProfilId != null || x.Role == RoleUtilisateur.Admin }).FirstOrDefaultAsync();
        return new { Compte = u, LoginPropose = !string.IsNullOrWhiteSpace(e.EmailPro) ? e.EmailPro.Trim().ToLowerInvariant() : e.Matricule.ToLowerInvariant() };
    }

    /// <summary>Compte administrateur ou doté d'un profil de droits (principal ou supplémentaire).</summary>
    async Task<bool> Privilegie(Utilisateur u) =>
        u.Role == RoleUtilisateur.Admin || u.ProfilId != null || await db.UtilisateurProfils.AnyAsync(x => x.UtilisateurId == u.Id);

    static string MotDePasseTemporaire()
    {
        const string car = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";
        return "Erp-" + new string(Enumerable.Range(0, 8).Select(_ => car[System.Security.Cryptography.RandomNumberGenerator.GetInt32(car.Length)]).ToArray());
    }
}

[ApiController]
[Route("api/rh/badges")]
[Module(Modules.Rh)]
public class BadgesController(ErpDbContext db, RhService rh) : ControllerBase
{
    /// <summary>Données des badges à imprimer (modèle des paramètres RH, société, employés).</summary>
    [HttpGet]
    public async Task<object> Badges(string ids)
    {
        var liste = ids.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out var n) ? n : 0).Where(x => x > 0).Distinct().ToList();
        if (liste.Count == 0) throw new ErreurMetier("Aucun employé choisi.");
        if (liste.Count > 500) throw new ErreurMetier("500 badges au plus par impression.");
        return await Donnees(db, rh, liste);
    }

    public static async Task<object> Donnees(ErpDbContext db, RhService rh, List<int> ids)
    {
        var employes = await db.Employes.AsNoTracking().Include(e => e.Service).Include(e => e.Fonction).Where(e => ids.Contains(e.Id))
            .Select(e => new
            {
                e.Id, e.Matricule, e.Civilite, e.Nom, e.Prenom, e.NomArabe, e.PhotoBase64, Service = e.Service != null ? e.Service.Libelle : null,
                Fonction = e.Fonction != null ? e.Fonction.Libelle : null, e.GroupeSanguin, e.DateEmbauche, e.CodePointeuse, e.CarteRfid,
                e.UrgenceNom, e.UrgenceTelephone, e.Statut,
            }).ToListAsync();
        var s = await db.Societes.AsNoTracking().FirstOrDefaultAsync();
        return new
        {
            Modele = await rh.Parametres(),
            Societe = s == null ? null : new { s.RaisonSociale, s.LogoBase64, s.Adresse, s.CodePostal, s.Ville, s.Telephone, s.SiteWeb, s.Email },
            Employes = employes.OrderBy(e => ids.IndexOf(e.Id)),
        };
    }
}
