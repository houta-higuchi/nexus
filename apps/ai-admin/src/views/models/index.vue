<script setup lang="ts">
import Editor from './Editor.vue';
import { computed, onMounted, ref } from 'vue';
import { Alert, Button, Result, Spin, Tag } from 'ant-design-vue';
import { Page } from '../../../vendor/vben/page';
import { signOut } from '../../api';
import { type Action, type Config, type Directory, changeModels, getModels } from '../../models';
import { actions } from './config/options';

const data = ref<Directory>();
const config = ref<Config>();
const busy = ref(false);
const error = ref('');
const notice = ref('');
const saved = computed(() => !!data.value?.draft && JSON.stringify(config.value) === JSON.stringify(data.value.draft));
function denied() {
  data.value = config.value = undefined;
  error.value = '无权访问 AI Admin';
}

async function load() {
  busy.value = true;
  notice.value = '';
  try {
    const snapshot = await getModels();
    if (snapshot === 401) return location.replace('/bff/login');
    if (snapshot === 403) return denied();
    data.value = snapshot;
    config.value = structuredClone(snapshot.draft ?? snapshot.config);
    error.value = '';
  } catch {
    error.value = '读取失败，请刷新核对最新配置';
  } finally {
    busy.value = false;
  }
}

async function change(action: Action, extra?: { version?: number; deployment?: string }) {
  if (busy.value || !data.value) return;
  busy.value = true;
  notice.value = '';
  try {
    const status = await changeModels({
      action, revision: data.value.revision, config: action === 'save' ? config.value : undefined, ...extra,
    });
    if (status === 401) return location.replace('/bff/login');
    if (status === 403) return denied();
    if (status === 200) return await load();
    notice.value = status === 409 ? '版本已变化或能力测试失败，请刷新核对' : '请检查主备、重复路由、配额和自动推理路由';
  } catch {
    notice.value = '操作结果未知，请刷新核对';
  } finally {
    busy.value = false;
  }
}

async function logout() {
  denied();
  try {
    await signOut();
    location.replace('/bff/login');
  } catch { error.value = '退出失败，请重试'; }
}
onMounted(load);
</script>

<template>
  <header>
    <strong>Nexus · AI Admin</strong>
    <a href="/">能力目录</a>
    <Button :disabled="busy" @click="logout">退出登录</Button>
  </header>
  <main class="models">
    <Result v-if="error" status="warning" :title="error">
      <template #extra><Button :disabled="busy" @click="load">重试</Button></template>
    </Result>
    <Spin v-else-if="!data || !config" />
    <Page v-else header-class="intro" content-class="content">
      <template #title>模型管理</template>
      <div class="actions">
        <Tag color="green">当前生效版本 {{ data.active }}</Tag>
        <Tag v-if="saved">{{ data.tested ? '能力测试通过' : '草稿待测试' }}</Tag>
        <Button :disabled="busy" @click="load">刷新配置与用量</Button>
      </div>
      <Editor v-model="config" :busy :data @change="change" />
      <Alert v-if="notice" type="warning" :message="notice" />
      <nav>
        <Button :disabled="busy || saved" @click="change('save')">保存草稿</Button>
        <Button :disabled="busy || !saved" @click="change('test')">测试能力</Button>
        <Button type="primary" :disabled="busy || !saved || !data.tested" @click="change('publish')">发布配置</Button>
      </nav>
      <article>
        <h2>版本与审计</h2>
        <div class="actions">
          <template v-for="(_, i) in data.versions" :key="i">
            <Button v-if="data.active !== i + 1" :disabled="busy" @click="change('rollback', { version: i + 1 })">
              回滚至版本 {{ i + 1 }}
            </Button>
          </template>
        </div>
        <ol><li v-for="entry in [...data.history].reverse()" :key="entry.revision">
          #{{ entry.revision }} · {{ entry.actor }} · {{ actions[entry.action] }} · 版本 {{ entry.active }}
          {{ entry.deployment }} · {{ new Date(entry.at).toLocaleString('zh-CN') }}
        </li></ol>
      </article>
      <article>
        <h2>每次调用用量</h2>
        <p v-if="!data.usage.length">暂无调用</p>
        <section v-for="call in [...data.usage].reverse()" :key="call.id">
          <strong>{{ call.deployment }} · {{ call.revision }} · {{ call.price?.revision ?? '无价格' }}</strong>
          <p>{{ call.provider }} / {{ call.model }} · {{ call.purpose }} · {{ call.outcome }}
            · 等待 {{ call.queueMs }} ms · 耗时 {{ call.durationMs ?? '—' }} ms</p>
          <p>输入 {{ call.usage?.inputTokens ?? '未知' }} · 输出 {{ call.usage?.outputTokens ?? '未知' }}
            · {{ call.costSource === 'estimated' ? '估算' : call.costSource === 'actual' ? '实际' : '未知' }}
            {{ call.costMicros ?? '—' }}（百万分之一）</p>
          <small>Run {{ call.runId }} · 轮次 {{ call.turn }} · 尝试 {{ call.attempt }} · {{ call.id }}</small>
        </section>
      </article>
    </Page>
  </main>
</template>

<style scoped>
section { margin-top: 16px; padding-top: 12px; border-top: 1px solid hsl(var(--border)); }
p, small { color: hsl(var(--muted-foreground)); margin: 6px 0 12px; }
</style>
