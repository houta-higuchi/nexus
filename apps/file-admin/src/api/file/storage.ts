import type { Page } from './index';
import { fileRequest, queryString } from './index';

export type StorageStatus = 'Enabled' | 'Draining' | 'Disabled' | 'ReadOnly';
export interface Storage {
  id: string;
  provider: 'Disk' | 'S3';
  name: string;
  location: string;
  isDefault: boolean;
  status: StorageStatus;
  usedBytes: number;
  objectCount: number;
}
export interface StorageForm extends Pick<Storage, 'name' | 'provider' | 'location'> {
  accessKey?: string;
  secretKey?: string;
}
export function listStorages(paging: { page: number; pageSize: number }) {
  return fileRequest<Page<Storage>>('storages?' + queryString(paging));
}
export function saveStorage(values: StorageForm, existing?: Storage) {
  const { name, accessKey, secretKey, provider, location } = values;
  const input = (existing?.provider ?? provider) === 'S3' && (accessKey || secretKey)
    ? { name, accessKey, secretKey } : { name };
  return existing
    ? fileRequest<void>('storages/' + existing.id, 'PUT', input)
    : fileRequest<Storage>('storages', 'POST', { ...input, provider, location });
}
export function setDefault(id: string) {
  return fileRequest<void>('storages/' + id + '/default', 'POST');
}
export function testStorage(id: string) {
  return fileRequest<void>('storages/' + id + '/test', 'POST');
}
export function changeStatus(id: string, status: StorageStatus) {
  return fileRequest<void>('storages/' + id + '/status', 'PUT', { status });
}
export function deleteStorage(id: string) {
  return fileRequest<void>('storages/' + id, 'DELETE');
}
