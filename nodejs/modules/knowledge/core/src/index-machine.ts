import { machineToken, type Version } from '@nexus/file-access';

interface IndexMachine {
  issuer: string;
  origin: string;
  clientId: string;
  secret: string;
  maxBytes: number;
}

export const uuid = (v: unknown): v is string => typeof v === 'string' &&
  /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(v) &&
  v !== '00000000-0000-0000-0000-000000000000';

const denied = Object.freeze({ status: 'denied' } as const);
const unavailable = Object.freeze({ status: 'unavailable' } as const);

export async function bytes(response: Response, type: string, limit: number) {
  const h = response.headers;
  if (response.status !== 200 || !response.body || response.redirected ||
      h.has('location') || h.has('content-disposition') || h.has('content-range') ||
      h.get('content-type')?.split(';')[0]?.toLowerCase() !== type) {
    await response.body?.cancel();
    if ([401, 403, 404].includes(response.status)) return null;
    throw Error();
  }
  const chunks: Uint8Array[] = [];
  let size = 0;
  for await (const chunk of response.body) {
    size += chunk.byteLength;
    if (size > limit) throw Error();
    chunks.push(chunk);
  }
  if (h.has('content-length') && !h.has('content-encoding') && h.get('content-length') !== String(size)) throw Error();
  return Buffer.concat(chunks, size);
}

export function createIndexReader(config: IndexMachine, send: (request: Request) => Promise<Response> = fetch) {
  const { issuer, clientId, secret, origin, maxBytes } = config;
  const url = new URL(origin);
  if (url.protocol !== 'https:' || url.href !== url.origin + '/' ||
      !Number.isSafeInteger(maxBytes) || maxBytes < 1) throw Error('Invalid index configuration');
  const token = machineToken({ origin: issuer, clientId, secret, targetApplication: 'File' }, send);
  return async (target: Version, signal = AbortSignal.timeout(30_000)) => {
    if (!target || Object.keys(target).length !== 2 || !Object.hasOwn(target, 'fileId') ||
        !Object.hasOwn(target, 'versionId')) return denied;
    const { fileId, versionId } = target;
    if (!uuid(fileId) || !uuid(versionId)) return denied;
    const deadline = AbortSignal.any([signal, AbortSignal.timeout(30_000)]);
    try {
      deadline.throwIfAborted();
      const auth = await token(deadline);
      const path = '/api/file/files/' + fileId + '/versions/' + versionId + '/index/';
      const get = (part: 'metadata' | 'content') => {
        deadline.throwIfAborted();
        return send(new Request(new URL(path + part, url), {
          headers: { Authorization: 'Bearer ' + auth }, redirect: 'error', signal: deadline,
          credentials: 'omit', cache: 'no-store',
        }));
      };
      const body = await bytes(await get('metadata'), 'application/json', 65_536);
      if (!body) return denied;
      const meta = JSON.parse(new TextDecoder('utf-8', { fatal: true }).decode(body));
      if (Object.keys(meta).length !== 5 || meta.fileId !== fileId.toLowerCase() ||
          meta.versionId !== versionId.toLowerCase() || !Number.isSafeInteger(meta.version) || meta.version < 1 ||
          typeof meta.fileName !== 'string' || !meta.fileName.trim() ||
          typeof meta.type !== 'string' || !meta.type.trim()) return unavailable;
      const metadata = {
        fileId, versionId, fileName: meta.fileName as string, version: meta.version as number, type: meta.type as string,
      };
      const content = await bytes(await get('content'), 'application/octet-stream', maxBytes);
      deadline.throwIfAborted();
      return content ? { status: 'ok', value: { metadata, content } } as const : denied;
    } catch {
      return unavailable;
    }
  };
}
