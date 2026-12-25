<script setup lang="ts">
import type { FileFilters } from '#/api/file';
import { ref } from 'vue';
import { ListFilter, Search, X } from 'lucide-vue-next';

import { useForm, useModal } from '#/hooks';
import { filterForm, filterModal, type Criteria } from '../config/search';

const props = defineProps<{ directoryId?: string; unfiled: boolean }>();
const emit = defineEmits<{ search: [value?: FileFilters] }>();
const q = ref('');
const scope = ref(props.directoryId ? 'tree' : props.unfiled ? 'unfiled' : 'all');
const active = ref(false);

const filters = ref<Criteria>({});
const error = ref('');
const ready = ref(false);
const [FileSearchForm, fileSearchFormApi] = useForm<Criteria>(filterForm);
const [FileSearchModal, fileSearchModalApi] = useModal(filterModal, {
  async onOpened(scope) {
    error.value = '';
    await fileSearchFormApi.resetForm();
    if (scope.isCurrent()) await fileSearchFormApi.setValues(filters.value);
    if (scope.isCurrent()) ready.value = true;
  },
  async onConfirm(scope) {
    const criteria = await fileSearchFormApi.validateAndGetValues();
    if (!criteria || !scope.isCurrent()) return;
    const { minSize, maxSize, createdFrom, createdTo, modifiedFrom, modifiedTo } = criteria;
    if ((minSize != null && maxSize != null && minSize > maxSize)
      || (createdFrom && createdTo && createdFrom >= createdTo)
      || (modifiedFrom && modifiedTo && modifiedFrom >= modifiedTo)) {
      error.value = '请检查时间和大小区间';
      return;
    }
    filters.value = criteria;
    search();
    await scope.close();
  },
});

function search() {
  const { extensionText, tagText, ...values } = filters.value;
  for (const key of ['createdFrom', 'createdTo', 'modifiedFrom', 'modifiedTo'] as const) {
    const value = values[key];
    if (value) values[key] = new Date(value).toISOString();
  }
  active.value = true;
  emit('search', {
    ...Object.fromEntries(Object.entries(values).filter(([, v]) => v != null && v !== '')),
    tag: tagText?.split(/\r?\n/).filter(Boolean),
    extensions: extensionText?.split(/[,，\s]+/).filter(Boolean),
    q: q.value || undefined,
    directoryId: scope.value === 'tree' || scope.value === 'folder' ? props.directoryId : undefined,
    includeDescendants: scope.value === 'tree',
    unfiled: scope.value === 'unfiled',
  });
}

function clear() {
  filters.value = {};
  q.value = '';
  active.value = false;
  scope.value = props.directoryId ? 'tree' : props.unfiled ? 'unfiled' : 'all';
  emit('search');
}
</script>

<template>
  <div class="search-bar" @keydown.stop>
    <select v-model="scope" aria-label="搜索范围">
      <option v-if="directoryId" value="tree">当前目录及子目录</option>
      <option v-if="directoryId" value="folder">当前目录</option>
      <option value="all">全部文件</option>
      <option value="unfiled">未归档文件</option>
    </select>
    <input v-model="q" aria-label="搜索文件" placeholder="扫码、文件名或分类:原值" @keydown.enter="search" @keydown.esc="clear" />
    <button title="搜索" @click="search"><Search :size="16" /></button>
    <button title="高级筛选" :class="{ 'text-primary': active }" @click="ready = false; fileSearchModalApi.open()"><ListFilter :size="16" /></button>
    <FileSearchModal><div :inert="!ready"><FileSearchForm /></div><p v-if="error" role="alert">{{ error }}</p></FileSearchModal>
    <button v-if="active" title="清除搜索" @click="clear"><X :size="16" /></button>
  </div>
</template>

<style scoped>
.search-bar { display: flex; align-items: center; gap: 8px; border: 1px solid hsl(var(--border)); border-radius: 7px; padding: 2px 6px; }
.search-bar:focus-within { border-color: hsl(var(--primary)); }
select, input { outline: none; background: transparent; font-size: 13px; }
input { border-left: 1px solid hsl(var(--border)); padding-left: 10px; width: 180px; }
</style>
