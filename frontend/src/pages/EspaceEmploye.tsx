import { useState } from "react";
import { api } from "../api";
import { date, money, today } from "../format";
import { Badge, Erreur, Field, Info, Modal, PageHeader, action, bind, useLoad } from "../ui";
import { TYPES_CONTRAT } from "./Rh";
import { locale } from "../i18n";

const MOIS = ["", "Janvier", "Février", "Mars", "Avril", "Mai", "Juin", "Juillet", "Août", "Septembre", "Octobre", "Novembre", "Décembre"];
export const TYPES_DEMANDE: Record<string, string> = {
  AttestationTravail: "Attestation de travail", AttestationSalaire: "Attestation de salaire", CopieBulletin: "Copie de bulletin de paie",
  Avance: "Avance sur salaire", Pret: "Prêt", ModificationDonnees: "Modification de mes données", Document: "Autre document administratif",
  Formation: "Formation", Materiel: "Matériel / équipement", Autre: "Autre demande",
};
export const STATUTS_DEMANDE: Record<string, [string, string]> = {
  Envoyee: ["Demandee", "Envoyée"], EnCours: ["EnCours", "En cours"], Traitee: ["Approuvee", "Traitée"], Refusee: ["Refusee", "Refusée"], Annulee: ["Annulee", "Retirée"],
};
const STATUTS_ABS: Record<string, string> = { Demandee: "En attente", Approuvee: "Approuvée", Refusee: "Refusée", Annulee: "Annulée" };
const SITUATIONS: Record<string, string> = { Celibataire: "Célibataire", Marie: "Marié(e)", Divorce: "Divorcé(e)", Veuf: "Veuf / veuve" };
const j = (v: any) => `${Number(v ?? 0).toLocaleString(locale, { maximumFractionDigits: 1 })} j`;
const hm = (min: number) => `${Math.floor(min / 60)} h ${String(min % 60).padStart(2, "0")}`;

/** Espace employé : profil, solde de congés, demandes (congé, autorisation, attestation, avance…), bulletins de paie. */
export default function EspaceEmploye() {
  const { data, error, reload } = useLoad<any>("/espace");
  const [onglet, setOnglet] = useState("conges");
  const [absence, setAbsence] = useState<any>(null);
  const [demande, setDemande] = useState<any>(null);
  const [mdp, setMdp] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);
  const bulletins = useLoad<any[]>(data?.parametres?.espaceBulletins && data?.parametres?.paieActive ? "/espace/bulletins" : null, [data?.parametres?.espaceBulletins]).data;
  if (error) return <><PageHeader titre="Mon espace" /><Erreur msg={error} /></>;
  if (!data) return <div className="aide">Chargement…</div>;
  const e = data.employe, s = data.solde, pr = data.presence, p = data.parametres;
  const resteprets = (data.prets ?? []).reduce((t: number, x: any) => t + x.reste, 0);

  const envoyerAbsence = () => {
    const corps = absence.autorisation
      ? { typeAbsenceId: absence.typeAbsenceId, du: absence.du, au: absence.du, debutApresMidi: false, finMatin: false, heures: absence.heures, motif: absence.motif }
      : absence;
    action(() => api.post("/espace/absences", corps), setErr).then((r: any) => {
      if (r) { setAbsence(null); setOk(`Demande ${r.numero} envoyée au service RH.`); reload(); }
    });
  };
  const envoyerDemande = () => action(() => api.post("/espace/demandes", { ...demande, fichiers: undefined }), setErr).then(async (r: any) => {
    if (!r) return;
    const ko = await joindre(r.id, demande.fichiers);
    setDemande(null); setOk(`Demande ${r.numero} envoyée au service RH.${ko ? " " + ko : ""}`); setOnglet("demandes"); reload();
  });
  /** Envoie les justificatifs d'une demande ; rend le message d'erreur du premier fichier refusé. */
  const joindre = async (id: number, fichiers?: File[] | FileList | null) => {
    for (const f of Array.from(fichiers ?? [])) {
      const fd = new FormData(); fd.append("fichier", f);
      try { await api.envoyer(`/espace/demandes/${id}/pieces`, fd); } catch (e: any) { return `${f.name} : ${e?.message ?? e}`; }
    }
    return null;
  };
  const nouvelleDemande = (type = "AttestationTravail", objet = "") => { setErr(null); setDemande({ type, objet: objet || TYPES_DEMANDE[type], details: "", montant: null, mensualites: null }); };
  const conge = data.typesAbsence.find((t: any) => t.decompteConges) ?? data.typesAbsence[0];

  return (
    <>
      <PageHeader titre="Mon espace">
        <a className="btn" href="/impression/badges?moi=1&support=carte" target="_blank" rel="noreferrer">Mon badge</a>
        <button className="btn" onClick={() => { setErr(null); setMdp({ actuel: "", nouveau: "", confirmation: "" }); }}>Changer mon mot de passe</button>
      </PageHeader>
      {p.espaceMessage && <Info>{p.espaceMessage}</Info>}
      {ok && <div className="alerte succes">{ok}</div>}
      <Erreur msg={err} />

      <div className="carte espace-entete">
        <div className="photo-employe">{e.photoBase64 ? <img src={e.photoBase64} alt="" /> : <div className="photo-vide">{(e.prenom?.[0] ?? "") + (e.nom?.[0] ?? "")}</div>}</div>
        <div>
          <h2 style={{ margin: 0 }} data-no-i18n>{e.civilite} {e.prenom} {e.nom}</h2>
          <div className="aide">{[e.fonction, e.service].filter(Boolean).join(" · ")}</div>
          <div className="aide">Matricule <b data-no-i18n>{e.matricule}</b> · au sein de la société depuis le {date(e.dateAnciennete ?? e.dateEmbauche)}
            {e.responsable && <> · responsable : <span data-no-i18n>{e.responsable}</span></>}</div>
          {data.contrat && <div className="aide">Contrat {TYPES_CONTRAT[data.contrat.type] ?? data.contrat.type}{data.contrat.dateFin ? ` jusqu'au ${date(data.contrat.dateFin)}` : ""}</div>}
        </div>
      </div>

      <div className="kpis" style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(170px, 1fr))", gap: 12, margin: "14px 0" }}>
        <div className="carte kpi"><div className="aide">Solde de congés</div><div className="kpi-valeur"><b>{j(s?.solde)}</b></div>
          <div className="aide">acquis {j(s?.acquis)} · pris {j(s?.pris)}{s?.enAttente > 0 ? ` · ${j(s.enAttente)} en attente` : ""}</div></div>
        {pr && <div className="carte kpi"><div className="aide">Présence ce mois-ci</div><div className="kpi-valeur"><b>{pr.presents} j</b></div>
          <div className="aide">{pr.retards} retard(s){pr.minutesRetard ? ` (${hm(pr.minutesRetard)})` : ""} · {pr.absents} absence(s){pr.heuresSupMin ? ` · ${hm(pr.heuresSupMin)} sup.` : ""}</div></div>}
        {p.paieActive && <div className="carte kpi"><div className="aide">Avances et prêts</div><div className="kpi-valeur"><b>{money(resteprets)}</b></div>
          <div className="aide">reste à rembourser{data.prets.length ? ` · ${data.prets.length} en cours` : ""}</div></div>}
        <div className="carte kpi"><div className="aide">Demandes en attente</div>
          <div className="kpi-valeur"><b>{data.absences.filter((x: any) => x.statut === "Demandee").length + data.demandes.filter((x: any) => x.statut === "Envoyee" || x.statut === "EnCours").length}</b></div>
          <div className="aide">congés, autorisations et autres demandes</div></div>
      </div>

      <div className="onglets">
        {[["conges", "Congés et autorisations"], ["demandes", "Mes demandes"], ...(p.espaceBulletins && p.paieActive ? [["bulletins", "Mes bulletins de paie"]] : []),
          ...(p.paieActive && data.prets.length ? [["prets", "Avances et prêts"]] : []), ["profil", "Mon profil"]].map(([k, l]) =>
          <button key={k} className={onglet === k ? "actif" : ""} onClick={() => setOnglet(k)}>{l}</button>)}
      </div>

      {onglet === "conges" && <>
        {p.espaceDemandesAbsence && <div className="filtres">
          <button className="btn primaire" onClick={() => { setErr(null); setAbsence({ typeAbsenceId: conge?.id, du: today(), au: today(), debutApresMidi: false, finMatin: false, heures: null, motif: "" }); }}>Demander un congé</button>
          <button className="btn" onClick={() => { setErr(null); setAbsence({ autorisation: true, typeAbsenceId: data.typesAbsence.find((t: any) => !t.decompteConges)?.id ?? conge?.id, du: today(), heures: 2, motif: "" }); }}>Demander une autorisation d'absence</button>
        </div>}
        <table className="table">
          <thead><tr><th>N°</th><th>Type</th><th>Période</th><th className="num">Durée</th><th>Motif</th><th>Statut</th><th>Réponse</th><th></th></tr></thead>
          <tbody>
            {data.absences.map((x: any) => (
              <tr key={x.id}><td>{x.numero}</td><td><span className="pastille" style={{ background: x.couleur }} /> {x.type}</td>
                <td>{x.du === x.au ? date(x.du) : `${date(x.du)} → ${date(x.au)}`}</td><td className="num">{x.heures ? `${x.heures} h` : j(x.nbJours)}</td>
                <td>{x.motif}</td><td><Badge statut={x.statut} libelle={STATUTS_ABS[x.statut]} /></td><td>{x.reponse}</td>
                <td>{x.statut === "Demandee" && <button className="btn petit lien" onClick={() => action(() => api.post(`/espace/absences/${x.id}/retirer`), setErr, "Retirer cette demande ?").then(reload)}>Retirer</button>}</td></tr>
            ))}
            {data.absences.length === 0 && <tr><td colSpan={8} className="vide">Aucune demande.</td></tr>}
          </tbody>
        </table>
      </>}

      {onglet === "demandes" && <>
        <div className="filtres">
          <button className="btn primaire" onClick={() => nouvelleDemande()}>+ Nouvelle demande</button>
          <button className="btn" onClick={() => nouvelleDemande("AttestationTravail")}>Attestation de travail</button>
          <button className="btn" onClick={() => nouvelleDemande("AttestationSalaire")}>Attestation de salaire</button>
          {p.paieActive && <button className="btn" onClick={() => nouvelleDemande("Avance")}>Avance sur salaire</button>}
        </div>
        <table className="table">
          <thead><tr><th>N°</th><th>Date</th><th>Demande</th><th>Objet</th><th className="num">Montant</th><th>Statut</th><th>Réponse du service RH</th><th></th></tr></thead>
          <tbody>
            {data.demandes.map((x: any) => (
              <tr key={x.id}><td>{x.numero}</td><td>{date(x.creeLe?.slice(0, 10))}</td><td>{TYPES_DEMANDE[x.type]}</td><td>{x.objet}{x.details && <div className="aide">{x.details}</div>}</td>
                <td className="num">{x.montant != null ? money(x.montant) : ""}{x.mensualites ? <div className="aide">{x.mensualites} mois</div> : null}</td>
                <td><Badge statut={STATUTS_DEMANDE[x.statut][0]} libelle={STATUTS_DEMANDE[x.statut][1]} /></td><td>{x.reponse}
                  {x.pieces?.map((pj: any) => <div key={pj.id} className="nowrap">📎 <a href={`/api/espace/pieces/${pj.id}`} data-no-i18n>{pj.nomFichier}</a>
                    {pj.deMoi ? <span className="aide"> (envoyé par vous)</span> : <a className="aide" href={`/api/espace/pieces/${pj.id}?apercu=true`} target="_blank" rel="noreferrer"> · ouvrir</a>}
                    {pj.deMoi && x.statut === "Envoyee" && <button className="btn petit lien" onClick={() => action(() => api.del(`/espace/pieces/${pj.id}`).then(() => true), setErr, `Retirer ${pj.nomFichier} ?`).then(reload)}>✕</button>}</div>)}</td>
                <td className="nowrap">{(x.statut === "Envoyee" || x.statut === "EnCours") && <label className="btn petit lien">+ Joindre un fichier
                  <input type="file" multiple accept=".pdf,.jpg,.jpeg,.png,.docx,.xlsx" style={{ display: "none" }} onChange={async (ev) => {
                    const ko = await joindre(x.id, ev.target.files); ev.target.value = ""; setErr(ko); reload();
                  }} /></label>}
                  {x.statut === "Envoyee" && <button className="btn petit lien" onClick={() => action(() => api.post(`/espace/demandes/${x.id}/retirer`), setErr, "Retirer cette demande ?").then(reload)}>Retirer</button>}</td></tr>
            ))}
            {data.demandes.length === 0 && <tr><td colSpan={8} className="vide">Aucune demande.</td></tr>}
          </tbody>
        </table>
      </>}

      {onglet === "bulletins" && (
        <table className="table">
          <thead><tr><th>Mois</th><th className="num">Brut</th><th className="num">Net à payer</th><th>Paiement</th><th></th></tr></thead>
          <tbody>
            {bulletins?.map((b) => <tr key={b.id}><td>{MOIS[b.mois]} {b.annee}</td><td className="num">{money(b.brut)}</td><td className="num"><b>{money(b.netAPayer)}</b></td>
              <td>{b.paye ? <Badge statut="Paye" libelle="Payé" /> : ""}</td>
              <td><a className="btn petit" href={`/impression/espace/bulletin/${b.id}`} target="_blank" rel="noreferrer">Voir / imprimer</a></td></tr>)}
            {bulletins?.length === 0 && <tr><td colSpan={5} className="vide">Aucun bulletin validé pour l'instant.</td></tr>}
          </tbody>
        </table>
      )}

      {onglet === "prets" && (
        <table className="table">
          <thead><tr><th>Type</th><th>Date</th><th className="num">Montant</th><th className="num">Mensualité</th><th className="num">Remboursé</th><th className="num">Reste</th><th>Motif</th></tr></thead>
          <tbody>{data.prets.map((x: any) => <tr key={x.id}><td>{x.type === "Avance" ? "Avance" : "Prêt"}</td><td>{date(x.date)}</td><td className="num">{money(x.montant)}</td>
            <td className="num">{money(x.mensualite)}</td><td className="num">{money(x.rembourse)}</td><td className="num"><b>{money(x.reste)}</b></td><td>{x.motif}</td></tr>)}</tbody>
        </table>
      )}

      {onglet === "profil" && <>
        <div className="carte form-grille">
          <Field label="Adresse"><span data-no-i18n>{[e.adresse, e.codePostal, e.ville].filter(Boolean).join(" ") || "—"}</span></Field>
          <Field label="Téléphone"><span data-no-i18n>{e.telephone || "—"}</span></Field>
          <Field label="Email"><span data-no-i18n>{e.email || e.emailPro || "—"}</span></Field>
          <Field label="Situation familiale"><span>{SITUATIONS[e.situationFamiliale] ?? e.situationFamiliale} · {e.enfantsACharge} enfant(s) à charge</span></Field>
          <Field label="CIN"><span data-no-i18n>{e.cin || "—"}</span></Field>
          <Field label="N° CNSS"><span data-no-i18n>{e.numeroCnss || "—"}</span></Field>
          <Field label="RIB"><span data-no-i18n>{e.rib || "—"}</span></Field>
          <Field label="Personne à prévenir"><span data-no-i18n>{e.urgenceNom ? `${e.urgenceNom} (${e.urgenceLien ?? ""}) ${e.urgenceTelephone ?? ""}` : "—"}</span></Field>
        </div>
        <div className="filtres"><button className="btn" onClick={() => nouvelleDemande("ModificationDonnees", "Mise à jour de mes informations")}>Signaler un changement (adresse, téléphone, RIB, situation familiale…)</button></div>
      </>}

      {absence && (
        <Modal titre={absence.autorisation ? "Demande d'autorisation d'absence" : "Demande de congé"} onClose={() => setAbsence(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Type"><select value={absence.typeAbsenceId ?? ""} onChange={(x) => setAbsence({ ...absence, typeAbsenceId: Number(x.target.value) })}>
              {data.typesAbsence.map((t: any) => <option key={t.id} value={t.id}>{t.libelle}</option>)}</select></Field>
            {absence.autorisation ? <>
              <Field label="Date"><input {...bind(absence, setAbsence).date("du")} /></Field>
              <Field label="Nombre d'heures"><input {...bind(absence, setAbsence).num("heures")} step="0.5" /></Field>
            </> : <>
              <Field label="Du"><input {...bind(absence, setAbsence).date("du")} /></Field>
              <Field label="Au (inclus)"><input {...bind(absence, setAbsence).date("au")} /></Field>
              <Field label="Demi-journées"><span>
                <label><input {...bind(absence, setAbsence).check("debutApresMidi")} /> début l'après-midi</label>{" "}
                <label><input {...bind(absence, setAbsence).check("finMatin")} /> fin le matin</label></span></Field>
            </>}
            <Field label="Motif" large><textarea rows={2} value={absence.motif ?? ""} onChange={(x) => setAbsence({ ...absence, motif: x.target.value })} /></Field>
          </div>
          {!absence.autorisation && s && <p className="aide">Solde actuel : <b>{j(s.solde)}</b>{s.enAttente > 0 ? ` (dont ${j(s.enAttente)} déjà demandés en attente)` : ""}.</p>}
          {data.typesAbsence.find((t: any) => t.id === absence.typeAbsenceId)?.justificatifRequis && <Info>Un justificatif est demandé pour ce type d'absence : remettez-le au service RH.</Info>}
          <div className="modal-actions"><button className="btn primaire" onClick={envoyerAbsence}>Envoyer la demande</button></div>
        </Modal>
      )}

      {demande && (
        <Modal titre="Nouvelle demande au service RH" onClose={() => setDemande(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Demande"><select value={demande.type} onChange={(x) => setDemande({ ...demande, type: x.target.value, objet: TYPES_DEMANDE[x.target.value] })}>
              {Object.entries(TYPES_DEMANDE).filter(([k]) => p.paieActive || (k !== "Avance" && k !== "Pret")).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></Field>
            <Field label="Objet"><input {...bind(demande, setDemande).text("objet")} /></Field>
            {(demande.type === "Avance" || demande.type === "Pret") && <>
              <Field label="Montant demandé"><input type="number" value={demande.montant ?? ""} onChange={(x) => setDemande({ ...demande, montant: x.target.value === "" ? null : Number(x.target.value) })} /></Field>
              <Field label="Remboursement souhaité (mois)"><input type="number" min={1} value={demande.mensualites ?? ""} onChange={(x) => setDemande({ ...demande, mensualites: x.target.value === "" ? null : Number(x.target.value) })} /></Field>
            </>}
            <Field label={demande.type === "ModificationDonnees" ? "Nouvelles informations (ancienne et nouvelle valeur)" : "Précisions"} large>
              <textarea rows={4} value={demande.details ?? ""} onChange={(x) => setDemande({ ...demande, details: x.target.value })}
                placeholder={demande.type === "AttestationSalaire" ? "Ex. : pour un dossier de crédit bancaire, 3 derniers mois" : demande.type === "ModificationDonnees" ? "Ex. : nouvelle adresse : …" : ""} /></Field>
            <Field label="Pièces jointes (facultatif : copie de CIN, RIB, justificatif…)" large>
              <input type="file" multiple accept=".pdf,.jpg,.jpeg,.png,.docx,.xlsx" onChange={(x) => setDemande({ ...demande, fichiers: x.target.files ? Array.from(x.target.files) : [] })} /></Field>
          </div>
          <div className="modal-actions"><button className="btn primaire" onClick={envoyerDemande}>Envoyer</button></div>
        </Modal>
      )}

      {mdp && (
        <Modal titre="Changer mon mot de passe" onClose={() => setMdp(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Mot de passe actuel"><input type="password" autoComplete="current-password" value={mdp.actuel} onChange={(x) => setMdp({ ...mdp, actuel: x.target.value })} /></Field>
            <Field label="Nouveau mot de passe" aide="8 caractères minimum"><input type="password" autoComplete="new-password" value={mdp.nouveau} onChange={(x) => setMdp({ ...mdp, nouveau: x.target.value })} /></Field>
            <Field label="Confirmation"><input type="password" autoComplete="new-password" value={mdp.confirmation} onChange={(x) => setMdp({ ...mdp, confirmation: x.target.value })} /></Field>
          </div>
          <div className="modal-actions"><button className="btn primaire" onClick={() => {
            if (mdp.nouveau !== mdp.confirmation) { setErr("Les deux mots de passe ne correspondent pas."); return; }
            action(() => api.post("/auth/mot-de-passe", { actuel: mdp.actuel, nouveau: mdp.nouveau }).then(() => true), setErr).then((r) => { if (r) { setMdp(null); setOk("Mot de passe changé."); } });
          }}>Enregistrer</button></div>
        </Modal>
      )}
    </>
  );
}
