<script setup lang="ts">
import type { FileItem } from '#/api/file';
import { computed, ref, watch } from 'vue';
import { thumbnailUrl } from '#/api/file/preview';
import { fileIcon } from '../config/display';

const props = defineProps<{ file: FileItem; large: boolean }>();
const icon = computed(() => fileIcon(props.file.extension));
const source = computed(() => thumbnailUrl(props.file, props.large));
const unavailable = ref(false);
watch(source, () => { unavailable.value = false; });
</script>

<template>
  <img v-if="icon.thumbnail && !unavailable" :key="source" :src="source" :width="large ? 86 : 24" :height="large ? 70 : 24"
    alt="" loading="lazy" class="object-contain shrink-0" @error="unavailable = true" />
  <component v-else :is="icon.icon" :color="icon.color" />
</template>
