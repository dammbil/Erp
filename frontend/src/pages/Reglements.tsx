import BarreFiltres, { ChampFiltre, parametres, useFiltres } from "../components/BarreFiltres";
import { BoutonMessage } from "../components/EnvoiMessage";
import { useEffect, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { EditeurEcheancier, LigneEcheance, calculerEcheancier } from "./Traites";
import { api, qs } from "../api";
import TierPicker from "../components/TierPicker";
import { ChoixCaisse } from "./Caisse";
import { addDays, date, money, r3, today } from "../format";
import { Erreur, Field, Options, PageHeader, Pagination, action, bind, useListes, useLoad } from "../ui";

export function ReglementsList() {
  const [f, setF] = useFiltres();
  const l = useListes();
  const [page, setPage] = useState(1);
  useEffect(() => setPage(1), [f]);
  const { data, error, reload } = useLoad(`/reglements${qs({ ...parametres(f), page })}`);
  const [err, setErr] = useState<string | null>(null);
  const champs: ChampFiltre[] = [
    { type: "texte", cle: "numero", label: "N° de règlement" },
    { type: "tiers", cle: "tierId", label: "Client", tiers: "client" },
    { type: "dates", du: "du", au: "au", label: "Date" },
    { type: "select", cle: "modePaiementId", label: "Mode", tous: "Tous modes", options: (l?.modesPaiement ?? []).map((m: any) => [String(m.id), m.libelle] as [string, string]) },
    { type: "montants", min: "montantMin", max: "montantMax", label: "Montant encaissé" },
    { type: "texte", cle: "q", label: "Recherche", placeholder: "Référence, client, n° de facture…", large: true },
  ];
  return (
    <>
      <PageHeader titre="Règlements clients"><Link className="btn primaire d-creer" to="/reglements/nouveau">+ Règlement</Link></PageHeader>
      <BarreFiltres champs={champs} f={f} setF={setF} />
      <Erreur msg={error ?? err} />
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Client</th><th>Mode</th><th>Référence</th><th className="num">Encaissé</th><th className="num">Retenue</th><th>Factures</th><th></th></tr></thead>
        <tbody>
          {data?.items.map((r: any) => (
            <tr key={r.id}>
              <td><Link to={`/reglements/${r.id}`} title="Ouvrir : modifier ou supprimer">{r.numero}</Link></td><td>{date(r.date)}</td><td><Link to={`/tiers/${r.tierId}`}>{r.tier}</Link></td><td>{r.mode}</td>
              <td>{r.reference}{r.dateEcheance ? ` (éch. ${date(r.dateEcheance)})` : ""}</td>
              <td className="num">{money(r.montant)}</td><td className="num">{r.montantRetenue ? money(r.montantRetenue) : ""}</td>
              <td>{r.factures.map((n: string, i: number) => <span key={i}>{i > 0 && ", "}<Link to={`/documents/voir/${r.factureIds[i]}`}>{n}</Link></span>)}</td>
              <td><button className="btn lien d-supprimer" title="Supprimer" onClick={async () => {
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
  const { id } = useParams();
  const edition = id && id !== "nouveau" ? Number(id) : null;
  const [existant, setExistant] = useState<any>(null);
  const [traites, setTraites] = useState<LigneEcheance[]>([]);
  const [ech, setEch] = useState({ nb: 1, premiere: today(), intervalle: 30 });
  const [lieu, setLieu] = useState<string>("");
  const retour = sp.get("retour") || (sp.get("factureId") ? `/documents/voir/${sp.get("factureId")}` : "/reglements");
  const nav = useNavigate();
  const l = useListes();
  const [tier, setTier] = useState<any>(null);
  const [r, setR] = useState<any>({ tierId: null, date: today(), modePaiementId: null, montant: 0, tauxRetenueId: null, montantRetenue: 0,
    numeroCertificat: "", reference: "", banqueId: null, dateEcheance: null, notes: "" });
  const [factures, setFactures] = useState<any[]>([]);
  const [imp, setImp] = useState<Record<number, { montant: number; retenue: number }>>({});
  const [err, setErr] = useState<string | null>(null);
  const b = bind(r, setR);

  async function choisirTier(t: any, reg?: any) {
    const tr = (await api.get(`/tiers/${t.id}`)).tier;
    setTier(tr);
    let fs = (await api.get(`/documents${qs({ type: "Facture", tierId: tr.id, nonSoldees: true, taille: 200 })}`)).items;
    if (reg) {
      // Modification : les factures déjà réglées par ce règlement redeviennent réglables de leur part
      for (const i of reg.imputations) {
        const part = i.montant + i.montantRetenue;
        const f = fs.find((x: any) => x.id === i.factureId);
        if (f) f.resteAPayer = r3(f.resteAPayer + part);
        else fs.push({ id: i.factureId, numero: i.facture, date: i.date, dateEcheance: i.dateEcheance, totalTtc: i.totalTtc, resteAPayer: r3(i.totalTtc - i.montantRegle + part) });
      }
    }
    fs = fs.sort((a: any, b: any) => (a.dateEcheance ?? "").localeCompare(b.dateEcheance ?? ""));
    setFactures(fs);
    if (reg) {
      setImp(Object.fromEntries(reg.imputations.map((i: any) => [i.factureId, { montant: i.montant, retenue: i.montantRetenue }])));
      return;
    }
    setR((x: any) => ({ ...x, tierId: tr.id, modePaiementId: tr.modePaiementId ?? x.modePaiementId, tauxRetenueId: tr.soumisRetenue ? tr.tauxRetenueId : null }));
    const fid = Number(sp.get("factureId"));
    const cible = fs.find((f: any) => f.id === fid);
    if (cible) await recalculer([cible], tr.soumisRetenue ? tr.tauxRetenueId : null);
    else setImp({});
  }

  useEffect(() => {
    if (edition) {
      api.get<any>(`/reglements/${edition}`).then((reg) => {
        setExistant(reg);
        setR({ tierId: reg.tierId, date: reg.date, modePaiementId: reg.modePaiementId, montant: reg.montant, tauxRetenueId: reg.tauxRetenueId,
          montantRetenue: reg.montantRetenue, numeroCertificat: reg.numeroCertificat ?? "", reference: reg.reference ?? "", banqueId: reg.banqueId,
          dateEcheance: reg.dateEcheance, notes: reg.notes ?? "", caisseId: reg.caisseId, compteBanqueId: reg.compteBanqueId ?? null });
        choisirTier({ id: reg.tierId }, reg);
      }).catch((e) => setErr(e.message));
      return;
    }
    const tid = sp.get("tierId");
    if (tid) choisirTier({ id: Number(tid) });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [edition]);

  /**
   * Recalcule la retenue de toutes les factures cochées : le seuil du taux (ex. 1 000 DT) s'apprécie sur la facture
   * ou sur le total du paiement, donc cocher / décocher une facture peut changer la retenue des autres.
   */
  async function recalculer(choix: any[], tauxId: number | null) {
    const total = r3(choix.reduce((s, f) => s + f.resteAPayer, 0));
    const n: Record<number, { montant: number; retenue: number }> = {};
    for (const f of choix) {
      let ret = 0;
      if (tauxId) ret = (await api.get(`/reglements/retenue${qs({ factureId: f.id, tauxRetenueId: tauxId, totalPaiement: total, reste: f.resteAPayer })}`)).montant;
      ret = Math.min(ret, f.resteAPayer);
      n[f.id] = { montant: r3(f.resteAPayer - ret), retenue: ret };
    }
    setImp(n);
    setR((x: any) => ({ ...x, tauxRetenueId: tauxId, montant: r3(Object.values(n).reduce((s, x) => s + x.montant, 0)),
      montantRetenue: r3(Object.values(n).reduce((s, x) => s + x.retenue, 0)) }));
  }

  /**
   * Encaissement partiel saisi sur une facture : la retenue est recalculée sur ce montant (et non sur toute la facture),
   * sans dépasser le reste à payer.
   */
  async function majEncaisse(f: any, montant: number) {
    const n = { ...imp, [f.id]: { ...imp[f.id], montant } };
    setImp(n);
    setR((x: any) => ({ ...x, montant: r3(Object.values(n).reduce((s, x) => s + x.montant, 0)) }));
    let ret = 0;
    if (r.tauxRetenueId && montant > 0) {
      const total = r3(Object.values(n).reduce((s, x) => s + x.montant, 0));
      ret = (await api.get(`/reglements/retenue${qs({ factureId: f.id, tauxRetenueId: r.tauxRetenueId, totalPaiement: total, part: montant })}`)).montant;
      ret = Math.max(0, Math.min(ret, r3(f.resteAPayer - montant)));
    }
    setImp((cur) => {
      if (!cur[f.id] || cur[f.id].montant !== montant) return cur;   // saisie plus récente : on garde
      const m = { ...cur, [f.id]: { ...cur[f.id], retenue: ret } };
      setR((x: any) => ({ ...x, montantRetenue: r3(Object.values(m).reduce((s, x) => s + x.retenue, 0)) }));
      return m;
    });
  }

  async function selectionner(f: any, coche: boolean, tauxId = r.tauxRetenueId) {
    const ids = new Set(Object.keys(imp).map(Number));
    if (coche) ids.add(f.id); else ids.delete(f.id);
    const liste = factures.some((x) => x.id === f.id) ? factures : [...factures, f];
    await recalculer(liste.filter((x) => ids.has(x.id)), tauxId);
  }

  const mode = l?.modesPaiement.find((m: any) => m.id === r.modePaiementId);
  // Virement (ou versement direct) : banque émettrice du client et compte de la société crédité, écrit sur la banque
  const virement = !!mode && !mode.especes && !mode.cheque && !mode.carte && !mode.genereTraite;
  const comptes: any[] = l?.comptesBanque ?? [];
  useEffect(() => {
    if (virement && r.compteBanqueId == null && comptes.length === 1) setR((x: any) => ({ ...x, compteBanqueId: comptes[0].id }));
    if (!virement && r.compteBanqueId != null) setR((x: any) => ({ ...x, compteBanqueId: null }));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [virement, comptes.length]);
  const totalImpute = Object.values(imp).reduce((s, x) => s + x.montant + x.retenue, 0);
  // Mode « traite » (nouveau règlement) : l'encaissement se fait par un échéancier de traites
  const parTraites = !edition && !!mode?.genereTraite;
  const choisies = factures.filter((f) => imp[f.id]);
  const parts = choisies.length ? choisies.map((f) => ({ factureId: f.id, montant: imp[f.id].montant })) : [{ factureId: null, montant: r.montant }];
  const partsCle = JSON.stringify(parts);
  useEffect(() => {
    if (!parTraites) return;
    const premiere = choisies[0]?.dateEcheance && choisies[0].dateEcheance > today() ? choisies[0].dateEcheance : addDays(today(), mode?.intervalleJours || 30);
    const p = { nb: mode?.nbEcheances || 1, premiere, intervalle: mode?.intervalleJours || 30 };
    setEch(p);
    setLieu((x) => x || l?.parametres.traiteLieuCreation || "");
    setTraites(calculerEcheancier(parts, p.nb, p.premiere, p.intervalle));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [parTraites, partsCle]);
  const verrou = existant?.verrou as string | null;

  async function enregistrer() {
    const imputations = Object.entries(imp).map(([fid, x]) => ({ factureId: Number(fid), montant: x.montant, montantRetenue: x.retenue }));
    if (parTraites) {
      const res = await action(() => api.post<any>("/reglements/traites", {
        retenue: r.montantRetenue > 0 ? { ...r, montant: 0, imputations: imputations.map((i) => ({ ...i, montant: 0 })) } : null,
        emission: { tierId: r.tierId, lieuCreation: lieu, notes: r.notes || null,
          echeances: traites.map((t) => ({ factureId: t.factureId, dateEcheance: t.dateEcheance, montant: t.montant })) },
      }), setErr);
      if (res) {
        if (confirm(`${res.traites.length} traite(s) créée(s)${res.reglement ? ` et retenue enregistrée (${res.reglement.numero})` : ""}. Imprimer les traites ?`))
          window.open(`/impression/traites?ids=${res.traites.map((t: any) => t.id).join(",")}`, "_blank");
        nav(retour);
      }
      return;
    }
    const res = await action(() => edition ? api.put(`/reglements/${edition}`, { ...r, imputations }) : api.post("/reglements", { ...r, imputations }), setErr);
    if (res) nav(retour);
  }
  async function supprimer() {
    if (await action(() => api.del(`/reglements/${edition}`).then(() => true), setErr,
      `Supprimer le règlement ${existant.numero} ? Les factures redeviennent dues et l'encaissement est retiré de la caisse ou du compte bancaire.`)) nav(retour);
  }

  return (
    <>
      <PageHeader titre={edition ? `Règlement ${existant?.numero ?? ""}` : parTraites ? "Encaissement par traites" : "Nouveau règlement"}>
        <button className="btn" onClick={() => nav(retour)}>{edition ? "Fermer" : "Annuler"}</button>
        {edition && existant && !verrou && <button className="btn danger d-supprimer" onClick={supprimer}>Supprimer</button>}
        {edition && existant && <BoutonMessage libelle="✉ Remercier…" objet="ConfirmationReglement" tierId={existant.tierId} sourceType="Reglement" sourceId={existant.id} />}
        {!verrou && <button className={`btn primaire ${edition ? "d-modifier" : ""}`} onClick={enregistrer}>{parTraites ? `Créer les ${traites.length} traite(s)` : "Enregistrer"}</button>}
      </PageHeader>
      <Erreur msg={err} />
      {verrou && <div className="alerte info">{verrou} : ce règlement ne se modifie pas ici{existant?.traite ? " (repassez la traite dans un autre statut ou supprimez le règlement depuis la liste)" : " (annulez d'abord le bordereau)"}.</div>}
      <div className="carte form-grille">
        <Field label="Client *" large><TierPicker value={r.tierId} label={tier ? `${tier.code} — ${tier.raisonSociale}` : ""} onChange={(t: any) => choisirTier(t)} /></Field>
        <Field label="Date"><input {...b.date("date")} /></Field>
        <Field label="Mode de paiement *"><select {...b.select("modePaiementId")}><Options items={l?.modesPaiement} vide="Choisir…" /></select></Field>
        {parTraites ? <Field label="Lieu de création des traites"><input value={lieu} onChange={(e) => setLieu(e.target.value)} /></Field> : <>
          <Field label={mode?.code === "CHQ" ? "N° de chèque" : "Référence"}><input {...b.text("reference")} /></Field>
          <ChoixCaisse modeId={r.modePaiementId} value={r.caisseId ?? null} onChange={(id) => setR((x: any) => ({ ...x, caisseId: id }))} />
          <Field label={virement ? "Banque émettrice (client)" : mode?.cheque ? "Banque du chèque" : "Banque"}>
            <select {...b.select("banqueId")}><Options items={l?.banques} label="nom" /></select></Field>
          {virement ? <Field label="Compte de la société crédité *" aide={comptes.length === 0 ? "Aucun compte déclaré : Paramétrage › Comptes bancaires de la société" : "Le virement est écrit sur ce compte (Trésorerie › Banque)."}>
            <select value={r.compteBanqueId ?? ""} onChange={(e) => setR({ ...r, compteBanqueId: e.target.value ? Number(e.target.value) : null })}>
              <option value="">Choisir…</option>
              {comptes.map((c) => <option key={c.id} value={c.id}>{c.libelle}{c.banque ? ` — ${c.banque}` : ""}{c.rib ? ` · ${c.rib}` : ""}</option>)}
            </select></Field>
            : <Field label="Date d'échéance (chèque)"><input {...b.date("dateEcheance")} /></Field>}
        </>}
        <Field label={parTraites ? "Montant couvert par traites" : "Montant encaissé"}>{Object.keys(imp).length === 1
          // Une seule facture cochée : le montant saisi est l'encaissement de cette facture (retenue recalculée dessus)
          ? <input type="number" step="any" value={r.montant} onChange={(e) => { const f = factures.find((x) => imp[x.id]); if (f) majEncaisse(f, Number(e.target.value)); }} />
          : <input {...b.num("montant")} />}</Field>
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
          <p className="aide">Sans sélection, le montant est réparti automatiquement sur les factures les plus anciennes. Pour un encaissement partiel, saisissez le montant encaissé sur la facture : la retenue à la source est calculée sur ce montant.</p>
          <table className="table edit">
            <thead><tr><th></th><th>Facture</th><th>Date</th><th>Échéance</th><th className="num">TTC</th><th className="num">Reste</th><th style={{ width: 130 }}>Encaissé</th><th style={{ width: 130 }}>Retenue</th></tr></thead>
            <tbody>
              {factures.map((f) => (
                <tr key={f.id}>
                  <td><input type="checkbox" checked={!!imp[f.id]} onChange={(e) => selectionner(f, e.target.checked)} /></td>
                  <td><a href={`/documents/voir/${f.id}`} target="_blank" rel="noreferrer" title="Ouvrir la facture (nouvel onglet)">{f.numero}</a></td><td>{date(f.date)}</td><td>{date(f.dateEcheance)}</td>
                  <td className="num">{money(f.totalTtc)}</td><td className="num">{money(f.resteAPayer)}</td>
                  <td>{imp[f.id] && <input type="number" step="any" value={imp[f.id].montant} onChange={(e) => majEncaisse(f, Number(e.target.value))} />}</td>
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
      {parTraites && tier && (
        <div className="carte">
          <h2>Échéancier des traites</h2>
          <p className="aide">Choisissez le nombre de traites et leurs échéances ; chaque date et chaque montant reste modifiable. La facture reste due jusqu'au paiement
            des traites (remise en banque sur bordereau puis crédit, ou statut « Payée »){r.montantRetenue > 0 ? " ; la retenue à la source est enregistrée dès maintenant" : ""}.</p>
          <EditeurEcheancier parts={parts} factures={choisies.map((f) => ({ id: f.id, numero: f.numero }))} lignes={traites} onChange={setTraites}
            params={ech} onParams={setEch} />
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
              <td>{date(x.date)}</td><td>{x.id ? <Link to={`/reglements/${x.id}`}>{x.numero}</Link> : x.numero}</td><td>{x.tier}</td><td>{x.mf}</td><td>{x.taux}</td>
              <td>{x.numeroCertificat ?? <i>certificat manquant</i>}</td><td>{x.factures.join(", ")}</td><td className="num">{money(x.montantRetenue)}</td>
            </tr>
          ))}
        </tbody>
        <tfoot><tr><td colSpan={7}>Total</td><td className="num">{money(data?.reduce((s, x) => s + x.montantRetenue, 0))}</td></tr></tfoot>
      </table>
    </>
  );
}

/** Une instance de formulaire par règlement (nouveau ou n° ouvert). */
export function ReglementPage() {
  const { id } = useParams();
  return <ReglementForm key={id ?? "nouveau"} />;
}
