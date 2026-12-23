import type { FormConfig } from '#/hooks';

export const searchFormConfig = {
  layout: 'inline',
  showCollapseButton: false,
  submitOnChange: false,
  showDefaultActions: true,
  submitOnEnter: true,
  submitButtonOptions: { content: '搜索' },
  resetButtonOptions: { content: '重置查询' },
  schema: [
    {
      fieldName: 'userName',
      component: 'Input',
      label: '用户名',
      defaultValue: '',
      componentProps: { allowClear: true, placeholder: '按用户名搜索' },
    },
  ],
} satisfies FormConfig;
