<script setup lang="ts">
import { onMounted, ref } from 'vue';
import { request, type LaunchFile } from './api';

const props = defineProps<{ answer: string; runId: string; evidenceId: string; files: LaunchFile[] }>();
const emit = defineEmits<{ denied: [] }>();
const quote = ref('');
const label = ref('');

onMounted(async () => {
  try {
    const url = '/api/ai/file-qa/runs/' + encodeURIComponent(props.runId) + '/evidence/' + encodeURIComponent(props.evidenceId);
    const { source, evidenceId, locator, excerpt } = await request<{
      source: { fileId: string; versionId: string };
      evidenceId: string;
      excerpt?: string;
      locator: { kind: 'lines'; first: number; last: number };
    }>(url);
    const file = props.files.find(item => item.fileId === source.fileId && item.versionId === source.versionId);
    const { first, last } = locator;
    if (!file || evidenceId !== props.evidenceId || locator.kind !== 'lines' || !Number.isSafeInteger(first) ||
        !Number.isSafeInteger(last) || first < 1 || last < first) return emit('denied');
    if (excerpt !== undefined) {
      if (typeof excerpt !== 'string' || !excerpt.trim() || Array.from(excerpt).length > 80) return emit('denied');
      if (!props.answer.includes(excerpt)) quote.value = excerpt;
    }
    label.value = file.title + ' · V' + file.version + ' · 第 ' + (first === last ? first : first + '～' + last) + ' 行';
  } catch {
    emit('denied');
  }
});
</script>

<template>
  <q v-if="quote" class="excerpt">{{ quote }}</q>
  <small v-if="label" class="location">{{ label }}</small>
</template>

<style scoped>
.excerpt { display: block; overflow-wrap: anywhere }
.location { display: block; color: var(--accent) }
</style>
