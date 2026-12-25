import { useLayoutEffect, useState, type ReactNode, type RefObject } from "react";
import { createPortal } from "react-dom";

/**
 * Liste de suggestions affichée au-dessus de la page (portail, position fixe) : elle n'est plus coupée par les tableaux
 * et cartes qui masquent leur débordement. Placée sous le champ, ou au-dessus s'il manque de place ; largeur min. 380 px.
 * top, bottom et right toujours fixés ici : sinon la règle .suggestions (top: 100 %, right: 0) s'applique, et la liste ouverte
 * au-dessus du champ est plaquée en bas de l'écran (hors de vue), le choix devient impossible.
 */
export default function Suggestions({ ancre, children }: { ancre: RefObject<HTMLElement | null>; children: ReactNode }) {
  const [pos, setPos] = useState<{ left: number; top?: number; bottom?: number; width: number; maxHeight: number } | null>(null);
  useLayoutEffect(() => {
    function placer() {
      const el = ancre.current;
      if (!el) return;
      const r = el.getBoundingClientRect();
      const vw = window.innerWidth, vh = window.innerHeight;
      const width = Math.min(Math.max(r.width, 380), vw - 16);
      const rtl = document.documentElement.dir === "rtl";
      let left = rtl ? r.right - width : r.left;
      left = Math.max(8, Math.min(left, vw - width - 8));
      const dessous = vh - r.bottom - 8, dessus = r.top - 8;
      if (dessous >= 220 || dessous >= dessus) setPos({ left, top: r.bottom + 2, width, maxHeight: Math.min(360, dessous) });
      else setPos({ left, bottom: vh - r.top + 2, width, maxHeight: Math.min(360, dessus) });
    }
    placer();
    window.addEventListener("scroll", placer, true);
    window.addEventListener("resize", placer);
    return () => { window.removeEventListener("scroll", placer, true); window.removeEventListener("resize", placer); };
  }, [ancre]);
  if (!pos) return null;
  return createPortal(
    <ul className="suggestions flottantes" style={{ position: "fixed", left: pos.left, right: "auto", top: pos.top ?? "auto", bottom: pos.bottom ?? "auto", width: pos.width, maxHeight: pos.maxHeight }}
      onMouseDown={(e) => e.preventDefault()}>
      {children}
    </ul>,
    document.body,
  );
}
