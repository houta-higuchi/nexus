import { isDeepStrictEqual } from 'node:util';
import { continueRead } from '@nexus/agent-runtime';
import type {
  ReadTask, ReadTasks, ReadWorker, TextSource, syntheticLaunches,
} from '@nexus/assistant-core';
import type { createSourceSync, FileInput, openFileProcessing, ParsedFile } from '@nexus/knowledge-core';
import { createModelLedger } from '@nexus/model-core';
import type { ChatSend } from './chat-model.js';
import { createAgentModel } from './model.js';

interface FileReads<T extends ParsedFile> {
  store: ReadTasks['store'];
  processing: ReturnType<typeof openFileProcessing<T>>;
  launches: ReturnType<typeof syntheticLaunches>;
  source?: ReturnType<typeof createSourceSync>;
  share: string;
  check: ReadWorker['check'];
  read(task: ReadTask, file: { fileId: string; versionId: string }, signal: AbortSignal): Promise<FileInput | undefined>;
  find(document: T, question: string): TextSource | undefined;
  preview?(document: T, page: number): string | undefined;
  send: ChatSend;
}

// 显式装配的隔离读取。身份、共享策略和授权读取都由可信适配器提供。
export function createFileReads<T extends ParsedFile>(options: FileReads<T>) {
  const { store, processing, share, launches } = options;
  const ledger = createModelLedger({ perRun: { requestsPerMinute: 2 } });

  const plan: ReadTasks['plan'] = task => {
    const { scope } = task;
    let files;
    if (task.launched && scope.mode === 'selectedOnly') {
      files = scope.files;
    } else if (!task.launched && scope.mode === 'knowledgeBases' && scope.latestFileId) {
      const file = options.source?.directory.latest(task.userId, task.assistantId, scope.knowledgeBaseIds, scope.latestFileId);
      if (!file) return;
      files = [file];
    } else return;
    return files.map(({ fileId, versionId }, i) => ({
      id: 'read-' + i, fileId, versionId, share, toolVersion: processing.revision, stage: 'parse',
    }));
  };

  const check: ReadWorker['check'] = async (task, signal) => {
    const expected = plan(task);
    const denied = { allowed: false, subject: '', remaining: 0 };
    if (!expected || !isDeepStrictEqual(expected, task.calls)) return denied;
    const visible = () => {
      if (task.scope.mode === 'knowledgeBases') return isDeepStrictEqual(plan(task), expected);
      if (task.scope.mode !== 'selectedOnly') return false;
      try { launches.resolve(task.userId, task.scope.files); return true; }
      catch { return false; }
    };
    if (task.scope.mode === 'selectedOnly' && !visible()) return denied;
    const result = await options.check(task, signal);
    // 等待任务准入期间可能出现新版或撤权，出站及交付不能复用等待前的版本许可。
    if (!visible()) return denied;
    return result;
  };

  const readTasks: ReadTasks = {
    store, plan,
    async preview(file, parseId, page) {
      const document = await processing.get({ ...file, share });
      if (document?.parseId !== parseId || document.fileId !== file.fileId ||
          document.versionId !== file.versionId) return;
      return options.preview?.(document, page);
    },
    async visible(task) {
      try {
        const result = await check({ additions: [], ...task }, AbortSignal.timeout(5000));
        return result.allowed === true && result.subject === task.userId;
      } catch { return false; }
    },
  };

  const worker: ReadWorker = {
    check,
    lookup(call, task, signal) {
      const { fileId, versionId } = call;
      return processing.process(call, () => options.read(task, { fileId, versionId }, signal), signal);
    },
    async resume(task, signal, evidence) {
      const results = [];
      const question = [task.text, ...task.additions].join('\n');
      for (const call of task.results) {
        const document = await processing.get(call);
        if (!document || document.parseId !== call.text || document.versionId !== call.versionId ||
            document.fileId !== call.fileId) return { reason: 'version' };
        const source = options.find(document, question);
        if (source && (source.fileId !== call.fileId || source.versionId !== call.versionId ||
            source.parseId !== call.text)) return { reason: 'version' };
        const item = source ? evidence.register(call.id, source) : null;
        results.push({ id: call.id, text: JSON.stringify(item) });
      }
      if (results.every(r => r.text === 'null')) return { reason: 'noMatch' };
      const model = createAgentModel({
        revision: processing.revision, selection: task.model, classify: () => 'Restricted',
        metering: { ledger, userId: task.userId, runId: task.runId, reserveTokens: 32000 },
        deployments: [{
          id: 'sample', provider: 'synthetic', model: 'sample-fast', zone: 'dedicated',
          levels: ['Restricted'], capabilities: ['text','tools'], maxInputBytes: 32000, toolProtocol: 'nexus-v1',
        }],
        routes: [{ purpose: 'inference', selection: task.model, deployments: ['sample'] }],
        authorized: id => id === 'sample', notify() {},
        async send(request, abort, call) {
          const auth = await check(task, signal);
          signal.throwIfAborted();
          if (auth.subject !== task.userId || auth.allowed !== true || !Number.isFinite(auth.remaining) || auth.remaining <= 0 || auth.needsInput) {
            throw new Error('无法继续读取');
          }
          task.verifyAssistant?.(auth.permissions);
          const response = await options.send(request, abort, call);
          call.firstToken();
          if (typeof response !== 'string') throw new Error('续答只接受陈述');
          return response;
        },
      });
      const draft = await continueRead({
        prompt: task.text, additions: task.additions, results,
        calls: task.calls.map(({ id, fileId, versionId }) => ({ id, name: 'read', args: { fileId, versionId } })),
      }, [task.prompt, '仅根据版本读取结果返回带证据的陈述。'].filter(Boolean).join('\n'), model, signal);
      return { draft };
    },
  };
  async function reconcile() {
    await options.source?.reconcile();
    await store.notify(worker, { share, stage: 'parse', toolVersion: processing.revision });
  }
  return { readTasks, worker, reconcile };
}
