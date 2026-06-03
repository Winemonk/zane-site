<script setup lang="ts">
import { computed, defineComponent, h, nextTick, onMounted, ref, watch, type PropType } from "vue";
import { prepareArticleHtml, type ArticleHeading } from "~/utils/article-enhancements";
import { insertPendingComment } from "~/utils/comment-tree";
import type { CommentItem, FavoriteState, LikeState, ListResponse, PostDetail, Tag } from "~/types/public";
import { formatDate, mediaUrl, postMeta } from "~/utils/public-content";

const route = useRoute();
const post = ref<PostDetail | null>(null);
const comments = ref<CommentItem[]>([]);
const isLoading = ref(true);
const commentsLoading = ref(false);
const isSubmittingComment = ref(false);
const isTogglingLike = ref(false);
const isTogglingFavorite = ref(false);
const isTocOpen = ref(false);
const replyTargetId = ref<string | null>(null);
const error = ref("");
const contentUnavailable = ref(false);
const commentsError = ref("");
const commentsNotice = ref("");
const commentMarkdown = ref("");
const replyMarkdown = ref("");
const { isLoggedIn, authHeaders, refreshSession } = useReaderAuth();

const preparedArticle = computed(() => prepareArticleHtml(post.value?.html ?? ""));
const articleHeadings = computed(() => preparedArticle.value.headings);
const techTags = computed(() => (post.value?.tags ?? []).filter((tag) => tag.kind === "TechStack"));
const normalTags = computed(() => (post.value?.tags ?? []).filter((tag) => tag.kind !== "TechStack"));
const contentUpdatedAt = computed(() => post.value?.contentUpdatedAt ?? post.value?.publishedAt ?? null);
const postCoverUrl = computed(() => mediaUrl(post.value?.cover));
const navItems = computed(() => [
  ...articleHeadings.value,
  { id: "comments", level: 2, text: "评论" } as ArticleHeading
]);

useHead(() => ({
  title: post.value?.title,
  meta: post.value
    ? [
        { name: "description", content: post.value.summary },
        { property: "og:title", content: post.value.title },
        { property: "og:description", content: post.value.summary },
        ...(postCoverUrl.value ? [{ property: "og:image", content: postCoverUrl.value }] : [])
      ]
    : []
}));

async function loadPost() {
  contentUnavailable.value = false;
  post.value = await $fetch<PostDetail>(`/api/v1/posts/${String(route.params.slug)}`, {
    headers: authHeaders()
  });
}

async function loadComments(postId: string) {
  commentsLoading.value = true;
  commentsError.value = "";

  try {
    const payload = await $fetch<ListResponse<CommentItem>>(`/api/v1/posts/${postId}/comments`, {
      headers: authHeaders()
    });
    comments.value = payload.items ?? [];
  } catch (err) {
    commentsError.value = err instanceof Error ? err.message : "评论加载失败";
  } finally {
    commentsLoading.value = false;
  }
}

async function submitComment() {
  if (!post.value || !commentMarkdown.value.trim()) {
    return;
  }

  isSubmittingComment.value = true;
  commentsError.value = "";

  try {
    const created = await $fetch<CommentItem>(`/api/v1/posts/${post.value.id}/comments`, {
      method: "POST",
      headers: authHeaders(),
      body: {
        markdown: commentMarkdown.value,
        parentId: null
      }
    });
    comments.value = insertPendingComment(comments.value, created);
    commentsNotice.value = "评论已提交，待审核，仅你可见。";
    commentMarkdown.value = "";
  } catch (err) {
    commentsError.value = err instanceof Error ? err.message : "评论提交失败";
  } finally {
    isSubmittingComment.value = false;
  }
}

async function submitReply(parentId: string) {
  if (!post.value || !replyMarkdown.value.trim()) {
    return;
  }

  isSubmittingComment.value = true;
  commentsError.value = "";

  try {
    const created = await $fetch<CommentItem>(`/api/v1/posts/${post.value.id}/comments`, {
      method: "POST",
      headers: authHeaders(),
      body: {
        markdown: replyMarkdown.value,
        parentId
      }
    });
    comments.value = insertPendingComment(comments.value, created);
    commentsNotice.value = "回复已提交，待审核，仅你可见。";
    replyMarkdown.value = "";
    replyTargetId.value = null;
  } catch (err) {
    commentsError.value = err instanceof Error ? err.message : "回复提交失败";
  } finally {
    isSubmittingComment.value = false;
  }
}

async function toggleLike() {
  if (!post.value || !isLoggedIn.value) {
    return;
  }

  isTogglingLike.value = true;
  error.value = "";

  try {
    const payload = await $fetch<LikeState>(`/api/v1/posts/${post.value.id}/like`, {
      method: post.value.liked ? "DELETE" : "POST",
      headers: authHeaders()
    });
    post.value.liked = payload.liked;
    post.value.likeCount = payload.likeCount;
  } catch (err) {
    error.value = err instanceof Error ? err.message : "点赞状态更新失败";
  } finally {
    isTogglingLike.value = false;
  }
}

async function toggleFavorite() {
  if (!post.value || !isLoggedIn.value) {
    return;
  }

  isTogglingFavorite.value = true;
  error.value = "";

  try {
    const payload = await $fetch<FavoriteState>(`/api/v1/posts/${post.value.id}/favorite`, {
      method: post.value.favorited ? "DELETE" : "POST",
      headers: authHeaders()
    });
    post.value.favorited = payload.favorited;
    post.value.favoriteCount = payload.favoriteCount;
  } catch (err) {
    error.value = err instanceof Error ? err.message : "收藏状态更新失败";
  } finally {
    isTogglingFavorite.value = false;
  }
}

async function copyCode(button: HTMLButtonElement) {
  const block = button.closest<HTMLElement>("[data-code-block]");
  const text = block?.dataset.copyText;
  if (!text) {
    return;
  }

  await navigator.clipboard.writeText(text);
  button.textContent = "已复制";
  window.setTimeout(() => {
    button.textContent = "复制";
  }, 1400);
}

function handleArticleClick(event: MouseEvent) {
  const target = event.target as HTMLElement | null;
  const button = target?.closest<HTMLButtonElement>("[data-copy-code]");
  if (button) {
    void copyCode(button);
  }
}

function closeToc() {
  isTocOpen.value = false;
}

function tagLabel(tag: Tag) {
  return tag.kind === "TechStack" ? `# ${tag.name}` : tag.name;
}

function summaryCoverUrl(item: { cover?: PostDetail["cover"] | null }) {
  return mediaUrl(item.cover);
}

onMounted(async () => {
  try {
    await refreshSession();
    await loadPost();
    if (post.value && !post.value.requiresLogin) {
      await loadComments(post.value.id);
    }
  } catch (err) {
    const fetchError = err as {
      status?: unknown;
      statusCode?: unknown;
      response?: { status?: unknown };
    };
    const statusCode = typeof err === "object" && err !== null
      ? Number(fetchError.statusCode ?? fetchError.status ?? fetchError.response?.status ?? 0)
      : 0;
    if (statusCode === 404) {
      contentUnavailable.value = true;
      error.value = "内容已不可用";
    } else {
      error.value = err instanceof Error ? err.message : "文章加载失败";
    }
  } finally {
    isLoading.value = false;
    await nextTick();
  }
});

watch(isLoggedIn, async () => {
  if (!post.value) {
    return;
  }

  await loadPost();
  if (post.value && !post.value.requiresLogin) {
    await loadComments(post.value.id);
  }
});

const CommentTree = defineComponent({
  name: "CommentTree",
  props: {
    items: {
      type: Array as PropType<CommentItem[]>,
      required: true
    }
  },
  setup(props) {
    return () => h("div", { class: "comment-tree" }, props.items.map((comment) => h("article", {
      key: comment.id,
      class: ["comment-card", comment.status === "Pending" ? "comment-card-pending" : ""]
    }, [
      h("div", { class: "flex flex-wrap items-center justify-between gap-2 text-sm" }, [
        h("div", { class: "flex items-center gap-2" }, [
          h("strong", comment.authorName),
          comment.status === "Pending"
            ? h("span", { class: "rounded border border-amber-200 bg-amber-50 px-2 py-0.5 text-xs text-amber-700" }, "待审核")
            : null
        ]),
        h("span", { class: "text-zane-muted" }, formatDate(comment.createdAt))
      ]),
      h("div", {
        class: "comment-body mt-3",
        innerHTML: comment.html
      }),
      isLoggedIn.value
        ? h("button", {
          class: "mt-3 text-sm text-zane-muted hover:text-zane-text",
          type: "button",
          onClick: () => {
            replyTargetId.value = replyTargetId.value === comment.id ? null : comment.id;
            replyMarkdown.value = "";
          }
        }, replyTargetId.value === comment.id ? "取消回复" : "回复")
        : null,
      replyTargetId.value === comment.id
        ? h("form", {
          class: "mt-3 rounded-md border border-zane-line bg-zane-bg p-3",
          onSubmit: (event: Event) => {
            event.preventDefault();
            void submitReply(comment.id);
          }
        }, [
          h("textarea", {
            rows: 3,
            maxlength: 1000,
            class: "w-full resize-none rounded-md border border-zane-line bg-white px-3 py-2 text-sm outline-none focus:border-slate-500",
            placeholder: "回复这条评论，支持少量 Markdown",
            value: replyMarkdown.value,
            onInput: (event: Event) => {
              replyMarkdown.value = (event.target as HTMLTextAreaElement).value;
            }
          }),
          h("div", { class: "mt-3 flex items-center justify-between gap-3" }, [
            h("span", { class: "text-xs text-zane-muted" }, `${replyMarkdown.value.length} / 1000`),
            h("button", {
              class: "rounded-md bg-zane-text px-4 py-2 text-sm font-medium text-white disabled:opacity-60",
              disabled: isSubmittingComment.value || !replyMarkdown.value.trim(),
              type: "submit"
            }, isSubmittingComment.value ? "提交中..." : "提交审核")
          ])
        ])
        : null,
      comment.replies.length
        ? h("div", { class: "mt-4 border-l border-zane-line pl-4" }, [
          h(CommentTree, { items: comment.replies })
        ])
        : null
    ])));
  }
});
</script>

<template>
  <main class="article-page mx-auto grid max-w-7xl gap-6 px-5 py-8 lg:grid-cols-[minmax(0,1fr)_260px]">
    <div v-if="isLoading" class="surface p-6 text-zane-muted lg:col-span-2">正在加载文章...</div>
    <div v-else-if="contentUnavailable" class="surface border-amber-200 bg-amber-50 p-6 text-amber-800 lg:col-span-2">
      <h1 class="text-xl font-semibold">内容已不可用</h1>
      <p class="mt-2 text-sm leading-6">这条通知指向的内容可能已被删除、下线，或当前没有访问权限。</p>
      <NuxtLink class="mt-4 inline-flex rounded-md border border-amber-300 px-4 py-2 text-sm hover:bg-amber-100" to="/account#notifications">
        返回通知中心
      </NuxtLink>
    </div>
    <div v-else-if="error && !post" class="surface border-red-200 bg-red-50 p-6 text-red-700 lg:col-span-2">{{ error }}</div>

    <template v-else-if="post">
      <article class="surface article-shell overflow-hidden">
        <header class="article-hero border-b border-zane-line p-6 md:p-10">
          <div class="flex flex-wrap items-center gap-2 text-sm text-zane-muted">
            <NuxtLink v-if="post.column" :to="`/columns/${post.column.slug}`" class="hover:text-zane-text">
              {{ post.column.title }}
            </NuxtLink>
            <span v-else>{{ post.category?.name ?? "随笔" }}</span>
            <span>/</span>
            <span>{{ post.readMinutes }} 分钟阅读</span>
            <span>/</span>
            <span>{{ formatDate(post.publishedAt) }}</span>
            <span v-if="post.requiresLogin" class="rounded border border-amber-200 bg-amber-50 px-2 py-0.5 text-xs text-amber-700">登录可见</span>
          </div>

          <div class="mt-5 flex flex-col gap-5 md:flex-row md:items-start md:justify-between">
            <div class="min-w-0">
              <h1 class="max-w-4xl text-3xl font-semibold leading-tight md:text-5xl">{{ post.title }}</h1>
              <p class="mt-5 max-w-3xl text-lg leading-8 text-zane-muted">{{ post.summary }}</p>
            </div>
            <div class="flex shrink-0 flex-wrap gap-2">
              <template v-if="isLoggedIn">
                <button class="article-action" :disabled="isTogglingLike" type="button" @click="toggleLike">
                  {{ post.liked ? "已点赞" : "点赞" }} · {{ post.likeCount ?? 0 }}
                </button>
                <button class="article-action" :disabled="isTogglingFavorite" type="button" @click="toggleFavorite">
                  {{ post.favorited ? "已收藏" : "收藏" }} · {{ post.favoriteCount ?? 0 }}
                </button>
              </template>
              <NuxtLink v-else class="article-action text-zane-muted" :to="`/login?redirect=${route.fullPath}`">
                登录后互动
              </NuxtLink>
              <button class="article-action lg:hidden" type="button" @click="isTocOpen = true">目录</button>
            </div>
          </div>

          <img v-if="postCoverUrl" :src="postCoverUrl" :alt="post.title" class="article-cover">

          <div class="mt-6 flex flex-wrap gap-2">
            <span v-for="tag in techTags" :key="tag.id" class="tag tag-strong">{{ tagLabel(tag) }}</span>
            <span v-for="tag in normalTags" :key="tag.id" class="tag">{{ tagLabel(tag) }}</span>
          </div>
          <p v-if="contentUpdatedAt" class="mt-5 text-sm text-zane-muted">更新于 {{ formatDate(contentUpdatedAt) }}</p>
          <p v-if="error" class="mt-4 rounded-md border border-red-200 bg-red-50 p-3 text-sm text-red-700">{{ error }}</p>
        </header>

        <div class="px-6 py-8 md:px-10">
          <div v-if="post.requiresLogin" class="notice">这篇文章需要登录后阅读，当前只展示摘要。</div>
          <div
            v-else-if="preparedArticle.html"
            class="article-body"
            v-html="preparedArticle.html"
            @click="handleArticleClick"
          />

          <div class="mt-10 grid gap-3 border-t border-zane-line pt-6 md:grid-cols-2">
            <NuxtLink v-if="post.previous" :to="`/blog/${post.previous.slug}`" class="article-nav-card">
              <span>上一篇</span>
              <strong>{{ post.previous.title }}</strong>
            </NuxtLink>
            <NuxtLink v-if="post.next" :to="`/blog/${post.next.slug}`" class="article-nav-card">
              <span>下一篇</span>
              <strong>{{ post.next.title }}</strong>
            </NuxtLink>
          </div>

          <section v-if="post.related?.length" class="mt-8 border-t border-zane-line pt-6">
            <div class="section-heading">
              <h2>相关文章</h2>
              <span>按分类、标签和技术栈推荐</span>
            </div>
            <div class="grid gap-3 md:grid-cols-3">
              <NuxtLink v-for="item in post.related" :key="item.id" :to="`/blog/${item.slug}`" class="article-related-card">
                <img v-if="summaryCoverUrl(item)" :src="summaryCoverUrl(item)" :alt="item.title" class="article-related-cover">
                <span>{{ postMeta(item) }}</span>
                <strong>{{ item.title }}</strong>
                <em v-if="item.column">{{ item.column.title }}</em>
              </NuxtLink>
            </div>
          </section>

          <section v-if="!post.requiresLogin" id="comments" class="mt-8 border-t border-zane-line pt-6">
            <div class="section-heading">
              <h2>评论</h2>
              <span>{{ comments.length }} 条</span>
            </div>

            <form v-if="isLoggedIn" class="rounded-md border border-zane-line bg-zane-bg p-4" @submit.prevent="submitComment">
              <textarea
                v-model="commentMarkdown"
                rows="3"
                maxlength="1000"
                class="w-full resize-none rounded-md border border-zane-line bg-white px-3 py-2 text-sm outline-none focus:border-slate-500"
                placeholder="写下你的评论，支持少量 Markdown"
              />
              <div class="mt-3 flex items-center justify-between gap-3">
                <span class="text-xs text-zane-muted">{{ commentMarkdown.length }} / 1000</span>
                <button class="rounded-md bg-zane-text px-4 py-2 text-sm font-medium text-white disabled:opacity-60" :disabled="isSubmittingComment || !commentMarkdown.trim()" type="submit">
                  {{ isSubmittingComment ? "提交中..." : "提交审核" }}
                </button>
              </div>
            </form>
            <div v-else class="rounded-md border border-zane-line bg-zane-bg p-4">
              <p class="text-sm text-zane-muted">登录后可以发表评论。</p>
              <NuxtLink class="mt-3 inline-flex rounded-md border border-zane-line px-4 py-2 text-sm text-zane-muted hover:text-zane-text" :to="`/login?redirect=${route.fullPath}`">
                登录后评论
              </NuxtLink>
            </div>

            <div v-if="commentsNotice" class="comment-notice">{{ commentsNotice }}</div>
            <div v-if="commentsLoading" class="mt-4 text-sm text-zane-muted">正在加载评论...</div>
            <div v-else-if="commentsError" class="mt-4 rounded-md border border-red-200 bg-red-50 p-4 text-sm text-red-700">{{ commentsError }}</div>
            <div v-else-if="comments.length === 0" class="mt-4 rounded-md border border-zane-line p-4 text-sm text-zane-muted">还没有评论。</div>
            <CommentTree v-else :items="comments" class="mt-4" />
          </section>
        </div>
      </article>

      <aside class="hidden lg:block">
        <nav class="surface sticky top-6 p-5">
          <p class="text-sm font-semibold">目录</p>
          <div class="mt-4 grid gap-2">
            <a
              v-for="item in navItems"
              :key="item.id"
              :href="`#${item.id}`"
              :class="['toc-link', item.level === 3 ? 'toc-link-child' : '']"
            >
              {{ item.text }}
            </a>
          </div>
        </nav>
      </aside>

      <div v-if="isTocOpen" class="toc-drawer lg:hidden" @click.self="closeToc">
        <nav class="toc-drawer-panel">
          <div class="flex items-center justify-between gap-4">
            <strong>目录</strong>
            <button class="article-action" type="button" @click="closeToc">关闭</button>
          </div>
          <div class="mt-5 grid gap-2">
            <a
              v-for="item in navItems"
              :key="item.id"
              :href="`#${item.id}`"
              :class="['toc-link', item.level === 3 ? 'toc-link-child' : '']"
              @click="closeToc"
            >
              {{ item.text }}
            </a>
          </div>
        </nav>
      </div>
    </template>
  </main>
</template>
