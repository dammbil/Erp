import { useEffect, useState } from "react";
import { useParams } from "react-router-dom";
import { api } from "../api";
import { date, money } from "../format";
import "./print.css";

/** Certificat de retenue d'impôt à la source (deux exemplaires sur une page A4 : bénéficiaire / archives). */
export default function PrintCertificat() {
  const { id } = useParams();
  const [d, setD] = useState<any>(null);
  const [soc, setSoc] = useState<any>(null);
  useEffect(() => {
    Promise.all([api.get(`/achats/certificats/${id}`), api.get("/param/societe")]).then(([c, s]) => {
      setD(c); setSoc(s);
      document.title = `Certificat ${c.certificat.numero}`;
      setTimeout(() => window.print(), 400);
    });
  }, [id]);
  if (!d || !soc) return <div className="print-chargement">Chargement…</div>;
  const c = d.certificat;
  const exemplaire = (lib: string) => (
    <div className="certificat">
      {c.annule && <div className="filigrane">ANNULÉ</div>}
      <div className="c-entete">
        <div><b>{soc.raisonSociale}</b><br />{soc.adresse} {soc.codePostal} {soc.ville}<br />Matricule fiscal : <b>{soc.matriculeFiscal}</b></div>
        <div className="c-titre">CERTIFICAT DE RETENUE<br />D'IMPÔT À LA SOURCE<small>N° {c.numero} — {lib}</small></div>
      </div>
      <div className="c-bloc">
        <div className="c-lib">A. Personne ou organisme payeur</div>
        <div>{soc.raisonSociale} — MF {soc.matriculeFiscal}</div>
      </div>
      <div className="c-bloc">
        <div className="c-lib">B. Bénéficiaire</div>
        <div><b>{c.beneficiaireNom}</b> — Identifiant : <b>{c.beneficiaireIdentifiant}</b><br />{c.beneficiaireAdresse}</div>
      </div>
      <table className="c-table">
        <thead><tr><th>Nature des montants payés</th><th>Factures</th><th>Montant brut</th><th>Base</th><th>Taux</th><th>Retenue</th><th>Net servi</th></tr></thead>
        <tbody>
          {c.lignes.map((l: any) => (
            <tr key={l.id}><td>{l.nature}</td><td>{l.factures}</td><td className="n">{money(l.montantBrut)}</td><td className="n">{money(l.base)}</td>
              <td className="n">{l.taux} %</td><td className="n">{money(l.montantRetenue)}</td><td className="n">{money(l.montantBrut - l.montantRetenue)}</td></tr>
          ))}
        </tbody>
        <tfoot><tr><td colSpan={2}>Total</td><td className="n">{money(c.montantBrut)}</td><td></td><td></td><td className="n">{money(c.montantRetenue)}</td><td className="n">{money(c.montantNet)}</td></tr></tfoot>
      </table>
      <p>Arrêté le présent certificat à la somme de <b>{d.montantEnLettres}</b> au titre de la retenue à la source.</p>
      {d.paiement && <p className="c-petit">Paiement {d.paiement.numero} du {date(d.paiement.date)} — {d.paiement.mode}{d.paiement.reference ? ` n° ${d.paiement.reference}` : ""}</p>}
      <div className="c-sign"><div>Fait à {soc.ville || "……"}, le {date(c.date)}</div><div>Cachet et signature du payeur</div></div>
    </div>
  );
  return (
    <div className="print-page">
      <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer / PDF</button></div>
      {exemplaire("Exemplaire bénéficiaire")}
      <div className="c-coupe">✂ - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - - -</div>
      {exemplaire("Exemplaire payeur")}
    </div>
  );
}
