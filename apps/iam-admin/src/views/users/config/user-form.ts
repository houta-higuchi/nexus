import type { FormConfig } from '#/hooks';

import { z } from '#/adapter/form';

import { getPasswordField } from './password-form';

export function getUserFormConfig(editing: boolean): FormConfig {
  return {
    layout: 'vertical',
    schema: [
      {
        fieldName: 'userName',
        component: 'Input',
        label: '用户名',
        defaultValue: '',
        componentProps: { maxlength: 256 },
        rules: z.string().regex(/\S/, '请输入用户名'),
      },
      {
        fieldName: 'name',
        component: 'Input',
        label: '姓名',
        defaultValue: '',
        componentProps: { maxlength: 64 },
        rules: z.string().regex(/\S/, '请输入姓名'),
      },
      ...(editing ? [] : [getPasswordField('初始密码')]),
      {
        fieldName: 'email',
        component: 'Input',
        label: '邮箱',
        defaultValue: '',
        componentProps: { maxlength: 256 },
      },
      {
        fieldName: 'phoneNumber',
        component: 'Input',
        label: '手机号',
        defaultValue: '',
        componentProps: { maxlength: 16 },
      },
    ],
  };
}
