<script setup lang="ts">
import { ref } from 'vue';
import { request, type Citation, type Evidence } from './api';

const props = defineProps<{ runId: string; citation: Citation }>();
const reader = ref<HTMLDialogElement>();
const evidence = ref<Evidence>();
const failed = ref(false);
let revision = 0;

async function open() {
  const current = ++revision;
  const id = props.citation.evidenceId;
  evidence.value = undefined;
  failed.value = false;
  reader.value?.showModal();
  try {
    const source = await request<Evidence>(
      '/api/ai/runs/' + encodeURIComponent(props.runId) + '/evidence/' + encodeURIComponent(id),
    );
    if (source.evidenceId !== id) throw new Error();
    if (current === revision) evidence.value = source;
  } catch {
    if (current === revision) failed.value = true;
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
      <p><mark>{{ evidence.excerpt }}</mark></p>
    </template>
    <p v-else role="status">{{ failed ? '暂时无法核验此引用。' : '正在读取原文…' }}</p>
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
</style>
