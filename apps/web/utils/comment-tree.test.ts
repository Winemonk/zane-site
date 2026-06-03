import { describe, expect, it } from "vitest";
import { insertPendingComment } from "./comment-tree";
import type { CommentItem } from "~/types/public";

const root: CommentItem = {
  id: "root",
  parentId: null,
  authorName: "Reader",
  html: "<p>Root</p>",
  status: "Approved",
  createdAt: "2026-05-31T00:00:00Z",
  replies: []
};

describe("comment tree", () => {
  it("appends a pending top level comment", () => {
    const pending: CommentItem = { ...root, id: "pending", status: "Pending", html: "<p>Pending</p>" };

    expect(insertPendingComment([root], pending).map((item) => item.id)).toEqual(["root", "pending"]);
  });

  it("appends a pending reply under its parent", () => {
    const reply: CommentItem = {
      ...root,
      id: "reply",
      parentId: "root",
      status: "Pending",
      html: "<p>Reply</p>"
    };

    const result = insertPendingComment([root], reply);

    expect(result[0].replies.map((item) => item.id)).toEqual(["reply"]);
  });
});
