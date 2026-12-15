import { useEffect, useRef, useState } from "react";
import { Link, useLocation, useNavigate } from "react-router-dom";
import { api } from "../api";
import { useAuth, usePeut } from "../App";
import { date, money } from "../format";
import { langue, locale } from "../i18n";
import { Erreur, Field, Info, PageHeader, useListes, useLoad } from "../ui";
import { EnvoiMessage } from "../components/EnvoiMessage";
import { OBJETS_MESSAGE } from "../format";
import { vide as tierVide } from "./Tiers";
import "./assistant.css";

/** Fiche tiers préparée par l'assistant : résumé, doublons, puis création d'un clic ou fiche complète à compléter. */
function FicheACreer({ c }: { c: any }) {
  const nav = useNavigate();
  const peut = usePeut();
  const [cree, setCree] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [occupe, setOccupe] = useState(false);
  const d = c.donnees;
  const type = d.estFournisseur && !d.estClient ? "fournisseur" : d.estProspect ? "prospect" : "client";
  const fiche = () => ({ ...tierVide(type), ...d, id: 0, code: "", contacts: (d.contacts ?? []).map((x: any) => ({ ...x, id: 0, tierId: 0 })) });
  async function creer() {
    setErr(null); setOccupe(true);
    try { setCree(await api.post("/tiers", fiche())); } catch (e: any) { setErr(e.message); } finally { setOccupe(false); }
  }
  return (
    <div className="assistant-brouillon">
      <table className="table compacte"><tbody>
        {c.resume.map(([k, v]: string[]) => <tr key={k}><td><small>{k}</small></td><td data-no-i18n><b>{v}</b></td></tr>)}
      </tbody></table>
      {c.avertissements?.map((a: string, i: number) => <div key={i} className="alerte avertissement">{a}</div>)}
      {c.doublons?.length > 0 && (
        <div className="alerte avertissement">Tiers existant : {c.doublons.map((x: any, i: number) => <span key={x.id}>{i > 0 ? ", " : ""}<Link to={`/tiers/${x.id}`}>{x.code} — {x.nom}</Link></span>)}</div>
      )}
      <Erreur msg={err} />
      {cree ? <div className="alerte info">{`Créé : ${cree.code} — ${cree.raisonSociale}`} · <Link to={`/tiers/${cree.id}`}>Ouvrir la fiche</Link></div>
        : peut("tiers", "creer") && (
          <div className="actions">
            <button className="btn primaire petit" disabled={occupe} onClick={creer}>{occupe ? "Création…" : type === "fournisseur" ? "Créer le fournisseur" : type === "prospect" ? "Créer le prospect" : "Créer le client"}</button>
            <button className="btn petit" onClick={() => nav(`/tiers/nouveau?type=${type}`, { state: { prefill: fiche() } })}>Compléter la fiche…</button>
          </div>
        )}
    </div>
  );
}

/** Brouillon préparé par l'assistant : aperçu, puis relecture et envoi dans la fenêtre d'envoi (jamais d'envoi direct). */
function BrouillonMessage({ b }: { b: any }) {
  const [ouvert, setOuvert] = useState(false);
  const [envoye, setEnvoye] = useState(false);
  const sms = b.canal === "Sms";
  return (
    <div className="assistant-brouillon">
      <div><b>{sms ? "💬 SMS" : "✉ Email"} · {OBJETS_MESSAGE[b.objet] ?? b.objet}</b> — {b.tiers}{b.reference ? ` (${b.reference})` : ""}</div>
      <small>{sms ? "Numéro" : "À"} : {b.destinataire || "à compléter"}</small>
      {!sms && b.sujet && <div><small>Objet : </small><span data-no-i18n dir="auto">{b.sujet}</span></div>}
      <div className="message-corps" dir="auto" data-no-i18n>{b.corps}</div>
      {envoye ? <span className="aide">Message envoyé ✓</span>
        : <button className="btn primaire petit" onClick={() => setOuvert(true)}>Vérifier et envoyer…</button>}
      {ouvert && <EnvoiMessage init={{ brouillon: b, origine: "assistant" }} onClose={() => setOuvert(false)} onEnvoye={() => setEnvoye(true)} />}
    </div>
  );
}

type Reponse = {
  reponse: string; titre?: string | null; colonnes: string[]; lignes: unknown[][]; lien?: string | null; outil?: string | null;
  source: "local" | "raccourci" | "cache" | "ia" | "aucun"; jetons: number; du?: string | null; au?: string | null; suggestions?: string[] | null; recherche?: string | null;
  /** Langue de la réponse : ses textes viennent déjà traduits du serveur (pas de traduction de l'interface par-dessus). */
  langue?: "fr" | "en" | "ar";
  /** Brouillon d'email ou de SMS (module Communication), envoyé seulement après relecture par l'utilisateur. */
  message?: any;
  /** Fiche à créer préparée par l'assistant (tiers). */
  creation?: any;
};
type Message = { cle: string; id?: number; date?: string; question: string; reponse?: Reponse; erreur?: string };

const SOURCES: Record<string, [string, string]> = {
  local: ["Sans IA", "Reconnue localement : aucun jeton consommé."],
  raccourci: ["Sans IA (appris)", "Question déjà apprise : résolue localement, aucun jeton."],
  cache: ["Cache", "Même réponse réutilisée : aucun jeton."],
  ia: ["IA", "Réponse du modèle d'IA (les chiffres éventuels viennent de l'ERP)."],
  aucun: ["—", ""],
};

/** Les colonnes de montant portent la devise entre parenthèses : formatées en monnaie ; les autres nombres restent bruts. */
function Cellule({ v, montant }: { v: unknown; montant: boolean }) {
  if (v === null || v === undefined) return <>—</>;
  if (typeof v === "number") return <>{montant ? money(v) : Number.isInteger(v) ? v : v.toLocaleString(locale, { maximumFractionDigits: 3 })}</>;
  if (typeof v === "string" && /^\d{4}-\d{2}-\d{2}$/.test(v)) return <>{date(v)}</>;
  return <>{String(v)}</>;
}

/** Signal entre la page et la bulle : la conversation a changé, l'autre vue la recharge. */
const EVENEMENT = "assistant:conversation";

/**
 * Conversation avec l'assistant, conservée côté serveur par utilisateur (tous appareils) jusqu'à ce qu'il l'efface.
 * Utilisée par la page « Assistant IA » et par la bulle flottante (compact).
 */
export function ConversationAssistant({ compact = false, onLien }: { compact?: boolean; onLien?: () => void }) {
  const { data: cap } = useLoad<any>(`/assistant/capacites?langue=${langue}`);
  const [messages, setMessages] = useState<Message[]>([]);
  const [charge, setCharge] = useState(false);
  const [texte, setTexte] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const [err, setErr] = useState<string | null>(null);
  const [appels, setAppels] = useState<number | null>(null);
  const fin = useRef<HTMLDivElement>(null);
  const seq = useRef(0);
  const moi = useRef(Math.random().toString(36));

  const charger = () => api.get<any[]>("/assistant/historique")
    .then((l) => { setMessages(l.map((m) => ({ cle: `h${m.id}`, id: m.id, date: m.date, question: m.question, reponse: m.reponse }))); setCharge(true); })
    .catch((e) => { setErr(e.message); setCharge(true); });
  useEffect(() => {
    charger();
    const maj = (e: Event) => { if ((e as CustomEvent).detail !== moi.current) charger(); };
    window.addEventListener(EVENEMENT, maj);
    return () => window.removeEventListener(EVENEMENT, maj);
  }, []);
  useEffect(() => { fin.current?.scrollIntoView({ block: "end" }); }, [messages, charge]);
  useEffect(() => { if (cap) setAppels(cap.appelsAujourdhui); }, [cap]);

  async function poser(q: string) {
    const question = q.trim();
    if (question.length < 2 || envoi) return;
    const cle = `n${++seq.current}`;
    setMessages((m) => [...m, { cle, question }]); setTexte(""); setEnvoi(true); setErr(null);
    try {
      const r = await api.post<any>("/assistant/question", { question, langue });
      setMessages((m) => m.map((x) => x.cle === cle ? { ...x, id: r.id, date: r.date, reponse: r.reponse } : x));
      if (r.reponse?.source === "ia") setAppels((a) => (a ?? 0) + 1);
      window.dispatchEvent(new CustomEvent(EVENEMENT, { detail: moi.current }));
    } catch (e) {
      setMessages((m) => m.map((x) => x.cle === cle ? { ...x, erreur: e instanceof Error ? e.message : "Erreur" } : x));
    } finally { setEnvoi(false); }
  }

  async function effacer() {
    if (!window.confirm("Effacer toute la conversation avec l'assistant ? Elle ne pourra pas être récupérée.")) return;
    try { await api.del("/assistant/historique"); setMessages([]); window.dispatchEvent(new CustomEvent(EVENEMENT, { detail: moi.current })); }
    catch (e) { setErr(e instanceof Error ? e.message : "Erreur"); }
  }

  return (
    <div className={`assistant-conversation${compact ? " compact" : ""}`}>
      {!compact && cap && <p className="aide">Posez une question sur vos données : ventes, impayés, stock, trésorerie, RH, paie, production, chantiers, maintenance… Les réponses respectent vos droits et vos dépôts.
        {cap.ia ? ` Les questions reconnues localement ne consomment aucun jeton ; l'IA n'intervient qu'en dernier recours (${appels ?? 0} / ${cap.quotaJour} aujourd'hui).`
          : " Mode local : aucune IA externe n'est appelée."} La conversation est conservée jusqu'à ce que vous l'effaciez.</p>}
      <Erreur msg={err} />
      <div className="assistant-fil" aria-live="polite">
        {charge && messages.length === 0 && cap && (
          <div className="assistant-accueil">
            <h3>{compact ? "Bonjour, que voulez-vous savoir ?" : "Exemples de questions"}</h3>
            <div className="assistant-puces">
              {cap.capacites.slice(0, compact ? 6 : 40).map((c: any) => <button key={c.outil} className="assistant-puce" title={c.description} onClick={() => poser(c.exemple)}>{c.exemple}</button>)}
            </div>
          </div>
        )}
        {messages.map((m) => (
          <div key={m.cle} className="assistant-echange">
            <div className="assistant-question">{m.question}</div>
            <div className="assistant-reponse">
              {!m.reponse && !m.erreur && <span className="aide assistant-attente">Recherche…</span>}
              <Erreur msg={m.erreur ?? null} />
              {m.reponse && <>
                <div {...(m.reponse.langue ? { "data-no-i18n": true, lang: m.reponse.langue, dir: m.reponse.langue === "ar" ? "rtl" : "ltr" } : {})}>
                {m.reponse.titre && <h4>{m.reponse.titre}</h4>}
                <p style={{ whiteSpace: "pre-wrap" }}>{m.reponse.reponse}</p>
                {m.reponse.colonnes?.length > 0 && m.reponse.lignes?.length > 0 && (
                  <div className="assistant-table"><table className="table"><thead><tr>{m.reponse.colonnes.map((c) => <th key={c}>{c}</th>)}</tr></thead>
                    <tbody>{m.reponse.lignes.map((ligne, i) => <tr key={i}>{ligne.map((v, j) => <td key={j} className={typeof v === "number" ? "num" : ""}>
                      <Cellule v={v} montant={/\(/.test(m.reponse!.colonnes[j] ?? "")} /></td>)}</tr>)}</tbody></table></div>
                )}
                {m.reponse.message && <BrouillonMessage b={m.reponse.message} />}
                {m.reponse.creation?.type === "tiers" && <FicheACreer c={m.reponse.creation} />}
                {m.reponse.suggestions && <div className="assistant-puces">{m.reponse.suggestions.map((s) => <button key={s} className="assistant-puce" onClick={() => poser(s)}>{s}</button>)}</div>}
                </div>
                <div className="assistant-pied">
                  {m.reponse.source !== "aucun" && <span className={`assistant-source ${m.reponse.source}`} title={SOURCES[m.reponse.source]?.[1]}>
                    {SOURCES[m.reponse.source]?.[0]}{m.reponse.jetons > 0 ? ` · ${m.reponse.jetons} jetons` : ""}</span>}
                  {m.reponse.du && m.reponse.au && <span className="aide">{date(m.reponse.du)} → {date(m.reponse.au)}</span>}
                  {m.reponse.lien && <Link className="btn petit" to={m.reponse.lien} onClick={onLien}>Ouvrir l'écran</Link>}
                </div>
              </>}
            </div>
          </div>
        ))}
        <div ref={fin} />
      </div>
      <form className="assistant-saisie" onSubmit={(e) => { e.preventDefault(); poser(texte); }}>
        <input value={texte} maxLength={500} autoFocus disabled={envoi} aria-label="Question à l'assistant"
          placeholder={compact ? "Votre question…" : "Ex. : factures du client Dupont, stock de l'article ciment, CA du mois dernier… puis « et le mois précédent ? »"}
          onChange={(e) => setTexte(e.target.value)} />
        <button className="btn primaire" disabled={envoi || texte.trim().length < 2} aria-label="Envoyer">{compact ? "➤" : "Envoyer"}</button>
        {!compact && messages.length > 0 && <button type="button" className="btn" disabled={envoi} onClick={effacer}>Effacer la conversation</button>}
      </form>
      {compact && messages.length > 0 && <button type="button" className="assistant-effacer" disabled={envoi} onClick={effacer}>Effacer la conversation</button>}
    </div>
  );
}

/** Page « Assistant IA » (Analyse) : la même conversation en plein écran. */
export default function Assistant() {
  const l = useListes();
  if (l && !l.parametres.assistantActive)
    return (<><PageHeader titre="Assistant IA" /><Info>L'assistant est désactivé. Activez-le dans <Link to="/parametrage/modules">Administration › Modules</Link>.</Info></>);
  return <div className="assistant"><PageHeader titre="Assistant IA" />{l && <ConversationAssistant />}</div>;
}

/** Bulle flottante présente sur tous les écrans : ouvre la conversation dans un panneau, sans quitter la page. */
export function BulleAssistant() {
  const l = useListes();
  const { user } = useAuth();
  const peut = usePeut();
  const loc = useLocation();
  const [ouvert, setOuvert] = useState(() => { try { return sessionStorage.getItem("assistant-ouvert") === "1"; } catch { return false; } });
  useEffect(() => { try { sessionStorage.setItem("assistant-ouvert", ouvert ? "1" : "0"); } catch { /* stockage indisponible */ } }, [ouvert]);
  useEffect(() => {
    const touche = (e: KeyboardEvent) => { if (e.key === "Escape") setOuvert(false); };
    window.addEventListener("keydown", touche);
    return () => window.removeEventListener("keydown", touche);
  }, []);
  if (!user || !l?.parametres?.assistantActive || !peut("assistant") || loc.pathname.startsWith("/assistant")) return null;
  return (
    <>
      {ouvert && (
        <section className="assistant-bulle-panneau" role="dialog" aria-label="Assistant IA">
          <header>
            <strong>Assistant IA</strong>
            <span style={{ flex: 1 }} />
            <Link to="/assistant" className="assistant-bulle-action" title="Ouvrir en plein écran" onClick={() => setOuvert(false)}>⤢</Link>
            <button className="assistant-bulle-action" title="Réduire" aria-label="Réduire" onClick={() => setOuvert(false)}>✕</button>
          </header>
          <ConversationAssistant compact />
        </section>
      )}
      <button className={`assistant-bulle${ouvert ? " ouverte" : ""}`} aria-label={ouvert ? "Fermer l'assistant" : "Ouvrir l'assistant IA"} title="Assistant IA"
        onClick={() => setOuvert((o) => !o)}>
        {ouvert ? "✕" : (
          <svg viewBox="0 0 24 24" width="26" height="26" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
            <path d="M21 12a8 8 0 0 1-11.8 7L4 20l1.1-4.6A8 8 0 1 1 21 12z" /><path d="M8.5 11h.01M12 11h.01M15.5 11h.01" />
          </svg>
        )}
      </button>
    </>
  );
}

/** Réglages de l'assistant (Administration › Modules). */
export function AssistantReglages({ b, o }: { b: any; o: any }) {
  const { data: st } = useLoad<any>(o.assistantActive ? "/assistant/statistiques" : null, [o.assistantActive]);
  const ia = o.assistantFournisseur && o.assistantFournisseur !== "Aucun";
  return (
    <div className="large">
      <Info>Économe en jetons : chaque question est d'abord reconnue localement (mots-clés en français, anglais et arabe, périodes), puis réutilisée depuis le cache
        ou les questions apprises. L'IA n'est appelée qu'en dernier recours, pour choisir l'outil de lecture : une seule requête courte, sans aucune donnée de l'ERP.</Info>
      <div className="form-grille">
        <Field label="Fournisseur d'IA">
          <select {...b.select("assistantFournisseur", false)}>
            <option value="Aucun">Aucun — routage local seulement (zéro jeton)</option>
            <option value="Anthropic">Anthropic (Claude)</option>
            <option value="OpenAI">API compatible OpenAI (OpenAI, Mistral, Groq, OpenRouter…)</option>
            <option value="Ollama">Ollama — modèle local sur votre serveur</option>
          </select>
        </Field>
        {ia && <>
          <Field label="Modèle"><input {...b.text("assistantModele")} placeholder={o.assistantFournisseur === "Anthropic" ? "claude-haiku-5-5" : o.assistantFournisseur === "Ollama" ? "llama3.2" : "gpt-4o-mini"} /></Field>
          <Field label="Adresse de l'API (facultative)"><input {...b.text("assistantUrl")} placeholder={o.assistantFournisseur === "Ollama" ? "http://localhost:11434/v1" : "adresse officielle"} /></Field>
          {o.assistantFournisseur !== "Ollama" && <Field label="Clé d'API" aide="enregistrée chiffrée ; laisser « •••• » pour la conserver"><input type="password" autoComplete="new-password" {...b.text("assistantCle")} /></Field>}
          <Field label="Jetons générés au plus par appel"><input {...b.num("assistantMaxJetons")} /></Field>
          <Field label="Appels à l'IA par utilisateur et par jour"><input {...b.num("assistantQuotaJour")} /></Field>
          <Field label="Budget mensuel de jetons (0 = sans limite)"><input {...b.num("assistantBudgetJetonsMois")} /></Field>
          <div className="field checks"><span>Apprentissage</span><label><input {...b.check("assistantApprentissage")} /> Mémoriser les questions routées par l'IA pour les résoudre ensuite sans IA</label></div>
          <div className="field checks"><span>Rédaction par l'IA</span><label><input {...b.check("assistantSynthese")} /> Faire rédiger la réponse par l'IA (2ᵉ appel, envoie un résumé de 8 lignes au plus)</label></div>
        </>}
        <Field label="Cache des réponses (minutes, 0 = sans cache)"><input {...b.num("assistantCacheMinutes")} /></Field>
      </div>
      {st && <p className="aide">{`Ce mois : ${st.questions} question(s), ${st.sansIa} % résolues sans IA, ${st.jetons} jeton(s) consommé(s), ${st.raccourcis} question(s) apprise(s).`}</p>}
      <Link to="/assistant">Ouvrir l'assistant</Link>
    </div>
  );
}
