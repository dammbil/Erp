import { useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api, qs } from "../api";
import { addDays, date, money, today } from "../format";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, action, useListes, useLoad } from "../ui";

const TYPES: Record<string, { type: string; titre: string; elements: string; element: string }> = {
  cheques: { type: "Cheques", titre: "Bordereaux de remise de chèques", elements: "chèques", element: "Chèque" },
  traites: { type: "Traites", titre: "Bordereaux de remise de traites", elements: "traites", element: "Traite" },
};
export const STATUTS_BORDEREAU: Record<string, string> = { Prepare: "Préparé", Remis: "Remis en banque", Credite: "Crédité", Annule: "Annulé" };
export const ETATS_REMISE: Record<string, string> = { Remis: "Remis", Credite: "Crédité", Impaye: "Impayé", Represente: "Représenté", Regularise: "Régularisé" };
const BADGE_BORDEREAU: Record<string, string> = { Prepare: "Brouillon", Remis: "Valide", Credite: "Paye", Annule: "Annule" };

/** Liste des bordereaux d'un type. */
export function BordereauxList() {
  const { slug = "cheques" } = useParams();
  const t = TYPES[slug];
  const [f, setF] = useState({ du: addDays(today(), -90), au: today() });
  const { data, error, reload } = useLoad<any[]>(`/bordereaux${qs({ type: t.type, ...f })}`, [slug, f.du, f.au]);
  const [credit, setCredit] = useState<any>(null);
  return (
    <>
      <PageHeader titre={t.titre}>
        <Link className="btn" to={`/bordereaux/${slug}/impayes`}>Suivi des impayés</Link>
        <Link className="btn primaire d-creer" to={`/bordereaux/${slug}/nouveau`}>+ Bordereau</Link>
      </PageHeader>
      <Erreur msg={error} />
      <div className="filtres">
        <label>Du <input type="date" value={f.du} onChange={(e) => setF({ ...f, du: e.target.value })} /></label>
        <label>Au <input type="date" value={f.au} onChange={(e) => setF({ ...f, au: e.target.value })} /></label>
      </div>
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Compte</th><th className="num">Nombre</th><th className="num">Total</th><th>Statut</th><th></th></tr></thead>
        <tbody>
          {data?.map((b) => (
            <tr key={b.id} className={b.statut === "Annule" ? "inactif" : ""}>
              <td><button className="lien-numero" title="Ouvrir le bordereau : contenu, crédit, impayés, suppression" onClick={() => setCredit(b)}>{b.numero}</button></td><td>{date(b.date)}</td><td>{b.compte}</td><td className="num">{b.nombre}</td>
              <td className="num">{money(b.total)}{b.statut === "Credite" && b.montantCredite !== b.total && <small className="aide" style={{ display: "block" }}>crédité {money(b.montantCredite)}</small>}</td>
              <td><Badge statut={BADGE_BORDEREAU[b.statut] ?? "Valide"} libelle={STATUTS_BORDEREAU[b.statut]} />
                {b.statut === "Remis" && b.dateRemise && <small className="aide"> {date(b.dateRemise)}</small>}
                {b.dateCredit && <small className="aide"> {date(b.dateCredit)}</small>}
                {b.impayes > 0 && <Link to={`/bordereaux/${slug}/impayes`}><span className="badge rouge" style={{ marginInlineStart: 6 }}>{b.impayes} impayé(s)</span></Link>}</td>
              <td className="actions">
                <a className="btn petit" href={`/impression/bordereau/${b.id}`} target="_blank" rel="noreferrer">Imprimer</a>
                <button className={`btn petit ${b.statut === "Remis" ? "primaire" : ""}`} onClick={() => setCredit(b)}>{b.statut === "Remis" ? "Ouvrir / créditer" : "Ouvrir"}</button>
              </td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={7} className="vide">Aucun bordereau.</td></tr>}
        </tbody>
      </table>
      {credit && <FicheBordereau bordereau={credit} t={t} onClose={() => setCredit(null)} onDone={() => { setCredit(null); reload(); }} />}
    </>
  );
}

/**
 * Fiche du bordereau (ouverte depuis son numéro) : contenu, et toutes les actions selon le statut —
 * imprimer, remettre en banque, créditer (on coche ce que la banque a crédité, le reste devient impayé), annuler, supprimer.
 */
function FicheBordereau({ bordereau, t, onClose, onDone }: { bordereau: any; t: (typeof TYPES)[string]; onClose: () => void; onDone: () => void }) {
  const { slug = "cheques" } = useParams();
  const { data, error } = useLoad<any>(`/bordereaux/${bordereau.id}`);
  const statut: string = data?.statut ?? bordereau.statut;
  const [mode, setMode] = useState<"fiche" | "credit">("fiche");
  const [coches, setCoches] = useState<Set<number> | null>(null);
  const [f, setF] = useState({ date: today(), motif: "" });
  const [err, setErr] = useState<string | null>(null);
  const lignes: any[] = data?.lignes ?? [];
  const sel = coches ?? new Set(lignes.map((l) => l.id));
  const credite = lignes.filter((l) => sel.has(l.id)).reduce((s, l) => s + l.montant, 0);
  const impayes = lignes.filter((l) => !sel.has(l.id));
  const basculer = (id: number) => { const n = new Set(sel); if (n.has(id)) n.delete(id); else n.add(id); setCoches(n); };
  const fait = async (appel: () => Promise<any>, confirmation?: string) => { if (await action(appel, setErr, confirmation)) onDone(); };
  const valider = () => fait(() => api.post(`/bordereaux/${bordereau.id}/crediter`, { date: f.date || null, credites: [...sel], motifImpaye: f.motif || null }),
    impayes.length ? `${impayes.length} ${t.element.toLowerCase()}(s) non coché(s) pour ${money(impayes.reduce((s, l) => s + l.montant, 0))} passeront impayé(s)`
      + `${t.type === "Cheques" ? " : les factures correspondantes redeviennent dues" : ""}. Continuer ?` : undefined);
  const enCredit = mode === "credit" && statut === "Remis";
  return (
    <Modal titre={`${enCredit ? "Crédit du bordereau" : "Bordereau"} ${bordereau.numero}`} onClose={onClose} large>
      <Erreur msg={error ?? err} />
      {data && (
        <div className="fiche-bordereau-entete">
          <Badge statut={BADGE_BORDEREAU[statut] ?? "Valide"} libelle={STATUTS_BORDEREAU[statut] ?? statut} />
          <span>{bordereau.compte ?? data.compte?.libelle}</span>
          <span>Du {date(data.date)}</span>
          {data.dateRemise && <span>Remis le {date(data.dateRemise)}</span>}
          {data.dateCredit && <span>Crédité le {date(data.dateCredit)} : <b>{money(data.montantCredite)}</b></span>}
          <span>{lignes.length} {t.elements} · total <b>{money(data.total)}</b></span>
          {data.utilisateur && <span className="aide">par {data.utilisateur}</span>}
        </div>
      )}
      {enCredit ? (
        <>
          <p className="aide">Cochez les {t.elements} crédités par la banque. Les autres sont enregistrés impayés et suivis dans « Suivi des impayés »{t.type === "Traites" ? " ; les traites créditées passent « payées » avec leur règlement" : ""}.</p>
          <div className="form-grille">
            <Field label="Date du crédit en compte"><input type="date" value={f.date} onChange={(e) => setF({ ...f, date: e.target.value })} /></Field>
            <Field label="Motif des impayés" aide="Ex. : provision insuffisante, signature non conforme"><input value={f.motif} disabled={!impayes.length} onChange={(e) => setF({ ...f, motif: e.target.value })} /></Field>
          </div>
          <table className="table">
            <thead><tr>
              <th style={{ width: 28 }}><input type="checkbox" aria-label="Tout cocher" checked={lignes.length > 0 && sel.size === lignes.length} onChange={(e) => setCoches(new Set(e.target.checked ? lignes.map((l) => l.id) : []))} /></th>
              <th>{t.element}</th><th>Tireur</th><th>Banque</th><th>Échéance</th><th className="num">Montant</th><th>Résultat</th>
            </tr></thead>
            <tbody>{lignes.map((l) => (
              <tr key={l.id} className={`clic ${sel.has(l.id) ? "" : "ligne-impaye"}`} onClick={() => basculer(l.id)}>
                <td><input type="checkbox" readOnly checked={sel.has(l.id)} /></td>
                <td>{l.numero}</td><td>{l.tireur}</td><td>{l.banque}</td><td>{date(l.dateEcheance)}</td><td className="num">{money(l.montant)}</td>
                <td>{sel.has(l.id) ? <span className="badge vert">Crédité</span> : <span className="badge rouge">Impayé</span>}</td>
              </tr>
            ))}</tbody>
            <tfoot>
              <tr><td colSpan={5}>Crédité en compte ({sel.size})</td><td className="num"><b>{money(credite)}</b></td><td></td></tr>
              {impayes.length > 0 && <tr className="ligne-impaye"><td colSpan={5}>Impayés ({impayes.length})</td><td className="num"><b>{money(impayes.reduce((s, l) => s + l.montant, 0))}</b></td><td></td></tr>}
            </tfoot>
          </table>
          <div className="modal-actions">
            <button className="btn" onClick={() => setMode("fiche")}>Retour</button>
            <button className="btn primaire d-modifier" disabled={!data} onClick={valider}>Valider le crédit</button>
          </div>
        </>
      ) : (
        <>
          <table className="table">
            <thead><tr><th>{t.element}</th><th>Tireur</th><th>Banque</th><th>Échéance</th><th className="num">Montant</th><th>État</th></tr></thead>
            <tbody>
              {lignes.map((l) => (
                <tr key={l.id} className={l.etat === "Impaye" ? "ligne-impaye" : ""}>
                  <td>{l.reglementId ? <Link to={`/reglements/${l.reglementId}`}>{l.numero}</Link> : l.numero}</td><td>{l.tireur}</td><td>{l.banque}</td><td>{date(l.dateEcheance)}</td>
                  <td className="num">{money(l.montant)}</td>
                  <td><span className={`badge ${l.etat === "Credite" ? "vert" : l.etat === "Impaye" ? "rouge" : l.etat === "Represente" ? "bleu" : ""}`}>{ETATS_REMISE[l.etat] ?? l.etat}</span>
                    {l.motifImpaye && <small className="aide"> {l.motifImpaye}</small>}</td>
                </tr>
              ))}
              {data && lignes.length === 0 && <tr><td colSpan={6} className="vide">Aucun élément.</td></tr>}
            </tbody>
          </table>
          {data?.notes && <p className="aide">Notes : {data.notes}</p>}
          <div className="modal-actions fiche-bordereau-actions">
            {statut !== "Credite" && <button className="btn lien danger d-supprimer" onClick={() => fait(() => api.del(`/bordereaux/${bordereau.id}`).then(() => true),
              `Supprimer le bordereau ${bordereau.numero}${statut === "Remis" ? " (déjà remis en banque, pas encore crédité)" : ""} ? Les ${t.elements} redeviennent disponibles pour un autre bordereau.`)}>Supprimer</button>}
            {(statut === "Remis" || statut === "Prepare") && <button className="btn lien d-modifier" onClick={() => fait(() => api.post(`/bordereaux/${bordereau.id}/annuler`),
              `Annuler le bordereau ${bordereau.numero} ? Il reste dans l'historique et les ${t.elements} redeviennent disponibles.`)}>Annuler le bordereau</button>}
            {statut === "Credite" && lignes.some((l) => l.etat === "Impaye") && <Link className="btn" to={`/bordereaux/${slug}/impayes`}>Suivi des impayés</Link>}
            <span style={{ flex: 1 }} />
            <a className="btn" href={`/impression/bordereau/${bordereau.id}`} target="_blank" rel="noreferrer">Imprimer</a>
            {statut === "Prepare" && <button className="btn primaire d-modifier" onClick={() => {
              const d = window.prompt("Date du dépôt en banque :", today());
              if (d !== null) fait(() => api.post(`/bordereaux/${bordereau.id}/remettre`, { date: d || null }));
            }}>Remettre en banque</button>}
            {statut === "Remis" && <button className="btn primaire d-modifier" disabled={!data} onClick={() => setMode("credit")}>Crédité… (pointer les {t.elements})</button>}
            {statut !== "Remis" && statut !== "Prepare" && <button className="btn primaire" onClick={onClose}>Fermer</button>}
          </div>
        </>
      )}
    </Modal>
  );
}

/** Suivi des chèques et traites impayés : représentation sur un nouveau bordereau ou régularisation. */
export function BordereauxImpayes() {
  const { slug = "cheques" } = useParams();
  const t = TYPES[slug];
  const [f, setF] = useState({ etat: "Impaye", q: "" });
  const { data, error, reload } = useLoad<any>(`/bordereaux/impayes${qs({ type: t.type, etat: f.etat || null, q: f.q || null })}`, [slug, f.etat, f.q]);
  const [err, setErr] = useState<string | null>(null);
  const suite = async (x: any, quoi: "representer" | "regulariser") => {
    const note = window.prompt(quoi === "representer"
      ? `Représenter ${t.element.toLowerCase()} n° ${x.numero} : il redevient disponible pour un nouveau bordereau${t.type === "Cheques" ? " et de nouveau imputé sur les factures du client" : ""}. Note (facultative) :`
      : `Régulariser ${t.element.toLowerCase()} n° ${x.numero} (payé autrement, abandonné, contentieux clos…) : il sort du suivi. Note :`, "");
    if (note === null) return;
    if (await action(() => api.post(`/bordereaux/lignes/${x.id}/${quoi}`, { date: today(), note: note || null }), setErr)) reload();
  };
  return (
    <>
      <PageHeader titre={`Suivi des ${t.elements} impayés`}>
        <Link className="btn" to={`/bordereaux/${slug}`}>Bordereaux</Link>
      </PageHeader>
      <Erreur msg={error ?? err} />
      {data && <div className="kpis petit">
        <div className={`kpi ${data.enCours.nombre ? "alerte-kpi" : ""}`}><span>Impayés en cours</span><b>{data.enCours.nombre}</b></div>
        <div className={`kpi ${data.enCours.nombre ? "alerte-kpi" : ""}`}><span>Montant à recouvrer</span><b>{money(data.enCours.montant)}</b></div>
      </div>}
      <div className="filtres">
        <select value={f.etat} onChange={(e) => setF({ ...f, etat: e.target.value })}>
          <option value="Impaye">En cours (impayés)</option><option value="Represente">Représentés</option><option value="Regularise">Régularisés</option><option value="">Tous</option>
        </select>
        <input placeholder="N° ou tireur…" value={f.q} onChange={(e) => setF({ ...f, q: e.target.value })} />
      </div>
      <table className="table">
        <thead><tr><th>{t.element}</th><th>Tireur</th><th>Banque</th><th>Échéance</th><th className="num">Montant</th><th>Impayé le</th><th>Motif</th><th>Bordereau</th><th>État</th><th></th></tr></thead>
        <tbody>
          {data?.lignes.map((x: any) => (
            <tr key={x.id}>
              <td>{x.reglementId ? <Link to={`/reglements/${x.reglementId}`}>{x.numero}</Link> : x.numero}{x.reglement && <small className="aide"> · {x.reglement}</small>}</td>
              <td>{x.tierId ? <Link to={`/tiers/${x.tierId}`}>{x.tireur}</Link> : x.tireur}</td><td>{x.banque}</td><td>{date(x.dateEcheance)}</td>
              <td className="num">{money(x.montant)}</td><td>{date(x.dateImpaye)}</td><td>{x.motifImpaye}</td>
              <td><a href={`/impression/bordereau/${x.bordereauId}`} target="_blank" rel="noreferrer">{x.bordereau}</a></td>
              <td><span className={`badge ${x.etat === "Impaye" ? "rouge" : x.etat === "Represente" ? "bleu" : "vert"}`}>{ETATS_REMISE[x.etat]}</span>
                {x.dateSuite && <small className="aide"> {date(x.dateSuite)}</small>}{x.noteSuite && <small className="aide" style={{ display: "block" }}>{x.noteSuite}</small>}</td>
              <td className="actions">{x.etat === "Impaye" && <>
                <button className="btn petit primaire d-modifier" onClick={() => suite(x, "representer")}>Représenter</button>
                <button className="btn petit d-modifier" onClick={() => suite(x, "regulariser")}>Régulariser</button>
              </>}</td>
            </tr>
          ))}
          {data?.lignes.length === 0 && <tr><td colSpan={10} className="vide">Aucun impayé.</td></tr>}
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
  const [remettre, setRemettre] = useState(false);
  useEffect(() => { if (!b.compteBanqueId && l?.comptesBanque?.length) setB((x: any) => ({ ...x, compteBanqueId: l.comptesBanque[0].id })); }, [l]);
  const total = (data ?? []).filter((x) => choix.includes(cle(x))).reduce((s, x) => s + x.montant, 0);
  async function valider() {
    const ids = choix.filter((c) => !c.startsWith("pos-")).map((c) => Number(c.split("-")[1]));
    const paiementTicketIds = choix.filter((c) => c.startsWith("pos-")).map((c) => Number(c.split("-")[1]));
    const r: any = await action(() => api.post("/bordereaux", { type: t.type, ...b, ids, paiementTicketIds }), setErr);
    if (!r) return;
    if (remettre && !(await action(() => api.post(`/bordereaux/${r.id}/remettre`, { date: b.date }), setErr))) return;
    window.open(`/impression/bordereau/${r.id}`, "_blank"); nav(`/bordereaux/${slug}`);
  }
  return (
    <>
      <PageHeader titre={`Nouveau bordereau — ${t.elements}`}>
        <button className="btn" onClick={() => nav(-1)}>Annuler</button>
        <label className="check-entete" title="Sinon le bordereau reste « préparé » : modifiable par suppression jusqu'au dépôt"><input type="checkbox" checked={remettre} onChange={(e) => setRemettre(e.target.checked)} /> Déjà remis en banque</label>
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
