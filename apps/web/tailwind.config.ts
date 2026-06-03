import type { Config } from "tailwindcss";

export default {
  content: ["./app.vue", "./components/**/*.{vue,ts}", "./pages/**/*.vue"],
  theme: {
    extend: {
      colors: {
        "zane-bg": "var(--zane-bg)",
        "zane-text": "var(--zane-text)",
        "zane-muted": "var(--zane-muted)",
        "zane-line": "var(--zane-line)"
      }
    }
  }
} satisfies Config;
