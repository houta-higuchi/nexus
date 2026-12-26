import type { FormConfig } from '#/hooks';

import { z } from '#/adapter/form';

import { getPasswordField } from './password-form';

// 与 IAM UserAdministration 对空值、保留邮箱后缀和电话分机号的处理一致。
function validEmail(value: string) {
  const email = value.trim();
  return !email || (email.length <= 256
    && /^[^@\r\n]+@[^@\r\n]+$/.test(email)
    && !email.toLowerCase().endsWith('@nexus.invalid'));
}

function validPhone(value: string) {
  const phone = value.trim();
  if (!phone) return true;
  const number = phone.replaceAll('+', '').replace(/(?:ext\.?|x)\s*\p{Nd}+$/iu, '');
  return phone.length <= 16 && /\p{Nd}/u.test(number) && /^[\p{Nd}\s().-]+$/u.test(number);
}

export function getUserFormConfig(editing: boolean, writable?: string[]): FormConfig {
  const config: FormConfig = {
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
        rules: z.string().refine(validEmail, '请输入有效邮箱'),
      },
      {
        fieldName: 'phoneNumber',
        component: 'Input',
        label: '手机号',
        defaultValue: '',
        componentProps: { maxlength: 16 },
        rules: z.string().refine(validPhone, '请输入有效手机号'),
      },
    ],
  };
  if (editing && writable) config.schema = config.schema.filter(item => writable.includes(item.fieldName));
  return config;
}
