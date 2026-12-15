import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api, qs } from "../api";
import PiecesJointes from "../components/PiecesJointes";
import { date, today } from "../format";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, action, bind, useLigneCiblee, useLoad } from "../ui";
import { ChoixEmploye, ChoixService, STATUTS_DEMANDE, telecharger } from "./Rh";
import { locale } from "../i18n";

// ====================================================================== Demandes de congé et d'absence
export function Conges() {
  const sp = new URLSearchParams(window.location.search);
  const [f, setF] = useState<any>({ statut: sp.get("statut") ?? "", serviceId: null, employeId: null, typeId: null, du: "", au: "" });
  const { data, error, reload } = useLoad<any[]>(`/rh/absences${qs(f)}`, [f]);
  const types = useLoad<any[]>("/rh/types-absence").data ?? [];
  const [d, setD] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [vue, setVue] = useState<"liste" | "calendrier">("liste");
  const classe = useLigneCiblee();
  const b = bind(f, setF);
  useEffect(() => {
    const n = sp.get("nouveau");
    if (n) setD({ employeId: Number(n), typeAbsenceId: null, du: today(), au: today(), debutApresMidi: false, finMatin: false, motif: "" });
    const id = Number(sp.get("id"));
    if (id && data) { const x = data.find((y) => y.id === id); if (x) setD(x); }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [data == null]);
  return (
    <>
      <PageHeader titre="Congés et absences">
        <Link className="btn" to="/rh/conges/soldes">Soldes de congés</Link>
        <button className="btn" onClick={() => setVue(vue === "liste" ? "calendrier" : "liste")}>{vue === "liste" ? "Calendrier" : "Liste"}</button>
        <button className="btn primaire d-creer" onClick={() => setD({ employeId: null, typeAbsenceId: types.find((t) => t.code === "CP")?.id ?? null, du: today(), au: today(), debutApresMidi: false, finMatin: false, motif: "" })}>+ Demande</button>
      </PageHeader>
      <div className="kpis petit">
        {Object.entries(STATUTS_DEMANDE).map(([k, v]) => (
          <div key={k} className={`kpi clic${f.statut === k ? " choisi" : ""}`} onClick={() => setF({ ...f, statut: f.statut === k ? "" : k })}><span>{v}</span><b>{data?.filter((x) => x.statut === k).length ?? 0}</b></div>
        ))}
      </div>
      <div className="filtres">
        <ChoixService value={f.serviceId} onChange={(v) => setF({ ...f, serviceId: v })} />
        <ChoixEmploye value={f.employeId} vide="Tous les employés" serviceId={f.serviceId} onChange={(v) => setF({ ...f, employeId: v })} />
        <select {...b.select("typeId")}><Options items={types} vide="Tous types" /></select>
        <label>du <input {...b.date("du")} /></label><label>au <input {...b.date("au")} /></label>
      </div>
      <Erreur msg={err ?? error} />
      {vue === "calendrier" ? <CalendrierConges demandes={data ?? []} onClic={setD} /> : (
        <table className="table">
          <thead><tr><th>N°</th><th>Employé</th><th>Type</th><th>Du</th><th>Au</th><th className="num">Jours</th><th>Motif</th><th>Statut</th><th>Traitée par</th></tr></thead>
          <tbody>
            {data?.map((x) => (
              <tr key={x.id} className={`clic ${classe(x.id)}`} onClick={() => setD(x)}>
                <td>{x.numero}</td><td><Link to={`/rh/employes/${x.employeId}`} onClick={(e) => e.stopPropagation()}>{x.employe}</Link> <span className="aide">{x.matricule}</span></td>
                <td><span className="pastille" style={{ background: x.couleur }}>{x.typeCode}</span> {x.type}</td>
                <td>{date(x.du)}{x.debutApresMidi ? " ½" : ""}</td><td>{date(x.au)}{x.finMatin ? " ½" : ""}</td><td className="num">{x.nbJours}{x.heures ? ` (${x.heures} h)` : ""}</td>
                <td>{x.motif}</td><td><Badge statut={x.statut} libelle={STATUTS_DEMANDE[x.statut]} /></td><td className="aide">{x.traitePar}{x.traiteLe ? ` · ${new Date(x.traiteLe).toLocaleDateString(locale)}` : ""}</td>
              </tr>
            ))}
            {data?.length === 0 && <tr><td colSpan={9} className="vide">Aucune demande.</td></tr>}
          </tbody>
        </table>
      )}
      {d && <DemandeModal d={d} types={types} onClose={() => setD(null)} onOk={() => { setD(null); reload(); }} setErrListe={setErr} />}
    </>
  );
}

function CalendrierConges({ demandes, onClic }: { demandes: any[]; onClic: (d: any) => void }) {
  const [mois, setMois] = useState(() => { const n = new Date(); return new Date(n.getFullYear(), n.getMonth(), 1); });
  const nb = new Date(mois.getFullYear(), mois.getMonth() + 1, 0).getDate();
  const jours = Array.from({ length: nb }, (_, i) => new Date(mois.getFullYear(), mois.getMonth(), i + 1));
  const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
  const visibles = demandes.filter((d) => d.statut !== "Refusee" && d.statut !== "Annulee" && d.au >= iso(jours[0]) && d.du <= iso(jours[nb - 1]));
  const employes = [...new Map(visibles.map((d) => [d.employeId, d.employe])).entries()].sort((a, b) => a[1].localeCompare(b[1]));
  return (
    <>
      <div className="filtres">
        <button className="btn petit" onClick={() => setMois(new Date(mois.getFullYear(), mois.getMonth() - 1, 1))}>‹</button>
        <b>{mois.toLocaleDateString(locale, { month: "long", year: "numeric" })}</b>
        <button className="btn petit" onClick={() => setMois(new Date(mois.getFullYear(), mois.getMonth() + 1, 1))}>›</button>
      </div>
      <div className="planning-defile">
        <table className="planning">
          <thead><tr><th className="p-nom">Employé</th>{jours.map((j) => <th key={j.getDate()} className={j.getDay() === 0 ? "p-dim" : ""}>{j.toLocaleDateString(locale, { weekday: "narrow" })}<br />{j.getDate()}</th>)}</tr></thead>
          <tbody>
            {employes.map(([id, nom]) => (
              <tr key={id}><td className="p-nom">{nom}</td>
                {jours.map((j) => {
                  const d = visibles.find((x) => x.employeId === id && x.du <= iso(j) && x.au >= iso(j));
                  return <td key={j.getDate()} className="p-case" onClick={() => d && onClic(d)} title={d ? `${d.type} — ${STATUTS_DEMANDE[d.statut]}` : ""}
                    style={d ? { background: d.couleur, opacity: d.statut === "Approuvee" ? 1 : 0.45, color: "#fff" } : undefined}>{d?.typeCode ?? ""}</td>;
                })}
              </tr>
            ))}
            {employes.length === 0 && <tr><td colSpan={nb + 1} className="vide">Aucun congé ce mois-ci.</td></tr>}
          </tbody>
        </table>
      </div>
      <div className="aide">Estompé : demande en attente.</div>
    </>
  );
}

function DemandeModal({ d: init, types, onClose, onOk, setErrListe }: { d: any; types: any[]; onClose: () => void; onOk: () => void; setErrListe: (m: string | null) => void }) {
  const [d, setD] = useState<any>(init);
  const [err, setErr] = useState<string | null>(null);
  const [jours, setJours] = useState<number | null>(null);
  const [solde, setSolde] = useState<any>(null);
  const [reponse, setReponse] = useState("");
  const [forcer, setForcer] = useState(false);
  const modifiable = !d.id || d.statut === "Demandee";
  const type = types.find((t) => t.id === d.typeAbsenceId);
  useEffect(() => {
    if (!d.du || !d.au) return;
    api.get(`/rh/absences/jours${qs({ du: d.du, au: d.au, apresMidi: d.debutApresMidi, finMatin: d.finMatin })}`).then((r) => setJours(r.jours)).catch(() => setJours(null));
  }, [d.du, d.au, d.debutApresMidi, d.finMatin]);
  useEffect(() => {
    if (!d.employeId) { setSolde(null); return; }
    api.get(`/rh/absences/soldes${qs({ au: d.au })}`).then((l: any[]) => setSolde(l.find((x) => x.employeId === d.employeId) ?? null)).catch(() => setSolde(null));
  }, [d.employeId, d.au]);
  const b = bind(d, setD);
  const decider = (quoi: string, confirmation?: string) => action(() => api.post(`/rh/absences/${d.id}/${quoi}`, { reponse, forcer }), setErr, confirmation).then((r) => r && onOk());
  return (
    <Modal titre={d.id ? `Demande ${d.numero} — ${STATUTS_DEMANDE[d.statut]}` : "Nouvelle demande de congé / absence"} onClose={onClose} large>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Employé" large>{d.id ? <Link to={`/rh/employes/${d.employeId}`}>{d.employe}</Link> : <ChoixEmploye value={d.employeId} onChange={(v) => setD({ ...d, employeId: v })} />}</Field>
        <Field label="Type"><select disabled={!modifiable} {...b.select("typeAbsenceId")}><Options items={types.filter((t) => t.actif)} vide="—" /></select></Field>
        <Field label="Du"><input disabled={!modifiable} {...b.date("du")} /></Field>
        <Field label="Au"><input disabled={!modifiable} {...b.date("au")} /></Field>
        <Field label="Commence l'après-midi"><input disabled={!modifiable} {...b.check("debutApresMidi")} /></Field>
        <Field label="Se termine le matin"><input disabled={!modifiable} {...b.check("finMatin")} /></Field>
        <Field label="Heures (autorisation d'absence)" aide="Pour une absence de quelques heures"><input disabled={!modifiable} type="number" step="0.5" value={d.heures ?? ""} onChange={(e) => setD({ ...d, heures: e.target.value === "" ? null : Number(e.target.value) })} /></Field>
        <Field label="Motif" large><textarea disabled={!modifiable} rows={2} {...b.text("motif")} /></Field>
      </div>
      <div className="kpis petit">
        <div className="kpi"><span>Jours décomptés</span><b>{jours ?? d.nbJours ?? "—"}</b></div>
        {solde && <div className="kpi"><span>Solde de congés au {date(d.au)}</span><b>{Number(solde.solde).toFixed(2)} j</b></div>}
        {solde && type?.decompteConges && jours != null && <div className={`kpi${solde.solde - (d.statut === "Approuvee" ? 0 : jours) < 0 ? " alerte-kpi" : ""}`}><span>Solde après la demande</span><b>{(solde.solde - (d.statut === "Approuvee" ? 0 : jours)).toFixed(2)} j</b></div>}
      </div>
      {type?.justificatifRequis && <Info>Justificatif requis (certificat médical, acte…) : joignez-le à la demande.</Info>}
      {d.id && <PiecesJointes entite="DemandeAbsence" id={d.id} />}
      {d.reponse && <Info>Réponse : {d.reponse}</Info>}
      {d.id && d.statut === "Demandee" && <div className="form-grille">
        <Field label="Réponse / commentaire" large><input value={reponse} onChange={(e) => setReponse(e.target.value)} /></Field>
        {type?.decompteConges && <Field label="Approuver même si le solde est insuffisant"><input type="checkbox" checked={forcer} onChange={(e) => setForcer(e.target.checked)} /></Field>}
      </div>}
      <div className="modal-actions">
        {d.id && (d.statut === "Demandee" || d.statut === "Refusee" || d.statut === "Annulee") && <button className="btn d-supprimer" onClick={() => action(() => api.del(`/rh/absences/${d.id}`), setErrListe, "Supprimer cette demande ?").then(onOk)}>Supprimer</button>}
        {d.id && d.statut === "Approuvee" && <button className="btn d-modifier" onClick={() => decider("annuler", "Annuler ce congé approuvé ? La présence de la période sera recalculée.")}>Annuler le congé</button>}
        {d.id && d.statut === "Demandee" && <button className="btn d-modifier" onClick={() => decider("refuser")}>Refuser</button>}
        {modifiable && <button className="btn d-creer" onClick={() => action(() => (d.id ? api.put(`/rh/absences/${d.id}`, d) : api.post("/rh/absences", d)), setErr).then((r) => r && onOk())}>Enregistrer</button>}
        {d.id && d.statut === "Demandee" && <button className="btn primaire d-modifier" onClick={() => decider("approuver")}>Approuver</button>}
      </div>
    </Modal>
  );
}


// ====================================================================== Soldes
export function SoldesConges() {
  const [f, setF] = useState<any>({ au: today(), serviceId: null });
  const { data, error, reload } = useLoad<any[]>(`/rh/absences/soldes${qs(f)}`, [f]);
  const aj = useLoad<any[]>("/rh/absences/ajustements");
  const [a, setA] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  function exporter() {
    const csv = ["Matricule;Nom;Service;Solde initial;Depuis;Acquis;Pris;Ajustements;En attente;Solde",
      ...(data ?? []).map((s) => [s.matricule, s.nom, s.service, s.initial, s.depuis, s.acquis, s.pris, s.ajustements, s.enAttente, s.solde].map((x) => `"${String(x ?? "").replace(".", ",")}"`).join(";"))].join("\r\n");
    telecharger("﻿" + csv, `soldes-conges-${f.au}.csv`);
  }
  return (
    <>
      <PageHeader titre="Soldes de congés">
        <Link className="btn" to="/rh/conges">Demandes</Link>
        <button className="btn" onClick={exporter}>Exporter (CSV)</button>
        <button className="btn primaire d-creer" onClick={() => setA({ employeId: null, date: today(), jours: 0, motif: "" })}>+ Ajustement</button>
      </PageHeader>
      <div className="filtres"><label>Au <input {...bind(f, setF).date("au")} /></label><ChoixService value={f.serviceId} onChange={(v) => setF({ ...f, serviceId: v })} /></div>
      <Info>Solde = solde initial + jours acquis par mois de travail (paramètres RH) + ajustements − congés approuvés décomptés.</Info>
      <Erreur msg={err ?? error} />
      <table className="table">
        <thead><tr><th>Employé</th><th>Service</th><th className="num">Initial</th><th>Depuis</th><th className="num">Acquis</th><th className="num">Pris</th><th className="num">Ajustements</th><th className="num">En attente</th><th className="num">Solde</th></tr></thead>
        <tbody>
          {data?.map((s) => (
            <tr key={s.employeId}><td><Link to={`/rh/employes/${s.employeId}`}>{s.nom}</Link> <span className="aide">{s.matricule}</span></td><td>{s.service}</td>
              <td className="num">{s.initial}</td><td>{date(s.depuis)}</td><td className="num">{Number(s.acquis).toFixed(2)}</td><td className="num">{s.pris}</td>
              <td className="num">{s.ajustements || ""}</td><td className="num">{s.enAttente || ""}</td><td className={`num${s.solde < 0 ? " rouge" : ""}`}><b>{Number(s.solde).toFixed(2)}</b></td></tr>
          ))}
        </tbody>
      </table>
      <h2 style={{ marginTop: 20 }}>Ajustements</h2>
      <table className="table">
        <thead><tr><th>Date</th><th>Employé</th><th className="num">Jours</th><th>Motif</th><th>Par</th><th></th></tr></thead>
        <tbody>
          {aj.data?.map((x) => <tr key={x.id}><td>{date(x.date)}</td><td>{x.employe}</td><td className="num">{x.jours > 0 ? "+" : ""}{x.jours}</td><td>{x.motif}</td><td className="aide">{x.utilisateur}</td>
            <td><button className="btn petit lien d-supprimer" onClick={() => action(() => api.del(`/rh/absences/ajustements/${x.id}`), setErr, "Supprimer cet ajustement ?").then(() => { aj.reload(); reload(); })}>✕</button></td></tr>)}
          {aj.data?.length === 0 && <tr><td colSpan={6} className="vide">Aucun ajustement.</td></tr>}
        </tbody>
      </table>
      {a && (
        <Modal titre="Ajustement de solde" onClose={() => setA(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Employé" large><ChoixEmploye value={a.employeId} onChange={(v) => setA({ ...a, employeId: v })} /></Field>
            <Field label="Date"><input {...bind(a, setA).date("date")} /></Field>
            <Field label="Jours (+ ajout, − retrait)"><input {...bind(a, setA).num("jours")} /></Field>
            <Field label="Motif" large><input {...bind(a, setA).text("motif")} placeholder="Report de l'année précédente, jours d'ancienneté, récupération…" /></Field>
          </div>
          <div className="modal-actions"><button className="btn primaire" onClick={() => action(() => api.post("/rh/absences/ajustements", a), setErr).then((r) => { if (r) { setA(null); aj.reload(); reload(); } })}>Enregistrer</button></div>
        </Modal>
      )}
    </>
  );
}
