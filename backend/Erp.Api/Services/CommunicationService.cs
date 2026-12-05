using System.Globalization;
using System.Net;
using System.Text;
using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record PieceJointeSaisie(string Nom, string? TypeMime, string ContenuBase64);

public record MessageSaisie(CanalMessage Canal, ObjetMessage Objet, int? TierId, string Destinataire, string? NomDestinataire, string? Copie,
    string? Sujet, string Corps, bool AvecDocument, string? SourceType, int? SourceId, string? ModeleCode, string? Langue,
    List<PieceJointeSaisie>? PiecesJointes = null, List<int>? PiecesJointesExistantes = null);

public record TexteRedige(string? Sujet, string Corps);
public record ResultatRelance(int Envoyes, int Echecs, List<string> SansCoordonnees);
public record RelanceClient(int TierId, string Tiers, string Code, int Nb, decimal Total, DateOnly PlusAncienne, int RetardJours,
    string? Email, string? Telephone, DateTime? DerniereRelance, int NbRelances);

public record RedactionIa(CanalMessage Canal, ObjetMessage Objet, int? TierId, string? SourceType, int? SourceId, string? Consigne, string? Langue,
    string? Sujet, string? Corps);

/// <summary>Contexte d'un message : valeurs des variables, tiers, pièce concernée.</summary>
public record ContexteMessage(Dictionary<string, string?> Valeurs, Tier? Tier, string? Reference, string? SourceType, int? SourceId, int NbEchues);

/// <summary>
/// Module Communication : emails (SMTP) et SMS (SMS Gate ou API HTTP) aux clients, fournisseurs et prospects, à partir de modèles
/// avec variables ; envoi depuis les pièces (devis, commandes, factures, livraisons, bons de commande), relances de paiement
/// (manuelles et automatiques), journal des messages et brouillons préparés par l'assistant IA.
/// </summary>
public class CommunicationService(ErpDbContext db, Secrets secrets, Droits droits, AccesDepots acces, PasserelleSms sms, AssistantLlm llm,
    ILogger<CommunicationService> log)
{
    public const long TailleMaxPieces = 15 * 1024 * 1024;

    public async Task<Parametres> VerifierActif()
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.CommunicationActive) throw new ErreurMetier("Le module Communication est désactivé (Administration › Modules).");
        if (!await db.ModelesMessage.AnyAsync()) await InitialiserModeles();
        return p;
    }

    /// <summary>Modèles fournis (français, anglais, arabe), installés une seule fois ; ceux qui existent déjà sont conservés.</summary>
    public async Task<int> InitialiserModeles()
    {
        var existants = await db.ModelesMessage.Select(m => m.Code).ToListAsync();
        var n = 0;
        foreach (var m in MessagesTypes.Tous().Where(m => !existants.Contains(m.Code)))
        {
            db.ModelesMessage.Add(new ModeleMessage
            {
                Code = m.Code, Libelle = m.Libelle, Objet = m.Objet, Canal = m.Canal, Langue = m.Langue, Sujet = m.Sujet, Corps = m.Corps,
                ParDefaut = !await db.ModelesMessage.AnyAsync(x => x.Objet == m.Objet && x.Canal == m.Canal && x.Langue == m.Langue && x.ParDefaut),
            });
            n++;
        }
        await db.SaveChangesAsync();
        return n;
    }

    // ------------------------------------------------------------------ Contexte et variables

    static CultureInfo Culture(string langue) => CultureInfo.GetCultureInfo(langue == "en" ? "en-GB" : "fr-FR");
    static string M(decimal v, string langue) => v.ToString("N3", Culture(langue));
    static string D(DateOnly? d) => d?.ToString("dd/MM/yyyy") ?? "";

    static string Libelle(string langue, string fr, string en, string ar) => langue switch { "en" => en, "ar" => ar, _ => fr };

    static string TypeDoc(TypeDocument t, string l) => t switch
    {
        TypeDocument.Devis => Libelle(l, "devis", "quotation", "عرض سعر"),
        TypeDocument.Commande => Libelle(l, "bon de commande", "order", "طلبية"),
        TypeDocument.Avoir => Libelle(l, "avoir", "credit note", "إشعار دائن"),
        _ => Libelle(l, "facture", "invoice", "فاتورة"),
    };

    /// <summary>Module dont dépend la lecture de la pièce (droit vérifié avant d'en reprendre les données).</summary>
    async Task<string?> ModuleSource(string? type, int? id) => type switch
    {
        "Document" when id != null => await db.Documents.Where(d => d.Id == id).Select(d => d.Type).FirstOrDefaultAsync() switch
        {
            TypeDocument.Devis => Modules.Devis, TypeDocument.Commande => Modules.CommandesClients, _ => Modules.Factures,
        },
        "BonCommande" => Modules.Commandes,
        "BonStock" => Modules.Livraisons,
        "ContratCommercial" => Modules.Contrats,
        "Reglement" => Modules.Reglements,
        _ => null,
    };

    /// <summary>Factures client échues et non soldées (pour les relances), de la plus ancienne à la plus récente.</summary>
    IQueryable<Document> Echues(DateOnly auj) => db.Documents.AsNoTracking().Where(d => d.Type == TypeDocument.Facture
        && (d.Statut == StatutDocument.Valide || d.Statut == StatutDocument.PayePartiel) && d.TicketPosId == null
        && d.TotalTtc - d.MontantRegle > 0.0005m && (d.DateEcheance ?? d.Date) < auj);

    public async Task<ContexteMessage> Contexte(int? tierId, string? sourceType, int? sourceId, ObjetMessage objet, string langue, string? login, bool verifierDroits = true)
    {
        var auj = DateOnly.FromDateTime(DateTime.Today);
        var soc = await db.Societes.AsNoTracking().FirstAsync();
        var v = new Dictionary<string, string?>
        {
            ["societe.nom"] = soc.RaisonSociale, ["societe.telephone"] = soc.Telephone, ["societe.email"] = soc.Email,
            ["societe.adresse"] = string.Join(", ", new[] { soc.Adresse, soc.CodePostal, soc.Ville }.Where(x => !string.IsNullOrWhiteSpace(x))),
            ["societe.site"] = soc.SiteWeb,
            ["societe.rib"] = string.Join(" — ", new[] { soc.Banque, soc.Rib, soc.Iban }.Where(x => !string.IsNullOrWhiteSpace(x))),
            ["devise"] = soc.Devise, ["aujourd_hui"] = D(auj),
            ["utilisateur.nom"] = login == null ? null : await db.Utilisateurs.AsNoTracking().Where(u => u.Login == login).Select(u => u.NomComplet).FirstOrDefaultAsync(),
        };
        string? reference = null;
        if (sourceType != null && sourceId != null)
        {
            if (verifierDroits && await ModuleSource(sourceType, sourceId) is { } mod) await droits.Exiger(mod, ActionDroit.Lire);
            switch (sourceType)
            {
                case "Document":
                {
                    var d = await db.Documents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sourceId) ?? throw new ErreurMetier("Pièce introuvable.");
                    tierId ??= d.TierId; reference = d.Reference;
                    v["document.type"] = TypeDoc(d.Type, langue); v["document.numero"] = d.Reference; v["document.date"] = D(d.Date);
                    v["document.echeance"] = D(d.DateEcheance); v["document.montant_ht"] = M(d.TotalHt, langue); v["document.montant_ttc"] = M(d.TotalTtc, langue);
                    v["document.reste"] = M(d.ResteAPayer, langue); v["document.objet"] = d.Objet ?? d.ReferenceClient;
                    break;
                }
                case "BonCommande":
                {
                    var b = await db.BonsCommande.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sourceId) ?? throw new ErreurMetier("Bon de commande introuvable.");
                    tierId ??= b.FournisseurId; reference = b.Numero ?? $"BROUILLON-{b.Id}";
                    v["document.type"] = b.EstDemandePrix ? Libelle(langue, "demande de prix", "request for quotation", "طلب عرض سعر") : Libelle(langue, "bon de commande", "purchase order", "أمر شراء");
                    v["document.numero"] = reference; v["document.date"] = D(b.Date); v["document.echeance"] = D(b.DateLivraisonPrevue);
                    v["document.montant_ht"] = M(b.TotalHt, langue); v["document.montant_ttc"] = M(b.TotalTtc, langue);
                    break;
                }
                case "BonStock":
                {
                    var b = await db.BonsStock.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sourceId) ?? throw new ErreurMetier("Bon introuvable.");
                    tierId ??= b.TierId; reference = b.Numero ?? $"BROUILLON-{b.Id}";
                    v["document.type"] = Libelle(langue, "bon de livraison", "delivery note", "وصل تسليم");
                    v["document.numero"] = reference; v["document.date"] = D(b.Date); v["document.objet"] = b.Reference;
                    break;
                }
                case "ContratCommercial":
                {
                    var c = await db.ContratsCommerciaux.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sourceId) ?? throw new ErreurMetier("Contrat introuvable.");
                    tierId ??= c.TierId; reference = c.Numero;
                    v["document.type"] = Libelle(langue, "contrat", "contract", "عقد"); v["document.numero"] = c.Numero; v["document.date"] = D(c.DateSignature ?? c.DateDebut);
                    v["document.echeance"] = D(c.DateFin); v["document.montant_ht"] = M(c.MontantHt, langue); v["document.objet"] = c.Objet;
                    break;
                }
                case "Reglement":
                {
                    var r = await db.Reglements.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sourceId) ?? throw new ErreurMetier("Règlement introuvable.");
                    tierId ??= r.TierId; reference = r.Numero;
                    v["reglement.montant"] = M(r.Montant, langue); v["reglement.date"] = D(r.Date); v["document.numero"] = r.Numero;
                    break;
                }
                default: throw new ErreurMetier("Type de pièce inconnu.");
            }
        }
        Tier? tier = null;
        if (tierId != null)
        {
            tier = await db.Tiers.AsNoTracking().Include(t => t.Contacts).FirstOrDefaultAsync(t => t.Id == tierId) ?? throw new ErreurMetier("Tiers introuvable.");
            var principal = tier.Contacts.OrderByDescending(c => c.Principal).FirstOrDefault();
            v["tiers.nom"] = tier.RaisonSociale; v["tiers.code"] = tier.Code;
            v["tiers.contact"] = principal != null ? $"{principal.Civilite} {principal.Nom}".Trim() : tier.RaisonSociale;
        }
        var nbEchues = 0;
        if (objet == ObjetMessage.RappelPaiement && tierId != null)
        {
            var echues = sourceType == "Document" && sourceId != null
                ? await db.Documents.AsNoTracking().Where(d => d.Id == sourceId && d.Type == TypeDocument.Facture).ToListAsync()
                : await Echues(auj).Where(d => d.TierId == tierId).OrderBy(d => d.DateEcheance ?? d.Date).ToListAsync();
            nbEchues = echues.Count;
            v["relance.nombre"] = echues.Count.ToString();
            v["relance.total"] = M(echues.Sum(d => d.ResteAPayer), langue);
            v["relance.liste"] = string.Join("\n", echues.Select(d => "- " + d.Reference + Libelle(langue,
                $" du {D(d.Date)}, échue le {D(d.DateEcheance ?? d.Date)} : {M(d.ResteAPayer, langue)} {soc.Devise}",
                $" dated {D(d.Date)}, due {D(d.DateEcheance ?? d.Date)}: {M(d.ResteAPayer, langue)} {soc.Devise}",
                $" بتاريخ {D(d.Date)}، مستحقة في {D(d.DateEcheance ?? d.Date)}: {M(d.ResteAPayer, langue)} {soc.Devise}")));
            var plusAncienne = echues.Select(d => d.DateEcheance ?? d.Date).DefaultIfEmpty(auj).Min();
            v["relance.retard_jours"] = Math.Max(0, auj.DayNumber - plusAncienne.DayNumber).ToString();
        }
        return new(v, tier, reference, sourceType, sourceId, nbEchues);
    }

    /// <summary>Modèle à utiliser : celui demandé, sinon le modèle par défaut de l'objet, du canal et de la langue (puis en français, puis libre).</summary>
    async Task<ModeleMessage?> Modele(string? code, ObjetMessage objet, CanalMessage canal, string langue)
    {
        if (!string.IsNullOrWhiteSpace(code))
            return await db.ModelesMessage.AsNoTracking().FirstOrDefaultAsync(m => m.Code == code && m.Actif) ?? throw new ErreurMetier("Modèle de message introuvable.");
        var l = await db.ModelesMessage.AsNoTracking().Where(m => m.Actif && m.Canal == canal && (m.Objet == objet || m.Objet == ObjetMessage.Libre)).ToListAsync();
        return l.OrderByDescending(m => m.Objet == objet).ThenByDescending(m => m.Langue == langue).ThenByDescending(m => m.Langue == "fr")
            .ThenByDescending(m => m.ParDefaut).FirstOrDefault();
    }

    /// <summary>Destinataires possibles : le tiers puis ses contacts (email, mobile ou téléphone).</summary>
    static List<object> Destinataires(Tier? t)
    {
        if (t == null) return [];
        var l = new List<object> { new { Nom = t.RaisonSociale, Fonction = (string?)null, t.Email, Telephone = t.Mobile ?? t.Telephone } };
        foreach (var c in t.Contacts.OrderByDescending(c => c.Principal))
            l.Add(new { Nom = $"{c.Civilite} {c.Nom}".Trim(), c.Fonction, c.Email, c.Telephone });
        return l;
    }

    static string? EmailDefaut(Tier? t) => t == null ? null
        : !string.IsNullOrWhiteSpace(t.Email) ? t.Email : t.Contacts.OrderByDescending(c => c.Principal).Select(c => c.Email).FirstOrDefault(e => !string.IsNullOrWhiteSpace(e));
    static string? TelephoneDefaut(Tier? t) => t == null ? null
        : !string.IsNullOrWhiteSpace(t.Mobile) ? t.Mobile : t.Contacts.OrderByDescending(c => c.Principal).Select(c => c.Telephone).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? t.Telephone;

    /// <summary>Message prêt à relire : destinataire, objet et texte fusionnés depuis le modèle, pièces jointes disponibles.</summary>
    public async Task<object> Preparer(CanalMessage canal, ObjetMessage objet, int? tierId, string? sourceType, int? sourceId, string? modele, string? langue)
    {
        var p = await VerifierActif();
        await droits.Exiger(Modules.Communication, ActionDroit.Creer);
        langue = Traduction.Langues.Contains(langue ?? "") ? langue! : p.CommunicationLangue;
        var ctx = await Contexte(tierId, sourceType, sourceId, objet, langue, acces.Login);
        var m = await Modele(modele, objet, canal, langue);
        var manquantes = new List<string>();
        var sujet = canal == CanalMessage.Email ? Messagerie.Fusionner(m?.Sujet, ctx.Valeurs, manquantes) : null;
        var corps = Messagerie.Fusionner(m?.Corps, ctx.Valeurs, manquantes);
        var modeles = await db.ModelesMessage.AsNoTracking().Where(x => x.Actif && x.Canal == canal).OrderBy(x => x.Objet).ThenBy(x => x.Langue).ThenBy(x => x.Libelle)
            .Select(x => new { x.Code, x.Libelle, x.Objet, x.Langue }).ToListAsync();
        var pieces = sourceType is "Document" or "BonCommande" or "ContratCommercial" && sourceId != null
            ? await db.PiecesJointes.AsNoTracking().Where(x => x.Entite == sourceType && x.EntiteId == sourceId)
                .Select(x => new { x.Id, x.NomFichier, x.Taille }).ToListAsync<object>()
            : [];
        var (unicode, car, seg) = Messagerie.Sms(corps);
        return new
        {
            Canal = canal, Objet = objet, TierId = ctx.Tier?.Id, Tiers = ctx.Tier?.RaisonSociale, Langue = langue, ModeleCode = m?.Code,
            Destinataire = canal == CanalMessage.Email ? EmailDefaut(ctx.Tier) : TelephoneDefaut(ctx.Tier),
            NomDestinataire = ctx.Valeurs.GetValueOrDefault("tiers.contact"),
            Sujet = sujet, Corps = corps, ctx.Reference, ctx.SourceType, ctx.SourceId,
            AvecDocument = canal == CanalMessage.Email && sourceType is "Document" or "BonCommande" or "BonStock",
            Destinataires = Destinataires(ctx.Tier), Modeles = modeles, PiecesJointes = pieces,
            Manquantes = manquantes.Select(k => new { Cle = k, Libelle = Messagerie.Disponibles.FirstOrDefault(d => d.Cle == k).Description }),
            NbEchues = ctx.NbEchues,
            Sms = new { Unicode = unicode, Caracteres = car, Segments = seg, Max = p.SmsLongueurMax },
            EmailActif = p.EmailActif, SmsActif = p.SmsActif,
            Ia = IaDisponible(p),
        };
    }

    static bool IaDisponible(Parametres p) => p.CommunicationIaRedaction && p.AssistantActive && p.AssistantFournisseur != "Aucun";

    // ------------------------------------------------------------------ Envoi

    public async Task<MessageCommunication> Envoyer(MessageSaisie s, string origine = "manuel", CancellationToken ct = default)
    {
        var p = await VerifierActif();
        await droits.Exiger(Modules.Communication, ActionDroit.Creer);
        if (await ModuleSource(s.SourceType, s.SourceId) is { } mod) await droits.Exiger(mod, ActionDroit.Lire);
        var m = await Construire(p, s, origine, acces.Login);
        db.MessagesCommunication.Add(m);
        await db.SaveChangesAsync(ct);
        await Transmettre(m, p, ct);
        return m;
    }

    /// <summary>Contrôle et enregistre le message (destinataires normalisés, pièces jointes, longueur SMS).</summary>
    async Task<MessageCommunication> Construire(Parametres p, MessageSaisie s, string origine, string? login)
    {
        var langue = Traduction.Langues.Contains(s.Langue ?? "") ? s.Langue! : p.CommunicationLangue;
        var corps = (s.Corps ?? "").Trim();
        if (corps.Length == 0) throw new ErreurMetier("Le texte du message est vide.");
        if (s.TierId != null && !await db.Tiers.AnyAsync(t => t.Id == s.TierId)) throw new ErreurMetier("Tiers introuvable.");
        var m = new MessageCommunication
        {
            Canal = s.Canal, Objet = s.Objet, TierId = s.TierId, NomDestinataire = s.NomDestinataire?.Trim(), Corps = corps, Langue = langue,
            SourceType = s.SourceType, SourceId = s.SourceId, ModeleCode = s.ModeleCode, Origine = origine, CreePar = login,
            Statut = StatutMessage.EnAttente,
        };
        if (s.SourceType != null && s.SourceId != null)
            m.Reference = (await Contexte(s.TierId, s.SourceType, s.SourceId, ObjetMessage.Libre, langue, login, false)).Reference;
        if (s.Canal == CanalMessage.Email)
        {
            if (!p.EmailActif) throw new ErreurMetier("L'envoi d'emails n'est pas configuré (Administration › Modules › Communication).");
            var (a, ko) = Messagerie.Emails(s.Destinataire);
            if (ko.Count > 0) throw new ErreurMetier($"Adresse email invalide : {string.Join(", ", ko)}.");
            if (a.Count == 0) throw new ErreurMetier("Indiquez l'adresse email du destinataire.");
            var (cc, koCc) = Messagerie.Emails(s.Copie);
            if (koCc.Count > 0) throw new ErreurMetier($"Adresse email invalide : {string.Join(", ", koCc)}.");
            if (a.Count + cc.Count > 20) throw new ErreurMetier("20 destinataires au plus par email.");
            m.Destinataire = string.Join(", ", a); m.Copie = cc.Count == 0 ? null : string.Join(", ", cc);
            m.Sujet = string.IsNullOrWhiteSpace(s.Sujet) ? throw new ErreurMetier("L'objet de l'email est obligatoire.") : s.Sujet.Trim();
            m.AvecDocument = s.AvecDocument && s.SourceType is "Document" or "BonCommande" or "BonStock" && s.SourceId != null;
            long total = 0;
            foreach (var pj in s.PiecesJointes ?? [])
            {
                byte[] b;
                try { b = Convert.FromBase64String(pj.ContenuBase64.Contains(',') ? pj.ContenuBase64[(pj.ContenuBase64.IndexOf(',') + 1)..] : pj.ContenuBase64); }
                catch (FormatException) { throw new ErreurMetier($"Pièce jointe illisible : {pj.Nom}."); }
                total += b.Length;
                m.PiecesJointes.Add(new PieceJointeMessage { Nom = Path.GetFileName(pj.Nom), TypeMime = string.IsNullOrWhiteSpace(pj.TypeMime) ? "application/octet-stream" : pj.TypeMime, ContenuBase64 = Convert.ToBase64String(b), Taille = b.Length });
            }
            if (s.PiecesJointesExistantes is { Count: > 0 } ids)
            {
                var existantes = await db.PiecesJointes.AsNoTracking().Where(x => ids.Contains(x.Id) && x.Entite == s.SourceType && x.EntiteId == s.SourceId).ToListAsync();
                foreach (var x in existantes)
                {
                    total += x.Contenu.Length;
                    m.PiecesJointes.Add(new PieceJointeMessage { Nom = x.NomFichier, TypeMime = x.TypeMime, ContenuBase64 = Convert.ToBase64String(x.Contenu), Taille = x.Contenu.Length });
                }
            }
            if (total > TailleMaxPieces) throw new ErreurMetier("Pièces jointes trop volumineuses (15 Mo au plus).");
        }
        else
        {
            if (!p.SmsActif) throw new ErreurMetier("L'envoi de SMS n'est pas configuré (Administration › Modules › Communication).");
            var (n, ko) = Messagerie.Telephones(s.Destinataire, p.SmsIndicatif);
            if (ko.Count > 0) throw new ErreurMetier($"Numéro de téléphone invalide : {string.Join(", ", ko)}.");
            if (n.Count == 0) throw new ErreurMetier("Indiquez le numéro de mobile du destinataire.");
            if (n.Count > 20) throw new ErreurMetier("20 numéros au plus par SMS.");
            var (_, car, seg) = Messagerie.Sms(corps);
            if (car > p.SmsLongueurMax) throw new ErreurMetier($"SMS trop long : {car} caractères pour {p.SmsLongueurMax} au plus. Raccourcissez le texte.");
            m.Destinataire = string.Join(", ", n); m.NbSegments = seg;
        }
        return m;
    }

    /// <summary>Envoi effectif ; une erreur passe le message en échec (avec le motif) sans lever d'exception.</summary>
    public async Task Transmettre(MessageCommunication m, Parametres p, CancellationToken ct = default)
    {
        m.Tentatives++;
        try
        {
            var r = m.Canal == CanalMessage.Email ? await EnvoyerEmail(m, p, ct) : await EnvoyerSms(m, p, ct);
            m.Statut = StatutMessage.Envoye; m.EnvoyeLe = DateTime.UtcNow; m.Erreur = null; m.IdExterne = r.IdExterne?.Length > 200 ? r.IdExterne[..200] : r.IdExterne;
        }
        catch (ErreurMetier e)
        {
            m.Statut = StatutMessage.Echec; m.Erreur = e.Message.Length > 1000 ? e.Message[..1000] : e.Message;
            log.LogWarning("Communication : échec {Canal} vers {Dest} : {Erreur}", m.Canal, m.Destinataire, e.Message);
        }
        await db.SaveChangesAsync(ct);
    }

    async Task<ResultatEnvoi> EnvoyerSms(MessageCommunication m, Parametres p, CancellationToken ct)
    {
        var numeros = m.Destinataire.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return p.SmsFournisseur == "PostApi"
            ? await sms.PostApi(p, secrets.Dechiffrer(p.SmsApiCle), numeros, m.Corps, ct)
            : await sms.SmsGate(p, secrets.Dechiffrer(p.SmsGateMotDePasse) ?? "", numeros, m.Corps, ct);
    }

    async Task<ResultatEnvoi> EnvoyerEmail(MessageCommunication m, Parametres p, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(p.SmtpHote)) throw new ErreurMetier("Serveur SMTP non renseigné (Administration › Modules › Communication).");
        var soc = await db.Societes.AsNoTracking().FirstAsync(ct);
        var de = !string.IsNullOrWhiteSpace(p.EmailExpediteur) ? p.EmailExpediteur.Trim() : soc.Email?.Trim();
        if (!Messagerie.EmailValide(de)) throw new ErreurMetier("Adresse d'expédition des emails invalide ou absente (Administration › Modules › Communication).");
        var a = m.Destinataire.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var cc = (m.Copie ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var cci = Messagerie.Emails(p.EmailCopieCachee).Valides;
        var texte = m.Corps + (string.IsNullOrWhiteSpace(p.EmailSignature) ? "" : "\n\n" + p.EmailSignature.Trim());
        var detail = m.AvecDocument ? await DetailHtml(m.SourceType, m.SourceId, m.Langue) : null;
        var html = MiseEnPage(soc, m.Corps, p.EmailSignature, detail, m.Langue);
        var domaine = de!.Split('@')[1];
        var id = $"{Guid.NewGuid():N}@{domaine}";
        var pieces = m.PiecesJointes.Select(x => new PieceMime(x.Nom, x.TypeMime, Convert.FromBase64String(x.ContenuBase64))).ToList();
        var mime = Messagerie.Mime(de, string.IsNullOrWhiteSpace(p.EmailNomExpediteur) ? soc.RaisonSociale : p.EmailNomExpediteur, a, cc,
            p.EmailRepondreA, m.Sujet ?? "", texte, html, pieces, id, DateTimeOffset.Now);
        var client = new ClientSmtp
        {
            Hote = p.SmtpHote.Trim(), Port = p.SmtpPort <= 0 ? 587 : p.SmtpPort, Securite = p.SmtpSecurite,
            Utilisateur = string.IsNullOrWhiteSpace(p.SmtpUtilisateur) ? null : p.SmtpUtilisateur.Trim(), MotDePasse = secrets.Dechiffrer(p.SmtpMotDePasse),
        };
        return await client.Envoyer(de, a.Concat(cc).Concat(cci).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), mime, id, ct);
    }

    /// <summary>Corps HTML de l'email : texte, détail de la pièce, signature et coordonnées de la société.</summary>
    static string MiseEnPage(Societe soc, string corps, string? signature, string? detail, string langue)
    {
        Func<string?, string> h = s => WebUtility.HtmlEncode(s ?? "");
        var sb = new StringBuilder();
        sb.Append($"<!DOCTYPE html><html><body style=\"margin:0;padding:0;background:#f4f6f8\"><div dir=\"{(langue == "ar" ? "rtl" : "ltr")}\" ")
          .Append("style=\"max-width:680px;margin:0 auto;padding:24px;background:#ffffff;font-family:Arial,Helvetica,sans-serif;font-size:14px;line-height:1.5;color:#1f2933\">");
        sb.Append($"<div style=\"font-size:18px;font-weight:bold;color:#0b3b33;margin-bottom:16px\">{h(soc.RaisonSociale)}</div>");
        sb.Append(Messagerie.Html(corps));
        if (detail != null) sb.Append(detail);
        if (!string.IsNullOrWhiteSpace(signature)) sb.Append("<div style=\"margin-top:16px;color:#52606d\">").Append(Messagerie.Html(signature)).Append("</div>");
        var coord = new[] { soc.Adresse, soc.Ville, soc.Telephone, soc.Email, soc.SiteWeb }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => h(x!));
        sb.Append($"<hr style=\"border:none;border-top:1px solid #e4e7eb;margin:20px 0 10px\"><div style=\"font-size:12px;color:#7b8794\">{h(soc.RaisonSociale)} · {string.Join(" · ", coord)}</div>");
        sb.Append("</div></body></html>");
        return sb.ToString();
    }

    /// <summary>Détail de la pièce pour l'email : lignes, quantités, prix et totaux (devis, commande, facture, bon de commande, livraison).</summary>
    public async Task<string?> DetailHtml(string? type, int? id, string langue)
    {
        if (type == null || id == null) return null;
        Func<string?, string> h = s => WebUtility.HtmlEncode(s ?? "");
        var dev = await db.Societes.AsNoTracking().Select(s => s.Devise).FirstAsync();
        string titre; List<(string Des, decimal Qte, decimal? Pu, decimal? Mt)> lignes; List<(string, decimal)> totaux = [];
        switch (type)
        {
            case "Document":
            {
                var d = await db.Documents.AsNoTracking().Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id);
                if (d == null) return null;
                titre = $"{TypeDoc(d.Type, langue)} {d.Reference} — {D(d.Date)}";
                lignes = d.Lignes.OrderBy(l => l.Ordre).Select(l => (l.Designation, l.Quantite, (decimal?)l.PrixUnitaireHt, (decimal?)l.MontantHt)).ToList();
                totaux.Add((Libelle(langue, "Total HT", "Total excl. tax", "المجموع دون ضريبة"), d.TotalHt));
                totaux.Add((Libelle(langue, "TVA", "Tax", "الضريبة"), d.TotalTva));
                if (d.MontantTimbre > 0) totaux.Add((Libelle(langue, "Timbre", "Stamp duty", "الطابع الجبائي"), d.MontantTimbre));
                totaux.Add((Libelle(langue, "Total TTC", "Total incl. tax", "المجموع شامل الضريبة"), d.TotalTtc));
                if (d.Type == TypeDocument.Facture && d.MontantRegle > 0) totaux.Add((Libelle(langue, "Reste à payer", "Balance due", "المتبقي للدفع"), d.ResteAPayer));
                break;
            }
            case "BonCommande":
            {
                var b = await db.BonsCommande.AsNoTracking().Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id);
                if (b == null) return null;
                titre = $"{(b.EstDemandePrix ? Libelle(langue, "Demande de prix", "Request for quotation", "طلب عرض سعر") : Libelle(langue, "Bon de commande", "Purchase order", "أمر شراء"))} {b.Numero} — {D(b.Date)}";
                lignes = b.Lignes.OrderBy(l => l.Ordre).Select(l => (l.Designation, l.Quantite, b.EstDemandePrix ? null : (decimal?)l.PrixUnitaireHt, b.EstDemandePrix ? null : (decimal?)l.MontantHt)).ToList();
                if (!b.EstDemandePrix)
                {
                    totaux.Add((Libelle(langue, "Total HT", "Total excl. tax", "المجموع دون ضريبة"), b.TotalHt));
                    totaux.Add((Libelle(langue, "Total TTC", "Total incl. tax", "المجموع شامل الضريبة"), b.TotalTtc));
                }
                break;
            }
            case "BonStock":
            {
                var b = await db.BonsStock.AsNoTracking().Include(x => x.Lignes).FirstOrDefaultAsync(x => x.Id == id);
                if (b == null) return null;
                titre = $"{Libelle(langue, "Bon de livraison", "Delivery note", "وصل تسليم")} {b.Numero} — {D(b.Date)}";
                lignes = b.Lignes.OrderBy(l => l.Ordre).Select(l => (l.Designation, l.Quantite, (decimal?)null, (decimal?)null)).ToList();
                break;
            }
            default: return null;
        }
        var prix = lignes.Any(l => l.Pu != null);
        var th = "style=\"text-align:start;padding:6px 8px;border-bottom:2px solid #cbd2d9;font-size:12px;color:#52606d\"";
        var td = "style=\"padding:6px 8px;border-bottom:1px solid #e4e7eb\"";
        var tdn = "style=\"padding:6px 8px;border-bottom:1px solid #e4e7eb;text-align:end;white-space:nowrap\"";
        var sb = new StringBuilder();
        sb.Append($"<div style=\"margin:18px 0;border:1px solid #e4e7eb;border-radius:6px;padding:12px\"><div style=\"font-weight:bold;margin-bottom:8px\">{h(titre)}</div>");
        sb.Append("<table style=\"width:100%;border-collapse:collapse;font-size:13px\"><tr>")
          .Append($"<th {th}>{Libelle(langue, "Désignation", "Description", "البيان")}</th><th {th}>{Libelle(langue, "Qté", "Qty", "الكمية")}</th>");
        if (prix) sb.Append($"<th {th}>{Libelle(langue, "P.U. HT", "Unit price", "سعر الوحدة")}</th><th {th}>{Libelle(langue, "Montant HT", "Amount", "المبلغ")}</th>");
        sb.Append("</tr>");
        foreach (var l in lignes.Take(200))
        {
            sb.Append($"<tr><td {td}>{h(l.Des)}</td><td {tdn}>{l.Qte.ToString("0.###", Culture(langue))}</td>");
            if (prix) sb.Append($"<td {tdn}>{(l.Pu == null ? "" : M(l.Pu.Value, langue))}</td><td {tdn}>{(l.Mt == null ? "" : M(l.Mt.Value, langue))}</td>");
            sb.Append("</tr>");
        }
        sb.Append("</table>");
        if (totaux.Count > 0)
        {
            sb.Append("<table style=\"margin-top:8px;margin-inline-start:auto;border-collapse:collapse;font-size:13px\">");
            foreach (var (k, v) in totaux)
                sb.Append($"<tr><td style=\"padding:3px 8px;color:#52606d\">{h(k)}</td><td style=\"padding:3px 8px;text-align:end;font-weight:bold;white-space:nowrap\">{M(v, langue)} {h(dev)}</td></tr>");
            sb.Append("</table>");
        }
        sb.Append("</div>");
        return sb.ToString();
    }

    /// <summary>Renvoi d'un message en échec (ou en attente), avec le même texte et les mêmes pièces jointes.</summary>
    public async Task<MessageCommunication> Renvoyer(int id, CancellationToken ct = default)
    {
        var p = await VerifierActif();
        await droits.Exiger(Modules.Communication, ActionDroit.Creer);
        var m = await db.MessagesCommunication.Include(x => x.PiecesJointes).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new ErreurMetier("Message introuvable.");
        if (m.Statut is not (StatutMessage.Echec or StatutMessage.EnAttente)) throw new ErreurMetier("Seul un message en échec ou en attente se renvoie.");
        await Transmettre(m, p, ct);
        return m;
    }

    /// <summary>Message de test vers une adresse ou un numéro, avec la configuration enregistrée.</summary>
    public async Task<MessageCommunication> Tester(CanalMessage canal, string destinataire, CancellationToken ct = default)
    {
        var p = await VerifierActif();
        await droits.Exiger(Modules.Parametrage, ActionDroit.Modifier);
        var soc = await db.Societes.AsNoTracking().FirstAsync(ct);
        var m = await Construire(p, new MessageSaisie(canal, ObjetMessage.Libre, null, destinataire, null, null,
            $"Test — {soc.RaisonSociale}", canal == CanalMessage.Email
                ? $"Ceci est un message de test envoyé par l'ERP de {soc.RaisonSociale}.\nLa configuration de l'envoi des emails fonctionne."
                : $"{soc.RaisonSociale} : SMS de test de l'ERP. La configuration fonctionne.",
            false, null, null, null, null), "test", acces.Login);
        db.MessagesCommunication.Add(m);
        await db.SaveChangesAsync(ct);
        await Transmettre(m, p, ct);
        return m;
    }

    // ------------------------------------------------------------------ Relances de paiement

    /// <summary>Clients à relancer : factures échues non soldées, dernière relance, coordonnées disponibles.</summary>
    public async Task<List<RelanceClient>> Relances(DateOnly auj)
    {
        var echues = await Echues(auj).Select(d => new { d.TierId, d.Tier!.RaisonSociale, Reste = d.TotalTtc - d.MontantRegle, Echeance = d.DateEcheance ?? d.Date }).ToListAsync();
        var ids = echues.Select(e => e.TierId).Distinct().ToList();
        var tiers = await db.Tiers.AsNoTracking().Include(t => t.Contacts).Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id);
        var dernieres = await db.MessagesCommunication.AsNoTracking()
            .Where(m => m.TierId != null && ids.Contains(m.TierId.Value) && m.Objet == ObjetMessage.RappelPaiement && m.Statut == StatutMessage.Envoye)
            .GroupBy(m => m.TierId).Select(g => new { TierId = g.Key, Date = g.Max(m => m.EnvoyeLe), Nb = g.Count() }).ToListAsync();
        return echues.GroupBy(e => e.TierId).Select(g =>
        {
            var t = tiers[g.Key];
            var der = dernieres.FirstOrDefault(x => x.TierId == g.Key);
            var plus = g.Min(x => x.Echeance);
            return new RelanceClient(g.Key, t.RaisonSociale, t.Code, g.Count(), g.Sum(x => x.Reste), plus, auj.DayNumber - plus.DayNumber,
                EmailDefaut(t), TelephoneDefaut(t), der?.Date, der?.Nb ?? 0);
        }).OrderByDescending(x => x.RetardJours).ToList();
    }

    /// <summary>Relance des clients choisis par email et/ou SMS (modèle « rappel de paiement » de la langue choisie).</summary>
    public async Task<ResultatRelance> Relancer(List<int> tierIds, bool email, bool parSms, string? langue, string origine, CancellationToken ct = default)
    {
        var p = await VerifierActif();
        if (origine != "automatique") await droits.Exiger(Modules.Communication, ActionDroit.Creer);
        if (!email && !parSms) throw new ErreurMetier("Choisissez l'email, le SMS ou les deux.");
        langue = Traduction.Langues.Contains(langue ?? "") ? langue! : p.CommunicationLangue;
        var login = origine == "automatique" ? "système" : acces.Login;
        int envoyes = 0, echecs = 0; var sansCoordonnees = new List<string>();
        foreach (var id in tierIds.Distinct().Take(500))
        {
            var ctx = await Contexte(id, null, null, ObjetMessage.RappelPaiement, langue, login, false);
            if (ctx.NbEchues == 0 || ctx.Tier == null) continue;
            var fait = false;
            foreach (var canal in new[] { (CanalMessage.Email, email && p.EmailActif), (CanalMessage.Sms, parSms && p.SmsActif) }.Where(x => x.Item2).Select(x => x.Item1))
            {
                var dest = canal == CanalMessage.Email ? EmailDefaut(ctx.Tier) : TelephoneDefaut(ctx.Tier);
                if (string.IsNullOrWhiteSpace(dest)) continue;
                var modele = await Modele(null, ObjetMessage.RappelPaiement, canal, langue);
                if (modele == null) continue;
                MessageCommunication m;
                try
                {
                    m = await Construire(p, new MessageSaisie(canal, ObjetMessage.RappelPaiement, id, dest, ctx.Valeurs.GetValueOrDefault("tiers.contact"), null,
                        Messagerie.Fusionner(modele.Sujet, ctx.Valeurs), Messagerie.Fusionner(modele.Corps, ctx.Valeurs), false, null, null, modele.Code, langue), origine, login);
                }
                catch (ErreurMetier) { echecs++; continue; }   // coordonnée invalide : signalée par le compteur
                db.MessagesCommunication.Add(m);
                await db.SaveChangesAsync(ct);
                await Transmettre(m, p, ct);
                if (m.Statut == StatutMessage.Envoye) envoyes++; else echecs++;
                fait = true;
            }
            if (!fait) sansCoordonnees.Add(ctx.Tier.RaisonSociale);
        }
        return new(envoyes, echecs, sansCoordonnees);
    }

    /// <summary>
    /// Relances automatiques : pour chaque client, la relance n° k part quand la plus ancienne facture échue a au moins
    /// le k-ième nombre de jours de retard paramétré, au plus une fois tous les 3 jours.
    /// </summary>
    public async Task<int> RelancesAutomatiques(DateOnly auj, CancellationToken ct = default)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync(ct);
        if (!p.CommunicationActive || !p.RelancesAuto || (!p.EmailActif && !p.SmsActif)) return 0;
        if (!await db.ModelesMessage.AnyAsync(ct)) await InitialiserModeles();
        var etapes = p.RelancesEtapes.Split(',', ';', ' ').Select(x => int.TryParse(x, out var n) ? n : -1).Where(n => n >= 0).Distinct().Order().ToList();
        if (etapes.Count == 0) return 0;
        var debut = DateTime.UtcNow.AddDays(-365);
        var candidats = await Echues(auj).GroupBy(d => d.TierId)
            .Select(g => new { TierId = g.Key, Plus = g.Min(d => d.DateEcheance ?? d.Date), Total = g.Sum(d => d.TotalTtc - d.MontantRegle) }).ToListAsync(ct);
        var aRelancer = new List<int>();
        foreach (var c in candidats.Where(c => c.Total >= p.RelancesMontantMin))
        {
            var retard = auj.DayNumber - c.Plus.DayNumber;
            var depuisEcheance = DateTime.SpecifyKind(c.Plus.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            var auto = await db.MessagesCommunication.Where(m => m.TierId == c.TierId && m.Objet == ObjetMessage.RappelPaiement && m.Origine == "automatique"
                && m.Statut == StatutMessage.Envoye && m.CreeLe >= depuisEcheance && m.CreeLe >= debut).Select(m => m.CreeLe).ToListAsync(ct);
            var faites = auto.Select(d => d.Date).Distinct().Count();
            if (faites >= etapes.Count || retard < etapes[faites]) continue;
            if (auto.Count > 0 && auto.Max() > DateTime.UtcNow.AddDays(-3)) continue;
            aRelancer.Add(c.TierId);
        }
        if (aRelancer.Count == 0) return 0;
        var r = await Relancer(aRelancer, p.RelancesCanal is "Email" or "Les2", p.RelancesCanal is "Sms" or "Les2", p.CommunicationLangue, "automatique", ct);
        return r.Envoyes;
    }

    /// <summary>Messages restés en attente (créés hors écran) : nouvel essai, 3 tentatives au plus.</summary>
    public async Task<int> EnvoyerEnAttente(CancellationToken ct = default)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync(ct);
        if (!p.CommunicationActive) return 0;
        var limite = DateTime.UtcNow.AddMinutes(-2);
        var l = await db.MessagesCommunication.Include(m => m.PiecesJointes)
            .Where(m => m.Statut == StatutMessage.EnAttente && m.Tentatives < 3 && m.CreeLe < limite).Take(50).ToListAsync(ct);
        foreach (var m in l) await Transmettre(m, p, ct);
        return l.Count;
    }

    // ------------------------------------------------------------------ Rédaction par l'IA

    /// <summary>
    /// Texte rédigé (ou reformulé) par l'IA à partir de la consigne et du contexte du message (société, destinataire, pièce, montants).
    /// Désactivé par défaut : ces informations sont alors envoyées au fournisseur d'IA configuré pour l'assistant.
    /// </summary>
    public async Task<TexteRedige> Rediger(RedactionIa r, CancellationToken ct = default)
    {
        var p = await VerifierActif();
        await droits.Exiger(Modules.Communication, ActionDroit.Creer);
        if (!IaDisponible(p)) throw new ErreurMetier("La rédaction par l'IA n'est pas activée (Administration › Modules › Communication et Assistant IA).");
        var cle = secrets.Dechiffrer(p.AssistantCle) ?? "";
        if (p.AssistantFournisseur != "Ollama" && cle.Length == 0) throw new ErreurMetier("Clé d'API de l'assistant manquante (Administration › Modules › Assistant IA).");
        var langue = Traduction.Langues.Contains(r.Langue ?? "") ? r.Langue! : p.CommunicationLangue;
        var ctx = await Contexte(r.TierId, r.SourceType, r.SourceId, r.Objet, langue, acces.Login);
        var faits = string.Join("\n", ctx.Valeurs.Where(kv => !string.IsNullOrWhiteSpace(kv.Value) && kv.Key != "societe.rib").Select(kv => $"{kv.Key} = {kv.Value}"));
        var sms = r.Canal == CanalMessage.Sms;
        var systeme = $"Tu rédiges un {(sms ? "SMS" : "email")} professionnel au nom de la société, en {Traduction.NomLangue(langue)}, "
            + $"objet : {r.Objet}. Utilise uniquement les faits fournis, n'invente ni montant, ni date, ni engagement. "
            + (sms ? $"SMS de {Math.Min(p.SmsLongueurMax, 300)} caractères au plus, sans objet. Réponds uniquement par le texte du SMS."
                   : "Réponds au format : première ligne « OBJET: … », puis une ligne vide, puis le corps de l'email (formule d'appel, texte, formule de politesse, signature).")
            + "\nFaits :\n" + faits;
        var demande = (string.IsNullOrWhiteSpace(r.Consigne) ? "Rédige le message." : r.Consigne.Trim())
            + (string.IsNullOrWhiteSpace(r.Corps) ? "" : "\n\nTexte actuel à améliorer :\n" + r.Corps);
        if (demande.Length > 3000) demande = demande[..3000];
        string texte;
        try { (texte, _, _) = await llm.Completer(p, cle, systeme, demande, Math.Max(p.AssistantMaxJetons, sms ? 200 : 700), ct); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        { throw new ErreurMetier("Le service d'IA est injoignable."); }
        string? sujet = r.Sujet; var corps = texte.Trim();
        if (!sms && (corps.StartsWith("OBJET:", StringComparison.OrdinalIgnoreCase) || corps.StartsWith("SUBJECT:", StringComparison.OrdinalIgnoreCase) || corps.StartsWith("الموضوع:")))
        {
            var fin = corps.IndexOf('\n');
            sujet = (fin < 0 ? corps : corps[..fin])[(corps.IndexOf(':') + 1)..].Trim();
            corps = fin < 0 ? "" : corps[(fin + 1)..].Trim();
        }
        db.JournalAssistant.Add(new JournalAssistant { Utilisateur = acces.Login ?? "", Question = "[communication] " + (r.Consigne ?? r.Objet.ToString()), Outil = "communication_redaction", Source = "ia" });
        await db.SaveChangesAsync(ct);
        return new(sms ? null : sujet, corps);
    }

    // ------------------------------------------------------------------ Assistant

    /// <summary>
    /// Brouillon préparé pour l'assistant : destinataire reconnu dans la question, pièce citée (numéro) ou dernière pièce du type
    /// demandé, modèle de l'objet. Rien n'est envoyé : l'utilisateur relit puis envoie depuis la fenêtre d'envoi.
    /// </summary>
    public async Task<(string Texte, object? Brouillon)> PreparerPourAssistant(string question, Messagerie.DemandeMessage d, string langue)
    {
        var p = await db.Parametres.AsNoTracking().FirstAsync();
        if (!p.EmailActif && !p.SmsActif) return (Traduction.T("Aucun canal d'envoi n'est configuré : réglez l'email ou le SMS dans Administration › Modules › Communication."), null);
        var canal = d.Canal ?? (p.EmailActif ? CanalMessage.Email : CanalMessage.Sms);
        if (canal == CanalMessage.Email && !p.EmailActif) return (Traduction.T("L'envoi d'emails n'est pas configuré. Voulez-vous plutôt un SMS ?"), null);
        if (canal == CanalMessage.Sms && !p.SmsActif) return (Traduction.T("L'envoi de SMS n'est pas configuré. Voulez-vous plutôt un email ?"), null);
        string? sourceType = null; int? sourceId = null; int? tierId = null;
        if (d.Numero != null)
        {
            var doc = await db.Documents.AsNoTracking().Where(x => x.Numero == d.Numero).Select(x => new { x.Id, x.TierId, x.Type }).FirstOrDefaultAsync();
            if (doc != null) { sourceType = "Document"; sourceId = doc.Id; tierId = doc.TierId; }
            else if (await db.BonsCommande.AsNoTracking().Where(x => x.Numero == d.Numero).Select(x => new { x.Id, x.FournisseurId }).FirstOrDefaultAsync() is { } bc)
            { sourceType = "BonCommande"; sourceId = bc.Id; tierId = bc.FournisseurId; }
            else if (await db.BonsStock.AsNoTracking().Where(x => x.Numero == d.Numero).Select(x => new { x.Id, x.TierId }).FirstOrDefaultAsync() is { } bs)
            { sourceType = "BonStock"; sourceId = bs.Id; tierId = bs.TierId; }
            else if (await db.ContratsCommerciaux.AsNoTracking().Where(x => x.Numero == d.Numero).Select(x => new { x.Id, x.TierId }).FirstOrDefaultAsync() is { } cc)
            { sourceType = "ContratCommercial"; sourceId = cc.Id; tierId = cc.TierId; }
        }
        if (tierId == null)
        {
            var noms = await db.Tiers.AsNoTracking().Where(t => t.Actif).Select(t => new { t.Id, t.RaisonSociale, t.NomCommercial, t.Code }).ToListAsync();
            var meilleur = noms.Select(t => new { t.Id, Score = Math.Max(Messagerie.Correspondance(d.Normalisee, t.RaisonSociale), Messagerie.Correspondance(d.Normalisee, t.NomCommercial)) })
                .Where(x => x.Score > 0).OrderByDescending(x => x.Score).Take(2).ToList();
            if (meilleur.Count == 0)
                return (Traduction.T("À qui dois-je écrire ? Citez le nom du client, du fournisseur ou du prospect (ou le numéro de la pièce)."), null);
            if (meilleur.Count == 2 && meilleur[0].Score == meilleur[1].Score)
            {
                var deux = noms.Where(n => n.Id == meilleur[0].Id || n.Id == meilleur[1].Id).Select(n => n.RaisonSociale);
                return (Traduction.F($"Plusieurs tiers correspondent ({string.Join(", ", deux)}) : précisez le nom complet."), null);
            }
            tierId = meilleur[0].Id;
        }
        // Pièce du type demandé la plus récente du tiers, si aucune n'est citée
        if (sourceId == null)
        {
            TypeDocument? type = d.Objet switch
            {
                ObjetMessage.Devis => TypeDocument.Devis, ObjetMessage.CommandeClient => TypeDocument.Commande,
                ObjetMessage.Facture => TypeDocument.Facture, ObjetMessage.Avoir => TypeDocument.Avoir, _ => null,
            };
            if (type != null)
            {
                var doc = await db.Documents.AsNoTracking().Where(x => x.TierId == tierId && x.Type == type && x.Statut != StatutDocument.Annule)
                    .OrderByDescending(x => x.Statut != StatutDocument.Brouillon).ThenByDescending(x => x.Date).ThenByDescending(x => x.Id).Select(x => (int?)x.Id).FirstOrDefaultAsync();
                if (doc != null) { sourceType = "Document"; sourceId = doc; }
            }
            else if (d.Objet is ObjetMessage.BonCommandeFournisseur or ObjetMessage.DemandePrix)
            {
                var dp = d.Objet == ObjetMessage.DemandePrix;
                var bc = await db.BonsCommande.AsNoTracking().Where(x => x.FournisseurId == tierId && x.EstDemandePrix == dp && x.Statut != StatutBonCommande.Annule)
                    .OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).Select(x => (int?)x.Id).FirstOrDefaultAsync();
                if (bc != null) { sourceType = "BonCommande"; sourceId = bc; }
            }
            else if (d.Objet == ObjetMessage.BonLivraison)
            {
                var bs = await db.BonsStock.AsNoTracking().Where(x => x.TierId == tierId && x.Type == TypeBonStock.Livraison && x.Statut != StatutBonStock.Annule)
                    .OrderByDescending(x => x.Date).ThenByDescending(x => x.Id).Select(x => (int?)x.Id).FirstOrDefaultAsync();
                if (bs != null) { sourceType = "BonStock"; sourceId = bs; }
            }
        }
        if (await ModuleSource(sourceType, sourceId) is { } mod && !await droits.Peut(mod, ActionDroit.Lire)) { sourceType = null; sourceId = null; }
        var ctx = await Contexte(tierId, sourceType, sourceId, d.Objet, langue, acces.Login, false);
        if (d.Objet == ObjetMessage.RappelPaiement && ctx.NbEchues == 0)
            return (Traduction.F($"{ctx.Tier?.RaisonSociale} n'a aucune facture échue impayée : pas de rappel à envoyer."), null);
        var modele = await Modele(null, d.Objet, canal, langue);
        var manquantes = new List<string>();
        var sujet = canal == CanalMessage.Email ? Messagerie.Fusionner(modele?.Sujet, ctx.Valeurs, manquantes) : null;
        var corps = Messagerie.Fusionner(modele?.Corps, ctx.Valeurs, manquantes);
        var source = "local";
        if (IaDisponible(p) && (d.Objet == ObjetMessage.Libre || question.Length > 60))
        {
            try
            {
                var r = await Rediger(new RedactionIa(canal, d.Objet, tierId, sourceType, sourceId, question, langue, sujet, corps));
                sujet = r.Sujet ?? sujet; corps = r.Corps; source = "ia";
            }
            catch (ErreurMetier e) { log.LogInformation("Communication : rédaction IA impossible ({Motif})", e.Message); }
        }
        var dest = canal == CanalMessage.Email ? EmailDefaut(ctx.Tier) : TelephoneDefaut(ctx.Tier);
        var brouillon = new
        {
            Canal = canal, Objet = d.Objet, TierId = tierId, Tiers = ctx.Tier?.RaisonSociale, Destinataire = dest,
            NomDestinataire = ctx.Valeurs.GetValueOrDefault("tiers.contact"), Sujet = sujet, Corps = corps, SourceType = sourceType, SourceId = sourceId,
            ctx.Reference, ModeleCode = modele?.Code, Langue = langue, Source = source,
            AvecDocument = canal == CanalMessage.Email && sourceType is "Document" or "BonCommande" or "BonStock",
        };
        var quoi = canal == CanalMessage.Email ? Traduction.T("Email") : Traduction.T("SMS");
        var texte = Traduction.F($"{quoi} préparé pour {ctx.Tier?.RaisonSociale}") + (ctx.Reference != null ? $" ({ctx.Reference})" : "")
            + (string.IsNullOrWhiteSpace(dest) ? Traduction.T(" : aucune coordonnée n'est enregistrée, complétez le destinataire.") : Traduction.T(". Relisez-le puis envoyez-le :"));
        return (texte, brouillon);
    }
}

/// <summary>Tâche de fond : renvoi des messages en attente et relances de paiement automatiques (une fois par jour, à partir de 9 h).</summary>
public class CommunicationJob(IServiceScopeFactory scopes, ILogger<CommunicationJob> log) : BackgroundService
{
    DateOnly derniereRelance;

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        try { await Task.Delay(TimeSpan.FromMinutes(3), stop); } catch (OperationCanceledException) { return; }
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var s = scope.ServiceProvider.GetRequiredService<CommunicationService>();
                await s.EnvoyerEnAttente(stop);
                var auj = DateOnly.FromDateTime(DateTime.Now);
                if (derniereRelance != auj && DateTime.Now.Hour >= 9)
                {
                    var n = await s.RelancesAutomatiques(auj, stop);
                    derniereRelance = auj;
                    if (n > 0) log.LogInformation("Communication : {N} relance(s) de paiement envoyée(s)", n);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogError(ex, "Communication : tâche de fond"); }
            try { await Task.Delay(TimeSpan.FromMinutes(30), stop); } catch (OperationCanceledException) { return; }
        }
    }
}
