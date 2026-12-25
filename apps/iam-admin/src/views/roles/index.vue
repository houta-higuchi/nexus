<script setup lang="ts">
import type { FeatureTarget, RoleFeatures, RowPolicy, Simulation, SimulationRequest } from '#/api/role-features';

import type { SimulationValues } from './config/simulation';

import { computed, nextTick, onMounted, ref, shallowRef } from 'vue';

import { useAccessStore } from '@vben/stores';
import { canOperate } from '#/utils/iam-operations';
import { Page } from '@vben/common-ui';
import { Alert, Button, Card, CheckboxGroup, Input, Modal, Popconfirm, Select, Table, Tag } from 'ant-design-vue';

import { adminApi, listAll } from '#/api/admin';
import { commitRoleFeatures, getRoleFeatures, simulateRoleFeatures, updateRoleFeatures } from '#/api/role-features';
import { useForm, useModal } from '#/hooks';

import SimulationResult from './components/SimulationResult.vue';
import { simulationForm } from './config/simulation';
import { validGroup } from './config/conditions';
import { describeRule, featureForm, featureModal } from './config/features';

interface Role {
  id: string;
  name: string;
  permissions: string[];
}

const session = useAccessStore();
const can = (action: string) => canOperate(session.accessCodes, 'Role.' + action);
const rows = ref<Role[]>([]);
const options = ref<string[]>([]);
const error = ref('');
const saving = ref(false);
const open = ref(false);
const id = ref('');
const name = ref('');
const access = ref<string[]>([]);
const functions = ref<string[]>([]);
const columns = [
  { dataIndex: 'name', title: '角色名称' },
  { key: 'permissions', title: '已授权限' },
  { key: 'actions', title: '操作' },
];

async function load() {
  try {
    [rows.value, options.value] = await Promise.all([
      listAll<Role>('roles'), can('GetPermissions') ? listAll<string>('roles/permissions') : [],
    ]);
  } catch (e) {
    rows.value = [];
    options.value = [];
    error.value = (e as Error).message;
  }
}

function edit(role?: Role) {
  id.value = role?.id ?? '';
  name.value = role?.name ?? '';
  access.value = role?.permissions.filter(code => code.endsWith('.Access')) ?? [];
  functions.value = role?.permissions.filter(code => !code.endsWith('.Access')) ?? [];
  error.value = '';
  open.value = true;
}

async function save(remove?: string) {
  if (saving.value) return;
  saving.value = true;
  error.value = '';
  try {
    if (remove) await adminApi(`roles/${remove}`, 'DELETE');
    else if (id.value) await adminApi(`roles/${id.value}`, 'PUT', { permissions: [...access.value, ...functions.value] });
    else await adminApi('roles', 'POST', { name: name.value, permissions: [...access.value, ...functions.value] });
    open.value = false;
    await load();
  } catch (e) {
    error.value = (e as Error).message;
  } finally {
    saving.value = false;
  }
}

const application = ref('IAM');
const applications = computed(() => options.value
  .filter(code => code.endsWith('.Access'))
  .map(code => ({ value: code.slice(0, -'.Access'.length) })));
const catalog = ref<RoleFeatures>();
const optionTarget = ref<FeatureTarget>();
const featureError = ref('');
const contributionKeys = computed(() => Object.keys(catalog.value?.contributions ?? {}));
const fieldKeys = computed(() => Object.keys(catalog.value?.readOptions ?? {}));
type FeatureValues = {
  policy?: RowPolicy;
  features: string[];
  machineSubjects: string[];
  writes: string[];
  exports: string[];
  queries: string[];
} & Partial<Record<`scope${number}` | `read${number}`, string>>;
const [FeatureForm, featureFormApi] = useForm<FeatureValues>(
  computed(() => featureForm(catalog.value?.available ?? {}, contributionKeys.value,
    catalog.value?.readOptions, catalog.value?.policies, catalog.value?.writeOptions,
    catalog.value?.businessOptions, optionTarget.value, catalog.value?.exportOptions, catalog.value?.queryOptions)),
);
const canSimulate = computed(() => ['IAM.Users', 'IAM.Roles', 'IAM.Audit'].every(code => session.accessCodes.includes(code))
  && ['User.List', 'Role.List', 'Audit.List'].every(op => canOperate(session.accessCodes, op)));
const [SimulationForm, simulationApi] = useForm<SimulationValues>(simulationForm);
const preview = shallowRef<{ input: SimulationRequest; result: Simulation; changed: boolean }>();

const [FeatureModal, featureModalApi] = useModal<FeatureTarget>(featureModal, {
  async onOpened(scope) {
    const target = scope.getData();
    if (!target) return;
    try {
      await featureFormApi.resetForm();
      if (canSimulate.value && scope.isCurrent()) await simulationApi.resetForm();
      if (!scope.isCurrent()) return;
      const state = await getRoleFeatures(target);
      if (!scope.isCurrent()) return;
      catalog.value = state;
      await nextTick();
      if (!scope.isCurrent()) return;
      const values: FeatureValues = {
        features: [...state.features], machineSubjects: [...(state.machineSubjects ?? [])],
        writes: [...(state.writes ?? [])], exports: [...(state.exports ?? [])],
        queries: [...(state.queries ?? [])],
      };
      contributionKeys.value.forEach((key, i) => {
        values[`scope${i}`] = state.scopes?.[key];
      });
      fieldKeys.value.forEach((key, i) => {
        values[`read${i}`] = state.reads?.[key];
      });
      await featureFormApi.setValues(values);
      scope.setState({ confirmDisabled: false });
    } catch (e) {
      if (scope.isCurrent()) featureError.value = (e as Error).message;
      throw e;
    }
  },
  async onConfirm(scope) {
    const target = scope.getData();
    const values = await featureFormApi.validateAndGetValues();
    if (!scope.isCurrent() || !target || !catalog.value || !values) return;
    featureError.value = '';
    try {
      const state = catalog.value;
      const scopes: Record<string, string> = {};
      contributionKeys.value.forEach((key, i) => {
        const value = values[`scope${i}`];
        if (value && values.features.includes(state.contributions![key]!)) scopes[key] = value;
      });
      const policy = values.policy;
      const name = policy?.name.trim();
      if (policy && (!name || !validGroup(policy.condition))) {
        featureError.value = '请填写名称、日期、业务选项和所有条件组，节点总数最多 64 个。';
        return;
      }
      if (policy?.version === 0 && state.policies?.some(item => item.name === name)) {
        featureError.value = '策略名称已存在，请选择其他名称或明确修改已有策略。';
        return;
      }
      for (const key of Object.keys(scopes)) {
        if (scopes[key] !== 'new-policy') continue;
        if (policy?.version !== 0) {
          featureError.value = '请先新建共享策略，或重新选择用途范围。';
          return;
        }
        scopes[key] = 'policy:' + name;
      }
      if (policy && !Object.values(scopes).includes('policy:' + name)) {
        featureError.value = '请在已勾选功能的用途范围引用当前编辑的共享策略。';
        return;
      }
      if (values.machineSubjects.length && Object.values(scopes).some(s => s.startsWith('policy:'))) {
        featureError.value = '机器角色不能使用共享条件组。';
        return;
      }
      if (values.machineSubjects.length && Object.values(scopes).includes('self')) {
        featureError.value = '机器角色不能使用「本人」范围，请更换范围或清空机器种类。';
        return;
      }
      const reads: Record<string, string> = {};
      fieldKeys.value.forEach((key, i) => {
        const value = values[`read${i}`];
        if (value && scopes[key.slice(0, key.lastIndexOf('/'))]) reads[key] = value;
      });
      const allowed = (choices?: string[], selected?: string[], suffix = 1) => choices?.filter(key =>
        selected?.includes(key) && scopes[key.split('/').slice(0, -suffix).join('/')]);
      const change = {
        revision: state.revision, features: values.features, machineSubjects: values.machineSubjects,
        scopes: state.contributions ? scopes : undefined, reads: state.readOptions ? reads : undefined,
        policy: policy && { name: name!, version: policy.version, condition: policy.condition },
        writes: allowed(state.writeOptions, values.writes), exports: allowed(state.exportOptions, values.exports),
        queries: allowed(state.queryOptions, values.queries, 2),
      };
      if (canSimulate.value) {
        const sample = await simulationApi.validateAndGetValues();
        if (!scope.isCurrent() || !sample) return;
        const records = sample.records?.split(/[,，]/).map(r => r.trim()).filter(Boolean) ?? [];
        const subject = sample.subject?.trim();
        const api = sample.api?.trim();
        const resource = sample.resource?.trim();
        if (Object.values(sample).some(v => v?.trim()) &&
            (!records.length || records.length > 20 || !subject || !api || !resource)) {
          featureError.value = '按记录模拟需提供主体、API、资源和 1 至 20 条记录。';
          return;
        }
        const application = target.application;
        const input: SimulationRequest = {
          application, role: target.id, change,
          samples: records.map(record => ({
            application, api: api!, operation: sample.operation?.trim() || api!, resource: resource!,
            subject: subject!, organization: sample.organization || undefined, record,
          })),
        };
        const previous = preview.value;
        if (!previous || JSON.stringify(previous.input) !== JSON.stringify(input)) {
          const snapshot: SimulationRequest = JSON.parse(JSON.stringify(input));
          const result = await simulateRoleFeatures(snapshot);
          if (!scope.isCurrent()) return;
          preview.value = { input: snapshot, result, changed: !!previous };
          scope.setState({ confirmText: '确认提交' });
          return;
        }
        await commitRoleFeatures(previous.input, previous.result.baseline);
      } else {
        await updateRoleFeatures(target, change.revision, change.features, change.scopes,
          change.machineSubjects, change.reads, change.policy, change.writes, change.exports, change.queries);
      }
    } catch (e) {
      if (scope.isCurrent()) {
        featureError.value = (e as Error).message;
        preview.value = undefined;
        if (canSimulate.value) scope.setState({ confirmText: '模拟影响' });
      }
      return;
    }
    await scope.close();
  },
});

function showFeatures(role: Role | FeatureTarget) {
  const target = { id: role.id, name: role.name, application: application.value };
  optionTarget.value = target;
  catalog.value = undefined;
  featureError.value = '';
  preview.value = undefined;
  featureModalApi.setState({ confirmText: canSimulate.value ? '模拟影响' : '保存', title: `业务功能 · ${role.name} · ${application.value}` });
  featureModalApi.open(target);
}

function reloadFeatures() {
  const target = featureModalApi.getData();
  if (target) showFeatures(target);
}

onMounted(load);
</script>

<template>
  <Page>
    <Card title="角色管理">
      <template #extra>
        <label class="mr-3">业务功能所属应用
          <Select v-model:value="application" class="ml-2 min-w-28" :options="applications" show-search />
        </label>
        <Button v-if="can('Create') && can('GetPermissions')" type="primary" :disabled="!options.length || saving" @click="edit()">新增角色</Button>
      </template>
      <Alert v-if="error && !open" type="error" :message="error" />
      <Table row-key="id" :columns="columns" :data-source="rows">
        <template #bodyCell="{ column, record }">
          <template v-if="column.key === 'permissions'">
            <Tag v-for="code in record.permissions" :key="code">{{ code }}</Tag>
          </template>
          <template v-if="column.key === 'actions' && record.name !== '系统管理员'">
            <Button v-if="can('Update') && can('GetPermissions')" type="link" @click="edit(record as Role)">授权</Button>
            <Button type="link" @click="showFeatures(record as Role)">业务功能</Button>
            <Popconfirm v-if="can('Delete')" title="删除角色并撤销所有成员的对应授权？" @confirm="save(record.id)">
              <Button type="link" danger>删除</Button>
            </Popconfirm>
          </template>
        </template>
      </Table>
    </Card>
    <FeatureModal>
      <Alert v-if="featureError" type="error" :message="featureError">
        <template #action>
          <Button size="small" @click="reloadFeatures">重新读取并放弃修改</Button>
        </template>
      </Alert>
      <p class="mb-3">应用访问权请在「授权」中单独配置。勾选功能不会改变内置权限。</p>
      <p v-if="contributionKeys.length" class="mb-3">
        按功能、操作、资源、动作和用途设置范围。仅保存勾选功能的范围，留空时不授予数据。字段读取仅在对应范围内生效，留空时默认隐藏。
      </p>
      <FeatureForm />
      <template v-if="canSimulate">
        <h3 class="font-medium">授权变更影响</h3>
        <p>留空可先查看受影响的角色与成员。填写样本后可对比具体记录，编辑内容变化后需要重新模拟。</p>
        <SimulationForm />
        <Alert v-if="preview?.changed" type="info" message="配置或样本有变化，已重新模拟，请再次核对。" />
        <SimulationResult v-if="preview" :input="preview.input" :result="preview.result" />
      </template>
      <template v-if="catalog">
        <p v-if="!Object.keys(catalog.available).length">此应用尚未发布业务功能。</p>
        <h3 class="font-medium">关联入口（只读）</h3>
        <p v-if="!catalog.apis.length">暂无关联入口</p>
        <div v-for="api in catalog.apis" :key="api.code" class="border-b py-3">
          <strong>{{ api.name }}</strong> · {{ api.code }}
          <Tag v-if="!api.enabled">未向用户开放</Tag>
          <p>普通关联 {{ describeRule(api.linkedFeatures) }}</p>
          <p v-if="api.requiredFeatures">强制功能 {{ describeRule(api.requiredFeatures) }}</p>
          <p v-if="api.permissions.length">必需权限 {{ api.permissions.join(' 且 ') }}</p>
        </div>
      </template>
    </FeatureModal>
    <Modal v-model:open="open" :title="id ? '编辑授权' : '新增角色'" ok-text="保存"
      :confirm-loading="saving" @ok="save()">
      <Alert v-if="error" type="error" :message="error" />
      <Input v-model:value="name" placeholder="角色名称" :disabled="!!id" :maxlength="64" />
      <h4 class="mt-4">应用访问权</h4>
      <CheckboxGroup v-model:value="access" :options="options.filter(code => code.endsWith('.Access'))" />
      <h4 class="mt-4">功能权限（需另有应用访问权）</h4>
      <CheckboxGroup v-model:value="functions" :options="options.filter(code => !code.endsWith('.Access'))" />
    </Modal>
  </Page>
</template>
