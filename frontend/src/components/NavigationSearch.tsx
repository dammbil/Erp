import { useEffect, useId, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import { t } from "../i18n";
import Icone from "./Icone";

export type NavigationItem = { to: string; label: string; module: string; icon: string };
const normalize = (value: string) => value.normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLocaleLowerCase();

/** Recherche locale des pages autorisées. Aucun appel de recherche métier. */
export default function NavigationSearch({ items, onClose }: { items: NavigationItem[]; onClose: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null);
  const input = useRef<HTMLInputElement>(null);
  const list = useRef<HTMLDivElement>(null);
  const id = useId();
  const [query, setQuery] = useState("");
  const [selected, setSelected] = useState(0);
  const navigate = useNavigate();
  const words = normalize(query).split(/\s+/).filter(Boolean);
  const results = items.filter((item) => words.every((word) => normalize(`${item.label} ${item.module} ${t(item.label)} ${t(item.module)}`).includes(word))).slice(0, 30);
  const active = Math.min(selected, Math.max(0, results.length - 1));

  useEffect(() => {
    const previous = document.activeElement as HTMLElement | null;
    const element = dialog.current;
    element?.showModal();
    input.current?.focus();
    return () => { element?.close(); previous?.focus(); };
  }, []);
  useEffect(() => { list.current?.children[active]?.scrollIntoView({ block: "nearest" }); }, [active, query]);

  function open(item: NavigationItem) { navigate(item.to); onClose(); }

  return (
    <dialog ref={dialog} className="nav-search-dialog" aria-labelledby={`${id}-title`} onCancel={(e) => { e.preventDefault(); onClose(); }} onClick={(e) => { if (e.target === e.currentTarget) onClose(); }}>
      <div className="nav-search-body">
        <div className="nav-search-heading"><h2 id={`${id}-title`}>Rechercher une page</h2><button type="button" className="icon-button" onClick={onClose} aria-label="Fermer la recherche"><Icone nom="fermer" /></button></div>
        <div className="nav-search-input"><Icone nom="recherche" /><input ref={input} value={query} onChange={(e) => { setQuery(e.target.value); setSelected(0); }} placeholder="Factures, clients, stock…" aria-label="Rechercher dans les modules" role="combobox" aria-expanded="true" aria-autocomplete="list" aria-controls={`${id}-results`} aria-activedescendant={results.length ? `${id}-result-${active}` : undefined}
          onKeyDown={(e) => {
            if (e.key === "ArrowDown") { e.preventDefault(); setSelected(results.length ? (active + 1) % results.length : 0); }
            if (e.key === "ArrowUp") { e.preventDefault(); setSelected(results.length ? (active - 1 + results.length) % results.length : 0); }
            if (e.key === "Enter" && results[active]) { e.preventDefault(); open(results[active]); }
          }} /></div>
        <div className="nav-search-caption">{query ? "Résultats de recherche" : "Accès rapide aux modules"}</div>
        <div ref={list} id={`${id}-results`} className="nav-search-results" role="listbox" aria-label="Pages disponibles">
          {results.map((item, index) => <button key={item.to} id={`${id}-result-${index}`} type="button" role="option" tabIndex={-1} aria-selected={index === active} className={`nav-search-result${index === active ? " selected" : ""}`} onMouseEnter={() => setSelected(index)} onClick={() => open(item)}>
            <span className="nav-search-icon"><Icone nom={item.icon} /></span><span className="nav-search-result-text"><strong>{item.label}</strong><small>{item.module}</small></span><Icone nom="chevron" />
          </button>)}
        </div>
        {results.length === 0 && <div className="nav-search-empty" role="status"><Icone nom="recherche" /><strong>Aucune page trouvée</strong><span>Essayez un autre mot-clé.</span></div>}
        <div className="nav-search-footer"><span><kbd>↑</kbd> <kbd>↓</kbd> <span>Parcourir</span></span><span><kbd>↵</kbd> <span>Ouvrir</span></span><span><kbd>Esc</kbd> <span>Fermer</span></span></div>
      </div>
    </dialog>
  );
}
