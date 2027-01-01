import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../api";
import { date, money } from "../format";
import { usePeut } from "../App";
import { Erreur, Field, Info, Modal, PageHeader, action, useLoad } from "../ui";
import "./btp.css";

type TypeOs = "Demarrage" | "Arret" | "Reprise" | "Prolongation" | "Autre";
export const TYPES_OS: Record<TypeOs, string> = { Demarrage: "Démarrage", Arret: "Arrêt", Reprise: "Reprise", Prolongation: "Prolongation de délai", Autre: "Autre ordre" };
type Execution = {
  id: number; version: number; statut: string; dateDebut: string; dateFinPrevue: string; delaiContractuelJours: number; penaliteJourHt: number; penalitePlafondPct: number; montantMarcheHt: number;
  delais: { demarrage: string; finContractuelle: string; delaiJours: number; joursArret: number; joursProlongation: number; suspendu: boolean; suspenduDepuis?: string | null; joursRetard: number };
  penalitesEncouruesHt: number;
  ordres: { id: number; numero: number; type: TypeOs; date: string; objet: string; joursProlongation: number; notes?: string; creePar?: string }[];
  revision: { active: boolean; partFixe: number; moisBase?: string | null; coefficientCourant?: number | null; provisoire: boolean; erreur?: string | null;
    termes: { indexPrixId: number; code: string; libelle: string; coefficient: number; i0?: number | null; dernier?: { mois: string; valeur: number } | null }[] };
  index: { id: number; code: string; libelle: string }[];
};
const ferme = (s: string) => s === "Termine" || s === "Annule";
const mois = (d?: string | null) => (d ? d.slice(0, 7) : "");
const moisLib = (d?: string | null) => (d ? `${d.slice(5, 7)}/${d.slice(0, 4)}` : "—");

/** Onglet « Délais et révision » : délai contractuel, ordres de service, fin contractuelle et pénalités, formule de révision des prix. */
export function OngletExecution({ chantierId, onChange }: { chantierId: number; onChange: () => void }) {
  const { data: e, error, reload } = useLoad<Execution>(`/btp/chantiers/${chantierId}/execution`);
  const [err, setErr] = useState<string | null>(null);
  const [os, setOs] = useState<any>(null);
  const [delai, setDelai] = useState<string>("");
  const [rev, setRev] = useState<any>(null);
  const peut = usePeut();
  useEffect(() => {
    if (!e) return;
    setDelai(String(e.delaiContractuelJours || ""));
    setRev({ active: e.revision.active, partFixe: String(e.revision.partFixe), moisBase: mois(e.revision.moisBase), termes: e.revision.termes.map((t) => ({ indexPrixId: t.indexPrixId, coefficient: String(t.coefficient) })) });
  }, [e]);
  if (!e) return <Erreur msg={error} />;
  const modifiable = !ferme(e.statut) && peut("btp", "modifier");
  const apres = () => { reload(); onChange(); };
  const d = e.delais;
  const somme = rev ? Number(rev.partFixe || 0) + rev.termes.reduce((s: number, t: any) => s + Number(t.coefficient || 0), 0) : 0;
  return <>
    <Erreur msg={error ?? err} />
    <div className="btp-section-head"><div><h2>Délais d'exécution</h2><p className="aide">La fin contractuelle part de l'ordre de service de démarrage et ajoute le délai, les jours d'arrêt et les prolongations. Les pénalités de retard proposées dans les situations en découlent.</p></div></div>
    <div className="btp-kpis">
      <article className="btp-kpi"><div className="btp-kpi-top"><span>Démarrage</span></div><strong>{date(d.demarrage)}</strong><small>{e.ordres.some((o) => o.type === "Demarrage") ? "Ordre de service" : "Début du chantier"}</small></article>
      <article className="btp-kpi"><div className="btp-kpi-top"><span>Délai contractuel</span></div><strong>{d.delaiJours} j</strong><small>{e.delaiContractuelJours ? "Saisi au marché" : "D'après la fin prévue"}</small></article>
      <article className="btp-kpi"><div className="btp-kpi-top"><span>Arrêts / prolongations</span></div><strong>{d.joursArret} j + {d.joursProlongation} j</strong><small>{d.suspendu ? `Arrêt en cours depuis le ${date(d.suspenduDepuis)}` : "Aucun arrêt en cours"}</small></article>
      <article className={`btp-kpi${d.joursRetard > 0 ? " danger" : ""}`}><div className="btp-kpi-top"><span>Fin contractuelle</span></div><strong>{date(d.finContractuelle)}</strong><small>{d.joursRetard > 0 ? `${d.joursRetard} jour(s) de retard` : "Dans les délais"}</small></article>
      <article className={`btp-kpi${e.penalitesEncouruesHt > 0 ? " warning" : ""}`}><div className="btp-kpi-top"><span>Pénalités encourues</span></div><strong>{money(e.penalitesEncouruesHt)}</strong><small>{e.penaliteJourHt ? `${money(e.penaliteJourHt)} / jour, plafond ${e.penalitePlafondPct} %` : "Pénalité journalière non définie (onglet Marché)"}</small></article>
    </div>
    {modifiable && <div className="filtres">
      <label>Délai contractuel (jours calendaires) <input type="number" min={0} max={3650} value={delai} onChange={(x) => setDelai(x.target.value)} style={{ maxWidth: 110 }} placeholder="0 = fin prévue" /></label>
      <button className="btn" disabled={Number(delai || 0) === e.delaiContractuelJours} onClick={async () => { if (await action(() => api.put(`/btp/chantiers/${e.id}/delai`, { version: e.version, delaiContractuelJours: Number(delai || 0) }), setErr)) apres(); }}>Enregistrer le délai</button>
    </div>}

    <div className="btp-section-head"><div><h2>Ordres de service</h2><p className="aide">Démarrage, arrêt, reprise, prolongation : le démarrage fait passer le chantier en cours, l'arrêt le suspend, la reprise le relance. Seul le dernier ordre se supprime.</p></div>
      {!ferme(e.statut) && peut("btp", "creer") && <button className="btn primaire" onClick={() => setOs({ type: e.ordres.length ? (d.suspendu ? "Reprise" : "Arret") : "Demarrage", date: new Date().toISOString().slice(0, 10), objet: "", joursProlongation: "", notes: "" })}>+ Ordre de service</button>}</div>
    {!e.ordres.length ? <Info>Aucun ordre de service : le délai court à partir du début du chantier.</Info> : <div className="btp-table-wrap"><table className="table">
      <thead><tr><th>N°</th><th>Type</th><th>Date d'effet</th><th>Objet</th><th className="num">Jours</th><th>Par</th><th /></tr></thead>
      <tbody>{e.ordres.map((o, i) => <tr key={o.id}><td>{o.numero}</td><td>{TYPES_OS[o.type]}</td><td>{date(o.date)}</td><td data-no-i18n>{o.objet}{o.notes && <small className="btp-cell-sub" data-no-i18n>{o.notes}</small>}</td>
        <td className="num">{o.type === "Prolongation" ? `+${o.joursProlongation}` : ""}</td><td data-no-i18n>{o.creePar}</td>
        <td>{i === e.ordres.length - 1 && !ferme(e.statut) && peut("btp", "supprimer") && <button className="btn petit danger" onClick={async () => { if (await action(() => api.del(`/btp/chantiers/${e.id}/ordres-service/${o.id}`), setErr, `Supprimer l'ordre de service n° ${o.numero} ?`)) apres(); }}>✕</button>}</td></tr>)}</tbody></table></div>}

    <div className="btp-section-head"><div><h2>Révision des prix</h2><p className="aide">P = P0 × (a + Σ bᵢ × Iₙ / I₀) : a part fixe, bᵢ coefficients des index, I₀ au mois de base (remise de l'offre), Iₙ au mois d'exécution. Le coefficient s'applique aux travaux de chaque situation ; sans valeur publiée pour le mois, la dernière connue est retenue et la révision est marquée provisoire.</p></div>
      <Link className="btn" to="/btp/index">Index de prix</Link></div>
    {rev && <div className="carte">
      <div className="form-grille">
        <div className="field checks"><span>Marché</span><label><input type="checkbox" checked={rev.active} disabled={!modifiable} onChange={(x) => setRev({ ...rev, active: x.target.checked })} /> Prix révisables</label></div>
        {rev.active && <>
          <Field label="Part fixe (a)" aide="Souvent 0,15"><input type="number" step="0.0001" min={0} max={1} value={rev.partFixe} disabled={!modifiable} onChange={(x) => setRev({ ...rev, partFixe: x.target.value })} /></Field>
          <Field label="Mois de base (I₀)"><input type="month" value={rev.moisBase} disabled={!modifiable} onChange={(x) => setRev({ ...rev, moisBase: x.target.value })} /></Field>
        </>}
      </div>
      {rev.active && <>
        <table className="table edit"><thead><tr><th>Index</th><th className="num">Coefficient (bᵢ)</th><th className="num">I₀</th><th className="num">Dernière valeur</th><th /></tr></thead>
          <tbody>{rev.termes.map((t: any, i: number) => { const info = e.revision.termes.find((x) => x.indexPrixId === Number(t.indexPrixId)); return <tr key={i}>
            <td><select value={t.indexPrixId} disabled={!modifiable} onChange={(x) => setRev({ ...rev, termes: rev.termes.map((y: any, j: number) => j === i ? { ...y, indexPrixId: Number(x.target.value) } : y) })}>
              <option value="">— Index —</option>{e.index.map((x) => <option key={x.id} value={x.id} data-no-i18n>{x.code} — {x.libelle}</option>)}</select></td>
            <td className="num"><input type="number" step="0.0001" min={0} max={1} value={t.coefficient} disabled={!modifiable} onChange={(x) => setRev({ ...rev, termes: rev.termes.map((y: any, j: number) => j === i ? { ...y, coefficient: x.target.value } : y) })} /></td>
            <td className="num">{info?.i0 ?? "—"}</td><td className="num">{info?.dernier ? `${info.dernier.valeur} (${moisLib(info.dernier.mois)})` : "—"}</td>
            <td>{modifiable && <button className="btn lien" onClick={() => setRev({ ...rev, termes: rev.termes.filter((_: any, j: number) => j !== i) })}>✕</button>}</td></tr>; })}</tbody></table>
        {modifiable && <button className="btn" disabled={!e.index.length} title={!e.index.length ? "Créez d'abord les index dans « Index de prix »" : undefined} onClick={() => setRev({ ...rev, termes: [...rev.termes, { indexPrixId: "", coefficient: "" }] })}>+ Index</button>}
        <p className={Math.abs(somme - 1) > 0.0001 ? "erreur-champ" : "aide"}>Part fixe + coefficients = {somme.toFixed(4)} (doit valoir 1).</p>
        {e.revision.active && (e.revision.erreur ? <Info>{e.revision.erreur}</Info>
          : e.revision.coefficientCourant != null && <p className="aide">Coefficient du mois en cours : <b>K = {e.revision.coefficientCourant.toFixed(4)}</b>{e.revision.provisoire ? " (provisoire : index du mois non publié)" : ""}.</p>)}
      </>}
      {modifiable && <div className="actions"><button className="btn primaire" onClick={async () => {
        const corps = { version: e.version, active: rev.active, partFixe: Number(rev.partFixe || 0), moisBase: rev.moisBase ? `${rev.moisBase}-01` : null,
          termes: rev.active ? rev.termes.filter((t: any) => t.indexPrixId).map((t: any) => ({ indexPrixId: Number(t.indexPrixId), coefficient: Number(t.coefficient || 0) })) : [] };
        if (await action(() => api.put(`/btp/chantiers/${e.id}/revision`, corps), setErr)) apres();
      }}>Enregistrer la révision</button></div>}
    </div>}

    {os && <Modal titre="Nouvel ordre de service" onClose={() => setOs(null)}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Type"><select value={os.type} onChange={(x) => setOs({ ...os, type: x.target.value })}>{Object.entries(TYPES_OS).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        <Field label="Date d'effet"><input type="date" value={os.date} onChange={(x) => setOs({ ...os, date: x.target.value })} /></Field>
        {os.type === "Prolongation" && <Field label="Jours de prolongation"><input type="number" min={1} value={os.joursProlongation} onChange={(x) => setOs({ ...os, joursProlongation: x.target.value })} /></Field>}
        <Field label="Objet" large aide={os.type !== "Autre" ? "Facultatif : un objet type est proposé" : undefined}><input value={os.objet} maxLength={500} onChange={(x) => setOs({ ...os, objet: x.target.value })} /></Field>
        <Field label="Notes" large><textarea value={os.notes} maxLength={2000} onChange={(x) => setOs({ ...os, notes: x.target.value })} /></Field>
      </div>
      <div className="modal-actions"><button className="btn" onClick={() => setOs(null)}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          const corps = { type: os.type, date: os.date, objet: os.objet || null, joursProlongation: os.type === "Prolongation" ? Number(os.joursProlongation || 0) : 0, notes: os.notes || null };
          if (await action(() => api.post(`/btp/chantiers/${e.id}/ordres-service`, corps), setErr)) { setOs(null); apres(); }
        }}>Enregistrer</button></div>
    </Modal>}
  </>;
}

type IndexPrix = { id: number; code: string; libelle: string; actif: boolean; utilise: number; valeurs: { id: number; mois: string; valeur: number }[] };

/** Index de prix de la révision (BT, matériaux, salaires…) et leurs valeurs mensuelles publiées. */
export function BtpIndex() {
  const { data, error, reload } = useLoad<IndexPrix[]>("/btp/index");
  const [err, setErr] = useState<string | null>(null);
  const [choix, setChoix] = useState<number | null>(null);
  const [nouvel, setNouvel] = useState({ code: "", libelle: "" });
  const [valeur, setValeur] = useState({ mois: new Date().toISOString().slice(0, 7), valeur: "" });
  const peut = usePeut();
  const x = data?.find((i) => i.id === choix) ?? data?.[0];
  return <>
    <PageHeader titre="Index de prix (révision des marchés)"><Link className="btn" to="/btp/chantiers">← Chantiers</Link></PageHeader>
    <Info>Saisissez les index utilisés dans les formules de révision (index BT du bâtiment, matériaux, salaires…) et leur valeur chaque mois, d'après la publication officielle.</Info>
    <Erreur msg={error ?? err} />
    <div className="geo-colonnes" style={{ gridTemplateColumns: "minmax(260px, 1fr) minmax(320px, 1.4fr)" }}>
      <section className="carte geo-colonne">
        <h2>Index</h2>
        <ul className="geo-liste">{data?.map((i) => <li key={i.id} className={`${i.id === x?.id ? "actif" : ""}${i.actif ? "" : " inactif"}`}>
          <button className="geo-choix" onClick={() => setChoix(i.id)}><span data-no-i18n>{i.code} — {i.libelle}</span><small>{i.valeurs[0] ? `${i.valeurs[0].valeur} (${moisLib(i.valeurs[0].mois)})` : "aucune valeur"}{i.utilise ? ` · ${i.utilise} chantier(s)` : ""}</small></button></li>)}</ul>
        {peut("btp", "creer") && <div className="geo-ajout">
          <input placeholder="Code (ex. BT01)" maxLength={20} value={nouvel.code} onChange={(y) => setNouvel({ ...nouvel, code: y.target.value.toUpperCase() })} style={{ maxWidth: 130 }} />
          <input placeholder="Libellé" maxLength={200} value={nouvel.libelle} onChange={(y) => setNouvel({ ...nouvel, libelle: y.target.value })} />
          <button className="btn primaire" disabled={!nouvel.code || !nouvel.libelle} onClick={async () => { const r = await action(() => api.post<any>("/btp/index", { ...nouvel, actif: true }), setErr); if (r) { setNouvel({ code: "", libelle: "" }); setChoix(r.id); reload(); } }}>+ Index</button>
        </div>}
      </section>
      <section className="carte geo-colonne">
        <h2>Valeurs mensuelles {x && <small className="aide" data-no-i18n>{x.code}</small>}</h2>
        {!x ? <p className="aide">Créez d'abord un index.</p> : <>
          {peut("btp", "modifier") && <div className="geo-ajout">
            <input type="month" value={valeur.mois} onChange={(y) => setValeur({ ...valeur, mois: y.target.value })} style={{ maxWidth: 170 }} />
            <input type="number" step="0.0001" min={0} placeholder="Valeur" value={valeur.valeur} onChange={(y) => setValeur({ ...valeur, valeur: y.target.value })} />
            <button className="btn primaire" disabled={!valeur.mois || !valeur.valeur} onClick={async () => { if (await action(() => api.post(`/btp/index/${x.id}/valeurs`, { mois: `${valeur.mois}-01`, valeur: Number(valeur.valeur) }), setErr)) { setValeur({ ...valeur, valeur: "" }); reload(); } }}>Enregistrer</button>
          </div>}
          <table className="table compacte"><thead><tr><th>Mois</th><th className="num">Valeur</th><th /></tr></thead>
            <tbody>{x.valeurs.map((v) => <tr key={v.id}><td>{moisLib(v.mois)}</td><td className="num">{v.valeur}</td>
              <td>{peut("btp", "supprimer") && <button className="btn lien" onClick={async () => { if (await action(() => api.del(`/btp/index/${x.id}/valeurs/${v.id}`), setErr, `Supprimer la valeur de ${moisLib(v.mois)} ?`)) reload(); }}>✕</button>}</td></tr>)}
              {!x.valeurs.length && <tr><td colSpan={3} className="doux">Aucune valeur saisie.</td></tr>}</tbody></table>
          <p className="aide">Les 36 derniers mois sont affichés. Saisir un mois existant corrige sa valeur.</p>
        </>}
      </section>
    </div>
  </>;
}
