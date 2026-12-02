import { useEffect, useState } from "react";
import { api } from "../api";
import { useListes } from "../ui";

export type NatureCompte = "Actif" | "Passif" | "CapitauxPropres" | "Charge" | "Produit";
type Choix = { code: string; libelle: string; libelleArabe: string | null; nature: NatureCompte };

const CLASSES_TN: Record<string, string> = {
  "1": "Classe 1 — Capitaux propres et passifs non courants", "2": "Classe 2 — Actifs non courants", "3": "Classe 3 — Stocks",
  "4": "Classe 4 — Tiers", "5": "Classe 5 — Financiers", "6": "Classe 6 — Charges", "7": "Classe 7 — Produits",
};
const CLASSES_JO: Record<string, string> = {
  "1": "1 — Actifs", "2": "2 — Passifs", "3": "3 — Capitaux propres", "4": "4 — Produits", "5": "5 — Charges",
};

let cache: Promise<Choix[]> | null = null;
/** Comptes imputables du plan, chargés une fois (liste vide si la comptabilité est désactivée). */
export function invaliderComptes() { cache = null; }
function charger(): Promise<Choix[]> {
  cache ??= api.get<Choix[]>("/comptabilite/plan/choix").catch(() => { cache = null; return []; });
  return cache;
}

export function useComptes() {
  const [c, setC] = useState<Choix[] | null>(null);
  useEffect(() => { let vivant = true; charger().then((x) => { if (vivant) setC(x); }); return () => { vivant = false; }; }, []);
  return c;
}

/**
 * Liste déroulante des comptes du plan comptable, groupés par classe et filtrés par nature.
 * Option vide = compte par défaut (indiqué par `defaut`). Un compte enregistré hors plan reste affiché, signalé.
 * Sans comptabilité générale active, un simple champ texte.
 */
export default function CompteSelect({ value, onChange, natures, defaut, disabled, id }: {
  value: string | null | undefined; onChange: (v: string | null) => void; natures?: NatureCompte[]; defaut?: string; disabled?: boolean; id?: string;
}) {
  const l = useListes();
  const comptes = useComptes();
  const actif = !!l?.parametres?.comptabiliteActive;
  if (!actif || (comptes && comptes.length === 0))
    return <input id={id} value={value ?? ""} disabled={disabled} placeholder={defaut} onChange={(e) => onChange(e.target.value.trim() || null)} />;
  const liste = (comptes ?? []).filter((c) => !natures || natures.includes(c.nature));
  const jo = (comptes ?? []).some((c) => c.code === "1221");
  const classes = jo ? CLASSES_JO : CLASSES_TN;
  const groupes = new Map<string, Choix[]>();
  for (const c of liste) { const k = c.code[0]; groupes.set(k, [...(groupes.get(k) ?? []), c]); }
  const horsPlan = value && comptes && !liste.some((c) => c.code === value);
  return (
    <select id={id} className="compte-select" value={value ?? ""} disabled={disabled || !comptes} onChange={(e) => onChange(e.target.value || null)}>
      <option value="">{defaut ? `Par défaut (${defaut})` : "—"}</option>
      {horsPlan && <option value={value!}>{value} — hors plan ou autre nature</option>}
      {[...groupes.entries()].sort(([a], [b]) => a.localeCompare(b)).map(([k, cs]) => (
        <optgroup key={k} label={classes[k] ?? `Classe ${k}`}>
          {cs.map((c) => <option key={c.code} value={c.code}>{c.code} — {c.libelle}</option>)}
        </optgroup>
      ))}
    </select>
  );
}
