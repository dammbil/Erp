import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { BrowserRouter } from "react-router-dom";
import App from "./App";
import { chargerTraductions, demarrerTraduction } from "./i18n";
import "./styles.css";
import "./themes.css";
import "./modern.css";

// Dictionnaire de la langue chargé avant le premier rendu (rien à charger en français)
chargerTraductions().finally(() => {
  demarrerTraduction();
  createRoot(document.getElementById("root")!).render(
    <StrictMode>
      <BrowserRouter>
        <App />
      </BrowserRouter>
    </StrictMode>,
  );
});
