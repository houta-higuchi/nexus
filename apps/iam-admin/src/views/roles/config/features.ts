import type { FeatureRule, RowPolicy } from '#/api/role-features';
import type { FormConfig, FormSchema, ModalConfig } from '#/hooks';

import { markRaw } from 'vue';

import PolicyEditor from '../components/PolicyEditor.vue';

export const featureModal = {
  title: '业务功能',
  confirmText: '保存',
} satisfies ModalConfig;

export function featureForm(available: Record<string, string>, keys: string[], policies: RowPolicy[] = []): FormConfig {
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
      componentProps: { policies },
      fieldName: 'policy',
      label: '共享条件组',
    } satisfies FormSchema] : []), ...ranges],
  };
}

export function describeRule(rule: FeatureRule): string {
  if (typeof rule === 'string') return rule;
  const joiner = rule.operator === 'and' ? ' 且 ' : ' 或 ';
  return `（${rule.children.map(describeRule).join(joiner)}）`;
}
