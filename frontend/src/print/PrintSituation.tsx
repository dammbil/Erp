import { useEffect, useState } from "react";
import { useParams } from "react-router-dom";
import { api } from "../api";
import { date, money, qte } from "../format";
import "./print.css";

/** Décompte d'une situation de travaux : détail par poste (précédent, cumul, mois) et récapitulatif financier. */
export default function PrintSituation() {
  const { chantierId, id } = useParams();
  const [d, setD] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { api.get(`/btp/chantiers/${chantierId}/situations/${id}/decompte`).then(setD).catch((e) => setErr(e.message)); }, [chantierId, id]);
  if (err) return <div className="print-page"><p>{err}</p></div>;
  if (!d) return <div className="print-page"><p>Chargement…</p></div>;
  const s = d.situation, c = d.chantier, soc = d.societe ?? {};
  const lignes = d.postes.filter((p: any) => p.quantiteCumulee || p.quantitePrecedente);
  return (
    <div className="print-page">
      <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer / PDF</button></div>
      <header className="print-entete" style={{ display: "flex", justifyContent: "space-between", gap: 24 }}>
        <div><b data-no-i18n>{soc.raisonSociale}</b><br /><span data-no-i18n>{soc.adresse}</span><br />{soc.matriculeFiscal && <span data-no-i18n>{`MF : ${soc.matriculeFiscal}`}</span>}</div>
        <div style={{ textAlign: "end" }}><b>{`SITUATION DE TRAVAUX N° ${s.numero}`}</b><br />{`Travaux arrêtés au ${date(s.au)}`}<br />{`Établie le ${date(s.date)}`}
          {s.statut !== "Validee" && <><br /><b>{s.statut === "Brouillon" ? "PROJET — non validé" : "ANNULÉE"}</b></>}
          {d.facture?.numero && <><br />{`Facture ${d.facture.numero}`}</>}</div>
      </header>
      <p><b>Chantier :</b> <span data-no-i18n>{`${c.numero} — ${c.libelle}`}</span><br /><b>Maître d'ouvrage :</b> <span data-no-i18n>{c.clientNom}</span>
        {c.adresse && <><br /><b>Adresse :</b> <span data-no-i18n>{c.adresse}</span></>}<br /><b>Montant du marché HT :</b> {money(c.montantMarcheHt)}</p>
      <table className="print-table">
        <thead><tr><th>N°</th><th>Désignation</th><th>U</th><th className="num">Qté marché</th><th className="num">P.U. HT</th><th className="num">Qté précédente</th><th className="num">Qté cumulée</th><th className="num">Montant cumulé HT</th><th className="num">Montant du mois HT</th></tr></thead>
        <tbody>{lignes.map((p: any) => <tr key={p.numero}><td data-no-i18n>{p.numero}</td><td data-no-i18n>{p.designation}</td><td data-no-i18n>{p.unite}</td><td className="num">{qte(p.quantiteMarche)}</td>
          <td className="num">{money(p.prixUnitaireHt)}</td><td className="num">{qte(p.quantitePrecedente)}</td><td className="num">{qte(p.quantiteCumulee)}</td><td className="num">{money(p.montantCumuleHt)}</td><td className="num">{money(p.montantMoisHt)}</td></tr>)}</tbody>
      </table>
      <table className="print-table" style={{ width: "55%", marginInlineStart: "auto", marginTop: 16 }}>
        <tbody>
          <tr><td>Montant cumulé des travaux HT</td><td className="num">{money(s.cumulHt)}</td></tr>
          <tr><td>À déduire : situations précédentes</td><td className="num">{`− ${money(s.precedentHt)}`}</td></tr>
          <tr><th>Travaux de la période HT</th><th className="num">{money(s.travauxHt)}</th></tr>
          {s.revisionHt !== 0 && s.revisionHt != null && <tr><td>{`Révision des prix (K = ${Number(s.coefficientRevision).toFixed(4)}${s.revisionProvisoire ? ", provisoire" : ""})`}</td><td className="num">{money(s.revisionHt)}</td></tr>}
          {s.remboursementAvanceHt !== 0 && <tr><td>{`Remboursement de l'avance (${money(d.cumulAvanceRemboursee)} sur ${money(d.avanceHt)})`}</td><td className="num">{`− ${money(s.remboursementAvanceHt)}`}</td></tr>}
          {s.penalitesHt !== 0 && <tr><td>Pénalités de retard</td><td className="num">{`− ${money(s.penalitesHt)}`}</td></tr>}
          <tr><td>Net HT</td><td className="num">{money(s.netHt)}</td></tr>
          <tr><td>{`TVA ${s.tauxTva} %`}</td><td className="num">{money(s.tvaMontant)}</td></tr>
          <tr><th>Montant TTC</th><th className="num">{money(s.ttc)}</th></tr>
          {s.retenueGarantie !== 0 && <tr><td>{`Retenue de garantie ${s.retenueGarantiePct} % (cumul ${money(d.cumulRetenues)})`}</td><td className="num">{`− ${money(s.retenueGarantie)}`}</td></tr>}
          <tr><th>NET À PAYER</th><th className="num">{money(s.netAPayer)}</th></tr>
        </tbody>
      </table>
      <p>{`Arrêté le présent décompte à la somme de : ${d.montantLettres}.`}</p>
      {s.notes && <p data-no-i18n>{s.notes}</p>}
      <div style={{ display: "flex", justifyContent: "space-between", marginTop: 48 }}>
        <div><b>L'entreprise</b><br />Cachet et signature</div><div style={{ textAlign: "end" }}><b>Le maître d'ouvrage</b><br />Vu et accepté</div>
      </div>
    </div>
  );
}
