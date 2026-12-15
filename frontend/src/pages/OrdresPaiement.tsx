import { useMemo, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import { date, money, today } from "../format";
import { Badge, Erreur, Field, Info, Modal, PageHeader, action, useLoad } from "../ui";
import { usePeut } from "../App";
import TierPicker from "../components/TierPicker";
import { ChoixEmploye } from "./Rh";
import { ChoixDestination, Destination, MODES_ORDRE, ORIGINES_ORDRE, STATUTS_ORDRE, contexteOrdres, useContexteOrdres } from "../components/OrdrePaiement";

/** Lien vers l'origine de l'ordre (avance, bulletin, demande). */
function Origine({ o }: { o: any }) {
  const lib = ORIGINES_ORDRE[o.origine] ?? o.origine;
  if (o.pretSalarieId) return <Link to={`/paie/prets`}>{lib}</Link>;
  if (o.bulletinPaieId) return <Link to="/paie">{lib}</Link>;
  if (o.demandeEmployeId) return <Link to="/rh/demandes">{lib}</Link>;
  return <>{lib}</>;
}

/** Ordres de paiement reçus des services (paie, RH…) : à payer depuis une caisse ou un compte bancaire, ou à rejeter. */
export default function OrdresPaiement() {
  const peut = usePeut();
  const [sp] = useSearchParams();
  const [f, setF] = useState<any>({ statut: sp.get("statut") ?? "APayer", mode: "", origine: "", caisseId: "", compteBanqueId: "", q: "", mesCaisses: false });
  const { data, error, reload } = useLoad<any[]>(`/tresorerie/ordres-paiement${qs({
    statut: f.statut || null, mode: f.mode || null, origine: f.origine || null, caisseId: f.caisseId || null, compteBanqueId: f.compteBanqueId || null,
    q: f.q || null, mesCaisses: f.mesCaisses || null,
  })}`, [f]);
  const c = useContexteOrdres();
  const [choix, setChoix] = useState<number[]>([]);
  const [payer, setPayer] = useState<any>(null);
  const [lot, setLot] = useState<any>(null);
  const [rejet, setRejet] = useState<any>(null);
  const [nouveau, setNouveau] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [bilan, setBilan] = useState<any>(null);
  const apres = () => { contexteOrdres(true); setChoix([]); reload(); };
  const payables = (data ?? []).filter((o) => o.payable);
  const selection = payables.filter((o) => choix.includes(o.id));
  const totaux = useMemo(() => {
    const t: Record<string, number> = {};
    (data ?? []).filter((o) => o.statut === "APayer").forEach((o) => { const k = o.mode === "Especes" ? `${o.caisse}` : `${o.compteBanque} (${MODES_ORDRE[o.mode]})`; t[k] = (t[k] ?? 0) + o.montant; });
    return Object.entries(t);
  }, [data]);

  return (
    <>
      <PageHeader titre="Ordres de paiement">
        {peut("ordres-paiement", "creer") && <button className="btn primaire" onClick={() => setNouveau({ beneficiaireType: "libre", montant: 0, motif: "", destination: { mode: "Especes", dateSouhaitee: today() } })}>+ Ordre de paiement divers</button>}
      </PageHeader>
      <Info>Les services demandeurs (paie : avances, prêts, salaires ; RH : demandes des employés) transmettent ici leurs demandes de règlement,
        adressées à une caisse (espèces) ou à un compte bancaire (virement, chèque). Le paiement enregistre la sortie de caisse ou l'écriture bancaire
        et met à jour l'origine (avance versée, bulletin payé). Un ordre rejeté revient au demandeur avec le motif.</Info>
      <Erreur msg={err ?? error} />
      {bilan && <div className={`alerte ${bilan.erreurs?.length ? "attention" : "succes"}`}>{`${bilan.payes} ordre(s) payé(s) pour ${money(bilan.total)}.`}
        {bilan.erreurs?.length > 0 && <ul>{bilan.erreurs.map((e: string, i: number) => <li key={i}>{e}</li>)}</ul>}</div>}
      {f.statut === "APayer" && totaux.length > 0 && (
        <div className="kpis">{totaux.map(([k, v]) => <div key={k} className="kpi"><span>{k}</span><b>{money(v)}</b></div>)}</div>
      )}
      <div className="filtres">
        <select value={f.statut} onChange={(e) => setF({ ...f, statut: e.target.value })}><option value="">Tous les états</option>
          {Object.entries(STATUTS_ORDRE).map(([k, [, l]]) => <option key={k} value={k}>{l}</option>)}</select>
        <select value={f.mode} onChange={(e) => setF({ ...f, mode: e.target.value })}><option value="">Tous les modes</option>
          {Object.entries(MODES_ORDRE).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select>
        <select value={f.origine} onChange={(e) => setF({ ...f, origine: e.target.value })}><option value="">Toutes les origines</option>
          {Object.entries(ORIGINES_ORDRE).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select>
        <select value={f.caisseId} onChange={(e) => setF({ ...f, caisseId: e.target.value })}><option value="">Toutes les caisses</option>
          {c?.caisses.map((x) => <option key={x.id} value={x.id}>{x.libelle}</option>)}</select>
        <select value={f.compteBanqueId} onChange={(e) => setF({ ...f, compteBanqueId: e.target.value })}><option value="">Tous les comptes</option>
          {c?.comptes.map((x) => <option key={x.id} value={x.id}>{x.libelle}</option>)}</select>
        <input placeholder="N°, bénéficiaire, motif…" value={f.q} onChange={(e) => setF({ ...f, q: e.target.value })} />
        <label><input type="checkbox" checked={f.mesCaisses} onChange={(e) => setF({ ...f, mesCaisses: e.target.checked })} /> mes caisses</label>
        {peut("ordres-paiement", "modifier") && selection.length > 0 &&
          <button className="btn primaire" onClick={() => setLot({ date: today(), reference: "" })}>{`Payer la sélection (${selection.length} · ${money(selection.reduce((s, o) => s + o.montant, 0))})`}</button>}
      </div>
      <table className="table">
        <thead><tr>
          <th>{payables.length > 0 && <input type="checkbox" checked={payables.length > 0 && choix.length === payables.length} onChange={(e) => setChoix(e.target.checked ? payables.map((o) => o.id) : [])} />}</th>
          <th>N°</th><th>Date</th><th>Bénéficiaire</th><th>Motif</th><th>Origine</th><th>Mode</th><th>Caisse / compte</th><th className="num">Montant</th><th>État</th><th></th>
        </tr></thead>
        <tbody>
          {data?.map((o) => (
            <tr key={o.id}>
              <td>{o.payable && <input type="checkbox" checked={choix.includes(o.id)} onChange={(e) => setChoix(e.target.checked ? [...choix, o.id] : choix.filter((x) => x !== o.id))} />}</td>
              <td><a href={`/impression/ordre-paiement/${o.id}`} target="_blank" rel="noreferrer">{o.numero}</a></td>
              <td>{date(o.date)}{o.dateSouhaitee && o.statut === "APayer" && <div className="aide">{`pour le ${date(o.dateSouhaitee)}`}</div>}</td>
              <td><b data-no-i18n>{o.beneficiaire}</b>{o.rib && o.mode !== "Especes" && <div className="aide" data-no-i18n>{o.rib}</div>}</td>
              <td data-no-i18n>{o.motif}{o.notes && <div className="aide pre">{o.notes}</div>}</td>
              <td><Origine o={o} /><div className="aide">{o.demandeur}</div></td>
              <td>{MODES_ORDRE[o.mode]}</td><td>{o.mode === "Especes" ? o.caisse : o.compteBanque}</td>
              <td className="num"><b>{money(o.montant)}</b></td>
              <td><Badge statut={STATUTS_ORDRE[o.statut][0]} libelle={STATUTS_ORDRE[o.statut][1]} />
                {o.statut === "Paye" && <div className="aide">{`${date(o.payeLe)} · ${o.reference ?? ""} · ${o.payePar ?? ""}`}</div>}
                {o.statut === "Rejete" && <div className="aide rouge">{o.motifRejet}</div>}</td>
              <td className="actions-ligne">
                {o.payable && peut("ordres-paiement", "modifier") && <>
                  <button className="btn primaire" onClick={() => { setErr(null); setPayer({ o, date: today(), reference: "", caisseId: o.caisseId, compteBanqueId: o.compteBanqueId, notes: "" }); }}>Payer</button>
                  <button className="btn" onClick={() => { setErr(null); setRejet({ o, motif: "" }); }}>Rejeter</button></>}
                {o.statut === "APayer" && !o.payable && <span className="aide">Caisse non accessible</span>}
                {o.statut === "APayer" && peut("ordres-paiement", "supprimer") &&
                  <button className="btn d-supprimer" onClick={() => action(() => api.post(`/tresorerie/ordres-paiement/${o.id}/annuler`), setErr, `Annuler l'ordre ${o.numero} ?`).then((r) => r && apres())}>Annuler</button>}
                {o.statut === "Paye" && peut("ordres-paiement", "supprimer") &&
                  <button className="btn d-supprimer" onClick={() => { const m = window.prompt(`Annuler le paiement de ${o.numero} (la sortie de caisse ou l'écriture bancaire est annulée) : motif ?`); if (m) action(() => api.post(`/tresorerie/ordres-paiement/${o.id}/annuler-paiement`, { motif: m }), setErr).then((r) => r && apres()); }}>Annuler le paiement</button>}
              </td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={11} className="vide">Aucun ordre de paiement.</td></tr>}
        </tbody>
      </table>

      {payer && (
        <Modal titre={`Payer ${payer.o.numero}`} onClose={() => setPayer(null)}>
          <p><b data-no-i18n>{payer.o.beneficiaire}</b> — <span data-no-i18n>{payer.o.motif}</span></p>
          <p>{`Montant : ${money(payer.o.montant)} · ${MODES_ORDRE[payer.o.mode]}`}</p>
          <div className="form-grille">
            <Field label="Date du paiement"><input type="date" value={payer.date} onChange={(e) => setPayer({ ...payer, date: e.target.value })} /></Field>
            {payer.o.mode === "Especes"
              ? <Field label="Caisse"><select value={payer.caisseId ?? ""} onChange={(e) => setPayer({ ...payer, caisseId: Number(e.target.value) || null })}>
                  {c?.caisses.filter((x) => x.accessible).map((x) => <option key={x.id} value={x.id}>{x.libelle}</option>)}</select></Field>
              : <Field label="Compte bancaire"><select value={payer.compteBanqueId ?? ""} onChange={(e) => setPayer({ ...payer, compteBanqueId: Number(e.target.value) || null })}>
                  {c?.comptes.map((x) => <option key={x.id} value={x.id}>{x.libelle}</option>)}</select></Field>}
            <Field label={payer.o.mode === "Cheque" ? "N° du chèque *" : payer.o.mode === "Virement" ? "Référence du virement" : "Référence (facultatif)"}>
              <input value={payer.reference} onChange={(e) => setPayer({ ...payer, reference: e.target.value })} /></Field>
            <Field label="Note" large><input value={payer.notes} onChange={(e) => setPayer({ ...payer, notes: e.target.value })} /></Field>
          </div>
          <Erreur msg={err} />
          <div className="modal-actions">
            <button className="btn" onClick={() => setPayer(null)}>Annuler</button>
            <button className="btn primaire" onClick={() => action(() => api.post(`/tresorerie/ordres-paiement/${payer.o.id}/payer`,
              { date: payer.date, reference: payer.reference || null, caisseId: payer.caisseId, compteBanqueId: payer.compteBanqueId, notes: payer.notes || null }), setErr)
              .then((r) => { if (r) { setPayer(null); apres(); if (payer.o.mode === "Especes") window.open(`/impression/ordre-paiement/${payer.o.id}`, "_blank"); } })}>
              {payer.o.mode === "Especes" ? "Remettre les espèces" : "Enregistrer le paiement"}</button>
          </div>
        </Modal>
      )}

      {lot && (
        <Modal titre="Payer la sélection" onClose={() => setLot(null)}>
          <p>{`${selection.length} ordre(s) · ${money(selection.reduce((s, o) => s + o.montant, 0))}`}</p>
          <p className="aide">Chaque ordre est payé depuis sa caisse ou son compte bancaire ; un ordre refusé (solde de caisse insuffisant, n° de chèque manquant…) est signalé sans bloquer les autres.</p>
          <div className="form-grille">
            <Field label="Date du paiement"><input type="date" value={lot.date} onChange={(e) => setLot({ ...lot, date: e.target.value })} /></Field>
            <Field label="Référence commune" aide="Ex. n° de l'ordre de virement groupé remis à la banque"><input value={lot.reference} onChange={(e) => setLot({ ...lot, reference: e.target.value })} /></Field>
          </div>
          <Erreur msg={err} />
          <div className="modal-actions">
            <button className="btn" onClick={() => setLot(null)}>Annuler</button>
            <button className="btn primaire" onClick={() => action(() => api.post("/tresorerie/ordres-paiement/payer-lot", { ids: selection.map((o) => o.id), date: lot.date, reference: lot.reference || null }), setErr)
              .then((r) => { if (r) { setLot(null); setBilan(r); apres(); } })}>Payer</button>
          </div>
        </Modal>
      )}

      {rejet && (
        <Modal titre={`Rejeter ${rejet.o.numero}`} onClose={() => setRejet(null)}>
          <Field label="Motif du rejet (communiqué au demandeur)" large><textarea rows={3} value={rejet.motif} onChange={(e) => setRejet({ ...rejet, motif: e.target.value })} /></Field>
          <Erreur msg={err} />
          <div className="modal-actions">
            <button className="btn" onClick={() => setRejet(null)}>Annuler</button>
            <button className="btn primaire" onClick={() => action(() => api.post(`/tresorerie/ordres-paiement/${rejet.o.id}/rejeter`, { motif: rejet.motif }), setErr).then((r) => { if (r) { setRejet(null); apres(); } })}>Rejeter</button>
          </div>
        </Modal>
      )}

      {nouveau && <OrdreDivers v={nouveau} onClose={() => setNouveau(null)} onOk={() => { setNouveau(null); apres(); }} />}
    </>
  );
}

function OrdreDivers({ v: init, onClose, onOk }: { v: any; onClose: () => void; onOk: () => void }) {
  const [v, setV] = useState<any>(init);
  const [err, setErr] = useState<string | null>(null);
  const envoyer = () => action(() => api.post("/tresorerie/ordres-paiement", {
    beneficiaire: v.beneficiaireType === "libre" ? v.beneficiaire : null, employeId: v.beneficiaireType === "employe" ? v.employeId : null,
    tierId: v.beneficiaireType === "tiers" ? v.tierId : null, rib: v.rib || null, montant: Number(v.montant), motif: v.motif, compteComptable: v.compteComptable || null,
    destination: v.destination as Destination,
  }), setErr).then((r) => r && onOk());
  return (
    <Modal titre="Ordre de paiement divers" onClose={onClose}>
      <div className="form-grille">
        <Field label="Bénéficiaire">
          <select value={v.beneficiaireType} onChange={(e) => setV({ ...v, beneficiaireType: e.target.value })}>
            <option value="libre">Nom libre</option><option value="employe">Employé</option><option value="tiers">Tiers (fournisseur, client…)</option></select>
        </Field>
        {v.beneficiaireType === "libre" && <Field label="Nom du bénéficiaire"><input value={v.beneficiaire ?? ""} onChange={(e) => setV({ ...v, beneficiaire: e.target.value })} /></Field>}
        {v.beneficiaireType === "employe" && <Field label="Employé"><ChoixEmploye value={v.employeId} onChange={(x) => setV({ ...v, employeId: x })} /></Field>}
        {v.beneficiaireType === "tiers" && <Field label="Tiers"><TierPicker value={v.tierId ?? null} type="fournisseur" onChange={(t) => setV({ ...v, tierId: t?.id ?? null })} /></Field>}
        <Field label="Montant"><input type="number" step="0.001" value={v.montant} onChange={(e) => setV({ ...v, montant: e.target.value })} /></Field>
        <Field label="Motif" large><input value={v.motif} onChange={(e) => setV({ ...v, motif: e.target.value })} placeholder="Ex. : remboursement de frais de mission" /></Field>
        <Field label="RIB du bénéficiaire" aide="Virement"><input value={v.rib ?? ""} onChange={(e) => setV({ ...v, rib: e.target.value })} /></Field>
        <Field label="Compte comptable à débiter" aide="Ex. 6251 voyages et déplacements (obligatoire pour comptabiliser)"><input value={v.compteComptable ?? ""} onChange={(e) => setV({ ...v, compteComptable: e.target.value })} /></Field>
      </div>
      <ChoixDestination v={v.destination} onChange={(d) => setV({ ...v, destination: d })} />
      <Erreur msg={err} />
      <div className="modal-actions"><button className="btn" onClick={onClose}>Annuler</button><button className="btn primaire" onClick={envoyer}>Transmettre</button></div>
    </Modal>
  );
}
