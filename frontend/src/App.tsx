import { createContext, useContext, useEffect, useState } from "react";
import { NavLink, Navigate, Route, Routes, useLocation, useNavigate } from "react-router-dom";
import { api } from "./api";
import Login from "./pages/Login";
import Dashboard from "./pages/Dashboard";
import { TierForm, TiersList } from "./pages/Tiers";
import ArticlesList, { ArticleForm } from "./pages/Articles";
import { Attributs, Depots, Familles } from "./pages/StockReferentiels";
import { Utilisateurs } from "./pages/Utilisateurs";
import { EtatStock, Expirations, Marges, Mouvements } from "./pages/Stock";
import { BonStockForm, BonStockView, BonsStockList } from "./pages/BonsStock";
import PrintBonStock from "./print/PrintBonStock";
import Numerotation from "./pages/Numerotation";
import Reprise from "./pages/Reprise";
import { AnalyseCharges, ChargeForm, ChargesRecurrentes, EcheancierFournisseurs, ReleveFournisseur } from "./pages/Charges";
import ChoixLangue from "./components/ChoixLangue";
import { moduleDeRoute, styleDroits, type Droits, type DroitsModule } from "./droits";
import { ContratForm, ContratView, ContratsList, LocationsAFacturer, MaterielChezClients } from "./pages/Locations";
import PrintContrat from "./print/PrintContrat";
import { InventaireSaisie, InventairesList } from "./pages/Inventaires";
import { CommandeForm, CommandeView, CommandesList, Proposition, ReceptionForm, ReceptionView, ReceptionsList } from "./pages/Achats";
import { DocumentForm, DocumentView, DocumentsList } from "./pages/Documents";
import { EtatRetenues, ReglementForm, ReglementsList } from "./pages/Reglements";
import Traites from "./pages/Traites";
import Efactures from "./pages/Efactures";
import Tej from "./pages/Tej";
import { useListes } from "./ui";
import { ParamGeneraux, ParamIndex, ParamSociete, ParamTable } from "./pages/Parametrage";
import PrintDocument from "./print/PrintDocument";
import PrintTraites from "./print/PrintTraites";
import PrintCertificat from "./print/PrintCertificat";
import { Certificats, DeclarationRetenues, DettesFournisseurs, FactureAchatForm, FactureAchatView, FacturesAchatList, PaiementForm, PaiementsList, ReceptionsAFacturer } from "./pages/FacturesAchat";

type Utilisateur = { login: string; nom: string; role: string; profil?: string | null; droits?: Droits };
const AuthCtx = createContext<{ user: Utilisateur | null; setUser: (u: Utilisateur | null) => void }>({ user: null, setUser: () => {} });
export const useAuth = () => useContext(AuthCtx);
/** Droit de l'utilisateur connecté sur un module. */
export function usePeut() {
  const { user } = useAuth();
  return (module: string, action: keyof DroitsModule = "lire") => user?.role === "Admin" || !!user?.droits?.[module]?.[action];
}
/** Un écran dont le module dépend des données (devis / facture, type de bon) le déclare ici pour l'affichage des boutons. */
const ModulePageCtx = createContext<(m: string | null) => void>(() => {});
export function useModulePage(module: string | null | undefined) {
  const set = useContext(ModulePageCtx);
  useEffect(() => { if (module) set(module); return () => set(null); }, [module]);
}

const MENU: { titre: string; liens: [string, string][] }[] = [
  { titre: "", liens: [["/", "Tableau de bord"]] },
  { titre: "Ventes", liens: [["/documents/devis", "Devis"], ["/documents/factures", "Factures"], ["/documents/avoirs", "Avoirs"]] },
  { titre: "Encaissements", liens: [["/reglements", "Règlements"], ["/traites", "Traites"], ["/reglements/retenues", "Retenues à la source"]] },
  { titre: "Facture électronique", liens: [["/efactures", "El Fatoora (TTN)"]] },
  { titre: "Articles & stock", liens: [["/articles", "Articles & prestations"], ["/stock/etat", "État du stock"],
    ["/stock/bons/livraisons", "Bons de livraison"], ["/stock/bons/retours", "Retours clients"], ["/stock/bons/transferts", "Bons de transfert"],
    ["/stock/bons/corrections", "Corrections de stock"], ["/stock/inventaires", "Inventaires"], ["/stock/mouvements", "Mouvements"], ["/stock/expirations", "Péremptions"], ["/stock/depots", "Dépôts & zones"]] },
  { titre: "Achats", liens: [["/achats/proposition", "Réapprovisionnement"], ["/achats/commandes", "Bons de commande"], ["/achats/receptions", "Réceptions"],
    ["/achats/a-facturer", "Réceptions à facturer"], ["/achats/factures", "Factures fournisseurs"], ["/achats/factures?avoirs=1", "Avoirs fournisseurs"],
    ["/achats/charges", "Charges récurrentes"], ["/achats/analyse-charges", "Analyse des charges"],
    ["/achats/paiements", "Paiements fournisseurs"], ["/achats/echeancier", "Échéancier fournisseurs"], ["/achats/releve", "Relevé fournisseur"], ["/achats/certificats", "Certificats de retenue"], ["/achats/tej", "Dépôts TEJ"], ["/achats/declaration-retenues", "Déclaration des retenues"],
    ["/achats/dettes", "Dettes fournisseurs"]] },
  { titre: "Location", liens: [["/locations", "Contrats de location"], ["/stock/bons/location-sorties", "Bons de location"], ["/stock/bons/location-retours", "Retours de location"],
    ["/locations/a-facturer", "Locations à facturer"], ["/locations/chez-clients", "Matériel chez les clients"]] },
  { titre: "Analyse", liens: [["/marges", "Marges"]] },
  { titre: "Référentiel", liens: [["/tiers", "Tous les tiers"], ["/tiers?type=client", "Clients"], ["/tiers?type=fournisseur", "Fournisseurs"], ["/tiers?type=prospect", "Prospects"]] },
  { titre: "Administration", liens: [["/parametrage", "Paramétrage"], ["/utilisateurs", "Utilisateurs"], ["/reprise", "Reprise Dolibarr"]] },
];

function Layout({ children }: { children: React.ReactNode }) {
  const { user, setUser } = useAuth();
  const listes = useListes();
  const nav = useNavigate();
  const masque = (to: string) => (to === "/efactures" && listes && !listes.parametres.efactureActive)
    || (to === "/achats/tej" && listes && !listes.parametres.tejActif)
    || ((to.startsWith("/locations") || to.startsWith("/stock/bons/location-")) && listes && !listes.parametres.locationActive);
  const loc = useLocation();
  const peut = usePeut();
  const [modulePage, setModulePage] = useState<string | null>(null);
  const moduleCourant = modulePage ?? moduleDeRoute(loc.pathname);
  const autorise = (to: string) => { const m = moduleDeRoute(to); return !m || peut(m, "lire"); };
  const actif = (to: string) => {
    const [p, q] = to.split("?");
    return loc.pathname === p && (!q || loc.search === `?${q}`);
  };
  return (
    <div className="app">
      <aside className="sidebar">
        <div className="logo">ERP<span>Facturation</span></div>
        <nav>
          {MENU.filter((g) => g.liens.some(([to]) => !masque(to) && autorise(to))).map((g) => (
            <div key={g.titre} className="groupe">
              {g.titre && <div className="groupe-titre">{g.titre}</div>}
              {g.liens.filter(([to]) => autorise(to) && !masque(to)).map(([to, l]) => (
                <NavLink key={to} to={to} end className={() => (actif(to) ? "active" : "")}>{l}</NavLink>
              ))}
            </div>
          ))}
        </nav>
        <div className="user">
          <div>{user?.nom}{user?.profil && <small> · {user.profil}</small>}</div>
          <ChoixLangue />
          <button className="btn lien" onClick={async () => { await api.post("/auth/logout"); setUser(null); nav("/connexion"); }}>
            Déconnexion
          </button>
        </div>
      </aside>
      <style>{styleDroits(user?.role === "Admin" ? undefined : user?.droits, moduleCourant)}</style>
      <main className="contenu">
        <ModulePageCtx.Provider value={setModulePage}>
          {moduleCourant && !peut(moduleCourant, "lire")
            ? moduleCourant === "tableau-de-bord" ? <div className="carte"><h2>Bienvenue {user?.nom}</h2><p>Choisissez un module dans le menu.</p></div>
            : <div className="alerte erreur">Vous n'avez pas accès à ce module. Demandez à votre administrateur de l'ajouter à votre profil.</div>
            : children}
        </ModulePageCtx.Provider>
      </main>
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
        <Route path="/impression/bon-stock/:id" element={<PrintBonStock />} />
        <Route path="/impression/contrat-location/:id" element={<PrintContrat />} />
        <Route path="/impression/certificat/:id" element={<PrintCertificat />} />
        <Route
          path="*"
          element={
            <Layout>
              <Routes>
                <Route path="/" element={<Dashboard />} />
                <Route path="/tiers" element={<TiersList />} />
                <Route path="/tiers/nouveau" element={<TierForm />} />
                <Route path="/tiers/:id" element={<TierForm />} />
                <Route path="/articles" element={<ArticlesList />} />
                <Route path="/articles/:id" element={<ArticleForm />} />
                <Route path="/stock/familles" element={<Familles />} />
                <Route path="/stock/attributs" element={<Attributs />} />
                <Route path="/stock/depots" element={<Depots />} />
                <Route path="/stock/etat" element={<EtatStock />} />
                <Route path="/stock/mouvements" element={<Mouvements />} />
                <Route path="/locations" element={<ContratsList />} />
                <Route path="/locations/nouveau" element={<ContratForm />} />
                <Route path="/locations/modifier/:id" element={<ContratForm />} />
                <Route path="/locations/a-facturer" element={<LocationsAFacturer />} />
                <Route path="/locations/chez-clients" element={<MaterielChezClients />} />
                <Route path="/locations/:id" element={<ContratView />} />
                <Route path="/stock/bons/voir/:id" element={<BonStockView />} />
                <Route path="/stock/bons/modifier/:id" element={<BonStockForm />} />
                <Route path="/stock/bons/:slug" element={<BonsStockList />} />
                <Route path="/stock/bons/:slug/nouveau" element={<BonStockForm />} />
                <Route path="/stock/expirations" element={<Expirations />} />
                <Route path="/stock/inventaires" element={<InventairesList />} />
                <Route path="/stock/inventaires/:id" element={<InventaireSaisie />} />
                <Route path="/achats/commandes" element={<CommandesList />} />
                <Route path="/achats/commandes/nouveau" element={<CommandeForm />} />
                <Route path="/achats/commandes/:id" element={<CommandeView />} />
                <Route path="/achats/commandes/:id/modifier" element={<CommandeForm />} />
                <Route path="/achats/proposition" element={<Proposition />} />
                <Route path="/achats/receptions" element={<ReceptionsList />} />
                <Route path="/achats/receptions/nouveau" element={<ReceptionForm />} />
                <Route path="/achats/receptions/:id" element={<ReceptionView />} />
                <Route path="/marges" element={<Marges />} />
                <Route path="/achats/a-facturer" element={<ReceptionsAFacturer />} />
                <Route path="/achats/factures" element={<FacturesAchatList />} />
                <Route path="/achats/factures/nouveau" element={<FactureAchatForm />} />
                <Route path="/achats/factures/:id" element={<FactureAchatView />} />
                <Route path="/achats/factures/:id/modifier" element={<FactureAchatForm />} />
                <Route path="/achats/charges" element={<ChargesRecurrentes />} />
                <Route path="/achats/charges/:id" element={<ChargeForm />} />
                <Route path="/achats/analyse-charges" element={<AnalyseCharges />} />
                <Route path="/achats/echeancier" element={<EcheancierFournisseurs />} />
                <Route path="/achats/releve" element={<ReleveFournisseur />} />
                <Route path="/achats/paiements" element={<PaiementsList />} />
                <Route path="/achats/paiements/nouveau" element={<PaiementForm />} />
                <Route path="/achats/certificats" element={<Certificats />} />
                <Route path="/achats/declaration-retenues" element={<DeclarationRetenues />} />
                <Route path="/achats/dettes" element={<DettesFournisseurs />} />
                <Route path="/achats/tej" element={<Tej />} />
                <Route path="/utilisateurs" element={<Utilisateurs />} />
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
                <Route path="/parametrage/numerotation" element={<Numerotation />} />
                <Route path="/reprise" element={<Reprise />} />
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
