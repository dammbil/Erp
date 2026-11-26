import { useEffect, useState } from "react";
import { useParams } from "react-router-dom";
import { api } from "../api";
import { date, money } from "../format";
import { montantEnLettres } from "../lettres";
import { langue } from "../i18n";
import "./print.css";

/** Bordereau de remise de chèques ou de traites (A4), à déposer à la banque. */
export default function PrintBordereau() {
  const { id } = useParams();
  const [b, setB] = useState<any>(null);
  const [soc, setSoc] = useState<any>(null);
  useEffect(() => {
    Promise.all([api.get(`/bordereaux/${id}`), api.get("/param/societe")]).then(([x, s]) => { setB(x); setSoc(s); document.title = `Bordereau ${x.numero}`; });
  }, [id]);
  if (!b || !soc) return <div className="print-chargement">Chargement…</div>;
  const cheques = b.type === "Cheques";
  return (
    <div className="print-page facture">
      <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer / PDF</button></div>
      {b.statut === "Annule" && <div className="filigrane">ANNULÉ</div>}
      <header>
        <div className="emetteur">
          {soc.logoBase64 && <img src={soc.logoBase64} alt="" className="logo" />}
          <div className="nom">{soc.raisonSociale}</div>
          <div>{soc.adresse}</div>
          <div>{soc.codePostal} {soc.ville}</div>
          <div>MF : {soc.matriculeFiscal}</div>
        </div>
        <div className="titre-doc">
          <h1>{cheques ? "BORDEREAU DE REMISE DE CHÈQUES" : "BORDEREAU DE REMISE DE TRAITES"}</h1>
          <table><tbody>
            <tr><td>N°</td><td><b>{b.numero}</b></td></tr>
            <tr><td>Date</td><td>{date(b.date)}</td></tr>
            {!cheques && <tr><td>Nature</td><td>Remise à l'encaissement</td></tr>}
          </tbody></table>
        </div>
      </header>
      <div className="client">
        <div className="lib">Compte à créditer</div>
        <div className="nom">{b.compte.banque ?? b.compte.libelle}</div>
        {b.compte.agence && <div>Agence : {b.compte.agence}</div>}
        <div>Titulaire : {soc.raisonSociale}</div>
        {b.compte.rib && <div>RIB : <b>{b.compte.rib}</b></div>}
        {b.compte.iban && <div>IBAN : {b.compte.iban}</div>}
      </div>
      <table className="lignes">
        <thead><tr><th>#</th><th>{cheques ? "N° chèque" : "N° traite"}</th><th>Tireur</th><th>Banque tirée</th>{!cheques && <th>RIB tiré</th>}<th>Échéance</th><th>Montant</th></tr></thead>
        <tbody>
          {b.lignes.map((l: any, i: number) => (
            <tr key={i}><td>{i + 1}</td><td>{l.numero}</td><td>{l.tireur}</td><td>{l.banque}</td>{!cheques && <td>{l.rib}</td>}<td>{date(l.dateEcheance)}</td><td className="n">{money(l.montant)}</td></tr>
          ))}
        </tbody>
      </table>
      <div className="bas">
        <div className="gauche">
          <p className="lettres">Arrêté le présent bordereau à la somme de : <b>{montantEnLettres(b.total, langue)}</b></p>
          {b.notes && <p className="pre">{b.notes}</p>}
        </div>
        <table className="recap"><tbody>
          <tr><th>Nombre de {cheques ? "chèques" : "traites"}</th><td className="n">{b.nombre}</td></tr>
          <tr><th>Total</th><td className="n"><b>{money(b.total)}</b></td></tr>
        </tbody></table>
      </div>
      <div className="bas" style={{ marginTop: "18mm" }}>
        <div className="gauche"><b>Signature et cachet du remettant</b></div>
        <div className="gauche" style={{ textAlign: "end" }}><b>Cachet de la banque</b></div>
      </div>
    </div>
  );
}
