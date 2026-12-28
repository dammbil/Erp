import BarreFiltres, { ChampFiltre, parametres, useFiltres } from "../components/BarreFiltres";
import { useState } from "react";
import { Link } from "react-router-dom";
import { api, qs } from "../api";
import { STATUTS_TRAITE, addDays, date, money, r3, today } from "../format";
import { Badge, Erreur, Field, Modal, Options, PageHeader, action, bind, useListes, useLoad } from "../ui";

export type LigneEcheance = { cle: number; factureId: number | null; dateEcheance: string; montant: number };
let cleEch = 1;

/** Échéancier : chaque montant (par facture) découpé en n traites espacées de l'intervalle ; dernière traite = arrondi. */
export function calculerEcheancier(parts: { factureId: number | null; montant: number }[], nb: number, premiere: string, intervalle: number): LigneEcheance[] {
  const n = Math.max(1, Math.floor(nb) || 1);
  return parts.filter((p) => p.montant > 0).flatMap((p) => {
    const part = r3(p.montant / n);
    return Array.from({ length: n }, (_, i) => ({
      cle: cleEch++, factureId: p.factureId, dateEcheance: addDays(premiere || today(), (intervalle || 0) * i),
      montant: i === n - 1 ? r3(p.montant - part * (n - 1)) : part,
    }));
  });
}

/**
 * Saisie d'un échéancier de traites : nombre, première échéance, intervalle, puis chaque traite modifiable
 * (date, montant, facture couverte) ; ajout / retrait de lignes.
 */
export function EditeurEcheancier({ parts, factures, lignes, onChange, params, onParams }: {
  parts: { factureId: number | null; montant: number }[]; factures: { id: number; numero: string }[];
  lignes: LigneEcheance[]; onChange: (l: LigneEcheance[]) => void;
  params: { nb: number; premiere: string; intervalle: number }; onParams: (p: { nb: number; premiere: string; intervalle: number }) => void;
}) {
  const aCouvrir = r3(parts.reduce((s, p) => s + p.montant, 0));
  const total = r3(lignes.reduce((s, l) => s + (l.montant || 0), 0));
  const regenerer = (p = params) => onChange(calculerEcheancier(parts, p.nb, p.premiere, p.intervalle));
  const setP = (n: Partial<typeof params>) => { const p = { ...params, ...n }; onParams(p); regenerer(p); };
  const maj = (cle: number, n: Partial<LigneEcheance>) => onChange(lignes.map((l) => (l.cle === cle ? { ...l, ...n } : l)));
  const ecart = r3(aCouvrir - total);
  return (
    <div className="echeancier">
      <div className="form-grille">
        <Field label="Nombre de traites"><input type="number" min={1} max={60} value={params.nb} onChange={(e) => setP({ nb: Math.max(1, Number(e.target.value) || 1) })} /></Field>
        <Field label="Première échéance"><input type="date" value={params.premiere} onChange={(e) => setP({ premiere: e.target.value })} /></Field>
        <Field label="Intervalle (jours)"><input type="number" min={0} value={params.intervalle} onChange={(e) => setP({ intervalle: Number(e.target.value) || 0 })} /></Field>
        <div className="field"><span>&nbsp;</span><button type="button" className="btn" onClick={() => regenerer()}>Recalculer l'échéancier</button></div>
      </div>
      <table className="table edit compacte">
        <thead><tr><th>#</th>{factures.length > 1 && <th>Facture</th>}<th>Échéance</th><th className="num">Montant</th><th></th></tr></thead>
        <tbody>
          {lignes.map((l, i) => (
            <tr key={l.cle}>
              <td>{i + 1}</td>
              {factures.length > 1 && <td><select value={l.factureId ?? ""} onChange={(e) => maj(l.cle, { factureId: e.target.value ? Number(e.target.value) : null })}>
                <Options items={factures} label="numero" vide="(sans facture)" /></select></td>}
              <td><input type="date" value={l.dateEcheance} onChange={(e) => maj(l.cle, { dateEcheance: e.target.value })} /></td>
              <td className="num"><input type="number" step="any" value={l.montant} onChange={(e) => maj(l.cle, { montant: Number(e.target.value) })} style={{ textAlign: "right" }} /></td>
              <td><button type="button" className="btn lien" title="Retirer" onClick={() => onChange(lignes.filter((x) => x.cle !== l.cle))}>✕</button></td>
            </tr>
          ))}
          {lignes.length === 0 && <tr><td colSpan={5} className="vide">Aucune traite : cochez la facture à couvrir ou recalculez.</td></tr>}
        </tbody>
        <tfoot><tr>
          <td colSpan={factures.length > 1 ? 3 : 2}>
            <button type="button" className="btn petit" onClick={() => {
              const der = lignes[lignes.length - 1];
              onChange([...lignes, { cle: cleEch++, factureId: der?.factureId ?? parts[0]?.factureId ?? null,
                dateEcheance: addDays(der?.dateEcheance ?? params.premiere, params.intervalle || 30), montant: Math.max(0, ecart) }]);
            }}>+ Ajouter une traite</button>
            {" "}{lignes.length} traite(s) {Math.abs(ecart) > 0.0005 && <span className="rouge">· écart avec le montant à couvrir : {money(ecart)}</span>}
          </td>
          <td className="num"><b>{money(total)}</b><div className="aide">à couvrir {money(aCouvrir)}</div></td><td></td>
        </tr></tfoot>
      </table>
    </div>
  );
}

/** Fiche d'une traite : modification (avant remise à l'encaissement), suppression, impression. */
export function TraiteModal({ id, onClose, onDone }: { id: number; onClose: () => void; onDone: () => void }) {
  const l = useListes();
  const { data, error } = useLoad<any>(`/traites/${id}`, [id]);
  const [t, setT] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  if (data && !t) setT(data);
  if (!t) return <Modal titre="Traite" onClose={onClose}><Erreur msg={error} />{!error && "Chargement…"}</Modal>;
  const b = bind(t, setT);
  const modifiable = ["Emise", "Acceptee", "Impayee"].includes(t.statut);
  const supprimable = t.statut !== "Payee" && !t.reglementId;
  return (
    <Modal titre={`Traite ${t.numero}`} onClose={onClose}>
      <Erreur msg={err} />
      <p><Badge statut={t.statut} libelle={STATUTS_TRAITE[t.statut]} />{t.document && <> · facture <Link to={`/documents/voir/${t.documentId}`} onClick={onClose}>{t.document.numero}</Link></>}
        {!modifiable && <span className="aide"> — {t.statut === "Payee" ? "payée : non modifiable" : t.statut === "RemiseEncaissement" ? "remise à l'encaissement : annulez le bordereau pour la modifier" : "non modifiable"}</span>}</p>
      <fieldset disabled={!modifiable} style={{ border: 0, padding: 0, margin: 0 }}>
        <div className="form-grille">
          <Field label="Montant"><input {...b.num("montant")} /></Field>
          <Field label="Échéance"><input {...b.date("dateEcheance")} /></Field>
          <Field label="Lieu de création"><input {...b.text("lieuCreation")} /></Field>
          <Field label="Banque du tiré"><select {...b.select("banqueId")}><Options items={l?.banques} label="nom" /></select></Field>
          <Field label="Agence"><input {...b.text("agence")} /></Field>
          <Field label="RIB du tiré"><input {...b.text("ribTire")} maxLength={24} /></Field>
          <Field label="Tiré"><input {...b.text("nomTire")} /></Field>
          <Field label="Adresse du tiré"><input {...b.text("adresseTire")} /></Field>
          <Field label="Notes" large><input {...b.text("notes")} /></Field>
        </div>
      </fieldset>
      <div className="actions" style={{ marginTop: 14 }}>
        {supprimable && <button className="btn danger d-supprimer" onClick={async () => {
          if (await action(() => api.del(`/traites/${id}`).then(() => true), setErr, `Supprimer définitivement la traite ${t.numero} ?`)) onDone();
        }}>Supprimer</button>}
        <a className="btn" href={`/impression/traites?ids=${id}`} target="_blank">Imprimer</a>
        <span style={{ flex: 1 }} />
        <button className="btn" onClick={onClose}>Fermer</button>
        {modifiable && <button className="btn primaire d-modifier" onClick={async () => {
          if (await action(() => api.put(`/traites/${id}`, t).then(() => true), setErr)) onDone();
        }}>Enregistrer</button>}
      </div>
    </Modal>
  );
}

const SUIVANT: Record<string, string[]> = {
  Emise: ["Acceptee", "Annulee"],
  Acceptee: ["RemiseEncaissement", "Payee", "Annulee"],
  RemiseEncaissement: ["Payee", "Impayee"],
  Impayee: ["RemiseEncaissement", "Annulee"],
  Payee: [], Annulee: [],
};

export default function Traites() {
  const [f, setF] = useFiltres();
  const { data, error, reload } = useLoad<any[]>(`/traites${qs(parametres(f))}`);
  const l = useListes();
  const champs: ChampFiltre[] = [
    { type: "dates", du: "echeanceDu", au: "echeanceAu", label: "Échéance" },
    { type: "dates", du: "du", au: "au", label: "Création" },
    { type: "texte", cle: "numero", label: "N° de traite" },
    { type: "texte", cle: "facture", label: "N° de facture" },
    { type: "tiers", cle: "tierId", label: "Client", tiers: "client" },
    { type: "select", cle: "statut", label: "Statut", tous: "Tous statuts", options: Object.entries(STATUTS_TRAITE) as [string, string][] },
    { type: "select", cle: "banqueId", label: "Banque", tous: "Toutes", options: (l.banques ?? []).map((b: any) => [String(b.id), b.sigle || b.nom] as [string, string]) },
    { type: "montants", min: "montantMin", max: "montantMax", label: "Montant" },
    { type: "case", cle: "echues", label: "Échues non payées" },
    { type: "texte", cle: "q", label: "Recherche", placeholder: "Tiré, RIB, notes…", large: true },
  ];
  const [sel, setSel] = useState<number[]>([]);
  const [err, setErr] = useState<string | null>(null);
  const [ouverte, setOuverte] = useState<number | null>(null);
  const total = data?.filter((t) => sel.includes(t.id)).reduce((s, t) => s + t.montant, 0) ?? 0;
  return (
    <>
      <PageHeader titre="Traites (lettres de change)">
        <a className={`btn ${sel.length ? "primaire" : "desactive"}`} href={sel.length ? `/impression/traites?ids=${sel.join(",")}` : undefined} target="_blank">
          Imprimer la sélection ({sel.length}) — {money(total)}
        </a>
      </PageHeader>
      <BarreFiltres champs={champs} f={f} setF={setF} />
      <Erreur msg={error ?? err} />
      <table className="table">
        <thead><tr><th><input type="checkbox" checked={!!data?.length && sel.length === data.length} onChange={(e) => setSel(e.target.checked ? data!.map((t) => t.id) : [])} /></th>
          <th>N°</th><th>Facture</th><th>Tiré</th><th>Banque / RIB</th><th>Création</th><th>Échéance</th><th className="num">Montant</th><th>Statut</th><th>Action</th></tr></thead>
        <tbody>
          {data?.map((t) => (
            <tr key={t.id}>
              <td><input type="checkbox" checked={sel.includes(t.id)} onChange={(e) => setSel(e.target.checked ? [...sel, t.id] : sel.filter((x) => x !== t.id))} /></td>
              <td><button className="btn lien" onClick={() => setOuverte(t.id)} title="Ouvrir : modifier, supprimer, imprimer">{t.numero}</button></td>
              <td>{t.document && <Link to={`/documents/voir/${t.documentId}`}>{t.document.numero}</Link>}</td>
              <td>{t.nomTire}</td>
              <td>{t.banque?.sigle ?? t.banque?.nom} <small>{t.ribTire}</small></td>
              <td>{date(t.dateCreation)}</td>
              <td className={t.dateEcheance < new Date().toISOString().slice(0, 10) && !["Payee", "Annulee"].includes(t.statut) ? "rouge" : ""}>{date(t.dateEcheance)}</td>
              <td className="num">{money(t.montant)}</td>
              <td><Badge statut={t.statut} libelle={STATUTS_TRAITE[t.statut]} /></td>
              <td>
                {SUIVANT[t.statut].length > 0 && (
                  <select value="" onChange={async (e) => {
                    const s = e.target.value;
                    if (await action(() => api.post(`/traites/${t.id}/statut`, { statut: s }), setErr,
                      s === "Payee" ? "Marquer payée ? Un règlement sera créé et imputé sur la facture." : undefined)) reload();
                  }}>
                    <option value="">Changer…</option>
                    {SUIVANT[t.statut].map((s) => <option key={s} value={s}>{STATUTS_TRAITE[s]}</option>)}
                  </select>
                )}
                {t.statut !== "Payee" && !t.reglementId && <button className="btn lien d-supprimer" title="Supprimer" onClick={async () => {
                  if (await action(() => api.del(`/traites/${t.id}`).then(() => true), setErr, `Supprimer définitivement la traite ${t.numero} ?`)) reload();
                }}>✕</button>}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      {ouverte && <TraiteModal id={ouverte} onClose={() => setOuverte(null)} onDone={() => { setOuverte(null); reload(); }} />}
    </>
  );
}
