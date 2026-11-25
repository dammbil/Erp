import { locale } from "../i18n";
import { useState } from "react";
import { Link } from "react-router-dom";
import { api, qs } from "../api";
import { date, money } from "../format";
import { Badge, Erreur, Info, PageHeader, action, useListes, useLoad } from "../ui";

const STATUTS_CERT: Record<string, string> = { NonDeclare: "À déclarer", Exporte: "Exporté", Accepte: "Accepté TEJ", Rejete: "Rejeté" };
const STATUTS_DEPOT: Record<string, string> = { Genere: "Généré", Depose: "Déposé", Accepte: "Accepté", Rejete: "Rejeté" };
const badge = (s: string) => ({ NonDeclare: "Brouillon", Exporte: "Envoye", Accepte: "Accepte", Rejete: "Rejete", Genere: "Genere", Depose: "Envoye" } as any)[s] ?? s;

export default function Tej() {
  const l = useListes();
  const d0 = new Date();
  const [per, setPer] = useState({ annee: d0.getFullYear(), mois: d0.getMonth() + 1 });
  const { data: certs, reload: r1 } = useLoad<any[]>(`/tej/certificats${qs(per)}`);
  const { data: depots, reload: r2 } = useLoad<any[]>("/tej/depots");
  const [sel, setSel] = useState<number[]>([]);
  const [acte, setActe] = useState(0);
  const [err, setErr] = useState<string | null>(null);
  const reload = () => { r1(); r2(); setSel([]); };
  if (l && !l.parametres.tejActif)
    return (<><PageHeader titre="Plateforme TEJ" /><Info>Le module TEJ est désactivé. Activez-le dans <Link to="/parametrage/generaux">Paramétrage › Paramètres généraux</Link>.</Info></>);
  const aDeclarer = certs?.filter((c) => !c.annule && ["NonDeclare", "Rejete"].includes(c.tejStatut)) ?? [];
  return (
    <>
      <PageHeader titre="Certificats de retenue — plateforme TEJ">
        <Link className="btn" to="/achats/certificats">Certificats</Link>
        <button className="btn primaire" disabled={!aDeclarer.length && !sel.length} onClick={async () => {
          const r = await action(() => api.post("/tej/depots", { ...per, acteDepot: acte, certificatIds: sel.length ? sel : null }), setErr,
            `Générer le fichier TEJ pour ${sel.length || aDeclarer.length} certificat(s) ?`);
          if (r) {
            if (r.alertes.length) window.alert("Fichier généré avec alertes :\n" + r.alertes.slice(0, 10).join("\n"));
            window.location.href = `/api/tej/depots/${r.id}/xml`;
            reload();
          }
        }}>Générer le fichier XML ({sel.length || aDeclarer.length})</button>
      </PageHeader>
      <Info>Depuis 2026, les certificats de retenue à la source s'établissent sur TEJ, au plus tard à la fin du mois suivant le paiement. Générez le fichier du mois, déposez-le sur tej.finances.gov.tn, puis reportez ici le résultat du dépôt. Les certificats rejetés peuvent être ré-exportés après correction.</Info>
      <Erreur msg={err} />
      <div className="filtres">
        <select value={per.mois} onChange={(e) => setPer({ ...per, mois: Number(e.target.value) })}>
          {Array.from({ length: 12 }, (_, i) => <option key={i + 1} value={i + 1}>{new Date(2000, i, 1).toLocaleDateString(locale, { month: "long" })}</option>)}
        </select>
        <input type="number" value={per.annee} style={{ width: 100 }} onChange={(e) => setPer({ ...per, annee: Number(e.target.value) })} />
        <label>Acte de dépôt <select value={acte} onChange={(e) => setActe(Number(e.target.value))}><option value={0}>0 — dépôt initial</option><option value={1}>1 — rectificatif</option></select></label>
      </div>
      <table className="table">
        <thead><tr><th></th><th>Certificat</th><th>Date</th><th>Bénéficiaire</th><th>Identifiant</th><th className="num">Brut</th><th className="num">Retenue</th><th>Statut TEJ</th><th></th></tr></thead>
        <tbody>
          {certs?.map((c) => (
            <tr key={c.id} className={c.annule ? "inactif" : ""}>
              <td>{!c.annule && <input type="checkbox" checked={sel.includes(c.id)} onChange={(e) => setSel(e.target.checked ? [...sel, c.id] : sel.filter((x) => x !== c.id))} />}</td>
              <td><a href={`/impression/certificat/${c.id}`} target="_blank">{c.numero}</a></td><td>{date(c.date)}</td><td>{c.beneficiaireNom}</td><td>{c.beneficiaireIdentifiant}</td>
              <td className="num">{money(c.montantBrut)}</td><td className="num">{money(c.montantRetenue)}</td>
              <td>{c.annule ? <Badge statut="Annule" libelle="Annulé" /> : <Badge statut={badge(c.tejStatut)} libelle={STATUTS_CERT[c.tejStatut]} />}</td>
              <td>{c.codesManquants && <span className="rouge">code TEJ manquant</span>} {c.tejMessage && <small>{c.tejMessage}</small>}</td>
            </tr>
          ))}
          {certs?.length === 0 && <tr><td colSpan={9} className="vide">Aucun certificat ce mois-ci.</td></tr>}
        </tbody>
      </table>
      <div className="carte">
        <h2>Fichiers générés</h2>
        <table className="table">
          <thead><tr><th>Période</th><th>Acte</th><th>Généré le</th><th className="num">Certificats</th><th className="num">Retenues</th><th>Statut</th><th>Contrôle</th><th></th></tr></thead>
          <tbody>
            {depots?.map((d) => (
              <tr key={d.id}>
                <td>{String(d.mois).padStart(2, "0")}/{d.annee}</td><td>{d.acteDepot}</td><td>{new Date(d.genereLe).toLocaleString(locale)}</td>
                <td className="num">{d.nbCertificats}</td><td className="num">{money(d.totalRetenue)}</td>
                <td><Badge statut={badge(d.statut)} libelle={STATUTS_DEPOT[d.statut]} /></td>
                <td><small>{d.message}</small></td>
                <td className="actions">
                  <a className="btn petit" href={`/api/tej/depots/${d.id}/xml`}>XML</a>
                  <select value="" onChange={async (e) => {
                    const statut = e.target.value;
                    const message = statut === "Rejete" ? window.prompt("Motif du rejet TEJ :") ?? "" : null;
                    if (await action(() => api.post(`/tej/depots/${d.id}/statut`, { statut, message }).then(() => true), setErr)) reload();
                  }}>
                    <option value="">Résultat…</option><option value="Depose">Déposé</option><option value="Accepte">Accepté</option><option value="Rejete">Rejeté</option>
                  </select>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}
