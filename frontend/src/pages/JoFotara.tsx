import { useState } from "react";
import { Link } from "react-router-dom";
import { api, qs } from "../api";
import { date, money, today } from "../format";
import { STATUTS_JO } from "../pays";
import { Badge, Erreur, Info, PageHeader, action, useListes, useLoad } from "../ui";

const COMPTEURS: [string, string, string][] = [
  ["aucun", "aucun", "Non déclarées"], ["genere", "Genere", "XML généré"], ["envoye", "Envoye", "Envoyées — à vérifier"],
  ["accepte", "Accepte", "Acceptées"], ["rejete", "Rejete", "Refusées / erreurs"],
];

/** Ventes › JoFotara : état de déclaration des factures et avoirs, envoi par lot. */
export default function JoFotara() {
  const l = useListes();
  const d0 = new Date();
  const [f, setF] = useState({ du: `${d0.getFullYear()}-${String(d0.getMonth() + 1).padStart(2, "0")}-01`, au: today(), etat: "", q: "" });
  const { data, reload } = useLoad(`/jofotara${qs(f)}`);
  const [sel, setSel] = useState<number[]>([]);
  const [err, setErr] = useState<string | null>(null);
  const [res, setRes] = useState<any>(null);
  const p = l?.parametres;
  if (p && !p.joFotaraActive)
    return (<><PageHeader titre="Factures électroniques — JoFotara" />
      <Info>Le module est désactivé. Activez-le dans <Link to="/parametrage/modules">Administration › Modules</Link>.</Info></>);
  const items: any[] = data?.items ?? [];
  const lot = async (a: string, conf?: string) => {
    const r = await action(() => api.post("/jofotara/lot", { ids: sel, action: a }), setErr, conf);
    if (r) { setRes(r); setSel([]); reload(); }
  };
  return (
    <>
      <PageHeader titre="Factures électroniques — JoFotara (ISTD)" />
      <div className="kpis petit">
        {COMPTEURS.map(([k, etat, lib]) => (
          <button key={k} className={`kpi ${f.etat === etat ? "selection" : ""}`} onClick={() => setF({ ...f, etat: f.etat === etat ? "" : etat })}>
            <span>{lib}</span><b>{data?.compteurs?.[k] ?? 0}</b>
          </button>
        ))}
      </div>
      <div className="filtres">
        <label>Du <input type="date" value={f.du} onChange={(e) => setF({ ...f, du: e.target.value })} /></label>
        <label>Au <input type="date" value={f.au} onChange={(e) => setF({ ...f, au: e.target.value })} /></label>
        <input placeholder="N° ou client…" value={f.q} onChange={(e) => setF({ ...f, q: e.target.value })} />
      </div>
      <div className="actions barre-lot">
        <span>{sel.length} sélectionnée(s) :</span>
        <button className="btn" disabled={!sel.length} onClick={() => lot("generer")}>Générer le XML</button>
        <button className="btn primaire" disabled={!sel.length} onClick={() => lot("envoyer", "Envoyer la sélection à JoFotara ? Une facture acceptée ne se corrige que par un avoir.")}>Envoyer</button>
      </div>
      <Erreur msg={err} />
      {res && <div className={`alerte ${res.erreurs.length ? "erreur" : "info"}`}>{res.reussies} / {res.traitees} réussie(s).
        {res.erreurs.length > 0 && <ul>{res.erreurs.map((e: string, i: number) => <li key={i}>{e}</li>)}</ul>}</div>}
      <table className="table">
        <thead><tr><th><input type="checkbox" checked={items.length > 0 && sel.length === items.length} onChange={(e) => setSel(e.target.checked ? items.map((x) => x.id) : [])} /></th>
          <th>Pièce</th><th>Date</th><th>Client</th><th className="num">Taxe</th><th className="num">Total (JOD)</th><th>État</th><th>ICV</th><th>Message</th></tr></thead>
        <tbody>
          {items.map((x) => {
            const etat = x.ef?.statut;
            return (
              <tr key={x.id}>
                <td><input type="checkbox" checked={sel.includes(x.id)} onChange={(e) => setSel(e.target.checked ? [...sel, x.id] : sel.filter((y) => y !== x.id))} /></td>
                <td><Link to={`/documents/voir/${x.id}`}>{x.type === "Avoir" ? "Avoir" : "Facture"} {x.numero}</Link></td>
                <td>{date(x.date)}</td><td>{x.tier}</td><td className="num">{money(x.totalTva)}</td><td className="num">{money(x.totalTtc)}</td>
                <td><Badge statut={etat === "Accepte" ? "Valide" : etat === "Rejete" || etat === "Erreur" ? "Annule" : "Brouillon"} libelle={etat ? STATUTS_JO[etat] : "Non déclarée"} /></td>
                <td>{x.ef?.icv}</td>
                <td><small className={etat === "Rejete" || etat === "Erreur" ? "rouge" : ""}>{etat === "Accepte" ? "" : x.ef?.message}</small></td>
              </tr>
            );
          })}
          {items.length === 0 && <tr><td colSpan={9} className="vide">Aucune facture validée sur la période.</td></tr>}
        </tbody>
      </table>
    </>
  );
}
