import { runAgent, type Message, type Call, type RuntimeTool } from '@nexus/agent-runtime';
import { fitHistory, type Execute, type Question, type HistoryItem } from '@nexus/assistant-core';
import type { ModelAttempt, Deployment } from '@nexus/model-core';
import { createAgentModel, modelParts } from './model.js';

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

const deployments: Deployment[] = ['sample-fast', 'sample-pro'].map(model => ({
  id: model, provider: 'synthetic', model, zone: 'dedicated', levels: ['Restricted'],
  capabilities: ['text', 'stream', 'tools'], toolProtocol: 'nexus-v1',
  maxInputBytes: model === 'sample-fast' ? 16_000 : 32_000,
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
        question.verifyLaunch?.();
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
    const target = deployments[selection === 'deep' || typeof selection === 'object' ? 1 : 0]!;
    const selected: Message[] = [];
    if (question.scope.mode === 'selectedOnly') {
      const resources = question.launchFiles ?? question.scope.files.map(file => ({
        ...file, title: file.fileId === 'A' ? 'sample-alpha' : 'sample-bravo',
      }));
      tools.push({
        name: 'readSelected', description: '读取本轮明确选中的合成样本',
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
    await runAgent(text, {
      context: () => ({ instructions: assistantId === 'writer' ? '请提供写作提纲。' : '请回答通用问题。', tools }),
      model(request, abort) {
        const current = [...selected, ...request.messages];
        const fixed = modelParts({ ...request, messages: current });
        const history = fitHistory(question, target.maxInputBytes - 2048, Buffer.byteLength(JSON.stringify(fixed)), measure);
        return model({ ...request, messages: [...history.flatMap(messages), ...current] }, abort);
      },
      onEvent(event) {
        if (event.type === 'text' && event.text) emit(event.text);
      },
    }, { signal, drainSteering });
  };
}
