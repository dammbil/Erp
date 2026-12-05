import { useEffect, useRef, useState } from "react";
import { api, qs } from "../api";
import { usePeut } from "../App";
import { LANGUES_MESSAGE, OBJETS_MESSAGE } from "../format";
import { langue as langueInterface } from "../i18n";
import { Erreur, Field, Info, Modal, useListes } from "../ui";
import TierPicker from "./TierPicker";

export type InitMessage = {
  canal?: "Email" | "Sms"; objet?: string; tierId?: number | null; tiers?: string | null; sourceType?: string | null; sourceId?: number | null;
  /** Brouillon préparé par l'assistant : repris tel quel (destinataire, objet, texte). */
  brouillon?: any; origine?: "assistant";
};

// Alphabet GSM 7 bits : au-delà, le SMS part en Unicode (70 caractères par SMS au lieu de 160)
const GSM = "@£$¥èéùìòÇ\nØø\rÅåΔ_ΦΓΛΩΠΨΣΘΞÆæßÉ !\"#¤%&'()*+,-./0123456789:;<=>?¡ABCDEFGHIJKLMNOPQRSTUVWXYZÄÖÑÜ§¿abcdefghijklmnopqrstuvwxyzäöñüà";
const GSM_ETENDU = "^{}\\[~]|€\f";
export function compterSms(t: string) {
  const unicode = [...t].some((c) => !GSM.includes(c) && !GSM_ETENDU.includes(c));
  const n = unicode ? t.length : [...t].reduce((s, c) => s + (GSM_ETENDU.includes(c) ? 2 : 1), 0);
  const [simple, multi] = unicode ? [70, 67] : [160, 153];
  return { unicode, n, segments: n === 0 ? 0 : n <= simple ? 1 : Math.ceil(n / multi) };
}

const lireFichier = (f: File) => new Promise<string>((ok, ko) => { const r = new FileReader(); r.onload = () => ok(r.result as string); r.onerror = ko; r.readAsDataURL(f); });

/** Fenêtre d'envoi d'un email ou d'un SMS : modèle fusionné, destinataires du tiers, pièces jointes, rédaction par l'IA. */
export function EnvoiMessage({ init, onClose, onEnvoye }: { init: InitMessage; onClose: () => void; onEnvoye?: () => void }) {
  const b0 = init.brouillon;
  const [canal, setCanal] = useState<string>(b0?.canal ?? init.canal ?? "Email");
  const [objet, setObjet] = useState<string>(b0?.objet ?? init.objet ?? "Libre");
  const [tierId, setTierId] = useState<number | null>(b0?.tierId ?? init.tierId ?? null);
  const [tiers, setTiers] = useState<string>(b0?.tiers ?? init.tiers ?? "");
  const [modele, setModele] = useState<string>(b0?.modeleCode ?? "");
  const [langue, setLangue] = useState<string>(b0?.langue ?? "");
  const [prep, setPrep] = useState<any>(null);
  const [m, setM] = useState<any>(b0 ? { destinataire: b0.destinataire ?? "", nomDestinataire: b0.nomDestinataire, copie: "", sujet: b0.sujet ?? "", corps: b0.corps ?? "", avecDocument: !!b0.avecDocument } : null);
  const [fichiers, setFichiers] = useState<{ nom: string; typeMime: string; contenuBase64: string; taille: number }[]>([]);
  const [existantes, setExistantes] = useState<number[]>([]);
  const [consigne, setConsigne] = useState("");
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);
  const [occupe, setOccupe] = useState(false);
  const garderTexte = useRef(!!b0);
  const sourceType = b0?.sourceType ?? init.sourceType ?? null;
  const sourceId = b0?.sourceId ?? init.sourceId ?? null;

  useEffect(() => {
    if (!tierId && !sourceId) { setPrep(null); return; }
    setErr(null);
    api.get(`/communication/preparer${qs({ canal, objet, tierId, sourceType, sourceId, modele, langue: langue || langueInterface })}`)
      .then((r) => {
        setPrep(r);
        if (!langue) setLangue(r.langue);
        if (garderTexte.current) { garderTexte.current = false; return; }
        setM((x: any) => ({
          destinataire: r.destinataire ?? "", nomDestinataire: r.nomDestinataire, copie: x?.copie ?? "",
          sujet: r.sujet ?? "", corps: r.corps ?? "", avecDocument: r.avecDocument,
        }));
        if (!modele && r.modeleCode) setModele(r.modeleCode);
      })
      .catch((e) => setErr(e.message));
  }, [canal, objet, tierId, modele, langue]);

  const b = (k: string) => ({ value: m?.[k] ?? "", onChange: (e: any) => setM({ ...m, [k]: e.target.value }) });
  const sms = canal === "Sms";
  const compte = compterSms(m?.corps ?? "");
  const destinataires: any[] = prep?.destinataires ?? [];
  const coord = (d: any) => (sms ? d.telephone : d.email);

  async function joindre(liste: FileList | null) {
    if (!liste) return;
    const ajout = [];
    for (const f of Array.from(liste)) {
      if (f.size > 10 * 1024 * 1024) { setErr(`${f.name} : 10 Mo au plus par fichier.`); continue; }
      ajout.push({ nom: f.name, typeMime: f.type || "application/octet-stream", contenuBase64: await lireFichier(f), taille: f.size });
    }
    setFichiers([...fichiers, ...ajout]);
  }

  async function rediger() {
    setErr(null); setOccupe(true);
    try {
      const r = await api.post("/communication/rediger", { canal, objet, tierId, sourceType, sourceId, consigne, langue, sujet: m?.sujet, corps: m?.corps });
      setM({ ...m, sujet: r.sujet ?? m?.sujet, corps: r.corps });
    } catch (e: any) { setErr(e.message); } finally { setOccupe(false); }
  }

  async function envoyer() {
    setErr(null); setOccupe(true);
    try {
      const r = await api.post(`/communication/envoyer${qs({ origine: init.origine })}`, {
        canal, objet, tierId, destinataire: m.destinataire, nomDestinataire: m.nomDestinataire, copie: sms ? null : m.copie, sujet: sms ? null : m.sujet,
        corps: m.corps, avecDocument: !sms && m.avecDocument, sourceType, sourceId, modeleCode: modele || null, langue,
        piecesJointes: sms ? [] : fichiers.map(({ nom, typeMime, contenuBase64 }) => ({ nom, typeMime, contenuBase64 })), piecesJointesExistantes: sms ? [] : existantes,
      });
      setOk(sms ? `SMS envoyé à ${r.destinataire}${r.nbSegments > 1 ? ` (${r.nbSegments} SMS)` : ""}.` : `Email envoyé à ${r.destinataire}.`);
      onEnvoye?.();
      window.setTimeout(onClose, 1200);
    } catch (e: any) { setErr(e.message); } finally { setOccupe(false); }
  }

  const titre = sms ? "Envoyer un SMS" : "Envoyer un email";
  return (
    <Modal titre={titre} onClose={onClose} large>
      <div className="envoi-message">
        <div className="segments">
          <button className={!sms ? "actif" : ""} onClick={() => setCanal("Email")} disabled={prep && !prep.emailActif}>✉ Email</button>
          <button className={sms ? "actif" : ""} onClick={() => setCanal("Sms")} disabled={prep && !prep.smsActif}>💬 SMS</button>
          {prep && !prep.emailActif && <small className="aide">Email non configuré</small>}
          {prep && !prep.smsActif && <small className="aide">SMS non configuré</small>}
        </div>
        <Erreur msg={err} />
        {ok && <Info>{ok}</Info>}
        <div className="form-grille">
          {!init.tierId && !sourceId && !b0 ? (
            <Field label="Destinataire (tiers) *" large>
              <TierPicker value={tierId} label={tiers} type="tous" onChange={(t) => { setTierId(t.id); setTiers(`${t.code} — ${t.raisonSociale}`); }} />
            </Field>
          ) : (
            <Field label="Tiers"><input value={prep?.tiers ?? tiers ?? ""} readOnly /></Field>
          )}
          {(prep?.reference || b0?.reference) && <Field label="Pièce"><input value={prep?.reference ?? b0?.reference} readOnly /></Field>}
          <Field label="Objet du message">
            <select value={objet} onChange={(e) => { setObjet(e.target.value); setModele(""); }}>
              {Object.entries(OBJETS_MESSAGE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
            </select>
          </Field>
          <Field label="Modèle">
            <select value={modele} onChange={(e) => setModele(e.target.value)}>
              <option value="">(modèle par défaut)</option>
              {prep?.modeles?.filter((x: any) => x.objet === objet || x.objet === "Libre").map((x: any) => <option key={x.code} value={x.code}>{x.libelle} — {LANGUES_MESSAGE[x.langue]}</option>)}
            </select>
          </Field>
          <Field label="Langue">
            <select value={langue} onChange={(e) => { setLangue(e.target.value); setModele(""); }}>
              {Object.entries(LANGUES_MESSAGE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
            </select>
          </Field>
          {m && <>
            <Field label={sms ? "Numéro(s) de mobile *" : "À *"} large aide={sms ? "Format local ou international, plusieurs séparés par des virgules" : "Plusieurs adresses séparées par des virgules"}>
              <input {...b("destinataire")} placeholder={sms ? "+216 98 000 000" : "contact@client.com"} />
              {destinataires.some(coord) && (
                <div className="puces-dest">
                  {destinataires.filter(coord).map((d, i) => (
                    <button key={i} type="button" className="assistant-puce" title={d.fonction ?? ""}
                      onClick={() => { const v = coord(d); const l = (m.destinataire ?? "").split(",").map((x: string) => x.trim()).filter(Boolean); if (!l.includes(v)) setM({ ...m, destinataire: [...l, v].join(", "), nomDestinataire: l.length ? m.nomDestinataire : d.nom }); }}>
                      {d.nom} · {coord(d)}
                    </button>
                  ))}
                </div>
              )}
              {prep && !destinataires.some(coord) && <small className="aide">Aucun {sms ? "numéro" : "email"} n'est enregistré pour ce tiers : complétez sa fiche ou saisissez-le ici.</small>}
            </Field>
            {!sms && <Field label="Copie (Cc)" large><input {...b("copie")} /></Field>}
            {!sms && <Field label="Objet de l'email *" large><input {...b("sujet")} /></Field>}
            <Field label="Message *" large>
              <textarea rows={sms ? 5 : 13} dir="auto" {...b("corps")} />
              {sms && <small className={compte.n > (prep?.sms?.max ?? 480) ? "texte-rouge" : "aide"}>
                {`${compte.n} caractère(s) · ${compte.segments} SMS · ${prep?.sms?.max ?? 480} au plus`}{compte.unicode && <><br />{"Unicode (arabe, emoji…) : 70 caractères par SMS"}</>}
              </small>}
            </Field>
            {prep?.manquantes?.length > 0 && (
              <div className="large alerte avertissement">Données absentes, laissées vides dans le texte : {prep.manquantes.map((x: any) => x.libelle).join(", ")}.</div>
            )}
            {objet === "RappelPaiement" && prep && prep.nbEchues === 0 && <div className="large alerte avertissement">Ce tiers n'a aucune facture échue impayée.</div>}
            {!sms && (
              <div className="large envoi-pieces">
                {sourceId && ["Document", "BonCommande", "BonStock"].includes(sourceType) && (
                  <label><input type="checkbox" checked={!!m.avecDocument} onChange={(e) => setM({ ...m, avecDocument: e.target.checked })} /> Inclure le détail de la pièce (lignes et totaux) dans l'email</label>
                )}
                {prep?.piecesJointes?.map((p: any) => (
                  <label key={p.id}><input type="checkbox" checked={existantes.includes(p.id)} onChange={(e) => setExistantes(e.target.checked ? [...existantes, p.id] : existantes.filter((x) => x !== p.id))} /> 📎 {p.nomFichier} <small>({Math.ceil(p.taille / 1024)} Ko)</small></label>
                ))}
                {fichiers.map((f, i) => (
                  <span key={i} className="piece-ajoutee">📎 {f.nom} <small>({Math.ceil(f.taille / 1024)} Ko)</small> <button className="btn lien" onClick={() => setFichiers(fichiers.filter((_, j) => j !== i))}>✕</button></span>
                ))}
                <label className="btn petit">+ Joindre un fichier (PDF de la pièce, annexe…)<input type="file" multiple hidden onChange={(e) => { joindre(e.target.files); e.target.value = ""; }} /></label>
              </div>
            )}
            {prep?.ia && (
              <div className="large envoi-ia">
                <input placeholder="Consigne pour l'IA : ton plus ferme, proposer un échéancier, plus court…" value={consigne} onChange={(e) => setConsigne(e.target.value)} />
                <button className="btn" disabled={occupe} onClick={rediger}>✨ Rédiger avec l'IA</button>
              </div>
            )}
          </>}
        </div>
        <div className="actions" style={{ marginTop: 12 }}>
          {b0?.source === "ia" && <small className="aide">Texte rédigé par l'IA : relisez-le avant l'envoi.</small>}
          <span style={{ flex: 1 }} />
          <button className="btn" onClick={onClose}>Annuler</button>
          <button className="btn primaire" disabled={occupe || !m || !!ok} onClick={envoyer}>{occupe ? "Envoi…" : sms ? "Envoyer le SMS" : "Envoyer l'email"}</button>
        </div>
      </div>
    </Modal>
  );
}

/** Bouton « Envoyer… » d'une pièce ou d'un tiers : visible si le module Communication est actif et que l'utilisateur peut envoyer. */
export function BoutonMessage({ libelle = "✉ Envoyer…", classe = "btn", ...init }: InitMessage & { libelle?: string; classe?: string }) {
  const l = useListes();
  const peut = usePeut();
  const [ouvert, setOuvert] = useState(false);
  if (!l?.parametres?.communicationActive || !peut("communication", "creer")) return null;
  return (
    <>
      <button className={classe} onClick={() => setOuvert(true)}>{libelle}</button>
      {ouvert && <EnvoiMessage init={init} onClose={() => setOuvert(false)} />}
    </>
  );
}
