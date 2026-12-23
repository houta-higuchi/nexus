<script setup lang="ts">
import { z } from '#/adapter/form';
import { useForm, useModal } from '#/hooks';

interface FileName {
  name: string;
}

const submissions: string[] = [];
const [NameForm, nameFormApi] = useForm<FileName>(
  {
    schema: [
      {
        fieldName: 'name',
        label: '文件名',
        component: 'Input',
        defaultValue: '',
        rules: z.string().min(2, '文件名过短'),
      },
    ],
  },
  {
    onSubmit({ name }) {
      submissions.push('独立提交' + name);
    },
  },
);

const [NameModal, nameModalApi] = useModal<FileName>(
  { title: '重命名', confirmText: '保存' },
  {
    async onOpened(scope) {
      await nameFormApi.resetForm();
      const file = scope.getData();
      if (file && scope.isCurrent()) await nameFormApi.setValues(file);
    },
    async onConfirm(scope) {
      const values = await nameFormApi.validateAndGetValues();
      if (!values || !scope.isCurrent()) return;
      submissions.push('确认' + values.name);
      await scope.close();
    },
  },
);

Object.assign(window, { submissions });
</script>

<template>
  <button @click="nameModalApi.open({ name: '季度报表' })">编辑文件名</button>
  <NameModal>
    <NameForm />
  </NameModal>
</template>
