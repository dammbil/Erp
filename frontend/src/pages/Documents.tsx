import { Fragment, useEffect, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import { calculer } from "../calcul";
import TierPicker from "../components/TierPicker";
import ArticlePicker from "../components/ArticlePicker";
import { ChoixTracabilite } from "./Stock";
import QrCode from "../components/QrCode";
import { SLUG_TYPE, STATUTS_DOC, STATUTS_EF, STATUTS_TRAITE, TYPE_SLUG, addDays, date, money, today } from "../format";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, Pagination, action, bind, useListes, useLoad } from "../ui";

const TITRE: Record<string, string> = { Devis: "Devis", Facture: "Factures", Avoir: "Avoirs" };

export function DocumentsList() {
  const { slug = "factures" } = useParams();
  const type = SLUG_TYPE[slug] ?? "Facture";
  const [f, setF] = useState<any>({ q: "", statut: "", du: "", au: "", nonSoldees: false });
  const [page, setPage] = useState(1);
  useEffect(() => setPage(1), [slug, f]);
  const { data, error } = useLoad(`/documents${qs({ type, ...f, nonSoldees: f.nonSoldees || undefined, page })}`);
  const b = bind(f, setF);
  return (
    <>
      <PageHeader titre={TITRE[type]}>
        {type !== "Avoir" && <Link className="btn primaire" to={`/documents/${slug}/nouveau`}>+ {type === "Devis" ? "Nouveau devis" : "Nouvelle facture"}</Link>}
      </PageHeader>
      <div className="filtres">
        <input placeholder="N°, client, objet…" {...b.text("q")} />
        <select {...b.select("statut", false)}>
          <option value="">Tous statuts</option>
          {Object.entries(STATUTS_DOC).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
        </select>
        <label>Du <input {...b.date("du")} /></label>
        <label>Au <input {...b.date("au")} /></label>
        {type === "Facture" && <label><input {...b.check("nonSoldees")} /> Non soldées</label>}
      </div>
      <Erreur msg={error} />
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Client</th><th>Échéance</th><th className="num">Total HT</th><th className="num">Total TTC</th>
          {type !== "Devis" && <th className="num">Reste</th>}<th>Statut</th>{type !== "Devis" && <th>TEIF</th>}</tr></thead>
        <tbody>
          {data?.items.map((d: any) => (
            <tr key={d.id}>
              <td><Link to={`/documents/voir/${d.id}`}>{d.numero ?? <i>Brouillon #{d.id}</i>}</Link></td>
              <td>{date(d.date)}</td><td>{d.tier}</td><td>{date(d.dateEcheance)}</td>
              <td className="num">{money(d.totalHt)}</td><td className="num">{money(d.totalTtc)}</td>
              {type !== "Devis" && <td className="num">{d.statut === "Brouillon" ? "" : money(d.resteAPayer)}</td>}
              <td><Badge statut={d.statut} libelle={STATUTS_DOC[d.statut]} /></td>
              {type !== "Devis" && <td>{d.efacture && <Badge statut={d.efacture} libelle={STATUTS_EF[d.efacture]} />}</td>}
            </tr>
          ))}
        </tbody>
        {data && (
          <tfoot><tr><td colSpan={4}>Total de la sélection</td><td className="num">{money(data.totaux.ht)}</td><td className="num">{money(data.totaux.ttc)}</td><td colSpan={3}></td></tr></tfoot>
        )}
      </table>
      {data && <Pagination page={page} total={data.total} taille={50} onPage={setPage} />}
    </>
  );
}

const ligneVide = () => ({ articleId: null, codeArticle: "", designation: "", unite: "", quantite: 1, prixUnitaireHt: 0, remisePct: 0, tauxTvaId: null, tauxTvaValeur: 0 });

export function DocumentForm() {
  const { slug, id } = useParams();
  const [sp] = useSearchParams();
  const nav = useNavigate();
  const l = useListes();
  const [doc, setDoc] = useState<any>(null);
  const [tier, setTier] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);

  useEffect(() => {
    if (id) {
      api.get(`/documents/${id}`).then((r) => {
        if (r.document.statut !== "Brouillon") nav(`/documents/voir/${id}`, { replace: true });
        setDoc(r.document); setTier(r.document.tier);
      }).catch((e) => setErr(e.message));
    } else {
      setDoc({ type: SLUG_TYPE[slug ?? "factures"] ?? "Facture", tierId: null, date: today(), dateEcheance: null, remiseGlobalePct: 0,
        appliquerTimbre: true, lignes: [ligneVide()] });
      const tid = sp.get("tierId");
      if (tid) api.get(`/tiers/${tid}`).then((r) => choisirTier(r.tier));
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id, slug]);

  if (!doc || !l) return <Erreur msg={err} />;
  const b = bind(doc, setDoc);
  const tvaParId = (tid: number | null) => l.tva.find((t: any) => t.id === tid)?.taux ?? 0;
  const lignes = doc.lignes.map((x: any) => ({ ...x, tauxTvaValeur: tvaParId(x.tauxTvaId) }));
  const tot = calculer({ ...doc, lignes }, l.parametres, tier);

  function choisirTier(t: any) {
    const full = t.tier ?? t;
    api.get(`/tiers/${full.id}`).then((r) => {
      setTier(r.tier);
      if (r.encours?.depasse) setErr(`Attention : encours ${money(r.encours.encours)} au-delà du plafond ${money(r.encours.plafond)}.`);
      setDoc((d: any) => {
        const cond = l.conditionsPaiement.find((c: any) => c.id === r.tier.conditionPaiementId);
        return { ...d, tierId: r.tier.id, modePaiementId: r.tier.modePaiementId ?? d.modePaiementId,
          conditionPaiementId: r.tier.conditionPaiementId ?? d.conditionPaiementId,
          dateEcheance: cond ? addDays(d.date, cond.jours) : d.dateEcheance };
      });
    });
  }

  const majLigne = (i: number, patch: any) => setDoc({ ...doc, lignes: doc.lignes.map((x: any, j: number) => (j === i ? { ...x, ...patch } : x)) });

  async function choisirArticle(i: number, a: any, lotId: number | null = null) {
    const t = await api.get(`/tarif${qs({ articleId: a.id, tierId: doc.tierId, quantite: doc.lignes[i].quantite, date: doc.date, lotId })}`);
    majLigne(i, { articleId: a.id, article: a, codeArticle: a.code, designation: a.designation, unite: a.unite?.code ?? a.unite ?? "",
      prixUnitaireHt: t.prixHt, remisePct: t.remisePct, tauxTvaId: t.tauxTvaId, lotId, numerosSerie: lotId ? doc.lignes[i].numerosSerie : "",
      coutEstime: t.cout, margeEstimee: t.tauxMarge });
  }

  async function enregistrer(valider = false) {
    if (!doc.tierId) return setErr("Choisissez un client.");
    const saisie = { ...doc, lignes: doc.lignes.filter((x: any) => x.designation?.trim()) };
    const r = await action(() => (doc.id ? api.put(`/documents/${doc.id}`, saisie) : api.post("/documents", saisie)), setErr);
    if (!r) return;
    if (valider) {
      const v = await action(() => api.post(`/documents/${r.id}/valider`), setErr, "Valider le document ? Il recevra un numéro définitif et ne sera plus modifiable.");
      if (!v) { nav(`/documents/modifier/${r.id}`, { replace: true }); return; }
      if (v.efactureMessage) window.alert(v.efactureMessage);
    }
    nav(`/documents/voir/${r.id}`);
  }

  return (
    <>
      <PageHeader titre={`${doc.id ? "Modifier" : "Nouveau"} ${doc.type === "Devis" ? "devis" : doc.type === "Avoir" ? "avoir" : "facture"}`}>
        <button className="btn" onClick={() => nav(-1)}>Annuler</button>
        <button className="btn" onClick={() => enregistrer(false)}>Enregistrer le brouillon</button>
        <button className="btn primaire" onClick={() => enregistrer(true)}>Enregistrer et valider</button>
      </PageHeader>
      <Erreur msg={err} />
      <div className="carte form-grille">
        <Field label="Client *" large>
          <TierPicker value={doc.tierId} label={tier ? `${tier.code} — ${tier.raisonSociale}` : ""} onChange={choisirTier} />
        </Field>
        <Field label="Date"><input {...b.date("date")} /></Field>
        <Field label="Échéance"><input {...b.date("dateEcheance")} /></Field>
        <Field label="Mode de paiement"><select {...b.select("modePaiementId")}><Options items={l.modesPaiement} /></select></Field>
        <Field label="Condition de paiement">
          <select value={doc.conditionPaiementId ?? ""} onChange={(e) => {
            const c = l.conditionsPaiement.find((x: any) => x.id === Number(e.target.value));
            setDoc({ ...doc, conditionPaiementId: c?.id ?? null, dateEcheance: c ? addDays(doc.date, c.jours) : doc.dateEcheance });
          }}><Options items={l.conditionsPaiement} /></select>
        </Field>
        <Field label={doc.type === "Avoir" ? "Dépôt de retour" : "Dépôt de sortie"}>
          <select {...b.select("depotId")}><Options items={l.depots} vide="(dépôt par défaut)" /></select>
        </Field>
        <Field label="Référence client (BC…)"><input {...b.text("referenceClient")} /></Field>
        <Field label="Objet" large><input {...b.text("objet")} /></Field>
      </div>
      {tier && (
        <Info>
          {tier.exonereTva || tier.regimeFiscal?.exonereTva ? `${tier.regimeFiscal?.libelle} : TVA à 0 %. ` : ""}
          {tier.soumisRetenue ? `Retenue à la source : ${l.retenues.find((r: any) => r.id === tier.tauxRetenueId)?.libelle ?? ""}. ` : ""}
          {tier.remisePct ? `Remise client : ${tier.remisePct} %. ` : ""}
          {!tier.soumisTimbre ? "Non soumis au timbre. " : ""}
          {tier.bloque ? "⚠ Client bloqué." : ""}
        </Info>
      )}

      <div className="carte">
        <table className="table edit lignes">
          <thead><tr><th style={{ width: "18%" }}>Article / prestation</th><th>Désignation</th><th style={{ width: 80 }}>Qté</th><th style={{ width: 60 }}>Unité</th>
            <th style={{ width: 110 }}>PU HT</th><th style={{ width: 70 }}>Rem. %</th><th style={{ width: 110 }}>TVA</th><th className="num" style={{ width: 110 }}>Total HT</th><th></th></tr></thead>
          <tbody>
            {doc.lignes.map((x: any, i: number) => (
              <tr key={i}>
                <td>
                  <ArticlePicker label={x.codeArticle ?? ""} placeholder="(ligne libre)" depotId={doc.depotId} onChange={(a) => choisirArticle(i, a)} />
                  {x.coutEstime > 0 && <small className={x.margeEstimee < 0 ? "rouge" : "aide"}>coût {money(x.coutEstime)} · marge {x.margeEstimee} %</small>}
                </td>
                <td>
                  <textarea rows={1} value={x.designation} onChange={(e) => majLigne(i, { designation: e.target.value })} />
                  {x.article && x.article.suivi !== "Aucun" && x.article.gereStock !== false && (doc.type === "Avoir"
                    ? (x.article.suivi === "Serie"
                      ? <input placeholder="N° de série retournés (séparés par des virgules)" value={x.numerosSerie ?? ""} onChange={(e) => majLigne(i, { numerosSerie: e.target.value })} />
                      : <small className="aide">{x.lotId ? `Lot d'origine conservé (#${x.lotId})` : "Lot : à préciser sur l'avoir d'origine"}</small>)
                    : <ChoixTracabilite article={x.article} depotId={doc.depotId ?? l.depots.find((d: any) => d.parDefaut)?.id ?? l.depots[0]?.id} value={x}
                        onChange={(v) => {
                          if (x.article.suivi === "Serie") majLigne(i, { numerosSerie: v.numerosSerie, quantite: v.quantite || x.quantite });
                          else if (x.article.modePrix === "ParLot") choisirArticle(i, x.article, v.lotId);
                          else majLigne(i, { lotId: v.lotId });
                        }} />)}
                </td>
                <td><input type="number" step="any" value={x.quantite} onChange={(e) => majLigne(i, { quantite: Number(e.target.value) })} /></td>
                <td><input value={x.unite ?? ""} onChange={(e) => majLigne(i, { unite: e.target.value })} /></td>
                <td><input type="number" step="any" value={x.prixUnitaireHt} onChange={(e) => majLigne(i, { prixUnitaireHt: Number(e.target.value) })} /></td>
                <td><input type="number" step="any" value={x.remisePct} onChange={(e) => majLigne(i, { remisePct: Number(e.target.value) })} /></td>
                <td>
                  <select value={x.tauxTvaId ?? ""} onChange={(e) => majLigne(i, { tauxTvaId: e.target.value ? Number(e.target.value) : null })}>
                    <Options items={l.tva} vide="0 %" />
                  </select>
                </td>
                <td className="num">{money(tot.lignes[i]?.ht)}</td>
                <td>
                  <button className="btn lien" title="Supprimer" onClick={() => setDoc({ ...doc, lignes: doc.lignes.filter((_: any, j: number) => j !== i) })}>✕</button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
        <button className="btn" onClick={() => setDoc({ ...doc, lignes: [...doc.lignes, { ...ligneVide(), tauxTvaId: l.tva.find((t: any) => t.parDefaut)?.id ?? null }] })}>+ Ligne</button>
      </div>

      <div className="grille2">
        <div className="carte form-grille">
          <Field label="Remise globale (%)"><input {...b.num("remiseGlobalePct")} /></Field>
          {doc.type !== "Devis" && (
            <div className="field checks"><span>Timbre fiscal</span><label><input {...b.check("appliquerTimbre")} /> Appliquer ({money(l.parametres.timbreMontant)})</label></div>
          )}
          <Field label="Notes (imprimées)" large><textarea {...b.text("notes")} /></Field>
        </div>
        <Totaux t={tot} />
      </div>
    </>
  );
}

function Totaux({ t, retenue }: { t: any; retenue?: number }) {
  return (
    <div className="carte totaux">
      <table>
        <tbody>
          <tr><td>Total brut HT</td><td className="num">{money(t.brut)}</td></tr>
          {t.remLignes > 0 && <tr><td>Remises lignes</td><td className="num">- {money(t.remLignes)}</td></tr>}
          {t.remGlobale > 0 && <tr><td>Remise globale</td><td className="num">- {money(t.remGlobale)}</td></tr>}
          <tr className="fort"><td>Total net HT</td><td className="num">{money(t.ht)}</td></tr>
          {t.recap.map((r: any) => (
            <tr key={r.taux}><td>TVA {r.taux} % sur {money(r.base)}</td><td className="num">{money(r.montant)}</td></tr>
          ))}
          {t.timbre > 0 && <tr><td>Timbre fiscal</td><td className="num">{money(t.timbre)}</td></tr>}
          <tr className="total"><td>Total TTC</td><td className="num">{money(t.ttc)}</td></tr>
          {retenue ? <tr><td>Retenue à la source</td><td className="num">- {money(retenue)}</td></tr> : null}
          {retenue ? <tr className="fort"><td>Net à payer</td><td className="num">{money(t.ttc - retenue)}</td></tr> : null}
        </tbody>
      </table>
    </div>
  );
}

export function DocumentView() {
  const { id } = useParams();
  const nav = useNavigate();
  const { data, error, reload } = useLoad(`/documents/${id}`, [id]);
  const l = useListes();
  const [err, setErr] = useState<string | null>(null);
  const [modal, setModal] = useState<"traites" | "avoir" | "signe" | "statutEf" | null>(null);
  if (!data) return <Erreur msg={error} />;
  const d = data.document;
  const valide = !["Brouillon", "Annule"].includes(d.statut);
  const comptable = d.type !== "Devis" && ["Valide", "PayePartiel", "Paye"].includes(d.statut);
  const tot = { brut: d.totalBrutHt, remLignes: d.totalRemiseLignes, remGlobale: d.totalRemiseGlobale, ht: d.totalHt,
    recap: data.recapTva, timbre: d.montantTimbre, ttc: d.totalTtc };

  const go = async (url: string, conf?: string, redirect = false) => {
    const r = await action(() => api.post(url), setErr, conf);
    if (r?.efactureMessage) window.alert(r.efactureMessage);
    if (r && redirect && r.id) nav(`/documents/voir/${r.id}`); else if (r !== undefined || !conf) reload();
  };

  return (
    <>
      <PageHeader titre={<>{d.type} {d.numero ?? `(brouillon #${d.id})`} <Badge statut={d.statut} libelle={STATUTS_DOC[d.statut]} /></>}>
        <Link className="btn" to={`/documents/${TYPE_SLUG[d.type]}`}>← Liste</Link>
        <a className="btn" href={`/impression/document/${d.id}`} target="_blank">Imprimer</a>
        {d.statut === "Brouillon" && <>
          <Link className="btn" to={`/documents/modifier/${d.id}`}>Modifier</Link>
          <button className="btn danger" onClick={async () => { if (await action(() => api.del(`/documents/${d.id}`).then(() => true), setErr, "Supprimer ce brouillon ?")) nav(`/documents/${TYPE_SLUG[d.type]}`); }}>Supprimer</button>
          <button className="btn primaire" onClick={() => go(`/documents/${d.id}/valider`, "Valider ? Le numéro sera définitif et le document ne sera plus modifiable.")}>Valider</button>
        </>}
        {d.type === "Devis" && d.statut === "Valide" && <>
          <button className="btn" onClick={() => go(`/documents/${d.id}/annuler`, "Annuler ce devis ?")}>Annuler</button>
          <button className="btn primaire" onClick={() => go(`/documents/${d.id}/transformer`, "Transformer ce devis en facture ?", true)}>Transformer en facture</button>
        </>}
        {comptable && d.type === "Facture" && <>
          {d.statut !== "Paye" && <Link className="btn primaire" to={`/reglements/nouveau?tierId=${d.tierId}&factureId=${d.id}`}>Encaisser</Link>}
          {d.statut !== "Paye" && <button className="btn" onClick={() => setModal("traites")}>Générer des traites</button>}
          <button className="btn" onClick={() => go(`/documents/${d.id}/avoir`, "Créer un avoir (brouillon) reprenant cette facture ?", true)}>Créer un avoir</button>
        </>}
        {comptable && d.type === "Avoir" && d.statut !== "Paye" && <button className="btn" onClick={() => setModal("avoir")}>Imputer sur une facture</button>}
        {valide && <button className="btn" onClick={() => go(`/documents/${d.id}/dupliquer`, undefined, true)}>Dupliquer</button>}
      </PageHeader>
      <Erreur msg={err} />

      <div className="grille2">
        <div className="carte">
          <h2>Client</h2>
          <p><Link to={`/tiers/${d.tierId}`}><b>{d.clientNom ?? d.tier?.raisonSociale}</b></Link><br />
            {d.clientAdresse ?? d.tier?.adresse}<br />
            {d.clientIdentifiant ?? d.tier?.matriculeFiscal}</p>
          {d.mentionFiscale && <p className="aide">{d.mentionFiscale}</p>}
        </div>
        <div className="carte">
          <h2>Informations</h2>
          <dl className="infos">
            <dt>Date</dt><dd>{date(d.date)}</dd>
            <dt>Échéance</dt><dd>{date(d.dateEcheance)}</dd>
            <dt>Mode de paiement</dt><dd>{d.modePaiement?.libelle}</dd>
            {d.depot && <><dt>Dépôt</dt><dd>{d.depot.libelle}{d.stockMouvemente ? " (stock mouvementé)" : ""}</dd></>}
            <dt>Référence client</dt><dd>{d.referenceClient}</dd>
            <dt>Objet</dt><dd>{d.objet}</dd>
            {d.documentOrigine && <><dt>Origine</dt><dd><Link to={`/documents/voir/${d.documentOrigineId}`}>{d.documentOrigine.type} {d.documentOrigine.numero}</Link></dd></>}
            {data.derives.map((x: any) => <Fragment key={x.id}><dt>{x.type}</dt><dd><Link to={`/documents/voir/${x.id}`}>{x.numero ?? `brouillon #${x.id}`}</Link></dd></Fragment>)}
          </dl>
        </div>
      </div>

      <div className="carte">
        <table className="table">
          <thead><tr><th>Code</th><th>Désignation</th><th className="num">Qté</th><th>U.</th><th className="num">PU HT</th><th className="num">Rem. %</th><th className="num">TVA %</th><th className="num">Total HT</th></tr></thead>
          <tbody>
            {d.lignes.map((x: any) => (
              <tr key={x.id}><td>{x.codeArticle}</td><td className="pre">{x.designation}{(x.lot || x.numerosSerie) && <div className="trace-doc">{x.lot && `Lot ${x.lot.numero}${x.lot.dateExpiration ? ` — exp. ${date(x.lot.dateExpiration)}` : ""}`}{x.numerosSerie && ` N° série : ${x.numerosSerie}`}</div>}</td><td className="num">{x.quantite}</td><td>{x.unite}</td>
                <td className="num">{money(x.prixUnitaireHt)}</td><td className="num">{x.remisePct || ""}</td><td className="num">{x.tauxTvaValeur}</td><td className="num">{money(x.montantHt)}</td></tr>
            ))}
          </tbody>
        </table>
      </div>

      <div className="grille2">
        <div>
          <div className="carte"><p className="aide">Arrêté le présent document à la somme de :</p><p><b>{data.montantEnLettres}</b></p>{d.notes && <p className="pre">{d.notes}</p>}</div>
          {comptable && (
            <div className="carte">
              <h2>Paiements — reste {money(d.totalTtc - d.montantRegle)}</h2>
              <table className="table">
                <thead><tr><th>Date</th><th>Origine</th><th className="num">Encaissé</th><th className="num">Retenue</th></tr></thead>
                <tbody>
                  {data.imputations.map((i: any) => (
                    <tr key={i.id}><td>{date(i.date)}</td>
                      <td>{i.reglementId ? "Règlement" : d.type === "Avoir" ? `Facture ${i.facture}` : <Link to={`/documents/voir/${i.avoirId}`}>Avoir {i.avoir}</Link>}</td>
                      <td className="num">{money(i.montant)}</td><td className="num">{i.montantRetenue ? money(i.montantRetenue) : ""}</td></tr>
                  ))}
                  {data.imputations.length === 0 && <tr><td colSpan={4} className="vide">Aucun paiement.</td></tr>}
                </tbody>
              </table>
            </div>
          )}
          {data.traites.length > 0 && (
            <div className="carte">
              <h2>Traites <a className="btn petit" href={`/impression/traites?ids=${data.traites.map((t: any) => t.id).join(",")}`} target="_blank">Imprimer</a></h2>
              <table className="table">
                <thead><tr><th>N°</th><th>Échéance</th><th className="num">Montant</th><th>Statut</th></tr></thead>
                <tbody>{data.traites.map((t: any) => <tr key={t.id}><td>{t.numero}</td><td>{date(t.dateEcheance)}</td><td className="num">{money(t.montant)}</td><td><Badge statut={t.statut} libelle={STATUTS_TRAITE[t.statut]} /></td></tr>)}</tbody>
              </table>
            </div>
          )}
          {comptable && <EfactureBloc docId={d.id} ef={data.efacture} parametres={l?.parametres} onChange={reload} setErr={setErr} ouvrir={setModal} />}
        </div>
        <Totaux t={tot} retenue={d.type === "Facture" ? d.retenuePrevue : 0} />
      </div>

      {modal === "traites" && <ModalTraites doc={d} lieu={l?.parametres.traiteLieuCreation} onClose={() => setModal(null)} onDone={() => { setModal(null); reload(); }} />}
      {modal === "avoir" && <ModalImputerAvoir avoir={d} onClose={() => setModal(null)} onDone={() => { setModal(null); reload(); }} />}
      {modal === "signe" && <ModalXmlSigne docId={d.id} onClose={() => setModal(null)} onDone={() => { setModal(null); reload(); }} />}
      {modal === "statutEf" && <ModalStatutEf docId={d.id} ef={data.efacture} onClose={() => setModal(null)} onDone={() => { setModal(null); reload(); }} />}
    </>
  );
}

function EfactureBloc({ docId, ef, parametres, onChange, setErr, ouvrir }: any) {
  const [occupe, setOccupe] = useState(false);
  if (!parametres?.efactureActive) return null;
  const api_ = parametres.efactureMode === "Api";
  const run = async (url: string, conf?: string) => {
    setOccupe(true);
    try { if (await action(() => api.post(url), setErr, conf)) onChange(); } finally { setOccupe(false); }
  };
  const depose = ef && ["Envoye", "Accepte"].includes(ef.statut);
  return (
    <div className="carte">
      <h2>Facture électronique El Fatoora {ef && <Badge statut={ef.statut} libelle={STATUTS_EF[ef.statut]} />}
        <small className="aide">{api_ ? `API TTN — ${parametres.efactureProduction ? "production" : "test"}` : "dépôt manuel sur le portail"}</small></h2>
      {ef?.referenceTtn && <div className="ttn-ref"><QrCode valeur={ef.qrContenu ?? ef.referenceTtn} taille={96} /><div>Référence TTN<br /><b>{ef.referenceTtn}</b></div></div>}
      {ef?.numeroDepot && <p className="aide">N° de dépôt : {ef.numeroDepot}{ef.derniereConsultation ? ` — dernière consultation ${new Date(ef.derniereConsultation).toLocaleString("fr-FR")}` : ""}</p>}
      {ef?.message && <pre className="message">{ef.message}</pre>}
      <div className="etapes">
        <span className={ef ? "fait" : ""}>1. TEIF</span><span className={ef?.signe ? "fait" : ""}>2. Signature</span>
        <span className={depose ? "fait" : ""}>3. Dépôt TTN</span><span className={ef?.statut === "Accepte" ? "fait" : ef?.statut === "Rejete" ? "ko" : ""}>4. Validation</span>
      </div>
      <div className="actions">
        {!ef && <button className="btn primaire" disabled={occupe} onClick={() => run(`/efactures/${docId}/traiter`)}>Générer{parametres.efactureSignature !== "ImportManuel" ? ", signer" : ""}{api_ && parametres.efactureSignature !== "ImportManuel" ? " et envoyer" : ""}</button>}
        {!depose && <button className="btn" disabled={occupe} onClick={() => run(`/efactures/${docId}/generer`)}>{ef ? "Régénérer le TEIF" : "Générer le TEIF seul"}</button>}
        {ef && !depose && parametres.efactureSignature !== "ImportManuel" && <button className="btn" disabled={occupe} onClick={() => run(`/efactures/${docId}/signer`)}>Signer</button>}
        {ef && !depose && <button className="btn" onClick={() => ouvrir("signe")}>Importer le XML signé</button>}
        {ef?.signe && !depose && api_ && <button className="btn primaire" disabled={occupe} onClick={() => run(`/efactures/${docId}/envoyer`, "Déposer la facture signée sur El Fatoora ?")}>Envoyer à TTN</button>}
        {ef?.numeroDepot && ef.statut !== "Accepte" && <button className="btn" disabled={occupe} onClick={() => run(`/efactures/${docId}/consulter`)}>Consulter TTN</button>}
        {ef && <a className="btn" href={`/api/efactures/${docId}/xml`}>XML TEIF</a>}
        {ef?.signe && <a className="btn" href={`/api/efactures/${docId}/xml?signe=true`}>XML signé</a>}
        {ef?.retourTtn && <a className="btn" href={`/api/efactures/${docId}/xml?ttn=true`}>XML TTN</a>}
        {ef && <button className="btn" onClick={() => ouvrir("statutEf")}>{api_ ? "Corriger le statut" : "Saisir la référence TTN"}</button>}
      </div>
    </div>
  );
}

function ModalTraites({ doc, lieu, onClose, onDone }: any) {
  const [g, setG] = useState<any>({ nbEcheances: doc.modePaiement?.nbEcheances || 1, premiereEcheance: doc.dateEcheance ?? today(),
    intervalleJours: doc.modePaiement?.intervalleJours || 30, lieuCreation: lieu });
  const [err, setErr] = useState<string | null>(null);
  const b = bind(g, setG);
  const net = doc.totalTtc - doc.montantRegle - (doc.retenuePrevue || 0);
  return (
    <Modal titre="Générer des traites" onClose={onClose}>
      <Erreur msg={err} />
      <p>Montant à couvrir : <b>{money(net)}</b>{doc.retenuePrevue ? " (après retenue à la source)" : ""}</p>
      <div className="form-grille">
        <Field label="Nombre d'échéances"><input {...b.num("nbEcheances")} min={1} /></Field>
        <Field label="Première échéance"><input {...b.date("premiereEcheance")} /></Field>
        <Field label="Intervalle (jours)"><input {...b.num("intervalleJours")} /></Field>
        <Field label="Lieu de création"><input {...b.text("lieuCreation")} /></Field>
      </div>
      <div className="modal-actions">
        <button className="btn" onClick={onClose}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          const r = await action(() => api.post(`/documents/${doc.id}/traites`, g), setErr);
          if (r) { window.open(`/impression/traites?ids=${r.map((t: any) => t.id).join(",")}`, "_blank"); onDone(); }
        }}>Générer et imprimer</button>
      </div>
    </Modal>
  );
}

function ModalImputerAvoir({ avoir, onClose, onDone }: any) {
  const { data } = useLoad(`/documents${qs({ type: "Facture", tierId: avoir.tierId, nonSoldees: true, taille: 100 })}`);
  const [factureId, setFactureId] = useState<number | null>(avoir.documentOrigineId);
  const [montant, setMontant] = useState(avoir.totalTtc - avoir.montantRegle);
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre="Imputer l'avoir sur une facture" onClose={onClose}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Facture" large>
          <select value={factureId ?? ""} onChange={(e) => setFactureId(Number(e.target.value) || null)}>
            <Options items={data?.items} label={(f) => `${f.numero} — reste ${money(f.resteAPayer)}`} vide="Choisir…" />
          </select>
        </Field>
        <Field label="Montant"><input type="number" step="any" value={montant} onChange={(e) => setMontant(Number(e.target.value))} /></Field>
      </div>
      <div className="modal-actions">
        <button className="btn" onClick={onClose}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          if (await action(() => api.post(`/documents/${avoir.id}/imputer-avoir`, { factureId, montant }).then(() => true), setErr)) onDone();
        }}>Imputer</button>
      </div>
    </Modal>
  );
}

function ModalXmlSigne({ docId, onClose, onDone }: any) {
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre="Importer le XML signé" onClose={onClose}>
      <Erreur msg={err} />
      <input type="file" accept=".xml" onChange={async (e) => {
        const f = e.target.files?.[0];
        if (!f) return;
        const xml = await f.text();
        if (await action(() => api.post(`/efactures/${docId}/importer-signe`, { xml }), setErr)) onDone();
      }} />
    </Modal>
  );
}

function ModalStatutEf({ docId, ef, onClose, onDone }: any) {
  const [s, setS] = useState<any>({ statut: ef?.statut === "Signe" || ef?.statut === "Genere" ? "Accepte" : ef?.statut ?? "Accepte", referenceTtn: ef?.referenceTtn ?? "", message: "", qr: ef?.qrContenu ?? "" });
  const [err, setErr] = useState<string | null>(null);
  const b = bind(s, setS);
  return (
    <Modal titre="Statut El Fatoora" onClose={onClose}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Statut">
          <select {...b.select("statut", false)}>{Object.entries(STATUTS_EF).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
        </Field>
        <Field label="Référence TTN"><input {...b.text("referenceTtn")} /></Field>
        <Field label="Contenu du QR code (vide = référence TTN)" large><input {...b.text("qr")} /></Field>
        <Field label="Message / motif de rejet" large><textarea {...b.text("message")} /></Field>
      </div>
      <div className="modal-actions">
        <button className="btn" onClick={onClose}>Annuler</button>
        <button className="btn primaire" onClick={async () => { if (await action(() => api.post(`/efactures/${docId}/statut`, s), setErr)) onDone(); }}>Enregistrer</button>
      </div>
    </Modal>
  );
}
