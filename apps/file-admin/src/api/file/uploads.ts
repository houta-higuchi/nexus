import { fileRequest } from './index';

export interface UploadTag { name: string; value?: string }
export interface Destination { directoryId?: null | string; tags: UploadTag[] }
export interface VersionTarget { fileId: string; baseVersion: number; versionDescription?: string }
export type Metadata = Destination | VersionTarget;
export interface Session {
  status: 'Uploading' | 'Uploaded' | 'Merging' | 'Merged' | 'Cancelled' | 'Expired';
  uploadId: string;
  receivedParts: { start: number; end: number }[];
  partSize: number;
  completionError?: string;
}
export interface Result {
  status: 'Completed';
  fileId: string;
  fileName: string;
  version: number;
  size: number;
}
export type Lookup = Result | Session;

export function createUpload(file: File, requestId: string, metadata: Metadata) {
  return fileRequest<Lookup>('uploads', 'POST', {
    originalFileName: file.name, fileSize: file.size, contentType: file.type || undefined, metadata: { requestId, ...metadata },
  });
}

export function getUpload(id: string) {
  return fileRequest<Lookup>('uploads/' + encodeURIComponent(id));
}

export function uploadPart(id: string, number: number, body: Blob, signal: AbortSignal) {
  return fileRequest<void>('uploads/' + encodeURIComponent(id) + '/parts/' + number, 'PUT', body, signal);
}

export function completeUpload(id: string) {
  return fileRequest<Result | { status: 'Merging'; uploadId: string }>('uploads/' + encodeURIComponent(id) + '/complete', 'POST');
}

export function cancelUpload(id: string) {
  return fileRequest<void>('uploads/' + encodeURIComponent(id), 'DELETE');
}

export function correctUpload(id: string, patch: Destination | Pick<VersionTarget, 'baseVersion'>) {
  return fileRequest<Lookup>('uploads/' + encodeURIComponent(id) + '/metadata', 'PATCH', patch);
}

export function findUpload(requestId: string) {
  return fileRequest<Lookup>('uploads/by-request/' + encodeURIComponent(requestId));
}

export function uploadFile(file: File, requestId: string, metadata: Metadata) {
  const form = new FormData();
  form.append('metadata', JSON.stringify({ requestId, ...metadata }));
  form.append('file', file);
  return fileRequest<Result>('files', 'POST', form);
}
