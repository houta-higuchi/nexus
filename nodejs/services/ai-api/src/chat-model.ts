import type { PersonalMemory } from '@nexus/memory-core';
import { runAgent, type Message, type Call, type RuntimeTool } from '@nexus/agent-runtime';
import { sampleManual, findAlarmLimit } from '@nexus/knowledge-core';
import { allowedTools, turnLimit, preferenceContext, alarmInference, versionConflict, measurementInference, fitHistory, queryProgress, type Execute, type Question, type HistoryItem } from '@nexus/assistant-core';
import { ModelLimit, ModelUnavailable } from '@nexus/model-contracts';
import type { ModelAttempt, Deployment, ModelCall, Metering, ModelReleases } from '@nexus/model-core';
import { measurementTool, type CatalogRun } from './measurement.js';
import { retrievalTool, type ChatRetrieval } from './retrieval.js';
import { observeAttempt } from './telemetry.js';
import { createAgentModel, modelParts } from './model.js';

const replies = {
  meeting: '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。',
  writing: '先用一句话点明结论。\n接着列出两项支持材料。\n最后写清希望读者采取的行动。',
  plan: '把目标写成一句可验证的结果。\n按依赖顺序列出步骤，再确定本周可以完成的第一步。',
  help: '这里是合成演示环境。\n我可以示范如何准备会议、制定计划或整理写作提纲。',
};

export type ChatSend = (request: ModelAttempt, signal: AbortSignal | undefined, call: ModelCall) => Promise<string | Call[]>;
type ChatTool = RuntimeTool & { version?: string; readOnly?: boolean };
export type ChatTools = ((question: Question, record: (summary: string, evidenceId?: string) => void) => ChatTool[] | (() => ChatTool[])) & {
  begin?: (question: Question) => CatalogRun;
};

const failureCodes = new Set(['invalid_input', 'invalid_output', 'denied', 'unavailable',
  'duplicate', 'budget_exceeded', 'unknown', 'timeout', 'cancelled']);

function traceTool(tool: ChatTool, question: Question, turn: number): RuntimeTool {
  return {
    ...tool,
    async execute(input, id, signal) {
      const start = performance.now();
      let outcome = 'unknown';
      try {
        question.verifyAssistant?.();
        question.skill?.verify(question.evidence.devices());
        const text = await tool.execute(input, id, signal);
        outcome = 'success';
        if (tool.version) {
          // 目录工具返回 ToolResult。仅接受已知结果码，不记录调用方提供的标识、参数或正文。
          try {
            const result = JSON.parse(text);
            if (result?.status === 'failed') outcome = failureCodes.has(result.code) ? result.code : 'unknown';
            else if (result?.status === 'partial') outcome = 'partial';
          } catch { outcome = 'invalid_output'; }
        }
        return text;
      } finally {
        const durationMs = performance.now() - start;
        observeAttempt('tool', outcome === 'success' || outcome === 'partial', durationMs);
        question.recordTool({ name: tool.name, version: tool.version ?? 'unknown', turn, outcome, durationMs });
      }
    },
  };
}

export function sampleResponse({ parts }: ModelAttempt): string | Call[] {
  const current = parts.findLastIndex(part => part.kind === 'user');
  const text: string = JSON.parse(parts[current]!.content).text;
  const declarations = parts.find(part => part.kind === 'tools');
  const available: string[] = declarations ? JSON.parse(declarations.content).map((t: RuntimeTool) => t.name) : [];
  const results = parts.slice(current + 1).filter(p => p.kind === 'result');
  if (available.includes('searchKnowledge')) {
    if (!results.length) return [{ id: 'lookup', name: 'searchKnowledge', args: {} }];
    const result = JSON.parse(results[0]!.content);
    if (result.failed) return '[]';
    const { sources }: { sources: { evidenceId: string; excerpt: string }[] } = JSON.parse(result.text);
    const manuals = sources.filter(source => /^E\d{3} 适用于/.test(source.excerpt));
    const compare = manuals.length > 1 || /两版|版本差异/.test(text);
    const claims = (compare ? manuals : sources.slice(0, 1)).map(({ evidenceId, excerpt }) => ({
      kind: 'fact', text: excerpt, evidenceIds: [evidenceId],
    }));
    if (compare) claims.push({
      kind: 'inference', text: versionConflict, evidenceIds: manuals.map(source => source.evidenceId),
    });
    if (available.includes('device_query')) {
      if (results.length === 1) return [{ id: 'measure', name: 'device_query', args: {} }];
      const measurement = JSON.parse(results[1]!.content);
      if (measurement.failed) return JSON.stringify([...claims, { kind: 'gap', evidenceIds: [] }]);
      const { evidenceId, excerpt } = JSON.parse(measurement.text);
      claims.push({ kind: 'fact', text: excerpt, evidenceIds: [evidenceId] });
      for (const manual of manuals) {
        claims.push({ kind: 'inference', text: measurementInference, evidenceIds: [manual.evidenceId, evidenceId] });
      }
    }
    return JSON.stringify(claims);
  }
  if (available.includes('readAlarmLimit')) {
    if (!results.length) return [{ id: 'limit', name: 'readAlarmLimit', args: {} }];
    const result = JSON.parse(results[0]!.content);
    if (result.failed) return '[]';
    const evidence = JSON.parse(result.text);
    if (!evidence) return '[]';
    const evidenceIds = [evidence.evidenceId];
    return JSON.stringify([
      { kind: 'fact', text: evidence.excerpt, evidenceIds },
      { kind: 'inference', text: alarmInference, evidenceIds },
    ]);
  }
  const previous = parts.slice(0, current).findLast(p => p.kind === 'assistant');
  const deviceCode = text.match(/\bE[0-9]{3}\b/)?.[0];
  if (!results.length && deviceCode && /读数/.test(text) && available.includes('http_readings')) {
    return [{ name: 'http_readings', id: 'read', args: { code: deviceCode } }];
  }
  const followUp = available.includes('manual_query') && previous?.content.includes('合成设备 E001 实测');
  if (available.includes('device_query') && (followUp || /E[0-9]{3}|设备/.test(text)) && !results.length) {
    const code = text.match(/E[0-9]{3}/)?.[0] ?? 'E001';
    return [{ name: 'device_query', id: 'measure', args: {
      code, from: '2026-01-01T00:00:00Z', to: '2026-01-06T00:00:00Z',
    } }];
  }
  if (available.includes('manual_query') && results.length === 1) {
    const result = JSON.parse(results[0]!.content);
    if (result.name === 'device_query' && !result.failed && JSON.parse(result.text).data?.code === 'E001') {
      return [{ name: 'manual_query', id: 'compare', args: {} }];
    }
  }
  if (/会议|开会/.test(text)) return replies.meeting;
  if (/计划|目标/.test(text)) return replies.plan;
  if (/写|提纲|总结/.test(text) || parts[0]?.content.includes('写作')) return replies.writing;
  return replies.help;
}

function synthetic(request: ModelAttempt, call: ModelCall, reused?: Question['reused']) {
  // 示例重写为简短的事实清单，不复述旧推断。
  const answer = reused ? JSON.stringify(reused.map(({ evidenceId, excerpt }) => ({
    kind: 'fact', text: excerpt, evidenceIds: [evidenceId],
  }))) : sampleResponse(request);
  // 合成模型按 UTF-8 字节计数，保持与输入窗口一致。
  call.report({
    inputTokens: Buffer.byteLength(JSON.stringify(request.parts)),
    outputTokens: Buffer.byteLength(typeof answer === 'string' ? answer : JSON.stringify(answer)),
  });
  return answer;
}

function messages({ text, answer }: HistoryItem): Message[] {
  const result: Message[] = [{ role: 'user', text }];
  if (answer !== undefined) result.push({ role: 'assistant', calls: [], text: answer });
  return result;
}

function measure(item: HistoryItem) {
  // 每个历史片段插入非空的 parts 数组，去掉中括号，计入分隔逗号。
  const parts = modelParts({ instructions: '', tools: [], messages: messages(item) }).slice(1);
  return Buffer.byteLength(JSON.stringify(parts)) - 1;
}

export const deployments: Deployment[] = ['sample-fast', 'sample-pro'].map(model => ({
  id: model, provider: 'synthetic', model, zone: 'dedicated', levels: ['Restricted'],
  capabilities: ['text', 'stream', 'tools'], toolProtocol: 'nexus-v1',
  maxInputBytes: model === 'sample-fast' ? 16_000 : 32_000,
}));

interface ChatOptions {
  ledger: Metering['ledger'];
  send?: ChatSend;
  tools?: ChatTools;
  retrieval?: ChatRetrieval;
  memory?: PersonalMemory;
  models?: ModelReleases;
}

export function chatExecutor({ ledger, send, tools: provideTools, retrieval, memory, models }: ChatOptions): Execute {
  return async (question, emit, signal, drainSteering) => {
    if (question.skill?.clarification) return emit(question.skill.clarification);
    const { model: selection, text } = question;
    const { userId, assistantId, temporary } = question;
    const scope = { userId, assistantId, temporary, allowsSource: question.memory?.allowsSource };
    const progress = queryProgress(question.recordStop);
    const files = question.scope.mode === 'selectedOnly' ? question.scope.files : question.knowledgeMembers;
    const manual = !question.launchFiles && files?.some(file =>
      file.fileId === sampleManual.fileId && file.versionId === sampleManual.versionId);
    let degraded = false;
    const search = !question.reused && retrieval && question.scope.mode === 'knowledgeBases'
      ? retrievalTool(retrieval, question, ledger, () => { degraded = true; }, models) : undefined;
    const managed = models?.bind('inference', selection);
    if (memory && question.memory && !question.reused && !question.reanalyze) {
      const task = await memory.prepareExtraction({ ...scope, conversationId: question.memory.conversationId }, {
        runId: question.runId, text, sensitive: !question.memory.allowsExtraction(),
      });
      if (task) question.memory.afterCompletion(task);
    }
    if (question.skill?.notice) emit(question.skill.notice + '\n');
    const grounded = !!question.reused || !!search || manual;
    const sources = new Map<string, string>();
    const provider = !question.reused && question.scope.mode === 'auto' ? provideTools?.(question, (summary, evidenceId) => {
      if (evidenceId) sources.set(summary, evidenceId);
      progress.record(summary);
    }) : undefined;
    let tools: ChatTool[] = Array.isArray(provider) ? provider : [];
    let rounds = 0;
    const usedPreferences = new Set<number>();
    const model = createAgentModel({
      revision: 'demo-v1', deployments, selection,
      metering: { ledger, priority: managed?.priority, userId: question.userId, runId: question.runId, reserveTokens: 32_000, maxOutputBytes: 24_576 },
      routes: [
        { purpose: 'inference', selection: 'auto', deployments: ['sample-fast', 'sample-pro'] },
        { purpose: 'inference', selection: 'fast', deployments: ['sample-fast'] },
        { purpose: 'inference', selection: 'deep', deployments: ['sample-pro'] },
        { purpose: 'inference', selection: { model: 'sample-pro' }, deployments: ['sample-pro'] },
      ],
      classify: () => 'Restricted',
      authorized: id => deployments.some(item => item.id === id),
      ...managed,
      notify(notice) {
        if (notice.type === 'model-switched') emit(notice.message);
      },
      async send(request, abort, call) {
        // 额度准入可能异步等待。本轮工具调用也可能依赖之前模型轮次中使用的偏好。
        if (memory && usedPreferences.size) {
          const current = await memory.recall(scope, '');
          if ([...usedPreferences].some(id => !current.some(item => item.revision === id))) {
            throw new Error('偏好或来源已失效');
          }
          abort?.throwIfAborted();
        }
        question.verifyAssistant?.();
        question.skill?.verify(question.evidence.devices());
        question.verifyLaunch?.();
        question.verifyKnowledge?.();
        if (managed && !managed.authorized(request.deployment)) throw new ModelUnavailable();
        const start = performance.now();
        let answer;
        try {
          answer = send ? await send(request, abort, call) : synthetic(request, call, question.reused);
        } finally {
          observeAttempt('model', answer !== undefined, performance.now() - start);
        }
        question.skill?.verify(question.evidence.devices());
        call.firstToken();
        if (Array.isArray(answer)) {
          if (!answer.length || answer.length > 8 || Buffer.byteLength(JSON.stringify(answer)) > 2048 ||
            answer.some(call => typeof call?.id !== 'string' || !call.id || !call.args ||
              typeof call.args !== 'object' || Array.isArray(call.args) || !tools.some(t => t.name === call.name))) {
            return progress.stop('invalid_call');
          }
          return progress.accept(answer) ? answer : '已停止。';
        }
        if (typeof answer !== 'string' || answer.length > 8192) throw new Error('模型响应无效');
        if (progress.projected) return '已核对。';
        if (grounded) return typeof answer === 'string' && answer.length <= 8192 ? answer : '[]';
        // 合成环境只投影预先批准的示例，真实企业陈述必须另走证据核验。
        if (!Object.values(replies).includes(answer)) throw new Error('回答未核验');
        return answer;
      },
    });
    const target = managed?.deployments.find(t => managed.authorized(t.id) && t.levels.includes('Restricted'))
      ?? deployments[selection === 'deep' || typeof selection === 'object' ? 1 : 0]!;
    const selected: Message[] = [];
    if (question.skill) {
      selected.push({ role: 'user', text: '本轮技能仅提供方法，不授予权限或提供证据。\n' + [question.skill.notice, question.skill.instructions].filter(Boolean).join('\n') });
    }
    if (!question.reused && question.knowledgeMembers && !search) {
      selected.push({ role: 'user', text: '本轮获准的合成文件版本 ' + JSON.stringify(question.knowledgeMembers) });
    }
    if (question.reused) {
      selected.push({ role: 'user', text: JSON.stringify(question.reused) });
    } else if (search) {
      tools.push({ ...search, version: '1' });
      const device = measurementTool(question, provideTools?.begin?.(question));
      if (device) tools.push(device);
    } else if (manual) {
      tools.push({
        name: 'readAlarmLimit', version: '1', description: '在合成设备手册 V3 中按用户提问的报警编号查找温度上限',
        parameters: { type: 'object', properties: {}, additionalProperties: false },
        async execute(_input, id) {
          question.verifyKnowledge?.();
          const source = findAlarmLimit(sampleManual, text);
          return JSON.stringify(source ? question.evidence.register(id, source) : null);
        },
      });
    } else if (question.scope.mode === 'selectedOnly') {
      const resources = question.launchFiles ?? question.scope.files.map(file => ({
        ...file, title: file.fileId === 'A' ? 'sample-alpha' : 'sample-bravo',
      }));
      tools.push({
        name: 'readSelected', version: '1', description: '读取本轮明确选中的合成样本',
        parameters: { type: 'object', properties: {}, additionalProperties: false },
        async execute() {
          question.verifyLaunch?.();
          if (question.launchFiles) return JSON.stringify(resources);
          return JSON.stringify(resources.map(file => ({
            ...file, text: file.fileId === 'A' ? '合成会议清单' : '合成写作提纲',
          })));
        },
      });
      selected.push({ role: 'user', text: '仅使用以下合成资料 ' + JSON.stringify(resources) });
    }
    const inputs = question.inputs ?? [text];
    for (const prior of inputs.slice(0, -1)) {
      if (prior.trim()) selected.push({ role: 'user', text: prior });
    }
    const draft = await runAgent(inputs.at(-1)!, {
      context() {
        question.verifyAssistant?.();
        question.skill?.verify(question.evidence.devices());
        if (typeof provider === 'function') tools = provider();
        if (provider) tools = allowedTools(tools, question.reanalyze);
        return {
          instructions: question.reused
            ? question.prompt + '\n仅根据本轮复核的摘录重新组织回答，返回引用所附标识的 JSON 陈述数组。'
            : question.prompt,
          tools: tools.map(tool => traceTool(tool, question, rounds + 1)),
        };
      },
      async model(request, abort) {
        if (progress.stopped) return '已停止。';
        if (++rounds > turnLimit) return progress.stop('turn_limit');
        const current = [...selected, ...request.messages];
        const fixed = modelParts({ ...request, messages: current });
        const bytes = Buffer.byteLength(JSON.stringify(fixed));
        const limit = target.maxInputBytes - 2048;
        if (progress.projected && bytes > limit) return progress.stop('input_limit');
        let used = bytes;
        const revisions: number[] = [];
        if (memory && !question.temporary) {
          const preferences = await memory.recall(scope, question.text);
          if (preferences.length) {
            const text = preferenceContext(preferences);
            const cost = measure({ text });
            if (used + cost <= limit) {
              current.unshift({ role: 'user', text });
              used += cost;
              revisions.push(...preferences.map(p => p.revision));
              for (const id of revisions) usedPreferences.add(id);
            }
          }
        }
        const history = fitHistory(question, limit, used, measure, revisions);
        try {
          return await model({ ...request, messages: [...history.flatMap(messages), ...current] }, abort);
        } catch (error) {
          if (error instanceof ModelUnavailable) return progress.stop('model_unavailable');
          if (error instanceof ModelLimit) return progress.stop('model_limit');
          throw error;
        }
      },
      onEvent(event) {
        if (!grounded && !progress.projected && event.type === 'text' && event.text) emit(event.text);
      },
    }, { signal, drainSteering });
    if (grounded && !progress.projected) {
      if (degraded) emit('重排不可用，已按授权范围使用融合检索结果。');
      const claims = question.evidence.verify(draft);
      for (const [i, claim] of claims.entries()) {
        if (claim.kind !== 'gap' || claims[i - 1]?.kind !== 'gap') emit(claim);
      }
    }
    const facts = sources.size ? question.evidence.verify(JSON.stringify([...sources].map(([text, id]) => ({
      kind: 'fact', text, evidenceIds: [id],
    })))) : [];
    if (facts.length !== sources.size) throw new Error('无法核验查询结果');
    const verified = new Map([...sources.keys()].map((text, i) => [text, facts[i]!]));
    for (const summary of progress.segments()) {
      emit(verified.get(summary) ?? summary + '\n');
    }
  };
}
