import { useEffect, useState } from "react";
import { useParams } from "react-router-dom";
import { api } from "../api";
import { PERIODICITES_LOC, UNITES_LOC, date, money, qte } from "../format";
import "./print.css";

export default function PrintContrat() {
  const { id } = useParams();
  const [x, setX] = useState<any>(null);
  const [soc, setSoc] = useState<any>(null);
  const [tva, setTva] = useState<any[]>([]);
  useEffect(() => {
    Promise.all([api.get(`/locations/${id}`), api.get("/param/societe"), api.get("/param/listes")]).then(([c, s, l]) => {
      setX(c.contrat); setSoc(s); setTva(l.tva);
      document.title = `Contrat de location ${c.contrat.numero ?? "brouillon"}`;
    });
  }, [id]);
  if (!x || !soc) return <div className="print-chargement">Chargement…</div>;
  const taux = (t: number | null) => tva.find((v) => v.id === t)?.taux ?? 0;
  return (
    <div className="print-page facture">
      <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer / PDF</button></div>
      {x.statut === "Brouillon" && <div className="filigrane">BROUILLON</div>}
      <header>
        <div className="emetteur">
          {soc.logoBase64 && <img src={soc.logoBase64} alt="" className="logo" />}
          <div className="nom">{soc.raisonSociale}</div>
          <div>{soc.adresse}</div>
          <div>{soc.codePostal} {soc.ville}</div>
          <div>{soc.telephone && `Tél. ${soc.telephone}`} {soc.email}</div>
          <div>MF : {soc.matriculeFiscal}</div>
        </div>
        <div className="titre-doc">
          <h1>CONTRAT DE LOCATION</h1>
          <table><tbody>
            <tr><td>N°</td><td><b>{x.numero ?? `Brouillon #${x.id}`}</b></td></tr>
            <tr><td>Date</td><td>{date(x.date)}</td></tr>
            {x.reference && <tr><td>Référence</td><td>{x.reference}</td></tr>}
          </tbody></table>
        </div>
      </header>
      <section className="client">
        <div className="lib">Locataire</div>
        <div className="nom">{x.tier.nom}</div>
        <div>{x.tier.adresse}</div>
        {x.tier.matriculeFiscal && <div>MF : {x.tier.matriculeFiscal}</div>}
        <div>Code client : {x.tier.code}</div>
      </section>
      <p>
        Période de location : du <b>{date(x.dateDebut)}</b> {x.dateFin ? <>au <b>{date(x.dateFin)}</b></> : "pour une durée indéterminée"} ·
        facturation {PERIODICITES_LOC[x.periodicite].toLowerCase()}{x.adresseChantier && <> · lieu d'utilisation : <b>{x.adresseChantier}</b></>}
      </p>
      <table className="lignes">
        <thead><tr><th>Code</th><th>Désignation</th><th>Qté</th><th>Tarif HT</th><th>Unité</th><th>Rem.%</th><th>TVA</th></tr></thead>
        <tbody>
          {x.lignes.map((l: any) => (
            <tr key={l.id}>
              <td>{l.codeArticle}</td>
              <td className="pre">{l.designation}{l.nonRecuperable && <b> (non récupérable — vendu)</b>}{l.numerosSerie && <div className="trace-doc">N° série : {l.numerosSerie}</div>}</td>
              <td className="n">{qte(l.quantite)}</td><td className="n">{money(l.prixUnitaireHt)}</td>
              <td>{l.nonRecuperable ? "unité" : UNITES_LOC[l.unite].toLowerCase()}</td><td className="n">{l.remisePct || ""}</td><td className="n">{taux(l.tauxTvaId)} %</td>
            </tr>
          ))}
        </tbody>
      </table>
      <div className="bas">
        <div className="gauche">
          {x.caution > 0 && <p>Caution (dépôt de garantie) : <b>{money(x.caution)} {soc.devise}</b>{x.cautionMode && ` — ${x.cautionMode}`}{x.cautionRecueLe && `, reçue le ${date(x.cautionRecueLe)}`}</p>}
          {x.remisePct > 0 && <p>Remise globale : {x.remisePct} %</p>}
          <p className="aide">La location est facturée sur la durée réelle de mise à disposition, du jour de sortie du matériel au jour de son retour, selon les tarifs ci-dessus.</p>
        </div>
      </div>
      {x.conditions && <div className="conditions pre" style={{ fontSize: "8.5pt", marginTop: 8 }}>{x.conditions}</div>}
      <div className="signatures">
        <div>Le loueur</div>
        <div>Le locataire (lu et approuvé)</div>
      </div>
      <footer>{soc.piedDePage && <div>{soc.piedDePage}</div>}</footer>
    </div>
  );
}
