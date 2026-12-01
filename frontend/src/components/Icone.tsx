/** Icônes au trait (24 × 24) du menu et des écrans. */
/** Tracés d'icônes (24 × 24, trait). */
export const ICONES: Record<string, string> = {
  recherche: "M10.5 18a7.5 7.5 0 1 0 0-15 7.5 7.5 0 0 0 0 15zM16 16l5 5",
  menu: "M4 6h16M4 12h16M4 18h16",
  fermer: "M6 6l12 12M18 6L6 18",
  chevron: "M9 5l7 7-7 7",
  grille: "M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z",
  plus: "M12 5v14M5 12h14",
  calendrier: "M5 5h14v16H5zM8 3v4M16 3v4M5 10h14",
  actualiser: "M20 7v5h-5M4 17v-5h5M6 6a8 8 0 0 1 13 2M18 18a8 8 0 0 1-13-2",
  accueil: "M3 11l9-8 9 8M5 10v10h5v-6h4v6h5V10",
  ventes: "M6 3h9l4 4v14H6zM14 3v5h5M9 13h7M9 17h5",
  encaissements: "M3 7h18v10H3zM3 11h18M7 15h3",
  efacture: "M6 3h9l4 4v14H6zM9 14l2 2 4-4",
  stock: "M3 7l9-4 9 4-9 4zM3 7v10l9 4 9-4V7M12 11v10",
  achats: "M3 6h11v9H3zM14 9h4l3 3v3h-7M7 18a2 2 0 1 0 0-.01M17 18a2 2 0 1 0 0-.01",
  location: "M15 7a4 4 0 1 1-3.9 4.9L4 19v2h3v-2h2v-2h2l1.5-1.5",
  analyse: "M4 20V10M10 20V4M16 20v-7M22 20H2",
  referentiel: "M9 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM2 21a7 7 0 0 1 14 0M17 11a3 3 0 1 0 0-6M22 21a5 5 0 0 0-5-5",
  admin: "M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6zM19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-2.9 1.2V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-2.9-1.2l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1A1.7 1.7 0 0 0 3 14.1H3a2 2 0 1 1 0-4h.1A1.7 1.7 0 0 0 4.6 9l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1A1.7 1.7 0 0 0 10 4.6V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 2.9 1.2l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0 1.2 2.9H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z",
  replier: "M15 6l-6 6 6 6",
  sortie: "M9 21H5V3h4M16 17l5-5-5-5M21 12H9",
  envoi: "M22 2L11 13M22 2l-7 20-4-9-9-4z",
  pos: "M4 4h16v10H4zM8 18h8M12 14v4M7 8h4",
  etiquette: "M3 12V4h8l10 10-8 8zM7.5 7.5h.01",
  cheque: "M2 7h20v10H2zM5 11h7M5 14h4M15 14h4",
  traite: "M5 3h11l3 3v15H5zM8 9h8M8 13h8M8 17h5",
  caisse: "M3 9h18v11H3zM5 9V6h14v3M7 13h4M15 16h2M7 16h4",
  fabrication: "M2 20h20M4 20V10l5 3V10l5 3V10l5 3v7M18 20V4h2v9",
  restauration: "M5 3v5a3 3 0 0 0 6 0V3M8 3v18M17 3v10h4V3h-4v18",
  btp: "M4 21h8M7 21V3h3v18M3 7h19M3 7l4-4h3l9 4M19 7v6M17 13h4v3h-4M14 21v-3h8v3",
  analytique: "M4 3h16v18H4zM8 7h8M8 11h3M8 15h3M8 18h3M15 13v5M18 10v8",
  paie: "M3 6h18v12H3zM3 10h18M7 15h4M15 15h2",
  rh: "M9 7a3 3 0 1 0 0-.01M3 20v-2a5 5 0 0 1 10 0v2M16 3h5v18h-5M18 8h1M18 12h1M18 16h1",
};
export default function Icone({ nom }: { nom: string }) {
  return <svg viewBox="0 0 24 24" width="22" height="22" fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round" aria-hidden><path d={ICONES[nom]} /></svg>;
}

