<script setup lang="ts">
import Portal from './Portal.vue';
import { onMounted, ref } from 'vue';

const query = new URLSearchParams(location.search);
const returnUrl = query.get('returnUrl');
const apps = ref<{ code: string; name: string; home: string; icon?: string }[]>();
const context = ref<{ name: string; icon: string; csrfToken: string }>();
const error = ref('');
const busy = ref(false);
const visible = ref(false);
const userName = ref('');
const password = ref('');
const step = ref<'login' | 'password'>('login');
const newPassword = ref('');
const unavailable = '认证服务暂不可用，请重试';

async function load() {
  if (busy.value) return;
  busy.value = true;
  error.value = '';
  try {
    if (location.pathname === '/' && returnUrl === null) {
      const items: NonNullable<typeof apps.value> = [];
      for (let page = 1; ; page++) {
        const portal = await fetch(`/auth/apps?page=${page}`, { cache: 'no-store' });
        if (portal.status === 401) break;
        if (!portal.ok) throw new Error();
        const batch = await portal.json();
        items.push(...batch);
        if (batch.length < 50) {
          apps.value = items;
          return;
        }
      }
    }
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
      body: JSON.stringify({ userName: userName.value, password: password.value, returnUrl,
        newPassword: newPassword.value || undefined }),
    });
    if (response.status === 409) {
      const challenge = await response.json();
      newPassword.value = '';
      step.value = 'password';
      if (challenge.invalid) error.value = '请更换密码，避免旧密码或常见弱密码';
      busy.value = false;
      return;
    }
    if (response.status === 401) {
      step.value = 'login';
      password.value = newPassword.value = '';
    }
    if (response.ok) {
      const { redirectUri } = await response.json();
      if (redirectUri === '/' || redirectUri.startsWith('/connect/authorize?')) {
        password.value = newPassword.value = '';
        location.replace(redirectUri);
        return;
      }
    }
    error.value = ({
      400: '登录请求已失效，请刷新页面',
      401: '用户名或密码错误',
      403: '403 无权访问此应用',
    } as Record<number, string>)[response.status] ?? unavailable;
  } catch {
    error.value = unavailable;
  }
  busy.value = false;
}
onMounted(load);
</script>

<template>
  <Portal v-if="apps" :apps="apps" />
  <main v-else>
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
        <template v-if="step === 'login'">
          <label for="username">用户名</label>
          <input id="username" v-model="userName" name="username" autocomplete="username" required maxlength="256" />
          <label for="password">密码</label>
          <div class="password">
            <input id="password" v-model="password" name="password" autocomplete="current-password"
              :type="visible ? 'text' : 'password'" required maxlength="128" />
            <button type="button" @click="visible = !visible">{{ visible ? '隐藏' : '显示' }}</button>
          </div>
        </template>
        <template v-else>
          <label for="new-password">新密码</label>
          <small>首次登录或重置后需更换密码，请输入 15～128 个字符。</small>
          <input id="new-password" v-model="newPassword" type="password" autocomplete="new-password"
            required minlength="15" maxlength="128" />
        </template>
        <button type="submit" :disabled="busy">{{ busy ? '登录中…' : '登录' }}</button>
        <small>忘记密码？请联系管理员。</small>
      </form>
      <button v-else-if="error === unavailable" @click="load">重试</button>
    </section>
  </main>
</template>
