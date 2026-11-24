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
export function enLettres(montant: number) {
  const e = Math.floor(montant + 1e-9);
  const f = Math.round((montant - e) * 1000);
  let t = `${nombre(e)} dinar${e > 1 ? "s" : ""}`;
  if (f) t += ` et ${nombre(f)} millime${f > 1 ? "s" : ""}`;
  return t[0].toUpperCase() + t.slice(1);
}
