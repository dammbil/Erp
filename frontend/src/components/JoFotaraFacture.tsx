import { useState } from "react";
import { api } from "../api";
import { money } from "../format";
import { STATUTS_JO } from "../pays";
import { Badge, Erreur, Field, Info, Modal, action, useLoad } from "../ui";
import QrCode from "./QrCode";

/** Encadré « JoFotara » d'une facture / d'un avoir validé : contrôle, XML UBL, envoi, constat après vérification sur le portail. */
export default function JoFotaraFacture({ docId, parametres }: { docId: number; parametres: any }) {
  const { data: ef, reload } = useLoad(`/jofotara/${docId}`, [docId]);
  const [controle, setControle] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);
  const [occupe, setOccupe] = useState(false);
  const [constat, setConstat] = useState(false);
  const [qr, setQr] = useState("");
  if (!parametres?.joFotaraActive) return null;
  const etat = ef?.statut ?? "NonGeneree";
  const run = async (url: string, conf?: string) => {
    setOccupe(true);
    try { const r = await action(() => api.post(url), setErr, conf); if (r) { setInfo(r.message ?? null); reload(); } } finally { setOccupe(false); }
  };
  return (
    <div className="carte">
      <h2>JoFotara <Badge statut={etat === "Accepte" ? "Valide" : etat === "Rejete" || etat === "Erreur" ? "Annule" : "Brouillon"} libelle={STATUTS_JO[etat] ?? "Non déclarée"} />
        {ef?.icv && <small className="aide">ICV {ef.icv} · UUID {ef.uuid}</small>}</h2>
      <Erreur msg={err} />
      {info && <Info>{info}</Info>}
      {ef?.message && etat !== "Accepte" && <div className="alerte info">{ef.message}</div>}
      {etat === "Accepte" && ef?.qrContenu && (
        <div className="ttn-ref"><QrCode valeur={ef.qrContenu} taille={110} /><div>Acceptée par JoFotara<br /><small className="aide">UUID {ef.uuid}</small></div></div>
      )}
      <div className="actions">
        <button className="btn" disabled={occupe} onClick={async () => { const r = await action(() => api.get(`/jofotara/${docId}/controle`), setErr); if (r) setControle(r); }}>Contrôler</button>
        {etat !== "Accepte" && etat !== "Envoye" && <button className="btn" disabled={occupe} onClick={() => run(`/jofotara/${docId}/generer`)}>Générer le XML</button>}
        {etat !== "Accepte" && <button className="btn primaire" disabled={occupe} onClick={() => run(`/jofotara/${docId}/envoyer`,
          etat === "Envoye" ? "Renvoyer le même XML (même UUID et ICV) ? Vérifiez d'abord sur le portail que la facture n'y figure pas." : "Envoyer cette pièce à JoFotara ? Une facture acceptée ne se corrige que par un avoir.")}>
          {etat === "Envoye" ? "Renvoyer à l'identique" : "Envoyer à JoFotara"}</button>}
        {etat === "Envoye" && <button className="btn" onClick={() => setConstat(true)}>Constater (portail)</button>}
        {ef?.statut && <a className="btn" href={`/api/jofotara/${docId}/xml`} target="_blank" rel="noreferrer">XML UBL</a>}
      </div>
      {controle && (
        <Modal titre={`Contrôle JoFotara — type ${controle.typeCode} / ${controle.typeNom}`} onClose={() => setControle(null)}>
          {controle.erreurs.length === 0 ? <Info>Conforme : la pièce peut être envoyée.</Info>
            : <div className="alerte erreur"><ul>{controle.erreurs.map((e: string) => <li key={e}>{e}</li>)}</ul></div>}
          {controle.avertissements.length > 0 && <div className="alerte info"><ul>{controle.avertissements.map((e: string) => <li key={e}>{e}</li>)}</ul></div>}
          <table className="table">
            <thead><tr><th>#</th><th>Article</th><th className="num">Qté</th><th className="num">Prix</th><th className="num">Remise</th><th className="num">Montant</th><th>Cat.</th><th className="num">Taux</th><th className="num">Taxe</th></tr></thead>
            <tbody>{controle.lignes.map((l: any) => <tr key={l.id}><td>{l.id}</td><td>{l.nom}</td><td className="num">{l.quantite}</td><td className="num">{money(l.prixUnitaire)}</td>
              <td className="num">{money(l.remise)}</td><td className="num">{money(l.montant)}</td><td>{l.categorie}</td><td className="num">{l.taux} %</td><td className="num">{money(l.taxe)}</td></tr>)}</tbody>
            <tfoot><tr><th colSpan={5}>Hors taxe {money(controle.horsTaxe)} − remises {money(controle.remises)} + taxe {money(controle.taxe)}</th><th className="num" colSpan={4}>{money(controle.total)} JOD</th></tr></tfoot>
          </table>
        </Modal>
      )}
      {constat && (
        <Modal titre="Constat après vérification sur le portail JoFotara" onClose={() => setConstat(false)}>
          <Field label="QR code affiché par le portail (texte, facultatif)" large><textarea value={qr} onChange={(e) => setQr(e.target.value)} /></Field>
          <div className="actions">
            <button className="btn primaire" onClick={async () => { if (await action(() => api.post(`/jofotara/${docId}/constater`, { acceptee: true, qr }), setErr)) { setConstat(false); reload(); } }}>La facture figure sur le portail</button>
            <button className="btn" onClick={async () => { if (await action(() => api.post(`/jofotara/${docId}/constater`, { acceptee: false }), setErr)) { setConstat(false); reload(); } }}>Elle n'y figure pas (à renvoyer)</button>
          </div>
        </Modal>
      )}
    </div>
  );
}
