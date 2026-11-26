import { useEffect, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api, qs } from "../api";
import TierPicker from "../components/TierPicker";
import { date, money, r3, today } from "../format";
import { Badge, Erreur, Field, Info, Options, PageHeader, action, bind, useListes, useLoad } from "../ui";

export const PERIODICITES_CHARGE: Record<string, string> = {
  Mensuelle: "Mensuelle", Bimestrielle: "Bimestrielle (2 mois)", Trimestrielle: "Trimestrielle", Semestrielle: "Semestrielle", Annuelle: "Annuelle",
};
const MOIS = ["Janv.", "Févr.", "Mars", "Avr.", "Mai", "Juin", "Juil.", "Août", "Sept.", "Oct.", "Nov.", "Déc."];

/** Charges récurrentes (loyer, abonnements, électricité…) : modèles générant les brouillons de factures fournisseurs. */
export function ChargesRecurrentes() {
  const nav = useNavigate();
  const { data, reload } = useLoad<any[]>("/achats/modeles-charges");
  const [err, setErr] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);
  const echues = data?.filter((m) => m.actif && m.prochaineDate <= today()) ?? [];
  return (
    <>
      <PageHeader titre="Charges récurrentes">
        {echues.length > 0 && <button className="btn d-creer" onClick={async () => {
          const r = await action(() => api.post("/achats/modeles-charges/generer-echues"), setErr, `Générer les factures des ${echues.length} charge(s) échue(s) ?`);
          if (r) { setInfo(`${r.ids.length} brouillon(s) de facture créé(s).`); reload(); }
        }}>Générer les charges échues ({echues.length})</button>}
        <Link className="btn primaire d-creer" to="/achats/charges/nouveau">+ Charge récurrente</Link>
      </PageHeader>
      <Info>Chaque charge récurrente crée automatiquement, à sa date, un brouillon de facture fournisseur (vérification toutes les 6 heures). Complétez le numéro de la facture reçue (et le montant s'il est variable : électricité, eau…), puis validez.</Info>
      <Erreur msg={err} />{info && <Info>{info}</Info>}
      <table className="table">
        <thead><tr><th>Charge</th><th>Fournisseur</th><th>Périodicité</th><th>Prochaine facture</th><th className="num">Montant HT</th><th className="num">Factures générées</th><th>État</th></tr></thead>
        <tbody>
          {data?.map((m) => (
            <tr key={m.id} className="clic" onClick={() => nav(`/achats/charges/${m.id}`)}>
              <td><b>{m.libelle}</b>{m.montantVariable && <small className="aide"> · montant variable</small>}</td><td>{m.fournisseur}</td>
              <td>{PERIODICITES_CHARGE[m.periodicite]}</td>
              <td className={m.actif && m.prochaineDate <= today() ? "rouge" : ""}>{date(m.prochaineDate)}{m.dateFin && <small className="aide"> (fin {date(m.dateFin)})</small>}</td>
              <td className="num">{m.montantVariable ? "—" : money(m.montantHt)}</td><td className="num">{m.generees}</td>
              <td>{m.actif ? <Badge statut="Valide" libelle="Active" /> : <Badge statut="Annule" libelle="Inactive" />}</td>
            </tr>
          ))}
          {data?.length === 0 && <tr><td colSpan={7} className="vide">Aucune charge récurrente.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

export function ChargeForm() {
  const { id } = useParams();
  const nav = useNavigate();
  const l = useListes();
  const [m, setM] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  useEffect(() => {
    if (!l) return;
    if (id && id !== "nouveau") api.get(`/achats/modeles-charges/${id}`).then((x) => setM({ ...x, fourn: `${x.fournisseurCode} — ${x.fournisseur}` }));
    else setM({ libelle: "", fournisseurId: null, fourn: "", periodicite: "Mensuelle", prochaineDate: today(), dateFin: null, delaiPaiementJours: null,
      modePaiementId: null, appliquerTimbre: true, montantVariable: false, actif: true, notes: "",
      lignes: [{ designation: "", quantite: 1, prixUnitaireHt: 0, tauxTvaId: l.tva.find((t: any) => t.parDefaut)?.id ?? null, categorieChargeId: null }], factures: [] });
  }, [id, l]);
  if (!m || !l) return <Erreur msg={err} />;
  const b = bind(m, setM);
  const majL = (i: number, p: any) => setM({ ...m, lignes: m.lignes.map((x: any, j: number) => (j === i ? { ...x, ...p } : x)) });
  const ht = m.lignes.reduce((s: number, x: any) => s + r3(x.quantite * x.prixUnitaireHt), 0);
  const tva = m.lignes.reduce((s: number, x: any) => s + r3(x.quantite * x.prixUnitaireHt * (l.tva.find((t: any) => t.id === x.tauxTvaId)?.taux ?? 0) / 100), 0);
  async function enregistrer() {
    const r = await action(() => (m.id ? api.put(`/achats/modeles-charges/${m.id}`, m) : api.post("/achats/modeles-charges", m)), setErr);
    if (r) nav("/achats/charges");
  }
  return (
    <>
      <PageHeader titre={m.id ? `Charge récurrente — ${m.libelle}` : "Nouvelle charge récurrente"}>
        <Link className="btn" to="/achats/charges">← Liste</Link>
        {m.id && <button className="btn danger d-supprimer" onClick={async () => { if (await action(() => api.del(`/achats/modeles-charges/${m.id}`).then(() => true), setErr, "Supprimer cette charge récurrente ? Les factures déjà générées sont conservées.")) nav("/achats/charges"); }}>Supprimer</button>}
        {m.id && m.actif && <button className="btn d-creer" onClick={async () => {
          const r = await action(() => api.post(`/achats/modeles-charges/${m.id}/generer`), setErr, `Générer maintenant la facture du ${date(m.prochaineDate)} ?`);
          if (r) nav(`/achats/factures/${r.id}/modifier`);
        }}>Générer maintenant</button>}
        <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
      </PageHeader>
      <Erreur msg={err} />
      <div className="carte form-grille">
        <Field label="Libellé *" large><input {...b.text("libelle")} placeholder="Loyer du local, abonnement internet…" /></Field>
        <Field label="Fournisseur *" large><TierPicker type="fournisseur" value={m.fournisseurId} label={m.fourn} onChange={(t) => setM({ ...m, fournisseurId: t.id, fourn: `${t.code} — ${t.raisonSociale}`, appliquerTimbre: t.timbreAchat !== false })} /></Field>
        <Field label="Périodicité"><select {...b.select("periodicite", false)}>{Object.entries(PERIODICITES_CHARGE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        <Field label="Prochaine facture le"><input {...b.date("prochaineDate")} /></Field>
        <Field label="Fin (optionnel)"><input type="date" value={m.dateFin ?? ""} onChange={(e) => setM({ ...m, dateFin: e.target.value || null })} /></Field>
        <Field label="Délai de paiement (jours)" aide="Vide = condition du fournisseur"><input type="number" value={m.delaiPaiementJours ?? ""} onChange={(e) => setM({ ...m, delaiPaiementJours: e.target.value === "" ? null : Number(e.target.value) })} /></Field>
        <Field label="Mode de paiement"><select {...b.select("modePaiementId")}><Options items={l.modesPaiement} vide="(du fournisseur)" /></select></Field>
        <div className="field checks large"><span>Options</span>
          <label><input {...b.check("appliquerTimbre")} /> Facture avec timbre fiscal</label>
          <label><input {...b.check("montantVariable")} /> Montant variable (électricité, eau…) : le brouillon est à compléter d'après la facture reçue</label>
          <label><input {...b.check("actif")} /> Active</label>
        </div>
        <Field label="Notes" large><input {...b.text("notes")} /></Field>
      </div>
      <div className="carte">
        <table className="table edit">
          <thead><tr><th>Désignation</th><th style={{ width: 200 }}>Catégorie de charge</th><th style={{ width: 80 }}>Qté</th><th style={{ width: 120 }}>PU HT</th><th style={{ width: 100 }}>TVA</th><th></th></tr></thead>
          <tbody>
            {m.lignes.map((x: any, i: number) => (
              <tr key={i}>
                <td><input value={x.designation} onChange={(e) => majL(i, { designation: e.target.value })} /></td>
                <td><select value={x.categorieChargeId ?? ""} onChange={(e) => {
                  const c = l.categoriesCharge?.find((y: any) => y.id === Number(e.target.value));
                  majL(i, { categorieChargeId: c?.id ?? null, tauxTvaId: c?.tauxTvaId ?? x.tauxTvaId, designation: x.designation || c?.libelle || "" });
                }}><Options items={l.categoriesCharge} vide="— non classé —" /></select></td>
                <td><input type="number" step="any" value={x.quantite} onChange={(e) => majL(i, { quantite: Number(e.target.value) })} /></td>
                <td><input type="number" step="any" value={x.prixUnitaireHt} onChange={(e) => majL(i, { prixUnitaireHt: Number(e.target.value) })} /></td>
                <td><select value={x.tauxTvaId ?? ""} onChange={(e) => majL(i, { tauxTvaId: e.target.value ? Number(e.target.value) : null })}><Options items={l.tva} label={(t) => `${t.taux} %`} vide="0 %" /></select></td>
                <td><button className="btn lien" onClick={() => setM({ ...m, lignes: m.lignes.filter((_: any, j: number) => j !== i) })}>✕</button></td>
              </tr>
            ))}
          </tbody>
        </table>
        <div className="actions">
          <button className="btn" onClick={() => setM({ ...m, lignes: [...m.lignes, { designation: "", quantite: 1, prixUnitaireHt: 0, tauxTvaId: null, categorieChargeId: null }] })}>+ Ligne</button>
          <span style={{ flex: 1 }} /><span>HT <b>{money(ht)}</b> · TVA <b>{money(tva)}</b> · TTC <b>{money(ht + tva + (m.appliquerTimbre ? l.parametres.timbreMontant : 0))}</b></span>
        </div>
      </div>
      {m.factures?.length > 0 && (
        <div className="carte">
          <h2>Factures générées</h2>
          <table className="table">
            <thead><tr><th>Facture</th><th>N° fournisseur</th><th>Date</th><th>Statut</th><th className="num">TTC</th></tr></thead>
            <tbody>{m.factures.map((x: any) => (
              <tr key={x.id}><td><Link to={`/achats/factures/${x.id}`}>{x.numero ?? `brouillon #${x.id}`}</Link></td><td>{x.numeroFournisseur}</td><td>{date(x.date)}</td>
                <td>{x.statut}</td><td className="num">{money(x.totalTtc)}</td></tr>
            ))}</tbody>
          </table>
        </div>
      )}
    </>
  );
}

/** Charges HT par catégorie et par mois. */
export function AnalyseCharges() {
  const [annee, setAnnee] = useState(new Date().getFullYear());
  const { data } = useLoad<any>(`/achats/charges/analyse${qs({ annee })}`, [annee]);
  return (
    <>
      <PageHeader titre="Analyse des charges" />
      <Info>Charges et frais généraux HT (lignes de factures fournisseurs sans article, avoirs déduits), par catégorie et par mois de facture. Classez les lignes avec la colonne « Catégorie de charge » des factures.</Info>
      <div className="filtres"><label>Année <input type="number" value={annee} style={{ width: 90 }} onChange={(e) => setAnnee(Number(e.target.value))} /></label></div>
      {data && (
        <div className="carte" style={{ overflowX: "auto" }}>
          <table className="table">
            <thead><tr><th>Catégorie</th>{MOIS.map((m) => <th key={m} className="num">{m}</th>)}<th className="num">Total HT</th><th className="num">%</th></tr></thead>
            <tbody>
              {data.categories.map((c: any) => (
                <tr key={c.categorie}><td>{c.categorie}</td>{c.mois.map((v: number, i: number) => <td key={i} className="num">{v ? money(v) : ""}</td>)}
                  <td className="num"><b>{money(c.total)}</b></td><td className="num">{data.total ? `${((c.total / data.total) * 100).toFixed(1)} %` : ""}</td></tr>
              ))}
              {data.categories.length === 0 && <tr><td colSpan={15} className="vide">Aucune charge cette année.</td></tr>}
            </tbody>
            <tfoot><tr><td>Total</td>{data.totalMois.map((v: number, i: number) => <td key={i} className="num">{v ? money(v) : ""}</td>)}<td className="num">{money(data.total)}</td><td></td></tr></tfoot>
          </table>
          <p className="aide">TVA récupérable sur ces charges : {money(data.tva)}</p>
        </div>
      )}
    </>
  );
}

/** Échéances fournisseurs non réglées : en retard, à 7 jours, à 30 jours. */
export function EcheancierFournisseurs() {
  const [jusquau, setJusquau] = useState<string | null>(null);
  const { data } = useLoad<any>(`/achats/echeancier${qs({ jusquau })}`, [jusquau]);
  return (
    <>
      <PageHeader titre="Échéancier fournisseurs" />
      {data && <div className="kpis petit">
        <div className="kpi"><span>En retard</span><b className={data.enRetard > 0 ? "rouge" : ""}>{money(data.enRetard)}</b></div>
        <div className="kpi"><span>À 7 jours</span><b>{money(data.sous7)}</b></div>
        <div className="kpi"><span>À 30 jours</span><b>{money(data.sous30)}</b></div>
        <div className="kpi"><span>Total à payer</span><b>{money(data.total)}</b></div>
      </div>}
      <div className="filtres"><label>Jusqu'au <input type="date" value={jusquau ?? ""} onChange={(e) => setJusquau(e.target.value || null)} /></label></div>
      <table className="table">
        <thead><tr><th>Échéance</th><th>Fournisseur</th><th>Facture</th><th>N° fournisseur</th><th>Échéance n°</th><th className="num">Montant</th><th className="num">Reste</th><th></th></tr></thead>
        <tbody>
          {data?.items.map((x: any, i: number) => (
            <tr key={i} className={x.jours < 0 ? "rouge" : ""}>
              <td>{date(x.date)} <small>{x.jours < 0 ? `(${-x.jours} j de retard)` : x.jours === 0 ? "(aujourd'hui)" : `(dans ${x.jours} j)`}</small></td>
              <td><Link to={`/achats/releve?fournisseurId=${x.fournisseurId}`}>{x.fournisseur}</Link></td>
              <td><Link to={`/achats/factures/${x.factureId}`}>{x.numero}</Link></td><td>{x.numeroFournisseur}</td><td>{x.echeance}</td>
              <td className="num">{money(x.montant)}</td><td className="num"><b>{money(x.reste)}</b></td>
              <td><Link className="btn petit dm-paiements-fournisseurs-creer" to={`/achats/paiements/nouveau?fournisseurId=${x.fournisseurId}&factureId=${x.factureId}`}>Payer</Link></td>
            </tr>
          ))}
          {data?.items.length === 0 && <tr><td colSpan={8} className="vide">Aucune échéance à payer.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

/** Relevé de compte fournisseur (factures, avoirs, paiements, solde progressif). */
export function ReleveFournisseur() {
  const [sp] = useSearchParams();
  const [p, setP] = useState<any>({ fournisseurId: Number(sp.get("fournisseurId")) || null, du: `${new Date().getFullYear()}-01-01`, au: today(), label: "" });
  const { data, error } = useLoad<any>(p.fournisseurId ? `/achats/releve${qs({ fournisseurId: p.fournisseurId, du: p.du, au: p.au })}` : null, [p.fournisseurId, p.du, p.au]);
  return (
    <>
      <PageHeader titre="Relevé fournisseur"><button className="btn" onClick={() => window.print()} disabled={!data}>Imprimer</button></PageHeader>
      <div className="filtres no-print">
        <div style={{ minWidth: 320 }}><TierPicker type="fournisseur" value={p.fournisseurId} label={p.label || (data ? `${data.fournisseur.code} — ${data.fournisseur.raisonSociale}` : "")}
          onChange={(t) => setP({ ...p, fournisseurId: t.id, label: `${t.code} — ${t.raisonSociale}` })} /></div>
        <label>Du <input type="date" value={p.du} onChange={(e) => setP({ ...p, du: e.target.value })} /></label>
        <label>Au <input type="date" value={p.au} onChange={(e) => setP({ ...p, au: e.target.value })} /></label>
      </div>
      <Erreur msg={error} />
      {data && (
        <div className="carte">
          <h2>{data.fournisseur.raisonSociale} <small className="aide">{data.fournisseur.code} · MF {data.fournisseur.matriculeFiscal}</small></h2>
          <table className="table">
            <thead><tr><th>Date</th><th>Pièce</th><th>N°</th><th>Libellé</th><th className="num">Débit</th><th className="num">Crédit</th><th className="num">Solde</th></tr></thead>
            <tbody>
              <tr><td>{date(data.du)}</td><td colSpan={5}><i>Solde antérieur</i></td><td className="num">{money(data.soldeAnterieur)}</td></tr>
              {data.lignes.map((x: any, i: number) => (
                <tr key={i}><td>{date(x.date)}</td><td>{x.type}</td>
                  <td>{x.factureId ? <Link to={`/achats/factures/${x.factureId}`}>{x.numero}</Link> : x.numero}</td>
                  <td>{x.libelle}{x.echeance && x.type === "Facture" && <small className="aide"> · éch. {date(x.echeance)}</small>}</td>
                  <td className="num">{x.debit ? money(x.debit) : ""}</td><td className="num">{x.credit ? money(x.credit) : ""}</td><td className="num">{money(x.solde)}</td></tr>
              ))}
            </tbody>
            <tfoot><tr><td colSpan={4}>Totaux de la période — solde dû au {date(data.au)}</td><td className="num">{money(data.totalDebit)}</td><td className="num">{money(data.totalCredit)}</td><td className="num"><b>{money(data.solde)}</b></td></tr></tfoot>
          </table>
          <p className="aide">Crédit : factures du fournisseur (dû). Débit : paiements (montant brut, retenue à la source comprise) et avoirs.</p>
        </div>
      )}
    </>
  );
}
