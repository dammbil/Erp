import { useState } from "react";
import { qs } from "../api";
import { Modal, Options, useLoad } from "../ui";
import ArticlePicker from "./ArticlePicker";

type Ligne = { id: number; code: string; designation: string; quantite: number };

/** Choix des articles, des quantités et du modèle avant l'impression des étiquettes. */
export default function EtiquettesModal({ initiales, onClose }: { initiales: Ligne[]; onClose: () => void }) {
  const { data: modeles } = useLoad<any[]>("/etiquettes/modeles");
  const [lignes, setLignes] = useState<Ligne[]>(initiales);
  const [modele, setModele] = useState<number | null>(null);
  const [depart, setDepart] = useState(1);
  const m = modeles?.find((x) => x.id === (modele ?? modeles?.[0]?.id));
  const total = lignes.reduce((s, l) => s + (l.quantite || 0), 0);
  function imprimer() {
    const articles = lignes.filter((l) => l.quantite > 0).map((l) => `${l.id}:${l.quantite}`).join(",");
    window.open(`/impression/etiquettes${qs({ articles, modele: m?.id, depart: m?.support === "Planche" ? depart - 1 : null })}`, "_blank");
    onClose();
  }
  return (
    <Modal titre="Impression d'étiquettes" onClose={onClose} large>
      <div className="form-grille">
        <div className="field"><span>Modèle</span>
          <select value={m?.id ?? ""} onChange={(e) => setModele(Number(e.target.value))}><Options items={modeles ?? undefined} label="nom" vide={false} /></select></div>
        {m?.support === "Planche" && <div className="field"><span>Commencer à la case</span>
          <input type="number" min={1} max={m.colonnes * m.lignes} value={depart} onChange={(e) => setDepart(Number(e.target.value) || 1)} />
          <small>Pour réutiliser une planche entamée</small></div>}
      </div>
      <table className="table edit" style={{ marginTop: 12 }}>
        <thead><tr><th>Code</th><th>Désignation</th><th style={{ width: 120 }}>Étiquettes</th><th></th></tr></thead>
        <tbody>
          {lignes.map((l, i) => (
            <tr key={l.id}>
              <td>{l.code}</td><td>{l.designation}</td>
              <td><input type="number" min={0} value={l.quantite} onChange={(e) => setLignes(lignes.map((x, j) => j === i ? { ...x, quantite: Math.max(0, Number(e.target.value)) } : x))} /></td>
              <td><button className="btn lien" onClick={() => setLignes(lignes.filter((_, j) => j !== i))}>✕</button></td>
            </tr>
          ))}
          <tr><td colSpan={4}><ArticlePicker label="" placeholder="+ Ajouter un article…" onChange={(a) => {
            if (!lignes.some((x) => x.id === a.id)) setLignes([...lignes, { id: a.id, code: a.code, designation: a.designation, quantite: 1 }]);
          }} /></td></tr>
        </tbody>
      </table>
      <div className="actions" style={{ marginTop: 14 }}>
        <span className="aide">{total} étiquette(s){m ? ` · ${Number(m.largeurMm)} × ${Number(m.hauteurMm)} mm` : ""}</span>
        <span style={{ flex: 1 }} />
        <button className="btn" onClick={onClose}>Annuler</button>
        <button className="btn primaire" disabled={!total || !m} onClick={imprimer}>Imprimer</button>
      </div>
    </Modal>
  );
}
