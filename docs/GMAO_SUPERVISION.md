# GMAO : supervision des équipements connectés

Un équipement relié à l'ERP signale lui-même ses pannes. Une alarme de gravité « Avertissement » ou « Panne » ouvre automatiquement une **demande d'intervention**. Le demandeur affiché est « Supervision ».

Pour relier un équipement : ouvrez sa fiche, onglet **Connexion et alarmes**, puis **+ Connecter l'équipement**.

La page **Maintenance › Supervision des équipements connectés** donne une vue d'ensemble :
- l'état de chaque connexion : en ligne ou hors ligne ;
- les alarmes en cours ;
- le journal des alarmes.

## Moyens de connexion

| Moyen | Sens | Exemples d'équipements |
|---|---|---|
| Envoi HTTP (webhook / API) | l'équipement envoie | automate ou SCADA avec client HTTP, Node-RED, Home Assistant, passerelle IoT, logiciel constructeur, relais IP, caméra |
| Lecture HTTP | l'ERP interroge (intervalle réglable) | page d'état JSON d'une machine, d'un onduleur ou d'une centrale de mesure |
| Modbus TCP | l'ERP lit des registres ou des bits | automates (Siemens, Schneider…), variateurs, compteurs d'énergie, groupes électrogènes |
| Ping | l'ERP vérifie la présence réseau | tout équipement IP |
| Syslog (UDP) | l'équipement envoie son journal | imprimantes, onduleurs, switchs, NAS, pare-feu |
| MQTT | l'ERP s'abonne à un sujet | capteurs IoT, passerelles LoRaWAN ou Zigbee, Node-RED |

Pour les protocoles propres à un constructeur (OPC UA, Profinet, BACnet, SNMP…), passez par une passerelle qui publie en MQTT ou appelle l'adresse HTTP de l'ERP. Node-RED, Kepware et Ignition savent le faire.

## Envoi HTTP

Requête à envoyer :

```
POST http://<serveur-erp>:8090/api/supervision/alarmes
X-Equipement-Jeton: <jeton de la connexion>
Content-Type: application/json

{ "code": "E104", "niveau": "panne", "message": "Surchauffe moteur", "temperature": 92.5 }
```

- **Corps du message :** un objet, un tableau d'objets ou `{ "evenements": [ ... ] }`.
- **Niveau :** `panne`, `fault`, `critical` ou `error` ouvrent une demande, tout comme `avertissement` ou `warning`. `info` est seulement journalisé. `ok`, `normal` ou `clear` marquent le retour à la normale de l'alarme qui porte le même `code`.
- **Appareils qui ne savent qu'appeler une adresse :** ils utilisent `GET /api/supervision/alarmes?jeton=…&code=…&niveau=…&message=…`.
- **Jeton :** il s'affiche sur la fiche de l'équipement. On peut le régénérer.

## Règles d'alarme

Chaque règle teste une variable :
- un champ JSON (`temperature`, `etat.defaut`, `alarms[0].code`) ;
- `message` pour un texte ou une ligne syslog ;
- un registre Modbus (`hr:100`, `ir:5:f`, `co:3`, `di:0`).

La condition peut être : =, ≠, >, ≥, <, ≤, « contient », une expression régulière, ou « à chaque message ».

Chaque règle précise aussi :
- la gravité ;
- la priorité de la demande ;
- si l'alarme signifie que l'équipement est arrêté (il passe alors « en panne » et l'arrêt est chronométré) ;
- éventuellement, un mode de défaillance ISO 14224, repris sur l'ordre de travail.

Les boutons **Tester la connexion** et **Simuler un message** évaluent les règles sans rien enregistrer.

## Pas de demandes en double

- **Une alarme toujours active** n'ouvre qu'une seule demande. Les répétitions sont comptées.
- **Pour les lectures et les envois d'état** (HTTP, Modbus, MQTT), l'alarme se termine d'elle-même quand la condition redevient fausse.
- **Une alarme qui ne se termine pas d'elle-même**, comme un message syslog, se termine depuis le journal : bouton « Terminer ».
- **Si l'alarme réapparaît après une réparation terminée**, une nouvelle demande est ouverte.
- **Un équipement en maintenance, à l'arrêt ou réformé** : l'alarme est journalisée, mais aucune demande n'est ouverte.
- **Équipement injoignable :** après N lectures en échec, ou après le silence toléré pour un envoi, l'alarme « équipement injoignable » se déclenche.

## Mise en service

1. **Docker :** le port UDP 5514 de la réception syslog est publié par `docker-compose.yml` (variable `ERP_SYSLOG_PORT`). Indiquez ce port dans **Administration › Modules › Maintenance (GMAO)**. Avec la valeur 0, la réception est désactivée.
2. **Windows :** ouvrez le port UDP dans le pare-feu si des équipements envoient leur journal syslog.
3. **Réseau :** le serveur ERP doit joindre les équipements interrogés (HTTP, Modbus 502, MQTT 1883/8883, ping), et les équipements qui envoient doivent joindre l'ERP (port HTTP de l'ERP, UDP syslog).
