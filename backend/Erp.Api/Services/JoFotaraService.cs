using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

/// <summary>Client HTTP du service de dépôt JoFotara (Income and Sales Tax Department).</summary>
public class JoFotaraClient(HttpClient http)
{
    public async Task<(int Http, string Corps)> Envoyer(string url, string clientId, string secretKey, string xml, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JoFotaraBuilder.Corps(xml), System.Text.Encoding.UTF8, "application/json")
        };
        req.Headers.Add("Client-Id", clientId);
        req.Headers.Add("Secret-Key", secretKey);
        using var res = await http.SendAsync(req, ct);
        return ((int)res.StatusCode, await res.Content.ReadAsStringAsync(ct));
    }
}

/// <summary>
/// Facture électronique jordanienne : contrôle, génération du XML UBL (UUID et compteur ICV attribués une fois pour toutes),
/// envoi à JoFotara, lecture prudente de la réponse (acceptée avec QR code, refusée, ou inconnue à vérifier avant renvoi).
/// Les états réutilisent ceux d'El Fatoora : Généré, Envoyé (réponse inconnue), Accepté, Rejeté, Erreur. Journal de chaque opération.
/// </summary>
public class JoFotaraService(ErpDbContext db, DocumentService documents, JoFotaraClient client, Secrets secrets, AccesDepots acces, ILogger<JoFotaraService> log)
{
    public const string Plateforme = "JoFotara";

    async Task<Parametres> ModuleActif()
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.JoFotaraActive) throw new ErreurMetier("La facture électronique JoFotara est désactivée (Paramétrage › Paramètres généraux).");
        return p;
    }

    void Journal(int documentId, string operation, StatutEfacture? statut, string? message) =>
        db.JournalEfacture.Add(new JournalEfacture
        {
            DocumentId = documentId, Operation = "JoFotara · " + operation, Statut = statut, Utilisateur = acces.Login ?? "système",
            Message = message?.Length > 60000 ? message[..60000] : message
        });

    async Task<Dictionary<int, string>> Categories() =>
        await db.TauxTva.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.CategorieTaxe);

    async Task<OrigineJo?> Origine(Document doc)
    {
        if (doc.Type != TypeDocument.Avoir || doc.DocumentOrigineId == null) return null;
        var o = await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == doc.DocumentOrigineId);
        var ef = await db.FacturesElectroniques.AsNoTracking()
            .FirstOrDefaultAsync(e => e.DocumentId == doc.DocumentOrigineId && e.Plateforme == Plateforme && e.Statut == StatutEfacture.Accepte);
        if (o == null || ef?.Uuid == null) return null;
        var nom = System.Text.RegularExpressions.Regex.Match(ef.Xml, "name=\"(0[12][123])\"").Groups[1].Value;
        return new OrigineJo(o.Numero ?? "", ef.Uuid, Math.Abs(o.TotalTtc - o.MontantTimbre), o.Date, nom.Length == 3 ? nom : "011");
    }

    /// <summary>Contrôles sans rien écrire (UUID et ICV provisoires si la pièce n'a jamais été générée).</summary>
    public async Task<ResultatJo> Controler(int documentId)
    {
        var p = await ModuleActif();
        var doc = await documents.Charger(documentId) ?? throw new ErreurMetier("Document introuvable.");
        var soc = await db.Societes.AsNoTracking().FirstAsync();
        var ef = await db.FacturesElectroniques.AsNoTracking().FirstOrDefaultAsync(e => e.DocumentId == documentId);
        return JoFotaraBuilder.Generer(doc, soc, p, ef?.Uuid ?? Guid.NewGuid().ToString(), ef?.Icv ?? p.JoFotaraProchainIcv,
            await Categories(), await Origine(doc), DateOnly.FromDateTime(DateTime.Today));
    }

    /// <summary>Génère (ou régénère tant qu'elle n'est ni acceptée ni en attente de vérification) le XML de la pièce.</summary>
    public async Task<FactureElectronique> Generer(int documentId)
    {
        var p0 = await ModuleActif();
        var doc = await documents.Charger(documentId) ?? throw new ErreurMetier("Document introuvable.");
        if (doc.Statut is StatutDocument.Brouillon or StatutDocument.Annule) throw new ErreurMetier("Seules les factures et avoirs validés sont déclarés.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var ef = await db.FacturesElectroniques.FirstOrDefaultAsync(e => e.DocumentId == documentId);
        if (ef is { Statut: StatutEfacture.Accepte }) throw new ErreurMetier("Pièce déjà acceptée par JoFotara : un avoir est nécessaire pour la corriger.");
        if (ef is { Statut: StatutEfacture.Envoye }) throw new ErreurMetier("Réponse JoFotara en attente de vérification : renvoyez le même XML (bouton Envoyer) au lieu de le régénérer.");
        if (ef != null && ef.Plateforme != Plateforme) { ef.Plateforme = Plateforme; ef.Uuid = null; ef.Icv = null; }
        var p = await db.Parametres.FirstAsync();
        var uuid = ef?.Uuid ?? Guid.NewGuid().ToString();
        var icv = ef?.Icv ?? Math.Max(1, p.JoFotaraProchainIcv);
        var r = JoFotaraBuilder.Generer(doc, await db.Societes.AsNoTracking().FirstAsync(), p0, uuid, icv, await Categories(), await Origine(doc),
            DateOnly.FromDateTime(DateTime.Today));
        if (r.Xml == null) throw new ErreurMetier("Facture JoFotara non conforme : " + string.Join(" ", r.Erreurs));
        if (ef == null) ef = db.FacturesElectroniques.Add(new FactureElectronique { DocumentId = documentId, Plateforme = Plateforme }).Entity;
        if (ef.Icv == null) p.JoFotaraProchainIcv = icv + 1;
        ef.Plateforme = Plateforme; ef.Uuid = uuid; ef.Icv = icv; ef.Xml = r.Xml; ef.Statut = StatutEfacture.Genere; ef.GenereLe = DateTime.UtcNow;
        ef.Message = r.Avertissements.Count > 0 ? string.Join(" ", r.Avertissements) : null;
        Journal(documentId, "XML UBL généré", StatutEfacture.Genere, $"Type {r.TypeCode}/{r.TypeNom}, ICV {icv}, UUID {uuid}, total {r.Total:0.000} JOD.");
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return ef;
    }

    /// <summary>Envoie le XML (généré au besoin) ; une réponse inconnue laisse la pièce « Envoyée » pour un renvoi à l'identique.</summary>
    public async Task<FactureElectronique> Envoyer(int documentId)
    {
        var p = await ModuleActif();
        var clientId = p.JoFotaraClientId?.Trim();
        var cle = secrets.Dechiffrer(p.JoFotaraSecretKey);
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(cle))
            throw new ErreurMetier("Identifiants JoFotara incomplets : Client-Id et Secret-Key de l'appareil lié (Paramétrage › Paramètres généraux › JoFotara).");
        var ef = await db.FacturesElectroniques.FirstOrDefaultAsync(e => e.DocumentId == documentId && e.Plateforme == Plateforme);
        if (ef is { Statut: StatutEfacture.Accepte }) return ef;
        if (ef == null || ef.Statut is StatutEfacture.Rejete or StatutEfacture.Erreur || string.IsNullOrEmpty(ef.Xml))
        {
            ef = await Generer(documentId);
        }
        (int Http, string Corps) rep;
        try { rep = await client.Envoyer(string.IsNullOrWhiteSpace(p.JoFotaraUrl) ? new Parametres().JoFotaraUrl : p.JoFotaraUrl, clientId!, cle!, ef.Xml); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            log.LogWarning(e, "JoFotara : envoi de la pièce {Id} sans réponse", documentId);
            ef.Statut = StatutEfacture.Envoye; ef.EnvoyeLe = DateTime.UtcNow;
            ef.Message = "Pas de réponse de JoFotara (délai ou réseau) : vérifiez sur le portail avant de renvoyer le même XML.";
            Journal(documentId, "Envoi sans réponse", ef.Statut, e.Message);
            await db.SaveChangesAsync();
            return ef;
        }
        var (etat, qr, message) = JoFotaraBuilder.LireReponse(rep.Http, rep.Corps);
        ef.DerniereReponse = rep.Corps.Length > 60000 ? rep.Corps[..60000] : rep.Corps;
        ef.EnvoyeLe = DateTime.UtcNow; ef.Message = message;
        ef.Statut = etat switch
        {
            "Accepte" => StatutEfacture.Accepte, "Rejete" => StatutEfacture.Rejete, "Erreur" => StatutEfacture.Erreur, _ => StatutEfacture.Envoye
        };
        if (qr != null) ef.QrContenu = qr;
        if (ef.Statut == StatutEfacture.Accepte) { ef.ValideLe = DateTime.UtcNow; ef.ReferenceTtn = ef.Uuid; }
        Journal(documentId, "Envoi", ef.Statut, $"HTTP {rep.Http} — {message}");
        await db.SaveChangesAsync();
        return ef;
    }

    /// <summary>Après vérification sur le portail : marquer la pièce acceptée (QR saisi) ou à renvoyer.</summary>
    public async Task<FactureElectronique> Constater(int documentId, bool acceptee, string? qr)
    {
        await ModuleActif();
        var ef = await db.FacturesElectroniques.FirstOrDefaultAsync(e => e.DocumentId == documentId && e.Plateforme == Plateforme)
                 ?? throw new ErreurMetier("Facture JoFotara non générée.");
        if (acceptee)
        {
            ef.Statut = StatutEfacture.Accepte; ef.ValideLe = DateTime.UtcNow; ef.ReferenceTtn = ef.Uuid;
            if (!string.IsNullOrWhiteSpace(qr)) ef.QrContenu = qr.Trim();
            ef.Message = "Acceptation constatée sur le portail JoFotara.";
        }
        else { ef.Statut = StatutEfacture.Rejete; ef.Message = "Absente du portail JoFotara : à renvoyer."; }
        Journal(documentId, "Constat manuel", ef.Statut, ef.Message);
        await db.SaveChangesAsync();
        return ef;
    }

    public static bool Concernee(Document d) => d.Type is TypeDocument.Facture or TypeDocument.Avoir && d.Tier?.FactureElectronique != false;

    /// <summary>À la validation : envoi automatique si activé. L'échec n'annule pas la validation, il est signalé.</summary>
    public async Task<string?> TraiterAutomatiquement(int documentId)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.JoFotaraActive || !p.JoFotaraAutomatique) return null;
        var doc = await db.Documents.AsNoTracking().Include(d => d.Tier).FirstAsync(d => d.Id == documentId);
        if (!Concernee(doc)) return null;
        try
        {
            var ef = await Envoyer(documentId);
            return ef.Statut == StatutEfacture.Accepte ? "Facture acceptée par JoFotara (QR code reçu)." : "JoFotara : " + ef.Message;
        }
        catch (ErreurMetier e)
        {
            log.LogWarning("JoFotara {Id} : {Msg}", documentId, e.Message);
            return "Facture JoFotara non envoyée : " + e.Message;
        }
    }
}
