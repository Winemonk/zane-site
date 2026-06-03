<script setup lang="ts">
import type { ColumnSummary, HomeRecommendation, Moment, PostDetail, PostSummary } from "~/types/public";
import { formatDate, loadList, loadMoments, loadPosts, mediaUrl, postMeta, stripHtml } from "~/utils/public-content";

const posts = ref<PostSummary[]>([]);
const columns = ref<ColumnSummary[]>([]);
const moments = ref<Moment[]>([]);
const recommendations = ref<HomeRecommendation[]>([]);
const selectedPost = ref<PostDetail | null>(null);
const isLoading = ref(true);
const isReadingLoading = ref(false);
const error = ref("");
const readingError = ref("");

const primaryRecommendation = computed(() => recommendations.value.find((item) => item.slot === "Primary") ?? recommendations.value[0] ?? null);
const secondaryRecommendations = computed(() => recommendations.value.filter((item) => item.id !== primaryRecommendation.value?.id).slice(0, 4));
const primaryPost = computed(() => primaryRecommendation.value ? (primaryRecommendation.value.post ?? null) : posts.value[0]);
const primaryColumn = computed(() => primaryRecommendation.value?.column ?? null);
const secondaryPosts = computed(() => secondaryRecommendations.value.length > 0 ? [] : posts.value.slice(1, 5));
const latestPosts = computed(() => posts.value.slice(0, 6));
const visibleColumns = computed(() => columns.value.slice(0, 6));
const visibleMoments = computed(() => moments.value.slice(0, 5));

async function openPost(post: Pick<PostSummary, "slug">) {
  isReadingLoading.value = true;
  readingError.value = "";

  try {
    selectedPost.value = await $fetch<PostDetail>(`/api/v1/posts/${post.slug}`);
  } catch (err) {
    readingError.value = err instanceof Error ? err.message : "文章详情加载失败";
  } finally {
    isReadingLoading.value = false;
  }
}

function postCoverUrl(post?: PostSummary | PostDetail | null) {
  return mediaUrl(post?.cover);
}

function columnCoverUrl(column?: ColumnSummary | null) {
  return mediaUrl(column?.cover);
}

function momentImageUrl(moment: Moment) {
  return mediaUrl(moment.image);
}

onMounted(async () => {
  try {
    const [postItems, columnItems, momentItems, recommendationItems] = await Promise.all([
      loadPosts(),
      loadList<ColumnSummary>("/api/v1/columns"),
      loadMoments(),
      loadList<HomeRecommendation>("/api/v1/home/recommendations")
    ]);

    posts.value = postItems;
    columns.value = columnItems;
    moments.value = momentItems;
    recommendations.value = recommendationItems;

    const initialPost = recommendationItems.find((item) => item.post)?.post ?? postItems[0];
    if (initialPost) {
      await openPost(initialPost);
    }
  } catch (err) {
    error.value = err instanceof Error ? err.message : "内容加载失败";
  } finally {
    isLoading.value = false;
  }
});
</script>

<template>
  <main class="mx-auto max-w-6xl px-5 py-8">
    <div v-if="isLoading" class="surface p-6 text-zane-muted">正在加载内容...</div>
    <div v-else-if="error" class="surface border-red-200 bg-red-50 p-6 text-red-700">{{ error }}</div>

    <div v-else class="space-y-10">
      <section class="grid gap-5 lg:grid-cols-[minmax(0,1.45fr)_minmax(320px,0.8fr)]">
        <article v-if="primaryPost" class="surface p-6 md:p-8">
          <img v-if="postCoverUrl(primaryPost)" :src="postCoverUrl(primaryPost)" :alt="primaryPost.title" class="home-primary-cover">
          <p class="text-sm text-zane-muted">{{ postMeta(primaryPost) }}</p>
          <h1 class="mt-4 max-w-3xl text-3xl font-semibold leading-tight md:text-5xl">{{ primaryPost.title }}</h1>
          <p class="mt-5 max-w-2xl text-base leading-8 text-zane-muted">{{ primaryPost.summary }}</p>
          <div class="mt-6 flex flex-wrap gap-2">
            <span v-for="tag in primaryPost.tags" :key="tag.id" class="tag">{{ tag.name }}</span>
          </div>
          <NuxtLink :to="`/blog/${primaryPost.slug}`" class="mt-8 inline-flex rounded-md bg-zane-text px-4 py-2 text-sm font-medium text-white">
            阅读全文
          </NuxtLink>
        </article>
        <article v-else-if="primaryColumn" class="surface p-6 md:p-8">
          <img v-if="columnCoverUrl(primaryColumn)" :src="columnCoverUrl(primaryColumn)" :alt="primaryColumn.title" class="home-primary-cover">
          <p class="text-sm text-zane-muted">主推荐 / 专栏</p>
          <h1 class="mt-4 max-w-3xl text-3xl font-semibold leading-tight md:text-5xl">{{ primaryColumn.title }}</h1>
          <p class="mt-5 max-w-2xl text-base leading-8 text-zane-muted">{{ primaryColumn.summary }}</p>
          <NuxtLink :to="`/columns/${primaryColumn.slug}`" class="mt-8 inline-flex rounded-md bg-zane-text px-4 py-2 text-sm font-medium text-white">
            查看专栏
          </NuxtLink>
        </article>

        <aside class="surface p-5">
          <div class="section-heading">
            <h2>推荐区</h2>
            <NuxtLink to="/blog" class="text-sm text-zane-muted">最新文章</NuxtLink>
          </div>
          <div class="space-y-3">
            <NuxtLink
              v-for="item in secondaryRecommendations"
              :key="item.id"
              :to="item.post ? `/blog/${item.post.slug}` : `/columns/${item.column?.slug}`"
              class="block rounded-md border border-zane-line bg-white p-4 transition hover:border-slate-400"
            >
              <img v-if="item.post && postCoverUrl(item.post)" :src="postCoverUrl(item.post)" :alt="item.post.title" class="home-recommend-cover">
              <img v-else-if="item.column && columnCoverUrl(item.column)" :src="columnCoverUrl(item.column)" :alt="item.column.title" class="home-recommend-cover">
              <span class="text-xs text-zane-muted">{{ item.post ? postMeta(item.post) : "专栏 / 手动精选" }}</span>
              <strong class="mt-2 block text-base leading-6">{{ item.post?.title ?? item.column?.title }}</strong>
              <span class="mt-2 block text-sm leading-6 text-zane-muted">{{ item.post?.summary ?? item.column?.summary }}</span>
            </NuxtLink>
            <NuxtLink
              v-for="post in secondaryPosts"
              :key="post.id"
              :to="`/blog/${post.slug}`"
              class="block rounded-md border border-zane-line bg-white p-4 transition hover:border-slate-400"
            >
              <img v-if="postCoverUrl(post)" :src="postCoverUrl(post)" :alt="post.title" class="home-recommend-cover">
              <span class="text-xs text-zane-muted">{{ postMeta(post) }}</span>
              <strong class="mt-2 block text-base leading-6">{{ post.title }}</strong>
              <span class="mt-2 block text-sm leading-6 text-zane-muted">{{ post.summary }}</span>
            </NuxtLink>
            <p v-if="secondaryPosts.length === 0" class="text-sm leading-6 text-zane-muted">发布更多文章后，这里会展示手动精选内容。</p>
          </div>
        </aside>
      </section>

      <section class="space-y-4">
        <div class="section-heading">
          <h2>专栏区</h2>
          <NuxtLink to="/columns">查看全部</NuxtLink>
        </div>
        <div class="grid gap-4 md:grid-cols-2 lg:grid-cols-3">
          <NuxtLink v-for="column in visibleColumns" :key="column.id" :to="`/columns/${column.slug}`" class="surface p-5 transition hover:border-slate-400">
            <img v-if="columnCoverUrl(column)" :src="columnCoverUrl(column)" :alt="column.title" class="home-column-cover">
            <span class="text-xs text-zane-muted">COLUMN</span>
            <h3 class="mt-3 text-xl font-semibold">{{ column.title }}</h3>
            <p class="mt-3 min-h-16 text-sm leading-7 text-zane-muted">{{ column.summary }}</p>
            <span class="mt-4 inline-flex rounded border border-emerald-200 px-2 py-1 text-xs text-emerald-700">公开</span>
          </NuxtLink>
        </div>
      </section>

      <section class="grid gap-8 lg:grid-cols-[360px_minmax(0,1fr)]">
        <aside>
          <div class="section-heading">
            <h2>最新文章</h2>
            <span>{{ latestPosts.length }} 篇</span>
          </div>
          <NuxtLink
            v-for="post in latestPosts"
            :key="post.id"
            :to="`/blog/${post.slug}`"
            class="mb-3 block rounded-md border border-zane-line bg-white p-4 transition hover:border-slate-400"
          >
            <img v-if="postCoverUrl(post)" :src="postCoverUrl(post)" :alt="post.title" class="home-latest-cover">
            <span class="text-xs text-zane-muted">{{ postMeta(post) }}</span>
            <strong class="mt-2 block text-base">{{ post.title }}</strong>
            <span class="mt-2 block text-sm leading-6 text-zane-muted">{{ post.summary }}</span>
          </NuxtLink>
        </aside>

        <article v-if="selectedPost" class="surface p-6 md:p-8">
          <div class="mb-6 border-b border-zane-line pb-6">
            <div class="mb-3 flex flex-wrap gap-2">
              <span v-for="tag in selectedPost.tags" :key="tag.id" class="tag">{{ tag.name }}</span>
            </div>
            <h2 class="text-3xl font-semibold">{{ selectedPost.title }}</h2>
            <p class="mt-3 max-w-2xl leading-7 text-zane-muted">{{ selectedPost.summary }}</p>
          </div>
          <div v-if="isReadingLoading" class="text-zane-muted">正在加载文章详情...</div>
          <div v-else-if="readingError" class="rounded-md border border-red-200 bg-red-50 p-4 text-red-700">{{ readingError }}</div>
          <div v-else-if="selectedPost.requiresLogin" class="notice">这篇文章需要登录后阅读。</div>
          <div v-else-if="selectedPost.html" class="article-body" v-html="selectedPost.html" />
          <NuxtLink :to="`/blog/${selectedPost.slug}`" class="mt-8 inline-flex rounded-md border border-zane-line px-4 py-2 text-sm">
            打开阅读页
          </NuxtLink>
        </article>
      </section>

      <section class="space-y-4">
        <div class="section-heading">
          <h2>动态</h2>
          <NuxtLink to="/moments">时间轴</NuxtLink>
        </div>
        <div class="surface divide-y divide-zane-line">
          <article v-for="moment in visibleMoments" :key="moment.id" class="grid gap-3 p-5 md:grid-cols-[120px_minmax(0,1fr)]">
            <div class="text-sm text-zane-muted">
              <span v-if="moment.isPinned" class="mb-2 inline-block rounded border border-amber-200 px-2 py-1 text-xs text-amber-700">置顶</span>
              <div>{{ formatDate(moment.publishedAt) }}</div>
            </div>
            <div>
              <img v-if="momentImageUrl(moment)" :src="momentImageUrl(moment)" :alt="stripHtml(moment.html)" class="home-moment-image">
              <div class="moment-body" v-html="moment.html" />
              <p class="sr-only">{{ stripHtml(moment.html) }}</p>
            </div>
          </article>
          <p v-if="visibleMoments.length === 0" class="p-5 text-zane-muted">暂无动态。</p>
        </div>
      </section>
    </div>
  </main>
</template>
