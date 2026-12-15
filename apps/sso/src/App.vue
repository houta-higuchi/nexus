<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';

const params = new URLSearchParams(window.location.search);
const returnTo = (params.get('return_to') ?? '').trim();
const errorCode = params.get('error');

const ERROR_MESSAGES: Record<string, string> = {
  oauth_failed: '登录授权失败，请重新输入账号密码后重试。',
  session_expired: '登录会话已过期，请重新输入账号密码。',
};

const initialError = errorCode
  ? (ERROR_MESSAGES[errorCode] ?? '登录状态异常，请重新登录。')
  : '';

const username = ref('');
const password = ref('');
const loading = ref(false);
const errorMessage = ref(initialError);

const returnToInvalid = computed(() => !returnTo);
const canSubmit = computed(
  () =>
    !returnToInvalid.value &&
    !loading.value &&
    username.value.trim().length > 0 &&
    password.value.length > 0,
);

onMounted(() => {
  // 清理 error 参数，避免刷新后重复提示；保留 return_to 等其他查询参数
  if (errorCode) {
    const url = new URL(window.location.href);
    url.searchParams.delete('error');
    window.history.replaceState(
      window.history.state,
      '',
      `${url.pathname}${url.search}${url.hash}`,
    );
  }
});

function resolveLoginEndpoint(): string {
  const apiBase = (import.meta.env.VITE_IAM_API_BASE || '/api')
    .trim()
    .replace(/\/+$/, '');
  return apiBase === '/api' ? '/api/auth/login' : `${apiBase}/auth/login`;
}

interface LoginResponse {
  code?: number;
  data?: {
    redirectUrl?: unknown;
  };
  message?: string;
}

async function onSubmit() {
  if (!canSubmit.value) {
    return;
  }
  errorMessage.value = '';
  loading.value = true;
  try {
    const response = await fetch(resolveLoginEndpoint(), {
      body: JSON.stringify({
        password: password.value,
        returnTo,
        username: username.value.trim(),
      }),
      credentials: 'include',
      headers: {
        'Content-Type': 'application/json',
      },
      method: 'POST',
    });
    const payload = (await response
      .json()
      .catch(() => null)) as LoginResponse | null;
    const message =
      typeof payload?.message === 'string' && payload.message.trim().length > 0
        ? payload.message
        : '';
    if (response.status !== 200) {
      errorMessage.value =
        message ||
        (response.status === 401
          ? '用户名或密码错误，请重试。'
          : '登录失败，请稍后重试。');
      return;
    }
    const redirectUrl = payload?.data?.redirectUrl;
    if (payload?.code !== 0 || typeof redirectUrl !== 'string' || !redirectUrl) {
      errorMessage.value = message || '登录响应异常，请稍后重试。';
      return;
    }
    // 仅执行服务端返回的授权端点地址，前端不拼接任何令牌
    window.location.replace(redirectUrl);
  } catch {
    errorMessage.value = '网络异常，无法连接登录服务，请稍后重试。';
  } finally {
    loading.value = false;
  }
}
</script>

<template>
  <main class="login-page">
    <section class="login-card">
      <header class="brand">
        <div class="brand-mark">N</div>
        <div>
          <h1 class="brand-title">Nexus 统一登录</h1>
          <p class="brand-subtitle">IAM · 文件平台</p>
        </div>
      </header>

      <p v-if="returnToInvalid" class="alert" role="alert">
        缺少或无法识别 return_to 参数，请从业务系统重新进入统一登录页。
      </p>
      <p v-if="errorMessage" class="alert" role="alert">{{ errorMessage }}</p>

      <form class="login-form" @submit.prevent="onSubmit">
        <label class="field">
          <span class="field-label">用户名</span>
          <input
            v-model="username"
            autocomplete="username"
            :disabled="loading || returnToInvalid"
            name="username"
            placeholder="请输入用户名"
            type="text"
          />
        </label>
        <label class="field">
          <span class="field-label">密码</span>
          <input
            v-model="password"
            autocomplete="current-password"
            :disabled="loading || returnToInvalid"
            name="password"
            placeholder="请输入密码"
            type="password"
          />
        </label>
        <button class="submit" :disabled="!canSubmit" type="submit">
          {{ loading ? '登录中…' : '登 录' }}
        </button>
      </form>
    </section>

    <footer class="page-footer">
      Nexus 通用 SSO 登录页
    </footer>
  </main>
</template>
