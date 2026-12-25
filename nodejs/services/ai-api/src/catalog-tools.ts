import type { Question } from '@nexus/assistant-core';
import type { createToolCatalog, RunContext } from '@nexus/tool-core';
import type { ChatTools } from './chat-model.js';

// 每个请求绑定新版本，已交给 Pi 的调用始终通过原 Run 再鉴权。
export function catalogToolChat(
  catalog: ReturnType<typeof createToolCatalog>,
  context: (question: Question) => Pick<RunContext, 'tenantId' | 'maxCalls' | 'scope'>,
): ChatTools {
  return question => {
    if (question.scope.mode !== 'auto') return [];
    return catalog.beginRun({
      ...context(question),
      subjectId: question.userId, runId: question.runId, assistantId: question.assistantId,
    }).discover();
  };
}
