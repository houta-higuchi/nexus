<script setup lang="ts">
import { onMounted, ref, computed } from 'vue';
import OriginalDownload from './OriginalDownload.vue';
import { request, type LaunchFile } from './api';

const props = defineProps<{ answer: string; runId: string; evidenceId: string; files: LaunchFile[]; canDownload: boolean; canPreview: boolean }>();
const emit = defineEmits<{ denied: [] }>();
const quote = ref('');
const label = ref('');

const url = computed(() => '/api/ai/file-qa/runs/' + encodeURIComponent(props.runId) + '/evidence/' + encodeURIComponent(props.evidenceId));
const range = ref<{ first: number; last: number }>();
const reader = ref<HTMLDialogElement>();
const lines = ref<string[]>();
const failed = ref(false);
let revision = 0;

function clear() {
  revision++;
  lines.value = undefined;
  failed.value = false;
}

async function open() {
  if (!props.canPreview || !range.value) return;
  clear();
  const current = revision;
  reader.value?.showModal();
  try {
    const data = await request<{ first: number; lines: string[] }>(url.value + '/preview');
    if (current !== revision) return;
    if (Object.keys(data).length !== 2 || data.first !== range.value.first || !Array.isArray(data.lines) ||
        data.lines.length !== range.value.last - data.first + 1 ||
        data.lines.some(line => typeof line !== 'string' || /[\r\n\0]/.test(line)) ||
        new TextEncoder().encode(data.lines.join('')).byteLength > 65536) throw Error();
    lines.value = data.lines;
  } catch {
    if (current === revision) failed.value = true;
  }
}

onMounted(async () => {
  try {
    const { source, evidenceId, locator, excerpt } = await request<{
      source: { fileId: string; versionId: string };
      evidenceId: string;
      excerpt?: string;
      locator: { kind: 'lines'; first: number; last: number };
    }>(url.value);
    const file = props.files.find(item => item.fileId === source.fileId && item.versionId === source.versionId);
    const { first, last } = locator;
    if (!file || evidenceId !== props.evidenceId || locator.kind !== 'lines' || !Number.isSafeInteger(first) ||
        !Number.isSafeInteger(last) || first < 1 || last < first || last - first >= 100) return emit('denied');
    if (excerpt !== undefined) {
      if (typeof excerpt !== 'string' || !excerpt.trim() || Array.from(excerpt).length > 80) return emit('denied');
      if (!props.answer.includes(excerpt)) quote.value = excerpt;
    }
    range.value = { first, last };
    label.value = file.title + ' · V' + file.version + ' · 第 ' + (first === last ? first : first + '～' + last) + ' 行';
  } catch {
    emit('denied');
  }
});
</script>

<template>
  <q v-if="quote" class="excerpt">{{ quote }}</q>
  <button v-if="label && canPreview" class="location" @click="open">{{ label }}</button>
  <small v-else-if="label" class="location">{{ label }}</small>
  <OriginalDownload v-if="label && canDownload" :key="url" :url="url + '/download'" />
  <dialog v-if="canPreview && range" ref="reader" aria-label="原文预览" @close="clear">
    <header><strong>原文预览</strong><button autofocus @click="reader?.close()">关闭</button></header>
    <p>{{ label }}</p>
    <ol v-if="lines" :start="range.first">
      <li v-for="(line, index) in lines" :key="index">
        <mark v-if="index === lines.length - 1">{{ line }}</mark>
        <strong v-else-if="line.trim()">{{ line }}</strong>
      </li>
    </ol>
    <p v-else role="status">{{ failed ? '无法预览原文' : '正在读取原文…' }}</p>
  </dialog>
</template>

<style scoped>
.excerpt { display: block; overflow-wrap: anywhere }
.location { display: block; color: var(--accent) }
button.location { background: transparent; padding: 4px 0; font-size: .875em; text-align: start; text-decoration: underline; text-underline-offset: 3px }
dialog { box-sizing: border-box; margin: 0 0 0 auto; width: min(480px, 100%); height: 100dvh; max-height: none;
  max-width: 100%; padding: 20px; border: 0; border-left: 1px solid var(--line); background: var(--surface);
  color: var(--ink); text-align: left; white-space: normal; overflow-wrap: anywhere }
dialog::backdrop { background: #0e252862 }
header { display: flex; justify-content: space-between; align-items: center }
ol { padding-inline-start: 5em; line-height: 1.7 }
li { white-space: pre-wrap; min-height: 1.7em }
li::marker { color: var(--muted); font-variant-numeric: tabular-nums }
mark { color: var(--ink); background: var(--soft) }
</style>
