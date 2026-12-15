import { useEffect, useState } from "react";
import { useParams } from "react-router-dom";
import { api } from "../api";
import { date, money } from "../format";
import { MODES_ORDRE, ORIGINES_ORDRE, STATUTS_ORDRE } from "../components/OrdrePaiement";
import "./print.css";

/** Ordre de paiement / bon de décaissement : à signer par le demandeur, le caissier ou le trésorier, et le bénéficiaire (« pour acquit »). */
export default function PrintOrdrePaiement() {
  const { id } = useParams();
  const [d, setD] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    api.get<any>(`/tresorerie/ordres-paiement/${id}`)
      .then((x) => { setD(x); document.title = `Ordre de paiement ${x.ordre.numero}`; setTimeout(() => window.print(), 400); })
      .catch((e) => setErr(e.message));
  }, [id]);
  if (err) return <div className="print-chargement">{err}</div>;
  if (!d) return <div className="print-chargement">Chargement…</div>;
  const o = d.ordre; const soc = d.societe ?? {};
  const especes = o.mode === "Especes";
  return (
    <div className="print-page ot-doc">
      <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer / PDF</button></div>
      <header className="ot-entete">
        <div>{soc.logoBase64 && <img className="logo" src={soc.logoBase64} alt="" />}<b>{soc.raisonSociale}</b><br />{soc.adresse} {soc.ville}</div>
        <div className="ot-titre"><h1>{especes ? "BON DE DÉCAISSEMENT" : "ORDRE DE PAIEMENT"}</h1><b>{o.numero}</b><br />{`du ${date(o.date)}`}
          <br />{`État : ${STATUTS_ORDRE[o.statut]?.[1] ?? o.statut}`}</div>
      </header>
      <table className="ot-grille"><tbody>
        <tr><th>Bénéficiaire</th><td colSpan={3}><b data-no-i18n>{o.beneficiaire}</b>{d.employe && <>{` · matricule ${d.employe.matricule}`}{d.employe.cin && ` · CIN ${d.employe.cin}`}</>}</td></tr>
        <tr><th>Objet</th><td colSpan={3} data-no-i18n>{o.motif}</td></tr>
        <tr><th>Origine</th><td>{ORIGINES_ORDRE[o.origine]}</td><th>Demandé par</th><td>{o.demandeur}</td></tr>
        <tr><th>Montant</th><td colSpan={3}><b style={{ fontSize: 16 }}>{money(o.montant)}</b><br /><i data-no-i18n>{d.montantLettres}</i></td></tr>
        <tr><th>Mode</th><td>{MODES_ORDRE[o.mode]}</td><th>{especes ? "Caisse" : "Compte débité"}</th><td>{especes ? o.caisse : `${o.compteBanque ?? ""}${d.banque ? ` — ${d.banque}` : ""}`}</td></tr>
        {!especes && <tr><th>RIB du bénéficiaire</th><td colSpan={3} data-no-i18n>{o.rib ?? "………………………………………………"}</td></tr>}
        {o.dateSouhaitee && <tr><th>Paiement souhaité le</th><td colSpan={3}>{date(o.dateSouhaitee)}</td></tr>}
        <tr><th>Payé le</th><td>{o.payeLe ? date(o.payeLe) : "……/……/……"}</td><th>{o.mode === "Cheque" ? "N° de chèque" : "Référence"}</th><td>{o.reference ?? ""}</td></tr>
        {o.notes && <tr><th>Notes</th><td colSpan={3} className="pre" data-no-i18n>{o.notes}</td></tr>}
      </tbody></table>
      <div className="facture"><div className="signatures">
        <div>Le demandeur</div><div>{especes ? "Le caissier" : "Le trésorier"}</div><div>{especes ? "Le bénéficiaire (pour acquit)" : "Visa de la direction"}</div>
      </div></div>
    </div>
  );
}
