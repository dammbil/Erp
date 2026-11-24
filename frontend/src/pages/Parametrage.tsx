import { useEffect, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { api } from "../api";
import { Erreur, Field, Info, Modal, Options, PageHeader, action, bind, invaliderListes, useListes, useLoad } from "../ui";

type Champ = { k: string; l: string; t?: "text" | "num" | "bool" | "date" | "select"; opts?: [string, string][]; ref?: string; refLabel?: string };
type Table = { titre: string; url: string; champs: Champ[]; aide?: string; groupe: string };

const TABLES: Record<string, Table> = {
  tva: { groupe: "Fiscalité", titre: "Taux de TVA", url: "/param/tva", champs: [
    { k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "taux", l: "Taux %", t: "num" }, { k: "parDefaut", l: "Par défaut", t: "bool" }, { k: "actif", l: "Actif", t: "bool" }] },
  retenues: { groupe: "Fiscalité", titre: "Retenues à la source", url: "/param/retenues",
    aide: "Le seuil s'apprécie sur le TTC de la facture (0 = toujours). La base indique sur quoi s'applique le taux. Le code TEJ (ex. RS1_000001) est celui de la nomenclature des opérations du cahier des charges TEJ : obligatoire pour l'export.",
    champs: [{ k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "taux", l: "Taux %", t: "num" }, { k: "seuil", l: "Seuil TTC", t: "num" },
      { k: "base", l: "Base", t: "select", opts: [["TTC", "TTC"], ["HT", "HT"], ["TVA", "Montant de TVA"]] }, { k: "codeTej", l: "Code opération TEJ" }, { k: "actif", l: "Actif", t: "bool" }] },
  "regimes-fiscaux": { groupe: "Fiscalité", titre: "Régimes fiscaux", url: "/param/regimes-fiscaux", champs: [
    { k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "exonereTva", l: "Exonéré / suspendu TVA", t: "bool" },
    { k: "exonereTimbre", l: "Exonéré du timbre", t: "bool" }, { k: "mentionFacture", l: "Mention sur facture" }, { k: "actif", l: "Actif", t: "bool" }] },
  "modes-paiement": { groupe: "Paiement", titre: "Modes de paiement", url: "/param/modes-paiement", champs: [
    { k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "genereTraite", l: "Génère des traites", t: "bool" },
    { k: "nbEcheances", l: "Nb échéances", t: "num" }, { k: "intervalleJours", l: "Intervalle (j)", t: "num" },
    { k: "necessiteReference", l: "Référence obligatoire", t: "bool" }, { k: "codeTeif", l: "Code TEIF" }, { k: "actif", l: "Actif", t: "bool" }] },
  "conditions-paiement": { groupe: "Paiement", titre: "Conditions de paiement", url: "/param/conditions-paiement", champs: [
    { k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "jours", l: "Jours", t: "num" }, { k: "finDeMois", l: "Fin de mois", t: "bool" }, { k: "actif", l: "Actif", t: "bool" }] },
  banques: { groupe: "Paiement", titre: "Banques", url: "/param/banques", aide: "Le code correspond aux 2 premiers chiffres du RIB.", champs: [
    { k: "code", l: "Code RIB" }, { k: "nom", l: "Nom" }, { k: "sigle", l: "Sigle" }, { k: "bic", l: "BIC" }, { k: "actif", l: "Actif", t: "bool" }] },
  "regles-remise": { groupe: "Ventes", titre: "Règles de remise", url: "/param/regles-remise",
    aide: "Appliquées automatiquement à la saisie des lignes. Non cumulable : la plus forte des remises l'emporte. Cumulable : appliquée en cascade après la remise client.",
    champs: [{ k: "libelle", l: "Libellé" }, { k: "cible", l: "Cible", t: "select", opts: [["Tous", "Tous"], ["Tier", "Un client"], ["Famille", "Une famille"], ["Article", "Un article"]] },
      { k: "tierId", l: "Client (id)", t: "num" }, { k: "familleId", l: "Famille", t: "select", ref: "familles" }, { k: "articleId", l: "Article (id)", t: "num" },
      { k: "quantiteMin", l: "Qté min.", t: "num" }, { k: "taux", l: "Remise %", t: "num" }, { k: "dateDebut", l: "Du", t: "date" }, { k: "dateFin", l: "Au", t: "date" },
      { k: "cumulable", l: "Cumulable", t: "bool" }, { k: "priorite", l: "Priorité", t: "num" }, { k: "actif", l: "Actif", t: "bool" }] },
  unites: { groupe: "Ventes", titre: "Unités", url: "/param/unites", champs: [
    { k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "codeTeif", l: "Code unité TEIF" }] },
  "motifs-ajustement": { groupe: "Stock", titre: "Motifs d'ajustement", url: "/param/motifs-ajustement", champs: [
    { k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "actif", l: "Actif", t: "bool" }] },
  "formes-juridiques": { groupe: "Tiers", titre: "Formes juridiques", url: "/param/formes-juridiques", champs: [
    { k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "typePersonne", l: "Type", t: "select", opts: [["Physique", "Personne physique"], ["Morale", "Personne morale"]] }, { k: "actif", l: "Actif", t: "bool" }] },
  sequences: { groupe: "Système", titre: "Numérotation", url: "/param/sequences",
    aide: "Jetons du format : {P} préfixe, {AAAA} année, {AA} année sur 2 chiffres, {MM} mois, {N:5} numéro sur 5 chiffres.",
    champs: [{ k: "code", l: "Code" }, { k: "libelle", l: "Libellé" }, { k: "prefixe", l: "Préfixe" }, { k: "format", l: "Format" },
      { k: "prochainNumero", l: "Prochain n°", t: "num" }, { k: "razAnnuelle", l: "RAZ annuelle", t: "bool" }, { k: "anneeCourante", l: "Année en cours", t: "num" }] },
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
          <Link to="/parametrage/generaux">Paramètres généraux (timbre, remises, stock, traites, facture électronique)</Link>
          <Link to="/utilisateurs">Utilisateurs et dépôts affectés</Link>
        </div>
        <div className="carte">
          <h2>Articles & stock</h2>
          <Link to="/stock/familles">Familles d'articles</Link>
          <Link to="/stock/attributs">Attributs de variantes (taille, couleur…)</Link>
          <Link to="/stock/depots">Dépôts et zones</Link>
          <Link to="/parametrage/motifs-ajustement">Motifs d'ajustement</Link>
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
    if (c.ref) return l?.[c.ref]?.find((x: any) => x.id === v)?.libelle ?? "";
    return v;
  };
  async function save() {
    const r = await action(() => (edit.id ? api.put(`${cfg.url}/${edit.id}`, edit) : api.post(cfg.url, edit)), setErr);
    if (r) { setEdit(null); invaliderListes(); reload(); }
  }
  async function del() {
    if (await action(() => api.del(`${cfg.url}/${edit.id}`).then(() => true), setErr, "Supprimer cet élément ?")) { setEdit(null); invaliderListes(); reload(); }
  }
  const defauts = Object.fromEntries(cfg.champs.map((c) => [c.k, c.t === "bool" ? c.k === "actif" : c.t === "num" ? 0 : c.opts ? c.opts[0][0] : c.t === "select" || c.t === "date" ? null : ""]));
  return (
    <>
      <PageHeader titre={cfg.titre}>
        <Link className="btn" to="/parametrage">← Paramétrage</Link>
        <button className="btn primaire" onClick={() => { setErr(null); setEdit({ id: 0, ...defauts }); }}>+ Ajouter</button>
      </PageHeader>
      {cfg.aide && <Info>{cfg.aide}</Info>}
      <Erreur msg={error} />
      <table className="table">
        <thead><tr>{cfg.champs.map((c) => <th key={c.k}>{c.l}</th>)}</tr></thead>
        <tbody>
          {data?.map((x) => (
            <tr key={x.id} className="clic" onClick={() => { setErr(null); setEdit(x); }}>
              {cfg.champs.map((c) => <td key={c.k}>{affiche(c, x[c.k])}</td>)}
            </tr>
          ))}
        </tbody>
      </table>
      {edit && (
        <Modal titre={cfg.titre} onClose={() => setEdit(null)}>
          <Erreur msg={err} />
          <ChampsForm champs={cfg.champs} obj={edit} set={setEdit} listes={l} />
          <div className="modal-actions">
            {edit.id > 0 && <button className="btn danger" onClick={del}>Supprimer</button>}
            <button className="btn" onClick={() => setEdit(null)}>Annuler</button>
            <button className="btn primaire" onClick={save}>Enregistrer</button>
          </div>
        </Modal>
      )}
    </>
  );
}

function ChampsForm({ champs, obj, set, listes }: { champs: Champ[]; obj: any; set: (o: any) => void; listes: any }) {
  const b = bind(obj, set);
  return (
    <div className="form-grille">
      {champs.map((c) => {
        if (c.t === "bool") return <div key={c.k} className="field checks"><span>{c.l}</span><label><input {...b.check(c.k)} /> Oui</label></div>;
        if (c.t === "num") return <Field key={c.k} label={c.l}><input {...b.num(c.k)} /></Field>;
        if (c.t === "date") return <Field key={c.k} label={c.l}><input {...b.date(c.k)} /></Field>;
        if (c.opts) return <Field key={c.k} label={c.l}><select {...b.select(c.k, false)}>{c.opts.map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select></Field>;
        if (c.ref) return <Field key={c.k} label={c.l}><select {...b.select(c.k)}><Options items={listes?.[c.ref]} /></select></Field>;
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
        <Field label="Matricule fiscal" aide="1234567A/A/M/000 — obligatoire pour la facture électronique"><input {...b.text("matriculeFiscal")} /></Field>
        <Field label="Registre de commerce"><input {...b.text("registreCommerce")} /></Field>
        <Field label="Adresse" large><input {...b.text("adresse")} /></Field>
        <Field label="Code postal"><input {...b.text("codePostal")} /></Field>
        <Field label="Ville"><input {...b.text("ville")} /></Field>
        <Field label="Pays (ISO)"><input {...b.text("pays")} maxLength={2} /></Field>
        <Field label="Téléphone"><input {...b.text("telephone")} /></Field>
        <Field label="E-mail"><input {...b.text("email")} /></Field>
        <Field label="Site web"><input {...b.text("siteWeb")} /></Field>
        <Field label="Banque"><input {...b.text("banque")} /></Field>
        <Field label="RIB"><input {...b.text("rib")} /></Field>
        <Field label="IBAN"><input {...b.text("iban")} /></Field>
        <Field label="Devise"><input {...b.text("devise")} maxLength={3} /></Field>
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
    <FormeUnique url="/param/generaux" titre="Paramètres généraux" champs={(b, o) => (
      <>
        <h3 className="large">Timbre fiscal</h3>
        <div className="field checks"><span>Timbre</span><label><input {...b.check("timbreActif")} /> Appliquer le timbre fiscal</label></div>
        <Field label="Montant du timbre"><input {...b.num("timbreMontant")} /></Field>
        <div className="field checks"><span>Avoirs</span><label><input {...b.check("timbreSurAvoir")} /> Timbre sur les avoirs</label></div>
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
        <div className="field checks"><span>Ventes</span><label><input {...b.check("factureMouvementeStock")} /> La validation d'une facture sort le stock</label></div>
        <div className="field checks"><span>Avoirs</span><label><input {...b.check("avoirReintegreStock")} /> La validation d'un avoir réintègre le stock</label></div>
        <div className="field checks"><span>Négatif</span><label><input {...b.check("stockAutoriserNegatif")} /> Autoriser le stock négatif (tous dépôts)</label></div>
        <div className="field checks"><span>Lots</span><label><input {...b.check("sortieFefo")} /> Sortie FEFO (expiration la plus proche) — sinon FIFO</label></div>
        <Field label="Alerte péremption (jours)"><input {...b.num("alerteExpirationJours")} /></Field>
        <h3 className="large">Impression des traites</h3>
        <Field label="Lieu de création"><input {...b.text("traiteLieuCreation")} /></Field>
        <div className="field checks"><span>Papier</span><label><input {...b.check("traiteImprimerCadre")} /> Imprimer le cadre (papier blanc)</label></div>
        <Field label="Décalage horizontal (mm)" aide="Calage sur traites pré-imprimées"><input {...b.num("traiteDecalageXmm")} /></Field>
        <Field label="Décalage vertical (mm)"><input {...b.num("traiteDecalageYmm")} /></Field>
        <h3 className="large">Facture électronique — El Fatoora (TTN)</h3>
        <div className="field large checks"><span>Module</span>
          <label><input {...b.check("efactureActive")} /> <b>Activer la facture électronique</b> (désactivé : aucun écran ni traitement El Fatoora)</label>
        </div>
        {o.efactureActive && <>
          <Field label="Mode de dépôt">
            <select {...b.select("efactureMode", false)}><option value="Manuel">Manuel (dépôt sur le portail El Fatoora)</option><option value="Api">API web service TTN (EDI)</option></select>
          </Field>
          <Field label="Signature">
            <select {...b.select("efactureSignature", false)}>
              <option value="CachetP12">Cachet électronique .p12 sur le serveur</option>
              <option value="CommandeExterne">Outil externe (commande serveur)</option>
              <option value="ImportManuel">Import du XML signé (DigiGo, TunTrust…)</option>
            </select>
          </Field>
          <Field label="Version TEIF"><input {...b.text("efactureVersionTeif")} /></Field>
          <Field label="Identifiant TTN (matricule déclaré à TTN)" aide="Vide = matricule fiscal de la société"><input {...b.text("efactureIdentifiantTtn")} /></Field>
          <div className="field checks"><span>Automatisation</span><label><input {...b.check("efactureAutomatique")} /> Générer, signer et envoyer à la validation de la facture</label></div>
          {o.efactureSignature === "CachetP12" && <>
            <Field label="Chemin du cachet .p12" aide="Ex. /app/teif/cachet.p12 (dossier teif/ monté dans le conteneur)"><input {...b.text("efactureP12Chemin")} /></Field>
            <Field label="Mot de passe du cachet"><input type="password" autoComplete="new-password" {...b.text("efactureP12MotDePasse")} /></Field>
          </>}
          <Field label="Politique de signature (identifiant)"><input {...b.text("efacturePolitiqueId")} /></Field>
          <Field label="Empreinte de la politique (base64)" aide="Fournie par TTN / TunTrust ; vide = non incluse"><input {...b.text("efacturePolitiqueHash")} /></Field>
          {o.efactureMode === "Api" && <>
            <div className="field checks"><span>Environnement</span><label><input {...b.check("efactureProduction")} /> Production (décoché = test / sandbox)</label></div>
            <Field label="URL du web service — test" large><input {...b.text("efactureUrlTest")} placeholder="URL fournie par TTN (WSDL sans ?wsdl)" /></Field>
            <Field label="URL du web service — production" large><input {...b.text("efactureUrlProduction")} /></Field>
            <Field label="Login TTN"><input {...b.text("efactureLogin")} autoComplete="off" /></Field>
            <Field label="Mot de passe TTN"><input type="password" autoComplete="new-password" {...b.text("efactureMotDePasse")} /></Field>
            <Field label="Espace de noms SOAP" aide="targetNamespace du WSDL TTN"><input {...b.text("efactureSoapNamespace")} /></Field>
            <Field label="Opération de dépôt"><input {...b.text("efactureOperationEnvoi")} /></Field>
            <Field label="Opération de consultation"><input {...b.text("efactureOperationConsultation")} /></Field>
            <Field label="Consultation automatique (minutes)"><input {...b.num("efactureIntervalleConsultationMin")} /></Field>
          </>}
        </>}
        <h3 className="large">Certificats de retenue à la source — plateforme TEJ</h3>
        <div className="field large checks"><span>Module</span>
          <label><input {...b.check("tejActif")} /> <b>Activer TEJ</b> : export XML des certificats et suivi des dépôts</label>
        </div>
        {o.tejActif && <>
          <Field label="Catégorie du déclarant"><select {...b.select("tejCategorieContribuable", false)}><option value="PM">PM — personne morale</option><option value="PP">PP — personne physique</option></select></Field>
          <Field label="Version du schéma TEJ"><input {...b.text("tejVersionSchema")} /></Field>
          <p className="large aide">Renseignez le code TEJ de chaque taux (Paramétrage › Retenues à la source) et déposez le XSD officiel (jibaya.tn) sous teif/TEJ.xsd pour contrôler les fichiers.</p>
        </>}
      </>
    )} />
  );
}
