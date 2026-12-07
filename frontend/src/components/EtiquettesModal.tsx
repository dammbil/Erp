import { useEffect, useState } from "react";
import { api, qs } from "../api";
import { date } from "../format";
import { Modal, Options, useLoad } from "../ui";
import ArticlePicker from "./ArticlePicker";

type Ligne = { id: number; code: string; designation: string; quantite: number };
type LotChoix = { id: number; numero: string; dateExpiration?: string | null; stock: number; quantite: number };
type SerieChoix = { id: number; numero: string; dateExpiration?: string | null; choisi: boolean };
type Trace = { suivi: string; lots: LotChoix[]; series: SerieChoix[] };

/**
 * Choix des articles, des quantités et du modèle avant l'impression des étiquettes.
 * Pour un article suivi par lot ou par numéro de série, on choisit en plus les lots (quantité par lot)
 * ou les numéros de série (une étiquette par numéro) : l'étiquette porte alors le lot, la date d'expiration ou le n° de série.
 */
export default function EtiquettesModal({ initiales, onClose }: { initiales: Ligne[]; onClose: () => void }) {
  const { data: modeles } = useLoad<any[]>("/etiquettes/modeles");
  const [lignes, setLignes] = useState<Ligne[]>(initiales);
  const [traces, setTraces] = useState<Record<number, Trace>>({});
  const [modele, setModele] = useState<number | null>(null);
  const [depart, setDepart] = useState(1);
  const [codeBarre, setCodeBarre] = useState<"article" | "tracabilite">("article");
  const m = modeles?.find((x) => x.id === (modele ?? modeles?.[0]?.id));

  // Lots et numéros de série en stock de chaque article suivi.
  useEffect(() => {
    for (const l of lignes) {
      if (traces[l.id]) continue;
      api.get(`/etiquettes/tracabilite/${l.id}`).then((t: any) => {
        const trace: Trace = {
          suivi: t.suivi,
          lots: (t.lots ?? []).map((x: any) => ({ ...x, quantite: 0 })),
          series: (t.series ?? []).map((x: any) => ({ ...x, choisi: false })),
        };
        setTraces((p) => ({ ...p, [l.id]: trace }));
        // Article suivi : par défaut, les étiquettes se font par lot / par n° de série plutôt qu'en générique.
        if ((t.suivi === "Serie" && trace.series.length) || (t.suivi === "Lot" && trace.lots.length))
          setLignes((ls) => ls.map((x) => (x.id === l.id ? { ...x, quantite: 0 } : x)));
      }).catch(() => setTraces((p) => ({ ...p, [l.id]: { suivi: "Aucun", lots: [], series: [] } })));
    }
  }, [lignes, traces]);

  const majTrace = (id: number, f: (t: Trace) => Trace) => setTraces((p) => ({ ...p, [id]: f(p[id]) }));
  const lotsChoisis = Object.values(traces).flatMap((t) => t.lots.filter((x) => x.quantite > 0));
  const seriesChoisies = Object.values(traces).flatMap((t) => t.series.filter((x) => x.choisi));
  const ids = new Set(lignes.map((l) => l.id));
  const lotsActifs = lotsChoisis.filter((x) => Object.entries(traces).some(([k, t]) => ids.has(Number(k)) && t.lots.includes(x)));
  const seriesActives = seriesChoisies.filter((x) => Object.entries(traces).some(([k, t]) => ids.has(Number(k)) && t.series.includes(x)));
  const total = lignes.reduce((s, l) => s + (l.quantite || 0), 0) + lotsActifs.reduce((s, x) => s + x.quantite, 0) + seriesActives.length;
  const avecTrace = lotsActifs.length > 0 || seriesActives.length > 0;

  function imprimer() {
    const articles = lignes.filter((l) => l.quantite > 0).map((l) => `${l.id}:${l.quantite}`).join(",");
    const lots = lotsActifs.map((x) => `${x.id}:${x.quantite}`).join(",");
    const series = seriesActives.map((x) => x.id).join(",");
    window.open(`/impression/etiquettes${qs({
      articles: articles || null, lots: lots || null, series: series || null, modele: m?.id,
      depart: m?.support === "Planche" ? depart - 1 : null, codeBarre: avecTrace && codeBarre === "tracabilite" ? "tracabilite" : null,
    })}`, "_blank");
    onClose();
  }

  return (
    <Modal titre="Impression d'étiquettes" onClose={onClose} large>
      <div className="form-grille">
        <div className="field"><span>Modèle</span>
          <select value={m?.id ?? ""} onChange={(e) => setModele(Number(e.target.value))}><Options items={modeles ?? undefined} label="nom" vide={false} /></select></div>
        {m?.support === "Planche" && <div className="field"><span>Commencer à la case</span>
          <input type="number" min={1} max={m.colonnes * m.lignes} value={depart} onChange={(e) => setDepart(Number(e.target.value) || 1)} />
          <small>Pour réutiliser une planche entamée</small></div>}
        {avecTrace && <div className="field"><span>Code-barres des étiquettes lot / série</span>
          <select value={codeBarre} onChange={(e) => setCodeBarre(e.target.value as any)}>
            <option value="article">Code-barres de l'article</option>
            <option value="tracabilite">N° de série ou de lot</option>
          </select>
          <small>Le n° de lot, la date d'expiration et le n° de série sont imprimés en clair dans tous les cas</small></div>}
      </div>
      <table className="table edit" style={{ marginTop: 12 }}>
        <thead><tr><th>Code</th><th>Désignation</th><th style={{ width: 120 }}>Étiquettes</th><th></th></tr></thead>
        <tbody>
          {lignes.map((l, i) => {
            const t = traces[l.id];
            return [
              <tr key={l.id}>
                <td>{l.code}</td><td>{l.designation}
                  {t?.suivi === "Lot" && <small className="aide" style={{ display: "block" }}>Suivi par lot — {t.lots.length} lot(s) en stock</small>}
                  {t?.suivi === "Serie" && <small className="aide" style={{ display: "block" }}>Suivi par n° de série — {t.series.length} en stock</small>}
                </td>
                <td><input type="number" min={0} value={l.quantite} title="Étiquettes sans lot ni n° de série"
                  onChange={(e) => setLignes(lignes.map((x, j) => j === i ? { ...x, quantite: Math.max(0, Number(e.target.value)) } : x))} /></td>
                <td><button className="btn lien" onClick={() => setLignes(lignes.filter((_, j) => j !== i))}>✕</button></td>
              </tr>,
              t && t.lots.length > 0 && (
                <tr key={`${l.id}-lots`} className="sous-ligne"><td></td><td colSpan={3}>
                  <div className="actions" style={{ gap: 8, marginBottom: 4 }}>
                    <b>Lots</b>
                    <button className="btn lien" onClick={() => majTrace(l.id, (x) => ({ ...x, lots: x.lots.map((o) => ({ ...o, quantite: Math.max(0, Math.ceil(o.stock)) })) }))}>Une étiquette par unité en stock</button>
                    <button className="btn lien" onClick={() => majTrace(l.id, (x) => ({ ...x, lots: x.lots.map((o) => ({ ...o, quantite: 0 })) }))}>Aucune</button>
                  </div>
                  <table className="table compact">
                    <thead><tr><th>Lot</th><th>Expiration</th><th className="num">En stock</th><th style={{ width: 110 }}>Étiquettes</th></tr></thead>
                    <tbody>{t.lots.map((o, k) => (
                      <tr key={o.id}><td data-no-i18n>{o.numero}</td><td>{date(o.dateExpiration)}</td><td className="num">{Number(o.stock)}</td>
                        <td><input type="number" min={0} value={o.quantite} onChange={(e) => majTrace(l.id, (x) => ({ ...x, lots: x.lots.map((y, n) => n === k ? { ...y, quantite: Math.max(0, Number(e.target.value)) } : y) }))} /></td></tr>
                    ))}</tbody>
                  </table>
                </td></tr>
              ),
              t && t.series.length > 0 && (
                <tr key={`${l.id}-series`} className="sous-ligne"><td></td><td colSpan={3}>
                  <div className="actions" style={{ gap: 8, marginBottom: 4 }}>
                    <b>Numéros de série</b>
                    <span className="aide">{t.series.filter((x) => x.choisi).length} / {t.series.length}</span>
                    <button className="btn lien" onClick={() => majTrace(l.id, (x) => ({ ...x, series: x.series.map((o) => ({ ...o, choisi: true })) }))}>Tout cocher</button>
                    <button className="btn lien" onClick={() => majTrace(l.id, (x) => ({ ...x, series: x.series.map((o) => ({ ...o, choisi: false })) }))}>Tout décocher</button>
                  </div>
                  <div style={{ display: "flex", flexWrap: "wrap", gap: "4px 14px", maxHeight: 180, overflow: "auto" }}>
                    {t.series.map((o, k) => (
                      <label key={o.id} style={{ display: "inline-flex", gap: 4, alignItems: "center" }}>
                        <input type="checkbox" checked={o.choisi} onChange={(e) => majTrace(l.id, (x) => ({ ...x, series: x.series.map((y, n) => n === k ? { ...y, choisi: e.target.checked } : y) }))} />
                        <span data-no-i18n>{o.numero}</span>
                      </label>
                    ))}
                  </div>
                </td></tr>
              ),
            ];
          })}
          <tr><td colSpan={4}><ArticlePicker label="" placeholder="+ Ajouter un article…" onChange={(a) => {
            if (!lignes.some((x) => x.id === a.id)) setLignes([...lignes, { id: a.id, code: a.code, designation: a.designation, quantite: 1 }]);
          }} /></td></tr>
        </tbody>
      </table>
      <div className="actions" style={{ marginTop: 14 }}>
        <span className="aide">{total} étiquette(s){m ? ` · ${Number(m.largeurMm)} × ${Number(m.hauteurMm)} mm` : ""}</span>
        <span style={{ flex: 1 }} />
        <button className="btn" onClick={onClose}>Annuler</button>
        <button className="btn primaire" disabled={!total || !m} onClick={imprimer}>Imprimer</button>
      </div>
    </Modal>
  );
}
