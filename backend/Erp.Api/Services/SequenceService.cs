using Erp.Api.Data;
using Erp.Core.Domain;
using Erp.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public class SequenceService(ErpDbContext db)
{
    async Task<Sequence> Verrouiller(string code, Sequence? modele = null)
    {
        var seq = (await db.Sequences
            .FromSqlInterpolated($"SELECT * FROM \"Sequences\" WHERE \"Code\" = {code} FOR UPDATE")
            .ToListAsync()).FirstOrDefault();
        if (seq == null)
        {
            seq = modele == null
                ? new Sequence { Code = code, Libelle = code, Prefixe = code }
                : new Sequence { Code = code, Libelle = $"{modele.Libelle} — {code[(code.IndexOf('#') + 1)..]}", Groupe = GroupeSequence.Interne, RazAnnuelle = modele.RazAnnuelle };
            db.Sequences.Add(seq);
        }
        return seq;
    }

    /// <summary>Pièces numérotées par une séquence : sert à sauter les numéros déjà pris.</summary>
    Func<string, Task<bool>>? Existe(string code) => code switch
    {
        "DEV" or "FAC" or "AVO" or "CMD" => n => db.Documents.AnyAsync(x => x.Numero == n),
        "BT" or "BL" or "BRC" or "BLO" or "BRL" or "BCS" => n => db.BonsStock.AnyAsync(x => x.Numero == n),
        "BC" or "DPX" => n => db.BonsCommande.AnyAsync(x => x.Numero == n),
        "REC" => n => db.Receptions.AnyAsync(x => x.Numero == n),
        "FFR" or "AFR" => n => db.FacturesAchat.AnyAsync(x => x.Numero == n),
        "PFR" => n => db.PaiementsFournisseur.AnyAsync(x => x.Numero == n),
        "REG" => n => db.Reglements.AnyAsync(x => x.Numero == n),
        "TRA" => n => db.Traites.AnyAsync(x => x.Numero == n),
        "BRQ" or "BRT" => n => db.Bordereaux.AnyAsync(x => x.Numero == n),
        "TCK" => n => db.TicketsPos.AnyAsync(x => x.Numero == n),
        "SPS" => n => db.SessionsPos.AnyAsync(x => x.Numero == n),
        "INV" => n => db.Inventaires.AnyAsync(x => x.Numero == n),
        "DTR" => n => db.DemandesTransfert.AnyAsync(x => x.Numero == n),
        "CTL" => n => db.ContratsLocation.AnyAsync(x => x.Numero == n),
        "CTC" => n => db.ContratsCommerciaux.AnyAsync(x => x.Numero == n),
        "OFA" => n => db.OrdresFabrication.AnyAsync(x => x.Numero == n),
        "CHN" => n => db.Chantiers.AnyAsync(x => x.Numero == n),
        "CSC" => n => db.ConsommationsChantier.AnyAsync(x => x.Numero == n),
        "RST" => n => db.CommandesRestauration.AnyAsync(x => x.Numero == n),
        "ANA" => n => db.PiecesAnalytiques.AnyAsync(x => x.Numero == n),
        "MVB" => n => db.MouvementsBanque.AnyAsync(x => x.Numero == n),
        "MVC" => n => db.MouvementsCaisse.AnyAsync(x => x.Numero == n),
        "CTR" => n => db.ContratsTravail.AnyAsync(x => x.Numero == n),
        "ABS" => n => db.DemandesAbsence.AnyAsync(x => x.Numero == n),
        "DIN" => n => db.DemandesIntervention.AnyAsync(x => x.Numero == n),
        "DOT" => n => db.LotsDotations.AnyAsync(x => x.Numero == n),
        "INI" => n => db.InventairesImmobilisations.AnyAsync(x => x.Numero == n),
        "SIN" => n => db.SinistresVehicule.AnyAsync(x => x.Numero == n),
        "RSV" => n => db.ReservationsVehicule.AnyAsync(x => x.Numero == n),
        "OPA" => n => db.OrdresPaiement.AnyAsync(x => x.Numero == n),
        "OTM" => n => db.OrdresTravail.AnyAsync(x => x.Numero == n),
        _ => null,
    };

    /// <summary>
    /// Réserve le numéro suivant d'une pièce. Doit être appelé dans une transaction (verrou de ligne FOR UPDATE).
    /// <para>Pièce antidatée sur une année close d'une séquence à remise à zéro annuelle : compteur propre à cette année
    /// (« FAC#2025 »), pour ne pas remettre à 1 le compteur de l'année en cours.</para>
    /// <para>Un numéro déjà pris (reprise de données, compteur modifié à la main) est sauté : recherche par bonds puis dichotomie.</para>
    /// </summary>
    public async Task<string> Suivant(string code, DateOnly date)
    {
        var seq = await Verrouiller(code);
        var compteur = seq;
        if (seq.RazAnnuelle && seq.AnneeCourante != 0 && date.Year < seq.AnneeCourante)
        {
            compteur = await Verrouiller($"{code}#{date.Year}", seq);
            if (compteur.AnneeCourante == 0) { compteur.AnneeCourante = date.Year; compteur.ProchainNumero = 1; }
        }
        var n = compteur.ReserverNumero(date);
        var existe = Existe(code);
        string F(int x) => seq.Formater(x, date);
        if (existe != null && await existe(F(n)))
        {
            int bas = n, pas = 1, haut;
            while (true)
            {
                haut = bas + pas;
                if (!await existe(F(haut))) break;
                bas = haut;
                if ((pas *= 2) > 1 << 24) throw new ErreurMetier($"Numérotation {code} : impossible de trouver un numéro libre, vérifiez la séquence.");
            }
            while (haut - bas > 1)
            {
                var m = bas + (haut - bas) / 2;
                if (await existe(F(m))) bas = m; else haut = m;
            }
            n = haut;
            compteur.ProchainNumero = n + 1;
        }
        await db.SaveChangesAsync();
        return F(n);
    }

    /// <summary>Rend le dernier numéro d'une séquence s'il s'agit de celui-ci (dans une transaction). Faux si un numéro a été attribué depuis.</summary>
    public async Task<bool> Liberer(string code, string? numero, DateOnly date)
    {
        var seq = await Verrouiller(code);
        if (seq.RazAnnuelle && seq.AnneeCourante != 0 && date.Year < seq.AnneeCourante)
        {
            // pièce d'une année close : compteur propre à cette année, s'il existe (format de la séquence principale)
            var annee = await db.Sequences.FirstOrDefaultAsync(x => x.Code == $"{code}#{date.Year}");
            if (annee == null || annee.ProchainNumero <= 1 || seq.Formater(annee.ProchainNumero - 1, date) != numero) return false;
            annee.ProchainNumero--;
            await db.SaveChangesAsync();
            return true;
        }
        if (!seq.Liberer(numero, date)) return false;
        await db.SaveChangesAsync();
        return true;
    }

    /// <summary>
    /// Attribue le code d'une fiche (article, tiers, dépôt…) selon le paramétrage de la séquence :
    /// automatique (la saisie est ignorée), automatique modifiable (la saisie l'emporte si renseignée) ou manuelle (saisie obligatoire).
    /// Les numéros déjà pris (codes saisis à la main, reprises) sont sautés.
    /// </summary>
    public async Task<string> Code(string sequence, string? saisi, Func<string, Task<bool>> existe, IReadOnlyDictionary<string, string>? jetons = null)
    {
        var p = await db.Sequences.AsNoTracking().FirstOrDefaultAsync(s => s.Code == sequence);
        saisi = saisi?.Trim();
        if (p != null && p.Majuscules) saisi = saisi?.ToUpperInvariant();
        var manuel = p == null || p.Mode == ModeCodification.Manuelle;
        if (!string.IsNullOrEmpty(saisi) && (manuel || p!.Mode == ModeCodification.AutomatiqueModifiable))
        {
            if (await existe(saisi)) throw new ErreurMetier($"Le code {saisi} existe déjà.");
            return saisi;
        }
        if (manuel) throw new ErreurMetier("Le code est obligatoire (codification manuelle).");

        var demarre = db.Database.CurrentTransaction == null;
        await using var tx = demarre ? await db.Database.BeginTransactionAsync() : null;
        var date = DateOnly.FromDateTime(DateTime.Today);
        var compteur = await Verrouiller(sequence);
        var jeton = compteur.CompteurParGroupe ? compteur.JetonGroupe() ?? jetons?.Keys.FirstOrDefault(k => Sequence.JetonsContexte.Contains(k)) : null;
        var valeur = jeton != null ? jetons?.GetValueOrDefault(jeton) : null;
        if (!string.IsNullOrEmpty(valeur)) compteur = await Verrouiller($"{sequence}#{valeur}", compteur);
        string code;
        var essais = 0;
        do
        {
            // Le format et le préfixe sont ceux de la séquence principale ; seul le compteur peut être propre au groupe.
            code = p!.Formater(compteur.ReserverNumero(date), date, jetons);
            if (p!.Majuscules) code = code.ToUpperInvariant();
            if (++essais > 10000) throw new ErreurMetier("Impossible de générer un code libre : vérifiez le format de la séquence.");
        } while (await existe(code));
        await db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();
        return code;
    }

    /// <summary>Valeurs des jetons de contexte : {FAM} code famille, {FAMR} famille racine, {DEP} code dépôt.</summary>
    public async Task<Dictionary<string, string>> Jetons(int? familleId = null, int? depotId = null)
    {
        var j = new Dictionary<string, string>();
        if (familleId != null)
        {
            var familles = await db.Familles.AsNoTracking().Select(f => new { f.Id, f.Code, f.ParentId }).ToDictionaryAsync(f => f.Id);
            if (familles.TryGetValue(familleId.Value, out var f))
            {
                j["FAM"] = f.Code;
                var r = f;
                for (var i = 0; i < 20 && r.ParentId != null && familles.TryGetValue(r.ParentId.Value, out var parent); i++) r = parent;
                j["FAMR"] = r.Code;
            }
        }
        if (depotId != null && await db.Depots.AsNoTracking().Where(d => d.Id == depotId).Select(d => d.Code).FirstOrDefaultAsync() is { } dep)
            j["DEP"] = dep;
        return j;
    }

    /// <summary>Séquence de codification des tables de paramétrage gérées par le CRUD générique.</summary>
    public static readonly Dictionary<Type, string> SequencesReferentiels = new()
    {
        [typeof(Famille)] = "FAM", [typeof(MotifAjustement)] = "MOT", [typeof(Unite)] = "UNI", [typeof(ModePaiement)] = "MPA",
        [typeof(ConditionPaiement)] = "CPA", [typeof(TauxTva)] = "TVA", [typeof(TauxRetenue)] = "RAS", [typeof(FormeJuridique)] = "FJU",
        [typeof(RegimeFiscal)] = "RFI", [typeof(Caisse)] = "CAI",
    };

    public async Task<ModeCodification> Mode(string sequence) =>
        await db.Sequences.AsNoTracking().Where(s => s.Code == sequence).Select(s => (ModeCodification?)s.Mode).FirstOrDefaultAsync() ?? ModeCodification.Manuelle;

    /// <summary>Code proposé (non réservé) et mode de saisie, pour l'affichage des formulaires.</summary>
    public async Task<object> Apercu(string sequence, IReadOnlyDictionary<string, string>? jetons)
    {
        var p = await db.Sequences.AsNoTracking().FirstOrDefaultAsync(s => s.Code == sequence);
        if (p == null) return new { mode = ModeCodification.Manuelle, apercu = (string?)null };
        var date = DateOnly.FromDateTime(DateTime.Today);
        var jeton = p.CompteurParGroupe ? p.JetonGroupe() ?? jetons?.Keys.FirstOrDefault(k => Sequence.JetonsContexte.Contains(k)) : null;
        var valeur = jeton != null ? jetons?.GetValueOrDefault(jeton) : null;
        var compteur = string.IsNullOrEmpty(valeur) ? p : await db.Sequences.AsNoTracking().FirstOrDefaultAsync(s => s.Code == $"{sequence}#{valeur}");
        var n = compteur == null ? 1 : compteur.RazAnnuelle && compteur.AnneeCourante != date.Year ? 1 : compteur.ProchainNumero;
        var apercu = p.Formater(n, date, jetons);
        return new { mode = p.Mode, apercu = p.Majuscules ? apercu.ToUpperInvariant() : apercu };
    }
}
