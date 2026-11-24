import { useEffect, useState } from "react";
import QRCode from "qrcode";

/** QR code (image) : référence / contenu fiscal retourné par TTN. */
export default function QrCode({ valeur, taille = 110 }: { valeur?: string | null; taille?: number }) {
  const [src, setSrc] = useState<string | null>(null);
  useEffect(() => {
    if (!valeur) { setSrc(null); return; }
    QRCode.toDataURL(valeur, { margin: 1, width: taille * 2, errorCorrectionLevel: "M" }).then(setSrc).catch(() => setSrc(null));
  }, [valeur, taille]);
  return src ? <img src={src} width={taille} height={taille} alt="QR code TTN" className="qr" /> : null;
}
