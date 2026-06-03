import type { PostSummary, Tag } from "~/types/public";

export type FilterOption = {
  label: string;
  value: string;
  count: number;
};

export type PostFilters = {
  query: string;
  category: string;
  column: string;
  normalTag: string;
  techTag: string;
};

export function buildPostFilterOptions(posts: PostSummary[]) {
  return {
    categories: toOptions(posts.map((post) => post.category).filter(Boolean).map((category) => ({
      label: category!.name,
      value: category!.id
    }))),
    columns: toOptions(posts.map((post) => post.column).filter(Boolean).map((column) => ({
      label: column!.title,
      value: column!.id
    }))),
    normalTags: toOptions(flattenTags(posts, "Normal")),
    techTags: toOptions(flattenTags(posts, "TechStack"))
  };
}

export function filterPosts(posts: PostSummary[], filters: PostFilters) {
  const query = filters.query.trim().toLowerCase();

  return posts.filter((post) => {
    if (query && !matchesQuery(post, query)) {
      return false;
    }

    if (filters.category !== "all" && post.category?.id !== filters.category) {
      return false;
    }

    if (filters.column !== "all" && post.column?.id !== filters.column) {
      return false;
    }

    if (filters.normalTag !== "all" && !post.tags.some((tag) => tag.kind !== "TechStack" && tag.id === filters.normalTag)) {
      return false;
    }

    if (filters.techTag !== "all" && !post.tags.some((tag) => tag.kind === "TechStack" && tag.id === filters.techTag)) {
      return false;
    }

    return true;
  });
}

function flattenTags(posts: PostSummary[], kind: "Normal" | "TechStack") {
  return posts.flatMap((post) =>
    post.tags
      .filter((tag) => kind === "TechStack" ? tag.kind === "TechStack" : tag.kind !== "TechStack")
      .map((tag) => ({ label: tag.name, value: tag.id }))
  );
}

function toOptions(items: Array<{ label: string; value: string }>) {
  const map = new Map<string, FilterOption>();

  for (const item of items) {
    const existing = map.get(item.value);
    map.set(item.value, {
      label: item.label,
      value: item.value,
      count: (existing?.count ?? 0) + 1
    });
  }

  return [...map.values()];
}

function matchesQuery(post: PostSummary, query: string) {
  return [
    post.title,
    post.summary,
    post.category?.name ?? "",
    post.column?.title ?? "",
    ...post.tags.map((tag: Tag) => tag.name)
  ].some((value) => value.toLowerCase().includes(query));
}
