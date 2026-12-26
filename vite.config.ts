import { resolve } from "node:path";
import tailwindcss from "@tailwindcss/vite";
import react from "@vitejs/plugin-react";
import { defineConfig, loadEnv } from "vite";

export default defineConfig(({ mode }) => {
  const demo = mode === "demo";
  const env = loadEnv(mode, process.cwd(), "PRICEWATCH_");
  const configured = process.env.PRICEWATCH_SQLITE_PATH ?? env.PRICEWATCH_SQLITE_PATH;
  const database = resolve(configured || "data/pricewatch.sqlite3")
    .replaceAll("\\", "/");
  const local = {
    host: "127.0.0.1",
    port: 3000,
    strictPort: true,
    cors: false,
    proxy: demo ? undefined : {
      "^/api(?:/|$)": { target: "http://127.0.0.1:5057", changeOrigin: false },
      "^/ai/": {
        target: "http://127.0.0.1:5191",
        rewrite: (path: string) => path.slice("/ai".length),
      },
    },
  };
  return {
    resolve: { tsconfigPaths: true },
    plugins: [react(), tailwindcss()],
    publicDir: false,
    build: { outDir: demo ? "dist-demo" : "dist" },
    server: {
      ...local,
      fs: {
        deny: [".env", ".env.*", "*.{crt,pem}", "**/.git/**", "**/data/**", "**/logs/**",
          "**/backend/**", "**/scheduler/**", "**/scraper/**", "**/tests/**",
          "**/*.sqlite*", "**/*.db", "**/*.scrape.lock", database, `${database}-wal`, `${database}-shm`, `${database}-journal`],
      },
    },
    preview: local,
  };
});
