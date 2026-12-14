import { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { api } from "../api";
import { date } from "../format";
import QrCode from "../components/QrCode";
import CodeBarre from "../components/CodeBarre";
import "./print.css";

/** Étiquettes d'identification des immobilisations (code-barres et QR du code) pour l'inventaire physique. */
export default function PrintEtiquettesImmo() {
  const [sp] = useSearchParams();
  const [l, setL] = useState<any[] | null>(null);
  const [soc, setSoc] = useState<any>({});
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const ids = (sp.get("ids") ?? "").split(",").filter(Boolean);
    Promise.all([api.get(`/immobilisations/etiquettes?${ids.map((i) => `ids=${i}`).join("&")}`), api.get("/param/societe").catch(() => ({}))])
      .then(([x, s]: any[]) => { setL(x); setSoc(s ?? {}); document.title = "Étiquettes d'immobilisations"; setTimeout(() => window.print(), 500); })
      .catch((e) => setErr(e.message));
  }, [sp]);
  if (err) return <div className="print-chargement">{err}</div>;
  if (!l) return <div className="print-chargement">Chargement…</div>;
  return (
    <div className="print-page immo-etiquettes">
      <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer / PDF</button></div>
      <div className="immo-etq-grille">
        {l.map((x) => (
          <div key={x.id} className="immo-etq">
            <div className="immo-etq-texte">
              <small>{soc.raisonSociale}</small>
              <b>{x.code}</b>
              <span data-no-i18n>{x.designation}</span>
              <small data-no-i18n>{[x.site, x.service, x.localisation].filter(Boolean).join(" · ")}</small>
              {x.dateMiseEnService && <small>{`Mise en service : ${date(x.dateMiseEnService)}`}</small>}
              <CodeBarre valeur={x.code} largeurMm={42} hauteurMm={8} texte={false} />
            </div>
            <QrCode valeur={x.code} taille={20} unite="mm" />
          </div>
        ))}
      </div>
    </div>
  );
}
