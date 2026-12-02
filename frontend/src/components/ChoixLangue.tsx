import { LANGUES, changerLangue, langue } from "../i18n";

/** Sélecteur de langue de l'interface (français, anglais, arabe). */
export default function ChoixLangue({ className }: { className?: string }) {
  return (
    <select data-no-i18n data-natif className={`choix-langue ${className ?? ""}`} value={langue} aria-label="Langue / Language / اللغة"
      onChange={(e) => changerLangue(e.target.value as any)}>
      {LANGUES.map((l) => <option key={l.code} value={l.code}>{l.libelle}</option>)}
    </select>
  );
}
