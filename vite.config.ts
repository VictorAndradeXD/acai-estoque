import { defineConfig } from "vite";
import { svelte } from "@sveltejs/vite-plugin-svelte";

// Configuração recomendada pelo Tauri: porta fixa e sem limpar a tela,
// para os logs do Rust continuarem visíveis no terminal.
export default defineConfig({
  plugins: [svelte()],
  clearScreen: false,
  server: {
    port: 1420,
    strictPort: true,
    watch: { ignored: ["**/src-tauri/**"] },
  },
  build: {
    // WebView2 do Windows 11 é Chromium recente.
    target: "chrome120",
    sourcemap: false,
  },
});
