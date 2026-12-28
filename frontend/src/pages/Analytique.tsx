import { useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import { Link, NavLink, useSearchParams } from "react-router-dom";
import { api, ApiError, qs } from "../api";
import { date, money, pct, qte, today } from "../format";
import { locale } from "../i18n";
import { usePeut } from "../App";
import { Erreur, Field, Info, Modal, PageHeader } from "../ui";
import Icone from "../components/Icone";
import "./analytique.css";

type Nature = "Charge" | "Produit";
type StatutPiece = "Brouillon" | "Validee";
type TypeSource = "Manuelle" | "FactureVente" | "FactureAchat" | "ConsommationBtp";
type SourceImport = Exclude<TypeSource, "Manuelle">;
type Depot = { id: number; code: string; libelle: string; actif: boolean };
type Axe = { id: number; code: string; libelle: string; actif: boolean; version: number };
type Centre = Axe & { axeId: number; depotId: number; chantierId: number | null };
type Compte = Axe & { nature: Nature };
type Repartition = { centreId: number; pourcentage: number };
type Cle = Axe & { axeId: number; depotId: number; repartition: Repartition[] };
type Periode = { id: number; code: string; libelle: string; debut: string; fin: string; statut: "Ouverte" | "Cloturee"; version: number; clotureeLe: string | null; clotureePar: string | null };
type Contexte = { gestionGlobale: boolean; devise: string; depots: Depot[]; axes: Axe[]; centres: Centre[]; comptes: Compte[]; cles: Cle[]; periodes: Periode[]; chantiers: { id: number; numero: string; libelle: string; depotId: number }[]; sources: SourceImport[] };
type PieceListe = { id: number; numero: string; date: string; dateOperation: string; periodeId: number; axeId: number; depotId: number; compteId: number; axeCode: string; axeLibelle: string; compteCode: string; compteLibelle: string; nature: Nature; libelle: string; reference: string | null; montant: number; statut: StatutPiece; typeSource: TypeSource; sourceId: number | null; sourceNumero: string | null; extourneDeId: number | null; extourneeParId: number | null; version: number; creeLe: string; creePar: string | null; valideeLe: string | null; valideePar: string | null };
type Piece = PieceListe & { notes: string | null; motifExtourne: string | null; sourceUrl: string | null; repartition: (Repartition & { id: number; centreCode: string; centreLibelle: string; montant: number })[] };
type ListePieces = { items: PieceListe[]; total: number; tronque: boolean };
type Source = { id: number; type: SourceImport; numero: string; date: string; libelle: string; montant: number; nature: Nature; depotId: number | null; chantierId: number | null; importe: boolean; pieceId: number | null };
type ListeSources = { items: Source[]; total: number; tronque: boolean };
type Budget = { id: number; periodeId: number; centreId: number; axeId: number; depotId: number; nature: Nature; montant: number; version: number; centreCode: string; centreLibelle: string };
type Synthese = { charges: number; produits: number; resultat: number; budgetCharges: number; budgetProduits: number; budgetResultat: number; ecartCharges: number; ecartProduits: number; ecartResultat: number };
type Rapport = { axe: Pick<Axe, "id" | "code" | "libelle">; periode: Pick<Periode, "id" | "code" | "libelle" | "debut" | "fin" | "statut">; synthese: Synthese; centres: (Synthese & { centreId: number; centreCode: string; centreLibelle: string; depotId: number })[]; comptes: { compteCode: string; compteLibelle: string; nature: Nature; montant: number }[]; nbBrouillons: number; nbPiecesValidees: number };
type RetourMutation = { id: number; version: number };
type OngletConfiguration = "axes" | "centres" | "comptes" | "cles" | "periodes";
type LigneSaisie = Repartition & { cle: number };
const NATURES: Record<Nature, string> = { Charge: "Charge", Produit: "Produit" };
const SOURCES: Record<TypeSource, string> = { Manuelle: "Saisie manuelle", FactureVente: "Facture ou avoir client", FactureAchat: "Facture fournisseur hors stock", ConsommationBtp: "Consommation de chantier" };
const ONGLETS: Record<OngletConfiguration, string> = { axes: "Axes analytiques", centres: "Centres analytiques", comptes: "Comptes de charges et produits", cles: "Clés de répartition", periodes: "Périodes" };
const nomDepot = (ctx: Contexte, id: number) => ctx.depots.find((d) => d.id === id)?.libelle ?? "—";
const nomAxe = (ctx: Contexte, id: number) => ctx.axes.find((a) => a.id === id)?.libelle ?? "—";
const montantValide = (v: string, positif = false) => v.trim() !== "" && Number.isFinite(Number(v)) && (positif ? Number(v) >= 0 : Number(v) !== 0) && Math.abs(Number(v) * 1000 - Math.round(Number(v) * 1000)) < .00001;
const totalPourcentages = (lignes: Repartition[]) => Math.round(lignes.reduce((s, l) => s + l.pourcentage, 0) * 1000) / 1000;
const repartitionValide = (lignes: Repartition[]) => lignes.length > 0 && lignes.every((l) => l.centreId > 0 && l.pourcentage > 0 && l.pourcentage <= 100 && montantValide(String(l.pourcentage))) && new Set(lignes.map((l) => l.centreId)).size === lignes.length && totalPourcentages(lignes) === 100;

const erreurMessage = (e: unknown) => e instanceof ApiError && e.status === 409
  ? `${e.message} Actualisez les données avant de réessayer.`
  : e instanceof Error ? e.message : "L’opération a échoué. Réessayez.";

/** Le périmètre et la révision font partie de l'identité d'une réponse financière. */
function useAnalytiqueData<T>(url: string | null) {
  const [revision, setRevision] = useState(0);
  const cle = `${url ?? ""}|${revision}`;
  const [resultat, setResultat] = useState<{ cle: string; data: T; date: Date } | null>(null);
  const [erreur, setErreur] = useState<{ cle: string; message: string } | null>(null);
  const refresh = useCallback(() => setRevision((r) => r + 1), []);
  useEffect(() => {
    if (!url) return;
    let actif = true;
    api.get<T>(url)
      .then((data) => { if (actif) { setResultat({ cle, data, date: new Date() }); setErreur(null); } })
      .catch((e) => { if (actif) { setResultat(null); setErreur({ cle, message: erreurMessage(e) }); } });
    return () => { actif = false; };
  }, [url, cle]);
  const data = url && resultat?.cle === cle ? resultat.data : null;
  const error = url && erreur?.cle === cle ? erreur.message : null;
  return { data, error, loading: !!url && data === null && !error, actualise: data !== null ? resultat?.date ?? null : null, refresh };
}

function useOperation() {
  const verrou = useRef(false);
  const monte = useRef(true);
  const [pending, setPending] = useState(false);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => { monte.current = true; return () => { monte.current = false; }; }, []);
  const run = async (fn: () => Promise<void>) => {
    if (verrou.current) return;
    verrou.current = true; setPending(true); setError(null);
    try { await fn(); }
    catch (e) { if (monte.current) setError(erreurMessage(e)); }
    finally { verrou.current = false; if (monte.current) setPending(false); }
  };
  return { pending, error, setError, run, actif: () => monte.current };
}

function NavigationAnalytique() {
  const peut = usePeut();
  return <nav className="ana-nav" aria-label="Navigation analytique">
    {peut("analytique") && <>
      <NavLink to="/analytique" end><Icone nom="grille" />Vue d’ensemble</NavLink>
      <NavLink to="/analytique/journal"><Icone nom="ventes" />Journal analytique</NavLink>
      <NavLink to="/analytique/budgets"><Icone nom="calendrier" />Budgets</NavLink>
      <NavLink to="/analytique/rapports"><Icone nom="analyse" />Rapports</NavLink>
    </>}
    {peut("analytique-parametrage") && <NavLink to="/analytique/configuration"><Icone nom="admin" />Configuration</NavLink>}
  </nav>;
}

function Entete({ titre, description, children }: { titre: string; description: string; children?: ReactNode }) {
  return <><div><PageHeader titre={titre}>{children}</PageHeader><p className="ana-subtitle">{description}</p></div><NavigationAnalytique /></>;
}

function Vide({ titre, children, icon = "analyse" }: { titre: string; children?: ReactNode; icon?: string }) {
  return <div className="ana-empty"><Icone nom={icon} /><strong>{titre}</strong>{children && <p>{children}</p>}</div>;
}

function Montant({ valeur }: { valeur: number }) {
  return <span className="ana-currency"><bdi dir="ltr">{money(valeur)}</bdi><small>TND</small></span>;
}

function Kpi({ titre, valeur, aide, couleur = "", icon = "analyse" }: { titre: string; valeur: ReactNode; aide: string; couleur?: string; icon?: string }) {
  return <article className={`ana-kpi ${couleur}`}><div className="ana-kpi-head"><span>{titre}</span><Icone nom={icon} /></div><strong>{valeur}</strong><small>{aide}</small></article>;
}

function Actualisation({ source }: { source: { loading: boolean; actualise: Date | null; error: string | null; refresh: () => void } }) {
  return <div className={`ana-live${source.error ? " has-error" : ""}${source.loading ? " loading" : ""}`}><i className="ana-live-dot" aria-hidden /><span>{source.loading ? "Actualisation…" : source.error ? "Actualisation interrompue" : "Données à jour"}</span>{source.actualise && <time>{source.actualise.toLocaleTimeString(locale, { hour: "2-digit", minute: "2-digit" })}</time>}<button className="btn petit" disabled={source.loading} onClick={source.refresh} aria-label="Actualiser les données"><Icone nom="actualiser" />Actualiser</button></div>;
}

function ActionsFormulaire({ pending, onClose, label = "Enregistrer", disabled = false }: { pending: boolean; onClose: () => void; label?: string; disabled?: boolean }) {
  return <div className="actions"><button className="btn" type="button" disabled={pending} onClick={onClose}>Annuler</button><button className="btn primaire" type="submit" disabled={pending || disabled}>{pending ? "Enregistrement…" : label}</button></div>;
}

function Options<T extends { id: number; libelle: string }>({ items = [], label = (v: T) => v.libelle, vide = "—" }: { items?: T[]; label?: (v: T) => string; vide?: string | false }) {
  return <>{vide !== false && <option value="">{vide}</option>}{items.map((v) => <option key={v.id} value={v.id} data-no-i18n>{label(v)}</option>)}</>;
}

function BadgePiece({ piece }: { piece: PieceListe }) {
  return <span className={`ana-status ${piece.extourneDeId || piece.extourneeParId ? "active" : piece.statut === "Validee" ? "success" : "warning"}`}>{piece.extourneDeId ? "Extourne" : piece.extourneeParId ? "Extournée" : piece.statut === "Validee" ? "Validée" : "Brouillon"}</span>;
}

function BadgeActif({ actif }: { actif: boolean }) { return <span className={`ana-status ${actif ? "success" : ""}`}>{actif ? "Actif" : "Inactif"}</span>; }
function BadgePeriode({ statut }: { statut: Periode["statut"] }) { return <span className={`ana-status ${statut === "Ouverte" ? "success" : ""}`}>{statut === "Ouverte" ? "Ouverte" : "Clôturée"}</span>; }

function usePortee(ctx: Contexte | null) {
  const [params] = useSearchParams();
  const [axeChoisi, setAxeId] = useState(() => params.get("axeId") ?? "");
  const [periodeChoisie, setPeriodeId] = useState(() => params.get("periodeId") ?? "");
  const [depotChoisi, setDepotId] = useState(() => params.get("depotId") ?? "");
  const depotId = ctx?.depots.some((d) => String(d.id) === depotChoisi) ? depotChoisi : "";
  const courant = today();
  const periodes = [...(ctx?.periodes ?? [])].sort((a, b) => b.debut.localeCompare(a.debut));
  const periodeDefaut = periodes.find((p) => p.debut <= courant && p.fin >= courant) ?? periodes.find((p) => p.statut === "Ouverte") ?? periodes[0];
  const axeId = ctx?.axes.some((a) => String(a.id) === axeChoisi) ? axeChoisi : String(ctx?.axes.find((a) => a.actif)?.id ?? ctx?.axes[0]?.id ?? "");
  const periodeId = ctx?.periodes.some((p) => String(p.id) === periodeChoisie) ? periodeChoisie : String(periodeDefaut?.id ?? "");
  return { axeId, setAxeId, periodeId, setPeriodeId, depotId, setDepotId, requete: axeId && periodeId ? qs({ axeId, periodeId, depotId }) : null };
}
type Portee = ReturnType<typeof usePortee>;

function FiltresPortee({ ctx, portee }: { ctx: Contexte; portee: Portee }) {
  return <div className="ana-filters">
    <Field label="Axe d’analyse"><select aria-label="Axe d’analyse" value={portee.axeId} onChange={(e) => portee.setAxeId(e.target.value)}><Options items={ctx.axes} label={(a: Axe) => `${a.code} · ${a.libelle}`} vide={ctx.axes.length ? false : "Aucun axe"} /></select></Field>
    <Field label="Période analytique"><select aria-label="Période analytique" value={portee.periodeId} onChange={(e) => portee.setPeriodeId(e.target.value)}><Options items={ctx.periodes} label={(p: Periode) => `${p.code} · ${p.libelle}`} vide={ctx.periodes.length ? false : "Aucune période"} /></select></Field>
    <Field label="Dépôt"><select aria-label="Dépôt" value={portee.depotId} onChange={(e) => portee.setDepotId(e.target.value)}><Options items={ctx.depots} vide="Tous les dépôts autorisés" /></select></Field>
  </div>;
}

function ConfigurationRequise() {
  const peut = usePeut();
  return <Vide titre="Préparez votre suivi analytique"><span>Définissez un axe, ses centres et une période pour commencer à suivre les charges et les produits.</span>{peut("analytique-parametrage") && <><br /><Link className="btn primaire" to="/analytique/configuration">Configurer l’analytique</Link></>}</Vide>;
}

function Repartitions({ ctx, axeId, depotId, lignes, onChange, disabled = false }: { ctx: Contexte; axeId: number; depotId: number; lignes: LigneSaisie[]; onChange: (l: LigneSaisie[]) => void; disabled?: boolean }) {
  const centres = ctx.centres.filter((c) => c.axeId === axeId && c.depotId === depotId && c.actif);
  const total = totalPourcentages(lignes);
  return <div className="ana-allocations"><div className="ana-section-head"><h3>Ventilation par centre</h3><span className={`ana-status ${repartitionValide(lignes) ? "success" : "warning"}`}>{repartitionValide(lignes) ? "Répartition complète" : "À compléter"}</span></div>
    {lignes.map((l, i) => <div className="ana-allocation" key={l.cle}>
      <Field label="Centre analytique"><select required disabled={disabled} aria-label={`Centre de la ligne ${i + 1}`} value={l.centreId || ""} onChange={(e) => onChange(lignes.map((v) => v.cle === l.cle ? { ...v, centreId: Number(e.target.value) } : v))}><option value="">Choisir un centre</option>{centres.map((c) => <option key={c.id} value={c.id} data-no-i18n disabled={lignes.some((autre) => autre.cle !== l.cle && autre.centreId === c.id)}>{c.code} · {c.libelle}</option>)}</select></Field>
      <Field label="Quote-part (%)"><input required disabled={disabled} aria-label={`Pourcentage de la ligne ${i + 1}`} type="number" min="0.001" max="100" step="0.001" value={l.pourcentage || ""} onChange={(e) => onChange(lignes.map((v) => v.cle === l.cle ? { ...v, pourcentage: Number(e.target.value) } : v))} /></Field>
      <button className="btn petit" type="button" disabled={disabled || lignes.length < 2} onClick={() => onChange(lignes.filter((v) => v.cle !== l.cle))} aria-label={`Retirer la ligne ${i + 1}`}><Icone nom="fermer" /></button>
    </div>)}
    <div className="ana-section-head"><button className="btn petit" type="button" disabled={disabled || !axeId || !depotId || lignes.length >= centres.length || lignes.length >= 100} onClick={() => onChange([...lignes, { cle: Math.max(0, ...lignes.map((l) => l.cle)) + 1, centreId: 0, pourcentage: Math.max(0, Math.round((100 - total) * 1000) / 1000) }])}><Icone nom="plus" />Ajouter un centre</button><span className={`ana-total ${total !== 100 ? "invalid" : ""}`}><span>Total de la répartition</span><strong><bdi dir="ltr">{qte(total)} / 100 %</bdi></strong></span></div>
    {!centres.length && <p className="ana-hint">Aucun centre actif pour cet axe et ce dépôt. Complétez la configuration avant de poursuivre.</p>}
    <p className="ana-hint">Le total doit atteindre 100 %. Les montants sont répartis au millime en conservant exactement le montant de la pièce.</p>
  </div>;
}

export function AnalytiqueTableauDeBord() {
  const peut = usePeut();
  const contexte = useAnalytiqueData<Contexte>("/analytique/contexte");
  const portee = usePortee(contexte.data);
  const source = useAnalytiqueData<Rapport>(portee.requete ? `/analytique/tableau-de-bord${portee.requete}` : null);
  const ctx = contexte.data;
  const rapport = source.data;
  const centres = [...(rapport?.centres ?? [])].filter((c) => c.charges !== 0 || c.produits !== 0 || c.budgetCharges !== 0 || c.budgetProduits !== 0).sort((a, b) => Math.abs(b.charges) - Math.abs(a.charges));
  const chargesMax = Math.max(0, ...centres.map((c) => Math.abs(c.charges)));
  const depasses = centres.filter((c) => c.ecartCharges < 0 && c.budgetCharges > 0);
  return <div className="analytique"><Entete titre="Comptabilité analytique" description="Mesurez les coûts, les produits et les résultats par centre, avec une traçabilité jusqu’à la pièce d’origine.">{peut("analytique", "creer") && <Link className="btn primaire" to={`/analytique/journal${qs({ axeId: portee.axeId, periodeId: portee.periodeId, depotId: portee.depotId, nouveau: 1 })}`}><Icone nom="plus" />Nouvelle pièce</Link>}</Entete>
    <div role="alert"><Erreur msg={contexte.error ?? source.error} /></div>
    {ctx && <div className="ana-toolbar"><FiltresPortee ctx={ctx} portee={portee} /><Actualisation source={{ ...source, loading: source.loading || contexte.loading, refresh: () => { source.refresh(); contexte.refresh(); } }} /></div>}
    {ctx && !portee.requete ? <ConfigurationRequise /> : rapport && ctx ? <>
      <div className="ana-scope"><span>Analyse d’un seul axe</span><b data-no-i18n>{rapport.axe.libelle}</b><span>·</span><span>{date(rapport.periode.debut)} — {date(rapport.periode.fin)}</span><BadgePeriode statut={rapport.periode.statut} /></div>
      <div className="ana-kpis"><Kpi titre="Charges réalisées" valeur={<Montant valeur={rapport.synthese.charges} />} aide="Pièces validées, extournes incluses" icon="achats" /><Kpi titre="Produits réalisés" valeur={<Montant valeur={rapport.synthese.produits} />} aide="Pièces validées, extournes incluses" icon="ventes" /><Kpi titre="Résultat analytique" valeur={<Montant valeur={rapport.synthese.resultat} />} aide="Produits réalisés moins charges réalisées" couleur={rapport.synthese.resultat < 0 ? "negative" : "positive"} /><Kpi titre="Écart au résultat prévu" valeur={<Montant valeur={rapport.synthese.ecartResultat} />} aide="Un écart positif est favorable" couleur={rapport.synthese.ecartResultat < 0 ? "warning" : ""} icon="calendrier" /></div>
      <div className="ana-grid"><section className="carte ana-panel"><div className="ana-section-head"><div><h2>Charges par centre</h2><p>Contribution de chaque centre au périmètre sélectionné.</p></div><Link className="btn petit" to={`/analytique/rapports${portee.requete}`}>Rapport détaillé</Link></div>{centres.length ? <div className="ana-centres">{centres.slice(0, 8).map((c) => <div className="ana-centre" key={c.centreId}><div className="ana-centre-head"><strong data-no-i18n>{c.centreCode} · {c.centreLibelle}</strong><span><Montant valeur={c.charges} /></span></div><div className={`ana-track${c.charges < 0 ? " negative" : ""}`} aria-hidden><span style={{ width: `${chargesMax ? Math.abs(c.charges) / chargesMax * 100 : 0}%` }} /></div><div className="ana-cell-sub"><span data-no-i18n>{nomDepot(ctx, c.depotId)}</span><span> · </span>{c.charges < 0 && <><span>Reprise de charges</span><span> · </span></>}<span>Résultat :</span> <bdi dir="ltr">{money(c.resultat)}</bdi></div></div>)}</div> : <Vide titre="Aucune réalisation sur cette période">Validez une première pièce analytique pour alimenter les résultats.</Vide>}<p className="ana-hint">Les axes constituent des lectures différentes d’une même activité. Leurs totaux ne s’additionnent pas.</p></section>
        <div className="ana-stack"><section className="carte ana-panel"><div className="ana-section-head"><h2>Points de contrôle</h2><span className={`ana-status ${rapport.nbBrouillons || depasses.length ? "warning" : "success"}`}>{rapport.nbBrouillons || depasses.length ? "À suivre" : "À jour"}</span></div><div className="ana-alerts">{rapport.nbBrouillons > 0 && <div className="ana-alert"><Icone nom="ventes" /><div><strong>{qte(rapport.nbBrouillons)} pièce(s) en brouillon</strong><p>Ces pièces sont exclues des résultats jusqu’à leur validation.</p><Link to={`/analytique/journal${portee.requete}`}>Ouvrir le journal</Link></div></div>}{depasses.length > 0 && <div className="ana-alert"><Icone nom="calendrier" /><div><strong>{qte(depasses.length)} centre(s) au-dessus du budget de charges</strong><p>Comparez les réalisations avec les budgets de la période.</p><Link to={`/analytique/budgets${portee.requete}`}>Consulter les budgets</Link></div></div>}{!rapport.nbBrouillons && !depasses.length && <p className="ana-hint">Aucun brouillon ni dépassement d’un budget de charges renseigné dans ce périmètre.</p>}</div></section>
        <section className="carte ana-panel"><div className="ana-section-head"><h2>Repères de la période</h2></div><dl className="ana-facts"><div><dt>Pièces validées</dt><dd>{qte(rapport.nbPiecesValidees)}</dd></div><div><dt>Budget de charges</dt><dd><Montant valeur={rapport.synthese.budgetCharges} /></dd></div><div><dt>Budget de produits</dt><dd><Montant valeur={rapport.synthese.budgetProduits} /></dd></div><div className="ana-fact-total"><dt>Résultat prévu</dt><dd><Montant valeur={rapport.synthese.budgetResultat} /></dd></div></dl><p className="ana-hint">Outil de gestion interne relié aux comptes de classes 6 et 7. Les écritures analytiques ne modifient pas la comptabilité générale.</p></section></div>
      </div>
    </> : !contexte.error && !source.error && <Vide titre="Chargement du suivi analytique…" />}
  </div>;
}

type EditionReferentiel = { type: Exclude<OngletConfiguration, "cles">; valeur: Axe | Centre | Compte | Periode | null };

export function AnalytiqueConfiguration() {
  const peut = usePeut();
  const source = useAnalytiqueData<Contexte>("/analytique/contexte");
  const [onglet, setOnglet] = useState<OngletConfiguration>("axes");
  const [edition, setEdition] = useState<EditionReferentiel | null>(null);
  const [cleEdition, setCleEdition] = useState<{ cle: Cle | null } | null>(null);
  const [cloture, setCloture] = useState<Periode | null>(null);
  const ctx = source.data;
  const creation = !!ctx?.gestionGlobale && peut("analytique-parametrage", "creer");
  const modification = !!ctx?.gestionGlobale && peut("analytique-parametrage", "modifier");
  const fait = () => { setEdition(null); setCleEdition(null); setCloture(null); source.refresh(); };
  const ajouter = () => onglet === "cles" ? setCleEdition({ cle: null }) : setEdition({ type: onglet, valeur: null });
  const editer = (valeur: Axe | Centre | Compte | Periode) => setEdition({ type: onglet as EditionReferentiel["type"], valeur });
  return <div className="analytique"><Entete titre="Configuration analytique" description="Structurez les axes d’analyse, leurs centres, les comptes, les clés de répartition et les périodes.">{creation && <button className="btn primaire" onClick={ajouter}><Icone nom="plus" />{onglet === "axes" ? "Nouvel axe" : onglet === "centres" ? "Nouveau centre" : onglet === "comptes" ? "Nouveau compte" : onglet === "cles" ? "Nouvelle clé" : "Nouvelle période"}</button>}</Entete>
    <div role="alert"><Erreur msg={source.error} /></div><div className="ana-toolbar"><div className="ana-tabs" role="tablist" aria-label="Référentiels analytiques">{Object.entries(ONGLETS).map(([cle, libelle]) => <button key={cle} role="tab" aria-selected={onglet === cle} onClick={() => setOnglet(cle as OngletConfiguration)}>{libelle}</button>)}</div><Actualisation source={source} /></div>
    {ctx && !ctx.gestionGlobale && <Info>La modification des référentiels et la clôture des périodes sont réservées aux utilisateurs autorisés sur tous les dépôts.</Info>}
    {ctx ? <section className="carte ana-panel"><div className="ana-section-head"><div><h2>{ONGLETS[onglet]}</h2><p>{onglet === "axes" ? "Un axe représente une lecture de l’activité : métiers, projets, établissements…" : onglet === "centres" ? "Chaque centre appartient à un axe et à un dépôt. Un rattachement à un chantier est facultatif." : onglet === "comptes" ? "Codes de classe 6 pour les charges et de classe 7 pour les produits, selon le plan de l’entreprise." : onglet === "cles" ? "Ventilez une pièce entre les centres d’un même axe et d’un même dépôt." : "Les périodes ne se chevauchent pas. Une période clôturée ne reçoit plus de nouvelles écritures ni de budgets."}</p></div><span className="ana-status">{qte(ctx[onglet].length)} élément(s)</span></div>
      {ctx[onglet].length === 0 ? <Vide titre="Aucun élément configuré">Utilisez le bouton de création pour compléter ce référentiel.</Vide> : <div className="ana-table-wrap"><table className="table"><thead><tr><th>Code et libellé</th>{onglet === "centres" || onglet === "cles" ? <><th>Axe</th><th>Dépôt</th></> : onglet === "comptes" ? <th>Nature</th> : onglet === "periodes" ? <><th>Début</th><th>Fin</th></> : null}{onglet === "cles" && <th>Ventilation</th>}<th>État</th>{modification && <th>Actions</th>}</tr></thead><tbody>
        {onglet === "axes" && ctx.axes.map((a) => <tr key={a.id}><td><div className="ana-cell-title" data-no-i18n><strong>{a.code}</strong><small>{a.libelle}</small></div></td><td><BadgeActif actif={a.actif} /></td>{modification && <td><button className="btn petit" onClick={() => editer(a)}>Modifier</button></td>}</tr>)}
        {onglet === "centres" && ctx.centres.map((c) => <tr key={c.id}><td><div className="ana-cell-title" data-no-i18n><strong>{c.code}</strong><small>{c.libelle}</small></div>{c.chantierId && <span className="ana-cell-sub">Centre rattaché à un chantier</span>}</td><td data-no-i18n>{nomAxe(ctx, c.axeId)}</td><td data-no-i18n>{nomDepot(ctx, c.depotId)}</td><td><BadgeActif actif={c.actif} /></td>{modification && <td><button className="btn petit" onClick={() => editer(c)}>Modifier</button></td>}</tr>)}
        {onglet === "comptes" && ctx.comptes.map((c) => <tr key={c.id}><td><div className="ana-cell-title" data-no-i18n><strong>{c.code}</strong><small>{c.libelle}</small></div></td><td>{NATURES[c.nature]}</td><td><BadgeActif actif={c.actif} /></td>{modification && <td><button className="btn petit" onClick={() => editer(c)}>Modifier</button></td>}</tr>)}
        {onglet === "cles" && ctx.cles.map((c) => <tr key={c.id}><td><div className="ana-cell-title" data-no-i18n><strong>{c.code}</strong><small>{c.libelle}</small></div></td><td data-no-i18n>{nomAxe(ctx, c.axeId)}</td><td data-no-i18n>{nomDepot(ctx, c.depotId)}</td><td>{c.repartition.map((r) => <div className="ana-cell-sub" key={r.centreId}><span data-no-i18n>{ctx.centres.find((v) => v.id === r.centreId)?.code ?? "—"}</span> · <bdi dir="ltr">{pct(r.pourcentage)}</bdi></div>)}</td><td><BadgeActif actif={c.actif} /></td>{modification && <td><button className="btn petit" onClick={() => setCleEdition({ cle: c })}>Modifier</button></td>}</tr>)}
        {onglet === "periodes" && ctx.periodes.map((p) => <tr key={p.id}><td><div className="ana-cell-title" data-no-i18n><strong>{p.code}</strong><small>{p.libelle}</small></div></td><td className="ana-nowrap">{date(p.debut)}</td><td className="ana-nowrap">{date(p.fin)}</td><td><BadgePeriode statut={p.statut} /></td>{modification && <td>{p.statut === "Ouverte" ? <div className="actions"><button className="btn petit" onClick={() => editer(p)}>Modifier</button><button className="btn petit" disabled={p.fin > today()} title={p.fin > today() ? "La période doit être terminée pour être clôturée." : undefined} onClick={() => setCloture(p)}>Clôturer</button></div> : <span className="ana-cell-sub">{p.clotureeLe ? date(p.clotureeLe) : "—"}</span>}</td>}</tr>)}
      </tbody></table></div>}
      {onglet !== "periodes" && <p className="ana-hint">Les éléments déjà utilisés restent dans l’historique. Désactivez-les pour empêcher de nouvelles imputations.</p>}
    </section> : !source.error && <Vide titre="Chargement des référentiels…" />}
    {edition && ctx && <FormReferentiel key={`${edition.type}-${edition.valeur?.id ?? "nouveau"}`} edition={edition} ctx={ctx} onClose={() => setEdition(null)} onDone={fait} />}
    {cleEdition && ctx && <FormCle cleInitiale={cleEdition.cle} ctx={ctx} onClose={() => setCleEdition(null)} onDone={fait} />}
    {cloture && <CloturePeriode periode={cloture} onClose={() => setCloture(null)} onDone={fait} />}
  </div>;
}

function FormReferentiel({ edition, ctx, onClose, onDone }: { edition: EditionReferentiel; ctx: Contexte; onClose: () => void; onDone: () => void }) {
  const { type, valeur } = edition;
  const centre = valeur && "axeId" in valeur ? valeur as Centre : null;
  const periodeInitiale = valeur && "debut" in valeur ? valeur as Periode : null;
  const [form, setForm] = useState({ code: valeur?.code ?? "", libelle: valeur?.libelle ?? "", actif: valeur && "actif" in valeur ? valeur.actif : true, axeId: centre?.axeId ?? ctx.axes.find((a) => a.actif)?.id ?? 0, depotId: centre?.depotId ?? ctx.depots.find((d) => d.actif)?.id ?? 0, chantierId: centre?.chantierId ?? 0, nature: valeur && "nature" in valeur ? valeur.nature as Nature : "Charge" as Nature, debut: periodeInitiale?.debut ?? `${today().slice(0, 4)}-01-01`, fin: periodeInitiale?.fin ?? `${today().slice(0, 4)}-12-31` });
  const op = useOperation();
  const titres = { axes: "Axe analytique", centres: "Centre analytique", comptes: "Compte analytique", periodes: "Période analytique" };
  const fermer = () => { if (!op.pending) onClose(); };
  const envoyer = () => op.run(async () => {
    const commun = { code: form.code.trim(), libelle: form.libelle.trim(), version: valeur?.version ?? 0 };
    const corps = type === "centres" ? { ...commun, actif: form.actif, axeId: form.axeId, depotId: form.depotId, chantierId: form.chantierId || null } : type === "comptes" ? { ...commun, actif: form.actif, nature: form.nature } : type === "periodes" ? { ...commun, debut: form.debut, fin: form.fin } : { ...commun, actif: form.actif };
    if (valeur) await api.put(`/analytique/${type}/${valeur.id}`, corps); else await api.post(`/analytique/${type}`, corps);
    if (op.actif()) onDone();
  });
  return <Modal titre={titres[type]} onClose={fermer}><form className="ana-form" role="dialog" aria-modal="true" aria-label={titres[type]} onSubmit={(e) => { e.preventDefault(); envoyer(); }}><div role="alert"><Erreur msg={op.error} /></div><fieldset className="ana-fieldset" disabled={op.pending}><div className="form-grille">
    <Field label="Code"><input autoFocus required maxLength={type === "comptes" ? 12 : 30} minLength={type === "comptes" ? 2 : 1} pattern={type === "comptes" ? "[67][0-9]*" : undefined} aria-label="Code" value={form.code} onChange={(e) => setForm({ ...form, code: e.target.value })} /></Field>
    <Field label="Libellé"><input required maxLength={200} aria-label="Libellé" value={form.libelle} onChange={(e) => setForm({ ...form, libelle: e.target.value })} /></Field>
    {type === "centres" && <><Field label="Axe d’analyse"><select required aria-label="Axe du centre" value={form.axeId || ""} disabled={!!valeur} onChange={(e) => setForm({ ...form, axeId: Number(e.target.value) })}><Options items={ctx.axes.filter((a) => a.actif || a.id === form.axeId)} /></select></Field><Field label="Dépôt"><select required aria-label="Dépôt du centre" value={form.depotId || ""} disabled={!!valeur} onChange={(e) => setForm({ ...form, depotId: Number(e.target.value), chantierId: 0 })}><Options items={ctx.depots.filter((d) => d.actif || d.id === form.depotId)} /></select></Field><Field label="Chantier associé" large><select aria-label="Chantier associé" value={form.chantierId || ""} disabled={!!valeur} onChange={(e) => setForm({ ...form, chantierId: Number(e.target.value) })}><Options items={ctx.chantiers.filter((c) => c.depotId === form.depotId)} label={(c: Contexte["chantiers"][number]) => `${c.numero} · ${c.libelle}`} vide="Aucun rattachement" />{!!form.chantierId && !ctx.chantiers.some((c) => c.id === form.chantierId) && <option value={form.chantierId}>Chantier lié</option>}</select></Field></>}
    {type === "comptes" && <Field label="Nature"><select aria-label="Nature du compte" value={form.nature} onChange={(e) => setForm({ ...form, nature: e.target.value as Nature })}><option value="Charge">Charge — classe 6</option><option value="Produit">Produit — classe 7</option></select></Field>}
    {type === "periodes" && <><Field label="Début de période"><input required type="date" min="1900-01-01" max={form.fin || "2199-12-31"} aria-label="Début de période" value={form.debut} onChange={(e) => setForm({ ...form, debut: e.target.value })} /></Field><Field label="Fin de période"><input required type="date" min={form.debut || "1900-01-01"} max="2199-12-31" aria-label="Fin de période" value={form.fin} onChange={(e) => setForm({ ...form, fin: e.target.value })} /></Field></>}
  </div>{type !== "periodes" && <label className="ana-check"><input type="checkbox" checked={form.actif} onChange={(e) => setForm({ ...form, actif: e.target.checked })} />Actif pour les nouvelles imputations</label>}{type === "centres" && valeur && <p className="ana-hint">L’axe, le dépôt et le chantier sont conservés. Créez un autre centre pour changer ce rattachement.</p>}{type === "comptes" && <p className="ana-hint">Le code du compte doit commencer par 6 pour une charge et par 7 pour un produit.</p>}{type === "periodes" && <p className="ana-hint">Les dates d’une période utilisée par une pièce ou un budget ne peuvent plus être modifiées.</p>}</fieldset><ActionsFormulaire pending={op.pending} onClose={fermer} /></form></Modal>;
}

function FormCle({ cleInitiale, ctx, onClose, onDone }: { cleInitiale: Cle | null; ctx: Contexte; onClose: () => void; onDone: () => void }) {
  const [form, setForm] = useState({ code: cleInitiale?.code ?? "", libelle: cleInitiale?.libelle ?? "", actif: cleInitiale?.actif ?? true, axeId: cleInitiale?.axeId ?? ctx.axes.find((a) => a.actif)?.id ?? 0, depotId: cleInitiale?.depotId ?? ctx.depots.find((d) => d.actif)?.id ?? 0 });
  const [lignes, setLignes] = useState<LigneSaisie[]>(cleInitiale?.repartition.map((l, i) => ({ ...l, cle: i + 1 })) ?? [{ cle: 1, centreId: 0, pourcentage: 100 }]);
  const op = useOperation();
  const fermer = () => { if (!op.pending) onClose(); };
  const envoyer = () => op.run(async () => {
    const corps = { ...form, code: form.code.trim(), libelle: form.libelle.trim(), repartition: lignes.map(({ centreId, pourcentage }) => ({ centreId, pourcentage })), version: cleInitiale?.version ?? 0 };
    if (cleInitiale) await api.put(`/analytique/cles/${cleInitiale.id}`, corps); else await api.post("/analytique/cles", corps);
    if (op.actif()) onDone();
  });
  return <Modal titre="Clé de répartition analytique" onClose={fermer} large><form className="ana-form" role="dialog" aria-modal="true" aria-label="Clé de répartition analytique" onSubmit={(e) => { e.preventDefault(); envoyer(); }}><div role="alert"><Erreur msg={op.error} /></div><fieldset className="ana-fieldset" disabled={op.pending}><div className="form-grille"><Field label="Code"><input autoFocus required maxLength={30} aria-label="Code de la clé" value={form.code} onChange={(e) => setForm({ ...form, code: e.target.value })} /></Field><Field label="Libellé"><input required maxLength={200} aria-label="Libellé de la clé" value={form.libelle} onChange={(e) => setForm({ ...form, libelle: e.target.value })} /></Field><Field label="Axe d’analyse"><select required aria-label="Axe de la clé" value={form.axeId || ""} onChange={(e) => { setForm({ ...form, axeId: Number(e.target.value) }); setLignes([{ cle: 1, centreId: 0, pourcentage: 100 }]); }}><Options items={ctx.axes.filter((a) => a.actif || a.id === form.axeId)} /></select></Field><Field label="Dépôt"><select required aria-label="Dépôt de la clé" value={form.depotId || ""} onChange={(e) => { setForm({ ...form, depotId: Number(e.target.value) }); setLignes([{ cle: 1, centreId: 0, pourcentage: 100 }]); }}><Options items={ctx.depots.filter((d) => d.actif || d.id === form.depotId)} /></select></Field></div><Repartitions ctx={ctx} axeId={form.axeId} depotId={form.depotId} lignes={lignes} onChange={setLignes} /><label className="ana-check"><input type="checkbox" checked={form.actif} onChange={(e) => setForm({ ...form, actif: e.target.checked })} />Actif pour les nouvelles imputations</label><p className="ana-hint">Modifier une clé n’altère pas les pièces déjà enregistrées. La ventilation appliquée est conservée dans chaque pièce.</p></fieldset><ActionsFormulaire pending={op.pending} onClose={fermer} disabled={!repartitionValide(lignes)} /></form></Modal>;
}

function CloturePeriode({ periode, onClose, onDone }: { periode: Periode; onClose: () => void; onDone: () => void }) {
  const op = useOperation();
  const [confirme, setConfirme] = useState(false);
  const fermer = () => { if (!op.pending) onClose(); };
  return <Modal titre="Clôturer la période analytique" onClose={fermer}><form className="ana-form" role="dialog" aria-modal="true" aria-label="Clôturer la période analytique" onSubmit={(e) => { e.preventDefault(); op.run(async () => { await api.post(`/analytique/periodes/${periode.id}/cloturer`, { version: periode.version }); if (op.actif()) onDone(); }); }}><div role="alert"><Erreur msg={op.error} /></div><dl className="ana-facts"><div><dt>Période</dt><dd data-no-i18n>{periode.code} · {periode.libelle}</dd></div><div><dt>Dates</dt><dd>{date(periode.debut)} — {date(periode.fin)}</dd></div></dl><Info>La clôture concerne tous les axes et tous les dépôts. Aucun brouillon ne doit subsister. Elle empêche ensuite toute modification des pièces et des budgets de cette période.</Info><label className="ana-check"><input required type="checkbox" disabled={op.pending} checked={confirme} onChange={(e) => setConfirme(e.target.checked)} />Je confirme la clôture définitive de cette période.</label><ActionsFormulaire pending={op.pending} onClose={fermer} label="Clôturer définitivement" disabled={!confirme} /></form></Modal>;
}

function AppliquerCle({ ctx, axeId, depotId, onApply }: { ctx: Contexte; axeId: number; depotId: number; onApply: (lignes: LigneSaisie[]) => void }) {
  const [cleId, setCleId] = useState("");
  const cles = ctx.cles.filter((c) => c.actif && c.axeId === axeId && c.depotId === depotId);
  useEffect(() => setCleId(""), [axeId, depotId]);
  return <Field label="Appliquer une clé de répartition" aide="La clé est copiée dans les lignes ci-dessous. Vous pouvez ajuster cette ventilation avant l’enregistrement."><select aria-label="Appliquer une clé de répartition" value={cleId} onChange={(e) => { setCleId(e.target.value); const cle = cles.find((c) => c.id === Number(e.target.value)); if (cle) onApply(cle.repartition.map((l, i) => ({ ...l, cle: i + 1 }))); }}><Options items={cles} label={(c: Cle) => `${c.code} · ${c.libelle}`} vide="Ventilation personnalisée" /></select></Field>;
}

export function AnalytiqueJournal() {
  const peut = usePeut();
  const [params, setParams] = useSearchParams();
  const contexte = useAnalytiqueData<Contexte>("/analytique/contexte");
  const ctx = contexte.data;
  const portee = usePortee(ctx);
  const [statut, setStatut] = useState("");
  const [recherche, setRecherche] = useState("");
  const vides = { du: "", au: "", source: "", nature: "", compte: "", montantMin: "", montantMax: "" };
  const [fj, setFj] = useState(vides);
  const nbFiltres = Object.values(fj).filter(Boolean).length + (statut ? 1 : 0) + (recherche ? 1 : 0);
  const champ = (k: keyof typeof vides) => ({ value: fj[k], onChange: (e: { target: { value: string } }) => setFj({ ...fj, [k]: e.target.value }) });
  const source = useAnalytiqueData<ListePieces>(portee.requete ? `/analytique/pieces${qs({ axeId: portee.axeId, periodeId: portee.periodeId, depotId: portee.depotId, statut, q: recherche, ...fj })}` : null);
  const [edition, setEdition] = useState<{ piece: Piece | null } | null>(null);
  const [detailId, setDetailId] = useState<number | null>(null);
  const [importer, setImporter] = useState(false);
  const peutCreer = peut("analytique", "creer");
  useEffect(() => {
    if (params.get("nouveau") === "1" && ctx && peutCreer) { setEdition({ piece: null }); const restants = new URLSearchParams(params); restants.delete("nouveau"); setParams(restants, { replace: true }); }
  }, [ctx, params, peutCreer, setParams]);
  const apresSauvegarde = (id: number) => { setEdition(null); setImporter(false); setDetailId(id); source.refresh(); };
  return <div className="analytique"><Entete titre="Journal analytique" description="Saisissez ou importez les pièces, contrôlez leur répartition puis validez-les pour alimenter les résultats.">{ctx && peutCreer && <><button className="btn" disabled={!ctx.sources.length} onClick={() => setImporter(true)}><Icone nom="envoi" />Importer une source</button><button className="btn primaire" onClick={() => setEdition({ piece: null })}><Icone nom="plus" />Nouvelle pièce</button></>}</Entete>
    <div role="alert"><Erreur msg={contexte.error ?? source.error} /></div>
    {ctx && <><div className="ana-toolbar"><FiltresPortee ctx={ctx} portee={portee} /><Actualisation source={{ ...source, loading: source.loading || contexte.loading, refresh: () => { source.refresh(); contexte.refresh(); } }} /></div><div className="ana-toolbar"><div className="ana-filters"><Field label="État de la pièce"><select aria-label="État de la pièce" value={statut} onChange={(e) => setStatut(e.target.value)}><option value="">Tous les états</option><option value="Brouillon">Brouillon</option><option value="Validee">Validée</option></select></Field><Field label="Rechercher"><input type="search" maxLength={200} aria-label="Rechercher une pièce analytique" placeholder="Numéro, libellé, référence…" value={recherche} onChange={(e) => setRecherche(e.target.value)} /></Field>
      <Field label="Du"><input type="date" aria-label="Date d’imputation à partir du" {...champ("du")} /></Field>
      <Field label="Au"><input type="date" aria-label="Date d’imputation jusqu’au" {...champ("au")} /></Field>
      <Field label="Origine"><select aria-label="Origine" {...champ("source")}><option value="">Toutes origines</option>{(Object.keys(SOURCES) as TypeSource[]).map((k) => <option key={k} value={k}>{SOURCES[k]}</option>)}</select></Field>
      <Field label="Nature"><select aria-label="Nature" {...champ("nature")}><option value="">Charges et produits</option><option value="Charge">Charge</option><option value="Produit">Produit</option></select></Field>
      <Field label="Compte analytique"><input type="search" maxLength={60} aria-label="Compte analytique" placeholder="Code ou libellé" {...champ("compte")} /></Field>
      <Field label="Montant min."><input type="number" min={0} step="0.001" aria-label="Montant minimum" {...champ("montantMin")} /></Field>
      <Field label="Montant max."><input type="number" min={0} step="0.001" aria-label="Montant maximum" {...champ("montantMax")} /></Field>
      {nbFiltres > 0 && <button className="btn petit" type="button" onClick={() => { setFj(vides); setStatut(""); setRecherche(""); }}>Effacer les filtres ({nbFiltres})</button>}</div>{source.data && <span className="ana-hint">{qte(source.data.total)} pièce(s)</span>}</div></>}
    {source.data?.tronque && <Info>Le journal affiche les 500 pièces les plus récentes. Affinez les filtres pour retrouver une pièce ; les rapports incluent toutes les pièces validées.</Info>}
    {ctx && !portee.requete ? <ConfigurationRequise /> : source.data && ctx ? source.data.items.length ? <div className="ana-table-wrap"><table className="table"><thead><tr><th>Pièce analytique</th><th>Date d’imputation</th><th>Compte</th><th>Origine</th><th>Dépôt</th><th className="ana-number">Montant TND</th><th>État</th><th>Actions</th></tr></thead><tbody>{source.data.items.map((p) => <tr key={p.id}><td><div className="ana-cell-title"><button className="ana-link" data-no-i18n onClick={() => setDetailId(p.id)}>{p.numero || `#${p.id}`}</button><small data-no-i18n>{p.libelle}</small></div></td><td className="ana-nowrap">{date(p.date)}</td><td><div className="ana-cell-title"><strong data-no-i18n>{p.compteCode}</strong><small>{NATURES[p.nature]}</small></div></td><td><span>{SOURCES[p.typeSource]}</span>{p.sourceNumero && <small className="ana-cell-sub" data-no-i18n>{p.sourceNumero}</small>}</td><td data-no-i18n>{nomDepot(ctx, p.depotId)}</td><td className={`ana-number${p.montant < 0 ? " ana-negative" : ""}`}><bdi dir="ltr">{money(p.montant)}</bdi></td><td><BadgePiece piece={p} /></td><td><button className="btn petit" onClick={() => setDetailId(p.id)}>Consulter</button></td></tr>)}</tbody></table></div> : <Vide titre="Aucune pièce dans ce périmètre">Enregistrez une pièce manuelle ou importez une source autorisée pour démarrer le journal.</Vide> : !source.error && !contexte.error && <Vide titre="Chargement du journal…" />}
    <p className="ana-hint">Les brouillons n’affectent pas les résultats. Une pièce validée reste inchangée ; sa correction passe par une extourne liée et tracée.</p>
    {edition && ctx && <FormPiece key={edition.piece?.id ?? "nouveau"} piece={edition.piece} ctx={ctx} axeInitial={Number(portee.axeId)} periodeInitiale={Number(portee.periodeId)} depotInitial={Number(portee.depotId)} onClose={() => setEdition(null)} onDone={apresSauvegarde} />}
    {importer && ctx && <FormImport ctx={ctx} axeInitial={Number(portee.axeId)} periodeInitiale={Number(portee.periodeId)} depotInitial={Number(portee.depotId)} onClose={() => setImporter(false)} onDone={apresSauvegarde} />}
    {detailId && ctx && <DetailPiece key={detailId} id={detailId} ctx={ctx} onClose={() => setDetailId(null)} onChange={source.refresh} onEdit={(p) => { setDetailId(null); setEdition({ piece: p }); }} onSelect={setDetailId} />}
  </div>;
}

function FormPiece({ piece, ctx, axeInitial, periodeInitiale, depotInitial, onClose, onDone }: { piece: Piece | null; ctx: Contexte; axeInitial: number; periodeInitiale: number; depotInitial: number; onClose: () => void; onDone: (id: number) => void }) {
  const periode = ctx.periodes.find((p) => p.id === (piece?.periodeId ?? periodeInitiale) && (p.statut === "Ouverte" || piece)) ?? ctx.periodes.find((p) => p.statut === "Ouverte");
  const dateInitiale = piece?.date ?? (periode && (today() < periode.debut || today() > periode.fin) ? periode.debut : today());
  const importee = !!piece && piece.typeSource !== "Manuelle";
  const [form, setForm] = useState({ axeId: piece?.axeId ?? axeInitial, depotId: piece?.depotId ?? (depotInitial || ctx.depots.find((d) => d.actif)?.id || 0), periodeId: periode?.id ?? 0, compteId: piece?.compteId ?? ctx.comptes.find((c) => c.actif && c.nature === "Charge")?.id ?? 0, date: dateInitiale, dateOperation: piece?.dateOperation ?? dateInitiale, libelle: piece?.libelle ?? "", reference: piece?.reference ?? "", notes: piece?.notes ?? "", montant: piece ? String(piece.montant) : "" });
  const [lignes, setLignes] = useState<LigneSaisie[]>(piece?.repartition.map((l, i) => ({ centreId: l.centreId, pourcentage: l.pourcentage, cle: i + 1 })) ?? [{ cle: 1, centreId: 0, pourcentage: 100 }]);
  const op = useOperation();
  const periodeCourante = ctx.periodes.find((p) => p.id === form.periodeId);
  const compte = ctx.comptes.find((c) => c.id === form.compteId);
  const fermer = () => { if (!op.pending) onClose(); };
  const changerPeriode = (id: number) => {
    const p = ctx.periodes.find((v) => v.id === id);
    const nouvelleDate = p && (form.date < p.debut || form.date > p.fin) ? p.debut : form.date;
    setForm({ ...form, periodeId: id, date: nouvelleDate, dateOperation: form.dateOperation === form.date ? nouvelleDate : form.dateOperation });
  };
  const envoyer = () => op.run(async () => {
    if (!repartitionValide(lignes) || !montantValide(form.montant)) throw new Error("Vérifiez le montant et la répartition avant l’enregistrement.");
    const corps = { ...form, montant: Number(form.montant), libelle: form.libelle.trim(), reference: form.reference.trim() || null, notes: form.notes.trim() || null, cleId: null, repartition: lignes.map(({ centreId, pourcentage }) => ({ centreId, pourcentage })), version: piece?.version ?? 0 };
    const retour = piece ? await api.put<RetourMutation>(`/analytique/pieces/${piece.id}`, corps) : await api.post<RetourMutation>("/analytique/pieces", corps);
    if (op.actif()) onDone(retour.id);
  });
  return <Modal titre={piece ? "Modifier le brouillon analytique" : "Nouvelle pièce analytique"} onClose={fermer} large><form className="ana-form" role="dialog" aria-modal="true" aria-label={piece ? "Modifier le brouillon analytique" : "Nouvelle pièce analytique"} onSubmit={(e) => { e.preventDefault(); envoyer(); }}><div role="alert"><Erreur msg={op.error} /></div>{importee && <Info>Les dates, le montant, l’axe et le dépôt proviennent de l’import. Le compte reste de même nature ; vous pouvez ajuster le libellé et la ventilation.</Info>}<fieldset className="ana-fieldset" disabled={op.pending}><div className="form-grille">
    <Field label="Axe d’analyse"><select required aria-label="Axe de la pièce" disabled={importee} value={form.axeId || ""} onChange={(e) => { setForm({ ...form, axeId: Number(e.target.value) }); setLignes([{ cle: 1, centreId: 0, pourcentage: 100 }]); }}><Options items={ctx.axes.filter((a) => a.actif || a.id === form.axeId)} /></select></Field>
    <Field label="Dépôt"><select required aria-label="Dépôt de la pièce" disabled={importee} value={form.depotId || ""} onChange={(e) => { setForm({ ...form, depotId: Number(e.target.value) }); setLignes([{ cle: 1, centreId: 0, pourcentage: 100 }]); }}><Options items={ctx.depots.filter((d) => d.actif || d.id === form.depotId)} /></select></Field>
    <Field label="Période analytique"><select required aria-label="Période de la pièce" disabled={importee} value={form.periodeId || ""} onChange={(e) => changerPeriode(Number(e.target.value))}><Options items={ctx.periodes.filter((p) => p.statut === "Ouverte" || p.id === form.periodeId)} label={(p: Periode) => `${p.code} · ${p.libelle}`} /></select></Field>
    <Field label="Date d’imputation"><input required aria-label="Date d’imputation" type="date" disabled={importee} min={periodeCourante?.debut} max={periodeCourante?.fin} value={form.date} onChange={(e) => setForm({ ...form, date: e.target.value, dateOperation: form.dateOperation === form.date ? e.target.value : form.dateOperation })} /></Field>
    <Field label="Date de l’opération" aide="La date réelle de l’opération reste conservée, même si l’imputation intervient plus tard."><input required aria-label="Date de l’opération" type="date" min="1900-01-01" max={form.date} disabled={importee} value={form.dateOperation} onChange={(e) => setForm({ ...form, dateOperation: e.target.value })} /></Field>
    <Field label="Compte de charges ou produits"><select required aria-label="Compte de la pièce" value={form.compteId || ""} onChange={(e) => setForm({ ...form, compteId: Number(e.target.value) })}><Options items={ctx.comptes.filter((c) => (c.actif || c.id === form.compteId) && (!importee || c.nature === piece?.nature))} label={(c: Compte) => `${c.code} · ${c.libelle}`} /></select></Field>
    <Field label="Libellé de la pièce" large><input required maxLength={200} aria-label="Libellé de la pièce" value={form.libelle} onChange={(e) => setForm({ ...form, libelle: e.target.value })} /></Field>
    <Field label="Montant signé (TND)" aide={compte?.nature === "Produit" ? "Un produit négatif réduit les produits de la période." : "Une charge négative réduit les charges de la période."}><input required type="number" step="0.001" disabled={importee} aria-label="Montant de la pièce" value={form.montant} onChange={(e) => setForm({ ...form, montant: e.target.value })} /></Field>
    <Field label="Référence justificative" aide={importee ? "La source importée reste également liée à la pièce." : "Obligatoire pour tracer l’origine d’une saisie manuelle."}><input required={!importee} disabled={importee} maxLength={200} aria-label="Référence justificative" value={form.reference} onChange={(e) => setForm({ ...form, reference: e.target.value })} /></Field>
  </div><AppliquerCle ctx={ctx} axeId={form.axeId} depotId={form.depotId} onApply={setLignes} /><Repartitions ctx={ctx} axeId={form.axeId} depotId={form.depotId} lignes={lignes} onChange={setLignes} /><Field label="Notes"><textarea maxLength={4000} aria-label="Notes de la pièce" value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} /></Field><p className="ana-hint">L’enregistrement crée un brouillon. Vérifiez les montants ventilés avant de valider la pièce.</p></fieldset><ActionsFormulaire pending={op.pending} onClose={fermer} label="Enregistrer le brouillon" disabled={!repartitionValide(lignes) || !montantValide(form.montant) || periodeCourante?.statut !== "Ouverte"} /></form></Modal>;
}

function FormImport({ ctx, axeInitial, periodeInitiale, depotInitial, onClose, onDone }: { ctx: Contexte; axeInitial: number; periodeInitiale: number; depotInitial: number; onClose: () => void; onDone: (id: number) => void }) {
  const [type, setType] = useState<SourceImport | "">(ctx.sources[0] ?? "");
  const [axeId, setAxeId] = useState(axeInitial);
  const [depotId, setDepotId] = useState(depotInitial || ctx.depots.find((d) => d.actif)?.id || 0);
  const [recherche, setRecherche] = useState("");
  const scope = `${type}|${axeId}|${depotId}`;
  const [choix, setChoix] = useState<{ scope: string; source: Source } | null>(null);
  const selection = choix?.scope === scope ? choix.source : null;
  const [periodeId, setPeriodeId] = useState(periodeInitiale);
  const [compteId, setCompteId] = useState(0);
  const [libelle, setLibelle] = useState("");
  const [notes, setNotes] = useState("");
  const [lignes, setLignes] = useState<LigneSaisie[]>([{ cle: 1, centreId: 0, pourcentage: 100 }]);
  const sources = useAnalytiqueData<ListeSources>(type && axeId && depotId ? `/analytique/sources${qs({ type, axeId, depotId, q: recherche })}` : null);
  const op = useOperation();
  const fermer = () => { if (!op.pending) onClose(); };
  const choisir = (s: Source) => {
    setChoix({ scope, source: s }); setLibelle(s.libelle.slice(0, 200));
    const periodes = ctx.periodes.filter((p) => p.statut === "Ouverte").sort((a, b) => a.debut.localeCompare(b.debut));
    const p = periodes.find((p) => p.debut <= s.date && p.fin >= s.date) ?? periodes.find((p) => p.debut > s.date);
    setPeriodeId(p?.id ?? 0);
    setCompteId(ctx.comptes.find((c) => c.id === compteId && c.actif && c.nature === s.nature)?.id ?? ctx.comptes.find((c) => c.actif && c.nature === s.nature)?.id ?? 0);
    const centre = s.chantierId ? ctx.centres.find((c) => c.actif && c.axeId === axeId && c.depotId === depotId && c.chantierId === s.chantierId) : null;
    setLignes([{ cle: 1, centreId: centre?.id ?? 0, pourcentage: 100 }]);
  };
  const periode = ctx.periodes.find((p) => p.id === periodeId);
  const envoyer = () => op.run(async () => {
    if (!selection || !repartitionValide(lignes)) throw new Error("Choisissez une source et complétez sa répartition.");
    const retour = await api.post<RetourMutation>("/analytique/importer", { typeSource: selection.type, sourceId: selection.id, axeId, depotId, compteId, periodeId, libelle: libelle.trim() || null, notes: notes.trim() || null, cleId: null, repartition: lignes.map(({ centreId, pourcentage }) => ({ centreId, pourcentage })) });
    if (op.actif()) onDone(retour.id);
  });
  return <Modal titre="Importer une source analytique" onClose={fermer} large><form className="ana-form" role="dialog" aria-modal="true" aria-label="Importer une source analytique" onSubmit={(e) => { e.preventDefault(); envoyer(); }}><div role="alert"><Erreur msg={op.error ?? sources.error} /></div><fieldset className="ana-fieldset" disabled={op.pending}><div className="form-grille"><Field label="Origine à importer"><select required aria-label="Origine à importer" value={type} onChange={(e) => setType(e.target.value as SourceImport)}>{!ctx.sources.length && <option value="">Aucune source autorisée</option>}{ctx.sources.map((s) => <option key={s} value={s}>{SOURCES[s]}</option>)}</select></Field><Field label="Axe d’analyse"><select required aria-label="Axe de l’import" value={axeId || ""} onChange={(e) => setAxeId(Number(e.target.value))}><Options items={ctx.axes.filter((a) => a.actif)} /></select></Field><Field label="Dépôt d’imputation"><select required aria-label="Dépôt de l’import" value={depotId || ""} onChange={(e) => setDepotId(Number(e.target.value))}><Options items={ctx.depots.filter((d) => d.actif)} /></select></Field><Field label="Rechercher une source"><input aria-label="Rechercher une source" type="search" maxLength={200} placeholder="Numéro ou libellé…" value={recherche} onChange={(e) => setRecherche(e.target.value)} /></Field></div>
    <p className="ana-hint">Le montant HT, le signe des avoirs et la date d’opération sont repris de la source. Une source ne peut être imputée qu’une fois par axe tant qu’elle n’est pas extournée.</p>
    {sources.loading ? <p className="ana-hint">Chargement des sources…</p> : sources.data?.items.length ? <div className="ana-source-list" aria-label="Sources disponibles">{sources.data.items.map((s) => <button className="ana-source" type="button" key={`${s.type}-${s.id}`} disabled={s.importe} aria-pressed={selection?.id === s.id && selection?.type === s.type} onClick={() => choisir(s)}><div><strong data-no-i18n>{s.numero}</strong><small data-no-i18n>{s.libelle}</small><small>{date(s.date)} · {NATURES[s.nature]}{s.importe && <span> · Déjà imputée</span>}</small></div><b><Montant valeur={s.montant} /></b></button>)}</div> : !sources.error && <Vide titre="Aucune source disponible">Vérifiez l’origine, le dépôt et les droits d’accès. Les factures fournisseurs contenant du stock sont exclues.</Vide>}
    {sources.data?.tronque && <p className="ana-hint">Les 200 sources les plus récentes sont affichées. Affinez la recherche pour retrouver une source plus ancienne.</p>}
    {selection && <><h3 className="ana-inline-heading">Imputation de la source sélectionnée</h3><dl className="ana-facts"><div><dt>Source</dt><dd data-no-i18n>{selection.numero}</dd></div><div><dt>Date de l’opération</dt><dd>{date(selection.date)}</dd></div><div><dt>Montant à répartir</dt><dd><Montant valeur={selection.montant} /></dd></div></dl><div className="form-grille"><Field label="Période d’imputation"><select required aria-label="Période de l’import" value={periodeId || ""} onChange={(e) => setPeriodeId(Number(e.target.value))}><Options items={ctx.periodes.filter((p) => p.statut === "Ouverte")} label={(p: Periode) => `${p.code} · ${p.libelle}`} /></select></Field><Field label="Compte de charges ou produits"><select required aria-label="Compte de l’import" value={compteId || ""} onChange={(e) => setCompteId(Number(e.target.value))}><Options items={ctx.comptes.filter((c) => c.actif && c.nature === selection.nature)} label={(c: Compte) => `${c.code} · ${c.libelle}`} /></select></Field><Field label="Libellé de la pièce" large><input maxLength={200} aria-label="Libellé de l’import" value={libelle} onChange={(e) => setLibelle(e.target.value)} /></Field></div><p className="ana-hint">Si la période d’origine est clôturée, l’imputation se fait au premier jour de la première période ouverte suivante. La date de l’opération reste inchangée.</p><AppliquerCle ctx={ctx} axeId={axeId} depotId={depotId} onApply={setLignes} /><Repartitions ctx={ctx} axeId={axeId} depotId={depotId} lignes={lignes} onChange={setLignes} /><Field label="Notes"><textarea maxLength={4000} aria-label="Notes de l’import" value={notes} onChange={(e) => setNotes(e.target.value)} /></Field></>}
  </fieldset><ActionsFormulaire pending={op.pending} onClose={fermer} label="Importer en brouillon" disabled={!selection || !compteId || periode?.statut !== "Ouverte" || !repartitionValide(lignes) || sources.loading || !!sources.error} /></form></Modal>;
}

function DetailPiece({ id, ctx, onClose, onChange, onEdit, onSelect }: { id: number; ctx: Contexte; onClose: () => void; onChange: () => void; onEdit: (p: Piece) => void; onSelect: (id: number) => void }) {
  const source = useAnalytiqueData<Piece>(`/analytique/pieces/${id}`);
  const peut = usePeut();
  const op = useOperation();
  const [action, setAction] = useState<"valider" | "supprimer" | "extourner" | null>(null);
  const [extournePending, setExtournePending] = useState(false);
  const p = source.data;
  const ouverte = ctx.periodes.some((v) => v.id === p?.periodeId && v.statut === "Ouverte");
  const fermer = () => { if (!op.pending && !extournePending) onClose(); };
  const executer = () => op.run(async () => {
    if (!p) return;
    if (action === "valider") await api.post(`/analytique/pieces/${p.id}/valider`, { version: p.version });
    else if (action === "supprimer") await api.del(`/analytique/pieces/${p.id}${qs({ version: p.version })}`);
    if (op.actif()) { onChange(); if (action === "supprimer") onClose(); else { setAction(null); source.refresh(); } }
  });
  return <Modal titre="Détail de la pièce analytique" onClose={fermer} large><div className="ana-modal" role="dialog" aria-modal="true" aria-label="Détail de la pièce analytique"><div role="alert"><Erreur msg={source.error ?? op.error} /></div>{p ? <>
    <div className="ana-detail-head"><div><h3 data-no-i18n>{p.numero || `#${p.id}`} · {p.libelle}</h3><p data-no-i18n>{p.axeCode} · {p.axeLibelle}</p></div><BadgePiece piece={p} /></div>
    <div className="ana-detail-grid"><dl className="ana-facts"><div><dt>Date d’imputation</dt><dd>{date(p.date)}</dd></div>{p.dateOperation !== p.date && <div><dt>Date de l’opération</dt><dd>{date(p.dateOperation)}</dd></div>}<div><dt>Période</dt><dd data-no-i18n>{ctx.periodes.find((v) => v.id === p.periodeId)?.libelle ?? "—"}</dd></div><div><dt>Dépôt</dt><dd data-no-i18n>{nomDepot(ctx, p.depotId)}</dd></div><div><dt>Compte</dt><dd data-no-i18n>{p.compteCode} · {p.compteLibelle}</dd></div><div><dt>Nature</dt><dd>{NATURES[p.nature]}</dd></div></dl><dl className="ana-facts"><div><dt>Origine</dt><dd>{SOURCES[p.typeSource]}</dd></div>{p.sourceNumero && <div><dt>Pièce source</dt><dd>{p.sourceUrl?.startsWith("/") && !p.sourceUrl.startsWith("//") ? <Link to={p.sourceUrl} data-no-i18n>{p.sourceNumero}</Link> : <span data-no-i18n>{p.sourceNumero}</span>}</dd></div>}{p.reference && <div><dt>Référence justificative</dt><dd data-no-i18n>{p.reference}</dd></div>}{p.extourneDeId && <div><dt>Pièce extournée</dt><dd><button className="ana-link" onClick={() => onSelect(p.extourneDeId!)}>Consulter la pièce d’origine</button></dd></div>}{p.extourneeParId && <div><dt>Extourne liée</dt><dd><button className="ana-link" onClick={() => onSelect(p.extourneeParId!)}>Consulter l’extourne</button></dd></div>}<div className="ana-fact-total"><dt>Montant signé</dt><dd><Montant valeur={p.montant} /></dd></div></dl></div>
    <div className="ana-table-wrap"><table className="table"><thead><tr><th>Centre analytique</th><th className="ana-number">Quote-part</th><th className="ana-number">Montant TND</th></tr></thead><tbody>{p.repartition.map((r) => <tr key={r.id}><td data-no-i18n>{r.centreCode} · {r.centreLibelle}</td><td className="ana-number"><bdi dir="ltr">{pct(r.pourcentage)}</bdi></td><td className="ana-number"><bdi dir="ltr">{money(r.montant)}</bdi></td></tr>)}</tbody><tfoot><tr><th>Total de la pièce</th><td className="ana-number"><bdi dir="ltr">100 %</bdi></td><td className="ana-number"><bdi dir="ltr">{money(p.montant)}</bdi></td></tr></tfoot></table></div>
    {p.notes && <p className="ana-note" data-no-i18n>{p.notes}</p>}{p.motifExtourne && <div><h3 className="ana-inline-heading">Motif de l’extourne</h3><p className="ana-note" data-no-i18n>{p.motifExtourne}</p></div>}
    <div className="ana-detail-meta"><p><span>Création :</span> {date(p.creeLe)} <span data-no-i18n>{p.creePar ?? ""}</span></p>{p.valideeLe && <p><span>Validation :</span> {date(p.valideeLe)} <span data-no-i18n>{p.valideePar ?? ""}</span></p>}<p><span>Version :</span> <bdi dir="ltr">{p.version}</bdi></p></div>
    {action === "extourner" ? <FormExtourne piece={p} ctx={ctx} onPendingChange={setExtournePending} onCancel={() => setAction(null)} onDone={(nouvelId) => { onChange(); onSelect(nouvelId); }} /> : action ? <form className="ana-form" onSubmit={(e) => { e.preventDefault(); executer(); }}><Info>{action === "valider" ? "La validation fige la pièce et sa ventilation. Elle contribue alors aux résultats de la période ; toute correction ultérieure nécessite une extourne." : "Ce brouillon et sa ventilation seront supprimés. Il n’a jamais contribué aux résultats ; la source importée, le cas échéant, sera libérée."}</Info><ActionsFormulaire pending={op.pending} onClose={() => setAction(null)} label={action === "valider" ? "Confirmer la validation" : "Supprimer le brouillon"} /></form> : <div className="actions"><button className="btn" onClick={fermer}>Fermer</button><button className="btn" disabled={op.pending} onClick={source.refresh}><Icone nom="actualiser" />Actualiser la pièce</button>{p.statut === "Brouillon" && ouverte && <>{peut("analytique", "supprimer") && <button className="btn" onClick={() => setAction("supprimer")}>Supprimer le brouillon</button>}{peut("analytique", "modifier") && <><button className="btn" onClick={() => onEdit(p)}>Modifier le brouillon</button><button className="btn primaire" disabled={p.date > today() || p.dateOperation > today()} title={p.date > today() || p.dateOperation > today() ? "Une pièce future ne peut pas être validée." : undefined} onClick={() => setAction("valider")}>Valider la pièce</button></>}</>}{p.statut === "Validee" && !p.extourneDeId && !p.extourneeParId && peut("analytique", "supprimer") && <button className="btn" onClick={() => setAction("extourner")}>Créer une extourne</button>}</div>}
  </> : !source.error && <p className="ana-hint">Chargement de la pièce…</p>}</div></Modal>;
}

function FormExtourne({ piece, ctx, onCancel, onDone, onPendingChange }: { piece: Piece; ctx: Contexte; onCancel: () => void; onDone: (id: number) => void; onPendingChange: (v: boolean) => void }) {
  const periodes = ctx.periodes.filter((p) => p.statut === "Ouverte" && p.fin >= piece.date && p.debut <= today());
  const initiale = periodes.find((p) => p.debut <= today() && p.fin >= today()) ?? periodes.find((p) => p.id === piece.periodeId) ?? periodes[0];
  const [periodeId, setPeriodeId] = useState(initiale?.id ?? 0);
  const [dateExtourne, setDateExtourne] = useState(initiale && (today() < initiale.debut || today() > initiale.fin) ? initiale.debut : today());
  const [motif, setMotif] = useState("");
  const op = useOperation();
  const periode = periodes.find((p) => p.id === periodeId);
  const debutPermis = periode ? (periode.debut > piece.date ? periode.debut : piece.date) : piece.date;
  const finPermise = periode && periode.fin < today() ? periode.fin : today();
  useEffect(() => { onPendingChange(op.pending); return () => onPendingChange(false); }, [op.pending, onPendingChange]);
  return <form className="ana-form" onSubmit={(e) => { e.preventDefault(); op.run(async () => { const retour = await api.post<RetourMutation>(`/analytique/pieces/${piece.id}/extourner`, { version: piece.version, periodeId, date: dateExtourne, motif: motif.trim() }); if (op.actif()) onDone(retour.id); }); }}><div role="alert"><Erreur msg={op.error} /></div><Info>Une nouvelle pièce validée reprend exactement les montants opposés de l’original. L’original reste dans l’historique et ne peut être extourné qu’une fois.</Info><fieldset className="ana-fieldset" disabled={op.pending}><div className="form-grille"><Field label="Période de l’extourne"><select required aria-label="Période de l’extourne" value={periodeId || ""} onChange={(e) => { const id = Number(e.target.value); const p = periodes.find((v) => v.id === id); setPeriodeId(id); if (p && (dateExtourne < p.debut || dateExtourne > p.fin)) setDateExtourne(p.debut); }}><Options items={periodes} label={(p: Periode) => `${p.code} · ${p.libelle}`} /></select></Field><Field label="Date de l’extourne"><input required type="date" aria-label="Date de l’extourne" min={debutPermis} max={finPermise} value={dateExtourne} onChange={(e) => setDateExtourne(e.target.value)} /></Field><Field label="Motif de l’extourne" large><textarea required maxLength={1000} aria-label="Motif de l’extourne" value={motif} onChange={(e) => setMotif(e.target.value)} /></Field></div><div className="ana-total"><span>Montant de l’extourne</span><strong><Montant valeur={-piece.montant} /></strong></div></fieldset><ActionsFormulaire pending={op.pending} onClose={onCancel} label="Créer l’extourne validée" disabled={!periodeId || !motif.trim()} /></form>;
}

export function AnalytiqueBudgets() {
  const peut = usePeut();
  const contexte = useAnalytiqueData<Contexte>("/analytique/contexte");
  const ctx = contexte.data;
  const portee = usePortee(ctx);
  const source = useAnalytiqueData<Budget[]>(portee.requete ? `/analytique/budgets${portee.requete}` : null);
  const [edition, setEdition] = useState<{ budget: Budget | null } | null>(null);
  const [suppression, setSuppression] = useState<Budget | null>(null);
  const periode = ctx?.periodes.find((p) => p.id === Number(portee.periodeId));
  const ouvert = periode?.statut === "Ouverte";
  const charges = source.data?.filter((b) => b.nature === "Charge").reduce((s, b) => s + b.montant, 0) ?? 0;
  const produits = source.data?.filter((b) => b.nature === "Produit").reduce((s, b) => s + b.montant, 0) ?? 0;
  const fait = () => { setEdition(null); setSuppression(null); source.refresh(); };
  return <div className="analytique"><Entete titre="Budgets analytiques" description="Fixez les objectifs de charges et de produits par centre et par période, puis comparez-les aux réalisations.">{ctx && peut("analytique", "creer") && <button className="btn primaire" disabled={!ouvert || source.loading || !!source.error} onClick={() => setEdition({ budget: null })}><Icone nom="plus" />Nouveau budget</button>}</Entete><div role="alert"><Erreur msg={contexte.error ?? source.error} /></div>
    {ctx && <div className="ana-toolbar"><FiltresPortee ctx={ctx} portee={portee} /><Actualisation source={{ ...source, loading: source.loading || contexte.loading, refresh: () => { source.refresh(); contexte.refresh(); } }} /></div>}
    {periode?.statut === "Cloturee" && <Info>Cette période est clôturée. Ses budgets sont consultables et ne peuvent plus être modifiés.</Info>}
    {ctx && !portee.requete ? <ConfigurationRequise /> : source.data && ctx ? <><div className="ana-kpis"><Kpi titre="Budget de charges" valeur={<Montant valeur={charges} />} aide="Objectifs enregistrés dans le périmètre" icon="achats" /><Kpi titre="Budget de produits" valeur={<Montant valeur={produits} />} aide="Objectifs enregistrés dans le périmètre" icon="ventes" /><Kpi titre="Résultat prévu" valeur={<Montant valeur={produits - charges} />} aide="Budget de produits moins budget de charges" couleur={produits - charges < 0 ? "negative" : ""} /><Kpi titre="Lignes budgétaires" valeur={qte(source.data.length)} aide="Une ligne par centre, période et nature" icon="calendrier" /></div>{source.data.length ? <div className="ana-table-wrap"><table className="table"><thead><tr><th>Centre analytique</th><th>Dépôt</th><th>Nature</th><th className="ana-number">Budget TND</th>{ouvert && (peut("analytique", "modifier") || peut("analytique", "supprimer")) && <th>Actions</th>}</tr></thead><tbody>{source.data.map((b) => <tr key={b.id}><td><div className="ana-cell-title" data-no-i18n><strong>{b.centreCode}</strong><small>{b.centreLibelle}</small></div></td><td data-no-i18n>{nomDepot(ctx, b.depotId)}</td><td>{NATURES[b.nature]}</td><td className="ana-number"><bdi dir="ltr">{money(b.montant)}</bdi></td>{ouvert && (peut("analytique", "modifier") || peut("analytique", "supprimer")) && <td><div className="actions">{peut("analytique", "modifier") && <button className="btn petit" onClick={() => setEdition({ budget: b })}>Modifier</button>}{peut("analytique", "supprimer") && <button className="btn petit" onClick={() => setSuppression(b)}>Supprimer</button>}</div></td>}</tr>)}</tbody></table></div> : <Vide titre="Aucun budget sur cette période">Ajoutez un objectif de charges ou de produits pour chaque centre à piloter.</Vide>}<p className="ana-hint">Un budget porte sur la période entière. Les objectifs sont propres à chaque axe ; leurs totaux ne s’additionnent pas entre axes.</p></> : !contexte.error && !source.error && <Vide titre="Chargement des budgets…" />}
    {edition && ctx && <FormBudget ctx={ctx} budget={edition.budget} axeInitial={Number(portee.axeId)} periodeInitiale={Number(portee.periodeId)} depotInitial={Number(portee.depotId)} onClose={() => setEdition(null)} onDone={fait} />}
    {suppression && <SuppressionBudget budget={suppression} onClose={() => setSuppression(null)} onDone={fait} />}
  </div>;
}

function FormBudget({ budget, ctx, axeInitial, periodeInitiale, depotInitial, onClose, onDone }: { budget: Budget | null; ctx: Contexte; axeInitial: number; periodeInitiale: number; depotInitial: number; onClose: () => void; onDone: () => void }) {
  const [axeId, setAxeId] = useState(budget?.axeId ?? axeInitial);
  const [depotId, setDepotId] = useState(budget?.depotId ?? (depotInitial || ctx.depots.find((d) => d.actif)?.id || 0));
  const [periodeId, setPeriodeId] = useState(budget?.periodeId ?? periodeInitiale);
  const [centreId, setCentreId] = useState(budget?.centreId ?? 0);
  const [nature, setNature] = useState<Nature>(budget?.nature ?? "Charge");
  const [montant, setMontant] = useState(budget ? String(budget.montant) : "");
  const op = useOperation();
  const fermer = () => { if (!op.pending) onClose(); };
  return <Modal titre={budget ? "Modifier le budget analytique" : "Nouveau budget analytique"} onClose={fermer}><form className="ana-form" role="dialog" aria-modal="true" aria-label={budget ? "Modifier le budget analytique" : "Nouveau budget analytique"} onSubmit={(e) => { e.preventDefault(); op.run(async () => { const corps = { periodeId, centreId, nature, montant: Number(montant), version: budget?.version ?? 0 }; if (budget) await api.put(`/analytique/budgets/${budget.id}`, corps); else await api.post("/analytique/budgets", corps); if (op.actif()) onDone(); }); }}><div role="alert"><Erreur msg={op.error} /></div><fieldset className="ana-fieldset" disabled={op.pending}><div className="form-grille"><Field label="Axe d’analyse"><select required disabled={!!budget} aria-label="Axe du budget" value={axeId || ""} onChange={(e) => { setAxeId(Number(e.target.value)); setCentreId(0); }}><Options items={ctx.axes.filter((a) => a.actif || a.id === axeId)} /></select></Field><Field label="Dépôt"><select required disabled={!!budget} aria-label="Dépôt du budget" value={depotId || ""} onChange={(e) => { setDepotId(Number(e.target.value)); setCentreId(0); }}><Options items={ctx.depots.filter((d) => d.actif || d.id === depotId)} /></select></Field><Field label="Période analytique"><select required disabled={!!budget} aria-label="Période du budget" value={periodeId || ""} onChange={(e) => setPeriodeId(Number(e.target.value))}><Options items={ctx.periodes.filter((p) => p.statut === "Ouverte")} label={(p: Periode) => `${p.code} · ${p.libelle}`} /></select></Field><Field label="Centre analytique"><select required disabled={!!budget} aria-label="Centre du budget" value={centreId || ""} onChange={(e) => setCentreId(Number(e.target.value))}><Options items={ctx.centres.filter((c) => c.axeId === axeId && c.depotId === depotId && (c.actif || c.id === centreId))} label={(c: Centre) => `${c.code} · ${c.libelle}`} /></select></Field><Field label="Nature"><select disabled={!!budget} aria-label="Nature du budget" value={nature} onChange={(e) => setNature(e.target.value as Nature)}><option value="Charge">Charge</option><option value="Produit">Produit</option></select></Field><Field label="Montant du budget (TND)"><input required aria-label="Montant du budget" type="number" min="0" step="0.001" value={montant} onChange={(e) => setMontant(e.target.value)} /></Field></div><p className="ana-hint">Une seule ligne est autorisée par période, centre et nature. Le budget est un montant positif ou nul.</p></fieldset><ActionsFormulaire pending={op.pending} onClose={fermer} disabled={!centreId || !periodeId || !montantValide(montant, true)} /></form></Modal>;
}

function SuppressionBudget({ budget, onClose, onDone }: { budget: Budget; onClose: () => void; onDone: () => void }) {
  const op = useOperation();
  const fermer = () => { if (!op.pending) onClose(); };
  return <Modal titre="Supprimer le budget analytique" onClose={fermer}><form className="ana-form" role="dialog" aria-modal="true" aria-label="Supprimer le budget analytique" onSubmit={(e) => { e.preventDefault(); op.run(async () => { await api.del(`/analytique/budgets/${budget.id}${qs({ version: budget.version })}`); if (op.actif()) onDone(); }); }}><div role="alert"><Erreur msg={op.error} /></div><dl className="ana-facts"><div><dt>Centre analytique</dt><dd data-no-i18n>{budget.centreCode} · {budget.centreLibelle}</dd></div><div><dt>Nature</dt><dd>{NATURES[budget.nature]}</dd></div><div><dt>Budget</dt><dd><Montant valeur={budget.montant} /></dd></div></dl><p className="ana-hint">La suppression retire cet objectif budgétaire. Les pièces analytiques et leurs montants réalisés restent consultables.</p><ActionsFormulaire pending={op.pending} onClose={fermer} label="Supprimer ce budget" /></form></Modal>;
}

export function AnalytiqueRapports() {
  const contexte = useAnalytiqueData<Contexte>("/analytique/contexte");
  const ctx = contexte.data;
  const portee = usePortee(ctx);
  const source = useAnalytiqueData<Rapport>(portee.requete ? `/analytique/rapport${portee.requete}` : null);
  const [vue, setVue] = useState<"centres" | "comptes">("centres");
  const op = useOperation();
  const rapport = source.data;
  const exporter = () => op.run(async () => {
    if (!rapport || !portee.requete) return;
    const reponse = await fetch(`/api/analytique/rapport.csv${portee.requete}`, { credentials: "same-origin" });
    if (reponse.status === 401) { window.location.href = "/connexion"; throw new ApiError(401, "Session expirée"); }
    if (!reponse.ok) { let message = `Erreur ${reponse.status}`; try { const detail = await reponse.json(); message = detail.message ?? detail.title ?? message; } catch { /* Une réponse vide garde le statut HTTP. */ } throw new ApiError(reponse.status, message); }
    const fichier = await reponse.blob();
    if (!op.actif()) return;
    const url = URL.createObjectURL(fichier);
    const lien = document.createElement("a"); lien.href = url; lien.download = `rapport-analytique-${rapport.axe.code}-${rapport.periode.code}.csv`.replace(/[\\/:*?"<>|]/g, "-"); document.body.appendChild(lien); lien.click(); lien.remove(); window.setTimeout(() => URL.revokeObjectURL(url), 1000);
  });
  const ecartClasse = (v: number) => v > 0 ? "ana-positive" : v < 0 ? "ana-negative" : "";
  return <div className="analytique"><Entete titre="Rapports analytiques" description="Comparez les réalisations validées aux budgets, par centre et par compte, sur un axe et une période explicites."><button className="btn primaire" onClick={exporter} disabled={!rapport || source.loading || !!source.error || op.pending}><Icone nom="envoi" />{op.pending ? "Export en cours…" : "Exporter en CSV"}</button></Entete><div role="alert"><Erreur msg={contexte.error ?? source.error ?? op.error} /></div>
    {ctx && <div className="ana-toolbar"><FiltresPortee ctx={ctx} portee={portee} /><Actualisation source={{ ...source, loading: source.loading || contexte.loading, refresh: () => { source.refresh(); contexte.refresh(); } }} /></div>}
    {ctx && !portee.requete ? <ConfigurationRequise /> : rapport && ctx ? <><div className="ana-scope"><b data-no-i18n>{rapport.axe.code} · {rapport.axe.libelle}</b><span>·</span><span>{date(rapport.periode.debut)} — {date(rapport.periode.fin)}</span><BadgePeriode statut={rapport.periode.statut} /><span>·</span><span>{qte(rapport.nbPiecesValidees)} pièce(s) validée(s)</span></div>
      <div className="ana-kpis"><Kpi titre="Charges réalisées" valeur={<Montant valeur={rapport.synthese.charges} />} aide="Pièces validées, extournes incluses" icon="achats" /><Kpi titre="Produits réalisés" valeur={<Montant valeur={rapport.synthese.produits} />} aide="Pièces validées, extournes incluses" icon="ventes" /><Kpi titre="Résultat analytique" valeur={<Montant valeur={rapport.synthese.resultat} />} aide="Produits réalisés moins charges réalisées" couleur={rapport.synthese.resultat < 0 ? "negative" : "positive"} /><Kpi titre="Écart au résultat prévu" valeur={<Montant valeur={rapport.synthese.ecartResultat} />} aide="Un écart positif est favorable" couleur={rapport.synthese.ecartResultat < 0 ? "negative" : "positive"} /></div>
      {rapport.nbBrouillons > 0 && <Info>{qte(rapport.nbBrouillons)} pièce(s) en brouillon sont exclues de ce rapport.</Info>}
      <section className="carte ana-panel"><div className="ana-tabs" role="tablist" aria-label="Vues du rapport analytique"><button role="tab" aria-selected={vue === "centres"} onClick={() => setVue("centres")}>Résultats par centre</button><button role="tab" aria-selected={vue === "comptes"} onClick={() => setVue("comptes")}>Réalisations par compte</button></div>
      {vue === "centres" ? rapport.centres.length ? <div className="ana-table-wrap"><table className="table"><thead><tr><th>Centre analytique</th><th>Dépôt</th><th className="ana-number">Charges</th><th className="ana-number">Budget charges</th><th className="ana-number">Écart charges</th><th className="ana-number">Produits</th><th className="ana-number">Budget produits</th><th className="ana-number">Écart produits</th><th className="ana-number">Résultat</th><th className="ana-number">Écart résultat</th></tr></thead><tbody>{rapport.centres.map((c) => <tr key={c.centreId}><td><div className="ana-cell-title" data-no-i18n><strong>{c.centreCode}</strong><small>{c.centreLibelle}</small></div></td><td data-no-i18n>{nomDepot(ctx, c.depotId)}</td><td className="ana-number"><bdi dir="ltr">{money(c.charges)}</bdi></td><td className="ana-number"><bdi dir="ltr">{money(c.budgetCharges)}</bdi></td><td className={`ana-number ${ecartClasse(c.ecartCharges)}`}><bdi dir="ltr">{money(c.ecartCharges)}</bdi></td><td className="ana-number"><bdi dir="ltr">{money(c.produits)}</bdi></td><td className="ana-number"><bdi dir="ltr">{money(c.budgetProduits)}</bdi></td><td className={`ana-number ${ecartClasse(c.ecartProduits)}`}><bdi dir="ltr">{money(c.ecartProduits)}</bdi></td><td className="ana-number"><strong><bdi dir="ltr">{money(c.resultat)}</bdi></strong></td><td className={`ana-number ${ecartClasse(c.ecartResultat)}`}><bdi dir="ltr">{money(c.ecartResultat)}</bdi></td></tr>)}</tbody><tfoot><tr><th colSpan={2}>Total du périmètre</th>{[rapport.synthese.charges, rapport.synthese.budgetCharges, rapport.synthese.ecartCharges, rapport.synthese.produits, rapport.synthese.budgetProduits, rapport.synthese.ecartProduits, rapport.synthese.resultat, rapport.synthese.ecartResultat].map((v, i) => <td key={i} className="ana-number"><bdi dir="ltr">{money(v)}</bdi></td>)}</tr></tfoot></table></div> : <Vide titre="Aucun centre dans ce périmètre">Créez vos centres et renseignez leurs pièces ou budgets pour établir l’analyse.</Vide> : rapport.comptes.length ? <div className="ana-table-wrap"><table className="table"><thead><tr><th>Compte</th><th>Libellé</th><th>Nature</th><th className="ana-number">Montant réalisé TND</th></tr></thead><tbody>{rapport.comptes.map((c) => <tr key={`${c.compteCode}-${c.nature}`}><td data-no-i18n>{c.compteCode}</td><td data-no-i18n>{c.compteLibelle}</td><td>{NATURES[c.nature]}</td><td className="ana-number"><bdi dir="ltr">{money(c.montant)}</bdi></td></tr>)}</tbody></table></div> : <Vide titre="Aucune réalisation par compte">Seules les pièces validées alimentent cette vue.</Vide>}
      <p className="ana-hint">Tous les montants sont exprimés en TND à trois décimales. Écart de charges = budget − réalisé ; écart de produits = réalisé − budget. Un écart positif est favorable. Les budgets non renseignés sont présentés à zéro.</p><p className="ana-hint">Le CSV exporte toutes les lignes par centre du périmètre sélectionné. Il inclut les extournes et exclut les brouillons.</p></section>
    </> : !contexte.error && !source.error && <Vide titre="Chargement du rapport…" />}
  </div>;
}
