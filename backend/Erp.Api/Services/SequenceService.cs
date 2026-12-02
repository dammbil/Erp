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

    /// <summary>Réserve le numéro suivant d'une pièce. Doit être appelé dans une transaction (verrou de ligne FOR UPDATE).</summary>
    public async Task<string> Suivant(string code, DateOnly date)
    {
        var seq = await Verrouiller(code);
        var numero = seq.Reserver(date);
        await db.SaveChangesAsync();
        return numero;
    }

    /// <summary>Rend le dernier numéro d'une séquence s'il s'agit de celui-ci (dans une transaction). Faux si un numéro a été attribué depuis.</summary>
    public async Task<bool> Liberer(string code, string? numero, DateOnly date)
    {
        var seq = await Verrouiller(code);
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
