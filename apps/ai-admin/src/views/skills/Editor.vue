<script setup lang="ts">
import { Input, Textarea } from 'ant-design-vue';
import type { Directory, Entry } from '../../skills';
import type { Fields } from './config/form';

const form = defineModel<Fields>({ required: true });
defineProps<{ busy: boolean; current?: Entry; data: Directory; duplicate?: boolean }>();
</script>

<template>
  <fieldset :disabled="busy">
    <label>技能目录名<Input v-model:value="form.name" :disabled="!!current" placeholder="与 name 一致，小写字母、数字和连字符" /></label>
    <p v-if="duplicate">同名技能已存在，请选择已有技能或修改目录名和 name。</p>
    <label>SKILL.md<Textarea v-model:value="form.markdown" :rows="8" /></label>
    <label>静态资源 JSON<Textarea v-model:value="form.resources" :rows="3" placeholder='{"references/check.md":"核对步骤"}' /></label>
    <label>必需工具<Input v-model:value="form.required" placeholder="多个工具用逗号分隔" /></label>
    <label>可选工具<Input v-model:value="form.optional" placeholder="多个工具用逗号分隔，缺失时降级" /></label>
    <label>自动匹配<Input v-model:value="form.trigger" :maxlength="64" placeholder="问题关键词，* 表示默认，留空仅手动" /></label>
    <label>互斥组<Input v-model:value="form.group" :maxlength="64" placeholder="小写字母、数字和连字符，留空允许组合" /></label>
    <label v-for="item in data.targets" :key="item.assistantId">
      <input v-model="form.bindings" type="checkbox" :value="item.assistantId" />绑定 {{ item.assistantId }}
      · {{ item.tools.map(tool => tool.name + ' v' + tool.version).join('、') || '无可用工具' }}
    </label>
  </fieldset>
</template>

<style scoped>
fieldset { margin: 16px 0; border: none; padding: 0; min-width: 0; }
label { display: block; margin: 10px 0; }
textarea { font-family: monospace; }
</style>
