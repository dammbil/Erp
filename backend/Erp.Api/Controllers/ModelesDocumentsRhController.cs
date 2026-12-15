using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

/// <summary>Modèles Word des documents RH (Paramètres RH › Modèles de documents) et édition des documents remplis.</summary>
[ApiController]
[Route("api/rh/modeles-documents")]
[Module(Modules.Rh)]
public class ModelesDocumentsRhController(ErpDbContext db, DocumentsRh documents) : ControllerBase
{
    string Login => User.Identity?.Name ?? "";

    static object Resume(ModeleDocumentRh m) => new { m.Id, m.Type, m.Libelle, m.NomFichier, m.Taille, m.ParDefaut, m.Actif, m.Notes, m.Utilisateur, m.ModifieLe };

    /// <summary>Modèles (sans leur contenu) : lisible par tous les écrans qui proposent l'édition d'un document.</summary>
    [HttpGet, LectureLibre]
    public async Task<object> Liste(TypeDocumentRh? type, bool actifs = false) =>
        (await db.ModelesDocumentsRh.AsNoTracking().Where(m => (type == null || m.Type == type) && (!actifs || m.Actif))
            .OrderBy(m => m.Type).ThenByDescending(m => m.ParDefaut).ThenBy(m => m.Libelle)
            .Select(m => new { m.Id, m.Type, m.Libelle, m.NomFichier, m.Taille, m.ParDefaut, m.Actif, m.Notes, m.Utilisateur, m.ModifieLe }).ToListAsync());

    /// <summary>Types de documents et disponibilité de la conversion PDF sur le serveur.</summary>
    [HttpGet("types"), LectureLibre]
    public object Types() => new { Types = DocumentsRh.Libelles.Select(t => new { Type = t.Key, Libelle = t.Value }), Pdf = DocumentsRh.LibreOffice() != null };

    [HttpGet("champs"), LectureLibre]
    public object Champs(TypeDocumentRh? type) =>
        (type == null ? DocumentsRh.Catalogue : DocumentsRh.ChampsDe(type.Value)).Select(c => new { c.Nom, c.Groupe, c.Libelle, c.Exemple, c.Types });

    [HttpGet("exemple/{type}")]
    public IActionResult Exemple(TypeDocumentRh type) =>
        File(DocumentsRh.Exemple(type), DocumentsRh.TypeDocx, $"modele-{type.ToString().ToLowerInvariant()}.docx");

    [HttpGet("{id:int}/fichier")]
    public async Task<IActionResult> Fichier(int id)
    {
        var m = await db.ModelesDocumentsRh.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Modèle introuvable.");
        return File(m.Contenu, DocumentsRh.TypeDocx, m.NomFichier);
    }

    static async Task<byte[]> Lire(IFormFile? fichier)
    {
        if (fichier == null || fichier.Length == 0) throw new ErreurMetier("Choisissez le fichier Word du modèle (.docx).");
        if (!fichier.FileName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
            throw new ErreurMetier("Le modèle doit être un document Word .docx (dans Word : Fichier › Enregistrer sous › Document Word).");
        if (fichier.Length > DocumentsRh.TailleMax) throw new ErreurMetier("Fichier trop volumineux (5 Mo au plus) : réduisez les images du modèle.");
        using var ms = new MemoryStream();
        await fichier.CopyToAsync(ms);
        return ms.ToArray();
    }

    async Task ParDefautUnique(ModeleDocumentRh m)
    {
        if (!m.ParDefaut) return;
        foreach (var autre in await db.ModelesDocumentsRh.Where(x => x.Type == m.Type && x.Id != m.Id && x.ParDefaut).ToListAsync()) autre.ParDefaut = false;
    }

    /// <summary>Import d'un modèle : renvoie le modèle et les remarques sur ses champs.</summary>
    [HttpPost, Droit(ActionDroit.Creer), RequestSizeLimit(6_000_000)]
    public async Task<object> Importer(IFormFile? fichier, [FromForm] TypeDocumentRh type, [FromForm] string? libelle, [FromForm] bool parDefaut, [FromForm] string? notes)
    {
        var contenu = await Lire(fichier);
        var remarques = DocumentsRh.Controler(contenu, type);
        var m = new ModeleDocumentRh
        {
            Type = type, Libelle = string.IsNullOrWhiteSpace(libelle) ? Path.GetFileNameWithoutExtension(fichier!.FileName) : libelle.Trim(),
            NomFichier = Path.GetFileName(fichier!.FileName), Contenu = contenu, Taille = contenu.Length, Notes = notes,
            ParDefaut = parDefaut || !await db.ModelesDocumentsRh.AnyAsync(x => x.Type == type && x.Actif), Utilisateur = Login, ModifieLe = DateTime.UtcNow,
        };
        db.ModelesDocumentsRh.Add(m);
        await ParDefautUnique(m);
        await db.SaveChangesAsync();
        return new { Modele = Resume(m), Remarques = remarques };
    }

    /// <summary>Modification du libellé, du type, des options, et remplacement éventuel du fichier.</summary>
    [HttpPost("{id:int}"), Droit(ActionDroit.Modifier), RequestSizeLimit(6_000_000)]
    public async Task<object> Modifier(int id, IFormFile? fichier, [FromForm] TypeDocumentRh type, [FromForm] string? libelle, [FromForm] bool parDefaut,
        [FromForm] bool actif, [FromForm] string? notes)
    {
        var m = await db.ModelesDocumentsRh.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Modèle introuvable.");
        if (fichier != null && fichier.Length > 0)
        {
            m.Contenu = await Lire(fichier);
            m.Taille = m.Contenu.Length;
            m.NomFichier = Path.GetFileName(fichier.FileName);
        }
        var remarques = DocumentsRh.Controler(m.Contenu, type);
        m.Type = type;
        if (!string.IsNullOrWhiteSpace(libelle)) m.Libelle = libelle.Trim();
        m.ParDefaut = parDefaut && actif; m.Actif = actif; m.Notes = notes; m.Utilisateur = Login; m.ModifieLe = DateTime.UtcNow;
        await ParDefautUnique(m);
        await db.SaveChangesAsync();
        return new { Modele = Resume(m), Remarques = remarques };
    }

    [HttpDelete("{id:int}"), Droit(ActionDroit.Supprimer)]
    public async Task<IActionResult> Supprimer(int id)
    {
        var m = await db.ModelesDocumentsRh.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Modèle introuvable.");
        db.ModelesDocumentsRh.Remove(m);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Document rempli, en Word ou en PDF (format=pdf, si LibreOffice est installé sur le serveur).</summary>
    async Task<IActionResult> Docx((byte[] Fichier, string Nom) r)
    {
        if (!string.Equals(Request.Query["format"], "pdf", StringComparison.OrdinalIgnoreCase)) return File(r.Fichier, DocumentsRh.TypeDocx, r.Nom);
        var pdf = await DocumentsRh.EnPdf(r.Fichier);
        Response.Headers.ContentDisposition = $"inline; filename*=UTF-8''{Uri.EscapeDataString(Path.ChangeExtension(r.Nom, ".pdf"))}";
        return File(pdf, "application/pdf");
    }

    // ───────────── Édition d'un document rempli ─────────────

    [HttpGet("{id:int}/employe/{employeId:int}")]
    public async Task<IActionResult> PourEmploye(int id, int employeId, int? annee, int? mois) => await Docx(await documents.PourEmploye(id, employeId, annee, mois));

    [HttpGet("{id:int}/contrat/{contratId:int}")]
    public async Task<IActionResult> PourContrat(int id, int contratId) => await Docx(await documents.PourContrat(id, contratId));

    [HttpGet("{id:int}/sanction/{sanctionId:int}")]
    public async Task<IActionResult> PourSanction(int id, int sanctionId) => await Docx(await documents.PourSanction(id, sanctionId));

    [HttpGet("{id:int}/bulletin/{bulletinId:int}"), Module(Modules.RhPaie)]
    public async Task<IActionResult> PourBulletin(int id, int bulletinId) => await Docx(await documents.PourBulletin(id, bulletinId));

    /// <summary>Certificat de retenue : relève de la paie (le droit sur la paie est contrôlé).</summary>
    [HttpGet("{id:int}/retenue/{employeId:int}"), Module(Modules.RhPaie)]
    public async Task<IActionResult> PourRetenue(int id, int employeId, int? annee) => await Docx(await documents.PourEmploye(id, employeId, annee));
}
