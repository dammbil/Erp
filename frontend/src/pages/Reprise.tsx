import { useEffect, useState } from "react";
import { api } from "../api";
import { Erreur, Field, Info, Options, PageHeader, action, bind, useListes } from "../ui";

/** Paramétrage › Migration : reprise des tiers, articles, dépôts, stocks, factures et paiements d'un Dolibarr (lecture seule par son API REST). */
export default function Reprise() {
  const l = useListes();
  const [p, setP] = useState<any>({ url: "", cle: "", tiers: true, articles: true, depots: true, stocks: false, factures: true, paiements: true,
    depotId: null, facturesDepuis: null, mettreAJour: false });
  const [test, setTest] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [etat, setEtat] = useState<any>(null);
  const b = bind(p, setP);

  useEffect(() => {
    let actif = true;
    const lire = () => api.get("/reprise/dolibarr/etat").then((e) => { if (actif) setEtat(e); }).catch(() => {});
    lire();
    const h = setInterval(lire, 2000);
    return () => { actif = false; clearInterval(h); };
  }, []);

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
      <PageHeader titre="Migration — reprise des données Dolibarr" />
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

      {etat && (etat.enCours || etat.debut) && (
        <div className="carte">
          <h2>{etat.enCours ? `En cours — ${etat.etape}` : etat.erreur ? "Reprise interrompue" : "Dernière reprise terminée"}</h2>
          <Erreur msg={etat.erreur} />
          <div className="kpis petit">
            {Object.entries(etat.compteurs ?? {}).map(([k, v]: any) => <div key={k} className="kpi"><span>{k}</span><b>{v}</b></div>)}
          </div>
          <pre className="journal" style={{ maxHeight: 320, overflow: "auto", fontSize: 12 }}>{(etat.journal ?? []).join("\n")}</pre>
        </div>
      )}

      <div className="carte">
        <h2>Correspondances</h2>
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
