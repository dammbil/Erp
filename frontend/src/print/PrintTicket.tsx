import { useEffect, useLayoutEffect, useRef, useState } from "react";
import { useParams, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import { money, qte } from "../format";
import { locale } from "../i18n";
import CodeBarre from "../components/CodeBarre";
import "./print.css";

/** Format de page ajusté à la hauteur du reçu (imprimantes thermiques 58 / 80 mm). */
function useFormatRouleau(largeur: number, pret: boolean) {
  const ref = useRef<HTMLDivElement>(null);
  const [hauteur, setHauteur] = useState(200);
  useLayoutEffect(() => {
    if (pret && ref.current) setHauteur(Math.ceil(ref.current.scrollHeight / 3.7795) + 4);
  }, [pret]);
  return { ref, style: `@page { size: ${largeur}mm ${hauteur}mm; margin: 0; } body { margin: 0; background: #fff; }` };
}

function Entete({ soc, p }: { soc: any; p: any }) {
  return (
    <div className="c">
      {p.ticketLogo && soc.logoBase64 && <img src={soc.logoBase64} alt="" className="logo-recu" />}
      <div className="soc">{soc.raisonSociale}</div>
      {soc.adresse && <div>{soc.adresse}</div>}
      {(soc.codePostal || soc.ville) && <div>{soc.codePostal} {soc.ville}</div>}
      {soc.telephone && <div>Tél. {soc.telephone}</div>}
      {soc.matriculeFiscal && <div>MF : {soc.matriculeFiscal}</div>}
      {p.ticketEntete && <div className="pre">{p.ticketEntete}</div>}
    </div>
  );
}

/** Reçu de caisse d'un ticket POS, mis en page selon Administration › Modules › Point de vente. */
export default function PrintTicket() {
  const { id } = useParams();
  const [sp] = useSearchParams();
  const [t, setT] = useState<any>(null);
  const [soc, setSoc] = useState<any>(null);
  const [p, setP] = useState<any>(null);
  useEffect(() => {
    Promise.all([api.get(`/pos/tickets/${id}`), api.get("/param/societe"), api.get("/param/listes")]).then(([a, b, c]) => {
      setT(a); setSoc(b); setP(c.parametres); document.title = `Ticket ${a.numero}`;
    });
  }, [id]);
  const pret = !!(t && soc && p);
  const largeur = p?.ticketLargeurMm || 80;
  const marge = p?.ticketMargeMm ?? 2;
  const police = p?.ticketTaillePolice || 12;
  const { ref, style } = useFormatRouleau(largeur, pret);
  useEffect(() => {
    if (pret && sp.get("auto") === "1") setTimeout(() => window.print(), 300);
  }, [pret, sp]);
  if (!pret) return <div className="print-chargement">Chargement…</div>;
  const copies = Math.max(1, Math.min(5, p.ticketCopies || 1));
  const recu = (k: number) => (
    <div key={k} className="recu" style={{ width: `${largeur}mm`, paddingLeft: `${marge}mm`, paddingRight: `${marge}mm`, fontSize: `${police}px`, pageBreakAfter: k < copies - 1 ? "always" : undefined }}>
      <Entete soc={soc} p={p} />
      <hr />
      <div>Ticket : <b>{t.numero}</b></div>
      <div>{new Date(t.dateHeure).toLocaleString(locale)}</div>
      {p.ticketAfficherCaissier && <div>Caissier : {t.caissier}{t.caisse ? ` · ${t.caisse}` : ""}</div>}
      <div>Client : {t.clientNom}{t.clientMf ? ` (MF ${t.clientMf})` : ""}</div>
      {t.nbModifications > 0 && t.modifications?.length > 0 && (() => {
        const m = t.modifications[t.modifications.length - 1];
        return <div>Ticket modifié le {new Date(m.date).toLocaleString()} (initial {money(m.ancienTotal)}, {m.difference >= 0 ? "complément" : "rendu"} {money(Math.abs(m.difference))})</div>;
      })()}
      {t.statut === "Annule" && <div className="annule">TICKET ANNULÉ{t.motifAnnulation ? ` — ${t.motifAnnulation}` : ""}</div>}
      <hr />
      <table>
        <tbody>
          {t.lignes.map((l: any, i: number) => (
            <tr key={i}><td>
              <div>{l.designation}</div>
              <div>{qte(l.quantite)} × {money(l.prixUnitaireTtc)}{l.remisePct ? ` −${l.remisePct}%` : ""}{l.numerosSerie ? ` [${l.numerosSerie}]` : ""}</div>
            </td><td className="n">{money(l.montantTtc)}</td></tr>
          ))}
        </tbody>
      </table>
      <hr />
      <table>
        <tbody>
          {t.totalRemise > 0 && <tr><td>Remises</td><td className="n">−{money(t.totalRemise)}</td></tr>}
          {t.timbre > 0 && <tr><td>{p.posTimbreLibelle || "Timbre fiscal"}</td><td className="n">{money(t.timbre)}</td></tr>}
          <tr className="total"><td>TOTAL TTC</td><td className="n">{money(t.totalTtc)}</td></tr>
          {t.paiements.map((x: any, i: number) => <tr key={i}><td>{x.mode}{x.cheque ? ` ${x.banque ?? ""} n° ${x.reference ?? ""}` : x.carte ? ` aut. ${x.reference ?? ""}` : x.reference ? ` (${x.reference})` : ""}</td><td className="n">{money(x.montant + (x.especes ? t.montantRendu : 0))}</td></tr>)}
          {t.montantRendu > 0 && <tr><td>Rendu</td><td className="n">{money(t.montantRendu)}</td></tr>}
        </tbody>
      </table>
      {p.ticketDetailTva && <>
        <hr />
        <table>
          <tbody>
            <tr><td>TVA</td><td className="n">HT</td><td className="n">TVA</td></tr>
            {t.tva.map((x: any) => <tr key={x.taux}><td>{x.taux} %</td><td className="n">{money(x.ht)}</td><td className="n">{money(x.tva)}</td></tr>)}
          </tbody>
        </table>
      </>}
      <hr />
      {p.ticketPied && <div className="c pre">{p.ticketPied}</div>}
      {p.ticketCodeBarre && <div className="c" style={{ marginTop: "2mm" }}><CodeBarre valeur={t.numero} largeurMm={Math.max(25, largeur - 2 * marge - 10)} hauteurMm={10} taillePolice={7} /></div>}
    </div>
  );
  return (
    <div className="recu-fond">
      <style>{style}</style>
      <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer</button></div>
      <div ref={ref}>{Array.from({ length: copies }, (_, k) => recu(k))}</div>
    </div>
  );
}

/** Rapport journalier du point de vente (« Z ») au format du reçu. */
export function PrintRapportPos() {
  const [sp] = useSearchParams();
  const [r, setR] = useState<any>(null);
  const [soc, setSoc] = useState<any>(null);
  const [p, setP] = useState<any>(null);
  useEffect(() => {
    Promise.all([api.get(`/pos/rapport${qs({ date: sp.get("date"), caisseId: sp.get("caisseId"), utilisateur: sp.get("utilisateur"), sessionId: sp.get("sessionId") })}`),
      api.get("/param/societe"), api.get("/param/listes")]).then(([a, b, c]) => { setR(a); setSoc(b); setP(c.parametres); });
  }, [sp]);
  const pret = !!(r && soc && p);
  const largeur = p?.ticketLargeurMm || 80;
  const marge = p?.ticketMargeMm ?? 2;
  const { ref, style } = useFormatRouleau(largeur, pret);
  if (!pret) return <div className="print-chargement">Chargement…</div>;
  return (
    <div className="recu-fond">
      <style>{style}</style>
      <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer</button></div>
      <div ref={ref} className="recu" style={{ width: `${largeur}mm`, paddingLeft: `${marge}mm`, paddingRight: `${marge}mm`, fontSize: `${p.ticketTaillePolice || 12}px` }}>
        <Entete soc={soc} p={{ ...p, ticketEntete: null }} />
        <hr />
        {r.session ? <>
          <div className="c"><b>CLÔTURE DE SESSION {r.session.numero}</b></div>
          <div className="c">Caissier : {r.session.utilisateur}</div>
          <div className="c">{new Date(r.session.ouverture).toLocaleString(locale)} → {r.session.fermeture ? new Date(r.session.fermeture).toLocaleString(locale) : "en cours"}</div>
          <div className="c">Fond de caisse : {money(r.session.fondInitial)}</div>
        </> : <>
          <div className="c"><b>RAPPORT JOURNALIER (Z)</b></div>
          <div className="c">{new Date(r.date).toLocaleDateString(locale)}{r.caisse ? ` · ${r.caisse}` : ""}{r.utilisateur ? ` · ${r.utilisateur}` : ""}</div>
        </>}
        <div className="c">Édité le {new Date().toLocaleString(locale)}</div>
        <hr />
        <table><tbody>
          <tr><td>Tickets</td><td className="n">{r.nombre}</td></tr>
          {r.premier && <tr><td>Du / au</td><td className="n">{r.premier} → {r.dernier}</td></tr>}
          <tr><td>Remises</td><td className="n">{money(r.totalRemise)}</td></tr>
          {r.timbre > 0 && <tr><td>{p.posTimbreLibelle || "Timbre fiscal"}</td><td className="n">{money(r.timbre)}</td></tr>}
          <tr><td>Total HT</td><td className="n">{money(r.totalHt)}</td></tr>
          <tr><td>Total TVA</td><td className="n">{money(r.totalTva)}</td></tr>
          <tr className="total"><td>TOTAL TTC</td><td className="n">{money(r.totalTtc)}</td></tr>
        </tbody></table>
        {r.session?.modes?.length > 0 && <>
          <hr />
          <div><b>Comptage de clôture</b></div>
          <table><tbody>
            <tr><td></td><td className="n">Attendu</td><td className="n">Compté</td></tr>
            {r.session.modes.map((m: any) => <tr key={m.mode}><td>{m.mode}</td><td className="n">{money(m.theorique)}</td><td className="n">{money(m.compte)}</td></tr>)}
            <tr><td><b>Écart</b></td><td></td><td className="n"><b>{money(r.session.modes.reduce((s: number, m: any) => s + m.compte - m.theorique, 0))}</b></td></tr>
          </tbody></table>
        </>}
        <hr />
        <div><b>Paiements</b></div>
        <table><tbody>{r.paiements.map((x: any) => <tr key={x.mode}><td>{x.mode} ({x.nombre})</td><td className="n">{money(x.montant)}</td></tr>)}</tbody></table>
        <hr />
        <div><b>TVA</b></div>
        <table><tbody>{r.tva.map((x: any) => <tr key={x.taux}><td>{x.taux} %</td><td className="n">{money(x.ht)}</td><td className="n">{money(x.tva)}</td></tr>)}</tbody></table>
        {r.annules.length > 0 && <>
          <hr />
          <div><b>Tickets annulés ({r.annules.length})</b></div>
          <table><tbody>{r.annules.map((x: any) => <tr key={x.numero}><td>{x.numero}</td><td className="n">{money(x.totalTtc)}</td></tr>)}</tbody></table>
        </>}
        <hr />
        <div><b>Articles vendus</b></div>
        <table><tbody>{r.articles.map((x: any) => <tr key={x.code}><td>{x.designation} × {qte(x.quantite)}</td><td className="n">{money(x.ttc)}</td></tr>)}</tbody></table>
      </div>
    </div>
  );
}
