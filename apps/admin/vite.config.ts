import vue from "@vitejs/plugin-vue";
import { defineConfig } from "vite";
import { getAdminManualChunk } from "./src/admin-build";

export default defineConfig({
  base: "/admin/",
  plugins: [vue()],
  build: {
    chunkSizeWarningLimit: 900,
    rollupOptions: {
      output: {
        manualChunks: getAdminManualChunk
      }
    }
  },
  server: {
    port: 3001,
    proxy: {
      "/api": "http://localhost:5080"
    }
  }
});
