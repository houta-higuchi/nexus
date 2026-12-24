import type { FormConfig, ModalConfig } from '#/hooks';
import { z } from '#/adapter/form';

export function copyForm(options: { label: string; value: number; disabled: boolean }[]): FormConfig {
  return { schema: [{
    fieldName: 'tags', component: 'CheckboxGroup', label: '复制标签', defaultValue: [],
    componentProps: { options },
  }] };
}

export const copyModal = { title: '创建独立副本', confirmText: '复制', fullscreenButton: false } satisfies ModalConfig;

export const nameForm = {
  schema: [{
    fieldName: 'name', component: 'Input', defaultValue: '', label: '名称',
    rules: z.string().refine(name => !!name.trim(), '请输入名称'),
  }],
} satisfies FormConfig;

export const nameModal = {
  title: '重命名', confirmText: '保存', fullscreenButton: false,
} satisfies ModalConfig;
