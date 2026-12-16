import { createContext, lazy, Suspense, useContext, useEffect, useRef, useState } from "react";
import { Link, Navigate, Route, Routes, useLocation, useNavigate } from "react-router-dom";
import { api } from "./api";
import SelectRecherche from "./components/SelectRecherche";
import { COULEUR_MENU_DEFAUT, useApparence } from "./apparence";
import ChoixLangue from "./components/ChoixLangue";
import Icone from "./components/Icone";
import NavigationSearch, { type NavigationItem } from "./components/NavigationSearch";
import { moduleDeRoute, styleDroits, type Droits, type DroitsModule } from "./droits";
import { invaliderListes, useListes } from "./ui";

// Écrans chargés à la demande : chaque module (et ses dépendances) n'est téléchargé qu'à sa première ouverture
const Attributs = lazy(() => import("./pages/StockReferentiels").then((m) => ({ default: m.Attributs })));
const Familles = lazy(() => import("./pages/StockReferentiels").then((m) => ({ default: m.Familles })));
const Utilisateurs = lazy(() => import("./pages/Utilisateurs").then((m) => ({ default: m.Utilisateurs })));
const Marges = lazy(() => import("./pages/Stock").then((m) => ({ default: m.Marges })));
const Mouvements = lazy(() => import("./pages/Stock").then((m) => ({ default: m.Mouvements })));
const Nomenclatures = lazy(() => import("./pages/Fabrication").then((m) => ({ default: m.Nomenclatures })));
const Assistant = lazy(() => import("./pages/Assistant"));
const BulleAssistant = lazy(() => import("./pages/Assistant").then((m) => ({ default: m.BulleAssistant })));
const Caisses = lazy(() => import("./pages/Caisse").then((m) => ({ default: m.Caisses })));
const Traites = lazy(() => import("./pages/Traites"));
const Sanctions = lazy(() => import("./pages/RhRetenues").then((m) => ({ default: m.Sanctions })));
const Contrats = lazy(() => import("./pages/Rh").then((m) => ({ default: m.Contrats })));
const Pointages = lazy(() => import("./pages/RhPresence").then((m) => ({ default: m.Pointages })));
const Pointeuses = lazy(() => import("./pages/RhPresence").then((m) => ({ default: m.Pointeuses })));
const Certificats = lazy(() => import("./pages/FacturesAchat").then((m) => ({ default: m.Certificats })));
const Login = lazy(() => import("./pages/Login"));
const Dashboard = lazy(() => import("./pages/Dashboard"));
const TierForm = lazy(() => import("./pages/Tiers").then((m) => ({ default: m.TierForm })));
const TiersList = lazy(() => import("./pages/Tiers").then((m) => ({ default: m.TiersList })));
const ArticlesList = lazy(() => import("./pages/Articles"));
const ArticleForm = lazy(() => import("./pages/Articles").then((m) => ({ default: m.ArticleForm })));
const Depots = lazy(() => import("./pages/StockReferentiels").then((m) => ({ default: m.Depots })));
const EtatStock = lazy(() => import("./pages/Stock").then((m) => ({ default: m.EtatStock })));
const Expirations = lazy(() => import("./pages/Stock").then((m) => ({ default: m.Expirations })));
const BonStockForm = lazy(() => import("./pages/BonsStock").then((m) => ({ default: m.BonStockForm })));
const BonStockView = lazy(() => import("./pages/BonsStock").then((m) => ({ default: m.BonStockView })));
const BonsStockList = lazy(() => import("./pages/BonsStock").then((m) => ({ default: m.BonsStockList })));
const PrintBonStock = lazy(() => import("./print/PrintBonStock"));
const Numerotation = lazy(() => import("./pages/Numerotation"));
const Reprise = lazy(() => import("./pages/Reprise"));
const DemandeTransfert = lazy(() => import("./pages/DemandesTransfert").then((m) => ({ default: m.DemandeTransfert })));
const DemandesTransfertList = lazy(() => import("./pages/DemandesTransfert").then((m) => ({ default: m.DemandesTransfertList })));
const BordereauForm = lazy(() => import("./pages/Bordereaux").then((m) => ({ default: m.BordereauForm })));
const BordereauxImpayes = lazy(() => import("./pages/Bordereaux").then((m) => ({ default: m.BordereauxImpayes })));
const BordereauxList = lazy(() => import("./pages/Bordereaux").then((m) => ({ default: m.BordereauxList })));
const PrintBordereau = lazy(() => import("./print/PrintBordereau"));
const PointDeVente = lazy(() => import("./pages/Pos"));
const RapportPos = lazy(() => import("./pages/Pos").then((m) => ({ default: m.RapportPos })));
const SessionsPos = lazy(() => import("./pages/Pos").then((m) => ({ default: m.SessionsPos })));
const TicketsPos = lazy(() => import("./pages/Pos").then((m) => ({ default: m.TicketsPos })));
const PrintEtiquettes = lazy(() => import("./print/PrintEtiquettes"));
const PrintTicket = lazy(() => import("./print/PrintTicket"));
const PrintRapportPos = lazy(() => import("./print/PrintTicket").then((m) => ({ default: m.PrintRapportPos })));
const ComptesBancaires = lazy(() => import("./pages/Banque").then((m) => ({ default: m.ComptesBancaires })));
const ReleveBanque = lazy(() => import("./pages/Banque").then((m) => ({ default: m.ReleveBanque })));
const ChargePostes = lazy(() => import("./pages/Fabrication").then((m) => ({ default: m.ChargePostes })));
const NomenclatureForm = lazy(() => import("./pages/Fabrication").then((m) => ({ default: m.NomenclatureForm })));
const NouvelOrdre = lazy(() => import("./pages/Fabrication").then((m) => ({ default: m.NouvelOrdre })));
const OrdreFabrication = lazy(() => import("./pages/Fabrication").then((m) => ({ default: m.OrdreFabrication })));
const OrdresFabrication = lazy(() => import("./pages/Fabrication").then((m) => ({ default: m.OrdresFabrication })));
const PostesTravail = lazy(() => import("./pages/Fabrication").then((m) => ({ default: m.PostesTravail })));
const RestaurationSalle = lazy(() => import("./pages/Restauration").then((m) => ({ default: m.RestaurationSalle })));
const RestaurationCommandes = lazy(() => import("./pages/Restauration").then((m) => ({ default: m.RestaurationCommandes })));
const RestaurationCommande = lazy(() => import("./pages/Restauration").then((m) => ({ default: m.RestaurationCommande })));
const RestaurationCarte = lazy(() => import("./pages/Restauration").then((m) => ({ default: m.RestaurationCarte })));
const RestaurationCuisine = lazy(() => import("./pages/Restauration").then((m) => ({ default: m.RestaurationCuisine })));
const RestaurationTraiteur = lazy(() => import("./pages/Restauration").then((m) => ({ default: m.RestaurationTraiteur })));
const RestaurationBesoins = lazy(() => import("./pages/Restauration").then((m) => ({ default: m.RestaurationBesoins })));
const BtpTableauDeBord = lazy(() => import("./pages/Btp").then((m) => ({ default: m.BtpTableauDeBord })));
const BtpChantiers = lazy(() => import("./pages/Btp").then((m) => ({ default: m.BtpChantiers })));
const BtpChantier = lazy(() => import("./pages/Btp").then((m) => ({ default: m.BtpChantier })));
const BtpPlanning = lazy(() => import("./pages/Btp").then((m) => ({ default: m.BtpPlanning })));
const BtpTerrain = lazy(() => import("./pages/Btp").then((m) => ({ default: m.BtpTerrain })));
const ComptaTableau = lazy(() => import("./pages/Comptabilite").then((m) => ({ default: m.ComptaTableau })));
const ComptaEcritures = lazy(() => import("./pages/Comptabilite").then((m) => ({ default: m.ComptaEcritures })));
const ComptaGrandLivre = lazy(() => import("./pages/Comptabilite").then((m) => ({ default: m.ComptaGrandLivre })));
const ComptaBalance = lazy(() => import("./pages/Comptabilite").then((m) => ({ default: m.ComptaBalance })));
const ComptaEtats = lazy(() => import("./pages/Comptabilite").then((m) => ({ default: m.ComptaEtats })));
const ComptaTva = lazy(() => import("./pages/Comptabilite").then((m) => ({ default: m.ComptaTva })));
const ComptaPlan = lazy(() => import("./pages/Comptabilite").then((m) => ({ default: m.ComptaPlan })));
const ComptaAuxiliaires = lazy(() => import("./pages/Comptabilite").then((m) => ({ default: m.ComptaAuxiliaires })));
const ComptaAffectations = lazy(() => import("./pages/Comptabilite").then((m) => ({ default: m.ComptaAffectations })));
const AnalytiqueTableauDeBord = lazy(() => import("./pages/Analytique").then((m) => ({ default: m.AnalytiqueTableauDeBord })));
const AnalytiqueConfiguration = lazy(() => import("./pages/Analytique").then((m) => ({ default: m.AnalytiqueConfiguration })));
const AnalytiqueJournal = lazy(() => import("./pages/Analytique").then((m) => ({ default: m.AnalytiqueJournal })));
const AnalytiqueBudgets = lazy(() => import("./pages/Analytique").then((m) => ({ default: m.AnalytiqueBudgets })));
const AnalytiqueRapports = lazy(() => import("./pages/Analytique").then((m) => ({ default: m.AnalytiqueRapports })));
const CloturesCaisse = lazy(() => import("./pages/Caisse").then((m) => ({ default: m.CloturesCaisse })));
const JournalCaisse = lazy(() => import("./pages/Caisse").then((m) => ({ default: m.JournalCaisse })));
const ParamCaisses = lazy(() => import("./pages/Caisse").then((m) => ({ default: m.ParamCaisses })));
const TransfertsTresorerie = lazy(() => import("./pages/Caisse").then((m) => ({ default: m.TransfertsTresorerie })));
const AnalyseCharges = lazy(() => import("./pages/Charges").then((m) => ({ default: m.AnalyseCharges })));
const ChargeForm = lazy(() => import("./pages/Charges").then((m) => ({ default: m.ChargeForm })));
const ChargesRecurrentes = lazy(() => import("./pages/Charges").then((m) => ({ default: m.ChargesRecurrentes })));
const EcheancierFournisseurs = lazy(() => import("./pages/Charges").then((m) => ({ default: m.EcheancierFournisseurs })));
const ReleveFournisseur = lazy(() => import("./pages/Charges").then((m) => ({ default: m.ReleveFournisseur })));
const ContratForm = lazy(() => import("./pages/Locations").then((m) => ({ default: m.ContratForm })));
const ContratView = lazy(() => import("./pages/Locations").then((m) => ({ default: m.ContratView })));
const ContratsList = lazy(() => import("./pages/Locations").then((m) => ({ default: m.ContratsList })));
const LocationsAFacturer = lazy(() => import("./pages/Locations").then((m) => ({ default: m.LocationsAFacturer })));
const MaterielChezClients = lazy(() => import("./pages/Locations").then((m) => ({ default: m.MaterielChezClients })));
const PrintContrat = lazy(() => import("./print/PrintContrat"));
const PrintContratCommercial = lazy(() => import("./print/PrintContratCommercial"));
const ContratCommercialForm = lazy(() => import("./pages/Contrats").then((m) => ({ default: m.ContratCommercialForm })));
const ContratCommercialView = lazy(() => import("./pages/Contrats").then((m) => ({ default: m.ContratCommercialView })));
const ContratsCommerciauxList = lazy(() => import("./pages/Contrats").then((m) => ({ default: m.ContratsCommerciauxList })));
const ContratsParametres = lazy(() => import("./pages/Contrats").then((m) => ({ default: m.ContratsParametres })));
const CommunicationJournal = lazy(() => import("./pages/Communication").then((m) => ({ default: m.CommunicationJournal })));
const CommunicationModeles = lazy(() => import("./pages/Communication").then((m) => ({ default: m.CommunicationModeles })));
const CommunicationRelances = lazy(() => import("./pages/Communication").then((m) => ({ default: m.CommunicationRelances })));
const InventaireSaisie = lazy(() => import("./pages/Inventaires").then((m) => ({ default: m.InventaireSaisie })));
const InventairesList = lazy(() => import("./pages/Inventaires").then((m) => ({ default: m.InventairesList })));
const CommandeForm = lazy(() => import("./pages/Achats").then((m) => ({ default: m.CommandeForm })));
const CommandeView = lazy(() => import("./pages/Achats").then((m) => ({ default: m.CommandeView })));
const CommandesList = lazy(() => import("./pages/Achats").then((m) => ({ default: m.CommandesList })));
const Proposition = lazy(() => import("./pages/Achats").then((m) => ({ default: m.Proposition })));
const ReceptionForm = lazy(() => import("./pages/Achats").then((m) => ({ default: m.ReceptionForm })));
const ReceptionView = lazy(() => import("./pages/Achats").then((m) => ({ default: m.ReceptionView })));
const ReceptionsList = lazy(() => import("./pages/Achats").then((m) => ({ default: m.ReceptionsList })));
const DocumentForm = lazy(() => import("./pages/Documents").then((m) => ({ default: m.DocumentForm })));
const DocumentView = lazy(() => import("./pages/Documents").then((m) => ({ default: m.DocumentView })));
const DocumentsList = lazy(() => import("./pages/Documents").then((m) => ({ default: m.DocumentsList })));
const EtatRetenues = lazy(() => import("./pages/Reglements").then((m) => ({ default: m.EtatRetenues })));
const ReglementPage = lazy(() => import("./pages/Reglements").then((m) => ({ default: m.ReglementPage })));
const ReglementsList = lazy(() => import("./pages/Reglements").then((m) => ({ default: m.ReglementsList })));
const Efactures = lazy(() => import("./pages/Efactures"));
const JoFotara = lazy(() => import("./pages/JoFotara"));
const Tej = lazy(() => import("./pages/Tej"));
const ParamGeneraux = lazy(() => import("./pages/Parametrage").then((m) => ({ default: m.ParamGeneraux })));
const ParamIndex = lazy(() => import("./pages/Parametrage").then((m) => ({ default: m.ParamIndex })));
const ParamModules = lazy(() => import("./pages/Parametrage").then((m) => ({ default: m.ParamModules })));
const ParamApparence = lazy(() => import("./pages/Parametrage").then((m) => ({ default: m.ParamApparence })));
const ParamSociete = lazy(() => import("./pages/Parametrage").then((m) => ({ default: m.ParamSociete })));
const ParamTraites = lazy(() => import("./pages/Parametrage").then((m) => ({ default: m.ParamTraites })));
const ParamTable = lazy(() => import("./pages/Parametrage").then((m) => ({ default: m.ParamTable })));
const PrintDocument = lazy(() => import("./print/PrintDocument"));
const PrintTraites = lazy(() => import("./print/PrintTraites"));
const PrintCertificat = lazy(() => import("./print/PrintCertificat"));
const PrintRh = lazy(() => import("./print/PrintRh"));
const PrintPaie = lazy(() => import("./print/PrintPaie"));
const EtatsPaie = lazy(() => import("./pages/RhPaie").then((m) => ({ default: m.EtatsPaie })));
const PaieMois = lazy(() => import("./pages/RhPaie").then((m) => ({ default: m.PaieMois })));
const ParametresPaiePage = lazy(() => import("./pages/RhPaie").then((m) => ({ default: m.ParametresPaiePage })));
const PretsSalaries = lazy(() => import("./pages/RhPaie").then((m) => ({ default: m.PretsSalaries })));
const SimulateurPaie = lazy(() => import("./pages/RhPaie").then((m) => ({ default: m.SimulateurPaie })));
const CessionsSalaire = lazy(() => import("./pages/RhRetenues").then((m) => ({ default: m.CessionsSalaire })));
const HeuresSup = lazy(() => import("./pages/RhRetenues").then((m) => ({ default: m.HeuresSup })));
const PrintSanction = lazy(() => import("./print/PrintSanction"));
const PrintBadges = lazy(() => import("./print/PrintBadges"));
const EspaceEmploye = lazy(() => import("./pages/EspaceEmploye"));
const DemandesEmployes = lazy(() => import("./pages/RhEspace").then((m) => ({ default: m.DemandesEmployes })));
const Employes = lazy(() => import("./pages/Rh").then((m) => ({ default: m.Employes })));
const FicheEmploye = lazy(() => import("./pages/Rh").then((m) => ({ default: m.FicheEmploye })));
const ParametresRh = lazy(() => import("./pages/Rh").then((m) => ({ default: m.ParametresRh })));
const TableauBordRh = lazy(() => import("./pages/Rh").then((m) => ({ default: m.TableauBordRh })));
const HorairesRh = lazy(() => import("./pages/RhPresence").then((m) => ({ default: m.HorairesRh })));
const PlanningRh = lazy(() => import("./pages/RhPresence").then((m) => ({ default: m.PlanningRh })));
const PresenceJour = lazy(() => import("./pages/RhPresence").then((m) => ({ default: m.PresenceJour })));
const PresenceMois = lazy(() => import("./pages/RhPresence").then((m) => ({ default: m.PresenceMois })));
const Conges = lazy(() => import("./pages/RhConges").then((m) => ({ default: m.Conges })));
const SoldesConges = lazy(() => import("./pages/RhConges").then((m) => ({ default: m.SoldesConges })));
const DeclarationRetenues = lazy(() => import("./pages/FacturesAchat").then((m) => ({ default: m.DeclarationRetenues })));
const DettesFournisseurs = lazy(() => import("./pages/FacturesAchat").then((m) => ({ default: m.DettesFournisseurs })));
const FactureAchatForm = lazy(() => import("./pages/FacturesAchat").then((m) => ({ default: m.FactureAchatForm })));
const FactureAchatView = lazy(() => import("./pages/FacturesAchat").then((m) => ({ default: m.FactureAchatView })));
const FacturesAchatList = lazy(() => import("./pages/FacturesAchat").then((m) => ({ default: m.FacturesAchatList })));
const PaiementForm = lazy(() => import("./pages/FacturesAchat").then((m) => ({ default: m.PaiementForm })));
const PaiementsList = lazy(() => import("./pages/FacturesAchat").then((m) => ({ default: m.PaiementsList })));
const ReceptionsAFacturer = lazy(() => import("./pages/FacturesAchat").then((m) => ({ default: m.ReceptionsAFacturer })));
const MotDePasseObligatoire = lazy(() => import("./pages/Login").then((m) => ({ default: m.MotDePasseObligatoire })));
const GmaoTableauDeBord = lazy(() => import("./pages/Gmao").then((m) => ({ default: m.GmaoTableauDeBord })));
const GmaoEquipements = lazy(() => import("./pages/Gmao").then((m) => ({ default: m.GmaoEquipements })));
const GmaoEquipement = lazy(() => import("./pages/Gmao").then((m) => ({ default: m.GmaoEquipement })));
const GmaoDemandes = lazy(() => import("./pages/Gmao").then((m) => ({ default: m.GmaoDemandes })));
const GmaoOrdres = lazy(() => import("./pages/Gmao").then((m) => ({ default: m.GmaoOrdres })));
const GmaoOrdre = lazy(() => import("./pages/Gmao").then((m) => ({ default: m.GmaoOrdre })));
const GmaoPlans = lazy(() => import("./pages/Gmao").then((m) => ({ default: m.GmaoPlans })));
const GmaoPlan = lazy(() => import("./pages/Gmao").then((m) => ({ default: m.GmaoPlan })));
const GmaoPlanning = lazy(() => import("./pages/Gmao").then((m) => ({ default: m.GmaoPlanning })));
const GmaoIndicateurs = lazy(() => import("./pages/Gmao").then((m) => ({ default: m.GmaoIndicateurs })));
const GmaoReferentiels = lazy(() => import("./pages/Gmao").then((m) => ({ default: m.GmaoReferentiels })));
const GmaoSupervision = lazy(() => import("./pages/GmaoSupervision").then((m) => ({ default: m.GmaoSupervision })));
const ImmoTableauDeBord = lazy(() => import("./pages/Immobilisations").then((m) => ({ default: m.ImmoTableauDeBord })));
const ImmoRegistre = lazy(() => import("./pages/Immobilisations").then((m) => ({ default: m.ImmoRegistre })));
const ImmoFiche = lazy(() => import("./pages/Immobilisations").then((m) => ({ default: m.ImmoFiche })));
const ImmoForm = lazy(() => import("./pages/Immobilisations").then((m) => ({ default: m.ImmoForm })));
const ImmoAchats = lazy(() => import("./pages/Immobilisations").then((m) => ({ default: m.ImmoAchats })));
const ImmoStock = lazy(() => import("./pages/Immobilisations").then((m) => ({ default: m.ImmoStock })));
const ImmoDotations = lazy(() => import("./pages/Immobilisations").then((m) => ({ default: m.ImmoDotations })));
const ImmoInventaires = lazy(() => import("./pages/Immobilisations").then((m) => ({ default: m.ImmoInventaires })));
const ImmoInventaire = lazy(() => import("./pages/Immobilisations").then((m) => ({ default: m.ImmoInventaire })));
const ImmoTableau = lazy(() => import("./pages/Immobilisations").then((m) => ({ default: m.ImmoTableau })));
const ImmoCategories = lazy(() => import("./pages/Immobilisations").then((m) => ({ default: m.ImmoCategories })));
const PrintEtiquettesImmo = lazy(() => import("./print/PrintEtiquettesImmo"));
const ParcTableauDeBord = lazy(() => import("./pages/Parc").then((m) => ({ default: m.ParcTableauDeBord })));
const ParcVehicules = lazy(() => import("./pages/Parc").then((m) => ({ default: m.ParcVehicules })));
const ParcVehicule = lazy(() => import("./pages/Parc").then((m) => ({ default: m.ParcVehicule })));
const ParcVehiculeForm = lazy(() => import("./pages/Parc").then((m) => ({ default: m.ParcVehiculeForm })));
const ParcCarburant = lazy(() => import("./pages/Parc").then((m) => ({ default: m.ParcCarburant })));
const ParcEcheances = lazy(() => import("./pages/Parc").then((m) => ({ default: m.ParcEcheances })));
const ParcSinistres = lazy(() => import("./pages/Parc").then((m) => ({ default: m.ParcSinistres })));
const ParcSinistre = lazy(() => import("./pages/Parc").then((m) => ({ default: m.ParcSinistre })));
const ParcDepenses = lazy(() => import("./pages/Parc").then((m) => ({ default: m.ParcDepenses })));
const ParcReservations = lazy(() => import("./pages/Parc").then((m) => ({ default: m.ParcReservations })));
const ParcConducteurs = lazy(() => import("./pages/Parc").then((m) => ({ default: m.ParcConducteurs })));
const ParcCouts = lazy(() => import("./pages/Parc").then((m) => ({ default: m.ParcCouts })));
const PrintOrdreTravail = lazy(() => import("./print/PrintOrdreTravail"));
const PrintOrdrePaiement = lazy(() => import("./print/PrintOrdrePaiement"));
const OrdresPaiement = lazy(() => import("./pages/OrdresPaiement"));

type Utilisateur = { login: string; nom: string; role: string; profil?: string | null; droits?: Droits; employeId?: number | null; motDePasseAChanger?: boolean };
/** Compte d'employé sans droit sur les modules : seul « Mon espace » est proposé. */
export const espaceSeul = (u: Utilisateur | null) => !!u?.employeId && u.role !== "Admin" && !Object.values(u.droits ?? {}).some((d: any) => d?.lire);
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

const MENU: ModuleMenu[] = [
  { id: "accueil", titre: "Tableau de bord", icone: "accueil", sections: [{ liens: [["/", "Tableau de bord"]] }] },
  { id: "espace", titre: "Mon espace", icone: "rh", sections: [{ liens: [["/espace", "Mon espace"]] }] },
  { id: "referentiel", titre: "Référentiel", icone: "referentiel", sections: [{ liens: [["/tiers", "Tous les tiers"], ["/tiers?type=client", "Clients"], ["/tiers?type=fournisseur", "Fournisseurs"], ["/tiers?type=prospect", "Prospects"]] }] },
  { id: "stock", titre: "Articles & stock", icone: "stock", sections: [
    { titre: "Articles", liens: [["/articles", "Articles & prestations"], ["/stock/etat", "État du stock"]] },
    { titre: "Bons", liens: [["/stock/bons/livraisons", "Bons de livraison"], ["/stock/bons/retours", "Retours clients"], ["/stock/demandes", "Demandes de transfert"], ["/stock/bons/transferts", "Bons de transfert"], ["/stock/bons/corrections", "Corrections de stock"]] },
    { titre: "Contrôle", liens: [["/stock/inventaires", "Inventaires"], ["/stock/mouvements", "Mouvements"], ["/stock/expirations", "Péremptions"]] },
    { titre: "Référentiels", liens: [["/stock/depots", "Dépôts & zones"], ["/stock/familles", "Familles d'articles"], ["/stock/attributs", "Attributs de variantes (taille, couleur…)"]] }] },
  { id: "fabrication", titre: "Production", icone: "fabrication", sections: [
    { titre: "Fabrication", liens: [["/fabrication/ordres", "Ordres de fabrication"], ["/fabrication/ordres/nouveau", "Nouvel ordre"], ["/fabrication/charge", "Charge des postes"]] },
    { titre: "Données techniques", liens: [["/fabrication/nomenclatures", "Nomenclatures"], ["/fabrication/postes", "Postes de travail"]] }] },
  { id: "rh", titre: "Ressources humaines", icone: "rh", sections: [
    { titre: "Personnel", liens: [["/rh", "Tableau de bord RH"], ["/rh/employes", "Employés"], ["/rh/contrats", "Contrats de travail"], ["/rh/demandes", "Demandes des employés"], ["/rh/sanctions", "Sanctions et mises à pied"]] },
    { titre: "Temps et présence", liens: [["/rh/presence/jour", "Présence journalière"], ["/rh/presence/mois", "Présence mensuelle et clôture"], ["/rh/presence/planning", "Planning"],
      ["/rh/presence/pointages", "Pointages"], ["/rh/heures-sup", "Heures supplémentaires"], ["/rh/presence/pointeuses", "Pointeuses"], ["/rh/presence/horaires", "Horaires, plannings types, fériés"]] },
    { titre: "Congés", liens: [["/rh/conges", "Congés et absences"], ["/rh/conges/soldes", "Soldes de congés"]] },
    { titre: "Paramètres", liens: [["/rh/parametres", "Fiche employeur et référentiels RH"]] }] },
  { id: "paie", titre: "Paie", icone: "paie", sections: [
    { titre: "Paie du mois", liens: [["/paie", "Bulletins du mois"], ["/paie/prets", "Avances et prêts"], ["/paie/cessions", "Cessions et saisies sur salaire"]] },
    { titre: "Déclarations", liens: [["/paie/etats", "États et déclarations"]] },
    { titre: "Outils et réglages", liens: [["/paie/simulateur", "Simulateur net ↔ brut"], ["/paie/parametres", "Taux, barème et rubriques"]] }] },
  { id: "achats", titre: "Achats", icone: "achats", sections: [
    { titre: "Approvisionnement", liens: [["/achats/proposition", "Réapprovisionnement"], ["/achats/demandes", "Demandes de prix"], ["/achats/commandes", "Bons de commande"], ["/achats/receptions", "Réceptions"], ["/achats/a-facturer", "Réceptions à facturer"]] },
    { titre: "Factures & charges", liens: [["/achats/factures", "Factures fournisseurs"], ["/achats/factures?avoirs=1", "Avoirs fournisseurs"], ["/achats/charges", "Charges récurrentes"], ["/achats/analyse-charges", "Analyse des charges"]] }] },
  { id: "ventes", titre: "Ventes", icone: "ventes", sections: [
    { liens: [["/documents/devis", "Devis"], ["/documents/commandes", "Bons de commande"], ["/documents/factures", "Factures"], ["/documents/avoirs", "Avoirs"]] },
    { titre: "Point de vente", liens: [["/pos", "Ouvrir le point de vente"], ["/pos/tickets", "Tickets de caisse"], ["/pos/sessions", "Sessions de caisse"], ["/pos/rapport", "Rapport journalier (Z)"]] },
    { titre: "Facture électronique", liens: [["/jofotara", "JoFotara (Jordanie)"], ["/efactures", "El Fatoora (TTN)"]] }] },
  { id: "restauration", titre: "Restauration, café et traiteur", icone: "restauration", sections: [
    { titre: "Service", liens: [["/restauration/salle", "Plan de salle"], ["/restauration/commandes", "Commandes restauration"], ["/restauration/cuisine", "Écran cuisine"]] },
    { titre: "Traiteur", liens: [["/restauration/traiteur", "Événements traiteur"], ["/restauration/besoins", "Besoins en ingrédients"]] },
    { titre: "Carte du restaurant", liens: [["/restauration/carte", "Carte et recettes"]] }] },
  { id: "btp", titre: "BTP et gestion de chantiers", icone: "btp", sections: [
    { titre: "Pilotage des chantiers", liens: [["/btp", "Tableau de bord BTP"], ["/btp/chantiers", "Chantiers"], ["/btp/chantiers/nouveau", "Nouveau chantier"]] },
    { titre: "Organisation et terrain", liens: [["/btp/planning", "Planning des chantiers"], ["/btp/terrain", "Suivi terrain"]] }] },
  { id: "gmao", titre: "Maintenance (GMAO)", icone: "maintenance", sections: [
    { titre: "Pilotage", liens: [["/gmao", "Tableau de bord maintenance"], ["/gmao/indicateurs", "Indicateurs (MTBF, MTTR, disponibilité)"], ["/gmao/planning", "Planning de maintenance"], ["/gmao/supervision", "Supervision des équipements connectés"]] },
    { titre: "Interventions", liens: [["/gmao/demandes", "Demandes d'intervention"], ["/gmao/ordres", "Ordres de travail"], ["/gmao/ordres/nouveau", "Nouvel ordre de travail"]] },
    { titre: "Patrimoine et préventif", liens: [["/gmao/equipements", "Équipements"], ["/gmao/plans", "Plans préventifs"], ["/gmao/referentiels", "Familles et codes de défaillance"]] }] },
  { id: "parc", titre: "Parc automobile", icone: "vehicule", sections: [
    { titre: "Véhicules", liens: [["/parc", "Vue d'ensemble"], ["/parc/vehicules", "Véhicules"], ["/parc/vehicules/nouveau", "Nouveau véhicule"], ["/parc/conducteurs", "Conducteurs et permis"]] },
    { titre: "Exploitation", liens: [["/parc/carburant", "Carburant"], ["/parc/echeances", "Échéances et assurances"], ["/parc/sinistres", "Sinistres"], ["/parc/depenses", "Dépenses"], ["/parc/reservations", "Réservations"]] },
    { titre: "Analyse", liens: [["/parc/couts", "Coût de possession"]] }] },
  { id: "immobilisations", titre: "Immobilisations", icone: "immobilisation", sections: [
    { titre: "Registre", liens: [["/immobilisations", "Vue d'ensemble"], ["/immobilisations/registre", "Registre des immobilisations"], ["/immobilisations/nouveau", "Nouvelle immobilisation"]] },
    { titre: "Acquisitions et amortissements", liens: [["/immobilisations/achats", "Achats à immobiliser"], ["/immobilisations/stock", "Immobiliser depuis le stock"], ["/immobilisations/dotations", "Dotations aux amortissements"], ["/immobilisations/tableau", "Tableau des immobilisations"]] },
    { titre: "Contrôle", liens: [["/immobilisations/inventaires", "Inventaire physique"], ["/immobilisations/categories", "Catégories et comptes"]] }] },
  { id: "contrats", titre: "Contrats", icone: "contrat", sections: [
    { liens: [["/contrats", "Contrats"], ["/contrats/nouveau", "Nouveau contrat"], ["/contrats?echeance=60", "Échéances à 60 jours"], ["/contrats/parametres", "Modèles et clauses"]] }] },
  { id: "communication", titre: "Communication", icone: "message", sections: [
    { liens: [["/communication", "Messages envoyés"], ["/communication/relances", "Relances de paiement"], ["/communication/modeles", "Modèles d'emails et de SMS"]] }] },
  { id: "location", titre: "Location", icone: "location", sections: [{ liens: [["/locations", "Contrats de location"], ["/stock/bons/location-sorties", "Bons de location"], ["/stock/bons/location-retours", "Retours de location"],
    ["/locations/a-facturer", "Locations à facturer"], ["/locations/chez-clients", "Matériel chez les clients"]] }] },
  { id: "tresorerie", titre: "Encaissement & décaissement", icone: "encaissements", sections: [
    { titre: "Encaissements clients", liens: [["/reglements", "Règlements"], ["/traites", "Traites"], ["/bordereaux/cheques", "Bordereaux de chèques"], ["/bordereaux/traites", "Bordereaux de traites"], ["/bordereaux/cheques/impayes", "Chèques impayés"], ["/bordereaux/traites/impayes", "Traites impayées"]] },
    { titre: "Décaissements fournisseurs", liens: [["/achats/paiements", "Paiements fournisseurs"], ["/achats/echeancier", "Échéancier fournisseurs"], ["/achats/releve", "Relevé fournisseur"], ["/achats/dettes", "Dettes fournisseurs"]] },
    { titre: "Ordres de paiement", liens: [["/tresorerie/ordres-paiement", "Ordres de paiement (avances, salaires, divers)"]] },
    { titre: "Caisse", liens: [["/caisse", "Caisses et soldes"], ["/caisse/sessions-pos", "Sessions POS à réceptionner"], ["/caisse/journal", "Journal de caisse"], ["/caisse/transferts", "Transferts caisse / banque"], ["/caisse/clotures", "Clôtures de caisse"]] },
    { titre: "Banque", liens: [["/banque", "Comptes bancaires et soldes"], ["/banque/releve", "Relevé bancaire"]] },
    { titre: "Retenues à la source", liens: [["/reglements/retenues", "Retenues subies (clients)"], ["/achats/certificats", "Certificats de retenue"], ["/achats/tej", "Dépôts TEJ"], ["/achats/declaration-retenues", "Déclaration des retenues"]] }] },
  { id: "comptabilite", titre: "Comptabilité générale", icone: "analytique", sections: [
    { titre: "Tenue des comptes", liens: [["/comptabilite", "Tableau de bord et comptabilisation"], ["/comptabilite/ecritures", "Écritures et journaux"], ["/comptabilite/grand-livre", "Grand livre et lettrage"], ["/comptabilite/auxiliaires", "Comptes auxiliaires clients et fournisseurs"]] },
    { titre: "États et déclarations", liens: [["/comptabilite/balance", "Balance générale"], ["/comptabilite/etats", "Bilan et état de résultat"], ["/comptabilite/tva", "Déclaration de taxe"]] },
    { titre: "Organisation", liens: [["/comptabilite/affectations", "Affectation des comptes (articles, familles, tiers)"], ["/comptabilite/plan", "Plan comptable, exercices, paramètres"]] }] },
  { id: "analytique", titre: "Comptabilité analytique", icone: "analytique", sections: [
    { titre: "Pilotage analytique", liens: [["/analytique", "Tableau de bord analytique"], ["/analytique/journal", "Journal analytique"], ["/analytique/budgets", "Budgets analytiques"], ["/analytique/rapports", "Résultats par centre"]] },
    { titre: "Organisation comptable", liens: [["/analytique/configuration", "Axes, centres et périodes"]] }] },
  { id: "analyse", titre: "Analyse", icone: "analyse", sections: [{ liens: [["/assistant", "Assistant IA"], ["/marges", "Marges"]] }] },
  { id: "admin", titre: "Administration", icone: "admin", sections: [
    { titre: "Paramétrage", liens: [["/parametrage", "Vue d'ensemble"], ["/parametrage/modules", "Modules"], ["/parametrage/societe", "Société"], ["/parametrage/apparence", "Apparence"], ["/parametrage/generaux", "Paramètres généraux"], ["/parametrage/numerotation", "Numérotation et codification"]] },
    { titre: "Utilisateurs", liens: [["/utilisateurs", "Utilisateurs et profils"]] }] },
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
  const apparence = useApparence();
  const couleur = apparence.couleurMenu && apparence.couleurMenu.toLowerCase() !== COULEUR_MENU_DEFAUT ? apparence.couleurMenu : null;
  const nav = useNavigate();
  const loc = useLocation();
  const peut = usePeut();
  const [modulePage, setModulePage] = useState<string | null>(null);
  const moduleCourant = modulePage ?? moduleDeRoute(loc.pathname);
  const [replie, setReplie] = useState(lireReplie);
  const [mobileOuvert, setMobileOuvert] = useState(false);
  const [recherche, setRecherche] = useState(false);
  const [choisi, setChoisi] = useState<string | null>(null);
  const [deconnexion, setDeconnexion] = useState(false);
  const [erreur, setErreur] = useState<string | null>(null);
  const navRef = useRef<HTMLElement>(null);
  const menuRef = useRef<HTMLButtonElement>(null);
  const masque = (to: string) => (to === "/espace" && !user?.employeId) || (to === "/" && espaceSeul(user))
    || (to === "/efactures" && listes && !listes.parametres.efactureActive)
    || (to === "/jofotara" && listes && !listes.parametres.joFotaraActive)
    || (to === "/achats/tej" && listes && !listes.parametres.tejActif)
    || (to.startsWith("/caisse") && listes && !listes.parametres.caisseActive)
    || (to === "/caisse/sessions-pos" && listes && !listes.parametres.posActive)
    || (to.startsWith("/pos") && listes && !listes.parametres.posActive)
    || (to.startsWith("/bordereaux/cheques") && listes && !listes.parametres.bordereauChequesActive)
    || (to.startsWith("/bordereaux/traites") && listes && !listes.parametres.bordereauTraitesActive)
    || (to.startsWith("/fabrication") && listes && !listes.parametres.fabricationActive)
    || (to.startsWith("/restauration") && listes && !listes.parametres.restaurationActive)
    || (to.startsWith("/btp") && listes && !listes.parametres.btpActive)
    || (to.startsWith("/gmao") && listes && !listes.parametres.gmaoActive)
    || (to.startsWith("/immobilisations") && listes && !listes.parametres.immoActive)
    || (to.startsWith("/parc") && listes && !listes.parametres.parcActive)
    || (to.startsWith("/analytique") && listes && !listes.parametres.analytiqueActive)
    || (to.startsWith("/comptabilite") && listes && !listes.parametres.comptabiliteActive)
    || (to.startsWith("/assistant") && listes && !listes.parametres.assistantActive)
    || (to.startsWith("/rh") && listes && !listes.parametres.rhActive)
    || (to.startsWith("/paie") && listes && !(listes.parametres.paieActive && listes.parametres.rhActive))
    || (to.startsWith("/contrats") && listes && !listes.parametres.contratsActive)
    || (to.startsWith("/communication") && listes && !listes.parametres.communicationActive)
    || ((to.startsWith("/locations") || to.startsWith("/stock/bons/location-")) && listes && !listes.parametres.locationActive);
  const visible = (to: string) => {
    const module = moduleDeRoute(to);
    return (!module || (peut(module, "lire") && (!to.endsWith("/nouveau") || peut(module, "creer")))) && !masque(to);
  };
  const modules = MENU.map((m) => ({ ...m, sections: m.sections.map((section) => ({ ...section, liens: section.liens.filter(([to]) => visible(to)) })).filter((section) => section.liens.length) })).filter((m) => m.sections.length);
  const entrees: NavigationItem[] = modules.flatMap((m) => m.sections.flatMap((section) => section.liens.map(([to, label]) => ({ to, label, module: m.titre, icon: m.icone }))));
  // Un seul lien actif, y compris les vues distinguées par ?type= ou ?avoirs=.
  const pageActive = entrees.map((item) => {
    const [path, query] = item.to.split("?");
    const matches = path === "/" ? loc.pathname === "/" : loc.pathname === path || loc.pathname.startsWith(path + "/");
    const required = new URLSearchParams(query);
    const current = new URLSearchParams(loc.search);
    const queryMatches = [...required].every(([key, value]) => current.get(key) === value);
    return { ...item, score: matches && queryMatches ? path.length * 100 + [...required].length : -1 };
  }).filter((item) => item.score >= 0).sort((a, b) => b.score - a.score)[0];
  const deRoute = moduleMenuDe(loc.pathname) ?? modules.find((m) => m.sections.some((section) => section.liens.some(([to]) => moduleDeRoute(to) === moduleCourant)))?.id;
  const ouvert = choisi ?? deRoute;
  const moduleActif = modules.find((m) => m.id === deRoute);
  const initiales = (user?.nom || user?.login || "U").trim().split(/\s+/).map((part) => part[0]).slice(0, 2).join("").toUpperCase();

  function basculer() {
    setReplie((value) => { try { localStorage.setItem("erp.menu.replie", value ? "0" : "1"); } catch { /* stockage indisponible */ } return !value; });
  }
  function ouvrirModule(m: ModuleMenu) {
    if (replie) {
      setReplie(false);
      try { localStorage.setItem("erp.menu.replie", "0"); } catch { /* stockage indisponible */ }
      setChoisi(m.id);
    } else setChoisi(ouvert === m.id ? "" : m.id);
  }
  async function quitter() {
    if (deconnexion) return;
    setDeconnexion(true); setErreur(null);
    try { await api.post("/auth/logout"); setUser(null); nav("/connexion"); }
    catch (error) { setErreur(error instanceof Error ? error.message : "La déconnexion a échoué. Réessayez."); }
    finally { setDeconnexion(false); }
  }
  useEffect(() => { setChoisi(null); setMobileOuvert(false); setRecherche(false); }, [loc.pathname, loc.search]);
  useEffect(() => {
    const shortcut = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "k") { event.preventDefault(); setMobileOuvert(false); setRecherche((open) => !open); }
    };
    window.addEventListener("keydown", shortcut);
    const desktop = window.matchMedia("(min-width: 1041px)");
    const resized = () => { if (desktop.matches) setMobileOuvert(false); };
    desktop.addEventListener("change", resized);
    return () => { window.removeEventListener("keydown", shortcut); desktop.removeEventListener("change", resized); };
  }, []);
  useEffect(() => {
    if (!mobileOuvert) return;
    const before = document.body.style.overflow;
    document.body.style.overflow = "hidden";
    const focusable = () => Array.from(navRef.current?.querySelectorAll<HTMLElement>('a[href], button:not([disabled]), select') ?? []).filter((el) => el.getClientRects().length > 0);
    const frame = requestAnimationFrame(() => focusable()[0]?.focus());
    const handle = (event: KeyboardEvent) => {
      if (event.key === "Escape") { event.preventDefault(); setMobileOuvert(false); }
      if (event.key === "Tab") {
        const elements = focusable(), first = elements[0], last = elements[elements.length - 1];
        if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last?.focus(); }
        else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first?.focus(); }
      }
    };
    document.addEventListener("keydown", handle);
    return () => { cancelAnimationFrame(frame); document.body.style.overflow = before; document.removeEventListener("keydown", handle); menuRef.current?.focus(); };
  }, [mobileOuvert]);

  // Thème « Bandeau » : modules en barre horizontale en haut, sous-menus du module actif à gauche (façon ERP classique)
  if (apparence.theme === "bandeau") {
    const actif = modules.find((m) => m.id === (choisi ?? deRoute)) ?? modules.find((m) => m.id === deRoute) ?? modules[0];
    const contenu = moduleCourant && !peut(moduleCourant, "lire")
      ? moduleCourant === "tableau-de-bord" ? espaceSeul(user) ? <Navigate to="/espace" replace /> : <section className="carte workspace-welcome"><h1><span>Bienvenue</span> <span data-no-i18n>{user?.nom}</span></h1><p>Choisissez un module dans la barre du haut pour commencer.</p></section>
      : <div className="alerte erreur" role="alert">Vous n'avez pas accès à ce module. Demandez à votre administrateur de l'ajouter à votre profil.</div>
      : children;
    return (
      <div className={`app bandeau-shell${mobileOuvert ? " nav-open" : ""}${replie ? " side-replie" : ""}`}>
        <a className="skip-link" href="#contenu-principal">Aller au contenu</a>
        <header className="bandeau-top" style={couleur ? { background: couleur } : undefined}>
          <button ref={menuRef} type="button" className="bandeau-burger" onClick={() => setMobileOuvert(!mobileOuvert)} aria-label="Ouvrir le menu" aria-expanded={mobileOuvert}><Icone nom="menu" /></button>
          <button type="button" className="bandeau-replier" onClick={basculer} aria-label={replie ? "Afficher le menu latéral" : "Masquer le menu latéral"}
            title={replie ? "Afficher le menu latéral" : "Masquer le menu latéral"} aria-expanded={!replie} aria-controls="navigation-principale"><Icone nom="menu" /></button>
          <Link to="/" className="bandeau-logo" title={apparence.nomApplication} data-no-i18n>
            {apparence.iconeBase64 ? <img src={apparence.iconeBase64} alt="" /> : <Icone nom="grille" />}
          </Link>
          <nav className="bandeau-modules" aria-label="Modules">
            {modules.map((m) => {
              const premier = m.sections[0].liens[0][0];
              const titre = m.id === "tresorerie" ? "Trésorerie" : m.titre;
              return <Link key={m.id} to={premier} title={titre} className={m.id === actif?.id ? "actif" : ""} aria-current={m.id === deRoute ? "page" : undefined}
                onClick={() => setChoisi(m.id)}><Icone nom={m.icone} /><span>{titre}</span></Link>;
            })}
          </nav>
          <div className="bandeau-actions">
            <button type="button" className="bandeau-icone" aria-label="Rechercher une page" title="Rechercher une page (Ctrl K)" onClick={() => setRecherche(true)}><Icone nom="recherche" /></button>
            <ChoixLangue />
            <span className="workspace-avatar" title={user?.nom || user?.login} data-no-i18n>{initiales}</span>
            <button type="button" className="bandeau-icone" aria-label="Déconnexion" title="Déconnexion" disabled={deconnexion} onClick={quitter}><Icone nom="sortie" /></button>
          </div>
        </header>
        {mobileOuvert && <button type="button" className="workspace-backdrop" tabIndex={-1} aria-label="Fermer le menu" onClick={() => setMobileOuvert(false)} />}
        <div className="bandeau-corps">
          <aside id="navigation-principale" ref={navRef} className="bandeau-side" aria-label="Menu du module">
            <button type="button" className="bandeau-masquer" onClick={basculer} title="Masquer le menu latéral"><Icone nom="replier" /><span>Masquer le menu</span></button>
            <button type="button" className="bandeau-recherche" onClick={() => setRecherche(true)}><Icone nom="recherche" /><span>Rechercher</span><kbd>Ctrl K</kbd></button>
            {mobileOuvert && <div className="bandeau-side-modules">{modules.map((m) => <button key={m.id} type="button" className={m.id === actif?.id ? "actif" : ""} onClick={() => setChoisi(m.id)}><Icone nom={m.icone} />{m.id === "tresorerie" ? "Trésorerie" : m.titre}</button>)}</div>}
            {actif && actif.sections.map((section, i) => (
              <div key={section.titre ?? i} className="bandeau-section">
                <div className="bandeau-section-titre"><Icone nom={actif.icone} /><span>{section.titre ?? (actif.id === "tresorerie" ? "Trésorerie" : actif.titre)}</span></div>
                {section.liens.map(([to, label]) => <Link key={to} to={to} onClick={() => setMobileOuvert(false)} className={pageActive?.to === to ? "active" : ""} aria-current={pageActive?.to === to ? "page" : undefined}>{label}</Link>)}
              </div>
            ))}
          </aside>
          <main id="contenu-principal" className="contenu bandeau-contenu" tabIndex={-1} inert={mobileOuvert}>
            <style>{styleDroits(user?.role === "Admin" ? undefined : user?.droits, moduleCourant)}</style>
            {erreur && <div className="alerte erreur" role="alert">{erreur}</div>}
            <ModulePageCtx.Provider value={setModulePage}>{contenu}</ModulePageCtx.Provider>
          </main>
        </div>
        {recherche && <NavigationSearch items={entrees} onClose={() => setRecherche(false)} />}
        <Suspense fallback={null}><BulleAssistant /></Suspense>
        <SelectRecherche />
      </div>
    );
  }

  return (
    <div className={`app workspace-shell${replie ? " is-collapsed" : ""}${mobileOuvert ? " nav-open" : ""}`}>
      <a className="skip-link" href="#contenu-principal">Aller au contenu</a>
      {mobileOuvert && <button type="button" className="workspace-backdrop" tabIndex={-1} aria-label="Fermer le menu" onClick={() => setMobileOuvert(false)} />}
      <aside id="navigation-principale" ref={navRef} className="workspace-nav" style={couleur ? { background: couleur } : undefined} role={mobileOuvert ? "dialog" : undefined} aria-modal={mobileOuvert || undefined} aria-label="Menu principal">
        <div className="workspace-brand">
          <span className="workspace-brand-mark" aria-hidden="true">{apparence.iconeDansMenu && apparence.iconeBase64 ? <img src={apparence.iconeBase64} alt="" /> : <Icone nom="grille" />}</span>
          <div className="workspace-brand-copy"><strong data-no-i18n>{apparence.nomApplication}</strong><span>{apparence.sousTitre || "Gestion d'entreprise"}</span></div>
          <button type="button" className="icon-button workspace-mobile-close" onClick={() => setMobileOuvert(false)} aria-label="Fermer le menu"><Icone nom="fermer" /></button>
        </div>
        <div className="workspace-nav-label">Espace de travail</div>
        <nav className="workspace-nav-scroll" aria-label="Navigation principale">
          {modules.map((m) => {
            const single = m.sections.length === 1 && m.sections[0].liens.length === 1;
            const selected = m.id === deRoute;
            const expanded = ouvert === m.id;
            return <div key={m.id} className={`workspace-nav-group${m.id === "admin" ? " workspace-nav-admin" : ""}`}>
              {single ? <Link to={m.sections[0].liens[0][0]} onClick={() => setMobileOuvert(false)} className={`workspace-module${selected ? " current" : ""}`} aria-label={m.titre} title={replie ? m.titre : undefined} aria-current={selected ? "page" : undefined}>
                <Icone nom={m.icone} /><span>{m.titre}</span>
              </Link> : <button type="button" className={`workspace-module${selected ? " current" : ""}${expanded ? " expanded" : ""}`} onClick={() => ouvrirModule(m)} aria-expanded={expanded && (!replie || mobileOuvert)} aria-controls={`module-${m.id}`} title={replie ? m.titre : undefined} aria-label={m.titre}>
                <Icone nom={m.icone} /><span>{m.id === "tresorerie" ? "Trésorerie" : m.titre}</span><span className="workspace-chevron"><Icone nom="chevron" /></span>
              </button>}
              {!single && expanded && (!replie || mobileOuvert) && <div id={`module-${m.id}`} className="workspace-subnav">
                {m.sections.map((section, index) => <div key={section.titre ?? index}>
                  {section.titre && <div className="workspace-section-label">{section.titre}</div>}
                  {section.liens.map(([to, label]) => <Link key={to} to={to} onClick={() => setMobileOuvert(false)} className={pageActive?.to === to ? "active" : ""} aria-current={pageActive?.to === to ? "page" : undefined}>{label}</Link>)}
                </div>)}
              </div>}
            </div>;
          })}
        </nav>
        <div className="workspace-nav-footer">
          <div className="workspace-account"><span className="workspace-avatar" data-no-i18n aria-hidden="true">{initiales}</span><div className="workspace-account-copy"><strong data-no-i18n>{user?.nom || user?.login}</strong><small>{user?.profil || (user?.role === "Admin" ? "Administrateur" : user?.role)}</small></div><button type="button" className="icon-button workspace-logout" aria-label="Déconnexion" title="Déconnexion" disabled={deconnexion} onClick={quitter}><Icone nom="sortie" /></button></div>
          <button type="button" className="workspace-collapse" title={replie ? "Développer le menu" : "Réduire le menu"} aria-label={replie ? "Développer le menu" : "Réduire le menu"} onClick={basculer}><Icone nom="replier" /><span>Réduire le menu</span></button>
        </div>
      </aside>
      <div className="workspace-main" inert={mobileOuvert}>
        <header className="workspace-topbar">
          <button ref={menuRef} type="button" className="icon-button workspace-mobile-menu" onClick={() => setMobileOuvert(true)} aria-label="Ouvrir le menu" aria-controls="navigation-principale" aria-expanded={mobileOuvert}><Icone nom="menu" /></button>
          <div className="workspace-context"><span data-no-i18n>{apparence.societe?.raisonSociale || apparence.nomApplication}</span><div className="workspace-breadcrumb"><span>{moduleActif?.titre || "Espace de travail"}</span>{pageActive && pageActive.label !== moduleActif?.titre && <><Icone nom="chevron" /><span>{pageActive.label}</span></>}</div></div>
          <div className="workspace-top-actions"><button type="button" className="workspace-search-trigger" aria-label="Rechercher une page" title="Rechercher une page" onClick={() => setRecherche(true)}><Icone nom="recherche" /><span>Rechercher une page…</span><kbd>Ctrl K</kbd></button><ChoixLangue /><span className="workspace-avatar workspace-top-avatar" title={user?.nom || user?.login} data-no-i18n aria-label={user?.nom || user?.login}>{initiales}</span></div>
        </header>
        <style>{styleDroits(user?.role === "Admin" ? undefined : user?.droits, moduleCourant)}</style>
        <main id="contenu-principal" className="contenu workspace-content" tabIndex={-1}>
          {erreur && <div className="alerte erreur" role="alert">{erreur}</div>}
          <ModulePageCtx.Provider value={setModulePage}>
            {moduleCourant && !peut(moduleCourant, "lire")
              ? moduleCourant === "tableau-de-bord" ? espaceSeul(user) ? <Navigate to="/espace" replace /> : <section className="carte workspace-welcome"><span className="workspace-welcome-icon"><Icone nom="grille" /></span><h1><span>Bienvenue</span> <span data-no-i18n>{user?.nom}</span></h1><p>Choisissez un module dans le menu pour commencer.</p><button className="btn primaire" onClick={() => setRecherche(true)}><Icone nom="recherche" />Rechercher une page</button></section>
              : <div className="alerte erreur" role="alert">Vous n'avez pas accès à ce module. Demandez à votre administrateur de l'ajouter à votre profil.</div>
              : children}
          </ModulePageCtx.Provider>
        </main>
      </div>
      {recherche && <NavigationSearch items={entrees} onClose={() => setRecherche(false)} />}
      <Suspense fallback={null}><BulleAssistant /></Suspense>
      <SelectRecherche />
    </div>
  );
}

export default function App() {
  const [user, setUserBrut] = useState<Utilisateur | null>(null);
  // Changement d'utilisateur : les listes (dépôts affectés, caisses…) sont rechargées pour lui
  const setUser = (u: Utilisateur | null) => { invaliderListes(); setUserBrut(u); };
  const [pret, setPret] = useState(false);
  const loc = useLocation();
  useApparence();   // titre de l'onglet et icône dès le chargement

  useEffect(() => {
    api.get<Utilisateur>("/auth/moi").then(setUser).catch(() => setUser(null)).finally(() => setPret(true));
  }, []);

  if (!pret) return <div className="app-loading" role="status"><span className="app-loading-mark"><Icone nom="grille" /></span><span className="app-spinner" aria-hidden="true" /><span>Chargement de votre espace…</span></div>;
  if (!user && loc.pathname !== "/connexion") return <AuthCtx.Provider value={{ user, setUser }}><Navigate to="/connexion" replace /></AuthCtx.Provider>;
  // Mot de passe initial ou temporaire : rien d'autre n'est accessible avant de l'avoir changé
  if (user?.motDePasseAChanger) return <AuthCtx.Provider value={{ user, setUser }}><Suspense fallback={<div className="chargement-ecran" aria-busy="true">Chargement…</div>}><MotDePasseObligatoire /></Suspense></AuthCtx.Provider>;

  return (
    <AuthCtx.Provider value={{ user, setUser }}>
      <Suspense fallback={<div className="chargement-ecran" aria-busy="true">Chargement…</div>}>
      <Routes>
        <Route path="/connexion" element={<Login />} />
        <Route path="/impression/document/:id" element={<PrintDocument />} />
        <Route path="/impression/traites" element={<PrintTraites />} />
        <Route path="/impression/bon-stock/:id" element={<PrintBonStock />} />
        <Route path="/impression/contrat-location/:id" element={<PrintContrat />} />
        <Route path="/impression/contrat/:id" element={<PrintContratCommercial />} />
        <Route path="/impression/certificat/:id" element={<PrintCertificat />} />
        <Route path="/impression/rh/bulletin/:id" element={<PrintPaie />} />
        <Route path="/impression/espace/bulletin/:id" element={<PrintPaie />} />
        <Route path="/impression/badges" element={<PrintBadges />} />
        <Route path="/impression/rh/retenue/:id" element={<PrintPaie />} />
        <Route path="/impression/rh/sanction/:id" element={<PrintSanction />} />
        <Route path="/impression/gmao/ordre/:id" element={<PrintOrdreTravail />} />
        <Route path="/impression/ordre-paiement/:id" element={<PrintOrdrePaiement />} />
        <Route path="/impression/immobilisations/etiquettes" element={<PrintEtiquettesImmo />} />
        <Route path="/impression/rh/:type/:id" element={<PrintRh />} />
        <Route path="/impression/etiquettes" element={<PrintEtiquettes />} />
        <Route path="/impression/bordereau/:id" element={<PrintBordereau />} />
        <Route path="/impression/ticket/:id" element={<PrintTicket />} />
        <Route path="/impression/rapport-pos" element={<PrintRapportPos />} />
        <Route path="/pos" element={<PointDeVente />} />
        <Route
          path="*"
          element={
            <Layout>
              <Suspense fallback={<div className="chargement-page" aria-busy="true">Chargement…</div>}>
              <Routes>
                <Route path="/" element={espaceSeul(user) ? <Navigate to="/espace" replace /> : <Dashboard />} />
                <Route path="/espace" element={<EspaceEmploye />} />
                <Route path="/rh/demandes" element={<DemandesEmployes />} />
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
                <Route path="/restauration" element={<Navigate to="/restauration/salle" replace />} />
                <Route path="/restauration/salle" element={<RestaurationSalle />} />
                <Route path="/restauration/commandes" element={<RestaurationCommandes />} />
                <Route path="/restauration/commandes/nouveau" element={<RestaurationCommande />} />
                <Route path="/restauration/commandes/:id" element={<RestaurationCommande />} />
                <Route path="/restauration/carte" element={<RestaurationCarte />} />
                <Route path="/restauration/cuisine" element={<RestaurationCuisine />} />
                <Route path="/restauration/traiteur" element={<RestaurationTraiteur />} />
                <Route path="/restauration/besoins" element={<RestaurationBesoins />} />
                <Route path="/btp" element={<BtpTableauDeBord />} />
                <Route path="/btp/chantiers" element={<BtpChantiers />} />
                <Route path="/btp/chantiers/nouveau" element={<BtpChantier />} />
                <Route path="/btp/chantiers/:id" element={<BtpChantier />} />
                <Route path="/btp/planning" element={<BtpPlanning />} />
                <Route path="/btp/terrain" element={<BtpTerrain />} />
                <Route path="/gmao" element={<GmaoTableauDeBord />} />
                <Route path="/gmao/equipements" element={<GmaoEquipements />} />
                <Route path="/gmao/equipements/nouveau" element={<GmaoEquipement />} />
                <Route path="/gmao/equipements/:id" element={<GmaoEquipement />} />
                <Route path="/gmao/demandes" element={<GmaoDemandes />} />
                <Route path="/gmao/ordres" element={<GmaoOrdres />} />
                <Route path="/gmao/ordres/nouveau" element={<GmaoOrdre />} />
                <Route path="/gmao/ordres/:id" element={<GmaoOrdre />} />
                <Route path="/gmao/plans" element={<GmaoPlans />} />
                <Route path="/gmao/plans/nouveau" element={<GmaoPlan />} />
                <Route path="/gmao/plans/:id" element={<GmaoPlan />} />
                <Route path="/gmao/planning" element={<GmaoPlanning />} />
                <Route path="/gmao/indicateurs" element={<GmaoIndicateurs />} />
                <Route path="/gmao/referentiels" element={<GmaoReferentiels />} />
                <Route path="/gmao/supervision" element={<GmaoSupervision />} />
                <Route path="/parc" element={<ParcTableauDeBord />} />
                <Route path="/parc/vehicules" element={<ParcVehicules />} />
                <Route path="/parc/vehicules/nouveau" element={<ParcVehiculeForm />} />
                <Route path="/parc/vehicules/:id" element={<ParcVehicule />} />
                <Route path="/parc/vehicules/:id/modifier" element={<ParcVehiculeForm />} />
                <Route path="/parc/carburant" element={<ParcCarburant />} />
                <Route path="/parc/echeances" element={<ParcEcheances />} />
                <Route path="/parc/sinistres" element={<ParcSinistres />} />
                <Route path="/parc/sinistres/nouveau" element={<ParcSinistre />} />
                <Route path="/parc/sinistres/:id" element={<ParcSinistre />} />
                <Route path="/parc/depenses" element={<ParcDepenses />} />
                <Route path="/parc/reservations" element={<ParcReservations />} />
                <Route path="/parc/conducteurs" element={<ParcConducteurs />} />
                <Route path="/parc/couts" element={<ParcCouts />} />
                <Route path="/immobilisations" element={<ImmoTableauDeBord />} />
                <Route path="/immobilisations/registre" element={<ImmoRegistre />} />
                <Route path="/immobilisations/nouveau" element={<ImmoForm />} />
                <Route path="/immobilisations/achats" element={<ImmoAchats />} />
                <Route path="/immobilisations/stock" element={<ImmoStock />} />
                <Route path="/immobilisations/dotations" element={<ImmoDotations />} />
                <Route path="/immobilisations/inventaires" element={<ImmoInventaires />} />
                <Route path="/immobilisations/inventaires/:id" element={<ImmoInventaire />} />
                <Route path="/immobilisations/tableau" element={<ImmoTableau />} />
                <Route path="/immobilisations/categories" element={<ImmoCategories />} />
                <Route path="/immobilisations/:id" element={<ImmoFiche />} />
                <Route path="/immobilisations/:id/modifier" element={<ImmoForm />} />
                <Route path="/assistant" element={<Assistant />} />
                <Route path="/comptabilite" element={<ComptaTableau />} />
                <Route path="/comptabilite/ecritures" element={<ComptaEcritures />} />
                <Route path="/comptabilite/grand-livre" element={<ComptaGrandLivre />} />
                <Route path="/comptabilite/balance" element={<ComptaBalance />} />
                <Route path="/comptabilite/etats" element={<ComptaEtats />} />
                <Route path="/comptabilite/tva" element={<ComptaTva />} />
                <Route path="/comptabilite/plan" element={<ComptaPlan />} />
                <Route path="/comptabilite/auxiliaires" element={<ComptaAuxiliaires />} />
                <Route path="/comptabilite/affectations" element={<ComptaAffectations />} />
                <Route path="/analytique" element={<AnalytiqueTableauDeBord />} />
                <Route path="/analytique/configuration" element={<AnalytiqueConfiguration />} />
                <Route path="/analytique/journal" element={<AnalytiqueJournal />} />
                <Route path="/analytique/budgets" element={<AnalytiqueBudgets />} />
                <Route path="/analytique/rapports" element={<AnalytiqueRapports />} />
                <Route path="/communication" element={<CommunicationJournal />} />
                <Route path="/communication/relances" element={<CommunicationRelances />} />
                <Route path="/communication/modeles" element={<CommunicationModeles />} />
                <Route path="/contrats" element={<ContratsCommerciauxList />} />
                <Route path="/contrats/nouveau" element={<ContratCommercialForm />} />
                <Route path="/contrats/parametres" element={<ContratsParametres />} />
                <Route path="/contrats/:id/modifier" element={<ContratCommercialForm />} />
                <Route path="/contrats/:id" element={<ContratCommercialView />} />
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
                <Route path="/achats/demandes" element={<CommandesList demandes />} />
                <Route path="/achats/demandes/nouveau" element={<CommandeForm demandes />} />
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
                <Route path="/reglements/nouveau" element={<ReglementPage />} />
                <Route path="/reglements/retenues" element={<EtatRetenues />} />
                <Route path="/reglements/:id" element={<ReglementPage />} />
                <Route path="/traites" element={<Traites />} />
                <Route path="/efactures" element={<Efactures />} />
                <Route path="/jofotara" element={<JoFotara />} />
                <Route path="/parametrage" element={<ParamIndex />} />
                <Route path="/parametrage/societe" element={<ParamSociete />} />
                <Route path="/parametrage/apparence" element={<ParamApparence />} />
                <Route path="/parametrage/traites" element={<ParamTraites />} />
                <Route path="/parametrage/generaux" element={<ParamGeneraux />} />
                <Route path="/parametrage/numerotation" element={<Numerotation />} />
                <Route path="/parametrage/migration" element={<Reprise />} />
                <Route path="/parametrage/caisses" element={<ParamCaisses />} />
                <Route path="/parametrage/modules" element={<ParamModules />} />
                <Route path="/stock/demandes" element={<DemandesTransfertList />} />
                <Route path="/stock/demandes/:id" element={<DemandeTransfert />} />
                <Route path="/bordereaux/:slug" element={<BordereauxList />} />
                <Route path="/bordereaux/:slug/nouveau" element={<BordereauForm />} />
                <Route path="/bordereaux/:slug/impayes" element={<BordereauxImpayes />} />
                <Route path="/pos/tickets" element={<TicketsPos />} />
                <Route path="/pos/rapport" element={<RapportPos />} />
                <Route path="/pos/sessions" element={<SessionsPos />} />
                <Route path="/caisse/sessions-pos" element={<Navigate to="/pos/sessions?vue=a-recevoir" replace />} />
                <Route path="/caisse" element={<Caisses />} />
                <Route path="/tresorerie/ordres-paiement" element={<OrdresPaiement />} />
                <Route path="/banque" element={<ComptesBancaires />} />
                <Route path="/fabrication/ordres" element={<OrdresFabrication />} />
                <Route path="/fabrication/ordres/nouveau" element={<NouvelOrdre />} />
                <Route path="/fabrication/ordres/:id" element={<OrdreFabrication />} />
                <Route path="/fabrication/nomenclatures" element={<Nomenclatures />} />
                <Route path="/fabrication/nomenclatures/nouveau" element={<NomenclatureForm key="nouveau" />} />
                <Route path="/fabrication/nomenclatures/:id" element={<NomenclatureForm />} />
                <Route path="/fabrication/postes" element={<PostesTravail />} />
                <Route path="/fabrication/charge" element={<ChargePostes />} />
                <Route path="/rh" element={<TableauBordRh />} />
                <Route path="/rh/employes" element={<Employes />} />
                <Route path="/rh/employes/nouveau" element={<FicheEmploye key="nouveau" />} />
                <Route path="/rh/employes/:id" element={<FicheEmploye />} />
                <Route path="/rh/contrats" element={<Contrats />} />
                <Route path="/rh/sanctions" element={<Sanctions />} />
                <Route path="/rh/heures-sup" element={<HeuresSup />} />
                <Route path="/rh/parametres" element={<ParametresRh />} />
                <Route path="/rh/presence/jour" element={<PresenceJour />} />
                <Route path="/rh/presence/mois" element={<PresenceMois />} />
                <Route path="/rh/presence/planning" element={<PlanningRh />} />
                <Route path="/rh/presence/pointages" element={<Pointages />} />
                <Route path="/rh/presence/pointeuses" element={<Pointeuses />} />
                <Route path="/rh/presence/horaires" element={<HorairesRh />} />
                <Route path="/rh/conges" element={<Conges />} />
                <Route path="/rh/conges/soldes" element={<SoldesConges />} />
                <Route path="/paie" element={<PaieMois />} />
                <Route path="/paie/etats" element={<EtatsPaie />} />
                <Route path="/paie/prets" element={<PretsSalaries />} />
                <Route path="/paie/cessions" element={<CessionsSalaire />} />
                <Route path="/paie/simulateur" element={<SimulateurPaie />} />
                <Route path="/paie/parametres" element={<ParametresPaiePage />} />
                <Route path="/rh/paie/*" element={<Navigate to="/paie" replace />} />
                <Route path="/banque/releve" element={<ReleveBanque />} />
                <Route path="/caisse/journal" element={<JournalCaisse />} />
                <Route path="/caisse/transferts" element={<TransfertsTresorerie />} />
                <Route path="/caisse/clotures" element={<CloturesCaisse />} />
                <Route path="/reprise" element={<Navigate to="/parametrage/migration" replace />} />
                <Route path="/parametrage/:table" element={<ParamTable />} />
                <Route path="*" element={<Navigate to="/" />} />
              </Routes>
              </Suspense>
            </Layout>
          }
        />
      </Routes>
      </Suspense>
    </AuthCtx.Provider>
  );
}
