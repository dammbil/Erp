import { useEffect, useState } from "react";
import { useParams } from "react-router-dom";
import { api } from "../api";
import { date } from "../format";
import { TexteContrat } from "../pages/Contrats";
import "./print.css";

/** Impression d'un contrat : texte (figé s'il est signé), formule de clôture et bloc des signatures, paraphes en pied de page. */
export default function PrintContratCommercial() {
  const { id } = useParams();
  const [d, setD] = useState<any>(null);
  const [soc, setSoc] = useState<any>(null);
  useEffect(() => {
    Promise.all([api.get<any>(`/contrats/${id}`), api.get<any>("/param/societe")]).then(([c, s]) => {
      setD(c); setSoc(s);
      document.title = `${c.contrat.titre} ${c.contrat.numero ?? ""}`;
    });
  }, [id]);
  if (!d || !soc) return <div className="print-chargement">Chargement…</div>;
  const c = d.contrat;
  const blanc = "………………";
  return (
    <div className="print-page contrat-print">
      <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer / PDF</button></div>
      {!c.signe && <div className="filigrane">PROJET</div>}
      <header className="contrat-entete">
        {soc.logoBase64 && <img src={soc.logoBase64} alt="" className="logo" />}
        <div><b>{soc.raisonSociale}</b><br />{c.numero}{c.version > 1 && ` — version ${c.version}`}</div>
      </header>
      <TexteContrat texte={d.texte} />
      <p className="contrat-cloture">
        Fait à {c.lieuSignature || blanc}, le {c.dateSignature ? date(c.dateSignature) : blanc}, en {c.exemplaires} exemplaires originaux, dont un remis à chacune des Parties.
      </p>
      <div className="contrat-signatures">
        <div>
          <b>Pour {soc.raisonSociale}</b><br />« {c.roleSociete} »<br />
          {c.signataireSociete || blanc}{c.qualiteSignataireSociete && `, ${c.qualiteSignataireSociete}`}
          <div className="mention">Signature et cachet</div>
        </div>
        <div>
          <b>Pour {c.tier.nom}</b><br />« {c.roleTiers} »<br />
          {c.signataireTiers || blanc}{c.qualiteSignataireTiers && `, ${c.qualiteSignataireTiers}`}
          <div className="mention">« Lu et approuvé », signature et cachet</div>
        </div>
      </div>
      <footer className="contrat-pied">{c.titre} n° {c.numero} — Paraphes : ……… / ………</footer>
    </div>
  );
}
