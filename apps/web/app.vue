<script setup lang="ts">
import type { SiteSettings } from "~/types/public";
import { defaultSiteSettings, mediaUrl } from "~/utils/public-content";
import { nextThemeMode, resolveThemeMode, themeModeLabel, type ThemeMode } from "~/utils/theme-mode";

const navItems = [
  { label: "首页", to: "/" },
  { label: "博客", to: "/blog" },
  { label: "专栏", to: "/columns" },
  { label: "动态", to: "/moments" },
  { label: "归档", to: "/archive" },
  { label: "关于", to: "/about" },
  { label: "搜索", to: "/search" }
];

const route = useRoute();
const { isLoggedIn, user, logout, refreshSession } = useReaderAuth();
const { unreadCount, refreshUnreadCount, connectRealtime, disconnectRealtime } = useReaderNotifications();
const siteSettings = ref<SiteSettings>(defaultSiteSettings());
const isMobileMenuOpen = ref(false);
const themeMode = useState<ThemeMode>("theme-mode", () => "system");
const prefersDark = ref(false);
const socialLinks = computed(() => siteSettings.value.socialLinks ?? []);
const logoUrl = computed(() => mediaUrl(siteSettings.value.logo));
const defaultOgUrl = computed(() => mediaUrl(siteSettings.value.defaultOgImage));
const resolvedTheme = computed(() => resolveThemeMode(themeMode.value, prefersDark.value));

useHead(() => ({
  titleTemplate: (title) => title ? `${title} - ${siteSettings.value.siteName}` : siteSettings.value.siteName,
  htmlAttrs: {
    class: resolvedTheme.value === "dark" ? "dark" : ""
  },
  meta: [
    { name: "description", content: siteSettings.value.siteDescription },
    { property: "og:site_name", content: siteSettings.value.siteName },
    { property: "og:description", content: siteSettings.value.siteDescription },
    ...(defaultOgUrl.value ? [{ property: "og:image", content: defaultOgUrl.value }] : [])
  ]
}));

onMounted(async () => {
  const savedTheme = localStorage.getItem("zane-theme-mode") as ThemeMode | null;
  if (savedTheme && ["system", "light", "dark"].includes(savedTheme)) {
    themeMode.value = savedTheme;
  }

  const media = window.matchMedia("(prefers-color-scheme: dark)");
  prefersDark.value = media.matches;
  media.addEventListener("change", (event) => {
    prefersDark.value = event.matches;
  });

  const settings = await $fetch<Partial<SiteSettings>>("/api/v1/site/settings").catch(() => defaultSiteSettings());
  siteSettings.value = {
    ...defaultSiteSettings(),
    ...settings,
    socialLinks: settings.socialLinks ?? []
  };
  await refreshSession();
  if (isLoggedIn.value) {
    await refreshUnreadCount().catch(() => undefined);
    await connectRealtime().catch(() => undefined);
  }
});

watch(isLoggedIn, async (value) => {
  if (value) {
    await refreshUnreadCount().catch(() => undefined);
    await connectRealtime().catch(() => undefined);
  } else {
    unreadCount.value = 0;
    await disconnectRealtime();
  }
});

watch(() => route.fullPath, () => {
  isMobileMenuOpen.value = false;
});

watch(themeMode, (value) => {
  if (import.meta.client) {
    localStorage.setItem("zane-theme-mode", value);
  }
});

function isActive(to: string) {
  return to === "/" ? route.path === "/" : route.path === to || route.path.startsWith(`${to}/`);
}

function cycleTheme() {
  themeMode.value = nextThemeMode(themeMode.value);
}

async function logoutAndClose() {
  await logout();
  isMobileMenuOpen.value = false;
}
</script>

<template>
  <div class="min-h-screen bg-zane-bg text-zane-text">
    <header class="site-header">
      <div class="mx-auto flex max-w-7xl items-center justify-between gap-4 px-5 py-4">
        <NuxtLink to="/" class="brand-link">
          <img v-if="logoUrl" :src="logoUrl" alt="" class="h-9 w-9 rounded-md object-cover">
          <span v-else class="brand-fallback">W</span>
          <span class="min-w-0">
            <span class="block text-xs font-medium text-zane-muted">wangcaixiaoqiang.com</span>
            <strong class="mt-1 block truncate text-lg font-semibold">{{ siteSettings.siteName }}</strong>
          </span>
        </NuxtLink>

        <nav class="hidden items-center gap-1 lg:flex" aria-label="主导航">
          <NuxtLink
            v-for="item in navItems"
            :key="item.to"
            :to="item.to"
            class="nav-link"
            :class="isActive(item.to) ? 'active' : ''"
          >
            {{ item.label }}
          </NuxtLink>
        </nav>

        <div class="hidden items-center gap-2 md:flex">
          <button class="icon-text-button" type="button" :title="`主题：${themeModeLabel(themeMode)}`" @click="cycleTheme">
            <span>{{ themeMode === "system" ? "◐" : themeMode === "dark" ? "●" : "○" }}</span>
            <span>{{ themeModeLabel(themeMode) }}</span>
          </button>
          <template v-if="isLoggedIn">
            <NuxtLink to="/account#notifications" class="notification-link">
              通知
              <span v-if="unreadCount > 0">{{ unreadCount }}</span>
            </NuxtLink>
            <NuxtLink to="/account" class="max-w-32 truncate nav-link">
              {{ user?.nickname }}
            </NuxtLink>
            <button class="outline-button" type="button" @click="logout">
              退出
            </button>
          </template>
          <NuxtLink v-else to="/login" class="outline-button">
            登录
          </NuxtLink>
        </div>

        <div class="flex items-center gap-2 md:hidden">
          <NuxtLink v-if="isLoggedIn" to="/account#notifications" class="mobile-icon-button" aria-label="通知">
            通知
            <span v-if="unreadCount > 0">{{ unreadCount }}</span>
          </NuxtLink>
          <button class="mobile-icon-button" type="button" :aria-expanded="isMobileMenuOpen" aria-controls="mobile-menu" @click="isMobileMenuOpen = true">
            菜单
          </button>
        </div>
      </div>
    </header>

    <div v-if="isMobileMenuOpen" class="mobile-menu-backdrop md:hidden" @click.self="isMobileMenuOpen = false">
      <aside id="mobile-menu" class="mobile-menu-panel">
        <div class="flex items-start justify-between gap-4">
          <div>
            <strong>{{ siteSettings.siteName }}</strong>
            <p class="mt-1 text-sm text-zane-muted">内容导航</p>
          </div>
          <button class="mobile-icon-button" type="button" @click="isMobileMenuOpen = false">关闭</button>
        </div>

        <nav class="mt-6 grid gap-1" aria-label="移动端导航">
          <NuxtLink
            v-for="item in navItems"
            :key="item.to"
            :to="item.to"
            class="mobile-menu-link"
            :class="isActive(item.to) ? 'active' : ''"
          >
            {{ item.label }}
          </NuxtLink>
        </nav>

        <div class="mt-6 border-t border-zane-line pt-4">
          <button class="mobile-menu-link w-full text-left" type="button" @click="cycleTheme">
            主题：{{ themeModeLabel(themeMode) }}
          </button>
          <template v-if="isLoggedIn">
            <NuxtLink to="/account#notifications" class="mobile-menu-link">
              通知 <span v-if="unreadCount > 0">({{ unreadCount }})</span>
            </NuxtLink>
            <NuxtLink to="/account" class="mobile-menu-link">
              账号：{{ user?.nickname }}
            </NuxtLink>
            <button class="mobile-menu-link w-full text-left" type="button" @click="logoutAndClose">
              退出登录
            </button>
          </template>
          <NuxtLink v-else to="/login" class="mobile-menu-link">
            登录
          </NuxtLink>
        </div>
      </aside>
    </div>

    <NuxtPage />

    <footer class="border-t border-zane-line">
      <div class="mx-auto flex max-w-7xl flex-col gap-3 px-5 py-8 text-sm text-zane-muted md:flex-row md:items-center md:justify-between">
        <span>{{ siteSettings.footerText }}</span>
        <span>{{ siteSettings.copyrightText }}</span>
        <nav v-if="socialLinks.length > 0" class="flex flex-wrap gap-3">
          <a
            v-for="link in socialLinks"
            :key="`${link.name}-${link.url}`"
            :href="link.url"
            target="_blank"
            rel="noreferrer"
            class="hover:text-zane-text"
          >
            {{ link.name }}
          </a>
        </nav>
      </div>
    </footer>
  </div>
</template>
