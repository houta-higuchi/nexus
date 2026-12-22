<script setup lang="ts">
import { onMounted, ref } from 'vue';

const props = defineProps<{ csrf: string }>();
type Device = { id: string; device: string; current: boolean; createdAt: string; lastActivityAt: string };
const items = ref<Device[]>([]);
const page = ref(1);
const total = ref(0);
const busy = ref(false);
const error = ref('');

async function load(number = 1, end?: string) {
  if (busy.value) return;
  busy.value = true;
  error.value = '';
  const url = '/auth/profile/devices';
  try {
    if (end) {
      const result = await fetch(url + '/' + end + '/logout', {
        method: 'POST', headers: { 'X-CSRF-TOKEN': props.csrf },
      });
      if (result.status === 401) return location.replace('/login');
      if (!result.ok && result.status !== 404) throw new Error();
    }
    const response = await fetch(url + '?page=' + number, { cache: 'no-store' });
    if (response.status === 401) return location.replace('/login');
    if (!response.ok) throw new Error();
    const data = await response.json();
    items.value = data.items;
    total.value = data.total;
    page.value = number;
  } catch {
    error.value = '操作失败，请刷新设备列表后重试';
  } finally {
    busy.value = false;
  }
}
onMounted(() => load());
</script>

<template>
  <div class="devices">
    <h2>在线设备</h2>
    <div v-for="item in items" :key="item.id" class="device">
      <div>
        <strong>{{ item.device }}</strong>
        <div>登录时间 {{ new Date(item.createdAt).toLocaleString() }}</div>
        <div>最近活动 {{ new Date(item.lastActivityAt).toLocaleString() }}</div>
      </div>
      <strong v-if="item.current">当前设备</strong>
      <button v-else :disabled="busy" @click="load(items.length === 1 ? 1 : page, item.id)">退出此设备</button>
    </div>
    <p v-if="error" role="alert">{{ error }}</p>
    <button v-if="page > 1" :disabled="busy" @click="load(page - 1)">上一页</button>
    <button :disabled="busy" @click="load()">刷新设备列表</button>
    <button v-if="page * 20 < total" :disabled="busy" @click="load(page + 1)">下一页</button>
  </div>
</template>

<style scoped>
.devices { grid-column: 1/-1 }
.device { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 12px; padding: 16px 0; border-top: 1px solid #ddd; font-size: .9rem }
</style>
