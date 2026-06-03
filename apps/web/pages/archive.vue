<script setup lang="ts">
import type { PostSummary } from "~/types/public";
import { buildArchiveGroups, filterArchivePosts } from "~/utils/archive-groups";
import { buildPostFilterOptions } from "~/utils/content-filters";
import { formatDate, loadPosts } from "~/utils/public-content";

const posts = ref<PostSummary[]>([]);
const isLoading = ref(true);
const error = ref("");
const filters = reactive({
  normalTag: "all",
  techTag: "all"
});

const filterOptions = computed(() => buildPostFilterOptions(posts.value));
const filteredPosts = computed(() => filterArchivePosts(posts.value, filters));
const groups = computed(() => buildArchiveGroups(filteredPosts.value));
const hasActiveFilters = computed(() => filters.normalTag !== "all" || filters.techTag !== "all");

function resetFilters() {
  filters.normalTag = "all";
  filters.techTag = "all";
}

function monthLabel(month: string) {
  if (month === "未发布") {
    return month;
  }

  const [year, value] = month.split("-");
  return `${year} 年 ${Number(value)} 月`;
}

function techTags(post: PostSummary) {
  return post.tags.filter((tag) => tag.kind === "TechStack");
}

onMounted(async () => {
  try {
    posts.value = await loadPosts();
  } catch (err) {
    error.value = err instanceof Error ? err.message : "归档加载失败";
  } finally {
    isLoading.value = false;
  }
});
</script>

<template>
  <main class="mx-auto max-w-6xl px-5 py-8">
    <div class="archive-hero">
      <div>
        <p>Archive</p>
        <h1>归档</h1>
        <span>按发布时间形成时间线，忽略置顶。可以用普通标签和技术栈标签筛选，只展示已发布且可访问的文章。</span>
      </div>
      <dl>
        <div>
          <dt>文章</dt>
          <dd>{{ posts.length }}</dd>
        </div>
        <div>
          <dt>月份</dt>
          <dd>{{ groups.length }}</dd>
        </div>
        <div>
          <dt>筛选后</dt>
          <dd>{{ filteredPosts.length }}</dd>
        </div>
      </dl>
    </div>

    <div v-if="isLoading" class="surface mt-6 p-6 text-zane-muted">正在加载归档...</div>
    <div v-else-if="error" class="surface mt-6 border-red-200 bg-red-50 p-6 text-red-700">{{ error }}</div>

    <div v-else class="mt-6 grid gap-6 lg:grid-cols-[260px_minmax(0,1fr)]">
      <aside class="surface h-fit p-5">
        <div class="flex items-center justify-between gap-3">
          <strong>归档筛选</strong>
          <button v-if="hasActiveFilters" class="text-sm text-zane-muted hover:text-zane-text" type="button" @click="resetFilters">重置</button>
        </div>

        <label class="filter-field mt-5">
          <span>普通标签</span>
          <select v-model="filters.normalTag">
            <option value="all">全部标签</option>
            <option v-for="item in filterOptions.normalTags" :key="item.value" :value="item.value">{{ item.label }} ({{ item.count }})</option>
          </select>
        </label>

        <label class="filter-field">
          <span>技术栈</span>
          <select v-model="filters.techTag">
            <option value="all">全部技术栈</option>
            <option v-for="item in filterOptions.techTags" :key="item.value" :value="item.value">{{ item.label }} ({{ item.count }})</option>
          </select>
        </label>
      </aside>

      <section class="archive-timeline">
        <section v-for="group in groups" :key="group.month" class="archive-month">
          <h2>{{ monthLabel(group.month) }}</h2>
          <div class="grid gap-3">
            <NuxtLink v-for="post in group.items" :key="post.id" :to="`/blog/${post.slug}`" class="archive-timeline-row">
              <time>{{ formatDate(post.publishedAt) }}</time>
              <div>
                <h3>{{ post.title }}</h3>
                <p>{{ post.summary }}</p>
                <div class="mt-2 flex flex-wrap gap-2">
                  <span v-if="post.category" class="tag">{{ post.category.name }}</span>
                  <span v-if="post.column" class="tag">{{ post.column.title }}</span>
                  <span v-for="tag in techTags(post)" :key="tag.id" class="tag tag-strong"># {{ tag.name }}</span>
                </div>
              </div>
            </NuxtLink>
          </div>
        </section>

        <p v-if="groups.length === 0" class="surface p-6 text-zane-muted">没有匹配的归档文章。</p>
      </section>
    </div>
  </main>
</template>
