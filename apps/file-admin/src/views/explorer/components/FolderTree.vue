<script setup lang="ts">
import type { Directory } from '#/api/file';
import { computed, ref, watch } from 'vue';
import { ChevronRight, Folder, FolderOpen } from 'lucide-vue-next';
import { getDirectories } from '#/api/file';

const props = defineProps<{
  parentId?: string;
  path: Directory[];
  level: number;
  open: (id: string) => void;
  drop: (id: string) => void;
}>();
const expanded = ref<string[]>([]);
const items = ref<Directory[]>([]);
const current = computed(() => props.path[props.level]);
const visible = computed(() => {
  const active = current.value;
  // 地址栏可以直接定位尚未翻到的节点。
  return active && active.parentId === (props.parentId ?? null) &&
    !items.value.some(d => d.id === active.id) ? [active, ...items.value] : items.value;
});
const loading = ref(false);
const error = ref(false);
const more = ref(false);
let page = 1;

async function load() {
  loading.value = true;
  error.value = false;
  try {
    const result = await getDirectories(props.parentId, page);
    items.value.push(...result.items);
    more.value = items.value.length < result.total;
    page++;
  } catch {
    error.value = true;
  } finally {
    loading.value = false;
  }
}

function toggle(id: string) {
  expanded.value = expanded.value.includes(id)
    ? expanded.value.filter(x => x !== id) : [...expanded.value, id];
}

watch(current, (node) => {
  if (node && props.path.length > props.level + 1 && !expanded.value.includes(node.id)) toggle(node.id);
}, { immediate: true });
void load();
</script>

<template>
  <div v-for="dir in visible" :key="dir.id">
    <div class="tree-line" @dragover.prevent @drop.prevent="drop(dir.id)" :style="{ paddingLeft: level * 15 + 'px' }"
      :aria-current="path.at(-1)?.id === dir.id ? 'location' : undefined">
      <button :aria-label="'展开或收起 ' + dir.name" :aria-expanded="expanded.includes(dir.id)" @click="toggle(dir.id)">
        <ChevronRight :size="14" :class="{ 'rotate-90': expanded.includes(dir.id) }" />
      </button>
      <button :title="dir.name" class="grow" @click="open(dir.id)">
        <component :is="current?.id === dir.id ? FolderOpen : Folder" :size="17" color="#e5a329" fill="#ffd576" />
        <span class="truncate">{{ dir.name }}</span>
      </button>
    </div>
    <FolderTree v-if="expanded.includes(dir.id)" :parent-id="dir.id" :path="path" :level="level + 1" :open="open" :drop="drop" />
  </div>
  <button v-if="error || more" :disabled="loading" @click="load">{{ error ? '重试读取文件夹' : '更多文件夹' }}</button>
  <small v-else-if="!loading && !visible.length" class="ml-7 opacity-60">暂无文件夹</small>
</template>
