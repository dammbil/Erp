import { useEffect, useState } from "react";
import { useParams, useSearchParams } from "react-router-dom";
import { api } from "../api";
import { date } from "../format";
import "./print.css";

const civ = (e: any) => (e.civilite ? `${e.civilite} ` : e.sexe === "Femme" ? "Mme " : "M. ");
const appel = (e: any) => (e.sexe === "Femme" || /^(mme|mlle)/i.test(e.civilite ?? "") ? "Madame" : "Monsieur");
const sansPoint = (t?: string) => (t ?? "").trim().replace(/[.\s]+$/, "");

/** Lettre de notification d'une sanction disciplinaire (avertissement, blâme, mise à pied…) ou convocation à l'entretien préalable. */
export default function PrintSanction() {
  const { id } = useParams();
  const [sp] = useSearchParams();
  const convocation = sp.get("doc") === "convocation";
  const [d, setD] = useState<any>(null);
  const [rh, setRh] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    api.get(`/rh/sanctions/${id}`).then((x) => {
      setD(x);
      document.title = `${convocation ? "Convocation" : "Sanction"} ${x.sanction.numero}`;
      return api.get("/rh/parametres").then(setRh).catch(() => null);
    }).then(() => setTimeout(() => window.print(), 400)).catch((e) => setErr(e.message));
  }, [id, convocation]);
  if (err) return <div className="print-chargement">{err}</div>;
  if (!d) return <div className="print-chargement">Chargement…</div>;
  const s = d.sanction, e = s.employe, soc = d.societe ?? {};
  const signataire = rh?.responsableRh || "La Direction";
  const ville = soc.ville || "……";
  const map = s.type === "MiseAPiedConservatoire" || s.type === "MiseAPiedDisciplinaire";
  return (
    <div className="print-page rh-doc">
      <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer / PDF</button></div>
      <header className="rh-entete">
        {soc.logoBase64 && <img className="logo" src={soc.logoBase64} alt="" />}
        <div><b>{soc.raisonSociale}</b><br />{soc.adresse} {soc.codePostal} {soc.ville}<br />{soc.telephone && <>Tél. : {soc.telephone}</>}</div>
      </header>
      <div className="rh-corps">
        <p style={{ textAlign: "right" }}>{ville}, le {date(convocation ? s.dateConvocation : s.dateNotification ?? s.dateDecision)}</p>
        <p style={{ marginLeft: "55%" }}>{civ(e)}<b>{e.prenom} {e.nom}</b><br />Matricule {e.matricule}{e.fonction?.libelle ? <><br />{e.fonction.libelle}</> : ""}
          {e.adresse ? <><br />{e.adresse} {e.codePostal} {e.ville}</> : ""}</p>
        <p><b>Remise en main propre contre décharge / lettre recommandée avec accusé de réception</b></p>
        {convocation ? <>
          <p><b>Objet :</b> convocation à un entretien préalable à une éventuelle sanction disciplinaire — réf. {s.numero}</p>
          <p>{appel(e)},</p>
          <p>Nous vous informons que nous envisageons de prendre à votre encontre une sanction disciplinaire pour les faits suivants, survenus le {date(s.dateFaits)} :</p>
          <p className="pre">{s.faits}</p>
          <p>Nous vous convoquons à un entretien le <b>{date(s.dateEntretien) || "……"}</b> au siège de la société, afin de recueillir vos explications.
            Vous pouvez vous faire assister lors de cet entretien par une personne de votre choix appartenant au personnel de l'entreprise.</p>
          {s.type === "MiseAPiedConservatoire" && s.du && <p>Compte tenu de la gravité des faits, vous êtes mis(e) à pied à titre conservatoire à compter du <b>{date(s.du)}</b>, dans l'attente de la décision.</p>}
        </> : <>
          <p><b>Objet :</b> notification d'une sanction disciplinaire — {d.libelle.toLowerCase()} — réf. {s.numero}</p>
          <p>{appel(e)},</p>
          <p>Le {date(s.dateFaits)}, les faits suivants vous sont reprochés :</p>
          <p className="pre">{s.faits}</p>
          {s.dateEntretien && <p>Lors de l'entretien du {date(s.dateEntretien)}{s.compteRenduEntretien ? <>, vos explications ont été les suivantes : <span className="pre">{sansPoint(s.compteRenduEntretien)}</span></> : ", vos explications n'ont pas permis de modifier notre appréciation des faits"}.</p>}
          <p>En conséquence, nous avons décidé de vous notifier par la présente un(e) <b>{d.libelle.toLowerCase()}</b>.</p>
          {map && s.du && <p>Cette mise à pied s'applique du <b>{date(s.du)}</b> au <b>{date(s.au)}</b> inclus ({d.joursOuvrables} jour(s) ouvrable(s)){s.sansSalaire ? ", sans rémunération pour cette période" : ", avec maintien de la rémunération"}.
            Vous devrez reprendre votre poste le {date(nextDay(s.au))}.</p>}
          {s.decision && <p className="pre">{s.decision}</p>}
          {d.anterieures?.length > 0 && <p>Nous vous rappelons les sanctions déjà notifiées : {d.anterieures.map((a: any) => `${a.numero} du ${date(a.dateDecision)}`).join(", ")}.</p>}
          <p>Nous espérons que cette mesure vous amènera à modifier votre comportement ; à défaut, nous serions amenés à prendre des mesures plus graves.</p>
        </>}
        <p>Veuillez agréer, {appel(e)}, l'expression de nos salutations distinguées.</p>
      </div>
      <div className="rh-sign2"><div>{signataire}<br /><small>(cachet et signature)</small></div><div>Reçu le ……………… par le salarié<br /><small>(signature)</small></div></div>
    </div>
  );
}

function nextDay(iso?: string) {
  if (!iso) return null;
  const x = new Date(iso + "T00:00:00");
  x.setDate(x.getDate() + 1);
  return `${x.getFullYear()}-${String(x.getMonth() + 1).padStart(2, "0")}-${String(x.getDate()).padStart(2, "0")}`;
}
