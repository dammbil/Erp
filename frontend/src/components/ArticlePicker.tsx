import { useEffect, useRef, useState } from "react";
import { api, qs } from "../api";

/** Recherche d'article (code, désignation, code-barres) — par défaut les articles vendables/stockables (variantes incluses, modèles exclus). */
export default function ArticlePicker({ label, onChange, vue = "vente", depotId, stockable, placeholder, louable }: {
  label?: string; onChange: (a: any) => void; vue?: string; depotId?: number | null; stockable?: boolean; placeholder?: string; louable?: boolean;
}) {
  const [q, setQ] = useState(label ?? "");
  const [items, setItems] = useState<any[]>([]);
  const [ouvert, setOuvert] = useState(false);
  const timer = useRef<number>(undefined);
  useEffect(() => { if (label !== undefined) setQ(label); }, [label]);

  function chercher(v: string) {
    setQ(v);
    setOuvert(true);
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(async () => {
      const r = await api.get(`/articles${qs({ q: v, vue, actif: true, taille: 15, depotId, louable })}`);
      setItems(r.items.filter((a: any) => !stockable || (a.gereStock && a.type === "Article")));
    }, 200);
  }

  return (
    <div className="picker">
      <input value={q} placeholder={placeholder ?? "Article : code, désignation ou code-barres…"} onChange={(e) => chercher(e.target.value)}
        onFocus={() => chercher("")} onBlur={() => setTimeout(() => setOuvert(false), 150)}
        onKeyDown={(e) => { if (e.key === "Enter" && items.length === 1) { e.preventDefault(); onChange(items[0]); setQ(`${items[0].code} — ${items[0].designation}`); setOuvert(false); } }} />
      {ouvert && items.length > 0 && (
        <ul className="suggestions">
          {items.map((a) => (
            <li key={a.id} onMouseDown={() => { onChange(a); setQ(`${a.code} — ${a.designation}`); setOuvert(false); }}>
              <b>{a.code}</b> {a.designation}
              <small>{a.suivi !== "Aucun" ? `[${a.suivi === "Lot" ? "lot" : "série"}] ` : ""}{a.gereStock && a.type === "Article" ? `stock ${a.stock}` : ""}</small>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
