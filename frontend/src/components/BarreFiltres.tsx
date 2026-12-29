import { useEffect, useMemo, useRef, useState } from "react";
import { useSearchParams } from "react-router-dom";
import TierPicker from "./TierPicker";
import { api } from "../api";

/**
 * Bandeau de filtres en tête des listes (factures, bons, achats, employés…).
 * Les filtres sont gardés dans l'adresse de la page : ils restent après l'ouverture d'une fiche et le retour à la liste,
 * et une liste filtrée peut être partagée par son lien.
 */
export type Filtres = Record<string, string>;

export type ChampFiltre =
  | { type: "texte"; cle: string; label: string; placeholder?: string; large?: boolean }
  | { type: "dates"; du: string; au: string; label: string }
  | { type: "montants"; min: string; max: string; label: string }
  | { type: "tiers"; cle: string; label: string; tiers: "client" | "fournisseur" | "tous" }
  | { type: "select"; cle: string; label: string; options: [string, string][]; tous?: string }
  | { type: "case"; cle: string; label: string };

/** Filtres de la liste, lus et écrits dans l'adresse (?du=…&tierId=…). Les valeurs vides sont retirées de l'adresse. */
export function useFiltres(defauts: Filtres = {}): [Filtres, (f: Filtres) => void] {
  const [params, setParams] = useSearchParams();
  const f = useMemo(() => {
    const r: Filtres = { ...defauts };
    params.forEach((v, k) => { r[k] = v; });
    return r;
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [params]);
  const set = (n: Filtres) => {
    const p = new URLSearchParams();
    // Valeur vidée alors qu'elle a un défaut (case décochée, période effacée) : gardée vide dans l'adresse, sinon le défaut reviendrait
    Object.entries(n).forEach(([k, v]) => {
      if (v === defauts[k]) return;
      if (v !== "" && v != null) p.set(k, v);
      else if (defauts[k]) p.set(k, "");
    });
    setParams(p, { replace: true });
  };
  return [f, set];
}

/** Paramètres d'API d'une liste : filtres non vides seulement (les cases cochées valent "true"). */
export function parametres(f: Filtres, sans: string[] = []): Record<string, string> {
  const r: Record<string, string> = {};
  Object.entries(f).forEach(([k, v]) => { if (v !== "" && v != null && !sans.includes(k) && !k.endsWith("Nom")) r[k] = v; });
  return r;
}

/** Champ texte : la liste n'est rechargée qu'après une courte pause dans la frappe. */
function Texte({ valeur, onChange, placeholder }: { valeur: string; onChange: (v: string) => void; placeholder?: string }) {
  const [v, setV] = useState(valeur);
  const t = useRef<number>(undefined);
  useEffect(() => setV(valeur), [valeur]);
  return <input type="search" value={v} placeholder={placeholder} onChange={(e) => {
    const x = e.target.value; setV(x);
    window.clearTimeout(t.current); t.current = window.setTimeout(() => onChange(x), 350);
  }} />;
}

export default function BarreFiltres({ champs, f, setF, children, defauts = {} }: {
  champs: ChampFiltre[]; f: Filtres; setF: (f: Filtres) => void; children?: React.ReactNode;
  /** Valeurs par défaut (ex. période des 30 derniers jours) : non comptées comme filtres actifs, rétablies par « Effacer ». */
  defauts?: Filtres;
}) {
  const cles = champs.flatMap((c) => c.type === "dates" ? [c.du, c.au] : c.type === "montants" ? [c.min, c.max] : c.type === "tiers" ? [c.cle, c.cle + "Nom"] : [c.cle]);
  const change = (k: string) => !!f[k] && f[k] !== defauts[k];
  const actifs = champs.filter((c) => c.type === "dates" ? change(c.du) || change(c.au) : c.type === "montants" ? change(c.min) || change(c.max) : change(c.cle)).length;
  const maj = (k: string, v: string) => setF({ ...f, [k]: v });
  // Client / fournisseur reçu par un lien (?fournisseurId=12) : son nom est retrouvé pour l'afficher dans le champ
  const aNommer = champs.filter((c): c is Extract<ChampFiltre, { type: "tiers" }> => c.type === "tiers" && !!f[c.cle] && !f[c.cle + "Nom"]).map((c) => c.cle).join(",");
  useEffect(() => {
    if (!aNommer) return;
    let annule = false;
    (async () => {
      const n = { ...f };
      for (const cle of aNommer.split(",")) {
        try { const r = await api.get(`/tiers/${f[cle]}`); n[cle + "Nom"] = `${r.tier.code} — ${r.tier.raisonSociale}`; }
        catch { n[cle + "Nom"] = `#${f[cle]}`; }
      }
      if (!annule) setF(n);
    })();
    return () => { annule = true; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [aNommer]);
  return (
    <div className="barre-filtres">
      {champs.map((c) => {
        switch (c.type) {
          case "texte":
            return <label key={c.cle} className={`filtre${c.large ? " large" : ""}`}><span>{c.label}</span><Texte valeur={f[c.cle] ?? ""} placeholder={c.placeholder} onChange={(v) => maj(c.cle, v)} /></label>;
          case "dates":
            return (
              <div key={c.du} className="filtre plage"><span>{c.label}</span>
                <div><input type="date" aria-label={`${c.label} : du`} value={f[c.du] ?? ""} max={f[c.au] || undefined} onChange={(e) => maj(c.du, e.target.value)} />
                  <i>→</i>
                  <input type="date" aria-label={`${c.label} : au`} value={f[c.au] ?? ""} min={f[c.du] || undefined} onChange={(e) => maj(c.au, e.target.value)} /></div>
              </div>
            );
          case "montants":
            return (
              <div key={c.min} className="filtre plage"><span>{c.label}</span>
                <div><input type="number" step="any" min={0} placeholder="min" aria-label={`${c.label} : minimum`} value={f[c.min] ?? ""} onChange={(e) => maj(c.min, e.target.value)} />
                  <i>→</i>
                  <input type="number" step="any" min={0} placeholder="max" aria-label={`${c.label} : maximum`} value={f[c.max] ?? ""} onChange={(e) => maj(c.max, e.target.value)} /></div>
              </div>
            );
          case "tiers":
            return (
              <div key={c.cle} className="filtre tiers"><span>{c.label}</span>
                <div className="filtre-tiers">
                  <TierPicker type={c.tiers === "tous" ? "" : c.tiers} value={f[c.cle] ? Number(f[c.cle]) : null} label={f[c.cle + "Nom"] ?? ""}
                    onChange={(t) => setF({ ...f, [c.cle]: t ? String(t.id) : "", [c.cle + "Nom"]: t ? `${t.code} — ${t.raisonSociale}` : "" })} />
                  {f[c.cle] && <button type="button" className="btn lien" aria-label="Retirer" onClick={() => setF({ ...f, [c.cle]: "", [c.cle + "Nom"]: "" })}>✕</button>}
                </div>
              </div>
            );
          case "select":
            return (
              <label key={c.cle} className="filtre"><span>{c.label}</span>
                <select value={f[c.cle] ?? ""} onChange={(e) => maj(c.cle, e.target.value)}>
                  <option value="">{c.tous ?? "Tous"}</option>
                  {c.options.map(([v, l]) => <option key={v} value={v}>{l}</option>)}
                </select>
              </label>
            );
          case "case":
            return <label key={c.cle} className="filtre case"><input type="checkbox" checked={f[c.cle] === "true"} onChange={(e) => maj(c.cle, e.target.checked ? "true" : "")} /> {c.label}</label>;
        }
      })}
      {children}
      {actifs > 0 && (
        <button type="button" className="btn lien filtre-effacer" onClick={() => { const n = { ...f }; cles.forEach((k) => { n[k] = defauts[k] ?? ""; }); setF(n); }}>
          Effacer les filtres ({actifs})
        </button>
      )}
    </div>
  );
}

/** Ligne de synthèse des lignes retenues par les filtres d'un journal (le solde, lui, reste celui de tout le journal). */
export function SyntheseSelection({ n, entrees, sorties, libelles = ["Entrées", "Sorties"], format }: {
  n: number; entrees: number; sorties: number; libelles?: [string, string]; format: (v: number) => string;
}) {
  return (
    <p className="synthese-filtre">
      <b>Sélection : {n} ligne(s)</b> · {libelles[0]} {format(entrees)} · {libelles[1]} {format(sorties)} · Écart {format(entrees - sorties)}
      <span className="aide"> — la colonne Solde reste le solde réel, toutes lignes comprises.</span>
    </p>
  );
}
