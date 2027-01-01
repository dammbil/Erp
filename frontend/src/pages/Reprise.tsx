import { useEffect, useState } from "react";
import { api } from "../api";
import { Erreur, Field, Info, Options, PageHeader, action, bind, useListes } from "../ui";

type Source = "excel" | "dolibarr" | "odoo" | "sage" | "asm";
const SOURCES: { code: Source; nom: string; resume: string }[] = [
  { code: "excel", nom: "Fichiers Excel", resume: "Import et export par classeur Excel (.xlsx)" },
  { code: "dolibarr", nom: "Dolibarr", resume: "API REST (clé API d'un utilisateur)" },
  { code: "odoo", nom: "Odoo", resume: "API JSON-RPC (v13 à v18, en ligne ou sur site)" },
  { code: "sage", nom: "Sage 100", resume: "Base SQL Server de la société (Gestion commerciale i7, 100c, 100cloud)" },
  { code: "asm", nom: "ASM", resume: "Base SQL Server d'ASM (gestion commerciale et caisse de supérette)" },
];

/** Paramétrage › Migration : import / export Excel et reprise des données de Dolibarr, Odoo, Sage 100 ou ASM, relançable sans doublon. */
export default function Reprise() {
  const [source, setSource] = useState<Source>(() => (new URLSearchParams(window.location.search).get("source") as Source) || "excel");
  return (
    <>
      <PageHeader titre="Migration — import, export et reprise des données" />
      <div className="onglets">
        {SOURCES.map((x) => (
          <button key={x.code} className={source === x.code ? "actif" : ""} onClick={() => setSource(x.code)} title={x.resume}>{x.nom}</button>
        ))}
      </div>
      {source === "excel" ? <RepriseExcel /> : source === "dolibarr" ? <RepriseDolibarr /> : <RepriseExterne key={source} source={source} />}
    </>
  );
}

/** Choix des données à reprendre (communs aux trois sources). */
function ChoixDonnees({ p, setP, l, source }: { p: any; setP: (x: any) => void; l: any; source: string }) {
  const b = bind(p, setP);
  return (
    <>
      <div className="field large checks" style={{ flexDirection: "column", alignItems: "flex-start", gap: 6 }}>
        <span>Données à reprendre</span>
        <label><input {...b.check("tiers")} /> Tiers (clients, fournisseurs{source === "odoo" || source === "dolibarr" ? ", prospects" : ""}) avec contacts et RIB</label>
        {source === "asm" && <label><input {...b.check("familles")} /> Familles et sous-familles d'articles</label>}
        <label><input {...b.check("articles")} /> Articles et prestations{source === "asm" ? " (famille, marque, code-barres, prix, seuils, fournisseur principal)" : ""}</label>
        <label><input {...b.check("depots")} /> {source === "sage" ? "Dépôts" : source === "asm" ? "Stations (dépôts)" : "Entrepôts (dépôts)"}</label>
        <label><input {...b.check("stocks")} /> {source === "asm" ? "Stocks par dépôt (stock calculé par station)" : "Stocks par dépôt, lots et n° de série"}</label>
        <label><input {...b.check("factures")} /> Factures et avoirs clients</label>
        <label><input {...b.check("paiements")} disabled={!p.factures} /> Paiements des factures</label>
        {source === "asm" && <>
          <label><input {...b.check("facturesAchat")} /> Factures et avoirs fournisseurs (factures, bons d'entrée sur facture)</label>
          <label><input {...b.check("tickets")} /> Tickets de caisse (lignes et règlements par mode)</label>
        </>}
        <label><input {...b.check("mettreAJour")} /> Mettre à jour les tiers et articles déjà présents</label>
      </div>
      {p.stocks && <Field label="Dépôt de repli" aide="Pour un stock dont le dépôt n'est pas repris"><select {...b.select("depotId")}><Options items={l?.depots} vide="(dépôt par défaut)" /></select></Field>}
      {(p.factures || p.facturesAchat) && <Field label="Factures à partir du" aide="Vide = toutes"><input type="date" value={p.facturesDepuis ?? ""} onChange={(e) => setP({ ...p, facturesDepuis: e.target.value || null })} /></Field>}
      {p.tickets && <Field label="Tickets à partir du" aide="Vide = tous (peut être long : plusieurs centaines de milliers de tickets)"><input type="date" value={p.ticketsDepuis ?? ""} onChange={(e) => setP({ ...p, ticketsDepuis: e.target.value || null })} /></Field>}
    </>
  );
}

/** Avancement de la reprise en cours ou de la dernière (une seule reprise à la fois, toutes sources confondues). */
function useEtatReprise() {
  const [etat, setEtat] = useState<any>(null);
  useEffect(() => {
    let actif = true;
    const lire = () => api.get("/reprise/etat").then((e) => { if (actif) setEtat(e); }).catch(() => {});
    lire();
    const h = setInterval(lire, 2000);
    return () => { actif = false; clearInterval(h); };
  }, []);
  return etat;
}

function Avancement({ etat }: { etat: any }) {
  if (!etat || !(etat.enCours || etat.debut)) return null;
  return (
    <div className="carte">
      <h2>{etat.enCours ? `En cours — ${etat.etape}` : etat.erreur ? "Reprise interrompue" : "Dernière reprise terminée"}</h2>
      <Erreur msg={etat.erreur} />
      <div className="kpis petit">
        {Object.entries(etat.compteurs ?? {}).map(([k, v]: any) => <div key={k} className="kpi"><span>{k}</span><b>{v}</b></div>)}
      </div>
      <pre className="journal" style={{ maxHeight: 320, overflow: "auto", fontSize: 12 }}>{(etat.journal ?? []).join("\n")}</pre>
    </div>
  );
}

const OPTIONS_DEFAUT = { tiers: true, articles: true, depots: true, stocks: false, factures: true, paiements: true, depotId: null, facturesDepuis: null, mettreAJour: false,
  familles: true, tickets: false, facturesAchat: true, ticketsDepuis: null };

/** Reprise Odoo (JSON-RPC) ou Sage 100 (SQL Server). */
function RepriseExterne({ source }: { source: "odoo" | "sage" | "asm" }) {
  const l = useListes();
  const [c, setC] = useState<any>(source === "odoo" ? { url: "", base: "", utilisateur: "", motDePasse: "" } : { serveur: "", base: "", utilisateur: "", motDePasse: "", chiffrer: false });
  const [p, setP] = useState<any>(OPTIONS_DEFAUT);
  const [test, setTest] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const etat = useEtatReprise();
  const bc = bind(c, setC);
  const complet = source === "odoo" ? c.url && c.base && c.utilisateur && c.motDePasse : c.serveur && c.base && c.utilisateur;
  const nom = source === "odoo" ? "Odoo" : source === "asm" ? "ASM" : "Sage 100";
  return (
    <>
      <Info>
        {source === "odoo" ? <>La reprise lit Odoo par son API externe (JSON-RPC), en lecture seule : aucune écriture dans Odoo. Utilisez un utilisateur ayant le droit de lire les contacts,
          articles, inventaire et factures ; le mot de passe peut être remplacé par une <b>clé API</b> (Préférences › Sécurité du compte › Nouvelle clé API). Odoo Online (odoo.com) : la base est le
          sous-domaine (ex. <code>societe</code> pour societe.odoo.com).</>
          : source === "asm" ? <>La reprise lit la base <b>SQL Server</b> d'ASM (ex. <code>superette2026</code>) par des requêtes de lecture seule : rien n'est écrit dans ASM.
          Le serveur doit être joignable depuis l'ERP (port 1433 ou instance nommée, ex. <code>CAISSE-PC\SQLEXPRESS</code>) ; créez de préférence un utilisateur SQL en lecture seule
          (rôle <code>db_datareader</code>). Reprenez d'abord le référentiel (tiers, familles, articles, dépôts, stocks), vérifiez-le, puis les pièces (factures, achats, tickets) :
          la reprise est relançable sans doublon.</>
          : <>La reprise lit la base <b>SQL Server</b> de la société Sage 100 Gestion commerciale (versions SQL : i7, 100c, 100cloud) par des requêtes de lecture seule : rien n'est écrit dans Sage.
          Le serveur doit être joignable depuis l'ERP (port 1433 ou instance nommée, ex. <code>SRV-SAGE\SAGE100</code>) ; créez de préférence un utilisateur SQL en lecture seule
          (rôle <code>db_datareader</code>) sur la base de la société (ex. <code>BIJOU</code>). Les versions Sage en base propriétaire (non SQL) ne sont pas lisibles directement.</>}
      </Info>
      <Erreur msg={err} />
      <div className="carte form-grille">
        {source === "odoo" ? <>
          <Field label="Adresse d'Odoo *" large aide="ex. https://societe.odoo.com ou http://serveur:8069"><input {...bc.text("url")} placeholder="https://…" /></Field>
          <Field label="Base de données *"><input {...bc.text("base")} /></Field>
          <Field label="Utilisateur (e-mail) *"><input {...bc.text("utilisateur")} autoComplete="off" /></Field>
          <Field label="Mot de passe ou clé API *" aide="Non enregistré : utilisé seulement pendant la reprise"><input type="password" autoComplete="new-password" {...bc.text("motDePasse")} /></Field>
        </> : <>
          <Field label="Serveur SQL *" aide="nom ou IP, port ou instance : 192.168.1.10,1433 · SRV\SAGE100"><input {...bc.text("serveur")} /></Field>
          <Field label={source === "asm" ? "Base ASM *" : "Base de la société *"} aide={source === "asm" ? "Nom de la base SQL d'ASM, ex. superette2026" : "Nom de la base SQL de la société Sage"}><input {...bc.text("base")} /></Field>
          <Field label="Utilisateur SQL *"><input {...bc.text("utilisateur")} autoComplete="off" /></Field>
          <Field label="Mot de passe SQL" aide="Non enregistré"><input type="password" autoComplete="new-password" {...bc.text("motDePasse")} /></Field>
          <div className="field checks"><span>Connexion</span><label><input {...bc.check("chiffrer")} /> Chiffrement obligatoire (TLS)</label></div>
        </>}
        <div className="field large">
          <button className="btn" disabled={!complet} onClick={async () => { setTest(null); const r = await action(() => api.post(`/reprise/${source}/tester`, c), setErr); if (r) setTest(r); }}>Tester la connexion</button>
          {test && <span className="aide"> {nom} {test.version ?? ""} · tiers : {test.tiers} · articles : {test.produits} · factures : {test.factures} · dépôts : {test.entrepots}
            {source === "asm" && <> · familles : {test.familles} · tickets : {test.tickets}{test.periodeTickets ? ` (${test.periodeTickets})` : ""} · bons d'entrée : {test.bonsEntree}</>}</span>}
          {test && source === "asm" && (test.typesFacture || test.typesPieceEntree) && (
            <div className="aide">Types de facture ASM : {test.typesFacture ?? "—"} (un type contenant « fournisseur », « frs » ou « achat » est repris comme facture fournisseur) ·
              types de pièce des bons d'entrée : {test.typesPieceEntree ?? "—"} (« facture » : repris comme facture fournisseur).</div>
          )}
        </div>
        <ChoixDonnees p={p} setP={setP} l={l} source={source} />
      </div>
      <div className="actions">
        <span style={{ flex: 1 }} />
        <button className="btn primaire" disabled={!complet || etat?.enCours} onClick={() => action(() => api.post(`/reprise/${source}/lancer`, { connexion: c, options: p }), setErr,
          `Lancer la reprise ${nom} ? Les éléments déjà présents (même code, même numéro) sont ignorés : la reprise peut être relancée sans créer de doublon.`)}>Lancer la reprise</button>
      </div>
      <Avancement etat={etat} />
      <div className="carte">
        <h2>Correspondances {nom}</h2>
        {source === "odoo" ? (
          <ul className="aide">
            <li>Tiers : sociétés et particuliers sans société parente (res.partner) ; référence interne = code (sinon ODOO + n°) ; n° de TVA ou registre de commerce → matricule fiscal ;
              client / fournisseur selon les rangs Odoo ; personnes rattachées → contacts ; comptes bancaires TN (RIB 20 chiffres ou IBAN) → RIB.</li>
            <li>Entrepôts (stock.warehouse) → dépôts (code court Odoo) ; stocks des emplacements internes (stock.quant) regroupés par entrepôt, par lot (date d'expiration) et n° de série.</li>
            <li>Articles (product.product, variantes comprises) : référence interne = code, prix de vente, coût, code-barres, taxe de vente (taux), suivi lot / série, service → prestation.</li>
            <li>Factures et avoirs clients (account.move) : numéros, dates, échéances, lignes (taxes, remises), totaux ; brouillons, annulées ; avoirs reliés à la facture d'origine.</li>
            <li>Paiements : un règlement par paiement rapproché (numéro ODOO-…), mode déduit du journal (espèces, banque, chèque…) ; une facture payée sans paiement lisible est soldée.</li>
            <li>Non repris : factures fournisseurs, commandes, devis, écritures comptables, catégories.</li>
          </ul>
        ) : source === "asm" ? (
          <ul className="aide">
            <li>Clients (<code>client</code>) : code, nom, matricule fiscal (sinon CIN → particulier), adresse, téléphones, email, personne à contacter, observations ; état bloqué → inactif.
              Les factures sans client enregistré vont au tiers « ASM-DIVERS ».</li>
            <li>Fournisseurs (<code>fournisseur</code>) : code (préfixé « F » s'il est déjà celui d'un client), nom, code TVA ou identifiant → matricule fiscal, adresse, pays, téléphone, GSM, email.
              Un client et un fournisseur de même matricule fiscal deviennent un seul tiers client et fournisseur.</li>
            <li>Dépôts : stations (<code>station</code>) ; stocks : stock calculé par article et station (<code>StockCalculee</code>), à défaut la quantité en stock de l'article ;
              un bon de correction validé par dépôt ramène l'ERP aux quantités ASM.</li>
            <li>Familles (<code>famille</code>) avec famille parente ; articles (<code>article</code>) : code, désignation, famille ou sous-famille, marque, code-barres (sinon code-barres secondaire),
              taux de TVA, prix de vente = prix TTC de l'unité de base (<code>Unite_article</code>) ramené en HT, prix d'achat HT, coût moyen pondéré, seuils mini / maxi, fournisseur principal,
              bloqué → inactif, service → prestation.</li>
            <li>Factures clients (<code>facture</code> / <code>ligne_facture</code>, hors types fournisseur) et avoirs (<code>avoir_facture</code> / <code>LigneAvoir</code>, préfixe AV-) :
              numéro conservé (complété de l'exercice s'il ne le contient pas), lignes, remises, TVA, timbre ; FODEC et droit de consommation comptés avec la TVA ; réglée → payée ; annulée.</li>
            <li>Règlements clients (<code>Reglement</code> / <code>ReglementPiece</code>) : numéro ASM-…, mode d'après le libellé, imputés sur leurs factures.</li>
            <li>Factures fournisseurs : <code>facture</code> de type fournisseur, puis bons d'entrée reçus sur facture (<code>bon_entree</code>, type de pièce « facture ») non regroupés ;
              avoirs fournisseurs (<code>Avoir_Fournisseur</code>) ; montant réglé repris (bon réglé ou règlements fournisseurs) ; sans mouvement de stock.</li>
            <li>Tickets de caisse (<code>Ticket</code> / <code>LigneTicket</code> / <code>ReglementCaisse</code>) : numéro carnet-exercice-n° (préfixe ASM-), date et heure, station → dépôt,
              client, lignes non annulées, remises, paiements par mode (espèces, carte, chèque, traite, bon d'achat, carte prépayée, points, Flouci, D17…) ;
              historique seulement : ni le stock ni la caisse ne bougent. Lecture mois par mois.</li>
            <li>Non repris : devis, commandes, bons de livraison et de transfert, inventaires, chèques et traites en portefeuille, fidélité, comptabilité, utilisateurs.
              Les lignes dont l'article n'existe plus vont sur l'article « ASM-DIVERS ».</li>
          </ul>
        ) : (
          <ul className="aide">
            <li>Tiers (F_COMPTET) : clients et fournisseurs, n° de compte = code ; identifiant / SIRET → matricule fiscal et registre de commerce ; en sommeil → inactif ; RIB (F_BANQUET) et contacts (F_CONTACTT).</li>
            <li>Dépôts (F_DEPOT) ; stocks par dépôt (F_ARTSTOCK), lots et n° de série restants (F_LOTSERIE, date de péremption).</li>
            <li>Articles (F_ARTICLE) : référence = code, désignation, prix de vente et d'achat, code-barres, CMUP (valeur / quantité en stock), suivi sérialisé ou par lot, non suivi en stock → prestation ;
              taux de TVA = celui le plus utilisé dans les ventes de l'article.</li>
            <li>Factures de vente (F_DOCENTETE / F_DOCLIGNE, types facture et facture comptabilisée) ; retours et avoirs → avoirs ; échéance (F_DOCREGL) ; écart TTC − HT − TVA → timbre fiscal.</li>
            <li>Règlements (F_CREGLEMENT / F_REGLECH) : un règlement par règlement Sage (numéro SAGE-…), imputé sur ses factures, mode selon l'intitulé (espèces, chèque, virement, traite…).</li>
            <li>Non repris : devis, commandes, bons de livraison, achats, comptabilité.</li>
          </ul>
        )}
      </div>
    </>
  );
}

/** Reprise Dolibarr (API REST). */
function RepriseDolibarr() {
  const l = useListes();
  const [p, setP] = useState<any>({ url: "", cle: "", tiers: true, articles: true, depots: true, stocks: false, factures: true, paiements: true,
    facturesFournisseurs: false, depotId: null, facturesDepuis: null, mettreAJour: false });
  const [test, setTest] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const etat = useEtatReprise();
  const b = bind(p, setP);

  async function tester() {
    setTest(null);
    const r = await action(() => api.post("/reprise/dolibarr/tester", { url: p.url, cle: p.cle }), setErr);
    if (r) setTest(r);
  }
  async function lancer() {
    await action(() => api.post("/reprise/dolibarr/lancer", p), setErr,
      "Lancer la reprise ? Les éléments déjà présents (même code, même numéro) sont ignorés : la reprise peut être relancée sans créer de doublon.");
  }

  return (
    <>
      <Info>
        La reprise lit Dolibarr par son API REST, en lecture seule : aucune écriture dans Dolibarr et aucune modification de schéma, ni dans Dolibarr ni dans l'ERP.
        Dans Dolibarr : activez le module « API REST » (Accueil › Configuration › Modules), puis générez la clé API d'un utilisateur ayant le droit de lire les tiers, produits, entrepôts et stocks, factures et paiements, et factures fournisseurs si vous les reprenez (fiche utilisateur › onglet Clé API).
      </Info>
      <Erreur msg={err} />
      <div className="carte form-grille">
        <Field label="Adresse de Dolibarr *" large aide="ex. https://erp.client.tn — l'ERP ajoute /api/index.php"><input {...b.text("url")} placeholder="https://…" /></Field>
        <Field label="Clé API *" large aide="Non enregistrée : utilisée seulement pendant la reprise"><input type="password" autoComplete="off" {...b.text("cle")} /></Field>
        <div className="field large">
          <button className="btn" disabled={!p.url || !p.cle} onClick={tester}>Tester la connexion</button>
          {test && <span className="aide"> Dolibarr {test.version ?? "?"} · tiers : {test.tiers} · produits : {test.produits} · factures : {test.factures} · entrepôts : {test.entrepots} · factures fournisseurs : {test.facturesFournisseurs}</span>}
        </div>
        <div className="field large checks" style={{ flexDirection: "column", alignItems: "flex-start", gap: 6 }}>
          <span>Données à reprendre</span>
          <label><input {...b.check("tiers")} /> Tiers (clients, fournisseurs, prospects) avec contacts et RIB</label>
          <label><input {...b.check("articles")} /> Produits et services</label>
          <label><input {...b.check("depots")} /> Entrepôts (dépôts)</label>
          <label><input {...b.check("stocks")} /> Stocks par dépôt, lots et n° de série</label>
          <label><input {...b.check("factures")} /> Factures et avoirs clients</label>
          <label><input {...b.check("facturesFournisseurs")} /> Factures et avoirs fournisseurs</label>
          <label><input {...b.check("paiements")} disabled={!p.factures && !p.facturesFournisseurs} /> Paiements des factures{p.facturesFournisseurs ? " (clients et fournisseurs)" : ""}</label>
          <label><input {...b.check("mettreAJour")} /> Mettre à jour les tiers et articles déjà présents</label>
        </div>
        {p.stocks && <Field label="Dépôt de repli" aide="Pour un stock dont l'entrepôt n'est pas repris"><select {...b.select("depotId")}><Options items={l?.depots} vide="(dépôt par défaut)" /></select></Field>}
        {(p.factures || p.facturesFournisseurs) && <Field label="Factures à partir du" aide="Vide = toutes"><input type="date" value={p.facturesDepuis ?? ""} onChange={(e) => setP({ ...p, facturesDepuis: e.target.value || null })} /></Field>}
      </div>
      <div className="actions">
        <span style={{ flex: 1 }} />
        <button className="btn primaire" disabled={!p.url || !p.cle || etat?.enCours} onClick={lancer}>Lancer la reprise</button>
      </div>

      <Avancement etat={etat} />

      <div className="carte">
        <h2>Correspondances Dolibarr</h2>
        <ul className="aide">
          <li>Tiers : code client (sinon fournisseur) conservé ; matricule fiscal cherché dans Id. prof. 2, Id. prof. 1 puis n° de TVA ; registre de commerce ; rôles client / fournisseur / prospect ; RIB tunisiens (20 chiffres).</li>
          <li>Un tiers déjà présent (même code ou même matricule fiscal) n'est pas recréé : il reçoit les factures reprises.</li>
          <li>Articles : référence = code, libellé, prix de vente, prix minimum, TVA (taux créé s'il manque), code-barres, PMP, seuils, suivi par lot / n° de série.</li>
          <li>Factures : numéros, dates, échéances, lignes, remises, TVA, timbre fiscal et totaux repris tels quels (pas de renumérotation) ; avoirs reliés à leur facture ; brouillons, factures payées et abandonnées.</li>
          <li>Paiements : un règlement par paiement Dolibarr (numéro DOL-…), imputé sur ses factures ; une facture classée payée sans paiement est soldée.</li>
          <li>Factures fournisseurs : réf. Dolibarr (ex. SI2401-0007) conservée comme numéro, réf. du fournisseur, dates, échéance, lignes, remises, TVA, timbre et totaux tels quels ; avoirs reliés à leur facture ; payées, partiellement payées (somme des paiements Dolibarr) et abandonnées. Sans mouvement de stock ni modification des coûts ; les brouillons ne sont pas repris.</li>
          <li>Entrepôts : réf. = libellé, code tiré de la réf. (ex. « Entrepôt principal » → ENTREPOT-PRINCIPAL), adresse ; un dépôt de même code ou de même libellé est réutilisé.</li>
          <li>Stocks : quantité réelle par entrepôt, par lot (avec date limite) et par n° de série quand Dolibarr les fournit ; un bon de correction validé par dépôt ramène l'ERP aux quantités Dolibarr (écart en plus ou en moins), donc une nouvelle reprise ne double pas le stock.</li>
          <li>Non repris : lots sans détail dans Dolibarr ou sans date limite obligatoire (signalés dans le journal), catégories, commandes et propositions commerciales, brouillons de factures fournisseurs.</li>
        </ul>
      </div>
    </>
  );
}

/**
 * Migration par fichiers Excel : modèle à remplir, export des données au même format (réimportable), analyse d'un classeur
 * puis import des feuilles choisies. Plan comptable et employés sont importés aussitôt, le reste par le moteur de reprise.
 */
function RepriseExcel() {
  const [feuilles, setFeuilles] = useState<any[]>([]);
  const [exp, setExp] = useState<any>({ choix: [] as string[], du: "", au: "" });
  const [analyse, setAnalyse] = useState<any>(null);
  const [choix, setChoix] = useState<Set<string>>(new Set());
  const [opt, setOpt] = useState<any>({ mettreAJour: false, facturesDepuis: "" });
  const [resultats, setResultats] = useState<any[] | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [envoi, setEnvoi] = useState(false);
  const etat = useEtatReprise();
  useEffect(() => { api.get("/reprise/excel/feuilles").then(setFeuilles).catch(() => {}); }, []);

  const analyser = async (f?: File | null) => {
    if (!f) return;
    setErr(null); setAnalyse(null); setResultats(null); setEnvoi(true);
    const fd = new FormData(); fd.append("fichier", f);
    try {
      const r = await api.envoyer("/reprise/excel/analyser", fd);
      setAnalyse(r);
      setChoix(new Set(r.analyse.filter((a: any) => a.lignes > 0 && a.manquantes.length === 0 && !["lignesfactures", "lignesachats"].includes(a.cle)).map((a: any) => a.cle)));
    } catch (e: any) { setErr(e.message); } finally { setEnvoi(false); }
  };
  const lancer = () => action(() => api.post("/reprise/excel/lancer", {
    jeton: analyse.jeton, feuilles: [...choix], mettreAJour: opt.mettreAJour, facturesDepuis: opt.facturesDepuis || null,
  }), setErr, "Importer les feuilles choisies ? L'import est relançable : ce qui existe déjà (même code, même numéro) n'est pas recréé.").then((r: any) => r && setResultats(r.resultats));
  const urlExport = `/api/reprise/excel/export?${new URLSearchParams({ feuilles: exp.choix.join(","), ...(exp.du ? { du: exp.du } : {}), ...(exp.au ? { au: exp.au } : {}) })}`;
  const basculer = (s: Set<string>, k: string) => { const n = new Set(s); if (n.has(k)) n.delete(k); else n.add(k); return n; };
  const principales = feuilles.filter((f) => !["lignesfactures", "lignesachats", "reglements"].includes(f.cle));

  return (
    <>
      <Info>Migration par fichiers : téléchargez le modèle (une feuille par type de données, avec une notice), remplissez-le ou collez-y vos données,
        puis importez-le. L'export produit le même classeur à partir des données de l'ERP : il se modifie dans Excel et se réimporte tel quel.</Info>
      <div className="carte">
        <h2>1. Modèle et export</h2>
        <div className="filtres">
          <a className="btn" href="/api/reprise/excel/modele">Télécharger le modèle vide</a>
        </div>
        <p className="aide">Exporter les données actuelles (toutes les feuilles si rien n'est coché) :</p>
        <div className="jours-repos" style={{ flexWrap: "wrap", gap: "6px 16px", display: "flex" }}>
          {principales.map((f) => <label key={f.cle}><input type="checkbox" checked={exp.choix.includes(f.cle)}
            onChange={() => setExp({ ...exp, choix: exp.choix.includes(f.cle) ? exp.choix.filter((x: string) => x !== f.cle) : [...exp.choix, f.cle,
              ...(f.cle === "factures" ? ["lignesfactures", "reglements"] : f.cle === "facturesachat" ? ["lignesachats"] : [])] })} /> {f.nom}</label>)}
        </div>
        <div className="filtres" style={{ marginTop: 8 }}>
          <Field label="Factures du"><input type="date" value={exp.du} onChange={(e) => setExp({ ...exp, du: e.target.value })} /></Field>
          <Field label="au"><input type="date" value={exp.au} onChange={(e) => setExp({ ...exp, au: e.target.value })} /></Field>
          <a className="btn primaire" href={urlExport}>Exporter en Excel</a>
        </div>
      </div>

      <div className="carte">
        <h2>2. Importer un classeur</h2>
        <div className="filtres">
          <input type="file" accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" onChange={(e) => analyser(e.target.files?.[0])} disabled={envoi} />
          {envoi && <span className="aide">Lecture du fichier…</span>}
        </div>
        <Erreur msg={err} />
        {analyse && <>
          <p className="aide">Fichier « {analyse.fichier} » : {analyse.analyse.length} feuille(s) reconnue(s){analyse.ignorees.length ? ` · ignorée(s) : ${analyse.ignorees.join(", ")}` : ""}.</p>
          <table className="table">
            <thead><tr><th></th><th>Feuille</th><th className="num">Lignes</th><th>Colonnes reconnues</th><th>Anomalies</th></tr></thead>
            <tbody>
              {analyse.analyse.map((a: any) => {
                const lignesSeules = ["lignesfactures", "lignesachats", "reglements"].includes(a.cle);
                return (
                  <tr key={a.cle}>
                    <td>{lignesSeules ? null : <input type="checkbox" disabled={a.manquantes.length > 0 || a.lignes === 0} checked={choix.has(a.cle)} onChange={() => setChoix(basculer(choix, a.cle))} />}</td>
                    <td><b>{a.modele}</b>{a.feuille !== a.modele && <div className="aide">feuille « {a.feuille} »</div>}{lignesSeules && <div className="aide">importée avec {a.cle === "lignesachats" ? "les factures fournisseurs" : "les factures"}</div>}</td>
                    <td className="num">{a.lignes}</td>
                    <td className="aide">{a.reconnues.join(", ")}{a.inconnues.length > 0 && <div>Non utilisées : {a.inconnues.join(", ")}</div>}</td>
                    <td>{a.manquantes.length > 0 && <div className="erreur-texte" style={{ color: "#b42318" }}>Colonnes obligatoires absentes : {a.manquantes.join(", ")}</div>}
                      {a.erreurs.map((e: string, i: number) => <div key={i} className="aide">{e}</div>)}
                      {a.manquantes.length === 0 && a.erreurs.length === 0 && <span className="aide">—</span>}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
          {choix.has("reglements") || analyse.analyse.some((a: any) => a.cle === "reglements") ? (
            <label style={{ display: "block", margin: "6px 0" }}><input type="checkbox" checked={choix.has("reglements")} onChange={() => setChoix(basculer(choix, "reglements"))} /> Importer aussi les règlements clients (feuille « Règlements »)</label>
          ) : null}
          <div className="form-grille">
            <Field label="Mettre à jour l'existant" aide="Sinon, ce qui existe déjà (même code, même numéro) est laissé tel quel"><input type="checkbox" checked={opt.mettreAJour} onChange={(e) => setOpt({ ...opt, mettreAJour: e.target.checked })} /></Field>
            <Field label="Factures à partir du" aide="Vide : toutes"><input type="date" value={opt.facturesDepuis} onChange={(e) => setOpt({ ...opt, facturesDepuis: e.target.value })} /></Field>
          </div>
          {choix.has("stocks") && <Info>Stocks : l'ERP est ramené aux quantités du fichier par un bon de correction par dépôt.</Info>}
          <div className="filtres"><button className="btn primaire" disabled={choix.size === 0 || etat?.enCours} onClick={lancer}>Importer ({choix.size} feuille(s))</button></div>
        </>}
        {resultats && resultats.length > 0 && (
          <table className="table" style={{ marginTop: 10 }}>
            <thead><tr><th>Feuille</th><th className="num">Créés</th><th className="num">Mis à jour</th><th className="num">Ignorés</th><th>Anomalies</th></tr></thead>
            <tbody>{resultats.map((r: any) => <tr key={r.feuille}><td>{r.feuille}</td><td className="num">{r.crees}</td><td className="num">{r.misAJour}</td><td className="num">{r.ignores}</td>
              <td className="aide">{r.anomalies.slice(0, 30).map((a: string, i: number) => <div key={i}>{a}</div>)}{r.anomalies.length > 30 ? `… ${r.anomalies.length - 30} autre(s)` : ""}</td></tr>)}</tbody>
          </table>
        )}
      </div>
      <Avancement etat={etat} />

      <details className="carte">
        <summary><b>Feuilles et colonnes du modèle</b></summary>
        {feuilles.map((f) => (
          <div key={f.cle} style={{ marginTop: 10 }}>
            <b>{f.nom}</b> <span className="aide">— {f.description}</span>
            <div className="aide">{f.colonnes.map((c: any) => `${c.entete}${c.obligatoire ? " *" : ""}`).join(" · ")}</div>
          </div>
        ))}
      </details>
    </>
  );
}
