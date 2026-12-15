import { useEffect, useState } from "react";
import { useParams, useSearchParams } from "react-router-dom";
import { api } from "../api";
import { date, money } from "../format";
import { enLettres } from "../lettres";
import { TYPES_CONTRAT } from "../pages/Rh";
import "./print.css";

const civ = (e: any) => (e.civilite ? `${e.civilite} ` : e.sexe === "Femme" ? "Mme " : "M. ");
const ne = (e: any) => (e.sexe === "Femme" ? "née" : "né");
const lettres = (n: number) => { const t = enLettres(n); return t[0].toLowerCase() + t.slice(1); };
const MOIS = ["", "janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre"];

/** Documents RH : attestation de travail, attestation de salaire, certificat de travail, fiche individuelle, contrat de travail. */
export default function PrintRh() {
  const { type, id } = useParams();
  const [sp, setSp] = useSearchParams();
  const nbMois = Number(sp.get("mois") ?? 3);
  const detail = sp.get("detail") !== "0";
  const [d, setD] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    // Attestation de salaire : derniers bulletins validés si l'utilisateur lit la paie, sinon le salaire de base de la fiche
    const charger = type === "contrat"
      ? api.get(`/rh/contrats/${id}`).then((c) => api.get(`/rh/employes/${c.contrat.employeId}/document`).then((x) => ({ ...x, contrat: c.contrat })))
      : type === "salaire"
        ? api.get(`/rh/employes/${id}/document?salaires=${nbMois}`).catch(() => api.get(`/rh/employes/${id}/document`))
        : api.get(`/rh/employes/${id}/document`);
    charger.then((x) => {
      setD(x);
      document.title = `${type} ${x.employe.matricule}`;
      setTimeout(() => window.print(), 400);
    }).catch((e) => setErr(e.message));
  }, [type, id, nbMois]);
  if (err) return <div className="print-chargement">{err}</div>;
  if (!d) return <div className="print-chargement">Chargement…</div>;
  const { employe: e, contrat: c, societe: s, parametres: p } = d;
  const soc = s ?? {};
  const signataire = p?.responsableRh || "La Direction";
  const ville = soc.ville || "……";
  const entete = (
    <header className="rh-entete">
      {soc.logoBase64 && <img className="logo" src={soc.logoBase64} alt="" />}
      <div><b>{soc.raisonSociale}</b><br />{soc.adresse} {soc.codePostal} {soc.ville}<br />
        {soc.matriculeFiscal && <>MF : {soc.matriculeFiscal}<br /></>}{p?.numeroCnssEmployeur && <>N° employeur CNSS : {p.numeroCnssEmployeur}<br /></>}
        {soc.telephone && <>Tél. : {soc.telephone}</>}{soc.email && <> · {soc.email}</>}</div>
    </header>
  );
  const identite = <>{civ(e)}<b>{e.prenom} {e.nom}</b>, {ne(e)} le {date(e.dateNaissance) || "……"}{e.lieuNaissance ? ` à ${e.lieuNaissance}` : ""}, titulaire de la CIN n° <b>{e.cin || "……"}</b>{e.cinDelivreLe ? ` délivrée le ${date(e.cinDelivreLe)}` : ""}{e.cinDelivreA ? ` à ${e.cinDelivreA}` : ""}{e.numeroCnss ? <>, immatriculé(e) à la CNSS sous le n° <b>{e.numeroCnss}</b></> : ""}</>;
  const poste = e.fonction?.libelle || e.qualification || "……";
  let corps;
  if (type === "attestation") corps = (
    <>
      <h1 className="rh-titre">ATTESTATION DE TRAVAIL</h1>
      <p>Nous soussignés, <b>{soc.raisonSociale}</b>, représentée par {signataire}, attestons par la présente que :</p>
      <p>{identite},</p>
      <p>est employé(e) au sein de notre société depuis le <b>{date(e.dateAnciennete ?? e.dateEmbauche)}</b> en qualité de <b>{poste}</b>
        {e.service?.libelle ? <>, au service {e.service.libelle}</> : ""}{c ? <>, sous contrat <b>{TYPES_CONTRAT[c.type]}</b>{c.dateFin ? ` jusqu'au ${date(c.dateFin)}` : ""}</> : ""}, et fait toujours partie de notre effectif à ce jour.</p>
      <p>Cette attestation est délivrée à l'intéressé(e), sur sa demande, pour servir et valoir ce que de droit.</p>
    </>
  );
  else if (type === "salaire") {
    const bs: any[] = d.salaires ?? [];
    const brut = bs.reduce((t, b) => t + b.brut, 0), net = bs.reduce((t, b) => t + b.netAPayer, 0);
    const bm = bs.length ? Math.round((brut / bs.length) * 1000) / 1000 : 0, nm = bs.length ? Math.round((net / bs.length) * 1000) / 1000 : 0;
    const mois = (b: any) => `${MOIS[b.mois]} ${b.annee}`;
    const base = c?.salaireBase ?? e.salaireBase;
    corps = (
      <>
        <h1 className="rh-titre">ATTESTATION DE SALAIRE</h1>
        <p>Nous soussignés, <b>{soc.raisonSociale}</b>, représentée par {signataire}, attestons par la présente que :</p>
        <p>{identite},</p>
        <p>est employé(e) au sein de notre société depuis le <b>{date(e.dateAnciennete ?? e.dateEmbauche)}</b> en qualité de <b>{poste}</b>
          {c ? <>, sous contrat <b>{TYPES_CONTRAT[c.type]}</b></> : ""}{bs.length > 0
            ? <>, et perçoit un salaire mensuel brut moyen de <b>{money(bm)} dinars</b> ({lettres(bm)}), soit un salaire net moyen de <b>{money(nm)} dinars</b> ({lettres(nm)}),
              calculé sur {bs.length === 1 ? `le mois de ${mois(bs[0])}` : `les ${bs.length} derniers mois (${mois(bs[0])} à ${mois(bs[bs.length - 1])})`}.</>
            : <>, et perçoit un salaire de base {e.typeSalaire === "Horaire" ? "horaire" : "mensuel"} brut de <b>{money(base)} dinars</b> ({lettres(base)}).</>}</p>
        {bs.length > 0 && detail && <table className="rh-fiche"><thead><tr><th>Mois</th><th className="num">Salaire brut</th><th className="num">Net à payer</th></tr></thead><tbody>
          {bs.map((b) => <tr key={b.numero}><td>{mois(b)}</td><td className="num">{money(b.brut)}</td><td className="num">{money(b.netAPayer)}</td></tr>)}
          <tr><th>Total</th><th className="num">{money(brut)}</th><th className="num">{money(net)}</th></tr>
        </tbody></table>}
        <p>Cette attestation est délivrée à l'intéressé(e), sur sa demande, pour servir et valoir ce que de droit.</p>
      </>
    );
  }
  else if (type === "certificat") corps = (
    <>
      <h1 className="rh-titre">CERTIFICAT DE TRAVAIL</h1>
      <p>Nous soussignés, <b>{soc.raisonSociale}</b>, représentée par {signataire}, certifions que :</p>
      <p>{identite},</p>
      <p>a été employé(e) au sein de notre société du <b>{date(e.dateAnciennete ?? e.dateEmbauche)}</b> au <b>{date(e.dateSortie) || "……"}</b> en qualité de <b>{poste}</b>{e.categorie ? `, catégorie ${e.categorie}` : ""}{e.echelon ? `, échelon ${e.echelon}` : ""}.</p>
      <p>{civ(e)}{e.nom} nous quitte libre de tout engagement.</p>
      <p>Le présent certificat est délivré pour servir et valoir ce que de droit.</p>
    </>
  );
  else if (type === "contrat" && c) corps = (
    <>
      <h1 className="rh-titre">{c.avenant ? "AVENANT AU CONTRAT DE TRAVAIL" : `CONTRAT DE TRAVAIL ${["Cdi"].includes(c.type) ? "À DURÉE INDÉTERMINÉE" : ["Cdd", "Saisonnier", "Chantier"].includes(c.type) ? "À DURÉE DÉTERMINÉE" : `— ${TYPES_CONTRAT[c.type].toUpperCase()}`}`}<small>N° {c.numero}</small></h1>
      <p><b>Entre les soussignés :</b></p>
      <p><b>{soc.raisonSociale}</b>{soc.formeJuridique ? `, ${soc.formeJuridique}` : ""}, sise {soc.adresse} {soc.codePostal} {soc.ville}, MF {soc.matriculeFiscal}{p?.numeroCnssEmployeur ? `, affiliée à la CNSS sous le n° ${p.numeroCnssEmployeur}` : ""}, représentée par {signataire}, ci-après « l'employeur »,</p>
      <p><b>Et</b> {identite}, demeurant {e.adresse} {e.codePostal} {e.ville}, ci-après « le salarié ».</p>
      <p>Il a été convenu ce qui suit, conformément au Code du travail{p?.conventionCollective ? ` et à la convention collective ${p.conventionCollective}` : ""} :</p>
      <h3>Article 1 — Engagement et fonctions</h3>
      <p>Le salarié est engagé en qualité de <b>{poste}</b>{c.categorie ? `, catégorie ${c.categorie}` : ""}{c.echelon ? `, échelon ${c.echelon}` : ""}, à compter du <b>{date(c.dateDebut)}</b>{c.lieuTravail || e.lieuTravail ? `, au lieu de travail : ${c.lieuTravail || e.lieuTravail}` : ""}.</p>
      <h3>Article 2 — Durée</h3>
      <p>{c.dateFin ? <>Le présent contrat est conclu pour une durée déterminée du <b>{date(c.dateDebut)}</b> au <b>{date(c.dateFin)}</b>.</> : "Le présent contrat est conclu pour une durée indéterminée."}
        {c.finPeriodeEssai ? <> Il comporte une période d'essai prenant fin le <b>{date(c.finPeriodeEssai)}</b>, durant laquelle chaque partie peut y mettre fin sans indemnité.</> : ""}</p>
      <h3>Article 3 — Durée du travail</h3>
      <p>La durée hebdomadaire du travail est fixée à <b>{c.heuresHebdomadaires} heures</b>, selon les horaires en vigueur dans l'entreprise.</p>
      <h3>Article 4 — Rémunération</h3>
      <p>Le salarié percevra un salaire de base {e.typeSalaire === "Horaire" ? "horaire" : "mensuel"} brut de <b>{money(c.salaireBase)} dinars</b>{c.avantages ? <>, ainsi que les avantages suivants : {c.avantages}</> : ""}.</p>
      <h3>Article 5 — Congés</h3>
      <p>Le salarié bénéficie des congés payés prévus par la législation et la convention applicables.</p>
      {c.clauses && <><h3>Article 6 — Clauses particulières</h3><p className="pre">{c.clauses}</p></>}
      <h3>Article {c.clauses ? 7 : 6} — Rupture</h3>
      <p>Hors période d'essai, chaque partie respectera un préavis de {c.preavisJours || 30} jours, sauf faute grave ou force majeure.</p>
    </>
  );
  else corps = (
    <>
      <h1 className="rh-titre">FICHE INDIVIDUELLE<small>{e.matricule}</small></h1>
      {e.photoBase64 && <img src={e.photoBase64} alt="" className="rh-photo" />}
      <table className="rh-fiche"><tbody>
        {[["Nom et prénom", `${civ(e)}${e.prenom} ${e.nom}`], ["Nom en arabe", e.nomArabe], ["Naissance", `${date(e.dateNaissance)} ${e.lieuNaissance ?? ""}`], ["Nationalité", e.nationalite],
          ["CIN", `${e.cin ?? ""} ${e.cinDelivreLe ? `du ${date(e.cinDelivreLe)}` : ""} ${e.cinDelivreA ?? ""}`], ["Situation familiale", `${e.situationFamiliale} — ${e.enfantsACharge} enfant(s) à charge${e.chefDeFamille ? " — chef de famille" : ""}`],
          ["Adresse", `${e.adresse ?? ""} ${e.codePostal ?? ""} ${e.ville ?? ""} ${e.gouvernorat ?? ""}`], ["Téléphone / email", `${e.telephone ?? ""} ${e.email ?? ""}`],
          ["Personne à prévenir", `${e.urgenceNom ?? ""} ${e.urgenceLien ? `(${e.urgenceLien})` : ""} ${e.urgenceTelephone ?? ""}`],
          ["Embauche / ancienneté", `${date(e.dateEmbauche)}${e.dateAnciennete ? ` / ${date(e.dateAnciennete)}` : ""}`], ["Service / fonction", `${e.service?.libelle ?? ""} / ${poste}`],
          ["Catégorie / échelon", `${e.categorie ?? ""} ${e.echelon ?? ""}`], ["Contrat", c ? `${TYPES_CONTRAT[c.type]} ${c.numero} du ${date(c.dateDebut)}${c.dateFin ? ` au ${date(c.dateFin)}` : ""}` : ""],
          ["CNSS", `${e.numeroCnss ?? ""} ${e.dateAffiliationCnss ? `depuis le ${date(e.dateAffiliationCnss)}` : ""}`], ["Paiement du salaire", `${e.modePaiementSalaire ?? ""} ${e.rib ?? ""}`],
          ["Formation", `${e.niveauEtude ?? ""} ${e.diplome ?? ""} ${e.specialite ?? ""}`], ["Pointeuse", e.dispenseePointage ? "Dispensé" : `${e.codePointeuse ?? ""} ${e.carteRfid ? `badge ${e.carteRfid}` : ""}`],
          ["Sortie", e.dateSortie ? `${date(e.dateSortie)} — ${e.motifSortie ?? ""}` : ""]].map(([k, v]) => <tr key={k}><th>{k}</th><td>{v}</td></tr>)}
      </tbody></table>
    </>
  );
  return (
    <div className="print-page rh-doc">
      <div className={`no-print barre-print${type === "salaire" ? " avec-options" : ""}`}>
        {type === "salaire" && <>
          <select value={nbMois} onChange={(x) => { sp.set("mois", x.target.value); setSp(sp, { replace: true }); }}>
            {[1, 3, 6, 12].map((n) => <option key={n} value={n}>{n === 1 ? "Dernier mois" : `${n} derniers mois`}</option>)}</select>
          <label><input type="checkbox" checked={detail} onChange={(x) => { sp.set("detail", x.target.checked ? "1" : "0"); setSp(sp, { replace: true }); }} /> détail par mois</label>
        </>}
        <button onClick={() => window.print()}>Imprimer / PDF</button></div>
      {entete}
      <div className="rh-corps">{corps}</div>
      {type === "contrat"
        ? <div className="rh-sign2"><div>L'employeur<br /><small>(cachet et signature)</small></div><div>Le salarié<br /><small>(« lu et approuvé », signature)</small></div></div>
        : <div className="rh-sign">Fait à {ville}, le {new Date().toLocaleDateString()}<br /><br />{signataire}<br /><small>(cachet et signature)</small></div>}
    </div>
  );
}
