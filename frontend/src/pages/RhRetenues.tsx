import { useState } from "react";
import { Link } from "react-router-dom";
import { api, qs } from "../api";
import { date, money, today } from "../format";
import { Badge, Erreur, Field, Info, Modal, PageHeader, action, bind, useLoad } from "../ui";
import { ChoixEmploye, ChoixMois, telecharger } from "./Rh";
import { DocumentsWord } from "./RhModeles";

const m3 = (v: any) => money(v ?? 0);
const MOIS = ["", "janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre"];
const moisTxt = (c?: number | null) => (c ? `${MOIS[c % 100]} ${Math.floor(c / 100)}` : "");
const versMois = (c?: number | null) => (c ? `${Math.floor(c / 100)}-${String(c % 100).padStart(2, "0")}` : "");
const deMois = (v: string) => (v ? Number(v.replace("-", "")) : null);
const csv = (lignes: any[][]) => "﻿" + lignes.map((l) => l.map((x) => `"${String(x ?? "").replace(/"/g, '""').replace(/^(-?\d+)\.(\d+)$/, "$1,$2")}"`).join(";")).join("\r\n");
const ceMois = () => { const d = new Date(); return d.getFullYear() * 100 + d.getMonth() + 1; };

// ====================================================================== Cessions et saisies sur salaire
export const TYPES_CESSION: Record<string, string> = {
  CessionVolontaire: "Cession sur salaire", SaisieArret: "Saisie-arrêt", PensionAlimentaire: "Pension alimentaire", Opposition: "Opposition",
};
const STATUTS_CESSION: Record<string, [string, string]> = {
  Active: ["Actif", "Active"], Suspendue: ["Suspendu", "Suspendue"], Soldee: ["Paye", "Soldée"], Levee: ["Termine", "Levée"],
};

export function CessionsSalaire({ employeId }: { employeId?: number }) {
  const [onglet, setOnglet] = useState<"liste" | "etat">("liste");
  const [tous, setTous] = useState(false);
  const { data, reload } = useLoad<any[]>(`/rh/paie/cessions${qs({ employeId, tous })}`, [employeId, tous]);
  const [c, setC] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const nouvelle = () => setC({ employeId: employeId ?? null, type: "CessionVolontaire", beneficiaire: "", beneficiaireRib: "", beneficiaireAdresse: "", reference: "", juridiction: "",
    dateActe: today(), montantTotal: null, mensualite: 0, pourcentage: 0, debut: versMois(ceMois()), fin: "", notes: "" });
  const statut = (x: any, s: string) => action(() => api.post(`/rh/paie/cessions/${x.id}/statut`, { statut: s, date: today() }), setErr,
    s === "Levee" ? "Lever cette cession (mainlevée) ? Les retenues s'arrêtent dès le mois en cours." : undefined).then(reload);
  const liste = (
    <>
      <div className="filtres">
        <button className="btn primaire d-creer" onClick={nouvelle}>+ Cession / saisie</button>
        <label><input type="checkbox" checked={tous} onChange={(e) => setTous(e.target.checked)} /> afficher les soldées et levées</label>
      </div>
      <Erreur msg={err} />
      <table className="table">
        <thead><tr>{!employeId && <th>Employé</th>}<th>Type</th><th>Bénéficiaire</th><th>Référence</th><th className="num">Retenue / mois</th><th className="num">Total</th>
          <th className="num">Retenu</th><th className="num">Reste</th><th>Période</th><th>Statut</th><th></th></tr></thead>
        <tbody>
          {data?.map((x) => (
            <tr key={x.id} className="clic" onClick={() => setC({ ...x, debut: versMois(x.debutRetenue), fin: versMois(x.finRetenue) })}>
              {!employeId && <td><Link to={`/rh/employes/${x.employeId}`} onClick={(e) => e.stopPropagation()}>{x.employe}</Link></td>}
              <td>{TYPES_CESSION[x.type]}</td><td>{x.beneficiaire}</td><td>{x.reference}</td>
              <td className="num">{x.pourcentage > 0 ? `${x.pourcentage} % du net` : m3(x.mensualite)}</td>
              <td className="num">{x.montantTotal != null ? m3(x.montantTotal) : "—"}</td><td className="num">{m3(x.retenu)}</td>
              <td className="num"><b>{x.reste != null ? m3(x.reste) : "—"}</b></td>
              <td>{moisTxt(x.debutRetenue)}{x.finRetenue ? ` → ${moisTxt(x.finRetenue)}` : ""}</td>
              <td><Badge statut={STATUTS_CESSION[x.statut]?.[0] ?? x.statut} libelle={STATUTS_CESSION[x.statut]?.[1]} /></td>
              <td className="nowrap" onClick={(e) => e.stopPropagation()}>
                {x.statut === "Active" && <button className="btn petit lien d-modifier" onClick={() => statut(x, "Suspendue")}>Suspendre</button>}
                {x.statut === "Suspendue" && <button className="btn petit lien d-modifier" onClick={() => statut(x, "Active")}>Reprendre</button>}
                {(x.statut === "Active" || x.statut === "Suspendue") && <button className="btn petit lien d-modifier" onClick={() => statut(x, "Levee")}>Mainlevée</button>}
                {x.retenu === 0 && <button className="btn petit lien d-supprimer" onClick={() => action(() => api.del(`/rh/paie/cessions/${x.id}`), setErr, "Supprimer ?").then(reload)}>✕</button>}
              </td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={11} className="vide">Aucune cession ni saisie en cours.</td></tr>}
        </tbody>
      </table>
      {c && (
        <Modal titre={c.id ? `${TYPES_CESSION[c.type]} — ${c.beneficiaire}` : "Nouvelle cession, saisie ou pension"} onClose={() => setC(null)} large>
          <Erreur msg={err} />
          <div className="form-grille">
            {!c.id && !employeId && <Field label="Employé" large><ChoixEmploye value={c.employeId} onChange={(x) => setC({ ...c, employeId: x })} /></Field>}
            <Field label="Type"><select {...bind(c, setC).text("type")} disabled={c.id && c.retenu > 0}>
              {Object.entries(TYPES_CESSION).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></Field>
            <Field label="Date de l'acte / du jugement"><input {...bind(c, setC).date("dateActe")} /></Field>
            <Field label="Référence (n° d'acte, de jugement, de dossier)"><input {...bind(c, setC).text("reference")} /></Field>
            {c.type !== "CessionVolontaire" && <Field label="Juridiction / huissier"><input {...bind(c, setC).text("juridiction")} /></Field>}
            <Field label="Bénéficiaire" aide="Banque, créancier, ayant droit de la pension"><input {...bind(c, setC).text("beneficiaire")} /></Field>
            <Field label="RIB du bénéficiaire" aide="Pour le reversement par virement"><input {...bind(c, setC).text("beneficiaireRib")} /></Field>
            <Field label="Adresse du bénéficiaire" large><input {...bind(c, setC).text("beneficiaireAdresse")} /></Field>
            <Field label="Retenue mensuelle"><input {...bind(c, setC).num("mensualite")} disabled={c.pourcentage > 0} /></Field>
            <Field label="ou % du net" aide="Remplace la retenue fixe"><input {...bind(c, setC).num("pourcentage")} /></Field>
            <Field label="Montant total à retenir" aide={c.type === "PensionAlimentaire" ? "Vide : sans limite (pension)" : "Vide : jusqu'au dernier mois"}>
              <input type="number" value={c.montantTotal ?? ""} onChange={(e) => setC({ ...c, montantTotal: e.target.value === "" ? null : Number(e.target.value) })} /></Field>
            <Field label="Première retenue"><input type="month" value={c.debut} onChange={(e) => setC({ ...c, debut: e.target.value })} /></Field>
            <Field label="Dernière retenue (facultatif)"><input type="month" value={c.fin} onChange={(e) => setC({ ...c, fin: e.target.value })} /></Field>
            <Field label="Notes" large><textarea rows={2} value={c.notes ?? ""} onChange={(e) => setC({ ...c, notes: e.target.value })} /></Field>
          </div>
          {c.id && <p className="aide">Déjà retenu sur les bulletins validés : <b>{m3(c.retenu)}</b>{c.reste != null && <> · reste <b>{m3(c.reste)}</b></>}</p>}
          <div className="modal-actions"><button className="btn primaire" onClick={() => {
            const corps = { ...c, debutRetenue: deMois(c.debut), finRetenue: deMois(c.fin) };
            action(() => (c.id ? api.put(`/rh/paie/cessions/${c.id}`, corps) : api.post("/rh/paie/cessions", corps)), setErr).then((r) => { if (r) { setC(null); reload(); } });
          }}>Enregistrer</button></div>
        </Modal>
      )}
    </>
  );
  if (employeId) return liste;
  return (
    <>
      <PageHeader titre="Cessions et saisies sur salaire" />
      <Info>Les retenues passent automatiquement sur les bulletins : pensions alimentaires d'abord (hors plafond), puis saisies-arrêts et oppositions,
        puis cessions volontaires, dans la limite de la quotité cessible du net (réglable dans Paie › Taux, barème et rubriques). La part non retenue est signalée sur le bulletin.</Info>
      <div className="onglets">
        <button className={onglet === "liste" ? "actif" : ""} onClick={() => setOnglet("liste")}>Cessions et saisies</button>
        <button className={onglet === "etat" ? "actif" : ""} onClick={() => setOnglet("etat")}>Reversements du mois</button>
      </div>
      {onglet === "liste" ? liste : <EtatCessions />}
    </>
  );
}

function EtatCessions() {
  const d = new Date();
  const [m, setM] = useState({ annee: d.getFullYear(), mois: d.getMonth() + 1 });
  const { data } = useLoad<any>(`/rh/paie/cessions/etat${qs(m)}`, [m.annee, m.mois]);
  const exporter = () => telecharger(csv([["Bénéficiaire", "RIB", "Matricule", "Employé", "CIN", "Type", "Référence", "Montant", "Bulletin"],
    ...(data?.lignes ?? []).map((x: any) => [x.beneficiaire, x.beneficiaireRib, x.matricule, x.nomComplet, x.cin, TYPES_CESSION[x.type], x.reference, x.montant, x.bulletinValide ? "Validé" : "Brouillon"])]),
    `cessions-${m.annee}-${String(m.mois).padStart(2, "0")}.csv`);
  return (
    <>
      <div className="filtres"><ChoixMois valeur={m} onChange={setM} /><span style={{ flex: 1 }} /><button className="btn" disabled={!data?.lignes?.length} onClick={exporter}>Exporter (CSV)</button></div>
      <h3>À reverser par bénéficiaire</h3>
      <table className="table">
        <thead><tr><th>Bénéficiaire</th><th>RIB</th><th className="num">Salariés</th><th className="num">Montant</th></tr></thead>
        <tbody>
          {data?.parBeneficiaire?.map((x: any) => <tr key={`${x.beneficiaire}${x.beneficiaireRib}`}><td>{x.beneficiaire}</td><td data-no-i18n>{x.beneficiaireRib}</td><td className="num">{x.nb}</td><td className="num"><b>{m3(x.montant)}</b></td></tr>)}
          {data?.parBeneficiaire?.length === 0 && <tr><td colSpan={4} className="vide">Aucune retenue ce mois-ci (bulletins non calculés ?).</td></tr>}
        </tbody>
        {data?.total > 0 && <tfoot><tr><th colSpan={3}>Total</th><th className="num">{m3(data.total)}</th></tr></tfoot>}
      </table>
      <h3>Détail</h3>
      <table className="table">
        <thead><tr><th>Employé</th><th>Type</th><th>Bénéficiaire</th><th>Référence</th><th className="num">Retenu</th><th>Bulletin</th></tr></thead>
        <tbody>{data?.lignes?.map((x: any, i: number) => <tr key={i}><td>{x.nomComplet} <small className="aide">{x.matricule}</small></td><td>{TYPES_CESSION[x.type]}</td><td>{x.beneficiaire}</td>
          <td>{x.reference}</td><td className="num">{m3(x.montant)}</td><td>{x.bulletinValide ? <Badge statut="Valide" libelle="Validé" /> : <Badge statut="Brouillon" />}</td></tr>)}</tbody>
      </table>
    </>
  );
}

// ====================================================================== Échéancier d'un prêt / d'une avance
export function EcheancierPret({ id, onClose, onChange }: { id: number; onClose: () => void; onChange: () => void }) {
  const { data, reload } = useLoad<any>(`/rh/paie/prets/${id}/echeancier`, [id]);
  const [r, setR] = useState<any>(null);
  const [reportes, setReportes] = useState<string | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const maj = () => { reload(); onChange(); };
  if (!data) return null;
  const p = data.pret;
  const listeReportes: number[] = (reportes ?? p.moisReportes ?? "").split(",").map((x: string) => Number(x)).filter((x: number) => x > 0);
  const basculerReport = (mois: number) => {
    const l = listeReportes.includes(mois) ? listeReportes.filter((x) => x !== mois) : [...listeReportes, mois].sort();
    const val = l.join(",");
    setReportes(val);
    action(() => api.put(`/rh/paie/prets/${id}`, { ...p, moisReportes: val }), setErr).then(maj);
  };
  return (
    <Modal titre={`${p.type === "Avance" ? "Avance" : "Prêt"} du ${date(p.date)} — ${p.employe}`} onClose={onClose} large>
      <Erreur msg={err} />
      <div className="cartes-kpi" style={{ display: "flex", gap: 24, marginBottom: 12 }}>
        <div>Montant<br /><b>{m3(p.montant)}</b></div><div>Remboursé<br /><b>{m3(data.rembourse)}</b></div><div>Reste<br /><b>{m3(data.reste)}</b></div>
        <div>Mensualité<br /><b>{m3(p.mensualite)}</b></div><div>Fin prévue<br /><b>{moisTxt(data.finPrevue) || "—"}</b></div>
      </div>
      <h3>Échéances à venir</h3>
      <table className="table compact">
        <thead><tr><th>Mois</th><th className="num">Retenue prévue</th><th></th></tr></thead>
        <tbody>
          {data.prevues.map((x: any) => <tr key={x.mois}><td>{moisTxt(x.mois)}</td><td className="num">{m3(x.montant)}</td>
            <td><button className="btn petit lien d-modifier" onClick={() => basculerReport(x.mois)}>Reporter ce mois</button></td></tr>)}
          {listeReportes.map((x) => <tr key={`r${x}`} className="aide"><td>{moisTxt(x)}</td><td className="num">reporté — pas de retenue</td>
            <td><button className="btn petit lien d-modifier" onClick={() => basculerReport(x)}>Annuler le report</button></td></tr>)}
          {data.prevues.length === 0 && <tr><td colSpan={3} className="vide">Plus rien à retenir.</td></tr>}
        </tbody>
      </table>
      <h3>Retenues sur bulletins</h3>
      <table className="table compact">
        <thead><tr><th>Mois</th><th className="num">Retenue</th><th>Bulletin</th></tr></thead>
        <tbody>{data.retenues.map((x: any) => <tr key={x.bulletinId}><td>{MOIS[x.mois]} {x.annee}</td><td className="num">{m3(x.retenue)}</td>
          <td>{x.valide ? <Badge statut="Valide" libelle="Validé" /> : <Badge statut="Brouillon" />}</td></tr>)}
          {data.retenues.length === 0 && <tr><td colSpan={3} className="vide">Aucune retenue encore.</td></tr>}</tbody>
      </table>
      <h3>Remboursements hors paie</h3>
      <div className="filtres">{!p.solde && data.reste > 0 && <button className="btn petit d-modifier" onClick={() => setR({ date: today(), montant: data.reste, mode: "Espèces", note: "" })}>+ Remboursement anticipé</button>}</div>
      <table className="table compact">
        <thead><tr><th>Date</th><th className="num">Montant</th><th>Mode</th><th>Note</th><th></th></tr></thead>
        <tbody>{data.remboursements.map((x: any) => <tr key={x.id}><td>{date(x.date)}</td><td className="num">{m3(x.montant)}</td><td>{x.mode}</td><td>{x.note}</td>
          <td><button className="btn petit lien d-modifier" onClick={() => action(() => api.del(`/rh/paie/prets/remboursements/${x.id}`), setErr, "Supprimer ce remboursement ?").then(maj)}>✕</button></td></tr>)}
          {data.remboursements.length === 0 && <tr><td colSpan={5} className="vide">Aucun.</td></tr>}</tbody>
      </table>
      {r && (
        <div className="form-grille" style={{ marginTop: 8 }}>
          <Field label="Date"><input {...bind(r, setR).date("date")} /></Field>
          <Field label="Montant"><input {...bind(r, setR).num("montant")} /></Field>
          <Field label="Mode"><select {...bind(r, setR).text("mode")}>{["Espèces", "Chèque", "Virement", "Solde de tout compte"].map((x) => <option key={x}>{x}</option>)}</select></Field>
          <Field label="Note"><input {...bind(r, setR).text("note")} /></Field>
          <div className="actions"><button className="btn" onClick={() => setR(null)}>Annuler</button>
            <button className="btn primaire" onClick={() => action(() => api.post(`/rh/paie/prets/${id}/remboursements`, r), setErr).then((x) => { if (x) { setR(null); maj(); } })}>Enregistrer</button></div>
        </div>
      )}
    </Modal>
  );
}

// ====================================================================== Heures supplémentaires
export const CATEGORIES_HS: Record<string, string> = {
  Supplementaires: "Heures supplémentaires", Complementaires: "Heures complémentaires (régime < 48 h)", ReposHebdomadaire: "Jour de repos hebdomadaire",
  Ferie: "Jour férié", Nuit: "Heures sup. de nuit",
};
const STATUTS_HS: Record<string, string> = { Demandee: "À approuver", Approuvee: "Approuvée", Refusee: "Refusée" };

export function HeuresSup() {
  const d = new Date();
  const [m, setM] = useState({ annee: d.getFullYear(), mois: d.getMonth() + 1 });
  const [statut, setStatut] = useState<string>("");
  const [employeId, setEmployeId] = useState<number | null>(null);
  const { data, reload } = useLoad<any>(`/rh/heures-sup${qs({ ...m, statut: statut || null, employeId })}`, [m.annee, m.mois, statut, employeId]);
  const [h, setH] = useState<any>(null);
  const [choix, setChoix] = useState<Set<number>>(new Set());
  const [err, setErr] = useState<string | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const lignes: any[] = data?.lignes ?? [];
  const decider = (approuver: boolean) => action(() => api.post("/rh/heures-sup/decider", { ids: [...choix], approuver, commentaire: null }), setErr)
    .then((r) => { if (r) { setChoix(new Set()); reload(); } });
  const reprendre = () => action(() => api.post("/rh/heures-sup/reprendre-presence", m), setErr).then((r: any) => {
    if (r) { setMsg(`${r.crees} journée(s) reprise(s) de la présence${r.figes ? `, ${r.figes} ignorée(s) (paie validée)` : ""}.`); reload(); }
  });
  const total = (s: string) => (data?.totaux ?? []).find((x: any) => x.statut === s)?.heures ?? 0;
  return (
    <>
      <PageHeader titre="Heures supplémentaires">
        <button className="btn d-creer" onClick={reprendre}>Reprendre la présence du mois</button>
        <button className="btn primaire d-creer" onClick={() => setH({ employeId, date: today(), heures: 1, categorie: "Supplementaires", majoration: null, motif: "" })}>+ Saisir des heures</button>
      </PageHeader>
      <Info>{data?.valider
        ? "Validation activée : les heures sup. de la présence ne sont payées qu'une fois reprises ici et approuvées."
        : "Les heures sup. calculées par la présence sont payées automatiquement ; saisissez ici les heures des salariés sans pointage ou hors planning. Seules les heures approuvées vont en paie."}</Info>
      <Erreur msg={err} />
      {msg && <div className="alerte succes">{msg}</div>}
      <div className="filtres">
        <ChoixMois valeur={m} onChange={(x) => { setM(x); setChoix(new Set()); }} />
        <ChoixEmploye value={employeId} onChange={setEmployeId} vide="Tous les employés" />
        <select value={statut} onChange={(e) => setStatut(e.target.value)}><option value="">Tous les statuts</option>{Object.entries(STATUTS_HS).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select>
        <span className="aide">À approuver : <b>{total("Demandee")} h</b> · approuvées : <b>{total("Approuvee")} h</b> · refusées : {total("Refusee")} h</span>
        <span style={{ flex: 1 }} />
        {choix.size > 0 && <>
          <button className="btn d-modifier" onClick={() => decider(false)}>Refuser ({choix.size})</button>
          <button className="btn primaire d-modifier" onClick={() => decider(true)}>Approuver ({choix.size})</button>
        </>}
      </div>
      <table className="table">
        <thead><tr>
          <th style={{ width: 30 }}><input type="checkbox" checked={lignes.length > 0 && lignes.filter((x) => !x.fige).every((x) => choix.has(x.id))}
            onChange={(e) => setChoix(e.target.checked ? new Set(lignes.filter((x) => !x.fige).map((x) => x.id)) : new Set())} /></th>
          <th>Date</th><th>Employé</th><th className="num">Heures</th><th>Catégorie</th><th className="num">Majoration</th><th>Motif</th><th>Source</th><th>Statut</th><th></th></tr></thead>
        <tbody>
          {lignes.map((x) => (
            <tr key={x.id} className={x.fige ? "" : "clic"} onClick={() => !x.fige && setH(x)}>
              <td onClick={(e) => e.stopPropagation()}><input type="checkbox" disabled={x.fige} checked={choix.has(x.id)}
                onChange={(e) => { const s = new Set(choix); if (e.target.checked) s.add(x.id); else s.delete(x.id); setChoix(s); }} /></td>
              <td>{date(x.date)}</td><td>{x.employe} <small className="aide">{x.matricule}</small></td><td className="num">{x.heures}</td>
              <td>{CATEGORIES_HS[x.categorie]}</td><td className="num">+{x.majoration} %</td><td>{x.motif}</td>
              <td>{x.source === "Presence" ? "Présence" : "Saisie"}</td>
              <td><Badge statut={x.statut} libelle={STATUTS_HS[x.statut]} />{x.decidePar && <small className="aide" style={{ display: "block" }}>{x.decidePar}</small>}</td>
              <td onClick={(e) => e.stopPropagation()}>{x.fige ? <small className="aide">paie validée</small>
                : <button className="btn petit lien d-supprimer" onClick={() => action(() => api.del(`/rh/heures-sup/${x.id}`), setErr, "Supprimer ?").then(reload)}>✕</button>}</td>
            </tr>
          ))}
          {data && lignes.length === 0 && <tr><td colSpan={10} className="vide">Aucune heure supplémentaire ce mois-ci.</td></tr>}
        </tbody>
      </table>
      {h && (
        <Modal titre={h.id ? "Heures supplémentaires" : "Saisir des heures supplémentaires"} onClose={() => setH(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            {!h.id && <Field label="Employé" large><ChoixEmploye value={h.employeId} onChange={(x) => setH({ ...h, employeId: x })} /></Field>}
            <Field label="Date"><input {...bind(h, setH).date("date")} /></Field>
            <Field label="Heures"><input {...bind(h, setH).num("heures")} step="0.25" /></Field>
            <Field label="Catégorie"><select {...bind(h, setH).text("categorie")}>{Object.entries(CATEGORIES_HS).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></Field>
            <Field label="Majoration propre (%)" aide="Vide : celle des paramètres de paie"><input type="number" value={h.majorationPropre ?? h.majoration ?? ""}
              onChange={(e) => setH({ ...h, majoration: e.target.value === "" ? null : Number(e.target.value), majorationPropre: e.target.value === "" ? null : Number(e.target.value) })} /></Field>
            <Field label="Motif / travaux" large><input {...bind(h, setH).text("motif")} /></Field>
          </div>
          {h.statut === "Approuvee" && <p className="aide">Modifiée, la saisie repasse « à approuver ».</p>}
          <div className="modal-actions"><button className="btn primaire" onClick={() => {
            const corps = { ...h, majoration: h.majorationPropre ?? (h.id ? null : h.majoration) };
            action(() => (h.id ? api.put(`/rh/heures-sup/${h.id}`, corps) : api.post("/rh/heures-sup", corps)), setErr).then((r) => { if (r) { setH(null); reload(); } });
          }}>Enregistrer</button></div>
        </Modal>
      )}
    </>
  );
}

// ====================================================================== Sanctions disciplinaires et mises à pied
export const TYPES_SANCTION: Record<string, string> = {
  Avertissement: "Avertissement", Blame: "Blâme", MiseAPiedConservatoire: "Mise à pied conservatoire", MiseAPiedDisciplinaire: "Mise à pied disciplinaire",
  Mutation: "Mutation disciplinaire", Retrogradation: "Rétrogradation", Licenciement: "Licenciement",
};
const STATUTS_SANCTION: Record<string, [string, string]> = { Brouillon: ["Brouillon", "Brouillon"], Notifiee: ["Envoyee", "Notifiée"], Annulee: ["Annulee", "Annulée"] };
const estMap = (t: string) => t === "MiseAPiedConservatoire" || t === "MiseAPiedDisciplinaire";

export function Sanctions({ employeId }: { employeId?: number }) {
  const [annulees, setAnnulees] = useState(false);
  const [type, setType] = useState("");
  const { data, reload } = useLoad<any[]>(`/rh/sanctions${qs({ employeId, annulees, type: type || null })}`, [employeId, annulees, type]);
  const [s, setS] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const ouvrir = (id: number) => api.get(`/rh/sanctions/${id}`).then((x: any) => setS({ ...x.sanction, retenues: x.retenues, joursOuvrables: x.joursOuvrables, anterieures: x.anterieures }));
  const enregistrer = () => action(() => (s.id ? api.put(`/rh/sanctions/${s.id}`, s) : api.post("/rh/sanctions", s)), setErr).then((r: any) => { if (r) { reload(); ouvrir(r.id); } });
  const notifier = () => action(() => api.post(`/rh/sanctions/${s.id}/notifier`, { date: s.dateNotification || today() }), setErr,
    estMap(s.type) && s.sansSalaire ? "Notifier la sanction ? La mise à pied sera retenue sur la paie." : "Notifier la sanction au salarié ?").then((r) => { if (r) { reload(); ouvrir(s.id); } });
  const annuler = () => {
    const motif = window.prompt("Motif de l'annulation (retrait, décision de justice, conservatoire sans suite…) :");
    if (!motif) return;
    action(() => api.post(`/rh/sanctions/${s.id}/annuler`, { motif }), setErr).then((r: any) => { if (r) { setMsg(r.message); reload(); setS(null); } });
  };
  const contenu = (
    <>
      <div className="filtres">
        <button className="btn primaire d-creer" onClick={() => setS({ employeId: employeId ?? null, type: "Avertissement", dateFaits: today(), faits: "", dateDecision: today(), sansSalaire: true, du: null, au: null, decision: "" })}>+ Sanction</button>
        <select value={type} onChange={(e) => setType(e.target.value)}><option value="">Tous les types</option>{Object.entries(TYPES_SANCTION).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select>
        <label><input type="checkbox" checked={annulees} onChange={(e) => setAnnulees(e.target.checked)} /> afficher les annulées</label>
      </div>
      <Erreur msg={err} />
      {msg && <div className="alerte succes">{msg}</div>}
      <table className="table">
        <thead><tr><th>N°</th>{!employeId && <th>Employé</th>}<th>Type</th><th>Décision</th><th>Faits</th><th>Mise à pied</th><th>Statut</th><th></th></tr></thead>
        <tbody>
          {data?.map((x) => (
            <tr key={x.id} className="clic" onClick={() => ouvrir(x.id)}>
              <td>{x.numero}</td>
              {!employeId && <td><Link to={`/rh/employes/${x.employeId}`} onClick={(e) => e.stopPropagation()}>{x.employe}</Link></td>}
              <td>{TYPES_SANCTION[x.type]}</td><td>{date(x.dateDecision)}</td><td className="tronque" style={{ maxWidth: 320 }}>{x.faits}</td>
              <td>{x.du ? <>{date(x.du)} → {date(x.au)}{x.sansSalaire ? <small className="aide"> sans salaire</small> : ""}</> : ""}</td>
              <td><Badge statut={STATUTS_SANCTION[x.statut][0]} libelle={STATUTS_SANCTION[x.statut][1]} /></td>
              <td onClick={(e) => e.stopPropagation()}><a href={`/impression/rh/sanction/${x.id}`} target="_blank" rel="noreferrer">Lettre</a></td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={8} className="vide">Aucune sanction.</td></tr>}
        </tbody>
      </table>
      {s && (
        <Modal titre={s.id ? `${TYPES_SANCTION[s.type]} ${s.numero}` : "Nouvelle sanction"} onClose={() => setS(null)} large>
          <Erreur msg={err} />
          {s.statut === "Annulee" && <Info>Annulée : {s.motifAnnulation}</Info>}
          <div className="form-grille">
            {!s.id && !employeId && <Field label="Employé" large><ChoixEmploye value={s.employeId} onChange={(x) => setS({ ...s, employeId: x })} /></Field>}
            <Field label="Type de sanction"><select {...bind(s, setS).text("type")}>{Object.entries(TYPES_SANCTION).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></Field>
            <Field label="Date des faits"><input {...bind(s, setS).date("dateFaits")} /></Field>
            <Field label="Faits reprochés" large><textarea rows={3} value={s.faits ?? ""} onChange={(e) => setS({ ...s, faits: e.target.value })} /></Field>
            <Field label="Convocation à l'entretien"><input {...bind(s, setS).date("dateConvocation")} /></Field>
            <Field label="Date de l'entretien"><input {...bind(s, setS).date("dateEntretien")} /></Field>
            <Field label="Compte rendu de l'entretien / explications du salarié" large><textarea rows={2} value={s.compteRenduEntretien ?? ""} onChange={(e) => setS({ ...s, compteRenduEntretien: e.target.value })} /></Field>
            <Field label="Date de la décision"><input {...bind(s, setS).date("dateDecision")} /></Field>
            {estMap(s.type) && <>
              <Field label="Mise à pied du"><input {...bind(s, setS).date("du")} /></Field>
              <Field label="au (inclus)"><input {...bind(s, setS).date("au")} /></Field>
              <Field label="Sans salaire" aide="Retenue sur la paie des jours ouvrables"><input {...bind(s, setS).check("sansSalaire")} /></Field>
            </>}
            <Field label="Décision (texte de la lettre)" large><textarea rows={3} value={s.decision ?? ""} onChange={(e) => setS({ ...s, decision: e.target.value })} /></Field>
            {s.id && s.statut !== "Annulee" && <Field label="Notifiée le"><input {...bind(s, setS).date("dateNotification")} /></Field>}
          </div>
          {s.id && estMap(s.type) && <p className="aide">{s.joursOuvrables} jour(s) ouvrable(s).{s.retenues?.length > 0 && <> Retenu en paie : {s.retenues.map((r: any) => `${MOIS[r.mois]} ${r.annee} ${m3(r.retenue)}${r.valide ? "" : " (brouillon)"}`).join(", ")}.</>}</p>}
          {s.anterieures?.length > 0 && <p className="aide">Sanctions antérieures : {s.anterieures.map((a: any) => `${TYPES_SANCTION[a.type]} ${a.numero} du ${date(a.dateDecision)}`).join(" · ")}</p>}
          {s.type === "Licenciement" && <Info>Après notification, enregistrez la sortie du salarié depuis sa fiche (Sortie) pour arrêter la paie et préparer le solde de tout compte.</Info>}
          <div className="modal-actions">
            {s.id && s.dateConvocation && <a className="btn" href={`/impression/rh/sanction/${s.id}?doc=convocation`} target="_blank" rel="noreferrer">Convocation</a>}
            {s.id && <a className="btn" href={`/impression/rh/sanction/${s.id}`} target="_blank" rel="noreferrer">Lettre de notification</a>}
            {s.id && <DocumentsWord types={["Sanction"]} chemin={`sanction/${s.id}`} />}
            {s.id && s.statut === "Brouillon" && <button className="btn d-supprimer" onClick={() => action(() => api.del(`/rh/sanctions/${s.id}`), setErr, "Supprimer ce brouillon ?").then(() => { setS(null); reload(); })}>Supprimer</button>}
            {s.id && s.statut !== "Annulee" && <button className="btn d-modifier" onClick={annuler}>Annuler la sanction</button>}
            <span style={{ flex: 1 }} />
            {s.statut !== "Annulee" && <button className="btn" onClick={enregistrer}>Enregistrer</button>}
            {s.id && s.statut === "Brouillon" && <button className="btn primaire d-modifier" onClick={notifier}>Notifier</button>}
          </div>
        </Modal>
      )}
    </>
  );
  if (employeId) return contenu;
  return <><PageHeader titre="Sanctions et mises à pied" />
    <Info>Une mise à pied notifiée « sans salaire » est retenue automatiquement sur la paie pour ses jours ouvrables (sans compter ces jours en absence). Annulée après la paie, elle est remboursée en rappel sur le mois ouvert suivant.</Info>
    {contenu}</>;
}
