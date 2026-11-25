import { locale } from "../i18n";
import { useState } from "react";
import { api } from "../api";
import { STATUTS_EF, money } from "../format";
import { Badge, Erreur, Field, Info, Modal, action, useLoad } from "../ui";
import QrCode from "./QrCode";

const lire = (f: File) => f.text();

/** Onglet « Facture électronique » d'une facture / d'un avoir validé (même enchaînement que le module Dolibarr OxyPro). */
export default function EfactureFacture({ docId, parametres }: { docId: number; parametres: any }) {
  const { data, reload } = useLoad(`/efactures/${docId}`, [docId]);
  const [controle, setControle] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);
  const [occupe, setOccupe] = useState(false);
  const [saisieRef, setSaisieRef] = useState(false);
  if (!parametres?.efactureActive) return null;
  const ef = data?.efacture;
  const niveau = parametres.efactureNiveau;
  const p12 = parametres.efactureSignature === "CachetP12";
  const envoi = niveau === 3 && parametres.efactureAbonnement !== "Aucun";
  const verrou = ef && ["Envoye", "Accepte"].includes(ef.statut);
  const etat = ef ? ef.statut : "NonGeneree";

  const run = async (url: string, conf?: string, msg?: string) => {
    setOccupe(true);
    try { if (await action(() => api.post(url), setErr, conf)) { setInfo(msg ?? null); reload(); } } finally { setOccupe(false); }
  };
  const importer = async (url: string, f?: File) => {
    if (!f) return;
    const xml = await lire(f);
    if (await action(() => api.post(url, { xml }), setErr)) { setInfo("Fichier importé et vérifié."); reload(); }
  };

  return (
    <div className="carte">
      <h2>Facture électronique <Badge statut={etat} libelle={STATUTS_EF[etat]} />
        <small className="aide">niveau {niveau} · signature {p12 ? "certificat serveur" : "hors ERP"} · abonnement {parametres.efactureAbonnement.toLowerCase()}</small></h2>
      <Erreur msg={err} />
      {info && <Info>{info}</Info>}
      {ef?.referenceTtn && (
        <div className="ttn-ref"><QrCode valeur={ef.qrContenu || ef.referenceTtn} taille={96} />
          <div>Référence TTN<br /><b>{ef.referenceTtn}</b>{ef.ttnDate && <><br /><small>{ef.ttnDate}</small></>}</div></div>
      )}
      {ef?.message && <pre className={`message ${etat === "Rejete" || etat === "Erreur" ? "rouge" : ""}`}>{ef.message}</pre>}
      <div className="etapes">
        <span className={ef ? "fait" : ""}>XML TEIF</span>
        {niveau >= 2 && <span className={ef?.signe ? "fait" : ""}>Signature{ef?.signataire ? ` (${ef.signataire})` : ""}</span>}
        {niveau === 3 && <span className={verrou ? "fait" : etat === "Erreur" ? "ko" : ""}>Envoi TTN</span>}
        <span className={etat === "Accepte" ? "fait" : etat === "Rejete" ? "ko" : ""}>Validation TTN</span>
      </div>

      <div className="actions">
        <button className="btn" onClick={async () => { const r = await action(() => api.get(`/efactures/${docId}/controle`), setErr); if (r) setControle(r); }}>Contrôler</button>
        {!verrou && <button className="btn" disabled={occupe} onClick={() => run(`/efactures/${docId}/generer`)}>{ef ? "Régénérer le XML" : "Générer le XML"}</button>}
        {!verrou && niveau >= 2 && p12 && <button className="btn" disabled={occupe} onClick={() => run(`/efactures/${docId}/signer`)}>Signer</button>}
        {!verrou && niveau >= 2 && !p12 && ef && <a className="btn" href={`/api/efactures/${docId}/xml`}>XML à signer</a>}
        {!verrou && niveau >= 2 && (
          <label className="btn">Importer le XML signé<input type="file" accept=".xml" hidden onChange={(e) => importer(`/efactures/${docId}/importer-signe`, e.target.files?.[0])} /></label>
        )}
        {envoi && ef?.signe && !verrou && <button className="btn primaire" disabled={occupe} onClick={() => run(`/efactures/${docId}/envoyer`, "Déposer la facture signée chez TTN ?")}>Envoyer à TTN</button>}
        {envoi && ef && ["Envoye", "Accepte", "Rejete"].includes(etat) && <button className="btn" disabled={occupe} onClick={() => run(`/efactures/${docId}/actualiser`)}>Actualiser l'état TTN</button>}
        {!envoi && ef && etat !== "Accepte" && <>
          <button className="btn" onClick={() => setSaisieRef(true)}>Saisir la référence TTN</button>
          <label className="btn">Importer le XML validé TTN<input type="file" accept=".xml" hidden onChange={(e) => importer(`/efactures/${docId}/importer-ttn`, e.target.files?.[0])} /></label>
        </>}
      </div>

      {ef && (
        <div className="fichiers">
          Fichiers : <a href={`/api/efactures/${docId}/xml`}>TEIF</a>
          {ef.signe && <> · <a href={`/api/efactures/${docId}/xml?type=signe`}>TEIF signé</a></>}
          {ef.retourTtn && <> · <a href={`/api/efactures/${docId}/xml?type=ttn`}>TEIF validé TTN</a></>}
        </div>
      )}

      {data?.journal?.length > 0 && (
        <details className="journal">
          <summary>Journal ({data.journal.length})</summary>
          <table className="table">
            <tbody>
              {data.journal.map((j: any) => (
                <tr key={j.id}><td>{new Date(j.date).toLocaleString(locale)}</td><td>{j.operation}</td><td>{j.utilisateur}</td><td className="pre"><small>{j.message}</small></td></tr>
              ))}
            </tbody>
          </table>
        </details>
      )}

      {controle && (
        <Modal titre="Contrôles de la facture électronique" onClose={() => setControle(null)}>
          {controle.erreurs.length === 0 ? <Info>Aucune erreur bloquante : le XML est conforme au schéma TEIF 1.8.8.</Info>
            : <div className="alerte erreur"><b>Erreurs bloquantes</b><ul>{controle.erreurs.map((e: string, i: number) => <li key={i}>{e}</li>)}</ul></div>}
          {controle.avertissements.length > 0 && <div className="alerte info"><b>Avertissements</b><ul>{controle.avertissements.map((e: string, i: number) => <li key={i}>{e}</li>)}</ul></div>}
          <dl className="infos">
            <dt>Émetteur</dt><dd>{controle.matricule || "—"}</dd>
            <dt>Client</dt><dd>{controle.client ? `${controle.client.type} ${controle.client.valeur}` : "—"}</dd>
            <dt>HT / TVA / timbre</dt><dd>{money(controle.ht)} / {money(controle.tva)} / {money(controle.timbre)}</dd>
            <dt>TTC</dt><dd><b>{money(controle.ttc)}</b></dd>
          </dl>
        </Modal>
      )}
      {saisieRef && <SaisieReference docId={docId} onClose={() => setSaisieRef(false)} onDone={() => { setSaisieRef(false); reload(); }} />}
    </div>
  );
}

function SaisieReference({ docId, onClose, onDone }: any) {
  const [s, setS] = useState({ reference: "", cev: "" });
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre="Référence TTN (dépôt sur le portail)" onClose={onClose}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Référence TTN"><input value={s.reference} onChange={(e) => setS({ ...s, reference: e.target.value })} /></Field>
        <Field label="Contenu du QR code (CEV)" aide="Vide = QR généré à partir de la référence" large><input value={s.cev} onChange={(e) => setS({ ...s, cev: e.target.value })} /></Field>
      </div>
      <div className="modal-actions"><button className="btn" onClick={onClose}>Annuler</button>
        <button className="btn primaire" onClick={async () => { if (await action(() => api.post(`/efactures/${docId}/reference`, s), setErr)) onDone(); }}>Enregistrer</button></div>
    </Modal>
  );
}
