import { fileFailure } from '#/api/file/errors';
import type { Destination, Lookup, Metadata, Result } from '#/api/file/uploads';

import { reactive, ref } from 'vue';
import { FileError, getDirectories, saveDirectory } from '#/api/file';
import { cancelUpload, completeUpload, correctUpload, createUpload, findUpload, getUpload, uploadFile, uploadPart } from '#/api/file/uploads';

export interface Transfer {
  requestId: string;
  path: string;
  owner: string;
  size: number;
  file?: File;
  fingerprint?: string;
  prepared?: boolean;
  polling?: boolean;
  ordinary: boolean;
  attempted?: boolean;
  original?: Metadata;
  destination: Metadata;
  code?: string;
  uploadId?: string;
  error?: string;
  result?: Result;
  phase: Phase;
  bytes: number;
  speed: number;
}

async function ensureDirectory(parentId: string | undefined, name: string) {
  const find = async () => (await getDirectories(parentId, 1, name)).items.find(d => d.name === name);
  const existing = await find();
  if (existing) return existing.id;
  try {
    return (await saveDirectory(name, parentId)).id;
  } catch (error) {
    if (error instanceof FileError && error.code === 'Nexus.File:DuplicateDirectoryName') {
      const concurrent = await find();
      if (concurrent) return concurrent.id;
    }
    throw error;
  }
}

const lists = new Map<string, Transfer[]>();
export const storageError = ref('');
const prefix = (owner: string) => 'file:transfer:' + owner + ':';

function persist(item: Transfer) {
  const { file, speed, ...record } = item;
  try {
    localStorage.setItem(prefix(item.owner) + item.requestId, JSON.stringify(record));
  } catch {
    storageError.value = '无法保存传输记录，关闭页面后可能无法恢复';
  }
}

export function personalList(owner: string) {
  const existing = lists.get(owner);
  if (existing) return existing;
  const items = reactive<Transfer[]>([]);
  lists.set(owner, items);
  try {
    for (const key of Object.keys(localStorage)) {
      if (!key.startsWith(prefix(owner))) continue;
      const saved: Transfer = JSON.parse(localStorage.getItem(key)!);
      if (saved.owner !== owner || !saved.requestId) continue;
      const item = reactive({ ...saved, speed: 0, file: undefined }) as Transfer;
      items.push(item);
      if (!item.result && !['已取消', '已过期'].includes(item.phase)) void restore(item);
    }
  } catch {
    storageError.value = '部分传输记录无法读取';
  }
  return items;
}

// 分块摘要只用于本地重新授权时核对原件。每次最多读取 8 MiB。
async function fingerprint(file: File) {
  const blockSize = 8 * 1024 ** 2;
  if (file.size > 10 * 1024 ** 3) throw new Error('单文件不能超过 10 GiB');
  const manifest = new Uint8Array(32 * Math.ceil(file.size / blockSize));
  for (let offset = 0; offset < file.size; offset += blockSize) {
    const block = await file.slice(offset, offset + blockSize).arrayBuffer();
    manifest.set(new Uint8Array(await crypto.subtle.digest('SHA-256', block)), offset / blockSize * 32);
  }
  return btoa(String.fromCharCode(...new Uint8Array(await crypto.subtle.digest('SHA-256', manifest))));
}

export async function reselect(item: Transfer, file: File) {
  item.phase = '核对原件';
  try {
    if (item.size !== file.size || item.path.split('/').at(-1) !== file.name ||
      (item.fingerprint && await fingerprint(file) !== item.fingerprint)) {
      throw new Error('文件内容不符，请选择原文件');
    }
    item.file = file;
    item.phase = '已暂停';
    void run([item]);
  } catch (e) {
    fail(item, e);
  }
}

// 完成记录可能比会话保留得更久。只有明确未登记的请求才可重发创建。
async function lookup(item: Transfer) {
  if (item.uploadId) {
    try {
      return await getUpload(item.uploadId);
    } catch (e) {
      if (!(e instanceof FileError && e.code === 'Nexus.File:UploadMissing')) throw e;
    }
  } else if (!item.attempted) return;
  try {
    const state = await findUpload(item.requestId);
    if (state.status !== 'Completed') item.uploadId = state.uploadId;
    return state;
  } catch (e) {
    if (!(e instanceof FileError && e.code === 'Nexus.File:UploadMissing')) throw e;
    if (item.uploadId) throw new Error('会话已失效，请核对文件后重新上传');
  }
}

export async function correct(item: Transfer, patch: Destination | { baseVersion: number }) {
  if (!item.uploadId && item.attempted) {
    const state = await lookup(item);
    if (state && terminal(item, state)) {
      persist(item);
      return;
    }
  }
  if (item.uploadId) await correctUpload(item.uploadId, patch);
  else item.original = undefined;
  Object.assign(item.destination, patch);
  item.prepared = true;
  void run([item]);
}

function terminal(item: Transfer, state: Lookup) {
  if (state.status === 'Completed') finish(item, state);
  else if (state.status === 'Cancelled' || state.status === 'Expired') {
    item.polling = false;
    item.phase = state.status === 'Expired' ? '已过期' : '已取消';
    item.file = undefined;
    item.error = undefined;
  } else return false;
  return true;
}

function processing(item: Transfer) {
  item.polling = true;
  item.phase = '正在处理';
  setTimeout(() => {
    if (item.phase === '正在处理') void restore(item, true);
  }, 1500);
}

async function restore(item: Transfer, polling = false) {
  if (!polling) {
    item.phase = '核对会话';
    item.polling = false;
  }
  try {
    const state = await lookup(item);
    if (polling && item.phase !== '正在处理') return;
    if (!state) item.phase = '待选原件';
    else if (!terminal(item, state) && state.status !== 'Completed') {
      if (state.completionError) {
        fail(item, new FileError(fileFailure(state.completionError), 409, state.completionError));
      } else if (state.status === 'Merging' || (polling && state.status === 'Merged')) {
        processing(item);
      } else if (state.status === 'Uploading' && !item.ordinary) item.phase = '待选原件';
      else item.phase = item.error ? '上传失败' : '已暂停';
    }
  } catch (e) {
    if (!polling || item.phase === '正在处理') fail(item, e);
  }
  persist(item);
}

function finish(item: Transfer, result: Result) {
  item.polling = false;
  item.result = result;
  item.phase = '上传完成';
  item.bytes = item.size;
  item.file = undefined;
  item.error = undefined;
}

type Phase = '核对原件' | '核对会话' | '待选原件' | '等待上传' | '正在上传' | '正在处理' | '上传完成' | '上传失败' | '已暂停' | '已取消' | '已过期' | '取消中';
const controllers = new WeakMap<Transfer, AbortController>();

export function pause(item: Transfer) {
  item.phase = '已暂停';
  controllers.get(item)?.abort();
}

export async function cancel(item: Transfer) {
  item.phase = '取消中';
  item.polling = false;
  controllers.get(item)?.abort();
  try {
    if (!item.uploadId && item.attempted) {
      const state = await lookup(item);
      if (state && terminal(item, state)) {
        persist(item);
        return;
      }
    }
    if (item.uploadId) await cancelUpload(item.uploadId);
    item.phase = '已取消';
    item.file = undefined;
    item.error = undefined;
  } catch (e) {
    fail(item, e);
  }
  persist(item);
}

function fail(item: Transfer, error: unknown) {
  item.polling = false;
  item.phase = '上传失败';
  item.code = error instanceof FileError ? error.code : undefined;
  item.error = item.code === 'Nexus.File:VersionConflict'
    ? '文件版本已变化，请确认新的基础版本' : (error as Error).message;
}

async function send(item: Transfer, signal: AbortSignal) {
  if (!item.fingerprint && item.file) {
    item.phase = '核对原件';
    item.fingerprint = await fingerprint(item.file);
  }
  if (!item.prepared && 'tags' in item.destination) {
    let parent = item.destination.directoryId ?? undefined;
    for (const name of item.path.split('/').slice(0, -1)) parent = await ensureDirectory(parent, name);
    item.destination.directoryId = parent;
    item.prepared = true;
    persist(item);
  }
  let state = await lookup(item);
  if (!state) {
    if (!item.file) {
      item.phase = '待选原件';
      return;
    }
    item.attempted = true;
    item.original = { ...item.destination };
    persist(item);
    if (item.ordinary) {
      item.phase = '正在处理';
      finish(item, await uploadFile(item.file, item.requestId, item.original));
      return;
    }
    state = await createUpload(item.file, item.requestId, item.original);
  }
  if (terminal(item, state) || state.status === 'Completed') return;
  const { uploadId, partSize } = state;
  item.uploadId = uploadId;
  persist(item);
  if (state.status === 'Merging' && !state.completionError) return processing(item);
  if (state.status === 'Uploading' && !item.ordinary) {
    if (!item.file) {
      item.phase = '待选原件';
      return;
    }
    const started = performance.now();
    const total = item.file.size;
    let sent = 0;
    item.bytes = state.receivedParts.reduce((sum, range) =>
      sum + Math.min(range.end * partSize, total) - (range.start - 1) * partSize, 0);
    item.phase = '正在上传';
    for (let index = 1; index <= Math.ceil(total / partSize); index++) {
      if (state.receivedParts.some(p => p.start <= index && index <= p.end)) continue;
      const part = item.file.slice((index - 1) * partSize, index * partSize);
      await uploadPart(uploadId, index, part, signal);
      signal.throwIfAborted();
      sent += part.size;
      item.bytes += part.size;
      item.speed = Math.round(sent * 1000 / Math.max(performance.now() - started, 1));
    }
  }
  item.phase = '正在处理';
  item.bytes = item.size;
  try {
    const result = await completeUpload(uploadId);
    if (result.status === 'Completed') finish(item, result);
    else processing(item);
  } catch (e) {
    // 普通上传可能写入完整对象后才丢失响应。仅在服务端确认缺失时重发表单。
    if (!item.ordinary || state.status !== 'Uploading' || !(e instanceof FileError) ||
      e.code !== 'Nexus.File:InvalidUpload') throw e;
    if (!item.file) item.phase = '待选原件';
    else finish(item, await uploadFile(item.file, item.requestId, item.original!));
  }
}

const queue: Transfer[] = [];
let active = false;
export async function run(items: Transfer[]) {
  for (const item of items) {
    if (!['等待上传', '上传失败', '已暂停'].includes(item.phase) || queue.includes(item)) continue;
    item.error = undefined;
    item.code = undefined;
    item.phase = '等待上传';
    queue.push(item);
    persist(item);
  }
  if (active) return;
  active = true;
  while (queue.length) {
    const item = queue.shift()!;
    if (item.phase !== '等待上传') continue;
    const controller = new AbortController();
    controllers.set(item, controller);
    try {
      await send(item, controller.signal);
    } catch (error) {
      if (!controller.signal.aborted) fail(item, error);
    } finally {
      controllers.delete(item);
      item.speed = 0;
      persist(item);
    }
  }
  active = false;
}
