<script setup lang="ts">
import { ref } from 'vue';
import { request, type Citation, type Evidence } from './api';

const props = defineProps<{ runId: string; citation: Citation }>();
const emit = defineEmits<{ unavailable: [] }>();
const reader = ref<HTMLDialogElement>();
const evidence = ref<Evidence>();
let revision = 0;

async function open() {
  const current = ++revision;
  const { runId } = props;
  const id = props.citation.evidenceId;
  evidence.value = undefined;
  reader.value?.showModal();
  try {
    const source = await request<Evidence>(
      '/api/ai/runs/' + encodeURIComponent(runId) + '/evidence/' + encodeURIComponent(id),
    );
    if (source.evidenceId !== id) throw new Error();
    if (current === revision && reader.value?.open) evidence.value = source;
  } catch {
    // 关闭只取消原文展示。仍在当前回答中的证据核验失败时，旧内容也必须撤下。
    if (reader.value && runId === props.runId && id === props.citation.evidenceId) emit('unavailable');
  }
}

function region([left, top, right, bottom]: number[]) {
  return {
    left: left * 100 + '%', top: top * 100 + '%',
    width: (right - left) * 100 + '%', height: (bottom - top) * 100 + '%',
  };
}

function clear() {
  revision++;
  evidence.value = undefined;
}
</script>

<template>
  <button class="citation" :aria-label="'核验引用 ' + citation.number" @click="open">[{{ citation.number }}]</button>
  <dialog ref="reader" aria-label="核验原文" @close="clear">
    <div><strong>核验原文</strong><button autofocus @click="reader?.close()">关闭</button></div>
    <template v-if="evidence">
      <small>{{ evidence.title }} · {{ 'deviceId' in evidence.source ? evidence.source.deviceId : evidence.source.versionId }} · {{ evidence.locator.label }}</small>
      <figure v-if="'preview' in evidence && evidence.preview && 'precision' in evidence.locator">
        <img :src="'data:image/png;base64,' + evidence.preview" :alt="evidence.locator.label">
        <span v-if="evidence.locator.precision === 'region' && evidence.locator.rect"
          aria-label="引用区域" role="region" :style="region(evidence.locator.rect)" />
      </figure>
      <small v-else-if="'fileId' in evidence.source" class="limit">仅展示原文片段，请按上方位置对照原件。</small>
      <p><mark>{{ evidence.excerpt }}</mark></p>
    </template>
    <p v-else role="status">正在读取原文…</p>
  </dialog>
</template>

<style scoped>
.citation { margin-left: 5px; padding: 0 7px; font-size: 13px; background: var(--soft); color: var(--accent) }
dialog { width: min(440px, 90%); color: var(--ink); background: var(--surface); border: 1px solid var(--line); border-radius: 16px }
dialog::backdrop { background: #0e252862 }
dialog div { display: flex; align-items: center; justify-content: space-between }
figure { position: relative; margin: 12px 0; background: white }
figure img { display: block; width: 100% }
figure span { position: absolute; outline: 2px solid #c05a04; background: #ffc40033 }
mark { background: var(--soft); color: var(--ink); padding: 4px 0 }
.limit { display: block; margin-top: 8px }
@media (max-width: 760px) {
  .citation { min-width: 36px; min-height: 36px }
  dialog {
    width: 100%; height: 100dvh; max-width: none; max-height: none; margin: 0;
    padding: env(safe-area-inset-top) calc(16px + env(safe-area-inset-right))
      calc(20px + env(safe-area-inset-bottom)) calc(16px + env(safe-area-inset-left));
    border: 0; border-radius: 0; overscroll-behavior: contain; overflow-wrap: anywhere
  }
  dialog div {
    position: sticky; top: 0; z-index: 1; background: var(--surface);
    padding-block: 8px; border-bottom: 1px solid var(--line); margin-bottom: 16px
  }
  dialog button { color: var(--accent); background: var(--soft) }
  dialog small { font-size: 14px }
  dialog p { white-space: pre-wrap }
}
</style>
