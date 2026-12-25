import { createSsoLoginUrl } from '#/utils/sso';

export interface Page<T> {
  items: T[];
  total: number;
}

export interface Directory {
  id: string;
  name: string;
  parentId: null | string;
  creationSource: string;
  isMaintained: boolean;
  isRuleRoot: boolean;
}

export interface FileTag {
  tagId: string;
  name: string;
  value?: null | string;
  isEnabled: boolean;
}

export interface FileItem {
  fileId: string;
  fileName: string;
  versionId: string;
  version: number;
  size: number;
  extension: string;
  modifiedAt: string;
  tags: FileTag[];
}

export interface FileDetail extends FileItem {
  description?: string;
  properties: Record<string, unknown>;
  creatorId?: string;
  creationTime: string;
  tagRevision: number;
}

export interface Version {
  versionId: string;
  version: number;
  size: number;
  originalFileName: string;
  creationTime: string;
  description?: string;
  creatorId?: string;
}

export interface Source {
  directoryId: string;
  directoryName: string;
  sourceType: 'Manual' | 'ArchiveRule';
  ruleId?: string;
}

export interface Operation {
  id: string;
  occurredAt: string;
  operation: string;
  actorId?: string;
  name?: string;
  relatedId?: string;
  sourceId?: string;
}

export class FileError extends Error {
  constructor(message: string, readonly status: number, readonly code?: string, readonly data?: Record<string, unknown>) {
    super(message);
  }
}

export async function fileResponse(url: string, init: RequestInit) {
  const response = await fetch(url, { ...init, cache: 'no-store' });
  if (response.status === 401) location.replace(createSsoLoginUrl());
  return response;
}

export async function fileRequest<T>(path: string, method = 'GET', body?: unknown, signal?: AbortSignal): Promise<T> {
  const headers = new Headers();
  if (method !== 'GET') headers.set('X-Nexus-CSRF', '1');
  const raw = body instanceof Blob || body instanceof FormData;
  if (body instanceof Blob) headers.set('Content-Type', 'application/octet-stream');
  else if (!raw && body !== undefined) headers.set('Content-Type', 'application/json');
  const response = await fileResponse('/api/file/' + path, {
    method, headers, signal, body: raw ? body : JSON.stringify(body),
  });
  if (!response.ok) {
    const payload = await response.json().catch(() => null);
    const error = payload?.error ?? payload;
    throw new FileError(error?.message || '文件服务暂不可用', response.status, error?.code, error?.data);
  }
  return response.status === 204 ? (undefined as T) : response.json();
}

export function downloadUrl(id: string, version?: string) {
  return '/api/file/files/' + encodeURIComponent(id) +
    (version ? '/versions/' + encodeURIComponent(version) : '') + '/download';
}

export function getFile(id: string) {
  return fileRequest<FileDetail>('files/' + encodeURIComponent(id));
}

export function getVersions(id: string, page: number) {
  return fileRequest<Page<Version>>('files/' + id + '/versions?page=' + page);
}

export function getHistory(id: string, page: number) {
  return fileRequest<Page<Operation>>('files/' + id + '/history?page=' + page);
}

export function getSources(id: string, page: number) {
  return fileRequest<Page<Source>>('files/' + id + '/sources?page=' + page);
}

export function restoreVersion(id: string, versionId: string, baseVersion: number) {
  return fileRequest<Pick<FileItem, 'fileId' | 'fileName' | 'versionId' | 'version' | 'size'>>(
    'files/' + id + '/versions/' + versionId + '/restore', 'POST', { baseVersion });
}

export function addSource(id: string, directoryId: string) {
  return fileRequest<void>('files/' + id + '/directories/' + directoryId, 'PUT');
}

export function removeSource(id: string, directoryId: string) {
  return fileRequest<void>('files/' + id + '/directories/' + directoryId, 'DELETE');
}

export function moveSource(id: string, source: string, directoryId: string) {
  return fileRequest<void>('files/' + id + '/directories/' + source + '/move', 'POST', { directoryId });
}

export function copyFile(id: string, directoryId: string, tags: FileTag[]) {
  return fileRequest<FileItem>('files/' + id + '/copy', 'POST', {
    directoryId, tags: tags.map(({ name, value }) => value == null ? { name } : { name, value }),
  });
}

export interface RecycledFile {
  id: string;
  name: string;
  deletedAt: string;
  deleterId?: string;
  version: number;
}

export function getRecycled(page: number, pageSize: number) {
  return fileRequest<Page<RecycledFile>>('recycle-bin?page=' + page + '&pageSize=' + pageSize);
}

export function deleteFile(id: string) {
  return fileRequest<void>('files/' + id, 'DELETE');
}

export function restoreFile(id: string) {
  return fileRequest<void>('recycle-bin/' + id + '/restore', 'POST');
}

export function purgeFile(id: string) {
  return fileRequest<void>('recycle-bin/' + id, 'DELETE');
}

export function deleteDirectory(id: string, confirm: boolean) {
  return fileRequest<{ status: 'Completed' | 'Pending' }>('directories/' + id + '?confirm=' + confirm, 'DELETE');
}

export function renameFile(id: string, name: string) {
  return fileRequest<FileItem>('files/' + id, 'PATCH', { name });
}

export function saveDirectory(name: string, parentId?: null | string, id?: string) {
  return fileRequest<Directory>(id ? 'directories/' + id : 'directories', id ? 'PUT' : 'POST', { name, parentId });
}

export type FileSort = 'created' | 'modified' | 'name' | 'size';
export interface FileFilters {
  directoryId?: string;
  includeDescendants?: boolean;
  q?: string;
  tag?: string[];
  tagMode?: 'AND' | 'OR';
  archive?: 'filed' | 'unfiled';
  creatorId?: string;
  createdFrom?: string;
  createdTo?: string;
  modifiedFrom?: string;
  modifiedTo?: string;
  contentType?: string;
  extensions?: string[];
  source?: string;
  minSize?: number;
  maxSize?: number;
  fileName?: string;
  exactName?: boolean;
  unfiled?: boolean;
}

export interface FileQuery extends FileFilters {
  page: number;
  sort: FileSort;
}

export function queryString(params: object) {
  const query = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (Array.isArray(value)) {
      for (const item of value) query.append(key, String(item));
    } else if (value != null) query.set(key, String(value));
  }
  return query.toString();
}

export function getFiles(query: FileQuery) {
  return fileRequest<Page<FileItem>>('files?' + queryString(query));
}

export function getDirectories(parentId?: string, page = 1, name?: string) {
  return fileRequest<Page<Directory>>('directories?' + queryString({ parentId, page, name }));
}

export function getPath(id: string) {
  return fileRequest<Directory[]>('directories/' + encodeURIComponent(id) + '/path');
}

export async function resolvePath(path: string) {
  if (!path.startsWith('/')) throw new Error('路径应以 / 开头');
  const directories: Directory[] = [];
  for (const name of path.split('/').slice(1).filter(Boolean)) {
    const result = await getDirectories(directories.at(-1)?.id, 1, name);
    const folder = result.items.find((d) => d.name === name);
    if (!folder) throw new Error('找不到文件夹「' + name + '」');
    directories.push(folder);
  }
  return directories;
}
