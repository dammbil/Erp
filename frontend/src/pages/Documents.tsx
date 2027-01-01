import { BoutonMessage } from "../components/EnvoiMessage";
import { useModulePage } from "../App";
import { langue } from "../i18n";
import { montantEnLettres } from "../lettres";
import { Fragment, useEffect, useRef, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import { calculer } from "../calcul";
import TierPicker from "../components/TierPicker";
import BarreFiltres, { ChampFiltre, parametres, useFiltres } from "../components/BarreFiltres";
import ArticlePicker from "../components/ArticlePicker";
import { ChoixTracabilite } from "./Stock";
import EfactureFacture from "../components/EfactureFacture";
import JoFotaraFacture from "../components/JoFotaraFacture";
import { SLUG_TYPE, STATUTS_DOC, STATUTS_EF, STATUTS_TRAITE, TYPES_DOC, TYPE_SLUG, addDays, date, money, r3, today } from "../format";
import { EditeurEcheancier, LigneEcheance, TraiteModal, calculerEcheancier } from "./Traites";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, Pagination, action, bind, useListes, useLoad } from "../ui";

const STATUTS_BL: Record<string, string> = { Brouillon: "Brouillon", Valide: "Validé", Facture: "Facturé", Annule: "Annulé" };

const TITRE: Record<string, string> = { Devis: "Devis", Commande: "Bons de commande clients", Facture: "Factures", Avoir: "Avoirs" };
const NOUVEAU: Record<string, string> = { Devis: "Nouveau devis", Commande: "Nouveau bon de commande", Facture: "Nouvelle facture" };
/** Statuts proposés dans le filtre de la liste, selon le type de document. */
const STATUTS_TYPE: Record<string, string[]> = {
  Devis: ["Brouillon", "Valide", "Transforme", "Annule"],
  Commande: ["Brouillon", "Valide", "PartiellementLivre", "Livre", "Transforme", "Annule"],
  Facture: ["Brouillon", "Valide", "PayePartiel", "Paye"], Avoir: ["Brouillon", "Valide", "PayePartiel", "Paye"],
};
/** Module de droits d'un type de document. */
export const moduleDoc = (t: string) => t === "Devis" ? "devis" : t === "Commande" ? "commandes-clients" : "factures";

const comptableListe = (t: string) => t === "Facture" || t === "Avoir";
/** Devis et bon de commande : ni dépôt ni lot, ils se choisissent au bon de livraison. */
const sansDepot = (t: string) => t === "Devis" || t === "Commande";

export function DocumentsList() {
  const { slug = "factures" } = useParams();
  const type = SLUG_TYPE[slug] ?? "Facture";
  const [f, setF] = useFiltres();
  const l = useListes();
  const [page, setPage] = useState(1);
  useEffect(() => setPage(1), [slug, f]);
  const { data, error } = useLoad(`/documents${qs({ type, ...parametres(f), page })}`);
  const champs: ChampFiltre[] = [
    { type: "texte", cle: "numero", label: "N° de pièce", placeholder: "ex. FA2026-00012" },
    { type: "tiers", cle: "tierId", label: "Client", tiers: "client" },
    { type: "dates", du: "du", au: "au", label: "Date" },
    ...(comptableListe(type) || type === "Devis" ? [{ type: "dates", du: "echeanceDu", au: "echeanceAu", label: "Échéance" } as ChampFiltre] : []),
    { type: "select", cle: "statut", label: "Statut", tous: "Tous statuts", options: (STATUTS_TYPE[type] ?? Object.keys(STATUTS_DOC)).map((k) => [k, STATUTS_DOC[k]] as [string, string]) },
    { type: "montants", min: "montantMin", max: "montantMax", label: "Montant TTC" },
    ...(type === "Facture" || type === "Avoir" ? [{ type: "select", cle: "depotId", label: "Dépôt", tous: "Tous dépôts", options: (l?.depots ?? []).map((d: any) => [String(d.id), d.libelle] as [string, string]) } as ChampFiltre] : []),
    { type: "texte", cle: "q", label: "Recherche", placeholder: "Client, objet, référence client…", large: true },
    ...(type === "Facture" ? [{ type: "case", cle: "nonSoldees", label: "Non soldées" } as ChampFiltre, { type: "case", cle: "enRetard", label: "En retard" } as ChampFiltre] : []),
  ];
  return (
    <>
      <PageHeader titre={TITRE[type]}>
        {type !== "Avoir" && <Link className="btn primaire d-creer" to={`/documents/${slug}/nouveau`}>+ {NOUVEAU[type]}</Link>}
      </PageHeader>
      <BarreFiltres champs={champs} f={f} setF={setF} />
      <Erreur msg={error} />
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Client</th><th>Échéance</th><th className="num">Total HT</th><th className="num">Total TTC</th>
          {comptableListe(type) && <th className="num">Reste</th>}<th>Statut</th>{comptableListe(type) && <th>TEIF</th>}</tr></thead>
        <tbody>
          {data?.items.map((d: any) => (
            <tr key={d.id}>
              <td><Link to={`/documents/voir/${d.id}`}>{d.numero ?? <i>Brouillon #{d.id}</i>}</Link></td>
              <td>{date(d.date)}</td><td>{d.tier}</td><td>{date(d.dateEcheance)}</td>
              <td className="num">{money(d.totalHt)}</td><td className="num">{money(d.totalTtc)}</td>
              {comptableListe(type) && <td className="num">{d.statut === "Brouillon" ? "" : money(d.resteAPayer)}</td>}
              <td><Badge statut={d.statut} libelle={STATUTS_DOC[d.statut]} /></td>
              {comptableListe(type) && <td>{d.efacture && <Badge statut={d.efacture} libelle={STATUTS_EF[d.efacture]} />}</td>}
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
  useModulePage(doc ? moduleDoc(doc.type) : null);
  const [err, setErr] = useState<string | null>(null);
  const tierInitial = useRef<string | null>(null);

  useEffect(() => {
    if (id) {
      api.get(`/documents/${id}`).then((r) => {
        if (r.document.statut !== "Brouillon") nav(`/documents/voir/${id}`, { replace: true });
        setDoc(r.document); setTier(r.document.tier);
      }).catch((e) => setErr(e.message));
    } else {
      setDoc({ type: SLUG_TYPE[slug ?? "factures"] ?? "Facture", tierId: null, date: today(), dateEcheance: null, remiseGlobalePct: 0,
        appliquerTimbre: true, lignes: [ligneVide()] });
      tierInitial.current = sp.get("tierId");
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id, slug]);

  // Ouverture depuis la fiche d'un tiers (?tierId=) : le client est choisi une fois les listes chargées
  // (conditions de paiement nécessaires au calcul de l'échéance) — sinon la page plantait.
  useEffect(() => {
    const tid = tierInitial.current;
    if (!tid || !l || !doc || doc.id) return;
    tierInitial.current = null;
    choisirTier({ id: Number(tid) });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [l, doc]);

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
        const cond = (l?.conditionsPaiement ?? []).find((c: any) => c.id === r.tier.conditionPaiementId);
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
      <PageHeader titre={doc.type === "Devis" ? (doc.id ? "Modifier le devis" : "Nouveau devis") : doc.type === "Commande" ? (doc.id ? "Modifier le bon de commande" : "Nouveau bon de commande") : doc.type === "Avoir" ? (doc.id ? "Modifier l'avoir" : "Nouvel avoir") : (doc.id ? "Modifier la facture" : "Nouvelle facture")}>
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
        {/* Devis et commande : pas de dépôt, il se choisit (ligne par ligne si besoin) sur le bon de livraison */}
        {!sansDepot(doc.type) && <Field label={doc.type === "Avoir" ? "Dépôt de retour" : "Dépôt de sortie"}>
          <select {...b.select("depotId")}><Options items={l.depots} vide="(dépôt par défaut)" /></select>
        </Field>}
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
                  <ArticlePicker usage={doc.type === "Avoir" ? undefined : "vente"} label={x.codeArticle ?? ""} placeholder="(ligne libre)" depotId={sansDepot(doc.type) ? undefined : doc.depotId} onChange={(a) => choisirArticle(i, a)} />
                  {x.coutEstime > 0 && <small className={x.margeEstimee < 0 ? "rouge" : "aide"}>coût {money(x.coutEstime)} · marge {x.margeEstimee} %</small>}
                </td>
                <td>
                  <textarea rows={1} value={x.designation} onChange={(e) => majLigne(i, { designation: e.target.value })} />
                  {x.article && x.article.suivi !== "Aucun" && x.article.gereStock !== false && !sansDepot(doc.type) && (doc.type === "Avoir"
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
          {comptableListe(doc.type) && (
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
  const [modal, setModal] = useState<"traites" | "avoir" | null>(null);
  const [traiteOuverte, setTraiteOuverte] = useState<number | null>(null);
  useModulePage(data ? moduleDoc(data.document.type) : null);
  if (!data) return <Erreur msg={error} />;
  const d = data.document;
  const valide = !["Brouillon", "Annule"].includes(d.statut);
  const comptable = comptableListe(d.type) && ["Valide", "PayePartiel", "Paye"].includes(d.statut);
  const tot = { brut: d.totalBrutHt, remLignes: d.totalRemiseLignes, remGlobale: d.totalRemiseGlobale, ht: d.totalHt,
    recap: data.recapTva, timbre: d.montantTimbre, ttc: d.totalTtc };

  const go = async (url: string, conf?: string, redirect = false) => {
    const r = await action(() => api.post(url), setErr, conf);
    if (r?.efactureMessage) window.alert(r.efactureMessage);
    if (r && redirect && r.id) nav(`/documents/voir/${r.id}`); else if (r !== undefined || !conf) reload();
  };

  return (
    <>
      <PageHeader titre={<>{TYPES_DOC[d.type] ?? d.type} {d.numero ?? `(brouillon #${d.id})`} <Badge statut={d.statut} libelle={STATUTS_DOC[d.statut]} /></>}>
        <Link className="btn" to={`/documents/${TYPE_SLUG[d.type]}`}>← Liste</Link>
        <a className="btn" href={`/impression/document/${d.id}`} target="_blank">Imprimer</a>
        {d.statut !== "Annule" && <BoutonMessage objet={({ Devis: "Devis", Commande: "CommandeClient", Facture: "Facture", Avoir: "Avoir" } as Record<string, string>)[d.type]}
          tierId={d.tierId} sourceType="Document" sourceId={d.id} />}
        {d.type === "Facture" && ["Valide", "PayePartiel"].includes(d.statut) && d.dateEcheance && d.dateEcheance < today() && (
          <BoutonMessage libelle="Rappel de paiement…" objet="RappelPaiement" tierId={d.tierId} sourceType="Document" sourceId={d.id} />
        )}
        {d.statut === "Brouillon" && <>
          <Link className="btn d-modifier" to={`/documents/modifier/${d.id}`}>Modifier</Link>
          <button className="btn danger d-supprimer" onClick={async () => { if (await action(() => api.del(`/documents/${d.id}`).then(() => true), setErr, "Supprimer ce brouillon ?")) nav(`/documents/${TYPE_SLUG[d.type]}`); }}>Supprimer</button>
          <button className="btn primaire d-modifier" onClick={() => go(`/documents/${d.id}/valider`, "Valider ? Le numéro sera définitif et le document ne sera plus modifiable.")}>Valider</button>
        </>}
        {d.type === "Devis" && d.statut === "Valide" && <>
          <button className="btn" onClick={() => go(`/documents/${d.id}/annuler`, "Annuler ce devis ?")}>Annuler</button>
          <button className="btn dm-livraisons-creer" onClick={async () => { const r = await action(() => api.post(`/bons-stock/depuis-devis/${d.id}`), setErr, "Créer un bon de livraison (brouillon) reprenant ce devis ?"); if (r) nav(`/stock/bons/modifier/${r.id}`); }}>Créer un bon de livraison</button>
          <button className="btn dm-commandes-clients-creer" onClick={() => go(`/documents/${d.id}/commander`, "Transformer ce devis en bon de commande client (brouillon) ?", true)}>Transformer en commande</button>
          <button className="btn primaire d-creer" onClick={() => go(`/documents/${d.id}/transformer`, "Transformer ce devis en facture ?", true)}>Transformer en facture</button>
        </>}
        {d.type === "Commande" && ["Valide", "PartiellementLivre"].includes(d.statut) && <>
          {d.statut === "Valide" && !data.livraisons?.some((b: any) => b.statut !== "Annule") && <>
            <button className="btn" onClick={() => go(`/documents/${d.id}/annuler`, "Annuler ce bon de commande ?")}>Annuler</button>
            <button className="btn dm-factures-creer" title="Facturation directe, sans bon de livraison (prestations, vente sans sortie de stock séparée)"
              onClick={() => go(`/documents/${d.id}/transformer`, "Facturer directement cette commande, sans bon de livraison ?", true)}>Facturer sans livraison</button>
          </>}
          {d.statut === "PartiellementLivre" && <button className="btn" title="Abandonner le reliquat non livré"
            onClick={() => go(`/documents/${d.id}/solder`, "Solder cette commande ? Le reliquat non livré est abandonné.")}>Solder</button>}
          <button className="btn primaire dm-livraisons-creer" onClick={async () => { const r = await action(() => api.post(`/bons-stock/depuis-devis/${d.id}`), setErr, "Créer un bon de livraison (brouillon) pour le reliquat à livrer ?"); if (r) nav(`/stock/bons/modifier/${r.id}`); }}>Livrer</button>
        </>}
        {d.type === "Commande" && data.livraisons?.some((b: any) => b.statut === "Valide" && !b.factureId) &&
          <button className="btn dm-factures-creer" title="Facture brouillon regroupant les bons de livraison validés et non facturés de cette commande"
            onClick={async () => {
              const ids = data.livraisons.filter((b: any) => b.statut === "Valide" && !b.factureId).map((b: any) => b.id);
              const r = await action(() => api.post(`/bons-stock/facturer`, { ids }), setErr, `Facturer ${ids.length} bon(s) de livraison de cette commande ?`);
              if (r?.id) nav(`/documents/voir/${r.id}`);
            }}>Facturer les livraisons</button>}
        {comptable && d.type === "Facture" && <>
          {d.statut !== "Paye" && <Link className="btn primaire dm-reglements-creer" to={`/reglements/nouveau?tierId=${d.tierId}&factureId=${d.id}`}>Encaisser</Link>}
          {d.statut !== "Paye" && <button className="btn dm-reglements-creer" onClick={() => setModal("traites")}>Générer des traites</button>}
          {!data.ticket && <button className="btn d-creer" onClick={() => go(`/documents/${d.id}/avoir`, "Créer un avoir (brouillon) reprenant cette facture ?", true)}>Créer un avoir</button>}
        </>}
        {comptable && d.type === "Avoir" && d.statut !== "Paye" && <button className="btn d-modifier" onClick={() => setModal("avoir")}>Imputer sur une facture</button>}
        {valide && <button className="btn d-creer" onClick={() => go(`/documents/${d.id}/dupliquer`, undefined, true)}>Dupliquer</button>}
        {d.type === "Commande" && ["Valide", "Annule", "Livre"].includes(d.statut) && (
          <button className="btn d-supprimer" title="Annulée ou soldée : de nouveau en attente de livraison ; validée sans livraison : brouillon modifiable"
            onClick={() => go(`/documents/${d.id}/rouvrir`, d.statut === "Valide"
              ? `Rouvrir la commande ${d.numero} en brouillon pour la modifier ? Elle garde son numéro.`
              : `Rouvrir la commande ${d.numero} ? Le reliquat non livré sera de nouveau attendu.`)}>Rouvrir</button>
        )}
        {d.statut === "Valide" && d.type !== "Commande" && (
          <button className="btn danger d-supprimer" title="Seulement la dernière pièce numérotée, sans règlement ni facture électronique transmise"
            onClick={() => go(`/documents/${d.id}/rouvrir`, `Rouvrir ${d.numero} en brouillon pour le modifier ou le supprimer ?\n\nPossible uniquement s'il s'agit de la dernière pièce numérotée de la série : son numéro est rendu et sera réattribué à la prochaine validation.`)}>Rouvrir</button>
        )}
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
            {data.ticket && <><dt>Ticket de caisse</dt><dd><a href={`/impression/ticket/${data.ticket.id}`} target="_blank" rel="noreferrer">{data.ticket.numero}</a> du {date(data.ticket.date)} — réglée au comptoir ({money(data.ticket.totalTtc)})</dd></>}
            {data.derives.map((x: any) => <Fragment key={x.id}><dt>{TYPES_DOC[x.type] ?? x.type}</dt><dd><Link to={`/documents/voir/${x.id}`}>{x.numero ?? `brouillon #${x.id}`}</Link></dd></Fragment>)}
            {data.livraisons?.map((b: any) => <Fragment key={`bl${b.id}`}><dt>Bon de livraison</dt><dd><Link to={`/stock/bons/voir/${b.id}`}>{b.numero ?? `brouillon #${b.id}`}</Link> — {date(b.date)} <Badge statut={b.statut} libelle={STATUTS_BL[b.statut] ?? b.statut} />{b.facture && <> — facture <Link to={`/documents/voir/${b.factureId}`}>{b.facture}</Link></>}</dd></Fragment>)}
          </dl>
        </div>
      </div>

      <div className="carte">
        <table className="table">
          <thead><tr><th>Code</th><th>Désignation</th><th className="num">Qté</th><th>U.</th><th className="num">PU HT</th><th className="num">Rem. %</th><th className="num">TVA %</th><th className="num">Total HT</th>{d.type === "Commande" && d.statut !== "Brouillon" && <><th className="num">Livré</th><th className="num">Reste</th></>}</tr></thead>
          <tbody>
            {d.lignes.map((x: any) => (
              <tr key={x.id}><td>{x.codeArticle}</td><td className="pre">{x.designation}{(x.lot || x.numerosSerie) && <div className="trace-doc">{x.lot && `Lot ${x.lot.numero}${x.lot.dateExpiration ? ` — exp. ${date(x.lot.dateExpiration)}` : ""}`}{x.numerosSerie && ` N° série : ${x.numerosSerie}`}</div>}</td><td className="num">{x.quantite}</td><td>{x.unite}</td>
                <td className="num">{money(x.prixUnitaireHt)}</td><td className="num">{x.remisePct || ""}</td><td className="num">{x.tauxTvaValeur}</td><td className="num">{money(x.montantHt)}</td>
                {d.type === "Commande" && d.statut !== "Brouillon" && <><td className="num">{x.quantiteLivree || ""}</td>
                  <td className={"num" + (x.quantite - x.quantiteLivree > 0 && d.statut !== "Livre" ? " rouge" : "")}>{x.quantite - x.quantiteLivree > 0 ? r3(x.quantite - x.quantiteLivree) : "✓"}</td></>}</tr>
            ))}
          </tbody>
        </table>
      </div>

      <div className="grille2">
        <div>
          <div className="carte"><p className="aide">Arrêté le présent document à la somme de :</p><p><b>{langue === "fr" ? data.montantEnLettres : montantEnLettres(d.totalTtc, langue)}</b></p>{d.notes && <p className="pre">{d.notes}</p>}</div>
          {comptable && (
            <div className="carte">
              <h2>Paiements — reste {money(d.totalTtc - d.montantRegle)}</h2>
              <table className="table">
                <thead><tr><th>Date</th><th>Origine</th><th className="num">Encaissé</th><th className="num">Retenue</th></tr></thead>
                <tbody>
                  {data.imputations.map((i: any) => (
                    <tr key={i.id}><td>{date(i.date)}</td>
                      <td>{i.reglementId ? <Link to={`/reglements/${i.reglementId}?retour=/documents/voir/${d.id}`} title="Ouvrir : modifier ou supprimer">Règlement {i.reglement}</Link> : d.type === "Avoir" ? `Facture ${i.facture}` : <Link to={`/documents/voir/${i.avoirId}`}>Avoir {i.avoir}</Link>}</td>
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
                <tbody>{data.traites.map((t: any) => <tr key={t.id}><td><button className="btn lien" onClick={() => setTraiteOuverte(t.id)} title="Ouvrir : modifier, supprimer, imprimer">{t.numero}</button></td><td>{date(t.dateEcheance)}</td><td className="num">{money(t.montant)}</td><td><Badge statut={t.statut} libelle={STATUTS_TRAITE[t.statut]} /></td></tr>)}</tbody>
              </table>
            </div>
          )}
          {comptable && <EfactureFacture docId={d.id} parametres={l?.parametres} />}
          {comptable && <JoFotaraFacture docId={d.id} parametres={l?.parametres} />}
        </div>
        <Totaux t={tot} retenue={d.type === "Facture" ? d.retenuePrevue : 0} />
      </div>

      {modal === "traites" && <ModalTraites doc={{ ...d, __traites: data.traites }} lieu={l?.parametres.traiteLieuCreation} onClose={() => setModal(null)} onDone={() => { setModal(null); reload(); }} />}
      {traiteOuverte && <TraiteModal id={traiteOuverte} onClose={() => setTraiteOuverte(null)} onDone={() => { setTraiteOuverte(null); reload(); }} />}
      {modal === "avoir" && <ModalImputerAvoir avoir={d} onClose={() => setModal(null)} onDone={() => { setModal(null); reload(); }} />}
    </>
  );
}

function ModalTraites({ doc, lieu, onClose, onDone }: any) {
  const enCirculation = (doc.__traites ?? []).filter((t: any) => ["Emise", "Acceptee", "RemiseEncaissement"].includes(t.statut)).reduce((s: number, t: any) => s + t.montant, 0);
  const net = r3(doc.totalTtc - doc.montantRegle - (doc.retenuePrevue || 0) - enCirculation);
  const parts = [{ factureId: doc.id, montant: Math.max(0, net) }];
  const [params, setParams] = useState({ nb: doc.modePaiement?.nbEcheances || 1, premiere: doc.dateEcheance && doc.dateEcheance > today() ? doc.dateEcheance : today(),
    intervalle: doc.modePaiement?.intervalleJours || 30 });
  const [lignes, setLignes] = useState<LigneEcheance[]>(() => calculerEcheancier(parts, params.nb, params.premiere, params.intervalle));
  const [lieuC, setLieuC] = useState(lieu ?? "");
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre="Générer des traites" onClose={onClose}>
      <Erreur msg={err} />
      <p>Montant à couvrir : <b>{money(net)}</b>{doc.retenuePrevue ? " (après retenue à la source)" : ""}{enCirculation > 0 ? ` · ${money(enCirculation)} déjà en traites` : ""}</p>
      <Field label="Lieu de création"><input value={lieuC} onChange={(e) => setLieuC(e.target.value)} /></Field>
      <EditeurEcheancier parts={parts} factures={[{ id: doc.id, numero: doc.numero }]} lignes={lignes} onChange={setLignes} params={params} onParams={setParams} />
      <div className="modal-actions">
        <button className="btn" onClick={onClose}>Annuler</button>
        <button className="btn primaire" disabled={!lignes.length} onClick={async () => {
          const r = await action(() => api.post<any[]>("/traites/emettre", { tierId: doc.tierId, lieuCreation: lieuC,
            echeances: lignes.map((x) => ({ factureId: doc.id, dateEcheance: x.dateEcheance, montant: x.montant })) }), setErr);
          if (r) { window.open(`/impression/traites?ids=${r.map((t: any) => t.id).join(",")}`, "_blank"); onDone(); }
        }}>Créer {lignes.length} traite(s) et imprimer</button>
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
