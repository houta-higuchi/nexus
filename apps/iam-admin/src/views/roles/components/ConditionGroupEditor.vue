<script setup lang="ts">
import type { Comparison, ConditionGroup, FeatureTarget, RoleFeatures } from '#/api/role-features';

import { computed } from 'vue';

import { comparisonsFor, group } from '../config/conditions';

import BusinessOptionPicker from './BusinessOptionPicker.vue';

const props = defineProps<{
  depth: number;
  options: NonNullable<RoleFeatures['businessOptions']>;
  target?: FeatureTarget;
}>();
const comparisons = computed(() => comparisonsFor(props.options));
const model = defineModel<ConditionGroup>({ required: true });

function replace(index: number, child?: Comparison | ConditionGroup) {
  const children = [...model.value.children];
  if (child) children[index] = child;
  else children.splice(index, 1);
  model.value = { ...model.value, children };
}

function option(child: Comparison) {
  return comparisons.value.findIndex(({ rule }) => {
    if (rule.type === 'relation' || child.type === 'relation') return rule.type === child.type;
    if (rule.field !== child.field) return false;
    return 'value' in rule || ('binding' in child && rule.operator === child.operator && rule.binding === child.binding);
  });
}
</script>

<template>
  <div class="space-y-2 rounded border-l-2 border-blue-300 bg-blue-50/40 p-2 dark:bg-slate-900/40">
    <div class="flex flex-wrap items-center gap-2">
      <select aria-label="组合方式" :value="model.type"
        @change="model = { ...model, type: ($event.target as HTMLSelectElement).value === 'or' ? 'or' : 'and' }">
        <option value="and">全部满足（与）</option>
        <option value="or">任一满足（或）</option>
      </select>
      <button type="button" class="text-primary" @click="replace(model.children.length, group().children[0])">添加条件</button>
      <button v-if="depth < 5" type="button" class="text-primary" @click="replace(model.children.length, group())">添加子组</button>
    </div>
    <p v-if="!model.children.length">请添加至少一个条件。</p>
    <div v-for="(child, index) in model.children" :key="index" class="flex flex-wrap items-center gap-2">
      <ConditionGroupEditor v-if="'children' in child" :options="options" :target="target" :model-value="child" :depth="depth + 1"
        class="min-w-0 flex-1" @update:model-value="replace(index, $event)" />
      <template v-else>
        <select aria-label="比较条件" :value="option(child)"
          @change="replace(index, { ...comparisons[Number(($event.target as HTMLSelectElement).value)]!.rule })">
          <option v-for="(entry, i) in comparisons" :key="i" :value="i">{{ entry.label }}</option>
        </select>
        <BusinessOptionPicker
          v-if="target && child.type === 'comparison' && (child.field === 'projectId' || child.field === 'organizationId')"
          :key="child.field" :options="options" :target="target" :field="child.field"
          :model-value="child.value" @update:model-value="replace(index, { ...child, value: $event })" />
        <template v-if="child.type === 'comparison' && child.field === 'businessDate'">
          <select aria-label="日期比较" :value="child.operator"
            @change="replace(index, { ...child, operator: ($event.target as HTMLSelectElement).value as 'eq' | 'ge' | 'le' })">
            <option value="eq">等于</option>
            <option value="le">不晚于</option>
            <option value="ge">不早于</option>
          </select>
          <input type="date" aria-label="业务日期" :value="child.value"
            @input="replace(index, { ...child, value: ($event.target as HTMLInputElement).value })" />
        </template>
      </template>
      <button type="button" class="text-red-600" @click="replace(index)">移除</button>
    </div>
  </div>
</template>

<style scoped>
select, input { max-width: 100%; padding: 4px; border: 1px solid #94a3b8; border-radius: 4px; }
</style>
