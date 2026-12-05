using Erp.Api.Data;
using Erp.Api.Services;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record TestCommunication(CanalMessage Canal, string Destinataire);
public record RelanceGroupee(List<int> TierIds, bool Email, bool Sms, string? Langue);
public record ModeleMessageSaisie(string Code, string Libelle, ObjetMessage Objet, CanalMessage Canal, string Langue, string? Sujet, string Corps, bool ParDefaut, bool Actif);

/// <summary>Module Communication : envoi d'emails et de SMS, journal, relances, modèles, configuration testée.</summary>
[ApiController]
[Route("api/communication")]
[Module(Modules.Communication)]
public class CommunicationController(ErpDbContext db, CommunicationService service) : ControllerBase
{
    static DateOnly Auj => DateOnly.FromDateTime(DateTime.Today);

    static object Resume(MessageCommunication m) => new
    {
        m.Id, m.Canal, m.Objet, m.Statut, m.TierId, Tiers = m.Tier?.RaisonSociale, m.Destinataire, m.NomDestinataire, m.Sujet,
        Apercu = m.Corps.Length > 140 ? m.Corps[..140] + "…" : m.Corps, m.Reference, m.SourceType, m.SourceId, m.Origine, m.Erreur,
        m.CreePar, m.CreeLe, m.EnvoyeLe, m.NbSegments, m.Tentatives,
    };

    [HttpGet]
    public async Task<object> Journal(CanalMessage? canal, StatutMessage? statut, ObjetMessage? objet, int? tierId, string? sourceType, int? sourceId,
        DateOnly? du, DateOnly? au, string? q, int page = 1)
    {
        await service.VerifierActif();
        var r = db.MessagesCommunication.AsNoTracking().Include(m => m.Tier).AsQueryable();
        if (canal != null) r = r.Where(m => m.Canal == canal);
        if (statut != null) r = r.Where(m => m.Statut == statut);
        if (objet != null) r = r.Where(m => m.Objet == objet);
        if (tierId != null) r = r.Where(m => m.TierId == tierId);
        if (sourceType != null && sourceId != null) r = r.Where(m => m.SourceType == sourceType && m.SourceId == sourceId);
        if (du != null) { var d = DateTime.SpecifyKind(du.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc); r = r.Where(m => m.CreeLe >= d); }
        if (au != null) { var a = DateTime.SpecifyKind(au.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc); r = r.Where(m => m.CreeLe < a); }
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.Trim().ToLower();
            r = r.Where(m => m.Destinataire.ToLower().Contains(s) || (m.Sujet ?? "").ToLower().Contains(s) || (m.Reference ?? "").ToLower().Contains(s)
                || (m.Tier != null && m.Tier.RaisonSociale.ToLower().Contains(s)) || m.Corps.ToLower().Contains(s));
        }
        var total = await r.CountAsync();
        page = Math.Max(1, page);
        var items = await r.OrderByDescending(m => m.CreeLe).ThenByDescending(m => m.Id).Skip((page - 1) * 50).Take(50).ToListAsync();
        var depuis = DateTime.UtcNow.Date;
        var mois = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        return new
        {
            Items = items.Select(Resume), Total = total, Page = page,
            Indicateurs = new
            {
                EmailsJour = await db.MessagesCommunication.CountAsync(m => m.Canal == CanalMessage.Email && m.Statut == StatutMessage.Envoye && m.EnvoyeLe >= depuis),
                SmsJour = await db.MessagesCommunication.CountAsync(m => m.Canal == CanalMessage.Sms && m.Statut == StatutMessage.Envoye && m.EnvoyeLe >= depuis),
                SmsMois = await db.MessagesCommunication.Where(m => m.Canal == CanalMessage.Sms && m.Statut == StatutMessage.Envoye && m.EnvoyeLe >= mois).SumAsync(m => (int?)m.NbSegments) ?? 0,
                Echecs = await db.MessagesCommunication.CountAsync(m => m.Statut == StatutMessage.Echec && m.CreeLe >= mois),
                EnAttente = await db.MessagesCommunication.CountAsync(m => m.Statut == StatutMessage.EnAttente),
            },
        };
    }

    [HttpGet("{id:int}")]
    public async Task<object> Lire(int id)
    {
        await service.VerifierActif();
        var m = await db.MessagesCommunication.AsNoTracking().Include(x => x.Tier).Include(x => x.PiecesJointes).FirstOrDefaultAsync(x => x.Id == id)
            ?? throw new ErreurMetier("Message introuvable.");
        return new
        {
            m.Id, m.Canal, m.Objet, m.Statut, m.TierId, Tiers = m.Tier?.RaisonSociale, m.Destinataire, m.NomDestinataire, m.Copie, m.Sujet, m.Corps,
            m.AvecDocument, m.Reference, m.SourceType, m.SourceId, m.ModeleCode, m.Langue, m.Origine, m.Erreur, m.IdExterne, m.CreePar, m.CreeLe, m.EnvoyeLe,
            m.NbSegments, m.Tentatives, PiecesJointes = m.PiecesJointes.Select(p => new { p.Id, p.Nom, p.Taille }),
        };
    }

    /// <summary>Message prêt à relire (modèle fusionné, destinataires possibles) pour un tiers et/ou une pièce.</summary>
    [HttpGet("preparer")]
    public Task<object> Preparer(CanalMessage canal, ObjetMessage objet, int? tierId, string? sourceType, int? sourceId, string? modele, string? langue) =>
        service.Preparer(canal, objet, tierId, sourceType, sourceId, modele, langue);

    [Droit(ActionDroit.Creer), HttpPost("envoyer")]
    public async Task<object> Envoyer(MessageSaisie s, string? origine, CancellationToken ct)
    {
        var m = await service.Envoyer(s, origine == "assistant" ? "assistant" : "manuel", ct);
        if (m.Statut == StatutMessage.Echec) throw new ErreurMetier("Envoi impossible : " + m.Erreur + " (message conservé dans le journal, à renvoyer).");
        return new { m.Id, m.Statut, m.Destinataire, m.NbSegments };
    }

    [Droit(ActionDroit.Creer), HttpPost("{id:int}/renvoyer")]
    public async Task<object> Renvoyer(int id, CancellationToken ct)
    {
        var m = await service.Renvoyer(id, ct);
        if (m.Statut == StatutMessage.Echec) throw new ErreurMetier("Envoi impossible : " + m.Erreur);
        return new { m.Id, m.Statut };
    }

    [Droit(ActionDroit.Creer), HttpPost("rediger")]
    public Task<TexteRedige> Rediger(RedactionIa r, CancellationToken ct) => service.Rediger(r, ct);

    [Droit(ActionDroit.Creer), HttpPost("tester")]
    public async Task<object> Tester(TestCommunication t, CancellationToken ct)
    {
        var m = await service.Tester(t.Canal, t.Destinataire, ct);
        if (m.Statut == StatutMessage.Echec) throw new ErreurMetier(m.Erreur ?? "Échec de l'envoi.");
        return new { m.Id, m.Statut, m.Destinataire, m.IdExterne };
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Supprimer(int id)
    {
        await service.VerifierActif();
        var m = await db.MessagesCommunication.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Message introuvable.");
        db.MessagesCommunication.Remove(m);
        await db.SaveChangesAsync();
        return NoContent();
    }

    // ------------------------------------------------------------------ Relances

    [HttpGet("relances")]
    public async Task<object> Relances()
    {
        var p = await service.VerifierActif();
        var l = await service.Relances(Auj);
        return new { Items = l, Total = l.Sum(x => x.Total), p.EmailActif, p.SmsActif, p.RelancesAuto, p.RelancesEtapes, p.RelancesCanal };
    }

    [Droit(ActionDroit.Modifier), HttpPost("relances")]
    public Task<ResultatRelance> Relancer(RelanceGroupee r, CancellationToken ct) => service.Relancer(r.TierIds, r.Email, r.Sms, r.Langue, "manuel", ct);

    // ------------------------------------------------------------------ Modèles

    [HttpGet("modeles")]
    public async Task<object> Modeles()
    {
        await service.VerifierActif();
        var l = await db.ModelesMessage.AsNoTracking().OrderBy(m => m.Objet).ThenBy(m => m.Canal).ThenBy(m => m.Langue).ThenBy(m => m.Libelle).ToListAsync();
        return new { Items = l, Variables = Messagerie.Disponibles.Select(v => new { v.Cle, v.Description }) };
    }

    async Task<ModeleMessage> Valider(ModeleMessageSaisie s, int? id)
    {
        await service.VerifierActif();
        var code = (s.Code ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0 || string.IsNullOrWhiteSpace(s.Libelle) || string.IsNullOrWhiteSpace(s.Corps)) throw new ErreurMetier("Code, libellé et texte obligatoires.");
        if (s.Canal == CanalMessage.Email && string.IsNullOrWhiteSpace(s.Sujet)) throw new ErreurMetier("L'objet de l'email est obligatoire.");
        if (await db.ModelesMessage.AnyAsync(m => m.Code == code && m.Id != id)) throw new ErreurMetier($"Le code {code} existe déjà.");
        var inconnues = Messagerie.Inconnues(s.Sujet).Concat(Messagerie.Inconnues(s.Corps)).Distinct().ToList();
        if (inconnues.Count > 0) throw new ErreurMetier($"Variable inconnue : {string.Join(", ", inconnues)}.");
        if (s.Langue is not ("fr" or "en" or "ar")) throw new ErreurMetier("Langue invalide (fr, en ou ar).");
        var m = id == null ? new ModeleMessage() : await db.ModelesMessage.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Modèle introuvable.");
        m.Code = code; m.Libelle = s.Libelle.Trim(); m.Objet = s.Objet; m.Canal = s.Canal; m.Langue = s.Langue;
        m.Sujet = s.Canal == CanalMessage.Email ? s.Sujet?.Trim() : null; m.Corps = s.Corps.Trim(); m.Actif = s.Actif; m.ParDefaut = s.ParDefaut;
        if (id == null) db.ModelesMessage.Add(m);
        if (s.ParDefaut)
            foreach (var x in await db.ModelesMessage.Where(x => x.Id != m.Id && x.Objet == s.Objet && x.Canal == s.Canal && x.Langue == s.Langue && x.ParDefaut).ToListAsync())
                x.ParDefaut = false;
        return m;
    }

    [Droit(ActionDroit.Modifier), HttpPost("modeles")]
    public async Task<ModeleMessage> CreerModele(ModeleMessageSaisie s)
    {
        var m = await Valider(s, null);
        await db.SaveChangesAsync();
        return m;
    }

    [Droit(ActionDroit.Modifier), HttpPut("modeles/{id:int}")]
    public async Task<ModeleMessage> ModifierModele(int id, ModeleMessageSaisie s)
    {
        var m = await Valider(s, id);
        await db.SaveChangesAsync();
        return m;
    }

    [Droit(ActionDroit.Modifier), HttpDelete("modeles/{id:int}")]
    public async Task<IActionResult> SupprimerModele(int id)
    {
        await service.VerifierActif();
        var m = await db.ModelesMessage.FirstOrDefaultAsync(x => x.Id == id) ?? throw new ErreurMetier("Modèle introuvable.");
        db.ModelesMessage.Remove(m);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Réinstalle les modèles fournis qui ont été supprimés (ceux qui existent ne sont pas modifiés).</summary>
    [Droit(ActionDroit.Modifier), HttpPost("modeles/initialiser")]
    public async Task<object> Initialiser()
    {
        await service.VerifierActif();
        return new { Ajoutes = await service.InitialiserModeles() };
    }

    /// <summary>Aperçu d'un modèle avec les données d'un tiers (et d'une pièce) : sujet et texte fusionnés.</summary>
    [HttpPost("modeles/apercu")]
    public async Task<object> Apercu(ModeleMessageSaisie s, int? tierId, string? sourceType, int? sourceId)
    {
        await service.VerifierActif();
        var ctx = await service.Contexte(tierId, sourceType, sourceId, s.Objet, s.Langue, User.Identity?.Name);
        var manquantes = new List<string>();
        var sujet = Messagerie.Fusionner(s.Sujet, ctx.Valeurs, manquantes);
        var corps = Messagerie.Fusionner(s.Corps, ctx.Valeurs, manquantes);
        var (unicode, car, seg) = Messagerie.Sms(corps);
        return new { Sujet = sujet, Corps = corps, Manquantes = manquantes, Inconnues = Messagerie.Inconnues(s.Sujet).Concat(Messagerie.Inconnues(s.Corps)).Distinct(), Sms = new { Unicode = unicode, Caracteres = car, Segments = seg } };
    }
}
