import { useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api, qs } from "../api";
import ArticlePicker from "../components/ArticlePicker";
import TierPicker from "../components/TierPicker";
import { PERIODICITES_LOC, STATUTS_CTL, UNITES_LOC, date, money, qte, r3, today } from "../format";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, action, bind, useListes, useLoad } from "../ui";
import { STATUTS_BON, TYPES_BON } from "./BonsStock";

const badgeCtl = (s: string) => ({ EnCours: "Valide", Termine: "Paye", Annule: "Annule" } as any)[s] ?? s;
const prixUnite = (a: any, u: string) => (u === "Semaine" ? a.prixLocationSemaine : u === "Mois" ? a.prixLocationMois : a.prixLocationJour) ?? 0;

export function ContratsList() {
  const [f, setF] = useState<any>({ q: "", statut: "" });
  const { data, error } = useLoad<any[]>(`/locations${qs(f)}`, []);
  const b = bind(f, setF);
  return (
    <>
      <PageHeader titre="Contrats de location">
        <Link className="btn" to="/locations/a-facturer">Locations à facturer</Link>
        <Link className="btn primaire d-creer" to="/locations/nouveau">+ Nouveau contrat</Link>
      </PageHeader>
      <Erreur msg={error} />
      <div className="filtres">
        <input placeholder="N°, client, référence, chantier…" {...b.text("q")} />
        <select {...b.select("statut", false)}><option value="">Tous statuts</option>{Object.entries(STATUTS_CTL).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
      </div>
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Statut</th><th>Client</th><th>Dépôt</th><th>Période prévue</th><th>Facturation</th><th>Facturé jusqu'au</th><th className="num">Tarif / unité HT</th></tr></thead>
        <tbody>
          {data?.map((c) => (
            <tr key={c.id}>
              <td><Link to={`/locations/${c.id}`}>{c.numero ?? `Brouillon #${c.id}`}</Link></td><td>{date(c.date)}</td>
              <td><Badge statut={badgeCtl(c.statut)} libelle={STATUTS_CTL[c.statut]} /></td><td>{c.client}</td><td>{c.depot}</td>
              <td>{date(c.dateDebut)} → {c.dateFin ? date(c.dateFin) : "indéterminée"}</td><td>{PERIODICITES_LOC[c.periodicite]}</td>
              <td>{date(c.factureJusquau)}</td><td className="num">{money(c.montantPeriode)}</td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={9} className="vide">Aucun contrat.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

const ligneVide = () => ({ articleId: null, codeArticle: "", designation: "", quantite: 1, unite: "Jour", prixUnitaireHt: 0, remisePct: 0, tauxTvaId: null, nonRecuperable: false, numerosSerie: "" });

export function ContratForm() {
  const { id } = useParams();
  const nav = useNavigate();
  const l = useListes();
  const [c, setC] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);

  useEffect(() => {
    if (!l) return;
    if (id) api.get(`/locations/${id}`).then((r) => setC({ ...r.contrat, tierLabel: `${r.contrat.tier.code} — ${r.contrat.tier.nom}`,
      lignes: r.contrat.lignes.map((x: any) => ({ ...x, numerosSerie: x.numerosSerie ?? "" })) }));
    else {
      const depots = l.depots.filter((d: any) => d.location);
      setC({ tierId: null, date: today(), depotId: l.parametres.locationDepotId ?? depots[0]?.id ?? l.depots[0]?.id, dateDebut: today(), dateFin: null,
        periodicite: "Mensuelle", adresseChantier: "", reference: "", caution: 0, cautionRecueLe: null, cautionMode: "", remisePct: 0, modePaiementId: null,
        conditions: l.parametres.locationConditions ?? "", notes: "", lignes: [ligneVide()] });
    }
  }, [l, id]);
  if (!l || !c) return <p>Chargement…</p>;
  const b = bind(c, setC);
  const maj = (i: number, v: any) => setC((o: any) => ({ ...o, lignes: o.lignes.map((x: any, j: number) => (j === i ? { ...x, ...v } : x)) }));
  const depotsLoc = l.depots.filter((d: any) => d.location);

  function choisir(i: number, a: any) {
    const nr = c.lignes[i].nonRecuperable;
    const unite = nr ? "Forfait" : a.uniteLocation ?? "Jour";
    maj(i, { articleId: a.id, codeArticle: a.code, designation: a.designation, tauxTvaId: a.tauxTvaId, unite, article: a,
      prixUnitaireHt: nr ? a.prixVenteHt : prixUnite(a, unite) });
  }
  const cautionSuggeree = c.lignes.reduce((s: number, x: any) => s + (x.nonRecuperable ? 0 : (x.article?.cautionLocation ?? 0) * x.quantite), 0);

  async function enregistrer() {
    const saisie = { ...c, lignes: c.lignes.filter((x: any) => x.articleId || x.designation?.trim()).map((x: any) => ({ ...x, unite: x.nonRecuperable ? "Forfait" : x.unite })) };
    const r = await action(() => (c.id ? api.put(`/locations/${c.id}`, saisie) : api.post("/locations", saisie)), setErr);
    if (r) nav(`/locations/${r.id}`);
  }

  return (
    <>
      <PageHeader titre={c.id ? `Contrat ${c.numero ?? `brouillon #${c.id}`}` : "Nouveau contrat de location"}>
        <Link className="btn" to={c.id ? `/locations/${c.id}` : "/locations"}>Annuler</Link>
        <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
      </PageHeader>
      <Erreur msg={err} />
      {depotsLoc.length === 0 && <Info>Aucun dépôt n'est marqué « dépôt de location » : cochez-le sur le dépôt concerné (Articles & stock › Dépôts).</Info>}
      <div className="carte form-grille">
        <Field label="Client *" large><TierPicker value={c.tierId} label={c.tierLabel} onChange={(t) => setC({ ...c, tierId: t.id, tierLabel: `${t.code} — ${t.raisonSociale}`, modePaiementId: c.modePaiementId ?? t.modePaiementId })} /></Field>
        <Field label="Date du contrat"><input {...b.date("date")} /></Field>
        <Field label="Dépôt de location *"><select value={c.depotId ?? ""} onChange={(e) => setC({ ...c, depotId: Number(e.target.value) })}><Options items={depotsLoc.length ? depotsLoc : l.depots} vide={false} /></select></Field>
        <Field label="Début de location *"><input {...b.date("dateDebut")} /></Field>
        <Field label="Fin prévue" aide="Vide = durée indéterminée"><input type="date" value={c.dateFin ?? ""} onChange={(e) => setC({ ...c, dateFin: e.target.value || null })} /></Field>
        <Field label="Facturation"><select {...b.select("periodicite", false)}>{Object.entries(PERIODICITES_LOC).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        <Field label="Mode de paiement"><select {...b.select("modePaiementId")}><Options items={l.modesPaiement} vide="(du client)" /></select></Field>
        <Field label="Adresse du chantier / d'utilisation" large><input {...b.text("adresseChantier")} /></Field>
        <Field label="Référence client"><input {...b.text("reference")} /></Field>
        <Field label="Remise globale %"><input {...b.num("remisePct")} /></Field>
        <Field label="Caution" aide={cautionSuggeree > 0 ? `Suggérée : ${money(cautionSuggeree)}` : undefined}><input {...b.num("caution")} /></Field>
        <Field label="Caution reçue le"><input type="date" value={c.cautionRecueLe ?? ""} onChange={(e) => setC({ ...c, cautionRecueLe: e.target.value || null })} /></Field>
        <Field label="Forme de la caution"><input placeholder="chèque, espèces, traite…" {...b.text("cautionMode")} /></Field>
        <Field label="Conditions particulières" large><textarea rows={3} {...b.text("conditions")} /></Field>
        <Field label="Notes internes" large><textarea rows={2} {...b.text("notes")} /></Field>
      </div>

      <h2>Matériel et tarifs</h2>
      <table className="table lignes-saisie">
        <thead><tr><th style={{ width: 230 }}>Article</th><th>Désignation</th><th style={{ width: 80 }}>Qté</th><th>Unité de tarif</th>
          <th style={{ width: 120 }}>Prix HT / unité</th><th style={{ width: 70 }}>Rem.%</th><th>TVA</th><th title="Consommable / accessoire cédé : facturé une fois, jamais retourné">Non récup.</th><th>N° de série prévus</th><th></th></tr></thead>
        <tbody>
          {c.lignes.map((x: any, i: number) => (
            <tr key={i}>
              <td><ArticlePicker usage="vente" label={x.codeArticle ?? ""} louable={x.nonRecuperable ? undefined : true} depotId={c.depotId} onChange={(a) => choisir(i, a)} /></td>
              <td><textarea rows={1} value={x.designation} onChange={(e) => maj(i, { designation: e.target.value })} /></td>
              <td><input type="number" step="any" min={0} value={x.quantite} onChange={(e) => maj(i, { quantite: Number(e.target.value) })} /></td>
              <td>{x.nonRecuperable ? <small className="aide">vente</small> :
                <select value={x.unite} onChange={(e) => maj(i, { unite: e.target.value, prixUnitaireHt: x.article ? prixUnite(x.article, e.target.value) || x.prixUnitaireHt : x.prixUnitaireHt })}>
                  {Object.entries(UNITES_LOC).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
                </select>}</td>
              <td><input type="number" step="any" value={x.prixUnitaireHt} onChange={(e) => maj(i, { prixUnitaireHt: Number(e.target.value) })} /></td>
              <td><input type="number" step="any" value={x.remisePct} onChange={(e) => maj(i, { remisePct: Number(e.target.value) })} /></td>
              <td><select value={x.tauxTvaId ?? ""} onChange={(e) => maj(i, { tauxTvaId: e.target.value ? Number(e.target.value) : null })}><Options items={l.tva} label={(t) => `${t.taux} %`} vide="0 %" /></select></td>
              <td><input type="checkbox" checked={x.nonRecuperable} onChange={(e) => maj(i, { nonRecuperable: e.target.checked, articleId: null, codeArticle: "", designation: "", prixUnitaireHt: 0 })} /></td>
              <td><input placeholder="facultatif" value={x.numerosSerie} onChange={(e) => maj(i, { numerosSerie: e.target.value })} /></td>
              <td><button className="btn petit" onClick={() => setC({ ...c, lignes: c.lignes.filter((_: any, j: number) => j !== i) })}>✕</button></td>
            </tr>
          ))}
        </tbody>
      </table>
      <div className="actions"><button className="btn" onClick={() => setC({ ...c, lignes: [...c.lignes, ligneVide()] })}>+ Ligne</button></div>
    </>
  );
}

function Facturation({ contrat, onClose }: { contrat: any; onClose: () => void }) {
  const nav = useNavigate();
  const [p, setP] = useState<any>({ du: null, au: null });
  const [err, setErr] = useState<string | null>(null);
  const { data: ap } = useLoad<any>(`/locations/${contrat.id}/apercu-facture${qs(p)}`, [p.du, p.au]);
  useEffect(() => { if (ap && !p.du) setP({ du: ap.periode.du, au: ap.periode.au }); }, [ap]);
  async function facturer() {
    const r = await action(() => api.post(`/locations/${contrat.id}/facturer`, p), setErr);
    if (r) nav(`/documents/modifier/${r.id}`);
  }
  return (
    <Modal titre={`Facturer la location ${contrat.numero}`} onClose={onClose}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Du"><input type="date" value={p.du ?? ""} disabled={!!contrat.factureJusquau} onChange={(e) => setP({ ...p, du: e.target.value || null })} /></Field>
        <Field label="Au"><input type="date" value={p.au ?? ""} onChange={(e) => setP({ ...p, au: e.target.value || null })} /></Field>
      </div>
      {contrat.factureJusquau && <p className="aide">Déjà facturé jusqu'au {date(contrat.factureJusquau)} : la période commence le lendemain.</p>}
      <table className="table">
        <thead><tr><th>Désignation</th><th className="num">Qté</th><th>Unité</th><th className="num">PU HT</th><th className="num">Rem.</th><th className="num">Montant HT</th></tr></thead>
        <tbody>
          {ap?.lignes.map((x: any, i: number) => (
            <tr key={i}><td className="pre">{x.designation}</td><td className="num">{qte(x.quantite)}</td><td>{x.unite}</td><td className="num">{money(x.prixUnitaireHt)}</td>
              <td className="num">{x.remisePct || ""}</td><td className="num">{money(x.montantHt)}</td></tr>
          ))}
          {ap?.lignes.length === 0 && <tr><td colSpan={6} className="vide">Rien à facturer sur cette période.</td></tr>}
        </tbody>
        <tfoot><tr><td colSpan={5}>Total HT (avant remise globale {contrat.remisePct || 0} %)</td><td className="num">{money(ap?.totalHt)}</td></tr></tfoot>
      </table>
      <div className="actions">
        <button className="btn" onClick={onClose}>Fermer</button>
        <button className="btn primaire" disabled={!ap?.lignes.length} onClick={facturer}>Créer la facture (brouillon)</button>
      </div>
    </Modal>
  );
}

export function ContratView() {
  const { id } = useParams();
  const nav = useNavigate();
  const l = useListes();
  const [err, setErr] = useState<string | null>(null);
  const [facturer, setFacturer] = useState(false);
  const { data, reload } = useLoad<any>(`/locations/${id}`, [id]);
  if (!data) return <p>Chargement…</p>;
  const c = data.contrat, s = data.suivi;
  const suivi = (lid: number) => s.lignes.find((x: any) => x.id === lid) ?? {};
  const chez = s.lignes.reduce((t: number, x: any) => t + x.chezClient, 0);
  const go = async (url: string, conf: string, body?: any, redirect?: (r: any) => string) => {
    const r = await action(() => api.post(url, body), setErr, conf);
    if (r && redirect) nav(redirect(r)); else if (r) reload();
  };
  const tva = (tid: number | null) => l?.tva.find((t: any) => t.id === tid)?.taux ?? 0;
  const tarifPeriode = c.lignes.filter((x: any) => !x.nonRecuperable).reduce((t: number, x: any) => t + r3(x.quantite * x.prixUnitaireHt * (1 - x.remisePct / 100)), 0);

  return (
    <>
      <PageHeader titre={<>Contrat de location {c.numero ?? `(brouillon #${c.id})`} <Badge statut={badgeCtl(c.statut)} libelle={STATUTS_CTL[c.statut]} /></>}>
        <Link className="btn" to="/locations">← Liste</Link>
        <a className="btn" href={`/impression/contrat-location/${c.id}`} target="_blank">Imprimer le contrat</a>
        {["Brouillon", "EnCours"].includes(c.statut) && <Link className="btn d-modifier" to={`/locations/modifier/${c.id}`}>Modifier</Link>}
        {c.statut === "Brouillon" && <>
          <button className="btn danger d-supprimer" onClick={async () => { if (await action(() => api.del(`/locations/${c.id}`).then(() => true), setErr, "Supprimer ce brouillon ?")) nav("/locations"); }}>Supprimer</button>
          <button className="btn primaire d-modifier" onClick={() => go(`/locations/${c.id}/valider`, "Valider le contrat ? Il reçoit son numéro et le matériel peut sortir.")}>Valider le contrat</button>
        </>}
        {c.statut === "EnCours" && <>
          <button className="btn primaire d-modifier" onClick={() => go(`/locations/${c.id}/bon-sortie`, "", undefined, (r) => `/stock/bons/modifier/${r.id}`)}>Bon de location (sortie)</button>
          {chez > 0 && <button className="btn d-modifier" onClick={() => go(`/locations/${c.id}/bon-retour`, "", undefined, (r) => `/stock/bons/modifier/${r.id}`)}>Bon de retour</button>}
          <button className="btn primaire d-modifier" onClick={() => setFacturer(true)}>Facturer une période</button>
          <button className="btn" onClick={() => {
            const d = window.prompt("Clôturer le contrat. Date de restitution de la caution (AAAA-MM-JJ, vide si aucune) :", c.caution > 0 ? today() : "");
            if (d !== null) go(`/locations/${c.id}/cloturer`, "", { restitutionCaution: d || null });
          }}>Clôturer</button>
          {s.bons.every((b: any) => ["Brouillon", "Annule"].includes(b.statut)) && <button className="btn danger" onClick={() => go(`/locations/${c.id}/annuler`, "Annuler ce contrat ?")}>Annuler</button>}
        </>}
      </PageHeader>
      <Erreur msg={err} />
      {facturer && <Facturation contrat={c} onClose={() => { setFacturer(false); reload(); }} />}
      <div className="kpis petit">
        <div className="kpi"><span>Articles chez le client</span><b>{qte(chez)}</b></div>
        <div className="kpi"><span>Tarif cumulé / unité HT</span><b>{money(tarifPeriode)}</b></div>
        <div className="kpi"><span>Facturé jusqu'au</span><b>{c.factureJusquau ? date(c.factureJusquau) : "—"}</b></div>
        <div className="kpi"><span>Total facturé TTC</span><b>{money(s.factures.reduce((t: number, f: any) => t + f.totalTtc, 0))}</b></div>
        <div className="kpi"><span>Caution</span><b>{money(c.caution)}</b></div>
      </div>
      <div className="grille2">
        <div className="carte">
          <h2>Client</h2>
          <p><Link to={`/tiers/${c.tier.id}`}><b>{c.tier.nom}</b></Link><br />{c.tier.adresse}<br />{c.tier.matriculeFiscal} {c.tier.telephone && ` · ${c.tier.telephone}`}</p>
          {c.adresseChantier && <p>Chantier / utilisation : <b>{c.adresseChantier}</b></p>}
        </div>
        <div className="carte">
          <h2>Contrat</h2>
          <table><tbody>
            <tr><td>Période prévue</td><td>{date(c.dateDebut)} → {c.dateFin ? date(c.dateFin) : "indéterminée"}</td></tr>
            <tr><td>Facturation</td><td>{PERIODICITES_LOC[c.periodicite]}</td></tr>
            <tr><td>Dépôt</td><td>{c.depot}</td></tr>
            {c.reference && <tr><td>Référence</td><td>{c.reference}</td></tr>}
            {c.caution > 0 && <tr><td>Caution</td><td>{money(c.caution)} {c.cautionMode} {c.cautionRecueLe && `reçue le ${date(c.cautionRecueLe)}`} {c.cautionRestitueeLe && `· restituée le ${date(c.cautionRestitueeLe)}`}</td></tr>}
            {c.remisePct > 0 && <tr><td>Remise globale</td><td>{c.remisePct} %</td></tr>}
          </tbody></table>
        </div>
      </div>

      <h2>Matériel</h2>
      <table className="table">
        <thead><tr><th>Code</th><th>Désignation</th><th>Tarif</th><th className="num">Prévu</th><th className="num">Sorti</th><th className="num">Retourné</th><th className="num">Chez le client</th><th className="num">TVA</th></tr></thead>
        <tbody>
          {c.lignes.map((x: any) => {
            const t = suivi(x.id);
            return (
              <tr key={x.id}>
                <td>{x.articleId ? <Link to={`/articles/${x.articleId}`}>{x.codeArticle}</Link> : x.codeArticle}</td>
                <td>{x.designation}{x.nonRecuperable && <> <span className="badge b-orange">non récupérable</span></>}{x.numerosSerie && <small> · {x.numerosSerie}</small>}</td>
                <td>{money(x.prixUnitaireHt)} / {x.nonRecuperable ? "unité" : UNITES_LOC[x.unite].toLowerCase()}{x.remisePct ? ` (−${x.remisePct} %)` : ""}</td>
                <td className="num">{qte(x.quantite)}</td><td className="num">{qte(t.sorti)}</td><td className="num">{x.nonRecuperable ? "—" : qte(t.retourne)}</td>
                <td className="num"><b>{x.nonRecuperable ? "—" : qte(t.chezClient)}</b></td><td className="num">{tva(x.tauxTvaId)} %</td>
              </tr>
            );
          })}
        </tbody>
      </table>

      <div className="grille2">
        <div>
          <h2>Bons de location et de retour</h2>
          <table className="table">
            <thead><tr><th>Bon</th><th>Date</th><th>Statut</th><th className="num">Qté</th></tr></thead>
            <tbody>
              {s.bons.map((b: any) => (
                <tr key={b.id}><td><Link to={`/stock/bons/voir/${b.id}`}>{TYPES_BON[b.type]} {b.numero ?? `(brouillon #${b.id})`}</Link></td><td>{date(b.date)}</td>
                  <td><Badge statut={b.statut} libelle={STATUTS_BON[b.statut]} /></td><td className="num">{qte(b.quantite)}</td></tr>
              ))}
              {s.bons.length === 0 && <tr><td colSpan={4} className="vide">Aucun bon.</td></tr>}
            </tbody>
          </table>
        </div>
        <div>
          <h2>Factures de location</h2>
          <table className="table">
            <thead><tr><th>Facture</th><th>Période</th><th className="num">HT</th><th className="num">TTC</th></tr></thead>
            <tbody>
              {s.factures.map((f: any) => (
                <tr key={f.id}><td><Link to={`/documents/voir/${f.id}`}>{f.numero ?? "brouillon"}</Link></td><td>{date(f.du)} → {date(f.au)}</td>
                  <td className="num">{money(f.montantHt)}</td><td className="num">{money(f.totalTtc)}</td></tr>
              ))}
              {s.factures.length === 0 && <tr><td colSpan={4} className="vide">Aucune facture.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>
      {(c.conditions || c.notes) && <div className="carte">{c.conditions && <p className="pre">{c.conditions}</p>}{c.notes && <p className="pre aide">{c.notes}</p>}</div>}
    </>
  );
}

export function LocationsAFacturer() {
  const nav = useNavigate();
  const [d, setD] = useState(today());
  const [sel, setSel] = useState<number[]>([]);
  const [err, setErr] = useState<string | null>(null);
  const [res, setRes] = useState<any>(null);
  const { data, reload } = useLoad<any[]>(`/locations/a-facturer${qs({ date: d })}`, [d]);
  async function facturer() {
    const r = await action(() => api.post("/locations/facturer-echus", sel), setErr, `Créer ${sel.length} facture(s) de location (brouillons) ?`);
    if (r) { setRes(r); setSel([]); reload(); }
  }
  return (
    <>
      <PageHeader titre="Locations à facturer">
        {sel.length > 0 && <button className="btn primaire" onClick={facturer}>Facturer la sélection ({sel.length})</button>}
      </PageHeader>
      <Info>Contrats en cours dont la période de facturation (mois, semaine, jour, fin de contrat) est échue à la date choisie. Chaque contrat donne un brouillon de facture à vérifier puis valider.</Info>
      <Erreur msg={err} />
      {res && <Info>{res.faites.length} facture(s) créée(s){res.faites.length > 0 && <> — <Link to="/documents/factures?statut=Brouillon">voir les brouillons</Link></>}. {res.erreurs.join(" · ")}</Info>}
      <div className="filtres"><label>Échues au <input type="date" value={d} onChange={(e) => setD(e.target.value)} /></label></div>
      <table className="table">
        <thead><tr><th><input type="checkbox" checked={!!data?.length && sel.length === data.length} onChange={(e) => setSel(e.target.checked ? data!.map((x) => x.id) : [])} /></th>
          <th>Contrat</th><th>Client</th><th>Facturation</th><th>Période</th><th className="num">Montant HT</th><th></th></tr></thead>
        <tbody>
          {data?.map((x) => (
            <tr key={x.id}>
              <td><input type="checkbox" checked={sel.includes(x.id)} onChange={(e) => setSel(e.target.checked ? [...sel, x.id] : sel.filter((i) => i !== x.id))} /></td>
              <td><Link to={`/locations/${x.id}`}>{x.numero}</Link></td><td>{x.client}</td><td>{PERIODICITES_LOC[x.periodicite]}</td>
              <td>{date(x.periode.du)} → {date(x.periode.au)}</td><td className="num">{money(x.totalHt)}</td>
              <td><button className="btn petit d-modifier" onClick={async () => { const r = await action(() => api.post(`/locations/${x.id}/facturer`, {}), setErr); if (r) nav(`/documents/modifier/${r.id}`); }}>Facturer</button></td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={7} className="vide">Rien à facturer à cette date.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

export function MaterielChezClients() {
  const { data } = useLoad<any[]>("/locations/chez-clients");
  return (
    <>
      <PageHeader titre="Matériel en location chez les clients" />
      <Info>Stock du dépôt technique « Matériel en location chez les clients » : le matériel loué y reste valorisé jusqu'à son retour. Le détail par contrat figure sur chaque contrat.</Info>
      <table className="table">
        <thead><tr><th>Code</th><th>Désignation</th><th className="num">Quantité louée</th></tr></thead>
        <tbody>
          {data?.map((x) => <tr key={x.articleId}><td><Link to={`/articles/${x.articleId}`}>{x.code}</Link></td><td>{x.designation}</td><td className="num">{qte(x.quantite)}</td></tr>)}
          {data?.length === 0 && <tr><td colSpan={3} className="vide">Aucun matériel en location.</td></tr>}
        </tbody>
      </table>
    </>
  );
}
