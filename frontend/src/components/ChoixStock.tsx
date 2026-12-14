import { useEffect, useState } from "react";
import { qs } from "../api";
import "./choix-stock.css";
import { date, money, qte } from "../format";
import { Options, Pagination, useLoad } from "../ui";

/** Choix retenu : article, dépôt, quantité, lot et n° de série pris dans le stock. */
export type ChoixStockValeur = { article: any; depotId: number; quantite: number; lotId: number | null; series: string[] };

/**
 * Parcours du stock d'un dépôt : articles disponibles (quantité, coût), puis quantité, lot et n° de série en stock.
 * Sert à immobiliser un bien du stock et à prendre les pièces d'un ordre de maintenance.
 */
export default function ChoixStock({ depots, depotId: depotInitial, onChoix, action = "Choisir", quantiteFixe }: {
  depots: any[] | undefined; depotId?: number | null; onChoix: (v: ChoixStockValeur) => void; action?: string; quantiteFixe?: boolean;
}) {
  const [depotId, setDepotId] = useState<number | "">(depotInitial ?? "");
  const [q, setQ] = useState("");
  const [recherche, setRecherche] = useState("");
  const [page, setPage] = useState(1);
  const [article, setArticle] = useState<any>(null);
  useEffect(() => { if (depotId === "" && depots?.length) setDepotId(depotInitial ?? depots[0].id); }, [depots]);
  useEffect(() => { const t = window.setTimeout(() => { setRecherche(q); setPage(1); }, 250); return () => window.clearTimeout(t); }, [q]);
  const { data, error } = useLoad<any>(depotId === "" ? null : `/stock/disponible${qs({ depotId, q: recherche || null, page })}`, [depotId, recherche, page]);
  if (article && depotId !== "") return <DetailChoix article={article} depotId={depotId} action={action} quantiteFixe={quantiteFixe} onRetour={() => setArticle(null)} onChoix={onChoix} />;
  return (
    <div className="choix-stock">
      <div className="filtres">
        <select aria-label="Dépôt" value={depotId} onChange={(e) => { setDepotId(Number(e.target.value)); setPage(1); }}><Options items={depots} label={(d: any) => d.nom ?? d.libelle} vide={false} /></select>
        <input autoFocus placeholder="Code, désignation, code-barres ou n° de série" value={q} onChange={(e) => setQ(e.target.value)} style={{ flex: 1 }} />
      </div>
      {error && <p className="erreur">{error}</p>}
      <div className="choix-stock-liste">
        <table className="table">
          <thead><tr><th>Article</th><th>Famille</th><th className="num">En stock</th><th className="num">Coût unitaire</th></tr></thead>
          <tbody>
            {(data?.items ?? []).map((a: any) => (
              <tr key={a.id} className="clic" tabIndex={0} onClick={() => setArticle(a)} onKeyDown={(e) => e.key === "Enter" && setArticle(a)}>
                <td><b>{a.code}</b> <span data-no-i18n>{a.designation}</span>{a.suivi !== "Aucun" && <small className="aide">{a.suivi === "Serie" ? " n° de série" : " lots"}</small>}</td>
                <td data-no-i18n>{a.famille}</td><td className="num">{`${qte(a.quantite)} ${a.unite ?? ""}`}</td><td className="num">{money(a.cout)}</td>
              </tr>
            ))}
            {data && data.items.length === 0 && <tr><td colSpan={4} className="vide">Aucun article en stock dans ce dépôt.</td></tr>}
          </tbody>
        </table>
      </div>
      {data && data.total > 50 && <Pagination page={page} total={data.total} taille={50} onPage={setPage} />}
    </div>
  );
}

function DetailChoix({ article: a, depotId, action, quantiteFixe, onRetour, onChoix }: {
  article: any; depotId: number; action: string; quantiteFixe?: boolean; onRetour: () => void; onChoix: (v: ChoixStockValeur) => void;
}) {
  const [quantite, setQuantite] = useState(1);
  const [lotId, setLotId] = useState<number | null>(null);
  const [series, setSeries] = useState<string[]>([]);
  const [filtre, setFiltre] = useState("");
  const { data: lots } = useLoad<any[]>(a.suivi === "Lot" ? `/stock/lots-disponibles${qs({ articleId: a.id, depotId })}` : null, [a.id, depotId]);
  const { data: sns } = useLoad<any[]>(a.suivi === "Serie" ? `/stock/series-disponibles${qs({ articleId: a.id, depotId })}` : null, [a.id, depotId]);
  const lot = lots?.find((l) => l.id === lotId);
  const max = lot ? lot.quantite : a.quantite;
  const visibles = (sns ?? []).filter((n) => !filtre || n.numero.toLowerCase().includes(filtre.toLowerCase()));
  const ok = a.suivi === "Serie" ? series.length > 0 : quantite > 0 && quantite <= max;
  return (
    <div className="choix-stock">
      <p><button className="btn lien" onClick={onRetour}>← Autre article</button> <b>{a.code}</b> <span data-no-i18n>{a.designation}</span>
        {` — ${qte(a.quantite)} ${a.unite ?? ""} en stock`}</p>
      <div className="form-grille">
        {a.suivi === "Lot" && <label className="field"><span>Lot</span>
          <select value={lotId ?? ""} onChange={(e) => setLotId(e.target.value ? Number(e.target.value) : null)}>
            <option value="">Automatique (premier sorti)</option>
            {(lots ?? []).map((l) => <option key={l.id} value={l.id} disabled={l.bloque}>{`${l.numero} — ${qte(l.quantite)}${l.dateExpiration ? ` · exp. ${date(l.dateExpiration)}` : ""}${l.bloque ? " (bloqué)" : ""}`}</option>)}
          </select></label>}
        {a.suivi !== "Serie" && !quantiteFixe && <label className="field"><span>Quantité</span>
          <input type="number" step="any" min={0} max={max} value={quantite} onChange={(e) => setQuantite(Number(e.target.value))} /></label>}
      </div>
      {a.suivi === "Serie" && <>
        <div className="filtres"><input placeholder="Filtrer ou scanner un n° de série" value={filtre} onChange={(e) => setFiltre(e.target.value)}
          onKeyDown={(e) => { if (e.key === "Enter") { const n = (sns ?? []).find((x) => x.numero === filtre.trim()); if (n && !series.includes(n.numero)) setSeries([...series, n.numero]); setFiltre(""); } }} />
          <span className="aide">{`${series.length} sélectionné(s)`}</span></div>
        <div className="choix-stock-series">
          {visibles.map((n) => <label key={n.id}><input type="checkbox" checked={series.includes(n.numero)}
            onChange={(e) => setSeries(e.target.checked ? [...series, n.numero] : series.filter((x) => x !== n.numero))} /> <span data-no-i18n>{n.numero}</span></label>)}
          {sns && sns.length === 0 && <p className="aide">Aucun n° de série en stock dans ce dépôt.</p>}
        </div>
      </>}
      {a.suivi !== "Serie" && quantite > max && <p className="erreur">{`Quantité disponible : ${qte(max)}`}</p>}
      <div className="actions"><span style={{ flex: 1 }} />
        <button className="btn primaire" disabled={!ok} onClick={() => onChoix({ article: a, depotId, quantite: a.suivi === "Serie" ? series.length : quantiteFixe ? 1 : quantite, lotId, series })}>{action}</button></div>
    </div>
  );
}
