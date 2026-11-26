import { useEffect, useMemo, useRef, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api, qs } from "../api";
import { date, money, qte, r3, today } from "../format";
import { locale } from "../i18n";
import { Badge, Erreur, Info, Modal, Options, PageHeader, action, useListes, useLoad } from "../ui";
import TierPicker from "../components/TierPicker";
import { useAuth } from "../App";

type Ligne = { cle: number; articleId: number; code: string; designation: string; quantite: number; prixUnitaireTtc: number; prixCatalogue: number;
  remisePct: number; tva: number; numerosSerie?: string; suivi: string; stock: number; stockable: boolean };

const totalLigne = (l: Ligne) => r3(r3(l.quantite * l.prixUnitaireTtc) * (1 - l.remisePct / 100));

/** Impression du reçu dans un cadre caché (pas de fenêtre surgissante bloquée). */
function imprimerTicket(id: number) {
  const f = document.createElement("iframe");
  f.style.cssText = "position:fixed;right:0;bottom:0;width:0;height:0;border:0";
  f.src = `/impression/ticket/${id}?auto=1`;
  document.body.appendChild(f);
  setTimeout(() => f.remove(), 60000);
}

/** Écran de vente au comptoir : recherche / douchette, tuiles par famille, panier, paiement multiple, reçu. */
export default function PointDeVente() {
  const { user } = useAuth();
  const nav = useNavigate();
  const [ctx, setCtx] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [q, setQ] = useState("");
  const [famille, setFamille] = useState<number | null>(null);
  const [articles, setArticles] = useState<any[]>([]);
  const [lignes, setLignes] = useState<Ligne[]>([]);
  const [client, setClient] = useState<any>(null);
  const [caisseId, setCaisseId] = useState<number | null>(null);
  const [depotId, setDepotId] = useState<number | null>(null);
  const [payer, setPayer] = useState(false);
  const [fini, setFini] = useState<any>(null);
  const recherche = useRef<HTMLInputElement>(null);
  const cle = useRef(1);

  useEffect(() => {
    api.get("/pos/contexte").then((c) => {
      setCtx(c); setCaisseId(c.caisseDefaut ?? c.caisses?.[0]?.id ?? null);
      // Dernier dépôt choisi sur ce poste, s'il est toujours affecté à l'utilisateur
      let memo: number | null = null;
      try { memo = Number(localStorage.getItem("erp.pos.depot")) || null; } catch { /* stockage indisponible */ }
      setDepotId(c.depots.some((d: any) => d.id === memo) ? memo : c.depotId);
    }).catch((e) => setErr(e.message));
  }, []);
  useEffect(() => {
    if (!ctx || !depotId) return;
    const h = setTimeout(() => api.get(`/pos/articles${qs({ q, familleId: famille, depotId, taille: 60 })}`).then(setArticles).catch((e) => setErr(e.message)), q ? 200 : 0);
    return () => clearTimeout(h);
  }, [q, famille, ctx, depotId]);
  useEffect(() => {
    const touche = (e: KeyboardEvent) => {
      if (e.key === "F2") { e.preventDefault(); recherche.current?.focus(); }
      if (e.key === "F9" && lignes.length && !payer) { e.preventDefault(); setPayer(true); }
    };
    window.addEventListener("keydown", touche);
    return () => window.removeEventListener("keydown", touche);
  }, [lignes.length, payer]);

  function ajouter(a: any) {
    setErr(null);
    let serie: string | undefined;
    if (a.suivi === "Serie") {
      serie = window.prompt(`N° de série de ${a.designation}`)?.trim();
      if (!serie) return;
      if (lignes.some((l) => l.articleId === a.id && (l.numerosSerie ?? "").split(",").includes(serie!))) { setErr(`N° ${serie} déjà dans le ticket.`); return; }
    }
    setLignes((ls) => {
      const i = ls.findIndex((l) => l.articleId === a.id && l.prixUnitaireTtc === a.prixTtc && l.remisePct === 0);
      if (i >= 0) return ls.map((l, j) => j !== i ? l : { ...l, quantite: l.quantite + 1, numerosSerie: serie ? [l.numerosSerie, serie].filter(Boolean).join(",") : l.numerosSerie });
      return [...ls, { cle: cle.current++, articleId: a.id, code: a.code, designation: a.designation, quantite: 1, prixUnitaireTtc: a.prixTtc, prixCatalogue: a.prixTtc,
        remisePct: 0, tva: a.tva, numerosSerie: serie, suivi: a.suivi, stock: a.stock, stockable: a.stockable }];
    });
  }

  async function scanner() {
    const v = q.trim();
    if (!v) return;
    const r: any[] = await api.get(`/pos/articles${qs({ code: v, depotId })}`);
    if (r.length === 1) { ajouter(r[0]); setQ(""); }
    else if (articles.length === 1) { ajouter(articles[0]); setQ(""); }
    else if (r.length === 0 && articles.length === 0) setErr(`Aucun article pour « ${v} ».`);
  }

  const maj = (k: number, p: Partial<Ligne>) => setLignes((ls) => ls.map((l) => (l.cle === k ? { ...l, ...p } : l)));
  const total = r3(lignes.reduce((s, l) => s + totalLigne(l), 0));
  const nbArticles = lignes.reduce((s, l) => s + l.quantite, 0);

  if (!ctx) return <div className="pos-ecran"><div className="pos-vide">{err ? <Erreur msg={err} /> : "Chargement…"}</div></div>;
  return (
    <div className="pos-ecran">
      <header className="pos-entete">
        <button className="btn" onClick={() => nav("/")}>← ERP</button>
        <b>Point de vente</b>
        {ctx.depots.length > 1 ? (
          <select title="Dépôt de vente" value={depotId ?? ""} style={{ width: "auto" }} onChange={(e) => {
            const d = Number(e.target.value);
            setDepotId(d);
            try { localStorage.setItem("erp.pos.depot", String(d)); } catch { /* stockage indisponible */ }
          }}>
            {ctx.depots.map((d: any) => <option key={d.id} value={d.id}>{d.code} — {d.libelle}</option>)}
          </select>
        ) : <span className="aide">{ctx.depots[0]?.libelle}</span>}
        {ctx.caisseActive && (
          <select value={caisseId ?? ""} onChange={(e) => setCaisseId(e.target.value ? Number(e.target.value) : null)} style={{ width: "auto" }}>
            <Options items={ctx.caisses} vide="Caisse…" />
          </select>
        )}
        <span style={{ flex: 1 }} />
        <span className="aide">{user?.nom}</span>
        <Link className="btn" to="/pos/tickets">Tickets</Link>
        <Link className="btn" to="/pos/rapport">Rapport Z</Link>
      </header>
      <div className="pos-corps">
        <section className="pos-catalogue">
          <input ref={recherche} autoFocus className="pos-recherche" value={q} placeholder="Code-barres, code ou désignation… (F2)"
            onChange={(e) => setQ(e.target.value)} onKeyDown={(e) => { if (e.key === "Enter") { e.preventDefault(); scanner(); } }} />
          {ctx.familles.length > 0 && (
            <div className="pos-familles">
              <button className={famille == null ? "actif" : ""} onClick={() => setFamille(null)}>Tout</button>
              {ctx.familles.map((f: any) => <button key={f.id} className={famille === f.id ? "actif" : ""} onClick={() => setFamille(f.id)}>{f.libelle}</button>)}
            </div>
          )}
          <Erreur msg={err} />
          <div className={ctx.posTuiles ? "pos-tuiles" : "pos-liste"}>
            {articles.map((a) => (
              <button key={a.id} className="pos-tuile" onClick={() => ajouter(a)}>
                <span className="nom">{a.designation}</span>
                <span className="code">{a.code}</span>
                <span className="bas"><b>{money(a.prixTtc)}</b>{a.stockable && <small className={a.stock <= 0 ? "rouge" : ""}>{qte(a.stock)}</small>}</span>
              </button>
            ))}
            {articles.length === 0 && <div className="pos-vide">Aucun article.</div>}
          </div>
        </section>
        <aside className="pos-panier">
          <div className="pos-client">
            <TierPicker type="client" value={client?.id ?? null} label={client ? `${client.code} — ${client.raisonSociale}` : ""} onChange={setClient} />
            {client ? <button className="btn lien" onClick={() => setClient(null)}>✕</button> : <small className="aide">{ctx.client}</small>}
          </div>
          <div className="pos-lignes">
            {lignes.map((l) => (
              <div key={l.cle} className="pos-ligne">
                <div className="haut">
                  <span className="des">{l.designation}{l.numerosSerie && <small> [{l.numerosSerie}]</small>}</span>
                  <b>{money(totalLigne(l))}</b>
                </div>
                <div className="bas">
                  <div className="qte">
                    <button disabled={l.suivi === "Serie"} onClick={() => l.quantite > 1 ? maj(l.cle, { quantite: l.quantite - 1 }) : setLignes(lignes.filter((x) => x.cle !== l.cle))}>−</button>
                    <input type="number" step="any" value={l.quantite} disabled={l.suivi === "Serie"} onChange={(e) => maj(l.cle, { quantite: Math.max(0, Number(e.target.value)) })} />
                    <button disabled={l.suivi === "Serie"} onClick={() => maj(l.cle, { quantite: l.quantite + 1 })}>+</button>
                  </div>
                  <span>×</span>
                  {ctx.posModifierPrix
                    ? <input type="number" step="any" className="pu" value={l.prixUnitaireTtc} onChange={(e) => maj(l.cle, { prixUnitaireTtc: Number(e.target.value) })} />
                    : <span className="pu">{money(l.prixUnitaireTtc)}</span>}
                  {ctx.posRemise && <label className="rem">−<input type="number" step="any" min={0} max={ctx.remiseMaxLigne} value={l.remisePct}
                    onChange={(e) => maj(l.cle, { remisePct: Math.max(0, Math.min(ctx.remiseMaxLigne, Number(e.target.value))) })} />%</label>}
                  <button className="btn lien" title="Retirer" onClick={() => setLignes(lignes.filter((x) => x.cle !== l.cle))}>✕</button>
                </div>
                {l.stockable && l.quantite > l.stock && <small className="rouge">Stock disponible : {qte(l.stock)}</small>}
              </div>
            ))}
            {lignes.length === 0 && <div className="pos-vide">Scannez ou touchez un article.</div>}
          </div>
          <div className="pos-total">
            <div><span>{qte(nbArticles)} article(s)</span><b>{money(total)}</b></div>
            <div className="actions">
              <button className="btn" disabled={!lignes.length} onClick={() => { if (confirm("Vider le ticket ?")) setLignes([]); }}>Vider</button>
              <button className="btn primaire pos-payer" disabled={!lignes.length} onClick={() => setPayer(true)}>Payer (F9)</button>
            </div>
          </div>
        </aside>
      </div>
      {payer && <Paiement ctx={ctx} total={total} onClose={() => setPayer(false)} onValider={async (paiements) => {
        const r = await action(() => api.post("/pos/tickets", {
          tierId: client?.id ?? null, caisseId, depotId, notes: null,
          lignes: lignes.map((l) => ({ articleId: l.articleId, quantite: l.quantite, prixUnitaireTtc: l.prixUnitaireTtc, remisePct: l.remisePct, numerosSerie: l.numerosSerie ?? null })),
          paiements,
        }), setErr);
        setPayer(false);
        if (r) {
          setFini(r); setLignes([]); setClient(null); setQ("");
          if (ctx.ticketImpressionAuto) imprimerTicket(r.id);
          api.get(`/pos/articles${qs({ familleId: famille, depotId, taille: 60 })}`).then(setArticles);
        }
      }} />}
      {fini && (
        <Modal titre={`Ticket ${fini.numero}`} onClose={() => { setFini(null); recherche.current?.focus(); }}>
          <div className="pos-fini">
            <div>Total <b>{money(fini.totalTtc)}</b></div>
            {fini.montantRendu > 0 && <div className="rendu">Rendu <b>{money(fini.montantRendu)}</b></div>}
          </div>
          <div className="actions">
            <button className="btn" onClick={() => imprimerTicket(fini.id)}>Imprimer le reçu</button>
            <span style={{ flex: 1 }} />
            <button className="btn primaire" autoFocus onClick={() => { setFini(null); recherche.current?.focus(); }}>Nouveau ticket</button>
          </div>
        </Modal>
      )}
    </div>
  );
}

/** Paiement : un ou plusieurs modes, monnaie rendue sur les espèces. */
function Paiement({ ctx, total, onClose, onValider }: { ctx: any; total: number; onClose: () => void; onValider: (p: any[]) => Promise<void> }) {
  const especes = ctx.modes.find((m: any) => m.especes);
  const [montants, setMontants] = useState<Record<number, number>>(() => (especes ? { [especes.id]: total } : ctx.modes[0] ? { [ctx.modes[0].id]: total } : {}));
  const [refs, setRefs] = useState<Record<number, string>>({});
  const [envoi, setEnvoi] = useState(false);
  const paye = r3(Object.values(montants).reduce((s, v) => s + (v || 0), 0));
  const esp = especes ? montants[especes.id] || 0 : 0;
  const rendu = r3(Math.max(0, paye - total));
  const reste = r3(Math.max(0, total - paye));
  const erreur = reste > 0 ? `Reste à payer : ${money(reste)}` : rendu > esp + 0.0005 ? "La monnaie ne se rend que sur les espèces." : null;
  const billets = useMemo(() => {
    const v = [5, 10, 20, 50].map((b) => Math.ceil(total / b) * b).filter((x) => x > total);
    return [...new Set(v)].slice(0, 4);
  }, [total]);
  const choisir = (id: number) => {
    const autres = r3(Object.entries(montants).filter(([k]) => Number(k) !== id).reduce((s, [, v]) => s + (v || 0), 0));
    setMontants({ ...montants, [id]: r3(Math.max(0, total - autres)) });
  };
  return (
    <Modal titre="Paiement" onClose={onClose}>
      <div className="pos-a-payer">À payer <b>{money(total)}</b></div>
      <div className="pos-modes">
        {ctx.modes.map((m: any) => (
          <div key={m.id} className={`pos-mode${montants[m.id] ? " actif" : ""}`}>
            <button className="btn" onClick={() => choisir(m.id)}>{m.libelle}</button>
            <input type="number" step="any" min={0} value={montants[m.id] ?? ""} placeholder="0"
              onChange={(e) => setMontants({ ...montants, [m.id]: Number(e.target.value) })} autoFocus={m.especes} onFocus={(e) => e.target.select()} />
            {m.necessiteReference && !!montants[m.id] && <input placeholder="Référence" value={refs[m.id] ?? ""} onChange={(e) => setRefs({ ...refs, [m.id]: e.target.value })} />}
          </div>
        ))}
      </div>
      {especes && (
        <div className="pos-billets">
          <span className="aide">Espèces reçues :</span>
          <button className="btn petit" onClick={() => setMontants({ ...montants, [especes.id]: r3(esp + reste) })}>Montant exact</button>
          {billets.map((b) => <button key={b} className="btn petit" onClick={() => setMontants({ ...montants, [especes.id]: b })}>{money(b, 0)}</button>)}
        </div>
      )}
      <div className="pos-rendu">{rendu > 0 ? <>Rendu <b>{money(rendu)}</b></> : erreur ? <span className="rouge">{erreur}</span> : <span className="aide">Compte juste</span>}</div>
      <div className="actions">
        <span style={{ flex: 1 }} />
        <button className="btn" onClick={onClose}>Retour</button>
        <button className="btn primaire" disabled={!!erreur || envoi} onClick={async () => {
          setEnvoi(true);
          await onValider(Object.entries(montants).filter(([, v]) => v > 0).map(([k, v]) => ({ modePaiementId: Number(k), montant: v, reference: refs[Number(k)] || null })));
          setEnvoi(false);
        }}>Valider le ticket</button>
      </div>
    </Modal>
  );
}

/** Liste des tickets : réimpression, annulation. */
export function TicketsPos() {
  const [f, setF] = useState({ du: today(), au: today(), q: "" });
  const { data, error, reload } = useLoad<any[]>(`/pos/tickets${qs(f)}`, [f.du, f.au, f.q]);
  const [err, setErr] = useState<string | null>(null);
  const valides = data?.filter((t) => t.statut === "Valide") ?? [];
  return (
    <>
      <PageHeader titre="Tickets de caisse">
        <Link className="btn primaire" to="/pos">Ouvrir le point de vente</Link>
        <Link className="btn" to="/pos/rapport">Rapport Z</Link>
      </PageHeader>
      <Erreur msg={error ?? err} />
      <div className="filtres">
        <label>Du <input type="date" value={f.du} onChange={(e) => setF({ ...f, du: e.target.value })} /></label>
        <label>Au <input type="date" value={f.au} onChange={(e) => setF({ ...f, au: e.target.value })} /></label>
        <input placeholder="N° de ticket ou client…" value={f.q} onChange={(e) => setF({ ...f, q: e.target.value })} />
        <span className="aide">{valides.length} ticket(s) · {money(valides.reduce((s, t) => s + t.totalTtc, 0))}</span>
      </div>
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Client</th><th>Caissier</th><th>Caisse</th><th>Paiement</th><th className="num">Total TTC</th><th></th></tr></thead>
        <tbody>
          {data?.map((t) => (
            <tr key={t.id} className={t.statut === "Annule" ? "inactif" : ""}>
              <td>{t.numero}</td><td>{new Date(t.dateHeure).toLocaleString(locale)}</td><td>{t.clientNom}</td><td>{t.utilisateur}</td><td>{t.caisse}</td>
              <td>{[...new Set(t.paiements)].join(", ")}</td><td className="num">{money(t.totalTtc)}</td>
              <td className="actions">
                <a className="btn petit" href={`/impression/ticket/${t.id}`} target="_blank">Reçu</a>
                {t.statut === "Annule" ? <Badge statut="Annule" libelle="Annulé" /> : <button className="btn lien d-modifier" onClick={async () => {
                  const motif = window.prompt(`Annuler le ticket ${t.numero} ? Le stock est remis en dépôt et l'encaissement retiré de la caisse. Motif :`);
                  if (motif === null) return;
                  if (await action(() => api.post(`/pos/tickets/${t.id}/annuler`, { motif }).then(() => true), setErr)) reload();
                }}>Annuler</button>}
              </td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={8} className="vide">Aucun ticket.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

/** Rapport journalier (Z). */
export function RapportPos() {
  const l = useListes();
  const [f, setF] = useState<any>({ date: today(), caisseId: null, utilisateur: "" });
  const { data, error } = useLoad<any>(`/pos/rapport${qs({ ...f, utilisateur: f.utilisateur || null })}`, [f.date, f.caisseId, f.utilisateur]);
  return (
    <>
      <PageHeader titre="Rapport journalier du point de vente (Z)">
        <a className="btn primaire" href={`/impression/rapport-pos${qs({ ...f, utilisateur: f.utilisateur || null })}`} target="_blank">Imprimer le Z</a>
      </PageHeader>
      <Erreur msg={error} />
      <div className="filtres">
        <input type="date" value={f.date} onChange={(e) => setF({ ...f, date: e.target.value })} />
        {l?.parametres.caisseActive && <select value={f.caisseId ?? ""} onChange={(e) => setF({ ...f, caisseId: e.target.value ? Number(e.target.value) : null })}><Options items={l?.caisses} vide="Toutes les caisses" /></select>}
        <input placeholder="Caissier (identifiant)" value={f.utilisateur} onChange={(e) => setF({ ...f, utilisateur: e.target.value })} />
      </div>
      {data && <>
        <div className="kpis">
          <div className="kpi"><span>Tickets</span><b>{data.nombre}</b></div>
          <div className="kpi"><span>Total TTC</span><b>{money(data.totalTtc)}</b></div>
          <div className="kpi"><span>Total HT</span><b>{money(data.totalHt)}</b></div>
          <div className="kpi"><span>TVA</span><b>{money(data.totalTva)}</b></div>
          <div className="kpi"><span>Remises</span><b>{money(data.totalRemise)}</b></div>
        </div>
        <div className="grille2">
          <div className="carte">
            <h2>Paiements</h2>
            <table className="table"><tbody>{data.paiements.map((x: any) => <tr key={x.mode}><td>{x.mode}</td><td className="num">{x.nombre}</td><td className="num">{money(x.montant)}</td></tr>)}</tbody></table>
            <h2 style={{ marginTop: 14 }}>TVA</h2>
            <table className="table"><thead><tr><th>Taux</th><th className="num">HT</th><th className="num">TVA</th><th className="num">TTC</th></tr></thead>
              <tbody>{data.tva.map((x: any) => <tr key={x.taux}><td>{x.taux} %</td><td className="num">{money(x.ht)}</td><td className="num">{money(x.tva)}</td><td className="num">{money(x.ttc)}</td></tr>)}</tbody></table>
            {data.annules.length > 0 && <Info>{data.annules.length} ticket(s) annulé(s) : {data.annules.map((x: any) => x.numero).join(", ")}</Info>}
          </div>
          <div className="carte">
            <h2>Articles vendus</h2>
            <table className="table"><tbody>{data.articles.map((x: any) => <tr key={x.code}><td>{x.code}</td><td>{x.designation}</td><td className="num">{qte(x.quantite)}</td><td className="num">{money(x.ttc)}</td></tr>)}</tbody></table>
          </div>
        </div>
        <p className="aide">Journée du {date(data.date)}{data.premier ? ` · tickets ${data.premier} à ${data.dernier}` : ""}.</p>
      </>}
    </>
  );
}
