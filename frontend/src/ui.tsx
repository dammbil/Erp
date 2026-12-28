import { ReactNode, useCallback, useEffect, useState } from "react";
import { api } from "./api";
import { badgeClass } from "./format";

/** Charge une URL d'API et expose { data, error, loading, reload }. */
export function useLoad<T = any>(url: string | null, deps: unknown[] = []) {
  const [data, setData] = useState<T | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const reload = useCallback(() => {
    if (!url) return;
    setLoading(true);
    api.get<T>(url)
      .then((d) => { setData(d); setError(null); })
      .catch((e) => setError(e.message))
      .finally(() => setLoading(false));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [url, ...deps]);
  useEffect(reload, [reload]);
  return { data, setData, error, loading, reload };
}

let listesCache: Promise<any> | null = null;
const abonnesListes = new Set<() => void>();
export function invaliderListes() {
  listesCache = null;
  for (const recharger of abonnesListes) recharger();
}
/** Listes de référence (TVA, modes de paiement, banques…) mises en cache. */
export function useListes() {
  const [l, setL] = useState<any>(null);
  useEffect(() => {
    let actif = true;
    let revision = 0;
    const recharger = () => {
      const courant = ++revision;
      const demande = listesCache ??= api.get("/param/listes");
      demande.then((valeur) => {
        if (actif && courant === revision && listesCache === demande) setL(valeur);
      }).catch(() => { if (listesCache === demande) listesCache = null; });
    };
    abonnesListes.add(recharger);
    recharger();
    return () => { actif = false; abonnesListes.delete(recharger); };
  }, []);
  return l;
}

export function PageHeader({ titre, children }: { titre: ReactNode; children?: ReactNode }) {
  return (
    <div className="page-header">
      <h1>{titre}</h1>
      <div className="actions">{children}</div>
    </div>
  );
}

export function Erreur({ msg }: { msg?: string | null }) {
  return msg ? <div className="alerte erreur">{msg}</div> : null;
}

export function Info({ children }: { children: ReactNode }) {
  return <div className="alerte info">{children}</div>;
}

export function Badge({ statut, libelle }: { statut: string; libelle?: string }) {
  return <span className={`badge ${badgeClass(statut)}`}>{libelle ?? statut}</span>;
}

type FieldProps = { label: string; children: ReactNode; aide?: string; large?: boolean; erreur?: string | null; titre?: string };
export function Field({ label, children, aide, large, erreur, titre }: FieldProps) {
  return (
    <label className={`field${large ? " large" : ""}${erreur ? " invalide" : ""}`} title={titre}>
      <span>{label}</span>
      {children}
      {erreur ? <small className="erreur-champ" role="alert">{erreur}</small> : aide && <small>{aide}</small>}
    </label>
  );
}

/** Liaison simple formulaire ↔ objet. */
export function bind<T extends Record<string, any>>(obj: T, set: (o: T) => void) {
  return {
    text: (k: keyof T) => ({
      value: obj[k] ?? "",
      onChange: (e: any) => set({ ...obj, [k]: e.target.value }),
    }),
    num: (k: keyof T) => ({
      type: "number", step: "any",
      value: obj[k] ?? 0,
      onChange: (e: any) => set({ ...obj, [k]: e.target.value === "" ? 0 : Number(e.target.value) }),
    }),
    date: (k: keyof T) => ({
      type: "date",
      value: obj[k] ?? "",
      onChange: (e: any) => set({ ...obj, [k]: e.target.value || null }),
    }),
    check: (k: keyof T) => ({
      type: "checkbox",
      checked: !!obj[k],
      onChange: (e: any) => set({ ...obj, [k]: e.target.checked }),
    }),
    select: (k: keyof T, numeric = true) => ({
      value: obj[k] ?? "",
      onChange: (e: any) => set({ ...obj, [k]: e.target.value === "" ? null : numeric ? Number(e.target.value) : e.target.value }),
    }),
  };
}

export function Options({ items, label = "libelle", vide = "—" }: { items?: any[]; label?: string | ((x: any) => string); vide?: string | false }) {
  return (
    <>
      {vide !== false && <option value="">{vide}</option>}
      {(items ?? []).map((x) => (
        <option key={x.id} value={x.id}>{typeof label === "function" ? label(x) : x[label]}</option>
      ))}
    </>
  );
}

export function Modal({ titre, onClose, children, large }: { titre: string; onClose: () => void; children: ReactNode; large?: boolean }) {
  return (
    <div className="modal-fond" onMouseDown={onClose}>
      <div className={`modal ${large ? "modal-large" : ""}`} onMouseDown={(e) => e.stopPropagation()}>
        <div className="modal-titre">
          <h2>{titre}</h2>
          <button className="btn lien" onClick={onClose} aria-label="Fermer">✕</button>
        </div>
        {/* Le corps défile à l'intérieur de la fenêtre : titre toujours visible, boutons collés en bas */}
        <div className="modal-corps">{children}</div>
      </div>
    </div>
  );
}

export function Pagination({ page, total, taille, onPage }: { page: number; total: number; taille: number; onPage: (p: number) => void }) {
  const pages = Math.max(1, Math.ceil(total / taille));
  if (pages <= 1) return <div className="pagination">{total} élément(s)</div>;
  return (
    <div className="pagination">
      <button className="btn" disabled={page <= 1} onClick={() => onPage(page - 1)}>‹</button>
      <span>Page {page} / {pages} — {total} élément(s)</span>
      <button className="btn" disabled={page >= pages} onClick={() => onPage(page + 1)}>›</button>
    </div>
  );
}

/** Exécute une action d'API avec gestion d'erreur et confirmation optionnelle. */
export async function action<T>(fn: () => Promise<T>, setErr: (m: string | null) => void, confirmation?: string): Promise<T | undefined> {
  if (confirmation && !window.confirm(confirmation)) return undefined;
  try {
    setErr(null);
    return await fn();
  } catch (e: any) {
    setErr(e.message);
    return undefined;
  }
}

/** Ligne désignée par ?id= dans l'adresse (lien depuis une autre pièce) : classe de surbrillance et défilement jusqu'à elle. */
export function useLigneCiblee() {
  const id = Number(new URLSearchParams(window.location.search).get("id")) || null;
  useEffect(() => {
    if (!id) return;
    const t = setTimeout(() => document.querySelector("tr.selection")?.scrollIntoView({ block: "center" }), 400);
    return () => clearTimeout(t);
  }, [id]);
  return (ligneId: number) => (id === ligneId ? "selection" : "");
}
