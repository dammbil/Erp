import { useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { api, qs } from "../api";
import { date, money, qte, today } from "../format";
import { usePeut } from "../App";
import { action, Erreur, Field, Info, Modal, Options, useListes, useLoad } from "../ui";
import PiecesJointes from "../components/PiecesJointes";

/**
 * Marché du chantier : bordereau des prix (BPU / DQE) et avenants, situations de travaux facturées au client
 * (avance, pénalités, retenue de garantie), réception provisoire / définitive avec réserves, cautions bancaires.
 */
export type OngletMarche = "marche" | "situations" | "reception" | "cautions";
export const ONGLETS_MARCHE: Record<OngletMarche, string> = { marche: "Marché et avenants", situations: "Situations de travaux", reception: "Réception et réserves", cautions: "Cautions" };

type Poste = { id: number; lotId?: number | null; avenantId?: number | null; ordre: number; numero: string; designation: string; unite: string; quantiteMarche: number; prixUnitaireHt: number; montantHt: number; debourseUnitaireHt: number; ouvrageId?: number | null; version: number };
type LigneSit = { posteId: number; quantiteCumulee: number; quantitePrecedente: number; prixUnitaireHt: number; montantCumuleHt: number; montantPrecedentHt: number; montantMoisHt: number };
type Situation = { id: number; numero: number; date: string; au: string; statut: "Brouillon" | "Validee" | "Annulee"; cumulHt: number; precedentHt: number; travauxHt: number; remboursementAvanceHt: number; penalitesHt: number; coefficientRevision: number; revisionHt: number; revisionProvisoire: boolean; netHt: number; tauxTva: number; tvaMontant: number; ttc: number; retenueGarantiePct: number; retenueGarantie: number; netAPayer: number; notes?: string; version: number; motifAnnulation?: string; facture?: { id: number; numero?: string; statut: string; totalTtc: number; montantRegle: number } | null; lignes: LigneSit[] };
type Marche = {
  id: number; numero: string; statut: string; version: number; montantMarcheHt: number; dateDebut: string; dateFinPrevue: string; tauxTvaId?: number | null; tauxTva: number;
  retenueGarantiePct: number; avancePct: number; avanceMontantHt: number; penaliteJourHt: number; penalitePlafondPct: number;
  dateReceptionProvisoire?: string | null; receptionAvecReserves: boolean; dateReceptionDefinitive?: string | null;
  revisionActive: boolean; finContractuelle: string; joursRetard: number;
  avance?: { id: number; numero?: string; statut: string; totalTtc: number; montantRegle: number } | null;
  postes: Poste[]; avenants: { id: number; numero: number; date: string; objet: string; notes?: string; version: number; montantHt: number }[];
  situations: Situation[];
  cumuls: { marcheHt: number; baseHt: number; avenantsHt: number; executeHt: number; executePct: number; resteAFacturerHt: number; avanceRembourseeHt: number; avanceRestanteHt: number; penalitesHt: number; retenuesGarantie: number; netFactureTtc: number; penalitesProposeesHt: number };
  reserves: { id: number; lotId?: number | null; description: string; localisation?: string; intervenant?: string; constateeLe: string; echeance?: string | null; leveeLe?: string | null; leveePar?: string; notes?: string; version: number }[];
  cautions: { id: number; type: string; banque: string; numero?: string; montant: number; dateEmission: string; dateEcheance?: string | null; restitueeLe?: string | null; notes?: string; version: number }[];
};
type Lot = { id: number; code: string; libelle: string };
type OuvrageListe = { id: number; code: string; designation: string; unite: string; coefficientVente: number; debourseSecHt: number; prixVenteHt: number };

const STATUTS_SIT: Record<string, string> = { Brouillon: "Brouillon", Validee: "Validée", Annulee: "Annulée" };
const TYPES_CAUTION: Record<string, string> = { Soumission: "Provisoire (soumission)", Definitive: "Définitive (bonne exécution)", RestitutionAvance: "Restitution d'avance", RetenueGarantie: "Retenue de garantie", Autre: "Autre" };
const STATUTS_DOC: Record<string, string> = { Brouillon: "brouillon", Valide: "validée", PayePartiel: "payée en partie", Paye: "payée", Annule: "annulée" };
const n3 = (v: any) => Math.round(Number(v || 0) * 1000) / 1000;
const ferme = (s: string) => s === "Termine" || s === "Annule";

function LienFacture({ f }: { f?: { id: number; numero?: string; statut: string } | null }) {
  if (!f) return null;
  return f.numero ? <Link to={`/documents/voir/${f.id}`} data-no-i18n>{f.numero}</Link> : <Link to={`/documents/voir/${f.id}`}>Brouillon</Link>;
}

export function OngletsMarche({ onglet, chantierId, lots, onChange }: { onglet: OngletMarche; chantierId: number; lots: Lot[]; onChange: () => void }) {
  const r = useLoad<Marche>(`/btp/chantiers/${chantierId}/marche`);
  const [err, setErr] = useState<string | null>(null);
  const m = r.data;
  const recharger = () => { r.reload(); onChange(); };
  if (!m) return <><Erreur msg={r.error} />{!r.error && <p className="aide">Chargement…</p>}</>;
  return <>
    <Erreur msg={err} />
    {onglet === "marche" && <Bordereau m={m} lots={lots} setErr={setErr} recharger={recharger} />}
    {onglet === "situations" && <Situations m={m} setErr={setErr} recharger={recharger} />}
    {onglet === "reception" && <Reception m={m} lots={lots} setErr={setErr} recharger={recharger} />}
    {onglet === "cautions" && <Cautions m={m} setErr={setErr} recharger={recharger} />}
  </>;
}

type P = { m: Marche; setErr: (e: string | null) => void; recharger: () => void };

// ───────────── Marché : conditions, bordereau, avenants ─────────────

function Bordereau({ m, lots, setErr, recharger }: P & { lots: Lot[] }) {
  const peut = usePeut();
  const l = useListes();
  const modif = !ferme(m.statut) && peut("btp", "modifier");
  const creer = !ferme(m.statut) && peut("btp", "creer");
  const [cond, setCond] = useState<any>(null);
  const [poste, setPoste] = useState<any>(null);
  const [biblio, setBiblio] = useState<any>(null);
  const [avenant, setAvenant] = useState<any>(null);
  const [imp, setImp] = useState<string | null>(null);
  const executes = useMemo(() => {
    const q: Record<number, number> = {};
    for (const s of m.situations) if (s.statut === "Validee") for (const x of s.lignes) q[x.posteId] = x.quantiteCumulee;
    return q;
  }, [m.situations]);
  const groupes = [{ id: null as number | null, titre: "Marché de base", total: m.cumuls.baseHt }, ...m.avenants.map((a) => ({ id: a.id as number | null, titre: `Avenant n° ${a.numero} — ${a.objet}`, total: a.montantHt }))];
  const lotDe = (id?: number | null) => lots.find((x) => x.id === id)?.code ?? "";
  const avanceActive = m.avance && m.avance.statut !== "Annule";
  return <>
    <div className="btp-kpis">
      <div className="kpi"><span>Montant du marché HT</span><b>{money(m.cumuls.marcheHt)}</b><small>{m.avenants.length ? `dont avenants ${money(m.cumuls.avenantsHt)}` : "bordereau des prix"}</small></div>
      <div className="kpi"><span>Exécuté (situations validées)</span><b>{money(m.cumuls.executeHt)}</b><small>{`${m.cumuls.executePct} % du marché`}</small></div>
      <div className="kpi"><span>Reste à facturer HT</span><b>{money(m.cumuls.resteAFacturerHt)}</b></div>
      <div className="kpi"><span>Retenues de garantie</span><b>{money(m.cumuls.retenuesGarantie)}</b><small>{m.dateReceptionDefinitive ? `exigibles depuis le ${date(m.dateReceptionDefinitive)}` : "restituées à la réception définitive"}</small></div>
    </div>
    <div className="carte">
      <div className="btp-section-head"><h2>Conditions du marché</h2>{modif && <button className="btn" onClick={() => setCond({ tauxTvaId: m.tauxTvaId ?? "", retenueGarantiePct: m.retenueGarantiePct, avancePct: m.avancePct, penaliteJourHt: m.penaliteJourHt, penalitePlafondPct: m.penalitePlafondPct })}>Modifier les conditions</button>}</div>
      <dl className="btp-facts">
        <div><dt>TVA des situations</dt><dd>{m.tauxTvaId ? `${m.tauxTva} %` : "non renseignée"}</dd></div>
        <div><dt>Retenue de garantie</dt><dd>{`${m.retenueGarantiePct} % du TTC`}</dd></div>
        <div><dt>Avance de démarrage</dt><dd>{m.avancePct ? `${m.avancePct} % — ${money(m.avanceMontantHt || m.montantMarcheHt * m.avancePct / 100)} HT` : "aucune"}</dd></div>
        <div><dt>Pénalités de retard</dt><dd>{m.penaliteJourHt ? `${money(m.penaliteJourHt)} HT / jour, plafond ${m.penalitePlafondPct} % du marché` : "aucune"}</dd></div>
      </dl>
      {m.avancePct > 0 && <div className="actions" style={{ marginTop: 12 }}>
        {avanceActive ? <span>Avance facturée : <LienFacture f={m.avance} /> ({STATUTS_DOC[m.avance!.statut] ?? m.avance!.statut}) · <span>{`remboursée ${money(m.cumuls.avanceRembourseeHt)}, reste ${money(m.cumuls.avanceRestanteHt)}`}</span></span>
          : modif && peut("factures", "creer") && <button className="btn primaire" disabled={m.montantMarcheHt <= 0} onClick={async () => {
            const x = await action(() => api.post<any>(`/btp/chantiers/${m.id}/avance/facturer`, {}), setErr, "Créer la facture (brouillon) de l'avance de démarrage ?");
            if (x) recharger();
          }}>Facturer l'avance</button>}
      </div>}
    </div>
    <div className="carte">
      <div className="btp-section-head"><div><h2>Bordereau des prix (BPU / DQE)</h2><p className="aide">Le montant du marché est la somme des postes (quantité × prix unitaire HT). Les situations se saisissent en quantités cumulées par poste.</p></div>
        <div className="actions">{creer && <><button className="btn" onClick={() => setImp("")}>Coller depuis Excel</button><button className="btn" onClick={() => setAvenant({ date: today(), objet: "" })}>+ Avenant</button><button className="btn" onClick={() => setBiblio({ ouvrageId: "", quantite: 1, numero: "", lotId: "", avenantId: "", prix: "" })}>Depuis la bibliothèque</button><button className="btn primaire" onClick={() => setPoste({ numero: "", designation: "", unite: "U", quantiteMarche: 1, prixUnitaireHt: 0, debourseUnitaireHt: 0, lotId: "", avenantId: "" })}>+ Poste</button></>}</div></div>
      {m.postes.length === 0 ? <Info>Aucun poste : saisissez le bordereau du marché (ou collez-le depuis Excel : n°, désignation, unité, quantité, prix unitaire).</Info> :
        groupes.map((g) => {
          const ps = m.postes.filter((p) => (p.avenantId ?? null) === g.id);
          const av = m.avenants.find((a) => a.id === g.id);
          if (!ps.length && !av) return null;
          return <div key={g.id ?? 0} className="btp-table-wrap">
            <h3 className="btp-inline-heading"><span data-no-i18n>{g.titre}</span>{av && <small className="aide"> · {date(av.date)}</small>}
              {av && modif && <button className="btn petit lien" onClick={() => setAvenant(av)}>Modifier</button>}
              {av && !ps.length && !ferme(m.statut) && peut("btp", "supprimer") && <button className="btn petit lien" onClick={async () => { if (await action(() => api.del(`/btp/chantiers/${m.id}/avenants/${av.id}${qs({ version: av.version })}`), setErr, "Supprimer cet avenant ?")) recharger(); }}>Supprimer</button>}</h3>
            <table className="table"><thead><tr><th>N°</th><th>Désignation</th><th>Lot</th><th>Unité</th><th className="num">Quantité</th><th className="num">P.U. HT</th><th className="num">Montant HT</th><th className="num" title="Déboursé sec unitaire de l'étude de prix">Déboursé U.</th><th className="num">Exécuté</th><th /></tr></thead>
              <tbody>{ps.map((p) => <tr key={p.id}><td data-no-i18n>{p.numero}</td><td data-no-i18n>{p.designation}</td><td data-no-i18n>{lotDe(p.lotId)}</td><td data-no-i18n>{p.unite}</td>
                <td className="num">{qte(p.quantiteMarche)}</td><td className="num">{money(p.prixUnitaireHt)}</td><td className="num">{money(p.montantHt)}</td>
                <td className="num">{p.debourseUnitaireHt ? <span title={`Coefficient ${(p.prixUnitaireHt / p.debourseUnitaireHt).toFixed(3)}`}>{money(p.debourseUnitaireHt)}</span> : "—"}</td>
                <td className="num">{executes[p.id] ? `${qte(executes[p.id])} (${Math.round(executes[p.id] / (p.quantiteMarche || 1) * 100)} %)` : "—"}</td>
                <td className="actions">{modif && <button className="btn petit" onClick={() => setPoste({ ...p, lotId: p.lotId ?? "", avenantId: p.avenantId ?? "" })}>Modifier</button>}
                  {!ferme(m.statut) && peut("btp", "supprimer") && !executes[p.id] && <button className="btn petit danger" onClick={async () => { if (await action(() => api.del(`/btp/chantiers/${m.id}/postes/${p.id}${qs({ version: p.version })}`), setErr, `Supprimer le poste ${p.numero} ?`)) recharger(); }}>✕</button>}</td></tr>)}
                <tr className="total"><td colSpan={6}>Total</td><td className="num">{money(g.total)}</td><td colSpan={3} /></tr></tbody></table>
          </div>;
        })}
    </div>
    {cond && <Modal titre="Conditions du marché" onClose={() => setCond(null)}>
      <div className="form-grille">
        <Field label="TVA des situations"><select value={cond.tauxTvaId} onChange={(e) => setCond({ ...cond, tauxTvaId: e.target.value })}><Options items={l?.tva} label={(t: any) => `${t.libelle ?? ""} ${t.taux} %`} /></select></Field>
        <Field label="Retenue de garantie (% du TTC)" aide="Usuellement 10 % ; restituée à la réception définitive"><input type="number" step="0.5" min={0} max={100} value={cond.retenueGarantiePct} onChange={(e) => setCond({ ...cond, retenueGarantiePct: e.target.value })} /></Field>
        <Field label="Avance de démarrage (% du marché)" aide="Remboursée au prorata des travaux de chaque situation"><input type="number" step="0.5" min={0} max={100} value={cond.avancePct} onChange={(e) => setCond({ ...cond, avancePct: e.target.value })} /></Field>
        <Field label="Pénalité de retard HT par jour"><input type="number" step="0.001" min={0} value={cond.penaliteJourHt} onChange={(e) => setCond({ ...cond, penaliteJourHt: e.target.value })} /></Field>
        <Field label="Plafond des pénalités (% du marché)"><input type="number" step="0.5" min={0} max={100} value={cond.penalitePlafondPct} onChange={(e) => setCond({ ...cond, penalitePlafondPct: e.target.value })} /></Field>
      </div>
      <div className="modal-actions"><button className="btn primaire" onClick={async () => {
        const x = await action(() => api.put(`/btp/chantiers/${m.id}/conditions`, { version: m.version, tauxTvaId: cond.tauxTvaId ? Number(cond.tauxTvaId) : null, retenueGarantiePct: n3(cond.retenueGarantiePct),
          avancePct: n3(cond.avancePct), penaliteJourHt: n3(cond.penaliteJourHt), penalitePlafondPct: n3(cond.penalitePlafondPct) }), setErr);
        if (x) { setCond(null); recharger(); }
      }}>Enregistrer</button></div>
    </Modal>}
    {poste && <Modal titre={poste.id ? `Poste ${poste.numero}` : "Nouveau poste"} onClose={() => setPoste(null)}>
      <div className="form-grille">
        <Field label="N° *"><input value={poste.numero} onChange={(e) => setPoste({ ...poste, numero: e.target.value })} placeholder="1.1" /></Field>
        <Field label="Unité"><input value={poste.unite} onChange={(e) => setPoste({ ...poste, unite: e.target.value })} placeholder="m², m³, ml, U, Ft" /></Field>
        <Field label="Désignation *" large><textarea rows={2} value={poste.designation} onChange={(e) => setPoste({ ...poste, designation: e.target.value })} /></Field>
        <Field label="Quantité du marché"><input type="number" step="any" min={0} value={poste.quantiteMarche} onChange={(e) => setPoste({ ...poste, quantiteMarche: e.target.value })} /></Field>
        <Field label="Prix unitaire HT"><input type="number" step="0.001" min={0} value={poste.prixUnitaireHt} onChange={(e) => setPoste({ ...poste, prixUnitaireHt: e.target.value })} /></Field>
        <Field label="Déboursé sec unitaire HT" aide="Coût prévu (étude de prix) : sert au budget du lot"><input type="number" step="0.001" min={0} value={poste.debourseUnitaireHt ?? 0} onChange={(e) => setPoste({ ...poste, debourseUnitaireHt: e.target.value })} /></Field>
        <Field label="Lot de travaux" aide="L'avancement du lot suit les situations"><select value={poste.lotId} onChange={(e) => setPoste({ ...poste, lotId: e.target.value })}><Options items={lots} label={(x: any) => `${x.code} — ${x.libelle}`} /></select></Field>
        <Field label="Avenant"><select value={poste.avenantId} onChange={(e) => setPoste({ ...poste, avenantId: e.target.value })}><option value="">Marché de base</option>{m.avenants.map((a) => <option key={a.id} value={a.id}>{`Avenant n° ${a.numero}`}</option>)}</select></Field>
      </div>
      <p className="aide">{`Montant : ${money(n3(poste.quantiteMarche) * n3(poste.prixUnitaireHt))} HT`}</p>
      <div className="modal-actions"><button className="btn primaire" onClick={async () => {
        const corps = { numero: poste.numero, designation: poste.designation, unite: poste.unite, quantiteMarche: n3(poste.quantiteMarche), prixUnitaireHt: n3(poste.prixUnitaireHt), debourseUnitaireHt: n3(poste.debourseUnitaireHt ?? 0),
          lotId: poste.lotId ? Number(poste.lotId) : null, avenantId: poste.avenantId ? Number(poste.avenantId) : null, version: poste.version ?? 0 };
        const x = await action(() => poste.id ? api.put(`/btp/chantiers/${m.id}/postes/${poste.id}`, corps) : api.post(`/btp/chantiers/${m.id}/postes`, corps), setErr);
        if (x) { setPoste(null); recharger(); }
      }}>Enregistrer</button></div>
    </Modal>}
    {biblio && <PosteBibliotheque m={m} lots={lots} s={biblio} setS={setBiblio} setErr={setErr} recharger={recharger} />}
    {avenant && <Modal titre={avenant.id ? `Avenant n° ${avenant.numero}` : "Nouvel avenant"} onClose={() => setAvenant(null)}>
      <div className="form-grille">
        <Field label="Date"><input type="date" value={avenant.date} onChange={(e) => setAvenant({ ...avenant, date: e.target.value })} /></Field>
        <Field label="Objet *" large><input value={avenant.objet} onChange={(e) => setAvenant({ ...avenant, objet: e.target.value })} placeholder="Travaux supplémentaires : …" /></Field>
        <Field label="Notes" large><textarea rows={2} value={avenant.notes ?? ""} onChange={(e) => setAvenant({ ...avenant, notes: e.target.value })} /></Field>
      </div>
      <p className="aide">Ajoutez ensuite les postes de l'avenant (bouton « + Poste », champ Avenant) : le marché est mis à jour.</p>
      <div className="modal-actions"><button className="btn primaire" onClick={async () => {
        const corps = { date: avenant.date, objet: avenant.objet, notes: avenant.notes, version: avenant.version ?? 0 };
        const x = await action(() => avenant.id ? api.put(`/btp/chantiers/${m.id}/avenants/${avenant.id}`, corps) : api.post(`/btp/chantiers/${m.id}/avenants`, corps), setErr);
        if (x) { setAvenant(null); recharger(); }
      }}>Enregistrer</button></div>
    </Modal>}
    {imp !== null && <ImportBordereau m={m} lots={lots} texte={imp} setTexte={setImp} setErr={setErr} recharger={recharger} />}
  </>;
}

/** Collage depuis Excel : n° ; désignation ; unité ; quantité ; prix unitaire HT ; code du lot (facultatif). */
function ImportBordereau({ m, lots, texte, setTexte, setErr, recharger }: P & { lots: Lot[]; texte: string; setTexte: (t: string | null) => void }) {
  const nombre = (v?: string) => Number(String(v ?? "").replace(/\s/g, "").replace(",", ".")) || 0;
  const lignes = texte.split(/\r?\n/).map((x) => x.split(/\t|;/)).filter((c) => c.length >= 2 && c[0].trim() && c[1].trim())
    .filter((c) => !/^n[°o]|^num/i.test(c[0].trim()))
    .map((c) => ({ numero: c[0].trim(), designation: c[1].trim(), unite: (c[2] ?? "U").trim() || "U", quantiteMarche: nombre(c[3]), prixUnitaireHt: n3(nombre(c[4])),
      lotId: lots.find((x) => x.code.toLowerCase() === (c[5] ?? "").trim().toLowerCase())?.id ?? null }));
  const total = lignes.reduce((t, x) => t + x.quantiteMarche * x.prixUnitaireHt, 0);
  return <Modal titre="Coller le bordereau depuis Excel" onClose={() => setTexte(null)} large>
    <p className="aide">Colonnes : N° · Désignation · Unité · Quantité · Prix unitaire HT · Code du lot (facultatif). Un n° existant (non encore situé) est mis à jour.</p>
    <textarea rows={10} style={{ width: "100%", fontFamily: "monospace" }} value={texte} onChange={(e) => setTexte(e.target.value)} placeholder={"1.1\tTerrassement en pleine masse\tm³\t250\t18,500\tGO\n1.2\tBéton de propreté\tm³\t12\t210\tGO"} />
    <p className="aide">{`${lignes.length} poste(s) reconnu(s) · ${money(total)} HT`}</p>
    <div className="modal-actions"><button className="btn primaire" disabled={!lignes.length} onClick={async () => {
      const x = await action(() => api.post<any>(`/btp/chantiers/${m.id}/postes/import`, lignes), setErr);
      if (x) { setTexte(null); recharger(); }
    }}>Importer</button></div>
  </Modal>;
}

// ───────────── Situations de travaux ─────────────

function Situations({ m, setErr, recharger }: P) {
  const peut = usePeut();
  const [edit, setEdit] = useState<any>(null);
  const [annul, setAnnul] = useState<Situation | null>(null);
  const brouillon = m.situations.find((s) => s.statut === "Brouillon");
  const possible = (m.statut === "EnCours" || m.statut === "Suspendu") && peut("btp", "creer");
  const derniere = [...m.situations].reverse().find((s) => s.statut === "Validee");
  const ouvrir = (s?: Situation) => {
    const base = s ?? derniere;
    const q: Record<number, string> = {};
    for (const p of m.postes) q[p.id] = String(base?.lignes.find((l) => l.posteId === p.id)?.quantiteCumulee ?? 0);
    setEdit(s ? { id: s.id, version: s.version, date: s.date, au: s.au, penalitesHt: s.penalitesHt, notes: s.notes ?? "", q }
      : { date: today(), au: today() < m.dateDebut ? m.dateDebut : today(), penalitesHt: m.cumuls.penalitesProposeesHt, notes: "", q });
  };
  return <>
    <div className="btp-section-head"><div><h2>Situations de travaux</h2><p className="aide">Chaque situation arrête les quantités cumulées exécutées ; le décompte déduit la situation précédente, rembourse l'avance, applique les pénalités, la TVA et la retenue de garantie. La facture client se crée depuis la situation validée.</p></div>
      {possible && !brouillon && <button className="btn primaire" disabled={!m.postes.length} title={!m.postes.length ? "Saisissez d'abord le bordereau des prix" : undefined} onClick={() => ouvrir()}>+ Nouvelle situation</button>}</div>
    {!m.postes.length && <Info>Établissez d'abord le bordereau des prix dans l'onglet « Marché et avenants ».</Info>}
    {m.joursRetard > 0 && <Info>{`Retard : ${m.joursRetard} jour(s) après la fin contractuelle du ${date(m.finContractuelle)} (délai, arrêts et prolongations des ordres de service). Pénalités proposées pour la prochaine situation : ${money(m.cumuls.penalitesProposeesHt)}.`}</Info>}
    {m.situations.length > 0 && <div className="btp-table-wrap"><table className="table">
      <thead><tr><th>N°</th><th>Arrêtée au</th><th className="num">Cumul HT</th><th className="num">Travaux du mois</th>{m.revisionActive && <th className="num">Révision</th>}<th className="num">Avance / pénalités</th><th className="num">TTC</th><th className="num">Retenue</th><th className="num">Net à payer</th><th>État</th><th>Facture</th><th /></tr></thead>
      <tbody>{m.situations.map((s) => <tr key={s.id} className={s.statut === "Annulee" ? "attenue" : ""}>
        <td>{s.numero}</td><td>{date(s.au)}</td><td className="num">{money(s.cumulHt)}</td><td className="num">{money(s.travauxHt)}</td>
        {m.revisionActive && <td className="num" title={`K = ${s.coefficientRevision}`}>{s.revisionHt ? money(s.revisionHt) : "—"}{s.revisionProvisoire && <small className="btp-cell-sub btp-warning">provisoire</small>}</td>}
        <td className="num">{s.remboursementAvanceHt || s.penalitesHt ? `−${money(s.remboursementAvanceHt + s.penalitesHt)}` : "—"}</td>
        <td className="num">{money(s.ttc)}</td><td className="num">{money(s.retenueGarantie)}</td><td className="num"><b>{money(s.netAPayer)}</b></td>
        <td>{STATUTS_SIT[s.statut]}{s.motifAnnulation && <small className="btp-cell-sub" data-no-i18n>{s.motifAnnulation}</small>}</td>
        <td style={{ whiteSpace: "nowrap" }}>{s.facture ? <><LienFacture f={s.facture} /><small className="btp-cell-sub">{STATUTS_DOC[s.facture.statut] ?? s.facture.statut}</small></> : "—"}</td>
        <td className="actions" style={{ whiteSpace: "nowrap" }}>
          <a className="btn petit" href={`/impression/btp/situation/${m.id}/${s.id}`} target="_blank" rel="noreferrer">Décompte</a>
          {s.statut === "Brouillon" && peut("btp", "modifier") && <>
            <button className="btn petit" onClick={() => ouvrir(s)}>Modifier</button>
            <button className="btn petit primaire" onClick={async () => { if (await action(() => api.post(`/btp/chantiers/${m.id}/situations/${s.id}/valider`, { version: s.version }), setErr, `Valider la situation n° ${s.numero} ? Le décompte est figé.`)) recharger(); }}>Valider</button></>}
          {s.statut === "Brouillon" && peut("btp", "supprimer") && <button className="btn petit danger" onClick={async () => { if (await action(() => api.del(`/btp/chantiers/${m.id}/situations/${s.id}${qs({ version: s.version })}`), setErr, "Supprimer ce brouillon ?")) recharger(); }}>✕</button>}
          {s.statut === "Validee" && (!s.facture || s.facture.statut === "Annule") && peut("btp", "modifier") && peut("factures", "creer") && <button className="btn petit primaire" onClick={async () => { if (await action(() => api.post(`/btp/chantiers/${m.id}/situations/${s.id}/facturer`, {}), setErr, `Créer la facture (brouillon) de la situation n° ${s.numero} ?`)) recharger(); }}>Facturer</button>}
          {s.statut === "Validee" && s === derniere && !ferme(m.statut) && peut("btp", "supprimer") && <button className="btn petit danger" onClick={() => setAnnul(s)}>Annuler</button>}
        </td></tr>)}</tbody></table></div>}
    {edit && <EditionSituation m={m} edit={edit} setEdit={setEdit} setErr={setErr} recharger={recharger} />}
    {annul && <MotifModal titre={`Annuler la situation n° ${annul.numero}`} onClose={() => setAnnul(null)} onOk={async (motif) => {
      if (await action(() => api.post(`/btp/chantiers/${m.id}/situations/${annul.id}/annuler`, { version: annul.version, motif }), setErr)) { setAnnul(null); recharger(); }
    }} />}
  </>;
}

function MotifModal({ titre, onClose, onOk }: { titre: string; onClose: () => void; onOk: (motif: string) => void }) {
  const [motif, setMotif] = useState("");
  return <Modal titre={titre} onClose={onClose}>
    <Field label="Motif *" large><textarea rows={3} value={motif} onChange={(e) => setMotif(e.target.value)} /></Field>
    <div className="modal-actions"><button className="btn danger" disabled={!motif.trim()} onClick={() => onOk(motif)}>Confirmer</button></div>
  </Modal>;
}

function EditionSituation({ m, edit, setEdit, setErr, recharger }: P & { edit: any; setEdit: (e: any) => void }) {
  const [mode, setMode] = useState<"q" | "pct">("q");
  const prec: Record<number, number> = {};
  const derniere = [...m.situations].reverse().find((s) => s.statut === "Validee" && (!edit.id || s.id !== edit.id));
  for (const l of derniere?.lignes ?? []) prec[l.posteId] = l.quantiteCumulee;
  const cumulDe = (p: Poste) => Number(String(edit.q[p.id] ?? 0).replace(",", ".")) || 0;
  const moisHt = m.postes.reduce((t, p) => t + n3(cumulDe(p) * p.prixUnitaireHt) - n3((prec[p.id] ?? 0) * p.prixUnitaireHt), 0);
  const cumulHt = m.postes.reduce((t, p) => t + n3(cumulDe(p) * p.prixUnitaireHt), 0);
  const setQ = (p: Poste, v: string) => setEdit({ ...edit, q: { ...edit.q, [p.id]: v } });
  return <Modal titre={edit.id ? "Modifier la situation" : "Nouvelle situation de travaux"} onClose={() => setEdit(null)} large>
    <div className="form-grille">
      <Field label="Travaux arrêtés au"><input type="date" value={edit.au} onChange={(e) => setEdit({ ...edit, au: e.target.value })} /></Field>
      <Field label="Date de la situation"><input type="date" value={edit.date} onChange={(e) => setEdit({ ...edit, date: e.target.value })} /></Field>
      <Field label="Pénalités de retard HT (ce décompte)" aide={m.penaliteJourHt ? `Proposées : ${money(m.cumuls.penalitesProposeesHt)} (retard au-delà du ${date(m.dateFinPrevue)})` : "Aucune pénalité prévue au marché"}>
        <input type="number" step="0.001" min={0} value={edit.penalitesHt} onChange={(e) => setEdit({ ...edit, penalitesHt: e.target.value })} /></Field>
      <Field label="Saisie">
        <select value={mode} onChange={(e) => setMode(e.target.value as any)}><option value="q">Quantités cumulées</option><option value="pct">% cumulé du poste</option></select></Field>
    </div>
    <div className="actions"><button className="btn" title="Quantités cumulées des attachements validés jusqu'à la date d'arrêté" onClick={async () => {
      const r = await action(() => api.get<Record<string, number>>(`/btp/chantiers/${m.id}/attachements/cumuls${qs({ au: edit.au })}`), setErr);
      if (!r) return;
      if (!Object.keys(r).length) { setErr("Aucun attachement validé à cette date."); return; }
      setMode("q"); setEdit({ ...edit, q: { ...edit.q, ...Object.fromEntries(Object.entries(r).map(([k, v]) => [k, String(v)])) } });
    }}>Reprendre les métrés validés</button></div>
    <div className="btp-table-wrap" style={{ maxHeight: 420, overflow: "auto" }}><table className="table">
      <thead><tr><th>N°</th><th>Désignation</th><th className="num">Qté marché</th><th className="num">Précédent</th><th className="num">{mode === "q" ? "Cumul exécuté" : "% cumulé"}</th><th className="num">Montant du mois HT</th></tr></thead>
      <tbody>{m.postes.map((p) => {
        const c = cumulDe(p); const mois = n3(c * p.prixUnitaireHt) - n3((prec[p.id] ?? 0) * p.prixUnitaireHt);
        return <tr key={p.id} className={c > p.quantiteMarche ? "ligne-erreur" : ""}><td data-no-i18n>{p.numero}</td><td data-no-i18n>{p.designation}</td><td className="num">{`${qte(p.quantiteMarche)} ${p.unite}`}</td><td className="num">{qte(prec[p.id] ?? 0)}</td>
          <td className="num">{mode === "q"
            ? <input type="number" step="any" min={0} max={p.quantiteMarche} style={{ width: 110 }} value={edit.q[p.id]} onChange={(e) => setQ(p, e.target.value)} />
            : <input type="number" step="any" min={0} max={100} style={{ width: 90 }} value={p.quantiteMarche ? Math.round(c / p.quantiteMarche * 100000) / 1000 : 0}
              onChange={(e) => setQ(p, String(Math.round(Number(e.target.value || 0) / 100 * p.quantiteMarche * 1000) / 1000))} />}</td>
          <td className="num">{money(mois)}</td></tr>;
      })}</tbody></table></div>
    <p className="aide">{`Cumul HT : ${money(cumulHt)} · travaux du mois : ${money(moisHt)} · le remboursement d'avance, la TVA et la retenue de garantie sont calculés à l'enregistrement.`}</p>
    <Field label="Notes" large><textarea rows={2} value={edit.notes} onChange={(e) => setEdit({ ...edit, notes: e.target.value })} /></Field>
    <div className="modal-actions"><button className="btn primaire" onClick={async () => {
      const corps = { date: edit.date, au: edit.au, penalitesHt: n3(edit.penalitesHt), notes: edit.notes, version: edit.version ?? 0,
        lignes: m.postes.map((p) => ({ posteId: p.id, quantiteCumulee: n3(cumulDe(p)) })) };
      const x = await action(() => edit.id ? api.put(`/btp/chantiers/${m.id}/situations/${edit.id}`, corps) : api.post(`/btp/chantiers/${m.id}/situations`, corps), setErr);
      if (x) { setEdit(null); recharger(); }
    }}>Enregistrer le brouillon</button></div>
  </Modal>;
}

// ───────────── Réception et réserves ─────────────

function Reception({ m, lots, setErr, recharger }: P & { lots: Lot[] }) {
  const peut = usePeut();
  const modif = m.statut !== "Annule" && peut("btp", "modifier");
  const [res, setRes] = useState<any>(null);
  const [rec, setRec] = useState<any>(null);
  const ouvertes = m.reserves.filter((r) => !r.leveeLe);
  const lotDe = (id?: number | null) => lots.find((x) => x.id === id)?.code ?? "";
  const definitive = !!m.dateReceptionDefinitive;
  return <>
    <div className="carte">
      <div className="btp-section-head"><h2>Réception des travaux</h2></div>
      <dl className="btp-facts">
        <div><dt>Réception provisoire</dt><dd>{m.dateReceptionProvisoire ? `${date(m.dateReceptionProvisoire)}${m.receptionAvecReserves ? " — avec réserves" : " — sans réserve"}` : "non prononcée"}</dd></div>
        <div><dt>Réception définitive</dt><dd>{m.dateReceptionDefinitive ? date(m.dateReceptionDefinitive) : "non prononcée"}</dd></div>
        <div><dt>Réserves</dt><dd>{`${ouvertes.length} ouverte(s) / ${m.reserves.length}`}</dd></div>
        <div><dt>Retenues de garantie</dt><dd>{`${money(m.cumuls.retenuesGarantie)} ${definitive ? "— exigibles" : "— restituées à la réception définitive"}`}</dd></div>
      </dl>
      {modif && <div className="actions">
        {!definitive && <button className="btn" onClick={() => setRec({ type: "provisoire", date: m.dateReceptionProvisoire ?? today(), avecReserves: m.receptionAvecReserves || ouvertes.length > 0 })}>{m.dateReceptionProvisoire ? "Modifier la réception provisoire" : "Prononcer la réception provisoire"}</button>}
        {m.dateReceptionProvisoire && !definitive && <button className="btn primaire" disabled={ouvertes.length > 0} title={ouvertes.length ? "Levez d'abord toutes les réserves" : undefined} onClick={() => setRec({ type: "definitive", date: today() })}>Prononcer la réception définitive</button>}
        {definitive && <button className="btn" onClick={async () => { if (await action(() => api.post(`/btp/chantiers/${m.id}/reception-definitive`, { version: m.version, date: null }), setErr, "Annuler la réception définitive ?")) recharger(); }}>Annuler la réception définitive</button>}
      </div>}
      {m.dateReceptionDefinitive && m.cumuls.retenuesGarantie > 0 && <Info>{`Retenue de garantie exigible : ${money(m.cumuls.retenuesGarantie)}. Elle correspond au reste dû sur les factures des situations ; relancez le client ou faites restituer la caution de retenue de garantie.`}</Info>}
    </div>
    <div className="carte">
      <div className="btp-section-head"><div><h2>Réserves</h2><p className="aide">Défauts constatés à la réception, à lever par l'intervenant avant la réception définitive. Joignez photos et procès-verbaux à chaque réserve.</p></div>
        {!definitive && m.statut !== "Annule" && peut("btp", "creer") && <button className="btn primaire" onClick={() => setRes({ description: "", constateeLe: m.dateReceptionProvisoire ?? today(), lotId: "" })}>+ Réserve</button>}</div>
      {m.reserves.length === 0 ? <p className="aide">Aucune réserve.</p> : <div className="btp-table-wrap"><table className="table">
        <thead><tr><th>Réserve</th><th>Lot</th><th>Intervenant</th><th>Constatée</th><th>Échéance</th><th>Levée</th><th /></tr></thead>
        <tbody>{m.reserves.map((r) => <tr key={r.id} className={r.leveeLe ? "attenue" : r.echeance && r.echeance < today() ? "ligne-erreur" : ""}>
          <td><span data-no-i18n>{r.description}</span>{r.localisation && <small className="btp-cell-sub" data-no-i18n>{r.localisation}</small>}</td>
          <td data-no-i18n>{lotDe(r.lotId)}</td><td data-no-i18n>{r.intervenant ?? "—"}</td><td>{date(r.constateeLe)}</td><td>{date(r.echeance) || "—"}</td>
          <td>{r.leveeLe ? date(r.leveeLe) : "—"}</td>
          <td className="actions">{!definitive && modif && <>
            {!r.leveeLe ? <button className="btn petit primaire" onClick={async () => { if (await action(() => api.post(`/btp/chantiers/${m.id}/reserves/${r.id}/lever`, { version: r.version, date: today() }), setErr)) recharger(); }}>Lever</button>
              : <button className="btn petit" onClick={async () => { if (await action(() => api.post(`/btp/chantiers/${m.id}/reserves/${r.id}/lever`, { version: r.version, date: null }), setErr, "Rouvrir cette réserve ?")) recharger(); }}>Rouvrir</button>}
            <button className="btn petit" onClick={() => setRes({ ...r, lotId: r.lotId ?? "" })}>Modifier</button></>}
            {!r.leveeLe && !definitive && peut("btp", "supprimer") && m.statut !== "Annule" && <button className="btn petit danger" onClick={async () => { if (await action(() => api.del(`/btp/chantiers/${m.id}/reserves/${r.id}${qs({ version: r.version })}`), setErr, "Supprimer cette réserve ?")) recharger(); }}>✕</button>}</td></tr>)}</tbody></table></div>}
    </div>
    {rec && <Modal titre={rec.type === "provisoire" ? "Réception provisoire" : "Réception définitive"} onClose={() => setRec(null)}>
      <div className="form-grille">
        <Field label="Date de réception"><input type="date" value={rec.date ?? ""} onChange={(e) => setRec({ ...rec, date: e.target.value })} /></Field>
        {rec.type === "provisoire" && <Field label="Avec réserves"><label><input type="checkbox" checked={rec.avecReserves} onChange={(e) => setRec({ ...rec, avecReserves: e.target.checked })} /> des réserves sont formulées</label></Field>}
      </div>
      {rec.type === "definitive" && <p className="aide">Toutes les réserves sont levées : la retenue de garantie devient exigible et les cautions peuvent être restituées.</p>}
      <div className="modal-actions">
        {rec.type === "provisoire" && m.dateReceptionProvisoire && <button className="btn" onClick={async () => { if (await action(() => api.post(`/btp/chantiers/${m.id}/reception-provisoire`, { version: m.version, date: null }), setErr, "Annuler la réception provisoire ?")) { setRec(null); recharger(); } }}>Annuler la réception</button>}
        <button className="btn primaire" onClick={async () => {
          const x = await action(() => api.post(`/btp/chantiers/${m.id}/reception-${rec.type}`, { version: m.version, date: rec.date || null, avecReserves: !!rec.avecReserves }), setErr);
          if (x) { setRec(null); recharger(); }
        }}>Enregistrer</button></div>
    </Modal>}
    {res && <Modal titre={res.id ? "Réserve" : "Nouvelle réserve"} onClose={() => setRes(null)}>
      <div className="form-grille">
        <Field label="Description *" large><textarea rows={3} value={res.description} onChange={(e) => setRes({ ...res, description: e.target.value })} /></Field>
        <Field label="Localisation"><input value={res.localisation ?? ""} onChange={(e) => setRes({ ...res, localisation: e.target.value })} placeholder="Bâtiment A, 2e étage, chambre 4" /></Field>
        <Field label="Lot"><select value={res.lotId} onChange={(e) => setRes({ ...res, lotId: e.target.value })}><Options items={lots} label={(x: any) => `${x.code} — ${x.libelle}`} /></select></Field>
        <Field label="Intervenant chargé de la levée"><input value={res.intervenant ?? ""} onChange={(e) => setRes({ ...res, intervenant: e.target.value })} placeholder="Équipe, sous-traitant…" /></Field>
        <Field label="Constatée le"><input type="date" value={res.constateeLe} onChange={(e) => setRes({ ...res, constateeLe: e.target.value })} /></Field>
        <Field label="Échéance de levée"><input type="date" value={res.echeance ?? ""} onChange={(e) => setRes({ ...res, echeance: e.target.value })} /></Field>
      </div>
      {res.id && <PiecesJointes entite="ReserveChantier" id={res.id} />}
      <div className="modal-actions"><button className="btn primaire" onClick={async () => {
        const corps = { description: res.description, constateeLe: res.constateeLe, lotId: res.lotId ? Number(res.lotId) : null, localisation: res.localisation, intervenant: res.intervenant,
          echeance: res.echeance || null, notes: res.notes, version: res.version ?? 0 };
        const x = await action(() => res.id ? api.put(`/btp/chantiers/${m.id}/reserves/${res.id}`, corps) : api.post(`/btp/chantiers/${m.id}/reserves`, corps), setErr);
        if (x) { setRes(null); recharger(); }
      }}>Enregistrer</button></div>
    </Modal>}
  </>;
}

// ───────────── Cautions ─────────────

function Cautions({ m, setErr, recharger }: P) {
  const peut = usePeut();
  const modif = m.statut !== "Annule" && peut("btp", "modifier");
  const [k, setK] = useState<any>(null);
  const actives = m.cautions.filter((x) => !x.restitueeLe);
  return <>
    <div className="btp-section-head"><div><h2>Cautions bancaires</h2><p className="aide">{`Provisoire, définitive, restitution d'avance, retenue de garantie : ${actives.length} en cours pour ${money(actives.reduce((t, x) => t + x.montant, 0))}. Demandez la mainlevée à la réception définitive.`}</p></div>
      {m.statut !== "Annule" && peut("btp", "creer") && <button className="btn primaire" onClick={() => setK({ type: "Definitive", banque: "", montant: n3(m.montantMarcheHt * 0.03), dateEmission: today() })}>+ Caution</button>}</div>
    {m.cautions.length === 0 ? <p className="aide">Aucune caution enregistrée.</p> : <div className="btp-table-wrap"><table className="table">
      <thead><tr><th>Type</th><th>Banque</th><th>N°</th><th className="num">Montant</th><th>Émise le</th><th>Échéance</th><th>Mainlevée</th><th /></tr></thead>
      <tbody>{m.cautions.map((x) => <tr key={x.id} className={x.restitueeLe ? "attenue" : x.dateEcheance && x.dateEcheance < today() ? "ligne-erreur" : ""}>
        <td>{TYPES_CAUTION[x.type] ?? x.type}</td><td data-no-i18n>{x.banque}</td><td data-no-i18n>{x.numero ?? "—"}</td><td className="num">{money(x.montant)}</td>
        <td>{date(x.dateEmission)}</td><td>{date(x.dateEcheance) || "—"}</td><td>{x.restitueeLe ? date(x.restitueeLe) : "—"}</td>
        <td className="actions">{modif && <>
          {!x.restitueeLe ? <button className="btn petit primaire" onClick={async () => { if (await action(() => api.post(`/btp/chantiers/${m.id}/cautions/${x.id}/restituer`, { version: x.version, date: today() }), setErr, "Enregistrer la mainlevée (restitution) de cette caution aujourd'hui ?")) recharger(); }}>Mainlevée</button>
            : <button className="btn petit" onClick={async () => { if (await action(() => api.post(`/btp/chantiers/${m.id}/cautions/${x.id}/restituer`, { version: x.version, date: null }), setErr)) recharger(); }}>Annuler la mainlevée</button>}
          <button className="btn petit" onClick={() => setK(x)}>Modifier</button></>}
          {peut("btp", "supprimer") && m.statut !== "Annule" && <button className="btn petit danger" onClick={async () => { if (await action(() => api.del(`/btp/chantiers/${m.id}/cautions/${x.id}${qs({ version: x.version })}`), setErr, "Supprimer cette caution ?")) recharger(); }}>✕</button>}</td></tr>)}</tbody></table></div>}
    {k && <Modal titre={k.id ? "Caution" : "Nouvelle caution"} onClose={() => setK(null)}>
      <div className="form-grille">
        <Field label="Type"><select value={k.type} onChange={(e) => setK({ ...k, type: e.target.value })}>{Object.entries(TYPES_CAUTION).map(([v, t]) => <option key={v} value={v}>{t}</option>)}</select></Field>
        <Field label="Banque *"><input value={k.banque} onChange={(e) => setK({ ...k, banque: e.target.value })} /></Field>
        <Field label="N° de caution"><input value={k.numero ?? ""} onChange={(e) => setK({ ...k, numero: e.target.value })} /></Field>
        <Field label="Montant *"><input type="number" step="0.001" min={0} value={k.montant} onChange={(e) => setK({ ...k, montant: e.target.value })} /></Field>
        <Field label="Émise le"><input type="date" value={k.dateEmission} onChange={(e) => setK({ ...k, dateEmission: e.target.value })} /></Field>
        <Field label="Échéance"><input type="date" value={k.dateEcheance ?? ""} onChange={(e) => setK({ ...k, dateEcheance: e.target.value })} /></Field>
        <Field label="Notes" large><textarea rows={2} value={k.notes ?? ""} onChange={(e) => setK({ ...k, notes: e.target.value })} /></Field>
      </div>
      <div className="modal-actions"><button className="btn primaire" onClick={async () => {
        const corps = { type: k.type, banque: k.banque, numero: k.numero, montant: n3(k.montant), dateEmission: k.dateEmission, dateEcheance: k.dateEcheance || null, notes: k.notes, version: k.version ?? 0 };
        const x = await action(() => k.id ? api.put(`/btp/chantiers/${m.id}/cautions/${k.id}`, corps) : api.post(`/btp/chantiers/${m.id}/cautions`, corps), setErr);
        if (x) { setK(null); recharger(); }
      }}>Enregistrer</button></div>
    </Modal>}
  </>;
}

/** Photos et documents du chantier (plans, PV, photos d'avancement), sous le journal. */
export function DocumentsChantier({ chantierId, lectureSeule }: { chantierId: number; lectureSeule: boolean }) {
  return <PiecesJointes entite="Chantier" id={chantierId} lectureSeule={lectureSeule} />;
}

/** Ajout d'un poste chiffré depuis la bibliothèque d'ouvrages : prix de vente proposé (déboursé × coefficient), modifiable. */
function PosteBibliotheque({ m, lots, s, setS, setErr, recharger }: { m: Marche; lots: Lot[]; s: any; setS: (v: any) => void; setErr: (e: string | null) => void; recharger: () => void }) {
  const { data: ouvrages } = useLoad<OuvrageListe[]>("/btp/ouvrages");
  const o = ouvrages?.find((x) => x.id === Number(s.ouvrageId));
  const prix = s.prix !== "" ? n3(s.prix) : o?.prixVenteHt ?? 0;
  return <Modal titre="Poste depuis la bibliothèque d'ouvrages" onClose={() => setS(null)}>
    {ouvrages && !ouvrages.length ? <Info>La bibliothèque est vide : créez vos ouvrages dans BTP › Bibliothèque d'ouvrages.</Info> : <>
      <div className="form-grille">
        <Field label="Ouvrage *" large><select value={s.ouvrageId} onChange={(e) => setS({ ...s, ouvrageId: e.target.value, prix: "" })}><option value="">— Choisir —</option>
          {ouvrages?.map((x) => <option key={x.id} value={x.id} data-no-i18n>{x.code} — {x.designation} ({x.unite})</option>)}</select></Field>
        <Field label="Quantité du marché"><input type="number" step="any" min={0} value={s.quantite} onChange={(e) => setS({ ...s, quantite: e.target.value })} /></Field>
        <Field label="Prix unitaire HT" aide={o ? `Déboursé ${money(o.debourseSecHt)} × ${o.coefficientVente}` : undefined}><input type="number" step="0.001" min={0} value={s.prix !== "" ? s.prix : o?.prixVenteHt ?? ""} onChange={(e) => setS({ ...s, prix: e.target.value })} /></Field>
        <Field label="N°" aide="Vide : numéro suivant"><input value={s.numero} onChange={(e) => setS({ ...s, numero: e.target.value })} /></Field>
        <Field label="Lot de travaux"><select value={s.lotId} onChange={(e) => setS({ ...s, lotId: e.target.value })}><Options items={lots} label={(x: any) => `${x.code} — ${x.libelle}`} /></select></Field>
        <Field label="Avenant"><select value={s.avenantId} onChange={(e) => setS({ ...s, avenantId: e.target.value })}><option value="">Marché de base</option>{m.avenants.map((a) => <option key={a.id} value={a.id}>{`Avenant n° ${a.numero}`}</option>)}</select></Field>
      </div>
      {o && <p className="aide">{`Montant : ${money(n3(s.quantite) * prix)} HT — déboursé prévu ${money(n3(s.quantite) * o.debourseSecHt)} HT`}</p>}
      <div className="modal-actions"><button className="btn primaire" disabled={!o} onClick={async () => {
        const x = await action(() => api.post(`/btp/chantiers/${m.id}/postes/depuis-ouvrage`, { ouvrageId: o!.id, quantite: n3(s.quantite), prixUnitaireHt: s.prix !== "" ? n3(s.prix) : null,
          numero: s.numero || null, lotId: s.lotId ? Number(s.lotId) : null, avenantId: s.avenantId ? Number(s.avenantId) : null }), setErr);
        if (x) { setS(null); recharger(); }
      }}>Ajouter le poste</button></div>
    </>}
  </Modal>;
}

