import { useState } from "react";
import { api } from "../api";
import { useAuth } from "../App";
import { Badge, Erreur, Field, Info, Modal, Options, PageHeader, action, bind, useListes, useLoad } from "../ui";

const ACTIONS: [string, string][] = [["lire", "Lecture"], ["creer", "Création"], ["modifier", "Modification"], ["supprimer", "Suppression"]];
const CLE_ACTION: Record<string, string> = { lire: "Lire", creer: "Creer", modifier: "Modifier", supprimer: "Supprimer" };

/** Utilisateurs (compte, profil de droits, dépôts) et profils de droits par module. */
export function Utilisateurs() {
  const { user } = useAuth();
  const [onglet, setOnglet] = useState<"utilisateurs" | "profils">("utilisateurs");
  return (
    <>
      <PageHeader titre="Utilisateurs et droits" />
      <div className="onglets">
        <button className={onglet === "utilisateurs" ? "actif" : ""} onClick={() => setOnglet("utilisateurs")}>Utilisateurs</button>
        <button className={onglet === "profils" ? "actif" : ""} onClick={() => setOnglet("profils")}>Profils de droits</button>
      </div>
      {onglet === "utilisateurs" ? <ListeUtilisateurs /> : <Profils admin={user?.role === "Admin"} />}
    </>
  );
}

function ListeUtilisateurs() {
  const l = useListes();
  const { data: depots } = useLoad<any[]>("/depots");
  const { data: profils } = useLoad<any[]>("/profils");
  const { data, reload } = useLoad<any[]>("/utilisateurs");
  const [edit, setEdit] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const b = edit ? bind(edit, setEdit) : null;
  const listeDepots = depots ?? l?.depots ?? [];
  const nomDepot = (id: number) => listeDepots.find((d: any) => d.id === id)?.code ?? id;
  return (
    <>
      <div className="actions" style={{ justifyContent: "flex-end" }}>
        <button className="btn primaire d-creer" onClick={() => { setErr(null); setEdit({ id: 0, login: "", nomComplet: "", role: "Utilisateur", actif: true, tousDepots: false, depotIds: [], motDePasse: "", profilId: profils?.[0]?.id ?? null }); }}>+ Utilisateur</button>
      </div>
      <Info>Les droits de chaque utilisateur viennent de son profil (lecture, création, modification, suppression par module) ; les administrateurs ont tous les droits. Un utilisateur ne voit en outre que les dépôts qui lui sont affectés et les articles présents dans ces dépôts.</Info>
      <table className="table">
        <thead><tr><th>Identifiant</th><th>Nom</th><th>Rôle / profil</th><th>Dépôts</th><th>État</th></tr></thead>
        <tbody>
          {data?.map((u) => (
            <tr key={u.id} className={`clic ${u.actif ? "" : "inactif"}`} onClick={() => { setErr(null); setEdit({ ...u, motDePasse: "" }); }}>
              <td>{u.login}</td><td>{u.nomComplet}</td>
              <td>{u.role === "Admin" ? <span className="badge b-bleu">Administrateur</span> : u.profil ?? <span className="badge b-orange">sans profil</span>}</td>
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
            <Field label="Rôle"><select {...b.select("role", false)}><option value="Utilisateur">Utilisateur</option><option value="Admin">Administrateur (tous les droits)</option></select></Field>
            {edit.role !== "Admin" && <Field label="Profil de droits *"><select {...b.select("profilId")}><Options items={profils ?? undefined} label="nom" vide="Choisir…" /></select></Field>}
            <Field label={edit.id ? "Nouveau mot de passe (vide = inchangé)" : "Mot de passe"}><input type="password" {...b.text("motDePasse")} autoComplete="new-password" /></Field>
            <div className="field checks"><span>Accès</span>
              <label><input {...b.check("tousDepots")} disabled={edit.role === "Admin"} /> Tous les dépôts</label>
              <label><input {...b.check("actif")} /> Compte actif</label>
            </div>
            {!edit.tousDepots && edit.role !== "Admin" && (
              <ChoixDepots depots={listeDepots} valeur={edit.depotIds} onChange={(depotIds) => setEdit({ ...edit, depotIds })} />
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

function Profils({ admin }: { admin: boolean }) {
  const { data: modules } = useLoad<any[]>("/profils/modules");
  const { data: profils, reload } = useLoad<any[]>("/profils");
  const [edit, setEdit] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);

  const ouvrir = (p: any) => {
    setErr(null);
    const d: Record<string, any> = {};
    for (const m of modules ?? []) {
      const x = p?.droits?.find((y: any) => y.module === m.code);
      d[m.code] = { lire: !!x?.lire, creer: !!x?.creer, modifier: !!x?.modifier, supprimer: !!x?.supprimer };
    }
    setEdit({ id: p?.id ?? 0, nom: p?.nom ?? "", description: p?.description ?? "", d });
  };
  const possible = (m: any, a: string) => m.actions.includes(CLE_ACTION[a]);
  const basculer = (code: string, a: string, v: boolean) => setEdit((e: any) => {
    const x = { ...e.d[code], [a]: v };
    if (a !== "lire" && v) x.lire = true;                       // écrire suppose de lire
    if (a === "lire" && !v) { x.creer = false; x.modifier = false; x.supprimer = false; }
    return { ...e, d: { ...e.d, [code]: x } };
  });
  const colonne = (a: string, v: boolean) => (modules ?? []).filter((m) => m.actif || inactifs).forEach((m) => possible(m, a) && basculer(m.code, a, v));
  const ligne = (m: any, v: boolean) => ACTIONS.forEach(([a]) => possible(m, a) && basculer(m.code, a, v));

  async function enregistrer() {
    const saisie = { nom: edit.nom, description: edit.description,
      droits: Object.entries(edit.d).map(([module, x]: any) => ({ module, ...x })) };
    if (await action(() => (edit.id ? api.put(`/profils/${edit.id}`, saisie) : api.post("/profils", saisie)).then(() => true), setErr)) { setEdit(null); reload(); }
  }

  const [inactifs, setInactifs] = useState(false);
  const affiches = (modules ?? []).filter((m) => m.actif || inactifs);
  const groupes = [...new Set(affiches.map((m) => m.groupe))];
  const nbInactifs = (modules ?? []).filter((m) => !m.actif).length;
  return (
    <>
      <div className="actions" style={{ justifyContent: "flex-end" }}>
        {admin && <button className="btn primaire" onClick={() => ouvrir(null)}>+ Profil</button>}
      </div>
      <Info>Un profil regroupe les droits par module : lecture, création, modification (y compris valider, annuler, clôturer) et suppression. Les profils sont gérés par les administrateurs ; une modification s'applique immédiatement aux utilisateurs concernés.</Info>
      <table className="table">
        <thead><tr><th>Profil</th><th>Description</th><th>Modules accessibles</th><th className="num">Utilisateurs</th><th></th></tr></thead>
        <tbody>
          {profils?.map((p) => (
            <tr key={p.id} className={admin ? "clic" : ""} onClick={() => admin && ouvrir(p)}>
              <td><b>{p.nom}</b></td><td>{p.description}</td>
              <td>{p.droits.length}</td><td className="num">{p.nbUtilisateurs}</td>
              <td>{admin && <button className="btn petit" onClick={(e) => { e.stopPropagation(); ouvrir({ ...p, id: 0, nom: `${p.nom} (copie)` }); }}>Dupliquer</button>}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {edit && (
        <Modal titre={edit.id ? `Profil ${edit.nom}` : "Nouveau profil"} onClose={() => setEdit(null)} large>
          <Erreur msg={err} />
          <div className="form-grille">
            <Field label="Nom *"><input value={edit.nom} onChange={(e) => setEdit({ ...edit, nom: e.target.value })} /></Field>
            <Field label="Description" large><input value={edit.description} onChange={(e) => setEdit({ ...edit, description: e.target.value })} /></Field>
          </div>
          {nbInactifs > 0 && (
            <div className="filtres" style={{ marginTop: 10 }}>
              <label><input type="checkbox" checked={inactifs} onChange={(e) => setInactifs(e.target.checked)} /> Afficher aussi les {nbInactifs} module(s) désactivé(s)</label>
              <span className="aide">Les modules s'activent dans Administration › Modules ; leurs droits peuvent être préparés à l'avance.</span>
            </div>
          )}
          <table className="table droits">
            <thead>
              <tr><th>Module</th>{ACTIONS.map(([a, lib]) => (
                <th key={a} className="centre">{lib}<br />
                  <small><a href="#" onClick={(e) => { e.preventDefault(); colonne(a, true); }}>tout</a> · <a href="#" onClick={(e) => { e.preventDefault(); colonne(a, false); }}>aucun</a></small>
                </th>))}<th></th></tr>
            </thead>
            <tbody>
              {groupes.map((g) => [
                <tr key={g} className="groupe-ligne"><td colSpan={6}><b>{g}</b></td></tr>,
                ...affiches.filter((m) => m.groupe === g).map((m) => (
                  <tr key={m.code} className={m.actif ? "" : "inactif"}>
                    <td>{m.libelle}{m.activable && (m.actif ? <small className="aide"> · module activable</small> : <> <Badge statut="Annule" libelle="Désactivé" /></>)}</td>
                    {ACTIONS.map(([a]) => (
                      <td key={a} className="centre">{possible(m, a)
                        ? <input type="checkbox" checked={edit.d[m.code][a]} onChange={(e) => basculer(m.code, a, e.target.checked)} />
                        : <span className="aide">—</span>}</td>
                    ))}
                    <td><small><a href="#" onClick={(e) => { e.preventDefault(); ligne(m, true); }}>tout</a> · <a href="#" onClick={(e) => { e.preventDefault(); ligne(m, false); }}>aucun</a></small></td>
                  </tr>
                )),
              ])}
            </tbody>
          </table>
          <div className="modal-actions">
            {edit.id > 0 && <button className="btn danger" onClick={async () => {
              if (await action(() => api.del(`/profils/${edit.id}`).then(() => true), setErr, "Supprimer ce profil ?")) { setEdit(null); reload(); }
            }}>Supprimer</button>}
            <span style={{ flex: 1 }} />
            <button className="btn" onClick={() => setEdit(null)}>Annuler</button>
            <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
          </div>
        </Modal>
      )}
    </>
  );
}

/** Dépôts affectés : liste en colonnes avec recherche, tout cocher / décocher, défilement si nombreux. */
function ChoixDepots({ depots, valeur, onChange }: { depots: any[]; valeur: number[]; onChange: (ids: number[]) => void }) {
  const [q, setQ] = useState("");
  const s = q.trim().toLowerCase();
  const visibles = depots.filter((d) => !s || `${d.code} ${d.libelle}`.toLowerCase().includes(s));
  return (
    <div className="field large choix-depots">
      <div className="choix-depots-tete">
        <span>Dépôts affectés <small className="aide">({valeur.length} / {depots.length})</small></span>
        {depots.length > 8 && <input placeholder="Filtrer…" value={q} onChange={(e) => setQ(e.target.value)} />}
        <button type="button" className="btn lien" onClick={() => onChange([...new Set([...valeur, ...visibles.map((d) => d.id)])])}>Tout cocher</button>
        <button type="button" className="btn lien" onClick={() => onChange(valeur.filter((id) => !visibles.some((d) => d.id === id)))}>Tout décocher</button>
      </div>
      <div className="choix-depots-liste">
        {visibles.map((d) => (
          <label key={d.id} title={`${d.code} — ${d.libelle}`}>
            <input type="checkbox" checked={valeur.includes(d.id)} onChange={(e) => onChange(e.target.checked ? [...valeur, d.id] : valeur.filter((x) => x !== d.id))} />
            <span><b>{d.code}</b> {d.libelle}</span>
          </label>
        ))}
        {visibles.length === 0 && <span className="aide">Aucun dépôt.</span>}
      </div>
    </div>
  );
}
