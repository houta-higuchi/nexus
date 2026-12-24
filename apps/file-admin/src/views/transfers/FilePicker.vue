<script setup lang="ts">
import { ref } from 'vue';
import { FolderUp, Upload } from 'lucide-vue-next';

defineProps<{ folder?: boolean; reselect?: boolean; append?: boolean }>();
const emit = defineEmits<{ select: [files: File[]] }>();
const input = ref<HTMLInputElement>();
function select() {
  const element = input.value!;
  if (element.files?.length) emit('select', Array.from(element.files));
  element.value = '';
}
</script>

<template>
  <input ref="input" hidden type="file" :multiple="!reselect && !append" :webkitdirectory="folder ? '' : undefined" @change="select" />
  <button @click="input?.click()">
    <component :is="folder ? FolderUp : Upload" :size="16" />
    {{ reselect ? '重选原文件' : append ? '选择新版本' : folder ? '上传文件夹' : '上传文件' }}
  </button>
</template>
