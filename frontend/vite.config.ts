import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

// En développement, /api est relayé vers l'API ASP.NET Core (dotnet run → http://localhost:5000).
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: { "/api": { target: process.env.API_URL ?? "http://localhost:5000", changeOrigin: true } },
  },
  build: {
    rollupOptions: {
      output: {
        // React et le routeur changent rarement : fichier à part, gardé en cache d'une version de l'ERP à l'autre
        manualChunks: { react: ["react", "react-dom", "react-dom/client", "react-router-dom", "scheduler"] },
      },
    },
  },
});
