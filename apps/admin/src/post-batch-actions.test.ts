import { describe, expect, test } from "vitest";
import { removeBatchDeletedPosts } from "./post-batch-actions";

describe("post batch actions", () => {
  test("removes deleted posts from the current admin list", () => {
    const posts = [
      { id: "post-1", title: "Keep" },
      { id: "post-2", title: "Delete" },
      { id: "post-3", title: "Also delete" }
    ];

    expect(removeBatchDeletedPosts(posts, ["post-2", "post-3"])).toEqual([{ id: "post-1", title: "Keep" }]);
  });
});
