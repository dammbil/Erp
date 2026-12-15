import { useEffect, useMemo, useState } from "react";
import { api } from "../api";
import { usePeut } from "../App";
import { Badge, Erreur, Field, Info, Modal, action, useLoad } from "../ui";
import { locale } from "../i18n";

type Modele = { id: number; type: string; libelle: string; nomFichier: string; taille: number; parDefaut: boolean; actif: boolean; notes?: string; utilisateur?: string; modifieLe: string };
type Champ = { nom: string; groupe: string; libelle: string; exemple: string; types?: string[] | null };
type Types = { types: { type: string; libelle: string }[]; pdf: boolean };

// Modèles actifs et types partagés par tous les écrans qui proposent un document (une seule requête)
let cache: Promise<[Modele[], Types]> | null = null;
function charger() {
  cache ??= Promise.all([api.get<Modele[]>("/rh/modeles-documents?actifs=true"), api.get<Types>("/rh/modeles-documents/types")]).catch((e) => { cache = null; throw e; });
  return cache;
}
const oublier = () => { cache = null; };

export function useModeles(types: string[]) {
  const [res, setRes] = useState<{ modeles: Modele[]; pdf: boolean } | null>(null);
  const cle = types.join(",");
  useEffect(() => {
    let vivant = true;
    charger().then(([m, t]) => { if (vivant) setRes({ modeles: m.filter((x) => types.includes(x.type)), pdf: t.pdf }); }).catch(() => setRes({ modeles: [], pdf: false }));
    return () => { vivant = false; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cle]);
  return res;
}

/**
 * Documents Word d'un employé, d'un contrat, d'un bulletin… remplis depuis les modèles importés (Paramètres RH › Modèles de documents).
 * `chemin` est la fin de l'adresse : « employe/12 », « bulletin/40 », « retenue/12?annee=2026 ».
 */
export function DocumentsWord({ types, chemin, compact }: { types: string[]; chemin: string; compact?: boolean }) {
  const r = useModeles(types);
  const [choix, setChoix] = useState<number | null>(null);
  if (!r || r.modeles.length === 0) return null;
  const m = r.modeles.find((x) => x.id === choix) ?? r.modeles[0];
  const [base, requete] = chemin.split("?");
  const url = (pdf: boolean) => `/api/rh/modeles-documents/${m.id}/${base}${requete || pdf ? "?" : ""}${requete ?? ""}${requete && pdf ? "&" : ""}${pdf ? "format=pdf" : ""}`;
  if (compact) return <>
    <a href={url(false)} title={m.libelle}>Word</a>{r.pdf && <> · <a href={url(true)} target="_blank" rel="noreferrer" title={m.libelle}>PDF</a></>}
  </>;
  return (
    <span className="documents-word">
      <span className="aide">Modèle Word :</span>
      {r.modeles.length > 1
        ? <select value={m.id} onChange={(e) => setChoix(Number(e.target.value))} title="Modèle de document">{r.modeles.map((x) => <option key={x.id} value={x.id}>{x.libelle}</option>)}</select>
        : <b>{m.libelle}</b>}
      <a className="btn" href={url(false)}>Word</a>
      {r.pdf && <a className="btn" href={url(true)} target="_blank" rel="noreferrer">PDF</a>}
    </span>
  );
}

const taille = (o: number) => (o < 1024 * 1024 ? `${Math.max(1, Math.round(o / 1024))} Ko` : `${(o / 1024 / 1024).toFixed(1)} Mo`);

/** Paramètres RH › Modèles de documents : import des modèles Word, exemples à télécharger et champs disponibles. */
export function ModelesDocumentsRh() {
  const peut = usePeut();
  const { data, error, reload } = useLoad<Modele[]>("/rh/modeles-documents");
  const { data: types } = useLoad<Types>("/rh/modeles-documents/types");
  const [edition, setEdition] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [remarques, setRemarques] = useState<string[] | null>(null);
  const [typeChamps, setTypeChamps] = useState("Attestation");
  const libelles = useMemo(() => Object.fromEntries((types?.types ?? []).map((t) => [t.type, t.libelle])), [types]);
  const apres = (r: any) => { oublier(); reload(); setEdition(null); setRemarques(r?.remarques ?? []); };

  return (
    <>
      <Info>{"Importez vos propres modèles Word (.docx) : attestation et certificat de travail, fiche individuelle, contrat, bulletin de paie, lettres de sanction, certificat de retenue ou tout autre document. Écrivez dans le document les champs entre doubles accolades, par exemple {{employe.nom_complet}} : à l'édition, ils sont remplacés par les données de l'employé ; la mise en page, le logo et les en-têtes du modèle sont conservés. Pour un tableau qui se répète (lignes du bulletin, mois de l'année), placez les champs {{ligne.…}} ou {{mois.…}} dans une seule ligne du tableau. Les champs de publipostage Word (MERGEFIELD) sont aussi reconnus."}</Info>
      <Erreur msg={err ?? error} />
      {remarques && (remarques.length === 0
        ? <div className="alerte succes">Modèle enregistré : tous les champs sont reconnus.</div>
        : <div className="alerte avertissement">Modèle enregistré. À vérifier :<ul>{remarques.map((r, i) => <li key={i}>{r}</li>)}</ul></div>)}
      <div className="filtres">
        {peut("rh", "creer") && <button className="btn primaire" onClick={() => { setRemarques(null); setEdition({ type: "Attestation", libelle: "", parDefaut: false, actif: true, notes: "" }); }}>+ Importer un modèle</button>}
        {types && !types.pdf && <span className="aide">Édition en PDF : installez LibreOffice sur le serveur (sinon, documents en Word uniquement).</span>}
      </div>
      <table className="table">
        <thead><tr><th>Document</th><th>Modèle</th><th>Fichier</th><th>Par défaut</th><th>État</th><th>Modifié le</th><th></th></tr></thead>
        <tbody>
          {(data ?? []).map((m) => (
            <tr key={m.id} className={m.actif ? "" : "aide"}>
              <td>{libelles[m.type] ?? m.type}</td><td><b>{m.libelle}</b>{m.notes && <div className="aide">{m.notes}</div>}</td>
              <td><a href={`/api/rh/modeles-documents/${m.id}/fichier`}>{m.nomFichier}</a> <span className="aide">{taille(m.taille)}</span></td>
              <td>{m.parDefaut ? "✓" : ""}</td><td><Badge statut={m.actif ? "Actif" : "Inactif"} libelle={m.actif ? "Actif" : "Désactivé"} /></td>
              <td>{new Date(m.modifieLe).toLocaleDateString(locale)} <span className="aide">{m.utilisateur}</span></td>
              <td className="actions-ligne">
                {peut("rh", "modifier") && <button className="btn" onClick={() => { setRemarques(null); setEdition({ ...m }); }}>Modifier</button>}
                {peut("rh", "supprimer") && <button className="btn d-supprimer" onClick={() => action(() => api.del(`/rh/modeles-documents/${m.id}`), setErr, `Supprimer le modèle « ${m.libelle} » ?`).then((r) => { if (r !== undefined) { oublier(); reload(); } })}>Supprimer</button>}
              </td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={7} className="aide">Aucun modèle importé : les documents s'impriment avec la présentation standard de l'ERP.</td></tr>}
        </tbody>
      </table>

      <h3>Modèles d'exemple à adapter dans Word</h3>
      <div className="filtres">
        {(types?.types ?? []).map((t) => <a key={t.type} className="btn" href={`/api/rh/modeles-documents/exemple/${t.type}`}>{t.libelle}</a>)}
      </div>

      <h3>Champs disponibles</h3>
      <div className="filtres">
        <select value={typeChamps} onChange={(e) => setTypeChamps(e.target.value)}>{(types?.types ?? []).map((t) => <option key={t.type} value={t.type}>{t.libelle}</option>)}</select>
        <span className="aide">Cliquez sur un champ pour le copier, puis collez-le dans Word.</span>
      </div>
      <Champs type={typeChamps} />

      {edition && <EditionModele m={edition} types={types?.types ?? []} onClose={() => setEdition(null)} onOk={apres} />}
    </>
  );
}

function Champs({ type }: { type: string }) {
  const { data } = useLoad<Champ[]>(`/rh/modeles-documents/champs?type=${type}`, [type]);
  const [copie, setCopie] = useState<string | null>(null);
  const groupes = useMemo(() => {
    const g: Record<string, Champ[]> = {};
    (data ?? []).forEach((c) => { (g[c.groupe] ??= []).push(c); });
    return Object.entries(g);
  }, [data]);
  const copier = (nom: string) => {
    const texte = `{{${nom}}}`;
    navigator.clipboard?.writeText(texte).then(() => { setCopie(nom); setTimeout(() => setCopie(null), 1500); }).catch(() => undefined);
  };
  return (
    <table className="table">
      <thead><tr><th>Champ à écrire dans Word</th><th>Contenu</th><th>Exemple</th></tr></thead>
      {groupes.map(([g, champs]) => (
        <tbody key={g}>
          <tr><th colSpan={3}>{g}</th></tr>
          {champs.map((c) => (
            <tr key={c.nom}>
              <td><code data-no-i18n className="champ-copie" onClick={() => copier(c.nom)} title="Copier">{`{{${c.nom}}}`}</code>{copie === c.nom && <span className="vert"> ✓</span>}</td>
              <td>{c.libelle}</td><td className="aide" data-no-i18n>{c.exemple}</td>
            </tr>
          ))}
        </tbody>
      ))}
    </table>
  );
}

function EditionModele({ m, types, onClose, onOk }: { m: any; types: { type: string; libelle: string }[]; onClose: () => void; onOk: (r: any) => void }) {
  const [v, setV] = useState<any>(m);
  const [fichier, setFichier] = useState<File | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [envoi, setEnvoi] = useState(false);
  const enregistrer = async () => {
    if (!v.id && !fichier) { setErr("Choisissez le fichier Word du modèle (.docx)."); return; }
    const fd = new FormData();
    if (fichier) fd.append("fichier", fichier);
    fd.append("type", v.type); fd.append("libelle", v.libelle ?? ""); fd.append("parDefaut", String(!!v.parDefaut));
    fd.append("actif", String(v.actif !== false)); fd.append("notes", v.notes ?? "");
    setEnvoi(true); setErr(null);
    try { onOk(await api.envoyer(v.id ? `/rh/modeles-documents/${v.id}` : "/rh/modeles-documents", fd)); }
    catch (e: any) { setErr(e.message); }
    finally { setEnvoi(false); }
  };
  return (
    <Modal titre={v.id ? "Modifier le modèle" : "Importer un modèle de document"} onClose={onClose}>
      <div className="form-grille">
        <Field label="Document"><select value={v.type} onChange={(e) => setV({ ...v, type: e.target.value })}>{types.map((t) => <option key={t.type} value={t.type}>{t.libelle}</option>)}</select></Field>
        <Field label="Nom du modèle" aide="Vide : nom du fichier"><input value={v.libelle ?? ""} onChange={(e) => setV({ ...v, libelle: e.target.value })} /></Field>
        <Field label={v.id ? "Remplacer le fichier (.docx)" : "Fichier Word (.docx)"} large>
          <input type="file" accept=".docx,application/vnd.openxmlformats-officedocument.wordprocessingml.document" onChange={(e) => setFichier(e.target.files?.[0] ?? null)} />
        </Field>
        <Field label="Modèle par défaut" aide="Proposé en premier pour ce document"><input type="checkbox" checked={!!v.parDefaut} onChange={(e) => setV({ ...v, parDefaut: e.target.checked })} /></Field>
        {v.id && <Field label="Actif"><input type="checkbox" checked={v.actif !== false} onChange={(e) => setV({ ...v, actif: e.target.checked })} /></Field>}
        <Field label="Notes" large><textarea rows={2} value={v.notes ?? ""} onChange={(e) => setV({ ...v, notes: e.target.value })} /></Field>
      </div>
      <Erreur msg={err} />
      <div className="modal-actions">
        <button className="btn" onClick={onClose}>Annuler</button>
        <button className="btn primaire" disabled={envoi} onClick={enregistrer}>{envoi ? "Envoi…" : "Enregistrer"}</button>
      </div>
    </Modal>
  );
}
