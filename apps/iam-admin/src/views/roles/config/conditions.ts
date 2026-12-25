import type { Comparison, ConditionGroup, RoleFeatures } from '#/api/role-features';

export const comparisons: { label: string; rule: Comparison }[] = [
  { label: '本人负责', rule: { type: 'comparison', field: 'owner', operator: 'eq', binding: 'currentUser' } },
  { label: '归属为授权组织', rule: { type: 'comparison', field: 'organization', operator: 'eq', binding: 'assignment' } },
  { label: '归属在授权组织及子树', rule: { type: 'comparison', field: 'organization', operator: 'in', binding: 'assignment' } },
  { label: '归属为主组织', rule: { type: 'comparison', field: 'organization', operator: 'eq', binding: 'primary' } },
  { label: '归属在主组织及子树', rule: { type: 'comparison', field: 'organization', operator: 'in', binding: 'primary' } },
  { label: '归属为上级工厂', rule: { type: 'comparison', field: 'organization', operator: 'eq', binding: 'factory' } },
  { label: '归属在上级工厂及子树', rule: { type: 'comparison', field: 'organization', operator: 'in', binding: 'factory' } },
  { label: '业务日期（上海）', rule: { type: 'comparison', field: 'businessDate', operator: 'eq', value: '' } },
];

export function group(): ConditionGroup {
  return { type: 'and', children: [{ ...comparisons[0]!.rule }] };
}

export function validGroup(condition: ConditionGroup): boolean {
  let remaining = 64;
  function valid(node: ConditionGroup | Comparison): boolean {
    if (--remaining < 0) return false;
    if (node.type === 'relation') return node.name === 'projectMember';
    if (node.type === 'comparison') return !('value' in node) || !!node.value;
    return node.children.length > 0 && node.children.every(valid);
  }
  return valid(condition);
}

export function comparisonsFor(options: RoleFeatures['businessOptions'] = {}) {
  const fields = new Set(Object.values(options).flat());
  const all = [...comparisons];
  if (fields.has('projectMember')) {
    all.push({ label: '本人参与项目', rule: { type: 'relation', name: 'projectMember' } });
  }
  for (const field of ['projectId', 'organizationId'] as const) {
    if (fields.has(field)) all.push({
      label: field === 'projectId' ? '指定项目' : '指定工厂',
      rule: { type: 'comparison', field, operator: 'eq', value: '' },
    });
  }
  return all;
}
