import { useEffect, useRef } from "react";
import JsBarcode from "jsbarcode";
import QrCode from "./QrCode";

/** EAN-13 valide : 12 ou 13 chiffres avec clé correcte. */
export function estEan13(v: string) {
  if (!/^\d{12,13}$/.test(v)) return false;
  if (v.length === 12) return true;
  const s = [...v.slice(0, 12)].reduce((a, c, i) => a + Number(c) * (i % 2 ? 3 : 1), 0);
  return (10 - (s % 10)) % 10 === Number(v[12]);
}

/** Code-barres (Code 128, EAN-13 ou QR) dessiné en SVG, dimensionné en millimètres. */
export default function CodeBarre({ valeur, type = "Code128", largeurMm, hauteurMm, texte = true, taillePolice = 8 }: {
  valeur: string; type?: string; largeurMm: number; hauteurMm: number; texte?: boolean; taillePolice?: number;
}) {
  const ref = useRef<SVGSVGElement>(null);
  const format = type === "Ean13" && estEan13(valeur) ? "EAN13" : "CODE128";
  useEffect(() => {
    if (type === "Qr" || !ref.current || !valeur) return;
    try {
      JsBarcode(ref.current, valeur, { format, displayValue: texte, fontSize: taillePolice * 2.2, margin: 0, height: 60, width: 2, textMargin: 1, flat: true });
      ref.current.setAttribute("preserveAspectRatio", "none");
    } catch { /* valeur non encodable */ }
  }, [valeur, format, texte, taillePolice, type]);
  if (!valeur) return null;
  if (type === "Qr") return <QrCode valeur={valeur} taille={Math.min(largeurMm, hauteurMm)} unite="mm" />;
  return <svg ref={ref} className="code-barre" style={{ width: `${largeurMm}mm`, height: `${hauteurMm}mm` }} />;
}
