import BarreFiltres, { ChampFiltre, SyntheseSelection, parametres, useFiltres } from "../components/BarreFiltres";
import { useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import LienPiece from "../components/LienPiece";
import { api, qs } from "../api";
import { addDays, date, money, today } from "../format";
import { Badge, Erreur, Field, Modal, Options, PageHeader, action, bind, useLoad } from "../ui";

export const TYPES_MVT_BANQUE: Record<string, string> = {
  Versement: "Versement d'espèces", Retrait: "Retrait (alimentation de caisse)", RemiseCheques: "Remise de chèques",
  RemiseTraites: "Remise de traites", Credit: "Crédit divers", Debit: "Débit divers", PaiementFournisseur: "Paiement fournisseur", EncaissementCarte: "Encaissement carte (POS)",
  OrdrePaiement: "Ordre de paiement", VirementRecu: "Virement client reçu",
};

/** Comptes bancaires de la société et leurs soldes. */
export function ComptesBancaires() {
  const { data, error } = useLoad<any[]>("/banque/comptes");
  const nav = useNavigate();
  const actifs = data?.filter((c) => c.actif) ?? [];
  return (
    <>
      <PageHeader titre="Comptes bancaires">
        <Link className="btn" to="/parametrage/comptes-banque">Paramétrer les comptes</Link>
      </PageHeader>
      <Erreur msg={error} />
      {actifs.length > 0 && (
        <div className="kpis petit">
          <div className="kpi"><span>Total des comptes</span><b>{money(actifs.reduce((s, c) => s + c.solde, 0))}</b></div>
          <div className="kpi"><span>Écritures non pointées</span><b>{actifs.reduce((s, c) => s + c.nonPointes, 0)}</b></div>
        </div>
      )}
      <table className="table">
        <thead><tr><th>Code</th><th>Compte</th><th>Banque</th><th>RIB</th><th>Ouverture</th><th className="num">Solde comptable</th>
          <th className="num">Solde pointé</th><th className="num">Non pointées</th><th>Dernière écriture</th><th></th></tr></thead>
        <tbody>
          {data?.map((c) => (
            <tr key={c.id} className={c.actif ? "" : "inactif"}>
              <td>{c.code}</td><td>{c.libelle}{!c.actif && <> <Badge statut="Inactif" /></>}</td><td>{c.banque}</td><td>{c.rib}</td>
              <td>{date(c.dateOuverture)} · {money(c.soldeOuverture)}</td>
              <td className="num" style={c.alerte ? { color: "#b42318" } : undefined}><b>{money(c.solde)}</b>{c.alerte && <small className="aide"> (découvert dépassé)</small>}</td>
              <td className="num">{money(c.soldePointe)}</td><td className="num">{c.nonPointes}</td><td>{c.derniere ? date(c.derniere) : ""}</td>
              <td><button className="btn petit" onClick={() => nav(`/banque/releve?compteId=${c.id}`)}>Relevé</button></td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={10} className="vide">Aucun compte bancaire : créez-les dans Paramétrage › Comptes bancaires.</td></tr>}
        </tbody>
      </table>
      <p className="aide">
        Les écritures sont passées automatiquement : versements d'espèces et retraits pour alimenter une caisse (transferts de caisse),
        remises de chèques et de traites quand le bordereau est crédité. Les frais, virements reçus et autres opérations se saisissent dans le relevé.
      </p>
    </>
  );
}

/** Relevé d'un compte bancaire : écritures, solde progressif, pointage et écritures diverses. */
export function ReleveBanque() {
  const { data: comptes } = useLoad<any[]>("/banque/comptes");
  const defauts = { du: addDays(today(), -30), au: today() };
  const [f, setF] = useFiltres(defauts);
  const compteId = Number(f.compteId) || comptes?.find((c) => c.actif)?.id || null;
  const { data, error, reload } = useLoad<any>(compteId ? `/banque/releve${qs({ ...parametres(f, ["compteId"]), compteBanqueId: compteId })}` : null);
  const champs: ChampFiltre[] = [
    { type: "dates", du: "du", au: "au", label: "Période" },
    { type: "texte", cle: "numero", label: "N° de pièce" },
    { type: "select", cle: "type", label: "Type", tous: "Toutes les écritures", options: Object.entries(TYPES_MVT_BANQUE) as [string, string][] },
    { type: "select", cle: "sens", label: "Sens", tous: "Débits et crédits", options: [["credits", "Crédits"], ["debits", "Débits"]] },
    { type: "select", cle: "pointe", label: "Pointage", tous: "Pointées et non pointées", options: [["false", "Non pointées"], ["true", "Pointées"]] },
    { type: "montants", min: "montantMin", max: "montantMax", label: "Montant" },
    { type: "texte", cle: "q", label: "Recherche", placeholder: "Libellé, référence (n° de chèque, virement…)", large: true },
    { type: "texte", cle: "utilisateur", label: "Saisi par" },
  ];
  const filtre = champs.some((c) => c.type === "dates" ? false : c.type === "montants" ? f[c.min] || f[c.max] : f[c.cle]);
  const [modal, setModal] = useState<"c" | "d" | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const pointer = async (m: any) => { if (await action(() => api.post(`/banque/mouvements/${m.id}/pointer`, { pointe: !m.pointe }).then(() => true), setErr)) reload(); };
  return (
    <>
      <PageHeader titre={`Relevé bancaire${data ? ` — ${data.compte.libelle}` : ""}`}>
        <button className="btn d-creer" onClick={() => setModal("c")}>+ Crédit</button>
        <button className="btn d-creer" onClick={() => setModal("d")}>− Débit (frais…)</button>
        <button className="btn" onClick={() => window.print()}>Imprimer</button>
      </PageHeader>
      <Erreur msg={error ?? err} />
      <BarreFiltres champs={champs} f={f} setF={setF} defauts={defauts}>
        <label className="filtre"><span>Compte</span><select value={compteId ?? ""} onChange={(e) => setF({ ...f, compteId: e.target.value })}>
          {comptes?.map((c) => <option key={c.id} value={c.id}>{c.code} — {c.libelle}{c.banque ? ` (${c.banque})` : ""}</option>)}
        </select></label>
      </BarreFiltres>
      {data && (
        <div className="kpis petit">
          <div className="kpi"><span>Solde au {date(addDays(data.du, -1))}</span><b>{money(data.report)}</b></div>
          <div className="kpi"><span>Crédits</span><b>{money(data.credits)}</b></div>
          <div className="kpi"><span>Débits</span><b>{money(data.debits)}</b></div>
          <div className="kpi"><span>Solde au {date(data.au)}</span><b>{money(data.soldeFin)}</b></div>
        </div>
      )}
      {data && filtre && <SyntheseSelection n={data.selection.nombre} entrees={data.selection.entrees} sorties={data.selection.sorties} libelles={["Crédits", "Débits"]} format={money} />}
      <table className="table">
        <thead><tr><th title="Pointée sur le relevé de la banque">✓</th><th>Date</th><th>Pièce</th><th>Type</th><th>Libellé</th><th>Référence</th>
          <th className="num">Débit</th><th className="num">Crédit</th><th className="num">Solde</th><th></th></tr></thead>
        <tbody>
          {data && <tr className="report"><td></td><td>{date(data.du)}</td><td></td><td></td><td><i>Solde reporté</i></td><td></td><td></td><td></td><td className="num"><b>{money(data.report)}</b></td><td></td></tr>}
          {data?.lignes.map((m: any) => (
            <tr key={m.id}>
              <td><input type="checkbox" className="d-modifier" checked={m.pointe} onChange={() => pointer(m)} title="Pointée sur le relevé de la banque" /></td>
              <td>{date(m.date)}</td><td><LienPiece x={m}>{m.numero}</LienPiece></td><td>{TYPES_MVT_BANQUE[m.type] ?? m.type}</td><td>{m.libelle}</td><td>{m.reference}</td>
              <td className="num">{m.montant < 0 ? money(-m.montant) : ""}</td><td className="num">{m.montant > 0 ? money(m.montant) : ""}</td>
              <td className="num">{money(m.solde)}</td>
              <td>{(m.type === "Credit" || m.type === "Debit") && !m.pointe && <button className="btn lien d-supprimer" onClick={async () => {
                if (await action(() => api.del(`/banque/mouvements/${m.id}`).then(() => true), setErr, `Supprimer l'écriture ${m.numero} ?`)) reload();
              }}>Supprimer</button>}</td>
            </tr>
          ))}
          {data?.lignes.length === 0 && <tr><td colSpan={10} className="vide">Aucune écriture sur la période.</td></tr>}
        </tbody>
      </table>
      {modal && <EcritureForm compteId={compteId} comptes={comptes ?? []} credit={modal === "c"} onClose={(ok) => { setModal(null); if (ok) reload(); }} />}
    </>
  );
}

function EcritureForm({ compteId, comptes, credit, onClose }: { compteId: number | null; comptes: any[]; credit: boolean; onClose: (ok: boolean) => void }) {
  const [m, setM] = useState<any>({ compteBanqueId: compteId, date: today(), credit, montant: 0, libelle: "", reference: "" });
  const [err, setErr] = useState<string | null>(null);
  const b = bind(m, setM);
  return (
    <Modal titre={credit ? "Crédit sur le compte" : "Débit sur le compte"} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Compte *"><select {...b.select("compteBanqueId")}><Options items={comptes.filter((c) => c.actif)} vide="Choisir…" /></select></Field>
        <Field label="Date"><input {...b.date("date")} /></Field>
        <Field label="Montant *"><input {...b.num("montant")} autoFocus /></Field>
        <Field label="Référence" aide="N° d'opération sur le relevé"><input {...b.text("reference")} /></Field>
        <Field label="Libellé *" large><input {...b.text("libelle")} placeholder={credit ? "Virement reçu, intérêts créditeurs…" : "Frais de tenue de compte, commissions, agios, prélèvement…"} /></Field>
      </div>
      <div className="actions" style={{ marginTop: 14 }}>
        <span style={{ flex: 1 }} />
        <button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={async () => { if (await action(() => api.post("/banque/mouvements", m), setErr)) onClose(true); }}>Enregistrer</button>
      </div>
    </Modal>
  );
}
