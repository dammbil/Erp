import { useRef, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import { usePeut } from "../App";
import { EnvoiMessage, InitMessage, compterSms } from "../components/EnvoiMessage";
import TierPicker from "../components/TierPicker";
import { BADGE_MESSAGE, LANGUES_MESSAGE, OBJETS_MESSAGE, STATUTS_MESSAGE, date, money } from "../format";
import { langue as langueInterface, locale } from "../i18n";
import { Badge, Erreur, Field, Info, Modal, PageHeader, Pagination, action, bind, useListes, useLoad } from "../ui";

const dateHeure = (v?: string | null) => (v ? new Date(v).toLocaleString(locale, { dateStyle: "short", timeStyle: "short" }) : "");
const LIEN_SOURCE: Record<string, (id: number) => string> = {
  Document: (id) => `/documents/voir/${id}`, BonCommande: (id) => `/achats/commandes/${id}`, BonStock: (id) => `/stock/bons/voir/${id}`, ContratCommercial: (id) => `/contrats/${id}`,
};

// ---------------------------------------------------------------- Journal

export function CommunicationJournal() {
  const [sp] = useSearchParams();
  const peut = usePeut();
  const [f, setF] = useState<any>({ q: "", canal: "", statut: sp.get("statut") ?? "", objet: "", tierId: sp.get("tierId") ?? "", page: 1 });
  const [n, setN] = useState(0);
  const { data, error } = useLoad<any>(`/communication${qs(f)}`, [JSON.stringify(f), n]);
  const [voir, setVoir] = useState<number | null>(null);
  const [nouveau, setNouveau] = useState<InitMessage | null>(null);
  const b = bind(f, setF);
  const ind = data?.indicateurs;
  return (
    <>
      <PageHeader titre="Communication">
        <Link className="btn" to="/communication/relances">Relances de paiement</Link>
        <Link className="btn" to="/communication/modeles">Modèles</Link>
        {peut("communication", "creer") && <>
          <button className="btn" onClick={() => setNouveau({ canal: "Sms" })}>💬 Nouveau SMS</button>
          <button className="btn primaire" onClick={() => setNouveau({ canal: "Email" })}>✉ Nouvel email</button>
        </>}
      </PageHeader>
      <Erreur msg={error} />
      {ind && (
        <div className="kpis">
          <button className="kpi" onClick={() => setF({ ...f, canal: "Email", statut: "Envoye", page: 1 })}><span>Emails envoyés aujourd'hui</span><b>{ind.emailsJour}</b></button>
          <button className="kpi" onClick={() => setF({ ...f, canal: "Sms", statut: "Envoye", page: 1 })}><span>SMS envoyés aujourd'hui</span><b>{ind.smsJour}</b></button>
          <div className="kpi"><span>SMS facturés ce mois</span><b>{ind.smsMois}</b></div>
          <button className={`kpi${ind.echecs > 0 ? " alerte-kpi" : ""}`} onClick={() => setF({ ...f, canal: "", statut: "Echec", page: 1 })}><span>Échecs ce mois</span><b>{ind.echecs}</b></button>
          <button className="kpi" onClick={() => setF({ ...f, canal: "", statut: "EnAttente", page: 1 })}><span>En attente</span><b>{ind.enAttente}</b></button>
        </div>
      )}
      <div className="filtres">
        <input placeholder="Destinataire, objet, n° de pièce, texte…" {...b.text("q")} />
        <select {...b.select("canal", false)}><option value="">Email et SMS</option><option value="Email">Email</option><option value="Sms">SMS</option></select>
        <select {...b.select("statut", false)}><option value="">Tous statuts</option>{Object.entries(STATUTS_MESSAGE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
        <select {...b.select("objet", false)}><option value="">Tous objets</option>{Object.entries(OBJETS_MESSAGE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
      </div>
      <table className="table">
        <thead><tr><th>Date</th><th>Canal</th><th>Destinataire</th><th>Objet</th><th>Pièce</th><th>Origine</th><th>Statut</th></tr></thead>
        <tbody>
          {data?.items.map((m: any) => (
            <tr key={m.id} style={{ cursor: "pointer" }} className={m.statut === "Echec" ? "ligne-alerte" : undefined} onClick={() => setVoir(m.id)}>
              <td>{dateHeure(m.envoyeLe ?? m.creeLe)}</td>
              <td>{m.canal === "Sms" ? `💬 SMS${m.nbSegments > 1 ? ` ×${m.nbSegments}` : ""}` : "✉ Email"}</td>
              <td>{m.tiers ? <><b>{m.tiers}</b><br /></> : null}<small>{m.destinataire}</small></td>
              <td><b>{OBJETS_MESSAGE[m.objet]}</b><br /><small>{m.sujet ?? m.apercu}</small></td>
              <td>{m.reference}</td>
              <td><small>{m.origine === "automatique" ? "Automatique" : m.origine === "assistant" ? "Assistant IA" : m.origine === "test" ? "Test" : m.creePar}</small></td>
              <td><Badge statut={BADGE_MESSAGE[m.statut]} libelle={STATUTS_MESSAGE[m.statut]} />{m.erreur && <><br /><small className="texte-rouge">{m.erreur.slice(0, 80)}</small></>}</td>
            </tr>
          ))}
          {data && data.items.length === 0 && <tr><td colSpan={7} className="vide">Aucun message.</td></tr>}
        </tbody>
      </table>
      {data && <Pagination page={data.page} total={data.total} taille={50} onPage={(p) => setF({ ...f, page: p })} />}
      {voir && <DetailMessage id={voir} onClose={() => setVoir(null)} onMaj={() => setN(n + 1)} />}
      {nouveau && <EnvoiMessage init={nouveau} onClose={() => setNouveau(null)} onEnvoye={() => setN(n + 1)} />}
    </>
  );
}

function DetailMessage({ id, onClose, onMaj }: { id: number; onClose: () => void; onMaj: () => void }) {
  const peut = usePeut();
  const [n, setN] = useState(0);
  const { data: m, error } = useLoad<any>(`/communication/${id}`, [n]);
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);
  return (
    <Modal titre={m ? `${m.canal === "Sms" ? "SMS" : "Email"} — ${OBJETS_MESSAGE[m.objet]}` : "Message"} onClose={onClose} large>
      <Erreur msg={error ?? err} />
      {ok && <Info>{ok}</Info>}
      {m && <>
        <dl className="infos" style={{ marginBottom: 12 }}>
          <dt>Statut</dt><dd><Badge statut={BADGE_MESSAGE[m.statut]} libelle={STATUTS_MESSAGE[m.statut]} /> {m.envoyeLe && <small>le {dateHeure(m.envoyeLe)}</small>} {m.tentatives > 1 && <small>· {m.tentatives} tentatives</small>}</dd>
          {m.erreur && <><dt>Erreur</dt><dd className="texte-rouge">{m.erreur}</dd></>}
          <dt>Destinataire</dt><dd>{m.tiers && <><Link to={`/tiers/${m.tierId}`}>{m.tiers}</Link> · </>}{m.nomDestinataire && <>{m.nomDestinataire} · </>}{m.destinataire}</dd>
          {m.copie && <><dt>Copie</dt><dd>{m.copie}</dd></>}
          {m.reference && <><dt>Pièce</dt><dd>{m.sourceType && LIEN_SOURCE[m.sourceType] ? <Link to={LIEN_SOURCE[m.sourceType](m.sourceId)}>{m.reference}</Link> : m.reference}{m.avecDocument && <small> · détail inclus dans l'email</small>}</dd></>}
          {m.sujet && <><dt>Objet</dt><dd>{m.sujet}</dd></>}
          <dt>Créé</dt><dd>{dateHeure(m.creeLe)} · {m.origine === "automatique" ? "relance automatique" : m.origine === "assistant" ? `assistant IA (${m.creePar})` : m.creePar} · {LANGUES_MESSAGE[m.langue]}</dd>
          {m.canal === "Sms" && <><dt>Longueur</dt><dd>{`${m.corps.length} caractère(s) · ${m.nbSegments} SMS`}</dd></>}
          {m.idExterne && <><dt>Référence d'envoi</dt><dd><small>{m.idExterne}</small></dd></>}
        </dl>
        <div className="message-corps" dir="auto" data-no-i18n>{m.corps}</div>
        {m.piecesJointes.length > 0 && <p>{m.piecesJointes.map((p: any) => <span key={p.id} className="piece-ajoutee">📎 {p.nom} <small>({Math.ceil(p.taille / 1024)} Ko)</small> </span>)}</p>}
        <div className="actions" style={{ marginTop: 12 }}>
          {peut("communication", "supprimer") && <button className="btn danger" onClick={async () => { if (await action(() => api.del(`/communication/${id}`).then(() => true), setErr, "Supprimer ce message du journal ?")) { onMaj(); onClose(); } }}>Supprimer</button>}
          <span style={{ flex: 1 }} />
          {(m.statut === "Echec" || m.statut === "EnAttente") && peut("communication", "creer") && (
            <button className="btn primaire" onClick={async () => { const r = await action(() => api.post(`/communication/${id}/renvoyer`), setErr); if (r) { setOk("Message envoyé."); setN(n + 1); onMaj(); } }}>Renvoyer</button>
          )}
        </div>
      </>}
    </Modal>
  );
}

// ---------------------------------------------------------------- Relances

export function CommunicationRelances() {
  const peut = usePeut();
  const [n, setN] = useState(0);
  const { data, error } = useLoad<any>("/communication/relances", [n]);
  const [choix, setChoix] = useState<number[]>([]);
  const [opt, setOpt] = useState({ email: true, sms: false, langue: "" });
  const [err, setErr] = useState<string | null>(null);
  const [res, setRes] = useState<any>(null);
  const [perso, setPerso] = useState<InitMessage | null>(null);
  const items: any[] = data?.items ?? [];
  const tous = items.length > 0 && choix.length === items.length;
  async function relancer() {
    const r = await action(() => api.post("/communication/relances", { tierIds: choix, email: opt.email, sms: opt.sms, langue: opt.langue || null }), setErr,
      `Envoyer un rappel de paiement à ${choix.length} client(s) ?`);
    if (r) { setRes(r); setChoix([]); setN(n + 1); }
  }
  return (
    <>
      <PageHeader titre="Relances de paiement">
        <Link className="btn" to="/communication">← Communication</Link>
        <Link className="btn" to="/communication/modeles?objet=RappelPaiement">Modèles de rappel</Link>
      </PageHeader>
      <Erreur msg={error ?? err} />
      {data && (
        <Info>
          {`${items.length} client(s) avec des factures échues, ${money(data.total)} restant dû.`}{" "}
          {data.relancesAuto ? `Relances automatiques actives (${data.relancesCanal === "Les2" ? "email et SMS" : data.relancesCanal === "Sms" ? "SMS" : "email"}) à ${data.relancesEtapes} jours de retard.` : "Relances automatiques désactivées (Administration › Modules › Communication)."}
        </Info>
      )}
      {res && <div className="alerte info">{`${res.envoyes} rappel(s) envoyé(s)`}{res.echecs > 0 ? `, ${res.echecs} échec(s) (voir le journal)` : ""}{res.sansCoordonnees.length > 0 ? `. Sans coordonnées : ${res.sansCoordonnees.join(", ")}` : ""}.</div>}
      {peut("communication", "modifier") && items.length > 0 && (
        <div className="filtres">
          <label><input type="checkbox" checked={opt.email} disabled={!data?.emailActif} onChange={(e) => setOpt({ ...opt, email: e.target.checked })} /> Email</label>
          <label><input type="checkbox" checked={opt.sms} disabled={!data?.smsActif} onChange={(e) => setOpt({ ...opt, sms: e.target.checked })} /> SMS</label>
          <select value={opt.langue} onChange={(e) => setOpt({ ...opt, langue: e.target.value })}>
            <option value="">Langue par défaut</option>{Object.entries(LANGUES_MESSAGE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
          </select>
          <button className="btn primaire" disabled={choix.length === 0 || (!opt.email && !opt.sms)} onClick={relancer}>{`Relancer la sélection (${choix.length})`}</button>
        </div>
      )}
      <table className="table">
        <thead><tr>
          <th><input type="checkbox" checked={tous} onChange={(e) => setChoix(e.target.checked ? items.map((x) => x.tierId) : [])} /></th>
          <th>Client</th><th className="num">Factures</th><th className="num">Restant dû</th><th>Plus ancienne échéance</th><th className="num">Retard</th><th>Coordonnées</th><th>Dernière relance</th><th></th>
        </tr></thead>
        <tbody>
          {items.map((x) => (
            <tr key={x.tierId} className={x.retardJours > 60 ? "ligne-alerte" : undefined}>
              <td><input type="checkbox" checked={choix.includes(x.tierId)} onChange={(e) => setChoix(e.target.checked ? [...choix, x.tierId] : choix.filter((c) => c !== x.tierId))} /></td>
              <td><Link to={`/tiers/${x.tierId}`}>{x.tiers}</Link> <small>{x.code}</small></td>
              <td className="num">{x.nb}</td><td className="num">{money(x.total)}</td><td>{date(x.plusAncienne)}</td><td className="num">{x.retardJours} j</td>
              <td><small>{x.email ?? <span className="texte-rouge">pas d'email</span>}<br />{x.telephone ?? <span className="texte-rouge">pas de mobile</span>}</small></td>
              <td>{x.derniereRelance ? <>{dateHeure(x.derniereRelance)}<br /><small>{`${x.nbRelances} relance(s)`}</small></> : <small>jamais</small>}</td>
              <td>{peut("communication", "creer") && <button className="btn petit" onClick={() => setPerso({ objet: "RappelPaiement", tierId: x.tierId, tiers: x.tiers, canal: x.email ? "Email" : "Sms" })}>Personnaliser…</button>}</td>
            </tr>
          ))}
          {data && items.length === 0 && <tr><td colSpan={9} className="vide">Aucune facture échue : rien à relancer.</td></tr>}
        </tbody>
      </table>
      {perso && <EnvoiMessage init={perso} onClose={() => setPerso(null)} onEnvoye={() => setN(n + 1)} />}
    </>
  );
}

// ---------------------------------------------------------------- Modèles

const VIDE = { code: "", libelle: "", objet: "Libre", canal: "Email", langue: "fr", sujet: "", corps: "", parDefaut: false, actif: true };

export function CommunicationModeles() {
  const [sp] = useSearchParams();
  const peut = usePeut();
  const [n, setN] = useState(0);
  const { data, error } = useLoad<any>("/communication/modeles", [n]);
  const [f, setF] = useState({ canal: "", langue: "", objet: sp.get("objet") ?? "" });
  const [edit, setEdit] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const items = (data?.items ?? []).filter((m: any) => (!f.canal || m.canal === f.canal) && (!f.langue || m.langue === f.langue) && (!f.objet || m.objet === f.objet));
  const b = bind(f, setF as any);
  return (
    <>
      <PageHeader titre="Modèles de messages">
        <Link className="btn" to="/communication">← Communication</Link>
        {peut("communication", "modifier") && <>
          <button className="btn" onClick={async () => { const r = await action(() => api.post("/communication/modeles/initialiser"), setErr); if (r) setN(n + 1); }}>Réinstaller les modèles fournis</button>
          <button className="btn primaire" onClick={() => setEdit({ ...VIDE, langue: langueInterface })}>+ Modèle</button>
        </>}
      </PageHeader>
      <Erreur msg={error ?? err} />
      <Info>Les variables entre doubles accolades, par exemple {"{{document.numero}}"}, sont remplacées à l'envoi par les données de la société, du destinataire et de la pièce. Le modèle « par défaut » est proposé d'office pour son objet, son canal et sa langue.</Info>
      <div className="filtres">
        <select {...b.select("canal", false)}><option value="">Email et SMS</option><option value="Email">Email</option><option value="Sms">SMS</option></select>
        <select {...b.select("langue", false)}><option value="">Toutes langues</option>{Object.entries(LANGUES_MESSAGE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
        <select {...b.select("objet", false)}><option value="">Tous objets</option>{Object.entries(OBJETS_MESSAGE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
      </div>
      <table className="table">
        <thead><tr><th>Objet</th><th>Canal</th><th>Langue</th><th>Libellé</th><th>Texte</th><th></th></tr></thead>
        <tbody>
          {items.map((m: any) => (
            <tr key={m.id} style={{ cursor: "pointer" }} onClick={() => setEdit({ ...m })}>
              <td>{OBJETS_MESSAGE[m.objet]}</td><td>{m.canal === "Sms" ? "SMS" : "Email"}</td><td>{LANGUES_MESSAGE[m.langue]}</td>
              <td><b>{m.libelle}</b>{m.parDefaut && <small> · par défaut</small>}{!m.actif && <small> · inactif</small>}<br /><small>{m.code}</small></td>
              <td><small dir="auto" data-no-i18n>{(m.sujet ? m.sujet + " — " : "") + m.corps.slice(0, 110)}{m.corps.length > 110 ? "…" : ""}</small></td>
              <td></td>
            </tr>
          ))}
          {data && items.length === 0 && <tr><td colSpan={6} className="vide">Aucun modèle.</td></tr>}
        </tbody>
      </table>
      {edit && <ModeleMessageForm m={edit} variables={data?.variables ?? []} onClose={() => setEdit(null)} onMaj={() => { setEdit(null); setN(n + 1); }} />}
    </>
  );
}

function ModeleMessageForm({ m: init, variables, onClose, onMaj }: { m: any; variables: any[]; onClose: () => void; onMaj: () => void }) {
  const peut = usePeut();
  const [m, setM] = useState<any>(init);
  const [err, setErr] = useState<string | null>(null);
  const [apercu, setApercu] = useState<any>(null);
  const [tier, setTier] = useState<{ id: number | null; label: string }>({ id: null, label: "" });
  const champ = useRef<HTMLTextAreaElement | HTMLInputElement | null>(null);
  const b = bind(m, setM);
  const sms = m.canal === "Sms";
  const compte = compterSms(m.corps ?? "");
  function inserer(cle: string) {
    const el = champ.current;
    const k = el && el.name === "sujet" ? "sujet" : "corps";
    const v: string = m[k] ?? "";
    const pos = el ? el.selectionStart ?? v.length : v.length;
    setM({ ...m, [k]: v.slice(0, pos) + `{{${cle}}}` + v.slice(pos) });
  }
  async function enregistrer() {
    const r = await action(() => (m.id ? api.put(`/communication/modeles/${m.id}`, m) : api.post("/communication/modeles", m)), setErr);
    if (r) onMaj();
  }
  return (
    <Modal titre={m.id ? `Modèle ${m.code}` : "Nouveau modèle"} onClose={onClose} large>
      <Erreur msg={err} />
      <div className="contrat-redaction">
        <div className="form-grille">
          <Field label="Code *"><input {...b.text("code")} placeholder="RAPPEL_FERME_EMAIL_FR" /></Field>
          <Field label="Libellé *"><input {...b.text("libelle")} /></Field>
          <Field label="Objet"><select {...b.select("objet", false)}>{Object.entries(OBJETS_MESSAGE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
          <Field label="Canal"><select {...b.select("canal", false)}><option value="Email">Email</option><option value="Sms">SMS</option></select></Field>
          <Field label="Langue"><select {...b.select("langue", false)}>{Object.entries(LANGUES_MESSAGE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
          <div className="field checks"><span>Options</span>
            <label><input {...b.check("parDefaut")} /> Modèle par défaut</label>
            <label><input {...b.check("actif")} /> Actif</label>
          </div>
          {!sms && <Field label="Objet de l'email *" large><input name="sujet" dir="auto" {...b.text("sujet")} onFocus={(e) => (champ.current = e.target)} /></Field>}
          <Field label="Texte *" large>
            <textarea name="corps" rows={sms ? 5 : 14} dir="auto" {...b.text("corps")} onFocus={(e) => (champ.current = e.target)} />
            {sms && <small className="aide">{`${compte.n} caractère(s) avant fusion · ${compte.segments} SMS`}{compte.unicode ? " · Unicode" : ""}</small>}
          </Field>
          <Field label="Aperçu avec le tiers" large>
            <div className="envoi-ia">
              <TierPicker value={tier.id} label={tier.label} type="tous" onChange={(t) => setTier({ id: t.id, label: `${t.code} — ${t.raisonSociale}` })} />
              <button className="btn" onClick={async () => { const r = await action(() => api.post(`/communication/modeles/apercu${qs({ tierId: tier.id })}`, m), setErr); if (r) setApercu(r); }}>Aperçu</button>
            </div>
          </Field>
          {apercu && (
            <div className="large">
              {apercu.inconnues.length > 0 && <div className="alerte erreur">Variable inconnue : {apercu.inconnues.join(", ")}.</div>}
              {apercu.manquantes.length > 0 && <div className="alerte avertissement">Sans valeur pour ce tiers : {apercu.manquantes.join(", ")}.</div>}
              {apercu.sujet && <p><b>{apercu.sujet}</b></p>}
              <div className="message-corps" dir="auto" data-no-i18n>{apercu.corps}</div>
              {sms && <small className="aide">{`${apercu.sms.caracteres} caractère(s) · ${apercu.sms.segments} SMS`}</small>}
            </div>
          )}
        </div>
        <div className="contrat-variables">
          <h3>Variables</h3>
          <p className="aide">Cliquez pour insérer à l'endroit du curseur.</p>
          {variables.map((v: any) => <button key={v.cle} type="button" className="variable" title={v.description} onClick={() => inserer(v.cle)}><code>{v.cle}</code><small>{v.description}</small></button>)}
        </div>
      </div>
      <div className="actions" style={{ marginTop: 12 }}>
        {m.id && peut("communication", "modifier") && <button className="btn danger" onClick={async () => { if (await action(() => api.del(`/communication/modeles/${m.id}`).then(() => true), setErr, "Supprimer ce modèle ?")) onMaj(); }}>Supprimer</button>}
        <span style={{ flex: 1 }} />
        <button className="btn" onClick={onClose}>Annuler</button>
        {peut("communication", "modifier") && <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>}
      </div>
    </Modal>
  );
}

/** Bloc de configuration (Administration › Modules › Communication) : email SMTP, passerelle SMS, relances automatiques, tests. */
export function ReglagesCommunication({ b, o }: { b: ReturnType<typeof bind>; o: any }) {
  const [test, setTest] = useState({ email: "", sms: "" });
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);
  const l = useListes();
  async function tester(canal: "Email" | "Sms") {
    setOk(null);
    const r = await action(() => api.post("/communication/tester", { canal, destinataire: canal === "Email" ? test.email : test.sms }), setErr);
    if (r) setOk(canal === "Email" ? `Email de test envoyé à ${r.destinataire}.` : `SMS de test envoyé à ${r.destinataire}${r.idExterne ? ` (réf. ${r.idExterne})` : ""}.`);
  }
  const enregistre = l?.parametres;
  return (
    <div className="large">
      <Erreur msg={err} />
      {ok && <Info>{ok}</Info>}
      <div className="form-grille">
        <Field label="Langue par défaut des messages"><select {...b.select("communicationLangue", false)}>{Object.entries(LANGUES_MESSAGE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        <div className="field checks"><span>Assistant IA</span><label><input {...b.check("communicationIaRedaction")} /> Permettre à l'IA de rédiger les messages (le contexte du message — tiers, pièce, montants — est alors envoyé au fournisseur d'IA de l'assistant)</label></div>

        <h3 className="large">Email (SMTP)</h3>
        <div className="field checks"><span>Email</span><label><input {...b.check("emailActif")} /> Envoyer des emails</label></div>
        {o.emailActif && <>
          <Field label="Serveur SMTP *" aide="ex. smtp.gmail.com, smtp.office365.com, mail.votre-domaine.tn"><input {...b.text("smtpHote")} /></Field>
          <Field label="Port"><input {...b.num("smtpPort")} /></Field>
          <Field label="Sécurité"><select {...b.select("smtpSecurite", false)}>
            <option value="StartTls">STARTTLS (port 587)</option><option value="Ssl">SSL / TLS implicite (port 465)</option><option value="Aucune">Aucune (port 25, réseau interne)</option>
          </select></Field>
          <Field label="Identifiant"><input {...b.text("smtpUtilisateur")} autoComplete="off" /></Field>
          <Field label="Mot de passe" aide="Gmail / Microsoft 365 : mot de passe d'application. Laissé vide : inchangé."><input type="password" {...b.text("smtpMotDePasse")} autoComplete="new-password" /></Field>
          <Field label="Adresse d'expédition *" aide="Vide : email de la fiche société"><input {...b.text("emailExpediteur")} /></Field>
          <Field label="Nom d'expéditeur" aide="Vide : raison sociale"><input {...b.text("emailNomExpediteur")} /></Field>
          <Field label="Répondre à"><input {...b.text("emailRepondreA")} /></Field>
          <Field label="Copie cachée de chaque email" aide="Archivage (ex. archives@votre-domaine.tn)"><input {...b.text("emailCopieCachee")} /></Field>
          <Field label="Signature" large><textarea rows={3} {...b.text("emailSignature")} /></Field>
          <Field label="Tester l'envoi" large aide={enregistre?.emailActif ? "Utilise la configuration enregistrée" : "Enregistrez d'abord les réglages"}>
            <div className="envoi-ia"><input placeholder="votre@email.com" value={test.email} onChange={(e) => setTest({ ...test, email: e.target.value })} />
              <button className="btn" disabled={!enregistre?.emailActif || !test.email} onClick={() => tester("Email")}>Envoyer un email de test</button></div>
          </Field>
        </>}

        <h3 className="large">SMS</h3>
        <div className="field checks"><span>SMS</span><label><input {...b.check("smsActif")} /> Envoyer des SMS</label></div>
        {o.smsActif && <>
          <Field label="Passerelle"><select {...b.select("smsFournisseur", false)}>
            <option value="SmsGate">SMS Gate (application Android sur un téléphone de la société)</option><option value="PostApi">API HTTP d'un opérateur (POST / GET)</option>
          </select></Field>
          <Field label="Indicatif du pays" aide="Ajouté aux numéros locaux : 216 Tunisie, 962 Jordanie"><input {...b.text("smsIndicatif")} /></Field>
          <Field label="Longueur maximale (caractères)"><input {...b.num("smsLongueurMax")} /></Field>
          {o.smsFournisseur === "SmsGate" ? <>
            <Field label="Adresse de l'API" large aide="Cloud : https://api.sms-gate.app/3rdparty/v1 — serveur local du téléphone : http://IP-du-téléphone:8080"><input {...b.text("smsGateUrl")} /></Field>
            <Field label="Identifiant SMS Gate" aide="Onglet Accueil de l'application"><input {...b.text("smsGateUtilisateur")} autoComplete="off" /></Field>
            <Field label="Mot de passe SMS Gate" aide="Laissé vide : inchangé"><input type="password" {...b.text("smsGateMotDePasse")} autoComplete="new-password" /></Field>
            <Field label="Carte SIM" aide="0 = carte par défaut du téléphone"><input {...b.num("smsGateSim")} /></Field>
          </> : <>
            <Field label="Adresse de l'API *" large aide="En GET, les variables {{telephone}}, {{message}}, {{expediteur}}, {{cle}} peuvent figurer dans l'adresse"><input {...b.text("smsApiUrl")} placeholder="https://api.operateur.tn/sms/send" /></Field>
            <Field label="Méthode"><select {...b.select("smsApiMethode", false)}><option value="POST">POST</option><option value="GET">GET</option></select></Field>
            <Field label="Format du corps"><select {...b.select("smsApiFormat", false)}><option value="json">JSON</option><option value="form">Formulaire (x-www-form-urlencoded)</option></select></Field>
            {o.smsApiMethode !== "GET" && <Field label="Corps de la requête" large aide="Variables : {{telephone}} (+216…), {{telephone_local}} (sans +), {{message}}, {{expediteur}}, {{cle}}"><textarea rows={3} dir="ltr" {...b.text("smsApiCorps")} /></Field>}
            <Field label="En-têtes" large aide="Un par ligne, « Nom: valeur » ; {{cle}} accepté"><textarea rows={2} dir="ltr" {...b.text("smsApiEntetes")} /></Field>
            <Field label="Clé / jeton de l'API" aide="Laissée vide : inchangée"><input type="password" {...b.text("smsApiCle")} autoComplete="new-password" /></Field>
            <Field label="Texte attendu en cas de succès" aide="Vide : un code HTTP 2xx suffit"><input {...b.text("smsApiSucces")} /></Field>
          </>}
          <Field label="Nom d'expéditeur (Sender ID)" aide="Selon l'opérateur ; ignoré par SMS Gate"><input {...b.text("smsExpediteur")} maxLength={11} /></Field>
          <Field label="Tester l'envoi" large aide={enregistre?.smsActif ? "Utilise la configuration enregistrée" : "Enregistrez d'abord les réglages"}>
            <div className="envoi-ia"><input placeholder="+216 98 000 000" value={test.sms} onChange={(e) => setTest({ ...test, sms: e.target.value })} />
              <button className="btn" disabled={!enregistre?.smsActif || !test.sms} onClick={() => tester("Sms")}>Envoyer un SMS de test</button></div>
          </Field>
        </>}

        <h3 className="large">Relances de paiement automatiques</h3>
        <div className="field checks"><span>Relances</span><label><input {...b.check("relancesAuto")} /> Relancer automatiquement les clients dont des factures sont échues (chaque jour à partir de 9 h)</label></div>
        {o.relancesAuto && <>
          <Field label="Jours de retard" aide="Une relance à chaque palier, ex. 3,15,30"><input {...b.text("relancesEtapes")} /></Field>
          <Field label="Canal"><select {...b.select("relancesCanal", false)}><option value="Email">Email</option><option value="Sms">SMS</option><option value="Les2">Email et SMS</option></select></Field>
          <Field label="Montant minimal restant dû"><input {...b.num("relancesMontantMin")} /></Field>
        </>}
      </div>
      <div className="cartes-param">
        <div className="carte">
          <h2>Mise en route</h2>
          <Link to="/parametrage/societe">1. Fiche société : email, téléphone, RIB (repris dans les messages)</Link>
          <span>2. Renseigner et tester l'email et / ou les SMS ci-dessus, puis enregistrer</span>
          <Link to="/communication/modeles">3. Adapter les modèles de messages (français, anglais, arabe)</Link>
          <Link to="/tiers">4. Compléter l'email et le mobile des clients, fournisseurs et prospects</Link>
          <Link to="/communication/relances">5. Relancer les factures échues</Link>
          <Link to="/utilisateurs">Droits : module « Communication » dans les profils</Link>
        </div>
        <div className="carte">
          <h2>Utilisation</h2>
          <p>Le bouton « Envoyer » des devis, commandes, factures, livraisons, bons de commande fournisseurs, contrats et fiches tiers prépare le message depuis le modèle de l'objet : vous le relisez avant l'envoi.</p>
          <p>Demandez aussi à l'assistant IA : « envoie un rappel de paiement par SMS à Clinique El Amen » ; il prépare le brouillon, que vous relisez et envoyez.</p>
          <p>Tous les messages sont conservés dans le journal (renvoi des échecs). SMS Gate : installez l'application sur un téléphone Android, puis reprenez l'identifiant et le mot de passe affichés.</p>
        </div>
      </div>
    </div>
  );
}
