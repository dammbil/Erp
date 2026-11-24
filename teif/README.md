# Fichiers fiscaux (monté sur /app/teif)

| Fichier | Rôle |
|---|---|
| `TEJ.xsd` | Schéma officiel du fichier des certificats de retenue (jibaya.tn) : contrôle des dépôts TEJ |

Les schémas TEIF 1.8.8 de la facture électronique sont fournis avec l'application (`backend/Erp.Core/Teif/xsd`).
Le certificat de signature (.p12 / .pfx) se charge dans Paramétrage › Facture électronique › Certificat : il y est vérifié
puis enregistré chiffré, avec son mot de passe. Sauvegardez le volume `dpkeys` (clés de chiffrement).
