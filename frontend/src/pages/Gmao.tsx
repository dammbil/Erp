import { useMemo, useState } from "react";
import { Link, NavLink, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import { addDays, date, money, qte, today } from "../format";
import { usePeut } from "../App";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, action, useLoad } from "../ui";
import ArticlePicker from "../components/ArticlePicker";
import ChoixStock from "../components/ChoixStock";
import TierPicker from "../components/TierPicker";
import PiecesJointes from "../components/PiecesJointes";
import { ConnexionsEquipement } from "./GmaoSupervision";
import { ImmoEquipement, ImmoOrdreAmelioratif } from "./Immobilisations";
import { ParcEquipement } from "./Parc";
import "./gmao.css";
import ExcelListe from "../components/ExcelListe";
import { locale } from "../i18n";

/*
 * GMAO — maintenance des équipements selon EN 13306 (types de maintenance), ISO 14224 (codes de défaillance),
 * EN 15341 (indicateurs) et ISO 55000 (cycle de vie : acquisition → exploitation → réforme).
 */

export const STATUTS_EQ: Record<string, string> = { EnService: "En service", EnPanne: "En panne", EnMaintenance: "En maintenance", Arrete: "À l'arrêt", Reforme: "Réformé" };
export const TYPES_MAINT: Record<string, string> = {
  PreventiveSystematique: "Préventive systématique", PreventiveConditionnelle: "Préventive conditionnelle", CorrectivePalliative: "Corrective palliative",
  CorrectiveCurative: "Corrective curative", Ameliorative: "Améliorative", Reglementaire: "Contrôle réglementaire",
};
export const PRIORITES: Record<string, string> = { Urgente: "Urgente", Haute: "Haute", Normale: "Normale", Basse: "Basse" };
export const STATUTS_OT: Record<string, string> = {
  Brouillon: "Brouillon", Planifie: "Planifié", EnCours: "En cours", AttentePieces: "Attente pièces", Termine: "Terminé", Cloture: "Clôturé", Annule: "Annulé",
};
export const STATUTS_DI: Record<string, string> = { Nouvelle: "Nouvelle", Acceptee: "Acceptée", Rejetee: "Rejetée", Annulee: "Annulée" };
const PERIODICITES: Record<string, string> = { Jours: "Jours", Semaines: "Semaines", Mois: "Mois", Annees: "Années", Compteur: "Compteur (usage)" };
const TYPES_CODE: Record<string, string> = { Mode: "Mode de défaillance", Cause: "Cause", Mecanisme: "Mécanisme", Action: "Action corrective" };
const CRITICITES: Record<string, string> = { A: "A — critique", B: "B — importante", C: "C — faible" };
const BADGE: Record<string, string> = {
  EnService: "Termine", EnPanne: "Annule", EnMaintenance: "EnCours", Arrete: "Brouillon", Reforme: "Cloture",
  Planifie: "Confirme", AttentePieces: "PayePartiel", Nouvelle: "EnCours", Rejetee: "Refusee",
  Urgente: "Annule", Haute: "PayePartiel", Normale: "Valide", Basse: "Brouillon",
};
const badge = (s: string, libelles: Record<string, string>) => <Badge statut={BADGE[s] ?? s} libelle={libelles[s] ?? s} />;
const heures = (h?: number | null) => (h == null ? "—" : `${qte(h)} h`);
const ouvert = (s: string) => ["Brouillon", "Planifie", "EnCours", "AttentePieces"].includes(s);

/** ISO (UTC) → valeur d'un champ datetime-local, et retour. */
const versLocal = (iso?: string | null) => {
  if (!iso) return "";
  const d = new Date(iso);
  const p = (n: number) => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}T${p(d.getHours())}:${p(d.getMinutes())}`;
};
const versIso = (v: string) => (v ? new Date(v).toISOString() : null);
const dateHeure = (iso?: string | null) => (iso ? new Date(iso).toLocaleString(locale, { dateStyle: "short", timeStyle: "short" }) : "");

function useContexte() {
  return useLoad<any>("/gmao/contexte").data;
}

/** Barre de navigation du module. */
export function GmaoNav() {
  const peut = usePeut();
  return (
    <nav className="gmao-nav" aria-label="Navigation GMAO">
      {peut("gmao") && <>
        <NavLink to="/gmao" end>Vue d'ensemble</NavLink>
        <NavLink to="/gmao/equipements">Équipements</NavLink>
        <NavLink to="/gmao/ordres">Ordres de travail</NavLink>
        <NavLink to="/gmao/plans">Plans préventifs</NavLink>
        <NavLink to="/gmao/planning">Planning</NavLink>
        <NavLink to="/gmao/indicateurs">Indicateurs</NavLink>
        <NavLink to="/gmao/supervision">Supervision</NavLink>
      </>}
      {peut("gmao-demandes") && <NavLink to="/gmao/demandes">Demandes d'intervention</NavLink>}
      {peut("gmao") && <NavLink to="/gmao/referentiels">Référentiels</NavLink>}
    </nav>
  );
}

// ───────────────────────── Tableau de bord ─────────────────────────

export function GmaoTableauDeBord() {
  const ctx = useContexte();
  const [depotId, setDepotId] = useState<number | null>(null);
  const { data: d, error, reload } = useLoad<any>(`/gmao/tableau-de-bord${qs({ depotId })}`, [depotId]);
  const [err, setErr] = useState<string | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const peut = usePeut();
  return (
    <>
      <PageHeader titre="Maintenance (GMAO)">
        {peut("gmao", "creer") && <button className="btn" onClick={async () => {
          const r: any = await action(() => api.post("/gmao/plans/generer", {}), setErr);
          if (r) { setMsg(r.crees ? `${r.crees} ordre(s) de travail préventif(s) créé(s) : ${r.numeros.join(", ")}` : "Aucun plan à échéance."); reload(); }
        }}>Générer les ordres préventifs</button>}
        {peut("gmao-demandes", "creer") && <Link className="btn" to="/gmao/demandes?nouvelle=1">Signaler une panne</Link>}
        {peut("gmao", "creer") && <Link className="btn primaire" to="/gmao/ordres/nouveau">+ Ordre de travail</Link>}
      </PageHeader>
      <GmaoNav />
      <Erreur msg={err ?? error} />
      {msg && <Info>{msg}</Info>}
      {ctx?.depots?.length > 1 && <div className="filtres"><label>Site <select value={depotId ?? ""} onChange={(e) => setDepotId(Number(e.target.value) || null)}><Options items={ctx.depots} vide="Tous les sites" /></select></label></div>}
      {d && <>
        <div className="kpis">
          <Link className="kpi clic" to="/gmao/equipements"><span>Équipements en service</span><b>{d.equipements}</b>
            <small className="aide"> {d.parStatut.filter((s: any) => s.statut !== "EnService").map((s: any) => `${s.n} ${STATUTS_EQ[s.statut].toLowerCase()}`).join(" · ")}</small></Link>
          <Link className={`kpi clic${d.ordresEnRetard ? " alerte-kpi" : ""}`} to="/gmao/ordres?ouverts=1"><span>Ordres ouverts · en retard</span><b>{d.ordresOuverts} · {d.ordresEnRetard}</b>
            <small className="aide">{` charge : ${heures(d.heuresBacklog)}`}</small></Link>
          <Link className={`kpi clic${d.demandesNouvelles ? " alerte-kpi" : ""}`} to="/gmao/demandes"><span>Demandes à traiter</span><b>{d.demandesNouvelles}</b></Link>
          <Link className={`kpi clic${d.plansEnRetard ? " alerte-kpi" : ""}`} to="/gmao/plans?echus=1"><span>Préventif à lancer · en retard</span><b>{d.plansAGenerer} · {d.plansEnRetard}</b></Link>
          {d.connexions > 0 && <Link className={`kpi clic${d.alarmesActives ? " alerte-kpi" : ""}`} to="/gmao/supervision"><span>Alarmes actives (équipements connectés)</span><b>{d.alarmesActives}</b>
            <small className="aide">{` ${d.connexions} connexion(s)`}</small></Link>}
        </div>
        <h3 className="gmao-titre">Indicateurs du parc — 12 derniers mois (EN 15341)</h3>
        <div className="kpis petit">
          <div className="kpi"><span>Disponibilité</span><b>{d.indicateurs.disponibilite.toLocaleString(locale, { maximumFractionDigits: 2 })} %</b></div>
          <div className="kpi"><span>MTBF (temps moyen entre pannes)</span><b>{heures(d.indicateurs.mtbf)}</b></div>
          <div className="kpi"><span>MTTR (temps moyen de réparation)</span><b>{heures(d.indicateurs.mttr)}</b></div>
          <div className="kpi"><span>Défaillances</span><b>{d.indicateurs.defaillances}</b></div>
          <div className="kpi"><span>Part du préventif</span><b>{d.partPreventif == null ? "—" : `${d.partPreventif} %`}</b></div>
        </div>
        <div className="gmao-grille">
          <div className="carte">
            <h2>Interventions prioritaires</h2>
            {d.urgents.length === 0 ? <p className="aide">Aucune intervention urgente ou haute en cours.</p> : (
              <table className="table"><tbody>
                {d.urgents.map((o: any) => (
                  <tr key={o.id}><td><Link to={`/gmao/ordres/${o.id}`}>{o.numero}</Link> {o.titre}<br /><small>{o.equipement}</small></td>
                    <td>{badge(o.priorite, PRIORITES)} {badge(o.statut, STATUTS_OT)}<br /><small>{date(o.datePrevue)}</small></td></tr>
                ))}
              </tbody></table>
            )}
          </div>
          <div className="carte">
            <h2>Équipements les plus défaillants (12 mois)</h2>
            {d.topPannes.length === 0 ? <p className="aide">Aucune défaillance enregistrée.</p> : (
              <table className="table"><thead><tr><th>Équipement</th><th className="num">Pannes</th><th className="num">Coût</th></tr></thead><tbody>
                {d.topPannes.map((x: any) => <tr key={x.equipementId}><td><Link to={`/gmao/equipements/${x.equipementId}`}>{x.code}</Link> {x.designation}</td><td className="num">{x.pannes}</td><td className="num">{money(x.cout)}</td></tr>)}
              </tbody></table>
            )}
          </div>
          <div className="carte">
            <h2>Coûts de maintenance du mois</h2>
            {d.coutsMois.length === 0 ? <p className="aide">Aucune intervention terminée ce mois-ci.</p> : (
              <table className="table"><tbody>
                {d.coutsMois.map((x: any) => <tr key={x.type}><td>{TYPES_MAINT[x.type]}</td><td className="num">{x.n}</td><td className="num">{money(x.cout)}</td></tr>)}
              </tbody><tfoot><tr><td>Total</td><td className="num">{d.coutsMois.reduce((s: number, x: any) => s + x.n, 0)}</td>
                <td className="num">{money(d.coutsMois.reduce((s: number, x: any) => s + x.cout, 0))}</td></tr></tfoot></table>
            )}
          </div>
          <div className="carte">
            <h2>Garanties expirant sous 60 jours</h2>
            {d.garantiesProches.length === 0 ? <p className="aide">Aucune.</p> : (
              <ul className="gmao-liste">{d.garantiesProches.map((e: any) => <li key={e.id}><Link to={`/gmao/equipements/${e.id}`}>{e.code}</Link> {e.designation} — {date(e.finGarantie)}</li>)}</ul>
            )}
          </div>
        </div>
      </>}
    </>
  );
}

// ───────────────────────── Équipements ─────────────────────────

export function GmaoEquipements() {
  const ctx = useContexte();
  const [f, setF] = useState<any>({ q: "", statut: "", familleId: null, depotId: null, criticite: "", reformes: false });
  const { data, error, reload } = useLoad<any[]>(`/gmao/equipements${qs({ q: f.q, statut: f.statut || null, familleId: f.familleId, depotId: f.depotId, criticite: f.criticite || null, reformes: f.reformes || null })}`, [f]);
  const nav = useNavigate();
  const peut = usePeut();
  return (
    <>
      <PageHeader titre="Équipements">
        <ExcelListe base="/gmao" objet="équipements" peutImporter={peut("gmao", "creer")} parametres={{ reformes: !!f.reformes }} onImporte={reload} />
        {peut("gmao", "creer") && <Link className="btn primaire" to="/gmao/equipements/nouveau">+ Équipement</Link>}
      </PageHeader>
      <GmaoNav />
      <Erreur msg={error} />
      <div className="filtres">
        <input placeholder="Code, désignation, n° de série, fabricant, emplacement…" value={f.q} onChange={(e) => setF({ ...f, q: e.target.value })} />
        <select value={f.statut} onChange={(e) => setF({ ...f, statut: e.target.value })}><option value="">Tous états</option>{Object.entries(STATUTS_EQ).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
        <select value={f.familleId ?? ""} onChange={(e) => setF({ ...f, familleId: Number(e.target.value) || null })}><Options items={ctx?.familles} vide="Toutes familles" /></select>
        <select value={f.criticite} onChange={(e) => setF({ ...f, criticite: e.target.value })}><option value="">Toutes criticités</option>{Object.entries(CRITICITES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
        {ctx?.depots?.length > 1 && <select value={f.depotId ?? ""} onChange={(e) => setF({ ...f, depotId: Number(e.target.value) || null })}><Options items={ctx.depots} vide="Tous sites" /></select>}
        <label><input type="checkbox" checked={f.reformes} onChange={(e) => setF({ ...f, reformes: e.target.checked })} /> Réformés</label>
      </div>
      <table className="table">
        <thead><tr><th>Code</th><th>Désignation</th><th>Famille</th><th>Site · emplacement</th><th>Crit.</th><th>Fabricant · modèle</th><th className="num">Compteur</th><th>État</th><th className="num">OT ouverts</th></tr></thead>
        <tbody>
          {data?.map((e) => (
            <tr key={e.id} className="clic" onClick={() => nav(`/gmao/equipements/${e.id}`)}>
              <td><b>{e.code}</b>{e.parent && <><br /><small>↳ {e.parent}</small></>}</td><td>{e.designation}{e.sousGarantie && <small className="gmao-garantie"> sous garantie</small>}</td>
              <td>{e.famille}</td><td>{e.depot}{e.localisation && <><br /><small>{e.localisation}</small></>}</td>
              <td><span className={`gmao-crit c-${e.criticite}`}>{e.criticite}</span></td><td>{[e.fabricant, e.modele].filter(Boolean).join(" · ")}</td>
              <td className="num">{e.uniteCompteur ? `${qte(e.compteur)} ${e.uniteCompteur}` : ""}</td><td>{badge(e.statut, STATUTS_EQ)}</td><td className="num">{e.ordresOuverts || ""}</td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={9} className="vide">Aucun équipement. Créez le premier pour commencer le suivi de maintenance.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

const EQ_VIDE = { code: "", designation: "", depotId: null, familleId: null, parentId: null, localisation: "", criticite: "B", fabricant: "", modele: "", numeroSerie: "",
  anneeFabrication: null, caracteristiquesTechniques: "", dateAcquisition: null, fournisseurId: null, factureAchatId: null, referenceAcquisition: "", coutAcquisition: 0,
  dateMiseEnService: null, finGarantie: null, dureeVieAnnees: null, valeurRemplacement: 0, uniteCompteur: "", compteurInitial: null, responsableId: null, notes: "", pieces: [] as any[], version: 0 };

export function GmaoEquipement() {
  const { id } = useParams();
  const nouveau = !id || id === "nouveau";
  const ctx = useContexte();
  const { data, reload, error } = useLoad<any>(nouveau ? null : `/gmao/equipements/${id}`, [id]);
  const [edition, setEdition] = useState(false);
  const [sp] = useSearchParams();
  const [onglet, setOnglet] = useState(sp.get("onglet") ?? "fiche");
  const [err, setErr] = useState<string | null>(null);
  const [modal, setModal] = useState<"" | "releve" | "reforme" | "demande">("");
  const peut = usePeut();
  const nav = useNavigate();
  if (nouveau || edition) return <FormEquipement ctx={ctx} existant={data} onFini={(nid) => { setEdition(false); if (nouveau) nav(`/gmao/equipements/${nid}`); else reload(); }} />;
  if (!data) return <><GmaoNav /><Erreur msg={error} /></>;
  const e = data.equipement;
  const reforme = e.statut === "Reforme";
  const onglets: [string, string][] = [["fiche", "Fiche"], ["historique", `Historique (${data.ordres.length})`], ["plans", `Plans préventifs (${data.plans.length})`],
    ["pieces", `Pièces de rechange (${data.pieces.length})`], ["compteur", "Compteur"], ["connexion", "Connexion et alarmes"], ["documents", "Documents"]];
  return (
    <>
      <PageHeader titre={<>{e.code} — {e.designation} {badge(e.statut, STATUTS_EQ)}</>}>
        {!reforme && peut("gmao-demandes", "creer") && <button className="btn" onClick={() => setModal("demande")}>Signaler une panne</button>}
        {!reforme && peut("gmao", "creer") && <Link className="btn" to={`/gmao/ordres/nouveau?equipement=${e.id}`}>+ Ordre de travail</Link>}
        {!reforme && peut("gmao", "creer") && <Link className="btn" to={`/gmao/plans/nouveau?equipement=${e.id}`}>+ Plan préventif</Link>}
        {!reforme && e.uniteCompteur && peut("gmao", "modifier") && <button className="btn" onClick={() => setModal("releve")}>Relever le compteur</button>}
        {!reforme && peut("gmao", "modifier") && (e.statut === "Arrete"
          ? <button className="btn" onClick={async () => { if (await action(() => api.post(`/gmao/equipements/${e.id}/statut`, { statut: "EnService", version: e.version }), setErr)) reload(); }}>Remettre en service</button>
          : e.statut === "EnService" && <button className="btn" onClick={async () => { if (await action(() => api.post(`/gmao/equipements/${e.id}/statut`, { statut: "Arrete", version: e.version }), setErr, "Mettre l'équipement à l'arrêt (hors service volontaire, sans panne) ?")) reload(); }}>Mettre à l'arrêt</button>)}
        {!reforme && peut("gmao", "modifier") && <button className="btn" onClick={() => setEdition(true)}>Modifier</button>}
        {!reforme && peut("gmao", "supprimer") && <button className="btn danger" onClick={() => setModal("reforme")}>Réformer</button>}
      </PageHeader>
      <GmaoNav />
      <Erreur msg={err} />
      <div className="kpis petit">
        <div className="kpi"><span>Criticité</span><b><span className={`gmao-crit c-${e.criticite}`}>{e.criticite}</span></b></div>
        <div className="kpi"><span>Disponibilité (12 mois)</span><b>{data.indicateurs ? `${data.indicateurs.disponibilite.toLocaleString(locale, { maximumFractionDigits: 2 })} %` : "—"}</b></div>
        <div className="kpi"><span>MTBF · MTTR</span><b>{heures(data.indicateurs?.mtbf)} · {heures(data.indicateurs?.mttr)}</b></div>
        <div className="kpi"><span>Défaillances (12 mois)</span><b>{data.indicateurs?.defaillances ?? 0}</b></div>
        <div className="kpi"><span>Coût de maintenance cumulé</span><b>{money(data.couts?.total ?? 0)}</b></div>
        {e.uniteCompteur && <div className="kpi"><span>Compteur</span><b>{qte(e.compteur)} {e.uniteCompteur}</b></div>}
      </div>
      <div className="onglets">{onglets.map(([k, l]) => <button key={k} className={onglet === k ? "actif" : ""} onClick={() => setOnglet(k)}>{l}</button>)}</div>
      {onglet === "fiche" && (
        <div className="gmao-grille">
          <div className="carte"><h2>Identification</h2><dl className="gmao-dl">
            <dt>Famille</dt><dd>{e.famille ?? "—"}</dd><dt>Site</dt><dd>{e.depot}</dd><dt>Emplacement</dt><dd>{e.localisation ?? "—"}</dd>
            <dt>Équipement parent</dt><dd>{e.parentId ? <Link to={`/gmao/equipements/${e.parentId}`}>{e.parent}</Link> : "—"}</dd>
            <dt>Responsable</dt><dd>{e.responsable || "—"}</dd>
            {data.sousEnsembles.length > 0 && <><dt>Sous-ensembles</dt><dd>{data.sousEnsembles.map((s: any) => <div key={s.id}><Link to={`/gmao/equipements/${s.id}`}>{s.code}</Link> {s.designation} {badge(s.statut, STATUTS_EQ)}</div>)}</dd></>}
          </dl></div>
          <div className="carte"><h2>Fiche technique</h2><dl className="gmao-dl">
            <dt>Fabricant</dt><dd>{e.fabricant ?? "—"}</dd><dt>Modèle</dt><dd>{e.modele ?? "—"}</dd><dt>N° de série</dt><dd>{e.numeroSerie ?? "—"}</dd>
            <dt>Année</dt><dd>{e.anneeFabrication ?? "—"}</dd>{e.caracteristiquesTechniques && <><dt>Caractéristiques</dt><dd className="pre">{e.caracteristiquesTechniques}</dd></>}
          </dl></div>
          <div className="carte"><h2>Acquisition et cycle de vie</h2><dl className="gmao-dl">
            <dt>Acquis le</dt><dd>{date(e.dateAcquisition) || "—"}</dd><dt>Fournisseur</dt><dd>{e.fournisseur ?? "—"}</dd>
            <dt>Facture</dt><dd>{e.factureAchatId ? <Link to={`/achats/factures/${e.factureAchatId}`}>{e.facture}</Link> : e.referenceAcquisition ?? "—"}</dd>
            <dt>Coût d'acquisition</dt><dd>{money(e.coutAcquisition)}</dd><dt>Mise en service</dt><dd>{date(e.dateMiseEnService) || "—"}</dd>
            <dt>Fin de garantie</dt><dd>{date(e.finGarantie) || "—"}{e.finGarantie && e.finGarantie >= today() && <small className="gmao-garantie"> en cours</small>}</dd>
            <dt>Durée de vie prévue</dt><dd>{e.dureeVieAnnees ? `${e.dureeVieAnnees} ans` : "—"}</dd><dt>Valeur de remplacement</dt><dd>{money(e.valeurRemplacement)}</dd>
            {reforme && <><dt>Réformé le</dt><dd>{date(e.dateReforme)} — <span data-no-i18n>{e.motifReforme}</span>{e.valeurCession != null && <span>{` (cession ${money(e.valeurCession)})`}</span>}</dd></>}
          </dl></div>
          <ImmoEquipement equipementId={e.id} reforme={reforme} />
          <ParcEquipement equipementId={e.id} reforme={reforme} />
          <div className="carte"><h2>Coûts de maintenance cumulés</h2><dl className="gmao-dl">
            <dt>Main d'œuvre</dt><dd>{money(data.couts?.mainOeuvre ?? 0)}</dd><dt>Pièces</dt><dd>{money(data.couts?.pieces ?? 0)}</dd>
            <dt>Prestations externes</dt><dd>{money(data.couts?.externe ?? 0)}</dd><dt>Total</dt><dd><b>{money(data.couts?.total ?? 0)}</b></dd>
            {e.valeurRemplacement > 0 && <><dt>Rapport à la valeur de remplacement</dt><dd>{((data.couts?.total ?? 0) / e.valeurRemplacement * 100).toFixed(1)} %</dd></>}
          </dl>{e.notes && <p className="pre">{e.notes}</p>}</div>
        </div>
      )}
      {onglet === "historique" && <>
        <table className="table">
          <thead><tr><th>N°</th><th>Intervention</th><th>Type</th><th>Prévue</th><th>Fin</th><th>Défaillance</th><th className="num">Arrêt</th><th className="num">Coût</th><th>État</th></tr></thead>
          <tbody>{data.ordres.map((o: any) => (
            <tr key={o.id} className="clic" onClick={() => nav(`/gmao/ordres/${o.id}`)}>
              <td>{o.numero}</td><td>{o.titre}</td><td>{TYPES_MAINT[o.type]}</td><td>{date(o.datePrevue)}</td><td>{dateHeure(o.fin)}</td>
              <td>{o.defaillance ? o.mode ?? "oui" : ""}</td><td className="num">{o.heuresArret != null ? heures(o.heuresArret) : ""}</td><td className="num">{money(o.coutTotal)}</td><td>{badge(o.statut, STATUTS_OT)}</td>
            </tr>))}
            {data.ordres.length === 0 && <tr><td colSpan={9} className="vide">Aucune intervention.</td></tr>}
          </tbody>
        </table>
        {data.demandes.length > 0 && <div className="carte" style={{ marginTop: 14 }}><h2>Demandes d'intervention</h2>
          <table className="table"><tbody>{data.demandes.map((x: any) => <tr key={x.id}><td>{x.numero}</td><td>{dateHeure(x.date)}</td><td>{x.description}</td><td>{x.demandeur}</td><td>{badge(x.statut, STATUTS_DI)}</td></tr>)}</tbody></table></div>}
      </>}
      {onglet === "plans" && (
        <table className="table">
          <thead><tr><th>Code</th><th>Plan</th><th>Type</th><th>Fréquence</th><th>Dernière</th><th>Prochaine échéance</th><th>Actif</th></tr></thead>
          <tbody>{data.plans.map((p: any) => (
            <tr key={p.id} className="clic" onClick={() => nav(`/gmao/plans/${p.id}`)}>
              <td>{p.code}</td><td>{p.libelle}</td><td>{TYPES_MAINT[p.type]}</td><td>{frequence(p, e.uniteCompteur)}</td><td>{date(p.derniereDate) || "—"}</td>
              <td>{p.periodicite === "Compteur" ? `${qte(p.prochainCompteur)} ${e.uniteCompteur ?? ""}` : date(p.prochaineDate)}</td><td>{p.actif ? "oui" : "non"}</td>
            </tr>))}
            {data.plans.length === 0 && <tr><td colSpan={7} className="vide">Aucun plan préventif : créez-en un pour programmer les entretiens.</td></tr>}
          </tbody>
        </table>
      )}
      {onglet === "pieces" && (
        <table className="table">
          <thead><tr><th>Article</th><th>Désignation</th><th className="num">Quantité recommandée</th><th className="num">Stock (tous dépôts)</th><th>Note</th></tr></thead>
          <tbody>{data.pieces.map((p: any) => (
            <tr key={p.id}><td>{p.code}</td><td>{p.designation}</td><td className="num">{qte(p.quantite)}</td>
              <td className={`num${p.stock < p.quantite ? " rouge" : ""}`}>{qte(p.stock)}</td><td>{p.notes}</td></tr>))}
            {data.pieces.length === 0 && <tr><td colSpan={5} className="vide">Aucune pièce de rechange définie (bouton Modifier).</td></tr>}
          </tbody>
        </table>
      )}
      {onglet === "compteur" && (e.uniteCompteur ? (
        <table className="table"><thead><tr><th>Date</th><th className="num">Valeur</th><th>Par</th><th>Note</th></tr></thead>
          <tbody>{data.releves.map((r: any) => <tr key={r.id}><td>{dateHeure(r.date)}</td><td className="num">{qte(r.valeur)} {e.uniteCompteur}</td><td>{r.utilisateur}</td><td>{r.notes}</td></tr>)}
            {data.releves.length === 0 && <tr><td colSpan={4} className="vide">Aucun relevé.</td></tr>}</tbody></table>
      ) : <Info>Cet équipement n'a pas de compteur d'usage. Renseignez son unité (heures, km, cycles…) pour suivre l'usage et programmer des entretiens au compteur.</Info>)}
      {onglet === "connexion" && <ConnexionsEquipement equipementId={e.id} reforme={reforme} codes={ctx?.codes ?? []} />}
      {onglet === "documents" && <PiecesJointes entite="Equipement" id={e.id} lectureSeule={!peut("gmao", "modifier")} />}
      {modal === "releve" && <ModalReleve e={e} onClose={(ok) => { setModal(""); if (ok) reload(); }} />}
      {modal === "reforme" && <ModalReforme e={e} onClose={(ok) => { setModal(""); if (ok) reload(); }} />}
      {modal === "demande" && <ModalDemande equipementId={e.id} onClose={(ok) => { setModal(""); if (ok) reload(); }} />}
    </>
  );
}

const frequence = (p: any, unite?: string | null) => p.periodicite === "Compteur" ? `toutes les ${qte(p.intervalle)} ${unite ?? "unités"}` : `tous les ${qte(p.intervalle)} ${PERIODICITES[p.periodicite].toLowerCase()}`;

function FormEquipement({ ctx, existant, onFini }: { ctx: any; existant?: any; onFini: (id: number) => void }) {
  const [e, setE] = useState<any>(() => existant ? {
    ...EQ_VIDE, ...existant.equipement, criticite: existant.equipement.criticite,
    pieces: existant.pieces.map((p: any) => ({ articleId: p.articleId, code: p.code, designation: p.designation, quantite: p.quantite, notes: p.notes })),
  } : { ...EQ_VIDE, depotId: ctx?.depots?.[0]?.id ?? null });
  const [err, setErr] = useState<string | null>(null);
  const { data: tous } = useLoad<any[]>("/gmao/equipements");
  const s = (k: string) => ({ value: e[k] ?? "", onChange: (ev: any) => setE({ ...e, [k]: ev.target.value }) });
  const n = (k: string) => ({ type: "number", step: "any", value: e[k] ?? "", onChange: (ev: any) => setE({ ...e, [k]: ev.target.value === "" ? null : Number(ev.target.value) }) });
  const d = (k: string) => ({ type: "date", value: e[k] ?? "", onChange: (ev: any) => setE({ ...e, [k]: ev.target.value || null }) });
  const id = existant?.equipement?.id;
  async function enregistrer() {
    const corps = { ...e, depotId: e.depotId ?? ctx?.depots?.[0]?.id, coutAcquisition: e.coutAcquisition || 0, valeurRemplacement: e.valeurRemplacement || 0,
      pieces: e.pieces.map((p: any) => ({ articleId: p.articleId, quantite: p.quantite, notes: p.notes })) };
    const r: any = await action(() => (id ? api.put(`/gmao/equipements/${id}`, corps) : api.post("/gmao/equipements", corps)), setErr);
    if (r) onFini(r.id);
  }
  return (
    <>
      <PageHeader titre={id ? `Modifier ${existant.equipement.code}` : "Nouvel équipement"}>
        <button className="btn" onClick={() => onFini(id)}>Annuler</button>
        <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
      </PageHeader>
      <GmaoNav />
      <Erreur msg={err} />
      <div className="carte"><div className="form-grille">
        <h3>Identification</h3>
        <Field label="Code" aide="Vide = attribué automatiquement"><input {...s("code")} /></Field>
        <Field label="Désignation *"><input {...s("designation")} /></Field>
        <Field label="Famille"><select value={e.familleId ?? ""} onChange={(ev) => setE({ ...e, familleId: Number(ev.target.value) || null })}><Options items={ctx?.familles?.filter((f: any) => f.actif || f.id === e.familleId)} /></select></Field>
        <Field label="Criticité"><select {...s("criticite")}>{Object.entries(CRITICITES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        <Field label="Site (dépôt) *"><select value={e.depotId ?? ""} onChange={(ev) => setE({ ...e, depotId: Number(ev.target.value) || null })}><Options items={ctx?.depots} vide={false} /></select></Field>
        <Field label="Emplacement" aide="Atelier, ligne, bâtiment, local…"><input {...s("localisation")} /></Field>
        <Field label="Équipement parent" aide="Ligne ou installation dont il fait partie"><select value={e.parentId ?? ""} onChange={(ev) => setE({ ...e, parentId: Number(ev.target.value) || null })}>
          <Options items={tous?.filter((x) => x.id !== id)} label={(x) => `${x.code} — ${x.designation}`} /></select></Field>
        <Field label="Responsable"><select value={e.responsableId ?? ""} onChange={(ev) => setE({ ...e, responsableId: Number(ev.target.value) || null })}><Options items={ctx?.techniciens} /></select></Field>
        <h3>Fiche technique</h3>
        <Field label="Fabricant"><input {...s("fabricant")} /></Field>
        <Field label="Modèle"><input {...s("modele")} /></Field>
        <Field label="N° de série"><input {...s("numeroSerie")} /></Field>
        <Field label="Année de fabrication"><input {...n("anneeFabrication")} /></Field>
        <Field label="Caractéristiques techniques" large><textarea rows={3} {...s("caracteristiquesTechniques")} /></Field>
        <h3>Acquisition et garantie</h3>
        <Field label="Date d'acquisition"><input {...d("dateAcquisition")} /></Field>
        <Field label="Fournisseur"><TierPicker type="fournisseur" value={e.fournisseurId} label={existant?.equipement?.fournisseur} onChange={(t) => setE({ ...e, fournisseurId: t?.id ?? null })} /></Field>
        <Field label="Référence (facture, bon de commande)"><input {...s("referenceAcquisition")} /></Field>
        <Field label="Coût d'acquisition HT"><input {...n("coutAcquisition")} /></Field>
        <Field label="Mise en service"><input {...d("dateMiseEnService")} /></Field>
        <Field label="Fin de garantie"><input {...d("finGarantie")} /></Field>
        <Field label="Durée de vie prévue (ans)"><input {...n("dureeVieAnnees")} /></Field>
        <Field label="Valeur de remplacement HT" aide="Sert au ratio coût de maintenance / valeur"><input {...n("valeurRemplacement")} /></Field>
        <h3>Usage</h3>
        <Field label="Unité du compteur" aide="heures, km, cycles… vide = pas de compteur"><input list="gmao-unites" {...s("uniteCompteur")} />
          <datalist id="gmao-unites"><option value="heures" /><option value="km" /><option value="cycles" /><option value="pièces" /></datalist></Field>
        {!id && <Field label="Compteur initial"><input {...n("compteurInitial")} /></Field>}
        <Field label="Notes" large><textarea rows={2} {...s("notes")} /></Field>
      </div></div>
      <div className="carte">
        <h2>Pièces de rechange recommandées</h2>
        <table className="table edit"><thead><tr><th>Article</th><th className="num">Quantité</th><th>Note</th><th></th></tr></thead>
          <tbody>
            {e.pieces.map((p: any, i: number) => (
              <tr key={p.articleId}><td>{p.code} — {p.designation}</td>
                <td><input type="number" step="any" min={0} value={p.quantite} onChange={(ev) => setE({ ...e, pieces: e.pieces.map((x: any, j: number) => j === i ? { ...x, quantite: Number(ev.target.value) } : x) })} /></td>
                <td><input value={p.notes ?? ""} onChange={(ev) => setE({ ...e, pieces: e.pieces.map((x: any, j: number) => j === i ? { ...x, notes: ev.target.value } : x) })} /></td>
                <td><button className="btn lien" onClick={() => setE({ ...e, pieces: e.pieces.filter((_: any, j: number) => j !== i) })}>✕</button></td></tr>
            ))}
            <tr><td colSpan={4}><ArticlePicker vue="achat" stockable placeholder="+ Ajouter une pièce de rechange…" onChange={(a) => {
              if (!e.pieces.some((x: any) => x.articleId === a.id)) setE({ ...e, pieces: [...e.pieces, { articleId: a.id, code: a.code, designation: a.designation, quantite: 1, notes: "" }] });
            }} /></td></tr>
          </tbody>
        </table>
      </div>
    </>
  );
}

function ModalReleve({ e, onClose }: { e: any; onClose: (ok: boolean) => void }) {
  const [v, setV] = useState<number>(e.compteur);
  const [notes, setNotes] = useState("");
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre={`Relever le compteur — ${e.code}`} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <p className="aide">{`Dernière valeur : ${qte(e.compteur)} ${e.uniteCompteur}. Les plans préventifs au compteur se déclenchent sur cette valeur.`}</p>
      <div className="form-grille">
        <Field label={`Valeur (${e.uniteCompteur})`}><input type="number" step="any" autoFocus value={v} onChange={(ev) => setV(Number(ev.target.value))} /></Field>
        <Field label="Note" large><input value={notes} onChange={(ev) => setNotes(ev.target.value)} /></Field>
      </div>
      <div className="actions" style={{ marginTop: 12 }}><span style={{ flex: 1 }} />
        <button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => { if (await action(() => api.post(`/gmao/equipements/${e.id}/releves`, { valeur: v, notes }), setErr)) onClose(true); }}>Enregistrer</button>
      </div>
    </Modal>
  );
}

function ModalReforme({ e, onClose }: { e: any; onClose: (ok: boolean) => void }) {
  const [s, setS] = useState<any>({ date: today(), motif: "", valeurCession: null });
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre={`Réformer ${e.code}`} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <p className="aide">Fin de vie de l'équipement : ses plans préventifs sont désactivés et ses demandes en attente annulées. L'historique reste consultable.</p>
      <div className="form-grille">
        <Field label="Date de réforme"><input type="date" value={s.date} onChange={(ev) => setS({ ...s, date: ev.target.value })} /></Field>
        <Field label="Valeur de cession (facultatif)"><input type="number" step="any" value={s.valeurCession ?? ""} onChange={(ev) => setS({ ...s, valeurCession: ev.target.value === "" ? null : Number(ev.target.value) })} /></Field>
        <Field label="Motif *" large><textarea rows={3} value={s.motif} onChange={(ev) => setS({ ...s, motif: ev.target.value })} placeholder="Vétusté, coût de réparation supérieur à la valeur, remplacement, vente…" /></Field>
      </div>
      <div className="actions" style={{ marginTop: 12 }}><span style={{ flex: 1 }} />
        <button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn danger" onClick={async () => { if (await action(() => api.post(`/gmao/equipements/${e.id}/reformer`, { ...s, version: e.version }), setErr)) onClose(true); }}>Réformer</button>
      </div>
    </Modal>
  );
}

// ───────────────────────── Demandes d'intervention ─────────────────────────

function ModalDemande({ equipementId, onClose }: { equipementId?: number; onClose: (ok: boolean) => void }) {
  const { data: eqs } = useLoad<any[]>("/gmao/equipements");
  const [s, setS] = useState<any>({ equipementId: equipementId ?? null, description: "", priorite: "Normale", equipementArrete: false });
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre="Signaler une panne ou une anomalie" onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Équipement *" large><select value={s.equipementId ?? ""} onChange={(ev) => setS({ ...s, equipementId: Number(ev.target.value) || null })}>
          <Options items={eqs ?? undefined} label={(x) => `${x.code} — ${x.designation}${x.localisation ? ` (${x.localisation})` : ""}`} vide="Choisir…" /></select></Field>
        <Field label="Description de l'anomalie *" large><textarea rows={4} autoFocus value={s.description} onChange={(ev) => setS({ ...s, description: ev.target.value })}
          placeholder="Ce que vous constatez : bruit, fuite, arrêt, message d'erreur, depuis quand…" /></Field>
        <Field label="Priorité"><select value={s.priorite} onChange={(ev) => setS({ ...s, priorite: ev.target.value })}>{Object.entries(PRIORITES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        <div className="field checks"><span>Arrêt</span><label><input type="checkbox" checked={s.equipementArrete} onChange={(ev) => setS({ ...s, equipementArrete: ev.target.checked })} /> L'équipement est arrêté (panne bloquante)</label></div>
      </div>
      <div className="actions" style={{ marginTop: 12 }}><span style={{ flex: 1 }} />
        <button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => { const r: any = await action(() => api.post("/gmao/demandes", s), setErr); if (r) { window.alert(`Demande ${r.numero} enregistrée.`); onClose(true); } }}>Envoyer</button>
      </div>
    </Modal>
  );
}

export function GmaoDemandes() {
  const [sp, setSp] = useSearchParams();
  const [statut, setStatut] = useState("Nouvelle");
  const { data, reload: recharger, error } = useLoad<any[]>(`/gmao/demandes${qs({ statut: statut || null })}`, [statut]);
  const { data: aValider, reload: rechargerAValider } = useLoad<any[]>("/gmao/demandes?aValider=true");
  const reload = () => { recharger(); rechargerAValider(); };
  const [decision, setDecision] = useState<any>(null);
  const [reception, setReception] = useState<any>(null);
  const peut = usePeut();
  const nouvelle = sp.get("nouvelle") === "1";
  return (
    <>
      <PageHeader titre="Demandes d'intervention">
        {peut("gmao-demandes", "creer") && <button className="btn primaire" onClick={() => setSp({ nouvelle: "1" })}>Signaler une panne</button>}
      </PageHeader>
      <GmaoNav />
      <Erreur msg={error} />
      {(aValider?.length ?? 0) > 0 && <div className="carte">
        <h2>{`Travaux à valider (${aValider!.length})`}</h2>
        <p className="aide">La maintenance a terminé ces interventions demandées par vous : vérifiez le résultat, puis validez (l'ordre pourra être clôturé) ou refusez avec un motif (l'ordre est rouvert).</p>
        <table className="table"><tbody>{aValider!.map((d) => <tr key={d.id}>
          <td>{d.numero}<br /><small>{d.ordre}</small></td><td data-no-i18n>{d.equipement}</td>
          <td><span className="pre" data-no-i18n>{d.reception.travauxRealises || d.description}</span><br /><small>{`Terminé le ${dateHeure(d.reception.fin)}`}</small></td>
          <td><button className="btn petit primaire" onClick={() => setReception({ d, accepter: true })}>Valider</button>{" "}
            <button className="btn petit" onClick={() => setReception({ d, accepter: false })}>Refuser</button></td></tr>)}</tbody></table>
      </div>}
      <div className="filtres"><select value={statut} onChange={(e) => setStatut(e.target.value)}><option value="">Toutes</option>{Object.entries(STATUTS_DI).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></div>
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Équipement</th><th>Description</th><th>Priorité</th><th>Demandeur</th><th>État</th><th></th></tr></thead>
        <tbody>
          {data?.map((d) => (
            <tr key={d.id}>
              <td>{d.numero}</td><td>{dateHeure(d.date)}</td><td>{d.equipement}{d.localisation && <><br /><small>{d.localisation}</small></>}{d.equipementArrete && <><br /><small className="rouge">équipement arrêté</small></>}</td>
              <td className="pre">{d.description}</td><td>{badge(d.priorite, PRIORITES)}</td><td>{d.automatique ? <Badge statut="EnCours" libelle="Supervision (automatique)" /> : d.demandeur}</td>
              <td>{badge(d.statut, STATUTS_DI)}{d.motifRejet && <><br /><small>{d.motifRejet}</small></>}</td>
              <td>{d.ordreTravailId ? <>{peut("gmao") ? <Link to={`/gmao/ordres/${d.ordreTravailId}`}>{d.ordre}</Link> : <>{d.ordre} · {STATUTS_OT[d.ordreStatut] ?? ""}</>}
                {d.reception?.valideLe ? <><br /><small>{`Validé par ${d.reception.validePar}`}{d.reception.satisfaction && <> <Etoiles n={d.reception.satisfaction} /></>}</small></>
                  : d.reception?.aValider ? <><br /><button className="btn petit primaire" onClick={() => setReception({ d, accepter: true })}>Valider les travaux</button></>
                  : d.ordreStatut === "Termine" && !d.automatique ? <><br /><small>À valider par le demandeur</small></> : null}</>
                : d.statut === "Nouvelle" && peut("gmao-demandes", "modifier") && <button className="btn petit" onClick={() => setDecision(d)}>Traiter</button>}</td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={8} className="vide">Aucune demande.</td></tr>}
        </tbody>
      </table>
      {nouvelle && <ModalDemande onClose={(ok) => { setSp({}); if (ok) reload(); }} />}
      {decision && <ModalDecision d={decision} onClose={(ok) => { setDecision(null); if (ok) reload(); }} />}
      {reception && <ModalReception d={reception.d} accepter={reception.accepter} onClose={(ok) => { setReception(null); if (ok) reload(); }} />}
    </>
  );
}

function Etoiles({ n }: { n: number }) {
  return <span className="gmao-etoiles" aria-label={`${n} sur 5`} title={`${n} sur 5`}>{"★".repeat(n)}<span>{"★".repeat(5 - n)}</span></span>;
}

/** Réception des travaux par le demandeur : validation (satisfaction, avis) ou refus motivé qui rouvre l'ordre. */
function ModalReception({ d, accepter: initial, onClose }: { d: any; accepter: boolean; onClose: (ok: boolean) => void }) {
  const [accepter, setAccepter] = useState(initial);
  const [satisfaction, setSatisfaction] = useState<number | null>(null);
  const [commentaire, setCommentaire] = useState("");
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre={`Réception des travaux — ${d.ordre}`} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <p><b data-no-i18n>{d.equipement}</b></p>
      <dl className="gmao-dl"><dt>Votre demande</dt><dd className="pre" data-no-i18n>{d.description}</dd>
        {d.reception?.travauxRealises && <><dt>Travaux réalisés</dt><dd className="pre" data-no-i18n>{d.reception.travauxRealises}</dd></>}
        {d.reception?.fin && <><dt>Terminés le</dt><dd>{dateHeure(d.reception.fin)}</dd></>}</dl>
      <div className="field checks" style={{ marginTop: 14 }}><span>Décision</span>
        <label><input type="radio" checked={accepter} onChange={() => setAccepter(true)} /> Les travaux sont conformes : je valide</label>
        <label><input type="radio" checked={!accepter} onChange={() => setAccepter(false)} /> Le problème persiste : je refuse</label></div>
      {accepter && <div className="field" style={{ marginTop: 12 }}><span>Satisfaction (facultatif)</span>
        <div className="gmao-notes" role="radiogroup" aria-label="Satisfaction">{[1, 2, 3, 4, 5].map((k) => <button key={k} type="button" role="radio" aria-checked={satisfaction === k}
          className={satisfaction != null && k <= satisfaction ? "actif" : ""} onClick={() => setSatisfaction(satisfaction === k ? null : k)} title={`${k} sur 5`}>★</button>)}</div></div>}
      <div style={{ marginTop: 12 }} />
      <Field label={accepter ? "Avis (facultatif)" : "Motif du refus *"} large><textarea rows={3} value={commentaire} onChange={(e) => setCommentaire(e.target.value)}
        placeholder={accepter ? "" : "Ce qui ne fonctionne toujours pas"} /></Field>
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className={`btn ${accepter ? "primaire" : "danger"}`} onClick={async () => {
          if (await action(() => api.post(`/gmao/demandes/${d.id}/validation`, { accepter, satisfaction: accepter ? satisfaction : null, commentaire: commentaire || null }), setErr,
            accepter ? undefined : "Refuser les travaux ? L'ordre de travail est rouvert pour reprise.")) onClose(true);
        }}>{accepter ? "Valider les travaux" : "Refuser les travaux"}</button></div>
    </Modal>
  );
}

function ModalDecision({ d, onClose }: { d: any; onClose: (ok: boolean) => void }) {
  const ctx = useContexte();
  const [s, setS] = useState<any>({ accepter: true, motif: "", technicienId: null, datePrevue: today(), type: "CorrectiveCurative" });
  const [err, setErr] = useState<string | null>(null);
  const nav = useNavigate();
  return (
    <Modal titre={`Demande ${d.numero} — ${d.equipement}`} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <p className="pre">{d.description}</p>
      <div className="field checks"><span>Décision</span>
        <label><input type="radio" checked={s.accepter} onChange={() => setS({ ...s, accepter: true })} /> Accepter : créer un ordre de travail</label>
        <label><input type="radio" checked={!s.accepter} onChange={() => setS({ ...s, accepter: false })} /> Rejeter</label></div>
      <div className="form-grille" style={{ marginTop: 10 }}>
        {s.accepter ? <>
          <Field label="Type d'intervention"><select value={s.type} onChange={(e) => setS({ ...s, type: e.target.value })}>
            {["CorrectiveCurative", "CorrectivePalliative", "Ameliorative", "PreventiveConditionnelle"].map((k) => <option key={k} value={k}>{TYPES_MAINT[k]}</option>)}</select></Field>
          <Field label="Technicien"><select value={s.technicienId ?? ""} onChange={(e) => setS({ ...s, technicienId: Number(e.target.value) || null })}><Options items={ctx?.techniciens} /></select></Field>
          <Field label="Date prévue"><input type="date" value={s.datePrevue} onChange={(e) => setS({ ...s, datePrevue: e.target.value })} /></Field>
        </> : <Field label="Motif du rejet *" large><textarea rows={3} value={s.motif} onChange={(e) => setS({ ...s, motif: e.target.value })} /></Field>}
      </div>
      <div className="actions" style={{ marginTop: 12 }}><span style={{ flex: 1 }} />
        <button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className={`btn ${s.accepter ? "primaire" : "danger"}`} onClick={async () => {
          const r: any = await action(() => api.post(`/gmao/demandes/${d.id}/decision`, s), setErr);
          if (r) { if (r.ordreId) nav(`/gmao/ordres/${r.ordreId}`); else onClose(true); }
        }}>{s.accepter ? "Créer l'ordre de travail" : "Rejeter la demande"}</button>
      </div>
    </Modal>
  );
}

// ───────────────────────── Ordres de travail ─────────────────────────

export function GmaoOrdres() {
  const ctx = useContexte();
  const [sp] = useSearchParams();
  const [f, setF] = useState<any>({ q: "", statut: "", ouverts: sp.get("ouverts") === "1", type: "", technicienId: null });
  const [page, setPage] = useState(1);
  const { data, error } = useLoad<any>(`/gmao/ordres${qs({ q: f.q, statut: f.statut || null, ouverts: f.ouverts || null, type: f.type || null, technicienId: f.technicienId, page })}`, [f, page]);
  const nav = useNavigate();
  const peut = usePeut();
  return (
    <>
      <PageHeader titre="Ordres de travail">
        {peut("gmao", "creer") && <Link className="btn primaire" to="/gmao/ordres/nouveau">+ Ordre de travail</Link>}
      </PageHeader>
      <GmaoNav />
      <Erreur msg={error} />
      <div className="filtres">
        <input placeholder="N°, titre, équipement…" value={f.q} onChange={(e) => { setPage(1); setF({ ...f, q: e.target.value }); }} />
        <label><input type="checkbox" checked={f.ouverts} onChange={(e) => { setPage(1); setF({ ...f, ouverts: e.target.checked }); }} /> Ouverts seulement</label>
        <select value={f.statut} onChange={(e) => { setPage(1); setF({ ...f, statut: e.target.value }); }}><option value="">Tous états</option>{Object.entries(STATUTS_OT).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
        <select value={f.type} onChange={(e) => { setPage(1); setF({ ...f, type: e.target.value }); }}><option value="">Tous types</option>{Object.entries(TYPES_MAINT).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
        <select value={f.technicienId ?? ""} onChange={(e) => { setPage(1); setF({ ...f, technicienId: Number(e.target.value) || null }); }}><Options items={ctx?.techniciens} vide="Tous techniciens" /></select>
      </div>
      <table className="table">
        <thead><tr><th>N°</th><th>Intervention</th><th>Équipement</th><th>Type</th><th>Priorité</th><th>Prévue</th><th>Technicien</th><th className="num">Coût</th><th>État</th></tr></thead>
        <tbody>
          {data?.items.map((o: any) => (
            <tr key={o.id} className={`clic${o.enRetard ? " gmao-retard" : ""}`} onClick={() => nav(`/gmao/ordres/${o.id}`)}>
              <td>{o.numero}{o.plan && <><br /><small>{o.plan}</small></>}</td><td>{o.titre}</td><td>{o.equipement}</td><td>{TYPES_MAINT[o.type]}</td>
              <td>{badge(o.priorite, PRIORITES)}</td><td>{date(o.datePrevue)}{o.enRetard && <><br /><small className="rouge">en retard</small></>}</td>
              <td>{o.technicien}</td><td className="num">{o.coutTotal ? money(o.coutTotal) : ""}</td><td>{badge(o.statut, STATUTS_OT)}</td>
            </tr>
          ))}
          {data?.items.length === 0 && <tr><td colSpan={9} className="vide">Aucun ordre de travail.</td></tr>}
        </tbody>
      </table>
      {data && data.total > 100 && <div className="actions" style={{ marginTop: 10 }}>
        <button className="btn" disabled={page <= 1} onClick={() => setPage(page - 1)}>‹ Précédent</button>
        <span className="aide">Page {page} / {Math.ceil(data.total / 100)}</span>
        <button className="btn" disabled={page * 100 >= data.total} onClick={() => setPage(page + 1)}>Suivant ›</button></div>}
    </>
  );
}

export function GmaoOrdre() {
  const { id } = useParams();
  const nouveau = !id || id === "nouveau";
  const [sp] = useSearchParams();
  const ctx = useContexte();
  const { data: o, reload, error } = useLoad<any>(nouveau ? null : `/gmao/ordres/${id}`, [id]);
  const [edition, setEdition] = useState(false);
  const nav = useNavigate();
  if (nouveau || edition) return <FormOrdre ctx={ctx} existant={o} equipementId={Number(sp.get("equipement")) || null}
    onFini={(nid) => { setEdition(false); if (nouveau) { if (nid) nav(`/gmao/ordres/${nid}`); else nav("/gmao/ordres"); } else reload(); }} />;
  if (!o) return <><GmaoNav /><Erreur msg={error} /></>;
  return <DetailOrdre o={o} ctx={ctx} reload={reload} onModifier={() => setEdition(true)} />;
}

function FormOrdre({ ctx, existant, equipementId, onFini }: { ctx: any; existant?: any; equipementId: number | null; onFini: (id?: number) => void }) {
  const { data: eqs } = useLoad<any[]>("/gmao/equipements");
  const [o, setO] = useState<any>(() => existant ? {
    titre: existant.titre, type: existant.type, priorite: existant.priorite, equipementId: existant.equipementId, datePrevue: existant.datePrevue,
    dureeEstimeeHeures: existant.dureeEstimeeHeures, technicienId: existant.technicienId, description: existant.description ?? "", defaillance: existant.defaillance,
    arretDebut: existant.arretDebut, notes: existant.notes ?? "", taches: existant.taches.map((t: any) => ({ libelle: t.libelle, valeurAttendue: t.valeurAttendue, obligatoire: t.obligatoire })),
    version: existant.version, tachesFaites: existant.taches.some((t: any) => t.faite),
  } : { titre: "", type: "CorrectiveCurative", priorite: "Normale", equipementId, datePrevue: today(), dureeEstimeeHeures: 1, technicienId: null,
    description: "", defaillance: true, arretDebut: null, notes: "", taches: [], version: 0 });
  const [err, setErr] = useState<string | null>(null);
  const correctif = o.type === "CorrectiveCurative" || o.type === "CorrectivePalliative";
  async function enregistrer() {
    const corps = { ...o, defaillance: correctif && o.defaillance, taches: o.tachesFaites ? null : o.taches };
    const r: any = await action(() => (existant ? api.put(`/gmao/ordres/${existant.id}`, corps) : api.post("/gmao/ordres", corps)), setErr);
    if (r) onFini(r.id);
  }
  return (
    <>
      <PageHeader titre={existant ? `Modifier ${existant.numero}` : "Nouvel ordre de travail"}>
        <button className="btn" onClick={() => onFini(existant?.id)}>Annuler</button>
        <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
      </PageHeader>
      <GmaoNav />
      <Erreur msg={err} />
      <div className="carte"><div className="form-grille">
        <Field label="Équipement *" large><select value={o.equipementId ?? ""} onChange={(e) => setO({ ...o, equipementId: Number(e.target.value) || null })}>
          <Options items={eqs ?? undefined} label={(x) => `${x.code} — ${x.designation}`} vide="Choisir…" /></select></Field>
        <Field label="Titre *" large><input value={o.titre} onChange={(e) => setO({ ...o, titre: e.target.value })} placeholder="Ex. Remplacement roulement moteur, contrôle annuel extincteurs…" /></Field>
        <Field label="Type de maintenance"><select value={o.type} onChange={(e) => setO({ ...o, type: e.target.value })}>{Object.entries(TYPES_MAINT).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        <Field label="Priorité"><select value={o.priorite} onChange={(e) => setO({ ...o, priorite: e.target.value })}>{Object.entries(PRIORITES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        <Field label="Date prévue"><input type="date" value={o.datePrevue} onChange={(e) => setO({ ...o, datePrevue: e.target.value })} /></Field>
        <Field label="Durée estimée (h)"><input type="number" step="any" min={0} value={o.dureeEstimeeHeures} onChange={(e) => setO({ ...o, dureeEstimeeHeures: Number(e.target.value) })} /></Field>
        <Field label="Technicien"><select value={o.technicienId ?? ""} onChange={(e) => setO({ ...o, technicienId: Number(e.target.value) || null })}><Options items={ctx?.techniciens} /></select></Field>
        {correctif && <div className="field checks"><span>Défaillance</span><label><input type="checkbox" checked={o.defaillance} onChange={(e) => setO({ ...o, defaillance: e.target.checked })} /> Panne (comptée dans le MTBF)</label></div>}
        <Field label="Équipement arrêté depuis" aide="Vide si l'équipement fonctionne encore"><input type="datetime-local" value={versLocal(o.arretDebut)} onChange={(e) => setO({ ...o, arretDebut: versIso(e.target.value) })} /></Field>
        <Field label="Description" large><textarea rows={3} value={o.description} onChange={(e) => setO({ ...o, description: e.target.value })} /></Field>
      </div></div>
      <div className="carte">
        <h2>Tâches et points de contrôle</h2>
        {o.tachesFaites ? <Info>Des tâches sont déjà réalisées : la liste ne se modifie plus ici.</Info> : <EditeurTaches taches={o.taches} onChange={(taches) => setO({ ...o, taches })} />}
      </div>
    </>
  );
}

function EditeurTaches({ taches, onChange }: { taches: any[]; onChange: (t: any[]) => void }) {
  const maj = (i: number, p: any) => onChange(taches.map((t, j) => (j === i ? { ...t, ...p } : t)));
  return (
    <table className="table edit">
      <thead><tr><th>#</th><th>Tâche / point de contrôle</th><th>Valeur attendue</th><th>Obligatoire</th><th></th></tr></thead>
      <tbody>
        {taches.map((t, i) => (
          <tr key={i}><td>{i + 1}</td><td><input value={t.libelle} onChange={(e) => maj(i, { libelle: e.target.value })} /></td>
            <td><input value={t.valeurAttendue ?? ""} placeholder="ex. 4,5 bar ± 0,2" onChange={(e) => maj(i, { valeurAttendue: e.target.value })} /></td>
            <td><input type="checkbox" checked={t.obligatoire} onChange={(e) => maj(i, { obligatoire: e.target.checked })} /></td>
            <td>{i > 0 && <button className="btn lien" title="Monter" onClick={() => { const n = [...taches]; [n[i - 1], n[i]] = [n[i], n[i - 1]]; onChange(n); }}>↑</button>}
              <button className="btn lien" onClick={() => onChange(taches.filter((_, j) => j !== i))}>✕</button></td></tr>
        ))}
        <tr><td colSpan={5}><button className="btn petit" onClick={() => onChange([...taches, { libelle: "", valeurAttendue: "", obligatoire: true }])}>+ Ajouter une tâche</button></td></tr>
      </tbody>
    </table>
  );
}

function DetailOrdre({ o, ctx, reload, onModifier }: { o: any; ctx: any; reload: () => void; onModifier: () => void }) {
  const [err, setErr] = useState<string | null>(null);
  const [annulation, setAnnulation] = useState(false);
  const peut = usePeut();
  const modif = peut("gmao", "modifier");
  const estOuvert = ouvert(o.statut);
  const saisie = modif && o.statut !== "Cloture" && o.statut !== "Annule";
  const etat = async (statut: string, confirmation?: string, motif?: string) => {
    if (await action(() => api.post(`/gmao/ordres/${o.id}/etat`, { version: o.version, statut, motif }), setErr, confirmation)) reload();
  };
  return (
    <>
      <PageHeader titre={<>{o.numero} — {o.titre} {badge(o.statut, STATUTS_OT)}</>}>
        <a className="btn" href={`/impression/gmao/ordre/${o.id}`} target="_blank" rel="noreferrer">Imprimer le bon</a>
        {modif && estOuvert && <button className="btn" onClick={onModifier}>Modifier</button>}
        {modif && ["Brouillon", "Planifie", "AttentePieces"].includes(o.statut) && <button className="btn primaire" onClick={() => etat("EnCours")}>Démarrer</button>}
        {modif && ["Planifie", "EnCours"].includes(o.statut) && <button className="btn" onClick={() => etat("AttentePieces")}>En attente de pièces</button>}
        {modif && o.statut === "EnCours" && <button className="btn primaire" onClick={() => etat("Termine", "Terminer l'intervention ? L'arrêt de l'équipement prend fin et il repasse en service.")}>Terminer</button>}
        {modif && o.statut === "Termine" && <button className="btn" onClick={() => etat("EnCours")}>Rouvrir</button>}
        {o.statut === "Termine" && o.reception.peutCloturer && <button className="btn primaire" disabled={!o.reception.acquise}
          title={o.reception.acquise ? undefined : `En attente de la validation des travaux par ${o.reception.demandeur}`}
          onClick={() => etat("Cloture", "Clôturer l'ordre ? Les coûts sont figés et, pour un préventif, la prochaine échéance du plan est recalculée.")}>Clôturer</button>}
        {peut("gmao", "supprimer") && estOuvert && <button className="btn danger" onClick={() => setAnnulation(true)}>Annuler</button>}
        <ImmoOrdreAmelioratif o={o} onFait={reload} />
      </PageHeader>
      <GmaoNav />
      <Erreur msg={err} />
      {o.motifAnnulation && <Info>Annulé : {o.motifAnnulation}</Info>}
      {o.statut === "Termine" && (o.reception.acquise
        ? <Info>{o.reception.peutCloturer ? "Travaux terminés et réceptionnés : vous pouvez clôturer l'ordre." : "Travaux terminés et réceptionnés : la clôture revient au responsable maintenance."}</Info>
        : <Info>{`Travaux terminés : en attente de leur validation par le demandeur (${o.reception.demandeur}) avant la clôture par le responsable maintenance.`}
          {o.reception.taciteLe && ` ${`Validation tacite le ${dateHeure(o.reception.taciteLe)}.`}`}</Info>)}
      {o.statut === "EnCours" && o.reception.refuseLe && <Info>{`Travaux refusés par le demandeur le ${dateHeure(o.reception.refuseLe)} : ${o.reception.motifRefusDemandeur}`}</Info>}
      <div className="gmao-grille">
        <div className="carte"><h2>Intervention</h2><dl className="gmao-dl">
          <dt>Équipement</dt><dd><Link to={`/gmao/equipements/${o.equipement.id}`}>{o.equipement.code} — {o.equipement.designation}</Link> {badge(o.equipement.statut, STATUTS_EQ)}
            <br /><small><span data-no-i18n>{o.equipement.depot}{o.equipement.localisation && ` · ${o.equipement.localisation}`}</span>{` · criticité ${o.equipement.criticite}`}</small></dd>
          <dt>Type</dt><dd>{TYPES_MAINT[o.type]}{o.defaillance && <span>{" · défaillance"}</span>}</dd><dt>Priorité</dt><dd>{badge(o.priorite, PRIORITES)}</dd>
          <dt>Prévue le</dt><dd>{date(o.datePrevue)} · {heures(o.dureeEstimeeHeures)}{o.echeance && <small> (échéance du plan {date(o.echeance)})</small>}</dd>
          <dt>Technicien</dt><dd>{o.technicien || "—"}</dd>
          {o.plan && <><dt>Plan préventif</dt><dd><Link to={`/gmao/plans/${o.planId}`}>{o.plan}</Link></dd></>}
          {o.demande && <><dt>Demande</dt><dd>{o.demande.numero} du {dateHeure(o.demande.date)} par {o.demande.demandeur}</dd></>}
          {o.description && <><dt>Description</dt><dd className="pre">{o.description}</dd></>}
        </dl></div>
        <div className="carte"><h2>Coûts</h2><dl className="gmao-dl">
          <dt>Main d'œuvre</dt><dd>{money(o.coutMainOeuvre)}</dd><dt>Pièces</dt><dd>{money(o.coutPieces)}</dd><dt>Prestations externes</dt><dd>{money(o.coutExterne)}</dd>
          <dt>Total</dt><dd><b>{money(o.coutTotal)}</b></dd>
          {o.heuresArret != null && <><dt>Arrêt de l'équipement</dt><dd>{heures(o.heuresArret)}{!o.arretFin && " (en cours)"}</dd></>}
          {o.reception.requise && <><dt>Réception des travaux</dt><dd>{o.reception.valideLe
            ? <>{`Validés le ${dateHeure(o.reception.valideLe)} par ${o.reception.validePar}`}{o.reception.satisfaction && <> · <Etoiles n={o.reception.satisfaction} /></>}
              {o.reception.avisDemandeur && <><br /><small className="pre" data-no-i18n>{o.reception.avisDemandeur}</small></>}</>
            : ["Termine", "Cloture"].includes(o.statut) ? (o.statut === "Cloture" ? "Validation tacite" : `En attente (${o.reception.demandeur})`) : "Après la fin des travaux"}
            {o.reception.refusDemandeur > 0 && <><br /><small>{`${o.reception.refusDemandeur} refus du demandeur`}</small></>}</dd></>}
          {o.cloturePar && <><dt>Clôturé</dt><dd>{dateHeure(o.clotureLe)} par {o.cloturePar}</dd></>}
        </dl></div>
      </div>
      <Taches o={o} saisie={saisie} reload={reload} setErr={setErr} />
      <Realisation o={o} ctx={ctx} saisie={saisie} reload={reload} />
      <MainOeuvre o={o} ctx={ctx} saisie={saisie} reload={reload} setErr={setErr} />
      <Pieces o={o} ctx={ctx} saisie={modif && estOuvert} reload={reload} setErr={setErr} />
      <CoutsExternes o={o} saisie={saisie} reload={reload} setErr={setErr} />
      <PiecesJointes entite="OrdreTravail" id={o.id} lectureSeule={!modif} />
      {annulation && <ModalMotif titre={`Annuler ${o.numero}`} aide="Les pièces déjà sorties du stock y sont remises ; l'arrêt de l'équipement prend fin."
        onClose={() => setAnnulation(false)} onValider={(m) => { setAnnulation(false); etat("Annule", undefined, m); }} />}
    </>
  );
}

function ModalMotif({ titre, aide, onClose, onValider }: { titre: string; aide?: string; onClose: () => void; onValider: (m: string) => void }) {
  const [m, setM] = useState("");
  return (
    <Modal titre={titre} onClose={onClose}>
      {aide && <p className="aide">{aide}</p>}
      <Field label="Motif *" large><textarea rows={3} autoFocus value={m} onChange={(e) => setM(e.target.value)} /></Field>
      <div className="actions" style={{ marginTop: 12 }}><span style={{ flex: 1 }} />
        <button className="btn" onClick={onClose}>Retour</button>
        <button className="btn danger" disabled={!m.trim()} onClick={() => onValider(m)}>Confirmer</button></div>
    </Modal>
  );
}

function Taches({ o, saisie, reload, setErr }: { o: any; saisie: boolean; reload: () => void; setErr: (m: string | null) => void }) {
  const [resultats, setResultats] = useState<Record<number, string>>({});
  if (o.taches.length === 0) return null;
  const faites = o.taches.filter((t: any) => t.faite).length;
  const maj = async (t: any, p: any) => { if (await action(() => api.put(`/gmao/ordres/${o.id}/taches/${t.id}`, { faite: t.faite, resultat: resultats[t.id] ?? t.resultat, nonConforme: t.nonConforme, ...p }), setErr)) reload(); };
  return (
    <div className="carte">
      <h2>{`Tâches et contrôles (${faites} / ${o.taches.length})`}</h2>
      <table className="table edit">
        <thead><tr><th>Fait</th><th>Tâche</th><th>Attendu</th><th>Relevé / observation</th><th>Non conforme</th><th>Par</th></tr></thead>
        <tbody>{o.taches.map((t: any) => (
          <tr key={t.id} className={t.nonConforme ? "gmao-nc" : ""}>
            <td><input type="checkbox" disabled={!saisie} checked={t.faite} onChange={(e) => maj(t, { faite: e.target.checked })} /></td>
            <td>{t.libelle}{t.obligatoire && <small className="rouge"> *</small>}</td><td>{t.valeurAttendue}</td>
            <td>{saisie ? <input value={resultats[t.id] ?? t.resultat ?? ""} onChange={(e) => setResultats({ ...resultats, [t.id]: e.target.value })} onBlur={() => resultats[t.id] != null && resultats[t.id] !== (t.resultat ?? "") && maj(t, {})} /> : t.resultat}</td>
            <td><input type="checkbox" disabled={!saisie} checked={t.nonConforme} onChange={(e) => maj(t, { nonConforme: e.target.checked })} /></td>
            <td><small>{t.faitePar}{t.faiteLe && <><br />{dateHeure(t.faiteLe)}</>}</small></td>
          </tr>))}
        </tbody>
      </table>
      {o.taches.some((t: any) => t.nonConforme) && <p className="aide rouge">Des contrôles sont non conformes : prévoyez un ordre correctif ou amélioratif.</p>}
    </div>
  );
}

function Realisation({ o, ctx, saisie, reload }: { o: any; ctx: any; saisie: boolean; reload: () => void }) {
  const init = () => ({ debut: o.debut, fin: o.fin, arretDebut: o.arretDebut, arretFin: o.arretFin, defaillance: o.defaillance, modeDefaillanceId: o.modeDefaillanceId,
    causeDefaillanceId: o.causeDefaillanceId, mecanismeDefaillanceId: o.mecanismeDefaillanceId, actionId: o.actionId, diagnostic: o.diagnostic ?? "",
    travauxRealises: o.travauxRealises ?? "", compteurReleve: o.compteurReleve });
  const [r, setR] = useState<any>(init);
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState(false);
  const codes = (type: string, courant?: number | null) => (ctx?.codes ?? []).filter((c: any) => c.type === type && (c.actif || c.id === courant))
    .map((c: any) => ({ id: c.id, libelle: `${c.code} — ${c.libelle}` }));
  const correctif = o.type === "CorrectiveCurative" || o.type === "CorrectivePalliative";
  const sel = (k: string, type: string) => (
    <select disabled={!saisie} value={r[k] ?? ""} onChange={(e) => setR({ ...r, [k]: Number(e.target.value) || null })}><Options items={codes(type, r[k])} /></select>
  );
  return (
    <div className="carte">
      <h2>Réalisation et diagnostic</h2>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Début de l'intervention"><input type="datetime-local" disabled={!saisie} value={versLocal(r.debut)} onChange={(e) => setR({ ...r, debut: versIso(e.target.value) })} /></Field>
        <Field label="Fin de l'intervention"><input type="datetime-local" disabled={!saisie} value={versLocal(r.fin)} onChange={(e) => setR({ ...r, fin: versIso(e.target.value) })} /></Field>
        <Field label="Équipement arrêté du"><input type="datetime-local" disabled={!saisie} value={versLocal(r.arretDebut)} onChange={(e) => setR({ ...r, arretDebut: versIso(e.target.value) })} /></Field>
        <Field label="… au (remise en service)"><input type="datetime-local" disabled={!saisie} value={versLocal(r.arretFin)} onChange={(e) => setR({ ...r, arretFin: versIso(e.target.value) })} /></Field>
        {correctif && <>
          <div className="field checks"><span>Défaillance</span><label><input type="checkbox" disabled={!saisie} checked={r.defaillance} onChange={(e) => setR({ ...r, defaillance: e.target.checked })} /> Panne (MTBF)</label></div>
          <Field label={`Mode de défaillance${ctx?.parametres?.gmaoCodesObligatoires && r.defaillance ? " *" : ""}`} aide="Ce qui est observé (ISO 14224)">{sel("modeDefaillanceId", "Mode")}</Field>
          <Field label={`Cause${ctx?.parametres?.gmaoCodesObligatoires && r.defaillance ? " *" : ""}`} aide="Origine de la défaillance">{sel("causeDefaillanceId", "Cause")}</Field>
          <Field label="Mécanisme" aide="Processus physique (usure, corrosion…)">{sel("mecanismeDefaillanceId", "Mecanisme")}</Field>
        </>}
        <Field label="Action réalisée">{sel("actionId", "Action")}</Field>
        {o.equipement.uniteCompteur && <Field label={`Compteur relevé (${o.equipement.uniteCompteur})`} aide={`Actuel : ${qte(o.equipement.compteur)}`}>
          <input type="number" step="any" disabled={!saisie} value={r.compteurReleve ?? ""} onChange={(e) => setR({ ...r, compteurReleve: e.target.value === "" ? null : Number(e.target.value) })} /></Field>}
        <Field label="Diagnostic" large><textarea rows={3} disabled={!saisie} value={r.diagnostic} onChange={(e) => setR({ ...r, diagnostic: e.target.value })} /></Field>
        <Field label="Travaux réalisés" large><textarea rows={3} disabled={!saisie} value={r.travauxRealises} onChange={(e) => setR({ ...r, travauxRealises: e.target.value })} /></Field>
      </div>
      {saisie && <div className="actions" style={{ marginTop: 10 }}>
        {ok && <span className="aide">Enregistré.</span>}<span style={{ flex: 1 }} />
        <button className="btn primaire" onClick={async () => { setOk(false); if (await action(() => api.put(`/gmao/ordres/${o.id}/realisation`, { ...r, version: o.version }), setErr)) { setOk(true); reload(); } }}>Enregistrer la réalisation</button>
      </div>}
    </div>
  );
}

function MainOeuvre({ o, ctx, saisie, reload, setErr }: { o: any; ctx: any; saisie: boolean; reload: () => void; setErr: (m: string | null) => void }) {
  const [l, setL] = useState<any>({ employeId: o.technicienId, intervenant: "", date: today(), heures: 1, tauxHoraire: null });
  const total = o.mainOeuvre.reduce((s: number, x: any) => s + x.heures, 0);
  return (
    <div className="carte">
      <h2>{`Main d'œuvre (${heures(total)})`}</h2>
      <table className="table edit">
        <thead><tr><th>Date</th><th>Intervenant</th><th className="num">Heures</th><th className="num">Taux horaire</th><th className="num">Montant</th><th></th></tr></thead>
        <tbody>
          {o.mainOeuvre.map((m: any) => (
            <tr key={m.id}><td>{date(m.date)}</td><td>{m.intervenant}</td><td className="num">{qte(m.heures)}</td><td className="num">{money(m.tauxHoraire)}</td><td className="num">{money(m.montant)}</td>
              <td>{saisie && <button className="btn lien" onClick={async () => { if (await action(() => api.del(`/gmao/ordres/${o.id}/main-oeuvre/${m.id}`), setErr)) reload(); }}>✕</button>}</td></tr>
          ))}
          {saisie && <tr>
            <td><input type="date" value={l.date} onChange={(e) => setL({ ...l, date: e.target.value })} /></td>
            <td><select value={l.employeId ?? ""} onChange={(e) => setL({ ...l, employeId: Number(e.target.value) || null })}><Options items={ctx?.techniciens} vide="Autre (saisir)" /></select>
              {!l.employeId && <input placeholder="Nom de l'intervenant" value={l.intervenant} onChange={(e) => setL({ ...l, intervenant: e.target.value })} />}</td>
            <td><input type="number" step="0.25" min={0} value={l.heures} onChange={(e) => setL({ ...l, heures: Number(e.target.value) })} /></td>
            <td><input type="number" step="any" min={0} placeholder={String(ctx?.techniciens?.find((t: any) => t.id === l.employeId)?.tauxHoraire ?? ctx?.parametres?.gmaoTauxHoraire ?? "")}
              value={l.tauxHoraire ?? ""} onChange={(e) => setL({ ...l, tauxHoraire: e.target.value === "" ? null : Number(e.target.value) })} /></td>
            <td colSpan={2}><button className="btn petit" onClick={async () => { if (await action(() => api.post(`/gmao/ordres/${o.id}/main-oeuvre`, l), setErr)) { setL({ ...l, heures: 1 }); reload(); } }}>Ajouter</button></td>
          </tr>}
        </tbody>
      </table>
    </div>
  );
}

function Pieces({ o, ctx, saisie, reload, setErr }: { o: any; ctx: any; saisie: boolean; reload: () => void; setErr: (m: string | null) => void }) {
  const [l, setL] = useState<any>(null);
  const [depotId, setDepotId] = useState<number>(o.equipement.depotId);
  const [choixStock, setChoixStock] = useState(false);
  const [retenu, setRetenu] = useState<any>(null);
  const STATUTS: Record<string, string> = { Prevue: "Prévue", Consommee: "Sortie du stock", Retournee: "Retournée" };
  const ajouter = async (consommer: boolean) => {
    if (await action(() => api.post(`/gmao/ordres/${o.id}/pieces`, { articleId: retenu.article.id, depotId: retenu.depotId, quantite: retenu.quantite, lotStockId: retenu.lotId,
      numerosSerie: retenu.series.length ? retenu.series.join("\n") : null, consommer }), setErr)) { setRetenu(null); setChoixStock(false); reload(); }
  };
  return (
    <div className="carte">
      <h2>Pièces et consommables {saisie && <button className="btn petit" onClick={() => { setRetenu(null); setChoixStock(true); }}>Choisir dans le stock d'un dépôt</button>}</h2>
      {choixStock && <Modal titre="Pièces de maintenance — stock des dépôts" onClose={() => setChoixStock(false)} large>
        {retenu ? <>
          <p><b>{retenu.article.code}</b> <span data-no-i18n>{retenu.article.designation}</span>{retenu.series.length ? ` — n° ${retenu.series.join(", ")}` : ` × ${qte(retenu.quantite)}`}
            {` — ${ctx?.depots?.find((d: any) => d.id === retenu.depotId)?.libelle ?? ""}, coût estimé ${money(retenu.article.cout * retenu.quantite)}`}</p>
          <p className="aide">« Prévoir » réserve la pièce sur l'ordre sans toucher au stock ; « Sortir du stock » la consomme tout de suite au coût du dépôt.</p>
          <div className="actions"><button className="btn lien" onClick={() => setRetenu(null)}>← Autre pièce</button><span style={{ flex: 1 }} />
            <button className="btn" onClick={() => ajouter(false)}>Prévoir</button>
            <button className="btn primaire" onClick={() => ajouter(true)}>Sortir du stock</button></div>
        </> : <ChoixStock depots={ctx?.depots} depotId={depotId} action="Retenir cette pièce" onChoix={(v) => { setDepotId(v.depotId); setRetenu(v); }} />}
      </Modal>}
      <table className="table edit">
        <thead><tr><th>Article</th><th>Dépôt</th><th className="num">Quantité</th><th>N° de série</th><th>État</th><th className="num">Coût</th><th></th></tr></thead>
        <tbody>
          {o.pieces.map((p: any) => (
            <tr key={p.id} className={p.statut === "Retournee" ? "gmao-barre" : ""}>
              <td>{p.code} — {p.designation}</td><td>{p.depot}</td><td className="num">{qte(p.quantite)}</td><td><small className="pre">{p.numerosSerie}</small></td>
              <td>{STATUTS[p.statut]}{p.consommeeLe && <><br /><small>{dateHeure(p.consommeeLe)}</small></>}</td><td className="num">{p.statut === "Consommee" ? money(p.coutTotal) : ""}</td>
              <td>{saisie && p.statut === "Prevue" && <button className="btn petit" onClick={async () => { if (await action(() => api.post(`/gmao/ordres/${o.id}/pieces/${p.id}/consommer`, {}), setErr)) reload(); }}>Sortir du stock</button>}
                {saisie && p.statut !== "Retournee" && <button className="btn lien" title={p.statut === "Prevue" ? "Retirer" : "Remettre en stock"} onClick={async () => {
                  if (await action(() => api.post(`/gmao/ordres/${o.id}/pieces/${p.id}/retourner`, {}), setErr, p.statut === "Consommee" ? "Remettre cette pièce en stock (non utilisée) ?" : undefined)) reload(); }}>{p.statut === "Prevue" ? "✕" : "Retour stock"}</button>}</td>
            </tr>
          ))}
          {o.pieces.length === 0 && !saisie && <tr><td colSpan={7} className="vide">Aucune pièce.</td></tr>}
          {saisie && (l ? (
            <tr><td>{l.code} — {l.designation}</td>
              <td><select value={depotId} onChange={(e) => setDepotId(Number(e.target.value))}><Options items={ctx?.depots} vide={false} /></select></td>
              <td><input type="number" step="any" min={0} value={l.quantite} onChange={(e) => setL({ ...l, quantite: Number(e.target.value) })} /></td>
              <td>{l.suivi === "Serie" && <textarea rows={2} placeholder="Un n° par ligne" value={l.numerosSerie} onChange={(e) => setL({ ...l, numerosSerie: e.target.value })} />}</td>
              <td colSpan={3}>
                <button className="btn petit" onClick={async () => { if (await action(() => api.post(`/gmao/ordres/${o.id}/pieces`, { articleId: l.articleId, depotId, quantite: l.quantite, numerosSerie: l.numerosSerie, consommer: false }), setErr)) { setL(null); reload(); } }}>Prévoir</button>{" "}
                <button className="btn petit primaire" onClick={async () => { if (await action(() => api.post(`/gmao/ordres/${o.id}/pieces`, { articleId: l.articleId, depotId, quantite: l.quantite, numerosSerie: l.numerosSerie, consommer: true }), setErr)) { setL(null); reload(); } }}>Sortir du stock</button>{" "}
                <button className="btn lien" onClick={() => setL(null)}>Annuler</button></td></tr>
          ) : (
            <tr><td colSpan={7}><ArticlePicker vue="achat" stockable depotId={depotId} placeholder="+ Ajouter une pièce (recherche dans le stock)…"
              onChange={(a) => setL({ articleId: a.id, code: a.code, designation: a.designation, suivi: a.suivi, quantite: 1, numerosSerie: "" })} /></td></tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function CoutsExternes({ o, saisie, reload, setErr }: { o: any; saisie: boolean; reload: () => void; setErr: (m: string | null) => void }) {
  const [l, setL] = useState<any>({ fournisseurId: null, libelle: "", reference: "", montantHt: 0, date: today() });
  if (!saisie && o.coutsExternes.length === 0) return null;
  return (
    <div className="carte">
      <h2>Prestations externes (sous-traitance, constructeur)</h2>
      <table className="table edit">
        <thead><tr><th>Date</th><th>Prestataire</th><th>Libellé</th><th>Référence</th><th className="num">Montant HT</th><th></th></tr></thead>
        <tbody>
          {o.coutsExternes.map((c: any) => (
            <tr key={c.id}><td>{date(c.date)}</td><td>{c.fournisseur}</td><td>{c.libelle}</td><td>{c.reference}</td><td className="num">{money(c.montantHt)}</td>
              <td>{saisie && <button className="btn lien" onClick={async () => { if (await action(() => api.del(`/gmao/ordres/${o.id}/couts/${c.id}`), setErr)) reload(); }}>✕</button>}</td></tr>
          ))}
          {saisie && <tr>
            <td><input type="date" value={l.date} onChange={(e) => setL({ ...l, date: e.target.value })} /></td>
            <td><TierPicker type="fournisseur" value={l.fournisseurId} onChange={(t) => setL({ ...l, fournisseurId: t?.id ?? null })} /></td>
            <td><input value={l.libelle} placeholder="Intervention, déplacement…" onChange={(e) => setL({ ...l, libelle: e.target.value })} /></td>
            <td><input value={l.reference} placeholder="N° facture" onChange={(e) => setL({ ...l, reference: e.target.value })} /></td>
            <td><input type="number" step="any" min={0} value={l.montantHt} onChange={(e) => setL({ ...l, montantHt: Number(e.target.value) })} /></td>
            <td><button className="btn petit" onClick={async () => { if (await action(() => api.post(`/gmao/ordres/${o.id}/couts`, l), setErr)) { setL({ ...l, libelle: "", reference: "", montantHt: 0 }); reload(); } }}>Ajouter</button></td>
          </tr>}
        </tbody>
      </table>
    </div>
  );
}

// ───────────────────────── Plans préventifs ─────────────────────────

export function GmaoPlans() {
  const [sp] = useSearchParams();
  const [echus, setEchus] = useState(sp.get("echus") === "1");
  const [actif, setActif] = useState(true);
  const { data, reload, error } = useLoad<any[]>(`/gmao/plans${qs({ echus: echus || null, actif: actif || null })}`, [echus, actif]);
  const [err, setErr] = useState<string | null>(null);
  const [msg, setMsg] = useState<string | null>(null);
  const nav = useNavigate();
  const peut = usePeut();
  return (
    <>
      <PageHeader titre="Plans de maintenance préventive">
        {peut("gmao", "creer") && <button className="btn" onClick={async () => {
          const r: any = await action(() => api.post("/gmao/plans/generer", {}), setErr);
          if (r) { setMsg(r.crees ? `${r.crees} ordre(s) créé(s) : ${r.numeros.join(", ")}` : "Aucun plan à échéance."); reload(); }
        }}>Générer les ordres à échéance</button>}
        {peut("gmao", "creer") && <Link className="btn primaire" to="/gmao/plans/nouveau">+ Plan préventif</Link>}
      </PageHeader>
      <GmaoNav />
      <Erreur msg={err ?? error} />
      {msg && <Info>{msg}</Info>}
      <div className="filtres">
        <label><input type="checkbox" checked={echus} onChange={(e) => setEchus(e.target.checked)} /> À échéance ou en retard</label>
        <label><input type="checkbox" checked={actif} onChange={(e) => setActif(e.target.checked)} /> Actifs seulement</label>
      </div>
      <table className="table">
        <thead><tr><th>Code</th><th>Plan</th><th>Équipement</th><th>Type</th><th>Fréquence</th><th>Dernière</th><th>Prochaine échéance</th><th>Ordre en cours</th></tr></thead>
        <tbody>
          {data?.map((p) => (
            <tr key={p.id} className={`clic${p.enRetard ? " gmao-retard" : ""}`} onClick={() => nav(`/gmao/plans/${p.id}`)}>
              <td>{p.code}</td><td>{p.libelle}{!p.actif && <small> (inactif)</small>}</td><td>{p.equipement}</td><td>{TYPES_MAINT[p.type]}</td><td>{frequence(p, p.uniteCompteur)}</td>
              <td>{date(p.derniereDate) || "—"}</td>
              <td>{p.periodicite === "Compteur" ? `${qte(p.prochainCompteur)} ${p.uniteCompteur} (actuel ${qte(p.compteurActuel)})` : date(p.prochaineDate)}
                {p.enRetard && <><br /><small className="rouge">en retard</small></>}{!p.enRetard && p.aGenerer && <><br /><small>à lancer</small></>}</td>
              <td onClick={(e) => e.stopPropagation()}>{p.ordreOuvertId ? <Link to={`/gmao/ordres/${p.ordreOuvertId}`}>{p.ordreOuvert}</Link>
                : peut("gmao", "creer") && p.actif && <button className="btn petit" onClick={async () => {
                  const r: any = await action(() => api.post(`/gmao/plans/${p.id}/generer`, {}), setErr); if (r?.crees) { setMsg(`Ordre ${r.numeros[0]} créé.`); reload(); } }}>Lancer maintenant</button>}</td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={8} className="vide">Aucun plan.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

export function GmaoPlan() {
  const { id } = useParams();
  const nouveau = !id || id === "nouveau";
  const [sp] = useSearchParams();
  const ctx = useContexte();
  const { data: existant } = useLoad<any>(nouveau ? null : `/gmao/plans/${id}`, [id]);
  const { data: eqs } = useLoad<any[]>("/gmao/equipements");
  const [p, setP] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const nav = useNavigate();
  const peut = usePeut();
  const courant = p ?? (existant ? {
    ...existant, taches: existant.taches, pieces: existant.pieces,
  } : nouveau ? { code: "", libelle: "", equipementId: Number(sp.get("equipement")) || null, type: "PreventiveSystematique", periodicite: "Mois", intervalle: 1,
    prochaineDate: null, prochainCompteur: null, anticipation: 7, dureeEstimeeHeures: 1, priorite: "Normale", technicienId: null, instructions: "", actif: true,
    taches: [], pieces: [], version: 0 } : null);
  const eq = useMemo(() => eqs?.find((x) => x.id === courant?.equipementId), [eqs, courant?.equipementId]);
  if (!courant) return <GmaoNav />;
  const maj = (x: any) => setP({ ...courant, ...x });
  const lecture = !peut("gmao", nouveau ? "creer" : "modifier");
  async function enregistrer() {
    const corps = { ...courant, pieces: courant.pieces.map((x: any) => ({ articleId: x.articleId, quantite: x.quantite })) };
    const r: any = await action(() => (nouveau ? api.post("/gmao/plans", corps) : api.put(`/gmao/plans/${id}`, corps)), setErr);
    if (r) { setP(null); nav(`/gmao/plans/${r.id}`, { replace: true }); if (!nouveau) window.location.reload(); }
  }
  return (
    <>
      <PageHeader titre={nouveau ? "Nouveau plan préventif" : `${courant.code} — ${courant.libelle}`}>
        {!nouveau && peut("gmao", "supprimer") && <button className="btn danger" onClick={async () => {
          const r: any = await action(() => api.del(`/gmao/plans/${id}`), setErr, "Supprimer ce plan ? S'il a déjà produit des ordres, il est seulement désactivé.");
          if (r) nav("/gmao/plans"); }}>Supprimer</button>}
        {!lecture && <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>}
      </PageHeader>
      <GmaoNav />
      <Erreur msg={err} />
      <div className="carte"><div className="form-grille">
        <Field label="Équipement *" large><select disabled={lecture} value={courant.equipementId ?? ""} onChange={(e) => maj({ equipementId: Number(e.target.value) || null })}>
          <Options items={eqs ?? undefined} label={(x) => `${x.code} — ${x.designation}`} vide="Choisir…" /></select></Field>
        <Field label="Code" aide="Vide = automatique"><input disabled={lecture || !nouveau} value={courant.code ?? ""} onChange={(e) => maj({ code: e.target.value })} /></Field>
        <Field label="Libellé *"><input disabled={lecture} value={courant.libelle} onChange={(e) => maj({ libelle: e.target.value })} placeholder="Ex. Vidange et graissage, contrôle annuel…" /></Field>
        <Field label="Type"><select disabled={lecture} value={courant.type} onChange={(e) => maj({ type: e.target.value })}>
          {["PreventiveSystematique", "PreventiveConditionnelle", "Reglementaire", "Ameliorative"].map((k) => <option key={k} value={k}>{TYPES_MAINT[k]}</option>)}</select></Field>
        <Field label="Périodicité"><select disabled={lecture} value={courant.periodicite} onChange={(e) => maj({ periodicite: e.target.value })}>
          {Object.entries(PERIODICITES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        <Field label={courant.periodicite === "Compteur" ? `Intervalle (${eq?.uniteCompteur ?? "unités"})` : `Tous les … ${PERIODICITES[courant.periodicite].toLowerCase()}`}>
          <input disabled={lecture} type="number" step="any" min={1} value={courant.intervalle} onChange={(e) => maj({ intervalle: Number(e.target.value) })} /></Field>
        {courant.periodicite === "Compteur"
          ? <Field label="Prochaine échéance (compteur)" aide={eq ? `Compteur actuel : ${qte(eq.compteur)} ${eq.uniteCompteur ?? ""}` : undefined}>
              <input disabled={lecture} type="number" step="any" value={courant.prochainCompteur ?? ""} onChange={(e) => maj({ prochainCompteur: e.target.value === "" ? null : Number(e.target.value) })} /></Field>
          : <Field label="Prochaine échéance" aide="Vide = un intervalle après la mise en service"><input disabled={lecture} type="date" value={courant.prochaineDate ?? ""} onChange={(e) => maj({ prochaineDate: e.target.value || null })} /></Field>}
        <Field label={courant.periodicite === "Compteur" ? "Anticipation (unités)" : "Anticipation (jours)"} aide="L'ordre est créé avant l'échéance">
          <input disabled={lecture} type="number" step="any" min={0} value={courant.anticipation} onChange={(e) => maj({ anticipation: Number(e.target.value) })} /></Field>
        <Field label="Durée estimée (h)"><input disabled={lecture} type="number" step="any" min={0} value={courant.dureeEstimeeHeures} onChange={(e) => maj({ dureeEstimeeHeures: Number(e.target.value) })} /></Field>
        <Field label="Priorité"><select disabled={lecture} value={courant.priorite} onChange={(e) => maj({ priorite: e.target.value })}>{Object.entries(PRIORITES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        <Field label="Technicien"><select disabled={lecture} value={courant.technicienId ?? ""} onChange={(e) => maj({ technicienId: Number(e.target.value) || null })}><Options items={ctx?.techniciens} /></select></Field>
        <div className="field checks"><span>Actif</span><label><input disabled={lecture} type="checkbox" checked={courant.actif} onChange={(e) => maj({ actif: e.target.checked })} /> Générer les ordres à échéance</label></div>
        <Field label="Instructions, consignes de sécurité" large><textarea disabled={lecture} rows={3} value={courant.instructions ?? ""} onChange={(e) => maj({ instructions: e.target.value })}
          placeholder="Consignation électrique, EPI, mode opératoire, référence de la notice constructeur…" /></Field>
      </div></div>
      <div className="carte"><h2>Gamme : tâches et points de contrôle</h2>
        {lecture ? <ol>{courant.taches.map((t: any, i: number) => <li key={i}><span data-no-i18n>{t.libelle}</span>{t.valeurAttendue && <span>{` — attendu : ${t.valeurAttendue}`}</span>}</li>)}</ol>
          : <EditeurTaches taches={courant.taches} onChange={(taches) => maj({ taches })} />}</div>
      <div className="carte"><h2>Pièces prévues</h2>
        <table className="table edit"><thead><tr><th>Article</th><th className="num">Quantité</th><th></th></tr></thead><tbody>
          {courant.pieces.map((x: any, i: number) => (
            <tr key={x.articleId}><td>{x.code} — {x.designation}</td>
              <td><input disabled={lecture} type="number" step="any" min={0} value={x.quantite} onChange={(e) => maj({ pieces: courant.pieces.map((y: any, j: number) => j === i ? { ...y, quantite: Number(e.target.value) } : y) })} /></td>
              <td>{!lecture && <button className="btn lien" onClick={() => maj({ pieces: courant.pieces.filter((_: any, j: number) => j !== i) })}>✕</button>}</td></tr>))}
          {!lecture && <tr><td colSpan={3}><ArticlePicker vue="achat" stockable placeholder="+ Ajouter une pièce…" onChange={(a) => {
            if (!courant.pieces.some((x: any) => x.articleId === a.id)) maj({ pieces: [...courant.pieces, { articleId: a.id, code: a.code, designation: a.designation, quantite: 1 }] }); }} /></td></tr>}
        </tbody></table></div>
      {existant?.historique?.length > 0 && <div className="carte"><h2>Ordres produits par ce plan</h2>
        <table className="table"><thead><tr><th>N°</th><th>Échéance</th><th>Prévue</th><th>Réalisée</th><th>État</th></tr></thead><tbody>
          {existant.historique.map((h: any) => <tr key={h.id}><td><Link to={`/gmao/ordres/${h.id}`}>{h.numero}</Link></td><td>{date(h.echeance)}</td><td>{date(h.datePrevue)}</td><td>{dateHeure(h.fin)}</td><td>{badge(h.statut, STATUTS_OT)}</td></tr>)}
        </tbody></table></div>}
    </>
  );
}

// ───────────────────────── Planning ─────────────────────────

const lundi = (iso: string) => { const d = new Date(iso + "T00:00:00"); const j = (d.getDay() + 6) % 7; return addDays(iso, -j); };

export function GmaoPlanning() {
  const ctx = useContexte();
  const [debut, setDebut] = useState(() => lundi(today()));
  const [semaines, setSemaines] = useState(2);
  const [technicienId, setTechnicienId] = useState<number | null>(null);
  const fin = addDays(debut, semaines * 7 - 1);
  const { data, error } = useLoad<any>(`/gmao/planning${qs({ du: debut, au: fin, technicienId })}`, [debut, fin, technicienId]);
  const jours = Array.from({ length: semaines * 7 }, (_, i) => addDays(debut, i));
  const charge = (j: string) => (data?.ordres ?? []).filter((o: any) => o.datePrevue === j).reduce((s: number, o: any) => s + o.dureeEstimeeHeures, 0)
    + (data?.previsions ?? []).filter((p: any) => p.date === j).reduce((s: number, p: any) => s + p.dureeEstimeeHeures, 0);
  return (
    <>
      <PageHeader titre="Planning de maintenance" />
      <GmaoNav />
      <Erreur msg={error} />
      <div className="filtres">
        <button className="btn" onClick={() => setDebut(addDays(debut, -7 * semaines))}>‹</button>
        <input type="date" value={debut} onChange={(e) => e.target.value && setDebut(lundi(e.target.value))} />
        <button className="btn" onClick={() => setDebut(addDays(debut, 7 * semaines))}>›</button>
        <button className="btn" onClick={() => setDebut(lundi(today()))}>Cette semaine</button>
        <select value={semaines} onChange={(e) => setSemaines(Number(e.target.value))}>{[1, 2, 4, 8].map((n) => <option key={n} value={n}>{n} semaine{n > 1 ? "s" : ""}</option>)}</select>
        <select value={technicienId ?? ""} onChange={(e) => setTechnicienId(Number(e.target.value) || null)}><Options items={ctx?.techniciens} vide="Tous techniciens" /></select>
        <span className="aide">Les échéances futures des plans (en pointillé) deviendront des ordres à l'approche de leur date.</span>
      </div>
      <div className="gmao-planning">
        {jours.map((j) => {
          const ordres = (data?.ordres ?? []).filter((o: any) => o.datePrevue === j);
          const prev = (data?.previsions ?? []).filter((p: any) => p.date === j);
          const c = charge(j);
          return (
            <div key={j} className={`gmao-jour${j === today() ? " aujourdhui" : ""}`}>
              <div className="gmao-jour-titre">{new Date(j + "T00:00:00").toLocaleDateString(locale, { weekday: "short", day: "numeric", month: "short" })}
                {c > 0 && <small> · {qte(c)} h</small>}</div>
              {ordres.map((o: any) => (
                <Link key={o.id} to={`/gmao/ordres/${o.id}`} className={`gmao-carte-ot p-${o.priorite} s-${o.statut}`} title={`${o.equipement}${o.technicien ? ` · ${o.technicien}` : ""}`}>
                  <b>{o.numero}</b> {o.titre}<br /><small>{o.equipement}</small></Link>
              ))}
              {prev.map((p: any, i: number) => (
                <Link key={`p${p.planId}-${i}`} to={`/gmao/plans/${p.planId}`} className="gmao-carte-ot prevision" title="Échéance prévisionnelle d'un plan">
                  <b>{p.code}</b> {p.libelle}<br /><small>{p.equipement}</small></Link>
              ))}
            </div>
          );
        })}
      </div>
    </>
  );
}

// ───────────────────────── Indicateurs ─────────────────────────

export function GmaoIndicateurs() {
  const ctx = useContexte();
  const [du, setDu] = useState(() => addDays(today(), -365));
  const [au, setAu] = useState(today());
  const [familleId, setFamilleId] = useState<number | null>(null);
  const [depotId, setDepotId] = useState<number | null>(null);
  const { data: d, error } = useLoad<any>(`/gmao/indicateurs${qs({ du, au, familleId, depotId })}`, [du, au, familleId, depotId]);
  const pc = (v?: number | null) => (v == null ? "—" : `${v.toLocaleString(locale, { maximumFractionDigits: 2 })} %`);
  return (
    <>
      <PageHeader titre="Indicateurs de maintenance (EN 15341)" />
      <GmaoNav />
      <Erreur msg={error} />
      <div className="filtres">
        <label>Du <input type="date" value={du} onChange={(e) => setDu(e.target.value)} /></label>
        <label>au <input type="date" value={au} onChange={(e) => setAu(e.target.value)} /></label>
        <select value={familleId ?? ""} onChange={(e) => setFamilleId(Number(e.target.value) || null)}><Options items={ctx?.familles} vide="Toutes familles" /></select>
        {ctx?.depots?.length > 1 && <select value={depotId ?? ""} onChange={(e) => setDepotId(Number(e.target.value) || null)}><Options items={ctx.depots} vide="Tous sites" /></select>}
      </div>
      {d && <>
        <div className="kpis petit">
          <div className="kpi"><span>Disponibilité du parc</span><b>{pc(d.parc?.disponibilite)}</b></div>
          <div className="kpi"><span>MTBF du parc</span><b>{heures(d.parc?.mtbf)}</b></div>
          <div className="kpi"><span>MTTR du parc</span><b>{heures(d.parc?.mttr)}</b></div>
          <div className="kpi"><span>Défaillances</span><b>{d.parc?.defaillances ?? 0}</b></div>
          <div className="kpi"><span>Part du préventif</span><b>{pc(d.totaux.partPreventif)}</b></div>
          <div className="kpi"><span>Préventif réalisé à l'échéance</span><b>{pc(d.totaux.respectPreventif)}</b><small className="aide"> sur {d.totaux.preventifsEcheance}</small></div>
          <div className="kpi"><span>Heures de main d'œuvre</span><b>{qte(d.totaux.heuresMainOeuvre)} h</b></div>
          <div className="kpi"><span>Coût total de maintenance</span><b>{money(d.totaux.coutTotal)}</b></div>
        </div>
        <p className="aide">{`Temps requis : ${qte(d.gmaoHeuresParJour)} h d'exploitation par jour (Paramétrage › Modules › GMAO). MTBF = temps de bon fonctionnement / défaillances ; MTTR = durée d'arrêt sur panne / défaillances ; disponibilité = temps de bon fonctionnement / temps requis.`}</p>
        <table className="table">
          <thead><tr><th>Équipement</th><th>Crit.</th><th className="num">OT</th><th className="num">Prév. / corr.</th><th className="num">Pannes</th><th className="num">Arrêt</th>
            <th className="num">MTBF</th><th className="num">MTTR</th><th className="num">Dispo.</th><th className="num">Main d'œuvre</th><th className="num">Pièces</th><th className="num">Externe</th><th className="num">Total</th><th className="num">% valeur</th></tr></thead>
          <tbody>
            {d.lignes.map((l: any) => (
              <tr key={l.id}><td><Link to={`/gmao/equipements/${l.id}`}>{l.code}</Link> {l.designation}{l.famille && <><br /><small>{l.famille}</small></>}</td>
                <td><span className={`gmao-crit c-${l.criticite}`}>{l.criticite}</span></td><td className="num">{l.ordres}</td><td className="num">{l.preventifs} / {l.correctifs}</td>
                <td className="num">{l.defaillances || ""}</td><td className="num">{l.heuresArret ? heures(l.heuresArret) : ""}</td><td className="num">{heures(l.mtbf)}</td><td className="num">{heures(l.mttr)}</td>
                <td className={`num${l.disponibilite != null && l.disponibilite < 95 ? " rouge" : ""}`}>{pc(l.disponibilite)}</td>
                <td className="num">{money(l.coutMainOeuvre)}</td><td className="num">{money(l.coutPieces)}</td><td className="num">{money(l.coutExterne)}</td><td className="num"><b>{money(l.coutTotal)}</b></td><td className="num">{pc(l.ratioValeur)}</td></tr>
            ))}
            {d.lignes.length === 0 && <tr><td colSpan={14} className="vide">Aucun équipement.</td></tr>}
          </tbody>
          {d.lignes.length > 0 && <tfoot><tr><td colSpan={2}>Total</td><td className="num">{d.totaux.ordres}</td><td className="num">{d.totaux.preventifs} / {d.totaux.correctifs}</td><td colSpan={5} />
            <td className="num">{money(d.totaux.coutMainOeuvre)}</td><td className="num">{money(d.totaux.coutPieces)}</td><td className="num">{money(d.totaux.coutExterne)}</td><td className="num">{money(d.totaux.coutTotal)}</td><td /></tr></tfoot>}
        </table>
      </>}
    </>
  );
}

// ───────────────────────── Référentiels ─────────────────────────

export function GmaoReferentiels() {
  const { data: ctx, reload } = useLoad<any>("/gmao/contexte");
  const [err, setErr] = useState<string | null>(null);
  const [famille, setFamille] = useState<any>(null);
  const [code, setCode] = useState<any>(null);
  const [type, setType] = useState("Mode");
  const peut = usePeut();
  const ecrire = peut("gmao", "modifier") || peut("gmao", "creer");
  return (
    <>
      <PageHeader titre="Référentiels de maintenance" />
      <GmaoNav />
      <Erreur msg={err} />
      <div className="gmao-grille">
        <div className="carte">
          <h2>Familles d'équipements</h2>
          <table className="table"><tbody>
            {ctx?.familles.map((f: any) => <tr key={f.id} className={ecrire ? "clic" : ""} onClick={() => ecrire && setFamille(f)}><td>{f.code}</td><td>{f.libelle}{!f.actif && <small> (inactive)</small>}</td><td><small>{f.description}</small></td></tr>)}
            {ctx?.familles.length === 0 && <tr><td className="vide">Aucune famille : ex. compresseurs, chariots élévateurs, climatisation, véhicules, groupes électrogènes.</td></tr>}
          </tbody></table>
          {peut("gmao", "creer") && <button className="btn petit" style={{ marginTop: 8 }} onClick={() => setFamille({ code: "", libelle: "", description: "", actif: true })}>+ Famille</button>}
        </div>
        <div className="carte">
          <h2>Codes de défaillance (ISO 14224)</h2>
          <div className="onglets">{Object.entries(TYPES_CODE).map(([k, v]) => <button key={k} className={type === k ? "actif" : ""} onClick={() => setType(k)}>{v}</button>)}</div>
          <table className="table"><tbody>
            {ctx?.codes.filter((c: any) => c.type === type).map((c: any) => <tr key={c.id} className={ecrire ? "clic" : ""} onClick={() => ecrire && setCode(c)}><td>{c.code}</td><td>{c.libelle}{!c.actif && <small> (inactif)</small>}</td></tr>)}
          </tbody></table>
          {peut("gmao", "creer") && <button className="btn petit" style={{ marginTop: 8 }} onClick={() => setCode({ type, code: "", libelle: "", actif: true })}>+ Code</button>}
        </div>
        <div className="carte">
          <h2>Réglages</h2>
          <dl className="gmao-dl">
            <dt>Heures d'exploitation par jour</dt><dd>{ctx?.parametres?.gmaoHeuresParJour} h</dd>
            <dt>Taux horaire par défaut</dt><dd>{money(ctx?.parametres?.gmaoTauxHoraire ?? 0)}</dd>
            <dt>Mode et cause obligatoires</dt><dd>{ctx?.parametres?.gmaoCodesObligatoires ? "oui" : "non"}</dd>
          </dl>
          <Link to="/parametrage/modules">Modifier dans Administration › Modules › GMAO</Link><br />
          <Link to="/parametrage/numerotation">Numérotation : équipements (EQ), plans (PM), demandes (DI), ordres (OT)</Link>
        </div>
      </div>
      {famille && <ModalRef titre={famille.id ? `Famille ${famille.code}` : "Nouvelle famille"} valeur={famille} champs={[["code", "Code"], ["libelle", "Libellé"], ["description", "Description"]]}
        onClose={() => setFamille(null)} onValider={async (v) => { if (await action(() => (v.id ? api.put(`/gmao/familles/${v.id}`, v) : api.post("/gmao/familles", v)), setErr)) { setFamille(null); reload(); } }} />}
      {code && <ModalRef titre={code.id ? `Code ${code.code}` : `Nouveau code — ${TYPES_CODE[code.type]}`} valeur={code} champs={[["code", "Code"], ["libelle", "Libellé"]]}
        onClose={() => setCode(null)} onValider={async (v) => { if (await action(() => (v.id ? api.put(`/gmao/codes/${v.id}`, v) : api.post("/gmao/codes", v)), setErr)) { setCode(null); reload(); } }} />}
    </>
  );
}

function ModalRef({ titre, valeur, champs, onClose, onValider }: { titre: string; valeur: any; champs: [string, string][]; onClose: () => void; onValider: (v: any) => void }) {
  const [v, setV] = useState<any>(valeur);
  return (
    <Modal titre={titre} onClose={onClose}>
      <div className="form-grille">
        {champs.map(([k, l]) => <Field key={k} label={l} large={k === "description"}><input value={v[k] ?? ""} onChange={(e) => setV({ ...v, [k]: e.target.value })} /></Field>)}
        <div className="field checks"><span>Actif</span><label><input type="checkbox" checked={v.actif} onChange={(e) => setV({ ...v, actif: e.target.checked })} /> Proposé dans les listes</label></div>
      </div>
      <div className="actions" style={{ marginTop: 12 }}><span style={{ flex: 1 }} />
        <button className="btn" onClick={onClose}>Annuler</button><button className="btn primaire" onClick={() => onValider(v)}>Enregistrer</button></div>
    </Modal>
  );
}
