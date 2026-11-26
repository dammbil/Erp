import { useRef, useState } from "react";
import { api, qs } from "../api";
import { date } from "../format";
import { Erreur, action, useLoad } from "../ui";

const taille = (o: number) => (o > 1048576 ? `${(o / 1048576).toFixed(1)} Mo` : `${Math.max(1, Math.round(o / 1024))} Ko`);

/** Pièces jointes d'un document (scan PDF de la facture, photos, XML…), 10 Mo maximum par fichier. */
export default function PiecesJointes({ entite, id, lectureSeule }: { entite: string; id: number; lectureSeule?: boolean }) {
  const { data, reload } = useLoad<any[]>(`/pieces-jointes${qs({ entite, id })}`, [entite, id]);
  const [err, setErr] = useState<string | null>(null);
  const [envoi, setEnvoi] = useState(false);
  const input = useRef<HTMLInputElement>(null);

  async function ajouter(fichiers: FileList | null) {
    if (!fichiers?.length) return;
    setEnvoi(true);
    for (const fic of Array.from(fichiers)) {
      const fd = new FormData();
      fd.append("entite", entite); fd.append("id", String(id)); fd.append("fichier", fic);
      if (!(await action(() => api.envoyer("/pieces-jointes", fd), setErr))) break;
    }
    setEnvoi(false);
    if (input.current) input.current.value = "";
    reload();
  }

  return (
    <div className="carte">
      <h2>Pièces jointes {data && data.length > 0 && `(${data.length})`}</h2>
      <Erreur msg={err} />
      <table className="table">
        <tbody>
          {data?.map((p) => (
            <tr key={p.id}>
              <td><a href={`/api/pieces-jointes/${p.id}?apercu=true`} target="_blank" rel="noreferrer">{p.nomFichier}</a></td>
              <td className="aide">{taille(p.taille)}</td><td className="aide">{date(p.ajouteLe)} {p.ajoutePar}</td>
              <td><a className="btn petit" href={`/api/pieces-jointes/${p.id}`}>Télécharger</a>{" "}
                {!lectureSeule && <button className="btn petit danger d-supprimer" onClick={async () => {
                  if (await action(() => api.del(`/pieces-jointes/${p.id}`).then(() => true), setErr, `Supprimer ${p.nomFichier} ?`)) reload();
                }}>✕</button>}</td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td className="vide">Aucune pièce jointe.</td></tr>}
        </tbody>
      </table>
      {!lectureSeule && (
        <label className="btn d-modifier" style={{ marginTop: 8, display: "inline-block" }}>
          {envoi ? "Envoi…" : "+ Joindre un fichier (PDF, image…)"}
          <input ref={input} type="file" multiple accept=".pdf,.jpg,.jpeg,.png,.xml,.xlsx,.docx" style={{ display: "none" }} onChange={(e) => ajouter(e.target.files)} />
        </label>
      )}
    </div>
  );
}
