export function getAdminManualChunk(id: string): string | undefined {
  const normalizedId = id.replaceAll("\\", "/");

  if (!normalizedId.includes("node_modules")) {
    return undefined;
  }

  const codemirrorModeMatch = normalizedId.match(/node_modules\/codemirror\/mode\/([^/]+)/);

  if (normalizedId.includes("@element-plus/icons-vue")) {
    return "vendor-element-icons";
  }

  if (normalizedId.includes("element-plus") || normalizedId.includes("@element-plus")) {
    return "vendor-element-plus";
  }

  if (normalizedId.includes("md-editor-v3")) {
    return "vendor-markdown-editor";
  }

  if (codemirrorModeMatch?.[1]) {
    return `vendor-codemirror-mode-${codemirrorModeMatch[1]}`;
  }

  if (normalizedId.includes("node_modules/codemirror/")) {
    return "vendor-codemirror-core";
  }

  const packageName = getNodeModulePackageName(normalizedId);

  if (packageName?.startsWith("@codemirror/")) {
    return `vendor-codemirror-${sanitizeChunkName(packageName.split("/")[1] ?? "core")}`;
  }

  if (normalizedId.includes("node_modules/@vueuse/")) {
    return "vendor-vueuse";
  }

  if (normalizedId.includes("/vue/") || normalizedId.includes("@vue")) {
    return "vendor-vue";
  }

  if (packageName === "lodash-unified") {
    return "vendor-lodash-es";
  }

  if (packageName) {
    return `vendor-${sanitizeChunkName(packageName)}`;
  }

  return "vendor";
}

function getNodeModulePackageName(id: string): string | undefined {
  const nodeModulesMarker = "/node_modules/";
  const packagePath = id.split(nodeModulesMarker).at(-1);
  const segments = packagePath?.split("/").filter(Boolean) ?? [];

  if (segments.length === 0) {
    return undefined;
  }

  if (segments[0]?.startsWith("@")) {
    return segments.length > 1 ? `${segments[0]}/${segments[1]}` : segments[0];
  }

  return segments[0];
}

function sanitizeChunkName(packageName: string): string {
  return packageName.replace(/^@/, "").replaceAll("/", "-").replaceAll(".", "-");
}
