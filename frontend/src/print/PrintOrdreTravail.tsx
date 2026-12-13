import { useEffect, useState } from "react";
import { useParams } from "react-router-dom";
import { api } from "../api";
import { date, money, qte } from "../format";
import { PRIORITES, STATUTS_OT, TYPES_MAINT } from "../pages/Gmao";
import "./print.css";

const dh = (iso?: string | null) => (iso ? new Date(iso).toLocaleString(undefined, { dateStyle: "short", timeStyle: "short" }) : "");

/** Bon d'intervention (ordre de travail) à remettre au technicien puis à faire signer : gamme, relevés, pièces, temps, diagnostic. */
export default function PrintOrdreTravail() {
  const { id } = useParams();
  const [o, setO] = useState<any>(null);
  const [soc, setSoc] = useState<any>({});
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    Promise.all([api.get(`/gmao/ordres/${id}`), api.get("/param/societe").catch(() => ({}))])
      .then(([x, s]) => { setO(x); setSoc(s ?? {}); document.title = `Ordre de travail ${x.numero}`; setTimeout(() => window.print(), 400); })
      .catch((e) => setErr(e.message));
  }, [id]);
  if (err) return <div className="print-chargement">{err}</div>;
  if (!o) return <div className="print-chargement">Chargement…</div>;
  const vierges = (n: number) => Array.from({ length: Math.max(0, n) }, (_, i) => i);
  return (
    <div className="print-page ot-doc">
      <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer / PDF</button></div>
      <header className="ot-entete">
        <div>{soc.logoBase64 && <img className="logo" src={soc.logoBase64} alt="" />}<b>{soc.raisonSociale}</b><br />{soc.adresse} {soc.ville}</div>
        <div className="ot-titre"><h1>ORDRE DE TRAVAIL</h1><b>{o.numero}</b><br />{`${TYPES_MAINT[o.type]} · priorité ${PRIORITES[o.priorite]?.toLowerCase()}`}<br />{`État : ${STATUTS_OT[o.statut]}`}</div>
      </header>
      <table className="ot-grille"><tbody>
        <tr><th>Équipement</th><td colSpan={3}><b>{o.equipement.code}</b> — <span data-no-i18n>{o.equipement.designation}</span>{` · criticité ${o.equipement.criticite}`}</td></tr>
        <tr><th>Site · emplacement</th><td>{o.equipement.depot}{o.equipement.localisation && ` · ${o.equipement.localisation}`}</td><th>Fabricant · modèle · série</th>
          <td>{[o.equipement.fabricant, o.equipement.modele, o.equipement.numeroSerie].filter(Boolean).join(" · ")}</td></tr>
        <tr><th>Intervention</th><td colSpan={3}><b>{o.titre}</b>{o.plan && <>{` — plan ${o.plan}`}</>}{o.demande && <>{` — demande ${o.demande.numero} (${o.demande.demandeur})`}</>}</td></tr>
        <tr><th>Prévue le</th><td>{`${date(o.datePrevue)} · ${qte(o.dureeEstimeeHeures)} h estimée(s)`}</td><th>Technicien</th><td>{o.technicien || "………………………"}</td></tr>
        {o.description && <tr><th>Description</th><td colSpan={3} className="pre">{o.description}</td></tr>}
      </tbody></table>
      <h3>Sécurité</h3>
      <p>☐ Consignation / mise à l'arrêt réalisée &nbsp; ☐ EPI adaptés &nbsp; ☐ Zone balisée &nbsp; ☐ Permis de travail si nécessaire</p>
      {o.taches.length > 0 && <>
        <h3>Gamme : tâches et contrôles</h3>
        <table className="ot-table"><thead><tr><th>#</th><th>Tâche</th><th>Attendu</th><th>Relevé / observation</th><th>OK</th><th>NC</th></tr></thead><tbody>
          {o.taches.map((t: any, i: number) => <tr key={t.id}><td>{i + 1}</td><td>{t.libelle}</td><td>{t.valeurAttendue}</td><td>{t.resultat}</td><td>{t.faite ? "☑" : "☐"}</td><td>{t.nonConforme ? "☑" : "☐"}</td></tr>)}
        </tbody></table>
      </>}
      <h3>Pièces et consommables</h3>
      <table className="ot-table"><thead><tr><th>Article</th><th>Désignation</th><th>Qté</th><th>N° série / lot</th></tr></thead><tbody>
        {o.pieces.filter((p: any) => p.statut !== "Retournee").map((p: any) => <tr key={p.id}><td>{p.code}</td><td>{p.designation}</td><td>{qte(p.quantite)}</td><td>{p.numerosSerie}</td></tr>)}
        {vierges(3 - o.pieces.length).map((i) => <tr key={`v${i}`} className="vierge"><td /><td /><td /><td /></tr>)}
      </tbody></table>
      <h3>Temps passés</h3>
      <table className="ot-table"><thead><tr><th>Date</th><th>Intervenant</th><th>Heures</th></tr></thead><tbody>
        {o.mainOeuvre.map((m: any) => <tr key={m.id}><td>{date(m.date)}</td><td>{m.intervenant}</td><td>{qte(m.heures)}</td></tr>)}
        {vierges(3 - o.mainOeuvre.length).map((i) => <tr key={`v${i}`} className="vierge"><td /><td /><td /></tr>)}
      </tbody></table>
      <h3>Compte rendu</h3>
      <table className="ot-grille"><tbody>
        <tr><th>Début · fin</th><td>{dh(o.debut) || "……/……/…… ……:……"} → {dh(o.fin) || "……/……/…… ……:……"}</td><th>Arrêt équipement</th><td>{dh(o.arretDebut) || "—"} → {dh(o.arretFin) || "……"}</td></tr>
        <tr><th>Mode de défaillance</th><td>{o.mode ?? ""}</td><th>Cause</th><td>{o.cause ?? ""}</td></tr>
        <tr><th>Mécanisme</th><td>{o.mecanisme ?? ""}</td><th>Action</th><td>{o.action ?? ""}</td></tr>
        {o.equipement.uniteCompteur && <tr><th>Compteur relevé</th><td colSpan={3}>{o.compteurReleve != null ? `${qte(o.compteurReleve)} ${o.equipement.uniteCompteur}` : `……………… ${o.equipement.uniteCompteur}`}</td></tr>}
        <tr><th>Diagnostic</th><td colSpan={3} className="pre ot-zone">{o.diagnostic}</td></tr>
        <tr><th>Travaux réalisés</th><td colSpan={3} className="pre ot-zone">{o.travauxRealises}</td></tr>
      </tbody></table>
      {o.coutTotal > 0 && <p className="ot-couts">{`Coûts : main d'œuvre ${money(o.coutMainOeuvre)} · pièces ${money(o.coutPieces)} · externe ${money(o.coutExterne)} · `}<b>{`total ${money(o.coutTotal)}`}</b></p>}
      <div className="ot-signatures">
        <div>Technicien<br /><br />Nom, date et signature</div>
        <div>Responsable maintenance<br /><br />Nom, date et signature</div>
        <div>Utilisateur / production<br />(réception des travaux)<br />Nom, date et signature</div>
      </div>
    </div>
  );
}
