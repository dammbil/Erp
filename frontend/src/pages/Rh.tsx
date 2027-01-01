import BarreFiltres, { ChampFiltre, parametres, useFiltres } from "../components/BarreFiltres";
import { ReactNode, useEffect, useState } from "react";
import { GOUVERNORATS } from "../pays";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api, qs } from "../api";
import PiecesJointes from "../components/PiecesJointes";
import { PaieEmploye } from "./RhPaie";
import { Sanctions } from "./RhRetenues";
import { AccesEspaceEmploye, ParamEspaceBadge } from "./RhEspace";
import { addDays, date, duree, money, today } from "../format";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, action, bind, useListes, useLoad } from "../ui";
import { locale } from "../i18n";
import { DocumentsWord, ModelesDocumentsRh } from "./RhModeles";

// ====================================================================== Libellés communs
export const TYPES_CONTRAT: Record<string, string> = {
  Cdi: "Durée indéterminée", Cdd: "Durée déterminée", Sivp: "SIVP (Tunisie)", Karama: "Karama (Tunisie)", Stage: "Stage / formation", Apprentissage: "Apprentissage", Saisonnier: "Saisonnier",
  Interim: "Intérim", Chantier: "Contrat de chantier", TempsPartiel: "Temps partiel", Consultant: "Consultant / prestataire",
};
export const STATUTS_CONTRAT: Record<string, string> = { Brouillon: "Brouillon", Actif: "En vigueur", Termine: "Terminé", Resilie: "Rompu" };
export const STATUTS_EMPLOYE: Record<string, string> = { Actif: "Actif", Suspendu: "Suspendu", Sorti: "Sorti" };
export const STATUTS_PRESENCE: Record<string, string> = {
  Present: "Présent", Retard: "Retard", Absent: "Absent", Incomplet: "Incomplet", Repos: "Repos", Ferie: "Férié", Conge: "Congé", Absence: "Absence", NonPlanifie: "Hors planning",
};
export const STATUTS_DEMANDE: Record<string, string> = { Demandee: "En attente", Approuvee: "Approuvée", Refusee: "Refusée", Annulee: "Annulée" };
const SITUATIONS: Record<string, string> = { Celibataire: "Célibataire", Marie: "Marié(e)", Divorce: "Divorcé(e)", Veuf: "Veuf / veuve" };
const TYPES_SALAIRE: [string, string][] = [["Mensuel", "Mensuel"], ["Horaire", "Horaire"], ["Journalier", "Journalier"], ["Piece", "À la pièce / rendement"], ["Commission", "Commission"]];
const CDD = ["Cdd", "Sivp", "Karama", "Stage", "Saisonnier", "Interim", "Chantier"];
export const nomJour = (i: number) => ["Dimanche", "Lundi", "Mardi", "Mercredi", "Jeudi", "Vendredi", "Samedi"][i];
export const hm = (d?: string | null) => (d ? new Date(d).toLocaleTimeString(locale, { hour: "2-digit", minute: "2-digit" }) : "");
export const anciennete = (d?: string | null) => {
  if (!d) return "";
  const a = new Date(d + "T00:00:00"); const n = new Date();
  let m = (n.getFullYear() - a.getFullYear()) * 12 + n.getMonth() - a.getMonth() - (n.getDate() < a.getDate() ? 1 : 0);
  if (m < 0) return "";
  const ans = Math.floor(m / 12); m %= 12;
  return [ans ? `${ans} an${ans > 1 ? "s" : ""}` : "", m ? `${m} mois` : ""].filter(Boolean).join(" ") || "moins d'un mois";
};

/** Listes RH partagées (services, fonctions, horaires, plannings types, types d'absence). */
export function useRefRh() {
  const services = useLoad<any[]>("/rh/services").data ?? [];
  const fonctions = useLoad<any[]>("/rh/fonctions").data ?? [];
  const types = useLoad<any[]>("/rh/types-absence").data ?? [];
  return { services, fonctions, types };
}

export function ChoixService({ value, onChange, vide = "Tous les services" }: { value: any; onChange: (v: number | null) => void; vide?: string }) {
  const { data } = useLoad<any[]>("/rh/services");
  return (
    <select value={value ?? ""} onChange={(e) => onChange(e.target.value ? Number(e.target.value) : null)}>
      <Options items={(data ?? []).filter((s) => s.actif)} vide={vide} />
    </select>
  );
}

export function ChoixEmploye({ value, onChange, vide = "— Employé —", serviceId }: { value: any; onChange: (v: number | null) => void; vide?: string; serviceId?: number | null }) {
  const { data } = useLoad<any[]>(`/rh/employes${qs({ serviceId })}`, [serviceId]);
  return (
    <select value={value ?? ""} onChange={(e) => onChange(e.target.value ? Number(e.target.value) : null)}>
      <Options items={data ?? []} label={(x) => `${x.nom} ${x.prenom} (${x.matricule})`} vide={vide} />
    </select>
  );
}

/** Rendu d'une liste de champs (fiches longues). */
type Champ = { k: string; l: string; t?: "date" | "num" | "check" | "area" | "select" | "selectNum"; o?: [string | number, string][]; aide?: string; large?: boolean };
function Champs({ obj, set, champs }: { obj: any; set: (o: any) => void; champs: Champ[] }) {
  const b = bind(obj, set);
  return (
    <div className="form-grille">
      {champs.map((c) => (
        <Field key={c.k} label={c.l} aide={c.aide} large={c.large || c.t === "area"}>
          {c.t === "date" ? <input {...b.date(c.k)} /> : c.t === "num" ? <input {...b.num(c.k)} /> : c.t === "check" ? <input {...b.check(c.k)} />
            : c.t === "area" ? <textarea rows={3} {...b.text(c.k)} />
            : c.t === "select" ? <select {...b.select(c.k, false)}>{c.o!.map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select>
            : c.t === "selectNum" ? <select {...b.select(c.k)}><option value="">—</option>{c.o!.map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select>
            : <input {...b.text(c.k)} />}
        </Field>
      ))}
    </div>
  );
}

// ====================================================================== Tableau de bord RH
export function TableauBordRh() {
  const [serviceId, setServiceId] = useState<number | null>(null);
  const { data, error } = useLoad<any>(`/rh/tableau-de-bord${qs({ serviceId })}`, [serviceId]);
  const d = data;
  return (
    <>
      <PageHeader titre="Ressources humaines">
        <ChoixService value={serviceId} onChange={setServiceId} />
        <Link className="btn" to="/rh/presence/jour">Présence du jour</Link>
        <Link className="btn primaire d-creer" to="/rh/employes/nouveau">+ Employé</Link>
      </PageHeader>
      <Erreur msg={error} />
      {d && <>
        <div className="kpis">
          <div className="kpi"><span>Effectif</span><b>{d.effectif}</b><small className="aide"> {d.hommes} H · {d.femmes} F{d.suspendus ? ` · ${d.suspendus} suspendu(s)` : ""}</small></div>
          <Link className="kpi clic" to="/rh/presence/jour"><span>Présents aujourd'hui</span><b>{d.aujourdhui.presents} / {d.aujourdhui.prevus}</b></Link>
          <Link className={`kpi clic${d.aujourdhui.absents ? " alerte-kpi" : ""}`} to="/rh/presence/jour?statut=Absent"><span>Absents</span><b>{d.aujourdhui.absents}</b></Link>
          <Link className="kpi clic" to="/rh/presence/jour?statut=Retard"><span>Retards</span><b>{d.aujourdhui.retards}</b></Link>
          <div className="kpi"><span>En congé / absence autorisée</span><b>{d.aujourdhui.conges}</b></div>
          <Link className={`kpi clic${d.aujourdhui.incomplets ? " alerte-kpi" : ""}`} to="/rh/presence/jour?statut=Incomplet"><span>Pointages incomplets</span><b>{d.aujourdhui.incomplets}</b></Link>
        </div>
        <div className="kpis petit">
          <div className="kpi"><span>Taux de présence du mois</span><b>{d.mois.tauxPresence} %</b></div>
          <div className="kpi"><span>Absentéisme du mois</span><b>{d.mois.tauxAbsenteisme} %</b></div>
          <div className="kpi"><span>Retards du mois</span><b>{d.mois.retards} · {duree(d.mois.minutesRetard)}</b></div>
          <div className="kpi"><span>Heures supplémentaires du mois</span><b>{duree(d.mois.minutesSup)}</b></div>
          <div className="kpi"><span>Âge moyen · ancienneté moyenne</span><b>{d.ageMoyen} · {d.ancienneteMoyenne} ans</b></div>
          <div className="kpi"><span>Entrées · sorties du mois</span><b>{d.entrees} · {d.sorties}</b></div>
          <Link className={`kpi clic${d.demandesEnAttente ? " alerte-kpi" : ""}`} to="/rh/conges?statut=Demandee"><span>Demandes de congé en attente</span><b>{d.demandesEnAttente}</b></Link>
          <Link className={`kpi clic${d.pointagesNonReconnus ? " alerte-kpi" : ""}`} to="/rh/presence/pointages?nonReconnus=1"><span>Pointages non reconnus</span><b>{d.pointagesNonReconnus}</b></Link>
        </div>
        <div className="grille2">
          <div className="carte">
            <h2>Alertes</h2>
            <table className="table">
              <tbody>
                {d.alertes.map((a: any, i: number) => (
                  <tr key={i}>
                    <td className={a.grave ? "rouge" : ""}>{a.type}</td>
                    <td><Link to={`/rh/employes/${a.employeId}`}>{a.employe}</Link></td>
                    <td>{a.contratId ? <Link to={`/rh/contrats?id=${a.contratId}`}>{a.numero}</Link> : ""}</td>
                    <td>{date(a.date)}</td>
                  </tr>
                ))}
                {d.alertes.length === 0 && <tr><td className="vide">Aucune alerte.</td></tr>}
              </tbody>
            </table>
          </div>
          <div>
            <div className="carte">
              <h2>Effectif par service</h2>
              {d.parService.map((s: any) => (
                <div key={s.service} className="ligne-barre"><span>{s.service}</span><div className="barre-charge"><div style={{ width: `${(s.nb / Math.max(1, d.effectif)) * 100}%` }} /></div><b>{s.nb}</b></div>
              ))}
            </div>
            <div className="carte">
              <h2>Contrats en vigueur</h2>
              {d.parContrat.map((c: any) => (
                <div key={c.type} className="ligne-barre"><span>{TYPES_CONTRAT[c.type]}</span><div className="barre-charge"><div style={{ width: `${(c.nb / Math.max(1, d.effectif)) * 100}%` }} /></div><b>{c.nb}</b></div>
              ))}
              {d.parContrat.length === 0 && <div className="aide">Aucun contrat actif.</div>}
            </div>
            <div className="carte">
              <h2>Pointeuses</h2>
              {d.pointeuses.map((p: any) => {
                const recent = p.dernierContact && Date.now() - new Date(p.dernierContact).getTime() < 15 * 60000;
                return <div key={p.id} className="ligne-barre"><span>{p.libelle}</span><span className={recent ? "vert" : "aide"}>{p.dernierContact ? `${recent ? "● en ligne" : "dernier contact"} ${new Date(p.dernierContact).toLocaleString(locale)}` : "jamais connectée"}</span></div>;
              })}
              {d.pointeuses.length === 0 && <Link to="/rh/presence/pointeuses">Configurer une pointeuse</Link>}
            </div>
          </div>
        </div>
      </>}
    </>
  );
}

// ====================================================================== Employés
export function Employes() {
  const [f, setF] = useFiltres();
  const { data, error } = useLoad<any[]>(`/rh/employes${qs(parametres(f))}`);
  const nav = useNavigate();
  const ref = useRefRh();
  const champs: ChampFiltre[] = [
    { type: "texte", cle: "matricule", label: "Matricule" },
    { type: "texte", cle: "q", label: "Recherche", placeholder: "Nom, n° national, code pointeuse, téléphone…", large: true },
    { type: "select", cle: "serviceId", label: "Service", tous: "Tous les services", options: ref.services.map((x: any) => [String(x.id), x.libelle] as [string, string]) },
    { type: "select", cle: "fonctionId", label: "Fonction", tous: "Toutes les fonctions", options: ref.fonctions.map((x: any) => [String(x.id), x.libelle] as [string, string]) },
    { type: "select", cle: "statut", label: "Statut", tous: "Actifs et suspendus", options: Object.entries(STATUTS_EMPLOYE) as [string, string][] },
    { type: "select", cle: "typeContrat", label: "Contrat", tous: "Tous contrats", options: Object.entries(TYPES_CONTRAT) as [string, string][] },
    { type: "dates", du: "embaucheDu", au: "embaucheAu", label: "Embauche" },
    { type: "dates", du: "finContratDu", au: "finContratAu", label: "Fin de contrat" },
    { type: "select", cle: "sexe", label: "Sexe", tous: "Tous", options: [["Homme", "Homme"], ["Femme", "Femme"]] },
    { type: "case", cle: "tous", label: "Inclure les sortis" },
    { type: "case", cle: "sansContrat", label: "Sans contrat actif" },
  ];
  const [choix, setChoix] = useState<Set<number>>(new Set());
  const [badges, setBadges] = useState(false);
  const imprimerBadges = (support: string) => {
    const ids = (choix.size ? [...choix] : (data ?? []).filter((e) => e.statut !== "Sorti").map((e) => e.id)).join(",");
    window.open(`/impression/badges?ids=${ids}&support=${support}`, "_blank");
    setBadges(false);
  };
  function exporter() {
    const l = data ?? [];
    const csv = ["Matricule;Nom;Prénom;N° national;Service;Fonction;Embauche;Statut;Contrat;Fin contrat;Code pointeuse;Téléphone;Email",
      ...l.map((e) => [e.matricule, e.nom, e.prenom, e.cin, e.service, e.fonction, e.dateEmbauche, STATUTS_EMPLOYE[e.statut], e.contrat ? TYPES_CONTRAT[e.contrat.type] : "",
        e.contrat?.dateFin ?? "", e.codePointeuse, e.telephone, e.email].map((x) => `"${String(x ?? "").replace(/"/g, '""')}"`).join(";"))].join("\r\n");
    telecharger("﻿" + csv, `employes-${today()}.csv`);
  }
  return (
    <>
      <PageHeader titre="Employés">
        <button className="btn" onClick={() => setBadges(true)}>Badges{choix.size ? ` (${choix.size})` : ""}</button>
        <button className="btn" onClick={exporter}>Exporter (CSV)</button>
        <Link className="btn primaire d-creer" to="/rh/employes/nouveau">+ Employé</Link>
      </PageHeader>
      <BarreFiltres champs={champs} f={f} setF={setF} />
      <Erreur msg={error} />
      <table className="table">
        <thead><tr><th style={{ width: 30 }}><input type="checkbox" checked={!!data?.length && data.every((e) => choix.has(e.id))}
          onChange={(x) => setChoix(new Set(x.target.checked ? (data ?? []).map((e) => e.id) : []))} /></th>
          <th>Matricule</th><th>Nom et prénom</th><th>Service</th><th>Fonction</th><th>Embauche</th><th>Contrat</th><th>Pointeuse</th><th>Téléphone</th><th>Statut</th></tr></thead>
        <tbody>
          {data?.map((e) => (
            <tr key={e.id} className="clic" onClick={() => nav(`/rh/employes/${e.id}`)}>
              <td onClick={(x) => x.stopPropagation()}><input type="checkbox" checked={choix.has(e.id)}
                onChange={(x) => { const s = new Set(choix); if (x.target.checked) s.add(e.id); else s.delete(e.id); setChoix(s); }} /></td>
              <td><Link to={`/rh/employes/${e.id}`}>{e.matricule}</Link></td>
              <td>{e.civilite} {e.nom} {e.prenom}</td>
              <td>{e.service}</td><td>{e.fonction}</td>
              <td>{date(e.dateEmbauche)}<div className="aide">{anciennete(e.dateEmbauche)}</div></td>
              <td>{e.contrat ? <>{TYPES_CONTRAT[e.contrat.type]}{e.contrat.dateFin && <div className="aide">jusqu'au {date(e.contrat.dateFin)}</div>}</> : <span className="aide">aucun</span>}</td>
              <td>{e.dispenseePointage ? <span className="aide">dispensé</span> : e.codePointeuse ?? <span className="rouge">—</span>}</td>
              <td>{e.telephone}</td>
              <td><Badge statut={e.statut} libelle={STATUTS_EMPLOYE[e.statut]} /></td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={10} className="vide">Aucun employé.</td></tr>}
        </tbody>
      </table>
      <div className="pagination">{data?.length ?? 0} employé(s)</div>
      {badges && (
        <Modal titre={`Imprimer les badges — ${choix.size || (data ?? []).filter((e) => e.statut !== "Sorti").length} employé(s)`} onClose={() => setBadges(false)}>
          <p className="aide">{choix.size ? "Employés cochés." : "Aucun employé coché : tous les employés affichés (hors sortis)."} Modèle : RH › Paramètres › Badge.</p>
          <div className="filtres">
            <button className="btn primaire" onClick={() => imprimerBadges("planche")}>Planche A4 (à découper)</button>
            <button className="btn" onClick={() => imprimerBadges("carte")}>Imprimante à cartes (CR80)</button>
          </div>
        </Modal>
      )}
    </>
  );
}

export function telecharger(contenu: string, nom: string, type = "text/csv;charset=utf-8") {
  const url = URL.createObjectURL(new Blob([contenu], { type }));
  const a = document.createElement("a"); a.href = url; a.download = nom; a.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

const VIDE_EMPLOYE = {
  matricule: "", civilite: "M.", nom: "", prenom: "", sexe: "Homme", nationalite: "Jordanienne", situationFamiliale: "Celibataire", enfantsACharge: 0,
  dateEmbauche: today(), statut: "Actif", modePaiementSalaire: "Virement", typeSalaire: "Mensuel", salaireBase: 0, tauxHoraire: 0, soldeCongesInitial: 0,
};

/** Fiche employé à onglets : identité, famille, coordonnées, emploi, paie et social, pointage, contrats, congés, documents. */
export function FicheEmploye() {
  const { id } = useParams();
  const nouveau = !id || id === "nouveau";
  const nav = useNavigate();
  const listes = useListes();
  const { services, fonctions } = useRefRh();
  const plannings = useLoad<any[]>("/rh/planning/types").data ?? [];
  const tousEmp = useLoad<any[]>("/rh/employes").data ?? [];
  const { data, reload, error } = useLoad<any>(nouveau ? null : `/rh/employes/${id}`, [id]);
  const [e, setE] = useState<any>(VIDE_EMPLOYE);
  const [onglet, setOnglet] = useState("identite");
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);
  const [contrat, setContrat] = useState<any>(null);
  const [sortie, setSortie] = useState<any>(null);
  const [ayant, setAyant] = useState<any>(null);
  useEffect(() => { if (data) setE(data.employe); }, [data]);
  // Nouvel employé : planning fixe par défaut = premier planning type actif
  useEffect(() => { if (nouveau && e.planningTypeId == null && plannings.length) setE((x: any) => ({ ...x, planningTypeId: plannings.find((p) => p.actif)?.id ?? null })); }, [nouveau, plannings.length]);
  useEffect(() => { if (nouveau) { setE(VIDE_EMPLOYE); api.get("/rh/employes/nouveau-matricule").then((r) => setE((x: any) => ({ ...x, matricule: r.matricule }))).catch(() => {}); } }, [nouveau]);

  async function enregistrer() {
    setOk(null);
    const r = await action(() => (nouveau ? api.post("/rh/employes", e) : api.put(`/rh/employes/${id}`, e)), setErr);
    if (r) { if (nouveau) nav(`/rh/employes/${r.id}`, { replace: true }); else { reload(); setOk("Fiche enregistrée."); } }
  }
  function photo(f?: File) {
    if (!f) return;
    if (f.size > 1_500_000) { setErr("Photo trop volumineuse (1,5 Mo maximum)."); return; }
    const r = new FileReader(); r.onload = () => setE({ ...e, photoBase64: r.result }); r.readAsDataURL(f);
  }
  const svc: [number, string][] = services.map((s) => [s.id, s.libelle]);
  const fct: [number, string][] = fonctions.map((s) => [s.id, s.libelle]);
  const onglets: [string, string][] = [["identite", "Identité"], ["famille", "Famille"], ["contact", "Coordonnées"], ["emploi", "Emploi"], ["paie", "Paie & social"],
    ["profil", "Formation & santé"], ["pointage", "Planning & pointage"]];
  if (!nouveau) onglets.push(["contrats", `Contrats (${data?.contrats?.length ?? 0})`], ["conges", "Congés"], ["presence", "Présence"],
    ...(listes?.parametres.paieActive ? [["bulletins", "Paie"] as [string, string]] : []), ["discipline", "Discipline"], ["documents", "Documents"], ["espace", "Espace employé"]);
  const champs: Record<string, Champ[]> = {
    identite: [
      { k: "matricule", l: "Matricule", aide: "Proposé automatiquement (préfixe dans les paramètres RH)" },
      { k: "civilite", l: "Civilité", t: "select", o: [["M.", "M."], ["Mme", "Mme"], ["Mlle", "Mlle"]] },
      { k: "nom", l: "Nom" }, { k: "prenom", l: "Prénom" }, { k: "nomArabe", l: "Nom et prénom en arabe" },
      { k: "sexe", l: "Sexe", t: "select", o: [["Homme", "Homme"], ["Femme", "Femme"]] },
      { k: "dateNaissance", l: "Date de naissance", t: "date" }, { k: "lieuNaissance", l: "Lieu de naissance" }, { k: "nationalite", l: "Nationalité" },
      { k: "cin", l: "Numéro national (NIN)", aide: "10 chiffres (carte d'identité jordanienne) ; non-Jordanien : n° personnel" }, { k: "cinDelivreLe", l: "Carte délivrée le", t: "date" }, { k: "cinDelivreA", l: "Carte délivrée à" },
      { k: "passeport", l: "N° passeport" }, { k: "carteSejour", l: "Carte de séjour (étrangers)" }, { k: "carteSejourFin", l: "Carte de séjour valable jusqu'au", t: "date" },
    ],
    famille: [
      { k: "situationFamiliale", l: "Situation familiale", t: "select", o: Object.entries(SITUATIONS) },
      { k: "enfantsACharge", l: "Enfants à charge", t: "num" }, { k: "chefDeFamille", l: "Personnes à charge (exonération fiscale)", t: "check" },
      { k: "nomConjoint", l: "Nom du conjoint" }, { k: "conjointSalarie", l: "Conjoint salarié (sinon à charge)", t: "check" },
      { k: "exonerationsSupplementaires", l: "Exonérations sur justificatifs (JOD / an)", t: "num", aide: "Santé, études, loyer, intérêts du logement : 3 000 au plus" },
    ],
    contact: [
      { k: "adresse", l: "Adresse", large: true }, { k: "ville", l: "Ville" }, { k: "codePostal", l: "Code postal" }, { k: "gouvernorat", l: "Gouvernorat", t: "select", o: [["", "—"], ...GOUVERNORATS.map(([c, n, a]) => [n, `${n} — ${a} (${c})`] as [string, string])] },
      { k: "telephone", l: "Téléphone personnel" }, { k: "telephonePro", l: "Téléphone professionnel" }, { k: "email", l: "Email personnel" }, { k: "emailPro", l: "Email professionnel" },
      { k: "urgenceNom", l: "Personne à prévenir" }, { k: "urgenceLien", l: "Lien (conjoint, parent…)" }, { k: "urgenceTelephone", l: "Téléphone d'urgence" },
    ],
    emploi: [
      { k: "dateEmbauche", l: "Date d'embauche", t: "date" }, { k: "dateAnciennete", l: "Date d'ancienneté (si différente)", t: "date" },
      { k: "serviceId", l: "Service / département", t: "selectNum", o: svc }, { k: "fonctionId", l: "Fonction / poste", t: "selectNum", o: fct },
      { k: "responsableId", l: "Responsable hiérarchique", t: "selectNum", o: tousEmp.filter((x) => String(x.id) !== id).map((x) => [x.id, `${x.nom} ${x.prenom}`]) },
      { k: "categorie", l: "Catégorie professionnelle", aide: "Selon la convention collective (ex. agent d'exécution, maîtrise, cadre)" },
      { k: "echelon", l: "Échelon" }, { k: "qualification", l: "Qualification" }, { k: "lieuTravail", l: "Lieu de travail / site" },
    ],
    paie: [
      { k: "numeroCnss", l: "N° d'assuré à la sécurité sociale (SSC)" }, { k: "dateAffiliationCnss", l: "Date d'affiliation SSC", t: "date" },
      ...(nouveau ? [
        { k: "typeSalaire", l: "Type de rémunération", t: "select", o: TYPES_SALAIRE },
        { k: "salaireBase", l: "Salaire de base", t: "num" }, { k: "tauxHoraire", l: "Taux horaire", t: "num" }] as Champ[] : []),
      { k: "modePaiementSalaire", l: "Mode de paiement du salaire", t: "select", o: [["Virement", "Virement"], ["Cheque", "Chèque"], ["Especes", "Espèces"], ["Mandat", "Mandat"]] },
      { k: "banqueId", l: "Banque", t: "selectNum", o: (listes?.banques ?? []).map((x: any) => [x.id, x.nom]) }, { k: "rib", l: "IBAN / n° de compte" },
    ],
    profil: [
      { k: "niveauEtude", l: "Niveau d'études", t: "select", o: [["", "—"], ["Primaire", "Primaire"], ["Secondaire", "Secondaire"], ["Baccalaureat", "Baccalauréat"], ["BTS", "BTS / BTP"], ["Licence", "Licence"], ["Master", "Master / ingénieur"], ["Doctorat", "Doctorat"]] },
      { k: "diplome", l: "Diplôme" }, { k: "specialite", l: "Spécialité" }, { k: "langues", l: "Langues" }, { k: "permisConduire", l: "Permis de conduire (catégories)" },
      { k: "groupeSanguin", l: "Groupe sanguin", t: "select", o: [["", "—"], ...["A+", "A-", "B+", "B-", "AB+", "AB-", "O+", "O-"].map((x) => [x, x] as [string, string])] },
      { k: "taille", l: "Tailles (tenue, chaussures)" }, { k: "handicap", l: "Travailleur handicapé", t: "check" },
      { k: "visiteMedicaleLe", l: "Dernière visite médicale", t: "date" }, { k: "visiteMedicaleProchaine", l: "Prochaine visite médicale", t: "date" },
      { k: "notes", l: "Notes", t: "area" },
    ],
    pointage: [
      { k: "planningTypeId", l: "Planning fixe (planning type)", t: "selectNum", o: plannings.filter((p) => p.actif).map((p) => [p.id, `${p.code} — ${p.libelle}`]),
        aide: "Le planning dynamique (affectations datées) prime sur le planning fixe" },
      { k: "codePointeuse", l: "Code pointeuse (n° utilisateur / PIN)", aide: "Identifiant de l'employé sur les pointeuses" },
      { k: "carteRfid", l: "N° de badge / carte RFID" },
      { k: "dispenseePointage", l: "Dispensé de pointage (cadre, mission permanente…)", t: "check" },
      { k: "soldeCongesInitial", l: "Solde de congés initial (jours)", t: "num" }, { k: "soldeCongesAu", l: "Solde initial arrêté au", t: "date", aide: "Par défaut : date d'embauche" },
    ],
  };
  return (
    <>
      <PageHeader titre={nouveau ? "Nouvel employé" : <>{e.civilite} {e.prenom} {e.nom} <span className="aide">{e.matricule}</span> <Badge statut={e.statut} libelle={STATUTS_EMPLOYE[e.statut]} /></>}>
        <Link className="btn" to="/rh/employes">← Employés</Link>
        {!nouveau && <a className="btn" href={`/impression/badges?ids=${id}&support=carte`} target="_blank" rel="noreferrer">Badge</a>}
        {!nouveau && e.statut !== "Sorti" && <button className="btn d-modifier" onClick={() => setSortie({ date: today(), motif: "" })}>Sortie</button>}
        {!nouveau && e.statut === "Actif" && <button className="btn d-modifier" onClick={() => action(() => api.post(`/rh/employes/${id}/statut?statut=Suspendu`), setErr, "Suspendre l'employé ?").then((r) => r && reload())}>Suspendre</button>}
        {!nouveau && e.statut !== "Actif" && <button className="btn d-modifier" onClick={() => action(() => api.post(`/rh/employes/${id}/statut?statut=Actif`), setErr, "Réintégrer l'employé (statut actif) ?").then((r) => r && reload())}>Réintégrer</button>}
        {!nouveau && <button className="btn d-supprimer" onClick={() => action(() => api.del(`/rh/employes/${id}`), setErr, "Supprimer définitivement cet employé ?").then(() => nav("/rh/employes"))}>Supprimer</button>}
        <button className="btn primaire d-modifier" onClick={enregistrer}>Enregistrer</button>
      </PageHeader>
      <Erreur msg={err ?? error} />
      {ok && <Info>{ok}</Info>}
      <div className="fiche-employe">
        <div className="photo-employe">
          {e.photoBase64 ? <img src={e.photoBase64} alt="" /> : <div className="photo-vide">{(e.prenom?.[0] ?? "") + (e.nom?.[0] ?? "")}</div>}
          <label className="btn petit">Photo<input type="file" accept="image/*" hidden onChange={(x) => photo(x.target.files?.[0])} /></label>
          {e.photoBase64 && <button className="btn petit lien" onClick={() => setE({ ...e, photoBase64: null })}>Retirer</button>}
          {!nouveau && <div className="aide">
            {data?.employe?.service?.libelle}<br />{data?.employe?.fonction?.libelle}<br />
            Ancienneté : {anciennete(e.dateAnciennete ?? e.dateEmbauche)}
            {data?.solde && <><br />Congés : <b>{Number(data.solde.solde).toFixed(1)} j</b></>}
            {data?.responsable && <><br />Responsable : {data.responsable}</>}
          </div>}
        </div>
        <div style={{ flex: 1, minWidth: 0 }}>
          <div className="onglets">{onglets.map(([k, l]) => <button key={k} className={onglet === k ? "actif" : ""} onClick={() => setOnglet(k)}>{l}</button>)}</div>
          {champs[onglet] && <Champs obj={e} set={setE} champs={champs[onglet]} />}
          {onglet === "famille" && !nouveau && (
            <div className="carte" style={{ marginTop: 14 }}>
              <h2>Ayants droit (conjoint, enfants)<button className="btn petit d-modifier" style={{ marginInlineStart: 10 }} onClick={() => setAyant({ lien: "Enfant", nom: "", aCharge: true })}>+ Ajouter</button></h2>
              <table className="table">
                <thead><tr><th>Lien</th><th>Nom</th><th>Naissance</th><th>Scolarisé</th><th>Handicapé</th><th>À charge</th><th></th></tr></thead>
                <tbody>
                  {data?.ayants.map((a: any) => (
                    <tr key={a.id} className="clic" onClick={() => setAyant(a)}><td>{a.lien}</td><td>{a.nom}</td><td>{date(a.dateNaissance)}</td><td>{a.scolarise ? "✓" : ""}</td><td>{a.handicape ? "✓" : ""}</td><td>{a.aCharge ? "✓" : ""}</td>
                      <td><button className="btn petit lien d-supprimer" onClick={(x) => { x.stopPropagation(); action(() => api.del(`/rh/ayants/${a.id}`), setErr, "Supprimer ?").then(reload); }}>✕</button></td></tr>
                  ))}
                  {data?.ayants.length === 0 && <tr><td colSpan={7} className="vide">Aucun ayant droit.</td></tr>}
                </tbody>
              </table>
            </div>
          )}
          {onglet === "pointage" && !nouveau && <PlanningEmploye employeId={Number(id)} />}
          {onglet === "paie" && !nouveau && <SalairesEmploye employeId={Number(id)} onChange={reload} />}
          {onglet === "contrats" && (
            <>
              <div className="filtres"><button className="btn primaire d-modifier" onClick={() => setContrat({ employeId: Number(id), type: "Cdi", dateDebut: e.dateEmbauche, salaireBase: e.salaireBase, heuresHebdomadaires: 48, serviceId: e.serviceId, fonctionId: e.fonctionId, categorie: e.categorie, echelon: e.echelon, lieuTravail: e.lieuTravail, preavisJours: 30 })}>+ Contrat</button></div>
              <TableContrats lignes={data?.contrats ?? []} onOuvrir={(c) => setContrat(c)} />
            </>
          )}
          {onglet === "conges" && <CongesEmploye employeId={Number(id)} solde={data?.solde} />}
          {onglet === "presence" && <PresenceEmploye employeId={Number(id)} />}
          {onglet === "bulletins" && <PaieEmploye employeId={Number(id)} />}
          {onglet === "discipline" && <Sanctions employeId={Number(id)} />}
          {onglet === "espace" && <AccesEspaceEmploye employeId={Number(id)} />}
          {onglet === "documents" && (
            <>
              <div className="filtres">
                <a className="btn" href={`/impression/rh/attestation/${id}`} target="_blank" rel="noreferrer">Attestation de travail</a>
                <a className="btn" href={`/impression/rh/salaire/${id}`} target="_blank" rel="noreferrer">Attestation de salaire</a>
                <a className="btn" href={`/impression/rh/certificat/${id}`} target="_blank" rel="noreferrer">Certificat de travail</a>
                <a className="btn" href={`/impression/rh/fiche/${id}`} target="_blank" rel="noreferrer">Fiche individuelle</a>
                <DocumentsWord types={["Attestation", "AttestationSalaire", "Certificat", "FicheIndividuelle", "Contrat", "Autre"]} chemin={`employe/${id}`} />
              </div>
              <PiecesJointes entite="Employe" id={Number(id)} />
              <div className="aide">CIN, diplômes, certificats médicaux, RIB, photos d'identité… (PDF ou images, 10 Mo par fichier).</div>
            </>
          )}
        </div>
      </div>
      {contrat && <ContratModal contrat={contrat} onClose={() => setContrat(null)} onOk={() => { setContrat(null); reload(); }} />}
      {sortie && (
        <Modal titre="Sortie de l'employé" onClose={() => setSortie(null)}>
          <Info>Le contrat en vigueur est clos à cette date ; l'historique (pointages, présence, contrats) est conservé.</Info>
          <div className="form-grille">
            <Field label="Date de sortie"><input {...bind(sortie, setSortie).date("date")} /></Field>
            <Field label="Motif" large><select {...bind(sortie, setSortie).text("motif")}><option value="">—</option>
              {["Démission", "Fin de contrat", "Licenciement", "Licenciement économique", "Rupture de la période d'essai", "Retraite", "Abandon de poste", "Décès", "Mutation", "Accord amiable"].map((m) => <option key={m}>{m}</option>)}</select></Field>
          </div>
          <div className="modal-actions"><button className="btn primaire" onClick={() => action(() => api.post(`/rh/employes/${id}/sortie`, sortie), setErr).then((r) => { if (r) { setSortie(null); reload(); } })}>Enregistrer la sortie</button></div>
        </Modal>
      )}
      {ayant && (
        <Modal titre="Ayant droit" onClose={() => setAyant(null)}>
          <Champs obj={ayant} set={setAyant} champs={[
            { k: "lien", l: "Lien", t: "select", o: [["Conjoint", "Conjoint"], ["Enfant", "Enfant"], ["Parent", "Parent"], ["Autre", "Autre"]] }, { k: "nom", l: "Nom et prénom" },
            { k: "dateNaissance", l: "Date de naissance", t: "date" }, { k: "scolarise", l: "Scolarisé / étudiant", t: "check" }, { k: "handicape", l: "Handicapé", t: "check" }, { k: "aCharge", l: "À charge", t: "check" }]} />
          <div className="modal-actions"><button className="btn primaire" onClick={() => action(() => (ayant.id ? api.put(`/rh/ayants/${ayant.id}`, ayant) : api.post(`/rh/employes/${id}/ayants`, ayant)), setErr).then((r) => { if (r) { setAyant(null); reload(); } })}>Enregistrer</button></div>
        </Modal>
      )}
    </>
  );
}

/** Salaire en vigueur, changement daté (avec recalcul des bulletins et rappel) et historique des salaires. */
function SalairesEmploye({ employeId, onChange }: { employeId: number; onChange: () => void }) {
  const { data, reload } = useLoad<any[]>(`/rh/employes/${employeId}/salaires`, [employeId]);
  const listes = useListes();
  const [c, setC] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const actuel = data?.find((h) => h.dateEffet <= today()) ?? data?.[data.length - 1];
  const libType = (t: string) => TYPES_SALAIRE.find((x) => x[0] === t)?.[1] ?? t;
  const debutMois = today().slice(0, 8) + "01";
  async function enregistrer() {
    setMsg(null);
    const { id, ...saisie } = c;
    const r = await action(() => id ? api.put<any>(`/rh/salaires/${id}`, saisie) : api.post<any>(`/rh/employes/${employeId}/salaires`, saisie), setErr);
    if (!r) return;
    const p = r.paie;
    setMsg([id ? "Salaire modifié." : "Salaire enregistré.", p?.recalcules ? `${p.recalcules} bulletin(s) en brouillon recalculé(s).` : "", p?.message ?? ""].filter(Boolean).join(" "));
    setC(null); reload(); onChange();
  }
  return (
    <div className="carte" style={{ marginTop: 14 }}>
      <h2>Salaire{actuel && <> : {money(actuel.salaireBase)} <span className="aide">{libType(actuel.typeSalaire ?? "Mensuel")}{actuel.tauxHoraire ? ` · ${money(actuel.tauxHoraire)} / h` : ""} depuis le {date(actuel.dateEffet)}</span></>}
        <button className="btn petit primaire d-modifier" style={{ marginInlineStart: 10 }} onClick={() => setC({ salaireBase: actuel?.salaireBase ?? 0, typeSalaire: actuel?.typeSalaire ?? "Mensuel",
          tauxHoraire: actuel?.tauxHoraire ?? 0, dateEffet: debutMois, motif: "", rappel: true })}>Changer le salaire</button></h2>
      <Erreur msg={err} />
      {msg && <Info>{msg}</Info>}
      <table className="table">
        <thead><tr><th>Date d'effet</th><th>Type</th><th className="num">Salaire de base</th><th className="num">Taux horaire</th><th className="num">Variation</th><th>Motif</th><th>Saisi par</th><th></th></tr></thead>
        <tbody>
          {data?.map((h, i) => (
            <tr key={h.id || i} className={h === actuel ? "ligne-ciblee" : ""}>
              <td>{date(h.dateEffet)}{h.dateEffet > today() && <span className="aide"> (à venir)</span>}</td><td>{libType(h.typeSalaire ?? "Mensuel")}</td>
              <td className="num"><b>{money(h.salaireBase)}</b></td><td className="num">{h.tauxHoraire ? money(h.tauxHoraire) : ""}</td>
              <td className={`num${h.variation < 0 ? " rouge" : h.variation > 0 ? " vert" : ""}`}>{h.variation != null ? `${h.variation > 0 ? "+" : ""}${h.variation} %` : ""}</td>
              <td>{h.motif}</td><td className="aide">{h.utilisateur}{h.creeLe ? ` · ${new Date(h.creeLe).toLocaleDateString(locale)}` : ""}</td>
              <td className="actions-ligne">
                <button className="btn petit lien d-modifier" title="Modifier la date d'effet, le type ou le montant" onClick={() => { setErr(null); setC({ id: h.id || undefined, salaireBase: h.salaireBase ?? 0,
                  typeSalaire: h.typeSalaire ?? "Mensuel", tauxHoraire: h.tauxHoraire ?? 0, dateEffet: h.dateEffet, motif: h.id ? h.motif ?? "" : "", rappel: true }); }}>✎</button>
                {h.id > 0 && data.length > 1 && <button className="btn petit lien d-modifier" title="Supprimer cette ligne" onClick={() => action(() => api.del<any>(`/rh/salaires/${h.id}`), setErr,
                  `Supprimer le salaire du ${date(h.dateEffet)} ? Les bulletins en brouillon seront recalculés et l'écart des mois validés régularisé en rappel.`).then((r) => { if (r) { setMsg(r.paie?.message ?? "Ligne supprimée."); reload(); onChange(); } })}>✕</button>}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      <div className="aide">Chaque bulletin garde le salaire de son calcul ; la paie applique jour par jour le salaire en vigueur (deux lignes si le changement tombe en cours de mois).</div>
      {c && (
        <Modal titre={c.id ? "Modifier le salaire" : "Changer le salaire"} onClose={() => setC(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Type de rémunération"><select {...bind(c, setC).text("typeSalaire")}>{TYPES_SALAIRE.map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
            <Field label={c.typeSalaire === "Journalier" ? "Salaire journalier" : c.id ? "Salaire de base" : "Nouveau salaire de base"}><input {...bind(c, setC).num("salaireBase")} autoFocus /></Field>
            {c.typeSalaire === "Horaire" && <Field label="Taux horaire"><input {...bind(c, setC).num("tauxHoraire")} /></Field>}
            <Field label="Date d'effet" aide="Peut être passée (rétroactive) ou future"><input {...bind(c, setC).date("dateEffet")} /></Field>
            <Field label="Motif" large><input {...bind(c, setC).text("motif")} placeholder="Augmentation annuelle, promotion, accord salarial, avenant…" /></Field>
            {listes?.parametres.paieActive && <Field label="Verser la différence des mois déjà validés en rappel" large aide="Sur le prochain mois de paie ouvert ; les bulletins en brouillon sont recalculés dans tous les cas">
              <input {...bind(c, setC).check("rappel")} /></Field>}
          </div>
          {!c.id && actuel && c.salaireBase > 0 && actuel.salaireBase > 0 && <div className="aide">Variation : {((c.salaireBase - actuel.salaireBase) / actuel.salaireBase * 100).toFixed(2)} % ({money(c.salaireBase - actuel.salaireBase)})</div>}
          <div className="modal-actions"><button className="btn primaire" onClick={enregistrer}>Enregistrer</button></div>
        </Modal>
      )}
    </div>
  );
}

function PlanningEmploye({ employeId }: { employeId: number }) {
  const du = today(); const au = addDays(du, 13);
  const { data } = useLoad<any>(`/rh/planning/grille${qs({ du, au, q: "" })}`, [employeId]);
  const horaires = useLoad<any[]>("/rh/planning/horaires").data ?? [];
  const ligne = data?.employes.find((x: any) => x.id === employeId);
  if (!ligne) return null;
  return (
    <div className="carte" style={{ marginTop: 14 }}>
      <h2>Planning des deux prochaines semaines</h2>
      <div className="planning-mini">
        {data.jours.map((j: any, i: number) => {
          const c = ligne.cases[i]; const h = horaires.find((x) => x.id === c.horaireId);
          return <div key={j.date} title={h?.libelle ?? "Repos"} style={{ borderTopColor: c.absence ? c.absenceCouleur : h?.couleur ?? "#ccc" }}>
            <small>{new Date(j.date + "T00:00:00").toLocaleDateString(locale, { weekday: "short", day: "2-digit" })}</small>
            <b>{c.absence ?? (j.ferie ? "Férié" : h?.code ?? "—")}</b>{c.source === "dynamique" && <small>modifié</small>}</div>;
        })}
      </div>
      <Link to="/rh/presence/planning">Modifier dans le planning</Link>
    </div>
  );
}

function CongesEmploye({ employeId, solde }: { employeId: number; solde: any }) {
  const { data } = useLoad<any[]>(`/rh/absences${qs({ employeId })}`, [employeId]);
  return (
    <>
      {solde && <div className="kpis petit">
        <div className="kpi"><span>Solde initial (au {date(solde.depuis)})</span><b>{solde.initial}</b></div>
        <div className="kpi"><span>Acquis</span><b>{Number(solde.acquis).toFixed(2)}</b></div>
        <div className="kpi"><span>Pris</span><b>{solde.pris}</b></div>
        <div className="kpi"><span>Ajustements</span><b>{solde.ajustements}</b></div>
        <div className="kpi"><span>En attente</span><b>{solde.enAttente}</b></div>
        <div className="kpi"><span>Solde disponible</span><b>{Number(solde.solde).toFixed(2)} j</b></div>
      </div>}
      <div className="filtres"><Link className="btn primaire" to={`/rh/conges?nouveau=${employeId}`}>+ Demande de congé / absence</Link></div>
      <table className="table">
        <thead><tr><th>N°</th><th>Type</th><th>Du</th><th>Au</th><th className="num">Jours</th><th>Statut</th><th>Motif</th></tr></thead>
        <tbody>
          {data?.map((d) => <tr key={d.id}><td><Link to={`/rh/conges?id=${d.id}`}>{d.numero}</Link></td><td>{d.type}</td><td>{date(d.du)}{d.debutApresMidi ? " (après-midi)" : ""}</td>
            <td>{date(d.au)}{d.finMatin ? " (matin)" : ""}</td><td className="num">{d.nbJours}</td><td><Badge statut={d.statut} libelle={STATUTS_DEMANDE[d.statut]} /></td><td>{d.motif}</td></tr>)}
          {data?.length === 0 && <tr><td colSpan={7} className="vide">Aucune demande.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

function PresenceEmploye({ employeId }: { employeId: number }) {
  const n = new Date();
  const [m, setM] = useState({ annee: n.getFullYear(), mois: n.getMonth() + 1 });
  const du = `${m.annee}-${String(m.mois).padStart(2, "0")}-01`;
  const fin = new Date(m.annee, m.mois, 0).getDate();
  const au = `${m.annee}-${String(m.mois).padStart(2, "0")}-${fin}`;
  const { data } = useLoad<any>(`/rh/presence/journal${qs({ du, au, employeId })}`, [du, employeId]);
  const l = data?.lignes ?? [];
  return (
    <>
      <div className="filtres">
        <ChoixMois valeur={m} onChange={setM} />
        <Link to={`/rh/presence/jour?employeId=${employeId}&du=${du}&au=${au}`}>Ouvrir dans la présence</Link>
      </div>
      <div className="kpis petit">
        <div className="kpi"><span>Jours présents</span><b>{l.filter((x: any) => ["Present", "Retard", "Incomplet", "NonPlanifie"].includes(x.statut)).length}</b></div>
        <div className="kpi"><span>Absences</span><b>{l.filter((x: any) => x.statut === "Absent").length}</b></div>
        <div className="kpi"><span>Retards</span><b>{l.filter((x: any) => x.retardMin > 0).length} · {duree(l.reduce((s: number, x: any) => s + x.retardMin, 0))}</b></div>
        <div className="kpi"><span>Travaillé</span><b>{duree(l.reduce((s: number, x: any) => s + x.minutesTravaillees, 0))}</b></div>
        <div className="kpi"><span>Heures sup.</span><b>{duree(l.reduce((s: number, x: any) => s + x.heuresSupMin, 0))}</b></div>
      </div>
      <TablePresence lignes={l} avecDate />
    </>
  );
}

export function ChoixMois({ valeur, onChange }: { valeur: { annee: number; mois: number }; onChange: (v: { annee: number; mois: number }) => void }) {
  const decaler = (d: number) => { const x = new Date(valeur.annee, valeur.mois - 1 + d, 1); onChange({ annee: x.getFullYear(), mois: x.getMonth() + 1 }); };
  return (
    <span className="choix-mois">
      <button className="btn petit" onClick={() => decaler(-1)}>‹</button>
      <b>{new Date(valeur.annee, valeur.mois - 1, 1).toLocaleDateString(locale, { month: "long", year: "numeric" })}</b>
      <button className="btn petit" onClick={() => decaler(1)}>›</button>
    </span>
  );
}

/** Tableau de présence (journal du jour ou d'un employé). */
export function TablePresence({ lignes, avecDate, onClic, selection, onSelection }: { lignes: any[]; avecDate?: boolean; onClic?: (l: any) => void;
  selection?: Set<number>; onSelection?: (s: Set<number>) => void }) {
  return (
    <table className="table">
      <thead><tr>
        {onSelection && <th><input type="checkbox" checked={lignes.length > 0 && lignes.every((l) => selection?.has(l.id))} onChange={(e) => onSelection(new Set(e.target.checked ? lignes.map((l) => l.id) : []))} /></th>}
        {avecDate ? <th>Date</th> : <><th>Employé</th><th>Service</th></>}<th>Horaire</th><th>Entrée</th><th>Sortie</th><th className="num">Pointages</th>
        <th className="num">Travaillé</th><th className="num">Retard</th><th className="num">Départ anticipé</th><th className="num">Heures sup.</th><th>Statut</th><th>Validé</th></tr></thead>
      <tbody>
        {lignes.map((l) => (
          <tr key={l.id} className={onClic ? "clic" : ""} onClick={() => onClic?.(l)}>
            {onSelection && <td onClick={(e) => e.stopPropagation()}><input type="checkbox" checked={!!selection?.has(l.id)} onChange={(e) => { const s = new Set(selection); if (e.target.checked) s.add(l.id); else s.delete(l.id); onSelection(s); }} /></td>}
            {avecDate ? <td>{new Date(l.date + "T00:00:00").toLocaleDateString(locale, { weekday: "short", day: "2-digit", month: "2-digit" })}</td>
              : <><td><Link to={`/rh/employes/${l.employeId}`} onClick={(e) => e.stopPropagation()}>{l.nom}</Link> <span className="aide">{l.matricule}</span></td><td>{l.service}</td></>}
            <td>{l.horaire ? <span className="pastille" style={{ background: l.couleur }}>{l.horaire}</span> : <span className="aide">—</span>}
              {l.debutPrevu && <div className="aide">{hm(l.debutPrevu)} – {hm(l.finPrevue)}</div>}</td>
            <td>{hm(l.entree)}</td><td>{hm(l.sortie)}</td><td className="num">{l.nbPointages || ""}</td>
            <td className="num">{l.minutesTravaillees ? duree(l.minutesTravaillees) : ""}</td>
            <td className={`num${l.retardMin ? " rouge" : ""}`}>{l.retardMin ? duree(l.retardMin) : ""}</td>
            <td className={`num${l.departAnticipeMin ? " rouge" : ""}`}>{l.departAnticipeMin ? duree(l.departAnticipeMin) : ""}</td>
            <td className="num">{l.heuresSupMin ? duree(l.heuresSupMin) : ""}</td>
            <td><Badge statut={l.statut} libelle={STATUTS_PRESENCE[l.statut]} />{l.absence && <div className="aide">{l.absence}</div>}{l.corrige && <div className="aide" title={l.commentaire}>✎ corrigé</div>}</td>
            <td>{l.valide ? <span className="vert" title={`${l.validePar} — ${new Date(l.valideLe).toLocaleString(locale)}`}>✓</span> : ""}</td>
          </tr>
        ))}
        {lignes.length === 0 && <tr><td colSpan={13} className="vide">Aucune journée.</td></tr>}
      </tbody>
    </table>
  );
}

// ====================================================================== Contrats
function TableContrats({ lignes, onOuvrir, avecEmploye }: { lignes: any[]; onOuvrir: (c: any) => void; avecEmploye?: boolean }) {
  const auj = today();
  return (
    <table className="table">
      <thead><tr><th>N°</th>{avecEmploye && <th>Employé</th>}<th>Type</th><th>Début</th><th>Fin</th><th>Fin d'essai</th><th className="num">Salaire de base</th><th className="num">H/sem.</th><th>Statut</th></tr></thead>
      <tbody>
        {lignes.map((c) => (
          <tr key={c.id} className="clic" onClick={() => onOuvrir(c)}>
            <td>{c.numero}{c.avenant && <span className="aide"> avenant</span>}</td>
            {avecEmploye && <td><Link to={`/rh/employes/${c.employeId}`} onClick={(e) => e.stopPropagation()}>{c.employe}</Link> <span className="aide">{c.matricule}</span></td>}
            <td>{TYPES_CONTRAT[c.type]}</td><td>{date(c.dateDebut)}</td>
            <td className={c.statut === "Actif" && c.dateFin && c.dateFin < auj ? "rouge" : ""}>{date(c.dateFin)}{c.dateRupture && <div className="aide">rompu le {date(c.dateRupture)}</div>}</td>
            <td>{date(c.finPeriodeEssai)}</td><td className="num">{money(c.salaireBase)}</td><td className="num">{c.heuresHebdomadaires}</td>
            <td><Badge statut={c.statut} libelle={STATUTS_CONTRAT[c.statut]} /></td>
          </tr>
        ))}
        {lignes.length === 0 && <tr><td colSpan={9} className="vide">Aucun contrat.</td></tr>}
      </tbody>
    </table>
  );
}

export function Contrats() {
  const [f, setF] = useState<any>({ q: "", statut: "", type: "", echeance: false });
  const { data, error, reload } = useLoad<any[]>(`/rh/contrats${qs(f)}`, [f.q, f.statut, f.type, f.echeance]);
  const [ouvert, setOuvert] = useState<any>(null);
  const [nouveau, setNouveau] = useState<any>(null);
  const b = bind(f, setF);
  const cible = Number(new URLSearchParams(window.location.search).get("id")) || null;
  useEffect(() => { if (cible) api.get(`/rh/contrats/${cible}`).then((r) => setOuvert(r.contrat)).catch(() => {}); }, [cible]);
  return (
    <>
      <PageHeader titre="Contrats de travail">
        <button className="btn primaire d-creer" onClick={() => setNouveau({ type: "Cdi", heuresHebdomadaires: 48, preavisJours: 30, dateDebut: today() })}>+ Contrat</button>
      </PageHeader>
      <div className="filtres">
        <input placeholder="N°, employé, matricule…" {...b.text("q")} />
        <select {...b.text("type")}><option value="">Tous types</option>{Object.entries(TYPES_CONTRAT).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
        <select {...b.text("statut")}><option value="">Tous statuts</option>{Object.entries(STATUTS_CONTRAT).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
        <label><input {...b.check("echeance")} /> arrivant à échéance</label>
      </div>
      <Erreur msg={error} />
      <TableContrats lignes={data ?? []} onOuvrir={setOuvert} avecEmploye />
      {(ouvert || nouveau) && <ContratModal contrat={ouvert ?? nouveau} choisirEmploye={!!nouveau} onClose={() => { setOuvert(null); setNouveau(null); }}
        onOk={() => { setOuvert(null); setNouveau(null); reload(); }} />}
    </>
  );
}

/** Saisie d'un contrat (brouillon modifiable), activation, renouvellement, avenant, rupture, impression, pièces jointes. */
function ContratModal({ contrat, onClose, onOk, choisirEmploye }: { contrat: any; onClose: () => void; onOk: () => void; choisirEmploye?: boolean }) {
  const [c, setC] = useState<any>(contrat);
  const [err, setErr] = useState<string | null>(null);
  const [rupture, setRupture] = useState<any>(null);
  const { services, fonctions } = useRefRh();
  useEffect(() => { if (contrat.id) api.get(`/rh/contrats/${contrat.id}`).then((r) => r?.contrat && setC(r.contrat)).catch((e) => setErr(e.message)); }, [contrat.id]);
  const brouillon = !c.id || c.statut === "Brouillon";
  const b = bind(c, setC);
  const ro = !brouillon;
  async function enregistrer() {
    const r = await action(() => (c.id ? api.put(`/rh/contrats/${c.id}`, c) : api.post("/rh/contrats", c)), setErr);
    if (r) { if (!c.id) setC(r); else onOk(); return r; }
  }
  return (
    <Modal titre={c.id ? `Contrat ${c.numero} — ${STATUTS_CONTRAT[c.statut]}` : "Nouveau contrat"} onClose={onClose} large>
      <Erreur msg={err} />
      {ro && <Info>Contrat {STATUTS_CONTRAT[c.statut].toLowerCase()} : seuls la date de signature, la fin d'essai, la date de fin, le préavis et les notes se modifient ; un changement de poste ou de salaire passe par un avenant.</Info>}
      <div className="form-grille">
        {choisirEmploye && !c.id && <Field label="Employé"><ChoixEmploye value={c.employeId} onChange={(v) => setC({ ...c, employeId: v })} /></Field>}
        {c.employe && <Field label="Employé"><Link to={`/rh/employes/${c.employeId}`}>{c.employe.prenom} {c.employe.nom}</Link></Field>}
        <Field label="Type de contrat"><select disabled={ro} {...b.text("type")}>{Object.entries(TYPES_CONTRAT).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        <Field label="Date de début"><input disabled={ro} {...b.date("dateDebut")} /></Field>
        <Field label={CDD.includes(c.type) ? "Date de fin (obligatoire)" : "Date de fin"}><input disabled={ro && c.statut !== "Actif"} {...b.date("dateFin")} /></Field>
        <Field label="Fin de période d'essai"><input {...b.date("finPeriodeEssai")} /></Field>
        <Field label="Service"><select disabled={ro} {...b.select("serviceId")}><Options items={services} /></select></Field>
        <Field label="Fonction"><select disabled={ro} {...b.select("fonctionId")}><Options items={fonctions} /></select></Field>
        <Field label="Catégorie"><input disabled={ro} {...b.text("categorie")} /></Field>
        <Field label="Échelon"><input disabled={ro} {...b.text("echelon")} /></Field>
        <Field label="Salaire de base"><input disabled={ro} {...b.num("salaireBase")} /></Field>
        <Field label="Heures par semaine"><input disabled={ro} {...b.num("heuresHebdomadaires")} /></Field>
        <Field label="Lieu de travail"><input disabled={ro} {...b.text("lieuTravail")} /></Field>
        <Field label="Préavis (jours)"><input {...b.num("preavisJours")} /></Field>
        <Field label="Signé le"><input {...b.date("signeLe")} /></Field>
        <Field label="Avantages (primes, indemnités, véhicule…)" large><textarea disabled={ro} rows={2} {...b.text("avantages")} /></Field>
        <Field label="Clauses particulières (non-concurrence, mobilité, confidentialité…)" large><textarea disabled={ro} rows={3} {...b.text("clauses")} /></Field>
        <Field label="Notes" large><textarea rows={2} {...b.text("notes")} /></Field>
        {c.statut === "Resilie" && <Field label="Rupture" large><span>{date(c.dateRupture)} — {c.motifRupture}</span></Field>}
      </div>
      {c.id && <PiecesJointes entite="ContratTravail" id={c.id} />}
      <div className="modal-actions">
        {c.id && <a className="btn" href={`/impression/rh/contrat/${c.id}`} target="_blank" rel="noreferrer">Imprimer</a>}
        {c.id && <DocumentsWord types={["Contrat"]} chemin={`contrat/${c.id}`} />}
        {c.id && brouillon && <button className="btn d-supprimer" onClick={() => action(() => api.del(`/rh/contrats/${c.id}`), setErr, "Supprimer ce brouillon ?").then(onOk)}>Supprimer</button>}
        {c.statut === "Actif" && <button className="btn d-modifier" onClick={() => setRupture({ date: today(), motif: "", preavisJours: c.preavisJours, sortieEmploye: true })}>Rompre</button>}
        {c.statut === "Actif" && c.dateFin && <button className="btn d-modifier" onClick={() => action(() => api.post(`/rh/contrats/${c.id}/terminer`), setErr, "Marquer le contrat comme terminé (échu) ?").then((r) => r && onOk())}>Terminer</button>}
        {(c.statut === "Actif" || c.statut === "Termine") && <>
          <button className="btn d-modifier" onClick={() => action(() => api.post(`/rh/contrats/${c.id}/renouveler?avenant=true`), setErr).then((r) => r && setC(r))}>Avenant</button>
          <button className="btn d-modifier" onClick={() => action(() => api.post(`/rh/contrats/${c.id}/renouveler`), setErr).then((r) => r && setC(r))}>Renouveler</button>
        </>}
        <button className="btn d-modifier" onClick={enregistrer}>Enregistrer</button>
        {brouillon && <button className="btn primaire d-modifier" onClick={async () => {
          const r = c.id ? await action(() => api.put(`/rh/contrats/${c.id}`, c), setErr) : await action(() => api.post("/rh/contrats", c), setErr);
          if (!r) return;
          const a = await action(() => api.post(`/rh/contrats/${r.id}/activer`), setErr, "Activer ce contrat ? Le contrat précédent sera terminé (sauf avenant) et la fiche de l'employé mise à jour.");
          if (a) onOk();
        }}>Activer</button>}
      </div>
      {rupture && (
        <Modal titre="Rupture du contrat" onClose={() => setRupture(null)}>
          <div className="form-grille">
            <Field label="Date de rupture"><input {...bind(rupture, setRupture).date("date")} /></Field>
            <Field label="Préavis (jours)"><input {...bind(rupture, setRupture).num("preavisJours")} /></Field>
            <Field label="Motif" large><select {...bind(rupture, setRupture).text("motif")}><option value="">—</option>
              {["Démission", "Licenciement", "Licenciement économique", "Rupture de la période d'essai", "Accord amiable", "Faute grave", "Force majeure", "Retraite", "Décès"].map((m) => <option key={m}>{m}</option>)}</select></Field>
            <Field label="Enregistrer la sortie de l'employé"><input {...bind(rupture, setRupture).check("sortieEmploye")} /></Field>
          </div>
          <div className="modal-actions"><button className="btn primaire" onClick={() => action(() => api.post(`/rh/contrats/${c.id}/rompre`, rupture), setErr).then((r) => r && onOk())}>Confirmer la rupture</button></div>
        </Modal>
      )}
    </Modal>
  );
}

// ====================================================================== Paramètres RH (fiche employeur et référentiels)
export function ParametresRh() {
  const [onglet, setOnglet] = useState("employeur");
  const onglets: [string, string][] = [["employeur", "Fiche employeur"], ["regles", "Règles de présence et congés"], ["services", "Services"], ["fonctions", "Fonctions"], ["absences", "Types d'absence"], ["espace", "Espace employé"], ["badge", "Badge"], ["documents", "Modèles de documents"]];
  return (
    <>
      <PageHeader titre="Paramètres RH" />
      <div className="onglets">{onglets.map(([k, l]) => <button key={k} className={onglet === k ? "actif" : ""} onClick={() => setOnglet(k)}>{l}</button>)}</div>
      {(onglet === "employeur" || onglet === "regles") && <FicheEmployeur regles={onglet === "regles"} />}
      {(onglet === "espace" || onglet === "badge") && <ParamEspaceBadge key={onglet} onglet={onglet} />}
      {onglet === "documents" && <ModelesDocumentsRh />}
      {onglet === "services" && <Referentiel url="/rh/services" titre="Services / départements" champs={[{ k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "lieu", l: "Lieu / site" }, { k: "actif", l: "Actif", t: "check" }]}
        avecResponsable />}
      {onglet === "fonctions" && <Referentiel url="/rh/fonctions" titre="Fonctions / postes" champs={[{ k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "categorie", l: "Catégorie" }, { k: "description", l: "Description (fiche de poste)", t: "area" }, { k: "actif", l: "Actif", t: "check" }]} />}
      {onglet === "absences" && <Referentiel url="/rh/types-absence" titre="Types de congé et d'absence" champs={[{ k: "code", l: "Code" }, { k: "libelle", l: "Libellé" },
        { k: "decompteConges", l: "Décompté du solde de congés", t: "check" }, { k: "paye", l: "Payé", t: "check" }, { k: "commePresence", l: "Compté comme présence (mission, formation, télétravail)", t: "check" },
        { k: "justificatifRequis", l: "Justificatif requis", t: "check" }, { k: "couleur", l: "Couleur" }, { k: "actif", l: "Actif", t: "check" }]} />}
    </>
  );
}

function FicheEmployeur({ regles }: { regles: boolean }) {
  const { data, reload } = useLoad<any>("/rh/parametres");
  const [p, setP] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState(false);
  useEffect(() => { if (data) setP(data.parametres); }, [data]);
  if (!p) return null;
  const s = data.societe ?? {};
  const repos = String(p.joursRepos ?? "0").split(",").filter(Boolean);
  return (
    <>
      <Erreur msg={err} />
      {ok && <Info>Paramètres enregistrés.</Info>}
      {!regles ? <>
        <div className="carte">
          <h2>Société <Link className="aide" to="/parametrage/societe">(modifier dans Paramétrage › Société)</Link></h2>
          <div className="form-grille lecture">
            <Field label="Raison sociale"><span>{s.raisonSociale}</span></Field><Field label="Numéro fiscal (TIN)"><span>{s.matriculeFiscal}</span></Field>
            <Field label="Registre de commerce"><span>{s.registreCommerce}</span></Field><Field label="Adresse"><span>{s.adresse} {s.codePostal} {s.ville}</span></Field>
          </div>
        </div>
        <Champs obj={p} set={setP} champs={[
          { k: "numeroCnssEmployeur", l: "N° d'établissement à la sécurité sociale (SSC)" }, { k: "codeBureauCnss", l: "Agence SSC" },
          { k: "regimeCnss", l: "Régime de sécurité sociale", t: "select", o: [["Sécurité sociale (SSC) — loi n° 1 de 2014", "Sécurité sociale (SSC) — loi n° 1 de 2014"], ["Régime général (non agricole)", "Tunisie : régime général"], ["Autre", "Autre"]] },
          { k: "tauxAccidentTravail", l: "Taux complémentaire d'accident du travail (%)", t: "num", aide: "Le 2 % SSC est déjà compris dans la part employeur" }, { k: "conventionCollective", l: "Convention collective sectorielle" },
          { k: "secteurActivite", l: "Secteur d'activité", t: "select", o: [["", "—"], ...["Commerce", "Industrie", "Services", "BTP", "Hôtellerie et restauration", "Santé", "Agriculture", "Transport et logistique", "Enseignement", "Centre d'appels", "Sécurité et gardiennage", "Nettoyage", "Textile", "Agroalimentaire", "Administration", "Autre"].map((x) => [x, x] as [string, string])] },
          { k: "activite", l: "Activité principale" }, { k: "responsableRh", l: "Responsable RH / signataire" }, { k: "emailRh", l: "Email RH" },
          { k: "inspectionTravail", l: "Inspection du travail compétente" }, { k: "medecineTravail", l: "Médecine du travail" },
          { k: "caisseRetraiteComplementaire", l: "Retraite complémentaire" }, { k: "assuranceGroupe", l: "Assurance groupe (maladie)" },
          { k: "prefixeMatricule", l: "Préfixe des matricules", aide: "Matricules proposés : préfixe + numéro sur 4 chiffres" },
        ]} />
      </> : <>
        <h3>Durée du travail</h3>
        <Champs obj={p} set={setP} champs={[
          { k: "heuresHebdomadaires", l: "Heures par semaine", t: "num", aide: "48 h (régime général) ou 40 h selon la convention" }, { k: "heuresJour", l: "Heures par jour", t: "num" },
        ]} />
        <Field label="Jours de repos hebdomadaire" large>
          <div className="jours-repos">{[1, 2, 3, 4, 5, 6, 0].map((j) => (
            <label key={j}><input type="checkbox" checked={repos.includes(String(j))} onChange={(e) => setP({ ...p, joursRepos: (e.target.checked ? [...repos, String(j)] : repos.filter((x) => x !== String(j))).join(",") })} /> {nomJour(j)}</label>
          ))}</div>
        </Field>
        <h3>Pointage et présence</h3>
        <Champs obj={p} set={setP} champs={[
          { k: "toleranceRetardMin", l: "Tolérance de retard (min)", t: "num", aide: "En deçà, l'arrivée n'est pas un retard (surchargeable par horaire)" },
          { k: "toleranceDepartMin", l: "Tolérance de départ anticipé (min)", t: "num" },
          { k: "seuilHeuresSupMin", l: "Seuil des heures supplémentaires (min)", t: "num", aide: "Dépassement minimal pour compter des heures sup." },
          { k: "antiDoublonMin", l: "Anti-doublon (min)", t: "num", aide: "Badges répétés dans cet intervalle ignorés" },
        ]} />
        <h3>Congés</h3>
        <Champs obj={p} set={setP} champs={[
          { k: "congesParMois", l: "Jours de congé acquis par mois", t: "num", aide: "1 jour par mois de travail effectif (Code du travail), 1,5 pour certaines conventions" },
          { k: "congesMaxReport", l: "Report maximal d'une année sur l'autre (0 = illimité)", t: "num" },
          { k: "compterSamediConge", l: "Le samedi est décompté (jours ouvrables)", t: "check" },
          { k: "alerteContratJours", l: "Alerte d'échéance (jours avant fin de contrat, d'essai, de carte de séjour)", t: "num" },
        ]} />
      </>}
      <div className="filtres" style={{ marginTop: 14 }}><button className="btn primaire d-modifier" onClick={() => action(() => api.put("/rh/parametres", p), setErr).then((r) => { if (r) { setOk(true); reload(); } })}>Enregistrer</button></div>
    </>
  );
}

function Referentiel({ url, titre, champs, avecResponsable }: { url: string; titre: string; champs: Champ[]; avecResponsable?: boolean }) {
  const { data, reload } = useLoad<any[]>(url);
  const [x, setX] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const employes = useLoad<any[]>(avecResponsable ? "/rh/employes" : null).data ?? [];
  const c = avecResponsable ? [...champs, { k: "responsableId", l: "Responsable", t: "selectNum", o: employes.map((e) => [e.id, `${e.nom} ${e.prenom}`]) } as Champ] : champs;
  const cellule = (r: any, ch: Champ): ReactNode => ch.t === "check" ? (r[ch.k] ? "✓" : "") : ch.k === "couleur" ? <span className="pastille" style={{ background: r.couleur }}>{r.code}</span>
    : ch.t === "selectNum" ? ch.o?.find((o) => o[0] === r[ch.k])?.[1] : r[ch.k];
  return (
    <>
      <div className="filtres"><b>{titre}</b><button className="btn primaire d-creer" onClick={() => setX({ actif: true, paye: true, couleur: "#2f6f9f" })}>+ Ajouter</button></div>
      <Erreur msg={err} />
      <table className="table">
        <thead><tr>{c.filter((ch) => ch.t !== "area").map((ch) => <th key={ch.k}>{ch.l}</th>)}<th></th></tr></thead>
        <tbody>
          {data?.map((r) => (
            <tr key={r.id} className="clic" onClick={() => setX(r)}>
              {c.filter((ch) => ch.t !== "area").map((ch) => <td key={ch.k}>{cellule(r, ch)}</td>)}
              <td><button className="btn petit lien d-supprimer" onClick={(e) => { e.stopPropagation(); action(() => api.del(`${url}/${r.id}`), setErr, "Supprimer ?").then(reload); }}>✕</button></td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={c.length + 1} className="vide">Aucun élément.</td></tr>}
        </tbody>
      </table>
      {x && (
        <Modal titre={titre} onClose={() => setX(null)}>
          <Erreur msg={err} />
          <Champs obj={x} set={setX} champs={c} />
          <div className="modal-actions"><button className="btn primaire" onClick={() => action(() => (x.id ? api.put(`${url}/${x.id}`, x) : api.post(url, x)), setErr).then((r) => { if (r) { setX(null); reload(); } })}>Enregistrer</button></div>
        </Modal>
      )}
    </>
  );
}
