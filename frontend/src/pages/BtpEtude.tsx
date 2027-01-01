import { useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { api, qs } from "../api";
import { date, money, pct, qte, today } from "../format";
import { usePeut } from "../App";
import { Erreur, Field, Info, Modal, Options, PageHeader, action, useLoad } from "../ui";
import "./btp.css";

/**
 * Étude de prix et suivi économique du chantier : bibliothèque d'ouvrages (sous-détail de prix, déboursé sec, coefficient de vente),
 * budget repris de l'étude et coût / marge à terminaison par lot, pointage des heures de main-d'œuvre et de matériel.
 */
type Nature = "MainOeuvre" | "Materiau" | "Materiel" | "SousTraitance" | "Frais";
export const NATURES: Record<Nature, string> = { MainOeuvre: "Main-d'œuvre", Materiau: "Matériaux", Materiel: "Matériel", SousTraitance: "Sous-traitance", Frais: "Frais" };
type Composant = { id?: number; nature: Nature; designation: string; unite: string; quantite: number | string; coutUnitaireHt: number | string; montantHt?: number };
type Ouvrage = { id: number; code: string; designation: string; unite: string; famille?: string | null; coefficientVente: number; actif: boolean; notes?: string | null;
  debourseSecHt: number; prixVenteHt: number; parNature: Record<string, number>; composants: Composant[] };
const n = (v: any) => Number(String(v ?? "").replace(",", ".")) || 0;
const ferme = (s: string) => s === "Termine" || s === "Annule";

// ───────────── Bibliothèque d'ouvrages ─────────────

export function BtpOuvrages() {
  const [q, setQ] = useState("");
  const [tous, setTous] = useState(false);
  const { data, error, reload } = useLoad<Ouvrage[]>(`/btp/ouvrages${qs({ q: q || undefined, tous: tous || undefined })}`, [q, tous]);
  const [err, setErr] = useState<string | null>(null);
  const [edit, setEdit] = useState<any>(null);
  const peut = usePeut();
  const familles = useMemo(() => [...new Set((data ?? []).map((o) => o.famille).filter(Boolean))] as string[], [data]);
  const ouvrir = (o?: Ouvrage) => setEdit(o ? { ...o, famille: o.famille ?? "", notes: o.notes ?? "", composants: o.composants.map((c) => ({ ...c })) }
    : { code: "", designation: "", unite: "U", famille: "", coefficientVente: 1.25, actif: true, notes: "", composants: [{ nature: "MainOeuvre", designation: "", unite: "h", quantite: 1, coutUnitaireHt: 0 }] });
  const ds = edit ? edit.composants.reduce((s: number, c: Composant) => s + n(c.quantite) * n(c.coutUnitaireHt), 0) : 0;
  return <>
    <PageHeader titre="Bibliothèque d'ouvrages (étude de prix)"><Link className="btn" to="/btp/chantiers">← Chantiers</Link>
      {peut("btp", "creer") && <button className="btn primaire" onClick={() => ouvrir()}>+ Ouvrage</button>}</PageHeader>
    <Info>Chaque ouvrage est décomposé par unité (sous-détail de prix) : main-d'œuvre, matériaux, matériel, sous-traitance et frais donnent le déboursé sec ; le coefficient de vente (frais de chantier, frais généraux, bénéfice) donne le prix de vente. Chiffrez ensuite le bordereau d'un chantier avec « Depuis la bibliothèque » : le budget des lots se reprend de l'étude.</Info>
    <Erreur msg={error ?? err} />
    <div className="filtres">
      <input placeholder="Rechercher (code, désignation, famille)" value={q} onChange={(e) => setQ(e.target.value)} />
      <label><input type="checkbox" checked={tous} onChange={(e) => setTous(e.target.checked)} /> Afficher les ouvrages inactifs</label>
    </div>
    {!data?.length ? <Info>Aucun ouvrage{q ? " ne correspond à la recherche" : " : créez le premier avec « + Ouvrage »"}.</Info> : <div className="btp-table-wrap"><table className="table">
      <thead><tr><th>Code</th><th>Désignation</th><th>Famille</th><th>Unité</th><th className="num">Main-d'œuvre</th><th className="num">Matériaux</th><th className="num">Matériel</th><th className="num">Autres</th><th className="num">Déboursé sec</th><th className="num">Coef.</th><th className="num">Prix de vente HT</th><th /></tr></thead>
      <tbody>{data.map((o) => <tr key={o.id} className={o.actif ? "" : "doux"}>
        <td data-no-i18n>{o.code}</td><td data-no-i18n>{o.designation}{!o.actif && <small className="btp-cell-sub">Inactif</small>}</td><td data-no-i18n>{o.famille}</td><td data-no-i18n>{o.unite}</td>
        <td className="num">{money(o.parNature.MainOeuvre ?? 0)}</td><td className="num">{money(o.parNature.Materiau ?? 0)}</td><td className="num">{money(o.parNature.Materiel ?? 0)}</td>
        <td className="num">{money((o.parNature.SousTraitance ?? 0) + (o.parNature.Frais ?? 0))}</td><td className="num"><b>{money(o.debourseSecHt)}</b></td>
        <td className="num">{o.coefficientVente}</td><td className="num"><b>{money(o.prixVenteHt)}</b></td>
        <td className="actions">{peut("btp", "modifier") && <button className="btn petit" onClick={() => ouvrir(o)}>Modifier</button>}
          {peut("btp", "supprimer") && o.actif && <button className="btn petit danger" title="Un ouvrage déjà utilisé dans un bordereau est désactivé" onClick={async () => { if (await action(() => api.del(`/btp/ouvrages/${o.id}`), setErr, `Supprimer l'ouvrage ${o.code} ? S'il est utilisé dans un bordereau, il sera seulement désactivé.`)) reload(); }}>✕</button>}</td></tr>)}</tbody></table></div>}

    {edit && <Modal titre={edit.id ? `Ouvrage ${edit.code}` : "Nouvel ouvrage"} onClose={() => setEdit(null)} large>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Code *"><input value={edit.code} maxLength={30} onChange={(e) => setEdit({ ...edit, code: e.target.value.toUpperCase() })} placeholder="GO-BA-01" /></Field>
        <Field label="Unité"><input value={edit.unite} maxLength={20} onChange={(e) => setEdit({ ...edit, unite: e.target.value })} placeholder="m², m³, ml, U, Ft" /></Field>
        <Field label="Famille"><input list="familles-ouvrage" value={edit.famille} maxLength={100} onChange={(e) => setEdit({ ...edit, famille: e.target.value })} placeholder="Gros œuvre, Second œuvre…" />
          <datalist id="familles-ouvrage">{familles.map((f) => <option key={f} value={f} />)}</datalist></Field>
        <Field label="Coefficient de vente" aide="Prix de vente = déboursé sec × coefficient"><input type="number" step="0.01" min={0.01} max={10} value={edit.coefficientVente} onChange={(e) => setEdit({ ...edit, coefficientVente: e.target.value })} /></Field>
        <Field label="Désignation *" large><textarea rows={2} value={edit.designation} maxLength={500} onChange={(e) => setEdit({ ...edit, designation: e.target.value })} /></Field>
      </div>
      <h3 className="btp-inline-heading">Sous-détail pour une unité d'ouvrage</h3>
      <table className="table edit"><thead><tr><th>Nature</th><th>Désignation</th><th>Unité</th><th className="num">Quantité</th><th className="num">Coût unitaire HT</th><th className="num">Montant HT</th><th /></tr></thead>
        <tbody>{edit.composants.map((c: Composant, i: number) => {
          const maj = (v: Partial<Composant>) => setEdit({ ...edit, composants: edit.composants.map((x: Composant, j: number) => j === i ? { ...x, ...v } : x) });
          return <tr key={i}>
            <td><select value={c.nature} onChange={(e) => maj({ nature: e.target.value as Nature })}>{Object.entries(NATURES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></td>
            <td><input value={c.designation} maxLength={300} onChange={(e) => maj({ designation: e.target.value })} placeholder="Maçon, béton B25, bétonnière…" /></td>
            <td><input value={c.unite} maxLength={20} onChange={(e) => maj({ unite: e.target.value })} style={{ maxWidth: 70 }} /></td>
            <td className="num"><input type="number" step="0.0001" min={0} value={c.quantite} onChange={(e) => maj({ quantite: e.target.value })} /></td>
            <td className="num"><input type="number" step="0.001" min={0} value={c.coutUnitaireHt} onChange={(e) => maj({ coutUnitaireHt: e.target.value })} /></td>
            <td className="num">{money(n(c.quantite) * n(c.coutUnitaireHt))}</td>
            <td><button className="btn lien" disabled={edit.composants.length === 1} onClick={() => setEdit({ ...edit, composants: edit.composants.filter((_: any, j: number) => j !== i) })}>✕</button></td></tr>;
        })}
          <tr className="total"><td colSpan={5}>Déboursé sec</td><td className="num">{money(ds)}</td><td /></tr>
          <tr className="total"><td colSpan={5}>{`Prix de vente (× ${n(edit.coefficientVente)})`}</td><td className="num">{money(ds * n(edit.coefficientVente))}</td><td /></tr></tbody></table>
      <button className="btn" onClick={() => setEdit({ ...edit, composants: [...edit.composants, { nature: "Materiau", designation: "", unite: "U", quantite: 1, coutUnitaireHt: 0 }] })}>+ Composant</button>
      <div className="form-grille">
        <Field label="Notes" large><textarea value={edit.notes} maxLength={2000} onChange={(e) => setEdit({ ...edit, notes: e.target.value })} /></Field>
        {edit.id && <div className="field checks"><span>État</span><label><input type="checkbox" checked={edit.actif} onChange={(e) => setEdit({ ...edit, actif: e.target.checked })} /> Ouvrage actif</label></div>}
      </div>
      <div className="modal-actions"><button className="btn" onClick={() => setEdit(null)}>Annuler</button><button className="btn primaire" onClick={async () => {
        const corps = { code: edit.code, designation: edit.designation, unite: edit.unite, famille: edit.famille || null, coefficientVente: n(edit.coefficientVente), notes: edit.notes || null, actif: edit.actif,
          composants: edit.composants.map((c: Composant) => ({ nature: c.nature, designation: c.designation, unite: c.unite, quantite: n(c.quantite), coutUnitaireHt: n(c.coutUnitaireHt) })) };
        if (await action(() => edit.id ? api.put(`/btp/ouvrages/${edit.id}`, corps) : api.post("/btp/ouvrages", corps), setErr)) { setEdit(null); reload(); }
      }}>Enregistrer</button></div>
    </Modal>}
  </>;
}

// ───────────── Budget et terminaison ─────────────

type LigneBudget = { lotId: number | null; code: string; libelle: string; budgetHt: number; etudeHt: number; marcheHt: number; mainOeuvreHt: number; materielHt: number; materiauxHt: number;
  sousTraitanceHt: number; autresHt: number; heuresMainOeuvre: number; realiseHt: number; avancementPct: number; resteAFaireHt: number; coutTerminaisonHt: number; ecartHt: number };
type Budget = { id: number; version: number; statut: string; marcheHt: number; budgetHt: number; etudeHt: number; realiseHt: number; avancementPct: number; coutTerminaisonHt: number; ecartHt: number;
  margePrevueHt: number; margeTerminaisonHt: number; margeTerminaisonPct: number; postesSansDebourse: number; lignes: LigneBudget[] };

/** Onglet « Budget et marge » : budget, étude, réalisé par nature, reste à faire, coût et marge à terminaison. */
export function OngletBudget({ chantierId, onChange }: { chantierId: number; onChange: () => void }) {
  const { data: b, error, reload } = useLoad<Budget>(`/btp/chantiers/${chantierId}/budget`);
  const [err, setErr] = useState<string | null>(null);
  const peut = usePeut();
  if (!b) return <Erreur msg={error} />;
  const ecarts = b.lignes.some((l) => l.lotId && l.etudeHt > 0 && Math.abs(l.etudeHt - l.budgetHt) > 0.001);
  const cls = (v: number) => v < 0 ? "danger" : "";
  return <>
    <Erreur msg={error ?? err} />
    <div className="btp-section-head"><div><h2>Budget et marge à terminaison</h2><p className="aide">Reste à faire = budget × (1 − avancement) ; coût à terminaison = réalisé validé + reste à faire ; marge à terminaison = marché − coût à terminaison. Le réalisé comprend les dépenses, les matériaux consommés et les pointages validés.</p></div>
      {!ferme(b.statut) && peut("btp", "modifier") && b.etudeHt > 0 && <button className="btn" onClick={async () => {
        if (await action(() => api.post(`/btp/chantiers/${chantierId}/budget/depuis-etude`, { version: b.version }), setErr, "Remplacer le budget des lots par le déboursé de l'étude de prix (quantités × déboursés des postes du bordereau) ?")) { reload(); onChange(); }
      }}>Reprendre le budget de l'étude</button>}</div>
    <div className="btp-kpis">
      <article className="btp-kpi"><div className="btp-kpi-top"><span>Marché HT</span></div><strong>{money(b.marcheHt)}</strong><small>{`Budget ${money(b.budgetHt)}`}</small></article>
      <article className="btp-kpi"><div className="btp-kpi-top"><span>Marge prévue</span></div><strong>{money(b.margePrevueHt)}</strong><small>{b.marcheHt ? `${pct(Math.round(b.margePrevueHt * 1000 / b.marcheHt) / 10)} du marché` : "—"}</small></article>
      <article className="btp-kpi"><div className="btp-kpi-top"><span>Réalisé</span></div><strong>{money(b.realiseHt)}</strong><small>{`Avancement ${pct(b.avancementPct)}`}</small></article>
      <article className={`btp-kpi${b.ecartHt < 0 ? " warning" : ""}`}><div className="btp-kpi-top"><span>Coût à terminaison</span></div><strong>{money(b.coutTerminaisonHt)}</strong><small>{b.ecartHt < 0 ? `Dépassement prévisible ${money(-b.ecartHt)}` : `Économie prévisible ${money(b.ecartHt)}`}</small></article>
      <article className={`btp-kpi${b.margeTerminaisonHt < 0 ? " danger" : ""}`}><div className="btp-kpi-top"><span>Marge à terminaison</span></div><strong>{money(b.margeTerminaisonHt)}</strong><small>{`${pct(Math.round(b.margeTerminaisonPct * 10) / 10)} du marché`}</small></article>
    </div>
    {b.postesSansDebourse > 0 && b.etudeHt > 0 && <Info>{`${b.postesSansDebourse} poste(s) du bordereau sans déboursé : leur coût n'est pas dans l'étude.`}</Info>}
    {ecarts && <Info>Le budget de certains lots diffère de l'étude de prix : « Reprendre le budget de l'étude » les aligne.</Info>}
    {!b.lignes.length ? <Info>Créez les lots de travaux et leur budget (onglet Lots), ou chiffrez le bordereau depuis la bibliothèque d'ouvrages.</Info> : <div className="btp-table-wrap" style={{ overflowX: "auto" }}><table className="table compacte" style={{ whiteSpace: "nowrap" }}>
      <thead><tr><th>Lot</th><th className="num">Marché</th><th className="num">Étude</th><th className="num">Budget</th><th className="num">Main-d'œuvre</th><th className="num">Matériel</th><th className="num">Matériaux</th><th className="num">Sous-trait.</th><th className="num">Autres</th><th className="num">Réalisé</th><th className="num">Avanc.</th><th className="num">Reste à faire</th><th className="num">Coût à term.</th><th className="num">Écart</th></tr></thead>
      <tbody>{b.lignes.map((l) => <tr key={l.lotId ?? "hors"}>
        <td title={l.libelle}><b data-no-i18n>{l.code}</b> <span className="aide" data-no-i18n={!!l.lotId}>{l.libelle.length > 22 ? l.libelle.slice(0, 21) + "…" : l.libelle}</span></td>
        <td className="num">{money(l.marcheHt)}</td><td className="num">{l.etudeHt ? money(l.etudeHt) : "—"}</td><td className="num">{money(l.budgetHt)}</td>
        <td className="num" title={l.heuresMainOeuvre ? `${qte(l.heuresMainOeuvre)} h` : undefined}>{money(l.mainOeuvreHt)}</td><td className="num">{money(l.materielHt)}</td><td className="num">{money(l.materiauxHt)}</td>
        <td className="num">{money(l.sousTraitanceHt)}</td><td className="num">{money(l.autresHt)}</td><td className="num"><b>{money(l.realiseHt)}</b></td><td className="num">{pct(l.avancementPct)}</td>
        <td className="num">{money(l.resteAFaireHt)}</td><td className="num">{money(l.coutTerminaisonHt)}</td><td className={`num ${cls(l.ecartHt)}`}>{money(l.ecartHt)}</td></tr>)}
        <tr className="total"><td>Total</td><td className="num">{money(b.marcheHt)}</td><td className="num">{money(b.etudeHt)}</td><td className="num">{money(b.budgetHt)}</td>
          {(["mainOeuvreHt", "materielHt", "materiauxHt", "sousTraitanceHt", "autresHt"] as const).map((k) => <td key={k} className="num">{money(b.lignes.reduce((s, l) => s + l[k], 0))}</td>)}
          <td className="num">{money(b.realiseHt)}</td><td className="num">{pct(b.avancementPct)}</td><td className="num">{money(b.coutTerminaisonHt - b.realiseHt)}</td><td className="num">{money(b.coutTerminaisonHt)}</td><td className={`num ${cls(b.ecartHt)}`}>{money(b.ecartHt)}</td></tr></tbody></table></div>}
  </>;
}

// ───────────── Pointages ─────────────

type TypePointage = "MainOeuvre" | "Materiel";
type Pointage = { id: number; lotId?: number | null; date: string; type: TypePointage; employeId?: number | null; equipementId?: number | null; ressource: string; heures: number; coutHoraireHt: number;
  montantHt: number; statut: "Brouillon" | "Validee" | "Annulee"; notes?: string | null; version: number; creePar?: string; valideePar?: string; motifAnnulation?: string | null };
type Ressources = { chargesPatronalesPct: number; heuresHebdomadaires: number; employes: { id: number; libelle: string; coutHoraireHt: number }[]; engins: { id: number; libelle: string; coutHoraireHt: number }[] };
const STATUTS: Record<string, string> = { Brouillon: "Brouillon", Validee: "Validé", Annulee: "Annulé" };
const TYPES: Record<TypePointage, string> = { MainOeuvre: "Main-d'œuvre", Materiel: "Matériel / engin" };

/** Onglet « Pointages » : heures des salariés et des engins sur le chantier, valorisées au coût horaire ; le pointage validé entre dans le coût réel. */
export function OngletPointages({ chantierId, statut, lots, onChange }: { chantierId: number; statut: string; lots: { id: number; code: string; libelle: string }[]; onChange: () => void }) {
  const debutMois = today().slice(0, 8) + "01";
  const [periode, setPeriode] = useState({ du: debutMois, au: today() });
  const { data, error, reload } = useLoad<{ pointages: Pointage[]; totaux: { heuresMainOeuvre: number; heuresMateriel: number; mainOeuvreHt: number; materielHt: number } }>(
    `/btp/chantiers/${chantierId}/pointages${qs({ du: periode.du || undefined, au: periode.au || undefined })}`, [periode.du, periode.au]);
  const { data: res } = useLoad<Ressources>(`/btp/chantiers/${chantierId}/pointages/ressources`);
  const [err, setErr] = useState<string | null>(null);
  const [edit, setEdit] = useState<any>(null);
  const [annul, setAnnul] = useState<{ p: Pointage; motif: string } | null>(null);
  const peut = usePeut();
  const actif = !ferme(statut);
  const apres = () => { reload(); onChange(); };
  const lotDe = (id?: number | null) => lots.find((l) => l.id === id)?.code ?? "";
  const nouveau = (type: TypePointage) => setEdit({ type, date: today(), heures: 8, coutHoraireHt: "", employeId: "", equipementId: "", ressource: "", lotId: "", notes: "", version: 0 });
  const choisir = (id: string) => {
    if (edit.type === "MainOeuvre") { const e = res?.employes.find((x) => x.id === Number(id)); setEdit({ ...edit, employeId: id, coutHoraireHt: e ? e.coutHoraireHt : edit.coutHoraireHt }); }
    else { const e = res?.engins.find((x) => x.id === Number(id)); setEdit({ ...edit, equipementId: id, coutHoraireHt: e && e.coutHoraireHt ? e.coutHoraireHt : edit.coutHoraireHt }); }
  };
  const t = data?.totaux;
  return <>
    <Erreur msg={error ?? err} />
    <div className="btp-section-head"><div><h2>Pointage de la main-d'œuvre et du matériel</h2><p className="aide">Saisissez les heures par jour et par ressource. Le coût horaire d'un salarié est proposé d'après son salaire et les charges patronales ; celui d'un engin reprend le dernier coût pointé. Seuls les pointages validés entrent dans le coût réel du chantier.</p></div>
      {actif && peut("btp", "creer") && <div className="actions"><button className="btn" onClick={() => nouveau("Materiel")}>+ Heures d'engin</button><button className="btn primaire" onClick={() => nouveau("MainOeuvre")}>+ Heures de main-d'œuvre</button></div>}</div>
    {statut !== "EnCours" && actif && <p className="btp-hint">Démarrez les travaux pour valider les pointages.</p>}
    <div className="filtres">
      <label>Du <input type="date" value={periode.du} onChange={(e) => setPeriode({ ...periode, du: e.target.value })} /></label>
      <label>Au <input type="date" value={periode.au} onChange={(e) => setPeriode({ ...periode, au: e.target.value })} /></label>
      <button className="btn lien" onClick={() => setPeriode({ du: "", au: "" })}>Toute la période</button>
    </div>
    {t && <div className="btp-kpis">
      <article className="btp-kpi"><div className="btp-kpi-top"><span>Heures de main-d'œuvre</span></div><strong>{`${qte(t.heuresMainOeuvre)} h`}</strong><small>{money(t.mainOeuvreHt)}</small></article>
      <article className="btp-kpi"><div className="btp-kpi-top"><span>Heures de matériel</span></div><strong>{`${qte(t.heuresMateriel)} h`}</strong><small>{money(t.materielHt)}</small></article>
    </div>}
    {!data?.pointages.length ? <Info>Aucun pointage sur la période.</Info> : <div className="btp-table-wrap"><table className="table">
      <thead><tr><th>Date</th><th>Type</th><th>Ressource</th><th>Lot</th><th className="num">Heures</th><th className="num">Coût horaire</th><th className="num">Montant HT</th><th>État</th><th /></tr></thead>
      <tbody>{data.pointages.map((p) => <tr key={p.id} className={p.statut === "Annulee" ? "doux" : ""}>
        <td>{date(p.date)}</td><td>{TYPES[p.type]}</td><td><span data-no-i18n>{p.ressource}</span>{p.notes && <small className="btp-cell-sub" data-no-i18n>{p.notes}</small>}{p.motifAnnulation && <small className="btp-cell-sub" data-no-i18n>{p.motifAnnulation}</small>}</td>
        <td data-no-i18n>{lotDe(p.lotId)}</td><td className="num">{qte(p.heures)}</td><td className="num">{money(p.coutHoraireHt)}</td><td className="num">{money(p.montantHt)}</td>
        <td><span className={`badge ${p.statut === "Validee" ? "success" : p.statut === "Annulee" ? "danger" : ""}`}>{STATUTS[p.statut]}</span></td>
        <td className="actions">{actif && p.statut === "Brouillon" && <>
          {peut("btp", "modifier") && <button className="btn petit" onClick={() => setEdit({ ...p, employeId: p.employeId ?? "", equipementId: p.equipementId ?? "", lotId: p.lotId ?? "", notes: p.notes ?? "" })}>Modifier</button>}
          {peut("btp", "modifier") && <button className="btn petit primaire" disabled={statut !== "EnCours"} onClick={async () => { if (await action(() => api.post(`/btp/chantiers/${chantierId}/pointages/${p.id}/valider`, { version: p.version }), setErr)) apres(); }}>Valider</button>}</>}
          {actif && p.statut !== "Annulee" && peut("btp", "supprimer") && <button className="btn petit danger" onClick={() => setAnnul({ p, motif: "" })}>Annuler</button>}</td></tr>)}</tbody></table></div>}

    {edit && <Modal titre={`${edit.id ? "Modifier le pointage" : "Nouveau pointage"} — ${TYPES[edit.type as TypePointage]}`} onClose={() => setEdit(null)}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Date"><input type="date" value={edit.date} max={today()} onChange={(e) => setEdit({ ...edit, date: e.target.value })} /></Field>
        <Field label="Lot de travaux"><select value={edit.lotId} onChange={(e) => setEdit({ ...edit, lotId: e.target.value })}><Options items={lots} label={(x: any) => `${x.code} — ${x.libelle}`} /></select></Field>
        {edit.type === "MainOeuvre"
          ? <Field label="Salarié" large aide={res ? `Coût horaire proposé : salaire ÷ (${res.heuresHebdomadaires} h × 52 / 12) + ${res.chargesPatronalesPct} % de charges patronales` : undefined}>
            <select value={edit.employeId} onChange={(e) => choisir(e.target.value)}><option value="">— Intervenant extérieur (saisir le nom) —</option>
              {res?.employes.map((x) => <option key={x.id} value={x.id} data-no-i18n>{x.libelle}</option>)}</select></Field>
          : <Field label="Engin / véhicule" large><select value={edit.equipementId} onChange={(e) => choisir(e.target.value)}><option value="">— Matériel loué ou non référencé (saisir) —</option>
              {res?.engins.map((x) => <option key={x.id} value={x.id} data-no-i18n>{x.libelle}</option>)}</select></Field>}
        {!(edit.type === "MainOeuvre" ? edit.employeId : edit.equipementId) && <Field label={edit.type === "MainOeuvre" ? "Nom de l'intervenant *" : "Désignation du matériel *"} large>
          <input value={edit.ressource} maxLength={200} onChange={(e) => setEdit({ ...edit, ressource: e.target.value })} /></Field>}
        <Field label="Heures"><input type="number" step="0.25" min={0.25} max={24} value={edit.heures} onChange={(e) => setEdit({ ...edit, heures: e.target.value })} /></Field>
        <Field label="Coût horaire HT"><input type="number" step="0.001" min={0} value={edit.coutHoraireHt} onChange={(e) => setEdit({ ...edit, coutHoraireHt: e.target.value })} /></Field>
        <Field label="Notes" large><input value={edit.notes} maxLength={1000} onChange={(e) => setEdit({ ...edit, notes: e.target.value })} /></Field>
      </div>
      <p className="aide">{`Montant : ${money(n(edit.heures) * n(edit.coutHoraireHt))} HT`}</p>
      <div className="modal-actions"><button className="btn" onClick={() => setEdit(null)}>Annuler</button><button className="btn primaire" onClick={async () => {
        const corps = { type: edit.type, date: edit.date, heures: n(edit.heures), coutHoraireHt: n(edit.coutHoraireHt), employeId: edit.employeId ? Number(edit.employeId) : null,
          equipementId: edit.equipementId ? Number(edit.equipementId) : null, ressource: edit.ressource || null, lotId: edit.lotId ? Number(edit.lotId) : null, notes: edit.notes || null, version: edit.version ?? 0 };
        if (await action(() => edit.id ? api.put(`/btp/chantiers/${chantierId}/pointages/${edit.id}`, corps) : api.post(`/btp/chantiers/${chantierId}/pointages`, corps), setErr)) { setEdit(null); apres(); }
      }}>Enregistrer</button></div>
    </Modal>}
    {annul && <Modal titre="Annuler le pointage" onClose={() => setAnnul(null)}>
      <Field label="Motif *" large><textarea value={annul.motif} maxLength={1000} onChange={(e) => setAnnul({ ...annul, motif: e.target.value })} /></Field>
      <div className="modal-actions"><button className="btn" onClick={() => setAnnul(null)}>Fermer</button><button className="btn danger" disabled={!annul.motif.trim()} onClick={async () => {
        if (await action(() => api.post(`/btp/chantiers/${chantierId}/pointages/${annul.p.id}/annuler`, { version: annul.p.version, motif: annul.motif }), setErr)) { setAnnul(null); apres(); }
      }}>Annuler le pointage</button></div>
    </Modal>}
  </>;
}
