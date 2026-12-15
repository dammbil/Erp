import { useEffect, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import { date, qte, today } from "../format";
import { Badge, Erreur, Field, Info, Options, PageHeader, action, useListes, useLoad } from "../ui";
import ArticlePicker from "../components/ArticlePicker";
import { locale } from "../i18n";

export const STATUTS_DEMANDE: Record<string, [string, string]> = {
  Brouillon: ["Brouillon", "Brouillon"], Envoyee: ["Envoyée", "Valide"], Acceptee: ["Acceptée — à transférer", "Valide"],
  Refusee: ["Refusée", "Annule"], Transferee: ["Transférée", "Paye"], Annulee: ["Annulée", "Annule"],
};

/** Listes : mes demandes / à traiter (adressées à mes dépôts). */
export function DemandesTransfertList() {
  const [sp, setSp] = useSearchParams();
  const vue = sp.get("vue") ?? "mes";
  const { data, error } = useLoad<any[]>(`/demandes-transfert${qs({ vue })}`, [vue]);
  const aTraiter = vue === "a-traiter";
  return (
    <>
      <PageHeader titre="Demandes de transfert">
        <Link className="btn primaire d-creer" to="/stock/demandes/nouveau">+ Demande</Link>
      </PageHeader>
      <div className="onglets">
        <button className={vue === "mes" ? "actif" : ""} onClick={() => setSp({ vue: "mes" })}>Mes demandes</button>
        <button className={aTraiter ? "actif" : ""} onClick={() => setSp({ vue: "a-traiter" })}>À traiter (pour mes dépôts){data && aTraiter ? ` · ${data.filter((d) => d.statut === "Envoyee").length}` : ""}</button>
      </div>
      <Erreur msg={error} />
      <Info>{aTraiter ? "Demandes adressées à vos dépôts : acceptez (quantités accordées → bon de transfert) ou refusez avec un motif."
        : "Demandez à un autre dépôt de vous envoyer de la marchandise : brouillon → envoyée → acceptée (bon de transfert) → transférée à la validation du bon."}</Info>
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Demandeur</th><th>Dépôt sollicité</th><th className="num">Lignes</th><th>Statut</th><th>Bon de transfert</th><th>Par</th></tr></thead>
        <tbody>
          {data?.map((d) => (
            <tr key={d.id} className={d.statut === "Annulee" || d.statut === "Refusee" ? "inactif" : ""}>
              <td><Link to={`/stock/demandes/${d.id}`}>{d.numero}</Link></td><td>{date(d.date)}{d.dateSouhaitee && <small className="aide"> · souhaité {date(d.dateSouhaitee)}</small>}</td>
              <td>{d.demandeur_}</td><td>{d.source}</td><td className="num">{d.nbLignes}</td>
              <td><Badge statut={STATUTS_DEMANDE[d.statut]?.[1] ?? "Brouillon"} libelle={STATUTS_DEMANDE[d.statut]?.[0] ?? d.statut} /></td>
              <td>{d.bon ? <Link to={`/stock/bons/voir/${d.bonStockId}`}>{d.bon.numero}</Link> : ""}</td>
              <td><small>{d.demandeur}{d.valideur ? ` → ${d.valideur}` : ""}</small></td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={8} className="vide">Aucune demande.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

/** Saisie d'une demande (brouillon) ou consultation / décision. */
export function DemandeTransfert() {
  const { id } = useParams();
  const nav = useNavigate();
  const l = useListes();
  const nouveau = !id || id === "nouveau";
  const { data: tous } = useLoad<any[]>("/demandes-transfert/depots");
  const [d, setD] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);
  const charger = () => api.get(`/demandes-transfert/${id}`).then((x) => setD({ ...x, lignes: x.lignes.map((y: any) => ({ ...y, accordee: y.quantiteAccordee ?? Math.min(y.quantiteDemandee, Math.max(0, y.stockSource)) })) }));
  useEffect(() => {
    if (!nouveau) charger().catch((e) => setErr(e.message));
    else if (l) setD({ statut: "Brouillon", depotDemandeurId: l.depots[0]?.id ?? null, depotSourceId: null, date: today(), dateSouhaitee: null, notes: "", lignes: [], peutDemander: true });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id, l]);
  if (!d || !l) return <Erreur msg={err} />;
  const brouillon = d.statut === "Brouillon" && d.peutDemander;
  const decision = d.statut === "Envoyee" && d.peutDecider;
  const majL = (i: number, p: any) => setD({ ...d, lignes: d.lignes.map((x: any, j: number) => (j === i ? { ...x, ...p } : x)) });
  const saisie = () => ({ depotDemandeurId: d.depotDemandeurId, depotSourceId: d.depotSourceId, date: d.date, dateSouhaitee: d.dateSouhaitee, notes: d.notes,
    lignes: d.lignes.map((x: any) => ({ articleId: x.articleId, quantite: x.quantiteDemandee, commentaire: x.commentaire ?? null })) });
  async function enregistrer(envoyer: boolean) {
    const r = await action(() => (nouveau ? api.post("/demandes-transfert", saisie()) : api.put(`/demandes-transfert/${d.id}`, saisie())), setErr);
    if (!r) return;
    if (envoyer && !await action(() => api.post(`/demandes-transfert/${r.id}/envoyer`), setErr, "Envoyer la demande au dépôt sollicité ? Elle ne sera plus modifiable.")) {
      nav(`/stock/demandes/${r.id}`); return;
    }
    nav(`/stock/demandes/${r.id}`);
    if (!nouveau) charger();
  }
  return (
    <>
      <PageHeader titre={nouveau ? "Nouvelle demande de transfert" : `Demande ${d.numero}`}>
        <Link className="btn" to="/stock/demandes">← Liste</Link>
        {brouillon && <>
          <button className="btn" onClick={() => enregistrer(false)}>Enregistrer le brouillon</button>
          <button className="btn primaire" onClick={() => enregistrer(true)}>Envoyer la demande</button>
        </>}
        {!nouveau && (d.statut === "Brouillon" || d.statut === "Envoyee") && d.peutDemander && <button className="btn danger" onClick={async () => {
          if (await action(() => api.post(`/demandes-transfert/${d.id}/annuler`), setErr, "Annuler la demande ?")) charger();
        }}>Annuler la demande</button>}
        {decision && <>
          <button className="btn danger" onClick={async () => {
            const motif = window.prompt("Motif du refus :");
            if (!motif) return;
            if (await action(() => api.post(`/demandes-transfert/${d.id}/refuser`, { motif }), setErr)) charger();
          }}>Refuser</button>
          <button className="btn" onClick={() => accepter(false)}>Accepter (bon en brouillon)</button>
          <button className="btn primaire" onClick={() => accepter(true)}>Accepter et transférer</button>
        </>}
      </PageHeader>
      <Erreur msg={err} />
      {info && <div className="alerte avertissement">{info}</div>}
      {!nouveau && <div className="carte"><dl className="infos">
        <dt>Statut</dt><dd><Badge statut={STATUTS_DEMANDE[d.statut]?.[1]} libelle={STATUTS_DEMANDE[d.statut]?.[0]} /></dd>
        <dt>Demandé par</dt><dd>{d.demandeur}{d.envoyeeLe && ` · envoyée le ${new Date(d.envoyeeLe).toLocaleString(locale)}`}</dd>
        {d.valideur && <><dt>Décision</dt><dd>{d.valideur} · {d.decideeLe && new Date(d.decideeLe).toLocaleString(locale)}</dd></>}
        {d.motifRefus && <><dt>Motif du refus</dt><dd>{d.motifRefus}</dd></>}
        {d.bon && <><dt>Bon de transfert</dt><dd><Link to={`/stock/bons/voir/${d.bon.id}`}>{d.bon.numero}</Link> ({d.bon.statut === "Valide" ? "validé" : "brouillon : à compléter et valider"})</dd></>}
      </dl></div>}
      <div className="carte form-grille">
        <Field label="Mon dépôt (destination) *">{brouillon
          ? <select value={d.depotDemandeurId ?? ""} onChange={(e) => setD({ ...d, depotDemandeurId: Number(e.target.value) })}><Options items={l.depots} vide={false} /></select>
          : <b>{d.depotDemandeur}</b>}</Field>
        <Field label="Dépôt sollicité (source) *">{brouillon
          ? <select value={d.depotSourceId ?? ""} onChange={(e) => setD({ ...d, depotSourceId: Number(e.target.value) || null })}>
              <Options items={(tous ?? []).filter((x) => x.id !== d.depotDemandeurId)} label={(x: any) => `${x.code} — ${x.libelle}`} vide="Choisir…" /></select>
          : <b>{d.depotSource}</b>}</Field>
        <Field label="Date">{brouillon ? <input type="date" value={d.date} onChange={(e) => setD({ ...d, date: e.target.value })} /> : date(d.date)}</Field>
        <Field label="Souhaité pour le">{brouillon ? <input type="date" value={d.dateSouhaitee ?? ""} onChange={(e) => setD({ ...d, dateSouhaitee: e.target.value || null })} /> : date(d.dateSouhaitee)}</Field>
        <Field label="Notes" large>{brouillon ? <input value={d.notes ?? ""} onChange={(e) => setD({ ...d, notes: e.target.value })} /> : d.notes}</Field>
      </div>
      <div className="carte">
        <table className="table edit">
          <thead><tr><th>Article</th><th style={{ width: 110 }}>Demandé</th>{!nouveau && <><th className="num">Stock sollicité</th><th className="num">Stock demandeur</th></>}
            {(decision || d.lignes.some((x: any) => x.quantiteAccordee != null)) && <th style={{ width: 110 }}>Accordé</th>}<th>Commentaire</th><th></th></tr></thead>
          <tbody>
            {d.lignes.map((x: any, i: number) => (
              <tr key={i}>
                <td><b>{x.code}</b> {x.designation}</td>
                <td>{brouillon ? <input type="number" step="any" value={x.quantiteDemandee} onChange={(e) => majL(i, { quantiteDemandee: Number(e.target.value) })} /> : qte(x.quantiteDemandee)}</td>
                {!nouveau && <><td className="num">{x.stockSource != null ? qte(x.stockSource) : ""}</td><td className="num">{x.stockDemandeur != null ? qte(x.stockDemandeur) : ""}</td></>}
                {decision ? <td><input type="number" step="any" min={0} value={x.accordee} onChange={(e) => majL(i, { accordee: Number(e.target.value) })} /></td>
                  : d.lignes.some((y: any) => y.quantiteAccordee != null) && <td className="num">{x.quantiteAccordee != null ? qte(x.quantiteAccordee) : ""}</td>}
                <td>{brouillon ? <input value={x.commentaire ?? ""} onChange={(e) => majL(i, { commentaire: e.target.value })} /> : x.commentaire}</td>
                <td>{brouillon && <button className="btn lien" onClick={() => setD({ ...d, lignes: d.lignes.filter((_: any, j: number) => j !== i) })}>✕</button>}</td>
              </tr>
            ))}
            {brouillon && <tr className="ajout"><td colSpan={7}>
              <ArticlePicker vue="achat" stockable label="" placeholder="+ Ajouter un article…" onChange={(a) => {
                if (d.lignes.some((x: any) => x.articleId === a.id)) return;
                setD((y: any) => ({ ...y, lignes: [...y.lignes, { articleId: a.id, code: a.code, designation: a.designation, quantiteDemandee: 1, commentaire: "" }] }));
              }} />
            </td></tr>}
            {d.lignes.length === 0 && !brouillon && <tr><td colSpan={7} className="vide">Aucune ligne.</td></tr>}
          </tbody>
        </table>
      </div>
    </>
  );

  async function accepter(transferer: boolean) {
    const r = await action(() => api.post(`/demandes-transfert/${d.id}/accepter`, {
      lignes: d.lignes.map((x: any) => ({ ligneId: x.id, quantite: x.accordee })), validerTransfert: transferer,
    }), setErr, transferer ? "Accepter et transférer maintenant ? Le stock passe de votre dépôt au dépôt demandeur." : "Accepter ? Un bon de transfert en brouillon sera créé.");
    if (r) { setInfo(r.message ?? null); charger(); }
  }
}
