import { Fragment, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api, qs } from "../api";
import ArticlePicker from "../components/ArticlePicker";
import { STATUTS_OF, STATUTS_OPERATION, TYPES_MVT, date, duree, money, r3, today } from "../format";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, Pagination, action, bind, useListes, useLoad } from "../ui";
import { locale } from "../i18n";

const ETAPES = ["Brouillon", "Confirme", "EnCours", "Termine"];
const cout = (a: any) => Number(a?.coutMoyen) || Number(a?.dernierPrixAchat) || Number(a?.prixAchatHt) || 0;
const heure = (d: string) => new Date(d).toLocaleTimeString(locale, { hour: "2-digit", minute: "2-digit" });

// ====================================================================== Ordres de fabrication
export function OrdresFabrication() {
  const [f, setF] = useState<any>({ q: "", statut: "" });
  const [page, setPage] = useState(1);
  const { data, error } = useLoad<any>(`/fabrication/ordres${qs({ ...f, page })}`, [f.q, f.statut, page]);
  const nav = useNavigate();
  const b = bind(f, (n: any) => { setF(n); setPage(1); });
  const nb = (s: string) => data?.kpi.find((k: any) => k.statut === s)?.nombre ?? 0;
  return (
    <>
      <PageHeader titre="Ordres de fabrication">
        <Link className="btn" to="/fabrication/charge">Charge des postes</Link>
        <Link className="btn primaire d-creer" to="/fabrication/ordres/nouveau">+ Ordre de fabrication</Link>
      </PageHeader>
      <div className="kpis petit">
        {["Brouillon", "Confirme", "EnCours", "Termine"].map((s) => (
          <div key={s} className={`kpi clic${f.statut === s ? " choisi" : ""}`} onClick={() => { setF({ ...f, statut: f.statut === s ? "" : s }); setPage(1); }}>
            <span>{STATUTS_OF[s]}</span><b>{nb(s)}</b>
          </div>
        ))}
      </div>
      <div className="filtres">
        <input placeholder="N°, article, origine, lot…" {...b.text("q")} />
        <select {...b.text("statut")}><option value="">Tous statuts</option>{Object.entries(STATUTS_OF).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
      </div>
      <Erreur msg={error} />
      <table className="table">
        <thead><tr><th>N°</th><th>Article fabriqué</th><th className="num">Quantité</th><th>Prévu le</th><th>Opérations</th><th>Statut</th>
          <th className="num">Coût unitaire prévu</th><th className="num">Coût unitaire réel</th><th>Dépôt</th></tr></thead>
        <tbody>
          {data?.items.map((o: any) => {
            const prevuU = o.quantite ? o.coutPrevu / o.quantite : 0;
            const ecart = o.statut === "Termine" && prevuU ? (o.coutUnitaire - prevuU) / prevuU * 100 : null;
            return (
              <tr key={o.id} className="clic" onClick={() => nav(`/fabrication/ordres/${o.id}`)}>
                <td><Link to={`/fabrication/ordres/${o.id}`}>{o.numero}</Link>{o.chrono && <span title="Chronomètre en cours"> ⏱</span>}</td>
                <td>{o.article}{o.origine && <div className="aide">{o.origine}</div>}</td>
                <td className="num">{o.statut === "Termine" ? <>{o.quantiteProduite} / {o.quantite}{o.quantiteRebut > 0 && <div className="aide">rebut {o.quantiteRebut}</div>}</> : o.quantite}</td>
                <td>{date(o.datePrevue)}{o.priorite > 1 && <span className="rouge" title="Priorité haute"> ●</span>}</td>
                <td>{o.operations ? `${o.operationsFaites} / ${o.operations}` : "—"}</td>
                <td><Badge statut={o.statut} libelle={STATUTS_OF[o.statut]} /></td>
                <td className="num">{money(prevuU)}</td>
                <td className="num">{o.statut === "Termine" ? <>{money(o.coutUnitaire)}{ecart != null && <div className={ecart > 0 ? "rouge aide" : "aide"}>{ecart > 0 ? "+" : ""}{ecart.toFixed(1)} %</div>}</> : ""}</td>
                <td>{o.depot}</td>
              </tr>
            );
          })}
          {data?.items.length === 0 && <tr><td colSpan={9} className="vide">Aucun ordre de fabrication.</td></tr>}
        </tbody>
      </table>
      {data && <Pagination page={page} total={data.total} taille={50} onPage={setPage} />}
    </>
  );
}

/** Création d'un ordre : article, nomenclature, quantité, dépôts. */
export function NouvelOrdre() {
  const l = useListes();
  const nav = useNavigate();
  const [o, setO] = useState<any>({ articleId: null, nomenclatureId: null, quantite: 1, depotComposantsId: null, depotProduitId: null, zoneProduitId: null,
    datePrevue: today(), priorite: 1, responsable: "", origine: "", notes: "" });
  const [article, setArticle] = useState<any>(null);
  const [noms, setNoms] = useState<any[]>([]);
  const [err, setErr] = useState<string | null>(null);
  const b = bind(o, setO);
  useEffect(() => {
    const d = l?.depots?.[0]?.id ?? null;
    if (d && !o.depotComposantsId) setO((x: any) => ({ ...x, depotComposantsId: d, depotProduitId: d }));
  }, [l]);
  async function choisir(a: any) {
    setArticle(a);
    const ns = await api.get<any[]>(`/fabrication/nomenclatures${qs({ articleId: a.id, actives: true })}`);
    setNoms(ns);
    const def = ns.find((n) => n.parDefaut) ?? ns[0];
    setO((x: any) => ({ ...x, articleId: a.id, nomenclatureId: def?.id ?? null, quantite: def?.quantite ?? x.quantite }));
  }
  return (
    <>
      <PageHeader titre="Nouvel ordre de fabrication">
        <button className="btn" onClick={() => nav("/fabrication/ordres")}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          const r = await action(() => api.post<any>("/fabrication/ordres", o), setErr);
          if (r) nav(`/fabrication/ordres/${r.id}`);
        }}>Créer l'ordre</button>
      </PageHeader>
      <Erreur msg={err} />
      <div className="carte form-grille">
        <Field label="Article à fabriquer *" large><ArticlePicker vue="achat" stockable label={article ? `${article.code} — ${article.designation}` : ""} onChange={choisir} /></Field>
        <Field label="Nomenclature" aide={article && !noms.length ? "Aucune nomenclature : créez-la ou ajoutez les composants après création" : undefined}>
          <select {...b.select("nomenclatureId")}><Options items={noms} label={(n: any) => `${n.code} — ${n.libelle} (pour ${n.quantite})`} vide="Sans nomenclature" /></select>
        </Field>
        <Field label="Quantité à fabriquer *"><input {...b.num("quantite")} /></Field>
        <Field label="Dépôt des composants" aide="Stock consommé"><select {...b.select("depotComposantsId")}><Options items={l?.depots} /></select></Field>
        <Field label="Dépôt du produit fini" aide="Stock alimenté"><select {...b.select("depotProduitId")}><Options items={l?.depots} /></select></Field>
        <Field label="Date prévue"><input {...b.date("datePrevue")} /></Field>
        <Field label="Priorité"><select {...b.select("priorite")}><option value={1}>Normale</option><option value={2}>Haute</option><option value={3}>Urgente</option></select></Field>
        <Field label="Responsable"><input {...b.text("responsable")} /></Field>
        <Field label="Origine" aide="Commande client, réassort…"><input {...b.text("origine")} /></Field>
        <Field label="Notes" large><textarea rows={2} {...b.text("notes")} /></Field>
      </div>
      {!noms.length && article && <Info>Sans nomenclature, l'ordre est créé vide : ajoutez ses composants et ses opérations depuis sa fiche (bouton « Modifier »). <Link to="/fabrication/nomenclatures/nouveau">Créer une nomenclature</Link></Info>}
    </>
  );
}

/** Fiche d'un ordre : étapes, composants, opérations et pointage, frais, coût prévu / réel, clôture de la production. */
export function OrdreFabrication() {
  const { id } = useParams();
  const { data: o, error, reload } = useLoad<any>(`/fabrication/ordres/${id}`, [id]);
  const nav = useNavigate();
  const [err, setErr] = useState<string | null>(null);
  const [edition, setEdition] = useState<any>(null);
  const [modal, setModal] = useState<"terminer" | "temps" | "frais" | null>(null);
  const [opTemps, setOpTemps] = useState<number | null>(null);
  const [ouverte, setOuverte] = useState<number | null>(null);
  const chrono = o?.operations.some((x: any) => x.pointages.some((p: any) => !p.fin));
  useEffect(() => {   // temps réel des chronomètres en cours
    if (!chrono) return;
    const t = setInterval(reload, 30000);
    return () => clearInterval(t);
  }, [chrono]);
  if (!o) return <Erreur msg={error} />;
  const ouvert = o.statut === "Brouillon" || o.statut === "Confirme";
  const actif = o.statut !== "Termine" && o.statut !== "Annule";
  const faire = async (url: string, corps: any = {}, confirmation?: string) => { if (await action(() => api.post(url, corps).then(() => true), setErr, confirmation)) reload(); };
  const c = o.couts;
  const ecart = c.prevu ? (c.total - c.prevu) / c.prevu * 100 : 0;
  const manques = o.composants.filter((x: any) => x.manque);

  return (
    <>
      <PageHeader titre={<>OF {o.numero} <Badge statut={o.statut} libelle={STATUTS_OF[o.statut]} /></>}>
        <Link className="btn" to="/fabrication/ordres">← Ordres</Link>
        <button className="btn" onClick={() => window.print()}>Imprimer</button>
        {ouvert && !edition && <button className="btn d-modifier" onClick={() => setEdition({
          articleId: o.articleId, nomenclatureId: o.nomenclatureId, quantite: o.quantite, depotComposantsId: o.depotComposantsId, depotProduitId: o.depotProduitId,
          zoneProduitId: o.zoneProduitId, datePrevue: o.datePrevue, priorite: o.priorite, responsable: o.responsable ?? "", origine: o.origine ?? "", notes: o.notes ?? "",
          composants: o.composants.map((x: any) => ({ articleId: x.articleId, code: x.code, designation: x.designation, quantite: x.quantitePrevue, coutUnitaire: x.coutUnitaire })),
          operations: o.operations.map((x: any) => ({ libelle: x.libelle, posteTravailId: x.posteTravailId, tempsPrevuMin: x.tempsPrevuMin, instructions: x.instructions })),
        })}>Modifier</button>}
        {(o.statut === "Brouillon" || o.statut === "Annule") && <button className="btn danger d-supprimer" onClick={async () => {
          if (await action(() => api.del(`/fabrication/ordres/${o.id}`).then(() => true), setErr, `Supprimer l'ordre ${o.numero} ?`)) nav("/fabrication/ordres");
        }}>Supprimer</button>}
        {actif && <button className="btn d-modifier" onClick={() => faire(`/fabrication/ordres/${o.id}/annuler`, {}, `Annuler l'ordre ${o.numero} ? Aucun mouvement de stock n'a encore été passé.`)}>Annuler l'ordre</button>}
        {o.statut === "Brouillon" && <button className="btn d-modifier" onClick={() => faire(`/fabrication/ordres/${o.id}/confirmer`)}>Confirmer</button>}
        {ouvert && <button className="btn d-modifier" onClick={() => faire(`/fabrication/ordres/${o.id}/demarrer`)}>Démarrer la production</button>}
        {actif && <button className="btn primaire d-modifier" onClick={() => setModal("terminer")}>Terminer la production</button>}
      </PageHeader>
      <Erreur msg={err} />
      <div className="etapes">{ETAPES.map((s, i) => <span key={s} className={o.statut === "Annule" ? "" : ETAPES.indexOf(o.statut) >= i ? "fait" : ""}>{STATUTS_OF[s]}</span>)}</div>
      {o.statut === "Annule" && <div className="alerte erreur">Ordre annulé.</div>}
      {actif && manques.length > 0 && <div className="alerte avertissement">Stock insuffisant dans {o.depotComposants} : {manques.map((x: any) => `${x.code} (manque ${r3(x.quantitePrevue - x.disponible)})`).join(", ")}.</div>}

      {edition ? <EditionOrdre o={o} e={edition} setE={setEdition} onFini={() => { setEdition(null); reload(); }} /> : <>
        <div className="kpis">
          <div className="kpi"><span>Article</span><b style={{ fontSize: 15 }}>{o.article.code} — {o.article.designation}</b>
            <small className="aide">{o.nomenclature ?? "sans nomenclature"}</small></div>
          <div className="kpi"><span>Quantité</span><b>{o.statut === "Termine" ? `${o.quantiteProduite} / ${o.quantite}` : o.quantite} {o.article.unite}</b>
            {o.quantiteRebut > 0 && <small className="aide">rebut {o.quantiteRebut}</small>}</div>
          <div className="kpi"><span>Coût prévu</span><b>{money(c.prevu)}</b><small className="aide">{money(c.prevuUnitaire)} / unité</small></div>
          <div className="kpi"><span>{c.definitif ? "Coût réel" : "Coût réel en cours"}</span><b>{money(c.total)}</b>
            <small className={`aide ${ecart > 0.05 ? "rouge" : ""}`}>{money(c.unitaire)} / unité · écart {ecart > 0 ? "+" : ""}{ecart.toFixed(1)} %</small></div>
          <div className="kpi"><span>Temps</span><b>{duree(c.tempsReelMin)}</b><small className="aide">prévu {duree(c.tempsPrevuMin)}</small></div>
        </div>
        <div className="carte form-grille lecture">
          <Field label="Dépôt des composants"><span>{o.depotComposants}</span></Field>
          <Field label="Dépôt du produit fini"><span>{o.depotProduit}</span></Field>
          <Field label="Date prévue"><span>{date(o.datePrevue)}</span></Field>
          <Field label="Début / fin"><span>{o.dateDebut ? new Date(o.dateDebut).toLocaleString(locale) : "—"} {o.dateFin && `→ ${new Date(o.dateFin).toLocaleString(locale)}`}</span></Field>
          <Field label="Responsable"><span>{o.responsable ?? "—"}</span></Field>
          <Field label="Origine"><span>{o.origine ?? "—"}</span></Field>
          {o.numeroLot && <Field label="Lot produit"><span>{o.numeroLot}{o.dateExpiration && ` · exp. ${date(o.dateExpiration)}`}</span></Field>}
          {o.numerosSerie && <Field label="N° de série produits" large><span>{o.numerosSerie}</span></Field>}
          {o.notes && <Field label="Notes" large><span className="pre">{o.notes}</span></Field>}
        </div>
      </>}

      {!edition && <>
        <div className="carte">
          <h2>Composants <small className="aide">consommés dans {o.depotComposants}</small></h2>
          <table className="table">
            <thead><tr><th>Article</th><th className="num">Prévu</th><th className="num">Disponible</th><th className="num">Consommé</th><th>Lot / séries</th>
              <th className="num">Coût unitaire</th><th className="num">Coût</th></tr></thead>
            <tbody>
              {o.composants.map((x: any) => (
                <tr key={x.id} className={x.manque ? "a-verifier" : ""}>
                  <td>{x.code} — {x.designation}</td><td className="num">{x.quantitePrevue} {x.unite}</td>
                  <td className={`num ${x.manque ? "rouge" : ""}`}>{x.stockable ? x.disponible : "—"}</td>
                  <td className="num">{o.statut === "Termine" ? x.quantiteConsommee : ""}</td>
                  <td>{x.lot ?? ""}{x.numerosSerie ? ` ${x.numerosSerie}` : ""}</td>
                  <td className="num">{money(x.coutUnitaire)}</td><td className="num">{money(x.coutTotal)}</td>
                </tr>
              ))}
              {o.composants.length === 0 && <tr><td colSpan={7} className="vide">Aucun composant.</td></tr>}
            </tbody>
            <tfoot><tr><td colSpan={6}>Matières {c.definitif ? "(coût réel de sortie)" : "(au coût moyen actuel)"}</td><td className="num">{money(c.composants)}</td></tr></tfoot>
          </table>
        </div>

        <div className="carte">
          <h2>Opérations et temps {actif && <button className="btn petit d-modifier" onClick={() => { setOpTemps(o.operations[0]?.id ?? null); setModal("temps"); }} disabled={!o.operations.length}>+ Saisir un temps</button>}</h2>
          <table className="table">
            <thead><tr><th>#</th><th>Opération</th><th>Poste</th><th className="num">Temps prévu</th><th className="num">Temps réel</th><th>Statut</th>
              <th className="num">Coût prévu</th><th className="num">Coût réel</th><th>Pointage</th></tr></thead>
            <tbody>
              {o.operations.map((x: any) => (
                <Fragment key={x.id}>
                  <tr>
                    <td>{x.ordre}</td>
                    <td><button className="btn lien" onClick={() => setOuverte(ouverte === x.id ? null : x.id)} title="Détail des pointages">{x.libelle}</button>
                      {x.instructions && <div className="aide pre">{x.instructions}</div>}</td>
                    <td>{x.poste}<div className="aide">{money(x.coutHoraireMachine)} + {money(x.coutHoraireMainOeuvre)} × {x.nbOperateurs} / h</div></td>
                    <td className="num">{duree(x.tempsPrevuMin)}</td>
                    <td className={`num ${x.tempsReelMin > x.tempsPrevuMin * 1.1 ? "rouge" : ""}`}>{duree(x.tempsReelMin)}</td>
                    <td><Badge statut={x.statut} libelle={STATUTS_OPERATION[x.statut]} /></td>
                    <td className="num">{money(x.coutPrevu)}</td><td className="num">{money(x.coutReel)}</td>
                    <td className="actions-ligne">
                      {actif && (x.monChrono
                        ? <><button className="btn petit d-modifier" onClick={() => faire(`/fabrication/ordres/${o.id}/temps/${x.monChrono}/arreter`)}>⏸ Arrêter</button>
                          <button className="btn petit d-modifier" onClick={() => faire(`/fabrication/ordres/${o.id}/temps/${x.monChrono}/arreter?terminer=true`)}>✓ Terminer</button></>
                        : x.statut !== "Terminee" ? <>
                          <button className="btn petit primaire d-modifier" onClick={() => faire(`/fabrication/ordres/${o.id}/operations/${x.id}/demarrer`)}>▶ Démarrer</button>
                          <button className="btn petit d-modifier" onClick={() => faire(`/fabrication/ordres/${o.id}/operations/${x.id}/statut`, { statut: "Terminee" })}>✓</button></>
                        : <button className="btn petit lien d-modifier" onClick={() => faire(`/fabrication/ordres/${o.id}/operations/${x.id}/statut`, { statut: "AFaire" })}>Rouvrir</button>)}
                      {x.pointages.some((p: any) => !p.fin) && <span className="aide"> ⏱ {x.pointages.filter((p: any) => !p.fin).map((p: any) => p.operateur).join(", ")}</span>}
                    </td>
                  </tr>
                  {ouverte === x.id && (
                    <tr><td></td><td colSpan={8}>
                      <table className="table compacte">
                        <thead><tr><th>Opérateur</th><th>Début</th><th>Fin</th><th className="num">Durée</th><th>Notes</th><th></th></tr></thead>
                        <tbody>
                          {x.pointages.map((p: any) => (
                            <tr key={p.id}><td>{p.operateur}</td><td>{date(p.debut)} {heure(p.debut)}</td><td>{p.fin ? heure(p.fin) : <i>en cours</i>}</td>
                              <td className="num">{p.fin ? duree(p.minutes) : ""}</td><td>{p.notes}</td>
                              <td>{actif && <button className="btn lien d-modifier" onClick={async () => {
                                if (await action(() => api.del(`/fabrication/ordres/${o.id}/temps/${p.id}`).then(() => true), setErr, "Supprimer ce pointage ?")) reload(); }}>✕</button>}</td></tr>
                          ))}
                          {x.pointages.length === 0 && <tr><td colSpan={6} className="vide">Aucun pointage.</td></tr>}
                        </tbody>
                      </table>
                    </td></tr>
                  )}
                </Fragment>
              ))}
              {o.operations.length === 0 && <tr><td colSpan={9} className="vide">Aucune opération : le coût ne comprendra que les composants et les frais.</td></tr>}
            </tbody>
            <tfoot><tr><td colSpan={3}>Machine {money(c.machine)} · main-d'œuvre {money(c.mainOeuvre)}</td><td className="num">{duree(c.tempsPrevuMin)}</td><td className="num">{duree(c.tempsReelMin)}</td>
              <td></td><td></td><td className="num">{money(c.machine + c.mainOeuvre)}</td><td></td></tr></tfoot>
          </table>
        </div>

        <div className="carte">
          <h2>Frais réels {actif && <button className="btn petit d-modifier" onClick={() => setModal("frais")}>+ Frais</button>}</h2>
          <table className="table">
            <thead><tr><th>Date</th><th>Libellé</th><th>Référence</th><th className="num">Montant</th><th></th></tr></thead>
            <tbody>
              {o.frais.map((x: any) => (
                <tr key={x.id}><td>{date(x.date)}</td><td>{x.libelle}</td><td>{x.reference}</td><td className="num">{money(x.montant)}</td>
                  <td>{actif && <button className="btn lien d-modifier" onClick={async () => { if (await action(() => api.del(`/fabrication/ordres/${o.id}/frais/${x.id}`).then(() => true), setErr, "Supprimer ces frais ?")) reload(); }}>✕</button>}</td></tr>
              ))}
              {o.frais.length === 0 && <tr><td colSpan={5} className="vide">Énergie, sous-traitance, transport… : ajoutez les frais réels de l'ordre.</td></tr>}
            </tbody>
            <tfoot><tr><td colSpan={3}>Total des frais</td><td className="num">{money(c.frais)}</td><td></td></tr></tfoot>
          </table>
        </div>

        <div className="carte">
          <h2>Coût de revient {c.definitif ? "réel" : "(estimation en cours)"}</h2>
          <table className="table totaux-of">
            <thead><tr><th></th><th className="num">Montant</th><th className="num">Par unité {c.definitif ? "produite" : "prévue"}</th><th className="num">Part</th></tr></thead>
            <tbody>
              {[["Matières (composants)", c.composants], ["Machines", c.machine], ["Main-d'œuvre", c.mainOeuvre], ["Frais", c.frais]].map(([lib, m]: any) => (
                <tr key={lib}><td>{lib}</td><td className="num">{money(m)}</td><td className="num">{money(m / (c.definitif ? o.quantiteProduite || 1 : o.quantite || 1))}</td>
                  <td className="num">{c.total ? (m / c.total * 100).toFixed(1) : 0} %</td></tr>
              ))}
            </tbody>
            <tfoot>
              <tr><td>Total</td><td className="num"><b>{money(c.total)}</b></td><td className="num"><b>{money(c.unitaire)}</b></td><td></td></tr>
              <tr><td>Prévu</td><td className="num">{money(c.prevu)}</td><td className="num">{money(c.prevuUnitaire)}</td><td className={`num ${ecart > 0.05 ? "rouge" : ""}`}>{ecart > 0 ? "+" : ""}{ecart.toFixed(1)} %</td></tr>
            </tfoot>
          </table>
          {c.definitif && <p className="aide">Le produit fini est entré en stock à {money(c.unitaire)} l'unité : son coût moyen pondéré (CMUP) en tient compte.</p>}
        </div>

        {o.mouvements.length > 0 && (
          <div className="carte">
            <h2>Mouvements de stock</h2>
            <table className="table compacte">
              <thead><tr><th>Date</th><th>Type</th><th>Article</th><th>Lot / série</th><th className="num">Quantité</th><th className="num">Coût unitaire</th></tr></thead>
              <tbody>{o.mouvements.map((m: any) => (
                <tr key={m.id}><td>{new Date(m.date).toLocaleString(locale)}</td><td>{TYPES_MVT[m.type] ?? m.type}</td><td>{m.article}</td><td>{m.lot ?? m.serie ?? ""}</td>
                  <td className={`num ${m.quantite < 0 ? "rouge" : ""}`}>{m.quantite}</td><td className="num">{money(m.coutUnitaire)}</td></tr>))}</tbody>
            </table>
          </div>
        )}
      </>}

      {modal === "terminer" && <TerminerOrdre o={o} onClose={() => setModal(null)} onDone={() => { setModal(null); reload(); }} />}
      {modal === "temps" && <SaisieTemps o={o} opId={opTemps} onClose={() => setModal(null)} onDone={() => { setModal(null); reload(); }} />}
      {modal === "frais" && <SaisieFrais o={o} onClose={() => setModal(null)} onDone={() => { setModal(null); reload(); }} />}
    </>
  );
}

/** Modification d'un ordre en brouillon ou confirmé : en-tête, composants et opérations. */
function EditionOrdre({ o, e, setE, onFini }: { o: any; e: any; setE: (x: any) => void; onFini: () => void }) {
  const l = useListes();
  const { data: postes } = useLoad<any[]>("/fabrication/postes");
  const [err, setErr] = useState<string | null>(null);
  const b = bind(e, setE);
  const majC = (i: number, n: any) => setE({ ...e, composants: e.composants.map((x: any, j: number) => (j === i ? { ...x, ...n } : x)) });
  const majO = (i: number, n: any) => setE({ ...e, operations: e.operations.map((x: any, j: number) => (j === i ? { ...x, ...n } : x)) });
  return (
    <>
      <Erreur msg={err} />
      <div className="carte form-grille">
        <Field label="Quantité à fabriquer"><input {...b.num("quantite")} /></Field>
        <Field label="Dépôt des composants"><select {...b.select("depotComposantsId")}><Options items={l?.depots} /></select></Field>
        <Field label="Dépôt du produit fini"><select {...b.select("depotProduitId")}><Options items={l?.depots} /></select></Field>
        <Field label="Date prévue"><input {...b.date("datePrevue")} /></Field>
        <Field label="Priorité"><select {...b.select("priorite")}><option value={1}>Normale</option><option value={2}>Haute</option><option value={3}>Urgente</option></select></Field>
        <Field label="Responsable"><input {...b.text("responsable")} /></Field>
        <Field label="Origine"><input {...b.text("origine")} /></Field>
        <Field label="Notes" large><textarea rows={2} {...b.text("notes")} /></Field>
      </div>
      <div className="carte">
        <h2>Composants <button className="btn petit" title="Recalculer composants et opérations depuis la nomenclature pour la quantité saisie" disabled={!e.nomenclatureId}
          onClick={async () => { if (await action(() => api.put(`/fabrication/ordres/${o.id}`, { ...e, composants: null, operations: null, quantite: e.quantite }).then(() => true), setErr)) onFini(); }}>
          Recalculer depuis la nomenclature</button></h2>
        <table className="table edit">
          <thead><tr><th>Article</th><th style={{ width: 140 }}>Quantité</th><th className="num">Coût unitaire</th><th></th></tr></thead>
          <tbody>
            {e.composants.map((x: any, i: number) => (
              <tr key={i}><td>{x.code} — {x.designation}</td>
                <td><input type="number" step="any" value={x.quantite} onChange={(ev) => majC(i, { quantite: Number(ev.target.value) })} /></td>
                <td className="num">{money(x.coutUnitaire)}</td>
                <td><button className="btn lien" onClick={() => setE({ ...e, composants: e.composants.filter((_: any, j: number) => j !== i) })}>✕</button></td></tr>
            ))}
            <tr><td colSpan={4}><ArticlePicker vue="achat" label="" placeholder="+ Ajouter un composant (code, désignation)…"
              onChange={(a) => setE({ ...e, composants: [...e.composants, { articleId: a.id, code: a.code, designation: a.designation, quantite: 1, coutUnitaire: cout(a) }] })} /></td></tr>
          </tbody>
        </table>
      </div>
      <div className="carte">
        <h2>Opérations</h2>
        <table className="table edit">
          <thead><tr><th>Opération</th><th>Poste</th><th style={{ width: 130 }}>Temps prévu (min)</th><th>Instructions</th><th></th></tr></thead>
          <tbody>
            {e.operations.map((x: any, i: number) => (
              <tr key={i}>
                <td><input value={x.libelle} onChange={(ev) => majO(i, { libelle: ev.target.value })} /></td>
                <td><select value={x.posteTravailId ?? ""} onChange={(ev) => majO(i, { posteTravailId: Number(ev.target.value) || null })}><Options items={postes?.filter((p) => p.actif || p.id === x.posteTravailId)} vide="Choisir…" /></select></td>
                <td><input type="number" step="any" value={x.tempsPrevuMin} onChange={(ev) => majO(i, { tempsPrevuMin: Number(ev.target.value) })} /></td>
                <td><input value={x.instructions ?? ""} onChange={(ev) => majO(i, { instructions: ev.target.value })} /></td>
                <td><button className="btn lien" onClick={() => setE({ ...e, operations: e.operations.filter((_: any, j: number) => j !== i) })}>✕</button></td>
              </tr>
            ))}
          </tbody>
          <tfoot><tr><td colSpan={5}><button className="btn petit" onClick={() => setE({ ...e, operations: [...e.operations, { libelle: "", posteTravailId: postes?.find((p) => p.actif)?.id ?? null, tempsPrevuMin: 0 }] })}>+ Opération</button></td></tr></tfoot>
        </table>
      </div>
      <div className="actions">
        <span style={{ flex: 1 }} />
        <button className="btn" onClick={() => setE(null)}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          if (await action(() => api.put(`/fabrication/ordres/${o.id}`, { ...e, composants: e.composants.map((x: any) => ({ articleId: x.articleId, quantite: x.quantite })) }).then(() => true), setErr)) onFini();
        }}>Enregistrer</button>
      </div>
    </>
  );
}

/** Clôture : quantité bonne et rebut, consommations réelles, lot / séries produits, temps réels ; aperçu du coût unitaire. */
function TerminerOrdre({ o, onClose, onDone }: { o: any; onClose: () => void; onDone: () => void }) {
  const [t, setT] = useState<any>({ quantiteProduite: o.quantite, quantiteRebut: 0, numeroLot: o.article.suivi === "Lot" ? o.numero : "", dateExpiration: null, numerosSerie: "" });
  const [conso, setConso] = useState<Record<number, { q: number; series: string }>>(
    Object.fromEntries(o.composants.map((x: any) => [x.id, { q: x.quantitePrevue, series: x.numerosSerie ?? "" }])));
  const [temps, setTemps] = useState<Record<number, number>>(Object.fromEntries(o.operations.map((x: any) => [x.id, Math.round(x.tempsReelMin * 10) / 10])));
  const [err, setErr] = useState<string | null>(null);
  const b = bind(t, setT);
  // Consommation proportionnelle à ce qui a été réellement lancé (bon + rebut)
  const ajuster = (lance: number) => setConso(Object.fromEntries(o.composants.map((x: any) => [x.id, { ...conso[x.id], q: r3(x.quantitePrevue * lance / (o.quantite || 1)) }])));
  const coutMat = o.composants.reduce((s: number, x: any) => s + (conso[x.id]?.q ?? 0) * x.coutUnitaire, 0);
  const coutTps = o.operations.reduce((s: number, x: any) => s + (temps[x.id] ?? 0) / 60 * (x.coutHoraireMachine + x.coutHoraireMainOeuvre * x.nbOperateurs), 0);
  const total = coutMat + coutTps + o.couts.frais;
  return (
    <Modal titre={`Terminer la production — ${o.numero}`} onClose={onClose} large>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label={`Quantité produite (bonne) ${o.article.unite ?? ""}`}><input {...b.num("quantiteProduite")} onBlur={() => ajuster(Number(t.quantiteProduite) + Number(t.quantiteRebut))} /></Field>
        <Field label="Rebut" aide="Coût absorbé par la production bonne"><input {...b.num("quantiteRebut")} onBlur={() => ajuster(Number(t.quantiteProduite) + Number(t.quantiteRebut))} /></Field>
        {o.article.suivi === "Lot" && <><Field label="N° de lot produit *"><input {...b.text("numeroLot")} /></Field><Field label="Date d'expiration"><input {...b.date("dateExpiration")} /></Field></>}
        {o.article.suivi === "Serie" && <Field label={`N° de série produits (${t.quantiteProduite}) *`} large><textarea rows={2} {...b.text("numerosSerie")} placeholder="Un par ligne ou séparés par des virgules" /></Field>}
      </div>
      <h3>Consommations réelles <small className="aide">dépôt {o.depotComposants}</small></h3>
      <table className="table edit compacte">
        <thead><tr><th>Composant</th><th className="num">Prévu</th><th className="num">Disponible</th><th style={{ width: 130 }}>Consommé</th><th>N° de série</th><th className="num">Coût</th></tr></thead>
        <tbody>{o.composants.map((x: any) => (
          <tr key={x.id} className={x.stockable && (conso[x.id]?.q ?? 0) > x.disponible ? "a-verifier" : ""}>
            <td>{x.code} — {x.designation}</td><td className="num">{x.quantitePrevue}</td><td className="num">{x.stockable ? x.disponible : "—"}</td>
            <td><input type="number" step="any" value={conso[x.id]?.q ?? 0} onChange={(e) => setConso({ ...conso, [x.id]: { ...conso[x.id], q: Number(e.target.value) } })} /></td>
            <td>{x.suivi === "Serie" && <input value={conso[x.id]?.series ?? ""} onChange={(e) => setConso({ ...conso, [x.id]: { ...conso[x.id], series: e.target.value } })} placeholder="N° séparés par des virgules" />}</td>
            <td className="num">{money((conso[x.id]?.q ?? 0) * x.coutUnitaire)}</td>
          </tr>))}</tbody>
      </table>
      {o.operations.length > 0 && <>
        <h3>Temps réels <small className="aide">pointés, modifiables</small></h3>
        <table className="table edit compacte">
          <thead><tr><th>Opération</th><th className="num">Prévu</th><th style={{ width: 150 }}>Réel (min)</th><th className="num">Coût</th></tr></thead>
          <tbody>{o.operations.map((x: any) => (
            <tr key={x.id}><td>{x.libelle} <small className="aide">{x.poste}</small></td><td className="num">{duree(x.tempsPrevuMin)}</td>
              <td><input type="number" step="any" value={temps[x.id] ?? 0} onChange={(e) => setTemps({ ...temps, [x.id]: Number(e.target.value) })} /></td>
              <td className="num">{money((temps[x.id] ?? 0) / 60 * (x.coutHoraireMachine + x.coutHoraireMainOeuvre * x.nbOperateurs))}</td></tr>))}</tbody>
        </table>
      </>}
      <div className="kpis petit">
        <div className="kpi"><span>Matières</span><b>{money(coutMat)}</b></div>
        <div className="kpi"><span>Temps</span><b>{money(coutTps)}</b></div>
        <div className="kpi"><span>Frais</span><b>{money(o.couts.frais)}</b></div>
        <div className="kpi"><span>Coût unitaire (estimé)</span><b>{money(total / (Number(t.quantiteProduite) || 1))}</b><small className="aide">prévu {money(o.couts.prevuUnitaire)}</small></div>
      </div>
      <p className="aide">Les matières sont valorisées au coût réel de sortie du stock (FEFO / FIFO pour les lots) : le coût définitif peut légèrement différer de l'estimation.</p>
      <div className="modal-actions">
        <button className="btn" onClick={onClose}>Retour</button>
        <button className="btn primaire" onClick={async () => {
          const r = await action(() => api.post(`/fabrication/ordres/${o.id}/terminer`, {
            ...t, consommations: o.composants.map((x: any) => ({ composantId: x.id, quantiteConsommee: conso[x.id]?.q ?? 0, lotId: x.lotId ?? null, numerosSerie: conso[x.id]?.series || null })),
            tempsReels: Object.fromEntries(o.operations.filter((x: any) => Math.abs((temps[x.id] ?? 0) - x.tempsReelMin) > 0.05).map((x: any) => [x.id, temps[x.id]])),
          }), setErr, `Terminer ${o.numero} ? Les composants sortent du stock et ${t.quantiteProduite} ${o.article.code} entrent dans ${o.depotProduit}.`);
          if (r) onDone();
        }}>Terminer et entrer en stock</button>
      </div>
    </Modal>
  );
}

function SaisieTemps({ o, opId, onClose, onDone }: { o: any; opId: number | null; onClose: () => void; onDone: () => void }) {
  const [t, setT] = useState<any>({ operationOfId: opId, minutes: 30, operateur: "", date: today(), notes: "" });
  const [err, setErr] = useState<string | null>(null);
  const b = bind(t, setT);
  return (
    <Modal titre="Saisir un temps passé" onClose={onClose}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Opération" large><select {...b.select("operationOfId")}><Options items={o.operations} label={(x: any) => `${x.ordre}. ${x.libelle} (${x.poste})`} vide={false} /></select></Field>
        <Field label="Durée (minutes)"><input {...b.num("minutes")} /></Field>
        <Field label="Date"><input {...b.date("date")} /></Field>
        <Field label="Opérateur" aide="Vide = vous"><input {...b.text("operateur")} /></Field>
        <Field label="Notes"><input {...b.text("notes")} /></Field>
      </div>
      <div className="modal-actions">
        <button className="btn" onClick={onClose}>Annuler</button>
        <button className="btn primaire" onClick={async () => { if (await action(() => api.post(`/fabrication/ordres/${o.id}/temps`, t).then(() => true), setErr)) onDone(); }}>Ajouter</button>
      </div>
    </Modal>
  );
}

function SaisieFrais({ o, onClose, onDone }: { o: any; onClose: () => void; onDone: () => void }) {
  const [f, setF] = useState<any>({ libelle: "", montant: 0, date: today(), reference: "" });
  const [err, setErr] = useState<string | null>(null);
  const b = bind(f, setF);
  return (
    <Modal titre="Frais réels de l'ordre" onClose={onClose}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Libellé *" large><input {...b.text("libelle")} list="frais-types" placeholder="Énergie, sous-traitance, transport, emballage…" /></Field>
        <datalist id="frais-types">{["Énergie", "Sous-traitance", "Transport", "Emballage", "Contrôle qualité", "Outillage"].map((x) => <option key={x} value={x} />)}</datalist>
        <Field label="Montant *"><input {...b.num("montant")} /></Field>
        <Field label="Date"><input {...b.date("date")} /></Field>
        <Field label="Référence" aide="Facture, bon…"><input {...b.text("reference")} /></Field>
      </div>
      <div className="modal-actions">
        <button className="btn" onClick={onClose}>Annuler</button>
        <button className="btn primaire" onClick={async () => { if (await action(() => api.post(`/fabrication/ordres/${o.id}/frais`, f).then(() => true), setErr)) onDone(); }}>Ajouter</button>
      </div>
    </Modal>
  );
}

// ====================================================================== Nomenclatures
export function Nomenclatures() {
  const [q, setQ] = useState("");
  const { data, error } = useLoad<any[]>(`/fabrication/nomenclatures${qs({ q })}`, [q]);
  const nav = useNavigate();
  return (
    <>
      <PageHeader titre="Nomenclatures (composants et gamme)"><Link className="btn primaire d-creer" to="/fabrication/nomenclatures/nouveau">+ Nomenclature</Link></PageHeader>
      <div className="filtres"><input placeholder="Code, libellé, article…" value={q} onChange={(e) => setQ(e.target.value)} /></div>
      <Erreur msg={error} />
      <table className="table">
        <thead><tr><th>Code</th><th>Libellé</th><th>Article fabriqué</th><th className="num">Pour</th><th className="num">Composants</th><th className="num">Opérations</th><th className="num">Ordres</th><th></th></tr></thead>
        <tbody>
          {data?.map((n) => (
            <tr key={n.id} className={`clic ${n.actif ? "" : "inactif"}`} onClick={() => nav(`/fabrication/nomenclatures/${n.id}`)}>
              <td><Link to={`/fabrication/nomenclatures/${n.id}`}>{n.code}</Link></td><td>{n.libelle}</td><td>{n.article}</td><td className="num">{n.quantite}</td>
              <td className="num">{n.composants}</td><td className="num">{n.operations}</td><td className="num">{n.ordres}</td>
              <td>{n.parDefaut && <Badge statut="Valide" libelle="Par défaut" />}{!n.actif && <Badge statut="Annule" libelle="Inactive" />}</td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={8} className="vide">Aucune nomenclature : décrivez les composants et les opérations d'un article fabriqué.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

export function NomenclatureForm() {
  const { id } = useParams();
  const nouveau = !id || id === "nouveau";
  const nav = useNavigate();
  const { data: postes } = useLoad<any[]>("/fabrication/postes");
  const [n, setN] = useState<any>(nouveau ? { code: "", libelle: "", articleId: null, article: null, quantite: 1, fraisFixes: 0, fraisUnitaires: 0, parDefaut: true, actif: true, notes: "",
    composants: [], operations: [] } : null);
  const [err, setErr] = useState<string | null>(null);
  const [coutServeur, setCoutServeur] = useState<any>(null);
  useEffect(() => {
    if (nouveau) return;
    api.get<any>(`/fabrication/nomenclatures/${id}`).then((x) => { setN(x); setCoutServeur(x.cout); }).catch((e) => setErr(e.message));
  }, [id]);
  if (!n) return <Erreur msg={err} />;
  const b = bind(n, setN);
  const majC = (i: number, v: any) => setN({ ...n, composants: n.composants.map((x: any, j: number) => (j === i ? { ...x, ...v } : x)) });
  const majO = (i: number, v: any) => setN({ ...n, operations: n.operations.map((x: any, j: number) => (j === i ? { ...x, ...v } : x)) });
  const poste = (pid: number) => postes?.find((p) => p.id === pid);
  // Coût prévu calculé en direct (composants au coût moyen, temps aux taux des postes)
  const cMat = n.composants.reduce((s: number, x: any) => s + x.quantite * (1 + (x.pertePct || 0) / 100) * (x.coutUnitaire || 0), 0);
  const cTps = n.operations.reduce((s: number, x: any) => {
    const p = poste(x.posteTravailId);
    return s + ((Number(x.tempsPreparationMin) || 0) + (Number(x.tempsMin) || 0)) / 60 * (p ? p.coutHoraireMachine + p.coutHoraireMainOeuvre * p.nbOperateurs : 0);
  }, 0);
  const cFrais = Number(n.fraisFixes || 0) + Number(n.fraisUnitaires || 0) * Number(n.quantite || 0);
  const total = cMat + cTps + cFrais;
  async function enregistrer() {
    const corps = { ...n, composants: n.composants.map((x: any) => ({ articleId: x.articleId, quantite: x.quantite, pertePct: x.pertePct || 0, notes: x.notes || null })),
      operations: n.operations.map((x: any) => ({ libelle: x.libelle, posteTravailId: x.posteTravailId, tempsPreparationMin: Number(x.tempsPreparationMin) || 0, tempsMin: Number(x.tempsMin) || 0, instructions: x.instructions || null })) };
    const r = await action(() => nouveau ? api.post<any>("/fabrication/nomenclatures", corps) : api.put<any>(`/fabrication/nomenclatures/${id}`, corps), setErr);
    if (r) nav(`/fabrication/nomenclatures/${r.id}`, { replace: true });
    if (r && !nouveau) api.get<any>(`/fabrication/nomenclatures/${id}`).then((x) => setCoutServeur(x.cout));
  }
  return (
    <>
      <PageHeader titre={nouveau ? "Nouvelle nomenclature" : `Nomenclature ${n.code}`}>
        <Link className="btn" to="/fabrication/nomenclatures">← Nomenclatures</Link>
        {!nouveau && <Link className="btn" to={`/fabrication/ordres/nouveau`}>+ Ordre de fabrication</Link>}
        {!nouveau && <button className="btn danger d-supprimer" onClick={async () => {
          if (await action(() => api.del(`/fabrication/nomenclatures/${id}`).then(() => true), setErr, `Supprimer la nomenclature ${n.code} ? Les ordres existants gardent leurs composants.`)) nav("/fabrication/nomenclatures");
        }}>Supprimer</button>}
        <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
      </PageHeader>
      <Erreur msg={err} />
      <div className="carte form-grille">
        <Field label="Article fabriqué *" large><ArticlePicker vue="achat" stockable label={n.article ? `${n.article.code} — ${n.article.designation}` : ""}
          onChange={(a) => setN({ ...n, articleId: a.id, article: a, code: n.code || `NOM-${a.code}`, libelle: n.libelle || a.designation })} /></Field>
        <Field label="Code *"><input {...b.text("code")} /></Field>
        <Field label="Libellé"><input {...b.text("libelle")} /></Field>
        <Field label="Quantité produite" aide="Les quantités et temps ci-dessous sont pour cette quantité"><input {...b.num("quantite")} /></Field>
        <Field label="Frais fixes par ordre" aide="Réglage, outillage…"><input {...b.num("fraisFixes")} /></Field>
        <Field label="Frais par unité produite" aide="Énergie, emballage…"><input {...b.num("fraisUnitaires")} /></Field>
        <div className="field checks"><span>Options</span>
          <label><input {...b.check("parDefaut")} /> Nomenclature par défaut de l'article</label>
          <label><input {...b.check("actif")} /> Active</label></div>
        <Field label="Notes" large><textarea rows={2} {...b.text("notes")} /></Field>
      </div>
      <div className="carte">
        <h2>Composants (articles de base en stock)</h2>
        <table className="table edit">
          <thead><tr><th>Article</th><th style={{ width: 120 }}>Quantité</th><th style={{ width: 100 }}>Perte %</th><th className="num">Coût unitaire</th><th className="num">Coût</th><th>Notes</th><th></th></tr></thead>
          <tbody>
            {n.composants.map((x: any, i: number) => (
              <tr key={i}><td>{x.code} — {x.designation} {x.unite && <small className="aide">{x.unite}</small>}</td>
                <td><input type="number" step="any" value={x.quantite} onChange={(e) => majC(i, { quantite: Number(e.target.value) })} /></td>
                <td><input type="number" step="any" value={x.pertePct} onChange={(e) => majC(i, { pertePct: Number(e.target.value) })} /></td>
                <td className="num">{money(x.coutUnitaire)}</td><td className="num">{money(x.quantite * (1 + (x.pertePct || 0) / 100) * (x.coutUnitaire || 0))}</td>
                <td><input value={x.notes ?? ""} onChange={(e) => majC(i, { notes: e.target.value })} /></td>
                <td><button className="btn lien" onClick={() => setN({ ...n, composants: n.composants.filter((_: any, j: number) => j !== i) })}>✕</button></td></tr>
            ))}
            <tr><td colSpan={7}><ArticlePicker vue="achat" label="" placeholder="+ Ajouter un composant (code, désignation)…"
              onChange={(a) => setN({ ...n, composants: [...n.composants, { articleId: a.id, code: a.code, designation: a.designation, quantite: 1, pertePct: 0, coutUnitaire: cout(a) }] })} /></td></tr>
          </tbody>
          <tfoot><tr><td colSpan={4}>Matières</td><td className="num">{money(cMat)}</td><td colSpan={2}></td></tr></tfoot>
        </table>
      </div>
      <div className="carte">
        <h2>Gamme opératoire <small className="aide">opérations, postes et temps</small> {postes?.length === 0 && <Link className="btn petit" to="/fabrication/postes">Créer un poste de travail</Link>}</h2>
        <table className="table edit">
          <thead><tr><th>Opération</th><th>Poste de travail</th><th style={{ width: 120 }}>Préparation (min)</th><th style={{ width: 120 }}>Temps (min)</th><th className="num">Coût</th><th>Instructions</th><th></th></tr></thead>
          <tbody>
            {n.operations.map((x: any, i: number) => {
              const p = poste(x.posteTravailId);
              return (
                <tr key={i}>
                  <td><input value={x.libelle} onChange={(e) => majO(i, { libelle: e.target.value })} placeholder="Découpe, assemblage, contrôle…" /></td>
                  <td><select value={x.posteTravailId ?? ""} onChange={(e) => majO(i, { posteTravailId: Number(e.target.value) || null })}><Options items={postes?.filter((q) => q.actif || q.id === x.posteTravailId)} vide="Choisir…" /></select></td>
                  <td><input type="number" step="any" value={x.tempsPreparationMin} onChange={(e) => majO(i, { tempsPreparationMin: e.target.value })} /></td>
                  <td><input type="number" step="any" value={x.tempsMin} onChange={(e) => majO(i, { tempsMin: e.target.value })} /></td>
                  <td className="num">{money(((Number(x.tempsPreparationMin) || 0) + (Number(x.tempsMin) || 0)) / 60 * (p ? p.coutHoraireMachine + p.coutHoraireMainOeuvre * p.nbOperateurs : 0))}</td>
                  <td><input value={x.instructions ?? ""} onChange={(e) => majO(i, { instructions: e.target.value })} /></td>
                  <td><button className="btn lien" onClick={() => setN({ ...n, operations: n.operations.filter((_: any, j: number) => j !== i) })}>✕</button></td>
                </tr>
              );
            })}
          </tbody>
          <tfoot><tr><td colSpan={4}><button className="btn petit" onClick={() => setN({ ...n, operations: [...n.operations, { libelle: "", posteTravailId: postes?.find((p) => p.actif)?.id ?? null, tempsPreparationMin: 0, tempsMin: 0 }] })}>+ Opération</button></td>
            <td className="num">{money(cTps)}</td><td colSpan={2}></td></tr></tfoot>
        </table>
      </div>
      <div className="kpis">
        <div className="kpi"><span>Matières</span><b>{money(cMat)}</b></div>
        <div className="kpi"><span>Temps (machines + main-d'œuvre)</span><b>{money(cTps)}</b></div>
        <div className="kpi"><span>Frais</span><b>{money(cFrais)}</b></div>
        <div className="kpi"><span>Coût prévu pour {n.quantite}</span><b>{money(total)}</b><small className="aide">{money(total / (Number(n.quantite) || 1))} / unité{coutServeur && ` · enregistré ${money(coutServeur.unitaire)}`}</small></div>
      </div>
    </>
  );
}

// ====================================================================== Postes de travail
export function PostesTravail() {
  const { data, error, reload } = useLoad<any[]>("/fabrication/postes");
  const [p, setP] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  return (
    <>
      <PageHeader titre="Postes de travail"><button className="btn primaire d-creer" onClick={() => setP({ code: "", libelle: "", coutHoraireMachine: 0, coutHoraireMainOeuvre: 0, nbOperateurs: 1, capaciteHeuresJour: 8, actif: true, notes: "" })}>+ Poste</button></PageHeader>
      <Info>Un poste (machine, ligne, atelier) valorise le temps des opérations : coût horaire machine + coût horaire main-d'œuvre × nombre d'opérateurs.</Info>
      <Erreur msg={error ?? err} />
      <table className="table">
        <thead><tr><th>Code</th><th>Libellé</th><th className="num">Machine / h</th><th className="num">Main-d'œuvre / h</th><th className="num">Opérateurs</th><th className="num">Coût total / h</th><th className="num">Capacité / jour</th><th></th></tr></thead>
        <tbody>
          {data?.map((x) => (
            <tr key={x.id} className={`clic ${x.actif ? "" : "inactif"}`} onClick={() => setP(x)}>
              <td>{x.code}</td><td>{x.libelle}</td><td className="num">{money(x.coutHoraireMachine)}</td><td className="num">{money(x.coutHoraireMainOeuvre)}</td>
              <td className="num">{x.nbOperateurs}</td><td className="num"><b>{money(x.coutHoraireMachine + x.coutHoraireMainOeuvre * x.nbOperateurs)}</b></td>
              <td className="num">{x.capaciteHeuresJour} h</td><td>{!x.actif && <Badge statut="Annule" libelle="Inactif" />}</td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={8} className="vide">Aucun poste de travail.</td></tr>}
        </tbody>
      </table>
      {p && <PosteModal p={p} onClose={() => setP(null)} onDone={() => { setP(null); reload(); }} setErr={setErr} />}
    </>
  );
}

function PosteModal({ p, onClose, onDone, setErr }: { p: any; onClose: () => void; onDone: () => void; setErr: (m: string | null) => void }) {
  const [x, setX] = useState<any>(p);
  const [e, setE] = useState<string | null>(null);
  const b = bind(x, setX);
  return (
    <Modal titre={p.id ? `Poste ${p.code}` : "Nouveau poste de travail"} onClose={onClose}>
      <Erreur msg={e} />
      <div className="form-grille">
        <Field label="Code *"><input {...b.text("code")} /></Field>
        <Field label="Libellé *"><input {...b.text("libelle")} /></Field>
        <Field label="Coût horaire machine"><input {...b.num("coutHoraireMachine")} /></Field>
        <Field label="Coût horaire main-d'œuvre" aide="Par opérateur, charges comprises"><input {...b.num("coutHoraireMainOeuvre")} /></Field>
        <Field label="Nombre d'opérateurs"><input {...b.num("nbOperateurs")} /></Field>
        <Field label="Capacité (heures / jour)"><input {...b.num("capaciteHeuresJour")} /></Field>
        <div className="field checks"><span>État</span><label><input {...b.check("actif")} /> Actif</label></div>
        <Field label="Notes" large><input {...b.text("notes")} /></Field>
      </div>
      <div className="modal-actions">
        {p.id && <button className="btn danger d-supprimer" onClick={async () => { if (await action(() => api.del(`/fabrication/postes/${p.id}`).then(() => true), setE, `Supprimer le poste ${p.code} ?`)) onDone(); }}>Supprimer</button>}
        <span style={{ flex: 1 }} />
        <button className="btn" onClick={onClose}>Annuler</button>
        <button className="btn primaire" onClick={async () => {
          setErr(null);
          if (await action(() => (p.id ? api.put(`/fabrication/postes/${p.id}`, x) : api.post("/fabrication/postes", x)).then(() => true), setE)) onDone();
        }}>Enregistrer</button>
      </div>
    </Modal>
  );
}

/** Charge des postes : temps restant des ordres ouverts rapporté à la capacité journalière. */
export function ChargePostes() {
  const { data, error } = useLoad<any[]>("/fabrication/charge");
  const max = Math.max(1, ...(data ?? []).map((x) => x.jours));
  return (
    <>
      <PageHeader titre="Charge des postes de travail"><Link className="btn" to="/fabrication/ordres">← Ordres</Link></PageHeader>
      <Info>Temps prévu des opérations non terminées (ordres en brouillon, confirmés ou en cours), comparé à la capacité journalière de chaque poste.</Info>
      <Erreur msg={error} />
      <table className="table">
        <thead><tr><th>Poste</th><th className="num">Opérations</th><th className="num">Charge</th><th className="num">Capacité / jour</th><th className="num">Jours de travail</th><th style={{ width: "35%" }}></th></tr></thead>
        <tbody>
          {data?.map((x) => (
            <tr key={x.id}><td>{x.code} — {x.libelle}</td><td className="num">{x.operations}</td><td className="num">{x.heures} h</td><td className="num">{x.capaciteHeuresJour} h</td>
              <td className={`num ${x.jours > 5 ? "rouge" : ""}`}>{x.jours}</td>
              <td><div className="barre-charge"><div style={{ width: `${Math.min(100, x.jours / max * 100)}%` }} /></div></td></tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={6} className="vide">Aucun poste de travail actif.</td></tr>}
        </tbody>
      </table>
    </>
  );
}
