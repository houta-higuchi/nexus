import { retirementAuthority, machineToken, onlineFileReader, taskExecutor, taskSubmitter, workerFileReader, type Version } from '@nexus/file-access';
import { cleanupDisclosures, type openFileJobs } from '@nexus/assistant-core';
import { assistantSession } from './session.js';

type Jobs = ReturnType<typeof openFileJobs>;
type Config = Readonly<{ authority: string; issuer: string; file: string; sourceRevision: string; targetRevision: string }>;
type Service = Readonly<{ credential: string; clientId: string; secret: string }>;
type Send = (request: Request) => Promise<Response>;

function admission(config: Config, credential: string) {
  return { application: 'Assistant', api: 'FileQa.Run', operation: 'FileQa.Run',
    revision: config.sourceRevision, origin: config.authority, credential };
}

function token(config: Config, service: Service, send: Send) {
  return machineToken({ origin: config.issuer, clientId: service.clientId, secret: service.secret,
    targetApplication: 'File' }, send);
}

// The site only receives the online credentials. Selection and runId come from a verified Run.
export function fileJobSite(jobs: Jobs, config: Config, submit: string, online: Service, send: Send = fetch) {
  const accept = taskSubmitter(admission(config, submit), send);
  const live = onlineFileReader({ ...config, credential: online.credential }, token(config, online, send), send);
  const session = assistantSession(config.issuer, (url, init) => send(new Request(url, init)));
  return {
    submit: (input: Parameters<Jobs['submit']>[0], userToken: string) => jobs.submit(input, userToken, accept),
    async result(taskId: string, userToken: string) {
      const current = await session(userToken);
      if (!current) return null;
      return jobs.result(taskId, current.sub, async version =>
        Boolean(await live.check({ userToken, selection: [version] }, version)));
    },
  };
}

// Only a trusted processor consumes the restricted stream. Its output stays in the protected job store.
export function fileJobWorker(jobs: Jobs, config: Config, worker: string, issue: Service,
  process: (version: Version, content: ReadableStream<Uint8Array>, signal: AbortSignal) => Promise<string | null>,
  send: Send = fetch) {
  const admit = taskExecutor(admission(config, worker), send);
  const reader = workerFileReader({ ...config, credential: issue.credential }, token(config, issue, send), send);
  return (message: { taskId: string }, signal?: AbortSignal) => jobs.run(message, {
    clientId: issue.clientId, targetRevision: config.targetRevision, admit,
    async process(job, version, signal) {
      const result = await reader.content(job, version, signal);
      if (!result) return null;
      try { return await process(version, result.value, signal); }
      finally { if (!result.value.locked) await result.value.cancel(); }
    },
  }, signal);
}

// A separate machine task. It receives no conversation, actor or candidate versions from the queue.
export function fileDisclosureWorker(database: string, config: Parameters<typeof retirementAuthority>[0],
  send: Send = fetch) {
  const authority = retirementAuthority(config, send);
  const tenant = config.tenant;
  return (signal?: AbortSignal) => cleanupDisclosures(database, tenant, authority, signal);
}
