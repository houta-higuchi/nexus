import type { FormConfig, FormSchema } from '#/hooks';

import { z } from '#/adapter/form';

export function getPasswordField(label: string): FormSchema {
  return {
    fieldName: 'password',
    component: 'InputPassword',
    label,
    defaultValue: '',
    componentProps: {
      autocomplete: 'new-password',
      maxlength: 128,
      placeholder: `${label}，15 至 128 位`,
    },
    rules: z.string().refine(
      (value) => value.length >= 15 && value.length <= 128 && !!value.trim(),
      '请输入 15 至 128 位密码',
    ),
  };
}

export const passwordFormConfig = {
  layout: 'vertical',
  schema: [getPasswordField('临时密码')],
} satisfies FormConfig;
