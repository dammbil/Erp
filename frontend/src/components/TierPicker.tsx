import { useEffect, useRef, useState } from "react";
import { api, qs } from "../api";

/** Recherche de tiers avec suggestions. */
export default function TierPicker({ value, label, onChange, type = "client" }: {
  value: number | null; label?: string; onChange: (t: any) => void; type?: string;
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
      const r = await api.get(`/tiers${qs({ q: v, actif: true, taille: 12, type: type === "client" ? "" : type })}`);
      setItems(r.items.filter((t: any) => type !== "client" || t.estClient || t.estProspect));
    }, 200);
  }

  return (
    <div className="picker">
      <input value={q} placeholder="Rechercher un client…" onChange={(e) => chercher(e.target.value)}
        onFocus={() => chercher(q && value ? "" : q)} onBlur={() => setTimeout(() => setOuvert(false), 150)} />
      {ouvert && items.length > 0 && (
        <ul className="suggestions">
          {items.map((t) => (
            <li key={t.id} onMouseDown={() => { onChange(t); setQ(`${t.code} — ${t.raisonSociale}`); setOuvert(false); }}>
              <b>{t.code}</b> {t.raisonSociale} {t.prenom} <small>{t.matriculeFiscal ?? ""} {t.ville ?? ""}</small>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
