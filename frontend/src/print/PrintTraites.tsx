import { langue } from "../i18n";
import { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { api } from "../api";
import { date, money } from "../format";
import { montantEnLettres } from "../lettres";
import "./print.css";
import { ChampTraite, TRAITE_EXEMPLE, gabarit, valeurChamp, valeursTraite } from "./traiteGabarit";

/** Une lettre de change normalisée : valeurs placées au millimètre sur la formule pré-imprimée. */
export function TraiteLcn({ t, soc, m, champs, dx = 0, dy = 0, fond, selection, onChoisir, onDeplacer }: {
  t: any; soc: any; m: any; champs: ChampTraite[]; dx?: number; dy?: number; fond?: string | null;
  selection?: string | null; onChoisir?: (id: string) => void; onDeplacer?: (id: string, x: number, y: number) => void;
}) {
  const v = valeursTraite(t, soc, m, langue);
  const editeur = !!onDeplacer;
  function glisser(e: React.PointerEvent, c: ChampTraite) {
    if (!onDeplacer) return;
    e.preventDefault();
    onChoisir?.(c.id);
    const cadre = (e.currentTarget.parentElement as HTMLElement).getBoundingClientRect();
    const mmParPx = Number(m.largeurMm) / cadre.width;
    const x0 = e.clientX, y0 = e.clientY, cx = c.x, cy = c.y;
    const bouger = (ev: PointerEvent) => onDeplacer(c.id, Math.round((cx + (ev.clientX - x0) * mmParPx) * 10) / 10, Math.round((cy + (ev.clientY - y0) * mmParPx) * 10) / 10);
    const fin = () => { window.removeEventListener("pointermove", bouger); window.removeEventListener("pointerup", fin); };
    window.addEventListener("pointermove", bouger);
    window.addEventListener("pointerup", fin);
  }
  return (
    <div className={`lcn${editeur ? " lcn-editeur" : ""}`} style={{ width: `${m.largeurMm}mm`, height: `${m.hauteurMm}mm`,
      backgroundImage: fond ? `url(${fond})` : undefined }}>
      {champs.filter((c) => c.visible || editeur).map((c) => {
        const val = valeurChamp(c, v);
        if (!val && !editeur) return null;
        const style: React.CSSProperties = { left: `${c.x + dx}mm`, top: `${c.y + dy}mm`, fontSize: `${c.taille}pt`, fontWeight: c.gras ? 700 : 400,
          width: c.pas != null ? `${c.pas * (c.nb ?? 1)}mm` : c.l ? `${c.l}mm` : undefined };
        return (
          <span key={c.id} className={`lcn-champ${c.visible ? "" : " masque"}${selection === c.id ? " choisi" : ""}`} style={style} title={editeur ? c.libelle : undefined}
            onPointerDown={editeur ? (e) => glisser(e, c) : undefined}>
            {c.pas != null ? val.split("").map((ch, i) => <i key={i} style={{ width: `${c.pas}mm` }}>{ch}</i>) : val || (editeur ? `[${c.libelle}]` : "")}
          </span>
        );
      })}
    </div>
  );
}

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
  const [m, setM] = useState<any>(null);
  const essai = sp.get("essai") === "1";
  useEffect(() => {
    Promise.all([essai ? Promise.resolve([TRAITE_EXEMPLE]) : api.get(`/traites?ids=${sp.get("ids") ?? ""}`), api.get("/param/societe"), api.get("/param/generaux"), api.get("/param/traite")])
      .then(([t, s, g, mt]) => {
        setTraites(t); setSoc(s); setP(g); setM(mt);
        setTimeout(() => window.print(), 500);
      });
  }, [sp, essai]);
  if (!traites || !soc || !p || !m) return <div className="print-chargement">Chargement…</div>;
  if (m.modele === "Lcn") {
    const champs = gabarit(m.gabarit);
    const fond = (essai || m.imprimerFond) ? m.fondBase64 : null;
    return (
      <div className={`traites-lcn page-${m.page === "A4" ? "a4" : "formule"}`}>
        <style>{`@page { size: ${m.page === "A4" ? "A4" : `${m.largeurMm}mm ${m.hauteurMm}mm`}; margin: 0; }`}</style>
        <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer</button>
          {essai && <span> Impression d'essai (traite fictive{fond ? " sur le scan de la formule" : ""}) : posez une formule vierge dans l'imprimante pour vérifier le calage.</span>}</div>
        {traites.map((t) => (
          <div key={t.id} className="lcn-page">
            <TraiteLcn t={t} soc={soc} m={m} champs={champs} dx={Number(p.traiteDecalageXmm) || 0} dy={Number(p.traiteDecalageYmm) || 0} fond={fond} />
          </div>
        ))}
      </div>
    );
  }
  const style = { transform: `translate(${p.traiteDecalageXmm}mm, ${p.traiteDecalageYmm}mm)` };
  return (
    <div className={`traites ${p.traiteImprimerCadre ? "cadre" : "sans-cadre"}`}>
      <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer</button></div>
      {traites.map((t) => (
        <div key={t.id || "essai"} className="traite" style={style}>
          <div className="t-entete">
            <span className="t-label">LETTRE DE CHANGE</span>
            <span className="t-num">N° {t.numero}</span>
          </div>
          <div className="t-ligne t-haut">
            <div><span className="t-label">Montant</span><span className="t-val t-montant">{money(t.montant)} JOD</span></div>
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
