import { locale } from "../i18n";
import EtiquettesModal from "../components/EtiquettesModal";
import { usePeut } from "../App";
import { useEffect, useRef, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import LienPiece from "../components/LienPiece";
import { api, qs } from "../api";
import TierPicker from "../components/TierPicker";
import CodeAuto from "../components/CodeAuto";
import CompteSelect from "../components/CompteSelect";
import { MODES_PRIX, SUIVIS, TYPES_MVT, VALORISATIONS, date, money, pct, qte, UNITES_LOC } from "../format";
import { Badge, Erreur, Field, Info, Options, PageHeader, Pagination, action, bind, invaliderListes, useListes, useLoad } from "../ui";

/** Familles triées en arbre, libellés indentés (Famille › Sous-famille). */
export function arbreFamilles(familles: any[] = []) {
  const res: any[] = [];
  const ajouter = (parent: number | null, niveau: number) =>
    familles.filter((f) => (f.parentId ?? null) === parent).sort((a, b) => a.libelle.localeCompare(b.libelle)).forEach((f) => {
      res.push({ ...f, niveau, libelleArbre: `${"   ".repeat(niveau)}${niveau ? "› " : ""}${f.libelle}` });
      ajouter(f.id, niveau + 1);
    });
  ajouter(null, 0);
  return res;
}

export default function ArticlesList() {
  const l = useListes();
  const [choix, setChoix] = useState<Record<number, any>>({});
  const [etiquettes, setEtiquettes] = useState(false);
  const peut = usePeut();
  const etiq = !!l?.parametres.etiquettesActive && peut("etiquettes");
  const [f, setF] = useState<any>({ q: "", familleId: null, type: "", suivi: "", depotId: null, actif: true });
  const [page, setPage] = useState(1);
  useEffect(() => setPage(1), [f]);
  const { data, error, reload } = useLoad<any>(`/articles${qs({ ...f, page, taille: 50 })}`);
  const b = bind(f, setF);
  // Gestion des articles inactifs : onglet dédié, réactivation à l'unité ou par sélection
  const [sel, setSel] = useState<Set<number>>(new Set());
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);
  useEffect(() => { setSel(new Set()); }, [f.actif]);
  const vueInactifs = f.actif === false;
  const changerStatut = async (ids: number[], actif: boolean) => {
    const r = await action(() => api.post<any>("/articles/statut", { ids, actif }), setErr);
    if (r) { setOk(`${r.modifies} article(s) ${actif ? "réactivé(s)" : "désactivé(s)"}.`); setSel(new Set()); invaliderListes(); reload(); }
  };
  const basculer = (id: number) => setSel((x) => { const n = new Set(x); if (n.has(id)) n.delete(id); else n.add(id); return n; });
  return (
    <>
      <PageHeader titre="Articles & prestations">
        <Link className="btn" to="/stock/familles">Familles</Link>
        <Link className="btn" to="/stock/attributs">Attributs de variantes</Link>
        {etiq && <button className="btn" onClick={() => setEtiquettes(true)}>Étiquettes{Object.keys(choix).length ? ` (${Object.keys(choix).length})` : ""}</button>}
        <Link className="btn primaire d-creer" to="/articles/nouveau">+ Nouvel article</Link>
      </PageHeader>
      {etiquettes && <EtiquettesModal initiales={Object.values(choix).map((a: any) => ({ id: a.id, code: a.code, designation: a.designation, quantite: 1 }))}
        onClose={() => setEtiquettes(false)} />}
      <div className="filtres">
        <input placeholder="Code, désignation, code-barres, réf. fournisseur…" {...b.text("q")} />
        <select {...b.select("familleId")}><Options items={arbreFamilles(l?.familles)} label="libelleArbre" vide="Toutes familles" /></select>
        <select {...b.select("type", false)}><option value="">Articles et prestations</option><option value="Article">Articles</option><option value="Prestation">Prestations</option></select>
        <select {...b.select("suivi", false)}><option value="">Tout suivi</option>{Object.entries(SUIVIS).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
        <select {...b.select("depotId")}><Options items={l?.depots} vide="Tous mes dépôts" /></select>
      </div>
      <div className="onglets statut-articles" role="tablist">
        <button className={f.actif === true ? "actif" : ""} onClick={() => setF({ ...f, actif: true })}>Actifs{data?.compteurs ? ` (${data.compteurs.actifs})` : ""}</button>
        <button className={vueInactifs ? "actif" : ""} onClick={() => setF({ ...f, actif: false })}>Inactifs{data?.compteurs ? ` (${data.compteurs.inactifs})` : ""}</button>
        <button className={f.actif == null ? "actif" : ""} onClick={() => setF({ ...f, actif: null })}>Tous</button>
      </div>
      <Erreur msg={error ?? err} />
      {ok && <div className="alerte succes">{ok}</div>}
      {vueInactifs && (
        <div className="actions compta-barre">
          <span className="aide">Les articles inactifs ne sont plus proposés dans les pièces ; leur fiche, leur stock et leur historique restent consultables.</span>
          <button className="btn primaire d-modifier" disabled={sel.size === 0} onClick={() => changerStatut([...sel], true)}>Réactiver la sélection ({sel.size})</button>
        </div>
      )}
      <table className="table">
        <thead><tr>{vueInactifs && <th style={{ width: 28 }}><input type="checkbox" className="d-modifier" title="Tout sélectionner" checked={!!data?.items.length && data.items.every((a: any) => sel.has(a.id))}
          onChange={(e) => setSel(e.target.checked ? new Set(data!.items.map((a: any) => a.id)) : new Set())} /></th>}{etiq && !vueInactifs && <th style={{ width: 28 }}><input type="checkbox" title="Tout sélectionner" checked={!!data?.items.length && data.items.every((a: any) => choix[a.id])}
          onChange={(e) => { const n = { ...choix }; data?.items.filter((a: any) => !a.estModele).forEach((a: any) => { if (e.target.checked) n[a.id] = a; else delete n[a.id]; }); setChoix(n); }} /></th>}<th>Code</th><th>Désignation</th><th>Famille</th><th>Suivi</th><th className="num">Coût</th><th className="num">Prix HT</th><th>TVA</th><th className="num">Stock</th>{f.actif !== true && <th></th>}</tr></thead>
        <tbody>
          {data?.items.map((a: any) => (
            <tr key={a.id} className={a.actif ? "" : "inactif"}>
              {vueInactifs && <td><input type="checkbox" className="d-modifier" checked={sel.has(a.id)} onChange={() => basculer(a.id)} aria-label="Sélectionner" /></td>}
              {etiq && !vueInactifs && <td>{!a.estModele && <input type="checkbox" checked={!!choix[a.id]} onChange={(e) => { const n = { ...choix }; if (e.target.checked) n[a.id] = a; else delete n[a.id]; setChoix(n); }} />}</td>}
              <td><Link to={`/articles/${a.id}`}>{a.code}</Link></td>
              <td><span className="article-cellule">{a.aImage ? <img className="vignette-article" src={`/api/articles/${a.id}/image`} alt="" loading="lazy" /> : null}
                <span>{a.designation} {a.estModele && <Badge statut="Valide" libelle={`${a.nbVariantes} variante(s)`} />}{a.type === "Prestation" && <Badge statut="Brouillon" libelle="Prestation" />}
                {a.usage && a.usage !== "AchatVente" && <Badge statut="Brouillon" libelle={USAGES[a.usage as keyof typeof USAGES]} />}</span></span></td>
              <td>{a.famille}</td>
              <td>{a.suivi !== "Aucun" ? SUIVIS[a.suivi] : ""}{a.gereExpiration ? " + DLC" : ""}</td>
              <td className="num">{a.gereStock ? money(a.coutMoyen || a.prixAchatHt) : ""}</td>
              <td className="num">{a.modePrix === "Fixe" ? money(a.prixVenteHt) : <i>{MODES_PRIX[a.modePrix]}</i>}</td>
              <td>{a.tva} %</td>
              <td className={`num ${a.gereStock && a.stockMin > 0 && a.stock <= a.stockMin ? "rouge" : ""}`}>{a.gereStock && a.type === "Article" ? `${qte(a.stock)} ${a.unite ?? ""}` : ""}</td>
              {f.actif !== true && <td>{!a.actif
                ? <button className="btn petit d-modifier" onClick={() => changerStatut([a.id], true)}>Réactiver</button>
                : <Badge statut="Valide" libelle="Actif" />}</td>}
            </tr>
          ))}
          {data?.items.length === 0 && <tr><td colSpan={12} className="doux">{vueInactifs ? "Aucun article inactif." : "Aucun article ne correspond aux filtres."}</td></tr>}
        </tbody>
      </table>
      {data && <Pagination page={page} total={data.total} taille={50} onPage={setPage} />}
    </>
  );
}

const nouvelArticle = (l: any) => ({
  id: 0, code: "", designation: "", type: "Article", usage: "AchatVente", image: null, actif: true, gereStock: true, suivi: "Aucun", gereExpiration: false,
  delaiAlerteExpirationJours: 30, valorisation: "Cmup", modePrix: "Fixe", prixVenteHt: 0, prixAchatHt: 0, tauxMarge: 0,
  prixVenteMinHt: 0, stockMin: 0, stockMax: 0, delaiApproJours: 0, quantiteMinCommande: 0, multipleCommande: 0,
  louable: false, uniteLocation: "Jour", prixLocationJour: 0, prixLocationSemaine: 0, prixLocationMois: 0, cautionLocation: 0,
  tauxTvaId: l?.tva.find((t: any) => t.parDefaut)?.id ?? l?.tva[0]?.id,
});

export function ArticleForm() {
  const { id } = useParams();
  const nav = useNavigate();
  const l = useListes();
  const [a, setA] = useState<any>(null);
  const [info, setInfo] = useState<any>(null);
  const [fournisseur, setFournisseur] = useState("");
  const [onglet, setOnglet] = useState("general");
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);

  const charger = () => {
    if (!id || id === "nouveau") return;
    api.get(`/articles/${id}`).then((r) => {
      setA(r.article); setInfo(r);
      setFournisseur(r.article.fournisseurPrincipal ? `${r.article.fournisseurPrincipal.code} — ${r.article.fournisseurPrincipal.raisonSociale}` : "");
    }).catch((e) => setErr(e.message));
  };
  useEffect(() => { if (id === "nouveau" && l) setA(nouvelArticle(l)); else charger(); /* eslint-disable-next-line */ }, [id, l]);
  if (!a || !l) return <Erreur msg={err} />;
  const b = bind(a, setA);
  const taux = l.tva.find((t: any) => t.id === a.tauxTvaId)?.taux ?? 0;
  const cout = a.valorisation === "DernierPrixAchat" ? a.dernierPrixAchat : a.valorisation === "Standard" ? a.prixAchatHt : a.coutMoyen || a.prixAchatHt;
  const pv = a.modePrix === "Fixe" ? a.prixVenteHt : Math.round(cout * (1 + a.tauxMarge / 100) * 1000) / 1000;
  const margeMt = pv - cout;
  const stockable = a.type === "Article" && a.gereStock;
  const verrouSuivi = info?.aDesMouvements;

  function choisirFamille(fid: number | null) {
    const fa = l.familles.find((x: any) => x.id === fid);
    if (!fa || a.id) return setA({ ...a, familleId: fid });
    // Nouvel article : on reprend les valeurs par défaut de la famille
    setA({ ...a, familleId: fid, tauxTvaId: fa.tauxTvaId ?? a.tauxTvaId, suivi: fa.suivi, gereExpiration: fa.gereExpiration,
      valorisation: fa.valorisation, modePrix: fa.modePrix, tauxMarge: fa.tauxMarge || a.tauxMarge });
  }

  async function enregistrer() {
    const r = await action(() => (a.id ? api.put(`/articles/${a.id}`, a) : api.post("/articles", a)), setErr);
    if (!r) return;
    setOk("Enregistré.");
    invaliderListes();
    if (!a.id) nav(`/articles/${r.id}`, { replace: true }); else charger();
  }
  async function supprimer() {
    if (!window.confirm("Supprimer cet article (et ses variantes) ?")) return;
    try { const r = await api.del(`/articles/${a.id}`); if (r?.message) { setOk(r.message); charger(); } else nav("/articles"); }
    catch (e: any) { setErr(e.message); }
  }

  const onglets: [string, string][] = [["general", "Général"], ["stock", "Stock & traçabilité"], ["prix", "Prix & marge"], ["appro", "Approvisionnement"]];
  if (l?.parametres?.comptabiliteActive) onglets.push(["compta", "Comptabilité"]);
  if (l?.parametres?.locationActive && a.type === "Article") onglets.splice(3, 0, ["location", a.louable ? "Location ✓" : "Location"]);
  if (a.id && !a.modeleId && a.type === "Article") onglets.push(["variantes", a.estModele ? `Variantes (${info?.variantes?.length ?? 0})` : "Variantes"]);
  if (a.id && stockable && !a.estModele) {
    onglets.push(["quantites", "Stock par dépôt"]);
    if (a.suivi === "Lot") onglets.push(["lots", "Lots"]);
    if (a.suivi === "Serie") onglets.push(["series", "N° de série"]);
    onglets.push(["mouvements", "Mouvements"]);
  }

  return (
    <>
      <PageHeader titre={
        <span className="titre-article">
          <ImageArticle image={a.image} modele={!a.image && a.modeleId ? a.modeleId : null} onChange={(image) => setA({ ...a, image })} onErreur={setErr} />
          <span>{a.id ? <>{a.code} — {a.designation} {!a.actif && <Badge statut="Annule" libelle="Inactif" />}</> : "Nouvel article"}</span>
        </span>
      }>
        <Link className="btn" to="/articles">← Liste</Link>
        {a.modeleId && <Link className="btn" to={`/articles/${a.modeleId}`}>Modèle : {a.modele?.code}</Link>}
        {a.id > 0 && <button className="btn d-modifier" onClick={async () => {
          const actif = !a.actif;
          if (!actif && !window.confirm("Désactiver cet article ? Il ne sera plus proposé dans les pièces ; sa fiche et son historique restent consultables, et il se réactive à tout moment.")) return;
          const r = await action(() => api.post<any>("/articles/statut", { ids: [a.id], actif }), setErr);
          if (r) { setA({ ...a, actif }); invaliderListes(); }
        }}>{a.actif ? "Désactiver" : "Réactiver"}</button>}
        {a.id > 0 && <button className="btn danger d-supprimer" onClick={supprimer}>Supprimer</button>}
        <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
      </PageHeader>
      <Erreur msg={err} />
      {ok && <Info>{ok}</Info>}
      {a.id > 0 && !a.actif && (
        <div className="alerte avertissement bandeau-inactif">
          <span>Cet article est <b>inactif</b> : il n'est plus proposé dans les pièces de vente, d'achat ni de stock. Sa fiche et son historique restent consultables.</span>
          <button className="btn primaire petit d-modifier" onClick={async () => {
            const r = await action(() => api.post<any>("/articles/statut", { ids: [a.id], actif: true }), setErr);
            if (r) { setA({ ...a, actif: true }); invaliderListes(); }
          }}>Réactiver l'article</button>
        </div>
      )}
      {a.modeleId && info?.article?.valeursVariante && (
        <Info>Variante : {info.article.valeursVariante.map((v: any) => v.attributValeur?.libelle).join(" · ")}. Les modifications du modèle peuvent être propagées depuis sa fiche.</Info>
      )}
      <div className="onglets">
        {onglets.map(([k, lib]) => <button key={k} className={onglet === k ? "actif" : ""} onClick={() => setOnglet(k)}>{lib}</button>)}
      </div>

      {onglet === "general" && (
        <div className="carte form-grille">
          <Field label="Code"><CodeAuto sequence={a.type === "Prestation" ? "PRE" : "ART"} value={a.code} existant={a.id > 0} familleId={a.familleId} onChange={(v) => setA({ ...a, code: v })} /></Field>
          <Field label="Type">
            <select {...b.select("type", false)}><option value="Article">Article</option><option value="Prestation">Prestation de service</option></select>
          </Field>
          <Field label="Usage" aide={a.usage === "Achat" ? "Absent des ventes, du point de vente et de la restauration" : a.usage === "Vente" ? "Absent des achats et des propositions de réapprovisionnement" : undefined}>
            <select {...b.select("usage", false)}>{Object.entries(USAGES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
          </Field>
          <Field label="Code-barres (EAN)"><input {...b.text("codeBarre")} /></Field>
          <Field label="Marque"><input {...b.text("marque")} /></Field>
          <Field label="Désignation *" large><input {...b.text("designation")} /></Field>
          <Field label="Famille">
            <select value={a.familleId ?? ""} onChange={(e) => choisirFamille(e.target.value ? Number(e.target.value) : null)}>
              <Options items={arbreFamilles(l.familles)} label="libelleArbre" />
            </select>
          </Field>
          <Field label="Unité"><select {...b.select("uniteId")}><Options items={l.unites} label={(u) => `${u.code} — ${u.libelle}`} /></select></Field>
          <Field label="TVA"><select {...b.select("tauxTvaId")}><Options items={l.tva} vide={false} /></select></Field>
          <Field label="Référence fournisseur"><input {...b.text("referenceFournisseur")} /></Field>
          <Field label="Description" large><textarea {...b.text("description")} /></Field>
          <div className="field checks"><span>État</span><label><input {...b.check("actif")} /> Actif</label></div>
        </div>
      )}

      {onglet === "stock" && (
        <div className="carte form-grille">
          {a.type === "Prestation" ? <p className="large aide">Une prestation n'est pas gérée en stock.</p> : <>
            <div className="field checks"><span>Stock</span><label><input {...b.check("gereStock")} disabled={verrouSuivi} /> Géré en stock</label></div>
            <Field label="Traçabilité" aide={verrouSuivi ? "Verrouillé : l'article a des mouvements" : undefined}>
              <select {...b.select("suivi", false)} disabled={!a.gereStock || verrouSuivi}>
                {Object.entries(SUIVIS).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
              </select>
            </Field>
            <div className="field checks"><span>Péremption</span>
              <label><input {...b.check("gereExpiration")} disabled={a.suivi === "Aucun" || verrouSuivi} /> Date d'expiration (DLC/DLUO) obligatoire</label>
            </div>
            <Field label="Alerte avant expiration (jours)"><input {...b.num("delaiAlerteExpirationJours")} disabled={!a.gereExpiration} /></Field>
            <Field label="Valorisation des sorties">
              <select {...b.select("valorisation", false)}>
                {Object.entries(VALORISATIONS).map(([k, v]) => <option key={k} value={k} disabled={k === "PrixLot" && a.suivi === "Aucun"}>{v}</option>)}
              </select>
            </Field>
            <Field label="Stock minimum (général)" aide="Appliqué au dépôt par défaut sans seuil propre"><input {...b.num("stockMin")} /></Field>
            <Field label="Stock maximum (général)"><input {...b.num("stockMax")} /></Field>
            {a.id > 0 && <div className="large"><SeuilsDepots articleId={a.id} depots={l.depots} seuils={info?.seuils ?? []} onSaved={charger} /></div>}
          </>}
        </div>
      )}

      {onglet === "prix" && (
        <div className="grille2">
          <div className="carte form-grille">
            <Field label="Mode de prix de vente">
              <select {...b.select("modePrix", false)}>
                {Object.entries(MODES_PRIX).map(([k, v]) => <option key={k} value={k} disabled={k === "ParLot" && a.suivi !== "Lot"}>{v}</option>)}
              </select>
            </Field>
            {a.modePrix === "Fixe" ? <>
              <Field label="Prix de vente HT"><input {...b.num("prixVenteHt")} /></Field>
              <Field label="Prix de vente TTC" aide="Saisir le TTC recalcule le HT">
                <input type="number" step="any" value={Math.round(a.prixVenteHt * (1 + taux / 100) * 1000) / 1000}
                  onChange={(e) => setA({ ...a, prixVenteHt: Math.round((Number(e.target.value) / (1 + taux / 100)) * 1000) / 1000 })} />
              </Field>
            </> : (
              <Field label="Prix de référence HT (si coût inconnu)"><input {...b.num("prixVenteHt")} /></Field>
            )}
            <Field label="Taux de marge sur coût (%)" aide="Utilisé en mode « coût + marge » et « par lot »"><input {...b.num("tauxMarge")} /></Field>
            {a.modePrix === "Fixe" && cout > 0 && (
              <Field label="Calculer le prix depuis la marge">
                <button className="btn" onClick={() => setA({ ...a, prixVenteHt: Math.round(cout * (1 + a.tauxMarge / 100) * 1000) / 1000 })}>Prix = coût × (1 + marge)</button>
              </Field>
            )}
            <Field label="Prix plancher HT" aide="Blocage à la validation d'une facture en dessous"><input {...b.num("prixVenteMinHt")} /></Field>
            <Field label="Prix d'achat standard HT"><input {...b.num("prixAchatHt")} /></Field>
          </div>
          <div className="carte totaux">
            <h2>Analyse de marge</h2>
            <table><tbody>
              <tr><td>Coût moyen pondéré (CMUP)
                {a.id > 0 && <button className="btn lien d-modifier" title="Corriger le coût moyen (tracé dans les mouvements)" onClick={async () => {
                  const v = window.prompt("Nouveau coût moyen pondéré HT :", String(Math.round(a.coutMoyen * 1000) / 1000));
                  if (v == null) return;
                  const n = Number(v.replace(",", "."));
                  if (!Number.isFinite(n) || n < 0) { setErr("Coût moyen invalide."); return; }
                  const motif = window.prompt("Motif de la correction (facultatif) :", "Écart d'arrondi") ?? "";
                  if (await action(() => api.post(`/articles/${a.id}/cout-moyen`, { coutMoyen: n, motif }), setErr)) charger();
                }}>Corriger</button>}
              </td><td className="num">{money(a.coutMoyen)}</td></tr>
              <tr><td>Dernier prix d'achat</td><td className="num">{money(a.dernierPrixAchat)}</td></tr>
              <tr><td>Prix d'achat standard</td><td className="num">{money(a.prixAchatHt)}</td></tr>
              <tr className="fort"><td>Coût retenu ({VALORISATIONS[a.valorisation]})</td><td className="num">{money(cout)}</td></tr>
              <tr><td>Prix de vente HT</td><td className="num">{money(pv)}</td></tr>
              <tr><td>Prix de vente TTC</td><td className="num">{money(pv * (1 + taux / 100))}</td></tr>
              <tr className="total"><td>Marge unitaire</td><td className="num">{money(margeMt)}</td></tr>
              <tr><td>Taux de marge (sur coût)</td><td className="num">{cout ? pct((margeMt / cout) * 100) : "—"}</td></tr>
              <tr><td>Taux de marque (sur prix)</td><td className="num">{pv ? pct((margeMt / pv) * 100) : "—"}</td></tr>
              <tr><td>Coefficient</td><td className="num">{cout ? (pv / cout).toFixed(3) : "—"}</td></tr>
            </tbody></table>
            {a.modePrix === "ParLot" && <p className="aide">Prix par lot : prix fixé sur le lot, sinon coût du lot + taux de marge. Voir l'onglet Lots.</p>}
          </div>
        </div>
      )}

      {onglet === "location" && (
        <div className="carte form-grille">
          <div className="field large checks"><span>Location</span>
            <label><input {...b.check("louable")} /> <b>Article louable</b> (matériel, équipement, véhicule… proposé dans les contrats de location)</label>
          </div>
          {a.louable && <>
            <Field label="Unité de tarif par défaut"><select {...b.select("uniteLocation", false)}>{Object.entries(UNITES_LOC).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
            <Field label="Prix HT / jour"><input {...b.num("prixLocationJour")} /></Field>
            <Field label="Prix HT / semaine"><input {...b.num("prixLocationSemaine")} /></Field>
            <Field label="Prix HT / mois"><input {...b.num("prixLocationMois")} /></Field>
            <Field label="Caution par unité"><input {...b.num("cautionLocation")} /></Field>
            <p className="aide large">Le matériel loué sort d'un dépôt de location vers le dépôt technique « Matériel en location chez les clients » et y revient au retour : il reste valorisé dans le stock. Gérez-le de préférence par n° de série pour suivre chaque équipement.</p>
          </>}
        </div>
      )}

      {onglet === "compta" && (
        <div className="carte form-grille">
          <Field label="Compte de vente (produit)" aide="Par défaut : compte de la famille, sinon ventes de marchandises / prestations de services.">
            <CompteSelect value={a.compteVente} natures={["Produit"]} defaut="famille ou ventes" onChange={(v) => setA({ ...a, compteVente: v })} /></Field>
          <Field label="Compte d'achat (charge)" aide="Par défaut : compte de la famille, sinon achats de marchandises.">
            <CompteSelect value={a.compteAchat} natures={["Charge", "Actif"]} defaut="famille ou achats" onChange={(v) => setA({ ...a, compteAchat: v })} /></Field>
          <p className="large aide">Ordre d'application lors de la comptabilisation : article, puis famille (et ses familles parentes), puis compte par défaut. Affectation en masse : Comptabilité › Affectation des comptes.</p>
        </div>
      )}

      {onglet === "appro" && (
        <div className="carte form-grille">
          {a.id > 0 ? <div className="large"><FournisseursArticle articleId={a.id} onSaved={charger} /></div> : (
            <Field label="Fournisseur principal" large aide="Après création, vous pourrez ajouter d'autres fournisseurs">
              <TierPicker value={a.fournisseurPrincipalId} type="fournisseur" label={fournisseur}
                onChange={(t) => { setA({ ...a, fournisseurPrincipalId: t.id }); setFournisseur(`${t.code} — ${t.raisonSociale}`); }} />
            </Field>)}
          <Field label="Délai d'approvisionnement (jours)"><input {...b.num("delaiApproJours")} /></Field>
          <Field label="Quantité minimale de commande"><input {...b.num("quantiteMinCommande")} /></Field>
          <Field label="Multiple de commande (colisage)"><input {...b.num("multipleCommande")} /></Field>
          <p className="large aide">Les seuils min/max (onglet Stock) déclenchent les propositions de commande : quand stock + commandes en cours ≤ min, on propose de commander jusqu'au max.</p>
        </div>
      )}

      {onglet === "variantes" && <Variantes article={a} info={info} attributs={l.attributs} onChange={charger} setErr={setErr} />}
      {onglet === "quantites" && <StockArticle stock={info?.stock ?? []} unite={a.unite?.code} />}
      {onglet === "lots" && <LotsArticle articleId={a.id} modePrix={a.modePrix} tauxMarge={a.tauxMarge} />}
      {onglet === "series" && <SeriesArticle articleId={a.id} />}
      {onglet === "mouvements" && <MouvementsArticle articleId={a.id} />}
    </>
  );
}

/** Fournisseurs de l'article : référence, prix, délai, minimum ; un favori (fournisseur principal). */
function FournisseursArticle({ articleId, onSaved }: { articleId: number; onSaved: () => void }) {
  const { data } = useLoad<any[]>(`/articles/${articleId}/fournisseurs`, [articleId]);
  const [liste, setListe] = useState<any[] | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState(false);
  useEffect(() => { if (data) setListe(data); }, [data]);
  if (!liste) return null;
  const maj = (i: number, p: any) => { setOk(false); setListe(liste.map((x, j) => (j === i ? { ...x, ...p } : p.favori ? { ...x, favori: false } : x))); };
  return (
    <>
      <h3>Fournisseurs</h3>
      <Erreur msg={err} />
      <table className="table edit">
        <thead><tr><th>Favori</th><th>Fournisseur</th><th>Réf. fournisseur</th><th style={{ width: 110 }}>Prix achat HT</th><th style={{ width: 80 }}>Rem. %</th>
          <th style={{ width: 80 }}>Délai (j)</th><th style={{ width: 90 }}>Qté min.</th><th>Dernier prix pratiqué</th><th></th></tr></thead>
        <tbody>
          {liste.map((x, i) => (
            <tr key={x.fournisseurId}>
              <td className="centre"><input type="radio" name="favori" checked={!!x.favori} onChange={() => maj(i, { favori: true })} title="Fournisseur favori (principal)" /></td>
              <td>{x.fournisseur}</td>
              <td><input value={x.reference ?? ""} onChange={(e) => maj(i, { reference: e.target.value })} /></td>
              <td><input type="number" step="any" value={x.prixAchatHt} onChange={(e) => maj(i, { prixAchatHt: Number(e.target.value) })} /></td>
              <td><input type="number" step="any" value={x.remisePct} onChange={(e) => maj(i, { remisePct: Number(e.target.value) })} /></td>
              <td><input type="number" value={x.delaiJours} onChange={(e) => maj(i, { delaiJours: Number(e.target.value) })} /></td>
              <td><input type="number" step="any" value={x.quantiteMinimum} onChange={(e) => maj(i, { quantiteMinimum: Number(e.target.value) })} /></td>
              <td>{x.dernier && x.dernier.source !== "article" && x.dernier.source !== "fiche fournisseur"
                ? <>{money(x.dernier.prixUnitaireHt)}{x.dernier.remisePct ? ` −${x.dernier.remisePct} %` : ""} <small className="aide">{x.dernier.source} du {date(x.dernier.date)}</small></> : <span className="aide">—</span>}</td>
              <td><button className="btn lien" onClick={() => { setOk(false); setListe(liste.filter((_, j) => j !== i)); }}>✕</button></td>
            </tr>
          ))}
          <tr className="ajout"><td colSpan={9}><TierPicker type="fournisseur" value={null} label="" onChange={(t) => {
            if (!t || liste.some((x) => x.fournisseurId === t.id)) return;
            setOk(false);
            setListe([...liste, { fournisseurId: t.id, fournisseur: `${t.code} — ${t.raisonSociale}`, reference: "", prixAchatHt: 0, remisePct: 0, delaiJours: 0, quantiteMinimum: 0, favori: liste.length === 0 }]);
          }} /></td></tr>
        </tbody>
      </table>
      <p className="aide">Le favori est le fournisseur principal (propositions de réapprovisionnement). Dans un bon de commande, le prix proposé est le dernier prix pratiqué par le fournisseur choisi (facture, réception ou commande), sinon le prix de cette fiche.</p>
      <div className="actions">
        <button className="btn" onClick={async () => {
          const r = await action(() => api.put(`/articles/${articleId}/fournisseurs`, liste.map(({ fournisseur, dernier, ...x }) => x)).then(() => true), setErr);
          if (r) { setOk(true); onSaved(); }
        }}>Enregistrer les fournisseurs</button>
        {ok && <span className="aide">Enregistré.</span>}
      </div>
    </>
  );
}

function SeuilsDepots({ articleId, depots, seuils, onSaved }: any) {
  const [s, setS] = useState<any[]>(() => depots.map((d: any) => {
    const x = seuils.find((y: any) => y.depotId === d.id);
    return { depotId: d.id, actif: !!x, stockMin: x?.stockMin ?? 0, stockMax: x?.stockMax ?? 0, zoneParDefautId: x?.zoneParDefautId ?? null };
  }));
  const [err, setErr] = useState<string | null>(null);
  const maj = (i: number, p: any) => setS(s.map((x, j) => (j === i ? { ...x, ...p } : x)));
  return (
    <>
      <h3>Seuils et zone par dépôt</h3>
      <Erreur msg={err} />
      <table className="table edit">
        <thead><tr><th>Dépôt</th><th>Référencé</th><th>Stock min</th><th>Stock max</th><th>Zone par défaut</th></tr></thead>
        <tbody>
          {s.map((x, i) => {
            const d = depots.find((y: any) => y.id === x.depotId);
            return (
              <tr key={x.depotId}>
                <td>{d.code} — {d.libelle}</td>
                <td><input type="checkbox" checked={x.actif} onChange={(e) => maj(i, { actif: e.target.checked })} /></td>
                <td><input type="number" step="any" value={x.stockMin} disabled={!x.actif} onChange={(e) => maj(i, { stockMin: Number(e.target.value) })} /></td>
                <td><input type="number" step="any" value={x.stockMax} disabled={!x.actif} onChange={(e) => maj(i, { stockMax: Number(e.target.value) })} /></td>
                <td><select value={x.zoneParDefautId ?? ""} disabled={!x.actif} onChange={(e) => maj(i, { zoneParDefautId: e.target.value ? Number(e.target.value) : null })}>
                  <Options items={d.zones} label={(z) => `${z.code} — ${z.libelle}`} /></select></td>
              </tr>
            );
          })}
        </tbody>
      </table>
      <p className="aide">« Référencé » rend l'article visible aux utilisateurs du dépôt même sans stock.</p>
      <button className="btn" onClick={async () => {
        if (await action(() => api.put(`/articles/${articleId}/seuils`, s.filter((x) => x.actif)).then(() => true), setErr)) onSaved();
      }}>Enregistrer les seuils</button>
    </>
  );
}

function Variantes({ article, info, attributs, onChange, setErr }: any) {
  const [choix, setChoix] = useState<Record<number, number[]>>(() => {
    const init: Record<number, number[]> = {};
    (info?.variantes ?? []).forEach((v: any) => v.valeurs.forEach((x: any) => { init[x.attributId] = [...new Set([...(init[x.attributId] ?? []), x.attributValeurId])]; }));
    return init;
  });
  const basculer = (aid: number, vid: number) => {
    const l = choix[aid] ?? [];
    setChoix({ ...choix, [aid]: l.includes(vid) ? l.filter((x) => x !== vid) : [...l, vid] });
  };
  const nb = Object.values(choix).filter((l) => l.length).reduce((p, l) => p * l.length, 1);
  return (
    <>
      <div className="carte">
        <h2>Générer les variantes</h2>
        <p className="aide">Cochez les valeurs : une variante est créée pour chaque combinaison (ex. 3 tailles × 2 couleurs = 6 articles).
          Chaque variante est un article à part entière (code, code-barres, stock, prix propres) qui hérite des caractéristiques du modèle.
          Les attributs se gèrent dans <Link to="/stock/attributs">Attributs de variantes</Link>.</p>
        {attributs.map((at: any) => (
          <div key={at.id} className="attribut-ligne">
            <b>{at.libelle}</b>
            {at.valeurs.sort((x: any, y: any) => x.ordre - y.ordre).map((v: any) => (
              <label key={v.id} className={`puce ${(choix[at.id] ?? []).includes(v.id) ? "on" : ""}`}>
                <input type="checkbox" checked={(choix[at.id] ?? []).includes(v.id)} onChange={() => basculer(at.id, v.id)} /> {v.libelle}
              </label>
            ))}
          </div>
        ))}
        <div className="actions">
          <button className="btn primaire" disabled={!Object.values(choix).some((l) => l.length)} onClick={async () => {
            const r = await action(() => api.post(`/articles/${article.id}/variantes`, {
              attributs: Object.entries(choix).map(([k, v]) => ({ attributId: Number(k), valeurIds: v })), separateur: "-",
            }), setErr, `Générer jusqu'à ${nb} variante(s) ? Les combinaisons existantes sont conservées.`);
            if (r) { window.alert(`${r.crees} variante(s) créée(s).`); onChange(); }
          }}>Générer ({nb} combinaison{nb > 1 ? "s" : ""})</button>
          {article.estModele && <button className="btn" onClick={async () => {
            const r = await action(() => api.post(`/articles/${article.id}/propager`), setErr,
              "Recopier famille, TVA, prix, marge, suivi, fournisseur et seuils du modèle sur toutes les variantes ?");
            if (r) { window.alert(`${r.variantes} variante(s) mise(s) à jour.`); onChange(); }
          }}>Propager le modèle aux variantes</button>}
        </div>
      </div>
      {info?.variantes?.length > 0 && (
        <div className="carte">
          <table className="table">
            <thead><tr><th>Code</th><th>Désignation</th><th>Valeurs</th><th>Code-barres</th><th className="num">Coût</th><th className="num">Prix HT</th><th className="num">Stock</th></tr></thead>
            <tbody>
              {info.variantes.map((v: any) => (
                <tr key={v.id} className={v.actif ? "" : "inactif"}>
                  <td><Link to={`/articles/${v.id}`}>{v.code}</Link></td><td>{v.designation}</td>
                  <td>{v.valeurs.map((x: any) => x.libelle).join(" · ")}</td><td>{v.codeBarre}</td>
                  <td className="num">{money(v.coutMoyen)}</td><td className="num">{money(v.prixVenteHt)}</td><td className="num">{qte(v.stock)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </>
  );
}

function StockArticle({ stock, unite }: { stock: any[]; unite?: string }) {
  return (
    <div className="carte">
      <table className="table">
        <thead><tr><th>Dépôt</th><th>Zone</th><th>Lot</th><th>Expiration</th><th className="num">Quantité</th></tr></thead>
        <tbody>
          {stock.map((s) => (
            <tr key={s.id}><td>{s.depot}</td><td>{s.zone}</td><td>{s.lot}</td>
              <td className={s.expiration && s.expiration < new Date().toISOString().slice(0, 10) ? "rouge" : ""}>{date(s.expiration)}</td>
              <td className={`num ${s.quantite < 0 ? "rouge" : ""}`}>{qte(s.quantite)} {unite}</td></tr>
          ))}
          {stock.length === 0 && <tr><td colSpan={5} className="vide">Aucun stock dans vos dépôts.</td></tr>}
        </tbody>
        <tfoot><tr><td colSpan={4}>Total</td><td className="num">{qte(stock.reduce((s, x) => s + x.quantite, 0))}</td></tr></tfoot>
      </table>
      <div className="actions">
        <Link className="btn" to="/stock/bons/corrections/nouveau">Corriger le stock…</Link>
        <Link className="btn" to="/stock/bons/transferts/nouveau">Transférer…</Link>
      </div>
    </div>
  );
}

function LotsArticle({ articleId, modePrix, tauxMarge }: any) {
  const { data, reload } = useLoad<any[]>(`/articles/${articleId}/lots`);
  const [err, setErr] = useState<string | null>(null);
  const maj = async (lot: any, patch: any) => { if (await action(() => api.put(`/articles/${articleId}/lots/${lot.id}`, { ...lot, ...patch }), setErr)) reload(); };
  const auj = new Date().toISOString().slice(0, 10);
  return (
    <div className="carte">
      <Erreur msg={err} />
      <table className="table edit">
        <thead><tr><th>Lot</th><th>Fournisseur</th><th>Reçu le</th><th>Fabrication</th><th>Expiration</th><th className="num">Coût</th>
          <th>Prix de vente HT du lot</th><th className="num">Stock</th><th>Bloqué</th></tr></thead>
        <tbody>
          {data?.map((x) => (
            <tr key={x.id} className={x.quantite <= 0 ? "inactif" : ""}>
              <td><b>{x.numero}</b></td><td>{x.fournisseur}</td><td>{date(x.dateReception)}</td><td>{date(x.dateFabrication)}</td>
              <td className={x.dateExpiration && x.dateExpiration < auj ? "rouge" : ""}>
                <input type="date" value={x.dateExpiration ?? ""} onChange={(e) => maj(x, { dateExpiration: e.target.value || null })} /></td>
              <td className="num">{money(x.coutUnitaire)}</td>
              <td><input type="number" step="any" value={x.prixVenteHt ?? ""} disabled={modePrix !== "ParLot"}
                placeholder={money(x.coutUnitaire * (1 + tauxMarge / 100))}
                onChange={(e) => maj(x, { prixVenteHt: e.target.value === "" ? null : Number(e.target.value) })} /></td>
              <td className="num">{qte(x.quantite)}</td>
              <td><input type="checkbox" checked={x.bloque} onChange={(e) => maj(x, { bloque: e.target.checked })} title="Lot bloqué (quarantaine) : exclu des sorties automatiques" /></td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={9} className="vide">Aucun lot : les lots sont créés à la réception ou par ajustement.</td></tr>}
        </tbody>
      </table>
    </div>
  );
}

function SeriesArticle({ articleId }: { articleId: number }) {
  const [statut, setStatut] = useState("EnStock");
  const { data } = useLoad<any[]>(`/articles/${articleId}/series${statut ? `?statut=${statut}` : ""}`);
  return (
    <div className="carte">
      <div className="filtres">
        <select value={statut} onChange={(e) => setStatut(e.target.value)}>
          <option value="">Tous</option><option value="EnStock">En stock</option><option value="Vendu">Vendus</option>
          <option value="RetourneFournisseur">Retournés fournisseur</option><option value="Rebut">Rebut</option>
        </select>
      </div>
      <table className="table">
        <thead><tr><th>N° de série</th><th>Statut</th><th>Dépôt</th><th className="num">Coût</th><th>Expiration</th><th>Facture</th></tr></thead>
        <tbody>
          {data?.map((s) => (
            <tr key={s.id}><td><b>{s.numero}</b></td><td>{s.statut}</td><td>{s.depot}</td><td className="num">{money(s.coutUnitaire)}</td>
              <td>{date(s.dateExpiration)}</td><td>{s.facture && <Link to={`/documents/voir/${s.documentVenteId}`}>{s.facture}</Link>}</td></tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

export function MouvementsArticle({ articleId }: { articleId: number }) {
  const { data } = useLoad(`/stock/mouvements?articleId=${articleId}&taille=200`);
  return (
    <div className="carte">
      <table className="table">
        <thead><tr><th>Date</th><th>Type</th><th>Dépôt</th><th>Zone</th><th>Lot / série</th><th className="num">Qté</th><th className="num">Coût</th><th className="num">CMUP après</th><th>Référence</th><th>Par</th></tr></thead>
        <tbody>
          {data?.items.map((m: any) => (
            <tr key={m.id}>
              <td>{new Date(m.date).toLocaleString(locale)}</td><td>{TYPES_MVT[m.type]}</td><td>{m.depot}</td><td>{m.zone}</td><td>{m.lot ?? m.serie}</td>
              <td className={`num ${m.quantite < 0 ? "rouge" : ""}`}>{m.quantite > 0 ? "+" : ""}{qte(m.quantite)}</td>
              <td className="num">{money(m.coutUnitaire)}</td><td className="num">{money(m.coutMoyenApres)}</td>
              <td><LienPiece x={m}>{m.reference}</LienPiece> {m.motif && <small>{m.motif}</small>}</td>
              <td>{m.utilisateur}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

const USAGES = { AchatVente: "Achat et vente", Vente: "Vente seulement", Achat: "Achat seulement" };

/** Réduit l'image choisie (600 px au plus, WebP) avant de l'enregistrer dans la fiche. */
function reduireImage(fichier: File): Promise<string> {
  return new Promise((ok, ko) => {
    const url = URL.createObjectURL(fichier);
    const img = new Image();
    img.onload = () => {
      const k = Math.min(1, 600 / Math.max(img.width, img.height));
      const c = document.createElement("canvas");
      c.width = Math.max(1, Math.round(img.width * k)); c.height = Math.max(1, Math.round(img.height * k));
      c.getContext("2d")!.drawImage(img, 0, 0, c.width, c.height);
      URL.revokeObjectURL(url);
      ok(c.toDataURL("image/webp", 0.85));
    };
    img.onerror = () => { URL.revokeObjectURL(url); ko(new Error("Ce fichier n'est pas une image lisible.")); };
    img.src = url;
  });
}

/**
 * Image de l'article, à côté de son nom dans l'en-tête de la fiche : cliquer la vignette pour choisir ou changer l'image,
 * ✕ pour la retirer. PNG, JPEG ou WebP, réduite à 600 px ; conservée à l'enregistrement de la fiche.
 */
function ImageArticle({ image, modele, onChange, onErreur }: { image: string | null; modele: number | null; onChange: (v: string | null) => void; onErreur: (m: string | null) => void }) {
  const fichier = useRef<HTMLInputElement>(null);
  const apercu = image ?? (modele ? `/api/articles/${modele}/image` : null);
  const titre = image ? "Changer l'image (PNG, JPEG ou WebP) — enregistrez la fiche pour la conserver"
    : modele ? "Image du modèle — cliquer pour choisir une image propre à cet article" : "Choisir une image (PNG, JPEG ou WebP)";
  return (
    <span className="image-entete">
      <input ref={fichier} type="file" accept="image/png,image/jpeg,image/webp" hidden onChange={async (e) => {
        const f = e.target.files?.[0]; e.target.value = "";
        if (!f) return;
        try { onErreur(null); onChange(await reduireImage(f)); } catch (ex: any) { onErreur(ex.message); }
      }} />
      <button type="button" className={`image-entete-vignette${apercu ? "" : " vide"}`} title={titre} aria-label={titre} onClick={() => fichier.current?.click()}>
        {apercu ? <img src={apercu} alt="" onError={(e) => { (e.target as HTMLImageElement).style.visibility = "hidden"; }} /> : <span>+ Image</span>}
      </button>
      {image && <button type="button" className="image-entete-retirer d-modifier" title="Retirer l'image" aria-label="Retirer l'image" onClick={() => onChange(null)}>✕</button>}
    </span>
  );
}
