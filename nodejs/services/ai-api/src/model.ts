import type { AgentPorts, ModelRequest } from '@nexus/agent-runtime';
import type { DataLevel, ModelPart } from '@nexus/model-contracts';
import { createModelSession, type ModelOptions } from '@nexus/model-core';

type Reply = Awaited<ReturnType<AgentPorts['model']>>;

interface AgentModelOptions extends Omit<ModelOptions<Reply>, 'purpose'> {
  classify(part: Omit<ModelPart, 'level'>): DataLevel | undefined;
}

// 在每次 Run 的 setup 内装配。系统、工具声明和历史共同进入同一次出站检查。
export function createAgentModel(options: AgentModelOptions): AgentPorts['model'] {
  const session = createModelSession({ ...options, purpose: 'inference' });
  return (request, signal) => {
    const parts = modelParts(request).map(part => ({ ...part, level: options.classify(part) }));
    return session.invoke({ parts, toolProtocol: 'nexus-v1' }, signal);
  };
}

export function modelParts({ instructions, tools, messages }: ModelRequest): Omit<ModelPart, 'level'>[] {
  const parts: Omit<ModelPart, 'level'>[] = [{ kind: 'system', content: instructions }];
  if (tools.length) parts.push({ kind: 'tools', content: JSON.stringify(tools) });
  for (const message of messages) parts.push({ kind: message.role, content: JSON.stringify(message) });
  return parts;
}
