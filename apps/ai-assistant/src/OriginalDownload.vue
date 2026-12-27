<script setup lang="ts">
import { onUnmounted, ref } from 'vue';

const props = defineProps<{ url: string; expiresAt?: number }>();
const emit = defineEmits<{ denied: [] }>();
const pending = ref(false);
const denied = ref(false);
const lifetime = new AbortController();
onUnmounted(() => lifetime.abort());

async function download() {
  if (pending.value || denied.value) return;
  pending.value = true;
  try {
    const signal = AbortSignal.any([lifetime.signal, AbortSignal.timeout(30000)]);
    const response = await fetch(props.url, { cache: 'no-store', redirect: 'error', signal });
    const name = /^attachment; filename\*=UTF-8''([A-Za-z0-9._~%-]+)$/.exec(response.headers.get('content-disposition') ?? '');
    if (response.status !== 200 || response.headers.has('location') || !name ||
        response.headers.get('content-type') !== 'application/octet-stream') throw Error();
    const filename = decodeURIComponent(name[1]!);
    if (!filename.trim() || filename === '.' || filename === '..' || /[\p{Cc}\p{Cf}\\/:*?"<>|]/u.test(filename)) throw Error();
    const blob = await response.blob();
    signal.throwIfAborted();
    if (props.expiresAt !== undefined && Date.now() >= props.expiresAt) throw Error();
    if (!blob.size || blob.size > 16 * 1024 ** 2) throw Error();
    const link = document.createElement('a');
    link.download = filename;
    link.href = URL.createObjectURL(blob);
    try {
      link.click();
    } finally {
      URL.revokeObjectURL(link.href);
    }
  } catch {
    denied.value = true;
    if (!lifetime.signal.aborted) emit('denied');
  } finally {
    pending.value = false;
  }
}
</script>

<template>
  <small v-if="denied" role="status">无法下载原件</small>
  <button v-else :disabled="pending" @click="download">{{ pending ? '正在下载…' : '下载原件' }}</button>
</template>

<style scoped>
button { padding: 4px 0; background: transparent; color: var(--accent); font-size: .875em }
</style>
