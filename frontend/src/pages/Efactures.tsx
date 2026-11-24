import { useState } from "react";
import { Link } from "react-router-dom";
import { STATUTS_EF, date, money } from "../format";
import { Badge, Erreur, Info, PageHeader, useLoad } from "../ui";

export default function Efactures() {
  const [statut, setStatut] = useState("");
  const { data, error } = useLoad<any[]>(`/efactures${statut ? `?statut=${statut}` : ""}`);
  return (
    <>
      <PageHeader titre="Factures électroniques — El Fatoora (TEIF)" />
      <Info>
        Cycle : génération du XML TEIF depuis une facture validée → contrôle avec le XSD officiel TTN (déposé sur le serveur) →
        signature électronique avec votre certificat (outil externe configuré ou import du XML signé) → dépôt sur El Fatoora →
        saisie de la référence TTN et du statut d'acceptation.
      </Info>
      <div className="filtres">
        <select value={statut} onChange={(e) => setStatut(e.target.value)}>
          <option value="">Tous statuts</option>
          {Object.entries(STATUTS_EF).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
        </select>
      </div>
      <Erreur msg={error} />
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
