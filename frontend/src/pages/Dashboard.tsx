import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import { usePeut } from "../App";
import Icone from "../components/Icone";
import { date, money, today } from "../format";
import { locale } from "../i18n";
import { Erreur, useLoad } from "../ui";
import "../dashboard.css";

type Mois = { mois: string; ht: number };
type Facture = { id: number; numero: string; tier: string; dateEcheance: string | null; reste: number };
type DonneesDashboard = {
  caMois: number; caAnnee: number; encoursClients: number; facturesEchues: number; montantEchu: number;
  traitesAEcheance: number; brouillons: number; devisEnCours: number; lotsAExpirer: number;
  dettesFournisseurs: number; receptionsAFacturer: number; commandesEnAttente: number;
  caParMois: Mois[]; impayees: Facture[];
};

function Fleche() {
  return <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d="M5 12h14m-5-5 5 5-5 5" /></svg>;
}

function Metric({ label, valeur, precision, icone, accent = "teal" }: { label: string; valeur: string; precision: ReactNode; icone: string; accent?: string }) {
  return <article className={`dash-metric dash-${accent}`}>
    <div className="dash-metric-top"><span>{label}</span><span className="dash-icon"><Icone nom={icone} /></span></div>
    <strong className="dash-metric-value" data-no-i18n>{valeur}</strong>
    <div className="dash-metric-note">{precision}</div>
  </article>;
}

function lienOuTexte(to: string, autorise: boolean, className: string, children: ReactNode) {
  return autorise ? <Link to={to} className={className}>{children}</Link> : <div className={className}>{children}</div>;
}

function libelleMois(mois: string, court = false) {
  const iso = /^(\d{4})-(\d{2})(?:-\d{2}.*)?$/.exec(mois);
  if (iso && Number(iso[2]) >= 1 && Number(iso[2]) <= 12) {
    return new Date(Number(iso[1]), Number(iso[2]) - 1, 1).toLocaleDateString(locale, { month: court ? "short" : "long", ...(court ? {} : { year: "numeric" as const }) });
  }
  return court && mois.length > 8 ? mois.slice(0, 6) : mois;
}

/** Le même axe représente les CA positifs et négatifs, sans transformer les avoirs en ventes. */
function GraphiqueCA({ mois }: { mois: Mois[] }) {
  if (!mois.length) return <div className="dash-empty"><span className="dash-empty-icon"><Icone nom="analyse" /></span><strong>Aucune donnée sur cette période</strong><p>Le chiffre d'affaires apparaîtra après vos premières opérations.</p></div>;
  const valeurs = mois.map((m) => Number.isFinite(m.ht) ? m.ht : 0);
  const maximum = Math.max(0, ...valeurs);
  const minimum = Math.min(0, ...valeurs);
  const arrondir = (n: number) => {
    if (!n) return 0;
    const unite = 10 ** Math.floor(Math.log10(n));
    return Math.ceil(n / unite) * unite;
  };
  const haut = arrondir(maximum) || (minimum === 0 ? 1 : 0);
  const bas = -arrondir(-minimum);
  const w = 760, h = 240, gauche = 62, droite = 15, sommet = 14, pied = 34;
  const zone = h - sommet - pied;
  const y = (v: number) => sommet + ((haut - v) / (haut - bas)) * zone;
  const zero = y(0);
  const pas = (w - gauche - droite) / mois.length;
  const largeur = Math.min(30, pas * .52);
  const graduations = Array.from({ length: 5 }, (_, i) => haut - (haut - bas) * i / 4);
  const abrege = (v: number) => new Intl.NumberFormat(locale, { notation: Math.abs(v) >= 10000 ? "compact" : "standard", maximumFractionDigits: Math.abs(v) < 10 ? 2 : 0 }).format(v);

  return <>
    <figure className="dash-chart">
      <div className="dash-chart-scroll">
        <svg viewBox={`0 0 ${w} ${h}`} role="img" aria-labelledby="dash-chart-title dash-chart-description">
          <title id="dash-chart-title">Chiffre d'affaires HT par mois</title>
          <desc id="dash-chart-description">Les barres représentent les montants mensuels. Les montants négatifs figurent sous la ligne zéro. Les valeurs détaillées sont disponibles sous le graphique.</desc>
          {graduations.map((v, i) => <g key={i}><line x1={gauche} x2={w - droite} y1={y(v)} y2={y(v)} className="dash-chart-grid" /><text x={gauche - 12} y={y(v) + 4} textAnchor="end" className="dash-chart-tick" data-no-i18n>{abrege(v)}</text></g>)}
          <line x1={gauche} x2={w - droite} y1={zero} y2={zero} className="dash-chart-zero" />
          {mois.map((m, i) => {
            const valeur = valeurs[i];
            const x = gauche + pas * (i + .5);
            return <g key={`${m.mois}-${i}`}>
              <rect x={x - largeur / 2} y={valeur < 0 ? zero : y(valeur)} width={largeur} height={Math.abs(y(valeur) - zero)} rx="4" className={`dash-chart-bar${valeur < 0 ? " negative" : ""}`} tabIndex={0} aria-label={`${libelleMois(m.mois)} : ${money(valeur)}`}>
                <title>{libelleMois(m.mois)} : {money(valeur)}</title>
              </rect>
              <text x={x} y={h - 10} textAnchor="middle" className="dash-chart-tick" data-no-i18n>{libelleMois(m.mois, true)}</text>
            </g>;
          })}
        </svg>
      </div>
      <figcaption><span className="dash-legend-dot" /> Chiffre d'affaires HT{minimum < 0 && <><span className="dash-legend-dot negative" /> Montants négatifs</>}</figcaption>
    </figure>
    <details className="dash-chart-data"><summary>Afficher les données du graphique</summary><div className="dash-table-scroll"><table className="table"><thead><tr><th>Mois</th><th className="num">CA HT</th></tr></thead><tbody>{mois.map((m, i) => <tr key={`${m.mois}-${i}`}><td data-no-i18n>{libelleMois(m.mois)}</td><td className="num" data-no-i18n>{money(valeurs[i])}</td></tr>)}</tbody></table></div></details>
  </>;
}

export default function Dashboard() {
  const { data: d, error, loading, reload } = useLoad<DonneesDashboard>("/dashboard");
  const peut = usePeut();
  const echeanceDuJour = today();
  const mois = d?.caParMois ?? [];
  const impayees = d?.impayees ?? [];
  const alertes = d ? [
    { titre: "Factures échues", texte: peut("factures") ? "Consulter toutes les factures" : "Échéances dépassées", valeur: d.facturesEchues, icone: "ventes", to: "/documents/factures", module: "factures", couleur: "rose" },
    { titre: "Lots à expirer", texte: "Dans les 30 prochains jours", valeur: d.lotsAExpirer, icone: "stock", to: "/stock/expirations", module: "stock", couleur: "amber" },
    { titre: "Réceptions à facturer", texte: "Achats à régulariser", valeur: d.receptionsAFacturer, icone: "achats", to: "/achats/a-facturer", module: "factures-fournisseurs", couleur: "blue" },
  ] : [];

  return <div className="dashboard" aria-busy={loading}>
    <div className="dash-header">
      <div><span className="dash-eyebrow">Vue d'ensemble</span><h1>Tableau de bord</h1><p>Vos indicateurs essentiels et les actions à suivre.</p></div>
      <div className="actions dash-header-actions">
        <button className="btn dash-refresh" type="button" onClick={reload} disabled={loading} aria-label="Actualiser le tableau de bord" title="Actualiser le tableau de bord"><svg className={loading ? "dash-spin" : ""} width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d="M20 7v5h-5M4 17v-5h5M6.1 6.1A8 8 0 0 1 19.6 10M4.4 14A8 8 0 0 0 17.9 17.9" /></svg></button>
        {peut("reglements", "creer") && <Link className="btn dm-reglements-creer" to="/reglements/nouveau">+ Règlement</Link>}
        {peut("devis", "creer") && <Link className="btn dm-devis-creer" to="/documents/devis/nouveau">+ Devis</Link>}
        {peut("factures", "creer") && <Link className="btn primaire dm-factures-creer" to="/documents/factures/nouveau">+ Nouvelle facture</Link>}
      </div>
    </div>

    {error && <div role="alert"><Erreur msg={error} />{!d && <button className="btn" type="button" onClick={reload} disabled={loading}>Réessayer</button>}</div>}
    {!d && !error && <div role="status" className="dash-loading"><span>Chargement du tableau de bord…</span><div className="dash-metrics">{[0, 1, 2, 3].map((i) => <div key={i} className="dash-skeleton" />)}</div><div className="dash-skeleton dash-skeleton-chart" /></div>}

    {d && <>
      <section className="dash-metrics" aria-label="Indicateurs principaux">
        <Metric label="CA HT du mois" valeur={money(d.caMois)} precision="Mois en cours" icone="analyse" />
        <Metric label="CA HT de l'année" valeur={money(d.caAnnee)} precision="Cumul de l'année" icone="ventes" accent="blue" />
        <Metric label="Encours clients TTC" valeur={money(d.encoursClients)} precision="Montants restant à encaisser" icone="encaissements" accent="violet" />
        <Metric label="Montant échu" valeur={money(d.montantEchu)} precision={<><span data-no-i18n>{d.facturesEchues}</span> facture(s) échue(s)</>} icone="traite" accent="rose" />
      </section>

      <div className="dash-main-grid">
        <section className="dash-panel dash-revenue">
          <div className="dash-panel-heading"><div><h2>Évolution du chiffre d'affaires</h2><p>Historique mensuel · hors taxes</p></div><span className="dash-period"><span data-no-i18n>{mois.length}</span> mois</span></div>
          <GraphiqueCA mois={mois} />
        </section>
        <section className="dash-panel dash-watch">
          <div className="dash-panel-heading"><div><h2>À surveiller</h2><p>Les points de suivi de votre activité.</p></div></div>
          <div className="dash-watch-list">{alertes.map((a) => <div key={a.titre}>{lienOuTexte(a.to, peut(a.module), `dash-watch-item dash-${a.couleur}`, <><span className="dash-icon"><Icone nom={a.icone} /></span><span className="dash-watch-copy"><strong>{a.titre}</strong><small>{a.texte}</small></span><span className={`dash-watch-count${a.valeur > 0 ? " attention" : ""}`} data-no-i18n>{a.valeur}</span>{peut(a.module) && <Fleche />}</>)}</div>)}</div>
          {peut("stock") && <Link to="/stock/etat?alerte=sousMin" className="dash-stock-link"><Icone nom="stock" /><span>Consulter les alertes de stock</span><Fleche /></Link>}
        </section>
      </div>

      <section className="dash-operations" aria-label="Suivi des opérations">
        {lienOuTexte("/traites", peut("reglements"), "dash-operation", <><span className="dash-operation-label">Traites à échoir (30 j)</span><strong data-no-i18n>{money(d.traitesAEcheance)}</strong><span className="dash-operation-note">Prochaines échéances</span></>)}
        {lienOuTexte("/achats/dettes", peut("paiements-fournisseurs"), "dash-operation", <><span className="dash-operation-label">Dettes fournisseurs</span><strong data-no-i18n>{money(d.dettesFournisseurs)}</strong><span className="dash-operation-note">Solde à régler</span></>)}
        <div className="dash-operation"><span className="dash-operation-label">Brouillons / devis en cours</span><strong data-no-i18n>{d.brouillons} <span className="dash-operation-separator">/</span> {d.devisEnCours}</strong><span className="dash-operation-note">Documents à finaliser</span></div>
        {lienOuTexte("/achats/commandes?statut=Valide", peut("commandes-fournisseurs"), "dash-operation", <><span className="dash-operation-label">Commandes fournisseurs</span><strong data-no-i18n>{d.commandesEnAttente}</strong><span className="dash-operation-note">En attente</span></>)}
      </section>

      <section className="dash-panel dash-invoices">
        <div className="dash-panel-heading"><div><h2>Factures à encaisser <span className="dash-count" data-no-i18n>{impayees.length}</span></h2><p>Gardez une vue claire sur les règlements attendus.</p></div>{peut("factures") && <Link className="dash-text-link" to="/documents/factures">Toutes les factures <Fleche /></Link>}</div>
        <div className="dash-table-scroll"><table className="table dash-invoice-table">
          <thead><tr><th>Facture</th><th>Client</th><th>Échéance</th><th>Situation</th><th className="num">Reste à encaisser</th></tr></thead>
          <tbody>{impayees.map((f) => {
            const echue = !!f.dateEcheance && f.dateEcheance.slice(0, 10) < echeanceDuJour;
            return <tr key={f.id}><td>{peut("factures") ? <Link className="dash-invoice-number" to={`/documents/voir/${f.id}`} data-no-i18n>{f.numero}</Link> : <span data-no-i18n>{f.numero}</span>}</td><td><span className="dash-client"><span className="dash-client-avatar" aria-hidden="true" data-no-i18n>{f.tier?.trim().slice(0, 1).toUpperCase() || "—"}</span><span data-no-i18n>{f.tier}</span></span></td><td data-no-i18n>{date(f.dateEcheance) || "—"}</td><td><span className={`dash-status ${echue ? "late" : "pending"}`}>{echue ? "Échue" : "En attente"}</span></td><td className={`num${echue ? " dash-amount-late" : ""}`} data-no-i18n>{money(f.reste)}</td></tr>;
          })}{impayees.length === 0 && <tr><td colSpan={5}><div className="dash-empty dash-empty-invoices"><span className="dash-empty-icon"><Icone nom="efacture" /></span><strong>Aucune facture en attente.</strong><p>Vos factures à encaisser apparaîtront ici.</p></div></td></tr>}</tbody>
        </table></div>
      </section>
    </>}
  </div>;
}
