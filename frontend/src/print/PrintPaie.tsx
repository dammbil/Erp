import { useEffect, useState } from "react";
import { useParams } from "react-router-dom";
import { api } from "../api";
import { date, money } from "../format";
import { enLettres } from "../lettres";
import { TYPES_CONTRAT } from "../pages/Rh";
import { MOIS } from "../pages/RhPaie";
import "./print.css";

const m3 = (v: any) => money(v ?? 0);

/** Bulletin de paie et certificat de retenue d'impôt sur salaires. */
export default function PrintPaie() {
  const { id } = useParams();
  const type = window.location.pathname.includes("/bulletin/") ? "bulletin" : "retenue";
  const [d, setD] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const annee = Number(new URLSearchParams(window.location.search).get("annee")) || new Date().getFullYear();
  useEffect(() => {
    const charger = type === "bulletin" ? api.get(window.location.pathname.includes("/espace/") ? `/espace/bulletins/${id}` : `/rh/paie/bulletins/${id}`)
      : Promise.all([api.get(`/rh/paie/etats/annuel?annee=${annee}`), api.get(`/rh/employes/${id}/document`)]).then(([l, doc]) =>
        ({ ligne: (l as any[]).find((x) => String(x.employeId) === id), ...doc }));
    charger.then((x) => { setD(x); setTimeout(() => window.print(), 400); }).catch((e) => setErr(e.message));
  }, [type, id, annee]);
  if (err) return <div className="print-chargement">{err}</div>;
  if (!d) return <div className="print-chargement">Chargement…</div>;
  const soc = d.societe ?? {};
  const rh = d.rh ?? d.parametres ?? {};
  const entete = (
    <header className="rh-entete">
      {soc.logoBase64 && <img className="logo" src={soc.logoBase64} alt="" />}
      <div><b>{soc.raisonSociale}</b><br />{soc.adresse} {soc.codePostal} {soc.ville}<br />
        {soc.matriculeFiscal && <>N° fiscal : {soc.matriculeFiscal}<br /></>}{rh.numeroCnssEmployeur && <>N° établissement SSC : {rh.numeroCnssEmployeur}</>}</div>
    </header>
  );
  if (type === "retenue") {
    const l = d.ligne; const e = d.employe;
    return (
      <div className="print-page rh-doc">
        <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer / PDF</button></div>
        {entete}
        <h1 className="rh-titre">CERTIFICAT DE RETENUE D'IMPÔT<small>sur traitements et salaires — année {annee}</small></h1>
        {!l ? <p>Aucun bulletin pour ce salarié en {annee}.</p> : <>
          <table className="rh-fiche"><tbody>
            <tr><th>Bénéficiaire</th><td>{e.civilite} {e.prenom} {e.nom} — N° national {e.cin ?? "……"}</td></tr>
            <tr><th>Adresse</th><td>{e.adresse} {e.codePostal} {e.ville}</td></tr>
            <tr><th>Situation familiale</th><td>{l.situationFamiliale} — {l.enfantsACharge} enfant(s) à charge{l.chefDeFamille ? " — chef de famille" : ""}</td></tr>
            <tr><th>Période</th><td>de {MOIS[l.duMois]} à {MOIS[l.auMois]} {annee}</td></tr>
          </tbody></table>
          <table className="rh-fiche" style={{ marginTop: "6mm" }}><tbody>
            <tr><th>Salaire brut</th><td className="num">{m3(l.brut)}</td></tr>
            <tr><th>Cotisations sociales (SSC)</th><td className="num">{m3(l.cnss)}</td></tr>
            <tr><th>Revenu brut imposable</th><td className="num">{m3(l.imposable)}</td></tr>
            <tr><th>Frais professionnels</th><td className="num">{m3(l.frais)}</td></tr>
            <tr><th>Déductions pour charges de famille</th><td className="num">{m3(l.deductions)}</td></tr>
            <tr><th>Revenu net imposable</th><td className="num">{m3(l.netImposable)}</td></tr>
            <tr><th>Impôt sur le revenu retenu à la source</th><td className="num"><b>{m3(l.irpp)}</b></td></tr>
            <tr><th>Contribution sociale de solidarité</th><td className="num"><b>{m3(l.css)}</b></td></tr>
            <tr><th>Net servi</th><td className="num">{m3(l.net)}</td></tr>
          </tbody></table>
          <p style={{ marginTop: "6mm" }}>Nous certifions que les retenues ci-dessus ont été opérées et reversées au Trésor.</p>
        </>}
        <div className="rh-sign">Fait à {soc.ville || "……"}, le {new Date().toLocaleDateString()}<br /><br />{rh.responsableRh || "La Direction"}<br /><small>(cachet et signature)</small></div>
      </div>
    );
  }
  const b = d.bulletin;
  const gains = b.lignes.filter((l: any) => l.type !== "Cotisation");
  const cotis = b.lignes.filter((l: any) => l.type === "Cotisation");
  return (
    <div className="print-page bulletin-paie">
      <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer / PDF</button></div>
      <div className="bp-tete">
        {entete}
        <div className="bp-titre"><b>BULLETIN DE PAIE</b><br />{MOIS[b.mois]} {b.annee}<br /><small>{b.numero}</small></div>
      </div>
      <table className="bp-identite"><tbody>
        <tr><th>Matricule</th><td>{b.matricule}</td><th>Nom et prénom</th><td colSpan={3}><b>{b.nomComplet}</b></td></tr>
        <tr><th>N° national</th><td>{b.cin}</td><th>N° SSC</th><td>{b.numeroCnss}</td><th>Embauche</th><td>{date(b.dateEmbauche)}</td></tr>
        <tr><th>Fonction</th><td>{b.fonction}</td><th>Service</th><td>{b.service}</td><th>Contrat</th><td>{TYPES_CONTRAT[b.typeContrat] ?? ""}</td></tr>
        <tr><th>Catégorie / échelon</th><td>{b.categorie} {b.echelon}</td><th>Situation</th><td>{b.situationFamiliale}{b.chefDeFamille ? ", chef de famille" : ""}, {b.enfantsACharge} enf.</td><th>Jours / heures</th><td>{b.joursTravailles} j{b.heuresSup ? ` · ${b.heuresSup} h sup.` : ""}</td></tr>
      </tbody></table>
      <table className="bp-lignes">
        <thead><tr><th>Rubrique</th><th>Base</th><th>Taux / Qté</th><th>Gains</th><th>Retenues</th><th>Part patronale</th></tr></thead>
        <tbody>
          {gains.map((l: any) => <tr key={l.id}><td>{l.libelle}</td><td className="num">{l.base != null ? m3(l.base) : ""}</td><td className="num">{l.taux != null ? `${l.taux} %` : ""}{l.quantite != null ? ` ${l.quantite}` : ""}</td>
            <td className="num">{l.gain ? m3(l.gain) : ""}</td><td className="num">{l.retenue ? m3(l.retenue) : ""}</td><td></td></tr>)}
          <tr className="bp-sous"><td colSpan={3}>SALAIRE BRUT</td><td className="num">{m3(b.brut)}</td><td></td><td></td></tr>
          {cotis.map((l: any) => <tr key={l.id}><td>{l.libelle}</td><td className="num">{l.base != null ? m3(l.base) : ""}</td><td className="num">{l.taux != null ? `${l.taux} %` : ""}</td>
            <td></td><td className="num">{l.retenue ? m3(l.retenue) : ""}</td><td className="num">{l.patronal ? m3(l.patronal) : ""}</td></tr>)}
        </tbody>
        <tfoot>
          <tr><td colSpan={3}>Net imposable : {m3(b.netImposable)} (frais professionnels {m3(b.fraisProfessionnels)}, déductions {m3(b.deductions)})</td>
            <td className="num">{m3(b.brut)}</td><td className="num">{m3(b.cnssSalarie + b.irpp + b.css + b.autresRetenues)}</td><td className="num">{m3(b.cnssPatronal + b.accidentTravail + b.tfp + b.foprolos)}</td></tr>
          <tr className="bp-net"><td colSpan={4}>NET À PAYER{b.modePaiement ? ` — ${b.modePaiement}${b.rib ? ` RIB ${b.rib}` : ""}` : ""}</td><td className="num" colSpan={2}>{m3(b.netAPayer)}</td></tr>
        </tfoot>
      </table>
      <p className="bp-lettres">Arrêté le présent bulletin à la somme nette de : <b>{enLettres(b.netAPayer)}</b></p>
      {d.cumul && <table className="bp-cumul"><thead><tr><th>Cumuls {b.annee}</th><th>Brut</th><th>SSC</th><th>Net imposable</th><th>Impôt</th><th>Contrib. nat.</th><th>Net</th><th>Congés</th></tr></thead>
        <tbody><tr><td></td><td>{m3(d.cumul.brut)}</td><td>{m3(d.cumul.cnss)}</td><td>{m3(d.cumul.imposable)}</td><td>{m3(d.cumul.irpp)}</td><td>{m3(d.cumul.css)}</td><td>{m3(d.cumul.net)}</td>
          <td>{d.soldeConges != null ? `${Number(d.soldeConges).toFixed(2)} j` : ""}</td></tr></tbody></table>}
      <div className="bp-pied">Coût employeur du mois : {m3(b.coutEmployeur)} — Document à conserver sans limitation de durée.</div>
    </div>
  );
}
