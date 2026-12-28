import BarreFiltres, { ChampFiltre, parametres, useFiltres } from "../components/BarreFiltres";
import { BoutonMessage } from "../components/EnvoiMessage";
import { usePeut } from "../App";
import { Fragment, useEffect, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import ArticlePicker from "../components/ArticlePicker";
import TierPicker from "../components/TierPicker";
import { STATUTS_BC, STATUTS_DP, date, money, qte, r3, today } from "../format";
import { Badge, Erreur, Field, Info, Options, PageHeader, action, bind, useListes, useLoad } from "../ui";

/**
 * Bons de commande fournisseurs, ou demandes de prix (devis fournisseurs) quand `demandes` :
 * une demande de prix envoyée se transforme en bon de commande ; un bon de commande peut aussi être saisi directement.
 */
export function CommandesList({ demandes = false }: { demandes?: boolean }) {
  const [f, setF] = useFiltres();
  const l = useListes();
  const { data } = useLoad<any[]>(`/achats/commandes${qs({ ...parametres(f), demandes: demandes || undefined })}`);
  const statuts = demandes ? STATUTS_DP : Object.keys(STATUTS_BC).filter((k) => !STATUTS_DP.includes(k) || ["Brouillon", "Annule"].includes(k));
  const champs: ChampFiltre[] = [
    { type: "texte", cle: "numero", label: demandes ? "N° de demande" : "N° de commande" },
    { type: "tiers", cle: "fournisseurId", label: "Fournisseur", tiers: "fournisseur" },
    { type: "dates", du: "du", au: "au", label: "Date" },
    { type: "select", cle: "statut", label: "Statut", tous: "Tous statuts", options: statuts.map((k) => [k, STATUTS_BC[k]] as [string, string]) },
    { type: "select", cle: "depotId", label: "Dépôt", tous: "Tous mes dépôts", options: (l?.depots ?? []).map((d: any) => [String(d.id), d.libelle] as [string, string]) },
    { type: "montants", min: "montantMin", max: "montantMax", label: "Total HT" },
    { type: "texte", cle: "q", label: "Recherche", placeholder: "Fournisseur, notes…", large: true },
  ];
  return (
    <>
      <PageHeader titre={demandes ? "Demandes de prix fournisseurs" : "Bons de commande fournisseurs"}>
        {demandes ? <Link className="btn" to="/achats/commandes">Bons de commande</Link> : <>
          <Link className="btn" to="/achats/demandes">Demandes de prix</Link>
          <Link className="btn" to="/achats/proposition">Proposition de réapprovisionnement</Link>
          <Link className="btn" to="/achats/receptions">Réceptions</Link>
        </>}
        <Link className="btn primaire d-creer" to={demandes ? "/achats/demandes/nouveau" : "/achats/commandes/nouveau"}>{demandes ? "+ Demande de prix" : "+ Bon de commande"}</Link>
      </PageHeader>
      <BarreFiltres champs={champs} f={f} setF={setF} />
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Fournisseur</th><th>Dépôt</th><th>Livraison prévue</th><th className="num">Total HT</th>{!demandes && <th className="num">Reçu</th>}<th>Statut</th></tr></thead>
        <tbody>
          {data?.map((c) => (
            <tr key={c.id}>
              <td><Link to={`/achats/commandes/${c.id}`}>{c.numero ?? <i>Brouillon #{c.id}</i>}</Link> {c.genereAutomatiquement && <small title="Généré par la proposition">auto</small>}</td>
              <td>{date(c.date)}</td><td>{c.fournisseur}</td><td>{c.depot}</td><td>{date(c.dateLivraisonPrevue)}</td>
              <td className="num">{money(c.totalHt)}</td>{!demandes && <td className="num">{c.avancement} %</td>}<td><Badge statut={c.statut} libelle={STATUTS_BC[c.statut]} /></td>
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}

/** Prix d'achat proposé : dernier prix pratiqué par ce fournisseur (facture, réception, commande), sinon fiche article. */
async function prixAchat(articleId: number, fournisseurId: number | null) {
  return api.get(`/achats/prix${qs({ articleId, fournisseurId })}`) as Promise<{ prixUnitaireHt: number; remisePct: number; source: string; date: string | null }>;
}

export function CommandeForm({ demandes = false }: { demandes?: boolean }) {
  const { id } = useParams();
  const nav = useNavigate();
  const l = useListes();
  const [bc, setBc] = useState<any>(null);
  const [fourn, setFourn] = useState("");
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    if (id && id !== "nouveau") api.get(`/achats/commandes/${id}`).then((r) => {
      const c = r.commande;
      setBc({ ...c, aDesReceptions: (r.receptions ?? []).length > 0, lignes: c.lignes.map((x: any) => ({ ...x, code: x.article?.code })) });
      setFourn(`${c.fournisseur.code} — ${c.fournisseur.raisonSociale}`);
    });
    else if (l) setBc({ estDemandePrix: demandes, fournisseurId: null, depotId: l.depots[0]?.id, date: today(), dateLivraisonPrevue: null, notes: "", lignes: [] });
  }, [id, l, demandes]);
  if (!bc || !l) return null;
  const dp = !!bc.estDemandePrix;
  const b = bind(bc, setBc);
  const fige = !!bc.aDesReceptions;   // réceptions faites : fournisseur et dépôt figés
  const majL = (i: number, p: any) => setBc({ ...bc, lignes: bc.lignes.map((x: any, j: number) => (j === i ? { ...x, ...p } : x)) });
  const ht = bc.lignes.reduce((s: number, x: any) => s + r3(x.quantite * x.prixUnitaireHt * (1 - (x.remisePct || 0) / 100)), 0);
  async function enregistrer() {
    if (!bc.fournisseurId) return setErr("Choisissez un fournisseur.");
    const r = await action(() => (bc.id ? api.put(`/achats/commandes/${bc.id}`, bc) : api.post("/achats/commandes", bc)), setErr);
    if (r) nav(`/achats/commandes/${r.id}`);
  }
  return (
    <>
      <PageHeader titre={dp ? (bc.id ? "Modifier la demande de prix" : "Nouvelle demande de prix") : bc.id ? `Modifier le bon de commande${bc.numero ? ` ${bc.numero}` : ""}` : "Nouveau bon de commande"}>
        <button className="btn" onClick={() => nav(-1)}>Annuler</button>
        <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
      </PageHeader>
      <Erreur msg={err} />
      {bc.statut && bc.statut !== "Brouillon" && !dp && <p className="aide">Bon de commande validé : il garde son numéro.{fige ? " Des réceptions ont été faites : le fournisseur et le dépôt ne changent plus, et une ligne reçue ne descend pas sous sa quantité reçue." : ""}</p>}
      <div className="carte form-grille">
        <Field label="Fournisseur *" large>{fige ? <input value={fourn} disabled /> : <TierPicker type="fournisseur" value={bc.fournisseurId} label={fourn} onChange={async (t) => {
          setFourn(`${t.code} — ${t.raisonSociale}`);
          // Changement de fournisseur : les prix proposés suivent ses derniers prix
          const lignes = await Promise.all(bc.lignes.map(async (x: any) => {
            const p = await prixAchat(x.articleId, t.id);
            return { ...x, prixUnitaireHt: p.prixUnitaireHt, remisePct: p.remisePct, source: p.source };
          }));
          setBc({ ...bc, fournisseurId: t.id, lignes });
        }} />}</Field>
        <Field label="Dépôt de livraison"><select {...b.select("depotId")} disabled={fige}><Options items={l.depots} vide={false} /></select></Field>
        <Field label="Date"><input {...b.date("date")} /></Field>
        <Field label="Livraison prévue"><input {...b.date("dateLivraisonPrevue")} /></Field>
        <Field label="Notes" large><input {...b.text("notes")} /></Field>
      </div>
      <div className="carte">
        <table className="table edit">
          <thead><tr><th>Code</th><th>Désignation</th><th style={{ width: 100 }}>Qté</th><th style={{ width: 120 }}>PU HT</th><th style={{ width: 80 }}>Rem. %</th><th className="num">Total HT</th><th></th></tr></thead>
          <tbody>
            {bc.lignes.map((x: any, i: number) => (
              <tr key={i}>
                <td>{x.code}</td>
                <td><input value={x.designation} onChange={(e) => majL(i, { designation: e.target.value })} /></td>
                <td><input type="number" step="any" min={x.quantiteRecue || 0} value={x.quantite} onChange={(e) => majL(i, { quantite: Number(e.target.value) })} />
                  {x.quantiteRecue > 0 && <div className="aide">reçu : {x.quantiteRecue}</div>}</td>
                <td><input type="number" step="any" value={x.prixUnitaireHt} title={x.source ? `Dernier prix : ${x.source}` : undefined}
                  onChange={(e) => majL(i, { prixUnitaireHt: Number(e.target.value), source: null })} /></td>
                <td><input type="number" step="any" value={x.remisePct} onChange={(e) => majL(i, { remisePct: Number(e.target.value) })} /></td>
                <td className="num">{money(x.quantite * x.prixUnitaireHt * (1 - (x.remisePct || 0) / 100))}</td>
                <td>{x.quantiteRecue > 0 ? null : <button className="btn lien" onClick={() => setBc({ ...bc, lignes: bc.lignes.filter((_: any, j: number) => j !== i) })}>✕</button>}</td>
              </tr>
            ))}
            <tr className="ajout"><td colSpan={7}>
              <ArticlePicker vue="achat" usage="achat" stockable label="" placeholder="+ Ajouter un article…" onChange={async (a) => {
                const p = await prixAchat(a.id, bc.fournisseurId);
                setBc((x: any) => ({ ...x, lignes: [...x.lignes,
                  { articleId: a.id, code: a.code, designation: a.designation, quantite: 1, prixUnitaireHt: p.prixUnitaireHt, remisePct: p.remisePct, source: p.source }] }));
              }} />
            </td></tr>
          </tbody>
          <tfoot><tr><td colSpan={5}>Total HT</td><td className="num">{money(ht)}</td><td></td></tr></tfoot>
        </table>
      </div>
    </>
  );
}

export function CommandeView() {
  const { id } = useParams();
  const nav = useNavigate();
  const { data, reload } = useLoad(`/achats/commandes/${id}`, [id]);
  const [err, setErr] = useState<string | null>(null);
  if (!data) return null;
  const c = data.commande;
  const statut = async (s: string, conf: string) => { if (await action(() => api.post(`/achats/commandes/${c.id}/statut`, { statut: s }), setErr, conf)) reload(); };
  const dp = c.estDemandePrix;
  const liste = dp ? "/achats/demandes" : "/achats/commandes";
  if (dp) return (
    <>
      <PageHeader titre={<>Demande de prix {c.numero ?? `(brouillon #${c.id})`} <Badge statut={c.statut} libelle={STATUTS_BC[c.statut]} /></>}>
        <Link className="btn" to={liste}>← Liste</Link>
        <button className="btn" onClick={() => window.print()}>Imprimer</button>
        {c.statut !== "Annule" && <BoutonMessage objet="DemandePrix" tierId={c.fournisseurId} sourceType="BonCommande" sourceId={c.id} />}
        {c.statut === "Brouillon" && <>
          <Link className="btn d-modifier" to={`/achats/commandes/${c.id}/modifier`}>Modifier</Link>
          <button className="btn danger d-supprimer" onClick={async () => { if (await action(() => api.del(`/achats/commandes/${c.id}`).then(() => true), setErr, "Supprimer ce brouillon ?")) nav(liste); }}>Supprimer</button>
          <button className="btn primaire d-modifier" onClick={() => statut("Envoyee", "Numéroter cette demande de prix et la marquer envoyée au fournisseur ?")}>Valider (envoyée)</button>
        </>}
        {c.statut === "Annule" && <button className="btn d-supprimer" onClick={async () => { if (await action(() => api.post(`/achats/commandes/${c.id}/rouvrir`), setErr, "Rouvrir cette demande de prix ?")) reload(); }}>Rouvrir</button>}
        {["Envoyee", "Annule"].includes(c.statut) && !(data.commandes ?? []).length && <button className="btn danger d-supprimer" onClick={async () => {
          if (await action(() => api.del(`/achats/commandes/${c.id}`).then(() => true), setErr, `Supprimer définitivement la demande de prix ${c.numero ?? ""} ?`)) nav(liste);
        }}>Supprimer</button>}
        {c.statut === "Envoyee" && <>
          <button className="btn danger d-modifier" onClick={() => statut("Annule", "Annuler cette demande de prix (sans suite) ?")}>Annuler</button>
          <button className="btn primaire d-creer" onClick={async () => { const r = await action(() => api.post(`/achats/commandes/${c.id}/commander`), setErr, "Créer le bon de commande (brouillon) reprenant cette demande de prix ? Vous pourrez y ajuster les prix et quantités de la réponse du fournisseur."); if (r) nav(`/achats/commandes/${r.id}/modifier`); }}>Transformer en bon de commande</button>
        </>}
      </PageHeader>
      <Erreur msg={err} />
      <div className="grille2">
        <div className="carte"><h2>Fournisseur</h2><p><Link to={`/tiers/${c.fournisseurId}`}><b>{c.fournisseur.raisonSociale}</b></Link><br />{c.fournisseur.adresse}<br />MF : {c.fournisseur.matriculeFiscal}</p></div>
        <div className="carte"><dl className="infos"><dt>Date</dt><dd>{date(c.date)}</dd><dt>Livraison souhaitée</dt><dd>{date(c.dateLivraisonPrevue)}</dd><dt>Dépôt</dt><dd>{c.depot.libelle}</dd><dt>Notes</dt><dd>{c.notes}</dd>
          {data.commandes?.map((x: any) => <Fragment key={x.id}><dt>Bon de commande</dt><dd><Link to={`/achats/commandes/${x.id}`}>{x.numero ?? `brouillon #${x.id}`}</Link> <Badge statut={x.statut} libelle={STATUTS_BC[x.statut]} /></dd></Fragment>)}</dl></div>
      </div>
      <div className="carte">
        <table className="table">
          <thead><tr><th>Code</th><th>Désignation</th><th className="num">Quantité</th><th className="num">PU HT indicatif</th><th className="num">Rem.</th><th className="num">Total HT</th></tr></thead>
          <tbody>
            {c.lignes.map((x: any) => (
              <tr key={x.id}><td>{x.article?.code}</td><td>{x.designation}</td><td className="num">{qte(x.quantite)}</td><td className="num">{money(x.prixUnitaireHt)}</td>
                <td className="num">{x.remisePct || ""}</td><td className="num">{money(x.montantHt)}</td></tr>
            ))}
          </tbody>
          <tfoot><tr><td colSpan={5}>Total HT indicatif</td><td className="num">{money(c.totalHt)}</td></tr></tfoot>
        </table>
      </div>
    </>
  );
  return (
    <>
      <PageHeader titre={<>Bon de commande {c.numero ?? `(brouillon #${c.id})`} <Badge statut={c.statut} libelle={STATUTS_BC[c.statut]} /></>}>
        <Link className="btn" to="/achats/commandes">← Liste</Link>
        <button className="btn" onClick={() => window.print()}>Imprimer</button>
        {c.statut !== "Annule" && <BoutonMessage objet="BonCommandeFournisseur" tierId={c.fournisseurId} sourceType="BonCommande" sourceId={c.id} />}
        {c.statut === "Brouillon" && <>
          <Link className="btn d-modifier" to={`/achats/commandes/${c.id}/modifier`}>Modifier</Link>
          <button className="btn danger d-supprimer" onClick={async () => { if (await action(() => api.del(`/achats/commandes/${c.id}`).then(() => true), setErr, "Supprimer ce brouillon ?")) nav("/achats/commandes"); }}>Supprimer</button>
          <button className="btn primaire d-modifier" onClick={() => statut("Valide", "Valider et numéroter ce bon de commande ?")}>Valider</button>
        </>}
        {["Valide", "PartiellementRecu", "Recu"].includes(c.statut) && <Link className="btn d-modifier" to={`/achats/commandes/${c.id}/modifier`}>Modifier</Link>}
        {c.statut !== "Brouillon" && data.receptions.length === 0 && <button className="btn danger d-supprimer" onClick={async () => {
          if (await action(() => api.del(`/achats/commandes/${c.id}`).then(() => true), setErr, `Supprimer définitivement le bon de commande ${c.numero ?? ""} ?`)) nav("/achats/commandes");
        }}>Supprimer</button>}
        {["Valide", "Brouillon"].includes(c.statut) && c.statut !== "Brouillon" && <button className="btn danger" onClick={() => statut("Annule", "Annuler ce bon de commande ?")}>Annuler</button>}
        {["Cloture", "Annule"].includes(c.statut) && (
          <button className="btn d-supprimer" title="Soldé ou annulé : de nouveau en attente de réception ; validé sans réception : brouillon modifiable"
            onClick={async () => { if (await action(() => api.post(`/achats/commandes/${c.id}/rouvrir`), setErr, c.statut === "Valide"
              ? `Rouvrir le bon de commande ${c.numero} en brouillon pour le modifier ? Il garde son numéro.`
              : `Rouvrir le bon de commande ${c.numero} ? Le reliquat non reçu sera de nouveau attendu.`)) reload(); }}>Rouvrir</button>
        )}
        {["Valide", "PartiellementRecu"].includes(c.statut) && <>
          <button className="btn d-modifier" onClick={() => statut("Cloture", "Solder le bon de commande ? Les reliquats ne seront plus attendus.")}>Solder</button>
          <Link className="btn primaire d-creer" to={`/achats/receptions/nouveau?bc=${c.id}`}>Réceptionner</Link>
        </>}
      </PageHeader>
      <Erreur msg={err} />
      <div className="grille2">
        <div className="carte"><h2>Fournisseur</h2><p><Link to={`/tiers/${c.fournisseurId}`}><b>{c.fournisseur.raisonSociale}</b></Link><br />{c.fournisseur.adresse}<br />MF : {c.fournisseur.matriculeFiscal}</p></div>
        <div className="carte"><dl className="infos"><dt>Date</dt><dd>{date(c.date)}</dd><dt>Livraison prévue</dt><dd>{date(c.dateLivraisonPrevue)}</dd><dt>Dépôt</dt><dd>{c.depot.libelle}</dd><dt>Notes</dt><dd>{c.notes}</dd>
          {data.demandePrix && <><dt>Demande de prix</dt><dd><Link to={`/achats/commandes/${data.demandePrix.id}`}>{data.demandePrix.numero}</Link></dd></>}</dl></div>
      </div>
      <div className="carte">
        <table className="table">
          <thead><tr><th>Code</th><th>Désignation</th><th className="num">Commandé</th><th className="num">Reçu</th><th className="num">Reliquat</th><th className="num">PU HT</th><th className="num">Rem.</th><th className="num">TVA</th><th className="num">Total HT</th></tr></thead>
          <tbody>
            {c.lignes.map((x: any) => (
              <tr key={x.id}><td>{x.article?.code}</td><td>{x.designation}</td><td className="num">{qte(x.quantite)}</td><td className="num">{qte(x.quantiteRecue)}</td>
                <td className="num">{qte(Math.max(0, x.quantite - x.quantiteRecue))}</td><td className="num">{money(x.prixUnitaireHt)}</td><td className="num">{x.remisePct || ""}</td>
                <td className="num">{x.tauxTvaValeur} %</td><td className="num">{money(x.montantHt)}</td></tr>
            ))}
          </tbody>
          <tfoot>
            <tr><td colSpan={8}>Total HT</td><td className="num">{money(c.totalHt)}</td></tr>
            <tr><td colSpan={8}>TVA</td><td className="num">{money(c.totalTva)}</td></tr>
            <tr><td colSpan={8}>Total TTC</td><td className="num">{money(c.totalTtc)}</td></tr>
          </tfoot>
        </table>
      </div>
      {data.receptions.length > 0 && (
        <div className="carte"><h2>Réceptions</h2>
          <table className="table"><tbody>{data.receptions.map((r: any) => <tr key={r.id}><td><Link to={`/achats/receptions/${r.id}`}>{r.numero}</Link></td><td>{date(r.date)}</td><td>BL {r.referenceBl}{r.annulee && <small className="rouge"> (annulée)</small>}</td><td className="num">{money(r.totalHt)}</td></tr>)}</tbody></table>
        </div>
      )}
    </>
  );
}

export function Proposition() {
  const l = useListes();
  const nav = useNavigate();
  const [depotId, setDepotId] = useState<number | null>(null);
  const [tout, setTout] = useState(false);
  const { data } = useLoad<any[]>(`/achats/proposition${qs({ depotId, tout })}`);
  const [sel, setSel] = useState<Record<string, { quantite: number; fournisseurId: number | null; coche: boolean }>>({});
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const s: any = {};
    data?.forEach((x) => { s[`${x.articleId}-${x.depotId}`] = { quantite: x.proposee, fournisseurId: x.fournisseurId, coche: x.proposee > 0 && !!x.fournisseurId }; });
    setSel(s);
  }, [data]);
  const lignes = data?.filter((x) => sel[`${x.articleId}-${x.depotId}`]?.coche) ?? [];
  return (
    <>
      <PageHeader titre="Proposition de réapprovisionnement (min / max)">
        <Link className="btn" to="/achats/commandes">Bons de commande</Link>
        <button className="btn primaire" disabled={!lignes.length} onClick={async () => {
          const choix = lignes.map((x) => { const s = sel[`${x.articleId}-${x.depotId}`]; return { articleId: x.articleId, depotId: x.depotId, quantite: s.quantite, fournisseurId: s.fournisseurId }; });
          if (choix.some((c) => !c.fournisseurId)) return setErr("Chaque ligne cochée doit avoir un fournisseur (fournisseur principal de l'article).");
          const r = await action(() => api.post("/achats/proposition/generer", { lignes: choix }), setErr, `Générer les bons de commande pour ${choix.length} ligne(s) ?`);
          if (r) { window.alert(`${r.length} bon(s) de commande brouillon créé(s).`); nav("/achats/commandes?statut=Brouillon"); }
        }}>Générer les bons de commande ({lignes.length})</button>
      </PageHeader>
      <Info>Stock projeté = stock actuel + reliquats des commandes en cours. Si projeté ≤ minimum, la quantité proposée remonte au maximum (arrondie au multiple et à la quantité minimale de commande). Un bon brouillon est créé par fournisseur et par dépôt.</Info>
      <Erreur msg={err} />
      <div className="filtres">
        <select value={depotId ?? ""} onChange={(e) => setDepotId(e.target.value ? Number(e.target.value) : null)}><Options items={l?.depots} vide="Tous mes dépôts" /></select>
        <label><input type="checkbox" checked={tout} onChange={(e) => setTout(e.target.checked)} /> Afficher aussi les articles au-dessus du minimum</label>
      </div>
      <table className="table edit">
        <thead><tr><th></th><th>Article</th><th>Dépôt</th><th className="num">Stock</th><th className="num">En commande</th><th className="num">Min</th><th className="num">Max</th><th style={{ width: 110 }}>À commander</th><th>Fournisseur</th><th className="num">Prix achat</th><th className="num">Montant</th></tr></thead>
        <tbody>
          {data?.map((x) => {
            const k = `${x.articleId}-${x.depotId}`;
            const s = sel[k];
            if (!s) return null;
            return (
              <tr key={k}>
                <td><input type="checkbox" checked={s.coche} onChange={(e) => setSel({ ...sel, [k]: { ...s, coche: e.target.checked } })} /></td>
                <td><Link to={`/articles/${x.articleId}`}>{x.code}</Link> {x.designation}</td><td>{x.depot}</td>
                <td className={`num ${x.stock <= x.min ? "rouge" : ""}`}>{qte(x.stock)}</td><td className="num">{qte(x.enCommande)}</td><td className="num">{qte(x.min)}</td><td className="num">{qte(x.max)}</td>
                <td><input type="number" step="any" value={s.quantite} onChange={(e) => setSel({ ...sel, [k]: { ...s, quantite: Number(e.target.value) } })} /></td>
                <td>{x.fournisseur ?? <span className="rouge">Aucun fournisseur principal</span>}</td>
                <td className="num">{money(x.prixAchat)}</td><td className="num">{money(s.quantite * x.prixAchat)}</td>
              </tr>
            );
          })}
          {data?.length === 0 && <tr><td colSpan={11} className="vide">Aucun article à réapprovisionner. Définissez les seuils min/max sur les fiches articles.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

export function ReceptionsList() {
  const [f, setF] = useFiltres();
  const l = useListes();
  const { data } = useLoad<any[]>(`/achats/receptions${qs(parametres(f))}`);
  const champs: ChampFiltre[] = [
    { type: "texte", cle: "numero", label: "N° de réception" },
    { type: "tiers", cle: "fournisseurId", label: "Fournisseur", tiers: "fournisseur" },
    { type: "dates", du: "du", au: "au", label: "Date" },
    { type: "select", cle: "depotId", label: "Dépôt", tous: "Tous mes dépôts", options: (l?.depots ?? []).map((d: any) => [String(d.id), d.libelle] as [string, string]) },
    { type: "texte", cle: "q", label: "Recherche", placeholder: "BL fournisseur, fournisseur, n° de commande…", large: true },
    { type: "case", cle: "nonFacturees", label: "Non facturées" },
  ];
  const [attente, setAttente] = useState(false);
  const { data: enAttente } = useLoad<any[]>(attente ? `/achats/commandes${qs({ enAttente: true })}` : null, [attente]);
  return (
    <>
      <PageHeader titre="Réceptions fournisseurs">
        <Link className="btn" to="/achats/commandes">Bons de commande</Link>
        <button className="btn d-creer" onClick={() => setAttente(!attente)}>Réceptionner une commande</button>
        <Link className="btn primaire d-creer" to="/achats/receptions/nouveau">+ Réception sans commande</Link>
      </PageHeader>
      {attente && (
        <div className="carte"><h2>Commandes en attente de réception</h2>
          <table className="table">
            <thead><tr><th>N°</th><th>Date</th><th>Fournisseur</th><th>Dépôt</th><th>Statut</th><th className="num">Reçu</th><th></th></tr></thead>
            <tbody>
              {enAttente?.map((c) => (
                <tr key={c.id}><td><Link to={`/achats/commandes/${c.id}`}>{c.numero}</Link></td><td>{date(c.date)}</td><td>{c.fournisseur}</td><td>{c.depot}</td>
                  <td><Badge statut={c.statut} libelle={STATUTS_BC[c.statut]} /></td><td className="num">{c.avancement} %</td>
                  <td><Link className="btn primaire d-creer" to={`/achats/receptions/nouveau?bc=${c.id}`}>Réceptionner</Link></td></tr>
              ))}
              {enAttente?.length === 0 && <tr><td colSpan={7} className="vide">Aucune commande en attente de réception.</td></tr>}
            </tbody>
          </table>
        </div>
      )}
      <BarreFiltres champs={champs} f={f} setF={setF} />
      <table className="table">
        <thead><tr><th>N°</th><th>Date</th><th>Fournisseur</th><th>Dépôt</th><th>Commande</th><th>BL fournisseur</th><th className="num">Lignes</th><th className="num">Valeur HT</th><th>Facture</th></tr></thead>
        <tbody>
          {data?.map((r) => (
            <tr key={r.id} className={r.annulee ? "inactif" : ""}><td><Link to={`/achats/receptions/${r.id}`}>{r.numero}</Link></td><td>{date(r.date)}</td><td>{r.fournisseur}</td><td>{r.depot}</td>
              <td>{r.bonCommandeId && <Link to={`/achats/commandes/${r.bonCommandeId}`}>{r.commande}</Link>}</td><td>{r.referenceBl}</td>
              <td className="num">{r.nbLignes}</td><td className="num">{money(r.totalHt)}</td>
              <td>{r.annulee ? <span className="badge b-gris">{r.remplaceeParId ? "corrigée" : "annulée"}</span>
                : r.factureAchatId ? <Link to={`/achats/factures/${r.factureAchatId}`}>{r.facture}</Link> : <Link className="badge b-orange" to="/achats/a-facturer">à facturer</Link>}</td></tr>
          ))}
        </tbody>
      </table>
    </>
  );
}

/** Étiquettes des articles reçus : une par unité. */
function EtiquettesReception({ id }: { id: number }) {
  const l = useListes();
  const peut = usePeut();
  if (!l?.parametres.etiquettesActive || !peut("etiquettes")) return null;
  return <a className="btn" href={`/impression/etiquettes?reception=${id}`} target="_blank">Étiquettes</a>;
}

export function ReceptionView() {
  const { id } = useParams();
  const nav = useNavigate();
  const { data: r, reload } = useLoad(`/achats/receptions/${id}`, [id]);
  const [err, setErr] = useState<string | null>(null);
  if (!r) return null;
  const modifiable = !r.annulee && !r.factureAchatId;
  return (
    <>
      <PageHeader titre={`Réception ${r.numero}`}>
        <Link className="btn" to="/achats/receptions">← Liste</Link>
        {modifiable && <Link className="btn d-modifier" to={`/achats/receptions/nouveau?remplace=${r.id}`}>Modifier</Link>}
        {modifiable && <button className="btn danger d-supprimer" onClick={async () => {
          const motif = window.prompt(`Annuler la réception ${r.numero} ? Le stock reçu ressort du dépôt et les quantités du bon de commande sont rétablies. Motif :`);
          if (motif === null) return;
          if (await action(() => api.post(`/achats/receptions/${r.id}/annuler`, { motif }), setErr)) reload();
        }}>Annuler la réception</button>}
        {!r.factureAchatId && <button className="btn danger d-supprimer" onClick={async () => {
          if (await action(() => api.del(`/achats/receptions/${r.id}`).then(() => true), setErr, r.annulee
            ? `Supprimer la réception annulée ${r.numero} et ses mouvements ?`
            : `Supprimer la réception ${r.numero} ? Le stock reçu ressort du dépôt, les quantités redeviennent attendues sur le bon de commande, puis la réception et ses mouvements sont supprimés.`))
            nav(r.bonCommandeId ? `/achats/commandes/${r.bonCommandeId}` : "/achats/receptions");
        }}>Supprimer</button>}
        {!r.annulee && <EtiquettesReception id={r.id} />}
        <button className="btn" onClick={() => window.print()}>Imprimer</button>
      </PageHeader>
      <Erreur msg={err} />
      {r.factureAchatId && !r.annulee && <p className="aide">Réception facturée par la <Link to={`/achats/factures/${r.factureAchatId}`}>facture fournisseur</Link> : pour la modifier ou la supprimer, modifiez (remise en brouillon) ou supprimez d'abord cette facture.</p>}
      {r.annulee && <div className="alerte avertissement">Réception {r.remplaceeParId ? <>corrigée — remplacée par <Link to={`/achats/receptions/${r.remplaceeParId}`}>la réception corrigée</Link></> : "annulée"}{r.motifAnnulation ? ` (${r.motifAnnulation})` : ""} : son stock est ressorti.</div>}
      {r.factureAchatId && <Info>Réception facturée : pour la corriger, supprimez d'abord la facture fournisseur, ou faites un retour fournisseur.</Info>}
      <div className="carte"><dl className="infos">
        <dt>Fournisseur</dt><dd>{r.fournisseur?.raisonSociale}</dd><dt>Dépôt</dt><dd>{r.depot?.libelle}</dd><dt>Date</dt><dd>{date(r.date)}</dd>
        <dt>BL fournisseur</dt><dd>{r.referenceBl}</dd>{r.bonCommande && <><dt>Commande</dt><dd><Link to={`/achats/commandes/${r.bonCommandeId}`}>{r.bonCommande.numero}</Link></dd></>}
      </dl></div>
      <table className="table">
        <thead><tr><th>Article</th><th className="num">Qté</th><th className="num">Coût unit.</th><th>Lot</th><th>Expiration</th><th>N° de série</th><th className="num">Valeur</th></tr></thead>
        <tbody>{r.lignes.map((x: any) => <tr key={x.id}><td>{x.article?.code} {x.article?.designation}</td><td className="num">{qte(x.quantite)}</td><td className="num">{money(x.coutUnitaire)}</td>
          <td>{x.numeroLot}</td><td>{date(x.dateExpiration)}</td><td><small>{x.numerosSerie}</small></td><td className="num">{money(x.quantite * x.coutUnitaire)}</td></tr>)}</tbody>
        <tfoot><tr><td colSpan={6}>Total HT</td><td className="num">{money(r.totalHt)}</td></tr></tfoot>
      </table>
    </>
  );
}

export function ReceptionForm() {
  const [sp] = useSearchParams();
  const nav = useNavigate();
  const l = useListes();
  const [r, setR] = useState<any>(null);
  const [fourn, setFourn] = useState("");
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    const bcId = sp.get("bc");
    const remplace = sp.get("remplace");
    if (remplace) api.get(`/achats/receptions/${remplace}`).then((x) => {
      setFourn(x.fournisseur ? `${x.fournisseur.code} — ${x.fournisseur.raisonSociale}` : "");
      setR({ remplaceId: x.id, numeroRemplace: x.numero, bonCommandeId: x.bonCommandeId, fournisseurId: x.fournisseurId, depotId: x.depotId, date: x.date,
        referenceBl: x.referenceBl ?? "", notes: x.notes ?? "", solderBonCommande: false,
        lignes: x.lignes.map((y: any) => ({ article: y.article, articleId: y.articleId, ligneBonCommandeId: y.ligneBonCommandeId, reliquat: null,
          quantite: y.quantite, coutUnitaire: y.coutUnitaire, zoneId: y.zoneId, numeroLot: y.numeroLot ?? "", dateExpiration: y.dateExpiration,
          dateFabrication: y.dateFabrication, prixVenteLot: y.prixVenteLot, numerosSerie: (y.numerosSerie ?? "").split(",").join("\n") })) });
    });
    else if (bcId) api.get(`/achats/commandes/${bcId}`).then((d) => {
      const c = d.commande;
      setFourn(c.fournisseur.raisonSociale);
      setR({ bonCommandeId: c.id, fournisseurId: c.fournisseurId, depotId: c.depotId, date: today(), referenceBl: "", notes: "", solderBonCommande: false,
        lignes: c.lignes.filter((x: any) => x.quantite > x.quantiteRecue).map((x: any) => ({
          article: x.article, articleId: x.articleId, ligneBonCommandeId: x.id, reliquat: x.quantite - x.quantiteRecue,
          quantite: x.quantite - x.quantiteRecue, coutUnitaire: r3(x.prixUnitaireHt * (1 - x.remisePct / 100)), zoneId: null,
          numeroLot: "", dateExpiration: null, dateFabrication: null, prixVenteLot: null, numerosSerie: "",
        })) });
    });
    else if (l) setR({ bonCommandeId: null, fournisseurId: null, depotId: l.depots[0]?.id, date: today(), referenceBl: "", notes: "", lignes: [] });
  }, [sp, l]);
  if (!r || !l) return null;
  const b = bind(r, setR);
  const zones = l.depots.find((d: any) => d.id === r.depotId)?.zones ?? [];
  const majL = (i: number, p: any) => setR({ ...r, lignes: r.lignes.map((x: any, j: number) => (j === i ? { ...x, ...p } : x)) });
  // Même article reçu en plusieurs lots (ou n° de série saisis à part) : ligne copiée sous la ligne i, une unité prise sur celle-ci
  function autreLot(i: number) {
    const x = r.lignes[i];
    const pris = x.quantite > 1 ? 1 : 0;
    const copie = { ...x, copie: true, reliquat: null, quantite: pris || 1, numeroLot: "", dateExpiration: null, dateFabrication: null, prixVenteLot: null, numerosSerie: "" };
    const lignes = [...r.lignes];
    lignes[i] = { ...x, quantite: x.quantite - pris };
    lignes.splice(i + 1, 0, copie);
    setR({ ...r, lignes });
  }
  // Quantité saisie par ligne de commande (lignes copiées « + Autre lot » comprises) et reliquat de chacune
  const saisiParLigne: Record<number, number> = {};
  const reliquats: Record<number, number> = {};
  r.lignes.forEach((x: any) => {
    if (!x.ligneBonCommandeId) return;
    saisiParLigne[x.ligneBonCommandeId] = (saisiParLigne[x.ligneBonCommandeId] ?? 0) + (Number(x.quantite) || 0);
    if (x.reliquat != null) reliquats[x.ligneBonCommandeId] = x.reliquat;
  });
  const depasse = (x: any) => x.ligneBonCommandeId && reliquats[x.ligneBonCommandeId] != null && saisiParLigne[x.ligneBonCommandeId] > reliquats[x.ligneBonCommandeId] + 1e-6;
  async function valider() {
    if (!r.fournisseurId) return setErr("Choisissez un fournisseur.");
    const trop = r.lignes.find(depasse);
    if (trop) return setErr(`${trop.article?.code ?? ""} ${trop.article?.designation ?? ""} : ${qte(saisiParLigne[trop.ligneBonCommandeId])} saisi(s) pour un reliquat de ${qte(reliquats[trop.ligneBonCommandeId])}. Réduisez la quantité ; le reste pourra être reçu dans une autre réception.`);
    const { numeroRemplace, ...saisie } = r;
    const res = await action(() => api.post("/achats/receptions", { ...saisie, lignes: r.lignes.map(({ article, reliquat, copie, ...x }: any) => x) }), setErr,
      r.remplaceId ? `Enregistrer la correction ? La réception ${numeroRemplace} est annulée (son stock ressort) et remplacée par cette nouvelle réception.`
        : "Valider la réception ? Le stock, les lots / n° de série et les coûts seront mis à jour.");
    if (res) nav(`/achats/receptions/${res.id}`);
  }
  return (
    <>
      <PageHeader titre={r.remplaceId ? `Modifier la réception ${r.numeroRemplace}` : r.bonCommandeId ? "Réception de commande" : "Réception sans commande"}>
        <button className="btn" onClick={() => nav(-1)}>Annuler</button>
        <button className="btn primaire d-modifier" onClick={valider}>Valider la réception</button>
      </PageHeader>
      <Erreur msg={err} />
      <div className="carte form-grille">
        <Field label="Fournisseur" large>{r.bonCommandeId ? <b>{fourn}</b> :
          <TierPicker type="fournisseur" value={r.fournisseurId} label={fourn} onChange={(t) => { setR({ ...r, fournisseurId: t.id }); setFourn(`${t.code} — ${t.raisonSociale}`); }} />}</Field>
        <Field label="Dépôt"><select {...b.select("depotId")} disabled={!!r.bonCommandeId}><Options items={l.depots} vide={false} /></select></Field>
        <Field label="Date"><input {...b.date("date")} /></Field>
        <Field label="N° BL fournisseur"><input {...b.text("referenceBl")} /></Field>
        {r.bonCommandeId && !r.remplaceId && <div className="field large"><small>Recevez seulement ce qui est livré : le reste de la commande reste attendu et pourra être reçu dans une ou plusieurs autres réceptions, jusqu'à la quantité commandée.</small></div>}
        {r.bonCommandeId && <div className="field checks"><span>Reliquats</span><label><input {...b.check("solderBonCommande")} /> Solder la commande (reliquats abandonnés)</label></div>}
      </div>
      <div className="carte">
        <table className="table edit">
          <thead><tr><th>Article</th>{r.bonCommandeId && <th className="num">Reliquat</th>}<th style={{ width: 90 }}>Qté reçue</th><th style={{ width: 110 }}>Coût unit. HT</th><th>Zone</th><th>Traçabilité</th><th></th></tr></thead>
          <tbody>
            {r.lignes.map((x: any, i: number) => (
              <tr key={i}>
                <td>{x.article?.code} <small>{x.article?.designation}</small></td>
                {r.bonCommandeId && <td className={`num ${depasse(x) ? "rouge" : ""}`}>{x.reliquat == null ? (x.copie ? "↳" : "—") : <>{qte(x.reliquat)}
                  {saisiParLigne[x.ligneBonCommandeId] < x.reliquat - 1e-6 && <><br /><small>reste {qte(x.reliquat - saisiParLigne[x.ligneBonCommandeId])} après</small></>}
                  {depasse(x) && <><br /><small>dépassé</small></>}</>}</td>}
                <td><input type="number" step="any" value={x.quantite} onChange={(e) => majL(i, { quantite: Number(e.target.value) })} /></td>
                <td><input type="number" step="any" value={x.coutUnitaire} onChange={(e) => majL(i, { coutUnitaire: Number(e.target.value) })} /></td>
                <td><select value={x.zoneId ?? ""} onChange={(e) => majL(i, { zoneId: e.target.value ? Number(e.target.value) : null })}><Options items={zones} label="code" /></select></td>
                <td>
                  {x.article?.suivi === "Lot" && <div className="trace">
                    <input placeholder="N° de lot *" value={x.numeroLot} onChange={(e) => majL(i, { numeroLot: e.target.value })} />
                    {x.article?.gereExpiration && <label>Exp. * <input type="date" value={x.dateExpiration ?? ""} onChange={(e) => majL(i, { dateExpiration: e.target.value || null })} /></label>}
                    <label>Fab. <input type="date" value={x.dateFabrication ?? ""} onChange={(e) => majL(i, { dateFabrication: e.target.value || null })} /></label>
                    {x.article?.modePrix === "ParLot" && <input type="number" step="any" placeholder="Prix vente lot (option)" value={x.prixVenteLot ?? ""} onChange={(e) => majL(i, { prixVenteLot: e.target.value === "" ? null : Number(e.target.value) })} />}
                  </div>}
                  {x.article?.suivi === "Serie" && <textarea rows={2} placeholder={`${x.quantite} n° de série (un par ligne)`} value={x.numerosSerie} onChange={(e) => majL(i, { numerosSerie: e.target.value })} />}
                  {x.article?.suivi === "Aucun" && <small>—</small>}
                  {(x.article?.suivi === "Lot" || x.article?.suivi === "Serie") && <button type="button" className="btn lien" onClick={() => autreLot(i)}
                    title="Ajouter une ligne pour le même article (autre lot, autres n° de série)">{x.article?.suivi === "Lot" ? "+ Autre lot" : "+ Autre ligne"}</button>}
                </td>
                <td>{(!r.bonCommandeId || r.remplaceId || x.copie) && <button className="btn lien" onClick={() => setR({ ...r, lignes: r.lignes.filter((_: any, j: number) => j !== i) })}>✕</button>}</td>
              </tr>
            ))}
            {(!r.bonCommandeId || r.remplaceId) && <tr className="ajout"><td colSpan={7}>
              <ArticlePicker vue="achat" usage="achat" stockable label="" placeholder="+ Ajouter un article reçu…" onChange={async (a) => {
                // Article jamais stocké dans les dépôts de l'utilisateur : lu quand même pour une réception (vue « achat »)
                let full: any, p: any;
                try { full = (await api.get(`/articles/${a.id}?vue=achat`)).article; p = await prixAchat(a.id, r.fournisseurId); setErr(null); }
                catch (e: any) { setErr(`${a.code} : ${e.message}`); return; }
                setR((y: any) => ({ ...y, lignes: [...y.lignes, { article: full, articleId: a.id, ligneBonCommandeId: null, quantite: 1, coutUnitaire: r3(p.prixUnitaireHt * (1 - p.remisePct / 100)),
                  zoneId: null, numeroLot: "", dateExpiration: null, dateFabrication: null, prixVenteLot: null, numerosSerie: "" }] }));
              }} />
            </td></tr>}
          </tbody>
        </table>
      </div>
    </>
  );
}
