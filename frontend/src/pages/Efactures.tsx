import { useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../api";
import { STATUTS_EF, date, money } from "../format";
import { Badge, Erreur, Info, PageHeader, action, useListes, useLoad } from "../ui";

export default function Efactures() {
  const l = useListes();
  const [statut, setStatut] = useState("");
  const { data, error, reload } = useLoad<any[]>(`/efactures${statut ? `?statut=${statut}` : ""}`);
  const [err, setErr] = useState<string | null>(null);
  const p = l?.parametres;
  if (p && !p.efactureActive)
    return (<><PageHeader titre="Factures électroniques — El Fatoora" />
      <Info>Le module est désactivé. Activez-le dans <Link to="/parametrage/generaux">Paramétrage › Paramètres généraux</Link>.</Info></>);
  return (
    <>
      <PageHeader titre="Factures électroniques — El Fatoora (TTN)">
        {p?.efactureMode === "Api" && <button className="btn" onClick={async () => {
          const r = await action(() => api.post("/efactures/consulter-en-attente"), setErr);
          if (r) { window.alert(`${r.consultees} dépôt(s) consulté(s).${r.erreurs.length ? "\n" + r.erreurs.join("\n") : ""}`); reload(); }
        }}>Consulter les dépôts en attente</button>}
      </PageHeader>
      <Info>
        {p?.efactureMode === "Api"
          ? `Mode API (${p.efactureProduction ? "production" : "test"}) : TEIF → signature XAdES → dépôt web service TTN → consultation automatique toutes les ${p.efactureIntervalleConsultationMin} min jusqu'à la référence TTN.`
          : "Mode manuel : TEIF → signature → téléchargez le XML signé, déposez-le sur le portail El Fatoora, puis saisissez la référence TTN sur la facture."}
      </Info>
      <div className="filtres">
        <select value={statut} onChange={(e) => setStatut(e.target.value)}>
          <option value="">Tous statuts</option>
          {Object.entries(STATUTS_EF).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
        </select>
      </div>
      <Erreur msg={error ?? err} />
      <table className="table">
        <thead><tr><th>Document</th><th>Date</th><th>Client</th><th className="num">TTC</th><th>Statut</th><th>Signé</th><th>Réf. TTN</th><th>Généré le</th><th></th></tr></thead>
        <tbody>
          {data?.map((e) => (
            <tr key={e.id}>
              <td><Link to={`/documents/voir/${e.documentId}`}>{e.type} {e.numero}</Link></td>
              <td>{date(e.date)}</td><td>{e.tier}</td><td className="num">{money(e.totalTtc)}</td>
              <td><Badge statut={e.statut} libelle={STATUTS_EF[e.statut]} /></td>
              <td>{e.signe ? "✔" : ""}</td><td>{e.referenceTtn}</td>
              <td>{new Date(e.genereLe).toLocaleString("fr-FR")}</td>
              <td><a className="btn petit" href={`/api/efactures/${e.documentId}/xml${e.signe ? "?signe=true" : ""}`}>XML</a></td>
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}
