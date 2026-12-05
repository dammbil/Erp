import { DEVISE } from "./pays";
// Montant en toutes lettres (même algorithme que le serveur).
const U = ["zéro", "un", "deux", "trois", "quatre", "cinq", "six", "sept", "huit", "neuf", "dix", "onze", "douze", "treize",
  "quatorze", "quinze", "seize", "dix-sept", "dix-huit", "dix-neuf"];
const D: Record<number, string> = { 2: "vingt", 3: "trente", 4: "quarante", 5: "cinquante", 6: "soixante" };

function m100(n: number): string {
  if (n < 20) return U[n];
  const d = Math.floor(n / 10), u = n % 10;
  if (d === 7) return u === 1 ? "soixante et onze" : "soixante-" + U[10 + u];
  if (d === 9) return "quatre-vingt-" + U[10 + u];
  if (d === 8) return u === 0 ? "quatre-vingts" : "quatre-vingt-" + U[u];
  return u === 0 ? D[d] : u === 1 ? `${D[d]} et un` : `${D[d]}-${U[u]}`;
}
function m1000(n: number, final: boolean): string {
  const c = Math.floor(n / 100), r = n % 100, p: string[] = [];
  if (c === 1) p.push("cent");
  else if (c > 1) p.push(U[c] + " cent" + (r === 0 && final ? "s" : ""));
  if (r) { let t = m100(r); if (!final && t.endsWith("quatre-vingts")) t = t.slice(0, -1); p.push(t); }
  return p.join(" ");
}
export function nombre(n: number): string {
  if (n === 0) return "zéro";
  const p: string[] = [];
  for (const [v, s, pl] of [[1e9, "milliard", "milliards"], [1e6, "million", "millions"]] as const) {
    const q = Math.floor(n / v); n %= v;
    if (q) p.push(`${nombre(q)} ${q === 1 ? s : pl}`);
  }
  const m = Math.floor(n / 1000); n %= 1000;
  if (m) p.push(m === 1 ? "mille" : `${m1000(m, false)} mille`);
  if (n) p.push(m1000(n, true));
  return p.join(" ");
}
/** Montant en lettres (français) : dinars jordaniens et fils (édition Jordanie), ou dinars et millimes si devise = « TND ». */
export function enLettres(montant: number, devise: string = DEVISE) {
  const e = Math.floor(montant + 1e-9);
  const f = Math.round((montant - e) * 1000);
  const jo = devise !== "TND";
  let t = jo ? `${nombre(e)} ${e > 1 ? "dinars jordaniens" : "dinar jordanien"}` : `${nombre(e)} dinar${e > 1 ? "s" : ""}`;
  if (f) t += jo ? ` et ${nombre(f)} fils` : ` et ${nombre(f)} millime${f > 1 ? "s" : ""}`;
  return t[0].toUpperCase() + t.slice(1);
}

// ---------------------------------------------------------------- Anglais
const EN_U = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen",
  "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"];
const EN_D = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];
function en1000(n: number): string {
  const c = Math.floor(n / 100), r = n % 100, p: string[] = [];
  if (c) p.push(`${EN_U[c]} hundred`);
  if (r) p.push(r < 20 ? EN_U[r] : EN_D[Math.floor(r / 10)] + (r % 10 ? `-${EN_U[r % 10]}` : ""));
  return p.join(c && r ? " and " : " ");
}
export function nombreEn(n: number): string {
  if (n === 0) return "zero";
  const p: string[] = [];
  for (const [v, s] of [[1e9, "billion"], [1e6, "million"], [1e3, "thousand"]] as const) {
    const q = Math.floor(n / v); n %= v;
    if (q) p.push(`${en1000(q)} ${s}`);
  }
  if (n) p.push(en1000(n));
  return p.join(" ");
}

// ---------------------------------------------------------------- Arabe (forme administrative usuelle)
const AR_U = ["صفر", "واحد", "اثنان", "ثلاثة", "أربعة", "خمسة", "ستة", "سبعة", "ثمانية", "تسعة", "عشرة",
  "أحد عشر", "اثنا عشر", "ثلاثة عشر", "أربعة عشر", "خمسة عشر", "ستة عشر", "سبعة عشر", "ثمانية عشر", "تسعة عشر"];
const AR_D = ["", "", "عشرون", "ثلاثون", "أربعون", "خمسون", "ستون", "سبعون", "ثمانون", "تسعون"];
const AR_C = ["", "مائة", "مائتان", "ثلاثمائة", "أربعمائة", "خمسمائة", "ستمائة", "سبعمائة", "ثمانمائة", "تسعمائة"];
function ar1000(n: number): string {
  const c = Math.floor(n / 100), r = n % 100, p: string[] = [];
  if (c) p.push(AR_C[c]);
  if (r) p.push(r < 20 ? AR_U[r] : (r % 10 ? `${AR_U[r % 10]} و${AR_D[Math.floor(r / 10)]}` : AR_D[Math.floor(r / 10)]));
  return p.join(" و");
}
function arGroupe(q: number, un: string, deux: string, pluriel: string): string {
  if (q === 1) return un;
  if (q === 2) return deux;
  if (q >= 3 && q <= 10) return `${ar1000(q)} ${pluriel}`;
  return `${ar1000(q)} ${un}`;
}
export function nombreAr(n: number): string {
  if (n === 0) return AR_U[0];
  const p: string[] = [];
  for (const [v, un, deux, pl] of [[1e9, "مليار", "ملياران", "مليارات"], [1e6, "مليون", "مليونان", "ملايين"], [1e3, "ألف", "ألفان", "آلاف"]] as const) {
    const q = Math.floor(n / v); n %= v;
    if (q) p.push(arGroupe(q, un, deux, pl));
  }
  if (n) p.push(ar1000(n));
  return p.join(" و");
}

/** Montant en toutes lettres dans la langue de l'interface (dinars jordaniens et fils). */
export function montantEnLettres(montant: number, langue: string, devise: string = DEVISE): string {
  const e = Math.floor(montant + 1e-9);
  const f = Math.round((montant - e) * 1000);
  const jo = devise !== "TND";
  if (langue === "en") {
    let t = jo ? `${nombreEn(e)} Jordanian dinar${e > 1 ? "s" : ""}` : `${nombreEn(e)} dinar${e > 1 ? "s" : ""}`;
    if (f) t += jo ? ` and ${nombreEn(f)} fils` : ` and ${nombreEn(f)} millime${f > 1 ? "s" : ""}`;
    return t[0].toUpperCase() + t.slice(1);
  }
  if (langue === "ar") {
    let t = jo ? `${nombreAr(e)} دينار أردني` : `${nombreAr(e)} دينار`;
    if (f) t += jo ? ` و${nombreAr(f)} فلس` : ` و${nombreAr(f)} مليم`;
    return t + (jo ? " فقط لا غير" : "");
  }
  return enLettres(montant, devise);
}
