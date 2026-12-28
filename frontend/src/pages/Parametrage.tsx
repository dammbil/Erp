import { ReglagesCommunication } from "./Communication";
import { useEffect, useState } from "react";
import SelectGouvernorat from "../components/SelectGouvernorat";
import { AssistantReglages } from "./Assistant";
import { Link, useParams } from "react-router-dom";
import { api } from "../api";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, action, bind, invaliderListes, useListes, useLoad } from "../ui";
import { date, today } from "../format";
import CodeAuto from "../components/CodeAuto";
import CompteSelect, { type NatureCompte } from "../components/CompteSelect";
import { usePeut } from "../App";
import Icone from "../components/Icone";
import TierPicker from "../components/TierPicker";
import { PageConnexion } from "./Login";
import { ChampTraite, GABARIT_LCN, TRAITE_EXEMPLE, gabarit, serialiser } from "../print/traiteGabarit";
import { TraiteLcn } from "../print/PrintTraites";
import { Apparence, COULEUR_MENU_DEFAUT, apercuApparence, apercuEnCours, rafraichirApparence, titreOnglet } from "../apparence";

/** Largeurs de rouleau thermique proposées pour le reçu de caisse (mm). */
const LARGEURS_TICKET = [48, 57, 58, 72, 76, 80, 104, 112];

type Champ = { k: string; l: string; t?: "text" | "num" | "bool" | "date" | "select" | "compte"; opts?: [string, string][]; ref?: string; refLabel?: string; natures?: NatureCompte[]; defaut?: string };
type Table = { titre: string; url: string; champs: Champ[]; aide?: string; groupe: string; seq?: string };

const TABLES: Record<string, Table> = {
  tva: { groupe: "Fiscalité", seq: "TVA", titre: "Taux de taxe sur les ventes (GST)", url: "/param/tva",
    aide: "Jordanie : taxe générale sur les ventes 16 % (taux général), taux réduits ; JoFotara accepte 0, 1, 2, 3, 4, 5, 7, 8, 10 et 16 %. Catégorie : S taxable, Z exonéré, O taux zéro (export, zones franches).",
    champs: [
    { k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "taux", l: "Taux %", t: "num" },
    { k: "categorieTaxe", l: "Catégorie JoFotara", t: "select", opts: [["S", "S — taxable"], ["Z", "Z — exonéré"], ["O", "O — taux zéro"]] },
    { k: "parDefaut", l: "Par défaut", t: "bool" },
    { k: "compteCollectee", l: "Compte taxe collectée", t: "compte", natures: ["Passif", "Actif"], defaut: "paramètres comptables" },
    { k: "compteDeductible", l: "Compte taxe déductible", t: "compte", natures: ["Actif", "Passif"], defaut: "paramètres comptables" }, { k: "actif", l: "Actif", t: "bool" }] },
  retenues: { groupe: "Fiscalité", seq: "RAS", titre: "Retenues à la source", url: "/param/retenues",
    aide: "Jordanie (loi 34/2014, art. 12) : retenue de 5 % sur commissions et services, 10 % sur les paiements aux non-résidents, versée à l'ISTD dans les 30 jours. Le seuil s'apprécie sur le TTC de la facture ou sur le total du paiement (0 = toujours). Le code TEJ ne concerne que la Tunisie.",
    champs: [{ k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "taux", l: "Taux %", t: "num" }, { k: "seuil", l: "Seuil TTC", t: "num" },
      { k: "base", l: "Base", t: "select", opts: [["TTC", "TTC"], ["HT", "HT"], ["TVA", "Montant de TVA"]] }, { k: "codeTej", l: "Code opération TEJ" },
      { k: "compteRetenueSubie", l: "Compte retenue subie (clients)", t: "compte", natures: ["Actif", "Passif"], defaut: "paramètres comptables" },
      { k: "compteRetenueOperee", l: "Compte retenue opérée (fournisseurs)", t: "compte", natures: ["Passif", "Actif"], defaut: "paramètres comptables" }, { k: "actif", l: "Actif", t: "bool" }] },
  "regimes-fiscaux": { groupe: "Fiscalité", seq: "RFI", titre: "Régimes fiscaux", url: "/param/regimes-fiscaux", champs: [
    { k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "exonereTva", l: "Exonéré / taux zéro de taxe sur les ventes", t: "bool" },
    { k: "exonereTimbre", l: "Exonéré du timbre", t: "bool" }, { k: "mentionFacture", l: "Mention sur facture" }, { k: "actif", l: "Actif", t: "bool" }] },
  "modes-paiement": { groupe: "Paiement", seq: "MPA", titre: "Modes de paiement", url: "/param/modes-paiement", champs: [
    { k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "genereTraite", l: "Génère des traites", t: "bool" },
    { k: "nbEcheances", l: "Nb échéances", t: "num" }, { k: "intervalleJours", l: "Intervalle (j)", t: "num" },
    { k: "necessiteReference", l: "Référence obligatoire", t: "bool" }, { k: "especes", l: "Espèces (caisse)", t: "bool" }, { k: "cheque", l: "Chèque (bordereau)", t: "bool" }, { k: "codeTeif", l: "Code TEIF" },
    { k: "compteComptable", l: "Compte de trésorerie", t: "compte", natures: ["Actif", "Passif"], defaut: "banque, caisse ou valeurs à l'encaissement" }, { k: "actif", l: "Actif", t: "bool" }] },
  "comptes-banque": { groupe: "Paiement", titre: "Comptes bancaires de la société", url: "/param/comptes-banque",
    aide: "Comptes de la société : versements d'espèces, retraits alimentant une caisse, remises de chèques et de traites. Le solde initial est le solde du compte à la date d'ouverture (report du relevé de la banque) ; les écritures se consultent dans Encaissement & décaissement › Comptes bancaires.", champs: [
    { k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "banqueId", l: "Banque", t: "select", ref: "banques", refLabel: "nom" },
    { k: "agence", l: "Agence" }, { k: "rib", l: "N° de compte" }, { k: "iban", l: "IBAN (JO, 30 caractères)" },
    { k: "soldeOuverture", l: "Solde initial", t: "num" }, { k: "dateOuverture", l: "Date du solde initial", t: "date" },
    { k: "decouvert", l: "Découvert autorisé", t: "num" },
    { k: "compteComptable", l: "Compte comptable", t: "compte", natures: ["Actif", "Passif"], defaut: "compte du mode de paiement ou banque des paramètres comptables" }, { k: "actif", l: "Actif", t: "bool" }] },
  "conditions-paiement": { groupe: "Paiement", seq: "CPA", titre: "Conditions de paiement", url: "/param/conditions-paiement", champs: [
    { k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "jours", l: "Jours", t: "num" }, { k: "finDeMois", l: "Fin de mois", t: "bool" }, { k: "actif", l: "Actif", t: "bool" }] },
  banques: { groupe: "Paiement", titre: "Banques", url: "/param/banques", aide: "Jordanie : le code correspond aux 4 lettres de la banque dans l'IBAN (JOkk ARAB …) ; la fiche tiers retrouve la banque depuis l'IBAN.", champs: [
    { k: "code", l: "Code IBAN" }, { k: "nom", l: "Nom" }, { k: "sigle", l: "Sigle" }, { k: "bic", l: "BIC" }, { k: "actif", l: "Actif", t: "bool" }] },
  "regles-remise": { groupe: "Ventes", titre: "Règles de remise", url: "/param/regles-remise",
    aide: "Appliquées automatiquement à la saisie des lignes. Non cumulable : la plus forte des remises l'emporte. Cumulable : appliquée en cascade après la remise client.",
    champs: [{ k: "libelle", l: "Libellé" }, { k: "cible", l: "Cible", t: "select", opts: [["Tous", "Tous"], ["Tier", "Un client"], ["Famille", "Une famille"], ["Article", "Un article"]] },
      { k: "tierId", l: "Client (id)", t: "num" }, { k: "familleId", l: "Famille", t: "select", ref: "familles" }, { k: "articleId", l: "Article (id)", t: "num" },
      { k: "quantiteMin", l: "Qté min.", t: "num" }, { k: "taux", l: "Remise %", t: "num" }, { k: "dateDebut", l: "Du", t: "date" }, { k: "dateFin", l: "Au", t: "date" },
      { k: "cumulable", l: "Cumulable", t: "bool" }, { k: "priorite", l: "Priorité", t: "num" }, { k: "actif", l: "Actif", t: "bool" }] },
  unites: { groupe: "Ventes", seq: "UNI", titre: "Unités", url: "/param/unites", champs: [
    { k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "codeTeif", l: "Code unité TEIF" }] },
  "categories-charges": { groupe: "Achats", titre: "Catégories de charges", url: "/param/categories-charges",
    aide: "Classent les lignes de factures fournisseurs sans article (loyer, électricité, télécom…) pour l'analyse des charges ; la TVA est proposée sur la ligne.", champs: [
    { k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "tauxTvaId", l: "TVA par défaut", t: "select", ref: "tva", refLabel: "libelle" },
    { k: "compteComptable", l: "Compte comptable", t: "compte", natures: ["Charge", "Actif"], defaut: "achats non stockés" }, { k: "actif", l: "Actif", t: "bool" }] },
  "motifs-ajustement": { groupe: "Stock", seq: "MOT", titre: "Motifs d'ajustement", url: "/param/motifs-ajustement", champs: [
    { k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "actif", l: "Actif", t: "bool" }] },
  "formes-juridiques": { groupe: "Tiers", seq: "FJU", titre: "Formes juridiques", url: "/param/formes-juridiques", champs: [
    { k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "typePersonne", l: "Type", t: "select", opts: [["Physique", "Personne physique"], ["Morale", "Personne morale"]] }, { k: "actif", l: "Actif", t: "bool" }] },
};

export function ParamIndex() {
  const groupes = [...new Set(Object.values(TABLES).map((t) => t.groupe))].filter((g) => g !== "Stock");
  return (
    <>
      <PageHeader titre="Paramétrage" />
      <div className="cartes-param">
        <div className="carte">
          <h2>Général</h2>
          <Link to="/parametrage/societe">Société (en-tête, MF, RIB, logo)</Link>
          <Link to="/parametrage/apparence">Apparence : thème, nom et icône de l'application, menu, page de connexion</Link>
          <Link to="/parametrage/modules">Modules : activation et réglages (facture électronique, caisse, location, TEJ)</Link>
          <Link to="/parametrage/generaux">Paramètres généraux (timbre, remises, factures, stock)</Link>
          <Link to="/parametrage/adresses">Pays, gouvernorats et villes (listes des adresses)</Link>
          <Link to="/utilisateurs">Utilisateurs et dépôts affectés</Link>
          <Link to="/parametrage/numerotation">Numérotation et codification (pièces, codes articles, tiers, dépôts…)</Link>
        </div>
        <div className="carte">
          <h2>Trésorerie</h2>
          <Link to="/parametrage/caisses">Caisses (titulaire, utilisateurs partagés, solde d'ouverture)</Link>
          <Link to="/parametrage/comptes-banque">Comptes bancaires de la société (solde initial, découvert)</Link>
          <Link to="/parametrage/modes-paiement">Modes de paiement (espèces, chèque, virement…)</Link>
          <Link to="/parametrage/traites">Traites : modèle de lettre de change et calage de l'impression</Link>
        </div>
        <div className="carte">
          <h2>Articles & stock</h2>
          <Link to="/stock/familles">Familles d'articles</Link>
          <Link to="/stock/attributs">Attributs de variantes (taille, couleur…)</Link>
          <Link to="/stock/depots">Dépôts et zones</Link>
          <Link to="/parametrage/motifs-ajustement">Motifs d'ajustement</Link>
        </div>
        <div className="carte">
          <h2>Migration</h2>
          <Link to="/parametrage/migration?source=dolibarr">Reprise Dolibarr (API REST)</Link>
          <Link to="/parametrage/migration?source=odoo">Reprise Odoo (API JSON-RPC, v13 à v18)</Link>
          <Link to="/parametrage/migration?source=sage">Reprise Sage 100 (base SQL Server)</Link>
          <Link to="/parametrage/migration?source=asm">Reprise ASM (supérette, base SQL Server)</Link>
          <span className="aide">Tiers, contacts et RIB, articles, dépôts, stocks (lots, séries), factures, avoirs et paiements — relançable sans doublon</span>
        </div>
        {groupes.map((g) => (
          <div className="carte" key={g}>
            <h2>{g}</h2>
            {Object.entries(TABLES).filter(([, t]) => t.groupe === g).map(([k, t]) => <Link key={k} to={`/parametrage/${k}`}>{t.titre}</Link>)}
          </div>
        ))}
      </div>
    </>
  );
}

export function ParamTable() {
  const { table = "tva" } = useParams();
  const cfg = TABLES[table];
  const { data, error, reload } = useLoad<any[]>(cfg?.url ?? null, [table]);
  const l = useListes();
  const [edit, setEdit] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  if (!cfg) return <Erreur msg="Table inconnue" />;
  const affiche = (c: Champ, v: any) => {
    if (c.t === "bool") return v ? "✔" : "";
    if (c.opts) return c.opts.find((o) => o[0] === v)?.[1] ?? v;
    if (c.ref) return l?.[c.ref]?.find((x: any) => x.id === v)?.[c.refLabel ?? "libelle"] ?? "";
    return v;
  };
  async function save() {
    const r = await action(() => (edit.id ? api.put(`${cfg.url}/${edit.id}`, edit) : api.post(cfg.url, edit)), setErr);
    if (r) { setEdit(null); invaliderListes(); reload(); }
  }
  async function del() {
    if (await action(() => api.del(`${cfg.url}/${edit.id}`).then(() => true), setErr, "Supprimer cet élément ?")) { setEdit(null); invaliderListes(); reload(); }
  }
  const colonnes = cfg.champs.filter((c) => c.t !== "compte" || l?.parametres?.comptabiliteActive);
  const defauts = Object.fromEntries(cfg.champs.map((c) => [c.k, c.t === "bool" ? c.k === "actif" : c.t === "num" ? 0 : c.opts ? c.opts[0][0] : c.k === "dateOuverture" ? today() : c.t === "select" || c.t === "date" || c.t === "compte" ? null : ""]));
  return (
    <>
      <PageHeader titre={cfg.titre}>
        <Link className="btn" to="/parametrage">← Paramétrage</Link>
        <button className="btn primaire d-creer" onClick={() => { setErr(null); setEdit({ id: 0, ...defauts }); }}>+ Ajouter</button>
      </PageHeader>
      {cfg.aide && <Info>{cfg.aide}</Info>}
      <Erreur msg={error} />
      <table className="table">
        <thead><tr>{colonnes.map((c) => <th key={c.k}>{c.l}</th>)}</tr></thead>
        <tbody>
          {data?.map((x) => (
            <tr key={x.id} className="clic" onClick={() => { setErr(null); setEdit(x); }}>
              {colonnes.map((c) => <td key={c.k}>{affiche(c, x[c.k])}</td>)}
            </tr>
          ))}
        </tbody>
      </table>
      {edit && (
        <Modal titre={cfg.titre} onClose={() => setEdit(null)}>
          <Erreur msg={err} />
          <ChampsForm champs={cfg.champs} obj={edit} set={setEdit} listes={l} seq={cfg.seq} />
          <div className="modal-actions">
            {edit.id > 0 && <button className="btn danger d-supprimer" onClick={del}>Supprimer</button>}
            <button className="btn" onClick={() => setEdit(null)}>Annuler</button>
            <button className="btn primaire" onClick={save}>Enregistrer</button>
          </div>
        </Modal>
      )}
    </>
  );
}

function ChampsForm({ champs, obj, set, listes, seq }: { champs: Champ[]; obj: any; set: (o: any) => void; listes: any; seq?: string }) {
  const b = bind(obj, set);
  return (
    <div className="form-grille">
      {champs.map((c) => {
        if (c.t === "bool") return <div key={c.k} className="field checks"><span>{c.l}</span><label><input {...b.check(c.k)} /> Oui</label></div>;
        if (c.t === "num") return <Field key={c.k} label={c.l}><input {...b.num(c.k)} /></Field>;
        if (c.t === "date") return <Field key={c.k} label={c.l}><input {...b.date(c.k)} /></Field>;
        if (c.t === "compte") {
          if (!listes?.parametres?.comptabiliteActive) return null;
          return <Field key={c.k} label={c.l}><CompteSelect value={obj[c.k]} natures={c.natures} defaut={c.defaut} onChange={(v) => set({ ...obj, [c.k]: v })} /></Field>;
        }
        if (c.opts) return <Field key={c.k} label={c.l}><select {...b.select(c.k, false)}>{c.opts.map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select></Field>;
        if (c.ref) return <Field key={c.k} label={c.l}><select {...b.select(c.k)}><Options items={listes?.[c.ref]} label={c.refLabel ?? "libelle"} /></select></Field>;
        if (c.k === "code" && seq) return <Field key={c.k} label={c.l}><CodeAuto sequence={seq} value={obj.code} existant={obj.id > 0} onChange={(v) => set({ ...obj, code: v })} /></Field>;
        return <Field key={c.k} label={c.l}><input {...b.text(c.k)} /></Field>;
      })}
    </div>
  );
}

function FormeUnique({ url, titre, champs, extra }: { url: string; titre: string; champs: (b: ReturnType<typeof bind>, o: any, set: (o: any) => void) => React.ReactNode; extra?: React.ReactNode }) {
  const [o, setO] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState(false);
  useEffect(() => { api.get(url).then(setO).catch((e) => setErr(e.message)); }, [url]);
  if (!o) return <Erreur msg={err} />;
  const b = bind(o, setO);
  return (
    <>
      <PageHeader titre={titre}>
        <Link className="btn" to="/parametrage">← Paramétrage</Link>
        <button className="btn primaire" onClick={async () => { const r = await action(() => api.put(url, o), setErr); if (r) { setO(r); setOk(true); invaliderListes(); } }}>Enregistrer</button>
      </PageHeader>
      <Erreur msg={err} />
      {ok && <Info>Enregistré.</Info>}
      {extra}
      <div className="carte form-grille">{champs(b, o, setO)}</div>
    </>
  );
}

export function ParamSociete() {
  return (
    <FormeUnique url="/param/societe" titre="Société" champs={(b, o, set) => (
      <>
        <Field label="Raison sociale" large><input {...b.text("raisonSociale")} /></Field>
        <Field label="Forme juridique"><input {...b.text("formeJuridique")} /></Field>
        <Field label="Capital"><input {...b.text("capital")} /></Field>
        <Field label={o.pays === "TN" ? "Matricule fiscal" : "Numéro fiscal (TIN)"} aide={o.pays === "TN" ? "7 chiffres + clé / code TVA / catégorie / établissement, ex. 1234567A/A/M/000" : "Numéro fiscal de l'ISTD (chiffres seulement) — obligatoire pour JoFotara"}><input {...b.text("matriculeFiscal")} /></Field>
        <Field label="N° de taxe générale sur les ventes" aide="Numéro d'enregistrement GST ; vide = non enregistré (JoFotara : régime « revenu »)"><input {...b.text("numeroTaxeVentes")} /></Field>
        <Field label="N° national de l'établissement" aide="Ministère de l'Industrie et du Commerce — « الرقم الوطني للمنشأة »"><input {...b.text("numeroEtablissementNational")} /></Field>
        <Field label="Registre de commerce"><input {...b.text("registreCommerce")} /></Field>
        <Field label="Licence professionnelle" aide="Délivrée par la municipalité — « رخصة المهن »"><input {...b.text("licenceProfessionnelle")} /></Field>
        <Field label="Chambre de commerce / d'industrie (n°)"><input {...b.text("chambreCommerce")} /></Field>
        <Field label="Adresse" large><input {...b.text("adresse")} /></Field>
        <Field label="Code postal"><input {...b.text("codePostal")} /></Field>
        <Field label="Ville"><input {...b.text("ville")} /></Field>
        <Field label="Gouvernorat"><SelectGouvernorat value={o.gouvernorat} onChange={(v) => set({ ...o, gouvernorat: v })} /></Field>
        <Field label="Pays (ISO)" aide="JO Jordanie, TN Tunisie"><input {...b.text("pays")} maxLength={2} /></Field>
        <Field label="Téléphone"><input {...b.text("telephone")} /></Field>
        <Field label="E-mail"><input {...b.text("email")} /></Field>
        <Field label="Site web"><input {...b.text("siteWeb")} /></Field>
        <Field label="Banque"><input {...b.text("banque")} /></Field>
        <Field label="N° de compte"><input {...b.text("rib")} /></Field>
        <Field label="IBAN"><input {...b.text("iban")} /></Field>
        <Field label="Devise" aide="JOD — dinar jordanien (1 000 fils)"><input {...b.text("devise")} maxLength={3} /></Field>
        <Field label="Pied de page des documents" large><textarea {...b.text("piedDePage")} /></Field>
        <Field label="Logo (PNG/JPG, ≤ 300 Ko)" large>
          <input type="file" accept="image/*" onChange={(e) => {
            const f = e.target.files?.[0];
            if (!f) return;
            const r = new FileReader();
            r.onload = () => set({ ...o, logoBase64: r.result as string });
            r.readAsDataURL(f);
          }} />
          {o.logoBase64 && <img src={o.logoBase64} alt="logo" className="logo-apercu" />}
        </Field>
      </>
    )} />
  );
}

export function ParamGeneraux() {
  return (
    <FormeUnique url="/param/generaux" titre="Paramètres généraux" champs={(b, o, set) => (
      <>
        <h3 className="large">Timbre fiscal (Tunisie)</h3>
        <div className="field checks"><span>Timbre</span><label><input {...b.check("timbreActif")} /> Appliquer le timbre fiscal — sans objet en Jordanie</label></div>
        <Field label="Montant du timbre"><input {...b.num("timbreMontant")} /></Field>
        <ComptesTimbre />
        <h3 className="large">Remises</h3>
        <Field label="Remise ligne max. (%)"><input {...b.num("remiseMaxLigne")} /></Field>
        <Field label="Remise globale max. (%)"><input {...b.num("remiseMaxGlobale")} /></Field>
        <div className="field checks"><span>Règles</span><label><input {...b.check("appliquerReglesRemise")} /> Appliquer les règles de remise</label></div>
        <h3 className="large">Tiers et factures</h3>
        <div className="field checks"><span>RIB</span><label><input {...b.check("verifierCleRib")} /> Contrôler la clé RIB</label></div>
        <div className="field checks"><span>Encours</span><label><input {...b.check("bloquerDepassementEncours")} /> Bloquer la validation au-delà du plafond</label></div>
        <Field label="Échéance par défaut (jours)"><input {...b.num("echeanceDefautJours")} /></Field>
        <Field label="Mentions légales (bas de facture)" large><textarea {...b.text("mentionsFacture")} /></Field>
        <h3 className="large">Stock</h3>
        <div className="field checks"><span>Négatif</span><label><input {...b.check("stockAutoriserNegatif")} /> Autoriser le stock négatif (tous dépôts)</label></div>
        <p className="aide large">Le stock n'est mouvementé que par la validation des bons de livraison, retours clients, bons de transfert, corrections (motif obligatoire) et inventaires, ainsi que par les réceptions fournisseurs. Les factures et avoirs ne touchent jamais au stock.</p>
        <div className="field checks"><span>Lots</span><label><input {...b.check("sortieFefo")} /> Sortie FEFO (expiration la plus proche) — sinon FIFO</label></div>
        <Field label="Alerte péremption (jours)"><input {...b.num("alerteExpirationJours")} /></Field>
        <h3 className="large">Impression des traites</h3>
        <p className="aide large">Modèle de lettre de change, lieu de création et calage sur la formule de la banque : <Link to="/parametrage/traites">Paramétrage › Traites</Link>.</p>
        <h3 className="large">Modules</h3>
        <p className="aide large">La facture électronique, la caisse, la location et la plateforme TEJ s'activent et se règlent dans <Link to="/parametrage/modules">Administration › Modules</Link>.</p>
      </>
    )} />
  );
}

type ModuleActivable = { cle: string; titre: string; icone: string; resume: string; reglages?: (b: ReturnType<typeof bind>, o: any, set: (o: any) => void) => React.ReactNode };

function ReglagesContrats({ b }: { b: ReturnType<typeof bind> }) {
  return (
    <>
      <div className="form-grille">
        <div className="field checks"><span>Approbation</span><label><input {...b.check("contratsApprobation")} /> Revue et approbation obligatoires avant la signature (par un autre utilisateur que le rédacteur)</label></div>
        <div className="field checks"><span>Reconduction</span><label><input {...b.check("contratsReconductionAuto")} /> Appliquer automatiquement la tacite reconduction à l'échéance (sinon le contrat passe « expiré »)</label></div>
        <div className="field checks"><span>Facturation</span><label><input {...b.check("contratsFacturationAuto")} /> Générer automatiquement les factures brouillon des périodes échues (contrats clients)</label></div>
        <Field label="Alerte avant la limite de préavis (jours)"><input {...b.num("contratsAlerteJours")} /></Field>
        <Field label="Loi applicable" large aide="Variable {{loi_applicable}} — vide : selon le pays de la société (droit tunisien / jordanien)"><input {...b.text("contratsLoi")} placeholder="le droit tunisien, notamment le Code des obligations et des contrats" /></Field>
        <Field label="Juridiction compétente" large aide="Variable {{juridiction}} — vide : tribunaux de Tunis / d'Amman"><input {...b.text("contratsJuridiction")} placeholder="les tribunaux de Tunis" /></Field>
        <Field label="Signataire par défaut de la société"><input {...b.text("contratsSignataire")} /></Field>
        <Field label="Qualité du signataire"><input {...b.text("contratsQualiteSignataire")} placeholder="Gérant, Directeur général…" /></Field>
        <Field label="Lieu de signature par défaut"><input {...b.text("contratsLieuSignature")} /></Field>
        <Field label="Exemplaires originaux"><input {...b.num("contratsExemplaires")} /></Field>
      </div>
      <div className="cartes-param">
        <div className="carte">
          <h2>Mise en route</h2>
          <Link to="/parametrage/societe">1. Fiche société : forme juridique, capital, registre, matricule fiscal (repris dans la comparution des parties)</Link>
          <Link to="/contrats/parametres">2. Relire et adapter les modèles, clauses et catégories</Link>
          <Link to="/contrats/nouveau">3. Rédiger un contrat à partir d'un modèle</Link>
          <Link to="/contrats">4. Suivre les échéances, préavis, renouvellements et facturations</Link>
          <Link to="/parametrage/numerotation">Numérotation des contrats (CN)</Link>
          <Link to="/utilisateurs">Droits : module « Contrats » ; profil type « Gestionnaire des contrats »</Link>
        </div>
        <div className="carte">
          <h2>Règles</h2>
          <p>Un contrat se rédige à partir d'un modèle (préambule et clauses types avec variables), se soumet à la revue si elle est exigée, puis se signe : le texte est alors figé et toute modification passe par un avenant numéroté.</p>
          <p>À l'échéance, un contrat à tacite reconduction est prolongé sauf dénonciation avant la limite de préavis ; les autres expirent. Les obligations et échéances suivies apparaissent dans les points d'attention.</p>
          <p>Les modèles fournis suivent les usages tunisiens ou jordaniens selon le pays de la société ; faites-les valider par votre conseil juridique.</p>
        </div>
      </div>
    </>
  );
}

function ReglagesLocation({ b }: { b: ReturnType<typeof bind> }) {
  const listes = useListes();
  const depotsLocation = listes?.depots?.filter((d: any) => d.location) ?? [];
  return (
    <div className="form-grille">
      <Field label="Dépôt de location par défaut" aide="Marquez les dépôts de location dans Articles & stock › Dépôts">
        <select {...b.select("locationDepotId")}><Options items={depotsLocation} vide="(premier dépôt de location)" /></select>
      </Field>
      <div className="field checks"><span>Comptage</span><label><input {...b.check("locationJourRetourFacture")} /> Le jour du retour est facturé</label></div>
      <Field label="Tarif mensuel sur période partielle" aide="0 = au prorata du mois calendaire (un mois entier = 1 mois)"><input {...b.num("locationJoursParMois")} /></Field>
      <Field label="Durée minimale facturée" aide="Par ligne et par période, dans l'unité du tarif (0 = aucune)"><input {...b.num("locationMinimumFacture")} /></Field>
      <Field label="Conditions générales de location" large aide="Imprimées sur les contrats"><textarea rows={4} {...b.text("locationConditions")} /></Field>
    </div>
  );
}

const MODELE_VIDE = { nom: "", support: "Planche", largeurMm: 63.5, hauteurMm: 38.1, colonnes: 3, lignes: 7, margeHautMm: 15.1, margeGaucheMm: 7.2,
  ecartHorizontalMm: 2.5, ecartVerticalMm: 0, afficherSociete: false, afficherDesignation: true, afficherCode: true, afficherPrixTtc: true, afficherPrixHt: false,
  afficherFamille: false, afficherUnite: false, codeBarre: "Code128", codeBarreSurCode: true, taillePolice: 9, taillePrix: 14, bordure: false, parDefaut: false, actif: true };

/** Aperçu d'une étiquette avec un article fictif (échelle écran). */
function ApercuEtiquette({ m }: { m: any }) {
  const W = Number(m.largeurMm) || 50, H = Number(m.hauteurMm) || 30;
  return (
    <div className="apercu-etq" style={{ width: `${W}mm`, height: `${H}mm`, fontSize: `${m.taillePolice}pt` }}>
      {m.afficherSociete && <div className="etq-soc">MA SOCIÉTÉ</div>}
      {m.afficherDesignation && <div className="etq-des">Huile d'olive extra vierge 1 L</div>}
      <div className="etq-info">{m.afficherCode && <span>ART00012</span>}{m.afficherFamille && <span>Épicerie</span>}</div>
      {(m.afficherPrixTtc || m.afficherPrixHt) && <div className="etq-prix">
        {m.afficherPrixTtc && <b style={{ fontSize: `${m.taillePrix}pt` }}>18,500<small> TTC{m.afficherUnite ? " / L" : ""}</small></b>}
        {m.afficherPrixHt && <span>15,546 HT</span>}</div>}
      {m.codeBarre !== "Aucun" && <div className="etq-code"><div className={m.codeBarre === "Qr" ? "faux-qr" : "faux-code"} style={{ height: `${Math.max(5, H * 0.32)}mm` }} /></div>}
    </div>
  );
}

/** Modèles d'étiquettes : planche A4 ou rouleau, contenu, code-barres. */
function ReglagesEtiquettes() {
  const { data, reload } = useLoad<any[]>("/param/modeles-etiquettes");
  const [m, setM] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const b = bind(m ?? {}, setM);
  async function enregistrer() {
    if (m.parDefaut) for (const x of data ?? []) if (x.parDefaut && x.id !== m.id) await api.put(`/param/modeles-etiquettes/${x.id}`, { ...x, parDefaut: false });
    if (await action(() => (m.id ? api.put(`/param/modeles-etiquettes/${m.id}`, m) : api.post("/param/modeles-etiquettes", m)), setErr)) { setM(null); reload(); }
  }
  return (
    <>
      <p className="aide">L'impression se lance depuis la liste des articles (cases à cocher › Étiquettes) ou depuis une réception (une étiquette par unité reçue).</p>
      <table className="table">
        <thead><tr><th>Modèle</th><th>Support</th><th>Format</th><th>Code-barres</th><th></th></tr></thead>
        <tbody>
          {data?.map((x) => (
            <tr key={x.id} className={x.actif ? "" : "inactif"}>
              <td>{x.nom} {x.parDefaut && <Badge statut="Valide" libelle="Par défaut" />}</td>
              <td>{x.support === "Planche" ? `Planche A4 ${x.colonnes} × ${x.lignes}` : "Rouleau"}</td>
              <td>{Number(x.largeurMm)} × {Number(x.hauteurMm)} mm</td><td>{x.codeBarre}</td>
              <td className="actions">
                <button className="btn lien" onClick={() => setM({ ...x })}>Modifier</button>
                <button className="btn lien" onClick={() => setM({ ...x, id: 0, nom: `${x.nom} (copie)`, parDefaut: false })}>Dupliquer</button>
                <button className="btn lien" onClick={async () => { if (await action(() => api.del(`/param/modeles-etiquettes/${x.id}`).then(() => true), setErr, `Supprimer le modèle « ${x.nom} » ?`)) reload(); }}>Supprimer</button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      <Erreur msg={!m ? err : null} />
      <div className="actions" style={{ marginTop: 10 }}><button className="btn" onClick={() => setM({ ...MODELE_VIDE, id: 0 })}>+ Modèle</button></div>
      {m && (
        <Modal titre={m.id ? `Modèle « ${m.nom} »` : "Nouveau modèle d'étiquette"} onClose={() => setM(null)} large>
          <Erreur msg={err} />
          <div className="grille-apercu">
            <div className="form-grille">
              <Field label="Nom *" large><input {...b.text("nom")} /></Field>
              <Field label="Support"><select {...b.select("support", false)}><option value="Planche">Planche A4 (imprimante bureau)</option><option value="Rouleau">Rouleau (imprimante d'étiquettes)</option></select></Field>
              <Field label="Largeur (mm)"><input {...b.num("largeurMm")} /></Field>
              <Field label="Hauteur (mm)"><input {...b.num("hauteurMm")} /></Field>
              {m.support === "Planche" && <>
                <Field label="Colonnes"><input {...b.num("colonnes")} /></Field>
                <Field label="Lignes"><input {...b.num("lignes")} /></Field>
                <Field label="Marge haute (mm)"><input {...b.num("margeHautMm")} /></Field>
                <Field label="Marge gauche (mm)"><input {...b.num("margeGaucheMm")} /></Field>
                <Field label="Espace entre colonnes (mm)"><input {...b.num("ecartHorizontalMm")} /></Field>
                <Field label="Espace entre lignes (mm)"><input {...b.num("ecartVerticalMm")} /></Field>
              </>}
              <Field label="Code-barres"><select {...b.select("codeBarre", false)}><option value="Aucun">Aucun</option><option value="Code128">Code 128</option><option value="Ean13">EAN-13</option><option value="Qr">QR code</option></select></Field>
              <Field label="Taille du texte (pt)"><input {...b.num("taillePolice")} /></Field>
              <Field label="Taille du prix (pt)"><input {...b.num("taillePrix")} /></Field>
              <div className="field large checks" style={{ flexWrap: "wrap" }}>
                <span>Contenu</span>
                <label><input {...b.check("afficherSociete")} /> Société</label>
                <label><input {...b.check("afficherDesignation")} /> Désignation</label>
                <label><input {...b.check("afficherCode")} /> Code article</label>
                <label><input {...b.check("afficherFamille")} /> Famille</label>
                <label><input {...b.check("afficherPrixTtc")} /> Prix TTC</label>
                <label><input {...b.check("afficherPrixHt")} /> Prix HT</label>
                <label><input {...b.check("afficherUnite")} /> Unité</label>
                <label><input {...b.check("codeBarreSurCode")} /> Code-barres sur le code article si absent</label>
                <label><input {...b.check("bordure")} /> Bordure (essai de calage)</label>
                <label><input {...b.check("parDefaut")} /> Modèle par défaut</label>
                <label><input {...b.check("actif")} /> Actif</label>
              </div>
            </div>
            <div><div className="aide">Aperçu</div><ApercuEtiquette m={m} /></div>
          </div>
          <div className="actions" style={{ marginTop: 14 }}>
            <span style={{ flex: 1 }} />
            <button className="btn" onClick={() => setM(null)}>Annuler</button>
            <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
          </div>
        </Modal>
      )}
    </>
  );
}

/** Aperçu du reçu de caisse avec les réglages en cours. */
function ApercuRecu({ o }: { o: any }) {
  return (
    <div className="apercu-recu" style={{ width: `${o.ticketLargeurMm}mm`, paddingLeft: `${o.ticketMargeMm ?? 2}mm`, paddingRight: `${o.ticketMargeMm ?? 2}mm`, boxSizing: "border-box", fontSize: `${o.ticketTaillePolice}px` }}>
      <div className="c">{o.ticketLogo && <div className="faux-logo">LOGO</div>}<b>MA SOCIÉTÉ</b><div>Adresse · Tél.</div><div>MF : 1234567A/A/M/000</div>
        {o.ticketEntete && <div className="pre">{o.ticketEntete}</div>}</div>
      <hr />
      <div>Ticket : <b>TK2026-00042</b></div><div>26/11/2026 18:42</div>
      {o.ticketAfficherCaissier && <div>Caissier : Ali · Caisse magasin</div>}
      <hr />
      <div className="l"><span>Eau minérale 1,5 L<br />6 × 0,850</span><span>5,100</span></div>
      <div className="l"><span>Pain de mie<br />1 × 2,400</span><span>2,400</span></div>
      <hr />
      <div className="l total"><span>TOTAL TTC</span><span>7,500</span></div>
      <div className="l"><span>Espèces</span><span>10,000</span></div><div className="l"><span>Rendu</span><span>2,500</span></div>
      {o.ticketDetailTva && <><hr /><div className="l"><span>TVA 7 % (HT 4,766)</span><span>0,334</span></div></>}
      <hr />
      {o.ticketPied && <div className="c pre">{o.ticketPied}</div>}
      {o.ticketCodeBarre && <div className="faux-code" style={{ height: "9mm", margin: "2mm auto 0", width: "70%" }} />}
    </div>
  );
}

function ReglagesPos({ b, o }: { b: ReturnType<typeof bind>; o: any }) {
  const listes = useListes();
  const [client, setClient] = useState<any>(null);
  return (
    <>
      <div className="form-grille">
        <h3 className="large">Vente</h3>
        <Field label="Dépôt proposé par défaut" aide="Chaque caissier vend depuis l'un de ses dépôts affectés (choix dans l'écran de vente) ; celui-ci est proposé s'il lui est affecté">
          <select {...b.select("posDepotId")}><Options items={listes?.depots} vide="(premier dépôt affecté)" /></select></Field>
        <Field label="Client des ventes au comptoir" aide="Vide = « Client comptant » sans fiche">
          <TierPicker value={o.posClientId} label={client ? `${client.code} — ${client.raisonSociale}` : o.posClientId ? `#${o.posClientId}` : ""}
            onChange={(t) => { setClient(t); b.select("posClientId").onChange({ target: { value: t?.id ?? "" } }); }} />
        </Field>
        <div className="field large checks" style={{ flexWrap: "wrap" }}>
          <span>Caissier</span>
          <label><input {...b.check("posModifierPrix")} /> Peut modifier le prix</label>
          <label><input {...b.check("posRemise")} /> Peut accorder une remise (plafond : remise ligne max. des paramètres généraux)</label>
          <label><input {...b.check("posTuiles")} /> Articles en tuiles (sinon liste)</label>
          <label><input {...b.check("posPaveNumerique")} /> Pavé numérique tactile (quantités, prix, remises, paiements ; le clavier de l'appareil ne s'ouvre plus)</label>
        </div>
        <h3 className="large">Timbre sur les tickets</h3>
        <div className="field checks"><span>Timbre</span><label><input {...b.check("posTimbreActif")} /> Ajouter un timbre à chaque ticket de caisse</label></div>
        <Field label="Montant du timbre (DT)" aide="Ex. 0,100 (100 millimes)"><input min={0} disabled={!o.posTimbreActif} {...b.num("posTimbreMontant")} /></Field>
        <Field label="À partir d'un total de ticket (DT)" aide="Total TTC hors timbre ; 0 = sur tous les tickets"><input min={0} disabled={!o.posTimbreActif} {...b.num("posTimbreSeuil")} /></Field>
        <Field label="Libellé sur le ticket"><input disabled={!o.posTimbreActif} {...b.text("posTimbreLibelle")} /></Field>
        <p className="aide large">Le timbre s'ajoute au total à payer et s'imprime sur le reçu ; les clients non soumis au timbre (fiche client ou régime fiscal exonéré) n'en paient pas. Il est comptabilisé au compte de timbre des ventes.</p>
        <p className="aide large">Chaque caissier ouvre sa session au lancement du POS (fond de caisse), la clôture en comptant chaque mode de paiement, puis la remet à une caisse : son titulaire la réceptionne en confirmant les montants, et les espèces entrent dans cette caisse. Modifier un ticket demande le droit « modification » du POS, l'annuler le droit « suppression ».</p>
        <h3 className="large">Reçu de caisse</h3>
      </div>
      <div className="grille-apercu">
        <div className="form-grille">
          <Field label="Largeur du papier" aide="Rouleaux courants : 57/58 mm et 80 mm ; « autre » pour toute largeur de 40 à 120 mm">
            <select value={LARGEURS_TICKET.includes(o.ticketLargeurMm) ? o.ticketLargeurMm : "autre"}
              onChange={(e) => b.num("ticketLargeurMm").onChange({ target: { value: String(e.target.value === "autre" ? (LARGEURS_TICKET.includes(o.ticketLargeurMm) ? 70 : o.ticketLargeurMm) : e.target.value) } } as any)}>
              {LARGEURS_TICKET.map((l) => <option key={l} value={l}>{l} mm</option>)}
              <option value="autre">Autre largeur…</option>
            </select>
          </Field>
          {!LARGEURS_TICKET.includes(o.ticketLargeurMm) && (
            <Field label="Largeur personnalisée (mm)" aide="De 40 à 120 mm"><input min={40} max={120} {...b.num("ticketLargeurMm")} /></Field>
          )}
          <Field label="Marges gauche et droite (mm)" aide="Zone non imprimable : 2 à 4 mm en général ; augmentez si le texte est coupé"><input min={0} max={15} {...b.num("ticketMargeMm")} /></Field>
          <Field label="Taille du texte (px)"><input {...b.num("ticketTaillePolice")} /></Field>
          <Field label="Nombre d'exemplaires"><input {...b.num("ticketCopies")} min={1} max={5} /></Field>
          <Field label="En-tête (sous la société)" large><textarea rows={2} {...b.text("ticketEntete")} /></Field>
          <Field label="Pied de ticket" large><textarea rows={2} {...b.text("ticketPied")} /></Field>
          <div className="field large checks" style={{ flexDirection: "column", alignItems: "flex-start", gap: 6 }}>
            <span>Contenu</span>
            <label><input {...b.check("ticketLogo")} /> Logo de la société</label>
            <label><input {...b.check("ticketAfficherCaissier")} /> Caissier et caisse</label>
            <label><input {...b.check("ticketDetailTva")} /> Détail de la TVA</label>
            <label><input {...b.check("ticketCodeBarre")} /> Code-barres du n° de ticket</label>
            <label><input {...b.check("ticketImpressionAuto")} /> Impression automatique à la validation</label>
          </div>
        </div>
        <div><div className="aide">Aperçu</div><ApercuRecu o={o} /></div>
      </div>
    </>
  );
}

function LiensBordereaux({ cheques }: { cheques?: boolean }) {
  return (
    <div className="cartes-param">
      <div className="carte">
        <h2>Paramétrage</h2>
        <Link to="/parametrage/comptes-banque">Comptes bancaires de la société (compte de remise)</Link>
        {cheques && <Link to="/parametrage/modes-paiement">Modes de paiement : cochez « Chèque (bordereau) »</Link>}
        <Link to="/parametrage/numerotation">Numérotation des bordereaux</Link>
        <Link to="/utilisateurs">Droits : module « {cheques ? "Bordereaux de remise de chèques" : "Bordereaux de remise de traites"} » dans les profils</Link>
      </div>
    </div>
  );
}

const MODULES_ACTIVABLES: ModuleActivable[] = [
  { cle: "assistantActive", titre: "Assistant IA", icone: "analyse",
    resume: "Questions en langage naturel (français, anglais, arabe) sur tous les modules : ventes, impayés, stock, trésorerie, RH, paie, production, location, restauration, chantiers, analytique, maintenance (GMAO) et alarmes des équipements. Routage local d'abord, IA en dernier recours avec quota et budget ; seuls les outils pertinents sont envoyés à l'IA pour économiser les jetons.",
    reglages: (b, o) => <div className="form-grille"><AssistantReglages b={b} o={o} /></div> },
  { cle: "comptabiliteActive", titre: "Comptabilité générale", icone: "analytique",
    resume: "Plan comptable selon le pays de la société (Tunisie : système comptable des entreprises NC 01 ; Jordanie : IFRS), journaux, écritures en partie double, comptabilisation automatique des ventes, achats, règlements, paie et point de vente, grand livre, lettrage, balance, bilan, état de résultat, déclaration de taxe et clôture d'exercice.",
    reglages: () => (
      <div className="cartes-param">
        <div className="carte">
          <h2>Mise en route</h2>
          <Link to="/comptabilite/plan">1. Vérifier le plan comptable, l'exercice et les comptes de comptabilisation</Link>
          <Link to="/comptabilite">2. Comptabiliser les pièces de la période</Link>
          <Link to="/comptabilite/ecritures?statut=Brouillard">3. Contrôler puis valider le brouillard</Link>
          <Link to="/comptabilite/grand-livre">4. Lettrer les comptes de tiers</Link>
          <Link to="/comptabilite/etats">5. Éditer la balance, le bilan et l'état de résultat</Link>
        </div>
        <div className="carte">
          <h2>Règles</h2>
          <p>Le plan est installé selon le pays de la société au premier démarrage : NC 01 (classes 1 à 7) pour la Tunisie, plan IFRS bilingue pour la Jordanie.</p>
          <p>Une écriture validée reçoit un numéro définitif et ne se modifie plus : la correction passe par une contre-passation. Les périodes peuvent être verrouillées mois par mois.</p>
          <p>Chaque pièce de l'ERP n'est comptabilisée qu'une fois ; supprimer son écriture en brouillard permet de la recomptabiliser.</p>
          <Link to="/utilisateurs">Profil type : Comptable (lecture, saisie, validation, suppression)</Link>
        </div>
      </div>
    ) },
  { cle: "analytiqueActive", titre: "Comptabilité analytique", icone: "analytique",
    resume: "Axes et centres par dépôt, comptes de charges (classe 6) et de produits (classe 7), ventilations, budgets et résultats analytiques. Journal traçable, périodes clôturées et corrections par extourne.",
    reglages: () => (
      <div className="cartes-param">
        <div className="carte">
          <h2>Mise en route</h2>
          <Link to="/analytique/configuration">1. Configurer les axes, centres, comptes et périodes</Link>
          <Link to="/analytique/journal">2. Saisir ou importer les pièces et les ventiler</Link>
          <Link to="/analytique/budgets">3. Préparer les budgets par centre</Link>
          <Link to="/analytique/rapports">4. Comparer le réalisé au budget</Link>
          <Link to="/analytique/configuration">5. Contrôler et clôturer les périodes</Link>
        </div>
        <div className="carte">
          <h2>Règles et accès</h2>
          <p>Chaque pièce est ventilée sur un seul axe. Les états présentent un axe à la fois pour éviter de cumuler plusieurs vues d'une même opération.</p>
          <p>Les montants HT des sources sont conservés au millime. Une pièce validée reste figée ; sa correction passe par une extourne datée dans une période ouverte.</p>
          <p>Les imports couvrent les factures et avoirs clients, les factures et avoirs fournisseurs entièrement hors stock et les consommations BTP validées.</p>
          <p>La nomenclature et la traçabilité s'appuient sur le système comptable tunisien. Les états analytiques servent au pilotage interne ; les livres légaux et déclarations restent à établir dans la comptabilité générale.</p>
          <Link to="/utilisateurs">Profils : Responsable analytique, Comptable analytique, Consultation analytique</Link>
        </div>
      </div>
    ) },
  { cle: "btpActive", titre: "BTP et gestion de chantiers", icone: "btp",
    resume: "Chantiers par client et dépôt, lots et budgets HT, planning, journal de terrain, dépenses et consommations de matériaux. Pièces commerciales rattachées et stock partagé avec l'ERP.",
    reglages: () => (
      <div className="cartes-param">
        <div className="carte">
          <h2>Mise en route</h2>
          <Link to="/btp/chantiers/nouveau">1. Créer un chantier avec son client et son dépôt</Link>
          <Link to="/btp/chantiers">2. Définir les lots, les budgets et les tâches</Link>
          <Link to="/btp/planning">3. Organiser le planning des chantiers</Link>
          <Link to="/btp/terrain">4. Suivre l'avancement et le journal de terrain</Link>
          <Link to="/btp">5. Contrôler les coûts validés et les alertes</Link>
        </div>
        <div className="carte">
          <h2>Stock, pièces et accès</h2>
          <p>Les consommations validées sortent les matériaux du dépôt du chantier. Leur annulation restitue les mêmes quantités, lots et séries.</p>
          <p>Les devis, factures et commandes rattachés sont informatifs. Les coûts réels additionnent les dépenses et les consommations validées, sans compter une seconde fois les pièces liées.</p>
          <p>Le profil Chef de chantier accède au planning, à l'avancement et au journal sans données financières.</p>
          <Link to="/parametrage/numerotation">Numérotation des chantiers (CH) et consommations (CCH)</Link>
          <Link to="/utilisateurs">Profils : Responsable BTP, Conducteur de travaux, Chef de chantier</Link>
        </div>
      </div>
    ) },
  { cle: "gmaoActive", titre: "Maintenance (GMAO)", icone: "maintenance",
    resume: "Équipements et leur cycle de vie (acquisition, garantie, réforme), maintenance préventive par calendrier ou compteur, demandes d'intervention, ordres de travail avec tâches, temps, pièces sorties du stock et diagnostic ISO 14224, indicateurs MTBF, MTTR et disponibilité (EN 15341).",
    reglages: (b) => (
      <div className="cartes-param">
        <div className="carte">
          <h2>Réglages</h2>
          <div className="form-grille">
            <Field label="Heures d'exploitation par jour" aide="Temps requis du MTBF et de la disponibilité (8 h, 16 h, 24 h…)"><input min={1} max={24} {...b.num("gmaoHeuresParJour")} /></Field>
            <Field label="Taux horaire par défaut (main d'œuvre)" aide="Si l'employé n'a pas de taux horaire"><input min={0} {...b.num("gmaoTauxHoraire")} /></Field>
            <label className="field large"><span>Diagnostic</span><span><input {...b.check("gmaoCodesObligatoires")} /> Mode et cause de défaillance obligatoires pour terminer une réparation</span></label>
            <Field label="Validation tacite des travaux (jours)" aide="Sans réponse du demandeur ce nombre de jours après la fin de l'intervention, le responsable peut clôturer. 0 = la validation du demandeur est toujours exigée"><input min={0} max={90} {...b.num("gmaoValidationTaciteJours")} /></Field>
            <Field label="Port UDP de réception syslog" aide="Équipements qui envoient leur journal syslog (imprimantes, onduleurs, switchs…). 0 = désactivé ; 5514 conseillé (ouvert dans docker-compose)"><input min={0} max={65535} {...b.num("gmaoSyslogPort")} /></Field>
          </div>
        </div>
        <div className="carte">
          <h2>Mise en route</h2>
          <Link to="/gmao/referentiels">1. Créer les familles d'équipements (codes de défaillance ISO 14224 fournis)</Link>
          <Link to="/gmao/equipements/nouveau">2. Enregistrer les équipements : fiche technique, acquisition, garantie, compteur</Link>
          <Link to="/gmao/plans/nouveau">3. Définir les plans préventifs et leurs gammes</Link>
          <Link to="/gmao/demandes">4. Recevoir les demandes d'intervention des utilisateurs</Link>
          <Link to="/gmao/ordres">5. Réaliser, saisir temps et pièces, clôturer les ordres de travail</Link>
          <Link to="/gmao/indicateurs">6. Suivre MTBF, MTTR, disponibilité et coûts</Link>
          <Link to="/gmao/supervision">7. Connecter les équipements (HTTP, Modbus TCP, MQTT, syslog, ping) : leurs pannes ouvrent automatiquement une demande</Link>
          <Link to="/utilisateurs">Profils : Responsable maintenance, Technicien de maintenance, Demandeur d'intervention</Link>
        </div>
      </div>
    ) },
  { cle: "parcActive", titre: "Parc automobile", icone: "vehicule",
    resume: "Véhicules de l'acquisition à la réforme, gérés comme équipements GMAO (entretien par date ou kilométrage) : affectation aux employés avec contrôle du permis, carnet de vie, carburant (pleins, cartes, import, consommation et anomalies), vignette, visite technique et autres échéances, assurances, sinistres avec réparation par la maintenance, dépenses et amendes, réservations de véhicules de pool et coût de possession.",
    reglages: (b) => (
      <div className="cartes-param">
        <div className="carte">
          <h2>Réglages</h2>
          <div className="form-grille">
            <Field label="Alerte avant échéance (jours)" aide="Assurance, vignette, visite technique, permis, fin de location, entretien"><input min={1} max={180} {...b.num("parcAlerteJours")} /></Field>
            <Field label="Surconsommation tolérée (%)" aide="Écart avec la consommation de référence du véhicule avant alerte"><input min={0} max={200} {...b.num("parcEcartConsommation")} /></Field>
          </div>
        </div>
        <div className="carte">
          <h2>Mise en route</h2>
          <Link to="/parc/vehicules/nouveau">1. Enregistrer les véhicules (immatriculation, carte grise, propriété ou location, kilométrage)</Link>
          <Link to="/parc/conducteurs">2. Saisir les permis des conducteurs</Link>
          <Link to="/parc/echeances">3. Enregistrer assurances, vignettes et visites techniques</Link>
          <Link to="/parc/carburant">4. Déclarer les cartes carburant et importer les relevés</Link>
          <Link to="/gmao/plans">5. Planifier l'entretien (vidange, révision, pneus) dans la GMAO</Link>
        </div>
      </div>
    ) },
  { cle: "immoActive", titre: "Immobilisations", icone: "immobilisation",
    resume: "Registre des immobilisations (NCT 5 / IAS 16, IAS 38) depuis les factures d'achat ou les équipements GMAO, mise en service et affectation (site, service, responsable), amortissement linéaire, dégressif ou selon l'usage, dotations comptabilisées, dépréciations (IAS 36), dépenses capitalisées, sorties avec plus ou moins-value, inventaire physique avec étiquettes et tableau des immobilisations.",
    reglages: (b) => (
      <div className="cartes-param">
        <div className="carte">
          <h2>Réglages</h2>
          <div className="form-grille">
            <Field label="Seuil d'immobilisation (HT)" aide="Biens non stockés proposés à l'immobilisation à partir de ce montant (en dessous : charges de l'exercice)"><input min={0} {...b.num("immoSeuil")} /></Field>
            <label className="field large"><span>GMAO</span><span><input {...b.check("immoCreerEquipement")} /> Créer l'équipement de maintenance à la mise en service d'une immobilisation corporelle</span></label>
          </div>
        </div>
        <div className="carte">
          <h2>Mise en route</h2>
          <Link to="/immobilisations/categories">1. Vérifier les catégories, durées et comptes (proposés selon le plan comptable)</Link>
          <Link to="/immobilisations/nouveau">2. Reprendre les biens existants (mode « Reprise de l'existant » avec les amortissements antérieurs)</Link>
          <Link to="/immobilisations/achats">3. Immobiliser les factures d'achat de biens durables</Link>
          <Link to="/immobilisations/dotations">4. Générer les dotations chaque mois ou à la clôture</Link>
          <Link to="/immobilisations/inventaires">5. Imprimer les étiquettes et faire l'inventaire physique</Link>
        </div>
      </div>
    ) },
  { cle: "restaurationActive", titre: "Restauration, café et traiteur", icone: "restauration",
    resume: "Plan de salle, carte par dépôt, commandes sur place et à emporter, suivi en cuisine, événements traiteur et besoins en ingrédients. Encaissement et tickets via le POS existant.",
    reglages: () => (
      <div className="cartes-param">
        <div className="carte">
          <h2>Mise en route</h2>
          <Link to="/restauration/salle">1. Configurer les salles et les tables par dépôt</Link>
          <Link to="/restauration/carte">2. Composer la carte avec les articles et recettes existants</Link>
          <Link to="/restauration/commandes">3. Prendre une commande et l'envoyer en cuisine</Link>
          <Link to="/restauration/cuisine">4. Suivre la préparation et le service</Link>
          <Link to="/restauration/traiteur">5. Planifier les événements traiteur</Link>
          <Link to="/restauration/besoins">6. Consulter les besoins en ingrédients</Link>
        </div>
        <div className="carte">
          <h2>Encaissement et préparation</h2>
          <p>Activez le Point de vente (POS) et ouvrez une session pour encaisser les commandes prêtes ou servies.</p>
          <p>Les recettes réutilisent les nomenclatures du module Fabrication. Les besoins sont prévisionnels : préparez les produits avec les ordres de fabrication, puis le POS sort les produits vendus du stock.</p>
          <Link to="/pos">Ouvrir le point de vente</Link>
          <Link to="/fabrication/nomenclatures">Configurer les recettes dans Fabrication</Link>
          <Link to="/parametrage/numerotation">Numérotation des commandes restauration (RS)</Link>
          <Link to="/utilisateurs">Profils : Responsable restauration, Service en salle, Cuisine, Caissier restauration</Link>
        </div>
      </div>
    ) },
  { cle: "paieActive", titre: "Paie", icone: "paie",
    resume: "Paie jordanienne : sécurité sociale (SSC 7,5 % / 14,25 %, plafond), impôt sur le revenu (5 → 30 %, exonérations 9 000 + 9 000), contribution nationale, salaire minimum, rubriques, avances et prêts, bulletins, déclarations, virements, simulateur net ↔ brut. Nécessite le module Ressources humaines.",
    reglages: () => (
      <div className="cartes-param">
        <div className="carte">
          <h2>Mise en route</h2>
          <Link to="/paie/parametres">1. Taux SSC et plafond, barème de l'impôt, exonérations, salaire minimum et rubriques</Link>
          <Link to="/rh/employes">2. Fiches employés : salaire, type de rémunération, RIB, situation familiale, ayants droit, onglet Paie</Link>
          <Link to="/paie">3. Paie du mois : calculer, contrôler, valider, payer, clôturer</Link>
          <Link to="/paie/etats">4. États : livre de paie, déclaration SSC, retenues à la source, certificats</Link>
          <Link to="/paie/simulateur">Simulateur net ↔ brut</Link>
          <Link to="/utilisateurs">Droits : module « Paie » dans les profils</Link>
        </div>
      </div>
    ) },
  { cle: "rhActive", titre: "Ressources humaines", icone: "rh",
    resume: "Dossiers des employés, contrats (durée indéterminée, déterminée, stage…), plannings fixes et dynamiques, pointeuses (ZKTeco, Hikvision, API, fichier), présence par service et par employé, validation journalière et clôture mensuelle, congés et absences.",
    reglages: () => (
      <div className="cartes-param">
        <div className="carte">
          <h2>Mise en route</h2>
          <Link to="/rh/parametres">1. Fiche employeur, règles de présence, services, fonctions, types d'absence</Link>
          <Link to="/rh/presence/horaires">2. Horaires, plannings types (semaine ou rotation) et jours fériés</Link>
          <Link to="/rh/employes/nouveau">3. Employés : fiche complète, planning, code pointeuse, contrat</Link>
          <Link to="/rh/presence/pointeuses">4. Pointeuses : liaison, envoi des employés, collecte des pointages</Link>
          <Link to="/rh/presence/jour">5. Présence : correction, validation journalière, clôture mensuelle</Link>
          <Link to="/parametrage/numerotation">Numérotation des contrats (CT) et des demandes de congé (DA)</Link>
          <Link to="/utilisateurs">Droits : modules « RH », « RH : présence », « RH : congés » dans les profils</Link>
        </div>
      </div>
    ) },
  { cle: "fabricationActive", titre: "Fabrication (production)", icone: "fabrication",
    resume: "Nomenclatures et gammes, postes de travail, ordres de fabrication : consommation des composants en stock, pointage des temps, frais réels, coût de revient réel du produit fini.",
    reglages: () => (
      <div className="cartes-param">
        <div className="carte">
          <h2>Mise en route</h2>
          <Link to="/fabrication/postes">1. Postes de travail : coûts horaires machine et main-d'œuvre, capacité</Link>
          <Link to="/fabrication/nomenclatures">2. Nomenclatures : composants (articles de base) et gamme opératoire</Link>
          <Link to="/fabrication/ordres/nouveau">3. Ordre de fabrication : confirmer, démarrer, pointer, terminer</Link>
          <Link to="/parametrage/numerotation">Numérotation des ordres (OF)</Link>
          <Link to="/utilisateurs">Droits : module « Fabrication » dans les profils</Link>
        </div>
      </div>
    ) },
  { cle: "joFotaraActive", titre: "Facture électronique — JoFotara (Jordanie)", icone: "efacture",
    resume: "Système national de facturation de l'ISTD : XML UBL 2.1 (factures 388, avoirs 381), compteur ICV, envoi par l'API JoFotara, QR code imprimé sur la facture.",
    reglages: (b, o) => <div className="form-grille"><JoFotaraReglages b={b} o={o} /></div> },
  { cle: "efactureActive", titre: "Facture électronique — El Fatoora (TTN, Tunisie)", icone: "efacture",
    resume: "Génération TEIF, signature, envoi et suivi des factures sur la plateforme TTN, QR code sur les impressions.",
    reglages: (b, o, set) => <div className="form-grille"><EfactureReglages b={b} o={o} set={set} /></div> },
  { cle: "caisseActive", titre: "Caisse", icone: "caisse",
    resume: "Caisses par utilisateur (titulaire et partage), espèces des règlements et paiements, transferts caisse ↔ banque, clôtures avec billetage.",
    reglages: () => (
      <div className="cartes-param">
        <div className="carte">
          <h2>Paramétrage de la caisse</h2>
          <Link to="/parametrage/caisses">Caisses : titulaire, utilisateurs partagés, solde d'ouverture, plafond</Link>
          <Link to="/parametrage/comptes-banque">Comptes bancaires de la société (versements et retraits)</Link>
          <Link to="/parametrage/modes-paiement">Modes de paiement : cochez « Espèces (caisse) »</Link>
          <Link to="/parametrage/numerotation">Numérotation des pièces de caisse et des transferts</Link>
        </div>
      </div>) },
  { cle: "posActive", titre: "Point de vente (POS) et reçu de caisse", icone: "pos",
    resume: "Vente au comptoir en TTC : douchette, tuiles par famille, paiement multiple avec rendu, reçu thermique paramétrable, rapport Z.",
    reglages: (b, o) => <ReglagesPos b={b} o={o} /> },
  { cle: "etiquettesActive", titre: "Étiquettes articles", icone: "etiquette",
    resume: "Étiquettes de prix et de code-barres sur planche A4 ou rouleau, depuis la liste des articles ou une réception.",
    reglages: () => <ReglagesEtiquettes /> },
  { cle: "bordereauChequesActive", titre: "Bordereaux de remise de chèques", icone: "cheque",
    resume: "Regroupe les chèques reçus des clients sur un bordereau numéroté à déposer à la banque, puis suivi du crédit en compte.",
    reglages: () => <LiensBordereaux cheques /> },
  { cle: "bordereauTraitesActive", titre: "Bordereaux de remise de traites", icone: "traite",
    resume: "Remise des traites clients à l'encaissement par bordereau ; au crédit, les traites passent payées avec leur règlement.",
    reglages: () => <LiensBordereaux /> },
  { cle: "contratsActive", titre: "Gestion des contrats", icone: "contrat",
    resume: "Contrats clients, fournisseurs et partenaires : rédaction à partir de modèles et de clauses types, revue et approbation, signature, avenants, échéances et obligations, préavis, tacite reconduction, résiliation, facturation périodique et pièces jointes.",
    reglages: (b) => <ReglagesContrats b={b} /> },
  { cle: "communicationActive", titre: "Communication — emails et SMS", icone: "message",
    resume: "Emails (SMTP) et SMS (SMS Gate ou API HTTP d'un opérateur) aux clients, fournisseurs et prospects : envoi des devis, commandes, factures, livraisons et bons de commande, rappels de paiement manuels ou automatiques, modèles en français, anglais et arabe, journal des messages, brouillons préparés par l'assistant IA.",
    reglages: (b, o) => <ReglagesCommunication b={b} o={o} /> },
  { cle: "locationActive", titre: "Location de matériel", icone: "location",
    resume: "Contrats de location, bons de sortie et de retour, matériel chez les clients, facturation par période.",
    reglages: (b) => <ReglagesLocation b={b} /> },
  { cle: "tejActif", titre: "Certificats de retenue — plateforme TEJ (Tunisie)", icone: "envoi",
    resume: "Export XML des certificats de retenue à la source et suivi des dépôts sur la plateforme TEJ.",
    reglages: (b) => (
      <div className="form-grille">
        <Field label="Catégorie du déclarant"><select {...b.select("tejCategorieContribuable", false)}><option value="PM">PM — personne morale</option><option value="PP">PP — personne physique</option></select></Field>
        <Field label="Version du schéma TEJ"><input {...b.text("tejVersionSchema")} /></Field>
        <p className="large aide">Renseignez le code TEJ de chaque taux (Paramétrage › Retenues à la source) et déposez le XSD officiel (jibaya.tn) sous teif/TEJ.xsd pour contrôler les fichiers.</p>
      </div>) },
];

/** Administration › Modules : activation, désactivation et réglages des modules optionnels. */
export function ParamModules() {
  const [o, setO] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);
  const [choisi, setChoisi] = useState(MODULES_ACTIVABLES[0].cle);
  useEffect(() => { api.get("/param/generaux").then(setO).catch((e) => setErr(e.message)); }, []);
  if (!o) return <Erreur msg={err} />;
  const b = bind(o, setO);
  const m = MODULES_ACTIVABLES.find((x) => x.cle === choisi)!;
  async function enregistrer(nouveau = o, message = "Enregistré.") {
    const r = await action(() => api.put("/param/generaux", nouveau), setErr);
    if (r) { setO(r); setOk(message); invaliderListes(); }
  }
  async function basculer(x: ModuleActivable) {
    const actif = !o[x.cle];
    if (!actif && !confirm(`Désactiver le module « ${x.titre} » ? Ses écrans disparaissent du menu ; les données sont conservées.`)) return;
    setChoisi(x.cle);
    await enregistrer({ ...o, [x.cle]: actif }, actif ? `Module « ${x.titre} » activé.` : `Module « ${x.titre} » désactivé.`);
  }
  return (
    <>
      <PageHeader titre="Modules">
        <Link className="btn" to="/parametrage">← Paramétrage</Link>
      </PageHeader>
      <Info>Activez uniquement les modules utiles : un module désactivé disparaît du menu et de la saisie, ses données sont conservées et réapparaissent à la réactivation.</Info>
      <Erreur msg={err} />
      {ok && <div className="alerte info">{ok}</div>}
      <div className="modules-grille">
        <div className="modules-liste">
          {MODULES_ACTIVABLES.map((x) => (
            <div key={x.cle} className={`module-carte${x.cle === choisi ? " choisi" : ""}${o[x.cle] ? " actif" : ""}`} onClick={() => setChoisi(x.cle)}>
              <span className="module-icone"><Icone nom={x.icone} /></span>
              <div className="module-texte"><b>{x.titre}</b><small>{x.resume}</small></div>
              <label className="interrupteur" onClick={(e) => e.stopPropagation()} title={o[x.cle] ? "Désactiver" : "Activer"}>
                <input type="checkbox" checked={!!o[x.cle]} onChange={() => basculer(x)} /><span />
              </label>
            </div>
          ))}
        </div>
        <div className="carte module-reglages">
          <h2><Icone nom={m.icone} /> {m.titre} {o[m.cle] ? <Badge statut="Valide" libelle="Actif" /> : <Badge statut="Annule" libelle="Inactif" />}</h2>
          <p className="aide">{m.resume}</p>
          {!o[m.cle] ? (
            <div className="actions"><button className="btn primaire" onClick={() => basculer(m)}>Activer le module</button></div>
          ) : m.reglages && (
            <>
              {m.reglages(b, o, setO)}
              <div className="actions" style={{ marginTop: 14 }}>
                <span style={{ flex: 1 }} />
                <button className="btn primaire" onClick={() => enregistrer()}>Enregistrer les réglages</button>
              </div>
            </>
          )}
        </div>
      </div>
    </>
  );
}

function Radio({ o, set, k, v, titre, aide }: { o: any; set: (x: any) => void; k: string; v: any; titre: string; aide?: string }) {
  return (
    <label className="radio">
      <input type="radio" checked={o[k] === v} onChange={() => set({ ...o, [k]: v })} /> <b>{titre}</b>
      {aide && <small>{aide}</small>}
    </label>
  );
}

/** Réglages JoFotara : appareil lié (Client-Id, Secret-Key), source de revenu, régime, compteur ICV. */
function JoFotaraReglages({ b, o }: { b: ReturnType<typeof bind>; o: any }) {
  return (
    <div className="large efacture-reglages">
      <Info>Dans le portail JoFotara (portal.jofotara.gov.jo) : <b>Liaison d'appareil › Nouvelle liaison</b>, choisissez la source de revenu,
        puis recopiez ici le Client-Id et la Secret-Key. Le numéro fiscal (TIN) et le n° de taxe sur les ventes se règlent dans la fiche Société.</Info>
      <div className="form-grille">
        <Field label="Régime de déclaration">
          <select {...b.select("joFotaraRegime", false)}>
            <option value="Ventes">Ventes générales — enregistré à la taxe sur les ventes (012 / 022)</option>
            <option value="Revenu">Revenu — non enregistré à la taxe sur les ventes (011 / 021)</option>
            <option value="Special">Ventes spéciales — taxe spéciale (013 / 023)</option>
          </select>
        </Field>
        <Field label="Séquence de la source de revenu" aide="Affichée dans le portail JoFotara — « تسلسل مصدر الدخل »"><input {...b.text("joFotaraSequenceRevenu")} /></Field>
        <Field label="Client-Id"><input {...b.text("joFotaraClientId")} autoComplete="off" /></Field>
        <Field label="Secret-Key" aide="laisser « •••• » pour la conserver ; enregistrée chiffrée"><input type="password" autoComplete="new-password" {...b.text("joFotaraSecretKey")} /></Field>
        <Field label="Adresse de l'API" large><input {...b.text("joFotaraUrl")} /></Field>
        <Field label="Prochain compteur ICV" aide="ne recule jamais ; à avancer si un autre logiciel a déjà déclaré"><input {...b.num("joFotaraProchainIcv")} /></Field>
        <Field label="Seuil acheteur nommé (JOD)" aide="au-delà, nom de l'acheteur obligatoire même au comptant"><input {...b.num("joFotaraSeuilAcheteurNomme")} /></Field>
        <div className="field checks"><span>Envoi automatique</span><label><input {...b.check("joFotaraAutomatique")} /> Envoyer à JoFotara à la validation de chaque facture et avoir</label></div>
        <div className="field checks"><span>QR code sur la facture</span><label><input {...b.check("efactureQrImpression")} /> Imprimer le QR code JoFotara des factures acceptées</label></div>
        <Field label="Taille du QR code (mm)"><input {...b.num("efactureQrTailleMm")} /></Field>
      </div>
      <p className="aide">JoFotara n'a pas d'environnement de test : envoyez d'abord une facture de faible montant. Une réponse non concluante (délai, erreur réseau)
        laisse la pièce « envoyée » : vérifiez sur le portail puis renvoyez le même XML (même UUID, même ICV) ou constatez l'acceptation.</p>
    </div>
  );
}

/** Réglages El Fatoora, organisés comme le module Dolibarr « Facture électronique » (OxyPro). */
function EfactureReglages({ b, o, set }: { b: ReturnType<typeof bind>; o: any; set: (x: any) => void }) {
  const [err, setErr] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);
  const [fichier, setFichier] = useState<string | null>(null);
  const [mdp, setMdp] = useState("");
  return (
    <div className="large efacture-reglages">
      <Erreur msg={err} />
      {info && <Info>{info}</Info>}
      <div className="grille3">
        <div className="carte">
          <h3>Niveau de traitement</h3>
          <Radio o={o} set={set} k="efactureNiveau" v={1} titre="XML TEIF seulement" aide="L'ERP produit le XML ; la signature et le dépôt se font sur le portail El Fatoora." />
          <Radio o={o} set={set} k="efactureNiveau" v={2} titre="XML TEIF signé" aide="L'ERP produit le XML signé, à déposer sur le portail El Fatoora." />
          <Radio o={o} set={set} k="efactureNiveau" v={3} titre="Signé et envoyé à TTN" aide="Dépôt par le web service El Fatoora, puis référence TTN et QR code imprimés sur la facture." />
        </div>
        <div className="carte">
          <h3>Signature</h3>
          <Radio o={o} set={set} k="efactureSignature" v="CachetP12" titre="Certificat logiciel (.p12 / .pfx) sur le serveur" aide="L'ERP signe lui-même (certificat ci-dessous)." />
          <Radio o={o} set={set} k="efactureSignature" v="Externe" titre="Hors ERP : clé USB (DigiGO, TunTrust) ou signature mobile" aide="Téléchargez le XML, signez-le avec votre outil, puis importez le XML signé (une facture ou un lot)." />
        </div>
        <div className="carte">
          <h3>Abonnement El Fatoora</h3>
          <Radio o={o} set={set} k="efactureAbonnement" v="Aucun" titre="Pas encore abonné" aide="Génération et signature possibles ; envoi à TTN désactivé." />
          <Radio o={o} set={set} k="efactureAbonnement" v="Test" titre="Phase de test d'intégration" aide="Envois vers l'adresse de test indiquée par TTN." />
          <Radio o={o} set={set} k="efactureAbonnement" v="Production" titre="Production" />
        </div>
      </div>
      <div className="form-grille">
        <Field label="Factures concernées">
          <select {...b.select("efacturePerimetre", false)}>
            <option value="Tous">Toutes les factures</option><option value="Entreprises">Seulement les entreprises (client avec matricule fiscal)</option>
            <option value="Manuel">À la demande</option>
          </select>
        </Field>
        <div className="field checks"><span>Traitement automatique</span><label><input {...b.check("efactureAutomatique")} /> À la validation d'une facture concernée, lancer le traitement réglé</label></div>
        <Field label="Rôle du signataire"><input {...b.text("efactureRole")} /></Field>
        <div className="field checks"><span>Observation</span><label><input {...b.check("efactureNotePublique")} /> Transmettre l'objet et les notes de la facture</label></div>
        <Field label="Version TEIF"><input {...b.text("efactureVersionTeif")} /></Field>
      </div>

      {o.efactureSignature === "CachetP12" && (
        <div className="carte">
          <h3>Certificat</h3>
          {o.efactureCertSujet
            ? <p>Certificat enregistré : <b>{o.efactureCertSujet}</b> — émis par {o.efactureCertEmetteur} — valable jusqu'au <b>{date(o.efactureCertFin?.slice(0, 10))}</b>
                {" "}<button className="btn petit danger d-supprimer" onClick={async () => { if (await action(() => api.del("/param/certificat").then(() => true), setErr, "Supprimer le certificat enregistré ?")) set({ ...o, efactureCertSujet: null, efactureCertFin: null, efactureCertEmetteur: null }); }}>Supprimer</button></p>
            : <p className="aide">Aucun certificat enregistré.</p>}
          <div className="form-grille">
            <Field label="Fichier .p12 / .pfx"><input type="file" accept=".p12,.pfx" onChange={(e) => {
              const f = e.target.files?.[0]; if (!f) return;
              const r = new FileReader(); r.onload = () => setFichier(r.result as string); r.readAsDataURL(f);
            }} /></Field>
            <Field label="Mot de passe"><input type="password" autoComplete="new-password" value={mdp} onChange={(e) => setMdp(e.target.value)} /></Field>
            <Field label=" "><button className="btn" disabled={!fichier} onClick={async () => {
              const r = await action(() => api.post("/param/certificat", { fichierBase64: fichier, motDePasse: mdp }), setErr);
              if (r) { setInfo(`Certificat vérifié et enregistré (chiffré) : ${r.sujet}, valable jusqu'au ${date(r.fin?.slice(0, 10))}.`); setMdp(""); setFichier(null);
                set({ ...o, efactureCertSujet: r.sujet, efactureCertEmetteur: r.emetteur, efactureCertFin: r.fin }); }
            }}>Vérifier et enregistrer</button></Field>
          </div>
          <div className="form-grille">
            <Field label="Politique de signature (OID)"><input {...b.text("efacturePolitiqueId")} /></Field>
            <Field label="Empreinte SHA-256 de la politique"><input {...b.text("efacturePolitiqueHash")} /></Field>
            <Field label="URI de la politique" large><input {...b.text("efacturePolitiqueUri")} /></Field>
          </div>
        </div>
      )}

      {o.efactureNiveau === 3 && (
        <div className="carte">
          <h3>TTN / El Fatoora (web service)</h3>
          <div className="form-grille">
            <Field label="Adresse du service — production" large><input {...b.text("efactureUrlProduction")} /></Field>
            <Field label="Adresse du service — test" large><input {...b.text("efactureUrlTest")} placeholder="Adresse de test indiquée par TTN" /></Field>
            <Field label="Identifiant"><input {...b.text("efactureLogin")} autoComplete="off" /></Field>
            <Field label="Mot de passe" aide="laisser « •••• » pour le conserver"><input type="password" autoComplete="new-password" {...b.text("efactureMotDePasse")} /></Field>
            <Field label="Matricule fiscal du compte" aide="vide = matricule de la société"><input {...b.text("efactureIdentifiantTtn")} /></Field>
            <Field label="Relevé des statuts (minutes)"><input {...b.num("efactureIntervalleConsultationMin")} /></Field>
          </div>
          <p className="aide">TTN n'accepte en général que les appels venant de l'adresse IP déclarée à l'adhésion : déclarez celle du serveur de l'ERP.
            Enregistrez avant de tester.</p>
          <button className="btn" onClick={async () => { const r = await action(() => api.post("/efactures/tester-connexion"), setErr); if (r) setInfo(r.message); }}>Tester la connexion</button>
        </div>
      )}

      <div className="form-grille">
        <div className="field checks"><span>QR code sur la facture</span><label><input {...b.check("efactureQrImpression")} /> Imprimer la référence TTN et le QR code (CEV) des factures validées par TTN</label></div>
        <Field label="Taille du QR code (mm)"><input {...b.num("efactureQrTailleMm")} /></Field>
      </div>
    </div>
  );
}

/** Lit un fichier image en data URL (taille maximale en Ko). */
function lireImage(f: File | undefined, maxKo: number, ok: (url: string) => void, err: (m: string) => void) {
  if (!f) return;
  if (f.size > maxKo * 1024) { err(`Image trop lourde : ${maxKo >= 1024 ? `${maxKo / 1024} Mo` : `${maxKo} Ko`} au plus.`); return; }
  const r = new FileReader();
  r.onload = () => ok(r.result as string);
  r.readAsDataURL(f);
}

const THEMES: { code: string; nom: string; desc: string; c: Record<string, string> }[] = [
  { code: "classique", nom: "Classique", desc: "Clair, menu bleu nuit et accent turquoise",
    c: { rail: "#142334", menu: "#142334", trait: "#aebbcf", on: "#63d6ce", fond: "#f5f7fa", carte: "#ffffff", bord: "#e4e9f0", btn: "#087f8c" } },
  { code: "premium", nom: "Premium", desc: "Clair et sobre, menu ardoise, accent bleu ciel",
    c: { rail: "#020617", menu: "#0f172a", trait: "#94a3b8", on: "#38bdf8", fond: "#f8fafc", carte: "#ffffff", bord: "#e2e8f0", btn: "#0f172a" } },
  { code: "bandeau", nom: "Bandeau", desc: "Modules en barre horizontale en haut, sous-menus à gauche, fond blanc",
    c: { rail: "#263c5c", menu: "#ffffff", trait: "#c7ccd4", on: "#23899a", fond: "#ffffff", carte: "#ffffff", bord: "#dfe2e7", btn: "#8b6aa8", haut: "#263c5c" } },
  { code: "minuit", nom: "Minuit", desc: "Sombre bleu nuit, accents bleu et violet",
    c: { rail: "#0b1120", menu: "#111827", trait: "#94a3b8", on: "#60a5fa", fond: "#0b1120", carte: "#111827", bord: "#1f2937", btn: "linear-gradient(135deg, #3b82f6, #6366f1)" } },
];

/** Nom et icône de l'application (onglet du navigateur, menu) et page de connexion. */
export function ParamApparence() {
  const [o, setO] = useState<any>(null);
  const [soc, setSoc] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState(false);
  useEffect(() => {
    // Un aperçu en cours (thème choisi mais pas encore enregistré) est repris : changer de disposition remonte la page
    api.get("/param/apparence").then((r) => setO({ ...r, ...(apercuEnCours() ?? {}) })).catch((e) => setErr(e.message));
    api.get("/param/societe").then(setSoc).catch(() => setSoc({}));
    // En quittant la page, l'aperçu non enregistré est annulé (pas quand la page est seulement remontée par le changement de disposition)
    return () => { setTimeout(() => { if (!window.location.pathname.startsWith("/parametrage/apparence")) rafraichirApparence(); }, 0); };
  }, []);
  if (!o) return <Erreur msg={err} />;
  const b = bind(o, (n: any) => { setO(n); setOk(false); });
  const set = (n: any) => { setO({ ...o, ...n }); setOk(false); };
  const s = soc ?? {};
  // Aperçu : mêmes règles que le serveur (seules les coordonnées cochées sont publiées)
  const apercu: Apparence = {
    ...o,
    societe: {
      logo: o.connexionLogo ? s.logoBase64 : null, raisonSociale: o.connexionRaisonSociale ? s.raisonSociale : null,
      adresse: o.connexionAdresse ? [s.adresse, s.codePostal, s.ville].filter(Boolean).join(" ") : null,
      telephone: o.connexionTelephone ? s.telephone : null, email: o.connexionEmail ? s.email : null, siteWeb: o.connexionSiteWeb ? s.siteWeb : null,
      matriculeFiscal: o.connexionMatriculeFiscal ? s.matriculeFiscal : null, registreCommerce: o.connexionRegistreCommerce ? s.registreCommerce : null,
    },
  };
  const coord: [string, string, string | undefined][] = [
    ["connexionLogo", "Logo", s.logoBase64 ? "✓" : undefined], ["connexionRaisonSociale", "Raison sociale", s.raisonSociale],
    ["connexionAdresse", "Adresse", [s.adresse, s.codePostal, s.ville].filter(Boolean).join(" ")], ["connexionTelephone", "Téléphone", s.telephone],
    ["connexionEmail", "E-mail", s.email], ["connexionSiteWeb", "Site web", s.siteWeb],
    ["connexionMatriculeFiscal", "Matricule fiscal", s.matriculeFiscal], ["connexionRegistreCommerce", "Registre de commerce", s.registreCommerce],
  ];
  async function enregistrer() {
    const r = await action(() => api.put("/param/apparence", o), setErr);
    if (r) { setO(r); setOk(true); await rafraichirApparence(); }
  }
  return (
    <>
      <PageHeader titre="Apparence et page de connexion">
        <Link className="btn" to="/parametrage">← Paramétrage</Link>
        <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
      </PageHeader>
      <Erreur msg={err} />
      {ok && <Info>Enregistré : le thème, le nom, l'icône et la page de connexion sont à jour.</Info>}
      <div className="carte" id="theme">
        <h2>Thème de l'interface</h2>
        <div className="themes-choix">
          {THEMES.map((t) => (
            <button key={t.code} type="button" className={`theme-tuile${(o.theme || "classique") === t.code ? " choisi" : ""}`}
              onClick={() => { set({ theme: t.code }); apercuApparence({ theme: t.code }); }}>
              <div className={`theme-mini${t.c.haut ? " mini-haut" : ""}`} style={{ background: t.c.fond, border: `1px solid ${t.c.bord}` }}>
                {t.c.haut && <div className="m-haut" style={{ background: t.c.haut }}>{[0, 1, 2, 3, 4].map((i) => <i key={i} />)}</div>}
                <div className="m-menu" style={{ background: t.c.menu }}>
                  {[0, 1, 2, 3].map((i) => <i key={i} className={i === 1 ? "on" : ""} style={{ background: i === 1 ? t.c.on : t.c.trait }} />)}
                </div>
                <div className="m-corps">
                  <div className="m-kpis">{[0, 1, 2].map((i) => <span key={i} style={{ background: t.c.carte, border: `1px solid ${t.c.bord}` }} />)}</div>
                  <div className="m-table" style={{ background: t.c.carte, border: `1px solid ${t.c.bord}` }} />
                  <div className="m-btn" style={{ background: t.c.btn }} />
                </div>
              </div>
              <b>{t.nom}</b><div className="aide">{t.desc}</div>
            </button>
          ))}
        </div>
        <p className="aide">L'aperçu s'applique tout de suite à l'écran ; il ne vaut pour tous les utilisateurs qu'après « Enregistrer ». Une couleur de menu personnalisée (ci-dessous) remplace celle du thème.</p>
      </div>
      <div className="apparence-grille">
        <div>
          <div className="carte form-grille">
            <h3 className="large">Application (onglet du navigateur et menu)</h3>
            <Field label="Nom de l'application *" aide="En haut du menu et dans l'onglet"><input {...b.text("nomApplication")} maxLength={40} /></Field>
            <Field label="Sous-titre" aide="Sous le nom du module dans le menu"><input {...b.text("sousTitre")} maxLength={60} /></Field>
            <Field label="Titre de l'onglet" aide={`Vide = « ${titreOnglet({ ...apercu, titreOnglet: null })} »`} large><input {...b.text("titreOnglet")} maxLength={80} /></Field>
            <Field label="Icône (PNG, SVG, ICO — carrée, ≤ 300 Ko)" large>
              <div className="actions">
                <input type="file" accept="image/png,image/svg+xml,image/x-icon,image/jpeg,image/webp" onChange={(e) => lireImage(e.target.files?.[0], 300, (u) => set({ iconeBase64: u }), setErr)} />
                {o.iconeBase64 && <><img src={o.iconeBase64} alt="" style={{ width: 32, height: 32, objectFit: "contain" }} />
                  <button className="btn lien" onClick={() => set({ iconeBase64: null, iconeDansMenu: false })}>Retirer</button></>}
              </div>
            </Field>
            <div className="field checks"><span>Menu</span><label><input {...b.check("iconeDansMenu")} disabled={!o.iconeBase64} /> Afficher l'icône à la place du nom en haut du menu</label></div>
            <Field label="Couleur du menu">
              <div className="actions"><input type="color" value={o.couleurMenu || COULEUR_MENU_DEFAUT} onChange={(e) => set({ couleurMenu: e.target.value })} />
                <button className="btn lien" onClick={() => set({ couleurMenu: COULEUR_MENU_DEFAUT })}>Couleur d'origine</button></div>
            </Field>

            <h3 className="large">Page de connexion</h3>
            <Field label="Titre" aide="Vide = nom de l'application"><input {...b.text("connexionTitre")} maxLength={60} /></Field>
            <Field label="Position de la carte"><select {...b.select("connexionPosition")}>
              <option value="Centre">Au centre</option><option value="Gauche">À gauche</option><option value="Droite">À droite</option></select></Field>
            <Field label="Message d'accueil" large><textarea {...b.text("connexionMessage")} rows={2} placeholder="Bienvenue — connectez-vous avec votre identifiant." /></Field>
            <div className="field large checks"><span>Coordonnées de la société à afficher (<Link to="/parametrage/societe">modifier la fiche société</Link>)</span>
              <div className="coches-colonnes">
                {coord.map(([k, l, v]) => (
                  <label key={k} title={v ? "" : "Non renseigné dans la fiche société"}><input {...b.check(k)} /> {l}{!v && <small className="aide"> (vide)</small>}</label>
                ))}
              </div>
            </div>
            <Field label="Fond : couleur 1"><input type="color" value={o.connexionCouleur1 || "#0b2e28"} onChange={(e) => set({ connexionCouleur1: e.target.value })} /></Field>
            <Field label="Fond : couleur 2 (dégradé)"><input type="color" value={o.connexionCouleur2 || "#1a5a4d"} onChange={(e) => set({ connexionCouleur2: e.target.value })} /></Field>
            <Field label="Image de fond (JPG/PNG, ≤ 3 Mo) — remplace le dégradé" large>
              <div className="actions">
                <input type="file" accept="image/*" onChange={(e) => lireImage(e.target.files?.[0], 3072, (u) => set({ connexionImageBase64: u }), setErr)} />
                {o.connexionImageBase64 && <button className="btn lien" onClick={() => set({ connexionImageBase64: null })}>Retirer l'image</button>}
              </div>
            </Field>
          </div>
        </div>
        <div>
          <div className="aide" style={{ marginBottom: 6 }}>Aperçu de la page de connexion</div>
          <div className="apercu-connexion">
            <PageConnexion a={apercu} apercu>
              <div className="login-form">
                <label className="field"><span>Identifiant</span><input disabled /></label>
                <label className="field"><span>Mot de passe</span><input type="password" disabled /></label>
                <button className="btn primaire plein" disabled>Se connecter</button>
              </div>
            </PageConnexion>
          </div>
        </div>
      </div>
    </>
  );
}

/** Traites : modèle (LCN pré-imprimée ou cadre complet), réglages et calage des champs au millimètre. */
export function ParamTraites() {
  const [m, setM] = useState<any>(null);
  const [p, setP] = useState<any>(null);
  const [soc, setSoc] = useState<any>({});
  const [champs, setChamps] = useState<ChampTraite[]>(GABARIT_LCN);
  const [sel, setSel] = useState<string | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState(false);
  const [zoom, setZoom] = useState(1.3);
  useEffect(() => {
    api.get("/param/traite").then((x: any) => { setM(x); setChamps(gabarit(x.gabarit)); }).catch((e) => setErr(e.message));
    api.get("/param/generaux").then(setP).catch((e) => setErr(e.message));
    api.get("/param/societe").then(setSoc).catch(() => undefined);
  }, []);
  const choisi = champs.find((c) => c.id === sel) ?? null;
  const majChamp = (id: string, n: Partial<ChampTraite>) => { setChamps((cs) => cs.map((c) => (c.id === id ? { ...c, ...n } : c))); setOk(false); };
  // Flèches : déplacement fin du champ choisi (0,5 mm ; Maj = 0,1 mm)
  useEffect(() => {
    const f = (e: KeyboardEvent) => {
      if (!sel || (e.target as HTMLElement)?.closest("input, textarea, select")) return;
      const pasMm = e.shiftKey ? 0.1 : 0.5;
      const d = ({ ArrowLeft: [-pasMm, 0], ArrowRight: [pasMm, 0], ArrowUp: [0, -pasMm], ArrowDown: [0, pasMm] } as Record<string, number[]>)[e.key];
      if (!d) return;
      e.preventDefault();
      setChamps((cs) => cs.map((c) => (c.id === sel ? { ...c, x: Math.round((c.x + d[0]) * 10) / 10, y: Math.round((c.y + d[1]) * 10) / 10 } : c)));
      setOk(false);
    };
    window.addEventListener("keydown", f);
    return () => window.removeEventListener("keydown", f);
  }, [sel]);
  if (!m || !p) return <Erreur msg={err} />;
  const bm = bind(m, (n: any) => { setM(n); setOk(false); });
  const bp = bind(p, (n: any) => { setP(n); setOk(false); });
  const lcn = m.modele === "Lcn";
  async function enregistrer() {
    const r = await action(async () => {
      const t = await api.put<any>("/param/traite", { ...m, gabarit: serialiser(champs) });
      const g = await api.put<any>("/param/generaux", p);
      return [t, g];
    }, setErr);
    if (r) { setM(r[0]); setP(r[1]); setChamps(gabarit(r[0].gabarit)); setOk(true); invaliderListes(); }
  }
  const num = (v: string) => (v === "" || isNaN(Number(v)) ? 0 : Number(v));
  return (
    <>
      <PageHeader titre="Traites : modèle et calage">
        <Link className="btn" to="/parametrage">← Paramétrage</Link>
        <button className="btn" onClick={() => window.open("/impression/traites?essai=1", "_blank")} title="Traite fictive avec les réglages enregistrés">Imprimer un essai</button>
        <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
      </PageHeader>
      <Erreur msg={err} />
      {ok && <Info>Enregistré. Faites un essai sur une formule vierge pour vérifier le calage.</Info>}
      <div className="carte form-grille">
        <Field label="Modèle" large><select {...bm.select("modele")}>
          <option value="Lcn">Lettre de change normalisée — formule pré-imprimée de la banque (valeurs seules)</option>
          <option value="Libre">Traite complète avec son cadre — papier blanc</option>
        </select></Field>
        <Field label="Lieu de création" aide="Proposé à la génération des traites"><input {...bp.text("traiteLieuCreation")} /></Field>
        <Field label="Valeur en" aide="Ex. marchandises, prestations"><input {...bm.text("valeurEn")} /></Field>
        <div className="field checks"><span>Protestable</span><label><input {...bm.check("protestable")} /> Croix dans « Oui » (sinon dans « Non »)</label></div>
        <div className="field checks"><span>Montant</span><label><input {...bm.check("montantEtoiles")} /> Encadrer d'astérisques (***1 250,500***)</label></div>
        <Field label="Décalage horizontal (mm)" aide="Tout le gabarit, selon l'imprimante (+ = vers la droite)"><input {...bp.num("traiteDecalageXmm")} /></Field>
        <Field label="Décalage vertical (mm)" aide="+ = vers le bas"><input {...bp.num("traiteDecalageYmm")} /></Field>
        {lcn ? <>
          <Field label="Papier"><select {...bm.select("page")}><option value="Formule">Formule seule (page au format de la traite)</option><option value="A4">Formule posée en haut d'une feuille A4</option></select></Field>
          <Field label="Largeur × hauteur (mm)"><div className="actions"><input {...bm.num("largeurMm")} style={{ width: 80 }} /> × <input {...bm.num("hauteurMm")} style={{ width: 80 }} /></div></Field>
          <Field label="Scan de la formule vierge (calage, ≤ 3 Mo)" aide="Fond de l'éditeur ci-dessous ; imprimé seulement pour un essai sur papier blanc si coché" large>
            <div className="actions">
              <input type="file" accept="image/*" onChange={(e) => lireImage(e.target.files?.[0], 3072, (u) => { setM({ ...m, fondBase64: u }); setOk(false); }, setErr)} />
              {m.fondBase64 && <button className="btn lien" onClick={() => setM({ ...m, fondBase64: null, imprimerFond: false })}>Retirer le scan</button>}
              <label><input {...bm.check("imprimerFond")} disabled={!m.fondBase64} /> Imprimer aussi le scan (papier blanc)</label>
            </div>
          </Field>
        </> : <div className="field checks"><span>Cadre</span><label><input {...bp.check("traiteImprimerCadre")} /> Imprimer le cadre et les intitulés (sinon valeurs seules)</label></div>}
      </div>
      {lcn && (
        <>
          <div className="actions" style={{ margin: "14px 0 6px" }}>
            <b>Calage des champs</b>
            <span className="aide">Glissez un champ sur la formule, ou choisissez-le et déplacez-le avec les flèches (0,5 mm ; Maj + flèche : 0,1 mm). Traite fictive pour l'aperçu.</span>
            <span style={{ flex: 1 }} />
            <label className="aide">Zoom <input type="range" min={0.8} max={2} step={0.1} value={zoom} onChange={(e) => setZoom(Number(e.target.value))} /></label>
            <button className="btn" onClick={() => { if (confirm("Rétablir toutes les positions du gabarit standard ?")) { setChamps(GABARIT_LCN); setOk(false); } }}>Gabarit standard</button>
          </div>
          <div className="lcn-cadre carte">
            <div style={{ zoom }}>
              <TraiteLcn t={TRAITE_EXEMPLE} soc={soc} m={m} champs={champs} fond={m.fondBase64} selection={sel} onChoisir={setSel}
                onDeplacer={(id, x, y) => majChamp(id, { x, y })} />
            </div>
          </div>
          <table className="table compacte" style={{ marginTop: 12 }}>
            <thead><tr><th>Imprimé</th><th>Champ</th><th className="num">X (mm)</th><th className="num">Y (mm)</th><th className="num">Largeur / case (mm)</th><th className="num">Taille (pt)</th><th>Gras</th></tr></thead>
            <tbody>
              {champs.map((c) => (
                <tr key={c.id} className={sel === c.id ? "selection" : ""} onClick={() => setSel(c.id)}>
                  <td><input type="checkbox" checked={c.visible} onChange={(e) => majChamp(c.id, { visible: e.target.checked })} /></td>
                  <td><small className="aide">{c.groupe} · </small>{c.libelle}</td>
                  <td className="num"><input type="number" step={0.1} value={c.x} onChange={(e) => majChamp(c.id, { x: num(e.target.value) })} style={{ width: 70 }} /></td>
                  <td className="num"><input type="number" step={0.1} value={c.y} onChange={(e) => majChamp(c.id, { y: num(e.target.value) })} style={{ width: 70 }} /></td>
                  <td className="num">{c.pas != null
                    ? <input type="number" step={0.01} value={c.pas} onChange={(e) => majChamp(c.id, { pas: num(e.target.value) })} style={{ width: 70 }} title="Largeur d'une case" />
                    : <input type="number" step={1} value={c.l ?? ""} onChange={(e) => majChamp(c.id, { l: e.target.value === "" ? undefined : num(e.target.value) })} style={{ width: 70 }} />}</td>
                  <td className="num"><input type="number" step={0.5} value={c.taille} onChange={(e) => majChamp(c.id, { taille: num(e.target.value) || 9 })} style={{ width: 60 }} /></td>
                  <td><input type="checkbox" checked={!!c.gras} onChange={(e) => majChamp(c.id, { gras: e.target.checked })} /></td>
                </tr>
              ))}
            </tbody>
          </table>
          {choisi && <p className="aide">Champ choisi : <b>{choisi.libelle}</b> — X {choisi.x} mm, Y {choisi.y} mm.</p>}
        </>
      )}
    </>
  );
}

/** Comptes comptables du timbre fiscal (paramètres comptables), modifiables depuis les paramètres généraux. */
function ComptesTimbre() {
  const l = useListes();
  const peut = usePeut();
  const actif = !!l?.parametres?.comptabiliteActive && peut("comptabilite", "modifier");
  const { data, setData } = useLoad<any>(actif ? "/comptabilite/parametres" : null);
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState(false);
  if (!actif || !data) return null;
  return (
    <>
      <Field label="Compte du timbre sur ventes"><CompteSelect value={data.timbreVentes} natures={["Passif", "Actif"]} onChange={(v) => { setOk(false); setData({ ...data, timbreVentes: v ?? "" }); }} /></Field>
      <Field label="Compte du timbre sur achats"><CompteSelect value={data.timbreAchats} natures={["Charge", "Actif"]} onChange={(v) => { setOk(false); setData({ ...data, timbreAchats: v ?? "" }); }} /></Field>
      <div className="field"><span>&nbsp;</span>
        <button className="btn" type="button" onClick={async () => { if (await action(() => api.put("/comptabilite/parametres", data), setErr)) setOk(true); }}>Enregistrer les comptes du timbre</button>
        {ok && <small className="positif"> Comptes enregistrés.</small>}<Erreur msg={err} />
      </div>
    </>
  );
}
