import { describe, expect, test } from "vitest";
import { buildMediaQuery } from "./media-filters";

describe("media filters", () => {
  test("builds query string from active media filters", () => {
    expect(
      buildMediaQuery({
        keyword: " cover ",
        contentType: "image/png",
        referenceState: "Referenced",
        uploadedFrom: "2026-06-01T00:00:00.000Z",
        uploadedTo: ""
      })
    ).toBe("?keyword=cover&contentType=image%2Fpng&referenceState=Referenced&uploadedFrom=2026-06-01T00%3A00%3A00.000Z");
  });

  test("omits empty media filters", () => {
    expect(buildMediaQuery({ keyword: "", contentType: "", referenceState: "", uploadedFrom: "", uploadedTo: "" })).toBe("");
  });
});
