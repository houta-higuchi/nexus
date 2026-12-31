<script setup lang="ts">
import { ref } from 'vue';
import { HttpError, request } from './api';

const props = defineProps<{ assistant: string; busy: boolean; ensureConversation: () => Promise<string> }>();
const choices = [
  { key: 'format', name: '回答格式', values: ['表格', '分点', '段落'] },
  { key: 'language', name: '回答语言', values: ['中文', '英文', '日文'] },
  { key: 'detail', name: '详略程度', values: ['简洁', '详细'] },
] as const;
type Key = typeof choices[number]['key'];
const state = { pending: '待确认', invalidated: '已失效', expired: '已到期', active: '已确认' };
type Preference = {
  key: Key; value: string; source: string; updatedAt: string; status: keyof typeof state;
  sourceRunId?: string; expiresAt?: string;
};
type Settings = { enabled: boolean; extraction: boolean; version: number; items: Preference[] };

const dialog = ref<HTMLDialogElement>();
const settings = ref<Settings>();
const drafts = ref<Partial<Record<Key, string>>>({});
const pending = ref(false);
const clearing = ref(false);
const error = ref('');
const saved = (key: Key) => settings.value?.items.find(item => item.key === key);

async function update(command?: object) {
  if (pending.value) return;
  pending.value = true;
  error.value = '';
  clearing.value = false;
  try {
    const id = await props.ensureConversation();
    const response = await request<Settings>('/api/ai/conversations/' + encodeURIComponent(id) + '/memory',
      command && { ...command, version: settings.value?.version });
    settings.value = response;
    drafts.value = Object.fromEntries(response.items.filter(item => item.status === 'active').map(item => [item.key, item.value]));
  } catch (reason) {
    settings.value = undefined;
    error.value = reason instanceof HttpError && reason.status === 409
      ? '偏好已在其他页面更改，请刷新后核对。' : '无法确认个人记忆设置，请刷新后重试。';
  } finally {
    pending.value = false;
  }
}
</script>

<template>
  <button class="open" :disabled="busy || pending" @click="dialog?.showModal(); update()">个人记忆</button>
  <dialog ref="dialog" aria-label="个人记忆" @cancel="pending && $event.preventDefault()"
    @close="settings = undefined; drafts = {}; clearing = false">
    <div class="row">
      <strong>个人记忆 · {{ assistant }}</strong>
      <button :disabled="pending" @click="dialog?.close()">关闭面板</button>
    </div>
    <div v-if="error" role="alert">{{ error }} <button @click="update()">刷新</button></div>
    <template v-else-if="settings">
      <div class="row">
        <span>{{ settings.enabled ? '偏好仅用于当前助手。' : '所有助手已停止保存和使用偏好。' }}</span>
        <button :disabled="pending" @click="update({ action: settings.enabled ? 'disable' : 'enable' })">
          {{ settings.enabled ? '关闭个人记忆' : '启用个人记忆' }}
        </button>
      </div>
      <div class="row">
        <span>从普通会话提取偏好，确认后才生效。提取后 30 天到期。</span>
        <button :disabled="pending || !settings.enabled"
          @click="update({ action: settings.extraction ? 'stopExtraction' : 'startExtraction' })">
          {{ settings.extraction ? '关闭自动提取' : '开启自动提取' }}
        </button>
      </div>
      <div v-for="{ key, name, values } in choices" :key="key" class="choice">
        <div class="row">
          <label>{{ name }}
            <select v-model="drafts[key]" :disabled="pending || !settings.enabled">
              <option disabled :value="undefined">未设置</option>
              <option v-for="value in values" :key="value">{{ value }}</option>
            </select>
          </label>
          <button :aria-label="'保存' + name" :disabled="pending || !settings.enabled || !drafts[key] || (saved(key)?.status === 'active' && drafts[key] === saved(key)?.value)"
            @click="update({ action: 'save', key, value: drafts[key] })">保存</button>
          <button v-if="saved(key)" :aria-label="'删除' + name" :disabled="pending"
            @click="update({ action: 'delete', key })">删除</button>
        </div>
        <div v-if="saved(key)" class="source">
          <span>{{ saved(key)!.status === 'active' && !saved(key)!.sourceRunId
            ? '已保存' : state[saved(key)!.status] }} · {{ saved(key)!.value }}</span>
          <button v-if="saved(key)!.status === 'pending'" :aria-label="'确认' + name"
            :disabled="pending || !settings.enabled" @click="update({ action: 'confirm', key })">确认</button>
          <button v-if="saved(key)!.status === 'active'" :aria-label="'停用' + name"
            :disabled="pending" @click="update({ action: 'invalidate', key })">停用</button>
          <a :href="'?conversation=' + encodeURIComponent(saved(key)!.source)">
            {{ saved(key)!.sourceRunId ? '提取来源' : '手动保存' }} · {{ new Date(saved(key)!.updatedAt).toLocaleString() }}
          </a>
          <span v-if="saved(key)!.expiresAt">到期时间 {{ new Date(saved(key)!.expiresAt!).toLocaleString() }}</span>
        </div>
      </div>
      <div v-if="clearing" class="row">
        <span>将永久清空所有助手的偏好。</span>
        <button @click="clearing = false">取消</button>
        <button @click="update({ action: 'clear' })">确认清空</button>
      </div>
      <button v-else :disabled="pending" @click="clearing = true">清空所有助手的偏好</button>
    </template>
    <span v-if="pending" role="status">正在同步…</span>
  </dialog>
</template>

<style scoped>
.open { grid-column: 1/-1; color: var(--accent); background: var(--soft); font-weight: 600 }
dialog { width: min(440px,94%); border: 1px solid var(--line); border-radius: 16px; background: var(--surface); color: var(--ink); padding: 18px }
dialog::backdrop { background: #13232466 }
.row, .source { display: flex; gap: 8px; justify-content: space-between; align-items: center; margin-bottom: 8px }
.row label { flex: 1 }
.row strong { font-size: 17px; overflow-wrap: anywhere }
.row button { flex-shrink: 0; padding: 7px }
.choice { border-top: 1px solid var(--line); padding: 12px 0 4px }
.choice .row { align-items: end }
.source { flex-wrap: wrap; color: var(--muted) }
a, button:enabled { color: var(--accent) }
</style>
