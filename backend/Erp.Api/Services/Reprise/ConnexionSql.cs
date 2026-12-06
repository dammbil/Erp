namespace Erp.Api.Services.Reprise;

/// <summary>Message d'erreur compréhensible pour une connexion SQL Server refusée (reprises Sage et ASM).</summary>
public static class ConnexionSql
{
    public static string Expliquer(Exception ex)
    {
        var m = ex.ToString();
        bool A(params string[] s) => s.Any(x => m.Contains(x, StringComparison.OrdinalIgnoreCase));
        if (A("error: 35", "error: 31", "SSL", "TLS", "handshake", "AuthenticationException", "pre-login"))
        {
            var conf = Environment.GetEnvironmentVariable("OPENSSL_CONF");
            if (!string.IsNullOrEmpty(conf))
                return $"La négociation du chiffrement (TLS) échoue alors que le réglage TLS ancien est actif (OPENSSL_CONF={conf}"
                     + (File.Exists(conf) ? "" : " : FICHIER INTROUVABLE dans le conteneur, reconstruisez l'image avec docker compose up -d --build")
                     + "). Vérifiez sur le serveur SQL que TLS 1.0 n'est pas désactivé dans Windows (IIS Crypto ou registre SCHANNEL\\Protocols\\TLS 1.0\\Server) "
                     + "et décochez « Chiffrement obligatoire ». Détail : " + ex.Message;
            return "SQL Server joint, mais la négociation du chiffrement (TLS) a échoué ; le réglage TLS ancien n'est PAS actif dans l'ERP (OPENSSL_CONF absent). Cause la plus fréquente : un SQL Server 2008 à 2014 sans mise à jour "
                 + "(ex. version 12.0.2000.8 = 2014 RTM) ne parle que TLS 1.0, refusé par l'ERP. Solutions : installer sur le serveur SQL le Service Pack "
                 + "et la dernière mise à jour (SQL Server 2014 SP3 apporte TLS 1.2), ou, le temps de la reprise, démarrer l'ERP avec "
                 + "OPENSSL_CONF=/app/openssl-sql-ancien.cnf (ligne à décommenter dans docker-compose.yml, puis docker compose up -d --build). Décochez aussi « Chiffrement obligatoire ». Détail : " + ex.Message;
        }
        if (A("Login failed", "Échec de l'ouverture de session", "error: 18456"))
            return "SQL Server refuse l'identifiant ou le mot de passe (vérifiez aussi que l'authentification SQL Server est activée : mode mixte). Détail : " + ex.Message;
        if (A("Cannot open database", "Impossible d'ouvrir la base"))
            return "Base introuvable ou non autorisée pour cet utilisateur : vérifiez son nom et le mappage de l'utilisateur (db_datareader). Détail : " + ex.Message;
        if (A("error: 40", "error: 26", "error: 0 -", "timeout", "délai", "No such host", "network path"))
            return "Serveur SQL injoignable depuis l'ERP : vérifiez l'adresse, que l'ERP est sur le même réseau (ou VPN), que TCP/IP est activé "
                 + "(SQL Server Configuration Manager), le port 1433 ouvert dans le pare-feu Windows, et pour une instance nommée le service SQL Browser (UDP 1434). Détail : " + ex.Message;
        return $"SQL Server injoignable ou accès refusé : {ex.Message}";
    }
}
