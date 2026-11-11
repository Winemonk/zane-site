<script setup lang="ts">
import { computed, nextTick, onMounted, reactive, ref } from "vue";
import { ElMessage, ElMessageBox } from "element-plus";
import { MdEditor } from "md-editor-v3";
import {
  applyModerationResult,
  canBatchModerateComment,
  commentAvailableActions,
  commentScopeLabel,
  commentStatusMeta,
  summarizeCommentModeration,
  type ModerationComment
} from "./comment-moderation";
import { buildMediaQuery } from "./media-filters";
import { removeBatchDeletedPosts } from "./post-batch-actions";
import "md-editor-v3/lib/style.css";

type Category = {
  id: string;
  name: string;
  slug: string;
  sortOrder: number;
};

type Tag = {
  id: string;
  name: string;
  slug: string;
  kind: "Normal" | "TechStack";
};

type Column = {
  id: string;
  title: string;
  slug: string;
  summary: string;
  visibility: "Public" | "LoginRequired";
  coverMediaId?: string | null;
  sortOrder: number;
  createdAt: string;
  updatedAt: string;
};

type Moment = {
  id: string;
  markdown: string;
  html: string;
  isPinned: boolean;
  imageMediaId?: string | null;
  publishedAt: string;
  updatedAt: string;
};

type SitePage = {
  key: "about";
  title: string;
  markdown: string;
  html: string;
  updatedAt?: string | null;
};

type MediaReference = {
  id: string;
  fileName: string;
  objectKey: string;
  contentType: string;
  updatedAt: string;
  publicUrl: string;
  thumbnailUrl: string;
};

type SocialLink = {
  name: string;
  iconType: string;
  url: string;
  sortOrder: number;
};

type SiteSettings = {
  siteName: string;
  siteDescription: string;
  logo?: MediaReference | null;
  defaultOgImage?: MediaReference | null;
  footerText: string;
  copyrightText: string;
  socialLinks: SocialLink[];
  updatedAt: string;
};

type HomeRecommendation = {
  id: string;
  targetType: "Post" | "Column";
  targetId: string;
  slot: "Primary" | "Secondary";
  sortOrder: number;
  updatedAt: string;
};

type Post = {
  id: string;
  title: string;
  slug: string;
  summary: string;
  markdown: string;
  html: string;
  status: "Draft" | "Published";
  visibility: "Public" | "LoginRequired";
  category?: Category | null;
  column?: Column | null;
  coverMediaId?: string | null;
  tags: Tag[];
  readMinutes: number;
  publishedAt?: string | null;
  scheduledPublishAt?: string | null;
  updatedAt: string;
};

type PostImportResult = {
  fileName: string;
  success: boolean;
  post?: Post | null;
  code?: string | null;
  message?: string | null;
};

type MediaAsset = {
  id: string;
  fileName: string;
  objectKey: string;
  contentType: string;
  sizeBytes: number;
  createdAt: string;
  updatedAt: string;
  publicUrl: string;
  thumbnailUrl: string;
  isReferenced: boolean;
  referenceCount: number;
};

type MediaReferenceSource = {
  type: "Post" | "Column" | "Moment" | "SiteSettings";
  targetId: string;
  title: string;
  location: "Cover" | "Markdown" | "Image" | "Logo" | "DefaultOgImage";
  summary: string;
};

type RecycleBinItem = {
  id: string;
  type: "Post" | "Category" | "Tag" | "Media" | "Column" | "Moment";
  title: string;
  summary: string;
  deletedAt: string;
  deletedBy?: string | null;
  isReferenced?: boolean | null;
  referenceCount?: number | null;
};

type CommentModerationItem = ModerationComment;

type CommentDetail = CommentModerationItem & {
  markdown: string;
  pendingMarkdown?: string | null;
  pendingHtml?: string | null;
  pendingStatus?: CommentModerationItem["status"] | null;
  author?: {
    id: string;
    nickname: string;
    email?: string | null;
    status: "Active" | "Banned" | "Deleted";
  } | null;
  parent?: {
    id: string;
    authorName: string;
    status: CommentModerationItem["status"];
    isDeleted: boolean;
    html: string;
    createdAt: string;
  } | null;
  authorRecentComments: Array<{
    id: string;
    postId: string;
    postTitle: string;
    parentId?: string | null;
    status: CommentModerationItem["status"];
    isDeleted: boolean;
    deleteSource?: CommentModerationItem["deleteSource"];
    html: string;
    createdAt: string;
  }>;
};

type UserListItem = {
  id: string;
  nickname: string;
  email: string;
  status: "Active" | "Banned" | "Deleted";
  commentCount: number;
  favoriteCount: number;
  createdAt: string;
  updatedAt: string;
};

type UserDetail = UserListItem & {
  comments: Array<{
    id: string;
    postId: string;
    postTitle: string;
    status: string;
    isDeleted: boolean;
    createdAt: string;
  }>;
  favorites: Array<{
    postId: string;
    postTitle: string;
    createdAt: string;
  }>;
};

type EmailTemplate = {
  id: string;
  key: "reader_login_code" | "comment_approved" | "comment_replied" | "scheduled_post_published" | "admin_operation_code";
  name: string;
  subject: string;
  htmlBody: string;
  textBody: string;
  updatedAt: string;
};

type OperationsSummary = {
  verified: boolean;
  hangfireConfigured: boolean;
  recurringJobs: string[];
  failedCount: number;
  enqueuedCount: number;
  processingCount: number;
  succeededCount: number;
  emailFailedCount: number;
  emailPendingCount: number;
  emailSendingCount: number;
};

type BackgroundJobListItem = {
  id: string;
  name: string;
  state: string;
  reason?: string | null;
  exceptionMessage?: string | null;
  createdAt?: string | null;
  failedAt?: string | null;
};

type EmailDeliveryTask = {
  id: string;
  notificationEventId?: string | null;
  notificationTitle: string;
  notificationType: string;
  recipientEmail: string;
  templateKey: string;
  status: "Pending" | "Sending" | "Succeeded" | "Failed" | "Skipped";
  attemptCount: number;
  lastError?: string | null;
  createdAt: string;
  updatedAt: string;
  sentAt?: string | null;
  skippedAt?: string | null;
};

type EmailDeliveryTaskDetail = EmailDeliveryTask & {
  notificationMessage: string;
  targetType: string;
  targetId?: string | null;
  targetUrl: string;
  subject: string;
};

type AuditLogItem = {
  id: string;
  actorUserId?: string | null;
  actorName: string;
  actionType: string;
  objectType: string;
  objectId?: string | null;
  objectTitle: string;
  summary: string;
  createdAt: string;
};

type CleanupPreviewItem = {
  id: string;
  type: "Post" | "Column" | "Moment";
  title: string;
  summary: string;
  updatedAt: string;
};

type CleanupPreview = {
  total: number;
  items: CleanupPreviewItem[];
};

type CleanupResult = {
  total: number;
  deleted: {
    posts: number;
    columns: number;
    moments: number;
  };
};

class ApiRequestError extends Error {
  constructor(
    message: string,
    public readonly status: number,
    public readonly code?: string,
    public readonly details?: unknown
  ) {
    super(message);
  }
}

const activeModule = ref("overview");
const categories = ref<Category[]>([]);
const tags = ref<Tag[]>([]);
const columns = ref<Column[]>([]);
const moments = ref<Moment[]>([]);
const aboutPage = ref<SitePage | null>(null);
const siteSettings = ref<SiteSettings | null>(null);
const homeRecommendations = ref<HomeRecommendation[]>([]);
const posts = ref<Post[]>([]);
const mediaAssets = ref<MediaAsset[]>([]);
const recycleItems = ref<RecycleBinItem[]>([]);
const comments = ref<CommentModerationItem[]>([]);
const users = ref<UserListItem[]>([]);
const selectedUser = ref<UserDetail | null>(null);
const emailTemplates = ref<EmailTemplate[]>([]);
const operationsSummary = ref<OperationsSummary | null>(null);
const failedJobs = ref<BackgroundJobListItem[]>([]);
const failedJobsHasMore = ref(false);
const failedJobsPage = ref(1);
const failedJobsLoading = ref(false);
const emailDeliveryTasks = ref<EmailDeliveryTask[]>([]);
const emailDeliveryTasksHasMore = ref(false);
const emailDeliveryTaskPage = ref(1);
const emailDeliveryTasksLoading = ref(false);
const auditLogs = ref<AuditLogItem[]>([]);
const auditLogsHasMore = ref(false);
const auditLogPage = ref(1);
const auditLogsLoading = ref(false);
const emailDeliveryStatusFilter = ref<"" | EmailDeliveryTask["status"]>("Failed");
const emailDeliveryFilters = reactive({
  keyword: "",
  templateKey: "",
  notificationType: "",
  createdRange: [] as string[]
});
const auditLogFilters = reactive({
  keyword: "",
  actionType: "",
  objectType: "",
  createdRange: [] as string[]
});
const emailDeliveryDetailDrawerVisible = ref(false);
const emailDeliveryDetailLoading = ref(false);
const selectedEmailDeliveryTask = ref<EmailDeliveryTaskDetail | null>(null);
const commentDetailDrawerVisible = ref(false);
const commentDetailLoading = ref(false);
const selectedCommentDetail = ref<CommentDetail | null>(null);
const emailDeliveryCleanupLoading = ref(false);
const cleanupPreview = ref<CleanupPreview | null>(null);
const cleanupKeyword = ref("smoke");
const cleanupLoading = ref(false);
const loading = ref(false);
const skipNextLoadAll = ref(false);
const selectedFiles = ref<File[]>([]);
const postImportInput = ref<HTMLInputElement | null>(null);
const postImportResults = ref<PostImportResult[]>([]);
const importingPosts = ref(false);
const selectedMediaIds = ref<string[]>([]);
const selectedCommentIds = ref<string[]>([]);
const replaceMediaInput = ref<HTMLInputElement | null>(null);
const replacingMedia = ref<MediaAsset | null>(null);
const mediaReferenceDrawerVisible = ref(false);
const mediaReferenceLoading = ref(false);
const mediaReferenceTitle = ref("");
const mediaReferences = ref<MediaReferenceSource[]>([]);
const highlightedReferenceTarget = ref<{ type: MediaReferenceSource["type"]; id: string } | null>(null);
const activeMarkdownReference = ref<MediaReferenceSource | null>(null);
const mediaReferenceLocationFilter = ref<"" | MediaReferenceSource["location"]>("");
const accessToken = ref("");
const operationAccessToken = ref("");
const operationCode = ref("");
const operationCodeExpiresAt = ref<string | null>(null);
const editingPostId = ref<string | null>(null);
const editingCategoryId = ref<string | null>(null);
const editingTagId = ref<string | null>(null);
const editingColumnId = ref<string | null>(null);
const editingMomentId = ref<string | null>(null);
const selectedPostIds = ref<string[]>([]);
const selectedRecycleIds = ref<string[]>([]);
const recycleType = ref<"All" | RecycleBinItem["type"]>("All");
const mediaFilters = reactive({
  keyword: "",
  contentType: "",
  referenceState: "",
  uploadedFrom: "",
  uploadedTo: ""
});

const loginForm = reactive({
  email: "admin@example.com",
  password: "StrongPassword123!"
});
const categoryForm = reactive({ name: "", slug: "", sortOrder: 0 });
const tagForm = reactive({ name: "", slug: "", kind: "Normal" as Tag["kind"] });
const columnForm = reactive({
  title: "",
  slug: "",
  summary: "",
  visibility: "Public" as Column["visibility"],
  coverMediaId: "",
  sortOrder: 0
});
const momentForm = reactive({
  markdown: "",
  isPinned: false,
  imageMediaId: ""
});
const aboutForm = reactive({
  title: "关于",
  markdown: ""
});
const siteSettingsForm = reactive({
  siteName: "",
  siteDescription: "",
  logoMediaId: "",
  defaultOgMediaId: "",
  footerText: "",
  copyrightText: "",
  socialLinks: [] as SocialLink[]
});
const recommendationForm = reactive({
  targetType: "Post" as HomeRecommendation["targetType"],
  targetId: "",
  slot: "Secondary" as HomeRecommendation["slot"],
  sortOrder: 1
});
const postForm = reactive({
  title: "",
  slug: "",
  summary: "",
  markdown: "# 新文章\n\n写下第一段内容。",
  visibility: "Public" as Post["visibility"],
  categoryId: "",
  columnId: "",
  coverMediaId: "",
  tagIds: [] as string[]
});
const postFilters = reactive({
  keyword: "",
  status: "",
  visibility: "",
  categoryId: "",
  columnId: ""
});
const commentFilters = reactive({
  keyword: "",
  status: "Pending" as "All" | CommentModerationItem["status"]
});
const userFilters = reactive({
  keyword: "",
  status: "" as "" | UserListItem["status"]
});
const emailTemplateForm = reactive({
  key: "reader_login_code" as EmailTemplate["key"],
  subject: "",
  htmlBody: "",
  textBody: ""
});
const emailTemplateTokens = computed(() =>
  emailTemplateForm.key === "reader_login_code" || emailTemplateForm.key === "admin_operation_code"
    ? ["{{Code}}", "{{SiteName}}", "{{ExpiresAt}}"]
    : ["{{SiteName}}", "{{Title}}", "{{Message}}", "{{TargetUrl}}", "{{AbsoluteTargetUrl}}", "{{PreferencesUrl}}"]
);
const operationsStats = computed(() =>
  operationsSummary.value
    ? [
        { label: "Hangfire 失败", value: operationsSummary.value.failedCount },
        { label: "Hangfire 队列", value: operationsSummary.value.enqueuedCount },
        { label: "邮件失败", value: operationsSummary.value.emailFailedCount },
        { label: "邮件待发送", value: operationsSummary.value.emailPendingCount },
        { label: "邮件发送中", value: operationsSummary.value.emailSendingCount }
      ]
    : []
);

const isLoggedIn = computed(() => accessToken.value.length > 0);
const submitLabel = computed(() => (editingPostId.value ? "保存修改" : "保存草稿"));
const categorySubmitLabel = computed(() => (editingCategoryId.value ? "保存分类" : "创建分类"));
const tagSubmitLabel = computed(() => (editingTagId.value ? "保存标签" : "创建标签"));
const columnSubmitLabel = computed(() => (editingColumnId.value ? "保存专栏" : "创建专栏"));
const momentSubmitLabel = computed(() => (editingMomentId.value ? "保存动态" : "发布动态"));
const selectedPostCount = computed(() => selectedPostIds.value.length);
const selectedCommentCount = computed(() => selectedCommentIds.value.length);
const selectedMediaCount = computed(() => selectedMediaIds.value.length);
const selectedRecycleCount = computed(() => selectedRecycleIds.value.length);
const selectedRecycleHasReferencedMedia = computed(() =>
  recycleItems.value.some((item) => selectedRecycleIds.value.includes(item.id) && item.type === "Media" && item.isReferenced)
);
const selectedLogoMedia = computed(() => selectedSiteMedia(siteSettingsForm.logoMediaId, siteSettings.value?.logo ?? null));
const selectedDefaultOgMedia = computed(() =>
  selectedSiteMedia(siteSettingsForm.defaultOgMediaId, siteSettings.value?.defaultOgImage ?? null)
);
const selectedPostCoverMedia = computed(() => selectedLoadedMedia(postForm.coverMediaId));
const selectedColumnCoverMedia = computed(() => selectedLoadedMedia(columnForm.coverMediaId));
const selectedMomentImageMedia = computed(() => selectedLoadedMedia(momentForm.imageMediaId));
const filteredMediaReferences = computed(() =>
  mediaReferenceLocationFilter.value
    ? mediaReferences.value.filter((item) => item.location === mediaReferenceLocationFilter.value)
    : mediaReferences.value
);
const mediaReferenceLocationOptions = computed(() => {
  const seen = new Set<MediaReferenceSource["location"]>();
  return mediaReferences.value
    .filter((item) => {
      if (seen.has(item.location)) {
        return false;
      }
      seen.add(item.location);
      return true;
    })
    .map((item) => ({ label: mediaReferenceLocationLabel(item.location), value: item.location }));
});
const recommendationTargetOptions = computed(() =>
  recommendationForm.targetType === "Post"
    ? posts.value.map((post) => ({ label: `${post.title} · ${post.status}`, value: post.id }))
    : columns.value.map((column) => ({ label: column.title, value: column.id }))
);
const dashboardStats = computed(() => [
  { label: "文章", value: posts.value.length },
  { label: "已发布", value: posts.value.filter((post) => post.status === "Published").length },
  { label: "推荐", value: homeRecommendations.value.length },
  { label: "专栏", value: columns.value.length },
  { label: "动态", value: moments.value.length },
  { label: "页面", value: aboutPage.value ? 1 : 0 },
  { label: "用户", value: users.value.length },
  { label: "分类", value: categories.value.length },
  { label: "媒体", value: mediaAssets.value.length },
  { label: "待审核评论", value: comments.value.filter((comment) => comment.status === "Pending").length },
  { label: "邮件模板", value: emailTemplates.value.length },
  { label: "回收站", value: recycleItems.value.length }
]);
const commentModerationSummary = computed(() => summarizeCommentModeration(comments.value));

function selectedSiteMedia(id: string, savedMedia: MediaReference | null) {
  if (!id) {
    return null;
  }

  return mediaAssets.value.find((media) => media.id === id) ?? (savedMedia?.id === id ? savedMedia : null);
}

function selectedLoadedMedia(id: string) {
  if (!id) {
    return null;
  }

  return mediaAssets.value.find((media) => media.id === id) ?? null;
}

const selectedEmailTemplate = computed(() =>
  emailTemplates.value.find((template) => template.key === emailTemplateForm.key)
);

const previewHtml = computed(() => {
  const escaped = postForm.markdown
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;");

  return escaped
    .replace(/^# (.*)$/gm, "<h1>$1</h1>")
    .replace(/^## (.*)$/gm, "<h2>$1</h2>")
    .replace(/\*\*(.*?)\*\*/g, "<strong>$1</strong>")
    .replace(/\n{2,}/g, "</p><p>")
    .replace(/^/, "<p>")
    .replace(/$/, "</p>");
});

async function api<T>(url: string, options?: RequestInit): Promise<T> {
  const headers = new Headers(options?.headers);
  if (!(options?.body instanceof FormData) && !headers.has("Content-Type")) {
    headers.set("Content-Type", "application/json");
  }
  if (accessToken.value) {
    headers.set("Authorization", `Bearer ${accessToken.value}`);
  }

  const response = await fetch(url, { ...options, headers });
  if (!response.ok) {
    const payload = await response.json().catch(() => ({ message: response.statusText }));
    throw new ApiRequestError(payload.message ?? "请求失败", response.status, payload.code, payload.details);
  }

  return response.json();
}

async function login() {
  const payload = await api<{ accessToken: string }>("/api/v1/admin/auth/login", {
    method: "POST",
    body: JSON.stringify(loginForm)
  });
  accessToken.value = payload.accessToken;
  ElMessage.success("已登录后台");
  await loadAll();
}

async function loadAll() {
  if (skipNextLoadAll.value) {
    skipNextLoadAll.value = false;
    return;
  }

  if (!isLoggedIn.value) {
    return;
  }

  loading.value = true;
  try {
    const query = new URLSearchParams();
    if (postFilters.keyword.trim()) {
      query.set("keyword", postFilters.keyword.trim());
    }
    if (postFilters.status) {
      query.set("status", postFilters.status);
    }
    if (postFilters.visibility) {
      query.set("visibility", postFilters.visibility);
    }
    if (postFilters.categoryId) {
      query.set("categoryId", postFilters.categoryId);
    }
    if (postFilters.columnId) {
      query.set("columnId", postFilters.columnId);
    }

    const commentQuery = new URLSearchParams();
    if (commentFilters.keyword.trim()) {
      commentQuery.set("keyword", commentFilters.keyword.trim());
    }
    if (commentFilters.status) {
      commentQuery.set("status", commentFilters.status);
    }
    const userQuery = new URLSearchParams();
    if (userFilters.keyword.trim()) {
      userQuery.set("keyword", userFilters.keyword.trim());
    }
    if (userFilters.status) {
      userQuery.set("status", userFilters.status);
    }

    const [
      categoryPayload,
      tagPayload,
      columnPayload,
      momentPayload,
      aboutPayload,
      siteSettingsPayload,
      recommendationPayload,
      postPayload,
      mediaPayload,
      recyclePayload,
      commentPayload,
      userPayload,
      emailTemplatePayload,
      auditLogPayload
    ] = await Promise.all([
      api<{ items: Category[] }>("/api/v1/admin/categories"),
      api<{ items: Tag[] }>("/api/v1/admin/tags"),
      api<{ items: Column[] }>("/api/v1/admin/columns"),
      api<{ items: Moment[] }>("/api/v1/admin/moments"),
      api<SitePage>("/api/v1/admin/pages/about"),
      api<SiteSettings>("/api/v1/admin/site-settings"),
      api<{ items: HomeRecommendation[] }>("/api/v1/admin/home/recommendations"),
      api<{ items: Post[] }>(`/api/v1/admin/posts${query.size ? `?${query}` : ""}`),
      api<{ items: MediaAsset[] }>(`/api/v1/admin/media${buildMediaQuery(mediaFilters)}`),
      api<{ items: RecycleBinItem[] }>(
        `/api/v1/admin/recycle-bin${recycleType.value === "All" ? "" : `?type=${recycleType.value}`}`
      ),
      api<{ items: CommentModerationItem[] }>(`/api/v1/admin/comments${commentQuery.size ? `?${commentQuery}` : ""}`),
      api<{ items: UserListItem[] }>(`/api/v1/admin/users${userQuery.size ? `?${userQuery}` : ""}`),
      api<{ items: EmailTemplate[] }>("/api/v1/admin/email-templates"),
      api<{ items: AuditLogItem[]; hasMore: boolean }>(`/api/v1/admin/audit-logs?${buildAuditLogQuery(1)}`)
    ]);

    categories.value = categoryPayload.items;
    tags.value = tagPayload.items;
    columns.value = columnPayload.items;
    moments.value = momentPayload.items;
    aboutPage.value = aboutPayload;
    Object.assign(aboutForm, {
      title: aboutPayload.title,
      markdown: aboutPayload.markdown
    });
    siteSettings.value = siteSettingsPayload;
    Object.assign(siteSettingsForm, {
      siteName: siteSettingsPayload.siteName,
      siteDescription: siteSettingsPayload.siteDescription,
      logoMediaId: siteSettingsPayload.logo?.id ?? "",
      defaultOgMediaId: siteSettingsPayload.defaultOgImage?.id ?? "",
      footerText: siteSettingsPayload.footerText,
      copyrightText: siteSettingsPayload.copyrightText,
      socialLinks: siteSettingsPayload.socialLinks.map((link) => ({ ...link }))
    });
    homeRecommendations.value = recommendationPayload.items;
    posts.value = postPayload.items;
    selectedPostIds.value = [];
    mediaAssets.value = mediaPayload.items;
    selectedMediaIds.value = [];
    recycleItems.value = recyclePayload.items;
    selectedRecycleIds.value = [];
    comments.value = commentPayload.items;
    selectedCommentIds.value = [];
    users.value = userPayload.items;
    if (selectedUser.value && !users.value.some((user) => user.id === selectedUser.value?.id)) {
      selectedUser.value = null;
    }
    emailTemplates.value = emailTemplatePayload.items;
    auditLogs.value = auditLogPayload.items;
    auditLogPage.value = 1;
    auditLogsHasMore.value = auditLogPayload.hasMore;
    const loginTemplate = emailTemplatePayload.items.find((template) => template.key === "reader_login_code");
    if (loginTemplate) {
      Object.assign(emailTemplateForm, {
        key: loginTemplate.key,
        subject: loginTemplate.subject,
        htmlBody: loginTemplate.htmlBody,
        textBody: loginTemplate.textBody
      });
    }
  } finally {
    loading.value = false;
  }
}

async function saveAboutPage() {
  const page = await api<SitePage>("/api/v1/admin/pages/about", {
    method: "PUT",
    body: JSON.stringify(aboutForm)
  });
  aboutPage.value = page;
  Object.assign(aboutForm, {
    title: page.title,
    markdown: page.markdown
  });
  ElMessage.success("关于页已保存，前台立即生效");
}

async function saveSiteSettings() {
  const settings = await api<SiteSettings>("/api/v1/admin/site-settings", {
    method: "PUT",
    body: JSON.stringify({
      ...siteSettingsForm,
      logoMediaId: siteSettingsForm.logoMediaId || null,
      defaultOgMediaId: siteSettingsForm.defaultOgMediaId || null
    })
  });
  siteSettings.value = settings;
  Object.assign(siteSettingsForm, {
    siteName: settings.siteName,
    siteDescription: settings.siteDescription,
    logoMediaId: settings.logo?.id ?? "",
    defaultOgMediaId: settings.defaultOgImage?.id ?? "",
    footerText: settings.footerText,
    copyrightText: settings.copyrightText,
    socialLinks: settings.socialLinks.map((link) => ({ ...link }))
  });
  ElMessage.success("站点设置已保存");
}

function addSocialLink() {
  siteSettingsForm.socialLinks.push({
    name: "",
    iconType: "link",
    url: "",
    sortOrder: siteSettingsForm.socialLinks.length + 1
  });
}

function removeSocialLink(index: number) {
  siteSettingsForm.socialLinks.splice(index, 1);
}

async function saveEmailTemplate() {
  const template = await api<EmailTemplate>(`/api/v1/admin/email-templates/${emailTemplateForm.key}`, {
    method: "PUT",
    body: JSON.stringify({
      subject: emailTemplateForm.subject,
      htmlBody: emailTemplateForm.htmlBody,
      textBody: emailTemplateForm.textBody
    })
  });
  emailTemplates.value = emailTemplates.value.map((item) => (item.key === template.key ? template : item));
  Object.assign(emailTemplateForm, {
    key: template.key,
    subject: template.subject,
    htmlBody: template.htmlBody,
    textBody: template.textBody
  });
  ElMessage.success("邮件模板已保存");
}

function selectEmailTemplate(key: EmailTemplate["key"]) {
  const template = emailTemplates.value.find((item) => item.key === key);
  if (!template) {
    return;
  }

  Object.assign(emailTemplateForm, {
    key: template.key,
    subject: template.subject,
    htmlBody: template.htmlBody,
    textBody: template.textBody
  });
}

async function requestOperationCode() {
  const payload = await api<{ sent: boolean; expiresAt: string; debugCode?: string | null }>(
    "/api/v1/admin/auth/operation-codes",
    { method: "POST" }
  );
  operationCodeExpiresAt.value = payload.expiresAt;
  if (payload.debugCode) {
    operationCode.value = payload.debugCode;
  }
  ElMessage.success("Operations verification code sent");
}

async function verifyOperationAccess() {
  const payload = await api<{ operationAccessToken: string; expiresAt: string }>(
    "/api/v1/admin/auth/operation-access",
    {
      method: "POST",
      body: JSON.stringify({ code: operationCode.value })
    }
  );
  operationAccessToken.value = payload.operationAccessToken;
  ElMessage.success(`Operations access verified until ${payload.expiresAt}`);
  await loadOperationsSummary();
}

async function loadOperationsSummary() {
  if (!operationAccessToken.value) {
    ElMessage.warning("Verify operations access first");
    return;
  }

  operationsSummary.value = await api<OperationsSummary>("/api/v1/admin/operations/summary", {
    headers: { "X-Admin-Operation-Token": operationAccessToken.value }
  });
  await Promise.all([loadFailedJobs(), loadEmailDeliveryTasks()]);
}

async function loadFailedJobs(options: { append?: boolean } = {}) {
  if (!operationAccessToken.value) {
    return;
  }

  const page = options.append ? failedJobsPage.value + 1 : 1;
  failedJobsLoading.value = true;
  try {
  const payload = await api<{ items: BackgroundJobListItem[]; hasMore: boolean }>(
    `/api/v1/admin/operations/jobs/failed?page=${page}&pageSize=20`,
    {
      headers: { "X-Admin-Operation-Token": operationAccessToken.value }
    }
  );
    failedJobs.value = options.append ? [...failedJobs.value, ...payload.items] : payload.items;
    failedJobsPage.value = page;
    failedJobsHasMore.value = payload.hasMore;
  } finally {
    failedJobsLoading.value = false;
  }
}

async function reloadFailedJobs() {
  failedJobsPage.value = 1;
  await loadFailedJobs();
}

async function loadMoreFailedJobs() {
  if (!failedJobsHasMore.value || failedJobsLoading.value) {
    return;
  }

  await loadFailedJobs({ append: true });
}

async function loadEmailDeliveryTasks(options: { append?: boolean } = {}) {
  if (!operationAccessToken.value) {
    return;
  }

  const page = options.append ? emailDeliveryTaskPage.value + 1 : 1;
  const query = new URLSearchParams({ page: String(page), pageSize: "20" });
  if (emailDeliveryStatusFilter.value) {
    query.set("status", emailDeliveryStatusFilter.value);
  }
  if (emailDeliveryFilters.keyword.trim()) {
    query.set("keyword", emailDeliveryFilters.keyword.trim());
  }
  if (emailDeliveryFilters.templateKey) {
    query.set("templateKey", emailDeliveryFilters.templateKey);
  }
  if (emailDeliveryFilters.notificationType) {
    query.set("notificationType", emailDeliveryFilters.notificationType);
  }
  if (emailDeliveryFilters.createdRange.length === 2) {
    query.set("createdFrom", emailDeliveryFilters.createdRange[0]);
    query.set("createdTo", emailDeliveryFilters.createdRange[1]);
  }

  emailDeliveryTasksLoading.value = true;
  try {
    const payload = await api<{ items: EmailDeliveryTask[]; hasMore: boolean }>(
      `/api/v1/admin/operations/email-tasks?${query}`,
      {
        headers: { "X-Admin-Operation-Token": operationAccessToken.value }
      }
    );
    emailDeliveryTasks.value = options.append ? [...emailDeliveryTasks.value, ...payload.items] : payload.items;
    emailDeliveryTaskPage.value = page;
    emailDeliveryTasksHasMore.value = payload.hasMore;
  } finally {
    emailDeliveryTasksLoading.value = false;
  }
}

async function reloadEmailDeliveryTasks() {
  emailDeliveryTaskPage.value = 1;
  await loadEmailDeliveryTasks();
}

async function loadMoreEmailDeliveryTasks() {
  if (!emailDeliveryTasksHasMore.value || emailDeliveryTasksLoading.value) {
    return;
  }

  await loadEmailDeliveryTasks({ append: true });
}

function resetEmailDeliveryFilters() {
  emailDeliveryStatusFilter.value = "Failed";
  Object.assign(emailDeliveryFilters, {
    keyword: "",
    templateKey: "",
    notificationType: "",
    createdRange: []
  });
  void reloadEmailDeliveryTasks();
}

function buildAuditLogQuery(page: number) {
  const query = new URLSearchParams({ page: String(page), pageSize: "20" });
  if (auditLogFilters.keyword.trim()) {
    query.set("keyword", auditLogFilters.keyword.trim());
  }
  if (auditLogFilters.actionType) {
    query.set("actionType", auditLogFilters.actionType);
  }
  if (auditLogFilters.objectType) {
    query.set("objectType", auditLogFilters.objectType);
  }
  if (auditLogFilters.createdRange.length === 2) {
    query.set("createdFrom", auditLogFilters.createdRange[0]);
    query.set("createdTo", auditLogFilters.createdRange[1]);
  }
  return query;
}

async function loadAuditLogs(options: { append?: boolean } = {}) {
  const page = options.append ? auditLogPage.value + 1 : 1;
  auditLogsLoading.value = true;
  try {
    const payload = await api<{ items: AuditLogItem[]; hasMore: boolean }>(
      `/api/v1/admin/audit-logs?${buildAuditLogQuery(page)}`
    );
    auditLogs.value = options.append ? [...auditLogs.value, ...payload.items] : payload.items;
    auditLogPage.value = page;
    auditLogsHasMore.value = payload.hasMore;
  } finally {
    auditLogsLoading.value = false;
  }
}

async function reloadAuditLogs() {
  auditLogPage.value = 1;
  await loadAuditLogs();
}

async function loadMoreAuditLogs() {
  if (!auditLogsHasMore.value || auditLogsLoading.value) {
    return;
  }

  await loadAuditLogs({ append: true });
}

function resetAuditLogFilters() {
  Object.assign(auditLogFilters, {
    keyword: "",
    actionType: "",
    objectType: "",
    createdRange: []
  });
  void reloadAuditLogs();
}

async function retryFailedJob(job: BackgroundJobListItem) {
  const payload = await api<{ retried: boolean }>(`/api/v1/admin/operations/jobs/${encodeURIComponent(job.id)}/retry`, {
    method: "POST",
    headers: { "X-Admin-Operation-Token": operationAccessToken.value }
  });
  if (payload.retried) {
    ElMessage.success("Retry queued");
  } else {
    ElMessage.warning("Retry was not queued");
  }
  await loadOperationsSummary();
}

async function retryEmailDeliveryTask(task: EmailDeliveryTask) {
  const retriedTaskId = task.id;
  const payload = await api<{ enqueued: boolean }>(`/api/v1/admin/operations/email-tasks/${task.id}/retry`, {
    method: "POST",
    headers: { "X-Admin-Operation-Token": operationAccessToken.value }
  });
  if (payload.enqueued) {
    ElMessage.success("邮件任务已重新入队");
  } else {
    ElMessage.warning("邮件任务未重新入队");
  }
  await reloadEmailDeliveryTasks();
  if (emailDeliveryDetailDrawerVisible.value && selectedEmailDeliveryTask.value?.id === retriedTaskId) {
    await loadEmailDeliveryTaskDetail(retriedTaskId, false);
  }
}

async function showEmailDeliveryTaskDetail(task: EmailDeliveryTask) {
  emailDeliveryDetailDrawerVisible.value = true;
  await loadEmailDeliveryTaskDetail(task.id, true);
}

async function loadEmailDeliveryTaskDetail(taskId: string, clearBeforeLoad: boolean) {
  emailDeliveryDetailLoading.value = true;
  if (clearBeforeLoad) {
    selectedEmailDeliveryTask.value = null;
  }
  try {
    selectedEmailDeliveryTask.value = await api<EmailDeliveryTaskDetail>(
      `/api/v1/admin/operations/email-tasks/${taskId}`,
      {
        headers: { "X-Admin-Operation-Token": operationAccessToken.value }
      }
    );
  } finally {
    emailDeliveryDetailLoading.value = false;
  }
}

async function cleanupExpiredEmailDeliveryTasks() {
  if (!operationAccessToken.value) {
    ElMessage.warning("请先完成运维二次验证");
    return;
  }

  emailDeliveryCleanupLoading.value = true;
  try {
    const payload = await api<{ deleted: number; cutoff: string }>("/api/v1/admin/operations/email-tasks/cleanup", {
      method: "POST",
      headers: { "X-Admin-Operation-Token": operationAccessToken.value }
    });
    ElMessage.success(`已清理 ${payload.deleted} 条 ${payload.cutoff} 之前的邮件任务`);
    await loadOperationsSummary();
    if (selectedEmailDeliveryTask.value) {
      await loadEmailDeliveryTaskDetail(selectedEmailDeliveryTask.value.id, false);
    }
  } finally {
    emailDeliveryCleanupLoading.value = false;
  }
}

function emailDeliveryStatusType(status: EmailDeliveryTask["status"]) {
  const types: Record<EmailDeliveryTask["status"], "primary" | "success" | "warning" | "danger" | "info"> = {
    Pending: "info",
    Sending: "primary",
    Succeeded: "success",
    Failed: "danger",
    Skipped: "warning"
  };
  return types[status];
}

async function previewCleanup() {
  const keyword = cleanupKeyword.value.trim();
  if (keyword.length < 3) {
    ElMessage.warning("清理关键词至少 3 个字符");
    return;
  }

  cleanupLoading.value = true;
  try {
    cleanupPreview.value = await api<CleanupPreview>(
      `/api/v1/admin/cleanup/test-content?keyword=${encodeURIComponent(keyword)}`
    );
  } finally {
    cleanupLoading.value = false;
  }
}

async function runCleanup() {
  const keyword = cleanupKeyword.value.trim();
  if (keyword.length < 3) {
    ElMessage.warning("清理关键词至少 3 个字符");
    return;
  }

  if (!cleanupPreview.value || cleanupPreview.value.total === 0) {
    ElMessage.warning("请先预览命中内容");
    return;
  }

  await confirmAction(`确认将 ${cleanupPreview.value.total} 条命中内容移入回收站？此操作不会物理删除。`);
  cleanupLoading.value = true;
  try {
    const result = await api<CleanupResult>("/api/v1/admin/cleanup/test-content", {
      method: "POST",
      body: JSON.stringify({ keyword })
    });
    ElMessage.success(
      `已清理 ${result.total} 条：文章 ${result.deleted.posts}、专栏 ${result.deleted.columns}、动态 ${result.deleted.moments}`
    );
    cleanupPreview.value = null;
    await loadAll();
  } finally {
    cleanupLoading.value = false;
  }
}

function cleanupTypeLabel(type: CleanupPreviewItem["type"]) {
  const labels: Record<CleanupPreviewItem["type"], string> = {
    Post: "文章",
    Column: "专栏",
    Moment: "动态"
  };
  return labels[type];
}

function addRecommendation() {
  if (!recommendationForm.targetId) {
    ElMessage.warning("先选择推荐内容");
    return;
  }

  if (homeRecommendations.value.some((item) => item.targetType === recommendationForm.targetType && item.targetId === recommendationForm.targetId)) {
    ElMessage.warning("同一内容只能推荐一次");
    return;
  }

  homeRecommendations.value = [
    ...homeRecommendations.value,
    {
      id: crypto.randomUUID(),
      targetType: recommendationForm.targetType,
      targetId: recommendationForm.targetId,
      slot: recommendationForm.slot,
      sortOrder: recommendationForm.sortOrder,
      updatedAt: new Date().toISOString()
    }
  ].sort(compareRecommendations);
  recommendationForm.targetId = "";
}

function removeRecommendation(recommendation: HomeRecommendation) {
  homeRecommendations.value = homeRecommendations.value.filter((item) => item.id !== recommendation.id);
}

async function saveRecommendations() {
  await api<{ items: HomeRecommendation[] }>("/api/v1/admin/home/recommendations", {
    method: "PUT",
    body: JSON.stringify({
      items: homeRecommendations.value.map((item) => ({
        targetType: item.targetType,
        targetId: item.targetId,
        slot: item.slot,
        sortOrder: item.sortOrder
      }))
    })
  });
  ElMessage.success("首页推荐已保存");
  await loadAll();
}

function recommendationTitle(recommendation: HomeRecommendation) {
  if (recommendation.targetType === "Post") {
    return posts.value.find((post) => post.id === recommendation.targetId)?.title ?? recommendation.targetId;
  }

  return columns.value.find((column) => column.id === recommendation.targetId)?.title ?? recommendation.targetId;
}

function compareRecommendations(left: HomeRecommendation, right: HomeRecommendation) {
  const slotRank = { Primary: 0, Secondary: 1 };
  return slotRank[left.slot] - slotRank[right.slot] || left.sortOrder - right.sortOrder;
}

async function saveCategory() {
  const url = editingCategoryId.value ? `/api/v1/admin/categories/${editingCategoryId.value}` : "/api/v1/admin/categories";
  const method = editingCategoryId.value ? "PUT" : "POST";
  const wasEditing = Boolean(editingCategoryId.value);
  await api<Category>(url, {
    method,
    body: JSON.stringify(categoryForm)
  });
  clearCategoryForm();
  ElMessage.success(wasEditing ? "分类已更新" : "分类已创建");
  await loadAll();
}

function editCategory(category: Category) {
  editingCategoryId.value = category.id;
  Object.assign(categoryForm, {
    name: category.name,
    slug: category.slug,
    sortOrder: category.sortOrder
  });
}

function clearCategoryForm() {
  editingCategoryId.value = null;
  Object.assign(categoryForm, { name: "", slug: "", sortOrder: 0 });
}

async function deleteCategory(category: Category) {
  await confirmAction(`确认删除分类「${category.name}」？有关联文章时会被后端拦截。`);
  await api<{ deleted: boolean }>(`/api/v1/admin/categories/${category.id}`, { method: "DELETE" });
  ElMessage.success("分类已删除");
  await loadAll();
}

async function saveTag() {
  const url = editingTagId.value ? `/api/v1/admin/tags/${editingTagId.value}` : "/api/v1/admin/tags";
  const method = editingTagId.value ? "PUT" : "POST";
  const wasEditing = Boolean(editingTagId.value);
  await api<Tag>(url, {
    method,
    body: JSON.stringify(tagForm)
  });
  clearTagForm();
  ElMessage.success(wasEditing ? "标签已更新" : "标签已创建");
  await loadAll();
}

function editTag(tag: Tag) {
  editingTagId.value = tag.id;
  Object.assign(tagForm, {
    name: tag.name,
    slug: tag.slug,
    kind: tag.kind
  });
}

function clearTagForm() {
  editingTagId.value = null;
  Object.assign(tagForm, { name: "", slug: "", kind: "Normal" });
}

async function deleteTag(tag: Tag) {
  await confirmAction(`确认删除标签「${tag.name}」？文章上的标签关联会立即移除。`);
  await api<{ deleted: boolean }>(`/api/v1/admin/tags/${tag.id}`, { method: "DELETE" });
  ElMessage.success("标签已删除");
  await loadAll();
}

async function saveColumn() {
  const payload = {
    ...columnForm,
    coverMediaId: columnForm.coverMediaId || null
  };
  const url = editingColumnId.value ? `/api/v1/admin/columns/${editingColumnId.value}` : "/api/v1/admin/columns";
  const method = editingColumnId.value ? "PUT" : "POST";
  const wasEditing = Boolean(editingColumnId.value);
  await api<Column>(url, {
    method,
    body: JSON.stringify(payload)
  });
  clearColumnForm();
  ElMessage.success(wasEditing ? "专栏已更新" : "专栏已创建");
  await loadAll();
}

function editColumn(column: Column) {
  editingColumnId.value = column.id;
  Object.assign(columnForm, {
    title: column.title,
    slug: column.slug,
    summary: column.summary,
    visibility: column.visibility,
    coverMediaId: column.coverMediaId ?? "",
    sortOrder: column.sortOrder
  });
}

function clearColumnForm() {
  editingColumnId.value = null;
  Object.assign(columnForm, {
    title: "",
    slug: "",
    summary: "",
    visibility: "Public",
    coverMediaId: "",
    sortOrder: 0
  });
}

async function deleteColumn(column: Column) {
  await confirmAction(`确认删除专栏「${column.title}」？删除后会进入回收站。`);
  await api<{ deleted: boolean }>(`/api/v1/admin/columns/${column.id}`, { method: "DELETE" });
  if (editingColumnId.value === column.id) {
    clearColumnForm();
  }
  ElMessage.success("专栏已移入回收站");
  await loadAll();
}

async function saveMoment() {
  const payload = {
    ...momentForm,
    imageMediaId: momentForm.imageMediaId || null
  };
  const url = editingMomentId.value ? `/api/v1/admin/moments/${editingMomentId.value}` : "/api/v1/admin/moments";
  const method = editingMomentId.value ? "PUT" : "POST";
  const wasEditing = Boolean(editingMomentId.value);
  await api<Moment>(url, {
    method,
    body: JSON.stringify(payload)
  });
  clearMomentForm();
  ElMessage.success(wasEditing ? "动态已更新" : "动态已发布");
  await loadAll();
}

function editMoment(moment: Moment) {
  editingMomentId.value = moment.id;
  Object.assign(momentForm, {
    markdown: moment.markdown,
    isPinned: moment.isPinned,
    imageMediaId: moment.imageMediaId ?? ""
  });
  window.scrollTo({ top: 0, behavior: "smooth" });
}

function clearMomentForm() {
  editingMomentId.value = null;
  Object.assign(momentForm, {
    markdown: "",
    isPinned: false,
    imageMediaId: ""
  });
}

async function deleteMoment(moment: Moment) {
  await confirmAction("确认删除这条动态？删除后会进入回收站。");
  await api<{ deleted: boolean }>(`/api/v1/admin/moments/${moment.id}`, { method: "DELETE" });
  if (editingMomentId.value === moment.id) {
    clearMomentForm();
  }
  ElMessage.success("动态已移入回收站");
  await loadAll();
}

async function savePost() {
  const payload = {
    ...postForm,
    categoryId: postForm.categoryId || null,
    columnId: postForm.columnId || null,
    coverMediaId: postForm.coverMediaId || null
  };
  const url = editingPostId.value ? `/api/v1/admin/posts/${editingPostId.value}` : "/api/v1/admin/posts";
  const method = editingPostId.value ? "PUT" : "POST";
  const wasEditing = Boolean(editingPostId.value);
  const post = await api<Post>(url, { method, body: JSON.stringify(payload) });

  clearPostForm();
  ElMessage.success(`${wasEditing ? "文章已更新" : "草稿已保存"}：${post.title}`);
  await loadAll();
}

function startPostImport() {
  if (postImportInput.value) {
    postImportInput.value.value = "";
    postImportInput.value.click();
  }
}

async function handlePostImport(event: Event) {
  const target = event.target as HTMLInputElement;
  const files = Array.from(target.files ?? []);
  if (files.length === 0) {
    return;
  }

  const form = new FormData();
  files.forEach((file) => form.append("files", file));

  importingPosts.value = true;
  try {
    const result = await api<{ items: PostImportResult[] }>("/api/v1/admin/posts/import/markdown/batch", {
      method: "POST",
      body: form
    });
    postImportResults.value = result.items;
    const successCount = result.items.filter((item) => item.success).length;
    const failureCount = result.items.length - successCount;
    if (failureCount > 0) {
      ElMessage.warning(`已导入 ${successCount} 篇，${failureCount} 个文件失败`);
    } else {
      ElMessage.success(`已导入 ${successCount} 篇草稿`);
    }
    await loadAll();
  } finally {
    importingPosts.value = false;
    target.value = "";
  }
}

function editPost(post: Post) {
  editingPostId.value = post.id;
  Object.assign(postForm, {
    title: post.title,
    slug: post.slug,
    summary: post.summary,
    markdown: post.markdown,
    categoryId: post.category?.id ?? "",
    columnId: post.column?.id ?? "",
    coverMediaId: post.coverMediaId ?? "",
    visibility: post.visibility,
    tagIds: post.tags.map((tag) => tag.id)
  });
  window.scrollTo({ top: 0, behavior: "smooth" });
}

function clearPostForm() {
  editingPostId.value = null;
  activeMarkdownReference.value = null;
  Object.assign(postForm, {
    title: "",
    slug: "",
    summary: "",
    markdown: "# 新文章\n\n写下第一段内容。",
    visibility: "Public",
    categoryId: "",
    columnId: "",
    coverMediaId: "",
    tagIds: []
  });
}

async function publishPost(post: Post) {
  await api<Post>(`/api/v1/admin/posts/${post.id}/publish`, { method: "POST" });
  ElMessage.success("文章已发布");
  await loadAll();
}

async function schedulePost(post: Post) {
  const result = await ElMessageBox.prompt(
    "请输入计划发布时间，例如 2026-06-01 09:30",
    "定时发布",
    {
      confirmButtonText: "保存",
      cancelButtonText: "取消",
      inputValue: post.scheduledPublishAt ? post.scheduledPublishAt.replace("T", " ").slice(0, 16) : "",
      inputPattern: /^20\d{2}-\d{2}-\d{2}[ T]\d{2}:\d{2}$/,
      inputErrorMessage: "请输入形如 2026-06-01 09:30 的时间"
    }
  ).catch(() => null);
  if (!result) {
    return;
  }

  const publishAt = new Date(result.value.replace(" ", "T"));
  if (Number.isNaN(publishAt.getTime())) {
    ElMessage.error("计划发布时间无效");
    return;
  }

  await api<Post>(`/api/v1/admin/posts/${post.id}/schedule`, {
    method: "POST",
    body: JSON.stringify({ publishAt: publishAt.toISOString() })
  });
  ElMessage.success("已设置定时发布");
  await loadAll();
}

async function setDraft(post: Post) {
  await api<Post>(`/api/v1/admin/posts/${post.id}/draft`, { method: "POST" });
  ElMessage.success("文章已退回草稿");
  await loadAll();
}

async function deletePost(post: Post) {
  await confirmAction(`确认删除文章「${post.title}」？删除后会进入回收站，可在回收站恢复。`);
  await api<{ deleted: boolean }>(`/api/v1/admin/posts/${post.id}`, { method: "DELETE" });
  if (editingPostId.value === post.id) {
    clearPostForm();
  }
  ElMessage.success("文章已移入回收站");
  await loadAll();
}

async function restoreRecycleItem(item: RecycleBinItem) {
  const routeByType: Record<RecycleBinItem["type"], string> = {
    Post: "posts",
    Category: "categories",
    Tag: "tags",
    Media: "media",
    Column: "columns",
    Moment: "moments"
  };
  await api<{ restored: boolean }>(`/api/v1/admin/recycle-bin/${routeByType[item.type]}/${item.id}/restore`, { method: "POST" });
  ElMessage.success(`${recycleTypeLabel(item.type)}已恢复`);
  await loadAll();
}

async function permanentlyDeleteRecycleItem(item: RecycleBinItem) {
  const routeByType: Record<RecycleBinItem["type"], string> = {
    Post: "posts",
    Category: "categories",
    Tag: "tags",
    Media: "media",
    Column: "columns",
    Moment: "moments"
  };
  await confirmAction(`确认彻底删除${recycleTypeLabel(item.type)}「${item.title}」？此操作不可恢复。`);
  await api<{ deleted: boolean }>(`/api/v1/admin/recycle-bin/${routeByType[item.type]}/${item.id}`, { method: "DELETE" });
  ElMessage.success(`${recycleTypeLabel(item.type)}已彻底删除`);
  await loadAll();
}

function recycleTypeLabel(type: RecycleBinItem["type"]) {
  return {
    Post: "文章",
    Category: "分类",
    Tag: "标签",
    Media: "媒体",
    Column: "专栏",
    Moment: "动态"
  }[type];
}

function canSelectRecycleItem(item: RecycleBinItem) {
  return recycleType.value === "Media" && item.type === "Media";
}

function handleRecycleSelection(selection: RecycleBinItem[]) {
  selectedRecycleIds.value = selection
    .filter((item) => item.type === "Media")
    .map((item) => item.id);
}

function showRecycleMediaReferences(item: RecycleBinItem) {
  mediaReferenceTitle.value = item.title;
  mediaReferenceLocationFilter.value = "";
  mediaReferenceDrawerVisible.value = true;
  mediaReferenceLoading.value = true;
  api<{ items: MediaReferenceSource[] }>(`/api/v1/admin/media/${item.id}/references`)
    .then((payload) => {
      mediaReferences.value = payload.items;
    })
    .finally(() => {
      mediaReferenceLoading.value = false;
    });
}

async function batchRestoreRecycleMedia() {
  if (selectedRecycleIds.value.length === 0) {
    ElMessage.warning("先选择媒体");
    return;
  }

  const result = await api<{ affected: number }>("/api/v1/admin/recycle-bin/media/batch/restore", {
    method: "POST",
    body: JSON.stringify({ ids: selectedRecycleIds.value })
  });
  ElMessage.success(`已恢复 ${result.affected} 个媒体文件`);
  selectedRecycleIds.value = [];
  await loadAll();
}

async function batchPermanentlyDeleteRecycleMedia() {
  if (selectedRecycleIds.value.length === 0) {
    ElMessage.warning("先选择媒体");
    return;
  }

  await confirmAction(`确认彻底删除 ${selectedRecycleIds.value.length} 个媒体文件？此操作不可恢复。`);
  const result = await api<{ affected: number }>("/api/v1/admin/recycle-bin/media/batch/delete", {
    method: "POST",
    body: JSON.stringify({ ids: selectedRecycleIds.value })
  });
  ElMessage.success(`已彻底删除 ${result.affected} 个媒体文件`);
  selectedRecycleIds.value = [];
  await loadAll();
}

function handlePostSelection(selection: Post[]) {
  selectedPostIds.value = selection.map((post) => post.id);
}

function handleCommentSelection(selection: CommentModerationItem[]) {
  selectedCommentIds.value = selection.filter((comment) => canBatchModerateComment(comment)).map((comment) => comment.id);
}

function canSelectComment(comment: CommentModerationItem) {
  return canBatchModerateComment(comment);
}

async function batchPublish() {
  if (selectedPostIds.value.length === 0) {
    ElMessage.warning("先选择文章");
    return;
  }

  const result = await api<{ affected: number }>("/api/v1/admin/posts/batch/publish", {
    method: "POST",
    body: JSON.stringify({ ids: selectedPostIds.value })
  });
  ElMessage.success(`已发布 ${result.affected} 篇文章`);
  await loadAll();
}

async function batchDraft() {
  if (selectedPostIds.value.length === 0) {
    ElMessage.warning("先选择文章");
    return;
  }

  const result = await api<{ affected: number }>("/api/v1/admin/posts/batch/draft", {
    method: "POST",
    body: JSON.stringify({ ids: selectedPostIds.value })
  });
  ElMessage.success(`已设为草稿 ${result.affected} 篇文章`);
  await loadAll();
}

async function batchDeletePosts() {
  if (selectedPostIds.value.length === 0) {
    ElMessage.warning("先选择文章");
    return;
  }

  const ids = [...selectedPostIds.value];
  await confirmAction(`确认将选中的 ${ids.length} 篇文章移入回收站？`);
  const result = await api<{ affected: number }>("/api/v1/admin/posts/batch/delete", {
    method: "POST",
    body: JSON.stringify({ ids })
  });
  posts.value = removeBatchDeletedPosts(posts.value, ids);
  selectedPostIds.value = [];
  ElMessage.success(`已删除 ${result.affected} 篇文章`);
}

function resetPostFilters() {
  Object.assign(postFilters, {
    keyword: "",
    status: "",
    visibility: "",
    categoryId: "",
    columnId: ""
  });
  void loadAll();
}

function commentStatusLabel(status: CommentModerationItem["status"]) {
  return commentStatusMeta(status).label;
}

function commentStatusTag(status: CommentModerationItem["status"]) {
  return commentStatusMeta(status).tagType;
}

function commentDeleteSourceLabel(source?: CommentModerationItem["deleteSource"]) {
  if (source === "Admin") {
    return "管理员删除";
  }

  if (source === "User") {
    return "用户删除";
  }

  return "未知来源";
}

function userStatusLabelForComment(status?: UserListItem["status"]) {
  return {
    Active: "正常",
    Banned: "已封禁",
    Deleted: "已注销"
  }[status as "Active" | "Banned" | "Deleted"] ?? "未知";
}

function commentActions(comment: CommentModerationItem) {
  return commentAvailableActions(comment);
}

function userStatusLabel(status: UserListItem["status"]) {
  return {
    Active: "正常",
    Banned: "已封禁",
    Deleted: "已注销"
  }[status];
}

function userStatusTag(status: UserListItem["status"]) {
  return {
    Active: "success",
    Banned: "danger",
    Deleted: "info"
  }[status] as "success" | "danger" | "info";
}

async function approveComment(comment: CommentModerationItem, keepDetailOpen = false) {
  const updated = await api<CommentModerationItem>(`/api/v1/admin/comments/${comment.id}/approve`, { method: "POST" });
  comments.value = applyModerationResult(comments.value, updated);
  skipNextLoadAll.value = true;
  ElMessage.success("评论已通过审核");
  await loadAll();
  if (keepDetailOpen) {
    await showCommentDetail(updated);
  }
}

async function rejectComment(comment: CommentModerationItem, keepDetailOpen = false) {
  const updated = await api<CommentModerationItem>(`/api/v1/admin/comments/${comment.id}/reject`, { method: "POST" });
  comments.value = applyModerationResult(comments.value, updated);
  skipNextLoadAll.value = true;
  ElMessage.success("评论已拒绝");
  await loadAll();
  if (keepDetailOpen) {
    await showCommentDetail(updated);
  }
}

async function showCommentDetail(comment: CommentModerationItem) {
  commentDetailDrawerVisible.value = true;
  commentDetailLoading.value = true;
  selectedCommentDetail.value = null;

  try {
    selectedCommentDetail.value = await api<CommentDetail>(`/api/v1/admin/comments/${comment.id}`);
  } finally {
    commentDetailLoading.value = false;
  }
}

async function batchApproveComments() {
  if (selectedCommentIds.value.length === 0) {
    ElMessage.warning("先选择评论");
    return;
  }

  const result = await api<{ affected: number }>("/api/v1/admin/comments/batch/approve", {
    method: "POST",
    body: JSON.stringify({ ids: selectedCommentIds.value })
  });
  selectedCommentIds.value = [];
  ElMessage.success(`已通过 ${result.affected} 条评论`);
  await loadAll();
}

async function batchRejectComments() {
  if (selectedCommentIds.value.length === 0) {
    ElMessage.warning("先选择评论");
    return;
  }

  const result = await api<{ affected: number }>("/api/v1/admin/comments/batch/reject", {
    method: "POST",
    body: JSON.stringify({ ids: selectedCommentIds.value })
  });
  selectedCommentIds.value = [];
  ElMessage.success(`已拒绝 ${result.affected} 条评论`);
  await loadAll();
}

async function batchDeleteComments() {
  if (selectedCommentIds.value.length === 0) {
    ElMessage.warning("先选择评论");
    return;
  }

  const ids = [...selectedCommentIds.value];
  await confirmAction(`确认删除选中的 ${ids.length} 条评论？如果包含顶级评论，其回复也会一起隐藏。`);
  const result = await api<{ affected: number }>("/api/v1/admin/comments/batch/delete", {
    method: "POST",
    body: JSON.stringify({ ids })
  });
  selectedCommentIds.value = [];
  ElMessage.success(`已删除 ${result.affected} 条评论`);
  await loadAll();
}

async function deleteComment(comment: CommentModerationItem, keepDetailOpen = false) {
  await confirmAction("确认删除这条评论？删除后前台不再展示。");
  await api<{ deleted: number }>(`/api/v1/admin/comments/${comment.id}`, { method: "DELETE" });
  comments.value = applyModerationResult(comments.value, comment.id);
  skipNextLoadAll.value = true;
  ElMessage.success("评论已删除");
  await loadAll();
  if (keepDetailOpen) {
    await showCommentDetail(comment);
  }
}

async function restoreComment(comment: CommentModerationItem, keepDetailOpen = false) {
  await confirmAction("确认恢复这条评论及其回复？恢复后符合条件的评论会重新在前台展示。");
  const result = await api<{ restored: number }>(`/api/v1/admin/comments/${comment.id}/restore`, { method: "POST" });
  comments.value = applyModerationResult(comments.value, comment.id);
  skipNextLoadAll.value = true;
  ElMessage.success(`已恢复 ${result.restored} 条评论`);
  await loadAll();
  if (keepDetailOpen) {
    await showCommentDetail(comment);
  }
}

async function openUserDetail(user: UserListItem) {
  selectedUser.value = await api<UserDetail>(`/api/v1/admin/users/${user.id}`);
}

async function banUser(user: UserListItem) {
  await confirmAction(`确认封禁用户「${user.nickname}」？封禁后该用户不能评论、点赞、收藏，历史评论会隐藏。`);
  await api<{ id: string; status: string }>(`/api/v1/admin/users/${user.id}/ban`, { method: "POST" });
  ElMessage.success("用户已封禁");
  await loadAll();
  await openUserDetail({ ...user, status: "Banned" });
}

async function unbanUser(user: UserListItem) {
  await api<{ id: string; status: string }>(`/api/v1/admin/users/${user.id}/unban`, { method: "POST" });
  ElMessage.success("用户已解封，历史评论会自动恢复显示");
  await loadAll();
  await openUserDetail({ ...user, status: "Active" });
}

function resetUserFilters() {
  Object.assign(userFilters, {
    keyword: "",
    status: ""
  });
  void loadAll();
}

function resetCommentFilters() {
  Object.assign(commentFilters, {
    keyword: "",
    status: "Pending"
  });
  void loadAll();
}

function chooseFile(event: Event) {
  const target = event.target as HTMLInputElement;
  selectedFiles.value = Array.from(target.files ?? []);
}

async function uploadMedia() {
  const [selectedFile] = selectedFiles.value;
  if (!selectedFile) {
    ElMessage.warning("先选择一张图片");
    return;
  }

  const form = new FormData();
  form.append("file", selectedFile);
  const media = await api<MediaAsset>("/api/v1/admin/media", { method: "POST", body: form });
  selectedFiles.value = [];
  postForm.markdown += `\n\n![${media.fileName}](/media/${media.objectKey})`;
  ElMessage.success("图片已加入媒体库，并插入当前文章");
  await loadAll();
}

async function batchUploadMedia() {
  if (selectedFiles.value.length === 0) {
    ElMessage.warning("先选择图片");
    return;
  }

  const form = new FormData();
  selectedFiles.value.forEach((file) => form.append("files", file));
  const result = await api<{ items: Array<{ fileName: string; success: boolean; media?: MediaAsset; code?: string }> }>(
    "/api/v1/admin/media/batch",
    { method: "POST", body: form }
  );
  const successCount = result.items.filter((item) => item.success).length;
  const failureCount = result.items.length - successCount;
  selectedFiles.value = [];
  ElMessage.success(`上传完成：成功 ${successCount} 张，失败 ${failureCount} 张`);
  await loadAll();
}

function startReplaceMedia(media: MediaAsset) {
  replacingMedia.value = media;
  if (replaceMediaInput.value) {
    replaceMediaInput.value.value = "";
    replaceMediaInput.value.click();
  }
}

async function replaceMediaFile(event: Event) {
  const target = event.target as HTMLInputElement;
  const [file] = Array.from(target.files ?? []);
  const media = replacingMedia.value;
  target.value = "";

  if (!file || !media) {
    replacingMedia.value = null;
    return;
  }

  try {
    await confirmAction(`确认用「${file.name}」替换图片「${media.fileName}」？引用位置会继续使用同一个媒体地址。`);

    const form = new FormData();
    form.append("file", file);
    const replaced = await api<MediaAsset>(`/api/v1/admin/media/${media.id}/file`, { method: "PUT", body: form });
    mediaAssets.value = mediaAssets.value.map((item) => (item.id === replaced.id ? replaced : item));
    ElMessage.success("图片已替换，引用位置会显示新图片");
  } finally {
    replacingMedia.value = null;
  }
}

function canSelectMedia(media: MediaAsset) {
  return !media.isReferenced;
}

function handleMediaSelection(selection: MediaAsset[]) {
  selectedMediaIds.value = selection.filter((media) => !media.isReferenced).map((media) => media.id);
}

async function batchDeleteMedia() {
  if (selectedMediaIds.value.length === 0) {
    ElMessage.warning("先选择未引用图片");
    return;
  }

  await confirmAction(`确认将 ${selectedMediaIds.value.length} 张图片移入回收站？`);
  const result = await api<{ affected: number }>("/api/v1/admin/media/batch/delete", {
    method: "POST",
    body: JSON.stringify({ ids: selectedMediaIds.value })
  });
  ElMessage.success(`已移入回收站 ${result.affected} 张图片`);
  selectedMediaIds.value = [];
  await loadAll();
}

async function showMediaReferences(media: MediaAsset) {
  mediaReferenceTitle.value = media.fileName;
  mediaReferenceLocationFilter.value = "";
  mediaReferenceDrawerVisible.value = true;
  mediaReferenceLoading.value = true;
  try {
    const payload = await api<{ items: MediaReferenceSource[] }>(`/api/v1/admin/media/${media.id}/references`);
    mediaReferences.value = payload.items;
  } finally {
    mediaReferenceLoading.value = false;
  }
}

function mediaReferenceTypeLabel(type: MediaReferenceSource["type"]) {
  return {
    Post: "文章",
    Column: "专栏",
    Moment: "动态",
    SiteSettings: "站点设置"
  }[type];
}

function mediaReferenceLocationLabel(location: MediaReferenceSource["location"]) {
  return {
    Cover: "封面",
    Markdown: "正文",
    Image: "配图",
    Logo: "Logo",
    DefaultOgImage: "默认 OG 图"
  }[location];
}

function referenceRowClass(type: MediaReferenceSource["type"], id: string) {
  const target = highlightedReferenceTarget.value;
  return target?.type === type && target.id === id ? "reference-target-row" : "";
}

function postReferenceRowClass({ row }: { row: Post }) {
  return referenceRowClass("Post", row.id);
}

function columnReferenceRowClass({ row }: { row: Column }) {
  return referenceRowClass("Column", row.id);
}

function momentReferenceRowClass({ row }: { row: Moment }) {
  return referenceRowClass("Moment", row.id);
}

async function openMediaReference(source: MediaReferenceSource) {
  if (source.type === "Post" && !posts.value.some((post) => post.id === source.targetId)) {
    Object.assign(postFilters, {
      keyword: "",
      status: "",
      visibility: "",
      categoryId: "",
      columnId: ""
    });
    await loadAll();
  }

  const moduleByType: Record<MediaReferenceSource["type"], string> = {
    Post: "posts",
    Column: "columns",
    Moment: "moments",
    SiteSettings: "settings"
  };

  activeModule.value = moduleByType[source.type];
  highlightedReferenceTarget.value = { type: source.type, id: source.targetId };
  mediaReferenceDrawerVisible.value = false;

  await nextTick();

  if (source.type === "Post") {
    const post = posts.value.find((item) => item.id === source.targetId);
    if (post) {
      editPost(post);
      activeMarkdownReference.value = source.location === "Markdown" ? source : null;
    }
  } else if (source.type === "Column") {
    activeMarkdownReference.value = null;
    const column = columns.value.find((item) => item.id === source.targetId);
    if (column) {
      editColumn(column);
    }
  } else if (source.type === "Moment") {
    activeMarkdownReference.value = null;
    const moment = moments.value.find((item) => item.id === source.targetId);
    if (moment) {
      editMoment(moment);
    }
  } else {
    activeMarkdownReference.value = null;
    window.scrollTo({ top: 0, behavior: "smooth" });
  }

  window.setTimeout(() => {
    if (highlightedReferenceTarget.value?.id === source.targetId) {
      highlightedReferenceTarget.value = null;
    }
  }, 5000);
}

async function copyActiveMarkdownReference() {
  if (!activeMarkdownReference.value) {
    return;
  }

  await navigator.clipboard.writeText(activeMarkdownReference.value.summary);
  ElMessage.success("已复制引用片段，可在编辑器中搜索定位");
}

async function deleteMedia(media: MediaAsset) {
  await confirmAction(`确认删除图片「${media.fileName}」？已被文章引用时会被后端拦截。`);
  await api<{ deleted: boolean }>(`/api/v1/admin/media/${media.id}`, { method: "DELETE" });
  ElMessage.success("图片已删除");
  await loadAll();
}

async function deleteMediaWithReferenceGuide(media: MediaAsset) {
  try {
    await deleteMedia(media);
  } catch (error) {
    if (error instanceof ApiRequestError && error.code === "MEDIA_IN_USE") {
      ElMessage.warning("图片正在被内容引用，已打开引用来源");
      await showMediaReferences(media);
      return;
    }

    throw error;
  }
}

function resetMediaFilters() {
  Object.assign(mediaFilters, {
    keyword: "",
    contentType: "",
    referenceState: "",
    uploadedFrom: "",
    uploadedTo: ""
  });
  void loadAll();
}

async function confirmAction(message: string) {
  await ElMessageBox.confirm(message, "二次确认", {
    confirmButtonText: "确认",
    cancelButtonText: "取消",
    type: "warning"
  });
}

onMounted(loadAll);
</script>

<template>
  <main v-if="!isLoggedIn" class="login-screen">
    <el-form class="login-panel" label-position="top" @submit.prevent="login">
      <span class="brand-mark">Z</span>
      <h1>Zane Admin</h1>
      <p>访问内容工作台需要管理员身份。</p>
      <el-form-item label="邮箱">
        <el-input v-model="loginForm.email" autocomplete="username" />
      </el-form-item>
      <el-form-item label="密码">
        <el-input v-model="loginForm.password" autocomplete="current-password" show-password type="password" />
      </el-form-item>
      <el-button type="primary" native-type="submit">登录</el-button>
    </el-form>
  </main>

  <el-container v-else class="admin-shell">
    <el-aside width="248px" class="admin-sidebar">
      <div class="brand">
        <span class="brand-mark">Z</span>
        <div>
          <strong>Zane Admin</strong>
          <small>内容工作台</small>
        </div>
      </div>
      <el-menu v-model:default-active="activeModule" @select="activeModule = $event">
        <el-menu-item index="overview">概览</el-menu-item>
        <el-menu-item index="posts">文章</el-menu-item>
        <el-menu-item index="home">首页推荐</el-menu-item>
        <el-menu-item index="columns">专栏</el-menu-item>
        <el-menu-item index="moments">动态</el-menu-item>
        <el-menu-item index="comments">评论审核</el-menu-item>
        <el-menu-item index="users">用户</el-menu-item>
        <el-menu-item index="pages">页面</el-menu-item>
        <el-menu-item index="settings">系统设置</el-menu-item>
        <el-menu-item index="email">邮件模板</el-menu-item>
        <el-menu-item index="operations">运维</el-menu-item>
        <el-menu-item index="audit">审计记录</el-menu-item>
        <el-menu-item index="cleanup">内容清理</el-menu-item>
        <el-menu-item index="taxonomy">分类与标签</el-menu-item>
        <el-menu-item index="media">媒体库</el-menu-item>
        <el-menu-item index="recycle">回收站</el-menu-item>
      </el-menu>
    </el-aside>

    <el-container>
      <el-header class="admin-header">
        <div>
          <strong>里程碑 3</strong>
          <span>文章、专栏、动态与媒体库</span>
        </div>
        <div class="header-actions">
          <el-button :loading="loading" @click="loadAll">刷新</el-button>
          <el-button @click="accessToken = ''">退出</el-button>
        </div>
      </el-header>

      <el-main v-loading="loading" class="admin-main">
        <section v-if="activeModule === 'overview'" class="panel">
          <div class="panel-title">
            <div>
              <h2>概览</h2>
              <span>集中查看内容、互动、用户和系统配置的数量统计。</span>
            </div>
            <el-button :loading="loading" @click="loadAll">刷新数据</el-button>
          </div>
          <div class="stats-grid overview-stats">
            <article v-for="stat in dashboardStats" :key="stat.label" class="stat-card">
              <span>{{ stat.label }}</span>
              <strong>{{ stat.value }}</strong>
            </article>
          </div>
        </section>

        <section v-if="activeModule === 'posts'" class="content-grid">
          <el-form class="panel" label-position="top" @submit.prevent="savePost">
            <div class="panel-title">
              <h2>{{ editingPostId ? "编辑文章" : "写文章" }}</h2>
              <el-button v-if="editingPostId" text @click="clearPostForm">新建</el-button>
            </div>
            <div class="form-row">
              <el-form-item label="标题">
                <el-input v-model="postForm.title" placeholder=".NET 10 入门" />
              </el-form-item>
              <el-form-item label="Slug">
                <el-input v-model="postForm.slug" placeholder="dotnet-10-start" />
              </el-form-item>
            </div>
            <el-form-item label="摘要">
              <el-input v-model="postForm.summary" maxlength="200" show-word-limit />
            </el-form-item>
            <div class="form-row">
              <el-form-item label="分类">
                <el-select v-model="postForm.categoryId" clearable placeholder="选择分类">
                  <el-option v-for="category in categories" :key="category.id" :label="category.name" :value="category.id" />
                </el-select>
              </el-form-item>
              <el-form-item label="专栏">
                <el-select v-model="postForm.columnId" clearable placeholder="可选，一个文章最多一个专栏">
                  <el-option v-for="column in columns" :key="column.id" :label="column.title" :value="column.id" />
                </el-select>
              </el-form-item>
            </div>
            <el-form-item label="封面">
              <el-select v-model="postForm.coverMediaId" clearable placeholder="从媒体库选择">
                <el-option v-for="media in mediaAssets" :key="media.id" :label="media.fileName" :value="media.id" />
              </el-select>
              <div v-if="selectedPostCoverMedia" class="selected-media-preview selected-media-preview--wide">
                <img :alt="selectedPostCoverMedia.fileName" :src="selectedPostCoverMedia.thumbnailUrl" loading="lazy" />
                <div>
                  <strong>{{ selectedPostCoverMedia.fileName }}</strong>
                  <span>{{ selectedPostCoverMedia.contentType }}</span>
                </div>
              </div>
            </el-form-item>
            <div class="form-row">
              <el-form-item label="可见性">
                <el-segmented
                  v-model="postForm.visibility"
                  :options="[{ label: '公开', value: 'Public' }, { label: '登录可见', value: 'LoginRequired' }]"
                />
              </el-form-item>
            </div>
            <div class="form-row">
              <el-form-item label="标签">
                <el-select v-model="postForm.tagIds" multiple placeholder="选择标签">
                  <el-option v-for="tag in tags" :key="tag.id" :label="`${tag.name} · ${tag.kind}`" :value="tag.id" />
                </el-select>
              </el-form-item>
              <el-form-item label="状态">
                <el-tag>{{ editingPostId ? "编辑已有文章" : "新草稿" }}</el-tag>
              </el-form-item>
            </div>
            <el-form-item label="Markdown">
              <div v-if="activeMarkdownReference" class="markdown-reference-locator">
                <div>
                  <strong>正文图片引用定位</strong>
                  <span>{{ activeMarkdownReference.summary }}</span>
                </div>
                <el-button size="small" @click="copyActiveMarkdownReference">复制片段</el-button>
              </div>
              <MdEditor v-model="postForm.markdown" language="zh-CN" preview-theme="github" code-theme="github" />
            </el-form-item>
            <el-button type="primary" native-type="submit">{{ submitLabel }}</el-button>
          </el-form>

          <div class="panel">
            <h2>前台效果预览</h2>
            <article class="preview" v-html="previewHtml" />
          </div>
        </section>

        <section v-if="activeModule === 'posts'" class="panel">
          <div class="panel-title">
            <h2>文章列表</h2>
            <div class="header-actions">
              <input ref="postImportInput" accept=".md,.markdown,.zip,text/markdown,application/zip" class="sr-only-input" multiple type="file" @change="handlePostImport" />
              <el-button :loading="importingPosts" @click="startPostImport">批量导入 Markdown/ZIP</el-button>
              <el-button :disabled="selectedPostCount === 0" @click="batchDraft">批量设草稿</el-button>
              <el-button :disabled="selectedPostCount === 0" type="primary" @click="batchPublish">批量发布</el-button>
              <el-button :disabled="selectedPostCount === 0" type="danger" @click="batchDeletePosts">批量删除</el-button>
            </div>
          </div>
          <div class="filter-bar">
            <el-input v-model="postFilters.keyword" clearable placeholder="关键词" />
            <el-select v-model="postFilters.status" clearable placeholder="状态">
              <el-option label="草稿" value="Draft" />
              <el-option label="已发布" value="Published" />
            </el-select>
            <el-select v-model="postFilters.visibility" clearable placeholder="可见性">
              <el-option label="公开" value="Public" />
              <el-option label="登录可见" value="LoginRequired" />
            </el-select>
            <el-select v-model="postFilters.categoryId" clearable placeholder="分类">
              <el-option v-for="category in categories" :key="category.id" :label="category.name" :value="category.id" />
            </el-select>
            <el-select v-model="postFilters.columnId" clearable placeholder="专栏">
              <el-option v-for="column in columns" :key="column.id" :label="column.title" :value="column.id" />
            </el-select>
            <el-button type="primary" @click="loadAll">筛选</el-button>
            <el-button @click="resetPostFilters">重置</el-button>
          </div>
          <el-table v-if="postImportResults.length > 0" :data="postImportResults" border class="mb-4">
            <el-table-column prop="fileName" label="导入文件" min-width="180" />
            <el-table-column label="结果" width="100">
              <template #default="{ row }">
                <el-tag :type="row.success ? 'success' : 'danger'">{{ row.success ? "成功" : "失败" }}</el-tag>
              </template>
            </el-table-column>
            <el-table-column label="文章/原因" min-width="220">
              <template #default="{ row }">
                <span v-if="row.success">{{ row.post?.title }} / {{ row.post?.slug }}</span>
                <span v-else>{{ row.code }}：{{ row.message }}</span>
              </template>
            </el-table-column>
          </el-table>
          <el-table :data="posts" border :row-class-name="postReferenceRowClass" @selection-change="handlePostSelection">
            <el-table-column type="selection" width="48" />
            <el-table-column prop="title" label="标题" min-width="180" />
            <el-table-column prop="status" label="状态" width="110" />
            <el-table-column prop="visibility" label="可见性" width="120" />
            <el-table-column label="分类" width="140">
              <template #default="{ row }">{{ row.category?.name ?? "-" }}</template>
            </el-table-column>
            <el-table-column label="专栏" width="160">
              <template #default="{ row }">{{ row.column?.title ?? "-" }}</template>
            </el-table-column>
            <el-table-column label="标签" min-width="180">
              <template #default="{ row }">
                <el-tag v-for="tag in row.tags" :key="tag.id" size="small" class="tag-chip">{{ tag.name }}</el-tag>
              </template>
            </el-table-column>
            <el-table-column prop="readMinutes" label="阅读" width="90" />
            <el-table-column prop="scheduledPublishAt" label="定时发布" min-width="190" />
            <el-table-column label="操作" width="300">
              <template #default="{ row }">
                <el-button size="small" @click="editPost(row)">编辑</el-button>
                <el-button v-if="row.status === 'Draft'" size="small" type="primary" @click="publishPost(row)">发布</el-button>
                <el-button v-else size="small" @click="setDraft(row)">设草稿</el-button>
                <el-button v-if="row.status === 'Draft'" size="small" @click="schedulePost(row)">定时</el-button>
                <el-button size="small" type="danger" @click="deletePost(row)">删除</el-button>
              </template>
            </el-table-column>
          </el-table>
        </section>

        <section v-if="activeModule === 'home'" class="content-grid">
          <el-form class="panel" label-position="top" @submit.prevent="addRecommendation">
            <div class="panel-title">
              <div>
                <h2>添加推荐</h2>
                <span>推荐内容可选择文章或专栏，前台首页优先展示这里的配置。</span>
              </div>
            </div>
            <div class="form-row">
              <el-form-item label="内容类型">
                <el-segmented
                  v-model="recommendationForm.targetType"
                  :options="[{ label: '文章', value: 'Post' }, { label: '专栏', value: 'Column' }]"
                  @change="recommendationForm.targetId = ''"
                />
              </el-form-item>
              <el-form-item label="展示位置">
                <el-segmented
                  v-model="recommendationForm.slot"
                  :options="[{ label: '主推荐', value: 'Primary' }, { label: '次推荐', value: 'Secondary' }]"
                />
              </el-form-item>
            </div>
            <el-form-item label="推荐内容">
              <el-select v-model="recommendationForm.targetId" filterable placeholder="选择文章或专栏">
                <el-option
                  v-for="option in recommendationTargetOptions"
                  :key="option.value"
                  :label="option.label"
                  :value="option.value"
                />
              </el-select>
            </el-form-item>
            <el-form-item label="排序">
              <el-input-number v-model="recommendationForm.sortOrder" :min="0" />
            </el-form-item>
            <el-button type="primary" native-type="submit">加入推荐列表</el-button>
          </el-form>

          <div class="panel">
            <div class="panel-title">
              <h2>当前推荐</h2>
              <el-button type="primary" @click="saveRecommendations">保存推荐</el-button>
            </div>
            <el-table :data="homeRecommendations" border>
              <el-table-column label="位置" width="110">
                <template #default="{ row }">{{ row.slot === "Primary" ? "主推荐" : "次推荐" }}</template>
              </el-table-column>
              <el-table-column label="类型" width="90">
                <template #default="{ row }">{{ row.targetType === "Post" ? "文章" : "专栏" }}</template>
              </el-table-column>
              <el-table-column label="标题" min-width="180">
                <template #default="{ row }">{{ recommendationTitle(row) }}</template>
              </el-table-column>
              <el-table-column prop="sortOrder" label="排序" width="90" />
              <el-table-column label="操作" width="90">
                <template #default="{ row }">
                  <el-button size="small" type="danger" @click="removeRecommendation(row)">移除</el-button>
                </template>
              </el-table-column>
            </el-table>
            <p class="muted-line">建议首页保持 3-5 条推荐；未配置时前台会继续使用最新文章兜底。</p>
          </div>
        </section>

        <section v-if="activeModule === 'taxonomy'" class="content-grid">
          <el-form class="panel" label-position="top" @submit.prevent="saveCategory">
            <div class="panel-title">
              <h2>{{ editingCategoryId ? "编辑分类" : "新分类" }}</h2>
              <el-button v-if="editingCategoryId" text @click="clearCategoryForm">新建</el-button>
            </div>
            <el-form-item label="名称"><el-input v-model="categoryForm.name" /></el-form-item>
            <el-form-item label="Slug"><el-input v-model="categoryForm.slug" /></el-form-item>
            <el-form-item label="排序"><el-input-number v-model="categoryForm.sortOrder" :min="0" /></el-form-item>
            <el-button type="primary" native-type="submit">{{ categorySubmitLabel }}</el-button>
          </el-form>

          <el-form class="panel" label-position="top" @submit.prevent="saveTag">
            <div class="panel-title">
              <h2>{{ editingTagId ? "编辑标签" : "新标签" }}</h2>
              <el-button v-if="editingTagId" text @click="clearTagForm">新建</el-button>
            </div>
            <el-form-item label="名称"><el-input v-model="tagForm.name" /></el-form-item>
            <el-form-item label="Slug"><el-input v-model="tagForm.slug" /></el-form-item>
            <el-form-item label="类型">
              <el-segmented v-model="tagForm.kind" :options="[{ label: '普通', value: 'Normal' }, { label: '技术栈', value: 'TechStack' }]" />
            </el-form-item>
            <el-button type="primary" native-type="submit">{{ tagSubmitLabel }}</el-button>
          </el-form>
        </section>

        <section v-if="activeModule === 'taxonomy'" class="content-grid">
          <div class="panel">
            <h2>分类</h2>
            <el-table :data="categories" border>
              <el-table-column prop="name" label="名称" />
              <el-table-column prop="slug" label="Slug" />
              <el-table-column prop="sortOrder" label="排序" width="90" />
              <el-table-column label="操作" width="150">
                <template #default="{ row }">
                  <el-button size="small" @click="editCategory(row)">编辑</el-button>
                  <el-button size="small" type="danger" @click="deleteCategory(row)">删除</el-button>
                </template>
              </el-table-column>
            </el-table>
          </div>
          <div class="panel">
            <h2>标签</h2>
            <el-table :data="tags" border>
              <el-table-column prop="name" label="名称" />
              <el-table-column prop="slug" label="Slug" />
              <el-table-column prop="kind" label="类型" width="120" />
              <el-table-column label="操作" width="150">
                <template #default="{ row }">
                  <el-button size="small" @click="editTag(row)">编辑</el-button>
                  <el-button size="small" type="danger" @click="deleteTag(row)">删除</el-button>
                </template>
              </el-table-column>
            </el-table>
          </div>
        </section>

        <section v-if="activeModule === 'columns'" class="content-grid">
          <el-form class="panel" label-position="top" @submit.prevent="saveColumn">
            <div class="panel-title">
              <h2>{{ editingColumnId ? "编辑专栏" : "新专栏" }}</h2>
              <el-button v-if="editingColumnId" text @click="clearColumnForm">新建</el-button>
            </div>
            <div class="form-row">
              <el-form-item label="标题"><el-input v-model="columnForm.title" placeholder=".NET 深入" /></el-form-item>
              <el-form-item label="Slug"><el-input v-model="columnForm.slug" placeholder="dotnet-deep" /></el-form-item>
            </div>
            <el-form-item label="简介"><el-input v-model="columnForm.summary" maxlength="200" show-word-limit /></el-form-item>
            <div class="form-row">
              <el-form-item label="可见性">
                <el-segmented
                  v-model="columnForm.visibility"
                  :options="[{ label: '公开', value: 'Public' }, { label: '登录可见', value: 'LoginRequired' }]"
                />
              </el-form-item>
              <el-form-item label="排序"><el-input-number v-model="columnForm.sortOrder" :min="0" /></el-form-item>
            </div>
            <el-form-item label="封面">
              <el-select v-model="columnForm.coverMediaId" clearable placeholder="从媒体库选择">
                <el-option v-for="media in mediaAssets" :key="media.id" :label="media.fileName" :value="media.id" />
              </el-select>
              <div v-if="selectedColumnCoverMedia" class="selected-media-preview selected-media-preview--wide">
                <img :alt="selectedColumnCoverMedia.fileName" :src="selectedColumnCoverMedia.thumbnailUrl" loading="lazy" />
                <div>
                  <strong>{{ selectedColumnCoverMedia.fileName }}</strong>
                  <span>{{ selectedColumnCoverMedia.contentType }}</span>
                </div>
              </div>
            </el-form-item>
            <el-button type="primary" native-type="submit">{{ columnSubmitLabel }}</el-button>
          </el-form>

          <div class="panel">
            <h2>专栏列表</h2>
            <el-table :data="columns" border :row-class-name="columnReferenceRowClass">
              <el-table-column prop="title" label="标题" min-width="180" />
              <el-table-column prop="slug" label="Slug" min-width="160" />
              <el-table-column prop="summary" label="简介" min-width="220" show-overflow-tooltip />
              <el-table-column prop="visibility" label="可见性" width="120" />
              <el-table-column prop="sortOrder" label="排序" width="90" />
              <el-table-column label="操作" width="150">
                <template #default="{ row }">
                  <el-button size="small" @click="editColumn(row)">编辑</el-button>
                  <el-button size="small" type="danger" @click="deleteColumn(row)">删除</el-button>
                </template>
              </el-table-column>
            </el-table>
          </div>
        </section>

        <section v-if="activeModule === 'moments'" class="content-grid">
          <el-form class="panel" label-position="top" @submit.prevent="saveMoment">
            <div class="panel-title">
              <h2>{{ editingMomentId ? "编辑动态" : "新动态" }}</h2>
              <el-button v-if="editingMomentId" text @click="clearMomentForm">新建</el-button>
            </div>
            <el-form-item label="内容">
              <MdEditor v-model="momentForm.markdown" language="zh-CN" preview-theme="github" :toolbars-exclude="['save']" />
            </el-form-item>
            <div class="form-row">
              <el-form-item label="置顶">
                <el-switch v-model="momentForm.isPinned" />
              </el-form-item>
              <el-form-item label="配图">
                <el-select v-model="momentForm.imageMediaId" clearable placeholder="从媒体库选择">
                  <el-option v-for="media in mediaAssets" :key="media.id" :label="media.fileName" :value="media.id" />
                </el-select>
                <div v-if="selectedMomentImageMedia" class="selected-media-preview selected-media-preview--wide">
                  <img :alt="selectedMomentImageMedia.fileName" :src="selectedMomentImageMedia.thumbnailUrl" loading="lazy" />
                  <div>
                    <strong>{{ selectedMomentImageMedia.fileName }}</strong>
                    <span>{{ selectedMomentImageMedia.contentType }}</span>
                  </div>
                </div>
              </el-form-item>
            </div>
            <el-button type="primary" native-type="submit">{{ momentSubmitLabel }}</el-button>
          </el-form>

          <div class="panel">
            <h2>动态列表</h2>
            <el-table :data="moments" border :row-class-name="momentReferenceRowClass">
              <el-table-column label="内容摘要" min-width="260" show-overflow-tooltip>
                <template #default="{ row }">{{ row.markdown }}</template>
              </el-table-column>
              <el-table-column label="置顶" width="90">
                <template #default="{ row }">
                  <el-tag :type="row.isPinned ? 'warning' : 'info'">{{ row.isPinned ? "是" : "否" }}</el-tag>
                </template>
              </el-table-column>
              <el-table-column prop="publishedAt" label="发布时间" min-width="190" />
              <el-table-column prop="updatedAt" label="更新时间" min-width="190" />
              <el-table-column label="操作" width="150">
                <template #default="{ row }">
                  <el-button size="small" @click="editMoment(row)">编辑</el-button>
                  <el-button size="small" type="danger" @click="deleteMoment(row)">删除</el-button>
                </template>
              </el-table-column>
            </el-table>
          </div>
        </section>

        <section v-if="activeModule === 'comments'" class="panel">
          <div class="panel-title">
            <div>
              <h2>评论审核</h2>
              <span>默认展示待审核评论，通过后才会出现在文章页。</span>
            </div>
            <div class="header-actions">
              <el-button :disabled="selectedCommentCount === 0" type="primary" @click="batchApproveComments">批量通过</el-button>
              <el-button :disabled="selectedCommentCount === 0" @click="batchRejectComments">批量拒绝</el-button>
              <el-button :disabled="selectedCommentCount === 0" type="danger" @click="batchDeleteComments">批量删除</el-button>
            </div>
          </div>
          <div class="filter-bar">
            <el-input v-model="commentFilters.keyword" clearable placeholder="关键词、文章或昵称" />
            <el-select v-model="commentFilters.status" placeholder="状态">
              <el-option label="全部" value="All" />
              <el-option label="待审核" value="Pending" />
              <el-option label="已通过" value="Approved" />
              <el-option label="已拒绝" value="Rejected" />
              <el-option label="已删除" value="Deleted" />
            </el-select>
            <el-button type="primary" @click="loadAll">筛选</el-button>
            <el-button @click="resetCommentFilters">重置</el-button>
          </div>
          <div class="moderation-summary">
            <article>
              <span>当前列表</span>
              <strong>{{ commentModerationSummary.total }}</strong>
            </article>
            <article>
              <span>待审核</span>
              <strong>{{ commentModerationSummary.pending }}</strong>
            </article>
            <article>
              <span>已通过</span>
              <strong>{{ commentModerationSummary.approved }}</strong>
            </article>
            <article>
              <span>已拒绝</span>
              <strong>{{ commentModerationSummary.rejected }}</strong>
            </article>
            <article>
              <span>已删除</span>
              <strong>{{ commentModerationSummary.deleted }}</strong>
            </article>
            <article>
              <span>楼中楼</span>
              <strong>{{ commentModerationSummary.replies }}</strong>
            </article>
          </div>
          <el-table :data="comments" border row-key="id" @selection-change="handleCommentSelection">
            <el-table-column :selectable="canSelectComment" type="selection" width="48" />
            <el-table-column label="状态" width="100">
              <template #default="{ row }">
                <el-space direction="vertical" alignment="flex-start" :size="4">
                  <el-tag :type="commentStatusTag(row.status)">{{ commentStatusLabel(row.status) }}</el-tag>
                  <span v-if="row.isDeleted" class="muted-text">{{ commentDeleteSourceLabel(row.deleteSource) }}</span>
                </el-space>
              </template>
            </el-table-column>
            <el-table-column label="来源" min-width="220">
              <template #default="{ row }">
                <div class="comment-source">
                  <strong>{{ row.postTitle || "内容已不可用" }}</strong>
                  <span>{{ commentScopeLabel(row) }}</span>
                </div>
              </template>
            </el-table-column>
            <el-table-column prop="authorName" label="评论者" width="120" />
            <el-table-column label="内容" min-width="260">
              <template #default="{ row }">
                <div v-if="row.isDeleted" class="muted-text">该评论已删除，前台不再展示。</div>
                <div v-else class="comment-preview" v-html="row.html" />
              </template>
            </el-table-column>
            <el-table-column prop="createdAt" label="提交时间" min-width="190" />
            <el-table-column prop="updatedAt" label="更新时间" min-width="190" />
            <el-table-column label="操作" width="310" fixed="right">
              <template #default="{ row }">
                <el-button size="small" @click="showCommentDetail(row)">详情</el-button>
                <el-button v-if="commentActions(row).canApprove" size="small" type="primary" @click="approveComment(row)">通过</el-button>
                <el-button v-if="commentActions(row).canReject" size="small" @click="rejectComment(row)">拒绝</el-button>
                <el-button v-if="commentActions(row).canDelete" size="small" type="danger" @click="deleteComment(row)">删除</el-button>
                <el-button v-else-if="commentActions(row).canRestore" size="small" type="primary" @click="restoreComment(row)">恢复</el-button>
                <el-tag v-else type="info">不可恢复</el-tag>
              </template>
            </el-table-column>
          </el-table>
        </section>

        <el-drawer v-model="commentDetailDrawerVisible" size="620px" title="评论详情">
          <div v-loading="commentDetailLoading">
            <template v-if="selectedCommentDetail">
              <section class="detail-block">
                <h3>基础信息</h3>
                <el-descriptions :column="1" border>
                  <el-descriptions-item label="文章">{{ selectedCommentDetail.postTitle || "内容已不可用" }}</el-descriptions-item>
                  <el-descriptions-item label="状态">
                    <el-tag :type="commentStatusTag(selectedCommentDetail.status)">{{ commentStatusLabel(selectedCommentDetail.status) }}</el-tag>
                    <span v-if="selectedCommentDetail.isDeleted" class="inline-note muted-text">
                      {{ commentDeleteSourceLabel(selectedCommentDetail.deleteSource) }}
                    </span>
                  </el-descriptions-item>
                  <el-descriptions-item label="提交时间">{{ selectedCommentDetail.createdAt }}</el-descriptions-item>
                  <el-descriptions-item label="更新时间">{{ selectedCommentDetail.updatedAt }}</el-descriptions-item>
                  <el-descriptions-item v-if="selectedCommentDetail.deletedAt" label="删除时间">
                    {{ selectedCommentDetail.deletedAt }}
                  </el-descriptions-item>
                </el-descriptions>
              </section>

              <section class="detail-block">
                <h3>评论者</h3>
                <el-descriptions :column="1" border>
                  <el-descriptions-item label="昵称">{{ selectedCommentDetail.author?.nickname || selectedCommentDetail.authorName }}</el-descriptions-item>
                  <el-descriptions-item label="邮箱">{{ selectedCommentDetail.author?.email || "-" }}</el-descriptions-item>
                  <el-descriptions-item label="状态">{{ userStatusLabelForComment(selectedCommentDetail.author?.status) }}</el-descriptions-item>
                </el-descriptions>
              </section>

              <section class="detail-block">
                <h3>作者近期评论</h3>
                <div class="recent-comment-list">
                  <article v-for="recent in selectedCommentDetail.authorRecentComments" :key="recent.id" class="recent-comment-item">
                    <div class="recent-comment-meta">
                      <strong>{{ recent.postTitle || "内容已不可用" }}</strong>
                      <span>{{ recent.createdAt }}</span>
                    </div>
                    <div class="recent-comment-tags">
                      <el-tag size="small" :type="commentStatusTag(recent.status)">{{ commentStatusLabel(recent.status) }}</el-tag>
                      <el-tag v-if="recent.parentId" size="small" type="info">回复</el-tag>
                      <el-tag v-if="recent.isDeleted" size="small" type="danger">{{ commentDeleteSourceLabel(recent.deleteSource) }}</el-tag>
                    </div>
                    <div class="comment-preview" v-html="recent.html" />
                  </article>
                </div>
                <el-empty v-if="selectedCommentDetail.authorRecentComments.length === 0" description="暂无近期评论" />
              </section>

              <section v-if="selectedCommentDetail.parent" class="detail-block">
                <h3>父评论</h3>
                <div class="comment-source">
                  <strong>{{ selectedCommentDetail.parent.authorName }}</strong>
                  <span>{{ selectedCommentDetail.parent.createdAt }}</span>
                </div>
                <div v-if="selectedCommentDetail.parent.isDeleted" class="muted-text">父评论已删除。</div>
                <div v-else class="comment-preview" v-html="selectedCommentDetail.parent.html" />
              </section>

              <section class="detail-block">
                <h3>当前公开版本</h3>
                <div v-if="selectedCommentDetail.isDeleted" class="muted-text">该评论已删除，内容不再公开展示。</div>
                <div v-else class="comment-preview" v-html="selectedCommentDetail.html" />
              </section>

              <section v-if="selectedCommentDetail.pendingHtml" class="detail-block">
                <h3>待审核版本</h3>
                <div class="comment-preview" v-html="selectedCommentDetail.pendingHtml" />
              </section>

              <div class="drawer-actions">
                <el-button
                  v-if="commentActions(selectedCommentDetail).canApprove"
                  type="primary"
                  @click="approveComment(selectedCommentDetail, true)"
                >
                  通过
                </el-button>
                <el-button
                  v-if="commentActions(selectedCommentDetail).canReject"
                  @click="rejectComment(selectedCommentDetail, true)"
                >
                  拒绝
                </el-button>
                <el-button
                  v-if="commentActions(selectedCommentDetail).canDelete"
                  type="danger"
                  @click="deleteComment(selectedCommentDetail, true)"
                >
                  删除
                </el-button>
                <el-button
                  v-if="commentActions(selectedCommentDetail).canRestore"
                  type="primary"
                  @click="restoreComment(selectedCommentDetail, true)"
                >
                  恢复
                </el-button>
              </div>
            </template>
            <el-empty v-else-if="!commentDetailLoading" description="暂无详情" />
          </div>
        </el-drawer>

        <section v-if="activeModule === 'users'" class="content-grid">
          <div class="panel">
            <div class="panel-title">
              <div>
                <h2>用户管理</h2>
                <span>查看读者资料、互动数据，并执行封禁或解封。</span>
              </div>
            </div>
            <div class="filter-bar">
              <el-input v-model="userFilters.keyword" clearable placeholder="昵称或邮箱" />
              <el-select v-model="userFilters.status" clearable placeholder="状态">
                <el-option label="正常" value="Active" />
                <el-option label="已封禁" value="Banned" />
                <el-option label="已注销" value="Deleted" />
              </el-select>
              <el-button type="primary" @click="loadAll">筛选</el-button>
              <el-button @click="resetUserFilters">重置</el-button>
            </div>
            <el-table :data="users" border @row-click="openUserDetail">
              <el-table-column label="状态" width="100">
                <template #default="{ row }">
                  <el-tag :type="userStatusTag(row.status)">{{ userStatusLabel(row.status) }}</el-tag>
                </template>
              </el-table-column>
              <el-table-column prop="nickname" label="昵称" min-width="140" show-overflow-tooltip />
              <el-table-column prop="email" label="邮箱" min-width="220" show-overflow-tooltip />
              <el-table-column prop="commentCount" label="评论" width="90" />
              <el-table-column prop="favoriteCount" label="收藏" width="90" />
              <el-table-column prop="createdAt" label="注册时间" min-width="180" />
              <el-table-column label="操作" width="150" fixed="right">
                <template #default="{ row }">
                  <el-button v-if="row.status === 'Banned'" size="small" type="success" @click.stop="unbanUser(row)">解封</el-button>
                  <el-button v-else size="small" type="danger" @click.stop="banUser(row)">封禁</el-button>
                </template>
              </el-table-column>
            </el-table>
          </div>

          <div class="panel">
            <template v-if="selectedUser">
              <div class="panel-title">
                <div>
                  <h2>{{ selectedUser.nickname }}</h2>
                  <span>{{ selectedUser.email || "未绑定邮箱" }}</span>
                </div>
                <el-tag :type="userStatusTag(selectedUser.status)">{{ userStatusLabel(selectedUser.status) }}</el-tag>
              </div>
              <div class="stats-grid compact">
                <div>
                  <strong>{{ selectedUser.commentCount }}</strong>
                  <span>评论</span>
                </div>
                <div>
                  <strong>{{ selectedUser.favoriteCount }}</strong>
                  <span>收藏</span>
                </div>
              </div>
              <p class="muted-line">注册：{{ selectedUser.createdAt }} / 更新：{{ selectedUser.updatedAt }}</p>

              <h3>最近评论</h3>
              <el-table :data="selectedUser.comments" border>
                <el-table-column prop="postTitle" label="文章" min-width="180" show-overflow-tooltip />
                <el-table-column label="状态" width="120">
                  <template #default="{ row }">
                    <span>{{ row.isDeleted ? "已删除" : row.status }}</span>
                  </template>
                </el-table-column>
                <el-table-column prop="createdAt" label="时间" min-width="180" />
              </el-table>

              <h3>最近收藏</h3>
              <el-table :data="selectedUser.favorites" border>
                <el-table-column prop="postTitle" label="文章" min-width="180" show-overflow-tooltip />
                <el-table-column prop="createdAt" label="时间" min-width="180" />
              </el-table>
            </template>
            <el-empty v-else description="选择一个用户查看资料、评论和收藏" />
          </div>
        </section>

        <section v-if="activeModule === 'pages'" class="content-grid">
          <el-form class="panel" label-position="top" @submit.prevent="saveAboutPage">
            <div class="panel-title">
              <div>
                <h2>关于页</h2>
                <span>保存后前台 /home/about 立即读取公开版本。</span>
              </div>
            </div>
            <el-form-item label="标题">
              <el-input v-model="aboutForm.title" maxlength="80" show-word-limit />
            </el-form-item>
            <el-form-item label="Markdown">
              <MdEditor v-model="aboutForm.markdown" language="zh-CN" preview-theme="github" code-theme="github" />
            </el-form-item>
            <el-button type="primary" native-type="submit">保存关于页</el-button>
          </el-form>

          <div class="panel">
            <h2>当前公开内容</h2>
            <p class="muted-line">更新时间：{{ aboutPage?.updatedAt ?? "尚未保存" }}</p>
            <article v-if="aboutPage?.html" class="preview" v-html="aboutPage.html" />
            <p v-else class="muted-line">前台会显示空状态，直到这里保存内容。</p>
          </div>
        </section>

        <section
          v-if="activeModule === 'settings'"
          class="content-grid"
          :class="{ 'reference-target-section': highlightedReferenceTarget?.type === 'SiteSettings' }"
        >
          <el-form class="panel" label-position="top" @submit.prevent="saveSiteSettings">
            <div class="panel-title">
              <div>
                <h2>系统设置</h2>
                <span>基础信息、SEO 默认图、页脚和社交链接会直接影响前台展示。</span>
              </div>
            </div>
            <el-form-item label="站点名称">
              <el-input v-model="siteSettingsForm.siteName" maxlength="120" show-word-limit />
            </el-form-item>
            <el-form-item label="站点描述">
              <el-input v-model="siteSettingsForm.siteDescription" maxlength="300" show-word-limit type="textarea" :rows="3" />
            </el-form-item>
            <div class="form-row">
              <el-form-item label="Logo">
                <el-select v-model="siteSettingsForm.logoMediaId" clearable filterable placeholder="从媒体库选择">
                  <el-option v-for="media in mediaAssets" :key="media.id" :label="media.fileName" :value="media.id" />
                </el-select>
                <div v-if="selectedLogoMedia" class="selected-media-preview">
                  <img :alt="selectedLogoMedia.fileName" :src="selectedLogoMedia.thumbnailUrl" loading="lazy" />
                  <div>
                    <strong>{{ selectedLogoMedia.fileName }}</strong>
                    <span>{{ selectedLogoMedia.contentType }}</span>
                  </div>
                </div>
              </el-form-item>
              <el-form-item label="默认 OG 图">
                <el-select v-model="siteSettingsForm.defaultOgMediaId" clearable filterable placeholder="从媒体库选择">
                  <el-option v-for="media in mediaAssets" :key="media.id" :label="media.fileName" :value="media.id" />
                </el-select>
                <div v-if="selectedDefaultOgMedia" class="selected-media-preview selected-media-preview--wide">
                  <img :alt="selectedDefaultOgMedia.fileName" :src="selectedDefaultOgMedia.thumbnailUrl" loading="lazy" />
                  <div>
                    <strong>{{ selectedDefaultOgMedia.fileName }}</strong>
                    <span>{{ selectedDefaultOgMedia.contentType }}</span>
                  </div>
                </div>
              </el-form-item>
            </div>
            <el-form-item label="页脚文案">
              <el-input v-model="siteSettingsForm.footerText" maxlength="500" show-word-limit />
            </el-form-item>
            <el-form-item label="版权/备案">
              <el-input v-model="siteSettingsForm.copyrightText" maxlength="300" show-word-limit />
            </el-form-item>
            <el-button type="primary" native-type="submit">保存设置</el-button>
          </el-form>

          <div class="panel">
            <div class="panel-title">
              <div>
                <h2>社交链接</h2>
                <span>名称、图标类型、URL、排序；保存后前台页脚立即读取。</span>
              </div>
              <el-button @click="addSocialLink">添加</el-button>
            </div>
            <div v-for="(link, index) in siteSettingsForm.socialLinks" :key="index" class="settings-link-row">
              <el-input v-model="link.name" placeholder="名称" />
              <el-input v-model="link.iconType" placeholder="图标类型" />
              <el-input v-model="link.url" placeholder="https://..." />
              <el-input-number v-model="link.sortOrder" :min="0" />
              <el-button type="danger" @click="removeSocialLink(index)">删除</el-button>
            </div>
            <p v-if="siteSettingsForm.socialLinks.length === 0" class="muted-line">暂无社交链接。</p>
            <div v-if="siteSettings" class="settings-preview">
              <strong>{{ siteSettings.siteName }}</strong>
              <span>{{ siteSettings.siteDescription }}</span>
              <span>更新于 {{ siteSettings.updatedAt }}</span>
            </div>
          </div>
        </section>

        <section v-if="activeModule === 'email'" class="content-grid">
          <el-form class="panel" label-position="top" @submit.prevent="saveEmailTemplate">
            <div class="panel-title">
              <div>
                <h2>{{ selectedEmailTemplate?.name ?? "邮件模板" }}</h2>
                <span>HTML 与纯文本 fallback 会同时保存；评论通知邮件会尊重读者订阅偏好。</span>
              </div>
            </div>
            <el-form-item label="模板类型">
              <el-select v-model="emailTemplateForm.key" @change="selectEmailTemplate">
                <el-option
                  v-for="template in emailTemplates"
                  :key="template.key"
                  :label="template.name"
                  :value="template.key"
                />
              </el-select>
            </el-form-item>
            <el-form-item label="主题">
              <el-input v-model="emailTemplateForm.subject" maxlength="200" show-word-limit />
            </el-form-item>
            <el-form-item label="HTML 模板">
              <el-input v-model="emailTemplateForm.htmlBody" :rows="12" type="textarea" />
            </el-form-item>
            <el-form-item label="纯文本 fallback">
              <el-input v-model="emailTemplateForm.textBody" :rows="8" type="textarea" />
            </el-form-item>
            <el-button type="primary" native-type="submit">保存模板</el-button>
          </el-form>

          <div class="panel">
            <div class="panel-title">
              <div>
                <h2>变量</h2>
                <span>选择左侧模板查看可用变量；保存后新邮件立即使用当前模板。</span>
              </div>
            </div>
            <el-table :data="emailTemplates" border @row-click="(row: EmailTemplate) => selectEmailTemplate(row.key)">
              <el-table-column prop="name" label="模板" min-width="160" />
              <el-table-column prop="key" label="Key" min-width="180" />
              <el-table-column prop="updatedAt" label="更新时间" min-width="190" />
            </el-table>
            <div class="template-tokens">
              <el-tag v-for="token in emailTemplateTokens" :key="token">{{ token }}</el-tag>
            </div>
          </div>
        </section>

        <section v-if="activeModule === 'operations'" class="content-grid">
          <el-form class="panel" label-position="top" @submit.prevent="verifyOperationAccess">
            <div class="panel-title">
              <div>
                <h2>运维二次验证</h2>
                <span>访问后台任务状态前需要邮箱验证码，令牌短期保存在当前页面内存中。</span>
              </div>
            </div>
            <div class="form-row">
              <el-form-item label="验证码">
                <el-input v-model="operationCode" maxlength="6" placeholder="6 位验证码" />
              </el-form-item>
              <el-form-item label="过期时间">
                <el-input :model-value="operationCodeExpiresAt ?? '-'" disabled />
              </el-form-item>
            </div>
            <div class="header-actions">
              <el-button @click="requestOperationCode">发送验证码</el-button>
              <el-button type="primary" native-type="submit">验证并进入</el-button>
            </div>
          </el-form>

          <div class="panel">
            <div class="panel-title">
              <div>
                <h2>后台任务</h2>
                <span>当前先展示 Hangfire 接入状态和已登记的关键任务。</span>
            </div>
            <el-button :disabled="!operationAccessToken" @click="loadOperationsSummary">刷新</el-button>
          </div>
            <div v-if="operationsSummary" class="overview-stats stats-grid compact-stats">
              <div v-for="stat in operationsStats" :key="stat.label" class="stat-card">
                <span>{{ stat.label }}</span>
                <strong>{{ stat.value }}</strong>
              </div>
            </div>
            <el-descriptions v-if="operationsSummary" :column="1" border>
              <el-descriptions-item label="二次验证">{{ operationsSummary.verified ? "已通过" : "未通过" }}</el-descriptions-item>
              <el-descriptions-item label="Hangfire">{{ operationsSummary.hangfireConfigured ? "已配置" : "未配置" }}</el-descriptions-item>
              <el-descriptions-item label="Recurring Jobs">
                <el-tag v-for="job in operationsSummary.recurringJobs" :key="job" class="tag-chip">{{ job }}</el-tag>
              </el-descriptions-item>
              <el-descriptions-item label="Failed">{{ operationsSummary.failedCount }}</el-descriptions-item>
              <el-descriptions-item label="Enqueued">{{ operationsSummary.enqueuedCount }}</el-descriptions-item>
              <el-descriptions-item label="Processing">{{ operationsSummary.processingCount }}</el-descriptions-item>
              <el-descriptions-item label="Succeeded">{{ operationsSummary.succeededCount }}</el-descriptions-item>
              <el-descriptions-item label="Email Failed">{{ operationsSummary.emailFailedCount }}</el-descriptions-item>
              <el-descriptions-item label="Email Pending">{{ operationsSummary.emailPendingCount }}</el-descriptions-item>
              <el-descriptions-item label="Email Sending">{{ operationsSummary.emailSendingCount }}</el-descriptions-item>
            </el-descriptions>
            <p v-else class="muted-line">完成二次验证后加载后台任务摘要。</p>
          </div>
        </section>

        <section v-if="activeModule === 'operations'" class="panel">
          <div class="panel-title">
            <div>
              <h2>Failed Jobs</h2>
              <span>失败任务可在这里查看错误摘要并重新入队。</span>
            </div>
            <el-button :disabled="!operationAccessToken" :loading="failedJobsLoading" @click="reloadFailedJobs">
              刷新失败任务
            </el-button>
          </div>
          <el-table :data="failedJobs" border>
            <el-table-column prop="id" label="Job ID" width="130" />
            <el-table-column prop="name" label="任务" min-width="220" show-overflow-tooltip />
            <el-table-column prop="reason" label="原因" min-width="180" show-overflow-tooltip />
            <el-table-column prop="exceptionMessage" label="错误" min-width="240" show-overflow-tooltip />
            <el-table-column prop="failedAt" label="失败时间" min-width="190" />
            <el-table-column label="操作" width="110">
              <template #default="{ row }">
                <el-button size="small" type="primary" @click="retryFailedJob(row)">重试</el-button>
              </template>
            </el-table-column>
          </el-table>
          <div v-if="failedJobsHasMore" class="load-more-row">
            <el-button :loading="failedJobsLoading" @click="loadMoreFailedJobs">
              加载更多失败任务
            </el-button>
          </div>
          <p v-if="operationAccessToken && failedJobs.length === 0" class="muted-line">当前没有失败任务。</p>
        </section>

        <section v-if="activeModule === 'operations'" class="panel">
          <div class="panel-title">
            <div>
              <h2>邮件任务</h2>
              <span>通知邮件的发送状态、失败原因和手动重试入口。</span>
            </div>
            <div class="header-actions">
              <el-select
                v-model="emailDeliveryStatusFilter"
                :disabled="!operationAccessToken"
                placeholder="状态"
                style="width: 150px"
                @change="reloadEmailDeliveryTasks"
              >
                <el-option label="全部" value="" />
                <el-option label="待发送" value="Pending" />
                <el-option label="发送中" value="Sending" />
                <el-option label="已成功" value="Succeeded" />
                <el-option label="已失败" value="Failed" />
                <el-option label="已跳过" value="Skipped" />
              </el-select>
              <el-button :disabled="!operationAccessToken" :loading="emailDeliveryTasksLoading" @click="reloadEmailDeliveryTasks">
                刷新邮件任务
              </el-button>
              <el-button
                :disabled="!operationAccessToken"
                :loading="emailDeliveryCleanupLoading"
                type="warning"
                @click="cleanupExpiredEmailDeliveryTasks"
              >
                清理过期任务
              </el-button>
            </div>
          </div>
          <div class="filter-row">
            <el-input
              v-model="emailDeliveryFilters.keyword"
              clearable
              placeholder="收件人 / 标题 / 错误"
              @keyup.enter="reloadEmailDeliveryTasks"
              @clear="reloadEmailDeliveryTasks"
            />
            <el-select v-model="emailDeliveryFilters.templateKey" clearable placeholder="模板" @change="reloadEmailDeliveryTasks">
              <el-option label="评论审核通过" value="comment_approved" />
              <el-option label="评论被回复" value="comment_replied" />
              <el-option label="定时发布成功" value="scheduled_post_published" />
            </el-select>
            <el-select v-model="emailDeliveryFilters.notificationType" clearable placeholder="通知类型" @change="reloadEmailDeliveryTasks">
              <el-option label="CommentApproved" value="CommentApproved" />
              <el-option label="CommentReplied" value="CommentReplied" />
              <el-option label="ScheduledPostPublished" value="ScheduledPostPublished" />
            </el-select>
            <el-date-picker
              v-model="emailDeliveryFilters.createdRange"
              type="datetimerange"
              value-format="YYYY-MM-DDTHH:mm:ssZ"
              start-placeholder="创建开始"
              end-placeholder="创建结束"
              @change="reloadEmailDeliveryTasks"
            />
            <el-button @click="resetEmailDeliveryFilters">重置</el-button>
          </div>
          <el-table :data="emailDeliveryTasks" border>
            <el-table-column prop="notificationTitle" label="通知" min-width="180" show-overflow-tooltip />
            <el-table-column prop="notificationType" label="类型" width="150" />
            <el-table-column prop="recipientEmail" label="收件人" min-width="220" show-overflow-tooltip />
            <el-table-column prop="templateKey" label="模板" width="180" show-overflow-tooltip />
            <el-table-column label="状态" width="110">
              <template #default="{ row }">
                <el-tag :type="emailDeliveryStatusType(row.status)">{{ row.status }}</el-tag>
              </template>
            </el-table-column>
            <el-table-column prop="attemptCount" label="尝试" width="80" />
            <el-table-column prop="lastError" label="最近错误" min-width="220" show-overflow-tooltip />
            <el-table-column prop="createdAt" label="创建时间" min-width="190" />
            <el-table-column prop="sentAt" label="完成时间" min-width="190" />
            <el-table-column label="操作" width="170">
              <template #default="{ row }">
                <el-button size="small" @click="showEmailDeliveryTaskDetail(row)">详情</el-button>
                <el-button
                  :disabled="row.status === 'Succeeded' || row.status === 'Skipped'"
                  size="small"
                  type="primary"
                  @click="retryEmailDeliveryTask(row)"
                >
                  重试
                </el-button>
              </template>
            </el-table-column>
          </el-table>
          <div v-if="emailDeliveryTasksHasMore" class="load-more-row">
            <el-button :loading="emailDeliveryTasksLoading" @click="loadMoreEmailDeliveryTasks">
              加载更多邮件任务
            </el-button>
          </div>
          <p v-if="operationAccessToken && emailDeliveryTasks.length === 0" class="muted-line">当前筛选条件下没有邮件任务。</p>
        </section>

        <el-drawer v-model="emailDeliveryDetailDrawerVisible" size="520px" title="邮件任务详情">
          <div v-loading="emailDeliveryDetailLoading">
            <template v-if="selectedEmailDeliveryTask">
              <el-descriptions :column="1" border>
                <el-descriptions-item label="状态">
                  <el-tag :type="emailDeliveryStatusType(selectedEmailDeliveryTask.status)">
                    {{ selectedEmailDeliveryTask.status }}
                  </el-tag>
                </el-descriptions-item>
                <el-descriptions-item label="收件人">{{ selectedEmailDeliveryTask.recipientEmail || "-" }}</el-descriptions-item>
                <el-descriptions-item label="模板">{{ selectedEmailDeliveryTask.templateKey }}</el-descriptions-item>
                <el-descriptions-item label="主题">{{ selectedEmailDeliveryTask.subject }}</el-descriptions-item>
                <el-descriptions-item label="尝试次数">{{ selectedEmailDeliveryTask.attemptCount }}</el-descriptions-item>
                <el-descriptions-item label="通知类型">{{ selectedEmailDeliveryTask.notificationType || "-" }}</el-descriptions-item>
                <el-descriptions-item label="通知标题">{{ selectedEmailDeliveryTask.notificationTitle || "-" }}</el-descriptions-item>
                <el-descriptions-item label="通知内容">{{ selectedEmailDeliveryTask.notificationMessage || "-" }}</el-descriptions-item>
                <el-descriptions-item label="目标">
                  <span>{{ selectedEmailDeliveryTask.targetType || "-" }}</span>
                  <span v-if="selectedEmailDeliveryTask.targetUrl"> · {{ selectedEmailDeliveryTask.targetUrl }}</span>
                </el-descriptions-item>
                <el-descriptions-item label="最近错误">
                  <pre class="error-block">{{ selectedEmailDeliveryTask.lastError || "-" }}</pre>
                </el-descriptions-item>
                <el-descriptions-item label="创建时间">{{ selectedEmailDeliveryTask.createdAt }}</el-descriptions-item>
                <el-descriptions-item label="更新时间">{{ selectedEmailDeliveryTask.updatedAt }}</el-descriptions-item>
                <el-descriptions-item label="发送时间">{{ selectedEmailDeliveryTask.sentAt || "-" }}</el-descriptions-item>
                <el-descriptions-item label="跳过时间">{{ selectedEmailDeliveryTask.skippedAt || "-" }}</el-descriptions-item>
              </el-descriptions>
              <div class="drawer-actions">
                <el-button
                  :disabled="selectedEmailDeliveryTask.status === 'Succeeded' || selectedEmailDeliveryTask.status === 'Skipped'"
                  type="primary"
                  @click="retryEmailDeliveryTask(selectedEmailDeliveryTask)"
                >
                  重新入队
                </el-button>
              </div>
            </template>
          </div>
        </el-drawer>

        <section v-if="activeModule === 'audit'" class="panel">
          <div class="panel-title">
            <div>
              <h2>审计记录</h2>
              <span>查看后台关键操作摘要，不保存完整内容差异。</span>
            </div>
            <el-button :loading="auditLogsLoading" @click="reloadAuditLogs">刷新</el-button>
          </div>
          <div class="filter-row">
            <el-input
              v-model="auditLogFilters.keyword"
              clearable
              placeholder="操作者 / 动作 / 对象 / 摘要"
              @keyup.enter="reloadAuditLogs"
              @clear="reloadAuditLogs"
            />
            <el-select v-model="auditLogFilters.actionType" clearable placeholder="操作类型" @change="reloadAuditLogs">
              <el-option label="管理员登录成功" value="AdminLoginSucceeded" />
              <el-option label="管理员登录失败" value="AdminLoginFailed" />
              <el-option label="二次验证码请求" value="AdminOperationCodeRequested" />
              <el-option label="二次验证通过" value="AdminOperationAccessGranted" />
              <el-option label="用户封禁" value="UserBanned" />
              <el-option label="用户解封" value="UserUnbanned" />
              <el-option label="后台任务重试" value="BackgroundJobRetried" />
              <el-option label="邮件任务重试" value="EmailDeliveryTaskRetried" />
              <el-option label="邮件任务清理" value="EmailDeliveryTasksCleaned" />
              <el-option label="文章发布" value="PostPublished" />
              <el-option label="文章设草稿" value="PostDrafted" />
              <el-option label="文章定时发布" value="PostScheduled" />
              <el-option label="文章删除" value="PostDeleted" />
              <el-option label="文章恢复" value="PostRestored" />
              <el-option label="文章彻底删除" value="PostPermanentlyDeleted" />
              <el-option label="系统设置保存" value="SiteSettingsUpdated" />
              <el-option label="评论通过" value="CommentApproved" />
              <el-option label="评论拒绝" value="CommentRejected" />
              <el-option label="评论删除" value="CommentDeleted" />
              <el-option label="评论恢复" value="CommentRestored" />
            </el-select>
            <el-select v-model="auditLogFilters.objectType" clearable placeholder="对象类型" @change="reloadAuditLogs">
              <el-option label="管理员认证" value="AdminAuth" />
              <el-option label="评论" value="Comment" />
              <el-option label="文章" value="Post" />
              <el-option label="专栏" value="Column" />
              <el-option label="动态" value="Moment" />
              <el-option label="用户" value="User" />
              <el-option label="媒体" value="Media" />
              <el-option label="系统设置" value="SiteSettings" />
              <el-option label="后台任务" value="BackgroundJob" />
              <el-option label="邮件任务" value="EmailDeliveryTask" />
            </el-select>
            <el-date-picker
              v-model="auditLogFilters.createdRange"
              type="datetimerange"
              value-format="YYYY-MM-DDTHH:mm:ssZ"
              start-placeholder="开始时间"
              end-placeholder="结束时间"
              @change="reloadAuditLogs"
            />
            <el-button @click="resetAuditLogFilters">重置</el-button>
          </div>
          <el-table :data="auditLogs" border>
            <el-table-column prop="createdAt" label="时间" min-width="190" />
            <el-table-column prop="actorName" label="操作者" width="140" show-overflow-tooltip />
            <el-table-column prop="actionType" label="操作类型" width="170" />
            <el-table-column prop="objectType" label="对象类型" width="110" />
            <el-table-column prop="objectTitle" label="对象" min-width="180" show-overflow-tooltip />
            <el-table-column prop="summary" label="摘要" min-width="260" show-overflow-tooltip />
          </el-table>
          <div v-if="auditLogsHasMore" class="load-more-row">
            <el-button :loading="auditLogsLoading" @click="loadMoreAuditLogs">加载更多审计记录</el-button>
          </div>
          <p v-if="auditLogs.length === 0" class="muted-line">当前筛选条件下没有审计记录。</p>
        </section>

        <section v-if="activeModule === 'cleanup'" class="content-grid">
          <el-form class="panel" label-position="top" @submit.prevent="previewCleanup">
            <div class="panel-title">
              <div>
                <h2>测试数据清理</h2>
                <span>按关键词预览文章、专栏、动态，确认后移入回收站。</span>
              </div>
            </div>
            <el-form-item label="关键词">
              <el-input v-model="cleanupKeyword" maxlength="40" placeholder="例如 smoke、test、示例" />
            </el-form-item>
            <div class="header-actions">
              <el-button :loading="cleanupLoading" type="primary" native-type="submit">预览命中</el-button>
              <el-button :disabled="!cleanupPreview?.total" :loading="cleanupLoading" type="danger" @click="runCleanup">
                移入回收站
              </el-button>
            </div>
            <p class="muted-line">只处理文章、专栏、动态；分类、标签和媒体暂不自动清理。</p>
          </el-form>

          <div class="panel">
            <div class="panel-title">
              <div>
                <h2>命中内容</h2>
                <span>{{ cleanupPreview ? `${cleanupPreview.total} 条` : "先输入关键词预览" }}</span>
              </div>
            </div>
            <el-table :data="cleanupPreview?.items ?? []" border>
              <el-table-column label="类型" width="100">
                <template #default="{ row }">{{ cleanupTypeLabel(row.type) }}</template>
              </el-table-column>
              <el-table-column prop="title" label="标题" min-width="160" show-overflow-tooltip />
              <el-table-column prop="summary" label="摘要/Slug" min-width="220" show-overflow-tooltip />
              <el-table-column prop="updatedAt" label="更新时间" min-width="180" />
            </el-table>
            <el-empty v-if="cleanupPreview && cleanupPreview.total === 0" description="没有命中内容" />
          </div>
        </section>

        <section v-if="activeModule === 'media'" class="panel">
          <h2>上传图片</h2>
          <div class="upload-row">
            <input accept="image/jpeg,image/png,image/webp,image/gif" multiple type="file" @change="chooseFile" />
            <input ref="replaceMediaInput" accept="image/jpeg,image/png,image/webp,image/gif" class="sr-only-input" type="file" @change="replaceMediaFile" />
            <el-button type="primary" @click="uploadMedia">上传并插入文章</el-button>
            <el-button @click="batchUploadMedia">批量上传到媒体库</el-button>
            <el-button :disabled="selectedMediaCount === 0" type="danger" @click="batchDeleteMedia">批量删除</el-button>
            <span class="muted-line">已选择 {{ selectedFiles.length }} 张</span>
            <span class="muted-line">已选择 {{ selectedMediaCount }} 张未引用图片</span>
          </div>
          <div class="filter-bar">
            <el-input v-model="mediaFilters.keyword" clearable placeholder="文件名/路径" />
            <el-select v-model="mediaFilters.contentType" clearable placeholder="格式">
              <el-option label="JPEG" value="image/jpeg" />
              <el-option label="PNG" value="image/png" />
              <el-option label="WebP" value="image/webp" />
              <el-option label="GIF" value="image/gif" />
            </el-select>
            <el-select v-model="mediaFilters.referenceState" clearable placeholder="引用状态">
              <el-option label="已引用" value="Referenced" />
              <el-option label="未引用" value="Unreferenced" />
            </el-select>
            <el-date-picker v-model="mediaFilters.uploadedFrom" placeholder="开始时间" type="datetime" value-format="YYYY-MM-DDTHH:mm:ss.SSS[Z]" />
            <el-date-picker v-model="mediaFilters.uploadedTo" placeholder="结束时间" type="datetime" value-format="YYYY-MM-DDTHH:mm:ss.SSS[Z]" />
            <el-button type="primary" @click="loadAll">筛选</el-button>
            <el-button @click="resetMediaFilters">重置</el-button>
          </div>
          <el-table :data="mediaAssets" border @selection-change="handleMediaSelection">
            <el-table-column :selectable="canSelectMedia" type="selection" width="48" />
            <el-table-column label="预览" width="96">
              <template #default="{ row }">
                <img :alt="row.fileName" :src="row.thumbnailUrl" class="media-thumb" loading="lazy" />
              </template>
            </el-table-column>
            <el-table-column label="引用" width="120">
              <template #default="{ row }">
                <div class="reference-cell">
                  <el-tag :type="row.isReferenced ? 'warning' : 'success'">{{ row.isReferenced ? `已引用 ${row.referenceCount ?? 0}` : "未引用" }}</el-tag>
                  <el-button v-if="row.isReferenced" link size="small" type="primary" @click="showMediaReferences(row)">
                    查看
                  </el-button>
                </div>
              </template>
            </el-table-column>
            <el-table-column prop="fileName" label="文件名" min-width="180" />
            <el-table-column prop="contentType" label="格式" width="140" />
            <el-table-column label="大小" width="120">
              <template #default="{ row }">{{ (row.sizeBytes / 1024).toFixed(1) }} KB</template>
            </el-table-column>
            <el-table-column prop="objectKey" label="对象路径" min-width="260" />
            <el-table-column label="操作" width="180">
              <template #default="{ row }">
                <el-button size="small" @click="startReplaceMedia(row)">替换</el-button>
                <el-tooltip v-if="row.isReferenced" content="已被内容引用，不能删除。先查看引用并解除绑定。" placement="top">
                  <el-button disabled size="small" type="danger">删除</el-button>
                </el-tooltip>
                <el-button v-else size="small" type="danger" @click="deleteMediaWithReferenceGuide(row)">删除</el-button>
              </template>
            </el-table-column>
          </el-table>
        </section>

        <el-drawer v-model="mediaReferenceDrawerVisible" :title="`引用来源：${mediaReferenceTitle}`" size="560px">
          <div class="media-reference-toolbar">
            <span>共 {{ mediaReferences.length }} 处引用，当前显示 {{ filteredMediaReferences.length }} 处</span>
            <el-select v-model="mediaReferenceLocationFilter" clearable placeholder="按位置筛选">
              <el-option v-for="option in mediaReferenceLocationOptions" :key="option.value" :label="option.label" :value="option.value" />
            </el-select>
          </div>
          <el-table v-loading="mediaReferenceLoading" :data="filteredMediaReferences" border>
            <el-table-column label="类型" width="110">
              <template #default="{ row }">{{ mediaReferenceTypeLabel(row.type) }}</template>
            </el-table-column>
            <el-table-column label="位置" width="110">
              <template #default="{ row }">{{ mediaReferenceLocationLabel(row.location) }}</template>
            </el-table-column>
            <el-table-column prop="title" label="标题/位置" min-width="160" show-overflow-tooltip />
            <el-table-column prop="summary" label="说明" min-width="180" show-overflow-tooltip />
            <el-table-column label="操作" width="90">
              <template #default="{ row }">
                <el-button link type="primary" @click="openMediaReference(row)">定位</el-button>
              </template>
            </el-table-column>
          </el-table>
          <el-empty v-if="!mediaReferenceLoading && filteredMediaReferences.length === 0" description="暂无引用" />
        </el-drawer>

        <section v-if="activeModule === 'recycle'" class="panel">
          <div class="panel-title">
            <h2>回收站</h2>
            <el-segmented
              v-model="recycleType"
              :options="[
                { label: '全部', value: 'All' },
                { label: '文章', value: 'Post' },
                { label: '分类', value: 'Category' },
                { label: '标签', value: 'Tag' },
                { label: '媒体', value: 'Media' },
                { label: '专栏', value: 'Column' },
                { label: '动态', value: 'Moment' }
              ]"
              @change="loadAll"
            />
            <div class="header-actions">
              <el-button
                :disabled="recycleType !== 'Media' || selectedRecycleCount === 0"
                type="primary"
                @click="batchRestoreRecycleMedia"
              >
                批量恢复
              </el-button>
              <el-button
                :disabled="recycleType !== 'Media' || selectedRecycleCount === 0 || selectedRecycleHasReferencedMedia"
                type="danger"
                @click="batchPermanentlyDeleteRecycleMedia"
              >
                批量彻底删除
              </el-button>
            </div>
          </div>
          <el-table :data="recycleItems" border @selection-change="handleRecycleSelection">
            <el-table-column :selectable="canSelectRecycleItem" type="selection" width="48" />
            <el-table-column label="类型" width="110">
              <template #default="{ row }">{{ recycleTypeLabel(row.type) }}</template>
            </el-table-column>
            <el-table-column prop="title" label="标题/名称" min-width="180" />
            <el-table-column prop="summary" label="摘要" min-width="220" show-overflow-tooltip />
            <el-table-column v-if="recycleType === 'Media'" label="引用" width="130">
              <template #default="{ row }">
                <div v-if="row.type === 'Media'" class="reference-cell">
                  <el-tag :type="row.isReferenced ? 'warning' : 'success'">{{ row.isReferenced ? `已引用 ${row.referenceCount ?? 0}` : "未引用" }}</el-tag>
                  <el-button v-if="row.isReferenced" link size="small" type="primary" @click="showRecycleMediaReferences(row)">
                    查看
                  </el-button>
                </div>
              </template>
            </el-table-column>
            <el-table-column prop="deletedAt" label="删除时间" min-width="190" />
            <el-table-column label="操作" width="220">
              <template #default="{ row }">
                <el-button size="small" type="primary" @click="restoreRecycleItem(row)">恢复</el-button>
                <el-tooltip v-if="row.type === 'Media' && row.isReferenced" content="仍被内容引用，不能彻底删除。先查看引用并解除绑定。" placement="top">
                  <el-button disabled size="small" type="danger">彻底删除</el-button>
                </el-tooltip>
                <el-button v-else size="small" type="danger" @click="permanentlyDeleteRecycleItem(row)">彻底删除</el-button>
              </template>
            </el-table-column>
          </el-table>
        </section>
      </el-main>
    </el-container>
  </el-container>
</template>
