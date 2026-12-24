import type { Page } from './index';
import type { Progress } from './batch';
import { fileRequest, queryString } from './index';

export interface FileTask extends Progress {
  id: string;
  type: string;
  operation?: string;
  total?: number;
  retryCount: number;
  creationTime: string;
  startedAt?: string;
  finishedAt?: string;
  canPause: boolean;
  canCancel: boolean;
  canRetry: boolean;
}

export function listTasks(paging: { page: number; pageSize: number }, { status, type, from, to }: Record<string, string>) {
  const query = queryString({ ...paging, type, status,
    from: from ? new Date(from).toISOString() : undefined,
    to: to ? new Date(to).toISOString() : undefined,
  });
  return fileRequest<Page<FileTask>>('tasks?' + query);
}

export function controlTask(id: string, action: 'retry' | 'pause' | 'resume' | 'cancel') {
  return fileRequest<void>('tasks/' + id + '/' + action, 'POST');
}
