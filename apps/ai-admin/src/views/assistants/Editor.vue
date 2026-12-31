<script setup lang="ts">
import { Input, Textarea } from 'ant-design-vue';
import type { AssistantRelease } from '../../assistants';
import { audiences, modes } from './config/options';
import type { Fields } from './config/form';

const form = defineModel<Fields>({ required: true });
defineProps<{ busy: boolean; selected?: AssistantRelease }>();
</script>

<template>
  <div class="fields">
    <label>助手标识<Input v-model:value="form.id" :disabled="busy || !!selected" :maxlength="32"
      placeholder="小写字母开头，可含数字和连字符" /></label>
    <label>助手名称<Input v-model:value="form.name" :disabled="busy" :maxlength="32" /></label>
    <label class="wide">提示词<Textarea v-model:value="form.prompt" :disabled="busy" :rows="3" :maxlength="200"
      placeholder="请输入合成提示词，最多 200 字" /></label>
    <label>准入范围
      <select v-model="form.audience" :disabled="busy || form.id === 'repair'">
        <option v-for="(label, key) in audiences" :key="key" :value="key">{{ label }}</option>
      </select>
    </label>
    <fieldset><legend>允许模型</legend>
      <label v-for="(label, mode) in modes" :key="mode">
        <input v-model="form.choices" type="checkbox" :value="mode" :disabled="busy || mode === 'auto'" />{{ label }}
      </label>
    </fieldset>
  </div>
</template>

<style scoped>
.fields { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; margin: 18px 0; }
.wide { grid-column: 1 / -1; }
select { display: block; width: 100%; border: 1px solid hsl(var(--border)); border-radius: 6px; padding: 6px; }
fieldset { border: none; padding: 0; margin: 0; min-width: 0; }
fieldset label { display: inline-block; margin-right: 10px; }
@media (max-width: 620px) { .fields { grid-template-columns: minmax(0, 1fr); } }
</style>
