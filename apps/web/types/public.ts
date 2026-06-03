export type Tag = {
  id: string;
  name: string;
  slug: string;
  kind: string;
};

export type Category = {
  id: string;
  name: string;
  slug: string;
};

export type ColumnSummary = {
  id: string;
  title: string;
  slug: string;
  summary: string;
  visibility: "Public" | "LoginRequired";
  coverMediaId?: string | null;
  cover?: MediaReference | null;
  createdAt?: string | null;
  updatedAt?: string | null;
};

export type PostSummary = {
  id: string;
  title: string;
  slug: string;
  summary: string;
  readMinutes: number;
  publishedAt?: string | null;
  likeCount?: number;
  liked?: boolean;
  favoriteCount?: number;
  favorited?: boolean;
  category?: Category | null;
  column?: Pick<ColumnSummary, "id" | "title" | "slug" | "visibility"> | null;
  cover?: MediaReference | null;
  tags: Tag[];
};

export type PostDetail = PostSummary & {
  html?: string;
  contentUpdatedAt?: string | null;
  requiresLogin?: boolean;
  previous?: PostSummary | null;
  next?: PostSummary | null;
  related?: PostSummary[];
};

export type ColumnDetail = ColumnSummary & {
  requiresLogin: boolean;
  posts?: PostSummary[];
};

export type Moment = {
  id: string;
  html: string;
  isPinned: boolean;
  imageMediaId?: string | null;
  image?: MediaReference | null;
  publishedAt: string;
};

export type PublicPage = {
  key: "about";
  title: string;
  html: string;
  updatedAt?: string | null;
};

export type MediaReference = {
  id: string;
  fileName: string;
  objectKey: string;
  contentType: string;
  updatedAt: string;
  publicUrl: string;
  thumbnailUrl: string;
};

export type SocialLink = {
  name: string;
  iconType: string;
  url: string;
  sortOrder: number;
};

export type SiteSettings = {
  siteName: string;
  siteDescription: string;
  logo?: MediaReference | null;
  defaultOgImage?: MediaReference | null;
  footerText: string;
  copyrightText: string;
  socialLinks: SocialLink[];
  updatedAt: string;
};

export type HomeRecommendation = {
  id: string;
  targetType: "Post" | "Column";
  slot: "Primary" | "Secondary";
  sortOrder: number;
  post?: PostSummary | null;
  column?: ColumnSummary | null;
};

export type SearchResult = {
  id: string;
  type: "Post" | "Column" | "Moment";
  title: string;
  summary: string;
  url: string;
  publishedAt?: string | null;
  readMinutes?: number | null;
  techStacks: string[];
  requiresLogin: boolean;
};

export type CommentItem = {
  id: string;
  parentId?: string | null;
  authorName: string;
  html: string;
  status: "Pending" | "Approved" | "Rejected";
  createdAt: string;
  replies: CommentItem[];
};

export type ReaderUser = {
  id: string;
  email: string;
  nickname: string;
  role: "Reader" | "Admin";
  status: "Active" | "Banned" | "Deleted";
};

export type ReaderLoginResponse = {
  accessToken?: string;
  user: ReaderUser;
  accountRestricted?: boolean;
};

export type NotificationPreferences = {
  commentApprovedEmail: boolean;
  commentRepliedEmail: boolean;
  scheduledPostPublishedEmail: boolean;
  updatedAt: string;
};

export type ReaderMe = {
  profile: ReaderUser & { avatar?: MediaReference | null; createdAt: string };
  notificationPreferences: NotificationPreferences;
  stats: {
    commentCount: number;
    favoriteCount: number;
  };
};

export type MyComment = {
  id: string;
  postId: string;
  postTitle: string;
  status: "Pending" | "Approved" | "Rejected";
  pendingStatus?: "Pending" | "Approved" | "Rejected" | null;
  isDeleted: boolean;
  deleteSource?: "User" | "Admin" | null;
  html: string;
  markdown: string;
  pendingHtml: string;
  pendingMarkdown: string;
  createdAt: string;
  updatedAt: string;
};

export type MyFavorite = {
  postId: string;
  title: string;
  slug: string;
  summary: string;
  readMinutes: number;
  publishedAt?: string | null;
  category?: Category | null;
  createdAt: string;
};

export type FavoriteState = {
  favorited: boolean;
  favoriteCount: number;
};

export type LikeState = {
  liked: boolean;
  likeCount: number;
};

export type ReaderNotification = {
  id: string;
  type: "CommentApproved" | "CommentReplied" | "ScheduledPostPublished";
  title: string;
  message: string;
  targetType: string;
  targetId?: string | null;
  targetUrl: string;
  isRead: boolean;
  createdAt: string;
};

export type ReaderNotificationPush = ReaderNotification & {
  unreadCount: number;
};

export type UnreadNotificationCount = {
  unreadCount: number;
};

export type EmailCodeResponse = {
  sent: boolean;
  expiresAt: string;
  debugCode?: string | null;
};

export type ListResponse<T> = {
  items: T[];
  nextCursor?: string | null;
  hasMore?: boolean;
};
