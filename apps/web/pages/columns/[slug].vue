<script setup lang="ts">
import type { ColumnDetail, PostSummary } from "~/types/public";
import { mediaUrl, postMeta } from "~/utils/public-content";

const route = useRoute();
const column = ref<ColumnDetail | null>(null);
const isLoading = ref(true);
const error = ref("");
const columnCoverUrl = computed(() => mediaUrl(column.value?.cover));

useHead(() => ({
  title: column.value?.title,
  meta: column.value
    ? [
        { name: "description", content: column.value.summary },
        { property: "og:title", content: column.value.title },
        { property: "og:description", content: column.value.summary },
        ...(columnCoverUrl.value ? [{ property: "og:image", content: columnCoverUrl.value }] : [])
      ]
    : []
}));

onMounted(async () => {
  try {
    column.value = await $fetch<ColumnDetail>(`/api/v1/columns/${String(route.params.slug)}`);
  } catch (err) {
    error.value = err instanceof Error ? err.message : "专栏加载失败";
  } finally {
    isLoading.value = false;
  }
});

function postCoverUrl(post: PostSummary) {
  return mediaUrl(post.cover);
}
</script>

<template>
  <main class="mx-auto max-w-6xl px-5 py-8">
    <div v-if="isLoading" class="surface p-6 text-zane-muted">正在加载专栏...</div>
    <div v-else-if="error" class="surface border-red-200 bg-red-50 p-6 text-red-700">{{ error }}</div>
    <div v-else-if="column" class="space-y-6">
      <section class="surface p-6 md:p-8">
        <img v-if="columnCoverUrl" :src="columnCoverUrl" :alt="column.title" class="column-detail-cover">
        <span class="text-xs text-zane-muted">COLUMN</span>
        <h1 class="mt-3 text-3xl font-semibold md:text-5xl">{{ column.title }}</h1>
        <p class="mt-5 max-w-3xl text-lg leading-8 text-zane-muted">{{ column.summary }}</p>
      </section>

      <div v-if="column.requiresLogin" class="notice">这个专栏需要登录后阅读。</div>
      <div v-else class="grid gap-4">
        <NuxtLink v-for="post in column.posts ?? []" :key="post.id" :to="`/blog/${post.slug}`" class="surface p-5 transition hover:border-slate-400">
          <img v-if="postCoverUrl(post)" :src="postCoverUrl(post)" :alt="post.title" class="column-post-cover">
          <p class="text-sm text-zane-muted">{{ postMeta(post) }}</p>
          <h2 class="mt-2 text-2xl font-semibold">{{ post.title }}</h2>
          <p class="mt-3 leading-7 text-zane-muted">{{ post.summary }}</p>
        </NuxtLink>
        <p v-if="(column.posts ?? []).length === 0" class="surface p-6 text-zane-muted">这个专栏还没有已发布文章。</p>
      </div>
    </div>
  </main>
</template>
