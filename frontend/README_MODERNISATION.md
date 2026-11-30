# Frontend ERP — interface modernisée

Version de livraison : 30 novembre 2026.

Ce dossier contient le frontend React/TypeScript complet issu de l’archive fournie, avec une refonte de l’interface. Il se connecte au backend existant par les mêmes URL `/api`. Le nom du logiciel, le logo, les coordonnées et les préférences d’apparence continuent de provenir de la configuration de l’application.

## Ce qui change

### Navigation

- Menu latéral unique, bleu nuit dans le thème Classique, avec groupes de modules et sous-menus.
- Mode compact sur ordinateur et menu en tiroir sur mobile.
- En-tête avec contexte de navigation, langue et utilisateur connecté.
- Recherche locale des pages par nom de module ou d’écran, accessible avec `Ctrl+K` ou `Cmd+K`, les flèches et Entrée. Échap ferme la recherche.
- Résultats limités aux pages autorisées pour le profil, en tenant compte des modules activés.
- Accès direct à l’apparence depuis le menu Administration.

### Tableau de bord

- Quatre indicateurs principaux : CA HT du mois, CA HT annuel, encours clients TTC et montant échu.
- Graphique mensuel alimenté par `/api/dashboard`, avec distinction des montants négatifs et tableau détaillé accessible.
- Zone « À surveiller » : factures échues, lots à expirer et réceptions à facturer.
- Indicateurs opérationnels conservés : traites, dettes fournisseurs, brouillons/devis, commandes en attente et accès aux alertes de stock.
- Liste des factures à encaisser, bouton d’actualisation, états de chargement, d’erreur et de liste vide.

### Connexion et composants communs

- Page de connexion redessinée, avec maintien du fond, de la position et des informations personnalisables.
- Affichage/masquage du mot de passe, saisie assistée par le navigateur, champs requis, indicateur d’attente et prévention des soumissions simultanées.
- Boutons, filtres, tableaux, formulaires, onglets, cartes et fenêtres modales harmonisés.
- Défilement horizontal local des tableaux sur petit écran.
- Thèmes Classique, Premium et Minuit conservés ; palette du thème Classique modernisée.
- Français, anglais et arabe, avec prise en charge du sens de lecture de droite à gauche. 72 libellés ajoutés dans chacun des dictionnaires anglais et arabe.

Les données du tableau de bord proviennent toujours de votre API. Aucun jeu de démonstration ni compte fictif n’est intégré à l’application livrée.

## Contenu de la livraison

- `src/` : toutes les sources du frontend.
- `dist/` : version de production compilée.
- `package.json` et `package-lock.json` : dépendances inchangées.
- `vite.config.ts` et `tsconfig.json` : configuration existante.
- Cette notice.

Les dossiers `node_modules`, les caches, les scripts de tests locaux et leurs réponses API simulées ne sont pas inclus.

## Installation dans votre projet

1. Conservez une copie de votre dossier `frontend` actuel, particulièrement si vous l’avez modifié depuis l’archive transmise.
2. Remplacez ce dossier par le dossier `frontend` de cette livraison, ou reportez les fichiers modifiés listés ci-dessous si d’autres travaux ont été réalisés entre-temps.
3. Dans un terminal ouvert à la racine de ce dossier, installez les dépendances exactes :

```bash
npm ci
```

4. Pour travailler en développement :

```bash
npm run dev
```

Vite utilise le port `5173`. Son proxy transmet les appels `/api` à `http://localhost:5000`, comme dans le projet d’origine. Le backend doit être démarré séparément.

Pour utiliser un autre backend en développement, définissez `API_URL` avant de démarrer Vite.

**Ubuntu / Bash :**

```bash
API_URL=http://adresse-du-backend:5000 npm run dev
```

**Windows / PowerShell :**

```powershell
$env:API_URL = "http://adresse-du-backend:5000"
npm run dev
```

`API_URL` règle le proxy du serveur de développement Vite. Les fichiers compilés continuent d’appeler `/api` sur le même domaine que l’interface.

## Production

Pour recréer les fichiers statiques :

```bash
npm run build
```

La commande vérifie TypeScript puis génère `dist/`. Le dossier `dist` de l’archive correspond déjà à la compilation des sources livrées.

Publiez le contenu de `dist/` à l’emplacement prévu pour le frontend de votre installation, en conservant :

- le proxy `/api` vers votre backend ;
- la redirection des routes de l’application vers `index.html` pour React Router ;
- votre configuration HTTPS et de session existante.

Si votre projet est déployé par Docker, reconstruisez le service frontend avec votre procédure habituelle. Le fichier Docker Compose et le backend ne figuraient pas dans l’archive ; leurs noms de services et leur configuration ne sont donc pas présumés ici.

Ne lancez pas `index.html` par un double-clic sur le fichier : l’authentification et les appels API nécessitent un serveur HTTP et votre backend.

## Personnaliser le rendu

Dans **Administration → Apparence**, vous pouvez toujours ajuster le thème, le nom de l’application, son icône, la couleur du menu et la page de connexion. Ces préférences sont enregistrées par les mécanismes existants.

Pour adapter le design dans le code :

| Fichier | Rôle |
| --- | --- |
| `src/modern.css` | Palette, navigation, en-tête et composants communs |
| `src/dashboard.css` | Présentation du tableau de bord |
| `src/login.css` | Présentation de la connexion et de son aperçu |
| `src/components/NavigationSearch.tsx` | Recherche des pages et navigation au clavier |

Les feuilles historiques `styles.css`, `themes.css` et les gabarits `src/print/` sont conservés. `modern.css` est importé après les styles communs et les thèmes.

## Fichiers modifiés et ajoutés

Fichiers modifiés :

- `src/App.tsx`
- `src/components/Icone.tsx`
- `src/main.tsx`
- `src/pages/Dashboard.tsx`
- `src/pages/Login.tsx`
- `src/pages/Parametrage.tsx` — aperçu des thèmes
- `src/i18n/en.json`
- `src/i18n/ar.json`

Fichiers ajoutés :

- `src/components/NavigationSearch.tsx`
- `src/modern.css`
- `src/dashboard.css`
- `src/login.css`
- `README_MODERNISATION.md`

## Vérifications et périmètre

La livraison a été compilée avec Node.js `24.22.3` et npm `11.19.1`. La vérification TypeScript et la compilation Vite réussissent.

La comparaison avec l’archive d’origine confirme la conservation des 128 routes React et de leurs écrans. Aucun fichier original n’a été supprimé. Les contrats d’authentification, le client API, les règles de droits, les dépendances et les gabarits d’impression d’origine ont été conservés.

Les essais dans Chromium avec des réponses API simulées couvrent les écrans de connexion et de tableau de bord, des listes métier, les tailles d’écran mobile et bureau, le thème sombre, l’arabe, les états vides/erreur et les profils limités. Ils servent à valider l’interface indépendamment du backend.

Le backend réel n’était pas fourni. Les opérations métier de bout en bout, notamment création/validation de pièces, périphériques, impressions et échanges externes, restent à vérifier dans votre environnement avec vos données.

Vite signale encore la taille du bundle JavaScript global. Cet avertissement existait dans le projet initial et ne bloque pas la compilation. Cette livraison se concentre sur l’interface ; les modules métier restent regroupés comme auparavant.
