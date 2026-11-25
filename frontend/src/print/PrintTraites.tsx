import { langue } from "../i18n";
import { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { api } from "../api";
import { date, money } from "../format";
import { montantEnLettres } from "../lettres";
import "./print.css";

/**
 * Lettre de change (traite) au format bancaire tunisien.
 * Le cadre peut être masqué pour imprimer sur des formules pré-imprimées ;
 * les décalages X/Y du paramétrage permettent le calage sur l'imprimante.
 */
export default function PrintTraites() {
  const [sp] = useSearchParams();
  const [traites, setTraites] = useState<any[] | null>(null);
  const [soc, setSoc] = useState<any>(null);
  const [p, setP] = useState<any>(null);
  useEffect(() => {
    Promise.all([api.get(`/traites?ids=${sp.get("ids") ?? ""}`), api.get("/param/societe"), api.get("/param/generaux")]).then(([t, s, g]) => {
      setTraites(t); setSoc(s); setP(g);
      setTimeout(() => window.print(), 400);
    });
  }, [sp]);
  if (!traites || !soc || !p) return <div className="print-chargement">Chargement…</div>;
  const style = { transform: `translate(${p.traiteDecalageXmm}mm, ${p.traiteDecalageYmm}mm)` };
  return (
    <div className={`traites ${p.traiteImprimerCadre ? "cadre" : "sans-cadre"}`}>
      <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer</button></div>
      {traites.map((t) => (
        <div key={t.id} className="traite" style={style}>
          <div className="t-entete">
            <span className="t-label">LETTRE DE CHANGE</span>
            <span className="t-num">N° {t.numero}</span>
          </div>
          <div className="t-ligne t-haut">
            <div><span className="t-label">Montant</span><span className="t-val t-montant">{money(t.montant)} DT</span></div>
            <div><span className="t-label">Lieu de création</span><span className="t-val">{t.lieuCreation}</span></div>
            <div><span className="t-label">Date de création</span><span className="t-val">{date(t.dateCreation)}</span></div>
            <div><span className="t-label">Échéance</span><span className="t-val">{date(t.dateEcheance)}</span></div>
          </div>
          <div className="t-texte">
            Contre cette lettre de change, veuillez payer à l'ordre de <b>{soc.raisonSociale}</b> la somme de :
            <div className="t-lettres">{montantEnLettres(t.montant, langue)}</div>
          </div>
          <div className="t-ligne t-bas">
            <div className="t-tire">
              <span className="t-label">Nom et adresse du tiré</span>
              <span className="t-val">{t.nomTire}</span>
              <span className="t-val petit">{t.adresseTire}</span>
            </div>
            <div className="t-domic">
              <span className="t-label">Domiciliation</span>
              <span className="t-val">{t.banque?.nom ?? ""} {t.agence ?? ""}</span>
              <span className="t-label">RIB du tiré</span>
              <span className="t-rib">{(t.ribTire ?? "").padEnd(20, " ").split("").map((c: string, i: number) => <i key={i}>{c.trim()}</i>)}</span>
            </div>
            <div className="t-sign">
              <span className="t-label">Acceptation</span>
              <div className="zone" />
              <span className="t-label">Signature du tireur</span>
              <div className="zone" />
            </div>
          </div>
          <div className="t-ref">Facture {t.document?.numero ?? ""} — Valeur en marchandises / prestations</div>
        </div>
      ))}
    </div>
  );
}
