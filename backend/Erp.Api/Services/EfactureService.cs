using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Erp.Signature;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record ResultatLot(int Traitees, int Reussies, List<string> Erreurs);
public record FichierSigne(string Nom, string Xml);

/// <summary>
/// Facture électronique El Fatoora, même logique que le module Dolibarr « Facture électronique » v1.0.1 (OxyPro) :
/// trois niveaux (1 XML TEIF, 2 XML signé, 3 signé et envoyé à TTN), signature par certificat .p12 du serveur ou hors ERP
/// (clé USB DigiGO / TunTrust, mobile) avec import contrôlé du XML signé, abonnement (aucun / test / production),
/// périmètre (toutes / entreprises / à la demande), traitement automatique à la validation, journal de chaque opération.
/// États : XML généré → Signée → Envoyée à TTN → Validée TTN (référence + CEV) / Rejetée (motif) / Erreur d'envoi.
/// </summary>
public class EfactureService(ErpDbContext db, DocumentService documents, TtnClient ttn, Secrets secrets, AccesDepots acces, ILogger<EfactureService> log)
{
    static readonly StatutEfacture[] Verrouilles = { StatutEfacture.Envoye, StatutEfacture.Accepte };

    async Task<Parametres> ModuleActif()
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.EfactureActive) throw new ErreurMetier("La facture électronique est désactivée (Paramétrage › Paramètres généraux).");
        return p;
    }

    async Task<(Document Doc, FactureElectronique Ef)> Charger(int documentId, bool creer = true)
    {
        var doc = await documents.Charger(documentId) ?? throw new ErreurMetier("Document introuvable.");
        var ef = await db.FacturesElectroniques.FirstOrDefaultAsync(e => e.DocumentId == documentId);
        if (ef == null)
        {
            if (!creer) throw new ErreurMetier("Facture électronique non générée.");
            ef = db.FacturesElectroniques.Add(new FactureElectronique { DocumentId = documentId, Xml = "" }).Entity;
        }
        return (doc, ef);
    }

    void Journal(int documentId, string operation, StatutEfacture? statut, string? message) =>
        db.JournalEfacture.Add(new JournalEfacture
        {
            DocumentId = documentId, Operation = operation, Statut = statut, Utilisateur = acces.Login ?? "système",
            Message = message?.Length > 60000 ? message[..60000] : message
        });

    async Task<ConfigTtn> Config(Parametres p)
    {
        var url = p.EfactureAbonnement == AbonnementEfacture.Production ? p.EfactureUrlProduction : p.EfactureUrlTest;
        var soc = await db.Societes.AsNoTracking().FirstAsync();
        var mat = !string.IsNullOrWhiteSpace(p.EfactureIdentifiantTtn) ? p.EfactureIdentifiantTtn! : TeifBuilder.MatriculeTeif(soc.MatriculeFiscal);
        var mdp = secrets.Dechiffrer(p.EfactureMotDePasse);
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(p.EfactureLogin) || string.IsNullOrWhiteSpace(mdp) || string.IsNullOrWhiteSpace(mat))
            throw new ErreurMetier("Identifiants TTN incomplets (Paramétrage › Facture électronique › TTN / El Fatoora : adresse, identifiant, mot de passe, matricule).");
        return new ConfigTtn(url!, p.EfactureLogin!, mdp!, mat);
    }

    public static bool Concernee(Document d, Parametres p)
    {
        if (d.Type is TypeDocument.Devis or TypeDocument.Commande || d.Tier?.FactureElectronique == false) return false;
        return p.EfacturePerimetre switch
        {
            PerimetreEfacture.Manuel => false,
            PerimetreEfacture.Entreprises => d.Tier != null && TeifBuilder.IdentifiantClient(d.Tier)?.Type == "I-01",
            _ => true
        };
    }

    // ------------------------------------------------------------------ Contrôles et génération
    /// <summary>Contrôles sans rien écrire : erreurs bloquantes, avertissements, montants.</summary>
    public async Task<ResultatTeif> Controler(int documentId)
    {
        var p = await ModuleActif();
        var doc = await documents.Charger(documentId) ?? throw new ErreurMetier("Document introuvable.");
        var soc = await db.Societes.AsNoTracking().FirstAsync();
        var r = TeifBuilder.Generer(doc, soc, new OptionsTeif(p.EfactureNotePublique, p.EfactureVersionTeif));
        return r with { Xml = null };
    }

    public async Task<FactureElectronique> Generer(int documentId)
    {
        var p = await ModuleActif();
        var (doc, ef) = await Charger(documentId);
        if (Verrouilles.Contains(ef.Statut) && ef.Id > 0)
            throw new ErreurMetier("La facture électronique a déjà été déposée chez TTN : elle ne peut plus être régénérée.");
        var soc = await db.Societes.AsNoTracking().FirstAsync();
        var r = TeifBuilder.Generer(doc, soc, new OptionsTeif(p.EfactureNotePublique, p.EfactureVersionTeif));
        if (r.Xml == null)
        {
            var msg = string.Join("\n", r.Erreurs);
            if (ef.Id == 0) db.FacturesElectroniques.Remove(ef); else ef.Message = msg;
            Journal(documentId, "generation", ef.Id == 0 ? null : ef.Statut, "Échec : " + msg);
            await db.SaveChangesAsync();
            throw new ErreurMetier(msg);
        }
        ef.Xml = r.Xml;
        ef.Empreinte = TeifBuilder.Empreinte(r.Xml);
        ef.XmlSigne = null; ef.SigneLe = null; ef.Signataire = null;
        ef.GenereLe = DateTime.UtcNow;
        ef.Statut = StatutEfacture.Genere;
        ef.Message = r.Avertissements.Count > 0 ? string.Join("\n", r.Avertissements) : null;
        Journal(documentId, "generation", ef.Statut, ef.Message ?? "XML TEIF généré");
        await db.SaveChangesAsync();
        return ef;
    }

    // ------------------------------------------------------------------ Signature
    public async Task<FactureElectronique> Signer(int documentId)
    {
        var p = await ModuleActif();
        if (p.EfactureSignature != ModeSignatureEfacture.CachetP12)
            throw new ErreurMetier("La signature se fait hors de l'ERP (clé USB ou signature mobile) : téléchargez le XML, signez-le, puis importez le XML signé.");
        var ef = await Generer(documentId);   // le XML est régénéré pour refléter la facture
        if (string.IsNullOrEmpty(p.EfactureP12)) throw new ErreurMetier("Aucun certificat enregistré (Paramétrage › Facture électronique › Certificat).");
        var tmp = Path.GetTempFileName();
        try
        {
            await File.WriteAllBytesAsync(tmp, Convert.FromBase64String(secrets.Dechiffrer(p.EfactureP12)!));
            var chaine = XadesSigner.ChargerChaine(tmp, secrets.Dechiffrer(p.EfactureP12MotDePasse));
            using var cert = chaine.Cast<System.Security.Cryptography.X509Certificates.X509Certificate2>().FirstOrDefault(c => c.HasPrivateKey)
                             ?? throw new ErreurMetier("Clé privée absente du certificat.");
            if (cert.NotAfter < DateTime.Now) throw new ErreurMetier($"Le certificat a expiré le {cert.NotAfter:dd/MM/yyyy}.");
            var signe = XadesSigner.Signer(ef.Xml, cert, Politique(p), chaine);
            var v = XadesSigner.Verifier(signe);
            if (!v.Ok) throw new ErreurMetier("Contrôle de la signature : " + string.Join(" ", v.Erreurs));
            ef.XmlSigne = signe;
            ef.Statut = StatutEfacture.Signe;
            ef.SigneLe = DateTime.UtcNow;
            ef.Signataire = v.Signataire;
            Journal(documentId, "signature", ef.Statut, "Signée par " + v.Signataire);
            await db.SaveChangesAsync();
            return ef;
        }
        catch (ErreurMetier e)
        {
            Journal(documentId, "signature", ef.Statut, "Échec : " + e.Message);
            await db.SaveChangesAsync();
            throw;
        }
        finally { File.Delete(tmp); }
    }

    static PolitiqueSignature Politique(Parametres p) =>
        new(p.EfacturePolitiqueId, p.EfacturePolitiqueHash, "http://www.w3.org/2001/04/xmlenc#sha256", p.EfacturePolitiqueUri, p.EfactureRole);

    /// <summary>Import d'un XML signé hors ERP : signature, empreinte, n° de facture, total TTC et schéma (withSig) vérifiés.</summary>
    public async Task<FactureElectronique> ImporterSigne(int documentId, string contenu)
    {
        await ModuleActif();
        var (doc, ef) = await Charger(documentId);
        if (Verrouilles.Contains(ef.Statut) && ef.Id > 0) throw new ErreurMetier("La facture électronique a déjà été déposée chez TTN.");
        contenu = contenu.TrimStart('﻿');
        var v = XadesSigner.Verifier(contenu);
        var err = new List<string>(v.Erreurs);
        try
        {
            var x = XDocument.Parse(contenu);
            var num = x.Root?.Element("InvoiceBody")?.Element("Bgm")?.Element("DocumentIdentifier")?.Value.Trim();
            if (num != doc.Numero) err.Add($"Le XML concerne la facture « {num} », pas « {doc.Numero} ».");
            var ttcTxt = x.Descendants("Moa").FirstOrDefault(m => (string?)m.Attribute("amountTypeCode") == "I-180")?.Element("Amount")?.Value;
            if (!decimal.TryParse(ttcTxt, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var ttc)
                || Math.Abs(ttc - Math.Abs(doc.TotalTtc)) > 0.0015m)
                err.Add($"Le total TTC du XML ({ttcTxt}) diffère de celui de la facture ({Math.Abs(doc.TotalTtc):0.000}).");
            err.AddRange(TeifBuilder.ValiderSchema(contenu, signe: true).Select(e => "Schéma TEIF : " + e));
        }
        catch (System.Xml.XmlException) { err.Add("XML mal formé."); }
        if (err.Count > 0)
        {
            var msg = string.Join("\n", err.Distinct());
            if (ef.Id == 0) db.FacturesElectroniques.Remove(ef);
            Journal(documentId, "import", null, "Refusé : " + msg);
            await db.SaveChangesAsync();
            throw new ErreurMetier(msg);
        }
        if (string.IsNullOrEmpty(ef.Xml)) ef.Xml = contenu;
        ef.XmlSigne = contenu;
        ef.Statut = StatutEfacture.Signe;
        ef.SigneLe = DateTime.UtcNow;
        ef.Signataire = v.Signataire;
        ef.Message = null;
        Journal(documentId, "import", ef.Statut, $"XML signé importé (signataire : {v.Signataire})");
        await db.SaveChangesAsync();
        return ef;
    }

    // ------------------------------------------------------------------ TTN
    /// <summary>Dépôt chez TTN puis première consultation.</summary>
    public async Task<FactureElectronique> Envoyer(int documentId)
    {
        var p = await ModuleActif();
        var (doc, ef) = await Charger(documentId, creer: false);
        if (Verrouilles.Contains(ef.Statut)) throw new ErreurMetier("La facture a déjà été déposée chez TTN.");
        if (p.EfactureNiveau < 3) throw new ErreurMetier("L'envoi à TTN n'est pas activé (niveau « Signé et envoyé à TTN »).");
        if (p.EfactureAbonnement == AbonnementEfacture.Aucun) throw new ErreurMetier("Abonnement El Fatoora non renseigné : envoi impossible.");
        if (ef.XmlSigne == null || ef.Statut is not (StatutEfacture.Signe or StatutEfacture.Rejete or StatutEfacture.Erreur))
            throw new ErreurMetier("La facture doit d'abord être signée.");
        var config = await Config(p);
        string retour;
        try { retour = await ttn.Deposer(config, ef.XmlSigne); }
        catch (ErreurMetier e)
        {
            ef.Statut = StatutEfacture.Erreur;
            ef.Message = e.Message;
            ef.DerniereReponse = ttn.Brut;
            Journal(documentId, "envoi", ef.Statut, "Échec : " + e.Message + "\n" + Tronquer(ttn.Brut, 4000));
            await db.SaveChangesAsync();
            throw;
        }
        ef.Statut = StatutEfacture.Envoye;
        ef.EnvoyeLe = DateTime.UtcNow;
        ef.TtnRetour = retour;
        ef.NumeroDepot = Regex.Match(retour, @"\b(\d{3,})\b") is { Success: true } m ? m.Groups[1].Value : null;
        ef.DerniereReponse = ttn.Brut;
        ef.Message = null;
        Journal(documentId, "envoi", ef.Statut, "Déposée chez TTN" + (retour != "" ? " : " + retour : ""));
        await db.SaveChangesAsync();
        try { await Actualiser(documentId); } catch (ErreurMetier e) { log.LogInformation("Première consultation TTN : {Msg}", e.Message); }
        return ef;
    }

    /// <summary>Consultation de TTN : référence et CEV si validée, motifs si rejetée.</summary>
    public async Task<FactureElectronique> Actualiser(int documentId)
    {
        var p = await ModuleActif();
        var (doc, ef) = await Charger(documentId, creer: false);
        if (ef.Statut is not (StatutEfacture.Envoye or StatutEfacture.Accepte or StatutEfacture.Rejete))
            throw new ErreurMetier("La facture n'a pas été déposée chez TTN.");
        var config = await Config(p);
        List<DepotConsulte> items;
        ef.DerniereConsultation = DateTime.UtcNow;
        ef.NbConsultations++;
        try { items = await ttn.Consulter(config, doc.Numero!); }
        catch (ErreurMetier e)
        {
            Journal(documentId, "consultation", ef.Statut, "Échec : " + e.Message);
            await db.SaveChangesAsync();
            throw;
        }
        ef.DerniereReponse = ttn.Brut;
        if (items.Count == 0)
        {
            Journal(documentId, "consultation", ef.Statut, "Pas encore de résultat chez TTN");
            await db.SaveChangesAsync();
            return ef;
        }
        var it = items[0];
        var reference = TtnClient.LireRefTtn(it.Xml);
        if (reference is { Reference: not "" })
        {
            ef.XmlTtn = it.Xml;
            ef.Statut = StatutEfacture.Accepte;
            ef.ReferenceTtn = reference.Reference;
            ef.QrContenu = reference.Cev;
            ef.TtnDate = reference.Date;
            if (it.Id != "") ef.NumeroDepot = it.Id;
            ef.ValideLe = DateTime.UtcNow;
            ef.Message = null;
            Journal(documentId, "validation", ef.Statut, "Validée par TTN : " + reference.Reference);
        }
        else if (it.Acquittements.Count > 0)
        {
            ef.Statut = StatutEfacture.Rejete;
            if (it.Id != "") ef.NumeroDepot = it.Id;
            ef.Message = string.Join("\n", it.Acquittements.Select(a => $"{a.Code} {a.Message}".Trim()));
            Journal(documentId, "rejet", ef.Statut, ef.Message);
        }
        else
        {
            if (it.Reference != "" && ef.ReferenceTtn != it.Reference) { ef.ReferenceTtn = it.Reference; ef.NumeroDepot = it.Id; }
            Journal(documentId, "consultation", ef.Statut, "En attente de validation");
        }
        await db.SaveChangesAsync();
        return ef;
    }

    /// <summary>Chaîne complète selon le niveau : génération, puis signature (certificat serveur), puis envoi.</summary>
    public async Task<FactureElectronique> Traiter(int documentId)
    {
        var p = await ModuleActif();
        if (p.EfactureNiveau >= 2 && p.EfactureSignature == ModeSignatureEfacture.CachetP12)
        {
            var ef = await Signer(documentId);
            if (p.EfactureNiveau == 3 && p.EfactureAbonnement != AbonnementEfacture.Aucun) return await Envoyer(documentId);
            return ef;
        }
        return await Generer(documentId);
    }

    /// <summary>À la validation : traitement automatique si activé et facture concernée. L'échec n'annule pas la validation.</summary>
    public async Task<string?> TraiterAutomatiquement(int documentId)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.EfactureActive || !p.EfactureAutomatique) return null;
        var doc = await db.Documents.AsNoTracking().Include(d => d.Tier).FirstAsync(d => d.Id == documentId);
        if (!Concernee(doc, p)) return null;
        try
        {
            var ef = await Traiter(documentId);
            return ef.Statut switch
            {
                StatutEfacture.Accepte => $"Facture électronique validée par TTN : {ef.ReferenceTtn}.",
                StatutEfacture.Envoye => "Facture électronique déposée chez TTN, en attente de validation.",
                StatutEfacture.Signe => "XML TEIF signé : à déposer sur le portail El Fatoora.",
                _ => p.EfactureSignature == ModeSignatureEfacture.Externe && p.EfactureNiveau >= 2
                    ? "XML TEIF généré : signez-le avec votre clé puis importez le XML signé." : "XML TEIF généré."
            };
        }
        catch (ErreurMetier e)
        {
            log.LogWarning("Facture électronique {Id} : {Msg}", documentId, e.Message);
            return "Facture électronique non traitée : " + e.Message;
        }
    }

    /// <summary>Saisie manuelle (dépôt sur le portail) de la référence TTN / du CEV.</summary>
    public async Task<FactureElectronique> SaisirReference(int documentId, string reference, string? cev)
    {
        await ModuleActif();
        var (_, ef) = await Charger(documentId, creer: false);
        if (string.IsNullOrWhiteSpace(reference)) throw new ErreurMetier("Référence TTN obligatoire.");
        ef.Statut = StatutEfacture.Accepte;
        ef.ReferenceTtn = reference.Trim();
        ef.QrContenu = string.IsNullOrWhiteSpace(cev) ? ef.QrContenu : cev.Trim();
        ef.ValideLe = DateTime.UtcNow;
        Journal(documentId, "validation", ef.Statut, "Référence TTN saisie manuellement : " + ef.ReferenceTtn);
        await db.SaveChangesAsync();
        return ef;
    }

    /// <summary>Import d'un XML retourné par TTN (avec RefTtnVal) téléchargé depuis le portail.</summary>
    public async Task<FactureElectronique> ImporterRetourTtn(int documentId, string xml)
    {
        await ModuleActif();
        var (doc, ef) = await Charger(documentId, creer: false);
        var r = TtnClient.LireRefTtn(xml.TrimStart('﻿')) ?? throw new ErreurMetier("Ce XML ne contient pas de bloc RefTtnVal (référence TTN).");
        if (!xml.Contains($">{doc.Numero}<")) throw new ErreurMetier($"Le XML ne concerne pas la facture {doc.Numero}.");
        ef.XmlTtn = xml;
        ef.Statut = StatutEfacture.Accepte;
        ef.ReferenceTtn = r.Reference;
        ef.QrContenu = r.Cev;
        ef.TtnDate = r.Date;
        ef.ValideLe = DateTime.UtcNow;
        Journal(documentId, "validation", ef.Statut, "XML TTN importé : " + r.Reference);
        await db.SaveChangesAsync();
        return ef;
    }

    public async Task<string> TesterConnexion()
    {
        var p = await ModuleActif();
        var c = await Config(p);
        var items = await ttn.Consulter(c, "TEST-CONNEXION-ERP");
        return $"Connexion établie avec {c.Url} (identifiants acceptés ; {items.Count} résultat pour la facture de test).";
    }

    // ------------------------------------------------------------------ Lots
    public async Task<ResultatLot> Lot(List<int> ids, string action)
    {
        int ok = 0; var err = new List<string>();
        foreach (var id in ids.Distinct())
        {
            try
            {
                _ = action switch
                {
                    "traiter" => await Traiter(id),
                    "generer" => await Generer(id),
                    "signer" => await Signer(id),
                    "envoyer" => await Envoyer(id),
                    "actualiser" => await Actualiser(id),
                    _ => throw new ErreurMetier("Action inconnue.")
                };
                ok++;
            }
            catch (ErreurMetier e)
            {
                var num = await db.Documents.Where(d => d.Id == id).Select(d => d.Numero).FirstOrDefaultAsync();
                err.Add($"{num ?? "#" + id} : {e.Message}");
            }
        }
        return new ResultatLot(ids.Count, ok, err);
    }

    /// <summary>Zip des XML TEIF à signer hors ERP (générés au besoin).</summary>
    public async Task<byte[]> ZipASigner(List<int> ids)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            foreach (var id in ids.Distinct())
            {
                var ef = await db.FacturesElectroniques.Include(e => e.Document).FirstOrDefaultAsync(e => e.DocumentId == id);
                if (ef == null || ef.Statut == StatutEfacture.Genere && string.IsNullOrEmpty(ef.Xml)) ef = await Generer(id);
                if (Verrouilles.Contains(ef.Statut)) continue;
                var num = (await db.Documents.FindAsync(id))!.Numero!;
                var entree = zip.CreateEntry($"{num.Replace('/', '-')}_teif.xml");
                await using var s = entree.Open();
                await s.WriteAsync(Encoding.UTF8.GetBytes(ef.Xml));
            }
        return ms.ToArray();
    }

    /// <summary>Import de plusieurs XML signés : chaque fichier est rattaché à sa facture par son n° (Bgm/DocumentIdentifier).</summary>
    public async Task<ResultatLot> ImporterLot(List<FichierSigne> fichiers)
    {
        int ok = 0; var err = new List<string>();
        foreach (var f in fichiers)
        {
            try
            {
                var num = XDocument.Parse(f.Xml.TrimStart('﻿')).Root?.Element("InvoiceBody")?.Element("Bgm")?.Element("DocumentIdentifier")?.Value.Trim();
                var id = await db.Documents.Where(d => d.Numero == num && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir)).Select(d => (int?)d.Id).FirstOrDefaultAsync()
                         ?? throw new ErreurMetier($"aucune facture n° {num}.");
                await ImporterSigne(id, f.Xml);
                ok++;
            }
            catch (Exception e) when (e is ErreurMetier or System.Xml.XmlException) { err.Add($"{f.Nom} : {e.Message}"); }
        }
        return new ResultatLot(fichiers.Count, ok, err);
    }

    static string Tronquer(string s, int n) => s.Length > n ? s[..n] : s;
}

/// <summary>Tâche planifiée : relève l'état TTN des factures déposées (toutes les N minutes).</summary>
public class EfactureConsultationJob(IServiceScopeFactory scopes, ILogger<EfactureConsultationJob> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(30), stop); } catch (OperationCanceledException) { return; }
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
                var p = await db.Parametres.AsNoTracking().FirstOrDefaultAsync(stop);
                if (p is { EfactureActive: true, EfactureNiveau: 3 } && p.EfactureAbonnement != AbonnementEfacture.Aucun)
                {
                    var limite = DateTime.UtcNow.AddMinutes(-Math.Max(1, p.EfactureIntervalleConsultationMin));
                    var ids = await db.FacturesElectroniques.AsNoTracking()
                        .Where(e => e.Statut == StatutEfacture.Envoye && (e.DerniereConsultation == null || e.DerniereConsultation < limite))
                        .Select(e => e.DocumentId).Take(200).ToListAsync(stop);
                    if (ids.Count > 0)
                    {
                        var r = await scope.ServiceProvider.GetRequiredService<EfactureService>().Lot(ids, "actualiser");
                        log.LogInformation("El Fatoora : {Ok}/{N} consultation(s) réussie(s)", r.Reussies, r.Traitees);
                    }
                }
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning("Contrôle El Fatoora : {Msg}", e.Message); }
            try { await Task.Delay(TimeSpan.FromMinutes(1), stop); } catch (OperationCanceledException) { return; }
        }
    }
}
