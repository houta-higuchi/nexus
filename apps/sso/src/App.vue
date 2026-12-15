<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';

const params = new URLSearchParams(window.location.search);
const redirectUri = params.get('redirect_uri') ?? '';
const ssoError = params.get('sso_error') === '1';

const username = ref('');
const password = ref('');
const loading = ref(false);
const errorMessage = ref(ssoError ? '登录状态已失效，请重新登录。' : '');

const redirectInvalid = computed(() => !redirectUri);
const canSubmit = computed(
  () =>
    !redirectInvalid.value &&
    !loading.value &&
    username.value.trim().length > 0 &&
    password.value.length > 0,
);

onMounted(() => {
  // 清理 sso_error 标记，避免刷新后重复提示（错误信息已保留在页面上）
  if (ssoError) {
    const url = new URL(window.location.href);
    url.searchParams.delete('sso_error');
    window.history.replaceState(
      window.history.state,
      '',
      `${url.pathname}${url.search}${url.hash}`,
    );
  }
});

async function onSubmit() {
  if (!canSubmit.value) {
    return;
  }
  errorMessage.value = '';
  loading.value = true;
  try {
    const response = await fetch('/api/sso/login', {
      body: JSON.stringify({
        password: password.value,
        redirect_uri: redirectUri,
        username: username.value.trim(),
      }),
      headers: {
        'Content-Type': 'application/json',
      },
      method: 'POST',
    });
    const data = (await response.json().catch(() => ({}))) as {
      error?: string;
      redirectUrl?: string;
    };
    if (!response.ok) {
      errorMessage.value = data.error || '登录失败，请检查账号密码。';
      return;
    }
    if (typeof data.redirectUrl !== 'string' || !data.redirectUrl) {
      errorMessage.value = '登录响应异常，请稍后重试。';
      return;
    }
    // 只执行服务端构造的回跳地址，前端不拼接 token
    window.location.replace(data.redirectUrl);
  } catch {
    errorMessage.value = '服务暂不可用，请确认 SSO 开发服务器运行正常。';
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

      <p v-if="redirectInvalid" class="alert" role="alert">
        缺少或无法识别 redirect_uri 参数，请从业务系统重新进入统一登录页。
      </p>
      <p v-if="errorMessage" class="alert" role="alert">{{ errorMessage }}</p>

      <form class="login-form" @submit.prevent="onSubmit">
        <label class="field">
          <span class="field-label">用户名</span>
          <input
            v-model="username"
            autocomplete="username"
            :disabled="loading || redirectInvalid"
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
            :disabled="loading || redirectInvalid"
            name="password"
            placeholder="请输入密码"
            type="password"
          />
        </label>
        <button class="submit" :disabled="!canSubmit" type="submit">
          {{ loading ? '登录中…' : '登 录' }}
        </button>
      </form>

      <p class="hint">
        开发测试账号：admin / 123456（其余：vben、jack，密码相同）
      </p>
    </section>

    <footer class="page-footer">
      Nexus 通用 SSO 登录页 · 本地开发环境（Mock）
    </footer>
  </main>
</template>
