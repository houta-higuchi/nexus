import type { FormConfig, ModalConfig } from '#/hooks';

import { fields } from './columns';

export const exportModal = {
  title: '导出商品',
  confirmText: '下载文件',
} satisfies ModalConfig;

export function exportForm(available: string[]): FormConfig {
  return {
    layout: 'vertical',
    schema: [{
      component: 'CheckboxGroup',
      fieldName: 'columns',
      label: '导出字段',
      defaultValue: [],
      rules: 'required',
      componentProps: {
        options: fields.filter(({ field }) => available.includes(field))
          .map(({ field, title }) => ({ label: title, value: field })),
      },
    }],
  };
}
