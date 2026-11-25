import ChoixLangue from "../components/ChoixLangue";
import { FormEvent, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../api";
import { useAuth } from "../App";
import { Erreur } from "../ui";

export default function Login() {
  const [login, setLogin] = useState("");
  const [mdp, setMdp] = useState("");
  const [err, setErr] = useState<string | null>(null);
  const { setUser } = useAuth();
  const nav = useNavigate();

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
    <div className="login">
      <form onSubmit={submit} className="carte">
        <div className="logo grand">ERP<span>Facturation</span></div>
        <Erreur msg={err} />
        <label className="field"><span>Identifiant</span><input value={login} onChange={(e) => setLogin(e.target.value)} autoFocus /></label>
        <label className="field"><span>Mot de passe</span><input type="password" value={mdp} onChange={(e) => setMdp(e.target.value)} /></label>
        <button className="btn primaire plein">Se connecter</button>
        <ChoixLangue className="plein" />
      </form>
    </div>
  );
}
