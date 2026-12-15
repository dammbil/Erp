import { useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { api, qs } from "../api";
import { addDays, date, duree, isoLocal, today } from "../format";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, Pagination, action, bind, useLoad } from "../ui";
import { ChoixEmploye, ChoixMois, ChoixService, STATUTS_PRESENCE, TablePresence, hm, nomJour, telecharger } from "./Rh";
import { locale } from "../i18n";

const SENS: Record<string, string> = { Auto: "Auto", Entree: "Entrée", Sortie: "Sortie", DebutPause: "Début de pause", FinPause: "Fin de pause" };
const SOURCES: Record<string, string> = { Pointeuse: "Pointeuse", Import: "Import", Manuel: "Manuel", Api: "API", Mobile: "Mobile" };
const TYPES_POINTEUSE: Record<string, string> = {
  ZktecoAdms: "ZKTeco et compatibles (ADMS / push)", Hikvision: "Hikvision (ISAPI)", ApiGenerique: "API générique (toute marque, logiciel, mobile)", Fichier: "Import de fichier",
};
const hhmm = (t?: string | null) => (t ? t.slice(0, 5) : "");
const lundi = (d: Date) => { const x = new Date(d); x.setDate(x.getDate() - ((x.getDay() + 6) % 7)); return isoLocal(x); };
const local = (v?: string | null) => (v ? v.slice(0, 16) : "");

// ====================================================================== Planning (grille)
/** Planning mensuel ou hebdomadaire par service : fixe (planning type) ou dynamique (affectations datées), au pinceau ou en masse. */
export function PlanningRh() {
  const [vue, setVue] = useState<"semaine" | "mois" | "quinzaine">("semaine");
  const [debut, setDebut] = useState(lundi(new Date()));
  const [serviceId, setServiceId] = useState<number | null>(null);
  const [q, setQ] = useState("");
  const nb = vue === "semaine" ? 7 : vue === "quinzaine" ? 14 : new Date(Number(debut.slice(0, 4)), Number(debut.slice(5, 7)), 0).getDate();
  const du = vue === "mois" ? debut.slice(0, 8) + "01" : debut;
  const au = addDays(du, nb - 1);
  const { data, error, reload } = useLoad<any>(`/rh/planning/grille${qs({ du, au, serviceId, q })}`, [du, au, serviceId, q]);
  const horaires = (useLoad<any[]>("/rh/planning/horaires").data ?? []).filter((h) => h.actif);
  const types = useLoad<any[]>("/rh/planning/types").data ?? [];
  const [pinceau, setPinceau] = useState<string>("");
  const [modifs, setModifs] = useState<Record<string, { employeId: number; date: string; horaireId: number | null; supprimer: boolean }>>({});
  const [selection, setSelection] = useState<Set<number>>(new Set());
  const [masse, setMasse] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [glisse, setGlisse] = useState(false);
  useEffect(() => setModifs({}), [du, au, serviceId]);
  const hor = (id: number | null | undefined) => horaires.find((h) => h.id === id) ?? null;

  function peindre(employeId: number, d: string) {
    if (!pinceau) return;
    const k = `${employeId}|${d}`;
    const m = pinceau === "fixe" ? { employeId, date: d, horaireId: null, supprimer: true }
      : { employeId, date: d, horaireId: pinceau === "repos" ? null : Number(pinceau), supprimer: false };
    setModifs((x) => ({ ...x, [k]: m }));
  }
  async function enregistrer() {
    const r = await action(() => api.post("/rh/planning/affectations", Object.values(modifs)), setErr);
    if (r) { setModifs({}); reload(); }
  }
  const decaler = (s: number) => {
    if (vue === "mois") { const x = new Date(Number(du.slice(0, 4)), Number(du.slice(5, 7)) - 1 + s, 1); setDebut(`${x.getFullYear()}-${String(x.getMonth() + 1).padStart(2, "0")}-01`); }
    else setDebut(addDays(debut, s * nb));
  };
  const nbModifs = Object.keys(modifs).length;
  return (
    <>
      <PageHeader titre="Planning de présence">
        <Link className="btn" to="/rh/presence/horaires">Horaires et plannings types</Link>
        <button className="btn d-modifier" disabled={selection.size === 0} onClick={() => setMasse({ du, au, fixe: false, remplacer: true, mode: "type" })}>Appliquer aux sélectionnés ({selection.size})</button>
        <button className="btn primaire d-modifier" disabled={!nbModifs} onClick={enregistrer}>Enregistrer{nbModifs ? ` (${nbModifs})` : ""}</button>
      </PageHeader>
      <div className="filtres">
        <select value={vue} onChange={(e) => { const v = e.target.value as any; setVue(v); if (v !== "mois") setDebut(lundi(new Date(du + "T00:00:00"))); }}>
          <option value="semaine">Semaine</option><option value="quinzaine">Quinzaine</option><option value="mois">Mois</option></select>
        <button className="btn petit" onClick={() => decaler(-1)}>‹</button>
        <input type="date" value={du} onChange={(e) => e.target.value && setDebut(vue === "mois" ? e.target.value : lundi(new Date(e.target.value + "T00:00:00")))} />
        <button className="btn petit" onClick={() => decaler(1)}>›</button>
        <ChoixService value={serviceId} onChange={setServiceId} />
        <input placeholder="Employé…" value={q} onChange={(e) => setQ(e.target.value)} style={{ maxWidth: 180 }} />
      </div>
      <div className="pinceaux">
        <span className="aide">Pinceau :</span>
        <button className={`pastille-btn${pinceau === "" ? " choisi" : ""}`} onClick={() => setPinceau("")}>Aucun</button>
        {horaires.map((h) => <button key={h.id} className={`pastille-btn${pinceau === String(h.id) ? " choisi" : ""}`} style={{ borderColor: h.couleur }} title={h.libelle}
          onClick={() => setPinceau(String(h.id))}><span className="pastille" style={{ background: h.couleur }}>{h.code}</span> {hhmm(h.debut)}–{hhmm(h.fin2 ?? h.fin)}</button>)}
        <button className={`pastille-btn${pinceau === "repos" ? " choisi" : ""}`} onClick={() => setPinceau("repos")}>Repos</button>
        <button className={`pastille-btn${pinceau === "fixe" ? " choisi" : ""}`} onClick={() => setPinceau("fixe")} title="Retire l'affectation datée : le planning fixe s'applique">↺ Planning fixe</button>
        <span className="aide">Cliquez ou glissez sur les cases ; les cases modifiées sont encadrées.</span>
      </div>
      <Erreur msg={err ?? error} />
      {data && (
        <div className="planning-defile" onMouseUp={() => setGlisse(false)} onMouseLeave={() => setGlisse(false)}>
          <table className="planning">
            <thead><tr>
              <th><input type="checkbox" checked={data.employes.length > 0 && data.employes.every((e: any) => selection.has(e.id))}
                onChange={(e) => setSelection(new Set(e.target.checked ? data.employes.map((x: any) => x.id) : []))} /></th>
              <th className="p-nom">Employé</th>
              {data.jours.map((j: any) => {
                const d = new Date(j.date + "T00:00:00");
                return <th key={j.date} className={`${d.getDay() === 0 ? "p-dim" : ""}${j.ferie ? " p-ferie" : ""}${j.date === today() ? " p-auj" : ""}`} title={j.ferie ?? ""}>
                  {d.toLocaleDateString(locale, { weekday: "short" })}<br />{d.getDate()}</th>;
              })}
              <th className="num">Heures</th>
            </tr></thead>
            <tbody>
              {data.employes.map((e: any) => {
                let minutes = 0;
                return (
                  <tr key={e.id}>
                    <td><input type="checkbox" checked={selection.has(e.id)} onChange={(x) => { const s = new Set(selection); if (x.target.checked) s.add(e.id); else s.delete(e.id); setSelection(s); }} /></td>
                    <td className="p-nom"><Link to={`/rh/employes/${e.id}`}>{e.nom}</Link><div className="aide">{e.service}</div></td>
                    {e.cases.map((c: any, i: number) => {
                      const j = data.jours[i];
                      const m = modifs[`${e.id}|${j.date}`];
                      const hid = m ? (m.supprimer ? undefined : m.horaireId) : c.horaireId;
                      const h = m?.supprimer ? null : hor(hid);
                      if (h && !c.absenceApprouvee && !j.ferie) minutes += h.dureeMin;
                      return (
                        <td key={j.date} className={`p-case${m ? " p-modif" : ""}${c.hors ? " p-hors" : ""}${c.source === "dynamique" && !m ? " p-dyn" : ""}`}
                          style={h ? { background: h.couleur + "22", borderBottom: `3px solid ${h.couleur}` } : undefined}
                          title={`${h ? h.libelle : m?.supprimer ? "Retour au planning fixe" : "Repos"}${c.source === "dynamique" ? " (affectation datée)" : c.source === "fixe" ? " (planning fixe)" : ""}${c.absence ? ` — ${c.absence}` : ""}`}
                          onMouseDown={() => { if (c.hors) return; setGlisse(true); peindre(e.id, j.date); }}
                          onMouseEnter={() => { if (glisse && !c.hors) peindre(e.id, j.date); }}>
                          {c.absence ? <span className="pastille" style={{ background: c.absenceCouleur, opacity: c.absenceApprouvee ? 1 : 0.5 }}>{c.absence}</span>
                            : m?.supprimer ? "↺" : h ? h.code : <span className="aide">·</span>}
                        </td>
                      );
                    })}
                    <td className="num">{duree(minutes)}</td>
                  </tr>
                );
              })}
              {data.employes.length === 0 && <tr><td colSpan={data.jours.length + 3} className="vide">Aucun employé.</td></tr>}
            </tbody>
          </table>
        </div>
      )}
      <div className="aide" style={{ marginTop: 8 }}>Case en italique : affectation datée (planning dynamique) ; sinon planning fixe de l'employé. Les congés et absences s'affichent par-dessus (estompés si non approuvés).</div>
      {masse && (
        <Modal titre={`Appliquer à ${selection.size} employé(s)`} onClose={() => setMasse(null)}>
          <div className="form-grille">
            <Field label="Mode" large>
              <select value={masse.fixe ? "fixe" : masse.mode} onChange={(e) => setMasse({ ...masse, fixe: e.target.value === "fixe", mode: e.target.value === "fixe" ? "type" : e.target.value })}>
                <option value="fixe">Planning fixe : attribuer un planning type (permanent)</option>
                <option value="type">Planning dynamique : générer la période depuis un planning type</option>
                <option value="horaire">Planning dynamique : un même horaire chaque jour</option>
                <option value="repos">Planning dynamique : repos / fermeture sur la période</option>
              </select>
            </Field>
            {masse.mode === "type" && <Field label="Planning type"><select {...bind(masse, setMasse).select("planningTypeId")}><Options items={types.filter((t) => t.actif)} label={(t) => `${t.code} — ${t.libelle}`} /></select></Field>}
            {masse.mode === "horaire" && !masse.fixe && <Field label="Horaire"><select {...bind(masse, setMasse).select("horaireId")}><Options items={horaires} label={(h) => `${h.code} — ${h.libelle}`} /></select></Field>}
            <Field label="Du"><input {...bind(masse, setMasse).date("du")} /></Field>
            <Field label="Au"><input {...bind(masse, setMasse).date("au")} /></Field>
            <Field label={masse.fixe ? "Supprimer les affectations datées de la période" : "Remplacer les affectations existantes"}><input {...bind(masse, setMasse).check("remplacer")} /></Field>
          </div>
          {masse.fixe && <Info>Le planning type devient le planning permanent des employés (fiche employé). Les affectations datées restent prioritaires, sauf si vous les supprimez.</Info>}
          <div className="modal-actions"><button className="btn primaire" onClick={() => action(() => api.post("/rh/planning/appliquer", {
            employeIds: [...selection], du: masse.du, au: masse.au, fixe: masse.fixe, remplacer: masse.remplacer, repos: masse.mode === "repos",
            planningTypeId: masse.mode === "type" ? masse.planningTypeId : null, horaireId: masse.mode === "horaire" ? masse.horaireId : null,
          }), setErr).then((r) => { if (r) { setMasse(null); reload(); } })}>Appliquer</button></div>
        </Modal>
      )}
    </>
  );
}

// ====================================================================== Horaires, plannings types, fériés
export function HorairesRh() {
  const [onglet, setOnglet] = useState("horaires");
  return (
    <>
      <PageHeader titre="Horaires et plannings" />
      <div className="onglets">{([["horaires", "Horaires (postes)"], ["types", "Plannings types"], ["feries", "Jours fériés"]] as [string, string][]).map(([k, l]) =>
        <button key={k} className={onglet === k ? "actif" : ""} onClick={() => setOnglet(k)}>{l}</button>)}</div>
      {onglet === "horaires" && <Horaires />}
      {onglet === "types" && <PlanningsTypes />}
      {onglet === "feries" && <Feries />}
    </>
  );
}

function Horaires() {
  const { data, reload } = useLoad<any[]>("/rh/planning/horaires");
  const [h, setH] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const b = h ? bind(h, setH) : null;
  const t = (k: string) => ({ type: "time", value: hhmm(h[k]), onChange: (e: any) => setH({ ...h, [k]: e.target.value ? e.target.value + ":00" : null }) });
  return (
    <>
      <div className="filtres"><button className="btn primaire d-creer" onClick={() => setH({ code: "", libelle: "", debut: "08:00:00", fin: "17:00:00", pauseMin: 60, avantDebutMin: 120, apresFinMin: 240, couleur: "#2f6f9f", actif: true })}>+ Horaire</button>
        <span className="aide">Journée continue, horaire coupé (deux périodes), poste du matin, du soir, de nuit (fin le lendemain).</span></div>
      <Erreur msg={err} />
      <table className="table">
        <thead><tr><th>Code</th><th>Libellé</th><th>Horaire</th><th className="num">Pause</th><th className="num">Durée</th><th>Tolérances</th><th>Fenêtre de pointage</th><th>Actif</th><th></th></tr></thead>
        <tbody>
          {data?.map((x) => (
            <tr key={x.id} className="clic" onClick={() => setH(x)}>
              <td><span className="pastille" style={{ background: x.couleur }}>{x.code}</span></td><td>{x.libelle}</td>
              <td>{hhmm(x.debut)} – {hhmm(x.fin)}{x.debut2 && <> · {hhmm(x.debut2)} – {hhmm(x.fin2)}</>}{x.nuit && <span className="aide"> (nuit)</span>}</td>
              <td className="num">{x.debut2 ? "coupé" : `${x.pauseMin} min`}</td><td className="num">{duree(x.dureeMin)}</td>
              <td>{x.toleranceRetardMin ?? "—"} / {x.toleranceDepartMin ?? "—"} min</td><td className="aide">−{x.avantDebutMin} / +{x.apresFinMin} min</td>
              <td>{x.actif ? "✓" : ""}</td>
              <td><button className="btn petit lien d-supprimer" onClick={(e) => { e.stopPropagation(); action(() => api.del(`/rh/planning/horaires/${x.id}`), setErr, "Supprimer ?").then(reload); }}>✕</button></td>
            </tr>
          ))}
        </tbody>
      </table>
      {h && b && (
        <Modal titre="Horaire" onClose={() => setH(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Code"><input {...b.text("code")} /></Field>
            <Field label="Libellé"><input {...b.text("libelle")} /></Field>
            <Field label="Couleur"><input type="color" {...b.text("couleur")} /></Field>
            <Field label="Début"><input {...t("debut")} /></Field>
            <Field label="Fin" aide="Avant le début = poste de nuit (fin le lendemain)"><input {...t("fin")} /></Field>
            <Field label="Pause non pointée (min)" aide="Déduite si l'employé ne pointe pas sa pause"><input {...b.num("pauseMin")} /></Field>
            <Field label="Seconde période : début" aide="Horaire coupé (ex. 15 h – 19 h)"><input {...t("debut2")} /></Field>
            <Field label="Seconde période : fin"><input {...t("fin2")} /></Field>
            <Field label="Tolérance de retard (min)" aide="Vide = paramètre général"><input type="number" value={h.toleranceRetardMin ?? ""} onChange={(e) => setH({ ...h, toleranceRetardMin: e.target.value === "" ? null : Number(e.target.value) })} /></Field>
            <Field label="Tolérance de départ (min)"><input type="number" value={h.toleranceDepartMin ?? ""} onChange={(e) => setH({ ...h, toleranceDepartMin: e.target.value === "" ? null : Number(e.target.value) })} /></Field>
            <Field label="Pointage accepté avant le début (min)"><input {...b.num("avantDebutMin")} /></Field>
            <Field label="Pointage accepté après la fin (min)"><input {...b.num("apresFinMin")} /></Field>
            <Field label="Actif"><input {...b.check("actif")} /></Field>
          </div>
          <div className="modal-actions"><button className="btn primaire" onClick={() => action(() => (h.id ? api.put(`/rh/planning/horaires/${h.id}`, h) : api.post("/rh/planning/horaires", h)), setErr).then((r) => { if (r) { setH(null); reload(); } })}>Enregistrer</button></div>
        </Modal>
      )}
    </>
  );
}

function PlanningsTypes() {
  const { data, reload } = useLoad<any[]>("/rh/planning/types");
  const horaires = useLoad<any[]>("/rh/planning/horaires").data ?? [];
  const [p, setP] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const b = p ? bind(p, setP) : null;
  const cycle = p ? (p.rotation ? Number(p.dureeCycle) || 1 : 7) : 7;
  const jours = p ? (p.rotation ? Array.from({ length: cycle }, (_, i) => i) : [1, 2, 3, 4, 5, 6, 0]) : [];
  const valeur = (j: number) => p.jours.find((x: any) => x.jour === j)?.horaireId ?? "";
  const setJour = (j: number, h: number | null) => setP({ ...p, jours: [...p.jours.filter((x: any) => x.jour !== j), { jour: j, horaireId: h }] });
  const hor = (id: any) => horaires.find((h) => h.id === id);
  return (
    <>
      <div className="filtres"><button className="btn primaire d-creer" onClick={() => setP({ code: "", libelle: "", rotation: false, dureeCycle: 7, actif: true, jours: [] })}>+ Planning type</button>
        <span className="aide">Semaine fixe (lundi → dimanche) ou rotation sur N jours (2×8, 3×8, 4 jours / 2 jours, gardes 24/48…).</span></div>
      <Erreur msg={err} />
      <table className="table">
        <thead><tr><th>Code</th><th>Libellé</th><th>Cycle</th><th>Jours</th><th className="num">Employés</th><th>Actif</th><th></th></tr></thead>
        <tbody>
          {data?.map((x) => (
            <tr key={x.id} className="clic" onClick={() => setP({ ...x, jours: [...x.jours] })}>
              <td>{x.code}</td><td>{x.libelle}</td><td>{x.rotation ? `Rotation ${x.dureeCycle} j depuis le ${date(x.dateReference)}` : "Semaine"}</td>
              <td>{(x.rotation ? Array.from({ length: x.dureeCycle }, (_, i) => i) : [1, 2, 3, 4, 5, 6, 0]).map((j) => {
                const h = hor(x.jours.find((y: any) => y.jour === j)?.horaireId);
                return <span key={j} className="pastille" title={x.rotation ? `Jour ${j + 1}` : nomJour(j)} style={{ background: h?.couleur ?? "#cbd5e1" }}>{h?.code ?? "R"}</span>;
              })}</td>
              <td className="num">{x.nbEmployes}</td><td>{x.actif ? "✓" : ""}</td>
              <td><button className="btn petit lien d-supprimer" onClick={(e) => { e.stopPropagation(); action(() => api.del(`/rh/planning/types/${x.id}`), setErr, "Supprimer ?").then(reload); }}>✕</button></td>
            </tr>
          ))}
        </tbody>
      </table>
      {p && b && (
        <Modal titre="Planning type" onClose={() => setP(null)} large>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Code"><input {...b.text("code")} /></Field>
            <Field label="Libellé"><input {...b.text("libelle")} /></Field>
            <Field label="Rotation (cycle sur N jours)"><input {...b.check("rotation")} /></Field>
            {p.rotation && <Field label="Durée du cycle (jours)"><input {...b.num("dureeCycle")} /></Field>}
            {p.rotation && <Field label="Date du jour 1 du cycle"><input {...b.date("dateReference")} /></Field>}
            <Field label="Actif"><input {...b.check("actif")} /></Field>
          </div>
          <table className="table">
            <thead><tr><th>Jour</th><th>Horaire</th></tr></thead>
            <tbody>
              {jours.map((j) => (
                <tr key={j}><td>{p.rotation ? `Jour ${j + 1}` : nomJour(j)}</td>
                  <td><select value={valeur(j)} onChange={(e) => setJour(j, e.target.value ? Number(e.target.value) : null)}><option value="">Repos</option>
                    {horaires.filter((h) => h.actif).map((h) => <option key={h.id} value={h.id}>{h.code} — {h.libelle}</option>)}</select></td></tr>
              ))}
            </tbody>
          </table>
          <div className="modal-actions"><button className="btn primaire" onClick={() => action(() => (p.id ? api.put(`/rh/planning/types/${p.id}`, p) : api.post("/rh/planning/types", p)), setErr).then((r) => { if (r) { setP(null); reload(); } })}>Enregistrer</button></div>
        </Modal>
      )}
    </>
  );
}

function Feries() {
  const { data, reload } = useLoad<any[]>("/rh/feries");
  const [f, setF] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [annee, setAnnee] = useState(new Date().getFullYear());
  const liste = (data ?? []).filter((x) => x.date.startsWith(String(annee)));
  return (
    <>
      <div className="filtres">
        <button className="btn petit" onClick={() => setAnnee(annee - 1)}>‹</button><b>{annee}</b><button className="btn petit" onClick={() => setAnnee(annee + 1)}>›</button>
        <button className="btn primaire d-creer" onClick={() => setF({ date: `${annee}-01-01`, libelle: "", chome: true })}>+ Jour férié</button>
        <span className="aide">Les fêtes religieuses (Aïd el-Fitr, Aïd el-Idha, Ras el-Am el-Hijri, Mouled) suivent le calendrier lunaire : ajoutez-les chaque année.</span>
      </div>
      <Erreur msg={err} />
      <table className="table">
        <thead><tr><th>Date</th><th>Jour</th><th>Libellé</th><th>Chômé et payé</th><th></th></tr></thead>
        <tbody>
          {liste.map((x) => (
            <tr key={x.id} className="clic" onClick={() => setF(x)}><td>{date(x.date)}</td><td>{nomJour(new Date(x.date + "T00:00:00").getDay())}</td><td>{x.libelle}</td><td>{x.chome ? "✓" : ""}</td>
              <td><button className="btn petit lien d-supprimer" onClick={(e) => { e.stopPropagation(); action(() => api.del(`/rh/feries/${x.id}`), setErr, "Supprimer ?").then(reload); }}>✕</button></td></tr>
          ))}
          {liste.length === 0 && <tr><td colSpan={5} className="vide">Aucun jour férié en {annee}.</td></tr>}
        </tbody>
      </table>
      {f && (
        <Modal titre="Jour férié" onClose={() => setF(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Date"><input {...bind(f, setF).date("date")} /></Field>
            <Field label="Libellé"><input {...bind(f, setF).text("libelle")} /></Field>
            <Field label="Chômé et payé"><input {...bind(f, setF).check("chome")} /></Field>
          </div>
          <div className="modal-actions"><button className="btn primaire" onClick={() => action(() => (f.id ? api.put(`/rh/feries/${f.id}`, f) : api.post("/rh/feries", f)), setErr).then((r) => { if (r) { setF(null); reload(); } })}>Enregistrer</button></div>
        </Modal>
      )}
    </>
  );
}

// ====================================================================== Pointeuses
export function Pointeuses() {
  const { data, reload, error } = useLoad<any[]>("/rh/pointeuses");
  const [p, setP] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const [cmd, setCmd] = useState<any>(null);
  const executer = async (fn: () => Promise<any>) => {
    setMsg(null);
    const r = await action(fn, setErr);
    if (r) { setMsg(r.message ?? (r.nouveaux != null ? `${r.recus} pointage(s) reçu(s), ${r.nouveaux} nouveau(x), ${r.doublons} doublon(s)${r.nonReconnus ? `, ${r.nonReconnus} non reconnu(s)` : ""}.${r.message ? " " + r.message : ""}` : "OK")); reload(); }
  };
  return (
    <>
      <PageHeader titre="Pointeuses">
        <Link className="btn" to="/rh/presence/pointages">Pointages</Link>
        <button className="btn primaire d-creer" onClick={() => setP({ libelle: "", type: "ZktecoAdms", port: 80, decalageHoraireMin: 0, actif: true, utilisateur: "admin" })}>+ Pointeuse</button>
      </PageHeader>
      <Erreur msg={err ?? error} />
      {msg && <Info>{msg}</Info>}
      <div className="cartes-param">
        {data?.map((x) => {
          const enLigne = x.dernierContact && Date.now() - new Date(x.dernierContact).getTime() < 15 * 60000;
          return (
            <div key={x.id} className="carte">
              <h2>{x.libelle} {!x.actif && <Badge statut="Annule" libelle="inactive" />}</h2>
              <div className="aide">{TYPES_POINTEUSE[x.type]}{x.marque ? ` · ${x.marque}` : ""}{x.modele ? ` ${x.modele}` : ""}</div>
              <div className="aide">{x.numeroSerie && <>SN {x.numeroSerie} · </>}{x.adresseIp && <>{x.adresseIp}:{x.port} · </>}{x.firmware}</div>
              <p className={enLigne ? "vert" : "aide"}>{x.dernierContact ? `${enLigne ? "● En ligne — " : "Dernier contact : "}${new Date(x.dernierContact).toLocaleString(locale)}` : x.type === "Fichier" ? "Import de fichier" : "Jamais connectée"}</p>
              <div className="aide">{x.nbPointages} pointage(s) reçu(s){x.dernierPointageRecu && <> · dernier {new Date(x.dernierPointageRecu).toLocaleString(locale)}</>}{x.nbUtilisateurs ? ` · ${x.nbUtilisateurs} utilisateur(s)` : ""}
                {x.commandesEnAttente > 0 && <> · <a href="#" onClick={(e) => { e.preventDefault(); setCmd(x); }}>{x.commandesEnAttente} commande(s) en attente</a></>}</div>
              {x.dernierMessage && <div className="aide">{x.dernierMessage}</div>}
              <div className="filtres" style={{ marginTop: 10 }}>
                <button className="btn petit d-modifier" onClick={() => setP({ ...x, motDePasse: "" })}>Configurer</button>
                {x.type !== "Fichier" && <button className="btn petit d-modifier" onClick={() => executer(() => api.post(`/rh/pointeuses/${x.id}/tester`))}>Tester</button>}
                {(x.type === "ZktecoAdms" || x.type === "Hikvision") && <button className="btn petit d-modifier" onClick={() => executer(() => api.post(`/rh/pointeuses/${x.id}/envoyer-employes?retirerSortis=true`))}>Envoyer les employés</button>}
                {(x.type === "ZktecoAdms" || x.type === "Hikvision") && <button className="btn petit d-modifier" onClick={() => executer(() => api.post(`/rh/pointeuses/${x.id}/collecter`, {}))}>Collecter les pointages</button>}
                {x.type === "ZktecoAdms" && <button className="btn petit" onClick={() => setCmd(x)}>Commandes</button>}
                <Link className="btn petit" to={`/rh/presence/pointages?pointeuseId=${x.id}`}>Pointages</Link>
              </div>
            </div>
          );
        })}
        {data?.length === 0 && <div className="carte"><h2>Aucune pointeuse</h2><p className="aide">Ajoutez une pointeuse ZKTeco (ADMS), Hikvision, une intégration par API, ou importez les fichiers d'une pointeuse hors réseau.</p></div>}
      </div>
      {p && <PointeuseModal p={p} setP={setP} onOk={() => { setP(null); reload(); }} />}
      {cmd && <CommandesModal p={cmd} onClose={() => { setCmd(null); reload(); }} />}
    </>
  );
}

function PointeuseModal({ p, setP, onOk }: { p: any; setP: (x: any) => void; onOk: () => void }) {
  const [err, setErr] = useState<string | null>(null);
  const b = bind(p, setP);
  const origine = window.location.origin;
  const hote = window.location.hostname;
  const port = window.location.port || (window.location.protocol === "https:" ? "443" : "80");
  return (
    <Modal titre={p.id ? `Pointeuse ${p.libelle}` : "Nouvelle pointeuse"} onClose={() => setP(null)} large>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Libellé"><input {...b.text("libelle")} placeholder="Entrée principale, atelier…" /></Field>
        <Field label="Type de liaison"><select {...b.text("type")}>{Object.entries(TYPES_POINTEUSE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        <Field label="Marque"><input {...b.text("marque")} placeholder="ZKTeco, Hikvision, Suprema, Anviz…" /></Field>
        <Field label="Modèle"><input {...b.text("modele")} /></Field>
        {(p.type === "ZktecoAdms" || p.type === "Hikvision") && <Field label="Numéro de série (SN)" aide={p.type === "ZktecoAdms" ? "Menu › Infos système › Informations de l'appareil" : "Rempli par le test"}><input {...b.text("numeroSerie")} /></Field>}
        {p.type === "Hikvision" && <>
          <Field label="Adresse IP ou nom"><input {...b.text("adresseIp")} placeholder="192.168.1.64" /></Field>
          <Field label="Port HTTP"><input {...b.num("port")} /></Field>
          <Field label="Utilisateur"><input {...b.text("utilisateur")} /></Field>
          <Field label="Mot de passe" aide={p.motDePasseEnregistre ? "Enregistré (chiffré) : laisser vide pour le conserver" : ""}><input type="password" autoComplete="new-password" {...b.text("motDePasse")} /></Field>
        </>}
        <Field label="Sens des pointages" aide="Auto : entrées et sorties alternées dans la journée">
          <select {...b.text("sensFixe")}><option value="">Auto (alterné)</option><option value="Appareil">Donné par l'appareil (touches entrée / sortie)</option>
            <option value="Entree">Toujours entrée (pointeuse d'entrée)</option><option value="Sortie">Toujours sortie (pointeuse de sortie)</option></select>
        </Field>
        <Field label="Décalage horaire (min)" aide="Si l'horloge de l'appareil est décalée"><input {...b.num("decalageHoraireMin")} /></Field>
        <Field label="Employés envoyés : service"><ChoixService value={p.serviceId} onChange={(v) => setP({ ...p, serviceId: v })} /></Field>
        <Field label="Active"><input {...b.check("actif")} /></Field>
      </div>
      <div className="carte aide-config">
        {p.type === "ZktecoAdms" && <>
          <h3>Configuration sur la pointeuse (ZKTeco, Anviz, Realand, Timmy… compatibles ADMS / « push »)</h3>
          <ol>
            <li>Menu <b>Communication › Ethernet</b> : adresse IP, passerelle et DNS du réseau.</li>
            <li>Menu <b>Communication › Cloud Server Setting</b> (ou <b>ADMS</b>) : <b>Server Address</b> = <code>{hote}</code>, <b>Server Port</b> = <code>{port}</code>{window.location.protocol === "https:" ? <>, HTTPS activé</> : null}, mode « Enable Domain Name » si un nom est utilisé.</li>
            <li>Renseignez ici le <b>numéro de série</b> exact de l'appareil, puis enregistrez : la pointeuse se connecte à <code>{origine}/iclock/cdata</code> en quelques secondes.</li>
            <li>« Envoyer les employés » inscrit nom, code (PIN) et badge ; l'enrôlement des empreintes ou du visage se fait ensuite sur l'appareil.</li>
          </ol>
          <div className="aide">Le serveur ERP doit être joignable depuis la pointeuse (même réseau, ou adresse publique / redirection de port). Les pointages arrivent en temps réel et sont renvoyés automatiquement après une coupure.</div>
        </>}
        {p.type === "Hikvision" && <>
          <h3>Configuration (Hikvision DS-K1T…, terminaux de reconnaissance faciale)</h3>
          <ol>
            <li>Sur l'appareil ou dans iVMS-4200 : adresse IP fixe, protocole <b>ISAPI</b> / HTTP activé.</li>
            <li>Renseignez l'adresse, le port (80) et le compte <b>admin</b> ; « Tester » lit le modèle et le numéro de série.</li>
            <li>L'ERP collecte automatiquement les événements toutes les 5 minutes (et à la demande) et y inscrit les employés (code = n° d'employé).</li>
          </ol>
          <div className="aide">L'appareil doit être joignable depuis le serveur ERP (réseau local ou VPN).</div>
        </>}
        {p.type === "ApiGenerique" && <>
          <h3>API générique</h3>
          <p>Pour toute autre marque (Suprema, Anviz CrossChex, Virdi, ZKBioTime, logiciel de pointage, application mobile, borne) : un intergiciel ou le logiciel du fabricant envoie les pointages.</p>
          {p.jeton ? <>
            <Field label="Jeton (en-tête X-Pointeuse-Jeton)" large><span><code>{p.jeton}</code> <button className="btn petit lien" onClick={() => action(() => api.post(`/rh/pointeuses/${p.id}/jeton`), setErr, "Générer un nouveau jeton ? L'ancien ne fonctionnera plus.").then((r) => r && setP({ ...p, jeton: r.jeton }))}>Régénérer</button></span></Field>
            <pre className="code">{`POST ${origine}/api/pointeuse-api/pointages
X-Pointeuse-Jeton: ${p.jeton}
Content-Type: application/json

{ "pointages": [ { "code": "123", "dateHeure": "2026-11-29T08:02:00", "sens": "Entree" } ] }

GET ${origine}/api/pointeuse-api/employes   (liste code / nom / badge à inscrire)`}</pre>
          </> : <div className="aide">Le jeton est généré à l'enregistrement.</div>}
        </>}
        {p.type === "Fichier" && <>
          <h3>Import de fichier</h3>
          <p>Pour une pointeuse hors réseau : exportez les pointages (clé USB : fichier <code>attlog.dat</code> / <code>*_attlog.dat</code> ZKTeco, ou export CSV / Excel du logiciel) puis importez-les dans <Link to="/rh/presence/pointages">Pointages › Importer</Link>.</p>
          <div className="aide">Format accepté par ligne : code ; date heure [; sens], séparateur tabulation, point-virgule ou virgule, dates AAAA-MM-JJ ou JJ/MM/AAAA.</div>
        </>}
      </div>
      <div className="modal-actions">
        {p.id && <button className="btn d-supprimer" onClick={() => action(() => api.del(`/rh/pointeuses/${p.id}`), setErr, "Supprimer cette pointeuse ?").then((r) => r !== undefined && onOk())}>Supprimer</button>}
        <button className="btn primaire" onClick={() => action(() => (p.id ? api.put(`/rh/pointeuses/${p.id}`, p) : api.post("/rh/pointeuses", p)), setErr).then((r) => {
          if (!r) return;
          if (!p.id && p.type === "ApiGenerique") api.get("/rh/pointeuses").then((l: any[]) => setP({ ...l.find((x) => x.id === r.id), motDePasse: "" })); else onOk();
        })}>Enregistrer</button>
      </div>
    </Modal>
  );
}

function CommandesModal({ p, onClose }: { p: any; onClose: () => void }) {
  const { data, reload } = useLoad<any[]>(`/rh/pointeuses/${p.id}/commandes`);
  const [err, setErr] = useState<string | null>(null);
  const envoyer = (c: string) => action(() => api.post(`/rh/pointeuses/${p.id}/commande?commande=${c}`), setErr).then(reload);
  return (
    <Modal titre={`Commandes — ${p.libelle}`} onClose={onClose} large>
      <Erreur msg={err} />
      <div className="filtres">
        <button className="btn petit d-modifier" onClick={() => envoyer("heure")}>Mettre à l'heure</button>
        <button className="btn petit d-modifier" onClick={() => envoyer("info")}>Lire les informations</button>
        <button className="btn petit d-modifier" onClick={() => envoyer("redemarrer")}>Redémarrer</button>
        <button className="btn petit d-supprimer" onClick={() => action(() => api.del(`/rh/pointeuses/${p.id}/commandes`), setErr, "Retirer les commandes non exécutées ?").then(reload)}>Vider la file</button>
      </div>
      <table className="table">
        <thead><tr><th>#</th><th>Commande</th><th>Créée</th><th>Envoyée</th><th>Exécutée</th><th>Retour</th></tr></thead>
        <tbody>
          {data?.map((c) => <tr key={c.id}><td>{c.id}</td><td className="aide" style={{ maxWidth: 380, overflow: "hidden", textOverflow: "ellipsis", whiteSpace: "nowrap" }} title={c.commande}>{c.commande}</td>
            <td>{new Date(c.creeLe).toLocaleString(locale)}</td><td>{c.envoyeeLe ? new Date(c.envoyeeLe).toLocaleTimeString(locale) : ""}</td><td>{c.acquitteeLe ? new Date(c.acquitteeLe).toLocaleTimeString(locale) : ""}</td>
            <td className={c.retour && c.retour !== "OK" ? "rouge" : ""}>{c.retour}</td></tr>)}
          {data?.length === 0 && <tr><td colSpan={6} className="vide">Aucune commande.</td></tr>}
        </tbody>
      </table>
    </Modal>
  );
}

// ====================================================================== Pointages
export function Pointages() {
  const sp = new URLSearchParams(window.location.search);
  const [f, setF] = useState<any>({ du: addDays(today(), -7), au: today(), employeId: null, pointeuseId: sp.get("pointeuseId") ? Number(sp.get("pointeuseId")) : null, nonReconnus: sp.get("nonReconnus") === "1" });
  const [page, setPage] = useState(1);
  const { data, error, reload } = useLoad<any>(`/rh/pointeuses/pointages${qs({ ...f, nonReconnus: f.nonReconnus || undefined, page })}`, [f, page]);
  const pointeuses = useLoad<any[]>("/rh/pointeuses").data ?? [];
  const nonRec = useLoad<any[]>("/rh/pointeuses/pointages/non-reconnus");
  const [err, setErr] = useState<string | null>(null);
  const [manuel, setManuel] = useState<any>(null);
  const [imp, setImp] = useState<any>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const [rattache, setRattache] = useState<Record<string, number | null>>({});
  const b = bind(f, (n: any) => { setF(n); setPage(1); });
  const recharger = () => { reload(); nonRec.reload(); };
  async function lireFichier(fic?: File) {
    if (!fic) return;
    const buf = await fic.arrayBuffer();
    let txt = new TextDecoder("utf-8").decode(buf);
    if (txt.includes("�")) txt = new TextDecoder("windows-1252").decode(buf);
    setImp({ ...imp, contenu: txt, nom: fic.name });
  }
  return (
    <>
      <PageHeader titre="Pointages">
        <Link className="btn" to="/rh/presence/pointeuses">Pointeuses</Link>
        <button className="btn d-creer" onClick={() => setImp({ pointeuseId: null, contenu: "", respecterSens: false })}>Importer un fichier</button>
        <button className="btn primaire d-creer" onClick={() => setManuel({ employeId: null, dateHeure: today() + "T08:00", sens: "Entree", motif: "" })}>+ Pointage manuel</button>
      </PageHeader>
      <Erreur msg={err ?? error} />
      {msg && <Info>{msg}</Info>}
      {(nonRec.data?.length ?? 0) > 0 && (
        <div className="carte">
          <h2>Codes non reconnus</h2>
          <div className="aide">Ces codes de pointeuse ne correspondent à aucun employé : rattachez-les (le code est enregistré sur la fiche et la présence recalculée).</div>
          <table className="table">
            <thead><tr><th>Code</th><th className="num">Pointages</th><th>Du</th><th>Au</th><th>Employé</th><th></th></tr></thead>
            <tbody>
              {nonRec.data!.map((n) => (
                <tr key={n.code}><td><b>{n.code}</b></td><td className="num">{n.nb}</td><td>{new Date(n.premier).toLocaleString(locale)}</td><td>{new Date(n.dernier).toLocaleString(locale)}</td>
                  <td><ChoixEmploye value={rattache[n.code] ?? null} onChange={(v) => setRattache({ ...rattache, [n.code]: v })} /></td>
                  <td><button className="btn petit d-creer" disabled={!rattache[n.code]} onClick={() => action(() => api.post("/rh/pointeuses/pointages/rattacher", { code: n.code, employeId: rattache[n.code] }), setErr).then((r) => { if (r) { setMsg(`${r.n} pointage(s) rattaché(s).`); recharger(); } })}>Rattacher</button></td></tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <div className="filtres">
        <input {...b.date("du")} /><input {...b.date("au")} />
        <ChoixEmploye value={f.employeId} vide="Tous les employés" onChange={(v) => { setF({ ...f, employeId: v }); setPage(1); }} />
        <select {...b.select("pointeuseId")}><Options items={pointeuses} vide="Toutes sources" /></select>
        <label><input {...b.check("nonReconnus")} /> non reconnus</label>
      </div>
      <table className="table">
        <thead><tr><th>Date et heure</th><th>Employé</th><th>Code</th><th>Sens</th><th>Source</th><th>Vérification</th><th>Motif / utilisateur</th><th></th></tr></thead>
        <tbody>
          {data?.lignes.map((p: any) => (
            <tr key={p.id} className={p.ignore ? "barre-ligne" : ""}>
              <td>{new Date(p.dateHeure).toLocaleString(locale)}</td>
              <td>{p.employeId ? <Link to={`/rh/employes/${p.employeId}`}>{p.employe}</Link> : <span className="rouge">non reconnu</span>}</td>
              <td>{p.code}</td><td>{SENS[p.sens]}</td><td>{SOURCES[p.source]}{p.pointeuse ? ` · ${p.pointeuse}` : ""}</td><td>{p.verification}</td>
              <td className="aide">{p.motif}{p.utilisateur ? ` (${p.utilisateur})` : ""}</td>
              <td>
                <button className="btn petit lien d-modifier" onClick={() => action(() => api.put(`/rh/pointeuses/pointages/${p.id}/ignorer?ignore=${!p.ignore}`, {}), setErr).then(recharger)}>{p.ignore ? "Reprendre" : "Ignorer"}</button>
                {p.source === "Manuel" && <button className="btn petit lien d-supprimer" onClick={() => action(() => api.del(`/rh/pointeuses/pointages/${p.id}`), setErr, "Supprimer ce pointage manuel ?").then(recharger)}>✕</button>}
              </td>
            </tr>
          ))}
          {data?.lignes.length === 0 && <tr><td colSpan={8} className="vide">Aucun pointage.</td></tr>}
        </tbody>
      </table>
      {data && <Pagination page={page} total={data.total} taille={100} onPage={setPage} />}
      {manuel && (
        <Modal titre="Pointage manuel" onClose={() => setManuel(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Employé" large><ChoixEmploye value={manuel.employeId} onChange={(v) => setManuel({ ...manuel, employeId: v })} /></Field>
            <Field label="Date et heure"><input type="datetime-local" {...bind(manuel, setManuel).text("dateHeure")} /></Field>
            <Field label="Sens"><select {...bind(manuel, setManuel).text("sens")}>{Object.entries(SENS).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
            <Field label="Motif" large><input {...bind(manuel, setManuel).text("motif")} placeholder="Oubli de badge, pointeuse en panne, mission…" /></Field>
          </div>
          <div className="modal-actions"><button className="btn primaire" onClick={() => action(() => api.post("/rh/pointeuses/pointages", manuel), setErr).then((r) => { if (r) { setManuel(null); recharger(); } })}>Enregistrer</button></div>
        </Modal>
      )}
      {imp && (
        <Modal titre="Importer des pointages" onClose={() => setImp(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Fichier" large aide="attlog.dat / .txt ZKTeco, CSV (code ; date heure ; sens), export Excel enregistré en CSV"><input type="file" accept=".dat,.txt,.csv,.tsv" onChange={(e) => lireFichier(e.target.files?.[0])} /></Field>
            <Field label="Pointeuse d'origine"><select {...bind(imp, setImp).select("pointeuseId")}><Options items={pointeuses} vide="— Aucune —" /></select></Field>
            <Field label="Respecter le sens du fichier" aide="Sinon entrées et sorties alternées"><input {...bind(imp, setImp).check("respecterSens")} /></Field>
          </div>
          {imp.contenu && <><div className="aide">{imp.nom} — {imp.contenu.split("\n").filter((l: string) => l.trim()).length} ligne(s) — aperçu :</div><pre className="code">{imp.contenu.split("\n").slice(0, 6).join("\n")}</pre></>}
          <div className="modal-actions"><button className="btn primaire" disabled={!imp.contenu} onClick={() => action(() => api.post("/rh/pointeuses/pointages/import", imp), setErr).then((r) => {
            if (r) { setImp(null); setMsg(`${r.recus} pointage(s) lu(s) : ${r.nouveaux} nouveau(x), ${r.doublons} doublon(s), ${r.nonReconnus} non reconnu(s).${r.message ? " " + r.message : ""}`); recharger(); }
          })}>Importer</button></div>
        </Modal>
      )}
    </>
  );
}

// ====================================================================== Présence journalière
export function PresenceJour() {
  const sp = new URLSearchParams(window.location.search);
  const [f, setF] = useState<any>({ du: sp.get("du") ?? today(), au: sp.get("au") ?? "", serviceId: null, statut: sp.get("statut") ?? "", employeId: sp.get("employeId") ? Number(sp.get("employeId")) : null });
  const au = f.au || f.du;
  const { data, error, reload } = useLoad<any>(`/rh/presence/journal${qs({ du: f.du, au, serviceId: f.serviceId, statut: f.statut, employeId: f.employeId })}`, [f]);
  const { types } = { types: useLoad<any[]>("/rh/types-absence").data ?? [] };
  const [err, setErr] = useState<string | null>(null);
  const [detail, setDetail] = useState<any>(null);
  const [sel, setSel] = useState<Set<number>>(new Set());
  const [msg, setMsg] = useState<string | null>(null);
  const b = bind(f, setF);
  const lignes = data?.lignes ?? [];
  const unJour = au === f.du;
  const cloture = (data?.clotures ?? []).find((c: any) => c.serviceId == null || c.serviceId === f.serviceId);
  const stats = useMemo(() => {
    const s: Record<string, number> = {};
    lignes.forEach((l: any) => { s[l.statut] = (s[l.statut] ?? 0) + 1; });
    return s;
  }, [lignes]);
  async function valider(valider: boolean, forcer = false) {
    setMsg(null);
    const r = await action(() => api.post(`/rh/presence/${valider ? "valider" : "devalider"}`, { date: f.du, serviceId: f.serviceId, ids: sel.size ? [...sel] : null, forcer }), setErr,
      valider ? undefined : "Annuler la validation de ces journées ?");
    if (r) { setMsg(`${r.n} journée(s) ${valider ? "validée(s)" : "rouverte(s)"}.`); setSel(new Set()); reload(); }
  }
  return (
    <>
      <PageHeader titre="Présence journalière">
        <Link className="btn" to="/rh/presence/mois">Présence mensuelle</Link>
        <button className="btn d-modifier" onClick={() => action(() => api.post("/rh/presence/calculer", { du: f.du, au, serviceId: f.serviceId, employeId: f.employeId }), setErr).then((r) => { if (r) { setMsg(`${r.n} journée(s) recalculée(s).`); reload(); } })}>Recalculer</button>
        {unJour && <button className="btn d-modifier" onClick={() => valider(false)}>Annuler la validation</button>}
        {unJour && <button className="btn primaire d-modifier" onClick={() => valider(true)}>Valider {sel.size ? `la sélection (${sel.size})` : f.serviceId ? "le service" : "la journée"}</button>}
      </PageHeader>
      <div className="filtres">
        <button className="btn petit" onClick={() => setF({ ...f, du: addDays(f.du, -1), au: "" })}>‹</button>
        <input {...b.date("du")} />
        <button className="btn petit" onClick={() => setF({ ...f, du: addDays(f.du, 1), au: "" })}>›</button>
        <label>au <input type="date" value={f.au} onChange={(e) => setF({ ...f, au: e.target.value })} /></label>
        <ChoixService value={f.serviceId} onChange={(v) => setF({ ...f, serviceId: v })} />
        <ChoixEmploye value={f.employeId} vide="Tous les employés" serviceId={f.serviceId} onChange={(v) => setF({ ...f, employeId: v })} />
        <select {...b.text("statut")}><option value="">Tous statuts</option>{Object.entries(STATUTS_PRESENCE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
      </div>
      <Erreur msg={err ?? error} />
      {msg && <Info>{msg}</Info>}
      {cloture && <Info>Mois clôturé le {new Date(cloture.date).toLocaleDateString(locale)} par {cloture.utilisateur} : la présence n'est plus modifiable.</Info>}
      <div className="kpis petit">
        {Object.entries(STATUTS_PRESENCE).filter(([k]) => stats[k]).map(([k, v]) => (
          <div key={k} className={`kpi clic${f.statut === k ? " choisi" : ""}`} onClick={() => setF({ ...f, statut: f.statut === k ? "" : k })}><span>{v}</span><b>{stats[k]}</b></div>
        ))}
        <div className="kpi"><span>Validées</span><b>{lignes.filter((l: any) => l.valide).length} / {lignes.length}</b></div>
      </div>
      <TablePresence lignes={lignes} avecDate={!!f.employeId && !unJour} onClic={setDetail} selection={unJour ? sel : undefined} onSelection={unJour ? setSel : undefined} />
      {!f.employeId && !unJour && <div className="aide">Période de plusieurs jours : une ligne par employé et par jour.</div>}
      {detail && <DetailPresence l={detail} types={types} onClose={() => setDetail(null)} onOk={() => { setDetail(null); reload(); }} />}
    </>
  );
}

function DetailPresence({ l, types, onClose, onOk }: { l: any; types: any[]; onClose: () => void; onOk: () => void }) {
  const { data, reload } = useLoad<any[]>(`/rh/presence/${l.id}/pointages`);
  const [c, setC] = useState<any>({ entree: local(l.entree), sortie: local(l.sortie), statut: null, typeAbsenceId: l.typeAbsenceId, minutesTravaillees: null, commentaire: l.commentaire ?? "" });
  const [err, setErr] = useState<string | null>(null);
  const [ajout, setAjout] = useState<any>(null);
  const b = bind(c, setC);
  return (
    <Modal titre={`${l.nom} — ${date(l.date)}`} onClose={onClose} large>
      <Erreur msg={err} />
      <div className="kpis petit">
        <div className="kpi"><span>Prévu</span><b>{l.horaire ?? "Repos"} {l.debutPrevu && `${hm(l.debutPrevu)}–${hm(l.finPrevue)}`}</b></div>
        <div className="kpi"><span>Travaillé</span><b>{duree(l.minutesTravaillees)}</b></div>
        <div className="kpi"><span>Retard · départ anticipé</span><b>{duree(l.retardMin)} · {duree(l.departAnticipeMin)}</b></div>
        <div className="kpi"><span>Heures sup. · nuit</span><b>{duree(l.heuresSupMin)} · {duree(l.minutesNuit)}</b></div>
        <div className="kpi"><span>Statut</span><b><Badge statut={l.statut} libelle={STATUTS_PRESENCE[l.statut]} /></b></div>
      </div>
      <h3>Pointages de la journée</h3>
      <table className="table">
        <thead><tr><th>Heure</th><th>Sens</th><th>Source</th><th>Vérification</th><th></th></tr></thead>
        <tbody>
          {data?.map((p) => <tr key={p.id} className={p.ignore ? "barre-ligne" : ""}><td>{new Date(p.dateHeure).toLocaleString(locale)}</td><td>{SENS[p.sens]}</td><td>{SOURCES[p.source]}{p.pointeuse ? ` · ${p.pointeuse}` : ""}</td><td>{p.verification}{p.motif ? ` — ${p.motif}` : ""}</td>
            <td>{!l.valide && <button className="btn petit lien d-modifier" onClick={() => action(() => api.put(`/rh/pointeuses/pointages/${p.id}/ignorer?ignore=${!p.ignore}`, {}), setErr).then(() => { reload(); })}>{p.ignore ? "Reprendre" : "Ignorer"}</button>}</td></tr>)}
          {data?.length === 0 && <tr><td colSpan={5} className="vide">Aucun pointage.</td></tr>}
        </tbody>
      </table>
      {!l.valide && <div className="filtres"><button className="btn petit d-creer" onClick={() => setAjout({ employeId: l.employeId, dateHeure: (l.debutPrevu ?? l.date + "T08:00").slice(0, 16), sens: "Entree", motif: "" })}>+ Pointage manuel</button>
        <button className="btn petit d-modifier" onClick={() => action(() => api.post(`/rh/presence/${l.id}/recalculer`), setErr).then((r) => r !== undefined && onOk())}>Recalculer depuis les pointages</button></div>}
      {ajout && (
        <div className="form-grille carte">
          <Field label="Date et heure"><input type="datetime-local" {...bind(ajout, setAjout).text("dateHeure")} /></Field>
          <Field label="Sens"><select {...bind(ajout, setAjout).text("sens")}>{Object.entries(SENS).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
          <Field label="Motif"><input {...bind(ajout, setAjout).text("motif")} placeholder="Oubli de badge…" /></Field>
          <Field label=" "><button className="btn primaire" onClick={() => action(() => api.post("/rh/pointeuses/pointages", ajout), setErr).then((r) => r && onOk())}>Ajouter</button></Field>
        </div>
      )}
      {l.valide ? <Info>Journée validée par {l.validePar} : annulez la validation pour la corriger.</Info> : <>
        <h3>Correction manuelle</h3>
        <div className="form-grille">
          <Field label="Entrée"><input type="datetime-local" {...b.text("entree")} /></Field>
          <Field label="Sortie"><input type="datetime-local" {...b.text("sortie")} /></Field>
          <Field label="Statut imposé"><select {...b.text("statut")}><option value="">Calculé</option>{Object.entries(STATUTS_PRESENCE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
          <Field label="Motif d'absence"><select {...b.select("typeAbsenceId")}><Options items={types} vide="—" /></select></Field>
          <Field label="Minutes travaillées imposées"><input type="number" value={c.minutesTravaillees ?? ""} onChange={(e) => setC({ ...c, minutesTravaillees: e.target.value === "" ? null : Number(e.target.value) })} /></Field>
          <Field label="Commentaire" large><input {...b.text("commentaire")} /></Field>
        </div>
        <div className="modal-actions"><button className="btn primaire d-modifier" onClick={() => action(() => api.put(`/rh/presence/${l.id}`, {
          ...c, entree: c.entree || null, sortie: c.sortie || null, statut: c.statut || null,
        }), setErr).then((r) => r && onOk())}>Enregistrer la correction</button></div>
      </>}
    </Modal>
  );
}

// ====================================================================== Présence mensuelle
export function PresenceMois() {
  const n = new Date();
  const [m, setM] = useState({ annee: n.getFullYear(), mois: n.getMonth() + 1 });
  const [serviceId, setServiceId] = useState<number | null>(null);
  const { data, error, reload } = useLoad<any>(`/rh/presence/mois${qs({ ...m, serviceId })}`, [m.annee, m.mois, serviceId]);
  const [err, setErr] = useState<string | null>(null);
  const [clo, setClo] = useState<any>(null);
  const lignes = data?.lignes ?? [];
  const cloture = (data?.clotures ?? []).find((c: any) => c.serviceId == null || c.serviceId === serviceId);
  const h = (v: number) => (v / 60).toFixed(2).replace(".", ",");
  function exporter() {
    const csv = ["Matricule;Nom;Service;Fonction;Jours prévus;Jours présents;Absences injustifiées;Congés;Absences autorisées;Fériés;Retards (nb);Retards (h);Départs anticipés (h);Heures prévues;Heures travaillées;Heures sup.;Heures de nuit;Jours validés",
      ...lignes.map((l: any) => [l.matricule, l.nom, l.service, l.fonction, l.joursPrevus, l.joursPresents, l.joursAbsents, l.joursConges, l.joursAbsences, l.joursFeries, l.nbRetards,
        h(l.minutesRetard), h(l.minutesDepartAnticipe), h(l.minutesPrevues), h(l.minutesTravaillees), h(l.minutesSup), h(l.minutesNuit), `${l.joursValides}/${l.jours}`].map((x) => `"${String(x ?? "")}"`).join(";"))].join("\r\n");
    telecharger("﻿" + csv, `presence-${m.annee}-${String(m.mois).padStart(2, "0")}.csv`);
  }
  const tot = (k: string) => lignes.reduce((s: number, l: any) => s + (l[k] ?? 0), 0);
  return (
    <>
      <PageHeader titre="Présence mensuelle">
        <button className="btn" onClick={exporter}>Exporter pour la paie (CSV)</button>
        {cloture ? <button className="btn d-supprimer" onClick={() => action(() => api.del(`/rh/presence/clotures/${cloture.id}`), setErr, "Rouvrir le mois ? Les journées redeviennent modifiables (elles restent validées).").then(reload)}>Rouvrir le mois</button>
          : <button className="btn primaire d-modifier" onClick={() => setClo({ annee: m.annee, mois: m.mois, serviceId, forcer: false, commentaire: "" })}>Clôturer le mois</button>}
      </PageHeader>
      <div className="filtres"><ChoixMois valeur={m} onChange={setM} /><ChoixService value={serviceId} onChange={setServiceId} /></div>
      <Erreur msg={err ?? error} />
      {cloture && <Info>Mois clôturé {cloture.serviceId ? "pour ce service " : ""}le {new Date(cloture.date).toLocaleString(locale)} par {cloture.utilisateur}{cloture.commentaire ? ` — ${cloture.commentaire}` : ""}.</Info>}
      <div className="defile-x">
        <table className="table">
          <thead><tr><th>Employé</th><th>Service</th><th className="num">Prévus</th><th className="num">Présents</th><th className="num">Absents</th><th className="num">Congés</th><th className="num">Abs. autorisées</th>
            <th className="num">Fériés</th><th className="num">Retards</th><th className="num">Départs ant.</th><th className="num">Heures prévues</th><th className="num">Heures travaillées</th><th className="num">Heures sup.</th><th className="num">Nuit</th><th>Validation</th></tr></thead>
          <tbody>
            {lignes.map((l: any) => (
              <tr key={l.employeId}>
                <td><Link to={`/rh/presence/jour?employeId=${l.employeId}&du=${m.annee}-${String(m.mois).padStart(2, "0")}-01&au=${m.annee}-${String(m.mois).padStart(2, "0")}-${new Date(m.annee, m.mois, 0).getDate()}`}>{l.nom}</Link> <span className="aide">{l.matricule}</span></td>
                <td>{l.service}</td><td className="num">{l.joursPrevus}</td><td className="num">{l.joursPresents}</td>
                <td className={`num${l.joursAbsents ? " rouge" : ""}`}>{l.joursAbsents || ""}</td><td className="num">{l.joursConges || ""}</td>
                <td className="num" title={Object.entries(l.parType).map(([k, v]) => `${k} : ${v}`).join(", ")}>{l.joursAbsences || ""}</td><td className="num">{l.joursFeries || ""}</td>
                <td className="num">{l.nbRetards ? <>{l.nbRetards} · {duree(l.minutesRetard)}</> : ""}</td><td className="num">{l.minutesDepartAnticipe ? duree(l.minutesDepartAnticipe) : ""}</td>
                <td className="num">{duree(l.minutesPrevues)}</td><td className="num">{duree(l.minutesTravaillees)}</td><td className="num">{l.minutesSup ? duree(l.minutesSup) : ""}</td>
                <td className="num">{l.minutesNuit ? duree(l.minutesNuit) : ""}</td>
                <td>{l.incomplets > 0 && <span className="rouge">{l.incomplets} incomplet(s) · </span>}{l.joursValides === l.jours ? <span className="vert">✓ validé</span> : `${l.joursValides} / ${l.jours}`}</td>
              </tr>
            ))}
            {lignes.length === 0 && <tr><td colSpan={15} className="vide">Aucune présence calculée pour ce mois.</td></tr>}
          </tbody>
          {lignes.length > 0 && <tfoot><tr><td colSpan={2}>Total</td><td className="num">{tot("joursPrevus")}</td><td className="num">{tot("joursPresents")}</td><td className="num">{tot("joursAbsents")}</td>
            <td className="num">{tot("joursConges")}</td><td className="num">{tot("joursAbsences")}</td><td className="num">{tot("joursFeries")}</td><td className="num">{tot("nbRetards")}</td>
            <td className="num">{duree(tot("minutesDepartAnticipe"))}</td><td className="num">{duree(tot("minutesPrevues"))}</td><td className="num">{duree(tot("minutesTravaillees"))}</td>
            <td className="num">{duree(tot("minutesSup"))}</td><td className="num">{duree(tot("minutesNuit"))}</td><td></td></tr></tfoot>}
        </table>
      </div>
      {clo && (
        <Modal titre="Clôture mensuelle de la présence" onClose={() => setClo(null)}>
          <Erreur msg={err} />
          <Info>La clôture calcule les journées restantes, valide toutes les journées du mois {clo.serviceId ? "du service " : ""}et verrouille la présence (pointages, planning et congés de la période ne la modifient plus).</Info>
          <div className="form-grille">
            <Field label="Commentaire" large><input {...bind(clo, setClo).text("commentaire")} /></Field>
            <Field label="Forcer (journées incomplètes, mois en cours)"><input {...bind(clo, setClo).check("forcer")} /></Field>
          </div>
          <div className="modal-actions"><button className="btn primaire" onClick={() => action(() => api.post("/rh/presence/cloturer", clo), setErr).then((r) => { if (r) { setClo(null); reload(); } })}>Clôturer</button></div>
        </Modal>
      )}
    </>
  );
}
