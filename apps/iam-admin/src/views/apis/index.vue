<script setup lang="ts">
import type { ApiCatalog, ApiEntry, BatchOverride } from '#/api/api-catalog';
import type { Changes, Search } from './config/catalog';

import { computed, ref, shallowRef } from 'vue';

import { useAccessStore } from '@vben/stores';
import { Page } from '@vben/common-ui';
import { Alert, Button, Card, Tag } from 'ant-design-vue';

import { getApiCatalog, updateApiCatalog } from '#/api/api-catalog';
import { useForm, useModal } from '#/hooks';

import { describeRule } from '../roles/config/features';
import { batchForm, batchModal, modes, searchForm } from './config/catalog';

const access = useAccessStore();
const query = shallowRef<Search>();
const catalog = shallowRef<ApiCatalog>();
const loading = ref(false);
const error = ref('');
const codes = ref<string[]>([]);
let request = 0;

function clear() {
  request++;
  query.value = undefined;
  catalog.value = undefined;
  codes.value = [];
  error.value = '';
  loading.value = false;
}

async function load(search: Search) {
  clear();
  query.value = search;
  const id = request;
  loading.value = true;
  try {
    const state = await getApiCatalog(search);
    if (id === request) catalog.value = state;
  } catch (e) {
    if (id === request) error.value = (e as Error).message;
  } finally {
    if (id === request) loading.value = false;
  }
}

const [SearchForm] = useForm<Search>(searchForm, { onSubmit: load, onReset: clear });
const rows = computed(() => {
  const group = query.value?.group?.trim();
  const word = query.value?.keyword?.trim().toLowerCase();
  return (catalog.value?.apis ?? []).filter(api =>
    (!group || api.group === group) && (!word || [
      api.code, api.name, ...api.subjects, ...api.routes.map(route => route.path),
    ].some(text => text.toLowerCase().includes(word))));
});
const selected = computed(() => rows.value.filter(api => codes.value.includes(api.code)));
const all = computed({
  get: () => rows.value.length > 0 && codes.value.length === rows.value.length,
  set: (value: boolean) => { codes.value = value ? rows.value.map(api => api.code) : []; },
});

const updateError = ref('');
const conflict = shallowRef<ApiCatalog>();
const [BatchForm, form] = useForm<Changes>(computed(() => batchForm(catalog.value, selected.value)));

function summary(api?: ApiEntry) {
  if (!api) return '已移除';
  return [
    api.enabled ? '启用' : '停用', api.subjects.join('、'),
    api.linkedFeatures ? describeRule(api.linkedFeatures) : '无普通关联',
    api.requiredFeatures ? describeRule(api.requiredFeatures) : '无强制功能',
  ].join(' · ');
}

const differences = computed(() => selected.value.flatMap(api => {
  const before = summary(api);
  const after = summary(conflict.value?.apis.find(item => item.code === api.code));
  return before === after ? [] : [`${api.code} · ${before} → ${after}`];
}));

const [BatchModal, modal] = useModal<Search>(batchModal, {
  async onOpened(scope) {
    updateError.value = '';
    conflict.value = undefined;
    await form.resetForm();
    if (scope.isCurrent()) scope.setState({ confirmDisabled: false });
  },
  async onConfirm(scope) {
    const search = scope.getData();
    const values = await form.validateAndGetValues();
    if (!values || !scope.isCurrent() || !search || !catalog.value || conflict.value) return;
    updateError.value = '';
    const input: BatchOverride = { codes: [...codes.value], revision: catalog.value.revision };
    if (values.status === 'disable' || values.status === 'enable') input.disabled = values.status === 'disable';
    if (values.subjects?.length) input.subjects = values.subjects;
    if (values.association === 'default') input.linkedFeatures = null;
    if (values.association === 'or' || values.association === 'and') {
      if (!values.features?.length) {
        updateError.value = '请选择至少一个功能';
        return;
      }
      input.linkedFeatures = { operator: values.association, children: values.features };
    }
    if (input.disabled === undefined && !input.subjects && input.linkedFeatures === undefined) {
      updateError.value = '请选择要修改的属性';
      return;
    }
    try {
      await updateApiCatalog(search, input);
    } catch (e) {
      if (!scope.isCurrent()) return;
      updateError.value = (e as Error).message;
      const latest = await getApiCatalog(search).catch(() => undefined);
      if (scope.isCurrent() && latest && latest.revision !== input.revision) {
        conflict.value = latest;
        scope.setState({ confirmDisabled: true });
      }
      return;
    }
    if (!scope.isCurrent()) return;
    await scope.close();
    await load(search);
  },
});

async function reload() {
  const search = modal.getData();
  if (!search) return;
  await modal.close();
  await load(search);
}
</script>

<template>
  <Page>
    <Card title="API 管理">
      <SearchForm v-if="access.accessCodes.includes('IAM.Roles')" />
      <Alert v-else type="warning" message="请同时取得应用和角色管理权限后再查询。" />
      <Alert v-if="error" type="error" :message="error">
        <template #action><Button v-if="query" @click="load(query)">重试读取</Button></template>
      </Alert>
      <p v-if="loading">正在读取目录…</p>
    </Card>
    <Card v-if="catalog && query" class="mt-4" :title="`${query.application} / ${query.module} · 发布版本 ${catalog.moduleVersion} · 当前目录 ${catalog.revision}`">
      <template #extra>
        <Button type="primary" :disabled="!codes.length || codes.length > 100" @click="modal.open(query)">批量修改</Button>
      </template>
      <p class="mb-3 text-muted-foreground">已选 {{ codes.length }} 项，每次最多 100 项。生效角色按单个角色满足的功能条件列出，调用时还要检查应用准入和内置权限。</p>
      <div class="overflow-x-auto">
        <table class="w-full text-left">
          <thead><tr>
            <th><input v-model="all" type="checkbox" aria-label="全选当前结果" /></th>
            <th>接口与分组</th><th>路由及参数说明</th><th>类型与主体</th><th>授权条件与生效角色</th>
          </tr></thead>
          <tbody>
            <tr v-for="api in rows" :key="api.code" class="border-t align-top">
              <td><input v-model="codes" :value="api.code" type="checkbox" :aria-label="api.code" /></td>
              <td>
                <strong>{{ api.name }}</strong>
                <p>{{ api.code }}</p>{{ api.group || '未分组' }}
                <Tag :color="api.enabled ? 'green' : 'red'">{{ api.enabled ? '已启用' : '已停用' }}</Tag>
              </td>
              <td>
                <div v-for="(route, i) in api.routes" :key="i">
                  <code>{{ route.method }} {{ route.path }}</code>
                  <p v-for="(type, key) in route.parameterTypes" :key="key">{{ key }} · {{ type }}</p>
                </div>
                <p>{{ api.description }}</p><small>{{ api.contractRef }}</small>
              </td>
              <td>
                {{ modes[api.mode] }} · {{ api.subjects.join('、') }}
                <p>声明上限 {{ catalog.declaredSubjects[api.code]?.join('、') }}</p>
              </td>
              <td>
                <p v-if="api.linkedFeatures">普通 {{ describeRule(api.linkedFeatures) }}</p>
                <p v-if="api.requiredFeatures">强制 {{ describeRule(api.requiredFeatures) }}</p>
                {{ catalog.roles[api.code]?.join('、') || '无生效角色' }}
              </td>
            </tr>
          </tbody>
        </table>
        <p v-if="!rows.length" class="py-4">没有匹配的 API</p>
      </div>
    </Card>
    <BatchModal>
      <p>将修改 {{ codes.join('、') }}。仅可选择所选入口共同允许的主体。解除停用仍受模块启停状态限制。</p>
      <Alert v-if="updateError" type="error" :message="updateError" />
      <section v-if="conflict && catalog" class="my-3">
        <strong>目录变化 {{ catalog.revision }} → {{ conflict.revision }}</strong>
        <p v-for="difference in differences" :key="difference">{{ difference }}</p>
        <p v-if="!differences.length">所选接口的启停、主体和功能条件未变。请重新读取目录核对其他变化。</p>
        <Button @click="reload">重新读取并放弃修改</Button>
      </section>
      <BatchForm />
    </BatchModal>
  </Page>
</template>

<style scoped>
th, td { padding: 12px; }
input { cursor: pointer; accent-color: hsl(var(--primary)); }
</style>
