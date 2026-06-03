export type CommentModerationStatus = "Pending" | "Approved" | "Rejected" | "Deleted";

export type ModerationComment = {
  id: string;
  postId: string;
  postTitle: string;
  parentId?: string | null;
  authorName: string;
  html: string;
  status: CommentModerationStatus;
  createdAt: string;
  updatedAt: string;
  isDeleted?: boolean;
  deleteSource?: "User" | "Admin" | null;
  deletedAt?: string | null;
};

export type CommentModerationSummary = {
  total: number;
  pending: number;
  approved: number;
  rejected: number;
  deleted: number;
  replies: number;
};

export function commentStatusMeta(status: CommentModerationStatus) {
  return {
    Pending: { label: "待审核", tagType: "warning" },
    Approved: { label: "已通过", tagType: "success" },
    Rejected: { label: "已拒绝", tagType: "info" },
    Deleted: { label: "已删除", tagType: "danger" }
  }[status] as { label: string; tagType: "warning" | "success" | "info" | "danger" };
}

export function commentScopeLabel(comment: Pick<ModerationComment, "parentId">) {
  return comment.parentId ? "楼中楼回复" : "顶级评论";
}

export function summarizeCommentModeration(comments: ModerationComment[]): CommentModerationSummary {
  return comments.reduce<CommentModerationSummary>(
    (summary, comment) => {
      summary.total += 1;
      if (comment.status === "Deleted" || comment.isDeleted) {
        summary.deleted += 1;
      } else if (comment.status === "Pending") {
        summary.pending += 1;
      } else if (comment.status === "Approved") {
        summary.approved += 1;
      } else {
        summary.rejected += 1;
      }

      if (comment.parentId) {
        summary.replies += 1;
      }

      return summary;
    },
    { total: 0, pending: 0, approved: 0, rejected: 0, deleted: 0, replies: 0 }
  );
}

export function applyModerationResult(
  comments: ModerationComment[],
  result: ModerationComment | string
): ModerationComment[] {
  if (typeof result === "string") {
    return comments.filter((comment) => comment.id !== result);
  }

  return comments.map((comment) => (comment.id === result.id ? result : comment));
}

export function canBatchModerateComment(comment: Pick<ModerationComment, "isDeleted">): boolean {
  return !comment.isDeleted;
}

export function commentAvailableActions(
  comment: Pick<ModerationComment, "status" | "isDeleted" | "deleteSource">
) {
  if (comment.isDeleted) {
    return {
      canApprove: false,
      canReject: false,
      canDelete: false,
      canRestore: comment.deleteSource === "Admin"
    };
  }

  return {
    canApprove: comment.status !== "Approved",
    canReject: comment.status !== "Rejected",
    canDelete: true,
    canRestore: false
  };
}
