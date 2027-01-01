using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public record EncoursTier(decimal Factures, decimal Avoirs, decimal Encours, decimal Plafond, bool Depasse, int FacturesEchues);

public class TierService(ErpDbContext db, SequenceService sequences)
{
    static readonly StatutDocument[] Comptables = { StatutDocument.Valide, StatutDocument.PayePartiel, StatutDocument.Paye };

    static void SansNavigations(Tier t)
    {
        t.FormeJuridique = null; t.RegimeFiscal = null; t.TauxRetenue = null; t.TauxRetenueAchat = null;
        t.ModePaiement = null; t.ConditionPaiement = null;
        foreach (var c in t.Comptes) c.Banque = null;
    }

    /// <summary>Contrôle d'un champ seulement s'il est saisi ou modifié : une fiche ancienne mal renseignée reste enregistrable.</summary>
    static void Controler(string? valeur, string? avant, bool nouveau, string? erreur)
    {
        if (erreur != null && (nouveau || (valeur ?? "").Trim() != (avant ?? "").Trim())) throw new ErreurMetier(erreur);
    }

    public async Task Valider(Tier t, Tier? existant = null)
    {
        SansNavigations(t);
        var p = await db.Parametres.FirstAsync();
        var nouveau = existant == null;
        if (!(t.EstClient || t.EstFournisseur || t.EstProspect))
            throw new ErreurMetier("Cochez au moins un type : client, fournisseur ou prospect.");
        t.RaisonSociale = (t.RaisonSociale ?? "").Trim();
        if (string.IsNullOrWhiteSpace(t.RaisonSociale))
            throw new ErreurMetier(t.TypePersonne == TypePersonne.Physique ? "Le nom est obligatoire." : "La raison sociale / le nom est obligatoire.");

        if (t.TypePersonne == null)
        {
            var fj = t.FormeJuridiqueId == null ? null : await db.FormesJuridiques.AsNoTracking().FirstOrDefaultAsync(x => x.Id == t.FormeJuridiqueId);
            t.TypePersonne = fj?.TypePersonne ?? (!string.IsNullOrWhiteSpace(t.Prenom) || t.TypeIdentifiant is TypeIdentifiant.Cin or TypeIdentifiant.Passeport or TypeIdentifiant.CarteSejour
                ? TypePersonne.Physique : TypePersonne.Morale);
        }
        // Type de tiers : une société n'a pas de prénom et s'identifie par un matricule fiscal (ou un identifiant étranger)
        if (t.TypePersonne == TypePersonne.Morale)
        {
            t.Prenom = null;
            if (t.TypeIdentifiant is TypeIdentifiant.Cin or TypeIdentifiant.Passeport or TypeIdentifiant.CarteSejour)
                throw new ErreurMetier("Une société s'identifie par son matricule fiscal (ou « Autre / étranger ») : la CIN, le passeport et la carte de séjour concernent une personne physique.");
        }
        t.Prenom = string.IsNullOrWhiteSpace(t.Prenom) ? null : t.Prenom.Trim();

        // Statut : actif, bloqué ou inactif — un tiers inactif n'est pas « bloqué » en plus
        if (!t.Actif) t.Bloque = false;

        // Coordonnées
        t.Pays = string.IsNullOrWhiteSpace(t.Pays) ? (existant?.Pays ?? "JO") : t.Pays.Trim().ToUpperInvariant();
        if (!System.Text.RegularExpressions.Regex.IsMatch(t.Pays, "^[A-Z]{2}$")) throw new ErreurMetier($"Pays « {t.Pays} » invalide : code ISO à 2 lettres attendu (TN, JO, FR…).");
        if ((nouveau || t.Pays != existant!.Pays) && !await ReferentielAdresses.PaysConnu(db, t.Pays))
            throw new ErreurMetier($"Pays « {t.Pays} » absent de la liste : ajoutez-le dans Paramétrage › Pays, gouvernorats et villes.");
        var geo = await ReferentielAdresses.Gouvernorats(db, t.Pays);
        (t.Gouvernorat, t.Ville) = Coordonnees.Normaliser(geo, t.Gouvernorat, t.Ville);
        if ((nouveau || t.Pays != existant!.Pays || t.Gouvernorat != existant.Gouvernorat || t.Ville != existant.Ville)
            && Coordonnees.ErreurLocalite(geo, t.Gouvernorat, t.Ville) is { } erreurLocalite) throw new ErreurMetier(erreurLocalite);
        t.Email = string.IsNullOrWhiteSpace(t.Email) ? null : t.Email.Trim().ToLowerInvariant();
        t.Telephone = string.IsNullOrWhiteSpace(t.Telephone) ? null : t.Telephone.Trim();
        t.Mobile = string.IsNullOrWhiteSpace(t.Mobile) ? null : t.Mobile.Trim();
        t.CodePostal = string.IsNullOrWhiteSpace(t.CodePostal) ? null : t.CodePostal.Trim().ToUpperInvariant();
        var paysChange = !nouveau && t.Pays != existant!.Pays;
        Controler(t.Telephone, existant?.Telephone, nouveau || paysChange, Coordonnees.ErreurTelephone(t.Telephone, t.Pays));
        Controler(t.Mobile, existant?.Mobile, nouveau || paysChange, Coordonnees.ErreurTelephone(t.Mobile, t.Pays, "Mobile"));
        Controler(t.Email, existant?.Email, nouveau, Coordonnees.ErreurEmail(t.Email));
        Controler(t.CodePostal, existant?.CodePostal, nouveau || paysChange, Coordonnees.ErreurCodePostal(t.CodePostal, t.Pays));
        if (t.TypeIdentifiant != TypeIdentifiant.MatriculeFiscal)
        {
            t.Identifiant = string.IsNullOrWhiteSpace(t.Identifiant) ? null : t.Identifiant.Trim().ToUpperInvariant();
            Controler(t.Identifiant, existant?.Identifiant, nouveau || t.TypeIdentifiant != existant!.TypeIdentifiant,
                Coordonnees.ErreurIdentifiant(t.TypeIdentifiant, t.Identifiant, t.Pays));
        }

        // Contacts : lignes vides ignorées, nom obligatoire, formats contrôlés, un seul contact principal
        t.Contacts = t.Contacts.Where(c => !string.IsNullOrWhiteSpace(c.Nom) || !string.IsNullOrWhiteSpace(c.Telephone) || !string.IsNullOrWhiteSpace(c.Email)
            || !string.IsNullOrWhiteSpace(c.Fonction)).ToList();
        for (var i = 0; i < t.Contacts.Count; i++)
        {
            var c = t.Contacts[i];
            var avant = existant?.Contacts.FirstOrDefault(x => x.Id == c.Id && c.Id != 0);
            c.Nom = (c.Nom ?? "").Trim();
            if (c.Nom == "") throw new ErreurMetier($"Contact n° {i + 1} : le nom est obligatoire.");
            c.Civilite = string.IsNullOrWhiteSpace(c.Civilite) ? null : c.Civilite.Trim();
            c.Fonction = string.IsNullOrWhiteSpace(c.Fonction) ? null : c.Fonction.Trim();
            c.Telephone = string.IsNullOrWhiteSpace(c.Telephone) ? null : c.Telephone.Trim();
            c.Email = string.IsNullOrWhiteSpace(c.Email) ? null : c.Email.Trim().ToLowerInvariant();
            Controler(c.Telephone, avant?.Telephone, avant == null || paysChange, Coordonnees.ErreurTelephone(c.Telephone, t.Pays, $"Contact {c.Nom} : téléphone"));
            Controler(c.Email, avant?.Email, avant == null, Coordonnees.ErreurEmail(c.Email, $"Contact {c.Nom} : e-mail"));
        }
        var principal = t.Contacts.FirstOrDefault(c => c.Principal) ?? t.Contacts.FirstOrDefault();
        foreach (var c in t.Contacts) c.Principal = c == principal;
        var ribPrincipal = t.Comptes.FirstOrDefault(c => c.Principal) ?? t.Comptes.FirstOrDefault();
        foreach (var c in t.Comptes) c.Principal = c == ribPrincipal;
        if (t.TypeIdentifiant == TypeIdentifiant.MatriculeFiscal && !string.IsNullOrWhiteSpace(t.MatriculeFiscal))
        {
            if (Validateurs.ErreurIdentifiantFiscal(t.MatriculeFiscal, t.Pays) is { } erreurMf) throw new ErreurMetier(erreurMf);
            t.MatriculeFiscal = Validateurs.NormaliserIdentifiantFiscal(t.MatriculeFiscal, t.Pays);
            if (await db.Tiers.AsNoTracking().FirstOrDefaultAsync(x => x.Id != t.Id && x.MatriculeFiscal == t.MatriculeFiscal) is { } d)
                throw new ErreurMetier($"Ce numéro fiscal est déjà celui de {d.Code} — {d.NomComplet} ({Roles(d)}). Un même tiers ne se crée qu'une fois : ouvrez sa fiche et cochez le rôle voulu (client, fournisseur, prospect).");
        }
        if (t.FormeJuridiqueId != null && !t.EstProspect && t.TypeIdentifiant == TypeIdentifiant.MatriculeFiscal
            && string.IsNullOrWhiteSpace(t.MatriculeFiscal))
        {
            var fj = await db.FormesJuridiques.FindAsync(t.FormeJuridiqueId);
            if (fj?.TypePersonne == TypePersonne.Morale)
                throw new ErreurMetier(Validateurs.Tunisie(t.Pays) ? "Le matricule fiscal est obligatoire pour une personne morale." : "Le numéro fiscal (TIN) est obligatoire pour une personne morale.");
        }
        if (t.SoumisRetenue && t.TauxRetenueId == null)
            throw new ErreurMetier("Choisissez le taux de retenue à la source pratiqué par ce client.");
        foreach (var c in t.Comptes)
        {
            c.Rib = (c.Rib ?? "").Replace(" ", "");
            c.Iban = string.IsNullOrWhiteSpace(c.Iban) ? c.Iban : c.Iban.Replace(" ", "").ToUpperInvariant();
            if (!Validateurs.Tunisie(t.Pays))
            {
                // Jordanie : n° de compte libre, IBAN JO de 30 caractères dont la banque (4 lettres) suit la clé
                if (c.Iban is { Length: >= 8 } ib && ib.StartsWith("JO"))
                    c.BanqueId ??= (await db.Banques.FirstOrDefaultAsync(b => b.Code == ib.Substring(4, 4)))?.Id;
                if (c.Iban is { } j && j.StartsWith("JO") && j.Length != 30) throw new ErreurMetier($"IBAN {c.Iban} : un IBAN jordanien comporte 30 caractères.");
                if (!string.IsNullOrWhiteSpace(c.Iban) && !Validateurs.IbanValide(c.Iban)) throw new ErreurMetier($"IBAN {c.Iban} invalide.");
                continue;
            }
            var err = Validateurs.ErreurRib(c.Rib, p.VerifierCleRib);
            if (err != null) throw new ErreurMetier($"RIB {c.Rib} : {err}");
            if (c.Rib.Length == 20)
            {
                c.BanqueId ??= (await db.Banques.FirstOrDefaultAsync(b => b.Code == c.Rib.Substring(0, 2)))?.Id;
                if (string.IsNullOrWhiteSpace(c.Iban)) c.Iban = Validateurs.IbanDepuisRib(c.Rib);
            }
            if (!string.IsNullOrWhiteSpace(c.Iban) && !Validateurs.IbanValide(c.Iban))
                throw new ErreurMetier($"IBAN {c.Iban} invalide.");
        }
    }

    /// <summary>Séquence du code : unique pour tous les tiers, ou selon le rôle principal (client › prospect › fournisseur).</summary>
    public async Task<string> SequenceTier(Tier t) =>
        await db.Parametres.Select(p => p.CodificationTiers).FirstAsync() == CodificationTiers.Unique ? "TIE"
            : t.EstClient ? "CLI" : t.EstProspect ? "PRO" : "FRS";

    /// <summary>Tiers existants ayant le même identifiant (matricule fiscal, CIN…) : un même tiers ne se crée qu'une fois, on lui ajoute des rôles.</summary>
    public async Task<List<Tier>> Doublons(Tier t)
    {
        var mf = t.TypeIdentifiant == TypeIdentifiant.MatriculeFiscal && Validateurs.IdentifiantFiscalValide(t.MatriculeFiscal, t.Pays)
            ? Validateurs.NormaliserIdentifiantFiscal(t.MatriculeFiscal, t.Pays) : null;
        var ident = t.TypeIdentifiant != TypeIdentifiant.MatriculeFiscal && !string.IsNullOrWhiteSpace(t.Identifiant) ? t.Identifiant.Trim() : null;
        if (mf == null && ident == null) return new();
        return await db.Tiers.AsNoTracking().Where(x => x.Id != t.Id
            && ((mf != null && x.MatriculeFiscal == mf) || (ident != null && x.TypeIdentifiant == t.TypeIdentifiant && x.Identifiant == ident))).ToListAsync();
    }

    static string Roles(Tier t) => string.Join(", ", new[] { t.EstClient ? "client" : null, t.EstFournisseur ? "fournisseur" : null, t.EstProspect ? "prospect" : null }.Where(x => x != null));

    /// <summary>Un rôle ne se retire pas s'il a un historique (sinon le tiers disparaîtrait des listes de ce rôle).</summary>
    async Task VerifierRoles(Tier ancien, Tier nouveau)
    {
        if (ancien.EstClient && !nouveau.EstClient && (await db.Documents.AnyAsync(d => d.TierId == ancien.Id && d.Type != TypeDocument.Devis)
            || await db.Reglements.AnyAsync(r => r.TierId == ancien.Id) || await db.BonsStock.AnyAsync(b => b.TierId == ancien.Id)))
            throw new ErreurMetier("Le rôle client ne peut pas être retiré : le tiers a des factures, règlements ou livraisons. Désactivez-le ou bloquez-le plutôt.");
        if (ancien.EstFournisseur && !nouveau.EstFournisseur && (await db.FacturesAchat.AnyAsync(f => f.FournisseurId == ancien.Id)
            || await db.BonsCommande.AnyAsync(f => f.FournisseurId == ancien.Id) || await db.Receptions.AnyAsync(f => f.FournisseurId == ancien.Id)))
            throw new ErreurMetier("Le rôle fournisseur ne peut pas être retiré : le tiers a des commandes, réceptions ou factures fournisseur.");
    }

    public async Task<Tier> Creer(Tier t)
    {
        t.Id = 0;
        await Valider(t);
        await using var tx = await db.Database.BeginTransactionAsync();
        t.Code = await sequences.Code(await SequenceTier(t), t.Code, c => db.Tiers.AnyAsync(x => x.Code == c));
        db.Tiers.Add(t);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return t;
    }

    public async Task<Tier> Modifier(int id, Tier saisie)
    {
        var t = await db.Tiers.Include(x => x.Contacts).Include(x => x.Comptes).FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new ErreurMetier("Tiers introuvable.");
        saisie.Id = id;
        saisie.CreeLe = t.CreeLe;
        saisie.Code = saisie.Code?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(saisie.Code) || await sequences.Mode(await SequenceTier(t)) == ModeCodification.Automatique) saisie.Code = t.Code;
        else if (saisie.Code != t.Code && await db.Tiers.AnyAsync(x => x.Code == saisie.Code && x.Id != id)) throw new ErreurMetier($"Le code {saisie.Code} existe déjà.");
        await Valider(saisie, t);
        await VerifierRoles(t, saisie);
        db.Entry(t).CurrentValues.SetValues(saisie);

        db.Contacts.RemoveRange(t.Contacts.Where(c => saisie.Contacts.All(s => s.Id != c.Id)));
        foreach (var s in saisie.Contacts)
        {
            s.TierId = id;
            var ex = t.Contacts.FirstOrDefault(c => c.Id == s.Id && s.Id != 0);
            if (ex != null) db.Entry(ex).CurrentValues.SetValues(s); else { s.Id = 0; t.Contacts.Add(s); }
        }
        db.ComptesBancaires.RemoveRange(t.Comptes.Where(c => saisie.Comptes.All(s => s.Id != c.Id)));
        foreach (var s in saisie.Comptes)
        {
            s.TierId = id;
            s.Banque = null;
            var ex = t.Comptes.FirstOrDefault(c => c.Id == s.Id && s.Id != 0);
            if (ex != null) db.Entry(ex).CurrentValues.SetValues(s); else { s.Id = 0; t.Comptes.Add(s); }
        }
        await db.SaveChangesAsync();
        return t;
    }

    public async Task<EncoursTier> Encours(int tierId, decimal plafond)
    {
        var docs = await db.Documents.Where(d => d.TierId == tierId && Comptables.Contains(d.Statut) && (d.Type == TypeDocument.Facture || d.Type == TypeDocument.Avoir))
            .Select(d => new { d.Type, Reste = d.TotalTtc - d.MontantRegle, d.DateEcheance }).ToListAsync();
        var f = docs.Where(d => d.Type == TypeDocument.Facture).Sum(d => d.Reste);
        var a = docs.Where(d => d.Type == TypeDocument.Avoir).Sum(d => d.Reste);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var echues = docs.Count(d => d.Type == TypeDocument.Facture && d.Reste > 0 && d.DateEcheance < today);
        var enc = f - a;
        return new EncoursTier(f, a, enc, plafond, plafond > 0 && enc > plafond, echues);
    }
}
