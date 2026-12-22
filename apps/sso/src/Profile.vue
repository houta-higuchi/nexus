<script setup lang="ts">
import { onMounted, ref } from 'vue';
import Devices from "./Devices.vue";
import RecentLogins from './RecentLogins.vue';

type Profile = {
  userName: string;
  name: string | null;
  email: string | null;
  phoneNumber: string | null;
  csrfToken: string;
};
const password = ref('');
const newPassword = ref('');
const profile = ref<Profile>();
const error = ref('');
const message = ref('');
const busy = ref(false);
const deviceVersion = ref(0);

async function request(path = '', body?: object) {
  if (busy.value) return;
  busy.value = true;
  error.value = message.value = '';
  try {
    const response = await fetch('/auth/profile' + path, body ? {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': profile.value!.csrfToken },
      body: JSON.stringify(body),
    } : { cache: 'no-store' });
    if (response.status === 401) location.replace('/login');
    else if (response.status === 409) error.value = '邮箱或手机号已被使用';
    else if (response.status === 412) error.value = '资料有变更，请刷新后重试';
    else if (response.status === 400) error.value = path
      ? '请检查当前密码，并设置符合要求且不同的新密码'
      : '请检查姓名、邮箱和手机号';
    else if (!response.ok) throw new Error();
    else if (!body) profile.value = await response.json();
    else if (path) {
      password.value = newPassword.value = '';
      deviceVersion.value++;
      message.value = '密码已修改，其他设备已退出';
    } else message.value = '资料已保存';
  } catch {
    error.value = '服务暂不可用，请重试';
  } finally {
    busy.value = false;
  }
}

function save() {
  const { name, email, phoneNumber } = profile.value!;
  return request('', { name, email, phoneNumber });
}
function changePassword() {
  return request('/password', { password: password.value, newPassword: newPassword.value });
}
onMounted(() => request());
</script>

<template>
  <main>
    <header>
      <strong>NEXUS</strong>
      <h1>个人中心</h1>
      <a href="/">返回门户</a>
    </header>
    <section>
      <form v-if="profile" @submit.prevent="save">
        <h2>个人资料</h2>
        <small>用户名 {{ profile.userName }}</small>
        <label>姓名<input v-model.trim="profile.name" autocomplete="name" required maxlength="64" /></label>
        <label>邮箱<input v-model.trim="profile.email" type="email" autocomplete="email" maxlength="256" /></label>
        <label>手机号<input v-model.trim="profile.phoneNumber" type="tel" autocomplete="tel" maxlength="16" /></label>
        <button :disabled="busy" type="submit">保存资料</button>
      </form>
      <button v-else :disabled="busy" @click="request()">{{ busy ? '正在加载' : '重试' }}</button>
      <form v-if="profile" @submit.prevent="changePassword">
        <h2>账号安全</h2>
        <small>使用 15～128 个字符，避免常见弱密码。修改后其他设备将退出登录。</small>
        <input type="hidden" autocomplete="username" :value="profile.userName" />
        <label>当前密码<input v-model="password" type="password" autocomplete="current-password" required /></label>
        <label>新密码<input v-model="newPassword" type="password" autocomplete="new-password" required minlength="15" maxlength="128" /></label>
        <button :disabled="busy" type="submit">修改密码</button>
      </form>
      <Devices v-if="profile" :key="deviceVersion" :csrf="profile.csrfToken" />
      <p v-if="error" role="alert">{{ error }}</p>
      <p v-if="message" role="status">{{ message }}</p>
      <RecentLogins v-if="profile" />
    </section>
  </main>
</template>

<style scoped>
main { grid-template-columns: minmax(0, 1fr) }
header { flex-direction: row; align-items: center; padding: 24px clamp(24px, 4vw, 48px); gap: 12px; flex-wrap: wrap }
h1 { font-size: 1.35rem; margin-right: auto }
a { color: inherit }
section { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 300px), 1fr)); gap: 32px; padding: clamp(24px, 4vw, 48px) }
h2 { margin-bottom: 0 }
form { grid-template-rows: auto 1fr; min-width: 0 }
small { overflow-wrap: anywhere }
input { margin-top: 4px }
p { grid-column: 1/-1; margin: 0 }
</style>
