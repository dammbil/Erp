# ERP — Module Facturation

ERP de gestion commerciale pour la Tunisie. Premier module : **facturation**, entièrement paramétrable.

- **Backend** : ASP.NET Core 10 (API REST), Entity Framework Core, **PostgreSQL**
- **Frontend** : React 19 + TypeScript (Vite)
- **Déploiement** : Docker Compose (PostgreSQL + application sur le port 8090)

## Fonctionnalités

| Domaine | Contenu |
|---|---|
| **Tiers** | **Fiche unique** : un tiers est saisi une seule fois et cumule les rôles client, fournisseur, prospect · contrôle de doublon sur le matricule fiscal / CIN avec ajout du rôle sur la fiche existante · « Convertir en client », conversion automatique du prospect à sa première facture · rôle non retirable s'il a un historique · code unique ou par rôle (paramétrable) · création, modification, suppression (désactivation automatique s'il a des documents) · forme juridique, personne physique / morale · matricule fiscal contrôlé et normalisé (`1234567A/A/M/000`), CIN, passeport, carte de séjour · contacts · RIB 20 chiffres avec contrôle de clé, banque déduite du RIB, IBAN calculé · régime fiscal (assujetti, suspension, exonéré, export) · timbre · retenue à la source · remise habituelle · mode et condition de paiement · plafond d'encours, blocage · relevé de compte |
| **Articles** | Articles et prestations, familles (TVA par défaut), unités, prix HT/TTC · **prix et remises spécifiques par client** avec période de validité |
| **Documents** | Devis → bon de commande client → livraison → facture → avoir (la commande peut aussi être saisie sans devis ; livraisons partielles, reliquat, solde) · numérotation continue paramétrable · brouillon modifiable, document validé figé (instantané client) · duplication · transformation de devis · avoir sur facture et imputation |
| **Calculs** | Remise ligne, remise globale répartie par taux, **TVA par taux** (récapitulatif), **timbre fiscal**, exonérations selon le régime du client, arrondi au millime, **montant en lettres** |
| **Remises** | Remise client, prix spécifique, **règles de remise** (tous / client / famille / article, quantité minimale, période, priorité, cumulable ou non), plafonds paramétrables |
| **Encaissements** | Règlements multi-factures (répartition automatique ou manuelle) · **retenue à la source** (taux, seuil, base TTC/HT/TVA, n° de certificat) · état des retenues subies · encours et échéances |
| **Règlements clients** | Encaissement depuis la facture ou la liste · **chaque n° de pièce est cliquable** (liste des règlements, paiements de la facture) pour **modifier** le règlement (montant, mode, imputations, retenue — factures et caisse recalculées) ou le **supprimer** · verrouillé s'il est remis sur un bordereau ou s'il constate le paiement d'une traite |
| **Traites** | Encaissement en mode « traite » : **échéancier libre** (nombre de traites, première échéance, intervalle, puis date et montant de chaque traite modifiables, ajout / retrait), retenue à la source enregistrée en même temps · même échéancier depuis la facture (« Générer des traites ») · n° de traite cliquable : modification (montant, échéance, tiré, RIB…) ou **suppression** tant qu'elle n'est ni payée ni remise sur un bordereau · **impression sur la lettre de change normalisée** (formule pré-imprimée de la banque, 175 × 117 mm) : gabarit réglable champ par champ dans Paramétrage › Traites (glisser-déposer sur le scan de la formule, flèches au 0,1 mm, taille, gras, champs imprimés), RIB case par case, montant en chiffres et en lettres, case protestable, impression d'essai · ou traite complète avec cadre sur papier blanc · décalages X/Y par imprimante · suivi : émise, acceptée, remise à l'encaissement, payée (règlement créé automatiquement), impayée |
| **Impression** | Facture / devis / avoir A4 avec logo, mentions, RIB, récapitulatif TVA, net à payer après retenue · export PDF via le navigateur |
| **Facture électronique** | Génération du XML **TEIF** (El Fatoora / TTN) · validation par le XSD officiel · signature via l'outil du certificat ou import du XML signé · suivi du dépôt (référence TTN, accepté / rejeté) |
| **Articles** | Articles et prestations · code-barres, marque, réf. fournisseur · **familles arborescentes** (famille › sous-famille) avec valeurs par défaut · **variantes** générées par produit cartésien d'attributs libres (taille, couleur, pointure, contenance…) ; chaque variante est un article complet (stock, prix, code-barres) · propagation du modèle aux variantes |
| **Traçabilité** | Sans suivi, **par lot** (avec ou sans **date d'expiration**, date de fabrication, blocage/quarantaine) ou **par n° de série** · sorties FEFO ou FIFO · alerte péremption |
| **Dépôts** | Dépôts et **zones** · stock par article / dépôt / zone / lot · stock négatif autorisable par dépôt · **utilisateurs limités à leurs dépôts affectés** : ils ne voient que ces dépôts et les articles qui s'y trouvent (en stock ou référencés) |
| **Ventilation du stock** | Le stock ne bouge **qu'à la validation d'un document** : **bon de livraison** (sortie FEFO/FIFO ou lot/série choisis, depuis un devis ou en saisie libre), **bon de retour client** (réintégration, repris d'un BL), **bon de transfert** (inter-dépôts / inter-zones, lot, série et coût conservés), **correction de stock** (ajout ou diminution, **motif obligatoire**, option stock initial), **inventaire** (mouvements d'écart) et **réception fournisseur** · brouillons modifiables sans effet sur le stock · numérotation BL / BRC / BT / BCS · annulation d'un bon validé par contre-mouvements tracés · BL facturés seuls ou regroupés par client (la facture reprend le coût de sortie pour la marge et ne touche plus au stock) · impression BL chiffré ou non, bons de transfert et de correction |
| **Location** (activable) | Articles louables avec tarifs jour / semaine / mois et caution · dépôts de location · **contrat de location** (client, dates de début / fin prévue, lieu d'utilisation, périodicité de facturation mensuelle, hebdomadaire, quotidienne, fin de contrat ou manuelle, caution, conditions) · **bon de location** : le matériel passe du dépôt de location au dépôt technique « chez les clients » (toujours valorisé, lots et n° de série suivis) · articles **non récupérables** ajoutés au bon (sortis définitivement, facturés une fois) · **bon de retour** · **facturation par période date début → date fin** sur la présence réelle du matériel (dates des bons, prorata jour / semaine / mois calendaire, forfait, durée minimale), aperçu avant facture, facturation groupée des contrats échus · suivi prévu / sorti / retourné / chez le client · clôture et restitution de caution · impression du contrat et des bons |
| **Contrats** (activable) | Contrats **clients, fournisseurs et partenaires** numérotés (séquence CN) · **rédaction** à partir de **modèles** (prestation de services, maintenance, fourniture, abonnement, confidentialité, avenant) et d'une **bibliothèque de clauses types** (objet, documents contractuels, durée, prix, paiement, obligations, niveaux de service, garantie, confidentialité, données personnelles, responsabilité, force majeure, résiliation, cession, loi applicable et litiges, enregistrement, élection de domicile…) adaptées au **droit tunisien** (COC, LO 2004-63) ou **jordanien** (Code civil, loi 24/2023) selon le pays · **variables** `{{tiers.raison_sociale}}`, `{{contrat.montant_lettres}}`… fusionnées avec la société, le tiers et le contrat, blancs signalés avant signature · éditeur d'articles (ajout, retrait, ordre, article libre) et aperçu · cycle **brouillon → revue → approbation (par un autre utilisateur) → signature** : texte figé et versionné · **avenants** numérotés appliqués au contrat principal · durée, **tacite reconduction**, **préavis** et alertes · **échéances et obligations** à suivre · suspension, résiliation motivée, renouvellement, duplication · **facturation périodique** (factures brouillon, automatique en option) · pièces jointes · impression avec filigrane « PROJET », bloc des signatures et paraphes · profil type « Gestionnaire des contrats » · interrogeable par l'assistant IA |
| **Communication** (activable) | **Emails** par SMTP (STARTTLS 587, SSL 465 ou en clair, client intégré sans dépendance, copie cachée d'archivage, signature) et **SMS** par **SMS Gate** (application Android, mode cloud `api.sms-gate.app` ou serveur local du téléphone, choix de la carte SIM) ou par l'**API HTTP POST / GET** d'un opérateur (corps JSON ou formulaire avec `{{telephone}}`, `{{message}}`, `{{expediteur}}`, `{{cle}}`, en-têtes, texte de succès) · numéros normalisés au format international (indicatif 216 / 962), longueur et nombre de SMS (GSM 7 bits ou Unicode pour l'arabe) · bouton **Envoyer** sur les devis, commandes, factures, avoirs, livraisons, bons de commande et demandes de prix fournisseurs, contrats, règlements (remerciement) et fiches tiers (clients, fournisseurs, **prospects**) : destinataires du tiers et de ses contacts, détail de la pièce (lignes et totaux) dans l'email, pièces jointes · **modèles** avec variables en français, anglais et arabe (devis, facture, rappel de paiement, règlement reçu, livraison, bon de commande, demande de prix, prospection…) · **relances de paiement** groupées ou **automatiques** par paliers de retard (email, SMS ou les deux) · **journal** de tous les messages, renvoi des échecs, nouvel essai des messages en attente · **assistant IA** : « envoie un rappel de paiement par SMS à X » prépare le brouillon (tiers, pièce, modèle, rédaction par l'IA en option) que l'utilisateur relit puis envoie · secrets chiffrés, tests d'envoi depuis les réglages |
| **Langues** | Interface en **français, anglais et arabe** (droite à gauche), choix sur la page de connexion et dans le menu (mémorisé par navigateur, ou `?langue=en|ar|fr` dans l'adresse) · impressions et messages du serveur traduits · montants en toutes lettres en anglais et en arabe · dictionnaires `frontend/src/i18n/en.json` et `ar.json` (clé = texte français, `{0}` pour les parties variables) |
| **Demandes de transfert** | Articles & stock › Demandes de transfert : un dépôt demande de la marchandise à un autre (brouillon → envoyée) ; un utilisateur du dépôt sollicité (droit « modification ») accepte avec les quantités accordées — bon de transfert créé, validé tout de suite ou complété (lots / n° de série) — ou refuse avec un motif ; « transférée » à la validation du bon |
| **Achats** | Plusieurs fournisseurs par article (référence, prix, remise, délai, minimum) dont un favori · prix proposé dans les commandes et réceptions = dernier prix pratiqué par le fournisseur (facture, réception ou commande) · réception modifiable (annulation + nouvelle réception) ou annulable tant qu'elle n'est pas facturée |
| **Point de vente (POS)** (activable) | Ventes › Point de vente : écran plein écran en TTC · douchette (code-barres ou code, touche Entrée), recherche, tuiles par famille · panier avec quantités, remise (plafonnée), prix modifiable si autorisé, n° de série · client comptant ou fiche client · paiement multiple (espèces, carte, chèque…) avec boutons de billets et **rendu de monnaie** · validation en une transaction : sortie du stock du dépôt du POS (FEFO pour les lots), espèces dans la caisse du caissier · **reçu thermique 58 / 80 mm** paramétrable (logo, en-tête, pied, caissier, détail TVA, code-barres, exemplaires, impression automatique) · tickets : réimpression, annulation (retour en stock, retrait de caisse), **modification sans annulation** (privilège « modification » : le ticket garde son numéro, le stock n'est ajusté que de l'écart ; différence encaissée ou rendue dans la session POS encore ouverte, sinon par une caisse ouverte ; historique des modifications) · **facture d'un ticket** à la demande du client (client existant ou créé à la volée, depuis la liste des tickets ou juste après l'encaissement) : facture validée et réglée d'office, sans timbre, sans mouvement de stock, hors chiffre d'affaires et hors comptabilisation (déjà comptés par le point de vente) ; le ticket facturé ne se modifie plus · **rapport Z** (paiements, TVA, annulations, articles) |
| **Sessions de caisse POS** | Session individuelle ouverte au lancement du POS (fond de caisse, prélevé ou non sur une caisse) · clôture par comptage de chaque mode de paiement (espèces, chèques, cartes, tickets resto / cadeaux) avec écarts et rapport de session · remise à une caisse au choix, réceptionnée par son titulaire qui confirme les montants (refus motivé possible) : les espèces entrent alors dans la caisse · remises par ligne, sur une sélection de lignes ou globale (% ou montant) · modification (droit « modification ») et annulation (droit « suppression ») d'un ticket tant que sa session est ouverte |
| **Étiquettes articles** (activable) | Modèles paramétrables : planche A4 (colonnes, lignes, marges, espacements, case de départ) ou rouleau d'imprimante d'étiquettes · désignation, code, famille, prix TTC / HT, unité, société · Code 128, EAN-13 ou QR · impression depuis la liste des articles (sélection et quantités) ou depuis une réception (une étiquette par unité) |
| **Bordereaux de remise** (activables) | Chèques clients (règlements dont le mode est « chèque ») et traites émises / acceptées regroupés sur un bordereau numéroté vers un compte bancaire de la société · impression A4 avec montant en lettres · statut **préparé** (supprimable, numéro rendu s'il est le dernier) → **remis en banque** → **crédité** : on coche les chèques / traites crédités, les autres passent **impayés** (chèque : factures de nouveau dues, débit au relevé du client ; traite : impayée) et le compte bancaire n'est crédité que du montant reçu · **suivi des impayés** (Trésorerie › Chèques impayés / Traites impayées) : représentation (de nouveau disponible pour un bordereau, chèque réimputé) ou régularisation · comptabilisation : crédit en banque, impayé et représentation · un chèque ou une traite ne figure que sur un bordereau en cours |
| **Caisse** (activable) | Paramétrage › Paramètres généraux · caisses avec **titulaire** et **utilisateurs partagés** (Paramétrage › Caisses), solde d'ouverture, plafond d'encaisse · règlements clients et paiements fournisseurs en **espèces** passés dans la caisse choisie · entrées / sorties diverses (catégorie de charge) · **transferts** caisse → banque (versement, n° de bordereau), banque → caisse, caisse → caisse vers les **comptes bancaires de la société** · journal avec report et solde progressif · **clôture** avec billetage, écart passé automatiquement et verrouillage des mouvements arrêtés (contre-passation ensuite) · droits « caisse » par profil |
| **Fabrication** (activable) | Module « Production » à la manière d'Odoo MRP / Dolibarr MRP : **postes de travail** (coût horaire machine, coût horaire main-d'œuvre × opérateurs, capacité) · **nomenclatures** (composants = articles de base en stock avec % de perte, gamme opératoire : poste, préparation, temps, instructions ; frais fixes et unitaires ; coût prévu en direct) · **ordres de fabrication** : brouillon → confirmé → en cours → terminé, contrôle de disponibilité des composants, **pointage des temps** (chronomètre démarrer / arrêter par opérateur, saisie manuelle), **frais réels** (énergie, sous-traitance…), clôture avec quantité bonne, rebut, consommations réelles, lot / n° de série produits · **coût de revient réel** = matières au coût réel de sortie + temps réels × taux des postes + frais, divisé par la quantité bonne ; produit fini entré en stock à ce coût (CMUP), écart prévu / réel · charge des postes |
| **Ressources humaines** (activable) | **Fiche employeur** (CNSS, convention collective, inspection, médecine du travail, règles de présence et de congés) · **fiche employé** complète (identité, CIN, famille et ayants droit, coordonnées, contact d'urgence, emploi, service, fonction, catégorie / échelon, responsable, CNSS, RIB et paie, formation, santé, photo, pièces jointes) · **contrats** CDI, CDD, SIVP, Karama, stage, apprentissage, saisonnier, intérim, chantier, temps partiel : activation, renouvellement, avenant, rupture, alertes (fin de contrat, période d'essai, carte de séjour, visite médicale), impression · **horaires** (journée, coupé, matin / soir / nuit, tolérances) · **planning fixe** (semaine ou rotation 2×8, 3×8, 4/2…) et **dynamique** (grille au pinceau, application en masse) · **pointeuses** : ZKTeco et compatibles en **ADMS** (temps réel, envoi des employés, commandes), **Hikvision ISAPI** (collecte automatique, inscription des employés), **API générique** à jeton (toute marque, logiciel, mobile), **import** attlog / CSV · rattachement des codes inconnus, pointage manuel motivé, pointages ignorés · **présence** calculée par employé et par service (retards, départs anticipés, heures sup., nuit, incomplets, absences, congés, fériés), corrections, **validation journalière** et **clôture mensuelle**, export pour la paie · **congés et absences** : demandes, approbation avec contrôle du solde, calendrier, soldes (acquis mensuels, ajustements) · attestation et certificat de travail · **heures supplémentaires** saisies ou reprises de la présence, par catégorie (supplémentaires, complémentaires, repos hebdomadaire, férié, nuit) et majoration propre, **approbation** avant paie (option) · **sanctions disciplinaires** (avertissement, blâme, mise à pied conservatoire ou disciplinaire, mutation, rétrogradation, licenciement) : faits, convocation, entretien, décision, notification, annulation motivée, sanctions antérieures, convocation et lettre de notification imprimées · onglet Discipline de la fiche employé · **badges** des employés selon un modèle paramétrable (portrait ou paysage CR80, couleurs, photo, QR code ou code-barres, verso), planche A4 recto-verso ou imprimante à cartes · **espace employé** (« Mon espace », ordinateur ou mobile) : solde de congés, présence du mois, avances et prêts, demandes de congé et d'autorisation, demandes au service RH (attestations, avance, modification de données…), bulletins de paie validés, badge, changement de mot de passe ; accès créé depuis la fiche employé, demandes traitées dans RH › Demandes des employés |
| **Paie** (activable, nécessite Ressources humaines) | Paramètres LF 2026 modifiables : CNSS 9,18 % + 0,5 % / 16,57 % + 0,5 %, accident du travail, TFP, FOPROLOS, barème IRPP à 8 tranches, CSS 0,5 %, frais professionnels 10 % plafonnés à 2 000, déductions chef de famille / enfants / étudiants / handicapés / parents, SMIG 2026 · exonérations par type de contrat (SIVP, stage, Karama) · rubriques (primes, indemnités, avantages, retenues ; soumises ou non, proratisées, exceptionnelles) · éléments fixes et variables, avances et prêts retenus automatiquement · calcul depuis la présence (salaire mensuel, horaire, journalier ; absences, heures sup. 75 % / complémentaires 25 %, nuit), primes exceptionnelles sans annualisation · bulletins (validation, paiement, clôture), impression avec cumuls · livre de paie, déclaration CNSS trimestrielle, retenues à la source mensuelles, récapitulatif annuel et certificat de retenue, ordre de virement, exports CSV · **historique des salaires** daté (changement en cours d'année ou rétroactif : bulletins en brouillon recalculés, rappel automatique pour les mois validés, deux lignes de salaire si le changement tombe en cours de mois) · **cessions et saisies sur salaire** (cession volontaire, saisie-arrêt, opposition, pension alimentaire) : montant fixe ou % du net, total à retenir, quotité cessible paramétrable, pensions en premier et hors plafond, net minimum protégé, suspension, mainlevée, solde automatique, état des reversements par bénéficiaire · **prêts et avances** : échéancier, report d'échéance, remboursement anticipé hors paie · **mises à pied** sans salaire retenues sur les jours ouvrables (hors absences), remboursées en rappel si annulées après paie · heures sup. approuvées payées au taux de leur catégorie, alerte de plafond annuel · simulateur net ↔ brut (brut à proposer pour un net garanti, primes, prime exceptionnelle, indemnités non soumises, retenues, contrat, régime horaire, accident du travail, situation familiale) |
| **Comptes bancaires** | Comptes de la société avec **solde initial** et date, découvert autorisé · **écritures automatiques** : versement d'espèces (caisse → banque), retrait pour alimenter une caisse, remise de chèques ou de traites quand le bordereau est crédité (contre-passées si l'origine est annulée après pointage) · crédits et débits divers (frais, virements reçus…) · **relevé** avec report, solde progressif et **pointage** (solde comptable / solde pointé) · droits « banque » par profil |
| **Apparence** | Administration › Apparence : **thème** de l'interface (Classique vert, Premium clair ardoise, Minuit sombre) avec aperçu immédiat, nom de l'application, sous-titre, titre de l'onglet, **icône** (favicon et menu), couleur du menu · **page de connexion** : titre, message, coordonnées de la société à afficher (logo, adresse, téléphone, e-mail, site, MF, RC), fond en dégradé ou image, position de la carte, avec aperçu |
| **Reprise Dolibarr** | Administration › Vue d'ensemble › Migration (onglet Dolibarr) : lecture seule par l'API REST de Dolibarr (v14 à v20), sans aucune modification de schéma · tiers (codes, rôles, matricule fiscal, RC, adresses, contacts, RIB), produits et services (prix, TVA, code-barres, PMP, seuils, lots / séries), entrepôts → dépôts, stocks par dépôt, par lot (date limite) et par n° de série (bon de correction de l'écart : relançable sans doubler le stock), factures et avoirs (numéros, lignes, TVA, timbre, totaux d'origine, statuts) et paiements · relançable sans doublon (rapprochement par code, matricule fiscal et numéro) · suivi en direct et journal |
| **Reprise Odoo** | Onglet Odoo : API externe JSON-RPC (v13 à v18, Odoo Online ou sur site ; mot de passe ou clé API), lecture seule · partenaires (référence, TVA / registre → matricule fiscal, rôles client / fournisseur, contacts rattachés, comptes bancaires TN), entrepôts → dépôts, articles et variantes (prix, coût, code-barres, taxe de vente, suivi lot / série, services), stocks des emplacements internes par entrepôt, lot (expiration) et n° de série, factures et avoirs clients (lignes, taxes, remises, statuts, avoir ↔ facture d'origine) et paiements rapprochés (mode selon le journal) · même moteur et mêmes garanties que Dolibarr (relançable sans doublon) |
| **Reprise Sage 100** | Onglet Sage 100 : lecture seule de la base SQL Server de la société (Gestion commerciale i7, 100c, 100cloud ; utilisateur db_datareader conseillé) · tiers F_COMPTET (+ RIB F_BANQUET, contacts F_CONTACTT), dépôts F_DEPOT, articles F_ARTICLE (CMUP, TVA la plus utilisée, suivi lot / série), stocks F_ARTSTOCK et F_LOTSERIE, factures et avoirs F_DOCENTETE / F_DOCLIGNE (échéances F_DOCREGL, timbre), règlements F_CREGLEMENT / F_REGLECH · relançable sans doublon |
| **Reprise ASM** | Onglet ASM : lecture seule de la base SQL Server d'ASM (supérette, ex. `superette2026`) · clients et fournisseurs (code fournisseur préfixé F en cas de conflit, fusion par matricule fiscal), stations → dépôts, familles et sous-familles, articles (famille, marque, code-barres, prix TTC de l'unité de base ramené en HT, coût moyen, seuils, fournisseur principal), stocks calculés par station, factures et avoirs clients avec règlements, factures fournisseurs (factures de type fournisseur, bons d'entrée sur facture, avoirs) et tickets de caisse (lignes, paiements par mode, lecture mois par mois, historique sans mouvement de stock ni de caisse) · aperçu SQL et correspondances détaillées dans `migration/asm/` |
| **Utilisateurs et droits** | **Profils de droits** par module (21 modules : tiers, articles, devis, factures, livraisons, règlements, facture électronique, stock, inventaires, dépôts, commandes, réceptions, factures et paiements fournisseurs, TEJ, location, marges, paramétrage, utilisateurs, reprise…) avec **lecture, création, modification (valider, annuler, clôturer) et suppression** · profils types Commercial, Magasinier, Comptable, Consultation · administrateurs : tous les droits · contrôle côté serveur sur chaque appel (403) et, à l'écran, menus et boutons masqués selon les droits · changement de profil appliqué immédiatement · affectation des dépôts conservée |
| **Factures fournisseurs — charges** | **Frais généraux** : catégories de charges (loyer, STEG, SONEDE, télécom, carburant, honoraires…) sur les lignes sans article, **charges récurrentes** (mensuelle à annuelle, montant fixe ou variable) générant automatiquement les brouillons de factures, **analyse des charges** par catégorie et par mois · **pièces jointes** (scan PDF, images, XML, 10 Mo) · **échéancier** de paiement en plusieurs échéances, suivi réglé / reste / retard, écran échéancier fournisseurs (en retard, 7 j, 30 j) · **relevé fournisseur** avec solde progressif · **timbre fiscal en option** sur chaque facture (montant modifiable) avec valeur par défaut sur la fiche fournisseur |
| **Mouvements** | Journal complet (réception, vente, retour, transfert, ajustement, inventaire, stock initial) relié au bon d'origine |
| **Inventaire** | Par dépôt, par zone ou par famille (tournant) · photo du stock théorique · saisie du comptage, ajout de lots / séries trouvés · écarts valorisés · validation = mouvements d'écart |
| **Valorisation & prix** | **CMUP** recalculé à chaque entrée, coût réel du lot / de la série, dernier prix d'achat ou prix standard · prix de vente fixe, **coût + marge** ou **prix par lot** · prix plancher bloquant · coût de revient figé sur chaque ligne de facture |
| **Marges** | Marge théorique du catalogue (taux de marge, taux de marque, coefficient) · **marges réalisées** par article, famille ou client sur une période |
| **Achats** | **Seuils min/max** par article et par dépôt · **proposition de réapprovisionnement** (stock + commandes en cours ≤ min → commande jusqu'au max, colisage et quantité minimale) · **demandes de prix** fournisseurs (numérotées DP) transformables en **bons de commande**, eux-mêmes saisissables directement · génération des bons de commande par fournisseur · réceptions totales ou partielles (création des lots / séries, mise à jour des coûts), reliquats, solde |
| **Factures fournisseurs** | Facture créée depuis une ou plusieurs **réceptions non facturées** (rapprochement réception / facture) ou saisie libre (frais, prestations) · contrôle des doublons (n° fournisseur) · écart prix facturé / coût de réception qui **corrige le coût moyen** du stock restant (et le coût du lot) · avoirs fournisseurs et imputation · annulation libérant les réceptions |
| **Paiements & retenues** | Paiement multi-factures, **retenue à la source opérée** selon le taux du fournisseur (seuil sur le TTC de la facture, base TTC/HT/TVA, prorata en paiement partiel, dispense possible) · **certificat de retenue** numéroté, imprimé en 2 exemplaires · état mensuel par nature/taux pour la **déclaration**, export CSV · balance âgée des dettes fournisseurs |
| **Paramétrage** | Société, TVA, retenues, régimes fiscaux, modes et conditions de paiement, banques, règles de remise, familles, unités, formes juridiques, numérotation, timbre, traites, facture électronique |

## Restauration, café et traiteur (activable)

Module activable avec plan de salle par dépôt, carte reliée aux articles, commandes sur place et à emporter,
écran cuisine, événements traiteur et besoins prévisionnels en ingrédients. L'encaissement réutilise le POS
et les préparations réutilisent les nomenclatures et ordres de fabrication existants.

Voir le [guide d'activation et d'utilisation](docs/RESTAURATION.md) et les [contrôles automatisés](docs/RESTAURATION_TESTS.md).

## BTP et gestion de chantiers (activable)

Module activable avec dossiers de chantier par client et dépôt, lots et budgets HT, planning, avancement,
journal de terrain, dépenses et consommations de matériaux. Les matériaux passent par le moteur de stock
existant ; les devis, factures et commandes peuvent être rattachés au dossier. Un profil terrain permet
le suivi opérationnel sans accès aux données financières.

Voir le [guide d'activation et d'utilisation](docs/BTP.md) et les [contrôles automatisés](docs/BTP_TESTS.md).

## Comptabilité générale — Tunisie NC 01 / Jordanie IFRS (activable)

Module `comptabilite` (Administration › Modules › Comptabilité générale), API `api/comptabilite`.

- **Plan comptable selon le pays de la société** : système comptable des entreprises tunisien (NC 01, classes 1 à 7, rubriques du bilan et de l'état de résultat) ; plan IFRS jordanien bilingue (rubriques IAS 1). Un sous-compte créé reprend la nature et la rubrique de son parent.
- **Journaux** VT, AC, BQ, CA, PA, OD, AN ; **exercices** avec verrouillage mensuel et clôture (détermination du résultat vers 131/135 ou 35, à-nouveaux sur l'exercice suivant).
- **Écritures** en partie double : brouillard modifiable, validation (numéro définitif, séquence ECR), correction par contre-passation, lettrage des comptes de tiers.
- **Comptabilisation automatique**, une seule fois par pièce (clé de source) : factures et avoirs clients (411 / 707-705 / 43671 / 437), factures fournisseurs (607-606 ou compte de la catégorie de charge / 43666 / 6654 / 401), règlements (banque, caisse ou valeurs à l'encaissement, retenue subie 4341), paiements fournisseurs (retenue opérée 432), paie mensuelle (640, 647, 661 / 425, 45311, 432, 437, 421), point de vente par jour et dépôt.
- **États** : journal, grand livre, balance (par niveau), bilan, état de résultat, déclaration de TVA (Tunisie) ou de taxe générale sur les ventes (Jordanie) avec écriture de liquidation, export CSV des écritures.
- **Affectation des comptes** (Comptabilité › Affectation des comptes, ou onglet « Comptabilité » des fiches article, famille et tiers) : compte de vente et d'achat par article, sinon par famille (héritée par les sous-familles), sinon compte par défaut ; compte collectif propre au client / fournisseur (ex. 4111 clients étrangers ou sous-compte individuel 4110012) et **compte auxiliaire** (généré : préfixe + numéro, ou code du tiers). Affectation en masse des articles, génération des auxiliaires ou des sous-comptes individuels.
- **Comptes des référentiels**, choisis dans le plan comptable (liste par classe, filtrée par nature) : TVA collectée et déductible par taux, timbre fiscal (paramètres généraux), retenues subies et opérées par taux de retenue, compte de trésorerie par mode de paiement, compte de chaque caisse, compte des catégories de charges et des rubriques de paie (primes, avances). Vides : comptes des paramètres comptables. La déclaration et la liquidation de TVA reprennent tous les comptes de TVA.
- **Comptes auxiliaires** : balance auxiliaire clients / fournisseurs, grand livre auxiliaire par tiers avec lettrage, colonnes CompAuxNum / CompAuxLib dans l'export.
- Comptes de comptabilisation modifiables (Comptabilité › Plan, exercices, paramètres) ; profil type Comptable : lecture, saisie, validation et suppression du brouillard.

## Comptabilité analytique — Tunisie (activable)

Axes et centres par dépôt, comptes de charges et de produits de référence tunisienne, clés de ventilation,
journal avec validation et extourne, périodes clôturées, budgets et résultats par centre. Les imports reprennent
les factures/avoirs clients, les factures/avoirs fournisseurs entièrement hors stock et les consommations BTP
validées. Les totaux sont conservés au millime, avec droits par dépôt et contrôle des doublons par source/axe.

Le module fournit une analyse de gestion traçable ; les livres légaux, états financiers et déclarations
fiscales restent du ressort de la comptabilité générale.

Voir le [guide, le périmètre et les références tunisiennes](docs/ANALYTIQUE.md)
et les [contrôles automatisés](docs/ANALYTIQUE_TESTS.md).

## Démarrage avec Docker

```bash
git clone https://github.com/dammbil/erp.git && cd erp
cp .env.example .env      # adapter les mots de passe
docker compose up -d --build
```

Application : http://localhost:8090 — connexion avec `ERP_ADMIN_LOGIN` / `ERP_ADMIN_PASSWORD` (par défaut `admin` / `ChangeMe!2026`, à changer).

La base est créée et alimentée au premier démarrage (TVA 19/13/7/0 %, timbre 1 DT, modes de paiement, retenues, banques, formes juridiques…).
**Les taux de retenue et seuils fournis sont des exemples : vérifiez-les selon la loi de finances en vigueur.**

## Migration par fichiers Excel

Administration › Migration › **Fichiers Excel** : modèle `.xlsx` (une feuille par type de données et une notice), export des données
de l'ERP au même format, puis import après analyse (colonnes reconnues, obligatoires manquantes, valeurs invalides). Feuilles :
Tiers, Dépôts, Familles, Articles, Stocks (par lot), Factures + Lignes factures + Règlements, Factures fournisseurs + Lignes achats,
Plan comptable, Employés. Les en-têtes courants sont reconnus (« Réf », « PU HT », « MF », « Qté »…), dates et nombres au format
français ou Excel. L'import est relançable sans doublon (même code, même numéro), avec mise à jour de l'existant en option.

## Installation sur Windows (sans Docker)

Un paquet autonome installe l'ERP comme **service Windows** (démarrage automatique, redémarrage en cas d'arrêt) avec
PostgreSQL 16 (installé s'il est absent), une sauvegarde quotidienne et l'ouverture du port dans le pare-feu.

1. Récupérez `ERP-windows-x64-<version>.zip` (onglet *Releases* du dépôt, ou *Actions › Paquet Windows › Run workflow*),
   ou construisez-le : `installation/windows/construire-paquet.sh <version>` (SDK .NET 10 + Node 22).
2. Décompressez-le sur le serveur Windows et double-cliquez sur **`Installer.cmd`**.
3. Ouvrez http://localhost:8090 (les postes du réseau : `http://<serveur>:8090`).

Mise à jour : `Mettre-a-jour.cmd` de la nouvelle version (sauvegarde automatique avant). Sauvegarde immédiate :
`Sauvegarder.cmd`. Détails, options et dépannage : [docs/INSTALLATION_WINDOWS.md](docs/INSTALLATION_WINDOWS.md).

## Développement

```bash
# PostgreSQL local (ou : docker compose up -d db)
cd backend && dotnet run --project Erp.Api          # API sur http://localhost:5000
cd frontend && npm install && npm run dev           # interface sur http://localhost:5173 (proxy /api)
dotnet run --project backend/Erp.Core.Checks        # contrôles de la logique métier
```

Chaîne de connexion : `ConnectionStrings:Erp` dans `backend/Erp.Api/appsettings.json` (ou variable `ConnectionStrings__Erp`).

### Migrations EF Core

Les migrations se génèrent sans SDK .NET ni base, dans un conteneur : `./scripts/migration.sh NomDuChangement`
(fichiers dans `backend/Erp.Api/Data/Migrations`, à committer). L'application les applique au démarrage.

## Architecture

```
backend/
  Erp.Core/            Domaine et règles métier sans dépendance (calculs, TVA, timbre, retenue,
                       tarification, montant en lettres, MF/RIB/IBAN, générateur TEIF,
                       CMUP, FEFO/FIFO, marges, réapprovisionnement, variantes)
  Erp.Core.Checks/     Contrôles automatisés de la logique métier
  Erp.Api/             API REST : EF Core/PostgreSQL, services (StockService = moteur unique des mouvements),
                       contrôleurs, authentification par cookie, périmètre par dépôt (AccesDepots)
frontend/
  src/pages/           Écrans (tiers, articles, documents, règlements, traites, e-factures, paramétrage)
  src/print/           Impressions facture et traites
teif/                  Dossier pour le XSD officiel TEIF et l'outil de signature
```

## Facture électronique El Fatoora (activable)

Même logique que le module Dolibarr « Facture électronique » v1.0.1 (OxyPro Tunisie). Paramétrage › Paramètres généraux ›
« Activer la facture électronique » ; désactivé, aucun écran ni traitement El Fatoora n'apparaît.

| Réglage | Choix |
|---|---|
| Niveau | 1. XML TEIF seulement · 2. XML TEIF signé · 3. Signé et envoyé à TTN |
| Signature | certificat logiciel .p12 / .pfx sur le serveur (vérifié, stocké chiffré) · hors ERP (clé USB DigiGO / TunTrust, mobile) puis import du XML signé |
| Abonnement | pas encore abonné (envoi désactivé) · phase de test · production |
| Factures concernées | toutes · seulement les entreprises (client I-01) · à la demande ; traitement automatique à la validation |

- **TEIF 1.8.8** (`TeifBuilder`) : même structure et mêmes codes que le module (I-62/I-64, I-31/I-32, I-11/I-12 + référence I-89,
  I-114/I-116, I-121, moyens I-13x, PytFii I-142, remises I-151, I-183/I-171, I-176/I-182/I-181/I-180, timbre I-1601, TVA I-1602).
  Chaque XML est **validé contre le schéma TTN 1.8.8** embarqué (`Erp.Core/Teif/xsd`, licence MIT) ; une erreur de schéma bloque la génération.
  Identifiants client : matricule fiscal (I-01), CIN 8 chiffres (I-02), carte de séjour 9 chiffres (I-03), `I-04:identifiant` (étranger).
- **Signature XAdES-B** (`Erp.Signature`) identique au module : `SigFrs`, C14N exclusive, RSA-SHA256, référence `r-id-frs` avec les
  deux filtres XPath (hors `ds:Signature` et `RefTtnVal`), `SignedProperties`, `SigningCertificateV2` (SHA-1 + `IssuerSerialV2`),
  politique TTN `urn:2.16.788.1.2.1`, rôle du signataire. Vérifiée par l'outil indépendant **xmlsec1** (2/2 références ; modification détectée).
- **Import d'un XML signé** : signature, empreinte, n° de facture, total TTC et schéma « withSig » contrôlés (une facture ou un lot).
- **Web service El Fatoora** : `saveEfact` puis `consultEfact` par n° de facture (espace `http://services.elfatoura.tradenet.com.tn/`) ;
  référence TTN et CEV lus dans le bloc `RefTtnVal` du XML renvoyé ; rejets avec codes et messages (`listAcknowlegments`) ;
  relevé automatique des factures déposées ; bouton « Tester la connexion ». TTN n'accepte en général que l'IP déclarée à l'adhésion.
- **Suivi** : journal de chaque opération, onglet par facture (contrôles, actions, fichiers TEIF / signé / validé TTN, QR),
  page de suivi avec compteurs par état et actions par lot (traiter, générer, zip à signer, signer, envoyer, actualiser, import multiple).
- **QR code (CEV)** : image renvoyée par TTN ou QR généré à partir du CEV / de la référence, imprimé sur la facture (taille réglable).
- Comme dans le module, l'adresse du service, le message de dépôt et la forme du CEV sont **à confirmer en phase de test avec TTN** ;
  les réponses brutes sont conservées pour ce réglage.

## Certificats de retenue à la source — TEJ (activable)

Paramétrage › « Activer TEJ ». Les certificats émis aux paiements fournisseurs sont ventilés en opérations (une par facture et par taux de TVA :
HT, TVA, TTC, retenue, net servi). L'écran *Dépôts TEJ* génère le fichier XML du mois (`DeclarationsRS`, montants en millimes,
référence de certificat unique), contrôlé par `teif/TEJ.xsd`, puis suit le résultat du dépôt (accepté / rejeté, ré-export après correction).
Chaque taux de retenue doit porter son **code d'opération TEJ** (nomenclature du cahier des charges).
La structure suit les éléments publiés du cahier des charges : **validez-la avec le XSD officiel** avant le premier dépôt.

## Mise à jour d'une base existante (sans perte de données)

Au démarrage, `Data/MiseAJourBase.cs` choisit automatiquement :

| État de la base | Action |
|---|---|
| vide | création par les migrations |
| créée avant les migrations (`EnsureCreated`) | **rattrapage** : ajout des tables, colonnes, index et clés étrangères manquants, puis migrations marquées comme appliquées (ligne de base) |
| suivie par les migrations | application des migrations en attente |

Passage d'une base existante aux migrations (une seule fois) :

```bash
docker compose exec db pg_dump -U erp erp > sauvegarde-$(date +%F).sql   # sauvegarde
git pull
./scripts/migration.sh Initial            # génère la migration initiale
git add backend/Erp.Api/Data/Migrations && git commit -m "Migration initiale" && git push
docker compose up -d --build              # surtout PAS « down -v » : le volume garde les données
docker compose logs app | grep -i -E "rattrapage|migration"
```

Ensuite, à chaque changement du modèle : `./scripts/migration.sh NomDuChangement`, commit, `docker compose up -d --build`.
Le rattrapage ne fait qu'**ajouter** ; un renommage, un changement de type ou une suppression se fait dans une migration
(relisez le fichier généré : EF peut traduire un renommage par suppression + ajout).
Restauration : `docker compose exec -T db psql -U erp erp < sauvegarde-AAAA-MM-JJ.sql`.

## Prochains modules envisagés

Bons de livraison clients, retours fournisseurs, comptabilité générale (écritures automatiques), droits fins par rôle.

## Édition Jordanie (branche `jordanie`)

Cette branche adapte l'ERP à la réglementation jordanienne. La législation tunisienne reste disponible : il suffit de régler le pays « TN » sur la société et la législation « Tunisie » dans les paramètres de paie.

- **Paie** (`PaieJordanie`) :
  - Sécurité sociale (SSC) : 7,5 % pour le salarié et 14,25 % pour l'employeur, dans la limite du plafond mensuel de 3 733 JOD (2026).
  - Impôt sur le revenu (loi 38/2018) : barème de 5 à 30 %.
  - Exonérations annuelles : 9 000 JOD personnelle, 9 000 JOD pour les personnes à charge, et 3 000 JOD au plus sur justificatifs.
  - Contribution nationale : 1 % de la part du revenu imposable qui dépasse 200 000 JOD.
  - Salaire minimum : 290 JOD. Salaire journalier = salaire mensuel / 30.
  - Majorations : heures supplémentaires +25 %, jours de repos et fériés +50 %.
  - Rubriques de l'indemnité de vie chère et de l'indemnité de fin de service.
- **Facture électronique JoFotara** (`JoFotaraBuilder`, `JoFotaraService`, `/jofotara`) :
  - XML UBL 2.1 au profil `reporting:1.0` : factures (code 388) et avoirs (code 381).
  - Régimes 011/021 (revenu), 012/022 (ventes générales) et 013/023 (ventes spéciales).
  - Compteur ICV et UUID conservés pour tout renvoi.
  - Envoi en `POST` avec les en-têtes `Client-Id` et `Secret-Key`.
  - QR code imprimé sur les factures acceptées.
  - Une réponse non concluante laisse la pièce « à vérifier » : on la renvoie à l'identique ou on constate son acceptation sur le portail.
- **Taxe et référentiels** :
  - Taxe générale sur les ventes : 16 %, taux réduits, taux zéro (catégorie O) et exonéré (catégorie Z).
  - Retenues à la source : 5, 7 et 10 %.
  - Formes juridiques de la loi 22/1997, banques jordaniennes (code IBAN et BIC) et 12 gouvernorats (codes JO-xx).
  - Semaine de travail du dimanche au jeudi ; jours fériés fixes (les fêtes religieuses sont à ajouter chaque année).
  - Devise JOD (fils) et montants en lettres en français, anglais et arabe.
  - Pas de timbre fiscal.
- **Identifiants** : numéro fiscal (TIN) contrôlé (6 à 15 chiffres), numéro de taxe sur les ventes, numéro national de l'établissement, licence professionnelle, n° de chambre de commerce, numéro national (NIN) des personnes et IBAN JO à 30 caractères.

## Assistant IA (module activable)

Questions en langage naturel (français, anglais, arabe) sur les données de tous les modules, en lecture seule, limitées aux droits du profil et aux dépôts de l'utilisateur (Analyse › Assistant IA).

La réponse suit la langue de la question (écriture arabe, mots anglais ou français), sinon celle de l'interface : textes, titres, colonnes et suggestions du serveur sont traduits (`Erp.Core/Ressources/assistant-en.json`, `assistant-ar.json`, clé = texte français ou gabarit `{0}`), et le modèle d'IA reçoit la consigne de répondre dans cette langue. Un appel d'outil écrit en texte par certains modèles (Llama, Groq, Ollama) est reconnu et exécuté.

- **Trésorerie et tiers** : compte courant bancaire (solde, entrées / sorties, derniers mouvements, découvert, mouvements à pointer ; « compte courant BIAT »), état de caisse (solde par caisse, mouvements par nature, plafond, dernière clôture et écart), relevé du compte courant d'un client ou fournisseur (solde, échu, impayés), prévision de trésorerie à 30 jours, chèques impayés, échéances clients, TVA de la période, évolution du CA (période précédente et N-1), résultat comptable, points d'attention du jour.
- **Discussion** : la salutation présente les points d'attention du jour ; chaque réponse propose trois questions de suite cliquables ; « et le mois dernier ? » reprend la question précédente ; politesses, présentation, date et heure traitées localement.

- **Économe en jetons** : chaque question passe d'abord par le routage local (`AssistantRouteur` : mots-clés et périodes, sans IA), puis par le cache et les questions déjà apprises. Le LLM n'est appelé qu'en dernier recours, une seule fois, pour choisir l'outil ; il ne reçoit que la question et la liste des outils autorisés, jamais les données de l'ERP. La rédaction de la réponse par l'IA est facultative.
- **Outils** (`AssistantOutils`, 25 requêtes agrégées côté serveur) : CA, impayés, fiche tiers, dettes fournisseurs, achats, commandes, devis, alertes et valeur du stock, stock d'un article, meilleures ventes, marges, trésorerie, encaissements, POS, effectif, absences, présence, masse salariale, fabrication, location, restauration, chantiers BTP, analytique, facture électronique.
- **Conversation** : réponses locales aux salutations, remerciements et demandes d'aide ; questions de suite (« et le mois dernier ? », « et pour le client Atlas ») résolues localement en reprenant l'outil précédent ; les autres questions passent au modèle en mode chatbot (4 derniers échanges, choix d'outil automatique, compatible Groq).
- **36 intentions locales** : en plus des outils ci-dessus, listes et comptages des factures et avoirs, clients, fournisseurs, articles, employés, paiements fournisseurs, réceptions, mouvements de stock, lots à expiration, traites, contrats à échéance et résumé de l'activité.
- **Bulle flottante** sur tous les écrans (sauf point de vente et impressions), panneau de conversation, passage en plein écran ; la conversation est conservée en base par utilisateur (tous appareils) jusqu'à ce qu'il l'efface, et sert de contexte aux questions suivantes.
- **Réglages** (Administration › Modules › Assistant IA) : fournisseur (Aucun = local seul, Anthropic, API compatible OpenAI, Ollama local), modèle, adresse, clé chiffrée, jetons par appel, quota quotidien par utilisateur, budget mensuel, cache, apprentissage, rédaction par l'IA. Journal et statistiques mensuelles (part des questions résolues sans IA, jetons).
