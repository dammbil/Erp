import { useEffect, useState } from "react";
import { useParams } from "react-router-dom";
import { api } from "../api";
import { date, money, qte } from "../format";
import "./print.css";

const TITRES: Record<string, string> = { Transfert: "BON DE TRANSFERT", Livraison: "BON DE LIVRAISON", RetourClient: "BON DE RETOUR", Correction: "BON DE CORRECTION DE STOCK",
  LocationSortie: "BON DE LOCATION", LocationRetour: "BON DE RETOUR DE LOCATION" };

export default function PrintBonStock() {
  const { id } = useParams();
  const [x, setX] = useState<any>(null);
  const [soc, setSoc] = useState<any>(null);
  const [chiffre, setChiffre] = useState(true);
  useEffect(() => {
    Promise.all([api.get(`/bons-stock/${id}`), api.get("/param/societe")]).then(([b, s]) => {
      setX(b); setSoc(s);
      document.title = `${TITRES[b.type]} ${b.numero ?? "brouillon"}`;
    });
  }, [id]);
  if (!x || !soc) return <div className="print-chargement">Chargement…</div>;
  const prix = x.type === "Livraison" && chiffre;
  const totalHt = x.lignes.reduce((s: number, l: any) => s + l.quantite * l.prixUnitaireHt * (1 - l.remisePct / 100), 0);
  return (
    <div className="print-page facture">
      <div className="no-print barre-print">
        {x.type === "Livraison" && <label style={{ marginRight: 10 }}><input type="checkbox" checked={chiffre} onChange={(e) => setChiffre(e.target.checked)} /> BL chiffré</label>}
        <button onClick={() => window.print()}>Imprimer / PDF</button>
      </div>
      {x.statut === "Brouillon" && <div className="filigrane">BROUILLON</div>}
      {x.statut === "Annule" && <div className="filigrane">ANNULÉ</div>}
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
          <h1>{TITRES[x.type]}</h1>
          <table><tbody>
            <tr><td>N°</td><td><b>{x.numero ?? `Brouillon #${x.id}`}</b></td></tr>
            <tr><td>Date</td><td>{date(x.date)}</td></tr>
            {x.reference && <tr><td>Référence</td><td>{x.reference}</td></tr>}
            {x.origine && <tr><td>Devis</td><td>{x.origine}</td></tr>}
            {x.contrat && <tr><td>Contrat</td><td>{x.contrat}</td></tr>}
            {x.facture && <tr><td>Facture</td><td>{x.facture}</td></tr>}
          </tbody></table>
        </div>
      </header>
      {x.tier ? (
        <section className="client">
          <div className="lib">{x.type === "Livraison" ? "Livré à" : "Client"}</div>
          <div className="nom">{x.tier.nom}</div>
          <div>{x.adresseLivraison ?? x.tier.adresse}</div>
          {x.tier.matriculeFiscal && <div>MF : {x.tier.matriculeFiscal}</div>}
          <div>Code client : {x.tier.code}</div>
        </section>
      ) : (
        <section className="client">
          <div className="lib">{x.type === "Transfert" ? "Transfert" : "Dépôt"}</div>
          <div className="nom">{x.depot}{x.zone && ` / ${x.zone}`}{x.depotCible && ` → ${x.depotCible}${x.zoneCible ? ` / ${x.zoneCible}` : ""}`}</div>
          {x.motif && <div>Motif : {x.motif}{x.stockInitial && " (stock initial)"}</div>}
        </section>
      )}
      <table className="lignes">
        <thead><tr><th>Code</th><th>Désignation</th>{x.type === "Correction" && <th>Sens</th>}<th>Qté</th><th>U.</th>
          {prix && <><th>PU HT</th><th>Rem.%</th><th>Total HT</th></>}{x.type === "Correction" && <th>Coût unit.</th>}</tr></thead>
        <tbody>
          {x.lignes.map((l: any) => (
            <tr key={l.id}>
              <td>{l.codeArticle}</td>
              <td className="pre">{l.designation}{l.nonRecuperable && <b> (non récupérable)</b>}{l.depot && l.depotId !== x.depotId && <div className="trace-doc">Dépôt : {l.depot}</div>}{(l.lot || l.numerosSerie) && <div className="trace-doc">{l.lot && `Lot ${l.lot}${l.dateExpiration ? ` — exp. ${date(l.dateExpiration)}` : ""}`}{l.numerosSerie && ` N° série : ${l.numerosSerie}`}</div>}
                {l.motif && <div className="trace-doc">Motif : {l.motif}</div>}</td>
              {x.type === "Correction" && <td>{l.sens < 0 ? "−" : "+"}</td>}
              <td className="n">{qte(l.quantite)}</td><td>{l.unite}</td>
              {prix && <><td className="n">{money(l.prixUnitaireHt)}</td><td className="n">{l.remisePct || ""}</td><td className="n">{money(l.quantite * l.prixUnitaireHt * (1 - l.remisePct / 100))}</td></>}
              {x.type === "Correction" && <td className="n">{l.coutUnitaire != null ? money(l.coutUnitaire) : ""}</td>}
            </tr>
          ))}
        </tbody>
      </table>
      <div className="bas">
        <div className="gauche">
          <p>Nombre d'articles : {x.lignes.length} — Quantité totale : {qte(x.lignes.reduce((s: number, l: any) => s + l.quantite, 0))}</p>
          {x.notes && <p className="pre">{x.notes}</p>}
        </div>
        {prix && <table className="totaux"><tbody><tr className="ttc"><td>Total HT ({soc.devise})</td><td className="n">{money(totalHt)}</td></tr></tbody></table>}
      </div>
      <div className="signatures">
        <div>{x.type === "Transfert" ? "Expéditeur" : x.type === "Correction" ? "Établi par" : "Magasinier"}</div>
        <div>{x.type === "Transfert" ? "Réceptionnaire" : x.type === "Correction" ? "Approuvé par" : x.type === "LocationRetour" ? "Client (matériel restitué)" : "Client (matériel reçu en bon état)"}</div>
      </div>
      <footer>{soc.piedDePage && <div>{soc.piedDePage}</div>}</footer>
    </div>
  );
}
