<script setup lang="ts">
import type { ListResponse, MediaReference, MyComment, MyFavorite, NotificationPreferences, ReaderMe } from "~/types/public";
import { getMyCommentDisplay } from "~/utils/account-comments";
import { formatDate, mediaUrl } from "~/utils/public-content";

const router = useRouter();
const { isLoggedIn, authHeaders, refreshSession, logout, user: readerUser } = useReaderAuth();
const {
  notifications,
  unreadCount,
  isLoadingNotifications,
  hasMoreNotifications,
  loadNotifications,
  loadMoreNotifications,
  markRead,
  markAllRead,
  deleteNotification,
  deleteReadNotifications
} = useReaderNotifications();

const me = ref<ReaderMe | null>(null);
const comments = ref<MyComment[]>([]);
const favorites = ref<MyFavorite[]>([]);
const loading = ref(true);
const saving = ref(false);
const savingProfile = ref(false);
const deletingAccount = ref(false);
const uploadingAvatar = ref(false);
const savingCommentId = ref("");
const deletingCommentId = ref("");
const editingCommentId = ref("");
const editingCommentMarkdown = ref("");
const error = ref("");
const preferences = reactive({
  commentApprovedEmail: true,
  commentRepliedEmail: true,
  scheduledPostPublishedEmail: true
});
const profileForm = reactive({
  nickname: ""
});

const hasReadNotifications = computed(() => notifications.value.some((item) => item.isRead));
const avatarUrl = computed(() => mediaUrl(me.value?.profile.avatar));

async function loadAccount() {
  loading.value = true;
  error.value = "";

  try {
    await refreshSession();
    if (!isLoggedIn.value) {
      await router.push(`/login?redirect=${encodeURIComponent("/account")}`);
      return;
    }

    const [mePayload, commentPayload, favoritePayload] = await Promise.all([
      $fetch<ReaderMe>("/api/v1/me", { headers: authHeaders() }),
      $fetch<ListResponse<MyComment>>("/api/v1/me/comments", { headers: authHeaders() }),
      $fetch<ListResponse<MyFavorite>>("/api/v1/me/favorites", { headers: authHeaders() }),
      loadNotifications()
    ]);

    me.value = mePayload;
    profileForm.nickname = mePayload.profile.nickname;
    comments.value = commentPayload.items ?? [];
    favorites.value = favoritePayload.items ?? [];
    Object.assign(preferences, {
      commentApprovedEmail: mePayload.notificationPreferences.commentApprovedEmail,
      commentRepliedEmail: mePayload.notificationPreferences.commentRepliedEmail,
      scheduledPostPublishedEmail: mePayload.notificationPreferences.scheduledPostPublishedEmail
    });
  } catch (err) {
    error.value = err instanceof Error ? err.message : "账号信息加载失败";
  } finally {
    loading.value = false;
  }
}

async function saveProfile() {
  if (!me.value || !profileForm.nickname.trim()) {
    return;
  }

  savingProfile.value = true;
  error.value = "";

  try {
    const updated = await $fetch<ReaderMe["profile"]>("/api/v1/me/profile", {
      method: "PUT",
      headers: authHeaders(),
      body: {
        nickname: profileForm.nickname
      }
    });
    me.value.profile = updated;
    if (readerUser.value) {
      readerUser.value = {
        ...readerUser.value,
        nickname: updated.nickname,
        status: updated.status,
        role: updated.role
      };
    }
    profileForm.nickname = updated.nickname;
  } catch (err) {
    error.value = err instanceof Error ? err.message : "昵称保存失败";
  } finally {
    savingProfile.value = false;
  }
}

async function savePreferences() {
  saving.value = true;
  error.value = "";

  try {
    const updated = await $fetch<NotificationPreferences>("/api/v1/me/notification-preferences", {
      method: "PUT",
      headers: authHeaders(),
      body: preferences
    });
    if (me.value) {
      me.value.notificationPreferences = updated;
    }
  } catch (err) {
    error.value = err instanceof Error ? err.message : "通知偏好保存失败";
  } finally {
    saving.value = false;
  }
}

async function deleteAccount() {
  if (!window.confirm("确认注销账号？注销后邮箱会释放，通知和收藏会删除，历史评论将显示为已注销用户。")) {
    return;
  }

  deletingAccount.value = true;
  error.value = "";

  try {
    await $fetch("/api/v1/me/account", {
      method: "DELETE",
      headers: authHeaders(),
      body: {
        confirm: "DELETE"
      }
    });
    await logout();
    me.value = null;
    comments.value = [];
    favorites.value = [];
    await router.push("/");
  } catch (err) {
    error.value = err instanceof Error ? err.message : "账号注销失败";
  } finally {
    deletingAccount.value = false;
  }
}

async function uploadAvatar(event: Event) {
  const input = event.target as HTMLInputElement;
  const file = input.files?.[0];
  if (!file || !me.value) {
    return;
  }

  uploadingAvatar.value = true;
  error.value = "";
  try {
    const form = new FormData();
    form.append("file", file);
    const avatar = await $fetch<MediaReference>("/api/v1/me/avatar", {
      method: "POST",
      headers: authHeaders(),
      body: form
    });
    me.value.profile.avatar = avatar;
  } catch (err) {
    error.value = err instanceof Error ? err.message : "头像上传失败";
  } finally {
    uploadingAvatar.value = false;
    input.value = "";
  }
}

function startEditComment(comment: MyComment) {
  editingCommentId.value = comment.id;
  editingCommentMarkdown.value = comment.pendingMarkdown || comment.markdown;
}

function cancelEditComment() {
  editingCommentId.value = "";
  editingCommentMarkdown.value = "";
}

async function submitCommentEdit(comment: MyComment) {
  if (!editingCommentMarkdown.value.trim()) {
    return;
  }

  savingCommentId.value = comment.id;
  error.value = "";

  try {
    const updated = await $fetch<MyComment>(`/api/v1/me/comments/${comment.id}`, {
      method: "PUT",
      headers: authHeaders(),
      body: {
        markdown: editingCommentMarkdown.value
      }
    });
    const index = comments.value.findIndex((item) => item.id === comment.id);
    if (index >= 0) {
      comments.value[index] = updated;
    }
    cancelEditComment();
  } catch (err) {
    error.value = err instanceof Error ? err.message : "评论保存失败";
  } finally {
    savingCommentId.value = "";
  }
}

async function deleteMyComment(comment: MyComment) {
  if (!window.confirm("确认删除这条评论？如果它有回复，回复也会一起隐藏。")) {
    return;
  }

  deletingCommentId.value = comment.id;
  error.value = "";

  try {
    await $fetch<{ deleted: number }>(`/api/v1/me/comments/${comment.id}`, {
      method: "DELETE",
      headers: authHeaders()
    });
    const index = comments.value.findIndex((item) => item.id === comment.id);
    if (index >= 0) {
      comments.value[index] = {
        ...comments.value[index],
        isDeleted: true,
        deleteSource: "User",
        html: "",
        markdown: "",
        pendingHtml: "",
        pendingMarkdown: "",
        pendingStatus: null
      };
    }
    cancelEditComment();
  } catch (err) {
    error.value = err instanceof Error ? err.message : "评论删除失败";
  } finally {
    deletingCommentId.value = "";
  }
}

async function openNotification(id: string, url: string) {
  await markRead(id).catch(() => undefined);
  window.location.href = url;
}

async function markAllNotificationsRead() {
  error.value = "";
  await markAllRead().catch((err) => {
    error.value = err instanceof Error ? err.message : "全部标为已读失败";
  });
}

async function deleteReadNotificationItems() {
  error.value = "";
  await deleteReadNotifications().catch((err) => {
    error.value = err instanceof Error ? err.message : "清理已读通知失败";
  });
}

async function loadMoreNotificationItems() {
  error.value = "";
  await loadMoreNotifications().catch((err) => {
    error.value = err instanceof Error ? err.message : "加载更多通知失败";
  });
}

onMounted(() => {
  void loadAccount();
});
</script>

<template>
  <main class="mx-auto grid max-w-5xl gap-6 px-5 py-10">
    <section class="page-title">
      <p>Account</p>
      <h1>我的账号</h1>
      <span>查看资料、评论状态、收藏文章和通知订阅。</span>
    </section>

    <div v-if="loading" class="surface p-5 text-zane-muted">加载中...</div>
    <div v-else-if="error" class="rounded-md border border-red-200 bg-red-50 p-4 text-sm text-red-700">{{ error }}</div>

    <template v-else-if="me">
      <section class="grid gap-4 md:grid-cols-4">
        <article class="surface p-5">
          <span class="text-sm text-zane-muted">昵称</span>
          <div class="mb-3 flex items-center gap-3">
            <img
              v-if="avatarUrl"
              :src="avatarUrl"
              :alt="me.profile.nickname"
              class="h-14 w-14 rounded-full border border-zane-line object-cover"
            >
            <div v-else class="flex h-14 w-14 items-center justify-center rounded-full border border-zane-line bg-zane-bg text-lg font-semibold">
              {{ me.profile.nickname.slice(0, 1).toUpperCase() }}
            </div>
            <strong class="min-w-0 truncate text-xl">{{ me.profile.nickname }}</strong>
          </div>
          <p class="mt-2 truncate text-sm text-zane-muted">{{ me.profile.email }}</p>
          <form class="mt-4 grid gap-2" @submit.prevent="saveProfile">
            <label class="grid gap-1 text-sm">
              <span class="text-zane-muted">昵称</span>
              <input
                v-model="profileForm.nickname"
                class="rounded-md border border-zane-line bg-white px-3 py-2 text-sm outline-none focus:border-slate-400 dark:bg-slate-950"
                maxlength="20"
                minlength="2"
                pattern="[\p{L}\p{N}_]{2,20}"
                required
                type="text"
              >
            </label>
            <button
              class="rounded-md bg-zane-text px-3 py-2 text-sm font-medium text-white disabled:opacity-60"
              :disabled="savingProfile || profileForm.nickname.trim() === me.profile.nickname"
              type="submit"
            >
              {{ savingProfile ? "保存中..." : "保存昵称" }}
            </button>
          </form>
          <label class="mt-4 inline-flex cursor-pointer rounded-md border border-zane-line px-3 py-2 text-sm text-zane-muted hover:text-zane-text">
            <input accept="image/jpeg,image/png,image/webp,image/gif" class="sr-only" type="file" :disabled="uploadingAvatar" @change="uploadAvatar">
            {{ uploadingAvatar ? "上传中..." : "更换头像" }}
          </label>
        </article>
        <article class="surface p-5">
          <span class="text-sm text-zane-muted">我的评论</span>
          <strong class="mt-2 block text-xl">{{ me.stats.commentCount }}</strong>
          <p class="mt-2 text-sm text-zane-muted">包含待审核与已通过评论。</p>
        </article>
        <article class="surface p-5">
          <span class="text-sm text-zane-muted">我的收藏</span>
          <strong class="mt-2 block text-xl">{{ me.stats.favoriteCount }}</strong>
          <p class="mt-2 text-sm text-zane-muted">首版只做文章收藏。</p>
        </article>
        <article class="surface p-5">
          <span class="text-sm text-zane-muted">未读通知</span>
          <strong class="mt-2 block text-xl">{{ unreadCount }}</strong>
          <p class="mt-2 text-sm text-zane-muted">评论审核和回复会在这里提醒。</p>
        </article>
      </section>

      <section class="grid gap-6 lg:grid-cols-[1.2fr_0.8fr]">
        <div class="grid gap-6">
          <section id="notifications" class="surface p-5">
            <div class="mb-4 flex flex-wrap items-center justify-between gap-3">
              <h2 class="text-lg font-semibold">我的通知</h2>
              <div class="flex flex-wrap items-center justify-end gap-2">
                <button
                  class="rounded-md border border-zane-line px-3 py-2 text-sm text-zane-muted hover:text-zane-text disabled:opacity-50"
                  :disabled="unreadCount === 0"
                  type="button"
                  @click="markAllNotificationsRead"
                >
                  全部已读
                </button>
                <button
                  class="rounded-md border border-zane-line px-3 py-2 text-sm text-zane-muted hover:text-zane-text disabled:opacity-50"
                  :disabled="!hasReadNotifications"
                  type="button"
                  @click="deleteReadNotificationItems"
                >
                  清理已读
                </button>
                <span class="text-sm text-zane-muted">{{ notifications.length }} 条</span>
              </div>
            </div>

            <div v-if="isLoadingNotifications" class="py-6 text-sm text-zane-muted">正在加载通知...</div>
            <div v-else class="divide-y divide-zane-line">
              <article v-for="notification in notifications" :key="notification.id" class="grid gap-2 py-4">
                <div class="flex flex-wrap items-center justify-between gap-3">
                  <div class="min-w-0">
                    <div class="flex items-center gap-2">
                      <strong>{{ notification.title }}</strong>
                      <span v-if="!notification.isRead" class="rounded border border-zane-line px-2 py-0.5 text-xs text-zane-muted">未读</span>
                    </div>
                    <p class="mt-1 text-sm leading-6 text-zane-muted">{{ notification.message }}</p>
                    <span class="mt-1 block text-xs text-zane-muted">{{ formatDate(notification.createdAt) }}</span>
                  </div>
                  <div class="flex shrink-0 gap-2">
                    <button class="rounded-md border border-zane-line px-3 py-2 text-sm text-zane-muted hover:text-zane-text" type="button" @click="openNotification(notification.id, notification.targetUrl)">
                      查看
                    </button>
                    <button v-if="!notification.isRead" class="rounded-md border border-zane-line px-3 py-2 text-sm text-zane-muted hover:text-zane-text" type="button" @click="markRead(notification.id)">
                      已读
                    </button>
                    <button class="rounded-md border border-zane-line px-3 py-2 text-sm text-zane-muted hover:text-zane-text" type="button" @click="deleteNotification(notification.id)">
                      删除
                    </button>
                  </div>
                </div>
              </article>
              <div v-if="hasMoreNotifications" class="py-4 text-center">
                <button
                  class="rounded-md border border-zane-line px-4 py-2 text-sm text-zane-muted hover:text-zane-text disabled:opacity-50"
                  :disabled="isLoadingNotifications"
                  type="button"
                  @click="loadMoreNotificationItems"
                >
                  {{ isLoadingNotifications ? "加载中..." : "加载更多通知" }}
                </button>
              </div>
              <p v-if="notifications.length === 0" class="py-6 text-sm text-zane-muted">还没有通知。</p>
            </div>
          </section>

          <section class="surface p-5">
            <div class="mb-4 flex items-center justify-between gap-3">
              <h2 class="text-lg font-semibold">我的评论</h2>
              <span class="text-sm text-zane-muted">{{ comments.length }} 条</span>
            </div>
            <div class="divide-y divide-zane-line">
              <article v-for="comment in comments" :key="comment.id" class="account-comment-card">
                <div class="flex flex-wrap items-center justify-between gap-3">
                  <div class="flex flex-wrap items-center gap-2">
                    <strong>{{ comment.postTitle }}</strong>
                    <span :class="['account-comment-status', `account-comment-status-${getMyCommentDisplay(comment).tone}`]">
                      {{ getMyCommentDisplay(comment).label }}
                    </span>
                  </div>
                  <div class="flex gap-2">
                    <button
                      v-if="getMyCommentDisplay(comment).canEdit && editingCommentId !== comment.id"
                      class="rounded-md border border-zane-line px-3 py-1.5 text-sm text-zane-muted hover:text-zane-text"
                      type="button"
                      @click="startEditComment(comment)"
                    >
                      修改
                    </button>
                    <button
                      v-if="!comment.isDeleted && editingCommentId !== comment.id"
                      class="rounded-md border border-red-200 px-3 py-1.5 text-sm text-red-600 hover:bg-red-50 disabled:opacity-60"
                      :disabled="deletingCommentId === comment.id"
                      type="button"
                      @click="deleteMyComment(comment)"
                    >
                      {{ deletingCommentId === comment.id ? "删除中..." : "删除" }}
                    </button>
                  </div>
                </div>
                <p v-if="getMyCommentDisplay(comment).note" class="text-sm text-zane-muted">{{ getMyCommentDisplay(comment).note }}</p>
                <form v-if="editingCommentId === comment.id" class="account-comment-edit" @submit.prevent="submitCommentEdit(comment)">
                  <textarea
                    v-model="editingCommentMarkdown"
                    class="min-h-28 rounded-md border border-zane-line bg-white p-3 text-sm outline-none focus:border-slate-400 dark:bg-slate-950"
                    maxlength="1000"
                    required
                  />
                  <div class="flex flex-wrap items-center justify-between gap-3">
                    <span class="text-xs text-zane-muted">{{ editingCommentMarkdown.length }}/1000</span>
                    <div class="flex gap-2">
                      <button class="rounded-md border border-zane-line px-3 py-2 text-sm text-zane-muted hover:text-zane-text" type="button" @click="cancelEditComment">
                        取消
                      </button>
                      <button class="rounded-md bg-zane-text px-3 py-2 text-sm font-medium text-white disabled:opacity-60" :disabled="savingCommentId === comment.id || !editingCommentMarkdown.trim()" type="submit">
                        {{ savingCommentId === comment.id ? "提交中..." : "重新提交审核" }}
                      </button>
                    </div>
                  </div>
                </form>
                <template v-else-if="getMyCommentDisplay(comment).showBody">
                  <div class="comment-body text-sm" v-html="comment.html" />
                  <div v-if="comment.pendingHtml" class="mt-3 rounded-md border border-amber-200 bg-amber-50 p-3">
                    <span class="text-xs font-medium text-amber-700">待审核修改</span>
                    <div class="comment-body mt-2 text-sm" v-html="comment.pendingHtml" />
                  </div>
                </template>
              </article>
              <p v-if="comments.length === 0" class="py-6 text-sm text-zane-muted">还没有评论。</p>
            </div>
          </section>
        </div>

        <aside class="grid gap-6">
          <form class="surface p-5" @submit.prevent="savePreferences">
            <h2 class="mb-4 text-lg font-semibold">通知偏好</h2>
            <label class="flex items-start gap-3 border-b border-zane-line py-3">
              <input v-model="preferences.commentApprovedEmail" class="mt-1" type="checkbox">
              <span>
                <strong class="block text-sm">评论审核通过</strong>
                <span class="text-sm text-zane-muted">必要验证码邮件不能退订，评论通知可退订。</span>
              </span>
            </label>
            <label class="flex items-start gap-3 border-b border-zane-line py-3">
              <input v-model="preferences.commentRepliedEmail" class="mt-1" type="checkbox">
              <span>
                <strong class="block text-sm">评论被回复</strong>
                <span class="text-sm text-zane-muted">有人回复你的文章评论时发送邮件。</span>
              </span>
            </label>
            <label class="flex items-start gap-3 py-3">
              <input v-model="preferences.scheduledPostPublishedEmail" class="mt-1" type="checkbox">
              <span>
                <strong class="block text-sm">定时发布成功</strong>
                <span class="text-sm text-zane-muted">关注内容发布类通知。</span>
              </span>
            </label>
            <button class="mt-4 rounded-md bg-zane-text px-4 py-2 text-sm font-medium text-white disabled:opacity-60" :disabled="saving" type="submit">
              {{ saving ? "保存中..." : "保存偏好" }}
            </button>
          </form>

          <section class="surface border-red-200 bg-red-50/60 p-5 text-red-900 dark:border-red-900/50 dark:bg-red-950/20 dark:text-red-100">
            <h2 class="mb-2 text-lg font-semibold">危险操作</h2>
            <p class="text-sm leading-6 text-red-700 dark:text-red-200">
              注销账号后将删除通知、收藏和点赞，历史评论会保留为“已注销用户”。
            </p>
            <button
              class="mt-4 rounded-md border border-red-300 px-4 py-2 text-sm font-medium text-red-700 hover:bg-red-100 disabled:opacity-60 dark:border-red-800 dark:text-red-100 dark:hover:bg-red-950"
              :disabled="deletingAccount"
              type="button"
              @click="deleteAccount"
            >
              {{ deletingAccount ? "注销中..." : "注销账号" }}
            </button>
          </section>

          <section class="surface p-5">
            <div class="mb-4 flex items-center justify-between gap-3">
              <h2 class="text-lg font-semibold">我的收藏</h2>
              <span class="text-sm text-zane-muted">{{ favorites.length }} 条</span>
            </div>
            <div class="divide-y divide-zane-line">
              <NuxtLink v-for="favorite in favorites" :key="favorite.postId" :to="`/blog/${favorite.slug}`" class="block py-4 hover:text-zane-text">
                <span class="text-xs text-zane-muted">{{ favorite.category?.name ?? "文章" }} · 收藏于 {{ formatDate(favorite.createdAt) }}</span>
                <strong class="mt-1 block leading-6">{{ favorite.title }}</strong>
                <p class="mt-1 line-clamp-2 text-sm text-zane-muted">{{ favorite.summary }}</p>
              </NuxtLink>
              <p v-if="favorites.length === 0" class="py-6 text-sm text-zane-muted">还没有收藏文章。</p>
            </div>
          </section>
        </aside>
      </section>
    </template>
  </main>
</template>
