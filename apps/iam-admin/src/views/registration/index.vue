<script setup lang="ts">
import { onDeactivated, ref, watch } from 'vue';
import { useAccessStore } from '@vben/stores';
import { canOperate } from '#/utils/iam-operations';
import { Page } from '@vben/common-ui';
import { Alert, Button, Card, Form, FormItem, Input, Modal, Popconfirm, Space, Switch, Table, Tag } from 'ant-design-vue';
import { adminApi } from '#/api/admin';

const props = defineProps<{ clients: boolean }>();
const session = useAccessStore();
const can = (action: string) =>
  canOperate(session.accessCodes, (props.clients ? 'Client.' : 'Application.') + action);
const blank = () => ({
  application: '', callback: '', clientId: '', code: '', enabled: true, home: '',
  icon: '', logout: '', name: '', scope: 'openid offline_access',
});
type Entry = ReturnType<typeof blank>;
const draft = ref(blank());
const rows = ref<Entry[]>([]);
const page = ref(1);
const busy = ref(false);
const error = ref('');
const editing = ref(false);
const open = ref(false);
const secret = ref('');
const endpoint = () => props.clients ? 'clients' : 'applications';
const key = (row: Entry) => props.clients ? row.clientId : row.code;

function edit(row?: Entry) {
  error.value = '';
  editing.value = !!row;
  draft.value = row ? { ...row } : blank();
  open.value = true;
}

async function load(number: number) {
  busy.value = true;
  error.value = '';
  rows.value = [];
  const url = endpoint();
  try {
    const result = await adminApi<Entry[]>(url + '?page=' + number);
    if (url === endpoint()) {
      rows.value = result;
      page.value = number;
    }
  } catch (e) {
    error.value = (e as Error).message;
  } finally {
    busy.value = false;
  }
}

async function save(rotate?: string) {
  busy.value = true;
  error.value = '';
  const url = endpoint();
  try {
    const result = rotate
      ? await adminApi<{ secret: string }>(url + '/' + rotate + '/rotate', 'POST')
      : await adminApi<{ secret: string } | undefined>(
          editing.value ? url + '/' + key(draft.value) : url,
          editing.value ? 'PUT' : 'POST', draft.value,
        );
    if (url !== endpoint()) return;
    open.value = false;
    secret.value = result?.secret ?? '';
    await load(page.value);
  } catch (e) {
    error.value = (e as Error).message;
  } finally {
    busy.value = false;
  }
}

function clear() {
  secret.value = '';
  open.value = false;
}
onDeactivated(clear);
watch(() => props.clients, () => { clear(); void load(1); }, { immediate: true });
</script>

<template>
  <Page>
    <Card :title="clients ? 'Web BFF 客户端' : '业务应用'">
      <template #extra>
        <Button v-if="can('Create')" type="primary" :disabled="busy" @click="edit()">新增{{ clients ? '客户端' : '应用' }}</Button>
      </template>
      <Alert v-if="error && !open" type="error" :message="error" />
      <Table :key="endpoint()" :loading="busy" :row-key="clients ? 'clientId' : 'code'"
        :data-source="rows" :pagination="false" :scroll="{ x: 800 }">
        <Table.Column :title="clients ? 'Client ID' : '标识'" :data-index="clients ? 'clientId' : 'code'" />
        <Table.Column title="名称" data-index="name" />
        <Table.Column v-if="clients" title="所属应用" data-index="application" />
        <Table.Column :title="clients ? '登录回调' : '首页'" :data-index="clients ? 'callback' : 'home'" />
        <Table.Column title="状态">
          <template #default="{ record }"><Tag :color="record.enabled ? 'green' : 'default'">{{ record.enabled ? '启用' : '停用' }}</Tag></template>
        </Table.Column>
        <Table.Column title="操作" :width="200">
          <template #default="{ record }">
            <Button v-if="can('Update')" type="link" @click="edit(record)">编辑</Button>
            <Popconfirm v-if="clients && can('Rotate')" title="轮换后旧密钥立即失效，确认继续？" @confirm="save(record.clientId)">
              <Button type="link" danger :disabled="busy">轮换密钥</Button>
            </Popconfirm>
          </template>
        </Table.Column>
      </Table>
      <Space class="mt-4">
        <Button :disabled="busy || page === 1" @click="load(page - 1)">上一页</Button>
        第 {{ page }} 页
        <Button :disabled="busy || rows.length < 50" @click="load(page + 1)">下一页</Button>
      </Space>
    </Card>
    <Modal v-model:open="open" :confirm-loading="busy" :title="(editing ? '编辑' : '新增') + (clients ? '客户端' : '应用')" @ok="save()">
      <Alert v-if="error" type="error" :message="error" />
      <Form layout="vertical">
        <template v-if="clients">
          <FormItem label="Client ID" required><Input v-model:value="draft.clientId" :disabled="editing" /></FormItem>
          <FormItem label="所属应用标识" required><Input v-model:value="draft.application" :disabled="editing" /></FormItem>
          <FormItem label="登录回调" required><Input v-model:value="draft.callback" placeholder="https://app.example.org/bff/callback" /></FormItem>
          <FormItem label="登出回调" required><Input v-model:value="draft.logout" placeholder="https://app.example.org/" /></FormItem>
          <FormItem label="Scope">{{ draft.scope }}</FormItem>
        </template>
        <template v-else>
          <FormItem label="应用标识" required><Input v-model:value="draft.code" :disabled="editing" placeholder="以字母开头，可含数字、下划线和短横线" /></FormItem>
          <FormItem label="首页" required><Input v-model:value="draft.home" placeholder="https://app.example.org/" /></FormItem>
          <FormItem label="图标"><Input v-model:value="draft.icon" placeholder="HTTPS 地址或 /icons/app.svg" /></FormItem>
        </template>
        <FormItem label="名称" required><Input v-model:value="draft.name" /></FormItem>
        <FormItem label="启用"><Switch v-model:checked="draft.enabled" /></FormItem>
        <Alert v-if="!clients && !draft.enabled" type="warning" message="停用应用将阻止其所有客户端继续访问。" />
      </Form>
    </Modal>
    <Modal :open="!!secret" title="请将密钥保存到安全位置" :footer="null" destroy-on-close @cancel="clear">
      <p>密钥仅显示一次。关闭后只能通过轮换生成新密钥。</p>
      <code class="break-all">{{ secret }}</code>
    </Modal>
  </Page>
</template>
