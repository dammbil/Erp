import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api, qs } from "../api";
import { BadgeRecto, BadgeVerso } from "../components/BadgeEmploye";
import { date, money } from "../format";
import { Badge, Erreur, Field, Info, Modal, PageHeader, action, bind, useLoad } from "../ui";
import { STATUTS_DEMANDE, TYPES_DEMANDE } from "./EspaceEmploye";
import PiecesJointes from "../components/PiecesJointes";
import { useModeles } from "./RhModeles";
import { ChoixDestination, EtatOrdre, TransmettrePaiement, contexteOrdres, modeSalaire } from "../components/OrdrePaiement";

const ceMois = () => { const d = new Date(); d.setMonth(d.getMonth() + 1); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}`; };

/** Pas d'ordre de paiement en cours ou payé (aucun, rejeté ou annulé) : un nouvel ordre peut être transmis. */
const sansOrdre = (d: any) => !d.ordre || d.ordre.statut === "Rejete" || d.ordre.statut === "Annule";

/** Modèle proposé d'office pour la demande : attestation de travail / de salaire selon le libellé, sinon le modèle par défaut. */
function modelePropose(modeles: any[], type: string) {
  const parType = (t: string) => modeles.filter((m) => m.type === t);
  const att = parType("Attestation");
  const cherche = (l: any[], re: RegExp) => l.find((m) => re.test(m.libelle));
  const m = type === "AttestationTravail" ? cherche(att, /travail/i) ?? att.find((x) => x.parDefaut) ?? att[0]
    : type === "AttestationSalaire" ? parType("AttestationSalaire").find((x) => x.parDefaut) ?? parType("AttestationSalaire")[0] ?? cherche(att, /salaire|r[ée]mun/i) ?? cherche(modeles, /salaire/i) ?? att[0]
    : modeles.find((x) => x.parDefaut) ?? modeles[0];
  return m?.id ?? "";
}

/** Génère un document à partir des modèles Word RH et le joint à la réponse (visible par l'employé dans son espace). */
function JoindreDocument({ d, onOk }: { d: any; onOk: () => void }) {
  const r = useModeles(["Attestation", "AttestationSalaire", "Certificat", "FicheIndividuelle", "Autre", "CertificatRetenue"]);
  const [f, setF] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [envoi, setEnvoi] = useState(false);
  useEffect(() => { if (r) setF({ modeleId: modelePropose(r.modeles, d.type), pdf: r.pdf, annee: new Date().getFullYear() - 1, mois: 3 }); }, [r, d.type]);
  if (!r || !f) return null;
  if (r.modeles.length === 0) return <p className="aide">Aucun modèle Word actif : importez vos modèles dans RH › Paramètres › Modèles de documents pour les joindre en un clic.</p>;
  const m = r.modeles.find((x) => x.id === Number(f.modeleId));
  return (
    <div style={{ display: "flex", gap: 8, flexWrap: "wrap", alignItems: "center" }}>
      <select style={{ width: "auto", minWidth: 220 }} value={f.modeleId} onChange={(e) => setF({ ...f, modeleId: e.target.value })}>
        {r.modeles.map((x) => <option key={x.id} value={x.id}>{x.libelle}</option>)}</select>
      {m?.type === "AttestationSalaire" && <select style={{ width: "auto" }} value={f.mois} onChange={(e) => setF({ ...f, mois: Number(e.target.value) })}>
        {[1, 3, 6, 12].map((n) => <option key={n} value={n}>{n === 1 ? "Dernier mois" : `${n} derniers mois`}</option>)}</select>}
      {m?.type === "CertificatRetenue" && <input type="number" style={{ width: 90 }} value={f.annee} onChange={(e) => setF({ ...f, annee: Number(e.target.value) })} />}
      <select style={{ width: "auto" }} value={f.pdf ? "pdf" : "docx"} onChange={(e) => setF({ ...f, pdf: e.target.value === "pdf" })}>
        <option value="docx">Word</option>{r.pdf && <option value="pdf">PDF</option>}</select>
      <button className="btn d-modifier" disabled={envoi || !f.modeleId} onClick={async () => {
        setEnvoi(true);
        const ok = await action(() => api.post(`/rh/demandes-employes/${d.id}/document`, { modeleId: Number(f.modeleId), pdf: f.pdf, annee: f.annee, mois: f.mois }), setErr);
        setEnvoi(false);
        if (ok) onOk();
      }}>{envoi ? "Génération…" : "Générer et joindre"}</button>
      <Erreur msg={err} />
    </div>
  );
}

// ====================================================================== Demandes des employés (traitement RH)
export function DemandesEmployes() {
  const [f, setF] = useState<any>({ statut: "", toutes: false });
  const { data, reload } = useLoad<any[]>(`/rh/demandes-employes${qs({ statut: f.statut || null, toutes: f.toutes })}`, [f.statut, f.toutes]);
  const compteur = useLoad<any>("/rh/demandes-employes/compteur", [data]).data;
  const [d, setD] = useState<any>(null);
  const [pret, setPret] = useState<any>(null);
  const [paiement, setPaiement] = useState<any>(null);
  const [pj, setPj] = useState(0);
  const [err, setErr] = useState<string | null>(null);
  const traiter = (statut: string) => action(() => api.post(`/rh/demandes-employes/${d.id}/traiter`, { statut, reponse: d.reponse }), setErr)
    .then((r) => { if (r) { setD(null); reload(); } });
  return (
    <>
      <PageHeader titre="Demandes des employés">
        <Link className="btn" to="/rh/conges">Congés et autorisations{compteur?.absences ? ` (${compteur.absences} en attente)` : ""}</Link>
      </PageHeader>
      <Info>Demandes envoyées depuis l'espace employé (attestations, avances, changements de données…). Les demandes de congé et d'autorisation
        se valident dans Congés et absences. L'employé voit le statut et la réponse dans son espace.</Info>
      <div className="filtres">
        <select value={f.statut} onChange={(e) => setF({ ...f, statut: e.target.value })}><option value="">À traiter (envoyées et en cours)</option>
          {Object.entries(STATUTS_DEMANDE).map(([k, [, l]]) => <option key={k} value={k}>{l}</option>)}</select>
        {!f.statut && <label><input type="checkbox" checked={f.toutes} onChange={(e) => setF({ ...f, toutes: e.target.checked })} /> toutes</label>}
      </div>
      <Erreur msg={err} />
      <table className="table">
        <thead><tr><th>N°</th><th>Reçue le</th><th>Employé</th><th>Demande</th><th>Objet</th><th className="num">Montant</th><th>Statut</th><th>Réponse</th></tr></thead>
        <tbody>
          {data?.map((x) => (
            <tr key={x.id} className="clic" onClick={() => { setErr(null); setD({ ...x }); }}>
              <td>{x.numero}</td><td>{date(x.creeLe?.slice(0, 10))}</td>
              <td><Link to={`/rh/employes/${x.employeId}`} onClick={(e) => e.stopPropagation()}>{x.employe}</Link> <small className="aide">{x.matricule}</small></td>
              <td>{TYPES_DEMANDE[x.type]}</td><td>{x.objet}{x.details && <div className="aide tronque" style={{ maxWidth: 320 }}>{x.details}</div>}</td>
              <td className="num">{x.montant != null ? money(x.montant) : ""}</td>
              <td><Badge statut={STATUTS_DEMANDE[x.statut][0]} libelle={STATUTS_DEMANDE[x.statut][1]} />{x.ordre && <div><EtatOrdre o={x.ordre} court /></div>}</td><td>{x.reponse}{x.nbPieces > 0 && <div className="aide">{`📎 ${x.nbPieces} pièce(s) jointe(s)`}</div>}</td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={8} className="vide">Aucune demande à traiter.</td></tr>}
        </tbody>
      </table>
      {d && (
        <Modal titre={`${TYPES_DEMANDE[d.type]} — ${d.employe}`} onClose={() => setD(null)}>
          <Erreur msg={err} />
          <p><b>{d.objet}</b></p>
          {d.details && <p className="pre">{d.details}</p>}
          {d.montant != null && <p>Montant demandé : <b>{money(d.montant)}</b>{d.mensualites ? ` sur ${d.mensualites} mois` : ""}</p>}
          <div className="filtres">
            {d.type === "AttestationTravail" && <a className="btn" href={`/impression/rh/attestation/${d.employeId}`} target="_blank" rel="noreferrer">Imprimer l'attestation de travail</a>}
            {d.type === "AttestationSalaire" && <a className="btn" href={`/impression/rh/salaire/${d.employeId}`} target="_blank" rel="noreferrer">Imprimer l'attestation de salaire</a>}
            {(d.type === "AttestationSalaire" || d.type === "CopieBulletin") && <Link className="btn" to={`/rh/employes/${d.employeId}`}>Fiche employé › Paie</Link>}
            {d.type === "ModificationDonnees" && <Link className="btn" to={`/rh/employes/${d.employeId}`}>Modifier la fiche employé</Link>}
            {(d.type === "Avance" || d.type === "Pret") && !d.pretSalarieId && d.statut !== "Refusee" &&
              <button className="btn d-modifier" onClick={() => setPret({ montant: d.montant, mensualite: d.mensualites ? Math.ceil((d.montant / d.mensualites) * 1000) / 1000 : d.montant, debut: ceMois(), motif: `Demande ${d.numero}`,
                transmettre: true, destination: { mode: modeSalaire(d.modeSalaire), dateSouhaitee: new Date().toISOString().slice(0, 10) } })}>Accorder (créer l'avance)</button>}
            {d.pretSalarieId && <Link className="btn" to="/paie/prets">Voir l'avance / le prêt créé</Link>}
            {sansOrdre(d) && d.pretSalarieId && <button className="btn primaire d-modifier" onClick={() => setPaiement({ pretSalarieId: d.pretSalarieId, montant: d.pretMontant ?? d.montant })}>Transmettre le paiement</button>}
            {sansOrdre(d) && !d.pretSalarieId && d.type !== "Avance" && d.type !== "Pret" && d.montant > 0 && d.statut !== "Refusee" &&
              <button className="btn d-modifier" onClick={() => setPaiement({ demandeEmployeId: d.id, montant: d.montant })}>Ordre de paiement</button>}
          </div>
          {d.ordre && <div className="carte" style={{ marginTop: 6 }}><b>Paiement : </b><EtatOrdre o={d.ordre} />
            {d.ordre.statut === "APayer" && <span className="aide"> — en attente d'exécution par la caisse / la banque</span>}</div>}
          <Field label="Réponse à l'employé" large><textarea rows={3} value={d.reponse ?? ""} onChange={(e) => setD({ ...d, reponse: e.target.value })}
            placeholder="Ex. : attestation disponible au bureau RH à partir de demain" /></Field>
          <div className="carte" style={{ marginTop: 6 }}>
            <h3>Documents joints à la réponse</h3>
            <p className="aide">L'employé les télécharge depuis son espace (Mes demandes). Générez le document depuis vos modèles Word ou joignez un fichier
              (PDF signé et scanné, image…) ; les justificatifs envoyés par l'employé apparaissent aussi ici.</p>
            {d.statut !== "Annulee" && <JoindreDocument d={d} onOk={() => { setPj((v) => v + 1); reload(); }} />}
          </div>
          <PiecesJointes key={pj} entite="DemandeEmploye" id={d.id} lectureSeule={d.statut === "Annulee"} />
          {d.traitePar && <p className="aide">{`Traité par ${d.traitePar} le ${date(d.traiteLe?.slice(0, 10))}`}</p>}
          {d.statut !== "Annulee" && <div className="modal-actions">
            <button className="btn d-modifier" onClick={() => traiter("Refusee")}>Refuser</button>
            {d.statut === "Envoyee" && <button className="btn d-modifier" onClick={() => traiter("EnCours")}>Prendre en charge</button>}
            <button className="btn primaire d-modifier" onClick={() => traiter("Traitee")}>Marquer traitée</button>
          </div>}
        </Modal>
      )}
      {paiement && d && <TransmettrePaiement origine={paiement.demandeEmployeId ? { demandeEmployeId: paiement.demandeEmployeId } : { pretSalarieId: paiement.pretSalarieId }}
        montant={paiement.montant} beneficiaire={d.employe} mode={d.modeSalaire} montantModifiable={!!paiement.demandeEmployeId}
        onClose={() => setPaiement(null)} onOk={() => { setPaiement(null); setD(null); reload(); }} />}
      {pret && (
        <Modal titre="Accorder l'avance / le prêt" onClose={() => setPret(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Montant accordé"><input {...bind(pret, setPret).num("montant")} /></Field>
            <Field label="Retenue mensuelle"><input {...bind(pret, setPret).num("mensualite")} /></Field>
            <Field label="Première retenue"><input type="month" value={pret.debut} onChange={(e) => setPret({ ...pret, debut: e.target.value })} /></Field>
            <Field label="Motif"><input {...bind(pret, setPret).text("motif")} /></Field>
          </div>
          <p className="case-ligne"><label><input type="checkbox" checked={pret.transmettre} onChange={(e) => setPret({ ...pret, transmettre: e.target.checked })} /> <b>Transmettre l'ordre de paiement à la caisse / la banque</b></label></p>
          {pret.transmettre && <ChoixDestination v={pret.destination} onChange={(x) => setPret({ ...pret, destination: x })} />}
          <div className="modal-actions"><button className="btn primaire" onClick={() =>
            action(() => api.post(`/rh/demandes-employes/${d.id}/pret`, { montant: pret.montant, mensualite: pret.mensualite, motif: pret.motif,
              debutRetenue: Number(pret.debut.replace("-", "")), paiement: pret.transmettre ? pret.destination : null }), setErr)
              .then((r) => { if (r) { contexteOrdres(true); setPret(null); setD(null); reload(); } })}>{pret.transmettre ? "Créer l'avance et transmettre le paiement" : "Créer l'avance et clore la demande"}</button></div>
        </Modal>
      )}
    </>
  );
}

// ====================================================================== Accès de l'employé à son espace (fiche employé)
export function AccesEspaceEmploye({ employeId }: { employeId: number }) {
  const { data, reload } = useLoad<any>(`/rh/employes/${employeId}/acces-espace`, [employeId]);
  const [login, setLogin] = useState("");
  const [cree, setCree] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => { if (data) setLogin(data.compte?.login ?? data.loginPropose ?? ""); }, [data]);
  if (!data) return null;
  const c = data.compte;
  return (
    <div className="carte" style={{ marginTop: 14 }}>
      <h2>Accès à l'espace employé</h2>
      <p className="aide">Avec un compte, l'employé consulte son solde de congés, ses bulletins de paie et ses prêts, et envoie ses demandes
        (congé, autorisation, attestation, avance) depuis « Mon espace », sur ordinateur ou téléphone.</p>
      <Erreur msg={err} />
      {cree?.motDePasse && <div className="alerte succes">Identifiant : <b data-no-i18n>{cree.login}</b> · mot de passe provisoire : <b data-no-i18n>{cree.motDePasse}</b>
        <div className="aide">Communiquez-le à l'employé : il pourra le changer depuis son espace. Il ne sera plus affiché.</div></div>}
      {c ? <>
        <p>Compte relié : <b data-no-i18n>{c.login}</b> {c.actif ? <Badge statut="Actif" /> : <Badge statut="Inactif" libelle="Désactivé" />}
          {c.avecDroits && <span className="aide"> — ce compte a aussi des droits sur l'application</span>}</p>
        <div className="filtres">
          {!c.actif && <button className="btn d-modifier" onClick={() => action(() => api.post(`/rh/employes/${employeId}/acces-espace`, { login: c.login }), setErr).then((r) => { if (r) { setCree(r); reload(); } })}>Réactiver</button>}
          <button className="btn d-modifier" onClick={() => action(() => api.post(`/rh/employes/${employeId}/acces-espace/reinitialiser`), setErr, "Générer un nouveau mot de passe provisoire ?").then((r) => r && setCree(r))}>Nouveau mot de passe</button>
          <button className="btn d-modifier" onClick={() => action(() => api.del(`/rh/employes/${employeId}/acces-espace`).then(() => true), setErr, "Retirer l'accès de l'employé à son espace ?").then((r) => { if (r) { setCree(null); reload(); } })}>Retirer l'accès</button>
        </div>
      </> : (
        <div className="filtres">
          <Field label="Identifiant de connexion"><input value={login} onChange={(e) => setLogin(e.target.value)} /></Field>
          <button className="btn primaire d-modifier" onClick={() => action(() => api.post(`/rh/employes/${employeId}/acces-espace`, { login }), setErr).then((r) => { if (r) { setCree(r); reload(); } })}>Créer l'accès</button>
          <span className="aide">Un compte existant avec cet identifiant est simplement relié.</span>
        </div>
      )}
    </div>
  );
}

// ====================================================================== Paramètres : espace employé et modèle de badge
export function ParamEspaceBadge({ onglet }: { onglet: "espace" | "badge" }) {
  const { data, reload } = useLoad<any>("/rh/parametres");
  const [p, setP] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState(false);
  useEffect(() => { if (data) setP(data.parametres); }, [data]);
  if (!p) return null;
  const b = bind(p, setP);
  const exemple = { matricule: "E0042", prenom: "Salma", nom: "Ben Ali", nomArabe: "سلمى بن علي", fonction: "Responsable des achats", service: "Achats",
    groupeSanguin: "A+", dateEmbauche: "2021-03-01", codePointeuse: "42", carteRfid: "0004218833", urgenceNom: "Karim Ben Ali", urgenceTelephone: "98 123 456" };
  const enregistrer = () => action(() => api.put("/rh/parametres", p), setErr).then((r) => { if (r) { setOk(true); reload(); } });
  return (
    <>
      <Erreur msg={err} />
      {ok && <Info>Paramètres enregistrés.</Info>}
      {onglet === "espace" ? <>
        <div className="form-grille">
          <Field label="Espace employé activé" aide="Les employés reliés à un compte (fiche employé › Espace employé) accèdent à « Mon espace »"><input {...b.check("espaceEmployeActif")} /></Field>
          <Field label="Consultation des bulletins de paie" aide="Bulletins validés seulement"><input {...b.check("espaceBulletins")} /></Field>
          <Field label="Demandes de congé et d'autorisation en ligne"><input {...b.check("espaceDemandesAbsence")} /></Field>
          <Field label="Message d'accueil" large><textarea rows={3} value={p.espaceMessage ?? ""} onChange={(e) => setP({ ...p, espaceMessage: e.target.value })}
            placeholder="Ex. : les demandes de congé se font au moins 7 jours à l'avance. Contact RH : rh@societe.tn" /></Field>
        </div>
      </> : <div className="badge-param">
        <div className="form-grille">
          <Field label="Orientation"><select {...b.text("badgeOrientation")}><option value="Portrait">Portrait (54 × 85,6 mm)</option><option value="Paysage">Paysage (85,6 × 54 mm)</option></select></Field>
          <Field label="Couleur du bandeau"><input type="color" value={p.badgeCouleur} onChange={(e) => setP({ ...p, badgeCouleur: e.target.value })} /></Field>
          <Field label="Couleur du texte du bandeau"><input type="color" value={p.badgeCouleurTexte} onChange={(e) => setP({ ...p, badgeCouleurTexte: e.target.value })} /></Field>
          <Field label="Titre" aide="Vide : raison sociale"><input {...b.text("badgeTitre")} /></Field>
          <Field label="Sous-titre"><input {...b.text("badgeSousTitre")} placeholder="Ex. : Badge d'accès" /></Field>
          <Field label="Code"><select {...b.text("badgeCode")}><option value="QR">QR code</option><option value="CodeBarres">Code-barres</option><option value="Aucun">Aucun</option></select></Field>
          <Field label="Contenu du code"><select {...b.text("badgeContenuCode")}><option value="Matricule">Matricule</option><option value="CodePointeuse">Code pointeuse</option><option value="CarteRfid">N° de carte RFID</option></select></Field>
          <Field label="Validité (mois)" aide="0 = pas de date de validité"><input {...b.num("badgeValiditeMois")} /></Field>
          <Field label="Afficher" large><div className="jours-repos">
            {([["badgeLogo", "Logo"], ["badgePhoto", "Photo"], ["badgeMatricule", "Matricule"], ["badgeFonction", "Fonction"], ["badgeService", "Service"],
              ["badgeNomArabe", "Nom en arabe"], ["badgeGroupeSanguin", "Groupe sanguin"], ["badgeDateEmbauche", "Date d'embauche"], ["badgeVerso", "Verso"],
              ["badgeUrgence", "Contact d'urgence (verso)"]] as [string, string][]).map(([k, l]) => <label key={k}><input {...b.check(k)} /> {l}</label>)}
          </div></Field>
          {p.badgeVerso && <Field label="Texte du verso" large><textarea rows={3} value={p.badgeTexteVerso ?? ""} onChange={(e) => setP({ ...p, badgeTexteVerso: e.target.value })} /></Field>}
        </div>
        <h3>Aperçu</h3>
        <div style={{ display: "flex", gap: 24, flexWrap: "wrap", alignItems: "flex-start", zoom: 1.6 } as any}>
          <BadgeRecto e={exemple} m={p} societe={data.societe} />
          {p.badgeVerso && <BadgeVerso e={exemple} m={p} societe={data.societe} />}
        </div>
        <p className="aide">Impression : RH › Employés, cochez les employés puis « Badges » (planche A4 ou imprimante à cartes CR80).</p>
      </div>}
      <div className="filtres" style={{ marginTop: 14 }}><button className="btn primaire d-modifier" onClick={enregistrer}>Enregistrer</button></div>
    </>
  );
}
