<script setup lang="ts">
import type { ColumnSummary, PostSummary } from "~/types/public";
import { loadList, loadPosts, mediaUrl } from "~/utils/public-content";

const columns = ref<ColumnSummary[]>([]);
const posts = ref<PostSummary[]>([]);
const query = ref("");
const isLoading = ref(true);
const error = ref("");

const columnCards = computed(() => columns.value.map((column) => {
  const columnPosts = posts.value.filter((post) => post.column?.id === column.id);
  const techStacks = unique(columnPosts.flatMap((post) =>
    post.tags.filter((tag) => tag.kind === "TechStack").map((tag) => tag.name)
  )).slice(0, 4);

  return {
    ...column,
    postCount: columnPosts.length,
    techStacks,
    latestPost: columnPosts[0] ?? null
  };
}));

const filteredColumns = computed(() => {
  const keyword = query.value.trim().toLowerCase();
  if (!keyword) {
    return columnCards.value;
  }

  return columnCards.value.filter((column) =>
    [column.title, column.summary, ...column.techStacks]
      .some((value) => value.toLowerCase().includes(keyword))
  );
});

function unique(values: string[]) {
  return [...new Set(values)];
}

function columnCoverUrl(column: ColumnSummary) {
  return mediaUrl(column.cover);
}

onMounted(async () => {
  try {
    const [columnItems, postItems] = await Promise.all([
      loadList<ColumnSummary>("/api/v1/columns"),
      loadPosts()
    ]);
    columns.value = columnItems;
    posts.value = postItems;
  } catch (err) {
    error.value = err instanceof Error ? err.message : "专栏加载失败";
  } finally {
    isLoading.value = false;
  }
});
</script>

<template>
  <main class="mx-auto max-w-7xl px-5 py-8">
    <div class="archive-hero">
      <div>
        <p>Columns</p>
        <h1>专栏</h1>
        <span>把系列教程和长期主题收束到一起。每个专栏按发布时间展示文章，适合连续阅读。</span>
      </div>
      <dl>
        <div>
          <dt>专栏</dt>
          <dd>{{ columns.length }}</dd>
        </div>
        <div>
          <dt>文章</dt>
          <dd>{{ posts.filter((post) => post.column).length }}</dd>
        </div>
        <div>
          <dt>公开</dt>
          <dd>{{ columns.filter((column) => column.visibility === "Public").length }}</dd>
        </div>
      </dl>
    </div>

    <div v-if="isLoading" class="surface mt-6 p-6 text-zane-muted">正在加载专栏...</div>
    <div v-else-if="error" class="surface mt-6 border-red-200 bg-red-50 p-6 text-red-700">{{ error }}</div>

    <template v-else>
      <div class="surface mt-6 flex flex-col gap-3 p-4 md:flex-row md:items-center md:justify-between">
        <div>
          <strong>专栏索引</strong>
          <p class="mt-1 text-sm text-zane-muted">显示封面、简介、文章数、主要技术栈和登录可见标记。</p>
        </div>
        <label class="filter-field compact-filter">
          <span>搜索</span>
          <input v-model="query" placeholder="专栏名、简介、技术栈" type="search">
        </label>
      </div>

      <div class="mt-4 grid gap-4 md:grid-cols-2 xl:grid-cols-3">
        <NuxtLink v-for="column in filteredColumns" :key="column.id" :to="`/columns/${column.slug}`" class="column-card">
          <div class="column-card-cover">
            <img v-if="columnCoverUrl(column)" :src="columnCoverUrl(column)" :alt="column.title">
            <span v-else>{{ column.title.slice(0, 1).toUpperCase() }}</span>
          </div>
          <div class="p-5">
            <div class="flex items-center justify-between gap-3">
              <span class="text-xs uppercase tracking-wide text-zane-muted">Column</span>
              <span v-if="column.visibility === 'LoginRequired'" class="rounded border border-amber-200 bg-amber-50 px-2 py-0.5 text-xs text-amber-700">登录可见</span>
              <span v-else class="rounded border border-emerald-200 bg-emerald-50 px-2 py-0.5 text-xs text-emerald-700">公开</span>
            </div>
            <h2 class="mt-3 text-xl font-semibold leading-7">{{ column.title }}</h2>
            <p class="mt-3 min-h-20 text-sm leading-7 text-zane-muted">{{ column.summary }}</p>
            <div class="mt-4 flex flex-wrap gap-2">
              <span v-for="tech in column.techStacks" :key="tech" class="tag tag-strong"># {{ tech }}</span>
              <span v-if="column.techStacks.length === 0" class="tag">未设置技术栈</span>
            </div>
            <div class="mt-5 flex items-center justify-between border-t border-zane-line pt-4 text-sm text-zane-muted">
              <span>{{ column.postCount }} 篇文章</span>
              <span v-if="column.latestPost">最新：{{ column.latestPost.title }}</span>
            </div>
          </div>
        </NuxtLink>
      </div>

      <p v-if="filteredColumns.length === 0" class="surface mt-4 p-6 text-zane-muted">没有匹配的专栏。</p>
    </template>
  </main>
</template>
