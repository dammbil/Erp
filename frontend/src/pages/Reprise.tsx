import { useEffect, useState } from "react";
import { api } from "../api";
import { Erreur, Field, Info, Options, PageHeader, action, bind, useListes } from "../ui";

type Source = "dolibarr" | "odoo" | "sage";
const SOURCES: { code: Source; nom: string; resume: string }[] = [
  { code: "dolibarr", nom: "Dolibarr", resume: "API REST (clé API d'un utilisateur)" },
  { code: "odoo", nom: "Odoo", resume: "API JSON-RPC (v13 à v18, en ligne ou sur site)" },
  { code: "sage", nom: "Sage 100", resume: "Base SQL Server de la société (Gestion commerciale i7, 100c, 100cloud)" },
];

/** Paramétrage › Migration : reprise des données de Dolibarr, Odoo ou Sage 100, en lecture seule, relançable sans doublon. */
export default function Reprise() {
  const [source, setSource] = useState<Source>(() => (new URLSearchParams(window.location.search).get("source") as Source) || "dolibarr");
  return (
    <>
      <PageHeader titre="Migration — reprise des données d'un autre logiciel" />
      <div className="onglets">
        {SOURCES.map((x) => (
          <button key={x.code} className={source === x.code ? "actif" : ""} onClick={() => setSource(x.code)} title={x.resume}>{x.nom}</button>
        ))}
      </div>
      {source === "dolibarr" ? <RepriseDolibarr /> : <RepriseExterne key={source} source={source} />}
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
        <label><input {...b.check("tiers")} /> Tiers (clients, fournisseurs{source !== "sage" ? ", prospects" : ""}) avec contacts et RIB</label>
        <label><input {...b.check("articles")} /> Articles et prestations</label>
        <label><input {...b.check("depots")} /> {source === "sage" ? "Dépôts" : "Entrepôts (dépôts)"}</label>
        <label><input {...b.check("stocks")} /> Stocks par dépôt, lots et n° de série</label>
        <label><input {...b.check("factures")} /> Factures et avoirs clients</label>
        <label><input {...b.check("paiements")} disabled={!p.factures} /> Paiements des factures</label>
        <label><input {...b.check("mettreAJour")} /> Mettre à jour les tiers et articles déjà présents</label>
      </div>
      {p.stocks && <Field label="Dépôt de repli" aide="Pour un stock dont le dépôt n'est pas repris"><select {...b.select("depotId")}><Options items={l?.depots} vide="(dépôt par défaut)" /></select></Field>}
      {p.factures && <Field label="Factures à partir du" aide="Vide = toutes"><input type="date" value={p.facturesDepuis ?? ""} onChange={(e) => setP({ ...p, facturesDepuis: e.target.value || null })} /></Field>}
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

const OPTIONS_DEFAUT = { tiers: true, articles: true, depots: true, stocks: false, factures: true, paiements: true, depotId: null, facturesDepuis: null, mettreAJour: false };

/** Reprise Odoo (JSON-RPC) ou Sage 100 (SQL Server). */
function RepriseExterne({ source }: { source: "odoo" | "sage" }) {
  const l = useListes();
  const [c, setC] = useState<any>(source === "odoo" ? { url: "", base: "", utilisateur: "", motDePasse: "" } : { serveur: "", base: "", utilisateur: "", motDePasse: "", chiffrer: false });
  const [p, setP] = useState<any>(OPTIONS_DEFAUT);
  const [test, setTest] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const etat = useEtatReprise();
  const bc = bind(c, setC);
  const complet = source === "odoo" ? c.url && c.base && c.utilisateur && c.motDePasse : c.serveur && c.base && c.utilisateur;
  const nom = source === "odoo" ? "Odoo" : "Sage 100";
  return (
    <>
      <Info>
        {source === "odoo" ? <>La reprise lit Odoo par son API externe (JSON-RPC), en lecture seule : aucune écriture dans Odoo. Utilisez un utilisateur ayant le droit de lire les contacts,
          articles, inventaire et factures ; le mot de passe peut être remplacé par une <b>clé API</b> (Préférences › Sécurité du compte › Nouvelle clé API). Odoo Online (odoo.com) : la base est le
          sous-domaine (ex. <code>societe</code> pour societe.odoo.com).</>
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
          <Field label="Base de la société *" aide="Nom de la base SQL de la société Sage"><input {...bc.text("base")} /></Field>
          <Field label="Utilisateur SQL *"><input {...bc.text("utilisateur")} autoComplete="off" /></Field>
          <Field label="Mot de passe SQL" aide="Non enregistré"><input type="password" autoComplete="new-password" {...bc.text("motDePasse")} /></Field>
          <div className="field checks"><span>Connexion</span><label><input {...bc.check("chiffrer")} /> Chiffrement obligatoire (TLS)</label></div>
        </>}
        <div className="field large">
          <button className="btn" disabled={!complet} onClick={async () => { setTest(null); const r = await action(() => api.post(`/reprise/${source}/tester`, c), setErr); if (r) setTest(r); }}>Tester la connexion</button>
          {test && <span className="aide"> {nom} {test.version ?? ""} · tiers : {test.tiers} · articles : {test.produits} · factures : {test.factures} · dépôts : {test.entrepots}</span>}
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
    depotId: null, facturesDepuis: null, mettreAJour: false });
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
        Dans Dolibarr : activez le module « API REST » (Accueil › Configuration › Modules), puis générez la clé API d'un utilisateur ayant le droit de lire les tiers, produits, entrepôts et stocks, factures et paiements (fiche utilisateur › onglet Clé API).
      </Info>
      <Erreur msg={err} />
      <div className="carte form-grille">
        <Field label="Adresse de Dolibarr *" large aide="ex. https://erp.client.tn — l'ERP ajoute /api/index.php"><input {...b.text("url")} placeholder="https://…" /></Field>
        <Field label="Clé API *" large aide="Non enregistrée : utilisée seulement pendant la reprise"><input type="password" autoComplete="off" {...b.text("cle")} /></Field>
        <div className="field large">
          <button className="btn" disabled={!p.url || !p.cle} onClick={tester}>Tester la connexion</button>
          {test && <span className="aide"> Dolibarr {test.version ?? "?"} · tiers : {test.tiers} · produits : {test.produits} · factures : {test.factures} · entrepôts : {test.entrepots}</span>}
        </div>
        <div className="field large checks" style={{ flexDirection: "column", alignItems: "flex-start", gap: 6 }}>
          <span>Données à reprendre</span>
          <label><input {...b.check("tiers")} /> Tiers (clients, fournisseurs, prospects) avec contacts et RIB</label>
          <label><input {...b.check("articles")} /> Produits et services</label>
          <label><input {...b.check("depots")} /> Entrepôts (dépôts)</label>
          <label><input {...b.check("stocks")} /> Stocks par dépôt, lots et n° de série</label>
          <label><input {...b.check("factures")} /> Factures et avoirs clients</label>
          <label><input {...b.check("paiements")} disabled={!p.factures} /> Paiements des factures</label>
          <label><input {...b.check("mettreAJour")} /> Mettre à jour les tiers et articles déjà présents</label>
        </div>
        {p.stocks && <Field label="Dépôt de repli" aide="Pour un stock dont l'entrepôt n'est pas repris"><select {...b.select("depotId")}><Options items={l?.depots} vide="(dépôt par défaut)" /></select></Field>}
        {p.factures && <Field label="Factures à partir du" aide="Vide = toutes"><input type="date" value={p.facturesDepuis ?? ""} onChange={(e) => setP({ ...p, facturesDepuis: e.target.value || null })} /></Field>}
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
          <li>Entrepôts : réf. = libellé, code tiré de la réf. (ex. « Entrepôt principal » → ENTREPOT-PRINCIPAL), adresse ; un dépôt de même code ou de même libellé est réutilisé.</li>
          <li>Stocks : quantité réelle par entrepôt, par lot (avec date limite) et par n° de série quand Dolibarr les fournit ; un bon de correction validé par dépôt ramène l'ERP aux quantités Dolibarr (écart en plus ou en moins), donc une nouvelle reprise ne double pas le stock.</li>
          <li>Non repris : lots sans détail dans Dolibarr ou sans date limite obligatoire (signalés dans le journal), catégories, factures fournisseurs, commandes et propositions commerciales.</li>
        </ul>
      </div>
    </>
  );
}
