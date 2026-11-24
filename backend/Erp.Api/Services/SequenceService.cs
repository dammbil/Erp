using Erp.Api.Data;
using Erp.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Services;

public class SequenceService(ErpDbContext db)
{
    /// <summary>Réserve le numéro suivant. Doit être appelé dans une transaction (verrou de ligne FOR UPDATE).</summary>
    public async Task<string> Suivant(string code, DateOnly date)
    {
        var seq = (await db.Sequences
            .FromSqlInterpolated($"SELECT * FROM \"Sequences\" WHERE \"Code\" = {code} FOR UPDATE")
            .ToListAsync()).FirstOrDefault();
        if (seq == null)
        {
            seq = new Sequence { Code = code, Libelle = code, Prefixe = code };
            db.Sequences.Add(seq);
        }
        var numero = seq.Reserver(date);
        await db.SaveChangesAsync();
        return numero;
    }
}
