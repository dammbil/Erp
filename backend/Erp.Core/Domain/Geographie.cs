namespace Erp.Core.Domain;

/// <summary>Pays proposé à la saisie des adresses (Paramétrage › Pays, gouvernorats et villes).</summary>
public class PaysReference : Entity
{
    /// <summary>Code ISO 3166-1 alpha-2 (TN, JO, FR…), enregistré sur les fiches.</summary>
    public string Code { get; set; } = "";
    public string Nom { get; set; } = "";
    public bool Actif { get; set; } = true;
    public List<GouvernoratReference> Gouvernorats { get; set; } = new();
}

/// <summary>Gouvernorat (région, province) d'un pays ; sans gouvernorat, l'adresse de ce pays reste en saisie libre.</summary>
public class GouvernoratReference : Entity
{
    public int PaysId { get; set; }
    public string Nom { get; set; } = "";
    public bool Actif { get; set; } = true;
    public List<VilleReference> Villes { get; set; } = new();
}

/// <summary>Ville ou délégation d'un gouvernorat, avec son code postal habituel (proposé à la saisie).</summary>
public class VilleReference : Entity
{
    public int GouvernoratId { get; set; }
    public string Nom { get; set; } = "";
    public string? CodePostal { get; set; }
    public bool Actif { get; set; } = true;
}
