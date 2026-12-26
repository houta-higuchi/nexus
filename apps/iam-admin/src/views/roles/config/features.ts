import type { FeatureRule, FeatureTarget, RoleFeatures, RowPolicy } from '#/api/role-features';
import type { FormConfig, FormSchema, ModalConfig } from '#/hooks';

import { markRaw } from 'vue';

import { queryLabels } from '../../explanations/config/explanation';
import PolicyEditor from '../components/PolicyEditor.vue';

export const featureModal = {
  title: '业务功能',
  confirmText: '保存',
} satisfies ModalConfig;

export function featureForm(available: Record<string, string>, keys: string[],
  readOptions: RoleFeatures['readOptions'] = {}, policies: RowPolicy[] = [], writeOptions: string[] = [],
  options: RoleFeatures['businessOptions'] = {}, target?: FeatureTarget, exportOptions: string[] = [],
  queryOptions: string[] = []): FormConfig {
  const ranges = keys.map((key, index): FormSchema => ({
    component: 'Select',
    componentProps: {
      allowClear: true,
      options: [
        { label: '本人', value: 'self' },
        ...policies.map(p => ({ label: '共享 · ' + p.name, value: 'policy:' + p.name })),
        { label: '本次新建的策略', value: 'new-policy' },
        { label: '授权组织', value: 'organization' },
        { label: '授权组织及子树', value: 'subtree' },
        { label: '全部（受分配边界限制）', value: 'all' },
      ],
      placeholder: '未授权数据范围',
    },
    fieldName: `scope${index}`,
    label: key.split('/').map(decodeURIComponent).join(' · '),
  }));
  const labels = { hidden: '隐藏', masked: '脱敏', plain: '明文' };
  const fields = Object.entries(readOptions).map(([key, modes], index): FormSchema => ({
    component: 'Select',
    componentProps: {
      allowClear: true,
      options: modes.map(value => ({ label: labels[value], value })),
      placeholder: '默认隐藏',
    },
    fieldName: `read${index}`,
    label: `读取 · ${key.split('/').map(decodeURIComponent).join(' · ')}`,
  }));
  function labelFor(value: string, query: boolean) {
    const parts = value.split('/').map(decodeURIComponent);
    if (query) {
      const permission = parts.pop()!;
      parts.unshift(queryLabels[permission] ?? permission);
    }
    return parts.join(' · ');
  }
  const permissions = (fieldName: 'writes' | 'exports' | 'queries', label: string, choices: string[]): FormSchema[] =>
    choices.length ? [{
      component: 'CheckboxGroup',
      fieldName, label, defaultValue: [],
      componentProps: {
        options: choices.map(value => ({
          label: labelFor(value, fieldName === 'queries'), value,
        })),
      },
    }] : [];
  return {
    layout: 'vertical',
    schema: [{
      component: 'CheckboxGroup',
      componentProps: {
        options: Object.entries(available).map(([value, name]) => ({
          label: `${name}（${value}）`, value,
        })),
      },
      defaultValue: [],
      fieldName: 'features',
      label: '授予功能',
    }, {
      component: 'CheckboxGroup',
      fieldName: 'machineSubjects',
      label: '同时适用的机器种类',
      defaultValue: [],
      componentProps: { options: [
        { label: '内部服务', value: 'service' },
        { label: '外部应用', value: 'external' },
        { label: '工厂网关', value: 'factoryGateway' },
        { label: '独立设备', value: 'device' },
      ] },
    }, ...(keys.length ? [{
      component: markRaw(PolicyEditor),
      componentProps: { policies, options, target },
      fieldName: 'policy',
      label: '共享条件组',
    } satisfies FormSchema] : []), ...ranges, ...fields,
    ...permissions('writes', '允许写入', writeOptions),
    ...permissions('queries', '原值查询（须对全部可见记录拥有明文读取权）', queryOptions),
    ...permissions('exports', '允许导出（仍受读取级别限制）', exportOptions)],
  };
}

export function describeRule(rule: FeatureRule): string {
  if (typeof rule === 'string') return rule;
  const joiner = rule.operator === 'and' ? ' 且 ' : ' 或 ';
  return `（${rule.children.map(describeRule).join(joiner)}）`;
}
