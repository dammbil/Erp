import ChoixLangue from "../components/ChoixLangue";
import { FormEvent, ReactNode, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../api";
import { useAuth } from "../App";
import { Erreur } from "../ui";
import { Apparence, useApparence } from "../apparence";

/** Habillage de la page de connexion (fond, position de la carte, coordonnées de la société) : partagé avec l'aperçu du paramétrage. */
export function PageConnexion({ a, children, apercu }: { a: Apparence; children: ReactNode; apercu?: boolean }) {
  const s = a.societe ?? {};
  const fond = a.connexionImageBase64
    ? { backgroundImage: `url(${a.connexionImageBase64})`, backgroundSize: "cover", backgroundPosition: "center" }
    : { background: `linear-gradient(135deg, ${a.connexionCouleur1 || "#0b2e28"}, ${a.connexionCouleur2 || "#1a5a4d"})` };
  const coordonnees = [
    s.adresse && ["📍", s.adresse], s.telephone && ["☎", s.telephone], s.email && ["✉", s.email], s.siteWeb && ["🌐", s.siteWeb],
    s.matriculeFiscal && ["MF", s.matriculeFiscal], s.registreCommerce && ["RC", s.registreCommerce],
  ].filter(Boolean) as [string, string][];
  return (
    <div className={`login pos-${(a.connexionPosition || "Centre").toLowerCase()}${apercu ? " apercu" : ""}`} style={fond}>
      <div className="carte">
        {s.logo && <img className="login-logo" src={s.logo} alt={s.raisonSociale ?? ""} />}
        <div className="logo grand">{a.connexionTitre?.trim() || a.nomApplication}{a.sousTitre && <span>{a.sousTitre}</span>}</div>
        {a.connexionMessage && <p className="login-message">{a.connexionMessage}</p>}
        {children}
        {(s.raisonSociale || coordonnees.length > 0) && (
          <div className="login-societe">
            {s.raisonSociale && <b>{s.raisonSociale}</b>}
            {coordonnees.map(([i, v]) => <div key={i}><span className="login-ico">{i}</span>{v}</div>)}
          </div>
        )}
      </div>
    </div>
  );
}

export default function Login() {
  const [login, setLogin] = useState("");
  const [mdp, setMdp] = useState("");
  const [err, setErr] = useState<string | null>(null);
  const { setUser } = useAuth();
  const nav = useNavigate();
  const apparence = useApparence();

  async function submit(e: FormEvent) {
    e.preventDefault();
    try {
      setUser(await api.post("/auth/login", { login, motDePasse: mdp }));
      nav("/");
    } catch (ex: any) {
      setErr(ex.message);
    }
  }

  return (
    <PageConnexion a={apparence}>
      <form onSubmit={submit} className="login-form">
        <Erreur msg={err} />
        <label className="field"><span>Identifiant</span><input value={login} onChange={(e) => setLogin(e.target.value)} autoFocus /></label>
        <label className="field"><span>Mot de passe</span><input type="password" value={mdp} onChange={(e) => setMdp(e.target.value)} /></label>
        <button className="btn primaire plein">Se connecter</button>
        <ChoixLangue className="plein" />
      </form>
    </PageConnexion>
  );
}
