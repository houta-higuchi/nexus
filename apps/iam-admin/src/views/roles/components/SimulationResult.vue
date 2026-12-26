<script setup lang="ts">
import type { Simulation, SimulationRequest } from '#/api/role-features';

import { Alert, Tag } from 'ant-design-vue';

import { labels, levels, outcomes, queryLabels } from '../../explanations/config/explanation';
import { changes } from '../config/simulation';

defineProps<{ input: SimulationRequest; result: Simulation }>();
</script>

<template>
  <section class="mb-4 rounded border p-3">
    <h3 class="mb-2 font-medium">上次模拟结果 · 尚未保存</h3>
    <p>受影响角色 · {{ result.roles.map(role => role.name).join('、') }}</p>
    <p v-for="(member, index) in result.members" :key="index" class="break-all">
      {{ result.roles.find(role => role.id === member.role)?.name }} · {{ labels[member.source] }}
      · 成员 {{ member.subject }} · {{ member.organization || '全局' }}
    </p>
    <Alert v-if="result.incomplete" type="warning" message="部分成员或范围无法确认，仅显示可核对的结果。" />
    <p v-if="!result.records.length">未指定记录，无法确认行和字段变化。</p>
    <div v-for="(row, index) in result.records" :key="index" class="border-t py-2">
      <Tag :color="row.change === 'added' ? 'green' : row.change === 'removed' ? 'red' : 'default'">
        {{ changes[row.change] }}
      </Tag>
      {{ input.samples[index]?.operation }} · {{ input.samples[index]?.record }}
      <div v-for="(side, i) in [row.before, row.after]" :key="i">
        {{ i ? '候选' : '基线' }} · {{ outcomes[side.outcome] }}
        <span v-for="(level, field) in side.fields" :key="field" class="ml-2">{{ field }} · {{ levels[level] }}</span>
        <span v-if="side.writableFields?.length"> · 可写 {{ side.writableFields.join('、') }}</span>
        <p v-for="(permissions, field) in side.queryFields" :key="field">
          本行查询 · {{ field }} · {{ permissions.map(key => queryLabels[key]).join('、') }}
        </p>
        <p v-for="(reason, j) in side.reasons.filter(r => r.stage === 'source')" :key="j">
          {{ reason.assignment }} · {{ reason.feature }} · {{ labels[reason.code] }}
        </p>
      </div>
    </div>
  </section>
</template>
