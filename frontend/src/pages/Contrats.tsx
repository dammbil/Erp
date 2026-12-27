import { BoutonMessage } from "../components/EnvoiMessage";
import { Fragment, useEffect, useRef, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import { usePeut } from "../App";
import ArticlePicker from "../components/ArticlePicker";
import PiecesJointes from "../components/PiecesJointes";
import TierPicker from "../components/TierPicker";
import { ECHEANCES_CONTRAT, NATURES_CONTRAT, PERIODICITES_CONTRAT, STATUTS_CONTRAT, STATUTS_DOC, date, money, today } from "../format";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, action, bind, useListes, useLoad } from "../ui";
import { locale } from "../i18n";

const typeTiers = (nature: string) => (nature === "Fournisseur" ? "fournisseur" : nature === "Client" ? "client" : "tous");

/** Texte d'un contrat mis en forme : titre, intitulés en capitales, articles numérotés, blancs à compléter. */
export function TexteContrat({ texte }: { texte: string }) {
  const lignes = (texte ?? "").split("\n");
  return (
    <div className="contrat-texte" data-no-i18n>
      {lignes.map((l, i) => {
        if (i === 0) return <h2 key={i} className="contrat-titre">{l}</h2>;
        if (/^Article \d+ — /.test(l)) return <h3 key={i}>{l}</h3>;
        if (!l.trim()) return <div key={i} className="contrat-espace" />;
        const fort = l.trim().length > 3 && l === l.toUpperCase() && /[A-ZÉÈ]/.test(l);
        const parts = l.split(/(………………)/);
        return <p key={i} className={fort ? "contrat-intitule" : undefined}>{parts.map((p, j) => p === "………………" ? <mark key={j} className="contrat-blanc">{p}</mark> : <Fragment key={j}>{p}</Fragment>)}</p>;
      })}
    </div>
  );
}

// ---------------------------------------------------------------- Liste

export function ContratsCommerciauxList() {
  const [sp] = useSearchParams();
  const [f, setF] = useState<any>({ q: "", statut: sp.get("statut") ?? "", nature: "", categorieId: "", tierId: sp.get("tierId") ?? "", echeanceJours: sp.get("echeance") ?? "" });
  const { data, error } = useLoad<any>(`/contrats${qs(f)}`, [JSON.stringify(f)]);
  const { data: alertes } = useLoad<any[]>("/contrats/alertes");
  const { data: refs } = useLoad<any>("/contrats/referentiels");
  const [voirAlertes, setVoirAlertes] = useState(true);
  const b = bind(f, setF);
  const ind = data?.indicateurs;
  return (
    <>
      <PageHeader titre="Contrats">
        <Link className="btn" to="/contrats/parametres">Modèles et clauses</Link>
        <Link className="btn primaire d-creer" to={`/contrats/nouveau${f.tierId ? `?tierId=${f.tierId}` : ""}`}>+ Nouveau contrat</Link>
      </PageHeader>
      <Erreur msg={error} />
      {ind && (
        <div className="kpis">
          <button className="kpi" onClick={() => setF({ ...f, statut: "EnVigueur", echeanceJours: "" })}><span>En vigueur</span><b>{ind.enVigueur}</b></button>
          <button className="kpi" onClick={() => setF({ ...f, statut: "", echeanceJours: "" })}><span>En rédaction / revue</span><b>{ind.enRedaction}</b></button>
          <button className="kpi" onClick={() => setF({ ...f, statut: "", echeanceJours: "60" })}><span>Échéance sous 60 jours</span><b>{ind.aEcheance}</b></button>
          <button className="kpi" onClick={() => setF({ ...f, statut: "Expire", echeanceJours: "" })}><span>Expirés</span><b>{ind.expires}</b></button>
          <div className="kpi"><span>Récurrent annuel HT (clients)</span><b>{money(ind.recurrentAnnuel)}</b></div>
        </div>
      )}
      {alertes && alertes.length > 0 && (
        <div className="carte">
          <h2 style={{ cursor: "pointer" }} onClick={() => setVoirAlertes(!voirAlertes)}>Points d'attention ({alertes.length}) {voirAlertes ? "▾" : "▸"}</h2>
          {voirAlertes && (
            <table className="table">
              <thead><tr><th>Date</th><th>Contrat</th><th>Cocontractant</th><th>Objet</th><th>À faire</th></tr></thead>
              <tbody>
                {alertes.map((a, i) => (
                  <tr key={i} className={a.type === "Retard" || a.type === "Expire" ? "ligne-alerte" : undefined}>
                    <td>{date(a.date)}</td><td><Link to={`/contrats/${a.id}`}>{a.numero}</Link></td><td>{a.tiers}</td><td>{a.objet}</td>
                    <td><Badge statut={a.type === "Retard" || a.type === "Expire" ? "Annule" : a.type === "Facturation" ? "Valide" : "EnCours"} libelle={a.message} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}
      <div className="filtres">
        <input placeholder="N°, objet, cocontractant…" {...b.text("q")} />
        <select {...b.select("statut", false)}><option value="">Tous statuts</option>{Object.entries(STATUTS_CONTRAT).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
        <select {...b.select("nature", false)}><option value="">Toutes natures</option>{Object.entries(NATURES_CONTRAT).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
        <select {...b.select("categorieId", false)}><option value="">Toutes catégories</option>{refs?.categories.map((c: any) => <option key={c.id} value={c.id}>{c.libelle}</option>)}</select>
        <select {...b.select("echeanceJours", false)}><option value="">Toutes échéances</option><option value="30">Échéance sous 30 j</option><option value="60">Sous 60 j</option><option value="90">Sous 90 j</option></select>
      </div>
      <table className="table">
        <thead><tr><th>N°</th><th>Objet</th><th>Cocontractant</th><th>Catégorie</th><th>Effet</th><th>Échéance</th><th className="num">Montant HT</th><th>Facturation</th><th>Statut</th></tr></thead>
        <tbody>
          {data?.items.map((c: any) => (
            <tr key={c.id}>
              <td><Link to={`/contrats/${c.id}`}>{c.numero}</Link>{c.nbAvenants > 0 && <small> · {c.nbAvenants} avenant(s)</small>}</td>
              <td>{c.objet}</td><td><Link to={`/tiers/${c.tierId}`}>{c.tiers}</Link></td><td>{c.categorie ?? NATURES_CONTRAT[c.nature]}</td>
              <td>{date(c.dateDebut)}</td><td>{c.dateFin ? date(c.dateFin) : "Indéterminée"}{c.reconductionTacite && <small title="Tacite reconduction"> ↻</small>}</td>
              <td className="num">{c.montantHt ? money(c.montantHt) : ""}</td>
              <td>{c.periodicite !== "Aucune" ? <>{PERIODICITES_CONTRAT[c.periodicite]}{c.prochaineFacturation && <small> · {date(c.prochaineFacturation)}</small>}</> : ""}</td>
              <td><Badge statut={c.statut} libelle={STATUTS_CONTRAT[c.statut]} /></td>
            </tr>
          ))}
          {data && data.items.length === 0 && <tr><td colSpan={9} className="vide">Aucun contrat.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

// ---------------------------------------------------------------- Formulaire

const VIDE = {
  tierId: null, objet: "", categorieId: null, modeleId: null, nature: "Client", titre: "", reference: "", langue: "fr", roleSociete: "", roleTiers: "",
  dateDebut: today(), dateFin: null, dureeMois: 12, reconductionTacite: true, dureeReconductionMois: null, preavisJours: 30, montantHt: 0, tauxTvaId: null,
  articleId: null, periodicite: "Aucune", prochaineFacturation: null, delaiPaiementJours: 30, signataireSociete: null, qualiteSignataireSociete: null,
  signataireTiers: null, qualiteSignataireTiers: null, lieuSignature: null, exemplaires: 0, responsable: "", notes: "",
};

export function ContratCommercialForm() {
  const { id } = useParams();
  const [sp] = useSearchParams();
  const nav = useNavigate();
  const l = useListes();
  const { data: refs } = useLoad<any>("/contrats/referentiels");
  const [c, setC] = useState<any>(null);
  const [tier, setTier] = useState<string>("");
  const [article, setArticle] = useState<string>("");
  const [err, setErr] = useState<string | null>(null);
  const [apercu, setApercu] = useState<string | null>(null);
  const zone = useRef<HTMLTextAreaElement | null>(null);

  useEffect(() => {
    if (id) api.get<any>(`/contrats/${id}`).then((r) => { setC({ ...r.contrat, articles: r.contrat.articles.map((a: any) => ({ ...a })) }); setTier(`${r.contrat.tier.code} — ${r.contrat.tier.nom}`); })
      .catch((e) => setErr(e.message));
    else {
      const t = sp.get("tierId");
      setC({ ...VIDE, tierId: t ? Number(t) : null });
      if (t) api.get<any>(`/tiers/${t}`).then((x) => setTier(`${x.tier?.code ?? x.code} — ${x.tier?.raisonSociale ?? x.raisonSociale}`)).catch(() => {});
    }
  }, [id]);
  if (!c || !refs || !l) return <Erreur msg={err} />;
  const b = bind(c, setC);
  const edition = !!id;

  function choisirCategorie(v: string) {
    const cat = refs.categories.find((x: any) => x.id === Number(v));
    if (!cat) { setC({ ...c, categorieId: null }); return; }
    setC({ ...c, categorieId: cat.id, nature: cat.nature, modeleId: edition ? c.modeleId : cat.modeleId, dureeMois: cat.dureeMois, preavisJours: cat.preavisJours,
      reconductionTacite: cat.reconductionTacite, periodicite: cat.nature === "Client" ? cat.periodicite : "Aucune" });
  }
  const majArticle = (i: number, p: any) => setC({ ...c, articles: c.articles.map((a: any, j: number) => (j === i ? { ...a, ...p } : a)) });
  const deplacer = (i: number, d: number) => {
    const a = [...c.articles]; const j = i + d; if (j < 0 || j >= a.length) return;
    [a[i], a[j]] = [a[j], a[i]]; setC({ ...c, articles: a });
  };
  function ajouterClause(code: string) {
    const k = refs.clauses.find((x: any) => x.code === code);
    if (k) setC({ ...c, articles: [...c.articles, { titre: k.titre, texte: k.texte, clauseCode: k.code }] });
  }
  function insererVariable(v: string) {
    const el = zone.current; const jeton = `{{${v}}}`;
    if (!el) { navigator.clipboard?.writeText(jeton); return; }
    const i = Number(el.dataset.index); const debut = el.selectionStart, fin = el.selectionEnd;
    const champ = i < 0 ? "preambule" : "texte";
    const valeur = (i < 0 ? c.preambule : c.articles[i].texte) as string;
    const nouveau = valeur.slice(0, debut) + jeton + valeur.slice(fin);
    if (i < 0) setC({ ...c, [champ]: nouveau }); else majArticle(i, { texte: nouveau });
    setTimeout(() => { el.focus(); el.selectionStart = el.selectionEnd = debut + jeton.length; }, 0);
  }

  async function enregistrer(ouvrir = true) {
    const corps = { ...c, montantHt: Number(c.montantHt) || 0, dureeMois: c.dureeMois ? Number(c.dureeMois) : null, preavisJours: Number(c.preavisJours) || 0,
      dureeReconductionMois: c.dureeReconductionMois ? Number(c.dureeReconductionMois) : null, delaiPaiementJours: Number(c.delaiPaiementJours) || 0,
      exemplaires: Number(c.exemplaires) || 0, dateFin: c.dateFin || null, prochaineFacturation: c.prochaineFacturation || null,
      articles: edition ? c.articles.map((a: any) => ({ titre: a.titre, texte: a.texte, clauseCode: a.clauseCode ?? null })) : null,
      preambule: edition ? c.preambule : null };
    const r = await action(() => (edition ? api.put<any>(`/contrats/${id}`, corps) : api.post<any>("/contrats", corps)), setErr);
    if (r && ouvrir) nav(`/contrats/${r.id}`);
    return r;
  }
  async function voirApercu() {
    if (await enregistrer(false)) { const r = await api.get<any>(`/contrats/${id}`); setApercu(r.texte); }
  }

  return (
    <>
      <PageHeader titre={edition ? `Contrat ${c.numero}` : "Nouveau contrat"}>
        <Link className="btn" to={edition ? `/contrats/${id}` : "/contrats"}>Annuler</Link>
        {edition && <button className="btn" onClick={voirApercu}>Aperçu du texte</button>}
        <button className="btn primaire" onClick={() => enregistrer()}>Enregistrer</button>
      </PageHeader>
      <Erreur msg={err} />
      {c.commentaireRevue && <div className="alerte">Revue : {c.commentaireRevue}</div>}
      <div className="carte">
        <h2>Parties et objet</h2>
        <div className="form-grille">
          <Field label="Catégorie"><select value={c.categorieId ?? ""} onChange={(e) => choisirCategorie(e.target.value)}><option value="">—</option>
            {refs.categories.filter((x: any) => x.actif || x.id === c.categorieId).map((x: any) => <option key={x.id} value={x.id}>{x.libelle}</option>)}</select></Field>
          <Field label="Nature"><select {...b.select("nature", false)}>{Object.entries(NATURES_CONTRAT).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
          {!edition && <Field label="Modèle" aide="Préambule et clauses repris du modèle (modifiables ensuite)">
            <select {...b.select("modeleId")}><option value="">— (contrat vierge)</option>{refs.modeles.filter((m: any) => m.actif).map((m: any) => <option key={m.id} value={m.id}>{m.libelle}</option>)}</select></Field>}
          <Field label="Cocontractant *" large>
            <TierPicker value={c.tierId} label={tier} type={typeTiers(c.nature)} onChange={(t) => { setC({ ...c, tierId: t.id }); setTier(`${t.code} — ${t.raisonSociale}`); }} />
          </Field>
          <Field label="Objet du contrat *" large aide="Repris dans le texte : « Le présent contrat a pour objet … »"><input {...b.text("objet")} placeholder="la maintenance préventive et corrective du parc informatique du Client" /></Field>
          <Field label="Titre imprimé"><input {...b.text("titre")} placeholder="Repris du modèle" /></Field>
          <Field label="Référence (offre, commande, appel d'offres)"><input {...b.text("reference")} /></Field>
          <Field label="Désignation de la société" aide="ex. le Prestataire"><input {...b.text("roleSociete")} placeholder="selon le modèle" /></Field>
          <Field label="Désignation du cocontractant" aide="ex. le Client"><input {...b.text("roleTiers")} placeholder="selon le modèle" /></Field>
        </div>
      </div>
      <div className="carte">
        <h2>Durée et renouvellement</h2>
        <div className="form-grille">
          <Field label="Prise d'effet *"><input type="date" {...b.text("dateDebut")} /></Field>
          <Field label="Durée (mois)" aide="Vide : durée indéterminée"><input type="number" min={0} {...b.text("dureeMois")} /></Field>
          <Field label="Échéance" aide="Vide : calculée depuis la durée"><input type="date" value={c.dateFin ?? ""} onChange={(e) => setC({ ...c, dateFin: e.target.value || null })} /></Field>
          <Field label="Préavis (jours)" aide="Non-reconduction ou résiliation à l'échéance"><input type="number" min={0} {...b.text("preavisJours")} /></Field>
          <div className="field checks"><span /><label><input type="checkbox" checked={!!c.reconductionTacite} onChange={(e) => setC({ ...c, reconductionTacite: e.target.checked })} /> Tacite reconduction</label></div>
          {c.reconductionTacite && <Field label="Durée de chaque reconduction (mois)" aide="Vide : durée initiale"><input type="number" min={1} value={c.dureeReconductionMois ?? ""} onChange={(e) => setC({ ...c, dureeReconductionMois: e.target.value || null })} /></Field>}
        </div>
      </div>
      <div className="carte">
        <h2>Conditions financières</h2>
        <div className="form-grille">
          <Field label={c.periodicite === "Unique" || c.periodicite === "Aucune" ? "Montant HT" : "Montant HT par période"}><input type="number" step="0.001" min={0} {...b.text("montantHt")} /></Field>
          <Field label="Taxe"><select {...b.select("tauxTvaId")}><Options items={l.tva} label={(t: any) => `${t.libelle} (${t.taux} %)`} vide="Taux de l'article" /></select></Field>
          {c.nature === "Client" && <>
            <Field label="Facturation"><select {...b.select("periodicite", false)}>{Object.entries(PERIODICITES_CONTRAT).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
            {c.periodicite !== "Aucune" && <Field label="Prochaine facturation" aide="Vide : date de prise d'effet"><input type="date" value={c.prochaineFacturation ?? ""} onChange={(e) => setC({ ...c, prochaineFacturation: e.target.value || null })} /></Field>}
            {c.periodicite !== "Aucune" && <Field label="Article facturé" aide="Vide : ligne libre reprenant l'objet">
              <ArticlePicker usage="vente" label={article || (c.articleId ? `#${c.articleId}` : "")} placeholder="(ligne libre)" onChange={(a) => { setC({ ...c, articleId: a?.id ?? null }); setArticle(a ? `${a.code} — ${a.designation}` : ""); }} /></Field>}
          </>}
          <Field label="Délai de paiement (jours)"><input type="number" min={0} {...b.text("delaiPaiementJours")} /></Field>
        </div>
      </div>
      <div className="carte">
        <h2>Signature et suivi</h2>
        <div className="form-grille">
          <Field label="Signataire de la société" aide={refs.defauts.contratsSignataire ? `Par défaut : ${refs.defauts.contratsSignataire}` : undefined}><input value={c.signataireSociete ?? ""} onChange={(e) => setC({ ...c, signataireSociete: e.target.value })} /></Field>
          <Field label="Qualité"><input value={c.qualiteSignataireSociete ?? ""} onChange={(e) => setC({ ...c, qualiteSignataireSociete: e.target.value })} placeholder="Gérant" /></Field>
          <Field label="Signataire du cocontractant" aide="Par défaut : contact principal du tiers"><input value={c.signataireTiers ?? ""} onChange={(e) => setC({ ...c, signataireTiers: e.target.value })} /></Field>
          <Field label="Qualité"><input value={c.qualiteSignataireTiers ?? ""} onChange={(e) => setC({ ...c, qualiteSignataireTiers: e.target.value })} /></Field>
          <Field label="Lieu de signature"><input value={c.lieuSignature ?? ""} onChange={(e) => setC({ ...c, lieuSignature: e.target.value })} /></Field>
          <Field label="Exemplaires originaux"><input type="number" min={1} max={10} value={c.exemplaires || ""} onChange={(e) => setC({ ...c, exemplaires: e.target.value })} placeholder={String(refs.defauts.contratsExemplaires)} /></Field>
          <Field label="Responsable du suivi"><input {...b.text("responsable")} /></Field>
          <Field label="Notes internes" large><textarea rows={2} {...b.text("notes")} /></Field>
        </div>
      </div>
      {edition && (
        <div className="contrat-redaction">
          <div className="carte">
            <h2>Rédaction</h2>
            <Field label="Préambule (comparution des parties, exposé)" large>
              <textarea rows={10} value={c.preambule} onFocus={(e) => { zone.current = e.target; e.target.dataset.index = "-1"; }} onChange={(e) => setC({ ...c, preambule: e.target.value })} />
            </Field>
            {c.articles.map((a: any, i: number) => (
              <div key={i} className="contrat-article">
                <div className="contrat-article-tete">
                  <b>Article {i + 1}</b>
                  <input value={a.titre} onChange={(e) => majArticle(i, { titre: e.target.value })} />
                  {a.clauseCode && <small title="Clause de la bibliothèque">{a.clauseCode}</small>}
                  <button className="btn petit" title="Monter" onClick={() => deplacer(i, -1)}>↑</button>
                  <button className="btn petit" title="Descendre" onClick={() => deplacer(i, 1)}>↓</button>
                  <button className="btn petit danger" title="Retirer l'article" onClick={() => setC({ ...c, articles: c.articles.filter((_: any, j: number) => j !== i) })}>×</button>
                </div>
                <textarea rows={Math.min(12, Math.max(3, Math.ceil((a.texte?.length ?? 0) / 110)))} value={a.texte}
                  onFocus={(e) => { zone.current = e.target; e.target.dataset.index = String(i); }} onChange={(e) => majArticle(i, { texte: e.target.value })} />
              </div>
            ))}
            <div className="actions">
              <select value="" onChange={(e) => e.target.value && ajouterClause(e.target.value)}>
                <option value="">+ Ajouter une clause de la bibliothèque…</option>
                {refs.clauses.filter((k: any) => k.actif).map((k: any) => <option key={k.code} value={k.code}>{k.theme ? `${k.theme} — ` : ""}{k.titre}</option>)}
              </select>
              <button className="btn" onClick={() => setC({ ...c, articles: [...c.articles, { titre: "Nouvel article", texte: "", clauseCode: null }] })}>+ Article libre</button>
            </div>
          </div>
          <div className="carte contrat-variables">
            <h2>Variables</h2>
            <p className="aide">Cliquez pour insérer à l'endroit du curseur. Elles sont remplacées par les données de la société, du cocontractant et du contrat ; une donnée manquante laisse un blanc à compléter, signalé avant la signature.</p>
            {refs.variables.map((v: any) => <button key={v.cle} className="variable" title={v.description} onClick={() => insererVariable(v.cle)}>{v.description}</button>)}
          </div>
        </div>
      )}
      {!edition && <Info>Le texte (préambule et clauses) est repris du modèle à l'enregistrement ; vous pourrez ensuite le rédiger librement.</Info>}
      {apercu != null && <Modal titre="Aperçu du contrat" large onClose={() => setApercu(null)}><TexteContrat texte={apercu} /></Modal>}
    </>
  );
}

// ---------------------------------------------------------------- Fiche

export function ContratCommercialView() {
  const { id } = useParams();
  const nav = useNavigate();
  const peut = usePeut();
  const { data, error, reload } = useLoad<any>(`/contrats/${id}`, [id]);
  const [err, setErr] = useState<string | null>(null);
  const [onglet, setOnglet] = useState("texte");
  const [modal, setModal] = useState<string | null>(null);
  const [saisie, setSaisie] = useState<any>({});
  const [version, setVersion] = useState<any>(null);
  if (!data) return <Erreur msg={error} />;
  const c = data.contrat;
  const go = async (u: string, conf?: string, corps?: any) => {
    const r = await action(() => api.post<any>(`/contrats/${id}/${u}`, corps ?? {}), setErr, conf);
    if (r) { setModal(null); if (r.id && r.id !== c.id) nav(u === "facturer" ? `/documents/voir/${r.id}` : `/contrats/${r.id}`); else reload(); }
  };
  const ouvrir = (m: string, init: any = {}) => { setSaisie(init); setModal(m); setErr(null); };
  const s = bind(saisie, setSaisie);
  const auj = today();
  const preavisDepasse = c.limitePreavis && c.limitePreavis < auj && c.statut === "EnVigueur";
  return (
    <>
      <PageHeader titre={<><span data-no-i18n>{c.titre} {c.numero}</span> <Badge statut={c.statut} libelle={STATUTS_CONTRAT[c.statut]} /></>}>
        <Link className="btn" to="/contrats">← Liste</Link>
        <a className="btn" href={`/impression/contrat/${c.id}`} target="_blank" rel="noreferrer">{c.signe ? "Imprimer" : "Imprimer le projet"}</a>
        {c.statut !== "Annule" && <BoutonMessage objet="Contrat" tierId={c.tierId} sourceType="ContratCommercial" sourceId={c.id} />}
        {c.statut === "Brouillon" && <>
          <Link className="btn d-modifier" to={`/contrats/${c.id}/modifier`}>Rédiger / modifier</Link>
          {data.approbation ? <button className="btn primaire d-modifier" onClick={() => go("soumettre", "Soumettre ce contrat à la revue ?")}>Soumettre à la revue</button>
            : <button className="btn primaire d-modifier" onClick={() => ouvrir("signer", { dateSignature: auj, lieuSignature: c.lieuSignature, signataireSociete: c.signataireSociete, qualiteSignataireSociete: c.qualiteSignataireSociete, signataireTiers: c.signataireTiers, qualiteSignataireTiers: c.qualiteSignataireTiers })}>Signer</button>}
          <button className="btn d-modifier" onClick={() => go("annuler", "Abandonner ce contrat (annulé, conservé dans l'historique) ?")}>Abandonner</button>
          <button className="btn danger d-supprimer" onClick={async () => { if (await action(() => api.del(`/contrats/${c.id}`).then(() => true), setErr, "Supprimer ce brouillon ?")) nav("/contrats"); }}>Supprimer</button>
        </>}
        {c.statut === "EnRevue" && <>
          <button className="btn d-modifier" onClick={() => ouvrir("rejeter")}>Renvoyer en rédaction</button>
          <button className="btn primaire d-modifier" onClick={() => go("approuver", "Approuver ce contrat ? Il pourra ensuite être signé.")}>Approuver</button>
        </>}
        {c.statut === "Approuve" && <>
          <button className="btn d-modifier" onClick={() => ouvrir("rejeter")}>Renvoyer en rédaction</button>
          <button className="btn primaire d-modifier" onClick={() => ouvrir("signer", { dateSignature: auj, lieuSignature: c.lieuSignature, signataireSociete: c.signataireSociete, qualiteSignataireSociete: c.qualiteSignataireSociete, signataireTiers: c.signataireTiers, qualiteSignataireTiers: c.qualiteSignataireTiers })}>Signer</button>
        </>}
        {!c.contratParentId && ["EnVigueur", "Suspendu", "Expire"].includes(c.statut) && <button className="btn d-creer" onClick={() => go("avenant", "Rédiger un avenant à ce contrat ?")}>Avenant</button>}
        {!c.contratParentId && ["EnVigueur", "Expire"].includes(c.statut) && c.dateFin && <button className="btn d-modifier" onClick={() => ouvrir("renouveler", { mois: c.dureeReconductionMois ?? c.dureeMois ?? 12 })}>Renouveler</button>}
        {c.statut === "EnVigueur" && !c.contratParentId && <button className="btn d-modifier" onClick={() => go("suspendre", "Suspendre l'exécution de ce contrat ?")}>Suspendre</button>}
        {c.statut === "Suspendu" && <button className="btn d-modifier" onClick={() => go("reprendre", "Reprendre l'exécution du contrat ?")}>Reprendre</button>}
        {["EnVigueur", "Suspendu"].includes(c.statut) && !c.contratParentId && <button className="btn danger d-modifier" onClick={() => ouvrir("resilier", { date: auj, motif: "" })}>Résilier</button>}
        {c.statut === "EnVigueur" && c.nature === "Client" && c.periodicite !== "Aucune" && c.prochaineFacturation && peut("factures", "creer") &&
          <button className="btn primaire d-modifier" onClick={() => go("facturer", `Établir la facture brouillon de la période${data.prochainePeriode ? ` du ${date(data.prochainePeriode.du)} au ${date(data.prochainePeriode.au)}` : ""} ?`)}>Facturer la période</button>}
        {!c.contratParentId && <button className="btn d-creer" onClick={() => go("dupliquer", "Créer un nouveau contrat (brouillon) sur ce modèle ?")}>Dupliquer</button>}
      </PageHeader>
      <Erreur msg={err} />
      {c.commentaireRevue && c.statut === "Brouillon" && <div className="alerte">Renvoyé en rédaction : {c.commentaireRevue}</div>}
      {data.manquantes.length > 0 && <div className="alerte">À compléter avant la signature : {data.manquantes.map((m: any) => m.libelle).join(", ")}.</div>}
      {data.alertes.map((a: string) => <div key={a} className="alerte">{a}</div>)}
      {preavisDepasse && <div className="alerte">Date limite de préavis dépassée ({date(c.limitePreavis)}) : {c.reconductionTacite ? "le contrat sera reconduit à l'échéance." : "l'échéance approche."}</div>}
      {data.parent && <Info>Avenant n° {c.numeroAvenant} au contrat <Link to={`/contrats/${data.parent.id}`}>{data.parent.numero}</Link> : à sa signature, ses conditions (montant, échéance, préavis, facturation) s'appliquent au contrat principal.</Info>}
      <div className="grille3">
        <div className="carte"><h2>Cocontractant</h2>
          <p><Link to={`/tiers/${c.tier.id}`}><b>{c.tier.nom}</b></Link> ({c.roleTiers})<br />{c.tier.adresse}<br />{c.tier.matriculeFiscal && <>MF : {c.tier.matriculeFiscal}<br /></>}{c.tier.telephone} {c.tier.email}</p>
          <p className="aide">Signataire : {c.signataireTiers || "—"}{c.qualiteSignataireTiers && `, ${c.qualiteSignataireTiers}`}</p>
        </div>
        <div className="carte"><h2>Durée</h2><dl className="infos">
          <dt>Nature</dt><dd>{NATURES_CONTRAT[c.nature]}{c.categorie && ` · ${c.categorie}`}</dd>
          <dt>Prise d'effet</dt><dd>{date(c.dateDebut)}</dd>
          <dt>Échéance</dt><dd>{c.dateFin ? date(c.dateFin) : "Indéterminée"}{c.nbReconductions > 0 && ` (${c.nbReconductions} reconduction(s))`}</dd>
          <dt>Reconduction</dt><dd>{c.reconductionTacite ? `Tacite${c.dureeReconductionMois ? `, par ${c.dureeReconductionMois} mois` : ""}` : "Non"}</dd>
          <dt>Préavis</dt><dd>{c.preavisJours} jours{c.limitePreavis && ` (avant le ${date(c.limitePreavis)})`}</dd>
          {c.dateSignature && <><dt>Signé le</dt><dd>{date(c.dateSignature)}{c.lieuSignature && ` à ${c.lieuSignature}`}</dd></>}
          {c.dateResiliation && <><dt>Résilié au</dt><dd>{date(c.dateResiliation)} — {c.motifResiliation}</dd></>}
        </dl></div>
        <div className="carte"><h2>Conditions</h2><dl className="infos">
          <dt>Montant HT</dt><dd>{money(c.montantHt)}{c.periodicite !== "Aucune" && c.periodicite !== "Unique" && " par période"}</dd>
          <dt>Facturation</dt><dd>{PERIODICITES_CONTRAT[c.periodicite]}</dd>
          {c.prochaineFacturation && <><dt>Prochaine</dt><dd>{date(c.prochaineFacturation)}{data.prochainePeriode && ` (${date(data.prochainePeriode.du)} → ${date(data.prochainePeriode.au)})`}</dd></>}
          <dt>Paiement</dt><dd>{c.delaiPaiementJours} jours</dd>
          <dt>Version</dt><dd>{c.version}{c.approuvePar && ` · approuvé par ${c.approuvePar}`}</dd>
          {c.responsable && <><dt>Suivi</dt><dd>{c.responsable}</dd></>}
        </dl></div>
      </div>
      <div className="onglets" role="tablist">
        {[["texte", "Texte du contrat"], ["echeances", `Échéances et obligations (${data.echeances.length})`], ["facturation", `Facturation (${data.factures.length})`],
          ["avenants", `Avenants (${data.avenants.length})`], ["historique", `Historique (${data.versions.length})`], ["pieces", "Pièces jointes"]]
          .filter(([k]) => !(c.contratParentId && (k === "avenants" || k === "facturation")))
          .map(([k, v]) => <button key={k} role="tab" className={onglet === k ? "actif" : ""} onClick={() => setOnglet(k)}>{v}</button>)}
      </div>
      {onglet === "texte" && <div className="carte">{!c.signe && <p className="aide">Projet : le texte est fusionné avec les données actuelles ; il sera figé à la signature.</p>}<TexteContrat texte={data.texte} /></div>}
      {onglet === "echeances" && <EcheancesContrat id={c.id} echeances={data.echeances} reload={reload} />}
      {onglet === "facturation" && (
        <div className="carte">
          {c.nature !== "Client" ? <p className="aide">Contrat {c.nature === "Fournisseur" ? "fournisseur : ses factures se saisissent dans Achats › Factures fournisseurs" : "sans facturation"}.</p> : <>
            {c.periodicite === "Aucune" && <p className="aide">Pas de facturation périodique : facturez depuis Ventes en citant la référence {c.numero}.</p>}
            <table className="table">
              <thead><tr><th>Facture</th><th>Date</th><th>Libellé</th><th className="num">HT</th><th className="num">TTC</th><th>Statut</th></tr></thead>
              <tbody>{data.factures.map((f: any) => (
                <tr key={f.id}><td><Link to={`/documents/voir/${f.id}`}>{f.numero ?? `brouillon #${f.id}`}</Link></td><td>{date(f.date)}</td><td>{f.notes}</td>
                  <td className="num">{money(f.totalHt)}</td><td className="num">{money(f.totalTtc)}</td><td><Badge statut={f.statut} libelle={STATUTS_DOC[f.statut]} /></td></tr>))}
                {data.factures.length === 0 && <tr><td colSpan={6} className="vide">Aucune facture.</td></tr>}</tbody>
            </table></>}
        </div>
      )}
      {onglet === "avenants" && (
        <div className="carte">
          <table className="table">
            <thead><tr><th>Avenant</th><th>Signé le</th><th>Échéance</th><th className="num">Montant HT</th><th>Statut</th></tr></thead>
            <tbody>{data.avenants.map((a: any) => (
              <tr key={a.id}><td><Link to={`/contrats/${a.id}`}>n° {a.numeroAvenant} — {a.numero}</Link></td><td>{date(a.dateSignature)}</td><td>{date(a.dateFin)}</td>
                <td className="num">{money(a.montantHt)}</td><td><Badge statut={a.statut} libelle={STATUTS_CONTRAT[a.statut]} /></td></tr>))}
              {data.avenants.length === 0 && <tr><td colSpan={5} className="vide">Aucun avenant.</td></tr>}</tbody>
          </table>
        </div>
      )}
      {onglet === "historique" && (
        <div className="carte">
          <table className="table">
            <thead><tr><th>Date</th><th>Version</th><th>Événement</th><th>Par</th><th></th></tr></thead>
            <tbody>{data.versions.map((v: any) => (
              <tr key={v.id}><td>{new Date(v.date).toLocaleString(locale)}</td><td>{v.version}</td><td>{v.motif}</td><td>{v.utilisateur}</td>
                <td><button className="btn petit" onClick={async () => setVersion(await api.get(`/contrats/${c.id}/versions/${v.id}`))}>Texte</button></td></tr>))}
              <tr><td>{new Date(c.creeLe).toLocaleString(locale)}</td><td>1</td><td>Création</td><td>{c.creePar}</td><td /></tr></tbody>
          </table>
        </div>
      )}
      {onglet === "pieces" && <div className="carte"><p className="aide">Joignez l'exemplaire signé et scanné, les annexes, les correspondances (préavis, mises en demeure).</p><PiecesJointes entite="ContratCommercial" id={c.id} /></div>}

      {modal === "signer" && (
        <Modal titre={`Signature — ${c.numero}`} onClose={() => setModal(null)}>
          <p className="aide">Le texte est figé à la signature (il ne changera plus si la fiche du tiers ou de la société change) ; toute modification ultérieure passe par un avenant.</p>
          <div className="form-grille">
            <Field label="Date de signature *"><input type="date" {...s.text("dateSignature")} /></Field>
            <Field label="Lieu"><input {...s.text("lieuSignature")} /></Field>
            <Field label="Signataire de la société"><input {...s.text("signataireSociete")} /></Field>
            <Field label="Qualité"><input {...s.text("qualiteSignataireSociete")} /></Field>
            <Field label="Signataire du cocontractant"><input {...s.text("signataireTiers")} /></Field>
            <Field label="Qualité"><input {...s.text("qualiteSignataireTiers")} /></Field>
          </div>
          <Erreur msg={err} />
          <div className="modal-actions"><button className="btn" onClick={() => setModal(null)}>Annuler</button>
            <button className="btn primaire" onClick={() => go("signer", undefined, saisie)}>Enregistrer la signature</button></div>
        </Modal>
      )}
      {modal === "rejeter" && (
        <Modal titre="Renvoyer en rédaction" onClose={() => setModal(null)}>
          <Field label="Observations pour le rédacteur" large><textarea rows={4} {...s.text("commentaire")} /></Field>
          <Erreur msg={err} />
          <div className="modal-actions"><button className="btn" onClick={() => setModal(null)}>Annuler</button><button className="btn primaire" onClick={() => go("rejeter", undefined, saisie)}>Renvoyer</button></div>
        </Modal>
      )}
      {modal === "resilier" && (
        <Modal titre={`Résiliation — ${c.numero}`} onClose={() => setModal(null)}>
          {c.dateFin && saisie.date && saisie.date < c.dateFin && <div className="alerte">Résiliation avant l'échéance du {date(c.dateFin)} : vérifiez le préavis de {c.preavisJours} jours et le motif (manquement, accord des parties…).</div>}
          <div className="form-grille">
            <Field label="Date d'effet *"><input type="date" {...s.text("date")} /></Field>
            <Field label="Motif *" large><textarea rows={3} {...s.text("motif")} placeholder="Non-reconduction notifiée le…, manquement après mise en demeure du…, accord amiable…" /></Field>
          </div>
          <Erreur msg={err} />
          <div className="modal-actions"><button className="btn" onClick={() => setModal(null)}>Annuler</button><button className="btn danger" onClick={() => go("resilier", undefined, saisie)}>Résilier</button></div>
        </Modal>
      )}
      {modal === "renouveler" && (
        <Modal titre={`Renouvellement — ${c.numero}`} onClose={() => setModal(null)}>
          <Field label="Prolonger de (mois)"><input type="number" min={1} {...s.text("mois")} /></Field>
          <p className="aide">Échéance actuelle : {date(c.dateFin)}. Pour changer le prix ou les conditions, rédigez plutôt un avenant.</p>
          <Erreur msg={err} />
          <div className="modal-actions"><button className="btn" onClick={() => setModal(null)}>Annuler</button><button className="btn primaire" onClick={() => go("renouveler", undefined, { mois: Number(saisie.mois) || null })}>Renouveler</button></div>
        </Modal>
      )}
      {version && <Modal titre={`${version.motif} — version ${version.version}`} large onClose={() => setVersion(null)}>{version.contenu ? <TexteContrat texte={version.contenu} /> : <p className="aide">Pas de texte pour cet événement.</p>}</Modal>}
    </>
  );
}

function EcheancesContrat({ id, echeances, reload }: { id: number; echeances: any[]; reload: () => void }) {
  const [e, setE] = useState<any>({ libelle: "", date: today(), type: "Obligation", responsable: "", montant: "" });
  const [err, setErr] = useState<string | null>(null);
  const b = bind(e, setE);
  const auj = today();
  async function ajouter() {
    if (await action(() => api.post(`/contrats/${id}/echeances`, { ...e, montant: e.montant ? Number(e.montant) : null }), setErr)) { setE({ ...e, libelle: "", montant: "" }); reload(); }
  }
  return (
    <div className="carte">
      <table className="table">
        <thead><tr><th>Date</th><th>Type</th><th>Libellé</th><th>Responsable</th><th className="num">Montant</th><th>Fait</th><th></th></tr></thead>
        <tbody>
          {echeances.map((x) => (
            <tr key={x.id} className={!x.fait && x.date < auj ? "ligne-alerte" : undefined}>
              <td>{date(x.date)}</td><td>{ECHEANCES_CONTRAT[x.type]}</td><td>{x.libelle}</td><td>{x.responsable}</td><td className="num">{x.montant != null ? money(x.montant) : ""}</td>
              <td><input type="checkbox" checked={x.fait} onChange={async () => { if (await action(() => api.post(`/contrats/echeances/${x.id}/fait`), setErr)) reload(); }} /></td>
              <td><button className="btn petit danger d-supprimer" onClick={async () => { if (await action(() => api.del(`/contrats/echeances/${x.id}`).then(() => true), setErr, "Supprimer cette échéance ?")) reload(); }}>×</button></td>
            </tr>
          ))}
          <tr className="d-creer">
            <td><input type="date" {...b.text("date")} /></td>
            <td><select {...b.select("type", false)}>{Object.entries(ECHEANCES_CONTRAT).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></td>
            <td><input placeholder="Révision de prix, livraison du lot 2, renouvellement de la caution…" {...b.text("libelle")} /></td>
            <td><input {...b.text("responsable")} /></td>
            <td><input type="number" step="0.001" {...b.text("montant")} /></td>
            <td colSpan={2}><button className="btn petit primaire" onClick={ajouter}>Ajouter</button></td>
          </tr>
        </tbody>
      </table>
      <Erreur msg={err} />
    </div>
  );
}

// ---------------------------------------------------------------- Paramétrage du module

export function ContratsParametres() {
  const { data, error, reload } = useLoad<any>("/contrats/referentiels");
  const [onglet, setOnglet] = useState("modeles");
  const [edit, setEdit] = useState<{ type: string; x: any } | null>(null);
  const [err, setErr] = useState<string | null>(null);
  if (!data) return <Erreur msg={error} />;
  const url = (t: string) => `/contrats/${t}`;
  async function enregistrer() {
    const { type, x } = edit!;
    const r = await action(() => (x.id ? api.put(`${url(type)}/${x.id}`, x) : api.post(url(type), x)), setErr);
    if (r) { setEdit(null); reload(); }
  }
  async function supprimer(type: string, id: number) {
    if (await action(() => api.del(`${url(type)}/${id}`).then(() => true), setErr, "Supprimer cet élément ?")) reload();
  }
  const x = edit?.x; const setX = (p: any) => setEdit({ ...edit!, x: { ...x, ...p } });
  const clause = (code: string) => data.clauses.find((k: any) => k.code === code);
  return (
    <>
      <PageHeader titre="Contrats — modèles, clauses et catégories">
        <Link className="btn" to="/contrats">← Contrats</Link>
        <Link className="btn" to="/parametrage/modules">Réglages du module</Link>
      </PageHeader>
      <Info>Les modèles fournis sont des points de départ conformes aux usages ({"loi applicable, juridiction, données personnelles, force majeure, enregistrement"}) : faites-les relire par votre conseil juridique et adaptez-les à votre activité.</Info>
      <Erreur msg={err} />
      <div className="onglets" role="tablist">
        {[["modeles", `Modèles (${data.modeles.length})`], ["clauses", `Clauses (${data.clauses.length})`], ["categories", `Catégories (${data.categories.length})`], ["variables", "Variables"]]
          .map(([k, v]) => <button key={k} role="tab" className={onglet === k ? "actif" : ""} onClick={() => setOnglet(k)}>{v}</button>)}
      </div>
      {onglet === "modeles" && (
        <div className="carte">
          <div className="actions"><button className="btn primaire d-creer" onClick={() => setEdit({ type: "modeles", x: { code: "", libelle: "", titre: "", langue: "fr", preambule: data.modeles[0]?.preambule ?? "", roleFournisseur: "le Prestataire", roleClient: "le Client", clauses: [], actif: true } })}>+ Modèle</button></div>
          <table className="table">
            <thead><tr><th>Code</th><th>Modèle</th><th>Titre imprimé</th><th>Parties</th><th className="num">Clauses</th><th>Actif</th><th></th></tr></thead>
            <tbody>{data.modeles.map((m: any) => (
              <tr key={m.id}><td>{m.code}</td><td>{m.libelle}</td><td>{m.titre}</td><td>{m.roleFournisseur} / {m.roleClient}</td><td className="num">{m.clauses.split(",").filter(Boolean).length}</td>
                <td>{m.actif ? "✓" : ""}</td>
                <td><button className="btn petit d-modifier" onClick={() => setEdit({ type: "modeles", x: { ...m, clauses: m.clauses.split(",").filter(Boolean) } })}>Modifier</button>{" "}
                  <button className="btn petit danger d-supprimer" onClick={() => supprimer("modeles", m.id)}>×</button></td></tr>))}</tbody>
          </table>
        </div>
      )}
      {onglet === "clauses" && (
        <div className="carte">
          <div className="actions"><button className="btn primaire d-creer" onClick={() => setEdit({ type: "clauses", x: { code: "", titre: "", texte: "", theme: "", langue: "fr", obligatoire: false, ordre: (data.clauses.length + 1) * 10, actif: true } })}>+ Clause</button></div>
          <table className="table">
            <thead><tr><th>Code</th><th>Thème</th><th>Titre</th><th>Texte</th><th>Essentielle</th><th>Active</th><th></th></tr></thead>
            <tbody>{data.clauses.map((k: any) => (
              <tr key={k.id}><td>{k.code}</td><td>{k.theme}</td><td>{k.titre}</td><td className="aide">{k.texte.slice(0, 120)}{k.texte.length > 120 ? "…" : ""}</td>
                <td>{k.obligatoire ? "✓" : ""}</td><td>{k.actif ? "✓" : ""}</td>
                <td><button className="btn petit d-modifier" onClick={() => setEdit({ type: "clauses", x: { ...k } })}>Modifier</button>{" "}
                  <button className="btn petit danger d-supprimer" onClick={() => supprimer("clauses", k.id)}>×</button></td></tr>))}</tbody>
          </table>
        </div>
      )}
      {onglet === "categories" && (
        <div className="carte">
          <div className="actions"><button className="btn primaire d-creer" onClick={() => setEdit({ type: "categories", x: { code: "", libelle: "", nature: "Client", modeleId: null, dureeMois: 12, preavisJours: 30, reconductionTacite: true, periodicite: "Aucune", actif: true } })}>+ Catégorie</button></div>
          <table className="table">
            <thead><tr><th>Code</th><th>Catégorie</th><th>Nature</th><th>Modèle</th><th>Durée</th><th>Préavis</th><th>Reconduction</th><th>Facturation</th><th>Active</th><th></th></tr></thead>
            <tbody>{data.categories.map((k: any) => (
              <tr key={k.id}><td>{k.code}</td><td>{k.libelle}</td><td>{NATURES_CONTRAT[k.nature]}</td><td>{data.modeles.find((m: any) => m.id === k.modeleId)?.libelle}</td>
                <td>{k.dureeMois} mois</td><td>{k.preavisJours} j</td><td>{k.reconductionTacite ? "Tacite" : "Non"}</td><td>{PERIODICITES_CONTRAT[k.periodicite]}</td><td>{k.actif ? "✓" : ""}</td>
                <td><button className="btn petit d-modifier" onClick={() => setEdit({ type: "categories", x: { ...k } })}>Modifier</button>{" "}
                  <button className="btn petit danger d-supprimer" onClick={() => supprimer("categories", k.id)}>×</button></td></tr>))}</tbody>
          </table>
        </div>
      )}
      {onglet === "variables" && (
        <div className="carte">
          <p className="aide">À écrire entre doubles accolades dans un préambule, un titre ou un texte de clause, par exemple {"{{tiers.raison_sociale}}"}.</p>
          <table className="table"><thead><tr><th>Variable</th><th>Contenu</th></tr></thead>
            <tbody>{data.variables.map((v: any) => <tr key={v.cle}><td><code>{`{{${v.cle}}}`}</code></td><td>{v.description}</td></tr>)}</tbody></table>
        </div>
      )}

      {edit?.type === "clauses" && (
        <Modal titre={x.id ? `Clause ${x.code}` : "Nouvelle clause"} large onClose={() => setEdit(null)}>
          <div className="form-grille">
            <Field label="Code *"><input value={x.code} onChange={(e) => setX({ code: e.target.value })} /></Field>
            <Field label="Thème"><input value={x.theme ?? ""} onChange={(e) => setX({ theme: e.target.value })} placeholder="Prix, Résiliation, Litiges…" /></Field>
            <Field label="Ordre"><input type="number" value={x.ordre} onChange={(e) => setX({ ordre: Number(e.target.value) })} /></Field>
            <Field label="Titre *" large><input value={x.titre} onChange={(e) => setX({ titre: e.target.value })} /></Field>
            <Field label="Texte *" large aide="Variables {{…}} : voir l'onglet Variables"><textarea rows={10} value={x.texte} onChange={(e) => setX({ texte: e.target.value })} /></Field>
            <div className="field checks"><span /><label><input type="checkbox" checked={x.obligatoire} onChange={(e) => setX({ obligatoire: e.target.checked })} /> Clause essentielle (son retrait d'un contrat est signalé)</label></div>
            <div className="field checks"><span /><label><input type="checkbox" checked={x.actif} onChange={(e) => setX({ actif: e.target.checked })} /> Active</label></div>
          </div>
          <Erreur msg={err} />
          <div className="modal-actions"><button className="btn" onClick={() => setEdit(null)}>Annuler</button><button className="btn primaire" onClick={enregistrer}>Enregistrer</button></div>
        </Modal>
      )}
      {edit?.type === "categories" && (
        <Modal titre={x.id ? `Catégorie ${x.code}` : "Nouvelle catégorie"} onClose={() => setEdit(null)}>
          <div className="form-grille">
            <Field label="Code *"><input value={x.code} onChange={(e) => setX({ code: e.target.value })} /></Field>
            <Field label="Libellé *"><input value={x.libelle} onChange={(e) => setX({ libelle: e.target.value })} /></Field>
            <Field label="Nature"><select value={x.nature} onChange={(e) => setX({ nature: e.target.value })}>{Object.entries(NATURES_CONTRAT).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
            <Field label="Modèle"><select value={x.modeleId ?? ""} onChange={(e) => setX({ modeleId: e.target.value ? Number(e.target.value) : null })}><option value="">—</option>{data.modeles.map((m: any) => <option key={m.id} value={m.id}>{m.libelle}</option>)}</select></Field>
            <Field label="Durée (mois)"><input type="number" value={x.dureeMois} onChange={(e) => setX({ dureeMois: Number(e.target.value) })} /></Field>
            <Field label="Préavis (jours)"><input type="number" value={x.preavisJours} onChange={(e) => setX({ preavisJours: Number(e.target.value) })} /></Field>
            <Field label="Facturation"><select value={x.periodicite} onChange={(e) => setX({ periodicite: e.target.value })}>{Object.entries(PERIODICITES_CONTRAT).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
            <div className="field checks"><span /><label><input type="checkbox" checked={x.reconductionTacite} onChange={(e) => setX({ reconductionTacite: e.target.checked })} /> Tacite reconduction</label></div>
            <div className="field checks"><span /><label><input type="checkbox" checked={x.actif} onChange={(e) => setX({ actif: e.target.checked })} /> Active</label></div>
          </div>
          <Erreur msg={err} />
          <div className="modal-actions"><button className="btn" onClick={() => setEdit(null)}>Annuler</button><button className="btn primaire" onClick={enregistrer}>Enregistrer</button></div>
        </Modal>
      )}
      {edit?.type === "modeles" && (
        <Modal titre={x.id ? `Modèle ${x.code}` : "Nouveau modèle"} large onClose={() => setEdit(null)}>
          <div className="form-grille">
            <Field label="Code *"><input value={x.code} onChange={(e) => setX({ code: e.target.value })} /></Field>
            <Field label="Libellé *"><input value={x.libelle} onChange={(e) => setX({ libelle: e.target.value })} /></Field>
            <Field label="Titre imprimé *"><input value={x.titre} onChange={(e) => setX({ titre: e.target.value })} /></Field>
            <Field label="Partie qui fournit"><input value={x.roleFournisseur} onChange={(e) => setX({ roleFournisseur: e.target.value })} /></Field>
            <Field label="Partie qui reçoit et paie"><input value={x.roleClient} onChange={(e) => setX({ roleClient: e.target.value })} /></Field>
            <div className="field checks"><span /><label><input type="checkbox" checked={x.actif} onChange={(e) => setX({ actif: e.target.checked })} /> Actif</label></div>
            <Field label="Préambule" large><textarea rows={10} value={x.preambule} onChange={(e) => setX({ preambule: e.target.value })} /></Field>
          </div>
          <h3>Clauses (ordre des articles)</h3>
          <table className="table"><tbody>
            {x.clauses.map((code: string, i: number) => (
              <tr key={code}><td>Article {i + 1}</td><td>{clause(code)?.titre ?? code}</td><td><small>{code}</small></td>
                <td><button className="btn petit" onClick={() => { const a = [...x.clauses]; if (i > 0) [a[i - 1], a[i]] = [a[i], a[i - 1]]; setX({ clauses: a }); }}>↑</button>{" "}
                  <button className="btn petit" onClick={() => { const a = [...x.clauses]; if (i < a.length - 1) [a[i + 1], a[i]] = [a[i], a[i + 1]]; setX({ clauses: a }); }}>↓</button>{" "}
                  <button className="btn petit danger" onClick={() => setX({ clauses: x.clauses.filter((k: string) => k !== code) })}>×</button></td></tr>))}
          </tbody></table>
          <select value="" onChange={(e) => e.target.value && setX({ clauses: [...x.clauses, e.target.value] })}>
            <option value="">+ Ajouter une clause…</option>
            {data.clauses.filter((k: any) => k.actif && !x.clauses.includes(k.code)).map((k: any) => <option key={k.code} value={k.code}>{k.theme ? `${k.theme} — ` : ""}{k.titre}</option>)}
          </select>
          <Erreur msg={err} />
          <div className="modal-actions"><button className="btn" onClick={() => setEdit(null)}>Annuler</button><button className="btn primaire" onClick={enregistrer}>Enregistrer</button></div>
        </Modal>
      )}
    </>
  );
}
