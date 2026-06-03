import { describe, expect, it } from "vitest";
import { buildMomentTimeline, hasHighlightedMoment, isHighlightedMoment } from "./moment-timeline";
import type { Moment } from "~/types/public";

const moments: Moment[] = [
  { id: "pinned", html: "<p>Pinned</p>", isPinned: true, publishedAt: "2026-05-12T00:00:00Z" },
  { id: "may", html: "<p>May</p>", isPinned: false, publishedAt: "2026-05-11T00:00:00Z" },
  { id: "apr", html: "<p>April</p>", isPinned: false, publishedAt: "2026-04-10T00:00:00Z" }
];

describe("moment timeline", () => {
  it("splits pinned moments and groups normal moments by month", () => {
    expect(buildMomentTimeline(moments)).toEqual({
      pinned: [moments[0]],
      groups: [
        { month: "2026-05", items: [moments[1]] },
        { month: "2026-04", items: [moments[2]] }
      ]
    });
  });

  it("detects highlighted moment ids", () => {
    expect(isHighlightedMoment("may", "may")).toBe(true);
    expect(isHighlightedMoment("may", ["may"])).toBe(true);
    expect(isHighlightedMoment("may", "apr")).toBe(false);
  });

  it("detects whether a highlighted moment still exists", () => {
    expect(hasHighlightedMoment(moments, "may")).toBe(true);
    expect(hasHighlightedMoment(moments, "deleted")).toBe(false);
    expect(hasHighlightedMoment(moments, undefined)).toBe(true);
  });
});
