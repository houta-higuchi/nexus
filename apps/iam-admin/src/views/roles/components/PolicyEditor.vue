<script setup lang="ts">
import type { FeatureTarget, RoleFeatures, RowPolicy } from '#/api/role-features';

import { group } from '../config/conditions';
import ConditionGroupEditor from './ConditionGroupEditor.vue';

defineOptions({ inheritAttrs: false });
const props = defineProps<{
  policies: RowPolicy[];
  options: NonNullable<RoleFeatures['businessOptions']>;
  target?: FeatureTarget;
}>();
const model = defineModel<RowPolicy>();

function edit(value: string) {
  model.value = value === 'new' ? { name: '', condition: group(), version: 0 }
    : props.policies.find(policy => 'policy:' + policy.name === value);
}
</script>

<template>
  <div class="w-full space-y-2">
    <select class="w-full rounded border p-2" aria-label="编辑共享策略"
      :value="model ? model.version ? 'policy:' + model.name : 'new' : ''"
      @change="edit(($event.target as HTMLSelectElement).value)">
      <option value="">仅在用途范围引用，不修改策略</option>
      <option value="new">新建共享策略</option>
      <option v-for="policy in policies" :key="policy.name" :value="'policy:' + policy.name">修改 · {{ policy.name }}</option>
    </select>
    <template v-if="model">
      <p v-if="model.version" class="text-orange-600">修改将同时影响所有引用此策略的角色。</p>
      <template v-else>
        <input class="w-full rounded border p-2" aria-label="策略名称" placeholder="策略名称" maxlength="64"
          :value="model.name" @input="model = { ...model, name: ($event.target as HTMLInputElement).value }" />
        <p>请在下方至少一个用途范围选择「本次新建的策略」。</p>
      </template>
      <ConditionGroupEditor :options="options" :target="target" :model-value="model.condition" :depth="1"
        @update:model-value="model = { ...model!, condition: $event }" />
    </template>
  </div>
</template>
