import { isDeepStrictEqual } from 'node:util';
import { createHash } from 'node:crypto';
import { retrievalTool, type ChatRetrieval } from './retrieval.js';
import { IndexPending, pdfCoverage } from '@nexus/knowledge-core';
import { modelAttempts } from './attempts.js';
import { revisedQuestion, type KnowledgeDirectory } from '@nexus/assistant-core';
import { continueRead, type Call } from '@nexus/agent-runtime';
import type {
  ReadTask, ReadTasks, ReadWorker, TextSource, syntheticLaunches,
} from '@nexus/assistant-core';
import type { createSourceSync, FileInput, openFileProcessing, ParsedFile } from '@nexus/knowledge-core';
import type { ModelReleases } from '@nexus/model-core';
import { createManagedModels } from './managed-models.js';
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
  preview?(document: T, page: number): string | null | undefined;
  models?: ModelReleases;
  retrieval?: ChatRetrieval;
  knowledge?: KnowledgeDirectory;
  send: ChatSend;
}

// 显式装配的隔离读取。身份、共享策略和授权读取都由可信适配器提供。
export function createFileReads<T extends ParsedFile>(options: FileReads<T>) {
  const { store, processing, share, launches } = options;
  const models = options.models ?? createManagedModels();

  const indexPolicy = 'knowledge-search-v1';
  let retrieval = options.retrieval;
  let knowledge = options.knowledge ?? options.source?.directory;

  const plan: ReadTasks['plan'] = task => {
    const { scope } = task;
    let files;
    if (task.launched && scope.mode === 'selectedOnly') {
      files = scope.files;
    } else if (!task.launched && scope.mode === 'knowledgeBases' && scope.latestFileId) {
      const file = options.source?.directory.latest(task.userId, task.assistantId, scope.knowledgeBaseIds, scope.latestFileId);
      if (!file) return;
      files = [file];
    } else if (retrieval && task.knowledgeMembers && scope.mode === 'knowledgeBases') {
      const visible = knowledge?.resolve(task.userId, task.assistantId, scope.knowledgeBaseIds);
      if (!visible || !task.knowledgeMembers.every(old => visible.some(current =>
        old.fileId === current.fileId && old.versionId === current.versionId))) return;
      // 一次检索覆盖本次获准的完整版本集合。以范围摘要区分依赖，不将命中正文存进任务队列。
      const digest = (values: unknown) => createHash('sha256').update(JSON.stringify(values)).digest('hex');
      return [{ id: 'search', stage: 'index', share, toolVersion: indexPolicy,
        fileId: digest(scope.knowledgeBaseIds), versionId: digest(task.knowledgeMembers) }];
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

  const readTasks: ReadTasks & {
    models: ModelReleases;
    connectSearch(search: ChatRetrieval, directory: KnowledgeDirectory): void;
  } = {
    connectSearch(search, directory) {
      retrieval = search;
      knowledge = directory;
    },
    store, plan, models,
    bindModel: selection => models.bind('inference', selection).revision,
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
    async lookup(call, task, signal) {
      const { fileId, versionId } = call;
      // 用户读取可取消。已取到版本后，解析由共享任务自己的截止时间控制。
      return processing.process(call, () => options.read(task, { fileId, versionId }, signal), AbortSignal.timeout(25_000));
    },
    async resume(task, signal, evidence) {
      const results = [];
      const text = revisedQuestion(task.text, task.additions);
      const question = task.priorCode && !/\bE\d{3}\b/i.test(text) ? task.priorCode + ' ' + text : text;
      if (!task.modelRevision) return { reason: 'version' };
      async function verify() {
        const auth = await check(task, signal);
        signal.throwIfAborted();
        if (auth.subject !== task.userId || auth.allowed !== true || !Number.isFinite(auth.remaining) || auth.remaining <= 0 || auth.needsInput) {
          throw new Error('无法继续读取');
        }
        await task.verifyLease();
        task.verifyAssistant?.(auth.permissions);
      }
      for (const call of task.calls) {
        if (call.stage === 'index') {
          if (!retrieval) return { reason: 'version' };
          const search = retrievalTool(retrieval, {
            ...task, text: question, history: [], evidence, verifyAssistant: undefined,
            verifyKnowledge() {
              if (!isDeepStrictEqual(plan(task), task.calls)) throw new Error('检索权限失效');
            },
          }, models.ledger, () => {}, options.models, { revision: task.modelRevision, verify });
          try {
            const text = await search.execute({}, call.id, signal);
            if (!JSON.parse(text).sources.length) return { reason: 'noMatch' };
            results.push({ id: call.id, text });
          } catch (error) {
            if (error instanceof IndexPending) return { pending: true };
            throw error;
          }
          continue;
        }
        const result = task.results.find(item => item.id === call.id);
        if (!result) return { reason: 'version' };
        const document = await processing.get(call);
        if (!document || document.parseId !== result.text || document.versionId !== call.versionId ||
            document.fileId !== call.fileId) return { reason: 'version' };
        const coverage = pdfCoverage(document);
        if (coverage) evidence.noteCoverage(coverage);
        const source = options.find(document, question);
        if (source && (source.fileId !== call.fileId || source.versionId !== call.versionId ||
            source.parseId !== result.text)) return { reason: 'version' };
        const item = source ? evidence.register(call.id, source) : null;
        results.push({ id: call.id, text: JSON.stringify(item) });
      }
      if (results.every(r => r.text === 'null')) {
        return evidence.hasCoverageGaps ? { draft: '[]' } : { reason: 'noMatch' };
      }
      const binding = models.bind('inference', task.model, task.modelRevision);
      const model = createAgentModel({
        ...binding, selection: task.model, classify: () => 'Restricted', notify() {},
        metering: { ledger: models.ledger, priority: binding.priority, userId: task.userId, runId: task.runId,
          reserveTokens: 32_000, maxOutputBytes: 24_576 },
        async send(request, abort, call) {
          await verify();
          if (!binding.authorized(request.deployment)) throw new Error('模型部署已停用');
          const response = await options.send(request, abort, call);
          call.firstToken();
          if (typeof response !== 'string' || response.length > 8192) throw new Error('续答只接受陈述');
          return response;
        },
      });
      const draft = await continueRead({
        prompt: question, additions: [], results,
        calls: task.calls.map(({ id, fileId, versionId, stage }): Call => stage === 'index'
          ? { id, name: 'searchKnowledge', args: {} } : { id, name: 'read', args: { fileId, versionId } }),
      }, [task.prompt, '仅根据版本读取结果返回带证据的陈述。'].filter(Boolean).join('\n'), model, signal);
      return { draft, attempts: modelAttempts(models.ledger, task.runId) };
    },
  };
  async function reconcile() {
    await options.source?.reconcile();
    if (retrieval) await store.notify(worker, { share, stage: 'index', toolVersion: indexPolicy });
    await store.notify(worker, { share, stage: 'parse', toolVersion: processing.revision });
  }
  return { readTasks, worker, reconcile };
}
