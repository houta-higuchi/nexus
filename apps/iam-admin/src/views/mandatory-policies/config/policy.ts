import type { FormConfig, ModalConfig } from '#/hooks';

import { z } from '#/adapter/form';

const code = z.string().trim().min(1, '请填写编码').refine(
  value => !['.', '..'].includes(value) && !value.includes('/'), '请填写有效的编码',
);

export const searchForm = {
  layout: 'vertical',
  wrapperClass: 'grid-cols-1 md:grid-cols-3',
  showCollapseButton: false,
  showDefaultActions: true,
  submitButtonOptions: { content: '读取策略' },
  schema: [
    { fieldName: 'application', label: '应用', component: 'Input', rules: code, componentProps: { placeholder: '应用编码' } },
    { fieldName: 'module', label: '模块', component: 'Input', rules: code, componentProps: { placeholder: '模块编码' } },
    { fieldName: 'resource', label: '资源', component: 'Input', rules: code, componentProps: { placeholder: '资源编码' } },
  ],
} satisfies FormConfig;

export const policyModal = { title: '设置强制策略', confirmText: '保存策略' } satisfies ModalConfig;

export function policyForm(executors: string[]): FormConfig {
  return {
    layout: 'vertical',
    schema: [
      {
        fieldName: 'executor', label: '执行器', component: 'Select', rules: 'selectRequired',
        componentProps: { options: executors.map(value => ({ label: value, value })) },
      },
      {
        fieldName: 'companyId', label: '公司标识', component: 'Input',
        rules: z.string().trim().uuid('请填写公司的 UUID'), componentProps: { placeholder: '公司 UUID' },
      },
      {
        fieldName: 'maximumLevel', label: '最高密级', component: 'InputNumber',
        rules: z.number().int().min(0).max(2147483647), componentProps: { min: 0, step: 1, precision: 0 },
      },
    ],
  };
}
