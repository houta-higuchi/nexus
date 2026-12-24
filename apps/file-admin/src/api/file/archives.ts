import type { Page } from './index';
import { fileRequest, getPath, queryString } from './index';
import { tagOptions } from './tags';

export interface Rule {
  id: string;
  name: string;
  rootDirectoryId: string;
  tagIds: string[];
  revision: number;
  isEnabled: boolean;
}
export interface RuleRow extends Rule {
  rootPath: string;
  order: string;
}
export interface ArchiveException {
  ruleId: string;
  fileId: string;
  revision: number;
  tagRevision: number;
  taskId: string;
  error: string;
}

export async function listRules(paging: { page: number; pageSize: number }): Promise<Page<RuleRow>> {
  const { total, items } = await fileRequest<Page<Rule>>('archive-rules?' + queryString(paging));
  if (!items.length) return { total, items: [] };
  const roots = [...new Set(items.map(row => row.rootDirectoryId))];
  const [tags, paths] = await Promise.all([
    tagOptions(), Promise.all(roots.map(id => getPath(id))),
  ]);
  const labels = new Map(tags.map(tag => [tag.id, tag.name]));
  return { total, items: items.map(row => ({
    ...row,
    rootPath: '/' + paths[roots.indexOf(row.rootDirectoryId)]!.map(d => d.name).join('/'),
    order: row.tagIds.map(id => labels.get(id) ?? id).join(' → '),
  })) };
}

export function saveRule({ name, rootDirectoryId, tagIds, isEnabled }: Omit<Rule, 'id' | 'revision'>, row?: Rule) {
  const input = { name, rootDirectoryId, tagIds, isEnabled, revision: row?.revision };
  return row ? fileRequest<Rule>('archive-rules/' + row.id, 'PUT', input)
    : fileRequest<Rule>('archive-rules', 'POST', input);
}
export function deleteRule(row: Rule) {
  return fileRequest<void>('archive-rules/' + row.id + '?revision=' + row.revision, 'DELETE');
}

export async function listExceptions(paging: { page: number; pageSize: number }) {
  const result = await fileRequest<Page<ArchiveException>>('archive-rules/exceptions?' + queryString(paging));
  return { ...result, items: result.items.map(item => ({ ...item, id: item.ruleId + item.fileId })) };
}
