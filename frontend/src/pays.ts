// Édition Jordanie : devise, gouvernorats et libellés réglementaires.

/** Devise des documents : dinar jordanien, 1 000 fils. */
export const DEVISE = "JOD";
export const SOUS_UNITE = "fils";

/** Gouvernorats jordaniens (codes ISO 3166-2:JO utilisés par JoFotara) : code, nom, nom arabe. */
export const GOUVERNORATS: [string, string, string][] = [
  ["JO-AM", "Amman", "العاصمة"], ["JO-IR", "Irbid", "إربد"], ["JO-AZ", "Zarqa", "الزرقاء"], ["JO-BA", "Balqa", "البلقاء"],
  ["JO-MA", "Mafraq", "المفرق"], ["JO-JA", "Jerash", "جرش"], ["JO-AJ", "Ajloun", "عجلون"], ["JO-MD", "Madaba", "مادبا"],
  ["JO-KA", "Karak", "الكرك"], ["JO-AT", "Tafilah", "الطفيلة"], ["JO-MN", "Ma'an", "معان"], ["JO-AQ", "Aqaba", "العقبة"],
];

/** États JoFotara (mêmes valeurs que les états El Fatoora côté serveur). */
export const STATUTS_JO: Record<string, string> = {
  Genere: "XML généré", Envoye: "Envoyée — à vérifier", Accepte: "Acceptée JoFotara", Rejete: "Refusée par JoFotara", Erreur: "Erreur d'envoi",
};
