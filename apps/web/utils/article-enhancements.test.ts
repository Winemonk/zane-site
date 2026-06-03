import { describe, expect, it } from "vitest";
import { extractArticleHeadings, prepareCodeBlocks } from "./article-enhancements";

describe("article enhancements", () => {
  it("extracts stable heading anchors from article html", () => {
    const html = `
      <h2>Getting Started</h2>
      <p>Intro</p>
      <h3>Copy & Paste</h3>
      <h2>Getting Started</h2>
    `;

    expect(extractArticleHeadings(html)).toEqual([
      { id: "getting-started", level: 2, text: "Getting Started" },
      { id: "copy-paste", level: 3, text: "Copy & Paste" },
      { id: "getting-started-2", level: 2, text: "Getting Started" }
    ]);
  });

  it("adds line numbers and copy metadata to code blocks", () => {
    const html = `<pre><code>const a = 1;\nconsole.log(a);</code></pre>`;

    expect(prepareCodeBlocks(html)).toContain("data-code-block");
    expect(prepareCodeBlocks(html)).toContain("data-copy-text=\"const a = 1;&#10;console.log(a);\"");
    expect(prepareCodeBlocks(html)).toContain("<span class=\"code-line-number\">1</span>");
    expect(prepareCodeBlocks(html)).toContain("<span class=\"code-line-number\">2</span>");
  });
});
