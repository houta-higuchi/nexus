<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { Button, Empty, Result, Spin, Tag } from 'ant-design-vue';
import { Page } from '../../../vendor/vben/page';
import { status, filters } from './config/status';
import { getToolDirectory, signOut, type ToolEntry } from '../../api';

const loading = ref(false);
const error = ref('');
const tools = ref<ToolEntry[]>([]);
const selected = ref<typeof filters[number]>('已登记');
const groups = computed(() => ({
  已登记: tools.value,
  已开放: tools.value.filter(tool => tool.enabled),
  可调用: tools.value.filter(tool => tool.availability === 'available'),
}));

async function load() {
  if (loading.value) return;
  loading.value = true;
  error.value = '';
  tools.value = [];
  try {
    const response = await getToolDirectory();
    if (response === 401) return location.replace('/bff/login');
    if (response === 403) {
      error.value = '无权访问 AI Admin';
      return;
    }
    tools.value = response;
  } catch {
    error.value = '暂时无法读取目录';
  } finally {
    loading.value = false;
  }
}

async function logout() {
  tools.value = [];
  loading.value = true;
  try {
    await signOut();
    location.replace('/bff/login');
  } catch {
    error.value = '退出失败，请重试';
    loading.value = false;
  }
}

onMounted(load);
</script>

<template>
  <header>
    <strong>Nexus · AI Admin</strong>
    <Button :disabled="loading" @click="logout">退出登录</Button>
  </header>
  <main>
    <Spin v-if="loading" />
    <Result v-else-if="error" status="warning" :title="error">
      <template #extra><Button @click="load">重试</Button></template>
    </Result>
    <Page v-else header-class="intro" content-class="content">
      <template #title><h1>能力目录</h1></template>
      <template #description>仅展示平台可用性。实际调用还需核对用户与设备权限。</template>
      <template #extra><Button @click="load">刷新目录</Button></template>
      <nav aria-label="按状态筛选">
        <Button v-for="filter in filters" :key="filter"
          :type="selected === filter ? 'primary' : 'default'"
          :aria-pressed="selected === filter" @click="selected = filter">
          {{ filter }} {{ groups[filter].length }}
        </Button>
      </nav>
      <Empty v-if="!groups[selected].length" description="此状态下暂无工具" />
      <article v-for="tool in groups[selected]" :key="JSON.stringify([tool.name, tool.version])">
        <div class="summary">
          <div>
            <h2>{{ tool.displayName }}</h2>
            <code>{{ tool.name }} · 修订 {{ tool.version }}</code>
          </div>
          <div>
            <Tag>{{ tool.enabled ? '已开放' : '未开放' }}</Tag>
            <Tag :color="status[tool.availability].color">{{ status[tool.availability].text }}</Tag>
          </div>
        </div>
        <dl>
          <div><dt>来源</dt><dd>{{ tool.source }}</dd></div>
          <div><dt>风险</dt><dd>L{{ tool.risk }}</dd></div>
          <div><dt>健康实例</dt><dd>{{ tool.healthyInstances }}</dd></div>
          <div><dt>助手范围</dt><dd>{{ tool.assistants.join('、') || '未绑定' }}</dd></div>
          <div><dt>最近登记（本地时间）</dt><dd>
            <time :datetime="tool.registeredAt">{{ new Date(tool.registeredAt).toLocaleString('zh-CN') }}</time>
          </dd></div>
        </dl>
      </article>
    </Page>
  </main>
</template>

<style>
body { margin: 0; background: hsl(var(--background-deep)); font: 14px/1.6 var(--font-family); color: hsl(var(--foreground)); }
header, .intro, .summary, nav { display: flex; align-items: center; justify-content: space-between; gap: 12px; flex-wrap: wrap; }
header { background: hsl(var(--card)); padding: 14px 5%; font-size: 16px; }
main { width: min(92%, 1100px); margin: 28px auto; }
.intro, code, dt { color: hsl(var(--muted-foreground)); }
h1, h2 { color: hsl(var(--card-foreground)); font-size: 24px; margin: 0 0 4px; }
h2 { font-size: 17px; }
nav { justify-content: flex-start; margin: 20px 0; gap: 8px; }
article { margin-bottom: 14px; background: hsl(var(--card)); padding: 20px; border-radius: 10px; overflow-wrap: anywhere; }
dl { display: grid; grid-template-columns: 1fr 1fr 1fr 1.5fr 2fr; gap: 16px; margin: 16px 0 0; padding-top: 16px; border-top: 1px solid hsl(var(--border)); }
dt { font-size: 13px; }
dd { margin: 4px 0 0; font-variant-numeric: tabular-nums; }
@media (max-width: 720px) {
  dl { grid-template-columns: 1fr 1fr; }
  dl div:last-child { grid-column: 1 / -1; }
}
</style>
