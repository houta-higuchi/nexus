<script setup lang="ts">
import type { VxeTableGridOptions } from '#/adapter/vxe-table';
import type { Kind, Machine, MachineInput } from '#/api/machines';
import type { Organization } from '#/api/organization';

import { computed, nextTick, onDeactivated, ref } from 'vue';
import { Page } from '@vben/common-ui';
import { useAccessStore } from '@vben/stores';
import { Alert, Button, Card, Space, Tag } from 'ant-design-vue';
import { useVbenVxeGrid } from '#/adapter/vxe-table';
import { createMachine, getMachineRoles, getMachines, kinds, updateMachine } from '#/api/machines';
import { getOrganizations } from '#/api/organization';
import { useForm, useModal } from '#/hooks';

import { columns, machineForm } from './config/editor';

const access = useAccessStore();
const allowed = computed(() => ['IAM.Clients', 'IAM.Roles'].every(code => access.accessCodes.includes(code)));
const loadError = ref('');
const reads = new WeakMap<object, ReturnType<typeof getMachines>>();
let generation = 0;
const [MachineGrid, grid] = useVbenVxeGrid<Machine>({
  gridOptions: {
    columns,
    rowConfig: { keyField: 'id' },
    pagerConfig: { pageSize: 20 },
    proxyConfig: {
      ajax: {
        async beforeQuery(params, options?: { refresh?: boolean }) {
          const request = ++generation;
          loadError.value = '';
          try {
            const result = getMachines(params.page.currentPage, params.page.pageSize);
            await result;
            if (request !== generation) return false;
            reads.set(params, result);
            return true;
          } catch (error) {
            if (request === generation) {
              grid.grid.loadData([]);
              loadError.value = options?.refresh ? '已保存，列表刷新失败，请重试读取。' : (error as Error).message;
            }
            return false;
          }
        },
        query: params => reads.get(params)!,
      },
    },
  } satisfies VxeTableGridOptions<Machine>,
});

const secret = ref('');
const [SecretModal, secretApi] = useModal({ title: '请立即保存客户端密钥', confirmText: '已保存密钥', showCancelButton: false }, {
  onBeforeClose() { secret.value = ''; },
  async onConfirm(scope) { await scope.close(); },
});

const editing = ref(false);
const ready = ref(false);
const error = ref('');
const warning = ref('');
const roles = ref<{ label: string; value: string }[]>([]);
const factories = ref<Organization[]>();
const [MachineForm, form] = useForm<MachineInput>(computed(() =>
  machineForm(editing.value, roles.value, factories.value)));
const [MachineModal, modal] = useModal<{ kind: Kind; machine?: Machine }>({ confirmText: '保存' }, {
  async onOpened(scope) {
    const target = scope.getData();
    if (!target) return;
    try {
      await form.resetForm();
      if (!scope.isCurrent()) return;
      const factory = !target.machine && (target.kind === 'factoryGateway' || target.kind === 'device');
      const [options, nodes] = await Promise.all([
        getMachineRoles(target.kind), factory ? getOrganizations() : undefined,
      ]);
      if (!scope.isCurrent()) return;
      factories.value = nodes;
      roles.value = options;
      await nextTick();
      if (!scope.isCurrent()) return;
      const machine = target.machine;
      const selected = machine?.roleIds.filter(id => options.some(o => o.value === id)) ?? [];
      if (machine && selected.length !== machine.roleIds.length) warning.value = '部分角色已不适用，保存后会移除。';
      await form.setValues({ roleIds: selected, enabled: machine?.enabled ?? true });
      if (scope.isCurrent()) ready.value = true;
    } catch (e) {
      if (scope.isCurrent()) error.value = (e as Error).message;
      throw e;
    }
  },
  async onConfirm(scope) {
    const target = scope.getData();
    const values = await form.validateAndGetValues();
    if (!scope.isCurrent() || !target || !values) return;
    error.value = '';
    let created: { secret: string } | undefined;
    try {
      if (target.machine) await updateMachine(target.machine, values);
      else created = await createMachine(target.kind, values);
    } catch (e) {
      if (scope.isCurrent()) error.value = (e as Error).message;
      return;
    }
    if (!scope.isCurrent()) return;
    await scope.close();
    if (created) {
      secret.value = created.secret;
      secretApi.open();
    }
    await grid.query({ refresh: true });
  },
});

function open(kind: Kind, machine?: Machine) {
  error.value = warning.value = '';
  ready.value = false;
  editing.value = !!machine;
  factories.value = undefined;
  roles.value = [];
  modal.setState({ title: machine ? `调整授权 · ${machine.name}` : `新增${kinds[kind]}` });
  modal.open({ kind, machine });
}

onDeactivated(() => { secret.value = ''; void secretApi.close(); });
</script>

<template>
  <Page>
    <Card title="机器身份">
      <Alert v-if="!allowed" message="管理机器身份需要客户端与角色管理权限。" type="warning" />
      <template v-else>
        <Space wrap class="mb-4">
          <Button v-for="(name, kind) in kinds" :key="kind" @click="open(kind)">新增{{ name }}</Button>
        </Space>
        <Alert v-if="loadError" :message="loadError" type="error">
          <template #action><Button size="small" @click="grid.query()">重试读取</Button></template>
        </Alert>
        <MachineGrid>
          <template #kind="{ row }">{{ kinds[(row as Machine).kind] }}</template>
          <template #status="{ row }"><Tag :color="row.enabled ? 'green' : 'default'">{{ row.enabled ? '启用' : '停用' }}</Tag></template>
          <template #actions="{ row }"><Button type="link" @click="open(row.kind, row)">调整授权</Button></template>
        </MachineGrid>
      </template>
    </Card>
    <MachineModal>
      <Alert v-if="error" type="error" :message="error" />
      <Alert v-if="warning" type="warning" :message="warning" />
      <p class="mb-3">仅展示适用当前机器种类的角色。请先在角色管理中配置目标应用准入和业务功能。</p>
      <div v-show="ready"><MachineForm /></div>
    </MachineModal>
    <SecretModal>
      <p>关闭后无法再次查看，请保存到受保护的配置中。</p>
      <code class="break-all">{{ secret }}</code>
    </SecretModal>
  </Page>
</template>
