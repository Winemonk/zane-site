<script setup lang="ts">
import type { PublicPage } from "~/types/public";
import { formatDate, stripHtml } from "~/utils/public-content";

const page = ref<PublicPage | null>(null);
const isLoading = ref(true);
const error = ref("");

const intro = computed(() => {
  const text = page.value?.html ? stripHtml(page.value.html) : "";
  return text ? text.slice(0, 160) : "关于页内容可在后台编辑，保存后前台立即生效。";
});

onMounted(async () => {
  try {
    page.value = await $fetch<PublicPage>("/api/v1/pages/about");
  } catch (err) {
    error.value = err instanceof Error ? err.message : "关于页加载失败";
  } finally {
    isLoading.value = false;
  }
});
</script>

<template>
  <main class="mx-auto max-w-6xl px-5 py-8">
    <div v-if="isLoading" class="surface p-6 text-zane-muted">正在加载关于页...</div>
    <div v-else-if="error" class="surface border-red-200 bg-red-50 p-6 text-red-700">{{ error }}</div>

    <template v-else-if="page">
      <section class="about-hero">
        <div>
          <p>About</p>
          <h1>{{ page.title }}</h1>
          <span>{{ intro }}</span>
        </div>
        <aside>
          <strong>wangcaixiaoqiang.com</strong>
          <span>技术教程 / 思考随笔 / 高质量阅读</span>
          <time v-if="page.updatedAt">更新于 {{ formatDate(page.updatedAt) }}</time>
        </aside>
      </section>

      <section class="mt-6 grid gap-6 lg:grid-cols-[220px_minmax(0,1fr)]">
        <aside class="surface h-fit p-5">
          <p class="text-sm font-semibold">页面信息</p>
          <dl class="about-meta mt-4">
            <div>
              <dt>类型</dt>
              <dd>可后台编辑单页</dd>
            </div>
            <div>
              <dt>渲染</dt>
              <dd>安全 Markdown HTML</dd>
            </div>
            <div>
              <dt>SEO</dt>
              <dd>关于页不单独配置</dd>
            </div>
          </dl>
        </aside>

        <article v-if="page.html" class="surface article-body p-6 md:p-10" v-html="page.html" />
        <div v-else class="surface p-6 md:p-10">
          <h2 class="text-2xl font-semibold">关于页尚未发布内容</h2>
          <p class="mt-4 text-lg leading-8 text-zane-muted">
            可以在后台“页面”模块编辑并保存，前台会立即生效。这里会和文章共用 Markdown 渲染能力。
          </p>
        </div>
      </section>
    </template>
  </main>
</template>
