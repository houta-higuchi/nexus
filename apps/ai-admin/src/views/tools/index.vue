<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { Alert, Button, Empty, Result, Spin, Tag } from 'ant-design-vue';
import HttpImport from './HttpImport.vue';
import { Page } from '../../../vendor/vben/page';
import { actions, status, filters } from './config/status';
import { changeToolRelease, getToolDirectory, signOut, type Release, type ReleaseAction, type ToolEntry } from '../../api';

const manage = ref(false);
const loading = ref(false);
const saving = ref(false);
const notice = ref('');
const error = ref('');
const tools = ref<ToolEntry[]>([]);
const selected = ref<typeof filters[number]>('已登记');
const groups = computed(() => ({
  已登记: tools.value,
  已开放: tools.value.filter(tool => tool.enabled),
  可调用: tools.value.filter(tool => tool.availability === 'available'),
}));

async function load() {
  if (loading.value || saving.value) return;
  notice.value = '';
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
    tools.value = response.tools;
    manage.value = response.manage;
  } catch {
    error.value = '暂时无法读取目录';
  } finally {
    loading.value = false;
  }
}

async function change(release: Release, action: ReleaseAction, binding?: string) {
  if (saving.value || loading.value) return;
  saving.value = true;
  notice.value = '';
  let result;
  try {
    result = await changeToolRelease(release, action, binding);
  } catch {
    notice.value = '操作结果未知，请刷新目录核对';
    return;
  } finally {
    saving.value = false;
  }
  if (result === 401) return location.replace('/bff/login');
  await load();
  if (result === 403) notice.value = '无权管理工具';
  else if (result !== 200) notice.value = '操作未完成，请核对测试、授权范围和最新修订';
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
    <a href="/?view=skills">技能管理</a>
    <a href="/?view=assistants">助手管理</a>
    <a href="/?view=models">模型管理</a>
    <Button :disabled="loading || saving" @click="logout">退出登录</Button>
  </header>
  <main>
    <Spin v-if="loading" />
    <Result v-else-if="error" status="warning" :title="error">
      <template #extra><Button @click="load">重试</Button></template>
    </Result>
    <Page v-else header-class="intro" content-class="content">
      <template #title><h1>能力目录</h1></template>
      <template #description>按版本测试和授权。实际调用还需核对用户与设备权限。</template>
      <template #extra><Button :disabled="saving" @click="load">刷新目录</Button></template>
      <HttpImport v-if="manage" :disabled="saving" @registered="selected = '已登记'; load()" />
      <nav aria-label="按状态筛选">
        <Button v-for="filter in filters" :key="filter"
          :type="selected === filter ? 'primary' : 'default'"
          :aria-pressed="selected === filter" @click="selected = filter">
          {{ filter }} {{ groups[filter].length }}
        </Button>
      </nav>
      <Alert v-if="notice" type="warning" show-icon :message="notice" />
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
        <section v-if="tool.release" aria-label="发布管理">
          <p>需要 {{ tool.release.permission }} · 发布修订 {{ tool.release.revision }} ·
            {{ tool.release.tested ? '测试通过' : '待测试' }}</p>
          <div class="actions">
            <Button :disabled="saving || !tool.healthyInstances" @click="change(tool.release, 'test')">测试样本</Button>
            <template v-if="tool.release.tested">
              <Button v-for="binding in tool.release.bindings" :key="binding.id"
                :disabled="saving || !tool.healthyInstances || tool.release.reviewed === binding.id"
                @click="change(tool.release, 'review', binding.id)">
                {{ tool.release.reviewed === binding.id ? '已审核' : '审核绑定' }}
                {{ binding.label }}（{{ binding.assistants.join('、') }} · 最高 L{{ binding.maxRisk }}）
              </Button>
              <span v-if="!tool.release.bindings.length">无符合风险要求的绑定范围</span>
            </template>
            <Button v-if="tool.release.reviewed" type="primary" :disabled="saving || !tool.healthyInstances"
              @click="change(tool.release, tool.release.rollback ? 'rollback' : 'publish')">
              {{ tool.release.rollback ? '回滚启用' : '发布启用' }}
            </Button>
            <Button v-if="tool.enabled" danger :disabled="saving" @click="change(tool.release, 'disable')">
              紧急停用
            </Button>
          </div>
          <ol v-if="tool.release.history.length">
            <li v-for="entry in tool.release.history.slice(-3).reverse()" :key="entry.revision">
              #{{ entry.revision }} · {{ entry.actor }} · {{ actions[entry.action] }} {{ entry.binding }}
              · {{ new Date(entry.at).toLocaleString('zh-CN') }}
            </li>
          </ol>
        </section>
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
.actions { display: flex; flex-wrap: wrap; gap: 8px; }
.actions button { max-width: 100%; height: auto; white-space: normal; }
ol { margin: 12px 0 0; padding: 0; list-style: none; color: hsl(var(--muted-foreground)); font-size: 13px; }
dd { margin: 4px 0 0; font-variant-numeric: tabular-nums; }
@media (max-width: 720px) {
  dl { grid-template-columns: 1fr 1fr; }
  dl div:last-child { grid-column: 1 / -1; }
}
</style>
