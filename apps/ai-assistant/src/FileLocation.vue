<script setup lang="ts">
import { onMounted, ref } from 'vue';
import { request, type LaunchFile } from './api';

const props = defineProps<{ runId: string; evidenceId: string; files: LaunchFile[] }>();
const emit = defineEmits<{ denied: [] }>();
const label = ref('');

onMounted(async () => {
  try {
    const url = '/api/ai/file-qa/runs/' + encodeURIComponent(props.runId) + '/evidence/' + encodeURIComponent(props.evidenceId);
    const { source, evidenceId, locator } = await request<{
      source: { fileId: string; versionId: string };
      evidenceId: string;
      locator: { kind: 'lines'; first: number; last: number };
    }>(url);
    const file = props.files.find(item => item.fileId === source.fileId && item.versionId === source.versionId);
    const { first, last } = locator;
    if (!file || evidenceId !== props.evidenceId || locator.kind !== 'lines' || !Number.isSafeInteger(first) ||
        !Number.isSafeInteger(last) || first < 1 || last < first) return emit('denied');
    label.value = file.title + ' · V' + file.version + ' · 第 ' + (first === last ? first : first + '～' + last) + ' 行';
  } catch {
    emit('denied');
  }
});
</script>

<template>
  <small v-if="label" class="location">{{ label }}</small>
</template>

<style scoped>
.location { display: block; color: var(--accent) }
</style>
