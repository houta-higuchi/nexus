import type { FormConfig } from '#/hooks';
import { uuid } from '#/api/file/version-grants';

export const search = {
  layout: 'inline', showCollapseButton: false, showDefaultActions: true, submitOnEnter: true,
  commonConfig: { labelWidth: 48 },
  submitButtonOptions: { content: '查询获准版本' },
  schema: [
    { fieldName: 'fileId', label: '文件', component: 'Input', rules: uuid,
      componentProps: { placeholder: '文件 UUID', style: { width: 'min(328px, 56vw)' } } },
  ],
} satisfies FormConfig;
