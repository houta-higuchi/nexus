<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { Alert, Button, Input, Result, Spin, Textarea } from 'ant-design-vue';
import { Page } from '../../../vendor/vben/page';
import { signOut } from '../../api';
import { changeAssistant, getAssistants, type Action, type AssistantRelease, type Draft, type Mode } from '../../assistants';
import { audiences, labels, modes } from './config/options';

const rows = ref<AssistantRelease[]>([]);
const busy = ref(false);
const error = ref('');
const notice = ref('');
const selected = ref<AssistantRelease>();
const id = ref('');
const name = ref('');
const prompt = ref('');
const audience = ref<Draft['audience']>('all');
const choices = ref<Mode[]>([]);
const draft = computed<Draft>(() => ({
  name: name.value, prompt: prompt.value, audience: audience.value,
  models: choices.value.map(mode => mode === 'sample-pro' ? { model: mode } : mode),
}));
const valid = computed(() => /^[a-z][a-z0-9-]{0,31}$/.test(id.value) && name.value.trim() && prompt.value.trim()
  && (selected.value || !rows.value.some(row => row.assistantId === id.value)));
const saved = computed(() => {
  const last = selected.value?.draft;
  return last && last.name === name.value && last.prompt === prompt.value && last.audience === audience.value
    && JSON.stringify(last.models) === JSON.stringify(draft.value.models);
});

function edit(row?: AssistantRelease) {
  notice.value = '';
  selected.value = row;
  const data = row?.draft ?? (row?.active ? row.versions[row.active - 1] : row?.versions.at(-1));
  id.value = row?.assistantId ?? '';
  name.value = data?.name ?? '';
  prompt.value = data?.prompt ?? '';
  audience.value = data?.audience ?? 'all';
  choices.value = data?.models.map(mode => typeof mode === 'string' ? mode : mode.model) ?? ['auto', 'fast'];
}

function denied() {
  rows.value = [];
  edit();
  error.value = '无权访问 AI Admin';
}

async function load(preferred?: string) {
  busy.value = true;
  try {
    const data = await getAssistants();
    if (data === 401) return location.replace('/bff/login');
    if (data === 403) return denied();
    error.value = '';
    rows.value = data;
    edit(data.find(item => item.assistantId === preferred) ?? data[0]);
  } catch {
    error.value = '无法读取助手，请重新加载核对结果';
  } finally {
    busy.value = false;
  }
}

async function change(action: Action, version?: number) {
  if (busy.value) return;
  busy.value = true;
  notice.value = '';
  try {
    const status = await changeAssistant({
      assistantId: id.value, revision: selected.value?.revision ?? 0, action, version,
      draft: action === 'save' ? draft.value : undefined,
    });
    if (status === 401) return location.replace('/bff/login');
    if (status === 403) return denied();
    if (status === 200) return await load(id.value);
    notice.value = status === 409 ? '版本已变化或测试未通过，请刷新核对' : '请核对输入、准入范围与请求大小';
  } catch {
    notice.value = '操作结果未知，请刷新核对';
  } finally {
    busy.value = false;
  }
}

async function logout() {
  denied();
  busy.value = true;
  try {
    await signOut();
    location.replace('/bff/login');
  } catch {
    error.value = '退出失败，请重试';
    busy.value = false;
  }
}

onMounted(() => load());
</script>

<template>
  <header>
    <strong>Nexus · AI Admin</strong>
    <a href="/">能力目录</a>
    <Button :disabled="busy" @click="logout">退出登录</Button>
  </header>
  <main>
    <Result v-if="error" status="warning" :title="error">
      <template #extra><Button :disabled="busy" @click="load()">重试</Button></template>
    </Result>
    <Spin v-else-if="busy && !rows.length" />
    <Page v-else header-class="intro" content-class="content">
      <template #title><h1>助手管理</h1></template>
      <template #description>草稿仅使用隔离样本测试。发布和回滚从下一次提问生效。</template>
      <template #extra><Button :disabled="busy" @click="load(selected?.assistantId)">刷新助手</Button></template>
      <nav aria-label="助手列表">
        <Button v-for="item in rows" :key="item.assistantId" :disabled="busy"
          :type="selected === item ? 'primary' : 'default'" @click="edit(item)">{{ item.assistantId }}</Button>
        <Button :disabled="busy" @click="edit()">新建助手</Button>
      </nav>
      <article>
        <div class="summary">
          <h2 v-if="selected?.active">当前生效版本 {{ selected.active }}</h2>
          <h2 v-else>{{ selected?.versions.length ? '已停用' : '尚未发布' }}</h2>
          <Button v-if="selected?.active" danger :disabled="busy" @click="change('disable')">紧急停用</Button>
        </div>
        <div class="fields">
          <label>助手标识<Input v-model:value="id" :disabled="busy || !!selected" :maxlength="32"
            placeholder="小写字母开头，可含数字和连字符" /></label>
          <label>助手名称<Input v-model:value="name" :disabled="busy" :maxlength="32" /></label>
          <label class="wide">提示词<Textarea v-model:value="prompt" :disabled="busy" :rows="3" :maxlength="200"
            placeholder="请输入合成提示词，最多 200 字" /></label>
          <label>准入范围
            <select v-model="audience" :disabled="busy || id === 'repair'">
              <option v-for="(label, key) in audiences" :key="key" :value="key">{{ label }}</option>
            </select>
          </label>
          <fieldset><legend>允许模型</legend>
            <label v-for="(label, mode) in modes" :key="mode">
              <input v-model="choices" type="checkbox" :value="mode" :disabled="busy || mode === 'auto'" />{{ label }}
            </label>
          </fieldset>
        </div>
        <Alert v-if="notice" type="warning" :message="notice" />
        <div class="actions">
          <Button :disabled="busy || !valid || !!saved" @click="change('save')">保存草稿</Button>
          <Button :disabled="busy || !saved" @click="change('test')">测试草稿</Button>
          <Button type="primary" :disabled="busy || !saved || !selected?.preview" @click="change('publish')">发布草稿</Button>
        </div>
        <p v-if="saved && selected?.preview">合成测试通过 · {{ selected.preview }}</p>
        <p v-else-if="saved">已保存，待测试</p>
      </article>
      <article v-if="selected?.versions.length">
        <h2>已发布版本</h2>
        <section v-for="entry in selected.versions.slice().reverse()" :key="entry.version">
          <strong>版本 {{ entry.version }} · {{ entry.name }} · {{ audiences[entry.audience] }}</strong>
          <p>{{ entry.prompt }}</p>
          <p>{{ entry.models.map(mode => modes[typeof mode === 'string' ? mode : mode.model]).join('、') }}</p>
          <Button v-if="entry.version !== selected.active" :disabled="busy"
            @click="change('rollback', entry.version)">回滚至版本 {{ entry.version }}</Button>
        </section>
      </article>
      <article v-if="selected?.history.length">
        <h2>操作审计</h2>
        <ol>
          <li v-for="entry in selected.history.slice().reverse()" :key="entry.revision">
            #{{ entry.revision }} · {{ entry.actor }} · {{ labels[entry.action] }} ·
            {{ entry.active ? '生效版本 ' + entry.active : '无生效版本' }} · {{ new Date(entry.at).toLocaleString('zh-CN') }}
          </li>
        </ol>
      </article>
    </Page>
  </main>
</template>

<style scoped>
.fields { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; margin: 18px 0; }
.wide { grid-column: 1 / -1; }
select { display: block; width: 100%; border: 1px solid hsl(var(--border)); border-radius: 6px; padding: 6px; }
fieldset { border: none; padding: 0; margin: 0; min-width: 0; }
fieldset label { display: inline-block; margin-right: 10px; }
section { margin-top: 12px; padding-top: 12px; border-top: 1px solid hsl(var(--border)); }
.actions { margin-top: 12px; }
@media (max-width: 620px) { .fields { grid-template-columns: minmax(0, 1fr); } }
</style>
