<script setup lang="ts">
import Editor from './Editor.vue';
import { computed, onMounted, onUnmounted, ref } from 'vue';
import { Alert, Button, Result } from 'ant-design-vue';
import { Page } from '../../../vendor/vben/page';
import { signOut } from '../../api';
import { changeSkill, directory, type Action, type Directory, type Entry } from '../../skills';
import { draft, fields } from './config/form';
import { labels } from './config/options';

let generation = 0;
const data = ref<Directory>();
const current = ref<Entry>();
const busy = ref(false);
const error = ref('');
const notice = ref('');
const form = ref(fields());
const saved = ref(false);

function edit(row?: Entry, builtin?: Directory['builtins'][number]) {
  notice.value = '';
  current.value = row;
  form.value = fields(row, builtin);
  saved.value = !!row?.draft;
}

function denied() {
  data.value = undefined;
  edit();
  error.value = '无权访问 AI Admin';
}

async function load(preferred?: string) {
  const request = ++generation;
  busy.value = true;
  try {
    const result = await directory();
    if (request !== generation) return;
    if (result === 401) return location.replace('/bff/login');
    if (result === 403) return denied();
    data.value = result;
    error.value = '';
    edit(result.entries.find(row => row.name === preferred) ?? result.entries[0]);
  } catch {
    if (request === generation) error.value = '读取技能失败，请刷新核对';
  } finally {
    if (request === generation) busy.value = false;
  }
}

const duplicate = computed(() => !current.value && data.value?.entries.some(row => row.name === form.value.name));

async function change(action: Action, version?: number) {
  if (busy.value) return;
  const body = action === 'save' ? draft(form.value) : undefined;
  if (action === 'save' && !body) {
    notice.value = '请检查静态资源 JSON，仅填写相对路径和文本';
    return;
  }
  busy.value = true;
  try {
    const status = await changeSkill(form.value.name, current.value?.revision ?? 0, action, body, version);
    if (status === 401) return location.replace('/bff/login');
    if (status === 403) return denied();
    if (status === 200) return await load(form.value.name);
    notice.value = status === 409 ? '请检查目标助手的工具与版本，刷新后重新测试' : '请检查名称、前置元数据、引用和资源大小';
  } catch { notice.value = '操作结果未知，请刷新核对'; }
  finally { busy.value = false; }
}

async function logout() {
  if (busy.value) return;
  generation++;
  busy.value = true;
  denied();
  try { await signOut(); location.replace('/bff/login'); }
  catch { error.value = '退出失败，请重试'; busy.value = false; }
}

onMounted(() => load());
onUnmounted(() => { generation++; });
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
    <Page v-else-if="data" header-class="intro" content-class="content">
      <template #title><h1>技能管理</h1></template>
      <template #description>复制 Git 内置包，或粘贴标准目录内容。草稿经依赖测试并发布后才对指定助手可用。</template>
      <template #extra><Button :disabled="busy" @click="load(current?.name)">刷新目录</Button></template>
      <nav>
        <Button v-for="entry in data.entries" :key="entry.name" :disabled="busy"
          :type="entry === current ? 'primary' : 'default'" @click="edit(entry)">{{ entry.name }}</Button>
        <Button :disabled="busy" @click="edit()">新建或导入</Button>
        <Button v-for="item in data.builtins" :key="'git/' + item.name" :disabled="busy"
          @click="edit(undefined, item)">复制 {{ item.name }}</Button>
      </nav>
      <article>
        <h2>{{ current?.active ? '生效版本 ' + current.active : current?.versions.length ? '已停用' : '尚未发布' }}</h2>
        <Editor v-model="form" :busy :current :data :duplicate @input="saved = false" />
        <Alert v-if="notice" type="warning" :message="notice" />
        <div class="actions">
          <Button :disabled="busy || saved || duplicate || !form.bindings.length || !form.name" @click="change('save')">保存草稿</Button>
          <Button :disabled="busy || !saved" @click="change('test')">测试草稿</Button>
          <Button type="primary" :disabled="busy || !saved || !current?.tested" @click="change('publish')">发布草稿</Button>
        </div>
        <p v-if="saved">{{ current?.tested ? '依赖检查通过' : '已保存，待测试' }}</p>
      </article>
      <article v-if="current">
        <h2>版本与操作记录</h2>
        <Button v-if="current.active" danger :disabled="busy" @click="change('disable')">紧急停用</Button>
        <p v-for="version in current.versions" :key="version.version">
          版本 {{ version.version }} · {{ version.assistantIds.join('、') }} · {{ version.required.join('、') || '无必需工具' }}
          <Button v-if="version.version !== current.active" :disabled="busy"
            @click="change('rollback', version.version)">回滚到版本 {{ version.version }}</Button>
        </p>
        <ol>
          <li v-for="event in current.history.slice().reverse()" :key="event.revision">
            #{{ event.revision }} · {{ event.actor }} · {{ labels[event.action] }}{{ event.version ? ' · v' + event.version : '' }} · {{ new Date(event.at).toLocaleString('zh-CN') }}
          </li>
        </ol>
      </article>
    </Page>
  </main>
</template>

<style scoped>
nav button { max-width: 100%; overflow: hidden; }
</style>
