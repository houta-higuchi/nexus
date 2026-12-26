import { randomUUID } from 'node:crypto';
import { endpoint, json } from './iam.js';
import { id, proof, type Version } from './validation.js';

type Session = Readonly<{ userToken: string; selection: readonly Version[]; requireCurrent?: boolean }>;
type Job = Readonly<{ taskId: string; callId: string; proof: string; selection: readonly Version[]; requireCurrent?: boolean }>;
type Token = (signal: AbortSignal) => Promise<string>;
type Transport = (request: Request) => Promise<Response>;
type Config = Readonly<{
  authority: string; file: string; credential: string; sourceRevision: string; targetRevision: string;
}>;
type Operation = 'Content' | 'Check' | 'Metadata' | 'Lines' | 'Page' | 'Current' | 'Download';

function single(value: unknown): value is string {
  return proof(value) && !value.includes(',');
}

// Only the trusted host supplies the current, authorized selection and the File-audience token source.
export function onlineFileReader(config: Config, token: Token, send: Transport = fetch) {
  return reader<Session>(config, token, send, false);
}

export function workerFileReader(config: Config, token: Token, send: Transport = fetch) {
  const { content, check, metadata } = reader<Job>(config, token, send, true);
  return { content, check, metadata };
}

function reader<S extends Session | Job>(config: Config, token: Token, send: Transport, worker: boolean) {
  const { credential, sourceRevision, targetRevision } = config;
  const issue = endpoint(config.authority, '/authorization/v1/file-qa-delegations');
  const file = endpoint(config.file, '/internal/file/files/');
  if (!single(credential) || credential.length < 32 || !proof(sourceRevision) || !proof(targetRevision)) {
    throw Error('invalid configuration');
  }
  function operation<T>(kind: Operation, parse: (response: Response, target: Version) => Promise<T>,
    interval?: { first: number; last: number } | { page: number }) {
    const download = kind === 'Download';
    const source = download ? 'FileQa.DelegateDownload' : worker ? 'FileQa.Run' : interval ? 'FileQa.DelegatePreview' : 'FileQa.DelegateQa';
    return async (session: S, target: Version, signal = AbortSignal.timeout(30000)) => {
      const { fileId, versionId } = target;
      const { selection, requireCurrent = false } = session;
      if (typeof requireCurrent !== 'boolean') return null;
      const job = 'taskId' in session ? session as Job : undefined;
      if (worker !== Boolean(job) || (job && (!id(job.taskId) || !id(job.callId)))) return null;
      const userToken = 'userToken' in session ? session.userToken : session.proof;
      if (!single(userToken) || !id(fileId) || !id(versionId) || Object.keys(target).length !== 2 ||
          !selection.some(x => x.fileId === fileId && x.versionId === versionId)) return null;
      const timeout = AbortSignal.any([signal, AbortSignal.timeout(30000)]);
      const api = 'FileRead.' + kind;
      const callId = job?.callId ?? randomUUID();
      const common = { redirect: 'error', credentials: 'omit', cache: 'no-store' } as const;
      try {
        timeout.throwIfAborted();
        const machine = await token(timeout);
        if (!single(machine) || machine === userToken) throw Error();
        const response = await send(new Request(issue, {
          ...common, method: 'POST', signal: AbortSignal.any([timeout, AbortSignal.timeout(5000)]),
          headers: {
            'content-type': 'application/json', authorization: 'Bearer ' + credential,
            'X-Nexus-Subject-Proof': machine, 'X-Nexus-Upstream-Proof': userToken,
          },
          body: JSON.stringify({
            schemaVersion: '1.0', mode: worker ? 'onBehalfTask' : 'delegated',
            source: { application: 'Assistant', api: source, operation: source, revision: sourceRevision },
            target: { application: 'File', api, operation: api, revision: targetRevision },
            call: download ? { callId, fileId, versionId, purpose: 'download' } : interval ? { callId, fileId, versionId, purpose: 'preview', ...interval }
              : kind === 'Current' ? { callId, purpose: 'qa', fileId, requireCurrent: true }
              : { callId, taskId: job?.taskId, purpose: 'qa', fileId, versionId, requireCurrent },
          }),
        }));
        if ([401, 403].includes(response.status)) {
          await response.body?.cancel();
          return null;
        }
        const receipt = await json(response);
        const upstream = response.headers.get('X-Nexus-Delegation-Proof');
        const { chainId, expiresAt } = receipt;
        const remaining = typeof expiresAt === 'string' ? Date.parse(expiresAt) - Date.now() : NaN;
        if (!single(upstream) || upstream === userToken || upstream === machine || !single(chainId) ||
            !(remaining > 0 && remaining <= 60000) || receipt.callId !== callId || Object.keys(receipt).length !== 3) throw Error();
        timeout.throwIfAborted();
        const path = kind === 'Current' ? fileId + '/qa/current'
          : fileId + '/versions/' + versionId +
          (download ? '/download' : interval ? '/preview/' + kind.toLowerCase() : '/qa/' + kind.toLowerCase() + '?requireCurrent=' + requireCurrent);
        const reply = await send(new Request(new URL(path, file), {
          ...common, method: kind === 'Check' || interval ? 'POST' : 'GET', signal: timeout,
          ...(interval && { body: JSON.stringify(interval) }),
          headers: {
            authorization: 'Bearer ' + machine, 'X-Nexus-Upstream-Proof': upstream, 'X-Nexus-Call-Id': callId,
            ...(interval && { 'content-type': 'application/json' }),
            ...(job && { 'X-Nexus-Task-Id': job.taskId }),
          },
        }));
        if ([401, 403, 404].includes(reply.status)) {
          await reply.body?.cancel();
          return null;
        }
        if (reply.headers.has('location') || !download && reply.headers.has('content-disposition')) throw Error();
        timeout.throwIfAborted();
        return { callId, chainId, value: await parse(reply, { fileId, versionId }) };
      } catch {
        throw Error('File unavailable');
      }
    };
  }

  async function metadata(response: Response, target: Version, current = false) {
    const data = await json(response);
    const { fileName, type, version } = data;
    if (Object.keys(data).length !== 5 || data.fileId !== target.fileId || !id(data.versionId) ||
        !current && data.versionId !== target.versionId ||
        typeof fileName !== 'string' || !fileName.trim() || typeof type !== 'string' || !type.trim() ||
        typeof version !== 'number' || !Number.isSafeInteger(version) || version < 1) throw Error();
    return { fileId: target.fileId, versionId: data.versionId, fileName, version, type };
  }
  const current = operation('Current', (response, target) => metadata(response, target, true));
  return {
    async page(session: S, target: Version, page: number, signal?: AbortSignal) {
      if (worker || !Number.isSafeInteger(page) || page < 1 || page > 128) return null;
      return operation('Page', readPage, { page })(session, target, signal);
    },
    async lines(session: S, target: Version, first: number, last: number, signal?: AbortSignal) {
      if (worker || !Number.isSafeInteger(first) || !Number.isSafeInteger(last) ||
          first < 1 || last < first || last - first >= 100) return null;
      return operation('Lines', async response => {
        // JSON escaping can occupy up to six bytes per source byte.
        const data = await json(response, true, 6 * 65536 + 1024);
        const { lines } = data;
        if (Object.keys(data).length !== 2 || data.first !== first || !Array.isArray(lines) ||
            lines.length !== last - first + 1 || lines.some(line => typeof line !== 'string' || /[\r\n\0]/.test(line)) ||
            Buffer.byteLength(lines.join('')) > 65536) throw Error();
        return { first, lines: lines as string[] };
      }, { first, last })(session, target, signal);
    },
    download: operation('Download', async response => {
      const { headers, body } = response;
      const attachment = /^attachment; filename\*=UTF-8''([A-Za-z0-9._~%-]+)$/.exec(headers.get('content-disposition') ?? '');
      const length = Number(headers.get('content-length'));
      if (response.status !== 200 || !body || !attachment || headers.has('content-range') ||
          headers.get('content-type') !== 'application/octet-stream' || !Number.isSafeInteger(length) ||
          length < 1 || length > 16 * 1024 ** 2) throw Error();
      const fileName = decodeURIComponent(attachment[1]!);
      if (!fileName.trim() || fileName === '.' || fileName === '..' || /[\p{Cc}\p{Cf}\\/:*?"<>|]/u.test(fileName)) throw Error();
      // Buffer the bounded original before setting any public attachment headers.
      const content = Buffer.alloc(length);
      let offset = 0;
      for await (const chunk of body) {
        if (offset + chunk.length > length) throw Error();
        content.set(chunk, offset);
        offset += chunk.length;
      }
      if (offset !== length) throw Error();
      return { fileName, content };
    }),
    async current(session: S, fileId: string, signal?: AbortSignal) {
      const item = session.selection.find(x => x.fileId === fileId);
      return item && !worker ? current(session, { fileId, versionId: item.versionId }, signal) : null;
    },
    content: operation('Content', async response => {
      if (response.status !== 200 || !response.body ||
          response.headers.get('content-type') !== 'application/octet-stream') throw Error();
      return response.body;
    }),
    check: operation('Check', async response => {
      if (response.status !== 204 || response.body) throw Error();
      return true;
    }),
    metadata: operation('Metadata', metadata),
  };
}


// Accept only a single bounded raster from the page renderer. No attachments, animation or trailing data.
async function readPage(response: Response) {
  if (response.status !== 200 || !response.body || response.headers.get('content-type') !== 'image/png') throw Error();
  const chunks = [];
  let size = 0;
  for await (const chunk of response.body) {
    size += chunk.byteLength;
    if (size > 8 * 1024 ** 2) throw Error();
    chunks.push(chunk);
  }
  const png = Buffer.concat(chunks);
  if (png.toString('hex', 0, 8) !== '89504e470d0a1a0a') throw Error();
  let pixels = false;
  for (let offset = 8; offset + 12 <= size;) {
    const length = png.readUInt32BE(offset);
    const tag = png.toString('latin1', offset + 4, offset + 8);
    if (offset === 8) {
      if (tag !== 'IHDR' || length !== 13 ||
          [png.readUInt32BE(16), png.readUInt32BE(20)].some(d => d < 1 || d > 1600)) throw Error();
    } else if (tag === 'IEND' && !length && pixels && offset + 12 === size) return png;
    else if (tag === 'IDAT') pixels = true;
    else if (tag !== 'pHYs' || length !== 9) throw Error();
    offset += 12 + length;
  }
  throw Error();
}
