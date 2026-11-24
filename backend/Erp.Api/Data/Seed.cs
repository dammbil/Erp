using Erp.Core.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Erp.Api.Data;

/// <summary>Données initiales (modifiables ensuite dans Paramétrage). Chaque table n'est remplie que si elle est vide.</summary>
public static class Seed
{
    public static async Task Executer(ErpDbContext db, IConfiguration config)
    {
        async Task Si<T>(DbSet<T> set, params T[] items) where T : class
        {
            if (!await set.AnyAsync()) { set.AddRange(items); await db.SaveChangesAsync(); }
        }

        await Si(db.Societes, new Societe { Id = 1 });
        await Si(db.Parametres, new Parametres { Id = 1 });

        await Si(db.Sequences,
            new Sequence { Code = "CLI", Libelle = "Clients / prospects", Prefixe = "C", Format = "{P}{N:5}", RazAnnuelle = false },
            new Sequence { Code = "FRS", Libelle = "Fournisseurs", Prefixe = "F", Format = "{P}{N:5}", RazAnnuelle = false },
            new Sequence { Code = "DEV", Libelle = "Devis", Prefixe = "DV" },
            new Sequence { Code = "FAC", Libelle = "Factures", Prefixe = "FA" },
            new Sequence { Code = "AVO", Libelle = "Avoirs", Prefixe = "AV" },
            new Sequence { Code = "REG", Libelle = "Règlements", Prefixe = "RG" },
            new Sequence { Code = "TRA", Libelle = "Traites", Prefixe = "TR" });

        await Si(db.TauxTva,
            new TauxTva { Code = "T19", Libelle = "TVA 19 %", Taux = 19, ParDefaut = true },
            new TauxTva { Code = "T13", Libelle = "TVA 13 %", Taux = 13 },
            new TauxTva { Code = "T7", Libelle = "TVA 7 %", Taux = 7 },
            new TauxTva { Code = "EXO", Libelle = "Exonéré / suspendu (0 %)", Taux = 0 });

        await Si(db.ModesPaiement,
            new ModePaiement { Code = "ESP", Libelle = "Espèces" },
            new ModePaiement { Code = "CHQ", Libelle = "Chèque", NecessiteReference = true },
            new ModePaiement { Code = "VIR", Libelle = "Virement bancaire", NecessiteReference = true },
            new ModePaiement { Code = "TRA", Libelle = "Traite (lettre de change)", GenereTraite = true, NbEcheances = 1, IntervalleJours = 30 },
            new ModePaiement { Code = "CB", Libelle = "Carte bancaire" });

        // Exemples à vérifier selon la loi de finances en vigueur : tous les taux et seuils sont modifiables.
        await Si(db.TauxRetenue,
            new TauxRetenue { Code = "RS15", Libelle = "Retenue 1,5 % — achats / marchés ≥ 1 000 DT", Taux = 1.5m, Seuil = 1000, Base = BaseRetenue.TTC },
            new TauxRetenue { Code = "RS3", Libelle = "Retenue 3 % — honoraires (régime réel)", Taux = 3, Base = BaseRetenue.TTC },
            new TauxRetenue { Code = "RS10", Libelle = "Retenue 10 % — honoraires", Taux = 10, Base = BaseRetenue.TTC },
            new TauxRetenue { Code = "RTVA25", Libelle = "Retenue 25 % de la TVA — organismes publics", Taux = 25, Seuil = 1000, Base = BaseRetenue.TVA });

        await Si(db.FormesJuridiques,
            new FormeJuridique { Code = "PP", Libelle = "Personne physique", TypePersonne = TypePersonne.Physique },
            new FormeJuridique { Code = "SARL", Libelle = "SARL" },
            new FormeJuridique { Code = "SUARL", Libelle = "SUARL" },
            new FormeJuridique { Code = "SA", Libelle = "SA" },
            new FormeJuridique { Code = "SNC", Libelle = "SNC" },
            new FormeJuridique { Code = "ASSOC", Libelle = "Association" },
            new FormeJuridique { Code = "ADM", Libelle = "Administration / établissement public" },
            new FormeJuridique { Code = "ETR", Libelle = "Société étrangère" });

        await Si(db.RegimesFiscaux,
            new RegimeFiscal { Code = "ASS", Libelle = "Assujetti TVA" },
            new RegimeFiscal { Code = "NASS", Libelle = "Non assujetti" },
            new RegimeFiscal { Code = "SUS", Libelle = "Suspension de TVA", ExonereTva = true, MentionFacture = "Vente en suspension de TVA — attestation n° …" },
            new RegimeFiscal { Code = "EXO", Libelle = "Exonéré de TVA", ExonereTva = true, MentionFacture = "Exonéré de TVA" },
            new RegimeFiscal { Code = "EXP", Libelle = "Export", ExonereTva = true, ExonereTimbre = true, MentionFacture = "Exportation — exonération de TVA" });

        // Codes banque = 2 premiers chiffres du RIB (à compléter / vérifier).
        await Si(db.Banques,
            new Banque { Code = "01", Nom = "Arab Tunisian Bank", Sigle = "ATB" },
            new Banque { Code = "03", Nom = "Banque Nationale Agricole", Sigle = "BNA" },
            new Banque { Code = "04", Nom = "Attijari Bank", Sigle = "Attijari" },
            new Banque { Code = "05", Nom = "Banque de Tunisie", Sigle = "BT" },
            new Banque { Code = "07", Nom = "Amen Bank", Sigle = "Amen" },
            new Banque { Code = "08", Nom = "Banque Internationale Arabe de Tunisie", Sigle = "BIAT" },
            new Banque { Code = "10", Nom = "Société Tunisienne de Banque", Sigle = "STB" },
            new Banque { Code = "11", Nom = "Union Bancaire pour le Commerce et l'Industrie", Sigle = "UBCI" },
            new Banque { Code = "12", Nom = "Union Internationale de Banques", Sigle = "UIB" },
            new Banque { Code = "14", Nom = "BH Bank", Sigle = "BH" },
            new Banque { Code = "17", Nom = "La Poste Tunisienne", Sigle = "CCP" },
            new Banque { Code = "25", Nom = "Banque Zitouna", Sigle = "Zitouna" });

        await Si(db.ConditionsPaiement,
            new ConditionPaiement { Code = "CPT", Libelle = "Comptant", Jours = 0 },
            new ConditionPaiement { Code = "30J", Libelle = "30 jours", Jours = 30 },
            new ConditionPaiement { Code = "30FM", Libelle = "30 jours fin de mois", Jours = 30, FinDeMois = true },
            new ConditionPaiement { Code = "60J", Libelle = "60 jours", Jours = 60 },
            new ConditionPaiement { Code = "90J", Libelle = "90 jours", Jours = 90 });

        await Si(db.Unites,
            new Unite { Code = "U", Libelle = "Unité" },
            new Unite { Code = "H", Libelle = "Heure", CodeTeif = "HUR" },
            new Unite { Code = "J", Libelle = "Jour", CodeTeif = "DAY" },
            new Unite { Code = "FF", Libelle = "Forfait" },
            new Unite { Code = "KG", Libelle = "Kilogramme", CodeTeif = "KGM" },
            new Unite { Code = "M", Libelle = "Mètre", CodeTeif = "MTR" });

        await Si(db.Familles, new Famille { Code = "GEN", Libelle = "Général" });

        if (!await db.Utilisateurs.AnyAsync())
        {
            var admin = new Utilisateur { Login = config["ERP_ADMIN_LOGIN"] ?? "admin", NomComplet = "Administrateur", Role = RoleUtilisateur.Admin };
            admin.PasswordHash = new PasswordHasher<Utilisateur>().HashPassword(admin, config["ERP_ADMIN_PASSWORD"] ?? "ChangeMe!2026");
            db.Utilisateurs.Add(admin);
            await db.SaveChangesAsync();
        }
    }
}
