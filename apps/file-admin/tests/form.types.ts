import type { FormApi, FormConfig, FormSchema } from '#/hooks/form';

// 仅由 vue-tsc 检查，不挂载测试页面。
declare const api: FormApi<{ name: string }>;
const draft: Promise<{ name?: string }> = api.getValues();
const valid: Promise<undefined | { name: string }> = api.validateAndGetValues();
export { draft, valid };

// @ts-expect-error 不能回填错误类型
api.setValues({ name: 1 });
// @ts-expect-error 业务事件必须通过第二个参数传入
export const callback: FormConfig = { schema: [], handleSubmit() {} };
// @ts-expect-error 未注册的适配器组件
export const unknown: FormSchema = { fieldName: 'name', component: 'Inpt' };
// @ts-expect-error 输入框的长度必须是数字
export const invalid: FormSchema = { fieldName: 'name', component: 'Input', componentProps: { maxlength: true } };
