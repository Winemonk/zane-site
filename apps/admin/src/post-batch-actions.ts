export interface BatchPostItem {
  id: string;
}

export function removeBatchDeletedPosts<TPost extends BatchPostItem>(posts: TPost[], deletedIds: string[]): TPost[] {
  const deletedIdSet = new Set(deletedIds);
  return posts.filter((post) => !deletedIdSet.has(post.id));
}
