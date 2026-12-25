<script setup lang="ts">
import { onMounted, onUnmounted, ref } from 'vue';

// 只有隔离测试提供回调。实际应用未接通受控 File，不能选择文件。
const props = defineProps<{ upload?: (file: File) => Promise<void> }>();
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
  <span v-if="!upload">附件上传暂未开放</span>
  <template v-else>
    <input type="file" aria-label="私有附件" :disabled="busy"
      @change="receive(($event.target as HTMLInputElement).files)">
    <span v-if="failed" role="alert">无法添加附件，请重新选择一个文件。</span>
  </template>
</template>
