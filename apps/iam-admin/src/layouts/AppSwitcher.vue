<script setup lang="ts">
import { ref } from 'vue';

const apps = ref<{ code: string; home: string; name: string }[]>([]);
const status = ref('');
let request = 0;

async function refresh(event: Event) {
  if (!(event.target as HTMLDetailsElement).open) return;
  const current = ++request;
  apps.value = [];
  status.value = '正在加载…';
  try {
    const list: typeof apps.value = [];
    for (let page = 1; ; page++) {
      const response = await fetch(`/bff/user/apps?page=${page}`, { cache: 'no-store' });
      if (current !== request) return;
      if (!response.ok) throw new Error();
      const batch = await response.json();
      list.push(...batch);
      if (batch.length < 50) break;
    }
    if (current === request) {
      apps.value = list;
      status.value = '';
    }
  } catch {
    if (current === request) status.value = '应用加载失败，请重新打开';
  }
}
</script>

<template>
  <details class="relative mr-3" @toggle="refresh" @keydown.esc="($event.currentTarget as HTMLDetailsElement).open = false">
    <summary role="button" class="cursor-pointer whitespace-nowrap">切换应用</summary>
    <nav aria-label="应用列表" class="bg-background absolute right-0 top-full z-50 mt-3 grid max-h-80 w-48 overflow-auto rounded-lg border p-2 shadow-lg">
      <span v-if="status" role="status" class="p-2">{{ status }}</span>
      <a v-for="app in apps" :key="app.code" :href="app.home" class="hover:bg-accent break-all rounded p-2">
        {{ app.name }}
      </a>
      <a href="/bff/portal" class="hover:bg-accent border-t p-2">全部应用</a>
    </nav>
  </details>
</template>
