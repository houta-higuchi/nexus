import type { FormConfig } from '#/hooks';

import { z } from '#/adapter/form';

const uuid = z.string().trim().uuid('请填写有效的 UUID').or(z.literal('')).optional();

export interface SimulationValues {
  subject?: string;
  organization?: string;
  api?: string;
  operation?: string;
  resource?: string;
  records?: string;
}

export const simulationForm: FormConfig = {
  layout: 'vertical',
  wrapperClass: 'grid-cols-1 md:grid-cols-2',
  schema: [
    { fieldName: 'subject', label: '主体', component: 'Input', rules: uuid,
      componentProps: { placeholder: '用户 UUID' } },
    { fieldName: 'organization', label: '选中组织', component: 'Input', rules: uuid,
      componentProps: { placeholder: '组织 UUID' } },
    { fieldName: 'api', label: 'API', component: 'Input', componentProps: { placeholder: 'API 编码' } },
    { fieldName: 'operation', label: '业务操作', component: 'Input', componentProps: { placeholder: '默认与 API 编码相同' } },
    { fieldName: 'resource', label: '资源', component: 'Input', componentProps: { placeholder: '资源编码' } },
    { fieldName: 'records', label: '记录（最多 20 条）', component: 'Input',
      componentProps: { placeholder: '记录标识，多个用逗号分隔' } },
  ],
};

export const changes = {
  added: '新增', removed: '失去', changed: '字段变化', unchanged: '无变化', indeterminate: '无法确认',
};
