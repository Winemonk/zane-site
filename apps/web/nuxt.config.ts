export default defineNuxtConfig({
  ssr: false,
  app: {
    baseURL: "/home/"
  },
  css: ["~/assets/css/main.css"],
  modules: ["@nuxtjs/tailwindcss"],
  compatibilityDate: "2026-05-24",
  devtools: { enabled: true }
});
