<script setup lang="ts">
import type { PreviewTarget } from '#/api/file/preview';
import { ref, watch } from 'vue';
import { downloadUrl } from '#/api/file';
import { getPreview } from '#/api/file/preview';

const props = defineProps<{ target: PreviewTarget }>();
const url = ref('');
const pdf = ref(false);
const error = ref('');
const retry = ref(0);

watch(() => [props.target.versionId, retry.value], async (_, __, cleanup) => {
  const controller = new AbortController();
  let objectUrl = '';
  cleanup(() => {
    controller.abort();
    if (objectUrl) URL.revokeObjectURL(objectUrl);
  });
  url.value = '';
  error.value = '';
  try {
    const blob = await getPreview(props.target, controller.signal);
    if (controller.signal.aborted) return;
    pdf.value = blob.type === 'application/pdf';
    objectUrl = URL.createObjectURL(blob);
    url.value = objectUrl;
  } catch (cause) {
    if (!controller.signal.aborted) {
      error.value = cause instanceof TypeError ? '预览服务连接失败' : (cause as Error).message;
    }
  }
}, { immediate: true });
</script>

<template>
  <div class="viewer">
    <div v-if="error" role="alert">
      <p>{{ error }}</p>
      <button @click="retry++">重试预览</button>
      <a :href="downloadUrl(target.fileId, target.versionId)" download>下载 V{{ target.version }}</a>
    </div>
    <span v-else-if="!url">正在准备预览…</span>
    <iframe v-else-if="pdf" :src="url" title="文档预览" />
    <img v-else :src="url" :alt="target.fileName" @error="error = '无法显示预览内容'" />
  </div>
</template>

<style scoped>
.viewer { display: grid; grid-template: minmax(0,1fr) / minmax(0,1fr); place-items: center; height: 100%; min-height: 0; color: hsl(var(--muted-foreground)); }
iframe, img { width: 100%; height: 100%; object-fit: contain; border: 0; }
[role=alert] { display: flex; flex-wrap: wrap; gap: 14px; justify-content: center; text-align: center; }
p { width: 100%; }
a, button { color: hsl(var(--primary)); }
</style>
