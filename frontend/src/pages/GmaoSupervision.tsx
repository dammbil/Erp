import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api, qs } from "../api";
import { usePeut } from "../App";
import { Badge, Erreur, Field, Info, Modal, PageHeader, action, useLoad } from "../ui";
import { GmaoNav, PRIORITES } from "./Gmao";
import "./gmao.css";
import { locale } from "../i18n";

/*
 * Supervision des équipements connectés : l'équipement envoie ses alarmes (HTTP, syslog, MQTT) ou l'ERP le lit
 * (HTTP, Modbus TCP, ping) ; une alarme d'avertissement ou de panne ouvre automatiquement une demande d'intervention.
 */

export const PROTOCOLES: Record<string, string> = {
  Webhook: "Envoi HTTP par l'équipement (webhook / API)",
  HttpInterrogation: "Lecture HTTP (l'ERP interroge l'équipement)",
  ModbusTcp: "Modbus TCP (automate, variateur, compteur)",
  Ping: "Présence réseau (ping)",
  Syslog: "Journal syslog (imprimante, onduleur, switch, NAS…)",
  Mqtt: "MQTT (capteurs IoT, passerelle)",
};
const PROTOCOLES_COURTS: Record<string, string> = { Webhook: "Envoi HTTP", HttpInterrogation: "Lecture HTTP", ModbusTcp: "Modbus TCP", Ping: "Ping", Syslog: "Syslog", Mqtt: "MQTT" };
const OPERATEURS: Record<string, string> = {
  Egal: "=", Different: "≠", Superieur: ">", SuperieurOuEgal: "≥", Inferieur: "<", InferieurOuEgal: "≤",
  Contient: "contient", Expression: "correspond à l'expression", Toujours: "à chaque message",
};
export const NIVEAUX: Record<string, string> = { Information: "Information", Avertissement: "Avertissement", Panne: "Panne" };
const NIVEAU_BADGE: Record<string, string> = { Information: "Brouillon", Avertissement: "PayePartiel", Panne: "Annule" };
const STATUTS_DI: Record<string, string> = { Nouvelle: "Nouvelle", Acceptee: "Acceptée", Rejetee: "Rejetée", Annulee: "Annulée" };

const dateHeure = (iso?: string | null) => (iso ? new Date(iso).toLocaleString(locale, { dateStyle: "short", timeStyle: "short" }) : "");
const niveau = (n: string) => <Badge statut={NIVEAU_BADGE[n] ?? n} libelle={NIVEAUX[n] ?? n} />;
const urlAlarmes = () => `${window.location.origin}/api/supervision/alarmes`;

function EtatConnexion({ c }: { c: any }) {
  if (!c.actif) return <Badge statut="Brouillon" libelle="Désactivée" />;
  if (c.enLigne === true) return <Badge statut="Termine" libelle="En ligne" />;
  if (c.enLigne === false) return <Badge statut="Annule" libelle="Hors ligne" />;
  return <Badge statut="EnCours" libelle="En attente du premier contact" />;
}

function copier(texte: string) {
  navigator.clipboard?.writeText(texte).catch(() => undefined);
}

/** Valeurs par défaut et modèles de règles selon le protocole. */
const MODELES: Record<string, { libelle: string; variable: string; operateur: string; valeur: string; niveau: string; equipementArrete?: boolean }[]> = {
  Webhook: [
    { libelle: "Défaut signalé par l'équipement", variable: "etat", operateur: "Egal", valeur: "defaut", niveau: "Panne", equipementArrete: true },
    { libelle: "Température élevée", variable: "temperature", operateur: "Superieur", valeur: "80", niveau: "Avertissement" },
  ],
  HttpInterrogation: [
    { libelle: "Équipement en défaut", variable: "status", operateur: "Egal", valeur: "FAULT", niveau: "Panne", equipementArrete: true },
    { libelle: "Réponse HTTP en erreur", variable: "statut_http", operateur: "SuperieurOuEgal", valeur: "400", niveau: "Avertissement" },
  ],
  ModbusTcp: [
    { libelle: "Bit de défaut général", variable: "co:0", operateur: "Egal", valeur: "1", niveau: "Panne", equipementArrete: true },
    { libelle: "Code d'erreur du variateur", variable: "hr:100", operateur: "Different", valeur: "0", niveau: "Panne" },
    { libelle: "Température moteur élevée", variable: "ir:10", operateur: "Superieur", valeur: "85", niveau: "Avertissement" },
  ],
  Ping: [],
  Syslog: [
    { libelle: "Bourrage papier", variable: "message", operateur: "Contient", valeur: "jam", niveau: "Avertissement" },
    { libelle: "Onduleur sur batterie", variable: "message", operateur: "Expression", valeur: "on battery|power fail", niveau: "Panne" },
  ],
  Mqtt: [
    { libelle: "Défaut capteur", variable: "alarm", operateur: "Egal", valeur: "true", niveau: "Panne" },
    { libelle: "Vibration excessive", variable: "vibration", operateur: "Superieur", valeur: "7.1", niveau: "Avertissement" },
  ],
};

const AIDE_VARIABLE: Record<string, string> = {
  Webhook: "Nom d'un champ du JSON envoyé : « code », « message », « temperature », « etat.defaut », « capteurs[0].valeur »…",
  HttpInterrogation: "Nom d'un champ du JSON renvoyé (« status », « alarms[0].code »), « message » pour une réponse en texte, « statut_http » pour le code HTTP.",
  ModbusTcp: "Registre ou bit : hr:100 (registre de maintien), ir:5 (registre d'entrée), co:3 (bobine), di:0 (entrée TOR). Adresses à partir de 0 ; suffixe :s entier signé, :u32, :s32, :f réel 32 bits (ex. ir:10:f).",
  Ping: "Variable « ping_ms » (temps de réponse en millisecondes). L'absence de réponse déclenche l'alarme « équipement injoignable ».",
  Syslog: "« message », « severite » (0 urgence … 3 erreur, 4 avertissement, 6 information), « programme », « hote ».",
  Mqtt: "Nom d'un champ du JSON publié (« temperature », « etat.defaut »), « message » pour un contenu en texte, « sujet » pour le sujet reçu.",
};

const EXEMPLES: Record<string, string> = {
  Webhook: '{ "code": "E104", "niveau": "panne", "message": "Surchauffe moteur", "temperature": 92.5 }',
  HttpInterrogation: '{ "status": "FAULT", "temperature": 71, "alarms": [ { "code": "E12" } ] }',
  ModbusTcp: '{ "hr:100": 12, "co:0": 1 }',
  Ping: '{ "ping_ms": 4 }',
  Syslog: "<11>Dec 13 10:42:00 onduleur1 upsd[321]: UPS on battery, power failure",
  Mqtt: '{ "temperature": 41.2, "vibration": 8.3, "alarm": false }',
};

// ───────────────────────── Onglet « Connexion » de l'équipement ─────────────────────────

export function ConnexionsEquipement({ equipementId, reforme, codes }: { equipementId: number; reforme: boolean; codes: any[] }) {
  const { data, reload, error } = useLoad<any>(`/gmao/equipements/${equipementId}/connexions`, [equipementId]);
  const [edition, setEdition] = useState<any>(null);
  const [test, setTest] = useState<{ c: any; mode: "tester" | "simuler" } | null>(null);
  const [err, setErr] = useState<string | null>(null);
  const peut = usePeut();
  useEffect(() => { const t = window.setInterval(reload, 30000); return () => window.clearInterval(t); }, [reload]);
  if (!data) return <Erreur msg={error} />;
  return (
    <>
      <Erreur msg={err} />
      {data.connexions.length === 0 && (
        <Info>Connectez l'équipement pour que ses pannes et ses avertissements ouvrent automatiquement une demande d'intervention :
          l'équipement envoie ses alarmes à l'ERP (HTTP, syslog, MQTT), ou l'ERP le lit à intervalle régulier (HTTP, Modbus TCP, ping).</Info>
      )}
      {!reforme && peut("gmao", "creer") && <p><button className="btn primaire" onClick={() => setEdition({})}>+ Connecter l'équipement</button></p>}
      {data.connexions.map((c: any) => (
        <div className="carte sup-connexion" key={c.id}>
          <div className="sup-entete">
            <h2>{c.libelle}</h2>
            <EtatConnexion c={c} />
            <span className="aide">{PROTOCOLES[c.protocole]}</span>
            <span style={{ flex: 1 }} />
            {peut("gmao", "modifier") && c.protocole !== "Webhook" && c.protocole !== "Syslog" && <button className="btn petit" onClick={() => setTest({ c, mode: "tester" })}>Tester la connexion</button>}
            <button className="btn petit" onClick={() => setTest({ c, mode: "simuler" })}>Simuler un message</button>
            {peut("gmao", "modifier") && <button className="btn petit" onClick={() => setEdition(c)}>Modifier</button>}
            {peut("gmao", "supprimer") && <button className="btn petit danger" onClick={async () => {
              if (await action(() => api.del(`/gmao/connexions/${c.id}`), setErr, "Supprimer cette connexion ? Le journal des alarmes est conservé.")) reload();
            }}>Supprimer</button>}
          </div>
          <dl className="gmao-dl">
            {(c.url || c.hote) && c.protocole !== "Webhook" && <><dt>Adresse</dt><dd><span data-no-i18n>{c.url ?? `${c.hote}${c.port ? `:${c.port}` : ""}`}{c.protocole === "Mqtt" && ` · ${c.sujet}`}</span>{c.protocole === "ModbusTcp" && <span>{` · esclave ${c.uniteModbus}`}</span>}</dd></>}
            {["HttpInterrogation", "ModbusTcp", "Ping"].includes(c.protocole) && <><dt>Lecture</dt><dd>{`toutes les ${c.intervalleSecondes} s`}</dd></>}
            <dt>Dernier contact</dt><dd>{dateHeure(c.dernierContact) || "jamais"}</dd>
            {c.derniereErreur && <><dt>Erreur</dt><dd className="rouge"><span data-no-i18n>{c.derniereErreur}</span> {c.echecsConsecutifs > 1 && <small>{`(${c.echecsConsecutifs} échecs consécutifs)`}</small>}</dd></>}
            {c.alarmePerteConnexion && (["HttpInterrogation", "ModbusTcp", "Ping", "Mqtt"].includes(c.protocole) || c.silenceMinutes) && <><dt>Perte de connexion</dt><dd>{`${NIVEAUX[c.niveauPerteConnexion]} après ${["HttpInterrogation", "ModbusTcp", "Ping", "Mqtt"].includes(c.protocole) ? `${c.echecsAvantAlarme} échec(s)` : c.silenceMinutes ? `${c.silenceMinutes} min sans message` : "—"}`}</dd></>}
          </dl>
          {c.protocole === "Webhook" && <ConfigWebhook c={c} onJeton={reload} setErr={setErr} />}
          {c.protocole === "Syslog" && (data.syslogPort > 0
            ? <Info>{`Sur l'équipement, envoyez le journal syslog (UDP) vers l'adresse du serveur ERP, port ${data.syslogPort}. Seuls les messages venant de l'adresse « ${c.hote} » sont pris en compte.`}</Info>
            : <div className="alerte erreur">La réception syslog est désactivée : indiquez un port UDP dans Administration › Modules › Maintenance (GMAO).</div>)}
          <h3 className="gmao-titre">Règles d'alarme</h3>
          {c.regles.length === 0
            ? <p className="aide">{c.demandeSurAlarmeNonPrevue ? "Aucune règle : les alarmes envoyées avec un niveau (panne, avertissement) ouvrent une demande." : "Aucune règle."}</p>
            : <table className="table"><thead><tr><th>Règle</th><th>Condition</th><th>Gravité</th><th>Priorité</th><th></th></tr></thead><tbody>
              {c.regles.map((r: any) => <tr key={r.id} className={r.actif ? "" : "gmao-barre"}><td>{r.libelle}</td>
                <td data-no-i18n>{r.variable} {OPERATEURS[r.operateur]} {r.operateur !== "Toujours" && r.valeur}</td>
                <td>{niveau(r.niveau)}</td><td>{r.niveau === "Information" ? "—" : PRIORITES[r.priorite]}</td><td>{r.equipementArrete && <small>arrêt de l'équipement</small>}</td></tr>)}
            </tbody></table>}
          {c.dernieresValeurs && Object.keys(c.dernieresValeurs).length > 0 && (
            <details className="sup-valeurs"><summary>{`Dernières valeurs reçues (${Object.keys(c.dernieresValeurs).length})`}</summary>
              <table className="table"><tbody>{Object.entries(c.dernieresValeurs).map(([k, v]) => <tr key={k}><td data-no-i18n>{k}</td><td data-no-i18n>{String(v)}</td></tr>)}</tbody></table>
            </details>
          )}
        </div>
      ))}
      {data.alarmes.length > 0 && <>
        <h3 className="gmao-titre">Alarmes (60 derniers jours)</h3>
        <TableAlarmes alarmes={data.alarmes} onChange={reload} />
      </>}
      {edition && <ModalConnexion equipementId={equipementId} existant={edition.id ? edition : null} codes={codes} onClose={(ok) => { setEdition(null); if (ok) reload(); }} />}
      {test && <ModalTest c={test.c} mode={test.mode} onClose={() => { setTest(null); reload(); }} />}
    </>
  );
}

function ConfigWebhook({ c, onJeton, setErr }: { c: any; onJeton: () => void; setErr: (m: string | null) => void }) {
  const peut = usePeut();
  const jeton = c.jeton ?? "";
  const complet = !jeton.endsWith("…");
  const exemple = `curl -X POST ${urlAlarmes()} \\\n  -H "X-Equipement-Jeton: ${jeton}" -H "Content-Type: application/json" \\\n  -d '{"code":"E104","niveau":"panne","message":"Surchauffe moteur"}'`;
  return (
    <div className="sup-webhook">
      <p className="aide">Configurez l'équipement, son automate, sa passerelle ou son logiciel (SCADA, Node-RED, Home Assistant…) pour envoyer ses alarmes à cette adresse :</p>
      <dl className="gmao-dl">
        <dt>Adresse (POST)</dt><dd><code data-no-i18n>{urlAlarmes()}</code> <button className="btn lien" onClick={() => copier(urlAlarmes())}>Copier</button></dd>
        <dt>Jeton</dt><dd><code data-no-i18n>{jeton}</code> {complet && <button className="btn lien" onClick={() => copier(jeton)}>Copier</button>}
          {peut("gmao", "modifier") && <button className="btn lien" onClick={async () => {
            if (await action(() => api.post(`/gmao/connexions/${c.id}/jeton`, {}), setErr, "Générer un nouveau jeton ? L'ancien ne sera plus accepté : il faudra reconfigurer l'équipement.")) onJeton();
          }}>Nouveau jeton</button>}</dd>
        {complet && <><dt>Adresse simple (GET)</dt><dd><code data-no-i18n>{`${urlAlarmes()}?jeton=${jeton}&code=E104&niveau=panne&message=Surchauffe`}</code></dd></>}
      </dl>
      <p className="aide">Le jeton se passe dans l'en-tête « X-Equipement-Jeton » (ou « Authorization: Bearer »). Champs reconnus : code, niveau (panne, avertissement, info, ok pour la fin de l'alarme), message, et toute mesure testée par les règles.
        Les appareils qui ne savent qu'appeler une adresse (relais IP, caméras, boîtiers d'alarme) utilisent l'adresse simple.</p>
      {complet && <pre className="sup-code" data-no-i18n>{exemple}</pre>}
    </div>
  );
}

// ───────────────────────── Formulaire de connexion ─────────────────────────

function ModalConnexion({ equipementId, existant, codes, onClose }: { equipementId: number; existant: any; codes: any[]; onClose: (ok: boolean) => void }) {
  const [s, setS] = useState<any>(() => existant ? { ...existant, motDePasse: null, regles: existant.regles.map((r: any) => ({ ...r })) } : {
    libelle: "", protocole: "Webhook", actif: true, hote: "", port: null, url: "", sujet: "", uniteModbus: 1, tls: false, utilisateur: "", motDePasse: null,
    intervalleSecondes: 60, alarmePerteConnexion: true, echecsAvantAlarme: 3, silenceMinutes: null, niveauPerteConnexion: "Panne", demandeSurAlarmeNonPrevue: true,
    regles: MODELES.Webhook.map((m) => ({ ...m, priorite: m.niveau === "Panne" ? "Haute" : "Normale", actif: true })),
  });
  const [err, setErr] = useState<string | null>(null);
  const p = s.protocole;
  const lu = ["HttpInterrogation", "ModbusTcp", "Ping"].includes(p);
  const set = (k: string, v: any) => setS({ ...s, [k]: v });
  const setRegle = (i: number, k: string, v: any) => setS({ ...s, regles: s.regles.map((r: any, j: number) => (j === i ? { ...r, [k]: v } : r)) });
  const modes = codes.filter((c) => c.type === "Mode" && c.actif);
  const changerProtocole = (np: string) => {
    const vide = s.regles.length === 0 || (!existant && JSON.stringify(s.regles.map((r: any) => r.variable)) === JSON.stringify((MODELES[p] ?? []).map((m) => m.variable)));
    setS({
      ...s, protocole: np,
      port: np === "ModbusTcp" ? 502 : np === "Mqtt" ? 1883 : null,
      regles: vide ? (MODELES[np] ?? []).map((m) => ({ ...m, priorite: m.niveau === "Panne" ? "Haute" : "Normale", actif: true })) : s.regles,
      silenceMinutes: ["Webhook", "Syslog", "Mqtt"].includes(np) ? s.silenceMinutes : null,
    });
  };
  const enregistrer = async () => {
    const corps = { ...s, port: s.port || null, silenceMinutes: s.silenceMinutes || null, regles: s.regles.map((r: any) => ({ ...r, id: r.id ?? null })) };
    const r = await action(() => existant ? api.put(`/gmao/connexions/${existant.id}`, corps) : api.post(`/gmao/equipements/${equipementId}/connexions`, corps), setErr);
    if (r) onClose(true);
  };
  return (
    <Modal titre={existant ? "Modifier la connexion" : "Connecter l'équipement"} onClose={() => onClose(false)} large>
      <Erreur msg={err} />
      <div className="form-grille">
        <Field label="Moyen de connexion" large><select value={p} onChange={(e) => changerProtocole(e.target.value)} disabled={!!existant}>
          {Object.entries(PROTOCOLES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        <Field label="Libellé"><input value={s.libelle ?? ""} onChange={(e) => set("libelle", e.target.value)} placeholder={PROTOCOLES_COURTS[p]} /></Field>
        <div className="field checks"><span>État</span><label><input type="checkbox" checked={s.actif} onChange={(e) => set("actif", e.target.checked)} /> Supervision active</label></div>
        {p === "HttpInterrogation" && <Field label="Adresse à interroger *" large aide="Page d'état de l'équipement : JSON (champs testés par les règles) ou texte"><input data-no-i18n value={s.url ?? ""} onChange={(e) => set("url", e.target.value)} placeholder="http://192.168.1.50/api/status" /></Field>}
        {["ModbusTcp", "Ping", "Syslog", "Mqtt"].includes(p) && <Field label={p === "Mqtt" ? "Serveur MQTT *" : "Adresse IP ou nom de l'équipement *"} aide={p === "Syslog" ? "Adresse d'où viennent les messages, ou nom d'hôte indiqué dans le message" : undefined}>
          <input data-no-i18n value={s.hote ?? ""} onChange={(e) => set("hote", e.target.value)} placeholder={p === "Mqtt" ? "192.168.1.10" : "192.168.1.50"} /></Field>}
        {["ModbusTcp", "Mqtt"].includes(p) && <Field label="Port"><input type="number" min={1} max={65535} value={s.port ?? ""} onChange={(e) => set("port", Number(e.target.value) || null)} placeholder={p === "Mqtt" ? (s.tls ? "8883" : "1883") : "502"} /></Field>}
        {p === "ModbusTcp" && <Field label="N° d'esclave (unit id)"><input type="number" min={0} max={255} value={s.uniteModbus} onChange={(e) => set("uniteModbus", Number(e.target.value))} /></Field>}
        {p === "Mqtt" && <Field label="Sujet *" aide="Jokers permis : + (un niveau), # (la suite)"><input data-no-i18n value={s.sujet ?? ""} onChange={(e) => set("sujet", e.target.value)} placeholder="usine/presse1/#" /></Field>}
        {p === "Mqtt" && <div className="field checks"><span>Sécurité</span><label><input type="checkbox" checked={s.tls} onChange={(e) => set("tls", e.target.checked)} /> Connexion chiffrée (TLS)</label></div>}
        {["HttpInterrogation", "Mqtt"].includes(p) && <>
          <Field label="Utilisateur" aide={p === "HttpInterrogation" ? "Vide : le mot de passe est envoyé comme jeton (Bearer)" : undefined}><input value={s.utilisateur ?? ""} onChange={(e) => set("utilisateur", e.target.value)} autoComplete="off" /></Field>
          <Field label={p === "HttpInterrogation" && !s.utilisateur ? "Jeton d'accès" : "Mot de passe"} aide={existant?.motDePasseDefini ? "Laisser vide pour conserver l'actuel" : undefined}>
            <input type="password" value={s.motDePasse ?? ""} onChange={(e) => set("motDePasse", e.target.value)} autoComplete="new-password" /></Field>
        </>}
        {lu && <Field label="Lire toutes les (secondes)"><input type="number" min={10} max={86400} value={s.intervalleSecondes} onChange={(e) => set("intervalleSecondes", Number(e.target.value))} /></Field>}
      </div>

      <h3 className="gmao-titre">Perte de connexion</h3>
      <div className="form-grille">
        <div className="field checks large"><span>Alarme</span><label><input type="checkbox" checked={s.alarmePerteConnexion} onChange={(e) => set("alarmePerteConnexion", e.target.checked)} />
          {lu || p === "Mqtt" ? " Alarme « équipement injoignable » s'il ne répond plus" : " Alarme si l'équipement n'envoie plus rien"}</label></div>
        {s.alarmePerteConnexion && <>
          {lu || p === "Mqtt"
            ? <Field label="Après combien d'échecs consécutifs"><input type="number" min={1} max={100} value={s.echecsAvantAlarme} onChange={(e) => set("echecsAvantAlarme", Number(e.target.value))} /></Field>
            : <Field label="Silence toléré (minutes)" aide="Vide : pas de contrôle (l'équipement n'envoie qu'en cas d'alarme)"><input type="number" min={1} value={s.silenceMinutes ?? ""} onChange={(e) => set("silenceMinutes", Number(e.target.value) || null)} /></Field>}
          <Field label="Gravité"><select value={s.niveauPerteConnexion} onChange={(e) => set("niveauPerteConnexion", e.target.value)}>{Object.entries(NIVEAUX).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Field>
        </>}
        {["Webhook", "Mqtt", "Syslog", "HttpInterrogation"].includes(p) && <div className="field checks large"><span>Sans règle</span><label><input type="checkbox" checked={s.demandeSurAlarmeNonPrevue} onChange={(e) => set("demandeSurAlarmeNonPrevue", e.target.checked)} />
          {p === "Syslog" ? " Les messages d'erreur (gravité 0 à 3) et d'avertissement (4) ouvrent une demande même sans règle" : " Une alarme envoyée avec son niveau (panne, avertissement) ouvre une demande même sans règle"}</label></div>}
      </div>

      <h3 className="gmao-titre">Règles d'alarme</h3>
      <p className="aide">{AIDE_VARIABLE[p]} Une règle « Information » est seulement journalisée ; « Avertissement » et « Panne » ouvrent une demande d'intervention, une seule tant que l'alarme reste active.</p>
      <div className="sup-regles">
        <table className="table">
          <thead><tr><th style={{ width: 200 }}>Libellé</th><th style={{ width: 120 }}>Variable</th><th style={{ width: 170 }}>Condition</th><th style={{ width: 120 }}>Valeur</th><th style={{ width: 150 }}>Gravité</th><th style={{ width: 120 }}>Priorité</th><th style={{ width: 50 }}>Arrêt</th><th style={{ width: 190 }}>Mode de défaillance</th><th style={{ width: 50 }}>Active</th><th style={{ width: 30 }}></th></tr></thead>
          <tbody>
            {s.regles.map((r: any, i: number) => (
              <tr key={i}>
                <td><input value={r.libelle ?? ""} onChange={(e) => setRegle(i, "libelle", e.target.value)} placeholder="Défaut moteur" /></td>
                <td><input data-no-i18n value={r.variable ?? ""} onChange={(e) => setRegle(i, "variable", e.target.value)} placeholder={p === "ModbusTcp" ? "hr:100" : "code"} /></td>
                <td><select value={r.operateur} onChange={(e) => setRegle(i, "operateur", e.target.value)}>{Object.entries(OPERATEURS).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></td>
                <td>{r.operateur !== "Toujours" && <input data-no-i18n value={r.valeur ?? ""} onChange={(e) => setRegle(i, "valeur", e.target.value)} />}</td>
                <td><select value={r.niveau} onChange={(e) => setS({ ...s, regles: s.regles.map((x: any, j: number) => j === i ? { ...x, niveau: e.target.value, priorite: e.target.value === "Panne" ? "Haute" : "Normale", equipementArrete: e.target.value === "Panne" && x.equipementArrete } : x) })}>
                  {Object.entries(NIVEAUX).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></td>
                <td>{r.niveau !== "Information" && <select value={r.priorite ?? "Normale"} onChange={(e) => setRegle(i, "priorite", e.target.value)}>{Object.entries(PRIORITES).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>}</td>
                <td>{r.niveau === "Panne" && <input type="checkbox" title="L'alarme signifie que l'équipement est arrêté" checked={!!r.equipementArrete} onChange={(e) => setRegle(i, "equipementArrete", e.target.checked)} />}</td>
                <td><select value={r.modeDefaillanceId ?? ""} onChange={(e) => setRegle(i, "modeDefaillanceId", Number(e.target.value) || null)}>
                  <option value="">—</option>{modes.map((m) => <option key={m.id} value={m.id}>{m.code} — {m.libelle}</option>)}</select></td>
                <td><input type="checkbox" checked={r.actif !== false} onChange={(e) => setRegle(i, "actif", e.target.checked)} /></td>
                <td><button className="btn lien" onClick={() => setS({ ...s, regles: s.regles.filter((_: any, j: number) => j !== i) })} aria-label="Retirer la règle">✕</button></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <button className="btn" onClick={() => set("regles", [...s.regles, { libelle: "", variable: "", operateur: "Egal", valeur: "", niveau: "Panne", priorite: "Haute", equipementArrete: false, actif: true }])}>+ Ajouter une règle</button>
      <div className="actions" style={{ marginTop: 12 }}><span style={{ flex: 1 }} />
        <button className="btn" onClick={() => onClose(false)}>Annuler</button>
        <button className="btn primaire" onClick={enregistrer}>Enregistrer</button>
      </div>
    </Modal>
  );
}

// ───────────────────────── Test et simulation ─────────────────────────

function ModalTest({ c, mode, onClose }: { c: any; mode: "tester" | "simuler"; onClose: () => void }) {
  const [contenu, setContenu] = useState(EXEMPLES[c.protocole] ?? "");
  const [r, setR] = useState<any>(null);
  const [err, setErr] = useState<string | null>(null);
  const [encours, setEncours] = useState(false);
  const lancer = async () => {
    setEncours(true); setR(null);
    const res = await action(() => mode === "tester" ? api.post(`/gmao/connexions/${c.id}/tester`, {}) : api.post(`/gmao/connexions/${c.id}/simuler`, { contenu }), setErr);
    setEncours(false);
    if (res) setR(res);
  };
  useEffect(() => { if (mode === "tester") void lancer(); /* eslint-disable-next-line react-hooks/exhaustive-deps */ }, []);
  return (
    <Modal titre={mode === "tester" ? `Tester la connexion — ${c.libelle}` : `Simuler un message — ${c.libelle}`} onClose={onClose} large>
      <Erreur msg={err} />
      {mode === "simuler" && <>
        <p className="aide">Collez un exemple de ce que l'équipement envoie ou renvoie : les règles sont évaluées sans rien enregistrer ni ouvrir de demande.</p>
        <textarea rows={5} className="sup-code" data-no-i18n value={contenu} onChange={(e) => setContenu(e.target.value)} style={{ width: "100%" }} />
        <p><button className="btn primaire" onClick={lancer} disabled={encours}>Évaluer les règles</button></p>
      </>}
      {encours && <p className="aide">{mode === "tester" ? "Lecture de l'équipement…" : "Évaluation…"}</p>}
      {r && <>
        {r.ok ? <Info>{mode === "tester" ? "L'équipement a répondu." : "Message analysé."}</Info> : <div className="alerte erreur">{`Échec : ${r.erreur}`}</div>}
        {r.explicite && <p>Alarme envoyée par l'équipement : <b data-no-i18n>{r.explicite.code ?? "—"}</b> {r.explicite.retourNormal ? "retour à la normale" : r.explicite.niveau && niveau(r.explicite.niveau)} <span data-no-i18n>{r.explicite.message}</span></p>}
        <div className="gmao-grille">
          <div>
            <h3 className="gmao-titre">Variables lues</h3>
            <table className="table"><tbody>{Object.entries(r.variables ?? {}).map(([k, v]) => <tr key={k}><td data-no-i18n>{k}</td><td data-no-i18n>{String(v)}</td></tr>)}
              {Object.keys(r.variables ?? {}).length === 0 && <tr><td className="vide">Aucune.</td></tr>}</tbody></table>
          </div>
          <div>
            <h3 className="gmao-titre">Règles</h3>
            <table className="table"><tbody>{(r.regles ?? []).map((x: any) => (
              <tr key={x.id}><td>{x.libelle}<br /><small data-no-i18n>{x.condition}</small></td><td data-no-i18n>{x.lu ?? <small>absente</small>}</td>
                <td>{x.declenchee ? niveau(x.niveau) : <Badge statut="Termine" libelle="Normale" />}</td></tr>))}
              {(r.regles ?? []).length === 0 && <tr><td className="vide">Aucune règle.</td></tr>}</tbody></table>
          </div>
        </div>
      </>}
      <div className="actions" style={{ marginTop: 12 }}><span style={{ flex: 1 }} />
        {mode === "tester" && <button className="btn" onClick={lancer} disabled={encours}>Relancer</button>}
        <button className="btn" onClick={onClose}>Fermer</button>
      </div>
    </Modal>
  );
}

// ───────────────────────── Journal des alarmes ─────────────────────────

function TableAlarmes({ alarmes, onChange, equipement }: { alarmes: any[]; onChange: () => void; equipement?: boolean }) {
  const [err, setErr] = useState<string | null>(null);
  const peut = usePeut();
  const modif = peut("gmao", "modifier");
  return (
    <>
      <Erreur msg={err} />
      <table className="table">
        <thead><tr><th>Début</th>{equipement && <th>Équipement</th>}<th>Gravité</th><th>Alarme</th><th className="num">Répétitions</th><th>État</th><th>Demande</th><th></th></tr></thead>
        <tbody>
          {alarmes.map((a) => (
            <tr key={a.id} className={a.active && a.niveau !== "Information" ? "gmao-retard" : a.active ? "" : "sup-levee"}>
              <td>{dateHeure(a.date)}{a.occurrences > 1 && <><br /><small>{`dernière : ${dateHeure(a.derniereOccurrence)}`}</small></>}</td>
              {equipement && <td><Link to={`/gmao/equipements/${a.equipementId}`}>{a.equipement}</Link>{a.connexion && <><br /><small>{a.connexion}</small></>}</td>}
              <td>{niveau(a.niveau)}</td>
              <td className="pre">{a.code && <b data-no-i18n>{a.code} </b>}<span data-no-i18n>{a.message}</span></td>
              <td className="num">{a.occurrences}</td>
              <td>{a.active ? <Badge statut="Annule" libelle="Active" /> : <Badge statut="Termine" libelle="Terminée" />}
                {a.retourNormalLe && <><br /><small>{dateHeure(a.retourNormalLe)}</small></>}
                {a.acquitteLe && <><br /><small>{`vue par ${a.acquittePar}`}</small></>}</td>
              <td>{a.demande ? <>{peut("gmao-demandes") ? <Link to="/gmao/demandes">{a.demande}</Link> : a.demande}<br /><small>{STATUTS_DI[a.demandeStatut] ?? ""}</small></>
                : a.niveau !== "Information" && a.active ? <small>sans demande (équipement en maintenance ou à l'arrêt)</small> : null}</td>
              <td>{modif && <>
                {!a.acquitteLe && <button className="btn petit" onClick={async () => { if (await action(() => api.post(`/gmao/alarmes/${a.id}/acquitter`, {}), setErr)) onChange(); }}>Vu</button>}
                {a.active && <button className="btn petit" onClick={async () => { if (await action(() => api.post(`/gmao/alarmes/${a.id}/clore`, {}), setErr, "Terminer cette alarme ? Une nouvelle occurrence ouvrira une nouvelle alarme.")) onChange(); }}>Terminer</button>}
              </>}</td>
            </tr>
          ))}
          {alarmes.length === 0 && <tr><td colSpan={equipement ? 8 : 7} className="vide">Aucune alarme.</td></tr>}
        </tbody>
      </table>
    </>
  );
}

// ───────────────────────── Page « Supervision » ─────────────────────────

export function GmaoSupervision() {
  const [actives, setActives] = useState(false);
  const [niv, setNiv] = useState("");
  const [jours, setJours] = useState(7);
  const { data: d, error, reload } = useLoad<any>(`/gmao/supervision${qs({ actives: actives || null, niveau: niv || null, jours })}`, [actives, niv, jours]);
  useEffect(() => { const t = window.setInterval(reload, 30000); return () => window.clearInterval(t); }, [reload]);
  return (
    <>
      <PageHeader titre="Supervision des équipements connectés">
        <button className="btn" onClick={reload}>Actualiser</button>
      </PageHeader>
      <GmaoNav />
      <Erreur msg={error} />
      {d && <>
        <div className="kpis">
          <div className="kpi"><span>Connexions actives</span><b>{d.total}</b></div>
          <div className="kpi"><span>En ligne</span><b>{d.enLigne}</b></div>
          <div className={`kpi${d.horsLigne ? " alerte-kpi" : ""}`}><span>Hors ligne</span><b>{d.horsLigne}</b></div>
          <div role="button" tabIndex={0} className={`kpi clic${d.alarmesActives ? " alerte-kpi" : ""}`} onClick={() => setActives(true)} onKeyDown={(e) => { if (e.key === "Enter") setActives(true); }}><span>Alarmes actives</span><b>{d.alarmesActives}</b></div>
        </div>
        {d.connexions.length === 0 && <Info>Aucun équipement connecté. Ouvrez la fiche d'un équipement, onglet « Connexion », pour le relier à l'ERP : ses pannes ouvriront automatiquement une demande d'intervention.</Info>}
        {d.connexions.length > 0 && <>
          <h3 className="gmao-titre">Équipements connectés</h3>
          <table className="table">
            <thead><tr><th>Équipement</th><th>Connexion</th><th>Moyen</th><th>État</th><th>Dernier contact</th><th>Erreur</th></tr></thead>
            <tbody>{d.connexions.map((c: any) => (
              <tr key={c.id}><td><Link to={`/gmao/equipements/${c.equipementId}?onglet=connexion`}>{c.equipement}</Link> <span className={`gmao-crit c-${c.criticite}`}>{c.criticite}</span></td>
                <td>{c.libelle}{c.adresse && <><br /><small data-no-i18n>{c.adresse}</small></>}</td><td>{PROTOCOLES_COURTS[c.protocole]}</td>
                <td><EtatConnexion c={c} /></td><td>{dateHeure(c.dernierContact) || "jamais"}</td><td className="rouge">{c.derniereErreur}</td></tr>
            ))}</tbody>
          </table>
        </>}
        <h3 className="gmao-titre">Journal des alarmes</h3>
        <div className="filtres">
          <label><input type="checkbox" checked={actives} onChange={(e) => setActives(e.target.checked)} /> Alarmes actives seulement</label>
          <select value={niv} onChange={(e) => setNiv(e.target.value)}><option value="">Toutes gravités</option>{Object.entries(NIVEAUX).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select>
          {!actives && <select value={jours} onChange={(e) => setJours(Number(e.target.value))}>
            <option value={1}>24 heures</option><option value={7}>7 jours</option><option value={30}>30 jours</option><option value={90}>90 jours</option></select>}
        </div>
        <TableAlarmes alarmes={d.evenements} onChange={reload} equipement />
        {d.syslogPort > 0 && <p className="aide">{`Réception syslog : port UDP ${d.syslogPort}.`}</p>}
      </>}
    </>
  );
}
