/* =====================================================================================================
   Modèle de migration ASM → ERP : aperçu des données reprises
   -----------------------------------------------------------------------------------------------------
   À exécuter dans SQL Server Management Studio sur la base ASM (ex. superette2026), AVANT la reprise :
   chaque requête montre, colonne par colonne, ce que la reprise (Paramétrage › Migration › ASM) va créer
   dans l'ERP. Lecture seule : aucune table ni vue n'est créée, rien n'est modifié dans ASM.
   La reprise elle-même est faite par l'ERP (SourceAsm.cs + MoteurReprise.cs), relançable sans doublon.
   ===================================================================================================== */
USE [superette2026];   -- remplacez par le nom de votre base ASM
GO

/* 0. Volumes et contrôles ----------------------------------------------------------------------------- */
SELECT 'Clients' AS Donnee, COUNT(*) AS Nombre FROM client
UNION ALL SELECT 'Fournisseurs', COUNT(*) FROM fournisseur
UNION ALL SELECT 'Stations (dépôts)', COUNT(*) FROM station
UNION ALL SELECT 'Familles', COUNT(*) FROM famille
UNION ALL SELECT 'Articles', COUNT(*) FROM article
UNION ALL SELECT 'Stock calculé (lignes)', COUNT(*) FROM StockCalculee
UNION ALL SELECT 'Factures (toutes)', COUNT(*) FROM facture
UNION ALL SELECT 'Avoirs clients', COUNT(*) FROM avoir_facture
UNION ALL SELECT 'Bons d''entrée', COUNT(*) FROM bon_entree
UNION ALL SELECT 'Avoirs fournisseurs', COUNT(*) FROM Avoir_Fournisseur
UNION ALL SELECT 'Tickets de caisse', COUNT(*) FROM Ticket
UNION ALL SELECT 'Lignes de ticket', COUNT(*) FROM LigneTicket;

-- Types de facture : ceux contenant « four », « frs » ou « achat » sont repris en factures fournisseurs
SELECT FACT_Type, COUNT(*) AS Nombre, MIN(FACT_Date) AS Du, MAX(FACT_Date) AS Au FROM facture GROUP BY FACT_Type;
-- Types de pièce des bons d'entrée : ceux contenant « fact » sont repris en factures fournisseurs
SELECT BON_ENT_TypePiece, COUNT(*) AS Nombre, SUM(BON_ENT_MntTTC) AS TotalTTC FROM bon_entree GROUP BY BON_ENT_TypePiece;
-- Codes communs à un client et à un fournisseur : le fournisseur reçoit le préfixe F dans l'ERP
SELECT c.CLI_Code, c.CLI_NomPren, f.FRS_Nomf FROM client c JOIN fournisseur f ON f.FRS_codef = c.CLI_Code;
-- Articles sans prix de vente TTC d'unité de base (prix repris depuis ART_PrixUnitaireHTVA)
SELECT a.ART_Code, a.ART_Designation, a.ART_PrixUnitaireHTVA, a.ART_TypePrixUnitaireHTVA FROM article a
WHERE NOT EXISTS (SELECT 1 FROM Unite_article u WHERE u.UNITE_ARTICLE_CodeArt = a.ART_Code AND u.UNITE_ARTICLE_PrixVenteTTC > 0);
-- Codes-barres en double (le second article est repris sans code-barres)
SELECT ART_CodeBar, COUNT(*) AS Nombre FROM article WHERE ART_CodeBar IS NOT NULL AND ART_CodeBar <> '' GROUP BY ART_CodeBar HAVING COUNT(*) > 1;

/* 1. Tiers ------------------------------------------------------------------------------------------- */
SELECT 'C:' + c.CLI_Code AS CleReprise, c.CLI_Code AS [Tier.Code], c.CLI_NomPren AS [Tier.RaisonSociale], 1 AS [Tier.EstClient], 0 AS [Tier.EstFournisseur],
       c.CLI_MatFisc AS [Tier.MatriculeFiscal], CASE WHEN ISNULL(c.CLI_MatFisc, '') = '' THEN c.Clt_CIN END AS [Tier.Identifiant (CIN)],
       c.CLI_Adresse AS [Tier.Adresse], c.CLI_CodePostale AS [Tier.CodePostal], c.CLI_Ville AS [Tier.Ville], c.CLI_Tel1 AS [Tier.Telephone], c.CLI_Tel2 AS [Tier.Mobile],
       c.CLI_mail AS [Tier.Email], c.CLI_Obs AS [Tier.Notes], c.CLI_Pers_Contact AS [Contact.Nom], c.CLI_PC_Tel1 AS [Contact.Telephone], c.CLI_PC_Email AS [Contact.Email],
       CASE WHEN LOWER(ISNULL(c.CLI_Etat, '')) LIKE '%bloq%' OR LOWER(ISNULL(c.CLI_Etat, '')) LIKE '%inact%' THEN 0 ELSE 1 END AS [Tier.Actif]
FROM client c
UNION ALL
SELECT 'F:' + f.FRS_codef,
       CASE WHEN EXISTS (SELECT 1 FROM client c WHERE c.CLI_Code = f.FRS_codef) THEN 'F' + f.FRS_codef ELSE f.FRS_codef END,
       f.FRS_Nomf, 0, 1, COALESCE(NULLIF(f.FRS_codeTVAf, ''), f.FRS_Identifiant), NULL, f.FRS_adrf, f.FRS_Codepf, f.FRS_villef, f.FRS_telf, f.FRS_Gsm,
       f.FRS_Mail, f.FRS_remarque, NULL, NULL, NULL, 1
FROM fournisseur f
ORDER BY 1;

/* 2. Dépôts (stations) et familles ------------------------------------------------------------------- */
SELECT s.STAT_Code AS [Depot.Code], s.STAT_Desg AS [Depot.Libelle], s.STAT_Adresse AS [Depot.Adresse], s.STAT_Etat AS [Etat ASM] FROM station s ORDER BY s.STAT_Code;
SELECT f.FAM_Code AS [Famille.Code], f.FAM_Lib AS [Famille.Libelle], NULLIF(f.FAMParent_Code, f.FAM_Code) AS [Famille.Parent (code)] FROM famille f ORDER BY f.FAM_Code;

/* 3. Articles ---------------------------------------------------------------------------------------- */
SELECT a.ART_Code AS [Article.Code], COALESCE(a.ART_Designation, a.ART_DesgCourte) AS [Article.Designation],
       CASE WHEN a.IsService = 1 OR a.Type_Produit LIKE 'serv%' THEN 'Prestation' ELSE 'Article' END AS [Article.Type],
       COALESCE(NULLIF(a.ART_CodeBar, ''), (SELECT TOP 1 b.Fils_CodeBar FROM article_code_bar b WHERE b.Parent_CodeBar = a.ART_Code)) AS [Article.CodeBarre],
       COALESCE(sf.FAM_Code, f.FAM_Code) AS [Article.Famille], m.MAR_Designation AS [Article.Marque], a.ART_TVA AS [TauxTva %],
       u.UNITE_ARTICLE_PrixVenteTTC AS [Prix vente TTC ASM],
       CAST(CASE WHEN u.UNITE_ARTICLE_PrixVenteTTC > 0 THEN u.UNITE_ARTICLE_PrixVenteTTC / (1 + a.ART_TVA / 100)
                 WHEN a.ART_TypePrixUnitaireHTVA LIKE '%TTC%' THEN a.ART_PrixUnitaireHTVA / (1 + a.ART_TVA / 100)
                 ELSE a.ART_PrixUnitaireHTVA END AS decimal(18, 3)) AS [Article.PrixVenteHt],
       a.ART_PrixUnitaireHT AS [Article.PrixAchatHt], COALESCE(NULLIF(a.CRPonderer, 0), a.ART_PrixUnitaireHT) AS [Article.CoutMoyen],
       a.ART_QTEmin AS [Article.StockMin], a.ART_QTEmax AS [Article.StockMax], COALESCE(a.ART_Fournisseur, af.ART_FOU_CodeFou) AS [Fournisseur principal (code ASM)],
       a.ART_CodeFrs AS [Article.ReferenceFournisseur], u.UNITE_ARTICLE_CodeUnite AS [Unité], CASE WHEN a.is_bloquer = 1 THEN 0 ELSE 1 END AS [Article.Actif]
FROM article a
LEFT JOIN famille f ON f.FAM_Code = a.ART_Famille
LEFT JOIN famille sf ON sf.FAM_Code = a.Art_SousFamille
LEFT JOIN marque m ON m.MAR_Code = a.ART_Marque
OUTER APPLY (SELECT TOP 1 * FROM Unite_article x WHERE x.UNITE_ARTICLE_CodeArt = a.ART_Code ORDER BY x.UNITE_ARTICLE_IsUnitaire DESC) u
OUTER APPLY (SELECT TOP 1 * FROM article_fournisseur y WHERE y.ART_FOU_CodeArt = a.ART_Code) af
ORDER BY a.ART_Code;

/* 4. Stocks par dépôt (ramenés à l'identique dans l'ERP par un bon de correction par dépôt) ------------ */
SELECT s.CodeStation AS [Depot.Code], s.CodeArticle AS [Article.Code], SUM(s.QteStkCal) AS [Quantite]
FROM StockCalculee s GROUP BY s.CodeStation, s.CodeArticle HAVING SUM(s.QteStkCal) <> 0 ORDER BY 1, 2;

/* 5. Factures clients et avoirs ---------------------------------------------------------------------- */
SELECT CASE WHEN F.FACT_Num LIKE '%' + F.FACT_Exerc + '%' THEN F.FACT_Num ELSE F.FACT_Num + '/' + F.FACT_Exerc END AS [Document.Numero],
       'Facture' AS [Document.Type], F.FACT_Date AS [Document.Date],
       CASE WHEN EXISTS (SELECT 1 FROM client c WHERE c.CLI_Code = F.FACT_CodeClient) THEN F.FACT_CodeClient ELSE 'ASM-DIVERS' END AS [Tier.Code],
       COALESCE(NULLIF(F.FACT_MntNetHT, 0), F.FACT_MntHT) AS [Document.TotalHt],
       F.FACT_MntTTC - COALESCE(NULLIF(F.FACT_MntNetHT, 0), F.FACT_MntHT) - ISNULL(F.FACT_Timbre, 0) AS [Document.TotalTva (FODEC et DC compris)],
       F.FACT_Timbre AS [Document.MontantTimbre], F.FACT_MntTTC AS [Document.TotalTtc],
       CASE WHEN F.FACT_Etat LIKE '%annul%' THEN 'Annule' WHEN F.FACT_Regler = 1 THEN 'Paye' ELSE 'Valide' END AS [Document.Statut]
FROM facture F
WHERE NOT (ISNULL(F.FACT_Type, '') LIKE '%four%' OR ISNULL(F.FACT_Type, '') LIKE '%frs%' OR ISNULL(F.FACT_Type, '') LIKE '%achat%')
UNION ALL
SELECT 'AV-' + CASE WHEN A.AVFACT_Numero LIKE '%' + A.AVFACT_Exercice + '%' THEN A.AVFACT_Numero ELSE A.AVFACT_Numero + '/' + A.AVFACT_Exercice END,
       'Avoir', A.AVFACT_Date,
       CASE WHEN EXISTS (SELECT 1 FROM client c WHERE c.CLI_Code = A.AVFACT_CodeClient) THEN A.AVFACT_CodeClient ELSE 'ASM-DIVERS' END,
       ABS(COALESCE(NULLIF(A.AVFACT_MntNetHT, 0), A.AVFACT_MntHt)), NULL, A.AVFACT_Timbre, ABS(A.AVFACT_MntTTC),
       CASE WHEN A.AVFACT_Etat LIKE '%annul%' THEN 'Annule' ELSE 'Valide' END
FROM avoir_facture A
ORDER BY 3, 1;

-- Lignes des factures clients
SELECT L.LG_FACT_NumFact AS [Facture], L.LG_FACT_Exerc AS [Exercice], L.LG_FACT_CodeLigne AS [LigneDocument.CodeArticle], L.LG_FACT_DesgLigne AS [LigneDocument.Designation],
       L.LG_FACT_Qte AS [Quantite], L.LG_FACT_PUHT AS [PrixUnitaireHt], L.LG_FACT_TauxRemise AS [RemisePct], L.LG_FACT_TauxTva AS [TauxTva],
       L.LG_FACT_MntNetHt AS [MontantHt], L.LG_FACT_MntTva AS [MontantTva], L.LG_FACT_MntTTC AS [MontantTtc]
FROM ligne_facture L ORDER BY L.LG_FACT_NumFact, L.LG_FACT_Exerc, L.LG_FACT_NumOrdre;

-- Règlements clients imputés sur les factures (numéro ERP : ASM-<REG_Code>)
SELECT 'ASM-' + R.REG_Code AS [Reglement.Numero], R.REG_DateReg AS [Reglement.Date], R.REG_ModeReg AS [Mode ASM], P.REGP_NumPiece AS [Facture], P.REGP_Montant AS [Imputation.Montant]
FROM ReglementPiece P JOIN Reglement R ON R.REG_Code = P.REGP_NumReg
WHERE ISNULL(R.REG_Fournisseur, '') = '' AND ISNULL(R.REG_Etat, '') NOT LIKE '%annul%'
ORDER BY R.REG_DateReg;

/* 6. Factures et avoirs fournisseurs ----------------------------------------------------------------- */
SELECT 'ASM-FF-' + F.FACT_Num + '/' + F.FACT_Exerc AS [FactureAchat.Numero], COALESCE(F.FACT_FactFournisseur, F.FACT_Num) AS [FactureAchat.NumeroFournisseur],
       F.FACT_CodeClient AS [Fournisseur (code ASM)], F.FACT_Date AS [Date], F.FACT_MntTTC AS [TotalTtc], F.FACT_Regler AS [Réglée], 'facture' AS [Origine ASM]
FROM facture F WHERE F.FACT_Type LIKE '%four%' OR F.FACT_Type LIKE '%frs%' OR F.FACT_Type LIKE '%achat%'
UNION ALL
SELECT 'ASM-BE-' + B.BON_ENT_Num + '/' + B.BON_ENT_Exer, COALESCE(B.BON_ENT_NumPiece, B.BON_ENT_Num), B.BON_ENT_CodeFrs, B.BON_ENT_Date, B.BON_ENT_MntTTC, B.BON_ENT_Regler, 'bon_entree'
FROM bon_entree B
WHERE B.BON_ENT_TypePiece LIKE '%fact%'
  AND NOT EXISTS (SELECT 1 FROM ligne_facture L JOIN facture F ON F.FACT_Num = L.LG_FACT_NumFact AND F.FACT_Exerc = L.LG_FACT_Exerc
                  WHERE L.LG_FACT_BE = B.BON_ENT_Num AND (F.FACT_Type LIKE '%four%' OR F.FACT_Type LIKE '%frs%' OR F.FACT_Type LIKE '%achat%'))
UNION ALL
SELECT 'ASM-AF-' + V.AVFACT_Numero, V.AVFACT_Numero, V.AVFACT_CodeClient, V.AVFACT_Date, ABS(V.AVFACT_MntTTC), V.AVACT_Regler, 'Avoir_Fournisseur'
FROM Avoir_Fournisseur V
ORDER BY 4;

/* 7. Tickets de caisse (historique : sans mouvement de stock ni de caisse dans l'ERP) ------------------ */
SELECT 'ASM-' + T.TIK_IdCarnet + '-' + T.TIK_Exerc + '-' + CAST(T.TIK_NumTicket AS varchar(30)) AS [TicketPos.Numero], T.TIK_DateHeureTicket AS [DateHeure],
       T.TIK_station AS [Depot.Code], T.TIK_CodClt AS [Client], T.TIK_MtHT AS [TotalHt], T.TIK_MtTVA AS [TotalTva], T.TIK_MtRemise AS [TotalRemise], T.TIK_MtTTC AS [TotalTtc],
       T.TIK_Annuler AS [Annulé], T.TIK_user AS [Utilisateur]
FROM Ticket T ORDER BY T.TIK_DateHeureTicket;

-- Paiements des tickets par mode (code de mode ERP entre crochets)
SELECT R.REGC_IdCarnet, R.REGC_Exercice, R.REGC_NumTicket,
       R.REGC_MntEspece AS [ESP], R.REGC_MntCarteBancaire AS [CB], R.[REGC_MntChéque] AS [CHQ], ISNULL(R.REGC_MntTraite, 0) + ISNULL(R.REGC_MntTraite2, 0) AS [TRA],
       R.REGC_MntBonAchat AS [BA], R.REGC_MntCarte_prepayee AS [CPP], R.REGC_Mnt_PointMerci AS [FID], R.REGC_MntFlouci AS [FLOUCI], R.REGC_MntD17 AS [D17], R.REGC_MntVoucher AS [VOUCHER]
FROM ReglementCaisse R WHERE ISNULL(R.REGC_Etat, '') NOT LIKE '%annul%';

-- Contrôle : CA des tickets par mois (à comparer avec l'ERP après reprise, Ventes › Point de vente)
SELECT YEAR(TIK_DateHeureTicket) AS Annee, MONTH(TIK_DateHeureTicket) AS Mois, COUNT(*) AS Tickets, SUM(TIK_MtTTC) AS TotalTTC
FROM Ticket WHERE ISNULL(TIK_Annuler, 0) = 0 GROUP BY YEAR(TIK_DateHeureTicket), MONTH(TIK_DateHeureTicket) ORDER BY 1, 2;
