import { useEffect, useRef, useState } from "react";
import { api, qs } from "../api";
import Suggestions from "./Suggestions";

const TAILLE = 30;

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
        const r = await api.get(`/tiers${qs({ q: v, actif: true, taille: TAILLE, type: type === "client" ? "clientOuProspect" : type })}`);
        setItems(r.items.filter((t: any) => type !== "client" || t.estClient || t.estProspect));
        setTotal(r.total ?? r.items.length); setEtat("");
      } catch (e: any) { setItems([]); setTotal(0); setEtat("erreur"); setErreur(e.message); }
    }, 200);
  }

  function choisir(x: any) {
    setErreur(null);
    // Choix suivi d'un appel (prix, tarif, fiche) : une erreur s'affiche sous le champ au lieu de passer inaperçue
    Promise.resolve().then(() => onChange(x) as unknown).catch((e: any) => setErreur(e?.message ?? String(e)));
    setQ(label === "" ? "" : `${x.code} — ${x.raisonSociale}`); setOuvert(false); }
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
      <input ref={ancre} value={q} placeholder={type === "client" ? "Rechercher un client…" : type === "fournisseur" ? "Rechercher un fournisseur…" : "Rechercher un tiers…"} onChange={(e) => chercher(e.target.value)}
        onFocus={() => chercher(q && value ? "" : q)}
        onClick={() => { if (!ouvert) chercher(q && value ? "" : q); }} onBlur={() => setTimeout(() => setOuvert(false), 150)} onKeyDown={clavier} />
      {ouvert && (items.length > 0 || etat !== "charge") && (
        <Suggestions ancre={ancre}>
          {items.map((t, i) => (
            <li key={t.id} className={i === actif ? "actif" : ""} onMouseEnter={() => setActif(i)} onMouseDown={() => choisir(t)}>
              <b>{t.code}</b> {t.raisonSociale} {t.prenom} <small>{t.matriculeFiscal ?? ""} {t.ville ?? ""}</small>
            </li>
          ))}
          {items.length === 0 && <li className="info">{etat === "erreur" ? <span className="rouge">{erreur}</span> : "Aucun tiers trouvé."}</li>}
          {total > items.length && items.length > 0 && <li className="info"><small>{items.length} sur {total} : tapez pour affiner la recherche</small></li>}
        </Suggestions>
      )}
      {erreur && etat !== "erreur" && <small className="rouge">{erreur}</small>}
    </div>
  );
}
