import { useEffect, useMemo, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api } from "../api";
import ArticlePicker from "../components/ArticlePicker";
import { STATUTS_INV, date, money, qte, today } from "../format";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, action, bind, useListes, useLoad } from "../ui";
import { arbreFamilles } from "./Articles";
import { usePeut } from "../App";

export function InventairesList() {
  const l = useListes();
  const nav = useNavigate();
  const { data } = useLoad<any[]>("/inventaires");
  const [n, setN] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const b = n ? bind(n, setN) : null;
  return (
    <>
      <PageHeader titre="Inventaires">
        <button className="btn primaire d-creer" onClick={() => { setErr(null); setN({ depotId: l?.depots[0]?.id, zoneId: null, familleId: null, libelle: "", date: today(), inclureArticlesSansStock: true }); }}>+ Nouvel inventaire</button>
      </PageHeader>
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Libellé</th><th>Dépôt</th><th>Zone</th><th className="num">Lignes comptées</th><th className="num">Valeur des écarts</th><th>Statut</th></tr></thead>
        <tbody>
          {data?.map((i) => (
            <tr key={i.id}>
              <td><Link to={`/stock/inventaires/${i.id}`}>{i.numero}</Link></td><td>{date(i.date)}</td><td>{i.libelle}</td><td>{i.depot}</td><td>{i.zone ?? "Tout le dépôt"}</td>
              <td className="num">{i.nbComptees} / {i.nbLignes}</td><td className={`num ${i.valeurEcart < 0 ? "rouge" : ""}`}>{money(i.valeurEcart)}</td>
              <td><Badge statut={i.statut} libelle={STATUTS_INV[i.statut]} /></td>
            </tr>
          ))}
        </tbody>
      </table>
      {n && b && (
        <Modal titre="Nouvel inventaire" onClose={() => setN(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Dépôt"><select value={n.depotId ?? ""} onChange={(e) => setN({ ...n, depotId: Number(e.target.value), zoneId: null })}><Options items={l?.depots} vide={false} /></select></Field>
            <Field label="Zone" aide="Vide = inventaire complet du dépôt"><select {...b.select("zoneId")}><Options items={l?.depots.find((d: any) => d.id === n.depotId)?.zones} label={(z) => `${z.code} — ${z.libelle}`} vide="Tout le dépôt" /></select></Field>
            <Field label="Famille (inventaire tournant)"><select {...b.select("familleId")}><Options items={arbreFamilles(l?.familles)} label="libelleArbre" vide="Toutes" /></select></Field>
            <Field label="Date"><input {...b.date("date")} /></Field>
            <Field label="Libellé" large><input {...b.text("libelle")} placeholder="Inventaire annuel 2026…" /></Field>
            <div className="field large checks"><span>Contenu</span><label><input {...b.check("inclureArticlesSansStock")} /> Inclure les articles référencés dans le dépôt sans stock</label></div>
          </div>
          <div className="modal-actions">
            <button className="btn" onClick={() => setN(null)}>Annuler</button>
            <button className="btn primaire" onClick={async () => { const r = await action(() => api.post("/inventaires", n), setErr); if (r) nav(`/stock/inventaires/${r.id}`); }}>Créer (photo du stock)</button>
          </div>
        </Modal>
      )}
    </>
  );
}

export function InventaireSaisie() {
  const { id } = useParams();
  const { data, reload } = useLoad(`/inventaires/${id}`, [id]);
  const [lignes, setLignes] = useState<any[]>([]);
  const [filtre, setFiltre] = useState({ q: "", ecarts: false, nonComptes: false });
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);
  const [ajout, setAjout] = useState<any>(null);
  const [modifie, setModifie] = useState(false);
  useEffect(() => { if (data) { setLignes(data.lignes); setModifie(false); } }, [data]);
  const peut = usePeut();
  const nav = useNavigate();
  const inv = data?.inventaire;
  const ouvert = inv?.statut === "EnComptage";
  const visibles = useMemo(() => lignes.filter((x) =>
    (!filtre.q || `${x.code} ${x.designation} ${x.lot ?? ""} ${x.serie ?? ""}`.toLowerCase().includes(filtre.q.toLowerCase()))
    && (!filtre.nonComptes || x.quantiteComptee == null)
    && (!filtre.ecarts || (x.quantiteComptee != null && x.quantiteComptee !== x.quantiteTheorique))), [lignes, filtre]);
  if (!inv) return null;
  const valeurEcart = lignes.reduce((s, x) => s + (x.quantiteComptee == null ? 0 : (x.quantiteComptee - x.quantiteTheorique) * x.coutUnitaire), 0);

  const saisir = (lid: number, v: string) => { setModifie(true); setLignes(lignes.map((x) => (x.id === lid ? { ...x, quantiteComptee: v === "" ? null : Number(v) } : x))); };
  async function enregistrer(nouvelles: any[] = []) {
    const payload = [...lignes.filter((x) => x.id > 0).map((x) => ({ id: x.id, articleId: x.articleId, quantiteComptee: x.quantiteComptee })), ...nouvelles];
    if (await action(() => api.put(`/inventaires/${id}/comptage`, payload).then(() => true), setErr)) { setOk("Comptage enregistré."); reload(); return true; }
    return false;
  }

  return (
    <>
      <PageHeader titre={<>{inv.numero} — {inv.depot?.libelle}{inv.zone ? ` / zone ${inv.zone.code}` : ""} <Badge statut={inv.statut} libelle={STATUTS_INV[inv.statut]} /></>}>
        <Link className="btn" to="/stock/inventaires">← Liste</Link>
        <button className="btn" onClick={() => window.print()}>Imprimer la feuille de comptage</button>
        {inv.statut !== "Valide" && peut("inventaires", "supprimer") && (
          <button className="btn danger" onClick={async () => {
            if (await action(() => api.del(`/inventaires/${id}`).then(() => true), setErr,
              `Supprimer l'inventaire ${inv.numero} et ses ${lignes.length} lignes de comptage ? Cette action est définitive.`)) nav("/stock/inventaires");
          }}>Supprimer</button>
        )}
        {ouvert && <>
          <button className="btn" onClick={() => setAjout({ article: null, zoneId: inv.zoneId, lotId: null, nouveauLot: "", nouveauLotExpiration: null, nouvelleSerie: "", quantiteComptee: 1 })}>+ Article trouvé</button>
          <button className="btn danger" onClick={async () => { if (await action(() => api.post(`/inventaires/${id}/annuler`).then(() => true), setErr, "Annuler cet inventaire ?")) reload(); }}>Annuler</button>
          <button className="btn" disabled={!modifie} onClick={() => enregistrer()}>Enregistrer le comptage</button>
          <button className="btn primaire" onClick={async () => {
            if (modifie && !(await enregistrer())) return;
            const zero = window.confirm("Les lignes non comptées doivent-elles être mises à zéro ?\nOK = mise à zéro · Annuler = conservées à la quantité théorique");
            if (await action(() => api.post(`/inventaires/${id}/valider`, { nonComptesAZero: zero }).then(() => true), setErr,
              `Valider l'inventaire ? Les écarts (${money(valeurEcart)}) seront passés en mouvements de stock.`)) reload();
          }}>Valider l'inventaire</button>
        </>}
      </PageHeader>
      <Erreur msg={err} />
      {ok && <Info>{ok}</Info>}
      <div className="kpis petit">
        <div className="kpi"><span>Lignes</span><b>{lignes.length}</b></div>
        <div className="kpi"><span>Comptées</span><b>{lignes.filter((x) => x.quantiteComptee != null).length}</b></div>
        <div className="kpi"><span>Lignes en écart</span><b>{lignes.filter((x) => x.quantiteComptee != null && x.quantiteComptee !== x.quantiteTheorique).length}</b></div>
        <div className={`kpi ${valeurEcart < 0 ? "alerte-kpi" : ""}`}><span>Valeur des écarts</span><b>{money(valeurEcart)}</b></div>
      </div>
      <div className="filtres">
        <input placeholder="Filtrer : article, lot, série…" value={filtre.q} onChange={(e) => setFiltre({ ...filtre, q: e.target.value })} />
        <label><input type="checkbox" checked={filtre.nonComptes} onChange={(e) => setFiltre({ ...filtre, nonComptes: e.target.checked })} /> Non comptés</label>
        <label><input type="checkbox" checked={filtre.ecarts} onChange={(e) => setFiltre({ ...filtre, ecarts: e.target.checked })} /> Écarts</label>
      </div>
      <table className="table edit">
        <thead><tr><th>Zone</th><th>Code</th><th>Article</th><th>Lot / série</th><th>Expiration</th><th className="num">Théorique</th><th style={{ width: 120 }}>Compté</th><th className="num">Écart</th><th className="num">Valeur écart</th></tr></thead>
        <tbody>
          {visibles.map((x) => {
            const ec = x.quantiteComptee == null ? null : x.quantiteComptee - x.quantiteTheorique;
            return (
              <tr key={x.id}>
                <td>{x.zone}</td><td>{x.code}</td><td>{x.designation}</td><td>{x.lot ?? x.serie}</td><td>{date(x.expiration)}</td>
                <td className="num">{qte(x.quantiteTheorique)} {x.unite}</td>
                <td>{ouvert ? <input type="number" step="any" min={0} value={x.quantiteComptee ?? ""} onChange={(e) => saisir(x.id, e.target.value)} /> : qte(x.quantiteComptee)}</td>
                <td className={`num ${ec ? (ec < 0 ? "rouge" : "vert") : ""}`}>{ec == null ? "" : (ec > 0 ? "+" : "") + qte(ec)}</td>
                <td className="num">{ec ? money(ec * x.coutUnitaire) : ""}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
      {ajout && <AjoutLigne inv={inv} ajout={ajout} setAjout={setAjout} onAdd={async (lg: any) => { if (await enregistrer([lg])) setAjout(null); }} />}
    </>
  );
}

function AjoutLigne({ inv, ajout, setAjout, onAdd }: any) {
  const l = useListes();
  const { data: lots } = useLoad<any[]>(ajout.article?.suivi === "Lot" ? `/articles/${ajout.article.id}/lots` : null, [ajout.article?.id]);
  const b = bind(ajout, setAjout);
  const a = ajout.article;
  return (
    <Modal titre="Ajouter un article compté" onClose={() => setAjout(null)}>
      <div className="form-grille">
        <Field label="Article" large><ArticlePicker stockable onChange={(x) => setAjout({ ...ajout, article: x, quantiteComptee: x.suivi === "Serie" ? 1 : ajout.quantiteComptee })} /></Field>
        <Field label="Zone"><select {...b.select("zoneId")}><Options items={l?.depots.find((d: any) => d.id === inv.depotId)?.zones} label="code" vide="(sans zone)" /></select></Field>
        {a?.suivi === "Lot" && <>
          <Field label="Lot existant"><select {...b.select("lotId")}><Options items={lots ?? []} label="numero" vide="(nouveau lot)" /></select></Field>
          {!ajout.lotId && <><Field label="Nouveau n° de lot"><input {...b.text("nouveauLot")} /></Field><Field label="Expiration"><input {...b.date("nouveauLotExpiration")} /></Field></>}
        </>}
        {a?.suivi === "Serie" && <Field label="N° de série trouvé"><input {...b.text("nouvelleSerie")} /></Field>}
        <Field label="Quantité comptée"><input {...b.num("quantiteComptee")} disabled={a?.suivi === "Serie"} /></Field>
      </div>
      <div className="modal-actions">
        <button className="btn" onClick={() => setAjout(null)}>Annuler</button>
        <button className="btn primaire" disabled={!a} onClick={() => onAdd({
          articleId: a.id, zoneId: ajout.zoneId, lotId: ajout.lotId, nouveauLot: ajout.nouveauLot || null, nouveauLotExpiration: ajout.nouveauLotExpiration,
          nouvelleSerie: ajout.nouvelleSerie || null, quantiteComptee: ajout.quantiteComptee,
        })}>Ajouter</button>
      </div>
    </Modal>
  );
}
