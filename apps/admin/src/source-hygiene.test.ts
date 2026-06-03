import { readdirSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, test } from "vitest";

describe("admin source hygiene", () => {
  test("keeps generated JavaScript artifacts out of src", () => {
    const srcDir = join(import.meta.dirname);
    const generatedArtifacts = readdirSync(srcDir)
      .filter((name) => name.endsWith(".js") || name.endsWith(".js.map"));

    expect(generatedArtifacts).toEqual([]);
  });
});
