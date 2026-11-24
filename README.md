# ERP — Module Facturation

ERP de gestion commerciale pour la Tunisie. Premier module : **facturation**, entièrement paramétrable.

- **Backend** : ASP.NET Core 10 (API REST), Entity Framework Core, **PostgreSQL**
- **Frontend** : React 19 + TypeScript (Vite)
- **Déploiement** : Docker Compose (PostgreSQL + application sur le port 8090)

## Fonctionnalités

| Domaine | Contenu |
|---|---|
| **Tiers** | Clients, fournisseurs, prospects (un tiers peut cumuler les rôles) · création, modification, suppression (désactivation automatique s'il a des documents) · forme juridique, personne physique / morale · matricule fiscal contrôlé et normalisé (`1234567A/A/M/000`), CIN, passeport, carte de séjour · contacts · RIB 20 chiffres avec contrôle de clé, banque déduite du RIB, IBAN calculé · régime fiscal (assujetti, suspension, exonéré, export) · timbre · retenue à la source · remise habituelle · mode et condition de paiement · plafond d'encours, blocage · relevé de compte |
| **Articles** | Articles et prestations, familles (TVA par défaut), unités, prix HT/TTC · **prix et remises spécifiques par client** avec période de validité |
| **Documents** | Devis → facture → avoir · numérotation continue paramétrable · brouillon modifiable, document validé figé (instantané client) · duplication · transformation de devis · avoir sur facture et imputation |
| **Calculs** | Remise ligne, remise globale répartie par taux, **TVA par taux** (récapitulatif), **timbre fiscal**, exonérations selon le régime du client, arrondi au millime, **montant en lettres** |
| **Remises** | Remise client, prix spécifique, **règles de remise** (tous / client / famille / article, quantité minimale, période, priorité, cumulable ou non), plafonds paramétrables |
| **Encaissements** | Règlements multi-factures (répartition automatique ou manuelle) · **retenue à la source** (taux, seuil, base TTC/HT/TVA, n° de certificat) · état des retenues subies · encours et échéances |
| **Traites** | Génération d'un échéancier de lettres de change depuis une facture · **impression** (cadre complet ou calage sur formules pré-imprimées avec décalages X/Y) · suivi : émise, acceptée, remise à l'encaissement, payée (règlement créé automatiquement), impayée |
| **Impression** | Facture / devis / avoir A4 avec logo, mentions, RIB, récapitulatif TVA, net à payer après retenue · export PDF via le navigateur |
| **Facture électronique** | Génération du XML **TEIF** (El Fatoora / TTN) · validation par le XSD officiel · signature via l'outil du certificat ou import du XML signé · suivi du dépôt (référence TTN, accepté / rejeté) |
| **Paramétrage** | Société, TVA, retenues, régimes fiscaux, modes et conditions de paiement, banques, règles de remise, familles, unités, formes juridiques, numérotation, timbre, traites, facture électronique |

## Démarrage avec Docker

```bash
git clone https://github.com/dammbil/erp.git && cd erp
cp .env.example .env      # adapter les mots de passe
docker compose up -d --build
```

Application : http://localhost:8090 — connexion avec `ERP_ADMIN_LOGIN` / `ERP_ADMIN_PASSWORD` (par défaut `admin` / `ChangeMe!2026`, à changer).

La base est créée et alimentée au premier démarrage (TVA 19/13/7/0 %, timbre 1 DT, modes de paiement, retenues, banques, formes juridiques…).
**Les taux de retenue et seuils fournis sont des exemples : vérifiez-les selon la loi de finances en vigueur.**

## Développement

```bash
# PostgreSQL local (ou : docker compose up -d db)
cd backend && dotnet run --project Erp.Api          # API sur http://localhost:5000
cd frontend && npm install && npm run dev           # interface sur http://localhost:5173 (proxy /api)
dotnet run --project backend/Erp.Core.Checks        # contrôles de la logique métier
```

Chaîne de connexion : `ConnectionStrings:Erp` dans `backend/Erp.Api/appsettings.json` (ou variable `ConnectionStrings__Erp`).

### Migrations EF Core

Au premier lancement, sans migration, le schéma est créé directement (`EnsureCreated`). Avant toute donnée de production,
passez aux migrations pour faire évoluer le schéma sans perte :

```bash
dotnet tool install --global dotnet-ef
cd backend && dotnet ef migrations add Initial --project Erp.Api
```

Dès qu'une migration existe, l'application l'applique automatiquement au démarrage.

## Architecture

```
backend/
  Erp.Core/            Domaine et règles métier sans dépendance (calculs, TVA, timbre, retenue,
                       tarification, montant en lettres, MF/RIB/IBAN, générateur TEIF)
  Erp.Core.Checks/     Contrôles automatisés de la logique métier
  Erp.Api/             API REST : EF Core/PostgreSQL, services, contrôleurs, authentification par cookie
frontend/
  src/pages/           Écrans (tiers, articles, documents, règlements, traites, e-factures, paramétrage)
  src/print/           Impressions facture et traites
teif/                  Dossier pour le XSD officiel TEIF et l'outil de signature
```

## Facture électronique (TEIF)

Le générateur produit la structure TEIF (en-tête émetteur/récepteur, `Bgm`, `Dtm`, partenaires, lignes, montants,
taxes dont timbre). Les codes (`I-01`, `I-11`, `I-1602`…) sont regroupés dans `TeifBuilder.Codes` :
**validez-les avec le guide et le XSD officiels TTN de votre version avant la mise en production**, en déposant
`TEIF.xsd` dans `teif/`. La signature XAdES nécessite votre certificat (ANCE / TTN) — voir `teif/README.md`.

## Prochains modules envisagés

Achats et factures fournisseurs (certificats de retenue émis), stock, bons de livraison, comptabilité, rôles utilisateurs.
