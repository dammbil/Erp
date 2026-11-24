using System.Diagnostics;
using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Erp.Signature;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

/// <summary>
/// Cycle El Fatoora (TTN), activable dans le paramétrage :
/// 1. génération du TEIF depuis la facture / l'avoir validé, contrôle XSD ;
/// 2. signature XAdES-BES (cachet P12 serveur, outil externe ou import d'un XML signé ailleurs, ex. DigiGo) ;
/// 3. dépôt : web service TTN (mode API) ou portail El Fatoora (mode manuel) ;
/// 4. consultation : référence TTN, XML retourné et QR code, ou motif de rejet.
/// </summary>
public class EfactureService(ErpDbContext db, DocumentService documents, TtnClient ttn, IConfiguration config, ILogger<EfactureService> log)
{
    string? CheminXsd => config["EINVOICE_XSD_PATH"];

    async Task<Parametres> ModuleActif()
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.EfactureActive) throw new ErreurMetier("La facture électronique est désactivée (Paramétrage › Paramètres généraux).");
        return p;
    }

    async Task<FactureElectronique> Charger(int documentId) =>
        await db.FacturesElectroniques.FirstOrDefaultAsync(e => e.DocumentId == documentId) ?? throw new ErreurMetier("Générez d'abord le XML TEIF.");

    public async Task<FactureElectronique> Generer(int documentId)
    {
        var p = await ModuleActif();
        var doc = await documents.Charger(documentId) ?? throw new ErreurMetier("Document introuvable.");
        if (doc.Type == TypeDocument.Devis || !doc.EstComptable)
            throw new ErreurMetier("Seules les factures et avoirs validés peuvent être émis électroniquement.");
        var soc = await db.Societes.FirstAsync();
        if (string.IsNullOrWhiteSpace(soc.MatriculeFiscal))
            throw new ErreurMetier("Renseignez le matricule fiscal de la société (Paramétrage › Société).");

        var ef = await db.FacturesElectroniques.FirstOrDefaultAsync(e => e.DocumentId == doc.Id);
        if (ef is { Statut: StatutEfacture.Envoye or StatutEfacture.Accepte })
            throw new ErreurMetier("Cette facture a déjà été déposée sur El Fatoora.");
        ef ??= db.FacturesElectroniques.Add(new FactureElectronique { DocumentId = doc.Id }).Entity;

        var xml = TeifBuilder.VersTexte(TeifBuilder.Generer(doc, soc, p));
        ef.Xml = xml;
        ef.XmlSigne = null; ef.SigneLe = null; ef.NumeroDepot = null; ef.XmlTtn = null; ef.QrContenu = null;
        ef.Empreinte = TeifBuilder.Empreinte(xml);
        ef.GenereLe = DateTime.UtcNow;
        ef.Statut = StatutEfacture.Genere;
        ef.Message = null;
        if (!string.IsNullOrWhiteSpace(CheminXsd) && File.Exists(CheminXsd))
        {
            var erreurs = TeifBuilder.Valider(xml, CheminXsd);
            if (erreurs.Count == 0) ef.Statut = StatutEfacture.Valide;
            else ef.Message = string.Join("\n", erreurs.Take(30));
        }
        else ef.Message = "XSD officiel TEIF non installé (dossier teif/) : structure non contrôlée.";
        await db.SaveChangesAsync();
        return ef;
    }

    public async Task<FactureElectronique> Signer(int documentId)
    {
        var p = await ModuleActif();
        var ef = await Charger(documentId);
        if (ef.Statut is StatutEfacture.Envoye or StatutEfacture.Accepte) throw new ErreurMetier("Facture déjà déposée.");
        switch (p.EfactureSignature)
        {
            case ModeSignatureEfacture.CachetP12:
                var chemin = p.EfactureP12Chemin ?? config["EINVOICE_P12_PATH"];
                var mdp = !string.IsNullOrEmpty(p.EfactureP12MotDePasse) ? p.EfactureP12MotDePasse : config["EINVOICE_P12_PASSWORD"];
                if (string.IsNullOrWhiteSpace(chemin) || !File.Exists(chemin))
                    throw new ErreurMetier($"Cachet électronique (.p12) introuvable : {chemin ?? "chemin non renseigné"}. Déposez-le dans le dossier teif/.");
                using (var cert = XadesSigner.ChargerP12(chemin, mdp))
                {
                    if (cert.NotAfter < DateTime.Now) throw new ErreurMetier($"Le certificat a expiré le {cert.NotAfter:dd/MM/yyyy}.");
                    ef.XmlSigne = XadesSigner.Signer(ef.Xml, cert, new PolitiqueSignature(p.EfacturePolitiqueId, p.EfacturePolitiqueHash, p.EfacturePolitiqueHashAlgo));
                }
                break;
            case ModeSignatureEfacture.CommandeExterne:
                ef.XmlSigne = await SignerExterne(ef.Xml);
                break;
            default:
                throw new ErreurMetier("Mode « import manuel » : signez le XML avec votre outil (DigiGo, TunTrust…) puis importez-le.");
        }
        if (!XadesSigner.Verifier(ef.XmlSigne!, out var sujet)) throw new ErreurMetier("La signature produite ne se vérifie pas.");
        ef.Statut = StatutEfacture.Signe;
        ef.SigneLe = DateTime.UtcNow;
        ef.Message = $"Signé par {sujet}";
        await db.SaveChangesAsync();
        return ef;
    }

    async Task<string> SignerExterne(string xml)
    {
        var commande = config["EINVOICE_SIGN_COMMAND"];
        if (string.IsNullOrWhiteSpace(commande)) throw new ErreurMetier("Aucun outil de signature configuré (EINVOICE_SIGN_COMMAND).");
        var dir = Directory.CreateTempSubdirectory("teif");
        try
        {
            var entree = Path.Combine(dir.FullName, "facture.xml");
            var sortie = Path.Combine(dir.FullName, "facture_signee.xml");
            await File.WriteAllTextAsync(entree, xml);
            var psi = new ProcessStartInfo("/bin/sh", new[] { "-c", commande.Replace("{input}", entree).Replace("{output}", sortie) })
            { RedirectStandardError = true, RedirectStandardOutput = true };
            using var proc = Process.Start(psi)!;
            var stderr = await proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync();
            if (proc.ExitCode != 0 || !File.Exists(sortie)) throw new ErreurMetier("La signature a échoué : " + stderr);
            return await File.ReadAllTextAsync(sortie);
        }
        finally { dir.Delete(true); }
    }

    public async Task<FactureElectronique> ImporterSigne(int documentId, string xmlSigne)
    {
        await ModuleActif();
        var ef = await Charger(documentId);
        if (!XadesSigner.Verifier(xmlSigne, out var sujet)) throw new ErreurMetier("Signature absente ou invalide dans le fichier importé.");
        ef.XmlSigne = xmlSigne;
        ef.Statut = StatutEfacture.Signe;
        ef.SigneLe = DateTime.UtcNow;
        ef.Message = $"XML signé importé ({sujet})";
        await db.SaveChangesAsync();
        return ef;
    }

    public async Task<FactureElectronique> Envoyer(int documentId)
    {
        var p = await ModuleActif();
        var ef = await Charger(documentId);
        if (ef.XmlSigne == null) throw new ErreurMetier("La facture doit être signée avant l'envoi.");
        if (ef.Statut is StatutEfacture.Envoye or StatutEfacture.Accepte) throw new ErreurMetier("Facture déjà déposée.");
        if (p.EfactureMode != ModeEfacture.Api)
            throw new ErreurMetier("Mode manuel : téléchargez le XML signé, déposez-le sur le portail El Fatoora, puis saisissez la référence TTN.");
        var soc = await db.Societes.AsNoTracking().FirstAsync();
        var r = await ttn.Deposer(p, soc, ef.XmlSigne);
        ef.DerniereReponse = r.Brute;
        if (!r.Succes) { ef.Message = r.Message; await db.SaveChangesAsync(); throw new ErreurMetier(r.Message ?? "Dépôt refusé."); }
        ef.NumeroDepot = r.IdDepot;
        ef.Statut = StatutEfacture.Envoye;
        ef.EnvoyeLe = DateTime.UtcNow;
        ef.Message = $"Déposé sur El Fatoora ({(p.EfactureProduction ? "production" : "test")}), n° de dépôt {r.IdDepot}.";
        await db.SaveChangesAsync();
        return ef;
    }

    public async Task<FactureElectronique> Consulter(int documentId)
    {
        var p = await ModuleActif();
        var ef = await Charger(documentId);
        if (string.IsNullOrWhiteSpace(ef.NumeroDepot)) throw new ErreurMetier("Aucun dépôt TTN à consulter.");
        var soc = await db.Societes.AsNoTracking().FirstAsync();
        var r = await ttn.Consulter(p, soc, ef.NumeroDepot!);
        ef.DerniereReponse = r.Brute;
        ef.DerniereConsultation = DateTime.UtcNow;
        ef.NbConsultations++;
        if (r.Statut != null) ef.Statut = r.Statut.Value;
        if (r.Reference != null) ef.ReferenceTtn = r.Reference;
        if (r.XmlRetour != null) ef.XmlTtn = r.XmlRetour;
        if (r.Qr != null) ef.QrContenu = r.Qr;
        ef.Message = r.Message ?? (ef.Statut == StatutEfacture.Accepte ? "Facture acceptée par TTN." : "En cours de traitement chez TTN.");
        await db.SaveChangesAsync();
        return ef;
    }

    /// <summary>Enchaîne génération, signature et (mode API) envoi. Utilisé à la validation si l'option automatique est active.</summary>
    public async Task<string?> TraiterAutomatiquement(int documentId)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.EfactureActive || !p.EfactureAutomatique) return null;
        var doc = await db.Documents.AsNoTracking().Include(d => d.Tier).FirstAsync(d => d.Id == documentId);
        if (doc.Type == TypeDocument.Devis || doc.Tier?.FactureElectronique == false) return null;
        try
        {
            await Generer(documentId);
            if (p.EfactureSignature == ModeSignatureEfacture.ImportManuel) return "XML TEIF généré : importez le XML signé.";
            await Signer(documentId);
            if (p.EfactureMode != ModeEfacture.Api) return "XML TEIF généré et signé : à déposer sur le portail El Fatoora.";
            await Envoyer(documentId);
            return "Facture électronique déposée sur El Fatoora.";
        }
        catch (ErreurMetier e)
        {
            log.LogWarning("Facture électronique {Id} : {Msg}", documentId, e.Message);
            return "Facture électronique non transmise : " + e.Message;
        }
    }

    public async Task<FactureElectronique> MajStatut(int documentId, StatutEfacture statut, string? referenceTtn, string? message, string? qr)
    {
        await ModuleActif();
        var ef = await Charger(documentId);
        ef.Statut = statut;
        if (referenceTtn != null) ef.ReferenceTtn = referenceTtn;
        if (message != null) ef.Message = message;
        if (qr != null) ef.QrContenu = qr;
        else if (statut == StatutEfacture.Accepte && ef.QrContenu == null) ef.QrContenu = referenceTtn;
        if (statut == StatutEfacture.Envoye) ef.EnvoyeLe = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return ef;
    }
}

/// <summary>Consultation périodique des factures déposées sur TTN (mode API) jusqu'à acceptation ou rejet.</summary>
public class EfactureConsultationJob(IServiceScopeFactory scopes, ILogger<EfactureConsultationJob> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        await Task.Delay(TimeSpan.FromSeconds(30), stop);
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
                var p = await db.Parametres.AsNoTracking().FirstOrDefaultAsync(stop);
                if (p is { EfactureActive: true, EfactureMode: ModeEfacture.Api })
                {
                    var limite = DateTime.UtcNow.AddMinutes(-Math.Max(1, p.EfactureIntervalleConsultationMin));
                    var ids = await db.FacturesElectroniques.AsNoTracking()
                        .Where(e => e.Statut == StatutEfacture.Envoye && e.NumeroDepot != null && (e.DerniereConsultation == null || e.DerniereConsultation < limite))
                        .Select(e => e.DocumentId).Take(50).ToListAsync(stop);
                    var svc = scope.ServiceProvider.GetRequiredService<EfactureService>();
                    foreach (var id in ids)
                        try { await svc.Consulter(id); }
                        catch (Exception e) { log.LogWarning("Consultation TTN {Id} : {Msg}", id, e.Message); }
                }
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning("Contrôle El Fatoora : {Msg}", e.Message); }
            await Task.Delay(TimeSpan.FromMinutes(1), stop);
        }
    }
}
