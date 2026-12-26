import type { FormConfig } from '#/hooks';

import { z } from '#/adapter/form';

const required = z.string().trim().min(1, '请填写此项');
const id = z.string().trim().uuid('请填写有效的 UUID');

type Option = { label: string; value: string };

export const lookupForm: FormConfig = {
  showDefaultActions: true,
  showCollapseButton: false,
  submitButtonOptions: { content: '搜索用户' },
  schema: [
    { fieldName: 'name', label: '用户名', component: 'Input', rules: required,
      componentProps: { placeholder: '输入用户名' } },
  ],
};

export function explanationForm(organizations: Option[]): FormConfig {
  return {
    layout: 'vertical',
    wrapperClass: 'grid-cols-1 md:grid-cols-2 xl:grid-cols-3',
    showCollapseButton: false,
    showDefaultActions: true,
    submitButtonOptions: { content: '解释权限' },
    schema: [
      { fieldName: 'subject', label: '主体', component: 'Input', rules: id,
        componentProps: { placeholder: '用户 UUID' } },
      { fieldName: 'organization', label: '选中组织（留空使用全部授权）', component: 'AutoComplete',
        rules: id.or(z.literal('')).optional(), componentProps: { placeholder: '组织 UUID', options: organizations } },
      { fieldName: 'application', label: '应用', component: 'Input', rules: required, componentProps: { placeholder: '应用编码' } },
      { fieldName: 'api', label: 'API', component: 'Input', rules: required, componentProps: { placeholder: 'API 编码' } },
      { fieldName: 'operation', label: '业务操作', component: 'Input', rules: required, componentProps: { placeholder: '操作编码' } },
      { fieldName: 'resource', label: '资源', component: 'Input', rules: required, componentProps: { placeholder: '资源编码' } },
      { fieldName: 'record', label: '具体记录', component: 'Input', rules: required.max(256), componentProps: { placeholder: '记录标识' } },
    ],
  };
}

export const outcomes = { allow: '允许', deny: '拒绝', indeterminate: '无法确定' };
export const levels = { hidden: '隐藏', masked: '脱敏', plain: '明文' };
export const labels: Record<string, string> = {
  active: '账号有效', admitted: '应用准入通过', denied: '未通过', granted: '已获得', matched: '命中',
  outsideRange: '不在授权范围内', selected: '按选中组织收窄', satisfied: '满足', unavailable: '业务关系或资源无法确认',
  delegation: '管理委派', field: '字段', identity: '身份', application: '应用', feature: '功能', mandatory: '强制条件', operation: '操作',
  resource: '业务资源', row: '记录', source: '角色来源', visibility: '可见性',
  assignment: '组织分配', global: '全局分配', position: '岗位继承',
  self: '本人', organization: '组织', subtree: '组织及下级', all: '全部',
};

export const queryLabels: Record<string, string> = { filter: '筛选', sort: '排序', aggregate: '分组统计' };
