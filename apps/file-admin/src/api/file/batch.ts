import type { FileFilters, Page } from './index';
import { fileRequest } from './index';

export type Operation = 'AddTags' | 'RemoveTags' | 'Move' | 'Link' | 'Unlink' | 'Delete' | 'Restore';
export interface BatchInput {
  operation: Operation;
  fileIds?: string[];
  matching?: FileFilters;
  directoryId?: string;
  fromDirectoryId?: string;
  tags?: { name: string; value?: string }[];
}
export interface Progress {
  status: string;
  processed: number;
  failed: number;
  lastError?: string;
}
export interface Failure {
  ruleId?: string;
  fileId: string;
  error: string;
}

export function submitBatch(input: BatchInput) {
  return fileRequest<{ taskId: string }>('tasks/batch', 'POST', input);
}
export function getBatch(id: string) {
  return fileRequest<Progress>('tasks/' + encodeURIComponent(id));
}
export function getFailures(id: string, page: number) {
  return fileRequest<Page<Failure>>('tasks/' + encodeURIComponent(id) + '/failures?page=' + page);
}
