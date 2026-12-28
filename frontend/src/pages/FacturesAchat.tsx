import PiecesJointes from "../components/PiecesJointes";
import BarreFiltres, { ChampFiltre, parametres, useFiltres } from "../components/BarreFiltres";
import { ChoixCaisse } from "./Caisse";
import { locale } from "../i18n";
import { useEffect, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import ArticlePicker from "../components/ArticlePicker";
import TierPicker from "../components/TierPicker";
import { date, money, pct, r3, today } from "../format";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, action, bind, useListes, useLoad, useLigneCiblee } from "../ui";

export const STATUTS_FA: Record<string, string> = { Brouillon: "Brouillon", Validee: "Validée", PayeePartiel: "Payée partiellement", Payee: "Payée", Annulee: "Annulée" };
const badge = (s: string) => ({ Validee: "Valide", PayeePartiel: "PayePartiel", Payee: "Paye", Annulee: "Annule" } as any)[s] ?? s;

export function FacturesAchatList() {
  const [f, setF] = useFiltres();
  const avoirs = f.avoirs === "1";
  const { data } = useLoad(`/achats/factures${qs({ ...parametres(f, ["avoirs"]), avoirs })}`);
  const champs: ChampFiltre[] = [
    { type: "texte", cle: "numero", label: "N° interne / fournisseur" },
    { type: "tiers", cle: "fournisseurId", label: "Fournisseur", tiers: "fournisseur" },
    { type: "dates", du: "du", au: "au", label: "Date" },
    { type: "dates", du: "echeanceDu", au: "echeanceAu", label: "Échéance" },
    { type: "select", cle: "statut", label: "Statut", tous: "Tous statuts", options: Object.entries(STATUTS_FA) as [string, string][] },
    { type: "montants", min: "montantMin", max: "montantMax", label: "Montant TTC" },
    { type: "texte", cle: "q", label: "Recherche", placeholder: "Fournisseur, notes…", large: true },
    { type: "case", cle: "nonSoldees", label: "Non soldées" },
    { type: "case", cle: "enRetard", label: "En retard" },
  ];
  return (
    <>
      <PageHeader titre={avoirs ? "Avoirs fournisseurs" : "Factures fournisseurs"}>
        {!avoirs && <Link className="btn" to="/achats/a-facturer">Réceptions à facturer</Link>}
        <Link className="btn" to="/achats/paiements">Paiements</Link>
        <Link className="btn primaire d-creer" to={`/achats/factures/nouveau${avoirs ? "?avoir=1" : ""}`}>+ {avoirs ? "Avoir" : "Facture"} sans réception</Link>
      </PageHeader>
      <BarreFiltres champs={champs} f={f} setF={setF} />
      <table className="table">
        <thead><tr><th>N° interne</th><th>N° fournisseur</th><th>Date</th><th>Fournisseur</th><th>Échéance</th><th className="num">TTC</th><th className="num">Retenu</th><th className="num">Reste</th><th>Statut</th></tr></thead>
        <tbody>
          {data?.items.map((x: any) => (
            <tr key={x.id}>
              <td><Link to={`/achats/factures/${x.id}`}>{x.numero ?? <i>Brouillon #{x.id}</i>}</Link></td><td>{x.numeroFournisseur}</td><td>{date(x.date)}</td>
              <td>{x.fournisseur}</td><td className={x.reste > 0 && x.dateEcheance < today() && x.statut !== "Brouillon" ? "rouge" : ""}>{date(x.dateEcheance)}</td>
              <td className="num">{money(x.totalTtc)}</td><td className="num">{x.montantRetenu ? money(x.montantRetenu) : ""}</td>
              <td className="num">{["Brouillon", "Annulee"].includes(x.statut) ? "" : money(x.reste)}</td><td><Badge statut={badge(x.statut)} libelle={STATUTS_FA[x.statut]} /></td>
            </tr>
          ))}
        </tbody>
        {data && <tfoot><tr><td colSpan={5}>Total</td><td className="num">{money(data.totalTtc)}</td><td></td><td className="num">{money(data.reste)}</td><td></td></tr></tfoot>}
      </table>
    </>
  );
}

export function ReceptionsAFacturer() {
  const nav = useNavigate();
  const { data } = useLoad<any[]>("/achats/receptions-a-facturer");
  const [sel, setSel] = useState<number[]>([]);
  const [err, setErr] = useState<string | null>(null);
  const fournisseurs = new Set(data?.filter((r) => sel.includes(r.id)).map((r) => r.fournisseurId));
  return (
    <>
      <PageHeader titre="Réceptions à facturer">
        <button className="btn primaire" disabled={!sel.length || fournisseurs.size > 1} onClick={async () => {
          const r = await action(() => api.post("/achats/factures/depuis-receptions", { receptionIds: sel }), setErr);
          if (r) nav(`/achats/factures/${r.id}/modifier`);
        }}>Créer la facture fournisseur ({sel.length})</button>
      </PageHeader>
      <Info>Sélectionnez une ou plusieurs réceptions d'un même fournisseur : la facture est pré-remplie avec les quantités et coûts reçus ; ajustez les prix facturés si besoin (l'écart corrige le coût moyen du stock restant).</Info>
      <Erreur msg={err ?? (fournisseurs.size > 1 ? "Sélectionnez des réceptions d'un seul fournisseur." : null)} />
      <table className="table">
        <thead><tr><th></th><th>Réception</th><th>Date</th><th>Fournisseur</th><th>Commande</th><th>BL</th><th className="num">Valeur HT</th></tr></thead>
        <tbody>
          {data?.map((r) => (
            <tr key={r.id}>
              <td><input type="checkbox" checked={sel.includes(r.id)} onChange={(e) => setSel(e.target.checked ? [...sel, r.id] : sel.filter((x) => x !== r.id))} /></td>
              <td><Link to={`/achats/receptions/${r.id}`}>{r.numero}</Link></td><td>{date(r.date)}</td><td>{r.fournisseur}</td><td>{r.commande}</td><td>{r.referenceBl}</td><td className="num">{money(r.totalHt)}</td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={7} className="vide">Toutes les réceptions sont facturées.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

export function FactureAchatForm() {
  const { id } = useParams();
  const [sp] = useSearchParams();
  const nav = useNavigate();
  const l = useListes();
  const [f, setF] = useState<any>(null);
  const [fourn, setFourn] = useState("");
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    if (id) api.get(`/achats/factures/${id}`).then((r) => {
      const x = r.facture;
      if (x.statut !== "Brouillon") return nav(`/achats/factures/${id}`, { replace: true });
      setF({ ...x, appliquerTimbre: x.montantTimbre > 0, montantTimbre: x.montantTimbre || null, lignes: x.lignes.map((y: any) => ({ ...y, tauxTvaId: null })),
        echeances: x.echeances.map((e: any) => ({ date: e.date, montant: e.montant })) });
      setFourn(`${x.fournisseur.code} — ${x.fournisseur.raisonSociale}`);
    });
    else if (l) setF({ estAvoir: sp.get("avoir") === "1", fournisseurId: null, numeroFournisseur: "", date: today(), dateReception: today(), dateEcheance: null,
      modePaiementId: null, remiseGlobalePct: 0, appliquerTimbre: sp.get("avoir") !== "1", montantTimbre: null, ajusterCouts: true, notes: "", lignes: [], echeances: [] });
  }, [id, l]);
  if (!f || !l) return <Erreur msg={err} />;
  const b = bind(f, setF);
  const majL = (i: number, p: any) => setF({ ...f, lignes: f.lignes.map((x: any, j: number) => (j === i ? { ...x, ...p } : x)) });
  const lignes = f.lignes.map((x: any) => ({ ...x, ht: r3(x.quantite * x.prixUnitaireHt * (1 - (x.remisePct || 0) / 100)) }));
  const recap = new Map<number, number>();
  lignes.forEach((x: any) => recap.set(x.tauxTvaValeur, (recap.get(x.tauxTvaValeur) ?? 0) + x.ht));
  const bases = [...recap].map(([t, h]) => { const base = r3(h * (1 - f.remiseGlobalePct / 100)); return { t, base, tva: r3((base * t) / 100) }; });
  const ht = bases.reduce((s, x) => s + x.base, 0), tva = bases.reduce((s, x) => s + x.tva, 0);
  const timbreOk = f.appliquerTimbre && (!f.estAvoir || l.parametres.timbreSurAvoir);
  const timbre = timbreOk ? (f.montantTimbre ?? l.parametres.timbreMontant) : 0;
  const ttc = r3(ht + tva + timbre);
  const totalEch = r3((f.echeances ?? []).reduce((s: number, e: any) => s + (Number(e.montant) || 0), 0));
  const repartir = () => {
    const n = Number(window.prompt("Nombre d'échéances :", "3"));
    if (!n || n < 1) return;
    const j = Number(window.prompt("Intervalle entre échéances (jours) :", "30")) || 30;
    const premiere = f.dateEcheance ?? f.date;
    const part = Math.floor((ttc / n) * 1000) / 1000;
    setF({ ...f, echeances: Array.from({ length: n }, (_, i) => {
      const d = new Date(premiere); d.setDate(d.getDate() + i * j);
      return { date: d.toISOString().slice(0, 10), montant: i === n - 1 ? r3(ttc - part * (n - 1)) : part };
    }) });
  };
  const majE = (i: number, p: any) => setF({ ...f, echeances: f.echeances.map((x: any, j: number) => (j === i ? { ...x, ...p } : x)) });

  async function enregistrer(valider: boolean) {
    if (!f.fournisseurId) return setErr("Choisissez un fournisseur.");
    const r = await action(() => (f.id ? api.put(`/achats/factures/${f.id}`, f) : api.post("/achats/factures", f)), setErr);
    if (!r) return;
    if (valider && !(await action(() => api.post(`/achats/factures/${r.id}/valider`), setErr, "Valider et enregistrer définitivement cette facture ?"))) {
      if (!f.id) nav(`/achats/factures/${r.id}/modifier`, { replace: true });
      return;
    }
    nav(`/achats/factures/${r.id}`);
  }

  return (
    <>
      <PageHeader titre={f.estAvoir ? (f.id ? "Modifier l'avoir fournisseur" : "Nouvel avoir fournisseur") : (f.id ? "Modifier la facture fournisseur" : "Nouvelle facture fournisseur")}>
        <button className="btn" onClick={() => nav(-1)}>Annuler</button>
        <button className="btn" onClick={() => enregistrer(false)}>Enregistrer le brouillon</button>
        <button className="btn primaire" onClick={() => enregistrer(true)}>Enregistrer et valider</button>
      </PageHeader>
      <Erreur msg={err} />
      <div className="carte form-grille">
        <Field label="Fournisseur *" large><TierPicker type="fournisseur" value={f.fournisseurId} label={fourn} onChange={(t) => { setF({ ...f, fournisseurId: t.id, appliquerTimbre: !f.estAvoir && t.timbreAchat !== false, modePaiementId: f.modePaiementId ?? t.modePaiementId ?? null }); setFourn(`${t.code} — ${t.raisonSociale}`); }} /></Field>
        <Field label="N° de facture du fournisseur *"><input {...b.text("numeroFournisseur")} /></Field>
        <Field label="Date de facture"><input {...b.date("date")} /></Field>
        <Field label="Date de réception de la facture"><input {...b.date("dateReception")} /></Field>
        <Field label="Échéance" aide="Vide = condition de paiement du fournisseur"><input {...b.date("dateEcheance")} /></Field>
        <Field label="Mode de paiement"><select {...b.select("modePaiementId")}><Options items={l.modesPaiement} /></select></Field>
        <Field label="Notes" large><input {...b.text("notes")} /></Field>
      </div>
      <div className="carte">
        <table className="table edit">
          <thead><tr><th>Désignation</th><th style={{ width: 170 }}>Catégorie de charge</th><th style={{ width: 90 }}>Qté</th><th style={{ width: 110 }}>PU HT facturé</th><th style={{ width: 70 }}>Rem. %</th><th style={{ width: 90 }}>TVA %</th><th className="num">Coût réception</th><th className="num">Total HT</th><th></th></tr></thead>
          <tbody>
            {lignes.map((x: any, i: number) => {
              const net = x.prixUnitaireHt * (1 - (x.remisePct || 0) / 100);
              const ecart = x.ligneReceptionId ? r3(net - x.coutReception) : 0;
              return (
                <tr key={i}>
                  <td><input value={x.designation} onChange={(e) => majL(i, { designation: e.target.value })} /></td>
                  <td>{x.articleId ? <small className="aide">article</small> :
                    <select value={x.categorieChargeId ?? ""} onChange={(e) => {
                      const c = l.categoriesCharge?.find((y: any) => y.id === Number(e.target.value));
                      const t = c?.tauxTvaId ? l.tva.find((v: any) => v.id === c.tauxTvaId)?.taux : undefined;
                      majL(i, { categorieChargeId: c?.id ?? null, ...(t !== undefined ? { tauxTvaValeur: t } : {}), designation: x.designation || c?.libelle || "" });
                    }}><Options items={l.categoriesCharge} vide="— non classé —" /></select>}</td>
                  <td><input type="number" step="any" value={x.quantite} onChange={(e) => majL(i, { quantite: Number(e.target.value) })} disabled={!!x.ligneReceptionId} /></td>
                  <td><input type="number" step="any" value={x.prixUnitaireHt} onChange={(e) => majL(i, { prixUnitaireHt: Number(e.target.value) })} /></td>
                  <td><input type="number" step="any" value={x.remisePct} onChange={(e) => majL(i, { remisePct: Number(e.target.value) })} /></td>
                  <td><select value={x.tauxTvaValeur} onChange={(e) => majL(i, { tauxTvaValeur: Number(e.target.value) })}>
                    {[...new Set([...l.tva.map((t: any) => t.taux), x.tauxTvaValeur])].map((t: any) => <option key={t} value={t}>{t} %</option>)}</select></td>
                  <td className="num">{x.ligneReceptionId ? <>{money(x.coutReception)}{ecart !== 0 && <small className={ecart > 0 ? "rouge" : "vert"}>écart {ecart > 0 ? "+" : ""}{money(ecart)}</small>}</> : ""}</td>
                  <td className="num">{money(x.ht)}</td>
                  <td><button className="btn lien" onClick={() => setF({ ...f, lignes: f.lignes.filter((_: any, j: number) => j !== i) })}>✕</button></td>
                </tr>
              );
            })}
            <tr className="ajout"><td colSpan={9}>
              <div className="actions">
                <ArticlePicker vue="achat" usage={f.estAvoir ? undefined : "achat"} label="" placeholder="+ Article / prestation…" onChange={(a) => setF({ ...f, lignes: [...f.lignes,
                  { articleId: a.id, ligneReceptionId: null, designation: `${a.code} — ${a.designation}`, quantite: 1, prixUnitaireHt: a.dernierPrixAchat || a.prixAchatHt, remisePct: 0, tauxTvaValeur: a.tva, coutReception: 0 }] })} />
                <button className="btn" onClick={() => setF({ ...f, lignes: [...f.lignes, { articleId: null, ligneReceptionId: null, designation: "", quantite: 1, prixUnitaireHt: 0, remisePct: 0,
                  tauxTvaValeur: l.tva.find((t: any) => t.parDefaut)?.taux ?? 19, coutReception: 0 }] })}>+ Ligne libre (frais, transport…)</button>
              </div>
            </td></tr>
          </tbody>
        </table>
        <p className="aide">Une facture sans réception ne mouvemente pas le stock : pour des marchandises, saisissez d'abord la réception.</p>
      </div>
      <div className="grille2">
        <div className="carte form-grille">
          <Field label="Remise globale (%)"><input {...b.num("remiseGlobalePct")} /></Field>
          {(!f.estAvoir || l.parametres.timbreSurAvoir) && <div className="field checks"><span>Timbre fiscal</span><label><input {...b.check("appliquerTimbre")} /> Facture avec timbre fiscal</label></div>}
          {timbreOk && <Field label="Montant du timbre" aide={`Paramétrage : ${money(l.parametres.timbreMontant)}`}>
            <input type="number" step="0.001" min={0} value={f.montantTimbre ?? l.parametres.timbreMontant} onChange={(e) => setF({ ...f, montantTimbre: e.target.value === "" ? null : Number(e.target.value) })} /></Field>}
          {!f.estAvoir && <div className="field checks large"><span>Écarts de prix</span><label><input {...b.check("ajusterCouts")} /> Corriger le coût moyen du stock avec l'écart facture / réception</label></div>}
        </div>
        <div className="carte totaux"><table><tbody>
          <tr className="fort"><td>Total HT</td><td className="num">{money(ht)}</td></tr>
          {bases.map((x) => <tr key={x.t}><td>TVA {x.t} % sur {money(x.base)}</td><td className="num">{money(x.tva)}</td></tr>)}
          {timbre > 0 && <tr><td>Timbre</td><td className="num">{money(timbre)}</td></tr>}
          <tr className="total"><td>Total TTC</td><td className="num">{money(ttc)}</td></tr>
        </tbody></table></div>
      </div>
      {!f.estAvoir && (
        <div className="carte">
          <h2>Échéancier de paiement</h2>
          <p className="aide">Sans échéance saisie, une échéance unique est créée à la date d'échéance pour le TTC. Pour un paiement en plusieurs fois, le total des échéances doit égaler le TTC.</p>
          {f.echeances?.length > 0 && <table className="table edit" style={{ maxWidth: 520 }}>
            <thead><tr><th>Date</th><th className="num">Montant</th><th></th></tr></thead>
            <tbody>
              {f.echeances.map((e: any, i: number) => (
                <tr key={i}>
                  <td><input type="date" value={e.date} onChange={(ev) => majE(i, { date: ev.target.value })} /></td>
                  <td><input type="number" step="0.001" value={e.montant} onChange={(ev) => majE(i, { montant: Number(ev.target.value) })} /></td>
                  <td><button className="btn lien" onClick={() => setF({ ...f, echeances: f.echeances.filter((_: any, j: number) => j !== i) })}>✕</button></td>
                </tr>
              ))}
              <tr className={Math.abs(totalEch - ttc) > 0.0005 ? "rouge" : ""}><td>Total{Math.abs(totalEch - ttc) > 0.0005 && ` (écart ${money(r3(ttc - totalEch))})`}</td><td className="num">{money(totalEch)}</td><td></td></tr>
            </tbody>
          </table>}
          <div className="actions">
            <button className="btn" onClick={repartir}>Répartir en plusieurs échéances…</button>
            <button className="btn" onClick={() => setF({ ...f, echeances: [...(f.echeances ?? []), { date: f.dateEcheance ?? f.date, montant: r3(ttc - totalEch) }] })}>+ Échéance</button>
            {f.echeances?.length > 0 && <button className="btn" onClick={() => setF({ ...f, echeances: [] })}>Échéance unique</button>}
          </div>
        </div>
      )}
    </>
  );
}

export function FactureAchatView() {
  const { id } = useParams();
  const nav = useNavigate();
  const { data, reload } = useLoad(`/achats/factures/${id}`, [id]);
  const [err, setErr] = useState<string | null>(null);
  const [imputer, setImputer] = useState(false);
  if (!data) return null;
  const f = data.facture;
  const comptable = ["Validee", "PayeePartiel", "Payee"].includes(f.statut);
  const go = async (url: string, conf: string, ouvrir = false) => {
    const r = await action(() => api.post(url), setErr, conf);
    if (r && ouvrir && r.id) nav(`/achats/factures/${r.id}/modifier`); else if (r) reload();
  };
  return (
    <>
      <PageHeader titre={<>{f.estAvoir ? "Avoir" : "Facture"} fournisseur {f.numero ?? `(brouillon #${f.id})`} <Badge statut={badge(f.statut)} libelle={STATUTS_FA[f.statut]} /></>}>
        <Link className="btn" to={`/achats/factures${f.estAvoir ? "?avoirs=1" : ""}`}>← Liste</Link>
        {f.statut === "Brouillon" && <>
          <Link className="btn d-modifier" to={`/achats/factures/${f.id}/modifier`}>Modifier</Link>
          <button className="btn danger d-supprimer" onClick={async () => { if (await action(() => api.del(`/achats/factures/${f.id}`).then(() => true), setErr, "Supprimer ce brouillon ?")) nav("/achats/factures"); }}>Supprimer</button>
          <button className="btn primaire d-modifier" onClick={() => go(`/achats/factures/${f.id}/valider`, "Valider cette facture ?")}>Valider</button>
        </>}
        {comptable && !f.estAvoir && f.statut !== "Payee" && <Link className="btn primaire d-creer" to={`/achats/paiements/nouveau?fournisseurId=${f.fournisseurId}&factureId=${f.id}`}>Payer</Link>}
        {comptable && !f.estAvoir && <button className="btn d-creer" onClick={() => go(`/achats/factures/${f.id}/avoir`, "Créer un avoir fournisseur (brouillon) sur cette facture ?", true)}>Créer un avoir</button>}
        {comptable && f.estAvoir && f.statut !== "Payee" && <button className="btn d-modifier" onClick={() => setImputer(true)}>Imputer sur une facture</button>}
        {comptable && f.montantRegle === 0 && <>
          <button className="btn d-modifier" onClick={async () => {
            if (await action(() => api.post(`/achats/factures/${f.id}/brouillon`).then(() => true), setErr,
              "Remettre la facture en brouillon pour la modifier ? Ses réceptions redeviennent à facturer jusqu'à la nouvelle validation (le numéro est conservé).")) nav(`/achats/factures/${f.id}/modifier`);
          }}>Modifier</button>
          <button className="btn danger d-supprimer" onClick={async () => {
            if (await action(() => api.post(`/achats/factures/${f.id}/brouillon`).then(() => api.del(`/achats/factures/${f.id}`)).then(() => true), setErr,
              `Supprimer définitivement ${f.estAvoir ? "cet avoir" : "cette facture"} ${f.numero ?? ""} ? Ses réceptions redeviennent à facturer.`)) nav(`/achats/factures${f.estAvoir ? "?avoirs=1" : ""}`);
          }}>Supprimer</button>
          <button className="btn danger" onClick={() => go(`/achats/factures/${f.id}/annuler`, "Annuler cette facture ? Elle reste dans la liste comme annulée et ses réceptions redeviennent à facturer.")}>Annuler</button>
        </>}
        {f.statut === "Annulee" && <button className="btn danger d-supprimer" onClick={async () => {
          if (await action(() => api.del(`/achats/factures/${f.id}`).then(() => true), setErr, `Supprimer définitivement ${f.estAvoir ? "cet avoir annulé" : "cette facture annulée"} ?`)) nav(`/achats/factures${f.estAvoir ? "?avoirs=1" : ""}`);
        }}>Supprimer</button>}
      </PageHeader>
      <Erreur msg={err} />
      <div className="grille2">
        <div className="carte"><h2>Fournisseur</h2><p><Link to={`/tiers/${f.fournisseurId}`}><b>{f.fournisseur.raisonSociale}</b></Link><br />{f.fournisseur.adresse}<br />MF : {f.fournisseur.matriculeFiscal}</p>
          <p className="aide">Retenue à la source : {f.fournisseur.tauxRetenueAchat?.libelle ?? "aucune"}</p></div>
        <div className="carte"><dl className="infos">
          <dt>N° fournisseur</dt><dd><b>{f.numeroFournisseur}</b></dd><dt>Date</dt><dd>{date(f.date)}</dd><dt>Échéance</dt><dd>{date(f.dateEcheance)}</dd>
          <dt>Mode de paiement</dt><dd>{f.modePaiement?.libelle}</dd>
          {f.factureOrigine && <><dt>Sur facture</dt><dd><Link to={`/achats/factures/${f.factureOrigineId}`}>{f.factureOrigine.numero} ({f.factureOrigine.numeroFournisseur})</Link></dd></>}
          {data.receptions.length > 0 && <><dt>Réceptions</dt><dd>{data.receptions.map((r: any) => <Link key={r.id} to={`/achats/receptions/${r.id}`}>{r.numero} </Link>)}</dd></>}
          {f.notes && <><dt>Notes</dt><dd>{f.notes}</dd></>}
        </dl></div>
      </div>
      <div className="carte">
        <table className="table">
          <thead><tr><th>Désignation</th><th className="num">Qté</th><th className="num">PU HT</th><th className="num">Rem.</th><th className="num">TVA</th><th className="num">Coût réception</th><th className="num">Total HT</th></tr></thead>
          <tbody>{f.lignes.map((x: any) => <tr key={x.id}><td>{x.designation}{x.categorieCharge && <small className="aide"> · {x.categorieCharge.libelle}</small>}</td><td className="num">{x.quantite}</td><td className="num">{money(x.prixUnitaireHt)}</td>
            <td className="num">{x.remisePct || ""}</td><td className="num">{x.tauxTvaValeur} %</td><td className="num">{x.ligneReceptionId ? money(x.coutReception) : ""}</td><td className="num">{money(x.montantHt)}</td></tr>)}</tbody>
        </table>
      </div>
      <div className="grille2">
        <div className="carte">
          <h2>Règlements — reste {money(f.totalTtc - f.montantRegle)}</h2>
          {!f.estAvoir && data.retenuePrevue > 0 && f.statut !== "Payee" && <p className="aide">Retenue à opérer sur le solde : {money(data.retenuePrevue)} — net à verser {money(f.totalTtc - f.montantRegle - data.retenuePrevue)}</p>}
          <table className="table">
            <thead><tr><th>Date</th><th>Origine</th><th className="num">Brut</th><th className="num">Retenue</th><th>Certificat</th></tr></thead>
            <tbody>
              {data.imputations.map((i: any) => <tr key={i.id}><td>{date(i.date)}</td>
                <td>{i.paiementId ? `Paiement ${i.paiement}` : f.estAvoir ? `Facture ${i.facture}` : <Link to={`/achats/factures/${i.avoirId}`}>Avoir {i.avoir}</Link>}</td>
                <td className="num">{money(i.montantBrut)}</td><td className="num">{i.montantRetenue ? `${money(i.montantRetenue)} (${pct(i.tauxRetenueValeur)})` : ""}</td>
                <td>{i.certificat && <a href={`/impression/certificat/${i.certificat.id}`} target="_blank">{i.certificat.numero}</a>}</td></tr>)}
              {data.imputations.length === 0 && <tr><td colSpan={5} className="vide">Aucun règlement.</td></tr>}
            </tbody>
          </table>
        </div>
        <div className="carte totaux"><table><tbody>
          <tr className="fort"><td>Total HT</td><td className="num">{money(f.totalHt)}</td></tr>
          {data.recapTva.map((r: any) => <tr key={r.taux}><td>TVA {r.taux} % sur {money(r.base)}</td><td className="num">{money(r.montant)}</td></tr>)}
          {f.montantTimbre > 0 && <tr><td>Timbre fiscal</td><td className="num">{money(f.montantTimbre)}</td></tr>}
          <tr className="total"><td>Total TTC</td><td className="num">{money(f.totalTtc)}</td></tr>
          {f.montantRetenu > 0 && <tr><td>Retenues opérées</td><td className="num">{money(f.montantRetenu)}</td></tr>}
        </tbody></table></div>
      </div>
      <div className="grille2">
        {!f.estAvoir && data.echeances.length > 0 && (
          <div className="carte">
            <h2>Échéancier</h2>
            <table className="table">
              <thead><tr><th>Échéance</th><th className="num">Montant</th><th className="num">Réglé</th><th className="num">Reste</th></tr></thead>
              <tbody>{data.echeances.map((e: any, i: number) => (
                <tr key={i} className={e.enRetard ? "rouge" : ""}><td>{date(e.date)}{e.enRetard && " — en retard"}</td><td className="num">{money(e.montant)}</td>
                  <td className="num">{money(e.regle)}</td><td className="num">{e.reste > 0 ? money(e.reste) : "✓"}</td></tr>
              ))}</tbody>
            </table>
          </div>
        )}
        <PiecesJointes entite="FactureAchat" id={f.id} />
      </div>
      {imputer && <ImputerAvoir avoir={f} onClose={() => setImputer(false)} onDone={() => { setImputer(false); reload(); }} />}
    </>
  );
}

function ImputerAvoir({ avoir, onClose, onDone }: any) {
  const { data } = useLoad(`/achats/factures${qs({ avoirs: false, fournisseurId: avoir.fournisseurId, nonSoldees: true })}`);
  const [factureId, setFactureId] = useState<number | null>(avoir.factureOrigineId);
  const [montant, setMontant] = useState(avoir.totalTtc - avoir.montantRegle);
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre="Imputer l'avoir fournisseur" onClose={onClose}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Facture" large><select value={factureId ?? ""} onChange={(e) => setFactureId(Number(e.target.value) || null)}>
          <Options items={data?.items} label={(x) => `${x.numero} (${x.numeroFournisseur}) — reste ${money(x.reste)}`} vide="Choisir…" /></select></Field>
        <Field label="Montant"><input type="number" step="any" value={montant} onChange={(e) => setMontant(Number(e.target.value))} /></Field>
      </div>
      <div className="modal-actions"><button className="btn" onClick={onClose}>Annuler</button>
        <button className="btn primaire" onClick={async () => { if (await action(() => api.post(`/achats/factures/${avoir.id}/imputer-avoir`, { factureId, montant }).then(() => true), setErr)) onDone(); }}>Imputer</button></div>
    </Modal>
  );
}

export function PaiementsList() {
  const [f, setF] = useFiltres();
  const l = useListes();
  const { data, reload } = useLoad<any[]>(`/achats/paiements${qs(parametres(f))}`);
  const champs: ChampFiltre[] = [
    { type: "texte", cle: "numero", label: "N° de paiement" },
    { type: "tiers", cle: "fournisseurId", label: "Fournisseur", tiers: "fournisseur" },
    { type: "dates", du: "du", au: "au", label: "Date" },
    { type: "select", cle: "modePaiementId", label: "Mode", tous: "Tous modes", options: (l?.modesPaiement ?? []).map((m: any) => [String(m.id), m.libelle] as [string, string]) },
    { type: "montants", min: "montantMin", max: "montantMax", label: "Montant" },
    { type: "texte", cle: "q", label: "Recherche", placeholder: "Référence, fournisseur, n° de facture…", large: true },
  ];
  const cible = useLigneCiblee();
  const [err, setErr] = useState<string | null>(null);
  return (
    <>
      <PageHeader titre="Paiements fournisseurs">
        <Link className="btn" to="/achats/certificats">Certificats de retenue</Link>
        <Link className="btn primaire d-creer" to="/achats/paiements/nouveau">+ Paiement</Link>
      </PageHeader>
      <BarreFiltres champs={champs} f={f} setF={setF} />
      <Erreur msg={err} />
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Fournisseur</th><th>Mode</th><th>Référence</th><th>Factures</th><th className="num">Brut</th><th className="num">Retenue</th><th className="num">Net versé</th><th>Certificat</th><th></th></tr></thead>
        <tbody>
          {data?.map((p) => (
            <tr key={p.id} className={cible(p.id)}>
              <td>{p.numero}</td><td>{date(p.date)}</td><td><Link to={`/tiers/${p.fournisseurId}`}>{p.fournisseur}</Link></td><td>{p.mode}{p.compte && <small className="aide" style={{ display: "block" }}>{p.compte}</small>}</td><td>{p.reference}</td>
              <td>{p.factures.map((n: string, i: number) => <span key={i}>{i > 0 && ", "}{p.factureIds?.[i] ? <Link to={`/achats/factures/${p.factureIds[i]}`}>{n}</Link> : n}</span>)}</td><td className="num">{money(p.montantBrut)}</td><td className="num">{p.montantRetenue ? money(p.montantRetenue) : ""}</td><td className="num"><b>{money(p.montantNet)}</b></td>
              <td>{p.certificatId && <a href={`/impression/certificat/${p.certificatId}`} target="_blank">{p.certificat}</a>}</td>
              <td><button className="btn lien" title="Supprimer" onClick={async () => {
                if (await action(() => api.del(`/achats/paiements/${p.id}`).then(() => true), setErr, "Supprimer ce paiement ? Les factures redeviendront dues et le certificat de retenue sera annulé.")) reload();
              }}>✕</button></td>
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}

export function PaiementForm() {
  const [sp] = useSearchParams();
  const nav = useNavigate();
  const l = useListes();
  const [fr, setFr] = useState<any>(null);
  const [p, setP] = useState<any>({ fournisseurId: null, date: today(), modePaiementId: null, tauxRetenueId: null, sansRetenue: false, reference: "", compteBanqueId: null, dateEcheance: null, notes: "" });
  const [factures, setFactures] = useState<any[]>([]);
  const [imp, setImp] = useState<Record<number, { brut: number; retenue: number }>>({});
  const [err, setErr] = useState<string | null>(null);
  const b = bind(p, setP);
  const mode = l?.modesPaiement?.find((m: any) => m.id === p.modePaiementId);
  const comptes: any[] = l?.comptesBanque ?? [];
  // Chèque, virement, traite : compte bancaire de la société proposé (le seul, s'il n'y en a qu'un)
  useEffect(() => {
    if (mode && !mode.especes && p.compteBanqueId == null && comptes.length === 1) setP((x: any) => ({ ...x, compteBanqueId: comptes[0].id }));
    if (mode?.especes && p.compteBanqueId != null) setP((x: any) => ({ ...x, compteBanqueId: null }));
    /* eslint-disable-next-line */
  }, [p.modePaiementId, comptes.length]);

  async function retenue(fid: number, brut: number, tauxId: number | null, sans: boolean, totalPaiement: number) {
    if (sans || brut <= 0) return 0;
    return (await api.get(`/achats/retenue${qs({ factureId: fid, brut, tauxRetenueId: tauxId, totalPaiement })}`)).retenue as number;
  }
  /** Retenue de chaque facture : le seuil s'apprécie sur la facture ou sur le total brut du paiement. */
  async function calculer(lignes: Record<string, { brut: number }>, tauxId: number | null, sans: boolean) {
    const total = Object.values(lignes).reduce((s, x) => s + x.brut, 0);
    const n: any = {};
    for (const [fid, x] of Object.entries(lignes)) n[fid] = { brut: x.brut, retenue: await retenue(Number(fid), x.brut, tauxId, sans, total) };
    setImp(n);
  }
  async function choisir(t: any) {
    const tr = (await api.get(`/tiers/${t.id}`)).tier;
    setFr(tr);
    const fs = (await api.get(`/achats/factures${qs({ avoirs: false, fournisseurId: tr.id, nonSoldees: true })}`)).items
      .sort((a: any, b: any) => (a.dateEcheance ?? "").localeCompare(b.dateEcheance ?? ""));
    setFactures(fs);
    setP((x: any) => ({ ...x, fournisseurId: tr.id, modePaiementId: tr.modePaiementId ?? x.modePaiementId, tauxRetenueId: tr.tauxRetenueAchatId }));
    const n: any = {};
    const cible = Number(sp.get("factureId"));
    for (const f of fs.filter((x: any) => x.id === cible)) n[f.id] = { brut: f.reste };
    await calculer(n, tr.tauxRetenueAchatId, false);
  }
  useEffect(() => { const id = sp.get("fournisseurId"); if (id) choisir({ id: Number(id) }); /* eslint-disable-next-line */ }, []);

  async function maj(f: any, brut: number | null) {
    const n: any = { ...imp };
    if (brut == null) delete n[f.id]; else n[f.id] = { brut };
    await calculer(n, p.tauxRetenueId, p.sansRetenue);
  }
  async function recalculer(patch: any) {
    const np = { ...p, ...patch };
    setP(np);
    await calculer(imp, np.tauxRetenueId, np.sansRetenue);
  }
  const brut = Object.values(imp).reduce((s, x) => s + x.brut, 0);
  const ret = Object.values(imp).reduce((s, x) => s + x.retenue, 0);

  async function valider() {
    const imputations = Object.entries(imp).map(([fid, x]) => ({ factureId: Number(fid), montantBrut: x.brut }));
    if (!imputations.length) return setErr("Sélectionnez au moins une facture.");
    const r = await action(() => api.post("/achats/paiements", { ...p, imputations }), setErr,
      `Enregistrer le paiement ? Net à verser ${money(brut - ret)}${ret > 0 ? `, retenue ${money(ret)} (un certificat sera émis)` : ""}.`);
    if (!r) return;
    if (r.certificatId) window.open(`/impression/certificat/${r.certificatId}`, "_blank");
    nav("/achats/paiements");
  }

  return (
    <>
      <PageHeader titre="Paiement fournisseur">
        <button className="btn" onClick={() => nav(-1)}>Annuler</button>
        <button className="btn primaire" onClick={valider}>Enregistrer le paiement</button>
      </PageHeader>
      <Erreur msg={err} />
      <div className="carte form-grille">
        <Field label="Fournisseur *" large><TierPicker type="fournisseur" value={p.fournisseurId} label={fr ? `${fr.code} — ${fr.raisonSociale}` : ""} onChange={choisir} /></Field>
        <Field label="Date"><input {...b.date("date")} /></Field>
        <Field label="Mode de paiement *"><select {...b.select("modePaiementId")}><Options items={l?.modesPaiement} vide="Choisir…" /></select></Field>
        <Field label="Référence (n° chèque, virement…)"><input {...b.text("reference")} /></Field>
        <ChoixCaisse modeId={p.modePaiementId} value={p.caisseId ?? null} onChange={(id) => setP((x: any) => ({ ...x, caisseId: id }))} />
        {mode && !mode.especes && <>
          <Field label="Compte bancaire débité *" aide={comptes.length === 0 ? "Aucun compte déclaré : Paramétrage › Comptes bancaires de la société" : undefined}>
            <select value={p.compteBanqueId ?? ""} onChange={(e) => setP({ ...p, compteBanqueId: e.target.value ? Number(e.target.value) : null })}>
              <option value="">Choisir…</option>
              {comptes.map((c) => <option key={c.id} value={c.id}>{c.libelle}{c.banque ? ` — ${c.banque}` : ""}{c.rib ? ` · ${c.rib}` : ""}</option>)}
            </select>
          </Field>
          <Field label="Échéance (chèque / effet)"><input {...b.date("dateEcheance")} /></Field>
        </>}
        <Field label="Retenue à la source">
          <select value={p.tauxRetenueId ?? ""} disabled={p.sansRetenue} onChange={(e) => recalculer({ tauxRetenueId: e.target.value ? Number(e.target.value) : null })}>
            <Options items={l?.retenues} vide="Aucune" /></select>
        </Field>
        <div className="field checks"><span>Exonération</span><label><input type="checkbox" checked={p.sansRetenue} onChange={(e) => recalculer({ sansRetenue: e.target.checked })} /> Fournisseur dispensé (attestation)</label></div>
      </div>
      {fr && (
        <div className="carte">
          <table className="table edit">
            <thead><tr><th></th><th>Facture</th><th>N° fournisseur</th><th>Échéance</th><th className="num">TTC</th><th className="num">Reste</th><th style={{ width: 130 }}>Montant brut réglé</th><th className="num">Retenue</th><th className="num">Net</th></tr></thead>
            <tbody>
              {factures.map((f) => (
                <tr key={f.id}>
                  <td><input type="checkbox" checked={!!imp[f.id]} onChange={(e) => maj(f, e.target.checked ? f.reste : null)} /></td>
                  <td><Link to={`/achats/factures/${f.id}`}>{f.numero}</Link></td><td>{f.numeroFournisseur}</td><td>{date(f.dateEcheance)}</td>
                  <td className="num">{money(f.totalTtc)}</td><td className="num">{money(f.reste)}</td>
                  <td>{imp[f.id] && <input type="number" step="any" value={imp[f.id].brut} onChange={(e) => maj(f, Number(e.target.value))} />}</td>
                  <td className="num">{imp[f.id]?.retenue ? money(imp[f.id].retenue) : ""}</td>
                  <td className="num">{imp[f.id] ? money(imp[f.id].brut - imp[f.id].retenue) : ""}</td>
                </tr>
              ))}
              {factures.length === 0 && <tr><td colSpan={9} className="vide">Aucune facture à régler pour ce fournisseur.</td></tr>}
            </tbody>
            <tfoot><tr><td colSpan={6}>Totaux</td><td className="num">{money(brut)}</td><td className="num">{money(ret)}</td><td className="num"><b>{money(brut - ret)}</b></td></tr></tfoot>
          </table>
          <p className="aide">La retenue s'applique si le TTC de la facture ou le total brut du paiement atteint le seuil du taux ; elle est calculée sur la part réglée (base TTC, HT ou TVA selon le paramétrage).</p>
        </div>
      )}
    </>
  );
}

export function Certificats() {
  const { data } = useLoad<any[]>("/achats/certificats");
  return (
    <>
      <PageHeader titre="Certificats de retenue à la source émis">
        <Link className="btn" to="/achats/declaration-retenues">Déclaration mensuelle</Link>
      </PageHeader>
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Bénéficiaire</th><th>Identifiant</th><th className="num">Brut</th><th className="num">Retenue</th><th className="num">Net servi</th><th></th></tr></thead>
        <tbody>
          {data?.map((c) => (
            <tr key={c.id} className={c.annule ? "inactif" : ""}>
              <td><a href={`/impression/certificat/${c.id}`} target="_blank" rel="noreferrer">{c.numero}</a></td><td>{date(c.date)}</td><td>{c.beneficiaireNom}</td><td>{c.beneficiaireIdentifiant}</td>
              <td className="num">{money(c.montantBrut)}</td><td className="num">{money(c.montantRetenue)}</td><td className="num">{money(c.montantNet)}</td>
              <td>{c.annule ? <Badge statut="Annule" libelle="Annulé" /> : <a className="btn petit" href={`/impression/certificat/${c.id}`} target="_blank">Imprimer</a>}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}

export function DeclarationRetenues() {
  const d0 = new Date();
  const [per, setPer] = useState({ annee: d0.getFullYear(), mois: d0.getMonth() + 1 });
  const { data } = useLoad(`/achats/etat-retenues${qs(per)}`);
  return (
    <>
      <PageHeader titre="Retenues à la source opérées — état mensuel">
        <a className="btn" href={`/api/achats/etat-retenues.csv${qs(per)}`}>Exporter CSV</a>
        <button className="btn" onClick={() => window.print()}>Imprimer</button>
      </PageHeader>
      <Info>Récapitulatif des certificats émis sur le mois, pour préparer la déclaration mensuelle des retenues et leur reversement. Vérifiez les rubriques et taux avec votre déclaration officielle.</Info>
      <div className="filtres">
        <select value={per.mois} onChange={(e) => setPer({ ...per, mois: Number(e.target.value) })}>
          {Array.from({ length: 12 }, (_, i) => <option key={i + 1} value={i + 1}>{new Date(2000, i, 1).toLocaleDateString(locale, { month: "long" })}</option>)}
        </select>
        <input type="number" value={per.annee} style={{ width: 100 }} onChange={(e) => setPer({ ...per, annee: Number(e.target.value) })} />
      </div>
      {data && <>
        <div className="carte">
          <h2>Par nature / taux</h2>
          <table className="table">
            <thead><tr><th>Nature</th><th className="num">Taux</th><th className="num">Nb</th><th className="num">Base</th><th className="num">Brut</th><th className="num">Retenue</th></tr></thead>
            <tbody>{data.parTaux.map((x: any, i: number) => <tr key={i}><td>{x.nature}</td><td className="num">{pct(x.taux)}</td><td className="num">{x.nombre}</td>
              <td className="num">{money(x.base)}</td><td className="num">{money(x.brut)}</td><td className="num">{money(x.retenue)}</td></tr>)}</tbody>
            <tfoot><tr><td colSpan={5}>Total à reverser</td><td className="num">{money(data.total)}</td></tr></tfoot>
          </table>
        </div>
        <table className="table">
          <thead><tr><th>Certificat</th><th>Date</th><th>Bénéficiaire</th><th>Identifiant</th><th>Factures</th><th className="num">Taux</th><th className="num">Brut</th><th className="num">Retenue</th></tr></thead>
          <tbody>{data.lignes.map((x: any, i: number) => <tr key={i}><td>{x.numero}</td><td>{date(x.date)}</td><td>{x.beneficiaireNom}</td><td>{x.beneficiaireIdentifiant}</td>
            <td>{x.factures}</td><td className="num">{pct(x.taux)}</td><td className="num">{money(x.montantBrut)}</td><td className="num">{money(x.montantRetenue)}</td></tr>)}</tbody>
        </table>
      </>}
    </>
  );
}

export function DettesFournisseurs() {
  const { data } = useLoad<any[]>("/achats/dettes");
  const t = (k: string) => data?.reduce((s, x) => s + x[k], 0) ?? 0;
  return (
    <>
      <PageHeader titre="Dettes fournisseurs — balance âgée" />
      <table className="table">
        <thead><tr><th>Fournisseur</th><th className="num">Non échu</th><th className="num">1–30 j</th><th className="num">31–60 j</th><th className="num">&gt; 60 j</th><th className="num">Avoirs</th><th className="num">Solde</th></tr></thead>
        <tbody>{data?.map((x) => <tr key={x.fournisseurId}><td><Link to={`/achats/factures?fournisseurId=${x.fournisseurId}&nonSoldees=true`}>{x.fournisseur}</Link></td>
          <td className="num">{money(x.nonEchu)}</td><td className="num">{money(x.echu30)}</td><td className="num">{money(x.echu60)}</td><td className="num rouge">{x.echu90Plus ? money(x.echu90Plus) : ""}</td>
          <td className="num">{x.avoirs ? `- ${money(x.avoirs)}` : ""}</td><td className="num"><b>{money(x.total)}</b></td></tr>)}</tbody>
        <tfoot><tr><td>Total</td><td className="num">{money(t("nonEchu"))}</td><td className="num">{money(t("echu30"))}</td><td className="num">{money(t("echu60"))}</td><td className="num">{money(t("echu90Plus"))}</td><td className="num">{money(t("avoirs"))}</td><td className="num">{money(t("total"))}</td></tr></tfoot>
      </table>
    </>
  );
}
