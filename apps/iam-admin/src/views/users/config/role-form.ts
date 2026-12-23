import type { FormConfig } from '#/hooks';

export function getRoleFormConfig(names: string[]): FormConfig {
  return {
    layout: 'vertical',
    schema: [
      {
        fieldName: 'roles',
        component: 'Select',
        label: '角色',
        defaultValue: [],
        componentProps: {
          mode: 'multiple',
          placeholder: '无角色',
          options: names.map((value) => ({ label: value, value })),
        },
      },
    ],
  };
}
