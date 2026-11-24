import { useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import ArticlePicker from "../components/ArticlePicker";
import { TYPES_MVT, date, money, pct, qte, today } from "../format";
import { Erreur, Field, Info, Options, PageHeader, Pagination, action, bind, useListes, useLoad } from "../ui";
import { arbreFamilles } from "./Articles";

export function EtatStock() {
  const l = useListes();
  const [sp] = useSearchParams();
  const [f, setF] = useState<any>({ depotId: null, zoneId: null, familleId: null, q: "", alerte: sp.get("alerte") ?? "" });
  const { data, error } = useLoad(`/stock/etat${qs(f)}`);
  const b = bind(f, setF);
  const zones = l?.depots.find((d: any) => d.id === f.depotId)?.zones ?? [];
  return (
    <>
      <PageHeader titre="État du stock">
        <Link className="btn" to="/stock/mouvement">Ajustement / transfert</Link>
        <Link className="btn" to="/achats/proposition">Proposition de commande</Link>
        <button className="btn" onClick={() => window.print()}>Imprimer</button>
      </PageHeader>
      <div className="filtres">
        <input placeholder="Article…" {...b.text("q")} />
        <select value={f.depotId ?? ""} onChange={(e) => setF({ ...f, depotId: e.target.value ? Number(e.target.value) : null, zoneId: null })}><Options items={l?.depots} vide="Tous mes dépôts" /></select>
        <select {...b.select("zoneId")} disabled={!f.depotId}><Options items={zones} label="code" vide="Toutes zones" /></select>
        <select {...b.select("familleId")}><Options items={arbreFamilles(l?.familles)} label="libelleArbre" vide="Toutes familles" /></select>
        <select {...b.select("alerte", false)}>
          <option value="">Tous</option><option value="sousMin">Sous le minimum</option><option value="rupture">En rupture</option>
          <option value="surMax">Au-dessus du maximum</option><option value="negatif">Stock négatif</option>
        </select>
      </div>
      <Erreur msg={error} />
      <table className="table">
        <thead><tr><th>Code</th><th>Article</th><th>Famille</th><th>Dépôt</th><th className="num">Quantité</th><th className="num">Min</th><th className="num">Max</th>
          <th className="num">Coût unit.</th><th className="num">Valeur</th><th></th></tr></thead>
        <tbody>
          {data?.items.map((x: any) => (
            <tr key={`${x.id}-${x.depotId}`}>
              <td><Link to={`/articles/${x.id}`}>{x.code}</Link></td><td>{x.designation}</td><td>{x.famille}</td><td>{x.depot}</td>
              <td className={`num ${x.negatif || x.sousMin ? "rouge" : ""}`}>{qte(x.quantite)} {x.unite}</td>
              <td className="num">{x.min || ""}</td><td className="num">{x.max || ""}</td>
              <td className="num">{money(x.cout)}</td><td className="num">{money(x.valeur)}</td>
              <td>{x.rupture ? <span className="badge b-rouge">Rupture</span> : x.sousMin ? <span className="badge b-orange">Sous min</span> : x.surMax ? <span className="badge b-bleu">Sur max</span> : null}</td>
            </tr>
          ))}
        </tbody>
        <tfoot><tr><td colSpan={8}>Valeur totale du stock</td><td className="num">{money(data?.valeurTotale)}</td><td></td></tr></tfoot>
      </table>
    </>
  );
}

export function Mouvements() {
  const l = useListes();
  const [f, setF] = useState<any>({ q: "", depotId: null, type: "", du: "", au: "" });
  const [page, setPage] = useState(1);
  useEffect(() => setPage(1), [f]);
  const { data } = useLoad(`/stock/mouvements${qs({ ...f, page })}`);
  const b = bind(f, setF);
  return (
    <>
      <PageHeader titre="Journal des mouvements de stock" />
      <div className="filtres">
        <input placeholder="Article ou référence…" {...b.text("q")} />
        <select {...b.select("depotId")}><Options items={l?.depots} vide="Tous mes dépôts" /></select>
        <select {...b.select("type", false)}><option value="">Tous types</option>{Object.entries(TYPES_MVT).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
        <label>Du <input {...b.date("du")} /></label><label>Au <input {...b.date("au")} /></label>
      </div>
      <table className="table">
        <thead><tr><th>Date</th><th>Type</th><th>Article</th><th>Dépôt</th><th>Zone</th><th>Lot / série</th><th className="num">Qté</th><th className="num">Coût</th><th>Référence</th><th>Par</th></tr></thead>
        <tbody>
          {data?.items.map((m: any) => (
            <tr key={m.id}>
              <td>{new Date(m.date).toLocaleString("fr-FR")}</td><td>{TYPES_MVT[m.type]}</td>
              <td><Link to={`/articles/${m.articleId}`}>{m.article}</Link> <small>{m.designation}</small></td><td>{m.depot}</td><td>{m.zone}</td><td>{m.lot ?? m.serie}</td>
              <td className={`num ${m.quantite < 0 ? "rouge" : ""}`}>{m.quantite > 0 ? "+" : ""}{qte(m.quantite)}</td><td className="num">{money(m.coutUnitaire)}</td>
              <td>{m.documentId ? <Link to={`/documents/voir/${m.documentId}`}>{m.reference}</Link> : m.reference} {m.motif && <small>{m.motif}</small>}</td><td>{m.utilisateur}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {data && <Pagination page={page} total={data.total} taille={100} onPage={setPage} />}
    </>
  );
}

/** Sélection d'un lot ou de n° de série disponibles pour une sortie. */
export function ChoixTracabilite({ article, depotId, value, onChange }: { article: any; depotId: number | null; value: any; onChange: (v: any) => void }) {
  const { data: lots } = useLoad<any[]>(article?.suivi === "Lot" && depotId ? `/stock/lots-disponibles?articleId=${article.id}&depotId=${depotId}` : null, [article?.id, depotId]);
  const { data: series } = useLoad<any[]>(article?.suivi === "Serie" && depotId ? `/stock/series-disponibles?articleId=${article.id}&depotId=${depotId}` : null, [article?.id, depotId]);
  if (!article || article.suivi === "Aucun") return null;
  if (article.suivi === "Lot")
    return (
      <select value={value.lotId ?? ""} onChange={(e) => onChange({ ...value, lotId: e.target.value ? Number(e.target.value) : null })}>
        <option value="">Lot automatique (FEFO/FIFO)</option>
        {lots?.map((x) => <option key={x.id} value={x.id}>{x.numero} — {qte(x.quantite)}{x.dateExpiration ? ` — exp. ${date(x.dateExpiration)}` : ""}{x.expire ? " (EXPIRÉ)" : ""}{x.bloque ? " (bloqué)" : ""}</option>)}
      </select>
    );
  const choisis: string[] = (value.numerosSerie ?? "").split(",").filter(Boolean);
  return (
    <div>
      <select multiple size={Math.min(6, Math.max(2, series?.length ?? 2))} value={choisis}
        onChange={(e) => { const v = [...e.target.selectedOptions].map((o) => o.value); onChange({ ...value, numerosSerie: v.join(","), quantite: v.length }); }}>
        {series?.map((s) => <option key={s.id} value={s.numero}>{s.numero}</option>)}
      </select>
      <small>{choisis.length} n° sélectionné(s) — Ctrl/Cmd + clic pour plusieurs</small>
    </div>
  );
}

export function MouvementManuel() {
  const l = useListes();
  const [mode, setMode] = useState<"ajustement" | "transfert">("ajustement");
  const [article, setArticle] = useState<any>(null);
  const [s, setS] = useState<any>({ depotId: null, zoneId: null, quantite: 0, coutUnitaire: null, lotId: null, numeroLot: "", dateExpiration: null, numerosSerie: "", motif: "", stockInitial: false, depotCibleId: null, zoneCibleId: null });
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);
  const b = bind(s, setS);
  useEffect(() => { if (l && !s.depotId) setS((x: any) => ({ ...x, depotId: l.depots[0]?.id ?? null })); }, [l]);
  const zones = (id: number | null) => l?.depots.find((d: any) => d.id === id)?.zones ?? [];
  const entree = mode === "ajustement" && s.quantite > 0;

  async function valider() {
    if (!article) return setErr("Choisissez un article.");
    const motif = s.motif || undefined;
    const r = mode === "ajustement"
      ? await action(() => api.post("/stock/ajustement", { ...s, articleId: article.id, motif, coutUnitaire: s.coutUnitaire === "" ? null : s.coutUnitaire,
          lotId: entree ? (s.numeroLot ? null : s.lotId) : s.lotId }), setErr)
      : await action(() => api.post("/stock/transfert", { depotSourceId: s.depotId, depotCibleId: s.depotCibleId, zoneCibleId: s.zoneCibleId, motif,
          lignes: [{ articleId: article.id, quantite: s.quantite, lotId: s.lotId, zoneSourceId: s.zoneId, numerosSerie: s.numerosSerie }] }), setErr);
    if (r) { setOk(`Mouvement ${r.reference} enregistré.`); setS({ ...s, quantite: 0, numeroLot: "", numerosSerie: "", lotId: null }); }
  }

  return (
    <>
      <PageHeader titre="Mouvement manuel de stock" />
      <div className="onglets">
        <button className={mode === "ajustement" ? "actif" : ""} onClick={() => setMode("ajustement")}>Ajustement / stock initial</button>
        <button className={mode === "transfert" ? "actif" : ""} onClick={() => setMode("transfert")}>Transfert entre dépôts / zones</button>
      </div>
      <Erreur msg={err} />
      {ok && <Info>{ok}</Info>}
      <div className="carte form-grille">
        <Field label="Article *" large><ArticlePicker onChange={setArticle} stockable placeholder="Article stocké…" /></Field>
        {article && <p className="large aide">Suivi : {article.suivi === "Aucun" ? "sans lot ni série" : article.suivi === "Lot" ? `par lot${article.gereExpiration ? " avec expiration" : ""}` : "par n° de série"} — stock total {qte(article.stock)}</p>}
        <Field label={mode === "transfert" ? "Dépôt source" : "Dépôt"}>
          <select value={s.depotId ?? ""} onChange={(e) => setS({ ...s, depotId: Number(e.target.value), zoneId: null, lotId: null })}><Options items={l?.depots} vide={false} /></select>
        </Field>
        <Field label={mode === "transfert" ? "Zone source" : "Zone"}><select {...b.select("zoneId")}><Options items={zones(s.depotId)} label={(z) => `${z.code} — ${z.libelle}`} vide="(sans zone / toutes)" /></select></Field>
        {mode === "transfert" && <>
          <Field label="Dépôt destination"><select value={s.depotCibleId ?? ""} onChange={(e) => setS({ ...s, depotCibleId: Number(e.target.value) || null, zoneCibleId: null })}><Options items={l?.depots} vide="Choisir…" /></select></Field>
          <Field label="Zone destination"><select {...b.select("zoneCibleId")}><Options items={zones(s.depotCibleId)} label={(z) => `${z.code} — ${z.libelle}`} vide="(sans zone)" /></select></Field>
        </>}
        <Field label={mode === "ajustement" ? "Quantité (+ entrée / − sortie)" : "Quantité"}><input {...b.num("quantite")} /></Field>

        {article?.suivi === "Lot" && entree && <>
          <Field label="N° de lot (nouveau ou existant)"><input {...b.text("numeroLot")} /></Field>
          <Field label="Date d'expiration"><input {...b.date("dateExpiration")} /></Field>
        </>}
        {article?.suivi === "Serie" && entree && (
          <Field label="N° de série (un par ligne)" large><textarea rows={4} {...b.text("numerosSerie")} /></Field>
        )}
        {article && !entree && article.suivi !== "Aucun" && (
          <Field label={article.suivi === "Lot" ? "Lot" : "N° de série"} large>
            <ChoixTracabilite article={article} depotId={s.depotId} value={s} onChange={(v) => setS({ ...s, ...v, quantite: article.suivi === "Serie" && mode === "ajustement" ? -(v.quantite ?? 0) : v.quantite ?? s.quantite })} />
          </Field>
        )}
        {entree && <>
          <Field label="Coût unitaire HT" aide="Vide = coût actuel ; renseigné = recalcul du CMUP"><input type="number" step="any" value={s.coutUnitaire ?? ""} onChange={(e) => setS({ ...s, coutUnitaire: e.target.value === "" ? null : Number(e.target.value) })} /></Field>
          <div className="field checks"><span>Nature</span><label><input {...b.check("stockInitial")} /> Stock initial (reprise)</label></div>
        </>}
        <Field label={mode === "ajustement" ? "Motif *" : "Motif"}>
          <select {...b.select("motif", false)}><Options items={(l?.motifs ?? []).map((m: any) => ({ ...m, id: m.libelle }))} vide="Choisir…" /></select>
        </Field>
      </div>
      <div className="actions"><button className="btn primaire" onClick={valider}>Enregistrer le mouvement</button></div>
    </>
  );
}

export function Expirations() {
  const l = useListes();
  const [jours, setJours] = useState(60);
  const [depotId, setDepotId] = useState<number | null>(null);
  const { data } = useLoad<any[]>(`/stock/expirations${qs({ jours, depotId })}`);
  return (
    <>
      <PageHeader titre="Lots périmés et à expirer" />
      <div className="filtres">
        <label>Expirant dans les <input type="number" value={jours} style={{ width: 80 }} onChange={(e) => setJours(Number(e.target.value))} /> jours</label>
        <select value={depotId ?? ""} onChange={(e) => setDepotId(e.target.value ? Number(e.target.value) : null)}><Options items={l?.depots} vide="Tous mes dépôts" /></select>
      </div>
      <table className="table">
        <thead><tr><th>Article</th><th>Lot</th><th>Expiration</th><th>Dépôt</th><th className="num">Quantité</th><th className="num">Valeur</th><th></th></tr></thead>
        <tbody>
          {data?.map((x, i) => (
            <tr key={i}>
              <td><Link to={`/articles/${x.articleId}`}>{x.article}</Link> {x.designation}</td><td>{x.lot}</td>
              <td className={x.expire ? "rouge" : ""}>{date(x.dateExpiration)}</td><td>{x.depot}</td>
              <td className="num">{qte(x.quantite)}</td><td className="num">{money(x.valeur)}</td>
              <td>{x.expire ? <span className="badge b-rouge">Périmé</span> : <span className="badge b-orange">Bientôt</span>}</td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={7} className="vide">Aucun lot concerné.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

export function Marges() {
  const l = useListes();
  const [onglet, setOnglet] = useState<"ventes" | "catalogue">("ventes");
  const [f, setF] = useState<any>({ du: `${new Date().getFullYear()}-01-01`, au: today(), axe: "article", familleId: null, q: "" });
  const b = bind(f, setF);
  const { data: ventes } = useLoad(onglet === "ventes" ? `/marges/ventes${qs({ du: f.du, au: f.au, axe: f.axe })}` : null, [onglet]);
  const { data: cat } = useLoad<any[]>(onglet === "catalogue" ? `/marges/articles${qs({ familleId: f.familleId, q: f.q })}` : null, [onglet]);
  return (
    <>
      <PageHeader titre="Marges" />
      <div className="onglets">
        <button className={onglet === "ventes" ? "actif" : ""} onClick={() => setOnglet("ventes")}>Marges réalisées sur ventes</button>
        <button className={onglet === "catalogue" ? "actif" : ""} onClick={() => setOnglet("catalogue")}>Marges théoriques du catalogue</button>
      </div>
      {onglet === "ventes" ? <>
        <div className="filtres">
          <label>Du <input {...b.date("du")} /></label><label>Au <input {...b.date("au")} /></label>
          <select {...b.select("axe", false)}><option value="article">Par article</option><option value="famille">Par famille</option><option value="client">Par client</option></select>
        </div>
        {ventes && (
          <div className="kpis petit">
            <div className="kpi"><span>Chiffre d'affaires HT</span><b>{money(ventes.total.chiffreAffaires)}</b></div>
            <div className="kpi"><span>Coût des ventes</span><b>{money(ventes.total.cout)}</b></div>
            <div className="kpi"><span>Marge brute</span><b>{money(ventes.total.marge.marge)}</b></div>
            <div className="kpi"><span>Taux de marge / de marque</span><b>{pct(ventes.total.marge.tauxMarge)} / {pct(ventes.total.marge.tauxMarque)}</b></div>
          </div>
        )}
        <table className="table">
          <thead><tr><th>{f.axe === "client" ? "Client" : f.axe === "famille" ? "Famille" : "Article"}</th><th className="num">Qté</th><th className="num">CA HT</th><th className="num">Coût</th><th className="num">Marge</th><th className="num">Tx marge</th><th className="num">Tx marque</th></tr></thead>
          <tbody>
            {ventes?.items.map((x: any, i: number) => (
              <tr key={i}><td>{x.libelle}</td><td className="num">{qte(x.quantite)}</td><td className="num">{money(x.chiffreAffaires)}</td><td className="num">{money(x.cout)}</td>
                <td className={`num ${x.marge < 0 ? "rouge" : ""}`}>{money(x.marge)}</td><td className="num">{pct(x.tauxMarge)}</td><td className="num">{pct(x.tauxMarque)}</td></tr>
            ))}
          </tbody>
        </table>
        <p className="aide">Coût = coût de revient enregistré sur chaque ligne à la validation de la facture (valorisation du stock), net des avoirs ; CA après remise globale.</p>
      </> : <>
        <div className="filtres">
          <input placeholder="Article…" {...b.text("q")} />
          <select {...b.select("familleId")}><Options items={arbreFamilles(l?.familles)} label="libelleArbre" vide="Toutes familles" /></select>
        </div>
        <table className="table">
          <thead><tr><th>Article</th><th>Famille</th><th className="num">Coût retenu</th><th className="num">Prix HT</th><th className="num">Marge</th><th className="num">Tx marge</th><th className="num">Tx marque</th><th className="num">Cible</th></tr></thead>
          <tbody>
            {cat?.map((x) => (
              <tr key={x.id}><td><Link to={`/articles/${x.id}`}>{x.code}</Link> {x.designation}</td><td>{x.famille}</td><td className="num">{money(x.cout)}</td><td className="num">{money(x.prixVente)}</td>
                <td className={`num ${x.marge < 0 ? "rouge" : ""}`}>{money(x.marge)}</td><td className={`num ${x.tauxMargeCible && x.tauxMarge < x.tauxMargeCible ? "rouge" : ""}`}>{pct(x.tauxMarge)}</td>
                <td className="num">{pct(x.tauxMarque)}</td><td className="num">{x.tauxMargeCible ? pct(x.tauxMargeCible) : ""}</td></tr>
            ))}
          </tbody>
        </table>
      </>}
    </>
  );
}
