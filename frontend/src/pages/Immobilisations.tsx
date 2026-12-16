import { useEffect, useMemo, useState } from "react";
import { Link, NavLink, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import { date, money, qte, today } from "../format";
import { usePeut } from "../App";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, Pagination, action, useLoad } from "../ui";
import TierPicker from "../components/TierPicker";
import PiecesJointes from "../components/PiecesJointes";
import ChoixStock, { type ChoixStockValeur } from "../components/ChoixStock";
import { STATUTS_EQ } from "./Gmao";
import "./gmao.css";
import "./immobilisations.css";
import ExcelListe from "../components/ExcelListe";

/*
 * Immobilisations — NCT 5 / IAS 16 (corporelles), NCT 6 / IAS 38 (incorporelles), IAS 36 (dépréciation) :
 * achat → mise en service et affectation → amortissement → dépréciation, révision, dépenses capitalisées → inventaire → sortie.
 */

export const STATUTS_IMMO: Record<string, string> = { EnCours: "En cours (non mise en service)", EnService: "En service", Sortie: "Sortie" };
export const METHODES: Record<string, string> = { Lineaire: "Linéaire", Degressif: "Dégressif", UnitesOeuvre: "Unités d'œuvre (usage)", NonAmortissable: "Non amortissable" };
const NATURES: Record<string, string> = { Corporelle: "Corporelle", Incorporelle: "Incorporelle", Financiere: "Financière" };
const MODES: Record<string, string> = {
  Achat: "Achat", ProductionPropre: "Production immobilisée", Apport: "Apport", Don: "Don", Reprise: "Reprise de l'existant", LocationFinancement: "Location-financement",
};
const SORTIES: Record<string, string> = { Cession: "Cession", MiseAuRebut: "Mise au rebut", PerteOuVol: "Perte ou vol" };
const CONSTATS: Record<string, string> = { NonVerifie: "Non vérifié", Present: "Présent", Deplace: "Trouvé ailleurs", Absent: "Absent", Endommage: "Endommagé" };
const EVENEMENTS: Record<string, string> = {
  Creation: "Création", MiseEnService: "Mise en service", Affectation: "Affectation", AjoutCout: "Dépense capitalisée", Depreciation: "Dépréciation",
  RepriseDepreciation: "Reprise de dépréciation", RevisionPlan: "Révision du plan", Dotation: "Dotation", Sortie: "Sortie", Inventaire: "Inventaire", AnnulationSortie: "Annulation de sortie", AnnulationMiseEnService: "Annulation de mise en service",
};
const ORIGINES: Record<string, string> = { Saisie: "Saisie", FactureAchat: "Facture d'achat", OrdreTravail: "Ordre de travail", Reprise: "Reprise", Stock: "Stock du dépôt" };
const BADGE: Record<string, string> = { EnCours: "EnCours", EnService: "Termine", Sortie: "Cloture", Present: "Termine", Deplace: "PayePartiel", Absent: "Annule", Endommage: "Annule", NonVerifie: "Brouillon" };
const badge = (s: string, l: Record<string, string>) => <Badge statut={BADGE[s] ?? s} libelle={l[s] ?? s} />;
const duree = (m?: number | null) => (!m ? "—" : m % 12 === 0 ? `${m / 12} ans` : `${m} mois`);
const finMoisPrecedent = () => { const d = new Date(); d.setDate(0); return d.toISOString().slice(0, 10); };

function useContexte() {
  return useLoad<any>("/immobilisations/contexte").data;
}

export function ImmoNav() {
  return (
    <nav className="gmao-nav" aria-label="Navigation des immobilisations">
      <NavLink to="/immobilisations" end>Vue d'ensemble</NavLink>
      <NavLink to="/immobilisations/registre">Registre</NavLink>
      <NavLink to="/immobilisations/achats">Achats à immobiliser</NavLink>
      <NavLink to="/immobilisations/stock">Depuis le stock</NavLink>
      <NavLink to="/immobilisations/dotations">Dotations</NavLink>
      <NavLink to="/immobilisations/inventaires">Inventaire physique</NavLink>
      <NavLink to="/immobilisations/tableau">Tableau des immobilisations</NavLink>
      <NavLink to="/immobilisations/categories">Catégories</NavLink>
    </nav>
  );
}

// ───────────────────────── Tableau de bord ─────────────────────────

export function ImmoTableauDeBord() {
  const { data: d, error } = useLoad<any>("/immobilisations/tableau-de-bord");
  const peut = usePeut();
  return (
    <>
      <PageHeader titre="Immobilisations">
        {peut("immobilisations", "creer") && <Link className="btn" to="/immobilisations/stock">Immobiliser depuis le stock</Link>}
        {peut("immobilisations", "creer") && <Link className="btn" to="/immobilisations/achats">Immobiliser un achat</Link>}
        {peut("immobilisations", "creer") && <Link className="btn primaire" to="/immobilisations/nouveau">+ Nouvelle immobilisation</Link>}
      </PageHeader>
      <ImmoNav />
      <Erreur msg={error} />
      {d && <>
        <div className="kpis">
          <Link className="kpi clic" to="/immobilisations/registre"><span>En service · en cours</span><b>{d.enService} · {d.enCours}</b></Link>
          <div className="kpi"><span>Valeur brute</span><b>{money(d.brut)}</b></div>
          <div className="kpi"><span>Amortissements et dépréciations</span><b>{money(d.amortissements + d.depreciations)}</b>{d.depreciations > 0 && <small className="aide">{`dont dépréciations ${money(d.depreciations)}`}</small>}</div>
          <div className="kpi"><span>Valeur nette comptable</span><b>{money(d.vnc)}</b></div>
          <Link className="kpi clic" to="/immobilisations/dotations"><span>Dotations comptabilisées de l'exercice</span><b>{money(d.dotationsExercice)}</b>
            <small className="aide">{`reste à doter au 31/12 : ${money(d.dotationsRestantes)}`}</small><small className="aide">{d.dernierLot ? `dernier lot au ${date(d.dernierLot)}` : "aucun lot"}</small></Link>
        </div>
        {d.enCours > 0 && <Info>{`${d.enCours} immobilisation(s) pas encore mise(s) en service : elles ne sont pas amorties. Ouvrez-les depuis le registre pour les mettre en service.`}</Info>}
        <div className="gmao-grille">
          <div className="carte">
            <h2>Par catégorie</h2>
            <table className="table">
              <thead><tr><th>Catégorie</th><th className="num">Biens</th><th className="num">Brut</th><th className="num">Amortissements</th><th className="num">Valeur nette</th></tr></thead>
              <tbody>{d.categories.map((c: any) => <tr key={c.categorie}><td data-no-i18n>{c.categorie}</td><td className="num">{c.nombre}</td><td className="num">{money(c.brut)}</td>
                <td className="num">{money(c.amortissements + c.depreciations)}</td><td className="num">{money(c.vnc)}</td></tr>)}
                {d.categories.length === 0 && <tr><td colSpan={5} className="vide">Aucune immobilisation.</td></tr>}</tbody>
            </table>
          </div>
          <div className="carte">
            <h2>Points d'attention</h2>
            <ul className="immo-points">
              <li><Link to="/immobilisations/registre?amorties=1">{`${d.totalementAmorties} bien(s) totalement amorti(s) encore en service`}</Link></li>
              {d.sansEquipement > 0 && <li><Link to="/immobilisations/registre?statut=EnService">{`${d.sansEquipement} bien(s) corporel(s) sans équipement GMAO`}</Link></li>}
              {d.inventairesOuverts > 0 && <li><Link to="/immobilisations/inventaires">{`${d.inventairesOuverts} inventaire(s) physique(s) en cours`}</Link></li>}
              {d.sortiesAnnee && <li>{`${d.sortiesAnnee.nombre} sortie(s) cette année : prix ${money(d.sortiesAnnee.prix)}, résultat ${money(d.sortiesAnnee.resultat)}`}</li>}
            </ul>
            <h2>Garanties expirant sous 60 jours</h2>
            {d.garantiesProches.length === 0 ? <p className="aide">Aucune.</p> : <ul className="immo-points">{d.garantiesProches.map((g: any) =>
              <li key={g.id}><Link to={`/immobilisations/${g.id}`}>{g.code}</Link> <span data-no-i18n>{g.designation}</span> — {date(g.finGarantie)}</li>)}</ul>}
          </div>
        </div>
      </>}
    </>
  );
}

// ───────────────────────── Registre ─────────────────────────

export function ImmoRegistre() {
  const ctx = useContexte();
  const [sp] = useSearchParams();
  const [f, setF] = useState<any>({ q: "", categorieId: "", statut: sp.get("statut") ?? "", depotId: "", serviceId: "", totalementAmorties: sp.get("amorties") === "1" });
  const [page, setPage] = useState(1);
  const [choix, setChoix] = useState<number[]>([]);
  const { data, error, reload } = useLoad<any>(`/immobilisations${qs({ q: f.q || null, categorieId: f.categorieId || null, statut: f.statut || null, depotId: f.depotId || null,
    serviceId: f.serviceId || null, totalementAmorties: f.totalementAmorties || null, page })}`, [f, page]);
  const nav = useNavigate();
  const peut = usePeut();
  const set = (k: string, v: any) => { setF({ ...f, [k]: v }); setPage(1); };
  return (
    <>
      <PageHeader titre="Registre des immobilisations">
        {choix.length > 0 && <a className="btn" href={`/impression/immobilisations/etiquettes?ids=${choix.join(",")}`} target="_blank" rel="noreferrer">{`Étiquettes (${choix.length})`}</a>}
        <ExcelListe base="/immobilisations" objet="immobilisations" peutImporter={peut("immobilisations", "creer")} parametres={{ sorties: f.statut === "Sortie" }} onImporte={reload} />
        {peut("immobilisations", "creer") && <Link className="btn primaire" to="/immobilisations/nouveau">+ Nouvelle immobilisation</Link>}
      </PageHeader>
      <ImmoNav />
      <div className="filtres">
        <input placeholder="Code, désignation, n° de série, emplacement" value={f.q} onChange={(e) => set("q", e.target.value)} />
        <select value={f.categorieId} onChange={(e) => set("categorieId", e.target.value)}><Options items={ctx?.categories} vide="Toutes catégories" /></select>
        <select value={f.statut} onChange={(e) => set("statut", e.target.value)}><option value="">En service et en cours</option>
          {Object.entries(STATUTS_IMMO).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
        <select value={f.depotId} onChange={(e) => set("depotId", e.target.value)}><Options items={ctx?.depots} label="nom" vide="Tous les sites" /></select>
        <select value={f.serviceId} onChange={(e) => set("serviceId", e.target.value)}><Options items={ctx?.services} vide="Tous les services" /></select>
        <label><input type="checkbox" checked={f.totalementAmorties} onChange={(e) => set("totalementAmorties", e.target.checked)} /> Totalement amorties</label>
      </div>
      <Erreur msg={error} />
      {data && <>
        <div className="kpis">
          <div className="kpi"><span>Biens</span><b>{data.total}</b></div>
          <div className="kpi"><span>Valeur brute</span><b>{money(data.brut)}</b></div>
          <div className="kpi"><span>Amortissements et dépréciations</span><b>{money(data.amortissements + data.depreciations)}</b></div>
          <div className="kpi"><span>Valeur nette</span><b>{money(data.vnc)}</b></div>
        </div>
        <table className="table">
          <thead><tr><th><input type="checkbox" aria-label="Tout sélectionner" checked={data.items.length > 0 && data.items.every((x: any) => choix.includes(x.id))}
            onChange={(e) => setChoix(e.target.checked ? [...new Set([...choix, ...data.items.map((x: any) => x.id)])] : choix.filter((c) => !data.items.some((x: any) => x.id === c)))} /></th>
            <th>Code</th><th>Désignation</th><th>Catégorie</th><th>Affectation</th><th>Mise en service</th><th className="num">Brut</th><th className="num">Amort. + dépr.</th><th className="num">Valeur nette</th><th>État</th></tr></thead>
          <tbody>
            {data.items.map((x: any) => (
              <tr key={x.id} className="clic" onClick={() => nav(`/immobilisations/${x.id}`)}>
                <td onClick={(e) => e.stopPropagation()}><input type="checkbox" aria-label={x.code} checked={choix.includes(x.id)} onChange={(e) => setChoix(e.target.checked ? [...choix, x.id] : choix.filter((c) => c !== x.id))} /></td>
                <td>{x.code}{x.parentId && <small className="aide"> composant</small>}</td><td data-no-i18n>{x.designation}</td><td data-no-i18n>{x.categorie}</td>
                <td><span data-no-i18n>{x.site}</span>{x.service && <><br /><small data-no-i18n>{x.service}</small></>}{x.localisation && <><br /><small data-no-i18n>{x.localisation}</small></>}</td>
                <td>{date(x.dateMiseEnService) || "—"}</td><td className="num">{money(x.valeurBrute)}</td><td className="num">{money(x.cumulAmortissements + x.cumulDepreciations)}</td>
                <td className="num">{money(x.vnc)}</td><td>{badge(x.statut, STATUTS_IMMO)}{x.equipementId && <small className="aide"> GMAO</small>}</td>
              </tr>
            ))}
            {data.items.length === 0 && <tr><td colSpan={10} className="vide">Aucune immobilisation.</td></tr>}
          </tbody>
        </table>
        <Pagination page={page} total={data.total} taille={50} onPage={setPage} />
      </>}
    </>
  );
}

// ───────────────────────── Fiche ─────────────────────────

export function ImmoFiche() {
  const { id } = useParams();
  const { data, reload, error } = useLoad<any>(`/immobilisations/${id}`, [id]);
  const [onglet, setOnglet] = useState("fiche");
  const [modal, setModal] = useState("");
  const [err, setErr] = useState<string | null>(null);
  const peut = usePeut();
  const nav = useNavigate();
  if (!data) return <><ImmoNav /><Erreur msg={error} /></>;
  const i = data.immobilisation;
  const sortie = i.statut === "Sortie";
  const modif = peut("immobilisations", "modifier") && !sortie;
  const onglets: [string, string][] = [["fiche", "Fiche"], ["plan", "Plan d'amortissement"], ["couts", `Coûts (${data.couts.length})`], ["historique", `Historique (${data.evenements.length})`],
    ["maintenance", "Maintenance (GMAO)"], ["documents", "Documents"]];
  if (data.composants.length > 0) onglets.splice(4, 0, ["composants", `Composants (${data.composants.length})`]);
  return (
    <>
      <PageHeader titre={<>{i.code} — <span data-no-i18n>{i.designation}</span> {badge(i.statut, STATUTS_IMMO)}</>}>
        <a className="btn" href={`/impression/immobilisations/etiquettes?ids=${i.id}`} target="_blank" rel="noreferrer">Étiquette</a>
        {modif && <Link className="btn" to={`/immobilisations/${i.id}/modifier`}>Modifier</Link>}
        {modif && i.statut === "EnCours" && <button className="btn primaire" onClick={() => setModal("service")}>Mettre en service</button>}
        {modif && <button className="btn" onClick={() => setModal("affectation")}>Affecter / transférer</button>}
        {modif && i.statut === "EnService" && data.dotations.length === 0 && <button className="btn" onClick={async () => {
          if (await action(() => api.post(`/immobilisations/${i.id}/annuler-mise-en-service`, {}), setErr,
            "Annuler la mise en service ? L'immobilisation redevient « en cours » : coût d'entrée, catégorie et amortissement se corrigent dans « Modifier », puis remettez-la en service.")) reload();
        }}>Annuler la mise en service</button>}
        {modif && i.statut === "EnService" && <button className="btn" onClick={() => setModal("depreciation")}>Test de dépréciation</button>}
        {modif && i.statut === "EnService" && i.methode !== "NonAmortissable" && <button className="btn" onClick={() => setModal("revision")}>Réviser le plan</button>}
        {modif && <button className="btn" onClick={() => setModal("cout")}>Ajouter une dépense</button>}
        {peut("immobilisations", "supprimer") && !sortie && <button className="btn danger" onClick={() => setModal("sortie")}>Sortir du registre</button>}
        {peut("immobilisations", "supprimer") && sortie && <button className="btn" onClick={async () => {
          if (await action(() => api.post(`/immobilisations/${i.id}/annuler-sortie`, {}), setErr, "Annuler la sortie ? Son écriture (en brouillard) est supprimée.")) reload();
        }}>Annuler la sortie</button>}
        {peut("immobilisations", "supprimer") && i.statut === "EnCours" && <button className="btn danger" onClick={async () => {
          if (await action(() => api.del(`/immobilisations/${i.id}`), setErr, "Supprimer cette immobilisation (jamais mise en service) ?")) nav("/immobilisations/registre");
        }}>Supprimer</button>}
      </PageHeader>
      <ImmoNav />
      <Erreur msg={err} />
      <div className="kpis">
        <div className="kpi"><span>Valeur brute</span><b>{money(i.valeurBrute)}</b></div>
        <div className="kpi"><span>Amortissements comptabilisés</span><b>{money(i.cumulAmortissements)}</b>{i.amortissementTheorique != null && <small className="aide">{` théorique à ce jour : ${money(i.amortissementTheorique)}`}</small>}</div>
        {i.cumulDepreciations !== 0 && <div className="kpi"><span>Dépréciations</span><b>{money(i.cumulDepreciations)}</b></div>}
        <div className="kpi"><span>Valeur nette comptable</span><b>{money(i.vnc)}</b></div>
        {data.maintenance && <div className="kpi"><span>Coût de maintenance cumulé</span><b>{money(data.maintenance.cout)}</b>
          {i.valeurBrute > 0 && <small className="aide">{` ${qte(Math.round(data.maintenance.cout / i.valeurBrute * 1000) / 10)} % du coût d'acquisition`}</small>}</div>}
      </div>
      {i.statut === "EnService" && i.amortissementTheorique != null && i.amortissementTheorique - i.cumulAmortissements > 0.0005 &&
        <Info>{`Dotations non encore comptabilisées à ce jour : ${money(i.amortissementTheorique - i.cumulAmortissements)}. Elles le seront au prochain lot de dotations.`}</Info>}
      <div className="onglets">{onglets.map(([k, l]) => <button key={k} className={onglet === k ? "actif" : ""} onClick={() => setOnglet(k)}>{l}</button>)}</div>
      {onglet === "fiche" && (
        <div className="gmao-grille">
          <div className="carte"><h2>Identification</h2><dl className="gmao-dl">
            <dt>Catégorie</dt><dd><span data-no-i18n>{i.categorie}</span> <small className="aide">({NATURES[i.nature]})</small></dd>
            {i.parentId && <><dt>Composant de</dt><dd><Link to={`/immobilisations/${i.parentId}`}>{i.parent}</Link></dd></>}
            <dt>Marque · modèle</dt><dd data-no-i18n>{[i.marque, i.modele].filter(Boolean).join(" · ") || "—"}</dd><dt>N° de série</dt><dd data-no-i18n>{i.numeroSerie ?? "—"}</dd>
            <dt>Fin de garantie</dt><dd>{date(i.finGarantie) || "—"}</dd>
            {i.notes && <><dt>Notes</dt><dd className="pre" data-no-i18n>{i.notes}</dd></>}
          </dl></div>
          <div className="carte"><h2>Acquisition</h2><dl className="gmao-dl">
            <dt>Mode</dt><dd>{MODES[i.modeAcquisition]}</dd><dt>Date d'acquisition</dt><dd>{date(i.dateAcquisition)}</dd>
            <dt>Fournisseur</dt><dd data-no-i18n>{i.fournisseur ?? "—"}</dd>
            <dt>Pièce</dt><dd>{i.factureAchatId ? <Link to={`/achats/factures/${i.factureAchatId}`}>{i.facture}</Link> : i.referencePiece ?? "—"}</dd>
            {i.amortissementsAnterieurs > 0 && <><dt>Reprise de l'existant</dt><dd>{`${money(i.amortissementsAnterieurs)} amortis au ${date(i.dateReprise)}`}</dd></>}
          </dl></div>
          <div className="carte"><h2>Amortissement</h2><dl className="gmao-dl">
            <dt>Mise en service</dt><dd>{date(i.dateMiseEnService) || "pas encore"}</dd>
            <dt>Mode</dt><dd>{METHODES[i.methode]}{i.coefficient && <>{` · coefficient ${qte(i.coefficient)}`}</>}</dd>
            {i.methode === "UnitesOeuvre" ? <><dt>Unités totales</dt><dd>{`${qte(i.unitesTotales)} ${i.equipement?.uniteCompteur ?? ""}`}{i.compteurInitial != null && <small className="aide">{` (compteur initial ${qte(i.compteurInitial)})`}</small>}</dd></>
              : <><dt>Durée d'utilité</dt><dd>{duree(i.dureeMois)}</dd></>}
            <dt>Valeur résiduelle</dt><dd>{money(i.valeurResiduelle)}</dd>
            {i.finAmortissement && <><dt>Fin d'amortissement</dt><dd>{date(i.finAmortissement)}</dd></>}
          </dl></div>
          <div className="carte"><h2>Affectation</h2><dl className="gmao-dl">
            <dt>Site</dt><dd data-no-i18n>{i.site}</dd><dt>Service</dt><dd data-no-i18n>{i.service ?? "—"}</dd><dt>Responsable</dt><dd data-no-i18n>{i.responsable ?? "—"}</dd>
            <dt>Emplacement</dt><dd data-no-i18n>{i.localisation ?? "—"}</dd>
          </dl></div>
          {sortie && <div className="carte"><h2>Sortie</h2><dl className="gmao-dl">
            <dt>Date · type</dt><dd>{`${date(i.dateSortie)} · ${SORTIES[i.typeSortie] ?? i.typeSortie}`}</dd>
            {i.typeSortie === "Cession" && <><dt>Prix de cession</dt><dd>{money(i.prixCession)}{i.acheteur && <span data-no-i18n>{` — ${i.acheteur}`}</span>}</dd></>}
            <dt>Valeur nette sortie</dt><dd>{money(i.valeurNetteSortie)}</dd>
            <dt>Résultat</dt><dd className={i.resultatSortie < 0 ? "rouge" : ""}>{`${money(i.resultatSortie)} (${i.resultatSortie >= 0 ? "plus-value" : "moins-value"})`}</dd>
            <dt>Motif</dt><dd data-no-i18n>{i.motifSortie}</dd>
          </dl></div>}
          <div className="carte"><h2>Équipement GMAO</h2>
            {i.equipement ? <dl className="gmao-dl"><dt>Équipement</dt><dd><Link to={`/gmao/equipements/${i.equipementId}`}>{i.equipement.code}</Link> <span data-no-i18n>{i.equipement.designation}</span></dd>
              <dt>État</dt><dd>{STATUTS_EQ[i.equipement.statut] ?? i.equipement.statut}</dd>{i.equipement.uniteCompteur && <><dt>Compteur</dt><dd>{`${qte(i.equipement.compteur)} ${i.equipement.uniteCompteur}`}</dd></>}</dl>
              : <p className="aide">Aucun équipement rattaché. À la mise en service, l'équipement GMAO peut être créé automatiquement ; sinon, rattachez-en un depuis « Modifier ».</p>}
          </div>
        </div>
      )}
      {onglet === "plan" && <PlanAmortissement data={data} />}
      {onglet === "couts" && (
        <table className="table">
          <thead><tr><th>Date</th><th>Élément de coût</th><th>Origine</th><th className="num">Montant</th></tr></thead>
          <tbody>{data.couts.map((c: any) => <tr key={c.id}><td>{date(c.date)}</td><td data-no-i18n>{c.libelle}</td>
            <td>{ORIGINES[c.origine]}{c.factureAchatId && <> · <Link to={`/achats/factures/${c.factureAchatId}`}>facture</Link></>}{c.ordreTravailId && <> · <Link to={`/gmao/ordres/${c.ordreTravailId}`}>ordre</Link></>}
              {c.ecritureId && <small className="aide"> écriture passée</small>}</td><td className="num">{money(c.montant)}</td></tr>)}
            <tr className="total"><td colSpan={3}>Valeur brute</td><td className="num">{money(i.valeurBrute)}</td></tr></tbody>
        </table>
      )}
      {onglet === "historique" && (
        <table className="table">
          <thead><tr><th>Date</th><th>Événement</th><th>Détail</th><th className="num">Montant</th><th>Par</th></tr></thead>
          <tbody>{data.evenements.map((e: any) => <tr key={e.id}><td>{date(e.date)}</td><td>{EVENEMENTS[e.type] ?? e.type}</td><td className="pre" data-no-i18n>{e.libelle}</td>
            <td className="num">{e.montant != null ? money(e.montant) : ""}</td><td data-no-i18n>{e.utilisateur}</td></tr>)}</tbody>
        </table>
      )}
      {onglet === "composants" && (
        <table className="table"><thead><tr><th>Code</th><th>Désignation</th><th>État</th><th className="num">Brut</th><th className="num">Valeur nette</th></tr></thead>
          <tbody>{data.composants.map((c: any) => <tr key={c.id}><td><Link to={`/immobilisations/${c.id}`}>{c.code}</Link></td><td data-no-i18n>{c.designation}</td><td>{badge(c.statut, STATUTS_IMMO)}</td>
            <td className="num">{money(c.valeurBrute)}</td><td className="num">{money(c.vnc)}</td></tr>)}</tbody></table>
      )}
      {onglet === "maintenance" && (
        <div className="gmao-grille">
          <div className="carte"><h2>Maintenance de l'équipement</h2>
            {!i.equipementId ? <p className="aide">Aucun équipement GMAO rattaché.</p> : data.maintenance ? <dl className="gmao-dl">
              <dt>Ordres de travail terminés</dt><dd>{data.maintenance.ordres}</dd><dt>Dont pannes</dt><dd>{data.maintenance.pannes}</dd>
              <dt>Coût cumulé</dt><dd>{money(data.maintenance.cout)}</dd><dt>Fiche équipement</dt><dd><Link to={`/gmao/equipements/${i.equipementId}`}>{i.equipement?.code}</Link></dd>
            </dl> : <p className="aide">Aucune intervention terminée.</p>}
          </div>
          <div className="carte"><h2>Améliorations à immobiliser</h2>
            <p className="aide">Un ordre de travail amélioratif qui augmente la capacité ou prolonge la durée de vie s'ajoute au coût du bien (IAS 16.13) : sa valeur est portée en production immobilisée.</p>
            {data.ordresAmelioratifs.length === 0 ? <p className="aide">Aucun ordre amélioratif terminé à immobiliser.</p> :
              <table className="table"><tbody>{data.ordresAmelioratifs.map((o: any) => <tr key={o.id}><td><Link to={`/gmao/ordres/${o.id}`}>{o.numero}</Link> <span data-no-i18n>{o.titre}</span></td>
                <td className="num">{money(o.coutTotal)}</td><td>{modif && <button className="btn petit" onClick={async () => {
                  if (await action(() => api.post(`/immobilisations/${i.id}/couts`, { date: today(), libelle: null, montant: 0, ligneFactureAchatId: null, ordreTravailId: o.id, version: i.version }), setErr,
                    `Immobiliser ${o.numero} (${money(o.coutTotal)}) ? Le coût du bien augmente et l'amortissement est recalculé sur la durée restante.`)) reload();
                }}>Immobiliser</button>}</td></tr>)}</tbody></table>}
          </div>
        </div>
      )}
      {onglet === "documents" && <PiecesJointes entite="Immobilisation" id={i.id} lectureSeule={sortie} />}
      {modal === "service" && <ModalMiseEnService i={i} onClose={(ok) => { setModal(""); if (ok) reload(); }} />}
      {modal === "affectation" && <ModalAffectation i={i} onClose={(ok) => { setModal(""); if (ok) reload(); }} />}
      {modal === "depreciation" && <ModalDepreciation i={i} onClose={(ok) => { setModal(""); if (ok) reload(); }} />}
      {modal === "revision" && <ModalRevision i={i} onClose={(ok) => { setModal(""); if (ok) reload(); }} />}
      {modal === "cout" && <ModalCout i={i} onClose={(ok) => { setModal(""); if (ok) reload(); }} />}
      {modal === "sortie" && <ModalSortie i={i} onClose={(ok) => { setModal(""); if (ok) reload(); }} />}
    </>
  );
}

function PlanAmortissement({ data }: { data: any }) {
  const i = data.immobilisation;
  const parAnnee = useMemo(() => {
    const m: Record<number, number> = {};
    for (const d of data.dotations) { const a = Number(String(d.au).slice(0, 4)); m[a] = (m[a] ?? 0) + d.montant; }
    return m;
  }, [data.dotations]);
  if (i.methode === "NonAmortissable") return <Info>Bien non amortissable (terrain, immobilisation financière) : seule une dépréciation peut réduire sa valeur.</Info>;
  if (!i.dateMiseEnService) return <Info>Le plan commence à la mise en service.</Info>;
  return (
    <>
      {i.methode === "UnitesOeuvre" && <p className="aide">Amortissement selon l'usage relevé sur le compteur de l'équipement GMAO : le plan s'arrête à l'exercice en cours.</p>}
      <table className="table">
        <thead><tr><th>Exercice</th><th>Période</th><th className="num">Valeur nette début</th><th className="num">Dotation</th><th className="num">Comptabilisé</th><th className="num">Cumul</th><th className="num">Dépréciations</th><th className="num">Valeur nette fin</th></tr></thead>
        <tbody>{data.plan.map((l: any) => <tr key={l.annee}><td>{l.annee}</td><td>{`${date(l.du)} → ${date(l.au)}`}</td><td className="num">{money(l.valeurDebut)}</td>
          <td className="num">{money(l.dotation)}</td><td className="num">{parAnnee[l.annee] ? money(parAnnee[l.annee]) : "—"}</td><td className="num">{money(l.cumul)}</td>
          <td className="num">{l.depreciations ? money(l.depreciations) : ""}</td><td className="num">{money(l.valeurNette)}</td></tr>)}</tbody>
      </table>
      <h3 className="gmao-titre">Dotations comptabilisées</h3>
      <table className="table"><thead><tr><th>Jusqu'au</th><th>Lot</th><th className="num">Montant</th></tr></thead>
        <tbody>{data.dotations.map((d: any) => <tr key={d.id}><td>{date(d.au)}</td><td>{d.lot ?? (d.sortie ? "Sortie" : "")}</td><td className="num">{money(d.montant)}</td></tr>)}
          {data.dotations.length === 0 && <tr><td colSpan={3} className="vide">Aucune dotation comptabilisée.</td></tr>}</tbody></table>
    </>
  );
}

// ───────────────────────── Actions de la fiche ─────────────────────────

function ModalMiseEnService({ i, onClose }: { i: any; onClose: (ok: boolean) => void }) {
  const ctx = useContexte();
  const [d, setD] = useState(today());
  const [compteur, setCompteur] = useState<number | "">("");
  const [creer, setCreer] = useState(true);
  const [err, setErr] = useState<string | null>(null);
  const corporelle = i.nature === "Corporelle";
  return (
    <Modal titre={`Mettre en service — ${i.code}`} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <p className="aide">L'amortissement commence à la date où le bien est prêt à être utilisé (IAS 16.55).</p>
      <div className="form-grille">
        <Field label="Date de mise en service"><input type="date" value={d} onChange={(e) => setD(e.target.value)} /></Field>
        {i.methode === "UnitesOeuvre" && <Field label="Compteur initial" aide="Vide : compteur actuel de l'équipement"><input type="number" value={compteur} onChange={(e) => setCompteur(e.target.value === "" ? "" : Number(e.target.value))} /></Field>}
        {corporelle && !i.equipementId && ctx?.gmaoActive && <div className="field checks large"><span>GMAO</span><label><input type="checkbox" checked={creer} onChange={(e) => setCreer(e.target.checked)} /> Créer l'équipement de maintenance correspondant</label></div>}
      </div>
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          if (await action(() => api.post(`/immobilisations/${i.id}/mise-en-service`, { date: d, compteurInitial: compteur === "" ? null : compteur, creerEquipement: creer && corporelle, version: i.version }), setErr)) onClose(true);
        }}>Mettre en service</button></div>
    </Modal>
  );
}

function ModalAffectation({ i, onClose }: { i: any; onClose: (ok: boolean) => void }) {
  const ctx = useContexte();
  const [s, setS] = useState<any>({ date: today(), depotId: i.depotId, serviceId: i.serviceId ?? "", responsableId: i.responsableId ?? "", localisation: i.localisation ?? "", motif: "" });
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre={`Affecter ou transférer — ${i.code}`} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Date"><input type="date" value={s.date} onChange={(e) => setS({ ...s, date: e.target.value })} /></Field>
        <Field label="Site"><select value={s.depotId} onChange={(e) => setS({ ...s, depotId: Number(e.target.value) })}><Options items={ctx?.depots} label="nom" vide={false} /></select></Field>
        <Field label="Service"><select value={s.serviceId} onChange={(e) => setS({ ...s, serviceId: e.target.value })}><Options items={ctx?.services} /></select></Field>
        <Field label="Responsable (détenteur)"><select value={s.responsableId} onChange={(e) => setS({ ...s, responsableId: e.target.value })}><Options items={ctx?.employes} label="nom" /></select></Field>
        <Field label="Emplacement" large><input value={s.localisation} onChange={(e) => setS({ ...s, localisation: e.target.value })} placeholder="Bâtiment B, bureau 12" /></Field>
        <Field label="Motif" large><input value={s.motif} onChange={(e) => setS({ ...s, motif: e.target.value })} placeholder="Mutation, réorganisation…" /></Field>
      </div>
      {i.equipementId && <p className="aide">L'équipement GMAO rattaché suit la nouvelle affectation.</p>}
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          if (await action(() => api.post(`/immobilisations/${i.id}/affectation`, { ...s, serviceId: s.serviceId || null, responsableId: s.responsableId || null, version: i.version }), setErr)) onClose(true);
        }}>Enregistrer</button></div>
    </Modal>
  );
}

function ModalDepreciation({ i, onClose }: { i: any; onClose: (ok: boolean) => void }) {
  const [s, setS] = useState<any>({ date: today(), valeurRecouvrable: i.vnc, motif: "" });
  const [err, setErr] = useState<string | null>(null);
  const ecart = i.vnc - Number(s.valeurRecouvrable || 0);
  return (
    <Modal titre={`Test de dépréciation — ${i.code}`} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <p className="aide">Valeur recouvrable = la plus élevée de la juste valeur diminuée des coûts de sortie et de la valeur d'utilité (IAS 36.18). En dessous de la valeur nette, une dépréciation est comptabilisée ; au-dessus, les dépréciations antérieures sont reprises.</p>
      <div className="form-grille">
        <Field label="Date du test"><input type="date" value={s.date} onChange={(e) => setS({ ...s, date: e.target.value })} /></Field>
        <Field label="Valeur recouvrable"><input type="number" step="0.001" value={s.valeurRecouvrable} onChange={(e) => setS({ ...s, valeurRecouvrable: e.target.value })} /></Field>
        <Field label="Indice ou motif" large><input value={s.motif} onChange={(e) => setS({ ...s, motif: e.target.value })} placeholder="Obsolescence, dommage, baisse d'activité…" /></Field>
      </div>
      <p>{ecart > 0 ? `Dépréciation estimée : ${money(ecart)}` : ecart < 0 ? `Reprise possible : ${money(Math.min(-ecart, i.cumulDepreciations))}` : "Aucun écart."}</p>
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          if (await action(() => api.post(`/immobilisations/${i.id}/depreciation`, { ...s, valeurRecouvrable: Number(s.valeurRecouvrable), version: i.version }), setErr)) onClose(true);
        }}>Comptabiliser</button></div>
    </Modal>
  );
}

function ModalRevision({ i, onClose }: { i: any; onClose: (ok: boolean) => void }) {
  const [s, setS] = useState<any>({ date: today(), dureeMois: i.dureeMois, valeurResiduelle: i.valeurResiduelle, motif: "" });
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre={`Réviser le plan — ${i.code}`} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <p className="aide">Changement d'estimation (IAS 16.51, IAS 8) : il s'applique à partir de la date, la valeur nette restante est étalée sur la durée restante.</p>
      <div className="form-grille">
        <Field label="À partir du"><input type="date" value={s.date} onChange={(e) => setS({ ...s, date: e.target.value })} /></Field>
        {i.methode === "UnitesOeuvre" ? null : <Field label="Nouvelle durée totale (mois)" aide={`Actuelle : ${duree(i.dureeMois)}`}><input type="number" min={1} value={s.dureeMois} onChange={(e) => setS({ ...s, dureeMois: Number(e.target.value) })} /></Field>}
        <Field label="Valeur résiduelle"><input type="number" step="0.001" min={0} value={s.valeurResiduelle} onChange={(e) => setS({ ...s, valeurResiduelle: Number(e.target.value) })} /></Field>
        <Field label="Motif" large><input value={s.motif} onChange={(e) => setS({ ...s, motif: e.target.value })} /></Field>
      </div>
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => { if (await action(() => api.post(`/immobilisations/${i.id}/revision`, { ...s, version: i.version }), setErr)) onClose(true); }}>Enregistrer</button></div>
    </Modal>
  );
}

function ModalCout({ i, onClose }: { i: any; onClose: (ok: boolean) => void }) {
  const ctx = useContexte();
  const [s, setS] = useState<any>({ date: today(), libelle: "", montant: 0 });
  const [err, setErr] = useState<string | null>(null);
  const [source, setSource] = useState<"saisie" | "stock">("saisie");
  const [choix, setChoix] = useState<ChoixStockValeur | null>(null);
  return (
    <Modal titre={`Dépense capitalisée — ${i.code}`} onClose={() => onClose(false)} large={source === "stock"}>
      <Erreur msg={err} />
      <div className="onglets"><button className={source === "saisie" ? "actif" : ""} onClick={() => setSource("saisie")}>Montant saisi</button>
        <button className={source === "stock" ? "actif" : ""} onClick={() => setSource("stock")}>Pièce ou matériel du stock</button></div>
      {source === "stock" ? (choix ? <>
        <p>{`${choix.article.code} — ${choix.article.designation}`}{choix.series.length ? ` (n° ${choix.series.join(", ")})` : ` × ${qte(choix.quantite)}`}{` — environ ${money(choix.article.cout * choix.quantite)}`}
          {" "}<button className="btn lien" onClick={() => setChoix(null)}>Changer</button></p>
        <p className="aide">La pièce sort du stock du dépôt à son coût (CMUP ou lot) et s'ajoute au coût du bien : remplacement d'un composant, extension (IAS 16.13).</p>
        <div className="form-grille">
          <Field label="Date"><input type="date" value={s.date} onChange={(e) => setS({ ...s, date: e.target.value })} /></Field>
          <Field label="Libellé" large aide="Vide : article et quantité"><input value={s.libelle} onChange={(e) => setS({ ...s, libelle: e.target.value })} /></Field>
        </div>
        <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
          <button className="btn primaire" onClick={async () => {
            if (await action(() => api.post(`/immobilisations/${i.id}/couts`, { date: s.date, libelle: s.libelle || null, montant: 0, ligneFactureAchatId: null, ordreTravailId: null, version: i.version,
              depotStockId: choix.depotId, articleId: choix.article.id, quantite: choix.quantite, lotId: choix.lotId, series: choix.series }), setErr)) onClose(true);
          }}>Sortir du stock et immobiliser</button></div>
      </> : <ChoixStock depots={ctx?.depots} depotId={i.depotId} action="Retenir" onChoix={setChoix} />) : <>
      <p className="aide">Seules les dépenses qui augmentent les avantages futurs (extension, rénovation, remplacement d'un composant) s'immobilisent ; l'entretien courant reste en charges (IAS 16.12-13). Pour une facture fournisseur, utilisez « Achats à immobiliser » ; pour un ordre de travail, l'onglet Maintenance.</p>
      <div className="form-grille">
        <Field label="Date"><input type="date" value={s.date} onChange={(e) => setS({ ...s, date: e.target.value })} /></Field>
        <Field label="Montant HT"><input type="number" step="0.001" min={0} value={s.montant} onChange={(e) => setS({ ...s, montant: Number(e.target.value) })} /></Field>
        <Field label="Libellé" large><input value={s.libelle} onChange={(e) => setS({ ...s, libelle: e.target.value })} /></Field>
      </div>
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          if (await action(() => api.post(`/immobilisations/${i.id}/couts`, { ...s, ligneFactureAchatId: null, ordreTravailId: null, version: i.version }), setErr)) onClose(true);
        }}>Ajouter</button></div>
      </>}
    </Modal>
  );
}

function ModalSortie({ i, onClose }: { i: any; onClose: (ok: boolean) => void }) {
  const [s, setS] = useState<any>({ date: today(), type: "Cession", prix: 0, acheteurId: null, motif: "" });
  const [err, setErr] = useState<string | null>(null);
  const estime = s.type === "Cession" ? Number(s.prix || 0) - i.vnc : -i.vnc;
  return (
    <Modal titre={`Sortie du registre — ${i.code}`} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <p className="aide">La dotation complémentaire jusqu'à la date de sortie est calculée, puis le bien est décomptabilisé (IAS 16.67) : brut, amortissements et dépréciations soldés, résultat de cession en produit ou en charge.</p>
      <div className="form-grille">
        <Field label="Date de sortie"><input type="date" value={s.date} onChange={(e) => setS({ ...s, date: e.target.value })} /></Field>
        <Field label="Type"><select value={s.type} onChange={(e) => setS({ ...s, type: e.target.value, prix: e.target.value === "Cession" ? s.prix : 0 })}>
          {Object.entries(SORTIES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        {s.type === "Cession" && <Field label="Prix de cession HT"><input type="number" step="0.001" min={0} value={s.prix} onChange={(e) => setS({ ...s, prix: Number(e.target.value) })} /></Field>}
        {s.type === "Cession" && <Field label="Acheteur (facultatif)" large><TierPicker value={s.acheteurId} onChange={(t) => setS({ ...s, acheteurId: t?.id ?? null })} /></Field>}
        <Field label="Motif" large><input value={s.motif} onChange={(e) => setS({ ...s, motif: e.target.value })} /></Field>
      </div>
      <p>{`Valeur nette à ce jour : ${money(i.vnc)} ; résultat estimé (avant dotation complémentaire) : ${money(estime)}`}</p>
      {i.equipementId && <p className="aide">L'équipement GMAO rattaché sera réformé, ses plans préventifs désactivés.</p>}
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn danger" onClick={async () => {
          if (await action(() => api.post(`/immobilisations/${i.id}/sortie`, { ...s, version: i.version }), setErr, "Enregistrer la sortie de ce bien ? L'écriture de sortie est générée.")) onClose(true);
        }}>Enregistrer la sortie</button></div>
    </Modal>
  );
}

// ───────────────────────── Formulaire ─────────────────────────

export function ImmoForm() {
  const { id } = useParams();
  const [sp] = useSearchParams();
  const ctx = useContexte();
  const nav = useNavigate();
  const [s, setS] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [existant, setExistant] = useState<any>(null);
  useEffect(() => {
    (async () => {
      try {
        if (id) {
          const d: any = await api.get(`/immobilisations/${id}`);
          const i = d.immobilisation;
          setExistant(i);
          setS({ ...i, couts: d.couts.map((c: any) => ({ ...c })), serviceId: i.serviceId ?? "", responsableId: i.responsableId ?? "", parentId: i.parentId ?? "" });
        } else {
          const base: any = {
            code: "", designation: "", categorieId: "", parentId: "", modeAcquisition: "Achat", dateAcquisition: today(), fournisseurId: null, factureAchatId: null, referencePiece: "",
            valeurResiduelle: 0, methode: null, dureeMois: null, coefficient: null, unitesTotales: null, depotId: "", serviceId: "", responsableId: "", localisation: "",
            numeroSerie: "", marque: "", modele: "", finGarantie: "", equipementId: null, notes: "", dateReprise: "", amortissementsAnterieurs: 0,
            couts: [{ id: null, date: today(), libelle: "Prix d'achat", montant: 0, origine: "Saisie" }], version: 0,
          };
          const eq = sp.get("equipementId");
          if (eq) {
            const m: any = await api.get(`/immobilisations/modele-equipement/${eq}`);
            Object.assign(base, {
              designation: m.designation, categorieId: m.categorieId ?? "", dateAcquisition: m.dateAcquisition ?? today(), fournisseurId: m.fournisseurId, factureAchatId: m.factureAchatId,
              referencePiece: m.referencePiece ?? "", depotId: m.depotId, responsableId: m.responsableId ?? "", localisation: m.localisation ?? "", numeroSerie: m.numeroSerie ?? "",
              marque: m.marque ?? "", modele: m.modele ?? "", finGarantie: m.finGarantie ?? "", equipementId: m.equipementId, dureeMois: m.dureeMois || null,
              couts: [{ id: null, date: m.dateAcquisition ?? today(), libelle: "Coût d'acquisition (fiche équipement)", montant: m.cout, origine: "Saisie" }],
            });
          }
          setS(base);
        }
      } catch (e: any) { setErr(e.message); }
    })();
  }, [id, sp]);
  useEffect(() => { if (s && !s.depotId && ctx?.depots?.length) setS({ ...s, depotId: ctx.depots[0].id }); }, [ctx, s]);
  if (!s) return <><ImmoNav /><Erreur msg={err} /></>;
  const cat = ctx?.categories?.find((c: any) => c.id === Number(s.categorieId));
  const methode = s.methode ?? cat?.methode;
  const verrouille = existant && existant.statut !== "EnCours";
  const set = (k: string, v: any) => setS({ ...s, [k]: v });
  const total = (s.couts ?? []).reduce((a: number, c: any) => a + Number(c.montant || 0), 0);
  const enregistrer = async () => {
    const corps = {
      ...s, categorieId: Number(s.categorieId), parentId: s.parentId ? Number(s.parentId) : null, depotId: Number(s.depotId), serviceId: s.serviceId ? Number(s.serviceId) : null,
      responsableId: s.responsableId ? Number(s.responsableId) : null, finGarantie: s.finGarantie || null, dateReprise: s.dateReprise || null, methode: s.methode || null,
      dureeMois: s.dureeMois ? Number(s.dureeMois) : null, coefficient: s.coefficient ? Number(s.coefficient) : null, unitesTotales: s.unitesTotales ? Number(s.unitesTotales) : null,
      couts: (s.couts ?? []).filter((c: any) => ["Saisie", "Reprise"].includes(c.origine ?? "Saisie")).map((c: any) => ({ id: c.id ?? null, date: c.date || null, libelle: c.libelle, montant: Number(c.montant || 0) })),
    };
    const r: any = await action(() => id ? api.put(`/immobilisations/${id}`, corps) : api.post("/immobilisations", corps), setErr);
    if (r) nav(`/immobilisations/${r.id}`);
  };
  return (
    <>
      <PageHeader titre={id ? `Modifier ${existant?.code ?? ""}` : "Nouvelle immobilisation"}>
        <button className="btn" onClick={() => nav(-1)}>Annuler</button>
        <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
      </PageHeader>
      <ImmoNav />
      <Erreur msg={err} />
      {s.equipementId && !id && <Info>Valeurs reprises de la fiche équipement GMAO : vérifiez la catégorie et le coût.</Info>}
      {verrouille && <Info>Bien en service : l'acquisition et le plan ne se modifient plus ici (utilisez « Réviser le plan », « Test de dépréciation » ou « Ajouter une dépense »).</Info>}
      <div className="carte">
        <h2>Identification et acquisition</h2>
        <div className="form-grille">
          {!id && <Field label="Code" aide="Vide = automatique"><input value={s.code} onChange={(e) => set("code", e.target.value)} /></Field>}
          <Field label="Désignation *" large><input value={s.designation} onChange={(e) => set("designation", e.target.value)} /></Field>
          <Field label="Catégorie *"><select disabled={verrouille} value={s.categorieId} onChange={(e) => set("categorieId", e.target.value)}><Options items={ctx?.categories?.filter((c: any) => c.actif || c.id === Number(s.categorieId))} label={(c: any) => `${c.code} — ${c.libelle}`} /></select></Field>
          <Field label="Mode d'acquisition"><select disabled={verrouille} value={s.modeAcquisition} onChange={(e) => set("modeAcquisition", e.target.value)}>{Object.entries(MODES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
          <Field label="Date d'acquisition"><input type="date" disabled={verrouille} value={s.dateAcquisition} onChange={(e) => set("dateAcquisition", e.target.value)} /></Field>
          <Field label="Fournisseur"><TierPicker value={s.fournisseurId} type="fournisseur" label={existant?.fournisseur} onChange={(t) => set("fournisseurId", t?.id ?? null)} /></Field>
          <Field label="Pièce (facture, acte…)"><input value={s.referencePiece ?? ""} onChange={(e) => set("referencePiece", e.target.value)} /></Field>
          <Field label="Marque"><input value={s.marque ?? ""} onChange={(e) => set("marque", e.target.value)} /></Field>
          <Field label="Modèle"><input value={s.modele ?? ""} onChange={(e) => set("modele", e.target.value)} /></Field>
          <Field label="N° de série"><input value={s.numeroSerie ?? ""} onChange={(e) => set("numeroSerie", e.target.value)} /></Field>
          <Field label="Fin de garantie"><input type="date" value={s.finGarantie ?? ""} onChange={(e) => set("finGarantie", e.target.value)} /></Field>
          <Field label="Composant de" aide="Approche par composants (IAS 16.43) : durée d'utilité propre"><ParentPicker value={s.parentId} exclure={id ? Number(id) : null} onChange={(v) => set("parentId", v)} /></Field>
        </div>
      </div>
      <div className="carte">
        <h2>Coût d'entrée</h2>
        <p className="aide">Prix d'achat net de remises et de taxes récupérables, plus les frais directement attribuables : transport, installation, montage, honoraires (IAS 16.16-17).</p>
        {verrouille && existant.statut === "EnService" && <Info>{`Coût d'entrée figé depuis la mise en service du ${date(existant.dateMiseEnService)}. Pour corriger une erreur, utilisez « Annuler la mise en service » sur la fiche (tant qu'aucun amortissement n'est enregistré), modifiez puis remettez en service ; pour un coût supplémentaire, « Ajouter une dépense ».`}</Info>}
        <table className="table">
          <thead><tr><th>Date</th><th>Élément</th><th className="num">Montant HT</th><th></th></tr></thead>
          <tbody>{(s.couts ?? []).map((c: any, n: number) => {
            const libre = !verrouille && ["Saisie", "Reprise"].includes(c.origine ?? "Saisie");
            const maj = (k: string, v: any) => set("couts", s.couts.map((x: any, j: number) => j === n ? { ...x, [k]: v } : x));
            return <tr key={n}><td>{libre ? <input type="date" value={c.date ?? ""} onChange={(e) => maj("date", e.target.value)} /> : date(c.date)}</td>
              <td>{libre ? <input value={c.libelle} onChange={(e) => maj("libelle", e.target.value)} /> : <span data-no-i18n>{c.libelle}</span>}</td>
              <td className="num">{libre ? <input type="number" step="0.001" min={0} value={c.montant} onChange={(e) => maj("montant", e.target.value)} /> : money(c.montant)}</td>
              <td>{libre && <button className="btn lien" aria-label="Retirer" onClick={() => set("couts", s.couts.filter((_: any, j: number) => j !== n))}>✕</button>}</td></tr>;
          })}
            <tr className="total"><td colSpan={2}>Valeur brute</td><td className="num">{money(total)}</td><td /></tr></tbody>
        </table>
        {!verrouille && <button className="btn" onClick={() => set("couts", [...(s.couts ?? []), { id: null, date: s.dateAcquisition, libelle: "", montant: 0, origine: "Saisie" }])}>+ Frais accessoire</button>}
      </div>
      <div className="carte">
        <h2>Amortissement</h2>
        <div className="form-grille">
          <Field label="Mode" aide={cat ? `Catégorie : ${METHODES[cat.methode]}, ${cat.methode === "NonAmortissable" ? "—" : duree(cat.dureeMois)}` : undefined}>
            <select disabled={verrouille} value={s.methode ?? ""} onChange={(e) => set("methode", e.target.value || null)}><option value="">Celui de la catégorie</option>
              {Object.entries(METHODES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
          {methode !== "NonAmortissable" && methode !== "UnitesOeuvre" && <Field label="Durée d'utilité (mois)" aide="Vide : celle de la catégorie"><input type="number" min={1} disabled={verrouille} value={s.dureeMois ?? ""} onChange={(e) => set("dureeMois", e.target.value)} placeholder={cat ? String(cat.dureeMois) : ""} /></Field>}
          {methode === "Degressif" && <Field label="Coefficient" aide="1,5 (3-4 ans) · 2 (5-6 ans) · 2,5 (au-delà)"><input type="number" step="0.25" disabled={verrouille} value={s.coefficient ?? ""} onChange={(e) => set("coefficient", e.target.value)} placeholder={cat?.coefficient ?? ""} /></Field>}
          {methode === "UnitesOeuvre" && <Field label="Unités d'œuvre totales" aide="Heures, km, cycles attendus sur la durée de vie (compteur de l'équipement GMAO)"><input type="number" min={1} disabled={verrouille} value={s.unitesTotales ?? ""} onChange={(e) => set("unitesTotales", e.target.value)} /></Field>}
          {methode !== "NonAmortissable" && <Field label="Valeur résiduelle"><input type="number" step="0.001" min={0} disabled={verrouille} value={s.valeurResiduelle} onChange={(e) => set("valeurResiduelle", Number(e.target.value))} /></Field>}
          {s.modeAcquisition === "Reprise" && !verrouille && <>
            <Field label="Amortissements antérieurs repris"><input type="number" step="0.001" min={0} value={s.amortissementsAnterieurs} onChange={(e) => set("amortissementsAnterieurs", Number(e.target.value))} /></Field>
            <Field label="Arrêtés au"><input type="date" value={s.dateReprise ?? ""} onChange={(e) => set("dateReprise", e.target.value)} /></Field>
          </>}
        </div>
      </div>
      <div className="carte">
        <h2>Affectation</h2>
        <div className="form-grille">
          <Field label="Site *"><select value={s.depotId} onChange={(e) => set("depotId", e.target.value)}><Options items={ctx?.depots} label="nom" vide={false} /></select></Field>
          <Field label="Service"><select value={s.serviceId} onChange={(e) => set("serviceId", e.target.value)}><Options items={ctx?.services} /></select></Field>
          <Field label="Responsable (détenteur)"><select value={s.responsableId} onChange={(e) => set("responsableId", e.target.value)}><Options items={ctx?.employes} label="nom" /></select></Field>
          <Field label="Emplacement"><input value={s.localisation ?? ""} onChange={(e) => set("localisation", e.target.value)} /></Field>
          <Field label="Notes" large><textarea rows={2} value={s.notes ?? ""} onChange={(e) => set("notes", e.target.value)} /></Field>
        </div>
        {id && <p className="aide">Après la mise en service, changez l'affectation avec « Affecter / transférer » pour l'historiser.</p>}
      </div>
    </>
  );
}

function ParentPicker({ value, exclure, onChange }: { value: any; exclure: number | null; onChange: (v: any) => void }) {
  const { data } = useLoad<any>(`/immobilisations${qs({ page: 1 })}`);
  const items = (data?.items ?? []).filter((x: any) => !x.parentId && x.id !== exclure);
  return <select value={value ?? ""} onChange={(e) => onChange(e.target.value)}><Options items={items} label={(x: any) => `${x.code} — ${x.designation}`} /></select>;
}

// ───────────────────────── Achats à immobiliser ─────────────────────────

export function ImmoAchats() {
  const [tout, setTout] = useState(false);
  const { data, error, reload } = useLoad<any[]>(`/immobilisations/a-immobiliser${qs({ tout: tout || null })}`, [tout]);
  const [ligne, setLigne] = useState<any>(null);
  const peut = usePeut();
  return (
    <>
      <PageHeader titre="Achats à immobiliser" />
      <ImmoNav />
      <p className="aide">Lignes de factures fournisseurs validées imputées à un compte d'immobilisation, ou biens non stockés au-dessus du seuil d'immobilisation. Une ligne de plusieurs unités peut donner un bien par unité ; les frais de la même facture (transport, installation) s'ajoutent au coût.</p>
      <div className="filtres"><label><input type="checkbox" checked={tout} onChange={(e) => setTout(e.target.checked)} /> Afficher toutes les lignes des 12 derniers mois</label></div>
      <Erreur msg={error} />
      <table className="table">
        <thead><tr><th>Facture</th><th>Fournisseur</th><th>Ligne</th><th className="num">Qté</th><th className="num">Montant HT</th><th className="num">Déjà immobilisé</th><th>Compte</th><th></th></tr></thead>
        <tbody>
          {(data ?? []).map((l: any) => (
            <tr key={l.ligneId}><td><Link to={`/achats/factures/${l.factureId}`}>{l.numero}</Link><br /><small>{date(l.date)} · <span data-no-i18n>{l.numeroFournisseur}</span></small></td>
              <td data-no-i18n>{l.fournisseur}</td><td data-no-i18n>{l.designation}</td><td className="num">{qte(l.quantite)}</td><td className="num">{money(l.montantHt)}</td>
              <td className="num">{l.immobilise ? money(l.immobilise) : ""}</td><td data-no-i18n>{l.compte}{l.classeImmobilisation && <small className="aide"> immo</small>}</td>
              <td>{peut("immobilisations", "creer") && l.reste > 0 && <button className="btn petit primaire" onClick={() => setLigne(l)}>Immobiliser</button>}</td></tr>
          ))}
          {data && data.length === 0 && <tr><td colSpan={8} className="vide">Aucun achat à immobiliser.</td></tr>}
        </tbody>
      </table>
      {ligne && <ModalImmobiliserAchat l={ligne} autres={(data ?? []).filter((x: any) => x.factureId === ligne.factureId && x.ligneId !== ligne.ligneId && x.reste > 0)}
        onClose={(ok) => { setLigne(null); if (ok) reload(); }} />}
    </>
  );
}

function ModalImmobiliserAchat({ l, autres, onClose }: { l: any; autres: any[]; onClose: (ok: boolean) => void }) {
  const ctx = useContexte();
  const nav = useNavigate();
  const [s, setS] = useState<any>({ nombre: Math.max(1, Math.round(l.quantite)), categorieId: "", designation: l.designation, depotId: "", serviceId: "", responsableId: "", localisation: "",
    lignesFrais: [] as number[], miseEnService: true, dateMiseEnService: l.date, creerEquipement: true, valeurResiduelle: 0 });
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { if (!s.depotId && ctx?.depots?.length) setS((x: any) => ({ ...x, depotId: ctx.depots[0].id, creerEquipement: ctx.immoCreerEquipement })); }, [ctx]);
  const frais = autres.filter((a) => s.lignesFrais.includes(a.ligneId)).reduce((t, a) => t + a.reste, 0);
  return (
    <Modal titre="Immobiliser une ligne d'achat" onClose={() => onClose(false)} large>
      <Erreur msg={err} />
      <p><b data-no-i18n>{l.designation}</b> — {`${money(l.reste)} à immobiliser (facture ${l.numero})`}</p>
      <div className="form-grille">
        <Field label="Catégorie *"><select value={s.categorieId} onChange={(e) => setS({ ...s, categorieId: e.target.value })}><Options items={ctx?.categories?.filter((c: any) => c.actif)} label={(c: any) => `${c.code} — ${c.libelle}`} /></select></Field>
        <Field label="Nombre de biens" aide="Un bien par unité, coût réparti à parts égales"><input type="number" min={1} max={500} value={s.nombre} onChange={(e) => setS({ ...s, nombre: Number(e.target.value) })} /></Field>
        <Field label="Désignation" large><input value={s.designation} onChange={(e) => setS({ ...s, designation: e.target.value })} /></Field>
        <Field label="Site"><select value={s.depotId} onChange={(e) => setS({ ...s, depotId: e.target.value })}><Options items={ctx?.depots} label="nom" vide={false} /></select></Field>
        <Field label="Service"><select value={s.serviceId} onChange={(e) => setS({ ...s, serviceId: e.target.value })}><Options items={ctx?.services} /></select></Field>
        <Field label="Responsable"><select value={s.responsableId} onChange={(e) => setS({ ...s, responsableId: e.target.value })}><Options items={ctx?.employes} label="nom" /></select></Field>
        <Field label="Emplacement"><input value={s.localisation} onChange={(e) => setS({ ...s, localisation: e.target.value })} /></Field>
        <Field label="Valeur résiduelle (par bien)"><input type="number" min={0} step="0.001" value={s.valeurResiduelle} onChange={(e) => setS({ ...s, valeurResiduelle: Number(e.target.value) })} /></Field>
      </div>
      {autres.length > 0 && <>
        <h3 className="gmao-titre">Frais accessoires de la même facture</h3>
        {autres.map((a) => <label key={a.ligneId} className="immo-choix"><input type="checkbox" checked={s.lignesFrais.includes(a.ligneId)}
          onChange={(e) => setS({ ...s, lignesFrais: e.target.checked ? [...s.lignesFrais, a.ligneId] : s.lignesFrais.filter((x: number) => x !== a.ligneId) })} /> <span data-no-i18n>{a.designation}</span> — {money(a.reste)}</label>)}
      </>}
      <div className="form-grille">
        <div className="field checks large"><span>Mise en service</span><label><input type="checkbox" checked={s.miseEnService} onChange={(e) => setS({ ...s, miseEnService: e.target.checked })} /> Le bien est prêt à l'emploi</label></div>
        {s.miseEnService && <Field label="Date de mise en service"><input type="date" value={s.dateMiseEnService} onChange={(e) => setS({ ...s, dateMiseEnService: e.target.value })} /></Field>}
        {s.miseEnService && ctx?.gmaoActive && <div className="field checks"><span>GMAO</span><label><input type="checkbox" checked={s.creerEquipement} onChange={(e) => setS({ ...s, creerEquipement: e.target.checked })} /> Créer l'équipement de maintenance</label></div>}
      </div>
      <p>{`Coût par bien : ${money((l.reste + frais) / Math.max(1, s.nombre))}`}</p>
      <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          const r: any = await action(() => api.post("/immobilisations/depuis-achat", {
            ligneFactureAchatId: l.ligneId, nombre: s.nombre, categorieId: Number(s.categorieId), designation: s.designation, depotId: Number(s.depotId),
            serviceId: s.serviceId ? Number(s.serviceId) : null, responsableId: s.responsableId ? Number(s.responsableId) : null, localisation: s.localisation || null,
            lignesFrais: s.lignesFrais, miseEnService: s.miseEnService ? s.dateMiseEnService : null, creerEquipement: s.creerEquipement, valeurResiduelle: s.valeurResiduelle,
          }), setErr);
          if (r) { if (r.ids.length === 1) nav(`/immobilisations/${r.ids[0]}`); else onClose(true); }
        }}>Immobiliser</button></div>
    </Modal>
  );
}

// ───────────────────────── Depuis le stock ─────────────────────────

/** Immobiliser un bien pris dans le stock d'un dépôt : matériel acheté pour le stock puis affecté à l'usage interne. */
export function ImmoStock() {
  const ctx = useContexte();
  const nav = useNavigate();
  const [choix, setChoix] = useState<ChoixStockValeur | null>(null);
  const [s, setS] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [fait, setFait] = useState<any>(null);
  const retenir = (v: ChoixStockValeur) => {
    setChoix(v); setErr(null);
    setS({ categorieId: "", designation: v.article.designation, unBienParUnite: v.quantite > 1, depotId: v.depotId, serviceId: "", responsableId: "", localisation: "",
      date: today(), miseEnService: true, dateMiseEnService: today(), creerEquipement: ctx?.immoCreerEquipement ?? true, valeurResiduelle: 0 });
  };
  const nombre = choix ? (s?.unBienParUnite ? (choix.series.length || Math.floor(choix.quantite)) : 1) : 0;
  return (
    <>
      <PageHeader titre="Immobiliser depuis le stock" />
      <ImmoNav />
      <p className="aide">Un article stocké (acheté pour le stock ou la revente) affecté à l'usage interne de l'entreprise devient une immobilisation : il sort du stock du dépôt à son coût (CMUP ou lot), et l'écriture d'entrée en immobilisation est passée en production immobilisée.</p>
      <Erreur msg={err} />
      {fait && <Info>{`${fait.crees} immobilisation(s) créée(s) : ${fait.codes.join(", ")}.`} <Link to={fait.ids.length === 1 ? `/immobilisations/${fait.ids[0]}` : "/immobilisations/registre"}>Ouvrir</Link></Info>}
      {!choix ? <div className="carte"><h2>1. Choisir l'article dans le stock d'un dépôt</h2><ChoixStock depots={ctx?.depots} action="Immobiliser" onChoix={retenir} /></div> : <>
        <div className="carte">
          <h2>1. Article prélevé</h2>
          <p><b>{choix.article.code}</b> <span data-no-i18n>{choix.article.designation}</span>
            {` — ${choix.series.length ? `${choix.series.length} n° de série` : qte(choix.quantite)} · ${ctx?.depots?.find((d: any) => d.id === choix.depotId)?.nom ?? ""} · coût estimé ${money(choix.article.cout * choix.quantite)}`}
            {" "}<button className="btn lien" onClick={() => { setChoix(null); setS(null); }}>Changer</button></p>
          {choix.series.length > 0 && <p className="aide" data-no-i18n>{choix.series.join(", ")}</p>}
        </div>
        <div className="carte">
          <h2>2. Immobilisation</h2>
          <div className="form-grille">
            <Field label="Catégorie *"><select value={s.categorieId} onChange={(e) => setS({ ...s, categorieId: e.target.value })}><Options items={ctx?.categories?.filter((c: any) => c.actif)} label={(c: any) => `${c.code} — ${c.libelle}`} /></select></Field>
            <Field label="Désignation" large><input value={s.designation} onChange={(e) => setS({ ...s, designation: e.target.value })} /></Field>
            <Field label="Date d'affectation"><input type="date" value={s.date} onChange={(e) => setS({ ...s, date: e.target.value })} /></Field>
            {(choix.quantite > 1) && <div className="field checks large"><span>Découpage</span><label><input type="checkbox" checked={s.unBienParUnite} onChange={(e) => setS({ ...s, unBienParUnite: e.target.checked })} />
              {choix.series.length ? " Un bien par n° de série" : " Un bien par unité (sinon un seul bien pour toute la quantité)"}</label></div>}
            <Field label="Valeur résiduelle (par bien)"><input type="number" min={0} step="0.001" value={s.valeurResiduelle} onChange={(e) => setS({ ...s, valeurResiduelle: Number(e.target.value) })} /></Field>
          </div>
          <h3 className="gmao-titre">Affectation</h3>
          <div className="form-grille">
            <Field label="Site"><select value={s.depotId} onChange={(e) => setS({ ...s, depotId: Number(e.target.value) })}><Options items={ctx?.depots} label="nom" vide={false} /></select></Field>
            <Field label="Service"><select value={s.serviceId} onChange={(e) => setS({ ...s, serviceId: e.target.value })}><Options items={ctx?.services} /></select></Field>
            <Field label="Responsable (détenteur)"><select value={s.responsableId} onChange={(e) => setS({ ...s, responsableId: e.target.value })}><Options items={ctx?.employes} label="nom" /></select></Field>
            <Field label="Emplacement"><input value={s.localisation} onChange={(e) => setS({ ...s, localisation: e.target.value })} /></Field>
            <div className="field checks large"><span>Mise en service</span><label><input type="checkbox" checked={s.miseEnService} onChange={(e) => setS({ ...s, miseEnService: e.target.checked })} /> Le bien est prêt à l'emploi</label></div>
            {s.miseEnService && <Field label="Date de mise en service"><input type="date" value={s.dateMiseEnService} onChange={(e) => setS({ ...s, dateMiseEnService: e.target.value })} /></Field>}
            {s.miseEnService && ctx?.gmaoActive && <div className="field checks"><span>GMAO</span><label><input type="checkbox" checked={s.creerEquipement} onChange={(e) => setS({ ...s, creerEquipement: e.target.checked })} /> Créer l'équipement de maintenance</label></div>}
          </div>
          <div className="actions"><span className="aide">{`${nombre} bien(s) à créer`}</span><span style={{ flex: 1 }} />
            <button className="btn" onClick={() => nav("/immobilisations")}>Annuler</button>
            <button className="btn primaire" onClick={async () => {
              const r: any = await action(() => api.post("/immobilisations/depuis-stock", {
                depotStockId: choix.depotId, articleId: choix.article.id, quantite: choix.quantite, lotId: choix.lotId, series: choix.series, unBienParUnite: s.unBienParUnite,
                categorieId: Number(s.categorieId), designation: s.designation || null, depotId: Number(s.depotId), serviceId: s.serviceId ? Number(s.serviceId) : null,
                responsableId: s.responsableId ? Number(s.responsableId) : null, localisation: s.localisation || null, date: s.date,
                miseEnService: s.miseEnService ? s.dateMiseEnService : null, creerEquipement: s.creerEquipement, valeurResiduelle: s.valeurResiduelle,
              }), setErr, `Sortir cet article du stock et créer ${nombre} immobilisation(s) ?`);
              if (r) { if (r.ids.length === 1) nav(`/immobilisations/${r.ids[0]}`); else { setFait(r); setChoix(null); setS(null); } }
            }}>Sortir du stock et immobiliser</button></div>
        </div>
      </>}
    </>
  );
}

// ───────────────────────── Dotations ─────────────────────────

export function ImmoDotations() {
  const [au, setAu] = useState(finMoisPrecedent());
  const [apercu, setApercu] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const { data: lots, reload } = useLoad<any[]>("/immobilisations/dotations");
  const peut = usePeut();
  const voir = async () => { setApercu(null); const r = await action(() => api.get(`/immobilisations/dotations/apercu?au=${au}`), setErr); if (r) setApercu(r); };
  return (
    <>
      <PageHeader titre="Dotations aux amortissements" />
      <ImmoNav />
      <Erreur msg={err} />
      <div className="carte">
        <h2>Générer les dotations</h2>
        <p className="aide">Chaque bien est amorti jusqu'à la date choisie (fin de mois ou d'exercice), au prorata des jours depuis sa mise en service ; seul l'écart avec ce qui est déjà comptabilisé est passé. Une écriture d'opérations diverses est créée en brouillard, à valider en comptabilité.</p>
        <div className="filtres">
          <label>Jusqu'au <input type="date" value={au} onChange={(e) => { setAu(e.target.value); setApercu(null); }} /></label>
          <button className="btn" onClick={voir}>Aperçu</button>
          {peut("immobilisations", "creer") && apercu?.nombre > 0 && <button className="btn primaire" onClick={async () => {
            if (await action(() => api.post("/immobilisations/dotations", { au }), setErr, `Comptabiliser ${money(apercu.total)} de dotations au ${date(au)} ?`)) { setApercu(null); reload(); }
          }}>Générer et comptabiliser</button>}
        </div>
        {apercu && (apercu.nombre === 0 ? <Info>Rien à comptabiliser à cette date.</Info> : <>
          <table className="table"><thead><tr><th>Catégorie</th><th className="num">Biens</th><th className="num">Dotation</th></tr></thead>
            <tbody>{apercu.categories.map((c: any) => <tr key={c.categorie}><td data-no-i18n>{c.categorie}</td><td className="num">{c.nombre}</td><td className="num">{money(c.montant)}</td></tr>)}
              <tr className="total"><td>Total</td><td className="num">{apercu.nombre}</td><td className="num">{money(apercu.total)}</td></tr></tbody></table>
          <details className="sup-valeurs"><summary>{`Détail par bien (${apercu.nombre})`}</summary>
            <table className="table"><tbody>{apercu.lignes.map((x: any) => <tr key={x.id}><td><Link to={`/immobilisations/${x.id}`}>{x.code}</Link></td><td data-no-i18n>{x.designation}</td>
              <td className="num">{money(x.deja)}</td><td className="num">{money(x.montant)}</td></tr>)}</tbody></table></details>
        </>)}
      </div>
      <h3 className="gmao-titre">Lots comptabilisés</h3>
      <table className="table">
        <thead><tr><th>Lot</th><th>Période</th><th className="num">Biens</th><th className="num">Montant</th><th>Écriture</th><th>Par</th><th></th></tr></thead>
        <tbody>{(lots ?? []).map((l: any, n: number) => <tr key={l.id}><td>{l.numero}</td><td>{`${date(l.du)} → ${date(l.au)}`}</td><td className="num">{l.nombre}</td><td className="num">{money(l.total)}</td>
          <td>{l.ecriture ? (l.ecriture.statut === "Validee" ? `${l.ecriture.numero} (validée)` : "brouillard") : "—"}</td><td data-no-i18n>{l.creePar}</td>
          <td>{n === 0 && peut("immobilisations", "supprimer") && l.ecriture?.statut !== "Validee" && <button className="btn petit" onClick={async () => {
            if (await action(() => api.del(`/immobilisations/dotations/${l.id}`), setErr, `Annuler le lot ${l.numero} ? Son écriture en brouillard est supprimée.`)) reload();
          }}>Annuler</button>}</td></tr>)}
          {lots && lots.length === 0 && <tr><td colSpan={7} className="vide">Aucun lot.</td></tr>}</tbody>
      </table>
    </>
  );
}

// ───────────────────────── Inventaire physique ─────────────────────────

export function ImmoInventaires() {
  const ctx = useContexte();
  const { data } = useLoad<any[]>("/immobilisations/inventaires");
  const [s, setS] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const nav = useNavigate();
  const peut = usePeut();
  return (
    <>
      <PageHeader titre="Inventaire physique des immobilisations">
        {peut("immobilisations", "creer") && <button className="btn primaire" onClick={() => setS({ libelle: "", date: today(), depotId: "", serviceId: "" })}>+ Nouvel inventaire</button>}
      </PageHeader>
      <ImmoNav />
      <Erreur msg={err} />
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Libellé</th><th>Périmètre</th><th className="num">Vérifiés</th><th className="num">Écarts</th><th>État</th></tr></thead>
        <tbody>{(data ?? []).map((x: any) => <tr key={x.id} className="clic" onClick={() => nav(`/immobilisations/inventaires/${x.id}`)}><td>{x.numero}</td><td>{date(x.date)}</td><td data-no-i18n>{x.libelle}</td>
          <td data-no-i18n>{[x.site, x.service].filter(Boolean).join(" / ") || "Tous les biens"}</td><td className="num">{`${x.verifiees} / ${x.total}`}</td><td className="num">{x.ecarts}</td>
          <td>{x.statut === "Cloture" ? <Badge statut="Cloture" libelle="Clôturé" /> : <Badge statut="EnCours" libelle="En cours" />}</td></tr>)}
          {data && data.length === 0 && <tr><td colSpan={7} className="vide">Aucun inventaire.</td></tr>}</tbody>
      </table>
      {s && <Modal titre="Nouvel inventaire" onClose={() => setS(null)}>
        <Erreur msg={err} />
        <div className="form-grille">
          <Field label="Libellé" large><input value={s.libelle} onChange={(e) => setS({ ...s, libelle: e.target.value })} placeholder="Inventaire annuel" /></Field>
          <Field label="Date"><input type="date" value={s.date} onChange={(e) => setS({ ...s, date: e.target.value })} /></Field>
          <Field label="Site"><select value={s.depotId} onChange={(e) => setS({ ...s, depotId: e.target.value })}><Options items={ctx?.depots} label="nom" vide="Tous" /></select></Field>
          <Field label="Service"><select value={s.serviceId} onChange={(e) => setS({ ...s, serviceId: e.target.value })}><Options items={ctx?.services} vide="Tous" /></select></Field>
        </div>
        <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => setS(null)}>Annuler</button>
          <button className="btn primaire" onClick={async () => {
            const r: any = await action(() => api.post("/immobilisations/inventaires", { ...s, depotId: s.depotId ? Number(s.depotId) : null, serviceId: s.serviceId ? Number(s.serviceId) : null }), setErr);
            if (r) nav(`/immobilisations/inventaires/${r.id}`);
          }}>Créer la liste</button></div>
      </Modal>}
    </>
  );
}

export function ImmoInventaire() {
  const { id } = useParams();
  const ctx = useContexte();
  const { data: inv, reload } = useLoad<any>(`/immobilisations/inventaires/${id}`, [id]);
  const [code, setCode] = useState("");
  const [msg, setMsg] = useState<string | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [filtre, setFiltre] = useState("");
  const peut = usePeut();
  if (!inv) return <ImmoNav />;
  const ouvert = inv.statut !== "Cloture" && peut("immobilisations", "modifier");
  const constater = async (corps: any) => { const r: any = await action(() => api.post(`/immobilisations/inventaires/${id}/constats`, corps), setErr); if (r) reload(); return r; };
  const lignes = inv.lignes.filter((l: any) => !filtre || l.constat === filtre);
  const compte = (c: string) => inv.lignes.filter((l: any) => l.constat === c).length;
  return (
    <>
      <PageHeader titre={<>{inv.numero} — <span data-no-i18n>{inv.libelle}</span></>}>
        {ouvert && <button className="btn primaire" onClick={async () => {
          const r: any = await action(() => api.post(`/immobilisations/inventaires/${id}/cloture?appliquerDeplacements=true`, {}), setErr,
            "Clôturer l'inventaire ? Les biens trouvés ailleurs prennent l'affectation constatée ; chaque constat est inscrit dans l'historique des fiches.");
          if (r) { setMsg(`Clôturé : ${r.deplaces} bien(s) réaffecté(s), ${r.absents} absent(s), ${r.endommages} endommagé(s), ${r.nonVerifies} non vérifié(s).`); reload(); }
        }}>Clôturer</button>}
      </PageHeader>
      <ImmoNav />
      <Erreur msg={err} />
      {msg && <Info>{msg}</Info>}
      <div className="kpis">
        {["NonVerifie", "Present", "Deplace", "Absent", "Endommage"].map((c) => <div key={c} role="button" tabIndex={0} className={`kpi clic${filtre === c ? " alerte-kpi" : ""}`}
          onClick={() => setFiltre(filtre === c ? "" : c)}><span>{CONSTATS[c]}</span><b>{compte(c)}</b></div>)}
      </div>
      {ouvert && <form className="filtres" onSubmit={async (e) => {
        e.preventDefault();
        if (!code.trim()) return;
        const r = await constater({ ligneId: null, code: code.trim(), constat: "Present", depotConstateId: inv.depotId, serviceConstateId: inv.serviceId });
        if (r) { setMsg(`${code.trim()} : ${CONSTATS[r.constat]}`); setCode(""); }
      }}>
        <input autoFocus placeholder="Scanner ou saisir le code de l'étiquette (ou le n° de série)" value={code} onChange={(e) => setCode(e.target.value)} style={{ minWidth: 320 }} />
        <button className="btn">Présent</button>
      </form>}
      <table className="table">
        <thead><tr><th>Code</th><th>Désignation</th><th>Affectation au registre</th><th>Constat</th><th>Constaté où</th><th>Commentaire</th></tr></thead>
        <tbody>{lignes.map((l: any) => <LigneInventaire key={l.id} l={l} ctx={ctx} ouvert={ouvert} constater={constater} />)}</tbody>
      </table>
    </>
  );
}

function LigneInventaire({ l, ctx, ouvert, constater }: { l: any; ctx: any; ouvert: boolean; constater: (c: any) => Promise<any> }) {
  const [v, setV] = useState<any>({ depotConstateId: l.depotConstateId ?? "", localisationConstatee: l.localisationConstatee ?? "", commentaire: l.commentaire ?? "" });
  const envoyer = (constat: string, x = v) => constater({ ligneId: l.id, code: null, constat, depotConstateId: x.depotConstateId ? Number(x.depotConstateId) : null,
    serviceConstateId: null, localisationConstatee: x.localisationConstatee || null, commentaire: x.commentaire || null });
  return (
    <tr>
      <td><Link to={`/immobilisations/${l.immobilisationId}`}>{l.code}</Link></td><td data-no-i18n>{l.designation}{l.numeroSerie && <><br /><small>{l.numeroSerie}</small></>}</td>
      <td data-no-i18n>{[l.site, l.service, l.localisation].filter(Boolean).join(" / ")}</td>
      <td>{ouvert ? <select value={l.constat} onChange={(e) => envoyer(e.target.value)}>{Object.entries(CONSTATS).map(([k, x]) => <option key={k} value={k}>{x}</option>)}</select> : badge(l.constat, CONSTATS)}</td>
      <td>{l.constat === "Deplace" && (ouvert ? <><select value={v.depotConstateId} onChange={(e) => { const x = { ...v, depotConstateId: e.target.value }; setV(x); envoyer("Deplace", x); }}>
        <Options items={ctx?.depots} label="nom" /></select><input placeholder="Emplacement" value={v.localisationConstatee} onChange={(e) => setV({ ...v, localisationConstatee: e.target.value })}
          onBlur={() => envoyer("Deplace")} /></> : <span data-no-i18n>{l.localisationConstatee}</span>)}</td>
      <td>{ouvert ? <input value={v.commentaire} onChange={(e) => setV({ ...v, commentaire: e.target.value })} onBlur={() => v.commentaire !== (l.commentaire ?? "") && envoyer(l.constat === "NonVerifie" ? "Present" : l.constat)} />
        : <span data-no-i18n>{l.commentaire}</span>}</td>
    </tr>
  );
}

// ───────────────────────── Tableau des immobilisations ─────────────────────────

export function ImmoTableau() {
  const an = new Date().getFullYear();
  const [du, setDu] = useState(`${an}-01-01`);
  const [au, setAu] = useState(`${an}-12-31`);
  const { data, error } = useLoad<any>(`/immobilisations/tableau?du=${du}&au=${au}`, [du, au]);
  const somme = (k: string) => (data?.lignes ?? []).reduce((t: number, l: any) => t + l[k], 0);
  const cols: [string, string][] = [["brutDebut", "Brut début"], ["acquisitions", "Acquisitions"], ["sorties", "Sorties"], ["brutFin", "Brut fin"], ["amortDebut", "Amort. début"],
    ["dotations", "Dotations"], ["amortSorties", "Amort. des sorties"], ["amortFin", "Amort. fin"], ["depFin", "Dépréciations fin"], ["vncFin", "Valeur nette fin"]];
  return (
    <>
      <PageHeader titre="Tableau des immobilisations et des amortissements"><button className="btn" onClick={() => window.print()}>Imprimer</button></PageHeader>
      <ImmoNav />
      <div className="filtres"><label>Du <input type="date" value={du} onChange={(e) => setDu(e.target.value)} /></label><label>au <input type="date" value={au} onChange={(e) => setAu(e.target.value)} /></label>
        <button className="btn" onClick={() => { setDu(`${an - 1}-01-01`); setAu(`${an - 1}-12-31`); }}>{`Exercice ${an - 1}`}</button></div>
      <Erreur msg={error} />
      <p className="aide">Mouvements de l'exercice par catégorie (notes aux états financiers, NC 01 ; IAS 16.73) : la valeur brute, les amortissements et les dépréciations au début et à la fin, les acquisitions, les sorties et les dotations.</p>
      {data && <div className="immo-defile"><table className="table immo-tableau">
        <thead><tr><th>Catégorie</th><th>Compte</th>{cols.map(([k, l]) => <th key={k} className="num">{l}</th>)}<th className="num">Résultat des sorties</th></tr></thead>
        <tbody>{data.lignes.map((l: any) => <tr key={l.categorie}><td data-no-i18n>{l.categorie}</td><td data-no-i18n>{l.compte}</td>{cols.map(([k]) => <td key={k} className="num">{money(l[k])}</td>)}<td className="num">{money(l.resultatSorties)}</td></tr>)}
          <tr className="total"><td colSpan={2}>Total</td>{cols.map(([k]) => <td key={k} className="num">{money(somme(k))}</td>)}<td className="num">{money(somme("resultatSorties"))}</td></tr></tbody>
      </table></div>}
    </>
  );
}

// ───────────────────────── Catégories ─────────────────────────

export function ImmoCategories() {
  const { data: ctx, reload } = useLoad<any>("/immobilisations/contexte");
  const [c, setC] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const peut = usePeut();
  return (
    <>
      <PageHeader titre="Catégories d'immobilisations">
        {peut("immobilisations", "creer") && <button className="btn primaire" onClick={() => setC({ code: "", libelle: "", nature: "Corporelle", methode: "Lineaire", dureeMois: 60, coefficient: null, compteImmobilisation: "", compteAmortissement: "", compteDotation: "", compteDepreciation: "", familleEquipementId: "", actif: true })}>+ Catégorie</button>}
      </PageHeader>
      <ImmoNav />
      {ctx && <p className="aide">{`Comptes par défaut du plan : dotations ${ctx.comptes.dotations}, dépréciations ${ctx.comptes.dotationsDepreciations}, reprises ${ctx.comptes.reprisesDepreciations}, plus-values ${ctx.comptes.produitsCessions}, moins-values ${ctx.comptes.chargesCessions}, créances sur cessions ${ctx.comptes.creancesCessions}, production immobilisée ${ctx.comptes.productionImmobilisee}.`}</p>}
      <table className="table">
        <thead><tr><th>Code</th><th>Catégorie</th><th>Nature</th><th>Amortissement</th><th>Compte</th><th>Amortissements</th><th>Dépréciations</th><th>Famille GMAO</th><th>État</th></tr></thead>
        <tbody>{(ctx?.categories ?? []).map((x: any) => <tr key={x.id} className={peut("immobilisations", "modifier") ? "clic" : ""} onClick={() => peut("immobilisations", "modifier") && setC({ ...x, familleEquipementId: x.familleEquipementId ?? "" })}>
          <td>{x.code}</td><td data-no-i18n>{x.libelle}</td><td>{NATURES[x.nature]}</td><td>{x.methode === "NonAmortissable" ? METHODES[x.methode] : `${METHODES[x.methode]} · ${duree(x.dureeMois)}${x.coefficient ? ` · ×${qte(x.coefficient)}` : ""}`}</td>
          <td data-no-i18n>{x.compteImmobilisation}</td><td data-no-i18n>{x.compteAmortissement}</td><td data-no-i18n>{x.compteDepreciation ?? ""}</td>
          <td>{ctx.familles.find((f: any) => f.id === x.familleEquipementId)?.libelle ?? ""}</td><td>{x.actif ? "Active" : "Inactive"}</td></tr>)}</tbody>
      </table>
      {c && <Modal titre={c.id ? `Catégorie ${c.code}` : "Nouvelle catégorie"} onClose={() => setC(null)} large>
        <Erreur msg={err} />
        <div className="form-grille">
          <Field label="Code"><input value={c.code} onChange={(e) => setC({ ...c, code: e.target.value })} /></Field>
          <Field label="Libellé" large><input value={c.libelle} onChange={(e) => setC({ ...c, libelle: e.target.value })} /></Field>
          <Field label="Nature"><select value={c.nature} onChange={(e) => setC({ ...c, nature: e.target.value })}>{Object.entries(NATURES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
          <Field label="Mode d'amortissement"><select value={c.methode} onChange={(e) => setC({ ...c, methode: e.target.value })}>{Object.entries(METHODES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
          {c.methode !== "NonAmortissable" && <Field label="Durée d'utilité (mois)"><input type="number" min={1} value={c.dureeMois} onChange={(e) => setC({ ...c, dureeMois: Number(e.target.value) })} /></Field>}
          {c.methode === "Degressif" && <Field label="Coefficient" aide="Vide : selon la durée"><input type="number" step="0.25" value={c.coefficient ?? ""} onChange={(e) => setC({ ...c, coefficient: e.target.value ? Number(e.target.value) : null })} /></Field>}
          <Field label="Compte d'immobilisation"><input value={c.compteImmobilisation} onChange={(e) => setC({ ...c, compteImmobilisation: e.target.value })} /></Field>
          <Field label="Compte d'amortissements"><input value={c.compteAmortissement} onChange={(e) => setC({ ...c, compteAmortissement: e.target.value })} /></Field>
          <Field label="Compte de dotation" aide="Vide : celui du plan"><input value={c.compteDotation ?? ""} onChange={(e) => setC({ ...c, compteDotation: e.target.value })} /></Field>
          <Field label="Compte de dépréciations" aide="Vide : avec les amortissements"><input value={c.compteDepreciation ?? ""} onChange={(e) => setC({ ...c, compteDepreciation: e.target.value })} /></Field>
          <Field label="Famille d'équipements (GMAO)"><select value={c.familleEquipementId} onChange={(e) => setC({ ...c, familleEquipementId: e.target.value })}><Options items={ctx?.familles} /></select></Field>
          <div className="field checks"><span>État</span><label><input type="checkbox" checked={c.actif} onChange={(e) => setC({ ...c, actif: e.target.checked })} /> Active</label></div>
        </div>
        <div className="actions"><span style={{ flex: 1 }} /><button className="btn" onClick={() => setC(null)}>Annuler</button>
          <button className="btn primaire" onClick={async () => {
            const corps = { ...c, familleEquipementId: c.familleEquipementId ? Number(c.familleEquipementId) : null, compteDotation: c.compteDotation || null, compteDepreciation: c.compteDepreciation || null };
            if (await action(() => c.id ? api.put(`/immobilisations/categories/${c.id}`, corps) : api.post("/immobilisations/categories", corps), setErr)) { setC(null); reload(); }
          }}>Enregistrer</button></div>
      </Modal>}
    </>
  );
}

// ───────────────────────── Lien depuis la GMAO ─────────────────────────

/** Bloc « Immobilisation » de la fiche équipement GMAO. */
export function ImmoEquipement({ equipementId, reforme }: { equipementId: number; reforme: boolean }) {
  const { data } = useLoad<any>(`/immobilisations/par-equipement/${equipementId}`, [equipementId]);
  if (!data?.actif) return null;
  const i = data.immobilisation;
  return (
    <div className="carte"><h2>Immobilisation</h2>
      {i ? <dl className="gmao-dl">
        <dt>Fiche</dt><dd><Link to={`/immobilisations/${i.id}`}>{i.code}</Link> {badge(i.statut, STATUTS_IMMO)}</dd>
        <dt>Catégorie</dt><dd data-no-i18n>{i.categorie}</dd>
        <dt>Amortissement</dt><dd>{i.methode === "NonAmortissable" ? METHODES[i.methode] : `${METHODES[i.methode]} · ${duree(i.dureeMois)}`}</dd>
        <dt>Valeur brute</dt><dd>{money(i.valeurBrute)}</dd><dt>Valeur nette comptable</dt><dd>{money(i.vnc)}</dd>
      </dl> : <>
        <p className="aide">Cet équipement n'est pas inscrit au registre des immobilisations.</p>
        {data.peut && !reforme && <Link className="btn" to={`/immobilisations/nouveau?equipementId=${equipementId}`}>Immobiliser cet équipement</Link>}
      </>}
    </div>
  );
}

/** Bouton « Immobiliser la dépense » d'un ordre de travail amélioratif terminé. */
export function ImmoOrdreAmelioratif({ o, onFait }: { o: any; onFait: () => void }) {
  const { data, reload } = useLoad<any>(o.type === "Ameliorative" && ["Termine", "Cloture"].includes(o.statut) ? `/immobilisations/par-equipement/${o.equipementId}` : null, [o.id, o.statut]);
  const [err, setErr] = useState<string | null>(null);
  const i = data?.immobilisation;
  if (!i || !data.peut || i.statut === "Sortie" || o.coutTotal <= 0) return null;
  if (i.capitalise?.includes(o.id)) return <small className="aide">{`Dépense immobilisée sur ${i.code}`}</small>;
  return (
    <>
      <button className="btn" title={`Ajoute le coût de l'ordre (${money(o.coutTotal)}) à l'immobilisation ${i.code}`} onClick={async () => {
        if (await action(() => api.post(`/immobilisations/${i.id}/couts`, { date: today(), libelle: null, montant: 0, ligneFactureAchatId: null, ordreTravailId: o.id, version: i.version }),
          setErr, `Immobiliser le coût de cet ordre amélioratif (${money(o.coutTotal)}) sur ${i.code} ?`)) { reload(); onFait(); }
      }}>Immobiliser la dépense</button>
      {err && <Erreur msg={err} />}
    </>
  );
}

