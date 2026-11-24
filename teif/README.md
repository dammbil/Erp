# Facture électronique TEIF

Déposez dans ce dossier (monté dans le conteneur sur `/app/teif`) :

- `TEIF.xsd` : le schéma officiel fourni par Tunisie TradeNet (TTN) pour la version TEIF utilisée.
  Tant qu'il est absent, les XML sont générés mais non validés.
- l'outil de signature XAdES livré avec votre certificat électronique (ANCE / TTN), puis renseignez
  `EINVOICE_SIGN_COMMAND` dans `.env` (ex. `java -jar /app/teif/signer.jar {input} {output}`).
  Sans outil, signez le XML téléchargé avec votre logiciel habituel et importez-le depuis la facture.
