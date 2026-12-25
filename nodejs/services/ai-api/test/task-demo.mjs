// 只装配到隔离演示，两个合成身份获准共享同一对样本。
import { openReadTasks } from '@nexus/assistant-core';
import { createAgentModel } from '@nexus/ai-api';
import { continueRead } from '@nexus/agent-runtime';
import { createModelLedger } from '@nexus/model-core';

const share = process.env.ASSISTANT_TASK_SCOPE ?? 'demo:v1';
const samples = ['合成会议清单', '合成写作提纲'];
export const calls = ['A', 'B'].map(fileId => ({
  id: 'read-' + fileId, fileId, versionId: 'v1', toolVersion: 'read-v1', stage: 'parse', share,
}));
function eligible(task) {
  return ['lin','chen'].includes(task.userId) && task.assistantId === 'general' && task.scope.mode === 'auto';
}
async function visible(task) {
  return eligible(task) && task.calls.length === 2 && task.calls.every((call, i) =>
    Object.entries(calls[i]).every(([key, value]) => call[key] === value));
}
export async function openDemo() {
  if (!process.env.ASSISTANT_TEST_DB) throw new Error('请提供隔离合成数据库 ASSISTANT_TEST_DB');
  const store = openReadTasks(process.env.ASSISTANT_TEST_DB);
  await store.migrate();
  return {
    store, visible,
    plan(task) {
      if (eligible(task) && task.text.startsWith('等待读取')) return calls;
    },
  };
}

export function syntheticReader(ready) {
  const ledger = createModelLedger({ perRun: { requestsPerMinute: 2 } });
  return {
    async check(task) {
      return {
        subject: task.userId, allowed: await visible(task), remaining: 2,
        needsInput: task.text.includes('缺参数') && !task.additions.length,
      };
    },
    async lookup(call) {
      if (call.fileId === 'B' && !ready) return { status: 'pending' };
      return { status: 'ready', text: samples[call.fileId === 'A' ? 0 : 1], versionId: 'v1' };
    },
    async resume(task, signal) {
      const model = createAgentModel({
        revision: 'read-v1', selection: task.model, classify: () => 'Restricted',
        metering: { ledger, userId: task.userId, runId: task.runId, reserveTokens: 32000 },
        deployments: [{
          id: 'sample', provider: 'synthetic', model: 'sample-fast', zone: 'dedicated',
          levels: ['Restricted'], capabilities: ['text','tools'], maxInputBytes: 32000, toolProtocol: 'nexus-v1',
        }],
        routes: [{ purpose: 'inference', selection: task.model, deployments: ['sample'] }],
        authorized: id => id === 'sample', notify() {},
        async send({ parts }, _abort, call) {
          const results = parts.filter(part => part.kind === 'result').map(part => JSON.parse(part.content));
          if (results.length !== 2 || results.some((result, i) =>
            result.text !== samples[i] || result.id !== calls[i].id)) throw new Error('读取内容不符');
          const last = JSON.parse(parts.at(-1).content);
          const response = last.role === 'user' && last.text.includes('只看 A')
            ? samples[0] : samples.join('、');
          call.firstToken();
          call.report({ inputTokens: Buffer.byteLength(JSON.stringify(parts)), outputTokens: Buffer.byteLength(response) });
          return response;
        },
      });
      return continueRead({
        prompt: task.text, additions: task.additions, results: task.results,
        calls: task.calls.map(({ id, fileId, versionId }) => ({ id, name: 'read', args: { fileId, versionId } })),
      }, '只核对指定版本的合成清单。', model, signal);
    },
  };
}
