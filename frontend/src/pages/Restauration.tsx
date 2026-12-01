import { useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import { Link, NavLink, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import { date, money, qte, r3, today } from "../format";
import { locale } from "../i18n";
import { usePeut } from "../App";
import { Erreur, Field, Info, Modal, Options, PageHeader } from "../ui";
import Icone from "../components/Icone";
import "./restauration.css";

type Mode = "SurPlace" | "Emporter" | "Traiteur";
type Statut = "Brouillon" | "Envoyee" | "EnPreparation" | "Prete" | "Servie" | "Encaissee" | "Annulee";
type Poste = "Cuisine" | "Bar" | "Dessert";
type Depot = { id: number; code: string; libelle: string };
type TableRestaurant = { id: number; code: string; libelle: string; salle: string; places: number; depotId: number; actif: boolean; version: number; commandeId?: number | null; commandeNumero?: string | null; commandeStatut?: Statut | null };
type Plat = { id: number; articleId: number; depotId: number; code: string; designation: string; categorie: string; poste: Poste; allergenes?: string | null; disponible: boolean; actif: boolean; nomenclatureId?: number | null; prixTtc: number; prixPersonnaliseTtc: number | null; tauxTva: number; version: number };
type Contexte = { depots: Depot[]; tables: TableRestaurant[]; carte: Plat[]; articles: { id: number; code: string; designation: string; prixTtc: number; tauxTva: number }[]; nomenclatures: { id: number; code: string; libelle: string; articleId: number; quantite: number }[]; clients: { id: number; code: string; raisonSociale: string }[]; posActive: boolean; fabricationActive?: boolean };
export type LigneRestaurant = { id: number; carteId: number; articleId: number; ordre: number; code: string; designation: string; categorie: string; poste: Poste; allergenes?: string | null; nomenclatureId?: number | null; quantite: number; prixUnitaireTtc: number; tauxTva: number; montantHt: number; montantTva: number; montantTtc: number; notes?: string | null };
export type CommandeRestaurant = { id: number; numero: string; version: number; mode: Mode; statut: Statut; depotId: number; tableId?: number | null; tableCode?: string | null; salle?: string | null; tierId?: number | null; clientNom: string; couverts: number; dateEvenement?: string | null; lieuEvenement?: string | null; contact?: string | null; notes?: string | null; creeLe: string; modifieLe: string; envoyeeLe?: string | null; preteLe?: string | null; servieLe?: string | null; encaisseeLe?: string | null; annuleeLe?: string | null; motifAnnulation?: string | null; utilisateur?: string | null; ticketPosId?: number | null; ticketNumero?: string | null; totalHt: number; totalTva: number; totalTtc: number; lignes: LigneRestaurant[] };
type LigneSaisie = { id?: number; carteId: number; quantite: number; notes: string; designation: string; prixUnitaireTtc: number; tauxTva: number; poste: Poste; allergenes?: string | null };
type Saisie = { mode: Mode; depotId: number | null; tableId: number | null; tierId: number | null; clientNom: string; couverts: number; dateEvenement: string; lieuEvenement: string; contact: string; notes: string; lignes: LigneSaisie[]; version?: number };
type Besoins = { commandes: number; lignes: { depotId: number; articleId: number; code: string; designation: string; unite?: string | null; quantiteNecessaire: number; stockDisponible: number; manquant: number }[]; sansNomenclature: { commandeId: number; numero: string; designation: string; quantite: number }[] };
const MODES: Record<Mode, string> = { SurPlace: "Sur place", Emporter: "À emporter", Traiteur: "Traiteur" };
const STATUTS: Record<Statut, string> = { Brouillon: "Brouillon", Envoyee: "Envoyée en cuisine", EnPreparation: "En préparation", Prete: "Prête", Servie: "Servie", Encaissee: "Encaissée", Annulee: "Annulée" };
const COULEURS: Record<Statut, string> = { Brouillon: "draft", Envoyee: "sent", EnPreparation: "preparing", Prete: "ready", Servie: "served", Encaissee: "paid", Annulee: "cancelled" };
const POSTES: Poste[] = ["Cuisine", "Bar", "Dessert"];
const SUIVANT: Partial<Record<Statut, { statut: Statut; label: string }>> = { Envoyee: { statut: "EnPreparation", label: "Commencer la préparation" }, EnPreparation: { statut: "Prete", label: "Marquer comme prête" }, Prete: { statut: "Servie", label: "Marquer comme servie" } };
const formatHeure = (v?: string | null) => v ? new Date(v).toLocaleTimeString(locale, { hour: "2-digit", minute: "2-digit" }) : "—";
const formatDateHeure = (v?: string | null) => v ? new Date(v).toLocaleString(locale, { dateStyle: "short", timeStyle: "short" }) : "—";
const depotLabel = (ctx: Contexte | null, id: number | null) => ctx?.depots.find((d) => d.id === id)?.libelle ?? "—";
const messageErreur = (e: unknown) => e instanceof Error ? e.message : "L’opération a échoué. Réessayez.";

/** Résultats associés à leur URL ; une réponse tardive ne remplace jamais une autre vue. Le polling attend la fin de chaque requête. */
function useRestaurantData<T>(url: string | null, intervalle = 0) {
  const [revision, setRevision] = useState(0);
  const [resultat, setResultat] = useState<{ url: string; data: T; actualise: Date } | null>(null);
  const [erreur, setErreur] = useState<{ url: string; message: string } | null>(null);
  const [loading, setLoading] = useState(false);
  const refresh = useCallback(() => { setLoading(true); setRevision((r) => r + 1); }, []);
  useEffect(() => {
    if (!url) { setLoading(false); return; }
    let actif = true;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const charger = async () => {
      setLoading(true);
      try {
        const data = await api.get<T>(url);
        if (actif) { setResultat({ url, data, actualise: new Date() }); setErreur(null); }
      } catch (e) { if (actif) setErreur({ url, message: messageErreur(e) }); }
      finally { if (actif) { setLoading(false); if (intervalle) timer = setTimeout(charger, intervalle); } }
    };
    void charger();
    return () => { actif = false; clearTimeout(timer); };
  }, [url, revision, intervalle]);
  return { data: resultat?.url === url ? resultat.data : null, error: erreur?.url === url ? erreur.message : null, loading, refresh, actualise: resultat?.url === url ? resultat.actualise : null };
}

function useOperation() {
  const verrou = useRef(false);
  const [pending, setPending] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const run = async (fn: () => Promise<void>) => {
    if (verrou.current) return;
    verrou.current = true; setPending(true); setError(null);
    try { await fn(); } catch (e) { setError(messageErreur(e)); }
    finally { verrou.current = false; setPending(false); }
  };
  return { pending, error, setError, run };
}

function StatutCommande({ statut }: { statut: Statut }) { return <span className={`resto-status ${COULEURS[statut]}`}>{STATUTS[statut] ?? statut}</span>; }
function Vide({ titre, children, icon = "grille" }: { titre: string; children?: ReactNode; icon?: string }) {
  return <div className="resto-empty"><Icone nom={icon} /><strong>{titre}</strong>{children && <p>{children}</p>}</div>;
}
function NavigationRestaurant() {
  const peut = usePeut();
  return <nav className="resto-nav" aria-label="Navigation restauration">
    {peut("restauration") && <><NavLink to="/restauration/salle">Plan de salle</NavLink><NavLink to="/restauration/commandes">Commandes</NavLink></>}
    {peut("restauration-cuisine") && <NavLink to="/restauration/cuisine">Cuisine</NavLink>}
    {peut("restauration") && <><NavLink to="/restauration/traiteur">Traiteur</NavLink><NavLink to="/restauration/besoins">Besoins ingrédients</NavLink><NavLink to="/restauration/carte">Carte et recettes</NavLink></>}
  </nav>;
}
function Entete({ titre, description, children }: { titre: string; description: string; children?: ReactNode }) {
  return <><div><PageHeader titre={titre}>{children}</PageHeader><p className="resto-subtitle">{description}</p></div><NavigationRestaurant /></>;
}
function Actualisation({ source, auto = false }: { source: { loading: boolean; actualise: Date | null; error: string | null; refresh: () => void }; auto?: boolean }) {
  return <div className={`resto-live${source.error ? " has-error" : ""}`}><span className="resto-live-dot" aria-hidden />
    <span>{source.loading ? "Actualisation…" : source.error ? "Actualisation interrompue" : auto ? "Actualisation automatique" : "Données à jour"}</span>
    {source.actualise && <time>{source.actualise.toLocaleTimeString(locale, { hour: "2-digit", minute: "2-digit" })}</time>}
    <button className="btn petit" disabled={source.loading} onClick={source.refresh} aria-label="Actualiser les données"><Icone nom="actualiser" />Actualiser</button>
  </div>;
}
function DepotFiltre({ ctx, value, onChange }: { ctx: Contexte | null; value: string; onChange: (v: string) => void }) {
  return <Field label="Dépôt"><select aria-label="Dépôt" value={value} onChange={(e) => onChange(e.target.value)}><Options items={ctx?.depots} vide="Tous les dépôts" /></select></Field>;
}

export function RestaurationSalle() {
  const peut = usePeut();
  const source = useRestaurantData<Contexte>("/restauration/contexte", 10000);
  const [depot, setDepot] = useState("");
  const [salle, setSalle] = useState("");
  const [inactives, setInactives] = useState(false);
  const [edition, setEdition] = useState<Partial<TableRestaurant> | null>(null);
  const tables = (source.data?.tables ?? []).filter((t) => (!depot || t.depotId === Number(depot)) && (inactives || t.actif));
  const salles = [...new Set(tables.map((t) => t.salle || "Sans salle"))].sort();
  const visibles = tables.filter((t) => !salle || (t.salle || "Sans salle") === salle);
  const actives = visibles.filter((t) => t.actif);
  return <div className="resto">
    <Entete titre="Plan de salle" description="Retrouvez les tables disponibles et les commandes en cours, par salle et par dépôt.">
      {peut("restauration", "creer") && <><button className="btn" onClick={() => setEdition({ depotId: Number(depot) || source.data?.depots[0]?.id, actif: true, places: 2, salle: salle || "" })} disabled={!source.data}><Icone nom="plus" />Nouvelle table</button><Link className="btn primaire" to="/restauration/commandes/nouveau?mode=Emporter"><Icone nom="plus" />À emporter</Link></>}
    </Entete>
    <div role="alert"><Erreur msg={source.error} /></div>
    <div className="resto-toolbar"><div className="resto-filters"><DepotFiltre ctx={source.data} value={depot} onChange={(v) => { setDepot(v); setSalle(""); }} />
      <Field label="Salle"><select aria-label="Salle" value={salle} onChange={(e) => setSalle(e.target.value)}><option value="">Toutes les salles</option>{salles.map((s) => <option key={s} value={s}>{s}</option>)}</select></Field>
      <label className="resto-check"><input type="checkbox" checked={inactives} onChange={(e) => setInactives(e.target.checked)} />Afficher les tables inactives</label>
    </div><Actualisation source={source} auto /></div>
    {source.data && <div className="resto-summaries"><div className="resto-summary"><Icone nom="grille" /><div><strong>{actives.length}</strong><span>Tables actives</span></div></div><div className="resto-summary"><Icone nom="ventes" /><div><strong>{actives.filter((t) => t.commandeId).length}</strong><span>Tables occupées</span></div></div><div className="resto-summary"><Icone nom="referentiel" /><div><strong>{actives.filter((t) => !t.commandeId).reduce((s, t) => s + t.places, 0)}</strong><span>Places disponibles</span></div></div></div>}
    {!source.data && !source.error ? <Vide titre="Chargement du plan de salle…" /> : !source.data ? null : visibles.length === 0 ? <Vide titre="Aucune table dans cette sélection">Créez vos tables et affectez-les à une salle et à un dépôt.</Vide> :
      [...new Set(visibles.map((t) => t.salle || "Sans salle"))].sort().map((nom) => <section className="resto-room" key={nom}>
        <div className="resto-room-heading"><h2>{nom}</h2><small>{visibles.filter((t) => (t.salle || "Sans salle") === nom).length} table(s)</small></div>
        <div className="resto-tables">{visibles.filter((t) => (t.salle || "Sans salle") === nom).map((t) => <article key={t.id} className={`resto-table${t.commandeId ? " occupied" : ""}${!t.actif ? " inactive" : ""}`}>
          <div className="resto-table-head"><strong>{t.code}</strong>{t.commandeStatut ? <StatutCommande statut={t.commandeStatut} /> : <span className={`resto-status${t.actif ? " free" : ""}`}>{t.actif ? "Libre" : "Inactive"}</span>}</div>
          <div className="resto-table-detail"><span>{t.libelle}</span><span>{t.places} place(s)</span><span>{depotLabel(source.data, t.depotId)}</span></div>
          <div className="resto-table-order">{t.commandeId ? <><strong>{t.commandeNumero}</strong><span>Commande en cours</span></> : <span>{t.actif ? "Prête pour un nouveau service" : "Table désactivée"}</span>}</div>
          <div className="actions">{t.commandeId ? <Link className="btn primaire" to={`/restauration/commandes/${t.commandeId}`}>Ouvrir la commande</Link> : t.actif && peut("restauration", "creer") && <Link className="btn" to={`/restauration/commandes/nouveau?mode=SurPlace&tableId=${t.id}`}>Installer une table</Link>}{peut("restauration", "modifier") && <button className="btn petit" onClick={() => setEdition(t)}>Modifier</button>}</div>
        </article>)}</div>
      </section>)}
    {edition && source.data && <EditionTable ctx={source.data} initiale={edition} onClose={() => setEdition(null)} onDone={() => { setEdition(null); source.refresh(); }} />}
  </div>;
}

function EditionTable({ ctx, initiale, onClose, onDone }: { ctx: Contexte; initiale: Partial<TableRestaurant>; onClose: () => void; onDone: () => void }) {
  const peut = usePeut(); const op = useOperation();
  const [f, setF] = useState({ code: initiale.code ?? "", libelle: initiale.libelle ?? "", salle: initiale.salle ?? "", places: initiale.places ?? 2, depotId: initiale.depotId ?? ctx.depots[0]?.id ?? 0, actif: initiale.actif ?? true, version: initiale.version });
  const titre = initiale.id ? "Modifier une table" : "Nouvelle table";
  return <Modal titre={titre} onClose={() => { if (!op.pending) onClose(); }}><form className="resto resto-modal" role="dialog" aria-label={titre} onSubmit={(e) => { e.preventDefault(); void op.run(async () => { if (initiale.id) await api.put(`/restauration/tables/${initiale.id}`, f); else await api.post("/restauration/tables", f); onDone(); }); }}>
    <div role="alert"><Erreur msg={op.error} /></div><fieldset disabled={op.pending} style={{ border: 0, padding: 0, margin: 0 }}><div className="form-grille">
      <Field label="Code de table *"><input required autoFocus maxLength={30} value={f.code} onChange={(e) => setF({ ...f, code: e.target.value })} /></Field><Field label="Libellé *"><input required maxLength={100} value={f.libelle} onChange={(e) => setF({ ...f, libelle: e.target.value })} /></Field>
      <Field label="Salle *"><input required maxLength={80} value={f.salle} onChange={(e) => setF({ ...f, salle: e.target.value })} /></Field><Field label="Nombre de places *"><input type="number" required min={1} max={999} step={1} value={f.places} onChange={(e) => setF({ ...f, places: Number(e.target.value) })} /></Field>
      <Field label="Dépôt *"><select aria-label="Dépôt *" required value={f.depotId || ""} onChange={(e) => setF({ ...f, depotId: Number(e.target.value) })}><Options items={ctx.depots} vide="Choisir un dépôt" /></select></Field><label className="resto-check"><input type="checkbox" checked={f.actif} onChange={(e) => setF({ ...f, actif: e.target.checked })} />Table active</label>
    </div></fieldset><div className="actions">{initiale.id && peut("restauration", "supprimer") && <button type="button" className="btn danger" disabled={op.pending} onClick={() => { if (confirm("Supprimer cette table ? Si elle possède un historique, elle sera désactivée.")) void op.run(async () => { await api.del(`/restauration/tables/${initiale.id}${qs({ version: initiale.version })}`); onDone(); }); }}>Supprimer</button>}<button type="button" className="btn" disabled={op.pending} onClick={onClose}>Annuler</button><button className="btn primaire" disabled={op.pending}>{op.pending ? "Enregistrement…" : "Enregistrer"}</button></div>
  </form></Modal>;
}

export function RestaurationCommandes() { return <ListeCommandes traiteur={false} />; }
export function RestaurationTraiteur() { return <ListeCommandes traiteur />; }
function ListeCommandes({ traiteur }: { traiteur: boolean }) {
  const peut = usePeut(); const ctx = useRestaurantData<Contexte>("/restauration/contexte");
  const [f, setF] = useState({ depotId: "", statut: "", q: "", mode: traiteur ? "Traiteur" : "", archives: false, du: "", au: "" });
  const [recherche, setRecherche] = useState("");
  useEffect(() => { const timer = setTimeout(() => setF((v) => ({ ...v, q: recherche })), 250); return () => clearTimeout(timer); }, [recherche]);
  const source = useRestaurantData<CommandeRestaurant[]>(`/restauration/commandes${qs(f)}`, 15000);
  return <div className="resto"><Entete titre={traiteur ? "Événements traiteur" : "Commandes de restauration"} description={traiteur ? "Préparez chaque événement : client, lieu, couverts, menu et besoins en ingrédients." : "Suivez les commandes de la prise en charge jusqu’au service et à l’encaissement."}>
    {traiteur && <Link className="btn" to="/restauration/besoins"><Icone nom="stock" />Besoins ingrédients</Link>}
    {peut("restauration", "creer") && <Link className="btn primaire" to={`/restauration/commandes/nouveau?mode=${traiteur ? "Traiteur" : "Emporter"}`}><Icone nom="plus" />{traiteur ? "Nouvel événement" : "Nouvelle commande"}</Link>}
  </Entete><div role="alert"><Erreur msg={source.error ?? ctx.error} /></div>
    <div className="carte resto-filters"><Field label="Rechercher"><input type="search" value={recherche} onChange={(e) => setRecherche(e.target.value)} placeholder="Numéro, client, table…" /></Field><DepotFiltre ctx={ctx.data} value={f.depotId} onChange={(v) => setF({ ...f, depotId: v })} />
      {!traiteur && <Field label="Type de commande"><select aria-label="Type de commande" value={f.mode} onChange={(e) => setF({ ...f, mode: e.target.value })}><option value="">Tous les types</option>{Object.entries(MODES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>}
      <Field label="Statut"><select aria-label="Statut" value={f.statut} onChange={(e) => setF({ ...f, statut: e.target.value })}><option value="">Tous les statuts</option>{Object.entries(STATUTS).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
      <Field label={traiteur ? "Événement du" : "Du"}><input type="date" value={f.du} onChange={(e) => setF({ ...f, du: e.target.value })} /></Field><Field label="Au"><input type="date" value={f.au} onChange={(e) => setF({ ...f, au: e.target.value })} /></Field><label className="resto-check"><input type="checkbox" checked={f.archives} onChange={(e) => setF({ ...f, archives: e.target.checked })} />Inclure encaissées et annulées</label>
    </div><div className="resto-toolbar"><span className="aide">{source.data ? `${source.data.length} commande(s)` : "Chargement…"}</span><Actualisation source={source} auto /></div>
    {!source.data && !source.error ? <Vide titre="Chargement des commandes…" /> : source.data?.length === 0 ? <Vide titre={traiteur ? "Aucun événement dans cette sélection" : "Aucune commande dans cette sélection"}>Créez une commande ou ajustez les filtres.</Vide> : source.data && <div className="resto-table-wrap"><table className="table"><thead><tr><th>Commande</th><th>{traiteur ? "Événement" : "Type / table"}</th><th>Client</th><th>Dépôt</th><th>Statut</th><th className="num">Couverts</th><th className="num">Total TTC</th><th><span className="sr-only">Actions</span></th></tr></thead><tbody>{source.data.map((c) => <tr key={c.id}><td><Link to={`/restauration/commandes/${c.id}`}>{c.numero}</Link><span className="resto-cell-sub">{date(c.creeLe)} · {formatHeure(c.creeLe)}</span></td><td>{traiteur ? <>{formatDateHeure(c.dateEvenement)}<span className="resto-cell-sub">{c.lieuEvenement}</span></> : <>{MODES[c.mode]}<span className="resto-cell-sub">{c.tableCode ? `${c.salle ?? ""} · ${c.tableCode}` : c.dateEvenement ? formatDateHeure(c.dateEvenement) : "—"}</span></>}</td><td>{c.clientNom || "—"}</td><td>{depotLabel(ctx.data, c.depotId)}</td><td><StatutCommande statut={c.statut} /></td><td className="num">{c.couverts}</td><td className="num">{money(c.totalTtc)}</td><td><Link className="btn petit" to={`/restauration/commandes/${c.id}`}>Ouvrir</Link></td></tr>)}</tbody></table></div>}
  </div>;
}

export function RestaurationCommande() {
  const { id } = useParams(); const [sp] = useSearchParams();
  return <EcranCommande key={id ?? `nouveau-${sp.get("mode")}-${sp.get("tableId")}`} id={id && id !== "nouveau" ? Number(id) : null} modeInitial={sp.get("mode")} tableInitiale={Number(sp.get("tableId")) || null} />;
}
function EcranCommande({ id, modeInitial, tableInitiale }: { id: number | null; modeInitial: string | null; tableInitiale: number | null }) {
  const peut = usePeut(); const nav = useNavigate(); const op = useOperation();
  const ctx = useRestaurantData<Contexte>("/restauration/contexte"); const detail = useRestaurantData<CommandeRestaurant>(id ? `/restauration/commandes/${id}` : null);
  const [f, setF] = useState<Saisie | null>(null); const [dirty, setDirty] = useState(false); const [q, setQ] = useState(""); const [categorie, setCategorie] = useState("");
  useEffect(() => {
    if (id) {
      const c = detail.data; if (!c) return;
      setF({ mode: c.mode, depotId: c.depotId, tableId: c.tableId ?? null, tierId: c.tierId ?? null, clientNom: c.clientNom ?? "", couverts: c.couverts, dateEvenement: (c.dateEvenement ?? "").slice(0, 16), lieuEvenement: c.lieuEvenement ?? "", contact: c.contact ?? "", notes: c.notes ?? "", version: c.version, lignes: c.lignes.map((l) => ({ id: l.id, carteId: l.carteId, quantite: l.quantite, notes: l.notes ?? "", designation: l.designation, prixUnitaireTtc: l.prixUnitaireTtc, tauxTva: l.tauxTva, poste: l.poste, allergenes: l.allergenes })) }); setDirty(false);
    } else if (ctx.data) {
      setF((ancien) => ancien ?? { mode: modeInitial === "Traiteur" || modeInitial === "SurPlace" ? modeInitial : "Emporter", depotId: ctx.data!.tables.find((t) => t.id === tableInitiale)?.depotId ?? ctx.data!.depots[0]?.id ?? null, tableId: tableInitiale, tierId: null, clientNom: "", couverts: 1, dateEvenement: "", lieuEvenement: "", contact: "", notes: "", lignes: [] });
    }
  }, [id, detail.data, ctx.data, modeInitial, tableInitiale]);
  const c = detail.data;
  const editable = (!id || c?.statut === "Brouillon") && peut("restauration", id ? "modifier" : "creer");
  const changer = (patch: Partial<Saisie>) => { setF((ancien) => ancien ? { ...ancien, ...patch } : ancien); setDirty(true); };
  const recharger = () => { if (!dirty || confirm("Recharger la commande et abandonner les modifications non enregistrées ?")) { op.setError(null); detail.refresh(); ctx.refresh(); } };
  async function enregistrer() {
    if (!f || !editable) return;
    if (!f.lignes.length) { op.setError("Ajoutez au moins un article à la commande."); return; }
    const corps = { ...f, tableId: f.mode === "SurPlace" ? f.tableId : null, dateEvenement: f.mode === "Traiteur" ? f.dateEvenement || null : null, lieuEvenement: f.mode === "Traiteur" ? f.lieuEvenement : null, lignes: f.lignes.map((l) => ({ id: l.id, carteId: l.carteId, quantite: l.quantite, notes: l.notes || null })) };
    await op.run(async () => {
      const resultat = id ? await api.put<CommandeRestaurant>(`/restauration/commandes/${id}`, corps) : await api.post<CommandeRestaurant>("/restauration/commandes", corps);
      setDirty(false);
      if (id) { detail.refresh(); ctx.refresh(); } else nav(`/restauration/commandes/${resultat.id}`, { replace: true });
    });
  }
  const agir = (action: string, body: object = {}) => { if (c) void op.run(async () => { await api.post(`/restauration/commandes/${c.id}/${action}`, { version: c.version, ...body }); detail.refresh(); ctx.refresh(); }); };
  const annuler = () => { const motif = window.prompt("Motif d’annulation de la commande :"); if (motif?.trim()) agir("annuler", { motif: motif.trim() }); };
  if (!f || !ctx.data || (id && !c)) return <div className="resto"><Entete titre={id ? "Commande de restauration" : "Nouvelle commande"} description="Préparez votre commande et transmettez-la à la cuisine."><Link className="btn" to="/restauration/commandes">Retour aux commandes</Link></Entete><div role="alert"><Erreur msg={ctx.error ?? detail.error} /></div>{ctx.error || detail.error ? <button className="btn" onClick={recharger}>Réessayer</button> : <Vide titre="Chargement de la commande…" />}</div>;
  const carte = ctx.data.carte.filter((p) => p.actif && p.depotId === f.depotId);
  const categories = [...new Set(carte.map((p) => p.categorie))].sort();
  const plats = carte.filter((p) => (!categorie || p.categorie === categorie) && (!q || `${p.designation} ${p.code} ${p.allergenes ?? ""}`.toLocaleLowerCase().includes(q.toLocaleLowerCase())));
  const tables = ctx.data.tables.filter((t) => t.depotId === f.depotId && (t.actif || t.id === f.tableId) && (!t.commandeId || t.commandeId === id));
  const total = r3(f.lignes.reduce((s, l) => s + r3(l.quantite * l.prixUnitaireTtc), 0));
  const ajouter = (p: Plat) => {
    if (!editable || op.pending || detail.loading || ctx.loading || !p.disponible) return;
    // Une ligne distincte conserve ses notes de préparation et son prix figé.
    changer({ lignes: [...f.lignes, { carteId: p.id, quantite: 1, notes: "", designation: p.designation, prixUnitaireTtc: p.prixTtc, tauxTva: p.tauxTva, poste: p.poste, allergenes: p.allergenes }] });
  };
  const modifierLigne = (i: number, patch: Partial<LigneSaisie>) => changer({ lignes: f.lignes.map((l, j) => j === i ? { ...l, ...patch } : l) });
  const retour = f.mode === "Traiteur" ? "/restauration/traiteur" : "/restauration/commandes";
  const actionsCommande = c && <>
    {c.statut === "Brouillon" && peut("restauration", "modifier") && <button type="button" className="btn primaire" disabled={op.pending || detail.loading || dirty || !c.lignes.length} onClick={() => agir("envoyer")}><Icone nom="envoi" />Envoyer en cuisine</button>}
    {SUIVANT[c.statut] && peut("restauration", "modifier") && <button type="button" className="btn primaire" disabled={op.pending || detail.loading} onClick={() => agir("etat", { statut: SUIVANT[c.statut]!.statut })}>{SUIVANT[c.statut]!.label}</button>}
    {(c.statut === "Prete" || c.statut === "Servie") && ctx.data.posActive && peut("restauration", "modifier") && peut("pos", "creer") && <Link className="btn primaire" to={`/pos?commandeRestaurant=${c.id}`}><Icone nom="encaissements" />Encaisser</Link>}
    {c.statut !== "Encaissee" && c.statut !== "Annulee" && peut("restauration", "supprimer") && <button type="button" className="btn danger" disabled={op.pending || detail.loading} onClick={annuler}>Annuler la commande</button>}
  </>;
  return <div className="resto"><Entete titre={c ? `Commande ${c.numero}` : f.mode === "Traiteur" ? "Nouvel événement traiteur" : "Nouvelle commande"} description={c ? "Suivez la préparation, le service et l’encaissement de cette commande." : "Choisissez les articles, précisez le service, puis enregistrez votre commande."}><Link className="btn" to={retour}>Retour</Link>{c && <button className="btn" disabled={op.pending || detail.loading} onClick={recharger}><Icone nom="actualiser" />Recharger</button>}</Entete>
    <div role="alert"><Erreur msg={op.error ?? detail.error ?? ctx.error} /></div>
    {c && <div className="resto-toolbar"><ol className="resto-progress" aria-label="Avancement de la commande">{(["Brouillon", "Envoyee", "EnPreparation", "Prete", "Servie", "Encaissee"] as Statut[]).map((s, i, a) => <li key={s} className={c.statut === s ? "current" : a.indexOf(c.statut) > i ? "complete" : ""} aria-current={c.statut === s ? "step" : undefined}><span>{i + 1}</span>{STATUTS[s]}</li>)}</ol>{c.statut === "Annulee" && <StatutCommande statut={c.statut} />}</div>}
    {!id && !editable && <Info>Vous ne disposez pas du droit de créer une commande.</Info>}
    {c?.statut === "Annulee" && <Info>Commande annulée. {c.motifAnnulation}</Info>}
    {!ctx.data.posActive && <Info>Le point de vente doit être activé pour encaisser les commandes de restauration.</Info>}
    {editable ? <form onSubmit={(e) => { e.preventDefault(); void enregistrer(); }}><fieldset disabled={op.pending || detail.loading || ctx.loading} style={{ border: 0, padding: 0, margin: 0, minWidth: 0 }}><div className="resto-edit-layout">
      <section className="resto-catalogue" aria-label="Carte du dépôt"><div className="carte"><h2>Carte du dépôt</h2><Field label="Rechercher un article"><input type="search" value={q} onChange={(e) => setQ(e.target.value)} placeholder="Désignation, code, allergène…" /></Field></div>
        <div className="resto-categories"><button type="button" className={`resto-category${!categorie ? " active" : ""}`} onClick={() => setCategorie("")}>Tout</button>{categories.map((cat) => <button key={cat} type="button" className={`resto-category${cat === categorie ? " active" : ""}`} onClick={() => setCategorie(cat)}>{cat || "Sans catégorie"}</button>)}</div>
        {plats.length ? <div className="resto-dishes">{plats.map((p) => <button type="button" key={p.id} className="resto-dish" disabled={!p.disponible} onClick={() => ajouter(p)} aria-label={`Ajouter ${p.designation}`}><small>{p.poste} · {p.code}</small><strong>{p.designation}</strong>{p.allergenes && <span className="resto-allergens">Allergènes : {p.allergenes}</span>}<span className="resto-dish-price">{money(p.prixTtc)}<Icone nom="plus" /></span>{!p.disponible && <small>Indisponible</small>}</button>)}</div> : <Vide titre="Aucun article dans cette sélection">{peut("restauration", "creer") ? <Link to="/restauration/carte">Compléter la carte du dépôt</Link> : "Demandez à un responsable de compléter la carte."}</Vide>}
      </section>
      <section className="carte resto-basket" aria-label="Détail de la commande"><h2>{f.mode === "Traiteur" ? "Détail de l’événement" : "Votre commande"}</h2><div className="form-grille">
        <Field label="Type de commande *"><select aria-label="Type de commande *" value={f.mode} onChange={(e) => changer({ mode: e.target.value as Mode, tableId: null })}>{Object.entries(MODES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        <Field label="Dépôt *"><select aria-label="Dépôt *" required value={f.depotId ?? ""} onChange={(e) => { if (!f.lignes.length || confirm("Changer de dépôt retire les articles de cette commande. Continuer ?")) { changer({ depotId: Number(e.target.value) || null, tableId: null, lignes: [] }); setCategorie(""); } }}><Options items={ctx.data.depots} vide="Choisir un dépôt" /></select></Field>
        {f.mode === "SurPlace" && <Field label="Table *"><select aria-label="Table *" required value={f.tableId ?? ""} onChange={(e) => changer({ tableId: Number(e.target.value) || null })}><Options items={tables} label={(t: TableRestaurant) => `${t.salle} · ${t.code} (${t.places})`} vide="Choisir une table libre" /></select></Field>}
        <Field label="Couverts *"><input type="number" step={1} min={1} required max={f.mode === "SurPlace" ? tables.find((t) => t.id === f.tableId)?.places : undefined} value={f.couverts} onChange={(e) => changer({ couverts: Number(e.target.value) })} /></Field>
        <Field label="Fiche client" large><select aria-label="Fiche client" value={f.tierId ?? ""} onChange={(e) => { const client = ctx.data!.clients.find((t) => t.id === Number(e.target.value)); changer({ tierId: client?.id ?? null, clientNom: client?.raisonSociale ?? "" }); }}><Options items={ctx.data.clients} label={(t: Contexte["clients"][number]) => `${t.code} — ${t.raisonSociale}`} vide="Client comptant" /></select></Field>
        {!f.tierId && <Field label={f.mode === "Traiteur" ? "Nom du client *" : "Nom du client"} large><input required={f.mode === "Traiteur"} maxLength={200} value={f.clientNom} onChange={(e) => changer({ clientNom: e.target.value })} /></Field>}
        {f.mode === "Traiteur" && <><Field label="Date et heure de l’événement *" large><input type="datetime-local" required value={f.dateEvenement} onChange={(e) => changer({ dateEvenement: e.target.value })} /></Field><Field label="Lieu de l’événement *" large><input required maxLength={300} value={f.lieuEvenement} onChange={(e) => changer({ lieuEvenement: e.target.value })} /></Field></>}
        <Field label="Contact" large><input maxLength={200} value={f.contact} onChange={(e) => changer({ contact: e.target.value })} placeholder="Nom ou téléphone de contact" /></Field>
      </div><div className="resto-lines">{f.lignes.map((l, i) => <article className="resto-line" key={l.id ?? `nouvelle-${i}`}><div className="resto-line-head"><strong>{l.designation}</strong><b>{money(r3(l.quantite * l.prixUnitaireTtc))}</b></div><div className="resto-line-controls"><input aria-label={`Quantité de ${l.designation}`} type="number" min={0.001} step={0.001} required value={l.quantite} onChange={(e) => modifierLigne(i, { quantite: Number(e.target.value) })} /><span>× {money(l.prixUnitaireTtc)}</span><span style={{ flex: 1 }} /><button type="button" className="btn lien" aria-label={`Retirer ${l.designation}`} onClick={() => changer({ lignes: f.lignes.filter((_, j) => j !== i) })}><Icone nom="fermer" /></button></div>{l.allergenes && <small className="resto-allergens">Allergènes : {l.allergenes}</small>}<input className="resto-line-note" aria-label={`Consignes pour ${l.designation}`} value={l.notes} onChange={(e) => modifierLigne(i, { notes: e.target.value })} maxLength={1000} placeholder="Cuisson, accompagnement, consignes…" /></article>)}</div>
        {!f.lignes.length && <p className="resto-hint">Sélectionnez les articles dans la carte pour composer la commande.</p>}
        <Field label="Notes de la commande"><textarea rows={2} maxLength={2000} value={f.notes} onChange={(e) => changer({ notes: e.target.value })} /></Field>
        <div className="resto-total"><span>{dirty || !c ? "Total estimé TTC" : "Total TTC"}</span><strong>{money(dirty || !c ? total : c.totalTtc)}</strong></div><div className="resto-basket-actions"><button className="btn primaire" disabled={!f.lignes.length || op.pending || (id != null && !dirty)}>{op.pending ? "Enregistrement…" : id ? "Enregistrer" : f.mode === "Traiteur" ? "Créer l’événement" : "Créer la commande"}</button>{actionsCommande}</div>{c && dirty && <p className="resto-hint">Enregistrez vos modifications avant l’envoi en cuisine.</p>}
      </section></div></fieldset></form> : c && <><div className="resto-toolbar"><div className="actions">{actionsCommande}{c.ticketPosId && peut("pos") && <a className="btn" href={`/impression/ticket/${c.ticketPosId}`} target="_blank" rel="noreferrer">Reçu {c.ticketNumero}</a>}{c.mode === "Traiteur" && <Link className="btn" to={`/restauration/besoins?commandeId=${c.id}`}>Besoins de cet événement</Link>}</div><StatutCommande statut={c.statut} /></div><div className="resto-detail-grid"><section className="carte"><h2>Articles commandés</h2><div className="resto-lines">{c.lignes.map((l) => <article className="resto-line" key={l.id}><div className="resto-line-head"><strong>{qte(l.quantite)} × {l.designation}</strong><b>{money(l.montantTtc)}</b></div><span className="aide">{l.poste} · {l.categorie} · {money(l.prixUnitaireTtc)} TTC / unité</span>{l.allergenes && <span className="resto-allergens">Allergènes : {l.allergenes}</span>}{l.notes && <p className="resto-note">{l.notes}</p>}</article>)}</div><div className="resto-total"><span>Total TTC</span><strong>{money(c.totalTtc)}</strong></div><p className="resto-hint">HT {money(c.totalHt)} · TVA {money(c.totalTva)}</p></section><aside className="carte"><h2>Service et client</h2><dl className="resto-facts"><div><dt>Type</dt><dd>{MODES[c.mode]}</dd></div><div><dt>Dépôt</dt><dd>{depotLabel(ctx.data, c.depotId)}</dd></div>{c.tableCode && <div><dt>Table</dt><dd>{c.salle} · {c.tableCode}</dd></div>}<div><dt>Client</dt><dd>{c.clientNom || "—"}</dd></div><div><dt>Couverts</dt><dd>{c.couverts}</dd></div>{c.dateEvenement && <div><dt>Événement</dt><dd>{formatDateHeure(c.dateEvenement)}</dd></div>}{c.lieuEvenement && <div><dt>Lieu</dt><dd>{c.lieuEvenement}</dd></div>}{c.contact && <div><dt>Contact</dt><dd>{c.contact}</dd></div>}<div><dt>Créée le</dt><dd>{formatDateHeure(c.creeLe)}</dd></div><div><dt>Dernière modification</dt><dd>{formatDateHeure(c.modifieLe)}</dd></div></dl>{c.notes && <><h3>Notes</h3><p className="resto-note">{c.notes}</p></>}</aside></div></>}
  </div>;
}

export function RestaurationCarte() {
  const peut = usePeut(); const source = useRestaurantData<Contexte>("/restauration/contexte");
  const [depot, setDepot] = useState(""); const [q, setQ] = useState(""); const [inactifs, setInactifs] = useState(false); const [edition, setEdition] = useState<Partial<Plat> | null>(null);
  const plats = (source.data?.carte ?? []).filter((p) => (!depot || p.depotId === Number(depot)) && (inactifs || p.actif) && (!q || `${p.code} ${p.designation} ${p.categorie} ${p.poste} ${p.allergenes ?? ""}`.toLocaleLowerCase().includes(q.toLocaleLowerCase())));
  return <div className="resto"><Entete titre="Carte et recettes" description="Reliez les articles de l’ERP à votre carte, précisez leur poste de préparation et leurs allergènes.">{peut("restauration", "creer") && <button className="btn primaire" disabled={!source.data} onClick={() => setEdition({ depotId: Number(depot) || source.data?.depots[0]?.id, actif: true, disponible: true, poste: "Cuisine" })}><Icone nom="plus" />Ajouter à la carte</button>}</Entete>
    <div role="alert"><Erreur msg={source.error} /></div><div className="resto-toolbar"><div className="resto-filters"><Field label="Rechercher"><input type="search" value={q} onChange={(e) => setQ(e.target.value)} placeholder="Article, catégorie, allergène…" /></Field><DepotFiltre ctx={source.data} value={depot} onChange={setDepot} /><label className="resto-check"><input type="checkbox" checked={inactifs} onChange={(e) => setInactifs(e.target.checked)} />Afficher les articles inactifs</label></div><Actualisation source={source} /></div>
    {!source.data && !source.error ? <Vide titre="Chargement de la carte…" /> : !source.data ? null : plats.length === 0 ? <Vide titre="Aucun article à la carte">Ajoutez vos articles existants et affectez-les au dépôt qui les sert.</Vide> : <div className="resto-table-wrap"><table className="table"><thead><tr><th>Article</th><th>Dépôt</th><th>Catégorie</th><th>Poste</th><th>Allergènes</th><th>Recette</th><th className="num">Prix TTC</th><th>Disponibilité</th><th><span className="sr-only">Actions</span></th></tr></thead><tbody>{plats.map((p) => <tr key={p.id} className={!p.actif ? "inactif" : ""}><td><strong>{p.designation}</strong><span className="resto-cell-sub">{p.code}</span></td><td>{depotLabel(source.data, p.depotId)}</td><td>{p.categorie}</td><td>{p.poste}</td><td><span className="resto-allergens">{p.allergenes || "—"}</span></td><td>{p.nomenclatureId ? source.data?.nomenclatures.find((n) => n.id === p.nomenclatureId)?.libelle ?? "Recette associée" : "—"}</td><td className="num">{money(p.prixTtc)}{p.prixPersonnaliseTtc != null && <span className="resto-cell-sub">Prix personnalisé</span>}</td><td><span className={`resto-status${p.actif && p.disponible ? " free" : ""}`}>{!p.actif ? "Inactif" : p.disponible ? "Disponible" : "Indisponible"}</span></td><td>{peut("restauration", "modifier") && <button className="btn petit" onClick={() => setEdition(p)}>Modifier</button>}</td></tr>)}</tbody></table></div>}
    {edition && source.data && <EditionCarte initiale={edition} ctx={source.data} onClose={() => setEdition(null)} onDone={() => { setEdition(null); source.refresh(); }} />}
  </div>;
}
function EditionCarte({ initiale, ctx, onClose, onDone }: { initiale: Partial<Plat>; ctx: Contexte; onClose: () => void; onDone: () => void }) {
  const peut = usePeut(); const op = useOperation();
  const [f, setF] = useState({ articleId: initiale.articleId ?? 0, depotId: initiale.depotId ?? ctx.depots[0]?.id ?? 0, categorie: initiale.categorie ?? "", poste: initiale.poste ?? "Cuisine", allergenes: initiale.allergenes ?? "", disponible: initiale.disponible ?? true, actif: initiale.actif ?? true, nomenclatureId: initiale.nomenclatureId ?? null, prix: initiale.prixPersonnaliseTtc == null ? "" : String(initiale.prixPersonnaliseTtc), version: initiale.version });
  const article = ctx.articles.find((a) => a.id === f.articleId); const recettes = ctx.nomenclatures.filter((n) => n.articleId === f.articleId);
  const titre = initiale.id ? "Modifier un article de la carte" : "Ajouter à la carte";
  return <Modal titre={titre} onClose={() => { if (!op.pending) onClose(); }} large><form className="resto resto-modal" role="dialog" aria-label={titre} onSubmit={(e) => { e.preventDefault(); void op.run(async () => { const { prix, ...reste } = f; const body = { ...reste, prixTtc: prix === "" ? null : Number(prix) }; if (initiale.id) await api.put(`/restauration/carte/${initiale.id}`, body); else await api.post("/restauration/carte", body); onDone(); }); }}><div role="alert"><Erreur msg={op.error} /></div>
    <fieldset disabled={op.pending} style={{ border: 0, padding: 0, margin: 0 }}><div className="form-grille"><Field label="Article existant *" large><select aria-label="Article existant *" required autoFocus value={f.articleId || ""} onChange={(e) => setF({ ...f, articleId: Number(e.target.value), nomenclatureId: null })}><Options items={ctx.articles} label={(a: Contexte["articles"][number]) => `${a.code} — ${a.designation}`} vide="Choisir un article" />{initiale.articleId && !ctx.articles.some((a) => a.id === initiale.articleId) && <option value={initiale.articleId}>{initiale.code} — {initiale.designation}</option>}</select></Field>
      <Field label="Dépôt *"><select aria-label="Dépôt *" required value={f.depotId || ""} onChange={(e) => setF({ ...f, depotId: Number(e.target.value) })}><Options items={ctx.depots} vide="Choisir un dépôt" /></select></Field><Field label="Catégorie *"><input required maxLength={100} value={f.categorie} onChange={(e) => setF({ ...f, categorie: e.target.value })} placeholder="Entrées, plats, boissons…" list="resto-categories" /><datalist id="resto-categories">{[...new Set(ctx.carte.map((p) => p.categorie))].map((v) => <option key={v} value={v} />)}</datalist></Field>
      <Field label="Poste de préparation *"><select aria-label="Poste de préparation *" value={f.poste} onChange={(e) => setF({ ...f, poste: e.target.value as Poste })}>{POSTES.map((p) => <option key={p} value={p}>{p}</option>)}</select></Field><Field label="Prix TTC personnalisé" aide={article ? `Prix de l’article : ${money(article.prixTtc)} TTC. Laissez vide pour l’utiliser.` : "Facultatif : le prix de l’article est utilisé par défaut."}><input type="number" min={0} step={0.001} value={f.prix} onChange={(e) => setF({ ...f, prix: e.target.value })} placeholder="Prix de l’article" /></Field>
      <Field label="Allergènes" large><input maxLength={1000} value={f.allergenes} onChange={(e) => setF({ ...f, allergenes: e.target.value })} placeholder="Informations transmises à la prise de commande et en cuisine" /></Field>
      <Field label="Recette / nomenclature" large aide="La recette sert à calculer les besoins. Les ingrédients sont consommés par les ordres de fabrication."><select aria-label="Recette / nomenclature" value={f.nomenclatureId ?? ""} onChange={(e) => setF({ ...f, nomenclatureId: Number(e.target.value) || null })}><Options items={recettes} label={(n: Contexte["nomenclatures"][number]) => `${n.code} — ${n.libelle} (pour ${qte(n.quantite)})`} vide="Sans recette associée" /></select></Field>
      <label className="resto-check"><input type="checkbox" checked={f.actif} onChange={(e) => setF({ ...f, actif: e.target.checked })} />Article actif à la carte</label><label className="resto-check"><input type="checkbox" checked={f.disponible} onChange={(e) => setF({ ...f, disponible: e.target.checked })} />Disponible à la commande</label>
    </div></fieldset>{ctx.fabricationActive && peut("fabrication", "creer") && <Link className="btn" to="/fabrication/nomenclatures/nouveau">Créer une recette dans Production</Link>}
    <div className="actions">{initiale.id && peut("restauration", "supprimer") && <button type="button" className="btn danger" disabled={op.pending} onClick={() => { if (confirm("Retirer cet article de la carte ? Son historique sera conservé.")) void op.run(async () => { await api.del(`/restauration/carte/${initiale.id}${qs({ version: initiale.version })}`); onDone(); }); }}>Retirer de la carte</button>}<button type="button" className="btn" disabled={op.pending} onClick={onClose}>Annuler</button><button className="btn primaire" disabled={op.pending}>{op.pending ? "Enregistrement…" : "Enregistrer"}</button></div>
  </form></Modal>;
}

type CommandeCuisine = Pick<CommandeRestaurant, "id" | "numero" | "version" | "mode" | "statut" | "depotId" | "tableCode" | "salle" | "couverts" | "dateEvenement" | "lieuEvenement" | "creeLe" | "modifieLe" | "envoyeeLe" | "notes"> & { lignes: Pick<LigneRestaurant, "id" | "designation" | "code" | "quantite" | "poste" | "allergenes" | "notes">[] };
export function RestaurationCuisine() {
  const peut = usePeut(); const op = useOperation(); const ctx = useRestaurantData<Contexte>("/restauration/contexte");
  const [depot, setDepot] = useState(""); const source = useRestaurantData<CommandeCuisine[]>(`/restauration/cuisine${qs({ depotId: depot })}`, 8000);
  return <div className="resto"><Entete titre="Cuisine et préparation" description="Chaque état s’applique à la commande entière, tous postes confondus." />
    <div role="alert"><Erreur msg={op.error ?? source.error ?? ctx.error} /></div><div className="resto-toolbar"><div className="resto-filters"><DepotFiltre ctx={ctx.data} value={depot} onChange={setDepot} /></div><Actualisation source={source} auto /></div>
    {source.error && source.actualise && <Info>Les commandes affichées sont celles de la dernière actualisation réussie. Actualisez avant de poursuivre.</Info>}
    {!source.data && !source.error ? <Vide titre="Chargement des commandes en cuisine…" /> : source.data?.length === 0 ? <Vide titre="Aucune commande en préparation" icon="envoi">Les commandes apparaissent ici dès leur envoi en cuisine.</Vide> : source.data && <div className="resto-board">{(["Envoyee", "EnPreparation", "Prete"] as Statut[]).map((etat) => <section className="resto-board-column" key={etat} aria-label={STATUTS[etat]}><header className="resto-board-title"><h2>{etat === "Envoyee" ? "À préparer" : etat === "Prete" ? "Prêtes à servir" : "En préparation"}</h2><span>{source.data!.filter((c) => c.statut === etat).length}</span></header>{source.data!.filter((c) => c.statut === etat).map((c) => <article key={c.id} className="resto-kitchen-ticket"><header><div><strong>{c.tableCode ? `Table ${c.tableCode}` : MODES[c.mode]}</strong><small>{c.numero} · {c.couverts} couvert(s)</small><small>{depotLabel(ctx.data, c.depotId)}{c.salle ? ` · ${c.salle}` : ""}</small></div><small>{formatHeure(c.envoyeeLe ?? c.creeLe)}</small></header>{c.mode === "Traiteur" && <div className="resto-note">{formatDateHeure(c.dateEvenement)}{c.lieuEvenement ? ` · ${c.lieuEvenement}` : ""}</div>}
      <div>{c.lignes.map((l) => <div className="resto-kitchen-line" key={l.id}><b>{qte(l.quantite)}</b><div><strong>{l.designation}</strong><span className="resto-status">{l.poste}</span>{l.allergenes && <span className="resto-allergens">Allergènes : {l.allergenes}</span>}{l.notes && <p className="resto-note">{l.notes}</p>}</div></div>)}</div>{c.notes && <p className="resto-note">{c.notes}</p>}
      {peut("restauration-cuisine", "modifier") && etat !== "Prete" && <button className="btn primaire" disabled={op.pending || source.loading || !!source.error} onClick={() => void op.run(async () => { await api.post(`/restauration/cuisine/${c.id}/etat`, { version: c.version, statut: etat === "Envoyee" ? "EnPreparation" : "Prete" }); source.refresh(); })}>{etat === "Envoyee" ? "Commencer la préparation" : "Toute la commande est prête"}</button>}
      {etat === "Prete" && <span className="resto-status ready">À remettre au service</span>}{peut("restauration") && <Link className="btn petit" to={`/restauration/commandes/${c.id}`}>Ouvrir la commande</Link>}
    </article>)}{!source.data!.some((c) => c.statut === etat) && <p className="resto-hint">Aucune commande</p>}</section>)}</div>}
  </div>;
}

export function RestaurationBesoins() {
  const peut = usePeut(); const [sp] = useSearchParams(); const commandeId = Number(sp.get("commandeId")) || null;
  const ctx = useRestaurantData<Contexte>("/restauration/contexte");
  const [f, setF] = useState({ depotId: "", du: commandeId ? "" : today(), au: "" });
  const source = useRestaurantData<Besoins>(`/restauration/besoins${qs({ ...f, commandeId })}`);
  return <div className="resto"><Entete titre="Besoins en ingrédients" description="Consolidez les quantités des recettes et comparez-les au stock disponible pour préparer la production.">{ctx.data?.fabricationActive && peut("fabrication") && <Link className="btn" to="/fabrication/ordres">Ordres de fabrication</Link>}{ctx.data?.fabricationActive && peut("fabrication", "creer") && <Link className="btn primaire" to="/fabrication/ordres/nouveau"><Icone nom="plus" />Créer un ordre de fabrication</Link>}</Entete>
    <div role="alert"><Erreur msg={source.error ?? ctx.error} /></div>
    {commandeId && <Info>Besoins d’une commande sélectionnée. <Link to={`/restauration/commandes/${commandeId}`}>Retour à la commande</Link> · <Link to="/restauration/besoins">Voir les besoins consolidés</Link></Info>}
    <div className="resto-toolbar"><div className="resto-filters"><DepotFiltre ctx={ctx.data} value={f.depotId} onChange={(v) => setF({ ...f, depotId: v })} />{!commandeId && <><Field label="Du"><input type="date" value={f.du} onChange={(e) => setF({ ...f, du: e.target.value })} /></Field><Field label="Au"><input type="date" value={f.au} onChange={(e) => setF({ ...f, au: e.target.value })} /></Field></>}</div><Actualisation source={source} /></div>
    <Info>Cette vue prépare vos besoins. Elle ne réserve ni ne déduit de stock. Les consommations sont enregistrées dans les ordres de fabrication.</Info>
    {source.data && <div className="resto-summaries"><div className="resto-summary"><Icone nom="calendrier" /><div><strong>{source.data.commandes}</strong><span>Commandes prises en compte</span></div></div><div className="resto-summary"><Icone nom="stock" /><div><strong>{source.data.lignes.length}</strong><span>Ingrédients par dépôt</span></div></div><div className="resto-summary"><Icone nom="fabrication" /><div><strong>{source.data.lignes.filter((l) => l.manquant > 0).length}</strong><span>Lignes à approvisionner</span></div></div></div>}
    {!source.data && !source.error ? <Vide titre="Calcul des besoins…" /> : source.data?.lignes.length === 0 ? <Vide titre="Aucun besoin calculé">Vérifiez la période et les recettes associées aux articles commandés.</Vide> : source.data && <div className="resto-table-wrap"><table className="table"><thead><tr><th>Ingrédient</th><th>Dépôt</th><th>Unité</th><th className="num">Quantité nécessaire</th><th className="num">Stock disponible</th><th className="num">Manquant</th></tr></thead><tbody>{source.data.lignes.map((l) => <tr key={`${l.depotId}-${l.articleId}`}><td>{peut("articles") ? <Link to={`/articles/${l.articleId}`}>{l.code} — {l.designation}</Link> : <>{l.code} — {l.designation}</>}</td><td>{depotLabel(ctx.data, l.depotId)}</td><td>{l.unite || "—"}</td><td className="num">{qte(l.quantiteNecessaire)}</td><td className="num">{qte(l.stockDisponible)}</td><td className={`num${l.manquant > 0 ? " resto-shortage" : ""}`}>{qte(l.manquant)}</td></tr>)}</tbody></table></div>}
    {!!source.data?.sansNomenclature.length && <section className="carte"><h2>Articles sans recette associée</h2><p className="resto-hint">Leurs ingrédients ne sont pas inclus dans le calcul des besoins.</p><div className="resto-table-wrap" style={{ marginTop: 14 }}><table className="table"><thead><tr><th>Commande</th><th>Article</th><th className="num">Quantité</th></tr></thead><tbody>{source.data.sansNomenclature.map((l, i) => <tr key={`${l.commandeId}-${i}`}><td><Link to={`/restauration/commandes/${l.commandeId}`}>{l.numero}</Link></td><td>{l.designation}</td><td className="num">{qte(l.quantite)}</td></tr>)}</tbody></table></div></section>}
  </div>;
}
