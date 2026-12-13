import { useEffect, useMemo, useRef, useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import { TYPES_ID, date, money, qte, r3, today } from "../format";
import { locale } from "../i18n";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, action, useListes, useLoad, useLigneCiblee } from "../ui";
import TierPicker from "../components/TierPicker";
import PaveNumerique from "../components/PaveNumerique";
import { useAuth, usePeut } from "../App";
import type { CommandeRestaurant } from "./Restauration";
import "./restauration.css";

type Ligne = { cle: number; articleId: number; code: string; designation: string; quantite: number; prixUnitaireTtc: number; prixCatalogue: number;
  remisePct: number; tva: number; numerosSerie?: string; suivi: string; stock: number; stockable: boolean };

const totalLigne = (l: Ligne) => r3(r3(l.quantite * l.prixUnitaireTtc) * (1 - l.remisePct / 100));

/** Timbre du ticket selon le paramétrage (montant, total minimal hors timbre), sauf client exonéré ; le serveur fait foi. */
export function timbrePos(ctx: any, total: number, exonere: boolean) {
  const t = ctx?.timbre;
  return t?.actif && !exonere && t.montant > 0 && total > 0 && total >= (t.seuil || 0) ? r3(t.montant) : 0;
}

/** Impression du reçu dans un cadre caché (pas de fenêtre surgissante bloquée). */
function imprimerTicket(id: number) {
  const f = document.createElement("iframe");
  f.style.cssText = "position:fixed;right:0;bottom:0;width:0;height:0;border:0";
  f.src = `/impression/ticket/${id}?auto=1`;
  document.body.appendChild(f);
  setTimeout(() => f.remove(), 60000);
}

export default function PointDeVente() {
  const [sp] = useSearchParams();
  const commandeId = sp.get("commandeRestaurant");
  // Le parcours lié à une commande n'instancie jamais le panier libre ni son mode de modification.
  return commandeId !== null ? <EncaissementRestaurant key={commandeId} commandeId={commandeId} /> : <PointDeVenteLibre />;
}

/** Encaissement d'une commande figée : le serveur reprend ses lignes et effectue la transaction POS. */
function EncaissementRestaurant({ commandeId }: { commandeId: string }) {
  const { user } = useAuth(); const peut = usePeut(); const nav = useNavigate();
  const autorise = peut("restauration") && peut("restauration", "modifier") && peut("pos", "creer");
  const [ctx, setCtx] = useState<any>(null);
  const [commande, setCommande] = useState<CommandeRestaurant | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [chargement, setChargement] = useState(true);
  const [revision, setRevision] = useState(0);
  const [payer, setPayer] = useState(false);
  const [envoi, setEnvoi] = useState(false);
  const [fini, setFini] = useState<any>(null);
  const verrou = useRef(false);
  const id = Number(commandeId);
  const retour = Number.isInteger(id) && id > 0 ? `/restauration/commandes/${id}` : "/restauration/commandes";
  useEffect(() => {
    let actif = true;
    if (!autorise) { setChargement(false); return; }
    if (!Number.isInteger(id) || id <= 0) { setErr("Identifiant de commande invalide."); setChargement(false); return; }
    setChargement(true); setErr(null);
    Promise.all([api.get("/pos/contexte"), api.get<CommandeRestaurant>(`/restauration/commandes/${id}`)])
      .then(([contexte, detail]) => { if (actif) { setCtx(contexte); setCommande(detail); } })
      .catch((e) => { if (actif) setErr(e.message); })
      .finally(() => { if (actif) setChargement(false); });
    return () => { actif = false; };
  }, [id, autorise, revision]);
  const encaissable = !!commande && (commande.statut === "Prete" || commande.statut === "Servie") && !!ctx?.session && !chargement && !err;
  useEffect(() => {
    const touche = (e: KeyboardEvent) => { if (e.key === "F9" && encaissable && !payer && !envoi) { e.preventDefault(); setPayer(true); } };
    window.addEventListener("keydown", touche);
    return () => window.removeEventListener("keydown", touche);
  }, [encaissable, payer, envoi]);
  async function encaisser(paiements: any[]) {
    if (verrou.current || !commande) return;
    verrou.current = true; setEnvoi(true); setErr(null);
    try {
      const r = await api.post<any>(`/restauration/commandes/${commande.id}/encaisser`, { version: commande.version, paiements });
      setFini(r); setPayer(false);
      setCommande((c) => c ? { ...c, statut: "Encaissee", version: r.commandeVersion, ticketPosId: r.id, ticketNumero: r.numero } : c);
      api.get("/pos/session").then((session) => setCtx((c: any) => ({ ...c, session }))).catch(() => setErr("Ticket enregistré. Actualisez pour mettre à jour le résumé de la session."));
      if (ctx.ticketImpressionAuto && !r.dejaEncaissee) imprimerTicket(r.id);
    } finally { verrou.current = false; setEnvoi(false); }
  }
  if (!autorise) return <div className="pos-ecran"><div className="pos-vide"><Erreur msg="L’encaissement nécessite les droits de modification en restauration et de création au point de vente." /><Link className="btn" to={retour}>Retour à la commande</Link></div></div>;
  if (!ctx || !commande) return <div className="pos-ecran"><div className="pos-vide"><div role="alert"><Erreur msg={err} /></div>{chargement ? "Chargement de la commande…" : <><button className="btn" onClick={() => setRevision((r) => r + 1)}>Réessayer</button> <Link className="btn" to={retour}>Retour à la commande</Link></>}</div></div>;
  const dejaPayee = commande.statut === "Encaissee";
  return <div className="pos-ecran pos-resto-locked">
    <header className="pos-entete"><Link className="btn" to={retour}>← Commande</Link><b>Encaissement restauration</b><span className="aide">{ctx.depots.find((d: any) => d.id === commande.depotId)?.libelle ?? "—"}</span><span style={{ flex: 1 }} /><span className="aide">{user?.nom}</span><Link className="btn" to="/pos/tickets">Tickets</Link></header>
    <div className="pos-resto-banner"><span>Commande {commande.numero} · panier et prix confirmés</span><button className="btn petit" disabled={envoi || chargement || payer} onClick={() => setRevision((r) => r + 1)}>Actualiser la commande</button></div>
    <div className="pos-corps"><section className="pos-catalogue"><div role="alert"><Erreur msg={err} /></div><div className="pos-resto-summary"><h2>{commande.numero}</h2><p>Le paiement reprend les articles, les quantités et les prix de cette commande. Pour toute modification autorisée, retournez à sa fiche.</p>
      <dl className="resto-facts"><div><dt>Service</dt><dd>{commande.mode === "SurPlace" ? "Sur place" : commande.mode === "Traiteur" ? "Traiteur" : "À emporter"}</dd></div>{commande.tableCode && <div><dt>Table</dt><dd>{commande.salle} · {commande.tableCode}</dd></div>}<div><dt>Couverts</dt><dd>{commande.couverts}</dd></div><div><dt>Client</dt><dd>{commande.clientNom || "Client comptant"}</dd></div>{commande.dateEvenement && <div><dt>Événement</dt><dd>{new Date(commande.dateEvenement).toLocaleString(locale)}</dd></div>}{commande.lieuEvenement && <div><dt>Lieu</dt><dd>{commande.lieuEvenement}</dd></div>}<div><dt>Session de caisse</dt><dd>{ctx.session?.numero ?? "À ouvrir"}</dd></div></dl>
      {commande.notes && <p className="resto-note">{commande.notes}</p>}
      {dejaPayee ? <Info>Cette commande est déjà encaissée. Son reçu reste disponible.</Info> : commande.statut !== "Prete" && commande.statut !== "Servie" ? <Erreur msg="La commande doit être prête ou servie avant son encaissement." /> : <Info>Les paiements et le reçu sont enregistrés dans votre session POS.</Info>}
      <div className="actions"><Link className="btn" to={retour}>Retour à la commande</Link>{commande.ticketPosId && <button className="btn" onClick={() => imprimerTicket(commande.ticketPosId!)}>Imprimer le reçu</button>}</div>
    </div></section><aside className="pos-panier"><div className="pos-client"><strong>{commande.clientNom || "Client comptant"}</strong><span className="aide">Commande {commande.numero}</span></div><div className="pos-lignes">{commande.lignes.map((l) => <article key={l.id} className="pos-ligne"><div className="haut"><span className="des">{l.designation}</span><b>{money(l.montantTtc)}</b></div><div className="bas"><span>{qte(l.quantite)} × {money(l.prixUnitaireTtc)}</span><span>{l.poste}</span></div>{l.notes && <p className="resto-note">{l.notes}</p>}</article>)}</div><div className="pos-total">{timbrePos(ctx, commande.totalTtc, !!ctx?.clientExonereTimbre) > 0 && <div className="pos-timbre"><span>{ctx.timbre.libelle}</span><span>{money(timbrePos(ctx, commande.totalTtc, !!ctx?.clientExonereTimbre))}</span></div>}<div><span>Total TTC</span><b>{money(r3(commande.totalTtc + timbrePos(ctx, commande.totalTtc, !!ctx?.clientExonereTimbre)))}</b></div><span className="aide">HT {money(commande.totalHt)} · TVA {money(commande.totalTva)}</span><div className="actions"><button className="btn primaire pos-payer" disabled={!encaissable || payer || envoi} onClick={() => setPayer(true)}>{dejaPayee ? "Commande encaissée" : "Payer (F9)"}</button></div></div></aside></div>
    {payer && <Paiement ctx={ctx} total={r3(commande.totalTtc + timbrePos(ctx, commande.totalTtc, !!ctx?.clientExonereTimbre))} titre={`Encaisser ${commande.numero}`} libelle="Encaisser la commande" onClose={() => { if (!envoi) setPayer(false); }} onValider={encaisser} />}
    {!ctx.session && !dejaPayee && (commande.statut === "Prete" || commande.statut === "Servie") && <OuvertureSession ctx={ctx} onOuverte={(session) => setCtx((c: any) => ({ ...c, session }))} />}
    {fini && <Modal titre={`Ticket ${fini.numero}`} onClose={() => setFini(null)}><div className="pos-fini"><div>Total <b>{money(fini.totalTtc)}</b></div>{fini.montantRendu > 0 && <div className="rendu">Rendu <b>{money(fini.montantRendu)}</b></div>}</div>{fini.dejaEncaissee && <Info>Le paiement était déjà enregistré. Aucun nouveau ticket n’a été créé.</Info>}<div className="actions"><button className="btn" onClick={() => imprimerTicket(fini.id)}>Imprimer le reçu</button><button className="btn primaire" onClick={() => nav(retour)}>Retour à la commande</button></div></Modal>}
  </div>;
}

/** Écran de vente au comptoir : recherche / douchette, tuiles par famille, panier, paiement multiple, reçu. */
function PointDeVenteLibre() {
  const { user } = useAuth();
  const peut = usePeut();
  const nav = useNavigate();
  const [ctx, setCtx] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [q, setQ] = useState("");
  const [famille, setFamille] = useState<number | null>(null);
  const [articles, setArticles] = useState<any[]>([]);
  const [lignes, setLignes] = useState<Ligne[]>([]);
  const [client, setClient] = useState<any>(null);
  const [sp, setSp] = useSearchParams();
  const [remiseGlobale, setRemiseGlobale] = useState(0);
  const [selection, setSelection] = useState<number[]>([]);
  const [modifie, setModifie] = useState<any>(null);
  const [cloture, setCloture] = useState(false);
  const [depotId, setDepotId] = useState<number | null>(null);
  const [payer, setPayer] = useState(false);
  const [factureFini, setFactureFini] = useState<any>(null);
  const [fini, setFini] = useState<any>(null);
  const [reglerModif, setReglerModif] = useState(false);
  const [saisieRemise, setSaisieRemise] = useState<null | "selection" | "globale">(null);
  const [pave, setPave] = useState(() => { try { return localStorage.getItem("erp.pos.pave") !== "0"; } catch { return true; } });
  const recherche = useRef<HTMLInputElement>(null);
  const cle = useRef(1);

  useEffect(() => {
    api.get("/pos/contexte").then((c) => {
      setCtx(c);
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
      if (e.key === "F9" && lignes.length && !payer && !sp.get("modifier")) { e.preventDefault(); setPayer(true); }
    };
    window.addEventListener("keydown", touche);
    return () => window.removeEventListener("keydown", touche);
  }, [lignes.length, payer, sp]);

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
  const avantRemise = r3(lignes.reduce((s, l) => s + totalLigne(l), 0));
  const montantRemiseGlobale = r3(avantRemise * remiseGlobale / 100);
  const sousTotal = r3(avantRemise - montantRemiseGlobale);
  const timbre = timbrePos(ctx, sousTotal, client ? !!client.exonereTimbre : !!ctx?.clientExonereTimbre);
  const total = r3(sousTotal + timbre);

  // Modification d'un ticket (privilège « modification ») : ses lignes reviennent dans le panier
  useEffect(() => {
    const id = sp.get("modifier");
    if (!id || !ctx) return;
    api.get(`/pos/tickets/${id}`).then((t) => {
      setModifie(t);
      setRemiseGlobale(t.remiseGlobalePct ?? 0);
      setClient(t.tierId ? { id: t.tierId, code: "", raisonSociale: t.clientNom } : null);
      setLignes(t.lignes.map((l: any) => ({ cle: cle.current++, articleId: l.articleId, code: l.code, designation: l.designation, quantite: l.quantite,
        prixUnitaireTtc: l.prixUnitaireTtc, prixCatalogue: l.prixUnitaireTtc, remisePct: l.remisePct, tva: l.tauxTva, numerosSerie: l.numerosSerie ?? undefined,
        suivi: l.numerosSerie ? "Serie" : "Aucun", stock: 0, stockable: false })));
    }).catch((e) => setErr(e.message));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [sp, ctx]);
  const finModification = () => { setModifie(null); setSp({}); };
  // Différence de la modification : + complément à encaisser, − à rendre
  const difference = modifie ? r3(total - modifie.totalTtc) : 0;
  function validerModification() {
    if (modifie.sessionCourante && difference > 0.0005) setPayer(true);
    else setReglerModif(true);
  }
  async function envoyerModification(paiements: any[] | null, caisseId: number | null, motif: string | null) {
    const r = await action(() => api.post<any>(`/pos/tickets/${modifie.id}/modifier`, {
      tierId: client?.id ?? null, notes: null, remiseGlobalePct: remiseGlobale, paiements, caisseId, motif,
      lignes: lignes.map((l) => ({ articleId: l.articleId, quantite: l.quantite, prixUnitaireTtc: l.prixUnitaireTtc, remisePct: l.remisePct, numerosSerie: l.numerosSerie ?? null })),
    }), setErr);
    setPayer(false); setReglerModif(false);
    if (!r) return;
    const paye = (paiements ?? []).reduce((s, p) => s + p.montant, 0);
    setFini({ id: r.id, numero: r.numero, totalTtc: r.totalTtc, montantRendu: r.difference < 0 ? -r.difference : r3(Math.max(0, paye - r.difference)), modif: r });
    setLignes([]); setClient(null); setQ(""); setRemiseGlobale(0); setSelection([]);
    finModification();
    api.get("/pos/session").then((s) => setCtx((c: any) => ({ ...c, session: s }))).catch(() => undefined);
    if (ctx.ticketImpressionAuto) imprimerTicket(r.id);
  }

  function remiseSelection(v: string) {
    const pct = Math.max(0, Math.min(ctx.remiseMaxLigne, parseFloat(v.replace(",", ".")) || 0));
    setLignes((ls) => ls.map((l) => (selection.includes(l.cle) ? { ...l, remisePct: pct } : l)));
    setSelection([]);
  }
  function remiseTicket(v: string) {
    const t = v.trim().replace(",", ".");
    let pct = t.endsWith("%") ? Number(t.slice(0, -1)) : avantRemise > 0 ? (Number(t) / avantRemise) * 100 : 0;
    pct = Math.round(Math.max(0, Math.min(ctx.remiseMaxLigne, pct || 0)) * 10000) / 10000;
    setRemiseGlobale(pct);
  }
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
        {ctx.session && <span className="pos-session" title={`Ouverte le ${new Date(ctx.session.ouverture).toLocaleString(locale)} · fond ${money(ctx.session.fondInitial)}`}>
          Session {ctx.session.numero} · {ctx.session.nbTickets} ticket(s) · {money(ctx.session.total)}
          {ctx.session.modes?.filter((m: any) => m.montant).map((m: any) => <small key={m.mode} className="pos-chip">{m.mode} {money(m.montant)}{!m.especes && m.nombre ? ` (${m.nombre})` : ""}</small>)}
          <button className="btn petit" onClick={() => setCloture(true)}>Clôturer</button>
        </span>}
        <span style={{ flex: 1 }} />
        <span className="aide">{user?.nom}</span>
        {ctx.posPaveNumerique && <button className={`btn${pave ? " actif" : ""}`} title="Afficher ou masquer le pavé numérique" onClick={() => {
          setPave(!pave); try { localStorage.setItem("erp.pos.pave", pave ? "0" : "1"); } catch { /* stockage indisponible */ }
        }}>Pavé</button>}
        <Link className="btn" to="/pos/tickets">Tickets</Link>
        <Link className="btn" to="/pos/sessions">Sessions</Link>
      </header>
      {modifie && <div className="pos-bandeau">Modification du ticket <b>{modifie.numero}</b> (total initial {money(modifie.totalTtc)}) :
        {difference > 0.0005 ? <> complément à encaisser <b>{money(difference)}</b></> : difference < -0.0005 ? <> à rendre au client <b>{money(-difference)}</b></> : " sans différence"}
        {modifie.sessionCourante ? " — dans votre session." : " — session clôturée : réglé par une caisse ouverte."} Le ticket garde son numéro.
        <button className="btn petit" onClick={() => { finModification(); setLignes([]); setRemiseGlobale(0); setClient(null); }}>Abandonner</button></div>}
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
              <div key={l.cle} className={`pos-ligne${selection.includes(l.cle) ? " choisie" : ""}`}>
                <div className="haut">
                  {ctx.posRemise && <input type="checkbox" title="Sélectionner (remise sur la sélection)" checked={selection.includes(l.cle)}
                    onChange={(e) => setSelection(e.target.checked ? [...selection, l.cle] : selection.filter((x) => x !== l.cle))} />}
                  <span className="des">{l.designation}{l.numerosSerie && <small> [{l.numerosSerie}]</small>}</span>
                  <b>{money(totalLigne(l))}</b>
                </div>
                <div className="bas">
                  <div className="qte">
                    <button disabled={l.suivi === "Serie"} onClick={() => l.quantite > 1 ? maj(l.cle, { quantite: l.quantite - 1 }) : setLignes(lignes.filter((x) => x.cle !== l.cle))}>−</button>
                    <input type="number" step="any" data-pave={`Quantité · ${l.designation}`} value={l.quantite} disabled={l.suivi === "Serie"} onChange={(e) => maj(l.cle, { quantite: Math.max(0, Number(e.target.value)) })} />
                    <button disabled={l.suivi === "Serie"} onClick={() => maj(l.cle, { quantite: l.quantite + 1 })}>+</button>
                  </div>
                  <span>×</span>
                  {ctx.posModifierPrix
                    ? <input type="number" step="any" className="pu" data-pave={`Prix TTC · ${l.designation}`} value={l.prixUnitaireTtc} onChange={(e) => maj(l.cle, { prixUnitaireTtc: Number(e.target.value) })} />
                    : <span className="pu">{money(l.prixUnitaireTtc)}</span>}
                  {ctx.posRemise && <label className="rem">−<input type="number" step="any" min={0} max={ctx.remiseMaxLigne} data-pave={`Remise % · ${l.designation}`} value={l.remisePct}
                    onChange={(e) => maj(l.cle, { remisePct: Math.max(0, Math.min(ctx.remiseMaxLigne, Number(e.target.value))) })} />%</label>}
                  <button className="btn lien" title="Retirer" onClick={() => setLignes(lignes.filter((x) => x.cle !== l.cle))}>✕</button>
                </div>
                {l.stockable && l.quantite > l.stock && <small className="rouge">Stock disponible : {qte(l.stock)}</small>}
              </div>
            ))}
            {lignes.length === 0 && <div className="pos-vide">Scannez ou touchez un article.</div>}
          </div>
          {ctx.posPaveNumerique && pave && !payer && !saisieRemise && <div className="pos-pave"><PaveNumerique compact /></div>}
          <div className="pos-total">
            {ctx.posRemise && lignes.length > 0 && <div className="pos-remises">
              <button className="btn petit" disabled={!selection.length} onClick={() => setSaisieRemise("selection")}>Remise sur la sélection ({selection.length})</button>
              <button className="btn petit" onClick={() => setSaisieRemise("globale")}>Remise globale{remiseGlobale ? ` : ${remiseGlobale} %` : ""}</button>
              {remiseGlobale > 0 && <button className="btn lien" onClick={() => setRemiseGlobale(0)}>✕</button>}
            </div>}
            {remiseGlobale > 0 && <div className="pos-sous"><span>Sous-total {money(avantRemise)} · remise globale {remiseGlobale} %</span><span>−{money(montantRemiseGlobale)}</span></div>}
            {timbre > 0 && <div className="pos-timbre"><span>{ctx.timbre.libelle}</span><span>{money(timbre)}</span></div>}
            <div><span>{qte(nbArticles)} article(s)</span><b>{money(total)}</b></div>
            <div className="actions">
              <button className="btn" disabled={!lignes.length} onClick={() => { if (confirm("Vider le ticket ?")) { setLignes([]); setRemiseGlobale(0); setSelection([]); } }}>Vider</button>
              {modifie
                ? <button className="btn primaire pos-payer" disabled={!lignes.length} onClick={validerModification}>Valider la modification</button>
                : <button className="btn primaire pos-payer" disabled={!lignes.length} onClick={() => setPayer(true)}>Payer (F9)</button>}
            </div>
          </div>
        </aside>
      </div>
      {payer && modifie && <Paiement ctx={ctx} total={difference} titre={`Complément du ticket ${modifie.numero}`} libelle="Valider la modification"
        onClose={() => setPayer(false)} onValider={(paiements) => envoyerModification(paiements, null, null)} />}
      {saisieRemise && <SaisieRemise ctx={ctx} globale={saisieRemise === "globale"} nb={selection.length} avantRemise={avantRemise}
        initiale={saisieRemise === "globale" && remiseGlobale ? String(remiseGlobale) : ""}
        onClose={() => setSaisieRemise(null)} onValider={(v) => { if (saisieRemise === "globale") remiseTicket(v); else remiseSelection(v); setSaisieRemise(null); }} />}
      {reglerModif && modifie && <ReglementModification ctx={ctx} ticket={modifie} difference={difference} onClose={() => setReglerModif(false)}
        onValider={(caisseId, motif) => envoyerModification(null, caisseId, motif)} />}
      {payer && !modifie && <Paiement ctx={ctx} total={total} onClose={() => setPayer(false)} onValider={async (paiements) => {
        const r = await action(() => api.post("/pos/tickets", {
          tierId: client?.id ?? null, caisseId: null, depotId, notes: null, remiseGlobalePct: remiseGlobale, remplaceTicketId: modifie?.id ?? null,
          lignes: lignes.map((l) => ({ articleId: l.articleId, quantite: l.quantite, prixUnitaireTtc: l.prixUnitaireTtc, remisePct: l.remisePct, numerosSerie: l.numerosSerie ?? null })),
          paiements,
        }), setErr);
        setPayer(false);
        if (r) {
          setFini({ ...r, tierId: client?.id ?? null, clientNom: client?.raisonSociale ?? null }); setLignes([]); setClient(null); setQ(""); setRemiseGlobale(0); setSelection([]);
          if (modifie) finModification();
          api.get("/pos/session").then((s) => setCtx((c: any) => ({ ...c, session: s })));
          if (ctx.ticketImpressionAuto) imprimerTicket(r.id);
          api.get(`/pos/articles${qs({ familleId: famille, depotId, taille: 60 })}`).then(setArticles);
        }
      }} />}
      {!ctx.session && !sp.get("modifier") && <OuvertureSession ctx={ctx} onOuverte={(s) => setCtx({ ...ctx, session: s })} />}
      {cloture && ctx.session && <ClotureSessionModal session={ctx.session} onClose={() => setCloture(false)} onCloturee={() => { setCloture(false); setCtx({ ...ctx, session: null }); }} />}
      {factureFini && <FactureTicketModal ticket={{ id: factureFini.id, numero: factureFini.numero, totalTtc: factureFini.totalTtc, tierId: factureFini.tierId, clientNom: factureFini.clientNom }}
        onClose={() => { setFactureFini(null); setFini(null); recherche.current?.focus(); }} />}
      {fini && !factureFini && (
        <Modal titre={`Ticket ${fini.numero}`} onClose={() => { setFini(null); recherche.current?.focus(); }}>
          <div className="pos-fini">
            <div>Total <b>{money(fini.totalTtc)}</b></div>
            {fini.modif && <div>Ticket modifié : {fini.modif.reglement}</div>}
            {fini.montantRendu > 0 && <div className="rendu">{fini.modif && !modifieSession(fini) ? "Remboursé" : "Rendu"} <b>{money(fini.montantRendu)}</b></div>}
          </div>
          <div className="actions">
            <button className="btn" onClick={() => imprimerTicket(fini.id)}>Imprimer le reçu</button>
            {!fini.modif && peut("factures", "creer") && <button className="btn" onClick={() => setFactureFini(fini)}>Facture</button>}
            <span style={{ flex: 1 }} />
            <button className="btn primaire" autoFocus onClick={() => { setFini(null); recherche.current?.focus(); }}>Nouveau ticket</button>
          </div>
        </Modal>
      )}
    </div>
  );
}

/** Ouverture de la session de caisse du caissier (obligatoire pour vendre) : fond de caisse, prélevé ou non sur une caisse. */
function OuvertureSession({ ctx, onOuverte }: { ctx: any; onOuverte: (s: any) => void }) {
  const nav = useNavigate();
  const [fond, setFond] = useState(0);
  const [caisseFondId, setCaisseFondId] = useState<number | null>(ctx.caisseDefaut ?? null);
  const [err, setErr] = useState<string | null>(null);
  const [envoi, setEnvoi] = useState(false);
  const verrouOuverture = useRef(false);
  return (
    <Modal titre="Ouvrir ma session de caisse" onClose={() => { if (!verrouOuverture.current) nav("/"); }}>
      <Erreur msg={err} />
      <p className="aide">La session est personnelle : vos ventes y sont rattachées jusqu'à sa clôture, où vous comptez chaque mode de paiement puis la remettez à une caisse.</p>
      <div className="form-grille">
        <Field label="Fond de caisse (espèces)"><input type="number" step="any" min={0} data-pave="Fond de caisse" value={fond} disabled={envoi} autoFocus onChange={(e) => setFond(Number(e.target.value))} /></Field>
        {ctx.caisseActive && fond > 0 && <Field label="Prélevé sur la caisse" aide="Vide = fond apporté hors caisse">
          <select disabled={envoi} value={caisseFondId ?? ""} onChange={(e) => setCaisseFondId(e.target.value ? Number(e.target.value) : null)}><Options items={ctx.caisses} vide="(aucune)" /></select></Field>}
      </div>
      {ctx.posPaveNumerique && <div style={{ maxWidth: 320, marginTop: 10 }}><PaveNumerique compact /></div>}
      <div className="actions" style={{ marginTop: 14 }}>
        <span style={{ flex: 1 }} />
        <button className="btn" disabled={envoi} onClick={() => nav("/")}>Retour</button>
        <button className="btn primaire" disabled={envoi} onClick={async () => {
          if (verrouOuverture.current) return;
          verrouOuverture.current = true; setEnvoi(true);
          try {
            const s = await action(() => api.post("/pos/session/ouvrir", { fondInitial: fond, caisseFondId: fond > 0 ? caisseFondId : null }), setErr);
            if (s) onOuverte(s);
          } finally { verrouOuverture.current = false; setEnvoi(false); }
        }}>Ouvrir la session</button>
      </div>
    </Modal>
  );
}

/** Clôture : comptage par mode de paiement, écarts, puis remise à une caisse au choix. */
export function ClotureSessionModal({ session, onClose, onCloturee }: { session: any; onClose: () => void; onCloturee: () => void }) {
  const { data: attendus } = useLoad<any[]>(`/pos/sessions/${session.id}/attendus`, [session.id]);
  const { data: caissesDest } = useLoad<any[]>("/pos/caisses-destination");
  const [comptes, setComptes] = useState<Record<number, number>>({});
  const [notes, setNotes] = useState("");
  const [etape, setEtape] = useState<"comptage" | "remise">("comptage");
  const [caisseId, setCaisseId] = useState<number | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const totalEcart = (attendus ?? []).reduce((s, a) => s + ((comptes[a.modePaiementId] ?? 0) - a.theorique), 0);
  return (
    <Modal titre={`Clôture de la session ${session.numero}`} onClose={onClose} large>
      <Erreur msg={err} />
      {etape === "comptage" ? <>
        <p className="aide">Comptez le contenu de votre tiroir pour chaque mode de paiement (espèces avec le fond de {money(session.fondInitial)}).</p>
        <table className="table edit">
          <thead><tr><th>Mode de paiement</th><th className="num">Opérations</th><th className="num">Attendu</th><th style={{ width: 150 }}>Compté</th><th className="num">Écart</th></tr></thead>
          <tbody>
            {attendus?.map((a) => {
              const c = comptes[a.modePaiementId] ?? 0;
              return (
                <tr key={a.modePaiementId}>
                  <td>{a.mode}</td><td className="num">{a.nombre}</td><td className="num">{money(a.theorique)}</td>
                  <td><input type="number" step="any" value={comptes[a.modePaiementId] ?? ""} placeholder="0" onChange={(e) => setComptes({ ...comptes, [a.modePaiementId]: Number(e.target.value) })} /></td>
                  <td className={`num ${Math.abs(c - a.theorique) > 0.0005 ? "rouge" : ""}`}>{money(r3(c - a.theorique))}</td>
                </tr>
              );
            })}
          </tbody>
          <tfoot><tr><td colSpan={4}>Écart total</td><td className={`num ${Math.abs(totalEcart) > 0.0005 ? "rouge" : ""}`}>{money(r3(totalEcart))}</td></tr></tfoot>
        </table>
        <PiecesSession sessionId={session.id} />
        <Field label="Notes" large><input value={notes} onChange={(e) => setNotes(e.target.value)} /></Field>
        <div className="actions" style={{ marginTop: 12 }}>
          <span style={{ flex: 1 }} />
          <button className="btn" onClick={onClose}>Continuer à vendre</button>
          <button className="btn primaire" onClick={async () => {
            const ok = await action(() => api.post(`/pos/sessions/${session.id}/cloturer`, {
              comptes: Object.entries(comptes).map(([k, v]) => ({ modePaiementId: Number(k), montant: v })), notes }), setErr,
              Math.abs(totalEcart) > 0.0005 ? `Clôturer avec un écart de ${money(r3(totalEcart))} ?` : "Clôturer la session ? Vous ne pourrez plus vendre ni annuler ses tickets.");
            if (ok) { window.open(`/impression/rapport-pos?sessionId=${session.id}`, "_blank"); setEtape("remise"); }
          }}>Clôturer la session</button>
        </div>
      </> : <>
        <div className="alerte info">Session clôturée. Remettez-la à une caisse : son titulaire la réceptionnera en confirmant les montants.</div>
        <Field label="Caisse destinataire">
          <select value={caisseId ?? ""} onChange={(e) => setCaisseId(Number(e.target.value) || null)}>
            <Options items={caissesDest ?? undefined} label={(c: any) => `${c.code} — ${c.libelle}${c.responsable ? ` (${c.responsable})` : ""}`} vide="Choisir…" />
          </select>
        </Field>
        <div className="actions" style={{ marginTop: 12 }}>
          <span style={{ flex: 1 }} />
          <button className="btn" onClick={onCloturee}>Plus tard (Sessions)</button>
          <button className="btn primaire" disabled={!caisseId} onClick={async () => {
            if (await action(() => api.post(`/pos/sessions/${session.id}/remettre`, { caisseId }), setErr)) onCloturee();
          }}>Remettre la session</button>
        </div>
      </>}
    </Modal>
  );
}

/** Chèques et talons de paiement (cartes, tickets…) de la session : à joindre à la remise, pointés à la réception. */
function PiecesSession({ sessionId, pointage, onPointage, comptesBanque, comptes, onComptes }: {
  sessionId: number; pointage?: Record<number, boolean>; onPointage?: (p: Record<number, boolean>) => void;
  /** Réception : compte bancaire crédité de chaque paiement par carte, modifiable */
  comptesBanque?: any[]; comptes?: Record<number, number | null>; onComptes?: (c: Record<number, number | null>) => void;
}) {
  const { data } = useLoad<any[]>(`/pos/sessions/${sessionId}/pieces`, [sessionId]);
  const avecCompte = !!data?.some((x) => x.carte);
  if (!data?.length) return null;
  const parMode = [...new Set(data.map((x) => x.mode))];
  return (
    <div style={{ marginTop: 10 }}>
      <h3>Chèques et talons à transmettre ({data.length})</h3>
      <table className="table compacte">
        <thead><tr>{pointage && <th>Reçu</th>}<th>Mode</th><th>Ticket</th><th>N° (chèque / autorisation)</th><th>Banque</th><th>Tireur</th><th>Échéance</th>{avecCompte && <th>Compte bancaire crédité</th>}<th className="num">Montant</th></tr></thead>
        <tbody>
          {data.map((x) => (
            <tr key={x.id} className={pointage && !pointage[x.id] ? "inactif" : ""}>
              {pointage && <td><input type="checkbox" checked={!!pointage[x.id]} onChange={(e) => onPointage?.({ ...pointage, [x.id]: e.target.checked })} /></td>}
              <td>{x.mode}</td><td>{x.ticket}</td><td>{x.reference}</td><td>{x.banque}</td><td>{x.tireur}</td><td>{x.dateEcheance ? date(x.dateEcheance) : ""}</td>
              {avecCompte && <td>{!x.carte ? "" : comptes && onComptes && comptesBanque?.length
                ? <select value={comptes[x.id] ?? ""} onChange={(e) => onComptes({ ...comptes, [x.id]: Number(e.target.value) || null })}
                    className={pointage?.[x.id] && !comptes[x.id] ? "invalide" : ""}>
                    <option value="">Choisir… *</option>
                    {comptesBanque.map((c) => <option key={c.id} value={c.id}>{c.code} — {c.libelle}</option>)}
                  </select>
                : x.compteBanque ?? <small className="aide">—</small>}</td>}
              <td className="num">{money(x.montant)}</td>
            </tr>
          ))}
        </tbody>
        <tfoot>{parMode.map((m) => {
          const l = data.filter((x) => x.mode === m);
          return <tr key={m}><td colSpan={(pointage ? 7 : 6) + (avecCompte ? 1 : 0)}>Total {m} ({l.length})</td><td className="num">{money(l.reduce((s, x) => s + x.montant, 0))}</td></tr>;
        })}</tfoot>
      </table>
    </div>
  );
}

/** Paiement : un ou plusieurs modes, monnaie rendue sur les espèces. */
const modifieSession = (f: any) => !/caisse/i.test(f.modif?.reglement ?? "");

/** Règlement d'une modification sans paiement à saisir : rendu dans la session, ou caisse ouverte si la session est clôturée. */
function ReglementModification({ ctx, ticket, difference, onClose, onValider }: {
  ctx: any; ticket: any; difference: number; onClose: () => void; onValider: (caisseId: number | null, motif: string | null) => Promise<void>;
}) {
  const [caisseId, setCaisseId] = useState<number | null>(ctx.caisseDefaut ?? null);
  const [motif, setMotif] = useState("");
  const [envoi, setEnvoi] = useState(false);
  const horsSession = !ticket.sessionCourante;
  const sansCaisse = horsSession && Math.abs(difference) > 0.0005 && !ctx.caisseActive;
  return (
    <Modal titre={`Modification du ticket ${ticket.numero}`} onClose={onClose}>
      <div className="kpis petit">
        <div className="kpi"><span>Total initial</span><b>{money(ticket.totalTtc)}</b></div>
        <div className="kpi"><span>Nouveau total</span><b>{money(ticket.totalTtc + difference)}</b></div>
        <div className="kpi"><span>{difference > 0 ? "Complément à encaisser" : difference < 0 ? "À rendre au client" : "Différence"}</span><b>{money(Math.abs(difference))}</b></div>
      </div>
      {!horsSession && <p>{difference < -0.0005 ? <>Rendez <b>{money(-difference)}</b> en espèces : ils sortent de votre session de caisse.</> : "Aucune somme à régler."}</p>}
      {horsSession && <>
        <p className="aide">La session de caisse de ce ticket ({ticket.session ?? "—"}) est clôturée : la différence est réglée en espèces par une caisse ouverte, pas par le point de vente.</p>
        {sansCaisse ? <Erreur msg="Le module Caisse est désactivé : la différence d'un ticket de session clôturée ne peut pas être réglée." /> : Math.abs(difference) > 0.0005 && (
          <Field label={difference > 0 ? "Caisse qui encaisse le complément *" : "Caisse qui rembourse *"}>
            <select value={caisseId ?? ""} onChange={(e) => setCaisseId(e.target.value ? Number(e.target.value) : null)}><Options items={ctx.caisses ?? []} vide="Choisir…" /></select>
          </Field>)}
      </>}
      <Field label="Motif de la modification"><input value={motif} onChange={(e) => setMotif(e.target.value)} placeholder="Article échangé, erreur de saisie…" /></Field>
      <div className="actions" style={{ marginTop: 14 }}>
        <span style={{ flex: 1 }} />
        <button className="btn" onClick={onClose}>Retour</button>
        <button className="btn primaire" disabled={envoi || sansCaisse || (horsSession && Math.abs(difference) > 0.0005 && !caisseId)} onClick={async () => {
          setEnvoi(true); await onValider(horsSession ? caisseId : null, motif || null); setEnvoi(false);
        }}>Valider la modification</button>
      </div>
    </Modal>
  );
}

function Paiement({ ctx, total, onClose, onValider, titre, libelle }: { ctx: any; total: number; onClose: () => void; onValider: (p: any[]) => Promise<void>; titre?: string; libelle?: string }) {
  const especes = ctx.modes.find((m: any) => m.especes);
  const [montants, setMontants] = useState<Record<number, number>>(() => (especes ? { [especes.id]: total } : ctx.modes[0] ? { [ctx.modes[0].id]: total } : {}));
  const [refs, setRefs] = useState<Record<number, string>>({});
  const [banques, setBanques] = useState<Record<number, number | null>>({});
  const [tireurs, setTireurs] = useState<Record<number, string>>({});
  const [echeances, setEcheances] = useState<Record<number, string>>({});
  // Carte : compte bancaire crédité (dernier choisi sur ce poste, ou le seul compte déclaré)
  const comptesBanque: any[] = ctx.comptesBanque ?? [];
  const [comptes, setComptes] = useState<Record<number, number | null>>(() => {
    let memo: number | null = null;
    try { memo = Number(localStorage.getItem("erp.pos.compteCarte")) || null; } catch { /* stockage indisponible */ }
    const def = comptesBanque.some((c) => c.id === memo) ? memo : comptesBanque.length === 1 ? comptesBanque[0].id : null;
    return Object.fromEntries(ctx.modes.filter((m: any) => m.carte).map((m: any) => [m.id, def]));
  });
  // Chèque : banque + n° ; carte : n° d'autorisation ; mode à référence : référence
  const manque = ctx.modes.find((m: any) => (montants[m.id] ?? 0) > 0 && (
    (m.cheque && (!refs[m.id] || !banques[m.id])) || ((m.carte || m.necessiteReference) && !refs[m.id]) || (m.carte && comptesBanque.length > 0 && !comptes[m.id])));
  const [envoi, setEnvoi] = useState(false);
  const verrouPaiement = useRef(false);
  const [erreurValidation, setErreurValidation] = useState<string | null>(null);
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
    <Modal titre={titre ?? "Paiement"} onClose={() => { if (!verrouPaiement.current) onClose(); }}>
      <fieldset disabled={envoi} style={{ border: 0, padding: 0, margin: 0, minWidth: 0 }}>
      <div role="alert"><Erreur msg={erreurValidation} /></div>
      <div className="pos-a-payer">À payer <b>{money(total)}</b></div>
      <div className="pos-modes">
        {ctx.modes.map((m: any) => (
          <div key={m.id} className={`pos-mode${montants[m.id] ? " actif" : ""}`}>
            <button className="btn" onClick={() => choisir(m.id)}>{m.libelle}</button>
            <input type="number" step="any" min={0} data-pave={m.libelle} value={montants[m.id] ?? ""} placeholder="0"
              onChange={(e) => setMontants({ ...montants, [m.id]: Number(e.target.value) })} autoFocus={m.especes} onFocus={(e) => e.target.select()} />
            {!!montants[m.id] && m.cheque && <div className="pos-detail">
              <select value={banques[m.id] ?? ""} onChange={(e) => setBanques({ ...banques, [m.id]: Number(e.target.value) || null })}>
                <Options items={ctx.banques} label="nom" vide="Banque *" /></select>
              <input placeholder="N° de chèque *" value={refs[m.id] ?? ""} onChange={(e) => setRefs({ ...refs, [m.id]: e.target.value })} />
              <input placeholder="Tireur (si différent du client)" value={tireurs[m.id] ?? ""} onChange={(e) => setTireurs({ ...tireurs, [m.id]: e.target.value })} />
              <input type="date" title="Échéance (chèque différé)" value={echeances[m.id] ?? ""} onChange={(e) => setEcheances({ ...echeances, [m.id]: e.target.value })} />
            </div>}
            {!!montants[m.id] && m.carte && <div className="pos-detail">
              <input placeholder="N° d'autorisation *" value={refs[m.id] ?? ""} onChange={(e) => setRefs({ ...refs, [m.id]: e.target.value })} />
              {comptesBanque.length > 0 && <select title="Compte bancaire crédité" value={comptes[m.id] ?? ""} onChange={(e) => {
                const v = Number(e.target.value) || null;
                setComptes({ ...comptes, [m.id]: v });
                try { if (v) localStorage.setItem("erp.pos.compteCarte", String(v)); } catch { /* stockage indisponible */ }
              }}>
                <option value="">Compte bancaire crédité *</option>
                {comptesBanque.map((c) => <option key={c.id} value={c.id}>{c.code} — {c.libelle}</option>)}
              </select>}
            </div>}
            {!!montants[m.id] && !m.cheque && !m.carte && !m.especes && <input placeholder={m.necessiteReference ? "Référence *" : "Référence / n° du ticket ou bon"}
              value={refs[m.id] ?? ""} onChange={(e) => setRefs({ ...refs, [m.id]: e.target.value })} />}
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
      {ctx.posPaveNumerique && <PaveNumerique compact />}
      <div className="pos-rendu">{rendu > 0 ? <>Rendu <b>{money(rendu)}</b></> : erreur ? <span className="rouge">{erreur}</span> : <span className="aide">Compte juste</span>}</div>
      <div className="actions">
        <span style={{ flex: 1 }} />
        <button className="btn" onClick={onClose}>Retour</button>
        {manque && <span className="rouge">{manque.cheque ? "Chèque : banque et n° obligatoires" : manque.carte ? (!refs[manque.id] ? "Carte : n° d'autorisation obligatoire" : "Carte : choisissez le compte bancaire crédité") : `${manque.libelle} : référence obligatoire`}</span>}
        <button className="btn primaire" disabled={!!erreur || !!manque || envoi} onClick={async () => {
          if (verrouPaiement.current) return;
          verrouPaiement.current = true; setEnvoi(true); setErreurValidation(null);
          try {
            await onValider(Object.entries(montants).filter(([, v]) => v > 0).map(([k, v]) => {
              const id = Number(k);
              return { modePaiementId: id, montant: v, reference: refs[id] || null, banqueId: banques[id] ?? null, tireur: tireurs[id] || null, dateEcheance: echeances[id] || null,
                compteBanqueId: comptes[id] ?? null };
            }));
          } catch (e) { setErreurValidation(e instanceof Error ? e.message : "Le paiement a échoué. Réessayez."); }
          finally { verrouPaiement.current = false; setEnvoi(false); }
        }}>{libelle ?? "Valider le ticket"}</button>
      </div>
      </fieldset>
    </Modal>
  );
}

/**
 * Facture d'un ticket de caisse à la demande du client : client existant (recherche) ou créé ici.
 * La facture est validée et réglée d'office par le ticket (pas de nouvel encaissement, pas de sortie de stock).
 */
export function FactureTicketModal({ ticket, onClose, onFacture }: {
  ticket: { id: number; numero: string; totalTtc: number; tierId?: number | null; clientNom?: string };
  onClose: () => void; onFacture?: (f: any) => void;
}) {
  const peut = usePeut();
  const [mode, setMode] = useState<"existant" | "nouveau">("existant");
  // client choisi à la vente : proposé d'office
  const [tier, setTier] = useState<{ id: number; label: string } | null>(ticket.tierId && ticket.clientNom ? { id: ticket.tierId, label: ticket.clientNom } : null);
  const [c, setC] = useState<any>({ raisonSociale: "", prenom: "", typeIdentifiant: "MatriculeFiscal", matriculeFiscal: "", identifiant: "", adresse: "", ville: "", telephone: "", email: "" });
  const [err, setErr] = useState<string | null>(null);
  const [encours, setEncours] = useState(false);
  const [facture, setFacture] = useState<any>(null);
  const champ = (k: string) => ({ value: c[k] ?? "", onChange: (e: any) => setC({ ...c, [k]: e.target.value }) });

  async function valider() {
    setErr(null);
    if (mode === "existant" && !tier) { setErr("Choisissez le client, ou créez-le."); return; }
    if (mode === "nouveau" && !c.raisonSociale.trim()) { setErr("Le nom ou la raison sociale du client est obligatoire."); return; }
    setEncours(true);
    try {
      const nouveau = mode === "nouveau" ? { ...c, estClient: true, prenom: c.prenom || null, matriculeFiscal: c.typeIdentifiant === "MatriculeFiscal" ? c.matriculeFiscal || null : null,
        identifiant: c.typeIdentifiant !== "MatriculeFiscal" ? c.identifiant || null : null } : null;
      const f = await api.post<any>(`/pos/tickets/${ticket.id}/facturer`, { tierId: mode === "existant" ? tier!.id : null, nouveauClient: nouveau });
      setFacture(f);
      onFacture?.(f);
    } catch (e: any) { setErr(e.message); } finally { setEncours(false); }
  }

  if (facture) return (
    <Modal titre={`Facture ${facture.numero}`} onClose={onClose}>
      <Info>Facture {facture.numero} établie pour le ticket {ticket.numero} : {money(facture.totalTtc)}, déjà réglée par le ticket.</Info>
      <div className="actions">
        <a className="btn" href={`/impression/document/${facture.id}`} target="_blank" rel="noreferrer">Imprimer la facture</a>
        <a className="btn" href={`/documents/voir/${facture.id}`} target="_blank" rel="noreferrer">Ouvrir la facture</a>
        <span style={{ flex: 1 }} />
        <button className="btn primaire" autoFocus onClick={onClose}>Fermer</button>
      </div>
    </Modal>
  );
  return (
    <Modal titre={`Facturer le ticket ${ticket.numero}`} onClose={onClose}>
      <p className="aide">Total {money(ticket.totalTtc)} TTC, déjà encaissé : la facture est réglée d'office, sans nouvel encaissement ni sortie de stock.</p>
      <div className="onglets" role="tablist">
        <button type="button" role="tab" className={mode === "existant" ? "actif" : ""} onClick={() => setMode("existant")}>Client existant</button>
        {peut("tiers", "creer") && <button type="button" role="tab" className={mode === "nouveau" ? "actif" : ""} onClick={() => setMode("nouveau")}>Nouveau client</button>}
      </div>
      {mode === "existant" ? (
        <div className="form-grille">
          <Field label="Client *" large>
            <TierPicker value={tier?.id ?? null} label={tier?.label ?? ""} onChange={(t) => setTier({ id: t.id, label: `${t.code} — ${t.raisonSociale}` })} />
          </Field>
          {ticket.clientNom && <p className="aide">Ticket établi au nom de « {ticket.clientNom} ».</p>}
        </div>
      ) : (
        <div className="form-grille">
          <Field label="Raison sociale ou nom *"><input autoFocus {...champ("raisonSociale")} /></Field>
          <Field label="Prénom"><input {...champ("prenom")} /></Field>
          <Field label="Type d'identifiant">
            <select {...champ("typeIdentifiant")}>{Object.entries(TYPES_ID).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
          </Field>
          {c.typeIdentifiant === "MatriculeFiscal"
            ? <Field label="Matricule fiscal"><input {...champ("matriculeFiscal")} /></Field>
            : <Field label="N° d'identifiant"><input {...champ("identifiant")} /></Field>}
          <Field label="Adresse" large><input {...champ("adresse")} /></Field>
          <Field label="Ville"><input {...champ("ville")} /></Field>
          <Field label="Téléphone"><input {...champ("telephone")} /></Field>
          <Field label="Email"><input type="email" {...champ("email")} /></Field>
        </div>
      )}
      <Erreur msg={err} />
      <div className="modal-actions">
        <button className="btn" onClick={onClose}>Annuler</button>
        <button className="btn primaire" disabled={encours} onClick={valider}>{encours ? "Facturation…" : "Établir la facture"}</button>
      </div>
    </Modal>
  );
}

/** Liste des tickets : réimpression, facture à la demande du client, annulation. */
export function TicketsPos() {
  const [f, setF] = useState({ du: today(), au: today(), q: "" });
  const { data, error, reload } = useLoad<any[]>(`/pos/tickets${qs(f)}`, [f.du, f.au, f.q]);
  const [err, setErr] = useState<string | null>(null);
  const valides = data?.filter((t) => t.statut === "Valide") ?? [];
  const [aFacturer, setAFacturer] = useState<any>(null);
  return (
    <>
      {aFacturer && <FactureTicketModal ticket={aFacturer} onClose={() => { setAFacturer(null); reload(); }} />}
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
              <td><a href={`/impression/ticket/${t.id}`} target="_blank" rel="noreferrer" title="Ouvrir le ticket">{t.numero}</a></td><td>{new Date(t.dateHeure).toLocaleString(locale)}</td><td>{t.clientNom}</td><td>{t.utilisateur}</td><td>{t.caisse}</td>
              <td>{[...new Set(t.paiements)].join(", ")}</td><td className="num">{money(t.totalTtc)}</td>
              <td className="actions">
                <a className="btn petit" href={`/impression/ticket/${t.id}`} target="_blank">Reçu</a>
                {t.factureId ? <Link className="btn petit" to={`/documents/voir/${t.factureId}`} title="Facture établie pour ce ticket">Facture {t.facture ?? ""}</Link>
                  : t.statut === "Valide" && <button className="btn petit dm-factures-creer" title="Établir une facture pour ce ticket, à la demande du client"
                    onClick={() => setAFacturer(t)}>Facturer</button>}
                {t.statut === "Valide" && !t.factureId && <Link className="btn petit d-modifier" to={`/pos?modifier=${t.id}`}
                  title={t.session?.statut === "Ouverte" ? "Différence réglée dans la session" : "Session clôturée : différence réglée par une caisse"}>Modifier</Link>}
                {t.nbModifications > 0 && <Badge statut="Info" libelle={`Modifié ×${t.nbModifications}`} />}
                {t.statut === "Annule" ? <Badge statut="Annule" libelle={t.remplaceParId ? "Modifié" : "Annulé"} /> : !t.factureId && (!t.session || t.session.statut === "Ouverte") && <button className="btn lien d-supprimer" onClick={async () => {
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


export const STATUTS_SESSION: Record<string, [string, string]> = {
  Ouverte: ["Ouverte", "Valide"], Cloturee: ["Clôturée — à remettre", "Brouillon"], EnTransfert: ["Remise — en attente de réception", "Valide"], Receptionnee: ["Réceptionnée", "Paye"],
};

/** Sessions de caisse : les miennes (clôture, remise), celles à recevoir sur mes caisses, toutes (administrateur). */
export function SessionsPos() {
  const { user } = useAuth();
  const cible = useLigneCiblee();
  const [sp, setSp] = useSearchParams();
  const vue = sp.get("vue") ?? "mes";
  const { data, error, reload } = useLoad<any[]>(`/pos/sessions${qs({ vue })}`, [vue]);
  const { data: caissesDest } = useLoad<any[]>("/pos/caisses-destination");
  const [recep, setRecep] = useState<any>(null);
  const [cloture, setCloture] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  return (
    <>
      <PageHeader titre="Sessions de caisse"><Link className="btn primaire" to="/pos">Ouvrir le point de vente</Link></PageHeader>
      <div className="onglets">
        <button className={vue === "mes" ? "actif" : ""} onClick={() => setSp({ vue: "mes" })}>Mes sessions</button>
        <button className={vue === "a-recevoir" ? "actif" : ""} onClick={() => setSp({ vue: "a-recevoir" })}>À réceptionner (mes caisses)</button>
        {user?.role === "Admin" && <button className={vue === "toutes" ? "actif" : ""} onClick={() => setSp({ vue: "toutes" })}>Toutes</button>}
      </div>
      <Erreur msg={error ?? err} />
      <table className="table">
        <thead><tr><th>Session</th><th>Caissier</th><th>Ouverture</th><th>Clôture</th><th className="num">Tickets</th><th className="num">Ventes</th><th>Par mode (compté)</th><th>Statut</th><th>Caisse</th><th></th></tr></thead>
        <tbody>
          {data?.map((s) => {
            const compte = s.modes.reduce((x: number, m: any) => x + m.compte, 0), theo = s.modes.reduce((x: number, m: any) => x + m.theorique, 0);
            return (
              <tr key={s.id} className={cible(s.id)}>
                <td>{s.statut !== "Ouverte" ? <a href={`/impression/rapport-pos?sessionId=${s.id}`} target="_blank" rel="noreferrer" title="Rapport de la session">{s.numero}</a> : s.numero}</td><td>{s.utilisateur}</td><td>{new Date(s.ouverture).toLocaleString(locale)}</td>
                <td>{s.fermeture ? new Date(s.fermeture).toLocaleString(locale) : ""}</td><td className="num">{s.nbTickets}</td><td className="num">{money(s.totalVentes)}</td>
                <td>{s.modes.filter((m: any) => m.compte || m.theorique).map((m: any) => <div key={m.mode}><small>{m.mode} : <b>{money(m.compte)}</b>{m.nombre && !m.especes ? ` (${m.nombre})` : ""}{m.recu != null && Math.abs(m.recu - m.compte) > 0.0005 ? <span className="rouge"> reçu {money(m.recu)}</span> : null}</small></div>)}</td>
                <td><Badge statut={STATUTS_SESSION[s.statut]?.[1]} libelle={STATUTS_SESSION[s.statut]?.[0]} />
                  {s.statut !== "Ouverte" && Math.abs(compte - theo) > 0.0005 && <small className="rouge"> écart {money(r3(compte - theo))}</small>}
                  {s.motifRefus && <small className="rouge"> · refusée : {s.motifRefus}</small>}</td>
                <td>{s.caisseDestination}{s.receptionneePar && <small className="aide"> · reçue par {s.receptionneePar}</small>}</td>
                <td className="actions">
                  {s.statut !== "Ouverte" && <a className="btn petit" href={`/impression/rapport-pos?sessionId=${s.id}`} target="_blank">Z</a>}
                  {vue === "mes" && s.statut === "Ouverte" && <button className="btn petit" onClick={() => setCloture(s)}>Clôturer</button>}
                  {vue === "mes" && s.statut === "Cloturee" && (
                    <select defaultValue="" style={{ width: "auto" }} onChange={async (e) => {
                      const caisseId = Number(e.target.value);
                      if (caisseId && await action(() => api.post(`/pos/sessions/${s.id}/remettre`, { caisseId }), setErr)) reload();
                    }}>
                      <option value="">Remettre à…</option>
                      {caissesDest?.map((c) => <option key={c.id} value={c.id}>{c.code} — {c.libelle}</option>)}
                    </select>)}
                  {vue === "a-recevoir" && <button className="btn primaire petit" onClick={() => setRecep(s)}>Réceptionner</button>}
                </td>
              </tr>
            );
          })}
          {data?.length === 0 && <tr><td colSpan={10} className="vide">Aucune session.</td></tr>}
        </tbody>
      </table>
      {cloture && <ClotureSessionModal session={cloture} onClose={() => { setCloture(null); reload(); }} onCloturee={() => { setCloture(null); reload(); }} />}
      {recep && <ReceptionSessionModal session={recep} onClose={(ok) => { setRecep(null); if (ok) reload(); }} />}
    </>
  );
}

/** Réception d'une session remise : montants reçus par mode (conformité), acceptation ou refus motivé. */
function ReceptionSessionModal({ session, onClose }: { session: any; onClose: (ok: boolean) => void }) {
  const [recus, setRecus] = useState<Record<number, number>>(() => Object.fromEntries(session.modes.map((m: any) => [m.modePaiementId, m.compte])));
  const { data: pieces } = useLoad<any[]>(`/pos/sessions/${session.id}/pieces`, [session.id]);
  const { data: comptesBanque } = useLoad<any[]>("/pos/comptes-banque");
  const [pointage, setPointage] = useState<Record<number, boolean> | null>(null);
  const [comptes, setComptes] = useState<Record<number, number | null>>({});
  useEffect(() => {
    if (pieces && !pointage) {
      setPointage(Object.fromEntries(pieces.map((x) => [x.id, true])));
      // Compte choisi au POS ; sinon le seul compte déclaré
      setComptes(Object.fromEntries(pieces.filter((x) => x.carte).map((x) => [x.id, x.compteBanqueId ?? (comptesBanque?.length === 1 ? comptesBanque[0].id : null)])));
    }
  }, [pieces, pointage, comptesBanque]);
  const sansCompte = (comptesBanque?.length ?? 0) > 0 && (pieces ?? []).some((x) => x.carte && pointage?.[x.id] && !comptes[x.id]);
  // Modes à pièces (chèques, cartes…) : le reçu suit le pointage des pièces
  function pointer(p: Record<number, boolean>) {
    setPointage(p);
    const n = { ...recus };
    for (const m of session.modes) {
      const l = (pieces ?? []).filter((x) => x.modePaiementId === m.modePaiementId);
      if (l.length) n[m.modePaiementId] = r3(l.filter((x) => p[x.id]).reduce((s, x) => s + x.montant, 0));
    }
    setRecus(n);
  }
  const [notes, setNotes] = useState("");
  const [err, setErr] = useState<string | null>(null);
  const ecart = session.modes.reduce((s: number, m: any) => s + ((recus[m.modePaiementId] ?? 0) - m.compte), 0);
  return (
    <Modal titre={`Réception de la session ${session.numero} (${session.utilisateur})`} onClose={() => onClose(false)} large>
      <Erreur msg={err} />
      <p className="aide">Vérifiez physiquement chaque mode : espèces, chèques, cartes, tickets restaurant / cadeaux. Les espèces reçues entrent dans la caisse {session.caisseDestination}.</p>
      <table className="table edit">
        <thead><tr><th>Mode</th><th className="num">Attendu</th><th className="num">Déclaré par le caissier</th><th style={{ width: 150 }}>Reçu</th><th className="num">Écart / déclaré</th></tr></thead>
        <tbody>
          {session.modes.map((m: any) => {
            const r = recus[m.modePaiementId] ?? 0;
            return (
              <tr key={m.modePaiementId}>
                <td>{m.mode}</td><td className="num">{money(m.theorique)}</td><td className="num">{money(m.compte)}</td>
                <td><input type="number" step="any" value={recus[m.modePaiementId] ?? ""} onChange={(e) => setRecus({ ...recus, [m.modePaiementId]: Number(e.target.value) })} /></td>
                <td className={`num ${Math.abs(r - m.compte) > 0.0005 ? "rouge" : ""}`}>{money(r3(r - m.compte))}</td>
              </tr>
            );
          })}
        </tbody>
        <tfoot><tr><td colSpan={4}>Écart total</td><td className={`num ${Math.abs(ecart) > 0.0005 ? "rouge" : ""}`}>{money(r3(ecart))}</td></tr></tfoot>
      </table>
      {pointage && <PiecesSession sessionId={session.id} pointage={pointage} onPointage={pointer} comptesBanque={comptesBanque ?? []} comptes={comptes} onComptes={setComptes} />}
      {sansCompte && <p className="rouge">Choisissez le compte bancaire crédité pour chaque paiement par carte reçu (écriture de banque et comptabilité).</p>}
      <Field label="Notes" large><input value={notes} onChange={(e) => setNotes(e.target.value)} /></Field>
      <div className="actions" style={{ marginTop: 12 }}>
        <button className="btn danger" onClick={async () => {
          const motif = window.prompt("Motif du refus (la session revient au caissier) :");
          if (!motif) return;
          if (await action(() => api.post(`/pos/sessions/${session.id}/receptionner`, { accepter: false, motif }), setErr)) onClose(true);
        }}>Refuser</button>
        <span style={{ flex: 1 }} />
        <button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" disabled={sansCompte} onClick={async () => {
          if (await action(() => api.post(`/pos/sessions/${session.id}/receptionner`, {
            comptesCartes: Object.entries(comptes).filter(([, v]) => v).map(([k, v]) => ({ paiementId: Number(k), compteBanqueId: v })),
            accepter: true, notes, recus: Object.entries(recus).map(([k, v]) => ({ modePaiementId: Number(k), montant: v })),
            paiementsRecus: pointage ? Object.entries(pointage).filter(([, v]) => v).map(([k]) => Number(k)) : null }), setErr,
            Math.abs(ecart) > 0.0005 ? `Réceptionner avec un écart de ${money(r3(ecart))} par rapport au déclaré ?` : "Réceptionner la session ? Les espèces entrent dans votre caisse et les cartes sont créditées sur les comptes bancaires choisis.")) onClose(true);
        }}>Réceptionner</button>
      </div>
    </Modal>
  );
}

/** Remise sur la sélection (%) ou remise globale (% ou montant en dinars), saisie au pavé tactile. */
function SaisieRemise({ ctx, globale, nb, avantRemise, initiale, onClose, onValider }: {
  ctx: any; globale: boolean; nb: number; avantRemise: number; initiale: string; onClose: () => void; onValider: (v: string) => void;
}) {
  const [valeur, setValeur] = useState(initiale);
  const [unite, setUnite] = useState<"%" | "DT">("%");
  const valider = () => onValider(unite === "%" ? `${valeur || 0}%` : valeur || "0");
  return (
    <Modal titre={globale ? "Remise globale du ticket" : `Remise sur ${nb} ligne(s) sélectionnée(s)`} onClose={onClose}>
      <p className="aide">Maximum {ctx.remiseMaxLigne} %{globale ? ` · sous-total ${money(avantRemise)}` : ""}.</p>
      <div className="form-grille">
        <Field label={unite === "%" ? "Remise (%)" : "Remise (DT)"}>
          <input type="number" step="any" min={0} autoFocus data-pave={unite === "%" ? "Remise %" : "Remise en dinars"} value={valeur}
            onChange={(e) => setValeur(e.target.value)} onKeyDown={(e) => { if (e.key === "Enter") valider(); }} />
        </Field>
        {globale && <div className="field checks"><span>Unité</span>
          <label><input type="radio" checked={unite === "%"} onChange={() => setUnite("%")} /> %</label>
          <label><input type="radio" checked={unite === "DT"} onChange={() => setUnite("DT")} /> Montant (DT)</label></div>}
      </div>
      {ctx.posPaveNumerique && <div style={{ maxWidth: 340, marginTop: 10 }}>
        <PaveNumerique raccourcis={[5, 10, 15, 20].map((x) => ({ libelle: `${x} %`, action: () => { setUnite("%"); setValeur(String(x)); } }))} />
      </div>}
      <div className="actions" style={{ marginTop: 12 }}>
        <span style={{ flex: 1 }} />
        <button className="btn" onClick={onClose}>Annuler</button>
        <button className="btn primaire" onClick={valider}>Appliquer</button>
      </div>
    </Modal>
  );
}
