<script setup lang="ts">
import type { ReaderUser } from "~/types/public";

const route = useRoute();
const router = useRouter();
const { requestEmailCode, loginWithEmailCode, isLoggedIn, user } = useReaderAuth();

const email = ref("");
const code = ref("");
const isSending = ref(false);
const isLoggingIn = ref(false);
const message = ref("");
const error = ref("");
const debugCode = ref("");
const restrictedUser = ref<ReaderUser | null>(null);

async function sendCode() {
  error.value = "";
  message.value = "";
  debugCode.value = "";
  restrictedUser.value = null;
  isSending.value = true;

  try {
    const payload = await requestEmailCode(email.value);
    message.value = `验证码已发送，${new Date(payload.expiresAt).toLocaleTimeString("zh-CN", { hour: "2-digit", minute: "2-digit" })} 前有效。`;
    debugCode.value = payload.debugCode ?? "";
  } catch (err) {
    error.value = err instanceof Error ? err.message : "验证码发送失败";
  } finally {
    isSending.value = false;
  }
}

async function login() {
  error.value = "";
  message.value = "";
  restrictedUser.value = null;
  isLoggingIn.value = true;

  try {
    const payload = await loginWithEmailCode(email.value, code.value);
    if (payload.accountRestricted) {
      restrictedUser.value = payload.user;
      code.value = "";
      return;
    }

    const redirect = typeof route.query.redirect === "string" ? route.query.redirect : "/account";
    await router.push(redirect);
  } catch (err) {
    error.value = err instanceof Error ? err.message : "登录失败";
  } finally {
    isLoggingIn.value = false;
  }
}
</script>

<template>
  <main class="mx-auto grid max-w-3xl px-5 py-10">
    <section class="surface p-6 md:p-8">
      <div class="page-title">
        <p>Account</p>
        <h1>登录</h1>
        <span>使用邮箱验证码登录后，可以发表评论、查看审核状态，并管理通知偏好。</span>
      </div>

      <div v-if="isLoggedIn" class="notice">
        当前已登录：{{ user?.nickname }}
        <NuxtLink to="/account" class="ml-2 underline">进入账号页</NuxtLink>
      </div>

      <form v-else class="grid gap-4" @submit.prevent="login">
        <label class="grid gap-2">
          <span class="text-sm text-zane-muted">邮箱</span>
          <input v-model="email" class="min-h-12 rounded-md border border-zane-line px-3 outline-none focus:border-slate-500" autocomplete="email" type="email">
        </label>

        <div class="grid gap-2 sm:grid-cols-[1fr_auto]">
          <label class="grid gap-2">
            <span class="text-sm text-zane-muted">验证码</span>
            <input v-model="code" class="min-h-12 rounded-md border border-zane-line px-3 outline-none focus:border-slate-500" inputmode="numeric" maxlength="6">
          </label>
          <button
            class="self-end rounded-md border border-zane-line px-4 py-3 text-sm text-zane-muted transition hover:text-zane-text disabled:opacity-60"
            :disabled="isSending || !email"
            type="button"
            @click="sendCode"
          >
            {{ isSending ? "发送中..." : "获取验证码" }}
          </button>
        </div>

        <div v-if="message" class="rounded-md border border-emerald-200 bg-emerald-50 p-3 text-sm text-emerald-700">{{ message }}</div>
        <div v-if="debugCode" class="rounded-md border border-amber-200 bg-amber-50 p-3 text-sm text-amber-700">
          开发环境验证码：{{ debugCode }}
        </div>
        <div v-if="restrictedUser" class="rounded-md border border-amber-200 bg-amber-50 p-4 text-sm text-amber-800">
          <strong class="block">账号受限</strong>
          <span class="mt-1 block">账号「{{ restrictedUser.nickname }}」当前已被封禁，只能查看受限提示，不能评论、点赞、收藏或修改资料。</span>
        </div>
        <div v-if="error" class="rounded-md border border-red-200 bg-red-50 p-3 text-sm text-red-700">{{ error }}</div>

        <button class="rounded-md bg-zane-text px-4 py-3 text-sm font-medium text-white disabled:opacity-60" :disabled="isLoggingIn || !email || code.length !== 6" type="submit">
          {{ isLoggingIn ? "登录中..." : "登录" }}
        </button>
      </form>
    </section>
  </main>
</template>
