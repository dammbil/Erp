import { useState } from "react";
import { api } from "../api";
import { useAuth } from "../App";
import { Badge, Erreur, Field, Info, Modal, PageHeader, action, bind, useListes, useLoad } from "../ui";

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
  const caisseActive = !!l?.parametres.caisseActive;
  const { data: caisses } = useLoad<any[]>(caisseActive ? "/utilisateurs/caisses" : null, [caisseActive]);
  const [edit, setEdit] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [onglet, setOnglet] = useState<"compte" | "depots" | "caisses" | "droits">("compte");
  const b = edit ? bind(edit, setEdit) : null;
  const ouvrir = (u: any) => { setErr(null); setOnglet("compte"); setEdit(u); };
  const listeDepots = depots ?? l?.depots ?? [];
  const nomDepot = (id: number) => listeDepots.find((d: any) => d.id === id)?.code ?? id;
  return (
    <>
      <div className="actions" style={{ justifyContent: "flex-end" }}>
        <button className="btn primaire d-creer" onClick={() => ouvrir({ id: 0, login: "", nomComplet: "", role: "Utilisateur", actif: true, tousDepots: false, depotIds: [], motDePasse: "", profilIds: [], caisses: [] })}>+ Utilisateur</button>
      </div>
      <Info>Les droits de chaque utilisateur viennent de ses profils (lecture, création, modification, suppression par module) : avec plusieurs profils, les droits s'additionnent. Les administrateurs ont tous les droits. Un utilisateur ne voit en outre que les dépôts qui lui sont affectés et les articles présents dans ces dépôts.</Info>
      <table className="table">
        <thead><tr><th>Identifiant</th><th>Nom</th><th>Rôle / profil</th><th>Dépôts</th><th>État</th></tr></thead>
        <tbody>
          {data?.map((u) => (
            <tr key={u.id} className={`clic ${u.actif ? "" : "inactif"}`} onClick={() => ouvrir({ ...u, motDePasse: "", profilIds: u.profilIds ?? (u.profilId ? [u.profilId] : []) })}>
              <td>{u.login}</td><td>{u.nomComplet}</td>
              <td>{u.role === "Admin" ? <span className="badge b-bleu">Administrateur</span> : (u.profils ?? (u.profil ? [u.profil] : [])).length
                ? (u.profils ?? [u.profil]).map((n: string, i: number) => <span key={n} className={`badge ${i === 0 ? "b-vert" : ""}`} style={{ marginInlineEnd: 4 }}>{n}</span>)
                : <span className="badge b-orange">sans profil</span>}</td>
              <td>{u.tousDepots ? <i>Tous</i> : u.depotIds.map(nomDepot).join(", ")}</td><td>{u.actif ? "Actif" : "Désactivé"}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {edit && b && (
        <Modal titre={edit.id ? `${edit.login}${edit.nomComplet ? " — " + edit.nomComplet : ""}` : "Nouvel utilisateur"} onClose={() => setEdit(null)} large>
          <div className="onglets u-onglets">
            <button className={onglet === "compte" ? "actif" : ""} onClick={() => setOnglet("compte")}>Compte et profils</button>
            {edit.role !== "Admin" && <button className={onglet === "depots" ? "actif" : ""} onClick={() => setOnglet("depots")}>
              Dépôts <small className="aide">({edit.tousDepots ? "tous" : edit.depotIds.length})</small></button>}
            {caisseActive && caisses && <button className={onglet === "caisses" ? "actif" : ""} onClick={() => setOnglet("caisses")}>
              Caisses <small className="aide">({(edit.caisses ?? []).length})</small></button>}
            <button className={onglet === "droits" ? "actif" : ""} onClick={() => setOnglet("droits")}>Droits effectifs</button>
          </div>
          <Erreur msg={err} />
          {onglet === "compte" && (
            <div className="form-grille">
              <Field label="Identifiant"><input {...b.text("login")} autoFocus={!edit.id} /></Field>
              <Field label="Nom complet"><input {...b.text("nomComplet")} /></Field>
              <Field label="Rôle"><select {...b.select("role", false)}><option value="Utilisateur">Utilisateur</option><option value="Admin">Administrateur (tous les droits)</option></select></Field>
              <Field label={edit.id ? "Nouveau mot de passe (vide = inchangé)" : "Mot de passe (8 caractères min.)"}><input type="password" {...b.text("motDePasse")} autoComplete="new-password" /></Field>
              <div className="field checks"><span>Accès</span>
                <label><input {...b.check("tousDepots")} disabled={edit.role === "Admin"} /> Tous les dépôts</label>
                <label><input {...b.check("actif")} /> Compte actif</label>
              </div>
              {edit.role !== "Admin" && <ChoixProfils profils={profils ?? []} valeur={edit.profilIds ?? []} onChange={(profilIds) => setEdit({ ...edit, profilIds })} />}
            </div>
          )}
          {onglet === "depots" && edit.role !== "Admin" && (edit.tousDepots
            ? <Info>Cet utilisateur a accès à tous les dépôts (case « Tous les dépôts » de l'onglet Compte).</Info>
            : <div className="form-grille"><ChoixDepots depots={listeDepots} valeur={edit.depotIds} onChange={(depotIds) => setEdit({ ...edit, depotIds })} plein /></div>)}
          {onglet === "caisses" && caisseActive && caisses && <div className="form-grille"><ChoixCaisses caisses={caisses} userId={edit.id} valeur={edit.caisses ?? []} onChange={(c) => setEdit({ ...edit, caisses: c })} /></div>}
          {onglet === "droits" && <div className="form-grille"><ResumeAcces edit={edit} profils={profils ?? []} depots={listeDepots} caisses={caisses ?? []} /></div>}
          <div className="modal-actions">
            <button className="btn" onClick={() => setEdit(null)}>Annuler</button>
            <button className="btn primaire" onClick={async () => {
              if (edit.role !== "Admin" && !(edit.profilIds ?? []).length) { setOnglet("compte"); setErr("Choisissez au moins un profil de droits."); return; }
              if (edit.role !== "Admin" && !edit.tousDepots && !edit.depotIds.length) { setOnglet("depots"); setErr("Affectez au moins un dépôt (ou cochez « Tous les dépôts »)."); return; }
              const corps = { ...edit, profilId: edit.profilIds?.[0] ?? null };
              if (await action(() => (edit.id ? api.put(`/utilisateurs/${edit.id}`, corps) : api.post("/utilisateurs", corps)).then(() => true), setErr)) { setEdit(null); reload(); }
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
  const [filtre, setFiltre] = useState("");
  const f = filtre.trim().toLowerCase();
  const affiches = (modules ?? []).filter((m) => (m.actif || inactifs) && (!f || `${m.libelle} ${m.groupe} ${(m.aide ?? []).join(" ")}`.toLowerCase().includes(f)));
  // Modules actifs qu'aucun profil n'ouvre : seuls les administrateurs y accèdent
  const orphelins = (modules ?? []).filter((m) => m.actif && !(profils ?? []).some((p) => p.droits.some((d: any) => d.module === m.code && d.lire)));
  const resume = (p: any) => {
    const ouverts = (modules ?? []).filter((m) => p.droits.some((d: any) => d.module === m.code && d.lire));
    const parGroupe = [...new Set(ouverts.map((m) => m.groupe))].map((g) => {
      const l = ouverts.filter((m) => m.groupe === g);
      const ecriture = l.some((m) => p.droits.find((d: any) => d.module === m.code && (d.creer || d.modifier || d.supprimer)));
      return { g, n: l.length, ecriture, titre: l.map((m) => m.libelle).join("\n") };
    });
    return { n: ouverts.length, parGroupe };
  };
  const groupes = [...new Set(affiches.map((m) => m.groupe))];
  const nbInactifs = (modules ?? []).filter((m) => !m.actif).length;
  return (
    <>
      <div className="actions" style={{ justifyContent: "flex-end" }}>
        {admin && <button className="btn primaire" onClick={() => ouvrir(null)}>+ Profil</button>}
      </div>
      <Info>Un profil regroupe les droits par module : lecture, création, modification (y compris valider, annuler, clôturer) et suppression. Les profils sont gérés par les administrateurs ; une modification s'applique immédiatement aux utilisateurs concernés. Les modules ajoutés par une mise à jour reçoivent leurs droits par défaut dans les profils types, une seule fois.</Info>
      {orphelins.length > 0 && <Info>Modules actifs ouverts par aucun profil (réservés aux administrateurs) : {orphelins.map((m) => m.libelle.split(" :")[0]).join(" · ")}.</Info>}
      <table className="table">
        <thead><tr><th>Profil</th><th>Description</th><th>Modules accessibles</th><th className="num">Utilisateurs</th><th></th></tr></thead>
        <tbody>
          {profils?.map((p) => (
            <tr key={p.id} className={admin ? "clic" : ""} onClick={() => admin && ouvrir(p)}>
              <td><b>{p.nom}</b></td><td>{p.description}</td>
              <td>{(() => { const r = resume(p); return <>
                <b>{r.n}</b> / {(modules ?? []).length}{" "}
                {r.parGroupe.map((x) => <span key={x.g} className={`puce-groupe${x.ecriture ? " ecriture" : ""}`} title={x.titre}>{x.g} {x.n}</span>)}
              </>; })()}</td><td className="num">{p.nbUtilisateurs}</td>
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
          <div className="filtres" style={{ marginTop: 10 }}>
            <input placeholder="Filtrer les modules…" value={filtre} onChange={(e) => setFiltre(e.target.value)} style={{ maxWidth: 220 }} />
            {nbInactifs > 0 && <label><input type="checkbox" checked={inactifs} onChange={(e) => setInactifs(e.target.checked)} /> Afficher aussi les {nbInactifs} module(s) désactivé(s)</label>}
            {nbInactifs > 0 && <span className="aide">Les modules s'activent dans Administration › Modules ; leurs droits peuvent être préparés à l'avance.</span>}
          </div>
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
                    <td>{m.libelle}{m.activable && (m.actif ? <small className="aide"> · module activable</small> : <> <Badge statut="Annule" libelle="Désactivé" /></>)}
                      {edit.d[m.code] && (() => {
                        const ok = ACTIONS.map(([a], i) => edit.d[m.code][a] && possible(m, a) && m.aide?.[i]).filter(Boolean);
                        return ok.length > 0 ? <div className="aide droit-detail">{ok.join(" · ")}</div> : null;
                      })()}</td>
                    {ACTIONS.map(([a], i) => (
                      <td key={a} className="centre" title={m.aide?.[i] || undefined}>{possible(m, a)
                        ? <input type="checkbox" checked={edit.d[m.code]?.[a] ?? false} onChange={(e) => basculer(m.code, a, e.target.checked)} />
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

/** Profils de l'utilisateur : plusieurs possibles, droits cumulés ; le premier coché est le profil principal. */
function ChoixProfils({ profils, valeur, onChange }: { profils: any[]; valeur: number[]; onChange: (ids: number[]) => void }) {
  return (
    <div className="field large">
      <span>Profils de droits * <small className="aide">— plusieurs possibles : les droits s'additionnent ({valeur.length} choisi{valeur.length > 1 ? "s" : ""})</small></span>
      <div className="u-profils">
        {profils.map((p) => {
          const i = valeur.indexOf(p.id);
          return (
            <label key={p.id} className={`u-profil ${i >= 0 ? "choisi" : ""}`}>
              <input type="checkbox" checked={i >= 0} onChange={(e) => onChange(e.target.checked ? [...valeur, p.id] : valeur.filter((x) => x !== p.id))} />
              <span>
                <b>{p.nom}</b>
                {i === 0 && valeur.length > 1 && <span className="u-principal">Principal</span>}
                {i > 0 && <button type="button" className="btn lien" onClick={(e) => { e.preventDefault(); onChange([p.id, ...valeur.filter((x) => x !== p.id)]); }}>Définir comme principal</button>}
                {p.description && <small>{p.description}</small>}
              </span>
            </label>
          );
        })}
        {profils.length === 0 && <span className="aide">Aucun profil : créez-les dans l'onglet « Profils de droits ».</span>}
      </div>
    </div>
  );
}

/** Dépôts affectés : liste en colonnes avec recherche, tout cocher / décocher, défilement si nombreux. */
function ChoixDepots({ depots, valeur, onChange, plein }: { depots: any[]; valeur: number[]; onChange: (ids: number[]) => void; plein?: boolean }) {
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
      <div className="choix-depots-liste" style={plein ? { maxHeight: "none" } : undefined}>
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

/** Caisses de l'utilisateur : titulaire (sa caisse par défaut, une seule personne par caisse) ou partagée. */
function ChoixCaisses({ caisses, userId, valeur, onChange }: { caisses: any[]; userId: number; valeur: any[]; onChange: (c: any[]) => void }) {
  const etat = (id: number) => { const x = valeur.find((v) => v.caisseId === id); return x ? (x.titulaire ? "titulaire" : "partagee") : "aucune"; };
  const changer = (id: number, e: string) => onChange([...valeur.filter((v) => v.caisseId !== id), ...(e === "aucune" ? [] : [{ caisseId: id, titulaire: e === "titulaire" }])]);
  return (
    <div className="field large">
      <span>Caisses</span>
      <table className="table compacte">
        <thead><tr><th>Caisse</th><th>Titulaire actuel</th><th>Accès de cet utilisateur</th></tr></thead>
        <tbody>
          {caisses.map((c) => (
            <tr key={c.id}>
              <td><b>{c.code}</b> {c.libelle}</td>
              <td>{c.responsableId && c.responsableId !== userId ? c.responsable : c.responsableId === userId ? "lui-même" : "—"}</td>
              <td><select value={etat(c.id)} onChange={(e) => changer(c.id, e.target.value)}>
                <option value="aucune">Aucun accès</option>
                <option value="partagee">Caisse partagée</option>
                <option value="titulaire">Titulaire (caisse par défaut)</option>
              </select>
              {etat(c.id) === "titulaire" && c.responsableId && c.responsableId !== userId && <small className="aide"> remplace {c.responsable}</small>}</td>
            </tr>
          ))}
          {caisses.length === 0 && <tr><td colSpan={3} className="vide">Aucune caisse : créez-les dans Administration › Caisses.</td></tr>}
        </tbody>
      </table>
    </div>
  );
}

/** Ce que l'utilisateur pourra faire dans les modules activables (POS, caisse…), d'après son profil et ses affectations. */
function ResumeAcces({ edit, profils, depots, caisses }: { edit: any; profils: any[]; depots: any[]; caisses: any[] }) {
  const l = useListes();
  if (!l) return null;
  const p = l.parametres;
  const admin = edit.role === "Admin";
  // Droits cumulés de tous les profils choisis : une action est permise si l'un des profils l'accorde
  const choisis = profils.filter((x) => (edit.profilIds ?? (edit.profilId ? [edit.profilId] : [])).includes(x.id));
  const modules = [...new Set(choisis.flatMap((x) => x.droits.map((d: any) => d.module)))];
  const profil = { droits: modules.map((m) => {
    const ds = choisis.flatMap((x) => x.droits.filter((d: any) => d.module === m));
    return { module: m, lire: ds.some((d: any) => d.lire || d.creer || d.modifier || d.supprimer), creer: ds.some((d: any) => d.creer), modifier: ds.some((d: any) => d.modifier), supprimer: ds.some((d: any) => d.supprimer) };
  }) };
  const droit = (m: string) => admin || !!profil?.droits.find((d: any) => d.module === m && d.lire);
  const ecrit = (m: string) => admin || !!profil?.droits.find((d: any) => d.module === m && d.creer);
  const depotsVente = admin || edit.tousDepots ? "tous les dépôts" : depots.filter((d) => edit.depotIds.includes(d.id)).map((d) => d.libelle).join(", ") || "aucun dépôt";
  const sesCaisses = (edit.caisses ?? []).map((x: any) => `${caisses.find((c) => c.id === x.caisseId)?.libelle ?? "#" + x.caisseId}${x.titulaire ? " (titulaire)" : ""}`);
  const lignes: [string, boolean, string][] = [];
  if (p.posActive) lignes.push(["Point de vente", droit("pos") && ecrit("pos"),
    droit("pos") && ecrit("pos") ? `vend depuis : ${depotsVente}` + (p.caisseActive ? ` · espèces dans : ${sesCaisses.join(", ") || "aucune caisse (à affecter)"}` : "")
      : droit("pos") ? "consultation seulement (pas de droit « création » sur le POS)" : "pas de droit « Point de vente » dans les profils"]);
  if (p.caisseActive) lignes.push(["Caisse", droit("caisse") && sesCaisses.length > 0 || admin,
    admin ? "toutes les caisses" : !droit("caisse") ? "pas de droit « Caisse » dans les profils" : sesCaisses.length ? sesCaisses.join(", ") : "droit présent mais aucune caisse affectée"]);
  if (p.etiquettesActive) lignes.push(["Étiquettes", droit("etiquettes"), droit("etiquettes") ? "peut imprimer" : "pas de droit « Étiquettes » dans les profils"]);
  if (p.bordereauChequesActive) lignes.push(["Bordereaux de chèques", droit("bordereaux-cheques"), droit("bordereaux-cheques") ? "accès" : "pas de droit dans les profils"]);
  if (p.bordereauTraitesActive) lignes.push(["Bordereaux de traites", droit("bordereaux-traites"), droit("bordereaux-traites") ? "accès" : "pas de droit dans les profils"]);
  const peut = (m: string, a: string) => admin || !!profil?.droits.find((d: any) => d.module === m && d[a]);
  const actions = (m: string, libs: [string, string][]) => libs.filter(([a]) => peut(m, a)).map(([, l]) => l).join(", ");
  if (p.posActive) lignes.push(["Tickets POS", peut("pos", "modifier") || peut("pos", "supprimer"),
    [peut("pos", "modifier") && "modifier un ticket sans l'annuler", peut("pos", "supprimer") && "annuler un ticket"].filter(Boolean).join(" · ") || "ni modification ni annulation de ticket"]);
  if (p.fabricationActive) lignes.push(["Fabrication", droit("fabrication"), droit("fabrication") ? actions("fabrication", [["lire", "consulter"], ["creer", "créer OF et nomenclatures"], ["modifier", "lancer, pointer, terminer"], ["supprimer", "annuler"]]) : "pas de droit « Fabrication » dans les profils"]);
  if (p.rhActive) {
    lignes.push(["RH : employés", droit("rh"), droit("rh") ? actions("rh", [["lire", "consulter les dossiers et salaires"], ["creer", "créer"], ["modifier", "modifier, contrats, sorties"], ["supprimer", "supprimer"]]) : "pas de droit « RH » dans les profils"]);
    lignes.push(["RH : présence", droit("rh-presence"), droit("rh-presence") ? actions("rh-presence", [["lire", "consulter"], ["creer", "pointages manuels, imports"], ["modifier", "planning, corrections, validation, clôture"], ["supprimer", "supprimer"]]) : "pas de droit « RH : présence » dans les profils"]);
    lignes.push(["RH : congés", droit("rh-conges"), droit("rh-conges") ? actions("rh-conges", [["lire", "consulter"], ["creer", "saisir des demandes"], ["modifier", "approuver / refuser"], ["supprimer", "supprimer"]]) : "pas de droit « RH : congés » dans les profils"]);
  }
  if (p.paieActive) lignes.push(["Paie", droit("rh-paie"), droit("rh-paie") ? actions("rh-paie", [["lire", "consulter les bulletins et états"], ["creer", "éléments variables, prêts"], ["modifier", "calculer, valider, payer, clôturer"], ["supprimer", "supprimer"]]) : "pas de droit « Paie » dans les profils"]);
  if (p.restaurationActive) {
    lignes.push(["Restauration", droit("restauration"), droit("restauration") ? actions("restauration", [["lire", "salle, carte, commandes"], ["creer", "prendre des commandes"], ["modifier", "envoyer en cuisine, servir, encaisser (avec POS : création)"], ["supprimer", "annuler une commande"]]) : "pas de droit « Restauration » dans les profils"]);
    lignes.push(["Cuisine", droit("restauration-cuisine"), droit("restauration-cuisine") ? actions("restauration-cuisine", [["lire", "bons à préparer"], ["modifier", "démarrer, marquer prête"]]) : "pas de droit « Cuisine » dans les profils"]);
  }
  if (p.btpActive) {
    lignes.push(["BTP", droit("btp"), droit("btp") ? actions("btp", [["lire", "chantiers, budgets, coûts"], ["creer", "chantiers, lots, dépenses, consommations"], ["modifier", "valider, suivre les états"], ["supprimer", "annuler"]]) : "pas de droit « BTP » dans les profils"]);
    lignes.push(["Suivi de chantier", droit("btp-terrain"), droit("btp-terrain") ? actions("btp-terrain", [["lire", "planning et journal"], ["creer", "rédiger le journal"], ["modifier", "avancement"]]) : "pas de droit « Suivi de chantier » dans les profils"]);
  }
  if (p.comptabiliteActive) lignes.push(["Comptabilité générale", droit("comptabilite"), droit("comptabilite") ? actions("comptabilite", [["lire", "écritures, grand livre, états"], ["creer", "saisir, comptabiliser"], ["modifier", "valider, contre-passer, lettrer, clôturer"], ["supprimer", "supprimer le brouillard"]]) : "pas de droit « Comptabilité générale » dans les profils"]);
  if (p.analytiqueActive) {
    lignes.push(["Analytique", droit("analytique"), droit("analytique") ? actions("analytique", [["lire", "journal, budgets, rapports"], ["creer", "saisir, importer"], ["modifier", "modifier, valider"], ["supprimer", "supprimer, extourner"]]) : "pas de droit « Analytique » dans les profils"]);
    lignes.push(["Analytique : paramétrage", droit("analytique-parametrage"), droit("analytique-parametrage") ? actions("analytique-parametrage", [["lire", "consulter"], ["creer", "créer les référentiels"], ["modifier", "modifier, clôturer les périodes"]]) : "pas de droit dans les profils"]);
  }
  lignes.push(["Banque", droit("banque"), droit("banque") ? actions("banque", [["lire", "soldes et relevés"], ["creer", "écritures et virements"], ["modifier", "pointage"], ["supprimer", "supprimer des écritures"]]) : "pas de droit « Banque » dans les profils"]);
  if (p.locationActive) lignes.push(["Location", droit("location"), droit("location") ? "accès" : "pas de droit dans les profils"]);
  if (p.contratsActive) lignes.push(["Contrats", droit("contrats"), droit("contrats") ? actions("contrats", [["lire", "contrats, échéances, historique"], ["creer", "rédiger, avenants, modèles"], ["modifier", "soumettre, approuver, signer, renouveler, résilier, facturer"], ["supprimer", "supprimer les brouillons"]]) : "pas de droit « Contrats » dans les profils"]);
  if (p.communicationActive) lignes.push(["Communication (emails, SMS)", droit("communication"), droit("communication") ? actions("communication", [["lire", "journal des messages, relances à faire"], ["creer", "envoyer des emails et SMS, brouillons de l'assistant"], ["modifier", "modèles, relances groupées"], ["supprimer", "supprimer du journal"]]) : "pas de droit « Communication » dans les profils"]);
  if (p.efactureActive) lignes.push(["El Fatoora", droit("efacture"), droit("efacture") ? (peut("efacture", "modifier") ? "générer et déposer" : "consultation") : "pas de droit dans les profils"]);
  if (p.joFotaraActive) lignes.push(["JoFotara", droit("jofotara"), droit("jofotara") ? (peut("jofotara", "modifier") ? "générer et envoyer" : "consultation") : "pas de droit dans les profils"]);
  if (p.tejActif) lignes.push(["TEJ", droit("tej"), droit("tej") ? "accès" : "pas de droit dans les profils"]);
  lignes.push(["Demandes de transfert", droit("demandes-transfert"), droit("demandes-transfert") ? "peut demander vers ses dépôts" + (admin || profil?.droits.find((d: any) => d.module === "demandes-transfert" && d.modifier) ? " et accepter / refuser pour ses dépôts" : "") : "pas de droit dans les profils"]);
  return (
    <div className="field large">
      <span>Accès aux modules activables et aux privilèges</span>
      <table className="table compacte"><tbody>
        {lignes.map(([m, ok, t]) => <tr key={m}><td style={{ width: 190 }}>{ok ? "✔" : "✖"} <b>{m}</b></td><td className={ok ? "" : "aide"}>{t}</td></tr>)}
      </tbody></table>
      <small className="aide">Droits cumulés des profils choisis ; ils se règlent dans l'onglet « Profils de droits ».</small>
    </div>
  );
}
