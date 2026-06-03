<script setup lang="ts">
import type { ListResponse, SearchResult } from "~/types/public";
import { formatDate } from "~/utils/public-content";

const query = ref("");
const sort = ref<"relevance" | "latest">("relevance");
const results = ref<SearchResult[]>([]);
const isLoading = ref(false);
const error = ref("");
const hasSearched = ref(false);
let searchTimer: ReturnType<typeof setTimeout> | null = null;

const resultCounts = computed(() => ({
  all: results.value.length,
  post: results.value.filter((item) => item.type === "Post").length,
  column: results.value.filter((item) => item.type === "Column").length,
  moment: results.value.filter((item) => item.type === "Moment").length
}));

function typeLabel(type: SearchResult["type"]) {
  return {
    Post: "文章",
    Column: "专栏",
    Moment: "动态"
  }[type];
}

function typeClass(type: SearchResult["type"]) {
  return {
    Post: "search-type-post",
    Column: "search-type-column",
    Moment: "search-type-moment"
  }[type];
}

function metaText(item: SearchResult) {
  const parts = [typeLabel(item.type)];
  if (item.techStacks.length > 0) {
    parts.push(item.techStacks.join(" / "));
  }
  if (item.readMinutes) {
    parts.push(`${item.readMinutes} 分钟阅读`);
  }
  if (item.requiresLogin) {
    parts.push("登录可见");
  }
  parts.push(formatDate(item.publishedAt));
  return parts.join(" / ");
}

async function runSearch() {
  const keyword = query.value.trim();
  error.value = "";

  if (!keyword) {
    results.value = [];
    hasSearched.value = false;
    isLoading.value = false;
    return;
  }

  hasSearched.value = true;
  isLoading.value = true;

  try {
    const payload = await $fetch<ListResponse<SearchResult>>("/api/v1/search", {
      query: { keyword, sort: sort.value }
    });
    results.value = payload.items ?? [];
  } catch (err) {
    error.value = err instanceof Error ? err.message : "搜索失败";
  } finally {
    isLoading.value = false;
  }
}

watch([query, sort], () => {
  if (searchTimer) {
    clearTimeout(searchTimer);
  }
  searchTimer = setTimeout(() => void runSearch(), 300);
}, { immediate: true });

onBeforeUnmount(() => {
  if (searchTimer) {
    clearTimeout(searchTimer);
  }
});
</script>

<template>
  <main class="mx-auto max-w-6xl px-5 py-8">
    <div class="archive-hero">
      <div>
        <p>Search</p>
        <h1>搜索</h1>
        <span>覆盖文章、专栏和动态。默认按相关性排序，也可以切换为最新发布优先。</span>
      </div>
      <dl>
        <div>
          <dt>全部</dt>
          <dd>{{ resultCounts.all }}</dd>
        </div>
        <div>
          <dt>文章</dt>
          <dd>{{ resultCounts.post }}</dd>
        </div>
        <div>
          <dt>专栏/动态</dt>
          <dd>{{ resultCounts.column + resultCounts.moment }}</dd>
        </div>
      </dl>
    </div>

    <section class="surface mt-6 p-4">
      <div class="flex flex-col gap-3 md:flex-row">
        <label class="filter-field m-0 flex-1">
          <span>关键词</span>
          <input v-model="query" placeholder="输入关键词后搜索结果，不做建议" type="search">
        </label>
        <div class="search-sort" role="group" aria-label="排序方式">
          <button type="button" :class="sort === 'relevance' ? 'active' : ''" @click="sort = 'relevance'">相关性</button>
          <button type="button" :class="sort === 'latest' ? 'active' : ''" @click="sort = 'latest'">最新</button>
        </div>
      </div>
    </section>

    <div class="mt-5 grid gap-3">
      <div v-if="isLoading" class="surface p-6 text-zane-muted">正在搜索...</div>
      <div v-else-if="error" class="surface border-red-200 bg-red-50 p-6 text-red-700">{{ error }}</div>
      <template v-else>
        <NuxtLink
          v-for="item in results"
          :key="`${item.type}-${item.id}`"
          :to="item.url"
          class="search-result-card"
        >
          <div class="flex flex-wrap items-center gap-2">
            <span :class="['search-type', typeClass(item.type)]">{{ typeLabel(item.type) }}</span>
            <span class="text-sm text-zane-muted">{{ metaText(item) }}</span>
          </div>
          <h2>{{ item.title }}</h2>
          <p>{{ item.summary }}</p>
          <div v-if="item.techStacks.length" class="mt-3 flex flex-wrap gap-2">
            <span v-for="tech in item.techStacks" :key="tech" class="tag tag-strong"># {{ tech }}</span>
          </div>
        </NuxtLink>
        <p v-if="hasSearched && results.length === 0" class="surface p-6 text-zane-muted">没有匹配结果。</p>
        <p v-if="!hasSearched" class="surface p-6 text-zane-muted">输入关键词后显示结果。</p>
      </template>
    </div>
  </main>
</template>
