import { describe, expect, test } from "vitest";
import { getMyCommentDisplay } from "./account-comments";
import type { MyComment } from "~/types/public";

const baseComment: MyComment = {
  id: "comment-1",
  postId: "post-1",
  postTitle: "Post",
  status: "Pending",
  pendingStatus: null,
  isDeleted: false,
  deleteSource: null,
  html: "<p>Hello</p>",
  markdown: "Hello",
  pendingHtml: "",
  pendingMarkdown: "",
  createdAt: "2026-05-31T00:00:00Z",
  updatedAt: "2026-05-31T00:00:00Z"
};

describe("getMyCommentDisplay", () => {
  test("keeps rejected comments visible to the author with a review hint", () => {
    const display = getMyCommentDisplay({ ...baseComment, status: "Rejected" });

    expect(display.label).toBe("未通过审核");
    expect(display.tone).toBe("danger");
    expect(display.showBody).toBe(true);
    expect(display.note).toContain("可以修改后重新提交");
    expect(display.canEdit).toBe(true);
  });

  test("hides admin-deleted comment bodies and only shows the deletion state", () => {
    const display = getMyCommentDisplay({
      ...baseComment,
      isDeleted: true,
      status: "Approved",
      deleteSource: "Admin"
    });

    expect(display.label).toBe("已被管理员删除");
    expect(display.tone).toBe("muted");
    expect(display.showBody).toBe(false);
    expect(display.note).toBe("这条评论已被管理员删除，内容不再展示。");
    expect(display.canEdit).toBe(false);
  });

  test("marks user-deleted comments as non-editable personal deletions", () => {
    const display = getMyCommentDisplay({
      ...baseComment,
      isDeleted: true,
      status: "Approved",
      deleteSource: "User"
    });

    expect(display.label).toBe("已删除");
    expect(display.tone).toBe("muted");
    expect(display.note).toContain("你已删除");
    expect(display.showBody).toBe(false);
    expect(display.canEdit).toBe(false);
  });

  test("shows pending edit status while keeping the public body visible", () => {
    const display = getMyCommentDisplay({
      ...baseComment,
      status: "Approved",
      pendingStatus: "Pending"
    });

    expect(display.label).toBe("修改待审核");
    expect(display.tone).toBe("warning");
    expect(display.showBody).toBe(true);
    expect(display.canEdit).toBe(true);
  });
});
