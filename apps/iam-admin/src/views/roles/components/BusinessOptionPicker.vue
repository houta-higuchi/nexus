<script setup lang="ts">
import type { BusinessField, BusinessOption, FeatureTarget, RoleFeatures } from '#/api/role-features';

import { computed, ref, watch } from 'vue';

import { searchBusinessOptions } from '#/api/role-features';

const props = defineProps<{
  field: BusinessField;
  options: NonNullable<RoleFeatures['businessOptions']>;
  target: FeatureTarget;
}>();
const code = defineModel<string>({ required: true });
const label = computed(() => props.field === 'projectId' ? '项目' : '工厂');
const scopes = computed(() => Object.keys(props.options).filter(key => props.options[key]!.includes(props.field)));
const scope = ref(scopes.value[0]);
const search = ref('');
const items = ref<BusinessOption[]>([]);
const cursor = ref<string>();
const error = ref('');
const loading = ref(false);
let request = 0;

watch([scope, search, () => props.target], () => {
  ++request;
  items.value = [];
  cursor.value = undefined;
  error.value = '';
  loading.value = false;
});

async function find(next?: string) {
  if (!scope.value || loading.value) return;
  const current = ++request;
  loading.value = true;
  error.value = '';
  try {
    const page = await searchBusinessOptions(props.target, scope.value, props.field, search.value, next);
    if (current !== request) return;
    items.value = next ? [...items.value, ...page.items] : page.items;
    cursor.value = page.nextCursor;
    if (!items.value.length) error.value = '未找到可选' + label.value;
  } catch (cause) {
    if (current === request) error.value = (cause as Error).message;
  } finally {
    if (current === request) loading.value = false;
  }
}
</script>

<template>
  <div class="flex w-full flex-wrap items-center gap-2">
    <select v-if="scopes.length > 1" v-model="scope" class="w-full rounded border p-1" aria-label="业务选项来源">
      <option v-for="key in scopes" :key="key" :value="key">{{ key.split('/').map(decodeURIComponent).join(' · ') }}</option>
    </select>
    <input v-model="search" :aria-label="'搜索' + label" :placeholder="'搜索' + label"
      class="w-32 rounded border p-1" maxlength="128" @keydown.enter.prevent="find()" />
    <button type="button" class="text-primary" :disabled="loading || !scope" @click="find()">查找</button>
    <select v-model="code" class="max-w-full rounded border p-1" :aria-label="'选择' + label">
      <option value="">请选择{{ label }}</option>
      <option v-if="code && !items.some(item => item.code === code)" :value="code">{{ code }}</option>
      <option v-for="item in items" :key="item.code" :value="item.code">{{ item.name }}</option>
    </select>
    <button v-if="cursor" type="button" class="text-primary" :disabled="loading" @click="find(cursor)">加载更多</button>
    <span v-if="loading">查询中…</span>
    <span v-if="error" role="status" class="text-red-600">{{ error }}</span>
  </div>
</template>
