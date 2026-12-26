<script setup lang="ts">
import type { Grant, GrantSource, GrantSources, GrantTarget, InspectGrant, RemainingAccess, VersionKey } from '#/api/file/version-grants';
import { onMounted, ref, shallowRef } from 'vue';
import { useAccessStore } from '@vben/stores';
import { Page } from '@vben/common-ui';
import { Alert, Button, Card, Checkbox, Spin, Table } from 'ant-design-vue';
import { FileError } from '#/api/file';
import { createGrant, grantWholeFile, inspectAccess, listGrants, listSources, revokeGrant, revokeWholeFile, versionKey } from '#/api/file/version-grants';
import { useForm, useModal } from '#/hooks';
import { columns, grantForm, grantModal, inspector, principalLabels, purposes, revokeModal, search } from './config';

const access = useAccessStore();
type Row = Grant | GrantSource;
const [SearchForm, searchFormApi] = useForm<VersionKey>(search, {
  onSubmit: key => read(key),
  onReset() {
    clearInspection();
    selected.value = undefined;
    result.value = undefined;
    error.value = '';
    history.replaceState({ ...history.state, grantVersion: null }, '');
  },
});
const selected = shallowRef<VersionKey>();
const result = shallowRef<{ items: Row[]; canCreate: boolean; actions: GrantSources['allowedActions'] }>();
const error = ref('');

async function read(key: VersionKey, afterWrite = false) {
  const current = versionKey.parse(key);
  const previous = afterWrite ? inspected.value : undefined;
  clearInspection();
  selected.value = current;
  result.value = undefined;
  error.value = '';
  history.replaceState({ ...history.state, grantVersion: current }, '');
  try {
    const withSources = access.accessCodes.includes('File.VersionGrant.Sources');
    const fixed = access.accessCodes.includes('File.VersionGrant.List')
      ? await listGrants(current).catch(cause => {
          if (withSources && cause instanceof FileError && cause.status === 404) return;
          throw cause;
        }) : undefined;
    const sources = withSources ? await listSources(current) : undefined;
    if (selected.value !== current) return;
    const fixedById = new Map(fixed?.items.map(item => [item.grantId, item]));
    const items = sources?.items.map(item => {
      const service = item.principal === 'online' || item.principal === 'worker';
      const canRevoke = !service && (item.versionScope === 'fixed'
        ? fixedById.get(item.grantId)?.canRevoke === true : item.canRevoke);
      return { ...item, canRevoke };
    }) ?? fixed?.items ?? [];
    result.value = { items, canCreate: fixed?.canCreate ?? false, actions: sources?.allowedActions ?? [] };
    if (previous && result.value.actions.includes('Remaining')) await inspect(previous);
  } catch {
    if (selected.value === current) error.value = afterWrite ? '操作已成功，列表刷新失败，请重试读取。' : '无法读取许可，请核对文件、版本和访问权限。';
  }
}

const inspected = shallowRef<InspectGrant>();
const inspection = shallowRef<RemainingAccess>();
const inspectError = ref(false);
const [InspectForm] = useForm<InspectGrant>(inspector, { onSubmit: inspect, onReset: clearInspection });

function clearInspection() {
  inspection.value = undefined;
  inspected.value = undefined;
  inspectError.value = false;
}

async function inspect(input: InspectGrant) {
  const key = selected.value;
  if (!key || !result.value?.actions.includes('Remaining')) return;
  const request = { ...input };
  clearInspection();
  inspected.value = request;
  try {
    const response = await inspectAccess(key, request);
    if (inspected.value === request) inspection.value = response;
  } catch {
    if (inspected.value === request) inspectError.value = true;
  }
}

function stopWrite() {
  clearInspection();
  result.value = undefined;
  error.value = '请重新查询许可。';
}

const [GrantForm, grantFormApi] = useForm<GrantTarget>(grantForm);
const grantError = ref('');
const whole = ref(false);
const confirmed = ref(false);
const [GrantModal, grantModalApi] = useModal<{ key: VersionKey; whole: boolean }>(grantModal, {
  async onOpened(scope) {
    grantError.value = '';
    whole.value = scope.getData()?.whole ?? false;
    confirmed.value = false;
    scope.setState({ confirmDisabled: false, title: whole.value ? '授予整个文件许可' : '授予指定版本许可' });
    await grantFormApi.resetForm();
  },
  async onConfirm(scope) {
    const data = scope.getData();
    const key = data?.key;
    const target = await grantFormApi.validateAndGetValues();
    if (!scope.isCurrent() || !key || key !== selected.value || !target) return;
    if (data?.whole ? !result.value?.actions.includes('GrantAll') : !result.value?.canCreate) return;
    if (data?.whole && !confirmed.value) {
      grantError.value = '请确认授权覆盖历史、当前和未来版本。';
      return;
    }
    if (target.scope === 'organization' && target.purpose === 'index') {
      grantError.value = 'AI 索引仅适用于全局分配的专用机器角色。';
      return;
    }
    try {
      if (data?.whole) await grantWholeFile(key, target);
      else await createGrant(key, target);
    } catch (cause) {
      if (!scope.isCurrent()) return;
      if (cause instanceof FileError && cause.status === 400) {
        grantError.value = '授予失败，请核对角色、授权范围和用途。';
      } else {
        grantError.value = cause instanceof FileError && cause.status === 403
          ? '操作未获准，请关闭后重新查询许可。'
          : '授予结果未确认，请关闭后重新查询许可。';
        scope.setState({ confirmDisabled: true });
        stopWrite();
      }
      return;
    }
    if (!scope.isCurrent()) return;
    await scope.close();
    if (key === selected.value) await read(key, true);
  },
});

function handleRevoke(grantId: string) {
  const grant = result.value?.items.find(item => item.grantId === grantId);
  if (grant?.canRevoke) revokeModalApi.open(grant);
}

const revokeError = ref('');
const revokeWhole = ref(false);
const [RevokeModal, revokeModalApi] = useModal<Row>(
  revokeModal,
  {
    onOpened(scope) {
      revokeError.value = '';
      const row = scope.getData();
      revokeWhole.value = !!row && 'versionScope' in row && row.versionScope === 'wholeFile';
      scope.setState({ confirmDisabled: false, title: revokeWhole.value ? '撤回整个文件许可' : '撤回指定版本许可' });
    },
    async onConfirm(scope) {
      const key = selected.value;
      const grant = scope.getData();
      if (!key || !grant?.canRevoke || !result.value?.items.includes(grant)) return;
      try {
        if ('versionScope' in grant && grant.versionScope === 'wholeFile') await revokeWholeFile(key, grant.grantId);
        else await revokeGrant(key, grant.grantId);
      } catch {
        if (!scope.isCurrent()) return;
        revokeError.value = '撤回结果未确认，请关闭后重新查询许可。';
        scope.setState({ confirmDisabled: true });
        stopWrite();
        return;
      }
      if (!scope.isCurrent()) return;
      await scope.close();
      if (key === selected.value) await read(key, true);
    },
  },
);

onMounted(async () => {
  const saved = versionKey.safeParse(history.state?.grantVersion);
  if (saved.success) {
    await searchFormApi.setValues(saved.data);
    await read(saved.data);
  }
});
</script>

<template>
  <Page>
    <Card title="指定版本许可">
      <p class="mb-5 text-muted-foreground">输入文件和版本的 UUID，查看管理范围内的许可。默认只授予指定版本。可管来源不代表用户的全部权限。</p>
      <SearchForm />
    </Card>
    <Card v-if="selected" class="mt-4" title="许可记录">
      <template #extra>
        <Button v-if="result?.actions.includes('GrantAll')" class="mr-2" @click="grantModalApi.open({ key: selected, whole: true })">授予整个文件</Button>
        <Button v-if="result?.canCreate" type="primary" @click="grantModalApi.open({ key: selected, whole: false })">授予许可</Button>
      </template>
      <div class="mb-4 flex flex-wrap gap-x-6 gap-y-1 break-all text-sm">
        <span>文件 {{ selected.fileId }}</span>
        <span>版本 {{ selected.versionId }}</span>
      </div>
      <Alert v-if="error" type="error" show-icon :message="error">
        <template #action><Button size="small" @click="read(selected)">重试读取</Button></template>
      </Alert>
      <Spin v-else-if="!result" />
      <Table v-else :columns="columns" row-key="grantId" :pagination="false" :data-source="result.items"
        :locale="{ emptyText: '当前范围内没有许可' }">
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'source'">
            <span>{{ record.versionScope === 'wholeFile' ? '整个文件' : '指定版本' }}</span>
            <div class="text-xs text-muted-foreground">{{ principalLabels[record.principal ?? (record.purpose === 'index' ? 'index' : 'user')] }}</div>
          </template>
          <span v-if="column.key === 'actions' && ['online', 'worker'].includes(record.principal)">请通过专用接口管理</span>
          <Button v-if="column.key === 'actions' && record.canRevoke" danger
            type="link" @click="handleRevoke(record.grantId)">撤回许可</Button>
        </template>
      </Table>
    </Card>
    <Card v-if="result?.actions.includes('Remaining')" class="mt-4" title="查询指定版本的剩余站点资格">
      <InspectForm />
      <Alert v-if="inspectError" type="warning" message="无法确认当前资格，请核对用户、用途与调查范围。" show-icon />
      <template v-else-if="inspection && inspected">
        <p class="my-2 break-all">{{ inspected.userId }} · {{ purposes[inspected.purpose] }} · 仅限本站，不代表委派访问权。</p>
        <Alert :type="inspection.allowed ? 'success' : 'info'" :message="inspection.allowed ? '当前有站点资格' : '当前无站点资格'" show-icon />
        <ul class="mt-3">
          <li v-for="source in inspection.sources" :key="source.grantId" class="break-all">
            {{ source.versionScope === 'wholeFile' ? '整个文件' : '指定版本' }} · 角色 {{ source.roleId }} · {{ source.organizationId ?? '全局' }}
          </li>
        </ul>
      </template>
    </Card>
    <GrantModal>
      <p class="mb-3 break-all text-sm">{{ whole ? '文件' : '版本' }} {{ whole ? selected?.fileId : selected?.versionId }}</p>
      <GrantForm />
      <Checkbox v-if="whole" v-model:checked="confirmed">我确认覆盖该文件的历史、当前和未来版本</Checkbox>
      <Alert v-if="grantError" type="error" :message="grantError" show-icon />
    </GrantModal>
    <RevokeModal>
      <div v-if="revokeModalApi.getData()" class="break-all leading-7">
        <p v-if="revokeWhole">整个文件 {{ selected?.fileId }}（含历史、当前和未来版本）</p>
        <p v-else>版本 {{ selected?.versionId }}</p>
        <p>角色 {{ revokeModalApi.getData()?.roleId }}</p>
        <p>授权组织 {{ revokeModalApi.getData()?.organizationId ?? '全局' }}</p>
        <p>仅撤回本条「{{ purposes[revokeModalApi.getData()!.purpose] }}」许可，其他许可仍可能生效。</p>
      </div>
      <Alert v-if="revokeError" type="error" :message="revokeError" show-icon />
    </RevokeModal>
  </Page>
</template>
