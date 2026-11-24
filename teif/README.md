# Fichiers fiscaux (monté sur /app/teif)

| Fichier | Rôle |
|---|---|
| `TEIF.xsd` | Schéma officiel TEIF (TTN) : contrôle des factures électroniques générées |
| `TEJ.xsd` | Schéma officiel du fichier des certificats de retenue (jibaya.tn, archive « plateforme-TEJ-shemas-xsd ») |
| `cachet.p12` | Cachet / certificat électronique qualifié (TunTrust) pour la signature XAdES — mot de passe dans `.env` (`EINVOICE_P12_PASSWORD`) ou dans le paramétrage |

Sans XSD, les fichiers sont générés mais non contrôlés. Avec la signature DigiGo ou un autre outil,
choisissez « Import du XML signé » ou « Outil externe » (`EINVOICE_SIGN_COMMAND`, placeholders `{input}` `{output}`).

Ne versionnez jamais `cachet.p12` (il est exclu par `.gitignore`).
