import { createAssistantApp, personalSession, registerFileJobVerification } from '@nexus/ai-api';
import { openFileLaunches, openFileJobs } from '@nexus/assistant-core';
import { openFileProcessing, selectedParser, textParser } from '@nexus/knowledge-core';
import { appendFileSync, existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

// 只在本地夹具中准备已就绪材料。通过实际用户和机器授权读取 File，不预置证据或答案。
export async function answers(settings, afterParse) {
  const directory = settings.launch.modelDirectory;
  if (!directory) return;
  const file = join(directory, 'fault');
  const fault = () => existsSync(file) ? readFileSync(file, 'utf8') : '';
  const root = settings.launch.pageReader;
  const parser = root ? selectedParser({
    python: join(root, '.venv', 'bin', 'python'), script: join(root, 'reader.py'),
  }) : textParser;
  const processing = openFileProcessing(settings.database, afterParse ? {
    revision: parser.revision,
    async parse(input, signal) {
      const document = await parser.parse(input, signal);
      await afterParse(document);
      return document;
    },
  } : parser);
  await processing.migrate();
  return {
    processing,
    excerpts: settings.launch.excerpts,
    share: settings.launch.waiting ? () => 'manual-readers' : undefined,
    prepare: settings.launch.waiting ? undefined : (job, read) => processing.process(job, read, AbortSignal.timeout(25_000)),
    model: {
      revision: 'isolated', purpose: 'inference', selection: 'auto', notify() {},
      routes: [{ purpose: 'inference', selection: 'auto', deployments: ['isolated'] }],
      deployments: [{ id: 'isolated', get zone() { return fault() === 'external' ? 'external' : 'dedicated'; }, provider: 'local', model: 'fixture',
        levels: ['Restricted'], capabilities: ['text'], maxInputBytes: 65536 }],
      authorized: () => true,
      async send(request) {
        appendFileSync(join(directory, 'input'), JSON.stringify(request.parts) + '\n', { mode: 0o600 });
        const items = request.parts.filter(p => p.kind === 'document').map(part => JSON.parse(part.content));
        const mode = fault();
        return JSON.stringify(items.map(({ excerpt, evidenceId }) => ({
          kind: 'fact',
          text: mode === 'wrong-value' ? excerpt.replace('75', '85') :
            mode === 'wrong-unit' ? excerpt.replace('℃', '℉') : excerpt,
          evidenceIds: [mode === 'unknown' || mode.startsWith('ev_') ? mode : evidenceId],
        })));
      },
    },
  };
}

export default async ({ settings, https }) => {
  // Only advance the isolated launch store's clock. IAM and SSO still use real time.
  const clockFile = settings.launch.modelDirectory && join(settings.launch.modelDirectory, 'launch-clock');
  const clock = () => clockFile && existsSync(clockFile) ? JSON.parse(readFileSync(clockFile, 'utf8')) : Date.now();
  const store = openFileLaunches(settings.database, { tenant: 'isolated', assistantId: 'manual' }, clock);
  await store.migrate();
  const access = settings.launch.jobs;
  const jobs = access && openFileJobs(settings.database);
  await jobs?.migrate();
  const app = await createAssistantApp({
    session: personalSession(settings), https,
    fileLaunches: { ...settings, ...settings.launch, store, answers: await answers(settings),
      tasks: jobs && { jobs, submit: access.submit } },
  });
  if (jobs) {
    const trace = (stage, status) => appendFileSync(join(settings.launch.modelDirectory, 'steps'),
      stage + ' ' + status + '\n', { mode: 0o600 });
    const api = app.getHttpAdapter().getInstance();
    api.addHook('onResponse', async (request, reply) => {
      if (request.url.startsWith('/internal/ai/file-tasks/')) trace('verify', reply.statusCode);
    });
    registerFileJobVerification(api, {
      authority: settings.authority, revision: settings.revision, ...access.verifier,
    }, jobs.verify, async request => {
      const response = await fetch(request);
      trace('machine', response.status);
      return response;
    });
  }
  return app;
};
