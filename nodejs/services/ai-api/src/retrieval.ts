import { observeAttempt } from './telemetry.js';
import type { RuntimeTool } from '@nexus/agent-runtime';
import type { Question } from '@nexus/assistant-core';
import type { createRetrievalIndex } from '@nexus/knowledge-core';
import { createModelSession, type Metering, type ModelOptions, type ModelReleases } from '@nexus/model-core';

type Options = Omit<ModelOptions<unknown>, 'purpose' | 'metering'>;

export type ChatRetrieval = (run: Pick<Question, 'userId' | 'assistantId' | 'runId' | 'scope'>) => {
  index: Pick<ReturnType<typeof createRetrievalIndex>, 'search'>;
  embedding: Options;
  rerank?: Options;
};

export function retrievalTool(
  provide: ChatRetrieval, question: Pick<Question, 'userId' | 'assistantId' | 'runId' | 'scope' | 'text' |
    'verifyKnowledge' | 'knowledgeMembers' | 'verifyAssistant' | 'history' | 'evidence'>, ledger: Metering['ledger'], onDegraded: () => void, models?: ModelReleases,
  resume?: { revision: string; verify(): Promise<void> },
): RuntimeTool {
  const { userId, assistantId, runId, scope, verifyKnowledge, knowledgeMembers } = question;
  if (!verifyKnowledge || !knowledgeMembers) throw new Error('检索范围不可确认');
  const { index, embedding, rerank } = provide({ userId, assistantId, runId, scope });

  const bindings = {
    embedding: models?.bind('embedding', embedding.selection, resume?.revision),
    rerank: rerank && models?.bind('rerank', rerank.selection, resume?.revision),
  };
  const session = (purpose: 'embedding' | 'rerank', options: Options) => {
    const binding = bindings[purpose];
    return createModelSession({
      ...options, ...binding, purpose,
      authorized: id => (!binding || binding.authorized(id)) && options.authorized(id),
      metering: { userId, runId, ledger, reserveTokens: 32_000, priority: binding?.priority },
      async send(request, signal, call) {
        // 排队和重试期间可能撤权。每次实际发送时都要重新确认。
        if (resume) await resume.verify();
        if (binding && !binding.authorized(request.deployment)) throw new Error('模型已停用');
        question.verifyAssistant?.();
        verifyKnowledge();
        const start = performance.now();
        let result;
        try {
          result = await options.send(request, signal, call);
          return result;
        } finally {
          observeAttempt('model', result !== undefined, performance.now() - start);
        }
      },
    });
  };

  return {
    name: 'searchKnowledge', description: '按用户原问题在本轮获准的知识库内检索，返回可引用的原文。',
    parameters: { type: 'object', properties: {}, additionalProperties: false },
    async execute(_input, id, signal) {
      const result = await index.search({
        text: question.text, previous: question.history.at(-1)?.text, signal,
        versions() { verifyKnowledge(); return knowledgeMembers; },
        embedding: session('embedding', embedding), rerank: rerank && session('rerank', rerank),
      });
      verifyKnowledge();
      if (result.degraded) onDegraded();
      const sources = [...result.hits, ...result.context].map(row => question.evidence.register(id, row));
      return JSON.stringify({ sources, degraded: result.degraded });
    },
  };
}
