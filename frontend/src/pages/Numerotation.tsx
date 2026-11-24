import { useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../api";
import { Erreur, Info, PageHeader, action, invaliderListes, useLoad } from "../ui";

const MODES: Record<string, string> = {
  Automatique: "Automatique (non modifiable)",
  AutomatiqueModifiable: "Automatique, modifiable à la saisie",
  Manuelle: "Saisie manuelle obligatoire",
};

const EXEMPLES: Record<string, string> = { FAM: "INF", FAMR: "IT", DEP: "D01" };

/** Aperçu local d'un format (mêmes règles que le serveur). */
function formater(s: any, n: number) {
  const d = new Date();
  let r = String(s.format ?? "")
    .replaceAll("{FAMR}", EXEMPLES.FAMR).replaceAll("{FAM}", EXEMPLES.FAM).replaceAll("{DEP}", EXEMPLES.DEP)
    .replaceAll("{P}", s.prefixe ?? "").replaceAll("{AAAA}", String(d.getFullYear())).replaceAll("{AA}", String(d.getFullYear() % 100).padStart(2, "0"))
    .replaceAll("{MM}", String(d.getMonth() + 1).padStart(2, "0"));
  const m = r.match(/\{N(?::(\d+))?\}/);
  if (m) r = r.replace(m[0], String(n).padStart(m[1] ? Number(m[1]) : 1, "0"));
  return s.majuscules ? r.toUpperCase() : r;
}

function Ligne({ s, onSaved }: { s: any; onSaved: () => void }) {
  const [x, setX] = useState<any>(s);
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState(false);
  const modifie = JSON.stringify(x) !== JSON.stringify(s);
  const code = x.groupe === "Code";
  const groupe = /\{(FAMR|FAM|DEP)\}/.test(x.format ?? "") || ["ZON", "FAM"].includes(x.code);
  const maj = (v: any) => { setX({ ...x, ...v }); setOk(false); };
  async function save() {
    if (await action(() => api.put(`/param/sequences/${x.id}`, x), setErr)) { setOk(true); onSaved(); }
  }
  return (
    <>
      <tr className={modifie ? "modifie" : ""}>
        <td><b>{x.libelle}</b><br /><small className="aide">{x.code}</small></td>
        {code && <td><select value={x.mode} onChange={(e) => maj({ mode: e.target.value })}>{Object.entries(MODES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></td>}
        <td><input value={x.prefixe} style={{ width: 70 }} onChange={(e) => maj({ prefixe: e.target.value })} disabled={code && x.mode === "Manuelle"} /></td>
        <td><input value={x.format} style={{ width: 150 }} onChange={(e) => maj({ format: e.target.value })} disabled={code && x.mode === "Manuelle"} /></td>
        <td><input type="number" min={1} value={x.prochainNumero} style={{ width: 80 }} onChange={(e) => maj({ prochainNumero: Number(e.target.value) })} disabled={code && x.mode === "Manuelle"} /></td>
        <td>
          {!code && <label><input type="checkbox" checked={x.razAnnuelle} onChange={(e) => maj({ razAnnuelle: e.target.checked })} /> RAZ annuelle</label>}
          {code && <label title="Majuscules"><input type="checkbox" checked={x.majuscules} onChange={(e) => maj({ majuscules: e.target.checked })} /> Majuscules</label>}
          {groupe && <label title="Un compteur par famille / dépôt"><br /><input type="checkbox" checked={x.compteurParGroupe} onChange={(e) => maj({ compteurParGroupe: e.target.checked })} /> Compteur par {x.format.includes("{DEP}") || x.code === "ZON" ? "dépôt" : x.code === "FAM" ? "famille parente" : "famille"}</label>}
        </td>
        <td><code>{code && x.mode === "Manuelle" ? "—" : formater(x, x.prochainNumero)}</code></td>
        <td>
          {modifie && <button className="btn primaire petit" onClick={save}>Enregistrer</button>}
          {ok && !modifie && <span className="vert">✔</span>}
          {x.compteurParGroupe && !modifie && <button className="btn petit" title="Recommencer à 1 pour chaque famille / dépôt"
            onClick={async () => { const r = await action(() => api.post(`/param/sequences/${x.id}/raz-groupes`), setErr, "Remettre à zéro les compteurs par groupe ? Les codes déjà attribués sont conservés et ne seront pas réutilisés."); if (r) setOk(true); }}>RAZ groupes</button>}
        </td>
      </tr>
      {err && <tr><td colSpan={8}><Erreur msg={err} /></td></tr>}
    </>
  );
}

function CodificationTiers() {
  const { data: p, setData } = useLoad<any>("/param/generaux");
  const [err, setErr] = useState<string | null>(null);
  if (!p) return null;
  const changer = async (v: string) => {
    const r = await action(() => api.put("/param/generaux", { ...p, codificationTiers: v }), setErr);
    if (r) { setData(r); invaliderListes(); }
  };
  return (
    <div className="carte">
      <Erreur msg={err} />
      <b>Codification des tiers</b> — un tiers est enregistré une seule fois, même s'il est à la fois client, fournisseur et prospect.
      <div className="field checks" style={{ marginTop: 6 }}>
        <label><input type="radio" checked={p.codificationTiers === "Unique"} onChange={() => changer("Unique")} /> Code unique pour tous les tiers (séquence « Tiers »)</label>
        <label><input type="radio" checked={p.codificationTiers === "ParRole"} onChange={() => changer("ParRole")} /> Code selon le rôle principal à la création : client, sinon prospect, sinon fournisseur (le code ne change plus ensuite)</label>
      </div>
    </div>
  );
}

export default function Numerotation() {
  const { data, reload, error } = useLoad<any[]>("/param/sequences");
  const pieces = data?.filter((s) => s.groupe === "Piece") ?? [];
  const codes = data?.filter((s) => s.groupe === "Code") ?? [];
  return (
    <>
      <PageHeader titre="Numérotation et codification"><Link className="btn" to="/parametrage">← Paramétrage</Link></PageHeader>
      <Erreur msg={error} />
      <Info>
        Jetons du format : <code>{"{P}"}</code> préfixe · <code>{"{AAAA}"}</code> année · <code>{"{AA}"}</code> année sur 2 chiffres · <code>{"{MM}"}</code> mois ·
        <code>{" {N:5}"}</code> numéro sur 5 chiffres · <code>{"{FAM}"}</code> code de la famille (articles, sous-familles) · <code>{"{FAMR}"}</code> famille racine ·
        <code>{" {DEP}"}</code> code du dépôt (zones). Exemple : <code>{"{FAM}-{N:4}"}</code> avec « compteur par famille » donne INF-0001, INF-0002, BUR-0001…
        Les numéros déjà utilisés (codes saisis à la main, reprise de données) sont sautés automatiquement.
      </Info>
      <h2>Codes des fiches</h2>
      <CodificationTiers />
      <table className="table">
        <thead><tr><th>Fiche</th><th>Mode</th><th>Préfixe</th><th>Format</th><th>Prochain n°</th><th>Options</th><th>Prochain code</th><th></th></tr></thead>
        <tbody>{codes.map((s) => <Ligne key={`${s.id}-${s.prochainNumero}`} s={s} onSaved={reload} />)}</tbody>
      </table>
      <h2>Numérotation des pièces</h2>
      <p className="aide">Les pièces (factures, bons, règlements…) sont toujours numérotées automatiquement à la validation, sans trou.</p>
      <table className="table">
        <thead><tr><th>Pièce</th><th>Préfixe</th><th>Format</th><th>Prochain n°</th><th>Options</th><th>Prochain numéro</th><th></th></tr></thead>
        <tbody>{pieces.map((s) => <Ligne key={`${s.id}-${s.prochainNumero}`} s={s} onSaved={reload} />)}</tbody>
      </table>
    </>
  );
}
