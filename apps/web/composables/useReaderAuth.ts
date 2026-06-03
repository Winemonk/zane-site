import type { EmailCodeResponse, ReaderLoginResponse, ReaderUser } from "~/types/public";

export function useReaderAuth() {
  const accessToken = useState("reader-access-token", () => "");
  const user = useState<ReaderUser | null>("reader-user", () => null);
  const hasTriedRefresh = useState("reader-refresh-tried", () => false);

  const isLoggedIn = computed(() => Boolean(accessToken.value && user.value));

  async function requestEmailCode(email: string) {
    return await $fetch<EmailCodeResponse>("/api/v1/auth/email-codes", {
      method: "POST",
      body: { email, purpose: "Login" }
    });
  }

  async function loginWithEmailCode(email: string, code: string) {
    const payload = await $fetch<ReaderLoginResponse>("/api/v1/auth/email-login", {
      method: "POST",
      body: { email, code }
    });
    if (payload.accountRestricted || !payload.accessToken) {
      accessToken.value = "";
      user.value = null;
      return payload;
    }

    accessToken.value = payload.accessToken;
    user.value = payload.user;
    return payload;
  }

  async function refreshSession() {
    if (hasTriedRefresh.value || accessToken.value) {
      return user.value;
    }

    hasTriedRefresh.value = true;
    try {
      const payload = await $fetch<ReaderLoginResponse>("/api/v1/auth/refresh", {
        method: "POST"
      });
      accessToken.value = payload.accessToken ?? "";
      user.value = payload.user;
      return payload.user;
    } catch {
      accessToken.value = "";
      user.value = null;
      return null;
    }
  }

  async function logout() {
    await $fetch("/api/v1/auth/logout", {
      method: "POST"
    }).catch(() => undefined);
    accessToken.value = "";
    user.value = null;
    hasTriedRefresh.value = true;
  }

  function authHeaders() {
    return accessToken.value ? { Authorization: `Bearer ${accessToken.value}` } : undefined;
  }

  return {
    accessToken,
    user,
    isLoggedIn,
    requestEmailCode,
    loginWithEmailCode,
    refreshSession,
    logout,
    authHeaders
  };
}
