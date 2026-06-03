import { describe, expect, test } from "vitest";
import { getAdminManualChunk } from "./admin-build";

describe("admin build chunking", () => {
  test("splits heavy admin dependencies into stable chunks", () => {
    expect(getAdminManualChunk("/repo/node_modules/element-plus/es/index.mjs")).toBe("vendor-element-plus");
    expect(getAdminManualChunk("/repo/node_modules/@element-plus/icons-vue/dist/index.js")).toBe(
      "vendor-element-icons"
    );
    expect(getAdminManualChunk("/repo/node_modules/element-plus/es/components/table/index.mjs")).toBe(
      "vendor-element-plus"
    );
    expect(getAdminManualChunk("/repo/node_modules/md-editor-v3/lib/index.mjs")).toBe("vendor-markdown-editor");
    expect(getAdminManualChunk("/repo/node_modules/codemirror/mode/javascript/javascript.js")).toBe(
      "vendor-codemirror-mode-javascript"
    );
    expect(getAdminManualChunk("/repo/node_modules/codemirror/lib/codemirror.js")).toBe("vendor-codemirror-core");
    expect(getAdminManualChunk("/repo/node_modules/@codemirror/view/dist/index.js")).toBe("vendor-codemirror-view");
    expect(getAdminManualChunk("/repo/node_modules/@vueuse/core/index.mjs")).toBe("vendor-vueuse");
    expect(getAdminManualChunk("/repo/node_modules/vue/dist/vue.runtime.esm-bundler.js")).toBe("vendor-vue");
    expect(getAdminManualChunk("/repo/node_modules/lodash-es/lodash.js")).toBe("vendor-lodash-es");
    expect(getAdminManualChunk("/repo/node_modules/lodash-unified/index.js")).toBe("vendor-lodash-es");
    expect(getAdminManualChunk("/repo/node_modules/@popperjs/core/lib/index.js")).toBe("vendor-popperjs-core");
  });
});
