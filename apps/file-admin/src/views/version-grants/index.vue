<script setup lang="ts">
import type { Grant, GrantList, GrantTarget, VersionKey } from '#/api/file/version-grants';
import { onMounted, ref, shallowRef } from 'vue';
import { Page } from '@vben/common-ui';
import { Alert, Button, Card, Spin, Table } from 'ant-design-vue';
import { FileError } from '#/api/file';
import { createGrant, listGrants, revokeGrant, versionKey } from '#/api/file/version-grants';
import { useForm, useModal } from '#/hooks';
import { columns, grantForm, grantModal, purposes, revokeModal, search } from './config';

const [SearchForm, searchFormApi] = useForm<VersionKey>(search, {
  onSubmit: key => read(key),
  onReset() {
    selected.value = undefined;
    result.value = undefined;
    error.value = '';
    history.replaceState({ ...history.state, grantVersion: null }, '');
  },
});
const selected = shallowRef<VersionKey>();
const result = shallowRef<GrantList>();
const error = ref('');

async function read(key: VersionKey, afterWrite = false) {
  const current = versionKey.parse(key);
  selected.value = current;
  result.value = undefined;
  error.value = '';
  history.replaceState({ ...history.state, grantVersion: current }, '');
  try {
    const list = await listGrants(current);
    if (selected.value === current) result.value = list;
  } catch {
    if (selected.value === current) error.value = afterWrite ? '操作已成功，列表刷新失败，请重试读取。' : '无法读取许可，请核对文件、版本和访问权限。';
  }
}

function stopWrite() {
  result.value = undefined;
  error.value = '请重新查询许可。';
}

const [GrantForm, grantFormApi] = useForm<GrantTarget>(grantForm);
const grantError = ref('');
const [GrantModal, grantModalApi] = useModal<VersionKey>(grantModal, {
  async onOpened(scope) {
    grantError.value = '';
    scope.setState({ confirmDisabled: false });
    await grantFormApi.resetForm();
  },
  async onConfirm(scope) {
    const key = scope.getData();
    const target = await grantFormApi.validateAndGetValues();
    if (!scope.isCurrent() || !key || key !== selected.value || !result.value?.canCreate || !target) return;
    if (target.scope === 'organization' && target.purpose === 'index') {
      grantError.value = 'AI 索引仅适用于全局分配的专用机器角色。';
      return;
    }
    try {
      await createGrant(key, target);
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
const [RevokeModal, revokeModalApi] = useModal<Grant>(
  revokeModal,
  {
    onOpened(scope) {
      revokeError.value = '';
      scope.setState({ confirmDisabled: false });
    },
    async onConfirm(scope) {
      const key = selected.value;
      const grant = scope.getData();
      if (!key || !grant?.canRevoke || !result.value?.items.includes(grant)) return;
      try {
        await revokeGrant(key, grant.grantId);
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
      <p class="mb-5 text-muted-foreground">输入文件和版本的 UUID，查看管理范围内的许可。每项许可只适用于所选版本和用途。</p>
      <SearchForm />
    </Card>
    <Card v-if="selected" class="mt-4" title="许可记录">
      <template #extra>
        <Button v-if="result?.canCreate" type="primary" @click="grantModalApi.open(selected)">授予许可</Button>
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
          <Button v-if="column.key === 'actions' && record.canRevoke" danger
            type="link" @click="handleRevoke(record.grantId)">撤回许可</Button>
        </template>
      </Table>
    </Card>
    <GrantModal>
      <p class="mb-3 break-all text-sm">版本 {{ selected?.versionId }}</p>
      <GrantForm />
      <Alert v-if="grantError" type="error" :message="grantError" show-icon />
    </GrantModal>
    <RevokeModal>
      <div v-if="revokeModalApi.getData()" class="break-all leading-7">
        <p>版本 {{ selected?.versionId }}</p>
        <p>角色 {{ revokeModalApi.getData()?.roleId }}</p>
        <p>授权组织 {{ revokeModalApi.getData()?.organizationId ?? '全局' }}</p>
        <p>仅撤回本条「{{ purposes[revokeModalApi.getData()!.purpose] }}」许可，其他许可仍可能生效。</p>
      </div>
      <Alert v-if="revokeError" type="error" :message="revokeError" show-icon />
    </RevokeModal>
  </Page>
</template>
