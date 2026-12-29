import BarreFiltres, { ChampFiltre, parametres, useFiltres } from "../components/BarreFiltres";
import { useMemo, useState, type ReactNode } from "react";
import { Link, NavLink, useSearchParams } from "react-router-dom";
import { ApiError, api, qs } from "../api";
import { date, money, r3, today } from "../format";
import { usePeut } from "../App";
import "./comptabilite.css";
import TierPicker from "../components/TierPicker";
import CompteSelect, { invaliderComptes } from "../components/CompteSelect";
import { Erreur, Field, Info, Modal, PageHeader, Pagination, action, bind, useListes, useLoad } from "../ui";

type Nature = "Actif" | "Passif" | "CapitauxPropres" | "Charge" | "Produit";
type Compte = { id: number; code: string; libelle: string; libelleArabe: string | null; nature: Nature; rubrique: string; lettrable: boolean; titre: boolean; actif: boolean };
type Journal = { id: number; code: string; libelle: string; type: string };
type Exercice = { id: number; code: string; debut: string; fin: string; statut: "Ouvert" | "Cloture"; verrouilleJusquau: string | null; clotureLe: string | null; cloturePar: string | null };
type LigneListe = { id: number; compteCode: string; auxiliaire: string | null; libelle: string; debit: number; credit: number; tierId: number | null; lettrage: string | null };
type Ecriture = { id: number; numero: string | null; journal: string; date: string; libelle: string; reference: string | null; statut: "Brouillard" | "Validee"; source: string; sourceId: number | null; totalDebit: number; totalCredit: number; lignes: LigneListe[] };

export const NATURES: Record<Nature, string> = { Actif: "Actif", Passif: "Passif", CapitauxPropres: "Capitaux propres", Charge: "Charge", Produit: "Produit" };
const SOURCES: Record<string, string> = {
  Manuelle: "Saisie", FactureVente: "Facture client", FactureAchat: "Facture fournisseur", Reglement: "Règlement client", PaiementFournisseur: "Paiement fournisseur",
  Paie: "Paie", Pos: "Point de vente", Bordereau: "Bordereau crédité", Impaye: "Chèque impayé", Representation: "Chèque représenté", ContrePassation: "Contre-passation", LiquidationTva: "Liquidation TVA", Cloture: "Clôture", ANouveaux: "À-nouveaux",
};
const LIENS_SOURCE: Record<string, (id: number) => string> = {
  FactureVente: (id) => `/documents/voir/${id}`, FactureAchat: (id) => `/achats/factures/${id}`, Reglement: (id) => `/reglements/${id}`,
};
const debutAnnee = () => `${new Date().getFullYear()}-01-01`;

/** Libellés selon le plan : TVA (Tunisie) ou taxe générale sur les ventes (Jordanie). */
function usePlan() {
  const l = useListes();
  const { data } = useLoad<{ plan: string }>("/comptabilite/parametres");
  const jo = (data?.plan ?? l?.parametres?.pays) === "JO";
  return {
    jo, taxe: jo ? "Taxe générale sur les ventes" : "TVA", norme: jo ? "IFRS (Jordanie)" : "Système comptable des entreprises — NC 01 (Tunisie)",
    devise: jo ? "JOD" : "TND",
  };
}

function Navigation() {
  const peut = usePeut();
  return (
    <div className="onglets compta-nav">
      <NavLink to="/comptabilite" end>Tableau de bord</NavLink>
      <NavLink to="/comptabilite/ecritures">Écritures</NavLink>
      <NavLink to="/comptabilite/grand-livre">Grand livre</NavLink>
      <NavLink to="/comptabilite/balance">Balance</NavLink>
      <NavLink to="/comptabilite/auxiliaires">Comptes auxiliaires</NavLink>
      <NavLink to="/comptabilite/etats">Bilan et résultat</NavLink>
      <NavLink to="/comptabilite/tva">Déclaration de taxe</NavLink>
      {peut("comptabilite", "modifier") && <NavLink to="/comptabilite/affectations">Affectation des comptes</NavLink>}
      {peut("comptabilite", "modifier") && <NavLink to="/comptabilite/plan">Plan, exercices, paramètres</NavLink>}
    </div>
  );
}

function Entete({ titre, children }: { titre: string; children?: ReactNode }) {
  const p = usePlan();
  return <><PageHeader titre={titre}>{children}</PageHeader><p className="compta-norme">{p.norme}</p><Navigation /></>;
}

function Periode({ f, setF, au = true, children }: { f: any; setF: (v: any) => void; au?: boolean; children?: ReactNode }) {
  const b = bind(f, setF);
  return (
    <div className="filtres">
      {"du" in f && <label>Du <input {...b.date("du")} /></label>}
      {au && <label>Au <input {...b.date("au")} /></label>}
      {"brouillard" in f && <label><input {...b.check("brouillard")} /> Inclure le brouillard</label>}
      {children}
    </div>
  );
}

const M = ({ v }: { v: number }) => <>{v ? money(v) : ""}</>;

// ------------------------------------------------------------------ Tableau de bord et comptabilisation
export function ComptaTableau() {
  const [f, setF] = useState<any>({ du: debutAnnee(), au: today() });
  const { data, error, reload } = useLoad<any>(`/comptabilite/a-comptabiliser${qs(f)}`);
  const { data: res } = useLoad<any>(`/comptabilite/resultat${qs({ ...f, brouillard: true })}`);
  const [err, setErr] = useState<string | null>(null);
  const [bilan, setBilan] = useState<{ creees: number; erreurs: string[] } | null>(null);
  const [encours, setEncours] = useState(false);
  const [progression, setProgression] = useState(0);
  const p = usePlan();
  const total = data ? data.ventes + data.achats + data.reglements + data.paiements + data.paie + data.pos + (data.bordereaux ?? 0) + (data.ordres ?? 0) : 0;
  // Par lots : chaque appel s'arrête au bout de quelques secondes et indique s'il reste des pièces ; on relance jusqu'au bout.
  // Un appel coupé par le proxy (502, 503, 504) ou par le réseau continue souvent côté serveur : on attend, on recompte, et on reprend.
  const comptabiliser = async () => {
    setEncours(true); setErr(null); setBilan(null); setProgression(0);
    let creees = 0; let coupures = 0; const erreurs = new Set<string>();
    const pause = (ms: number) => new Promise((ok) => setTimeout(ok, ms));
    const restant = async () => {
      const d = await api.get<any>(`/comptabilite/a-comptabiliser${qs(f)}`);
      return d.ventes + d.achats + d.reglements + d.paiements + d.paie + d.pos + (d.bordereaux ?? 0) + (d.ordres ?? 0);
    };
    try {
      for (;;) {
        let r: any;
        try {
          r = await api.post<any>("/comptabilite/comptabiliser", { du: f.du, au: f.au, dureeMaxSecondes: 8 });
          coupures = 0;
        } catch (e: any) {
          const coupure = !(e instanceof ApiError) || [502, 503, 504].includes(e.status);
          if (!coupure || ++coupures > 6) { setErr(coupure ? "Le serveur ne répond plus : relancez la comptabilisation (les pièces déjà passées ne sont pas reprises)." : e.message); break; }
          await pause(4000 * coupures);
          const reste = await restant().catch(() => null);
          if (reste != null) { creees = Math.max(creees, total - reste); setProgression(creees); }
          if (reste === 0) break;
          continue;
        }
        if (r.enCours) { await pause(3000); continue; }
        creees += r.creees; r.erreurs.forEach((e: string) => erreurs.add(e));
        setProgression((p) => Math.max(p, creees));
        if (!r.restantes || r.creees === 0) break;
      }
    } finally {
      setEncours(false);
      setBilan({ creees, erreurs: [...erreurs].slice(0, 50) });
      reload();
    }
  };
  return (
    <div className="comptabilite">
      <Entete titre="Comptabilité générale" />
      <Periode f={f} setF={setF} />
      <Erreur msg={error ?? err} />
      <div className="kpis">
        <div className="kpi"><span>Pièces à comptabiliser</span><b>{data ? total : "…"}</b></div>
        <div className="kpi"><span>Écritures en brouillard</span><b>{data?.brouillards ?? "…"}</b></div>
        <div className="kpi"><span>Produits de la période</span><b>{res ? money(res.produits) : "…"}</b></div>
        <div className="kpi"><span>Charges de la période</span><b>{res ? money(res.charges) : "…"}</b></div>
        <div className="kpi"><span>Résultat (brouillard inclus)</span><b className={res?.resultat < 0 ? "negatif" : ""}>{res ? `${money(res.resultat)} ${p.devise}` : "…"}</b></div>
      </div>
      <div className="carte">
        <h2>Comptabilisation automatique</h2>
        <p className="doux">Les pièces validées de l'ERP génèrent des écritures en brouillard, une seule fois par pièce. Vérifiez-les, puis validez-les dans « Écritures ».</p>
        {data && (
          <table className="table compta-sources">
            <tbody>
              <tr><td>Factures et avoirs clients (journal VT)</td><td className="num">{data.ventes}</td></tr>
              <tr><td>Factures et avoirs fournisseurs (AC)</td><td className="num">{data.achats}</td></tr>
              <tr><td>Règlements clients (BQ / CA)</td><td className="num">{data.reglements}</td></tr>
              <tr><td>Paiements fournisseurs (BQ / CA)</td><td className="num">{data.paiements}</td></tr>
              <tr><td>Paie : mois aux bulletins validés (PA)</td><td className="num">{data.paie}</td></tr>
              <tr><td>Point de vente : journées par dépôt</td><td className="num">{data.pos}</td></tr>
              <tr><td>Bordereaux crédités, chèques impayés et représentés (BQ)</td><td className="num">{data.bordereaux ?? 0}</td></tr>
              <tr><td>Ordres de paiement exécutés : avances, salaires, remboursements (CA / BQ)</td><td className="num">{data.ordres ?? 0}</td></tr>
            </tbody>
          </table>
        )}
        <div className="actions"><button className="btn primaire d-creer" disabled={encours || total === 0} onClick={comptabiliser}>{encours ? `Comptabilisation… ${progression} / ${total}` : `Comptabiliser ${total} pièce(s)`}</button></div>
        {bilan && (
          <div className={`alerte ${bilan.erreurs.length ? "attention" : "succes"}`}>
            {bilan.creees} écriture(s) créée(s) en brouillard. <Link to="/comptabilite/ecritures?statut=Brouillard">Les vérifier</Link>
            {bilan.erreurs.length > 0 && <ul>{bilan.erreurs.map((e, i) => <li key={i}>{e}</li>)}</ul>}
          </div>
        )}
      </div>
    </div>
  );
}

// ------------------------------------------------------------------ Écritures
export function ComptaEcritures() {
  const [f, setF0] = useFiltres();
  const [page, setPage] = useState(1);
  const setF = (v: any) => { setF0(v); setPage(1); };
  const { data, error, reload } = useLoad<{ total: number; brouillards?: number; items: Ecriture[] }>(`/comptabilite/ecritures${qs({ ...parametres(f), page })}`);
  const { data: journaux } = useLoad<Journal[]>("/comptabilite/journaux");
  const champs: ChampFiltre[] = [
    { type: "dates", du: "du", au: "au", label: "Date" },
    { type: "select", cle: "journal", label: "Journal", tous: "Tous les journaux", options: (journaux ?? []).map((j) => [j.code, `${j.code} — ${j.libelle}`] as [string, string]) },
    { type: "texte", cle: "numero", label: "N° d'écriture" },
    { type: "texte", cle: "compte", label: "Compte", placeholder: "Préfixe, ex. 411" },
    { type: "tiers", cle: "tierId", label: "Client / fournisseur", tiers: "tous" },
    { type: "select", cle: "source", label: "Origine", tous: "Toutes origines", options: Object.entries(SOURCES) as [string, string][] },
    { type: "select", cle: "statut", label: "Statut", tous: "Tous les statuts", options: [["Brouillard", "Brouillard"], ["Validee", "Validées"]] },
    { type: "montants", min: "montantMin", max: "montantMax", label: "Montant" },
    { type: "texte", cle: "q", label: "Recherche", placeholder: "Libellé, n°, référence…", large: true },
  ];
  const [err, setErr] = useState<string | null>(null);
  const [sel, setSel] = useState<Set<number>>(new Set());
  const [edition, setEdition] = useState<Ecriture | "nouvelle" | null>(null);
  const [ouverte, setOuverte] = useState<number | null>(null);
  const brouillards = (data?.items ?? []).filter((e) => e.statut === "Brouillard");
  const basculer = (id: number) => setSel((s) => { const n = new Set(s); if (n.has(id)) n.delete(id); else n.add(id); return n; });
  const valider = async (ids: number[]) => {
    const r = await action(() => api.post("/comptabilite/ecritures/valider", { ids }), setErr, `Valider ${ids.length} écriture(s) ? Elles recevront un numéro définitif et ne pourront plus être modifiées.`);
    if (r) { setSel(new Set()); reload(); }
  };
  // Tous les brouillards des filtres affichés, toutes pages : par lots, avec reprise si le proxy coupe un appel (502, 503, 504)
  const [validation, setValidation] = useState<{ faites: number; total: number } | null>(null);
  const [okTout, setOkTout] = useState<string | null>(null);
  const toutValider = async () => {
    const total = data?.brouillards ?? 0;
    const filtres = parametres(f) as Record<string, string>;
    const portee = Object.keys(filtres).length ? " correspondant aux filtres" : "";
    if (!total || !window.confirm(`Valider les ${total} écriture(s) en brouillard${portee} ? Elles recevront un numéro définitif et ne pourront plus être modifiées (correction par contre-passation).`)) return;
    setErr(null); setOkTout(null); setValidation({ faites: 0, total });
    let faites = 0; let coupures = 0;
    const pause = (ms: number) => new Promise((ok) => setTimeout(ok, ms));
    try {
      for (;;) {
        try {
          const r = await api.post<any>("/comptabilite/ecritures/valider-tout", { ...filtres, dureeMaxSecondes: 8 });
          coupures = 0;
          if (r.enCours) { await pause(3000); continue; }
          faites += r.validees;
          setValidation({ faites, total });
          if (r.restantes <= 0 || r.validees === 0) break;
        } catch (e: any) {
          const coupure = !(e instanceof ApiError) || [502, 503, 504].includes(e.status);
          if (!coupure || ++coupures > 6) { setErr(coupure ? "Le serveur ne répond plus : relancez la validation (les écritures déjà validées le restent)." : e.message); break; }
          await pause(4000 * coupures);
          const d = await api.get<any>(`/comptabilite/ecritures${qs({ ...filtres, page: 1 })}`).catch(() => null);
          if (d) { faites = Math.max(faites, total - (d.brouillards ?? 0)); setValidation({ faites, total }); if (!d.brouillards) break; }
        }
      }
    } finally {
      setValidation(null); setSel(new Set());
      if (faites) setOkTout(`${faites} écriture(s) validée(s).`);
      reload();
    }
  };
  return (
    <div className="comptabilite">
      <Entete titre="Écritures comptables">
        <a className="btn" href={`/api/comptabilite/export.csv${qs({ du: f.du || debutAnnee(), au: f.au || today() })}`}>Exporter (CSV)</a>
        <button className="btn primaire d-creer" onClick={() => setEdition("nouvelle")}>+ Écriture</button>
      </Entete>
      <BarreFiltres champs={champs} f={f} setF={setF} />
      <Erreur msg={error ?? err} />
      {okTout && <div className="alerte succes">{okTout}</div>}
      {brouillards.length > 0 && (
        <div className="actions compta-barre">
          <button className="btn d-modifier" disabled={sel.size === 0} onClick={() => valider([...sel])}>Valider la sélection ({sel.size})</button>
          <button className="btn d-modifier" onClick={() => valider(brouillards.map((e) => e.id))}>Valider les {brouillards.length} brouillards de la page</button>
          {(data?.brouillards ?? 0) > brouillards.length && (
            <button className="btn primaire d-modifier" disabled={!!validation} onClick={toutValider}
              title="Toutes les pages, selon les filtres affichés">
              {validation ? `Validation… ${validation.faites} / ${validation.total}` : `Valider tous les brouillards (${data!.brouillards})`}
            </button>
          )}
        </div>
      )}
      <table className="table">
        <thead><tr><th></th><th>N°</th><th>Jnl</th><th>Date</th><th>Libellé</th><th>Origine</th><th className="num">Débit</th><th className="num">Crédit</th><th>Statut</th><th></th></tr></thead>
        <tbody>
          {data?.items.map((e) => (
            <EcritureLigne key={e.id} e={e} ouverte={ouverte === e.id} onOuvrir={() => setOuverte(ouverte === e.id ? null : e.id)}
              coche={sel.has(e.id)} onCocher={() => basculer(e.id)} onModifier={() => setEdition(e)} setErr={setErr} reload={reload} />
          ))}
          {data?.items.length === 0 && <tr><td colSpan={10} className="doux">Aucune écriture. Comptabilisez les pièces depuis le tableau de bord ou saisissez une écriture.</td></tr>}
        </tbody>
      </table>
      {data && <Pagination page={page} total={data.total} taille={50} onPage={setPage} />}
      {edition && <SaisieEcriture ecriture={edition === "nouvelle" ? null : edition} journaux={journaux ?? []} onClose={() => setEdition(null)} onSaved={() => { setEdition(null); reload(); }} />}
    </div>
  );
}

function EcritureLigne({ e, ouverte, onOuvrir, coche, onCocher, onModifier, setErr, reload }: {
  e: Ecriture; ouverte: boolean; onOuvrir: () => void; coche: boolean; onCocher: () => void; onModifier: () => void; setErr: (m: string | null) => void; reload: () => void;
}) {
  const lien = e.sourceId && LIENS_SOURCE[e.source]?.(e.sourceId);
  return (
    <>
      <tr className={ouverte ? "selection" : ""}>
        <td>{e.statut === "Brouillard" && <input type="checkbox" checked={coche} onChange={onCocher} aria-label="Sélectionner" />}</td>
        <td><button className="btn lien" onClick={onOuvrir}>{e.numero ?? `#${e.id}`}</button></td>
        <td>{e.journal}</td><td>{date(e.date)}</td><td>{e.libelle}</td>
        <td>{lien ? <Link to={lien}>{SOURCES[e.source] ?? e.source}</Link> : SOURCES[e.source] ?? e.source}</td>
        <td className="num">{money(e.totalDebit)}</td><td className="num">{money(e.totalCredit)}</td>
        <td><span className={`badge ${e.statut === "Validee" ? "vert" : "orange"}`}>{e.statut === "Validee" ? "Validée" : "Brouillard"}</span></td>
        <td className="compta-actions">
          {e.statut === "Brouillard" && e.source === "Manuelle" && <button className="btn lien d-modifier" title="Modifier" onClick={onModifier}>✎</button>}
          {e.statut === "Brouillard" && <button className="btn lien d-supprimer" title="Supprimer" onClick={async () => {
            if (await action(() => api.del(`/comptabilite/ecritures/${e.id}`).then(() => true), setErr, "Supprimer cette écriture en brouillard ? Une pièce de l'ERP pourra être recomptabilisée.")) reload();
          }}>✕</button>}
          {e.statut === "Validee" && e.source !== "ContrePassation" && <button className="btn lien d-modifier" title="Contre-passer" onClick={async () => {
            if (await action(() => api.post(`/comptabilite/ecritures/${e.id}/contre-passer`, { date: today() }), setErr, "Contre-passer cette écriture (écriture inverse datée d'aujourd'hui) ?")) reload();
          }}>↺</button>}
        </td>
      </tr>
      {ouverte && (
        <tr className="compta-detail"><td></td><td colSpan={9}>
          <table className="table compacte">
            <thead><tr><th>Compte</th><th>Auxiliaire</th><th>Libellé</th><th className="num">Débit</th><th className="num">Crédit</th><th>Lettrage</th></tr></thead>
            <tbody>{e.lignes.map((l) => (
              <tr key={l.id}><td><Link to={`/comptabilite/grand-livre?compte=${l.compteCode}`}>{l.compteCode}</Link></td>
                <td>{l.tierId ? <Link to={`/comptabilite/grand-livre?tierId=${l.tierId}&compte=`}>{l.auxiliaire}</Link> : null}</td><td>{l.libelle}</td><td className="num"><M v={l.debit} /></td><td className="num"><M v={l.credit} /></td><td>{l.lettrage}</td></tr>
            ))}</tbody>
          </table>
          {e.reference && <p className="doux">Référence : {e.reference}</p>}
        </td></tr>
      )}
    </>
  );
}

type LigneSaisie = { compte: string; libelle: string; debit: number; credit: number; tierId?: number | null; tiers?: string };

function SaisieEcriture({ ecriture, journaux, onClose, onSaved }: { ecriture: Ecriture | null; journaux: Journal[]; onClose: () => void; onSaved: () => void }) {
  const { data: plan } = useLoad<Compte[]>("/comptabilite/plan");
  const [e, setE] = useState({ journal: ecriture?.journal ?? "OD", date: ecriture?.date ?? today(), libelle: ecriture?.libelle ?? "", reference: ecriture?.reference ?? "" });
  const [lignes, setLignes] = useState<LigneSaisie[]>(ecriture?.lignes.map((l) => ({ compte: l.compteCode, libelle: l.libelle, debit: l.debit, credit: l.credit, tierId: l.tierId, tiers: l.auxiliaire ?? "" }))
    ?? [{ compte: "", libelle: "", debit: 0, credit: 0 }, { compte: "", libelle: "", debit: 0, credit: 0 }]);
  const [err, setErr] = useState<string | null>(null);
  const b = bind(e, setE);
  const td = r3(lignes.reduce((s, l) => s + (l.debit || 0), 0)), tc = r3(lignes.reduce((s, l) => s + (l.credit || 0), 0));
  const ecart = r3(td - tc);
  const { data: pc } = useLoad<any>("/comptabilite/parametres");
  const fournisseurPrefixe = pc?.fournisseurs ?? "401";
  const imputables = useMemo(() => (plan ?? []).filter((c) => !c.titre && c.actif), [plan]);
  const maj = (i: number, v: Partial<LigneSaisie>) => setLignes(lignes.map((l, j) => j === i ? { ...l, ...v } : l));
  const equilibrer = (i: number) => {
    const autre = r3(lignes.filter((_, j) => j !== i).reduce((s, l) => s + (l.debit || 0) - (l.credit || 0), 0));
    maj(i, autre > 0 ? { debit: 0, credit: autre } : { debit: -autre, credit: 0 });
  };
  const enregistrer = async () => {
    const corps = { ...e, reference: e.reference || null, lignes: lignes.filter((l) => l.compte || l.debit || l.credit).map((l) => ({ compte: l.compte, libelle: l.libelle || null, debit: l.debit, credit: l.credit, tierId: l.tierId ?? null })) };
    const r = await action(() => ecriture ? api.put(`/comptabilite/ecritures/${ecriture.id}`, corps) : api.post("/comptabilite/ecritures", corps), setErr);
    if (r) onSaved();
  };
  return (
    <Modal titre={ecriture ? "Modifier l'écriture" : "Nouvelle écriture"} onClose={onClose} large>
      <div className="form-grille">
        <Field label="Journal"><select {...b.select("journal", false)}>{journaux.map((j) => <option key={j.id} value={j.code}>{j.code} — {j.libelle}</option>)}</select></Field>
        <Field label="Date"><input {...b.date("date")} /></Field>
        <Field label="Libellé" large><input {...b.text("libelle")} /></Field>
        <Field label="Référence (pièce)"><input {...b.text("reference")} /></Field>
      </div>
      <datalist id="comptes-imputables">{imputables.map((c) => <option key={c.id} value={c.code}>{c.libelle}</option>)}</datalist>
      <table className="table edit">
        <thead><tr><th>Compte</th><th>Tiers (auxiliaire)</th><th>Libellé de ligne</th><th className="num">Débit</th><th className="num">Crédit</th><th></th></tr></thead>
        <tbody>{lignes.map((l, i) => (
          <tr key={i}>
            <td><input list="comptes-imputables" value={l.compte} onChange={(ev) => maj(i, { compte: ev.target.value.trim() })} />
              <small className="doux">{plan?.find((c) => c.code === l.compte)?.libelle}</small></td>
            <td>{plan?.find((c) => c.code === l.compte)?.lettrable || l.tierId
              ? <TierPicker value={l.tierId ?? null} label={l.tiers ?? ""} type={l.compte.startsWith(fournisseurPrefixe) ? "fournisseur" : "client"}
                  onChange={(t) => maj(i, { tierId: t.id, tiers: `${t.code} — ${t.raisonSociale}` })} />
              : <small className="doux">—</small>}</td>
            <td><input value={l.libelle} placeholder={e.libelle} onChange={(ev) => maj(i, { libelle: ev.target.value })} /></td>
            <td><input type="number" step="0.001" min="0" value={l.debit || ""} onChange={(ev) => maj(i, { debit: Number(ev.target.value) || 0, credit: 0 })} /></td>
            <td><input type="number" step="0.001" min="0" value={l.credit || ""} onChange={(ev) => maj(i, { credit: Number(ev.target.value) || 0, debit: 0 })} /></td>
            <td><button className="btn lien" title="Solder sur cette ligne" onClick={() => equilibrer(i)}>=</button>
              <button className="btn lien" title="Retirer" disabled={lignes.length <= 2} onClick={() => setLignes(lignes.filter((_, j) => j !== i))}>✕</button></td>
          </tr>
        ))}</tbody>
        <tfoot><tr><td colSpan={2}><button className="btn lien" onClick={() => setLignes([...lignes, { compte: "", libelle: "", debit: 0, credit: 0 }])}>+ Ligne</button></td>
          <td className={ecart ? "negatif" : "positif"}>{ecart ? `Écart : ${money(ecart)}` : "Écriture équilibrée"}</td><td className="num"><b>{money(td)}</b></td><td className="num"><b>{money(tc)}</b></td><td></td></tr></tfoot>
      </table>
      <Erreur msg={err} />
      <div className="actions"><button className="btn" onClick={onClose}>Annuler</button><button className="btn primaire" disabled={ecart !== 0 || td === 0 || !e.libelle.trim()} onClick={enregistrer}>Enregistrer en brouillard</button></div>
    </Modal>
  );
}

// ------------------------------------------------------------------ Grand livre et lettrage
export function ComptaGrandLivre() {
  const [sp] = useSearchParams();
  const defauts = { compte: sp.get("tierId") ? "" : "411", du: debutAnnee(), au: today() };
  const [f, setF] = useFiltres(defauts);
  const tierId = Number(f.tierId) || null;
  const { data, error, reload } = useLoad<any>(f.compte || tierId ? `/comptabilite/grand-livre${qs(parametres(f))}` : null);
  const { data: journaux } = useLoad<Journal[]>("/comptabilite/journaux");
  const champs: ChampFiltre[] = [
    { type: "dates", du: "du", au: "au", label: "Période" },
    { type: "texte", cle: "compte", label: "Compte", placeholder: "Préfixe, ex. 411" },
    { type: "tiers", cle: "tierId", label: "Tiers (auxiliaire)", tiers: "tous" },
    { type: "select", cle: "journal", label: "Journal", tous: "Tous les journaux", options: (journaux ?? []).map((j) => [j.code, `${j.code} — ${j.libelle}`] as [string, string]) },
    { type: "select", cle: "lettrage", label: "Lettrage", tous: "Lettrées et non lettrées", options: [["non", "Non lettrées"], ["lettrees", "Lettrées"]] },
    { type: "montants", min: "montantMin", max: "montantMax", label: "Montant" },
    { type: "texte", cle: "q", label: "Recherche", placeholder: "Libellé, n° d'écriture, auxiliaire…", large: true },
    { type: "case", cle: "brouillard", label: "Inclure le brouillard" },
  ];
  const [sel, setSel] = useState<Set<number>>(new Set());
  const [err, setErr] = useState<string | null>(null);
  const lignesSel = (data?.comptes ?? []).flatMap((c: any) => c.lignes).filter((l: any) => sel.has(l.id));
  const ecartSel = r3(lignesSel.reduce((s: number, l: any) => s + l.debit - l.credit, 0));
  const lettrer = async () => {
    if (await action(() => api.post("/comptabilite/lettrage", { lignes: [...sel] }), setErr)) { setSel(new Set()); reload(); }
  };
  return (
    <div className="comptabilite">
      <Entete titre={tierId ? "Grand livre auxiliaire" : "Grand livre"}>{tierId && <Link className="btn" to="/comptabilite/grand-livre">Grand livre général</Link>}</Entete>
      <BarreFiltres champs={champs} f={f} setF={setF} defauts={defauts} />
      <Erreur msg={error ?? err} />
      {sel.size > 0 && (
        <div className="actions compta-barre">
          <span>{sel.size} ligne(s) — écart {money(ecartSel)}</span>
          <button className="btn primaire d-modifier" disabled={ecartSel !== 0 || sel.size < 2} onClick={lettrer}>Lettrer</button>
          <button className="btn" onClick={() => setSel(new Set())}>Désélectionner</button>
        </div>
      )}
      {data?.tiers && <Info>Tiers {data.tiers.code} — {data.tiers.nom}, compte auxiliaire <b>{data.tiers.auxiliaire}</b>. <Link to={`/tiers/${data.tiers.id}`}>Fiche du tiers</Link></Info>}
      {data && (data.reportDebit || data.reportCredit) ? <Info>Report au {date(f.du)} : débit {money(data.reportDebit)}, crédit {money(data.reportCredit)}, solde {money(data.reportDebit - data.reportCredit)}.</Info> : null}
      {data?.comptes.map((c: any) => (
        <div key={c.compte} className="carte compta-compte">
          <h2>{c.compte} — {c.libelle}</h2>
          <table className="table compacte">
            <thead><tr><th></th><th>Date</th><th>Jnl</th><th>N°</th><th>Aux.</th><th>Libellé</th><th className="num">Débit</th><th className="num">Crédit</th><th className="num">Solde</th><th>Let.</th></tr></thead>
            <tbody>{c.lignes.map((l: any) => (
              <tr key={l.id} className={l.statut === "Brouillard" ? "compta-brouillard" : ""}>
                <td>{!l.lettrage && <input type="checkbox" checked={sel.has(l.id)} aria-label="Sélectionner pour le lettrage"
                  onChange={() => setSel((s) => { const n = new Set(s); if (n.has(l.id)) n.delete(l.id); else n.add(l.id); return n; })} />}</td>
                <td>{date(l.date)}</td><td>{l.journal}</td><td>{l.numero ?? "brouillard"}</td><td>{l.auxiliaire}</td><td>{l.libelle}</td>
                <td className="num"><M v={l.debit} /></td><td className="num"><M v={l.credit} /></td><td className="num">{money(l.solde)}</td>
                <td>{l.lettrage && <button className="btn lien d-modifier" title="Délettrer" onClick={async () => {
                  if (await action(() => api.del(`/comptabilite/lettrage/${encodeURIComponent(l.lettrage)}`).then(() => true), setErr, `Délettrer ${l.lettrage} ?`)) reload();
                }}>{l.lettrage}</button>}</td>
              </tr>
            ))}</tbody>
            <tfoot><tr><td colSpan={6}>Total {c.compte}</td><td className="num"><b>{money(c.debit)}</b></td><td className="num"><b>{money(c.credit)}</b></td><td className="num"><b>{money(c.debit - c.credit)}</b></td><td></td></tr></tfoot>
          </table>
        </div>
      ))}
      {data?.comptes.length === 0 && <p className="doux">Aucun mouvement sur ce compte pour la période.</p>}
    </div>
  );
}

// ------------------------------------------------------------------ Balance
export function ComptaBalance() {
  const [f, setF] = useState<any>({ du: debutAnnee(), au: today(), niveau: "", brouillard: false });
  const { data, error } = useLoad<any>(`/comptabilite/balance${qs(f)}`);
  const b = bind(f, setF);
  return (
    <div className="comptabilite">
      <Entete titre="Balance générale" />
      <Periode f={f} setF={setF}>
        <label>Niveau <select {...b.select("niveau")}><option value="">Comptes détaillés</option><option value="1">Classes</option><option value="2">2 chiffres</option><option value="3">3 chiffres</option></select></label>
      </Periode>
      <Erreur msg={error} />
      {data && !data.equilibree && <div className="alerte erreur">Balance déséquilibrée : vérifiez les écritures.</div>}
      <table className="table">
        <thead><tr><th>Compte</th><th>Libellé</th><th className="num">Mouvements débit</th><th className="num">Mouvements crédit</th><th className="num">Solde débiteur</th><th className="num">Solde créditeur</th></tr></thead>
        <tbody>{data?.lignes.map((l: any) => (
          <tr key={l.code}><td><Link to={`/comptabilite/grand-livre?compte=${l.code}`}>{l.code}</Link></td><td>{l.libelle}</td>
            <td className="num"><M v={l.debit} /></td><td className="num"><M v={l.credit} /></td><td className="num"><M v={l.soldeDebiteur} /></td><td className="num"><M v={l.soldeCrediteur} /></td></tr>
        ))}</tbody>
        {data && <tfoot><tr><td colSpan={2}><b>Totaux</b></td><td className="num"><b>{money(data.totaux.debit)}</b></td><td className="num"><b>{money(data.totaux.credit)}</b></td>
          <td className="num"><b>{money(data.totaux.soldeDebiteur)}</b></td><td className="num"><b>{money(data.totaux.soldeCrediteur)}</b></td></tr></tfoot>}
      </table>
    </div>
  );
}

// ------------------------------------------------------------------ Bilan et état de résultat
function Rubriques({ titre, rubriques, total }: { titre: string; rubriques: any[]; total: number }) {
  return (
    <table className="table compacte compta-etat">
      <thead><tr><th>{titre}</th><th className="num">Montant</th></tr></thead>
      <tbody>{rubriques.map((r) => (
        <RubriqueLignes key={r.rubrique} r={r} />
      ))}</tbody>
      <tfoot><tr><td><b>Total {titre.toLowerCase()}</b></td><td className="num"><b>{money(total)}</b></td></tr></tfoot>
    </table>
  );
}

function RubriqueLignes({ r }: { r: any }) {
  const [ouvert, setOuvert] = useState(false);
  return (
    <>
      <tr className="compta-rubrique" onClick={() => setOuvert(!ouvert)}><td>{ouvert ? "▾" : "▸"} {r.rubrique}</td><td className="num">{money(r.montant)}</td></tr>
      {ouvert && r.comptes.map((c: any, i: number) => (
        <tr key={i} className="compta-sous"><td>{c.code ? <Link to={`/comptabilite/grand-livre?compte=${c.code}`}>{c.code}</Link> : null} {c.libelle}</td><td className="num">{money(c.montant)}</td></tr>
      ))}
    </>
  );
}

export function ComptaEtats() {
  const [onglet, setOnglet] = useState<"bilan" | "resultat">("bilan");
  const [f, setF] = useState<any>({ du: debutAnnee(), au: today(), brouillard: false });
  const { data: bilan, error: e1 } = useLoad<any>(onglet === "bilan" ? `/comptabilite/bilan${qs({ au: f.au, brouillard: f.brouillard })}` : null);
  const { data: res, error: e2 } = useLoad<any>(onglet === "resultat" ? `/comptabilite/resultat${qs(f)}` : null);
  const p = usePlan();
  return (
    <div className="comptabilite">
      <Entete titre={p.jo ? "États financiers (IAS 1)" : "États financiers (NC 01)"}><button className="btn" onClick={() => window.print()}>Imprimer</button></Entete>
      <div className="onglets">
        <button className={onglet === "bilan" ? "actif" : ""} onClick={() => setOnglet("bilan")}>{p.jo ? "État de la situation financière" : "Bilan"}</button>
        <button className={onglet === "resultat" ? "actif" : ""} onClick={() => setOnglet("resultat")}>{p.jo ? "État du résultat" : "État de résultat"}</button>
      </div>
      {onglet === "bilan" ? <Periode f={{ au: f.au, brouillard: f.brouillard }} setF={(v) => setF({ ...f, ...v })} /> : <Periode f={f} setF={setF} />}
      <Erreur msg={e1 ?? e2} />
      {onglet === "bilan" && bilan && (
        <>
          {!bilan.equilibre && <div className="alerte attention">Le bilan n'est pas équilibré : actif {money(bilan.totalActif)}, capitaux propres et passifs {money(bilan.totalCapitauxEtPassif)}. Vérifiez les à-nouveaux et les comptes de tiers.</div>}
          <div className="compta-colonnes">
            <Rubriques titre="Actifs" rubriques={bilan.actif} total={bilan.totalActif} />
            <div>
              <Rubriques titre="Capitaux propres" rubriques={bilan.capitauxPropres} total={bilan.totalCapitauxPropres} />
              <Rubriques titre="Passifs" rubriques={bilan.passif} total={bilan.totalPassif} />
              <div className="kpi"><span>Total capitaux propres et passifs</span><b>{money(bilan.totalCapitauxEtPassif)} {p.devise}</b></div>
            </div>
          </div>
        </>
      )}
      {onglet === "resultat" && res && (
        <>
          <table className="table compacte compta-etat">
            <thead><tr><th>Rubrique</th><th className="num">Montant</th></tr></thead>
            <tbody>{res.rubriques.map((r: any) => <RubriqueLignes key={r.rubrique} r={r} />)}</tbody>
            <tfoot>
              <tr><td>Total des produits</td><td className="num">{money(res.produits)}</td></tr>
              <tr><td>Total des charges</td><td className="num">{money(-res.charges)}</td></tr>
              <tr><td><b>{res.resultat >= 0 ? "Résultat net : bénéfice" : "Résultat net : perte"}</b></td><td className={`num ${res.resultat < 0 ? "negatif" : "positif"}`}><b>{money(res.resultat)} {p.devise}</b></td></tr>
            </tfoot>
          </table>
          <p className="doux">Charges en négatif, produits en positif, par rubrique de l'état de résultat.</p>
        </>
      )}
    </div>
  );
}

// ------------------------------------------------------------------ Déclaration de taxe (TVA / GST)
export function ComptaTva() {
  const d = new Date();
  const debutMois = new Date(d.getFullYear(), d.getMonth() - 1, 1);
  const finMois = new Date(d.getFullYear(), d.getMonth(), 0);
  const iso = (x: Date) => `${x.getFullYear()}-${String(x.getMonth() + 1).padStart(2, "0")}-${String(x.getDate()).padStart(2, "0")}`;
  const [f, setF] = useState<any>({ du: iso(debutMois), au: iso(finMois), brouillard: false });
  const { data, error, reload } = useLoad<any>(`/comptabilite/tva${qs(f)}`);
  const [err, setErr] = useState<string | null>(null);
  const p = usePlan();
  return (
    <div className="comptabilite">
      <Entete titre={p.jo ? "Déclaration de la taxe générale sur les ventes" : "Déclaration de TVA"} />
      <Periode f={f} setF={setF} />
      <Erreur msg={error ?? err} />
      {data && (
        <div className="carte">
          <table className="table compacte compta-etat">
            <tbody>
              <tr><td>Chiffre d'affaires HT (ventes et point de vente)</td><td className="num">{money(data.chiffreAffairesHt)}</td></tr>
              <tr className="fort"><td>{p.taxe} collectée</td><td className="num">{money(data.collectee)}</td></tr>
              {data.detailCollectee?.map((x: any) => <tr key={x.compte} className="compta-sous"><td>{x.compte} — {x.libelle}</td><td className="num">{money(x.montant)}</td></tr>)}
              <tr className="fort"><td>{p.taxe} déductible</td><td className="num">{money(-data.deductible)}</td></tr>
              {data.detailDeductible?.map((x: any) => <tr key={x.compte} className="compta-sous"><td>{x.compte} — {x.libelle}</td><td className="num">{money(-x.montant)}</td></tr>)}
              {data.aPayer > 0 && <tr><td><b>{p.taxe} à payer</b></td><td className="num negatif"><b>{money(data.aPayer)} {p.devise}</b></td></tr>}
              {data.credit > 0 && <tr><td><b>Crédit de {p.taxe} reportable</b></td><td className="num positif"><b>{money(data.credit)} {p.devise}</b></td></tr>}
            </tbody>
          </table>
          <p className="doux">{p.jo
            ? "Déclaration bimestrielle auprès de l'ISTD (taux général 16 %). Les montants proviennent des écritures des comptes de taxe."
            : "Déclaration mensuelle auprès de la recette des finances (taux 19 %, 13 %, 7 %). Les montants proviennent des écritures des comptes 4367x."}</p>
          <div className="actions"><button className="btn primaire d-creer" onClick={async () => {
            if (await action(() => api.post("/comptabilite/tva/liquider", { du: f.du, au: f.au }), setErr, `Passer l'écriture de liquidation (journal OD au ${date(f.au)}) ?`)) reload();
          }}>Passer l'écriture de liquidation</button></div>
        </div>
      )}
    </div>
  );
}

// ------------------------------------------------------------------ Plan comptable, exercices, paramètres
export function ComptaPlan() {
  const [onglet, setOnglet] = useState<"plan" | "exercices" | "parametres">("plan");
  return (
    <div className="comptabilite">
      <Entete titre="Plan comptable et organisation" />
      <div className="onglets">
        <button className={onglet === "plan" ? "actif" : ""} onClick={() => setOnglet("plan")}>Plan comptable</button>
        <button className={onglet === "exercices" ? "actif" : ""} onClick={() => setOnglet("exercices")}>Exercices et clôture</button>
        <button className={onglet === "parametres" ? "actif" : ""} onClick={() => setOnglet("parametres")}>Comptes de comptabilisation</button>
      </div>
      {onglet === "plan" ? <PlanComptable /> : onglet === "exercices" ? <Exercices /> : <ParametresComptes />}
    </div>
  );
}

function PlanComptable() {
  const { data, error, reload } = useLoad<Compte[]>("/comptabilite/plan");
  const [q, setQ] = useState("");
  const [edit, setEdit] = useState<Partial<Compte> | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const liste = (data ?? []).filter((c) => !q || c.code.startsWith(q) || c.libelle.toLowerCase().includes(q.toLowerCase()));
  const b = bind<any>(edit ?? {}, setEdit as any);
  const enregistrer = async () => {
    const corps = { code: edit!.code, libelle: edit!.libelle, libelleArabe: edit!.libelleArabe || null, nature: edit!.nature || null, rubrique: edit!.rubrique || null, lettrable: !!edit!.lettrable, actif: edit!.actif !== false };
    if (await action(() => edit!.id ? api.put(`/comptabilite/plan/${edit!.id}`, corps) : api.post("/comptabilite/plan", corps), setErr)) { setEdit(null); invaliderComptes(); reload(); }
  };
  return (
    <>
      <div className="filtres"><input placeholder="Code ou libellé…" value={q} onChange={(e) => setQ(e.target.value)} />
        <button className="btn primaire d-creer" onClick={() => setEdit({ actif: true })}>+ Compte</button></div>
      <Erreur msg={error} />
      <table className="table compacte">
        <thead><tr><th>Code</th><th>Libellé</th><th>Nature</th><th>Rubrique</th><th>Lettrable</th><th></th></tr></thead>
        <tbody>{liste.map((c) => (
          <tr key={c.id} className={c.titre ? "compta-rubrique" : ""}>
            <td style={{ paddingInlineStart: 8 + (c.code.length - 1) * 10 }}>{c.code}</td>
            <td>{c.libelle}{c.libelleArabe && <small className="doux" dir="rtl"> — {c.libelleArabe}</small>}{!c.actif && <span className="badge"> inactif</span>}</td>
            <td>{NATURES[c.nature]}</td><td className="doux">{c.rubrique}</td><td>{c.lettrable ? "oui" : ""}</td>
            <td><button className="btn lien d-modifier" onClick={() => setEdit(c)}>✎</button></td>
          </tr>
        ))}</tbody>
      </table>
      {edit && (
        <Modal titre={edit.id ? `Compte ${edit.code}` : "Nouveau compte"} onClose={() => setEdit(null)}>
          <div className="form-grille">
            <Field label="Code" aide="Sous-compte : la nature et la rubrique du compte parent sont reprises si vous les laissez vides."><input {...b.text("code")} /></Field>
            <Field label="Libellé" large><input {...b.text("libelle")} /></Field>
            <Field label="Libellé arabe"><input dir="rtl" {...b.text("libelleArabe")} /></Field>
            <Field label="Nature"><select {...b.select("nature", false)}><option value="">(celle du parent)</option>{Object.entries(NATURES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
            <Field label="Rubrique des états" large><input placeholder="(celle du parent)" {...b.text("rubrique")} /></Field>
            <Field label="Options"><label><input {...b.check("lettrable")} /> Lettrable (tiers)</label><label><input type="checkbox" checked={edit.actif !== false} onChange={(e) => setEdit({ ...edit, actif: e.target.checked })} /> Actif</label></Field>
          </div>
          <Erreur msg={err} />
          <div className="actions"><button className="btn" onClick={() => setEdit(null)}>Annuler</button><button className="btn primaire" onClick={enregistrer}>Enregistrer</button></div>
        </Modal>
      )}
    </>
  );
}

function Exercices() {
  const { data, error, reload } = useLoad<Exercice[]>("/comptabilite/exercices");
  const [err, setErr] = useState<string | null>(null);
  const [verrou, setVerrou] = useState<Record<number, string>>({});
  const dernier = data?.[0];
  const creerSuivant = async () => {
    const iso = (x: Date) => `${x.getFullYear()}-${String(x.getMonth() + 1).padStart(2, "0")}-${String(x.getDate()).padStart(2, "0")}`;
    const debut = dernier ? new Date(dernier.fin + "T00:00:00") : new Date(new Date().getFullYear() - 1, 11, 31);
    debut.setDate(debut.getDate() + 1);
    const fin = new Date(debut.getFullYear() + 1, debut.getMonth(), debut.getDate() - 1);
    if (await action(() => api.post("/comptabilite/exercices", { code: "", debut: iso(debut), fin: iso(fin) }), setErr)) reload();
  };
  return (
    <>
      <Info>Clôture : les écritures en brouillard doivent être validées. Le résultat est viré au compte de résultat de l'exercice et les comptes de bilan sont reportés en à-nouveaux sur l'exercice suivant, qui doit exister.</Info>
      <Erreur msg={error ?? err} />
      <div className="actions"><button className="btn d-creer" onClick={creerSuivant}>+ Exercice suivant</button></div>
      <table className="table">
        <thead><tr><th>Exercice</th><th>Du</th><th>Au</th><th>Statut</th><th>Verrouillé jusqu'au</th><th></th></tr></thead>
        <tbody>{data?.map((e) => (
          <tr key={e.id}>
            <td>{e.code}</td><td>{date(e.debut)}</td><td>{date(e.fin)}</td>
            <td>{e.statut === "Cloture" ? <span className="badge vert">Clôturé le {date(e.clotureLe?.slice(0, 10))}</span> : <span className="badge orange">Ouvert</span>}</td>
            <td>{e.statut === "Ouvert" ? <span className="compta-verrou"><input type="date" min={e.debut} max={e.fin} value={verrou[e.id] ?? e.verrouilleJusquau ?? ""} onChange={(ev) => setVerrou({ ...verrou, [e.id]: ev.target.value })} />
              <button className="btn petit d-modifier" disabled={!verrou[e.id]} onClick={async () => {
                if (await action(() => api.post(`/comptabilite/exercices/${e.id}/verrouiller`, { jusquau: verrou[e.id] }), setErr)) reload();
              }}>Verrouiller</button></span> : date(e.verrouilleJusquau)}</td>
            <td>{e.statut === "Ouvert" && <button className="btn d-modifier" onClick={async () => {
              const r: any = await action(() => api.post(`/comptabilite/exercices/${e.id}/cloturer`), setErr, `Clôturer définitivement l'exercice ${e.code} ? Cette opération est irréversible.`);
              if (r) { window.alert(`Exercice clôturé. Résultat ${money(r.resultat)} viré au compte ${r.compte} ; ${r.comptesReportes} compte(s) reporté(s) en à-nouveaux.`); reload(); }
            }}>Clôturer</button>}</td>
          </tr>
        ))}</tbody>
      </table>
    </>
  );
}

const LIBELLES_PARAM: [string, string][] = [
  ["clients", "Clients"], ["fournisseurs", "Fournisseurs"], ["ventesMarchandises", "Ventes de marchandises"], ["ventesServices", "Prestations de services"],
  ["achats", "Achats de marchandises (stockés)"], ["achatsNonStockes", "Achats non stockés (par défaut)"], ["tvaCollectee", "Taxe collectée"], ["tvaDeductible", "Taxe déductible"],
  ["tvaAPayer", "Taxe à payer"], ["creditTva", "Crédit de taxe"], ["timbreVentes", "Timbre fiscal sur ventes"], ["timbreAchats", "Timbre fiscal sur achats"],
  ["retenueSubie", "Retenues à la source subies"], ["retenueOperee", "Retenues à la source opérées"], ["banque", "Banque"], ["caisse", "Caisse"],
  ["valeursEncaissement", "Chèques et effets à encaisser"], ["salaires", "Salaires bruts"], ["chargesSociales", "Charges sociales patronales"], ["taxesSalaires", "Taxes sur salaires (charge)"],
  ["personnelRemunerations", "Personnel : rémunérations dues"], ["personnelAvances", "Personnel : avances et retenues"], ["organismesSociaux", "Organismes sociaux"],
  ["impotsRetenusSalaires", "Impôt retenu sur salaires"], ["taxesSalairesAPayer", "Taxes sur salaires à payer"], ["resultatBeneficiaire", "Résultat bénéficiaire"],
  ["resultatDeficitaire", "Résultat déficitaire"], ["resultatsReportes", "Résultats reportés"],
];

function ParametresComptes() {
  const { data, error, setData } = useLoad<any>("/comptabilite/parametres");
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState(false);
  if (!data) return <Erreur msg={error} />;
  return (
    <div className="carte">
      <p className="doux">Plan {data.plan === "JO" ? "jordanien (IFRS)" : "tunisien (NC 01)"}. Les catégories de charges des factures fournisseurs gardent leur propre compte lorsqu'il appartient au plan.</p>
      <div className="form-grille">
        {LIBELLES_PARAM.map(([k, l]) => <Field key={k} label={l}><CompteSelect value={data[k]} onChange={(v) => setData({ ...data, [k]: v ?? "" })} /></Field>)}
      </div>
      <Erreur msg={err} />
      {ok && <div className="alerte succes">Paramètres enregistrés.</div>}
      <div className="actions"><button className="btn primaire d-modifier" onClick={async () => {
        setOk(false);
        const r = await action(() => api.put("/comptabilite/parametres", data), setErr);
        if (r) { setData(r); setOk(true); }
      }}>Enregistrer</button></div>
    </div>
  );
}

// ------------------------------------------------------------------ Comptes auxiliaires (balance par tiers)
export function ComptaAuxiliaires() {
  const defauts = { du: debutAnnee(), au: today(), nonSoldes: "true" };
  const [f, setF] = useFiltres(defauts);
  const fournisseurs = f.fournisseurs === "true";
  const { data, error } = useLoad<any>(`/comptabilite/balance-auxiliaire${qs(parametres(f))}`);
  const champs: ChampFiltre[] = [
    { type: "dates", du: "du", au: "au", label: "Période" },
    { type: "tiers", cle: "tierId", label: fournisseurs ? "Fournisseur" : "Client", tiers: fournisseurs ? "fournisseur" : "client" },
    { type: "texte", cle: "q", label: "Auxiliaire ou nom", placeholder: "C00006, Ben Tounsi…" },
    { type: "select", cle: "collectif", label: "Collectif", tous: "Tous", options: (data?.collectifs ?? []).map((c: string) => [c, c] as [string, string]) },
    { type: "select", cle: "sens", label: "Solde", tous: "Tous les soldes", options: [["debiteurs", "Débiteurs"], ["crediteurs", "Créditeurs"], ["soldes", "Soldés"]] },
    { type: "montants", min: "soldeMin", max: "soldeMax", label: "Montant du solde" },
    { type: "case", cle: "nonSoldes", label: "Comptes non soldés seulement" },
    { type: "case", cle: "brouillard", label: "Inclure le brouillard" },
  ];
  // Changer d'onglet garde la période et les cases, pas le tiers choisi
  const onglet = (fr: boolean) => setF({ ...f, fournisseurs: fr ? "true" : "", tierId: "", tierIdNom: "", collectif: "" });
  return (
    <div className="comptabilite">
      <Entete titre="Comptes auxiliaires" />
      <div className="onglets">
        <button className={!fournisseurs ? "actif" : ""} onClick={() => onglet(false)}>Clients</button>
        <button className={fournisseurs ? "actif" : ""} onClick={() => onglet(true)}>Fournisseurs</button>
      </div>
      <BarreFiltres champs={champs} f={f} setF={setF} defauts={defauts} />
      <Erreur msg={error} />
      {data && <p className="doux">Comptes collectifs : {data.collectifs.join(", ")}. Cliquez sur un tiers pour ouvrir son grand livre auxiliaire et lettrer.</p>}
      <table className="table">
        <thead><tr><th>Auxiliaire</th><th>Tiers</th><th>Collectif</th><th className="num">Débit</th><th className="num">Crédit</th><th className="num">Solde débiteur</th><th className="num">Solde créditeur</th></tr></thead>
        <tbody>{data?.lignes.map((l: any) => (
          <tr key={l.tierId}>
            <td><Link to={`/comptabilite/grand-livre?tierId=${l.tierId}&compte=`}>{l.auxiliaire}</Link></td><td>{l.nom}</td><td>{l.collectif}</td>
            <td className="num"><M v={l.debit} /></td><td className="num"><M v={l.credit} /></td><td className="num"><M v={l.soldeDebiteur} /></td><td className="num"><M v={l.soldeCrediteur} /></td>
          </tr>
        ))}
        {data?.lignes.length === 0 && <tr><td colSpan={7} className="doux">Aucun compte de tiers ne correspond aux filtres.</td></tr>}</tbody>
        {data && <tfoot><tr><td colSpan={3}><b>Totaux</b></td><td className="num"><b>{money(data.totaux.debit)}</b></td><td className="num"><b>{money(data.totaux.credit)}</b></td>
          <td className="num"><b>{money(data.totaux.soldeDebiteur)}</b></td><td className="num"><b>{money(data.totaux.soldeCrediteur)}</b></td></tr></tfoot>}
      </table>
    </div>
  );
}

// ------------------------------------------------------------------ Affectation des comptes
export function ComptaAffectations() {
  const [onglet, setOnglet] = useState<"familles" | "articles" | "clients" | "fournisseurs">("familles");
  return (
    <div className="comptabilite">
      <Entete titre="Affectation des comptes" />
      <Info>Ordre d'application à la comptabilisation : <b>article</b>, puis <b>famille</b> (et ses familles parentes), puis compte par défaut des paramètres.
        Pour les tiers : compte collectif propre au tiers, sinon compte Clients / Fournisseurs ; le <b>compte auxiliaire</b> identifie le tiers dans le grand livre et la balance auxiliaires.</Info>
      <div className="onglets">
        <button className={onglet === "familles" ? "actif" : ""} onClick={() => setOnglet("familles")}>Familles d'articles</button>
        <button className={onglet === "articles" ? "actif" : ""} onClick={() => setOnglet("articles")}>Articles</button>
        <button className={onglet === "clients" ? "actif" : ""} onClick={() => setOnglet("clients")}>Clients</button>
        <button className={onglet === "fournisseurs" ? "actif" : ""} onClick={() => setOnglet("fournisseurs")}>Fournisseurs</button>
      </div>
      {onglet === "familles" ? <AffectationFamilles /> : onglet === "articles" ? <AffectationArticles /> : <AffectationTiers key={onglet} fournisseurs={onglet === "fournisseurs"} />}
    </div>
  );
}

function AffectationFamilles() {
  const { data, error, reload } = useLoad<any[]>("/comptabilite/affectations/familles");
  const [saisie, setSaisie] = useState<Record<number, { compteVente: string; compteAchat: string }>>({});
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);
  const val = (f: any) => saisie[f.id] ?? { compteVente: f.compteVente ?? "", compteAchat: f.compteAchat ?? "" };
  return (
    <>
      <Erreur msg={error ?? err} />{ok && <div className="alerte succes">{ok}</div>}
      <table className="table edit">
        <thead><tr><th>Famille</th><th>Compte de vente</th><th>Compte d'achat</th><th></th></tr></thead>
        <tbody>{data?.map((f) => {
          const v = val(f);
          const modifie = saisie[f.id] !== undefined;
          return (
            <tr key={f.id}>
              <td>{f.code} — {f.libelle}</td>
              <td><CompteSelect value={v.compteVente} natures={["Produit"]} defaut={`hérité : ${f.venteHerite}`} onChange={(x) => setSaisie({ ...saisie, [f.id]: { ...v, compteVente: x ?? "" } })} /></td>
              <td><CompteSelect value={v.compteAchat} natures={["Charge", "Actif"]} defaut={`hérité : ${f.achatHerite}`} onChange={(x) => setSaisie({ ...saisie, [f.id]: { ...v, compteAchat: x ?? "" } })} /></td>
              <td><button className="btn petit primaire d-modifier" disabled={!modifie} onClick={async () => {
                setOk(null);
                if (await action(() => api.put(`/comptabilite/affectations/familles/${f.id}`, { compteVente: v.compteVente || null, compteAchat: v.compteAchat || null }), setErr)) {
                  const n = { ...saisie }; delete n[f.id]; setSaisie(n); setOk(`Famille ${f.libelle} enregistrée.`); reload();
                }
              }}>Enregistrer</button></td>
            </tr>
          );
        })}
        {data?.length === 0 && <tr><td colSpan={4} className="doux">Aucune famille d'articles.</td></tr>}</tbody>
      </table>
    </>
  );
}

function AffectationArticles() {
  const l = useListes();
  const [f, setF] = useState<any>({ q: "", familleId: null, sansCompte: false });
  const [page, setPage] = useState(1);
  const { data, error, reload } = useLoad<any>(`/comptabilite/affectations/articles${qs({ ...f, page })}`);
  const [sel, setSel] = useState<Set<number>>(new Set());
  const [lot, setLot] = useState({ compteVente: "", compteAchat: "", vente: true, achat: false });
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);
  const b = bind(f, (v) => { setF(v); setPage(1); });
  const bl = bind<any>(lot, setLot);
  const items: any[] = data?.items ?? [];
  const tout = items.length > 0 && items.every((a) => sel.has(a.id));
  const appliquer = async (ids: number[], corps: any) => {
    setOk(null);
    const r: any = await action(() => api.post("/comptabilite/affectations/articles", { ids, ...corps }), setErr);
    if (r) { setOk(`${r.modifies} article(s) mis à jour.`); setSel(new Set()); reload(); }
  };
  return (
    <>
      <div className="filtres">
        <input placeholder="Code ou désignation…" {...b.text("q")} />
        <select {...b.select("familleId")}><option value="">Toutes familles</option>{(l?.familles ?? []).map((x: any) => <option key={x.id} value={x.id}>{x.libelle}</option>)}</select>
        <label><input {...b.check("sansCompte")} /> Sans compte propre</label>
      </div>
      <div className="carte compta-lot">
        <b>Affecter à la sélection ({sel.size})</b>
        <label><input {...bl.check("vente")} /> Vente</label>
        <CompteSelect value={lot.compteVente} natures={["Produit"]} defaut="famille ou ventes" disabled={!lot.vente} onChange={(v) => setLot({ ...lot, compteVente: v ?? "" })} />
        <label><input {...bl.check("achat")} /> Achat</label>
        <CompteSelect value={lot.compteAchat} natures={["Charge", "Actif"]} defaut="famille ou achats" disabled={!lot.achat} onChange={(v) => setLot({ ...lot, compteAchat: v ?? "" })} />
        <button className="btn primaire d-modifier" disabled={sel.size === 0 || (!lot.vente && !lot.achat)}
          onClick={() => appliquer([...sel], { compteVente: lot.compteVente || null, compteAchat: lot.compteAchat || null, vente: lot.vente, achat: lot.achat })}>Appliquer</button>
      </div>
      <Erreur msg={error ?? err} />{ok && <div className="alerte succes">{ok}</div>}
      <table className="table edit">
        <thead><tr><th><input type="checkbox" checked={tout} aria-label="Tout sélectionner" onChange={() => setSel(tout ? new Set() : new Set(items.map((a) => a.id)))} /></th>
          <th>Article</th><th>Famille</th><th>Compte de vente</th><th>Compte d'achat</th></tr></thead>
        <tbody>{items.map((a) => (
          <tr key={a.id}>
            <td><input type="checkbox" checked={sel.has(a.id)} onChange={() => setSel((s) => { const n = new Set(s); if (n.has(a.id)) n.delete(a.id); else n.add(a.id); return n; })} /></td>
            <td>{a.code} — {a.designation}{a.type === "Prestation" && <small className="doux"> (service)</small>}</td><td>{a.famille}</td>
            <td><CompteSelect value={a.compteVente} natures={["Produit"]} defaut={`hérité : ${a.venteEffectif}`} onChange={(v) => appliquer([a.id], { compteVente: v, vente: true, achat: false })} /></td>
            <td><CompteSelect value={a.compteAchat} natures={["Charge", "Actif"]} defaut={`hérité : ${a.achatEffectif}`} onChange={(v) => appliquer([a.id], { compteAchat: v, vente: false, achat: true })} /></td>
          </tr>
        ))}</tbody>
      </table>
      {data && <Pagination page={page} total={data.total} taille={50} onPage={setPage} />}
    </>
  );
}

function AffectationTiers({ fournisseurs }: { fournisseurs: boolean }) {
  const [q, setQ] = useState("");
  const [page, setPage] = useState(1);
  const { data, error, reload } = useLoad<any>(`/comptabilite/affectations/tiers${qs({ q, fournisseurs, page })}`);
  const [saisie, setSaisie] = useState<Record<number, any>>({});
  const [gen, setGen] = useState({ prefixe: fournisseurs ? "F" : "C", chiffres: 5, individuel: false });
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);
  const champ = fournisseurs ? "compteFournisseur" : "compteClient";
  const val = (t: any) => saisie[t.id] ?? { compteClient: t.compteClient ?? "", compteFournisseur: t.compteFournisseur ?? "", compteAuxiliaire: t.compteAuxiliaire ?? "" };
  const bg = bind<any>(gen, setGen);
  return (
    <>
      <div className="carte compta-lot">
        <b>Générer les comptes manquants</b>
        <label><input type="radio" checked={!gen.individuel} onChange={() => setGen({ ...gen, individuel: false })} /> Codes auxiliaires</label>
        <label><input type="radio" checked={gen.individuel} onChange={() => setGen({ ...gen, individuel: true })} /> Sous-comptes individuels du plan</label>
        {!gen.individuel && <label>Préfixe <input style={{ width: 70 }} placeholder="(code du tiers)" {...bg.text("prefixe")} /></label>}
        <label>Chiffres <input min={3} max={8} style={{ width: 60 }} {...bg.num("chiffres")} /></label>
        <button className="btn d-modifier" onClick={async () => {
          setOk(null);
          const msg = gen.individuel
            ? `Créer un sous-compte du plan pour chaque ${fournisseurs ? "fournisseur" : "client"} sans compte collectif propre ?`
            : `Attribuer un compte auxiliaire ${gen.prefixe ? `${gen.prefixe}${"0".repeat(Math.max(0, gen.chiffres - 1))}1, …` : "(code du tiers)"} aux ${fournisseurs ? "fournisseurs" : "clients"} qui n'en ont pas ?`;
          const r: any = await action(() => api.post("/comptabilite/affectations/tiers/generer", { fournisseurs, prefixe: gen.prefixe || null, chiffres: gen.chiffres, individuel: gen.individuel }), setErr, msg);
          if (r) { setOk(`${r.modifies} tiers mis à jour.`); invaliderComptes(); reload(); }
        }}>Générer</button>
      </div>
      <div className="filtres"><input placeholder="Code, nom ou auxiliaire…" value={q} onChange={(e) => { setQ(e.target.value); setPage(1); }} /></div>
      <Erreur msg={error ?? err} />{ok && <div className="alerte succes">{ok}</div>}
      <table className="table edit">
        <thead><tr><th>Tiers</th><th>Compte collectif</th><th>Compte auxiliaire</th><th className="num">Solde</th><th></th></tr></thead>
        <tbody>{data?.items.map((t: any) => {
          const v = val(t);
          return (
            <tr key={t.id}>
              <td><Link to={`/tiers/${t.id}`}>{t.code}</Link> — {t.nom}</td>
              <td><CompteSelect value={v[champ]} natures={["Actif", "Passif"]} defaut={t.collectif} onChange={(x) => setSaisie({ ...saisie, [t.id]: { ...v, [champ]: x ?? "" } })} /></td>
              <td><input placeholder={t.code} value={v.compteAuxiliaire} onChange={(e) => setSaisie({ ...saisie, [t.id]: { ...v, compteAuxiliaire: e.target.value.trim() } })} /></td>
              <td className="num"><Link to={`/comptabilite/grand-livre?tierId=${t.id}&compte=`}>{money(t.solde)}</Link></td>
              <td><button className="btn petit primaire d-modifier" disabled={!saisie[t.id]} onClick={async () => {
                setOk(null);
                if (await action(() => api.put(`/comptabilite/affectations/tiers/${t.id}`, { compteClient: v.compteClient || null, compteFournisseur: v.compteFournisseur || null, compteAuxiliaire: v.compteAuxiliaire || null }), setErr)) {
                  const n = { ...saisie }; delete n[t.id]; setSaisie(n); setOk(`${t.nom} enregistré.`); reload();
                }
              }}>Enregistrer</button></td>
            </tr>
          );
        })}</tbody>
      </table>
      {data && <Pagination page={page} total={data.total} taille={50} onPage={setPage} />}
    </>
  );
}
