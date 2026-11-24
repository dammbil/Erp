using Microsoft.AspNetCore.DataProtection;

namespace Erp.Api.Services;

/// <summary>Chiffrement des secrets enregistrés en base (mot de passe TTN, certificat .p12 et son mot de passe).</summary>
public class Secrets(IDataProtectionProvider provider)
{
    readonly IDataProtector p = provider.CreateProtector("Erp.Efacture.Secrets.v1");
    public string? Chiffrer(string? clair) => string.IsNullOrEmpty(clair) ? clair : p.Protect(clair);
    public string? Dechiffrer(string? chiffre)
    {
        if (string.IsNullOrEmpty(chiffre)) return chiffre;
        try { return p.Unprotect(chiffre); }
        catch { throw new ErreurMetier("Secret illisible (clé de chiffrement changée) : ressaisissez-le dans le paramétrage."); }
    }
}
