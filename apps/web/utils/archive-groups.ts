import type { PostSummary } from "~/types/public";

export type ArchiveFilters = {
  normalTag: string;
  techTag: string;
};

export type ArchiveGroup = {
  month: string;
  items: PostSummary[];
};

export function filterArchivePosts(posts: PostSummary[], filters: ArchiveFilters) {
  return posts.filter((post) => {
    if (filters.normalTag !== "all" && !post.tags.some((tag) => tag.kind !== "TechStack" && tag.id === filters.normalTag)) {
      return false;
    }

    if (filters.techTag !== "all" && !post.tags.some((tag) => tag.kind === "TechStack" && tag.id === filters.techTag)) {
      return false;
    }

    return true;
  });
}

export function buildArchiveGroups(posts: PostSummary[]) {
  const grouped = new Map<string, PostSummary[]>();

  for (const post of posts) {
    const date = post.publishedAt ? new Date(post.publishedAt) : null;
    const key = date ? `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}` : "未发布";
    grouped.set(key, [...(grouped.get(key) ?? []), post]);
  }

  return [...grouped.entries()].map(([month, items]) => ({ month, items }));
}
