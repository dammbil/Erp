import { useState } from "react";
import { api, qs } from "../api";
import { date, money, pct, today } from "../format";
import { usePeut } from "../App";
import { Erreur, Field, Info, Modal, Options, action, useLoad } from "../ui";
import "./btp.css";

/**
 * Planning ordonnancé (diagramme de Gantt avec liens, chemin critique, marges, recalage) et sous-traitance
 * (contrats agréés, situations du sous-traitant, retenue de garantie).
 */
type TypeLien = "FinDebut" | "DebutDebut" | "FinFin";
export const TYPES_LIEN: Record<TypeLien, string> = { FinDebut: "Fin → début", DebutDebut: "Début → début", FinFin: "Fin → fin" };
type TacheO = { id: number; libelle: string; lotId?: number | null; responsable?: string | null; dateDebut: string; dateFin: string; statut: string; avancementPct: number; version: number;
  debutTot: string; finTot: string; debutTard: string; finTard: string; margeJours: number; critique: boolean; decalee: boolean;
  predecesseurs: { id: number; predecesseurId: number; type: TypeLien; decalageJours: number }[] };
type Ordo = { id: number; version: number; dateDebut: string; dateFinPrevue: string; finCalculee?: string | null; depassement: boolean; critiques: number; decalees: number; taches: TacheO[] };
const jour = (v: string) => Date.parse(`${v.slice(0, 10)}T00:00:00Z`) / 86400000;
const iso = (d: number) => new Date(d * 86400000).toISOString().slice(0, 10);
const ferme = (s: string) => s === "Termine" || s === "Annule";

/** Gantt du chantier : barres prévues, marge totale, liens et chemin critique ; gestion des dépendances et recalage. */
export function PlanningOrdonnance({ chantierId, statut, onChange }: { chantierId: number; statut: string; onChange: () => void }) {
  const { data: o, error, reload } = useLoad<Ordo>(`/btp/chantiers/${chantierId}/ordonnancement`);
  const [err, setErr] = useState<string | null>(null);
  const [lien, setLien] = useState<any>(null);
  const peut = usePeut();
  if (!o) return <Erreur msg={error} />;
  if (!o.taches.length) return null;
  const modif = !ferme(statut) && peut("btp", "modifier");
  const apres = () => { reload(); onChange(); };
  const taches = [...o.taches].sort((a, b) => a.debutTot.localeCompare(b.debutTot) || a.id - b.id);
  const rang = new Map(taches.map((t, i) => [t.id, i]));
  const debut = Math.min(jour(o.dateDebut), ...taches.map((t) => jour(t.dateDebut)));
  const fin = Math.max(jour(o.dateFinPrevue), ...taches.map((t) => Math.max(jour(t.dateFin), jour(t.finTard))));
  const jours = fin - debut + 1;
  const px = Math.min(28, Math.max(5, 900 / jours)); const gauche = 230; const h = 30; const haut = 26;
  const x = (d: number) => gauche + (d - debut) * px;
  const largeur = gauche + jours * px + 10; const hauteur = haut + taches.length * h + 6;
  const graduations: number[] = []; const pas = px >= 18 ? 7 : px >= 8 ? 14 : 30;
  for (let d = debut; d <= fin; d += pas) graduations.push(d);
  const aujourdhui = jour(today());
  const nom = (id: number) => o.taches.find((t) => t.id === id)?.libelle ?? "?";
  return <section className="carte btp-panel" aria-label="Diagramme de Gantt">
    <Erreur msg={err} />
    <div className="btp-section-head"><div><h2>Diagramme de Gantt et chemin critique</h2>
      <p className="aide">Les liens fixent l'ordre des tâches (fin → début avec délai de séchage, chevauchement par un décalage négatif…). Les tâches en rouge sont critiques : tout retard repousse la fin du chantier. La barre claire montre la marge totale.</p></div>
      <div className="actions">{modif && o.taches.length > 1 && <button className="btn" onClick={() => setLien({ predecesseurId: "", successeurId: "", type: "FinDebut", decalageJours: 0 })}>+ Lien entre tâches</button>}
        {modif && o.decalees > 0 && <button className="btn primaire" onClick={async () => { if (await action(() => api.post(`/btp/chantiers/${chantierId}/planning/recaler`, { version: o.version }), setErr, `Décaler ${o.decalees} tâche(s) non commencée(s) à leur date au plus tôt pour respecter les liens ?`)) apres(); }}>Recaler le planning</button>}</div></div>
    <div className="btp-kpis">
      <article className="btp-kpi"><div className="btp-kpi-top"><span>Fin prévue</span></div><strong>{date(o.dateFinPrevue)}</strong></article>
      <article className={`btp-kpi${o.depassement ? " danger" : ""}`}><div className="btp-kpi-top"><span>Fin calculée</span></div><strong>{date(o.finCalculee)}</strong><small>{o.depassement ? "Au-delà de la fin prévue" : "Dans la période du chantier"}</small></article>
      <article className="btp-kpi"><div className="btp-kpi-top"><span>Tâches critiques</span></div><strong>{o.critiques}</strong></article>
      <article className={`btp-kpi${o.decalees ? " warning" : ""}`}><div className="btp-kpi-top"><span>Conflits de liens</span></div><strong>{o.decalees}</strong><small>{o.decalees ? "Tâche(s) prévue(s) avant la fin de leurs prédécesseurs" : "Planning cohérent"}</small></article>
    </div>
    <div className="btp-gantt" style={{ overflowX: "auto" }}>
      <svg width={largeur} height={hauteur} role="img" aria-label="Gantt" style={{ fontSize: 11, fontFamily: "inherit" }}>
        <defs><marker id="gantt-fleche" viewBox="0 0 8 8" refX="7" refY="4" markerWidth="7" markerHeight="7" orient="auto"><path d="M0,0 L8,4 L0,8 z" fill="currentColor" /></marker></defs>
        {graduations.map((d) => <g key={d}><line x1={x(d)} x2={x(d)} y1={haut - 6} y2={hauteur} stroke="var(--border, #ddd)" strokeDasharray="2 3" /><text x={x(d) + 2} y={12} fill="var(--muted, #777)">{date(iso(d)).slice(0, 5)}</text></g>)}
        {aujourdhui >= debut && aujourdhui <= fin && <line x1={x(aujourdhui)} x2={x(aujourdhui)} y1={haut - 8} y2={hauteur} stroke="#2563eb" strokeWidth={1.5} />}
        <line x1={x(jour(o.dateFinPrevue) + 1)} x2={x(jour(o.dateFinPrevue) + 1)} y1={haut - 8} y2={hauteur} stroke="#b45309" strokeWidth={1.5} strokeDasharray="5 3" />
        {taches.map((t, i) => {
          const y = haut + i * h;
          const a = jour(t.dateDebut), b = jour(t.dateFin) + 1;
          const couleur = t.statut === "Terminee" ? "#16a34a" : t.critique ? "#dc2626" : "#2563eb";
          return <g key={t.id}>
            <text x={4} y={y + 18} fill={t.critique ? "#b91c1c" : "currentColor"} data-no-i18n>{t.libelle.length > 30 ? t.libelle.slice(0, 29) + "…" : t.libelle}</text>
            {t.margeJours > 0 && <rect x={x(jour(t.finTot) + 1)} y={y + 11} width={t.margeJours * px} height={6} rx={3} fill={couleur} opacity={0.18}><title>{`Marge totale : ${t.margeJours} j`}</title></rect>}
            {t.decalee && <rect x={x(jour(t.debutTot))} y={y + 5} width={(jour(t.finTot) - jour(t.debutTot) + 1) * px} height={18} rx={4} fill="none" stroke="#d97706" strokeDasharray="4 2" />}
            <rect x={x(a)} y={y + 6} width={Math.max(3, (b - a) * px)} height={16} rx={4} fill={couleur} opacity={0.85}>
              <title>{`${t.libelle}\n${date(t.dateDebut)} → ${date(t.dateFin)}\nAu plus tard : ${date(t.debutTard)} → ${date(t.finTard)}\nMarge : ${t.margeJours} j${t.critique ? " (critique)" : ""}`}</title></rect>
            {t.avancementPct > 0 && <rect x={x(a)} y={y + 19} width={Math.max(1, (b - a) * px * t.avancementPct / 100)} height={3} fill="#111" opacity={0.5} />}
          </g>;
        })}
        {taches.flatMap((t) => t.predecesseurs.map((l) => {
          const p = o.taches.find((k) => k.id === l.predecesseurId); if (!p) return null;
          const yp = haut + (rang.get(p.id) ?? 0) * h + 14, ys = haut + (rang.get(t.id) ?? 0) * h + 14;
          const xp = l.type === "DebutDebut" ? x(jour(p.dateDebut)) : x(jour(p.dateFin) + 1);
          const xs = l.type === "FinFin" ? x(jour(t.dateFin) + 1) : x(jour(t.dateDebut));
          const coude = l.type === "DebutDebut" ? Math.min(xp, xs) - 8 : l.type === "FinFin" ? Math.max(xp, xs) + 8 : xp + 6;
          return <path key={l.id} d={`M${xp},${yp} H${coude} V${ys} H${xs}`} fill="none" stroke={t.critique && p.critique ? "#dc2626" : "#64748b"} strokeWidth={1.2} markerEnd="url(#gantt-fleche)" style={{ color: t.critique && p.critique ? "#dc2626" : "#64748b" }} />;
        }))}
      </svg>
    </div>
    <div className="btp-planning-legend"><span><i style={{ background: "#dc2626" }} />Critique</span><span><i style={{ background: "#2563eb" }} />Avec marge</span><span><i className="complete" />Terminée</span><span><i style={{ background: "transparent", border: "1px dashed #d97706" }} />Position au plus tôt (conflit)</span><span><i style={{ background: "#b45309" }} />Fin prévue</span></div>
    {o.taches.some((t) => t.predecesseurs.length) && <div className="btp-table-wrap"><table className="table compacte">
      <thead><tr><th>Tâche</th><th>Dépend de</th><th>Lien</th><th className="num">Décalage</th><th className="num">Marge</th><th /></tr></thead>
      <tbody>{taches.flatMap((t) => t.predecesseurs.map((l) => <tr key={l.id}><td data-no-i18n>{t.libelle}</td><td data-no-i18n>{nom(l.predecesseurId)}</td><td>{TYPES_LIEN[l.type]}</td>
        <td className="num">{l.decalageJours ? `${l.decalageJours > 0 ? "+" : ""}${l.decalageJours} j` : "—"}</td><td className="num">{t.critique ? "critique" : `${t.margeJours} j`}</td>
        <td>{modif && <button className="btn lien" onClick={async () => { if (await action(() => api.del(`/btp/chantiers/${chantierId}/dependances/${l.id}`), setErr, "Supprimer ce lien ?")) apres(); }}>✕</button>}</td></tr>))}</tbody></table></div>}
    {lien && <Modal titre="Lien entre tâches" onClose={() => setLien(null)}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Tâche précédente *" large><select value={lien.predecesseurId} onChange={(e) => setLien({ ...lien, predecesseurId: e.target.value })}><Options items={taches} label={(t: any) => t.libelle} /></select></Field>
        <Field label="Tâche suivante *" large><select value={lien.successeurId} onChange={(e) => setLien({ ...lien, successeurId: e.target.value })}><Options items={taches.filter((t) => t.id !== Number(lien.predecesseurId))} label={(t: any) => t.libelle} /></select></Field>
        <Field label="Type de lien"><select value={lien.type} onChange={(e) => setLien({ ...lien, type: e.target.value })}>{Object.entries(TYPES_LIEN).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        <Field label="Décalage (jours)" aide="Positif : attente (séchage) ; négatif : chevauchement"><input type="number" min={-365} max={365} value={lien.decalageJours} onChange={(e) => setLien({ ...lien, decalageJours: e.target.value })} /></Field>
      </div>
      <div className="modal-actions"><button className="btn" onClick={() => setLien(null)}>Annuler</button><button className="btn primaire" disabled={!lien.predecesseurId || !lien.successeurId} onClick={async () => {
        if (await action(() => api.post(`/btp/chantiers/${chantierId}/dependances`, { predecesseurId: Number(lien.predecesseurId), successeurId: Number(lien.successeurId), type: lien.type, decalageJours: Number(lien.decalageJours || 0) }), setErr)) { setLien(null); apres(); }
      }}>Enregistrer</button></div>
    </Modal>}
  </section>;
}

// ───────────── Sous-traitance ─────────────

type StatutContrat = "Brouillon" | "Actif" | "Solde" | "Resilie";
const STATUTS_CONTRAT: Record<StatutContrat, string> = { Brouillon: "Brouillon", Actif: "Signé (actif)", Solde: "Soldé", Resilie: "Résilié" };
type SituationSt = { id: number; numero: number; date: string; avancementCumulePct: number; montantCumuleHt: number; montantPeriodeHt: number; retenueGarantieHt: number; netHt: number;
  reference?: string | null; statut: "Brouillon" | "Validee" | "Annulee"; version: number; motifAnnulation?: string | null };
type Contrat = { id: number; numero: string; sousTraitantId: number; sousTraitantNom: string; lotId?: number | null; objet: string; montantHt: number; retenueGarantiePct: number;
  dateSignature: string; agreeLe?: string | null; paiementDirect: boolean; statut: StatutContrat; notes?: string | null; motifResiliation?: string | null; version: number;
  cumulHt: number; resteHt: number; avancementPct: number; retenuesHt: number; netHt: number; situations: SituationSt[] };
type SousTraitance = { id: number; statut: string; marcheHt: number; totalContratsHt: number; contrats: Contrat[] };

export function OngletSousTraitance({ chantierId, statut, lots, fournisseurs, onChange }: { chantierId: number; statut: string; lots: { id: number; code: string; libelle: string }[];
  fournisseurs: { id: number; code: string; raisonSociale: string }[]; onChange: () => void }) {
  const { data: d, error, reload } = useLoad<SousTraitance>(`/btp/chantiers/${chantierId}/sous-traitance`);
  const [err, setErr] = useState<string | null>(null);
  const [edit, setEdit] = useState<any>(null);
  const [sit, setSit] = useState<any>(null);
  const [motif, setMotif] = useState<{ titre: string; url: string; corps: any } | null>(null);
  const peut = usePeut();
  if (!d) return <Erreur msg={error} />;
  const actif = !ferme(statut);
  const apres = () => { reload(); onChange(); };
  const lotDe = (id?: number | null) => lots.find((l) => l.id === id)?.code ?? "—";
  const base = `/btp/chantiers/${chantierId}/sous-traitance`;
  const etat = async (k: Contrat, s: StatutContrat, question: string) => { if (await action(() => api.post(`${base}/${k.id}/etat`, { statut: s, version: k.version }), setErr, question)) apres(); };
  return <>
    <Erreur msg={error ?? err} />
    <div className="btp-section-head"><div><h2>Sous-traitance</h2><p className="aide">Contrat par sous-traitant (agrément du maître d'ouvrage, paiement direct éventuel), puis situations d'avancement : la validation d'une situation enregistre la dépense de sous-traitance du chantier (montant de la période), sous déduction de la retenue de garantie pour le net à payer.</p></div>
      {actif && peut("btp", "creer") && <button className="btn primaire" onClick={() => setEdit({ sousTraitantId: "", objet: "", montantHt: "", dateSignature: today(), lotId: "", retenueGarantiePct: 10, agreeLe: "", paiementDirect: false, numero: "", notes: "", version: 0 })}>+ Contrat de sous-traitance</button>}</div>
    <div className="btp-kpis">
      <article className="btp-kpi"><div className="btp-kpi-top"><span>Sous-traité</span></div><strong>{money(d.totalContratsHt)}</strong><small>{d.marcheHt ? `${pct(Math.round(d.totalContratsHt * 1000 / d.marcheHt) / 10)} du marché` : "—"}</small></article>
      <article className="btp-kpi"><div className="btp-kpi-top"><span>Situé</span></div><strong>{money(d.contrats.reduce((s, k) => s + k.cumulHt, 0))}</strong></article>
      <article className="btp-kpi"><div className="btp-kpi-top"><span>Retenues de garantie</span></div><strong>{money(d.contrats.reduce((s, k) => s + k.retenuesHt, 0))}</strong></article>
    </div>
    {!d.contrats.length ? <Info>Aucun contrat de sous-traitance.</Info> : d.contrats.map((k) => <article className="carte btp-panel" key={k.id}>
      <div className="btp-section-head"><div><h3 className="btp-inline-heading"><span data-no-i18n>{k.numero} — {k.sousTraitantNom}</span> <span className={`badge ${k.statut === "Actif" ? "active" : k.statut === "Solde" ? "success" : k.statut === "Resilie" ? "danger" : ""}`}>{STATUTS_CONTRAT[k.statut]}</span></h3>
        <p className="aide"><span data-no-i18n>{k.objet}</span> · <span>Lot</span> <span data-no-i18n>{lotDe(k.lotId)}</span> · <span>{`signé le ${date(k.dateSignature)}`}</span>{k.agreeLe ? <span>{` · agréé le ${date(k.agreeLe)}`}</span> : <span className="btp-warning"> · non agréé par le maître d'ouvrage</span>}{k.paiementDirect && <span> · paiement direct</span>}</p>
        {k.motifResiliation && <p className="btp-note" data-no-i18n>{k.motifResiliation}</p>}</div>
        <div className="actions">{actif && (k.statut === "Brouillon" || k.statut === "Actif") && <>
          {peut("btp", "modifier") && <button className="btn petit" onClick={() => setEdit({ ...k, lotId: k.lotId ?? "", agreeLe: k.agreeLe ?? "", notes: k.notes ?? "" })}>Modifier</button>}
          {k.statut === "Brouillon" && peut("btp", "modifier") && <button className="btn petit primaire" onClick={() => etat(k, "Actif", "Le contrat est signé : l'activer pour saisir les situations ?")}>Activer</button>}
          {k.statut === "Actif" && peut("btp", "creer") && !k.situations.some((s) => s.statut === "Brouillon") && <button className="btn petit primaire" onClick={() => setSit({ contrat: k, date: today(), avancementCumulePct: "", reference: "", version: 0 })}>+ Situation</button>}
          {k.statut === "Actif" && peut("btp", "modifier") && <button className="btn petit" onClick={() => etat(k, "Solde", "Solder le contrat ? Ses situations ne pourront plus être annulées.")}>Solder</button>}
          {peut("btp", "supprimer") && (k.statut === "Brouillon" && !k.situations.length
            ? <button className="btn petit danger" onClick={async () => { if (await action(() => api.del(`${base}/${k.id}${qs({ version: k.version })}`), setErr, `Supprimer le contrat ${k.numero} ?`)) apres(); }}>Supprimer</button>
            : <button className="btn petit danger" onClick={() => setMotif({ titre: `Résilier le contrat ${k.numero}`, url: `${base}/${k.id}/etat`, corps: { statut: "Resilie", version: k.version } })}>Résilier</button>)}</>}</div></div>
      <div className="btp-kpis compact">
        <article className="btp-kpi"><div className="btp-kpi-top"><span>Montant HT</span></div><strong>{money(k.montantHt)}</strong></article>
        <article className="btp-kpi"><div className="btp-kpi-top"><span>Avancement</span></div><strong>{`${k.avancementPct} %`}</strong><small>{`Situé ${money(k.cumulHt)}`}</small></article>
        <article className="btp-kpi"><div className="btp-kpi-top"><span>Reste</span></div><strong>{money(k.resteHt)}</strong></article>
        <article className="btp-kpi"><div className="btp-kpi-top"><span>{`Retenue ${k.retenueGarantiePct} %`}</span></div><strong>{money(k.retenuesHt)}</strong><small>{`Net ${money(k.netHt)}`}</small></article>
      </div>
      {!!k.situations.length && <div className="btp-table-wrap"><table className="table compacte">
        <thead><tr><th>N°</th><th>Date</th><th>Référence</th><th className="num">Avanc. cumulé</th><th className="num">Cumul HT</th><th className="num">Période HT</th><th className="num">Retenue</th><th className="num">Net HT</th><th>État</th><th /></tr></thead>
        <tbody>{k.situations.map((s) => <tr key={s.id} className={s.statut === "Annulee" ? "doux" : ""}><td>{s.numero}</td><td>{date(s.date)}</td><td data-no-i18n>{s.reference}{s.motifAnnulation && <small className="btp-cell-sub" data-no-i18n>{s.motifAnnulation}</small>}</td>
          <td className="num">{`${s.avancementCumulePct} %`}</td><td className="num">{money(s.montantCumuleHt)}</td><td className="num">{money(s.montantPeriodeHt)}</td><td className="num">{money(s.retenueGarantieHt)}</td><td className="num"><b>{money(s.netHt)}</b></td>
          <td><span className={`badge ${s.statut === "Validee" ? "success" : s.statut === "Annulee" ? "danger" : ""}`}>{s.statut === "Validee" ? "Validée" : s.statut === "Annulee" ? "Annulée" : "Brouillon"}</span></td>
          <td className="actions">{actif && s.statut === "Brouillon" && peut("btp", "modifier") && <>
            <button className="btn petit" onClick={() => setSit({ contrat: k, id: s.id, date: s.date, avancementCumulePct: s.avancementCumulePct, reference: s.reference ?? "", version: s.version })}>Modifier</button>
            <button className="btn petit primaire" disabled={statut !== "EnCours"} title={statut !== "EnCours" ? "Le chantier doit être en cours" : undefined} onClick={async () => { if (await action(() => api.post(`${base}/${k.id}/situations/${s.id}/valider`, { version: s.version }), setErr, `Valider la situation n° ${s.numero} ? La dépense de sous-traitance de ${money(s.montantPeriodeHt)} HT sera enregistrée au chantier.`)) apres(); }}>Valider</button></>}
            {actif && s.statut !== "Annulee" && k.statut !== "Solde" && peut("btp", "supprimer") && <button className="btn petit danger" onClick={() => setMotif({ titre: `Annuler la situation n° ${s.numero}`, url: `${base}/${k.id}/situations/${s.id}/annuler`, corps: { version: s.version } })}>Annuler</button>}</td></tr>)}</tbody></table></div>}
    </article>)}

    {edit && <Modal titre={edit.id ? `Contrat ${edit.numero}` : "Nouveau contrat de sous-traitance"} onClose={() => setEdit(null)}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Sous-traitant *" large><select value={edit.sousTraitantId} onChange={(e) => setEdit({ ...edit, sousTraitantId: e.target.value })}><Options items={fournisseurs} label={(t: any) => `${t.code} — ${t.raisonSociale}`} /></select></Field>
        <Field label="Objet *" large><input value={edit.objet} maxLength={500} onChange={(e) => setEdit({ ...edit, objet: e.target.value })} placeholder="Étanchéité des terrasses, électricité…" /></Field>
        <Field label="Montant HT *"><input type="number" step="0.001" min={0} value={edit.montantHt} onChange={(e) => setEdit({ ...edit, montantHt: e.target.value })} /></Field>
        <Field label="Lot de travaux"><select value={edit.lotId} onChange={(e) => setEdit({ ...edit, lotId: e.target.value })}><Options items={lots} label={(x: any) => `${x.code} — ${x.libelle}`} /></select></Field>
        <Field label="Retenue de garantie (%)" aide="10 % au plus"><input type="number" step="0.5" min={0} max={10} value={edit.retenueGarantiePct} onChange={(e) => setEdit({ ...edit, retenueGarantiePct: e.target.value })} /></Field>
        <Field label="N° du contrat" aide="Vide : ST-01, ST-02…"><input value={edit.numero} maxLength={30} onChange={(e) => setEdit({ ...edit, numero: e.target.value })} /></Field>
        <Field label="Signé le"><input type="date" max={today()} value={edit.dateSignature} onChange={(e) => setEdit({ ...edit, dateSignature: e.target.value })} /></Field>
        <Field label="Agréé par le maître d'ouvrage le"><input type="date" max={today()} value={edit.agreeLe} onChange={(e) => setEdit({ ...edit, agreeLe: e.target.value })} /></Field>
        <div className="field checks"><span>Paiement</span><label><input type="checkbox" checked={edit.paiementDirect} onChange={(e) => setEdit({ ...edit, paiementDirect: e.target.checked })} /> Paiement direct par le maître d'ouvrage</label></div>
        <Field label="Notes" large><textarea value={edit.notes} maxLength={2000} onChange={(e) => setEdit({ ...edit, notes: e.target.value })} /></Field>
      </div>
      <div className="modal-actions"><button className="btn" onClick={() => setEdit(null)}>Annuler</button><button className="btn primaire" disabled={!edit.sousTraitantId} onClick={async () => {
        const corps = { sousTraitantId: Number(edit.sousTraitantId), objet: edit.objet, montantHt: Number(edit.montantHt || 0), dateSignature: edit.dateSignature, lotId: edit.lotId ? Number(edit.lotId) : null,
          retenueGarantiePct: Number(edit.retenueGarantiePct || 0), agreeLe: edit.agreeLe || null, paiementDirect: edit.paiementDirect, numero: edit.numero || null, notes: edit.notes || null, version: edit.version ?? 0 };
        if (await action(() => edit.id ? api.put(`${base}/${edit.id}`, corps) : api.post(base, corps), setErr)) { setEdit(null); apres(); }
      }}>Enregistrer</button></div>
    </Modal>}
    {sit && <Modal titre={`${sit.id ? "Modifier la situation" : "Nouvelle situation"} — ${sit.contrat.numero}`} onClose={() => setSit(null)}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Date"><input type="date" max={today()} value={sit.date} onChange={(e) => setSit({ ...sit, date: e.target.value })} /></Field>
        <Field label="Avancement cumulé (%)" aide={`Précédent : ${sit.contrat.avancementPct} %`}><input type="number" step="0.01" min={0} max={100} value={sit.avancementCumulePct} onChange={(e) => setSit({ ...sit, avancementCumulePct: e.target.value })} /></Field>
        <Field label="Référence (facture du sous-traitant)" large><input value={sit.reference} maxLength={140} onChange={(e) => setSit({ ...sit, reference: e.target.value })} /></Field>
      </div>
      {(() => { const cumul = sit.contrat.montantHt * Number(sit.avancementCumulePct || 0) / 100; const periode = cumul - sit.contrat.cumulHt; const ret = periode * sit.contrat.retenueGarantiePct / 100;
        return <p className="aide">{`Cumul ${money(cumul)} − déjà situé ${money(sit.contrat.cumulHt)} = période ${money(periode)} ; retenue ${money(ret)} ; net ${money(periode - ret)} HT`}</p>; })()}
      <div className="modal-actions"><button className="btn" onClick={() => setSit(null)}>Annuler</button><button className="btn primaire" onClick={async () => {
        const corps = { date: sit.date, avancementCumulePct: Number(sit.avancementCumulePct || 0), reference: sit.reference || null, version: sit.version };
        if (await action(() => sit.id ? api.put(`${base}/${sit.contrat.id}/situations/${sit.id}`, corps) : api.post(`${base}/${sit.contrat.id}/situations`, corps), setErr)) { setSit(null); apres(); }
      }}>Enregistrer</button></div>
    </Modal>}
    {motif && <Modal titre={motif.titre} onClose={() => setMotif(null)}>
      <Erreur msg={err} />
      <Field label="Motif *" large><textarea value={motif.corps.motif ?? ""} maxLength={1000} onChange={(e) => setMotif({ ...motif, corps: { ...motif.corps, motif: e.target.value } })} /></Field>
      <div className="modal-actions"><button className="btn" onClick={() => setMotif(null)}>Fermer</button><button className="btn danger" disabled={!motif.corps.motif?.trim()} onClick={async () => {
        if (await action(() => api.post(motif.url, motif.corps), setErr)) { setMotif(null); apres(); }
      }}>Confirmer</button></div>
    </Modal>}
  </>;
}
