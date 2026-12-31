<script setup lang="ts">
import type { MandatoryPolicy, PolicyValues, ResourceKey } from '#/api/mandatory-policies';

import { computed, ref, shallowRef } from 'vue';

import { Page } from '@vben/common-ui';
import { Alert, Button, Card, Descriptions, DescriptionsItem } from 'ant-design-vue';

import { getMandatoryPolicy, updateMandatoryPolicy } from '#/api/mandatory-policies';
import { useForm, useModal } from '#/hooks';

import { policyForm, policyModal, searchForm } from './config/policy';

const current = shallowRef<ResourceKey>();
const policy = shallowRef<MandatoryPolicy>();
const reading = ref(false);
const readError = ref('');
let request = 0;

function clear() {
  request++;
  current.value = undefined;
  policy.value = undefined;
  readError.value = '';
  reading.value = false;
}

async function load(key: ResourceKey) {
  clear();
  current.value = key;
  const id = request;
  reading.value = true;
  try {
    const result = await getMandatoryPolicy(key);
    if (id === request) policy.value = result;
  } catch (error) {
    if (id === request) readError.value = (error as Error).message;
  } finally {
    if (id === request) reading.value = false;
  }
}

const [SearchForm] = useForm<ResourceKey>(searchForm, { onSubmit: load, onReset: clear });

const saveError = ref('');
const [PolicyForm, form] = useForm<PolicyValues>(computed(() => policyForm(policy.value?.executors ?? [])));
const [PolicyModal, modal] = useModal<{ key: ResourceKey; state: MandatoryPolicy }>(policyModal, {
  async onOpened(scope) {
    const context = scope.getData();
    if (!context) return;
    saveError.value = '';
    const { state } = context;
    await form.resetForm();
    if (!scope.isCurrent()) return;
    await form.setValues({
      companyId: state.companyId ?? undefined,
      executor: state.executor ?? state.executors[0],
      maximumLevel: state.maximumLevel ?? undefined,
    });
  },
  async onConfirm(scope) {
    const context = scope.getData();
    const values = await form.validateAndGetValues();
    if (!context || !scope.isCurrent() || !values) return;
    saveError.value = '';
    try {
      await updateMandatoryPolicy(context.key, context.state.version, values);
    } catch (error) {
      if (scope.isCurrent()) saveError.value = (error as Error).message;
      return;
    }
    if (!scope.isCurrent()) return;
    await scope.close();
    await load(context.key);
  },
});

async function reload() {
  const context = modal.getData();
  if (!context) return;
  await modal.close();
  await load(context.key);
}
</script>

<template>
  <Page>
    <Card title="强制策略">
      <p class="mb-4 text-muted-foreground">公司与密级限制适用于所有角色，包括拥有全部数据范围的角色。</p>
      <SearchForm />
      <Alert v-if="readError" type="error" :message="readError">
        <template #action><Button v-if="current" @click="load(current)">重试读取</Button></template>
      </Alert>
      <p v-if="reading">正在读取策略…</p>
    </Card>
    <Card v-if="current && policy" class="mt-4" :title="`${current.application} / ${current.module} / ${current.resource} · 策略版本 ${policy.version}`">
      <template #extra>
        <Button type="primary" :disabled="!policy.executors.length" @click="modal.open({ key: current, state: policy })">
          {{ policy.version ? '修改策略' : '设置策略' }}
        </Button>
      </template>
      <Descriptions v-if="policy.version" bordered :column="1">
        <DescriptionsItem label="执行器">{{ policy.executor }}</DescriptionsItem>
        <DescriptionsItem label="公司标识">{{ policy.companyId }}</DescriptionsItem>
        <DescriptionsItem label="最高密级">{{ policy.maximumLevel }}</DescriptionsItem>
      </Descriptions>
      <p v-else>该资源尚未设置强制策略。</p>
      <Alert v-if="!policy.executors.length" type="warning" message="当前资源没有可用的执行器，请核对模块登记和执行能力。" />
    </Card>
    <PolicyModal>
      <PolicyForm />
      <p class="text-muted-foreground">保存后，下一次独立访问将使用新策略。</p>
      <Alert v-if="saveError" class="mt-3" type="error" :message="saveError">
        <template #action><Button @click="reload">放弃修改并重新读取</Button></template>
      </Alert>
    </PolicyModal>
  </Page>
</template>
