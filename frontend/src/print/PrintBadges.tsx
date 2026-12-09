import { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { api } from "../api";
import { BadgeRecto, BadgeVerso, DIMENSIONS } from "../components/BadgeEmploye";
import "./print.css";

/**
 * Badges des employés selon le modèle des paramètres RH.
 * ?ids=1,2,3 (RH) ou ?moi=1 (espace employé) ; &support=planche (A4, 9 ou 10 badges par page, versos en vis-à-vis pour le recto-verso)
 * ou &support=carte (un badge par page au format CR80, pour imprimante à cartes).
 */
export default function PrintBadges() {
  const [sp] = useSearchParams();
  const support = sp.get("support") === "carte" ? "carte" : "planche";
  const [d, setD] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const url = sp.get("moi") ? "/espace/badge" : `/rh/badges?ids=${sp.get("ids") ?? ""}`;
    api.get(url).then((x) => { setD(x); document.title = "Badges"; setTimeout(() => window.print(), 600); }).catch((e) => setErr(e.message));
  }, [sp]);
  if (err) return <div className="print-chargement">{err}</div>;
  if (!d) return <div className="print-chargement">Chargement…</div>;
  const m = d.modele, soc = d.societe;
  const employes: any[] = [...d.employes];
  const { l, h } = DIMENSIONS(m);
  const paysage = m.badgeOrientation === "Paysage";
  const parLigne = paysage ? 2 : 3, lignes = paysage ? 5 : 3;
  const parPage = parLigne * lignes;

  if (support === "carte") {
    return (
      <div className="badges-cartes">
        <style>{`@page { size: ${l}mm ${h}mm; margin: 0 } @media print { body { margin: 0 } }`}</style>
        <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer</button> {employes.length} badge(s) · format carte CR80</div>
        {employes.map((e) => (
          <div key={e.id}>
            <div className="badge-page-carte"><BadgeRecto e={e} m={m} societe={soc} /></div>
            {m.badgeVerso && <div className="badge-page-carte"><BadgeVerso e={e} m={m} societe={soc} /></div>}
          </div>
        ))}
      </div>
    );
  }

  const pages: any[][] = [];
  for (let i = 0; i < employes.length; i += parPage) pages.push(employes.slice(i, i + parPage));
  // Verso : chaque ligne est inversée pour tomber au dos de son recto en impression recto-verso (bord long)
  const versoOrdre = (p: any[]) => {
    const r: (any | null)[] = [];
    for (let i = 0; i < parPage; i += parLigne) {
      const ligne = Array.from({ length: parLigne }, (_, k) => p[i + k] ?? null);
      if (ligne.some(Boolean)) r.push(...ligne.reverse());
    }
    return r;
  };
  const grille = { gridTemplateColumns: `repeat(${parLigne}, ${l}mm)`, gridAutoRows: `${h}mm` };
  return (
    <div className="badges-planches">
      <style>{`@page { size: A4; margin: 10mm }`}</style>
      <div className="no-print barre-print"><button onClick={() => window.print()}>Imprimer</button> {employes.length} badge(s) · planche A4{m.badgeVerso ? " · recto-verso (bord long)" : ""}</div>
      {pages.map((p, i) => (
        <div key={i}>
          <div className="badge-planche" style={grille}>{p.map((e) => <div key={e.id} className="badge-case"><BadgeRecto e={e} m={m} societe={soc} /></div>)}</div>
          {m.badgeVerso && <div className="badge-planche" style={grille}>{versoOrdre(p).map((e, k) => <div key={k} className="badge-case">{e && <BadgeVerso e={e} m={m} societe={soc} />}</div>)}</div>}
        </div>
      ))}
    </div>
  );
}
