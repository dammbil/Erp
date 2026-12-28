import BarreFiltres, { ChampFiltre, SyntheseSelection, parametres, useFiltres } from "../components/BarreFiltres";
import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import LienPiece from "../components/LienPiece";
import { api, qs } from "../api";
import { addDays, date, money, today } from "../format";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, action, bind, invaliderListes, useListes, useLoad, useLigneCiblee } from "../ui";
import TierPicker from "../components/TierPicker";
import CompteSelect from "../components/CompteSelect";
import { OrdresAPayer } from "../components/OrdrePaiement";

export const TYPES_MVT_CAISSE: Record<string, string> = {
  Encaissement: "Encaissement client", Decaissement: "Paiement fournisseur", Entree: "Entrée diverse", Sortie: "Sortie diverse",
  TransfertEntrant: "Transfert reçu", TransfertSortant: "Transfert émis", Ecart: "Écart de clôture",
};
export const TYPES_TRANSFERT: Record<string, string> = {
  CaisseVersBanque: "Versement en banque", BanqueVersCaisse: "Retrait banque → caisse", CaisseVersCaisse: "Caisse → caisse",
};

/** Mouvement divers (entrée ou sortie) d'une caisse. */
function MouvementForm({ caisseId, entree, onClose }: { caisseId: number | null; entree: boolean; onClose: (ok: boolean) => void }) {
  const l = useListes();
  const [m, setM] = useState<any>({ caisseId: caisseId ?? l?.caisseDefaut ?? null, date: today(), entree, montant: 0, libelle: "", reference: "", tierId: null, categorieChargeId: null });
  const [tier, setTier] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const b = bind(m, setM);
  async function ok() {
    if (await action(() => api.post("/caisse/mouvements", m), setErr)) onClose(true);
  }
  return (
    <Modal titre={entree ? "Entrée de caisse" : "Sortie de caisse"} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Caisse *"><select {...b.select("caisseId")}><Options items={l?.caisses} vide="Choisir…" /></select></Field>
        <Field label="Date"><input {...b.date("date")} /></Field>
        <Field label="Montant *"><input {...b.num("montant")} autoFocus /></Field>
        <Field label="Référence" aide="N° de reçu, de bon…"><input {...b.text("reference")} /></Field>
        <Field label="Libellé *" large><input {...b.text("libelle")} placeholder={entree ? "Apport, remboursement…" : "Petite dépense, avance sur frais…"} /></Field>
        <Field label="Tiers (facultatif)" large><TierPicker type="" value={m.tierId} label={tier ? `${tier.code} — ${tier.raisonSociale}` : ""}
          onChange={(t) => { setTier(t); setM({ ...m, tierId: t?.id ?? null }); }} /></Field>
        {!entree && <Field label="Catégorie de charge"><select {...b.select("categorieChargeId")}><Options items={l?.categoriesCharge} vide="—" /></select></Field>}
      </div>
      <div className="actions" style={{ marginTop: 14 }}>
        <span style={{ flex: 1 }} />
        <button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={ok}>Enregistrer</button>
      </div>
    </Modal>
  );
}

/** Transfert : versement en banque, retrait bancaire, caisse → caisse. */
function TransfertForm({ type, caisseId, onClose }: { type: string; caisseId?: number | null; onClose: (ok: boolean) => void }) {
  const l = useListes();
  const { data: toutes } = useLoad<any[]>(type === "CaisseVersCaisse" ? "/caisse" : null);
  const [t, setT] = useState<any>({ type, date: today(), caisseSourceId: type === "BanqueVersCaisse" ? null : caisseId ?? l?.caisseDefaut ?? null,
    caisseCibleId: type === "BanqueVersCaisse" ? caisseId ?? l?.caisseDefaut ?? null : null, compteBanqueId: l?.comptesBanque?.[0]?.id ?? null, montant: 0, reference: "", notes: "" });
  const [err, setErr] = useState<string | null>(null);
  const b = bind(t, setT);
  const { data: soldes } = useLoad<any[]>("/caisse");
  const solde = soldes?.find((c) => c.id === t.caisseSourceId)?.solde;
  async function ok() {
    if (await action(() => api.post("/caisse/transferts", t), setErr)) onClose(true);
  }
  return (
    <Modal titre={TYPES_TRANSFERT[type]} onClose={() => onClose(false)}>
      <Erreur msg={err} />
      {(l?.comptesBanque?.length ?? 0) === 0 && type !== "CaisseVersCaisse" &&
        <Info>Aucun compte bancaire de la société : ajoutez-le dans Paramétrage › Comptes bancaires.</Info>}
      <div className="form-grille">
        {type !== "BanqueVersCaisse" && <Field label="Caisse d'origine *" aide={solde != null ? `Solde : ${money(solde)}` : undefined}>
          <select {...b.select("caisseSourceId")}><Options items={l?.caisses} vide="Choisir…" /></select></Field>}
        {type !== "CaisseVersCaisse" && <Field label="Compte bancaire *"><select {...b.select("compteBanqueId")}><Options items={l?.comptesBanque} vide="Choisir…" /></select></Field>}
        {type === "BanqueVersCaisse" && <Field label="Caisse à alimenter *"><select {...b.select("caisseCibleId")}><Options items={l?.caisses} vide="Choisir…" /></select></Field>}
        {type === "CaisseVersCaisse" && <Field label="Caisse de destination *">
          <select {...b.select("caisseCibleId")}><Options items={(toutes ?? l?.caisses ?? []).filter((c: any) => c.id !== t.caisseSourceId)} vide="Choisir…" /></select></Field>}
        <Field label="Date"><input {...b.date("date")} /></Field>
        <Field label="Montant *"><input {...b.num("montant")} autoFocus /></Field>
        <Field label={type === "CaisseVersBanque" ? "N° de bordereau de versement" : type === "BanqueVersCaisse" ? "N° de chèque de retrait" : "Référence"}>
          <input {...b.text("reference")} /></Field>
        <Field label="Notes" large><input {...b.text("notes")} /></Field>
      </div>
      <div className="actions" style={{ marginTop: 14 }}>
        <span style={{ flex: 1 }} />
        <button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={ok}>Enregistrer</button>
      </div>
    </Modal>
  );
}

/** Arrêté de caisse : comptage et écart. */
// Dinar jordanien : billets 50, 20, 10, 5, 1 ; pièces ½ et ¼ dinar, 10, 5, 2½ et 1 qirsh (1 qirsh = 10 fils)
const COUPURES = [50, 20, 10, 5, 1, 0.5, 0.25, 0.1, 0.05, 0.025, 0.01];
function ClotureForm({ caisseId, onClose }: { caisseId: number; onClose: (ok: boolean) => void }) {
  const [d, setD] = useState(today());
  const { data: ap } = useLoad<any>(`/caisse/clotures/apercu${qs({ caisseId, date: d })}`, [d]);
  const [billets, setBillets] = useState<Record<string, number>>({});
  const [compte, setCompte] = useState<number | null>(null);
  const [notes, setNotes] = useState("");
  const [err, setErr] = useState<string | null>(null);
  const totalBillets = COUPURES.reduce((s, v) => s + v * (billets[v] ?? 0), 0);
  const montant = compte ?? Math.round(totalBillets * 1000) / 1000;
  const ecart = ap ? Math.round((montant - ap.soldeTheorique) * 1000) / 1000 : 0;
  async function ok() {
    const billetage = Object.keys(billets).some((k) => billets[k]) ? JSON.stringify(billets) : null;
    if (await action(() => api.post("/caisse/clotures", { caisseId, date: d, montantCompte: montant, billetage, notes }), setErr,
      ecart !== 0 ? `Clôturer avec un écart de ${money(ecart)} ? Un mouvement d'écart sera passé.` : "Clôturer la caisse ? Les mouvements arrêtés ne pourront plus être supprimés.")) onClose(true);
  }
  return (
    <Modal titre="Clôture de caisse" onClose={() => onClose(false)} large>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Date d'arrêté"><input type="date" value={d} max={today()} onChange={(e) => setD(e.target.value)} /></Field>
        <Field label="Solde théorique"><input readOnly value={money(ap?.soldeTheorique)} /></Field>
        <Field label="Montant compté" aide="Saisi, ou calculé par le billetage">
          <input type="number" step="any" value={compte ?? montant} onChange={(e) => setCompte(e.target.value === "" ? null : Number(e.target.value))} /></Field>
        <Field label="Écart"><input readOnly value={money(ecart)} style={{ color: ecart ? "var(--rouge)" : undefined, fontWeight: 600 }} /></Field>
      </div>
      <h3>Billetage (facultatif)</h3>
      <div className="form-grille" style={{ gridTemplateColumns: "repeat(auto-fill, minmax(110px, 1fr))" }}>
        {COUPURES.map((v) => (
          <Field key={v} label={`${v >= 1 ? v : v.toFixed(3)} JOD`}>
            <input type="number" min={0} value={billets[v] ?? ""} onChange={(e) => { setCompte(null); setBillets({ ...billets, [v]: Number(e.target.value) }); }} />
          </Field>
        ))}
      </div>
      <Field label="Notes" large><input value={notes} onChange={(e) => setNotes(e.target.value)} /></Field>
      <p className="aide">{ap?.mouvements ?? 0} mouvement(s) non clôturé(s) jusqu'au {date(d)}{ap?.derniereCloture ? ` · dernière clôture le ${date(ap.derniereCloture)}` : ""}.</p>
      <div className="actions">
        <span style={{ flex: 1 }} />
        <button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={ok}>Clôturer</button>
      </div>
    </Modal>
  );
}

/** Tableau de bord des caisses accessibles. */
export function Caisses() {
  const { data, error, reload } = useLoad<any[]>("/caisse");
  const [modal, setModal] = useState<{ k: string; caisseId?: number; type?: string } | null>(null);
  const fermer = (ok: boolean) => { setModal(null); if (ok) reload(); };
  return (
    <>
      <PageHeader titre="Caisses">
        <OrdresAPayer />
        <button className="btn d-creer" onClick={() => setModal({ k: "mvt-e" })}>+ Entrée</button>
        <button className="btn d-creer" onClick={() => setModal({ k: "mvt-s" })}>− Sortie</button>
        <button className="btn primaire d-creer" onClick={() => setModal({ k: "tr", type: "CaisseVersBanque" })}>Versement en banque</button>
      </PageHeader>
      <Erreur msg={error} />
      {data?.length === 0 && <Info>Aucune caisse ne vous est affectée. Un administrateur les crée dans Paramétrage › Caisses (titulaire et utilisateurs partagés).</Info>}
      <div className="cartes-param">
        {data?.map((c) => (
          <div key={c.id} className="carte">
            <h2>{c.libelle} <small className="aide">{c.code}</small>{c.parDefaut && <Badge statut="Valide" libelle="Ma caisse" />}{!c.actif && <Badge statut="Annule" libelle="Inactive" />}</h2>
            <div className="kpis petit">
              <div className="kpi"><span>Solde</span><b style={{ color: c.solde < 0 ? "var(--rouge)" : undefined }}>{money(c.solde)}</b></div>
              <div className="kpi"><span>Aujourd'hui</span><b>{money(c.aujourdhui)}</b></div>
            </div>
            <p className="aide">
              Titulaire : {c.responsable ?? "—"}{c.partage ? ` · partagée avec ${c.partage} utilisateur(s)` : ""}<br />
              {c.derniereCloture ? <>Dernière clôture : {date(c.derniereCloture.date)}{c.derniereCloture.ecart ? ` (écart ${money(c.derniereCloture.ecart)})` : ""}</> : "Jamais clôturée"}
              {c.nonClotures > 0 && ` · ${c.nonClotures} mouvement(s) à clôturer`}
            </p>
            {c.auDessusPlafond && <div className="alerte avertissement">Solde au-dessus du plafond ({money(c.plafond)}) : pensez à verser en banque.</div>}
            <div className="actions">
              <Link className="btn petit" to={`/caisse/journal?caisseId=${c.id}`}>Journal</Link>
              <button className="btn petit d-creer" onClick={() => setModal({ k: "tr", type: "CaisseVersBanque", caisseId: c.id })}>Verser</button>
              <button className="btn petit d-creer" onClick={() => setModal({ k: "tr", type: "BanqueVersCaisse", caisseId: c.id })}>Alimenter</button>
              <button className="btn petit d-creer" onClick={() => setModal({ k: "tr", type: "CaisseVersCaisse", caisseId: c.id })}>Vers une caisse</button>
              <button className="btn petit d-creer" onClick={() => setModal({ k: "clo", caisseId: c.id })}>Clôturer</button>
            </div>
          </div>
        ))}
      </div>
      {modal?.k === "mvt-e" && <MouvementForm caisseId={null} entree onClose={fermer} />}
      {modal?.k === "mvt-s" && <MouvementForm caisseId={null} entree={false} onClose={fermer} />}
      {modal?.k === "tr" && <TransfertForm type={modal.type!} caisseId={modal.caisseId} onClose={fermer} />}
      {modal?.k === "clo" && <ClotureForm caisseId={modal.caisseId!} onClose={fermer} />}
    </>
  );
}

/** Journal d'une caisse : report, mouvements, solde progressif. */
export function JournalCaisse() {
  const l = useListes();
  const defauts = { du: addDays(today(), -30), au: today() };
  const [f, setF] = useFiltres(defauts);
  const caisseId = Number(f.caisseId) || l?.caisseDefaut || l?.caisses?.[0]?.id || null;
  const { data, error, reload } = useLoad<any>(caisseId ? `/caisse/mouvements${qs({ ...parametres(f), caisseId })}` : null);
  const [modal, setModal] = useState<string | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const fermer = (ok: boolean) => { setModal(null); if (ok) reload(); };
  const champs: ChampFiltre[] = [
    { type: "dates", du: "du", au: "au", label: "Période" },
    { type: "texte", cle: "numero", label: "N° de pièce" },
    { type: "select", cle: "type", label: "Type", tous: "Tous les mouvements", options: Object.entries(TYPES_MVT_CAISSE) as [string, string][] },
    { type: "select", cle: "sens", label: "Sens", tous: "Entrées et sorties", options: [["entrees", "Entrées"], ["sorties", "Sorties"]] },
    { type: "tiers", cle: "tierId", label: "Client / fournisseur", tiers: "tous" },
    { type: "montants", min: "montantMin", max: "montantMax", label: "Montant" },
    { type: "select", cle: "categorieChargeId", label: "Catégorie de charge", tous: "Toutes", options: (l?.categoriesCharge ?? []).map((c: any) => [String(c.id), c.libelle] as [string, string]) },
    { type: "texte", cle: "q", label: "Recherche", placeholder: "Libellé, référence, tiers…", large: true },
    { type: "texte", cle: "utilisateur", label: "Saisi par" },
    { type: "case", cle: "nonClotures", label: "Non clôturés" },
  ];
  const filtre = champs.some((c) => c.type === "dates" ? false : c.type === "montants" ? f[c.min] || f[c.max] : f[c.cle]);
  return (
    <>
      <PageHeader titre={`Journal de caisse${data ? ` — ${data.caisse.libelle}` : ""}`}>
        <button className="btn d-creer" onClick={() => setModal("e")}>+ Entrée</button>
        <button className="btn d-creer" onClick={() => setModal("s")}>− Sortie</button>
        {caisseId && <button className="btn d-creer" onClick={() => setModal("clo")}>Clôturer</button>}
        <button className="btn" onClick={() => window.print()}>Imprimer</button>
      </PageHeader>
      <Erreur msg={error ?? err} />
      <BarreFiltres champs={champs} f={f} setF={setF} defauts={defauts}>
        <label className="filtre"><span>Caisse</span><select value={caisseId ?? ""} onChange={(e) => setF({ ...f, caisseId: e.target.value })}><Options items={l?.caisses} vide={false} /></select></label>
      </BarreFiltres>
      {data && (
        <div className="kpis petit">
          <div className="kpi"><span>Solde au {date(data.du)}</span><b>{money(data.report)}</b></div>
          <div className="kpi"><span>Entrées</span><b>{money(data.entrees)}</b></div>
          <div className="kpi"><span>Sorties</span><b>{money(data.sorties)}</b></div>
          <div className="kpi"><span>Solde au {date(data.au)}</span><b>{money(data.soldeFin)}</b></div>
        </div>
      )}
      {data && filtre && <SyntheseSelection n={data.selection.nombre} entrees={data.selection.entrees} sorties={data.selection.sorties} format={money} />}
      <table className="table">
        <thead><tr><th>Date</th><th>Pièce</th><th>Type</th><th>Libellé</th><th>Référence</th><th className="num">Entrée</th><th className="num">Sortie</th><th className="num">Solde</th><th></th></tr></thead>
        <tbody>
          {data?.lignes.map((m: any) => (
            <tr key={m.id}>
              <td>{date(m.date)}</td><td><LienPiece x={m}>{m.numero}</LienPiece></td><td>{TYPES_MVT_CAISSE[m.type] ?? m.type}</td>
              <td>{m.libelle}{m.tier && <small className="aide"> · {m.tier}</small>}</td><td>{m.reference}</td>
              <td className="num">{m.montant > 0 ? money(m.montant) : ""}</td><td className="num">{m.montant < 0 ? money(-m.montant) : ""}</td>
              <td className="num">{money(m.solde)}</td>
              <td>{m.cloture ? <span title="Arrêté par une clôture">🔒</span>
                : (m.type === "Entree" || m.type === "Sortie") && <button className="btn lien d-supprimer" onClick={async () => {
                  if (await action(() => api.del(`/caisse/mouvements/${m.id}`).then(() => true), setErr, `Supprimer le mouvement ${m.numero} ?`)) reload();
                }}>Supprimer</button>}</td>
            </tr>
          ))}
          {data?.lignes.length === 0 && <tr><td colSpan={9} className="vide">{filtre ? "Aucun mouvement ne correspond aux filtres." : "Aucun mouvement sur la période."}</td></tr>}
        </tbody>
      </table>
      {modal === "e" && <MouvementForm caisseId={caisseId} entree onClose={fermer} />}
      {modal === "s" && <MouvementForm caisseId={caisseId} entree={false} onClose={fermer} />}
      {modal === "clo" && caisseId && <ClotureForm caisseId={caisseId} onClose={fermer} />}
    </>
  );
}

/** Transferts caisse ↔ banque ↔ caisse. */
export function TransfertsTresorerie() {
  const defautsT = { du: addDays(today(), -90), au: today() };
  const [f, setF] = useFiltres(defautsT);
  const { data, error, reload } = useLoad<any[]>(`/caisse/transferts${qs(parametres(f))}`);
  const { data: comptes } = useLoad<any[]>("/caisse/comptes-banque");
  const l = useListes();
  const champsT: ChampFiltre[] = [
    { type: "dates", du: "du", au: "au", label: "Période" },
    { type: "texte", cle: "numero", label: "N° de transfert" },
    { type: "select", cle: "type", label: "Type", tous: "Tous types", options: Object.entries(TYPES_TRANSFERT) as [string, string][] },
    { type: "select", cle: "caisseId", label: "Caisse", tous: "Toutes", options: (l.caisses ?? []).map((c: any) => [String(c.id), c.libelle] as [string, string]) },
    { type: "select", cle: "compteBanqueId", label: "Compte bancaire", tous: "Tous", options: (comptes ?? []).map((c: any) => [String(c.id), c.libelle] as [string, string]) },
    { type: "montants", min: "montantMin", max: "montantMax", label: "Montant" },
    { type: "select", cle: "etat", label: "État", tous: "Actifs et annulés", options: [["actifs", "Actifs"], ["annules", "Annulés"]] },
    { type: "texte", cle: "utilisateur", label: "Saisi par" },
    { type: "texte", cle: "q", label: "Recherche", placeholder: "Référence, notes…", large: true },
  ];
  const cible = useLigneCiblee();
  const [type, setType] = useState<string | null>(null);
  const [err, setErr] = useState<string | null>(null);
  return (
    <>
      <PageHeader titre="Transferts caisse / banque">
        {Object.entries(TYPES_TRANSFERT).map(([k, v]) => <button key={k} className={`btn d-creer ${k === "CaisseVersBanque" ? "primaire" : ""}`} onClick={() => setType(k)}>{v}</button>)}
      </PageHeader>
      <Erreur msg={error ?? err} />
      {comptes && comptes.length > 0 && (
        <div className="kpis petit">
          {comptes.map((c) => <div key={c.id} className="kpi"><span>{c.libelle}{c.banque ? ` (${c.banque})` : ""}</span><b>{money(c.solde)}</b>
            <small className="aide">solde du compte · versé {money(c.verse)} · retiré {money(c.retire)}</small></div>)}
        </div>
      )}
      <BarreFiltres champs={champsT} f={f} setF={setF} defauts={defautsT} />
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Type</th><th>De</th><th>Vers</th><th>Référence</th><th className="num">Montant</th><th>Par</th><th></th></tr></thead>
        <tbody>
          {data?.map((t) => (
            <tr key={t.id} className={`${t.annule ? "inactif" : ""} ${cible(t.id)}`}>
              <td>{t.numero}</td><td>{date(t.date)}</td><td>{TYPES_TRANSFERT[t.type]}</td>
              <td>{t.type === "BanqueVersCaisse" ? t.banque : t.source}</td><td>{t.type === "CaisseVersBanque" ? t.banque : t.cible}</td>
              <td>{t.reference}</td><td className="num">{money(t.montant)}</td><td>{t.utilisateur}</td>
              <td>{t.annule ? <Badge statut="Annule" libelle="Annulé" /> : <button className="btn lien d-modifier" onClick={async () => {
                if (await action(() => api.post(`/caisse/transferts/${t.id}/annuler`).then(() => true), setErr, `Annuler le transfert ${t.numero} ? Les mouvements de caisse sont retirés ou contre-passés.`)) reload();
              }}>Annuler</button>}</td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={9} className="vide">Aucun transfert sur la période.</td></tr>}
        </tbody>
      </table>
      {type && <TransfertForm type={type} onClose={(ok) => { setType(null); if (ok) reload(); }} />}
    </>
  );
}

/** Historique des clôtures. */
export function CloturesCaisse() {
  const l = useListes();
  const [caisseId, setCaisseId] = useState<number | null>(null);
  const { data, error, reload } = useLoad<any[]>(`/caisse/clotures${qs({ caisseId })}`, [caisseId]);
  const [cloture, setCloture] = useState<number | null>(null);
  return (
    <>
      <PageHeader titre="Clôtures de caisse">
        {(l?.caisses?.length ?? 0) > 0 && <button className="btn primaire d-creer" onClick={() => setCloture(caisseId ?? l?.caisseDefaut ?? l!.caisses[0].id)}>Clôturer une caisse</button>}
      </PageHeader>
      <Erreur msg={error} />
      <div className="filtres">
        <select value={caisseId ?? ""} onChange={(e) => setCaisseId(e.target.value ? Number(e.target.value) : null)}><Options items={l?.caisses} vide="Toutes les caisses" /></select>
      </div>
      <table className="table">
        <thead><tr><th>Date</th><th>Caisse</th><th className="num">Solde théorique</th><th className="num">Compté</th><th className="num">Écart</th><th>Par</th><th>Notes</th></tr></thead>
        <tbody>
          {data?.map((c) => (
            <tr key={c.id} className={c.ecart ? "a-verifier" : ""}>
              <td>{date(c.date)}</td><td>{c.caisse}</td><td className="num">{money(c.soldeTheorique)}</td><td className="num">{money(c.montantCompte)}</td>
              <td className="num">{c.ecart ? money(c.ecart) : "—"}</td><td>{c.utilisateur}</td><td>{c.notes}</td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={7} className="vide">Aucune clôture.</td></tr>}
        </tbody>
      </table>
      {cloture && <ClotureForm caisseId={cloture} onClose={(ok) => { setCloture(null); if (ok) reload(); }} />}
    </>
  );
}

/** Paramétrage › Caisses : titulaire, partage, solde d'ouverture. */
export function ParamCaisses() {
  const l = useListes();
  const { data, error, reload } = useLoad<any[]>("/param/caisses");
  const { data: users } = useLoad<any[]>("/param/caisses/utilisateurs");
  const [edit, setEdit] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const b = bind(edit ?? {}, setEdit);
  const nom = (id: number) => users?.find((u) => u.id === id)?.nomComplet ?? `#${id}`;
  useEffect(() => setErr(null), [edit?.id]);
  async function enregistrer() {
    const ok = await action(() => (edit.id ? api.put(`/param/caisses/${edit.id}`, edit) : api.post("/param/caisses", edit)), setErr);
    if (ok) { setEdit(null); invaliderListes(); reload(); }
  }
  return (
    <>
      <PageHeader titre="Caisses">
        <button className="btn primaire d-creer" onClick={() => setEdit({ code: "", libelle: "", responsableId: null, utilisateurs: [], soldeOuverture: 0, dateOuverture: today(), plafond: 0, autoriserNegatif: false, actif: true, notes: "" })}>+ Caisse</button>
      </PageHeader>
      <Info>
        Chaque caisse a un titulaire (sa caisse par défaut) et peut être partagée avec d'autres utilisateurs. Les administrateurs voient toutes les caisses.
        Les règlements clients et paiements fournisseurs dont le mode est « espèces » mouvementent la caisse choisie. Le module s'active dans Paramètres généraux.
      </Info>
      <Erreur msg={error} />
      <table className="table">
        <thead><tr><th>Code</th><th>Libellé</th><th>Titulaire</th><th>Partagée avec</th><th className="num">Ouverture</th><th className="num">Plafond</th><th>Actif</th><th></th></tr></thead>
        <tbody>
          {data?.map((c) => (
            <tr key={c.id} className={c.actif ? "" : "inactif"}>
              <td>{c.code}</td><td>{c.libelle}</td><td>{c.responsable ?? "—"}</td><td>{c.utilisateurs.map(nom).join(", ") || "—"}</td>
              <td className="num">{money(c.soldeOuverture)} <small className="aide">{date(c.dateOuverture)}</small></td>
              <td className="num">{c.plafond ? money(c.plafond) : ""}</td><td>{c.actif ? "✔" : ""}</td>
              <td className="actions">
                <button className="btn lien d-modifier" onClick={() => setEdit({ ...c })}>Modifier</button>
                {c.mouvements === 0 && <button className="btn lien d-supprimer" onClick={async () => {
                  if (await action(() => api.del(`/param/caisses/${c.id}`).then(() => true), setErr, `Supprimer la caisse ${c.libelle} ?`)) { invaliderListes(); reload(); }
                }}>Supprimer</button>}
              </td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={8} className="vide">Aucune caisse.</td></tr>}
        </tbody>
      </table>
      <Erreur msg={!edit ? err : null} />
      {edit && (
        <Modal titre={edit.id ? `Caisse ${edit.code}` : "Nouvelle caisse"} onClose={() => setEdit(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Code" aide="Vide = attribué automatiquement"><input {...b.text("code")} /></Field>
            <Field label="Libellé *"><input {...b.text("libelle")} autoFocus /></Field>
            <Field label="Titulaire"><select {...b.select("responsableId")}><Options items={users ?? undefined} label="nomComplet" vide="—" /></select></Field>
            <Field label="Solde d'ouverture"><input {...b.num("soldeOuverture")} /></Field>
            <Field label="Date d'ouverture"><input {...b.date("dateOuverture")} /></Field>
            <Field label="Plafond d'encaisse" aide="0 = aucun ; au-delà, un versement en banque est conseillé"><input {...b.num("plafond")} /></Field>
            <div className="field large checks" style={{ flexDirection: "column", alignItems: "flex-start", gap: 6 }}>
              <span>Partagée avec</span>
              {users?.filter((u) => u.id !== edit.responsableId).map((u) => (
                <label key={u.id}><input type="checkbox" checked={edit.utilisateurs.includes(u.id)} onChange={(e) => setEdit({ ...edit,
                  utilisateurs: e.target.checked ? [...edit.utilisateurs, u.id] : edit.utilisateurs.filter((x: number) => x !== u.id) })} /> {u.nomComplet} <small className="aide">({u.login})</small></label>
              ))}
            </div>
            <div className="field large checks">
              <label><input {...b.check("autoriserNegatif")} /> Autoriser un solde négatif</label>
              <label><input {...b.check("actif")} /> Active</label>
            </div>
            {l?.parametres?.comptabiliteActive && <Field label="Compte comptable de la caisse" aide="Encaissements et décaissements en espèces de cette caisse (règlements, point de vente). Par défaut : caisse des paramètres comptables.">
              <CompteSelect value={edit.compteComptable} natures={["Actif"]} defaut="caisse" onChange={(v) => setEdit({ ...edit, compteComptable: v })} /></Field>}
            <Field label="Notes" large><input {...b.text("notes")} /></Field>
          </div>
          <div className="actions" style={{ marginTop: 14 }}>
            <span style={{ flex: 1 }} />
            <button className="btn" onClick={() => setEdit(null)}>Annuler</button>
            <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
          </div>
        </Modal>
      )}
    </>
  );
}

/** Choix de la caisse dans un règlement en espèces (si le module est actif). */
export function ChoixCaisse({ modeId, value, onChange }: { modeId: number | null; value: number | null; onChange: (id: number | null) => void }) {
  const l = useListes();
  const mode = l?.modesPaiement.find((m: any) => m.id === modeId);
  const actif = !!l?.parametres.caisseActive && !!mode?.especes;
  useEffect(() => { if (actif && value == null && l?.caisseDefaut) onChange(l.caisseDefaut); /* eslint-disable-next-line */ }, [actif]);
  if (!actif) return null;
  return (
    <Field label="Caisse *" aide={(l?.caisses?.length ?? 0) === 0 ? "Aucune caisse ne vous est affectée" : undefined}>
      <select value={value ?? ""} onChange={(e) => onChange(e.target.value ? Number(e.target.value) : null)}><Options items={l?.caisses} vide="Choisir…" /></select>
    </Field>
  );
}
