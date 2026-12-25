import type { Question } from '@nexus/assistant-core';
import type { createToolCatalog, RunContext, ToolResult } from '@nexus/tool-core';
import type { ChatTools } from './chat-model.js';

// 每个请求绑定新版本，已交给 Pi 的调用始终通过原 Run 再鉴权。
export function catalogToolChat(
  catalog: ReturnType<typeof createToolCatalog>,
  context: (question: Question) => Pick<RunContext, 'tenantId' | 'maxCalls' | 'scope'>,
): ChatTools {
  const begin = (question: Question) => catalog.beginRun({
    ...context(question),
    subjectId: question.userId, runId: question.runId, assistantId: question.assistantId,
  });
  const tools: ChatTools = (question, record) => {
    if (question.scope.mode !== 'auto') return [];
    const run = begin(question);
    return () => run.discover().map(tool => ({
      ...tool, readOnly: catalog.list().some(definition => definition.name === tool.name &&
        definition.version === tool.version && definition.risk <= 1),
      async execute(input, id, signal) {
        const args = structuredClone(input);
        const text = await tool.execute(input, id, signal);
        const result: ToolResult = JSON.parse(text);
        if (result.status === 'failed') {
          record('查询未成功，请核对范围及权限。');
          return text;
        }
        if (!question.protectResult) throw new Error('无法复核工具来源');
        question.protectResult(active => run.permitsResult(tool, args, active));
        question.verifyKnowledge?.();
        const summary = tool.name + ' · v' + tool.version + ' · ' + result.summary;
        if (summary.length <= 1023) record(summary);
        else for (const line of summary.split('\n')) record(line);
        return text;
      },
    }));
  };
  return Object.assign(tools, { begin });
}
