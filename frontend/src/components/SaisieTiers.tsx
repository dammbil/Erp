import { useEffect } from "react";
import { Field } from "../ui";
import { Referentiel, erreurEmail, erreurTelephone, memeNom } from "../coordonnees";

/** Valeur saisie auparavant hors référentiel : reste affichée (et enregistrable telle quelle) jusqu'à ce qu'on la remplace. */
function Ancienne({ valeur, connue }: { valeur?: string | null; connue: boolean }) {
  return valeur && !connue ? <option value={valeur}>{valeur} (saisie libre à corriger)</option> : null;
}

/**
 * Gouvernorat puis ville choisis dans les listes du pays (Paramétrage › Pays, gouvernorats et villes) pour éviter fautes,
 * variantes d'orthographe et doublons. Choisir une ville renseigne son gouvernorat et, s'il est vide, son code postal.
 * Une ancienne saisie écrite autrement (« sfax », « beja ») est remplacée par le nom de la liste. Pays sans gouvernorat : saisie libre.
 */
export function LocaliteSelect({ referentiel: r, pays, gouvernorat, ville, codePostal, onChange, erreur }: {
  referentiel?: Referentiel | null; pays?: string | null; gouvernorat?: string | null; ville?: string | null; codePostal?: string | null;
  onChange: (v: { gouvernorat: string | null; ville: string | null; codePostal?: string | null }) => void; erreur?: string | null;
}) {
  const geo = r?.geographie[(pays ?? "").toUpperCase()];
  // Ancienne saisie : retrouve l'orthographe de la liste (et le gouvernorat d'une ville seule)
  useEffect(() => {
    if (!geo) return;
    const g = geo.find((x) => memeNom(x.nom, gouvernorat));
    const v = ville ? (g ? [g] : geo).flatMap((x) => x.villes).find((x) => memeNom(x, ville)) : undefined;
    const gv = g ?? (v ? geo.find((x) => x.villes.includes(v)) : undefined);
    const ng = gv?.nom ?? gouvernorat ?? null, nv = v ?? ville ?? null;
    if (ng !== (gouvernorat ?? null) || nv !== (ville ?? null)) onChange({ gouvernorat: ng, ville: nv });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [geo, gouvernorat, ville]);
  if (!geo) return (
    <>
      <Field label="Ville"><input value={ville ?? ""} onChange={(e) => onChange({ gouvernorat: gouvernorat ?? null, ville: e.target.value })} /></Field>
      <Field label="Région / province"><input value={gouvernorat ?? ""} onChange={(e) => onChange({ gouvernorat: e.target.value, ville: ville ?? null })} /></Field>
    </>
  );
  const g = geo.find((x) => x.nom === gouvernorat);
  const villes = g ? [g] : geo;
  const villeConnue = !ville || villes.some((x) => x.villes.includes(ville));
  return (
    <>
      <Field label="Gouvernorat">
        <select value={gouvernorat ?? ""} onChange={(e) => {
          const ng = geo.find((x) => x.nom === e.target.value);
          onChange({ gouvernorat: e.target.value || null, ville: ng && ville && !ng.villes.includes(ville) ? null : ville ?? null });
        }}>
          <option value="">— Choisir —</option>
          {geo.map((x) => <option key={x.nom} value={x.nom} data-no-i18n>{x.nom}</option>)}
          <Ancienne valeur={gouvernorat} connue={!!g} />
        </select>
      </Field>
      <Field label="Ville / délégation" erreur={erreur} aide={g ? undefined : "Choisir la ville renseigne son gouvernorat"}>
        <select value={ville ?? ""} onChange={(e) => {
          const v = e.target.value || null;
          const gv = v ? (g ?? geo.find((x) => x.villes.includes(v))) : undefined;
          const cp = v && gv?.codesPostaux?.[v];
          onChange({ gouvernorat: gv?.nom ?? gouvernorat ?? null, ville: v, ...(cp && !codePostal ? { codePostal: cp } : {}) });
        }}>
          <option value="">— Choisir —</option>
          {villes.map((x) => g ? x.villes.map((v) => <option key={v} value={v} data-no-i18n>{v}</option>)
            : <optgroup key={x.nom} label={x.nom}>{x.villes.map((v) => <option key={v} value={v} data-no-i18n>{v}</option>)}</optgroup>)}
          <Ancienne valeur={ville} connue={villeConnue} />
        </select>
      </Field>
    </>
  );
}

const STATUTS: [string, string, string][] = [
  ["actif", "Actif", "Utilisable dans toutes les pièces."],
  ["bloque", "Bloqué", "Aucune nouvelle pièce avec ce tiers : devis, commande, bon de livraison, facture ; côté achats, bon de commande et facture fournisseur. Les brouillons existants de commande ou de facture ne peuvent plus être validés. Sa fiche, son historique et son relevé restent consultables, et ses règlements, paiements et avoirs restent possibles pour solder son compte."],
  ["inactif", "Inactif (archivé)", "Ne figure plus dans les listes de choix et n'accepte aucune nouvelle pièce ; l'historique est conservé."],
];

/** Statut exclusif du tiers : actif, bloqué ou inactif. */
export function StatutTiers({ actif, bloque, onChange }: { actif: boolean; bloque: boolean; onChange: (v: { actif: boolean; bloque: boolean }) => void }) {
  const val = !actif ? "inactif" : bloque ? "bloque" : "actif";
  return (
    <div className="field large statut-tiers" role="radiogroup" aria-label="Statut du tiers">
      <span>Statut</span>
      {STATUTS.map(([k, lib, aide]) => (
        <label key={k} title={aide}>
          <input type="radio" name="statut-tiers" checked={val === k} onChange={() => onChange({ actif: k !== "inactif", bloque: k === "bloque" })} />
          <span><b>{lib}</b><small>{aide}</small></span>
        </label>
      ))}
    </div>
  );
}

/** Contacts : civilité et fonction proposées, nom obligatoire, formats contrôlés, un seul contact principal. */
export function ContactsTiers({ contacts, pays, referentiel: r, onChange, verifier }: {
  contacts: any[]; pays?: string | null; referentiel?: Referentiel | null; onChange: (c: any[]) => void; verifier: boolean;
}) {
  const civilites = r?.civilites ?? ["M.", "Mme", "Mlle", "Dr", "Pr", "Me"];
  const maj = (i: number, champ: string, v: any) => onChange(contacts.map((c, j) => (j === i ? { ...c, [champ]: v } : c)));
  const principal = (i: number) => onChange(contacts.map((c, j) => ({ ...c, principal: j === i })));
  const retirer = (i: number) => {
    const reste = contacts.filter((_, j) => j !== i);
    if (contacts[i].principal && reste.length && !reste.some((c) => c.principal)) reste[0] = { ...reste[0], principal: true };
    onChange(reste);
  };
  return (
    <div className="carte">
      <datalist id="fonctions-contact">{(r?.fonctions ?? []).map((f) => <option key={f} value={f} />)}</datalist>
      <table className="table edit">
        <thead><tr><th>Civilité</th><th>Nom *</th><th>Fonction</th><th>Téléphone</th><th>E-mail</th><th title="Un seul contact principal : il figure sur les pièces et dans l'en-tête de la fiche">Principal</th><th></th></tr></thead>
        <tbody>
          {contacts.map((c, i) => {
            const vide = !(c.nom ?? "").trim() && ((c.telephone ?? "") + (c.email ?? "") + (c.fonction ?? "")).trim() !== "";
            const errTel = erreurTelephone(c.telephone, pays);
            const errMail = erreurEmail(c.email);
            return (
              <tr key={i}>
                <td>
                  <select value={c.civilite ?? ""} onChange={(e) => maj(i, "civilite", e.target.value || null)} aria-label="Civilité">
                    <option value="">—</option>
                    {civilites.map((x) => <option key={x} value={x}>{x}</option>)}
                    {c.civilite && !civilites.includes(c.civilite) && <option value={c.civilite}>{c.civilite}</option>}
                  </select>
                </td>
                <td className={verifier && vide ? "invalide" : ""}>
                  <input value={c.nom ?? ""} required aria-required onChange={(e) => maj(i, "nom", e.target.value)} placeholder="Nom et prénom (obligatoire)" />
                  {verifier && vide && <small className="erreur-champ">Nom obligatoire</small>}
                </td>
                <td><input list="fonctions-contact" value={c.fonction ?? ""} onChange={(e) => maj(i, "fonction", e.target.value)} placeholder="Choisir ou saisir" /></td>
                <td className={errTel && (verifier || c.telephone?.length > 7) ? "invalide" : ""} title={errTel ?? undefined}>
                  <input type="tel" value={c.telephone ?? ""} onChange={(e) => maj(i, "telephone", e.target.value)} />
                  {errTel && (verifier || c.telephone?.length > 7) && <small className="erreur-champ">{errTel}</small>}
                </td>
                <td className={errMail && (verifier || c.email?.includes("@")) ? "invalide" : ""} title={errMail ?? undefined}>
                  <input type="email" value={c.email ?? ""} onChange={(e) => maj(i, "email", e.target.value)} />
                  {errMail && (verifier || c.email?.includes("@")) && <small className="erreur-champ">{errMail}</small>}
                </td>
                <td><input type="radio" name="contact-principal" checked={!!c.principal} onChange={() => principal(i)} aria-label="Contact principal" /></td>
                <td><button className="btn lien" onClick={() => retirer(i)} title="Retirer ce contact">✕</button></td>
              </tr>
            );
          })}
        </tbody>
      </table>
      <button className="btn" onClick={() => onChange([...contacts, { id: 0, nom: "", principal: contacts.length === 0 }])}>+ Contact</button>
      <p className="aide">Le nom est obligatoire. Un seul contact est principal : en choisir un autre retire l'ancien.</p>
    </div>
  );
}

/** Erreurs de format des contacts (bloquent l'enregistrement). */
export const erreursContacts = (contacts: any[], pays?: string | null, origine: any[] = []) =>
  contacts.flatMap((c, i) => {
    const rempli = ((c.nom ?? "") + (c.telephone ?? "") + (c.email ?? "") + (c.fonction ?? "")).trim() !== "";
    if (!rempli) return [];
    // Comme au serveur : un téléphone ou un e-mail déjà enregistré et non modifié ne bloque pas
    const avant = c.id ? origine.find((o) => o.id === c.id) : undefined;
    const change = (k: string) => !avant || (avant[k] ?? "") !== (c[k] ?? "");
    return [
      !(c.nom ?? "").trim() ? `Contact n° ${i + 1} : le nom est obligatoire.` : null,
      change("telephone") ? erreurTelephone(c.telephone, pays, `Contact n° ${i + 1} : téléphone`) : null,
      change("email") && erreurEmail(c.email) ? `Contact n° ${i + 1} : ${erreurEmail(c.email)}` : null,
    ].filter(Boolean) as string[];
  });
