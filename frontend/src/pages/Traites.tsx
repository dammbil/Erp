import { useState } from "react";
import { Link } from "react-router-dom";
import { api, qs } from "../api";
import { STATUTS_TRAITE, date, money } from "../format";
import { Badge, Erreur, PageHeader, action, useLoad } from "../ui";

const SUIVANT: Record<string, string[]> = {
  Emise: ["Acceptee", "Annulee"],
  Acceptee: ["RemiseEncaissement", "Payee", "Annulee"],
  RemiseEncaissement: ["Payee", "Impayee"],
  Impayee: ["RemiseEncaissement", "Annulee"],
  Payee: [], Annulee: [],
};

export default function Traites() {
  const [statut, setStatut] = useState("");
  const [echeanceAu, setEcheanceAu] = useState("");
  const { data, error, reload } = useLoad<any[]>(`/traites${qs({ statut, echeanceAu })}`);
  const [sel, setSel] = useState<number[]>([]);
  const [err, setErr] = useState<string | null>(null);
  const total = data?.filter((t) => sel.includes(t.id)).reduce((s, t) => s + t.montant, 0) ?? 0;
  return (
    <>
      <PageHeader titre="Traites (lettres de change)">
        <a className={`btn ${sel.length ? "primaire" : "desactive"}`} href={sel.length ? `/impression/traites?ids=${sel.join(",")}` : undefined} target="_blank">
          Imprimer la sélection ({sel.length}) — {money(total)}
        </a>
      </PageHeader>
      <div className="filtres">
        <select value={statut} onChange={(e) => setStatut(e.target.value)}>
          <option value="">Tous statuts</option>
          {Object.entries(STATUTS_TRAITE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
        </select>
        <label>Échéance jusqu'au <input type="date" value={echeanceAu} onChange={(e) => setEcheanceAu(e.target.value)} /></label>
      </div>
      <Erreur msg={error ?? err} />
      <table className="table">
        <thead><tr><th><input type="checkbox" checked={!!data?.length && sel.length === data.length} onChange={(e) => setSel(e.target.checked ? data!.map((t) => t.id) : [])} /></th>
          <th>N°</th><th>Facture</th><th>Tiré</th><th>Banque / RIB</th><th>Création</th><th>Échéance</th><th className="num">Montant</th><th>Statut</th><th>Action</th></tr></thead>
        <tbody>
          {data?.map((t) => (
            <tr key={t.id}>
              <td><input type="checkbox" checked={sel.includes(t.id)} onChange={(e) => setSel(e.target.checked ? [...sel, t.id] : sel.filter((x) => x !== t.id))} /></td>
              <td>{t.numero}</td>
              <td>{t.document && <Link to={`/documents/voir/${t.documentId}`}>{t.document.numero}</Link>}</td>
              <td>{t.nomTire}</td>
              <td>{t.banque?.sigle ?? t.banque?.nom} <small>{t.ribTire}</small></td>
              <td>{date(t.dateCreation)}</td>
              <td className={t.dateEcheance < new Date().toISOString().slice(0, 10) && !["Payee", "Annulee"].includes(t.statut) ? "rouge" : ""}>{date(t.dateEcheance)}</td>
              <td className="num">{money(t.montant)}</td>
              <td><Badge statut={t.statut} libelle={STATUTS_TRAITE[t.statut]} /></td>
              <td>
                {SUIVANT[t.statut].length > 0 && (
                  <select value="" onChange={async (e) => {
                    const s = e.target.value;
                    if (await action(() => api.post(`/traites/${t.id}/statut`, { statut: s }), setErr,
                      s === "Payee" ? "Marquer payée ? Un règlement sera créé et imputé sur la facture." : undefined)) reload();
                  }}>
                    <option value="">Changer…</option>
                    {SUIVANT[t.statut].map((s) => <option key={s} value={s}>{STATUTS_TRAITE[s]}</option>)}
                  </select>
                )}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}
