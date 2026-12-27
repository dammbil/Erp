import BarreFiltres, { ChampFiltre, parametres, useFiltres } from "../components/BarreFiltres";
import { BoutonMessage } from "../components/EnvoiMessage";
import { useModulePage } from "../App";
import { locale } from "../i18n";
import { useEffect, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import ArticlePicker from "../components/ArticlePicker";
import TierPicker from "../components/TierPicker";
import { TYPES_MVT, date, money, qte, r3, today } from "../format";
import { Badge, Erreur, Field, Info, Options, PageHeader, action, bind, useListes, useLoad } from "../ui";
import { ChoixTracabilite } from "./Stock";

export const SLUG_BON: Record<string, string> = { transferts: "Transfert", livraisons: "Livraison", retours: "RetourClient", corrections: "Correction",
  "location-sorties": "LocationSortie", "location-retours": "LocationRetour" };
export const BON_SLUG: Record<string, string> = { Transfert: "transferts", Livraison: "livraisons", RetourClient: "retours", Correction: "corrections",
  LocationSortie: "location-sorties", LocationRetour: "location-retours" };
export const TYPES_BON: Record<string, string> = { Transfert: "Bon de transfert", Livraison: "Bon de livraison", RetourClient: "Bon de retour client", Correction: "Correction de stock",
  LocationSortie: "Bon de location", LocationRetour: "Bon de retour de location" };
const TITRES_LISTE: Record<string, string> = { Transfert: "Bons de transfert", Livraison: "Bons de livraison", RetourClient: "Bons de retour client", Correction: "Corrections de stock",
  LocationSortie: "Bons de location (sorties)", LocationRetour: "Retours de location" };
const estLocation = (t: string) => t === "LocationSortie" || t === "LocationRetour";
const moduleBon = (t: string) => (t === "Livraison" || t === "RetourClient" ? "livraisons" : estLocation(t) ? "location" : "stock");
export const STATUTS_BON: Record<string, string> = { Brouillon: "Brouillon", Valide: "Validé", Facture: "Facturé", Annule: "Annulé" };

const EXPLICATION: Record<string, string> = {
  Transfert: "Le stock quitte le dépôt (ou la zone) source et entre dans la destination à la validation, avec les mêmes lots, n° de série et coûts.",
  Livraison: "La validation sort le stock du dépôt (FEFO/FIFO ou lot/série choisis). Les bons validés se facturent ensuite, seuls ou regroupés ; la facture ne touche plus au stock.",
  RetourClient: "La validation réintègre la marchandise retournée dans le dépôt. Établissez l'avoir correspondant depuis la facture.",
  Correction: "Ajout ou diminution manuelle du stock. Le motif est obligatoire ; le stock n'est modifié qu'à la validation.",
  LocationSortie: "Créé depuis un contrat de location. À la validation, le matériel passe du dépôt de location au dépôt « chez les clients » (il reste valorisé) ; les articles cochés « non récupérable » sont sortis définitivement et facturés une fois. La date du bon est le début de la location facturée.",
  LocationRetour: "Créé depuis un contrat de location. À la validation, le matériel revient du dépôt « chez les clients » au dépôt de location. La date du bon est la fin de la location facturée.",
};

export function BonsStockList() {
  const { slug = "livraisons" } = useParams();
  const type = SLUG_BON[slug];
  const nav = useNavigate();
  const l = useListes();
  const [f, setF] = useFiltres();
  const [sel, setSel] = useState<number[]>([]);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => setSel([]), [slug, f]);
  const { data } = useLoad<any[]>(`/bons-stock${qs({ ...parametres(f), type })}`, [slug]);
  const avecTiers = type === "Livraison" || type === "RetourClient" || estLocation(type);
  const bl = type === "Livraison";
  const champs: ChampFiltre[] = [
    { type: "texte", cle: "numero", label: "N° de bon" },
    ...(avecTiers ? [{ type: "tiers", cle: "tierId", label: "Client", tiers: "client" } as ChampFiltre] : []),
    { type: "dates", du: "du", au: "au", label: "Date" },
    { type: "select", cle: "statut", label: "Statut", tous: "Tous statuts", options: Object.entries(STATUTS_BON).filter(([k]) => bl || k !== "Facture") as [string, string][] },
    { type: "select", cle: "depotId", label: "Dépôt", tous: "Tous mes dépôts", options: (l?.depots ?? []).map((d: any) => [String(d.id), d.libelle] as [string, string]) },
    { type: "texte", cle: "q", label: "Recherche", placeholder: "Référence, client, motif…", large: true },
    ...(bl ? [{ type: "case", cle: "nonFactures", label: "Non facturés" } as ChampFiltre] : []),
  ];
  const selection = data?.filter((x) => sel.includes(x.id)) ?? [];

  async function facturer() {
    if (new Set(selection.map((x) => x.tierId)).size > 1) return setErr("Sélectionnez des bons d'un même client.");
    const r = await action(() => api.post("/bons-stock/facturer", { ids: sel }), setErr, `Créer une facture (brouillon) regroupant ${sel.length} bon(s) ?`);
    if (r) nav(`/documents/modifier/${r.id}`);
  }

  return (
    <>
      <PageHeader titre={TITRES_LISTE[type]}>
        {bl && sel.length > 0 && <button className="btn primaire dm-factures-creer" onClick={facturer}>Facturer la sélection ({sel.length})</button>}
        {!estLocation(type) ? <Link className="btn primaire d-creer" to={`/stock/bons/${slug}/nouveau`}>+ Nouveau</Link>
          : <Link className="btn primaire" to="/locations">Contrats de location</Link>}
      </PageHeader>
      <Info>{EXPLICATION[type]}</Info>
      <Erreur msg={err} />
      <BarreFiltres champs={champs} f={f} setF={setF} />
      <table className="table">
        <thead><tr>{bl && <th></th>}<th>N°</th><th>Date</th><th>Statut</th><th>{type === "Transfert" ? "Source → destination" : "Dépôt"}</th>
          {(bl || type === "RetourClient" || estLocation(type)) && <th>Client</th>}{type === "Correction" && <th>Motif</th>}<th>Réf.</th><th className="num">Lignes</th>
          {bl && <th className="num">Montant HT</th>}{bl && <th>Facture</th>}</tr></thead>
        <tbody>
          {data?.map((x) => (
            <tr key={x.id}>
              {bl && <td>{x.statut === "Valide" && !x.factureId && <input type="checkbox" checked={sel.includes(x.id)} onChange={(e) => setSel(e.target.checked ? [...sel, x.id] : sel.filter((i) => i !== x.id))} />}</td>}
              <td><Link to={`/stock/bons/voir/${x.id}`}>{x.numero ?? `Brouillon #${x.id}`}</Link></td><td>{date(x.date)}</td>
              <td><Badge statut={x.statut} libelle={STATUTS_BON[x.statut]} /></td>
              <td>{x.depot}{x.depotCible && ` → ${x.depotCible}`}</td>
              {(bl || type === "RetourClient" || estLocation(type)) && <td>{x.tier}</td>}{type === "Correction" && <td>{x.motif}</td>}
              <td>{x.reference}</td><td className="num">{x.nbLignes}</td>
              {bl && <td className="num">{money(x.montantHt)}</td>}
              {bl && <td>{x.factureId && <Link to={`/documents/voir/${x.factureId}`}>{x.facture ?? "brouillon"}</Link>}</td>}
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={10} className="vide">Aucun bon.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

const ligneVide = () => ({ articleId: null, article: null, codeArticle: "", designation: "", unite: "", quantite: 1, sens: 1, zoneId: null, lotId: null,
  numeroLot: "", dateExpiration: null, numerosSerie: "", coutUnitaire: null, prixUnitaireHt: 0, remisePct: 0, tauxTvaId: null, motif: "" });

export function BonStockForm() {
  const { slug, id } = useParams();
  const nav = useNavigate();
  const l = useListes();
  const [sp] = useSearchParams();
  const [bon, setBon] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  useModulePage(bon ? moduleBon(bon.type) : null);

  useEffect(() => {
    if (!l) return;
    if (id) api.get(`/bons-stock/${id}`).then((x) => setBon({ ...x, tierLabel: x.tier ? `${x.tier.code} — ${x.tier.nom}` : "",
      lignes: x.lignes.map((y: any) => ({ ...y, article: y.articleId ? { id: y.articleId, code: y.codeArticle, designation: y.designation, suivi: y.suivi ?? "Aucun" } : null,
        numeroLot: y.numeroLot ?? "", numerosSerie: y.numerosSerie ?? "", motif: y.motif ?? "" })) }));
    else setBon({ type: SLUG_BON[slug ?? "livraisons"], date: today(), depotId: Number(sp.get("depotId")) || l.depots[0]?.id || null, zoneId: null,
      depotCibleId: null, zoneCibleId: null, tierId: null, adresseLivraison: "", motif: "", stockInitial: false, reference: "", notes: "", lignes: [ligneVide()] });
  }, [l, id, slug]);
  if (!l || !bon) return <p>Chargement…</p>;

  const type = bon.type;
  const b = bind(bon, setBon);
  const zones = (d: number | null) => l.depots.find((x: any) => x.id === d)?.zones ?? [];
  const avecPrix = type === "Livraison" || type === "RetourClient";
  const location = estLocation(type);
  const depotTrace = type === "LocationRetour" ? l.parametres?.locationDepotClientsId : bon.depotId;
  // Livraison / retour client : chaque ligne peut sortir (rentrer) d'un dépôt différent parmi ceux accessibles
  const multiDepots = type === "Livraison" || type === "RetourClient";
  const depotLigne = (x: any) => (multiDepots && x.depotId) || bon.depotId;
  const traceLigne = (x: any) => (multiDepots ? depotLigne(x) : depotTrace);
  const entrante = (x: any) => type === "RetourClient" || (type === "Correction" && x.sens > 0);
  const prixLigne = (x: any) => avecPrix || (type === "LocationSortie" && x.nonRecuperable);
  const majLigne = (i: number, v: any) => setBon((o: any) => ({ ...o, lignes: o.lignes.map((x: any, j: number) => (j === i ? { ...x, ...v } : x)) }));
  const motifs = (l.motifs ?? []).map((m: any) => ({ ...m, id: m.libelle }));

  async function choisirArticle(i: number, a: any) {
    const base = { articleId: a.id, article: a, codeArticle: a.code, designation: a.designation, unite: a.unite?.code ?? a.unite ?? "", tauxTvaId: a.tauxTvaId,
      lotId: null, numeroLot: "", numerosSerie: "" };
    if ((avecPrix || type === "LocationSortie") && bon.tierId) {
      const t = await api.get(`/tarif${qs({ articleId: a.id, tierId: bon.tierId, quantite: bon.lignes[i].quantite, date: bon.date })}`);
      majLigne(i, { ...base, prixUnitaireHt: t.prixHt, remisePct: t.remisePct, tauxTvaId: t.tauxTvaId });
    } else majLigne(i, { ...base, prixUnitaireHt: a.prixVenteHt ?? 0 });
  }

  async function enregistrer(valider = false) {
    const saisie = { ...bon, lignes: bon.lignes.filter((x: any) => x.articleId || x.designation?.trim())
      .map((x: any) => ({ ...x, lotId: entrante(x) && x.numeroLot ? null : x.lotId })) };
    const r = await action(() => (bon.id ? api.put(`/bons-stock/${bon.id}`, saisie) : api.post("/bons-stock", saisie)), setErr);
    if (!r) return;
    if (valider) {
      const v = await action(() => api.post(`/bons-stock/${r.id}/valider`), setErr, "Valider le bon ? Le stock sera mouvementé et le bon ne sera plus modifiable.");
      if (!v) { if (!bon.id) nav(`/stock/bons/modifier/${r.id}`, { replace: true }); return; }
    }
    nav(`/stock/bons/voir/${r.id}`);
  }

  const totalHt = bon.lignes.reduce((s: number, x: any) => s + r3(x.quantite * x.prixUnitaireHt * (1 - x.remisePct / 100)), 0);

  return (
    <>
      <PageHeader titre={`${bon.id ? "Modifier" : "Nouveau"} — ${TYPES_BON[type]}`}>
        <Link className="btn" to={`/stock/bons/${BON_SLUG[type]}`}>← Liste</Link>
      </PageHeader>
      <Info>{EXPLICATION[type]}</Info>
      <Erreur msg={err} />
      <div className="carte form-grille">
        <Field label="Date"><input {...b.date("date")} /></Field>
        <Field label={type === "Transfert" ? "Dépôt source *" : multiDepots ? "Dépôt principal *" : "Dépôt *"} aide={multiDepots ? "Chaque ligne peut venir d'un autre dépôt (colonne Dépôt)" : undefined}>
          <select value={bon.depotId ?? ""} onChange={(e) => setBon({ ...bon, depotId: Number(e.target.value), zoneId: null })}><Options items={l.depots} vide={false} /></select>
        </Field>
        <Field label={type === "Transfert" ? "Zone source" : "Zone"}><select {...b.select("zoneId")}><Options items={zones(bon.depotId)} label={(z) => `${z.code} — ${z.libelle}`} vide="(sans zone / toutes)" /></select></Field>
        {type === "Transfert" && <>
          <Field label="Dépôt destination *"><select value={bon.depotCibleId ?? ""} onChange={(e) => setBon({ ...bon, depotCibleId: Number(e.target.value) || null, zoneCibleId: null })}><Options items={l.depots} vide="Choisir…" /></select></Field>
          <Field label="Zone destination"><select {...b.select("zoneCibleId")}><Options items={zones(bon.depotCibleId)} label={(z) => `${z.code} — ${z.libelle}`} vide="(sans zone)" /></select></Field>
        </>}
        {avecPrix && <>
          <Field label="Client *" large><TierPicker value={bon.tierId} label={bon.tierLabel} onChange={(t) => setBon({ ...bon, tierId: t.id, tierLabel: `${t.code} — ${t.raisonSociale}` })} /></Field>
          {type === "Livraison" && <Field label="Adresse de livraison" large aide="Vide = adresse du client"><input {...b.text("adresseLivraison")} /></Field>}
        </>}
        {location && <>
          <Field label="Contrat">{bon.contratLocationId ? <Link to={`/locations/${bon.contratLocationId}`}>{bon.contrat ?? `#${bon.contratLocationId}`}</Link> : "—"}</Field>
          <Field label="Client">{bon.tier?.nom ?? ""}</Field>
          {type === "LocationSortie" && <Field label="Adresse du chantier / de livraison" large><input {...b.text("adresseLivraison")} /></Field>}
        </>}
        {type === "Correction" && <>
          <Field label="Motif *"><select {...b.select("motif", false)}><Options items={motifs} vide="Choisir…" /></select></Field>
          <div className="field checks"><span>Nature</span><label><input {...b.check("stockInitial")} /> Stock initial (reprise) : les ajouts recalculent le coût moyen</label></div>
        </>}
        <Field label="Référence"><input {...b.text("reference")} /></Field>
        <Field label="Notes" large><textarea rows={2} {...b.text("notes")} /></Field>
      </div>

      <table className="table lignes-saisie">
        <thead><tr><th style={{ width: 220 }}>Article</th><th>Désignation / traçabilité</th>{type === "Correction" && <th>Sens</th>}{type === "LocationSortie" && <th title="Consommable / accessoire cédé : sorti définitivement et facturé">Non récup.</th>}<th style={{ width: 90 }}>Qté</th>
          {multiDepots && <th>Dépôt</th>}<th>Zone</th>{type !== "Transfert" && type !== "Livraison" && <th style={{ width: 110 }}>Coût unit.</th>}
          {(avecPrix || type === "LocationSortie") && <><th style={{ width: 110 }}>PU HT</th><th style={{ width: 70 }}>Rem.%</th><th>TVA</th></>}
          {type === "Correction" && <th>Motif ligne</th>}<th></th></tr></thead>
        <tbody>
          {bon.lignes.map((x: any, i: number) => (
            <tr key={i}>
              <td><ArticlePicker label={x.codeArticle ?? ""} stockable={type !== "Livraison" && !(type === "LocationSortie" && x.nonRecuperable)} depotId={traceLigne(x)} onChange={(a) => choisirArticle(i, a)} /></td>
              <td>
                <textarea rows={1} value={x.designation} onChange={(e) => majLigne(i, { designation: e.target.value })} />
                {x.article && x.article.suivi !== "Aucun" && (entrante(x)
                  ? (x.article.suivi === "Serie"
                    ? <textarea rows={2} placeholder="N° de série (un par ligne ou séparés par des virgules)" value={x.numerosSerie}
                        onChange={(e) => majLigne(i, { numerosSerie: e.target.value, quantite: e.target.value.split(/[\s,;]+/).filter(Boolean).length || x.quantite })} />
                    : <div className="ligne-mini">
                        <input placeholder={x.lotId ? `Lot d'origine #${x.lotId}` : "N° de lot (nouveau ou existant)"} value={x.numeroLot} onChange={(e) => majLigne(i, { numeroLot: e.target.value })} />
                        <input type="date" value={x.dateExpiration ?? ""} onChange={(e) => majLigne(i, { dateExpiration: e.target.value || null })} />
                      </div>)
                  : <ChoixTracabilite key={traceLigne(x)} article={x.article} depotId={traceLigne(x)} value={x}
                      onChange={(v) => majLigne(i, x.article.suivi === "Serie" ? { numerosSerie: v.numerosSerie, quantite: v.quantite || x.quantite } : { lotId: v.lotId })} />)}
              </td>
              {type === "LocationSortie" && <td><input type="checkbox" checked={!!x.nonRecuperable} onChange={(e) => majLigne(i, { nonRecuperable: e.target.checked, ligneContratId: null })} /></td>}
              {type === "Correction" && <td>
                <select value={x.sens} onChange={(e) => majLigne(i, { sens: Number(e.target.value), lotId: null, numeroLot: "", numerosSerie: "" })}>
                  <option value={1}>+ Ajout</option><option value={-1}>− Diminution</option>
                </select>
              </td>}
              <td><input type="number" step="any" min={0} value={x.quantite} onChange={(e) => majLigne(i, { quantite: Number(e.target.value) })} /></td>
              {multiDepots && <td><select value={x.depotId && x.depotId !== bon.depotId ? x.depotId : ""}
                onChange={(e) => majLigne(i, { depotId: e.target.value ? Number(e.target.value) : null, zoneId: null, lotId: null, numerosSerie: entrante(x) ? x.numerosSerie : "" })}>
                <option value="">{l.depots.find((d: any) => d.id === bon.depotId)?.code ?? "(dépôt du bon)"}</option>
                {l.depots.filter((d: any) => d.id !== bon.depotId).map((d: any) => <option key={d.id} value={d.id}>{d.code}</option>)}
              </select></td>}
              <td><select value={x.zoneId ?? ""} onChange={(e) => majLigne(i, { zoneId: e.target.value ? Number(e.target.value) : null })}><Options items={zones(depotLigne(x))} label="code" vide="—" /></select></td>
              {type !== "Transfert" && type !== "Livraison" && <td>{entrante(x)
                ? <input type="number" step="any" placeholder="coût actuel" value={x.coutUnitaire ?? ""} onChange={(e) => majLigne(i, { coutUnitaire: e.target.value === "" ? null : Number(e.target.value) })} />
                : <small className="aide">coût du stock</small>}</td>}
              {type === "LocationSortie" && !x.nonRecuperable && <td colSpan={3}><small className="aide">tarif du contrat</small></td>}
              {prixLigne(x) && <>
                <td><input type="number" step="any" value={x.prixUnitaireHt} onChange={(e) => majLigne(i, { prixUnitaireHt: Number(e.target.value) })} /></td>
                <td><input type="number" step="any" value={x.remisePct} onChange={(e) => majLigne(i, { remisePct: Number(e.target.value) })} /></td>
                <td><select value={x.tauxTvaId ?? ""} onChange={(e) => majLigne(i, { tauxTvaId: e.target.value ? Number(e.target.value) : null })}><Options items={l.tva} label={(t) => `${t.taux} %`} vide="0 %" /></select></td>
              </>}
              {type === "Correction" && <td><select value={x.motif} onChange={(e) => majLigne(i, { motif: e.target.value })}><Options items={motifs} vide="(motif du bon)" /></select></td>}
              <td><button className="btn petit" onClick={() => setBon({ ...bon, lignes: bon.lignes.filter((_: any, j: number) => j !== i) })}>✕</button></td>
            </tr>
          ))}
        </tbody>
        {avecPrix && <tfoot><tr><td colSpan={(type === "Livraison" ? 6 : 7) + (multiDepots ? 1 : 0)}>Total HT indicatif</td><td className="num" colSpan={3}>{money(totalHt)}</td></tr></tfoot>}
      </table>
      <div className="actions">
        <button className="btn" onClick={() => setBon({ ...bon, lignes: [...bon.lignes, ligneVide()] })}>+ Ligne</button>
        <span style={{ flex: 1 }} />
        <button className="btn" onClick={() => enregistrer(false)}>Enregistrer le brouillon</button>
        <button className="btn primaire" onClick={() => enregistrer(true)}>Enregistrer et valider</button>
      </div>
    </>
  );
}

export function BonStockView() {
  const { id } = useParams();
  const nav = useNavigate();
  const [err, setErr] = useState<string | null>(null);
  const { data: x, reload } = useLoad(`/bons-stock/${id}`, [id]);
  useModulePage(x ? moduleBon(x.type) : null);
  if (!x) return <p>Chargement…</p>;
  const slug = BON_SLUG[x.type];
  const multi = x.lignes.some((y: any) => y.depotId && y.depotId !== x.depotId);

  const go = async (url: string, conf: string, body: any = undefined, redirect?: (r: any) => string) => {
    const r = await action(() => api.post(url, body), setErr, conf);
    if (r && redirect) nav(redirect(r)); else if (r) reload();
  };
  const annuler = () => {
    const motif = window.prompt("Motif de l'annulation (les mouvements de stock seront contre-passés) :");
    if (motif !== null) go(`/bons-stock/${x.id}/annuler`, "", { motif });
  };

  return (
    <>
      <PageHeader titre={<>{TYPES_BON[x.type]} {x.numero ?? `(brouillon #${x.id})`} <Badge statut={x.statut} libelle={STATUTS_BON[x.statut]} /></>}>
        <Link className="btn" to={`/stock/bons/${slug}`}>← Liste</Link>
        <a className="btn" href={`/impression/bon-stock/${x.id}`} target="_blank">Imprimer</a>
        {x.type === "Livraison" && x.tierId && x.statut !== "Annule" && <BoutonMessage objet="BonLivraison" tierId={x.tierId} sourceType="BonStock" sourceId={x.id} />}
        {x.statut === "Brouillon" && <>
          <Link className="btn d-modifier" to={`/stock/bons/modifier/${x.id}`}>Modifier</Link>
          <button className="btn danger d-supprimer" onClick={async () => { if (await action(() => api.del(`/bons-stock/${x.id}`).then(() => true), setErr, "Supprimer ce brouillon ?")) nav(`/stock/bons/${slug}`); }}>Supprimer</button>
          <button className="btn primaire d-modifier" onClick={() => go(`/bons-stock/${x.id}/valider`, "Valider le bon ? Le stock sera mouvementé et le bon ne sera plus modifiable.")}>Valider</button>
        </>}
        {x.statut === "Valide" && x.type === "Livraison" && !x.factureId &&
          <button className="btn primaire dm-factures-creer" onClick={() => go("/bons-stock/facturer", "Créer une facture (brouillon) à partir de ce bon ?", { ids: [x.id] }, (r) => `/documents/modifier/${r.id}`)}>Facturer</button>}
        {x.type === "Livraison" && ["Valide", "Facture"].includes(x.statut) &&
          <button className="btn d-creer" onClick={() => go(`/bons-stock/${x.id}/retour`, "Créer un bon de retour (brouillon) reprenant ce bon ?", undefined, (r) => `/stock/bons/modifier/${r.id}`)}>Retour client</button>}
        {x.type === "Correction" && x.statut === "Valide" && (
          <button className="btn d-modifier" onClick={() => go(`/bons-stock/${x.id}/rouvrir`,
            "Modifier cette correction ? Elle sera annulée (le stock revient à son état d'avant) et une copie en brouillon s'ouvrira, à modifier puis revalider.",
            undefined, (r) => `/stock/bons/modifier/${r.id}`)}>Modifier</button>
        )}
        {x.type === "Correction" && ["Valide", "Annule"].includes(x.statut) && (
          <button className="btn danger d-supprimer" onClick={async () => {
            if (await action(() => api.del(`/bons-stock/${x.id}/correction`).then(() => true), setErr,
              x.statut === "Valide" ? "Supprimer cette correction ? Le stock revient à son état d'avant la correction, puis la correction et ses mouvements sont supprimés."
                : "Supprimer cette correction annulée et ses mouvements ?")) nav(`/stock/bons/${slug}`);
          }}>Supprimer</button>
        )}
        {["Livraison", "RetourClient"].includes(x.type) && ["Valide", "Annule"].includes(x.statut) && !x.factureId && (
          <button className="btn danger d-supprimer" onClick={async () => {
            const quoi = x.type === "Livraison" ? "ce bon de livraison" : "ce bon de retour";
            if (await action(() => api.del(`/bons-stock/${x.id}/correction`).then(() => true), setErr,
              x.statut === "Valide" ? `Supprimer ${quoi} ? Le stock revient à son état d'avant (${x.type === "Livraison" ? "la marchandise rentre au dépôt, le reliquat de la commande client revient" : "la marchandise ressort du dépôt"}), puis le bon et ses mouvements sont supprimés.`
                : `Supprimer ${quoi} annulé et ses mouvements ?`)) nav(`/stock/bons/${slug}`);
          }}>Supprimer</button>
        )}
        {x.statut === "Valide" && !x.factureId && <button className="btn danger d-modifier" onClick={annuler}>Annuler le bon</button>}
      </PageHeader>
      <Erreur msg={err} />
      <div className="grille2">
        <div className="carte">
          <h2>{x.type === "Transfert" ? "Mouvement" : x.tier ? "Client" : "Dépôt"}</h2>
          {x.tier && <p><Link to={`/tiers/${x.tier.id}`}><b>{x.tier.nom}</b></Link><br />{x.adresseLivraison ?? x.tier.adresse}<br />{x.tier.matriculeFiscal}</p>}
          <p>Dépôt{multi ? " principal" : ""} : <b>{x.depot}</b>{x.zone && ` / ${x.zone}`}{x.depotCible && <> → <b>{x.depotCible}</b>{x.zoneCible && ` / ${x.zoneCible}`}</>}</p>
          {x.motif && <p>Motif : <b>{x.motif}</b>{x.stockInitial && " (stock initial)"}</p>}
        </div>
        <div className="carte">
          <h2>Informations</h2>
          <table><tbody>
            <tr><td>Date</td><td>{date(x.date)}</td></tr>
            {x.reference && <tr><td>Référence</td><td>{x.reference}</td></tr>}
            {x.contratLocationId && <tr><td>Contrat de location</td><td><Link to={`/locations/${x.contratLocationId}`}>{x.contrat ?? `#${x.contratLocationId}`}</Link></td></tr>}
            {x.origine && <tr><td>Devis</td><td><Link to={`/documents/voir/${x.documentOrigineId}`}>{x.origine}</Link></td></tr>}
            {x.bonOrigineId && <tr><td>Bon d'origine</td><td><Link to={`/stock/bons/voir/${x.bonOrigineId}`}>#{x.bonOrigineId}</Link></td></tr>}
            {x.factureId && <tr><td>Facture</td><td><Link to={`/documents/voir/${x.factureId}`}>{x.facture ?? "brouillon"}</Link></td></tr>}
            <tr><td>Créé par</td><td>{x.creePar}</td></tr>
            {x.validePar && <tr><td>Validé par</td><td>{x.validePar} le {new Date(x.valideLe).toLocaleString(locale)}</td></tr>}
          </tbody></table>
          {x.notes && <p className="pre">{x.notes}</p>}
        </div>
      </div>
      <table className="table">
        <thead><tr><th>Code</th><th>Désignation</th><th>Lot / séries</th>{x.type === "Correction" && <th>Sens</th>}{x.type === "LocationSortie" && <th>Nature</th>}<th className="num">Qté</th>{multi && <th>Dépôt</th>}<th>Zone</th>
          <th className="num">Coût unit.</th>{x.type === "Livraison" && <><th className="num">PU HT</th><th className="num">Rem.</th></>}{x.type === "Correction" && <th>Motif</th>}</tr></thead>
        <tbody>
          {x.lignes.map((y: any) => (
            <tr key={y.id}>
              <td>{y.articleId ? <Link to={`/articles/${y.articleId}`}>{y.codeArticle}</Link> : y.codeArticle}</td><td>{y.designation}</td>
              <td>{y.lot}{y.dateExpiration && <small> exp. {date(y.dateExpiration)}</small>} {y.numerosSerie && <small>{y.numerosSerie}</small>}</td>
              {x.type === "LocationSortie" && <td>{y.nonRecuperable ? <span className="badge b-orange">non récupérable{y.factureId ? " · facturé" : ""}</span> : <span className="badge b-bleu">loué</span>}</td>}
              {x.type === "Correction" && <td className={y.sens < 0 ? "rouge" : ""}>{y.sens < 0 ? "− Diminution" : "+ Ajout"}</td>}
              <td className="num">{qte(y.quantite)} {y.unite}</td>{multi && <td>{y.depot ?? x.depot}</td>}<td>{y.zone}</td><td className="num">{y.coutUnitaire != null ? money(y.coutUnitaire) : ""}</td>
              {x.type === "Livraison" && <><td className="num">{money(y.prixUnitaireHt)}</td><td className="num">{y.remisePct || ""}</td></>}
              {x.type === "Correction" && <td>{y.motif}</td>}
            </tr>
          ))}
        </tbody>
      </table>
      {x.mouvements.length > 0 && <>
        <h2>Mouvements de stock générés</h2>
        <table className="table">
          <thead><tr><th>Date</th><th>Type</th><th>Article</th><th>Dépôt</th><th>Lot / série</th><th className="num">Qté</th><th className="num">Coût</th><th>Réf.</th><th>Par</th></tr></thead>
          <tbody>{x.mouvements.map((m: any) => (
            <tr key={m.id}><td>{new Date(m.date).toLocaleString(locale)}</td><td>{TYPES_MVT[m.type]}</td><td>{m.article}</td><td>{m.depot}</td><td>{m.lot ?? m.serie}</td>
              <td className={`num ${m.quantite < 0 ? "rouge" : ""}`}>{m.quantite > 0 ? "+" : ""}{qte(m.quantite)}</td><td className="num">{money(m.coutUnitaire)}</td><td>{m.reference}</td><td>{m.utilisateur}</td></tr>
          ))}</tbody>
        </table>
      </>}
    </>
  );
}
