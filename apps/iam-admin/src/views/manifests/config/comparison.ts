import type { FormConfig } from '#/hooks';

import { z } from '#/adapter/form';

export interface Comparison {
  application: string;
  module: string;
  revision?: string;
  candidate?: string;
}

const code = z.string().trim().min(1, '请填写编码').refine(
  (value) => !['.', '..'].includes(value) && !value.includes('/'), '请填写有效的编码',
);

export const comparisonForm = {
  layout: 'vertical',
  wrapperClass: 'grid-cols-1 md:grid-cols-3',
  showCollapseButton: false,
  showDefaultActions: true,
  submitButtonOptions: { content: '比较清单' },
  schema: [
    {
      fieldName: 'application', label: '应用', component: 'Input', rules: code,
      defaultValue: '', componentProps: { placeholder: '应用编码' },
    },
    {
      fieldName: 'module', label: '模块', component: 'Input', rules: code,
      defaultValue: '', componentProps: { placeholder: '模块编码' },
    },
    {
      fieldName: 'revision', label: '历史目录版本', component: 'Input', defaultValue: '',
      componentProps: { placeholder: '例如 r1' },
      rules: z.string().trim().regex(/^(r[1-9]\d*)?$/, '版本格式为 r 加正整数'),
    },
    {
      fieldName: 'candidate', label: '候选版本', component: 'Textarea',
      formItemClass: 'md:col-span-3', defaultValue: '',
      componentProps: { placeholder: '粘贴候选清单 JSON', rows: 3 },
    },
  ],
} satisfies FormConfig;

export const conflicts: Record<string, string> = {
  'Nexus.Iam:ConcurrencyConflict': '基线已过期或同一版本已有不同内容，请重新读取目录',
  'Nexus.Iam:DuplicateRecord': '编码已被使用或已停用，请使用新编码',
  'Nexus.Iam:InvalidRequest': '清单格式或引用无效，请检查候选声明',
  'Nexus.Iam:ManifestExpansion': '授权范围或操作约束发生变化，请审查新增能力和关联',
  'Nexus.Iam:ManifestOverride': '管理员覆盖与新主体上限冲突',
  'Nexus.Iam:ManifestReference': '删除的字段仍被引用，请先处理依赖',
  'Nexus.Iam:ManifestRoute': '路由冲突，无法激活候选清单',
};
