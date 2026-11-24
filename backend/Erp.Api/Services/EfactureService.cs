using System.Diagnostics;
using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

/// <summary>
/// Cycle de vie de la facture électronique TEIF :
/// génération → validation XSD → signature (outil externe avec certificat ANCE) → dépôt El Fatoora → acceptation / rejet.
/// </summary>
public class EfactureService(ErpDbContext db, DocumentService documents, IConfiguration config, ILogger<EfactureService> log)
{
    string? CheminXsd => config["EINVOICE_XSD_PATH"];
    string? CommandeSignature => config["EINVOICE_SIGN_COMMAND"];

    public async Task<FactureElectronique> Generer(int documentId)
    {
        var doc = await documents.Charger(documentId) ?? throw new ErreurMetier("Document introuvable.");
        if (doc.Type == TypeDocument.Devis || !doc.EstComptable)
            throw new ErreurMetier("Seules les factures et avoirs validés peuvent être émis électroniquement.");
        var soc = await db.Societes.FirstAsync();
        var p = await db.Parametres.FirstAsync();
        if (string.IsNullOrWhiteSpace(soc.MatriculeFiscal))
            throw new ErreurMetier("Renseignez le matricule fiscal de la société (Paramétrage › Société).");

        var ef = await db.FacturesElectroniques.FirstOrDefaultAsync(e => e.DocumentId == doc.Id);
        if (ef is { Statut: StatutEfacture.Envoye or StatutEfacture.Accepte })
            throw new ErreurMetier("Cette facture a déjà été déposée sur El Fatoora.");
        ef ??= db.FacturesElectroniques.Add(new FactureElectronique { DocumentId = doc.Id }).Entity;

        var xml = TeifBuilder.VersTexte(TeifBuilder.Generer(doc, soc, p));
        ef.Xml = xml;
        ef.XmlSigne = null;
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
        else ef.Message = "XSD officiel TEIF non installé : validation de structure non effectuée.";

        await db.SaveChangesAsync();
        return ef;
    }

    public async Task<FactureElectronique> Signer(int documentId)
    {
        var ef = await db.FacturesElectroniques.FirstOrDefaultAsync(e => e.DocumentId == documentId)
                 ?? throw new ErreurMetier("Générez d'abord le XML.");
        if (string.IsNullOrWhiteSpace(CommandeSignature))
            throw new ErreurMetier("Aucun outil de signature configuré (EINVOICE_SIGN_COMMAND). Signez le XML avec votre outil TTN puis importez-le.");
        var dir = Directory.CreateTempSubdirectory("teif");
        var entree = Path.Combine(dir.FullName, "facture.xml");
        var sortie = Path.Combine(dir.FullName, "facture_signee.xml");
        await File.WriteAllTextAsync(entree, ef.Xml);
        var cmd = CommandeSignature.Replace("{input}", entree).Replace("{output}", sortie);
        var psi = new ProcessStartInfo("/bin/sh", new[] { "-c", cmd }) { RedirectStandardError = true, RedirectStandardOutput = true };
        using var proc = Process.Start(psi)!;
        var stderr = await proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();
        if (proc.ExitCode != 0 || !File.Exists(sortie))
        {
            log.LogWarning("Signature TEIF échouée : {Err}", stderr);
            throw new ErreurMetier("La signature a échoué : " + stderr);
        }
        ef.XmlSigne = await File.ReadAllTextAsync(sortie);
        ef.Statut = StatutEfacture.Signe;
        dir.Delete(true);
        await db.SaveChangesAsync();
        return ef;
    }

    public async Task<FactureElectronique> ImporterSigne(int documentId, string xmlSigne)
    {
        var ef = await db.FacturesElectroniques.FirstOrDefaultAsync(e => e.DocumentId == documentId)
                 ?? throw new ErreurMetier("Générez d'abord le XML.");
        if (!xmlSigne.Contains("Signature")) throw new ErreurMetier("Le fichier importé ne contient pas de signature XML.");
        ef.XmlSigne = xmlSigne;
        ef.Statut = StatutEfacture.Signe;
        await db.SaveChangesAsync();
        return ef;
    }

    public async Task<FactureElectronique> MajStatut(int documentId, StatutEfacture statut, string? referenceTtn, string? message)
    {
        var ef = await db.FacturesElectroniques.FirstOrDefaultAsync(e => e.DocumentId == documentId)
                 ?? throw new ErreurMetier("Facture électronique introuvable.");
        ef.Statut = statut;
        if (referenceTtn != null) ef.ReferenceTtn = referenceTtn;
        if (message != null) ef.Message = message;
        if (statut == StatutEfacture.Envoye) ef.EnvoyeLe = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return ef;
    }
}
