import type { Page } from './index';
import { fileRequest, queryString } from './index';

export interface TagItem {
  id: string;
  name: string;
  type: 'Normal' | 'Category';
  isEnabled: boolean;
}
export interface TagValue {
  id: string;
  tagId: string;
  value: string;
  isEnabled: boolean;
}
export type Conflict = Pick<TagItem, 'id' | 'name' | 'isEnabled'>;

export function listTags(paging: { page: number; pageSize: number }) {
  return fileRequest<Page<TagItem>>('tags?' + queryString(paging));
}

// 选择规则项、合并目标时仅加载一级标签，子标签按分类分页。
export async function tagOptions() {
  const options: TagItem[] = [];
  for (let page = 1; ; page++) {
    const { items, total } = await listTags({ page, pageSize: 100 });
    options.push(...items);
    if (options.length >= total || !items.length) return options;
  }
}

export function saveTag(name: string, type: TagItem['type'], id?: string) {
  return id ? fileRequest<TagItem>('tags/' + id, 'PATCH', { name })
    : fileRequest<TagItem>('tags', 'POST', { name, type });
}

export function listValues(tagId: string, paging: { page: number; pageSize: number }) {
  return fileRequest<Page<TagValue>>('tags/' + tagId + '/values?' + queryString(paging));
}
export function createValue(tagId: string, value: string) {
  return fileRequest<TagValue>('tags/' + tagId + '/values', 'POST', { value });
}
function path(row: TagItem | TagValue) {
  return 'tagId' in row ? 'tags/' + row.tagId + '/values/' + row.id : 'tags/' + row.id;
}
export function toggleTag(row: TagItem | TagValue) {
  return fileRequest<TagValue | TagItem>(path(row), 'PATCH', { isEnabled: !row.isEnabled });
}
export function deleteTag(row: TagItem | TagValue) {
  return fileRequest<void>(path(row), 'DELETE');
}
export function mergeTags(source: string, target: string) {
  return fileRequest<{ taskId: string }>('tags/' + source + '/merge/' + target, 'POST');
}
