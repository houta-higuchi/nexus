import type { Operation, Page } from './index';
import { fileRequest, queryString } from './index';

export interface FileOperation extends Operation { fileId: string }

export function listOperations(paging: { page: number; pageSize: number }, filters: Record<string, string>) {
  const query = queryString({ ...paging, fileId: filters.fileId?.trim() || undefined, operation: filters.operation });
  return fileRequest<Page<FileOperation>>('files/operations?' + query);
}
