<script setup lang="ts">
import type { FormConfig, FormSchema } from '#/hooks/form';

import { computed, ref } from 'vue';

import { z } from '#/adapter/form';
import { useForm } from '#/hooks/form';

interface Profile {
  name: string;
  active: boolean;
  department?: string;
}

// 由测试控制异步校验何时结束，允许用户在等待期间继续输入。
let checkName: (() => Promise<boolean>) | undefined;
function delayNameCheck(check: () => Promise<boolean>) {
  checkName = check;
}

const submissions: Profile[] = [];
const detailed = ref(false);
const department: FormSchema = {
  component: 'ApiSelect',
  fieldName: 'department',
  label: '部门',
  componentProps: {
    api: async () => [{ id: 'sales', name: '销售部' }],
    labelField: 'name',
    valueField: 'id',
  },
  dependencies: {
    triggerFields: ['active'],
    if: (values) => values.active === true,
  },
};
const profileConfig = computed<FormConfig>(() => ({
  schema: [
    {
      component: 'Input',
      fieldName: 'name',
      label: '姓名',
      defaultValue: '小王',
      rules: z.string().min(2, '请填写完整姓名').refine(() => checkName?.() ?? true),
    },
    { component: 'Switch', fieldName: 'active', label: '启用', defaultValue: false },
    ...(detailed.value ? [department] : []),
  ],
}));
const [ProfileForm, profileApi] = useForm<Profile>(profileConfig, {
  onSubmit(values) {
    submissions.push(values);
  },
});

interface Search {
  keyword: string;
}

const searches: string[] = [];
const searchConfig: FormConfig = {
  showDefaultActions: true,
  submitOnEnter: true,
  submitOnChange: new URLSearchParams(location.search).has('auto'),
  submitButtonOptions: { content: '查询用户' },
  resetButtonOptions: { content: '重置查询' },
  schema: [
    {
      component: 'Input',
      fieldName: 'keyword',
      label: '关键词',
      defaultValue: '初值',
      rules: z.string().min(2, '关键词过短'),
    },
  ],
};
const [SearchForm, searchApi] = useForm<Search>(searchConfig, {
  onSubmit({ keyword }) {
    searches.push('查询' + keyword);
  },
  async onReset() {
    searches.push('重置' + (await searchApi.getValues()).keyword);
  },
});

Object.assign(window, { delayNameCheck, profileApi, submissions, searchApi, searches });
</script>

<template>
  <button @click="detailed = !detailed">切换详情</button>
  <section aria-label="资料">
    <ProfileForm />
  </section>
  <section aria-label="查询">
    <SearchForm />
  </section>
</template>
