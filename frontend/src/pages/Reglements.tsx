import { useEffect, useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import TierPicker from "../components/TierPicker";
import { ChoixCaisse } from "./Caisse";
import { date, money, r3, today } from "../format";
import { Erreur, Field, Options, PageHeader, Pagination, action, bind, useListes, useLoad } from "../ui";

export function ReglementsList() {
  const [f, setF] = useState<any>({ q: "", du: "", au: "" });
  const [page, setPage] = useState(1);
  const { data, error, reload } = useLoad(`/reglements${qs({ ...f, page })}`);
  const [err, setErr] = useState<string | null>(null);
  const b = bind(f, setF);
  return (
    <>
      <PageHeader titre="Règlements clients"><Link className="btn primaire d-creer" to="/reglements/nouveau">+ Règlement</Link></PageHeader>
      <div className="filtres">
        <input placeholder="N°, client, référence…" {...b.text("q")} />
        <label>Du <input {...b.date("du")} /></label><label>Au <input {...b.date("au")} /></label>
      </div>
      <Erreur msg={error ?? err} />
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Client</th><th>Mode</th><th>Référence</th><th className="num">Encaissé</th><th className="num">Retenue</th><th>Factures</th><th></th></tr></thead>
        <tbody>
          {data?.items.map((r: any) => (
            <tr key={r.id}>
              <td>{r.numero}</td><td>{date(r.date)}</td><td><Link to={`/tiers/${r.tierId}`}>{r.tier}</Link></td><td>{r.mode}</td>
              <td>{r.reference}{r.dateEcheance ? ` (éch. ${date(r.dateEcheance)})` : ""}</td>
              <td className="num">{money(r.montant)}</td><td className="num">{r.montantRetenue ? money(r.montantRetenue) : ""}</td>
              <td>{r.factures.join(", ")}</td>
              <td><button className="btn lien" title="Supprimer" onClick={async () => {
                if (await action(() => api.del(`/reglements/${r.id}`).then(() => true), setErr, "Supprimer ce règlement ? Les factures redeviendront dues.")) reload();
              }}>✕</button></td>
            </tr>
          ))}
        </tbody>
      </table>
      {data && <Pagination page={page} total={data.total} taille={50} onPage={setPage} />}
    </>
  );
}

export function ReglementForm() {
  const [sp] = useSearchParams();
  const nav = useNavigate();
  const l = useListes();
  const [tier, setTier] = useState<any>(null);
  const [r, setR] = useState<any>({ tierId: null, date: today(), modePaiementId: null, montant: 0, tauxRetenueId: null, montantRetenue: 0,
    numeroCertificat: "", reference: "", banqueId: null, dateEcheance: null, notes: "" });
  const [factures, setFactures] = useState<any[]>([]);
  const [imp, setImp] = useState<Record<number, { montant: number; retenue: number }>>({});
  const [err, setErr] = useState<string | null>(null);
  const b = bind(r, setR);

  async function choisirTier(t: any) {
    const tr = (await api.get(`/tiers/${t.id}`)).tier;
    setTier(tr);
    const fs = (await api.get(`/documents${qs({ type: "Facture", tierId: tr.id, nonSoldees: true, taille: 200 })}`)).items
      .sort((a: any, b: any) => (a.dateEcheance ?? "").localeCompare(b.dateEcheance ?? ""));
    setFactures(fs);
    setR((x: any) => ({ ...x, tierId: tr.id, modePaiementId: tr.modePaiementId ?? x.modePaiementId, tauxRetenueId: tr.soumisRetenue ? tr.tauxRetenueId : null }));
    const fid = Number(sp.get("factureId"));
    const cible = fs.find((f: any) => f.id === fid);
    if (cible) await recalculer([cible], tr.soumisRetenue ? tr.tauxRetenueId : null);
    else setImp({});
  }

  useEffect(() => {
    const tid = sp.get("tierId");
    if (tid) choisirTier({ id: Number(tid) });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  /**
   * Recalcule la retenue de toutes les factures cochées : le seuil du taux (ex. 1 000 DT) s'apprécie sur la facture
   * ou sur le total du paiement, donc cocher / décocher une facture peut changer la retenue des autres.
   */
  async function recalculer(choix: any[], tauxId: number | null) {
    const total = r3(choix.reduce((s, f) => s + f.resteAPayer, 0));
    const n: Record<number, { montant: number; retenue: number }> = {};
    for (const f of choix) {
      let ret = 0;
      if (tauxId) ret = (await api.get(`/reglements/retenue${qs({ factureId: f.id, tauxRetenueId: tauxId, totalPaiement: total })}`)).montant;
      ret = Math.min(ret, f.resteAPayer);
      n[f.id] = { montant: r3(f.resteAPayer - ret), retenue: ret };
    }
    setImp(n);
    setR((x: any) => ({ ...x, tauxRetenueId: tauxId, montant: r3(Object.values(n).reduce((s, x) => s + x.montant, 0)),
      montantRetenue: r3(Object.values(n).reduce((s, x) => s + x.retenue, 0)) }));
  }

  async function selectionner(f: any, coche: boolean, tauxId = r.tauxRetenueId) {
    const ids = new Set(Object.keys(imp).map(Number));
    if (coche) ids.add(f.id); else ids.delete(f.id);
    const liste = factures.some((x) => x.id === f.id) ? factures : [...factures, f];
    await recalculer(liste.filter((x) => ids.has(x.id)), tauxId);
  }

  const mode = l?.modesPaiement.find((m: any) => m.id === r.modePaiementId);
  const totalImpute = Object.values(imp).reduce((s, x) => s + x.montant + x.retenue, 0);

  async function enregistrer() {
    const imputations = Object.entries(imp).map(([fid, x]) => ({ factureId: Number(fid), montant: x.montant, montantRetenue: x.retenue }));
    const res = await action(() => api.post("/reglements", { ...r, imputations }), setErr);
    if (res) nav(sp.get("factureId") ? `/documents/voir/${sp.get("factureId")}` : "/reglements");
  }

  return (
    <>
      <PageHeader titre="Nouveau règlement">
        <button className="btn" onClick={() => nav(-1)}>Annuler</button>
        <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
      </PageHeader>
      <Erreur msg={err} />
      <div className="carte form-grille">
        <Field label="Client *" large><TierPicker value={r.tierId} label={tier ? `${tier.code} — ${tier.raisonSociale}` : ""} onChange={choisirTier} /></Field>
        <Field label="Date"><input {...b.date("date")} /></Field>
        <Field label="Mode de paiement *"><select {...b.select("modePaiementId")}><Options items={l?.modesPaiement} vide="Choisir…" /></select></Field>
        <Field label={mode?.code === "CHQ" ? "N° de chèque" : "Référence"}><input {...b.text("reference")} /></Field>
        <ChoixCaisse modeId={r.modePaiementId} value={r.caisseId ?? null} onChange={(id) => setR((x: any) => ({ ...x, caisseId: id }))} />
        <Field label="Banque"><select {...b.select("banqueId")}><Options items={l?.banques} label="nom" /></select></Field>
        <Field label="Date d'échéance (chèque / traite)"><input {...b.date("dateEcheance")} /></Field>
        <Field label="Montant encaissé"><input {...b.num("montant")} /></Field>
        <Field label="Taux de retenue à la source">
          <select value={r.tauxRetenueId ?? ""} onChange={(e) => {
            const t = e.target.value ? Number(e.target.value) : null;
            const choix = factures.filter((f) => imp[f.id]);
            if (choix.length) recalculer(choix, t); else setR({ ...r, tauxRetenueId: t });
          }}><Options items={l?.retenues} vide="Aucune" /></select>
        </Field>
        <Field label="Montant retenu" aide={Object.keys(imp).length ? "Somme des retenues par facture (modifiables dans le tableau)" : undefined}>
          <input {...b.num("montantRetenue")} readOnly={Object.keys(imp).length > 0} /></Field>
        <Field label="N° certificat de retenue"><input {...b.text("numeroCertificat")} /></Field>
        <Field label="Notes" large><input {...b.text("notes")} /></Field>
      </div>

      {tier && (
        <div className="carte">
          <h2>Factures à régler</h2>
          <p className="aide">Sans sélection, le montant est réparti automatiquement sur les factures les plus anciennes.</p>
          <table className="table edit">
            <thead><tr><th></th><th>Facture</th><th>Date</th><th>Échéance</th><th className="num">TTC</th><th className="num">Reste</th><th style={{ width: 130 }}>Encaissé</th><th style={{ width: 130 }}>Retenue</th></tr></thead>
            <tbody>
              {factures.map((f) => (
                <tr key={f.id}>
                  <td><input type="checkbox" checked={!!imp[f.id]} onChange={(e) => selectionner(f, e.target.checked)} /></td>
                  <td>{f.numero}</td><td>{date(f.date)}</td><td>{date(f.dateEcheance)}</td>
                  <td className="num">{money(f.totalTtc)}</td><td className="num">{money(f.resteAPayer)}</td>
                  <td>{imp[f.id] && <input type="number" step="any" value={imp[f.id].montant} onChange={(e) => {
                    const n = { ...imp, [f.id]: { ...imp[f.id], montant: Number(e.target.value) } }; setImp(n);
                    setR({ ...r, montant: r3(Object.values(n).reduce((s, x) => s + x.montant, 0)) });
                  }} />}</td>
                  <td>{imp[f.id] && <input type="number" step="any" value={imp[f.id].retenue} onChange={(e) => {
                    const n = { ...imp, [f.id]: { ...imp[f.id], retenue: Number(e.target.value) } }; setImp(n);
                    setR({ ...r, montantRetenue: r3(Object.values(n).reduce((s, x) => s + x.retenue, 0)) });
                  }} />}</td>
                </tr>
              ))}
              {factures.length === 0 && <tr><td colSpan={8} className="vide">Aucune facture ouverte : le règlement sera enregistré comme acompte.</td></tr>}
            </tbody>
            <tfoot><tr><td colSpan={5}>Total imputé</td><td className="num" colSpan={3}>{money(totalImpute)}</td></tr></tfoot>
          </table>
        </div>
      )}
    </>
  );
}

export function EtatRetenues() {
  const [f, setF] = useState<any>({ du: `${new Date().getFullYear()}-01-01`, au: today() });
  const { data, error } = useLoad<any[]>(`/reglements/etat-retenues${qs(f)}`);
  const b = bind(f, setF);
  return (
    <>
      <PageHeader titre="Retenues à la source subies"><button className="btn" onClick={() => window.print()}>Imprimer</button></PageHeader>
      <div className="filtres"><label>Du <input {...b.date("du")} /></label><label>Au <input {...b.date("au")} /></label></div>
      <Erreur msg={error} />
      <table className="table">
        <thead><tr><th>Date</th><th>Règlement</th><th>Client</th><th>MF</th><th>Taux</th><th>N° certificat</th><th>Factures</th><th className="num">Montant retenu</th></tr></thead>
        <tbody>
          {data?.map((x, i) => (
            <tr key={i} className={x.numeroCertificat ? "" : "a-verifier"}>
              <td>{date(x.date)}</td><td>{x.numero}</td><td>{x.tier}</td><td>{x.mf}</td><td>{x.taux}</td>
              <td>{x.numeroCertificat ?? <i>certificat manquant</i>}</td><td>{x.factures.join(", ")}</td><td className="num">{money(x.montantRetenue)}</td>
            </tr>
          ))}
        </tbody>
        <tfoot><tr><td colSpan={7}>Total</td><td className="num">{money(data?.reduce((s, x) => s + x.montantRetenue, 0))}</td></tr></tfoot>
      </table>
    </>
  );
}
