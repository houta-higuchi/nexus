<script setup lang="ts">
import type { Organization } from '#/api/organization';
import type { Position, PositionFormValues } from '#/api/position';
import type { RoleChoice } from '#/api/scoped-role';

import { computed, onMounted, ref } from 'vue';

import { Alert, Button, Card, Popconfirm, Space, Table, Tag } from 'ant-design-vue';

import { createPosition, disablePosition, getPositions, setPositionRoles } from '#/api/position';
import { getRoleChoices } from '#/api/scoped-role';
import { useForm, useModal } from '#/hooks';

import { positionColumns, positionForm, positionModal } from './config/position';

const props = defineProps<{ nodes: Organization[] }>();
const positions = ref<Position[]>([]);
const roles = ref<RoleChoice[]>([]);
const loading = ref(false);
const disabling = ref(false);
const loadError = ref('');
const actionError = ref('');

function label(items: RoleChoice[], id: string) {
  return items.find(item => item.id === id)?.name ?? id;
}

async function load(saved = false) {
  if (loading.value) return;
  loading.value = true;
  loadError.value = '';
  actionError.value = '';
  try {
    [positions.value, roles.value] = await Promise.all([getPositions(), getRoleChoices()]);
  } catch (error) {
    positions.value = [];
    loadError.value = saved ? '操作已成功，岗位读取失败，请重新读取。' : (error as Error).message;
  } finally {
    loading.value = false;
  }
}

const editing = ref(false);
const formError = ref('');
const ready = ref(false);
const [PositionForm, form] = useForm<PositionFormValues>(
  computed(() => positionForm(props.nodes, roles.value, editing.value)),
);
const [PositionModal, modal] = useModal<Position>(positionModal, {
  async onOpened(scope) {
    try {
      await form.resetForm();
      if (!scope.isCurrent()) return;
      const item = scope.getData();
      if (item) await form.setValues({
        name: item.name, organizationId: item.organizationId, roleIds: [...item.roleIds],
      });
      if (scope.isCurrent()) ready.value = true;
    } catch (error) {
      if (scope.isCurrent()) formError.value = (error as Error).message;
      throw error;
    }
  },
  async onConfirm(scope) {
    const values = await form.validateAndGetValues();
    if (!values || !scope.isCurrent()) return;
    const item = scope.getData();
    try {
      if (item) await setPositionRoles(item, values.roleIds ?? []);
      else await createPosition({ ...values, roleIds: values.roleIds ?? [] });
    } catch (error) {
      if (scope.isCurrent()) formError.value = (error as Error).message;
      return;
    }
    if (!scope.isCurrent()) return;
    await scope.close();
    await load(true);
  },
});

function open(item?: Position) {
  editing.value = !!item;
  ready.value = false;
  formError.value = '';
  modal.setState({ title: item ? '调整岗位角色' : positionModal.title });
  modal.open(item);
}

async function disable(item: Position) {
  if (disabling.value || loading.value) return;
  disabling.value = true;
  try {
    await disablePosition(item);
    await load(true);
  } catch (error) {
    actionError.value = (error as Error).message;
  } finally {
    disabling.value = false;
  }
}

onMounted(() => load());
</script>

<template>
  <Card title="组织岗位">
    <template #extra>
      <Button type="primary" :disabled="loading || disabling || !!loadError" @click="open()">新增岗位</Button>
    </template>
    <Alert v-if="loadError" type="error" :message="loadError">
      <template #action><Button size="small" @click="load()">重试读取</Button></template>
    </Alert>
    <Alert v-if="actionError" type="error" :message="actionError" />
    <p class="mb-3">调整角色会影响所有在岗成员。请在「用户管理 → 组织任职」安排人员调动。</p>
    <Table :loading="loading" :data-source="positions" :columns="positionColumns" row-key="id">
      <template #bodyCell="{ column, record }">
        <template v-if="column.key === 'organization'">{{ label(nodes, record.organizationId) }}</template>
        <template v-if="column.key === 'roles'">
          <Tag v-for="id in record.roleIds" :key="id">{{ label(roles, id) }}</Tag>
          <span v-if="!record.roleIds.length">未关联</span>
        </template>
        <Tag v-if="column.key === 'status'" :color="record.enabled ? 'green' : 'default'">
          {{ record.enabled ? '启用' : '已停用' }}
        </Tag>
        <Space v-if="column.key === 'actions' && record.enabled">
          <Button type="link" size="small" :disabled="disabling || loading" @click="open(record as Position)">调整角色</Button>
          <Popconfirm title="停用后，所有成员将失去此岗位授予的权限。确认停用？" @confirm="disable(record as Position)">
            <Button type="link" size="small" danger :disabled="disabling || loading">停用岗位</Button>
          </Popconfirm>
        </Space>
      </template>
    </Table>
    <PositionModal>
      <Alert v-if="formError" type="error" :message="formError" />
      <div v-show="ready"><PositionForm /></div>
    </PositionModal>
  </Card>
</template>
