import { useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api, qs } from "../api";
import { addDays, date, money, today } from "../format";
import { Badge, Erreur, Field, Info, Options, PageHeader, action, useListes, useLoad } from "../ui";

const TYPES: Record<string, { type: string; titre: string; elements: string; element: string }> = {
  cheques: { type: "Cheques", titre: "Bordereaux de remise de chèques", elements: "chèques", element: "Chèque" },
  traites: { type: "Traites", titre: "Bordereaux de remise de traites", elements: "traites", element: "Traite" },
};
export const STATUTS_BORDEREAU: Record<string, string> = { Remis: "Remis en banque", Credite: "Crédité", Annule: "Annulé" };

/** Liste des bordereaux d'un type. */
export function BordereauxList() {
  const { slug = "cheques" } = useParams();
  const t = TYPES[slug];
  const [f, setF] = useState({ du: addDays(today(), -90), au: today() });
  const { data, error, reload } = useLoad<any[]>(`/bordereaux${qs({ type: t.type, ...f })}`, [slug, f.du, f.au]);
  const [err, setErr] = useState<string | null>(null);
  return (
    <>
      <PageHeader titre={t.titre}>
        <Link className="btn primaire d-creer" to={`/bordereaux/${slug}/nouveau`}>+ Bordereau</Link>
      </PageHeader>
      <Erreur msg={error ?? err} />
      <div className="filtres">
        <label>Du <input type="date" value={f.du} onChange={(e) => setF({ ...f, du: e.target.value })} /></label>
        <label>Au <input type="date" value={f.au} onChange={(e) => setF({ ...f, au: e.target.value })} /></label>
      </div>
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Compte</th><th className="num">Nombre</th><th className="num">Total</th><th>Statut</th><th></th></tr></thead>
        <tbody>
          {data?.map((b) => (
            <tr key={b.id} className={b.statut === "Annule" ? "inactif" : ""}>
              <td><a href={`/impression/bordereau/${b.id}`} target="_blank" rel="noreferrer" title="Ouvrir le bordereau">{b.numero}</a></td><td>{date(b.date)}</td><td>{b.compte}</td><td className="num">{b.nombre}</td><td className="num">{money(b.total)}</td>
              <td><Badge statut={b.statut === "Credite" ? "Paye" : b.statut === "Annule" ? "Annule" : "Valide"} libelle={STATUTS_BORDEREAU[b.statut]} />
                {b.dateCredit && <small className="aide"> {date(b.dateCredit)}</small>}</td>
              <td className="actions">
                <a className="btn petit" href={`/impression/bordereau/${b.id}`} target="_blank">Imprimer</a>
                {b.statut === "Remis" && <>
                  <button className="btn petit d-modifier" onClick={async () => {
                    const d = window.prompt(slug === "traites" ? "Date du crédit en compte (les traites remises passent « payées » avec leur règlement) :" : "Date du crédit en compte :", today());
                    if (d === null) return;
                    if (await action(() => api.post(`/bordereaux/${b.id}/crediter`, { date: d || null }), setErr)) reload();
                  }}>Crédité</button>
                  <button className="btn lien d-modifier" onClick={async () => {
                    if (await action(() => api.post(`/bordereaux/${b.id}/annuler`), setErr, `Annuler le bordereau ${b.numero} ? Les ${t.elements} redeviennent disponibles.`)) reload();
                  }}>Annuler</button>
                </>}
              </td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={7} className="vide">Aucun bordereau.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

/** Nouveau bordereau : choix des chèques / traites disponibles et du compte bancaire. */
export function BordereauForm() {
  const { slug = "cheques" } = useParams();
  const t = TYPES[slug];
  const l = useListes();
  const nav = useNavigate();
  const [echeance, setEcheance] = useState("");
  const { data, error } = useLoad<any[]>(`/bordereaux/disponibles${qs({ type: t.type, echeanceAu: echeance || null })}`, [slug, echeance]);
  const [choix, setChoix] = useState<string[]>([]);
  const cle = (x: any) => `${x.source ?? "reglement"}-${x.id}`;
  const [b, setB] = useState<any>({ date: today(), compteBanqueId: null, notes: "" });
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { if (!b.compteBanqueId && l?.comptesBanque?.length) setB((x: any) => ({ ...x, compteBanqueId: l.comptesBanque[0].id })); }, [l]);
  const total = (data ?? []).filter((x) => choix.includes(cle(x))).reduce((s, x) => s + x.montant, 0);
  async function valider() {
    const ids = choix.filter((c) => !c.startsWith("pos-")).map((c) => Number(c.split("-")[1]));
    const paiementTicketIds = choix.filter((c) => c.startsWith("pos-")).map((c) => Number(c.split("-")[1]));
    const r = await action(() => api.post("/bordereaux", { type: t.type, ...b, ids, paiementTicketIds }), setErr);
    if (r) { window.open(`/impression/bordereau/${r.id}`, "_blank"); nav(`/bordereaux/${slug}`); }
  }
  return (
    <>
      <PageHeader titre={`Nouveau bordereau — ${t.elements}`}>
        <button className="btn" onClick={() => nav(-1)}>Annuler</button>
        <button className="btn primaire" disabled={!choix.length} onClick={valider}>Enregistrer et imprimer</button>
      </PageHeader>
      <Erreur msg={error ?? err} />
      {(l?.comptesBanque?.length ?? 0) === 0 && <Info>Aucun compte bancaire de la société : ajoutez-le dans Paramétrage › Comptes bancaires.</Info>}
      <div className="carte form-grille">
        <Field label="Compte de remise *"><select value={b.compteBanqueId ?? ""} onChange={(e) => setB({ ...b, compteBanqueId: Number(e.target.value) || null })}><Options items={l?.comptesBanque} vide="Choisir…" /></select></Field>
        <Field label="Date de remise"><input type="date" value={b.date} onChange={(e) => setB({ ...b, date: e.target.value })} /></Field>
        <Field label="Échéance jusqu'au" aide="Vide = toutes"><input type="date" value={echeance} onChange={(e) => setEcheance(e.target.value)} /></Field>
        <Field label="Notes" large><input value={b.notes} onChange={(e) => setB({ ...b, notes: e.target.value })} /></Field>
      </div>
      <table className="table">
        <thead><tr>
          <th style={{ width: 28 }}><input type="checkbox" checked={!!data?.length && data.every((x) => choix.includes(cle(x)))}
            onChange={(e) => setChoix(e.target.checked ? (data ?? []).map(cle) : [])} /></th>
          <th>{t.element}</th><th>Tireur</th><th>Banque</th><th>Reçu le</th><th>Échéance</th><th className="num">Montant</th>
        </tr></thead>
        <tbody>
          {data?.map((x) => (
            <tr key={cle(x)} className="clic" onClick={() => setChoix(choix.includes(cle(x)) ? choix.filter((i) => i !== cle(x)) : [...choix, cle(x)])}>
              <td><input type="checkbox" readOnly checked={choix.includes(cle(x))} /></td>
              <td>{x.source === "reglement" ? <a href={`/reglements/${x.id}`} target="_blank" rel="noreferrer">{x.numero}</a> : x.numero}{x.piece !== x.numero && <small className="aide"> · {x.piece}</small>}{x.source === "pos" && <small className="badge b-gris"> POS</small>}</td><td>{x.tireur}</td><td>{x.banque}</td>
              <td>{date(x.date)}</td><td>{date(x.dateEcheance)}</td><td className="num">{money(x.montant)}</td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={7} className="vide">Aucun {t.element.toLowerCase()} à remettre.</td></tr>}
        </tbody>
        <tfoot><tr><td colSpan={6}>{choix.length} sélectionné(s)</td><td className="num">{money(total)}</td></tr></tfoot>
      </table>
    </>
  );
}
