import { useEffect, useRef, useState } from "react";
import { api, qs } from "../api";
import Suggestions from "./Suggestions";

/** Recherche d'article (code, désignation, code-barres) — par défaut les articles vendables/stockables (variantes incluses, modèles exclus). */
const TAILLE = 30;

export default function ArticlePicker({ label, onChange, vue = "vente", depotId, stockable, placeholder, louable, usage }: {
  label?: string; onChange: (a: any) => void; vue?: string; depotId?: number | null; stockable?: boolean; placeholder?: string; louable?: boolean;
  /** Circuit : « vente » écarte les articles d'achat seulement, « achat » ceux de vente seulement. */
  usage?: "vente" | "achat";
}) {
  const [q, setQ] = useState(label ?? "");
  const [items, setItems] = useState<any[]>([]);
  const [ouvert, setOuvert] = useState(false);
  const timer = useRef<number>(undefined);
  const ancre = useRef<HTMLInputElement>(null);
  const [actif, setActif] = useState(0);
  const [total, setTotal] = useState(0);
  const [etat, setEtat] = useState<"" | "charge" | "erreur">("");
  const [erreur, setErreur] = useState<string | null>(null);
  useEffect(() => { if (label !== undefined) setQ(label); }, [label]);

  function chercher(v: string) {
    setQ(v);
    setOuvert(true);
    setActif(0);
    setEtat("charge");
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(async () => {
      try {
        const r = await api.get(`/articles${qs({ q: v, vue, actif: true, taille: TAILLE, depotId, louable, stockable: stockable || undefined, usage })}`);
        // Filtre « stockable » appliqué par le serveur (avant la pagination) ; contrôle conservé si le serveur est plus ancien
        setItems(r.items.filter((a: any) => !stockable || (a.gereStock && a.type === "Article")));
        setTotal(r.total ?? r.items.length); setEtat("");
      } catch (e: any) { setItems([]); setTotal(0); setEtat("erreur"); setErreur(e.message); }
    }, 200);
  }

  // Champ « + Ajouter… » (label vide) : vidé après le choix pour la saisie suivante
  function choisir(x: any) {
    setErreur(null);
    // Choix suivi d'un appel (prix, tarif, fiche) : une erreur s'affiche sous le champ au lieu de passer inaperçue
    Promise.resolve().then(() => onChange(x) as unknown).catch((e: any) => setErreur(e?.message ?? String(e)));
    setQ(label === "" ? "" : `${x.code} — ${x.designation}`); setOuvert(false); }
  function clavier(e: React.KeyboardEvent) {
    if (!ouvert) { if (e.key === "ArrowDown") { e.preventDefault(); chercher(q); } return; }
    if (items.length === 0) return;
    if (e.key === "ArrowDown") { e.preventDefault(); setActif((i) => Math.min(i + 1, items.length - 1)); }
    else if (e.key === "ArrowUp") { e.preventDefault(); setActif((i) => Math.max(i - 1, 0)); }
    else if (e.key === "Enter") { e.preventDefault(); choisir(items[Math.min(actif, items.length - 1)]); }
    else if (e.key === "Escape") setOuvert(false);
  }

  return (
    <div className="picker">
      <input ref={ancre} value={q} placeholder={placeholder ?? "Article : code, désignation ou code-barres…"} onChange={(e) => chercher(e.target.value)}
        onFocus={() => chercher("")}
        onClick={() => { if (!ouvert) chercher(""); }} onBlur={() => setTimeout(() => setOuvert(false), 150)} onKeyDown={clavier} />
      {ouvert && (items.length > 0 || etat !== "charge") && (
        <Suggestions ancre={ancre}>
          {items.map((a, i) => (
            <li key={a.id} className={i === actif ? "actif" : ""} onMouseEnter={() => setActif(i)} onMouseDown={() => choisir(a)}>
              <b>{a.code}</b> {a.designation}
              <small>{a.suivi !== "Aucun" ? `[${a.suivi === "Lot" ? "lot" : "série"}] ` : ""}{a.gereStock && a.type === "Article" ? `stock ${a.stock}` : ""}</small>
            </li>
          ))}
          {items.length === 0 && <li className="info">{etat === "erreur" ? <span className="rouge">{erreur}</span> : "Aucun article trouvé."}</li>}
          {total > items.length && items.length > 0 && <li className="info"><small>{items.length} sur {total} : tapez pour affiner la recherche</small></li>}
        </Suggestions>
      )}
      {erreur && etat !== "erreur" && <small className="rouge">{erreur}</small>}
    </div>
  );
}
