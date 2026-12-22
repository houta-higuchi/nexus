<script setup lang="ts">
import { onMounted, ref } from 'vue';

interface Login {
  time: string;
  application: string;
  device: string;
  ip: string | null;
  result: string;
}

const rows = ref<Login[]>();
const failed = ref(false);

async function load() {
  failed.value = false;
  try {
    const response = await fetch('/auth/profile/logins', { cache: 'no-store' });
    if (!response.ok) throw new Error();
    rows.value = await response.json();
  } catch {
    failed.value = true;
  }
}
onMounted(load);
</script>

<template>
  <div class="recent">
    <h2>近期登录</h2>
    <button v-if="failed" @click="load">加载失败，点击重试</button>
    <p v-else-if="!rows">正在加载</p>
    <p v-else-if="!rows.length">暂无登录记录</p>
    <table v-else>
      <thead><tr><th>时间</th><th>应用</th><th>设备</th><th>IP</th><th>结果</th></tr></thead>
      <tbody>
        <tr v-for="(row, index) in rows" :key="index">
          <td>{{ new Date(row.time).toLocaleString() }}</td>
          <td>{{ row.application }}</td><td>{{ row.device }}</td>
          <td>{{ row.ip || '未知' }}</td><td>{{ row.result }}</td>
        </tr>
      </tbody>
    </table>
  </div>
</template>

<style scoped>
.recent { grid-column: 1 / -1; overflow: auto }
table { width: 100%; text-align: left; white-space: nowrap; border-collapse: collapse }
th, td { padding: 12px; border-bottom: 1px solid #8883 }
</style>
