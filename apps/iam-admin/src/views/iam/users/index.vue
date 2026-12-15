<script lang="ts" setup>
import type { TableColumnsType } from 'ant-design-vue';

import type { UserDto } from '#/api/iam/users';

import { computed, onMounted, reactive, ref } from 'vue';

import { Page } from '@vben/common-ui';

import {
  Button,
  Card,
  Form,
  FormItem,
  Input,
  InputPassword,
  message,
  Modal,
  Pagination,
  Popconfirm,
  Space,
  Switch,
  Table,
  Tag,
} from 'ant-design-vue';

import {
  createUserApi,
  deleteUserApi,
  getUserApi,
  listUsersApi,
  resetUserPasswordApi,
  updateUserApi,
} from '#/api/iam/users';
import { $t } from '#/locales';

interface UserFormState {
  username: string;
  displayName: string;
  password: string;
  enabled: boolean;
}

interface ResetPasswordFormState {
  newPassword: string;
}

const pageTitle = $t('page.iam.users');

const searchKeyword = ref('');
const query = reactive({
  page: 1,
  pageSize: 20,
});
const items = ref<UserDto[]>([]);
const total = ref(0);
const loading = ref(false);

const columns: TableColumnsType<UserDto> = [
  { title: '用户名', dataIndex: 'username', key: 'username' },
  { title: '显示名', dataIndex: 'displayName', key: 'displayName' },
  { title: '启用状态', dataIndex: 'enabled', key: 'enabled', width: 110 },
  { title: '创建时间', dataIndex: 'createdAt', key: 'createdAt', width: 190 },
  { title: '更新时间', dataIndex: 'updatedAt', key: 'updatedAt', width: 190 },
  { title: '操作', key: 'action', width: 240 },
];

const modalOpen = ref(false);
const modalMode = ref<'create' | 'edit'>('create');
const modalSubmitting = ref(false);
const editingId = ref('');
const modalTitle = computed(() =>
  modalMode.value === 'create' ? '新增用户' : '编辑用户',
);
const formErrors = ref<Record<string, string>>({});
const submitError = ref('');
const formState = reactive<UserFormState>({
  username: '',
  displayName: '',
  password: '',
  enabled: true,
});

const resetModalOpen = ref(false);
const resetSubmitting = ref(false);
const resetTarget = ref<UserDto | null>(null);
const resetFormErrors = ref<Record<string, string>>({});
const resetSubmitError = ref('');
const resetFormState = reactive<ResetPasswordFormState>({
  newPassword: '',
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

async function loadUsers() {
  loading.value = true;
  try {
    const keyword = searchKeyword.value.trim();
    const result = await listUsersApi({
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
  void loadUsers();
}

function resetSearch() {
  searchKeyword.value = '';
  query.page = 1;
  void loadUsers();
}

function handlePageChange(page: number, pageSize: number) {
  query.page = page;
  query.pageSize = pageSize;
  void loadUsers();
}

function openCreate() {
  modalMode.value = 'create';
  editingId.value = '';
  formState.username = '';
  formState.displayName = '';
  formState.password = '';
  formState.enabled = true;
  formErrors.value = {};
  submitError.value = '';
  modalOpen.value = true;
}

function fillForm(user: UserDto) {
  formState.username = user.username;
  formState.displayName = user.displayName;
  formState.enabled = user.enabled;
  formState.password = '';
}

async function openEdit(record: UserDto) {
  modalMode.value = 'edit';
  editingId.value = record.id;
  fillForm(record);
  formErrors.value = {};
  submitError.value = '';
  modalOpen.value = true;
  try {
    const detail = await getUserApi(record.id);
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

function validateUserForm() {
  const errors: Record<string, string> = {};
  const username = formState.username;
  const displayName = formState.displayName.trim();
  if (modalMode.value === 'create') {
    if (!username) {
      errors.username = '请输入用户名';
    } else if (!/^[A-Za-z0-9][A-Za-z0-9._-]{2,31}$/.test(username)) {
      errors.username =
        '用户名须为 3-32 位，首字符为字母或数字，可含字母、数字、点、下划线、连字符';
    }
  }
  if (!displayName) {
    errors.displayName = '请输入显示名';
  } else if (displayName.length > 64) {
    errors.displayName = '显示名不能超过 64 个字符';
  }
  if (modalMode.value === 'create') {
    if (!formState.password) {
      errors.password = '请输入密码';
    } else if (!/^(?=.*[A-Za-z])(?=.*\d).{8,128}$/.test(formState.password)) {
      errors.password = '密码须为 8-128 位，且至少包含一个字母和一个数字';
    }
  }
  formErrors.value = errors;
  return Object.keys(errors).length === 0;
}

async function handleSubmit() {
  submitError.value = '';
  if (!validateUserForm()) {
    return;
  }
  modalSubmitting.value = true;
  try {
    if (modalMode.value === 'create') {
      await createUserApi({
        username: formState.username,
        displayName: formState.displayName.trim(),
        password: formState.password,
        enabled: formState.enabled,
      });
      message.success('用户创建成功');
    } else {
      await updateUserApi(editingId.value, {
        displayName: formState.displayName.trim(),
        enabled: formState.enabled,
      });
      message.success('用户更新成功');
    }
    modalOpen.value = false;
    await loadUsers();
  } catch (error) {
    const parsed = extractApiError(error);
    formErrors.value = parsed.errors;
    submitError.value = parsed.message;
  } finally {
    modalSubmitting.value = false;
  }
}

async function handleDelete(record: UserDto) {
  try {
    await deleteUserApi(record.id);
    message.success('用户删除成功');
    if (items.value.length === 1 && query.page > 1) {
      query.page -= 1;
    }
    await loadUsers();
  } catch {
    // 全局响应拦截器已提示可读错误信息
  }
}

function openResetPassword(record: UserDto) {
  resetTarget.value = record;
  resetFormState.newPassword = '';
  resetFormErrors.value = {};
  resetSubmitError.value = '';
  resetModalOpen.value = true;
}

function closeResetModal() {
  resetModalOpen.value = false;
}

function validateResetForm() {
  const errors: Record<string, string> = {};
  if (!resetFormState.newPassword) {
    errors.newPassword = '请输入新密码';
  } else if (
    !/^(?=.*[A-Za-z])(?=.*\d).{8,128}$/.test(resetFormState.newPassword)
  ) {
    errors.newPassword = '新密码须为 8-128 位，且至少包含一个字母和一个数字';
  }
  resetFormErrors.value = errors;
  return Object.keys(errors).length === 0;
}

async function handleResetSubmit() {
  resetSubmitError.value = '';
  const target = resetTarget.value;
  if (!target) {
    return;
  }
  if (!validateResetForm()) {
    return;
  }
  resetSubmitting.value = true;
  try {
    await resetUserPasswordApi(target.id, {
      newPassword: resetFormState.newPassword,
    });
    message.success('密码重置成功');
    resetModalOpen.value = false;
    resetFormState.newPassword = '';
    await loadUsers();
  } catch (error) {
    const parsed = extractApiError(error);
    resetFormErrors.value = parsed.errors;
    resetSubmitError.value = parsed.message;
  } finally {
    resetSubmitting.value = false;
  }
}

onMounted(() => {
  void loadUsers();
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
          placeholder="请输入用户名关键字"
          style="width: 260px"
          @press-enter="handleSearch"
        />
        <Button type="primary" @click="handleSearch">查询</Button>
        <Button @click="resetSearch">重置</Button>
        <Button class="ml-auto" type="primary" @click="openCreate">
          新增用户
        </Button>
      </div>
      <Table
        :columns="columns"
        :data-source="items"
        :loading="loading"
        :pagination="false"
        :scroll="{ x: 1020 }"
        row-key="id"
      >
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'enabled'">
            <Tag :color="record.enabled ? 'green' : 'red'">
              {{ record.enabled ? '启用' : '禁用' }}
            </Tag>
          </template>
          <template v-else-if="column.key === 'action'">
            <Space>
              <Button
                size="small"
                type="link"
                @click="openEdit(record as UserDto)"
              >
                编辑
              </Button>
              <Button
                size="small"
                type="link"
                @click="openResetPassword(record as UserDto)"
              >
                重置密码
              </Button>
              <Popconfirm
                cancel-text="取消"
                ok-text="确认"
                title="确认删除该用户？"
                @confirm="handleDelete(record as UserDto)"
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
          :help="formErrors.username"
          :validate-status="formErrors.username ? 'error' : undefined"
          label="用户名"
        >
          <Input
            v-model:value="formState.username"
            :disabled="modalMode === 'edit'"
            :maxlength="32"
            placeholder="请输入用户名"
          />
        </FormItem>
        <FormItem
          :help="formErrors.displayName"
          :validate-status="formErrors.displayName ? 'error' : undefined"
          label="显示名"
        >
          <Input
            v-model:value="formState.displayName"
            :maxlength="64"
            placeholder="请输入显示名"
          />
        </FormItem>
        <FormItem
          v-if="modalMode === 'create'"
          :help="formErrors.password"
          :validate-status="formErrors.password ? 'error' : undefined"
          label="密码"
        >
          <InputPassword
            v-model:value="formState.password"
            :maxlength="128"
            placeholder="请输入密码"
          />
        </FormItem>
        <FormItem
          :help="formErrors.enabled"
          :validate-status="formErrors.enabled ? 'error' : undefined"
          label="启用状态"
        >
          <Switch v-model:checked="formState.enabled" />
        </FormItem>
        <div v-if="submitError" class="text-red-500">{{ submitError }}</div>
      </Form>
    </Modal>

    <Modal
      :confirm-loading="resetSubmitting"
      :open="resetModalOpen"
      cancel-text="取消"
      ok-text="确定"
      title="重置密码"
      @cancel="closeResetModal"
      @ok="handleResetSubmit"
    >
      <Form layout="vertical">
        <FormItem
          :help="resetFormErrors.newPassword"
          :validate-status="resetFormErrors.newPassword ? 'error' : undefined"
          label="新密码"
        >
          <InputPassword
            v-model:value="resetFormState.newPassword"
            :maxlength="128"
            placeholder="请输入新密码"
          />
        </FormItem>
        <div v-if="resetSubmitError" class="text-red-500">
          {{ resetSubmitError }}
        </div>
      </Form>
    </Modal>
  </Page>
</template>
