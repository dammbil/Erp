import { Fragment, useEffect, useMemo, useState } from "react";
import { Link, NavLink, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import { addDays, date, money, qte, today } from "../format";
import { usePeut } from "../App";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, action, useLoad } from "../ui";
import TierPicker from "../components/TierPicker";
import PiecesJointes from "../components/PiecesJointes";
import { STATUTS_DI, STATUTS_EQ, STATUTS_OT } from "./Gmao";
import { ImmoEquipement } from "./Immobilisations";
import "./gmao.css";
import "./parc.css";
import ExcelListe from "../components/ExcelListe";
import { locale } from "../i18n";

/*
 * Parc automobile, de l'acquisition à la réforme. Chaque véhicule est un équipement GMAO (compteur en km) : l'entretien préventif et
 * correctif passe par la maintenance, l'immobilisation par le registre des immobilisations.
 */

export const CATEGORIES: Record<string, string> = { Tourisme: "Tourisme", Utilitaire: "Utilitaire", Camion: "Camion", Bus: "Bus / minibus", Moto: "Moto", Engin: "Engin", Remorque: "Remorque", Autre: "Autre" };
export const ENERGIES: Record<string, string> = { Essence: "Essence", Diesel: "Diesel", Hybride: "Hybride", HybrideRechargeable: "Hybride rechargeable", Electrique: "Électrique", Gpl: "GPL", Gnv: "GNV", Autre: "Autre" };
const PROPRIETES: Record<string, string> = { Propriete: "Propriété", CreditBail: "Crédit-bail (leasing)", LocationLongueDuree: "Location longue durée", LocationCourteDuree: "Location courte durée", MiseADisposition: "Mise à disposition" };
const AFFECTATIONS: Record<string, string> = { Nominative: "Conducteur attitré", Service: "Service", Pool: "Pool (réservation)" };
const ECHEANCES: Record<string, string> = {
  Vignette: "Vignette", VisiteTechnique: "Visite technique", CarteGrise: "Carte grise", AutorisationTransport: "Autorisation de transport", Tachygraphe: "Tachygraphe",
  Extincteur: "Extincteur", ControlePollution: "Contrôle de pollution", Autre: "Autre", Assurance: "Assurance", SansAssurance: "Sans assurance en cours",
  FinLocation: "Fin de location", KmContractuel: "Kilométrage contractuel", Permis: "Permis du conducteur", Entretien: "Entretien préventif",
};
const FORMULES: Record<string, string> = { ResponsabiliteCivile: "Responsabilité civile", TiersEtendu: "Tiers étendu", TousRisques: "Tous risques", Flotte: "Contrat flotte", Autre: "Autre" };
const TYPES_SINISTRE: Record<string, string> = { Accident: "Accident", BrisDeGlace: "Bris de glace", Vol: "Vol", TentativeVol: "Tentative de vol", Incendie: "Incendie", Vandalisme: "Vandalisme", EvenementNaturel: "Événement naturel", Autre: "Autre" };
const RESPONSABILITES: Record<string, string> = { Indeterminee: "À déterminer", NonResponsable: "Non responsable", Partagee: "Responsabilité partagée", Responsable: "Responsable" };
const STATUTS_SINISTRE: Record<string, string> = { Declare: "Déclaré", EnExpertise: "En expertise", EnReparation: "En réparation", Indemnise: "Indemnisé", Clos: "Clos", SansSuite: "Sans suite" };
const MODES: Record<string, string> = { Carte: "Carte carburant", Bon: "Bon", Especes: "Espèces", Autre: "Autre" };
const DEPENSES: Record<string, string> = {
  Entretien: "Entretien", Reparation: "Réparation", Pneumatiques: "Pneumatiques", Lavage: "Lavage", Peage: "Péage", Parking: "Parking", Amende: "Amende",
  Taxe: "Taxe", Location: "Location", Accessoire: "Accessoire", Autre: "Autre",
};
const STATUTS_RESA: Record<string, string> = { Demandee: "Demandée", Acceptee: "Acceptée", Refusee: "Refusée", EnCours: "Sortie", Terminee: "Rendue", Annulee: "Annulée" };
const REFORMES: Record<string, string> = { Cession: "Cession (vente)", Epave: "Épave / mise au rebut", Vol: "Vol", Restitution: "Restitution au loueur", Autre: "Autre" };
const CARNET: Record<string, string> = {
  Creation: "Entrée au parc", Affectation: "Affectation", FinAffectation: "Fin d'affectation", Releve: "Relevé", Reforme: "Réforme", Modification: "Modification",
  Sinistre: "Sinistre", Reservation: "Réservation", Plein: "Carburant", Depense: "Dépense", Echeance: "Échéance", Assurance: "Assurance", Maintenance: "Maintenance",
};
const ETATS: Record<string, string> = { Valide: "Valide", Proche: "À renouveler", Expiree: "Expirée" };
const BADGE: Record<string, string> = {
  Valide: "Termine", Proche: "PayePartiel", Expiree: "Annule", Declare: "Brouillon", EnExpertise: "PayePartiel", EnReparation: "EnCours", Indemnise: "Termine", Clos: "Cloture", SansSuite: "Cloture",
  Demandee: "Demandee", Acceptee: "Acceptee", Refusee: "Refusee", EnCours: "EnCours", Terminee: "Terminee", Annulee: "Annulee", EnService: "Termine", Reforme: "Cloture",
};
const badge = (s: string, l: Record<string, string>) => <Badge statut={BADGE[s] ?? s} libelle={l[s] ?? s} />;
const dateHeure = (iso?: string | null) => (iso ? new Date(iso).toLocaleString(locale, { dateStyle: "short", timeStyle: "short" }) : "");
const km = (v?: number | null) => (v == null ? "—" : `${qte(Math.round(v))} km`);
const maintenantLocal = () => { const d = new Date(); d.setMinutes(d.getMinutes() - d.getTimezoneOffset()); return d.toISOString().slice(0, 16); };
const iso = (local: string) => (local ? new Date(local).toISOString() : null);
const debutMois = () => today().slice(0, 8) + "01";

function useContexte() {
  return useLoad<any>("/parc/contexte").data;
}

export function ParcNav() {
  const peut = usePeut();
  return (
    <nav className="gmao-nav" aria-label="Navigation du parc automobile">
      {peut("parc") && <>
        <NavLink to="/parc" end>Vue d'ensemble</NavLink>
        <NavLink to="/parc/vehicules">Véhicules</NavLink>
        <NavLink to="/parc/carburant">Carburant</NavLink>
        <NavLink to="/parc/echeances">Échéances et assurances</NavLink>
        <NavLink to="/parc/sinistres">Sinistres</NavLink>
        <NavLink to="/parc/depenses">Dépenses</NavLink>
      </>}
      <NavLink to="/parc/reservations">Réservations</NavLink>
      {peut("parc") && <>
        <NavLink to="/parc/conducteurs">Conducteurs</NavLink>
        <NavLink to="/parc/couts">Coûts</NavLink>
      </>}
    </nav>
  );
}

// ───────────────────────── Tableau de bord ─────────────────────────

export function ParcTableauDeBord() {
  const ctx = useContexte();
  const [depotId, setDepotId] = useState("");
  const { data: d, error } = useLoad<any>(`/parc/tableau-de-bord${qs({ depotId: depotId || null })}`, [depotId]);
  const peut = usePeut();
  return (
    <>
      <PageHeader titre="Parc automobile">
        {peut("parc", "creer") && <Link className="btn" to="/parc/carburant?saisie=1">Saisir un plein</Link>}
        {peut("parc", "creer") && <Link className="btn primaire" to="/parc/vehicules/nouveau">+ Nouveau véhicule</Link>}
      </PageHeader>
      <ParcNav />
      <div className="filtres"><select aria-label="Site" value={depotId} onChange={(e) => setDepotId(e.target.value)}><Options items={ctx?.depots} label="nom" vide="Tous les sites" /></select></div>
      <Erreur msg={error} />
      {d && <>
        <div className="kpis">
          <Link className="kpi clic" to="/parc/vehicules"><span>Véhicules en service</span><b>{d.total}</b><small className="aide">{`${d.affectes} affectés · ${d.pool} en pool`}</small></Link>
          <Link className={`kpi clic${d.indisponibles ? " alerte-kpi" : ""}`} to="/parc/vehicules?disponibilite=indisponibles"><span>Indisponibles (panne, maintenance)</span><b>{d.indisponibles}</b></Link>
          <Link className="kpi clic" to="/parc/couts"><span>Coût du mois</span><b>{money(d.coutMois)}</b>
            <small className="aide">{`carburant ${money(d.carburantMois)} · entretien ${money(d.entretienMois)} · autres ${money(d.depensesMois)}`}</small></Link>
          <Link className="kpi clic" to="/parc/carburant"><span>Consommation moyenne (90 jours)</span><b>{d.consommationMoyenne != null ? `${qte(d.consommationMoyenne)} L/100` : "—"}</b>
            {d.anomaliesCarburant > 0 && <small className="aide">{`${d.anomaliesCarburant} anomalie(s) carburant sur 30 jours`}</small>}</Link>
          <Link className={`kpi clic${d.sinistresOuverts ? " alerte-kpi" : ""}`} to="/parc/sinistres"><span>Sinistres en cours</span><b>{d.sinistresOuverts}</b></Link>
          <Link className={`kpi clic${d.reservationsEnAttente ? " alerte-kpi" : ""}`} to="/parc/reservations"><span>Réservations à traiter · sorties</span><b>{`${d.reservationsEnAttente} · ${d.reservationsEnCours}`}</b></Link>
        </div>
        <div className="gmao-grille">
          <div className="carte">
            <h2>{`Alertes (${d.alertes.length})`}</h2>
            {d.alertes.length === 0 ? <p className="aide">Aucune échéance à venir.</p> :
              <table className="table"><thead><tr><th>Véhicule</th><th>Objet</th><th>Échéance</th><th>État</th></tr></thead>
                <tbody>{d.alertes.map((a: any, i: number) => <tr key={i}><td className="parc-nowrap"><Link to={`/parc/vehicules/${a.vehiculeId}`} className="parc-immat" data-no-i18n>{a.immatriculation}</Link></td>
                  <td>{ECHEANCES[a.type] ?? a.type}{a.libelle && <small className="aide" data-no-i18n>{` ${a.libelle}`}</small>}</td><td className="parc-nowrap">{date(a.fin) || "—"}</td><td>{badge(a.etat, ETATS)}</td></tr>)}</tbody></table>}
          </div>
          <div className="carte">
            <h2>Composition du parc</h2>
            <dl className="gmao-dl">
              {d.parCategorie.map((c: any) => <Fragment key={c.categorie}><dt>{CATEGORIES[c.categorie] ?? c.categorie}</dt><dd>{c.nombre}</dd></Fragment>)}
            </dl>
            <h3 className="gmao-titre">Énergie</h3>
            <dl className="gmao-dl">{d.parEnergie.map((c: any) => <Fragment key={c.energie}><dt>{ENERGIES[c.energie] ?? c.energie}</dt><dd>{c.nombre}</dd></Fragment>)}</dl>
            <h3 className="gmao-titre">État technique</h3>
            <dl className="gmao-dl">{d.etats.map((c: any) => <Fragment key={c.statut}><dt>{STATUTS_EQ[c.statut] ?? c.statut}</dt><dd>{c.nombre}</dd></Fragment>)}</dl>
            <p className="aide">{`${qte(Math.round(d.kmTotal))} km au compteur · ${d.reformes} véhicule(s) réformé(s)`}</p>
          </div>
        </div>
      </>}
    </>
  );
}

// ───────────────────────── Véhicules ─────────────────────────

export function ParcVehicules() {
  const ctx = useContexte();
  const [sp] = useSearchParams();
  const [f, setF] = useState<any>({ q: "", categorie: "", depotId: "", disponibilite: sp.get("disponibilite") ?? "", statut: "" });
  const { data, error, reload } = useLoad<any[]>(`/parc/vehicules${qs({ q: f.q || null, categorie: f.categorie || null, depotId: f.depotId || null, disponibilite: f.disponibilite || null, statut: f.statut || null })}`, [f]);
  const nav = useNavigate();
  const peut = usePeut();
  const set = (k: string, v: any) => setF({ ...f, [k]: v });
  return (
    <>
      <PageHeader titre="Véhicules"><ExcelListe base="/parc" objet="véhicules" peutImporter={peut("parc", "creer")} parametres={{ reformes: f.statut === "Reforme" }} onImporte={reload} />
        {peut("parc", "creer") && <Link className="btn primaire" to="/parc/vehicules/nouveau">+ Nouveau véhicule</Link>}</PageHeader>
      <ParcNav />
      <div className="filtres">
        <input placeholder="Immatriculation, VIN, marque, modèle" value={f.q} onChange={(e) => set("q", e.target.value)} />
        <select aria-label="Catégorie" value={f.categorie} onChange={(e) => set("categorie", e.target.value)}><option value="">Toutes catégories</option>{Object.entries(CATEGORIES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
        <select aria-label="Site" value={f.depotId} onChange={(e) => set("depotId", e.target.value)}><Options items={ctx?.depots} label="nom" vide="Tous les sites" /></select>
        <select aria-label="Disponibilité" value={f.disponibilite} onChange={(e) => set("disponibilite", e.target.value)}>
          <option value="">Tous</option><option value="affectes">Affectés</option><option value="libres">Non affectés</option><option value="pool">Pool</option><option value="indisponibles">Indisponibles</option></select>
        <select aria-label="Statut" value={f.statut} onChange={(e) => set("statut", e.target.value)}><option value="">En service</option><option value="Reforme">Réformés</option></select>
      </div>
      <Erreur msg={error} />
      <table className="table">
        <thead><tr><th>Immatriculation</th><th>Véhicule</th><th>Catégorie</th><th>Affectation</th><th className="num">Kilométrage</th><th>Site</th><th>État</th><th>Alertes</th></tr></thead>
        <tbody>
          {(data ?? []).map((v) => (
            <tr key={v.id} className="clic" onClick={() => nav(`/parc/vehicules/${v.id}`)}>
              <td><b className="parc-plaque" data-no-i18n>{v.immatriculation}</b></td>
              <td data-no-i18n>{`${v.marque ?? ""} ${v.modele ?? ""}`}{v.finition && <small className="aide">{` ${v.finition}`}</small>}</td>
              <td>{CATEGORIES[v.categorie]}<br /><small className="aide">{ENERGIES[v.energie]}{v.propriete !== "Propriete" && ` · ${PROPRIETES[v.propriete]}`}</small></td>
              <td>{v.affectation ? <><span data-no-i18n>{v.affectation.employe ?? v.affectation.service ?? ""}</span>{v.affectation.type === "Pool" && "Pool"}</> : v.pool ? "Pool" : <small className="aide">Non affecté</small>}</td>
              <td className="num">{km(v.km)}</td><td data-no-i18n>{v.site}</td>
              <td>{v.statut === "Reforme" ? badge("Reforme", { Reforme: `Réformé ${date(v.dateReforme)}` }) : <Badge statut={v.etat === "EnService" ? "Termine" : "PayePartiel"} libelle={STATUTS_EQ[v.etat] ?? v.etat} />}</td>
              <td>{v.alertes > 0 && v.statut !== "Reforme" && <Badge statut="Annule" libelle={String(v.alertes)} />}</td>
            </tr>
          ))}
          {data && data.length === 0 && <tr><td colSpan={8} className="vide">Aucun véhicule.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

// ───────────────────────── Fiche véhicule ─────────────────────────

export function ParcVehicule() {
  const { id } = useParams();
  const { data, reload, error } = useLoad<any>(`/parc/vehicules/${id}`, [id]);
  const ctx = useContexte();
  const [onglet, setOnglet] = useState("fiche");
  const [modal, setModal] = useState<{ type: string; x?: any } | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const peut = usePeut();
  const nav = useNavigate();
  if (!data) return <><ParcNav /><Erreur msg={error} /></>;
  const v = data.vehicule;
  const actif = v.statut === "EnService";
  const modif = peut("parc", "modifier") && actif;
  const creer = peut("parc", "creer") && actif;
  const fermer = (ok: boolean) => { setModal(null); if (ok) reload(); };
  const onglets: [string, string][] = [["fiche", "Fiche"], ["carnet", "Carnet de vie"], ["affectations", `Affectations (${data.affectations.length})`], ["carburant", `Carburant (${data.pleins.length})`],
    ["entretien", `Entretien (${data.ordres.length})`], ["echeances", "Échéances et assurances"], ["sinistres", `Sinistres (${data.sinistres.length})`], ["depenses", `Dépenses (${data.depenses.length})`],
    ["couts", "Coûts"], ["documents", "Documents"]];
  const c = data.couts;
  return (
    <>
      <PageHeader titre={<><span className="parc-plaque" data-no-i18n>{v.immatriculation}</span> <span data-no-i18n>{`${v.marque ?? ""} ${v.modele ?? ""}`}</span> {actif ? <Badge statut={v.etat === "EnService" ? "Termine" : "PayePartiel"} libelle={STATUTS_EQ[v.etat] ?? v.etat} /> : badge("Reforme", { Reforme: "Réformé" })}</>}>
        {modif && <Link className="btn" to={`/parc/vehicules/${v.id}/modifier`}>Modifier</Link>}
        {modif && <button className="btn" onClick={() => setModal({ type: "affecter" })}>{data.affectation ? "Réaffecter" : "Affecter"}</button>}
        {modif && data.affectation && <button className="btn" onClick={() => setModal({ type: "fin" })}>Fin d'affectation</button>}
        {modif && <button className="btn" onClick={() => setModal({ type: "km" })}>Relever le kilométrage</button>}
        {creer && <button className="btn" onClick={() => setModal({ type: "plein" })}>Plein</button>}
        {actif && ctx?.peut?.panne && <button className="btn" onClick={() => setModal({ type: "panne" })}>Signaler une panne</button>}
        {creer && <Link className="btn" to={`/parc/sinistres/nouveau?vehiculeId=${v.id}`}>Déclarer un sinistre</Link>}
        {peut("parc", "supprimer") && actif && <button className="btn danger" onClick={() => setModal({ type: "reforme" })}>Réformer</button>}
        {peut("parc", "supprimer") && actif && data.affectations.length === 0 && data.pleins.length === 0 && data.ordres.length === 0 && <button className="btn danger" onClick={async () => {
          if (await action(() => api.del(`/parc/vehicules/${v.id}`), setErr, "Supprimer ce véhicule saisi par erreur ?")) nav("/parc/vehicules");
        }}>Supprimer</button>}
      </PageHeader>
      <ParcNav />
      <Erreur msg={err} />
      <div className="kpis">
        <div className="kpi"><span>Kilométrage</span><b>{km(v.km)}</b>{v.kmLe && <small className="aide">{`relevé le ${date(v.kmLe)}`}</small>}</div>
        <div className="kpi"><span>Affectation</span><b data-no-i18n>{data.affectation ? (data.affectation.employe ?? data.affectation.service ?? "Pool") : "—"}</b>
          {data.affectation && <small className="aide">{`${AFFECTATIONS[data.affectation.type]} depuis le ${date(data.affectation.debut)}`}</small>}</div>
        <div className="kpi"><span>Consommation moyenne</span><b>{data.consommationMoyenne != null ? `${qte(data.consommationMoyenne)} L/100` : "—"}</b>
          {v.consommationReference && <small className="aide">{`référence ${qte(v.consommationReference)}`}</small>}</div>
        <div className="kpi"><span>Coût de possession</span><b>{money(c.total)}</b>{c.coutKm != null && <small className="aide">{`${money(c.coutKm)} par km`}</small>}</div>
      </div>
      {data.affectation && data.permis?.expiration && data.permis.expiration < today() && <Info>{`Le permis du conducteur a expiré le ${date(data.permis.expiration)}.`}</Info>}
      {data.affectation?.employeId && !data.permis && <Info>Le conducteur affecté n'a pas de permis enregistré.</Info>}
      {!actif && <Info>{`Réformé le ${date(v.dateReforme)} (${REFORMES[v.typeReforme] ?? v.typeReforme}) à ${km(v.kmReforme)}`}{v.prixCession ? <>{" · "}{`cédé ${money(v.prixCession)}`}</> : null}{" : "}<span data-no-i18n>{v.motifReforme ?? ""}</span></Info>}
      <div className="onglets">{onglets.map(([k, l]) => <button key={k} className={onglet === k ? "actif" : ""} onClick={() => setOnglet(k)}>{l}</button>)}</div>
      {onglet === "fiche" && (
        <div className="gmao-grille">
          <div className="carte"><h2>Identification</h2><dl className="gmao-dl">
            <dt>Immatriculation</dt><dd className="parc-immat" data-no-i18n>{v.immatriculation}</dd><dt>VIN</dt><dd data-no-i18n>{v.vin ?? "—"}</dd>
            <dt>Marque · modèle</dt><dd data-no-i18n>{[v.marque, v.modele, v.finition].filter(Boolean).join(" · ")}</dd>
            <dt>Catégorie · énergie</dt><dd>{`${CATEGORIES[v.categorie]} · ${ENERGIES[v.energie]}`}</dd>
            <dt>Puissance fiscale</dt><dd>{v.puissanceFiscale ? `${v.puissanceFiscale} CV` : "—"}</dd>
            {v.cylindree && <><dt>Cylindrée</dt><dd>{`${qte(v.cylindree)} cm³`}</dd></>}
            <dt>Places · PTAC</dt><dd>{`${v.places ?? "—"} · ${v.ptac ? `${qte(v.ptac)} kg` : "—"}`}</dd>
            {v.couleur && <><dt>Couleur</dt><dd data-no-i18n>{v.couleur}</dd></>}
            <dt>Permis exigé</dt><dd>{v.permisExige ?? "—"}</dd>
          </dl></div>
          <div className="carte"><h2>Carte grise</h2><dl className="gmao-dl">
            <dt>N° de carte grise</dt><dd data-no-i18n>{v.numeroCarteGrise ?? "—"}</dd><dt>Établie le</dt><dd>{date(v.carteGriseLe) || "—"}</dd>
            <dt>1re mise en circulation</dt><dd>{date(v.datePremiereCirculation) || "—"}</dd>
            <dt>Réservoir</dt><dd>{v.reservoir ? `${qte(v.reservoir)} L` : "—"}</dd><dt>Consommation de référence</dt><dd>{v.consommationReference ? `${qte(v.consommationReference)} L/100 km` : "—"}</dd>
          </dl></div>
          <div className="carte"><h2>Acquisition et propriété</h2><dl className="gmao-dl">
            <dt>Régime</dt><dd>{PROPRIETES[v.propriete]}</dd>
            {v.propriete === "Propriete" ? <>
              <dt>Acquis le</dt><dd>{date(v.dateAcquisition) || "—"}</dd><dt>Fournisseur</dt><dd data-no-i18n>{v.fournisseur ?? "—"}</dd>
              <dt>Coût d'acquisition</dt><dd>{money(v.coutAcquisition)}{v.factureAchatId && <> · <Link to={`/achats/factures/${v.factureAchatId}`}>facture</Link></>}</dd>
            </> : <>
              <dt>Loueur</dt><dd data-no-i18n>{v.loueur ?? "—"}</dd><dt>Contrat</dt><dd data-no-i18n>{v.contratLocation ?? "—"}</dd>
              <dt>Période</dt><dd>{`${date(v.debutLocation) || "—"} → ${date(v.finLocation) || "—"}`}</dd><dt>Loyer mensuel</dt><dd>{money(v.loyerMensuel)}</dd>
              {v.kmContractuel && <><dt>Kilométrage contractuel</dt><dd>{km(v.kmContractuel)}</dd></>}
            </>}
            <dt>Mise en service</dt><dd>{date(v.dateMiseEnService) || "—"}</dd><dt>Fin de garantie</dt><dd>{date(v.finGarantie) || "—"}</dd>
          </dl></div>
          <div className="carte"><h2>Usage</h2><dl className="gmao-dl">
            <dt>Site</dt><dd data-no-i18n>{v.site}</dd>{v.localisation && <><dt>Emplacement</dt><dd data-no-i18n>{v.localisation}</dd></>}
            <dt>Gestionnaire</dt><dd data-no-i18n>{v.gestionnaire ?? "—"}</dd>
            <dt>Pool (réservation)</dt><dd>{v.pool ? "Oui" : "Non"}</dd><dt>Usage personnel</dt><dd>{v.usagePersonnel ? "Autorisé" : "Non"}</dd>
            <dt>Équipement GMAO</dt><dd>{peut("gmao") ? <Link to={`/gmao/equipements/${v.equipementId}`}>{v.code}</Link> : v.code}</dd>
            {data.cartes.length > 0 && <><dt>Cartes carburant</dt><dd data-no-i18n>{data.cartes.map((x: any) => x.numero).join(", ")}</dd></>}
          </dl>
          {v.notes && <p className="pre" data-no-i18n>{v.notes}</p>}</div>
          {ctx?.immoActive && <ImmoEquipement equipementId={v.equipementId} reforme={!actif} />}
        </div>
      )}
      {onglet === "carnet" && <CarnetVehicule id={v.id} />}
      {onglet === "affectations" && (
        <table className="table">
          <thead><tr><th>Du</th><th>Au</th><th>Affectation</th><th className="num">Km départ</th><th className="num">Km retour</th><th className="num">Parcourus</th><th>État</th><th>Motif</th></tr></thead>
          <tbody>{data.affectations.map((a: any) => <tr key={a.id}><td>{dateHeure(a.debut)}</td><td>{a.fin ? dateHeure(a.fin) : <Badge statut="EnCours" libelle="En cours" />}</td>
            <td>{AFFECTATIONS[a.type]}<br /><span data-no-i18n>{a.employe ?? a.service ?? ""}</span></td><td className="num">{km(a.kmDebut)}</td><td className="num">{km(a.kmFin)}</td>
            <td className="num">{a.kmFin != null && a.kmDebut != null ? km(a.kmFin - a.kmDebut) : ""}</td>
            <td><small className="pre" data-no-i18n>{[a.etatDepart, a.etatRetour].filter(Boolean).join(" → ")}</small></td><td data-no-i18n>{a.motif}</td></tr>)}
            {data.affectations.length === 0 && <tr><td colSpan={8} className="vide">Jamais affecté.</td></tr>}</tbody>
        </table>
      )}
      {onglet === "carburant" && <>
        {creer && <p><button className="btn" onClick={() => setModal({ type: "plein" })}>+ Plein</button></p>}
        <TablePleins lignes={data.pleins} avecConso onSupprimer={peut("parc", "supprimer") ? async (p) => { if (await action(() => api.del(`/parc/pleins/${p.id}`), setErr, "Supprimer ce plein ?")) reload(); } : undefined} />
      </>}
      {onglet === "entretien" && (
        <div className="gmao-grille">
          <div className="carte"><h2>Plans d'entretien (GMAO)</h2>
            {data.plans.length === 0 ? <p className="aide">Aucun plan préventif : vidange, révision, pneus, freins se planifient par date ou par kilométrage.</p> :
              <table className="table"><tbody>{data.plans.map((p: any) => <tr key={p.id}><td>{peut("gmao") ? <Link to={`/gmao/plans/${p.id}`}>{p.code}</Link> : p.code}</td><td data-no-i18n>{p.libelle}</td>
                <td>{p.prochaineDate && date(p.prochaineDate)}{p.prochainCompteur != null && ` ${km(p.prochainCompteur)}`}</td></tr>)}</tbody></table>}
            {peut("gmao", "creer") && ctx?.gmaoActive && <Link className="btn" to={`/gmao/plans/nouveau?equipement=${v.equipementId}`}>+ Plan d'entretien</Link>}
          </div>
          <div className="carte"><h2>Ordres de travail</h2>
            <table className="table"><thead><tr><th>N°</th><th>Intervention</th><th>Date</th><th>État</th><th className="num">Coût</th></tr></thead>
              <tbody>{data.ordres.map((o: any) => <tr key={o.id}><td>{peut("gmao") ? <Link to={`/gmao/ordres/${o.id}`}>{o.numero}</Link> : o.numero}</td><td data-no-i18n>{o.titre}</td>
                <td>{date(o.fin ?? o.datePrevue)}</td><td>{STATUTS_OT[o.statut] ?? o.statut}</td><td className="num">{money(o.coutTotal)}</td></tr>)}
                {data.ordres.length === 0 && <tr><td colSpan={5} className="vide">Aucune intervention.</td></tr>}</tbody></table>
          </div>
          <div className="carte"><h2>Relevés de kilométrage</h2>
            <table className="table"><tbody>{data.releves.map((r: any, i: number) => <tr key={i}><td>{dateHeure(r.date)}</td><td className="num">{km(r.valeur)}</td><td data-no-i18n>{r.notes}</td></tr>)}</tbody></table>
          </div>
        </div>
      )}
      {onglet === "echeances" && (
        <div className="gmao-grille">
          <div className="carte"><h2>Assurances</h2>
            <table className="table"><thead><tr><th>Assureur</th><th>Police</th><th>Période</th><th className="num">Prime</th><th></th></tr></thead>
              <tbody>{data.assurances.map((a: any) => <tr key={a.id} className={a.renouvelee ? "parc-passe" : ""}><td data-no-i18n>{a.assureur}</td>
                <td><span data-no-i18n>{a.numeroPolice}</span><br /><small>{FORMULES[a.formule]}{a.franchise > 0 && ` · franchise ${money(a.franchise)}`}</small></td>
                <td>{`${date(a.debut)} → ${date(a.fin)}`}</td><td className="num">{money(a.prime)}</td>
                <td>{modif && <button className="btn lien" onClick={() => setModal({ type: "assurance", x: a })}>Modifier</button>}</td></tr>)}
                {data.assurances.length === 0 && <tr><td colSpan={5} className="vide">Aucun contrat d'assurance.</td></tr>}</tbody></table>
            {creer && <button className="btn" onClick={() => setModal({ type: "assurance" })}>+ Contrat d'assurance</button>}
          </div>
          <div className="carte"><h2>Échéances réglementaires</h2>
            <table className="table"><thead><tr><th>Objet</th><th>Validité</th><th className="num">Montant</th><th>Référence</th><th></th></tr></thead>
              <tbody>{data.echeances.map((e: any) => <tr key={e.id} className={e.renouvelee ? "parc-passe" : ""}><td>{ECHEANCES[e.type]}{e.libelle && <small className="aide" data-no-i18n>{` ${e.libelle}`}</small>}</td>
                <td>{`${date(e.debut) || "…"} → ${date(e.fin)}`}</td><td className="num">{money(e.montant)}</td><td data-no-i18n>{e.reference}</td>
                <td>{modif && <button className="btn lien" onClick={() => setModal({ type: "echeance", x: e })}>Modifier</button>}</td></tr>)}
                {data.echeances.length === 0 && <tr><td colSpan={5} className="vide">Aucune échéance enregistrée.</td></tr>}</tbody></table>
            {creer && <button className="btn" onClick={() => setModal({ type: "echeance" })}>+ Échéance (vignette, visite technique…)</button>}
          </div>
        </div>
      )}
      {onglet === "sinistres" && (
        <table className="table"><thead><tr><th>N°</th><th>Date</th><th>Nature</th><th>Conducteur</th><th>Responsabilité</th><th className="num">Dégâts</th><th className="num">Indemnité</th><th>État</th></tr></thead>
          <tbody>{data.sinistres.map((s: any) => <tr key={s.id} className="clic" onClick={() => nav(`/parc/sinistres/${s.id}`)}><td>{s.numero}</td><td>{dateHeure(s.date)}</td><td>{TYPES_SINISTRE[s.type]}</td>
            <td data-no-i18n>{s.conducteur}</td><td>{RESPONSABILITES[s.responsabilite]}</td><td className="num">{money(s.montantDegats)}</td><td className="num">{money(s.indemnite)}</td><td>{badge(s.statut, STATUTS_SINISTRE)}</td></tr>)}
            {data.sinistres.length === 0 && <tr><td colSpan={8} className="vide">Aucun sinistre.</td></tr>}</tbody></table>
      )}
      {onglet === "depenses" && <>
        {creer && <p><button className="btn" onClick={() => setModal({ type: "depense" })}>+ Dépense</button></p>}
        <TableDepenses lignes={data.depenses} onModifier={modif ? (d) => setModal({ type: "depense", x: d }) : undefined} />
      </>}
      {onglet === "couts" && <TableCouts c={c} titre="Depuis l'entrée au parc" />}
      {onglet === "documents" && <PiecesJointes entite="Vehicule" id={v.id} lectureSeule={!actif} />}
      {modal?.type === "affecter" && <ModalAffecter v={v} ctx={ctx} onClose={fermer} />}
      {modal?.type === "fin" && <ModalFinAffectation v={v} a={data.affectation} onClose={fermer} />}
      {modal?.type === "km" && <ModalKm v={v} onClose={fermer} />}
      {modal?.type === "plein" && <ModalPlein ctx={ctx} vehiculeId={v.id} onClose={fermer} />}
      {modal?.type === "echeance" && <ModalEcheance vehiculeId={v.id} e={modal.x} onClose={fermer} />}
      {modal?.type === "assurance" && <ModalAssurance vehiculeId={v.id} a={modal.x} onClose={fermer} />}
      {modal?.type === "depense" && <ModalDepense ctx={ctx} vehiculeId={v.id} d={modal.x} onClose={fermer} />}
      {modal?.type === "panne" && <ModalPanne v={v} onClose={fermer} />}
      {modal?.type === "reforme" && <ModalReforme v={v} onClose={fermer} />}
    </>
  );
}

function CarnetVehicule({ id }: { id: number }) {
  const { data } = useLoad<any[]>(`/parc/vehicules/${id}/carnet`, [id]);
  const [types, setTypes] = useState<string[]>([]);
  const presents = useMemo(() => [...new Set((data ?? []).map((x) => x.type))], [data]);
  const lignes = (data ?? []).filter((x) => types.length === 0 || types.includes(x.type));
  return (
    <>
      <div className="filtres parc-types">{presents.map((t) => <label key={t}><input type="checkbox" checked={types.includes(t)} onChange={(e) => setTypes(e.target.checked ? [...types, t] : types.filter((x) => x !== t))} /> {CARNET[t] ?? t}</label>)}</div>
      <ol className="parc-carnet">
        {lignes.map((x, i) => <li key={i} className={`parc-c-${x.type}`}>
          <time>{dateHeure(x.date)}</time><b>{CARNET[x.type] ?? x.type}</b>
          <span data-no-i18n>{x.lien ? <Link to={x.lien}>{x.libelle}</Link> : x.libelle}</span>
          <small>{[x.km != null ? km(x.km) : null, x.montant != null ? money(x.montant) : null].filter(Boolean).join(" · ")}</small>
        </li>)}
        {data && lignes.length === 0 && <li className="vide">Aucun événement.</li>}
      </ol>
    </>
  );
}

function TablePleins({ lignes, avecConso, avecVehicule, onSupprimer }: { lignes: any[]; avecConso?: boolean; avecVehicule?: boolean; onSupprimer?: (p: any) => void }) {
  return (
    <table className="table">
      <thead><tr><th>Date</th>{avecVehicule && <th>Véhicule</th>}<th className="num">Kilométrage</th><th className="num">Litres</th><th className="num">Prix / L</th><th className="num">Montant</th>
        {avecConso && <th className="num">L/100 km</th>}<th>Station · paiement</th><th>Conducteur</th><th>Contrôle</th>{onSupprimer && <th />}</tr></thead>
      <tbody>{lignes.map((p) => <tr key={p.id} className={p.anomalies ? "parc-anomalie" : ""}><td>{dateHeure(p.date)}</td>
        {avecVehicule && <td><Link to={`/parc/vehicules/${p.vehiculeId}`} className="parc-immat" data-no-i18n>{p.immatriculation}</Link></td>}
        <td className="num">{km(p.kilometrage)}</td><td className="num">{qte(p.litres)}{!p.pleinComplet && <small className="aide"> partiel</small>}</td>
        <td className="num">{money(p.prixLitre)}</td><td className="num">{money(p.montant)}</td>{avecConso && <td className="num">{p.consommation != null ? qte(p.consommation) : ""}</td>}
        <td><span data-no-i18n>{p.station}</span><br /><small>{MODES[p.mode]}{p.carte && <span data-no-i18n>{` ${p.carte}`}</span>}</small></td>
        <td data-no-i18n>{p.conducteur}</td><td>{p.anomalies ? <small className="rouge" data-no-i18n>{p.anomalies}</small> : <small className="aide">OK</small>}</td>
        {onSupprimer && <td><button className="btn lien" aria-label="Supprimer" onClick={() => onSupprimer(p)}>✕</button></td>}</tr>)}
        {lignes.length === 0 && <tr><td colSpan={10} className="vide">Aucun plein.</td></tr>}</tbody>
    </table>
  );
}

function TableDepenses({ lignes, avecVehicule, onModifier }: { lignes: any[]; avecVehicule?: boolean; onModifier?: (d: any) => void }) {
  return (
    <table className="table">
      <thead><tr><th>Date</th>{avecVehicule && <th>Véhicule</th>}<th>Nature</th><th>Libellé</th><th>Fournisseur</th><th>Conducteur</th><th className="num">Montant</th>{onModifier && <th />}</tr></thead>
      <tbody>{lignes.map((d) => <tr key={d.id}><td>{date(d.date)}</td>{avecVehicule && <td><Link to={`/parc/vehicules/${d.vehiculeId}`} className="parc-immat" data-no-i18n>{d.immatriculation}</Link></td>}
        <td>{DEPENSES[d.type]}</td><td><span data-no-i18n>{d.libelle}</span>{d.reference && <small className="aide" data-no-i18n>{` ${d.reference}`}</small>}</td>
        <td data-no-i18n>{d.fournisseur}</td><td><span data-no-i18n>{d.conducteur}</span>{d.imputeeConducteur && <small className="aide"> imputée</small>}</td>
        <td className="num">{money(d.montant)}</td>{onModifier && <td><button className="btn lien" onClick={() => onModifier(d)}>Modifier</button></td>}</tr>)}
        {lignes.length === 0 && <tr><td colSpan={8} className="vide">Aucune dépense.</td></tr>}</tbody>
    </table>
  );
}

function TableCouts({ c, titre }: { c: any; titre: string }) {
  const postes: [string, string][] = [["carburant", "Carburant"], ["entretien", "Entretien et réparations (GMAO)"], ["depenses", "Dépenses directes"], ["assurance", "Assurance"],
    ["taxes", "Taxes et échéances réglementaires"], ["location", "Loyers"], ["sinistres", "Sinistres (reste à charge net)"], ["amortissement", "Amortissement"]];
  return (
    <div className="carte"><h2>{titre}</h2>
      <table className="table"><tbody>{postes.map(([k, l]) => <tr key={k}><td>{l}</td><td className="num">{money(c[k])}</td><td className="num">{c.total ? `${qte(Math.round(c[k] / c.total * 1000) / 10)} %` : ""}</td></tr>)}
        <tr className="total"><td>Coût total de possession</td><td className="num">{money(c.total)}</td><td /></tr></tbody></table>
      <p className="aide">{`${km(c.km)} parcourus`}{c.coutKm != null && <>{" · "}{`${money(c.coutKm)} par km`}</>}{c.consommation != null && <>{" · "}{`${qte(c.consommation)} L/100 km`}</>}{" · "}{`${qte(c.litres)} L`}</p>
    </div>
  );
}

// ───────────────────────── Actions de la fiche ─────────────────────────

function ModalAffecter({ v, ctx, onClose }: { v: any; ctx: any; onClose: (ok: boolean) => void }) {
  const [s, setS] = useState<any>({ type: "Nominative", employeId: "", serviceId: "", debut: maintenantLocal(), km: v.km, etat: "", motif: "" });
  const [err, setErr] = useState<string | null>(null);
  const emp = ctx?.employes?.find((e: any) => e.id === Number(s.employeId));
  return (
    <Modal titre={`Affecter ${v.immatriculation}`} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <p className="aide">L'affectation en cours est close à la même date. Le permis du conducteur est contrôlé (validité et catégorie).</p>
      <div className="form-grille">
        <Field label="Type"><select value={s.type} onChange={(e) => setS({ ...s, type: e.target.value })}>{Object.entries(AFFECTATIONS).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></Field>
        {s.type !== "Pool" && <Field label={s.type === "Nominative" ? "Conducteur *" : "Conducteur principal"}><select value={s.employeId} onChange={(e) => setS({ ...s, employeId: e.target.value })}><Options items={ctx?.employes} label="nom" /></select></Field>}
        {s.type !== "Pool" && <Field label={s.type === "Service" ? "Service *" : "Service"}><select value={s.serviceId} onChange={(e) => setS({ ...s, serviceId: e.target.value })}><Options items={ctx?.services} /></select></Field>}
        <Field label="Remise le"><input type="datetime-local" value={s.debut} onChange={(e) => setS({ ...s, debut: e.target.value })} /></Field>
        <Field label="Kilométrage à la remise"><input type="number" min={0} value={s.km} onChange={(e) => setS({ ...s, km: Number(e.target.value) })} /></Field>
        <Field label="État du véhicule (PV de remise)" large><textarea rows={2} value={s.etat} onChange={(e) => setS({ ...s, etat: e.target.value })} placeholder="Carrosserie, pneus, niveau de carburant, accessoires remis…" /></Field>
        <Field label="Motif" large><input value={s.motif} onChange={(e) => setS({ ...s, motif: e.target.value })} /></Field>
      </div>
      {emp && (emp.permis ? <p className="aide">{`Permis ${emp.permis.categories}`}{emp.permis.expiration ? <>{" · "}{`valable jusqu'au ${date(emp.permis.expiration)}`}</> : null}{" · "}{`catégorie exigée : ${v.permisExige ?? "—"}`}</p>
        : <p className="rouge">Aucun permis enregistré pour ce conducteur (Parc automobile › Conducteurs).</p>)}
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          if (await action(() => api.post(`/parc/vehicules/${v.id}/affectation`, { type: s.type, employeId: s.employeId ? Number(s.employeId) : null, serviceId: s.serviceId ? Number(s.serviceId) : null,
            debut: iso(s.debut), km: s.km, etat: s.etat || null, motif: s.motif || null, version: v.version }), setErr)) onClose(true);
        }}>Affecter</button></div>
    </Modal>
  );
}

function ModalFinAffectation({ v, a, onClose }: { v: any; a: any; onClose: (ok: boolean) => void }) {
  const [s, setS] = useState<any>({ date: maintenantLocal(), km: v.km, etat: "" });
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre={`Retour du véhicule ${v.immatriculation}`} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <p data-no-i18n>{a.employe ?? a.service ?? ""}</p>
      <div className="form-grille">
        <Field label="Rendu le"><input type="datetime-local" value={s.date} onChange={(e) => setS({ ...s, date: e.target.value })} /></Field>
        <Field label="Kilométrage au retour" aide={a.kmDebut != null ? `Remise : ${km(a.kmDebut)}` : undefined}><input type="number" min={0} value={s.km} onChange={(e) => setS({ ...s, km: Number(e.target.value) })} /></Field>
        <Field label="État au retour" large><textarea rows={2} value={s.etat} onChange={(e) => setS({ ...s, etat: e.target.value })} /></Field>
      </div>
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => { if (await action(() => api.post(`/parc/vehicules/${v.id}/fin-affectation`, { date: iso(s.date), km: s.km, etat: s.etat || null, version: v.version }), setErr)) onClose(true); }}>Enregistrer le retour</button></div>
    </Modal>
  );
}

function ModalKm({ v, onClose }: { v: any; onClose: (ok: boolean) => void }) {
  const [s, setS] = useState<any>({ km: v.km, date: maintenantLocal(), notes: "" });
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre={`Kilométrage — ${v.immatriculation}`} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <p className="aide">Le relevé met à jour le compteur de l'équipement GMAO : il déclenche les entretiens préventifs planifiés au kilométrage.</p>
      <div className="form-grille">
        <Field label="Kilométrage" aide={`Actuel : ${km(v.km)}`}><input type="number" min={v.km} value={s.km} onChange={(e) => setS({ ...s, km: Number(e.target.value) })} /></Field>
        <Field label="Relevé le"><input type="datetime-local" value={s.date} onChange={(e) => setS({ ...s, date: e.target.value })} /></Field>
        <Field label="Note" large><input value={s.notes} onChange={(e) => setS({ ...s, notes: e.target.value })} /></Field>
      </div>
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => { if (await action(() => api.post(`/parc/vehicules/${v.id}/kilometrage`, { km: s.km, date: iso(s.date), notes: s.notes || null }), setErr)) onClose(true); }}>Enregistrer</button></div>
    </Modal>
  );
}

export function ModalPlein({ ctx, vehiculeId, onClose }: { ctx: any; vehiculeId?: number; onClose: (ok: boolean) => void }) {
  const [s, setS] = useState<any>({ vehiculeId: vehiculeId ?? "", date: maintenantLocal(), kilometrage: "", litres: "", prixLitre: "", montant: "", pleinComplet: true, station: "", mode: "Carte", carteId: "", reference: "", conducteurId: "" });
  const [err, setErr] = useState<string | null>(null);
  const v = ctx?.vehicules?.find((x: any) => x.id === Number(s.vehiculeId));
  useEffect(() => { const c = ctx?.cartes?.find((x: any) => x.vehiculeId === Number(s.vehiculeId)); if (c && !s.carteId) setS((x: any) => ({ ...x, carteId: c.id })); }, [s.vehiculeId, ctx]);
  const montant = s.montant !== "" ? Number(s.montant) : s.prixLitre !== "" && s.litres !== "" ? Number(s.prixLitre) * Number(s.litres) : null;
  return (
    <Modal titre="Plein de carburant" onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <div className="form-grille">
        {!vehiculeId && <Field label="Véhicule *"><select value={s.vehiculeId} onChange={(e) => setS({ ...s, vehiculeId: e.target.value, carteId: "" })}><Options items={ctx?.vehicules} /></select></Field>}
        <Field label="Date"><input type="datetime-local" value={s.date} onChange={(e) => setS({ ...s, date: e.target.value })} /></Field>
        <Field label="Kilométrage *"><input type="number" min={0} value={s.kilometrage} onChange={(e) => setS({ ...s, kilometrage: e.target.value })} /></Field>
        <Field label="Litres *" aide={v?.reservoir ? `Réservoir : ${qte(v.reservoir)} L` : undefined}><input type="number" step="0.01" min={0} value={s.litres} onChange={(e) => setS({ ...s, litres: e.target.value })} /></Field>
        <Field label="Prix au litre"><input type="number" step="0.001" min={0} value={s.prixLitre} onChange={(e) => setS({ ...s, prixLitre: e.target.value })} /></Field>
        <Field label="Montant TTC" aide="L'un ou l'autre suffit"><input type="number" step="0.001" min={0} value={s.montant} onChange={(e) => setS({ ...s, montant: e.target.value })} placeholder={montant != null ? String(Math.round(montant * 1000) / 1000) : ""} /></Field>
        <div className="field checks"><span>Plein</span><label><input type="checkbox" checked={s.pleinComplet} onChange={(e) => setS({ ...s, pleinComplet: e.target.checked })} /> Réservoir rempli (mesure de la consommation)</label></div>
        <Field label="Paiement"><select value={s.mode} onChange={(e) => setS({ ...s, mode: e.target.value })}>{Object.entries(MODES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></Field>
        {s.mode === "Carte" && <Field label="Carte"><select value={s.carteId} onChange={(e) => setS({ ...s, carteId: e.target.value })}><Options items={ctx?.cartes} label={(c: any) => `${c.numero}${c.fournisseur ? ` — ${c.fournisseur}` : ""}`} /></select></Field>}
        <Field label="Station"><input value={s.station} onChange={(e) => setS({ ...s, station: e.target.value })} /></Field>
        <Field label="Référence (ticket, bon)"><input value={s.reference} onChange={(e) => setS({ ...s, reference: e.target.value })} /></Field>
        <Field label="Conducteur" aide="Vide : celui qui a le véhicule à cette date"><select value={s.conducteurId} onChange={(e) => setS({ ...s, conducteurId: e.target.value })}><Options items={ctx?.employes} label="nom" /></select></Field>
      </div>
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          const r: any = await action(() => api.post("/parc/pleins", {
            vehiculeId: Number(s.vehiculeId), date: iso(s.date), kilometrage: Number(s.kilometrage), litres: Number(s.litres), prixLitre: s.prixLitre === "" ? null : Number(s.prixLitre),
            montant: s.montant === "" ? null : Number(s.montant), pleinComplet: s.pleinComplet, station: s.station || null, mode: s.mode, carteId: s.mode === "Carte" && s.carteId ? Number(s.carteId) : null,
            reference: s.reference || null, conducteurId: s.conducteurId ? Number(s.conducteurId) : null,
          }), setErr);
          if (r) { if (r.anomalies) window.alert(`Plein enregistré avec une anomalie : ${r.anomalies}`); onClose(true); }
        }}>Enregistrer</button></div>
    </Modal>
  );
}

function ModalEcheance({ vehiculeId, e, onClose }: { vehiculeId: number; e?: any; onClose: (ok: boolean) => void }) {
  const [s, setS] = useState<any>(e ? { ...e, debut: e.debut ?? "", libelle: e.libelle ?? "", reference: e.reference ?? "", organisme: e.organisme ?? "", notes: e.notes ?? "" }
    : { type: "Vignette", libelle: "", debut: today(), fin: addDays(today(), 365), montant: 0, reference: "", organisme: "", notes: "" });
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre={e ? "Échéance" : "Nouvelle échéance"} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      {!e && <p className="aide">Une nouvelle échéance du même type remplace la précédente : celle-ci n'alerte plus.</p>}
      <div className="form-grille">
        <Field label="Objet"><select value={s.type} onChange={(x) => setS({ ...s, type: x.target.value })}>{["Vignette", "VisiteTechnique", "CarteGrise", "AutorisationTransport", "Tachygraphe", "Extincteur", "ControlePollution", "Autre"].map((k) => <option key={k} value={k}>{ECHEANCES[k]}</option>)}</select></Field>
        <Field label={s.type === "Autre" ? "Libellé *" : "Précision"}><input value={s.libelle} onChange={(x) => setS({ ...s, libelle: x.target.value })} /></Field>
        <Field label="Valable du"><input type="date" value={s.debut} onChange={(x) => setS({ ...s, debut: x.target.value })} /></Field>
        <Field label="Jusqu'au *"><input type="date" value={s.fin} onChange={(x) => setS({ ...s, fin: x.target.value })} /></Field>
        <Field label="Montant payé"><input type="number" step="0.001" min={0} value={s.montant} onChange={(x) => setS({ ...s, montant: Number(x.target.value) })} /></Field>
        <Field label="Référence (quittance, PV)"><input value={s.reference} onChange={(x) => setS({ ...s, reference: x.target.value })} /></Field>
        <Field label="Organisme (centre de visite, recette…)" large><input value={s.organisme} onChange={(x) => setS({ ...s, organisme: x.target.value })} /></Field>
      </div>
      <div className="actions">
        {e && <button className="btn danger" onClick={async () => { if (await action(() => api.del(`/parc/echeances/${e.id}`), setErr, "Supprimer cette échéance ?")) onClose(true); }}>Supprimer</button>}
        <span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          const corps = { vehiculeId, type: s.type, libelle: s.libelle || null, debut: s.debut || null, fin: s.fin, montant: s.montant, reference: s.reference || null, organisme: s.organisme || null, notes: s.notes || null };
          if (await action(() => e ? api.put(`/parc/echeances/${e.id}`, corps) : api.post("/parc/echeances", corps), setErr)) onClose(true);
        }}>Enregistrer</button></div>
    </Modal>
  );
}

function ModalAssurance({ vehiculeId, a, onClose }: { vehiculeId: number; a?: any; onClose: (ok: boolean) => void }) {
  const [s, setS] = useState<any>(a ? { ...a, nomAssureur: a.nomAssureur ?? "", garanties: a.garanties ?? "", attestation: a.attestation ?? "", intermediaire: a.intermediaire ?? "" }
    : { assureurId: null, nomAssureur: "", numeroPolice: "", formule: "TousRisques", debut: today(), fin: addDays(addDays(today(), 365), -1), prime: 0, franchise: 0, garanties: "", attestation: "", intermediaire: "" });
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre={a ? "Contrat d'assurance" : "Nouveau contrat d'assurance"} onClose={() => onClose(false)} large>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Assureur (fiche tiers)"><TierPicker value={s.assureurId} type="fournisseur" label={a?.assureur} onChange={(t) => setS({ ...s, assureurId: t?.id ?? null })} /></Field>
        <Field label="ou nom de l'assureur"><input value={s.nomAssureur} onChange={(x) => setS({ ...s, nomAssureur: x.target.value })} /></Field>
        <Field label="N° de police *"><input value={s.numeroPolice} onChange={(x) => setS({ ...s, numeroPolice: x.target.value })} /></Field>
        <Field label="Formule"><select value={s.formule} onChange={(x) => setS({ ...s, formule: x.target.value })}>{Object.entries(FORMULES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></Field>
        <Field label="Du"><input type="date" value={s.debut} onChange={(x) => setS({ ...s, debut: x.target.value })} /></Field>
        <Field label="Au"><input type="date" value={s.fin} onChange={(x) => setS({ ...s, fin: x.target.value })} /></Field>
        <Field label="Prime TTC"><input type="number" step="0.001" min={0} value={s.prime} onChange={(x) => setS({ ...s, prime: Number(x.target.value) })} /></Field>
        <Field label="Franchise"><input type="number" step="0.001" min={0} value={s.franchise} onChange={(x) => setS({ ...s, franchise: Number(x.target.value) })} /></Field>
        <Field label="N° d'attestation"><input value={s.attestation} onChange={(x) => setS({ ...s, attestation: x.target.value })} /></Field>
        <Field label="Intermédiaire (agent, courtier)"><input value={s.intermediaire} onChange={(x) => setS({ ...s, intermediaire: x.target.value })} /></Field>
        <Field label="Garanties" large><textarea rows={2} value={s.garanties} onChange={(x) => setS({ ...s, garanties: x.target.value })} placeholder="RC, défense et recours, vol, incendie, bris de glace, dommages, assistance…" /></Field>
      </div>
      <div className="actions">
        {a && <button className="btn danger" onClick={async () => { if (await action(() => api.del(`/parc/assurances/${a.id}`), setErr, "Supprimer ce contrat ?")) onClose(true); }}>Supprimer</button>}
        <span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          const corps = { vehiculeId, assureurId: s.assureurId, nomAssureur: s.nomAssureur || null, numeroPolice: s.numeroPolice, formule: s.formule, debut: s.debut, fin: s.fin, prime: s.prime,
            franchise: s.franchise, garanties: s.garanties || null, attestation: s.attestation || null, intermediaire: s.intermediaire || null };
          if (await action(() => a ? api.put(`/parc/assurances/${a.id}`, corps) : api.post("/parc/assurances", corps), setErr)) onClose(true);
        }}>Enregistrer</button></div>
    </Modal>
  );
}

export function ModalDepense({ ctx, vehiculeId, d, onClose }: { ctx: any; vehiculeId?: number; d?: any; onClose: (ok: boolean) => void }) {
  const [s, setS] = useState<any>(d ? { ...d, vehiculeId: d.vehiculeId ?? vehiculeId, kilometrage: d.kilometrage ?? "", reference: d.reference ?? "", fournisseurId: null, conducteurId: "" }
    : { vehiculeId: vehiculeId ?? "", date: today(), type: "Entretien", libelle: "", montant: 0, kilometrage: "", fournisseurId: null, reference: "", conducteurId: "", imputeeConducteur: false });
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre={d ? "Dépense" : "Nouvelle dépense"} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      {s.type === "Amende" && <p className="aide">Le conducteur est retrouvé d'après l'affectation ou la réservation à la date de l'infraction.</p>}
      <div className="form-grille">
        {!vehiculeId && <Field label="Véhicule *"><select value={s.vehiculeId} onChange={(e) => setS({ ...s, vehiculeId: e.target.value })}><Options items={ctx?.vehicules} /></select></Field>}
        <Field label="Date"><input type="date" value={s.date} onChange={(e) => setS({ ...s, date: e.target.value })} /></Field>
        <Field label="Nature"><select value={s.type} onChange={(e) => setS({ ...s, type: e.target.value })}>{Object.entries(DEPENSES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></Field>
        <Field label="Libellé" large><input value={s.libelle} onChange={(e) => setS({ ...s, libelle: e.target.value })} /></Field>
        <Field label="Montant TTC *"><input type="number" step="0.001" min={0} value={s.montant} onChange={(e) => setS({ ...s, montant: Number(e.target.value) })} /></Field>
        <Field label="Kilométrage"><input type="number" min={0} value={s.kilometrage} onChange={(e) => setS({ ...s, kilometrage: e.target.value })} /></Field>
        <Field label="Fournisseur"><TierPicker value={s.fournisseurId} type="fournisseur" label={d?.fournisseur} onChange={(t) => setS({ ...s, fournisseurId: t?.id ?? null })} /></Field>
        <Field label="Référence"><input value={s.reference} onChange={(e) => setS({ ...s, reference: e.target.value })} /></Field>
        <Field label="Conducteur"><select value={s.conducteurId} onChange={(e) => setS({ ...s, conducteurId: e.target.value })}><Options items={ctx?.employes} label="nom" vide={d?.conducteur ?? "—"} /></select></Field>
        {s.type === "Amende" && <div className="field checks"><span>Imputation</span><label><input type="checkbox" checked={s.imputeeConducteur} onChange={(e) => setS({ ...s, imputeeConducteur: e.target.checked })} /> À la charge du conducteur</label></div>}
      </div>
      <div className="actions">
        {d && <button className="btn danger" onClick={async () => { if (await action(() => api.del(`/parc/depenses/${d.id}`), setErr, "Supprimer cette dépense ?")) onClose(true); }}>Supprimer</button>}
        <span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          const corps = { vehiculeId: Number(s.vehiculeId), date: s.date, type: s.type, libelle: s.libelle || null, montant: s.montant, kilometrage: s.kilometrage === "" ? null : Number(s.kilometrage),
            fournisseurId: s.fournisseurId, factureAchatId: null, reference: s.reference || null, conducteurId: s.conducteurId ? Number(s.conducteurId) : null, imputeeConducteur: s.imputeeConducteur };
          if (await action(() => d ? api.put(`/parc/depenses/${d.id}`, corps) : api.post("/parc/depenses", corps), setErr)) onClose(true);
        }}>Enregistrer</button></div>
    </Modal>
  );
}

function ModalPanne({ v, onClose }: { v: any; onClose: (ok: boolean) => void }) {
  const [s, setS] = useState<any>({ description: "", priorite: "Normale", equipementArrete: false });
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre={`Signaler une panne — ${v.immatriculation}`} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <p className="aide">Une demande d'intervention est envoyée à la maintenance (GMAO).</p>
      <div className="form-grille">
        <Field label="Description de l'anomalie *" large><textarea rows={3} value={s.description} onChange={(e) => setS({ ...s, description: e.target.value })} placeholder="Voyant moteur, bruit au freinage, pneu crevé…" /></Field>
        <Field label="Priorité"><select value={s.priorite} onChange={(e) => setS({ ...s, priorite: e.target.value })}><option value="Basse">Basse</option><option value="Normale">Normale</option><option value="Haute">Haute</option><option value="Urgente">Urgente</option></select></Field>
        <div className="field checks"><span>Véhicule</span><label><input type="checkbox" checked={s.equipementArrete} onChange={(e) => setS({ ...s, equipementArrete: e.target.checked })} /> Immobilisé (ne roule plus)</label></div>
      </div>
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => { if (await action(() => api.post("/gmao/demandes", { equipementId: v.equipementId, ...s }), setErr)) onClose(true); }}>Envoyer à la maintenance</button></div>
    </Modal>
  );
}

function ModalReforme({ v, onClose }: { v: any; onClose: (ok: boolean) => void }) {
  const [s, setS] = useState<any>({ date: today(), type: "Cession", km: v.km, prix: 0, acheteurId: null, motif: "" });
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre={`Réformer ${v.immatriculation}`} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <p className="aide">Fin de vie du véhicule : affectation close, réservations annulées, cartes carburant désactivées, équipement GMAO réformé (plans arrêtés) et, s'il est immobilisé, sortie de l'immobilisation avec son écriture.</p>
      <div className="form-grille">
        <Field label="Date"><input type="date" value={s.date} onChange={(e) => setS({ ...s, date: e.target.value })} /></Field>
        <Field label="Motif de sortie"><select value={s.type} onChange={(e) => setS({ ...s, type: e.target.value })}>{Object.entries(REFORMES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></Field>
        <Field label="Kilométrage final"><input type="number" min={0} value={s.km} onChange={(e) => setS({ ...s, km: Number(e.target.value) })} /></Field>
        {s.type === "Cession" && <Field label="Prix de cession HT *"><input type="number" step="0.001" min={0} value={s.prix} onChange={(e) => setS({ ...s, prix: Number(e.target.value) })} /></Field>}
        {s.type === "Cession" && <Field label="Acheteur" large><TierPicker value={s.acheteurId} onChange={(t) => setS({ ...s, acheteurId: t?.id ?? null })} /></Field>}
        <Field label="Explication *" large><textarea rows={2} value={s.motif} onChange={(e) => setS({ ...s, motif: e.target.value })} placeholder="Kilométrage élevé, coût d'entretien, véhicule accidenté, fin de contrat de location…" /></Field>
      </div>
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn danger" onClick={async () => {
          if (await action(() => api.post(`/parc/vehicules/${v.id}/reforme`, { ...s, prix: s.type === "Cession" ? s.prix : null, acheteurId: s.type === "Cession" ? s.acheteurId : null, version: v.version }), setErr,
            "Réformer ce véhicule ? Cette sortie du parc est définitive.")) onClose(true);
        }}>Réformer</button></div>
    </Modal>
  );
}

// ───────────────────────── Formulaire véhicule ─────────────────────────

export function ParcVehiculeForm() {
  const { id } = useParams();
  const [sp] = useSearchParams();
  const ctx = useContexte();
  const nav = useNavigate();
  const [s, setS] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    (async () => {
      try {
        if (id) {
          const d: any = await api.get(`/parc/vehicules/${id}`);
          const v = d.vehicule;
          setS({ ...v, depotId: v.depotId, loueurNom: v.loueur, fournisseurNom: v.fournisseur, gestionnaireId: v.gestionnaireId ?? "" });
        } else {
          const base: any = {
            immatriculation: "", vin: "", marque: "", modele: "", finition: "", categorie: "Tourisme", energie: "Diesel", depotId: "", puissanceFiscale: "", cylindree: "", places: 5, ptac: "",
            couleur: "", datePremiereCirculation: "", numeroCarteGrise: "", carteGriseLe: "", reservoir: "", consommationReference: "", propriete: "Propriete", loueurId: null,
            contratLocation: "", debutLocation: "", finLocation: "", loyerMensuel: 0, kmContractuel: "", pool: false, usagePersonnel: false, dateAcquisition: today(), fournisseurId: null,
            coutAcquisition: 0, dateMiseEnService: today(), finGarantie: "", dureeVieAnnees: 5, kmInitial: 0, localisation: "", gestionnaireId: "", notes: "", equipementId: null, version: 0,
          };
          const eq = sp.get("equipementId");
          if (eq) {
            const e: any = await api.get(`/gmao/equipements/${eq}`);
            const x = e.equipement ?? e;
            Object.assign(base, { equipementId: Number(eq), marque: x.fabricant ?? "", modele: x.modele ?? "", vin: x.numeroSerie ?? "", depotId: x.depotId, dateAcquisition: x.dateAcquisition ?? "",
              coutAcquisition: x.coutAcquisition ?? 0, dateMiseEnService: x.dateMiseEnService ?? "", finGarantie: x.finGarantie ?? "", kmInitial: x.compteur ?? 0 });
          }
          setS(base);
        }
      } catch (e: any) { setErr(e.message); }
    })();
  }, [id, sp]);
  useEffect(() => { if (s && !s.depotId && ctx?.depots?.length) setS({ ...s, depotId: ctx.depots[0].id }); }, [ctx, s]);
  if (!s) return <><ParcNav /><Erreur msg={err} /></>;
  const set = (k: string, v: any) => setS({ ...s, [k]: v });
  const n = (v: any) => (v === "" || v == null ? null : Number(v));
  /** Entier (CV, places, kg) : arrondi ; cylindrée saisie en litres (1.6) convertie en cm³ (1600). */
  const ent = (v: any) => (n(v) == null ? null : Math.round(Number(v)));
  const cm3 = (v: any) => (n(v) == null ? null : Math.round(Number(v) < 20 ? Number(v) * 1000 : Number(v)));
  const loue = s.propriete !== "Propriete";
  const enregistrer = async () => {
    const corps = {
      ...s, depotId: Number(s.depotId), puissanceFiscale: ent(s.puissanceFiscale), cylindree: cm3(s.cylindree), places: ent(s.places), ptac: ent(s.ptac), reservoir: n(s.reservoir),
      consommationReference: n(s.consommationReference), kmContractuel: n(s.kmContractuel), dureeVieAnnees: ent(s.dureeVieAnnees), kmInitial: n(s.kmInitial),
      gestionnaireId: ent(s.gestionnaireId), datePremiereCirculation: s.datePremiereCirculation || null, carteGriseLe: s.carteGriseLe || null, debutLocation: s.debutLocation || null,
      finLocation: s.finLocation || null, dateAcquisition: loue ? (s.debutLocation || null) : (s.dateAcquisition || null), dateMiseEnService: s.dateMiseEnService || null, finGarantie: s.finGarantie || null,
      vin: s.vin || null, finition: s.finition || null,
    };
    const r: any = await action(() => id ? api.put(`/parc/vehicules/${id}`, corps) : api.post("/parc/vehicules", corps), setErr);
    if (r) nav(`/parc/vehicules/${r.id}`);
  };
  return (
    <>
      <PageHeader titre={id ? `Modifier ${s.immatriculation}` : "Nouveau véhicule"}>
        <button className="btn" onClick={() => nav(-1)}>Annuler</button>
        <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
      </PageHeader>
      <ParcNav />
      <Erreur msg={err} />
      {s.equipementId && !id && <Info>Valeurs reprises de l'équipement GMAO : il devient le véhicule (compteur en km).</Info>}
      {!id && !s.equipementId && <Info>Le véhicule est créé avec son équipement GMAO (famille « Véhicules », compteur en km) : l'entretien se planifie par date ou par kilométrage.</Info>}
      <div className="carte"><h2>Identification</h2>
        <div className="form-grille">
          <Field label="Immatriculation *" aide="Ex. 123 TU 4567, RS 123456"><input value={s.immatriculation} onChange={(e) => set("immatriculation", e.target.value)} /></Field>
          <Field label="VIN (n° de châssis)" aide="17 caractères"><input maxLength={17} value={s.vin ?? ""} onChange={(e) => set("vin", e.target.value.toUpperCase())} /></Field>
          <Field label="Marque *"><input value={s.marque ?? ""} onChange={(e) => set("marque", e.target.value)} /></Field>
          <Field label="Modèle *"><input value={s.modele ?? ""} onChange={(e) => set("modele", e.target.value)} /></Field>
          <Field label="Finition / version"><input value={s.finition ?? ""} onChange={(e) => set("finition", e.target.value)} /></Field>
          <Field label="Catégorie"><select value={s.categorie} onChange={(e) => set("categorie", e.target.value)}>{Object.entries(CATEGORIES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></Field>
          <Field label="Énergie"><select value={s.energie} onChange={(e) => set("energie", e.target.value)}>{Object.entries(ENERGIES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></Field>
          <Field label="Puissance fiscale (CV)"><input type="number" min={0} value={s.puissanceFiscale ?? ""} onChange={(e) => set("puissanceFiscale", e.target.value)} /></Field>
          <Field label="Cylindrée (cm³)" aide="Ex. 1600 (1.6 L est converti en 1600 cm³)"><input type="number" min={0} step="any" value={s.cylindree ?? ""} onChange={(e) => set("cylindree", e.target.value)} /></Field>
          <Field label="Places"><input type="number" min={0} value={s.places ?? ""} onChange={(e) => set("places", e.target.value)} /></Field>
          <Field label="PTAC (kg)"><input type="number" min={0} value={s.ptac ?? ""} onChange={(e) => set("ptac", e.target.value)} /></Field>
          <Field label="Couleur"><input value={s.couleur ?? ""} onChange={(e) => set("couleur", e.target.value)} /></Field>
        </div>
      </div>
      <div className="carte"><h2>Carte grise et consommation</h2>
        <div className="form-grille">
          <Field label="N° de carte grise"><input value={s.numeroCarteGrise ?? ""} onChange={(e) => set("numeroCarteGrise", e.target.value)} /></Field>
          <Field label="Établie le"><input type="date" value={s.carteGriseLe ?? ""} onChange={(e) => set("carteGriseLe", e.target.value)} /></Field>
          <Field label="1re mise en circulation"><input type="date" value={s.datePremiereCirculation ?? ""} onChange={(e) => set("datePremiereCirculation", e.target.value)} /></Field>
          <Field label="Réservoir (L)"><input type="number" min={0} value={s.reservoir ?? ""} onChange={(e) => set("reservoir", e.target.value)} /></Field>
          <Field label="Consommation de référence (L/100 km)"><input type="number" step="0.1" min={0} value={s.consommationReference ?? ""} onChange={(e) => set("consommationReference", e.target.value)} /></Field>
          {!id && <Field label="Kilométrage actuel"><input type="number" min={0} value={s.kmInitial ?? ""} onChange={(e) => set("kmInitial", e.target.value)} /></Field>}
        </div>
      </div>
      <div className="carte"><h2>Acquisition ou location</h2>
        <div className="form-grille">
          <Field label="Régime"><select value={s.propriete} onChange={(e) => set("propriete", e.target.value)}>{Object.entries(PROPRIETES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></Field>
          {!loue ? <>
            <Field label="Date d'acquisition"><input type="date" value={s.dateAcquisition ?? ""} onChange={(e) => set("dateAcquisition", e.target.value)} /></Field>
            <Field label="Fournisseur"><TierPicker value={s.fournisseurId} type="fournisseur" label={s.fournisseurNom} onChange={(t) => set("fournisseurId", t?.id ?? null)} /></Field>
            <Field label="Coût d'acquisition HT"><input type="number" step="0.001" min={0} value={s.coutAcquisition} onChange={(e) => set("coutAcquisition", Number(e.target.value))} /></Field>
          </> : <>
            <Field label="Loueur"><TierPicker value={s.loueurId} type="fournisseur" label={s.loueurNom} onChange={(t) => set("loueurId", t?.id ?? null)} /></Field>
            <Field label="N° de contrat"><input value={s.contratLocation ?? ""} onChange={(e) => set("contratLocation", e.target.value)} /></Field>
            <Field label="Début"><input type="date" value={s.debutLocation ?? ""} onChange={(e) => set("debutLocation", e.target.value)} /></Field>
            <Field label="Fin"><input type="date" value={s.finLocation ?? ""} onChange={(e) => set("finLocation", e.target.value)} /></Field>
            <Field label="Loyer mensuel TTC"><input type="number" step="0.001" min={0} value={s.loyerMensuel} onChange={(e) => set("loyerMensuel", Number(e.target.value))} /></Field>
            <Field label="Kilométrage contractuel"><input type="number" min={0} value={s.kmContractuel ?? ""} onChange={(e) => set("kmContractuel", e.target.value)} /></Field>
          </>}
          <Field label="Mise en service"><input type="date" value={s.dateMiseEnService ?? ""} onChange={(e) => set("dateMiseEnService", e.target.value)} /></Field>
          <Field label="Fin de garantie constructeur"><input type="date" value={s.finGarantie ?? ""} onChange={(e) => set("finGarantie", e.target.value)} /></Field>
          <Field label="Durée d'utilisation prévue (ans)"><input type="number" min={0} value={s.dureeVieAnnees ?? ""} onChange={(e) => set("dureeVieAnnees", e.target.value)} /></Field>
        </div>
      </div>
      <div className="carte"><h2>Usage</h2>
        <div className="form-grille">
          <Field label="Site *"><select value={s.depotId} onChange={(e) => set("depotId", e.target.value)}><Options items={ctx?.depots} label="nom" vide={false} /></select></Field>
          <Field label="Emplacement (parking)"><input value={s.localisation ?? ""} onChange={(e) => set("localisation", e.target.value)} /></Field>
          <Field label="Gestionnaire du véhicule"><select value={s.gestionnaireId} onChange={(e) => set("gestionnaireId", e.target.value)}><Options items={ctx?.employes} label="nom" /></select></Field>
          <div className="field checks"><span>Réservation</span><label><input type="checkbox" checked={s.pool} onChange={(e) => set("pool", e.target.checked)} /> Véhicule de pool (réservable)</label></div>
          <div className="field checks"><span>Usage personnel</span><label><input type="checkbox" checked={s.usagePersonnel} onChange={(e) => set("usagePersonnel", e.target.checked)} /> Autorisé (avantage en nature)</label></div>
          <Field label="Notes" large><textarea rows={2} value={s.notes ?? ""} onChange={(e) => set("notes", e.target.value)} /></Field>
        </div>
      </div>
    </>
  );
}

// ───────────────────────── Carburant ─────────────────────────

export function ParcCarburant() {
  const ctx = useContexte();
  const [sp] = useSearchParams();
  const [onglet, setOnglet] = useState("pleins");
  const [f, setF] = useState<any>({ vehiculeId: "", du: addDays(today(), -30), au: today(), anomalies: false });
  const { data, reload } = useLoad<any>(`/parc/pleins${qs({ vehiculeId: f.vehiculeId || null, du: f.du, au: f.au, anomalies: f.anomalies || null })}`, [f]);
  const { data: cartes, reload: rechargerCartes } = useLoad<any[]>(onglet === "cartes" ? "/parc/cartes" : null, [onglet]);
  const [modal, setModal] = useState<{ type: string; x?: any } | null>(sp.get("saisie") ? { type: "plein" } : null);
  const [err, setErr] = useState<string | null>(null);
  const peut = usePeut();
  const fermer = (ok: boolean) => { setModal(null); if (ok) { reload(); rechargerCartes(); } };
  return (
    <>
      <PageHeader titre="Carburant">
        {peut("parc", "creer") && <button className="btn" onClick={() => setModal({ type: "import" })}>Importer un relevé de cartes</button>}
        {peut("parc", "creer") && <button className="btn primaire" onClick={() => setModal({ type: "plein" })}>+ Plein</button>}
      </PageHeader>
      <ParcNav />
      <Erreur msg={err} />
      <div className="onglets"><button className={onglet === "pleins" ? "actif" : ""} onClick={() => setOnglet("pleins")}>Pleins</button>
        <button className={onglet === "cartes" ? "actif" : ""} onClick={() => setOnglet("cartes")}>Cartes carburant</button></div>
      {onglet === "pleins" && <>
        <div className="filtres">
          <select aria-label="Véhicule" value={f.vehiculeId} onChange={(e) => setF({ ...f, vehiculeId: e.target.value })}><Options items={ctx?.vehicules} vide="Tous les véhicules" /></select>
          <label>Du <input type="date" value={f.du} onChange={(e) => setF({ ...f, du: e.target.value })} /></label>
          <label>au <input type="date" value={f.au} onChange={(e) => setF({ ...f, au: e.target.value })} /></label>
          <label><input type="checkbox" checked={f.anomalies} onChange={(e) => setF({ ...f, anomalies: e.target.checked })} /> Anomalies seulement</label>
        </div>
        {data && <div className="kpis">
          <div className="kpi"><span>Litres</span><b>{qte(data.litres)}</b></div>
          <div className="kpi"><span>Montant</span><b>{money(data.montant)}</b></div>
          <div className={`kpi${data.anomalies ? " alerte-kpi" : ""}`}><span>Anomalies</span><b>{data.anomalies}</b></div>
        </div>}
        <TablePleins lignes={data?.lignes ?? []} avecVehicule onSupprimer={peut("parc", "supprimer") ? async (p) => { if (await action(() => api.del(`/parc/pleins/${p.id}`), setErr, "Supprimer ce plein ?")) reload(); } : undefined} />
      </>}
      {onglet === "cartes" && <>
        {peut("parc", "creer") && <p><button className="btn" onClick={() => setModal({ type: "carte" })}>+ Carte carburant</button></p>}
        <table className="table"><thead><tr><th>N°</th><th>Fournisseur</th><th>Véhicule</th><th>Porteur</th><th className="num">Plafond mensuel</th><th className="num">Consommé ce mois</th><th>Expiration</th><th>État</th><th /></tr></thead>
          <tbody>{(cartes ?? []).map((c) => <tr key={c.id}><td data-no-i18n>{c.numero}</td><td data-no-i18n>{c.fournisseur}</td><td data-no-i18n>{c.vehicule}</td><td data-no-i18n>{c.employe}</td>
            <td className="num">{c.plafondMensuel ? money(c.plafondMensuel) : "—"}</td><td className={`num${c.plafondMensuel && c.consommeMois > c.plafondMensuel ? " rouge" : ""}`}>{money(c.consommeMois)}</td>
            <td>{date(c.expiration)}</td><td>{c.active ? "Active" : "Désactivée"}</td><td>{peut("parc", "modifier") && <button className="btn lien" onClick={() => setModal({ type: "carte", x: c })}>Modifier</button>}</td></tr>)}
            {cartes && cartes.length === 0 && <tr><td colSpan={9} className="vide">Aucune carte.</td></tr>}</tbody></table>
      </>}
      {modal?.type === "plein" && <ModalPlein ctx={ctx} onClose={fermer} />}
      {modal?.type === "import" && <ModalImport onClose={fermer} />}
      {modal?.type === "carte" && <ModalCarte ctx={ctx} c={modal.x} onClose={fermer} />}
    </>
  );
}

function ModalImport({ onClose }: { onClose: (ok: boolean) => void }) {
  const [contenu, setContenu] = useState("");
  const [r, setR] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre="Importer un relevé de cartes carburant" onClose={() => onClose(!!r)} large>
      <Erreur msg={err} />
      <p className="aide">Fichier CSV (séparateur ; ou ,) exporté du portail du fournisseur (Agil, Total, Shell, Star Oil…). Colonnes reconnues par leur en-tête : date, immatriculation ou carte, litres, montant ou prix, kilométrage ; facultatives : station, référence. Les lignes déjà importées (même référence) sont ignorées.</p>
      <input type="file" accept=".csv,.txt" onChange={async (e) => { const f = e.target.files?.[0]; if (f) setContenu(await f.text()); }} />
      <textarea rows={6} className="parc-csv" value={contenu} onChange={(e) => setContenu(e.target.value)} placeholder={"date;immatriculation;litres;montant;kilometrage;station;reference\n14/12/2026 08:30;123 TU 4567;45,2;104,866;85230;Agil Lac 2;T-778812"} data-no-i18n />
      {r && <Info>{`${r.importes} plein(s) importé(s)`}{" · "}{`${r.ignores} déjà présent(s)`}{r.erreurs.length > 0 && <>{" · "}{`${r.erreurs.length} erreur(s)`}</>}</Info>}
      {r?.erreurs?.length > 0 && <ul className="rouge" data-no-i18n>{r.erreurs.map((x: string) => <li key={x}>{x}</li>)}</ul>}
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(!!r)}>Fermer</button>
        <button className="btn primaire" disabled={!contenu.trim()} onClick={async () => { const x: any = await action(() => api.post("/parc/pleins/import", { contenu }), setErr); if (x) setR(x); }}>Importer</button></div>
    </Modal>
  );
}

function ModalCarte({ ctx, c, onClose }: { ctx: any; c?: any; onClose: (ok: boolean) => void }) {
  const [s, setS] = useState<any>(c ? { ...c, vehiculeId: c.vehiculeId ?? "", employeId: c.employeId ?? "", plafondMensuel: c.plafondMensuel ?? "", expiration: c.expiration ?? "", fournisseur: c.fournisseur ?? "" }
    : { numero: "", fournisseur: "", vehiculeId: "", employeId: "", plafondMensuel: "", expiration: "", active: true });
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre={c ? `Carte ${c.numero}` : "Nouvelle carte carburant"} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="N° de carte *"><input value={s.numero} onChange={(e) => setS({ ...s, numero: e.target.value })} /></Field>
        <Field label="Fournisseur"><input value={s.fournisseur} onChange={(e) => setS({ ...s, fournisseur: e.target.value })} placeholder="Agil, Total, Shell…" /></Field>
        <Field label="Véhicule"><select value={s.vehiculeId} onChange={(e) => setS({ ...s, vehiculeId: e.target.value })}><Options items={ctx?.vehicules} /></select></Field>
        <Field label="Porteur"><select value={s.employeId} onChange={(e) => setS({ ...s, employeId: e.target.value })}><Options items={ctx?.employes} label="nom" /></select></Field>
        <Field label="Plafond mensuel"><input type="number" step="0.001" min={0} value={s.plafondMensuel} onChange={(e) => setS({ ...s, plafondMensuel: e.target.value })} /></Field>
        <Field label="Expiration"><input type="date" value={s.expiration} onChange={(e) => setS({ ...s, expiration: e.target.value })} /></Field>
        <div className="field checks"><span>État</span><label><input type="checkbox" checked={s.active} onChange={(e) => setS({ ...s, active: e.target.checked })} /> Active</label></div>
      </div>
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          const corps = { numero: s.numero, fournisseur: s.fournisseur || null, vehiculeId: s.vehiculeId ? Number(s.vehiculeId) : null, employeId: s.employeId ? Number(s.employeId) : null,
            plafondMensuel: s.plafondMensuel === "" ? null : Number(s.plafondMensuel), expiration: s.expiration || null, active: s.active };
          if (await action(() => c ? api.put(`/parc/cartes/${c.id}`, corps) : api.post("/parc/cartes", corps), setErr)) onClose(true);
        }}>Enregistrer</button></div>
    </Modal>
  );
}

// ───────────────────────── Échéances ─────────────────────────

export function ParcEcheances() {
  const [etat, setEtat] = useState("");
  const { data } = useLoad<any[]>(`/parc/echeances${qs({ etat: etat || null })}`, [etat]);
  return (
    <>
      <PageHeader titre="Échéances et assurances" />
      <ParcNav />
      <p className="aide">Contrats d'assurance et échéances réglementaires en vigueur de chaque véhicule (vignette, visite technique, autorisations…). Une nouvelle échéance du même type remplace la précédente.</p>
      <div className="filtres"><select aria-label="État" value={etat} onChange={(e) => setEtat(e.target.value)}><option value="">Toutes</option>{Object.entries(ETATS).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></div>
      <table className="table">
        <thead><tr><th>Véhicule</th><th>Objet</th><th>Détail</th><th>Validité</th><th className="num">Jours restants</th><th className="num">Montant</th><th>État</th></tr></thead>
        <tbody>{(data ?? []).map((e) => <tr key={`${e.nature}${e.id}`}><td><Link to={`/parc/vehicules/${e.vehiculeId}`} className="parc-immat" data-no-i18n>{e.immatriculation}</Link></td>
          <td>{ECHEANCES[e.type] ?? e.type}</td><td data-no-i18n>{[e.libelle, e.reference].filter(Boolean).join(" · ")}</td><td>{`${date(e.debut) || "…"} → ${date(e.fin)}`}</td>
          <td className="num">{e.jours}</td><td className="num">{money(e.montant)}</td><td>{badge(e.etat, ETATS)}</td></tr>)}
          {data && data.length === 0 && <tr><td colSpan={7} className="vide">Aucune échéance.</td></tr>}</tbody>
      </table>
    </>
  );
}

// ───────────────────────── Sinistres ─────────────────────────

export function ParcSinistres() {
  const [ouverts, setOuverts] = useState(true);
  const { data } = useLoad<any[]>(`/parc/sinistres${qs({ ouverts: ouverts || null })}`, [ouverts]);
  const nav = useNavigate();
  const peut = usePeut();
  return (
    <>
      <PageHeader titre="Sinistres">{peut("parc", "creer") && <Link className="btn primaire" to="/parc/sinistres/nouveau">+ Déclarer un sinistre</Link>}</PageHeader>
      <ParcNav />
      <div className="filtres"><label><input type="checkbox" checked={ouverts} onChange={(e) => setOuverts(e.target.checked)} /> En cours seulement</label></div>
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Véhicule</th><th>Nature</th><th>Conducteur</th><th>Responsabilité</th><th>Dossier</th><th className="num">Dégâts</th><th className="num">Indemnité</th><th>État</th></tr></thead>
        <tbody>{(data ?? []).map((s) => <tr key={s.id} className="clic" onClick={() => nav(`/parc/sinistres/${s.id}`)}><td>{s.numero}</td><td>{dateHeure(s.date)}</td>
          <td className="parc-immat" data-no-i18n>{s.immatriculation}</td><td>{TYPES_SINISTRE[s.type]}{s.vehiculeImmobilise && <small className="aide"> immobilisé</small>}</td><td data-no-i18n>{s.conducteur}</td>
          <td>{RESPONSABILITES[s.responsabilite]}</td><td data-no-i18n>{s.numeroDossier}</td><td className="num">{money(s.montantDegats)}</td><td className="num">{money(s.indemnite)}</td><td>{badge(s.statut, STATUTS_SINISTRE)}</td></tr>)}
          {data && data.length === 0 && <tr><td colSpan={10} className="vide">Aucun sinistre.</td></tr>}</tbody>
      </table>
    </>
  );
}

export function ParcSinistre() {
  const { id } = useParams();
  const [sp] = useSearchParams();
  const ctx = useContexte();
  const nav = useNavigate();
  const peut = usePeut();
  const [s, setS] = useState<any>(null);
  const [fiche, setFiche] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const charger = async () => {
    try {
      if (id) { const d: any = await api.get(`/parc/sinistres/${id}`); setFiche(d); setS({ ...d, conducteurId: d.conducteurId ?? "", assuranceId: d.assuranceId ?? "", date: d.date.slice(0, 16) }); }
      else setS({ vehiculeId: sp.get("vehiculeId") ?? "", date: maintenantLocal(), lieu: "", type: "Accident", conducteurId: "", description: "", tiersImplique: "", constatAmiable: false, blesses: false,
        vehiculeImmobilise: false, responsabilite: "Indeterminee", assuranceId: "", declareLe: "", numeroDossier: "", expert: "", expertiseLe: "", montantDegats: 0, franchise: 0, indemnite: 0,
        indemniseLe: "", retenueConducteur: 0, statut: "Declare", notes: "", version: 0 });
    } catch (e: any) { setErr(e.message); }
  };
  useEffect(() => { charger(); }, [id]);
  if (!s) return <><ParcNav /><Erreur msg={err} /></>;
  const set = (k: string, v: any) => setS({ ...s, [k]: v });
  const modif = peut("parc", id ? "modifier" : "creer");
  const enregistrer = async () => {
    const corps = {
      ...s, vehiculeId: Number(s.vehiculeId), date: iso(s.date), conducteurId: s.conducteurId ? Number(s.conducteurId) : null, assuranceId: s.assuranceId ? Number(s.assuranceId) : null,
      declareLe: s.declareLe || null, expertiseLe: s.expertiseLe || null, indemniseLe: s.indemniseLe || null, lieu: s.lieu || null, tiersImplique: s.tiersImplique || null,
      numeroDossier: s.numeroDossier || null, expert: s.expert || null, notes: s.notes || null,
    };
    const r: any = await action(() => id ? api.put(`/parc/sinistres/${id}`, corps) : api.post("/parc/sinistres", corps), setErr);
    if (r) { if (id) charger(); else nav(`/parc/sinistres/${r.id}`); }
  };
  return (
    <>
      <PageHeader titre={id ? <>{`Sinistre ${fiche?.numero ?? ""}`} {badge(s.statut, STATUTS_SINISTRE)}</> : "Déclarer un sinistre"}>
        {id && fiche && !fiche.demandeInterventionId && ctx?.peut?.panne && modif && <button className="btn" onClick={async () => { if (await action(() => api.post(`/parc/sinistres/${id}/reparation`, {}), setErr)) charger(); }}>Demander la réparation à la maintenance</button>}
        {modif && <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>}
      </PageHeader>
      <ParcNav />
      <Erreur msg={err} />
      {fiche?.demande && <Info>{`Réparation : demande ${fiche.demande.numero} (${STATUTS_DI[fiche.demande.statut] ?? fiche.demande.statut})`}{fiche.demande.ordre && <>{" · "}{`ordre ${fiche.demande.ordre.numero} (${STATUTS_OT[fiche.demande.ordre.statut] ?? fiche.demande.ordre.statut})`}{" · "}{`coût ${money(fiche.demande.ordre.coutTotal)}`}</>}
        {fiche.demande.ordreTravailId && peut("gmao") && <> <Link to={`/gmao/ordres/${fiche.demande.ordreTravailId}`}>Ouvrir l'ordre de travail</Link></>}</Info>}
      <div className="carte"><h2>Les faits</h2>
        <div className="form-grille">
          <Field label="Véhicule *">{id ? <b data-no-i18n>{fiche?.immatriculation}</b> : <select value={s.vehiculeId} onChange={(e) => set("vehiculeId", e.target.value)}><Options items={ctx?.vehicules} /></select>}</Field>
          <Field label="Date et heure"><input type="datetime-local" value={s.date} onChange={(e) => set("date", e.target.value)} /></Field>
          <Field label="Nature"><select value={s.type} onChange={(e) => set("type", e.target.value)}>{Object.entries(TYPES_SINISTRE).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></Field>
          <Field label="Lieu"><input value={s.lieu ?? ""} onChange={(e) => set("lieu", e.target.value)} /></Field>
          <Field label="Conducteur" aide="Vide : celui qui avait le véhicule à cette date"><select value={s.conducteurId} onChange={(e) => set("conducteurId", e.target.value)}><Options items={ctx?.employes} label="nom" /></select></Field>
          <Field label="Description des faits *" large><textarea rows={3} value={s.description} onChange={(e) => set("description", e.target.value)} /></Field>
          <Field label="Tiers impliqué (nom, immatriculation, assureur)" large><textarea rows={2} value={s.tiersImplique ?? ""} onChange={(e) => set("tiersImplique", e.target.value)} /></Field>
          <div className="field checks large"><span>Constat</span>
            <label><input type="checkbox" checked={s.constatAmiable} onChange={(e) => set("constatAmiable", e.target.checked)} /> Constat amiable rempli</label>
            <label><input type="checkbox" checked={s.blesses} onChange={(e) => set("blesses", e.target.checked)} /> Blessés</label>
            <label><input type="checkbox" checked={s.vehiculeImmobilise} onChange={(e) => set("vehiculeImmobilise", e.target.checked)} /> Véhicule immobilisé</label></div>
          <Field label="Responsabilité"><select value={s.responsabilite} onChange={(e) => set("responsabilite", e.target.value)}>{Object.entries(RESPONSABILITES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></Field>
        </div>
      </div>
      <div className="carte"><h2>Assurance et indemnisation</h2>
        <div className="form-grille">
          <Field label="Contrat d'assurance" aide={id ? undefined : "Vide : le contrat en vigueur à la date"}><select value={s.assuranceId} onChange={(e) => set("assuranceId", e.target.value)}>
            <Options items={fiche?.assurances} label={(a: any) => `${a.numeroPolice} — ${a.assureur ?? ""} (${date(a.debut)} → ${date(a.fin)})`} /></select></Field>
          <Field label="Déclaré à l'assureur le"><input type="date" value={s.declareLe ?? ""} onChange={(e) => set("declareLe", e.target.value)} /></Field>
          <Field label="N° de dossier"><input value={s.numeroDossier ?? ""} onChange={(e) => set("numeroDossier", e.target.value)} /></Field>
          <Field label="Expert"><input value={s.expert ?? ""} onChange={(e) => set("expert", e.target.value)} /></Field>
          <Field label="Expertise le"><input type="date" value={s.expertiseLe ?? ""} onChange={(e) => set("expertiseLe", e.target.value)} /></Field>
          <Field label="Montant des dégâts"><input type="number" step="0.001" min={0} value={s.montantDegats} onChange={(e) => set("montantDegats", Number(e.target.value))} /></Field>
          <Field label="Franchise"><input type="number" step="0.001" min={0} value={s.franchise} onChange={(e) => set("franchise", Number(e.target.value))} /></Field>
          <Field label="Indemnité reçue"><input type="number" step="0.001" min={0} value={s.indemnite} onChange={(e) => set("indemnite", Number(e.target.value))} /></Field>
          <Field label="Indemnisé le"><input type="date" value={s.indemniseLe ?? ""} onChange={(e) => set("indemniseLe", e.target.value)} /></Field>
          <Field label="Retenue au conducteur"><input type="number" step="0.001" min={0} value={s.retenueConducteur} onChange={(e) => set("retenueConducteur", Number(e.target.value))} /></Field>
          <Field label="État du dossier"><select value={s.statut} onChange={(e) => set("statut", e.target.value)}>{Object.entries(STATUTS_SINISTRE).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></Field>
          <Field label="Notes" large><textarea rows={2} value={s.notes ?? ""} onChange={(e) => set("notes", e.target.value)} /></Field>
        </div>
        {fiche && <p>{`Reste à charge : ${money(fiche.resteACharge)}`}</p>}
      </div>
      {id && <PiecesJointes entite="SinistreVehicule" id={Number(id)} />}
    </>
  );
}

// ───────────────────────── Dépenses ─────────────────────────

export function ParcDepenses() {
  const ctx = useContexte();
  const [f, setF] = useState<any>({ vehiculeId: "", type: "", du: addDays(today(), -90), au: today() });
  const { data, reload } = useLoad<any>(`/parc/depenses${qs({ vehiculeId: f.vehiculeId || null, type: f.type || null, du: f.du, au: f.au })}`, [f]);
  const [modal, setModal] = useState<any>(null);
  const peut = usePeut();
  return (
    <>
      <PageHeader titre="Dépenses des véhicules">{peut("parc", "creer") && <button className="btn primaire" onClick={() => setModal({})}>+ Dépense</button>}</PageHeader>
      <ParcNav />
      <p className="aide">Dépenses hors carburant et hors ordres de travail de maintenance : garage externe, pneumatiques, lavage, péages, parking, amendes, taxes…</p>
      <div className="filtres">
        <select aria-label="Véhicule" value={f.vehiculeId} onChange={(e) => setF({ ...f, vehiculeId: e.target.value })}><Options items={ctx?.vehicules} vide="Tous les véhicules" /></select>
        <select aria-label="Nature" value={f.type} onChange={(e) => setF({ ...f, type: e.target.value })}><option value="">Toutes natures</option>{Object.entries(DEPENSES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select>
        <label>Du <input type="date" value={f.du} onChange={(e) => setF({ ...f, du: e.target.value })} /></label>
        <label>au <input type="date" value={f.au} onChange={(e) => setF({ ...f, au: e.target.value })} /></label>
      </div>
      {data && <p><b>{`Total : ${money(data.total)}`}</b></p>}
      <TableDepenses lignes={data?.lignes ?? []} avecVehicule onModifier={peut("parc", "modifier") ? (d) => setModal(d) : undefined} />
      {modal && <ModalDepense ctx={ctx} d={modal.id ? modal : undefined} onClose={(ok) => { setModal(null); if (ok) reload(); }} />}
    </>
  );
}

// ───────────────────────── Réservations ─────────────────────────

export function ParcReservations() {
  const ctx = useContexte();
  const [miennes, setMiennes] = useState(false);
  const [statut, setStatut] = useState("");
  const { data, reload } = useLoad<any>(`/parc/reservations${qs({ miennes: miennes || null, statut: statut || null })}`, [miennes, statut]);
  const [modal, setModal] = useState<{ type: string; x?: any } | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const peut = usePeut();
  const fermer = (ok: boolean) => { setModal(null); if (ok) reload(); };
  const gestion = data?.gestion;
  return (
    <>
      <PageHeader titre="Réservations de véhicules">{peut("parc-reservations", "creer") && <button className="btn primaire" onClick={() => setModal({ type: "demande" })}>+ Demander un véhicule</button>}</PageHeader>
      <ParcNav />
      <Erreur msg={err} />
      <div className="filtres">
        {gestion && <label><input type="checkbox" checked={miennes} onChange={(e) => setMiennes(e.target.checked)} /> Mes demandes seulement</label>}
        <select aria-label="Statut" value={statut} onChange={(e) => setStatut(e.target.value)}><option value="">Toutes</option>{Object.entries(STATUTS_RESA).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select>
      </div>
      <table className="table">
        <thead><tr><th>N°</th><th>Période</th><th>Motif · destination</th><th>Demandeur · conducteur</th><th>Véhicule</th><th>État</th><th /></tr></thead>
        <tbody>{(data?.lignes ?? []).map((r: any) => <tr key={r.id}><td>{r.numero}</td><td>{`${dateHeure(r.debut)} → ${dateHeure(r.fin)}`}</td>
          <td><span data-no-i18n>{r.motif}</span>{r.destination && <small className="aide" data-no-i18n>{` ${r.destination}`}</small>}</td>
          <td><span data-no-i18n>{r.demandeur}</span>{r.conducteur && <><br /><small data-no-i18n>{r.conducteur}</small></>}</td>
          <td><span data-no-i18n>{r.vehicule ?? ""}</span>{r.kmRetour != null && <><br /><small>{km(r.kmRetour - (r.kmDepart ?? r.kmRetour))}</small></>}</td>
          <td>{badge(r.statut, STATUTS_RESA)}{r.motifRefus && <><br /><small data-no-i18n>{r.motifRefus}</small></>}</td>
          <td className="parc-actions">
            {gestion && r.statut === "Demandee" && <button className="btn petit primaire" onClick={() => setModal({ type: "decision", x: r })}>Traiter</button>}
            {gestion && r.statut === "Acceptee" && <button className="btn petit" onClick={() => setModal({ type: "sortie", x: r })}>Remettre les clés</button>}
            {gestion && r.statut === "EnCours" && <button className="btn petit primaire" onClick={() => setModal({ type: "retour", x: r })}>Retour</button>}
            {["Demandee", "Acceptee"].includes(r.statut) && <button className="btn petit" onClick={async () => { if (await action(() => api.post(`/parc/reservations/${r.id}/annulation`, {}), setErr, "Annuler cette réservation ?")) reload(); }}>Annuler</button>}
          </td></tr>)}
          {data && data.lignes.length === 0 && <tr><td colSpan={7} className="vide">Aucune réservation.</td></tr>}</tbody>
      </table>
      {modal?.type === "demande" && <ModalDemandeVehicule ctx={ctx} gestion={gestion} onClose={fermer} />}
      {modal?.type === "decision" && <ModalDecision r={modal.x} onClose={fermer} />}
      {(modal?.type === "sortie" || modal?.type === "retour") && <ModalMouvement r={modal.x} retour={modal.type === "retour"} onClose={fermer} />}
    </>
  );
}

function ModalDemandeVehicule({ ctx, gestion, onClose }: { ctx: any; gestion: boolean; onClose: (ok: boolean) => void }) {
  const demain = new Date(); demain.setDate(demain.getDate() + 1); demain.setHours(8, 0, 0, 0);
  const local = (d: Date) => { const x = new Date(d); x.setMinutes(x.getMinutes() - x.getTimezoneOffset()); return x.toISOString().slice(0, 16); };
  const fin = new Date(demain); fin.setHours(17);
  const [s, setS] = useState<any>({ debut: local(demain), fin: local(fin), destination: "", motif: "", passagers: 1, conducteurId: "", vehiculeId: "" });
  const [err, setErr] = useState<string | null>(null);
  const { data: libres } = useLoad<any[]>(s.debut && s.fin && s.fin > s.debut ? `/parc/reservations/disponibles${qs({ debut: iso(s.debut), fin: iso(s.fin) })}` : null, [s.debut, s.fin]);
  return (
    <Modal titre="Demander un véhicule" onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Départ"><input type="datetime-local" value={s.debut} onChange={(e) => setS({ ...s, debut: e.target.value })} /></Field>
        <Field label="Retour"><input type="datetime-local" value={s.fin} onChange={(e) => setS({ ...s, fin: e.target.value })} /></Field>
        <Field label="Motif du déplacement *" large><input value={s.motif} onChange={(e) => setS({ ...s, motif: e.target.value })} placeholder="Visite client, livraison, formation…" /></Field>
        <Field label="Destination"><input value={s.destination} onChange={(e) => setS({ ...s, destination: e.target.value })} /></Field>
        <Field label="Passagers"><input type="number" min={1} value={s.passagers} onChange={(e) => setS({ ...s, passagers: Number(e.target.value) })} /></Field>
        {gestion && <Field label="Conducteur" aide="Vide : vous-même"><select value={s.conducteurId} onChange={(e) => setS({ ...s, conducteurId: e.target.value })}><Options items={ctx?.employes} label="nom" /></select></Field>}
        <Field label={`Véhicule souhaité (${libres?.length ?? 0} libre(s))`} large><select value={s.vehiculeId} onChange={(e) => setS({ ...s, vehiculeId: e.target.value })}>
          <option value="">Indifférent</option>{(libres ?? []).map((v) => <option key={v.id} value={v.id}>{`${v.immatriculation} — ${v.marque ?? ""} ${v.modele ?? ""}${v.places ? ` (${v.places} places)` : ""}`}</option>)}</select></Field>
      </div>
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          if (await action(() => api.post("/parc/reservations", { debut: iso(s.debut), fin: iso(s.fin), destination: s.destination || null, motif: s.motif, passagers: s.passagers,
            conducteurId: s.conducteurId ? Number(s.conducteurId) : null, vehiculeId: s.vehiculeId ? Number(s.vehiculeId) : null }), setErr)) onClose(true);
        }}>Envoyer la demande</button></div>
    </Modal>
  );
}

function ModalDecision({ r, onClose }: { r: any; onClose: (ok: boolean) => void }) {
  const [accepter, setAccepter] = useState(true);
  const [vehiculeId, setVehiculeId] = useState<string>(r.vehiculeId ? String(r.vehiculeId) : "");
  const [motif, setMotif] = useState("");
  const [err, setErr] = useState<string | null>(null);
  const { data: libres } = useLoad<any[]>(`/parc/reservations/disponibles${qs({ debut: r.debut, fin: r.fin, sauf: r.id })}`, [r.id]);
  return (
    <Modal titre={`Demande ${r.numero}`} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <p>{`${dateHeure(r.debut)} → ${dateHeure(r.fin)}`} — <span data-no-i18n>{r.motif}</span></p>
      <div className="field checks"><span>Décision</span>
        <label><input type="radio" checked={accepter} onChange={() => setAccepter(true)} /> Accepter</label>
        <label><input type="radio" checked={!accepter} onChange={() => setAccepter(false)} /> Refuser</label></div>
      {accepter ? <Field label="Véhicule attribué"><select value={vehiculeId} onChange={(e) => setVehiculeId(e.target.value)}><option value="">—</option>
        {(libres ?? []).map((v) => <option key={v.id} value={v.id}>{`${v.immatriculation} — ${v.marque ?? ""} ${v.modele ?? ""}`}</option>)}</select></Field>
        : <Field label="Motif du refus *" large><input value={motif} onChange={(e) => setMotif(e.target.value)} /></Field>}
      {accepter && libres && libres.length === 0 && <p className="rouge">Aucun véhicule de pool libre sur cette période.</p>}
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className={`btn ${accepter ? "primaire" : "danger"}`} onClick={async () => {
          if (await action(() => api.post(`/parc/reservations/${r.id}/decision`, { accepter, vehiculeId: vehiculeId ? Number(vehiculeId) : null, motif: motif || null }), setErr)) onClose(true);
        }}>{accepter ? "Accepter" : "Refuser"}</button></div>
    </Modal>
  );
}

function ModalMouvement({ r, retour, onClose }: { r: any; retour: boolean; onClose: (ok: boolean) => void }) {
  const [s, setS] = useState<any>({ km: retour ? (r.kmDepart ?? "") : "", etat: "", date: maintenantLocal() });
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre={retour ? `Retour — ${r.numero}` : `Remise des clés — ${r.numero}`} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <p data-no-i18n>{r.vehicule}</p>
      <div className="form-grille">
        <Field label={retour ? "Rendu le" : "Sortie le"}><input type="datetime-local" value={s.date} onChange={(e) => setS({ ...s, date: e.target.value })} /></Field>
        <Field label={retour ? "Kilométrage au retour *" : "Kilométrage au départ"} aide={retour && r.kmDepart != null ? `Départ : ${km(r.kmDepart)}` : retour ? undefined : "Vide : compteur actuel"}>
          <input type="number" min={0} value={s.km} onChange={(e) => setS({ ...s, km: e.target.value })} /></Field>
        {retour && <Field label="État au retour" large><textarea rows={2} value={s.etat} onChange={(e) => setS({ ...s, etat: e.target.value })} placeholder="Propreté, carburant, dégâts constatés…" /></Field>}
      </div>
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          if (await action(() => api.post(`/parc/reservations/${r.id}/${retour ? "retour" : "sortie"}`, { km: s.km === "" ? null : Number(s.km), etat: s.etat || null, date: iso(s.date) }), setErr)) onClose(true);
        }}>Enregistrer</button></div>
    </Modal>
  );
}

// ───────────────────────── Conducteurs ─────────────────────────

export function ParcConducteurs() {
  const { data, reload } = useLoad<any[]>("/parc/conducteurs");
  const [q, setQ] = useState("");
  const [edit, setEdit] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const peut = usePeut();
  const t = today();
  const lignes = (data ?? []).filter((e) => !q || e.nom.toLowerCase().includes(q.toLowerCase()) || (e.matricule ?? "").includes(q));
  return (
    <>
      <PageHeader titre="Conducteurs et permis" />
      <ParcNav />
      <div className="filtres"><input placeholder="Nom ou matricule" value={q} onChange={(e) => setQ(e.target.value)} /></div>
      <table className="table">
        <thead><tr><th>Employé</th><th>Permis</th><th>Catégories</th><th>Expiration</th><th>Véhicule attitré</th><th className="num">Sinistres responsables</th><th className="num">Amendes</th><th /></tr></thead>
        <tbody>{lignes.map((e) => <tr key={e.id}><td><span data-no-i18n>{e.nom}</span> <small className="aide" data-no-i18n>{e.matricule}</small></td>
          <td data-no-i18n>{e.permis?.numero ?? <small className="aide">—</small>}</td><td data-no-i18n>{e.permis?.categories}</td>
          <td className={e.permis?.expiration && e.permis.expiration < t ? "rouge" : ""}>{date(e.permis?.expiration)}</td>
          <td>{e.vehicule && <Link to={`/parc/vehicules/${e.vehicule.vehiculeId}`} className="parc-immat" data-no-i18n>{e.vehicule.immatriculation}</Link>}</td>
          <td className="num">{e.sinistres || ""}</td><td className="num">{e.amendes || ""}</td>
          <td>{peut("parc", "modifier") && <button className="btn lien" onClick={() => setEdit({ employeId: e.id, nom: e.nom, numero: e.permis?.numero ?? "", categories: e.permis?.categories ?? "B",
            delivrance: e.permis?.delivrance ?? "", expiration: e.permis?.expiration ?? "", notes: e.permis?.notes ?? "" })}>{e.permis ? "Modifier" : "Saisir le permis"}</button>}</td></tr>)}</tbody>
      </table>
      {edit && <Modal titre={`Permis de ${edit.nom}`} onClose={() => setEdit(null)}>
        <Erreur msg={err} />
        <div className="form-grille">
          <Field label="N° de permis *"><input value={edit.numero} onChange={(e) => setEdit({ ...edit, numero: e.target.value })} /></Field>
          <Field label="Catégories *" aide="Ex. B, C, D"><input value={edit.categories} onChange={(e) => setEdit({ ...edit, categories: e.target.value })} /></Field>
          <Field label="Délivré le"><input type="date" value={edit.delivrance} onChange={(e) => setEdit({ ...edit, delivrance: e.target.value })} /></Field>
          <Field label="Expire le"><input type="date" value={edit.expiration} onChange={(e) => setEdit({ ...edit, expiration: e.target.value })} /></Field>
          <Field label="Notes" large><input value={edit.notes} onChange={(e) => setEdit({ ...edit, notes: e.target.value })} /></Field>
        </div>
        <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => setEdit(null)}>Annuler</button>
          <button className="btn primaire" onClick={async () => {
            if (await action(() => api.post("/parc/permis", { employeId: edit.employeId, numero: edit.numero, categories: edit.categories, delivrance: edit.delivrance || null, expiration: edit.expiration || null, notes: edit.notes || null }), setErr)) { setEdit(null); reload(); }
          }}>Enregistrer</button></div>
      </Modal>}
    </>
  );
}

// ───────────────────────── Coûts ─────────────────────────

export function ParcCouts() {
  const ctx = useContexte();
  const an = new Date().getFullYear();
  const [f, setF] = useState<any>({ du: `${an}-01-01`, au: today(), depotId: "", categorie: "" });
  const { data, error } = useLoad<any>(`/parc/couts${qs({ du: f.du, au: f.au, depotId: f.depotId || null, categorie: f.categorie || null })}`, [f]);
  const cols: [string, string][] = [["carburant", "Carburant"], ["entretien", "Entretien"], ["depenses", "Dépenses"], ["assurance", "Assurance"], ["taxes", "Taxes"], ["location", "Loyers"],
    ["sinistres", "Sinistres"], ["amortissement", "Amortissement"], ["total", "Total"]];
  return (
    <>
      <PageHeader titre="Coût de possession du parc"><button className="btn" onClick={() => window.print()}>Imprimer</button></PageHeader>
      <ParcNav />
      <div className="filtres">
        <label>Du <input type="date" value={f.du} onChange={(e) => setF({ ...f, du: e.target.value })} /></label>
        <label>au <input type="date" value={f.au} onChange={(e) => setF({ ...f, au: e.target.value })} /></label>
        <button className="btn" onClick={() => setF({ ...f, du: debutMois(), au: today() })}>Ce mois</button>
        <button className="btn" onClick={() => setF({ ...f, du: `${an - 1}-01-01`, au: `${an - 1}-12-31` })}>{`Exercice ${an - 1}`}</button>
        <select aria-label="Site" value={f.depotId} onChange={(e) => setF({ ...f, depotId: e.target.value })}><Options items={ctx?.depots} label="nom" vide="Tous les sites" /></select>
        <select aria-label="Catégorie" value={f.categorie} onChange={(e) => setF({ ...f, categorie: e.target.value })}><option value="">Toutes catégories</option>{Object.entries(CATEGORIES).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select>
      </div>
      <Erreur msg={error} />
      <p className="aide">Coût de possession (TCO) : carburant, ordres de travail de maintenance terminés, dépenses directes, assurances et taxes au prorata de la période, loyers, reste à charge des sinistres et dotations aux amortissements des véhicules immobilisés.</p>
      {data && <div className="immo-defile"><table className="table">
        <thead><tr><th>Véhicule</th>{cols.map(([k, l]) => <th key={k} className="num">{l}</th>)}<th className="num">Km</th><th className="num">Coût / km</th><th className="num">L/100</th></tr></thead>
        <tbody>{data.lignes.map((l: any) => <tr key={l.id}><td><Link to={`/parc/vehicules/${l.id}`} className="parc-immat" data-no-i18n>{l.immatriculation}</Link><br /><small data-no-i18n>{l.libelle}</small></td>
          {cols.map(([k]) => <td key={k} className="num">{money(l.couts[k])}</td>)}<td className="num">{qte(Math.round(l.couts.km))}</td>
          <td className="num">{l.couts.coutKm != null ? money(l.couts.coutKm) : ""}</td><td className="num">{l.couts.consommation != null ? qte(l.couts.consommation) : ""}</td></tr>)}
          <tr className="total"><td>Total</td>{cols.map(([k]) => <td key={k} className="num">{money(data.total[k])}</td>)}<td className="num">{qte(Math.round(data.total.km))}</td>
            <td className="num">{data.total.coutKm != null ? money(data.total.coutKm) : ""}</td><td className="num">{data.total.consommation != null ? qte(data.total.consommation) : ""}</td></tr></tbody>
      </table></div>}
    </>
  );
}

// ───────────────────────── Lien depuis la GMAO ─────────────────────────

/** Bloc « Véhicule » de la fiche équipement GMAO. */
export function ParcEquipement({ equipementId, reforme }: { equipementId: number; reforme: boolean }) {
  const { data } = useLoad<any>(`/parc/par-equipement/${equipementId}`, [equipementId]);
  const peut = usePeut();
  if (!data?.actif) return null;
  return (
    <div className="carte"><h2>Parc automobile</h2>
      {data.vehicule ? <p><Link to={`/parc/vehicules/${data.vehicule.id}`}><span className="parc-plaque" data-no-i18n>{data.vehicule.immatriculation}</span></Link> — carnet de vie, affectations, carburant, assurances et sinistres.</p>
        : <>{<p className="aide">Cet équipement n'est pas un véhicule du parc.</p>}{peut("parc", "creer") && !reforme && <Link className="btn" to={`/parc/vehicules/nouveau?equipementId=${equipementId}`}>En faire un véhicule du parc</Link>}</>}
    </div>
  );
}
