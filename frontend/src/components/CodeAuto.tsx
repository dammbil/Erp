import { qs } from "../api";
import { useLoad } from "../ui";

/**
 * Champ « code » piloté par la séquence de codification (Paramétrage › Numérotation et codification) :
 * automatique (lecture seule), automatique modifiable (saisie facultative) ou manuel (saisie obligatoire).
 */
export default function CodeAuto({ sequence, value, onChange, existant, familleId, depotId, style }: {
  sequence: string; value: string | null | undefined; onChange: (v: string) => void; existant?: boolean;
  familleId?: number | null; depotId?: number | null; style?: React.CSSProperties;
}) {
  const { data } = useLoad<{ mode: string; apercu: string | null }>(`/param/sequences/apercu/${sequence}${qs({ familleId, depotId })}`, [sequence, familleId, depotId]);
  const mode = data?.mode ?? "AutomatiqueModifiable";
  const auto = mode === "Automatique";
  const placeholder = existant ? "" : mode === "Manuelle" ? "À saisir" : data?.apercu ? `Auto : ${data.apercu}` : "Automatique";
  return (
    <input value={auto && !existant ? "" : value ?? ""} placeholder={placeholder} readOnly={auto} style={style}
      title={auto ? "Code attribué automatiquement (modifiable dans Paramétrage › Numérotation et codification)" : undefined}
      className={auto ? "lecture" : undefined} onChange={(e) => onChange(e.target.value)} />
  );
}
