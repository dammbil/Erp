import { langue } from "../i18n";
import { montantEnLettres } from "../lettres";
import { useEffect, useState } from "react";
import { useParams } from "react-router-dom";
import { api } from "../api";
import { date, money } from "../format";
import "./print.css";
import QrCode from "../components/QrCode";

const TITRES: Record<string, string> = { Devis: "DEVIS — عرض سعر", Commande: "BON DE COMMANDE — أمر شراء", Facture: "FACTURE FISCALE — فاتورة ضريبية", Avoir: "AVOIR — إشعار دائن" };

export default function PrintDocument() {
  const { id } = useParams();
  const [data, setData] = useState<any>(null);
  const [soc, setSoc] = useState<any>(null);
  const [p, setP] = useState<any>(null);
  useEffect(() => {
    Promise.all([api.get(`/documents/${id}`), api.get("/param/societe"), api.get("/param/generaux")]).then(([d, s, g]) => {
      setData(d); setSoc(s); setP(g);
      document.title = `${d.document.type} ${d.document.numero ?? "brouillon"}`;
      setTimeout(() => window.print(), 400);
    });
  }, [id]);
  if (!data || !soc) return <div className="print-chargement">Chargement…</div>;
  const d = data.document;
  return (
    <div className="print-page facture">
      <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer / PDF</button></div>
      {d.statut === "Brouillon" && <div className="filigrane">BROUILLON</div>}
      <header>
        <div className="emetteur">
          {soc.logoBase64 && <img src={soc.logoBase64} alt="" className="logo" />}
          <div className="nom">{soc.raisonSociale}</div>
          <div>{soc.formeJuridique}{soc.capital ? ` au capital de ${soc.capital}` : ""}</div>
          <div>{soc.adresse}</div>
          <div>{soc.codePostal} {soc.ville}</div>
          <div>{soc.telephone && `Tél. ${soc.telephone}`} {soc.email}</div>
          <div>N° fiscal : {soc.matriculeFiscal}{soc.numeroTaxeVentes && ` — N° taxe sur les ventes : ${soc.numeroTaxeVentes}`}{soc.registreCommerce && ` — RC : ${soc.registreCommerce}`}{soc.numeroEtablissementNational && ` — N° national : ${soc.numeroEtablissementNational}`}</div>
        </div>
        <div className="titre-doc">
          <h1>{TITRES[d.type]}</h1>
          <table>
            <tbody>
              <tr><td>N°</td><td><b>{d.numero ?? `Brouillon #${d.id}`}</b></td></tr>
              <tr><td>Date</td><td>{date(d.date)}</td></tr>
              {d.dateEcheance && <tr><td>{d.type === "Devis" ? "Validité" : d.type === "Commande" ? "Livraison prévue" : "Échéance"}</td><td>{date(d.dateEcheance)}</td></tr>}
              {d.referenceClient && <tr><td>Réf. client</td><td>{d.referenceClient}</td></tr>}
              {d.documentOrigine && <tr><td>{d.type === "Avoir" ? "Sur facture" : "Origine"}</td><td>{d.documentOrigine.numero}</td></tr>}
            </tbody>
          </table>
        </div>
      </header>
      <section className="client">
        <div className="lib">Client</div>
        <div className="nom">{d.clientNom ?? `${d.tier.raisonSociale} ${d.tier.prenom ?? ""}`}</div>
        <div>{d.clientAdresse ?? d.tier.adresse}</div>
        <div>{d.tier.typeIdentifiant === "MatriculeFiscal" ? "N° fiscal" : d.tier.typeIdentifiant === "Cin" ? "N° national" : "Identifiant"} : {d.clientIdentifiant ?? d.tier.matriculeFiscal ?? d.tier.identifiant}</div>
        <div>Code client : {d.tier.code}</div>
      </section>
      {d.objet && <p className="objet"><b>Objet :</b> {d.objet}</p>}
      <table className="lignes">
        <thead><tr><th>Code</th><th>Désignation</th><th>Qté</th><th>U.</th><th>PU HT</th><th>Rem.%</th><th>Taxe %</th><th>Total HT</th></tr></thead>
        <tbody>
          {d.lignes.map((l: any) => (
            <tr key={l.id}>
              <td>{l.codeArticle}</td><td className="pre">{l.designation}{(l.lot || l.numerosSerie) && <div className="trace-doc">{l.lot && `Lot ${l.lot.numero}${l.lot.dateExpiration ? ` — exp. ${date(l.lot.dateExpiration)}` : ""}`}{l.numerosSerie && ` N° série : ${l.numerosSerie}`}</div>}</td><td className="n">{l.quantite}</td><td>{l.unite}</td>
              <td className="n">{money(l.prixUnitaireHt)}</td><td className="n">{l.remisePct || ""}</td><td className="n">{l.tauxTvaValeur}</td>
              <td className="n">{money(l.montantHt)}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <div className="bas">
        <div className="gauche">
          <table className="recap">
            <thead><tr><th>Taux de taxe</th><th>Base HT</th><th>Montant de taxe</th></tr></thead>
            <tbody>{data.recapTva.map((r: any) => <tr key={r.taux}><td>{r.taux} %</td><td className="n">{money(r.base)}</td><td className="n">{money(r.montant)}</td></tr>)}</tbody>
          </table>
          <p className="lettres">{d.type === "Devis" ? "Arrêté le présent devis à la somme de :" : d.type === "Commande" ? "Arrêté le présent bon de commande à la somme de :" : d.type === "Avoir" ? "Arrêté le présent avoir à la somme de :" : "Arrêtée la présente facture à la somme de :"}<br /><b>{langue === "fr" ? data.montantEnLettres : montantEnLettres(d.totalTtc, langue)}</b></p>
          {d.mentionFiscale && <p className="mention">{d.mentionFiscale}</p>}
          {d.modePaiement && <p>Mode de paiement : {d.modePaiement.libelle}</p>}
          {d.notes && <p className="pre">{d.notes}</p>}
        </div>
        <table className="totaux">
          <tbody>
            <tr><td>Total brut HT</td><td className="n">{money(d.totalBrutHt)}</td></tr>
            {d.totalRemiseLignes > 0 && <tr><td>Remises</td><td className="n">- {money(d.totalRemiseLignes)}</td></tr>}
            {d.totalRemiseGlobale > 0 && <tr><td>Remise globale {d.remiseGlobalePct} %</td><td className="n">- {money(d.totalRemiseGlobale)}</td></tr>}
            <tr><td>Total net HT</td><td className="n">{money(d.totalHt)}</td></tr>
            <tr><td>Taxe sur les ventes</td><td className="n">{money(d.totalTva)}</td></tr>
            {d.montantTimbre > 0 && <tr><td>Timbre fiscal</td><td className="n">{money(d.montantTimbre)}</td></tr>}
            <tr className="ttc"><td>Total TTC ({soc.devise})</td><td className="n">{money(d.totalTtc)}</td></tr>
            {d.type === "Facture" && d.retenuePrevue > 0 && <>
              <tr><td>Retenue à la source ({d.tauxRetenue?.taux} %)</td><td className="n">- {money(d.retenuePrevue)}</td></tr>
              <tr className="ttc"><td>Net à payer</td><td className="n">{money(d.totalTtc - d.retenuePrevue)}</td></tr>
            </>}
          </tbody>
        </table>
      </div>
      {p?.joFotaraActive && p?.efactureQrImpression && data.efacture?.plateforme === "JoFotara" && data.efacture?.statut === "Accepte" && data.efacture?.qrContenu && (
        <div className="ttn-ref imprime"><QrCode valeur={data.efacture.qrContenu} taille={p.efactureQrTailleMm || 25} unite="mm" />
          <div>فاتورة إلكترونية — نظام الفوترة الوطني (JoFotara)<br />UUID : <b>{data.efacture.uuid}</b></div></div>
      )}
      {p?.efactureActive && p?.efactureQrImpression && data.efacture?.plateforme !== "JoFotara" && data.efacture?.statut === "Accepte" && data.efacture?.referenceTtn && (
        <div className="ttn-ref imprime"><QrCode valeur={data.efacture.qrContenu || data.efacture.referenceTtn} taille={p.efactureQrTailleMm || 25} unite="mm" />
          <div>Facture électronique El Fatoora<br />Référence TTN : <b>{data.efacture.referenceTtn}</b></div></div>
      )}
      <div className="signatures"><div>Cachet et signature</div>{(d.type === "Devis" || d.type === "Commande") && <div>Bon pour accord (client)</div>}</div>
      <footer>
        {p?.mentionsFacture && <div>{p.mentionsFacture}</div>}
        {soc.rib && <div>{soc.banque} — RIB : {soc.rib} {soc.iban && `— IBAN : ${soc.iban}`}</div>}
        {soc.piedDePage && <div>{soc.piedDePage}</div>}
      </footer>
    </div>
  );
}
