import { useState } from "react";
import { api } from "../api";
import { date, qte, today } from "../format";
import { usePeut } from "../App";
import { Erreur, Field, Info, Modal, action, useLoad } from "../ui";
import PiecesJointes from "../components/PiecesJointes";
import "./btp.css";

/**
 * Attachements contradictoires et métrés (N × L × l × h par poste du bordereau) : les attachements validés
 * donnent les quantités cumulées reprises dans les situations. Photothèque du chantier.
 */
type Ligne = { id?: number; posteId: number | string; localisation: string; nombre: number | string; longueur: number | string; largeur: number | string; hauteur: number | string; quantite?: number };
type Attachement = { id: number; numero: number; date: string; objet: string; signePar?: string | null; statut: "Brouillon" | "Valide" | "Annule"; notes?: string | null;
  motifAnnulation?: string | null; version: number; creePar?: string; valideLe?: string | null; validePar?: string | null; piecesJointes: number; lignes: Ligne[] };
type Poste = { id: number; numero: string; designation: string; unite: string; quantiteMarche: number };
const ferme = (s: string) => s === "Termine" || s === "Annule";
const num = (v: any) => (v === "" || v == null ? null : Number(String(v).replace(",", ".")));
const quantite = (l: Ligne) => { const n = num(l.nombre) ?? 0; return Math.round(n * (num(l.longueur) ?? 1) * (num(l.largeur) ?? 1) * (num(l.hauteur) ?? 1) * 1000) / 1000; };
const STATUTS: Record<Attachement["statut"], string> = { Brouillon: "Brouillon", Valide: "Validé", Annule: "Annulé" };

export function OngletAttachements({ chantierId, statut, onChange }: { chantierId: number; statut: string; onChange: () => void }) {
  const { data, error, reload } = useLoad<Attachement[]>(`/btp/chantiers/${chantierId}/attachements`);
  const { data: marche } = useLoad<{ postes: Poste[] }>(`/btp/chantiers/${chantierId}/marche`);
  const { data: cumuls, reload: rechargerCumuls } = useLoad<Record<string, number>>(`/btp/chantiers/${chantierId}/attachements/cumuls`);
  const [err, setErr] = useState<string | null>(null);
  const [edit, setEdit] = useState<any>(null);
  const [annul, setAnnul] = useState<{ a: Attachement; motif: string } | null>(null);
  const [docs, setDocs] = useState<Attachement | null>(null);
  const peut = usePeut();
  const postes = marche?.postes ?? [];
  const poste = (id: any) => postes.find((p) => p.id === Number(id));
  const actif = !ferme(statut);
  const apres = () => { reload(); rechargerCumuls(); onChange(); };
  const base = `/btp/chantiers/${chantierId}/attachements`;
  const nouvelleLigne = (posteId: any = ""): Ligne => ({ posteId, localisation: "", nombre: 1, longueur: "", largeur: "", hauteur: "" });
  return <>
    <Erreur msg={error ?? err} />
    <div className="btp-section-head"><div><h2>Attachements et métrés</h2><p className="aide">Un attachement constate contradictoirement les travaux exécutés ; chaque ligne de métré donne une quantité = nombre × longueur × largeur × hauteur (les dimensions vides valent 1, un nombre négatif déduit une ouverture). Validés, les métrés alimentent les quantités cumulées des situations (bouton « Reprendre les métrés » dans la situation).</p></div>
      {actif && peut("btp", "creer") && <button className="btn primaire" disabled={!postes.length} title={!postes.length ? "Saisissez d'abord le bordereau des prix (onglet Marché)" : undefined}
        onClick={() => setEdit({ date: today(), objet: "", signePar: "", notes: "", version: 0, lignes: [nouvelleLigne()] })}>+ Attachement</button>}</div>
    {!!postes.length && cumuls && Object.keys(cumuls).length > 0 && <div className="btp-table-wrap"><table className="table compacte">
      <thead><tr><th>N° de prix</th><th>Désignation</th><th className="num">Qté marché</th><th className="num">Métré validé</th><th className="num">%</th></tr></thead>
      <tbody>{postes.filter((p) => cumuls[p.id] != null).map((p) => <tr key={p.id} className={cumuls[p.id] > p.quantiteMarche ? "ligne-erreur" : ""}><td data-no-i18n>{p.numero}</td><td data-no-i18n>{p.designation}</td>
        <td className="num">{`${qte(p.quantiteMarche)} ${p.unite}`}</td><td className="num">{qte(cumuls[p.id])}</td><td className="num">{p.quantiteMarche ? `${Math.round(cumuls[p.id] * 100 / p.quantiteMarche)} %` : "—"}</td></tr>)}</tbody></table></div>}
    {!data?.length ? <Info>Aucun attachement.</Info> : data.map((a) => <article className="btp-ledger-entry" key={a.id}>
      <header><div><strong>{`Attachement n° ${a.numero}`} — <span data-no-i18n>{a.objet}</span></strong><small>{date(a.date)}{a.signePar && <> · <span>Signé par</span> <span data-no-i18n>{a.signePar}</span></>}{a.validePar && <> · <span>validé par</span> <span data-no-i18n>{a.validePar}</span></>}</small></div>
        <span className={`badge ${a.statut === "Valide" ? "success" : a.statut === "Annule" ? "danger" : ""}`}>{STATUTS[a.statut]}</span></header>
      <div className="btp-table-wrap"><table className="table compacte"><thead><tr><th>N° de prix</th><th>Localisation</th><th className="num">Nombre</th><th className="num">Long.</th><th className="num">Larg.</th><th className="num">Haut.</th><th className="num">Quantité</th></tr></thead>
        <tbody>{a.lignes.map((l) => { const p = poste(l.posteId); return <tr key={l.id}><td data-no-i18n title={p?.designation}>{p?.numero ?? "?"}</td><td data-no-i18n>{l.localisation}</td><td className="num">{qte(Number(l.nombre))}</td>
          <td className="num">{l.longueur ?? ""}</td><td className="num">{l.largeur ?? ""}</td><td className="num">{l.hauteur ?? ""}</td><td className="num">{`${qte(l.quantite ?? 0)} ${p?.unite ?? ""}`}</td></tr>; })}</tbody></table></div>
      {a.notes && <p className="btp-note" data-no-i18n>{a.notes}</p>}{a.motifAnnulation && <p className="btp-note" data-no-i18n>{a.motifAnnulation}</p>}
      <div className="actions">
        <button className="btn petit" onClick={() => setDocs(a)}>{`Photos et documents (${a.piecesJointes})`}</button>
        {actif && a.statut === "Brouillon" && peut("btp", "modifier") && <>
          <button className="btn petit" onClick={() => setEdit({ ...a, signePar: a.signePar ?? "", notes: a.notes ?? "", lignes: a.lignes.map((l) => ({ ...l, localisation: l.localisation ?? "", longueur: l.longueur ?? "", largeur: l.largeur ?? "", hauteur: l.hauteur ?? "" })) })}>Modifier</button>
          <button className="btn petit primaire" onClick={async () => { if (await action(() => api.post(`${base}/${a.id}/valider`, { version: a.version }), setErr, `Valider l'attachement n° ${a.numero} ? Ses métrés seront repris dans les situations.`)) apres(); }}>Valider</button></>}
        {actif && a.statut !== "Annule" && peut("btp", "supprimer") && <button className="btn petit danger" onClick={() => setAnnul({ a, motif: "" })}>Annuler</button>}
      </div>
    </article>)}

    {edit && <Modal titre={edit.id ? `Attachement n° ${edit.numero}` : "Nouvel attachement"} onClose={() => setEdit(null)} large>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Date du constat"><input type="date" max={today()} value={edit.date} onChange={(e) => setEdit({ ...edit, date: e.target.value })} /></Field>
        <Field label="Signé contradictoirement par" aide="Représentant du maître d'œuvre"><input value={edit.signePar} maxLength={200} onChange={(e) => setEdit({ ...edit, signePar: e.target.value })} /></Field>
        <Field label="Objet *" large><input value={edit.objet} maxLength={300} onChange={(e) => setEdit({ ...edit, objet: e.target.value })} placeholder="Gros œuvre RDC — semaine 12" /></Field>
      </div>
      <div className="btp-table-wrap" style={{ maxHeight: 380, overflow: "auto" }}><table className="table edit">
        <thead><tr><th>N° de prix</th><th>Localisation</th><th className="num">Nombre</th><th className="num">Longueur</th><th className="num">Largeur</th><th className="num">Hauteur</th><th className="num">Quantité</th><th /></tr></thead>
        <tbody>{edit.lignes.map((l: Ligne, i: number) => {
          const maj = (v: Partial<Ligne>) => setEdit({ ...edit, lignes: edit.lignes.map((x: Ligne, j: number) => j === i ? { ...x, ...v } : x) });
          const p = poste(l.posteId);
          return <tr key={i}>
            <td><select value={l.posteId} onChange={(e) => maj({ posteId: e.target.value })} style={{ maxWidth: 220 }}><option value="">— Poste —</option>{postes.map((x) => <option key={x.id} value={x.id} data-no-i18n>{x.numero} — {x.designation}</option>)}</select></td>
            <td><input value={l.localisation} maxLength={200} onChange={(e) => maj({ localisation: e.target.value })} placeholder="Axe A, RDC…" /></td>
            {(["nombre", "longueur", "largeur", "hauteur"] as const).map((k) => <td key={k} className="num"><input type="number" step="0.001" value={l[k]} onChange={(e) => maj({ [k]: e.target.value })} style={{ maxWidth: 90 }} /></td>)}
            <td className="num">{`${qte(quantite(l))} ${p?.unite ?? ""}`}</td>
            <td><button className="btn lien" title="Dupliquer la ligne" onClick={() => setEdit({ ...edit, lignes: [...edit.lignes.slice(0, i + 1), { ...l, id: undefined }, ...edit.lignes.slice(i + 1)] })}>⧉</button>
              <button className="btn lien" disabled={edit.lignes.length === 1} onClick={() => setEdit({ ...edit, lignes: edit.lignes.filter((_: any, j: number) => j !== i) })}>✕</button></td></tr>;
        })}</tbody></table></div>
      <button className="btn" onClick={() => setEdit({ ...edit, lignes: [...edit.lignes, nouvelleLigne(edit.lignes[edit.lignes.length - 1]?.posteId ?? "")] })}>+ Ligne de métré</button>
      {(() => {
        const parPoste = new Map<number, number>();
        for (const l of edit.lignes as Ligne[]) if (l.posteId) parPoste.set(Number(l.posteId), (parPoste.get(Number(l.posteId)) ?? 0) + quantite(l));
        return parPoste.size > 0 && <p className="aide">{[...parPoste].map(([id, q]) => { const p = poste(id); const deja = cumuls?.[id] ?? 0; return `${p?.numero} : ${qte(q)} ${p?.unite ?? ""} (cumul ${qte(deja + q)} / ${qte(p?.quantiteMarche ?? 0)})`; }).join(" · ")}</p>;
      })()}
      <Field label="Notes" large><textarea value={edit.notes} maxLength={2000} onChange={(e) => setEdit({ ...edit, notes: e.target.value })} /></Field>
      <div className="modal-actions"><button className="btn" onClick={() => setEdit(null)}>Annuler</button><button className="btn primaire" onClick={async () => {
        const corps = { date: edit.date, objet: edit.objet, signePar: edit.signePar || null, notes: edit.notes || null, version: edit.version ?? 0,
          lignes: (edit.lignes as Ligne[]).filter((l) => l.posteId).map((l) => ({ posteId: Number(l.posteId), localisation: l.localisation || null, nombre: num(l.nombre) ?? 0, longueur: num(l.longueur), largeur: num(l.largeur), hauteur: num(l.hauteur) })) };
        if (await action(() => edit.id ? api.put(`${base}/${edit.id}`, corps) : api.post(base, corps), setErr)) { setEdit(null); apres(); }
      }}>Enregistrer</button></div>
    </Modal>}
    {annul && <Modal titre={`Annuler l'attachement n° ${annul.a.numero}`} onClose={() => setAnnul(null)}>
      <Erreur msg={err} />
      <Field label="Motif *" large><textarea value={annul.motif} maxLength={1000} onChange={(e) => setAnnul({ ...annul, motif: e.target.value })} /></Field>
      <div className="modal-actions"><button className="btn" onClick={() => setAnnul(null)}>Fermer</button><button className="btn danger" disabled={!annul.motif.trim()} onClick={async () => {
        if (await action(() => api.post(`${base}/${annul.a.id}/annuler`, { version: annul.a.version, motif: annul.motif }), setErr)) { setAnnul(null); apres(); }
      }}>Annuler l'attachement</button></div>
    </Modal>}
    {docs && <Modal titre={`Attachement n° ${docs.numero} — photos et documents`} onClose={() => { setDocs(null); reload(); }} large>
      <PiecesJointes entite="AttachementChantier" id={docs.id} lectureSeule={!actif || !peut("btp", "modifier")} />
    </Modal>}
  </>;
}

type Photo = { id: number; entite: string; entiteId: number; nomFichier: string; ajouteLe: string; ajoutePar?: string | null; detail?: string | null };
const source = (p: Photo) => p.entite === "JournalChantier" ? <>Journal du {date(p.detail)}</> : p.entite === "ReserveChantier" ? <>Réserve : <span data-no-i18n>{p.detail}</span></>
  : p.entite === "AttachementChantier" ? <>{`Attachement n° ${p.detail}`}</> : <>Dossier du chantier</>;

/** Photothèque : images jointes au dossier, au journal, aux réserves et aux attachements du chantier. */
export function Phototheque({ chantierId }: { chantierId: number }) {
  const { data } = useLoad<Photo[]>(`/btp/chantiers/${chantierId}/photos`);
  const [vue, setVue] = useState<Photo | null>(null);
  if (!data?.length) return null;
  return <section className="carte">
    <h2>{`Photothèque (${data.length})`}</h2>
    <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fill, minmax(150px, 1fr))", gap: 10 }}>
      {data.map((p) => <figure key={p.id} style={{ margin: 0, cursor: "zoom-in" }} onClick={() => setVue(p)}>
        <img src={`/api/pieces-jointes/${p.id}?apercu=true`} alt={p.nomFichier} loading="lazy" style={{ width: "100%", height: 110, objectFit: "cover", borderRadius: 6, border: "1px solid var(--border, #ddd)" }} />
        <figcaption className="aide" style={{ fontSize: 11 }}>{source(p)}<br />{date(p.ajouteLe)}</figcaption>
      </figure>)}
    </div>
    {vue && <Modal titre={vue.nomFichier} onClose={() => setVue(null)} large>
      <img src={`/api/pieces-jointes/${vue.id}?apercu=true`} alt={vue.nomFichier} style={{ maxWidth: "100%", maxHeight: "70vh", display: "block", margin: "0 auto" }} />
      <p className="aide">{source(vue)} · {date(vue.ajouteLe)} {vue.ajoutePar && <span data-no-i18n>· {vue.ajoutePar}</span>}</p>
    </Modal>}
  </section>;
}
