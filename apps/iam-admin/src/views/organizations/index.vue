<script setup lang="ts">
import type { Organization } from '#/api/organization';
import type { TreeRow } from './config/tree';

import { computed, onMounted, ref } from 'vue';

import { useAccessStore } from '@vben/stores';
import { Page } from '@vben/common-ui';
import { Alert, Button, Card, Popconfirm, Space, Table, TabPane, Tabs, Tag } from 'ant-design-vue';

import { createOrganization, disableOrganization, getOrganizations, moveOrganization } from '#/api/organization';
import { useForm, useModal } from '#/hooks';

import { columns, organizationForm, organizationModal } from './config/tree';

import Positions from './positions.vue';

const access = useAccessStore();
const canManagePositions = computed(() =>
  ['IAM.Organizations', 'IAM.Users', 'IAM.Roles'].every(code => access.accessCodes.includes(code)));
const organizations = ref<Organization[]>([]);
const loading = ref(false);
const loadError = ref('');
const actionError = ref('');
const rows = computed(() => {
  const byId = new Map<string, TreeRow>(organizations.value.map(node => [node.id, { ...node }]));
  const roots: TreeRow[] = [];
  for (const row of byId.values()) {
    const parent = row.parentId && byId.get(row.parentId);
    if (parent) (parent.children ??= []).push(row);
    else roots.push(row);
  }
  return roots;
});

async function load(saved = false) {
  if (loading.value) return;
  loading.value = true;
  loadError.value = '';
  actionError.value = '';
  try {
    organizations.value = await getOrganizations();
  } catch (error) {
    organizations.value = [];
    loadError.value = saved ? '操作已成功，组织读取失败，请重新读取。' : (error as Error).message;
  } finally {
    loading.value = false;
  }
}

const moving = ref<Organization>();
const formError = ref('');
const formReady = ref(false);
const [NodeForm, form] = useForm<Pick<Organization, 'kind' | 'name' | 'parentId'>>(
  computed(() => organizationForm(organizations.value, moving.value)),
);
const [NodeModal, modal] = useModal<Organization>(organizationModal, {
  async onOpened(scope) {
    await form.resetForm();
    const node = scope.getData();
    if (scope.isCurrent() && node) {
      await form.setValues({ kind: node.kind, name: node.name, parentId: node.parentId });
    }
    if (scope.isCurrent()) formReady.value = true;
  },
  async onConfirm(scope) {
    const values = await form.validateAndGetValues();
    if (!scope.isCurrent() || !values) return;
    const node = scope.getData();
    try {
      const parent = values.parentId || null;
      if (node) await moveOrganization(node, parent);
      else await createOrganization({ kind: values.kind.trim(), name: values.name.trim(), parentId: parent });
    } catch (error) {
      if (scope.isCurrent()) formError.value = (error as Error).message;
      return;
    }
    if (!scope.isCurrent()) return;
    await scope.close();
    await load(true);
  },
});

function open(node?: Organization) {
  formError.value = '';
  formReady.value = false;
  moving.value = node;
  modal.setState({ title: node ? '移动组织' : organizationModal.title });
  modal.open(node);
}

const disabling = ref(false);
async function disable(node: Organization) {
  if (disabling.value || loading.value) return;
  disabling.value = true;
  try {
    await disableOrganization(node);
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
  <Page>
    <Tabs>
      <TabPane key="tree" tab="组织树">
        <Card title="组织管理">
          <template #extra>
            <Button type="primary" :disabled="loading || disabling || !!loadError" @click="open()">新增组织</Button>
          </template>
          <Alert v-if="loadError" type="error" :message="loadError">
            <template #action><Button size="small" @click="load()">重试读取</Button></template>
          </Alert>
          <Alert v-if="actionError" type="error" :message="actionError" />
          <Table v-if="!loading" :data-source="rows" :columns="columns" :pagination="false"
            default-expand-all-rows row-key="id">
            <template #bodyCell="{ column, record }">
              <template v-if="column.key === 'status'">
                <Tag :color="record.enabled ? 'green' : 'default'">{{ record.enabled ? '启用' : '已停用' }}</Tag>
              </template>
              <Space v-if="column.key === 'actions' && record.enabled">
                <Button type="link" size="small" :disabled="disabling" @click="open(record as TreeRow)">移动组织</Button>
                <Popconfirm :title="`确认停用「${record.name}」？请先转移子组织及成员。`" @confirm="disable(record as TreeRow)">
                  <Button type="link" size="small" danger :disabled="disabling">停用组织</Button>
                </Popconfirm>
              </Space>
            </template>
          </Table>
          <p v-else role="status">正在读取组织…</p>
        </Card>
      </TabPane>
      <TabPane v-if="canManagePositions" key="positions" tab="岗位管理" :disabled="loading || !!loadError">
        <Positions :nodes="organizations" />
      </TabPane>
    </Tabs>
    <NodeModal>
      <Alert v-if="formError" type="error" :message="formError" />
      <div v-show="formReady"><NodeForm /></div>
    </NodeModal>
  </Page>
</template>
