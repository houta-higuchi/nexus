<script lang="ts" setup>
import type { TableColumnsType } from 'ant-design-vue';

import type { AppDto } from '#/api/iam/apps';

import { computed, onMounted, reactive, ref } from 'vue';

import { Page } from '@vben/common-ui';

import {
  Button,
  Card,
  Form,
  FormItem,
  Input,
  message,
  Modal,
  Pagination,
  Popconfirm,
  Space,
  Table,
  Textarea,
} from 'ant-design-vue';

import {
  createAppApi,
  deleteAppApi,
  getAppApi,
  listAppsApi,
  updateAppApi,
} from '#/api/iam/apps';
import { $t } from '#/locales';

interface AppFormState {
  name: string;
  code: string;
  url: string;
  description: string;
}

const pageTitle = $t('page.iam.apps');

const searchKeyword = ref('');
const query = reactive({
  page: 1,
  pageSize: 20,
});
const items = ref<AppDto[]>([]);
const total = ref(0);
const loading = ref(false);

const columns: TableColumnsType<AppDto> = [
  { title: '名称', dataIndex: 'name', key: 'name' },
  { title: '编码', dataIndex: 'code', key: 'code', width: 150 },
  { title: 'URL', dataIndex: 'url', key: 'url' },
  { title: '描述', dataIndex: 'description', key: 'description' },
  { title: '创建时间', dataIndex: 'createdAt', key: 'createdAt', width: 190 },
  { title: '更新时间', dataIndex: 'updatedAt', key: 'updatedAt', width: 190 },
  { title: '操作', key: 'action', width: 160 },
];

const modalOpen = ref(false);
const modalMode = ref<'create' | 'edit'>('create');
const modalSubmitting = ref(false);
const editingId = ref('');
const modalTitle = computed(() =>
  modalMode.value === 'create' ? '新增应用' : '编辑应用',
);
const formErrors = ref<Record<string, string>>({});
const submitError = ref('');
const formState = reactive<AppFormState>({
  name: '',
  code: '',
  url: '',
  description: '',
});

function extractApiError(error: unknown): {
  errors: Record<string, string>;
  message: string;
} {
  const value = error as any;
  const payload = value?.response?.data ?? value;
  const errors: Record<string, string> = {};
  const rawErrors = payload?.errors;
  if (rawErrors && typeof rawErrors === 'object') {
    for (const [key, messages] of Object.entries(rawErrors)) {
      if (Array.isArray(messages) && messages.length > 0) {
        errors[key] = String(messages[0]);
      } else if (typeof messages === 'string') {
        errors[key] = messages;
      }
    }
  }
  const errorMessage =
    typeof payload?.message === 'string' && payload.message.length > 0
      ? payload.message
      : '请求失败，请稍后重试';
  return { errors, message: errorMessage };
}

function isValidHttpUrl(value: string) {
  if (!value || value.length > 512) {
    return false;
  }
  try {
    const parsed = new URL(value);
    if (parsed.protocol !== 'http:' && parsed.protocol !== 'https:') {
      return false;
    }
    if (parsed.username || parsed.password) {
      return false;
    }
    return Boolean(parsed.host);
  } catch {
    return false;
  }
}

async function loadApps() {
  loading.value = true;
  try {
    const keyword = searchKeyword.value.trim();
    const result = await listAppsApi({
      page: query.page,
      pageSize: query.pageSize,
      ...(keyword ? { keyword } : {}),
    });
    items.value = result.items;
    total.value = result.total;
  } catch {
    items.value = [];
    total.value = 0;
  } finally {
    loading.value = false;
  }
}

function handleSearch() {
  query.page = 1;
  void loadApps();
}

function resetSearch() {
  searchKeyword.value = '';
  query.page = 1;
  void loadApps();
}

function handlePageChange(page: number, pageSize: number) {
  query.page = page;
  query.pageSize = pageSize;
  void loadApps();
}

function openCreate() {
  modalMode.value = 'create';
  editingId.value = '';
  formState.name = '';
  formState.code = '';
  formState.url = '';
  formState.description = '';
  formErrors.value = {};
  submitError.value = '';
  modalOpen.value = true;
}

function fillForm(app: AppDto) {
  formState.name = app.name;
  formState.code = app.code;
  formState.url = app.url;
  formState.description = app.description ?? '';
}

async function openEdit(record: AppDto) {
  modalMode.value = 'edit';
  editingId.value = record.id;
  fillForm(record);
  formErrors.value = {};
  submitError.value = '';
  modalOpen.value = true;
  try {
    const detail = await getAppApi(record.id);
    if (detail) {
      fillForm(detail);
    }
  } catch {
    // 详情获取失败时保留列表行数据
  }
}

function closeModal() {
  modalOpen.value = false;
}

function validateAppForm() {
  const errors: Record<string, string> = {};
  const name = formState.name.trim();
  const code = formState.code.trim();
  const url = formState.url.trim();
  const description = formState.description.trim();
  if (!name) {
    errors.name = '请输入名称';
  } else if (name.length > 64) {
    errors.name = '名称不能超过 64 个字符';
  }
  if (!code) {
    errors.code = '请输入编码';
  } else if (!/^[A-Za-z0-9][A-Za-z0-9._-]{1,31}$/.test(code)) {
    errors.code =
      '编码须为 2-32 位，首字符为字母或数字，可含字母、数字、点、下划线、连字符';
  }
  if (!url) {
    errors.url = '请输入 URL';
  } else if (!isValidHttpUrl(url)) {
    errors.url =
      'URL 须为不超过 512 个字符的 http/https 绝对地址，且不能包含用户信息';
  }
  if (description.length > 256) {
    errors.description = '描述不能超过 256 个字符';
  }
  formErrors.value = errors;
  return Object.keys(errors).length === 0;
}

async function handleSubmit() {
  submitError.value = '';
  if (!validateAppForm()) {
    return;
  }
  const description = formState.description.trim();
  const payload = {
    name: formState.name.trim(),
    code: formState.code.trim(),
    url: formState.url.trim(),
    description: description.length > 0 ? description : null,
  };
  modalSubmitting.value = true;
  try {
    if (modalMode.value === 'create') {
      await createAppApi(payload);
      message.success('应用创建成功');
    } else {
      await updateAppApi(editingId.value, payload);
      message.success('应用更新成功');
    }
    modalOpen.value = false;
    await loadApps();
  } catch (error) {
    const parsed = extractApiError(error);
    formErrors.value = parsed.errors;
    submitError.value = parsed.message;
  } finally {
    modalSubmitting.value = false;
  }
}

async function handleDelete(record: AppDto) {
  try {
    await deleteAppApi(record.id);
    message.success('应用删除成功');
    if (items.value.length === 1 && query.page > 1) {
      query.page -= 1;
    }
    await loadApps();
  } catch {
    // 全局响应拦截器已提示可读错误信息
  }
}

onMounted(() => {
  void loadApps();
});
</script>

<template>
  <Page :title="pageTitle">
    <Card>
      <div class="mb-4 flex flex-wrap items-center gap-2">
        <Input
          v-model:value="searchKeyword"
          allow-clear
          :maxlength="64"
          placeholder="请输入名称或编码关键字"
          style="width: 280px"
          @press-enter="handleSearch"
        />
        <Button type="primary" @click="handleSearch">查询</Button>
        <Button @click="resetSearch">重置</Button>
        <Button class="ml-auto" type="primary" @click="openCreate">
          新增应用
        </Button>
      </div>
      <Table
        :columns="columns"
        :data-source="items"
        :loading="loading"
        :pagination="false"
        :scroll="{ x: 1180 }"
        row-key="id"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'description'">
            {{ record.description || '-' }}
          </template>
          <template v-else-if="column.key === 'action'">
            <Space>
              <Button
                size="small"
                type="link"
                @click="openEdit(record as AppDto)"
              >
                编辑
              </Button>
              <Popconfirm
                cancel-text="取消"
                ok-text="确认"
                title="确认删除该应用？"
                @confirm="handleDelete(record as AppDto)"
              >
                <Button danger size="small" type="link">删除</Button>
              </Popconfirm>
            </Space>
          </template>
        </template>
      </Table>
      <div class="mt-4 flex justify-end">
        <Pagination
          :current="query.page"
          :page-size="query.pageSize"
          :page-size-options="['10', '20', '50', '100']"
          :show-size-changer="true"
          :total="total"
          show-quick-jumper
          @change="handlePageChange"
        />
      </div>
    </Card>

    <Modal
      :confirm-loading="modalSubmitting"
      :open="modalOpen"
      :title="modalTitle"
      cancel-text="取消"
      ok-text="确定"
      @cancel="closeModal"
      @ok="handleSubmit"
    >
      <Form layout="vertical">
        <FormItem
          :help="formErrors.name"
          :validate-status="formErrors.name ? 'error' : undefined"
          label="名称"
        >
          <Input
            v-model:value="formState.name"
            :maxlength="64"
            placeholder="请输入名称"
          />
        </FormItem>
        <FormItem
          :help="formErrors.code"
          :validate-status="formErrors.code ? 'error' : undefined"
          label="编码"
        >
          <Input
            v-model:value="formState.code"
            :maxlength="32"
            placeholder="请输入编码"
          />
        </FormItem>
        <FormItem
          :help="formErrors.url"
          :validate-status="formErrors.url ? 'error' : undefined"
          label="URL"
        >
          <Input
            v-model:value="formState.url"
            :maxlength="512"
            placeholder="请输入 http/https 绝对地址"
          />
        </FormItem>
        <FormItem
          :help="formErrors.description"
          :validate-status="formErrors.description ? 'error' : undefined"
          label="描述"
        >
          <Textarea
            v-model:value="formState.description"
            :maxlength="256"
            :rows="3"
            placeholder="请输入描述"
          />
        </FormItem>
        <div v-if="submitError" class="text-red-500">{{ submitError }}</div>
      </Form>
    </Modal>
  </Page>
</template>
