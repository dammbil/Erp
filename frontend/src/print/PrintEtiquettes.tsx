import { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import { date, money } from "../format";
import CodeBarre from "../components/CodeBarre";

/**
 * Impression des étiquettes articles selon un modèle : planche A4 (grille, marges, espacements)
 * ou rouleau d'imprimante d'étiquettes (une étiquette par page au format de l'étiquette).
 * ?articles=id:qté,… ; ?lots=lotId:qté,… ; ?series=id,… ; ou ?reception=id (avec lots et n° de série reçus) ; &codeBarre=tracabilite ; &modele=id ; &depart=n (cases déjà utilisées sur la première planche).
 */
export default function PrintEtiquettes() {
  const [sp] = useSearchParams();
  const [d, setD] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [depart, setDepart] = useState(Number(sp.get("depart")) || 0);
  useEffect(() => {
    api.get(`/etiquettes${qs({ articles: sp.get("articles"), lots: sp.get("lots"), series: sp.get("series"), codeBarre: sp.get("codeBarre"), receptionId: sp.get("reception"), modeleId: sp.get("modele") })}`)
      .then((x) => { setD(x); document.title = "Étiquettes"; }).catch((e) => setErr(e.message));
  }, [sp]);
  if (err) return <div className="print-chargement">{err}</div>;
  if (!d) return <div className="print-chargement">Chargement…</div>;
  const m = d.modele;
  const planche = m.support === "Planche";
  const liste: any[] = [];
  if (planche) for (let i = 0; i < depart; i++) liste.push(null);
  for (const e of d.etiquettes) for (let i = 0; i < e.quantite; i++) liste.push(e);
  const parPage = planche ? Math.max(1, m.colonnes * m.lignes) : 1;
  const pages: any[][] = [];
  for (let i = 0; i < liste.length; i += parPage) pages.push(liste.slice(i, i + parPage));
  const W = Number(m.largeurMm), H = Number(m.hauteurMm);
  const page = planche ? "210mm 297mm" : `${W}mm ${H}mm`;
  const hCode = Math.max(5, H * 0.32);

  return (
    <div className="etiquettes">
      <style>{`@page { size: ${page}; margin: 0; } body { margin: 0; background: #fff; }`}</style>
      <div className="no-print barre-print">
        {planche && <label style={{ marginRight: 10 }}>Commencer à la case <input type="number" min={1} max={parPage} value={depart + 1} style={{ width: 60 }}
          onChange={(e) => setDepart(Math.max(0, Math.min(parPage - 1, Number(e.target.value) - 1)))} /></label>}
        <span style={{ marginRight: 10 }}>{liste.length - depart} étiquette(s) · {m.nom}</span>
        <button onClick={() => window.print()}>Imprimer</button>
      </div>
      {pages.map((p, i) => (
        <div key={i} className="etq-page" style={planche ? {
          width: "210mm", height: "297mm", paddingTop: `${m.margeHautMm}mm`, paddingLeft: `${m.margeGaucheMm}mm`,
          display: "grid", gridTemplateColumns: `repeat(${m.colonnes}, ${W}mm)`, gridAutoRows: `${H}mm`,
          columnGap: `${m.ecartHorizontalMm}mm`, rowGap: `${m.ecartVerticalMm}mm`, alignContent: "start",
        } : { width: `${W}mm`, height: `${H}mm` }}>
          {p.map((e, j) => (
            <div key={j} className={`etq${m.bordure ? " bordure" : ""}`} style={{ width: `${W}mm`, height: `${H}mm`, fontSize: `${m.taillePolice}pt` }}>
              {e && <>
                {m.afficherSociete && d.societe && <div className="etq-soc">{d.societe}</div>}
                {m.afficherDesignation && <div className="etq-des">{e.designation}</div>}
                <div className="etq-info">
                  {m.afficherCode && <span>{e.code}</span>}
                  {m.afficherFamille && e.famille && <span>{e.famille}</span>}
                </div>
                {(e.lot || e.serie || e.dateExpiration) && (
                  <div className="etq-trace">
                    {e.serie && <span>S/N <b data-no-i18n>{e.serie}</b></span>}
                    {e.lot && <span>Lot <b data-no-i18n>{e.lot}</b></span>}
                    {e.dateExpiration && <span>Exp. <b>{date(e.dateExpiration)}</b></span>}
                  </div>
                )}
                {(m.afficherPrixTtc || m.afficherPrixHt) && (
                  <div className="etq-prix">
                    {m.afficherPrixTtc && <b style={{ fontSize: `${m.taillePrix}pt` }}>{money(e.prixTtc)}<small> TTC{m.afficherUnite && e.unite ? ` / ${e.unite}` : ""}</small></b>}
                    {m.afficherPrixHt && <span>{money(e.prixHt)} HT</span>}
                  </div>
                )}
                {m.codeBarre !== "Aucun" && (e.codeBarre || (m.codeBarreSurCode && e.code)) && (
                  <div className="etq-code">
                    <CodeBarre valeur={e.codeBarre || e.code} type={m.codeBarre} largeurMm={m.codeBarre === "Qr" ? hCode : W - 4} hauteurMm={hCode}
                      taillePolice={Math.max(5, m.taillePolice - 2)} />
                  </div>
                )}
              </>}
            </div>
          ))}
        </div>
      ))}
    </div>
  );
}
