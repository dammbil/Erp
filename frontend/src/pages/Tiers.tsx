import BarreFiltres, { ChampFiltre, parametres, useFiltres } from "../components/BarreFiltres";
import { BoutonMessage } from "../components/EnvoiMessage";
import Icone from "../components/Icone";
import ArticlePicker from "../components/ArticlePicker";
import CompteSelect from "../components/CompteSelect";
import { useEffect, useState } from "react";
import { Link, useLocation, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import { STATUTS_DOC, TYPES_ID, date, money } from "../format";
import CodeAuto from "../components/CodeAuto";
import SelectGouvernorat from "../components/SelectGouvernorat";
import { Badge, Erreur, Field, Info, Options, PageHeader, Pagination, action, bind, useListes, useLoad } from "../ui";

const TITRES: Record<string, string> = { client: "Clients", fournisseur: "Fournisseurs", prospect: "Prospects", multi: "Tiers à plusieurs rôles" };

/** Pastilles des rôles d'un tiers (un même tiers peut être client, fournisseur et prospect). */
export function Roles({ t }: { t: any }) {
  return (
    <span className="puces">
      {t.estClient && <span className="badge b-bleu">Client</span>}
      {t.estFournisseur && <span className="badge b-orange">Fournisseur</span>}
      {t.estProspect && <span className="badge b-gris">Prospect</span>}
    </span>
  );
}

export function TiersList() {
  const [f, setF] = useFiltres();
  const type = f.type ?? "";
  const [page, setPage] = useState(1);
  const { data, error } = useLoad(`/tiers${qs({ ...parametres(f), page })}`, []);
  useEffect(() => setPage(1), [f]);
  const champs: ChampFiltre[] = [
    { type: "texte", cle: "code", label: "Code" },
    { type: "texte", cle: "q", label: "Recherche", placeholder: "Nom, numéro fiscal, téléphone, e-mail…", large: true },
    { type: "select", cle: "type", label: "Rôle", tous: "Tous les rôles", options: [["client", "Clients"], ["fournisseur", "Fournisseurs"], ["prospect", "Prospects"], ["multi", "Plusieurs rôles"]] },
    { type: "texte", cle: "ville", label: "Ville" },
    { type: "texte", cle: "gouvernorat", label: "Gouvernorat" },
    { type: "select", cle: "actif", label: "État", tous: "Actifs et inactifs", options: [["true", "Actifs"], ["false", "Inactifs"]] },
    { type: "case", cle: "bloque", label: "Bloqués" },
    { type: "case", cle: "soumisRetenue", label: "Soumis à retenue" },
  ];
  return (
    <>
      <PageHeader titre={TITRES[type] ?? "Tiers"}>
        <Link className="btn primaire d-creer" to={`/tiers/nouveau${type && type !== "multi" ? `?type=${type}` : ""}`}>+ Nouveau</Link>
      </PageHeader>
      <BarreFiltres champs={champs} f={f} setF={setF} />
      <Erreur msg={error} />
      <table className="table">
        <thead><tr><th>Code</th><th>Raison sociale / Nom</th><th>Rôles</th><th>Identifiant</th><th>Ville</th><th>Téléphone</th><th></th></tr></thead>
        <tbody>
          {data?.items.map((t: any) => (
            <tr key={t.id} className={t.actif ? "" : "inactif"}>
              <td><Link to={`/tiers/${t.id}`}>{t.code}</Link></td>
              <td>{t.raisonSociale} {t.prenom}</td>
              <td><Roles t={t} /></td>
              <td>{t.matriculeFiscal ?? t.identifiant}</td>
              <td>{t.ville}</td>
              <td>{t.telephone}</td>
              <td>{t.bloque && <Badge statut="Annule" libelle="Bloqué" />}{!t.actif && <Badge statut="Brouillon" libelle="Inactif" />}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {data && <Pagination page={page} total={data.total} taille={50} onPage={setPage} />}
    </>
  );
}

export const vide = (type: string | null) => ({
  id: 0, code: "", estClient: type !== "fournisseur" && type !== "prospect", estFournisseur: type === "fournisseur",
  estProspect: type === "prospect", raisonSociale: "", typeIdentifiant: "MatriculeFiscal", pays: "JO", soumisTimbre: false, timbreAchat: false,
  soumisRetenue: false, remisePct: 0, plafondEncours: 0, bloque: false, actif: true, contacts: [], comptes: [],
});

export function TierForm() {
  const { id } = useParams();
  const [sp] = useSearchParams();
  const nav = useNavigate();
  const l = useListes();
  const loc = useLocation();
  // Fiche préparée par l'assistant IA (création d'un tiers décrit en une phrase), à compléter avant l'enregistrement
  const [t, setT] = useState<any>(() => ({ ...vide(sp.get("type")), ...((loc.state as any)?.prefill ?? {}), id: 0 }));
  const [encours, setEncours] = useState<any>(null);
  const [onglet, setOnglet] = useState("general");
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);
  const b = bind(t, setT);
  const [doublons, setDoublons] = useState<any[]>([]);
  const sequenceCode = l?.parametres?.codificationTiers === "ParRole" ? (t.estClient ? "CLI" : t.estProspect ? "PRO" : "FRS") : "TIE";

  // Contrôle de doublon : un même tiers (même matricule fiscal / identifiant) ne se crée qu'une fois.
  useEffect(() => {
    const ident = t.typeIdentifiant === "MatriculeFiscal" ? t.matriculeFiscal : t.identifiant;
    if (!ident || ident.length < 5) { setDoublons([]); return; }
    const h = setTimeout(() => api.get(`/tiers/doublons${qs({ typeIdentifiant: t.typeIdentifiant, matriculeFiscal: t.matriculeFiscal, identifiant: t.identifiant, id: t.id })}`)
      .then(setDoublons).catch(() => setDoublons([])), 400);
    return () => clearTimeout(h);
  }, [t.typeIdentifiant, t.matriculeFiscal, t.identifiant, t.id]);

  async function changerRoles(roles: { client: boolean; fournisseur: boolean; prospect: boolean }, tierId = t.id) {
    const r = await action(() => api.post(`/tiers/${tierId}/roles`, roles), setErr);
    if (r && tierId === t.id) { setT({ ...t, estClient: r.estClient, estFournisseur: r.estFournisseur, estProspect: r.estProspect }); setOk("Rôles mis à jour."); }
    return r;
  }

  useEffect(() => {
    if (id) api.get(`/tiers/${id}`).then((r) => { setT(r.tier); setEncours(r.encours); }).catch((e) => setErr(e.message));
  }, [id]);

  async function enregistrer() {
    const r = await action(() => (t.id ? api.put(`/tiers/${t.id}`, t) : api.post("/tiers", t)), setErr);
    if (r) {
      setOk("Enregistré.");
      if (!t.id) nav(`/tiers/${r.id}`, { replace: true });
      else setT({ ...t, ...r, contacts: r.contacts ?? t.contacts, comptes: r.comptes ?? t.comptes });
    }
  }
  async function supprimer() {
    if (!window.confirm("Supprimer ce tiers ?")) return;
    try {
      const r = await api.del(`/tiers/${t.id}`);
      if (r?.message) { setOk(r.message); setT({ ...t, actif: false }); } else nav("/tiers");
    } catch (e: any) { setErr(e.message); }
  }

  const majListe = (k: "contacts" | "comptes", i: number, champ: string, v: any) =>
    setT({ ...t, [k]: t[k].map((x: any, j: number) => (j === i ? { ...x, [champ]: v } : x)) });
  const ajouter = (k: "contacts" | "comptes", o: any) => setT({ ...t, [k]: [...t[k], o] });
  const retirer = (k: "contacts" | "comptes", i: number) => setT({ ...t, [k]: t[k].filter((_: any, j: number) => j !== i) });

  const onglets = [["general", "Général"], ["fiscal", "Fiscalité & paiement"], ["contacts", `Contacts (${t.contacts.length})`],
    ["rib", `RIB (${t.comptes.length})`], ...(l?.parametres?.comptabiliteActive ? [["compta", "Comptabilité"]] : []),
    ...(t.id ? [["prix", "Prix spécifiques"], ["releve", "Relevé"]] : [])];

  return (
    <>
      <PageHeader titre={t.id ? <EnteteTiers t={t} /> : "Nouveau tiers"}>
        {t.id > 0 && t.estProspect && !t.estClient && <button className="btn primaire d-modifier" onClick={() => changerRoles({ client: true, fournisseur: t.estFournisseur, prospect: false })}>Convertir en client</button>}
        {t.id > 0 && (t.estClient || t.estProspect) && <Link className="btn dm-devis-creer" to={`/documents/devis/nouveau?tierId=${t.id}`}>+ Devis</Link>}
        {t.id > 0 && t.estClient && <Link className="btn dm-commandes-clients-creer" to={`/documents/commandes/nouveau?tierId=${t.id}`}>+ Commande</Link>}
        {t.id > 0 && l?.parametres?.contratsActive && <Link className="btn dm-contrats-lire" to={`/contrats?tierId=${t.id}`}>Contrats</Link>}
        {t.id > 0 && <BoutonMessage objet={t.estProspect && !t.estClient ? "Prospection" : "Libre"} tierId={t.id} tiers={t.raisonSociale} />}
        {t.id > 0 && l?.parametres?.communicationActive && <Link className="btn dm-communication-lire" to={`/communication?tierId=${t.id}`}>Messages</Link>}
        {t.id > 0 && t.estClient && <Link className="btn dm-factures-creer" to={`/documents/factures/nouveau?tierId=${t.id}`}>+ Facture</Link>}
        {t.id > 0 && t.estFournisseur && <Link className="btn dm-factures-fournisseurs-lire" to={`/achats/factures?fournisseurId=${t.id}&nonSoldees=true`}>Factures fournisseur</Link>}
        {t.id > 0 && t.estFournisseur && <Link className="btn dm-paiements-fournisseurs-lire" to={`/achats/releve?fournisseurId=${t.id}`}>Relevé fournisseur</Link>}
        {t.id > 0 && t.estFournisseur && <Link className="btn dm-paiements-fournisseurs-creer" to={`/achats/paiements/nouveau?fournisseurId=${t.id}`}>+ Paiement fournisseur</Link>}
        {t.id > 0 && <button className="btn danger d-supprimer" onClick={supprimer}>Supprimer</button>}
        <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
      </PageHeader>
      <Erreur msg={err} />
      {ok && <Info>{ok}</Info>}
      {doublons.length > 0 && (
        <div className="alerte avertissement">
          <b>Ce tiers existe déjà</b> avec le même {t.typeIdentifiant === "MatriculeFiscal" ? "numéro fiscal" : "identifiant"}. Un tiers ne se crée qu'une fois : ajoutez-lui le rôle voulu.
          {doublons.map((d) => (
            <div key={d.id} style={{ marginTop: 6 }}>
              <Link to={`/tiers/${d.id}`}>{d.code} — {d.nom}</Link> <Roles t={d} />{!d.actif && <small> (inactif)</small>}{" "}
              {!t.id && <>
                {!d.estClient && <button className="btn petit" onClick={async () => { if (await changerRoles({ client: true, fournisseur: d.estFournisseur, prospect: false }, d.id)) nav(`/tiers/${d.id}`); }}>+ Rôle client</button>}
                {!d.estFournisseur && <button className="btn petit" onClick={async () => { if (await changerRoles({ client: d.estClient, fournisseur: true, prospect: d.estProspect }, d.id)) nav(`/tiers/${d.id}`); }}>+ Rôle fournisseur</button>}
              </>}
            </div>
          ))}
        </div>
      )}
      {encours && t.estClient && (
        <div className="kpis petit">
          <div className="kpi"><span>Factures non soldées</span><b>{money(encours.factures)}</b></div>
          <div className="kpi"><span>Avoirs disponibles</span><b>{money(encours.avoirs)}</b></div>
          <div className={`kpi ${encours.depasse ? "alerte-kpi" : ""}`}><span>Encours</span><b>{money(encours.encours)}</b></div>
          <div className="kpi"><span>Plafond</span><b>{encours.plafond > 0 ? money(encours.plafond) : "—"}</b></div>
          <div className={`kpi ${encours.facturesEchues ? "alerte-kpi" : ""}`}><span>Factures échues</span><b>{encours.facturesEchues}</b></div>
        </div>
      )}
      <div className="onglets">
        {onglets.map(([k, lib]) => <button key={k} className={onglet === k ? "actif" : ""} onClick={() => setOnglet(k)}>{lib}</button>)}
      </div>

      {onglet === "general" && (
        <div className="carte form-grille">
          <div className="field large checks roles">
            <span>Rôles du tiers <small className="aide">— une seule fiche, cochez tous ses rôles</small></span>
            <label><input {...b.check("estClient")} /> Client</label>
            <label><input {...b.check("estFournisseur")} /> Fournisseur</label>
            <label><input {...b.check("estProspect")} disabled={t.estClient && !t.estProspect} /> Prospect</label>
          </div>
          <Field label="Code"><CodeAuto sequence={sequenceCode} value={t.code} existant={t.id > 0} onChange={(v) => setT({ ...t, code: v })} /></Field>
          <Field label="Forme juridique">
            <select {...b.select("formeJuridiqueId")}><Options items={l?.formesJuridiques} /></select>
          </Field>
          <Field label="Raison sociale / Nom *"><input {...b.text("raisonSociale")} /></Field>
          <Field label="Prénom (personne physique)"><input {...b.text("prenom")} /></Field>
          <Field label="Nom commercial"><input {...b.text("nomCommercial")} /></Field>
          <Field label="Registre de commerce"><input {...b.text("registreCommerce")} /></Field>
          <Field label="Adresse" large><input {...b.text("adresse")} /></Field>
          <Field label="Code postal"><input {...b.text("codePostal")} /></Field>
          <Field label="Ville"><input {...b.text("ville")} /></Field>
          <Field label="Gouvernorat">{(t.pays ?? "JO") === "JO" ? <SelectGouvernorat value={t.gouvernorat} onChange={(v) => setT({ ...t, gouvernorat: v })} /> : <input {...b.text("gouvernorat")} />}</Field>
          <Field label="Pays (ISO)"><input {...b.text("pays")} maxLength={2} /></Field>
          <Field label="Téléphone"><input {...b.text("telephone")} /></Field>
          <Field label="Mobile"><input {...b.text("mobile")} /></Field>
          <Field label="E-mail"><input {...b.text("email")} type="email" /></Field>
          <Field label="Notes" large><textarea {...b.text("notes")} /></Field>
          <div className="field checks">
            <span>État</span>
            <label><input {...b.check("actif")} /> Actif</label>
            <label><input {...b.check("bloque")} /> Bloqué</label>
          </div>
        </div>
      )}

      {onglet === "fiscal" && (
        <div className="carte form-grille">
          <Field label="Type d'identifiant">
            <select {...b.select("typeIdentifiant", false)}>
              {Object.entries(TYPES_ID).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
            </select>
          </Field>
          {t.typeIdentifiant === "MatriculeFiscal" ? (
            t.pays === "TN"
              ? <Field label="Matricule fiscal" aide="7 chiffres + clé / code TVA / catégorie / établissement, ex. 1234567A/A/M/000"><input {...b.text("matriculeFiscal")} /></Field>
              : <Field label="Numéro fiscal (TIN)" aide="Numéro de l'ISTD, chiffres seulement — transmis à JoFotara (schéma TN)"><input {...b.text("matriculeFiscal")} /></Field>
          ) : (
            <Field label={t.typeIdentifiant === "Cin" ? "Numéro national (NIN)" : "N° d'identifiant"} aide={t.typeIdentifiant === "Cin" ? "Numéro national jordanien à 10 chiffres (JoFotara : schéma NIN)" : "Non-Jordanien : numéro personnel (JoFotara : schéma PN)"}><input {...b.text("identifiant")} /></Field>
          )}
          <Field label="Régime fiscal">
            <select {...b.select("regimeFiscalId")}><Options items={l?.regimesFiscaux} /></select>
          </Field>
          <div className="field checks">
            <span>Timbre fiscal (Tunisie)</span>
            {(t.estClient || t.estProspect) && <label><input {...b.check("soumisTimbre")} /> Ses factures (ventes) portent le timbre</label>}
            {t.estFournisseur && <label><input {...b.check("timbreAchat")} /> Ses factures (achats) comportent le timbre</label>}
          </div>
          {t.estClient && <div className="field checks"><span>Facture électronique</span><label><input {...b.check("factureElectronique")} /> Ses factures sont déclarées à JoFotara</label></div>}
          <div className="field checks">
            <span>Retenue à la source</span>
            <label><input {...b.check("soumisRetenue")} /> Le client pratique la retenue</label>
          </div>
          <Field label="Taux de retenue">
            <select {...b.select("tauxRetenueId")} disabled={!t.soumisRetenue}><Options items={l?.retenues} /></select>
          </Field>
          {t.estFournisseur && (
            <Field label="Retenue à opérer sur ses paiements (fournisseur)" aide="Génère un certificat de retenue à chaque paiement">
              <select {...b.select("tauxRetenueAchatId")}><Options items={l?.retenues} vide="Aucune retenue" /></select>
            </Field>
          )}
          <Field label="Remise habituelle (%)"><input {...b.num("remisePct")} /></Field>
          <Field label="Mode de paiement">
            <select {...b.select("modePaiementId")}><Options items={l?.modesPaiement} /></select>
          </Field>
          <Field label="Condition de paiement">
            <select {...b.select("conditionPaiementId")}><Options items={l?.conditionsPaiement} /></select>
          </Field>
          <Field label="Plafond d'encours (0 = illimité)"><input {...b.num("plafondEncours")} /></Field>
        </div>
      )}

      {onglet === "contacts" && (
        <div className="carte">
          <table className="table edit">
            <thead><tr><th>Civilité</th><th>Nom</th><th>Fonction</th><th>Téléphone</th><th>E-mail</th><th>Principal</th><th></th></tr></thead>
            <tbody>
              {t.contacts.map((c: any, i: number) => (
                <tr key={i}>
                  {["civilite", "nom", "fonction", "telephone", "email"].map((k) => (
                    <td key={k}><input value={c[k] ?? ""} onChange={(e) => majListe("contacts", i, k, e.target.value)} /></td>
                  ))}
                  <td><input type="checkbox" checked={!!c.principal} onChange={(e) => majListe("contacts", i, "principal", e.target.checked)} /></td>
                  <td><button className="btn lien" onClick={() => retirer("contacts", i)}>✕</button></td>
                </tr>
              ))}
            </tbody>
          </table>
          <button className="btn" onClick={() => ajouter("contacts", { id: 0, nom: "", principal: t.contacts.length === 0 })}>+ Contact</button>
        </div>
      )}

      {onglet === "rib" && (
        <div className="carte">
          <table className="table edit">
            <thead><tr><th>RIB (20 chiffres)</th><th>Banque</th><th>Agence</th><th>IBAN</th><th>Titulaire</th><th>Principal</th><th></th></tr></thead>
            <tbody>
              {t.comptes.map((c: any, i: number) => (
                <tr key={i}>
                  <td><input value={c.rib ?? ""} maxLength={24} onChange={(e) => majListe("comptes", i, "rib", e.target.value)} /></td>
                  <td>
                    <select value={c.banqueId ?? ""} onChange={(e) => majListe("comptes", i, "banqueId", e.target.value ? Number(e.target.value) : null)}>
                      <Options items={l?.banques} label={(x) => `${x.code} — ${x.sigle ?? x.nom}`} vide="(déduite du RIB)" />
                    </select>
                  </td>
                  <td><input value={c.agence ?? ""} onChange={(e) => majListe("comptes", i, "agence", e.target.value)} /></td>
                  <td><input value={c.iban ?? ""} placeholder="calculé" onChange={(e) => majListe("comptes", i, "iban", e.target.value)} /></td>
                  <td><input value={c.titulaire ?? ""} onChange={(e) => majListe("comptes", i, "titulaire", e.target.value)} /></td>
                  <td><input type="checkbox" checked={!!c.principal} onChange={(e) => majListe("comptes", i, "principal", e.target.checked)} /></td>
                  <td><button className="btn lien" onClick={() => retirer("comptes", i)}>✕</button></td>
                </tr>
              ))}
            </tbody>
          </table>
          <button className="btn" onClick={() => ajouter("comptes", { id: 0, rib: "", principal: t.comptes.length === 0 })}>+ RIB</button>
          <p className="aide">La banque et l'IBAN sont déduits du RIB ; la clé RIB est contrôlée selon le paramétrage.</p>
        </div>
      )}

      {onglet === "compta" && (
        <div className="carte form-grille">
          {t.estClient && <Field label="Compte collectif client" aide="Par défaut : compte Clients des paramètres comptables. Ex. 4111 clients étrangers, ou un sous-compte individuel."><CompteSelect value={t.compteClient} natures={["Actif", "Passif"]} defaut="compte Clients" onChange={(v) => setT({ ...t, compteClient: v })} /></Field>}
          {t.estFournisseur && <Field label="Compte collectif fournisseur" aide="Par défaut : compte Fournisseurs des paramètres comptables."><CompteSelect value={t.compteFournisseur} natures={["Passif", "Actif"]} defaut="compte Fournisseurs" onChange={(v) => setT({ ...t, compteFournisseur: v })} /></Field>}
          <Field label="Compte auxiliaire" aide={`Identifie le tiers dans le grand livre et la balance auxiliaires. Vide : son code (${t.code || "attribué à la création"}).`}><input {...b.text("compteAuxiliaire")} /></Field>
          <p className="large aide">Affectation en masse et génération des comptes auxiliaires : Comptabilité › Affectation des comptes.</p>
        </div>
      )}
      {onglet === "prix" && t.id > 0 && <PrixSpecifiques tierId={t.id} />}
      {onglet === "releve" && t.id > 0 && <Releve tierId={t.id} />}
    </>
  );
}

function PrixSpecifiques({ tierId }: { tierId: number }) {
  const { data, reload } = useLoad<any[]>(`/tiers/${tierId}/prix`);
  const [n, setN] = useState<any>({ articleId: null, prixHt: null, remisePct: 0, dateDebut: null, dateFin: null });
  const [choix, setChoix] = useState<any>(null);
  const [cle, setCle] = useState(0);
  const [err, setErr] = useState<string | null>(null);
  const b = bind(n, setN);
  async function ajouter() {
    if (!n.articleId) return setErr("Choisissez un article.");
    if (await action(() => api.post(`/tiers/${tierId}/prix`, { ...n, prixHt: n.prixHt === "" ? null : n.prixHt }), setErr)) {
      setN({ articleId: null, prixHt: null, remisePct: 0, dateDebut: null, dateFin: null }); setChoix(null); setCle((k) => k + 1); reload();
    }
  }
  return (
    <div className="carte">
      <Erreur msg={err} />
      <table className="table">
        <thead><tr><th>Article / prestation</th><th className="num">Prix catalogue</th><th className="num">Prix spécifique HT</th><th className="num">Remise %</th><th>Du</th><th>Au</th><th></th></tr></thead>
        <tbody>
          {data?.map((p) => (
            <tr key={p.id}>
              <td>{p.article?.code} — {p.article?.designation}</td>
              <td className="num">{money(p.article?.prixVenteHt)}</td>
              <td className="num">{p.prixHt != null ? money(p.prixHt) : "—"}</td>
              <td className="num">{p.remisePct}</td>
              <td>{date(p.dateDebut)}</td><td>{date(p.dateFin)}</td>
              <td><button className="btn lien" onClick={async () => { await api.del(`/tiers/${tierId}/prix/${p.id}`); reload(); }}>✕</button></td>
            </tr>
          ))}
          <tr className="ajout">
            <td><ArticlePicker usage="vente" key={cle} placeholder="Rechercher un article ou une prestation (code, désignation, code-barres)…"
              onChange={(a) => { setChoix(a); setN({ ...n, articleId: a.id }); setErr(null); }} /></td>
            <td className="num doux">{choix ? money(choix.prixVenteHt) : ""}</td>
            <td><input type="number" step="any" value={n.prixHt ?? ""} placeholder="catalogue" onChange={(e) => setN({ ...n, prixHt: e.target.value === "" ? null : Number(e.target.value) })} /></td>
            <td><input {...b.num("remisePct")} /></td>
            <td><input {...b.date("dateDebut")} /></td>
            <td><input {...b.date("dateFin")} /></td>
            <td><button className="btn primaire" onClick={ajouter}>Ajouter</button></td>
          </tr>
        </tbody>
      </table>
    </div>
  );
}

function Releve({ tierId }: { tierId: number }) {
  const { data } = useLoad(`/tiers/${tierId}/releve`);
  if (!data) return null;
  const lignes = [
    ...data.documents.map((d: any) => ({ date: d.date, lib: `${d.type} ${d.numero}`, debit: d.type === "Facture" ? d.totalTtc : 0, credit: d.type === "Avoir" ? d.totalTtc : 0, id: d.id, statut: d.statut })),
    ...data.reglements.map((r: any) => ({ date: r.date, lib: `Règlement ${r.numero} (${r.mode}${r.reference ? " " + r.reference : ""})`, debit: 0, credit: r.montant + r.montantRetenue })),
    ...(data.impayes ?? []).map((x: any) => ({ date: x.dateImpaye, lib: `Chèque impayé n° ${x.numero} (bordereau ${x.bordereau})${x.motifImpaye ? " — " + x.motifImpaye : ""}`, debit: x.montant, credit: 0, impaye: true })),
    ...(data.tickets ?? []).map((x: any) => ({ date: x.date, lib: `Ticket de caisse ${x.ticket} (facture ${x.facture})`, debit: 0, credit: x.montantRegle })),
    ...(data.impayes ?? []).filter((x: any) => x.etat === "Represente").map((x: any) => ({ date: x.dateSuite, lib: `Chèque n° ${x.numero} représenté`, debit: 0, credit: x.montant })),
  ].sort((a, b) => a.date.localeCompare(b.date));
  let solde = 0;
  return (
    <div className="carte">
      <table className="table">
        <thead><tr><th>Date</th><th>Libellé</th><th className="num">Débit</th><th className="num">Crédit</th><th className="num">Solde</th></tr></thead>
        <tbody>
          {lignes.map((x, i) => {
            solde += x.debit - x.credit;
            return (
              <tr key={i} className={(x as any).impaye ? "ligne-impaye" : ""}>
                <td>{date(x.date)}</td>
                <td>{x.id ? <Link to={`/documents/voir/${x.id}`}>{x.lib}</Link> : x.lib} {x.statut && <Badge statut={x.statut} libelle={STATUTS_DOC[x.statut]} />}</td>
                <td className="num">{x.debit ? money(x.debit) : ""}</td>
                <td className="num">{x.credit ? money(x.credit) : ""}</td>
                <td className="num"><b>{money(solde)}</b></td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}

/** En-tête de la fiche : nom en évidence, code et rôles, puis coordonnées cliquables (adresse, téléphone, mobile, e-mail, contact principal). */
function EnteteTiers({ t }: { t: any }) {
  const nom = [t.raisonSociale, t.prenom].filter(Boolean).join(" ");
  const adresse = [t.adresse, [t.codePostal, t.ville].filter(Boolean).join(" "), t.gouvernorat].filter(Boolean).join(", ");
  const contact = (t.contacts ?? []).find((c: any) => c.principal) ?? (t.contacts ?? [])[0];
  const tel = (v: string) => v.replace(/[^\d+]/g, "");
  return (
    <div className="entete-tiers">
      <div className="et-nom">
        <span data-no-i18n>{nom || "—"}</span>
        {t.nomCommercial && t.nomCommercial !== nom && <small data-no-i18n>{t.nomCommercial}</small>}
      </div>
      <div className="et-ligne">
        <span className="et-code" data-no-i18n>{t.code}</span>
        {t.estClient && <span className="badge vert">Client</span>}
        {t.estFournisseur && <span className="badge bleu">Fournisseur</span>}
        {t.estProspect && <span className="badge orange">Prospect</span>}
        {!t.actif && <span className="badge rouge">Inactif</span>}
      </div>
      <div className="et-coord">
        {adresse && <span title="Adresse"><Icone nom="localisation" /><span data-no-i18n>{adresse}</span></span>}
        {t.telephone && <a href={`tel:${tel(t.telephone)}`} title="Téléphone"><Icone nom="telephone" /><span data-no-i18n>{t.telephone}</span></a>}
        {t.mobile && <a href={`tel:${tel(t.mobile)}`} title="Mobile"><Icone nom="mobile" /><span data-no-i18n>{t.mobile}</span></a>}
        {t.email && <a href={`mailto:${t.email}`} title="E-mail"><Icone nom="email" /><span data-no-i18n>{t.email}</span></a>}
        {contact && <span title="Contact principal"><Icone nom="utilisateur" />
          <span data-no-i18n>{[contact.civilite, contact.nom].filter(Boolean).join(" ")}</span>{contact.fonction && <small data-no-i18n> · {contact.fonction}</small>}
          {contact.telephone && <a href={`tel:${tel(contact.telephone)}`} data-no-i18n> · {contact.telephone}</a>}
          {contact.email && <a href={`mailto:${contact.email}`} data-no-i18n> · {contact.email}</a>}</span>}
        {!adresse && !t.telephone && !t.mobile && !t.email && !contact && <span className="doux">Aucune coordonnée : complétez l'onglet Général ou Contacts.</span>}
      </div>
    </div>
  );
}
