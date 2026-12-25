<script setup lang="ts">
import type { Storage, StorageForm as StorageValues } from '#/api/file/storage';
import { computed, ref } from 'vue';
import { Alert, Button, message, Popconfirm, Tag } from 'ant-design-vue';
import { changeStatus, deleteStorage, listStorages, saveStorage, setDefault, testStorage } from '#/api/file/storage';
import ManagementPage from '#/components/file/ManagementPage.vue';
import { useForm, useModal } from '#/hooks';
import { useFileGrid } from '#/hooks/file-grid';
import { available, colors, columns, states, storageForm, storageModal } from './config';

const { Grid, read, error, busy, act, refresh } = useFileGrid(columns, listStorages);
const editing = ref(false);
const ready = ref(false);
const problem = ref('');
const [StorageForm, storageFormApi] = useForm<StorageValues>(computed(() => storageForm(editing.value)));
const [StorageModal, storageModalApi] = useModal<Storage>(storageModal, {
  async onOpened(scope) {
    await storageFormApi.resetForm();
    const row = scope.getData();
    if (scope.isCurrent() && row) {
      await storageFormApi.setValues({ name: row.name, provider: row.provider, location: row.location });
    }
    if (scope.isCurrent()) ready.value = true;
  },
  onBeforeClose: () => storageFormApi.resetForm(),
  async onConfirm(scope) {
    problem.value = '';
    const values = await storageFormApi.validateAndGetValues();
    if (!scope.isCurrent() || !values) return;
    const existing = scope.getData();
    if (values.provider === 'S3' && (!existing || values.accessKey || values.secretKey)
        && !(values.accessKey && values.secretKey)) {
      problem.value = '请同时填写访问密钥和私密密钥。';
      return;
    }
    try {
      await saveStorage(values, existing);
    } catch (e) {
      if (scope.isCurrent()) problem.value = (e as Error).message;
      return;
    }
    if (!scope.isCurrent()) return;
    await scope.close();
    await refresh(!existing);
  },
});

function edit(row?: Storage) {
  problem.value = '';
  ready.value = false;
  editing.value = !!row;
  storageModalApi.setState({ title: row ? '编辑存储' : storageModal.title });
  storageModalApi.open(row);
}

async function check(row: Storage) {
  await testStorage(row.id);
  message.success('连接成功');
}
</script>

<template>
  <ManagementPage title="存储配置" description="新上传只使用默认实例。更换存储位置时请新增实例。"
    :busy="busy" :error="error" @read="read">
    <template #actions><Button type="primary" :disabled="busy" @click="edit()">新增存储</Button></template>
    <Grid>
      <template #name="{ row }">
        <strong>{{ row.name }}</strong> <Tag v-if="row.isDefault" color="blue">默认</Tag>
      </template>
      <template #status="{ row }"><Tag :color="colors[row.status]">{{ states[row.status] }}</Tag></template>
      <template #actions="{ row }">
        <Button type="link" :disabled="busy" @click="edit(row)">编辑</Button>
        <template v-if="row.status === 'Enabled'">
          <Button type="link" :disabled="busy" @click="act(() => check(row))">测试连接</Button>
          <Popconfirm v-if="!row.isDefault" title="切换默认实例？已有会话继续使用原实例。" ok-text="确认切换"
            @confirm="act(() => setDefault(row.id))">
            <Button type="link" :disabled="busy">设为默认</Button>
          </Popconfirm>
        </template>
        <Popconfirm v-for="item in available(row.status)" :key="item.to" ok-text="确认变更"
          :title="item.hint + (row.isDefault && item.to !== 'Enabled' ? '默认实例不可写期间，新上传将被拒绝。' : '')"
          @confirm="act(() => changeStatus(row.id, item.to))">
          <Button type="link" :danger="item.to === 'Disabled'" :disabled="busy">{{ item.title }}</Button>
        </Popconfirm>
        <Popconfirm v-if="!row.isDefault && !row.objectCount" title="确认删除此空实例？" ok-text="确认删除"
          @confirm="act(() => deleteStorage(row.id))">
          <Button type="link" danger :disabled="busy">删除</Button>
        </Popconfirm>
      </template>
    </Grid>
    <StorageModal>
      <StorageForm v-show="ready" />
      <Alert v-if="problem" type="error" :message="problem" />
    </StorageModal>
  </ManagementPage>
</template>
