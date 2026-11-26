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
import { Caisses, CloturesCaisse, JournalCaisse, ParamCaisses, TransfertsTresorerie } from "./pages/Caisse";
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

type Lien = [string, string];
type ModuleMenu = { id: string; titre: string; icone: string; sections: { titre?: string; liens: Lien[] }[] };

/** Tracés d'icônes (24 × 24, trait). */
const ICONES: Record<string, string> = {
  accueil: "M3 11l9-8 9 8M5 10v10h5v-6h4v6h5V10",
  ventes: "M6 3h9l4 4v14H6zM14 3v5h5M9 13h7M9 17h5",
  encaissements: "M3 7h18v10H3zM3 11h18M7 15h3",
  efacture: "M6 3h9l4 4v14H6zM9 14l2 2 4-4",
  stock: "M3 7l9-4 9 4-9 4zM3 7v10l9 4 9-4V7M12 11v10",
  achats: "M3 6h11v9H3zM14 9h4l3 3v3h-7M7 18a2 2 0 1 0 0-.01M17 18a2 2 0 1 0 0-.01",
  location: "M15 7a4 4 0 1 1-3.9 4.9L4 19v2h3v-2h2v-2h2l1.5-1.5",
  analyse: "M4 20V10M10 20V4M16 20v-7M22 20H2",
  referentiel: "M9 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM2 21a7 7 0 0 1 14 0M17 11a3 3 0 1 0 0-6M22 21a5 5 0 0 0-5-5",
  admin: "M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6zM19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-2.9 1.2V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-2.9-1.2l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1A1.7 1.7 0 0 0 3 14.1H3a2 2 0 1 1 0-4h.1A1.7 1.7 0 0 0 4.6 9l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1A1.7 1.7 0 0 0 10 4.6V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 2.9 1.2l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0 1.2 2.9H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z",
  replier: "M15 6l-6 6 6 6",
  sortie: "M9 21H5V3h4M16 17l5-5-5-5M21 12H9",
  caisse: "M3 9h18v11H3zM5 9V6h14v3M7 13h4M15 16h2M7 16h4",
};
function Icone({ nom }: { nom: string }) {
  return <svg viewBox="0 0 24 24" width="22" height="22" fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round" aria-hidden><path d={ICONES[nom]} /></svg>;
}

const MENU: ModuleMenu[] = [
  { id: "accueil", titre: "Tableau de bord", icone: "accueil", sections: [{ liens: [["/", "Tableau de bord"]] }] },
  { id: "ventes", titre: "Ventes", icone: "ventes", sections: [{ liens: [["/documents/devis", "Devis"], ["/documents/factures", "Factures"], ["/documents/avoirs", "Avoirs"]] }] },
  { id: "encaissements", titre: "Encaissements", icone: "encaissements", sections: [{ liens: [["/reglements", "Règlements"], ["/traites", "Traites"], ["/reglements/retenues", "Retenues à la source"]] }] },
  { id: "caisse", titre: "Caisse", icone: "caisse", sections: [{ liens: [["/caisse", "Caisses et soldes"], ["/caisse/journal", "Journal de caisse"],
    ["/caisse/transferts", "Transferts caisse / banque"], ["/caisse/clotures", "Clôtures de caisse"]] }] },
  { id: "efacture", titre: "Facture électronique", icone: "efacture", sections: [{ liens: [["/efactures", "El Fatoora (TTN)"]] }] },
  { id: "stock", titre: "Articles & stock", icone: "stock", sections: [
    { titre: "Articles", liens: [["/articles", "Articles & prestations"], ["/stock/etat", "État du stock"]] },
    { titre: "Bons", liens: [["/stock/bons/livraisons", "Bons de livraison"], ["/stock/bons/retours", "Retours clients"], ["/stock/bons/transferts", "Bons de transfert"], ["/stock/bons/corrections", "Corrections de stock"]] },
    { titre: "Contrôle", liens: [["/stock/inventaires", "Inventaires"], ["/stock/mouvements", "Mouvements"], ["/stock/expirations", "Péremptions"]] },
    { titre: "Référentiels", liens: [["/stock/depots", "Dépôts & zones"], ["/stock/familles", "Familles d'articles"], ["/stock/attributs", "Attributs de variantes (taille, couleur…)"]] }] },
  { id: "achats", titre: "Achats", icone: "achats", sections: [
    { titre: "Approvisionnement", liens: [["/achats/proposition", "Réapprovisionnement"], ["/achats/commandes", "Bons de commande"], ["/achats/receptions", "Réceptions"], ["/achats/a-facturer", "Réceptions à facturer"]] },
    { titre: "Factures & charges", liens: [["/achats/factures", "Factures fournisseurs"], ["/achats/factures?avoirs=1", "Avoirs fournisseurs"], ["/achats/charges", "Charges récurrentes"], ["/achats/analyse-charges", "Analyse des charges"]] },
    { titre: "Paiements", liens: [["/achats/paiements", "Paiements fournisseurs"], ["/achats/echeancier", "Échéancier fournisseurs"], ["/achats/releve", "Relevé fournisseur"], ["/achats/dettes", "Dettes fournisseurs"]] },
    { titre: "Retenues à la source", liens: [["/achats/certificats", "Certificats de retenue"], ["/achats/tej", "Dépôts TEJ"], ["/achats/declaration-retenues", "Déclaration des retenues"]] }] },
  { id: "location", titre: "Location", icone: "location", sections: [{ liens: [["/locations", "Contrats de location"], ["/stock/bons/location-sorties", "Bons de location"], ["/stock/bons/location-retours", "Retours de location"],
    ["/locations/a-facturer", "Locations à facturer"], ["/locations/chez-clients", "Matériel chez les clients"]] }] },
  { id: "analyse", titre: "Analyse", icone: "analyse", sections: [{ liens: [["/marges", "Marges"]] }] },
  { id: "referentiel", titre: "Référentiel", icone: "referentiel", sections: [{ liens: [["/tiers", "Tous les tiers"], ["/tiers?type=client", "Clients"], ["/tiers?type=fournisseur", "Fournisseurs"], ["/tiers?type=prospect", "Prospects"]] }] },
  { id: "admin", titre: "Administration", icone: "admin", sections: [
    { titre: "Paramétrage", liens: [["/parametrage", "Vue d'ensemble"], ["/parametrage/societe", "Société"], ["/parametrage/generaux", "Paramètres généraux"], ["/parametrage/numerotation", "Numérotation et codification"]] },
    { titre: "Trésorerie", liens: [["/parametrage/caisses", "Caisses"], ["/parametrage/comptes-banque", "Comptes bancaires"]] },
    { titre: "Utilisateurs", liens: [["/utilisateurs", "Utilisateurs et profils"]] },
    { titre: "Migration", liens: [["/parametrage/migration", "Reprise Dolibarr"]] }] },
];

/** Module du menu correspondant à l'adresse courante (lien le plus précis). */
function moduleMenuDe(chemin: string): string | null {
  let res: [string, number] | null = null;
  for (const m of MENU) for (const s of m.sections) for (const [to] of s.liens) {
    const p = to.split("?")[0];
    const ok = p === "/" ? chemin === "/" : chemin === p || chemin.startsWith(p + "/");
    if (ok && (!res || p.length > res[1])) res = [m.id, p.length];
  }
  if (!res && chemin.startsWith("/parametrage")) return "admin";
  return res?.[0] ?? null;
}

function lireReplie() { try { return localStorage.getItem("erp.menu.replie") === "1"; } catch { return false; } }

function Layout({ children }: { children: React.ReactNode }) {
  const { user, setUser } = useAuth();
  const listes = useListes();
  const nav = useNavigate();
  const masque = (to: string) => (to === "/efactures" && listes && !listes.parametres.efactureActive)
    || (to === "/achats/tej" && listes && !listes.parametres.tejActif)
    || (to.startsWith("/caisse") && listes && !listes.parametres.caisseActive)
    || ((to.startsWith("/locations") || to.startsWith("/stock/bons/location-")) && listes && !listes.parametres.locationActive);
  const loc = useLocation();
  const peut = usePeut();
  const [modulePage, setModulePage] = useState<string | null>(null);
  const moduleCourant = modulePage ?? moduleDeRoute(loc.pathname);
  const autorise = (to: string) => { const m = moduleDeRoute(to); return !m || peut(m, "lire"); };
  const visible = (to: string) => autorise(to) && !masque(to);
  const actif = (to: string) => {
    const [p, q] = to.split("?");
    return loc.pathname === p && (!q || loc.search === `?${q}`);
  };
  // Modules actifs (au moins un écran visible) et leurs sections visibles
  const modules = MENU.map((m) => ({ ...m, sections: m.sections.map((s) => ({ ...s, liens: s.liens.filter(([to]) => visible(to)) })).filter((s) => s.liens.length) }))
    .filter((m) => m.sections.length);
  const deRoute = moduleMenuDe(loc.pathname);
  const [choisi, setChoisi] = useState<string | null>(null);
  useEffect(() => setChoisi(null), [loc.pathname]);
  const ouvert = modules.find((m) => m.id === (choisi ?? deRoute)) ?? modules[0];
  const [replie, setReplie] = useState(lireReplie);
  const basculer = () => setReplie((r) => { try { localStorage.setItem("erp.menu.replie", r ? "0" : "1"); } catch { /* stockage indisponible */ } return !r; });
  // Petit écran : le menu des pages se referme après un choix
  useEffect(() => { if (window.innerWidth < 900) setReplie(true); }, [loc.pathname]);
  const ouvrirModule = (m: ModuleMenu) => {
    const premier = m.sections[0].liens[0][0];
    if (m.sections.length === 1 && m.sections[0].liens.length === 1) { nav(premier); return; }
    if (m.id === deRoute && !choisi) { if (replie) basculer(); return; }
    setChoisi(m.id);
    if (replie) basculer();
  };

  return (
    <div className={`app${replie ? " menu-replie" : ""}`}>
      <aside className="rail">
        <div className="rail-logo" title="ERP">ERP</div>
        <nav>
          {modules.map((m) => (
            <button key={m.id} className={`rail-btn${m.id === ouvert?.id ? " active" : ""}${m.id === deRoute ? " courant" : ""}`} title={m.titre} onClick={() => ouvrirModule(m)}>
              <Icone nom={m.icone} /><span>{m.titre}</span>
            </button>
          ))}
        </nav>
        {replie && (
          <button className="rail-btn" title="Déconnexion" onClick={async () => { await api.post("/auth/logout"); setUser(null); nav("/connexion"); }}>
            <Icone nom="sortie" />
          </button>
        )}
        <button className="rail-btn rail-replier" title={replie ? "Afficher le menu" : "Masquer le menu"} onClick={basculer}>
          <span className="rail-fleche"><Icone nom="replier" /></span>
        </button>
      </aside>
      {!replie && ouvert && (
        <aside className="sidebar">
          <div className="logo">{ouvert.titre}<span>ERP Facturation</span></div>
          <nav>
            {ouvert.sections.map((s, i) => (
              <div key={s.titre ?? i} className="groupe">
                {s.titre && <div className="groupe-titre">{s.titre}</div>}
                {s.liens.map(([to, l]) => <NavLink key={to} to={to} end className={() => (actif(to) ? "active" : "")}>{l}</NavLink>)}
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
      )}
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
                <Route path="/parametrage/migration" element={<Reprise />} />
                <Route path="/parametrage/caisses" element={<ParamCaisses />} />
                <Route path="/caisse" element={<Caisses />} />
                <Route path="/caisse/journal" element={<JournalCaisse />} />
                <Route path="/caisse/transferts" element={<TransfertsTresorerie />} />
                <Route path="/caisse/clotures" element={<CloturesCaisse />} />
                <Route path="/reprise" element={<Navigate to="/parametrage/migration" replace />} />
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
