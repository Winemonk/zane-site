import { describe, expect, test } from "vitest";
import {
  applyModerationResult,
  canBatchModerateComment,
  commentAvailableActions,
  commentScopeLabel,
  commentStatusMeta,
  summarizeCommentModeration,
  type CommentModerationStatus,
  type ModerationComment
} from "./comment-moderation";

const makeComment = (
  status: CommentModerationStatus,
  parentId: string | null = null
): ModerationComment => ({
  id: `${status}-${parentId ?? "root"}`,
  postId: "post-1",
  postTitle: "Post",
  parentId,
  authorName: "reader",
  html: "<p>Comment</p>",
  status,
  createdAt: "2026-05-31T00:00:00Z",
  updatedAt: "2026-05-31T00:00:00Z"
});

describe("comment moderation helpers", () => {
  test("maps statuses to admin labels and tag tones", () => {
    expect(commentStatusMeta("Pending")).toEqual({ label: "待审核", tagType: "warning" });
    expect(commentStatusMeta("Approved")).toEqual({ label: "已通过", tagType: "success" });
    expect(commentStatusMeta("Rejected")).toEqual({ label: "已拒绝", tagType: "info" });
    expect(commentStatusMeta("Deleted")).toEqual({ label: "已删除", tagType: "danger" });
  });

  test("summarizes moderation counts including deleted comments", () => {
    const summary = summarizeCommentModeration([
      makeComment("Pending"),
      makeComment("Approved"),
      makeComment("Rejected"),
      makeComment("Pending", "parent-1"),
      { ...makeComment("Deleted"), isDeleted: true, deleteSource: "Admin" }
    ]);

    expect(summary).toEqual({
      total: 5,
      pending: 2,
      approved: 1,
      rejected: 1,
      deleted: 1,
      replies: 1
    });
  });

  test("labels top-level comments and replies", () => {
    expect(commentScopeLabel(makeComment("Pending"))).toBe("顶级评论");
    expect(commentScopeLabel(makeComment("Pending", "parent-1"))).toBe("楼中楼回复");
  });

  test("replaces updated comments and removes deleted comments without reloading", () => {
    const pending = makeComment("Pending");
    const approved = { ...pending, status: "Approved" as const, updatedAt: "2026-05-31T01:00:00Z" };
    const rejected = makeComment("Rejected");

    expect(applyModerationResult([pending, rejected], approved).map((item) => item.status)).toEqual([
      "Approved",
      "Rejected"
    ]);
    expect(applyModerationResult([approved, rejected], approved.id).map((item) => item.id)).toEqual([
      rejected.id
    ]);
  });

  test("allows batch moderation only for non-deleted comments", () => {
    expect(canBatchModerateComment(makeComment("Pending"))).toBe(true);
    expect(canBatchModerateComment({ ...makeComment("Deleted"), isDeleted: true })).toBe(false);
  });

  test("derives available row and drawer actions from comment state", () => {
    expect(commentAvailableActions(makeComment("Pending"))).toEqual({
      canApprove: true,
      canReject: true,
      canDelete: true,
      canRestore: false
    });
    expect(commentAvailableActions(makeComment("Approved"))).toEqual({
      canApprove: false,
      canReject: true,
      canDelete: true,
      canRestore: false
    });
    expect(commentAvailableActions({ ...makeComment("Deleted"), isDeleted: true, deleteSource: "Admin" })).toEqual({
      canApprove: false,
      canReject: false,
      canDelete: false,
      canRestore: true
    });
    expect(commentAvailableActions({ ...makeComment("Deleted"), isDeleted: true, deleteSource: "User" })).toEqual({
      canApprove: false,
      canReject: false,
      canDelete: false,
      canRestore: false
    });
  });
});
