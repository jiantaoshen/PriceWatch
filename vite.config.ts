import react from "@vitejs/plugin-react";
import { defineConfig, loadEnv } from "vite";
import { databasePath } from "./logic/db.ts";
import { localApi } from "./server/local-api.ts";

export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), "PRICEWATCH_");
  for (const name of ["PRICEWATCH_SQLITE_PATH", "PRICEWATCH_SCHEDULER_ENABLED"]) {
    if (process.env[name] === undefined && env[name] !== undefined) process.env[name] = env[name];
  }
  const local = { host: "127.0.0.1", port: 3000, strictPort: true };
  const database = databasePath().replaceAll("\\", "/");
  return {
    resolve: { tsconfigPaths: true },
    plugins: [react(), {
      name: "pricewatch-local-api",
      configureServer(server) { server.middlewares.use(localApi); },
      configurePreviewServer(server) { server.middlewares.use(localApi); },
    }],
    publicDir: false,
    server: {
      ...local,
      fs: {
        deny: [".env", ".env.*", "*.{crt,pem}", "**/.git/**", "**/data/**", "**/logs/**",
          "**/logic/**", "**/server/**", "**/scheduler/**", "**/scraper/**", "**/tests/**",
          "**/*.sqlite*", "**/*.db", "**/*.scrape.lock", database, `${database}-wal`, `${database}-shm`, `${database}-journal`],
      },
    },
    preview: local,
  };
});
