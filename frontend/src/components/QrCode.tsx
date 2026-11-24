import { useEffect, useState } from "react";
import QRCode from "qrcode";

/** Image du CEV si TTN l'envoie en image (base64), sinon QR code généré à partir du texte (CEV ou référence TTN). */
function imageBase64(v: string) {
  const b = v.replace(/\s/g, "");
  if (b.startsWith("iVBOR")) return `data:image/png;base64,${b}`;
  if (b.startsWith("/9j/")) return `data:image/jpeg;base64,${b}`;
  if (b.startsWith("R0lGOD")) return `data:image/gif;base64,${b}`;
  return null;
}

export default function QrCode({ valeur, taille = 110, unite = "px" }: { valeur?: string | null; taille?: number; unite?: "px" | "mm" }) {
  const [src, setSrc] = useState<string | null>(null);
  useEffect(() => {
    if (!valeur) { setSrc(null); return; }
    const img = imageBase64(valeur);
    if (img) { setSrc(img); return; }
    QRCode.toDataURL(valeur, { margin: 1, width: 400, errorCorrectionLevel: "M" }).then(setSrc).catch(() => setSrc(null));
  }, [valeur]);
  const dim = `${taille}${unite}`;
  return src ? <img src={src} style={{ width: dim, height: dim }} alt="QR code TTN (CEV)" className="qr" /> : null;
}
