import type { Moment } from "~/types/public";

export type MomentGroup = {
  month: string;
  items: Moment[];
};

export function buildMomentTimeline(moments: Moment[]) {
  const pinned = moments.filter((moment) => moment.isPinned);
  const grouped = new Map<string, Moment[]>();

  for (const moment of moments.filter((item) => !item.isPinned)) {
    const date = new Date(moment.publishedAt);
    const key = `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, "0")}`;
    grouped.set(key, [...(grouped.get(key) ?? []), moment]);
  }

  return {
    pinned,
    groups: [...grouped.entries()].map(([month, items]) => ({ month, items }))
  };
}

export function isHighlightedMoment(momentId: string, highlight?: string | string[]) {
  return Array.isArray(highlight) ? highlight.includes(momentId) : highlight === momentId;
}

export function hasHighlightedMoment(moments: Moment[], highlight?: string | string[]) {
  if (!highlight || (Array.isArray(highlight) && highlight.length === 0)) {
    return true;
  }

  return moments.some((moment) => isHighlightedMoment(moment.id, highlight));
}
