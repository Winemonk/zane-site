import type { CommentItem } from "~/types/public";

export function insertPendingComment(items: CommentItem[], comment: CommentItem): CommentItem[] {
  if (!comment.parentId) {
    return [...items, normalizeComment(comment)];
  }

  return items.map((item) => insertReply(item, comment));
}

function insertReply(item: CommentItem, comment: CommentItem): CommentItem {
  if (item.id === comment.parentId) {
    return {
      ...item,
      replies: [...item.replies, normalizeComment(comment)]
    };
  }

  return {
    ...item,
    replies: item.replies.map((reply) => insertReply(reply, comment))
  };
}

function normalizeComment(comment: CommentItem): CommentItem {
  return {
    ...comment,
    replies: comment.replies ?? []
  };
}
