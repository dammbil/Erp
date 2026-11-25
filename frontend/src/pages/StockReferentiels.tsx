import { useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../api";
import { useAuth } from "../App";
import { MODES_PRIX, SUIVIS, VALORISATIONS } from "../format";
import { Erreur, Field, Info, Modal, Options, PageHeader, action, bind, invaliderListes, useListes, useLoad } from "../ui";
import { arbreFamilles } from "./Articles";
import CodeAuto from "../components/CodeAuto";

export function Familles() {
  const l = useListes();
  const { data, reload } = useLoad<any[]>("/param/familles");
  const [edit, setEdit] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const b = edit ? bind(edit, setEdit) : null;
  const arbre = arbreFamilles(data ?? []);
  const fini = () => { setEdit(null); invaliderListes(); reload(); };
  return (
    <>
      <PageHeader titre="Familles d'articles">
        <Link className="btn" to="/articles">← Articles</Link>
        <button className="btn primaire" onClick={() => { setErr(null); setEdit({ id: 0, code: "", libelle: "", parentId: null, suivi: "Aucun", gereExpiration: false, valorisation: "Cmup", modePrix: "Fixe", tauxMarge: 0, actif: true }); }}>+ Famille</button>
      </PageHeader>
      <Info>Arborescence illimitée (famille › sous-famille › …). Les valeurs par défaut (TVA, suivi, valorisation, prix, marge) sont proposées aux nouveaux articles de la famille.</Info>
      <table className="table">
        <thead><tr><th>Famille</th><th>Code</th><th>TVA</th><th>Suivi</th><th>Valorisation</th><th>Prix</th><th className="num">Marge %</th></tr></thead>
        <tbody>
          {arbre.map((f) => (
            <tr key={f.id} className={`clic ${f.actif ? "" : "inactif"}`} onClick={() => { setErr(null); setEdit(f); }}>
              <td style={{ paddingLeft: 10 + f.niveau * 22, fontWeight: f.niveau ? 400 : 600 }}>{f.niveau ? "› " : ""}{f.libelle}</td>
              <td>{f.code}</td><td>{l?.tva.find((t: any) => t.id === f.tauxTvaId)?.libelle}</td>
              <td>{SUIVIS[f.suivi]}{f.gereExpiration ? " + DLC" : ""}</td><td>{VALORISATIONS[f.valorisation]}</td><td>{MODES_PRIX[f.modePrix]}</td><td className="num">{f.tauxMarge}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {edit && b && (
        <Modal titre={edit.id ? edit.libelle : "Nouvelle famille"} onClose={() => setEdit(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Code"><CodeAuto sequence="FAM" value={edit.code} existant={edit.id > 0} familleId={edit.parentId} onChange={(v) => setEdit({ ...edit, code: v })} /></Field>
            <Field label="Libellé"><input {...b.text("libelle")} /></Field>
            <Field label="Famille parente">
              <select {...b.select("parentId")}><Options items={arbre.filter((f) => f.id !== edit.id)} label="libelleArbre" vide="(racine)" /></select>
            </Field>
            <Field label="TVA par défaut"><select {...b.select("tauxTvaId")}><Options items={l?.tva} /></select></Field>
            <Field label="Suivi par défaut"><select {...b.select("suivi", false)}>{Object.entries(SUIVIS).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
            <div className="field checks"><span>Péremption</span><label><input {...b.check("gereExpiration")} /> Date d'expiration</label></div>
            <Field label="Valorisation"><select {...b.select("valorisation", false)}>{Object.entries(VALORISATIONS).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
            <Field label="Mode de prix"><select {...b.select("modePrix", false)}>{Object.entries(MODES_PRIX).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
            <Field label="Taux de marge par défaut (%)"><input {...b.num("tauxMarge")} /></Field>
            <div className="field checks"><span>État</span><label><input {...b.check("actif")} /> Active</label></div>
          </div>
          <div className="modal-actions">
            {edit.id > 0 && <button className="btn danger" onClick={async () => { if (await action(() => api.del(`/param/familles/${edit.id}`).then(() => true), setErr, "Supprimer cette famille ?")) fini(); }}>Supprimer</button>}
            <button className="btn" onClick={() => setEdit(null)}>Annuler</button>
            <button className="btn primaire" onClick={async () => { if (await action(() => edit.id ? api.put(`/param/familles/${edit.id}`, edit) : api.post("/param/familles", edit), setErr)) fini(); }}>Enregistrer</button>
          </div>
        </Modal>
      )}
    </>
  );
}

export function Attributs() {
  const { data, reload } = useLoad<any[]>("/attributs");
  const [edit, setEdit] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const fini = () => { setEdit(null); invaliderListes(); reload(); };
  const majVal = (i: number, p: any) => setEdit({ ...edit, valeurs: edit.valeurs.map((v: any, j: number) => (j === i ? { ...v, ...p } : v)) });
  const b = edit ? bind(edit, setEdit) : null;
  return (
    <>
      <PageHeader titre="Attributs de variantes">
        <Link className="btn" to="/articles">← Articles</Link>
        <button className="btn primaire" onClick={() => { setErr(null); setEdit({ id: 0, code: "", libelle: "", ordre: (data?.length ?? 0) + 1, actif: true, valeurs: [] }); }}>+ Attribut</button>
      </PageHeader>
      <Info>Définissez librement les axes de variantes : taille, couleur, pointure, contenance, matière, parfum… puis générez les variantes depuis la fiche de l'article modèle.</Info>
      <div className="cartes-param">
        {data?.map((a) => (
          <div key={a.id} className="carte clic" onClick={() => { setErr(null); setEdit(JSON.parse(JSON.stringify(a))); }}>
            <h2>{a.libelle} <small className="aide">{a.code}</small></h2>
            <div className="puces">{a.valeurs.map((v: any) => <span key={v.id} className="puce">{v.libelle}</span>)}</div>
          </div>
        ))}
      </div>
      {edit && b && (
        <Modal titre={edit.id ? edit.libelle : "Nouvel attribut"} onClose={() => setEdit(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Code"><CodeAuto sequence="ATT" value={edit.code} existant={edit.id > 0} onChange={(v) => setEdit({ ...edit, code: v })} /></Field>
            <Field label="Libellé"><input {...b.text("libelle")} /></Field>
            <Field label="Ordre"><input {...b.num("ordre")} /></Field>
            <div className="field checks"><span>État</span><label><input {...b.check("actif")} /> Actif</label></div>
          </div>
          <h3>Valeurs</h3>
          <table className="table edit">
            <thead><tr><th>Code (suffixe du code variante)</th><th>Libellé</th><th>Ordre</th><th></th></tr></thead>
            <tbody>
              {edit.valeurs.map((v: any, i: number) => (
                <tr key={i}>
                  <td><input value={v.code} onChange={(e) => majVal(i, { code: e.target.value.toUpperCase() })} /></td>
                  <td><input value={v.libelle} onChange={(e) => majVal(i, { libelle: e.target.value })} /></td>
                  <td><input type="number" value={v.ordre} onChange={(e) => majVal(i, { ordre: Number(e.target.value) })} /></td>
                  <td><button className="btn lien" onClick={() => setEdit({ ...edit, valeurs: edit.valeurs.filter((_: any, j: number) => j !== i) })}>✕</button></td>
                </tr>
              ))}
            </tbody>
          </table>
          <button className="btn" onClick={() => setEdit({ ...edit, valeurs: [...edit.valeurs, { id: 0, code: "", libelle: "", ordre: edit.valeurs.length + 1 }] })}>+ Valeur</button>
          <div className="modal-actions">
            {edit.id > 0 && <button className="btn danger" onClick={async () => { if (await action(() => api.del(`/attributs/${edit.id}`).then(() => true), setErr, "Supprimer cet attribut ?")) fini(); }}>Supprimer</button>}
            <button className="btn" onClick={() => setEdit(null)}>Annuler</button>
            <button className="btn primaire" onClick={async () => { if (await action(() => edit.id ? api.put(`/attributs/${edit.id}`, edit) : api.post("/attributs", edit), setErr)) fini(); }}>Enregistrer</button>
          </div>
        </Modal>
      )}
    </>
  );
}

export function Depots() {
  const { user } = useAuth();
  const admin = user?.role === "Admin";
  const { data, reload } = useLoad<any[]>("/depots");
  const [edit, setEdit] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const fini = () => { setEdit(null); invaliderListes(); reload(); };
  const majZone = (i: number, p: any) => setEdit({ ...edit, zones: edit.zones.map((z: any, j: number) => (j === i ? { ...z, ...p } : z)) });
  const b = edit ? bind(edit, setEdit) : null;
  return (
    <>
      <PageHeader titre="Dépôts et zones">
        {admin && <button className="btn primaire" onClick={() => { setErr(null); setEdit({ id: 0, code: "", libelle: "", parDefaut: false, autoriserStockNegatif: false, actif: true, zones: [] }); }}>+ Dépôt</button>}
      </PageHeader>
      {!admin && <Info>Vous voyez uniquement les dépôts qui vous sont affectés.</Info>}
      <table className="table">
        <thead><tr><th>Code</th><th>Dépôt</th><th>Adresse</th><th>Responsable</th><th>Zones</th><th></th></tr></thead>
        <tbody>
          {data?.map((d) => (
            <tr key={d.id} className={`${admin ? "clic" : ""} ${d.actif ? "" : "inactif"}`} onClick={() => { if (admin) { setErr(null); setEdit(JSON.parse(JSON.stringify(d))); } }}>
              <td>{d.code}</td><td>{d.libelle} {d.parDefaut && <span className="badge b-vert">par défaut</span>}</td><td>{d.adresse}</td><td>{d.responsable}</td>
              <td>{d.zones.map((z: any) => z.code).join(", ")}</td><td>{d.autoriserStockNegatif && <span className="badge b-orange">négatif autorisé</span>}{d.location && <span className="badge b-bleu">location</span>}{d.virtuel && <span className="badge b-gris">technique</span>}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {edit && b && (
        <Modal titre={edit.id ? edit.libelle : "Nouveau dépôt"} onClose={() => setEdit(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Code"><CodeAuto sequence="DEP" value={edit.code} existant={edit.id > 0} onChange={(v) => setEdit({ ...edit, code: v })} /></Field>
            <Field label="Libellé"><input {...b.text("libelle")} /></Field>
            <Field label="Adresse" large><input {...b.text("adresse")} /></Field>
            <Field label="Responsable"><input {...b.text("responsable")} /></Field>
            <div className="field checks"><span>Options</span>
              <label><input {...b.check("parDefaut")} /> Dépôt par défaut</label>
              <label><input {...b.check("location")} /> Dépôt de location (matériel loué)</label>
              <label><input {...b.check("autoriserStockNegatif")} /> Autoriser le stock négatif</label>
              <label><input {...b.check("actif")} /> Actif</label>
            </div>
          </div>
          <h3>Zones / emplacements</h3>
          <table className="table edit">
            <thead><tr><th>Code</th><th>Libellé</th><th>Active</th><th></th></tr></thead>
            <tbody>
              {edit.zones.map((z: any, i: number) => (
                <tr key={i}>
                  <td><CodeAuto sequence="ZON" value={z.code} existant={z.id > 0} depotId={edit.id || null} onChange={(v) => majZone(i, { code: v })} /></td>
                  <td><input value={z.libelle} onChange={(e) => majZone(i, { libelle: e.target.value })} /></td>
                  <td><input type="checkbox" checked={z.actif} onChange={(e) => majZone(i, { actif: e.target.checked })} /></td>
                  <td><button className="btn lien" onClick={() => setEdit({ ...edit, zones: edit.zones.filter((_: any, j: number) => j !== i) })}>✕</button></td>
                </tr>
              ))}
            </tbody>
          </table>
          <button className="btn" onClick={() => setEdit({ ...edit, zones: [...edit.zones, { id: 0, code: "", libelle: "", actif: true }] })}>+ Zone</button>
          <div className="modal-actions">
            {edit.id > 0 && <button className="btn danger" onClick={async () => {
              const r = await action(() => api.del(`/depots/${edit.id}`).then((x) => x ?? {}), setErr, "Supprimer ce dépôt ?");
              if (r) { if (r.message) window.alert(r.message); fini(); }
            }}>Supprimer</button>}
            <button className="btn" onClick={() => setEdit(null)}>Annuler</button>
            <button className="btn primaire" onClick={async () => { if (await action(() => edit.id ? api.put(`/depots/${edit.id}`, edit) : api.post("/depots", edit), setErr)) fini(); }}>Enregistrer</button>
          </div>
        </Modal>
      )}
    </>
  );
}

export function Utilisateurs() {
  const l = useListes();
  const { data: depots } = useLoad<any[]>("/depots");
  const { data, reload } = useLoad<any[]>("/utilisateurs");
  const [edit, setEdit] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const b = edit ? bind(edit, setEdit) : null;
  const nomDepot = (id: number) => depots?.find((d) => d.id === id)?.code ?? id;
  return (
    <>
      <PageHeader titre="Utilisateurs">
        <button className="btn primaire" onClick={() => { setErr(null); setEdit({ id: 0, login: "", nomComplet: "", role: "Utilisateur", actif: true, tousDepots: false, depotIds: [], motDePasse: "" }); }}>+ Utilisateur</button>
      </PageHeader>
      <Info>Un utilisateur ne voit que les dépôts qui lui sont affectés, et uniquement les articles présents (en stock ou référencés) dans ces dépôts. Les administrateurs voient tout.</Info>
      <table className="table">
        <thead><tr><th>Identifiant</th><th>Nom</th><th>Rôle</th><th>Dépôts</th><th>État</th></tr></thead>
        <tbody>
          {data?.map((u) => (
            <tr key={u.id} className={`clic ${u.actif ? "" : "inactif"}`} onClick={() => { setErr(null); setEdit({ ...u, motDePasse: "" }); }}>
              <td>{u.login}</td><td>{u.nomComplet}</td><td>{u.role === "Admin" ? "Administrateur" : "Utilisateur"}</td>
              <td>{u.tousDepots ? <i>Tous</i> : u.depotIds.map(nomDepot).join(", ")}</td><td>{u.actif ? "Actif" : "Désactivé"}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {edit && b && (
        <Modal titre={edit.id ? edit.login : "Nouvel utilisateur"} onClose={() => setEdit(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Identifiant"><input {...b.text("login")} /></Field>
            <Field label="Nom complet"><input {...b.text("nomComplet")} /></Field>
            <Field label="Rôle"><select {...b.select("role", false)}><option value="Utilisateur">Utilisateur</option><option value="Admin">Administrateur</option></select></Field>
            <Field label={edit.id ? "Nouveau mot de passe (vide = inchangé)" : "Mot de passe"}><input type="password" {...b.text("motDePasse")} autoComplete="new-password" /></Field>
            <div className="field checks"><span>Accès</span>
              <label><input {...b.check("tousDepots")} disabled={edit.role === "Admin"} /> Tous les dépôts</label>
              <label><input {...b.check("actif")} /> Compte actif</label>
            </div>
            {!edit.tousDepots && edit.role !== "Admin" && (
              <div className="field large checks"><span>Dépôts affectés</span>
                {(depots ?? l?.depots ?? []).map((d: any) => (
                  <label key={d.id}><input type="checkbox" checked={edit.depotIds.includes(d.id)}
                    onChange={(e) => setEdit({ ...edit, depotIds: e.target.checked ? [...edit.depotIds, d.id] : edit.depotIds.filter((x: number) => x !== d.id) })} /> {d.code} — {d.libelle}</label>
                ))}
              </div>
            )}
          </div>
          <div className="modal-actions">
            <button className="btn" onClick={() => setEdit(null)}>Annuler</button>
            <button className="btn primaire" onClick={async () => {
              if (await action(() => (edit.id ? api.put(`/utilisateurs/${edit.id}`, edit) : api.post("/utilisateurs", edit)).then(() => true), setErr)) { setEdit(null); reload(); }
            }}>Enregistrer</button>
          </div>
        </Modal>
      )}
    </>
  );
}
