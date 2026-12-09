import CodeBarre from "./CodeBarre";
import { date } from "../format";
import "./badge.css";

/** Modèle de badge (paramètres RH) : couleurs, champs affichés, code, verso. */
export type ModeleBadge = {
  badgeOrientation: string; badgeCouleur: string; badgeCouleurTexte: string; badgeTitre?: string | null; badgeSousTitre?: string | null;
  badgeLogo: boolean; badgePhoto: boolean; badgeMatricule: boolean; badgeFonction: boolean; badgeService: boolean; badgeNomArabe: boolean;
  badgeGroupeSanguin: boolean; badgeDateEmbauche: boolean; badgeCode: string; badgeContenuCode: string; badgeValiditeMois: number;
  badgeVerso: boolean; badgeTexteVerso?: string | null; badgeUrgence: boolean;
};

export const DIMENSIONS = (m: ModeleBadge) => (m.badgeOrientation === "Paysage" ? { l: 85.6, h: 54 } : { l: 54, h: 85.6 });

function valeurCode(e: any, m: ModeleBadge) {
  if (m.badgeContenuCode === "CodePointeuse") return e.codePointeuse || e.matricule;
  if (m.badgeContenuCode === "CarteRfid") return e.carteRfid || e.matricule;
  return e.matricule;
}

function validite(m: ModeleBadge) {
  if (!m.badgeValiditeMois) return null;
  const d = new Date();
  d.setMonth(d.getMonth() + m.badgeValiditeMois);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

/** Recto du badge CR80 (85,6 × 54 mm), en portrait ou en paysage. */
export function BadgeRecto({ e, m, societe }: { e: any; m: ModeleBadge; societe: any }) {
  const { l, h } = DIMENSIONS(m);
  const paysage = m.badgeOrientation === "Paysage";
  const code = valeurCode(e, m);
  const fin = validite(m);
  const titre = m.badgeTitre || societe?.raisonSociale || "";
  const photo = m.badgePhoto && (
    <div className="badge-photo">{e.photoBase64 ? <img src={e.photoBase64} alt="" /> : <span>{(e.prenom?.[0] ?? "") + (e.nom?.[0] ?? "")}</span>}</div>
  );
  const codeVisuel = m.badgeCode === "QR" ? <CodeBarre valeur={code} type="Qr" largeurMm={paysage ? 15 : 12} hauteurMm={paysage ? 15 : 12} />
    : m.badgeCode === "CodeBarres" ? <CodeBarre valeur={code} largeurMm={paysage ? 34 : 40} hauteurMm={8} taillePolice={6} /> : null;
  return (
    <div className={`badge-carte ${paysage ? "paysage" : "portrait"}${codeVisuel ? " avec-code" : ""}`} style={{ width: `${l}mm`, height: `${h}mm`, ["--badge-couleur" as any]: m.badgeCouleur, ["--badge-texte" as any]: m.badgeCouleurTexte }}>
      <div className="badge-bandeau">
        {m.badgeLogo && societe?.logoBase64 && <img className="badge-logo" src={societe.logoBase64} alt="" />}
        <div className="badge-titres"><b data-no-i18n>{titre}</b>{m.badgeSousTitre && <small data-no-i18n>{m.badgeSousTitre}</small>}</div>
      </div>
      <div className="badge-corps">
        {photo}
        <div className="badge-infos">
          <div className="badge-nom" data-no-i18n><span>{e.prenom}</span> <b>{e.nom}</b></div>
          {m.badgeNomArabe && e.nomArabe && <div className="badge-arabe" dir="rtl" data-no-i18n>{e.nomArabe}</div>}
          {m.badgeFonction && e.fonction && <div className="badge-fonction" data-no-i18n>{e.fonction}</div>}
          {m.badgeService && e.service && <div className="badge-service" data-no-i18n>{e.service}</div>}
          <div className="badge-details">
            {m.badgeMatricule && <span>Matricule <b data-no-i18n>{e.matricule}</b></span>}
            {m.badgeGroupeSanguin && e.groupeSanguin && <span>Groupe sanguin <b data-no-i18n>{e.groupeSanguin}</b></span>}
            {m.badgeDateEmbauche && e.dateEmbauche && <span>Depuis le <b>{date(e.dateEmbauche)}</b></span>}
            {fin && <span>Valide jusqu'au <b>{date(fin)}</b></span>}
          </div>
        </div>
      </div>
      {codeVisuel && <div className="badge-code">{codeVisuel}</div>}
    </div>
  );
}

/** Verso : société, consignes, contact d'urgence. */
export function BadgeVerso({ e, m, societe }: { e: any; m: ModeleBadge; societe: any }) {
  const { l, h } = DIMENSIONS(m);
  return (
    <div className={`badge-carte verso ${m.badgeOrientation === "Paysage" ? "paysage" : "portrait"}`} style={{ width: `${l}mm`, height: `${h}mm`, ["--badge-couleur" as any]: m.badgeCouleur, ["--badge-texte" as any]: m.badgeCouleurTexte }}>
      <div className="badge-verso-corps">
        {m.badgeLogo && societe?.logoBase64 && <img className="badge-logo-verso" src={societe.logoBase64} alt="" />}
        <b data-no-i18n>{societe?.raisonSociale}</b>
        {m.badgeTexteVerso && <p>{m.badgeTexteVerso}</p>}
        {m.badgeUrgence && e.urgenceNom && <p className="badge-urgence">En cas d'urgence : <b data-no-i18n>{e.urgenceNom}</b> <span data-no-i18n>{e.urgenceTelephone}</span></p>}
        <div className="badge-adresse" data-no-i18n>
          {[societe?.adresse, [societe?.codePostal, societe?.ville].filter(Boolean).join(" ")].filter(Boolean).join(" — ")}
          {societe?.telephone && <><br />Tél. {societe.telephone}</>}{societe?.siteWeb && <> · {societe.siteWeb}</>}
        </div>
      </div>
      <div className="badge-verso-pied" />
    </div>
  );
}
