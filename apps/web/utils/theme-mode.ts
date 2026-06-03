export type ThemeMode = "system" | "light" | "dark";
export type ResolvedTheme = "light" | "dark";

export function resolveThemeMode(mode: ThemeMode, prefersDark: boolean): ResolvedTheme {
  if (mode === "system") {
    return prefersDark ? "dark" : "light";
  }

  return mode;
}

export function nextThemeMode(mode: ThemeMode): ThemeMode {
  if (mode === "system") {
    return "light";
  }

  return mode === "light" ? "dark" : "system";
}

export function themeModeLabel(mode: ThemeMode) {
  return {
    system: "跟随系统",
    light: "浅色",
    dark: "深色"
  }[mode];
}
