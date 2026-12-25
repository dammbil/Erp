using Erp.Api.Services;
using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Controllers;

public record CertificatSaisie(string FichierBase64, string? MotDePasse);

[ApiController]
[Route("api/param")]
[Module(Modules.Parametrage)]
public class ParametrageController(ErpDbContext db, Erp.Api.Services.AccesDepots acces, Erp.Api.Services.Secrets secrets, Erp.Api.Services.CaisseService caisses) : ControllerBase
{
    /// <summary>Gouvernorats jordaniens (codes ISO 3166-2:JO utilisés par JoFotara).</summary>
    [LectureLibre, HttpGet("gouvernorats")]
    public object Gouvernorats() => Erp.Core.Services.JoFotaraBuilder.Gouvernorats.Select(g => new { g.Code, g.Nom, g.NomArabe });

    [LectureLibre, HttpGet("societe")]
    public Task<Societe> Societe() => db.Societes.AsNoTracking().FirstAsync();

    [HttpPut("societe")]
    public async Task<ActionResult<Societe>> MajSociete(Societe s)
    {
        if (!string.IsNullOrWhiteSpace(s.MatriculeFiscal))
        {
            if (Validateurs.ErreurIdentifiantFiscal(s.MatriculeFiscal, s.Pays) is { } erreurMf) return BadRequest(new { message = erreurMf });
            s.MatriculeFiscal = Validateurs.NormaliserIdentifiantFiscal(s.MatriculeFiscal, s.Pays);
        }
        if (!string.IsNullOrWhiteSpace(s.Iban) && !Validateurs.IbanValide(s.Iban))
            return BadRequest(new { message = "IBAN invalide." });
        var ex = await db.Societes.FirstAsync();
        s.Id = ex.Id;
        db.Entry(ex).CurrentValues.SetValues(s);
        await db.SaveChangesAsync();
        return ex;
    }

    [LectureLibre, HttpGet("apparence")]
    public async Task<Apparence> Apparence() => await db.Apparences.AsNoTracking().FirstOrDefaultAsync() ?? new Apparence { Id = 1 };

    [HttpPut("apparence")]
    public async Task<ActionResult<Apparence>> MajApparence(Apparence a)
    {
        if (string.IsNullOrWhiteSpace(a.NomApplication)) return BadRequest(new { message = "Nom de l'application obligatoire." });
        if ((a.IconeBase64?.Length ?? 0) > 400_000) return BadRequest(new { message = "Icône trop lourde (300 Ko au plus)." });
        if ((a.ConnexionImageBase64?.Length ?? 0) > 4_000_000) return BadRequest(new { message = "Image de fond trop lourde (3 Mo au plus)." });
        if (a.ConnexionPosition is not ("Centre" or "Gauche" or "Droite")) a.ConnexionPosition = "Centre";
        if (a.Theme is not ("classique" or "premium" or "minuit" or "bandeau")) a.Theme = "classique";
        a.NomApplication = a.NomApplication.Trim();
        var ex = await db.Apparences.FirstOrDefaultAsync();
        if (ex == null) { a.Id = 1; db.Apparences.Add(a); await db.SaveChangesAsync(); return a; }
        a.Id = ex.Id;
        db.Entry(ex).CurrentValues.SetValues(a);
        await db.SaveChangesAsync();
        return ex;
    }

    [LectureLibre, HttpGet("traite")]
    public async Task<ModeleTraite> ModeleTraite() => await db.ModelesTraite.AsNoTracking().FirstOrDefaultAsync() ?? new ModeleTraite { Id = 1 };

    [HttpPut("traite")]
    public async Task<ActionResult<ModeleTraite>> MajModeleTraite(ModeleTraite m)
    {
        if (m.Modele is not ("Lcn" or "Libre")) m.Modele = "Lcn";
        if (m.Page is not ("Formule" or "A4")) m.Page = "Formule";
        if (m.LargeurMm is < 80 or > 297 || m.HauteurMm is < 50 or > 210) return BadRequest(new { message = "Dimensions de la traite invalides (largeur 80 à 297 mm, hauteur 50 à 210 mm)." });
        if ((m.FondBase64?.Length ?? 0) > 4_000_000) return BadRequest(new { message = "Scan trop lourd (3 Mo au plus)." });
        if (!string.IsNullOrWhiteSpace(m.Gabarit))
            try { System.Text.Json.JsonDocument.Parse(m.Gabarit).Dispose(); }
            catch { return BadRequest(new { message = "Gabarit invalide." }); }
        var ex = await db.ModelesTraite.FirstOrDefaultAsync();
        if (ex == null) { m.Id = 1; db.ModelesTraite.Add(m); await db.SaveChangesAsync(); return m; }
        m.Id = ex.Id;
        db.Entry(ex).CurrentValues.SetValues(m);
        await db.SaveChangesAsync();
        return ex;
    }

    const string Masque = "********";

    [LectureLibre, HttpGet("generaux")]
    public async Task<Parametres> Generaux()
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        // Les secrets ne quittent jamais le serveur
        if (!string.IsNullOrEmpty(p.EfactureMotDePasse)) p.EfactureMotDePasse = Masque;
        if (!string.IsNullOrEmpty(p.EfactureP12MotDePasse)) p.EfactureP12MotDePasse = Masque;
        if (!string.IsNullOrEmpty(p.EfactureP12)) p.EfactureP12 = Masque;
        if (!string.IsNullOrEmpty(p.JoFotaraSecretKey)) p.JoFotaraSecretKey = Masque;
        if (!string.IsNullOrEmpty(p.AssistantCle)) p.AssistantCle = Masque;
        if (!string.IsNullOrEmpty(p.SmtpMotDePasse)) p.SmtpMotDePasse = Masque;
        if (!string.IsNullOrEmpty(p.SmsGateMotDePasse)) p.SmsGateMotDePasse = Masque;
        if (!string.IsNullOrEmpty(p.SmsApiCle)) p.SmsApiCle = Masque;
        return p;
    }

    [HttpPut("generaux")]
    public async Task<Parametres> MajGeneraux(Parametres p)
    {
        var ex = await db.Parametres.FirstAsync();
        p.Id = ex.Id;
        // Secrets : « ******** » ou vide = inchangé ; sinon chiffré. Le certificat se gère par /param/certificat.
        p.EfactureMotDePasse = string.IsNullOrEmpty(p.EfactureMotDePasse) || p.EfactureMotDePasse == Masque ? ex.EfactureMotDePasse : secrets.Chiffrer(p.EfactureMotDePasse);
        p.EfactureP12 = ex.EfactureP12; p.EfactureP12MotDePasse = ex.EfactureP12MotDePasse;
        p.EfactureCertSujet = ex.EfactureCertSujet; p.EfactureCertEmetteur = ex.EfactureCertEmetteur; p.EfactureCertFin = ex.EfactureCertFin;
        if (p.EfactureNiveau is < 1 or > 3) p.EfactureNiveau = 1;
        p.JoFotaraSecretKey = string.IsNullOrEmpty(p.JoFotaraSecretKey) || p.JoFotaraSecretKey == Masque ? ex.JoFotaraSecretKey : secrets.Chiffrer(p.JoFotaraSecretKey.Trim());
        // Le compteur ICV ne recule jamais (il peut être avancé pour reprendre la numérotation d'un autre logiciel)
        p.JoFotaraProchainIcv = Math.Max(ex.JoFotaraProchainIcv, p.JoFotaraProchainIcv);
        if (string.IsNullOrWhiteSpace(p.JoFotaraUrl)) p.JoFotaraUrl = new Parametres().JoFotaraUrl;
        p.AssistantCle = string.IsNullOrEmpty(p.AssistantCle) || p.AssistantCle == Masque ? ex.AssistantCle : secrets.Chiffrer(p.AssistantCle.Trim());
        if (p.AssistantFournisseur is not ("Aucun" or "Anthropic" or "OpenAI" or "Ollama")) p.AssistantFournisseur = "Aucun";
        p.AssistantMaxJetons = Math.Clamp(p.AssistantMaxJetons, 50, 2000);
        p.AssistantQuotaJour = Math.Clamp(p.AssistantQuotaJour, 0, 1000);
        p.AssistantCacheMinutes = Math.Clamp(p.AssistantCacheMinutes, 0, 1440);
        p.AssistantBudgetJetonsMois = Math.Max(0, p.AssistantBudgetJetonsMois);
        p.ContratsAlerteJours = Math.Clamp(p.ContratsAlerteJours, 0, 365);
        p.ContratsExemplaires = Math.Clamp(p.ContratsExemplaires, 1, 10);
        p.TicketLargeurMm = Math.Clamp(p.TicketLargeurMm <= 0 ? 80 : p.TicketLargeurMm, 40, 120);
        p.TicketMargeMm = Math.Clamp(p.TicketMargeMm, 0, 15);
        if (p.TicketMargeMm * 2 > p.TicketLargeurMm - 30) p.TicketMargeMm = (p.TicketLargeurMm - 30) / 2;
        p.TicketTaillePolice = Math.Clamp(p.TicketTaillePolice <= 0 ? 12 : p.TicketTaillePolice, 7, 24);
        p.TicketCopies = Math.Clamp(p.TicketCopies, 1, 5);
        p.SmtpMotDePasse = string.IsNullOrEmpty(p.SmtpMotDePasse) || p.SmtpMotDePasse == Masque ? ex.SmtpMotDePasse : secrets.Chiffrer(p.SmtpMotDePasse);
        p.SmsGateMotDePasse = string.IsNullOrEmpty(p.SmsGateMotDePasse) || p.SmsGateMotDePasse == Masque ? ex.SmsGateMotDePasse : secrets.Chiffrer(p.SmsGateMotDePasse.Trim());
        p.SmsApiCle = string.IsNullOrEmpty(p.SmsApiCle) || p.SmsApiCle == Masque ? ex.SmsApiCle : secrets.Chiffrer(p.SmsApiCle.Trim());
        if (p.SmtpSecurite is not ("StartTls" or "Ssl" or "Aucune")) p.SmtpSecurite = "StartTls";
        if (p.SmsFournisseur is not ("SmsGate" or "PostApi")) p.SmsFournisseur = "SmsGate";
        if (p.SmsApiMethode is not ("POST" or "GET")) p.SmsApiMethode = "POST";
        if (p.SmsApiFormat is not ("json" or "form")) p.SmsApiFormat = "json";
        if (p.RelancesCanal is not ("Email" or "Sms" or "Les2")) p.RelancesCanal = "Email";
        if (p.CommunicationLangue is not ("fr" or "en" or "ar")) p.CommunicationLangue = "fr";
        p.SmtpPort = Math.Clamp(p.SmtpPort, 1, 65535);
        p.SmsGateSim = Math.Clamp(p.SmsGateSim, 0, 4);
        p.SmsLongueurMax = Math.Clamp(p.SmsLongueurMax, 70, 1600);
        p.SmsIndicatif = new string((p.SmsIndicatif ?? "").Where(char.IsDigit).ToArray());
        p.RelancesMontantMin = Math.Max(0, p.RelancesMontantMin);
        foreach (var url in new[] { p.SmsGateUrl, p.SmsApiUrl }.Where(u => !string.IsNullOrWhiteSpace(u)))
            if (!Uri.TryCreate(url!.Replace("{{", "").Replace("}}", ""), UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https"))
                throw new ErreurMetier($"Adresse invalide : {url} (http:// ou https://).");
        if (p.PaieActive && !p.RhActive)
            throw new ErreurMetier(ex.RhActive ? "Le module Paie utilise les employés du module Ressources humaines : désactivez d'abord la Paie."
                : "Le module Paie utilise les employés, contrats et la présence du module Ressources humaines : activez d'abord Ressources humaines.");
        db.Entry(ex).CurrentValues.SetValues(p);
        await db.SaveChangesAsync();
        return await Generaux();
    }

    /// <summary>Certificat logiciel .p12 / .pfx : vérifié (clé privée, validité), puis enregistré chiffré avec son mot de passe.</summary>
    [Droit(ActionDroit.Modifier), HttpPost("certificat")]
    public async Task<object> Certificat(CertificatSaisie c)
    {
        var octets = Convert.FromBase64String(c.FichierBase64.Contains(',') ? c.FichierBase64[(c.FichierBase64.IndexOf(',') + 1)..] : c.FichierBase64);
        var tmp = Path.GetTempFileName();
        try
        {
            await System.IO.File.WriteAllBytesAsync(tmp, octets);
            System.Security.Cryptography.X509Certificates.X509Certificate2Collection chaine;
            try { chaine = Erp.Signature.XadesSigner.ChargerChaine(tmp, c.MotDePasse); }
            catch { throw new Erp.Api.Services.ErreurMetier("Lecture du certificat impossible : mot de passe incorrect ou fichier non PKCS#12. Un .p12 à l'ancien format se convertit avec : openssl pkcs12 -legacy -in ancien.p12 -out tmp.pem -nodes, puis openssl pkcs12 -export -in tmp.pem -out nouveau.p12"); }
            var cert = chaine.Cast<System.Security.Cryptography.X509Certificates.X509Certificate2>().FirstOrDefault(x => x.HasPrivateKey)
                       ?? throw new Erp.Api.Services.ErreurMetier("Le fichier ne contient pas de clé privée.");
            if (cert.NotAfter < DateTime.Now) throw new Erp.Api.Services.ErreurMetier($"Le certificat a expiré le {cert.NotAfter:dd/MM/yyyy}.");
            if (System.Security.Cryptography.X509Certificates.RSACertificateExtensions.GetRSAPrivateKey(cert) == null) throw new Erp.Api.Services.ErreurMetier("Seuls les certificats RSA sont pris en charge (RSA-SHA256).");
            var p = await db.Parametres.FirstAsync();
            p.EfactureP12 = secrets.Chiffrer(Convert.ToBase64String(octets));
            p.EfactureP12MotDePasse = secrets.Chiffrer(c.MotDePasse ?? "");
            p.EfactureCertSujet = cert.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, false);
            p.EfactureCertEmetteur = cert.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, true);
            p.EfactureCertFin = cert.NotAfter.ToUniversalTime();
            await db.SaveChangesAsync();
            return new { sujet = p.EfactureCertSujet, emetteur = p.EfactureCertEmetteur, fin = p.EfactureCertFin };
        }
        finally { System.IO.File.Delete(tmp); }
    }

    [HttpDelete("certificat")]
    public async Task<IActionResult> SupprimerCertificat()
    {
        var p = await db.Parametres.FirstAsync();
        p.EfactureP12 = null; p.EfactureP12MotDePasse = null; p.EfactureCertSujet = null; p.EfactureCertEmetteur = null; p.EfactureCertFin = null;
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Toutes les listes de référence en un appel (formulaires du frontend).</summary>
    [LectureLibre, HttpGet("listes")]
    public async Task<object> Listes() => new
    {
        tva = await db.TauxTva.AsNoTracking().Where(x => x.Actif).OrderBy(x => x.Taux).ToListAsync(),
        modesPaiement = await db.ModesPaiement.AsNoTracking().Where(x => x.Actif).ToListAsync(),
        retenues = await db.TauxRetenue.AsNoTracking().Where(x => x.Actif).ToListAsync(),
        formesJuridiques = await db.FormesJuridiques.AsNoTracking().Where(x => x.Actif).OrderBy(x => x.Libelle).ToListAsync(),
        regimesFiscaux = await db.RegimesFiscaux.AsNoTracking().Where(x => x.Actif).ToListAsync(),
        banques = await db.Banques.AsNoTracking().Where(x => x.Actif).OrderBy(x => x.Nom).ToListAsync(),
        conditionsPaiement = await db.ConditionsPaiement.AsNoTracking().Where(x => x.Actif).OrderBy(x => x.Jours).ToListAsync(),
        unites = await db.Unites.AsNoTracking().OrderBy(x => x.Code).ToListAsync(),
        familles = await db.Familles.AsNoTracking().Where(x => x.Actif).OrderBy(x => x.Libelle).ToListAsync(),
        depots = await (await acces.FiltrerDepots(db.Depots.AsNoTracking().Include(d => d.Zones)))
            .Where(d => d.Actif && !d.Virtuel).OrderByDescending(d => d.ParDefaut).ThenBy(d => d.Code).ToListAsync(),
        motifs = await db.MotifsAjustement.AsNoTracking().Where(x => x.Actif).ToListAsync(),
        categoriesCharge = await db.CategoriesCharge.AsNoTracking().Where(x => x.Actif).OrderBy(x => x.Libelle).ToListAsync(),
        attributs = await db.Attributs.AsNoTracking().Include(a => a.Valeurs).Where(a => a.Actif).OrderBy(a => a.Ordre).ToListAsync(),
        parametres = await Generaux(),
        caisses = await (await caisses.Filtrer(db.Caisses.AsNoTracking())).Where(c => c.Actif).OrderBy(c => c.Code)
            .Select(c => new { c.Id, c.Code, c.Libelle }).ToListAsync(),
        caisseDefaut = await caisses.ParDefaut(),
        comptesBanque = await db.ComptesBanque.AsNoTracking().Where(c => c.Actif).OrderBy(c => c.Code).Select(c => new { c.Id, c.Code, c.Libelle, c.Rib, Banque = c.Banque != null ? c.Banque.Nom : null }).ToListAsync(),
    };
}
