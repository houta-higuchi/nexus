import { runAgent, type Message, type Call, type RuntimeTool } from '@nexus/agent-runtime';
import type { Execute, Question } from '@nexus/assistant-core';
import type { ModelAttempt, Deployment } from '@nexus/model-core';
import { createAgentModel } from './model.js';

const replies = {
  meeting: '先明确会议目标。\n列出待决定的问题，给每项分配时间。\n散会前确认负责人和截止日期。',
  writing: '先用一句话点明结论。\n接着列出两项支持材料。\n最后写清希望读者采取的行动。',
  plan: '把目标写成一句可验证的结果。\n按依赖顺序列出步骤，再确定本周可以完成的第一步。',
  help: '这里是合成演示环境。\n我可以示范如何准备会议、制定计划或整理写作提纲。',
};

export type ChatSend = (request: ModelAttempt, signal?: AbortSignal) => Promise<string | Call[]>;
export type ChatTools = (question: Question) => RuntimeTool[];

const synthetic: ChatSend = async request => {
  const { text } = JSON.parse(request.parts.at(-1)!.content);
  if (/会议|开会/.test(text)) return replies.meeting;
  if (/计划|目标/.test(text)) return replies.plan;
  if (/写|提纲|总结/.test(text) || request.parts[0]?.content.includes('写作')) return replies.writing;
  return replies.help;
};

const deployments: Deployment[] = ['sample-fast', 'sample-pro'].map(model => ({
  id: model, provider: 'synthetic', model, zone: 'dedicated', levels: ['Restricted'],
  capabilities: ['text', 'stream', 'tools'], toolProtocol: 'nexus-v1', maxInputBytes: 128_000,
}));

export function chatExecutor(send: ChatSend = synthetic, provideTools?: ChatTools): Execute {
  return async (question, emit, signal, drainSteering) => {
    const { model: selection, assistantId, text } = question;
    const tools = provideTools?.(question) ?? [];
    let rounds = 0;
    const model = createAgentModel({
      revision: 'demo-v1', deployments, selection,
      routes: [
        { purpose: 'inference', selection: 'auto', deployments: ['sample-fast', 'sample-pro'] },
        { purpose: 'inference', selection: 'fast', deployments: ['sample-fast'] },
        { purpose: 'inference', selection: 'deep', deployments: ['sample-pro'] },
        { purpose: 'inference', selection: { model: 'sample-pro' }, deployments: ['sample-pro'] },
      ],
      classify: () => 'Restricted',
      authorized: id => deployments.some(item => item.id === id),
      notify() {},
      async send(request, abort) {
        if (++rounds > 32) throw new Error('超出轮次上限');
        const answer = await send(request, abort);
        if (Array.isArray(answer)) {
          if (!answer.length || answer.length > 8 || answer.some(call => !tools.some(t => t.name === call.name))) {
            throw new Error('工具不可用');
          }
          return answer;
        }
        // 合成环境只投影预先批准的示例，真实企业陈述必须另走证据核验。
        if (!Object.values(replies).includes(answer)) throw new Error('回答未核验');
        return answer;
      },
    });
    const history = question.history.flatMap<Message>(turn => [
      { role: 'user', text: turn.text },
      { role: 'assistant', calls: [], text: turn.answer },
    ]);
    await runAgent(text, {
      context: () => ({ instructions: assistantId === 'writer' ? '请提供写作提纲。' : '请回答通用问题。', tools }),
      model: (request, abort) => model({ ...request, messages: [...history, ...request.messages] }, abort),
      onEvent(event) {
        if (event.type === 'text' && event.text) emit(event.text);
      },
    }, { signal, drainSteering });
  };
}
