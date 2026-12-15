import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../api";
import { date, money } from "../format";
import { Badge, Erreur, Field, Modal, action } from "../ui";
import { today } from "../format";

export const MODES_ORDRE: Record<string, string> = { Especes: "Espèces", Virement: "Virement", Cheque: "Chèque" };
export const STATUTS_ORDRE: Record<string, [string, string]> = {
  APayer: ["EnCours", "À payer"], Paye: ["Paye", "Payé"], Rejete: ["Rejete", "Rejeté"], Annule: ["Brouillon", "Annulé"],
};
export const ORIGINES_ORDRE: Record<string, string> = {
  Avance: "Avance sur salaire", Pret: "Prêt", Salaire: "Salaire", DemandeEmploye: "Demande d'employé", Autre: "Divers",
};

export type Contexte = {
  caisseActive: boolean; caisses: { id: number; code: string; libelle: string; accessible: boolean }[];
  comptes: { id: number; code: string; libelle: string }[]; caisseParDefaut?: number | null; peutPayer: boolean; aPayer: number;
};

let cache: Promise<Contexte> | null = null;
export function contexteOrdres(recharger = false) {
  if (recharger) cache = null;
  cache ??= api.get<Contexte>("/tresorerie/ordres-paiement/contexte").catch((e) => { cache = null; throw e; });
  return cache;
}

export function useContexteOrdres() {
  const [c, setC] = useState<Contexte | null>(null);
  useEffect(() => { let v = true; contexteOrdres().then((x) => v && setC(x)).catch(() => undefined); return () => { v = false; }; }, []);
  return c;
}

/** Mode de paiement du salaire de la fiche employé → mode de l'ordre. */
export const modeSalaire = (m?: string | null) => (m === "Especes" ? "Especes" : m === "Cheque" ? "Cheque" : "Virement");

export type Destination = { mode: string; caisseId?: number | null; compteBanqueId?: number | null; dateSouhaitee?: string | null; notes?: string | null };

/** Choix de la caisse (espèces) ou du compte bancaire (virement, chèque) qui exécutera le paiement. */
export function ChoixDestination({ v, onChange, modes = ["Especes", "Virement", "Cheque"] }: { v: Destination; onChange: (d: Destination) => void; modes?: string[] }) {
  const c = useContexteOrdres();
  useEffect(() => {
    if (!c) return;
    if (v.mode === "Especes" && !v.caisseId) onChange({ ...v, caisseId: c.caisseParDefaut ?? c.caisses[0]?.id ?? null });
    if (v.mode !== "Especes" && !v.compteBanqueId && c.comptes.length === 1) onChange({ ...v, compteBanqueId: c.comptes[0].id });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [c, v.mode]);
  if (!c) return null;
  const disponibles = modes.filter((m) => m !== "Especes" || c.caisseActive);
  return (
    <div className="form-grille">
      <Field label="Mode de paiement">
        <div className="choix-mode">
          {disponibles.map((m) => <label key={m}><input type="radio" checked={v.mode === m} onChange={() => onChange({ ...v, mode: m })} /> {MODES_ORDRE[m]}</label>)}
        </div>
      </Field>
      {v.mode === "Especes"
        ? <Field label="Caisse qui remet les espèces"><select value={v.caisseId ?? ""} onChange={(e) => onChange({ ...v, caisseId: Number(e.target.value) || null })}>
            <option value="">—</option>{c.caisses.map((x) => <option key={x.id} value={x.id}>{x.code} — {x.libelle}</option>)}</select></Field>
        : <Field label={v.mode === "Cheque" ? "Compte bancaire (chéquier)" : "Compte bancaire à débiter"}><select value={v.compteBanqueId ?? ""} onChange={(e) => onChange({ ...v, compteBanqueId: Number(e.target.value) || null })}>
            <option value="">—</option>{c.comptes.map((x) => <option key={x.id} value={x.id}>{x.code} — {x.libelle}</option>)}</select></Field>}
      <Field label="Paiement souhaité le"><input type="date" value={v.dateSouhaitee ?? ""} onChange={(e) => onChange({ ...v, dateSouhaitee: e.target.value || null })} /></Field>
      <Field label="Note pour la caisse / la banque"><input value={v.notes ?? ""} onChange={(e) => onChange({ ...v, notes: e.target.value })} /></Field>
    </div>
  );
}

/** État de l'ordre de paiement d'une avance, d'un bulletin ou d'une demande. */
export function EtatOrdre({ o, court }: { o: any; court?: boolean }) {
  if (!o) return null;
  const [cls, lib] = STATUTS_ORDRE[o.statut] ?? ["", o.statut];
  return (
    <span className="etat-ordre">
      <Badge statut={cls} libelle={lib} />{" "}
      <a href={`/impression/ordre-paiement/${o.id}`} target="_blank" rel="noreferrer" title="Ordre de paiement">{o.numero}</a>
      {!court && <span className="aide">{` · ${MODES_ORDRE[o.mode] ?? o.mode}`}{o.payeLe ? ` · ${date(o.payeLe)}` : ""}</span>}
      {o.statut === "Rejete" && o.motifRejet && <span className="rouge aide">{` — ${o.motifRejet}`}</span>}
    </span>
  );
}

/**
 * Transmission d'un paiement à la caisse ou à la banque : avance / prêt, demande d'employé.
 * `origine` : { pretSalarieId } ou { demandeEmployeId } ; `montant` modifiable pour une demande.
 */
export function TransmettrePaiement({ origine, montant, beneficiaire, mode, montantModifiable, onClose, onOk }: {
  origine: { pretSalarieId?: number; demandeEmployeId?: number }; montant: number; beneficiaire: string; mode?: string | null; montantModifiable?: boolean;
  onClose: () => void; onOk: () => void;
}) {
  const [d, setD] = useState<Destination>({ mode: modeSalaire(mode), dateSouhaitee: today() });
  const [m, setM] = useState<number>(montant);
  const [err, setErr] = useState<string | null>(null);
  return (
    <Modal titre="Ordre de paiement" onClose={onClose}>
      <p>Bénéficiaire : <b>{beneficiaire}</b> · montant : <b>{money(m)}</b></p>
      <p className="aide">L'ordre est transmis à la caisse ou au compte bancaire choisi : le caissier ou le trésorier l'exécute (ou le rejette) dans
        Encaissement &amp; décaissement › Ordres de paiement, et l'avance est marquée versée au paiement.</p>
      {montantModifiable && <Field label="Montant à payer"><input type="number" step="0.001" value={m} onChange={(e) => setM(Number(e.target.value))} /></Field>}
      <ChoixDestination v={d} onChange={setD} />
      <Erreur msg={err} />
      <div className="modal-actions">
        <button className="btn" onClick={onClose}>Annuler</button>
        <button className="btn primaire" onClick={() => action(() => api.post("/tresorerie/ordres-paiement/origine",
          { ...origine, montant: montantModifiable ? m : null, destination: d }), setErr).then((r) => { if (r) { contexteOrdres(true); onOk(); } })}>
          {d.mode === "Especes" ? "Transmettre à la caisse" : "Transmettre à la banque"}</button>
      </div>
    </Modal>
  );
}

/** Lien vers les ordres à payer par l'utilisateur (caissier, trésorier), s'il y en a. */
export function OrdresAPayer() {
  const c = useContexteOrdres();
  if (!c?.peutPayer || !c.aPayer) return null;
  return <Link className="btn primaire" to="/tresorerie/ordres-paiement?statut=APayer">{`${c.aPayer} ordre(s) de paiement à régler`}</Link>;
}
