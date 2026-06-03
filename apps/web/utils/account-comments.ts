import type { MyComment } from "~/types/public";

export type CommentDisplayTone = "neutral" | "warning" | "danger" | "muted";

export type MyCommentDisplay = {
  label: string;
  tone: CommentDisplayTone;
  note: string;
  showBody: boolean;
  canEdit: boolean;
};

export function getMyCommentDisplay(comment: MyComment): MyCommentDisplay {
  if (comment.isDeleted) {
    if (comment.deleteSource === "User") {
      return {
        label: "已删除",
        tone: "muted",
        note: "你已删除这条评论，内容不会再公开显示。",
        showBody: false,
        canEdit: false
      };
    }

    return {
      label: "已被管理员删除",
      tone: "muted",
      note: "这条评论已被管理员删除，内容不再展示。",
      showBody: false,
      canEdit: false
    };
  }

  if (comment.status === "Pending") {
    return {
      label: "待审核",
      tone: "warning",
      note: "仅你可见，审核通过后会公开显示。",
      showBody: true,
      canEdit: true
    };
  }

  if (comment.pendingStatus === "Pending") {
    return {
      label: "修改待审核",
      tone: "warning",
      note: "当前公开版本会继续显示，修改内容审核通过后才会替换。",
      showBody: true,
      canEdit: true
    };
  }

  if (comment.pendingStatus === "Rejected") {
    return {
      label: "修改未通过",
      tone: "danger",
      note: "公开版本未受影响，可以继续调整修改内容后重新提交。",
      showBody: true,
      canEdit: true
    };
  }

  if (comment.status === "Rejected") {
    return {
      label: "未通过审核",
      tone: "danger",
      note: "这条评论未通过审核，可以修改后重新提交。",
      showBody: true,
      canEdit: true
    };
  }

  return {
    label: "已通过",
    tone: "neutral",
    note: "",
    showBody: true,
    canEdit: true
  };
}
