import { useRef, useState } from "react";
import { api } from "../api";
import { Erreur, Field, Info, Modal } from "../ui";

type Resultat = { simulation: boolean; feuille: string; lignes: number; crees: number; misAJour: number; ignores: number; anomalies: string[] };

/**
 * Export d'une liste en classeur Excel et import du même classeur : modèle vide, vérification sans enregistrement, puis import.
 * `base` est la racine de l'API du module (« /immobilisations », « /gmao », « /parc ») ; `parametres` s'ajoutent à l'export.
 */
export default function ExcelListe({ base, objet, peutImporter, parametres, onImporte }: {
  base: string; objet: string; peutImporter: boolean; parametres?: Record<string, string | boolean | null | undefined>; onImporte?: () => void;
}) {
  const [ouvert, setOuvert] = useState(false);
  const p = new URLSearchParams();
  Object.entries(parametres ?? {}).forEach(([k, v]) => { if (v !== undefined && v !== null && v !== "" && v !== false) p.set(k, String(v)); });
  const urlExport = `/api${base}/excel/export${p.toString() ? `?${p}` : ""}`;
  return (
    <>
      <a className="btn" href={urlExport} title="Exporter la liste dans un classeur Excel">Exporter (Excel)</a>
      {peutImporter && <button className="btn" onClick={() => setOuvert(true)}>Importer (Excel)</button>}
      {ouvert && <ImportExcel base={base} objet={objet} onClose={() => setOuvert(false)} onImporte={onImporte} />}
    </>
  );
}

function ImportExcel({ base, objet, onClose, onImporte }: { base: string; objet: string; onClose: () => void; onImporte?: () => void }) {
  const [fichier, setFichier] = useState<File | null>(null);
  const [maj, setMaj] = useState(true);
  const [res, setRes] = useState<Resultat | null>(null);
  const [verifie, setVerifie] = useState(false);
  const [envoi, setEnvoi] = useState(false);
  const [err, setErr] = useState<string | null>(null);
  const champ = useRef<HTMLInputElement>(null);

  const envoyer = async (simulation: boolean) => {
    if (!fichier) return;
    if (!simulation && !window.confirm("Importer le fichier ? Les lignes valides sont enregistrées, les autres sont listées dans le bilan.")) return;
    const fd = new FormData();
    fd.append("fichier", fichier);
    fd.append("mettreAJour", String(maj));
    fd.append("simulation", String(simulation));
    setEnvoi(true); setErr(null);
    try {
      const r = await api.envoyer<Resultat>(`${base}/excel/import`, fd);
      setRes(r);
      setVerifie(simulation);
      if (!simulation) onImporte?.();
    } catch (e: any) { setErr(e.message); setRes(null); setVerifie(false); }
    finally { setEnvoi(false); }
  };
  const choisir = (f: File | null) => { setFichier(f); setRes(null); setVerifie(false); setErr(null); };

  return (
    <Modal titre={`Importer : ${objet}`} onClose={onClose}>
      <Info>Remplissez le modèle (ou modifiez un export) : une ligne par fiche. Une fiche existante est reconnue par son code et mise à jour ;
        une cellule vide garde la valeur existante. Vérifiez d'abord le fichier : rien n'est enregistré tant que vous n'avez pas importé.</Info>
      <div className="filtres">
        <a className="btn" href={`/api${base}/excel/modele`}>Télécharger le modèle</a>
      </div>
      <div className="form-grille">
        <Field label="Fichier Excel (.xlsx)">
          <input ref={champ} type="file" accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" onChange={(e) => choisir(e.target.files?.[0] ?? null)} />
        </Field>
        <Field label="Mettre à jour les fiches existantes" aide="Sinon, les lignes déjà présentes sont laissées telles quelles">
          <input type="checkbox" checked={maj} onChange={(e) => { setMaj(e.target.checked); setRes(null); setVerifie(false); }} />
        </Field>
      </div>
      <Erreur msg={err} />
      {res && (
        <div className="carte" style={{ marginTop: 8 }}>
          <h3>{res.simulation ? "Vérification (rien n'a été enregistré)" : "Import terminé"}</h3>
          <table className="table">
            <tbody>
              <tr><td>Lignes lues</td><td className="num">{res.lignes}</td></tr>
              <tr><td>{res.simulation ? "À créer" : "Créées"}</td><td className="num">{res.crees}</td></tr>
              <tr><td>{res.simulation ? "À mettre à jour" : "Mises à jour"}</td><td className="num">{res.misAJour}</td></tr>
              <tr><td>Ignorées</td><td className="num">{res.ignores}</td></tr>
            </tbody>
          </table>
          {res.anomalies.length > 0 && <>
            <p className="aide"><b>Anomalies</b></p>
            <div className="aide" style={{ maxHeight: 220, overflow: "auto" }}>{res.anomalies.slice(0, 200).map((a, i) => <div key={i}>{a}</div>)}</div>
            {res.anomalies.length > 200 && <p className="aide">{`… ${res.anomalies.length - 200} autre(s)`}</p>}
          </>}
        </div>
      )}
      <div className="modal-actions">
        <button className="btn" onClick={onClose}>Fermer</button>
        <button className="btn" disabled={!fichier || envoi} onClick={() => envoyer(true)}>{envoi ? "Lecture…" : "Vérifier le fichier"}</button>
        <button className="btn primaire" disabled={!fichier || envoi || !verifie || (res?.crees ?? 0) + (res?.misAJour ?? 0) === 0} onClick={() => envoyer(false)}>Importer</button>
      </div>
    </Modal>
  );
}
