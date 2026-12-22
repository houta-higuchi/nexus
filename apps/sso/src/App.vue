<script setup lang="ts">
import { onMounted, ref } from 'vue';

const query = new URLSearchParams(location.search);
const returnUrl = query.get('returnUrl');
const context = ref<{ name: string; icon: string; csrfToken: string }>();
const error = ref('');
const busy = ref(false);
const visible = ref(false);
const userName = ref('');
const password = ref('');
const unavailable = '认证服务暂不可用，请重试';

async function load() {
  if (busy.value) return;
  busy.value = true;
  error.value = '';
  try {
    const params = returnUrl === null ? '' : '?' + new URLSearchParams({ returnUrl });
    const response = await fetch('/auth/context' + params, { cache: 'no-store' });
    if (response.status === 400) error.value = '应用不可用或登录请求无效';
    else if (!response.ok) error.value = unavailable;
    else context.value = await response.json();
  } catch {
    error.value = unavailable;
  } finally {
    busy.value = false;
  }
}

async function login() {
  if (busy.value || !context.value) return;
  busy.value = true;
  error.value = '';
  try {
    const response = await fetch('/auth/login', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': context.value.csrfToken },
      body: JSON.stringify({ userName: userName.value, password: password.value, returnUrl }),
    });
    if (response.ok) {
      const { redirectUri } = await response.json();
      if (redirectUri === '/' || redirectUri.startsWith('/connect/authorize?')) {
        location.replace(redirectUri);
        return;
      }
    }
    error.value = ({
      400: '登录请求已失效，请刷新页面',
      401: '用户名或密码错误',
      403: '403 无权访问此应用',
      409: '需继续完成身份验证',
    } as Record<number, string>)[response.status] ?? unavailable;
  } catch {
    error.value = unavailable;
  }
  busy.value = false;
}
onMounted(load);
</script>

<template>
  <main>
    <header>
      <strong>NEXUS</strong>
      <div v-if="context" class="identity">
        <img :src="context.icon" alt="应用图标" width="52" height="52" />
        <h1>{{ context.name }}</h1>
      </div>
    </header>
    <section>
      <h2>统一登录</h2>
      <p v-if="error" role="alert">{{ error }}</p>
      <a v-if="error.startsWith('403 ')" href="/">返回门户</a>
      <form v-if="context" @submit.prevent="login">
        <label for="username">用户名</label>
        <input id="username" v-model="userName" name="username" autocomplete="username" required maxlength="256" />
        <label for="password">密码</label>
        <div class="password">
          <input id="password" v-model="password" name="password" autocomplete="current-password"
            :type="visible ? 'text' : 'password'" required maxlength="128" />
          <button type="button" @click="visible = !visible">{{ visible ? '隐藏' : '显示' }}</button>
        </div>
        <button type="submit" :disabled="busy">{{ busy ? '登录中…' : '登录' }}</button>
        <small>忘记密码？请联系管理员。</small>
      </form>
      <button v-else-if="error === unavailable" @click="load">重试</button>
    </section>
  </main>
</template>
