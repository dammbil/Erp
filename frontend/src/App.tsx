import { createContext, useContext, useEffect, useState } from "react";
import { NavLink, Navigate, Route, Routes, useLocation, useNavigate } from "react-router-dom";
import { api } from "./api";
import Login from "./pages/Login";
import Dashboard from "./pages/Dashboard";
import { TierForm, TiersList } from "./pages/Tiers";
import Articles from "./pages/Articles";
import { DocumentForm, DocumentView, DocumentsList } from "./pages/Documents";
import { EtatRetenues, ReglementForm, ReglementsList } from "./pages/Reglements";
import Traites from "./pages/Traites";
import Efactures from "./pages/Efactures";
import { ParamGeneraux, ParamIndex, ParamSociete, ParamTable } from "./pages/Parametrage";
import PrintDocument from "./print/PrintDocument";
import PrintTraites from "./print/PrintTraites";

type Utilisateur = { login: string; nom: string; role: string };
const AuthCtx = createContext<{ user: Utilisateur | null; setUser: (u: Utilisateur | null) => void }>({ user: null, setUser: () => {} });
export const useAuth = () => useContext(AuthCtx);

const MENU: { titre: string; liens: [string, string][] }[] = [
  { titre: "", liens: [["/", "Tableau de bord"]] },
  { titre: "Ventes", liens: [["/documents/devis", "Devis"], ["/documents/factures", "Factures"], ["/documents/avoirs", "Avoirs"]] },
  { titre: "Encaissements", liens: [["/reglements", "Règlements"], ["/traites", "Traites"], ["/reglements/retenues", "Retenues à la source"]] },
  { titre: "Facture électronique", liens: [["/efactures", "El Fatoora (TEIF)"]] },
  { titre: "Référentiel", liens: [["/tiers?type=client", "Clients"], ["/tiers?type=fournisseur", "Fournisseurs"], ["/tiers?type=prospect", "Prospects"], ["/articles", "Articles & prestations"]] },
  { titre: "Administration", liens: [["/parametrage", "Paramétrage"]] },
];

function Layout({ children }: { children: React.ReactNode }) {
  const { user, setUser } = useAuth();
  const nav = useNavigate();
  const loc = useLocation();
  const actif = (to: string) => {
    const [p, q] = to.split("?");
    return loc.pathname === p && (!q || loc.search === `?${q}`);
  };
  return (
    <div className="app">
      <aside className="sidebar">
        <div className="logo">ERP<span>Facturation</span></div>
        <nav>
          {MENU.map((g) => (
            <div key={g.titre} className="groupe">
              {g.titre && <div className="groupe-titre">{g.titre}</div>}
              {g.liens.map(([to, l]) => (
                <NavLink key={to} to={to} end className={() => (actif(to) ? "active" : "")}>{l}</NavLink>
              ))}
            </div>
          ))}
        </nav>
        <div className="user">
          <div>{user?.nom}</div>
          <button className="btn lien" onClick={async () => { await api.post("/auth/logout"); setUser(null); nav("/connexion"); }}>
            Déconnexion
          </button>
        </div>
      </aside>
      <main className="contenu">{children}</main>
    </div>
  );
}

export default function App() {
  const [user, setUser] = useState<Utilisateur | null>(null);
  const [pret, setPret] = useState(false);
  const loc = useLocation();

  useEffect(() => {
    api.get<Utilisateur>("/auth/moi").then(setUser).catch(() => setUser(null)).finally(() => setPret(true));
  }, []);

  if (!pret) return null;
  if (!user && loc.pathname !== "/connexion") return <AuthCtx.Provider value={{ user, setUser }}><Navigate to="/connexion" replace /></AuthCtx.Provider>;

  return (
    <AuthCtx.Provider value={{ user, setUser }}>
      <Routes>
        <Route path="/connexion" element={<Login />} />
        <Route path="/impression/document/:id" element={<PrintDocument />} />
        <Route path="/impression/traites" element={<PrintTraites />} />
        <Route
          path="*"
          element={
            <Layout>
              <Routes>
                <Route path="/" element={<Dashboard />} />
                <Route path="/tiers" element={<TiersList />} />
                <Route path="/tiers/nouveau" element={<TierForm />} />
                <Route path="/tiers/:id" element={<TierForm />} />
                <Route path="/articles" element={<Articles />} />
                <Route path="/documents/:slug" element={<DocumentsList />} />
                <Route path="/documents/:slug/nouveau" element={<DocumentForm />} />
                <Route path="/documents/modifier/:id" element={<DocumentForm />} />
                <Route path="/documents/voir/:id" element={<DocumentView />} />
                <Route path="/reglements" element={<ReglementsList />} />
                <Route path="/reglements/nouveau" element={<ReglementForm />} />
                <Route path="/reglements/retenues" element={<EtatRetenues />} />
                <Route path="/traites" element={<Traites />} />
                <Route path="/efactures" element={<Efactures />} />
                <Route path="/parametrage" element={<ParamIndex />} />
                <Route path="/parametrage/societe" element={<ParamSociete />} />
                <Route path="/parametrage/generaux" element={<ParamGeneraux />} />
                <Route path="/parametrage/:table" element={<ParamTable />} />
                <Route path="*" element={<Navigate to="/" />} />
              </Routes>
            </Layout>
          }
        />
      </Routes>
    </AuthCtx.Provider>
  );
}
