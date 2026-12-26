<script setup lang="ts">
import type { Catalog, Entry, Manifest } from '#/api/manifest';
import type { Comparison } from './config/comparison';

import { computed, shallowRef, ref } from 'vue';

import { Page } from '@vben/common-ui';
import { isEqual } from '@vben/utils';
import { Alert, Card, Tag } from 'ant-design-vue';

import { getManifest, previewManifest } from '#/api/manifest';
import { useForm } from '#/hooks';

import { comparisonForm, conflicts } from './config/comparison';

interface Result {
  current: Catalog;
  history?: Catalog;
  candidate?: Manifest;
}

const result = shallowRef<Result>();
const error = ref('');
const loading = ref(false);
let request = 0;

function clear() {
  request++;
  error.value = '';
  loading.value = false;
  result.value = undefined;
}

const [ComparisonForm] = useForm<Comparison>(comparisonForm, {
  onReset: clear,
  async onSubmit({ application, module, revision, candidate }) {
    clear();
    const id = request;
    loading.value = true;
    try {
      const text = candidate?.trim();
      if (text && revision) throw new Error('请只填写历史目录版本或候选清单中的一项');
      if (text) {
        const next: Manifest = JSON.parse(text);
        const current = await previewManifest(application, module, next);
        if (id === request) {
          result.value = { current, candidate: current.conflict === 'Nexus.Iam:InvalidRequest' ? undefined : next };
        }
      } else {
        const [current, history] = await Promise.all([
          getManifest(application, module),
          revision ? getManifest(application, module, revision) : undefined,
        ]);
        if (id === request) result.value = { current, history };
      }
    } catch (e) {
      if (id === request) error.value = e instanceof SyntaxError
        ? '候选清单不是有效的 JSON' : (e as Error).message || '无法读取清单，请重试';
    } finally {
      if (id === request) loading.value = false;
    }
  },
});

const groups = { features: '功能', apis: 'API', resources: '资源' };
function keyed(entries: Entry[]) {
  return new Map(entries.map(item => [item.code, item]));
}

const rows = computed(() => {
  if (!result.value) return [];
  const { current, history, candidate } = result.value;
  const before = history?.manifest ?? current.manifest;
  const after = candidate ?? current.manifest;
  return (Object.keys(groups) as (keyof typeof groups)[]).flatMap(group => {
    const left = keyed(before[group]);
    const right = keyed(after[group]);
    return [...new Set([...left.keys(), ...right.keys()])].map(code => {
      const old = left.get(code);
      const next = right.get(code);
      const override = group === 'apis' ? current.overrides[code] : undefined;
      const previous = group === 'apis' && history ? history.overrides[code] : override;
      const state = !old ? '新增' : !next ? '移除'
        : !isEqual(old, next) || !isEqual(override, previous) ? '变更' : '保留';
      return { code, group, old, next, state, override, previous };
    });
  });
});
const conflict = computed(() => result.value?.current.conflict);
</script>

<template>
  <Page>
    <Card title="权限清单">
      <p class="mb-4 text-muted-foreground">
        填写应用和模块查看当前目录。指定历史版本可与当前清单比较，粘贴候选清单可预检升级。预检不会发布。
      </p>
      <ComparisonForm />
      <Alert v-if="error" type="error" :message="error" />
      <p v-if="loading">正在核对清单…</p>
    </Card>
    <Card v-if="result" class="mt-4" :title="`${result.current.application} / ${result.current.module} · 当前目录 ${result.current.revision}`">
      <Alert v-if="conflict === 'replay'" type="info" message="已发布相同版本，重放不会改变当前目录" />
      <Alert v-else-if="conflict" type="error" :message="conflicts[conflict] ?? '候选清单存在冲突，无法激活'" />
      <Alert v-else-if="result.candidate" type="success" message="预检通过，正式发布时将重新检查基线和约束" />
      <div class="overflow-x-auto">
        <table class="mt-3 w-full text-left">
          <thead>
            <tr>
              <th>类型与编码</th>
              <th>差异</th>
              <th v-if="result.history || result.candidate">
                {{ result.history ? '历史 ' + result.history.revision : '当前' }} ·
                {{ (result.history ?? result.current).manifest.moduleVersion }}
              </th>
              <th>{{ result.candidate ? '候选' : '当前' }} · {{ (result.candidate ?? result.current.manifest).moduleVersion }}</th>
              <th>管理员覆盖</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="row in rows" :key="row.group + row.code" class="border-t align-top">
              <td>{{ groups[row.group] }}<br />{{ row.code }}</td>
              <td>
                <Tag :color="row.state === '移除' ? 'red' : row.state === '新增' ? 'green' : row.state === '变更' ? 'blue' : undefined">
                  {{ row.state }}
                </Tag>
              </td>
              <td v-for="(entry, i) in result.history || result.candidate ? [row.old, row.next] : [row.next]" :key="i">
                <template v-if="entry">
                  {{ entry.name }} {{ entry.enabled === false ? '（已停用）' : '' }}
                  <div v-for="(route, j) in entry.routes" :key="j">{{ route.method }} {{ route.path }}</div>
                  <details><summary>完整声明</summary><pre>{{ JSON.stringify(entry, null, 2) }}</pre></details>
                </template>
                <span v-else>—</span>
              </td>
              <td>
                <div v-if="result.history && row.previous">历史 {{ JSON.stringify(row.previous) }}</div>
                <template v-if="row.override">
                  <Tag v-if="row.override.enabled === false" color="orange">已停用</Tag>
                  <p v-if="row.override.subjects">主体 {{ row.override.subjects.join('、') }}</p>
                  <details><summary>当前覆盖</summary><pre>{{ JSON.stringify(row.override, null, 2) }}</pre></details>
                </template>
                <span v-else>—</span>
              </td>
            </tr>
          </tbody>
        </table>
        <p v-if="!rows.length" class="py-4">清单中没有功能、API 或资源。</p>
      </div>
    </Card>
  </Page>
</template>

<style scoped>
th, td { padding: 12px; }
summary { cursor: pointer; color: hsl(var(--primary)); }
pre { max-width: 32rem; overflow: auto; }
</style>
