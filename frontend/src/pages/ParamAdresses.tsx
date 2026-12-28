import { useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../api";
import { Badge, Erreur, Field, Info, Modal, PageHeader, action, invaliderListes, useLoad } from "../ui";
import { formatCodePostal, memeNom } from "../coordonnees";

type Ville = { id: number; nom: string; codePostal: string | null; actif: boolean };
type Gouvernorat = { id: number; nom: string; actif: boolean; villes: Ville[] };
type Pays = { id: number; code: string; nom: string; actif: boolean; tiers: number; gouvernorats: Gouvernorat[] };
type Edition =
  | { type: "pays"; o: { id: number; code: string; nom: string; actif: boolean } }
  | { type: "gouvernorat"; o: { id: number; nom: string; actif: boolean } }
  | { type: "ville"; o: { id: number; nom: string; codePostal: string | null; actif: boolean } };

const filtre = (q: string) => (nom: string) => !q.trim() || nom.toLocaleLowerCase("fr").normalize("NFD").replace(/\p{M}/gu, "")
  .includes(q.trim().toLocaleLowerCase("fr").normalize("NFD").replace(/\p{M}/gu, ""));

/**
 * Paramétrage › Pays, gouvernorats et villes : listes proposées à la saisie des adresses des tiers.
 * Un pays sans gouvernorat reste en saisie libre ; un élément désactivé n'est plus proposé mais les fiches le gardent.
 */
export default function ParamAdresses() {
  const { data, error, reload } = useLoad<Pays[]>("/param/geographie");
  const [paysId, setPaysId] = useState<number | null>(null);
  const [gouvId, setGouvId] = useState<number | null>(null);
  const [q, setQ] = useState({ pays: "", gouv: "", ville: "" });
  const [nouveau, setNouveau] = useState({ code: "", pays: "", gouv: "", ville: "", cp: "" });
  const [edition, setEdition] = useState<Edition | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);

  const pays = data?.find((p) => p.id === paysId) ?? data?.find((p) => p.code === "TN") ?? data?.[0];
  const gouv = pays?.gouvernorats.find((g) => g.id === gouvId) ?? pays?.gouvernorats[0];
  const nbVilles = useMemo(() => pays?.gouvernorats.reduce((s, g) => s + g.villes.length, 0) ?? 0, [pays]);

  const apres = (message: string) => { setOk(message); setErr(null); invaliderListes(); reload(); };
  async function ajouterPays() {
    const r = await action(() => api.post<any>("/param/geographie/pays", { code: nouveau.code, nom: nouveau.pays, actif: true }), setErr);
    if (r) { setNouveau({ ...nouveau, code: "", pays: "" }); setPaysId(r.id); setGouvId(null); apres(`Pays ${r.nom} ajouté.`); }
  }
  async function ajouterGouvernorat() {
    if (!pays) return;
    const r = await action(() => api.post<any>(`/param/geographie/pays/${pays.id}/gouvernorats`, { nom: nouveau.gouv, actif: true }), setErr);
    if (r) { setNouveau({ ...nouveau, gouv: "" }); setGouvId(r.id); apres(`Gouvernorat ${r.nom} ajouté.`); }
  }
  async function ajouterVille() {
    if (!gouv) return;
    const r = await action(() => api.post<any>(`/param/geographie/gouvernorats/${gouv.id}/villes`, { nom: nouveau.ville, codePostal: nouveau.cp || null, actif: true }), setErr);
    if (r) { setNouveau({ ...nouveau, ville: "", cp: "" }); apres(`Ville ${r.nom} ajoutée.`); }
  }
  async function enregistrer() {
    if (!edition) return;
    const url = edition.type === "pays" ? `/param/geographie/pays/${edition.o.id}` : edition.type === "gouvernorat" ? `/param/geographie/gouvernorats/${edition.o.id}` : `/param/geographie/villes/${edition.o.id}`;
    const r = await action(() => api.put<any>(url, edition.o), setErr);
    if (r) { setEdition(null); apres(r.fichesMisesAJour ? `Enregistré : ${r.fichesMisesAJour} fiche(s) tiers mise(s) à jour avec le nouveau nom.` : "Enregistré."); }
  }
  async function supprimer() {
    if (!edition) return;
    const url = edition.type === "pays" ? `/param/geographie/pays/${edition.o.id}` : edition.type === "gouvernorat" ? `/param/geographie/gouvernorats/${edition.o.id}` : `/param/geographie/villes/${edition.o.id}`;
    const quoi = edition.type === "pays" ? `le pays ${edition.o.nom} et tous ses gouvernorats et villes` : edition.type === "gouvernorat" ? `le gouvernorat ${edition.o.nom} et ses villes` : `la ville ${edition.o.nom}`;
    const r = await action(() => api.del(url).then(() => true), setErr, `Supprimer ${quoi} ? Les fiches déjà saisies gardent leur adresse ; l'élément ne sera simplement plus proposé.`);
    if (r) { setEdition(null); apres("Supprimé."); }
  }
  const lien = (actif: boolean) => (actif ? "" : " inactif");

  return (
    <>
      <PageHeader titre="Pays, gouvernorats et villes"><Link className="btn" to="/parametrage">← Paramétrage</Link></PageHeader>
      <Info>Listes proposées à la saisie des adresses (fiches tiers). Pour un pays sans gouvernorat, la ville et la région restent en saisie libre.
        Un élément désactivé n'est plus proposé ; un renommage est reporté sur les fiches tiers qui portaient l'ancien nom.</Info>
      <Erreur msg={error ?? err} />
      {ok && <Info>{ok}</Info>}
      {data && (
        <div className="geo-colonnes">
          <section className="carte geo-colonne">
            <h2>Pays <small className="aide">{data.length}</small></h2>
            <input type="search" placeholder="Rechercher un pays…" value={q.pays} onChange={(e) => setQ({ ...q, pays: e.target.value })} />
            <ul className="geo-liste">
              {data.filter((p) => filtre(q.pays)(p.nom) || memeNom(p.code, q.pays)).map((p) => (
                <li key={p.id} className={`${p.id === pays?.id ? "actif" : ""}${lien(p.actif)}`}>
                  <button className="geo-choix" onClick={() => { setPaysId(p.id); setGouvId(null); }}>
                    <span data-no-i18n>{p.nom}</span> <small>{p.code}{p.gouvernorats.length > 0 ? ` · ${p.gouvernorats.length} gouv.` : ""}</small>
                    {!p.actif && <Badge statut="Brouillon" libelle="Inactif" />}
                  </button>
                  <button className="btn lien d-modifier" title="Modifier" onClick={() => { setErr(null); setEdition({ type: "pays", o: { id: p.id, code: p.code, nom: p.nom, actif: p.actif } }); }}>✎</button>
                </li>
              ))}
            </ul>
            <div className="geo-ajout d-creer">
              <input placeholder="Code (ex. IT)" maxLength={2} value={nouveau.code} onChange={(e) => setNouveau({ ...nouveau, code: e.target.value.toUpperCase() })} style={{ maxWidth: 90 }} />
              <input placeholder="Nom du pays" value={nouveau.pays} onChange={(e) => setNouveau({ ...nouveau, pays: e.target.value })} onKeyDown={(e) => e.key === "Enter" && ajouterPays()} />
              <button className="btn primaire" disabled={!nouveau.code || !nouveau.pays.trim()} onClick={ajouterPays}>+ Pays</button>
            </div>
          </section>

          <section className="carte geo-colonne">
            <h2>Gouvernorats {pays && <small className="aide" data-no-i18n>{pays.nom} · {pays.gouvernorats.length}</small>}</h2>
            {pays && pays.gouvernorats.length === 0 && <p className="aide">Aucun gouvernorat : l'adresse de ce pays se saisit librement. Ajoutez des gouvernorats pour la proposer en liste.</p>}
            {pays && pays.gouvernorats.length > 0 && <input type="search" placeholder="Rechercher un gouvernorat…" value={q.gouv} onChange={(e) => setQ({ ...q, gouv: e.target.value })} />}
            <ul className="geo-liste">
              {pays?.gouvernorats.filter((g) => filtre(q.gouv)(g.nom)).map((g) => (
                <li key={g.id} className={`${g.id === gouv?.id ? "actif" : ""}${lien(g.actif)}`}>
                  <button className="geo-choix" onClick={() => setGouvId(g.id)}>
                    <span data-no-i18n>{g.nom}</span> <small>{g.villes.length} ville(s)</small>{!g.actif && <Badge statut="Brouillon" libelle="Inactif" />}
                  </button>
                  <button className="btn lien d-modifier" title="Modifier" onClick={() => { setErr(null); setEdition({ type: "gouvernorat", o: { id: g.id, nom: g.nom, actif: g.actif } }); }}>✎</button>
                </li>
              ))}
            </ul>
            {pays && (
              <div className="geo-ajout d-creer">
                <input placeholder="Nouveau gouvernorat" value={nouveau.gouv} onChange={(e) => setNouveau({ ...nouveau, gouv: e.target.value })} onKeyDown={(e) => e.key === "Enter" && ajouterGouvernorat()} />
                <button className="btn primaire" disabled={!nouveau.gouv.trim()} onClick={ajouterGouvernorat}>+ Gouvernorat</button>
              </div>
            )}
            {pays && nbVilles > 0 && <p className="aide">{nbVilles} ville(s) au total dans ce pays.</p>}
          </section>

          <section className="carte geo-colonne">
            <h2>Villes / délégations {gouv && <small className="aide" data-no-i18n>{gouv.nom} · {gouv.villes.length}</small>}</h2>
            {gouv ? (
              <>
                {gouv.villes.length > 0 && <input type="search" placeholder="Rechercher une ville…" value={q.ville} onChange={(e) => setQ({ ...q, ville: e.target.value })} />}
                <table className="table compacte">
                  <thead><tr><th>Ville</th><th>Code postal</th><th></th></tr></thead>
                  <tbody>
                    {gouv.villes.filter((v) => filtre(q.ville)(v.nom)).map((v) => (
                      <tr key={v.id} className={v.actif ? "" : "inactif"}>
                        <td data-no-i18n>{v.nom}{!v.actif && <> <Badge statut="Brouillon" libelle="Inactif" /></>}</td><td>{v.codePostal}</td>
                        <td><button className="btn lien d-modifier" title="Modifier" onClick={() => { setErr(null); setEdition({ type: "ville", o: { id: v.id, nom: v.nom, codePostal: v.codePostal, actif: v.actif } }); }}>✎</button></td>
                      </tr>
                    ))}
                  </tbody>
                </table>
                <div className="geo-ajout d-creer">
                  <input placeholder="Nouvelle ville" value={nouveau.ville} onChange={(e) => setNouveau({ ...nouveau, ville: e.target.value })} onKeyDown={(e) => e.key === "Enter" && ajouterVille()} />
                  <input placeholder={formatCodePostal(pays?.code) ? `Code postal (${formatCodePostal(pays?.code)})` : "Code postal"} value={nouveau.cp} onChange={(e) => setNouveau({ ...nouveau, cp: e.target.value })} style={{ maxWidth: 170 }} />
                  <button className="btn primaire" disabled={!nouveau.ville.trim()} onClick={ajouterVille}>+ Ville</button>
                </div>
              </>
            ) : <p className="aide">Choisissez ou ajoutez d'abord un gouvernorat.</p>}
          </section>
        </div>
      )}

      {edition && (
        <Modal titre={edition.type === "pays" ? "Pays" : edition.type === "gouvernorat" ? "Gouvernorat" : "Ville / délégation"} onClose={() => setEdition(null)}>
          <Erreur msg={err} />
          <div className="form-grille">
            {edition.type === "pays" && <Field label="Code ISO (2 lettres)" aide="Enregistré sur les fiches : il ne se change plus une fois utilisé">
              <input maxLength={2} value={edition.o.code} onChange={(e) => setEdition({ ...edition, o: { ...edition.o, code: e.target.value.toUpperCase() } })} /></Field>}
            <Field label="Nom" aide={edition.type !== "pays" ? "Un renommage est reporté sur les fiches tiers qui portaient l'ancien nom" : undefined}>
              <input value={edition.o.nom} onChange={(e) => setEdition({ ...edition, o: { ...edition.o, nom: e.target.value } } as Edition)} autoFocus /></Field>
            {edition.type === "ville" && <Field label="Code postal" aide={formatCodePostal(pays?.code)}>
              <input value={edition.o.codePostal ?? ""} onChange={(e) => setEdition({ ...edition, o: { ...edition.o, codePostal: e.target.value } })} /></Field>}
            <div className="field checks"><span>Proposé à la saisie</span>
              <label><input type="checkbox" checked={edition.o.actif} onChange={(e) => setEdition({ ...edition, o: { ...edition.o, actif: e.target.checked } } as Edition)} /> Actif</label></div>
          </div>
          <div className="modal-actions">
            <button className="btn danger d-supprimer" onClick={supprimer}>Supprimer</button>
            <button className="btn" onClick={() => setEdition(null)}>Annuler</button>
            <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
          </div>
        </Modal>
      )}
    </>
  );
}
