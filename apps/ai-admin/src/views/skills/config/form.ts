import type { Directory, Draft, Entry } from '../../../skills';
import { template } from './options';

export function fields(row?: Entry, builtin?: Directory['builtins'][number]) {
  const current = row?.draft ?? row?.versions.find(v => v.version === row.active) ?? row?.versions.at(-1);
  const { 'SKILL.md': body, ...files } = current?.files ?? builtin?.files ?? {};
  return {
    name: row?.name ?? builtin?.name ?? '',
    markdown: body ?? template,
    resources: JSON.stringify(files, null, 2),
    required: current?.required.join(', ') ?? '',
    optional: current?.optional.join(', ') ?? '',
    trigger: current?.trigger ?? '',
    group: current?.group ?? '',
    bindings: current?.assistantIds.slice() ?? [],
  };
}

export type Fields = ReturnType<typeof fields>;

export function draft({ resources, markdown, required, optional, trigger, group, bindings }: Fields): Draft | undefined {
  try {
    const files = JSON.parse(resources);
    if (files && typeof files === 'object' && !Array.isArray(files) && !('SKILL.md' in files)) {
      return {
        files: { 'SKILL.md': markdown, ...files },
        required: required.trim().split(/[,，\s]+/).filter(Boolean),
        optional: optional.trim().split(/[,，\s]+/).filter(Boolean),
        trigger: trigger.trim() || undefined,
        group: group.trim() || undefined,
        assistantIds: bindings,
      };
    }
  } catch { /* 统一提示资源输入格式 */ }
}
