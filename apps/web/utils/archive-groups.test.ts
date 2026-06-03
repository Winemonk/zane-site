import { describe, expect, it } from "vitest";
import { buildArchiveGroups, filterArchivePosts } from "./archive-groups";
import type { PostSummary } from "~/types/public";

const posts: PostSummary[] = [
  {
    id: "1",
    title: "A",
    slug: "a",
    summary: "API",
    readMinutes: 5,
    publishedAt: "2026-05-12T00:00:00Z",
    category: null,
    column: null,
    tags: [{ id: "dotnet", name: ".NET", slug: "dotnet", kind: "TechStack" }]
  },
  {
    id: "2",
    title: "B",
    slug: "b",
    summary: "Essay",
    readMinutes: 3,
    publishedAt: "2026-04-10T00:00:00Z",
    category: null,
    column: null,
    tags: [{ id: "essay", name: "随笔", slug: "essay", kind: "Normal" }]
  }
];

describe("archive groups", () => {
  it("groups posts by published month", () => {
    expect(buildArchiveGroups(posts)).toEqual([
      { month: "2026-05", items: [posts[0]] },
      { month: "2026-04", items: [posts[1]] }
    ]);
  });

  it("filters archive posts by normal and tech tags", () => {
    expect(filterArchivePosts(posts, { normalTag: "all", techTag: "dotnet" }).map((post) => post.slug)).toEqual(["a"]);
    expect(filterArchivePosts(posts, { normalTag: "essay", techTag: "all" }).map((post) => post.slug)).toEqual(["b"]);
  });
});
