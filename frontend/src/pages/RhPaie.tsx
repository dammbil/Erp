import CompteSelect from "../components/CompteSelect";
import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api, qs } from "../api";
import { date, money, today } from "../format";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, action, bind, useLoad } from "../ui";
import { ChoixEmploye, ChoixMois, ChoixService, TYPES_CONTRAT, telecharger } from "./Rh";
import { CessionsSalaire, EcheancierPret } from "./RhRetenues";
import { locale } from "../i18n";
import { DocumentsWord } from "./RhModeles";
import { ChoixDestination, Destination, EtatOrdre, TransmettrePaiement, contexteOrdres, modeSalaire } from "../components/OrdrePaiement";

export const MOIS = ["", "janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre"];
const STATUTS_BULLETIN: Record<string, string> = { Brouillon: "Brouillon", Valide: "Validé" };
const TYPES_RUB: Record<string, string> = { Gain: "Gain", Retenue: "Retenue sur le net", Cotisation: "Cotisation" };
const MODES: Record<string, string> = { Montant: "Montant", PourcentageBase: "% du salaire de base", QuantiteTaux: "Quantité × taux" };
const m3 = (v: any) => money(v ?? 0);
const csv = (lignes: any[][]) => "﻿" + lignes.map((l) => l.map((x) => `"${String(x ?? "").replace(/"/g, '""').replace(/^(-?\d+)\.(\d+)$/, "$1,$2")}"`).join(";")).join("\r\n");

// ====================================================================== Paie du mois
export function PaieMois() {
  const n = new Date();
  const [m, setM] = useState({ annee: n.getFullYear(), mois: n.getMonth() + 1 });
  const [serviceId, setServiceId] = useState<number | null>(null);
  const [q, setQ] = useState("");
  const [onglet, setOnglet] = useState<"bulletins" | "variables">("bulletins");
  const { data, error, reload } = useLoad<any>(`/rh/paie/bulletins${qs({ ...m, serviceId, q })}`, [m.annee, m.mois, serviceId, q]);
  const [sel, setSel] = useState<Set<number>>(new Set());
  const [err, setErr] = useState<string | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const [ouvert, setOuvert] = useState<number | null>(null);
  const [ordres, setOrdres] = useState<any[] | null>(null);
  const lignes: any[] = data?.lignes ?? [];
  const cloturee = data?.periode?.statut === "Cloturee";
  const ids = sel.size ? [...sel] : null;
  // Bulletins validés, non payés, sans ordre de paiement en cours : à transmettre à la caisse ou à la banque
  const aTransmettre = lignes.filter((l) => l.statut === "Valide" && !l.paye && l.netAPayer > 0 && (!l.ordre || l.ordre.statut === "Rejete" || l.ordre.statut === "Annule")
    && (!ids || ids.includes(l.id)));
  useEffect(() => setSel(new Set()), [m.annee, m.mois]);
  const tot = (k: string) => lignes.reduce((s, l) => s + (l[k] ?? 0), 0);
  async function faire(url: string, corps: any, texte: string, confirmation?: string) {
    setMsg(null);
    const r = await action(() => api.post(url, corps), setErr, confirmation);
    if (r !== undefined) { setMsg(texte.replace("{n}", r?.n ?? "")); reload(); }
  }
  function exporter() {
    telecharger(csv([["Matricule", "Nom", "Service", "Contrat", "Jours", "Brut", "SSC", "Net imposable", "Impôt", "Contribution nationale", "Autres retenues", "Net à payer", "SSC employeur", "AT", "TFP", "FOPROLOS", "Coût employeur", "Statut"],
      ...lignes.map((l) => [l.matricule, l.nomComplet, l.service, TYPES_CONTRAT[l.typeContrat] ?? "", l.joursTravailles, l.brut, l.cnssSalarie, l.netImposable, l.irpp, l.css, l.autresRetenues,
        l.netAPayer, l.cnssPatronal, l.accidentTravail, l.tfp, l.foprolos, l.coutEmployeur, STATUTS_BULLETIN[l.statut]])]), `paie-${m.annee}-${String(m.mois).padStart(2, "0")}.csv`);
  }
  return (
    <>
      <PageHeader titre="Paie">
        <Link className="btn" to="/paie/etats">États et déclarations</Link>
        <button className="btn" onClick={exporter} disabled={!lignes.length}>Exporter (CSV)</button>
        {!cloturee && <button className="btn primaire d-modifier" onClick={() => faire("/rh/paie/calculer", { ...m, employeIds: ids ? lignes.filter((l) => sel.has(l.id)).map((l) => l.employeId) : null },
          "{n} bulletin(s) calculé(s) (les bulletins validés ne sont pas recalculés).")}>Calculer {ids ? `la sélection (${sel.size})` : "la paie"}</button>}
      </PageHeader>
      <div className="filtres">
        <ChoixMois valeur={m} onChange={setM} />
        <ChoixService value={serviceId} onChange={setServiceId} />
        <input placeholder="Employé, matricule…" value={q} onChange={(e) => setQ(e.target.value)} style={{ maxWidth: 200 }} />
        {data?.periode && <Badge statut={cloturee ? "Cloture" : "EnCours"} libelle={cloturee ? `Clôturée le ${new Date(data.periode.clotureLe).toLocaleDateString(locale)}` : "Période ouverte"} />}
      </div>
      <div className="onglets">
        <button className={onglet === "bulletins" ? "actif" : ""} onClick={() => setOnglet("bulletins")}>Bulletins ({lignes.length})</button>
        <button className={onglet === "variables" ? "actif" : ""} onClick={() => setOnglet("variables")}>Éléments variables du mois</button>
      </div>
      <Erreur msg={err ?? error} />
      {msg && <Info>{msg}</Info>}
      {onglet === "variables" ? <Variables annee={m.annee} mois={m.mois} cloturee={cloturee} onChange={reload} /> : <>
        {data?.sansBulletin?.length > 0 && <Info>{data.sansBulletin.length} employé(s) présent(s) dans le mois sans bulletin : {data.sansBulletin.slice(0, 8).map((e: any) => e.nom).join(", ")}{data.sansBulletin.length > 8 ? "…" : ""} — « Calculer la paie » les ajoute.</Info>}
        <div className="kpis petit">
          <div className="kpi"><span>Masse salariale brute</span><b>{m3(tot("brut"))}</b></div>
          <div className="kpi"><span>SSC (salarié + employeur + AT)</span><b>{m3(tot("cnssSalarie") + tot("cnssPatronal") + tot("accidentTravail"))}</b></div>
          <div className="kpi"><span>Impôt + contribution nationale retenus</span><b>{m3(tot("irpp") + tot("css"))}</b></div>
          <div className="kpi"><span>Net à payer</span><b>{m3(tot("netAPayer"))}</b></div>
          <div className="kpi"><span>Coût employeur</span><b>{m3(tot("coutEmployeur"))}</b></div>
          <div className="kpi"><span>Validés · payés</span><b>{lignes.filter((l) => l.statut === "Valide").length} · {lignes.filter((l) => l.paye).length} / {lignes.length}</b></div>
        </div>
        {!cloturee && lignes.length > 0 && <div className="filtres">
          <button className="btn d-modifier" onClick={() => faire("/rh/paie/valider", { ...m, ids }, "Bulletins validés.")}>Valider {ids ? "la sélection" : "tout"}</button>
          <button className="btn d-modifier" onClick={() => faire("/rh/paie/devalider", { ...m, ids }, "Validation annulée.", "Repasser ces bulletins en brouillon ?")}>Annuler la validation</button>
          <button className="btn d-modifier" onClick={() => faire("/rh/paie/payer", { ids: ids ?? lignes.filter((l) => l.statut === "Valide").map((l) => l.id), date: today(), paye: true }, "{n} bulletin(s) marqué(s) payé(s).")}>Marquer payé{ids ? "s" : "s (validés)"}</button>
          <button className="btn d-supprimer" onClick={() => faire("/rh/paie/supprimer", { ...m, ids }, "{n} bulletin(s) supprimé(s) : corrigez les salaires puis relancez « Calculer la paie ».",
            ids ? "Supprimer le calcul des bulletins sélectionnés (brouillons) ?" : "Supprimer tout le calcul de paie du mois (bulletins en brouillon) ?")}>Supprimer le calcul</button>
          <button className="btn d-modifier" onClick={() => faire("/rh/paie/cloturer", m, "Paie du mois clôturée.", "Clôturer la paie du mois ? Les bulletins ne seront plus modifiables.")}>Clôturer le mois</button>
          <span className="aide">Sans sélection, les actions portent sur tous les bulletins du mois.</span>
        </div>}
        {cloturee && <div className="filtres"><button className="btn d-modifier" onClick={() => faire("/rh/paie/rouvrir", m, "Période rouverte.", "Rouvrir la paie de ce mois ?")}>Rouvrir le mois</button></div>}
        {aTransmettre.length > 0 && <div className="filtres">
          <button className="btn primaire d-modifier" onClick={() => setOrdres(aTransmettre)}>{`Transmettre le paiement des salaires (${aTransmettre.length} · ${m3(aTransmettre.reduce((x, l) => x + l.netAPayer, 0))})`}</button>
          <span className="aide">Ordres de paiement vers la caisse (salariés payés en espèces) et vers la banque (virement, chèque) ; les bulletins passent « payés » à leur exécution.</span>
        </div>}
        {ordres && <OrdresSalaires bulletins={ordres} onClose={() => setOrdres(null)} onOk={(r) => { setOrdres(null); setMsg(`${r.crees} ordre(s) de paiement transmis (${m3(r.total)}).${r.erreurs?.length ? " " + r.erreurs.join(" · ") : ""}`); reload(); }} />}
        <div className="defile-x">
          <table className="table">
            <thead><tr>
              <th><input type="checkbox" checked={lignes.length > 0 && lignes.every((l) => sel.has(l.id))} onChange={(e) => setSel(new Set(e.target.checked ? lignes.map((l) => l.id) : []))} /></th>
              <th>Employé</th><th>Service</th><th className="num">Jours</th><th className="num">Brut</th><th className="num">SSC</th><th className="num">Imposable</th><th className="num">Impôt</th>
              <th className="num">Contrib. nat.</th><th className="num">Retenues</th><th className="num">Net à payer</th><th className="num">Coût employeur</th><th>Statut</th></tr></thead>
            <tbody>
              {lignes.map((l) => (
                <tr key={l.id} className="clic" onClick={() => setOuvert(l.id)}>
                  <td onClick={(e) => e.stopPropagation()}><input type="checkbox" checked={sel.has(l.id)} onChange={(e) => { const s = new Set(sel); if (e.target.checked) s.add(l.id); else s.delete(l.id); setSel(s); }} /></td>
                  <td>{l.nomComplet} <span className="aide">{l.matricule}</span><div className="aide">{l.fonction}{l.typeContrat ? ` · ${TYPES_CONTRAT[l.typeContrat]}` : ""}</div>{l.note && <div className="rouge aide">⚠ {l.note}</div>}</td>
                  <td>{l.service}</td><td className="num">{l.joursTravailles}{l.joursAbsence ? <div className="rouge aide">−{l.joursAbsence} abs.</div> : null}</td>
                  <td className="num">{m3(l.brut)}</td><td className="num">{m3(l.cnssSalarie)}</td><td className="num">{m3(l.netImposable)}</td><td className="num">{m3(l.irpp)}</td>
                  <td className="num">{m3(l.css)}</td><td className="num">{l.autresRetenues ? m3(l.autresRetenues) : ""}</td><td className={`num${l.netAPayer < 0 ? " rouge" : ""}`}><b>{m3(l.netAPayer)}</b></td>
                  <td className="num">{m3(l.coutEmployeur)}</td>
                  <td><Badge statut={l.statut === "Valide" ? "Valide" : "Brouillon"} libelle={STATUTS_BULLETIN[l.statut]} />{l.paye && <div className="vert aide">payé {date(l.payeLe)}</div>}
                    {l.ordre && !l.paye && <div onClick={(e) => e.stopPropagation()}><EtatOrdre o={l.ordre} court /></div>}</td>
                </tr>
              ))}
              {lignes.length === 0 && <tr><td colSpan={13} className="vide">Aucun bulletin : cliquez sur « Calculer la paie ».</td></tr>}
            </tbody>
            {lignes.length > 0 && <tfoot><tr><td colSpan={4}>Total ({lignes.length})</td><td className="num">{m3(tot("brut"))}</td><td className="num">{m3(tot("cnssSalarie"))}</td>
              <td className="num">{m3(tot("netImposable"))}</td><td className="num">{m3(tot("irpp"))}</td><td className="num">{m3(tot("css"))}</td><td className="num">{m3(tot("autresRetenues"))}</td>
              <td className="num">{m3(tot("netAPayer"))}</td><td className="num">{m3(tot("coutEmployeur"))}</td><td></td></tr></tfoot>}
          </table>
        </div>
      </>}
      {ouvert && <BulletinModal id={ouvert} onClose={() => setOuvert(null)} onChange={reload} />}
    </>
  );
}

/** Détail d'un bulletin : lignes, cumuls, recalcul, élément variable, impression. */
export function BulletinModal({ id, onClose, onChange }: { id: number; onClose: () => void; onChange: () => void }) {
  const { data, reload } = useLoad<any>(`/rh/paie/bulletins/${id}`, [id]);
  const [err, setErr] = useState<string | null>(null);
  const [ajout, setAjout] = useState<any>(null);
  const rubriques = (useLoad<any[]>("/rh/paie/rubriques").data ?? []).filter((r) => r.actif);
  if (!data) return null;
  const b = data.bulletin;
  const brouillon = b.statut === "Brouillon";
  const recalculer = () => action(() => api.post("/rh/paie/calculer", { annee: b.annee, mois: b.mois, employeIds: [b.employeId] }), setErr).then((r) => { if (r) { reload(); onChange(); } });
  return (
    <Modal titre={`Bulletin ${MOIS[b.mois]} ${b.annee} — ${b.nomComplet}`} onClose={onClose} large>
      <Erreur msg={err} />
      <div className="kpis petit">
        <div className="kpi"><span>Salaire de base · type</span><b>{m3(b.salaireBase)} · {b.typeSalaire}</b></div>
        <div className="kpi"><span>Jours travaillés · absences</span><b>{b.joursTravailles} · {b.joursAbsence}</b></div>
        <div className="kpi"><span>Heures sup.</span><b>{b.heuresSup} h</b></div>
        <div className="kpi"><span>Situation</span><b>{b.chefDeFamille ? "Chef de famille" : "—"} · {b.enfantsACharge} enfant(s)</b></div>
        <div className="kpi"><span>Statut</span><b><Badge statut={brouillon ? "Brouillon" : "Valide"} libelle={STATUTS_BULLETIN[b.statut]} /></b></div>
      </div>
      <table className="table bulletin">
        <thead><tr><th>Rubrique</th><th className="num">Base</th><th className="num">Taux / qté</th><th className="num">Gain</th><th className="num">Retenue</th><th className="num">Part patronale</th></tr></thead>
        <tbody>
          {b.lignes.map((l: any) => (
            <tr key={l.id} className={l.type === "Cotisation" ? "ligne-cotisation" : ""}>
              <td>{l.libelle}{l.type === "Gain" && (!l.soumisCnss || !l.soumisIrpp) && <span className="aide"> ({!l.soumisCnss && !l.soumisIrpp ? "non soumis" : !l.soumisCnss ? "hors SSC" : "non imposable"})</span>}</td>
              <td className="num">{l.base != null ? m3(l.base) : ""}</td>
              <td className="num">{l.taux != null ? `${l.taux} %` : ""}{l.quantite != null ? `${l.taux != null ? " · " : ""}${l.quantite}` : ""}</td>
              <td className="num">{l.gain ? m3(l.gain) : ""}</td><td className="num">{l.retenue ? m3(l.retenue) : ""}</td><td className="num">{l.patronal ? m3(l.patronal) : ""}</td>
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr><td colSpan={3}>Salaire brut · net imposable {m3(b.netImposable)} (frais professionnels {m3(b.fraisProfessionnels)}, déductions familiales {m3(b.deductions)})</td>
            <td className="num">{m3(b.brut)}</td><td className="num">{m3(b.cnssSalarie + b.irpp + b.css + b.autresRetenues)}</td><td className="num">{m3(b.cnssPatronal + b.accidentTravail + b.tfp + b.foprolos)}</td></tr>
          <tr className="net"><td colSpan={4}>Net à payer</td><td className="num" colSpan={2}><b>{m3(b.netAPayer)}</b></td></tr>
        </tfoot>
      </table>
      {data.cumul && <div className="aide">Cumuls {b.annee} : brut {m3(data.cumul.brut)} · SSC {m3(data.cumul.cnss)} · imposable {m3(data.cumul.imposable)} · impôt {m3(data.cumul.irpp)} · contribution {m3(data.cumul.css)} · net {m3(data.cumul.net)}
        {data.soldeConges != null && <> · solde de congés {Number(data.soldeConges).toFixed(2)} j</>} · coût employeur du mois {m3(b.coutEmployeur)}</div>}
      {ajout && (
        <div className="form-grille carte">
          <Field label="Rubrique"><select {...bind(ajout, setAjout).select("rubriqueId")}><Options items={rubriques} label={(r) => `${r.code} — ${r.libelle}`} vide="—" /></select></Field>
          <Field label="Montant / taux"><input {...bind(ajout, setAjout).num("montant")} /></Field>
          <Field label="Quantité"><input type="number" value={ajout.quantite ?? ""} onChange={(e) => setAjout({ ...ajout, quantite: e.target.value === "" ? null : Number(e.target.value) })} /></Field>
          <Field label="Note"><input {...bind(ajout, setAjout).text("note")} /></Field>
          <Field label=" "><button className="btn primaire" onClick={() => action(() => api.post("/rh/paie/variables", ajout), setErr).then((r) => { if (r) { setAjout(null); recalculer(); } })}>Ajouter et recalculer</button></Field>
        </div>
      )}
      <div className="modal-actions">
        <a className="btn" href={`/impression/rh/bulletin/${b.id}`} target="_blank" rel="noreferrer">Imprimer</a>
        <DocumentsWord types={["Bulletin"]} chemin={`bulletin/${b.id}`} />
        <Link className="btn" to={`/rh/employes/${b.employeId}`}>Fiche employé</Link>
        {brouillon && <button className="btn d-supprimer" onClick={() => action(() => api.del(`/rh/paie/bulletins/${b.id}`), setErr, "Supprimer ce bulletin ?").then((r) => { if (r !== undefined) { onChange(); onClose(); } })}>Supprimer</button>}
        {brouillon && <button className="btn d-creer" onClick={() => setAjout({ employeId: b.employeId, annee: b.annee, mois: b.mois, rubriqueId: null, montant: 0, quantite: null, note: "" })}>+ Élément variable</button>}
        {brouillon && <button className="btn d-modifier" onClick={recalculer}>Recalculer</button>}
        {brouillon ? <button className="btn primaire d-modifier" onClick={() => action(() => api.post("/rh/paie/valider", { annee: b.annee, mois: b.mois, ids: [b.id] }), setErr).then((r) => { if (r !== undefined) { reload(); onChange(); } })}>Valider</button>
          : <button className="btn d-modifier" onClick={() => action(() => api.post("/rh/paie/devalider", { annee: b.annee, mois: b.mois, ids: [b.id] }), setErr).then((r) => { if (r !== undefined) { reload(); onChange(); } })}>Repasser en brouillon</button>}
      </div>
    </Modal>
  );
}

function Variables({ annee, mois, cloturee, onChange }: { annee: number; mois: number; cloturee: boolean; onChange: () => void }) {
  const { data, reload } = useLoad<any[]>(`/rh/paie/variables${qs({ annee, mois })}`, [annee, mois]);
  const rubriques = (useLoad<any[]>("/rh/paie/rubriques").data ?? []).filter((r) => r.actif);
  const [v, setV] = useState<any>(null);
  const [g, setG] = useState<any>(null);
  const [apercu, setApercu] = useState<any>(null);
  const [choix, setChoix] = useState<Set<number>>(new Set());
  const [filtre, setFiltre] = useState<number | null>(null);
  const [lot, setLot] = useState<any>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const visibles = (data ?? []).filter((x) => filtre == null || x.rubriqueId === filtre);
  const cibles = choix.size ? visibles.filter((x) => choix.has(x.id)) : visibles;
  const rubriquesSaisies = [...new Map((data ?? []).map((x) => [x.rubriqueId, x.rubrique])).entries()];
  const apres = (r: any, verbe: string) => {
    if (!r) return;
    setChoix(new Set()); setLot(null); reload(); onChange();
    setMsg(`${r.supprimes ?? r.modifies} élément(s) ${verbe}${r.figes ? ` · ${r.figes} laissé(s) tel(s) quel(s) (bulletin validé)` : ""}.`);
  };
  const supprimerLot = () => action(() => api.post("/rh/paie/variables/supprimer", { ids: cibles.map((x) => x.id) }), setErr,
    `Supprimer ${cibles.length} élément(s) variable(s)${choix.size ? " sélectionné(s)" : filtre != null ? " de cette rubrique" : " du mois"} ?`).then((r) => apres(r, "supprimé(s)"));
  const modifierLot = () => action(() => api.post("/rh/paie/variables/modifier", {
    ids: cibles.map((x) => x.id), montant: lot.mode === "montant" ? lot.valeur : null, coefficient: lot.mode === "coefficient" ? lot.valeur : null,
    note: lot.changerNote ? lot.note : null,
  }), setErr).then((r) => apres(r, "modifié(s)"));
  const [err, setErr] = useState<string | null>(null);
  const rub = rubriques.find((r) => r.id === v?.rubriqueId);
  const corpsGroupe = (simulation: boolean) => ({ ...g, annee, mois, prime: g.prime === "autre" ? null : g.prime, simulation, note: g.note || null });
  const simuler = () => action(() => api.post("/rh/paie/variables/groupe", corpsGroupe(true)), setErr).then((r) => r && setApercu(r));
  const appliquer = () => action(() => api.post("/rh/paie/variables/groupe", corpsGroupe(false)), setErr,
    `Ajouter ${apercu ? `${m3(apercu.total)} de prime ` : "la prime "}à la paie de ${MOIS[mois]} ${annee} ?`).then((r: any) => {
      if (r) { setG(null); setApercu(null); reload(); onChange(); }
    });
  return (
    <>
      <div className="filtres">
        {!cloturee && <button className="btn primaire d-creer" onClick={() => setV({ annee, mois, employeId: null, rubriqueId: null, montant: 0, quantite: null, note: "" })}>+ Élément variable</button>}
        {!cloturee && <button className="btn d-creer" onClick={() => setG({ prime: "13", rubriqueId: null, calcul: "MoisSalaire", valeur: 1, prorata: true, reference: "annee", serviceId: null, remplacer: false, note: "" })}>Prime pour tous (13e, 14e mois…)</button>}
        <span className="aide">Primes ponctuelles, commissions, heures saisies, rappels, retenues…</span>
      </div>
      {(data?.length ?? 0) > 0 && <div className="filtres">
        <select value={filtre ?? ""} onChange={(e) => { setFiltre(e.target.value ? Number(e.target.value) : null); setChoix(new Set()); }}>
          <option value="">Toutes les rubriques</option>{rubriquesSaisies.map(([id, l]) => <option key={id} value={id}>{l}</option>)}</select>
        <span style={{ flex: 1 }} />
        {!cloturee && <>
          <span className="aide">{choix.size ? `${choix.size} sélectionné(s)` : `${visibles.length} élément(s) affiché(s)`}</span>
          <button className="btn d-modifier" disabled={!cibles.length} onClick={() => { setErr(null); setLot({ mode: "montant", valeur: cibles[0]?.montant ?? 0, changerNote: false, note: "" }); }}>
            Modifier {choix.size ? "la sélection" : "tout"}</button>
          <button className="btn d-supprimer" disabled={!cibles.length} onClick={supprimerLot}>Supprimer {choix.size ? "la sélection" : "tout"}</button>
        </>}
      </div>}
      <Erreur msg={err} />
      {msg && <div className="alerte succes">{msg}</div>}
      <table className="table">
        <thead><tr><th style={{ width: 30 }}>{!cloturee && <input type="checkbox" checked={visibles.length > 0 && visibles.every((x) => choix.has(x.id))}
          onChange={(e) => setChoix(new Set(e.target.checked ? visibles.map((x) => x.id) : []))} />}</th><th>Employé</th><th>Rubrique</th><th>Type</th><th className="num">Montant / taux</th><th className="num">Quantité</th><th>Note</th><th>Saisi par</th><th></th></tr></thead>
        <tbody>
          {visibles.map((x) => <tr key={x.id} className={cloturee ? "" : "clic"} onClick={() => !cloturee && (setErr(null), setV({ ...x }))}>
            <td onClick={(e) => e.stopPropagation()}>{!cloturee && <input type="checkbox" checked={choix.has(x.id)}
              onChange={(e) => { const n = new Set(choix); if (e.target.checked) n.add(x.id); else n.delete(x.id); setChoix(n); }} />}</td><td>{x.employe}</td><td>{x.rubrique}</td><td>{TYPES_RUB[x.type]}</td><td className="num">{m3(x.montant)}</td><td className="num">{x.quantite ?? ""}</td><td>{x.note}</td>
            <td className="aide">{x.utilisateur}</td><td onClick={(e) => e.stopPropagation()}>{!cloturee && <button className="btn petit lien d-supprimer" onClick={() => action(() => api.del(`/rh/paie/variables/${x.id}`), setErr, "Supprimer ?").then(() => { reload(); onChange(); })}>✕</button>}</td></tr>)}
          {visibles.length === 0 && <tr><td colSpan={9} className="vide">Aucun élément variable ce mois.</td></tr>}
        </tbody>
        {visibles.length > 1 && <tfoot><tr><th colSpan={4}>Total {filtre != null ? "de la rubrique" : ""}</th><th className="num">{m3(visibles.reduce((t, x) => t + x.montant, 0))}</th><th colSpan={4}></th></tr></tfoot>}
      </table>
      {g && (
        <Modal titre={`Prime pour tous — paie de ${MOIS[mois]} ${annee}`} onClose={() => { setG(null); setApercu(null); }} large>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Prime"><select value={g.prime} onChange={(e) => { setG({ ...g, prime: e.target.value }); setApercu(null); }}>
              {["13", "14", "15", "16"].map((n) => <option key={n} value={n}>{n === "13" ? "13e mois (fin d'année)" : `${n}e mois`}</option>)}
              <option value="autre">Autre rubrique…</option></select></Field>
            {g.prime === "autre" && <Field label="Rubrique"><select value={g.rubriqueId ?? ""} onChange={(e) => { setG({ ...g, rubriqueId: e.target.value ? Number(e.target.value) : null }); setApercu(null); }}>
              <Options items={rubriques.filter((r) => r.type === "Gain")} label={(r) => `${r.code} — ${r.libelle}`} vide="—" /></select></Field>}
            <Field label="Calcul"><select value={g.calcul} onChange={(e) => { setG({ ...g, calcul: e.target.value, valeur: e.target.value.startsWith("MoisSalaire") ? 1 : e.target.value === "PourcentageBase" ? 100 : 0 }); setApercu(null); }}>
              <option value="MoisSalaire">Nombre de mois de salaire de base (brut)</option>
              <option value="MoisSalaireNet">Nombre de mois de salaire net</option>
              <option value="PourcentageBase">% du salaire de base</option>
              <option value="Montant">Montant identique pour tous</option></select></Field>
            <Field label={g.calcul.startsWith("MoisSalaire") ? "Nombre de mois" : g.calcul === "PourcentageBase" ? "Pourcentage" : "Montant"}>
              <input type="number" step={g.calcul.startsWith("MoisSalaire") ? 0.25 : 1} value={g.valeur} onChange={(e) => { setG({ ...g, valeur: Number(e.target.value) }); setApercu(null); }} /></Field>
            <Field label="Au prorata du temps de présence" aide="Embauchés ou sortis en cours de période"><input type="checkbox" checked={g.prorata} onChange={(e) => { setG({ ...g, prorata: e.target.checked }); setApercu(null); }} /></Field>
            {g.prorata && <Field label="Période de référence"><select value={g.reference} onChange={(e) => { setG({ ...g, reference: e.target.value }); setApercu(null); }}>
              <option value="annee">Année {annee}</option><option value="12mois">12 mois jusqu'à {MOIS[mois]} {annee}</option></select></Field>}
            <Field label="Service"><ChoixService value={g.serviceId} onChange={(x) => { setG({ ...g, serviceId: x }); setApercu(null); }} vide="Tous les services" /></Field>
            <Field label="Déjà saisie ce mois-ci"><label><input type="checkbox" checked={g.remplacer} onChange={(e) => { setG({ ...g, remplacer: e.target.checked }); setApercu(null); }} /> remplacer</label></Field>
            <Field label="Note sur le bulletin (facultatif)" large><input value={g.note} onChange={(e) => setG({ ...g, note: e.target.value })} /></Field>
          </div>
          {g.calcul === "MoisSalaireNet" && <Info>La prime brute est calculée pour que chaque salarié touche en plus, après CNSS et impôt, le nombre de mois indiqué
            de son salaire net (salaire de base seul, selon sa situation familiale). La prime brute est donc supérieure au net visé.</Info>}
          <p className="aide">Salaire de base en vigueur fin {MOIS[mois]} (journalier × jours du mois, horaire × heures mensuelles). La prime est soumise à la CNSS et à l'IRPP
            comme une prime exceptionnelle (impôt calculé sans annualisation). Les bulletins déjà validés ne sont pas modifiés.</p>
          {apercu && <>
            <table className="table compact">
              <thead><tr><th>Employé</th><th className="num">Salaire de base</th>{apercu.lignes.some((x: any) => x.netMensuel != null) && <><th className="num">Net mensuel</th><th className="num">Net de la prime</th></>}
                <th className="num">Prorata</th><th className="num">Prime brute</th><th></th></tr></thead>
              <tbody>{apercu.lignes.map((x: any) => <tr key={x.id} className={x.statut.endsWith("ignoré") ? "aide" : ""}><td>{x.employe} <small className="aide">{x.matricule}</small></td>
                <td className="num">{m3(x.salaire)}</td>{x.netMensuel != null && <><td className="num">{m3(x.netMensuel)}</td><td className="num">{m3(x.netPrime)}</td></>}
                <td className="num">{x.fraction < 1 ? `${(x.fraction * 100).toFixed(1)} %` : "—"}</td><td className="num"><b>{m3(x.montant)}</b></td><td>{x.statut}</td></tr>)}</tbody>
              <tfoot><tr><th colSpan={apercu.lignes.some((x: any) => x.netMensuel != null) ? 5 : 3}>Total ({apercu.lignes.filter((x: any) => !x.statut.endsWith("ignoré")).length} employé(s))</th><th className="num">{m3(apercu.total)}</th><th></th></tr></tfoot>
            </table>
          </>}
          <div className="modal-actions">
            <button className="btn" onClick={simuler}>Aperçu</button>
            <button className="btn primaire" disabled={!apercu} onClick={appliquer}>Ajouter à la paie de {MOIS[mois]}</button>
          </div>
        </Modal>
      )}
      {v && (
        <Modal titre={`${v.id ? `${v.employe} — ` : "Élément variable — "}${MOIS[mois]} ${annee}`} onClose={() => setV(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            {!v.id && <Field label="Employé" large><ChoixEmploye value={v.employeId} onChange={(x) => setV({ ...v, employeId: x })} /></Field>}
            <Field label="Rubrique" large><select {...bind(v, setV).select("rubriqueId")}><Options items={rubriques} label={(r) => `${r.code} — ${r.libelle}`} vide="—" /></select></Field>
            <Field label={rub?.mode === "PourcentageBase" ? "Taux (% du salaire de base)" : rub?.mode === "QuantiteTaux" ? "Taux unitaire (vide = taux de la rubrique)" : "Montant"}><input {...bind(v, setV).num("montant")} /></Field>
            {rub?.mode === "QuantiteTaux" && <Field label="Quantité (heures, pièces…)"><input type="number" value={v.quantite ?? ""} onChange={(e) => setV({ ...v, quantite: e.target.value === "" ? null : Number(e.target.value) })} /></Field>}
            <Field label="Note" large><input {...bind(v, setV).text("note")} /></Field>
          </div>
          <div className="modal-actions"><button className="btn primaire" onClick={() => action(() => (v.id ? api.put(`/rh/paie/variables/${v.id}`, v) : api.post("/rh/paie/variables", v)), setErr)
            .then((r) => { if (r) { setV(null); reload(); onChange(); } })}>Enregistrer</button></div>
        </Modal>
      )}
      {lot && (
        <Modal titre={`Modifier ${cibles.length} élément(s) variable(s)`} onClose={() => setLot(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Changement"><select value={lot.mode} onChange={(e) => setLot({ ...lot, mode: e.target.value, valeur: e.target.value === "coefficient" ? 1 : cibles[0]?.montant ?? 0 })}>
              <option value="montant">Nouveau montant pour tous</option><option value="coefficient">Multiplier le montant par</option><option value="aucun">Ne pas changer le montant</option></select></Field>
            {lot.mode !== "aucun" && <Field label={lot.mode === "montant" ? "Montant" : "Coefficient"} aide={lot.mode === "coefficient" ? "Ex. 0,5 pour la moitié, 1,1 pour +10 %" : undefined}>
              <input type="number" step={lot.mode === "coefficient" ? 0.05 : 1} value={lot.valeur} onChange={(e) => setLot({ ...lot, valeur: Number(e.target.value) })} /></Field>}
            <Field label="Note"><label><input type="checkbox" checked={lot.changerNote} onChange={(e) => setLot({ ...lot, changerNote: e.target.checked })} /> remplacer la note</label></Field>
            {lot.changerNote && <Field label="Nouvelle note" large><input value={lot.note} onChange={(e) => setLot({ ...lot, note: e.target.value })} /></Field>}
          </div>
          <p className="aide">Les éléments des bulletins validés ne sont pas modifiés ; les bulletins en brouillon sont recalculés.</p>
          <div className="modal-actions"><button className="btn primaire" disabled={lot.mode === "aucun" && !lot.changerNote} onClick={modifierLot}>Appliquer</button></div>
        </Modal>
      )}
    </>
  );
}

// ====================================================================== Prêts et avances
export function PretsSalaries({ employeId }: { employeId?: number }) {
  const [tous, setTous] = useState(false);
  const { data, reload } = useLoad<any[]>(`/rh/paie/prets${qs({ employeId, tous })}`, [employeId, tous]);
  const [p, setP] = useState<any>(null);
  const [ech, setEch] = useState<number | null>(null);
  const [versement, setVersement] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const d = new Date();
  const contenu = (
    <>
      <div className="filtres">
        <button className="btn primaire d-creer" onClick={() => setP({ employeId: employeId ?? null, type: "Avance", date: today(), montant: 0, mensualite: 0, debut: `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}`, motif: "" })}>+ Avance / prêt</button>
        <label><input type="checkbox" checked={tous} onChange={(e) => setTous(e.target.checked)} /> afficher les soldés</label>
      </div>
      <Erreur msg={err} />
      <table className="table">
        <thead><tr>{!employeId && <th>Employé</th>}<th>Type</th><th>Date</th><th className="num">Montant</th><th className="num">Mensualité</th><th>Retenue dès</th><th className="num">Remboursé</th><th className="num">Reste</th><th>Motif</th><th>Versement</th><th></th></tr></thead>
        <tbody>
          {data?.map((x) => (
            <tr key={x.id} className="clic" onClick={() => setP({ ...x, debut: `${Math.floor(x.debutRetenue / 100)}-${String(x.debutRetenue % 100).padStart(2, "0")}` })}>
              {!employeId && <td><Link to={`/rh/employes/${x.employeId}`} onClick={(e) => e.stopPropagation()}>{x.employe}</Link></td>}
              <td>{x.type === "Avance" ? "Avance sur salaire" : "Prêt"}</td><td>{date(x.date)}</td><td className="num">{m3(x.montant)}</td><td className="num">{m3(x.mensualite)}</td>
              <td>{MOIS[x.debutRetenue % 100]} {Math.floor(x.debutRetenue / 100)}</td><td className="num">{m3(x.rembourse)}</td><td className="num"><b>{m3(x.reste)}</b>{x.solde && <span className="vert"> soldé</span>}</td>
              <td>{x.motif}{x.moisReportes && <small className="aide" style={{ display: "block" }}>Reporté : {x.moisReportes.split(",").map((c: string) => `${MOIS[Number(c) % 100]} ${Math.floor(Number(c) / 100)}`).join(", ")}</small>}</td>
              <td onClick={(e) => e.stopPropagation()}>{x.verseLe ? <span className="vert aide">{`Versé le ${date(x.verseLe)} (${x.modeVersement ?? ""})`}</span>
                : <>{x.ordre && <EtatOrdre o={x.ordre} court />}
                  {(!x.ordre || x.ordre.statut === "Rejete" || x.ordre.statut === "Annule") &&
                    <button className="btn petit d-modifier" onClick={() => setVersement(x)}>Transmettre le paiement</button>}</>}</td>
              <td className="nowrap"><button className="btn petit lien" onClick={(e) => { e.stopPropagation(); setEch(x.id); }}>Échéancier</button>
                <button className="btn petit lien d-supprimer" onClick={(e) => { e.stopPropagation(); action(() => api.del(`/rh/paie/prets/${x.id}`), setErr, "Supprimer ?").then(reload); }}>✕</button></td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={11} className="vide">Aucune avance ni prêt en cours.</td></tr>}
        </tbody>
      </table>
      {p && (
        <Modal titre={p.id ? "Avance / prêt" : "Nouvelle avance / nouveau prêt"} onClose={() => setP(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            {!p.id && !employeId && <Field label="Employé" large><ChoixEmploye value={p.employeId} onChange={(x) => setP({ ...p, employeId: x })} /></Field>}
            {!p.id && <Field label="Type"><select {...bind(p, setP).text("type")}><option value="Avance">Avance sur salaire</option><option value="Pret">Prêt</option></select></Field>}
            {!p.id && <Field label="Date"><input {...bind(p, setP).date("date")} /></Field>}
            <Field label="Montant"><input {...bind(p, setP).num("montant")} /></Field>
            <Field label="Retenue mensuelle" aide="Avance : en général le montant entier"><input {...bind(p, setP).num("mensualite")} /></Field>
            <Field label="Première retenue (mois)"><input type="month" value={p.debut} onChange={(e) => setP({ ...p, debut: e.target.value })} /></Field>
            <Field label="Motif" large><input {...bind(p, setP).text("motif")} /></Field>
            {p.id && <Field label="Soldé"><input {...bind(p, setP).check("solde")} /></Field>}
          </div>
          <div className="modal-actions"><button className="btn primaire" onClick={() => {
            const corps = { ...p, debutRetenue: Number(String(p.debut).replace("-", "")) };
            action(() => (p.id ? api.put(`/rh/paie/prets/${p.id}`, corps) : api.post("/rh/paie/prets", corps)), setErr).then((r) => { if (r) { setP(null); reload(); } });
          }}>Enregistrer</button></div>
        </Modal>
      )}
      {ech && <EcheancierPret id={ech} onClose={() => setEch(null)} onChange={reload} />}
      {versement && <TransmettrePaiement origine={{ pretSalarieId: versement.id }} montant={versement.montant} beneficiaire={versement.employe ?? ""}
        onClose={() => setVersement(null)} onOk={() => { setVersement(null); reload(); }} />}
    </>
  );
  if (employeId) return contenu;
  return <><PageHeader titre="Avances et prêts au personnel" /><Info>Les mensualités sont retenues automatiquement sur les bulletins à partir du mois choisi, jusqu'au remboursement complet (comptées sur les bulletins validés). L'échéancier permet de reporter une échéance et d'enregistrer un remboursement anticipé hors paie.</Info>{contenu}</>;
}

/** Onglet « Paie » de la fiche employé : éléments fixes, avances et prêts, bulletins. */
export function PaieEmploye({ employeId }: { employeId: number }) {
  const fixes = useLoad<any[]>(`/rh/paie/elements-fixes${qs({ employeId })}`, [employeId]);
  const bulletins = useLoad<any[]>(`/rh/paie/employes/${employeId}/bulletins`, [employeId]);
  const rubriques = (useLoad<any[]>("/rh/paie/rubriques").data ?? []).filter((r) => r.actif);
  const [f, setF] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [ouvert, setOuvert] = useState<number | null>(null);
  if (fixes.error) return <Info>Accès à la paie réservé aux profils ayant le droit « RH : paie ».</Info>;
  return (
    <>
      <h3>Éléments permanents de paie</h3>
      <div className="filtres"><button className="btn petit d-creer" onClick={() => setF({ employeId, rubriqueId: null, montant: 0, quantite: null, du: null, au: null, note: "" })}>+ Prime / indemnité / retenue fixe</button></div>
      <Erreur msg={err} />
      <table className="table">
        <thead><tr><th>Rubrique</th><th>Type</th><th className="num">Montant / taux</th><th>Du</th><th>Au</th><th>Note</th><th></th></tr></thead>
        <tbody>
          {fixes.data?.map((x) => <tr key={x.id} className="clic" onClick={() => setF(x)}><td>{x.rubrique}</td><td>{TYPES_RUB[x.type]}</td><td className="num">{m3(x.montant)}{x.mode === "PourcentageBase" ? " %" : ""}</td>
            <td>{date(x.du)}</td><td>{date(x.au)}</td><td>{x.note}</td>
            <td><button className="btn petit lien d-supprimer" onClick={(e) => { e.stopPropagation(); action(() => api.del(`/rh/paie/elements-fixes/${x.id}`), setErr, "Supprimer ?").then(fixes.reload); }}>✕</button></td></tr>)}
          {fixes.data?.length === 0 && <tr><td colSpan={7} className="vide">Aucun élément : seul le salaire de base est payé.</td></tr>}
        </tbody>
      </table>
      <h3>Avances et prêts</h3>
      <PretsSalaries employeId={employeId} />
      <h3>Cessions, saisies et pensions</h3>
      <CessionsSalaire employeId={employeId} />
      <h3>Bulletins</h3>
      <table className="table">
        <thead><tr><th>Mois</th><th className="num">Brut</th><th className="num">SSC</th><th className="num">Impôt + contrib.</th><th className="num">Net</th><th>Statut</th><th></th></tr></thead>
        <tbody>
          {bulletins.data?.map((b) => <tr key={b.id} className="clic" onClick={() => setOuvert(b.id)}><td>{MOIS[b.mois]} {b.annee}</td><td className="num">{m3(b.brut)}</td><td className="num">{m3(b.cnssSalarie)}</td>
            <td className="num">{m3(b.irpp + b.css)}</td><td className="num"><b>{m3(b.netAPayer)}</b></td><td><Badge statut={b.statut === "Valide" ? "Valide" : "Brouillon"} libelle={STATUTS_BULLETIN[b.statut]} />{b.paye && <span className="vert aide"> payé</span>}</td>
            <td><a href={`/impression/rh/bulletin/${b.id}`} target="_blank" rel="noreferrer" onClick={(e) => e.stopPropagation()}>Imprimer</a></td></tr>)}
          {bulletins.data?.length === 0 && <tr><td colSpan={7} className="vide">Aucun bulletin.</td></tr>}
        </tbody>
      </table>
      {f && (
        <Modal titre="Élément permanent de paie" onClose={() => setF(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Rubrique" large><select {...bind(f, setF).select("rubriqueId")}><Options items={rubriques} label={(r) => `${r.code} — ${r.libelle}`} vide="—" /></select></Field>
            <Field label="Montant (ou taux selon la rubrique)" aide="0 = valeur de la rubrique"><input {...bind(f, setF).num("montant")} /></Field>
            <Field label="Quantité"><input type="number" value={f.quantite ?? ""} onChange={(e) => setF({ ...f, quantite: e.target.value === "" ? null : Number(e.target.value) })} /></Field>
            <Field label="À partir du"><input {...bind(f, setF).date("du")} /></Field>
            <Field label="Jusqu'au"><input {...bind(f, setF).date("au")} /></Field>
            <Field label="Note" large><input {...bind(f, setF).text("note")} /></Field>
          </div>
          <div className="modal-actions"><button className="btn primaire" onClick={() => action(() => (f.id ? api.put(`/rh/paie/elements-fixes/${f.id}`, f) : api.post("/rh/paie/elements-fixes", f)), setErr).then((r) => { if (r) { setF(null); fixes.reload(); } })}>Enregistrer</button></div>
        </Modal>
      )}
      {ouvert && <BulletinModal id={ouvert} onClose={() => setOuvert(null)} onChange={bulletins.reload} />}
    </>
  );
}

// ====================================================================== Paramètres de paie
export function ParametresPaiePage() {
  const [onglet, setOnglet] = useState("taux");
  return (
    <>
      <PageHeader titre="Paramètres de paie" />
      <div className="onglets">{([["taux", "Taux et barème"], ["rubriques", "Rubriques"]] as [string, string][]).map(([k, l]) =>
        <button key={k} className={onglet === k ? "actif" : ""} onClick={() => setOnglet(k)}>{l}</button>)}</div>
      {onglet === "taux" && <TauxPaie />}
      {onglet === "rubriques" && <Rubriques />}
    </>
  );
}

function TauxPaie() {
  const { data, reload } = useLoad<any>("/rh/paie/parametres");
  const [p, setP] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState(false);
  useEffect(() => { if (data) setP(data); }, [data]);
  if (!p) return null;
  const b = bind(p, setP);
  const tranches = String(p.baremeIrpp).split(";").map((x) => x.split(":"));
  const setTranches = (t: string[][]) => setP({ ...p, baremeIrpp: t.map((x) => x.join(":")).join(";") });
  const N = (k: string, l: string, aide?: string) => <Field key={k} label={l} aide={aide}><input {...b.num(k)} /></Field>;
  const jo = p.pays !== "TN";
  return (
    <>
      <Erreur msg={err} />
      {ok && <Info>Paramètres enregistrés : ils s'appliquent aux prochains calculs (les bulletins validés ne changent pas).</Info>}
      <div className="form-grille">
        <Field label="Législation appliquée">
          <select value={p.pays ?? "JO"} onChange={(e) => setP({ ...p, pays: e.target.value })}>
            <option value="JO">Jordanie — SSC, impôt sur le revenu, contribution nationale</option>
            <option value="TN">Tunisie — CNSS, IRPP, CSS, TFP, FOPROLOS</option>
          </select>
        </Field>
      </div>
      {jo ? <Info>Valeurs livrées (Jordanie, 2026) : sécurité sociale salarié 7,5 % (vieillesse 6,5 % + chômage 1 %) et employeur 14,25 % (vieillesse 11 %,
        accident du travail 2 %, maternité 0,75 %, chômage 0,5 %) dans la limite du salaire plafond ; impôt sur le revenu (loi 38/2018) 5 / 10 / 15 / 20 / 25 / 30 %,
        exonérations 9 000 (personnelle) + 9 000 (personnes à charge) + 3 000 au plus sur justificatifs ; contribution nationale 1 % au-delà de 200 000 ;
        salaire minimum 290 JOD ; heures sup. +25 %, repos et fériés +50 %. Vérifiez chaque année le plafond SSC et les décisions du gouvernement.</Info>
        : <Info>Valeurs tunisiennes : loi de finances 2026 (barème IRPP de la LF 2025, CSS 0,5 %), CNSS régime général, SMIG du décret n° 67-2026.</Info>}
      <h3>Sécurité sociale{jo ? " (SSC)" : ""} et taxes patronales (%)</h3>
      <div className="form-grille">
        {jo ? <>{N("tauxCnssSalarie", "SSC salarié — vieillesse, invalidité, décès")}{N("tauxPerteEmploiSalarie", "SSC salarié — chômage")}
          {N("tauxCnssPatronal", "SSC employeur — vieillesse, accident du travail, maternité")}{N("tauxPerteEmploiPatronal", "SSC employeur — chômage")}
          {N("plafondCnssMensuel", "Salaire plafond mensuel soumis (JOD)", "3 733 en 2026, indexé chaque année ; 0 = sans plafond")}</>
          : <>{N("tauxCnssSalarie", "CNSS salarié")}{N("tauxPerteEmploiSalarie", "Perte d'emploi salarié")}{N("tauxCnssPatronal", "CNSS employeur")}{N("tauxPerteEmploiPatronal", "Perte d'emploi employeur")}
          {N("tauxTfp", "TFP", "1 % industries manufacturières, 2 % autres")}{N("tauxFoprolos", "FOPROLOS")}</>}
        <Field label={jo ? "Contrats sans sécurité sociale" : "Contrats sans CNSS"} aide="Codes séparés par des virgules (Stage…)"><input {...b.text("contratsSansCnss")} /></Field>
        <Field label="Contrats sans part patronale"><input {...b.text("contratsSansCnssPatronale")} /></Field>
        {!jo && <Field label="Contrats sans TFP / FOPROLOS"><input {...b.text("contratsSansTaxes")} /></Field>}
      </div>
      <div className="aide">Taux complémentaire d'accident du travail : fiche employeur (Paramètres RH). Codes de contrat : {Object.keys(TYPES_CONTRAT).join(", ")}.</div>
      <h3>Impôt sur le revenu (barème annuel)</h3>
      <table className="table" style={{ maxWidth: 460 }}>
        <thead><tr><th>À partir de ({jo ? "JOD" : "TND"} / an)</th><th>Taux %</th><th></th></tr></thead>
        <tbody>
          {tranches.map((t, i) => (
            <tr key={i}>
              <td><input type="number" value={t[0]} onChange={(e) => { const c = tranches.map((x) => [...x]); c[i][0] = e.target.value; setTranches(c); }} /></td>
              <td><input type="number" value={t[1]} onChange={(e) => { const c = tranches.map((x) => [...x]); c[i][1] = e.target.value; setTranches(c); }} /></td>
              <td>{i > 0 && <button className="btn petit lien" onClick={() => setTranches(tranches.filter((_, j) => j !== i))}>✕</button>}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <button className="btn petit" onClick={() => setTranches([...tranches, ["", ""]])}>+ Tranche</button>
      {jo ? (
        <div className="form-grille" style={{ marginTop: 10 }}>
          {N("exonerationPersonnelle", "Exonération personnelle / an", "9 000 JOD")}{N("exonerationPersonnesACharge", "Exonération personnes à charge / an", "9 000 JOD, une fois par famille (conjoint, enfants, parents)")}
          {N("plafondExonerationsSupplementaires", "Plafond des exonérations sur justificatifs / an", "3 000 JOD : santé, études, loyer, intérêts du logement")}
          {N("tauxCss", "Contribution nationale (%)", "1 %")}{N("seuilExonerationAnnuel", "Seuil de la contribution nationale (revenu imposable / an)", "200 000 JOD")}
          <Field label="Déduire les cotisations SSC du revenu imposable"><input {...b.check("deduireCotisationsImposable")} /></Field>
        </div>
      ) : (
        <div className="form-grille" style={{ marginTop: 10 }}>
          {N("tauxCss", "CSS (%)", "0,5 % en 2026, 1 % de droit commun")}{N("seuilExonerationAnnuel", "Revenu annuel exonéré (CSS)")}
          {N("tauxFraisProfessionnels", "Frais professionnels (%)")}{N("plafondFraisProfessionnels", "Plafond annuel des frais professionnels")}
          {N("deductionChefFamille", "Déduction chef de famille / an")}{N("deductionEnfant", "Déduction par enfant / an")}{N("nbEnfantsMax", "Nombre d'enfants maximum")}
          {N("deductionEtudiant", "Enfant étudiant non boursier / an")}{N("deductionHandicape", "Enfant handicapé / an")}
          {N("tauxDeductionParent", "Parent à charge (% du revenu)")}{N("plafondDeductionParent", "Plafond par parent / an")}
        </div>
      )}
      <h3>Salaire minimum, durée et majorations</h3>
      <div className="form-grille">
        {jo ? <>{N("smigMensuel48", "Salaire minimum mensuel (JOD)", "290 JOD depuis le 01/01/2025, gelé jusqu'à fin 2027")}{N("smigHoraire48", "Salaire minimum horaire (JOD)")}</>
          : <>{N("smigMensuel48", "SMIG mensuel 48 h")}{N("smigMensuel40", "SMIG mensuel 40 h")}{N("smigHoraire48", "SMIG horaire 48 h")}{N("smigHoraire40", "SMIG horaire 40 h")}</>}
        {N("joursMois", jo ? "Jours du mois (salaire journalier)" : "Jours ouvrables du mois", jo ? "Jordanie : salaire mensuel / 30" : "Base des retenues pour absence (26)")}
        {N("majorationHeuresSup", "Majoration heures sup. (%)", jo ? "Code du travail, art. 59 : 125 % du salaire, soit +25 %" : "Régime 48 h : 75 %")}
        {!jo && N("majorationHeuresComplementaires", "Heures complémentaires (%)", "Régime 40 h, au-delà de 40 h")}
        {N("majorationFerieTravaille", jo ? "Repos hebdomadaire, fêtes et fériés travaillés (%)" : "Férié travaillé (%)", jo ? "150 % du salaire, soit +50 %" : undefined)}{N("majorationNuit", "Majoration de nuit (%)")}
        {N("arrondiNet", "Arrondi du net", jo ? "0 = au fils ; 0,005 ; 0,1 ; 1" : "0 = au millime ; 0,1 ; 1")}
        <Field label="Retenir les absences de la présence"><input {...b.check("retenirAbsences")} /></Field>
        <Field label="Payer les heures sup. de la présence"><input {...b.check("payerHeuresSup")} /></Field>
        {N("majorationReposHebdo", "Jour de repos travaillé (%)")}
        <Field label="Heures sup. de la présence à approuver" aide="Reprises dans Heures supplémentaires, payées une fois approuvées"><input {...b.check("validerHeuresSup")} /></Field>
        {N("plafondHeuresSupAnnuel", "Alerte heures sup. / an", "0 = aucune alerte")}
      </div>
      <h3>Cessions, saisies et oppositions</h3>
      <div className="form-grille">
        {N("quotiteCessible", "Quotité cessible (% du net)", "Plafond des cessions, saisies et oppositions ; pensions alimentaires hors plafond")}
        {N("netMinimumProtege", "Net minimum laissé au salarié", "Après toutes les retenues de cessions ; 0 = aucun")}
      </div>
      <div className="aide">Réglez la quotité selon les textes et décisions qui s'appliquent à votre entreprise (avec votre conseil juridique).</div>
      <div className="filtres" style={{ marginTop: 14 }}><button className="btn primaire d-modifier" onClick={() => action(() => api.put("/rh/paie/parametres", p), setErr).then((r) => { if (r) { setOk(true); reload(); } })}>Enregistrer</button></div>
    </>
  );
}

function Rubriques() {
  const { data, reload } = useLoad<any[]>("/rh/paie/rubriques");
  const [r, setR] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const b = r ? bind(r, setR) : null;
  return (
    <>
      <div className="filtres"><button className="btn primaire d-creer" onClick={() => setR({ code: "", libelle: "", type: "Gain", mode: "Montant", valeur: 0, soumisCnss: true, soumisIrpp: true, ordre: 300, actif: true })}>+ Rubrique</button>
        <span className="aide">Le salaire de base, les absences, les heures sup., les cotisations, l'impôt sur le revenu et les prêts sont calculés automatiquement.</span></div>
      <Erreur msg={err} />
      <table className="table">
        <thead><tr><th>Code</th><th>Libellé</th><th>Type</th><th>Calcul</th><th className="num">Valeur</th><th>SSC</th><th>Impôt</th><th>Proratisée</th><th>Exceptionnelle</th><th>Active</th><th></th></tr></thead>
        <tbody>
          {data?.map((x) => (
            <tr key={x.id} className={`clic${x.actif ? "" : " inactif"}`} onClick={() => setR(x)}>
              <td>{x.code}</td><td>{x.libelle}</td><td>{TYPES_RUB[x.type]}</td><td>{MODES[x.mode]}</td><td className="num">{x.valeur || ""}</td>
              <td>{x.soumisCnss ? "✓" : ""}</td><td>{x.soumisIrpp ? "✓" : ""}</td><td>{x.proratisee ? "✓" : ""}</td><td>{x.exceptionnelle ? "✓" : ""}</td><td>{x.actif ? "✓" : ""}</td>
              <td><button className="btn petit lien d-supprimer" onClick={(e) => { e.stopPropagation(); action(() => api.del(`/rh/paie/rubriques/${x.id}`), setErr, "Supprimer ?").then(reload); }}>✕</button></td>
            </tr>
          ))}
        </tbody>
      </table>
      {r && b && (
        <Modal titre="Rubrique de paie" onClose={() => setR(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Code"><input {...b.text("code")} /></Field>
            <Field label="Libellé"><input {...b.text("libelle")} /></Field>
            <Field label="Type"><select {...b.text("type")}><option value="Gain">Gain (entre dans le brut)</option><option value="Retenue">Retenue sur le net</option></select></Field>
            <Field label="Calcul"><select {...b.text("mode")}>{Object.entries(MODES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
            <Field label={r.mode === "PourcentageBase" ? "Taux par défaut (%)" : r.mode === "QuantiteTaux" ? "Taux unitaire par défaut" : "Montant par défaut"}><input {...b.num("valeur")} /></Field>
            <Field label="Ordre sur le bulletin"><input {...b.num("ordre")} /></Field>
            {r.type === "Gain" && <>
              <Field label="Soumis à la sécurité sociale"><input {...b.check("soumisCnss")} /></Field>
              <Field label="Soumis à l'impôt sur le revenu"><input {...b.check("soumisIrpp")} /></Field>
              <Field label="Proratisée selon la présence"><input {...b.check("proratisee")} /></Field>
              <Field label="Prime exceptionnelle (non mensuelle)" aide="Impôt calculé sans annualisation"><input {...b.check("exceptionnelle")} /></Field>
              <Field label="Avantage en nature"><input {...b.check("avantageNature")} /></Field>
            </>}
            <Field label="Compte comptable" aide={r.type === "Gain" ? "Par défaut : salaires" : r.type === "Retenue" ? "Par défaut : personnel - avances" : undefined}>
              <CompteSelect value={r.compteComptable} natures={r.type === "Gain" ? ["Charge"] : ["Actif", "Passif"]} defaut={r.type === "Gain" ? "salaires" : "personnel"} onChange={(v) => setR({ ...r, compteComptable: v })} /></Field>
            <Field label="Active"><input {...b.check("actif")} /></Field>
          </div>
          <div className="modal-actions"><button className="btn primaire" onClick={() => action(() => (r.id ? api.put(`/rh/paie/rubriques/${r.id}`, r) : api.post("/rh/paie/rubriques", r)), setErr).then((x) => { if (x) { setR(null); reload(); } })}>Enregistrer</button></div>
        </Modal>
      )}
    </>
  );
}

/** Simulateur dans les deux sens : brut → net, ou net → brut (salaire de base à proposer pour un net garanti). */
export function SimulateurPaie() {
  const [s, setS] = useState<any>({ sens: "netVersBrut", brut: 1000, net: 900, primes: 0, primeExceptionnelle: 0, primesNonSoumises: 0, retenues: 0, chefDeFamille: false, exonerationsSupplementaires: 0,
    enfants: 0, etudiants: 0, handicapes: 0, parents: 0, typeContrat: "Cdi", heuresHebdomadaires: 48, tauxAccidentTravail: null });
  const [r, setR] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const t = setTimeout(() => { setErr(null); api.post("/rh/paie/simuler", s).then(setR).catch((e) => { setErr(e.message); setR(null); }); }, 300);
    return () => clearTimeout(t);
  }, [s]);
  const b = bind(s, setS);
  const x = r?.resultat;
  const inverse = s.sens === "netVersBrut";
  return (
    <>
      <PageHeader titre="Simulateur de paie" />
      <div className="onglets">
        <button className={inverse ? "actif" : ""} onClick={() => setS({ ...s, sens: "netVersBrut", net: x?.netAPayer ?? s.net })}>Net → brut</button>
        <button className={!inverse ? "actif" : ""} onClick={() => setS({ ...s, sens: "brutVersNet", brut: r?.salaireBase ?? s.brut })}>Brut → net</button>
      </div>
      <Info>{inverse ? "Indiquez le net mensuel à garantir : le simulateur calcule le salaire de base brut nécessaire, compte tenu des primes, indemnités, situation familiale et contrat."
        : "Indiquez le salaire de base brut : le simulateur calcule les cotisations, l'impôt, le net et le coût employeur."} Paramètres de paie en vigueur (Paie › Taux, barème et rubriques).</Info>
      <div className="grille2">
        <div>
          <h3>Rémunération</h3>
          <div className="form-grille">
            {inverse ? <Field label="Net à payer souhaité (mensuel)"><input {...b.num("net")} autoFocus /></Field>
              : <Field label="Salaire de base brut (mensuel)"><input {...b.num("brut")} autoFocus /></Field>}
            <Field label="Primes et indemnités soumises" aide="Présence, transport, rendement… (fixes)"><input {...b.num("primes")} /></Field>
            <Field label="Prime exceptionnelle du mois" aide="13e mois, bilan : imposée sans annualisation"><input {...b.num("primeExceptionnelle")} /></Field>
            <Field label="Indemnités non soumises" aide="Remboursements de frais…"><input {...b.num("primesNonSoumises")} /></Field>
            <Field label="Retenues sur le net" aide="Avance, prêt, opposition…"><input {...b.num("retenues")} /></Field>
          </div>
          <h3>Contrat</h3>
          <div className="form-grille">
            <Field label="Type de contrat" aide="Stage : sans sécurité sociale (paramétrable)">
              <select {...b.text("typeContrat")}>{Object.entries(TYPES_CONTRAT).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
            <Field label="Régime horaire"><select value={s.heuresHebdomadaires} onChange={(e) => setS({ ...s, heuresHebdomadaires: Number(e.target.value) })}><option value={48}>48 h / semaine</option><option value={40}>40 h / semaine</option></select></Field>
            <Field label="Taux accident du travail (%)" aide="Vide = taux de la fiche employeur"><input type="number" step="0.1" value={s.tauxAccidentTravail ?? ""} onChange={(e) => setS({ ...s, tauxAccidentTravail: e.target.value === "" ? null : Number(e.target.value) })} /></Field>
          </div>
          <h3>Situation familiale</h3>
          <div className="form-grille">
            <Field label="Marié(e) / personnes à charge" aide="Exonération personnes à charge (9 000 JOD / an)"><input {...b.check("chefDeFamille")} /></Field>
            <Field label="Exonérations sur justificatifs (JOD / an)" aide="Santé, études, loyer, intérêts du logement : 3 000 au plus"><input {...b.num("exonerationsSupplementaires")} /></Field>
            <Field label="Enfants à charge"><input {...b.num("enfants")} /></Field>
            <Field label="Enfants étudiants"><input {...b.num("etudiants")} /></Field>
            <Field label="Enfants handicapés"><input {...b.num("handicapes")} /></Field>
            <Field label="Parents à charge"><input {...b.num("parents")} /></Field>
          </div>
        </div>
        <div className="carte">
          <Erreur msg={err} />
          {r?.alerte && <div className="rouge" style={{ marginBottom: 8 }}>⚠ {r.alerte}</div>}
          {x && <table className="table">
            <tbody>
              <tr className={inverse ? "net" : ""}><td><b>Salaire de base brut{inverse ? " à proposer" : ""}</b></td><td className="num"><b>{m3(r.salaireBase)}</b></td></tr>
              {x.brut !== r.salaireBase && <tr><td>Salaire brut total (primes comprises)</td><td className="num">{m3(x.brut)}</td></tr>}
              <tr><td>Sécurité sociale salarié (SSC)</td><td className="num">− {m3(x.cnssSalarie)}</td></tr>
              <tr><td className="aide">Exonérations (mois)</td><td className="num aide">{m3(x.fraisProfessionnels)} · {m3(x.deductions)}</td></tr>
              <tr><td className="aide">Net imposable (mois) · base annuelle</td><td className="num aide">{m3(x.netImposable)} · {m3(x.netImposableAnnuel)}</td></tr>
              <tr><td>Impôt sur le revenu</td><td className="num">− {m3(x.irpp)}</td></tr>
              <tr><td>Contribution nationale</td><td className="num">− {m3(x.css)}</td></tr>
              {x.autresRetenues > 0 && <tr><td>Retenues sur le net</td><td className="num">− {m3(x.autresRetenues)}</td></tr>}
              <tr className={!inverse ? "net" : ""}><td><b>Net à payer</b></td><td className="num"><b>{m3(x.netAPayer)}</b></td></tr>
              <tr><td className="aide">Taux de prélèvement salarié (SSC + impôt + contribution)</td><td className="num aide">{r.tauxPrelevement} %</td></tr>
              <tr><td>SSC employeur · accident du travail complémentaire</td><td className="num">{m3(x.cnssPatronal)} · {m3(x.accidentTravail)}</td></tr>
              {(x.tfp > 0 || x.foprolos > 0) && <tr><td>TFP · FOPROLOS</td><td className="num">{m3(x.tfp)} · {m3(x.foprolos)}</td></tr>}
              <tr><td><b>Coût employeur mensuel</b></td><td className="num"><b>{m3(x.coutEmployeur)}</b></td></tr>
              <tr><td className="aide">Coût employeur annuel (× 12, hors prime exceptionnelle)</td><td className="num aide">{m3((x.coutEmployeur - s.primeExceptionnelle * (1 + (x.cnssPatronal + x.accidentTravail + x.tfp + x.foprolos) / Math.max(1, x.brut))) * 12)}</td></tr>
            </tbody>
          </table>}
        </div>
      </div>
    </>
  );
}

// ====================================================================== États et déclarations
export function EtatsPaie() {
  const n = new Date();
  const [onglet, setOnglet] = useState("journal");
  const [annee, setAnnee] = useState(n.getFullYear());
  const [moisDe, setMoisDe] = useState(n.getMonth() + 1);
  const [moisA, setMoisA] = useState(n.getMonth() + 1);
  const [trim, setTrim] = useState(Math.floor(n.getMonth() / 3) + 1);
  const url = onglet === "journal" ? `/rh/paie/etats/journal${qs({ annee, moisDe, moisA })}` : onglet === "cnss" ? `/rh/paie/etats/cnss${qs({ annee, trimestre: trim })}`
    : onglet === "retenues" ? `/rh/paie/etats/retenues${qs({ annee })}` : onglet === "annuel" ? `/rh/paie/etats/annuel${qs({ annee })}` : `/rh/paie/etats/virements${qs({ annee, mois: moisDe })}`;
  const { data, error } = useLoad<any>(url, [url]);
  const choixMois = (v: number, set: (n: number) => void) => <select value={v} onChange={(e) => set(Number(e.target.value))}>{MOIS.slice(1).map((m, i) => <option key={i} value={i + 1}>{m}</option>)}</select>;
  function exporter() {
    if (!data) return;
    let l: any[][] = [];
    try {
    if (onglet === "journal") l = [["Matricule", "Nom", "Service", "Brut", "SSC", "Net imposable", "Impôt", "Contribution nationale", "Retenues", "Net", "Coût employeur"],
      ...data.employes.map((e: any) => [e.matricule, e.nomComplet, e.service, e.brut, e.cnss, e.imposable, e.irpp, e.css, e.retenues, e.net, e.cout])];
    if (onglet === "cnss") l = [["N° assuré SSC", "N° national", "Matricule", "Nom et prénom", `Salaire ${MOIS[(trim - 1) * 3 + 1]}`, `Salaire ${MOIS[(trim - 1) * 3 + 2]}`, `Salaire ${MOIS[(trim - 1) * 3 + 3]}`, "Total trimestre", "Cotisation salariale", "Cotisation patronale", "AT"],
      ...data.lignes.map((e: any) => [e.numeroCnss, e.cin, e.matricule, e.nomComplet, e.mois1, e.mois2, e.mois3, e.total, e.salarie, e.patronal, e.at])];
    if (onglet === "retenues") l = [["Mois", "Salariés", "Brut", "Net imposable", "Impôt", "Contribution nationale", "TFP", "FOPROLOS", "SSC totale"], ...data.map((x: any) => [MOIS[x.mois], x.nb, x.brut, x.imposable, x.irpp, x.css, x.tfp, x.foprolos, x.cnss])];
    if (onglet === "annuel") l = [["Matricule", "Nom", "N° national", "N° SSC", "Situation", "Enfants", "Période", "Brut", "SSC", "Imposable", "Frais pro.", "Déductions", "Net imposable", "Impôt", "Contribution nationale", "Net"],
      ...data.map((e: any) => [e.matricule, e.nomComplet, e.cin, e.numeroCnss, e.situationFamiliale, e.enfantsACharge, `${e.duMois}-${e.auMois}`, e.brut, e.cnss, e.imposable, e.frais, e.deductions, e.netImposable, e.irpp, e.css, e.net])];
    if (onglet === "virements") l = [["Matricule", "Nom", "N° national", "Banque", "RIB", "Montant", "Mode"], ...data.map((e: any) => [e.matricule, e.nomComplet, e.cin, e.banque, e.rib, e.netAPayer, e.modePaiement])];
    } catch { return; }
    telecharger(csv(l), `paie-${onglet}-${annee}.csv`);
  }
  return (
    <>
      <PageHeader titre="États et déclarations de paie">
        <Link className="btn" to="/paie">Paie du mois</Link>
        <button className="btn" onClick={exporter} disabled={!data}>Exporter (CSV)</button>
        <button className="btn" onClick={() => window.print()}>Imprimer</button>
      </PageHeader>
      <div className="onglets">{([["journal", "Livre de paie"], ["cnss", "Déclaration SSC (sécurité sociale)"], ["retenues", "Retenues à la source (mensuel)"], ["annuel", "Récapitulatif annuel / certificats"], ["virements", "Ordre de virement"]] as [string, string][]).map(([k, l]) =>
        <button key={k} className={onglet === k ? "actif" : ""} onClick={() => setOnglet(k)}>{l}</button>)}</div>
      <div className="filtres">
        <input type="number" value={annee} onChange={(e) => setAnnee(Number(e.target.value))} style={{ width: 90 }} />
        {onglet === "journal" && <>du {choixMois(moisDe, setMoisDe)} au {choixMois(moisA, setMoisA)}</>}
        {onglet === "virements" && choixMois(moisDe, setMoisDe)}
        {onglet === "cnss" && <select value={trim} onChange={(e) => setTrim(Number(e.target.value))}>{[1, 2, 3, 4].map((t) => <option key={t} value={t}>{t}{t === 1 ? "er" : "e"} trimestre</option>)}</select>}
      </div>
      <Erreur msg={error} />
      {data?.totaux && onglet === "journal" && <>
        <div className="kpis petit">
          <div className="kpi"><span>Bulletins</span><b>{data.totaux.nb}</b></div><div className="kpi"><span>Brut</span><b>{m3(data.totaux.brut)}</b></div>
          <div className="kpi"><span>Net payé</span><b>{m3(data.totaux.net)}</b></div><div className="kpi"><span>Coût employeur</span><b>{m3(data.totaux.cout)}</b></div>
        </div>
        <div className="grille2">
          <table className="table">
            <thead><tr><th>Rubrique</th><th className="num">Gains</th><th className="num">Retenues</th><th className="num">Patronal</th></tr></thead>
            <tbody>{data.rubriques.map((r: any) => <tr key={r.code + r.type}><td>{r.libelle}</td><td className="num">{r.gain ? m3(r.gain) : ""}</td><td className="num">{r.retenue ? m3(r.retenue) : ""}</td><td className="num">{r.patronal ? m3(r.patronal) : ""}</td></tr>)}</tbody>
          </table>
          <table className="table">
            <thead><tr><th>Employé</th><th className="num">Brut</th><th className="num">Impôt + contrib.</th><th className="num">Net</th></tr></thead>
            <tbody>{data.employes.map((e: any) => <tr key={e.employeId}><td>{e.nomComplet} <span className="aide">{e.matricule}</span></td><td className="num">{m3(e.brut)}</td><td className="num">{m3(e.irpp + e.css)}</td><td className="num">{m3(e.net)}</td></tr>)}</tbody>
          </table>
        </div>
      </>}
      {data?.lignes && !data.totaux && onglet === "cnss" && <>
        <Info>Employeur n° {data.numeroEmployeur || "— (à renseigner dans la fiche employeur)"}{data.codeBureau ? `, bureau ${data.codeBureau}` : ""} — salaires soumis du {trim}{trim === 1 ? "er" : "e"} trimestre {annee}. À reporter sur la déclaration trimestrielle (télédéclaration CNSS) ; vérifiez les numéros d'assuré manquants.</Info>
        <table className="table">
          <thead><tr><th>N° assuré</th><th>N° national</th><th>Nom et prénom</th><th className="num">{MOIS[(trim - 1) * 3 + 1]}</th><th className="num">{MOIS[(trim - 1) * 3 + 2]}</th><th className="num">{MOIS[(trim - 1) * 3 + 3]}</th><th className="num">Total</th><th className="num">Salariale</th><th className="num">Patronale + AT</th></tr></thead>
          <tbody>{data.lignes.map((e: any) => <tr key={e.employeId}><td className={e.numeroCnss ? "" : "rouge"}>{e.numeroCnss || "manquant"}</td><td>{e.cin}</td><td>{e.nomComplet}</td>
            <td className="num">{m3(e.mois1)}</td><td className="num">{m3(e.mois2)}</td><td className="num">{m3(e.mois3)}</td><td className="num"><b>{m3(e.total)}</b></td><td className="num">{m3(e.salarie)}</td><td className="num">{m3(e.patronal + e.at)}</td></tr>)}</tbody>
          <tfoot><tr><td colSpan={6}>Total ({data.lignes.length} salariés)</td><td className="num">{m3(data.total)}</td><td className="num">{m3(data.salarie)}</td><td className="num">{m3(data.patronal + data.at)}</td></tr></tfoot>
        </table>
      </>}
      {Array.isArray(data) && data[0]?.mois != null && onglet === "retenues" && <>
        <Info>Montants à reporter chaque mois sur la déclaration de retenue à la source sur salaires de l'ISTD (impôt et contribution nationale), à verser dans les 30 jours suivant la fin du mois.</Info>
        <table className="table">
          <thead><tr><th>Mois</th><th className="num">Salariés</th><th className="num">Brut</th><th className="num">Net imposable</th><th className="num">Impôt retenu</th><th className="num">Contrib. nat.</th><th className="num">TFP</th><th className="num">FOPROLOS</th><th className="num">CNSS totale</th></tr></thead>
          <tbody>{data.map((x: any) => <tr key={x.mois}><td>{MOIS[x.mois]}</td><td className="num">{x.nb || ""}</td><td className="num">{x.nb ? m3(x.brut) : ""}</td><td className="num">{x.nb ? m3(x.imposable) : ""}</td>
            <td className="num">{x.nb ? m3(x.irpp) : ""}</td><td className="num">{x.nb ? m3(x.css) : ""}</td><td className="num">{x.nb ? m3(x.tfp) : ""}</td><td className="num">{x.nb ? m3(x.foprolos) : ""}</td><td className="num">{x.nb ? m3(x.cnss) : ""}</td></tr>)}</tbody>
        </table>
      </>}
      {Array.isArray(data) && (data.length === 0 || data[0]?.duMois != null) && onglet === "annuel" && <>
        <Info>Base des certificats de retenue d'impôt remis aux salariés et de l'annexe I de la déclaration d'employeur.</Info>
        <table className="table">
          <thead><tr><th>Salarié</th><th>N° national</th><th>Période</th><th className="num">Brut</th><th className="num">SSC</th><th className="num">Net imposable</th><th className="num">Impôt</th><th className="num">Contrib. nat.</th><th className="num">Net</th><th></th></tr></thead>
          <tbody>{data.map((e: any) => <tr key={e.employeId}><td>{e.nomComplet} <span className="aide">{e.matricule}</span></td><td>{e.cin}</td><td>{MOIS[e.duMois]} – {MOIS[e.auMois]}</td>
            <td className="num">{m3(e.brut)}</td><td className="num">{m3(e.cnss)}</td><td className="num">{m3(e.netImposable)}</td><td className="num">{m3(e.irpp)}</td><td className="num">{m3(e.css)}</td><td className="num">{m3(e.net)}</td>
            <td className="actions-ligne"><a href={`/impression/rh/retenue/${e.employeId}?annee=${annee}`} target="_blank" rel="noreferrer">Certificat</a>{" "}
              <DocumentsWord types={["CertificatRetenue"]} chemin={`retenue/${e.employeId}?annee=${annee}`} compact /></td></tr>)}</tbody>
        </table>
      </>}
      {Array.isArray(data) && (data.length === 0 || data[0]?.netAPayer != null) && onglet === "virements" && <>
        <table className="table">
          <thead><tr><th>Salarié</th><th>N° national</th><th>Banque</th><th>RIB</th><th>Mode</th><th className="num">Montant</th><th>Payé</th></tr></thead>
          <tbody>{data.map((e: any) => <tr key={e.id}><td>{e.nomComplet}</td><td>{e.cin}</td><td>{e.banque}</td><td className={e.modePaiement === "Virement" && !e.rib ? "rouge" : ""}>{e.rib || (e.modePaiement === "Virement" ? "RIB manquant" : "")}</td>
            <td>{e.modePaiement}</td><td className="num">{m3(e.netAPayer)}</td><td>{e.paye ? "✓" : ""}</td></tr>)}</tbody>
          <tfoot><tr><td colSpan={5}>Total virements</td><td className="num">{m3(data.filter((e: any) => e.modePaiement === "Virement").reduce((s: number, e: any) => s + e.netAPayer, 0))}</td><td></td></tr></tfoot>
        </table>
      </>}
    </>
  );
}

/** Ordres de paiement des salaires : espèces vers une caisse, virements et chèques vers un compte bancaire. */
function OrdresSalaires({ bulletins, onClose, onOk }: { bulletins: any[]; onClose: () => void; onOk: (r: any) => void }) {
  const especes = bulletins.filter((b) => modeSalaire(b.modePaiement) === "Especes");
  const banque = bulletins.filter((b) => modeSalaire(b.modePaiement) !== "Especes");
  const [cai, setCai] = useState<Destination>({ mode: "Especes", dateSouhaitee: today() });
  const [bq, setBq] = useState<Destination>({ mode: "Virement", dateSouhaitee: today() });
  const [err, setErr] = useState<string | null>(null);
  const total = (l: any[]) => m3(l.reduce((x, b) => x + b.netAPayer, 0));
  return (
    <Modal titre="Transmettre le paiement des salaires" onClose={onClose}>
      {especes.length > 0 && <>
        <h3>{`Espèces : ${especes.length} salarié(s) · ${total(especes)}`}</h3>
        <ChoixDestination v={cai} onChange={(d) => setCai({ ...d, mode: "Especes" })} modes={["Especes"]} />
      </>}
      {banque.length > 0 && <>
        <h3>{`Virement / chèque : ${banque.length} salarié(s) · ${total(banque)}`}</h3>
        <ChoixDestination v={bq} onChange={(d) => setBq({ ...d, mode: d.mode === "Especes" ? "Virement" : d.mode })} modes={["Virement"]} />
        <p className="aide">Le mode de chaque salarié vient de sa fiche (virement, chèque) ; le compte choisi est débité.</p>
      </>}
      <Erreur msg={err} />
      <div className="modal-actions">
        <button className="btn" onClick={onClose}>Annuler</button>
        <button className="btn primaire" onClick={() => action(() => api.post("/tresorerie/ordres-paiement/bulletins", {
          ids: bulletins.map((b) => b.id), caisseId: cai.caisseId, compteBanqueId: bq.compteBanqueId, dateSouhaitee: bq.dateSouhaitee ?? cai.dateSouhaitee,
        }), setErr).then((r) => { if (r) { contexteOrdres(true); onOk(r); } })}>Transmettre</button>
      </div>
    </Modal>
  );
}
