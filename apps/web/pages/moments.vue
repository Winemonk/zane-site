<script setup lang="ts">
import type { Moment } from "~/types/public";
import { buildMomentTimeline, hasHighlightedMoment, isHighlightedMoment } from "~/utils/moment-timeline";
import { formatDate, loadMoments, mediaUrl, stripHtml } from "~/utils/public-content";

const route = useRoute();
const moments = ref<Moment[]>([]);
const isLoading = ref(true);
const error = ref("");
const unavailableNotice = ref("");

const timeline = computed(() => buildMomentTimeline(moments.value));
const highlightedId = computed(() => route.query.highlight);
const latestMoment = computed(() => moments.value[0] ?? null);

function monthLabel(month: string) {
  const [year, value] = month.split("-");
  return `${year} 年 ${Number(value)} 月`;
}

function isHighlighted(id: string) {
  return isHighlightedMoment(id, highlightedId.value);
}

function momentImageUrl(moment: Moment) {
  return mediaUrl(moment.image);
}

onMounted(async () => {
  try {
    moments.value = await loadMoments();
    await nextTick();
    if (typeof highlightedId.value === "string") {
      if (hasHighlightedMoment(moments.value, highlightedId.value)) {
        document.getElementById(`moment-${highlightedId.value}`)?.scrollIntoView({ block: "center" });
      } else {
        unavailableNotice.value = "内容已不可用";
      }
    }
  } catch (err) {
    error.value = err instanceof Error ? err.message : "动态加载失败";
  } finally {
    isLoading.value = false;
  }
});
</script>

<template>
  <main class="mx-auto max-w-6xl px-5 py-8">
    <div class="archive-hero">
      <div>
        <p>Moments</p>
        <h1>动态</h1>
        <span>短内容时间轴，记录随笔之外的轻量更新。通知跳转会自动定位并高亮对应动态。</span>
      </div>
      <dl>
        <div>
          <dt>动态</dt>
          <dd>{{ moments.length }}</dd>
        </div>
        <div>
          <dt>置顶</dt>
          <dd>{{ timeline.pinned.length }}</dd>
        </div>
        <div>
          <dt>最近</dt>
          <dd>{{ latestMoment ? formatDate(latestMoment.publishedAt).slice(5) : "-" }}</dd>
        </div>
      </dl>
    </div>

    <div v-if="isLoading" class="surface mt-6 p-6 text-zane-muted">正在加载动态...</div>
    <div v-else-if="error" class="surface mt-6 border-red-200 bg-red-50 p-6 text-red-700">{{ error }}</div>

    <template v-else>
      <div v-if="unavailableNotice" class="surface mt-6 border-amber-200 bg-amber-50 p-4 text-sm text-amber-800">
        {{ unavailableNotice }}
      </div>
      <section v-if="timeline.pinned.length" class="mt-6">
        <div class="section-heading">
          <h2>置顶</h2>
          <span>{{ timeline.pinned.length }} 条</span>
        </div>
        <div class="grid gap-3 md:grid-cols-2">
          <article
            v-for="moment in timeline.pinned"
            :id="`moment-${moment.id}`"
            :key="moment.id"
            :class="['moment-card pinned-moment', isHighlighted(moment.id) ? 'moment-highlight' : '']"
          >
            <div class="flex items-center justify-between gap-3 text-sm text-zane-muted">
              <span class="rounded border border-amber-200 bg-amber-50 px-2 py-1 text-xs text-amber-700">置顶</span>
              <time>{{ formatDate(moment.publishedAt) }}</time>
            </div>
            <img v-if="momentImageUrl(moment)" :src="momentImageUrl(moment)" :alt="stripHtml(moment.html)" class="moment-image">
            <div class="moment-body mt-4" v-html="moment.html" />
            <p class="sr-only">{{ stripHtml(moment.html) }}</p>
          </article>
        </div>
      </section>

      <section class="moment-timeline mt-6">
        <section v-for="group in timeline.groups" :key="group.month" class="moment-month">
          <h2>{{ monthLabel(group.month) }}</h2>
          <div class="grid gap-3">
            <article
              v-for="moment in group.items"
              :id="`moment-${moment.id}`"
              :key="moment.id"
              :class="['moment-card', isHighlighted(moment.id) ? 'moment-highlight' : '']"
            >
              <time>{{ formatDate(moment.publishedAt) }}</time>
              <img v-if="momentImageUrl(moment)" :src="momentImageUrl(moment)" :alt="stripHtml(moment.html)" class="moment-image">
              <div class="moment-body mt-3" v-html="moment.html" />
              <p class="sr-only">{{ stripHtml(moment.html) }}</p>
            </article>
          </div>
        </section>
        <p v-if="moments.length === 0" class="surface p-6 text-zane-muted">暂无动态。</p>
      </section>
    </template>
  </main>
</template>
