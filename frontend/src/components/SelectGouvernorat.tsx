import { GOUVERNORATS } from "../pays";

/** Liste des 12 gouvernorats jordaniens ; une valeur saisie auparavant hors liste reste proposée. */
export default function SelectGouvernorat({ value, onChange }: { value?: string | null; onChange: (v: string | null) => void }) {
  const connu = !value || GOUVERNORATS.some((g) => g[1] === value || g[0] === value);
  return (
    <select value={value ?? ""} onChange={(e) => onChange(e.target.value || null)}>
      <option value="">—</option>
      {GOUVERNORATS.map(([c, n, a]) => <option key={c} value={n}>{n} — {a} ({c})</option>)}
      {!connu && <option value={value!}>{value}</option>}
    </select>
  );
}
