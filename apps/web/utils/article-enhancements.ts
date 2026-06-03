export type ArticleHeading = {
  id: string;
  level: 2 | 3;
  text: string;
};

const headingPattern = /<h([23])(?:\s[^>]*)?>(.*?)<\/h\1>/gis;
const codeBlockPattern = /<pre(?:\s[^>]*)?><code(?:\s[^>]*)?>([\s\S]*?)<\/code><\/pre>/gi;

export function extractArticleHeadings(html: string): ArticleHeading[] {
  const seen = new Map<string, number>();
  const headings: ArticleHeading[] = [];

  for (const match of html.matchAll(headingPattern)) {
    const text = stripTags(match[2]).trim();
    if (!text) {
      continue;
    }

    const baseId = slugify(text);
    const nextCount = (seen.get(baseId) ?? 0) + 1;
    seen.set(baseId, nextCount);

    headings.push({
      id: nextCount === 1 ? baseId : `${baseId}-${nextCount}`,
      level: Number(match[1]) as 2 | 3,
      text
    });
  }

  return headings;
}

export function prepareArticleHtml(html: string) {
  const headings = extractArticleHeadings(html);
  let headingIndex = 0;
  const htmlWithAnchors = html.replace(headingPattern, (full, level: string, content: string) => {
    const heading = headings[headingIndex++];
    if (!heading) {
      return full;
    }

    return `<h${level} id="${heading.id}">${content}<a class="heading-anchor" href="#${heading.id}" aria-label="复制标题链接">#</a></h${level}>`;
  });

  return {
    headings,
    html: prepareCodeBlocks(htmlWithAnchors)
  };
}

export function prepareCodeBlocks(html: string) {
  return html.replace(codeBlockPattern, (_full, encodedCode: string) => {
    const code = decodeHtml(encodedCode).replace(/\r\n/g, "\n");
    const lines = code.split("\n");
    const renderedLines = lines
      .map((line, index) => {
        return `<span class="code-line"><span class="code-line-number">${index + 1}</span><span class="code-line-content">${escapeHtml(line) || " "}</span></span>`;
      })
      .join("");

    return `<div class="code-block" data-code-block data-copy-text="${escapeAttribute(code)}"><button class="code-copy-button" type="button" data-copy-code>复制</button><pre><code>${renderedLines}</code></pre></div>`;
  });
}

function slugify(value: string) {
  const normalized = value
    .trim()
    .toLowerCase()
    .replace(/&/g, " ")
    .replace(/[^\p{L}\p{N}]+/gu, "-")
    .replace(/^-+|-+$/g, "");

  return normalized || "section";
}

function stripTags(value: string) {
  return decodeHtml(value.replace(/<[^>]*>/g, ""));
}

function decodeHtml(value: string) {
  return value
    .replace(/&#10;/g, "\n")
    .replace(/&#xA;/gi, "\n")
    .replace(/&lt;/g, "<")
    .replace(/&gt;/g, ">")
    .replace(/&quot;/g, "\"")
    .replace(/&#39;/g, "'")
    .replace(/&amp;/g, "&");
}

function escapeHtml(value: string) {
  return value
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;");
}

function escapeAttribute(value: string) {
  return escapeHtml(value)
    .replace(/"/g, "&quot;")
    .replace(/\n/g, "&#10;");
}
