export class ApiError extends Error {
  constructor(public status: number, message: string) {
    super(message);
  }
}

let minuteur: ReturnType<typeof setTimeout> | undefined;
function signalerAction() {
  clearTimeout(minuteur);
  minuteur = setTimeout(() => window.dispatchEvent(new Event("erp:compteurs")), 1500);
}

async function request<T>(method: string, url: string, body?: unknown): Promise<T> {
  const form = body instanceof FormData;
  const res = await fetch(`/api${url}`, {
    method,
    credentials: "same-origin",
    headers: body !== undefined && !form ? { "Content-Type": "application/json" } : undefined,
    body: body === undefined ? undefined : form ? (body as FormData) : JSON.stringify(body),
  });
  if (res.status === 401 && !url.startsWith("/auth/")) {
    window.location.href = "/connexion";
    throw new ApiError(401, "Session expirée");
  }
  if (!res.ok) {
    let msg = `Erreur ${res.status}`;
    try {
      const j = await res.json();
      msg = j.message ?? j.title ?? (j.errors ? Object.values(j.errors).flat().join(" ") : msg);
    } catch { /* corps vide */ }
    throw new ApiError(res.status, msg);
  }
  // Une action a peut-être traité une demande : les bulles du menu se mettent à jour (regroupé sur 1,5 s)
  if (method !== "GET" && !url.startsWith("/auth/")) signalerAction();
  if (res.status === 204) return undefined as T;
  const text = await res.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

export const api = {
  get: <T = any>(url: string) => request<T>("GET", url),
  post: <T = any>(url: string, body: unknown = {}) => request<T>("POST", url, body),
  put: <T = any>(url: string, body: unknown) => request<T>("PUT", url, body),
  del: <T = any>(url: string) => request<T>("DELETE", url),
  /** Envoi de fichier (multipart/form-data). */
  envoyer: <T = any>(url: string, donnees: FormData) => request<T>("POST", url, donnees),
};

export function qs(params: Record<string, unknown>) {
  const p = new URLSearchParams();
  Object.entries(params).forEach(([k, v]) => {
    if (v !== undefined && v !== null && v !== "") p.set(k, String(v));
  });
  const s = p.toString();
  return s ? `?${s}` : "";
}
