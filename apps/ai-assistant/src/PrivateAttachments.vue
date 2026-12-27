<script setup lang="ts">
import { onMounted, onUnmounted, ref } from 'vue';

// 关闭时也拦截带文件的拖放和粘贴，纯文本仍交给输入框。
const props = defineProps<{ silent?: boolean; upload?: (file: File) => Promise<void> }>();
const busy = ref(false);
const failed = ref(false);

async function receive(files: FileList | null) {
  if (!props.upload || busy.value) return;
  failed.value = false;
  if (files?.length !== 1) {
    failed.value = true;
    return;
  }
  busy.value = true;
  try { await props.upload(files[0]); }
  catch { failed.value = true; }
  finally { busy.value = false; }
}

function choose(event: Event) {
  const input = event.target as HTMLInputElement;
  void receive(input.files);
  input.value = '';
}

function transfer(event: DragEvent | ClipboardEvent) {
  const data = 'clipboardData' in event ? event.clipboardData : event.dataTransfer;
  // 拖动时浏览器可能只暴露类型。带文件的粘贴不能回退为问题文本。
  if (!data?.types.includes('Files') && !data?.files.length) return;
  event.preventDefault();
  if (event.type !== 'dragover') void receive(data.files);
}

onMounted(() => {
  document.addEventListener('dragover', transfer);
  document.addEventListener('drop', transfer);
  document.addEventListener('paste', transfer);
});
onUnmounted(() => {
  document.removeEventListener('dragover', transfer);
  document.removeEventListener('drop', transfer);
  document.removeEventListener('paste', transfer);
});
</script>

<template>
  <span v-if="!upload && !silent">附件上传暂未开放</span>
  <template v-else-if="upload">
    <input type="file" aria-label="私有附件" accept=".txt" :disabled="busy" @change="choose">
    <span v-if="busy" role="status">正在上传…</span>
    <span v-if="failed" role="alert">请选择一份不超过 1 MiB 的非空 UTF-8 TXT。</span>
  </template>
</template>

<style scoped>
input { max-width: 100%; color: var(--muted) }
input::file-selector-button { border: 0; border-radius: 8px; padding: 8px 14px; background: var(--soft); color: var(--accent); cursor: pointer }
</style>
