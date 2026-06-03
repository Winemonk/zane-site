import type { ListResponse, Moment, PostSummary, SiteSettings } from "~/types/public";

export async function loadList<T>(url: string): Promise<T[]> {
  const payload = await $fetch<ListResponse<T>>(url);
  return payload.items ?? [];
}

export async function loadPosts() {
  return loadList<PostSummary>("/api/v1/posts");
}

export async function loadMoments() {
  return loadList<Moment>("/api/v1/moments");
}

export function defaultSiteSettings(): SiteSettings {
  return {
    siteName: "wangcaixiaoqiang.com",
    siteDescription: "High quality technical tutorials and essays.",
    logo: null,
    defaultOgImage: null,
    footerText: "System fonts, focused reading.",
    copyrightText: "wangcaixiaoqiang.com",
    socialLinks: [],
    updatedAt: new Date(0).toISOString()
  };
}

export function mediaUrl(media?: { objectKey: string; publicUrl?: string | null } | null) {
  const rawUrl = media?.publicUrl || media?.objectKey;
  if (!rawUrl) {
    return "";
  }

  return rawUrl.startsWith("http") || rawUrl.startsWith("/")
    ? rawUrl
    : `/${rawUrl}`;
}

export function formatDate(value?: string | null) {
  if (!value) {
    return "未发布";
  }

  return new Intl.DateTimeFormat("zh-CN", {
    year: "numeric",
    month: "2-digit",
    day: "2-digit"
  }).format(new Date(value));
}

export function stripHtml(value: string) {
  return value.replace(/<[^>]+>/g, " ").replace(/\s+/g, " ").trim();
}

export function postMeta(post: PostSummary) {
  return [post.column?.title ?? post.category?.name ?? "随笔", `${post.readMinutes} 分钟阅读`, formatDate(post.publishedAt)].join(" / ");
}
