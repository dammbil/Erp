import { useState } from "react";
import { api, qs } from "../api";
import { money } from "../format";
import { Erreur, Field, Modal, Options, PageHeader, action, bind, useListes, useLoad } from "../ui";

export default function Articles() {
  const [q, setQ] = useState("");
  const [type, setType] = useState("");
  const { data, error, reload } = useLoad<any[]>(`/articles${qs({ q, type })}`);
  const [edit, setEdit] = useState<any>(null);
  const l = useListes();
  return (
    <>
      <PageHeader titre="Articles & prestations">
        <button className="btn primaire" onClick={() => setEdit({ id: 0, code: "", designation: "", type: "Article", prixVenteHt: 0, prixAchatHt: 0, actif: true,
          tauxTvaId: l?.tva.find((t: any) => t.parDefaut)?.id ?? l?.tva[0]?.id })}>+ Nouveau</button>
      </PageHeader>
      <div className="filtres">
        <input placeholder="Code ou désignation…" value={q} onChange={(e) => setQ(e.target.value)} />
        <select value={type} onChange={(e) => setType(e.target.value)}>
          <option value="">Tous</option><option value="Article">Articles</option><option value="Prestation">Prestations</option>
        </select>
      </div>
      <Erreur msg={error} />
      <table className="table">
        <thead><tr><th>Code</th><th>Désignation</th><th>Type</th><th>Famille</th><th>Unité</th><th className="num">Prix HT</th><th>TVA</th><th className="num">Prix TTC</th></tr></thead>
        <tbody>
          {data?.map((a) => (
            <tr key={a.id} className={a.actif ? "clic" : "clic inactif"} onClick={() => setEdit(a)}>
              <td>{a.code}</td><td>{a.designation}</td><td>{a.type === "Prestation" ? "Prestation" : "Article"}</td>
              <td>{a.famille?.libelle}</td><td>{a.unite?.code}</td>
              <td className="num">{money(a.prixVenteHt)}</td><td>{a.tauxTva?.taux} %</td>
              <td className="num">{money(a.prixVenteHt * (1 + (a.tauxTva?.taux ?? 0) / 100))}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {edit && <ArticleForm article={edit} listes={l} onClose={() => setEdit(null)} onSaved={() => { setEdit(null); reload(); }} />}
    </>
  );
}

function ArticleForm({ article, listes, onClose, onSaved }: { article: any; listes: any; onClose: () => void; onSaved: () => void }) {
  const [a, setA] = useState<any>(article);
  const [err, setErr] = useState<string | null>(null);
  const b = bind(a, setA);
  const taux = listes?.tva.find((t: any) => t.id === a.tauxTvaId)?.taux ?? 0;
  async function save() {
    if (await action(() => (a.id ? api.put(`/articles/${a.id}`, a) : api.post("/articles", a)), setErr)) onSaved();
  }
  async function del() {
    if (await action(() => api.del(`/articles/${a.id}`).then((r) => r ?? {}), setErr, "Supprimer cet article ?")) onSaved();
  }
  return (
    <Modal titre={a.id ? a.code : "Nouvel article / prestation"} onClose={onClose}>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Code *"><input {...b.text("code")} /></Field>
        <Field label="Type">
          <select {...b.select("type", false)}><option value="Article">Article</option><option value="Prestation">Prestation de service</option></select>
        </Field>
        <Field label="Désignation *" large><input {...b.text("designation")} /></Field>
        <Field label="Famille">
          <select value={a.familleId ?? ""} onChange={(e) => {
            const f = listes?.familles.find((x: any) => x.id === Number(e.target.value));
            setA({ ...a, familleId: f?.id ?? null, tauxTvaId: f?.tauxTvaId ?? a.tauxTvaId });
          }}><Options items={listes?.familles} /></select>
        </Field>
        <Field label="Unité"><select {...b.select("uniteId")}><Options items={listes?.unites} label={(u) => `${u.code} — ${u.libelle}`} /></select></Field>
        <Field label="Prix de vente HT"><input {...b.num("prixVenteHt")} /></Field>
        <Field label="TVA"><select {...b.select("tauxTvaId")}><Options items={listes?.tva} vide={false} /></select></Field>
        <Field label="Prix de vente TTC" aide="Saisir le TTC recalcule le HT">
          <input type="number" step="any" value={Math.round(a.prixVenteHt * (1 + taux / 100) * 1000) / 1000}
            onChange={(e) => setA({ ...a, prixVenteHt: Math.round((Number(e.target.value) / (1 + taux / 100)) * 1000) / 1000 })} />
        </Field>
        <Field label="Prix d'achat HT"><input {...b.num("prixAchatHt")} /></Field>
        <Field label="Description" large><textarea {...b.text("description")} /></Field>
        <div className="field checks"><span>État</span><label><input {...b.check("actif")} /> Actif</label></div>
      </div>
      <div className="modal-actions">
        {a.id > 0 && <button className="btn danger" onClick={del}>Supprimer</button>}
        <button className="btn" onClick={onClose}>Annuler</button>
        <button className="btn primaire" onClick={save}>Enregistrer</button>
      </div>
    </Modal>
  );
}
