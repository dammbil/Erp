import ChoixLangue from "../components/ChoixLangue";
import { FormEvent, ReactNode, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../api";
import { useAuth } from "../App";
import { Erreur } from "../ui";
import { Apparence, useApparence } from "../apparence";
import "../login.css";

function ConnexionIcone({ nom }: { nom: "compte" | "cle" | "oeil" | "masquer" | "fleche" | "globe" }) {
  const chemins = {
    compte: "M20 21v-2a7 7 0 0 0-14 0v2M13 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8Z",
    cle: "M6 10V7a6 6 0 0 1 12 0v3M4 10h16v11H4ZM12 14v3",
    oeil: "M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12ZM15 12a3 3 0 1 1-6 0 3 3 0 0 1 6 0Z",
    masquer: "M3 3l18 18M10.5 5.1 12 5c6.5 0 10 7 10 7a20 20 0 0 1-3.1 3.9M6.1 6.1A21 21 0 0 0 2 12s3.5 7 10 7a12 12 0 0 0 5.9-1.6M10 10a3 3 0 0 0 4 4",
    fleche: "M5 12h14M13 6l6 6-6 6",
    globe: "M21 12a9 9 0 1 1-18 0 9 9 0 0 1 18 0ZM3 12h18M12 3c5 5 5 13 0 18-5-5-5-13 0-18Z",
  };
  return <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" strokeWidth="1.65" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d={chemins[nom]} /></svg>;
}

/** Shared with the appearance settings; configured card alignment and branding remain authoritative. */
export function PageConnexion({ a, children, apercu }: { a: Apparence; children: ReactNode; apercu?: boolean }) {
  const s = a.societe ?? {};
  const fond = a.connexionImageBase64
    ? { backgroundImage: `url(${a.connexionImageBase64})`, backgroundSize: "cover", backgroundPosition: "center" }
    : { background: `linear-gradient(135deg, ${a.connexionCouleur1 || "#0b2e28"}, ${a.connexionCouleur2 || "#1a5a4d"})` };
  const position = ["Gauche", "Droite"].includes(a.connexionPosition) ? a.connexionPosition.toLowerCase() : "centre";
  const coordonnees = [
    s.adresse && ["Adresse", s.adresse], s.telephone && ["Téléphone", s.telephone], s.email && ["Email", s.email], s.siteWeb && ["Site web", s.siteWeb],
    s.matriculeFiscal && ["MF", s.matriculeFiscal], s.registreCommerce && ["RC", s.registreCommerce],
  ].filter(Boolean) as [string, string][];
  return (
    <div className={`login login-modern pos-${position}${apercu ? " apercu" : ""}${a.connexionImageBase64 ? " login-image" : ""}`} style={fond}>
      <div className="login-decor" aria-hidden="true"><i /><i /><i /></div>
      <header className="login-masthead">
        <div className="login-wordmark" data-no-i18n>
          {a.iconeDansMenu && a.iconeBase64
            ? <img src={a.iconeBase64} alt="" />
            : <span className="login-brand-symbol" aria-hidden="true"><i /><i /><i /><i /></span>}
          <span>{a.nomApplication}</span>
        </div>
        <span className="login-workspace">Espace de travail</span>
      </header>
      <div className="carte login-card">
        <div className="login-card-heading">
          {s.logo && <img className="login-logo" src={s.logo} alt={s.raisonSociale ?? ""} />}
          <span className="login-eyebrow">Bienvenue</span>
          <h1 className="login-title" data-no-i18n>{a.connexionTitre?.trim() || a.nomApplication}</h1>
          {a.sousTitre && <p className="login-subtitle" data-no-i18n>{a.sousTitre}</p>}
          <div className="login-heading-line" aria-hidden="true" />
          <p className="login-message">{a.connexionMessage || "Connectez-vous pour retrouver votre espace de travail."}</p>
        </div>
        {children}
        {(s.raisonSociale || coordonnees.length > 0) && (
          <div className="login-societe">
            {s.raisonSociale && <b data-no-i18n>{s.raisonSociale}</b>}
            {coordonnees.map(([i, v]) => <div className="login-contact" key={i}><span className="login-contact-label">{i}</span><span data-no-i18n>{v}</span></div>)}
          </div>
        )}
      </div>
      {!apercu && <footer className="login-footer"><span>Votre gestion au quotidien, dans un seul espace.</span></footer>}
    </div>
  );
}

export default function Login() {
  const [login, setLogin] = useState("");
  const [mdp, setMdp] = useState("");
  const [visible, setVisible] = useState(false);
  const [enCours, setEnCours] = useState(false);
  const requeteEnCours = useRef(false);
  const [err, setErr] = useState<string | null>(null);
  const { setUser } = useAuth();
  const nav = useNavigate();
  const apparence = useApparence();

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (requeteEnCours.current) return;
    requeteEnCours.current = true;
    setEnCours(true);
    setErr(null);
    try {
      setUser(await api.post("/auth/login", { login, motDePasse: mdp }));
      nav("/", { replace: true });
    } catch (ex: unknown) {
      setErr(ex instanceof Error ? ex.message : "La connexion a échoué. Veuillez réessayer.");
    } finally {
      requeteEnCours.current = false;
      setEnCours(false);
    }
  }

  return (
    <PageConnexion a={apparence}>
      <form onSubmit={submit} className="login-form" aria-busy={enCours}>
        <div role="alert" className="login-error"><Erreur msg={err} /></div>
        <div className="field">
          <label className="login-field-label" htmlFor="connexion-identifiant">Identifiant</label>
          <div className="login-input-wrap">
            <ConnexionIcone nom="compte" />
            <input id="connexion-identifiant" name="username" value={login} onChange={(e) => setLogin(e.target.value)} autoComplete="username" autoCapitalize="none" spellCheck={false} required autoFocus disabled={enCours} />
          </div>
        </div>
        <div className="field">
          <label className="login-field-label" htmlFor="connexion-mot-de-passe">Mot de passe</label>
          <div className="login-input-wrap">
            <ConnexionIcone nom="cle" />
            <input id="connexion-mot-de-passe" name="password" type={visible ? "text" : "password"} value={mdp} onChange={(e) => setMdp(e.target.value)} autoComplete="current-password" required disabled={enCours} />
            <button className="login-password-toggle" type="button" aria-label={visible ? "Masquer le mot de passe" : "Afficher le mot de passe"} title={visible ? "Masquer le mot de passe" : "Afficher le mot de passe"} aria-pressed={visible} onClick={() => setVisible((v) => !v)} disabled={enCours}>
              <ConnexionIcone nom={visible ? "masquer" : "oeil"} />
            </button>
          </div>
        </div>
        <button className="btn primaire plein login-submit" type="submit" disabled={enCours}>
          {enCours && <span className="login-spinner" aria-hidden="true" />}
          <span>{enCours ? "Connexion en cours…" : "Se connecter"}</span>
          {!enCours && <ConnexionIcone nom="fleche" />}
        </button>
        <p className="login-help">Utilisez les identifiants transmis par votre administrateur.</p>
        <div className="login-language"><ConnexionIcone nom="globe" /><ChoixLangue /></div>
      </form>
    </PageConnexion>
  );
}

/** Changement obligatoire du mot de passe (mot de passe initial ou temporaire) avant tout accès à l'application. */
export function MotDePasseObligatoire() {
  const [actuel, setActuel] = useState("");
  const [nouveau, setNouveau] = useState("");
  const [confirmation, setConfirmation] = useState("");
  const [enCours, setEnCours] = useState(false);
  const [err, setErr] = useState<string | null>(null);
  const { user, setUser } = useAuth();
  const nav = useNavigate();
  const apparence = useApparence();

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (enCours) return;
    if (nouveau !== confirmation) { setErr("Les deux mots de passe ne correspondent pas."); return; }
    setEnCours(true);
    setErr(null);
    try {
      await api.post("/auth/mot-de-passe", { actuel, nouveau });
      setUser(await api.get("/auth/moi"));
      nav("/", { replace: true });
    } catch (ex: unknown) {
      setErr(ex instanceof Error ? ex.message : "Le changement a échoué. Veuillez réessayer.");
    } finally {
      setEnCours(false);
    }
  }

  async function deconnecter() {
    try { await api.post("/auth/logout"); } finally { setUser(null); nav("/connexion", { replace: true }); }
  }

  return (
    <PageConnexion a={apparence}>
      <form onSubmit={submit} className="login-form" aria-busy={enCours}>
        <p className="login-help">Votre mot de passe est provisoire : choisissez un mot de passe personnel pour continuer.</p>
        <div role="alert" className="login-error"><Erreur msg={err} /></div>
        <input type="text" name="username" autoComplete="username" value={user?.login ?? ""} readOnly hidden />
        <div className="field">
          <label className="login-field-label" htmlFor="mdp-actuel">Mot de passe actuel</label>
          <div className="login-input-wrap"><ConnexionIcone nom="cle" />
            <input id="mdp-actuel" type="password" value={actuel} onChange={(e) => setActuel(e.target.value)} autoComplete="current-password" required autoFocus disabled={enCours} />
          </div>
        </div>
        <div className="field">
          <label className="login-field-label" htmlFor="mdp-nouveau">Nouveau mot de passe (8 caractères minimum)</label>
          <div className="login-input-wrap"><ConnexionIcone nom="cle" />
            <input id="mdp-nouveau" type="password" value={nouveau} onChange={(e) => setNouveau(e.target.value)} autoComplete="new-password" minLength={8} required disabled={enCours} />
          </div>
        </div>
        <div className="field">
          <label className="login-field-label" htmlFor="mdp-confirmation">Confirmation</label>
          <div className="login-input-wrap"><ConnexionIcone nom="cle" />
            <input id="mdp-confirmation" type="password" value={confirmation} onChange={(e) => setConfirmation(e.target.value)} autoComplete="new-password" minLength={8} required disabled={enCours} />
          </div>
        </div>
        <button className="btn primaire plein login-submit" type="submit" disabled={enCours}>
          {enCours && <span className="login-spinner" aria-hidden="true" />}
          <span>{enCours ? "Enregistrement…" : "Changer le mot de passe"}</span>
        </button>
        <button className="btn plein" type="button" onClick={deconnecter} disabled={enCours}>Se déconnecter</button>
      </form>
    </PageConnexion>
  );
}
