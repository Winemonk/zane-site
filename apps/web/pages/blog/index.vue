<script setup lang="ts">
import type { PostSummary } from "~/types/public";
import { buildPostFilterOptions, filterPosts } from "~/utils/content-filters";
import { formatDate, loadPosts, mediaUrl, postMeta } from "~/utils/public-content";

const posts = ref<PostSummary[]>([]);
const isLoading = ref(true);
const error = ref("");
const filters = reactive({
  query: "",
  category: "all",
  column: "all",
  normalTag: "all",
  techTag: "all"
});

const filterOptions = computed(() => buildPostFilterOptions(posts.value));
const filteredPosts = computed(() => filterPosts(posts.value, filters));
const featuredPost = computed(() => filteredPosts.value[0] ?? null);
const listPosts = computed(() => filteredPosts.value.slice(featuredPost.value ? 1 : 0));
const hasActiveFilters = computed(() =>
  Boolean(filters.query.trim()) ||
  filters.category !== "all" ||
  filters.column !== "all" ||
  filters.normalTag !== "all" ||
  filters.techTag !== "all"
);

function resetFilters() {
  Object.assign(filters, {
    query: "",
    category: "all",
    column: "all",
    normalTag: "all",
    techTag: "all"
  });
}

function techTags(post: PostSummary) {
  return post.tags.filter((tag) => tag.kind === "TechStack");
}

function normalTags(post: PostSummary) {
  return post.tags.filter((tag) => tag.kind !== "TechStack");
}

function postCoverUrl(post: PostSummary) {
  return mediaUrl(post.cover);
}

onMounted(async () => {
  try {
    posts.value = await loadPosts();
  } catch (err) {
    error.value = err instanceof Error ? err.message : "文章加载失败";
  } finally {
    isLoading.value = false;
  }
});
</script>

<template>
  <main class="mx-auto max-w-7xl px-5 py-8">
    <div class="archive-hero">
      <div>
        <p>Blog</p>
        <h1>博客</h1>
        <span>技术教程、工程实践和思考随笔。按发布时间自动排序，也可以按分类、专栏和技术栈快速收窄。</span>
      </div>
      <dl>
        <div>
          <dt>文章</dt>
          <dd>{{ posts.length }}</dd>
        </div>
        <div>
          <dt>分类</dt>
          <dd>{{ filterOptions.categories.length }}</dd>
        </div>
        <div>
          <dt>技术栈</dt>
          <dd>{{ filterOptions.techTags.length }}</dd>
        </div>
      </dl>
    </div>

    <div v-if="isLoading" class="surface mt-6 p-6 text-zane-muted">正在加载文章...</div>
    <div v-else-if="error" class="surface mt-6 border-red-200 bg-red-50 p-6 text-red-700">{{ error }}</div>

    <div v-else class="mt-6 grid gap-6 lg:grid-cols-[280px_minmax(0,1fr)]">
      <aside class="surface h-fit p-5">
        <div class="flex items-center justify-between gap-3">
          <strong>筛选</strong>
          <button v-if="hasActiveFilters" class="text-sm text-zane-muted hover:text-zane-text" type="button" @click="resetFilters">重置</button>
        </div>

        <label class="filter-field mt-5">
          <span>关键词</span>
          <input v-model="filters.query" placeholder="标题、摘要、标签" type="search">
        </label>

        <label class="filter-field">
          <span>分类</span>
          <select v-model="filters.category">
            <option value="all">全部分类</option>
            <option v-for="item in filterOptions.categories" :key="item.value" :value="item.value">{{ item.label }} ({{ item.count }})</option>
          </select>
        </label>

        <label class="filter-field">
          <span>专栏</span>
          <select v-model="filters.column">
            <option value="all">全部专栏</option>
            <option v-for="item in filterOptions.columns" :key="item.value" :value="item.value">{{ item.label }} ({{ item.count }})</option>
          </select>
        </label>

        <label class="filter-field">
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

      <section>
        <div class="section-heading">
          <h2>{{ hasActiveFilters ? "筛选结果" : "最新文章" }}</h2>
          <span>{{ filteredPosts.length }} 篇</span>
        </div>

        <NuxtLink v-if="featuredPost" :to="`/blog/${featuredPost.slug}`" class="feature-article">
          <div>
            <img v-if="postCoverUrl(featuredPost)" :src="postCoverUrl(featuredPost)" :alt="featuredPost.title" class="feature-article-cover">
            <p>{{ postMeta(featuredPost) }}</p>
            <h2>{{ featuredPost.title }}</h2>
            <span>{{ featuredPost.summary }}</span>
          </div>
          <div class="feature-article-meta">
            <strong>{{ formatDate(featuredPost.publishedAt) }}</strong>
            <em v-if="featuredPost.column">{{ featuredPost.column.title }}</em>
            <span>{{ featuredPost.readMinutes }} 分钟阅读</span>
          </div>
        </NuxtLink>

        <div class="mt-4 grid gap-3">
          <NuxtLink v-for="post in listPosts" :key="post.id" :to="`/blog/${post.slug}`" class="archive-row">
            <div>
              <img v-if="postCoverUrl(post)" :src="postCoverUrl(post)" :alt="post.title" class="archive-row-cover">
              <p>{{ postMeta(post) }}</p>
              <h3>{{ post.title }}</h3>
              <span>{{ post.summary }}</span>
              <div class="mt-3 flex flex-wrap gap-2">
                <span v-for="tag in techTags(post)" :key="tag.id" class="tag tag-strong"># {{ tag.name }}</span>
                <span v-for="tag in normalTags(post)" :key="tag.id" class="tag">{{ tag.name }}</span>
              </div>
            </div>
            <time>{{ formatDate(post.publishedAt) }}</time>
          </NuxtLink>
        </div>

        <p v-if="filteredPosts.length === 0" class="surface p-6 text-zane-muted">没有匹配的文章。</p>
      </section>
    </div>
  </main>
</template>
