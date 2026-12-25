import { Agent, type AgentTool } from '@earendil-works/pi-agent-core';
import {
  contentText, createFauxCore, createInitialSystemMessage, fauxAssistantMessage, fauxToolCall, getCurrentSystemPrompt,
  getCurrentTools, toToolDeclaration, type TranscriptContext,
} from '@earendil-works/pi-ai';

interface Declaration {
  name: string;
  description: string;
  parameters: object;
}

export interface RuntimeTool extends Declaration {
  enabled?(): boolean;
  execute(input: unknown, id: string, signal?: AbortSignal): Promise<string>;
}

type Json = string | number | boolean | null | readonly Json[] | { [key: string]: Json };
export interface Call {
  id: string;
  name: string;
  args: Record<string, Json>;
}

export type Message =
  | { role: 'user'; text: string }
  | { role: 'assistant'; text: string; calls: Call[] }
  | { role: 'result'; id: string; name: string; text: string; failed: boolean };

export interface ModelRequest {
  instructions: string;
  tools: Declaration[];
  messages: Message[];
}

export type RunEvent =
  | { type: 'tool-start'; id: string; name: string }
  | { type: 'tool-end'; id: string; name: string; failed: boolean }
  | { type: 'text'; text: string };

export interface AgentPorts {
  context(): { instructions: string; tools: RuntimeTool[] };
  model(request: ModelRequest, signal?: AbortSignal): string | Call[] | Promise<string | Call[]>;
  onEvent?(event: RunEvent): void;
}

function toRequest({ messages }: TranscriptContext): ModelRequest {
  const history: Message[] = [];
  for (const message of messages) {
    const text = contentText(message.content);
    if (message.role === 'user') history.push({ role: 'user', text });
    if (message.role === 'assistant') {
      const calls = message.content.filter(part => part.type === 'toolCall')
        .map(call => ({ id: call.id, name: call.name, args: call.arguments }));
      history.push({ role: 'assistant', text, calls });
    }
    if (message.role === 'toolResult') {
      history.push({
        role: 'result', id: message.toolCallId, name: message.toolName,
        text: message.isError ? '工具调用失败' : text, failed: message.isError,
      });
    }
  }
  return structuredClone({
    instructions: getCurrentSystemPrompt(messages),
    tools: getCurrentTools(messages),
    messages: history,
  });
}

function adaptTool(tool: RuntimeTool): AgentTool {
  return {
    name: tool.name, label: tool.name, description: tool.description, parameters: tool.parameters,
    async execute(id, input, signal) {
      signal?.throwIfAborted();
      if (tool.enabled && !tool.enabled()) throw new Error('工具已停用');
      const text = await tool.execute(input, id, signal);
      return { content: [{ type: 'text', text }], details: undefined };
    },
  };
}

// 每次调用拥有独立的本地模型和 Agent。模型仅处理隔离合成数据。
interface Control {
  signal: AbortSignal;
  drainSteering(): string[];
}

export function createProbeAgent(ports: AgentPorts, control?: Control) {
  const model = createFauxCore({ tokenSize: { min: 1, max: 1 } });
  const agent = new Agent({
    initialState: { model: model.getModel() },
    // Pi 分别维护可执行工具和消息中的模型声明。每次请求用同一个快照替换两者。
    prepareRequest({ context }) {
      const { instructions, tools: candidates } = ports.context();
      const tools = candidates.filter(tool => !tool.enabled || tool.enabled());
      const system = createInitialSystemMessage(instructions, tools.map(toToolDeclaration));
      const history = context.messages.filter(message => message.role !== 'system');
      const messages = system ? [system, ...history] : history;
      return { context: { messages, tools: tools.map(adaptTool) } };
    },
    streamFn(selected, context, options) {
      model.setResponses([async request => {
        options?.signal?.throwIfAborted();
        const reply = await ports.model(toRequest(request), options?.signal);
        options?.signal?.throwIfAborted();
        if (typeof reply === 'string') return fauxAssistantMessage(reply);
        return fauxAssistantMessage(reply.map(call => fauxToolCall(call.name, call.args, { id: call.id })),
          { stopReason: 'toolUse' });
      }]);
      return model.streamSimple(selected, context, options);
    },
  });
  agent.subscribe(event => {
    if (control?.signal.aborted) return;
    if (event.type === 'turn_end' && control) {
      for (const text of control.drainSteering()) {
        agent.steer({ role: 'user', content: [{ type: 'text', text }], timestamp: Date.now() });
      }
    }
    if (event.type === 'tool_execution_start') {
      ports.onEvent?.({ type: 'tool-start', id: event.toolCallId, name: event.toolName });
    }
    if (event.type === 'tool_execution_end') {
      ports.onEvent?.({ type: 'tool-end', id: event.toolCallId, name: event.toolName, failed: event.isError });
    }
    if (event.type === 'message_update' && event.assistantMessageEvent.type === 'text_delta') {
      ports.onEvent?.({ type: 'text', text: event.assistantMessageEvent.delta });
    }
  });
  return agent;
}

export async function runAgent(prompt: string, ports: AgentPorts, control?: Control): Promise<string> {
  const agent = createProbeAgent(ports, control);
  const abort = () => agent.abort();
  control?.signal.throwIfAborted();
  control?.signal.addEventListener('abort', abort, { once: true });
  try {
    await agent.prompt(prompt);
  } finally {
    control?.signal.removeEventListener('abort', abort);
  }
  control?.signal.throwIfAborted();
  const last = agent.state.messages.at(-1);
  if (last?.role !== 'assistant' || last.stopReason !== 'stop') throw new Error('合成查询未完成');
  return contentText(last.content);
}
