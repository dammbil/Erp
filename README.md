<div align="center">

# ERP — EHR TECH

**Progiciel de gestion intégré pour les PME de Tunisie et de Jordanie**

[![CI](https://github.com/dammbil/erp/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/dammbil/erp/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![React 19](https://img.shields.io/badge/React-19-61DAFB?logo=react&logoColor=black)
![TypeScript](https://img.shields.io/badge/TypeScript-5-3178C6?logo=typescript&logoColor=white)
![PostgreSQL 16](https://img.shields.io/badge/PostgreSQL-16-4169E1?logo=postgresql&logoColor=white)
![Docker](https://img.shields.io/badge/Docker-Compose-2496ED?logo=docker&logoColor=white)
![Langues](https://img.shields.io/badge/langues-FR%20%C2%B7%20EN%20%C2%B7%20AR-2E7D7D)
![Licence](https://img.shields.io/badge/licence-propri%C3%A9taire-lightgrey)

[Démarrage rapide](#démarrage-rapide) · [Installation](#2-manuel-dinstallation) · [Mise à jour](#3-manuel-de-mise-à-jour) · [Modules](#5-description-des-modules) · [Sécurité](#7-sécurité) · [Développement](#9-développement-et-architecture)

</div>

---

ERP web couvrant l'ensemble de la gestion d'une entreprise : **ventes, achats, stock, trésorerie, comptabilité générale et analytique,
ressources humaines et paie, production, maintenance (GMAO), parc automobile, immobilisations, location, contrats, restauration,
BTP** et **assistant IA**. Chaque domaine est un **module activable** : désactivé, il disparaît des menus, des droits et des traitements.

## Points forts

| | |
|---|---|
| **Conformité locale** | Tunisie : NC 01, TVA, timbre fiscal, retenue à la source, **El Fatoora (TTN)**, TEJ, CNSS / IRPP. Jordanie : plan IFRS, taxe générale sur les ventes, **JoFotara**, sécurité sociale et impôt sur le revenu |
| **Sécurité** | Droits par module et par action contrôlés côté serveur, périmètre par dépôt, protection contre les essais de mots de passe, sessions fermées au changement de mot de passe, secrets chiffrés |
| **Stock fiable** | Un moteur unique de mouvements : le stock ne bouge qu'à la validation d'une pièce ; lots, n° de série, FEFO / FIFO, CMUP, inventaires |
| **Pièces maîtrisées** | Numérotation continue, pièce validée figée, modification et suppression encadrées tant qu'aucune pièce aval n'en dépend |
| **Recherche efficace** | Barre de filtres sur les listes et **tous les journaux** (dates, tiers, n° de pièce, montants, statut…), filtres conservés dans l'adresse |
| **Saisie contrôlée** | Formats vérifiés (matricule fiscal, CIN, RIB / IBAN, téléphone, e-mail, code postal), adresses choisies dans un référentiel paramétrable, doublons signalés |
| **Multilingue** | Interface, impressions et messages en français, anglais et arabe (de droite à gauche) |
| **Déploiement simple** | Docker Compose sous Linux ou service Windows autonome ; schéma de base mis à niveau automatiquement, sans perte de données |

## Démarrage rapide

```bash
git clone https://github.com/dammbil/erp.git && cd erp     # édition Tunisie (ajoutez -b jordanie pour la Jordanie)
cp .env.example .env                                       # changez POSTGRES_PASSWORD et ERP_ADMIN_PASSWORD
docker compose up -d --build                               # puis ouvrez http://<serveur>:8090
```

Connectez-vous avec le compte défini dans `.env` ; si le mot de passe par défaut est resté en place, l'application impose de le changer avant toute autre action.
La procédure complète, la variante Windows et la mise en production derrière HTTPS sont décrites au [§ 2](#2-manuel-dinstallation).

## Fiche technique

| | |
|---|---|
| **Backend** | ASP.NET Core 10 (API REST), Entity Framework Core, PostgreSQL 16 |
| **Frontend** | React 19 + TypeScript (Vite), application monopage responsive |
| **Déploiement** | Docker Compose (Linux) ou service Windows autonome avec sauvegarde planifiée |
| **Langues** | français, anglais, arabe |
| **Éditions** | Tunisie (branche `main`) · Jordanie (branche `jordanie`) |
| **Intégrations** | TTN El Fatoora, JoFotara, pointeuses ZKTeco / Hikvision, SMTP, passerelles SMS, Modbus / MQTT / syslog, fournisseurs d'IA |
| **Reprise de données** | Excel, Dolibarr, Odoo, Sage 100, ASM |

---

## Sommaire

1. [Éditions et branches](#1-éditions-et-branches)
2. [Manuel d'installation](#2-manuel-dinstallation)
3. [Manuel de mise à jour](#3-manuel-de-mise-à-jour)
4. [Premiers pas après l'installation](#4-premiers-pas-après-linstallation)
5. [Description des modules](#5-description-des-modules)
6. [Utilisateurs, droits et profils types](#6-utilisateurs-droits-et-profils-types)
7. [Sécurité](#7-sécurité)
8. [Reprise de données](#8-reprise-de-données)
9. [Développement et architecture](#9-développement-et-architecture)
10. [Qualité et tests](#10-qualité-et-tests)
11. [Documentation complémentaire](#11-documentation-complémentaire)
12. [Auteur et licence](#12-auteur-et-licence)

---

## 1. Éditions et branches

| Branche | Usage |
|---|---|
| `main` | **Édition Tunisie** : NC 01, TVA, timbre fiscal, retenue à la source, El Fatoora (TTN), TEJ, CNSS / IRPP |
| `jordanie` | **Édition Jordanie** : tout `main` plus la paie jordanienne, JoFotara, la taxe générale sur les ventes et les référentiels jordaniens. La législation tunisienne y reste disponible (pays « TN » sur la société) |
| `release` | Version publiée de l'édition Tunisie |

Choisissez l'édition à l'installation (`git clone -b jordanie …` pour la Jordanie) et restez sur la même branche pour les mises à jour.

### Spécificités de l'édition Jordanie

- **Paie** (`PaieJordanie`) :
  - sécurité sociale (SSC) : 7,5 % salarié, 14,25 % employeur, plafond mensuel 3 733 JOD (2026) ;
  - impôt sur le revenu (loi 38/2018) : barème de 5 à 30 % ;
  - exonérations annuelles : 9 000 JOD personnelle, 9 000 JOD pour les personnes à charge, 3 000 JOD au plus sur justificatifs ;
  - contribution nationale : 1 % au-delà de 200 000 JOD de revenu imposable ;
  - salaire minimum 290 JOD, salaire journalier = mensuel / 30, heures supplémentaires +25 %, repos et fériés +50 % ;
  - indemnité de vie chère et indemnité de fin de service.
- **Facture électronique JoFotara** (`/jofotara`) : XML UBL 2.1 profil `reporting:1.0`, factures (388) et avoirs (381),
  régimes 011/021, 012/022, 013/023, compteur ICV et UUID conservés, envoi avec `Client-Id` / `Secret-Key`, QR code imprimé ;
  une réponse non concluante laisse la pièce « à vérifier » (renvoi à l'identique ou constat sur le portail).
- **Taxe et référentiels** : taxe générale sur les ventes 16 %, taux réduits, taux zéro (O) et exonéré (Z) ; retenues 5, 7 et 10 % ;
  formes juridiques de la loi 22/1997 ; banques jordaniennes (IBAN, BIC) ; 12 gouvernorats ; semaine du dimanche au jeudi ;
  devise JOD (fils) ; pas de timbre fiscal ; plan comptable IFRS bilingue.
- **Identifiants** : TIN (6 à 15 chiffres), n° de taxe sur les ventes, n° national de l'établissement, licence, chambre de commerce,
  numéro national (NIN), IBAN JO à 30 caractères.

---

## 2. Manuel d'installation

### 2.1 Prérequis

| Mode | Prérequis |
|---|---|
| **Docker (recommandé)** | Serveur Linux 64 bits (Ubuntu 22.04+ / Debian 12+), 2 vCPU, 4 Go de RAM, 20 Go de disque · Docker Engine 24+ avec le plugin Compose · Git |
| **Windows** | Windows 10/11 64 bits ou Windows Server 2016+ · droits administrateur (PostgreSQL 16 est installé s'il manque) |
| **Postes clients** | Navigateur récent (Chrome, Edge, Firefox, Safari), ordinateur, tablette ou mobile |

Ports utilisés : **8090/TCP** (application) et, si la supervision GMAO reçoit du syslog, **5514/UDP**.

### 2.2 Installation avec Docker

**Étape 1 — Récupérer le code**

```bash
git clone https://github.com/dammbil/erp.git            # édition Tunisie (main)
# ou : git clone -b jordanie https://github.com/dammbil/erp.git   # édition Jordanie
cd erp
```

**Étape 2 — Configurer l'environnement**

```bash
cp .env.example .env
nano .env        # changer au minimum POSTGRES_PASSWORD et ERP_ADMIN_PASSWORD
```

| Variable | Rôle | Défaut |
|---|---|---|
| `POSTGRES_PASSWORD` | Mot de passe de la base PostgreSQL | `erp` (à changer) |
| `ERP_ADMIN_LOGIN` | Identifiant de l'administrateur créé au premier démarrage | `admin` |
| `ERP_ADMIN_PASSWORD` | Son mot de passe initial | `ChangeMe!2026` (à changer) |
| `ERP_PORT` | Port d'accès à l'application | `8090` |
| `ERP_SYSLOG_PORT` | Port UDP de réception syslog (supervision GMAO) | `5514` |
| `EINVOICE_SIGN_COMMAND` | Outil externe de signature XAdES (El Fatoora), `{input}` `{output}` | vide |
| `ERP_PDF` | `true` : installe LibreOffice dans l'image pour éditer les modèles de documents RH en PDF (`docker compose up -d --build`) | `false` |

**Étape 3 — Démarrer**

```bash
docker compose up -d --build
docker compose logs -f app        # attendre « Now listening on: http://[::]:8080 », puis Ctrl+C
```

**Étape 4 — Se connecter**

Ouvrez `http://<serveur>:8090` et connectez-vous avec `ERP_ADMIN_LOGIN` / `ERP_ADMIN_PASSWORD`. **Changez le mot de passe** dès la première connexion.

Au premier démarrage, la base est créée et alimentée : TVA, timbre, modes et conditions de paiement, retenues, banques,
formes juridiques, séquences de numérotation, profils de droits types, catégories d'immobilisations selon le plan comptable.
**Les taux et seuils fournis sont des exemples : vérifiez-les selon la loi de finances en vigueur.**

**Ce que crée Docker Compose**

| Élément | Contenu |
|---|---|
| Service `db` | PostgreSQL 16, volume `pgdata` (les données) |
| Service `app` | L'ERP (API + interface), fuseau `Africa/Tunis` |
| Volume `dpkeys` | Clés de chiffrement des secrets (certificat de signature, mots de passe TTN, SMTP, clés d'API) — **à sauvegarder avec la base** |
| Dossier `./teif` | Schémas officiels TEIF / TEJ et outil de signature |

**Étape 5 — Accès depuis Internet (HTTPS)**

N'exposez pas directement le port 8090 : placez l'ERP derrière un proxy inverse HTTPS. Exemple avec Caddy (certificat automatique) :

```
erp.mondomaine.com {
    reverse_proxy localhost:8090
}
```

### 2.3 Installation sur Windows (sans Docker)

Un paquet autonome installe l'ERP comme **service Windows** (démarrage automatique, redémarrage en cas d'arrêt).

1. Récupérez `ERP-windows-x64-<version>.zip` : onglet *Releases* du dépôt, ou *Actions › Paquet Windows › Run workflow*,
   ou construisez-le : `installation/windows/construire-paquet.sh <version>` (SDK .NET 10 + Node 22).
2. Décompressez-le sur le serveur et double-cliquez sur **`Installer.cmd`** (en administrateur).
3. Notez l'identifiant et le mot de passe affichés à la fin, puis ouvrez `http://localhost:8090` (postes du réseau : `http://<serveur>:8090`).

`Installer.cmd` installe PostgreSQL 16 s'il manque, crée la base `erp`, le service « ERP — gestion commerciale »,
ouvre le port 8090 aux réseaux privés et planifie une **sauvegarde quotidienne** (21:00, 30 jours conservés).

| Emplacement | Contenu |
|---|---|
| `C:\Program Files\ERP\app` | Programme |
| `C:\ProgramData\ERP\config\erp.json` | Connexion à la base, compte admin initial, réglages avancés |
| `C:\ProgramData\ERP\cles` | Clés de chiffrement des secrets |
| `C:\ProgramData\ERP\sauvegardes` | Sauvegardes (`pg_dump` + clés) |

Options (autre port, autre dossier, base distante, heure de sauvegarde…) et dépannage : [docs/INSTALLATION_WINDOWS.md](docs/INSTALLATION_WINDOWS.md).

### 2.4 Vérifications après installation

- [ ] La page de connexion s'affiche et l'administrateur se connecte.
- [ ] Le mot de passe administrateur a été changé.
- [ ] La sauvegarde fonctionne (§ 3.2) et une copie part **hors du serveur**.
- [ ] Le volume `dpkeys` (Docker) ou le dossier `cles` (Windows) est inclus dans la sauvegarde.

---

## 3. Manuel de mise à jour

Les mises à jour **conservent les données**. Le schéma de la base est mis à niveau automatiquement au démarrage (§ 3.4).

### 3.1 Mise à jour avec Docker

```bash
cd erp

# 1. Sauvegarder la base et les clés (voir § 3.2)
mkdir -p sauvegardes
docker compose exec -T db pg_dump -U erp -Fc erp > sauvegardes/erp-$(date +%F-%H%M).dump
docker run --rm -v erp_dpkeys:/cles -v "$PWD/sauvegardes":/s alpine tar czf /s/cles-$(date +%F-%H%M).tgz -C /cles .

# 2. Récupérer la nouvelle version (rester sur sa branche : main ou jordanie)
git status                      # aucune modification locale attendue
git pull

# 3. Reconstruire et redémarrer
docker compose up -d --build

# 4. Contrôler le démarrage et la mise à niveau du schéma
docker compose logs --tail=200 app | grep -i -E "rattrapage|migration|erreur|error|listening"
```

> **Ne jamais lancer `docker compose down -v`** : l'option `-v` supprime les volumes, donc la base et les clés.
> Le nom du volume des clés dépend du dossier (`<dossier>_dpkeys`) : vérifiez-le avec `docker volume ls`.

Après la mise à jour : videz le cache du navigateur (Ctrl+F5) si l'interface semble ancienne, puis consultez
Administration › Modules : les **nouveaux modules** arrivent désactivés et leurs droits par défaut sont ajoutés aux profils types.

### 3.2 Sauvegarde et restauration

| Action | Docker | Windows |
|---|---|---|
| Sauvegarder | commandes de l'étape 1 ci-dessus (à planifier par `cron`) | `Sauvegarder.cmd` ou la tâche planifiée quotidienne |
| Restaurer la base | `docker compose exec -T db pg_restore -U erp -d erp --clean --if-exists < sauvegardes/erp-AAAA-MM-JJ-HHMM.dump` | `.\scripts\Restaurer-ERP.ps1 -Fichier <sauvegarde.dump>` |
| Restaurer les clés | `docker run --rm -v erp_dpkeys:/cles -v "$PWD/sauvegardes":/s alpine tar xzf /s/cles-AAAA-MM-JJ-HHMM.tgz -C /cles` | inclus dans la restauration |

Sans les clés, les secrets enregistrés (certificat de signature, mots de passe TTN / JoFotara, SMTP, clés d'IA) sont illisibles :
il faudrait les ressaisir.

Exemple de sauvegarde quotidienne par `cron` (`crontab -e`) :

```
0 21 * * * cd /opt/erp && docker compose exec -T db pg_dump -U erp -Fc erp > sauvegardes/erp-$(date +\%F).dump && find sauvegardes -name 'erp-*.dump' -mtime +30 -delete
```

### 3.3 Mise à jour sur Windows

Décompressez la nouvelle version, puis lancez **`Mettre-a-jour.cmd`** : sauvegarde automatique, arrêt du service,
remplacement du programme, redémarrage. La base est mise à niveau au démarrage ; configuration et données sont conservées.

### 3.4 Évolution du schéma de la base

Au démarrage, `Data/MiseAJourBase.cs` choisit automatiquement :

| État de la base | Action |
|---|---|
| Vide | Création complète |
| Existante | **Rattrapage** : ajout des tables, colonnes, index et clés étrangères manquants d'après le modèle |
| Suivie par des migrations EF Core | Application des migrations en attente |

Le rattrapage ne fait qu'**ajouter** : il ne supprime, ne renomme et ne change le type d'aucune colonne. Un tel changement passe
par une migration : `./scripts/migration.sh NomDuChangement` (génération dans Docker, sans SDK local), fichiers à relire et à committer
dans `backend/Erp.Api/Data/Migrations`.

### 3.5 Revenir à la version précédente

```bash
git log --oneline -5                    # repérer la version précédente
git checkout <commit>                   # ou une étiquette vX.Y.Z
docker compose up -d --build
# si nécessaire, restaurer la sauvegarde faite avant la mise à jour (§ 3.2)
git checkout main                       # (ou jordanie) pour revenir ensuite sur la branche
```

---

## 4. Premiers pas après l'installation

| Ordre | Écran | À faire |
|---|---|---|
| 1 | Paramétrage › Société | Raison sociale, **pays (TN / JO)**, matricule fiscal, adresse, logo, RIB, devise |
| 2 | Administration › Modules | Activer les modules utiles (chaque carte propose ses réglages et une « mise en route ») |
| 3 | Paramétrage | TVA, retenues, timbre, modes de paiement, numérotation, banques, familles, unités, **pays, gouvernorats et villes** |
| 4 | Articles & stock › Dépôts | Dépôts et zones |
| 5 | Administration › Utilisateurs | Comptes, **profils de droits**, dépôts affectés (§ 6) |
| 6 | Administration › Migration | Reprise des tiers, articles, stocks et historiques (§ 8) |
| 7 | Comptabilité (si activée) | Exercice, plan comptable, affectation des comptes |
| 8 | Administration › Apparence | Thème, nom de l'application, page de connexion |

---

## 5. Description des modules

Les modules sont regroupés comme dans le menu. « Activable » signifie qu'il s'active dans Administration › Modules.

### 5.1 Référentiel — Tiers

- **Fiche unique** : un tiers est saisi une fois et cumule les rôles client, fournisseur et prospect ; contrôle de doublon
  sur le matricule fiscal / CIN avec ajout du rôle sur la fiche existante ; « Convertir en client », conversion automatique du
  prospect à sa première facture ; rôle non retirable s'il a un historique.
- **Société ou personne physique** : les champs s'adaptent (raison sociale ou nom et prénom, formes juridiques du type choisi,
  identifiants autorisés : une société s'identifie par son matricule fiscal ou un identifiant étranger).
- **Identifiants contrôlés** : matricule fiscal normalisé (`1234567A/A/M/000`), CIN (8 chiffres en Tunisie, n° national à 10 chiffres
  en Jordanie), passeport, carte de séjour, TIN jordanien.
- **Adresse guidée** : pays, gouvernorat et ville / délégation choisis dans le référentiel paramétrable (§ 5.20) ; la ville renseigne
  son gouvernorat et son code postal ; une ancienne saisie écrite autrement (« sfax ») est rapprochée du référentiel.
- **Formats vérifiés** à la saisie et à l'enregistrement : téléphone selon le pays (ou international +indicatif), e-mail,
  code postal selon le pays. Une fiche ancienne mal renseignée reste enregistrable tant que le champ n'est pas modifié.
- **Statut exclusif** : *Actif*, *Bloqué* ou *Inactif*. Un tiers **bloqué** reste consultable (fiche, historique, relevé) et ses
  règlements, paiements et avoirs restent possibles, mais aucune nouvelle pièce n'est acceptée : devis, commande, bon de livraison,
  facture, bon de commande et facture fournisseur ; ses brouillons de commande ou de facture ne peuvent plus être validés.
- **Contacts** : civilité et fonction proposées en liste (fonction libre possible), nom obligatoire, téléphone et e-mail contrôlés,
  **un seul contact principal**.
- **RIB** 20 chiffres avec contrôle de clé, banque déduite, IBAN calculé, un seul RIB principal.
- Régime fiscal (assujetti, suspension, exonéré, export), timbre, retenue à la source, remise habituelle, mode et condition de paiement,
  plafond d'encours, **relevé de compte**.
- Suppression transformée en désactivation si le tiers a des documents.

### 5.2 Articles & stock

**Articles**
- Articles et prestations, code-barres, marque, référence fournisseur, prix HT / TTC, **image** (fiche et listes).
- **Usage** : achat seulement, vente seulement, ou achat et vente ; un article réservé à l'achat n'est pas proposé en vente, et inversement.
- **Familles arborescentes** (famille › sous-famille) avec valeurs par défaut (TVA, comptes).
- **Variantes** par produit cartésien d'attributs (taille, couleur, pointure…) : chaque variante est un article complet.
- **Prix et remises spécifiques par client**, règles de remise (client, famille, article, quantité, période, priorité, cumul).

**Traçabilité et valorisation**
- Sans suivi, **par lot** (expiration, fabrication, blocage / quarantaine) ou **par n° de série** ; sorties **FEFO** ou **FIFO** ; alerte de péremption.
- **CMUP** recalculé à chaque entrée, coût réel du lot ou de la série ; prix fixe, coût + marge ou prix par lot ; prix plancher bloquant.

**Dépôts et mouvements**
- Dépôts et **zones** ; stock par article / dépôt / zone / lot ; stock négatif autorisable par dépôt.
- **Utilisateurs limités à leurs dépôts** : ils ne voient que ces dépôts et leurs articles.
- Le stock ne bouge **qu'à la validation d'un document** : bon de livraison, retour client, **bon de transfert**, **correction**
  (motif obligatoire, stock initial), **inventaire**, réception fournisseur, consommation de fabrication, de chantier, de maintenance,
  sortie vers une immobilisation. Annulation par contre-mouvements tracés.
- **Journal des mouvements** relié au document d'origine.
- **Demandes de transfert** entre dépôts : brouillon → envoyée → acceptée (bon de transfert créé) ou refusée avec motif.

**Inventaire** — par dépôt, zone ou famille (tournant), photo du stock théorique, comptage, lots / séries trouvés, écarts valorisés,
validation en mouvements d'écart ; un inventaire non validé peut être supprimé.

**Étiquettes articles** (activable) — planche A4 ou rouleau, Code 128, EAN-13 ou QR, depuis la liste des articles ou une réception.

### 5.3 Ventes

- **Circuit** : devis → bon de commande client → livraison → facture → avoir (livraisons partielles, reliquat, solde ; commande sans devis possible).
- Numérotation continue paramétrable, brouillon modifiable, **document validé figé** (instantané du client), duplication.
- **Calculs** : remise ligne et globale, **TVA par taux** (récapitulatif), **timbre fiscal**, exonérations selon le régime du client,
  arrondi au millime, **montant en lettres** (français, anglais, arabe).
- BL facturés seuls ou regroupés ; la facture reprend le coût de sortie pour la marge.
- **Impression** A4 avec logo, mentions, RIB, récapitulatif TVA, net à payer après retenue ; export PDF.

**Point de vente (POS)** (activable)
- Écran plein écran en TTC, douchette, recherche, tuiles par famille, remises, n° de série, client comptant ou en compte.
- Paiement multiple avec **rendu de monnaie** ; sortie de stock du dépôt du POS et encaissement dans la caisse du caissier.
- **Reçu thermique 58 / 80 mm** paramétrable ; réimpression, annulation, **modification sans annulation** (seul l'écart touche le stock).
- **Facture d'un ticket** à la demande du client (hors chiffre d'affaires et hors comptabilisation, déjà comptés).
- **Sessions de caisse** : fond de caisse, clôture par comptage de chaque mode avec écarts, remise à une caisse réceptionnée par son titulaire ; **rapport Z**.

**Facture électronique El Fatoora — Tunisie** (activable)

| Réglage | Choix |
|---|---|
| Niveau | 1. XML TEIF seul · 2. XML TEIF signé · 3. Signé et envoyé à TTN |
| Signature | Certificat .p12 / .pfx sur le serveur (stocké chiffré) · ou hors ERP (DigiGO / TunTrust) puis import du XML signé |
| Abonnement | Pas encore abonné · phase de test · production |
| Factures concernées | Toutes · entreprises seulement · à la demande ; traitement automatique à la validation |

- **TEIF 1.8.8** validé contre le schéma TTN embarqué (une erreur bloque la génération).
- **Signature XAdES-B** (politique TTN, `SigningCertificateV2`), vérifiée par `xmlsec1`.
- **Web service** `saveEfact` / `consultEfact`, référence TTN et CEV, rejets avec codes ; relevé automatique.
- Suivi par facture et par lot (générer, signer, envoyer, actualiser), **QR code** imprimé sur la facture.

### 5.4 Achats

- **Fournisseurs multiples par article** (référence, prix, remise, délai, minimum, favori), dernier prix pratiqué proposé.
- **Seuils min / max** par article et dépôt, **proposition de réapprovisionnement** (colisage, quantité minimale).
- **Demandes de prix** (DP) → **bons de commande** → **réceptions** totales ou partielles (création des lots / séries, mise à jour des coûts).
- **Factures fournisseurs** depuis les réceptions (rapprochement) ou en saisie libre ; contrôle des doublons ;
  l'écart prix facturé / coût de réception **corrige le CMUP** ; avoirs et imputation.
- **Correction des pièces** : bon de commande, réception et facture fournisseur restent **modifiables et supprimables** tant qu'aucune
  pièce aval ni aucun paiement n'en dépend (une facture validée non réglée peut être remise en brouillon) ; le stock et les coûts
  sont recalculés en conséquence.
- **Charges** : catégories (loyer, STEG, SONEDE, télécom…), **charges récurrentes** générant les brouillons, analyse par mois,
  pièces jointes, **échéancier** de paiement, relevé fournisseur, timbre en option.

### 5.5 Encaissement & décaissement (trésorerie)

- **Règlements clients** multi-factures (répartition automatique ou manuelle), **retenue à la source subie** (taux, seuil, base, certificat) ;
  chaque pièce est modifiable ou supprimable tant qu'elle n'est pas remise sur un bordereau.
- **Virement reçu** : banque émettrice du client et **compte de la société crédité** ; le virement est écrit automatiquement
  sur ce compte (« Virement client reçu », lien vers le règlement) et comptabilisé sur son compte comptable ; modifier ou supprimer
  le règlement refait ou retire l'écriture, tant qu'elle n'est pas pointée sur le relevé.
- **Traites** : échéancier libre, suivi émise → acceptée → remise → payée / impayée ; **impression sur la lettre de change normalisée**
  (gabarit réglable champ par champ sur le scan de la formule, décalages par imprimante) ou sur papier blanc.
- **Bordereaux de remise** de chèques et de traites (activables) : préparé → remis → crédité ; non crédités = **impayés** suivis
  (représentation ou régularisation).
- **Paiements fournisseurs** : multi-factures, **retenue opérée** selon le taux du fournisseur, **certificat de retenue** numéroté,
  état mensuel pour la déclaration, balance âgée des dettes.
- **Caisse** (activable) : caisses avec titulaire et utilisateurs, plafond, entrées / sorties diverses, transferts caisse ↔ banque ↔ caisse,
  **clôture** avec billetage et écart, verrouillage des mouvements arrêtés.
- **Comptes bancaires** : solde initial, découvert, écritures automatiques (versements, remises créditées), relevé avec **pointage**.
- **Journaux filtrables** : journal de caisse, transferts, relevé bancaire et traites se filtrent par période, n° de pièce, type, sens,
  tiers, montant, catégorie, utilisateur ou pointage ; une synthèse de la sélection (entrées, sorties, écart) s'affiche, la colonne
  Solde restant le solde réel.
- **Bulles du menu** : chaque page du menu affiche le nombre d'actions en attente que l'utilisateur peut traiter (demandes des
  employés, congés à approuver, ordres de paiement à régler, sessions POS à réceptionner, chèques impayés, demandes de transfert,
  demandes d'intervention et ordres de travail à clôturer, demandes de véhicules), total par module ; mise à jour après chaque action,
  à chaque page et chaque minute, limitée aux caisses et dépôts de l'utilisateur.
- **Ordres de paiement** (avances, prêts, salaires, demandes des employés, divers) : le service demandeur (paie, RH) transmet une
  demande de règlement à **une caisse précise** (espèces) ou à **un compte bancaire** (virement, chèque), avec date souhaitée et note.
  Le caissier ou le trésorier l'**exécute** (sortie de caisse contrôlée par le solde, ou écriture bancaire avec n° de chèque / référence),
  à l'unité ou en lot, ou la **rejette** avec un motif renvoyé au demandeur. Le paiement met à jour l'origine (avance versée, bulletin payé,
  demande traitée) ; un paiement erroné s'annule tant qu'il n'est pas comptabilisé. Impression du **bon de décaissement** ou de l'ordre
  de paiement (montant en lettres, signatures) ; comptabilisation automatique (421 / 425 ou compte de l'ordre, au crédit caisse ou banque).
- **TEJ** (activable, Tunisie) : certificats ventilés par opération, fichier XML mensuel `DeclarationsRS` contrôlé par `teif/TEJ.xsd`,
  suivi du dépôt. Chaque taux de retenue porte son **code d'opération TEJ** ; validez avec le XSD officiel avant le premier dépôt.

### 5.6 Production — Fabrication (activable)

- **Postes de travail** (coût machine, coût main-d'œuvre × opérateurs, capacité).
- **Nomenclatures** : composants avec % de perte, gamme opératoire, frais fixes et unitaires, coût prévu en direct.
- **Ordres de fabrication** : brouillon → confirmé → en cours → terminé ; contrôle de disponibilité, **pointage des temps**
  (chronomètre par opérateur), frais réels, quantité bonne et rebut, lots / séries produits.
- **Coût de revient réel** (matières + temps × taux + frais) ; produit fini entré en stock à ce coût ; écart prévu / réel ; charge des postes.

### 5.7 Maintenance — GMAO (activable)

Maintenance des équipements selon **EN 13306** (types de maintenance), **ISO 14224** (codes de défaillance) et **EN 15341** (indicateurs).

- **Équipements** : famille, criticité A / B / C, dépôt et emplacement, fabricant, modèle, n° de série, acquisition, garantie,
  **compteurs** (heures, km, cycles) avec relevés, pièces de rechange de référence, documents, **réforme**.
- **Plans préventifs** par calendrier (jours, semaines, mois, années) ou par compteur, tâches et pièces prévues ; génération des
  ordres à échéance ; prochaine échéance recalculée à la clôture.
- **Demandes d'intervention** : tout demandeur autorisé signale une panne (équipement arrêté ou non) ; le responsable accepte
  (ordre correctif créé, arrêt chronométré depuis la demande) ou rejette avec motif.
- **Ordres de travail** : brouillon → planifié → en cours → attente pièces → terminé → clôturé ; tâches et contrôles (obligatoires,
  non-conformités), **main d'œuvre** (temps × taux), **pièces prises dans le stock d'un dépôt** (quantité disponible, lot, n° de série ;
  prévues ou sorties), prestations externes, **diagnostic ISO 14224** (mode, cause, mécanisme, action), arrêt de l'équipement,
  relevé de compteur, coût total, impression du bon.
- **Réception des travaux et clôture** : un ordre issu de la demande d'un utilisateur se clôture **après la validation du demandeur**
  (satisfaction de 1 à 5, avis) ; un refus motivé rouvre l'ordre. La clôture est réservée au **responsable maintenance**
  (droit « GMAO : clôture »). Validation tacite optionnelle après un délai réglable (0 = toujours exigée).
- **Planning** de maintenance et **indicateurs** : MTBF, MTTR, disponibilité, coûts par équipement et par type.
- **Supervision des équipements connectés** : réception d'alarmes par HTTP (webhook), lecture HTTP, **Modbus TCP**, ping, **syslog**,
  **MQTT** ; règles d'alarme ; ouverture **automatique** d'une demande d'intervention sans doublon.
  Voir [docs/GMAO_SUPERVISION.md](docs/GMAO_SUPERVISION.md).
- **Lien avec les immobilisations** : la fiche équipement affiche l'immobilisation liée ; un ordre amélioratif peut être immobilisé ;
  réformer un équipement sort l'immobilisation.
- **Import / export Excel** (Équipements) : export de la liste des équipements avec les ordres de travail et les plans préventifs ;
  import des équipements depuis le modèle ou un export modifié (voir [Import / export Excel des listes](#import-export-excel-des-listes)).

### 5.8 Immobilisations (activable)

Gestion des immobilisations selon **NCT 5 / IAS 16** (corporelles), **NCT 6 / IAS 38** (incorporelles), **IAS 36** (dépréciation).

- **Catégories et comptes** proposés selon le plan comptable (Tunisie ou Jordanie) : durées, mode d'amortissement, comptes
  d'immobilisation, d'amortissements, de dotations, de dépréciations, famille d'équipements GMAO.
- **Entrée au registre** :
  - depuis les **factures d'achat** (un bien par unité, frais accessoires de la même facture ajoutés au coût) ;
  - depuis le **stock d'un dépôt** (article choisi, lot ou n° de série ; un bien par unité ou par n° de série ; remise en stock si la fiche est supprimée) ;
  - depuis un **équipement GMAO** ;
  - en saisie ou en **reprise de l'existant** (amortissements antérieurs) ; approche par **composants**.
- **Mise en service** (début de l'amortissement, création de l'équipement GMAO) et **affectation** site / service / responsable / emplacement, historisée.
  **Annulation de la mise en service** pour corriger le coût d'entrée, la catégorie ou l'amortissement, tant qu'aucun amortissement n'est enregistré.
- **Amortissement** linéaire (prorata jours), dégressif (coefficients 1,5 / 2 / 2,5) ou **selon l'usage** (compteur GMAO) ;
  plan d'amortissement ; **dotations par lot** comptabilisées en écriture d'opérations diverses.
- **Test de dépréciation** et reprise, **révision du plan** (prospective), **dépenses capitalisées** (facture, ordre amélioratif, pièce du stock).
- **Sortie** : cession, mise au rebut, perte ; dotation complémentaire, plus ou moins-value, écriture de sortie ; annulation possible.
- **Inventaire physique** par scan d'**étiquettes** (code-barres et QR), réaffectation des biens trouvés ailleurs à la clôture.
- **Tableau des immobilisations et des amortissements** de l'exercice (brut, amortissements, dépréciations, VNC, résultat des sorties).
- **Import / export Excel** du registre (Registre) : export avec cumuls et VNC ; import de nouveaux biens (achat ou reprise de l'existant
  avec amortissements antérieurs, mise en service optionnelle) et mise à jour des fiches existantes.

### 5.9 Parc automobile (activable)

Gestion de la flotte de l'acquisition à la réforme. **Chaque véhicule est un équipement GMAO** (famille « Véhicules », compteur en km) :
l'entretien préventif (vidange, révision, pneus) se planifie dans la GMAO par date ou par kilométrage, les pannes et réparations passent
par les demandes d'intervention et les ordres de travail, et l'immobilisation se fait depuis le registre des immobilisations.

- **Fiche véhicule** : immatriculation normalisée (`123 TU 4567`, `RS 123456`), VIN contrôlé (17 caractères), marque, modèle, finition,
  catégorie (tourisme, utilitaire, camion, bus, moto, engin, remorque), énergie, puissance fiscale, cylindrée, places, PTAC,
  carte grise, réservoir, consommation de référence ; propriété, crédit-bail ou location (loueur, contrat, loyer, kilométrage contractuel).
- **Affectations** : conducteur attitré, service ou pool, avec kilométrage et état à la remise et au retour (PV) ; **permis contrôlé**
  (validité et catégorie exigée : B, C, D, E…) ; historique complet.
- **Carnet de vie** : tous les événements du véhicule sur une frise (entrée au parc, affectations, pleins, entretiens GMAO, échéances,
  assurances, sinistres, dépenses, réforme), filtrable par nature.
- **Carburant** : pleins (kilométrage, litres, prix, station, paiement par carte, bon ou espèces), **cartes carburant** avec plafond mensuel,
  **import CSV** des relevés de cartes (sans doublon), consommation mesurée de plein complet à plein complet, **anomalies** signalées
  (recul du compteur, quantité supérieure au réservoir, surconsommation, carte d'un autre véhicule, plafond dépassé).
- **Échéances réglementaires** : vignette, visite technique, carte grise, autorisation de transport, tachygraphe, extincteur… avec alerte
  avant expiration ; le renouvellement remplace l'échéance précédente.
- **Assurances** : assureur, police, formule (RC, tiers étendu, tous risques, flotte), période, prime, franchise, garanties, attestation.
- **Sinistres** : déclaration (lieu, nature, conducteur retrouvé d'après l'affectation, tiers, constat amiable, blessés, responsabilité),
  suivi assureur (dossier, expert, dégâts, franchise, indemnité), **réparation demandée à la maintenance** en un clic, retenue au conducteur.
- **Dépenses** : garage externe, pneumatiques, lavage, péage, parking, **amendes** (conducteur identifié à la date de l'infraction, imputation possible), taxes.
- **Réservations de véhicules de pool** : demande par l'employé, contrôle de disponibilité, acceptation ou refus, remise des clés et retour avec kilométrage.
- **Réforme** : cession, épave, vol ou restitution ; affectation close, réservations annulées, cartes désactivées, équipement GMAO réformé
  et, si le véhicule est immobilisé, sortie de l'immobilisation avec son écriture.
- **Coût de possession (TCO)** par véhicule et par période : carburant, maintenance, dépenses, assurance et taxes au prorata, loyers,
  sinistres nets et amortissement ; coût au kilomètre et consommation.
- **Tableau de bord** : disponibilité, coût du mois, consommation moyenne, alertes (assurance, vignette, visite, permis, fin de location,
  kilométrage contractuel, entretien échu), sinistres et réservations ; points d'attention dans l'assistant IA.
- **Import / export Excel** (Véhicules) : export de la flotte avec les pleins, échéances, assurances, dépenses et sinistres ;
  import des véhicules (l'équipement GMAO est créé avec chaque véhicule ; un kilométrage supérieur crée un relevé).

#### Import / export Excel des listes

Sur les listes **Registre des immobilisations**, **Équipements (GMAO)** et **Véhicules**, les boutons *Exporter (Excel)* et
*Importer (Excel)* travaillent sur le même classeur `.xlsx` : un export modifié dans Excel se réimporte tel quel.

1. *Importer (Excel)* › **Télécharger le modèle** : une feuille de données et une feuille **Notice** (colonnes, valeurs acceptées,
   colonnes obligatoires marquées `*`).
2. Remplir une ligne par fiche. Les références se donnent par **code ou libellé** (site, catégorie, famille, service, fournisseur)
   ou par **matricule** (responsable, gestionnaire). Une fiche existante est reconnue par son **code** (immobilisation, équipement)
   ou son **immatriculation** (véhicule) ; une cellule vide garde la valeur existante.
3. **Vérifier le fichier** : bilan à créer / à mettre à jour / ignorées et anomalies ligne par ligne, **sans rien enregistrer**.
4. **Importer** : chaque ligne passe par les mêmes contrôles qu'une saisie à l'écran ; une ligne refusée n'empêche pas les autres.

Droits : l'export demande la lecture du module, l'import la création (et la modification pour mettre à jour l'existant).
Les colonnes d'état de l'export (cumuls, VNC, statut, affectation…) et les feuilles d'historique ne sont pas importées.

### 5.10 Ressources humaines (activable)

- **Employeur** (CNSS, convention, règles de présence et de congés) et **fiche employé** complète (identité, famille, emploi, catégorie,
  CNSS, RIB, formation, santé, photo, pièces jointes).
- **Contrats** CDI, CDD, SIVP, Karama, stage, apprentissage, saisonnier, intérim, chantier, temps partiel : renouvellement, avenant,
  rupture, alertes (fin de contrat, essai, carte de séjour, visite médicale).
- **Horaires et plannings** fixes ou en rotation (2×8, 3×8…), grille dynamique.
- **Pointeuses** ZKTeco (ADMS temps réel), Hikvision ISAPI, API générique à jeton, import attlog / CSV.
- **Présence** calculée (retards, heures sup., nuit, absences, congés, fériés), validation journalière, clôture mensuelle.
- **Congés et absences** avec soldes ; **heures supplémentaires** approuvées ; **sanctions disciplinaires** avec convocation et notification.
- **Badges** employés (CR80, photo, QR, recto-verso) ; **espace employé** (solde, présence, demandes, bulletins, badge).
- **Attestation de salaire** (fiche employé › Documents) : salaire mensuel brut et net moyens, en chiffres et en lettres, calculés sur
  le dernier mois ou les 3, 6 ou 12 derniers bulletins validés, avec le détail par mois (facultatif) ; sans accès à la paie, le
  salaire de base de la fiche. Également en modèle Word (type « Attestation de salaire », champs `{{salaire.…}}` et ligne `{{mois.…}}`).
- **Demandes des employés avec pièces jointes** : l'employé joint ses justificatifs (CIN, RIB, certificat…) à sa demande ; le service RH
  répond en joignant des documents (PDF signé, scan…) ou en **générant d'un clic** l'attestation, le certificat ou la fiche depuis les
  modèles Word (en Word ou en PDF). L'employé télécharge les documents de la réponse depuis son espace (Mes demandes).
- **Modèles de documents Word** (Paramètres RH › Modèles de documents) : import de vos propres modèles `.docx` pour l'attestation
  et le certificat de travail, la fiche individuelle, le contrat, le bulletin de paie, les lettres de sanction, le certificat de retenue
  et tout autre document. Les champs s'écrivent entre doubles accolades (`{{employe.nom_complet}}`, `{{contrat.date_debut}}`,
  `{{bulletin.net}}`…) ou en champs de publipostage Word (MERGEFIELD) ; une ligne de tableau contenant `{{ligne.…}}` (rubriques du
  bulletin) ou `{{mois.…}}` (certificat de retenue) est répétée. Mise en page, logo, en-têtes et pieds du modèle sont conservés.
  Un modèle d'exemple par document et la liste des champs (copie en un clic) sont fournis ; à l'import, les champs inconnus sont signalés.
  Le document rempli se télécharge en Word depuis la fiche employé (onglet Documents), le contrat, le bulletin, la sanction ou le
  récapitulatif annuel ; en **PDF** si LibreOffice est installé sur le serveur (chemin réglable par la variable `ERP_SOFFICE`).

### 5.11 Paie (activable, avec Ressources humaines)

- Paramètres **LF 2026** modifiables (Tunisie) : CNSS, accident du travail, TFP, FOPROLOS, barème IRPP, CSS, frais professionnels,
  déductions familiales, SMIG ; exonérations par type de contrat. Édition Jordanie : voir § 1.
- Rubriques (primes, indemnités, avantages, retenues), éléments fixes et variables, calcul depuis la présence.
- Bulletins (validation, paiement, clôture) avec cumuls ; livre de paie, déclaration CNSS, retenues mensuelles, certificat annuel,
  ordre de virement, exports.
- **Historique des salaires** avec rappels automatiques ; chaque ligne (y compris le salaire d'embauche) se **corrige ou se supprime**
  (date d'effet, type, montant), les bulletins en brouillon étant recalculés et l'écart des mois validés régularisé en rappel ; **cessions et saisies** (quotité cessible, net protégé) ;
  **prêts et avances** avec échéancier ; mises à pied ; **simulateur net ↔ brut**.
- **Paiement des avances et des salaires par ordre de paiement** : à l'accord d'une avance (demande de l'employé ou saisie en paie),
  choix du mode (espèces, virement, chèque) et de la caisse ou du compte ; « Transmettre le paiement des salaires » crée les ordres des
  bulletins validés (salariés payés en espèces → caisse, virement / chèque → compte). Le bulletin passe payé à l'exécution par la trésorerie.

### 5.12 Comptabilité générale (activable)

- **Plan comptable selon le pays** : NC 01 (Tunisie) ou plan IFRS bilingue (Jordanie).
- **Journaux** VT, AC, BQ, CA, PA, OD, AN ; **exercices** avec verrouillage mensuel, clôture et à-nouveaux.
- **Écritures** en partie double : brouillard, validation, contre-passation, **lettrage**.
- **Comptabilisation automatique**, une seule fois par pièce : ventes, achats (dont la part immobilisée), règlements, paiements,
  paie, point de vente, dotations et sorties d'immobilisations.
- **Affectation des comptes** par article, famille, tiers (collectif et auxiliaire), taux de TVA, retenue, mode de paiement, caisse, rubrique de paie.
- **États** : journal, grand livre, balance, bilan, état de résultat, déclaration de TVA (ou taxe sur les ventes) avec liquidation, export CSV.
- **Recherche** : écritures filtrables par journal, n° d'écriture, compte, tiers, origine, statut et montant ; grand livre filtrable par
  journal, lettrage, montant et texte, avec le solde progressif réel conservé.

### 5.13 Comptabilité analytique (activable)

Axes et centres par dépôt, clés de ventilation, journal avec validation et extourne, périodes clôturées, budgets et résultats
par centre ; import des factures clients et fournisseurs et des consommations BTP.
Voir [docs/ANALYTIQUE.md](docs/ANALYTIQUE.md) et [docs/INSTALLATION_ANALYTIQUE.md](docs/INSTALLATION_ANALYTIQUE.md).

### 5.14 Location (activable)

- Articles louables (tarifs jour / semaine / mois, caution), dépôts de location.
- **Contrat** (client, dates, lieu, périodicité de facturation, caution, conditions) ; **bon de location** vers le dépôt « chez les clients »,
  articles non récupérables, **bon de retour**.
- **Facturation par période** sur la présence réelle du matériel (prorata, forfait, durée minimale), aperçu, facturation groupée ;
  clôture et restitution de caution.

### 5.15 Contrats (activable)

- Contrats clients, fournisseurs et partenaires rédigés depuis des **modèles** et une **bibliothèque de clauses** adaptées au droit
  tunisien (COC) ou jordanien, avec **variables** fusionnées (`{{tiers.raison_sociale}}`…).
- Cycle **brouillon → revue → approbation → signature** (texte figé et versionné), **avenants**, tacite reconduction, préavis et alertes,
  échéances, résiliation, renouvellement, **facturation périodique**, impression avec filigrane « PROJET ».

### 5.16 Communication (activable)

- **Emails** SMTP et **SMS** (SMS Gate sur Android ou API d'un opérateur), numéros au format international.
- Bouton **Envoyer** sur les devis, commandes, factures, livraisons, bons de commande, contrats, règlements et fiches tiers.
- **Modèles** en français, anglais et arabe ; **relances de paiement** groupées ou automatiques par paliers ; **journal** des messages.

### 5.17 Restauration, café et traiteur (activable)

Plan de salle par dépôt, carte reliée aux articles, commandes sur place et à emporter, **écran cuisine**, événements traiteur et
besoins en ingrédients ; encaissement par le POS, préparations par les nomenclatures.
Voir [docs/RESTAURATION.md](docs/RESTAURATION.md).

### 5.18 BTP et chantiers (activable)

Dossiers de chantier par client et dépôt, lots et budgets HT, planning, avancement, journal de terrain, dépenses et consommations
de matériaux par le moteur de stock ; profil terrain sans données financières. **Marché** (bordereau des prix BPU / DQE, avenants,
collage depuis Excel), **situations de travaux** facturées au client (avance de démarrage, pénalités, TVA, retenue de garantie,
décompte imprimable), **réception** provisoire / définitive avec **réserves**, **cautions bancaires**, photos et documents du chantier.
**Exécution** : ordres de service, délai et fin contractuelle, pénalités de retard automatiques, **révision des prix** par index
(P = P0 × (a + Σ bᵢ Iₙ/I₀)). **Étude de prix** : bibliothèque d'ouvrages (sous-détail, déboursé sec, coefficient de vente), budget repris
de l'étude, **coût et marge à terminaison** par lot. **Pointage** de la main-d'œuvre et du matériel au coût horaire chargé.
**Planning** ordonnancé : liens entre tâches, chemin critique, diagramme de Gantt, recalage. **Sous-traitance** : contrats agréés,
situations du sous-traitant, retenue de garantie. **Attachements et métrés** (N × L × l × h) repris dans les situations ; photothèque.
Voir [docs/BTP.md](docs/BTP.md).

### 5.19 Analyse

- **Marges** : marge théorique du catalogue et **marges réalisées** par article, famille ou client.
- **Tableau de bord** de l'activité.
- **Assistant IA** (activable) : questions en langage naturel (français, anglais, arabe) sur les données de tous les modules,
  en lecture seule, limitées aux droits et aux dépôts de l'utilisateur.
  - **Économe en jetons** : routage local par mots-clés, cache et questions apprises ; le modèle d'IA n'est appelé qu'en dernier recours
    pour choisir un outil et ne reçoit jamais les données de l'ERP.
  - Outils agrégés côté serveur (ventes, impayés, stock, trésorerie, RH, GMAO, immobilisations…), **points d'attention du jour**,
    questions de suite, bulle flottante sur tous les écrans.
  - **Immobilisations** : registre (valeur brute, amortissements, VNC par catégorie, biens non mis en service, totalement amortis),
    fiche d'un bien, dotations aux amortissements de la période.
  - **Parc automobile** : état de la flotte et fiche d'un véhicule par son immatriculation (kilométrage, conducteur, échéances,
    consommation), échéances à renouveler (assurances, vignettes, visites, fins de location, permis), carburant et anomalies,
    coût de possession et coût au km, sinistres, réservations à traiter.
  - **Ventes et stock** : commandes clients en cours (à livrer, livrées à facturer), bons de livraison non facturés, inventaires en
    comptage et écarts valorisés, demandes de transfert à traiter, articles inactifs et stock restant.
  - **Trésorerie et fiscalité** : ordres de paiement à payer, retenues à la source de la période et certificats non déclarés sur TEJ.
  - **Comptabilité générale** : pièces à comptabiliser et brouillards à valider, balance générale par classe, solde et mouvements
    d'un compte (« solde du compte comptable 512 »), comptes auxiliaires non soldés.
  - **BTP et référentiel** : situations de travaux à facturer, tiers bloqués et inactifs.
  - Exemples : « Quelle est la valeur nette des immobilisations ? », « fiche du véhicule 215 TU 4587 »,
    « Quelles assurances et vignettes sont à renouveler ? », « Consommation de carburant de ce mois », « تكلفة الأسطول ».
  - Fournisseurs : aucun (local seul), Anthropic, API compatible OpenAI, Ollama ; quotas, budget mensuel et statistiques.

### 5.20 Administration

- **Paramétrage** : société, TVA, retenues, régimes fiscaux, modes et conditions de paiement, banques, remises, familles, unités,
  formes juridiques, numérotation, timbre, traites, modules.
- **Pays, gouvernorats et villes** (Paramétrage › Vue d'ensemble › Général) : référentiel des adresses en trois colonnes
  (pays → gouvernorats → villes avec code postal), ajout, renommage, désactivation et suppression. Un renommage est reporté sur les
  fiches tiers ; un pays utilisé ne se supprime pas (il se désactive) ; un pays sans gouvernorat reste en saisie libre.
  Livré avec les 24 gouvernorats tunisiens et les 12 gouvernorats jordaniens et leurs villes.
- **Apparence** : thème (Classique, Premium, Minuit), nom, icône, page de connexion personnalisée.
- **Langues** : interface en français, anglais et arabe, choix mémorisé par navigateur ou `?langue=fr|en|ar` dans l'adresse ;
  impressions et messages du serveur traduits.

### 5.21 Ergonomie commune

- **Barre de filtres** en tête des listes (factures, bons de livraison, commandes, réceptions, factures fournisseurs, règlements,
  employés, tiers…) et des journaux : période, client ou fournisseur, n° de pièce, statut, montants et champs propres à chaque liste.
  Les filtres sont conservés dans l'adresse de la page (actualisation, lien partagé) et se réinitialisent en un clic.
- **Contrôles en direct** : les erreurs de format s'affichent sous le champ concerné, l'enregistrement indique quoi corriger et
  ouvre l'onglet en cause ; le serveur refait les mêmes contrôles.
- **Menus et boutons selon les droits** : une action non autorisée n'est pas proposée, et reste refusée par le serveur.

## 6. Utilisateurs, droits et profils types

- Chaque module a ses droits **Lire, Créer, Modifier** (valider, annuler, clôturer…) et **Supprimer**, contrôlés par le serveur
  à chaque appel ; menus et boutons masqués à l'écran selon les droits.
- Chaque utilisateur est limité à ses **dépôts affectés**. Les administrateurs ont tous les droits.
- Les **profils types** sont créés à l'installation ; une mise à jour qui ajoute un module leur donne ses droits par défaut
  sans toucher aux réglages de l'administrateur.

| Domaine | Profils types |
|---|---|
| Commercial et stock | Commercial · Magasinier · Consultation |
| Finance | Comptable · Trésorier · Responsable des immobilisations · Responsable analytique · Comptable analytique · Consultation analytique |
| RH | Responsable RH · Chef d'équipe (présence) |
| Production | Responsable production |
| Maintenance | Responsable maintenance (clôture des ordres) · Technicien de maintenance · Demandeur d'intervention |
| Parc automobile | Gestionnaire du parc automobile · Conducteur (réservation de véhicules) |
| Restauration | Responsable restauration · Service en salle · Cuisine · Caissier restauration |
| BTP | Responsable BTP · Conducteur de travaux · Chef de chantier |
| Contrats | Gestionnaire des contrats |

---

## 7. Sécurité

| Domaine | Mesure |
|---|---|
| **Authentification** | Cookie de session `HttpOnly`, `SameSite=Strict`, à expiration glissante ; mots de passe hachés |
| **Essais de mots de passe** | Après **5 échecs** sur un identifiant ou **50 échecs** depuis une même adresse IP, les connexions sont refusées pendant **15 minutes** (HTTP 429), même avec le bon mot de passe |
| **Sessions** | Un changement de mot de passe (par l'utilisateur, un administrateur ou le service RH) ou la désactivation du compte ferme toutes les sessions ouvertes |
| **Mot de passe initial** | Un mot de passe par défaut ou temporaire doit être changé : l'API reste fermée, sauf le changement de mot de passe |
| **Autorisations** | Droits Lire / Créer / Modifier / Supprimer par module, vérifiés par un filtre global à **chaque appel** de l'API ; périmètre limité aux dépôts et caisses de l'utilisateur |
| **Secrets** | Certificat de signature, mots de passe TTN / JoFotara, SMTP et clés d'IA chiffrés par ASP.NET Data Protection (clés dans le volume `dpkeys` ou le dossier `cles`) |
| **Assistant IA** | Lecture seule, limité aux droits et aux dépôts de l'utilisateur ; le modèle d'IA ne reçoit pas les données de l'ERP |
| **Exposition** | Mise en production derrière un proxy inverse HTTPS (§ 2.2, étape 5) |

Une vulnérabilité ? Écrivez à <bilel.dammak@gmail.com> plutôt que d'ouvrir un ticket public.

---

## 8. Reprise de données

Administration › Migration. Toutes les reprises sont **en lecture seule** sur la source et **relançables sans doublon**.

| Source | Contenu repris |
|---|---|
| **Fichiers Excel** | Modèle `.xlsx` (une feuille par type et une notice) : tiers, dépôts, familles, articles, stocks par lot, factures et règlements, factures fournisseurs, plan comptable, employés ; analyse avant import, mise à jour de l'existant en option |
| **Dolibarr** (v14 à v20, API REST) | Tiers, contacts, RIB, produits et services, entrepôts, stocks par lot et n° de série, factures et avoirs clients et fournisseurs, paiements |
| **Odoo** (v13 à v18, JSON-RPC) | Partenaires, entrepôts, articles et variantes, stocks, factures, avoirs, paiements rapprochés |
| **Sage 100** (SQL Server) | Tiers, RIB, contacts, dépôts, articles, stocks, lots / séries, factures, avoirs, règlements |
| **ASM** (SQL Server) | Clients, fournisseurs, stations → dépôts, familles, articles, stocks, factures clients et fournisseurs, tickets de caisse (voir `migration/asm/`) |

SQL Server 2008 à 2014 non mis à jour (TLS 1.0, erreur « error: 35 ») : décommentez `OPENSSL_CONF` dans `docker-compose.yml` le temps de la reprise.

---

## 9. Développement et architecture

### 9.1 Lancer en développement

```bash
docker compose up -d db                                   # PostgreSQL local
cd backend && dotnet run --project Erp.Api                # API sur http://localhost:5000
cd frontend && npm install && npm run dev                 # interface sur http://localhost:5173 (proxy /api)
dotnet run --project backend/Erp.Core.Checks              # contrôles de la logique métier
```

Chaîne de connexion : `ConnectionStrings:Erp` dans `backend/Erp.Api/appsettings.json` (ou variable `ConnectionStrings__Erp`).

### 9.2 Organisation du code

```
backend/
  Erp.Core/          Domaine et règles métier sans dépendance : calculs de documents, TVA, timbre, retenue,
                     MF / RIB / IBAN, montants en lettres, CMUP, FEFO / FIFO, TEIF, paie, amortissements,
                     indicateurs GMAO ; ressources de traduction de l'assistant
  Erp.Core.Checks/   Contrôles automatisés de la logique métier (et Erp.Analytique / Btp / Restauration.Checks)
  Erp.Api/           API REST : EF Core / PostgreSQL, services (StockService = moteur unique des mouvements),
                     contrôleurs, authentification par cookie, droits par module, périmètre par dépôt
  Erp.Signature/     Signature XAdES-B des factures électroniques
frontend/
  src/pages/         Écrans par module
  src/components/    Composants communs (sélecteurs, choix dans le stock, codes-barres, QR, pièces jointes…)
  src/print/         Impressions (documents, traites, étiquettes, bons)
  src/i18n/          Dictionnaires en.json et ar.json (clé = texte français)
installation/windows/  Paquet et scripts d'installation Windows
migration/         Requêtes et correspondances de reprise
teif/              Schémas TEIF / TEJ et outil de signature
docs/              Guides par module
```

### 9.3 Architecture

```mermaid
flowchart LR
    U[Navigateur<br/>React 19 · FR / EN / AR] -->|HTTPS · cookie de session| P[Proxy inverse<br/>Caddy / Nginx]
    P --> A[API ASP.NET Core 10]
    subgraph Serveur
      A --> F[Filtre de droits<br/>module · action · dépôt]
      F --> S[Services métier<br/>StockService · Paie · Comptabilité…]
      S --> C[Erp.Core<br/>règles sans dépendance]
      S --> D[(PostgreSQL 16)]
      S --> K[Data Protection<br/>secrets chiffrés]
    end
    S -.-> T[TTN El Fatoora / JoFotara]
    S -.-> X[Pointeuses · SMTP / SMS · Modbus / MQTT · IA]
```

- **Erp.Core** porte les calculs (documents, taxes, paie, amortissements, contrôles de format) sans dépendance technique, ce qui
  les rend testables isolément.
- **Erp.Api** expose une API REST ; chaque contrôleur déclare son module, et un filtre global déduit l'action (lecture, création,
  modification, suppression) avant tout traitement.
- Le **schéma de la base** suit le modèle EF Core et se met à niveau au démarrage (§ 3.4).

### 9.4 Conventions

- Branches : développement sur `main`, report sur `jordanie` par fusion (`git merge main`) en conservant les spécificités jordaniennes.
- Avant un envoi : `dotnet build`, `dotnet run --project backend/Erp.Core.Checks`, `npm run build` dans `frontend`.
- Toute évolution passe par une **pull request** : l'intégration continue doit être verte avant la fusion sur `main`, puis sur `jordanie`.
- Commits rédigés en français, à l'impératif ou au nominal (« Fiche tiers : statut exclusif »).
- Tout texte affiché est en français dans le code et traduit dans `frontend/src/i18n/en.json` et `ar.json`
  (ou `Erp.Core/Ressources/assistant-*.json` pour le serveur).

---

## 10. Qualité et tests

L'intégration continue ([`.github/workflows/ci.yml`](.github/workflows/ci.yml)) s'exécute à chaque pull request et à chaque envoi :

| Étape | Contenu |
|---|---|
| Compilation | Solution .NET et interface (`tsc` + Vite) |
| `Erp.Core.Checks` | Règles métier pures : calculs de documents, TVA, timbre, retenue, MF / RIB / IBAN, paie, amortissements… |
| `Erp.Restauration.Checks` | Tests d'intégration sur une base PostgreSQL éphémère : restauration et POS, sécurité de connexion, droits des profils, achats, inventaires, filtres des listes et journaux, salaires, fiche tiers, référentiel des adresses |
| `Erp.Btp.Checks` | Chantiers, marchés, situations de travaux, réceptions |
| `Erp.Analytique.Checks` | Axes, ventilations, journal et résultats analytiques |

Chaque nouvelle règle de gestion est livrée avec son test d'intégration.

---

## 11. Documentation complémentaire

| Document | Sujet |
|---|---|
| [docs/INSTALLATION_WINDOWS.md](docs/INSTALLATION_WINDOWS.md) | Installation, options et exploitation sur Windows |
| [docs/GMAO_SUPERVISION.md](docs/GMAO_SUPERVISION.md) | Supervision des équipements connectés |
| [docs/ANALYTIQUE.md](docs/ANALYTIQUE.md) · [API](docs/ANALYTIQUE_API.md) · [tests](docs/ANALYTIQUE_TESTS.md) | Comptabilité analytique |
| [docs/INSTALLATION_ANALYTIQUE.md](docs/INSTALLATION_ANALYTIQUE.md) | Mise en route de l'analytique |
| [docs/BTP.md](docs/BTP.md) · [tests](docs/BTP_TESTS.md) | BTP et chantiers |
| [docs/RESTAURATION.md](docs/RESTAURATION.md) · [tests](docs/RESTAURATION_TESTS.md) | Restauration, café et traiteur |
| [teif/README.md](teif/README.md) | Schémas et signature El Fatoora |

---

## 12. Auteur et licence

**Bilel Dammak** — conception et développement · EHR TECH
<bilel.dammak@gmail.com> · [github.com/dammbil](https://github.com/dammbil)

Logiciel propriétaire. © 2026 Bilel Dammak — EHR TECH. Tous droits réservés.
Toute reproduction, diffusion ou utilisation sans autorisation écrite de l'auteur est interdite.
