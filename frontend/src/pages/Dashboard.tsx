import { Link } from "react-router-dom";
import { date, money } from "../format";
import { Erreur, PageHeader, useLoad } from "../ui";

export default function Dashboard() {
  const { data: d, error } = useLoad("/dashboard");
  const max = Math.max(1, ...(d?.caParMois ?? []).map((m: any) => Math.abs(m.ht)));
  return (
    <>
      <PageHeader titre="Tableau de bord">
        <Link className="btn primaire dm-factures-creer" to="/documents/factures/nouveau">+ Facture</Link>
        <Link className="btn dm-devis-creer" to="/documents/devis/nouveau">+ Devis</Link>
        <Link className="btn dm-reglements-creer" to="/reglements/nouveau">+ Règlement</Link>
      </PageHeader>
      <Erreur msg={error} />
      {d && (
        <>
          <div className="kpis">
            <div className="kpi"><span>CA HT du mois</span><b>{money(d.caMois)}</b></div>
            <div className="kpi"><span>CA HT de l'année</span><b>{money(d.caAnnee)}</b></div>
            <div className="kpi"><span>Encours clients TTC</span><b>{money(d.encoursClients)}</b></div>
            <div className="kpi alerte-kpi"><span>Échu ({d.facturesEchues} facture·s)</span><b>{money(d.montantEchu)}</b></div>
            <div className="kpi"><span>Traites à échoir (30 j)</span><b>{money(d.traitesAEcheance)}</b></div>
            <div className="kpi"><span>Brouillons / devis en cours</span><b>{d.brouillons} / {d.devisEnCours}</b></div>
            <Link to="/stock/expirations" className={`kpi ${d.lotsAExpirer ? "alerte-kpi" : ""}`}><span>Lots à expirer (30 j)</span><b>{d.lotsAExpirer}</b></Link>
            <Link to="/achats/dettes" className="kpi"><span>Dettes fournisseurs</span><b>{money(d.dettesFournisseurs)}</b></Link>
            <Link to="/achats/a-facturer" className={`kpi ${d.receptionsAFacturer ? "alerte-kpi" : ""}`}><span>Réceptions à facturer</span><b>{d.receptionsAFacturer}</b></Link>
            <Link to="/achats/commandes?statut=Valide" className="kpi"><span>Commandes fournisseurs en attente</span><b>{d.commandesEnAttente}</b></Link>
            <Link to="/stock/etat?alerte=sousMin" className="kpi"><span>Stock</span><b>Alertes min/max →</b></Link>
          </div>
          <div className="grille2">
            <section className="carte">
              <h2>Chiffre d'affaires HT — 12 mois</h2>
              <div className="barres">
                {d.caParMois.map((m: any) => (
                  <div key={m.mois} className="barre" title={`${m.mois} : ${money(m.ht)}`}>
                    <div style={{ height: `${(Math.abs(m.ht) / max) * 100}%` }} />
                    <span>{m.mois.slice(0, 2)}</span>
                  </div>
                ))}
              </div>
            </section>
            <section className="carte">
              <h2>Factures à encaisser</h2>
              <table className="table">
                <thead><tr><th>N°</th><th>Client</th><th>Échéance</th><th className="num">Reste</th></tr></thead>
                <tbody>
                  {d.impayees.map((f: any) => (
                    <tr key={f.id}>
                      <td><Link to={`/documents/voir/${f.id}`}>{f.numero}</Link></td>
                      <td>{f.tier}</td>
                      <td className={f.dateEcheance < new Date().toISOString().slice(0, 10) ? "rouge" : ""}>{date(f.dateEcheance)}</td>
                      <td className="num">{money(f.reste)}</td>
                    </tr>
                  ))}
                  {d.impayees.length === 0 && <tr><td colSpan={4} className="vide">Aucune facture en attente.</td></tr>}
                </tbody>
              </table>
            </section>
          </div>
        </>
      )}
    </>
  );
}
