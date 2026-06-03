import { describe, expect, it } from "vitest";
import { buildPostFilterOptions, filterPosts } from "./content-filters";
import type { PostSummary } from "~/types/public";

const posts: PostSummary[] = [
  {
    id: "1",
    title: "ASP.NET 教程",
    slug: "aspnet-guide",
    summary: "从零构建 API",
    readMinutes: 8,
    publishedAt: "2026-05-01T00:00:00Z",
    category: { id: "backend", name: "后端", slug: "backend" },
    column: { id: "dotnet", title: ".NET 专栏", slug: "dotnet", visibility: "Public" },
    tags: [
      { id: "api", name: "API", slug: "api", kind: "Normal" },
      { id: "dotnet", name: ".NET", slug: "dotnet", kind: "TechStack" }
    ]
  },
  {
    id: "2",
    title: "阅读体验随笔",
    slug: "reading-notes",
    summary: "关于长文阅读",
    readMinutes: 4,
    publishedAt: "2026-05-02T00:00:00Z",
    category: { id: "essay", name: "随笔", slug: "essay" },
    column: null,
    tags: [
      { id: "reading", name: "阅读", slug: "reading", kind: "Normal" }
    ]
  }
];

describe("content filters", () => {
  it("builds distinct filter options from posts", () => {
    expect(buildPostFilterOptions(posts)).toEqual({
      categories: [{ label: "后端", value: "backend", count: 1 }, { label: "随笔", value: "essay", count: 1 }],
      columns: [{ label: ".NET 专栏", value: "dotnet", count: 1 }],
      normalTags: [{ label: "API", value: "api", count: 1 }, { label: "阅读", value: "reading", count: 1 }],
      techTags: [{ label: ".NET", value: "dotnet", count: 1 }]
    });
  });

  it("filters posts by query, category and tech stack", () => {
    const result = filterPosts(posts, {
      query: "api",
      category: "backend",
      column: "all",
      normalTag: "all",
      techTag: "dotnet"
    });

    expect(result.map((post) => post.slug)).toEqual(["aspnet-guide"]);
  });
});
