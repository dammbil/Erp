import { useState } from "react";
import { Link } from "react-router-dom";
import { api, qs } from "../api";
import { STATUTS_EF, date, money, today } from "../format";
import { Badge, Erreur, Info, PageHeader, action, useListes, useLoad } from "../ui";

const ORDRE = ["NonGeneree", "Genere", "Signe", "Envoye", "Accepte", "Rejete", "Erreur"];

/** Facturation › Factures électroniques : compteurs par état, liste filtrable et actions par lot (module OxyPro). */
export default function Efactures() {
  const l = useListes();
  const d0 = new Date();
  const [f, setF] = useState({ du: `${d0.getFullYear()}-${String(d0.getMonth() + 1).padStart(2, "0")}-01`, au: today(), etat: "", q: "" });
  const { data, reload } = useLoad(`/efactures${qs(f)}`);
  const [sel, setSel] = useState<number[]>([]);
  const [err, setErr] = useState<string | null>(null);
  const [res, setRes] = useState<any>(null);
  const p = l?.parametres;
  if (p && !p.efactureActive)
    return (<><PageHeader titre="Factures électroniques — El Fatoora" />
      <Info>Le module est désactivé. Activez-le dans <Link to="/parametrage/generaux">Paramétrage › Paramètres généraux</Link>.</Info></>);
  const items: any[] = data?.items ?? [];
  const lot = async (actionLot: string, conf?: string) => {
    const r = await action(() => api.post("/efactures/lot", { ids: sel, action: actionLot }), setErr, conf);
    if (r) { setRes(r); reload(); }
  };
  const envoi = p?.efactureNiveau === 3 && p?.efactureAbonnement !== "Aucun";
  return (
    <>
      <PageHeader titre="Factures électroniques — El Fatoora (TTN)">
        {p?.efactureNiveau >= 2 && (
          <label className="btn">Importer des XML signés<input type="file" accept=".xml" multiple hidden onChange={async (e) => {
            const fichiers = await Promise.all([...(e.target.files ?? [])].map(async (x) => ({ nom: x.name, xml: await x.text() })));
            const r = await action(() => api.post("/efactures/importer-lot", { fichiers }), setErr);
            if (r) { setRes(r); reload(); }
            e.target.value = "";
          }} /></label>
        )}
      </PageHeader>
      <div className="kpis petit">
        {ORDRE.map((k) => (
          <button key={k} className={`kpi ${f.etat === k ? "selection" : ""}`} onClick={() => setF({ ...f, etat: f.etat === k ? "" : k })}>
            <span>{STATUTS_EF[k]}</span><b>{data?.compteurs?.[k] ?? 0}</b>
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
        <button className="btn" disabled={!sel.length} onClick={() => lot("traiter", "Lancer le traitement réglé sur la sélection ?")}>Traiter</button>
        <button className="btn" disabled={!sel.length} onClick={() => lot("generer")}>Générer</button>
        {p?.efactureNiveau >= 2 && p?.efactureSignature !== "CachetP12" &&
          <a className={`btn ${sel.length ? "" : "desactive"}`} href={sel.length ? `/api/efactures/a-signer.zip?ids=${sel.join(",")}` : undefined}>XML à signer (zip)</a>}
        {p?.efactureNiveau >= 2 && p?.efactureSignature === "CachetP12" && <button className="btn" disabled={!sel.length} onClick={() => lot("signer")}>Signer</button>}
        {envoi && <button className="btn" disabled={!sel.length} onClick={() => lot("envoyer", "Déposer les factures signées chez TTN ?")}>Envoyer</button>}
        {envoi && <button className="btn" disabled={!sel.length} onClick={() => lot("actualiser")}>Actualiser</button>}
      </div>
      <Erreur msg={err} />
      {res && <div className={`alerte ${res.erreurs.length ? "erreur" : "info"}`}>{res.reussies} / {res.traitees} réussie(s).
        {res.erreurs.length > 0 && <ul>{res.erreurs.map((e: string, i: number) => <li key={i}>{e}</li>)}</ul>}</div>}
      <table className="table">
        <thead><tr><th><input type="checkbox" checked={items.length > 0 && sel.length === items.length} onChange={(e) => setSel(e.target.checked ? items.map((x) => x.documentId) : [])} /></th>
          <th>Document</th><th>Date</th><th>Client</th><th className="num">TTC</th><th>État</th><th>Réf. TTN</th><th>Message</th></tr></thead>
        <tbody>
          {items.map((x) => (
            <tr key={x.documentId}>
              <td><input type="checkbox" checked={sel.includes(x.documentId)} onChange={(e) => setSel(e.target.checked ? [...sel, x.documentId] : sel.filter((y) => y !== x.documentId))} /></td>
              <td><Link to={`/documents/voir/${x.documentId}`}>{x.type === "Avoir" ? "Avoir" : "Facture"} {x.numero}</Link></td>
              <td>{date(x.date)}</td><td>{x.tier}</td><td className="num">{money(x.totalTtc)}</td>
              <td><Badge statut={x.etat} libelle={STATUTS_EF[x.etat]} /></td><td>{x.referenceTtn}</td>
              <td><small className={["Rejete", "Erreur"].includes(x.etat) ? "rouge" : ""}>{x.message?.split("\n")[0]}</small></td>
            </tr>
          ))}
          {items.length === 0 && <tr><td colSpan={8} className="vide">Aucune facture validée sur la période.</td></tr>}
        </tbody>
      </table>
    </>
  );
}
