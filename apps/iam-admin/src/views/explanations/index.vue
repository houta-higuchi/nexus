<script setup lang="ts">
import type { Explanation, ExplanationInput } from '#/api/explanations';

import { computed, onMounted, ref, shallowRef } from 'vue';

import { Page } from '@vben/common-ui';
import { useAccessStore } from '@vben/stores';
import { Alert, Button, Card, Descriptions, DescriptionsItem, Space, Tag } from 'ant-design-vue';

import { explainPermission } from '#/api/explanations';
import { getOrganizations } from '#/api/organization';
import { getUserList } from '#/api/user';
import { useForm } from '#/hooks';

import { explanationForm, labels, levels, lookupForm, outcomes, queryLabels } from './config/explanation';

const access = useAccessStore();
const users = shallowRef<{ label: string; value: string }[]>([]);
const organizations = shallowRef<{ label: string; value: string }[]>([]);
let lookup = 0;

function resetLookup() {
  lookup++;
  users.value = [];
  clear();
}

async function search({ name }: { name: string }) {
  resetLookup();
  const id = lookup;
  try {
    const { items } = await getUserList({ userName: name.trim(), page: 1, pageSize: 20 });
    if (id !== lookup) return;
    if (!items.length) error.value = '未找到匹配用户';
    users.value = items.map(user => ({ label: user.userName ? user.name + '（' + user.userName + '）' : user.name || user.id, value: user.id }));
  } catch {
    if (id === lookup) error.value = '无法检索用户，请填写用户 UUID';
  }
}

const result = shallowRef<{ input: ExplanationInput; value: Explanation }>();
const error = ref('');
const reading = ref(false);
let request = 0;

function clear() {
  request++;
  result.value = undefined;
  reading.value = false;
  error.value = '';
}

async function explain(values: ExplanationInput) {
  clear();
  const input = { ...values };
  const id = request;
  reading.value = true;
  try {
    const value = await explainPermission(input);
    if (id === request) result.value = { input, value };
  } catch (e) {
    if (id === request) error.value = (e as Error).message;
  } finally {
    if (id === request) reading.value = false;
  }
}

const [LookupForm] = useForm<{ name: string }>(lookupForm, { onSubmit: search, onReset: resetLookup });
const [ExplanationForm, form] = useForm<ExplanationInput>(
  computed(() => explanationForm(organizations.value)),
  { onSubmit: explain, onReset: clear },
);

async function selectSubject(subject: string) {
  resetLookup();
  await form.setValues({ subject });
}

async function choose(operation: string) {
  clear();
  await form.setValues({ application: 'IAM', api: operation, operation, resource: 'User' });
}

onMounted(async () => {
  if (!access.accessCodes.includes('IAM.Organizations')) return;
  try {
    organizations.value = (await getOrganizations()).filter(org => org.enabled)
      .map(org => ({ value: org.id, label: org.name }));
  } catch {
    error.value = '无法读取组织选项，可直接填写组织 UUID';
  }
});
</script>

<template>
  <Page>
    <Card title="有效权限解释">
      <p class="mb-4 text-muted-foreground">输入用户和记录标识，按当前授权查询。可切换查看与编辑操作分别核对。实际操作仍需重新鉴权。</p>
      <LookupForm />
      <div v-if="users.length" class="mb-4">
        <Button v-for="user in users" :key="user.value" type="link" @click="selectSubject(user.value)">
          {{ user.label }}
        </Button>
      </div>
      <Space class="mb-4" wrap>
        <Button @click="choose('IAM.User.List')">查看用户列表</Button>
        <Button @click="choose('IAM.User.Get')">查看用户详情</Button>
        <Button @click="choose('IAM.User.Update')">编辑用户资料</Button>
      </Space>
      <ExplanationForm />
      <p v-if="reading">正在核对授权…</p>
      <Alert v-if="error" type="error" :message="error" />
    </Card>
    <Card v-if="result" class="mt-4" :title="result.input.operation">
      <template #extra>
        <Tag :color="result.value.outcome === 'allow' ? 'green' : result.value.outcome === 'deny' ? 'red' : 'orange'">
          {{ outcomes[result.value.outcome] }}
        </Tag>
      </template>
      <p class="mb-2 break-all">{{ result.input.subject }} · {{ result.input.application }} / {{ result.input.resource }} / {{ result.input.record }}</p>
      <p v-if="result.value.revision !== 'unavailable'" class="mb-4 break-all text-muted-foreground">授权版本 {{ result.value.revision }}</p>
      <Descriptions bordered :column="1" title="判定依据">
        <DescriptionsItem v-for="(reason, index) in result.value.reasons" :key="index" :label="labels[reason.stage] ?? reason.stage">
          <span>{{ labels[reason.code] ?? reason.code }}</span>
          <span v-if="reason.feature"> · {{ reason.feature }}</span>
          <span v-if="reason.assignment"> · {{ reason.assignment }}</span>
          <span v-if="reason.source"> · {{ labels[reason.source] ?? reason.source }}</span>
          <span v-if="reason.organization"> · {{ reason.organization }}</span>
          <span v-if="reason.rule"> · {{ labels[reason.rule] ?? reason.rule }}</span>
        </DescriptionsItem>
      </Descriptions>
      <p v-if="result.value.writableFields?.length" class="mt-4">本行可写字段 {{ result.value.writableFields.join('、') }}</p>
      <p v-for="(permissions, field) in result.value.queryFields" :key="field">
        本行查询 · {{ field }} · {{ permissions.map(key => queryLabels[key]).join('、') }}
      </p>
      <Descriptions v-if="Object.keys(result.value.fields).length" class="mt-4" bordered title="本行字段">
        <DescriptionsItem v-for="(level, field) in result.value.fields" :key="field" :label="field">
          {{ levels[level] }}
        </DescriptionsItem>
      </Descriptions>
    </Card>
  </Page>
</template>
