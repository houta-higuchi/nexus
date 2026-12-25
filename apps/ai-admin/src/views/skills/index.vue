<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import { Alert, Button, Input, Result, Textarea } from 'ant-design-vue';
import { Page } from '../../../vendor/vben/page';
import { signOut } from '../../api';
import { changeSkill, directory, type Action, type Directory, type Draft, type Entry } from '../../skills';
import { labels, template } from './config/options';

const data = ref<Directory>();
const current = ref<Entry>();
const busy = ref(false);
const error = ref('');
const notice = ref('');
const name = ref('');
const markdown = ref('');
const resources = ref('');
const required = ref('');
const optional = ref('');
const trigger = ref('');
const group = ref('');
const bindings = ref<string[]>([]);
const saved = ref(false);

function edit(row?: Entry, builtin?: Directory['builtins'][number]) {
  notice.value = '';
  current.value = row;
  name.value = row?.name ?? builtin?.name ?? '';
  const draft = row?.draft ?? row?.versions.find(v => v.version === row.active) ?? row?.versions.at(-1);
  const { 'SKILL.md': body, ...files } = draft?.files ?? builtin?.files ?? {};
  markdown.value = body ?? template;
  resources.value = JSON.stringify(files, null, 2);
  required.value = draft?.required.join(', ') ?? '';
  optional.value = draft?.optional.join(', ') ?? '';
  trigger.value = draft?.trigger ?? '';
  group.value = draft?.group ?? '';
  bindings.value = draft?.assistantIds.slice() ?? [];
  saved.value = !!row?.draft;
}

function denied() {
  data.value = undefined;
  edit();
  error.value = '无权访问 AI Admin';
}

async function load(preferred?: string) {
  busy.value = true;
  try {
    const result = await directory();
    if (result === 401) return location.replace('/bff/login');
    if (result === 403) return denied();
    data.value = result;
    error.value = '';
    edit(result.entries.find(row => row.name === preferred) ?? result.entries[0]);
  } catch { error.value = '读取技能失败，请刷新核对'; }
  finally { busy.value = false; }
}

const duplicate = computed(() => !current.value && data.value?.entries.some(row => row.name === name.value));

function draft(): Draft | undefined {
  try {
    const files = JSON.parse(resources.value);
    if (files && typeof files === 'object' && !Array.isArray(files) && !('SKILL.md' in files)) {
      return {
        files: { 'SKILL.md': markdown.value, ...files },
        required: required.value.trim().split(/[,，\s]+/).filter(Boolean),
        optional: optional.value.trim().split(/[,，\s]+/).filter(Boolean),
        trigger: trigger.value.trim() || undefined,
        group: group.value.trim() || undefined,
        assistantIds: bindings.value,
      };
    }
  } catch { /* 统一提示资源输入格式 */ }
}

async function change(action: Action, version?: number) {
  if (busy.value) return;
  const body = action === 'save' ? draft() : undefined;
  if (action === 'save' && !body) {
    notice.value = '请检查静态资源 JSON，仅填写相对路径和文本';
    return;
  }
  busy.value = true;
  try {
    const status = await changeSkill(name.value, current.value?.revision ?? 0, action, body, version);
    if (status === 401) return location.replace('/bff/login');
    if (status === 403) return denied();
    if (status === 200) return await load(name.value);
    notice.value = status === 409 ? '请检查目标助手的工具与版本，刷新后重新测试' : '请检查名称、前置元数据、引用和资源大小';
  } catch { notice.value = '操作结果未知，请刷新核对'; }
  finally { busy.value = false; }
}

async function logout() {
  denied();
  try { await signOut(); location.replace('/bff/login'); }
  catch { error.value = '退出失败，请重试'; }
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
      <template #extra><Button @click="load()">重试</Button></template>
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
        <fieldset :disabled="busy" @input="saved = false">
          <label>技能目录名<Input v-model:value="name" :disabled="!!current" placeholder="与 name 一致，小写字母、数字和连字符" /></label>
          <p v-if="duplicate">同名技能已存在，请选择已有技能或修改目录名和 name。</p>
          <label>SKILL.md<Textarea v-model:value="markdown" :rows="8" /></label>
          <label>静态资源 JSON<Textarea v-model:value="resources" :rows="3" placeholder='{"references/check.md":"核对步骤"}' /></label>
          <label>必需工具<Input v-model:value="required" placeholder="多个工具用逗号分隔" /></label>
          <label>可选工具<Input v-model:value="optional" placeholder="多个工具用逗号分隔，缺失时降级" /></label>
          <label>自动匹配<Input v-model:value="trigger" :maxlength="64" placeholder="问题关键词，* 表示默认，留空仅手动" /></label>
          <label>互斥组<Input v-model:value="group" :maxlength="64" placeholder="小写字母、数字和连字符，留空允许组合" /></label>
          <label v-for="item in data.targets" :key="item.assistantId">
            <input v-model="bindings" type="checkbox" :value="item.assistantId" />绑定 {{ item.assistantId }}
            · {{ item.tools.map(tool => tool.name + ' v' + tool.version).join('、') || '无可用工具' }}
          </label>
        </fieldset>
        <Alert v-if="notice" type="warning" :message="notice" />
        <div class="actions">
          <Button :disabled="busy || saved || duplicate || !bindings.length || !name" @click="change('save')">保存草稿</Button>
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
fieldset { margin: 16px 0; border: none; padding: 0; min-width: 0; }
label { display: block; margin: 10px 0; }
textarea { font-family: monospace; }
nav button { max-width: 100%; overflow: hidden; }
</style>
