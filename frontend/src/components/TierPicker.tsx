import { useEffect, useRef, useState } from "react";
import { api, qs } from "../api";
import Suggestions from "./Suggestions";

/** Recherche de tiers avec suggestions. */
export default function TierPicker({ value, label, onChange, type = "client" }: {
  value: number | null; label?: string; onChange: (t: any) => void; type?: string;
}) {
  const [q, setQ] = useState(label ?? "");
  const [items, setItems] = useState<any[]>([]);
  const [ouvert, setOuvert] = useState(false);
  const timer = useRef<number>(undefined);
  const ancre = useRef<HTMLInputElement>(null);
  const [actif, setActif] = useState(0);

  useEffect(() => { if (label !== undefined) setQ(label); }, [label]);

  function chercher(v: string) {
    setQ(v);
    setOuvert(true);
    setActif(0);
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(async () => {
      const r = await api.get(`/tiers${qs({ q: v, actif: true, taille: 12, type: type === "client" ? "clientOuProspect" : type })}`);
      setItems(r.items.filter((t: any) => type !== "client" || t.estClient || t.estProspect));
    }, 200);
  }

  function choisir(x: any) { onChange(x); setQ(label === "" ? "" : `${x.code} — ${x.raisonSociale}`); setOuvert(false); }
  function clavier(e: React.KeyboardEvent) {
    if (!ouvert || items.length === 0) return;
    if (e.key === "ArrowDown") { e.preventDefault(); setActif((i) => Math.min(i + 1, items.length - 1)); }
    else if (e.key === "ArrowUp") { e.preventDefault(); setActif((i) => Math.max(i - 1, 0)); }
    else if (e.key === "Enter") { e.preventDefault(); choisir(items[Math.min(actif, items.length - 1)]); }
    else if (e.key === "Escape") setOuvert(false);
  }

  return (
    <div className="picker">
      <input ref={ancre} value={q} placeholder={type === "client" ? "Rechercher un client…" : type === "fournisseur" ? "Rechercher un fournisseur…" : "Rechercher un tiers…"} onChange={(e) => chercher(e.target.value)}
        onFocus={() => chercher(q && value ? "" : q)}
        onClick={() => { if (!ouvert) chercher(q && value ? "" : q); }} onBlur={() => setTimeout(() => setOuvert(false), 150)} onKeyDown={clavier} />
      {ouvert && items.length > 0 && (
        <Suggestions ancre={ancre}>
          {items.map((t, i) => (
            <li key={t.id} className={i === actif ? "actif" : ""} onMouseEnter={() => setActif(i)} onMouseDown={() => choisir(t)}>
              <b>{t.code}</b> {t.raisonSociale} {t.prenom} <small>{t.matriculeFiscal ?? ""} {t.ville ?? ""}</small>
            </li>
          ))}
        </Suggestions>
      )}
    </div>
  );
}
